using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
namespace AntilopCleaner.Core;

/// <summary>Uygulamaya kapanmasını söyler ve bekler. Hiçbir zaman zorla sonlandırmaz.</summary>
public static class AppCloser
{
    /// <returns>Hepsi kapandıysa true.</returns>
    public static bool Close(IReadOnlyCollection<string> names, TimeSpan wait)
    {
        var clock = Stopwatch.StartNew();
        if (!Running(names)) return true;
        if (names.Contains("steam", StringComparer.OrdinalIgnoreCase)) ShutdownSteam(); else AskToClose(names);
        while (Running(names)) { if (clock.Elapsed > wait) return false; Thread.Sleep(250); }
        return true;
    }

    static List<Process> Find(IReadOnlyCollection<string> names) => names.SelectMany(Process.GetProcessesByName).Where(p => p.Id != Process.GetCurrentProcess().Id).ToList();

    static bool Running(IReadOnlyCollection<string> names) { var all = Find(names); all.ForEach(p => p.Dispose()); return all.Count > 0; }

    // Steam'in kendi kapanma komutu; pencereyi kapatmak onu yalnızca saatin yanına küçültür.
    static void ShutdownSteam()
    {
        foreach (var p in Find(["steam"]))
            using (p)
                try { if (p.MainModule?.FileName is { } exe) Process.Start(new ProcessStartInfo(exe, "-shutdown") { UseShellExecute = false })?.Dispose(); return; }
                catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { }
    }

    // Restart Manager: Windows'un kurulum ve güncellemelerde uygulama kapatma yolu. 0 bayrağı zorlamadan demektir.
    static void AskToClose(IReadOnlyCollection<string> names)
    {
        var owners = new HashSet<int>();
        EnumWindows((h, _) => { GetWindowThreadProcessId(h, out var id); owners.Add((int)id); return true; }, IntPtr.Zero);
        var targets = new List<UniqueProcess>();
        foreach (var p in Find(names))
            using (p)
                try { if (owners.Contains(p.Id)) { var t = p.StartTime.ToFileTimeUtc(); targets.Add(new() { Id = p.Id, Low = (uint)t, High = (uint)(t >> 32) }); } }
                catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { }
        if (targets.Count == 0 || RmStartSession(out var session, 0, new StringBuilder(64)) != 0) return;
        try { if (RmRegisterResources(session, 0, null, (uint)targets.Count, [.. targets], 0, null) == 0) _ = RmShutdown(session, 0, IntPtr.Zero); }
        finally { _ = RmEndSession(session); }
    }

    [StructLayout(LayoutKind.Sequential)] struct UniqueProcess { public int Id; public uint Low, High; }
    delegate bool WindowProc(IntPtr h, IntPtr l);
    [DllImport("user32")] static extern bool EnumWindows(WindowProc p, IntPtr l);
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint id);
    [DllImport("rstrtmgr", CharSet = CharSet.Unicode)] static extern int RmStartSession(out uint session, int flags, StringBuilder key);
    [DllImport("rstrtmgr", CharSet = CharSet.Unicode)] static extern int RmRegisterResources(uint session, uint files, string[]? names, uint apps, UniqueProcess[] processes, uint services, string[]? serviceNames);
    [DllImport("rstrtmgr")] static extern int RmShutdown(uint session, uint flags, IntPtr progress);
    [DllImport("rstrtmgr")] static extern int RmEndSession(uint session);
}
