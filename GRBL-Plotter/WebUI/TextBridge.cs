/*  Web metin ekrani ile TextGenerator arasindaki kopru.
 *
 *  SettingsBridge'DEN FARKI: o yalnizca deger sakliyordu. Bu CIKTI URETIYOR -
 *  sayfa "uret" diyor, motor G-code'u Graphic.GCode'a yaziyor, MainForm oradan
 *  aliyor. Kopru katmaninin ilk defa is yaptigi yer.
 *
 *  INSERT'I KENDI YAPMIYOR: uretim bitince Generated olayini tetikliyor ve
 *  MainForm bugun eski forma bagladigi AYNI isleyiciyi (GetGCodeFromText)
 *  buna da bagliyor. Yani ekleme, sayac ve AfterImport yolu tek bir yerde
 *  kaliyor - iki arayuz icin iki farkli insert mantigi olmuyor.
 *
 *  NEDEN STATIK DEGIL: aktif cihaz gibi ekrana ozel durum tutuyor. SettingsBridge
 *  statikti cunku tuttugu tek sey Properties.Settings'ti.
 *
 *  DIKKAT - KULTUR: sayfadan gelen sayilar nokta ondalikli (JSON boyle).
 *  Donusum her yerde InvariantCulture (CLAUDE.md, degismez #4).
 */

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Web.Script.Serialization;

namespace GrblPlotter.WebUI
{
    internal sealed class TextBridge
    {
        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();

        /// <summary>
        /// Uretim tamamlandi, G-code Graphic.GCode icinde hazir. MainForm bunu
        /// eski formun btnApply.Click'ine bagladigi isleyiciye baglıyor.
        /// </summary>
        public event EventHandler Generated;

        /// <summary>
        /// Secili cihaz sekmesinin indeksi. 3'ten kucukse Router/Plotter/Laser -
        /// kod ayarlari cihazdan geliyor. MainForm ekrani acarken veriyor.
        /// </summary>
        public int ActiveDevice { get; set; }

        /// <summary>.txt dosyasi veya panodan gelen metni acilista kutuya yerlestirir.</summary>
        public string InitialTextOverride { get; set; }

        private bool IsDevice { get { return ActiveDevice < 3; } }

        /* ---- sayfadan gelen mesajlar ---- */

        /// <summary>
        /// Mesaj bicimleri:
        ///   {"type":"load"}                        -> {"type":"state", ...}
        ///   {"type":"check","font":..,"text":..}   -> {"type":"check","missing":"ÇĞ"}
        ///   {"type":"generate","request":{...}}    -> {"type":"generated","ok":..}
        /// </summary>
        public string Handle(string json)
        {
            JavaScriptSerializer js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            Dictionary<string, object> msg;
            try { msg = js.Deserialize<Dictionary<string, object>>(json); }
            catch (Exception err) { Logger.Warn(err, "Cozulemeyen mesaj: {0}", json); return null; }

            object type;
            if (msg == null || !msg.TryGetValue("type", out type)) return null;

            switch (Text(type))
            {
                case "load":
                    return js.Serialize(BuildState());

                case "check":
                    {
                        object font, text;
                        msg.TryGetValue("font", out font);
                        msg.TryGetValue("text", out text);
                        char[] missing = TextGenerator.UnsupportedCharacters(Text(font), Text(text));
                        return js.Serialize(new Dictionary<string, object> {
                            { "type", "check" }, { "missing", new string(missing) } });
                    }

                case "generate":
                    {
                        object payload;
                        msg.TryGetValue("request", out payload);
                        return js.Serialize(Generate(payload as Dictionary<string, object>));
                    }

                default:
                    return null;
            }
        }

