using System.Text.Json.Serialization;
using Win11UpdateChecker.ViewModels;

namespace Win11UpdateChecker.Models;

public enum ConfigBackupKind
{
    Automatic,
    ManualExportRequired,
    NoConfigNeeded
}

public enum ConfigBackupStatus
{
    Unknown,
    BackedUp,
    Outdated,
    NotBackedUp,
    ManualExportRequired,
    NoConfigFound
}

/// <summary>
/// Declarative rule describing where a specific application stores its configuration
/// (using portable tokens like %APPDATA%, %LOCALAPPDATA%, %USERPROFILE%, %DOCUMENTS%, %PROGRAMDATA%, %INSTALLDIR%)
/// and optional HKCU registry keys.
/// </summary>
public sealed class ConfigBackupRule
{
    public string MatchPattern { get; init; } = string.Empty;
    public ConfigBackupKind Kind { get; init; } = ConfigBackupKind.Automatic;
    public string[] Paths { get; init; } = Array.Empty<string>();
    public string[] RegistryKeys { get; init; } = Array.Empty<string>();
    public string[] ExcludeSubdirs { get; init; } = Array.Empty<string>();
    public string? ManualInstructions { get; init; }
}

public sealed class ConfigBackupManifestEntry
{
    public string RelativeBackupFolder { get; set; } = string.Empty;
    public string OriginalTokenPath { get; set; } = string.Empty;
    public bool IsFile { get; set; }
    public long SizeBytes { get; set; }
}

public sealed class ConfigBackupManifest
{
    public string AppId { get; set; } = string.Empty;
    public string AppName { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public DateTime BackedUpUtc { get; set; }
    public bool IsManualExportArtifact { get; set; }
    public string? Notes { get; set; }
    public List<ConfigBackupManifestEntry> Entries { get; set; } = new();
    public List<string> RegistryKeys { get; set; } = new();
}

public sealed class ConfigBackupEntry : ObservableObject
{
    private bool _isSelected;
    private bool _isBusy;
    private ConfigBackupStatus _status = ConfigBackupStatus.Unknown;
    private string _statusDetail = "Not scanned yet";
    private string _detectedLocationsDisplay = "—";
    private DateTime? _lastBackupLocal;
    private long _liveConfigBytes;
    private long _backupSizeBytes;
    private string? _backupFolderPath;

    public string AppId { get; set; } = string.Empty;
    public string SafeFolderId { get; set; } = string.Empty;
    public string AppName { get; set; } = string.Empty;
    public string Category { get; set; } = "Utilities";
    public string? AppInstallPath { get; set; }
    public ConfigBackupKind Kind { get; set; } = ConfigBackupKind.Automatic;
    public string? ManualInstructions { get; set; }
    public List<string> DetectedLiveTokenPaths { get; set; } = new();
    public List<string> DetectedLiveFullPaths { get; set; } = new();
    public List<string> DetectedRegistryKeys { get; set; } = new();
    public List<string> ExcludeSubdirs { get; set; } = new();

    public bool IsSelected { get => _isSelected; set => SetProperty(ref _isSelected, value); }
    public bool IsBusy { get => _isBusy; set => SetProperty(ref _isBusy, value); }

    public ConfigBackupStatus Status
    {
        get => _status;
        set
        {
            if (SetProperty(ref _status, value))
            {
                OnPropertyChanged(nameof(StatusLabel));
                OnPropertyChanged(nameof(PrimaryActionText));
                OnPropertyChanged(nameof(CanBackup));
                OnPropertyChanged(nameof(CanRestore));
                OnPropertyChanged(nameof(IsManualExport));
                OnPropertyChanged(nameof(HasLiveFolder));
                OnPropertyChanged(nameof(HasBackupFolder));
            }
        }
    }

    public string StatusDetail { get => _statusDetail; set => SetProperty(ref _statusDetail, value); }
    public string DetectedLocationsDisplay { get => _detectedLocationsDisplay; set => SetProperty(ref _detectedLocationsDisplay, value); }

