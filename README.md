# Antilop Cleaner

[Windows x64 için son sürümü indir](https://github.com/goktuggunce/antilop-cleaner/releases/latest)

Windows için küçük bir temizlik uygulaması. Oyun oynayan ve yazılım geliştirenlerin diskinde biriken, silinebilecek dosyaları bulur. Türkçe ve İngilizce.

- **Temizlik:** Geçici dosyaları, tarayıcı, oyun ve paket önbelleklerini, eski kurulumları ve Geri Dönüşüm Kutusu'nu listeler. Neyin silineceğini sen seçersin.
- **Yer kaplayanlar:** Klasörleri büyükten küçüğe sıralar, içine girilir. Buradan hiçbir şey silinmez.
- **Geçmiş:** Ne zaman, neyin silindiğini gösterir.

Kurulum sihirbazı uygulamayı yalnızca geçerli kullanıcı için kurar. Son adımda masaüstü kısayolu oluşturmayı ve uygulamayı açmayı seçebilirsin. Sol alttaki Ayarlar bölümünden dili ve temayı değiştirebilir, onay vererek uygulamayı kaldırabilirsin. Kaldırma işlemi yerel ayarları ve temizlik geçmişini de siler. Taşınabilir EXE ayrıca çalıştırılabilir. Windows 10 ve 11'de hazır gelen .NET Framework 4.8'i kullanır. Yönetici izni istemez. Sürüm denetimi ve güncelleme için GitHub’a bağlanır.

## Güncellemeler

v1.9.2 ve sonraki sürümler açılışta GitHub üzerinden son kararlı sürümü denetler. GitHub hesabı, GitHub CLI veya erişim anahtarı gerekmez. Ağ sorunu olursa temizlik araçları çalışmaya devam eder. Ayarlar bölümünden denetlemeyi tekrarlayabilirsin.

**İlk geçiş** için v1.9.0 veya v1.9.1 kullanıyorsan [son sürümün](https://github.com/goktuggunce/antilop-cleaner/releases/latest) kurulum dosyasını indirip mevcut kurulumun üzerine çalıştırabilirsin. v1.9.1’in uygulama içi güncelleyicisi GitHub CLI oturumu ve Windows’un güvendiği Antilop Games sertifikasını gerektirir. Elle kurulumda yalnızca `.exe` dosyası gerekir.

**Güncelle** düğmesi kurulum paketini ve imza dosyasını indirir. Uygulama boyutu, SHA-256 özetini, imzalama sertifikasının parmak izini, paket imzasını, ürün adını ve sürümünü doğrular. Ardından uygulama kapanır ve kurulum sihirbazı açılır. **Daha sonra** bildirimi bu oturum için gizler.

### Sürüm yayımlama

1. Projedeki üç parçalı sürüm numarasını artır. Örneğin `1.9.3`.
2. Aşağıdaki imzalama betiğiyle paketi oluştur.
3. Aynı etikete sahip kararlı bir GitHub Release yayımla. Örneğin `v1.9.3` için `dist/Antilop-Cleaner-Setup-v1.9.3.exe` ve `dist/Antilop-Cleaner-Setup-v1.9.3.exe.sig` dosyalarını birlikte yükle. İmza eksikse uygulama güncellemeyi kurmaz.

Güncelleyici mevcut Antilop Games sertifikasına bağlıdır. Sertifika değişecekse yeni sertifikayı tanıyan geçiş sürümünü eski sertifika ile imzalayarak önceden yayımla.

## Lisans

[MIT](LICENSE) © 2027 Antilop Games


## Derleme

.NET SDK gerekir (11.0.100 ile denendi).

```powershell
dotnet build src/AntilopCleaner.App -c Release -p:DebugType=none -o dist
```

Çalışması için yalnızca `dist/AntilopCleaner.exe` yeterlidir. Dağıtırken adı `Antilop Cleaner.exe` yapılır. Sürüm numarası `src/AntilopCleaner.App/AntilopCleaner.App.csproj` içindedir.

## Kurulum paketi

Yukarıdaki Release derlemesinden sonra Inno Setup 6 ile çalıştır:

```powershell
& "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe" installer/Antilop.iss
```

Çıktı `dist/Antilop Cleaner Setup.exe` dosyasıdır. Sessiz kurulumda masaüstü kısayolu varsayılan olarak oluşturulur. İstemiyorsan `/DESKTOP=0` parametresini ekle. Kurulum paketi Windows Ayarları’na kaldırma kaydı ekler.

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

- Kişisel imzalı kurulum paketi Antilop Games adına oluşturulan kişisel sertifikayla imzalandı. Diğer bilgisayarlarda Windows güvenlik uyarısı çıkabilir.
- Windows 10'da ve sabit diskten (HDD) açılan bir sistemde denenmedi.
- "Yer kaplayanlar" yönetici izni isteyen klasörleri ölçemez, bunları ayrıca gösterir. Windows klasöründe bazı dosyalar iki kez sayılır.

## Sırada olabilecekler

- Genel güven zincirine sahip bir kod imzalama sertifikasına geçmek

## Kişisel imzalı sürüm

Windows SDK, Inno Setup 6 ve geçerli kullanıcıya ait Antilop Games kod imzalama sertifikası gerekir. PowerShell’de proje kökünden `./installer/Sign-Release.ps1 -Thumbprint SERTIFIKA_PARMAK_IZI` çalıştırılır. Betik uygulamayı derler, uygulamayı ve kurulum paketini SHA-256 ile imzalar, DigiCert zaman damgası ekler ve imzaları doğrular. Özel anahtar Windows sertifika deposunda kalır. Kişisel sertifika diğer bilgisayarlarda kendiliğinden güvenilir değildir.
