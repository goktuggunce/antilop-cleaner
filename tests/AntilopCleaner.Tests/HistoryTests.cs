using AntilopCleaner.Core;
namespace AntilopCleaner.Tests;

public sealed class HistoryTests : IDisposable
{
    readonly string _dir = Temp.Create("antilop-history-");
    string File_ => Path.Combine(_dir, "alt", "history.txt");
    History H => new(File_);
    public void Dispose() => Directory.Delete(_dir, true);
    static Cleaning One(int day, string path = @"C:\Kullanıcı\ödev ş.exe")
    { var p = new CleanedPart("installers", true) { Count = 1, Size = 30 }; p.Items.Add((path, 30)); return new(new DateTime(2027, 1, 1, 10, 0, 0, DateTimeKind.Utc).AddDays(day), "C:", 2, [new("npm", false) { Count = 5, Size = 100 }, p]); }

    [Fact] public void Cleanings_come_back_newest_first()
    {
        Assert.Empty(H.Read()); Assert.True(H.Add(One(0))); Assert.True(H.Add(One(1)));
        var all = H.Read(); Assert.Equal(2, all.Count); Assert.Equal(One(1).WhenUtc, all[0].WhenUtc);
        Assert.Equal((100L, 30L, 2, "C:"), (all[0].Deleted, all[0].Recycled, all[0].Skipped, all[0].Drive)); Assert.Equal((@"C:\Kullanıcı\ödev ş.exe", 30L), all[0].Parts[1].Items.Single());
    }
    [Fact] public void Damaged_lines_do_not_lose_the_rest()
    {
        H.Add(One(0)); File.AppendAllText(File_, "C\tbozuk\tC:\t0\r\nR\tnpm\t0\t1\t999\r\n\r\nR\r\nxx\r\n"); H.Add(One(1));
        var all = H.Read(); Assert.Equal(2, all.Count); Assert.All(all, c => Assert.Equal(130, c.Deleted + c.Recycled));
    }
    [Fact] public void Only_the_latest_cleanings_are_kept()
    { for (var i = 0; i < History.Limit + 3; i++) H.Add(One(i)); var all = H.Read(); Assert.Equal(History.Limit, all.Count); Assert.Equal(One(History.Limit + 2).WhenUtc, all[0].WhenUtc); Assert.Equal(One(3).WhenUtc, all[all.Count - 1].WhenUtc); }

    [Fact] public void Clearing_removes_the_record() { Assert.True(H.Clear()); H.Add(One(0)); Assert.True(H.Clear()); Assert.Empty(H.Read()); }

    [Fact] public void A_locked_file_is_reported_not_thrown()
    { H.Add(One(0)); using (new FileStream(File_, FileMode.Open, FileAccess.Read, FileShare.None)) { Assert.False(H.Add(One(1))); Assert.False(H.Clear()); } Assert.Single(H.Read()); }
}