        /// <summary>
        /// Sayfanin acilista ihtiyaci olan her sey: font listeleri, kayitli degerler,
        /// ve secili cihaz. Sayfa hangisini gosterecegini kendi biliyor.
        /// </summary>
        private Dictionary<string, object> BuildState()
        {
            Properties.Settings s = Properties.Settings.Default;

            Dictionary<string, object> values = new Dictionary<string, object>
            {
                { "text", !string.IsNullOrEmpty(InitialTextOverride) ? InitialTextOverride : s.createTextFontText },
                { "useHershey", s.createTextHersheySelect },
                { "fontName", s.createTextHersheyFontName },
                { "fontSize", (double)s.createTextHersheyFontSize },
                { "letterDistance", (double)s.createTextHersheyLetterDistance },
                { "lineDistance", (double)s.createTextHersheyLineDistance },
                { "lineBreakEnabled", s.createTextHersheyLineBreakEnable },
                { "lineBreak", (double)s.createTextHersheyLineBreak },
                { "hatchFill", s.importGraphicHatchFillEnable },
                { "alignment", AlignmentName(s.createTextAlignment) },
                { "colorHtml", s.createTextFontColor },
                { "systemFontName", s.createTextSystemFont != null ? s.createTextSystemFont.Name : "Arial" },
                { "systemFontSize", (double)s.createTextSystemFontSize }
            };

            return new Dictionary<string, object>
            {
                { "type", "state" },
                { "hersheyFonts", GCodeFromFont.GetHersheyFontNames() },
                { "fileFonts", GCodeFromFont.FontFileName() },
                { "systemFonts", InstalledFontNames() },
                { "values", values },
                { "device", new Dictionary<string, object> {
                    { "isDevice", IsDevice },
                    { "name", DeviceProfile.GetSelectedDeviceName() },
                    { "toolDiameter", DeviceProfile.GetActualToolDiameter() } } },
                { "layers", GeneratorLayerHelper.BuildLayersPayload() },
                { "toolCatalog", GeneratorLayerHelper.BuildToolCatalogPayload() }
            };
        }

        /// <summary>
        /// Uretimi calistirir ve kalici degerleri yazar.
        ///
        /// AYARLARI YAZMAK GEREKLI: eski formda bunu DataBindings yapiyordu, yani
        /// kullanici bir kutuyu degistirir degistirmez ayar guncelleniyordu. Iki
        /// ekran ayni ayarlari paylastigi icin burada da yazilmali - yoksa web
        /// ekraninda girilen boyut eski formu acinca kayboluyor.
        /// </summary>
        private Dictionary<string, object> Generate(Dictionary<string, object> payload)
        {
            if (payload == null)
                return Failed("istek bos");

            TextGeneratorRequest request;
            try { request = BuildRequest(payload); }
            catch (Exception err)
            {
                Logger.Warn(err, "Istek cozulemedi");
                return Failed(err.Message);
            }

            if (request.UseHersheyFont && string.IsNullOrEmpty(request.HersheyFontName))
                return Failed("font secilmedi");

            SaveValues(request);

            int targetToolNr = (int)Number(payload, "targetToolNr", 0);
            string newToolType = Text(Get(payload, "newToolType"), "pen");
            ToolProperty targetTool = GeneratorLayerHelper.ResolveOrCreateTool(targetToolNr, newToolType, out _);
            if (targetTool != null)
            {
                request.PenColorHtml = GeneratorLayerHelper.ToHex6(targetTool.GroupColor);
            }

            if (!TextGenerator.Create(request))
                return Failed("uretim yapilamadi");

            if (targetTool != null && Graphic.GCode != null)
            {
                string retagged = GeneratorLayerHelper.RetagGCodeForTool(Graphic.GCode.ToString(), targetTool);
                Graphic.GCode.Clear();
                Graphic.GCode.Append(retagged);
            }

            int lines = Graphic.GCode != null
                      ? Graphic.GCode.ToString().Split('\n').Length
                      : 0;

            Generated?.Invoke(this, EventArgs.Empty);

            char[] missing = TextGenerator.UnsupportedCharacters(request.HersheyFontName, request.Text);

            return new Dictionary<string, object> {
                { "type", "generated" }, { "ok", true },
                { "lines", lines }, { "missing", new string(missing) },
                { "layers", GeneratorLayerHelper.BuildLayersPayload() },
                { "selectedToolNr", targetTool != null ? (int)targetTool.ToolNr : 0 } };
        }

