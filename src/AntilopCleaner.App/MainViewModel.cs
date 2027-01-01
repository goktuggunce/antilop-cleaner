using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows;
using AntilopCleaner.Core;
namespace AntilopCleaner.App;

public abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    protected void Changed(string name) => PropertyChanged?.Invoke(this, new(name));
    /// <summary>Bağlı her şeyi yeniler.</summary>
    protected void AllChanged() { Changed(""); Changed("Item[]"); }
    public string this[string key] => Texts.Get(key);
    protected static string S(string tr, string en) => Language.English ? en : tr;
    protected static Visibility Show(bool b) => b ? Visibility.Visible : Visibility.Collapsed;
}

public static class Sizes
{
    public static string Text(long b)
    {
        var c = Language.Culture;
        return b >= 1L << 30 ? (b / (double)(1L << 30)).ToString("0.0", c) + " GB" : b >= 1L << 20 ? (b / (double)(1L << 20)).ToString("0", c) + " MB" : b > 0 ? Math.Max(1, b >> 10) + " KB" : "0 KB";
    }
    public static string Number(int n) => n.ToString("N0", Language.Culture);
    public static string Items(int n) => Language.English ? n == 1 ? "1 item" : $"{Number(n)} items" : $"{Number(n)} öğe";
}

public sealed record DetailLine(string Path, string Info);

public sealed class DriveChoice(DriveInfo drive) : Observable
{
    public DriveInfo Drive => drive;
    public string Root => drive.Name;
    public string Letter => Root.TrimEnd('\\');
    string _label = "";
    public long Free { get; private set; }
    public string Name => $"{Letter} {(_label.Length > 0 ? _label : S("Yerel Disk", "Local Disk"))}";
    public string FreeText => S($"{Sizes.Text(Free)} boş", $"{Sizes.Text(Free)} free");
    public void Refresh()
    {
        try { _label = drive.VolumeLabel; Free = drive.AvailableFreeSpace; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        AllChanged();
    }
}

public enum Stage { Start, Scanning, Results, Confirm, AskClose, Cleaning, Done, AskEmpty, SpaceStart, Measuring, Space, History, ClearHistory }

public sealed class MainViewModel : Observable
{
    readonly Folders _folders; readonly History _history; bool _historyFailed;
    DriveChoice _drive;
    CancellationTokenSource? _cts;
    Stage _stage; CleanReport? _report; long _free, _total, _freeBefore;
    double _progress; Text _progressText = new("", ""); List<Text> _failed = [];

    public MainViewModel(Folders? folders = null) { _folders = folders ?? Folders.Current(); _history = Core.History.For(_folders); History = new(_history); _drive = new(new(Path.GetPathRoot(_folders.Local)!)); Drives.Add(_drive); RefreshDrives(); ReadDrive(); }

    public ObservableCollection<DriveChoice> Drives { get; } = [];
    public DriveChoice SelectedDrive
    {
        get => _drive;
        set
        {
            if (value is null || value == _drive || !CanScan) return;
            _drive = value; ReadDrive();
            // Liste açıksa yeni diskin listesi gelsin.
            if (IsSpaceTab) _ = MeasureAsync(); else if (Stage is Stage.Start or Stage.History) AllChanged(); else _ = ScanAsync();
        }
    }

    /// <summary>Takılan veya çıkarılan diskleri yansıtır.</summary>
    public void RefreshDrives()
    {
        var now = Folders.Drives().ToList();
        foreach (var gone in Drives.Where(d => d != _drive && now.All(n => n.Name != d.Root)).ToList()) Drives.Remove(gone);
        foreach (var d in now.Where(n => Drives.All(x => x.Root != n.Name))) Drives.Insert(Drives.TakeWhile(x => string.CompareOrdinal(x.Root, d.Name) < 0).Count(), new(d));
        foreach (var d in Drives) d.Refresh();
    }

