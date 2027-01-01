# Antilop Cleaner

Windows için küçük bir temizlik uygulaması. Oyun oynayan ve yazılım geliştirenlerin diskinde biriken, silinebilecek dosyaları bulur. Türkçe ve İngilizce.

- **Temizlik:** Geçici dosyaları, tarayıcı, oyun ve paket önbelleklerini, eski kurulumları ve Geri Dönüşüm Kutusu'nu listeler. Neyin silineceğini sen seçersin.
- **Yer kaplayanlar:** Klasörleri büyükten küçüğe sıralar, içine girilir. Buradan hiçbir şey silinmez.
- **Geçmiş:** Ne zaman, neyin silindiğini gösterir.

Exe yaklaşık 260 KB'tır ve kurulum gerektirmez. Windows 10 ve 11'de hazır gelen .NET Framework 4.8'i kullanır. Yönetici izni istemez, internete bağlanmaz.

## Derleme

.NET SDK gerekir (11.0.100 ile denendi).

```powershell
dotnet build src/AntilopCleaner.App -c Release -p:DebugType=none -o dist
```

Çalışması için yalnızca `dist/AntilopCleaner.exe` yeterlidir. Dağıtırken adı `Antilop Cleaner.exe` yapılır. Sürüm numarası `src/AntilopCleaner.App/AntilopCleaner.App.csproj` içindedir.

## Testler

```powershell
dotnet test tests/AntilopCleaner.Tests
```

Testler yalnızca kendi oluşturdukları sahte klasörlerde çalışır. "No test is available" hatası çıkarsa proje yolu çok uzundur; `-o C:\t` gibi kısa bir çıktı klasörü ver.

## Klasörler

| Yer | İçinde ne var |
|---|---|
| `src/AntilopCleaner.Core` | Tarama, silme, ölçüm ve geçmiş. Ayrı bir proje değildir, App içinde derlenir; böylece tek exe çıkar. |
| `src/AntilopCleaner.Core/Rules.cs` | Temizlik satırları. Yeni bir satır buraya eklenir. |
| `src/AntilopCleaner.Core/KnownPlaces.cs` | "Yer kaplayanlar"daki klasör açıklamaları. |
| `src/AntilopCleaner.App` | Arayüz (WPF). Metinler `Texts.cs`, renkler `Theme.cs` içinde. |
| `tests` | Birim testleri. |
| `tools/Probe` | Geliştirme aracı: ekran görüntüsü alır, silmeyi sahte klasörlerde dener. `clean` denemesi Geri Dönüşüm Kutusu'na 1 MB'lık `antilop-test-kurulum.exe` bırakır. |
| `docs` | İlk sürümün tasarım notları. Güncel durum bu dosyadadır. |

## Değiştirirken korunması gereken kurallar

Uygulama insanların dosyalarını siliyor. Bu kuralların çoğunu testler denetler:

1. Tarama hiçbir şey silmez.
2. "Silinebilir" grubuna yalnızca programların yeniden oluşturduğu dosyalar girer. Seçili gelir, kalıcı silinir.
3. Emin olunamayan her şey "Silmeden önce kontrol et" grubuna girer. Seçili gelmez, Geri Dönüşüm Kutusu'na taşınır. Tek istisna kutunun kendisidir, o kalıcı silinir.
4. Son 24 saatte değişen dosyalar listelenmez. Tarih, oluşturma ve değiştirme tarihlerinin yenisidir.
5. Her yol silinmeden hemen önce yeniden denetlenir: kendi kökünün altında mı, arada bağlantı var mı, taramadan sonra değişti mi?
6. Klasörler silinmeden önce yeniden adlandırılır. İçinde açık dosya varsa Windows buna izin vermez ve klasör eksiksiz kalır.
7. Açık uygulamanın önbelleğine dokunulmaz. Uygulama kapatılırken asla zorlanmaz.
8. Tarayıcılarda yalnızca adı belli önbellek klasörleri silinir. Çerezler ve oturumlar hemen yanlarında durur.

## Bilinen sınırlar

- Exe imzasız olduğu için Windows ilk açılışta uyarabilir.
- Windows 10'da ve sabit diskten (HDD) açılan bir sistemde denenmedi.
- "Yer kaplayanlar" yönetici izni isteyen klasörleri ölçemez, bunları ayrıca gösterir. Windows klasöründe bazı dosyalar iki kez sayılır.

## Sırada olabilecekler

- Sürüm numarasını uygulamada göstermek ve yeni sürümü haber vermek
- Sonuç ekranından Geri Dönüşüm Kutusu'nu boşaltmak
- Dijital imza
