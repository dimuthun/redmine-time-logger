using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace RedmineTimeLogger.Models;

/// <summary>A task recently logged against, for one-click reuse.</summary>
public class RecentTask
{
    public int? IssueId { get; init; }
    public string Subject { get; init; } = "";
    public int ProjectId { get; init; }
    public string ProjectName { get; init; } = "";
    public int ActivityId { get; init; }
    public string ActivityName { get; init; } = "";
    public DateOnly LastSpentOn { get; init; }
    public double TotalHours { get; init; }
    public string Display => IssueId is int id ? $"#{id} {Subject}" : "(no issue – project only)";
}

/// <summary>One row of the grouped summary on the "My Entries" tab.</summary>
public class SummaryRow
{
    public string Label { get; init; } = "";
    public double Hours { get; init; }
    public int Count { get; init; }
    public bool IsWeekend { get; init; }
    public bool IsMissing { get; init; }
    public required Func<TimeEntry, bool> Match { get; init; }
}

public enum ImportStatus { Pending, Valid, Error, Duplicate, Imported, Failed }

/// <summary>One CSV line: raw editable text plus the values resolved during validation.</summary>
public class CsvImportRow : INotifyPropertyChanged
{
    private bool _include = true;
    private string _dateText = "", _issueText = "", _projectText = "", _hoursText = "", _activityText = "", _comment = "";
    private ImportStatus _status = ImportStatus.Pending;
    private string _message = "";

    public int LineNumber { get; init; }

    public bool Include { get => _include; set => Set(ref _include, value); }
    public string DateText { get => _dateText; set => Set(ref _dateText, value); }
    public string IssueText { get => _issueText; set => Set(ref _issueText, value); }
    public string ProjectText { get => _projectText; set => Set(ref _projectText, value); }
    public string HoursText { get => _hoursText; set => Set(ref _hoursText, value); }
    public string ActivityText { get => _activityText; set => Set(ref _activityText, value); }
    public string Comment { get => _comment; set => Set(ref _comment, value); }
    public ImportStatus Status { get => _status; set => Set(ref _status, value); }
    public string Message { get => _message; set => Set(ref _message, value); }

    // Resolved by validation
    public DateOnly? SpentOn { get; set; }
    public int? IssueId { get; set; }
    public int? ProjectId { get; set; }
    public double? Hours { get; set; }
    public int? ActivityId { get; set; }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
