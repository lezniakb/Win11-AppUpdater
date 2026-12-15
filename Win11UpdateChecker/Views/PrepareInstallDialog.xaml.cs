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

        TitleText.Text = $"Install & Prepare {app.Name}";
        SubtitleText.Text = app.IsPortable
            ? $"{app.Name} does not have a dedicated folder or is not installed yet. Confirm the target directory below to prepare the folder and install it."
            : $"{app.Name} is not currently detected on this PC. Confirm the installation details below before proceeding.";

        var folderName = string.IsNullOrWhiteSpace(app.DefaultFolderName)
            ? CatalogService.SanitizeFolderName(app.Name)
            : app.DefaultFolderName;
        var root = string.IsNullOrWhiteSpace(settings.DefaultPortableRoot) ? @"C:\Tools" : settings.DefaultPortableRoot;
        FolderTextBox.Text = Path.Combine(root, folderName);

        AddToPathCheckBox.IsChecked = app.IsPortable && settings.AddPortableToUserPathByDefault;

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
        var folder = FolderTextBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(folder))
        {
            System.Windows.MessageBox.Show(this, "Please specify a valid folder path.", "Invalid Folder", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        ResultRequest = new InstallRequest(
            _app,
            folder,
            AddToPathCheckBox.IsChecked == true,
            PortableRadio.IsChecked == true);

        DialogResult = true;
        Close();
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
