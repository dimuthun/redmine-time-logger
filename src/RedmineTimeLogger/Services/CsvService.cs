using System.IO;
using System.Globalization;
using System.Text;
using RedmineTimeLogger.Models;

namespace RedmineTimeLogger.Services;

/// <summary>Reads, validates and writes time-entry CSV files.</summary>
public static class CsvService
{
    public static readonly string[] Header = ["Date", "Issue", "Project", "Hours", "Activity", "Comment"];

    private static readonly string[] DateCols = ["date", "spent_on", "spent on", "day"];
    private static readonly string[] IssueCols = ["issue", "issue_id", "issue id", "issue #", "task", "ticket"];
    private static readonly string[] ProjectCols = ["project", "project_id", "project id"];
    private static readonly string[] HoursCols = ["hours", "time", "spent", "duration"];
    private static readonly string[] ActivityCols = ["activity", "activity_id"];
    private static readonly string[] CommentCols = ["comment", "comments", "description", "notes"];

    public static List<CsvImportRow> Load(string path)
    {
        var text = File.ReadAllText(path);
        var records = Parse(text, DetectDelimiter(text))
            .Where(r => r.Fields.Any(f => !string.IsNullOrWhiteSpace(f)))
            .ToList();
        if (records.Count == 0) throw new InvalidDataException("The file is empty.");

        var header = records[0].Fields.Select(h => h.Trim().ToLowerInvariant()).ToArray();
        int Col(string[] names) => Array.FindIndex(header, names.Contains);
        int cDate = Col(DateCols), cIssue = Col(IssueCols), cProject = Col(ProjectCols),
            cHours = Col(HoursCols), cActivity = Col(ActivityCols), cComment = Col(CommentCols);

        if (cDate < 0 || cHours < 0 || (cIssue < 0 && cProject < 0))
            throw new InvalidDataException(
                "The first row must be a header with at least Date, Hours and Issue and/or Project columns.\n" +
                "Expected: " + string.Join(", ", Header));

        var rows = new List<CsvImportRow>();
        foreach (var (line, f) in records.Skip(1))
        {
            string Get(int c) => c >= 0 && c < f.Length ? f[c].Trim() : "";
            rows.Add(new CsvImportRow
            {
                LineNumber = line,
                DateText = Get(cDate),
                IssueText = Get(cIssue),
                ProjectText = Get(cProject),
                HoursText = Get(cHours),
                ActivityText = Get(cActivity),
                Comment = Get(cComment),
            });
        }
        return rows;
    }

    /// <summary>Local validation: parses every field and resolves project/activity names to ids.</summary>
    public static void Validate(IEnumerable<CsvImportRow> rows, IReadOnlyList<RedmineProject> projects,
        IReadOnlyList<TimeEntryActivity> activities, TimeEntryActivity? defaultActivity)
    {
        foreach (var row in rows)
        {
            if (row.Status == ImportStatus.Imported) continue;

            var errors = new List<string>();
            row.SpentOn = null; row.IssueId = null; row.ProjectId = null; row.Hours = null; row.ActivityId = null;

            if (DateParser.TryParse(row.DateText, out var date)) row.SpentOn = date;
            else errors.Add("Invalid date");

            if (HoursParser.TryParse(row.HoursText, out var hours) && hours <= 24) row.Hours = hours;
            else errors.Add("Invalid hours");

            if (!string.IsNullOrWhiteSpace(row.IssueText))
            {
                row.IssueId = IssueIdParser.TryParse(row.IssueText);
                if (row.IssueId == null) errors.Add("Invalid issue id");
            }

            if (!string.IsNullOrWhiteSpace(row.ProjectText))
            {
                var p = ResolveProject(row.ProjectText, projects);
                if (p != null) row.ProjectId = p.Id;
                else if (row.IssueId == null) errors.Add($"Unknown project '{row.ProjectText}'");
            }
            else if (row.IssueId == null && string.IsNullOrWhiteSpace(row.IssueText))
            {
                errors.Add("Issue or Project is required");
            }

            TimeEntryActivity? activity;
            if (string.IsNullOrWhiteSpace(row.ActivityText))
            {
                activity = defaultActivity;
                if (activity == null) errors.Add("Activity is empty and no default activity is set");
            }
            else
            {
                var a = row.ActivityText.Trim();
                activity = activities.FirstOrDefault(x => string.Equals(x.Name, a, StringComparison.OrdinalIgnoreCase))
                           ?? (int.TryParse(a, out var aid) ? activities.FirstOrDefault(x => x.Id == aid) : null);
                if (activity == null) errors.Add($"Unknown activity '{a}'");
            }
            row.ActivityId = activity?.Id;

            row.Status = errors.Count == 0 ? ImportStatus.Valid : ImportStatus.Error;
            row.Message = errors.Count == 0
                ? (string.IsNullOrWhiteSpace(row.ActivityText) && activity != null ? $"OK (activity: {activity.Name})" : "OK")
                : string.Join("; ", errors);
        }
    }

