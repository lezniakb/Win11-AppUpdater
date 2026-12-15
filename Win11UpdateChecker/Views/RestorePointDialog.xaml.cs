using System.Windows;
using Win11UpdateChecker.Services;

namespace Win11UpdateChecker.Views;

public enum RestorePointDialogDecision
{
    Cancel,
    CreatedAndProceed,
    SkipAndProceed
}

public partial class RestorePointDialog : Window
{
    private readonly RestorePointService _restorePointService;
    private readonly bool _isDriverUpdate;
    private readonly Action<string>? _onLog;

    public RestorePointDialogDecision Decision { get; private set; } = RestorePointDialogDecision.Cancel;

    public RestorePointDialog(
        RestorePointService restorePointService,
        string targetName,
        bool isDriverUpdate,
        string defaultPrefix,
        bool defaultBypassCooldown,
        Action<string>? onLog = null)
    {
        InitializeComponent();
        _restorePointService = restorePointService;
        _isDriverUpdate = isDriverUpdate;
        _onLog = onLog;

        TargetSummaryText.Text = isDriverUpdate
            ? $"You are about to update a hardware driver ({targetName}). Creating a Windows System Restore Point first is strongly recommended so you can easily roll back if needed."
            : $"You are about to update {targetName}. Would you like to create a Windows System Restore Point before proceeding?";

        DescriptionTextBox.Text = $"{defaultPrefix} - Before updating {targetName}";
        BypassCooldownCheckBox.IsChecked = defaultBypassCooldown;

        SourceInitialized += (_, _) => ThemeService.ApplyWindowTitleBarTheme(this);
        Loaded += RestorePointDialog_Loaded;
    }

    private async void RestorePointDialog_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            var points = await _restorePointService.GetExistingRestorePointsAsync();
            if (points.Count == 0)
            {
                LastRestorePointText.Text = "No existing restore points detected on this PC.";
            }
            else
            {
                var latest = points[0];
                var age = DateTime.Now - latest.CreatedAt;
                var ageNote = age.TotalHours < 24 && latest.CreatedAt != DateTime.MinValue
                    ? " (within last 24h — Windows cooldown may apply unless override is checked)"
                    : string.Empty;
                LastRestorePointText.Text = $"#{latest.SequenceNumber} · {latest.FormattedDate} — {latest.Description}{ageNote}";
            }
        }
        catch
        {
            LastRestorePointText.Text = "Could not query existing restore points.";
        }
    }

    private async void CreateButton_Click(object sender, RoutedEventArgs e)
    {
        ErrorBanner.Visibility = Visibility.Collapsed;
        EnableProtectionButton.Visibility = Visibility.Collapsed;
        SetBusy(true, "Creating Windows System Restore Point (this may take 10–30 seconds)...");

        var desc = string.IsNullOrWhiteSpace(DescriptionTextBox.Text)
            ? "Win11UpdateChecker Restore Point"
            : DescriptionTextBox.Text.Trim();

        var result = await _restorePointService.CreateRestorePointAsync(
            desc,
            _isDriverUpdate,
            BypassCooldownCheckBox.IsChecked == true,
            _onLog);

        SetBusy(false);

        if (result.Success)
        {
            Decision = RestorePointDialogDecision.CreatedAndProceed;
            DialogResult = true;
            Close();
        }
        else
        {
            ErrorText.Text = result.Message;
            ErrorBanner.Visibility = Visibility.Visible;
            if (result.Message.Contains("disabled", StringComparison.OrdinalIgnoreCase))
            {
                EnableProtectionButton.Visibility = Visibility.Visible;
            }
        }
    }

    private async void EnableProtectionButton_Click(object sender, RoutedEventArgs e)
    {
        SetBusy(true, "Enabling System Protection on drive C:...");
        var (ok, msg) = await _restorePointService.EnableSystemProtectionOnDriveCAsync();
        SetBusy(false);

        if (ok)
        {
            ErrorBanner.Visibility = Visibility.Collapsed;
            _onLog?.Invoke(msg);
            System.Windows.MessageBox.Show(this, msg + "\n\nYou can now click 'Create Restore Point & Continue'.", "System Protection Enabled", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        else
        {
            ErrorText.Text = msg;
            ErrorBanner.Visibility = Visibility.Visible;
        }
    }

    private void SkipButton_Click(object sender, RoutedEventArgs e)
    {
        Decision = RestorePointDialogDecision.SkipAndProceed;
        DialogResult = true;
        Close();
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        Decision = RestorePointDialogDecision.Cancel;
        DialogResult = false;
        Close();
    }

    private void SetBusy(bool busy, string? status = null)
    {
        ProgressPanel.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        if (status is not null) ProgressStatusText.Text = status;
        CreateButton.IsEnabled = !busy;
        SkipButton.IsEnabled = !busy;
        CancelButton.IsEnabled = !busy;
        DescriptionTextBox.IsEnabled = !busy;
    }
}
