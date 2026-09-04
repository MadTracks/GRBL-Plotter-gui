/*  Ana pencerenin CALISTIRMA kipi ile makine arasindaki kopru.
 *
 *  ONCEKI KOPRULERDEN FARKI: veri TERS YONDE de akiyor. Simdiye kadar sayfa
 *  soruyordu, kopru cevapliyordu. Burada makine saniyede bes durum raporu
 *  gonderiyor ve konum gostergesinin onlarla tazelenmesi gerekiyor - yani kopru
 *  sayfaya kendiliginden yaziyor.
 *
 *  JOG BU PANELDE YOK. Gecikme olculdu ve engel degil (CLAUDE.md), ama jog'un
 *  gercek riski birakma olayinin kacmasi ve o bir GOZCU tasarimi gerektiriyor.
 *  Aceleye getirmemek icin ayri parca olarak birakildi.
 *
 *  SAYFA SERBEST KOMUT GONDEREMEZ - koordinat sistemi koprusuyle ayni kural.
 *  Adlandirilmis eylem geliyor, komutu kopru kuruyor.
 */

using System;
using System.Collections.Generic;
using System.Configuration;
using System.Globalization;
using System.Web.Script.Serialization;
using GrblPlotter.UserControls;

namespace GrblPlotter.WebUI
{
    internal sealed class RunBridge
    {
        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();

        /// <summary>Akis eylemi - MainForm'un OnRaiseGuiControlEvent'ine baglaniyor.</summary>
        public event EventHandler<UserControlGuiControlEventArgs> GuiAction;

        /// <summary>
        /// Ozel makro dugmesine basildi; indeks veriyoruz.
        ///
        /// SAYFA G-CODE GONDERMIYOR, INDEKS GONDERIYOR - koprunun butun
        /// kurallariyla ayni. Komutu MainForm'un kendi yolu cozuyor
        /// (BtnCustomButtonProcess), yani #GMIX gibi degisken yerine koymalar ve
        /// dosyadan komut okuma tek yerde kaliyor.
        /// </summary>
        public event EventHandler<int> CustomButton;

        /// <summary>Makineye gonderilecek komut hazir.</summary>
        public event EventHandler<CmdEventArgs> CommandReady;

        /// <summary>
        /// Sayfaya gonderilecek durum. MainForm bunu WebPanel.Post'a bagliyor -
        /// kopru panelin kendisini tanimiyor.
        /// </summary>
        public event EventHandler<string> StateChanged;

        /// <summary>
        /// Gercek zamanli GRBL bayti (0x90-0x9B). MainForm'un OnRaiseCmdEvent'ine
        /// baglaniyor - override'lari native panel de ayni yoldan gonderiyor,
        /// yani gonderme mantigi tek yerde kaliyor.
        /// </summary>
        public event EventHandler<UserControlCmdEventArgs> RealtimeCommand;

        private readonly JavaScriptSerializer js = new JavaScriptSerializer();

        /* --- AKIS BILGISI ---------------------------------------------------
         *
         * Bunlari MainForm veriyor; kopru hesaplayamaz. Ilerleme akis olayindan
         * (StreamEventArgs), toplam satir duzenleyiciden, gecen sure formun
         * sayacindan geliyor. Kopru bunlari sahiplenirse ikinci bir dogruluk
         * kaynagi olur.
         */

        /// <summary>Akis surüyor mu (MainForm.isStreaming).</summary>
        public bool Streaming { get; set; }

        /// <summary>Duraklatildi mi (MainForm.isStreamingPause).</summary>
        public bool Paused { get; set; }

        /// <summary>Tamamlanan yuzde - StreamEventArgs.CodeProgress.</summary>
        public int ProgressPercent { get; set; }

        /// <summary>Gonderilen satir - StreamEventArgs.CodeLineSent.</summary>
        public int LineSent { get; set; }

        /// <summary>Kodun toplam satir sayisi.</summary>
        public int LineTotal { get; set; }

        /// <summary>Akisin basindan bu yana gecen sure.</summary>
        public TimeSpan Elapsed { get; set; }

