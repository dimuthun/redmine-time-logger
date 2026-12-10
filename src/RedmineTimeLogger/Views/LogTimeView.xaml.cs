using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using RedmineTimeLogger.Models;
using RedmineTimeLogger.Services;

namespace RedmineTimeLogger.Views;

public partial class LogTimeView : UserControl
{
    private const double WorkdayHours = 8;

    private readonly ObservableCollection<RedmineIssue> _issues = [];
    private RedmineIssue? _pendingIssue;   // issue to keep selected across a project-triggered reload
    private int _issueLoadVersion, _dayVersion;
    private double _dayTotal;

    public LogTimeView()
    {
        InitializeComponent();
        IssueCombo.ItemsSource = _issues;
        MyIssuesCheck.IsChecked = AppState.Settings.OnlyMyIssues;
        DatePick.SelectedDate = DateTime.Today;
        AppState.Connected += OnConnected;
        AppState.EntriesChanged += async () => await RefreshSideAsync();
    }

    private DateOnly? SelectedDay => DatePick.SelectedDate is DateTime d ? DateOnly.FromDateTime(d) : null;

    private async void OnConnected()
    {
        ProjectCombo.ItemsSource = AppState.Projects;
        ActivityCombo.ItemsSource = AppState.Activities;
        ActivityCombo.SelectedItem = AppState.DefaultActivity;

        var last = AppState.Projects.FirstOrDefault(p => p.Id == AppState.Settings.LastProjectId);
        if (last != null && !ReferenceEquals(ProjectCombo.SelectedItem, last)) ProjectCombo.SelectedItem = last; // triggers issue load
        else await LoadIssuesAsync();

        await RefreshSideAsync();
    }

    // ---------- Issues ----------

    private async void ProjectCombo_SelectionChanged(object sender, SelectionChangedEventArgs e) => await LoadIssuesAsync();

    private async void MyIssuesCheck_Changed(object sender, RoutedEventArgs e)
    {
        var mine = MyIssuesCheck.IsChecked == true;
        if (AppState.Settings.OnlyMyIssues != mine)
        {
            AppState.Settings.OnlyMyIssues = mine;
            AppState.SaveSettings();
        }
        await LoadIssuesAsync();
    }

    private async Task LoadIssuesAsync()
    {
        if (!AppState.IsConnected) return;
        var version = ++_issueLoadVersion;
        var project = ProjectCombo.SelectedItem as RedmineProject;
        var mine = MyIssuesCheck.IsChecked == true;

        List<RedmineIssue> list = [];
        if (project != null || mine)
        {
            IssueStatus.Text = "(loading…)";
            try
            {
                list = await AppState.Client!.GetOpenIssuesAsync(project?.Id, mine);
            }
            catch (Exception ex)
            {
                if (version == _issueLoadVersion) IssueStatus.Text = "(failed: " + ex.Message + ")";
                return;
            }
        }
        if (version != _issueLoadVersion) return; // a newer load superseded this one

        var keep = IssueCombo.SelectedItem as RedmineIssue;
        _issues.Clear();
        foreach (var issue in list) _issues.Add(issue);

        if (keep != null)
        {
            var match = _issues.FirstOrDefault(i => i.Id == keep.Id);
            if (match == null && ReferenceEquals(keep, _pendingIssue))
            {
                _issues.Insert(0, keep);
                match = keep;
            }
            IssueCombo.SelectedItem = match;
        }
        _pendingIssue = null;

        IssueStatus.Text = project == null && !mine
            ? "(pick a project, or type an issue #)"
            : $"({list.Count} open{(mine ? ", assigned to me" : "")})";
    }

    private void SelectIssue(RedmineIssue issue)
    {
        var existing = _issues.FirstOrDefault(i => i.Id == issue.Id);
        if (existing == null) { _issues.Insert(0, issue); existing = issue; }
        IssueCombo.SelectedItem = existing;
    }

    /// <summary>Copies project/task/activity from a previous entry into the form.</summary>
    private void FillFrom(int? issueId, string subject, int projectId, string projectName, int activityId)
    {
        var project = AppState.Projects.FirstOrDefault(p => p.Id == projectId);
        if (issueId is int id)
        {
            var issue = new RedmineIssue { Id = id, Subject = subject, Project = new IdName { Id = projectId, Name = projectName } };
            _pendingIssue = issue;
            SelectIssue(issue);
        }
        else
        {
            IssueCombo.SelectedItem = null;
            IssueCombo.Text = "";
        }

        if (!ReferenceEquals(ProjectCombo.SelectedItem, project)) ProjectCombo.SelectedItem = project; // reload keeps _pendingIssue
        else _pendingIssue = null;

        var activity = AppState.Activities.FirstOrDefault(a => a.Id == activityId);
        if (activity != null) ActivityCombo.SelectedItem = activity;

        HoursBox.Focus();
        HoursBox.SelectAll();
    }

