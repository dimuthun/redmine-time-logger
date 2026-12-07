using System.Text.Json.Serialization;

namespace RedmineTimeLogger.Models;

/// <summary>Redmine's common {"id": .., "name": ..} reference shape.</summary>
public class IdName
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public override string ToString() => Name;
}

public class RedmineUser
{
    public int Id { get; set; }
    public string Login { get; set; } = "";
    public string Firstname { get; set; } = "";
    public string Lastname { get; set; } = "";
    public List<Membership> Memberships { get; set; } = [];
    public string FullName => $"{Firstname} {Lastname}".Trim();
}

public class Membership
{
    public IdName? Project { get; set; }
}

public class RedmineProject
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Identifier { get; set; } = "";
    public IdName? Parent { get; set; }
    public int Status { get; set; }

    /// <summary>"Parent » Child" path, computed after loading.</summary>
    [JsonIgnore] public string FullName { get; set; } = "";
    public override string ToString() => FullName;
}

public class RedmineIssue
{
    public int Id { get; set; }
    public string Subject { get; set; } = "";
    public IdName? Project { get; set; }
    public IdName? Tracker { get; set; }
    public IdName? Status { get; set; }
    public string Display => $"#{Id} {Subject}";
    public override string ToString() => Display;
}

public class TimeEntryActivity
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public bool IsDefault { get; set; }
    public bool Active { get; set; } = true;
    public override string ToString() => Name;
}

public class TimeEntry
{
    public int Id { get; set; }
    public IdName Project { get; set; } = new();
    /// <summary>Redmine only returns the issue id; Name is filled with the subject afterwards.</summary>
    public IdName? Issue { get; set; }
    public IdName? User { get; set; }
    public IdName Activity { get; set; } = new();
    public double Hours { get; set; }
    public string? Comments { get; set; }
    public DateOnly SpentOn { get; set; }
    public DateTime? CreatedOn { get; set; }

    public string IssueDisplay => Issue == null ? ""
        : string.IsNullOrEmpty(Issue.Name) ? $"#{Issue.Id}" : $"#{Issue.Id} {Issue.Name}";
}

/// <summary>Payload for POST /time_entries.json.</summary>
public class NewTimeEntry
{
    public int? IssueId { get; set; }
    public int? ProjectId { get; set; }
    public DateOnly SpentOn { get; set; }
    public double Hours { get; set; }
    public int? ActivityId { get; set; }
    public string? Comments { get; set; }
}
