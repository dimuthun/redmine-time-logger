using System.Windows;
using RedmineTimeLogger.Models;

namespace RedmineTimeLogger.Services;

/// <summary>Shared app-wide state: settings, the connected client and cached reference data.</summary>
public static class AppState
{
    private static readonly Dictionary<int, string> IssueSubjects = [];

    public static AppSettings Settings { get; } = SettingsService.Load();
    public static RedmineClient? Client { get; private set; }
    public static RedmineUser? CurrentUser { get; private set; }
    /// <summary>Projects shown in pickers (optionally only those the user is a member of).</summary>
    public static IReadOnlyList<RedmineProject> Projects { get; private set; } = [];
    /// <summary>Every visible project; used to resolve names in CSV files.</summary>
    public static IReadOnlyList<RedmineProject> AllProjects { get; private set; } = [];
    public static IReadOnlyList<TimeEntryActivity> Activities { get; private set; } = [];

    public static bool IsConnected => Client != null && CurrentUser != null;

    public static TimeEntryActivity? DefaultActivity =>
        Activities.FirstOrDefault(a => a.Id == Settings.DefaultActivityId) ?? Activities.FirstOrDefault(a => a.IsDefault);

    public static event Action? Connected;
    public static event Action<string>? ConnectionFailed;
    public static event Action? EntriesChanged;
    public static event Action<string>? StatusChanged;

    public static void SetStatus(string message) => StatusChanged?.Invoke(message);
    public static void NotifyEntriesChanged() => EntriesChanged?.Invoke();
    public static void SaveSettings() => SettingsService.Save(Settings);

    public static async Task ConnectAsync()
    {
        SetStatus("Connecting to Redmine…");
        var client = new RedmineClient(Settings.BaseUrl, Settings.GetApiKey());
        try
        {
            var user = await client.GetCurrentUserAsync();
            var projects = await client.GetProjectsAsync();
            var activities = await client.GetActivitiesAsync();

            ComputeFullNames(projects);
            var open = projects.Where(p => p.Status is 0 or 1).OrderBy(p => p.FullName, StringComparer.CurrentCultureIgnoreCase).ToList();
            var memberOf = user.Memberships.Where(m => m.Project != null).Select(m => m.Project!.Id).ToHashSet();

            Client?.Dispose();
            Client = client;
            CurrentUser = user;
            AllProjects = open;
            Projects = Settings.OnlyMyProjects && memberOf.Count > 0 ? open.Where(p => memberOf.Contains(p.Id)).ToList() : open;
            Activities = activities.Where(a => a.Active).ToList();
            IssueSubjects.Clear();
        }
        catch (Exception ex)
        {
            client.Dispose();
            ConnectionFailed?.Invoke(ex.Message);
            throw;
        }

        SetStatus($"Connected to {Client.BaseUri.Host} as {CurrentUser.FullName}");
        Connected?.Invoke();
    }

    /// <summary>Fills TimeEntry.Issue.Name with issue subjects (cached; failures are non-fatal).</summary>
    public static async Task FillIssueSubjectsAsync(IEnumerable<TimeEntry> entries)
    {
        var withIssue = entries.Where(e => e.Issue != null).ToList();
        var missing = withIssue.Select(e => e.Issue!.Id).Distinct().Where(id => !IssueSubjects.ContainsKey(id)).ToList();
        if (missing.Count > 0 && Client != null)
        {
            try
            {
                foreach (var issue in await Client.GetIssuesByIdsAsync(missing))
                    IssueSubjects[issue.Id] = issue.Subject;
            }
            catch (Exception) { /* subjects are cosmetic; show ids only */ }
        }
        foreach (var e in withIssue)
            e.Issue!.Name = IssueSubjects.GetValueOrDefault(e.Issue.Id, "");
    }

    public static void RememberIssue(RedmineIssue issue) => IssueSubjects[issue.Id] = issue.Subject;

    private static void ComputeFullNames(List<RedmineProject> projects)
    {
        var byId = projects.ToDictionary(p => p.Id);
        foreach (var p in projects)
        {
            var parts = new List<string> { p.Name };
            var current = p;
            var guard = 0;
            while (current.Parent != null && guard++ < 20)
            {
                if (!byId.TryGetValue(current.Parent.Id, out var parent)) { parts.Insert(0, current.Parent.Name); break; }
                parts.Insert(0, parent.Name);
                current = parent;
            }
            p.FullName = string.Join(" » ", parts);
        }
    }
}

public static class Ui
{
    public static bool EnsureConnected()
    {
        if (AppState.IsConnected) return true;
        MessageBox.Show("Not connected to Redmine.\n\nOpen the Settings tab, enter your Redmine URL and API key, then click 'Save & Connect'.",
            "Redmine Time Logger", MessageBoxButton.OK, MessageBoxImage.Information);
        return false;
    }

    public static void Error(string message, string title = "Error") =>
        MessageBox.Show(message, title, MessageBoxButton.OK, MessageBoxImage.Error);

    public static bool Confirm(string message, string title = "Confirm") =>
        MessageBox.Show(message, title, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
}
