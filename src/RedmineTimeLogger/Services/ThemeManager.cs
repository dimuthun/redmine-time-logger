using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Win32;

namespace RedmineTimeLogger.Services;

/// <summary>
/// Switches between the light and dark palettes by swapping the Colors.*.xaml dictionary in the application
/// resources. All brushes are referenced with DynamicResource, so open windows update immediately.
/// </summary>
public static class ThemeManager
{
    private const string PaletteFolder = "/Themes/Colors.";

    public static bool IsDark { get; private set; }

    public static event Action? ThemeChanged;

    /// <summary>Applies the saved theme, or Windows' app theme if the user hasn't chosen one yet.</summary>
    public static void Initialize()
    {
        var saved = AppState.Settings.Theme;
        var dark = saved is null ? WindowsPrefersDark() : saved.Equals("Dark", StringComparison.OrdinalIgnoreCase);
        Apply(dark, save: false);
    }

    /// <summary>Flips the theme and remembers the choice.</summary>
    public static void Toggle() => Apply(!IsDark, save: true);

    public static void Apply(bool dark, bool save)
    {
        var app = Application.Current;
        if (app is null) return;

        var dictionaries = app.Resources.MergedDictionaries;
        var palette = new ResourceDictionary
        {
            Source = new Uri($"pack://application:,,,/RedmineTimeLogger;component/Themes/Colors.{(dark ? "Dark" : "Light")}.xaml"),
        };
        var current = dictionaries.FirstOrDefault(d => d.Source?.OriginalString.Contains(PaletteFolder, StringComparison.OrdinalIgnoreCase) == true
                                                       || d.Source?.OriginalString.StartsWith("Themes/Colors.", StringComparison.OrdinalIgnoreCase) == true);
        if (current != null) dictionaries[dictionaries.IndexOf(current)] = palette;
        else dictionaries.Insert(0, palette);

        IsDark = dark;
        foreach (Window window in app.Windows) ApplyTitleBar(window);

        if (save)
        {
            AppState.Settings.Theme = dark ? "Dark" : "Light";
            AppState.SaveSettings();
        }
        ThemeChanged?.Invoke();
    }

    /// <summary>Gives the window a dark or light Windows title bar to match (Windows 10 20H1+ / 11; ignored elsewhere).</summary>
    public static void ApplyTitleBar(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return; // not shown yet: call again from SourceInitialized
        var value = IsDark ? 1 : 0;
        if (DwmSetWindowAttribute(hwnd, DwmUseImmersiveDarkMode, ref value, sizeof(int)) != 0)
            DwmSetWindowAttribute(hwnd, DwmUseImmersiveDarkModeBefore20H1, ref value, sizeof(int));
    }

    private static bool WindowsPrefersDark()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int light && light == 0;
        }
        catch (Exception) { return false; }
    }

    private const int DwmUseImmersiveDarkMode = 20;
    private const int DwmUseImmersiveDarkModeBefore20H1 = 19;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
