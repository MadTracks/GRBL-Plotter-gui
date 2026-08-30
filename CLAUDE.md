# GRBL-Plotter — çalışma kuralları

Bu depo `svenhb/GRBL-Plotter`'ın hard fork'u. Upstream ile birleştirme kaygısı yok.
Hedef: import motorunu UI'dan ayırmak, sonra UI'ı kademeli modernleştirmek.

## Derleme ve test

**Her zaman `.\build.ps1` kullan.** `dotnet test`i doğrudan çağırma.

Sebep: ana proje eski tarz csproj (packages.config, WinForms .resx) ve yalnızca Visual
Studio'nun full MSBuild'i ile derleniyor. SDK tarzı test projesi ise `dotnet` istiyor.
Bu makinedeki VS'de .NET SDK bileşeni kurulu değil. `build.ps1` sırayı garanti eder;
atlarsan testler bayat bir binary'ye karşı koşar.

- `.\build.ps1` — Core + ana proje + 117 test (~2 dk)
- `.\build.ps1 -SkipTests` — yalnız derleme
- `.\build.ps1 -UpdateGolden` — golden dosyaları yeniden üret

Test projesi bilerek `.sln`'e **eklenmedi**; eklenirse sln derlemesi kırılır.

## Değişmezler

Bunlar tercih değil, kırılırsa iş geri alınır:

1. **Golden testler yeşil kalmalı.** `GRBL-Plotter.Tests/golden/` altındaki 28 dosya
   bugünkü davranışı donduruyor — *doğru* davranışı değil. Bir golden değiştiyse ya
   davranışı bozdun ya da bilinçli olarak değiştirdin; ikisini ayırt etmeden commit'leme.

2. **`GrblPlotter.Core/` motor katmanıdır — ayrı proje, sınırı DERLEYİCİ zorluyor.**
   Core'un csproj'unda `System.Windows.Forms` referansı **yok**. Motora UI sızdırmaya
   çalışırsan derleme kırılır; artık yazılı bir kurala güvenmiyoruz.

   Yine de dikkat: Core `InternalsVisibleTo("GRBL-Plotter")` veriyor, yani uygulama
   Core'un internal tiplerini görebiliyor. Kesilen yön **Core → uygulama**; ters yön
   38 tipin erişilebilirliğini değiştirmemek için açık bırakıldı.

   Motorun uygulamadan ihtiyaç duyduğu her şey kanca üzerinden gelir (aşağıdaki tablo).
   Yeni bir şey gerekiyorsa önce sor: bu gerçekten uygulamadan mı gelmeli, yoksa
   bilgi Core'a mı ait? İkincisi ise tipi taşı, kanca ekleme.

