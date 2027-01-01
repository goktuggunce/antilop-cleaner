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
        ["Language"] = new("Dil", "Language"),
        ["Rescan"] = new("Yeniden tara", "Scan again"),
        ["Scan"] = new("Tara", "Scan"),
        ["Stop"] = new("Durdur", "Stop"),
        ["Cancel"] = new("Vazgeç", "Cancel"),
        ["Delete"] = new("Sil…", "Delete…"),
        ["Drive"] = new("Disk seç", "Choose a drive"),
        ["StartTitle"] = new("Silinebilecek dosyaları bul", "Find files you can delete"),
        ["StartText"] = new("Tarama bitince bulunanları görür, silmek istediklerini seçersin.", "When the scan finishes, you choose what to delete."),
        ["SafeTitle"] = new("Silinebilir", "OK to delete"),
        ["SafeText"] = new("Silmek programlarını bozmaz. Son 24 saatte değişen dosyalar listelenmez.", "Deleting these won't break your programs. Files changed in the last 24 hours are not listed."),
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
