using System.Text.Json.Serialization;
using Win11UpdateChecker.ViewModels;

namespace Win11UpdateChecker.Models;

public enum AppUpdateStatus
{
    Unknown,
    Checking,
    UpToDate,
    UpdateAvailable,
    Pinned,
    NotInstalled,
    NoFeedFound,
    Error
}

public enum AppUpdateMethod
{
    Winget,
    GitHubPortableExe,
    GitHubPortableZip,
    DirectCommand,
    ManualDownload,
    GitHubInstaller
}

public sealed class AppEntry : ObservableObject
{
    private string _id = string.Empty;
    private string _name = string.Empty;
    private string _category = "Utilities";
    private string _description = string.Empty;
    private string? _wingetId;
    private string? _githubRepo;
    private string? _githubAssetPattern;
    private string? _executableName;
    private string? _versionArguments = "--version";
    private string? _registryMatchName;
    private string? _officialVersionUrl;
    private string? _homepageUrl;
    private string? _releaseNotesUrl;
    private string? _directDownloadUrl;
    private string? _installedVersion;
    private string? _latestVersion;
    private string? _installPath;
    private string _defaultFolderName = string.Empty;
    private bool _isPortable;
    private bool _isSystemCritical;
    private bool _isSystemService;
    private bool _isCustom;
    private bool _isSelected;
    private bool _isBusy;
    private bool _isExcluded;
    private bool _isPinned;
    private string? _skippedVersion;
    private bool _hasRollbackBackup;
    private string? _latestBackupLabel;
    private ConfigBackupStatus _configBackupStatus = ConfigBackupStatus.Unknown;
    private string _configBackupDetail = "Click 'Scan Configs' or open Config Backups tab to check.";
    private AppUpdateMethod _updateMethod = AppUpdateMethod.Winget;
    private AppUpdateStatus _status = AppUpdateStatus.Unknown;
    private string _statusDetail = "Not checked yet";
    private string _detectionSource = string.Empty;
    private string? _selfUpdateCommand;
    private string? _selfUpdateArgs;

    public string Id { get => _id; set => SetProperty(ref _id, value); }
    public string Name { get => _name; set => SetProperty(ref _name, value); }
    public string Category { get => _category; set => SetProperty(ref _category, value); }
    public string Description { get => _description; set => SetProperty(ref _description, value); }
    public string? WingetId { get => _wingetId; set => SetProperty(ref _wingetId, value); }
    public string? GithubRepo { get => _githubRepo; set => SetProperty(ref _githubRepo, value); }
    public string? GithubAssetPattern { get => _githubAssetPattern; set => SetProperty(ref _githubAssetPattern, value); }
    public string? ExecutableName { get => _executableName; set => SetProperty(ref _executableName, value); }
    public string? VersionArguments { get => _versionArguments; set => SetProperty(ref _versionArguments, value); }
    public string? RegistryMatchName { get => _registryMatchName; set => SetProperty(ref _registryMatchName, value); }
    public string? OfficialVersionUrl { get => _officialVersionUrl; set => SetProperty(ref _officialVersionUrl, value); }
    public string? HomepageUrl { get => _homepageUrl; set => SetProperty(ref _homepageUrl, value); }
    public string? ReleaseNotesUrl { get => _releaseNotesUrl; set => SetProperty(ref _releaseNotesUrl, value); }
    public string? DirectDownloadUrl { get => _directDownloadUrl; set => SetProperty(ref _directDownloadUrl, value); }
    [JsonIgnore]
    public string? DirectDownloadApiUrl { get; set; }
    public string DefaultFolderName { get => _defaultFolderName; set => SetProperty(ref _defaultFolderName, value); }
    public bool IsPortable { get => _isPortable; set => SetProperty(ref _isPortable, value); }
    public bool IsSystemCritical { get => _isSystemCritical; set => SetProperty(ref _isSystemCritical, value); }
    public bool IsSystemService { get => _isSystemService; set => SetProperty(ref _isSystemService, value); }
    public bool IsCustom { get => _isCustom; set => SetProperty(ref _isCustom, value); }
    public bool IsExcluded { get => _isExcluded; set => SetProperty(ref _isExcluded, value); }
    public AppUpdateMethod UpdateMethod { get => _updateMethod; set => SetProperty(ref _updateMethod, value); }
    public string? SelfUpdateCommand { get => _selfUpdateCommand; set => SetProperty(ref _selfUpdateCommand, value); }
    public string? SelfUpdateArgs { get => _selfUpdateArgs; set => SetProperty(ref _selfUpdateArgs, value); }
    public string? SystemInstallCommand { get; set; }
    public string? SystemInstallArgs { get; set; }
    public string? ManualInstallBadge { get; set; }
    public string? ManualInstallNote { get; set; }
    [JsonIgnore]
    public bool HasManualInstallBadge => !string.IsNullOrWhiteSpace(ManualInstallBadge);

