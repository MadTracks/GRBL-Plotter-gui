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

        /// <summary>Makineye gonderilecek komut hazir.</summary>
        public event EventHandler<CmdEventArgs> CommandReady;

        /// <summary>
        /// Sayfaya gonderilecek durum. MainForm bunu WebPanel.Post'a bagliyor -
        /// kopru panelin kendisini tanimiyor.
        /// </summary>
        public event EventHandler<string> StateChanged;

        private readonly JavaScriptSerializer js = new JavaScriptSerializer();

        /// <summary>
        /// Konum raporu geldi; sayfayi tazele. MainForm her durum raporunda
        /// cagiriyor - saniyede bes.
        /// </summary>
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

                default:
                    return null;
            }
        }

        private static Dictionary<string, object> BuildState()
        {
            return new Dictionary<string, object>
            {
                { "type", "state" },
                { "connected", Grbl.isConnected },
                { "machineState", Grbl.Status.ToString() },
                { "stateLabel", Label(Grbl.Status) },
                { "stateTone", Tone(Grbl.Status) },
                { "work", Coord(Grbl.posWork) },
                { "machine", Coord(Grbl.posMachine) }
            };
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

            if (!Grbl.isConnected)
                return Failed("makine bağlı değil");

            switch (name)
            {
                case "start": Raise(GuiControl.streamStart); break;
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

                default:
                    /* Known() ile ayni listeyi tasiyor; buraya dusmek ikisinin
                     * ayrisdigini gosterir. */
                    Logger.Error("Known() ile switch ayrismis: {0}", name);
                    return Failed("bilinmeyen eylem: " + name);
            }

            Dictionary<string, object> reply = BuildState();
            reply["sent"] = name;
            return reply;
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
                    return true;
                default:
                    return false;
            }
        }

        private void Raise(GuiControl control)
        {
            GuiAction?.Invoke(this, new UserControlGuiControlEventArgs(control));
        }

        /// <summary>
        /// GRBL durumunun Turkce karsiligi. Enum adi ("idle", "hold") protokolun
        /// kelimesi; ekranda okunan sey kullanicinin dili olmali. Ham ad
        /// machineState alaninda kaliyor - gunluge ve hata ayiklamaya o lazim.
        /// </summary>
        private static string Label(GrblState state)
        {
            switch (state)
            {
                case GrblState.idle: return "Boşta";
                case GrblState.run: return "Çalışıyor";
                case GrblState.hold: return "Duraklatıldı";
                case GrblState.jog: return "Elle hareket";
                case GrblState.alarm: return "ALARM";
                case GrblState.door: return "Kapak açık";
                case GrblState.check: return "Kod denetimi";
                case GrblState.home: return "Referansa gidiyor";
                case GrblState.sleep: return "Uyku";
                case GrblState.probe: return "Yoklama";
                case GrblState.reset: return "Sıfırlanıyor";
                case GrblState.notConnected: return "Bağlı değil";
                default: return "Bilinmiyor";
            }
        }

        /// <summary>
        /// Gostergenin rengi. Uc hal yetiyor: dikkat gerektiren (alarm/kapak),
        /// hareket eden, ve sakin. Renk sayfada karar verilmiyor cunku hangi
        /// durumun tehlikeli oldugunu bilen taraf burasi.
        /// </summary>
        private static string Tone(GrblState state)
        {
            switch (state)
            {
                case GrblState.alarm:
                case GrblState.door:
                case GrblState.notConnected:
                    return "alarm";

                case GrblState.run:
                case GrblState.jog:
                case GrblState.home:
                case GrblState.probe:
                    return "running";

                default:
                    return "";
            }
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

        private static string Text(object raw, string fallback = "")
        {
            if (raw == null) return fallback;
            return Convert.ToString(raw, CultureInfo.InvariantCulture);
        }
    }
}
