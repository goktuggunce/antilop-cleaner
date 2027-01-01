# Temizlik uygulaması: tasarım

> İlk sürümün notudur. Güncel durum için README.md dosyasına bak.

**Amaç:** Neyin silinebileceğini bilmeyen biri de önemli bir şeyini kaybetmeden C sürücüsünde yer açabilsin.
**Kullananlar:** Sahibi ve arkadaşları; hepsi hem oyun oynuyor hem yazılım geliştiriyor. Kişisel kullanım.

## Davranış
- **Tara** hiçbir şey silmez. Her satır açılınca yollar, boyutlar ve neden silinebildiği görünür. Yalnızca bilgisayarda bulunan kalemler listelenir.
- **Güvenli** grup seçili gelir ve kalıcı silinir. Yalnızca yeniden oluşan veri içerir.
- **Önce bak** grubu seçili gelmez, Geri Dönüşüm Kutusu'na gider.
- **Temizle** önce özet gösterip onay ister; sonunda ölçülen açılan alanı ve atlananları yazar.

## Kalemler
- Güvenli: kullanıcı Temp'i, Visual Studio Installer artıkları, npm/pip/uv/NuGet HTTP önbellekleri, ekran kartı gölgelendirici önbellekleri, Steam ve Epic web önbellekleri, Discord önbelleği, tarayıcı önbellekleri (yalnızca önbellek klasörleri), çökme dökümleri.
- Önce bak: Claude/Codex eski geçici klasörleri, İndirilenler'deki eski kurulum dosyaları.

## Güvenlik kuralları
- Son 24 saatte değişen dosyalar ve kilitli dosyalar atlanır. Çalışan uygulamanın önbelleği atlanır ve söylenir.
- Silme yalnızca taramada bulunan ve kalemin izinli kökü altında kalan yollara uygulanır; silmeden hemen önce yeniden denetlenir.
- Bağlantılar (junction/symlink) izlenmez.
- Temp içindeki `claude` klasörü Güvenli gruba girmez; proje dosyası içerebilir.
- Belgeler, sohbet geçmişleri, şifreler, çerezler, oturumlar ve kayıt defteri kapsam dışıdır.
- Yönetici izni yok, ağ bağlantısı yok.

## Yaklaşımlar
1. **C# + WPF, tek dosya exe (seçilen):** gerekenler kurulu, Windows'a doğal erişim, arkadaşların ek kurulum yapması gerekmez.
2. Electron/Tauri: daha esnek görünüm; Electron büyük, Tauri için Rust kurulumu gerekir.
3. PowerShell betiği: en küçük, ama "güzel bir uygulama" isteğini karşılamaz.

## Bilinen sınır
Exe imzasız; SmartScreen ilk açılışta uyarabilir.
