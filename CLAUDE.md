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

   **İkinci kez gerçekleşti (2026-09-09), bu kez importer'da değil kamerada.**
   Şekil ön ayarları tek bir dizgede saklanıyor (`camShapeSet1..4`,
   `"Paper|0|100|…|0.5|1|"`) ve hem yazan hem okuyan taraf kültürsüzdü. tr-TR'de
   `Convert.ToDecimal("0.5")` = **5**, `("2.0")` = **20**. Bu değerler dedektörün
   bozulma eşiklerine gidiyor, yani Türkçe arayüzde eşik 10 kat gevşiyordu.
   Fabrika ön ayarlarının **dördünden üçü** etkileniyordu.

   İki şey bu tuzağı görünmez kılmıştı, ikisi de tekrar edebilir:
   - **`MainForm` daha açılışta `Thread.CurrentCulture`'ı arayüz diline
     ayarlıyor** (`MainForm.cs:137`) ve WinForms tek UI ipliğinde çalışıyor —
     yani bu ayar **bütün uygulamayı** kapsıyor. Aynı deseni kuran 13 yer var;
     kamera penceresi onlardan yalnızca biri, özel değil. Sonuç: uygulama
     katmanındaki *her* kültürsüz metin→sayı ayrıştırması, arayüz dili
     İngilizce değilken canlı bir hatadır.
   - **Aynı dizgeyi iki ayrı dosyadaki iki ayrı `ShapeSetLoad` ayrıştırıyor**
     (`ControlCameraFormMisc.cs`, `ControlSetupForm.cs`). Birini düzeltip
     diğerini unutmak kolay.

   **Tarandı (2026-09-09), başka canlı örnek yok.** `Convert.To*` ve `*.Parse`
   çağrılarının tamamı çok satırlı gözden geçirildi. Kalanlar zararsız ve
   sebepleri şöyle: girdisi **sayı** olanlar (fare konumu, piksel boyutu),
   **16'lık taban** olanlar (`Convert.ToInt32(hex, 16)` — renk kodları), düz
   rakamlar (baud "115200", düğme adından gelen "1".."4"), yorum satırındaki ölü
   kod (`ControlLaser.cs:231`) ve vendored `BarcodeLib*` (değişmez #3). WebUI
   köprülerinin hepsi zaten `InvariantCulture` kullanıyor.

   **Bu tarama tekrar edilebilir olsun diye:** aday listesini `Convert.To*` ve
   `*.Parse` üzerinde `-A1` ile üret (kültür argümanı çoğu çağrıda bir SONRAKİ
   satırda — tek satırlık grep yanlış pozitif verir), sonra girdisi metin
   olmayanları ele.

   Ayrıştırma artık `GrblPlotter.Core/StoredNumber.cs`'te ve testli. Düz
   invariant'a geçmek **yetmiyordu**: eski sürümün Türkçe arayüzle kaydettiği
   `"0,5"` invariant'ta *hata atmadan* yine 5 okunur. O yüzden kural "tek ayraç
   varsa o ondalıktır, ikisi birden varsa reddet".

## Motoru forma dışarı taşırken üç tuzak

Dört üreteç (metin, barkod, şekil, görüntü) aynı yöntemle taşındı: metni olduğu
gibi çıkar, kontrol adlarını mekanik olarak değiştir, "kaç kontrol referansı
kaldı" diye ölç. Yöntem işe yarıyor — 792 satırlık şekil üretecinde derleyici
yalnızca iki hata verdi. Ama üç şeyi kaçırıyor, üçü de gerçekten ısırdı:

**1. Golden testler adımları ölçüyor, sıralamayı değil.** Görüntü üretecinin
testleri `resultToolNrArray`'i elle dolduruyordu, dolayısıyla o diziyi *kimin*
doldurduğu hiç ölçülmedi. Boru hattı üç adım (düzeltme → araç haritası → üretim)
ve ortadaki formda kalmıştı; testler yeşil kaldı, ekran kullanıcının elinde
patladı. Karşılığı: **hiçbir ara sonucu elle doldurmayan** bir uçtan uca test
(`Bridge_pipeline_runs_end_to_end`). Yeni bir köprü yazarken aynısını yaz, ve
yazdıktan sonra bir adımı kaldırıp testin gerçekten düştüğünü gör.

**2. Kontrol taraması kod ile yorumu ayırmıyor.** Dört kez, yıllar önce yorum
satırına alınmış ölü referanslar (`nUDReso`, `CbPixelArtShapeUpDown`,
`cbExceptAlpha`, `cbDirthering`) gerçek kontrol sanıldı ve isteğe alan olarak
eklendi. Derleyici "böyle bir kontrol yok" diyerek hepsini yakaladı — yani
zararsız, ama şaşırma.

**3. Arayüz çağrısını yorumlamak sarkan `if` bırakabilir.** Bu tehlikeli olanı,
çünkü **derlenir**:

```csharp
if (!request.Preview)
    // pictureBox1.Image = adjustedImage;   ← gövde yorum oldu
resultImage = new Bitmap(adjustedImage);    ← artık koşullu
```

Bir arayüz çağrısını yorumladıktan sonra tara:

```
awk '/^ *(if|else|for|while|foreach)[ (].*[^{;]$/ {p=$0; getline;
     if ($0 ~ /^ *\/\//) print NR": "p}' <dosya>
```

**Ayrıca:** motorun "çağıran şunu kurmuş olacak" varsayımları tek çağıran varken
görünmüyor. `Colors.ExceptionColor` yalnızca formun görüntü yükleme yolunda
kuruluyordu; motor doğrudan alanlarına yazıyor. İkinci çağıran gelince
`NullReference` oldu. Böyle bir şey bulunca **köprüde yamalama, Core'da düzelt** —
yoksa tuzak bir sonraki çağıran için orada kalır.

## Bilinen açık hata

**`ToolList` sızıntısı — ÜRETİLEMEDİ (2026-09-04).** Buradaki eski not "kalem
genişlikleri import'lar arasında sızıyor, uygulamada hâlâ düzeltilmedi" diyordu.
Düzeltmeye girişmeden önce hata üretilmeye çalışıldı; üremedi.

Ölçülen: sıfırlama olmadan iki farklı dosya arka arkaya import edilince
`ToolList.toolListArray` **1 → 1**, büyümüyor; ikinci dosyanın çıktısı tek başına
import edildiğindekiyle birebir aynı. Denenen koşullar: varsayılan ayarlar,
`importGraphicHatchFillEnable`, `importGroupObjects`, ve `ApplyToolList = false`
(sızıntıyı yapan `ToolList.Add`'in tek çalıştığı hâl).

Anlatılan mekanizma `GraphicGenerateHatchFill.cs:128` — dolgu rengi başına listeye
sentetik kalem ekliyor. O satıra denenen fixture'larla **ulaşılamadı**: ekleme
yalnızca kapalı ve dolgulu yollarda, belirli gruplama seçenekleriyle çalışıyor.

**Sınır: iki SVG denendi, 28 fixture'ın tamamı değil.** "Hata yok" değil, "bu
koşullarda üremiyor". `ToolListLeakTests` bu yüzden duruyor — bir gün üremeye
başlarsa yakalasın. Sızıntıyı gören olursa hangi dosya ve hangi ayarlarla olduğunu
not etmeli; mekanizma o zaman ölçülebilir hale gelir.

`MainFormLoadFile.cs:1607`'deki yorumlu `ToolList.Init()` **açılmamalı**: `Init()`
XML'i yeniden okuyor, yani Hazırlık panelinden yapılan genişlik düzenlemesini —
ki o yalnızca bellekte — her yeniden içe aktarmada silerdi.

Testlerde ise `TestEnv.Reset()` artık `ToolList.Reset()` çağırıyor. Bunun bedeli iki
golden'ın yenilenmesi oldu: `graphic_Hershey_Fonts.svg` ve
`fonts-in-librecad-examples-sheet1.dxf` `PenWidth="1.000"` yerine `PenWidth="1.230"`
üretiyor. 1.230 grafiğin kendi çizgi kalınlığı; 1.000 sızmış araç listesinden
geliyordu — yani eski golden'lar kirli durumu dondurmuştu ve o iki test ara sıra
kırılıyordu. Artık deterministik.

**Akış sırasında `DoEvents` yeniden girişi.** `ProcessMessages` ayrıştırmanın ortasında
mesaj döngüsünü pompalıyor (`GrblConnectionParsing.cs`, artık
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
  canlı video köprüden geçmez. **Jog için gerekçe ÖLÇÜLDÜ ve yanlış çıktı**
  (aşağıya bak); kamera kararı duruyor.

- **Jog köprüden geçebilir — gecikme engel değil.** Bu karar başta ölçümsüz
  verilmişti ("jog gecikmesi güvenlik riski"), tıpkı PixiJS varsayımı gibi.
  Tanı sayfasındaki 200 gidiş-dönüş ölçümü (`WebUI/probe`):

  | | Gecikme | 1000 mm/dk'da yol |
  |---|---|---|
  | ortanca | 0,10 ms | 0,0017 mm |
  | %95 | 0,20 ms | 0,0033 mm |
  | en kötü | 1,70 ms | 0,028 mm |

  En kötü hal 28 mikron. Native olay işleme de aynı mertebede.

  **ASIL RISK BASKA: bırakma olayının hiç gelmemesi.** Native kontrol fare
  yakalaması yapıyor ve imleç dışarı çıksa da `mouseup` alıyor. Sayfada odak
  kaybı, gizlenme ya da imlecin başka pencereye geçmesi o olayı yutabilir — ve
  jog sürerken bu, makinenin durmaması demek.

  Web jog yazılacaksa üç şey birlikte gerekir: sayfada `setPointerCapture`,
  `blur`/`visibilitychange` üzerinde iptal, **ve C# tarafında bir gözcü** —
  sayfa jog'u N ms içinde yenilemezse köprü kendiliğinden iptal gönderir.
  Üçüncüsü şart: ilk ikisi sayfaya güvenir, gözcü güvenmez.
- **2D görünüm native kalıyor — PixiJS'e gerek yok.** Ölçüldü, tahmin edilmedi.
  Yoklama 200 ms (`Grbl.pollInterval`), yani saniyede 5 konum raporu ve her birinde
  `pictureBox1.Invalidate()` → tüm takım yolu yeniden çiziliyor
  (`MainFormInterface.cs:85`). Kulağa kötü geliyor; ölçünce değil:

  | segment | gerçekçi yol (kısa, yerel) | seyrek yol (tuvale yayılmış) |
  |---|---|---|
  | 14.000 (en büyük örnek dosya) | 1,5 ms → %0,7 CPU | 34 ms → %17 CPU |
  | 50.000 (`largeDataAmount` eşiği) | 4,8 ms → %2,4 CPU | 120 ms → %60 CPU |
  | 200.000 (vektörleştirilmiş foto) | 20 ms → %10 CPU | 512 ms → **yetişemiyor** |

  Yani darboğaz oluşturan şey segment sayısı değil, yolun tuvale **yayılması**.
  Tipik iş yükünde GDI+ zaten yeterli; WebGL'in çözeceği bir sorun yok ve 2D
  görünümü köprüden geçirmenin riski karşılığını vermiyor.

  Sınır durum için çözüm de native: takım yolu akış sırasında **değişmiyor**,
  yalnızca imleç oynuyor. Yolu bir kez bitmap'e çizip her raporda blit etmek
  ölçüldü — segment sayısından bağımsız ~1,6 ms. 50.000'in üstünde işe yarıyor,
  altında zaten gereksiz.

  **Ölçümün kapsamadığı:** yalnızca `DrawPath` maliyeti. Gerçek `Paint` bunun
  üstüne cetvel, bilgi kutuları ve arka plan görüntüsü çiziyor. Ayrıca
  `UpdatePathPositions()` her raporda `PathBackground`'ı dönüştürüyor — WCO
  değişmese bile bütün noktaları geziyor, yani arka plan yüklüyse boşa O(n).

- **.NET 9 ertelendi. Ama "AForge engel" iddiası ÖLÇÜLDÜ ve desteklenmedi
  (2026-09-09).** Buradaki eski not "AForge hem en büyük engel hem de kamera için
  zaten değiştirilmesi gereken şey" diyordu. Beş DLL'in referans yüzeyi okundu
  (`ReflectionOnlyLoadFrom` + `GetReferencedAssemblies`):

  | DLL | Bağımlılıkları |
  |---|---|
  | `AForge` | `mscorlib` |
  | `AForge.Math` | `AForge`, `mscorlib`, `System` |
  | `AForge.Imaging` | + `System.Drawing` |
  | `AForge.Video` | `AForge`, `mscorlib`, `System`, `System.Drawing` |
  | `AForge.Video.DirectShow` | + `System.Windows.Forms` |

  Hepsi .NET 9 Windows'ta var (`System.Drawing.Common` + WindowsDesktop). IL'de
  kaldırılmış API izi de yok: `BinaryFormatter`, `GetActiveObject`, `Thread.Abort`,
  `Remoting` geçmiyor. Geçen ikisi engel değil — `SecurityPermission` modern .NET'te
  sessizce yok sayılıyor, `Type.GetTypeFromCLSID` **Windows'ta** destekleniyor.
  Assembly'ler .NET 2.0 (`v2.0.50727`) hedefli; modern yükleyici bunu tip
  yönlendirmesiyle çözüyor, sürüm damgasına bakıp reddetmiyor.

  **Sınır: bu bir bağımlılık yüzeyi ölçümü, çalıştırma denemesi DEĞİL.** Gerçekten
  .NET 9 altında koşup koşmadığı denenmedi — karar vermeden önce denenmeli. Ama
  "AForge yüzünden geçemiyoruz" cümlesi elimizdeki ölçüme dayanmıyor; başka bir engel
  varsa adı konmalı (aday: `packages.config`, WinForms `.resx`, 12 vendored DLL'in
  geri kalanı).

  Yani AForge'u değiştirmenin gerekçesi **.NET 9 değil**: 2013'ten beri sürüm yok
  (2.2.5) ve kamera yakalama tarafı modern cihazlarla sınanmadı. Bu gerçek bir
  gerekçe ama aciliyeti farklı — tanıma katmanı `ShapeDetector` seam'inin arkasında
  ve 7 karakterizasyon testiyle donmuş durumda, yani bekleyebilir.
- **Diller:** yalnız İngilizce + Türkçe. Diğer 12 dilin resx'leri silindi.

## Sınır katmanı

Motor uygulamadan ne alıyorsa kanca üzerinden alıyor. Yenisini eklersen aynı kalıbı izle:

| Kanca | Kuran | Ne yapar |
|---|---|---|
| `ImportSettings.Provider` | `ImportSettingsProvider.Install()` | 307 ayarın anlık görüntüsü |
| `ImportNotifier.Sink` | `Program.cs` | Kullanıcı bildirimi (MessageBox) |
| `AppHost.*` | `Program.cs` + `TestEnv` | Sürüm, yerelleştirme, telemetri, dosya yolları, makine konumu/ekseni, pano, ayar kalıcılığı, çizici günlüğü, yol ters çevirme, akış telemetrisi, GUI değişkenleri |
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

**Ayrıştırma artık `GrblConnection`'ın içinde.** `GrblConnectionParsing.cs`,
`GrblConnectionStreaming.cs` ve `GrblConnectionToolChange.cs` (~2.800 satır)
`GrblConnection` partial'ları; eskiden `ControlSerialForm*` adlarını taşıyorlardı ve
`ControlSerialForm` partial'ıydılar.

Formda kalan: pencere, seri port ve ethernet taşıması, hata kurtarma, Designer kontrolleri.
Form bağlantıyı `Connection` özelliğiyle dışarı açıyor — `MainForm` konum ve akış
olaylarına oradan abone oluyor.

Yoklama zamanlayıcısı da bağlantıda: "her N ms bir `?` gönder" protokol davranışı ve
`System.Timers.Timer`'ın UI bağımlılığı yok. Vuruş işleyicisi hâlâ formda, form
`connection.Tick`'e abone oluyor.

Taşıma tek işlemde ve **derleyici güdümlü** yapıldı: sınıf başlıkları değişti, içerideki
`connection.` önekleri söküldü, sonra derleyicinin verdiği 204 hatanın satır/sütun
konumları kullanılarak formun referansları düzeltildi. Tahminle değil konumla — çünkü
grep'ler bu iş için yeterince kesin değil (bir önceki envanter `IsConnectedToGrbl`'i
kaçırmıştı).

Formun gördüğü 52 üye `private`'tan `internal`'a çıktı. Bu, bir sınıfın içindeyken
görünmeyen bağımlılıkların şimdi yazılı hale gelmesi demek.

Ethernet akışının adı `Connection`'dı; `GrblConnection` ile karıştığı için
`ethernetStream` oldu. Private'tı, dışarıya etkisi yok.

`SerialHarness` artık yansıma kullanmıyor: `GrblConnection` internal ve testler
`InternalsVisibleTo` ile görüyor. Bu ölçülmüş bir kazanç — eskiden bir yeniden
adlandırma koşumu çalışma anında düşürürdü, artık derleyici yakalıyor. Tek kalan yansıma
`Call()`: iletme metotları hâlâ private.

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

### GRBL kod tabloları

Alarm, hata ve ayar kodu tabloları (`ALARM:1` → "Hard limit has been triggered…")
uygulamanın `Resources.resx`'inde `ResXFileRef` olarak duruyordu; motor tabloyu görmek
için uygulamaya bağımlıydı.

Kanca **eklemedik**: kuralı uyguladık — bilgi Core'a aitse tipi taşı. Üç CSV artık
Core'da gömülü kaynak, `GrblCodeTables` okuyor. Hepsi saf ASCII (ölçüldü), o yüzden eski
Windows-1252 okuması ile UTF-8 okuması aynı sonucu veriyor. `serial-status-alarm.txt`
golden'ı alarm metnini birebir içeriyor ve değişmedi — yani içerik gerçekten aynı.

Gömülü kaynak adı `RootNamespace` + klasör + dosya, yani `GrblPlotter.Resources.…`;
`AssemblyName` (`GrblPlotter.Core`) değil. Ad yanlışsa `GrblCodeTables` mevcut kaynakları
listeleyen bir istisna atıyor.

### Seri katman Core'da

`GrblConnection` ve üç partial'ı, `GrblRelated.cs` (GRBL modeli) ve `SerialSettings.cs`
artık `GrblPlotter.Core`'da. Yani seri protokol katmanının sınırı da **derleyiciyle**
zorlanıyor: Core'un csproj'unda `System.Windows.Forms` referansı yok.

Uygulamada kalan: `ControlSerialForm` (pencere, seri port ve ethernet taşıması, hata
kurtarma), `SerialSettingsProvider` ve kancaların kurulumu.

Taşımanın son adımında üç bağ kancaya alındı:

| Bağ | Kanca |
|---|---|
| `Datapath.LogFiles`, `Datapath.MakeAbsolutePath` | `AppHost.LogFolder`, `AppHost.ResolvePath` (zaten vardı) |
| `EventCollector.SetStreaming` | `AppHost.ReportStreamingEvent` |
| `GuiVariables.variable` | `AppHost.GuiVariable` — `#KEY` yerine koymada son çare |

Son engel üç kullanılmayan `using System.Windows.Forms;` satırıydı.

**Ölçüm tuzağı:** tip adına göre arama `ControlSerialForm` ve `Settings`'i engel diye
gösteriyordu; ikisi de yanlış pozitif — biri yalnızca yorumlarda, diğeri `Grbl.Settings`
üyesi. Ayrıca `Datapath`'ı `head -4` ile bakınca `MakeAbsolutePath` kullanımı gözden
kaçmıştı. Derleyici ikisini de kaçırmıyor.
