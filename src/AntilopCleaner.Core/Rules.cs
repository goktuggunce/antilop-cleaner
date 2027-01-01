using System.Text.RegularExpressions;
namespace AntilopCleaner.Core;

public enum TempKind { Ordinary, VisualStudio, Project, Ai }
public sealed record TempEntry(CleanItem Item, DateTime TouchedUtc, TempKind Kind);

public sealed class ScanContext
{
    readonly Lazy<List<TempEntry>> _temp;
    public Folders Folders { get; }
    public DateTime NowUtc { get; }
    public CancellationToken Token { get; }
    /// <summary>Yalnızca bu diskteki yollar taranır; null ise hepsi.</summary>
    public string? Drive { get; }
    public bool OnDrive(string path) => Drive is null || string.Equals(Path.GetPathRoot(path), Drive, StringComparison.OrdinalIgnoreCase);
    public IReadOnlyList<TempEntry> Temp => _temp.Value;

    public ScanContext(Folders folders, DateTime nowUtc, CancellationToken token, string? drive = null)
    {
        (Folders, NowUtc, Token, Drive) = (folders, nowUtc, token, drive);
        _temp = new(() => TempScan.Read(this).ToList());
    }
}

public static class TempScan
{
    public static IEnumerable<TempEntry> Read(ScanContext c)
    {
        if (!c.OnDrive(c.Folders.Temp)) yield break;
        foreach (var e in SafeFs.Children(c.Folders.Temp))
        {
            c.Token.ThrowIfCancellationRequested();
            if (Is(e, ".net")) continue; // tek dosyalık .NET uygulamaları (AntilopCleaner dahil) buradan çalışır
            if (e.IsFolder && IsPendingVisualStudioUpdate(e)) continue;
            if (Is(e, "claude") && e.IsFolder)
            {
                foreach (var x in SafeFs.Children(e.FullName))
                {
                    if (Is(x, "s") && x.IsFolder) { foreach (var s in SafeFs.Children(x.FullName)) if (Make(s, true) is { } t) yield return t; }
                    else if (Make(x, true) is { } t) yield return t;
                }
                continue;
            }
            if (Make(e, e.Name.StartsWith("codex", StringComparison.OrdinalIgnoreCase)) is { } entry) yield return entry;
        }

        TempEntry? Make(Entry e, bool ai)
        {
            if (SafeFs.Inspect(e, c.Token) is not { } i) return null;
            var kind = ai ? TempKind.Ai
                : e.IsFolder && IsVisualStudio(e) ? TempKind.VisualStudio
                : i.HasProjectFiles ? TempKind.Project : TempKind.Ordinary;
            return new(new(e.FullName, i.Size, e.IsFolder, c.Folders.Temp), i.TouchedUtc, kind);
        }
    }

    static bool Is(Entry e, string name) => e.Name.Equals(name, StringComparison.OrdinalIgnoreCase);

    static readonly string[] PackageExtensions = [".vsix", ".cab", ".msi", ".exe", ".zip", ".nupkg"];

    public static bool IsVisualStudio(Entry d)
    {
        if (!Regex.IsMatch(d.Name, @"^[a-z0-9]{8}\.[a-z0-9]{3}$", RegexOptions.CultureInvariant)) return false;
        var names = SafeFs.Children(d.FullName).Select(x => x.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return names.Contains("Assets") && (names.Contains("vs_installer.exe") || names.Contains("InstallCleanup.exe") || names.Contains("PrecheckTools"));
    }

    // Kurulmayı bekleyen güncelleme. Silinirse Visual Studio aynı klasörü yeniden indirir, yer açılmaz.
    public static bool IsPendingVisualStudioUpdate(Entry d)
    {
        if (!Regex.IsMatch(d.Name, @"^[a-z0-9]{8}$", RegexOptions.CultureInvariant)) return false;
        var kids = SafeFs.Children(d.FullName);
        return kids.Count > 0
            && kids.All(k => k.IsFolder && Regex.IsMatch(k.Name, @"\.[0-9A-F]{20}$", RegexOptions.CultureInvariant))
            && SafeFs.FilesUnder(d.FullName).All(f => PackageExtensions.Contains(f.Extension, StringComparer.OrdinalIgnoreCase));
    }
}

public static class Rules
{
    public static readonly TimeSpan Day = TimeSpan.FromHours(24);