    /// <summary>Flags valid rows that match an entry already in Redmine (same day, task, hours and comment).</summary>
    public static int MarkDuplicates(IEnumerable<CsvImportRow> rows, IReadOnlyList<TimeEntry> existing)
    {
        var count = 0;
        foreach (var row in rows.Where(r => r.Status == ImportStatus.Valid))
        {
            var isDup = existing.Any(e =>
                e.SpentOn == row.SpentOn &&
                Math.Abs(e.Hours - row.Hours!.Value) < 0.01 &&
                (row.IssueId != null ? e.Issue?.Id == row.IssueId : e.Issue == null && e.Project.Id == row.ProjectId) &&
                string.Equals((e.Comments ?? "").Trim(), row.Comment.Trim(), StringComparison.OrdinalIgnoreCase));
            if (!isDup) continue;
            row.Status = ImportStatus.Duplicate;
            row.Message = "Looks already logged in Redmine";
            count++;
        }
        return count;
    }

    public static RedmineProject? ResolveProject(string text, IReadOnlyList<RedmineProject> projects)
    {
        var t = text.Trim();
        return projects.FirstOrDefault(p => string.Equals(p.Identifier, t, StringComparison.OrdinalIgnoreCase))
               ?? projects.FirstOrDefault(p => string.Equals(p.Name, t, StringComparison.OrdinalIgnoreCase))
               ?? projects.FirstOrDefault(p => string.Equals(p.FullName, t, StringComparison.OrdinalIgnoreCase))
               ?? (int.TryParse(t, out var id) ? projects.FirstOrDefault(p => p.Id == id) : null);
    }

    public static void WriteTemplate(string path, IReadOnlyList<TimeEntryActivity> activities)
    {
        var first = new DateOnly(DateTime.Today.Year, DateTime.Today.Month, 1);
        var act = activities.FirstOrDefault()?.Name ?? "Development";
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(",", Header));
        sb.AppendLine(Row(first.ToString("yyyy-MM-dd"), "1234", "", "6.5", act, "Implemented login page"));
        sb.AppendLine(Row(first.ToString("yyyy-MM-dd"), "", "my-project-identifier", "1:30", "", "Sprint planning (no issue; default activity)"));
        sb.AppendLine(Row(first.AddDays(1).ToString("yyyy-MM-dd"), "#1234", "", "8", act, "Continued login page"));
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
    }

    /// <summary>Writes entries in the import format, so an exported month can be edited and re-imported.</summary>
    public static void Export(string path, IEnumerable<TimeEntry> entries)
    {
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(",", Header));
        foreach (var e in entries)
            sb.AppendLine(Row(e.SpentOn.ToString("yyyy-MM-dd"), e.Issue?.Id.ToString() ?? "",
                e.Issue == null ? e.Project.Id.ToString() : "", e.Hours.ToString("0.##", CultureInfo.InvariantCulture),
                e.Activity.Name, e.Comments ?? ""));
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
    }

    private static string Row(params string[] fields) => string.Join(",", fields.Select(Escape));

    private static string Escape(string s) =>
        s.IndexOfAny([',', '"', '\n', '\r', ';']) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;

    private static char DetectDelimiter(string text)
    {
        var end = text.IndexOf('\n');
        var first = end < 0 ? text : text[..end];
        char[] candidates = [',', ';', '\t'];
        return candidates.OrderByDescending(c => first.Count(ch => ch == c)).First();
    }

    /// <summary>RFC 4180-style parser (quoted fields, doubled quotes, embedded newlines).</summary>
    internal static List<(int Line, string[] Fields)> Parse(string text, char delimiter)
    {
        var result = new List<(int, string[])>();
        var fields = new List<string>();
        var sb = new StringBuilder();
        bool inQuotes = false;
        int line = 1, recordLine = 1;

        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (inQuotes)
            {
                if (c == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"') { sb.Append('"'); i++; }
                    else inQuotes = false;
                }
                else
                {
                    if (c == '\n') line++;
                    sb.Append(c);
                }
            }
            else if (c == '"') inQuotes = true;
            else if (c == delimiter) { fields.Add(sb.ToString()); sb.Clear(); }
            else if (c == '\r') { }
            else if (c == '\n')
            {
                fields.Add(sb.ToString()); sb.Clear();
                result.Add((recordLine, fields.ToArray())); fields.Clear();
                line++; recordLine = line;
            }
            else sb.Append(c);
        }
        if (sb.Length > 0 || fields.Count > 0)
        {
            fields.Add(sb.ToString());
            result.Add((recordLine, fields.ToArray()));
        }
        return result;
    }
}
