using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using RedmineTimeLogger.Models;
using RedmineTimeLogger.Services;

namespace RedmineTimeLogger.Views;

public partial class EntriesView : UserControl
{
    private List<TimeEntry> _entries = [];
    private DateOnly _from, _to;
    private bool _loadedOnce;

    public EntriesView()
    {
        InitializeComponent();
        GroupByCombo.ItemsSource = new[] { "Day", "Project", "Task", "Project + Day" };
        GroupByCombo.SelectedIndex = 0;
        ApplyPreset("thismonth");
        AppState.Connected += async () => { RefreshProjects(); await LoadAsync(); };
        AppState.EntriesChanged += async () => { if (_loadedOnce) await LoadAsync(); };
    }

    private void RefreshProjects()
    {
        var all = new RedmineProject { Id = 0, FullName = "All projects" };
        ProjectFilter.ItemsSource = new[] { all }.Concat(AppState.Projects).ToList();
        ProjectFilter.SelectedIndex = 0;
    }

    private async void Preset_Click(object sender, RoutedEventArgs e)
    {
        ApplyPreset((string)((Button)sender).Tag);
        if (Ui.EnsureConnected()) await LoadAsync();
    }

    private void ApplyPreset(string preset)
    {
        var today = DateTime.Today;
        var weekStart = today.AddDays(-(((int)today.DayOfWeek + 6) % 7)); // Monday
        var monthStart = new DateTime(today.Year, today.Month, 1);
        (DateTime from, DateTime to) = preset switch
        {
            "today" => (today, today),
            "yesterday" => (today.AddDays(-1), today.AddDays(-1)),
            "thisweek" => (weekStart, weekStart.AddDays(6)),
            "lastweek" => (weekStart.AddDays(-7), weekStart.AddDays(-1)),
            "lastmonth" => (monthStart.AddMonths(-1), monthStart.AddDays(-1)),
            _ => (monthStart, monthStart.AddMonths(1).AddDays(-1)),
        };
        FromPick.SelectedDate = from;
        ToPick.SelectedDate = to;
    }

    private async void Load_Click(object sender, RoutedEventArgs e)
    {
        if (Ui.EnsureConnected()) await LoadAsync();
    }

    private async Task LoadAsync()
    {
        if (!AppState.IsConnected) return;
        if (FromPick.SelectedDate is not DateTime f || ToPick.SelectedDate is not DateTime t)
        {
            Ui.Error("Pick both From and To dates.");
            return;
        }
        if (t < f) (f, t) = (t, f);
        _from = DateOnly.FromDateTime(f);
        _to = DateOnly.FromDateTime(t);
        int? projectId = ProjectFilter.SelectedItem is RedmineProject { Id: > 0 } p ? p.Id : null;

        LoadButton.IsEnabled = false;
        AppState.SetStatus("Loading time entries…");
        try
        {
            var list = await AppState.Client!.GetMyTimeEntriesAsync(_from, _to, projectId);
            await AppState.FillIssueSubjectsAsync(list);
            _entries = list.OrderBy(x => x.SpentOn).ThenBy(x => x.Project.Name).ThenBy(x => x.Id).ToList();
            _loadedOnce = true;
            BuildSummary();
            AppState.SetStatus($"Loaded {_entries.Count} entries ({_from:dd MMM} – {_to:dd MMM yyyy})");
        }
        catch (Exception ex)
        {
            Ui.Error(ex.Message, "Could not load time entries");
            AppState.SetStatus("Loading failed");
        }
        finally
        {
            LoadButton.IsEnabled = true;
        }
    }

