# AntilopCleaner uygulama planı

> İlk sürümün notudur. Güncel durum için README.md dosyasına bak.

**Spec:** ../specs/2027-01-01-temizlik-uygulamasi-design.md
**Mimari:** AntilopCleaner.Core (tarama, kurallar, silme), AntilopCleaner.App (WPF arayüz), AntilopCleaner.Tests (xunit). .NET 10 (LTS).

1. Core: `Rules.All`, `Scanner.Scan`, `Cleaner.Clean`; testler yalnızca sahte klasörlerde çalışır.
2. App: tara, seç, onayla, temizle, sonuç akışı.
3. Gerçek bilgisayarda yalnızca tarama ve ekran görüntüsü; ardından tek dosya exe.

**Özellikle test edilecekler**
- Eski tarihli ama yeni çıkarılmış dosyalar (oluşturulma tarihi de sayılır).
- Temp içindeki proje dosyaları Güvenli gruba girmez.
- Bağlantının gösterdiği klasör silinmez.
- Taramadan sonra değişen veya açık olan klasör silinmez.
- Tarayıcı/Steam oturum dosyaları hiç listelenmez.