    // Yalnızca yeniden oluşan klasörler. Aynı yerde çerezler ve oturumlar durduğu için üst klasör asla silinmez.
    static readonly string[] ChromiumCaches = ["Cache", "Code Cache", "GPUCache", "DawnGraphiteCache", "DawnWebGPUCache", "GrShaderCache", "GraphiteDawnCache", "ShaderCache"];

    public static IReadOnlyList<CleanRule> All { get; } =
    [
        Temp("temp", new("Geçici dosyalar", "Temporary files"), new("Programların çalışırken oluşturup silmediği dosyalar.", "Files that programs created while running and never removed."), Risk.Safe, TempKind.Ordinary),
        Temp("visual-studio", new("Visual Studio kurulum kalıntıları", "Visual Studio setup leftovers"), new("Kurulumdan sonra geride kalan kopyalar. Visual Studio silinmez.", "Copies left behind after setup. Visual Studio itself is not removed."), Risk.Safe, TempKind.VisualStudio),
        Files("npm", new("npm önbelleği", "npm cache"), new("İndirilen paketlerin kopyaları. npm gerekince yeniden indirir.", "Copies of downloaded packages. npm downloads them again when needed."), [], f => [P(f.Local, "npm-cache", "_cacache")]),
        Files("pip", new("pip önbelleği", "pip cache"), new("İndirilen Python paketlerinin kopyaları. pip gerekince yeniden indirir.", "Copies of downloaded Python packages. pip downloads them again when needed."), [], f => [P(f.Local, "pip", "cache")]),
        new("uv", new("uv önbelleği", "uv cache"), new("İndirilen Python paketlerinin kopyaları. uv gerekince yeniden indirir.", "Copies of downloaded Python packages. uv downloads them again when needed."), Risk.Safe, ItemMode.Whole, ["uv", "uvx"], Day, FindUv),
        Files("nuget", new("NuGet önbelleği", "NuGet cache"), new("Paket aramalarından kalan veriler. Projelerindeki paketler silinmez.", "Data left from package searches. Packages in your projects are not removed."), [], f => [P(f.Local, "NuGet", "v3-cache")]),
        Files("shader", new("Ekran kartı önbelleği", "Graphics card cache"), new("Oyunların hazırladığı görüntü verileri. Silersen oyunlar ilk açılışta biraz takılabilir.", "Graphics data prepared by games. Games may stutter a little the first time you open them."), [],
            f => [P(f.Local, "NVIDIA", "DXCache"), P(f.Local, "NVIDIA", "GLCache"), P(f.Local, "AMD", "DxCache"), P(f.Local, "AMD", "DxcCache"), P(f.Local, "AMD", "VkCache"), P(f.Local, "D3DSCache"), P(f.LocalLow, "Intel", "ShaderCache")]),
        Files("steam", new("Steam önbelleği", "Steam cache"), new("Mağaza ve topluluk sayfalarından kalan veriler. Oyunların silinmez.", "Data left from store and community pages. Your games are not removed."), ["steam", "steamwebhelper"], f => Chromium(P(f.Local, "Steam", "htmlcache"))),
        new("steam-games", new("Steam oyun önbelleği", "Steam game cache"), new("Oyunların hazırladığı görüntü verileri. Oyunların ve kayıtların silinmez, oyunlar ilk açılışta biraz takılabilir.", "Graphics data prepared for games. Games and saves are not removed. Games may stutter a little the first time you open them."), Risk.Safe, ItemMode.Whole, ["steam"], Day, FindSteamGameCaches),
        Files("epic", new("Epic Games önbelleği", "Epic Games cache"), new("Mağaza sayfalarından kalan veriler. Oyunların silinmez.", "Data left from store pages. Your games are not removed."), ["EpicGamesLauncher", "EpicWebHelper"],
            f => Subdirs(P(f.Local, "EpicGamesLauncher", "Saved")).Where(d => Path.GetFileName(d).StartsWith("webcache", StringComparison.OrdinalIgnoreCase)).SelectMany(Chromium)),
        Files("discord", new("Discord önbelleği", "Discord cache"), new("Daha önce açtığın resim ve videolar. Mesajların silinmez.", "Images and videos you have already opened. Your messages are not removed."), ["Discord", "DiscordPTB", "DiscordCanary"],
            f => new[] { "discord", "discordptb", "discordcanary" }.SelectMany(n => Chromium(P(f.Roaming, n)))),
        Files("chrome", new("Chrome önbelleği", "Chrome cache"), BrowserWhy, ["chrome"], f => Chromium(P(f.Local, "Google", "Chrome", "User Data"))),
        Files("edge", new("Edge önbelleği", "Edge cache"), BrowserWhy, ["msedge"], f => Chromium(P(f.Local, "Microsoft", "Edge", "User Data"))),
        Files("brave", new("Brave önbelleği", "Brave cache"), BrowserWhy, ["brave"], f => Chromium(P(f.Local, "BraveSoftware", "Brave-Browser", "User Data"))),
        Files("opera", new("Opera önbelleği", "Opera cache"), BrowserWhy, ["opera"], f => new[] { f.Local, f.Roaming }.SelectMany(b => Subdirs(P(b, "Opera Software"))).SelectMany(Chromium)),
        Files("firefox", new("Firefox önbelleği", "Firefox cache"), BrowserWhy, ["firefox"], FirefoxCaches),
        Files("dumps", new("Çökme raporları", "Crash reports"), new("Çöken programların kaydettiği hata dosyaları.", "Error files saved by programs that crashed."), [], f => [P(f.Local, "CrashDumps")]),

        Temp("ai", new("Claude ve Codex çalışma dosyaları", "Claude and Codex working files"), new("Eski oturumlarda oluşturulan dosyalar. Projene almadığın bir şey kalmış olabilir. Sohbetlerin silinmez.", "Files made in older sessions. Some may never have been copied to your project. Your chats are not removed."), Risk.Review, TempKind.Ai),
        Temp("temp-project", new("Geçici klasördeki projeler", "Projects in the temporary folder"), new("İçinde kod, belge veya tasarım dosyası bulunan klasörler. Başka kopyası yoksa silme.", "Folders that contain code, documents or design files. Keep them if you have no other copy."), Risk.Review, TempKind.Project),
        new("installers", new("Eski kurulum dosyaları", "Old installers"), new("İndirilenler klasöründe 30 günden uzun süredir duran kurulumlar ve yarım kalmış indirmeler.", "Installers and unfinished downloads that have been in Downloads for more than 30 days."), Risk.Review, ItemMode.Whole, [], TimeSpan.FromDays(30), FindInstallers),
        new("bin", new("Geri Dönüşüm Kutusu", "Recycle Bin"), new("Bu diskte daha önce sildiğin dosyalar. Seçersen kalıcı olarak silinir.", "Files you already deleted on this drive. Selecting this deletes them permanently."), Risk.Review, ItemMode.Whole, [], TimeSpan.Zero, FindBin) { AlwaysPermanent = true },
    ];

