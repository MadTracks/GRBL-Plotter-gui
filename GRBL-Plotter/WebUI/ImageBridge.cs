/*  Web goruntu ekrani ile ImageGenerator arasindaki kopru.
 *
 *  DIGERLERINDEN FARKI: bu kopru GORUNTU tasiyor. Sayfa dosya sistemine
 *  erisemez, o yuzden dosyayi uygulama aciyor; onizleme de geri yonde PNG olarak
 *  gidiyor (data URI). Olculdu: 800x800 bir onizlemeyi PNG'ye cevirmek 7 ms ve
 *  124 KB base64 - kaydirici basina yeniden gondermek karsilanabilir.
 *
 *  IKI ADIM AYRI: "duzelt" (Preprocess) ve "uret" (GenerateHorizontal/Height).
 *  Kullanici kaydiricilari oynatirken yalnizca birincisi kosuyor; uretim pahali
 *  ve yalnizca dugmeye basinca calisiyor.
 *
 *  DIKKAT - KULTUR: sayfadan gelen sayilar nokta ondalikli, donusum
 *  InvariantCulture (CLAUDE.md, degismez #4).
 */

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace GrblPlotter.WebUI
{
    internal sealed class ImageBridge
    {
        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();

        /// <summary>Uretim bitti, G-code Graphic.GCode icinde hazir.</summary>
        public event EventHandler Generated;

        private Bitmap loadedImage;

        /// <summary>
        /// Onizlemenin en uzun kenari. Buyutmenin faydasi yok - ekranda zaten
        /// kucultulerek gosteriliyor - ama maliyeti var: 1600 px'de kodlama
        /// 26 ms ve 474 KB, 800'de 7 ms ve 124 KB.
        /// </summary>
        private const int PreviewMaxSide = 800;

        public string Handle(string json)
        {
            JavaScriptSerializer js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            Dictionary<string, object> msg;
            try { msg = js.Deserialize<Dictionary<string, object>>(json); }
            catch (Exception err) { Logger.Warn(err, "Cozulemeyen mesaj: {0}", json); return null; }

            object type;
            if (msg == null || !msg.TryGetValue("type", out type)) return null;

            try
            {
                switch (Text(type))
                {
                    case "load": return js.Serialize(BuildState());
                    case "open": return js.Serialize(OpenImage());
                    case "adjust": return js.Serialize(Adjust(Payload(msg)));
                    case "generate": return js.Serialize(Generate(Payload(msg)));
                    default: return null;
                }
            }
            catch (Exception err)
            {
                Logger.Error(err, "Goruntu koprusu: {0}", Text(type));
                return js.Serialize(Failed(err.Message));
            }
        }

        private static Dictionary<string, object> Payload(Dictionary<string, object> msg)
        {
            object request;
            msg.TryGetValue("request", out request);
            return request as Dictionary<string, object>;
        }

        private Dictionary<string, object> BuildState()
        {
            return new Dictionary<string, object>
            {
                { "type", "state" },
                { "hasImage", loadedImage != null },
                { "device", new Dictionary<string, object> {
                    { "name", DeviceProfile.GetSelectedDeviceName() },
                    { "toolDiameter", DeviceProfile.GetActualToolDiameter() } } }
            };
        }

        /// <summary>
        /// Dosyayi UYGULAMA aciyor: sayfa dosya sistemine erisemez ve erismemeli.
        /// Iptal edilirse hata degil, sessiz donus.
        /// </summary>
        private Dictionary<string, object> OpenImage()
        {
            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Filter = "Görüntü|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff|Tüm dosyalar|*.*";
                if (dialog.ShowDialog() != DialogResult.OK)
                    return new Dictionary<string, object> { { "type", "opened" }, { "ok", false } };

                Bitmap opened;
                try { opened = new Bitmap(Image.FromFile(dialog.FileName)); }
                catch (Exception err)
                {
                    Logger.Warn(err, "Goruntu acilamadi: {0}", dialog.FileName);
                    return Failed("görüntü açılamadı: " + err.Message);
                }

                loadedImage?.Dispose();
                loadedImage = opened;

                return new Dictionary<string, object> {
                    { "type", "opened" }, { "ok", true },
                    { "name", Path.GetFileName(dialog.FileName) },
                    { "width", opened.Width }, { "height", opened.Height },
                    { "preview", DataUri(opened) } };
            }
        }

        /// <summary>Renk duzeltmelerini uygular ve yeni onizlemeyi doner.</summary>
        private Dictionary<string, object> Adjust(Dictionary<string, object> p)
        {
            if (loadedImage == null) return Failed("önce bir görüntü açın");
            if (p == null) return Failed("istek boş");

            ImageGenerator.Preprocess(BuildRequest(p), "web");

            Bitmap shown = ImageGenerator.ResultImage ?? ImageGenerator.AdjustedImage ?? loadedImage;
            return new Dictionary<string, object> {
                { "type", "adjusted" }, { "ok", true }, { "preview", DataUri(shown) } };
        }

        private Dictionary<string, object> Generate(Dictionary<string, object> p)
        {
            if (loadedImage == null) return Failed("önce bir görüntü açın");
            if (p == null) return Failed("istek boş");

            ImageGeneratorRequest request = BuildRequest(p);

            /* UC ADIM, sirasi onemli:
             *   1. duzeltmeler         -> adjustedImage / resultImage
             *   2. arac haritasi       -> resultToolNrArray
             *   3. uretim
             *
             * 2. adimi ilk yazista atlamistim ve uretim ilk pikselde null'a
             * dustu. Eski formda da ayri bir cagri; ApplyColorCorrections onu
             * DOLDURMUYOR. */
            ImageGenerator.Preprocess(request, "web");

            short[,] toolMap = null;
            ImageGenerator.GenerateResultImageGray(ref toolMap);

            request.ResultImage = ImageGenerator.ResultImage;
            request.AdjustedImage = ImageGenerator.AdjustedImage;
            request.ResultToolNrArray = toolMap ?? ImageGenerator.ResultToolNrArray;

            if (Flag(p, "relief", false))
                ImageGenerator.GenerateHeight(request, request.PixelArt);
            else
                ImageGenerator.GenerateHorizontal(request, false, request.PixelArt);

            string gcode = ImageGenerator.ImageGCode ?? "";
            if (gcode.Length == 0) return Failed("üretim boş sonuç verdi");

            Generated?.Invoke(this, EventArgs.Empty);

            return new Dictionary<string, object> {
                { "type", "generated" }, { "ok", true },
                { "lines", gcode.Split('\n').Length } };
        }

        /// <summary>Son uretilen G-code - MainForm bunu ekliyor.</summary>
        public string LastGCode { get { return ImageGenerator.ImageGCode ?? ""; } }

        private ImageGeneratorRequest BuildRequest(Dictionary<string, object> p)
        {
            ImageGeneratorRequest request = new ImageGeneratorRequest
            {
                OriginalImage = loadedImage,
                AdjustedImage = loadedImage,
                ResultImage = loadedImage,
                PixelCount = loadedImage.Width * loadedImage.Height,

                Brightness = (int)Num(p, "brightness", 0),
                Contrast = (int)Num(p, "contrast", 0),
                Gamma = (int)Num(p, "gamma", 100),
                Saturation = (int)Num(p, "saturation", 0),
                HueShift = (int)Num(p, "hueShift", 0),
                BWThreshold = (int)Num(p, "bwThreshold", 128),

                Grayscale = Flag(p, "grayscale", true),
                BlackWhiteEnable = Flag(p, "blackWhite", false),
                Posterize = Flag(p, "posterize", false),
                FilterEdge = Flag(p, "filterEdge", false),
                FilterHistogram = Flag(p, "filterHistogram", false),
                FilterRemoveArtefact = Flag(p, "filterRemoveArtefact", false),

                MaxColors = Dec(p, "maxColors", 16),
                MaxColorsMin = 2,
                MaxColorsMax = 256,
                ColorPercent = Dec(p, "colorPercent", 0),

                Width = Dec(p, "width", 100),
                Height = Dec(p, "height", 100),
                ResoX = Dec(p, "reso", 0.5m),
                ResoY = Dec(p, "reso", 0.5m),
                ResoDesiredX = Dec(p, "reso", 0.5m),
                ResoDesiredY = Dec(p, "reso", 0.5m),

                ZTop = Dec(p, "zTop", 0),
                ZBottom = Dec(p, "zBottom", -1),
                STop = Dec(p, "sTop", 1000),
                SBottom = Dec(p, "sBottom", 0),

                StartGrayZ = Flag(p, "relief", false),
                StartGrayS = !Flag(p, "relief", false),
                LaserOnly = !Flag(p, "relief", false),
                EngravingLine = true,
                EngravingPattern1 = true,
                Outline = Flag(p, "outline", true),
                Fill = Flag(p, "fill", true),

                GrayValueMap = FullGrayMap(),
                LogEnable = false
            };

            return request;
        }

        /// <summary>
        /// Gri deger haritasi 0..255 arasi TAM dolu olmali - motor dogrudan
        /// indeksliyor ve eksikse aralik disina dusuyor. Uygulamadaki renk analizi
        /// de boyle kuruyor.
        /// </summary>
        private static List<GrayProp> FullGrayMap()
        {
            List<GrayProp> map = new List<GrayProp>();
            for (int i = 0; i <= 255; i++) map.Add(new GrayProp((byte)i, 1));
            return map;
        }

        /// <summary>
        /// Bitmap'i sayfanin dogrudan gosterebilecegi bir data URI'ye cevirir.
        /// Uzun kenar PreviewMaxSide'a indiriliyor: buyugunu gondermek yalnizca
        /// maliyet, ekranda zaten kucultulerek ciziliyor.
        /// </summary>
        private static string DataUri(Bitmap source)
        {
            if (source == null) return "";

            int longest = Math.Max(source.Width, source.Height);
            Bitmap scaled = null;
            Bitmap use = source;

            if (longest > PreviewMaxSide)
            {
                double factor = (double)PreviewMaxSide / longest;
                scaled = new Bitmap(source, new Size(
                    Math.Max(1, (int)(source.Width * factor)),
                    Math.Max(1, (int)(source.Height * factor))));
                use = scaled;
            }

            try
            {
                using (MemoryStream stream = new MemoryStream())
                {
                    use.Save(stream, ImageFormat.Png);
                    return "data:image/png;base64," + Convert.ToBase64String(stream.ToArray());
                }
            }
            finally { scaled?.Dispose(); }
        }

        private static Dictionary<string, object> Failed(string reason)
        {
            return new Dictionary<string, object> {
                { "type", "error" }, { "ok", false }, { "reason", reason } };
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

        private static double Num(Dictionary<string, object> p, string key, double fallback)
        {
            object raw = Get(p, key);
            if (raw == null) return fallback;
            double parsed;
            return double.TryParse(Text(raw), NumberStyles.Float,
                                   CultureInfo.InvariantCulture, out parsed) ? parsed : fallback;
        }

        private static decimal Dec(Dictionary<string, object> p, string key, decimal fallback)
        {
            object raw = Get(p, key);
            if (raw == null) return fallback;
            decimal parsed;
            return decimal.TryParse(Text(raw), NumberStyles.Float,
                                    CultureInfo.InvariantCulture, out parsed) ? parsed : fallback;
        }
    }
}
