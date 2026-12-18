using System.IO;
using Win11UpdateChecker.ViewModels;

namespace Win11UpdateChecker.Models;

public sealed class RecommendedAppItem : ObservableObject
{
    private bool _isSelected;
    private bool _isInstalled;
    private string _installedVersion = "Not installed";
    private string _currentOrTargetFolder = string.Empty;
    private string _statusMessage = "Pending";
    private bool _isBusy;

    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = "Utilities";
    public string Description { get; set; } = string.Empty;
    public string? WingetId { get; set; }
    public string? GithubRepo { get; set; }
    public string? GithubAssetPattern { get; set; }
    public string? ExecutableName { get; set; }
    public string? RegistryMatchName { get; set; }
    public string? HomepageUrl { get; set; }
    public bool IsPortable { get; set; }
    public bool IsSystemCritical { get; set; }
    public bool IsSystemService { get; set; }
    public string? SystemInstallCommand { get; set; }
    public string? SystemInstallArgs { get; set; }
    public string DefaultFolderName { get; set; } = string.Empty;
    public AppUpdateMethod UpdateMethod { get; set; } = AppUpdateMethod.Winget;
    public bool IsBrowserPreset { get; set; }
    public bool IsGamingPreset { get; set; }
    public bool IsEssentialsPreset { get; set; }
    public string? ManualInstallBadge { get; set; }
    public string? ManualInstallNote { get; set; }
    public bool HasManualInstallBadge => !string.IsNullOrWhiteSpace(ManualInstallBadge);

    public bool IsSelected { get => _isSelected; set => SetProperty(ref _isSelected, value); }

    public bool IsInstalled
    {
        get => _isInstalled;
        set
        {
            if (SetProperty(ref _isInstalled, value))
            {
                OnPropertyChanged(nameof(StatusBadge));
                OnPropertyChanged(nameof(ActionButtonText));
            }
        }
    }

    public string InstalledVersion { get => _installedVersion; set => SetProperty(ref _installedVersion, value); }
    public string CurrentOrTargetFolder { get => _currentOrTargetFolder; set => SetProperty(ref _currentOrTargetFolder, value); }
    public string StatusMessage { get => _statusMessage; set => SetProperty(ref _statusMessage, value); }
    public bool IsBusy { get => _isBusy; set => SetProperty(ref _isBusy, value); }

    public string StatusBadge => IsInstalled ? "Installed" : "Available";
    public string ActionButtonText => HasManualInstallBadge ? "💾 Reminder" : (IsInstalled ? "Reinstall" : "Install");
    public string InstallModeLabel => HasManualInstallBadge
        ? "💾 External Disk (Manual)"
        : IsSystemService
            ? "Windows Service / Runtime (Native)"
            : IsPortable
                ? "Portable → C:\\Tools"
                : "Install → C:\\Tools";

    public string SourceSummary => IsSystemService
        ? (!string.IsNullOrWhiteSpace(SystemInstallCommand) ? $"Windows Service ({SystemInstallCommand})" : $"System Runtime ({WingetId})")
        : IsPortable && !string.IsNullOrWhiteSpace(GithubRepo)
            ? $"Portable ({GithubRepo})"
            : !string.IsNullOrWhiteSpace(WingetId)
                ? $"winget ({WingetId})"
                : "Official";

    public AppEntry ToAppEntry()
    {
        var cliVersionArgs = ExecutableName?.ToLowerInvariant() switch
        {
            "ffmpeg.exe" => "-version",
            "yt-dlp.exe" or "wsl.exe" or "node.exe" or "python.exe" or "git.exe" or "ollama.exe" or "openvpn.exe" or "vboxmanage.exe" or "pwsh.exe" => "--version",
            "ssh.exe" => "-V",
            "openssl.exe" => "version",
            "java.exe" => "-version",
            _ => null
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
            RegistryMatchName = RegistryMatchName ?? Name,
            HomepageUrl = HomepageUrl,
            DefaultFolderName = string.IsNullOrWhiteSpace(DefaultFolderName) ? Name.Replace(" ", "") : DefaultFolderName,
            IsPortable = IsPortable,
            IsSystemCritical = IsSystemCritical,
            IsSystemService = IsSystemService,
            SystemInstallCommand = SystemInstallCommand,
            SystemInstallArgs = SystemInstallArgs,
            ManualInstallBadge = ManualInstallBadge,
            ManualInstallNote = ManualInstallNote,
            UpdateMethod = HasManualInstallBadge ? AppUpdateMethod.ManualDownload : UpdateMethod
        };
    }

    public string GetDefaultTargetPath(string portableRoot)
    {
        if (HasManualInstallBadge)
            return "External Disk (Install Supporter Ed. manually)";

        if (IsSystemService)
            return !string.IsNullOrWhiteSpace(SystemInstallCommand)
                ? $"Windows Service ({SystemInstallCommand})"
                : "System Runtime (Native)";

        var root = string.IsNullOrWhiteSpace(portableRoot) ? @"C:\Tools" : portableRoot;
        var sub = string.IsNullOrWhiteSpace(DefaultFolderName) ? Name.Replace(" ", "") : DefaultFolderName;
        return Path.Combine(root, sub);
    }
}