    // "Yer kaplayanlar" sekmesi: yalnızca ölçer ve gösterir.
    public SpaceViewModel Space { get; } = new();
    Stage _cleanStage; DriveChoice? _cleanDrive, _spaceDrive;
    public bool IsSpaceTab { get => Stage is Stage.SpaceStart or Stage.Measuring or Stage.Space; set { if (value) OpenSpace(); } }
    public bool IsHistoryTab { get => Stage is Stage.History or Stage.ClearHistory; set { if (value) OpenHistory(); } }
    public bool IsCleanTab { get => !IsSpaceTab && !IsHistoryTab; set { if (value) OpenClean(); } }

    void OpenSpace()
    {
        if (IsSpaceTab || !CanScan) return;
        LeaveClean();
        if (Space.Root is not null && _spaceDrive == _drive) Stage = Stage.Space; else _ = MeasureAsync();
    }
    void LeaveClean() { if (IsCleanTab) (_cleanStage, _cleanDrive) = (Stage, _drive); }

    // "Geçmiş" sekmesi
    public HistoryViewModel History { get; }
    void OpenHistory() { if (IsHistoryTab || !CanScan) return; LeaveClean(); History.Load(); Stage = Stage.History; }
    public void AskClearHistory() { if (Stage == Stage.History) Stage = Stage.ClearHistory; }
    public void ClearHistory() { if (Stage != Stage.ClearHistory) return; History.Clear(); Stage = Stage.History; }
    public Visibility HistoryVisible => Show(IsHistoryTab);
    public Visibility ClearHistoryVisible => Show(Stage == Stage.ClearHistory);

    void OpenClean()
    {
        if (IsCleanTab || !CanScan) return;
        if (_cleanDrive != _drive) { Safe.Clear(); Review.Clear(); _failed = []; _cleanStage = Stage.Start; } // liste eski diske aitti
        Stage = _cleanStage;
    }

    public async Task MeasureAsync()
    {
        if (!CanScan) return;
        using var cts = _cts = new CancellationTokenSource();
        var scanner = new SpaceScanner(); var drive = _drive; ReadDrive(); var used = _total - _free; Space.Clear();
        void Tick() { var m = Math.Min(scanner.Measured, used); SetProgress(used <= 0 ? 0 : 100.0 * m / used, new($"Klasörler ölçülüyor: {Sizes.Text(m)}", $"Measuring folders: {Sizes.Text(m)}")); }
        Tick(); Stage = Stage.Measuring;
        var timer = new System.Windows.Threading.DispatcherTimer(TimeSpan.FromMilliseconds(200), System.Windows.Threading.DispatcherPriority.Normal, (_, _) => Tick(), System.Windows.Threading.Dispatcher.CurrentDispatcher);
        try { var root = await Task.Run(() => scanner.Scan(drive.Root, cts.Token)); ReadDrive(); await Space.SetAsync(root, _total - _free); _spaceDrive = drive; Stage = Stage.Space; }
        catch (Exception e) when (cts.IsCancellationRequested && e is (OperationCanceledException or AggregateException)) { Stage = Stage.SpaceStart; }
        catch { Stage = Stage.SpaceStart; throw; }
        finally { timer.Stop(); _cts = null; }
    }

    public IntPtr Owner { get; set; }
    public ObservableCollection<RowViewModel> Safe { get; } = [];
    public ObservableCollection<RowViewModel> Review { get; } = [];
    IEnumerable<RowViewModel> Selected => Safe.Concat(Review).Where(r => r.IsSelected != false);
    long Sum(bool permanent) => Selected.Where(x => x.Scan.Rule.Permanent == permanent).Sum(x => x.SelectedSize);
    string Names(bool permanent) => string.Join(", ", Selected.Where(x => x.Scan.Rule.Permanent == permanent).Select(x => x.Title));

    public Stage Stage { get => _stage; private set { _stage = value; Changed(nameof(Stage)); AllChanged(); } }

