using System.Diagnostics;
namespace AntilopCleaner.Core;

public static class Scanner
{
    public static IReadOnlyList<RuleScan> Scan(Folders folders, DateTime nowUtc, Func<ISet<string>> running,
        CancellationToken ct, IReadOnlyList<CleanRule>? rules = null, string? drive = null)
    {
        var context = new ScanContext(folders, nowUtc, ct, drive);
        var names = running();
        return (rules ?? Rules.All).AsParallel().AsOrdered().WithDegreeOfParallelism(4).Select(rule =>
        {
            try { return new RuleScan(rule, rule.Find(context).OrderByDescending(i => i.Size).ToList(), rule.Processes.FirstOrDefault(names.Contains), null); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return new RuleScan(rule, [], null, e.Message); }
        }).ToList();
    }

    public static ISet<string> RunningProcesses()
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in Process.GetProcesses()) using (p) set.Add(p.ProcessName);
        return set;
    }
}