    static Text BrowserWhy => new("Ziyaret ettiğin sitelerden kalan resim ve sayfalar. Şifrelerin ve geçmişin silinmez.", "Images and pages left from sites you visited. Your passwords and history are not removed.");

    static string P(params string[] parts) => Path.Combine(parts);
    static IEnumerable<string> Subdirs(string dir) => SafeFs.Children(dir).Where(d => d.IsFolder).Select(d => d.FullName);
    static bool Old(DateTime touched, ScanContext c, TimeSpan age) => c.NowUtc - touched >= age;

    static CleanRule Temp(string id, Text title, Text why, Risk risk, TempKind kind) =>
        new(id, title, why, risk, ItemMode.Whole, [], Day, c => c.Temp.Where(t => t.Kind == kind && Old(t.TouchedUtc, c, Day)).Select(t => t.Item));

    static CleanRule Files(string id, Text title, Text why, string[] processes, Func<Folders, IEnumerable<string>> roots) =>
        new(id, title, why, Risk.Safe, ItemMode.PerFile, processes, Day, c => roots(c.Folders).Where(c.OnDrive).SelectMany(r =>
            SafeFs.FilesUnder(r).Where(f => { c.Token.ThrowIfCancellationRequested(); return Old(f.TouchedUtc, c, Day); })
                .Select(f => new CleanItem(f.FullName, f.Length, false, r))));

