using Win11UpdateChecker.ViewModels;

namespace Win11UpdateChecker.Models;

public sealed class RuntimeLibraryItem : ObservableObject
{
    private bool _isSelected;
    private bool _isInstalled;
    private string _detectedVersion = "Not installed";
    private string _statusMessage = "Ready";
    private bool _isBusy;

    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = ".NET & Visual C++";
    public string Description { get; set; } = string.Empty;
    public string Tags { get; set; } = string.Empty;
    public string? WingetId { get; set; }
    public string? HomepageUrl { get; set; }
    public string? RegistryMatchPattern { get; set; }
    public string? DetectCommand { get; set; }
    public string? DetectFilePath { get; set; }
    public string? DotNetMatchPrefix { get; set; }
    public string? SystemInstallCommand { get; set; }
    public string? SystemInstallArgs { get; set; }
    public bool IsRecommended { get; set; }
    public bool IsGamingEssential { get; set; }
    public bool IsDevEssential { get; set; }
    public bool IsJavaDotNetEssential { get; set; }

    public bool IsSelected { get => _isSelected; set => SetProperty(ref _isSelected, value); }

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

    public string DetectedVersion { get => _detectedVersion; set => SetProperty(ref _detectedVersion, value); }
    public string StatusMessage { get => _statusMessage; set => SetProperty(ref _statusMessage, value); }
    public bool IsBusy { get => _isBusy; set => SetProperty(ref _isBusy, value); }

    public string StatusLabel => IsInstalled ? "Installed" : "Not Installed";
    public string ActionButtonText => IsInstalled ? "Repair / Update" : "Install";
    public string PackageSourceLabel => !string.IsNullOrWhiteSpace(SystemInstallCommand)
        ? $"{SystemInstallCommand} (Windows Feature)"
        : !string.IsNullOrWhiteSpace(WingetId)
            ? WingetId
            : "Official Portal";
}
