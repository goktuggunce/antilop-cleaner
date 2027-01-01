using System.Windows;
using AntilopCleaner.Core;
namespace AntilopCleaner.App;

public sealed class ItemViewModel(CleanItem item, RowViewModel row) : Observable
{
    bool _selected;
    public CleanItem Item => item;
    public string Path => item.Display;
    public string Info => Sizes.Text(item.Size);
    public bool CanSelect => row.CanSelect;
    public Visibility CheckVisibility => Show(row.ItemsSelectable);
    public bool IsSelected { get => _selected; set { if (value && !CanSelect || value == _selected) return; SetQuietly(value); row.ItemChanged(); } }
    public void SetQuietly(bool value) { _selected = value; Changed(nameof(IsSelected)); }
    public void Relabel() => AllChanged();
}

public sealed class RowViewModel : Observable
{
    const int Shown = 200;
    readonly Action _changed;
    bool _all, _expanded, _closing, _refusedToClose;

    public RowViewModel(RuleScan scan, Action changed)
    {
        (Scan, _changed) = (scan, changed);
        Details = (ItemsSelectable ? scan.Items : scan.Items.Take(Shown)).Select(i => new ItemViewModel(i, this)).ToList();
        SetAll(scan.Rule.Risk == Risk.Safe && CanSelect);
    }

    public RuleScan Scan { get; }
    public IReadOnlyList<ItemViewModel> Details { get; }
    /// <summary>Önbellek parçaları tek tek anlam taşımaz; yalnızca dosya veya klasör olarak tanınan öğeler ayrı seçilir.</summary>
    public bool ItemsSelectable => Scan.Rule.Mode == ItemMode.Whole;
    public bool CanSelect => Scan.RunningApp is null;

    public long SelectedSize { get; private set; }
    /// <summary>Yalnızca işaretli öğeleri içeren liste; silme buna göre yapılır.</summary>
    public RuleScan SelectedScan => ItemsSelectable ? new(Scan.Rule, Details.Where(d => d.IsSelected).Select(d => d.Item).ToList(), Scan.RunningApp, Scan.Error) : Scan;

    int SelectedCount => Details.Count(d => d.IsSelected);
    public bool? IsSelected
    {
        get => !ItemsSelectable ? _all : SelectedCount is var n && n == 0 ? false : n == Details.Count ? true : null;
        set { SetAll(value == true && CanSelect); Refresh(); }
    }
    void SetAll(bool value)
    {
        _all = value;
        if (ItemsSelectable) foreach (var d in Details) d.SetQuietly(value);
        SelectedSize = value ? Scan.Size : 0;
    }
    public void ItemChanged() { SelectedSize = Details.Where(d => d.IsSelected).Sum(d => d.Item.Size); Refresh(); }
    void Refresh() { AllChanged(); _changed(); }

    string App => AppNames.Of(Scan.RunningApp!);
    public string AppName => CanSelect ? "" : App;
    public string Title => Scan.Rule.Title.ToString();
    public string Why => Scan.Rule.Why.ToString();
    public string Size => IsSelected is null ? $"{Sizes.Text(SelectedSize)} / {Sizes.Text(Scan.Size)}" : Sizes.Text(Scan.Size);
    public string Note => CanSelect ? ""
        : App == "uv" ? S("uv şu anda çalışıyor. İşi bitince yeniden tara.", "uv is running. Scan again when it finishes.")
        : _closing ? S($"{App} kapatılıyor", $"Closing {App}")
        : _refusedToClose ? S($"{App} kapanmadı. Saatin yanındaki simgesinden çıkıp yeniden tara.", $"{App} did not close. Quit it from its icon near the clock, then scan again.")
        : S($"{App} açıkken silinemez.", $"Can't be deleted while {App} is open.");
    public Visibility NoteVisibility => Show(!CanSelect);
    public Visibility CloseVisibility => Show(!CanSelect && App != "uv" && !_closing);
    public string CloseLabel => $"{AppName}: {this["CloseApp"]}";
    public void SetClosing(bool closing, bool refused) { _closing = closing; _refusedToClose = refused; AllChanged(); }

    public string FilesLabel => $"{Title}: {this["ShowFiles"]}";
    public bool IsExpanded { get => _expanded; set { _expanded = value; Changed(nameof(IsExpanded)); } }
    public string Count => !ItemsSelectable && Scan.Items.Count > Shown
        ? S($"{Sizes.Items(Scan.Items.Count)} var, en büyük {Shown} tanesi listeleniyor", $"{Sizes.Items(Scan.Items.Count)}, showing the largest {Shown}")
        : ItemsSelectable && CanSelect ? S($"{Sizes.Items(Scan.Items.Count)}, {Sizes.Number(SelectedCount)} seçili", $"{Sizes.Items(Scan.Items.Count)}, {Sizes.Number(SelectedCount)} selected") : Sizes.Items(Scan.Items.Count);
    public void Relabel() { foreach (var d in Details) d.Relabel(); AllChanged(); }
}
