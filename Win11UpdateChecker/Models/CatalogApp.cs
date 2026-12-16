using System.Text.Json.Serialization;
using Win11UpdateChecker.ViewModels;

namespace Win11UpdateChecker.Models;

public sealed class CatalogApp : ObservableObject
{
    private bool _isInstalled;
    private bool _isMonitored;
    private bool _isBusy;
    private double _downloadProgress;
    private bool _isProgressIndeterminate = true;
    private string _installProgressText = string.Empty;

    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = "Utilities";
    public string Description { get; set; } = string.Empty;
    public string Tags { get; set; } = string.Empty;
    public string? WingetId { get; set; }
    public string? GithubRepo { get; set; }
    public string? GithubAssetPattern { get; set; }
    public string? ExecutableName { get; set; }
    public string? VersionArguments { get; set; } = "--version";
    public string? RegistryMatchName { get; set; }
    public string? HomepageUrl { get; set; }
    public string? RepositoryUrl { get; set; }
    public string? DirectDownloadUrl { get; set; }
    public bool IsPortable { get; set; }
    public bool IsSystemCritical { get; set; }
    public bool IsSystemService { get; set; }
    public string? SystemInstallCommand { get; set; }
    public string? SystemInstallArgs { get; set; }
    public string DefaultFolderName { get; set; } = string.Empty;
    public AppUpdateMethod PreferredMethod { get; set; } = AppUpdateMethod.Winget;
    public string SourceBadge { get; set; } = "Curated";

    public bool IsInstalled
    {
        get => _isInstalled;
        set
        {
            if (SetProperty(ref _isInstalled, value))
                OnPropertyChanged(nameof(InstallStatusText));
        }
    }

    public bool IsMonitored
    {
        get => _isMonitored;
        set
        {
            if (SetProperty(ref _isMonitored, value))
                OnPropertyChanged(nameof(MonitorButtonText));
        }
    }

    [JsonIgnore]
    public bool IsBusy
    {
        get => _isBusy;
        set
        {
            if (SetProperty(ref _isBusy, value))
            {
                OnPropertyChanged(nameof(IsNotBusy));
                OnPropertyChanged(nameof(InstallButtonText));
            }
        }
    }

    [JsonIgnore]
    public bool IsNotBusy => !IsBusy;

    [JsonIgnore]
    public double DownloadProgress { get => _downloadProgress; set => SetProperty(ref _downloadProgress, value); }

    [JsonIgnore]
    public bool IsProgressIndeterminate { get => _isProgressIndeterminate; set => SetProperty(ref _isProgressIndeterminate, value); }

    [JsonIgnore]
    public string InstallProgressText { get => _installProgressText; set => SetProperty(ref _installProgressText, value); }

    [JsonIgnore]
    public string InstallStatusText => IsInstalled ? "Installed" : "Available";

    [JsonIgnore]
    public string MonitorButtonText => IsMonitored ? "Monitored" : "+ Monitor";

    [JsonIgnore]
    public string InstallButtonText => IsBusy ? "Installing..." : "Install & Setup";
}
