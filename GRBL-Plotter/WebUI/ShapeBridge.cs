/*  Web sekil ekrani ile ShapeGenerator arasindaki kopru.
 *
 *  TEXT/BARCODE'DAN FARKI: bu ureteC Graphic boru hattina yazmiyor, G-code'u
 *  DONDURUYOR ve onizleme yolunu ShapeGenerator.PathBackground'a kuruyor. O yuzden
 *  kopru sonucu tutuyor ve MainForm ikisini birden aliyor.
 *
 *  DIKKAT - KULTUR: sayfadan gelen sayilar nokta ondalikli, donusum
 *  InvariantCulture ile (CLAUDE.md, degismez #4). Alanlar decimal cunku motor
 *  decimal bekliyor - double'a cevirip geri donmek gereksiz yuvarlama riski.
 */

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Web.Script.Serialization;

namespace GrblPlotter.WebUI
{
    internal sealed class ShapeBridge
    {
        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();

        /// <summary>Uretim bitti; <see cref="LastGCode"/> hazir.</summary>
        public event EventHandler Generated;

        /// <summary>Son uretilen G-code. MainForm bunu onizleme yoluyla birlikte ekliyor.</summary>
        public string LastGCode { get; private set; } = "";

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

                case "generate":
                    {
                        object request;
                        msg.TryGetValue("request", out request);
                        return js.Serialize(Generate(request as Dictionary<string, object>));
                    }

