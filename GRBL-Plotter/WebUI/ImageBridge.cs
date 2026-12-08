/*  Web goruntu ekrani ile ImageGenerator & Potrace vektorlestirme arasindaki kopru.
 *
 *  Hem disaridan dosya surukleme / Sema Duzenleyici dosya secimi / Pano yapistirma
 *  ile onceden yuklenmis goruntuleri alir, hem de kendi icinden dosya acabilir.
 *
 *  Uc uretim kipi destekler:
 *    1. "vector"  — Potrace Vektor Kontur (Cutter-Plotter bicak kesimi ve kalem cizimi icin ideal)
 *    2. "engrave" — Yatay tarama cizgisi / gravur (ImageGenerator.GenerateHorizontal)
 *    3. "relief"  — Z derinlik / kabartma (ImageGenerator.GenerateHeight)
 *
 *  DIKKAT - KULTUR: sayfadan gelen sayilar nokta ondalikli, donusum her yerde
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
    internal sealed class ImageBridge : IDisposable
    {
        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();

        /// <summary>Uretim bitti, G-code LastGCode / Graphic.GCode icinde hazir.</summary>
        public event EventHandler Generated;
        public event EventHandler CloseRequested;

        private Bitmap loadedImage;
        private string loadedName = "";
        private string loadedFilePath = "";
        private string lastGeneratedCode = "";

        private const int PreviewMaxSide = 800;

        public string SourceFilePath => loadedFilePath;
        public string SourceName => loadedName;
        public string LastGCode => lastGeneratedCode ?? "";
        public bool LastWasVector { get; private set; }

        /// <summary>Ana pencereden suruklenen veya secilen goruntu dosyasini on-yukler.</summary>
        public bool LoadExternalFile(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
                return false;

            try
            {
                Bitmap opened;
                using (Image raw = Image.FromFile(filePath))
                {
                    opened = new Bitmap(raw);
                }
                loadedImage?.Dispose();
                loadedImage = opened;
                loadedFilePath = filePath;
                loadedName = Path.GetFileName(filePath);
                return true;
            }
            catch (Exception err)
            {
                Logger.Warn(err, "Harici goruntu yuklenemedi: {0}", filePath);
                return false;
            }
        }

        /// <summary>Panodan (Ctrl+V) veya URL'den gelen Bitmap nesnesini on-yukler.</summary>
        public bool LoadExternalBitmap(Bitmap bitmap, string displayName = "Pano Görüntüsü")
        {
            if (bitmap == null) return false;
            try
            {
                Bitmap copy = new Bitmap(bitmap);
                loadedImage?.Dispose();
                loadedImage = copy;
                loadedFilePath = "";
                loadedName = string.IsNullOrWhiteSpace(displayName) ? "Pano Görüntüsü" : displayName;
                return true;
            }
            catch (Exception err)
            {
                Logger.Warn(err, "Bitmap on-yuklenemedi");
                return false;
            }
        }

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
                    case "close":
                        CloseRequested?.Invoke(this, EventArgs.Empty);
                        return null;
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
            var dict = new Dictionary<string, object>
            {
                { "type", "state" },
                { "hasImage", loadedImage != null },
                { "defaultMode", DeviceProfile.SelectedDevice == DeviceSelection.Plotter ? "vector" : "engrave" },
                { "device", new Dictionary<string, object> {
                    { "name", DeviceProfile.GetSelectedDeviceName() },
                    { "toolDiameter", DeviceProfile.GetActualToolDiameter() } } }
            };

            if (loadedImage != null)
            {
                double aspect = loadedImage.Width > 0 ? (double)loadedImage.Height / loadedImage.Width : 1.0;
                dict["initialImage"] = new Dictionary<string, object>
                {
                    { "name", loadedName },
                    { "width", loadedImage.Width },
                    { "height", loadedImage.Height },
                    { "suggestedHeightMm", Math.Round(100.0 * aspect, 1) },
                    { "preview", DataUri(loadedImage) }
                };
            }
            return dict;
        }

        private Dictionary<string, object> OpenImage()
        {
            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Filter = "Görüntü (*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif)|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff|Tüm dosyalar|*.*";
                if (dialog.ShowDialog() != DialogResult.OK)
                    return new Dictionary<string, object> { { "type", "opened" }, { "ok", false } };

                if (!LoadExternalFile(dialog.FileName))
                    return Failed("görüntü açılamadı");

                double aspect = loadedImage.Width > 0 ? (double)loadedImage.Height / loadedImage.Width : 1.0;
                return new Dictionary<string, object>
                {
                    { "type", "opened" },
                    { "ok", true },
                    { "name", loadedName },
                    { "width", loadedImage.Width },
                    { "height", loadedImage.Height },
                    { "suggestedHeightMm", Math.Round(100.0 * aspect, 1) },
                    { "preview", DataUri(loadedImage) }
                };
            }
        }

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

            string mode = Text(Get(p, "mode"), Flag(p, "relief", false) ? "relief" : "engrave");
            if (mode == "vector")
            {
                return GenerateVectorContour(p);
            }

            LastWasVector = false;
            ImageGeneratorRequest request = BuildRequest(p);

            ImageGenerator.Preprocess(request, "web");

            short[,] toolMap = null;
            ImageGenerator.GenerateResultImageGray(ref toolMap);

            request.ResultImage = ImageGenerator.ResultImage;
            request.AdjustedImage = ImageGenerator.AdjustedImage;
            request.ResultToolNrArray = toolMap ?? ImageGenerator.ResultToolNrArray;

            if (mode == "relief" || Flag(p, "relief", false))
                ImageGenerator.GenerateHeight(request, request.PixelArt);
            else
                ImageGenerator.GenerateHorizontal(request, false, request.PixelArt);

            string gcode = ImageGenerator.ImageGCode ?? "";
            if (gcode.Length == 0) return Failed("üretim boş sonuç verdi");

            lastGeneratedCode = gcode;
            Generated?.Invoke(this, EventArgs.Empty);

            if (Flag(p, "closeAfter", false))
                CloseRequested?.Invoke(this, EventArgs.Empty);

            return new Dictionary<string, object> {
                { "type", "generated" }, { "ok", true },
                { "lines", gcode.Split('\n').Length } };
        }

        private Dictionary<string, object> GenerateVectorContour(Dictionary<string, object> p)
        {
            LastWasVector = true;
            ImageGeneratorRequest req = BuildRequest(p);
            ImageGenerator.Preprocess(req, "web");
            Bitmap sourceBmp = ImageGenerator.ResultImage ?? ImageGenerator.AdjustedImage ?? loadedImage;

            var s = Properties.Settings.Default;
            bool prevSetWidth = s.importVectorizeSetWidthOfImage;
            decimal prevWidth = s.importPDNWidth;
            bool prevPotrace = s.importVectorizeAlgorithmPoTrace;
            bool prevAuto = s.importVectorizeAutomatic;
            decimal prevThreshold = s.importVectorizeThreshold;

            string tempPng = Path.Combine(Path.GetTempPath(), "grblplotter-webvec-" + Guid.NewGuid().ToString("N") + ".png");
            try
            {
                s.importVectorizeSetWidthOfImage = true;
                s.importPDNWidth = Math.Max(1m, Dec(p, "width", 100m));
                s.importVectorizeAlgorithmPoTrace = true;
                s.importVectorizeAutomatic = !Flag(p, "blackWhite", false);
                int bw = (int)Num(p, "bwThreshold", 128);
                s.importVectorizeThreshold = Math.Max(1m, Math.Min(99m, Math.Round(bw * 100m / 255m, 0)));

                using (var clone = new Bitmap(sourceBmp))
                {
                    clone.Save(tempPng, ImageFormat.Png);
                }

                GCodeFromPDNJson.ConvertFromFile(tempPng, null, null);
                string gcode = Graphic.GCode != null ? Graphic.GCode.ToString() : "";
                if (string.IsNullOrWhiteSpace(gcode))
                    return Failed("vektör kontur bulunamadı — parlaklık veya S/B eşiğini değiştirip tekrar deneyin");

                lastGeneratedCode = gcode;
                Generated?.Invoke(this, EventArgs.Empty);

                if (Flag(p, "closeAfter", false))
                    CloseRequested?.Invoke(this, EventArgs.Empty);

                return new Dictionary<string, object>
                {
                    { "type", "generated" },
                    { "ok", true },
                    { "lines", gcode.Split('\n').Length }
                };
            }
            finally
            {
                s.importVectorizeSetWidthOfImage = prevSetWidth;
                s.importPDNWidth = prevWidth;
                s.importVectorizeAlgorithmPoTrace = prevPotrace;
                s.importVectorizeAutomatic = prevAuto;
                s.importVectorizeThreshold = prevThreshold;
                try { if (File.Exists(tempPng)) File.Delete(tempPng); } catch { }
            }
        }

        private ImageGeneratorRequest BuildRequest(Dictionary<string, object> p)
        {
            string mode = Text(Get(p, "mode"), Flag(p, "relief", false) ? "relief" : "engrave");
            bool isRelief = (mode == "relief") || Flag(p, "relief", false);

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
                BlackWhiteEnable = Flag(p, "blackWhite", mode == "vector"),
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

                StartGrayZ = isRelief,
                StartGrayS = !isRelief,
                LaserOnly = !isRelief,
                EngravingLine = true,
                EngravingPattern1 = true,
                Outline = Flag(p, "outline", true),
                Fill = Flag(p, "fill", true),

                GrayValueMap = FullGrayMap(),
                LogEnable = false
            };

            return request;
        }

        private static List<GrayProp> FullGrayMap()
        {
            List<GrayProp> map = new List<GrayProp>();
            for (int i = 0; i <= 255; i++) map.Add(new GrayProp((byte)i, 1));
            return map;
        }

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
            return p != null && p.TryGetValue(key, out value) ? value : null;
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
            return double.TryParse(Text(raw).Replace(',', '.'), NumberStyles.Float,
                                   CultureInfo.InvariantCulture, out parsed) ? parsed : fallback;
        }

        private static decimal Dec(Dictionary<string, object> p, string key, decimal fallback)
        {
            object raw = Get(p, key);
            if (raw == null) return fallback;
            decimal parsed;
            return decimal.TryParse(Text(raw).Replace(',', '.'), NumberStyles.Float,
                                    CultureInfo.InvariantCulture, out parsed) ? parsed : fallback;
        }

        public void Dispose()
        {
            loadedImage?.Dispose();
            loadedImage = null;
        }
    }
}
