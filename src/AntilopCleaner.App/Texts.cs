using System.Globalization;
using System.IO;
using AntilopCleaner.Core;
namespace AntilopCleaner.App;

/// <summary>Seçilen dili hatırlar. Seçim yoksa Windows'un dili veya bölge biçimi Türkçeyse Türkçe, değilse İngilizce açılır.</summary>
public static class LanguageSetting
{
    static string FilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AntilopCleaner", "language.txt");

    public static void Load()
    {
        string? saved = null;
        try { if (File.Exists(FilePath)) saved = File.ReadAllText(FilePath).Trim(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        Language.English = saved switch { "en" => true, "tr" => false, _ => !new[] { CultureInfo.CurrentUICulture, CultureInfo.CurrentCulture }.Any(c => c.TwoLetterISOLanguageName == "tr") };
    }

    public static void Save()
    {
        try { Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!); File.WriteAllText(FilePath, Language.English ? "en" : "tr"); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // dil yine de bu oturumda değişir
    }
}

public static class Texts
{
    static readonly Dictionary<string, Text> All = new()
    {
        ["Close"] = new("Kapat", "Close"),
        ["Minimize"] = new("Küçült", "Minimize"),
        ["Zoom"] = new("Ekranı kapla", "Maximize"),
        ["CheckHint"] = new("GitHub güncellemeleri", "GitHub updates"),
        ["CheckNow"] = new("Güncellemeleri denetle", "Check for updates"),
        ["Checking"] = new("Güncellemeler denetleniyor…", "Checking for updates…"),
        ["Available"] = new("v{0} sürümü hazır", "Version {0} available"),
        ["UpToDate"] = new("En güncel sürümü kullanıyorsun.", "You’re up to date."),
        ["UpdateNow"] = new("Güncelle", "Update"),
        ["Later"] = new("Daha sonra", "Later"),
        ["Downloading"] = new("Güncelleme indiriliyor ve doğrulanıyor…", "Downloading and verifying the update…"),
        ["DownloadHint"] = new("Doğrulama bitince uygulama kapanacak ve kurulum sihirbazı açılacak.", "Once verified, the app will close and setup will open."),
        ["NoPackage"] = new("Uygun bir kurulum paketi bulunamadı.", "No compatible installer found."),
        ["MissingCli"] = new("GitHub CLI’ı kurup oturum aç.", "Install GitHub CLI and sign in."),
        ["CheckFailed"] = new("Bağlantını ve GitHub CLI oturumunu kontrol et.", "Check your connection and GitHub CLI login."),
        ["DownloadFailed"] = new("Kurulum başlatılamadı. Ayarlar’dan tekrar dene.", "Could not start setup. Retry from Settings."),
        ["InvalidUpdate"] = new("Güncelleme doğrulanamadı. Kurulum durduruldu.", "Update verification failed. Setup was stopped."),
        ["Settings"] = new("Ayarlar", "Settings"),
        ["Theme"] = new("Tema", "Theme"),
        ["Auto"] = new("Sistem", "System"),
        ["Light"] = new("Açık", "Light"),
        ["Dark"] = new("Koyu", "Dark"),
        ["Uninstall"] = new("Uygulamayı kaldır", "Uninstall app"),
        ["RemovalInfo"] = new("Onayladığında Antilop Cleaner, kısayolları, ayarları ve temizlik geçmişi kalıcı olarak silinir.", "Confirming permanently removes Antilop Cleaner, its shortcuts, preferences and cleanup history."),
        ["Portable"] = new("Bu kopya kurulum paketiyle kurulmamış. Kaldırmak için uygulamayı kapatıp kendi EXE dosyasını silebilirsin.", "This copy is portable. Close the app and delete its executable to remove it."),
        ["RemovalError"] = new("Kaldırma aracı açılamadı. Windows Ayarları’ndaki Yüklü uygulamalar bölümünü dene.", "Could not start the uninstaller. Try Installed apps in Windows Settings."),
        ["Language"] = new("Dil", "Language"),
        ["Rescan"] = new("Yeniden tara", "Scan again"),
        ["Scan"] = new("Taramayı başlat", "Start scan"),
        ["Stop"] = new("Durdur", "Stop"),
        ["Cancel"] = new("Vazgeç", "Cancel"),
        ["Delete"] = new("Sil…", "Delete…"),
        ["Drive"] = new("Disk seç", "Choose a drive"),
        ["StartTitle"] = new("Silinebilecek dosyaları bul", "Find files you can delete"),
        ["StartText"] = new("Tarama sırasında hiçbir dosya silinmez. Sonuçları inceleyip neyi sileceğini sen seçersin.", "Scanning never deletes files. Review the results and choose what to remove."),
        ["SafeTitle"] = new("Silinebilir", "OK to delete"),
        ["SafeText"] = new("Seçtiğin dosyalar kalıcı olarak silinir. Son 24 saatte değişen dosyalar listelenmez.", "Selected files are permanently deleted. Files changed in the last 24 hours are not listed."),
        ["ReviewTitle"] = new("Silmeden önce kontrol et", "Check before deleting"),
        ["ReviewText"] = new("İçlerinde lazım olan bir dosya olabilir. Seçtiklerin Geri Dönüşüm Kutusu'na taşınır, kutuyu seçersen içi boşaltılır.", "You may still need some of these. What you select is moved to the Recycle Bin. Selecting the bin itself empties it."),
        ["CleanTab"] = new("Temizlik", "Cleanup"),
        ["SpaceTab"] = new("Yer kaplayanlar", "Disk usage"),
        ["HistoryTab"] = new("Geçmiş", "History"),
        ["HistoryHint"] = new("Bu kayıt yalnızca bilgisayarında durur. Son 200 temizlik saklanır.", "This record stays on your computer. The last 200 cleanups are kept."),
        ["HistoryEmpty"] = new("Henüz bir şey silmedin.", "You haven't deleted anything yet."),
        ["HistoryEmptyText"] = new("Temizlikten sonra ne sildiğini burada görürsün.", "After a cleanup, you will see what was deleted here."),
        ["ClearHistory"] = new("Geçmişi temizle", "Clear history"),
        ["ClearTitle"] = new("Geçmiş temizlensin mi?", "Clear the history?"),
        ["ClearText"] = new("Yalnızca bu liste silinir, dosyalarına dokunulmaz. Bu işlem geri alınamaz.", "Only this list is removed, your files are not touched. This can't be undone."),
        ["ClearFailed"] = new("Geçmiş temizlenemedi. Dosyayı başka bir program kullanıyor olabilir.", "The history could not be cleared. Another program may be using the file."),
        ["BinHint"] = new("Kutuyu boşaltmadıysan taşınan dosyaları geri alabilirsin.", "You can restore moved files if you haven't emptied the bin."),
        ["EmptyBin"] = new("Kutuyu boşalt…", "Empty the bin…"),
        ["Empty"] = new("Boşalt", "Empty"),
        ["OpenBin"] = new("Kutuyu aç", "Open the bin"),
        ["SpaceTitle"] = new("Diskini neyin doldurduğunu gör", "See what fills your drive"),
        ["SpaceText"] = new("Klasörler büyükten küçüğe sıralanır. Buradan hiçbir şey silinmez.", "Folders are listed from largest to smallest. Nothing is deleted here."),
        ["SpaceHint"] = new("İçine girmek için bir klasöre tıkla. Buradan hiçbir şey silinmez.", "Click a folder to open it. Nothing is deleted here."),
        ["SpaceEmpty"] = new("Bu klasör boş.", "This folder is empty."),
        ["Up"] = new("Üst klasör", "Parent folder"),
        ["CloseApp"] = new("Kapat", "Close"),
        ["ShowInFolder"] = new("Klasörde göster", "Show in folder"),
        ["ShowFiles"] = new("Dosyaları göster", "Show files"),
    };
    public static string Get(string key) => All[key].ToString();
}