        /// <summary>
        /// Konum raporu geldi; sayfayi tazele. MainForm her durum raporunda
        /// cagiriyor - saniyede bes.
        /// </summary>
        /// <summary>
        /// Son akis hatasi ve KACINCI SATIRDA oldugu.
        ///
        /// NEDEN GEREKLI: hata satiri normalde kod duzenleyicide isaretleniyor
        /// (MarkErrorLine). Calistirma kipinde duzenleyici gizli, yani o isaret
        /// gorunmuyor - durum cubugu mesaji gosteriyor ama satiri gostermiyor.
        /// Bu bosluk duzenleyiciyi gizleyen degisiklikle acildi; kapatan da o
        /// olmali.
        ///
        /// Satir -1 ise "hata yok" demek.
        /// </summary>
        public string ErrorMessage { get; set; }
        public int ErrorLine { get; set; } = -1;

        public void ClearError()
        {
            ErrorMessage = null;
            ErrorLine = -1;
        }

        public void PushState()
        {
            if (StateChanged == null) return;
            StateChanged(this, js.Serialize(BuildState()));
        }

        public string Handle(string json)
        {
            Dictionary<string, object> msg;
            try { msg = js.Deserialize<Dictionary<string, object>>(json); }
            catch (Exception err) { Logger.Warn(err, "Cozulemeyen mesaj: {0}", json); return null; }

            object type;
            if (msg == null || !msg.TryGetValue("type", out type)) return null;

            switch (Text(type))
            {
                case "load":
                    return js.Serialize(BuildState());

                case "action":
                    return js.Serialize(Act(Text(Get(msg, "name"))));

                case "custom":
                    return js.Serialize(Custom((int)Num(msg, "index", -1)));

                default:
                    return null;
            }
        }

        private Dictionary<string, object> BuildState()
        {
            return new Dictionary<string, object>
            {
                { "type", "state" },
                { "connected", Grbl.isConnected },
                { "machineState", Grbl.Status.ToString() },
                { "stateLabel", StateNames.Label(Grbl.Status) },
                { "stateTone", StateNames.Tone(Grbl.Status) },
                { "work", Coord(Grbl.posWork) },
                { "machine", Coord(Grbl.posMachine) },
                { "buttons", CustomButtons() },
                { "error", Error() },
                { "flow", Flow() },
                { "override", Override() }
            };
        }

        /// <summary>
        /// Akis ilerlemesi. Is calisirken en cok bakilan sayi bu - "ne kadar
        /// kaldi" sorusunun cevabi.
        /// </summary>
        private Dictionary<string, object> Flow()
        {
            return new Dictionary<string, object>
            {
                { "streaming", Streaming },
                { "paused", Paused },
                { "percent", ProgressPercent },
                { "line", LineSent },
                { "total", LineTotal },
                { "elapsed", (int)Elapsed.TotalSeconds },
                { "remaining", RemainingSeconds() }
            };
        }

        /// <summary>
        /// Kalan sure, OLCULEN hizdan: gecen sure x (100/yuzde - 1).
        ///
        /// NEDEN G-CODE TAHMINI DEGIL: VisuGCode.gcodeExecutionSeconds var ama
        /// besleme override'ini, tampon bekleyislerini ve arac degisimlerini
        /// bilmiyor. Kullanici %50'de override'i %150'e cektiyse tahmin yalan
        /// soyler; olculen hiz soylemez.
        ///
        /// Yuzde 1'in altindaysa null: ilk saniyelerde olculen hiz anlamsiz ve
        /// "42 saat kaldi" yazmak kotu bir tahminden daha kotu. Sayfa null'i
        /// tire olarak gosteriyor.
        /// </summary>
        private int? RemainingSeconds()
        {
            if (!Streaming || ProgressPercent < 1 || ProgressPercent >= 100) return null;
            return (int)(Elapsed.TotalSeconds * (100.0 / ProgressPercent - 1.0));
        }

        /// <summary>
        /// Yururlukteki override degerleri. GRBL durum raporundan geliyor
        /// ("Ov:100,100,100" ve "FS:0,10") - yani MAKINENIN soyledigi deger,
        /// bizim gonderdigimiz degil. Ikisi ayrisirsa (komut kaybolduysa)
        /// dogru olan makinenindir.
        /// </summary>
        private static Dictionary<string, object> Override()
        {
            int[] ov = Numbers(Grbl.StatMsg.Ov, 3);
            int[] fs = Numbers(Grbl.StatMsg.FS, 2);

            return new Dictionary<string, object>
            {
                { "feed", ov[0] }, { "rapid", ov[1] }, { "spindle", ov[2] },
                { "currentFeed", fs[0] }, { "currentSpindle", fs[1] }
            };
        }

