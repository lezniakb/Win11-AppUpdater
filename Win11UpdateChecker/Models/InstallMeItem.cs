using System.IO;
using System.Text.Json.Serialization;
using Win11UpdateChecker.ViewModels;

namespace Win11UpdateChecker.Models;

public sealed class InstallMeItem : ObservableObject
{
    private bool _isSelected;
    private bool _isInstalled;
    private string _detectedVersion = "Not installed";
    private string _currentOrTargetLocation = string.Empty;
    private string _statusMessage = "Available";
    private bool _isBusy;

    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = "Browsers";
    public string Description { get; set; } = string.Empty;
    public string Tags { get; set; } = string.Empty;
    public string? WingetId { get; set; }
    public string? GithubRepo { get; set; }
    public string? GithubAssetPattern { get; set; }
    public string? HomepageUrl { get; set; }
    public string? RegistryMatchPattern { get; set; }
    public string? ExecutableName { get; set; }
    public string? DetectFilePath { get; set; }
    public string DefaultFolderName { get; set; } = string.Empty;
    public bool IsPortable { get; set; }
    public bool IsSystemService { get; set; }
    public string? SystemInstallCommand { get; set; }
    public string? SystemInstallArgs { get; set; }
    public bool AutoUpdatesBuiltIn { get; set; } = true;
    public bool IsBrowserPreset { get; set; }
    public bool IsGamingPreset { get; set; }
    public bool IsEssentialsPreset { get; set; }
    public string? ManualInstallBadge { get; set; }
    public string? ManualInstallNote { get; set; }
    public bool HasManualInstallBadge => !string.IsNullOrWhiteSpace(ManualInstallBadge);

    [JsonIgnore]
    public bool IsSelected { get => _isSelected; set => SetProperty(ref _isSelected, value); }

    [JsonIgnore]
    public bool IsInstalled
    {
        get => _isInstalled;
        set
        {
            if (SetProperty(ref _isInstalled, value))
            {
                OnPropertyChanged(nameof(StatusLabel));
                OnPropertyChanged(nameof(ActionButtonText));
            }
        }
    }

    [JsonIgnore]
    public string DetectedVersion { get => _detectedVersion; set => SetProperty(ref _detectedVersion, value); }

    [JsonIgnore]
    public string CurrentOrTargetLocation { get => _currentOrTargetLocation; set => SetProperty(ref _currentOrTargetLocation, value); }

    [JsonIgnore]
    public string StatusMessage { get => _statusMessage; set => SetProperty(ref _statusMessage, value); }

    [JsonIgnore]
    public bool IsBusy { get => _isBusy; set => SetProperty(ref _isBusy, value); }

    [JsonIgnore]
    public string StatusLabel => IsInstalled ? "Installed" : "Available";

    [JsonIgnore]
    public string ActionButtonText => IsInstalled ? "Reinstall" : "Install";

    [JsonIgnore]
    public string InstallModeLabel => IsSystemService
        ? "Windows Service / Runtime"
        : IsPortable
            ? "Portable → C:\\Tools"
            : AutoUpdatesBuiltIn
                ? "Self-Updating (winget)"
                : "Standard Installer";

    public string GetDefaultTargetLocation(string portableRoot)
    {
        if (IsSystemService)
            return !string.IsNullOrWhiteSpace(SystemInstallCommand)
                ? $"Windows Service ({SystemInstallCommand})"
                : "System Runtime (Program Files)";

        if (IsPortable)
        {
            var root = string.IsNullOrWhiteSpace(portableRoot) ? @"C:\Tools" : portableRoot;
            var sub = string.IsNullOrWhiteSpace(DefaultFolderName) ? Name.Replace(" ", "") : DefaultFolderName;
            return Path.Combine(root, sub);
        }

        return !string.IsNullOrWhiteSpace(WingetId) ? $"winget ({WingetId})" : "Official Download";
    }

    public AppEntry ToAppEntry()
    {
        var cliVersionArgs = ExecutableName?.ToLowerInvariant() switch
        {
            "ffmpeg.exe" => "-version",
            "yt-dlp.exe" or "wsl.exe" or "node.exe" or "python.exe" or "git.exe" or "ollama.exe" or "openvpn.exe" or "pwsh.exe" => "--version",
            "ssh.exe" => "-V",
            _ => null // Never launch GUI apps (Bloodborne.exe, CUETools.exe, Signal.exe, etc.) during version detection!
        };

        return new AppEntry
        {
            Id = Id,
            Name = Name,
            Category = Category,
            Description = Description,
            WingetId = WingetId,
            GithubRepo = GithubRepo,
            GithubAssetPattern = GithubAssetPattern,
            ExecutableName = ExecutableName,
            VersionArguments = cliVersionArgs,
            RegistryMatchName = Name,
            HomepageUrl = HomepageUrl,
            DefaultFolderName = string.IsNullOrWhiteSpace(DefaultFolderName) ? Name.Replace(" ", "") : DefaultFolderName,
            IsPortable = IsPortable,
            IsSystemService = IsSystemService,
            SystemInstallCommand = SystemInstallCommand,
            SystemInstallArgs = SystemInstallArgs,
            ManualInstallBadge = ManualInstallBadge,
            ManualInstallNote = ManualInstallNote,
            UpdateMethod = HasManualInstallBadge
                ? AppUpdateMethod.ManualDownload
                : IsPortable && !string.IsNullOrWhiteSpace(GithubRepo)
                ? (GithubAssetPattern?.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) == true ? AppUpdateMethod.GitHubPortableExe : AppUpdateMethod.GitHubPortableZip)
                : !string.IsNullOrWhiteSpace(WingetId)
                    ? AppUpdateMethod.Winget
                    : AppUpdateMethod.ManualDownload
        };
    }
}