        private TextGeneratorRequest BuildRequest(Dictionary<string, object> p)
        {
            TextGeneratorRequest request = new TextGeneratorRequest
            {
                IsDevice = IsDevice,
                UseHersheyFont = Flag(p, "useHershey", true),
                Text = Text(Get(p, "text")),
                HatchFill = Flag(p, "hatchFill", false),
                Outline = Flag(p, "outline", true),
                PenColorHtml = Text(Get(p, "colorHtml"), "#000000"),
                Alignment = ParseAlignment(Text(Get(p, "alignment"))),
                FontSize = Number(p, "fontSize", 10),
                LetterDistance = Number(p, "letterDistance", 0),
                LineDistance = Number(p, "lineDistance", 12),
                PauseChar = Flag(p, "pauseChar", false),
                PauseWord = Flag(p, "pauseWord", false),
                PauseLine = Flag(p, "pauseLine", false),
                ConnectLetter = Flag(p, "connectLetter", false),
                SmoothPath = Flag(p, "smoothPath", false),
                LineBreakEnabled = Flag(p, "lineBreakEnabled", false),
                LineBreak = Number(p, "lineBreak", 100)
            };

            if (request.UseHersheyFont)
            {
                request.HersheyFontName = Text(Get(p, "fontName"));
            }
            else
            {
                /* Sistem fontu yolunda sarma islemini eski formda TextBox yapiyordu
                 * (GetLineFromCharIndex). Sayfada TextBox yok, o yuzden metin ne
                 * geldiyse o cizilecek - satirlari kullanici kendi ayiriyor. */
                request.SystemFont = new Font(
                    Text(Get(p, "systemFontName"), "Arial"),
                    (float)Number(p, "systemFontSize", 12));
                request.WrappedText = request.Text;
            }

            return request;
        }

        /// <summary>Kalici degerleri yazar - eski formda DataBindings'in yaptigi is.</summary>
        private static void SaveValues(TextGeneratorRequest request)
        {
            Properties.Settings s = Properties.Settings.Default;
            s.createTextFontText = request.Text;
            s.createTextHersheySelect = request.UseHersheyFont;
            s.importGraphicHatchFillEnable = request.HatchFill;
            s.createTextFontColor = request.PenColorHtml;
            s.createTextAlignment = (int)request.Alignment + 1;      // ayar 1-tabanli
            s.createTextHersheyLineBreakEnable = request.LineBreakEnabled;

            if (request.UseHersheyFont)
            {
                s.createTextHersheyFontName = request.HersheyFontName;
                s.createTextHersheyFontSize = (decimal)request.FontSize;
                s.createTextHersheyLetterDistance = (decimal)request.LetterDistance;
                s.createTextHersheyLineDistance = (decimal)request.LineDistance;
                s.createTextHersheyLineBreak = (decimal)request.LineBreak;
            }
            else if (request.SystemFont != null)
            {
                s.createTextSystemFont = request.SystemFont;
                s.createTextSystemFontSize = request.SystemFont.Size;
            }
        }

        /* ---- kucuk yardimcilar ---- */

        private static Dictionary<string, object> Failed(string reason)
        {
            return new Dictionary<string, object> {
                { "type", "generated" }, { "ok", false }, { "reason", reason } };
        }

        /// <summary>Ayar 1=sol, 2=orta, 3=sag tutuyor; motor 0-tabanli enum kullaniyor.</summary>
        private static string AlignmentName(int setting)
        {
            if (setting == 2) return "center";
            if (setting == 3) return "right";
            return "left";
        }

        private static TextAlign ParseAlignment(string name)
        {
            if (name == "center") return TextAlign.Center;
            if (name == "right") return TextAlign.Right;
            return TextAlign.Left;
        }

        /// <summary>
        /// Kurulu font aileleri. Sistem fontu yolunun listesi - Hershey'de
        /// olmayan Turkce harfler yalnizca buradan cikiyor.
        /// </summary>
        private static string[] InstalledFontNames()
        {
            try
            {
                return FontFamily.Families.Select(f => f.Name).OrderBy(n => n).ToArray();
            }
            catch (Exception err)
            {
                Logger.Warn(err, "Kurulu fontlar okunamadi");
                return new string[0];
            }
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

        private static bool Flag(Dictionary<string, object> p, string key, bool fallback)
        {
            object raw = Get(p, key);
            if (raw == null) return fallback;
            if (raw is bool b) return b;
            bool parsed;
            return bool.TryParse(Text(raw), out parsed) ? parsed : fallback;
        }

        private static double Number(Dictionary<string, object> p, string key, double fallback)
        {
            object raw = Get(p, key);
            if (raw == null) return fallback;
            double parsed;
            return double.TryParse(Text(raw), NumberStyles.Float,
                                   CultureInfo.InvariantCulture, out parsed) ? parsed : fallback;
        }
    }
}