    private void RecentGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (RecentGrid.SelectedItem is RecentTask t)
            FillFrom(t.IssueId, t.Subject, t.ProjectId, t.ProjectName, t.ActivityId);
    }

    private void DayGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (ItemsControl.ContainerFromElement(DayGrid, e.OriginalSource as DependencyObject) is DataGridRow { Item: TimeEntry t })
            CopyIntoForm(t);
    }

    private void CopyIntoForm(TimeEntry t)
    {
        FillFrom(t.Issue?.Id, t.Issue?.Name ?? "", t.Project.Id, t.Project.Name, t.Activity.Id);
        CommentBox.Text = t.Comments ?? "";
    }

    private void DayCopy_Click(object sender, RoutedEventArgs e)
    {
        if (DayGrid.SelectedItem is TimeEntry t) CopyIntoForm(t);
    }

    private void DayEdit_Click(object sender, RoutedEventArgs e)
    {
        var selected = DayGrid.SelectedItems.Cast<TimeEntry>().ToList();
        if (selected.Count != 1) { Ui.Error("Select a single entry in the day list to edit.", "Edit"); return; }
        EntryActions.Edit(selected[0], this); // on success, EntriesChanged refreshes the day list
    }

    private async void DayDelete_Click(object sender, RoutedEventArgs e) =>
        await EntryActions.DeleteAsync(DayGrid.SelectedItems.Cast<TimeEntry>().ToList());

    private void DayGrid_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Delete) { e.Handled = true; DayDelete_Click(sender, e); }
        else if (e.Key is Key.Enter or Key.F2) { e.Handled = true; DayEdit_Click(sender, e); }
    }

    // ---------- Date / hours helpers ----------

    private async void DatePick_SelectedDateChanged(object? sender, SelectionChangedEventArgs e) => await RefreshDayAsync();
    private void Today_Click(object sender, RoutedEventArgs e) => DatePick.SelectedDate = DateTime.Today;
    private void Yesterday_Click(object sender, RoutedEventArgs e) => DatePick.SelectedDate = DateTime.Today.AddDays(-1);
    private void PrevDay_Click(object sender, RoutedEventArgs e) => DatePick.SelectedDate = (DatePick.SelectedDate ?? DateTime.Today).AddDays(-1);
    private void NextDay_Click(object sender, RoutedEventArgs e) => DatePick.SelectedDate = (DatePick.SelectedDate ?? DateTime.Today).AddDays(1);

    private void QuickHours_Click(object sender, RoutedEventArgs e) => HoursBox.Text = (string)((Button)sender).Content;

    private void FillDay_Click(object sender, RoutedEventArgs e)
    {
        var rest = Math.Round(WorkdayHours - _dayTotal, 2);
        HoursBox.Text = rest > 0 ? rest.ToString("0.##", CultureInfo.InvariantCulture) : "";
        if (rest <= 0) ShowResult($"{_dayTotal:0.##} h already logged on this day.", Tone.Warning);
    }

    // ---------- Logging ----------

    private void UserControl_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control)
        {
            e.Handled = true;
            if (LogButton.IsEnabled) Log_Click(LogButton, new RoutedEventArgs());
        }
    }

    private async void Log_Click(object sender, RoutedEventArgs e)
    {
        if (!Ui.EnsureConnected()) return;

        var project = ProjectCombo.SelectedItem as RedmineProject;
        var issueId = (IssueCombo.SelectedItem as RedmineIssue)?.Id ?? IssueIdParser.TryParse(IssueCombo.Text);

        if (!string.IsNullOrWhiteSpace(IssueCombo.Text) && issueId == null)
        { ShowResult("Task: pick an issue from the list or type a number such as 1234.", Tone.Error); return; }
        if (issueId == null && project == null)
        { ShowResult("Pick a project or a task.", Tone.Error); return; }
        if (SelectedDay is not DateOnly day)
        { ShowResult("Pick a date.", Tone.Error); return; }
        if (!HoursParser.TryParse(HoursBox.Text, out var hours) || hours > 24)
        { ShowResult("Enter valid hours, for example 1.5, 1:30 or 90m.", Tone.Error); HoursBox.Focus(); return; }
        if (ActivityCombo.SelectedItem is not TimeEntryActivity activity)
        { ShowResult("Pick an activity.", Tone.Error); return; }

        var entry = new NewTimeEntry
        {
            IssueId = issueId,
            ProjectId = issueId == null ? project!.Id : null, // Redmine takes the project from the issue
            SpentOn = day,
            Hours = hours,
            ActivityId = activity.Id,
            Comments = string.IsNullOrWhiteSpace(CommentBox.Text) ? null : CommentBox.Text.Trim(),
        };

        LogButton.IsEnabled = false;
        try
        {
            var created = await AppState.Client!.CreateTimeEntryAsync(entry);
            if (IssueCombo.SelectedItem is RedmineIssue i) AppState.RememberIssue(i);

            var target = issueId is int id ? $"#{id}" : project!.Name;
            ShowResult($"✔ Logged {hours:0.##} h on {target} for {day:ddd dd MMM yyyy} (entry #{created.Id}).", Tone.Success);
            AppState.SetStatus($"Logged {hours:0.##} h on {target}");

            AppState.Settings.LastProjectId = project?.Id ?? created.Project.Id;
            AppState.SaveSettings();

            HoursBox.Clear();
            CommentBox.Clear();
            HoursBox.Focus();
            AppState.NotifyEntriesChanged();
        }
        catch (Exception ex)
        {
            ShowResult("Failed: " + ex.Message, Tone.Error);
        }
        finally
        {
            LogButton.IsEnabled = true;
        }
    }

    private void Clear_Click(object sender, RoutedEventArgs e)
    {
        IssueCombo.SelectedItem = null;
        IssueCombo.Text = "";
        HoursBox.Clear();
        CommentBox.Clear();
        ActivityCombo.SelectedItem = AppState.DefaultActivity;
        LogResultBorder.Visibility = Visibility.Collapsed;
    }

    private enum Tone { Success, Warning, Error }

    private void ShowResult(string text, Tone tone)
    {
        var (fg, bg) = tone switch
        {
            Tone.Success => ("SuccessBrush", "SuccessSoftBrush"),
            Tone.Warning => ("WarningBrush", "WarningSoftBrush"),
            _ => ("DangerBrush", "DangerSoftBrush"),
        };
        LogResult.SetResourceReference(TextBlock.ForegroundProperty, fg);
        LogResultBorder.SetResourceReference(Border.BackgroundProperty, bg);
        LogResult.Text = text;
        LogResultBorder.Visibility = Visibility.Visible;
    }

    // ---------- Side panels ----------

    private async Task RefreshSideAsync()
    {
        await RefreshDayAsync();
        await RefreshRecentAsync();
    }

    private async Task RefreshDayAsync()
    {
        if (!AppState.IsConnected || SelectedDay is not DateOnly day) return;
        var version = ++_dayVersion;
        DayTitle.Text = $"{day:dddd, dd MMM yyyy}";
        try
        {
            var entries = await AppState.Client!.GetMyTimeEntriesAsync(day, day);
            await AppState.FillIssueSubjectsAsync(entries);
            if (version != _dayVersion) return;
            _dayTotal = entries.Sum(x => x.Hours);
            DayGrid.ItemsSource = entries;
            DayTotalRun.Text = _dayTotal.ToString("0.##");
            DayProgress.Value = Math.Min(_dayTotal, WorkdayHours);
            DayProgress.SetResourceReference(ForegroundProperty, _dayTotal >= WorkdayHours ? "SuccessBrush" : "AccentBrush");
        }
        catch (Exception ex)
        {
            if (version == _dayVersion) DayTitle.Text = "Could not load entries: " + ex.Message;
        }
    }

    private async Task RefreshRecentAsync()
    {
        if (!AppState.IsConnected) return;
        try
        {
            var today = DateOnly.FromDateTime(DateTime.Today);
            var entries = await AppState.Client!.GetMyTimeEntriesAsync(today.AddDays(-45), today.AddDays(7));
            await AppState.FillIssueSubjectsAsync(entries);

            RecentGrid.ItemsSource = entries
                .GroupBy(x => x.Issue != null ? (x.Issue.Id, 0) : (0, x.Project.Id))
                .Select(g =>
                {
                    var last = g.OrderByDescending(x => x.SpentOn).ThenByDescending(x => x.CreatedOn).First();
                    return new RecentTask
                    {
                        IssueId = last.Issue?.Id,
                        Subject = last.Issue?.Name ?? "",
                        ProjectId = last.Project.Id,
                        ProjectName = last.Project.Name,
                        ActivityId = last.Activity.Id,
                        ActivityName = last.Activity.Name,
                        LastSpentOn = last.SpentOn,
                        TotalHours = g.Sum(x => x.Hours),
                    };
                })
                .OrderByDescending(t => t.LastSpentOn)
                .Take(30)
                .ToList();
        }
        catch (Exception ex)
        {
            AppState.SetStatus("Could not load recent tasks: " + ex.Message);
        }
    }
}
