using System.Windows;
using AntilopCleaner.Core;
namespace AntilopCleaner.App;

public sealed record HistoryLine(string Name, string Size, bool IsTitle)
{
    public FontWeight Weight => IsTitle ? FontWeights.SemiBold : FontWeights.Normal;
    public Thickness Margin => IsTitle ? new(0, 8, 12, 2) : new(12, 2, 12, 2);
}

public sealed class HistoryRow(Cleaning cleaning) : Observable
{
    const int Shown = 200;
    bool _expanded;
    public string Title => cleaning.WhenUtc.ToLocalTime().ToString(Language.English ? "MMMM d, yyyy, HH:mm" : "d MMMM yyyy, HH:mm", Language.Culture);
    public string Size => Sizes.Text(cleaning.Deleted + cleaning.Recycled);
    public string Summary => string.Join(", ", new[]
    {
        S($"{cleaning.Drive} sürücüsü", $"Drive {cleaning.Drive}"),
        cleaning.Deleted > 0 ? S($"{Sizes.Text(cleaning.Deleted)} silindi", $"{Sizes.Text(cleaning.Deleted)} deleted") : "",
        cleaning.Recycled > 0 ? S($"{Sizes.Text(cleaning.Recycled)} Geri Dönüşüm Kutusu'na taşındı", $"{Sizes.Text(cleaning.Recycled)} moved to the Recycle Bin") : "",
        cleaning.Skipped > 0 ? S($"{Sizes.Items(cleaning.Skipped)} atlandı", $"{Sizes.Items(cleaning.Skipped)} skipped") : ""
    }.Where(x => x.Length > 0));
    public Visibility BinVisibility => Show(cleaning.Recycled > 0);
    public string ExpandLabel => $"{Title}: {this["ShowFiles"]}";
    public bool IsExpanded { get => _expanded; set { _expanded = value; Changed(nameof(IsExpanded)); Changed(nameof(Lines)); } }
    public IReadOnlyList<HistoryLine> Lines => _expanded ? cleaning.Parts.OrderByDescending(p => p.Size).SelectMany(Describe).ToList() : [];
    static IEnumerable<HistoryLine> Describe(CleanedPart p)
    {
        yield return new($"{p.Title}, {Sizes.Items(p.Count)}" + (p.Recycled ? S(", kutuya taşındı", ", moved to the bin") : ""), Sizes.Text(p.Size), true);
        foreach (var (path, size) in p.Items.Take(Shown)) yield return new(path, Sizes.Text(size), false);
        if (p.Items.Count > 0 && p.Count > Math.Min(Shown, p.Items.Count)) yield return new(S($"{Sizes.Items(p.Count - Math.Min(Shown, p.Items.Count))} daha", $"{Sizes.Items(p.Count - Math.Min(Shown, p.Items.Count))} more"), "", false);
    }
    public void Relabel() => AllChanged();
}

public sealed class HistoryViewModel(History history) : Observable
{
    IReadOnlyList<Cleaning> _all = []; bool _clearFailed;
    public IReadOnlyList<HistoryRow> Rows { get; private set; } = [];
    public string Total { get { var t = Sizes.Text(_all.Sum(c => c.Deleted + c.Recycled)); return S($"{Sizes.Number(_all.Count)} temizlikte toplam {t}", _all.Count == 1 ? $"{t} in 1 cleanup" : $"{t} in {Sizes.Number(_all.Count)} cleanups"); } }
    public Visibility AnyVisible => Show(Rows.Count > 0);
    public Visibility EmptyVisible => Show(Rows.Count == 0);
    public Visibility FailedVisible => Show(_clearFailed);
    public void Load() { _clearFailed = false; _all = history.Read(); Rows = _all.Select(c => new HistoryRow(c)).ToList(); AllChanged(); }
    public void Clear() { var ok = history.Clear(); Load(); _clearFailed = !ok; AllChanged(); }
    public void Relabel() { foreach (var r in Rows) r.Relabel(); AllChanged(); }
}
