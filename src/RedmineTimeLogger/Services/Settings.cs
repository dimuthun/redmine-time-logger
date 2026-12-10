using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace RedmineTimeLogger.Services;

public class AppSettings
{
    private static readonly byte[] Entropy = "RedmineTimeLogger.v1"u8.ToArray();

    public string BaseUrl { get; set; } = "";
    /// <summary>API key encrypted with Windows DPAPI (current user scope).</summary>
    public string? ProtectedApiKey { get; set; }
    public int? DefaultActivityId { get; set; }
    public int? LastProjectId { get; set; }
    public bool OnlyMyProjects { get; set; } = true;
    public bool OnlyMyIssues { get; set; } = true;
    /// <summary>"Light" or "Dark"; null until the user picks one (then Windows' app theme is used).</summary>
    public string? Theme { get; set; }

    [JsonIgnore]
    public bool IsConfigured => !string.IsNullOrWhiteSpace(BaseUrl) && !string.IsNullOrEmpty(ProtectedApiKey);

    public string GetApiKey()
    {
        if (string.IsNullOrEmpty(ProtectedApiKey)) return "";
        try
        {
            var bytes = ProtectedData.Unprotect(Convert.FromBase64String(ProtectedApiKey), Entropy, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(bytes);
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            return ""; // settings copied from another user/machine
        }
    }

    public void SetApiKey(string apiKey)
    {
        ProtectedApiKey = string.IsNullOrWhiteSpace(apiKey)
            ? null
            : Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(apiKey.Trim()), Entropy, DataProtectionScope.CurrentUser));
    }
}

public static class SettingsService
{
    /// <summary>%APPDATA%\RedmineTimeLogger, or REDMINE_TIME_LOGGER_SETTINGS_DIR when set (keeps tests away from real settings).</summary>
    private static readonly string Folder =
        Environment.GetEnvironmentVariable("REDMINE_TIME_LOGGER_SETTINGS_DIR") is { Length: > 0 } dir
            ? dir
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RedmineTimeLogger");

    private static string FilePath => Path.Combine(Folder, "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new AppSettings();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { }
        return new AppSettings();
    }

    public static void Save(AppSettings settings)
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }));
    }
}