    [JsonIgnore]
    public string? InstalledVersion
    {
        get => _installedVersion;
        set
        {
            if (SetProperty(ref _installedVersion, value))
                OnPropertyChanged(nameof(DisplayInstalledVersion));
        }
    }

    [JsonIgnore]
    public string? LatestVersion
    {
        get => _latestVersion;
        set
        {
            if (SetProperty(ref _latestVersion, value))
                OnPropertyChanged(nameof(DisplayLatestVersion));
        }
    }

    [JsonIgnore]
    public string? InstallPath
    {
        get => _installPath;
        set
        {
            if (SetProperty(ref _installPath, value))
            {
                OnPropertyChanged(nameof(DisplayInstallPath));
                OnPropertyChanged(nameof(NeedsFolderSetup));
            }
        }
    }

    [JsonIgnore]
    public bool IsSelected { get => _isSelected; set => SetProperty(ref _isSelected, value); }

    [JsonIgnore]
    public bool IsBusy { get => _isBusy; set => SetProperty(ref _isBusy, value); }

    [JsonIgnore]
    public AppUpdateStatus Status
    {
        get => _status;
        set
        {
            if (SetProperty(ref _status, value))
            {
                OnPropertyChanged(nameof(StatusLabel));
                OnPropertyChanged(nameof(CanUpdate));
                OnPropertyChanged(nameof(CanInstallOrSetup));
                OnPropertyChanged(nameof(CanSkipVersion));
                OnPropertyChanged(nameof(CanUninstall));
                OnPropertyChanged(nameof(ActionButtonText));
                OnPropertyChanged(nameof(NeedsFolderSetup));
            }
        }
    }

    [JsonIgnore]
    public string StatusDetail { get => _statusDetail; set => SetProperty(ref _statusDetail, value); }

    [JsonIgnore]
    public string DetectionSource { get => _detectionSource; set => SetProperty(ref _detectionSource, value); }

    [JsonIgnore]
    public string DisplayInstalledVersion => string.IsNullOrWhiteSpace(InstalledVersion) ? "Not installed" : InstalledVersion;

    [JsonIgnore]
    public string DisplayLatestVersion => string.IsNullOrWhiteSpace(LatestVersion) ? "—" : LatestVersion;

    [JsonIgnore]
    public string DisplayInstallPath => string.IsNullOrWhiteSpace(InstallPath) ? "No folder detected" : InstallPath;

    [JsonIgnore]
    public bool NeedsFolderSetup => Status == AppUpdateStatus.NotInstalled || (IsPortable && string.IsNullOrWhiteSpace(InstallPath));

    [JsonIgnore]
    public bool IsPinned
    {
        get => _isPinned;
        set
        {
            if (SetProperty(ref _isPinned, value))
            {
                OnPropertyChanged(nameof(PinButtonIcon));
                OnPropertyChanged(nameof(PinButtonTooltip));
                OnPropertyChanged(nameof(CanSkipVersion));
            }
        }
    }

    [JsonIgnore]
    public string? SkippedVersion
    {
        get => _skippedVersion;
        set
        {
            if (SetProperty(ref _skippedVersion, value))
            {
                OnPropertyChanged(nameof(PinButtonIcon));
                OnPropertyChanged(nameof(PinButtonTooltip));
                OnPropertyChanged(nameof(CanSkipVersion));
            }
        }
    }

