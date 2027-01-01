using System.Diagnostics;
using System.Globalization;
using AntilopCleaner.Core;
namespace AntilopCleaner.Tests;

public sealed class EngineTests : IDisposable
{
    readonly string _base = Temp.Create("antilop-test-");
    readonly Folders _f;
    readonly FakeRecycler _bin = new();
    static readonly ISet<string> None = new HashSet<string>();

    public EngineTests()
    {
        CultureInfo.CurrentCulture = new("tr-TR");
        _f = new(Path.Combine(_base, "Local"), Path.Combine(_base, "Roaming"), Path.Combine(_base, "LocalLow"), Path.Combine(_base, "Downloads"));
    }
    public void Dispose() => Directory.Delete(_base, true);

    sealed class FakeRecycler : IRecycler { public List<string> Paths = []; public Text? Recycle(string p) { Paths.Add(p); return null; } }

    string File_(string path, int ageHours = 72, int? createdHours = null, int size = 10)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!); File.WriteAllBytes(path, new byte[size]);
        File.SetCreationTimeUtc(path, DateTime.UtcNow.AddHours(-(createdHours ?? ageHours))); File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddHours(-ageHours));
        return path;
    }
    static IEnumerable<string> Folders_(string d) => SafeFs.Children(d).Where(e => e.IsFolder).SelectMany(e => Folders_(e.FullName).Prepend(e.FullName));
    void AgeDirs(int hours = 72)
    {
        foreach (var d in Folders_(_base).OrderByDescending(x => x.Length))
        { Directory.SetCreationTimeUtc(d, DateTime.UtcNow.AddHours(-hours)); Directory.SetLastWriteTimeUtc(d, DateTime.UtcNow.AddHours(-hours)); }
    }
    string T(params string[] p) => Path.Combine([_f.Temp, .. p]);
    RuleScan Scan(string id, ISet<string>? running = null) =>
        Scanner.Scan(_f, DateTime.UtcNow, () => running ?? None, default).Single(r => r.Rule.Id == id);
    CleanReport Clean(RuleScan s, ISet<string>? running = null) => new Cleaner(() => running ?? None, _bin, () => DateTime.UtcNow).Clean([s], null, default);

    [Fact] public void Old_temp_is_deleted_and_recent_is_kept()
    {
        File_(T("eski", "a.tmp")); File_(T("yeni", "a.tmp"), 1); AgeDirs();
        var s = Scan("temp"); Assert.Equal([T("eski")], s.Items.Select(i => i.Path));
        var r = Clean(s); Assert.Equal(10, r.Deleted); Assert.False(Directory.Exists(T("eski"))); Assert.True(File.Exists(T("yeni", "a.tmp")));
    }
    [Fact] public void Freshly_extracted_files_with_old_dates_are_kept()
    { File_(T("arsiv", "a.tmp"), 9000, createdHours: 1); AgeDirs(); Assert.Empty(Scan("temp").Items); }

    [Theory] [InlineData("a.blend")] [InlineData("A.DOCX")] [InlineData("RAPOR.TEX")]
    public void Project_files_in_temp_are_review_only_and_recycled(string name)
    {
        File_(T("is", name)); AgeDirs(); Assert.Empty(Scan("temp").Items);
        Clean(Scan("temp-project")); Assert.Equal([T("is")], _bin.Paths);
    }
    [Fact] public void Claude_temp_is_review_only()
    { File_(T("claude", "s", "123", "a.png")); AgeDirs(); Assert.Empty(Scan("temp").Items); Assert.Equal([T("claude", "s", "123")], Scan("ai").Items.Select(i => i.Path)); }

    [Fact] public void Visual_studio_leftovers_are_recognised()
    {
        File_(T("sno4fjua.ame", "Assets", "x.png")); File_(T("sno4fjua.ame", "vs_installer.exe"));
        File_(T("4ftkvjn2", "Microsoft.Build.C3E6F06BFBD91A4E4D0E", "x.vsix"));
        File_(T("2oaampb5", "notlar", "x.txt")); AgeDirs();
        Assert.Equal([T("sno4fjua.ame")], Scan("visual-studio").Items.Select(i => i.Path));
        Assert.Equal([T("2oaampb5")], Scan("temp").Items.Select(i => i.Path)); // bekleyen güncelleme (4ftkvjn2) hiçbir yerde listelenmez
    }
    [Fact] public void Folder_with_an_open_file_is_left_complete()
    {
        File_(T("acik", "a.tmp")); var b = File_(T("acik", "b.tmp")); AgeDirs(); var s = Scan("temp");
        using (new FileStream(b, FileMode.Open, FileAccess.Read, FileShare.Read)) { var r = Clean(s); Assert.Single(r.Skipped); Assert.Equal(0, r.Deleted); }
        Assert.Equal(2, Directory.GetFiles(T("acik")).Length);
    }
    [Fact] public void Folder_changed_after_scan_is_kept()
    { File_(T("x", "a.tmp")); AgeDirs(); var s = Scan("temp"); File_(T("x", "b.tmp"), 0); Assert.Single(Clean(s).Skipped); Assert.True(File.Exists(T("x", "a.tmp"))); }

    [Fact] public void Junction_target_survives()
    {
        var precious = File_(Path.Combine(_base, "Belgeler", "tez.txt")); File_(T("x", "a.tmp"));
        using (var p = Process.Start(new ProcessStartInfo("cmd", $"/c mklink /J \"{T("x", "link")}\" \"{Path.GetDirectoryName(precious)}\"") { CreateNoWindow = true })!) { p.WaitForExit(); Assert.Equal(0, p.ExitCode); }
        AgeDirs(); Clean(Scan("temp")); Assert.False(Directory.Exists(T("x"))); Assert.True(File.Exists(precious));
    }
    [Fact] public void Large_folder_is_inspected_completely()
    {
        for (var i = 0; i < 700; i++) File_(T("buyuk", "k" + i % 7, "d" + i, "a.tmp")); AgeDirs();
        Assert.Equal(7000, Scan("temp").Size); File_(T("buyuk", "k3", "d500x", "b.tmp"), 1); Assert.Empty(Scan("temp").Items);
        File_(T("buyuk", "k3", "d500x", "b.tmp")); File_(T("buyuk", "k0", "d0", "is.docx")); AgeDirs(); Assert.Empty(Scan("temp").Items); Assert.Single(Scan("temp-project").Items);
        var s = Scan("temp-project").Items.Single(); Assert.ThrowsAny<OperationCanceledException>(() => SafeFs.Inspect(Disk.Get(s.Path)!, new(true)));
    }
    [Fact] public void Report_keeps_only_what_was_really_removed()
    {
        File_(T("eski", "a.tmp")); File_(T("acik", "b.tmp")); File_(Path.Combine(_f.Local, "pip", "cache", "p")); File_(Path.Combine(_f.Downloads, "k.exe"), 24 * 40); AgeDirs();
        var scans = Scanner.Scan(_f, DateTime.UtcNow, () => None, default); CleanReport r;
        using (new FileStream(T("acik", "b.tmp"), FileMode.Open, FileAccess.Read, FileShare.Read)) r = new Cleaner(() => None, _bin, () => DateTime.UtcNow).Clean(scans, null, default);
        Assert.Equal([T("eski")], r.Parts.Single(p => p.RuleId == "temp").Items.Select(i => i.Path));
        var pip = r.Parts.Single(p => p.RuleId == "pip"); Assert.Empty(pip.Items); Assert.Equal((1, 10L, false), (pip.Count, pip.Size, pip.Recycled)); Assert.True(r.Parts.Single(p => p.RuleId == "installers").Recycled);
    }
    [Fact] public void Very_long_paths_are_measured_and_deleted()
    {
        var deep = T("uzun"); for (var i = 0; i < 12; i++) deep = Path.Combine(deep, new string('a', 30));
        Directory.CreateDirectory(@"\\?\" + deep); File.WriteAllBytes(@"\\?\" + Path.Combine(deep, "a.tmp"), new byte[10]); Assert.True(deep.Length > 300);
        var s = Scanner.Scan(_f, DateTime.UtcNow.AddDays(3), () => None, default).Single(r => r.Rule.Id == "temp"); Assert.Equal(10, s.Size);
        var r = new Cleaner(() => None, _bin, () => DateTime.UtcNow.AddDays(3)).Clean([s], null, default); Assert.Empty(r.Skipped); Assert.Equal(10, r.Deleted); Assert.False(Directory.Exists(T("uzun")));
    }
    [Fact] public void Read_only_files_are_deleted()
    { var a = File_(T("x", "a.tmp")); File.SetAttributes(a, FileAttributes.ReadOnly); AgeDirs(); Assert.Empty(Clean(Scan("temp")).Skipped); Assert.False(Directory.Exists(T("x"))); }

    [Fact] public void Browser_session_files_are_never_listed()
    {
        var d = Path.Combine(_f.Local, "Google", "Chrome", "User Data", "Default");
        File_(Path.Combine(d, "Login Data")); File_(Path.Combine(d, "Network", "Cookies")); var c = File_(Path.Combine(d, "Cache", "Cache_Data", "f_1"));
        var h = Path.Combine(_f.Local, "Steam", "htmlcache"); File_(Path.Combine(h, "Default", "Network", "Cookies")); var sc = File_(Path.Combine(h, "Default", "Cache", "f_1"));
        var e = Path.Combine(_f.Local, "EpicGamesLauncher", "Saved", "webcache_4430"); File_(Path.Combine(e, "Cookies")); var ec = File_(Path.Combine(e, "Cache", "f_1"));
        Assert.Equal([c], Scan("chrome").Items.Select(i => i.Path)); Assert.Equal([sc], Scan("steam").Items.Select(i => i.Path)); Assert.Equal([ec], Scan("epic").Items.Select(i => i.Path));
    }
    [Fact] public void Running_app_blocks_its_cache()
    {
        var f = File_(Path.Combine(_f.Roaming, "discord", "Cache", "f_1")); var on = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "discord" };
        Assert.NotNull(Scan("discord", on).RunningApp); var r = Clean(Scan("discord"), on); Assert.Single(r.Skipped); Assert.True(File.Exists(f));
    }
    [Fact] public void Uv_cache_is_all_or_nothing()
    {
        File_(Path.Combine(_f.Local, "uv", "cache", "a")); File_(Path.Combine(_f.Local, "uv", "cache", "b"), 1); AgeDirs(); Assert.Empty(Scan("uv").Items);
        File_(Path.Combine(_f.Local, "uv", "cache", "b")); AgeDirs(); Assert.Equal(20, Scan("uv").Size);
    }
    [Fact] public void Only_old_installers_in_downloads_are_offered()
    {
        var a = File_(Path.Combine(_f.Downloads, "KURULUM.EXE"), 24 * 40); File_(Path.Combine(_f.Downloads, "yeni.exe"), 24 * 5); File_(Path.Combine(_f.Downloads, "foto.jpg"), 24 * 90);
        var s = Scan("installers"); Assert.Equal([a], s.Items.Select(i => i.Path)); Clean(s); Assert.Equal([a], _bin.Paths); Assert.True(File.Exists(a));
    }
    [Fact] public void Paths_outside_the_root_are_refused()
    {
        var f = File_(Path.Combine(_base, "Belgeler", "a.txt")); var rule = Rules.All.Single(r => r.Id == "npm");
        foreach (var p in new[] { f, Path.Combine(_f.Temp, "..", "..", "Belgeler", "a.txt"), _f.Temp })
            Clean(new(rule, [new(p, 1, false, _f.Temp)], null, null));
        Assert.True(File.Exists(f)); Assert.False(SafeFs.IsSafeTarget(_f.Temp, _f.Temp)); Assert.False(SafeFs.IsSafeTarget(_f.Temp, _f.Temp + "2\\a"));
    }
    [Fact] public void Every_rule_has_both_languages() => Assert.All(Rules.All, r =>
    {
        foreach (var t in new[] { r.Title, r.Why }) { Assert.NotEmpty(t.Tr); Assert.NotEmpty(t.En); Assert.NotEqual(t.Tr, t.En); }
    });
    string Binned(string bin, string id, string original)
    {
        Directory.CreateDirectory(bin); var p = original + "\0";
        using (var w = new BinaryWriter(File.Create(Path.Combine(bin, "$I" + id)))) { w.Write(2L); w.Write(10L); w.Write(0L); w.Write(p.Length); w.Write(System.Text.Encoding.Unicode.GetBytes(p)); }
        return File_(Path.Combine(bin, "$R" + id), 0);
    }
    [Fact] public void Recycle_bin_is_permanent_unselected_and_shows_original_names()
    {
        var bin = Path.Combine(_base, "$Recycle.Bin", "S-1"); var other = Binned(Path.Combine(_base, "$Recycle.Bin", "S-2"), "ZZZZZZ.txt", @"D:\x.txt");
        var r = Binned(bin, "ABC123.txt", @"D:\Belgeler\ödev.txt"); File_(Path.Combine(bin, "desktop.ini")); var orphan = File_(Path.Combine(bin, "$RYYYYYY.txt"));
        var f = _f with { RecycleBins = [bin] }; var s = Scanner.Scan(f, DateTime.UtcNow, () => None, default).Single(x => x.Rule.Id == "bin");
        Assert.Equal([@"D:\Belgeler\ödev.txt"], s.Items.Select(i => i.Display)); Assert.Equal(Risk.Review, s.Rule.Risk);
        var report = Clean(s); Assert.Equal(10, report.Deleted); Assert.Empty(_bin.Paths);
        Assert.False(File.Exists(r)); Assert.False(File.Exists(Path.Combine(bin, "$IABC123.txt"))); Assert.True(File.Exists(other)); Assert.True(File.Exists(orphan)); Assert.True(File.Exists(Path.Combine(bin, "desktop.ini")));
    }
    [Fact] public void Steam_game_cache_never_touches_games()
    {
        var lib = Path.Combine(_base, "SteamLibrary"); File_(Path.Combine(lib, "steamapps", "common", "Oyun", "oyun.exe")); File_(Path.Combine(lib, "steamapps", "shadercache", "730", "a.foz"));
        File_(Path.Combine(lib, "steamapps", "shadercache", "570", "a.foz"), 1); AgeDirs();
        var s = Scanner.Scan(_f with { SteamLibraries = [lib] }, DateTime.UtcNow, () => None, default).Single(x => x.Rule.Id == "steam-games");
        Assert.Equal([Path.Combine(lib, "steamapps", "shadercache", "730")], s.Items.Select(i => i.Path));
    }
    [Fact] public void Only_the_chosen_drive_is_scanned()
    {
        File_(T("x", "a.tmp")); File_(Path.Combine(_f.Local, "pip", "cache", "a")); File_(Path.Combine(_f.Downloads, "a.exe"), 24 * 40); AgeDirs();
        Assert.All(Scanner.Scan(_f, DateTime.UtcNow, () => None, default, null, @"Q:\"), r => Assert.Empty(r.Items));
        Assert.Equal(3, Scanner.Scan(_f, DateTime.UtcNow, () => None, default, null, Path.GetPathRoot(_base)!.ToLowerInvariant()).Count(r => r.Items.Count > 0));
    }
    [Fact] public void Steam_library_list_is_parsed() =>
        Assert.Equal([@"D:\SteamLibrary"], Folders.ParseSteamLibraries("\"0\" { \"path\"\t\t\"D:\\\\SteamLibrary\" \"label\" \"\" }"));
    [Fact] public void Missing_folders_scan_cleanly() => Assert.All(Scanner.Scan(_f, DateTime.UtcNow, () => None, default), r => { Assert.Empty(r.Items); Assert.Null(r.Error); });
    [Fact] public void Cancelled_clean_deletes_nothing()
    { File_(T("x", "a.tmp")); AgeDirs(); var r = new Cleaner(() => None, _bin, () => DateTime.UtcNow).Clean([Scan("temp")], null, new(true)); Assert.True(r.Cancelled); Assert.True(Directory.Exists(T("x"))); }
}