    private void GroupByCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadedOnce) BuildSummary();
    }

    private void BuildSummary()
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        List<SummaryRow> rows;

        switch (GroupByCombo.SelectedIndex)
        {
            case 1: // Project
                rows = _entries.GroupBy(x => x.Project.Id)
                    .Select(g => new SummaryRow
                    {
                        Label = g.First().Project.Name,
                        Hours = g.Sum(x => x.Hours),
                        Count = g.Count(),
                        Match = x => x.Project.Id == g.Key,
                    })
                    .OrderByDescending(r => r.Hours).ToList();
                break;

            case 2: // Task
                rows = _entries.GroupBy(x => (IssueId: x.Issue?.Id ?? 0, ProjectId: x.Issue == null ? x.Project.Id : 0))
                    .Select(g => new SummaryRow
                    {
                        Label = g.Key.IssueId != 0 ? g.First().IssueDisplay : $"(no issue) {g.First().Project.Name}",
                        Hours = g.Sum(x => x.Hours),
                        Count = g.Count(),
                        Match = x => g.Key.IssueId != 0 ? x.Issue?.Id == g.Key.IssueId : x.Issue == null && x.Project.Id == g.Key.ProjectId,
                    })
                    .OrderByDescending(r => r.Hours).ToList();
                break;

            case 3: // Project + Day
                rows = _entries.GroupBy(x => (x.SpentOn, x.Project.Id))
                    .Select(g => new SummaryRow
                    {
                        Label = $"{g.Key.SpentOn:ddd dd MMM} · {g.First().Project.Name}",
                        Hours = g.Sum(x => x.Hours),
                        Count = g.Count(),
                        IsWeekend = IsWeekend(g.Key.SpentOn),
                        Match = x => x.SpentOn == g.Key.SpentOn && x.Project.Id == g.Key.Id,
                    })
                    .ToList();
                break;

            default: // Day, including empty days so gaps stand out
                rows = [];
                for (var d = _from; d <= _to; d = d.AddDays(1))
                {
                    var day = d;
                    var dayEntries = _entries.Where(x => x.SpentOn == day).ToList();
                    var hours = dayEntries.Sum(x => x.Hours);
                    rows.Add(new SummaryRow
                    {
                        Label = day.ToString("ddd, dd MMM yyyy"),
                        Hours = hours,
                        Count = dayEntries.Count,
                        IsWeekend = IsWeekend(day),
                        IsMissing = hours == 0 && !IsWeekend(day) && day <= today,
                        Match = x => x.SpentOn == day,
                    });
                }
                break;
        }

        SummaryGrid.ItemsSource = rows;
        ShowDetails(_entries, null);

        var total = _entries.Sum(x => x.Hours);
        var daysLogged = _entries.Select(x => x.SpentOn).Distinct().Count();
        var missing = 0;
        for (var d = _from; d <= _to && d <= today; d = d.AddDays(1))
            if (!IsWeekend(d) && _entries.All(x => x.SpentOn != d)) missing++;

        TotalHoursText.Text = $"{total:0.##} h";
        EntryCountText.Text = _entries.Count.ToString();
        DaysLoggedText.Text = daysLogged.ToString();
        AverageText.Text = daysLogged > 0 ? $"{total / daysLogged:0.#} h" : "–";
        MissingText.Text = missing.ToString();
        MissingText.SetResourceReference(TextBlock.ForegroundProperty, missing > 0 ? "DangerBrush" : "SuccessBrush");
    }

    private void SummaryGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var selected = SummaryGrid.SelectedItems.Cast<SummaryRow>().ToList();
        if (selected.Count == 0) ShowDetails(_entries, null);
        else ShowDetails(_entries.Where(x => selected.Any(s => s.Match(x))).ToList(),
                         selected.Count == 1 ? selected[0].Label : $"{selected.Count} groups");
    }

    private void ShowDetails(List<TimeEntry> entries, string? label)
    {
        DetailGrid.ItemsSource = entries;
        var hours = entries.Sum(x => x.Hours);
        DetailHeader.Text = label == null
            ? $"All entries: {entries.Count}, {hours:0.##} h"
            : $"{label}: {entries.Count} entries, {hours:0.##} h";
    }

    private void ShowAll_Click(object sender, RoutedEventArgs e) => SummaryGrid.UnselectAll();

    private void Export_Click(object sender, RoutedEventArgs e)
    {
        var entries = (DetailGrid.ItemsSource as IEnumerable<TimeEntry>)?.ToList() ?? [];
        if (entries.Count == 0) { Ui.Error("There are no entries to export.", "Export"); return; }

        var dlg = new SaveFileDialog
        {
            Filter = "CSV files (*.csv)|*.csv",
            FileName = $"redmine-time-{_from:yyyy-MM-dd}_to_{_to:yyyy-MM-dd}.csv",
        };
        if (dlg.ShowDialog() != true) return;
        try
        {
            CsvService.Export(dlg.FileName, entries);
            AppState.SetStatus($"Exported {entries.Count} entries to {dlg.FileName}");
        }
        catch (Exception ex)
        {
            Ui.Error(ex.Message, "Export failed");
        }
    }

    private void Edit_Click(object sender, RoutedEventArgs e) => EditSelected();

    private void EditSelected()
    {
        var selected = DetailGrid.SelectedItems.Cast<TimeEntry>().ToList();
        if (selected.Count != 1) { Ui.Error("Select a single entry to edit.", "Edit"); return; }
        EntryActions.Edit(selected[0], this); // on success, EntriesChanged reloads this view
    }

    private void DetailGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        // only react to double-clicks on a row, not on headers or the scrollbar
        if (ItemsControl.ContainerFromElement(DetailGrid, e.OriginalSource as DependencyObject) is DataGridRow { Item: TimeEntry entry })
            EntryActions.Edit(entry, this);
    }

    private void DetailGrid_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Delete) { e.Handled = true; Delete_Click(sender, e); }
        else if (e.Key is Key.Enter or Key.F2) { e.Handled = true; EditSelected(); }
    }

    private async void Delete_Click(object sender, RoutedEventArgs e)
    {
        var selected = DetailGrid.SelectedItems.Cast<TimeEntry>().ToList();
        DeleteButton.IsEnabled = false;
        try { await EntryActions.DeleteAsync(selected); } // on success, EntriesChanged reloads this view
        finally { DeleteButton.IsEnabled = true; }
    }

    private static bool IsWeekend(DateOnly d) => d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
}
