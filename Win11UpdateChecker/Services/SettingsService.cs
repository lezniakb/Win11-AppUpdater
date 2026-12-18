using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Win11UpdateChecker.Models;

namespace Win11UpdateChecker.Services;

public sealed class SettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public string ConfigDirectory { get; }
    public string SettingsFilePath { get; }

    public SettingsService()
    {
        ConfigDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Win11UpdateChecker");
        Directory.CreateDirectory(ConfigDirectory);
        SettingsFilePath = Path.Combine(ConfigDirectory, "settings.json");
    }

    public AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsFilePath))
            {
                var json = File.ReadAllText(SettingsFilePath);
                var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                if (loaded is not null)
                {
                    loaded.AdditionalScanFolders ??= new List<string> { @"C:\Tools", @"E:\Software" };
                    loaded.ExcludedAppIds ??= new List<string>();
                    loaded.CustomMonitoredApps ??= new List<AppEntry>();
                    loaded.RemovedDefaultAppIds ??= new List<string>();
                    loaded.ExtraExcludedFolders ??= new List<string>();
                    loaded.RecommendedAppIds ??= new List<string>();
                    loaded.CustomRecommendedApps ??= new List<CatalogApp>();
                    loaded.RemovedRecommendedIds ??= new List<string>();
                    loaded.RemovedInstallMeIds ??= new List<string>();
                    loaded.CustomInstallMeApps ??= new List<InstallMeItem>();
                    loaded.PinnedAppIds ??= new List<string>();
                    loaded.ManualConfigBackedUpIds ??= new List<string>();
                    loaded.SkippedAppVersions = loaded.SkippedAppVersions is null
                        ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                        : new Dictionary<string, string>(loaded.SkippedAppVersions, StringComparer.OrdinalIgnoreCase);
                    if (loaded.PortableBackupRetentionCount <= 0)
                        loaded.PortableBackupRetentionCount = 3;
                    if (string.IsNullOrWhiteSpace(loaded.DefaultPortableRoot))
                        loaded.DefaultPortableRoot = @"C:\Tools";
                    if (string.IsNullOrWhiteSpace(loaded.ConfigBackupRoot))
                        loaded.ConfigBackupRoot = Path.Combine(loaded.DefaultPortableRoot, "ConfigBackups");
                    if (string.IsNullOrWhiteSpace(loaded.ExclusionsFolderPath))
                        loaded.ExclusionsFolderPath = Path.Combine(loaded.DefaultPortableRoot, "Exclusions");
                    if (string.IsNullOrWhiteSpace(loaded.RestorePointPrefix))
                        loaded.RestorePointPrefix = "Win11UpdateChecker";

                    // Transparently decrypt DPAPI-protected GitHub credentials into memory
                    loaded.GitHubUsername ??= string.Empty;
                    loaded.GitHubPersonalAccessToken = GitHubAuthHelper.Unprotect(loaded.GitHubPersonalAccessToken);
                    loaded.GitHubSessionCookies = GitHubAuthHelper.Unprotect(loaded.GitHubSessionCookies);
                    return loaded;
                }
            }
        }
        catch
        {
            // Fallback to defaults if config file is corrupted
        }

        var defaults = new AppSettings();
        Save(defaults);
        return defaults;
    }

    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(ConfigDirectory);
        var rawToken = settings.GitHubPersonalAccessToken;
        var rawCookies = settings.GitHubSessionCookies;
        try
        {
            // Encrypt sensitive GitHub credentials on disk using Windows DPAPI (CurrentUser scope)
            settings.GitHubPersonalAccessToken = GitHubAuthHelper.Protect(rawToken);
            settings.GitHubSessionCookies = GitHubAuthHelper.Protect(rawCookies);
            var json = JsonSerializer.Serialize(settings, JsonOptions);
            File.WriteAllText(SettingsFilePath, json);
        }
        finally
        {
            // Keep clean decrypted values in memory for immediate HTTP use
            settings.GitHubPersonalAccessToken = rawToken;
            settings.GitHubSessionCookies = rawCookies;
        }
    }

    public void ExportToFile(AppSettings settings, string targetFilePath)
    {
        var rawToken = settings.GitHubPersonalAccessToken;
        var rawCookies = settings.GitHubSessionCookies;
        try
        {
            // Never leak GitHub tokens or browser session cookies into exported backup JSON files
            settings.GitHubPersonalAccessToken = string.Empty;
            settings.GitHubSessionCookies = string.Empty;
            var json = JsonSerializer.Serialize(settings, JsonOptions);
            File.WriteAllText(targetFilePath, json);
        }
        finally
        {
            settings.GitHubPersonalAccessToken = rawToken;
            settings.GitHubSessionCookies = rawCookies;
        }
    }

    public AppSettings? ImportFromFile(string sourceFilePath)
    {
        var json = File.ReadAllText(sourceFilePath);
        var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
        if (loaded is not null)
        {
            loaded.GitHubUsername ??= string.Empty;
            loaded.GitHubPersonalAccessToken = GitHubAuthHelper.Unprotect(loaded.GitHubPersonalAccessToken);
            loaded.GitHubSessionCookies = GitHubAuthHelper.Unprotect(loaded.GitHubSessionCookies);
        }
        return loaded;
    }
}
