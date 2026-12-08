/*  Web barkod ekrani ile BarcodeGenerator arasindaki kopru.
 *
 *  TextBridge ile ayni kalip: sayfa istek gonderiyor, motor Graphic.GCode'u
 *  dolduruyor, MainForm eski formla AYNI isleyiciden ekliyor.
 *
 *  KODLAMA BURADA, MOTORDA DEGIL. BarcodeLib ve QRCoder uygulamada duruyor
 *  (BarcodeLib vendored - CLAUDE.md, degismez #3). Kopru metni kodlayip motora
 *  bit dizisi / hazir Bitmap veriyor. Sinir vendoring'in zaten cizdigi yerde.
 *
 *  LOGO TASINMADI. Eski formda QR'in ortasina bir gorsel konabiliyor
 *  (pictureBox3.Image). Gorseli koprunun oteki tarafina gecirmek ayri bir
 *  yetenek - dosya secici + goruntu aktarimi. Eski form duruyor, yani ozellik
 *  uygulamadan KAYBOLMUYOR; yalnizca bu ekranda yok.
 *
 *  DIKKAT - KULTUR: sayfadan gelen sayilar nokta ondalikli. Donusum her yerde
 *  InvariantCulture (CLAUDE.md, degismez #4).
 */

using QRCoder;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Web.Script.Serialization;

namespace GrblPlotter.WebUI
{
    internal sealed class BarcodeBridge
    {
        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();

        /// <summary>Uretim bitti, G-code Graphic.GCode icinde hazir.</summary>
        public event EventHandler Generated;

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

                case "generate1d":
                    return js.Serialize(Generate1D(Payload(msg)));

                case "generate2d":
                    return js.Serialize(Generate2D(Payload(msg)));

