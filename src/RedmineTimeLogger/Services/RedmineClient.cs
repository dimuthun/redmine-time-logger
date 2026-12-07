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
        await EnsureSuccessAsync(resp, ct);
        await using var stream = await resp.Content.ReadAsStreamAsync(ct);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        return doc.RootElement.GetProperty("time_entry").Deserialize<TimeEntry>(JsonOptions)!;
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