    public bool IsTurkish { get => !Language.English; set { if (value) SetLanguage(false); } }
    public bool IsEnglish { get => Language.English; set => SetLanguage(value); }
    void SetLanguage(bool english)
    {
        if (Language.English == english) return;
        Language.English = english; LanguageSetting.Save(); Relabel();
    }
    public void Relabel() { foreach (var r in Safe.Concat(Review)) r.Relabel(); foreach (var d in Drives) d.Refresh(); Space.Relabel(); History.Relabel(); AllChanged(); }

    public bool IsBusy => Stage is Stage.Scanning or Stage.Cleaning or Stage.Measuring;
    public bool IsScanning => Stage == Stage.Scanning;
    public bool CanScan => Stage is Stage.Start or Stage.Results or Stage.Done or Stage.SpaceStart or Stage.Space or Stage.History;
    public bool CanClean => Stage == Stage.Results && Selected.Any();
    public Visibility StartVisible => Show(Stage is Stage.Start or Stage.SpaceStart);
    public Visibility SpaceVisible => Show(Stage == Stage.Space);
    public string PageTitle => Texts.Get(IsHistoryTab ? "HistoryTab" : IsSpaceTab ? "SpaceTab" : "CleanTab");
    public string StartTitle => Texts.Get(IsSpaceTab ? "SpaceTitle" : "StartTitle");
    public string StartText => Texts.Get(IsSpaceTab ? "SpaceText" : "StartText");
    public Visibility ListVisible => Show(Stage is Stage.Results or Stage.Confirm or Stage.AskClose);
    public Visibility BusyVisible => Show(IsBusy);
    public Visibility ConfirmVisible => Show(Stage == Stage.Confirm);
    public Visibility AskCloseVisible => Show(Stage == Stage.AskClose);
    public Visibility DoneVisible => Show(Stage is Stage.Done or Stage.AskEmpty);
    public Visibility RescanVisible => Show(Stage is Stage.Results or Stage.Confirm or Stage.AskClose or Stage.Done or Stage.AskEmpty or Stage.Space);
    public Visibility SafeVisible => Show(Safe.Count > 0);
    public Visibility ReviewVisible => Show(Review.Count > 0);
    public Visibility AnyVisible => Show(Safe.Count + Review.Count > 0);
    public Visibility EmptyVisible => Show(Safe.Count + Review.Count == 0);
    public Visibility MessageVisible => Show(_failed.Count > 0);
    public string Message => S("Şunlar taranamadı: ", "Could not scan: ") + string.Join(", ", _failed);

    string Drive => _drive.Letter;
    public string NothingText => S($"{Drive} sürücüsünde silinecek dosya bulunamadı.", $"No files to delete on drive {Drive}.");
    public string FreeLine => S($"{Sizes.Text(_free)} boş", $"{Sizes.Text(_free)} free");
    public string TotalText => S($"{Sizes.Text(_total - _free)} / {Sizes.Text(_total)} dolu", $"{Sizes.Text(_total - _free)} of {Sizes.Text(_total)} used");
    long Gain => Stage is Stage.Results or Stage.Confirm or Stage.AskClose ? Math.Min(Sum(true), _total - _free) : 0;
    public string GainText => S($"Silince {Sizes.Text(_free + Gain)} boş olacak", $"{Sizes.Text(_free + Gain)} free after deleting");
    public Visibility GainVisible => Show(Gain > 0);
    static GridLength Star(long v) => new(Math.Max(0, v), GridUnitType.Star);
    public GridLength UsedWidth => Star(_total - _free - Gain);
    public GridLength GainWidth => Star(Gain);
    public GridLength FreeWidth => Star(_free);

