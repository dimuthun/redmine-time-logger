using System.Windows;
using RedmineTimeLogger.Models;
using RedmineTimeLogger.Services;

namespace RedmineTimeLogger.Views;

/// <summary>Edit and delete actions shared by the Log Time and My Entries tabs.</summary>
public static class EntryActions
{
    /// <summary>Opens the edit dialog. Returns true if the entry was changed (views refresh via EntriesChanged).</summary>
    public static bool Edit(TimeEntry entry, DependencyObject owner)
    {
        if (!Ui.EnsureConnected()) return false;
        var dialog = new EditEntryWindow(entry) { Owner = Window.GetWindow(owner) };
        if (dialog.ShowDialog() != true) return false;

        AppState.SetStatus($"Updated entry #{entry.Id}");
        AppState.NotifyEntriesChanged();
        return true;
    }

    /// <summary>Asks for confirmation, then deletes. Returns true if anything was deleted.</summary>
    public static async Task<bool> DeleteAsync(IReadOnlyList<TimeEntry> entries)
    {
        if (entries.Count == 0) { Ui.Error("Select one or more entries first.", "Delete"); return false; }
        if (!Ui.EnsureConnected()) return false;

        var what = entries.Count == 1
            ? $"this time entry ({entries[0].Hours:0.##} h on {entries[0].SpentOn:ddd dd MMM}{(entries[0].Issue is { } i ? $", #{i.Id}" : "")})"
            : $"{entries.Count} time entries ({entries.Sum(x => x.Hours):0.##} h)";
        if (!Ui.Confirm($"Delete {what} from Redmine?\n\nThis cannot be undone.", "Delete time entries"))
            return false;

        var failed = new List<string>();
        var deleted = 0;
        foreach (var entry in entries)
        {
            try { await AppState.Client!.DeleteTimeEntryAsync(entry.Id); deleted++; }
            catch (Exception ex) { failed.Add($"#{entry.Id}: {ex.Message}"); }
        }

        if (deleted > 0) AppState.NotifyEntriesChanged(); // refreshes both tabs
        if (failed.Count > 0) Ui.Error("Some entries could not be deleted:\n" + string.Join("\n", failed), "Delete");
        else AppState.SetStatus($"Deleted {deleted} entr{(deleted == 1 ? "y" : "ies")}");
        return deleted > 0;
    }
}
