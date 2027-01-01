using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Microsoft.Win32;
namespace AntilopCleaner.App;

public partial class MainWindow : Window
{
    bool _closeWhenDone; Core.SpaceNode? _shownFolder;
    public MainViewModel Model { get; }

    public MainWindow() : this(null) { }

    public MainWindow(Core.Folders? folders)
    {
        Model = new(folders); InitializeComponent(); DataContext = Model; Theme.Apply(this);
        VersionLabel.Text = "v" + typeof(MainWindow).Assembly.GetName().Version.ToString(3);
        Model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(Model.Stage)) return;
            var sheet = Model.Stage is Stage.Confirm or Stage.AskClose or Stage.ClearHistory or Stage.AskEmpty;
            if (!sheet && Body.IsEnabled && SystemParameters.ClientAreaAnimation)
            {
                Page.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(
                    .65, 1, TimeSpan.FromMilliseconds(160)) { FillBehavior = System.Windows.Media.Animation.FillBehavior.Stop });
            }
            Body.Effect = sheet ? new BlurEffect { Radius = 14, RenderingBias = RenderingBias.Performance } : null;
            Body.IsEnabled = !sheet;
            if (_closeWhenDone && !Model.IsBusy) Dispatcher.BeginInvoke(Close);
        };
        InitializeUpdates(folders == null);
        Model.Space.PropertyChanged += (_, _) =>
        {
            if (ReferenceEquals(_shownFolder, Model.Space.Current)) return; // dil değişince kaydırma bozulmasın
            _shownFolder = Model.Space.Current; SpaceScroller.ScrollToTop(); Dispatcher.BeginInvoke(CrumbScroller.ScrollToRightEnd, System.Windows.Threading.DispatcherPriority.Loaded);
        };
        MouseDown += async (_, e) => { if (Body.IsEnabled && e.ChangedButton == MouseButton.XButton1 && Model.Stage == Stage.Space) await Model.Space.UpAsync(); };
        KeyDown += async (_, e) => { if (Body.IsEnabled && e.Key == Key.Back && Model.Stage == Stage.Space) await Model.Space.UpAsync(); };
        AddHandler(Button.ClickEvent, new RoutedEventHandler(RowButton));
        AddHandler(PreviewMouseWheelEvent, new MouseWheelEventHandler(PassWheel));
        SystemEvents.UserPreferenceChanged += ThemeChanged; Closed += (_, _) => SystemEvents.UserPreferenceChanged -= ThemeChanged;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        Model.Owner = new WindowInteropHelper(this).Handle; HwndSource.FromHwnd(Model.Owner)!.AddHook(Hook); Theme.Apply(this);
    }

    void ThemeChanged(object s, UserPreferenceChangedEventArgs e) => Dispatcher.BeginInvoke(() => Theme.Apply(this));

    // İçteki dosya listesi sona gelince tekerlek dıştaki listeyi kaydırır.
    void PassWheel(object s, MouseWheelEventArgs e)
    {
        for (var d = e.OriginalSource as DependencyObject; d is not null; d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
            if (d is ScrollViewer { Tag: "inner" } v)
            {
                if (e.Delta > 0 ? v.VerticalOffset <= 0 : v.VerticalOffset >= v.ScrollableHeight) { var outer = Model.IsHistoryTab ? HistoryScroller : Scroller; outer.ScrollToVerticalOffset(outer.VerticalOffset - e.Delta / 2.0); e.Handled = true; }
                return;
            }
    }

    // Satır şablonu ayrı dosyada olduğu için düğmeleri buradan karşılanır.
    async void RowButton(object s, RoutedEventArgs e)
    {
        if (e.OriginalSource is not Button b) return;
        if (Equals(b.Tag, "close-app")) AskClose_Click(b, e);
        else if (Equals(b.Tag, "reveal") && b.DataContext is ItemViewModel i) Reveal(i.Item);
        else if (Equals(b.Tag, "reveal") && b.DataContext is SpaceRow r) Explore(r.Path.EndsWith(@":\$Recycle.Bin", StringComparison.OrdinalIgnoreCase) ? "shell:RecycleBinFolder" : $"/select,\"{r.Path}\"");
        else if (Equals(b.Tag, "open") && b.DataContext is SpaceRow { CanOpen: true } f) await Model.Space.OpenAsync(f.Node!);
        else if (Equals(b.Tag, "crumb") && b.DataContext is Crumb c) await Model.Space.OpenAsync(c.Node);
        else if (Equals(b.Tag, "open-bin")) Explore("shell:RecycleBinFolder");
        else if (Equals(b.Tag, "up")) await Model.Space.UpAsync();
    }

    static void Reveal(Core.CleanItem item)
    {
        // Kutudaki dosyaların gerçek adı anlamsızdır; Windows'un kendi kutu penceresi açılır.
        var target = item.Companion is not null ? "shell:RecycleBinFolder" : Core.Disk.Exists(item.Path) ? $"/select,\"{item.Path}\"" : $"\"{item.Root}\"";
        Explore(target);
    }

    static void Explore(string target)
    {
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", target) { UseShellExecute = false })?.Dispose();
    }

    async void Scan_Click(object s, RoutedEventArgs e) { if (Model.IsSpaceTab) await Model.MeasureAsync(); else await Model.ScanAsync(); }
    void Clean_Click(object s, RoutedEventArgs e) { Model.AskConfirm(); Dispatcher.BeginInvoke(() => BackButton.Focus()); }
    async void Confirm_Click(object s, RoutedEventArgs e) => await Model.CleanAsync();
    void Back_Click(object s, RoutedEventArgs e) => Model.Back();
    void Cancel_Click(object s, RoutedEventArgs e) => Model.Cancel();
    void Drives_Opened(object s, EventArgs e) => Model.RefreshDrives();
    void AskClose_Click(object s, RoutedEventArgs e) { if (((FrameworkElement)s).DataContext is RowViewModel r) { Model.AskClose(r); Dispatcher.BeginInvoke(() => KeepOpenButton.Focus()); } }
    async void CloseApp_Click(object s, RoutedEventArgs e) => await Model.CloseAppAsync();
    void AskClear_Click(object s, RoutedEventArgs e) { Model.AskClearHistory(); Dispatcher.BeginInvoke(() => KeepHistoryButton.Focus()); }
    void ClearHistory_Click(object s, RoutedEventArgs e) => Model.ClearHistory();
    async void AskEmpty_Click(object s, RoutedEventArgs e) { await Model.AskEmptyBinAsync(); if (Model.Stage == Stage.AskEmpty) _ = Dispatcher.BeginInvoke(() => KeepBinButton.Focus()); }
    async void EmptyBin_Click(object s, RoutedEventArgs e) => await Model.EmptyBinAsync();
    static string? InstalledUninstaller()
    {
        const string key = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Uninstall\AntilopGames.AntilopCleaner_is1";
        var dir = AppDomain.CurrentDomain.BaseDirectory;
        var path = Path.Combine(dir, "unins000.exe");
        var registered = (Registry.GetValue(key, "UninstallString", null) as string)?.Trim('"');
        return string.Equals(registered, path, StringComparison.OrdinalIgnoreCase)
            && File.Exists(path) && File.Exists(Path.ChangeExtension(path, ".dat")) ? path : null;
    }

    void Settings_Click(object sender, RoutedEventArgs e)
    {
        if (!Model.CanScan) return;
        (Theme.Force switch { true => DarkTheme, false => LightTheme, null => AutoTheme }).IsChecked = true;
        var installed = InstalledUninstaller() != null;
        UninstallButton.Visibility = installed ? Visibility.Visible : Visibility.Collapsed;
        RemovalInfo.SetBinding(TextBlock.TextProperty, installed ? "[RemovalInfo]" : "[Portable]");
        Body.IsEnabled = false;
        Body.Effect = new BlurEffect { Radius = 10, RenderingBias = RenderingBias.Performance };
        SettingsPanel.Visibility = Visibility.Visible;
        CloseSettings.Focus();
    }

    void Theme_Click(object sender, RoutedEventArgs e) =>
        Theme.Select(this, sender == AutoTheme ? null : sender == DarkTheme);

    void Settings_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        CloseSettings_Click(sender, e);
    }

    void CloseSettings_Click(object sender, RoutedEventArgs e)
    {
        SettingsPanel.Visibility = Visibility.Collapsed;
        Body.Effect = null;
        Body.IsEnabled = true;
        SettingsButton.Focus();
    }

    void Uninstall_Click(object sender, RoutedEventArgs e)
    {
        if (Model.IsBusy) return;
        try
        {
            // Inno Setup asks for confirmation before removing any files.
            var uninstaller = InstalledUninstaller() ?? throw new InvalidOperationException();
            using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(uninstaller)
            {
                UseShellExecute = false,
                WorkingDirectory = Path.GetTempPath()
            });
            if (process != null) Close();
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException)
        {
            MessageBox.Show(this, Texts.Get("RemovalError"), Title, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    void Close_Click(object s, RoutedEventArgs e) => Close();
    void Minimize_Click(object s, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    void Zoom_Click(object s, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    protected override void OnClosing(CancelEventArgs e)
    {
        // Silme ortasında kapanma: önce güvenli bir noktada dur.
        if (Model.IsBusy) { e.Cancel = true; _closeWhenDone = true; Model.Cancel(); }
        base.OnClosing(e);
    }

    // Çerçevesiz pencere ekranı kaplarken görev çubuğunun üstüne taşmasın.
    IntPtr Hook(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
    {
        if (msg != 0x24) return IntPtr.Zero;
        var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        if (!GetMonitorInfo(MonitorFromWindow(h, 2), ref info)) return IntPtr.Zero;
        var m = Marshal.PtrToStructure<MINMAXINFO>(l); var dpi = GetDpiForWindow(h) / 96.0;
        m.MaxPosition = new() { X = info.Work.Left - info.Monitor.Left, Y = info.Work.Top - info.Monitor.Top };
        m.MaxSize = new() { X = info.Work.Right - info.Work.Left, Y = info.Work.Bottom - info.Work.Top };
        m.MinTrack = new() { X = (int)(MinWidth * dpi), Y = (int)(MinHeight * dpi) };
        Marshal.StructureToPtr(m, l, false); handled = true; return IntPtr.Zero;
    }
#pragma warning disable CS0649 // Windows doldurur
    struct POINT { public int X, Y; }
    struct RECT { public int Left, Top, Right, Bottom; }
    struct MINMAXINFO { public POINT Reserved, MaxSize, MaxPosition, MinTrack, MaxTrack; }
    struct MONITORINFO { public int cbSize; public RECT Monitor, Work; public int Flags; }
    [DllImport("user32")] static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
    [DllImport("user32", EntryPoint = "GetMonitorInfoW")] static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFO i);
    [DllImport("user32")] static extern uint GetDpiForWindow(IntPtr h);
}