        /// <summary>
        /// Virgulle ayrilmis tam sayilar. Rapor bozuksa ya da alan hic gelmediyse
        /// sifir donuyor - GRBL surumleri bu alanlari her raporda gondermiyor.
        /// </summary>
        private static int[] Numbers(string raw, int count)
        {
            int[] values = new int[count];
            if (string.IsNullOrEmpty(raw)) return values;

            string[] parts = raw.Split(',');
            for (int i = 0; i < count && i < parts.Length; i++)
            {
                int parsed;
                if (int.TryParse(parts[i].Trim(), NumberStyles.Integer,
                                 CultureInfo.InvariantCulture, out parsed))
                { values[i] = parsed; }
            }
            return values;
        }

        /// <summary>
        /// Adlandirilmis eylemi karsiligina cevirir.
        ///
        /// Akis eylemleri MainForm'un GuiControl yoluna gidiyor - eski akis
        /// kontrolu de ayni yolu kullaniyor, yani baslatma/durdurma mantigi tek
        /// yerde kaliyor. Sifirlama ise duz bir komut.
        /// </summary>
        private Dictionary<string, object> Act(string name)
        {
            /* ONCE ADI DOGRULA, SONRA BAGLANTIYI. Ters sirada da calisiyordu ama
             * o zaman isim dogrulamasinin dogru oldugunu gosteren test, makine
             * bagli olmadigi icin BAGLANTI kontrolunde gecerdi - yani adini
             * tasidigi seyi olcmezdi. Simdi olcuyor. */
            if (!Known(name))
            {
                Logger.Warn("Bilinmeyen eylem: {0}", name);
                return Failed("bilinmeyen eylem: " + name);
            }

            /* "Bagli" burada SERI PORT ACIK demek, "makine cevap veriyor" demek
             * DEGIL - Grbl.isConnected serialPort.IsOpen'dan geliyor
             * (ControlSerialFormConnect.cs:210). Bos bir USB adaptor de portu
             * acar. Bunu daha kati hale getirmek seri katmanin isi ve native
             * dugmeler de ayni bayragi kullaniyor; burada tek basina
             * degistirmek iki dugmeyi farkli davranir hale getirirdi. */
            if (!Grbl.isConnected)
                return Failed("makine bağlı değil");

            /* Kod yoksa baslatmak/denetlemek anlamsiz. Native streamCheck bunu
             * zaten kontrol ediyor ama streamStart ETMIYOR - yani bos
             * duzenleyiciyle "Baslat" bugun sessizce hicbir sey yapiyor. */
            if ((name == "start" || name == "check") && LineTotal <= 1)
                return Failed("yüklü kod yok");

            switch (name)
            {
                case "start":
                    /* Yeni is, eski hata degil. Temizlemezsek gecen isin hatasi
                     * ekranda kalir ve bu isin hatasi sanilir. */
                    ClearError();
                    Raise(GuiControl.streamStart);
                    break;
                case "pause": Raise(GuiControl.streamPause); break;
                case "stop": Raise(GuiControl.streamStop); break;
                case "check": Raise(GuiControl.streamCheck); break;

                case "zeroXY":
                    /* G10 L20 P0: gecerli konumu secili koordinat sisteminin
                     * sifiri yap. MainForm da ayni komutu kullaniyor. */
                    CommandReady?.Invoke(this, new CmdEventArgs("G10 L20 P0 X0 Y0"));
                    break;

                case "home":
                    CommandReady?.Invoke(this, new CmdEventArgs("$H"));
                    break;

                case "killAlarm":
                    /* $X: alarm kilidini acar. Gercek zamanli DEGIL, normal
                     * komut - ucFlowControl da boyle gonderiyor. */
                    CommandReady?.Invoke(this, new CmdEventArgs("$X"));
                    break;

                default:
                    /* Override'lar. Byte'i Realtime() cozuyor; buraya dusen her
                     * ad Known() tarafindan onaylanmis, yani bilinmeyen degil. */
                    Realtime(RealtimeByte(name));
                    break;

            }

            /* Cevap eylemden SONRA kuruluyor: GuiAction es zamanli, yani MainForm
             * donduğunde is ya baslamistir ya baslamamistir ve BuildState taze
             * degerleri gorur.
             *
             * "sent" ARTIK BASARI IDDIASI DEGIL. Once kosulsuz konuyordu ve sayfa
             * "Gonderildi: start" yaziyordu - is hic baslamasa bile. Kullanici
             * bunu bildirdi. Simdi akis eylemleri icin sonucu DURUM soyluyor;
             * "sent" yalnizca durumdan okunamayan eylemlerde (sifirlama, referans,
             * override) kaliyor. */
            Dictionary<string, object> reply = BuildState();
            if (!IsFlowAction(name)) reply["sent"] = name;
            return reply;
        }

