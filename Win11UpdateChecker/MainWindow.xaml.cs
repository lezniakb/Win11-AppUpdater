using System.Windows;
using Win11UpdateChecker.Models;
using Win11UpdateChecker.Services;
using Win11UpdateChecker.ViewModels;

namespace Win11UpdateChecker;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;

    public MainWindow(SettingsService settingsService, AppSettings settings)
    {
        InitializeComponent();
        _viewModel = new MainViewModel(settingsService, settings)
        {
            OwnerWindow = this
        };
        DataContext = _viewModel;

        SourceInitialized += (_, _) => ThemeService.ApplyWindowTitleBarTheme(this);
        Loaded += MainWindow_Loaded;
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        await _viewModel.InitializeOnWindowLoadedAsync();
    }
}
