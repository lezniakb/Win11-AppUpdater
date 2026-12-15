using Win11UpdateChecker.ViewModels;

namespace Win11UpdateChecker.Models;

public enum DriverUpdateStatus
{
    UpToDate,
    UpdateProposed,
    VendorCheckAvailable,
    Unknown
}

public sealed class DriverEntry : ObservableObject
{
    private DriverUpdateStatus _status = DriverUpdateStatus.UpToDate;
    private string? _proposedVersion;
    private string? _proposedDate;
    private string _updateSource = "Installed";
    private string? _updateTitle;
    private string? _wuaUpdateId;
    private string? _vendorDownloadUrl;
    private string _notes = string.Empty;
    private bool _isBusy;

    public string DeviceName { get; set; } = string.Empty;
    public string DeviceClass { get; set; } = "Other";
    public string Manufacturer { get; set; } = string.Empty;
    public string DriverProvider { get; set; } = string.Empty;
    public string DriverVersion { get; set; } = "Unknown";
    public string DriverDate { get; set; } = "—";
    public string HardwareId { get; set; } = string.Empty;
    public string DeviceId { get; set; } = string.Empty;
    public string InfName { get; set; } = string.Empty;
    public bool IsSigned { get; set; } = true;
    public bool IsMicrosoftInbox { get; set; }

    public DriverUpdateStatus Status
    {
        get => _status;
        set
        {
            if (SetProperty(ref _status, value))
            {
                OnPropertyChanged(nameof(StatusLabel));
                OnPropertyChanged(nameof(HasProposedUpdate));
                OnPropertyChanged(nameof(ActionButtonLabel));
            }
        }
    }

    public string? ProposedVersion
    {
        get => _proposedVersion;
        set
        {
            if (SetProperty(ref _proposedVersion, value))
                OnPropertyChanged(nameof(DisplayProposedVersion));
        }
    }

    public string? ProposedDate { get => _proposedDate; set => SetProperty(ref _proposedDate, value); }
    public string UpdateSource { get => _updateSource; set => SetProperty(ref _updateSource, value); }
    public string? UpdateTitle { get => _updateTitle; set => SetProperty(ref _updateTitle, value); }
    public string? WuaUpdateId { get => _wuaUpdateId; set => SetProperty(ref _wuaUpdateId, value); }
    public string? VendorDownloadUrl { get => _vendorDownloadUrl; set => SetProperty(ref _vendorDownloadUrl, value); }
    public string Notes { get => _notes; set => SetProperty(ref _notes, value); }
    public bool IsBusy { get => _isBusy; set => SetProperty(ref _isBusy, value); }

    public string DisplayProposedVersion => string.IsNullOrWhiteSpace(ProposedVersion) ? "—" : ProposedVersion;
    public bool HasProposedUpdate => Status == DriverUpdateStatus.UpdateProposed;

    public string StatusLabel => Status switch
    {
        DriverUpdateStatus.UpdateProposed => "Update Proposed",
        DriverUpdateStatus.VendorCheckAvailable => "Vendor Portal",
        DriverUpdateStatus.UpToDate => "Current",
        _ => "Unknown"
    };

    public string ActionButtonLabel => !string.IsNullOrWhiteSpace(WuaUpdateId)
        ? "Install Update"
        : Status == DriverUpdateStatus.UpdateProposed
            ? "Download Update"
            : !string.IsNullOrWhiteSpace(VendorDownloadUrl)
                ? (VendorDownloadUrl.Contains("catalog.update.microsoft.com", StringComparison.OrdinalIgnoreCase)
                    ? "Check Catalog"
                    : "Vendor Update")
                : "Current";
}
