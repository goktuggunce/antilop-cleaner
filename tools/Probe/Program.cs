// Geliştirme aracı: gerçek bilgisayarda yalnızca TARAR ve kendi penceresinin görüntüsünü alır. Silmeyi sadece "clean" ile, sahte klasörde dener.
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using AntilopCleaner.App;
using AntilopCleaner.Core;

static class Program
{
    [STAThread] static void Main(string[] a)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        if (a[1].StartsWith("dummy-")) { CloseTest.Dummy(a[1].Substring(6)); return; }
        if (a[1] == "close") { CloseTest.Run(a[0]); return; }
        var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown }; app.InitializeComponent();
        Theme.Force = a[1].EndsWith("dark"); Language.English = a[1].EndsWith("dark"); // koyu: İngilizce, açık: Türkçe
        PresentationTraceSources.Refresh(); PresentationTraceSources.DataBindingSource.Listeners.Add(new ConsoleTraceListener()); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        app.Startup += async (_, _) =>
        {
            try
            {
                await Task.Delay(1000);
                if (a[1] == "clean") { await FakeClean.Run(a[0], (x, n) => Shot(x, a[0], n)); app.Shutdown(); return; }
                if (a[1].StartsWith("space")) { await SpaceTest.Run((MainWindow)app.MainWindow, a[1].EndsWith("dark"), n => Shot(app.MainWindow, a[0], a[1] + n)); app.Shutdown(); return; }
                var w = (MainWindow)app.MainWindow; Shot(w, a[0], a[1] + "-1-start");
                var t = Stopwatch.StartNew(); var scan = w.Model.ScanAsync(); await Task.Delay(700); if (w.Model.IsBusy) Shot(w, a[0], a[1] + "-1b-scanning");
                await scan; Console.WriteLine($"scan {t.ElapsedMilliseconds} ms, rows {w.Model.Safe.Count}+{w.Model.Review.Count}");
                await Task.Delay(300); Shot(w, a[0], a[1] + "-2-results");
                var review = w.Model.Review[0]; review.IsSelected = true; review.Details[1].IsSelected = false; review.Details[3].IsSelected = false; review.IsExpanded = true; w.Scroller().ScrollToEnd(); await Task.Delay(300); Shot(w, a[0], a[1] + "-3-expanded");
                w.Scroller().ScrollToVerticalOffset(470); await Task.Delay(200); Shot(w, a[0], a[1] + "-3b-open-apps");
                var open = w.Model.Safe.FirstOrDefault(x => !x.CanSelect && x.AppName != "uv"); if (open is not null) { w.Model.AskClose(open); await Task.Delay(300); Shot(w, a[0], a[1] + "-3c-ask-close"); w.Model.Back(); }
                w.Model.AskConfirm(); await Task.Delay(300); Shot(w, a[0], a[1] + "-4-confirm"); w.Model.Back();
                Language.English = !Language.English; w.Model.Relabel(); w.Scroller().ScrollToEnd(); await Task.Delay(300); Shot(w, a[0], a[1] + "-5-switched");
                var combo = (System.Windows.Controls.ComboBox)FindDescendant((DependencyObject)w.Content)!; combo.IsDropDownOpen = true; await Task.Delay(500); Shot(w, a[0], a[1] + "-6-drives"); combo.IsDropDownOpen = false;
                foreach (var d in w.Model.Drives.ToList().Where(d => d != w.Model.SelectedDrive))
                {
                    w.Model.SelectedDrive = d; while (w.Model.IsBusy) await Task.Delay(50);
                    Console.WriteLine($"{d.Name} ({d.FreeText}): " + string.Join("; ", w.Model.Safe.Concat(w.Model.Review).Select(r => $"{r.Title} {r.Size} {(r.IsSelected != false ? "seçili" : "")} {r.Note}")));
                    await Task.Delay(200); Shot(w, a[0], a[1] + "-7-" + d.Root[0]);
                }
                w.WindowState = WindowState.Maximized; await Task.Delay(500); GetWindowRect(new WindowInteropHelper(w).Handle, out var r);
                Console.WriteLine($"maximized {r.L},{r.T},{r.R},{r.B} work {SystemParameters.WorkArea}"); w.WindowState = WindowState.Normal; w.Close();
            }
            catch (Exception e) { Console.WriteLine(e); }
            app.Shutdown();
        };
        app.Run();
    }
    static System.Windows.Controls.ScrollViewer Scroller(this MainWindow w) => (System.Windows.Controls.ScrollViewer)w.FindName("Scroller");
    static DependencyObject? FindDescendant(this DependencyObject d)
    {
        if (d is System.Windows.Controls.ComboBox) return d;
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(d); i++) if (FindDescendant(System.Windows.Media.VisualTreeHelper.GetChild(d, i)) is { } x) return x;
        return null;
    }
    static void Shot(Window w, string dir, string name)
    {
        w.Topmost = true; w.Activate(); w.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle); Thread.Sleep(200);
        GetWindowRect(new WindowInteropHelper(w).Handle, out var r);
        using var b = new System.Drawing.Bitmap(r.R - r.L, r.B - r.T); using (var g = System.Drawing.Graphics.FromImage(b)) g.CopyFromScreen(r.L, r.T, 0, 0, b.Size);
        b.Save(Path.Combine(dir, name + ".png"));
    }
    struct RECT { public int L, T, R, B; }
    [DllImport("user32")] static extern bool GetWindowRect(IntPtr h, out RECT r);
}
