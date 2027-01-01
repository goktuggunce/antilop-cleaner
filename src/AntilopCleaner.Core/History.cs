using System.Globalization;
using System.Text;
namespace AntilopCleaner.Core;

/// <summary>Bir temizlikte tek bir satırdan gerçekten silinen veya taşınanlar.</summary>
public sealed class CleanedPart(string ruleId, bool recycled)
{
    public string RuleId => ruleId;
    public bool Recycled => recycled;
    public int Count { get; set; }
    public long Size { get; set; }
    /// <summary>Önbelleklerde boştur; orada yalnızca sayı ve boyut tutulur.</summary>
    public List<(string Path, long Size)> Items { get; } = [];
    public string Title => Rules.All.FirstOrDefault(r => r.Id == RuleId)?.Title.ToString() ?? RuleId;
}

public sealed record Cleaning(DateTime WhenUtc, string Drive, int Skipped, IReadOnlyList<CleanedPart> Parts)
{
    public long Deleted => Parts.Where(p => !p.Recycled).Sum(p => p.Size);
    public long Recycled => Parts.Where(p => p.Recycled).Sum(p => p.Size);
}

/// <summary>Silme geçmişi. Yalnızca bu bilgisayardaki düz bir metin dosyasında durur; Windows dosya adlarında sekme karakterine izin vermez.</summary>
public sealed class History(string file)
{
    public const int Limit = 200;
    const int ItemLimit = 2000;

    public static History For(Folders f) => new(Path.Combine(f.Local, "AntilopCleaner", "history.txt"));

    /// <returns>Kaydedilemezse false. Silme işlemini etkilemez.</returns>
    public bool Add(Cleaning c)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.AppendAllText(file, Write(c), Encoding.UTF8);
            var all = Read(); if (all.Count <= Limit) return true;
            var fresh = file + ".yeni";
            File.WriteAllText(fresh, string.Concat(all.Take(Limit).Reverse().Select(Write)), Encoding.UTF8); File.Replace(fresh, file, null);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>En yeni temizlik önce gelir. Bozuk satırlar atlanır.</summary>
    public IReadOnlyList<Cleaning> Read()
    {
        var all = new List<Cleaning>(); List<CleanedPart>? parts = null;
        string[] lines;
        try { lines = File.Exists(file) ? File.ReadAllLines(file, Encoding.UTF8) : []; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
        foreach (var line in lines)
        {
            var x = line.Split('\t');
            if (x[0] == "C")
            {
                parts = null;
                if (x.Length == 4 && Number(x[1]) is { } t && t > 0 && t <= DateTime.MaxValue.Ticks && Number(x[3]) is { } skipped) all.Add(new(new((long)t, DateTimeKind.Utc), x[2], (int)skipped, parts = []));
            }
            else if (x[0] == "R" && x.Length == 5 && Number(x[3]) is { } count && Number(x[4]) is { } size) parts?.Add(new(x[1], x[2] == "1") { Count = (int)count, Size = size });
            else if (x[0] == "I" && x.Length == 3 && Number(x[1]) is { } s) parts?.LastOrDefault()?.Items.Add((x[2], s));
        }
        all.Reverse(); return all.Where(c => c.Parts.Count > 0).ToList();
    }

    public bool Clear() { try { File.Delete(file); return true; } catch (DirectoryNotFoundException) { return true; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; } }

    static long? Number(string s) => long.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : null;
    static string Write(Cleaning c)
    {
        var b = new StringBuilder(); void Line(params object[] x) => b.Append(string.Join("\t", x.Select(v => Convert.ToString(v, CultureInfo.InvariantCulture)))).Append("\r\n");
        Line("C", c.WhenUtc.Ticks, c.Drive, c.Skipped);
        foreach (var p in c.Parts) { Line("R", p.RuleId, p.Recycled ? 1 : 0, p.Count, p.Size); foreach (var (path, size) in p.Items.OrderByDescending(i => i.Size).Take(ItemLimit)) Line("I", size, path); }
        return b.ToString();
    }
}
