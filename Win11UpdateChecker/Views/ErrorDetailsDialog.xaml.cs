using System.IO;
using System.Windows;
using Win11UpdateChecker.Services;

namespace Win11UpdateChecker.Views;

public partial class ErrorDetailsDialog : Window
{
    public ErrorDetailsDialog(string title, string summary, string verboseDetails)
    {
        InitializeComponent();
        TitleText.Text = title;
        SummaryText.Text = summary;
        DetailsTextBox.Text = verboseDetails;
        SourceInitialized += (_, _) => ThemeService.ApplyWindowTitleBarTheme(this);
    }

    private void CopyButton_Click(object sender, RoutedEventArgs e)
    {
        var payload = $"{TitleText.Text}\r\n{SummaryText.Text}\r\n\r\n{DetailsTextBox.Text}";
        System.Windows.Clipboard.SetText(payload);
    }

    private void OpenLogFileButton_Click(object sender, RoutedEventArgs e)
    {
        if (File.Exists(DiagnosticLogger.CurrentLogFilePath))
            ProcessRunner.OpenUrl(DiagnosticLogger.CurrentLogFilePath);
        else
            ProcessRunner.OpenFolder(DiagnosticLogger.LogsDirectory);
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();
}
