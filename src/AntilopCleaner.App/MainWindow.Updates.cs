using System.Diagnostics;
using System.Windows;
using System.Windows.Media.Effects;


namespace AntilopCleaner.App;

public partial class MainWindow
{
    readonly CancellationTokenSource _lifetime = new();
    ReleaseUpdate? _release;
    string _updateStatus = "CheckHint";
    bool _checking, _downloading, _dismissed;

    void InitializeUpdates(bool autoCheck)
    {
        Closed += (_, _) => _lifetime.Cancel();
        Model.PropertyChanged += (_, e) => { if (e.PropertyName == "Item[]") ShowUpdateState(); };
        if (autoCheck) Loaded += async (_, _) => await CheckUpdatesAsync();
        ShowUpdateState();
    }

    void ShowUpdateState()
    {
        var ready = _release != null;
        UpdateBanner.Visibility = ready && !_dismissed ? Visibility.Visible : Visibility.Collapsed;
        UpdateLabel.Text = ready ? string.Format(Texts.Get("Available"), _release!.Version) : "";
        UpdateStatus.Text = ready ? UpdateLabel.Text : Texts.Get(_updateStatus);
        CheckButton.Content = Texts.Get(ready ? "UpdateNow" : "CheckNow");
        CheckButton.IsEnabled = !_checking && !_downloading;
    }

    async Task CheckUpdatesAsync()
    {
        if (_checking || _downloading) return;
        _checking = true;
        _updateStatus = "Checking";
        ShowUpdateState();
        try
        {
            _release = await Task.Run(() => ReleaseClient.CheckAsync(_lifetime.Token));
            _updateStatus = "UpToDate";
            _dismissed = false;
        }
        catch (InvalidDataException) { _updateStatus = "NoPackage"; }
        catch (Exception) { _updateStatus = "CheckFailed"; }
        finally { _checking = false; if (!_lifetime.IsCancellationRequested) ShowUpdateState(); }
    }

    async void Check_Click(object sender, RoutedEventArgs e)
    {
        if (_release == null) await CheckUpdatesAsync();
        else
        {
            CloseSettings_Click(sender, e);
            await InstallUpdateAsync();
        }
    }

    void Later_Click(object sender, RoutedEventArgs e)
    {
        _dismissed = true;
        ShowUpdateState();
    }

    async void Install_Click(object sender, RoutedEventArgs e) => await InstallUpdateAsync();

    async Task InstallUpdateAsync()
    {
        if (_release is not { } release || _downloading || !Model.CanScan || !Body.IsEnabled) return;
        _downloading = true;
        Body.IsEnabled = false;
        Body.Effect = new BlurEffect { Radius = 10, RenderingBias = RenderingBias.Performance };
        DownloadPanel.Visibility = Visibility.Visible;
        var token = _lifetime.Token;
        var path = Path.Combine(Path.GetTempPath(), $"Antilop-Setup-{Guid.NewGuid():N}.exe");
        try
        {
            using var verified = await Task.Run(async () =>
            {
                var signature = await ReleaseClient.DownloadAsync(release, path, token);
                token.ThrowIfCancellationRequested();
                return ReleaseClient.Verify(release, path, signature);
            });
            token.ThrowIfCancellationRequested();
            using var installer = Process.Start(new ProcessStartInfo(path, Model.IsEnglish ? "/LANG=en" : "/LANG=tr")
            {
                UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(path)!
            }) ?? throw new IOException();
            Close();
        }
        catch (Exception ex)
        {
            try { File.Delete(path); } catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException) { }
            if (token.IsCancellationRequested) return;
            Body.IsEnabled = true;
            Body.Effect = null;
            DownloadPanel.Visibility = Visibility.Collapsed;
            _downloading = false;
            _release = null;
            _updateStatus = ex is InvalidDataException ? "InvalidUpdate" : "DownloadFailed";
            ShowUpdateState();
            MessageBox.Show(this, Texts.Get(_updateStatus), Title, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