    [JsonIgnore]
    public bool HasRollbackBackup
    {
        get => _hasRollbackBackup;
        set => SetProperty(ref _hasRollbackBackup, value);
    }

    [JsonIgnore]
    public string? LatestBackupLabel
    {
        get => _latestBackupLabel;
        set => SetProperty(ref _latestBackupLabel, value);
    }

    [JsonIgnore]
    public ConfigBackupStatus ConfigBackupStatus
    {
        get => _configBackupStatus;
        set
        {
            if (SetProperty(ref _configBackupStatus, value))
            {
                OnPropertyChanged(nameof(ConfigBackupLabel));
                OnPropertyChanged(nameof(IsManualConfigExport));
            }
        }
    }

    [JsonIgnore]
    public string ConfigBackupDetail
    {
        get => _configBackupDetail;
        set => SetProperty(ref _configBackupDetail, value);
    }

    [JsonIgnore]
    public bool IsManualConfigExport => ConfigBackupStatus == ConfigBackupStatus.ManualExportRequired;

    [JsonIgnore]
    public string ConfigBackupLabel => ConfigBackupStatus switch
    {
        ConfigBackupStatus.BackedUp => "✅ Backed Up",
        ConfigBackupStatus.Outdated => "🔄 Outdated",
        ConfigBackupStatus.NotBackedUp => "⚠ Not Backed Up",
        ConfigBackupStatus.ManualExportRequired => "📋 Manual Export",
        ConfigBackupStatus.NoConfigFound => "➖ No Config",
        _ => "—"
    };

    [JsonIgnore]
    public bool CanUpdate => Status == AppUpdateStatus.UpdateAvailable;

    [JsonIgnore]
    public bool CanInstallOrSetup => Status == AppUpdateStatus.NotInstalled;

    [JsonIgnore]
    public bool CanSkipVersion => Status == AppUpdateStatus.UpdateAvailable && !IsPinned && !string.IsNullOrWhiteSpace(LatestVersion);

    [JsonIgnore]
    public bool CanUninstall => !IsSystemService && Status != AppUpdateStatus.NotInstalled;

    [JsonIgnore]
    public string PinButtonIcon => (IsPinned || !string.IsNullOrWhiteSpace(SkippedVersion)) ? "📍" : "📌";

    [JsonIgnore]
    public string PinButtonTooltip => IsPinned
        ? "Pinned (updates ignored) — click to unpin"
        : !string.IsNullOrWhiteSpace(SkippedVersion)
            ? $"Skipped v{SkippedVersion} — click to pin indefinitely or unskip"
            : "Pin app at current version (ignore updates & exclude from Update All)";

    [JsonIgnore]
    public string ActionButtonText => HasManualInstallBadge
        ? "💾 Manual"
        : Status switch
        {
            AppUpdateStatus.UpdateAvailable => "Update",
            AppUpdateStatus.Pinned => "Unpin",
            AppUpdateStatus.NotInstalled => "Install & Setup",
            AppUpdateStatus.UpToDate => "Reinstall",
            AppUpdateStatus.NoFeedFound => "Open Site",
            AppUpdateStatus.Checking => "Checking...",
            _ => "Check"
        };

    [JsonIgnore]
    public string StatusLabel => Status switch
    {
        AppUpdateStatus.UpToDate => "Up to Date",
        AppUpdateStatus.UpdateAvailable => "Update Available",
        AppUpdateStatus.Pinned => IsPinned ? "Pinned" : "Skipped",
        AppUpdateStatus.NotInstalled => "Not Installed",
        AppUpdateStatus.NoFeedFound => "Manual Check",
        AppUpdateStatus.Checking => "Checking...",
        AppUpdateStatus.Error => "Check Error",
        _ => "Pending"
    };
}

public sealed class DiscoveredAppCandidate : ObservableObject
{
    private bool _isSelected;
    public string Name { get; set; } = string.Empty;
    public string Version { get; set; } = string.Empty;
    public string Publisher { get; set; } = string.Empty;
    public string? InstallLocation { get; set; }
    public string? WingetId { get; set; }
    public string Source { get; set; } = "Registry";
    public bool IsPortable { get; set; }
    public bool AlreadyMonitored { get; set; }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
}
