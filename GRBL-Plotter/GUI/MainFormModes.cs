/*  Ana pencerenin calisma kipleri - Yon C'nin "iki mod" fikri.
 *
 *  SORUN: bugun her sey ayni anda ekranda. Dosya hazirlarken jog kollari, akis
 *  kontrolu ve override'lar duruyor; is calisirken arac listesi ve cihaz profili
 *  sekmeleri duruyor. Kullanicinin o an ilgilenmedigi seyler yer kapliyor ve
 *  hangisine dokunmasi gerektigini gizliyor.
 *
 *  COZUM: Designer'a DOKUNMADAN, calisma aninda panelleri gosterip gizlemek.
 *  Yerlesimi yeniden cizmiyoruz - o, 4.965 satirlik Designer dosyasini elden
 *  gecirmek demek olurdu ve tek bir kip dugmesi icin orantisiz bir risk.
 *
 *  VARSAYILAN "Tumu" - yani BUGUNKU davranis. Kipler tercih; kimse bir seyini
 *  kaybetmiyor, ve secim ayarda saklandigi icin her acilista sifirlanmiyor.
 *
 *  DIKKAT - GIZLEMEK HER YERDE AYNI SEY DEGIL. Panellerin boyutlamasi farkli
 *  (olculdu, MainForm.resx'teki LayoutSettings):
 *
 *    tLPLinks              satirlar Absolute 160/245/115/100 -> kontrol gizlenince
 *                          satir DURUYOR, 160 px'lik bos delik kaliyor
 *    tLPRechtsUntenRechts  satirlar AutoSize -> temiz cokuyor
 *    tLPRechtsOben         ucdro AutoSize sutunda -> temiz cokuyor
 *
 *  Bu yuzden sol taraf icin ayrica satir yuksekligi sifirlaniyor ve ilk
 *  yukseklikler acilista saklaniyor. Yalnizca Visible ile birakilsa arayuz
 *  "bozuk" gorunurdu.
 *
 *  ARAC LISTESI BANDINA (tLPRechtsOben) DOKUNMAK ISTEYENE UYARI - bu, yeni ust
 *  bant DEGIL, onun altindaki eski serit. Oradaki gorunurlugu ZATEN baska kod
 *  suruyor. TC_RouterPlotterLaser_SelectedIndexChanged (MainFormUserControls.cs)
 *  cihaz sekmesi her degistiginde ucToolList.Visible = true ve
 *  GbCustomButtons.Visible = false yapiyor. Kip mantigi o iki kontrole dokunsa,
 *  kullanici sekme degistirdigi anda sessizce ezilirdi - once o isleyiciyle
 *  anlasmak gerekiyor.
 */

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace GrblPlotter
{
    public partial class MainForm : Form
    {
        /// <summary>Ana pencerenin gosterim kipi.</summary>
        private enum UiMode
        {
            /// <summary>Bugunku davranis: her sey gorunur.</summary>
            All = 0,
            /// <summary>Dosya hazirlama: makineyi surme kontrolleri gizli.</summary>
            Prepare = 1,
            /// <summary>Is calistirma: hazirlik ve profil kontrolleri gizli.</summary>
            Run = 2
        }

        /// <summary>
        /// lastLoadSource / lastLoadFile alanlarinin baslangic metni (MainForm.cs).
        /// Dosya adi degil, "henuz bir sey yok" anlamina geliyor.
        /// </summary>
        private const string NothingLoaded = "Nothing loaded";

        private UiMode uiMode = UiMode.All;

        /* Ust bant artik bir WebView2 adasi (WebUI/main/topbar.html). Eskiden
         * ToolStrip'ti; mockup'in segment anahtarini ve durum noktasini WinForms'ta
         * elle cizmek gerekiyordu ve stil ikinci bir kaynaktan gelirdi. */
        private WebUI.WebPanel topBar;
        private WebUI.TopBarBridge topBarBridge;
        private readonly Dictionary<int, float> tLPLinksRowHeights = new Dictionary<int, float>();

        /* tLPLinks satir indeksleri - MainForm.resx'teki LayoutSettings ile ayni.
         * Degistirilirse burasi da degismeli; sabit sayi yerine ad kullanmak
         * yanlis satiri sifirlama hatasini gorunur kiliyor. */
        private const int RowStreaming = 0;
        private const int RowOverrides = 1;
        private const int RowFlowControl = 2;
        private const int RowSetOffset = 3;

        /// <summary>
        /// Ust bandi kurar ve saklanan kipi uygular. MainForm_Load'dan cagriliyor.
        /// </summary>
        private void InstallModeSwitch()
        {
            foreach (KeyValuePair<int, float> row in new Dictionary<int, float> {
                { RowStreaming, 0 }, { RowOverrides, 0 }, { RowFlowControl, 0 }, { RowSetOffset, 0 } })
            {
                tLPLinksRowHeights[row.Key] = tLPLinks.RowStyles[row.Key].Height;
            }

            toolBandHeight = tLPRechts.RowStyles[0].Height;
            promoBackground = pictureBox1.BackgroundImage;

            topBarBridge = new WebUI.TopBarBridge();
            topBarBridge.ModeChanged += (s, mode) => ApplyMode(ParseMode(mode));

            /* Cihaz secimi: yalnizca SelectedIndex'i degistiriyoruz ve mevcut
             * isleyici (TC_RouterPlotterLaser_SelectedIndexChanged) geri kalan
             * her seyi yapiyor - arac listesi gorunumu, ikinci sekme kontrolunun
             * senkronu, panel genislikleri. Ust bant bir UZAKTAN KUMANDA;
             * cihaz mantiginin ikinci bir kopyasi yok. */
            topBarBridge.DeviceChanged += (s, index) =>
            {
                if (index >= 0 && index < tC_RouterPlotterLaser.TabCount)
                    tC_RouterPlotterLaser.SelectedIndex = index;
                RefreshTopBar();
            };

            topBar = new WebUI.WebPanel("main/topbar.html")
            {
                Dock = DockStyle.Top,
                Height = 56
            };
            topBarBridge.StateChanged += (s, payload) => topBar.Post(payload);
            topBar.MessageReceived += (s, json) =>
            {
                string reply = topBarBridge.Handle(json);
                if (reply != null) topBar.Post(reply);
            };
            /* WebView2 Runtime yoksa bant bos kalir. Uygulamanin geri kalani
             * calismaya devam etmeli - kip anahtari bir kolaylik, zorunluluk degil.
             * Bandi tamamen kaldiriyoruz ki 56 px'lik bos beyaz serit kalmasin. */
            topBar.RuntimeMissing += (s, err) =>
            {
                Logger.Warn(err, "Ust bant yuklenemedi - WebView2 Runtime yok");
                topBar.Visible = false;
            };

            Controls.Add(topBar);
            /* Dock sirasi: WinForms koleksiyonun SONUNDAN basa dogru uyguluyor,
             * yani koleksiyonun sonundaki kontrol ust kenari alir. topBar en sona
             * eklendi, yani menunun ustune otururdu - menuyu sona alarak duzeltiyoruz.
             * TEK cagri yetiyor; birden fazla SendToBack birbirini geri alir. */
            menuStrip1.SendToBack();

            InstallPrepareDocks();
            InstallRunDock();

            ApplyMode((UiMode)Properties.Settings.Default.guiMainMode);

            /* Sayfa yuklendikten sonra kendi "load" mesajini gonderiyor, yani
             * ilk durumu oradan aliyor - burada Post etmek erken olurdu. */
            _ = topBar.StartAsync();
        }

        /* --- HAZIRLIK YUVALARI -------------------------------------------
         *
         * Mockup'ta (design/Main.dc.html) Hazirlik modu UC sutun: Katmanlar |
         * 2D gorunum | Ozellikler. Bugunku ana pencerede bunlarin karsiligi
         * hazir duruyor - sol sutun, orta resim ve sag sutun - yani Designer'a
         * dokunmadan yerine oturuyor.
         *
         * ILK DENEMEDE IKISI DE SOLA KONDU ve tasti: ~290 px'lik sutuna
         * Katmanlar ve Ozellikler birlikte sigmiyor, panel kayiyordu. Mockup
         * zaten Ozellikler'i sagda gosteriyor; ayirmak hem tasmayi cozuyor hem
         * tasarima yakinlastiriyor.
         *
         * TEK KOPRU, IKI PANEL. Ikisine ayri PrepareBridge vermek kolaydi ama
         * yanlis olurdu: "Arac tablosunu uygula" (sag panel) katman
         * genisliklerinin duzenlenebilir olup olmadigini (sol panel) belirliyor.
         * Ayri koprulerle sag tarafta anahtari kapatmak solu ESKI halinde
         * birakirdi. Bu yuzden her cevap ve her itme IKI panele de gidiyor.
         *
         * NEDEN YALNIZ HAZIRLIK: Calistirma modunun sol sutununda ucOverrides
         * var - is sirasinda besleme/mil hizi ezmesi. Web calistirma panelinde
         * onun karsiligi, ayrica satir ilerlemesi ve kalan sure de YOK. Oraya
         * yuva acmak bugun islev kaybi olurdu.
         *
         * YUKSEKLIK ORANTILI, sabit degil: sabit piksel pencere buyuyunce alttaki
         * kontrolleri eziyor, kuculunce paneli yok ediyor. Gercek cozum bir
         * ayirici ve o yerlesim fazina ait.
         */
        private WebUI.PrepareBridge prepareBridge;
        private WebUI.WebPanel leftDock;      // Katmanlar
        private WebUI.WebPanel rightDock;     // Ozellikler
        private bool prepareDocksStarted;

        /* --- CALISTIRMA YUVASI ----------------------------------------------
         *
         * Sol sutuna giriyor, Hazirlik yuvasiyla ayni yere - iki kip ayni anda
         * acik olmadigi icin catismiyorlar.
         *
         * ARTIK ISLEV KAYBI YOK. Onceki adimda yuva acilmamisti cunku web
         * panelinde override, satir ilerlemesi ve kalan sure yoktu; ucuncusu de
         * eklendi. Bu adimda makine komutlari (besleme tut, devam, yumusak
         * sifirlama, alarm temizleme, kapak sinyali) da eklendi - yani sol
         * sutundaki dort native kontrolun hepsinin karsiligi var.
         *
         * SAG SUTUN NATIVE KALIYOR: orada jog var ve web jog'u yazilmadi
         * (gozcu tasarimi gerekiyor - CLAUDE.md). Calistirma kipinde sag sutun
         * bugunku haliyle duruyor.
         */
        private WebUI.WebPanel runDock;
        private bool runDockStarted;

        /* Arac listesi bandinin (tLPRechtsOben) ilk yuksekligi. Satir Absolute
         * 182 px; gizlemek TEK BASINA yetmiyor, satir durur ve 182 px'lik bos
         * delik kalir - kullanici bunu bir kez gordu ve "cirkin" dedi. */
        private float toolBandHeight;

        /* Acilistaki tanitim gorseli (resx'te gomulu 3D makine resmi). Ilk dosya
         * yuklenene kadar tuvali komple ortuyor - yani yeni kiplerde modern bir
         * cercevenin ortasinda bir urun reklami duruyor.
         *
         * REFERANSLA karsilastiriliyor, "null mu" diye degil: pictureBox1'in
         * BackgroundImage'i IKINCI bir is daha yapiyor - akis sirasinda takim
         * yolu bir bitmap'e cizilip oraya konuyor (OnPaint_setBackground).
         * Ikisini ayirt etmenin dogru yolu, sakladigimiz nesneyle ayni mi diye
         * bakmak; "doluysa temizle" deseydik akis sirasinda kip degistirmek
         * onbellegi silerdi. */
        private Image promoBackground;
        private bool promoHidden;


        private const double LeftDockShare = 0.55;
        private const int LeftDockMinHeight = 220;
        private const double RightDockShare = 0.55;
        private const int RightDockMinHeight = 260;

        private void InstallPrepareDocks()
        {
            prepareBridge = new WebUI.PrepareBridge();
            prepareBridge.ReimportNeeded += ReStartConvertFileFromSetup;
            prepareBridge.SwitchToRun += (s, e) => ApplyMode(UiMode.Run);
            prepareBridge.StateChanged += (s, payload) => PostToPrepareDocks(payload);

            leftDock = NewPrepareDock("layers");
            rightDock = NewPrepareDock("properties");

            /* SOL: splitContainer1.Panel1 duz bir Panel, icinde tLPLinks Dock=Fill.
             * Yeni kontrol koleksiyonun sonuna gidiyor, yani ONCE yerlestiriliyor
             * ve ust kenari aliyor; kalani tLPLinks dolduruyor. */
            splitContainer1.Panel1.Controls.Add(leftDock);

            /* SAG: tLPRechtsUntenRechts bir TableLayoutPanel - orada Dock ISLEMEZ,
             * kontroller HUCREYE yerlesir. Ustelik 1 sutun x 5 satirin BESI DE
             * dolu: hucre belirtmeden eklemek TableLayoutPanel'in kendi
             * "bos hucre bul" mantigina birakmak olur ve konum tahmin edilemez.
             * Bu yuzden satiri acikca ekliyoruz.
             *
             * ALTA giriyor, uste degil: uste koymak mevcut bes kontrolun hepsini
             * bir satir asagi kaydirmak, yani resx'teki LayoutSettings'i elden
             * gecirmek demekti. Hazirlik kipinde ustteki iki satir cihaz sekmeleri
             * ve "grafige git" - ikisi de hazirlik isi, yani Ozellikler'in onlarin
             * altinda durmasi okuma sirasi olarak da tutarli. */
            tLPRechtsUntenRechts.RowCount += 1;
            tLPRechtsUntenRechts.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            tLPRechtsUntenRechts.Controls.Add(rightDock, 0, tLPRechtsUntenRechts.RowCount - 1);

            splitContainer1.Panel1.Resize += (s, e) => SizePrepareDocks();
            /* Sag yuvanin yuksekligi EBEVEYNDEN (tLPRechtsUnten) hesaplaniyor,
             * kendi kabindan degil: tLPRechtsUntenRechts AutoSize, yani cocugunun
             * yuksekligini degistirmek onun boyutunu degistirir ve Resize'i yeniden
             * tetikler - donen bir dongu. Ebeveynin yuksekligi ise ustteki
             * splitContainer'dan geliyor, cocugumdan bagimsiz. */
            tLPRechtsUnten.Resize += (s, e) => SizePrepareDocks();
            SizePrepareDocks();
        }

        private WebUI.WebPanel NewPrepareDock(string panel)
        {
            WebUI.WebPanel dock = new WebUI.WebPanel(
                "prepare/index.html?embed=1&panel=" + panel)
            {
                Dock = DockStyle.Top,
                Visible = false
            };

            dock.MessageReceived += (s, json) =>
            {
                string reply = prepareBridge?.Handle(json);
                /* Cevap IKI panele de gidiyor - yukaridaki "tek kopru" gerekcesi. */
                if (reply != null) PostToPrepareDocks(reply);
            };
            dock.RuntimeMissing += (s, err) =>
            {
                Logger.Warn(err, "Hazirlik yuvasi yuklenemedi ({0}) - WebView2 Runtime yok", panel);
                dock.Visible = false;
            };
            return dock;
        }

        private void PostToPrepareDocks(string payload)
        {
            leftDock?.Post(payload);
            rightDock?.Post(payload);
        }

        /// <summary>
        /// Yuvalari ILK GORUNDUKLERINDE baslatir, kurulumda degil.
        ///
        /// NEDEN: WebView2 gizli ve boyutsuz bir kontrolde gezinmeyi erteleyebilir;
        /// varsayilan kip "Tumu" oldugu icin yuvalar acilista gizli olur ve
        /// kullanici Hazirlik'a gectiginde bos panel gorebilirdi. Boyle bir sey
        /// once kimsenin fark etmedigi, sonra "bazen bos aciliyor" diye anlatilan
        /// turden bir hata olur.
        /// </summary>
        private void ShowPrepareDocks(bool visible)
        {
            if (leftDock == null) return;

            leftDock.Visible = rightDock.Visible = visible;
            if (!visible) return;

            SizePrepareDocks();
            if (prepareDocksStarted) { RefreshPrepareDocks(); return; }

            prepareDocksStarted = true;
            _ = leftDock.StartAsync();      // sayfalar yuklenince kendi "load"unu gonderiyor
            _ = rightDock.StartAsync();
        }

        /// <summary>
        /// Yuklu grafik degisti; katman listesini ve boyutu tazele.
        /// Update_GCode_Depending_Controls cagiriyor - G-code'a bagli her seyi
        /// tazeleyen yer zaten orasi.
        /// </summary>
        internal void RefreshPrepareDocks()
        {
            if (leftDock == null || !leftDock.Visible || !prepareDocksStarted) return;
            prepareBridge?.PushState();
        }

        private void SizePrepareDocks()
        {
            if (leftDock == null) return;

            SetHeight(leftDock, Math.Max(LeftDockMinHeight,
                (int)(splitContainer1.Panel1.ClientSize.Height * LeftDockShare)));
            SetHeight(rightDock, Math.Max(RightDockMinHeight,
                (int)(tLPRechtsUnten.ClientSize.Height * RightDockShare)));
        }

        /// <summary>
        /// Yuksekligi yalnizca DEGISTIYSE yazar. AutoSize bir kapta cocugun
        /// yuksekligini her seferinde yeniden atamak Resize'i tetikleyip kendini
        /// cagirabiliyor; esitlik kontrolu o dongunun kapisini kapatiyor.
        /// </summary>
        private static void SetHeight(Control control, int height)
        {
            if (control.Height != height) control.Height = height;
        }

        private void InstallRunDock()
        {
            /* Kopru ZATEN VAR olabilir: bagimsiz Calistirma penceresi acilmissa
             * _webrun_bridge kurulu. Ikinci bir kopru kurmak konum itmesini
             * bolerdi - pencere ve yuva ayni koprüyü paylasiyor. */
            EnsureRunBridge();

            /* TEK YUVA, SOL SUTUNUN TAMAMI.
             *
             * Iki deneme yanlis cikti ve ikisini de kullanici gordu:
             *
             *   1. Yedi panel dar bir seride yigildi -> iki ekran boyu kaydirma,
             *      akis ilerlemesi gorunmuyor.
             *   2. Yarisi sag sutuna tasindi -> sag sutun ~200 px genis ve zaten
             *      jog'la dolu; icerik hem yatay hem dikey tasti.
             *
             * Dogru cevap mockup'ta zaten yaziliydi: CALISTIRMA KIPINDE KOD
             * DUZENLEYICI YOK. Yuva sol sutunun tamamini alinca yedi panel de
             * rahatca siginiyor ve hicbir yon tasmiyor.
             *
             * NE KAYBEDILIYOR: akis sirasinda duzenleyicinin isaretledigi
             * yururlukteki satir. Bunun karsiligi panelde var (satir X / Y ve
             * yuzde) ve konumu 2D gorunum gosteriyor; metnin satir satir akmasi
             * ucunun en az bakilan. "Tumu" kipinde her sey yerinde duruyor. */
            runDock = new WebUI.WebPanel("run/index.html?embed=1")
            {
                Dock = DockStyle.Fill,
                Visible = false
            };
            runDock.MessageReceived += (s, json) =>
            {
                string reply = _webrun_bridge?.Handle(json);
                if (reply != null) runDock?.Post(reply);
            };
            runDock.RuntimeMissing += (s, err) =>
            {
                Logger.Warn(err, "Calistirma yuvasi yuklenemedi - WebView2 Runtime yok");
                runDock.Visible = false;
            };

            splitContainer1.Panel1.Controls.Add(runDock);
        }

        private void ShowRunDock(bool visible)
        {
            if (runDock == null) return;

            runDock.Visible = visible;

            /* Kod duzenleyicisini tasiyan tLPLinks Calistirma kipinde gizleniyor;
             * yuva Dock=Fill oldugu icin sol sutunun tamamini aliyor.
             *
             * BringToFront SART: WinForms Dock'u koleksiyonun SONUNDAN basa dogru
             * uyguluyor, yani Fill olan kontrol EN BASTA olmali ki kalani alsin.
             * Yuva en son eklendi - one almazsak once o yerlesir ve tLPLinks'e
             * yer kalmaz (kip degistirince geri donusu de bozardi). */
            tLPLinks.Visible = !visible;
            if (visible) runDock.BringToFront();

            if (!visible) return;

            FeedWebRunFlow();       // satir sayisi ve akis durumu taze olsun

            if (runDockStarted) { _webrun_bridge?.PushState(); return; }

            runDockStarted = true;
            _ = runDock.StartAsync();
        }

        private static UiMode ParseMode(string mode)
        {
            switch (mode)
            {
                case "prepare": return UiMode.Prepare;
                case "run": return UiMode.Run;
                default: return UiMode.All;
            }
        }

        private static string ModeName(UiMode mode)
        {
            switch (mode)
            {
                case UiMode.Prepare: return "prepare";
                case UiMode.Run: return "run";
                default: return "all";
            }
        }

        /// <summary>
        /// Ust bandi tazeler: kip, dosya adi, baglanti ve makine durumu.
        /// OnRaisePosEvent her konum raporunda cagiriyor - saniyede bes.
        /// </summary>
        internal void RefreshTopBar()
        {
            if (topBarBridge == null) return;
            topBarBridge.Mode = ModeName(uiMode);

            /* Etiketler sekme kontrolunden okunuyor, koprude sabit yazili degil:
             * resx'ten geliyorlar, yani dil ayariyla degisiyorlar. Sekmelerdeki
             * "-Laser-" gibi tireler serit icin bir gorsel aliskanlik; bantta
             * gereksiz, o yuzden kirpiliyor. */
            List<string> devices = new List<string>();
            foreach (TabPage page in tC_RouterPlotterLaser.TabPages)
                devices.Add(page.Text.Trim().Trim('-').Trim());

            topBarBridge.Devices = devices;
            topBarBridge.DeviceIndex = tC_RouterPlotterLaser.SelectedIndex;

            /* "Bir sey yuklu mu" sorusunun cevabi lastLoaded: bos string "hayir"
             * demek, ve ana pencerenin basligi da (ShowFormText) ayni gostergeyi
             * kullaniyor - yani bant ile baslik ayni seyi soyluyor.
             *
             * lastLoadSource ve lastLoadFile ikisi de "Nothing loaded" METNIYLE
             * basliyor; onlara bakmak dosya adi olarak o cumleyi gostermek olurdu.
             *
             * Dosya yolu bos olabilir - uretilen G-code'un (metin, barkod, sekil,
             * goruntu) dosyasi yok. O zaman kaynak aciklamasi gosteriliyor. */
            string path = (lastLoadFile ?? "").Trim();
            topBarBridge.FilePath = string.IsNullOrEmpty(lastLoaded) ? null
                : (path.Length > 0 && path != NothingLoaded) ? path : lastLoadSource;

            topBarBridge.PushState();
        }

        /// <summary>
        /// Kipi uygular: hangi panel gorunur, hangi satir yer kaplar.
        /// </summary>
        private void ApplyMode(UiMode mode)
        {
            uiMode = mode;
            Properties.Settings.Default.guiMainMode = (int)mode;

            bool prepare = mode != UiMode.Run;      // hazirlik araclari
            bool run = mode != UiMode.Prepare;      // makineyi surme araclari

            SuspendLayout();
            try
            {
                /* --- sol sutun ---
                 *
                 * Akis, override ve makine komutlari artik YALNIZCA "Tumu"
                 * kipinde native. Calistirma kipinde web yuvasi ayni islevi
                 * tasiyor (baslat/duraklat/durdur/denetle, +-%10 besleme ve mil,
                 * besleme tut / devam / yumusak sifirlama / alarm temizleme /
                 * kapak) ve ikisini birden gostermek ayni dugmeyi iki kez
                 * cizmek olurdu.
                 *
                 * Bu ESLESME ELLE dogrulandi, derleyici zorlamiyor: yuvadan bir
                 * eylem silinirse burasi sessizce islev kaybeder. Yeni bir native
                 * kontrol eklenirse once web karsiligini yaz. */
                bool nativeFlow = mode == UiMode.All;
                SetLeftRow(RowStreaming, ucStreaming, nativeFlow);
                SetLeftRow(RowOverrides, ucOverrides, nativeFlow);
                SetLeftRow(RowFlowControl, ucFlowControl, nativeFlow);
                SetLeftRow(RowSetOffset, ucSetOffset, prepare);

                /* Sol yuva yalnizca Hazirlik'ta. "Tumu" bugunku ana pencere
                 * olmali - oraya da acmak varsayilan gorunumu degistirirdi. */
                ShowPrepareDocks(mode == UiMode.Prepare);
                ShowRunDock(mode == UiMode.Run);

                /* --- ARAC LISTESI BANDI (tLPRechtsOben) ---
                 *
                 * Mockup'ta yok ve artik icindeki dort seyin de yeni evi var:
                 *
                 *   ozel makro dugmeleri -> Calistirma paneli
                 *   DRO                  -> Calistirma paneli
                 *   arac listesi         -> Hazirlik / Katmanlar paneli
                 *   cihaz sekmeleri      -> ust bant
                 *
                 * "Tumu" kipinde duruyor - orasi bugunku ana pencere.
                 *
                 * SEKME KONTROLU GIZLI AMA CALISIYOR: ust bant hala onun
                 * SelectedIndex'ini suruyor ve gizli bir kontrolde bu sorunsuz.
                 * Cihaz mantigi hala tek yerde. */
                bool toolBand = mode == UiMode.All;

                /* Tanitim gorseli yalnizca "Tumu"de. Dosya yuklendiyse zaten
                 * temizlenmis (MainFormLoadFile.cs:337) ve geri KOYULMAMALI -
                 * yuklu cizimin ustune reklam basmak olurdu. */
                if (!toolBand && ReferenceEquals(pictureBox1.BackgroundImage, promoBackground)
                    && promoBackground != null)
                {
                    pictureBox1.BackgroundImage = null;
                    promoHidden = true;
                }
                else if (toolBand && promoHidden)
                {
                    if (string.IsNullOrEmpty(lastLoaded))
                        pictureBox1.BackgroundImage = promoBackground;
                    promoHidden = false;
                }
                tLPRechtsOben.Visible = toolBand;
                tLPRechts.RowStyles[0].Height = toolBand ? toolBandHeight : 0;

                /* --- sag sutun: AutoSize, Visible yetiyor ---
                 *
                 * ucdro BANDIN ICINDE, yani band kalkinca o da kalkiyor. Yine de
                 * acikca yaziyoruz: "run" demek, kapsayicisi gizliyken gorunur
                 * yapmaya calismak olurdu - kodu okuyan icin celiski. */
                ucdro.Visible = toolBand;
                ucJogControlAll.Visible = run;
                ucMoveToZero.Visible = run;
                ucSetCoordinateSystem.Visible = run;
                ucMoveToGraphic.Visible = prepare;

                /* --- UST BANDA DOKUNULMUYOR: arac listesi, ozel dugmeler, cihaz
                 * sekmeleri her iki kipte de duruyor.
                 *
                 * Iki yol denendi, ikisi de kotu gorundu. Icerigi gizlemek: kap
                 * yerinde kaliyor, iki bos gri kutu. Panel1Collapsed: bosluk gidiyor
                 * ama cihaz sekmeleri tum bant boyunca geriliyor ve ortasi bos
                 * kaliyor - kullanici hakli olarak "cirkin" dedi.
                 *
                 * SEBEP, gizlemenin yontemi degil: tLPRechts'in ust satiri sabit
                 * 182 px (MainForm.resx) ve Calistirma kipinde orayi dolduracak
                 * kadar icerik YOK. Duzgun gorunmesi icin bandin kendisinin yeniden
                 * kurulmasi gerekiyor; onu buradan uydurmak yerine ayri bir ise
                 * birakiyoruz. O zamana kadar bant bugunku halinde - arac listesi
                 * is calisirken de bilgi veriyor (hangi kalem/renk kullaniliyor),
                 * yani durmasi zaten savunulabilir. */

                /* --- menuler ---
                 *
                 * Siniflandirma ADLARDAN degil, iceriklerinden cikarildi - ad
                 * yaniltiyor: "workpiece" hazirlik gibi duruyor ama icinde is
                 * parcasi probing'i, yuzey taramasi ve jog yolu var, hepsi makine
                 * isi. Ada bakip gecseydik yanlis kipe koyuyorduk.
                 *
                 * "file" ve "view" ikisinde de duruyor: dosya acmak/kaydetmek bir
                 * kipe ait degil ve gizlemek kullaniciyi kilitler.
                 *
                 * BEDELI: gizli menunun kisayolu da calismaz. Alt+H / Alt+V
                 * (aynala) gCode menusunde, yani Calistirma kipinde olu. Aynalama
                 * hazirlik islemi oldugu icin kabul edilebilir - ama sessiz degil,
                 * yazili. */
                createGCodeToolStripMenuItem.Visible = prepare;
                gCodeToolStripMenuItem.Visible = prepare;
                machineToolStripMenuItem.Visible = run;
                workpieceToolStripMenuItem.Visible = run;

                /* 2D gorunumun kalemleri kipe gore renk degistiriyor
                 * (MainFormPalette2D.cs). Kalemler bir kez kuruluyor ve
                 * saklaniyor, yani kip degisince YENIDEN kurulmali - yoksa
                 * renkler bir sonraki ayar degisikligine kadar eski kalir. */
                GraphicPropertiesSetup();
                pictureBox1.Invalidate();

                RefreshTopBar();
            }
            finally
            {
                ResumeLayout(true);
            }

            Logger.Info("Arayuz kipi: {0}", mode);
        }

        /// <summary>
        /// Sol sutunda bir satiri gosterir/gizler. Visible TEK BASINA yetmiyor -
        /// satirlar Absolute, yani gizlenen kontrolun yeri bos delik olarak kalir.
        /// </summary>
        private void SetLeftRow(int row, Control control, bool visible)
        {
            control.Visible = visible;
            tLPLinks.RowStyles[row].Height = visible ? tLPLinksRowHeights[row] : 0;
        }
    }
}
