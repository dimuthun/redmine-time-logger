using System.Globalization;
using System.Windows;
using RedmineTimeLogger.Models;
using RedmineTimeLogger.Services;

namespace RedmineTimeLogger.Views;

/// <summary>Dialog that edits one time entry. Saves through the API and closes with DialogResult = true on success.</summary>
public partial class EditEntryWindow : Window
{
    private readonly TimeEntry _entry;

    public TimeEntry? Updated { get; private set; }

    public EditEntryWindow(TimeEntry entry)
    {
        InitializeComponent();
        _entry = entry;

        HeaderText.Text = $"Edit time entry #{entry.Id}";
        SubHeaderText.Text = $"Logged on {entry.SpentOn:dddd, dd MMM yyyy} in {entry.Project.Name}";

        DatePick.SelectedDate = entry.SpentOn.ToDateTime(TimeOnly.MinValue);
        IssueBox.Text = entry.Issue is null ? "" : $"#{entry.Issue.Id}";
        IssueSubjectText.Text = string.IsNullOrEmpty(entry.Issue?.Name) ? "" : entry.Issue!.Name;
        IssueSubjectText.Visibility = IssueSubjectText.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        HoursBox.Text = entry.Hours.ToString("0.##", CultureInfo.InvariantCulture);
        CommentBox.Text = entry.Comments ?? "";

        // The entry's own project/activity may not be in the pickers (filtered list or inactive activity), so add them.
        var projects = AppState.AllProjects.ToList();
        var project = projects.FirstOrDefault(p => p.Id == entry.Project.Id);
        if (project == null)
        {
            project = new RedmineProject { Id = entry.Project.Id, Name = entry.Project.Name, FullName = entry.Project.Name };
            projects.Insert(0, project);
        }
        ProjectCombo.ItemsSource = projects;
        ProjectCombo.SelectedItem = project;

        var activities = AppState.Activities.ToList();
        var activity = activities.FirstOrDefault(a => a.Id == entry.Activity.Id);
        if (activity == null)
        {
            activity = new TimeEntryActivity { Id = entry.Activity.Id, Name = entry.Activity.Name };
            activities.Insert(0, activity);
        }
        ActivityCombo.ItemsSource = activities;
        ActivityCombo.SelectedItem = activity;

        SourceInitialized += (_, _) => ThemeManager.ApplyTitleBar(this);
        Loaded += (_, _) => { HoursBox.Focus(); HoursBox.SelectAll(); };
    }

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        ErrorBorder.Visibility = Visibility.Collapsed;

        if (DatePick.SelectedDate is not DateTime date) { ShowError("Pick a date."); return; }

        int? issueId = null;
        if (!string.IsNullOrWhiteSpace(IssueBox.Text))
        {
            issueId = IssueIdParser.TryParse(IssueBox.Text);
            if (issueId == null) { ShowError("Task: enter an issue number such as 1234, or leave it empty."); IssueBox.Focus(); return; }
        }
        var project = ProjectCombo.SelectedItem as RedmineProject;
        if (issueId == null && project == null) { ShowError("Enter a task, or pick a project."); return; }
        if (!HoursParser.TryParse(HoursBox.Text, out var hours) || hours > 24)
        { ShowError("Enter valid hours, for example 1.5, 1:30 or 90m."); HoursBox.Focus(); return; }
        if (ActivityCombo.SelectedItem is not TimeEntryActivity activity) { ShowError("Pick an activity."); return; }

        var change = new NewTimeEntry
        {
            IssueId = issueId,
            ProjectId = issueId == null ? project!.Id : null,
            SpentOn = DateOnly.FromDateTime(date),
            Hours = hours,
            ActivityId = activity.Id,
            Comments = CommentBox.Text.Trim(),
        };

        SaveButton.IsEnabled = false;
        try
        {
            Updated = await AppState.Client!.UpdateTimeEntryAsync(_entry.Id, change);
            DialogResult = true;
        }
        catch (Exception ex)
        {
            ShowError(ex.Message);
        }
        finally
        {
            SaveButton.IsEnabled = true;
        }
    }

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorBorder.Visibility = Visibility.Visible;
    }
}
