using System.Windows;
using System.Windows.Controls;

namespace Win11UpdateChecker.Helpers;

/// <summary>
/// Enables clean TwoWay MVVM data binding on WPF PasswordBox controls without code-behind boilerplate.
/// </summary>
public static class PasswordBoxHelper
{
    public static readonly DependencyProperty BoundPasswordProperty =
        DependencyProperty.RegisterAttached(
            "BoundPassword",
            typeof(string),
            typeof(PasswordBoxHelper),
            new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnBoundPasswordChanged));

    private static readonly DependencyProperty IsUpdatingProperty =
        DependencyProperty.RegisterAttached("IsUpdating", typeof(bool), typeof(PasswordBoxHelper), new PropertyMetadata(false));

    public static string GetBoundPassword(DependencyObject obj) => (string)obj.GetValue(BoundPasswordProperty);
    public static void SetBoundPassword(DependencyObject obj, string value) => obj.SetValue(BoundPasswordProperty, value ?? string.Empty);

    private static void OnBoundPasswordChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not PasswordBox pb) return;

        pb.PasswordChanged -= OnPasswordChanged;
        if (!(bool)pb.GetValue(IsUpdatingProperty))
        {
            var newVal = e.NewValue as string ?? string.Empty;
            if (!string.Equals(pb.Password, newVal, StringComparison.Ordinal))
                pb.Password = newVal;
        }
        pb.PasswordChanged += OnPasswordChanged;
    }

    private static void OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (sender is not PasswordBox pb) return;
        pb.SetValue(IsUpdatingProperty, true);
        try
        {
            SetBoundPassword(pb, pb.Password);
        }
        finally
        {
            pb.SetValue(IsUpdatingProperty, false);
        }
    }
}
