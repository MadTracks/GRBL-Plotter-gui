/*  Kamera panelinin C# tarafi.
 *
 *  NE ICIN VAR: kamera penceresi 4 sekme, 55 kontrol ve 36 menu ogesinden
 *  olusuyor ve gunluk kullanimda bunlarin bir avuc dolusu gerekiyor: hangi
 *  kamera, goruntu akiyor mu, sekil tanima acik mi, hangi filtre on ayari,
 *  bulunan sekle git. Bu kopru O avuc dolusunu tasiyor.
 *
 *  BURADA OLMAYAN, BILEREK: kalibrasyon (olcek ogretme, carpitma duzeltme,
 *  takim konumu, fiducial otomasyonu). Kodu tasimak zor degil - engel
 *  DOGRULAMA. O akislar gercek kamera + gercek makine ister; makinesiz
 *  tasirsam calistigini iddia edemem. Native sekmelerinde kaliyorlar.
 *
 *  SAYFA KOMUT URETMEZ, EYLEM ADI GONDERIR. Bu depodaki diger koprulerle ayni
 *  kural: sayfa "goToShape" der, hareketi C# yapar. Sayfa koordinat ya da
 *  G-code gonderemez.
 *
 *  MAKINEYI OYNATAN TEK EYLEM goToShape ve SEKIL BULUNMADAN REDDEDILIYOR.
 *  Kamera bir sey bulamamisken "bulunan sekle git" demek, makineyi son bilinen
 *  ya da hic olmayan bir noktaya surmek olurdu.
 */

using System;
using System.Collections.Generic;
using System.Web.Script.Serialization;

namespace GrblPlotter.WebUI
{
    internal sealed class CameraBridge
    {
        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();

        /* ---- Formun her itmeden once doldurdugu durum ---- */

        public string DeviceName { get; set; } = "";
        public IList<string> Devices { get; set; } = new List<string>();
        public int DeviceIndex { get; set; } = -1;

        /// <summary>Secili kip, ornegin "1920x1080". Atanmamissa bos - ve o hal
        /// bir kez sessiz siyah ekran uretti (bkz. CameraModeChooser).</summary>
        public string ModeText { get; set; } = "";

        /// <summary>Son saniyede CIHAZDAN gelen kare - ekrana cizilen degil.</summary>
        public int Fps { get; set; }

        public bool Simulated { get; set; }
        public bool ShapeDetection { get; set; }
        public bool ShowFilter { get; set; }

        public IList<string> Presets { get; set; } = new List<string>();
        public int PresetIndex { get; set; } = -1;

        public bool ShapeFound { get; set; }
        public double ShapeDiameterPx { get; set; }
        public double ShapeDiameterMm { get; set; }

        public string MountText { get; set; } = "";

        /// <summary>
        /// Kalibrasyon sekmeleri gorunur mu. Varsayilan KAPALI: ekranin sade
        /// olmasinin bedeli, nadir kullanilan seyin bir tik uzakta olmasi.
        /// </summary>
        public bool Advanced { get; set; }

        /* ---- Kopru yalnizca haber verir; uygulamak formun isi ---- */

        public event EventHandler<string> StateChanged;
        public event EventHandler<bool> ShapeDetectionRequested;
        public event EventHandler<bool> ShowFilterRequested;
        public event EventHandler<bool> SimulateRequested;
        public event EventHandler<int> PresetRequested;
        public event EventHandler<int> DeviceRequested;
        public event EventHandler<bool> AdvancedRequested;
        public event EventHandler GoToShapeRequested;

        public void PushState()
        {
            EventHandler<string> handler = StateChanged;
            if (handler == null) return;
            handler(this, new JavaScriptSerializer().Serialize(BuildState()));
        }

        /// <summary>
        /// Sayfadan gelen mesaji isler. Bozuk JSON'da null doner - sayfa
        /// hatasi uygulamayi dusurmemeli.
        /// </summary>
        public string Handle(string json)
        {
            Dictionary<string, object> msg;
            try { msg = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json); }
            catch (Exception err) { Logger.Warn(err, "CameraBridge bozuk mesaj"); return null; }
            if (msg == null) return null;

            string type = Text(Get(msg, "type"));

            if (type == "load")
                return Serialize(BuildState());

