using System.Diagnostics;
using AntilopCleaner.App;
using AntilopCleaner.Core;
static class SpaceTest
{
    /// Gerçek diskleri yalnızca okuyarak ölçer. Koyu çalıştırma C'yi, açık çalıştırma diğer diskleri gezer.
    public static async Task Run(MainWindow w, bool dark, Action<string> shot)
    {
        var m = w.Model;
        foreach (var d in m.Drives.ToList().Where(d => dark == d.Root.StartsWith("C")))
        {
            var t = Stopwatch.StartNew();
            if (!m.IsSpaceTab) { if (d != m.SelectedDrive) m.SelectedDrive = d; m.IsSpaceTab = true; } else m.SelectedDrive = d;
            await Task.Delay(1000); if (m.IsBusy) shot("-0-measuring"); while (m.IsBusy) await Task.Delay(50);
            var used = d.Drive.TotalSize - d.Drive.AvailableFreeSpace; var root = m.Space.Root!;
            Console.WriteLine($"{d.Letter} {t.ElapsedMilliseconds} ms (includes 1 s wait), measured {root.Size / 1e9:0.0} of {used / 1e9:0.0} GB, memory {Process.GetCurrentProcess().PrivateMemorySize64 >> 20} MB");
            Print(m); await Task.Delay(200); shot("-1-" + d.Root[0]);
            var first = m.Space.Rows.FirstOrDefault(r => r.CanOpen && (!dark || r.Path.EndsWith("Users"))); if (first is null) continue;
            await m.Space.OpenAsync(first.Node!); if (dark) foreach (var n in new[] { Environment.UserName, "AppData", "Local" }) await m.Space.OpenAsync(m.Space.Current!.Folders.Single(f => f.Name.Equals(n, StringComparison.OrdinalIgnoreCase)));
            Print(m); await Task.Delay(200); shot("-2-" + d.Root[0]);
            Console.WriteLine($"children add up: {m.Space.Current!.Folders.Sum(f => f.Size) + SpaceScanner.Files(m.Space.Current.Path).Sum(f => f.Size) == m.Space.Current.Size}");
        }
        m.IsCleanTab = true; await Task.Delay(200); Console.WriteLine($"back on cleanup: {m.Stage}"); w.Close();
    }
    static void Print(MainViewModel m) { Console.WriteLine($"  {string.Join(" > ", m.Space.Crumbs.Select(c => c.Name))} {m.Space.Summary}"); foreach (var r in m.Space.Rows.Take(12)) Console.WriteLine($"    {r.Size,12}  {r.Name}  | {r.Note}"); }
}
