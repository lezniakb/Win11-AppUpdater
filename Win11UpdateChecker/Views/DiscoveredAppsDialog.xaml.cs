using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Win11UpdateChecker.Models;
using Win11UpdateChecker.Services;

namespace Win11UpdateChecker.Views;

public partial class DiscoveredAppsDialog : Window
{
    private readonly List<DiscoveredAppCandidate> _candidates;
    private readonly ICollectionView _view;

    public List<DiscoveredAppCandidate> SelectedCandidates { get; private set; } = new();

    public DiscoveredAppsDialog(List<DiscoveredAppCandidate> candidates)
    {
        InitializeComponent();
        _candidates = candidates.Where(c => !c.AlreadyMonitored).ToList();
        _view = CollectionViewSource.GetDefaultView(_candidates);
        CandidatesGrid.ItemsSource = _view;
        CountLabel.Text = $"{_candidates.Count} unmonitored apps detected";

        SourceInitialized += (_, _) => ThemeService.ApplyWindowTitleBarTheme(this);
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        var q = SearchBox.Text.Trim();
        _view.Filter = obj =>
        {
            if (obj is not DiscoveredAppCandidate c) return false;
            if (string.IsNullOrWhiteSpace(q)) return true;
            return c.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                   c.Publisher.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                   (c.WingetId?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false) ||
                   c.Source.Contains(q, StringComparison.OrdinalIgnoreCase);
        };
    }

    private void AddSelectedButton_Click(object sender, RoutedEventArgs e)
    {
        SelectedCandidates = _candidates.Where(c => c.IsSelected).ToList();
        DialogResult = true;
        Close();
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