            if (type != "action")
                return Serialize(Failed("bilinmeyen mesaj: " + type));

            string name = Text(Get(msg, "name"));

            /* ONCE ADI DOGRULA. Ayni sira RunBridge'de de var ve sebebi olculdu:
             * once baska bir kosula bakarsan, "bilinmeyen eylem reddedilir"
             * testi yanlis nedenle gecer. */
            if (!Known(name))
            {
                Logger.Warn("CameraBridge bilinmeyen eylem: {0}", name);
                return Serialize(Failed("bilinmeyen eylem: " + name));
            }

            switch (name)
            {
                case "shapeDetection":
                    ShapeDetectionRequested?.Invoke(this, Flag(msg));
                    break;
                case "showFilter":
                    ShowFilterRequested?.Invoke(this, Flag(msg));
                    break;
                case "simulate":
                    SimulateRequested?.Invoke(this, Flag(msg));
                    break;
                case "advanced":
                    AdvancedRequested?.Invoke(this, Flag(msg));
                    break;
                case "selectPreset":
                    {
                        int i = Index(msg, Presets.Count);
                        if (i < 0) return Serialize(Failed("gecersiz on ayar"));
                        PresetRequested?.Invoke(this, i);
                        break;
                    }
                case "selectDevice":
                    {
                        int i = Index(msg, Devices.Count);
                        if (i < 0) return Serialize(Failed("gecersiz cihaz"));
                        DeviceRequested?.Invoke(this, i);
                        break;
                    }
                case "goToShape":
                    /* MAKINE HAREKETI. Sekil yoksa gidilecek yer de yok. */
                    if (!ShapeFound) return Serialize(Failed("sekil bulunamadi"));
                    GoToShapeRequested?.Invoke(this, EventArgs.Empty);
                    break;
            }

            return Serialize(BuildState());
        }

        private static readonly string[] KnownActions =
        { "shapeDetection", "showFilter", "simulate", "advanced", "selectPreset", "selectDevice", "goToShape" };

        private static bool Known(string name)
        {
            foreach (string k in KnownActions)
                if (k == name) return true;
            return false;
        }

        private Dictionary<string, object> BuildState()
        {
            return new Dictionary<string, object>
            {
                { "type", "state" },
                { "device", DeviceName ?? "" },
                { "devices", Devices ?? new List<string>() },
                { "deviceIndex", DeviceIndex },
                { "mode", ModeText ?? "" },
                { "fps", Fps },
                { "simulated", Simulated },
                { "shapeDetection", ShapeDetection },
                { "showFilter", ShowFilter },
                { "presets", Presets ?? new List<string>() },
                { "presetIndex", PresetIndex },
                { "shapeFound", ShapeFound },
                { "shapeDiameterPx", ShapeDiameterPx },
                { "shapeDiameterMm", ShapeDiameterMm },
                { "advanced", Advanced },
                { "mount", MountText ?? "" }
            };
        }

        private static string Serialize(Dictionary<string, object> value)
        {
            return new JavaScriptSerializer().Serialize(value);
        }

        private static Dictionary<string, object> Failed(string reason)
        {
            return new Dictionary<string, object> { { "type", "error" }, { "reason", reason } };
        }

        private static bool Flag(Dictionary<string, object> msg)
        {
            object raw = Get(msg, "value");
            if (raw is bool) return (bool)raw;
            return Text(raw) == "true";
        }

        /// <summary>
        /// Dizin okur ve SINIRA gore dogrular. Sinir disi bir dizin eski kodda
        /// dogrudan diziye gidiyordu; sayfadan gelen sayiya guvenmiyoruz.
        /// </summary>
        private static int Index(Dictionary<string, object> msg, int count)
        {
            object raw = Get(msg, "value");
            int i;
            if (raw is int) i = (int)raw;
            else if (!int.TryParse(Text(raw), System.Globalization.NumberStyles.Integer,
                                   System.Globalization.CultureInfo.InvariantCulture, out i))
                return -1;
            return (i >= 0 && i < count) ? i : -1;
        }

        private static object Get(Dictionary<string, object> p, string key)
        {
            object value;
            return (p != null && p.TryGetValue(key, out value)) ? value : null;
        }

        private static string Text(object raw, string fallback = "")
        {
            return raw == null ? fallback : Convert.ToString(raw, System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
