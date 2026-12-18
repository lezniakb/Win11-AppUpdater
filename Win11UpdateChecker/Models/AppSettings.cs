namespace Win11UpdateChecker.Models;

public enum AppThemeMode
{
    Dark,
    Light,
    System
}

public sealed class AppSettings
{
    public AppThemeMode Theme { get; set; } = AppThemeMode.Dark;

    // Portable & installation folders (user selected C:\Tools\<AppName> as default)
    public string DefaultPortableRoot { get; set; } = @"C:\Tools";
    public List<string> AdditionalScanFolders { get; set; } = new()
    {
        @"C:\Tools",
        @"E:\Software"
    };
    public bool AddPortableToUserPathByDefault { get; set; } = true;
    public bool AutoEnsurePortableInPathOnUpdate { get; set; } = true;
    public bool CreateStartMenuShortcutsForTools { get; set; } = true;
    public bool CreateDesktopShortcutsForApps { get; set; } = true;

    // Exclusions folder — NEVER scanned for applications (useful for pinning older working versions)
    public string ExclusionsFolderPath { get; set; } = @"C:\Tools\Exclusions";
    public List<string> ExtraExcludedFolders { get; set; } = new();

    // Per-app version pinning, skipped releases, portable rollback & unified config backups
    public List<string> PinnedAppIds { get; set; } = new();
    public Dictionary<string, string> SkippedAppVersions { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public bool AutoBackupPortableBeforeUpdate { get; set; } = true;
    public int PortableBackupRetentionCount { get; set; } = 3;
    public string ConfigBackupRoot { get; set; } = @"C:\Tools\ConfigBackups";
    public List<string> ManualConfigBackedUpIds { get; set; } = new();

    // Recommended configuration & Install Me permanent exclusions/customizations
    public List<string> RecommendedAppIds { get; set; } = new();
    public List<CatalogApp> CustomRecommendedApps { get; set; } = new();
    public List<string> RemovedRecommendedIds { get; set; } = new();
    public List<string> RemovedInstallMeIds { get; set; } = new();
    public List<InstallMeItem> CustomInstallMeApps { get; set; } = new();

    // System Restore Point safety policy
    public bool AskRestorePointBeforeDriverUpdates { get; set; } = true;
    public bool AskRestorePointBeforeSystemAppUpdates { get; set; } = true;
    public bool AskRestorePointBeforeStandardAppUpdates { get; set; } = false;
    public string RestorePointPrefix { get; set; } = "Win11UpdateChecker";
    public bool Bypass24HourRestorePointLimit { get; set; } = false;

    // Scanning & sources (strictly on-demand, no background tasks/tray)
    public bool AutoScanAppsOnLaunch { get; set; } = true;
    public bool AutoScanDriversOnLaunch { get; set; } = false;
    public bool AutoScanWindowsUpdatesReadOnlyOnLaunch { get; set; } = true;
    public bool UseWingetSource { get; set; } = true;
    public bool UseGitHubAndOfficialFeeds { get; set; } = true;
    public bool IncludePreReleases { get; set; } = false;
    public string GitHubUsername { get; set; } = string.Empty;
    public string GitHubPersonalAccessToken { get; set; } = string.Empty;
    public string GitHubSessionCookies { get; set; } = string.Empty;
    public bool UseGitHubApiAssetDownloads { get; set; } = true;
    public int MaxConcurrentChecks { get; set; } = 6;

    // Drivers tab options (default true so all hardware drivers are immediately visible)
    public bool ShowMicrosoftInboxDrivers { get; set; } = true;
    public bool EnableGpuVendorChecks { get; set; } = true;

    // Windows 11 OS updates display (ALWAYS read-only / excluded)
    public bool ShowWindowsUpdatesOnDashboard { get; set; } = true;

    // UI & Diagnostics preferences
    public bool ShowActivityLogDrawer { get; set; } = false;
    public bool EnableVerboseLogging { get; set; } = true;
    public bool AutoOpenLogOnError { get; set; } = false;
    public List<string> ExcludedAppIds { get; set; } = new();
    public List<AppEntry> CustomMonitoredApps { get; set; } = new();
    public List<string> RemovedDefaultAppIds { get; set; } = new();
}

public sealed class LogEntry
{
    public DateTime Timestamp { get; set; } = DateTime.Now;
    public string Level { get; set; } = "INFO";
    public string Source { get; set; } = "App";
    public string Message { get; set; } = string.Empty;

    public string FormattedLine => $"[{Timestamp:HH:mm:ss}] [{Level,-5}] [{Source}] {Message}";
}

public sealed class RestorePointInfo
{
    public int SequenceNumber { get; set; }
    public string Description { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public string RestorePointType { get; set; } = string.Empty;
    public string FormattedDate => CreatedAt == DateTime.MinValue ? "Unknown" : CreatedAt.ToString("yyyy-MM-dd HH:mm");
}
