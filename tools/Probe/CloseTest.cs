using System.Diagnostics;
using System.Windows;
using AntilopCleaner.Core;
static class CloseTest
{
    /// Kapanması istenecek deneme penceresi. "stubborn" kapanmayı reddeder, "tray" pencereyi gizler ama çalışmaya devam eder.
    public static void Dummy(string kind)
    {
        var app = new Application { ShutdownMode = kind == "tray" ? ShutdownMode.OnExplicitShutdown : ShutdownMode.OnMainWindowClose };
        var w = new Window { Title = "Antilop deneme", Width = 260, Height = 120, ShowActivated = false };
        if (kind == "stubborn") { w.Closing += (_, e) => e.Cancel = true; app.SessionEnding += (_, e) => e.Cancel = true; }
        if (kind == "tray") w.Closing += (_, e) => { e.Cancel = true; w.Hide(); };
        app.Run(w);
    }
    public static void Run(string dummy)
    {
        foreach (var kind in new[] { "normal", "tray", "stubborn" })
        {
            using var p = Process.Start(new ProcessStartInfo(dummy, $"x dummy-{kind}") { UseShellExecute = false })!;
            Thread.Sleep(2500);
            var t = Stopwatch.StartNew(); var closed = AppCloser.Close(["Probe"], TimeSpan.FromSeconds(6));
            Console.WriteLine($"{kind}: reported closed={closed}, really exited={p.HasExited}, {t.ElapsedMilliseconds} ms");
            if (!p.HasExited) { p.Kill(); p.WaitForExit(); } // yalnızca kendi başlattığım deneme penceresi
        }
        Console.WriteLine("nothing running: " + AppCloser.Close(["boyle-bir-program-yok"], TimeSpan.FromSeconds(1)));
    }
}
