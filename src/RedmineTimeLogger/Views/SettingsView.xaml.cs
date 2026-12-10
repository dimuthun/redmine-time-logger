using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using RedmineTimeLogger.Models;
using RedmineTimeLogger.Services;

namespace RedmineTimeLogger.Views;

public partial class SettingsView : UserControl
{
    private bool _suppress;

    public SettingsView()
    {
        InitializeComponent();
        var s = AppState.Settings;
        UrlBox.Text = s.BaseUrl;
        ApiKeyBox.Password = s.GetApiKey();
        OnlyMyProjectsCheck.IsChecked = s.OnlyMyProjects;
        var version = typeof(SettingsView).Assembly
            .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            .OfType<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion;
        VersionRun.Text = version is null ? "" : $"  v{version}";
        AppState.Connected += OnConnected;
    }

    private void OnConnected()
    {
        _suppress = true;
        DefaultActivityCombo.ItemsSource = AppState.Activities;
        DefaultActivityCombo.SelectedItem = AppState.DefaultActivity;
        DefaultActivityCombo.IsEnabled = true;
        _suppress = false;

        ShowResult($"✔ Connected as {AppState.CurrentUser!.FullName} ({AppState.CurrentUser.Login}). " +
                   $"{AppState.Projects.Count} projects, {AppState.Activities.Count} activities.", "SuccessBrush", "SuccessSoftBrush");
    }

    private void ShowResult(string text, string fgKey, string bgKey)
    {
        ConnectResult.Text = text;
        ConnectResult.SetResourceReference(TextBlock.ForegroundProperty, fgKey);
        ConnectResultBorder.SetResourceReference(Border.BackgroundProperty, bgKey);
        ConnectResultBorder.Visibility = Visibility.Visible;
    }

    private async void Connect_Click(object sender, RoutedEventArgs e)
    {
        var url = UrlBox.Text.Trim();
        if (url.Length == 0 || ApiKeyBox.Password.Trim().Length == 0)
        {
            Ui.Error("Enter both the Redmine URL and your API key.");
            return;
        }
        if (!url.Contains("://")) url = "https://" + url;
        UrlBox.Text = url;

        var s = AppState.Settings;
        s.BaseUrl = url;
        s.SetApiKey(ApiKeyBox.Password);
        s.OnlyMyProjects = OnlyMyProjectsCheck.IsChecked == true;
        AppState.SaveSettings();

        ConnectButton.IsEnabled = false;
        ShowResult("Connecting…", "TextSecondaryBrush", "InfoSoftBrush");
        try
        {
            await AppState.ConnectAsync(); // OnConnected updates the result text
        }
        catch (Exception ex)
        {
            ShowResult("Connection failed: " + ex.Message, "DangerBrush", "DangerSoftBrush");
            AppState.SetStatus("Connection failed");
        }
        finally
        {
            ConnectButton.IsEnabled = true;
        }
    }

    private void DefaultActivityCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppress || DefaultActivityCombo.SelectedItem is not TimeEntryActivity a) return;
        AppState.Settings.DefaultActivityId = a.Id;
        AppState.SaveSettings();
    }
}