        /// <summary>
        /// Sonucu akis durumundan okunabilen eylemler. Bunlarda ayrica "gonderildi"
        /// demek gereksiz ve yaniltici: durum zaten "Calisiyor" ya da "beklemede"
        /// diyor, ve ikisi celisirse kullanici hangisine inanacagini bilemez.
        /// </summary>
        private static bool IsFlowAction(string name)
        {
            return name == "start" || name == "pause"
                || name == "stop" || name == "check";
        }

        /// <summary>
        /// Sayfanin gonderebilecegi eylemlerin TAMAMI. Sayfa serbest komut
        /// gonderemiyor; buradaki adlar disinda gelen her sey reddediliyor.
        /// </summary>
        private static bool Known(string name)
        {
            switch (name)
            {
                case "start":
                case "pause":
                case "stop":
                case "check":
                case "zeroXY":
                case "home":
                case "killAlarm":
                    return true;
                default:
                    return RealtimeByte(name) != 0;
            }
        }

        /// <summary>
        /// Sayfanin gonderebilecegi GRBL GERCEK ZAMANLI baytlari. Sifir "bunun
        /// gercek zamanli karsiligi yok" demek - Known() de bunu kullaniyor,
        /// yani eylem listesi ile bayt listesi TEK yerde ve ayrisamaz.
        ///
        /// Degerler native kontrollerle birebir ayni: override'lar
        /// UCOverrides.cs:202-228, makine komutlari UCFlowControl.cs:177-195.
        /// Bayt yanlissa makine beklenmedik sey yapar, o yuzden hepsi testte de
        /// yazili.
        ///
        /// OVERRIDE'DA +-%1 BILEREK YOK: fare ile is calisirken bir birimlik
        /// ayar kullanilmiyor ve her fazladan dugme bir yanlis tiklama riski.
        /// </summary>
        internal static byte RealtimeByte(string name)
        {
            switch (name)
            {
                /* --- override --- */
                case "feedUp": return 0x91;      // +10%
                case "feedDown": return 0x92;    // -10%
                case "feedReset": return 0x90;   // 100%

                case "spindleUp": return 0x9A;   // +10%
                case "spindleDown": return 0x9B; // -10%
                case "spindleReset": return 0x99;// 100%

                /* --- makine ---
                 *
                 * Bunlar AKIS eylemi degil, GRBL'in kendi durumuna dokunuyor ve
                 * fark onemli: "Duraklat" akisi durdurur (gonderme durur, makine
                 * tampondakini bitirir), "Besleme tut" makineyi ANINDA yavaslatip
                 * durdurur. Panik aninda ikincisi lazim. */
                case "feedHold": return 0x21;    // '!' - besleme tut
                case "resume": return 0x7E;      // '~' - devam
                case "safetyDoor": return 0x84;  // kapak sinyali
                case "softReset": return 0x18;   // Ctrl-X - yumusak sifirlama

                default: return 0;
            }
        }

        private void Realtime(byte code)
        {
            RealtimeCommand?.Invoke(this,
                new UserControlCmdEventArgs("", code, this, EventArgs.Empty));
        }

        /// <summary>
        /// Ana penceredeki serit hangi ozel dugmeleri gosteriyorsa onlar: 1-16.
        /// Kalanlar (30 gibi) cihaz kontrollerinde yasiyor ve bu serit ile
        /// degistirilmiyor - buraya almak onlari IKI yerde gosterirdi.
        /// </summary>
        private const int FirstCustomButton = 1;
        private const int LastCustomButton = 16;

