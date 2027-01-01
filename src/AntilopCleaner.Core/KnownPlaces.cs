using System.Text.RegularExpressions;
namespace AntilopCleaner.Core;

/// <summary>Bilinen büyük klasör ve dosyaların kısa açıklaması. Tanınmayan yer için açıklama gösterilmez.</summary>
public static class KnownPlaces
{
    static readonly (Regex Path, Text Note)[] All =
    [
        P(@"^.:\\pagefile\.sys$", "Windows'un bellek dosyası. Boyutunu Windows yönetir.", "Windows memory file. Windows manages its size."),
        P(@"^.:\\swapfile\.sys$", "Windows'un bellek dosyası. Boyutunu Windows yönetir.", "Windows memory file. Windows manages its size."),
        P(@"^.:\\hiberfil\.sys$", "Hazırda bekletme ve Hızlı Başlatma için. Kapatmak istersen yönetici terminalinde: powercfg /h off", "Used by hibernation and Fast Startup. To turn it off, run in an administrator terminal: powercfg /h off"),
        P(@"^.:\\Windows$", "Windows'un kendisi. Bazı dosyaları iki kez sayılır, gerçek boyutu daha küçüktür.", "Windows itself. Some files are counted twice, so the real size is smaller."),
        P(@"^.:\\Windows\\WinSxS$", "Windows güncelleme dosyaları. Elle silme. Depolama ayarlarındaki Temizleme önerileri küçültebilir.", "Windows update files. Don't delete by hand. Cleanup recommendations in Storage settings can shrink it."),
        P(@"^.:\\Windows\\Installer$", "Programları onarmak ve kaldırmak için gerekli. Elle silme.", "Needed to repair and uninstall programs. Don't delete by hand."),
        P(@"^.:\\Windows\.old$", "Önceki Windows sürümü. Depolama ayarlarından kaldırabilirsin.", "Your previous Windows version. You can remove it in Storage settings."),
        P(@"^.:\\Program Files( \(x86\))?$", "Kurulu programlar. Kullanmadıklarını Ayarlar > Uygulamalar'dan kaldır.", "Installed programs. Uninstall the ones you don't use in Settings > Apps."),
        P(@"\\WindowsApps$", "Microsoft Store uygulamaları. Ayarlar > Uygulamalar'dan kaldırılır.", "Microsoft Store apps. Uninstall them in Settings > Apps."),
        P(@"^.:\\ProgramData$", "Programların ortak verileri. Elle silme.", "Data shared by programs. Don't delete by hand."),
        P(@"^.:\\Users$", "Kullanıcı hesaplarının dosyaları.", "Files of the user accounts."),
        P(@"^.:\\\$Recycle\.Bin$", "Silinmiş dosyalar. Temizlik sekmesinden boşaltabilirsin.", "Deleted files. You can empty it in the Cleanup tab."),
        P(@"^.:\\System Volume Information$", "Geri yükleme noktaları. Windows'un Sistem Koruması ayarından yönetilir.", "Restore points. Managed in the System Protection settings of Windows."),
        P(@"\\Users\\[^\\]+\\AppData$", "Uygulamaların ayar ve verileri. Hangisinin büyük olduğunu görmek için içine gir.", "Settings and data of your apps. Open it to see which one is large."),
        P(@"\\Users\\[^\\]+\\Downloads$", "İndirdiğin dosyalar. Eski kurulumlar Temizlik sekmesinde de listelenir.", "Files you downloaded. Old installers are also listed in the Cleanup tab."),
        P(@"\\AppData\\Local\\Temp$", "Geçici dosyalar. Temizlik sekmesinden sil.", "Temporary files. Delete them in the Cleanup tab."),
        P(@"\\AppData\\Local\\Packages$", "Store uygulamalarının verileri.", "Data of Store apps."),
        P(@"\\Packages\\[^\\]*WhatsApp[^\\]*$", "WhatsApp sohbetleri ve medyası. WhatsApp'ın depolama ayarından küçült.", "WhatsApp chats and media. Reduce it in WhatsApp's storage settings."),
        P(@"\\Packages\\[^\\]*Spotify[^\\]*$", "Spotify verileri ve indirilen şarkılar. Spotify ayarlarından küçült.", "Spotify data and downloaded songs. Reduce it in Spotify settings."),
        P(@"\\AppData\\Local\\CapCut$", "CapCut programı ve verileri. Kullanmıyorsan programı kaldır.", "CapCut and its data. Uninstall it if you don't use it."),
        P(@"\\AppData\\Local\\Claude-Data$", "Claude uygulamasının verileri. Oturumların burada, elle silme.", "Data of the Claude app. Your sessions are here, don't delete by hand."),
        P(@"\\vm_bundles$", "Claude'un sanal makinesi. Claude'a ait, elle silme.", "Claude's virtual machine. It belongs to Claude, don't delete by hand."),
        P(@"\\Users\\[^\\]+\\\.claude$", "Claude Code ayarları ve sohbet geçmişi.", "Claude Code settings and chat history."),
        P(@"\\Users\\[^\\]+\\\.codex$", "Codex ayarları ve geçmişi.", "Codex settings and history."),
        P(@"\\(npm-cache|uv\\cache|pip\\cache)$", "İndirilen paketlerin kopyaları. Temizlik sekmesinden sil.", "Copies of downloaded packages. Delete them in the Cleanup tab."),
        P(@"\\\.nuget\\packages$", "Projelerinin kullandığı NuGet paketleri. Silersen yeniden iner.", "NuGet packages used by your projects. They download again if deleted."),
        P(@"\\node_modules$", "Projenin paketleri. Silersen npm install ile geri gelir.", "Packages of the project. npm install brings them back if deleted."),
        P(@"\\steamapps$", "Steam oyunları.", "Steam games."),
        P(@"\\steamapps\\common$", "Kurulu Steam oyunları. Oynamadıklarını Steam'den kaldır.", "Installed Steam games. Uninstall the ones you don't play in Steam."),
        P(@"\\steamapps\\workshop$", "Steam Atölyesi'nden abone olduğun içerikler. Steam'den aboneliği bırak.", "Workshop items you subscribe to. Unsubscribe in Steam."),
        P(@"\\steamapps\\downloading$", "Süren veya yarım kalan oyun indirmeleri. Steam'in indirmeler sayfasından yönet.", "Game downloads in progress. Manage them on Steam's downloads page."),
        P(@"\\Riot Games$", "Riot oyunları. Ayarlar > Uygulamalar'dan kaldırılır.", "Riot games. Uninstall them in Settings > Apps."),
        P(@"\\(XboxGames|XBOX GAMES)$", "Xbox uygulamasının oyunları. Xbox uygulamasından kaldırılır.", "Games of the Xbox app. Uninstall them in the Xbox app."),
        P(@"\\Epic Games$", "Epic Games oyunları veya verileri. Oyunları Epic'ten kaldır.", "Epic Games games or data. Uninstall games in Epic."),
        P(@"\\VirtualBox VMs?$", "VirtualBox sanal makineleri. VirtualBox'tan kaldır.", "VirtualBox virtual machines. Remove them in VirtualBox."),
    ];

    public static Text? NoteFor(string path) => All.FirstOrDefault(k => k.Path.IsMatch(path)).Note;
    static (Regex, Text) P(string pattern, string tr, string en) => (new(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), new(tr, en));
}
