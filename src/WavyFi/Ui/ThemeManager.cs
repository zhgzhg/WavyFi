using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Win32;
using WavyFi.Controls;
using WavyFi.Theming;

namespace WavyFi.Ui;

/// <summary>
/// Puts the chosen color theme in place. A theme is a resource dictionary
/// of named colors (Themes/Dark.xaml, Themes/Light.xaml). The control styles
/// and the window refer to those names with DynamicResource, so swapping
/// the dictionary recolors everything on screen, while the app runs.
/// "Automatic" means the theme Windows uses for apps, and follows Windows
/// when that setting changes.
/// </summary>
public static class ThemeManager
{
    /// <summary>What the switch is set to.</summary>
    public static ThemeChoice Choice { get; private set; } = ThemeChoices.Default;

    /// <summary>Which theme is in place. App.xaml starts with the dark one.</summary>
    public static bool IsLight { get; private set; }

    /// <summary>Raised after another theme was put in place.</summary>
    public static event Action? Changed;

    public static void Apply(ThemeChoice choice)
    {
        Choice = choice;
        bool light = ThemeChoices.IsLight(choice, WindowsUsesLightForApps());
        if (light == IsLight) return;

        var theme = new ResourceDictionary
        {
            Source = new Uri($"pack://application:,,,/Themes/{(light ? "Light" : "Dark")}.xaml"),
        };
        // The graphs redraw when their brushes change, which the swap below
        // causes: they must find the new theme's line colors by then.
        GraphPalette.Use(theme);

        var dictionaries = Application.Current.Resources.MergedDictionaries;
        int current = 0;
        for (int i = 0; i < dictionaries.Count; i++)
            if (dictionaries[i].Contains("Theme.Window"))
                current = i;
        dictionaries[current] = theme;

        IsLight = light;
        Changed?.Invoke();
    }

    /// <summary>Keeps a window in step with the theme where the resource
    /// swap does not reach: its title bar, which Windows draws, and the
    /// moment Windows itself changes between light and dark.</summary>
    public static void Attach(Window window)
    {
        void DressTitleBar()
        {
            var handle = new WindowInteropHelper(window).Handle;
            if (handle == IntPtr.Zero) return;
            int dark = IsLight ? 0 : 1;
            _ = DwmSetWindowAttribute(handle, UseImmersiveDarkMode, ref dark, sizeof(int));
            // Windows 10 repaints the title bar only when the frame changes.
            _ = SetWindowPos(handle, IntPtr.Zero, 0, 0, 0, 0,
                NoMove | NoSize | NoZOrder | NoActivate | FrameChanged);
        }

        window.SourceInitialized += (_, _) =>
        {
            DressTitleBar();
            HwndSource.FromHwnd(new WindowInteropHelper(window).Handle)?.AddHook(WatchWindowsSetting);
        };
        Changed += DressTitleBar;
        window.Closed += (_, _) => Changed -= DressTitleBar;
    }

    private static IntPtr WatchWindowsSetting(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        // Windows announces a light/dark change with this message and name.
        if (message == SettingChange && Choice == ThemeChoice.Automatic && lParam != IntPtr.Zero &&
            Marshal.PtrToStringUni(lParam) == "ImmersiveColorSet")
            Apply(Choice);
        return IntPtr.Zero;
    }

    /// <summary>Settings > Personalization > Colors > "Choose your default
    /// app mode". Light when Windows does not say: that is its own default.</summary>
    private static bool WindowsUsesLightForApps()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is not int value || value != 0;
        }
        catch
        {
            return true;
        }
    }

    private const int SettingChange = 0x001A;          // WM_SETTINGCHANGE
    private const int UseImmersiveDarkMode = 20;       // DWMWA_USE_IMMERSIVE_DARK_MODE
    private const uint NoSize = 0x0001, NoMove = 0x0002, NoZOrder = 0x0004,
        NoActivate = 0x0010, FrameChanged = 0x0020;    // SWP_*

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);
}
