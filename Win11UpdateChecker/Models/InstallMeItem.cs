using Win11UpdateChecker.ViewModels;

namespace Win11UpdateChecker.Models;

public sealed class InstallMeItem : ObservableObject
{
    private bool _isSelected;
    private bool _isInstalled;
    private string _detectedVersion = "Not installed";
    private string _statusMessage = "Available";
    private bool _isBusy;

    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = "Browsers";
    public string Description { get; set; } = string.Empty;
    public string Tags { get; set; } = string.Empty;
    public string? WingetId { get; set; }
    public string? HomepageUrl { get; set; }
    public string? RegistryMatchPattern { get; set; }
    public string? ExecutableName { get; set; }
    public string? DetectFilePath { get; set; }
    public bool AutoUpdatesBuiltIn { get; set; } = true;
    public bool IsBrowserPreset { get; set; }
    public bool IsGamingPreset { get; set; }
    public bool IsEssentialsPreset { get; set; }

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

    public string StatusLabel => IsInstalled ? "Installed" : "Available";
    public string ActionButtonText => IsInstalled ? "Reinstall" : "Install";
    public string UpdateBehaviorLabel => AutoUpdatesBuiltIn ? "Self-Updating" : "Manual / Standalone";
}
