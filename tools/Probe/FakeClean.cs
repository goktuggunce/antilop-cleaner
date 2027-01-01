using System.IO;
using AntilopCleaner.App;
using AntilopCleaner.Core;
static class FakeClean
{
    // Silme akışını yalnızca burada oluşturulan sahte klasörlerde çalıştırır.
    public static async Task Run(string dir, Action<System.Windows.Window, string> shot)
    {
        var b = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "antilop-probe-" + Guid.NewGuid().ToString("N").Substring(0, 8))).FullName;
        var f = new Folders(Path.Combine(b, "Local"), Path.Combine(b, "Roaming"), Path.Combine(b, "LocalLow"), Path.Combine(b, "Downloads")) { RecycleBins = [Path.Combine(b, "bin")] }; // sahte kutu; gerçek kutu hiç boşaltılmaz
        string Binned(string id, int mb) { var p = Make(Path.Combine(b, "bin", "$R" + id), mb, 0); using var w = new BinaryWriter(File.Create(Path.Combine(b, "bin", "$I" + id))); var o = @"C:\eski\" + id + "\0"; w.Write(2L); w.Write(0L); w.Write(0L); w.Write(o.Length); w.Write(System.Text.Encoding.Unicode.GetBytes(o)); return p; }
        string Make(string p, int mb, int days) { Directory.CreateDirectory(Path.GetDirectoryName(p)!); File.WriteAllBytes(p, new byte[mb << 20]); var t = DateTime.Now.AddDays(-days); File.SetCreationTime(p, t); File.SetLastWriteTime(p, t); return p; }
        var old = Make(Path.Combine(f.Temp, "eski.tmp"), 30, 5); var fresh = Make(Path.Combine(f.Temp, "yeni.tmp"), 5, 0);
        var held = Make(Path.Combine(f.Temp, "acik.tmp"), 5, 5); var exe = Make(Path.Combine(f.Downloads, "antilop-test-kurulum.exe"), 1, 60);
        var keep = Make(Path.Combine(f.Downloads, "kalsin.exe"), 2, 60);
        var cache = Make(Path.Combine(f.Local, "BraveSoftware", "Brave-Browser", "User Data", "Default", "Cache", "f_1"), 3, 5);
        using var brave = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Path.Combine(dir, "dummy", "brave.exe"), "x dummy-normal") { UseShellExecute = false })!; await Task.Delay(2000);
        var w = new MainWindow(f); w.Show();
        var scanning = w.Model.ScanAsync(); w.Model.Cancel(); await scanning; Console.WriteLine("after cancelled scan: " + w.Model.Stage);
        await w.Model.ScanAsync(); foreach (var r in w.Model.Review) { r.IsSelected = true; foreach (var d in r.Details) if (d.Path == keep) d.IsSelected = false; }
        var blocked = w.Model.Safe.Single(r => r.Scan.Rule.Id == "brave"); Console.WriteLine($"brave blocked {!blocked.CanSelect}");
        w.Model.AskClose(blocked); await w.Model.CloseAppAsync(); var freed = w.Model.Safe.Single(r => r.Scan.Rule.Id == "brave");
        Console.WriteLine($"brave exited {brave.HasExited}, row selectable {freed.CanSelect}, selected {freed.IsSelected}, other choice kept {w.Model.Review[0].IsSelected is null}");
        if (!brave.HasExited) brave.Kill();
        using (new FileStream(held, FileMode.Open, FileAccess.Read, FileShare.Read)) { w.Model.AskConfirm(); await w.Model.CleanAsync(); }
        await Task.Delay(400); shot(w, "clean-done");
        Console.WriteLine($"{w.Model.Stage} | {w.Model.DoneTitle} | {w.Model.DoneText} | {w.Model.SkippedText}");
        Console.WriteLine($"old gone {!File.Exists(old)}, fresh kept {File.Exists(fresh)}, open kept {File.Exists(held)}, exe moved {!File.Exists(exe)}, unchecked exe kept {File.Exists(keep)}, brave cache gone {!File.Exists(cache)}");
        await w.Model.AskEmptyBinAsync(); Console.WriteLine($"empty bin: {w.Model.Stage}, button {w.Model.EmptyBinVisible}");
        w.Model.IsHistoryTab = true; w.Model.IsCleanTab = true; // hazırlık: temizlikten önce kutu boştu
        foreach (var round in new[] { "cancel", "locked", "all" })
        {
            string x = Binned("AAAAAA.zip", 1), y = Binned("BBBBBB.zip", 4); w.Model.SetMovedForTest(1 << 20);
            await w.Model.AskEmptyBinAsync(); await Task.Delay(250); if (round == "cancel") { shot(w, "empty-ask"); Console.WriteLine($"{w.Model.EmptyTitle} | {w.Model.EmptyText.Replace("\n", " ")}"); w.Model.Back(); Console.WriteLine($"cancel keeps {File.Exists(x) && File.Exists(y)}, {w.Model.Stage}"); continue; }
            using (round == "locked" ? new FileStream(y, FileMode.Open, FileAccess.Read, FileShare.Read) : null) await w.Model.EmptyBinAsync();
            await Task.Delay(250); shot(w, "empty-" + round);
            Console.WriteLine($"{round}: {w.Model.Stage}, x gone {!File.Exists(x)}, y gone {!File.Exists(y)}, button {w.Model.EmptyBinVisible} | {w.Model.DoneTitle} | {w.Model.DoneText} | {w.Model.SkippedText}");
        }
        w.Model.IsHistoryTab = true; Console.WriteLine("history rows: " + string.Join(" / ", w.Model.History.Rows.Select(r => r.Summary))); var h = w.Model.History.Rows.Last(); h.IsExpanded = true; await Task.Delay(300); shot(w, "history-light");
        Console.WriteLine($"history: {h.Title} | {h.Summary} | " + string.Join(" ; ", h.Lines.Select(l => $"{l.Name} {l.Size}")));
        Theme.Force = true; Theme.Apply(w); Language.English = true; w.Model.Relabel(); await Task.Delay(300); shot(w, "history-dark");
        w.Model.AskClearHistory(); await Task.Delay(300); shot(w, "history-ask"); w.Model.Back(); Console.WriteLine($"cancel keeps {w.Model.History.Rows.Count}");
        w.Model.AskClearHistory(); w.Model.ClearHistory(); await Task.Delay(300); shot(w, "history-empty"); Console.WriteLine($"cleared {w.Model.History.Rows.Count}, {w.Model.Stage}"); w.Model.IsCleanTab = true; Console.WriteLine("back: " + w.Model.Stage);
        w.Close(); Directory.Delete(b, true);
    }
}
