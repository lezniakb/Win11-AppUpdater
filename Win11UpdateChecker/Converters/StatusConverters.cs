using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using Win11UpdateChecker.Models;

namespace Win11UpdateChecker.Converters;

public sealed class AppStatusToBackgroundConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var app = System.Windows.Application.Current;
        if (value is AppUpdateStatus status && app is not null)
        {
            var key = status switch
            {
                AppUpdateStatus.UpToDate => "SuccessSoftBrush",
                AppUpdateStatus.UpdateAvailable => "WarningSoftBrush",
                AppUpdateStatus.Pinned => "InfoSoftBrush",
                AppUpdateStatus.Checking => "AccentSoftBrush",
                AppUpdateStatus.NoFeedFound => "InfoSoftBrush",
                AppUpdateStatus.Error => "DangerSoftBrush",
                _ => "ControlBackgroundBrush"
            };
            return app.TryFindResource(key) ?? System.Windows.Media.Brushes.Transparent;
        }
        return System.Windows.Media.Brushes.Transparent;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

public sealed class AppStatusToForegroundConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var app = System.Windows.Application.Current;
        if (value is AppUpdateStatus status && app is not null)
        {
            var key = status switch
            {
                AppUpdateStatus.UpToDate => "SuccessBrush",
                AppUpdateStatus.UpdateAvailable => "WarningBrush",
                AppUpdateStatus.Pinned => "InfoBrush",
                AppUpdateStatus.Checking => "AccentBrush",
                AppUpdateStatus.NoFeedFound => "InfoBrush",
                AppUpdateStatus.Error => "DangerBrush",
                _ => "TextSecondaryBrush"
            };
            return app.TryFindResource(key) ?? System.Windows.Media.Brushes.Gray;
        }
        return System.Windows.Media.Brushes.Gray;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

public sealed class DriverStatusToBackgroundConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var app = System.Windows.Application.Current;
        if (value is DriverUpdateStatus status && app is not null)
        {
            var key = status switch
            {
                DriverUpdateStatus.UpdateProposed => "WarningSoftBrush",
                DriverUpdateStatus.VendorCheckAvailable => "InfoSoftBrush",
                DriverUpdateStatus.UpToDate => "SuccessSoftBrush",
                _ => "ControlBackgroundBrush"
            };
            return app.TryFindResource(key) ?? System.Windows.Media.Brushes.Transparent;
        }
        return System.Windows.Media.Brushes.Transparent;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

public sealed class DriverStatusToForegroundConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var app = System.Windows.Application.Current;
        if (value is DriverUpdateStatus status && app is not null)
        {
            var key = status switch
            {
                DriverUpdateStatus.UpdateProposed => "WarningBrush",
                DriverUpdateStatus.VendorCheckAvailable => "InfoBrush",
                DriverUpdateStatus.UpToDate => "SuccessBrush",
                _ => "TextSecondaryBrush"
            };
            return app.TryFindResource(key) ?? System.Windows.Media.Brushes.Gray;
        }
        return System.Windows.Media.Brushes.Gray;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

public sealed class BoolToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        bool b = value is bool flag && flag;
        if (parameter?.ToString() == "Invert") b = !b;
        return b ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is Visibility v && v == Visibility.Visible;
}

public sealed class IntEqualsToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is int current && int.TryParse(parameter?.ToString(), out int expected))
            return current == expected ? Visibility.Visible : Visibility.Collapsed;
        return Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

public sealed class IntEqualsBoolConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is int current && int.TryParse(parameter?.ToString(), out int expected))
            return current == expected;
        return false;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is bool isChecked && isChecked && int.TryParse(parameter?.ToString(), out int expected))
            return expected;
        return System.Windows.Data.Binding.DoNothing;
    }
}

public sealed class LogLevelToForegroundConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var app = System.Windows.Application.Current;
        if (value is string level && app is not null)
        {
            var key = level.ToUpperInvariant() switch
            {
                "ERROR" => "DangerBrush",
                "WARN" => "WarningBrush",
                "DEBUG" => "TextMutedBrush",
                _ => "TextSecondaryBrush"
            };
            return app.TryFindResource(key) ?? System.Windows.Media.Brushes.Gray;
        }
        return System.Windows.Media.Brushes.Gray;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

public sealed class ConfigBackupStatusToBackgroundConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var app = System.Windows.Application.Current;
        if (value is ConfigBackupStatus status && app is not null)
        {
            var key = status switch
            {
                ConfigBackupStatus.BackedUp => "SuccessSoftBrush",
                ConfigBackupStatus.Outdated => "WarningSoftBrush",
                ConfigBackupStatus.NotBackedUp => "DangerSoftBrush",
                ConfigBackupStatus.ManualExportRequired => "InfoSoftBrush",
                _ => "ControlBackgroundBrush"
            };
            return app.TryFindResource(key) ?? System.Windows.Media.Brushes.Transparent;
        }
        return System.Windows.Media.Brushes.Transparent;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

public sealed class ConfigBackupStatusToForegroundConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var app = System.Windows.Application.Current;
        if (value is ConfigBackupStatus status && app is not null)
        {
            var key = status switch
            {
                ConfigBackupStatus.BackedUp => "SuccessBrush",
                ConfigBackupStatus.Outdated => "WarningBrush",
                ConfigBackupStatus.NotBackedUp => "DangerBrush",
                ConfigBackupStatus.ManualExportRequired => "InfoBrush",
                _ => "TextMutedBrush"
            };
            return app.TryFindResource(key) ?? System.Windows.Media.Brushes.Gray;
        }
        return System.Windows.Media.Brushes.Gray;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