        private static List<Dictionary<string, object>> CustomButtons()
        {
            List<Dictionary<string, object>> list = new List<Dictionary<string, object>>();

            for (int i = FirstCustomButton; i <= LastCustomButton; i++)
            {
                string raw = Setting(i);
                /* Ayrac yoksa dugme TANIMSIZ - native SetCustomButton da ayni
                 * kontrolu yapiyor. Bos dugmeleri gostermek 16 gri kutu demek. */
                if (string.IsNullOrEmpty(raw) || !raw.Contains("|")) continue;

                string[] parts = raw.Split('|');
                if (parts[0].Trim().Length == 0) continue;

                list.Add(new Dictionary<string, object> {
                    { "index", i },
                    { "label", parts[0] },
                    /* Ipucu native ile ayni: komutlar satir satir. Komut bir DOSYA
                     * yolu da olabilir; o zaman icerigini okumak yerine yolu
                     * gosteriyoruz - panelde on izleme yeri yok ve dosyayi her
                     * durum itmesinde (saniyede bes) okumak olmaz. */
                    { "tip", parts.Length > 1 ? parts[0] + "\n" + parts[1].Replace(";", "\n") : parts[0] },
                    { "color", parts.Length > 2 && parts[2].Length > 3 ? parts[2] : null } });
            }
            return list;
        }

        private static string Setting(int index)
        {
            try { return Convert.ToString(
                Properties.Settings.Default["guiCustomBtn" + index.ToString(CultureInfo.InvariantCulture)],
                CultureInfo.InvariantCulture); }
            catch (SettingsPropertyNotFoundException) { return null; }
        }

        /// <summary>
        /// Ozel dugmeye basildi.
        ///
        /// AKIS SIRASINDA ENGEL BURADA DEGIL, MainForm'da: native yol da ayni
        /// kurali uyguluyor ve iki kopya tutmak birinin unutulmasi demek. Sayfa
        /// ise akis sirasinda dugmeleri zaten devre disi biraktigi icin buraya
        /// normalde hic gelinmiyor.
        /// </summary>
        private Dictionary<string, object> Custom(int index)
        {
            if (index < FirstCustomButton || index > LastCustomButton)
            {
                Logger.Warn("Gecersiz ozel dugme: {0}", index);
                return Failed("geçersiz düğme: " + index);
            }

            if (!Grbl.isConnected)
                return Failed("makine bağlı değil");

            CustomButton?.Invoke(this, index);
            return BuildState();
        }

        private void Raise(GuiControl control)
        {
            GuiAction?.Invoke(this, new UserControlGuiControlEventArgs(control));
        }

        /// <summary>
        /// Satir numarasi 1'DEN baslayan haliyle gidiyor: kullanicinin gordugu
        /// duzenleyici de 1'den sayiyor ve ekranda "satir 0" diye bir sey yok.
        /// Ic dizi 0-tabanli, cevirisi burada - sayfada degil.
        /// </summary>
        private Dictionary<string, object> Error()
        {
            if (string.IsNullOrEmpty(ErrorMessage)) return null;

            return new Dictionary<string, object> {
                { "message", ErrorMessage },
                { "line", ErrorLine >= 0 ? (object)(ErrorLine + 1) : null } };
        }

        private static Dictionary<string, object> Coord(XyzPoint p)
        {
            return new Dictionary<string, object> {
                { "x", p.X }, { "y", p.Y }, { "z", p.Z } };
        }

        private static Dictionary<string, object> Failed(string reason)
        {
            return new Dictionary<string, object> {
                { "type", "error" }, { "reason", reason } };
        }

        private static object Get(Dictionary<string, object> p, string key)
        {
            object value;
            return p.TryGetValue(key, out value) ? value : null;
        }

        /// <summary>
        /// Sayisal alan - HER ZAMAN InvariantCulture. JSON nokta ondalikli;
        /// tr-TR altinda okunursa deger sessizce baska bir sey olur
        /// (CLAUDE.md, degismez #4).
        /// </summary>
        private static double Num(Dictionary<string, object> p, string key, double fallback)
        {
            object raw = Get(p, key);
            if (raw == null) return fallback;
            double parsed;
            return double.TryParse(Text(raw), NumberStyles.Float,
                                   CultureInfo.InvariantCulture, out parsed) ? parsed : fallback;
        }

        private static string Text(object raw, string fallback = "")
        {
            if (raw == null) return fallback;
            return Convert.ToString(raw, CultureInfo.InvariantCulture);
        }
    }
}