3. **Vendored koda dokunma:** `GrblPlotter.Core/Vectorize/CsPotrace.cs`,
   `GCodeCreation/CreateFromForm/BarcodeLib*.cs`, `DLLs/` altındaki her şey.
   (CsPotrace `unsafe` blok kullanıyor — Core'da `AllowUnsafeBlocks` açık.)

4. **Sayı ayrıştırmasında her zaman `CultureInfo.InvariantCulture`.**
   Türkçe arayüzde nokta binlik ayracı sayılıyor. Bu hata bir kez gerçekleşti:
   drill dosyasında `T1C0.0394` çapı 394 inç okundu, 1 mm'lik delik 10 metre oldu.
   `CultureInvarianceTests` bunu yakalar — yeni importer eklersen o testi de besle.

## Bilinen açık hata

**`ToolList` sızıntısı.** Kalem genişlikleri statik `ToolList.toolListArray`'den geliyor
ve import'lar arasında sıfırlanmıyor; `MainFormLoadFile.cs`'te `ToolList.Init()` çağrısı
yorum satırında. Aynı süreçte A sonra B dosyasını import etmek B'ye yanlış kalem
genişliği verebiliyor. **Uygulamada hâlâ düzeltilmedi.**

Testlerde ise `TestEnv.Reset()` artık `ToolList.Reset()` çağırıyor. Bunun bedeli iki
golden'ın yenilenmesi oldu: `graphic_Hershey_Fonts.svg` ve
`fonts-in-librecad-examples-sheet1.dxf` `PenWidth="1.000"` yerine `PenWidth="1.230"`
üretiyor. 1.230 grafiğin kendi çizgi kalınlığı; 1.000 sızmış araç listesinden
geliyordu — yani eski golden'lar kirli durumu dondurmuştu ve o iki test ara sıra
kırılıyordu. Artık deterministik.

**Akış sırasında `DoEvents` yeniden girişi.** `ProcessMessages` ayrıştırmanın ortasında
mesaj döngüsünü pompalıyor (`ControlSerialFormInterface.cs`, artık
`connection.YieldToHost()`), yani kendi içine yeniden girebiliyor ve `sendBuffer`
durumunu uçuş sırasında değiştirebiliyor. Silmek doğru olabilir ama akış zamanlamasını
değiştirir; golden'lar zamanlamayı **kapsamıyor** ve makine metal kesiyor. Donanımla
doğrulanması gereken ayrı bir karar, o yüzden kancaya alınıp korundu.

## Feed / speed değerleri nereden geliyor

Üç katman, sonuncusu öncekini eziyor. `MyControl`'ü veriye çevirirken bu **sıra**
korunmalı:

| # | Nerede | Kaynak |
|---|---|---|
| 1 | `Gcode.Setup()` — `Graphic2GCodeRelated.cs:568` | `GcodeDefaults.FeedXY` (ayarlar) |
| 2 | `MyControl.OverideGcodeSetup()` — `:613` | Seçili cihaz profili |
| 3 | `Gcode.GetValuesFromToolList()` — `:1626` | Araç listesinin cihaz-başına değerleri |

Yani `MyControl` üç kaynaktan yalnızca biri ve en kolay ezileni. Araç listesi
kullanıldığında baskın kaynak 3. katman — ve `ToolList` statiği sızıntılı, yani
o katman import'lar arasında kirlenebiliyor.

`DeviceProfileTests` 2. katmanı değiştirip 3. katmanın ezdiğini gösteriyor;
matrisi değer düzeyinde anlamlı kılmak için `ToolList` girdileri de cihaz başına
farklı doldurulmalı.

## Mimari kararlar

- **UI yönü:** WPF'e tam geçiş **yok**. WinForms kabuğu kalıyor, paneller tek tek
  WebView2/React adalarıyla değiştirilecek. Kamera, jog ve streaming native kalacak —
  canlı video köprüden geçmez, jog gecikmesi güvenlik riski.
- **.NET 9 ertelendi.** Faz 3'te AForge değişimiyle birlikte yeniden değerlendirilecek;
  AForge hem en büyük engel hem de kamera için zaten değiştirilmesi gereken şey.
- **Diller:** yalnız İngilizce + Türkçe. Diğer 12 dilin resx'leri silindi.

## Sınır katmanı

Motor uygulamadan ne alıyorsa kanca üzerinden alıyor. Yenisini eklersen aynı kalıbı izle:

| Kanca | Kuran | Ne yapar |
|---|---|---|
| `ImportSettings.Provider` | `ImportSettingsProvider.Install()` | 307 ayarın anlık görüntüsü |
| `ImportNotifier.Sink` | `Program.cs` | Kullanıcı bildirimi (MessageBox) |
| `ImportHost.*` | `Program.cs` + `TestEnv` | Sürüm, yerelleştirme, telemetri, dosya yolları, makine konumu/ekseni, pano, ayar kalıcılığı, çizici günlüğü, yol ters çevirme |
| `DeviceProfile.SelectionChangedByName` | `Program.cs` | Cihaz sekmesi senkronu (GUI olayı) |
| `DeviceProfile.BeforeApplyDeviceOptions` | `Program.cs` + `TestEnv` | Çok dosyalı yükleme durumunu sıfırlar |
| `GcodeDefaultsApplied` | — | Motor yazar, GUI raporu okur |

Kancalar `Program.cs`'te açılışta kurulur, `TestEnv.Reset()` testler için kurar.
`ImportSettings.Refresh()` her importer'ın giriş noktasında çağrılır — `Graphic.Init`'te
**değil**: `ConvertSVG` `Init`'ten önce ayar okuyor ve bayat görüntü SVG'yi 25.4 kat
küçültüyor.

### Seri bağlantı kancaları

`GrblConnection` protokol durumunun ve dış dünyaya kanalın yeni evi. Statik **değil**:
`ControlSerialForm` iki kez yükleniyor (COM1/COM2) ve statik durum iki portu karıştırırdı.

| Kanca | Ne yapar |
|---|---|
| `Log` | Kullanıcıya gösterilen satır |
| `IsOpen` | Bağlantı açık mı — seri mi ethernet mi, formun bilgisi |
| `SendText` / `SendBytes` | Gönderir. Seri/ethernet seçimi, IO hatasında bağlantı kesme ve pencere kurtarma formda kalır |
| `YieldToHost` | Akış sırasında arayüze denetim bırakır — uygulamada `Application.DoEvents()` |
| `RequestAttention` | Pencereyi öne getirir |
| `ClearLog` | Log kutusunu boşaltır |
| `SettingsReadStarted` | "Ayarları kontrol et" düğmesini kilitler |
| `Peer2` / `Peer3` | Komşu bağlantı: açık mı, iş alabilir mi, şunu gönder |
| `StateChanged` | Bağlandı/koptu, akış başladı/durdu — kullanıcının neye dokunabileceğini tazeler |
| `MachineStateChanged` | Konum ve durum raporu göstergesini tazeler |

Kancalar `ControlSerialForm` yapıcısında bağlanır. Bağlanmamış varsayılanlar bugünkü
test davranışını korur — port kapalıyken gönderme zaten başarısız dönüyordu.

`ControlSerialFormInterface/Streaming/ToolChange.cs` (~2.800 satır) artık hiçbir Designer
kontrolüne ve hiçbir WinForms API'sine dokunmuyor — bu ölçüldü, tahmin değil. Dolaylı UI
de kalmadı: `UpdateControls` (~15 kontrol) ve `RenderMachineState` (9 etiket) kancaya
alındı.

Hâlâ formda duran beş metodu çağırıyor: `ExternalCOMReady`, `GetTimeStampString`,
`LogError`, `SendResetEvent`, `ListAccessoryStateRunTime`. Hiçbiri UI'a dokunmuyor ve
hiçbiri artık ayar da okumuyor; beşi de ayrıştırmayla birlikte taşınabilir durumda.

**Dolanma iki yönlü.** Ayrıştırma dosyalarında tanımlı 23 alanı form kullanıyor
(akış durumu, tamponlar, `mParserState`, `posMachine`, kronometreler). Bu yüzden
alanları önce `GrblConnection`'a taşıyıp ayrıştırmayı `connection.X` yapmak yanlış
sıra olurdu: kod oraya taşınınca aynı önekleri sökmek gerekirdi. Doğru sıra kodu
taşımak ve derleyicinin eksikleri saymasına izin vermek.

Ayrıştırmanın kullandığı form alanlarının hepsi `GrblConnection`a taşındı - geri
sayımlar, loglama anahtarları, feed/spindle ezme, eksen sayısı, Marlin bayrakları,
satır sonları ve yoklama zamanlayıcısı. Geriye `Logger` (NLog statiği) ve `connection`ın
kendisi kaldı.

Zamanlayıcı `GrblConnection`da çünkü "her N ms bir `?` gönder" protokol davranışı;
`System.Timers.Timer`'ın UI bağımlılığı yok. Vuruş işleyicisi hâlâ formda, o yüzden form
`connection.Tick`'e abone oluyor ve `Dispose` bağlantıya devredildi. Ayrıştırma yalnızca
`PollInterval` okuyor - geri sayımların kaç vuruş süreceğini ondan hesaplıyor.

**Dikkat: iki ayrı `axisCount` var.** Biri formundu (artık `connection.AxisCount`),
diğeri statik `Grbl.axisCount`. Adları aynı olduğu için nitelikli erişim
(`Grbl.axisCount`) kelime sınırına dayalı bir yeniden adlandırmada sessizce bozulur -
bir kez bozuldu, derleyici yakaladı. Yeniden adlandırmadan sonra `.connection.`
araması bu sınıf hatayı ortaya çıkarıyor.

`GrblConnection.Peer2` / `Peer3` komşu bağlantıyı üç soruya indirgiyor: açık mısın,
iş alabilir misin, şunu gönder. İkinci GRBL bir
`ControlSerialForm`, üçüncü port bir `SimpleSerialForm` — iki ayrı API, tek kavram.
`useSerial2/3` ve `serial2/3Busy` bayrakları da komşu durumu olduğu için oraya taşındı.
Tutamaçlar formda kalıyor; kanca `Set2ndSerial` / `Set3rdSerial` içinde bağlanıyor —
çalışma anında `null` ile çıkış da oradan geçiyor.

### Seri ayar erişimi

`SerialSettings.Current` seri katmanın okuduğu 20 ayarı taşıyor; `SerialSettingsProvider`
uygulama tarafında `Properties.Settings`'e bağlıyor — `ImportSettingsProvider` ile aynı rol.

**`ImportSettings`'ten farkı: anlık görüntü yok, okuma canlı.** Bir import sınırlı bir
işlem, ortasında ayarın donması gerekiyor. Bir bağlantı ise saatlerce açık kalıyor ve
kullanıcı araç değiştirme betiğini ya da tampon boyutunu çalışma sırasında
değiştirebiliyor; bayat görüntü burada hatanın ta kendisi olurdu. `SerialSettingsTests`
iki iddiayı da sınıyor — sağlayıcı gerçekten bağlı mı, okuma canlı mı.

Son iş sıfır noktasının yazılması (`grblLastOffset*` + `Save()`) `SaveLastOffset`
kancasına alındı; yuvarlama da oraya geçti, çünkü değerin nasıl saklandığı saklayanın işi.

Aksesuar çalışma süreleri (`grblRunTime*`) ayarlara **metinle** indeksleniyordu
(`Settings.Default["grblRunTimeSpindle"]`). Ad eşlemesi sağlayıcıya taşındı, motor
tarafında `AccessoryTimer` enum'u kaldı — ayarın adı uygulamanın bilgisi.

Loglama anahtarları (`LogReceive`, `LogTransmit` …) `RefreshLogging()` ile ayarlardan
hesaplanıp **önbelleğe alınıyor**, canlı okunmuyor: sıcak yolda her alınan satırın
`Logger.Trace` çağrısını koruyorlar, canlı okuma satır başına bir ayar araması demek
olurdu. Eskiden `static`'lerdi, artık bağlantı başına — yani bir portta "logu temizle"ye
basmak diğer portun bayraklarını da tazelemiyor. Fark yalnızca tanılama ayrıntı düzeyinde
ve statik durum iki portu karıştırdığı için zaten istenmiyordu.