    public DateTime? LastBackupLocal
    {
        get => _lastBackupLocal;
        set
        {
            if (SetProperty(ref _lastBackupLocal, value))
                OnPropertyChanged(nameof(LastBackupDisplay));
        }
    }

    public long LiveConfigBytes
    {
        get => _liveConfigBytes;
        set
        {
            if (SetProperty(ref _liveConfigBytes, value))
                OnPropertyChanged(nameof(SizeDisplay));
        }
    }

    public long BackupSizeBytes
    {
        get => _backupSizeBytes;
        set
        {
            if (SetProperty(ref _backupSizeBytes, value))
                OnPropertyChanged(nameof(BackupSizeDisplay));
        }
    }

    public string? BackupFolderPath
    {
        get => _backupFolderPath;
        set
        {
            if (SetProperty(ref _backupFolderPath, value))
            {
                OnPropertyChanged(nameof(HasBackupFolder));
                OnPropertyChanged(nameof(CanRestore));
            }
        }
    }

    [JsonIgnore]
    public string StatusLabel => Status switch
    {
        ConfigBackupStatus.BackedUp => "✅ Backed Up",
        ConfigBackupStatus.Outdated => "🔄 Outdated",
        ConfigBackupStatus.NotBackedUp => "⚠ Not Backed Up",
        ConfigBackupStatus.ManualExportRequired => "📋 Manual Export",
        ConfigBackupStatus.NoConfigFound => "➖ No Config",
        _ => "Pending"
    };

    [JsonIgnore]
    public string LastBackupDisplay => LastBackupLocal.HasValue
        ? LastBackupLocal.Value.ToString("yyyy-MM-dd HH:mm")
        : Status == ConfigBackupStatus.ManualExportRequired
            ? "Manual export"
            : "Never";

    [JsonIgnore]
    public string SizeDisplay => LiveConfigBytes > 0 ? FormatBytes(LiveConfigBytes) : (DetectedRegistryKeys.Count > 0 ? "Registry" : "—");

    [JsonIgnore]
    public string BackupSizeDisplay => BackupSizeBytes > 0 ? FormatBytes(BackupSizeBytes) : "—";

    [JsonIgnore]
    public bool IsManualExport => Kind == ConfigBackupKind.ManualExportRequired;

    [JsonIgnore]
    public bool CanBackup => Kind == ConfigBackupKind.Automatic && (DetectedLiveFullPaths.Count > 0 || DetectedRegistryKeys.Count > 0);

    [JsonIgnore]
    public bool CanRestore => !string.IsNullOrWhiteSpace(BackupFolderPath) &&
                              (Status == ConfigBackupStatus.BackedUp || Status == ConfigBackupStatus.Outdated) &&
                              Kind == ConfigBackupKind.Automatic;

    [JsonIgnore]
    public bool HasLiveFolder => DetectedLiveFullPaths.Count > 0;

    [JsonIgnore]
    public bool HasBackupFolder => !string.IsNullOrWhiteSpace(BackupFolderPath);

    [JsonIgnore]
    public string PrimaryActionText => Kind == ConfigBackupKind.ManualExportRequired
        ? (Status == ConfigBackupStatus.BackedUp ? "📎 Replace File" : "📎 Add Export")
        : Status switch
        {
            ConfigBackupStatus.BackedUp => "↻ Re-Backup",
            ConfigBackupStatus.Outdated => "💾 Update",
            _ => "💾 Backup"
        };

    public static string FormatBytes(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        if (bytes < 1024 * 1024) return $"{bytes / 1024.0:F1} KB";
        if (bytes < 1024L * 1024 * 1024) return $"{bytes / (1024.0 * 1024.0):F1} MB";
        return $"{bytes / (1024.0 * 1024.0 * 1024.0):F2} GB";
    }
}
