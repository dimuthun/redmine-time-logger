using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using RedmineTimeLogger.Models;

namespace RedmineTimeLogger.Services;

public sealed class RedmineException(string message) : Exception(message);

/// <summary>Thin wrapper over the Redmine REST API (JSON, API-key auth).</summary>
public sealed class RedmineClient : IDisposable
{
    private const int PageSize = 100; // Redmine's maximum page size

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
    };

    private readonly HttpClient _http;

    public Uri BaseUri { get; }

    public RedmineClient(string baseUrl, string apiKey)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new RedmineException("API key is empty.");
        if (!Uri.TryCreate(baseUrl.Trim().TrimEnd('/') + "/", UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            throw new RedmineException("Invalid Redmine URL. Example: https://redmine.example.com");

        BaseUri = uri;
        _http = new HttpClient { BaseAddress = uri, Timeout = TimeSpan.FromSeconds(60) };
        _http.DefaultRequestHeaders.Add("X-Redmine-API-Key", apiKey.Trim());
        _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
    }

    public async Task<RedmineUser> GetCurrentUserAsync(CancellationToken ct = default)
    {
        using var doc = await GetJsonAsync("users/current.json?include=memberships", ct);
        return doc.RootElement.GetProperty("user").Deserialize<RedmineUser>(JsonOptions)!;
    }

    public Task<List<RedmineProject>> GetProjectsAsync(CancellationToken ct = default) =>
        GetPagedAsync<RedmineProject>("projects.json", "projects", ct: ct);

    public async Task<List<TimeEntryActivity>> GetActivitiesAsync(CancellationToken ct = default)
    {
        using var doc = await GetJsonAsync("enumerations/time_entry_activities.json", ct);
        return doc.RootElement.GetProperty("time_entry_activities")
                   .Deserialize<List<TimeEntryActivity>>(JsonOptions) ?? [];
    }

    /// <summary>Open issues, optionally limited to a project and/or to issues assigned to the current user.</summary>
    public Task<List<RedmineIssue>> GetOpenIssuesAsync(int? projectId, bool assignedToMe, int maxItems = 500, CancellationToken ct = default)
    {
        var q = "issues.json?status_id=open&sort=updated_on:desc";
        if (projectId is int p) q += $"&project_id={p}";
        if (assignedToMe) q += "&assigned_to_id=me";
        return GetPagedAsync<RedmineIssue>(q, "issues", maxItems, ct);
    }

    public async Task<List<RedmineIssue>> GetIssuesByIdsAsync(IEnumerable<int> ids, CancellationToken ct = default)
    {
        var result = new List<RedmineIssue>();
        foreach (var chunk in ids.Distinct().Chunk(50))
            result.AddRange(await GetPagedAsync<RedmineIssue>(
                $"issues.json?status_id=*&issue_id={string.Join(',', chunk)}", "issues", ct: ct));
        return result;
    }

    /// <summary>The current user's time entries in a date range (inclusive).</summary>
    public Task<List<TimeEntry>> GetMyTimeEntriesAsync(DateOnly from, DateOnly to, int? projectId = null, CancellationToken ct = default)
    {
        var q = $"time_entries.json?user_id=me&from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}";
        if (projectId is int p) q += $"&project_id={p}";
        return GetPagedAsync<TimeEntry>(q, "time_entries", ct: ct);
    }

    public async Task<TimeEntry> CreateTimeEntryAsync(NewTimeEntry entry, CancellationToken ct = default)
    {
        using var content = JsonContent.Create(new { time_entry = entry }, options: JsonOptions);
        using var resp = await _http.PostAsync("time_entries.json", content, ct);
        if (!resp.IsSuccessStatusCode) await EnsureSuccessAsync(resp, ct); // throws with Redmine's error message

        var body = await resp.Content.ReadAsStringAsync(ct);
        if (TryReadTimeEntry(body) is { } created) return created;

        // Standard Redmine answers 201 with {"time_entry": ...}. Some setups (e.g. timesheet plugins such as
        // redmine_wktime) answer with a redirect, which HttpClient follows as a GET, or a different body.
        // The entry may still have been saved, so look it up rather than guess success or failure.
        if (await FindJustCreatedAsync(entry, ct) is { } found) return found;

        var redirected = resp.RequestMessage?.Method != HttpMethod.Post;
        var shape = DescribeBody(body);
        throw new RedmineException(
            $"Redmine replied {(int)resp.StatusCode} {resp.ReasonPhrase}" +
            (redirected ? $" after redirecting to {resp.RequestMessage?.RequestUri}" : "") +
            " without the new entry, and the entry could not be found afterwards. Check My Entries before trying again." +
            (shape is null ? "" : $" (reply: {shape})"));
    }

    private static TimeEntry? TryReadTimeEntry(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            return doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("time_entry", out var te)
                ? te.Deserialize<TimeEntry>(JsonOptions)
                : null;
        }
        catch (JsonException) { return null; }
    }

    /// <summary>Finds the newest of today's entries matching what was just posted (same day, task, hours, comment).</summary>
    private async Task<TimeEntry?> FindJustCreatedAsync(NewTimeEntry e, CancellationToken ct)
    {
        var recentCutoff = DateTime.UtcNow.AddMinutes(-30); // generous, to tolerate server clock skew
        var entries = await GetMyTimeEntriesAsync(e.SpentOn, e.SpentOn, null, ct);
        return entries
            .Where(x => Math.Abs(x.Hours - e.Hours) < 0.01
                        && (e.IssueId != null ? x.Issue?.Id == e.IssueId : x.Issue == null && x.Project.Id == e.ProjectId)
                        && string.Equals((x.Comments ?? "").Trim(), (e.Comments ?? "").Trim(), StringComparison.Ordinal)
                        && (x.CreatedOn is not DateTime c || c.ToUniversalTime() >= recentCutoff))
            .OrderByDescending(x => x.Id)
            .FirstOrDefault();
    }

    /// <summary>Short, data-free description of a reply body for error messages.</summary>
    private static string? DescribeBody(string body)
    {
        if (string.IsNullOrWhiteSpace(body)) return "empty";
        try
        {
            using var doc = JsonDocument.Parse(body);
            return doc.RootElement.ValueKind == JsonValueKind.Object
                ? "JSON with " + string.Join(", ", doc.RootElement.EnumerateObject().Select(p => p.Name))
                : $"JSON {doc.RootElement.ValueKind}";
        }
        catch (JsonException)
        {
            return body.TrimStart().StartsWith('<') ? "HTML page" : "not JSON";
        }
    }

    public async Task<TimeEntry> GetTimeEntryAsync(int id, CancellationToken ct = default)
    {
        using var doc = await GetJsonAsync($"time_entries/{id}.json", ct);
        if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("time_entry", out var te))
            throw new RedmineException($"Redmine returned an unexpected reply for time entry #{id} ({DescribeBody(doc.RootElement.GetRawText())}).");
        return te.Deserialize<TimeEntry>(JsonOptions)!;
    }

    /// <summary>
    /// Updates an entry (PUT), then reads it back to confirm the change really applied. Some setups accept the
    /// request but leave the entry unchanged, e.g. when a timesheet plugin locks it.
    /// </summary>
    public async Task<TimeEntry> UpdateTimeEntryAsync(int id, NewTimeEntry e, CancellationToken ct = default)
    {
        var fields = new Dictionary<string, object?>
        {
            ["spent_on"] = e.SpentOn.ToString("yyyy-MM-dd"),
            ["hours"] = e.Hours,
            ["activity_id"] = e.ActivityId,
            ["comments"] = e.Comments ?? "",
            ["issue_id"] = e.IssueId is int issueId ? issueId : "", // "" removes the issue link
        };
        if (e.IssueId is null) fields["project_id"] = e.ProjectId;

        using var content = JsonContent.Create(new Dictionary<string, object?> { ["time_entry"] = fields }, options: JsonOptions);
        using var resp = await _http.PutAsync($"time_entries/{id}.json", content, ct);
        if (!resp.IsSuccessStatusCode) await EnsureSuccessAsync(resp, ct); // throws with Redmine's error message

        var updated = await GetTimeEntryAsync(id, ct);
        var applied = updated.SpentOn == e.SpentOn
                      && Math.Abs(updated.Hours - e.Hours) < 0.01
                      && updated.Activity.Id == e.ActivityId
                      && updated.Issue?.Id == e.IssueId
                      && (e.IssueId != null || updated.Project.Id == e.ProjectId)
                      && string.Equals((updated.Comments ?? "").Trim(), (e.Comments ?? "").Trim(), StringComparison.Ordinal);
        if (!applied)
            throw new RedmineException(
                "Redmine accepted the request, but the entry wasn't changed. It may be locked (for example, part of a submitted timesheet), " +
                "or you may not be allowed to edit it. Reload My Entries to see its current values.");
        return updated;
    }

    public async Task DeleteTimeEntryAsync(int id, CancellationToken ct = default)
    {
        using var resp = await _http.DeleteAsync($"time_entries/{id}.json", ct);
        await EnsureSuccessAsync(resp, ct);
    }

    private async Task<List<T>> GetPagedAsync<T>(string path, string root, int maxItems = int.MaxValue, CancellationToken ct = default)
    {
        var list = new List<T>();
        var sep = path.Contains('?') ? '&' : '?';
        var offset = 0;
        while (list.Count < maxItems)
        {
            using var doc = await GetJsonAsync($"{path}{sep}limit={PageSize}&offset={offset}", ct);
            var items = doc.RootElement.GetProperty(root).Deserialize<List<T>>(JsonOptions) ?? [];
            list.AddRange(items);
            offset += items.Count;
            var total = doc.RootElement.TryGetProperty("total_count", out var tc) ? tc.GetInt32() : offset;
            if (items.Count == 0 || offset >= total) break;
        }
        return list.Count > maxItems ? list.GetRange(0, maxItems) : list;
    }

    private async Task<JsonDocument> GetJsonAsync(string path, CancellationToken ct)
    {
        using var resp = await _http.GetAsync(path, ct);
        await EnsureSuccessAsync(resp, ct);
        await using var stream = await resp.Content.ReadAsStreamAsync(ct);
        return await JsonDocument.ParseAsync(stream, cancellationToken: ct);
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage resp, CancellationToken ct)
    {
        if (resp.IsSuccessStatusCode)
        {
            // A wrong base URL often returns an HTML login page with 200 OK.
            var mediaType = resp.Content.Headers.ContentType?.MediaType;
            if (mediaType != null && mediaType.Contains("html", StringComparison.OrdinalIgnoreCase))
                throw new RedmineException("The server returned an HTML page instead of JSON. Check the Redmine URL and that the REST API is enabled.");
            return;
        }

        var body = await resp.Content.ReadAsStringAsync(ct);
        var detail = TryReadErrors(body);
        throw resp.StatusCode switch
        {
            HttpStatusCode.Unauthorized => new RedmineException("Unauthorized (401). Check your API key, and ask an admin to enable the REST API (Administration → Settings → API)."),
            HttpStatusCode.Forbidden => new RedmineException("Forbidden (403). You don't have permission for this action" + (detail is null ? "." : $": {detail}")),
            HttpStatusCode.NotFound => new RedmineException("Not found (404). Check the Redmine URL, issue or project."),
            HttpStatusCode.UnprocessableEntity => new RedmineException(detail ?? "Redmine rejected the data (422)."),
            _ => new RedmineException($"Redmine returned {(int)resp.StatusCode} {resp.ReasonPhrase}." + (detail is null ? "" : $" {detail}")),
        };
    }

    private static string? TryReadErrors(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Array)
                return string.Join("; ", errors.EnumerateArray().Select(e => e.ToString()));
        }
        catch (JsonException) { }
        return null;
    }

    public void Dispose() => _http.Dispose();
}
