/*  Ana pencerenin ust bandi - onaylanan Yon C mockup'inin (design/Main.dc.html)
 *  ilk parcasi.
 *
 *  NE TASIYOR: uygulama adi, kip anahtari, yuklu dosya, baglanti durumu. Yani
 *  "neredeyim, ne uzerinde calisiyorum, makine ne halde" - kullanicinin her an
 *  bilmesi gereken dort sey ve baska hicbir sey.
 *
 *  NEDEN WEBVIEW, NEDEN NATIVE DEGIL: mockup'taki segment anahtari, yuvarlak
 *  kose ve durum noktasi WinForms'ta elle cizim isteyecekti. Ustelik bant
 *  tokens.css'i paylasinca panellerle AYNI govdeye oturuyor; iki ayri stil
 *  kaynagi tutmak yerine tek kaynak. Kip tiklamasinin koprude gecirdigi sure
 *  olculdu: ortanca 0,10 ms (CLAUDE.md).
 *
 *  UC KIP VAR, MOCKUP'TA IKI. "Tumu" bilerek fazladan: bugunku ana pencere o
 *  ve paneller native kontrolleri tam olarak degistirene kadar geri donus yolu
 *  olmadan iki kipe indirmek kullaniciyi kilitler. Paneller isi devraldiginda
 *  KALDIRILACAK - mockup'a borcumuz o zaman odenir.
 *
 *  DURUMU KOPRU YAZIYOR, SAYFA SORMUYOR - RunBridge ile ayni yon. Makine
 *  saniyede bes rapor gonderiyor.
 */

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Web.Script.Serialization;

namespace GrblPlotter.WebUI
{
    internal sealed class TopBarBridge
    {
        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();

        /// <summary>Kullanici kip degistirdi: "all" | "prepare" | "run".</summary>
        public event EventHandler<string> ModeChanged;

        /// <summary>Sayfaya gonderilecek durum. MainForm WebPanel.Post'a bagliyor.</summary>
        public event EventHandler<string> StateChanged;

        private readonly JavaScriptSerializer js = new JavaScriptSerializer();

        /// <summary>
        /// Yuklu dosyanin yolu. MainForm veriyor - kopru hangi dosyanin yuklu
        /// oldugunu bilmiyor, o bilgi formun (lastLoadFile).
        /// </summary>
        public string FilePath { get; set; }

        /// <summary>Yururlukteki kip; MainForm ApplyMode icinde tazeliyor.</summary>
        public string Mode { get; set; } = "all";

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

                case "setMode":
                    return js.Serialize(SetMode(Text(Get(msg, "mode"))));

                default:
                    return null;
            }
        }

        private Dictionary<string, object> SetMode(string mode)
        {
            if (mode != "all" && mode != "prepare" && mode != "run")
            {
                Logger.Warn("Bilinmeyen kip: {0}", mode);
                return Failed("bilinmeyen kip: " + mode);
            }

            /* Mode'u BURADA degil, ModeChanged'i dinleyen MainForm'un ApplyMode'u
             * yaziyor. Sebep: kipin tek dogru kaynagi ApplyMode - ayarlara yazan,
             * panelleri gosterip gizleyen o. Kopru kendi kopyasini gunceller ve
             * form kabul etmezse ikisi ayrisir. */
            ModeChanged?.Invoke(this, mode);
            return BuildState();
        }

        private Dictionary<string, object> BuildState()
        {
            return new Dictionary<string, object>
            {
                { "type", "state" },
                { "mode", Mode },
                { "fileName", ShortName(FilePath) },
                { "filePath", FilePath ?? "" },
                { "connected", Grbl.isConnected },
                { "port", Properties.Settings.Default.serialPort1 ?? "" },
                { "machineState", Grbl.Status.ToString() },
                { "stateLabel", StateNames.Label(Grbl.Status) },
                { "stateTone", StateNames.Tone(Grbl.Status) }
            };
        }

        /// <summary>
        /// Bantta yalnizca dosya ADI duruyor, tam yol degil: yol bandin genisligini
        /// yiyor ve kullanici zaten hangi dosyayi actigini biliyor. Tam yol ipucu
        /// olarak sayfaya gidiyor.
        /// </summary>
        private static string ShortName(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            try { return Path.GetFileName(path); }
            catch (ArgumentException) { return path; }   // gecersiz karakter - ham hali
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
