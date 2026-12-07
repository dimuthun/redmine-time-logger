using System.Windows;
using System.Windows.Media;
using RedmineTimeLogger.Services;

namespace RedmineTimeLogger;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        AppState.StatusChanged += message => StatusText.Text = message;
        AppState.Connected += () => SetConnection(true, $"{AppState.CurrentUser!.FullName} · {AppState.Client!.BaseUri.Host}");
        AppState.ConnectionFailed += _ => SetConnection(false, "Connection failed");
        Loaded += async (_, _) => await ConnectOnStartupAsync();
    }

    private void SetConnection(bool ok, string text)
    {
        ConnDot.Fill = (Brush)FindResource(ok ? "SuccessBrush" : "DangerBrush");
        ConnText.Text = text;
    }

    private async Task ConnectOnStartupAsync()
    {
        if (!AppState.Settings.IsConfigured)
        {
            Tabs.SelectedItem = SettingsTab;
            AppState.SetStatus("Not configured. Enter your Redmine URL and API key.");
            return;
        }
        try
        {
            await AppState.ConnectAsync();
        }
        catch (Exception ex)
        {
            AppState.SetStatus("Connection failed: " + ex.Message);
            Tabs.SelectedItem = SettingsTab;
        }
    }
}
