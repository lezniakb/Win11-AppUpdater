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
                    loaded.SkippedAppVersions = loaded.SkippedAppVersions is null
                        ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                        : new Dictionary<string, string>(loaded.SkippedAppVersions, StringComparer.OrdinalIgnoreCase);
                    if (loaded.PortableBackupRetentionCount <= 0)
                        loaded.PortableBackupRetentionCount = 3;
                    if (string.IsNullOrWhiteSpace(loaded.DefaultPortableRoot))
                        loaded.DefaultPortableRoot = @"C:\Tools";
                    if (string.IsNullOrWhiteSpace(loaded.ExclusionsFolderPath))
                        loaded.ExclusionsFolderPath = Path.Combine(loaded.DefaultPortableRoot, "Exclusions");
                    if (string.IsNullOrWhiteSpace(loaded.RestorePointPrefix))
                        loaded.RestorePointPrefix = "Win11UpdateChecker";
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
        var json = JsonSerializer.Serialize(settings, JsonOptions);
        File.WriteAllText(SettingsFilePath, json);
    }

    public void ExportToFile(AppSettings settings, string targetFilePath)
    {
        var json = JsonSerializer.Serialize(settings, JsonOptions);
        File.WriteAllText(targetFilePath, json);
    }

    public AppSettings? ImportFromFile(string sourceFilePath)
    {
        var json = File.ReadAllText(sourceFilePath);
        return JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
    }
}
