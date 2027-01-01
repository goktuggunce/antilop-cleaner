namespace AntilopCleaner.Core;

public sealed record Skipped(Text Path, Text Reason);
public sealed record CleanProgress(Text? Title, int Done, int Total);
public sealed class CleanReport
{
    public long Deleted { get; set; }
    public long Recycled { get; set; }
    public int Count { get; set; }
    public bool Cancelled { get; set; }
    public List<Skipped> Skipped { get; } = [];
    public List<CleanedPart> Parts { get; } = [];
    internal void Record(CleanRule rule, CleanItem item, long size)
    {
        var part = Parts.FirstOrDefault(p => p.RuleId == rule.Id); if (part is null) Parts.Add(part = new(rule.Id, !rule.Permanent));
        part.Count++; part.Size += size; if (rule.Mode == ItemMode.Whole) part.Items.Add((item.Display, size));
    }
}

public interface IRecycler { /// <summary>Başarıda null, değilse nedeni.</summary>
    Text? Recycle(string path); }

public sealed class Cleaner(Func<ISet<string>> running, IRecycler recycler, Func<DateTime> nowUtc)
{
    public const string PendingSuffix = ".antilop-silinecek";

    public CleanReport Clean(IReadOnlyList<RuleScan> selected, IProgress<CleanProgress>? progress, CancellationToken ct, CleanReport? into = null)
    {
        var report = into ?? new CleanReport(); int done = 0, total = selected.Sum(s => s.Items.Count);
        foreach (var scan in selected)
        {
            var names = running();
            if (scan.Rule.Processes.FirstOrDefault(names.Contains) is { } app)
            {
                report.Skipped.Add(new(scan.Rule.Title, new($"{AppNames.Of(app)} açık olduğu için atlandı", $"Skipped because {AppNames.Of(app)} is open")));
                done += scan.Items.Count; continue;
            }
            foreach (var item in scan.Items)
            {
                if (ct.IsCancellationRequested) { report.Cancelled = true; return report; }
                if (done++ % 50 == 0) progress?.Report(new(scan.Rule.Title, done, total));
                CleanOne(scan.Rule, item, report, ct);
            }
        }
        progress?.Report(new(null, total, total));
        return report;
    }

    void CleanOne(CleanRule rule, CleanItem item, CleanReport report, CancellationToken ct)
    {
        try
        {
            if (Disk.Get(item.Path) is not { } entry) return;
            if (entry.IsFolder != item.IsDirectory || !SafeFs.IsSafeTarget(item.Root, item.Path)) { Skip(new("Konumu değişmiş", "Its location changed")); return; }
            if (SafeFs.Inspect(entry, ct) is not { } now) { Skip(new("Okuma izni yok", "No permission to read it")); return; }
            if (nowUtc() - now.TouchedUtc < rule.MinAge) { Skip(new("Taramadan sonra değişti", "Changed after the scan")); return; }

            if (!rule.Permanent)
            {
                if (recycler.Recycle(item.Path) is { } why) { Skip(why); return; }
                report.Recycled += now.Size;
            }
            else
            {
                if (entry.IsFolder) DeleteWhole(entry.FullName); else Disk.DeleteFile(entry.FullName);
                if (item.Companion is { } record && SafeFs.IsSafeTarget(item.Root, record)) Disk.DeleteFile(record);
                report.Deleted += now.Size;
            }
            report.Count++; report.Record(rule, item, now.Size);
        }
        catch (OperationCanceledException) { report.Cancelled = true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Skip(new("Başka bir program kullanıyor veya silme izni yok", "In use by another program, or no permission to delete it")); }

        void Skip(Text reason) => report.Skipped.Add(new(new(item.Display, item.Display), reason));
    }

    // Windows, içinde açık dosya olan klasörü yeniden adlandırmaz. Böylece kullanılan klasör yarım silinmez.
    static void DeleteWhole(string path)
    {
        if (!path.EndsWith(PendingSuffix, StringComparison.Ordinal))
        {
            var pending = path + PendingSuffix;
            if (Disk.Exists(pending)) pending = path + "." + Guid.NewGuid().ToString("N").Substring(0, 6) + PendingSuffix;
            Disk.Move(path, pending); path = pending;
        }
        Disk.DeleteFolder(path);
    }
}
