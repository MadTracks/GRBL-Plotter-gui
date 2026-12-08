/*  Motorun barindiran uygulamadan ihtiyac duydugu servisler.
 *
 *  Adi eskiden ImportHost'tu. Icerigi - surum, yerellestirme, telemetri, klasorler -
 *  hicbir zaman import'a ozgu degildi; seri katman da kullanmaya baslayinca ad yalan
 *  soylemeye basladi.
 *
 *  ImportSettings (ayarlar) ve ImportNotifier (bildirim) ile ayni kalibi izler:
 *  Core sadece bir kanca tanimlar, uygulama acilista doldurur. Aradaki fark,
 *  bunlarin tek tek ayri sinif olmayi hak etmeyecek kadar kucuk olmasi - hepsi
 *  birlikte 12 cagri yeri.
 *
 *  Bu bir "cop torbasi" degil: yuzey bilerek dar tutuluyor. Buraya yeni bir uye
 *  eklemeden once sor - motorun gercekten uygulamadan mi almasi gerekiyor, yoksa
 *  o bilgi Core'a mi ait? Ikincisi ise tipi tasi, kanca ekleme.
 *
 *  Varsayilanlar zararsiz: kanca kurulmazsa motor calisir ama surum bos doner,
 *  yerellestirme anahtari oldugu gibi kalir, hata bildirimi yutulur. Testler
 *  TestEnv.Reset() icinde kendi kancalarini kuruyor.
 */

using GrblPlotter.Helper;   // Dimensions
using System;
using System.Collections.Generic;

namespace GrblPlotter
{
    public static class AppHost
    {
        /// <summary>G-code basligina yazilan uygulama surumu.</summary>
        public static Func<string> Version { get; set; } = () => "";

        /// <summary>Yerellestirme anahtarini metne cevirir.</summary>
        public static Func<string, string> Localize { get; set; } = key => key;

        /// <summary>Yutulan istisnalari raporlar (telemetri).</summary>
        public static Action<string> ReportException { get; set; } = _ => { };

        /// <summary>
        /// Akis kilometre taslarini raporlar (telemetri): baslama, duraklama, hata, bitis.
        /// EventCollector uygulama capinda bir gecmis tutuyor - import ve donusumler de
        /// ayni yere yaziyor - o yuzden kanca, tasima degil.
        /// </summary>
        public static Action<string> ReportStreamingEvent { get; set; } = _ => { };

        /// <summary>
        /// Kullanicinin GUI'da tanimladigi degisken. Arac degistirme betigindeki #KEY
        /// yerine koymada son care olarak bakiliyor; yoksa null.
        /// </summary>
        public static Func<string, double?> GuiVariable { get; set; } = _ => null;

        /// <summary>data klasoru - PDN import'u ara goruntuleri buraya yaziyor.</summary>
        public static Func<string> DataFolder { get; set; } = () => "";

        /// <summary>logfiles klasoru - ayiklama goruntuleri buraya yaziliyor.</summary>
        public static Func<string> LogFolder { get; set; } = () => "";

        /// <summary>
        /// Makinenin guncel is konumu. Yol siralamasi (sort==6) baslangic noktasi
        /// olarak bunu kullaniyor - motorun seri porta bagli olmasi gerekmesin diye kanca.
        /// </summary>
        public static Func<System.Windows.Point> MachinePositionXY { get; set; } = () => new System.Windows.Point(0, 0);

        /// <summary>Makinede A ekseni var mi - koordinat metnine A eklenip eklenmeyecegini belirler.</summary>
        public static Func<bool> MachineHasAxisA { get; set; } = () => false;

        /// <summary>
        /// URL'den indirilen SVG icerigini panoya koyar.
        ///
        /// SUPHELI: GCodeFromSvg bir SVG'yi http'den indirdikten sonra bunu cagiriyor,
        /// yani kullanicinin panosunu haber vermeden eziyor. Import ile ilgisi yok ve
        /// geri okuyan da yok - kazara kalmis gibi duruyor. Davranisi degistirmemek
        /// icin kanca yapildi; kaldirilmasi ayri bir karar.
        /// </summary>
        public static Action<byte[]> PublishSvgToClipboard { get; set; } = _ => { };

        /// <summary>
        /// Cizicinin ayiklama gunlugunu yapilandirir. Motor ayni ayarlardan turetip
        /// aktariyordu (VisuGCode.logEnable/logDetailed/logCoordinates); artik kanca.
        /// </summary>
        public static Action<bool, bool, bool> ConfigureVisualizerLogging { get; set; } = (a, b, c) => { };

        /// <summary>
        /// Import edilen grafigin olculerini ciziciye bildirir (eskiden motor
        /// dogrudan VisuGCode.xyzSize'a yaziyordu).
        /// </summary>
        /// Dimensions su an internal oldugu icin bu kanca da internal. Core ayri bir
        /// assembly olunca ya Dimensions public yapilmali ya da InternalsVisibleTo gerekir.
        internal static Action<Dimensions> ReportDimension { get; set; } = _ => { };

        /// <summary>
        /// Motorun anlik goruntude degistirdigi ayarlari uygulama ayarlarina yazip
        /// kalici kilar. ToolChanger.ReadXML bunu cagiriyor - eskiden dogrudan
        /// Properties.Settings.Default.Save() diyordu.
        /// </summary>
        public static Action PersistSettings { get; set; } = () => { };

        /// <summary>
        /// Yuklu G-code'da yollari ters cevirmek guvenli mi. XmlMarker mesafeye gore
        /// siralarken soruyordu; cevabi cizici biliyor (G2/G3, G91 ve tanjansiyel
        /// eksen varsa ters cevrilemez).
        /// </summary>
        public static Func<bool> CanReversePaths { get; set; } = () => true;

        /// <summary>
        /// Yuklu G-code yay komutu (G2/G3) iceriyor mu. Goruntu ureteci "2D gorunumden
        /// tarama yolu al" kipinde sorguluyor; yolun cozumlemesi uygulamada (VisuGCode).
        /// </summary>
        public static Func<bool> LoadedCodeHasArcs { get; set; } = () => false;

        /// <summary>
        /// Yuklu G-code yolunun noktalarini verilen adimla doldurur. Yine VisuGCode
        /// uygulamada oldugu icin kanca; false donerse yol alinamamis demektir.
        /// </summary>
        internal static Func<List<ImgPoint>, float, bool> LoadedCodePath { get; set; } = (points, step) => false;

        /// <summary>data\fonts klasoru - Hershey ve LFF font dosyalari.</summary>
        public static Func<string> FontsFolder { get; set; } = () => "";

        /// <summary>data\tools klasoru - arac listesi ve arac degistirici XML'leri.</summary>
        public static Func<string> ToolsFolder { get; set; } = () => "";

        /// <summary>data\schemas klasoru - operator is semalari.</summary>
        public static Func<string> SchemasFolder { get; set; } = () => "";

        /// <summary>data\palettes klasoru - renk paletleri.</summary>
        public static Func<string> ColorPaletteFolder { get; set; } = () => "";

        /// <summary>Goreli dosya yolunu mutlak hale getirir (SVG add-on dosyalari).</summary>
        public static Func<string, string> ResolvePath { get; set; } = path => path;
    }
}
