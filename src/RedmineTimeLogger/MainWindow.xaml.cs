using System.Windows;
using RedmineTimeLogger.Services;

namespace RedmineTimeLogger;

public partial class MainWindow : Window
{
    private const string MoonGlyph = ""; // shown in light mode: "switch to dark"
    private const string SunGlyph = "";  // shown in dark mode: "switch to light"

    public MainWindow()
    {
        InitializeComponent();
        AppState.StatusChanged += message => StatusText.Text = message;
        AppState.Connected += () => SetConnection(true, $"{AppState.CurrentUser!.FullName} · {AppState.Client!.BaseUri.Host}");
        AppState.ConnectionFailed += _ => SetConnection(false, "Connection failed");
        ThemeManager.ThemeChanged += UpdateThemeButton;
        SourceInitialized += (_, _) => ThemeManager.ApplyTitleBar(this);
        UpdateThemeButton();
        Loaded += async (_, _) => await ConnectOnStartupAsync();
    }

    private void ThemeButton_Click(object sender, RoutedEventArgs e) => ThemeManager.Toggle();

    private void UpdateThemeButton()
    {
        ThemeGlyph.Text = ThemeManager.IsDark ? SunGlyph : MoonGlyph;
        ThemeButton.ToolTip = ThemeManager.IsDark ? "Switch to light theme" : "Switch to dark theme";
    }

    private void SetConnection(bool ok, string text)
    {
        ConnDot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, ok ? "SuccessBrush" : "DangerBrush");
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
