using System.Windows;
using Win11UpdateChecker.Services;
using Win11UpdateChecker.Views;

namespace Win11UpdateChecker;

public partial class App : System.Windows.Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += (_, args) =>
        {
            var full = DiagnosticLogger.FormatExceptionFull(args.Exception);
            DiagnosticLogger.Error("UnhandledUI", args.Exception.Message, args.Exception);

            try
            {
                var dlg = new ErrorDetailsDialog(
                    "Unhandled UI Exception",
                    args.Exception.Message,
                    full);
                if (MainWindow is not null && MainWindow.IsLoaded)
                    dlg.Owner = MainWindow;
                dlg.ShowDialog();
            }
            catch
            {
                System.Windows.MessageBox.Show(full, "Unhandled Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }

            args.Handled = true;
        };

        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception ex)
                DiagnosticLogger.Error("UnhandledDomain", ex.Message, ex);
        };

        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            DiagnosticLogger.Error("UnobservedTask", args.Exception.Message, args.Exception);
            args.SetObserved();
        };

        var settingsService = new SettingsService();
        var settings = settingsService.Load();
        DiagnosticLogger.VerboseEnabled = settings.EnableVerboseLogging;
        ThemeService.ApplyTheme(settings.Theme);

        var mainWindow = new MainWindow(settingsService, settings);
        MainWindow = mainWindow;
        mainWindow.Show();
    }
}