                default:
                    return null;
            }
        }

        private static Dictionary<string, object> Payload(Dictionary<string, object> msg)
        {
            object request;
            msg.TryGetValue("request", out request);
            return request as Dictionary<string, object>;
        }

        /// <summary>Acilista sayfanin ihtiyaci: barkod turleri ve kayitli degerler.</summary>
        private static Dictionary<string, object> BuildState()
        {
            Properties.Settings s = Properties.Settings.Default;

            return new Dictionary<string, object>
            {
                { "type", "state" },
                { "barcodeTypes", Enum.GetNames(typeof(BarcodeCreation.TYPE)) },
                { "values", new Dictionary<string, object> {
                    { "barcodeType", s.importBarcode1DName },
                    { "text1d", s.importBarcode1DText },
                    { "height1d", (double)s.importBarcode1DHeight },
                    { "scanGap1d", (double)s.importBarcode1DScanGap },
                    { "lineWidth1d", (int)s.importBarcode1DLines },
                    { "text2d", s.importBarcode2DText },
                    { "url2d", s.importBarcode2DURL },
                    { "wlanSsid", s.importBarcode2DWlanSSID },
                    { "wlanPass", s.importBarcode2DWlanPass },
                    { "scanGap2d", (double)s.importBarcode2DScanGap },
                    { "pixelsPerModule", (int)s.importBarcode2DLines },
                    { "border2d", s.importBarcode2DBorder } } },
                { "layers", GeneratorLayerHelper.BuildLayersPayload() },
                { "toolCatalog", GeneratorLayerHelper.BuildToolCatalogPayload() }
            };
        }

        /* ---- 1D ---- */

        private Dictionary<string, object> Generate1D(Dictionary<string, object> p)
        {
            if (p == null) return Failed("istek bos");

            string text = Text(Get(p, "text"));
            if (string.IsNullOrEmpty(text)) return Failed("metin bos");

            BarcodeCreation.TYPE type;
            try { type = (BarcodeCreation.TYPE)Enum.Parse(typeof(BarcodeCreation.TYPE), Text(Get(p, "barcodeType"))); }
            catch (Exception err) { Logger.Warn(err, "Bilinmeyen barkod turu"); return Failed("bilinmeyen barkod turu"); }

            BarcodeCreation.Barcode encoder = new BarcodeCreation.Barcode();
            try { encoder.Encode(type, text); }
            catch (Exception err)
            {
                Logger.Warn(err, "Barkod kodlanamadi");
                return Failed(err.Message);
            }

            /* Kodlayici hatayi ISTISNA ile bildirmiyor, bayrakla. Kontrol edilmezse
             * bos bir barkod uretilir ve kullanici sebebini goremez. */
            if (encoder.GetError)
                return Failed("bu tur bu metni kodlayamiyor");

            Barcode1DRequest request = new Barcode1DRequest
            {
                EncodedBits = encoder.EncodedValue,
                BarcodeType = encoder.EncodedType.ToString(),
                Text = text,
                Height = Number(p, "height", 10),
                ScanGap = Number(p, "scanGap", 0.25),
                LineWidth = (int)Number(p, "lineWidth", 1)
            };

            Save1D(p, text, request);

            double width = BarcodeGenerator.Create1D(request);
            return Done(width, p);
        }

        private static void Save1D(Dictionary<string, object> p, string text, Barcode1DRequest request)
        {
            Properties.Settings s = Properties.Settings.Default;
            s.importBarcode1DName = Text(Get(p, "barcodeType"));
            s.importBarcode1DText = text;
            s.importBarcode1DHeight = (decimal)request.Height;
            s.importBarcode1DScanGap = (decimal)request.ScanGap;
            s.importBarcode1DLines = request.LineWidth;
        }

        /* ---- 2D ---- */

        private Dictionary<string, object> Generate2D(Dictionary<string, object> p)
        {
            if (p == null) return Failed("istek bos");

            string payload;
            try { payload = BuildPayload(p); }
            catch (Exception err) { Logger.Warn(err, "QR yuku kurulamadi"); return Failed(err.Message); }

            if (string.IsNullOrEmpty(payload)) return Failed("icerik bos");

            int pixels = (int)Number(p, "pixelsPerModule", 5);

            Save2D(p, pixels);

            using (QRCodeGenerator generator = new QRCodeGenerator())
            using (QRCodeData data = generator.CreateQrCode(payload, QRCodeGenerator.ECCLevel.Q))
            using (QRCode code = new QRCode(data))
            using (Bitmap image = code.GetGraphic(pixels))
            {
                double width = BarcodeGenerator.Create2D(new Barcode2DRequest
                {
                    Image = image,
                    Text = payload,
                    ScanGap = Number(p, "scanGap", 0.25),
                    Border = Flag(p, "border", false)
                });

                return Done(width, p);
            }
        }

        /// <summary>
        /// QR icerigi. Uc bicim var ve ikisi duz metin DEGIL: URL ve WiFi
        /// QRCoder'in kendi yuk bicimlerine cevriliyor, cunku telefon kamerasi
        /// onlari taniyip baglantiyi/agi actiriyor - duz metin olarak yazilsa
        /// yalnizca metin gorunurdu.
        /// </summary>
        private static string BuildPayload(Dictionary<string, object> p)
        {
            switch (Text(Get(p, "payload"), "text"))
            {
                case "url":
                    return new PayloadGenerator.Url(Text(Get(p, "url"))).ToString();

                case "wifi":
                    {
                        PayloadGenerator.WiFi.Authentication auth =
                            PayloadGenerator.WiFi.Authentication.nopass;
                        string mode = Text(Get(p, "wlanAuth"), "nopass");
                        if (mode == "wpa") auth = PayloadGenerator.WiFi.Authentication.WPA;
                        else if (mode == "wep") auth = PayloadGenerator.WiFi.Authentication.WEP;

                        return new PayloadGenerator.WiFi(
                            Text(Get(p, "wlanSsid")), Text(Get(p, "wlanPass")),
                            auth, Flag(p, "wlanHidden", false)).ToString();
                    }

                default:
                    return Text(Get(p, "text"));
            }
        }

        private static void Save2D(Dictionary<string, object> p, int pixels)
        {
            Properties.Settings s = Properties.Settings.Default;
            s.importBarcode2DText = Text(Get(p, "text"));
            s.importBarcode2DURL = Text(Get(p, "url"));
            s.importBarcode2DWlanSSID = Text(Get(p, "wlanSsid"));
            s.importBarcode2DWlanPass = Text(Get(p, "wlanPass"));
            s.importBarcode2DScanGap = (decimal)Number(p, "scanGap", 0.25);
            s.importBarcode2DLines = pixels;
            s.importBarcode2DBorder = Flag(p, "border", false);
        }

        /* ---- ortak ---- */

        private Dictionary<string, object> Done(double width, Dictionary<string, object> p = null)
        {
            ToolProperty targetTool = null;
            if (p != null)
            {
                int targetToolNr = (int)Number(p, "targetToolNr", 0);
                string newToolType = Text(Get(p, "newToolType"), "pen");
                targetTool = GeneratorLayerHelper.ResolveOrCreateTool(targetToolNr, newToolType, out _);
                if (targetTool != null && Graphic.GCode != null)
                {
                    string retagged = GeneratorLayerHelper.RetagGCodeForTool(Graphic.GCode.ToString(), targetTool);
                    Graphic.GCode.Clear();
                    Graphic.GCode.Append(retagged);
                }
            }

            int lines = Graphic.GCode != null ? Graphic.GCode.ToString().Split('\n').Length : 0;
            Generated?.Invoke(this, EventArgs.Empty);

            return new Dictionary<string, object> {
                { "type", "generated" }, { "ok", true },
                { "lines", lines }, { "width", width },
                { "layers", GeneratorLayerHelper.BuildLayersPayload() },
                { "selectedToolNr", targetTool != null ? (int)targetTool.ToolNr : 0 } };
        }

        private static Dictionary<string, object> Failed(string reason)
        {
            return new Dictionary<string, object> {
                { "type", "generated" }, { "ok", false }, { "reason", reason } };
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