    public string SelectedText { get { var t = Sizes.Text(Selected.Sum(r => r.SelectedSize)); return Selected.Any() ? S($"{t} seçildi", $"{t} selected") : S("Hiçbir şey seçilmedi", "Nothing selected"); } }
    public string SelectedNote { get { var t = Sizes.Text(Sum(false)); return S($"{t} Geri Dönüşüm Kutusu'na taşınacak", $"{t} will go to the Recycle Bin"); } }
    public Visibility HasReview => Show(Sum(false) > 0);
    public Visibility HasSafe => Show(Sum(true) > 0);

    public string ConfirmTitle { get { var t = Sizes.Text(Selected.Sum(r => r.SelectedSize)); return Sum(true) > 0 ? S($"{t} silinsin mi?", $"Delete {t}?") : S($"{t} Geri Dönüşüm Kutusu'na taşınsın mı?", $"Move {t} to the Recycle Bin?"); } }
    public string ConfirmAction => Sum(true) > 0 ? S("Sil", "Delete") : S("Taşı", "Move");
    public string ConfirmDelete => S($"Kalıcı olarak silinecek: {Names(true)}. Bu işlem geri alınamaz.", $"Permanently deleted: {Names(true)}. This can't be undone.");
    public string ConfirmRecycle => S($"Geri Dönüşüm Kutusu'na taşınacak: {Names(false)}. Kutuyu boşaltana kadar yer kaplarlar.", $"Moved to the Recycle Bin: {Names(false)}. They take up space until you empty it.");

    public double Progress => _progress;
    public string ProgressText => _progressText.ToString();
    void SetProgress(double p, Text text) { _progress = p; _progressText = text; Changed(nameof(Progress)); Changed(nameof(ProgressText)); }

    public string DoneTitle
    {
        get
        {
            if (_report is not { } r) return "";
            string d = Sizes.Text(r.Deleted), m = Sizes.Text(r.Recycled);
            return r.Cancelled ? S($"Durduruldu. {d} silindi.", $"Stopped. {d} deleted.") : r.Count == 0 ? S("Hiçbir dosya silinmedi", "No files were deleted")
                : r.Deleted > 0 ? S($"{d} silindi", $"{d} deleted") : S($"{m} taşındı", $"{m} moved");
        }
    }
    public string DoneText => _report is not { } r ? "" : S($"{Drive} sürücüsünde {Sizes.Text(_free)} boş yer var. Öncesinde {Sizes.Text(_freeBefore)} vardı.", $"Drive {Drive} has {Sizes.Text(_free)} free. It had {Sizes.Text(_freeBefore)} before.")
        + (r.Recycled > 0 ? " " + S($"{Sizes.Text(r.Recycled)} Geri Dönüşüm Kutusu'nda duruyor.", $"{Sizes.Text(r.Recycled)} is in the Recycle Bin.") : "")
        + (_historyFailed ? " " + S("Bu temizlik geçmişe kaydedilemedi.", "This cleanup could not be saved to the history.") : "");
    public IReadOnlyList<DetailLine> SkippedItems => _report?.Skipped.Take(300).Select(s => new DetailLine(s.Path.ToString(), s.Reason.ToString())).ToList() ?? [];
    public string SkippedText { get { var t = Sizes.Items(_report?.Skipped.Count ?? 0); return S($"{t} atlandı", $"{t} skipped"); } }
    public Visibility SkippedVisible => Show(_report?.Skipped.Count > 0);

    void ReadDrive() { try { _free = _drive.Drive.AvailableFreeSpace; _total = _drive.Drive.TotalSize; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _free = _total = 0; } }

