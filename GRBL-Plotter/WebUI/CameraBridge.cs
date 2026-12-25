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
        public string DetectDiagText { get; set; } = "";

        public string MountText { get; set; } = "";
        public IList<string> Mounts { get; set; } = new List<string> { "Sabit Kamera", "XY Başlıkta", "XYZ Başlıkta" };
        public int MountIndex { get; set; }
        public double RotationDeg { get; set; }
        public double ScalingPxPerMm { get; set; } = 1.0;
        public bool OverlayGraphics { get; set; } = true;
        public string StatusHint { get; set; } = "";

        /// <summary>
        /// Kalibrasyon bolumu gorunur mu. Varsayilan KAPALI: ekranin sade
        /// olmasinin bedeli, nadir kullanilan seyin bir tik uzakta olmasi.
        /// </summary>
        public bool Advanced { get; set; }

        /* ---- Faz 1 + Faz 2: N-Nokta Vision Registration, Ofset & Sanal Tabla ---- */
        public string RegMode { get; set; } = "similarity"; // "placement" | "similarity" | "linear_affine" | "full_compensation" | "register_curve"
        public string MarkGeometry { get; set; } = "circle"; // "circle" | "donut" | "cross" | "edge"
        public double ExpectedMarkDiameterMm { get; set; } = 6.0;
        public double MaxSegmentMm { get; set; } = 5.0;
        public double ToolOffsetX { get; set; }
        public double ToolOffsetY { get; set; }
        public int OffsetTeachStage { get; set; } // 0 = bos, 1 = bicak noktasi alindi
        public int DesignMarkCount { get; set; }
        public string DesignMarksText { get; set; } = "Henüz işaret yok";
        public IList<Dictionary<string, object>> DesignMarks { get; set; } = new List<Dictionary<string, object>>();
        public double MarkerX { get; set; }
        public double MarkerY { get; set; }
        public bool AlignRunning { get; set; }
        public bool WaitingManualMark { get; set; }
        public int ActiveMarkIndex { get; set; }
        public int MeasuredMarkCount { get; set; }
        public bool MachineConnected { get; set; }
        public double WorkPosX { get; set; }
        public double WorkPosY { get; set; }
        public string AlignStatus { get; set; } = "";
        public bool HasAlignResult { get; set; }
        public double ResultOffsetX { get; set; }
        public double ResultOffsetY { get; set; }
        public double ResultAngleDeg { get; set; }
        public double ResultScalePct { get; set; }
        public double ResultScaleXPct { get; set; }
        public double ResultScaleYPct { get; set; }
        public double ResultShearDeg { get; set; }
        public int ResultTriangleCount { get; set; }
        public double ResultMaxResidualMm { get; set; }
        public IList<string> ResultWarnings { get; set; } = new List<string>();
        public bool VirtualSheetEnabled { get; set; }
        public double VirtualOffsetX { get; set; } = 3.5;
        public double VirtualOffsetY { get; set; } = -2.0;
        public double VirtualAngleDeg { get; set; } = 2.8;
        public double VirtualScale { get; set; } = 1.012;
        public double VirtualScaleY { get; set; } = 0.0;
        public double VirtualShearDeg { get; set; } = 0.0;
        public double VirtualCornerBowMm { get; set; } = 0.0;

        /* ---- Basit Operator Modu (Zund Akisi): Katlanir Ayarlar + Oto-Baslat ---- */
        public bool BasicMode { get; set; }
        public bool SettingsExpanded { get; set; }
        public bool AutoApplyAndStart { get; set; } = true;
        public bool SpiralSearchEnabled { get; set; }
        public bool VacuumActive { get; set; }

        /* ---- Kopru yalnizca haber verir; uygulamak formun isi ---- */

        public event EventHandler<string> StateChanged;
        public event EventHandler<bool> ShapeDetectionRequested;
        public event EventHandler<bool> ShowFilterRequested;
        public event EventHandler<bool> SimulateRequested;
        public event EventHandler<int> PresetRequested;
        public event EventHandler<int> DeviceRequested;
        public event EventHandler<bool> AdvancedRequested;
        public event EventHandler GoToShapeRequested;
        public event EventHandler<int> MountRequested;
        public event EventHandler<double> RotationRequested;
        public event EventHandler<double> ScalingRequested;
        public event EventHandler<bool> OverlayRequested;
        public event EventHandler TeachCrosshairRequested;
        public event EventHandler<string> RegModeRequested;
        public event EventHandler<string> MarkGeometryRequested;
        public event EventHandler<double> MarkDiameterRequested;
        public event EventHandler<double> MaxSegmentRequested;
        public event EventHandler<Tuple<double, double>> CameraJogRequested;
        public event EventHandler<Tuple<double, double, bool>> CameraJogHoldRequested;
        public event EventHandler CameraJogCancelRequested;
        public event EventHandler CameraGotoZeroRequested;
        public event EventHandler StartFromHereRequested;
        public event EventHandler MarkCurrentPointRequested;
        public event EventHandler<Tuple<double, double>> ToolOffsetRequested;
        public event EventHandler TeachOffsetToolRequested;
        public event EventHandler TeachOffsetCameraRequested;
        public event EventHandler AutoMarksRequested;
        public event EventHandler<int> AutoMarksCountRequested;
        public event EventHandler AddSelectedMarkRequested;
        public event EventHandler<int> RemoveMarkRequested;
        public event EventHandler DetectCircleMarksRequested;
        public event EventHandler ClearMarksRequested;
        public event EventHandler<VirtualSheetConfig> VirtualSheetRequested;
        public event EventHandler Start2PointAlignRequested;
        public event EventHandler Stop2PointAlignRequested;
        public event EventHandler ApplyRegistrationRequested;
        public event EventHandler<bool> SettingsExpandedRequested;
        public event EventHandler<bool> AutoApplyAndStartRequested;
        public event EventHandler<bool> SpiralSearchRequested;
        public event EventHandler ToggleVacuumRequested;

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
                case "selectMount":
                    {
                        int count = Mounts != null ? Mounts.Count : 0;
                        int i = Index(msg, count);
                        if (i < 0) return Serialize(Failed("gecersiz montaj tipi"));
                        MountRequested?.Invoke(this, i);
                        break;
                    }
                case "setRotation":
                    {
                        double deg;
                        if (!TryDouble(msg, out deg) || deg < -360 || deg > 360)
                            return Serialize(Failed("gecersiz aci"));
                        RotationRequested?.Invoke(this, deg);
                        break;
                    }
                case "setScaling":
                    {
                        double sc;
                        if (!TryDouble(msg, out sc) || sc <= 0.001 || sc > 10000)
                            return Serialize(Failed("gecersiz olcek"));
                        ScalingRequested?.Invoke(this, sc);
                        break;
                    }
                case "overlayGraphics":
                    OverlayRequested?.Invoke(this, Flag(msg));
                    break;
                case "teachCrosshair":
                    TeachCrosshairRequested?.Invoke(this, EventArgs.Empty);
                    break;
                case "setRegMode":
                    {
                        string raw = Text(Get(msg, "value")).ToLowerInvariant();
                        string m;
                        switch (raw)
                        {
                            case "placement":
                            case "similarity":
                            case "linear_affine":
                            case "full_compensation":
                            case "register_curve":
                                m = raw;
                                break;
                            default:
                                m = "similarity";
                                break;
                        }
                        RegModeRequested?.Invoke(this, m);
                        break;
                    }
                case "setMarkGeometry":
                    {
                        string raw = Text(Get(msg, "value")).ToLowerInvariant();
                        string g = (raw == "donut" || raw == "cross" || raw == "edge") ? raw : "circle";
                        MarkGeometryRequested?.Invoke(this, g);
                        break;
                    }
                case "setMarkDiameter":
                    {
                        double diam;
                        if (!TryDouble(msg, out diam) || diam < 0 || diam > 100)
                            return Serialize(Failed("gecersiz regmark capi"));
                        MarkDiameterRequested?.Invoke(this, diam);
                        break;
                    }
                case "cameraJog":
                    {
                        double dx = Math.Max(-200.0, Math.Min(200.0, TryKeyDouble(msg, "dx", 0)));
                        double dy = Math.Max(-200.0, Math.Min(200.0, TryKeyDouble(msg, "dy", 0)));
                        if (Math.Abs(dx) > 0.0001 || Math.Abs(dy) > 0.0001)
                            CameraJogRequested?.Invoke(this, Tuple.Create(dx, dy));
                        break;
                    }
                case "cameraJogHold":
                    {
                        double vx = Math.Max(-1.0, Math.Min(1.0, TryKeyDouble(msg, "vx", 0)));
                        double vy = Math.Max(-1.0, Math.Min(1.0, TryKeyDouble(msg, "vy", 0)));
                        bool boost = FlagKey(msg, "boost");
                        CameraJogHoldRequested?.Invoke(this, Tuple.Create(vx, vy, boost));
                        return null;
                    }
                case "cameraJogCancel":
                    CameraJogCancelRequested?.Invoke(this, EventArgs.Empty);
                    return null;
                case "cameraGotoZero":
                    CameraGotoZeroRequested?.Invoke(this, EventArgs.Empty);
                    break;
                case "startFromHere":
                    StartFromHereRequested?.Invoke(this, EventArgs.Empty);
                    break;
                case "markCurrentPoint":
                    MarkCurrentPointRequested?.Invoke(this, EventArgs.Empty);
                    break;
                case "setMaxSegment":
                    {
                        double seg;
                        if (!TryDouble(msg, out seg) || seg < 0 || seg > 100)
                            return Serialize(Failed("gecersiz segment uzunlugu"));
                        MaxSegmentRequested?.Invoke(this, seg);
                        break;
                    }
                case "setToolOffset":
                    {
                        double ox = TryKeyDouble(msg, "x", ToolOffsetX);
                        double oy = TryKeyDouble(msg, "y", ToolOffsetY);
                        ToolOffsetRequested?.Invoke(this, Tuple.Create(ox, oy));
                        break;
                    }
                case "teachOffsetTool":
                    TeachOffsetToolRequested?.Invoke(this, EventArgs.Empty);
                    break;
                case "teachOffsetCamera":
                    TeachOffsetCameraRequested?.Invoke(this, EventArgs.Empty);
                    break;
                case "autoMarks":
                    AutoMarksRequested?.Invoke(this, EventArgs.Empty);
                    AutoMarksCountRequested?.Invoke(this, 2);
                    break;
                case "autoMarks4":
                    AutoMarksCountRequested?.Invoke(this, 4);
                    break;
                case "autoMarks6":
                    AutoMarksCountRequested?.Invoke(this, 6);
                    break;
                case "addSelectedMark":
                    AddSelectedMarkRequested?.Invoke(this, EventArgs.Empty);
                    break;
                case "removeMark":
                    {
                        int idx = Index(msg, DesignMarkCount);
                        if (idx < 0) return Serialize(Failed("gecersiz isaret dizini"));
                        RemoveMarkRequested?.Invoke(this, idx);
                        break;
                    }
                case "detectCircleMarks":
                    DetectCircleMarksRequested?.Invoke(this, EventArgs.Empty);
                    break;
                case "clearMarks":
                    ClearMarksRequested?.Invoke(this, EventArgs.Empty);
                    break;
                case "setVirtualSheet":
                    {
                        double sy = TryKeyDouble(msg, "scaleY", VirtualScaleY);
                        var cfg = new VirtualSheetConfig
                        {
                            Enabled = msg.ContainsKey("enabled") ? FlagKey(msg, "enabled") : VirtualSheetEnabled,
                            SheetOffsetX = TryKeyDouble(msg, "offsetX", VirtualOffsetX),
                            SheetOffsetY = TryKeyDouble(msg, "offsetY", VirtualOffsetY),
                            SheetAngleDeg = TryKeyDouble(msg, "angleDeg", VirtualAngleDeg),
                            SheetScale = Math.Max(0.8, Math.Min(1.2, TryKeyDouble(msg, "scale", VirtualScale))),
                            SheetScaleY = sy > 0.1 ? Math.Max(0.8, Math.Min(1.2, sy)) : 0.0,
                            SheetShearDeg = Math.Max(-15.0, Math.Min(15.0, TryKeyDouble(msg, "shearDeg", VirtualShearDeg))),
                            CornerBowMm = Math.Max(-15.0, Math.Min(15.0, TryKeyDouble(msg, "cornerBowMm", VirtualCornerBowMm))),
                            MarkGeometry = ParseGeometry(Text(Get(msg, "markGeometry")).Length > 0 ? Text(Get(msg, "markGeometry")) : MarkGeometry),
                            CameraToToolOffsetX = ToolOffsetX,
                            CameraToToolOffsetY = ToolOffsetY
                        };
                        VirtualSheetRequested?.Invoke(this, cfg);
                        break;
                    }
                case "start2PointAlign":
                    Start2PointAlignRequested?.Invoke(this, EventArgs.Empty);
                    break;
                case "stop2PointAlign":
                    Stop2PointAlignRequested?.Invoke(this, EventArgs.Empty);
                    break;
                case "applyRegistration":
                    if (!HasAlignResult) return Serialize(Failed("once hizalama calistirin"));
                    ApplyRegistrationRequested?.Invoke(this, EventArgs.Empty);
                    break;
                case "toggleSettings":
                    {
                        bool exp = msg.ContainsKey("value") ? Flag(msg) : !SettingsExpanded;
                        SettingsExpanded = exp;
                        SettingsExpandedRequested?.Invoke(this, exp);
                        break;
                    }
                case "setAutoStart":
                    {
                        bool on = Flag(msg);
                        AutoApplyAndStart = on;
                        AutoApplyAndStartRequested?.Invoke(this, on);
                        break;
                    }
                case "setSpiralSearch":
                    {
                        bool on = Flag(msg);
                        SpiralSearchEnabled = on;
                        SpiralSearchRequested?.Invoke(this, on);
                        break;
                    }
                case "toggleVacuum":
                    ToggleVacuumRequested?.Invoke(this, EventArgs.Empty);
                    break;
            }

            return Serialize(BuildState());
        }

        private static RegMarkGeometry ParseGeometry(string s)
        {
            switch ((s ?? "").ToLowerInvariant())
            {
                case "donut": return RegMarkGeometry.Donut;
                case "cross": return RegMarkGeometry.Cross;
                case "edge": return RegMarkGeometry.Edge;
                default: return RegMarkGeometry.Circle;
            }
        }

        private static readonly string[] KnownActions =
        {
            "shapeDetection", "showFilter", "simulate", "advanced",
            "selectPreset", "selectDevice", "goToShape",
            "selectMount", "setRotation", "setScaling", "overlayGraphics", "teachCrosshair",
            "setRegMode", "setMarkGeometry", "setMarkDiameter", "setMaxSegment",
            "cameraJog", "cameraJogHold", "cameraJogCancel", "cameraGotoZero", "startFromHere", "markCurrentPoint",
            "setToolOffset", "teachOffsetTool", "teachOffsetCamera",
            "autoMarks", "autoMarks4", "autoMarks6", "addSelectedMark", "removeMark", "detectCircleMarks", "clearMarks", "setVirtualSheet",
            "start2PointAlign", "stop2PointAlign", "applyRegistration",
            "toggleSettings", "setAutoStart", "setSpiralSearch", "toggleVacuum"
        };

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
                { "detectDiagText", DetectDiagText ?? "" },
                { "advanced", Advanced },
                { "mount", MountText ?? "" },
                { "mounts", Mounts ?? new List<string>() },
                { "mountIndex", MountIndex },
                { "rotationDeg", RotationDeg },
                { "scalingPxPerMm", ScalingPxPerMm },
                { "overlayGraphics", OverlayGraphics },
                { "statusHint", StatusHint ?? "" },
                { "regMode", RegMode ?? "similarity" },
                { "markGeometry", MarkGeometry ?? "circle" },
                { "expectedMarkDiameterMm", Math.Round(ExpectedMarkDiameterMm, 2) },
                { "maxSegmentMm", Math.Round(MaxSegmentMm, 2) },
                { "toolOffsetX", Math.Round(ToolOffsetX, 2) },
                { "toolOffsetY", Math.Round(ToolOffsetY, 2) },
                { "offsetTeachStage", OffsetTeachStage },
                { "designMarkCount", DesignMarkCount },
                { "designMarksText", DesignMarksText ?? "" },
                { "designMarks", DesignMarks ?? new List<Dictionary<string, object>>() },
                { "markerX", Math.Round(MarkerX, 2) },
                { "markerY", Math.Round(MarkerY, 2) },
                { "alignRunning", AlignRunning },
                { "waitingManualMark", WaitingManualMark },
                { "activeMarkIndex", ActiveMarkIndex },
                { "measuredMarkCount", MeasuredMarkCount },
                { "machineConnected", MachineConnected },
                { "workPosX", Math.Round(WorkPosX, 2) },
                { "workPosY", Math.Round(WorkPosY, 2) },
                { "alignStatus", AlignStatus ?? "" },
                { "hasAlignResult", HasAlignResult },
                { "resultOffsetX", Math.Round(ResultOffsetX, 2) },
                { "resultOffsetY", Math.Round(ResultOffsetY, 2) },
                { "resultAngleDeg", Math.Round(ResultAngleDeg, 3) },
                { "resultScalePct", Math.Round(ResultScalePct, 2) },
                { "resultScaleXPct", Math.Round(ResultScaleXPct, 2) },
                { "resultScaleYPct", Math.Round(ResultScaleYPct, 2) },
                { "resultShearDeg", Math.Round(ResultShearDeg, 3) },
                { "resultTriangleCount", ResultTriangleCount },
                { "resultMaxResidualMm", Math.Round(ResultMaxResidualMm, 3) },
                { "resultWarnings", ResultWarnings ?? new List<string>() },
                { "virtualSheetEnabled", VirtualSheetEnabled },
                { "virtualOffsetX", Math.Round(VirtualOffsetX, 2) },
                { "virtualOffsetY", Math.Round(VirtualOffsetY, 2) },
                { "virtualAngleDeg", Math.Round(VirtualAngleDeg, 2) },
                { "virtualScale", Math.Round(VirtualScale, 4) },
                { "virtualScaleY", Math.Round(VirtualScaleY, 4) },
                { "virtualShearDeg", Math.Round(VirtualShearDeg, 2) },
                { "virtualCornerBowMm", Math.Round(VirtualCornerBowMm, 2) },
                { "basicMode", BasicMode },
                { "settingsExpanded", SettingsExpanded },
                { "autoApplyAndStart", AutoApplyAndStart },
                { "spiralSearchEnabled", SpiralSearchEnabled },
                { "vacuumActive", VacuumActive },
                { "refOriginX", Math.Round((double)Properties.Settings.Default.importGraphicOffsetOriginX, 2) },
                { "refOriginY", Math.Round((double)Properties.Settings.Default.importGraphicOffsetOriginY, 2) }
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
            return FlagKey(msg, "value");
        }

        private static bool FlagKey(Dictionary<string, object> msg, string key)
        {
            object raw = Get(msg, key);
            if (raw is bool) return (bool)raw;
            return string.Equals(Text(raw), "true", StringComparison.OrdinalIgnoreCase);
        }

        private static double TryKeyDouble(Dictionary<string, object> msg, string key, double fallback)
        {
            object raw = Get(msg, key);
            if (raw == null) return fallback;
            if (raw is double d && !double.IsNaN(d) && !double.IsInfinity(d)) return d;
            if (raw is int i) return i;
            if (raw is decimal dec) return (double)dec;
            string s = Text(raw).Replace(',', '.');
            return double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double v)
                && !double.IsNaN(v) && !double.IsInfinity(v) ? v : fallback;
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

        private static bool TryDouble(Dictionary<string, object> msg, out double val)
        {
            val = 0;
            object raw = Get(msg, "value");
            if (raw == null) return false;
            if (raw is double) { val = (double)raw; return !double.IsNaN(val) && !double.IsInfinity(val); }
            if (raw is int) { val = (int)raw; return true; }
            if (raw is decimal) { val = (double)(decimal)raw; return true; }
            string s = Text(raw).Replace(',', '.');
            return double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out val)
                   && !double.IsNaN(val) && !double.IsInfinity(val);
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