                default:
                    return null;
            }
        }

        private static Dictionary<string, object> BuildState()
        {
            Properties.Settings s = Properties.Settings.Default;

            return new Dictionary<string, object>
            {
                { "type", "state" },
                { "values", new Dictionary<string, object> {
                    { "toolDiameter", (double)s.createShapeToolDiameter },
                    { "toolOverlap", (double)s.createShapeToolOverlap },
                    { "feedXY", (double)s.createShapeToolFeedXY },
                    { "feedZ", (double)s.createShapeToolFeedZ },
                    { "spindleSpeed", (double)s.createShapeToolSpindleSpeed },
                    { "zStep", (double)s.createShapeToolZStep },
                    { "zDown", (double)s.importGCZDown },
                    { "sizeX", (double)s.createShapeX },
                    { "sizeY", (double)s.createShapeY },
                    { "cornerRadius", (double)s.createShapeR },
                    { "roundZRadius", (double)s.createShapeRZRadius },
                    { "roundZWidth", (double)s.createShapeRZWidth },
                    { "roundZStep", (double)s.createShapeRZStep },
                    { "shape", s.createShapeType },          // 1 dikdortgen, 2 yuvarlak kose, 3 daire
                    { "toolpath", s.createShapeToolPath },   // 1 oyma, 2 disinda, 3 icinde
                    { "origin", s.createShapeOrigin },       // 1..9
                    { "moveToZero", s.createShapeMovo00 },
                    { "noZUp", s.createShapeNoZUp } } },
                { "device", new Dictionary<string, object> {
                    { "name", DeviceProfile.GetSelectedDeviceName() },
                    { "toolDiameter", DeviceProfile.GetActualToolDiameter() } } },
                { "layers", GeneratorLayerHelper.BuildLayersPayload() },
                { "toolCatalog", GeneratorLayerHelper.BuildToolCatalogPayload() }
            };
        }

        private Dictionary<string, object> Generate(Dictionary<string, object> p)
        {
            if (p == null) return Failed("istek bos");

            ShapeGeneratorRequest request;
            try { request = BuildRequest(p); }
            catch (Exception err)
            {
                Logger.Warn(err, "Istek cozulemedi");
                return Failed(err.Message);
            }

            Save(request);

            int targetToolNr = (int)Num(p, "targetToolNr", 0);
            string newToolType = Text(Get(p, "newToolType"), "drag_knife");
            ToolProperty targetTool = GeneratorLayerHelper.ResolveOrCreateTool(targetToolNr, newToolType, out _);
            if (targetTool != null)
            {
                request.TargetToolNr = targetTool.ToolNr;
                request.TargetToolName = targetTool.ToolName;
                request.TargetColorHex = GeneratorLayerHelper.ToHex6(targetTool.GroupColor);
                if (request.UseDeviceDefaults)
                {
                    request.UseDeviceDefaults = false;
                    request.ToolDiameter = (decimal)Math.Max(0.01f, targetTool.Plotter.Diameter);
                    request.FeedXY = (decimal)Math.Max(10f, targetTool.Plotter.FeedXY);
                    request.FeedZ = (decimal)Math.Max(10f, targetTool.Plotter.FeedZ);
                    request.ZDown = (decimal)targetTool.Plotter.FinalZ;
                }
            }

            LastGCode = ShapeGenerator.Create(request);
            if (string.IsNullOrEmpty(LastGCode))
                return Failed("uretim yapilamadi");

            Generated?.Invoke(this, EventArgs.Empty);

            return new Dictionary<string, object> {
                { "type", "generated" }, { "ok", true },
                { "lines", LastGCode.Split('\n').Length },
                { "layers", GeneratorLayerHelper.BuildLayersPayload() },
                { "selectedToolNr", targetTool != null ? (int)targetTool.ToolNr : 0 } };
        }

        /// <summary>
        /// Ayardaki id'ler 1-tabanli, motorun enum'lari 0-tabanli. Eslemeyi tek
        /// yerde tutmak, iki tarafta ayri ayri kaydirma hatasi yapma ihtimalini
        /// ortadan kaldiriyor.
        /// </summary>
        private static ShapeGeneratorRequest BuildRequest(Dictionary<string, object> p)
        {
            return new ShapeGeneratorRequest
            {
                Mode = ParseMode(Text(Get(p, "mode"), "shape")),

                UseDeviceDefaults = Flag(p, "useDeviceDefaults", true),
                ToolDiameter = Num(p, "toolDiameter", 1),
                ToolOverlap = Num(p, "toolOverlap", 80),
                FeedXY = Num(p, "feedXY", 500),
                FeedZ = Num(p, "feedZ", 100),
                SpindleSpeed = Num(p, "spindleSpeed", 1000),
                ZStep = Num(p, "zStep", 1),
                ZDown = Num(p, "zDown", -1),

                Toolpath = (ShapeToolpath)Clamp((int)Num(p, "toolpath", 1) - 1, 0, 2),
                Pocket = Flag(p, "pocket", false),
                NoZUp = Flag(p, "noZUp", false),
                MoveToZero = Flag(p, "moveToZero", false),
                Origin = Clamp((int)Num(p, "origin", 7), 1, 9),

                Shape = (ShapeKind)Clamp((int)Num(p, "shape", 1) - 1, 0, 2),
                SizeX = Num(p, "sizeX", 10),
                SizeY = Num(p, "sizeY", 10),
                CornerRadius = Num(p, "cornerRadius", 2),

                BevelRadius = Num(p, "bevelRadius", 2),
                BevelRound = Flag(p, "bevelRound", true),
                Corner1 = Flag(p, "corner1", false),
                Corner2 = Flag(p, "corner2", false),
                Corner3 = Flag(p, "corner3", false),
                Corner4 = Flag(p, "corner4", false),

                RoundZStep = Num(p, "roundZStep", 1),
                RoundZWidth = Num(p, "roundZWidth", 10),
                RoundZRadius = Num(p, "roundZRadius", 2),
                RoundZLeft = Flag(p, "roundZLeft", false),
                RoundZRight = Flag(p, "roundZRight", false),
                RoundZTop = Flag(p, "roundZTop", false),
                RoundZBottom = Flag(p, "roundZBottom", false)
            };
        }

        /// <summary>Eski formun SaveSettings'i ile ayni anahtarlar - iki ekran ayni ayarlari paylasiyor.</summary>
        private static void Save(ShapeGeneratorRequest r)
        {
            Properties.Settings s = Properties.Settings.Default;
            s.createShapeToolDiameter = r.ToolDiameter;
            s.createShapeToolZStep = r.ZStep;
            s.createShapeToolFeedXY = r.FeedXY;
            s.createShapeToolFeedZ = r.FeedZ;
            s.createShapeToolOverlap = r.ToolOverlap;
            s.createShapeToolSpindleSpeed = r.SpindleSpeed;
            s.createShapeX = r.SizeX;
            s.createShapeY = r.SizeY;
            s.createShapeR = r.CornerRadius;
            s.createShapeMovo00 = r.MoveToZero;
            s.createShapeNoZUp = r.NoZUp;
            s.createShapeRZRadius = r.RoundZRadius;
            s.createShapeRZWidth = r.RoundZWidth;
            s.createShapeRZStep = r.RoundZStep;
            s.createShapeType = (int)r.Shape + 1;
            s.importGCZDown = r.ZDown;
            s.createShapeToolPath = (int)r.Toolpath + 1;
            s.createShapeOrigin = r.Origin;
        }

        private static ShapeMode ParseMode(string name)
        {
            if (name == "bevel") return ShapeMode.Bevel;
            if (name == "roundz") return ShapeMode.RoundZ;
            return ShapeMode.Shape;
        }

        private static int Clamp(int value, int low, int high)
        {
            return value < low ? low : (value > high ? high : value);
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

        private static decimal Num(Dictionary<string, object> p, string key, decimal fallback)
        {
            object raw = Get(p, key);
            if (raw == null) return fallback;
            decimal parsed;
            return decimal.TryParse(Text(raw), NumberStyles.Float,
                                    CultureInfo.InvariantCulture, out parsed) ? parsed : fallback;
        }
    }
}