    public async Task ScanAsync()
    {
        if (!CanScan || !IsCleanTab) return;
        using var cts = _cts = new CancellationTokenSource();
        var drive = _drive.Root; _failed = []; SetProgress(0, new("Dosyalar taranıyor", "Scanning files")); Stage = Stage.Scanning;
        try
        {
            var found = await Task.Run(() => Scanner.Scan(_folders, DateTime.UtcNow, Scanner.RunningProcesses, cts.Token, null, drive));
            Safe.Clear(); Review.Clear();
            foreach (var s in found.Where(s => s.Size > 0).OrderBy(s => s.RunningApp is not null).ThenByDescending(s => s.Size))
                (s.Rule.Risk == Risk.Safe ? Safe : Review).Add(new(s, AllChanged));
            _failed = found.Where(s => s.Error is not null).Select(s => s.Rule.Title).ToList();
            ReadDrive(); Stage = Stage.Results;
        }
        catch (Exception e) when (cts.IsCancellationRequested && e is (OperationCanceledException or AggregateException)) { Safe.Clear(); Review.Clear(); Stage = Stage.Start; }
        catch { Safe.Clear(); Review.Clear(); Stage = Stage.Start; throw; }
        finally { _cts = null; }
    }

    public void AskConfirm() { if (CanClean) Stage = Stage.Confirm; }
    public void Back() { if (Stage is Stage.Confirm or Stage.AskClose) Stage = Stage.Results; else if (Stage == Stage.ClearHistory) Stage = Stage.History; else if (Stage == Stage.AskEmpty) Stage = Stage.Done; }

    // Sonuç ekranından bu diskin Geri Dönüşüm Kutusu'nu boşaltma. Kutu, temizlik listesindeki kuralla okunur ve silinir.
    RuleScan? _bin; bool _readingBin;
    public Visibility EmptyBinVisible => Show(_report?.Recycled > 0);
    public string EmptyTitle => S($"{Drive} sürücüsünün Geri Dönüşüm Kutusu boşaltılsın mı?", $"Empty the Recycle Bin of drive {Drive}?");
    public string EmptyText
    {
        get
        {
            long all = _bin?.Size ?? 0, older = all - Math.Min(all, _report?.Recycled ?? 0);
            return S($"Kutudaki {Sizes.Items(_bin?.Items.Count ?? 0)} ({Sizes.Text(all)}) kalıcı olarak silinecek. Bu işlem geri alınamaz.", $"{Sizes.Items(_bin?.Items.Count ?? 0)} in the bin ({Sizes.Text(all)}) will be permanently deleted. This can't be undone.")
                + (older > 0 ? "\n\n" + S($"Bunun {Sizes.Text(older)} kadarı bu temizlikten değil, daha önce sildiğin dosyalar.", $"{Sizes.Text(older)} of this is not from this cleanup. You deleted it earlier.") : "");
        }
    }
    public Visibility AskEmptyVisible => Show(Stage == Stage.AskEmpty);
    Task<RuleScan> ReadBinAsync() { var root = _drive.Root; return Task.Run(() => Scanner.Scan(_folders, DateTime.UtcNow, Scanner.RunningProcesses, default, [Rules.All.Single(r => r.Id == "bin")], root)[0]); }

    internal void SetMovedForTest(long size) { if (_report is { } r) { r.Recycled = size; AllChanged(); } }

    public async Task AskEmptyBinAsync()
    {
        if (Stage != Stage.Done || _readingBin || _report is not { Recycled: > 0 } report) return;
        _readingBin = true;
        try
        {
            var bin = await ReadBinAsync();
            if (Stage != Stage.Done || _report != report) return; // bu arada başka ekrana geçildi
            if (bin.Items.Count == 0) { report.Recycled = 0; AllChanged(); return; } // kutu elle boşaltılmış
            _bin = bin; Stage = Stage.AskEmpty;
        }
        finally { _readingBin = false; }
    }

    public async Task EmptyBinAsync()
    {
        if (Stage != Stage.AskEmpty || _report is not { } first || _bin is not { } bin) return;
        var start = _freeBefore;
        await RunAsync([bin]); _freeBefore = start; // sonuç iki adımı birlikte anlatır
        if (_report is not { } second) return;
        second.Deleted += first.Deleted; second.Count += first.Count; var tried = new HashSet<string>(bin.Items.Select(i => i.Display)); second.Skipped.InsertRange(0, first.Skipped.Where(s => !tried.Contains(s.Path.Tr))); // kutuda yeniden denenenler eski sonucuyla kalmasın
        second.Recycled = Math.Min(first.Recycled, (await ReadBinAsync()).Size); AllChanged();
    }

