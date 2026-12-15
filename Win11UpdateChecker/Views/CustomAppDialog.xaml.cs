using System.Windows;
using Win11UpdateChecker.Models;
using Win11UpdateChecker.Services;

namespace Win11UpdateChecker.Views;

public partial class CustomAppDialog : Window
{
    public AppEntry? CreatedApp { get; private set; }

    public CustomAppDialog()
    {
        InitializeComponent();
        CategoryCombo.ItemsSource = CatalogService.Categories.Where(c => c != "All Categories").ToList();
        CategoryCombo.SelectedIndex = 0;
        SourceInitialized += (_, _) => ThemeService.ApplyWindowTitleBarTheme(this);
    }

    private void AddButton_Click(object sender, RoutedEventArgs e)
    {
        var name = NameBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            System.Windows.MessageBox.Show(this, "Please enter an application name.", "Missing Name", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var github = GithubRepoBox.Text.Trim();
        var winget = WingetIdBox.Text.Trim();
        var exe = ExeNameBox.Text.Trim();
        var pattern = AssetPatternBox.Text.Trim();
        bool isPortable = PortableCheckBox.IsChecked == true;

        var method = isPortable && !string.IsNullOrWhiteSpace(github)
            ? (pattern.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? AppUpdateMethod.GitHubPortableExe : AppUpdateMethod.GitHubPortableZip)
            : !string.IsNullOrWhiteSpace(winget)
                ? AppUpdateMethod.Winget
                : AppUpdateMethod.ManualDownload;

        CreatedApp = new AppEntry
        {
            Id = "custom-" + Guid.NewGuid().ToString("N")[..8],
            Name = name,
            Category = CategoryCombo.SelectedItem?.ToString() ?? "Utilities",
            WingetId = string.IsNullOrWhiteSpace(winget) ? null : winget,
            GithubRepo = string.IsNullOrWhiteSpace(github) ? null : github,
            GithubAssetPattern = string.IsNullOrWhiteSpace(pattern) ? null : pattern,
            ExecutableName = string.IsNullOrWhiteSpace(exe) ? null : exe,
            RegistryMatchName = name,
            DefaultFolderName = CatalogService.SanitizeFolderName(name),
            IsPortable = isPortable,
            IsSystemCritical = CriticalCheckBox.IsChecked == true,
            IsCustom = true,
            UpdateMethod = method,
            HomepageUrl = !string.IsNullOrWhiteSpace(github) ? $"https://github.com/{github}" : null
        };

        DialogResult = true;
        Close();
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
