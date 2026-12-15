using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Win32;
using Win11UpdateChecker.Models;

namespace Win11UpdateChecker.Services;

public static class ThemeService
{
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    public static bool IsCurrentlyDark { get; private set; } = true;

    public static void ApplyTheme(AppThemeMode mode)
    {
        bool useDark = mode switch
        {
            AppThemeMode.Dark => true,
            AppThemeMode.Light => false,
            AppThemeMode.System => IsWindowsDarkMode(),
            _ => true
        };

        IsCurrentlyDark = useDark;

        var app = System.Windows.Application.Current;
        if (app is null) return;

        var themeUri = new Uri(useDark ? "Themes/DarkTheme.xaml" : "Themes/LightTheme.xaml", UriKind.Relative);
        var sharedUri = new Uri("Themes/SharedStyles.xaml", UriKind.Relative);

        app.Resources.MergedDictionaries.Clear();
        app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = themeUri });
        app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = sharedUri });

        foreach (Window win in app.Windows)
        {
            ApplyWindowTitleBarTheme(win, useDark);
        }
    }

    public static void ApplyWindowTitleBarTheme(Window window, bool? darkOverride = null)
    {
        bool useDark = darkOverride ?? IsCurrentlyDark;
        try
        {
            var hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero) return;
            int value = useDark ? 1 : 0;
            DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref value, sizeof(int));
        }
        catch
        {
            // Ignore on unsupported builds
        }
    }

    private static bool IsWindowsDarkMode()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            if (key?.GetValue("AppsUseLightTheme") is int val)
                return val == 0;
        }
        catch { }
        return true;
    }
}
