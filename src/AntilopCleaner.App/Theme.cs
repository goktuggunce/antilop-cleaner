using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;
namespace AntilopCleaner.App;

/// <summary>Renkler ve pencere camı. Windows temasını izler; cam kapalıysa düz renge döner.</summary>
public static class Theme
{
    public static bool? Force { get; set; }
    static bool Read(string name, bool fallback) =>
        Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", name, fallback ? 1 : 0) is int v ? v != 0 : fallback;

    public static void Apply(Window w)
    {
        var dark = Force ?? !Read("AppsUseLightTheme", true);
        var glass = Environment.OSVersion.Version.Build >= 22621 && Read("EnableTransparency", true) && !SystemParameters.HighContrast;
        void Set(string key, string light, string night) { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(dark ? night : light)); b.Freeze(); w.Resources[key] = b; }
        Set("Text", "#1C1B22", "#F4F3F8"); Set("Soft", "#5B5966", "#B4B1C0"); Set("Warn", "#8A4B00", "#FFBE6B");
        Set("Accent", "#6A3DF0", "#7A50F5"); Set("AccentDown", "#5427D4", "#6639E6"); Set("Ring", "#806A3DF0", "#99A88BFF");
        Set("Panel", "#B8FFFFFF", "#14FFFFFF"); Set("Edge", "#1A1C1B22", "#1FFFFFFF"); Set("Line", "#141C1B22", "#14FFFFFF");
        Set("Shine", "#CCFFFFFF", "#33FFFFFF"); Set("Control", "#E6FFFFFF", "#26FFFFFF"); Set("ControlOver", "#FFFFFFFF", "#38FFFFFF");
        Set("Track", "#1F1C1B22", "#2BFFFFFF"); Set("Gain", "#736A3DF0", "#80A88BFF"); Set("Thumb", "#4D1C1B22", "#59FFFFFF");
        Set("Bar", "#B3FAF9FD", "#A62A2735"); Set("Sheet", "#F7FAF9FD", "#F72A2735"); Set("Menu", "#FAF9FD", "#2A2735"); Set("Dim", "#33100C20", "#66000000");
        Set("Side", glass ? "#A6F1EFF7" : "#E9E7F0", glass ? "#8014111D" : "#1D1A27");
        Set("Main", glass ? "#D9F6F5FA" : "#F6F5FA", glass ? "#D91B1925" : "#1B1925");

        var h = new WindowInteropHelper(w).Handle; if (h == IntPtr.Zero) return;
        if (HwndSource.FromHwnd(h)?.CompositionTarget is { } target) target.BackgroundColor = glass ? Colors.Transparent : dark ? Color.FromRgb(27, 25, 37) : Color.FromRgb(246, 245, 250);
        Dwm(h, 20, dark ? 1 : 0); Dwm(h, 33, 2); Dwm(h, 38, glass ? 3 : 1); // koyu çerçeve, yuvarlak köşe, akrilik
    }

    static void Dwm(IntPtr h, int attribute, int value) => _ = DwmSetWindowAttribute(h, attribute, ref value, 4);
    [DllImport("dwmapi")] static extern int DwmSetWindowAttribute(IntPtr h, int attribute, ref int value, int size);
}
