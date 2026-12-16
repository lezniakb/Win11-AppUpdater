using System.IO;
using System.Windows;
using Win11UpdateChecker.Models;
using Win11UpdateChecker.Services;

namespace Win11UpdateChecker.Views;

public partial class PrepareInstallDialog : Window
{
    private readonly AppEntry _app;
    public InstallRequest? ResultRequest { get; private set; }

    public PrepareInstallDialog(AppEntry app, AppSettings settings)
    {
        InitializeComponent();
        _app = app;

        if (app.IsSystemService)
        {
            TitleText.Text = $"Install Windows Service / Runtime: {app.Name}";
            SubtitleText.Text = $"{app.Name} is a Windows system feature or system-wide runtime and will NOT be placed in C:\\Tools.";

            FolderCard.Visibility = Visibility.Collapsed;
            SourceCard.Visibility = Visibility.Collapsed;
            SystemServiceCard.Visibility = Visibility.Visible;

            var cmdDesc = !string.IsNullOrWhiteSpace(app.SystemInstallCommand)
                ? $"Command to execute:\n  {app.SystemInstallCommand} {app.SystemInstallArgs}\n\nThis enables/installs the real Windows feature/service natively."
                : $"System runtime will be installed machine-wide via:\n  winget install --id \"{app.WingetId}\" -e\n\nIt will register into Program Files and Windows System PATH cleanly.";
            SystemServiceDescText.Text = cmdDesc;
        }
        else
        {
            TitleText.Text = $"Install & Prepare {app.Name}";
            SubtitleText.Text = app.IsPortable
                ? $"{app.Name} will be installed into a dedicated folder under {settings.DefaultPortableRoot}, added to User PATH, and registered in Start Menu Programs."
                : $"{app.Name} is not currently detected on this PC. Confirm the installation details below before proceeding.";

            var folderName = string.IsNullOrWhiteSpace(app.DefaultFolderName)
                ? CatalogService.SanitizeFolderName(app.Name)
                : app.DefaultFolderName;
            var root = string.IsNullOrWhiteSpace(settings.DefaultPortableRoot) ? @"C:\Tools" : settings.DefaultPortableRoot;
            FolderTextBox.Text = Path.Combine(root, folderName);

            AddToPathCheckBox.IsChecked = app.IsPortable && settings.AddPortableToUserPathByDefault;
            StartMenuShortcutCheckBox.IsChecked = app.IsPortable && settings.CreateStartMenuShortcutsForTools;
            DesktopShortcutCheckBox.IsChecked = settings.CreateDesktopShortcutsForApps;

            // Hide folder picker if this is a standard non-portable winget installer
            if (!app.IsPortable && !string.IsNullOrWhiteSpace(app.WingetId))
            {
                FolderCard.Visibility = Visibility.Collapsed;
            }

            bool hasDirect = !string.IsNullOrWhiteSpace(app.DirectDownloadUrl) || !string.IsNullOrWhiteSpace(app.GithubRepo);
            bool hasWinget = !string.IsNullOrWhiteSpace(app.WingetId);

            PortableRadio.IsEnabled = hasDirect;
            WingetRadio.IsEnabled = hasWinget;

            if (app.IsPortable && hasDirect)
                PortableRadio.IsChecked = true;
            else if (hasWinget)
                WingetRadio.IsChecked = true;
            else
                PortableRadio.IsChecked = true;

            var details = new List<string>();
            if (!string.IsNullOrWhiteSpace(app.WingetId)) details.Add($"winget ID: {app.WingetId}");
            if (!string.IsNullOrWhiteSpace(app.GithubRepo)) details.Add($"GitHub: {app.GithubRepo}");
            if (!string.IsNullOrWhiteSpace(app.DirectDownloadUrl)) details.Add($"Direct Asset: {app.DirectDownloadUrl}");
            if (details.Count == 0 && !string.IsNullOrWhiteSpace(app.HomepageUrl)) details.Add($"Homepage: {app.HomepageUrl}");
            SourceDetailsText.Text = string.Join("\n", details);
        }

        SourceInitialized += (_, _) => ThemeService.ApplyWindowTitleBarTheme(this);
    }

    private void BrowseButton_Click(object sender, RoutedEventArgs e)
    {
        using var dialog = new System.Windows.Forms.FolderBrowserDialog
        {
            Description = $"Choose installation folder for {_app.Name}",
            UseDescriptionForTitle = true,
            ShowNewFolderButton = true
        };
        if (Directory.Exists(FolderTextBox.Text))
            dialog.SelectedPath = FolderTextBox.Text;

        if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
        {
            FolderTextBox.Text = dialog.SelectedPath;
        }
    }

    private void AcceptButton_Click(object sender, RoutedEventArgs e)
    {
        if (_app.IsSystemService)
        {
            ResultRequest = new InstallRequest(
                _app,
                string.Empty,
                AddToUserPath: false,
                UsePortableDirectDownload: false,
                CreateStartMenuShortcut: false);
            DialogResult = true;
            Close();
            return;
        }

        var folder = FolderTextBox.Text.Trim();
        if (_app.IsPortable && string.IsNullOrWhiteSpace(folder))
        {
            System.Windows.MessageBox.Show(this, "Please specify a valid folder path.", "Invalid Folder", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        ResultRequest = new InstallRequest(
            _app,
            _app.IsPortable ? folder : string.Empty,
            AddToPathCheckBox.IsChecked == true,
            PortableRadio.IsChecked == true,
            StartMenuShortcutCheckBox.IsChecked == true,
            DesktopShortcutCheckBox.IsChecked == true);

        DialogResult = true;
        Close();
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
