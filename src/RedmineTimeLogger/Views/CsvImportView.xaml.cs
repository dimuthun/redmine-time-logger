using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using RedmineTimeLogger.Models;
using RedmineTimeLogger.Services;

namespace RedmineTimeLogger.Views;

public partial class CsvImportView : UserControl
{
    private readonly ObservableCollection<CsvImportRow> _rows = [];
    private CancellationTokenSource? _cts;

    public CsvImportView()
    {
        InitializeComponent();
        RowsGrid.ItemsSource = _rows;
        UpdateSummary();
    }

    private async void Open_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Filter = "CSV files (*.csv)|*.csv|All files (*.*)|*.*" };
        if (dlg.ShowDialog() != true) return;
        try
        {
            var rows = CsvService.Load(dlg.FileName);
            _rows.Clear();
            foreach (var r in rows) _rows.Add(r);
            FileText.Text = $"{dlg.FileName} ({rows.Count} rows)";
        }
        catch (Exception ex)
        {
            Ui.Error(ex.Message, "Could not read CSV");
            return;
        }
        await ValidateAsync();
    }

    private void Template_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog { Filter = "CSV files (*.csv)|*.csv", FileName = "redmine-time-template.csv" };
        if (dlg.ShowDialog() != true) return;
        try
        {
            CsvService.WriteTemplate(dlg.FileName, AppState.Activities);
            AppState.SetStatus("Template saved to " + dlg.FileName);
        }
        catch (Exception ex)
        {
            Ui.Error(ex.Message, "Could not save template");
        }
    }

    private async void Validate_Click(object sender, RoutedEventArgs e) => await ValidateAsync();

    /// <summary>Local checks, then a lookup of existing Redmine entries to flag duplicates.</summary>
    private async Task<bool> ValidateAsync()
    {
        RowsGrid.CommitEdit(DataGridEditingUnit.Row, true);
        if (_rows.Count == 0) return false;
        if (!Ui.EnsureConnected()) return false;

        CsvService.Validate(_rows, AppState.AllProjects, AppState.Activities, AppState.DefaultActivity);

        var dates = _rows.Where(r => r.Status == ImportStatus.Valid).Select(r => r.SpentOn!.Value).ToList();
        if (dates.Count > 0)
        {
            SetBusy(true);
            SummaryText.Text = "Checking Redmine for entries that are already logged…";
            try
            {
                var existing = await AppState.Client!.GetMyTimeEntriesAsync(dates.Min(), dates.Max());
                CsvService.MarkDuplicates(_rows, existing);
            }
            catch (Exception ex)
            {
                Ui.Error("Could not check for existing entries: " + ex.Message, "Duplicate check");
            }
            finally
            {
                SetBusy(false);
            }
        }
        UpdateSummary();
        return true;
    }

    private async void Import_Click(object sender, RoutedEventArgs e)
    {
        if (_rows.Count == 0) { Ui.Error("Open a CSV file first.", "Import"); return; }
        if (!await ValidateAsync()) return;

        var skipDuplicates = SkipDuplicatesCheck.IsChecked == true;
        var toImport = _rows.Where(r => r.Include &&
            (r.Status == ImportStatus.Valid || (!skipDuplicates && r.Status == ImportStatus.Duplicate))).ToList();

        if (toImport.Count == 0)
        {
            MessageBox.Show("There are no valid rows to import.", "Import", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var errors = _rows.Count(r => r.Include && r.Status == ImportStatus.Error);
        var msg = $"Log {toImport.Count} time entries ({toImport.Sum(r => r.Hours ?? 0):0.##} h) to Redmine?";
        if (errors > 0) msg += $"\n\n{errors} row(s) with errors will be skipped.";
        if (!Ui.Confirm(msg, "Import time entries")) return;

        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        SetBusy(true);
        Progress.Maximum = toImport.Count;
        Progress.Value = 0;
        int ok = 0, failed = 0;
        try
        {
            foreach (var row in toImport)
            {
                token.ThrowIfCancellationRequested();
                SummaryText.Text = $"Importing {ok + failed + 1} of {toImport.Count}…";
                try
                {
                    var created = await AppState.Client!.CreateTimeEntryAsync(new NewTimeEntry
                    {
                        IssueId = row.IssueId,
                        ProjectId = row.IssueId == null ? row.ProjectId : null,
                        SpentOn = row.SpentOn!.Value,
                        Hours = row.Hours!.Value,
                        ActivityId = row.ActivityId,
                        Comments = string.IsNullOrWhiteSpace(row.Comment) ? null : row.Comment.Trim(),
                    }, token);
                    row.Status = ImportStatus.Imported;
                    row.Message = $"Created entry #{created.Id}";
                    ok++;
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    row.Status = ImportStatus.Failed;
                    row.Message = ex.Message;
                    failed++;
                }
                Progress.Value++;
            }
        }
        catch (OperationCanceledException) { /* user cancelled */ }
        finally
        {
            var cancelled = token.IsCancellationRequested;
            _cts.Dispose();
            _cts = null;
            SetBusy(false);
            UpdateSummary();
            if (ok > 0) AppState.NotifyEntriesChanged();

            var result = $"Imported {ok} entr{(ok == 1 ? "y" : "ies")}." +
                         (failed > 0 ? $"\n{failed} failed. See the Message column. Fix them, then import again." : "") +
                         (cancelled ? "\nImport was cancelled." : "");
            AppState.SetStatus(result.Replace("\n", " "));
            MessageBox.Show(result, "Import finished", MessageBoxButton.OK,
                failed > 0 ? MessageBoxImage.Warning : MessageBoxImage.Information);
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => _cts?.Cancel();

    private void SetBusy(bool busy)
    {
        OpenButton.IsEnabled = ValidateButton.IsEnabled = ImportButton.IsEnabled = !busy;
        CancelButton.IsEnabled = busy && _cts != null;
        RowsGrid.IsReadOnly = busy;
        Progress.Visibility = busy && _cts != null ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateSummary()
    {
        if (_rows.Count == 0)
        {
            SummaryText.Text = "Open a CSV file to get started, or save a template to fill in.";
            return;
        }
        int Count(ImportStatus s) => _rows.Count(r => r.Status == s);
        var validHours = _rows.Where(r => r.Status == ImportStatus.Valid && r.Include).Sum(r => r.Hours ?? 0);
        var days = _rows.Where(r => r.SpentOn != null && r.Status != ImportStatus.Error).Select(r => r.SpentOn).Distinct().Count();
        SummaryText.Text = $"{_rows.Count} rows across {days} days · {Count(ImportStatus.Valid)} ready ({validHours:0.##} h) · " +
                           $"{Count(ImportStatus.Error)} errors · {Count(ImportStatus.Duplicate)} already logged · " +
                           $"{Count(ImportStatus.Imported)} imported · {Count(ImportStatus.Failed)} failed";
    }
}