    RowViewModel? _toClose;
    public string CloseTitle => S($"{_toClose?.AppName} kapatılsın mı?", $"Close {_toClose?.AppName}?");
    public string CloseText => S("Kaydetmediğin bir şey varsa önce kaydet. Açık indirme veya oyunlar da durur.", "Save your work first. Downloads and games in progress will stop too.");
    public void AskClose(RowViewModel row) { if (Stage != Stage.Results) return; _toClose = row; Stage = Stage.AskClose; }

    public async Task CloseAppAsync()
    {
        if (Stage != Stage.AskClose || _toClose is not { } asked) return;
        var names = asked.Scan.Rule.Processes; var drive = _drive.Root; Stage = Stage.Results;
        var rows = Safe.Concat(Review).Where(r => !r.CanSelect && r.Scan.Rule.Processes.Intersect(names).Any()).ToList();
        rows.ForEach(r => r.SetClosing(true, false));
        var closed = await Task.Run(() => AppCloser.Close(names, TimeSpan.FromSeconds(20)));
        if (!closed) { rows.ForEach(r => r.SetClosing(false, true)); return; }
        // Yalnızca bu uygulamanın satırları yenilenir, diğer seçimler korunur.
        var fresh = await Task.Run(() => Scanner.Scan(_folders, DateTime.UtcNow, Scanner.RunningProcesses, default, rows.Select(r => r.Scan.Rule).ToList(), drive));
        for (var i = 0; i < rows.Count; i++)
        {
            var (row, scan) = (rows[i], fresh[i]);
            var list = Safe.Contains(row) ? Safe : Review; var at = list.IndexOf(row);
            if (at < 0) continue; // bu arada yeniden tarandı
            if (Stage is Stage.Confirm or Stage.Cleaning) { row.SetClosing(false, false); continue; }
            if (scan.Size > 0) list[at] = new(scan, AllChanged) { IsExpanded = row.IsExpanded }; else list.RemoveAt(at);
        }
        AllChanged();
    }
    public void Cancel() => _cts?.Cancel();

    public async Task CleanAsync()
    {
        if (Stage != Stage.Confirm) return;
        await RunAsync(Selected.Select(r => r.SelectedScan).ToList());
    }

    async Task RunAsync(List<RuleScan> chosen)
    {
        var report = new CleanReport(); var letter = Drive;
        void Remember() => _historyFailed = report.Count > 0 && !_history.Add(new(DateTime.UtcNow, letter, report.Skipped.Count, report.Parts));
        using var cts = _cts = new CancellationTokenSource();
        Space.Clear(); // silmeden sonra eski ölçüm yanlış olur
        ReadDrive(); _freeBefore = _free; SetProgress(0, new("Siliniyor", "Deleting")); Stage = Stage.Cleaning;
        var progress = new Progress<CleanProgress>(p => { if (Stage == Stage.Cleaning) SetProgress(p.Total == 0 ? 0 : 100.0 * p.Done / p.Total, p.Title ?? _progressText); });
        try
        {
            var cleaner = new Cleaner(Scanner.RunningProcesses, new ShellRecycler(Owner), () => DateTime.UtcNow);
            _report = await Task.Run(() => cleaner.Clean(chosen, progress, cts.Token, report)); Remember();
            Safe.Clear(); Review.Clear(); ReadDrive(); Stage = Stage.Done;
        }
        catch { Remember(); Safe.Clear(); Review.Clear(); ReadDrive(); Stage = Stage.Start; throw; }
        finally { _cts = null; }
    }
}
