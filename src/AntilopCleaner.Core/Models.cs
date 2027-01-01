using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text.RegularExpressions;
using Microsoft.Win32;
namespace AntilopCleaner.Core;

public enum Risk { Safe, Review }

/// <summary>Whole: klasör ya tamamen silinir ya hiç. PerFile: her dosya tek tek değerlendirilir.</summary>
public enum ItemMode { Whole, PerFile }

/// <param name="Label">Ekranda yolun yerine gösterilecek ad.</param>
/// <param name="Companion">Öğeyle birlikte silinmesi gereken kayıt dosyası.</param>
public sealed record CleanItem(string Path, long Size, bool IsDirectory, string Root, string? Label = null, string? Companion = null)
{
    public string Display => Label ?? Path;
}

public sealed record CleanRule(string Id, Text Title, Text Why, Risk Risk, ItemMode Mode,
    string[] Processes, TimeSpan MinAge, Func<ScanContext, IEnumerable<CleanItem>> Find)
{
    public bool AlwaysPermanent { get; init; }
    /// <summary>Kutuya taşınmadan, kalıcı olarak mı silinir?</summary>
    public bool Permanent => Risk == Risk.Safe || AlwaysPermanent;
}

public sealed record RuleScan(CleanRule Rule, IReadOnlyList<CleanItem> Items, string? RunningApp, string? Error)
{
    public long Size { get; } = Items.Sum(i => i.Size);
}

public sealed record Folders(string Local, string Roaming, string LocalLow, string Downloads)
{
    public string Temp => Path.Combine(Local, "Temp");
    public IReadOnlyList<string> SteamLibraries { get; init; } = [];
    /// <summary>Her diskte yalnızca bu kullanıcıya ait Geri Dönüşüm Kutusu klasörü.</summary>
    public IReadOnlyList<string> RecycleBins { get; init; } = [];

    public static Folders Current()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var f = new Folders(local, Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            Path.Combine(Path.GetDirectoryName(local) ?? "", "LocalLow"), DownloadsPath()) { SteamLibraries = FindSteamLibraries(), RecycleBins = FindBins() };
        foreach (var p in new[] { f.Local, f.Roaming, f.LocalLow, f.Downloads })
            if (!SafeFs.IsFullPath(p)) throw new InvalidOperationException("Kullanıcı klasörleri bulunamadı.");
        return f;
    }

    public static IEnumerable<DriveInfo> Drives() => DriveInfo.GetDrives().Where(d => d.DriveType is DriveType.Fixed or DriveType.Removable && d.IsReady);

    static List<string> FindBins() =>
        WindowsIdentity.GetCurrent().User?.Value is { } sid ? Drives().Select(d => Path.Combine(d.Name, "$Recycle.Bin", sid)).ToList() : [];

    static List<string> FindSteamLibraries()
    {
        try
        {
            if (Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) is not string steam) return [];
            steam = Path.GetFullPath(steam);
            var list = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
            return ParseSteamLibraries(File.Exists(list) ? File.ReadAllText(list) : "").Prepend(steam).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return []; }
    }

    public static IEnumerable<string> ParseSteamLibraries(string vdf) =>
        Regex.Matches(vdf, "\"path\"\\s+\"([^\"]+)\"").Cast<Match>().Select(m => m.Groups[1].Value.Replace(@"\\", @"\")).Where(SafeFs.IsFullPath);

    static string DownloadsPath()
    {
        try { return SHGetKnownFolderPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"), 0, IntPtr.Zero); }
        catch { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"); }
    }

    [DllImport("shell32", CharSet = CharSet.Unicode, ExactSpelling = true, PreserveSig = false)]
    static extern string SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, IntPtr token);
}