    static IEnumerable<string> Chromium(string userData) =>
        Subdirs(userData).Where(d => Path.GetFileName(d) is var n && (n == "Default" || n.StartsWith("Profile ", StringComparison.Ordinal)))
            .Prepend(userData).SelectMany(p => ChromiumCaches.Select(c => Path.Combine(p, c))).Where(Directory.Exists);

    static IEnumerable<string> FirefoxCaches(Folders f) =>
        Subdirs(P(f.Local, "Packages")).Where(d => Path.GetFileName(d).StartsWith("Mozilla.Firefox_", StringComparison.OrdinalIgnoreCase))
            .Select(d => P(d, "LocalCache", "Local")).Prepend(f.Local)
            .SelectMany(b => Subdirs(P(b, "Mozilla", "Firefox", "Profiles"))).Select(p => P(p, "cache2")).Where(Directory.Exists);

    static IEnumerable<CleanItem> FindUv(ScanContext c)
    {
        var root = P(c.Folders.Local, "uv");
        if (!c.OnDrive(root)) yield break;
        foreach (var d in SafeFs.Children(root).Where(d => d.IsFolder && d.Name is "cache" or "cache" + Cleaner.PendingSuffix))
            if (SafeFs.Inspect(d, c.Token) is { } i && Old(i.TouchedUtc, c, Day)) yield return new(d.FullName, i.Size, true, root);
    }

    static IEnumerable<CleanItem> FindSteamGameCaches(ScanContext c)
    {
        foreach (var root in c.Folders.SteamLibraries.Select(l => P(l, "steamapps", "shadercache")).Where(c.OnDrive))
            foreach (var d in SafeFs.Children(root).Where(d => d.IsFolder))
                if (SafeFs.Inspect(d, c.Token) is { } i && Old(i.TouchedUtc, c, Day)) yield return new(d.FullName, i.Size, true, root);
    }

    static IEnumerable<CleanItem> FindBin(ScanContext c)
    {
        foreach (var root in c.Folders.RecycleBins.Where(c.OnDrive))
            foreach (var e in SafeFs.Children(root).Where(e => e.Name.StartsWith("$R", StringComparison.Ordinal)))
            {
                var record = P(root, "$I" + e.Name.Substring(2));
                if (ReadOriginalPath(record) is { } original && SafeFs.Inspect(e, c.Token) is { } i)
                    yield return new(e.FullName, i.Size, e.IsFolder, root, original, record);
            }
    }

    // Kutudaki $I dosyası: 8 bayt sürüm, 8 boyut, 8 tarih, 4 uzunluk, ardından eski yol.
    static string? ReadOriginalPath(string record)
    {
        try
        {
            using var r = new BinaryReader(File.OpenRead(record));
            if (r.ReadInt64() != 2) return null;
            r.ReadInt64(); r.ReadInt64(); var length = r.ReadInt32();
            return length is > 0 and < 32768 ? System.Text.Encoding.Unicode.GetString(r.ReadBytes(length * 2)).TrimEnd('\0') : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    static IEnumerable<CleanItem> FindInstallers(ScanContext c) =>
        (c.OnDrive(c.Folders.Downloads) ? SafeFs.Children(c.Folders.Downloads) : []).Where(f => !f.IsFolder)
            .Where(f => f.Extension.ToLowerInvariant() is ".exe" or ".msi" or ".msix" or ".msixbundle" or ".crdownload" or ".opdownload")
            .Where(f => Old(f.TouchedUtc, c, TimeSpan.FromDays(30)))
            .Select(f => new CleanItem(f.FullName, f.Length, false, c.Folders.Downloads));
}
