using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;
using AntilopCleaner.Core;
namespace AntilopCleaner.Tests;

public sealed class SpaceTests : IDisposable
{
    readonly string _root = Temp.Create("antilop-space-");
    public void Dispose() => Directory.Delete(_root, true);
    string Put(int size, params string[] parts) { var p = Path.Combine([_root, .. parts]); Directory.CreateDirectory(Path.GetDirectoryName(p)!); File.WriteAllBytes(p, new byte[size]); return p; }
    SpaceNode Scan() => new SpaceScanner().Scan(_root, default);

    [Fact] public void Sizes_add_up_through_every_level()
    {
        Put(5, "kok.bin"); Put(10, "a", "1.bin"); Put(20, "a", "b", "c", "d", "e", "2.bin"); Directory.CreateDirectory(Path.Combine(_root, "bos"));
        var s = new SpaceScanner(); var n = s.Scan(_root, default);
        Assert.Equal(35, n.Size); Assert.Equal(35, s.Measured); Assert.Equal(30, n.Folders.Single(f => f.Name == "a").Size); Assert.Equal(0, n.Folders.Single(f => f.Name == "bos").Size);
        var deep = n.Folders.Single(f => f.Name == "a").Folders.Single(); Assert.Equal(Path.Combine(_root, "a", "b"), deep.Path); Assert.Same(n, deep.Parent!.Parent);
    }
    [Fact] public void Links_are_not_counted_twice_or_followed_in_circles()
    {
        Put(10, "a", "1.bin");
        using (var p = Process.Start(new ProcessStartInfo("cmd", $"/c mklink /J \"{Path.Combine(_root, "a", "dongu")}\" \"{_root}\"") { CreateNoWindow = true })!) { p.WaitForExit(); Assert.Equal(0, p.ExitCode); }
        Assert.Equal(10, Scan().Size); Directory.Delete(Path.Combine(_root, "a", "dongu"));
    }
    [Fact] public void Unreadable_folder_is_marked_and_the_rest_is_measured()
    {
        Put(10, "acik", "1.bin"); Put(10, "kapali", "1.bin"); var d = new DirectoryInfo(Path.Combine(_root, "kapali"));
        var rule = new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!, FileSystemRights.ListDirectory, AccessControlType.Deny);
        var acl = d.GetAccessControl(); acl.AddAccessRule(rule); d.SetAccessControl(acl);
        try { var n = Scan(); Assert.Equal(10, n.Size); Assert.True(n.Folders.Single(f => f.Name == "kapali").Unreadable); Assert.False(n.Folders.Single(f => f.Name == "acik").Unreadable); }
        finally { acl.RemoveAccessRule(rule); d.SetAccessControl(acl); }
    }
    [Fact] public void Files_are_listed_largest_first()
    { Put(5, "k.bin"); Put(50, "b.bin"); Put(9, "alt", "x.bin"); Assert.Equal(["b.bin", "k.bin"], SpaceScanner.Files(_root).Select(f => f.Name)); Assert.Empty(SpaceScanner.Files(Path.Combine(_root, "yok"))); }

    [Fact] public void Cancelling_stops_the_scan() => Assert.ThrowsAny<OperationCanceledException>(() => new SpaceScanner().Scan(_root, new(true)));

    [Theory]
    [InlineData(@"C:\hiberfil.sys", "powercfg")] [InlineData(@"C:\WINDOWS\winsxs", "güncelleme")] [InlineData(@"D:\SteamLibrary\steamapps\common", "Steam'den kaldır")]
    [InlineData(@"C:\Users\a\AppData\Local\Packages\5319275A.WhatsAppDesktop_cv1g1gvanyjgm", "WhatsApp")] [InlineData(@"F:\XBOX GAMES", "Xbox")]
    public void Known_places_are_explained(string path, string part) => Assert.Contains(part, KnownPlaces.NoteFor(path)!.Tr);
    [Theory] [InlineData(@"E:\Movies")] [InlineData(@"D:\proje\Windows")] [InlineData(@"C:\Users\a\Documents\Temp")]
    public void Unknown_places_get_no_claim(string path) => Assert.Null(KnownPlaces.NoteFor(path));
}
