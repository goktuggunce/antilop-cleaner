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
    static readonly string Preference = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AntilopCleaner", "theme.txt");

    public static void Load()
    {
        try
        {
            if (File.Exists(Preference))
                Force = File.ReadAllText(Preference).Trim() switch { "light" => false, "dark" => true, _ => null };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Force = null; }
    }

    public static void Select(Window window, bool? dark)
    {
        Force = dark;
        Apply(window);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Preference)!);
            File.WriteAllText(Preference, dark switch { true => "dark", false => "light", null => "system" });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* Session only */ }
    }

    static bool Read(string name, bool fallback) =>
        Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", name, fallback ? 1 : 0) is int v ? v != 0 : fallback;

    public static void Apply(Window w)
    {
        var dark = Force ?? !Read("AppsUseLightTheme", true);
        var glass = Environment.OSVersion.Version.Build >= 22621 && Read("EnableTransparency", true) && !SystemParameters.HighContrast;
        void Set(string key, string light, string night) { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(dark ? night : light)); b.Freeze(); w.Resources[key] = b; }
        Set("Danger", "#B51E32", "#FF929C");
        Set("Ink", "#5121BE", "#D1BFFF");
        Set("Tint", "#C9E1D8FF", "#665F43AC");
        Set("Text", "#1C1B22", "#F4F3F8"); Set("Soft", "#5B5966", "#B4B1C0"); Set("Warn", "#8A4B00", "#FFBE6B");
        Set("Accent", "#6A3DF0", "#7143E7"); Set("AccentDown", "#5427D4", "#6639E6"); Set("Ring", "#806A3DF0", "#99A88BFF");
        Set("Panel", "#B8FFFFFF", "#14FFFFFF"); Set("Edge", "#1A1C1B22", "#1FFFFFFF"); Set("Line", "#141C1B22", "#14FFFFFF");
        Set("Shine", "#CCFFFFFF", "#33FFFFFF"); Set("Control", "#E6FFFFFF", "#26FFFFFF"); Set("ControlOver", "#FFFFFFFF", "#38FFFFFF");
        Set("Track", "#1F1C1B22", "#2BFFFFFF"); Set("Gain", "#736A3DF0", "#80A88BFF"); Set("Thumb", "#4D1C1B22", "#59FFFFFF");
        Set("Bar", "#CEFFFFFF", "#DE353145"); Set("Sheet", "#F7FAF9FD", "#F72A2735"); Set("Menu", "#FAF9FD", "#2A2735"); Set("Dim", "#33100C20", "#66000000");
        void Surface(string key, string top, string bottom)
        {
            var brush = new LinearGradientBrush((Color)ColorConverter.ConvertFromString(top),
                (Color)ColorConverter.ConvertFromString(bottom), new Point(0, 0), new Point(.75, 1));
            brush.Freeze();
            w.Resources[key] = brush;
        }
        if (glass)
            Surface("Side", dark ? "#BB39334C" : "#DCF3F1FE", dark ? "#92201C32" : "#9ADCD5F9");
        else
            Set("Side", "#ECEAF6", "#262335");
        Surface("Main", dark ? "#F11D1C27" : "#F3FCFBFF", dark ? "#EB16151E" : "#E8F4F3FA");
        Surface("Frost", dark ? "#29FFFFFF" : "#D9FFFFFF", dark ? "#0FFFFFFF" : "#65FFFFFF");
        Surface("Rim", dark ? "#4AFFFFFF" : "#FFFFFFFF", dark ? "#14FFFFFF" : "#407F73A9");
        Surface("Primary", dark ? "#8151EE" : "#794BF4", "#5D32D5");

        var h = new WindowInteropHelper(w).Handle; if (h == IntPtr.Zero) return;
        if (HwndSource.FromHwnd(h)?.CompositionTarget is { } target) target.BackgroundColor = glass ? Colors.Transparent : dark ? Color.FromRgb(27, 25, 37) : Color.FromRgb(246, 245, 250);
        Dwm(h, 20, dark ? 1 : 0); Dwm(h, 33, 2); Dwm(h, 38, glass ? 3 : 1); // koyu çerçeve, yuvarlak köşe, akrilik
    }

    static void Dwm(IntPtr h, int attribute, int value) => _ = DwmSetWindowAttribute(h, attribute, ref value, 4);
    [DllImport("dwmapi")] static extern int DwmSetWindowAttribute(IntPtr h, int attribute, ref int value, int size);
}
