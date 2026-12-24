/*  Sema Duzenleyici (Schema Editor) koprusu — Faz C.
 *
 *  Yeni sema olusturma (fabrika varsayilanlarindan temiz baslar) ve mevcut
 *  semayi duzenleme ekranlarinin ortak arka ucudur. Dort WebView2 dilimi
 *  (header, toolbar, left, right) tek bir SchemaEditorBridge ornegini paylasir.
 *
 *  tum sayisal donusumler InvariantCulture / StoredNumber ile yapilir (CLAUDE.md #4).
 */

using GrblPlotter.Helper;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

namespace GrblPlotter.WebUI
{
    internal sealed class SchemaTransformRequest
    {
        public string Action { get; set; }
        public double ValueX { get; set; }
        public double ValueY { get; set; }
        public int OriginCorner { get; set; }
    }

    internal sealed class SchemaEditorBridge
    {
        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();

        private readonly SchemaStore store;
        private readonly JavaScriptSerializer js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };

        public event EventHandler<string> StateChanged;
        public event EventHandler RegmarksChanged;
        public event EventHandler<ToolProperty> AssignSelectedFigureToRegmarkRequested;
        public event EventHandler<XyPoint> UnassignRegmarkFigureRequested;

        public Func<int> AutoDetectRegmarks { get; set; }
        public Func<XyPoint?> ReadSelectedCanvasPoint { get; set; }
        public bool HasManualRegmarkEdits { get; set; }
        public event EventHandler BrowseSourceFileRequested;
        public event EventHandler<string> OpenGeneratorRequested; // "text" | "barcode" | "shape" | "image"
        public event EventHandler ReimportRequested;
        public event EventHandler<SchemaTransformRequest> TransformRequested;
        public event EventHandler<string> ViewToggleRequested;    // "ruler" | "grid" | "penup" | "limits" | "fit"
        public event EventHandler<string> MachineCommandRequested; // test pen up/down/dot
        public event EventHandler<JobSchema> SchemaSaved;
        public event EventHandler Cancelled;
        public event EventHandler ConfirmDiscardRequested;
        public event EventHandler<string> PromptSaveAsRequested;
        public event EventHandler OpenToolDefaultsRequested;

        /// <summary>MainForm'dan guncel G-code metnini okur.</summary>
        public Func<string> ReadCurrentGCode { get; set; } = () => "";

        /// <summary>MainForm'dan 2D onizleme kucuk resmini (PNG) uretir.</summary>
        public Func<byte[]> CaptureThumbnailPng { get; set; } = () => null;

        /// <summary>MainForm'dan tahmini isleme suresini (saniye) okur.</summary>
        public Func<double> ReadEstimatedSeconds { get; set; } = () => 0;

        public string EditingSchemaId { get; private set; } = "";
        public string SchemaName { get; set; } = "Yeni Şema";
        public string Notes { get; set; } = "";
        public int DefaultCopies { get; set; } = 1;
        public int OriginCorner { get; set; } = 1;
        public bool ParkOnFinish { get; set; } = true;
        public bool VacuumEnabled { get; set; } = true;
        public bool BasicMode { get; set; }
        public string SourceFilePath { get; set; } = "";
        public string SourceTypeLabel { get; set; } = "";
        public bool IsDirty { get; set; }
        public string ViewTab { get; set; } = "form"; // "form" | "flow"

        public SchemaEditorBridge(SchemaStore explicitStore = null)
        {
            store = explicitStore ?? new SchemaStore();
        }

        public SchemaStore Store => store;

        /// <summary>Yeni sema icin fabrika varsayilanlariyla temiz oturum acar.</summary>
        public void BeginNew(string initialName = "Yeni Şema")
        {
            SchemaSettingsSnapshot.ResetToFactoryDefaultsForPlotter();
            Properties.Settings.Default.importGCToolListUse = true;
            VisuGCode.fiducialsCenter.Clear();
            EnsureAtLeastOneTool();

            EditingSchemaId = "";
            SchemaName = string.IsNullOrWhiteSpace(initialName) ? "Yeni Şema" : initialName.Trim();
            Notes = "";
            DefaultCopies = 1;
            OriginCorner = 1;
            ParkOnFinish = true;
            VacuumEnabled = true;
            SourceFilePath = "";
            SourceTypeLabel = "";
            ViewTab = "form";
            IsDirty = false;
            HasManualRegmarkEdits = false;
        }

        /// <summary>Kayitli bir semayi duzenlemek uzere yukler.</summary>
        public JobSchema BeginEdit(string schemaId)
        {
            JobSchema schema = store.Load(schemaId);
            string toolsPath = store.GetToolsXmlPath(schema.Id);
            SchemaSettingsSnapshot.Apply(schema.Settings, File.Exists(toolsPath) ? toolsPath : null);
            EnsureAtLeastOneTool();

            EditingSchemaId = schema.Id;
            SchemaName = schema.Name;
            Notes = schema.Notes ?? "";
            DefaultCopies = Math.Max(1, schema.DefaultCopies);
            OriginCorner = (schema.OriginCorner >= 1 && schema.OriginCorner <= 9) ? schema.OriginCorner : 1;
            ParkOnFinish = schema.ParkOnFinish;
            VacuumEnabled = schema.VacuumEnabled;
            SourceFilePath = store.GetSourceFilePath(schema.Id);
            SourceTypeLabel = schema.SourceType ?? "";
            ViewTab = "form";
            IsDirty = false;

            VisuGCode.fiducialsCenter.Clear();
            HasManualRegmarkEdits = (schema.Regmarks != null && schema.Regmarks.Count > 0);
            if (HasManualRegmarkEdits)
            {
                foreach (SchemaRegmarkPoint rm in schema.Regmarks)
                    VisuGCode.fiducialsCenter.Add(new XyPoint(rm.X, rm.Y));
            }
            return schema;
        }

        public void MarkExternalGraphicLoaded(string filePath, string sourceLabel)
        {
            if (!string.IsNullOrWhiteSpace(filePath))
                SourceFilePath = filePath;
            if (!string.IsNullOrWhiteSpace(sourceLabel))
                SourceTypeLabel = sourceLabel;
            EnsureAtLeastOneTool();
            IsDirty = true;
            PushState();
        }

        public void PushState()
        {
            StateChanged?.Invoke(this, js.Serialize(BuildState()));
        }

        public string Handle(string json)
        {
            Dictionary<string, object> msg;
            try { msg = js.Deserialize<Dictionary<string, object>>(json); }
            catch (Exception err)
            {
                Logger.Warn(err, "SchemaEditorBridge cozulemeyen mesaj: {0}", json);
                return null;
            }

            if (msg == null || !msg.TryGetValue("type", out object typeObj))
                return null;

            string type = Text(typeObj);
            try
            {
                switch (type)
                {
                    case "load":
                        return js.Serialize(BuildState());

                    case "setMeta":
                        {
                            if (msg.ContainsKey("name")) SchemaName = Text(Get(msg, "name"));
                            if (msg.ContainsKey("notes")) Notes = Text(Get(msg, "notes"));
                            if (msg.ContainsKey("defaultCopies")) DefaultCopies = Math.Max(1, (int)Num(msg, "defaultCopies", DefaultCopies));
                            if (msg.ContainsKey("parkOnFinish")) ParkOnFinish = Flag(Get(msg, "parkOnFinish"));
                            if (msg.ContainsKey("vacuumEnabled")) VacuumEnabled = Flag(Get(msg, "vacuumEnabled"));
                            if (msg.ContainsKey("viewTab")) ViewTab = Text(Get(msg, "viewTab")) == "flow" ? "flow" : "form";
                            else IsDirty = true;
                            return js.Serialize(BuildState());
                        }

                    case "browseSource":
                        BrowseSourceFileRequested?.Invoke(this, EventArgs.Empty);
                        return js.Serialize(BuildState());

                    case "openGenerator":
                        OpenGeneratorRequested?.Invoke(this, Text(Get(msg, "kind")));
                        return js.Serialize(BuildState());

                    case "reimport":
                        SchemaSettingsSnapshot.SyncPlotterDeviceProfileFromMemory();
                        ReimportRequested?.Invoke(this, EventArgs.Empty);
                        IsDirty = true;
                        return js.Serialize(BuildState());

                    case "setPlotter":
                        return js.Serialize(ApplyPlotterSetting(Text(Get(msg, "key")), Get(msg, "value")));

                    case "applyMaterialPreset":
                        return js.Serialize(ApplyMaterialPreset(Text(Get(msg, "material"))));

                    case "addTool":
                        return js.Serialize(AddTool(Text(Get(msg, "toolType"))));

                    case "removeTool":
                        return js.Serialize(RemoveTool((int)Num(msg, "toolNr", -1)));

                    case "updateTool":
                        return js.Serialize(UpdateTool(msg));

                    case "transform":
                        {
                            string act = Text(Get(msg, "action"));
                            int corner = (int)Num(msg, "corner", OriginCorner);
                            if (act == "origin" && corner >= 1 && corner <= 9)
                                OriginCorner = corner;

                            TransformRequested?.Invoke(this, new SchemaTransformRequest
                            {
                                Action = act,
                                ValueX = Num(msg, "x", 0),
                                ValueY = Num(msg, "y", 0),
                                OriginCorner = OriginCorner
                            });
                            if (act != "fit") IsDirty = true;
                            return js.Serialize(BuildState());
                        }

                    case "toggleView":
                        ViewToggleRequested?.Invoke(this, Text(Get(msg, "target")));
                        return js.Serialize(BuildState());

                    case "testHead":
                        return js.Serialize(SendTestHeadCommand(Text(Get(msg, "action"))));

                    case "save":
                        return js.Serialize(SaveCurrent(saveAsNew: false, overrideName: null));

                    case "saveAsNew":
                        return js.Serialize(SaveCurrent(saveAsNew: true, overrideName: Text(Get(msg, "name"))));

                    case "cancel":
                        IsDirty = false;
                        Cancelled?.Invoke(this, EventArgs.Empty);
                        return js.Serialize(BuildState());

                    case "confirmDiscard":
                        ConfirmDiscardRequested?.Invoke(this, EventArgs.Empty);
                        return null;

                    case "promptSaveAs":
                        PromptSaveAsRequested?.Invoke(this, (SchemaName ?? "Şema") + " V2");
                        return null;

                    case "openToolDefaults":
                        OpenToolDefaultsRequested?.Invoke(this, EventArgs.Empty);
                        return null;

                    case "regmark":
                        return js.Serialize(HandleRegmarkAction(msg));

                    default:
                        return null;
                }
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "SchemaEditorBridge hata ({0})", type);
                return js.Serialize(Failed(ex.Message));
            }
        }

        public JobSchema SaveToStore(bool saveAsNew = false, string overrideName = null)
        {
            string finalName = !string.IsNullOrWhiteSpace(overrideName)
                ? overrideName.Trim()
                : (string.IsNullOrWhiteSpace(SchemaName) ? "Adsız Şema" : SchemaName.Trim());

            string targetId = saveAsNew ? "" : EditingSchemaId;
            JobSchema existing = (!string.IsNullOrEmpty(targetId) && store.Exists(targetId))
                ? store.Load(targetId)
                : null;

            SchemaSettingsSnapshot.SyncPlotterDeviceProfileFromMemory();
            Dictionary<string, string> settingsMap = SchemaSettingsSnapshot.Capture();
            string toolsXml = ToolList.WriteXMLToString();
            string gcode = ReadCurrentGCode?.Invoke() ?? "";
            byte[] thumb = CaptureThumbnailPng?.Invoke();

            Dimensions dim = VisuGCode.xyzSize;
            var toolSummaries = new List<SchemaToolSummary>();
            foreach (ToolProperty tp in ToolList.toolListArray)
            {
                toolSummaries.Add(new SchemaToolSummary
                {
                    ToolNr = tp.ToolNr,
                    Name = tp.ToolName ?? "",
                    ColorHex = ColorTranslator.ToHtml(tp.GroupColor),
                    ToolType = string.IsNullOrEmpty(tp.ToolType) ? "pen" : tp.ToolType,
                    DiameterMm = tp.Plotter.Diameter,
                    FeedXY = tp.Plotter.FeedXY
                });
            }

            var schema = new JobSchema
            {
                Id = targetId,
                Name = finalName,
                Notes = Notes ?? "",
                CreatedUtc = existing?.CreatedUtc ?? "",
                LastUsedUtc = existing?.LastUsedUtc ?? "",
                TotalRuns = existing?.TotalRuns ?? 0,
                TotalCopiesProduced = existing?.TotalCopiesProduced ?? 0,
                TotalCopiesRejected = existing?.TotalCopiesRejected ?? 0,
                SourceFileName = existing?.SourceFileName ?? "",
                SourceType = !string.IsNullOrEmpty(SourceTypeLabel)
                    ? SourceTypeLabel
                    : (!string.IsNullOrEmpty(SourceFilePath) ? Path.GetExtension(SourceFilePath).TrimStart('.').ToUpperInvariant() : "GCODE"),
                DefaultCopies = Math.Max(1, DefaultCopies),
                WidthMm = Math.Max(0, dim.dimx),
                HeightMm = Math.Max(0, dim.dimy),
                MinXMm = dim.minx,
                MinYMm = dim.miny,
                EstimatedSeconds = Math.Max(0, ReadEstimatedSeconds?.Invoke() ?? 0),
                OriginCorner = OriginCorner,
                ParkOnFinish = ParkOnFinish,
                VacuumEnabled = VacuumEnabled,
                Regmarks = CaptureCurrentRegmarks(),
                PlotterMode = Properties.Settings.Default.DevicePlotterControlIndex == 1 ? "z" : "servo",
                Tools = toolSummaries,
                Settings = settingsMap
            };

            JobSchema saved = store.Save(new SchemaSaveRequest
            {
                Schema = schema,
                SourceFilePath = (!string.IsNullOrWhiteSpace(SourceFilePath) && File.Exists(SourceFilePath)) ? SourceFilePath : null,
                GCodeContent = gcode,
                ToolsXmlContent = toolsXml,
                ThumbnailPngBytes = thumb
            });

            EditingSchemaId = saved.Id;
            SchemaName = saved.Name;
            string persistedSource = store.GetSourceFilePath(saved.Id);
            if (!string.IsNullOrWhiteSpace(persistedSource) && File.Exists(persistedSource))
                SourceFilePath = persistedSource;
            IsDirty = false;
            return saved;
        }

        private Dictionary<string, object> SaveCurrent(bool saveAsNew, string overrideName)
        {
            JobSchema saved = SaveToStore(saveAsNew, overrideName);
            SchemaSaved?.Invoke(this, saved);
            return BuildState();
        }

        private Dictionary<string, object> ApplyMaterialPreset(string material)
        {
            var s = Properties.Settings.Default;
            s.DevicePlotterControlIndex = 1; // Z ekseni baskı kontrolü
            s.importGCPWMEnable = false;
            s.importGCZEnable = true;
            s.DevicePlotterZUp = 5.0m;
            s.importGCZUp = 5.0m;

            switch ((material ?? "").Trim().ToLowerInvariant())
            {
                case "vinyl":
                    s.DevicePlotterZDown = -0.25m;
                    s.importGCZDown = -0.25m;
                    s.DevicePlotterSpeed = 1800m;
                    s.importGCXYFeed = 1800m;
                    s.DevicePlotterSpeedZ = 600m;
                    s.importGCZFeed = 600m;
                    s.importGCDragKnifeEnable = true;
                    s.importGCTangentialEnable = false;
                    break;
                case "paper":
                    s.DevicePlotterZDown = -0.4m;
                    s.importGCZDown = -0.4m;
                    s.DevicePlotterSpeed = 2000m;
                    s.importGCXYFeed = 2000m;
                    s.DevicePlotterSpeedZ = 700m;
                    s.importGCZFeed = 700m;
                    s.importGCDragKnifeEnable = true;
                    s.importGCTangentialEnable = false;
                    break;
                case "cardboard":
                    s.DevicePlotterZDown = -1.8m;
                    s.importGCZDown = -1.8m;
                    s.DevicePlotterSpeed = 1000m;
                    s.importGCXYFeed = 1000m;
                    s.DevicePlotterSpeedZ = 450m;
                    s.importGCZFeed = 450m;
                    s.importGCDragKnifeEnable = false;
                    s.importGCTangentialEnable = true;
                    break;
                case "leather":
                    s.DevicePlotterZDown = -2.2m;
                    s.importGCZDown = -2.2m;
                    s.DevicePlotterSpeed = 900m;
                    s.importGCXYFeed = 900m;
                    s.DevicePlotterSpeedZ = 400m;
                    s.importGCZFeed = 400m;
                    s.importGCDragKnifeEnable = false;
                    s.importGCTangentialEnable = true;
                    break;
                default:
                    return BuildState();
            }

            SchemaSettingsSnapshot.SyncPlotterDeviceProfileFromMemory();
            IsDirty = true;
            return BuildState();
        }

        private Dictionary<string, object> ApplyPlotterSetting(string key, object raw)
        {
            var s = Properties.Settings.Default;
            switch (key)
            {
                case "plotterMode":
                    s.DevicePlotterControlIndex = string.Equals(Text(raw), "z", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
                    s.importGCPWMEnable = (s.DevicePlotterControlIndex == 0);
                    s.importGCZEnable = (s.DevicePlotterControlIndex == 1);
                    break;

                case "pwmUp": s.importGCPWMUp = Dec(raw, s.importGCPWMUp); break;
                case "pwmZero": s.importGCPWMZero = Dec(raw, s.importGCPWMZero); break;
                case "pwmDown": s.importGCPWMDown = Dec(raw, s.importGCPWMDown); break;
                case "pwmDlyUp": s.importGCPWMDlyUp = Dec(raw, s.importGCPWMDlyUp); break;
                case "pwmDlyDown": s.importGCPWMDlyDown = Dec(raw, s.importGCPWMDlyDown); break;

                case "zUp":
                    s.DevicePlotterZUp = Dec(raw, s.DevicePlotterZUp);
                    s.importGCZUp = s.DevicePlotterZUp;
                    break;
                case "zDown":
                    s.DevicePlotterZDown = Dec(raw, s.DevicePlotterZDown);
                    s.importGCZDown = s.DevicePlotterZDown;
                    break;
                case "feedZ":
                    s.DevicePlotterSpeedZ = Math.Max(1m, Dec(raw, s.DevicePlotterSpeedZ));
                    s.importGCZFeed = s.DevicePlotterSpeedZ;
                    break;

                case "feedXY":
                    s.DevicePlotterSpeed = Math.Max(1m, Dec(raw, s.DevicePlotterSpeed));
                    s.importGCXYFeed = s.DevicePlotterSpeed;
                    break;

                case "toolDiameter":
                    s.DevicePlotterToolDiameter = Math.Max(0.01m, Dec(raw, s.DevicePlotterToolDiameter));
                    break;

                case "useToolList":
                    s.importGCToolListUse = Flag(raw);
                    break;

                case "sortDistance":
                    s.DevicePlotterPathOptimation = Flag(raw);
                    s.importGraphicSortDistance = Flag(raw);
                    break;

                case "depthFromWidth":
                    s.DevicePlotterDepthControl = Flag(raw);
                    s.importDepthFromWidth = Flag(raw);
                    break;

                case "dragKnifeEnable":
                    s.importGCDragKnifeEnable = Flag(raw);
                    break;
                case "dragKnifeLength":
                    s.importGCDragKnifeLength = Math.Max(0m, Dec(raw, s.importGCDragKnifeLength));
                    break;
                case "dragKnifeAngle":
                    s.importGCDragKnifeAngle = Math.Max(0m, Dec(raw, s.importGCDragKnifeAngle));
                    break;

                case "tangentialEnable":
                    s.importGCTangentialEnable = Flag(raw);
                    break;
                case "tangentialAxis":
                    s.importGCTangentialAxis = string.IsNullOrWhiteSpace(Text(raw)) ? "A" : Text(raw).Trim();
                    break;
                case "tangentialTurn":
                    s.importGCTangentialTurn = Dec(raw, s.importGCTangentialTurn);
                    break;

                case "splitEnable":
                    s.importGCLineSegmentation = Flag(raw);
                    break;
                case "splitLength":
                    s.importGCLineSegmentLength = Math.Max(0.5m, Dec(raw, s.importGCLineSegmentLength));
                    break;

                default:
                    return Failed("Bilinmeyen plotter ayarı: " + key);
            }

            SchemaSettingsSnapshot.SyncPlotterDeviceProfileFromMemory();
            IsDirty = true;
            ReimportRequested?.Invoke(this, EventArgs.Empty);
            return BuildState();
        }

        private Dictionary<string, object> AddTool(string toolType)
        {
            EnsureAtLeastOneTool();
            ToolTypeDefinition def = ToolTypeCatalog.GetOrDefault(toolType);
            short nextNr = (short)(ToolList.toolListArray.Count == 0
                ? 1
                : (ToolList.toolListArray.Max(t => t.ToolNr) + 1));

            string[] palette = { "#1f1e1c", "#ff5a1f", "#2f6f9e", "#2f8f4e", "#8b7cff", "#c83228" };
            string hex = palette[(nextNr - 1) % palette.Length];

            var tp = new ToolProperty
            {
                ToolNr = nextNr,
                ToolName = def.LabelTr,
                ToolType = def.Id,
                GroupColor = ColorTranslator.FromHtml(hex),
                GroupWidth = def.DefaultDiameter,
                GroupLayer = nextNr.ToString(CultureInfo.InvariantCulture)
            };
            tp.Plotter.Diameter = def.DefaultDiameter;
            tp.Plotter.FeedXY = def.DefaultFeedXY;
            tp.Plotter.FeedZ = def.DefaultFeedZ;
            tp.Plotter.Passes = def.DefaultPasses;
            tp.Plotter.SaveS = def.DefaultSaveS;
            tp.Plotter.FinalS = def.DefaultFinalS;
            tp.Plotter.SaveZ = def.DefaultSaveZ;
            tp.Plotter.FinalZ = def.DefaultFinalZ;

            ToolList.toolListArray.Add(tp);
            Properties.Settings.Default.importGCToolListUse = true;
            SchemaSettingsSnapshot.SyncPlotterDeviceProfileFromMemory();
            IsDirty = true;
            ReimportRequested?.Invoke(this, EventArgs.Empty);
            return BuildState();
        }

        private Dictionary<string, object> RemoveTool(int toolNr)
        {
            if (ToolList.toolListArray.Count <= 1)
                return Failed("En az bir başlık kalmalıdır.");

            int idx = ToolList.GetToolListIndexByToolNr(toolNr);
            if (idx < 0)
                return Failed("Başlık bulunamadı: " + toolNr);

            ToolList.toolListArray.RemoveAt(idx);
            IsDirty = true;
            ReimportRequested?.Invoke(this, EventArgs.Empty);
            return BuildState();
        }

        private Dictionary<string, object> UpdateTool(Dictionary<string, object> msg)
        {
            int toolNr = (int)Num(msg, "toolNr", -1);
            int idx = ToolList.GetToolListIndexByToolNr(toolNr);
            if (idx < 0)
                return Failed("Başlık bulunamadı: " + toolNr);

            ToolProperty tp = ToolList.toolListArray[idx];

            if (msg.ContainsKey("toolType"))
            {
                string newType = Text(Get(msg, "toolType"));
                ToolTypeDefinition def = ToolTypeCatalog.GetOrDefault(newType);
                tp.ToolType = def.Id;
                if (msg.ContainsKey("applyTypeDefaults") && Flag(Get(msg, "applyTypeDefaults")))
                {
                    tp.ToolName = def.LabelTr;
                    tp.Plotter.Diameter = def.DefaultDiameter;
                    tp.GroupWidth = def.DefaultDiameter;
                    tp.Plotter.FeedXY = def.DefaultFeedXY;
                    tp.Plotter.FeedZ = def.DefaultFeedZ;
                    tp.Plotter.Passes = def.DefaultPasses;

                    if (def.Id == "drag_knife")
                        Properties.Settings.Default.importGCDragKnifeEnable = true;
                    else if (def.Id == "tangential_knife")
                        Properties.Settings.Default.importGCTangentialEnable = true;
                }
            }

            if (msg.ContainsKey("name")) tp.ToolName = Text(Get(msg, "name"));
            if (msg.ContainsKey("colorHex"))
            {
                string col = Text(Get(msg, "colorHex"));
                if (!string.IsNullOrWhiteSpace(col))
                    tp.GroupColor = Colors.TryConvertColor(col);
            }
            if (msg.ContainsKey("diameter"))
            {
                float d = Math.Max(0.01f, (float)Num(msg, "diameter", tp.Plotter.Diameter));
                tp.Plotter.Diameter = d;
                tp.GroupWidth = d;
            }
            if (msg.ContainsKey("feedXY")) tp.Plotter.FeedXY = Math.Max(1f, (float)Num(msg, "feedXY", tp.Plotter.FeedXY));
            if (msg.ContainsKey("feedZ")) tp.Plotter.FeedZ = Math.Max(1f, (float)Num(msg, "feedZ", tp.Plotter.FeedZ));
            if (msg.ContainsKey("saveS")) tp.Plotter.SaveS = (float)Num(msg, "saveS", tp.Plotter.SaveS);
            if (msg.ContainsKey("finalS")) tp.Plotter.FinalS = (float)Num(msg, "finalS", tp.Plotter.FinalS);
            if (msg.ContainsKey("saveZ")) tp.Plotter.SaveZ = (float)Num(msg, "saveZ", tp.Plotter.SaveZ);
            if (msg.ContainsKey("finalZ")) tp.Plotter.FinalZ = (float)Num(msg, "finalZ", tp.Plotter.FinalZ);
            if (msg.ContainsKey("passes")) tp.Plotter.Passes = Math.Max(1, (int)Num(msg, "passes", tp.Plotter.Passes));
            if (msg.ContainsKey("gcode")) tp.Gcode = Text(Get(msg, "gcode"));

            if (msg.ContainsKey("hatchEnable")) tp.Plotter.Fill.Enable = Flag(Get(msg, "hatchEnable"));
            if (msg.ContainsKey("hatchCross")) tp.Plotter.Fill.Cross = Flag(Get(msg, "hatchCross"));
            if (msg.ContainsKey("hatchDistance")) tp.Plotter.Fill.Distance = Math.Max(0.05f, (float)Num(msg, "hatchDistance", tp.Plotter.Fill.Distance));
            if (msg.ContainsKey("hatchAngle")) tp.Plotter.Fill.Angle = (float)Num(msg, "hatchAngle", tp.Plotter.Fill.Angle);

            SchemaSettingsSnapshot.SyncPlotterDeviceProfileFromMemory();
            IsDirty = true;
            ReimportRequested?.Invoke(this, EventArgs.Empty);
            return BuildState();
        }

        private Dictionary<string, object> SendTestHeadCommand(string action)
        {
            var s = Properties.Settings.Default;
            bool isZ = s.DevicePlotterControlIndex == 1;
            string cmd;

            switch (action)
            {
                case "up":
                    cmd = isZ
                        ? string.Format(CultureInfo.InvariantCulture, "G90 G0 Z{0:0.###}", s.DevicePlotterZUp)
                        : string.Format(CultureInfo.InvariantCulture, "M3 S{0:0.###}", s.importGCPWMUp);
                    break;
                case "down":
                    cmd = isZ
                        ? string.Format(CultureInfo.InvariantCulture, "G90 G1 Z{0:0.###} F{1:0}", s.DevicePlotterZDown, s.DevicePlotterSpeedZ)
                        : string.Format(CultureInfo.InvariantCulture, "M3 S{0:0.###}", s.importGCPWMDown);
                    break;
                case "dot":
                    cmd = isZ
                        ? string.Format(CultureInfo.InvariantCulture, "G90 G1 Z{0:0.###} F{1:0}; G4 P0.15; G0 Z{2:0.###}", s.DevicePlotterZDown, s.DevicePlotterSpeedZ, s.DevicePlotterZUp)
                        : string.Format(CultureInfo.InvariantCulture, "M3 S{0:0.###}; G4 P{1:0.##}; M3 S{2:0.###}", s.importGCPWMDown, s.importGCPWMDlyDown, s.importGCPWMUp);
                    break;
                default:
                    return Failed("Bilinmeyen başlık testi: " + action);
            }

            MachineCommandRequested?.Invoke(this, cmd);
            return BuildState();
        }

        private static void EnsureAtLeastOneTool()
        {
            if (ToolList.toolListArray.Count > 0) return;
            var s = Properties.Settings.Default;
            var tp = new ToolProperty
            {
                ToolNr = 1,
                ToolName = "Çizim Kalemi",
                ToolType = "pen",
                GroupColor = ColorTranslator.FromHtml("#1f1e1c"),
                GroupWidth = (float)s.DevicePlotterToolDiameter,
                GroupLayer = "1"
            };
            tp.Plotter.Diameter = (float)s.DevicePlotterToolDiameter;
            tp.Plotter.FeedXY = (float)s.DevicePlotterSpeed;
            tp.Plotter.FeedZ = (float)s.DevicePlotterSpeedZ;
            tp.Plotter.SaveS = (float)s.importGCPWMUp;
            tp.Plotter.FinalS = (float)s.importGCPWMDown;
            tp.Plotter.SaveZ = (float)s.DevicePlotterZUp;
            tp.Plotter.FinalZ = (float)s.DevicePlotterZDown;
            ToolList.toolListArray.Add(tp);
        }

        private Dictionary<string, object> BuildState()
        {
            EnsureAtLeastOneTool();
            var s = Properties.Settings.Default;
            Dimensions d = VisuGCode.xyzSize;

            var catalog = ToolTypeCatalog.GetAll().Select(c => new Dictionary<string, object>
            {
                { "id", c.Id },
                { "label", c.LabelTr },
                { "description", c.DescriptionTr },
                { "badge", c.Badge },
                { "groups", c.PropertyGroups }
            }).ToList();

            var tools = new List<Dictionary<string, object>>();
            foreach (ToolProperty tp in ToolList.toolListArray)
            {
                ToolTypeDefinition def = ToolTypeCatalog.GetOrDefault(tp.ToolType);
                tools.Add(new Dictionary<string, object>
                {
                    { "toolNr", (int)tp.ToolNr },
                    { "name", tp.ToolName ?? "" },
                    { "colorHex", ColorTranslator.ToHtml(tp.GroupColor) },
                    { "toolType", def.Id },
                    { "toolTypeLabel", def.LabelTr },
                    { "badge", def.Badge },
                    { "groups", def.PropertyGroups },
                    { "diameter", Math.Round(tp.Plotter.Diameter, 2) },
                    { "feedXY", Math.Round(tp.Plotter.FeedXY, 0) },
                    { "feedZ", Math.Round(tp.Plotter.FeedZ, 0) },
                    { "saveS", Math.Round(tp.Plotter.SaveS, 0) },
                    { "finalS", Math.Round(tp.Plotter.FinalS, 0) },
                    { "saveZ", Math.Round(tp.Plotter.SaveZ, 2) },
                    { "finalZ", Math.Round(tp.Plotter.FinalZ, 2) },
                    { "passes", tp.Plotter.Passes },
                    { "gcode", tp.Gcode ?? "" },
                    { "hatchEnable", tp.Plotter.Fill.Enable },
                    { "hatchCross", tp.Plotter.Fill.Cross },
                    { "hatchDistance", Math.Round(tp.Plotter.Fill.Distance, 2) },
                    { "hatchAngle", Math.Round(tp.Plotter.Fill.Angle, 1) }
                });
            }

            return new Dictionary<string, object>
            {
                { "type", "state" },
                { "isNew", string.IsNullOrEmpty(EditingSchemaId) },
                { "schemaId", EditingSchemaId ?? "" },
                { "name", SchemaName ?? "Yeni Şema" },
                { "notes", Notes ?? "" },
                { "defaultCopies", DefaultCopies },
                { "originCorner", OriginCorner },
                { "parkOnFinish", ParkOnFinish },
                { "vacuumEnabled", VacuumEnabled },
                { "basicMode", BasicMode },
                { "isDirty", IsDirty },
                { "viewTab", ViewTab },
                { "connected", Grbl.isConnected },
                { "sourceFileName", string.IsNullOrEmpty(SourceFilePath) ? "" : Path.GetFileName(SourceFilePath) },
                { "sourceFilePath", SourceFilePath ?? "" },
                { "sourceType", SourceTypeLabel ?? "" },
                { "hasCode", d.dimx > 0 || d.dimy > 0 },
                { "widthMm", Math.Round(d.dimx, 2) },
                { "heightMm", Math.Round(d.dimy, 2) },
                { "estimatedSeconds", Math.Round(ReadEstimatedSeconds?.Invoke() ?? 0, 0) },
                { "toolCatalog", catalog },
                { "tools", tools },
                { "regmarks", BuildRegmarksList() },
                { "markerX", Math.Round(Grbl.PosMarker.X, 2) },
                { "markerY", Math.Round(Grbl.PosMarker.Y, 2) },
                { "plotter", new Dictionary<string, object>
                    {
                        { "plotterMode", s.DevicePlotterControlIndex == 1 ? "z" : "servo" },
                        { "pwmUp", s.importGCPWMUp },
                        { "pwmZero", s.importGCPWMZero },
                        { "pwmDown", s.importGCPWMDown },
                        { "pwmDlyUp", s.importGCPWMDlyUp },
                        { "pwmDlyDown", s.importGCPWMDlyDown },
                        { "zUp", s.DevicePlotterZUp },
                        { "zDown", s.DevicePlotterZDown },
                        { "feedZ", s.DevicePlotterSpeedZ },
                        { "feedXY", s.DevicePlotterSpeed },
                        { "toolDiameter", s.DevicePlotterToolDiameter },
                        { "useToolList", s.importGCToolListUse },
                        { "sortDistance", s.DevicePlotterPathOptimation || s.importGraphicSortDistance },
                        { "depthFromWidth", s.DevicePlotterDepthControl },
                        { "dragKnifeEnable", s.importGCDragKnifeEnable },
                        { "dragKnifeLength", s.importGCDragKnifeLength },
                        { "dragKnifeAngle", s.importGCDragKnifeAngle },
                        { "tangentialEnable", s.importGCTangentialEnable },
                        { "tangentialAxis", s.importGCTangentialAxis ?? "A" },
                        { "tangentialTurn", s.importGCTangentialTurn },
                        { "splitEnable", s.importGCLineSegmentation },
                        { "splitLength", s.importGCLineSegmentLength }
                    }
                }
            };
        }

        private static List<SchemaRegmarkPoint> CaptureCurrentRegmarks()
        {
            var list = new List<SchemaRegmarkPoint>(VisuGCode.fiducialsCenter.Count);
            foreach (XyPoint pt in VisuGCode.fiducialsCenter)
            {
                list.Add(new SchemaRegmarkPoint
                {
                    X = Math.Round(pt.X, 2),
                    Y = Math.Round(pt.Y, 2)
                });
            }
            return list;
        }

        private static List<Dictionary<string, object>> BuildRegmarksList()
        {
            var list = new List<Dictionary<string, object>>(VisuGCode.fiducialsCenter.Count);
            for (int i = 0; i < VisuGCode.fiducialsCenter.Count; i++)
            {
                XyPoint pt = (XyPoint)VisuGCode.fiducialsCenter[i];
                list.Add(new Dictionary<string, object>
                {
                    { "index", i },
                    { "x", Math.Round(pt.X, 2) },
                    { "y", Math.Round(pt.Y, 2) }
                });
            }
            return list;
        }

        private ToolProperty EnsureRegmarkToolLayer()
        {
            foreach (ToolProperty existing in ToolList.toolListArray)
            {
                if (existing != null && string.Equals(existing.ToolType, "regmark", StringComparison.OrdinalIgnoreCase))
                    return existing;
            }

            EnsureAtLeastOneTool();
            ToolTypeDefinition def = ToolTypeCatalog.GetOrDefault("regmark");
            short nextNr = (short)(ToolList.toolListArray.Count == 0
                ? 1
                : (ToolList.toolListArray.Max(t => t.ToolNr) + 1));

            var tp = new ToolProperty
            {
                ToolNr = nextNr,
                ToolName = def.LabelTr,
                ToolType = "regmark",
                GroupColor = ColorTranslator.FromHtml("#e11d48"),
                GroupWidth = def.DefaultDiameter,
                GroupLayer = nextNr.ToString(CultureInfo.InvariantCulture)
            };
            tp.Plotter.Diameter = def.DefaultDiameter;
            tp.Plotter.FeedXY = def.DefaultFeedXY;
            tp.Plotter.FeedZ = def.DefaultFeedZ;
            tp.Plotter.Passes = def.DefaultPasses;
            tp.Plotter.SaveS = def.DefaultSaveS;
            tp.Plotter.FinalS = def.DefaultFinalS;
            tp.Plotter.SaveZ = def.DefaultSaveZ;
            tp.Plotter.FinalZ = def.DefaultFinalZ;

            ToolList.toolListArray.Add(tp);
            Properties.Settings.Default.importGCToolListUse = true;
            return tp;
        }

        private Dictionary<string, object> HandleRegmarkAction(Dictionary<string, object> msg)
        {
            string cmd = Text(Get(msg, "cmd"));
            switch (cmd)
            {
                case "autoDetect":
                    AutoDetectRegmarks?.Invoke();
                    if (VisuGCode.fiducialsCenter.Count > 0)
                        EnsureRegmarkToolLayer();
                    HasManualRegmarkEdits = false;
                    IsDirty = true;
                    RegmarksChanged?.Invoke(this, EventArgs.Empty);
                    return BuildState();

                case "addSelected":
                    {
                        ToolProperty rmTool = EnsureRegmarkToolLayer();
                        XyPoint pt = ReadSelectedCanvasPoint?.Invoke() ?? new XyPoint(Grbl.PosMarker.X, Grbl.PosMarker.Y);
                        pt = new XyPoint(Math.Round(pt.X, 2), Math.Round(pt.Y, 2));
                        bool dup = false;
                        foreach (XyPoint ex in VisuGCode.fiducialsCenter)
                        {
                            if (Math.Abs(ex.X - pt.X) < 0.15 && Math.Abs(ex.Y - pt.Y) < 0.15)
                            { dup = true; break; }
                        }
                        if (!dup)
                        {
                            VisuGCode.fiducialsCenter.Add(pt);
                            HasManualRegmarkEdits = true;
                            IsDirty = true;
                            AssignSelectedFigureToRegmarkRequested?.Invoke(this, rmTool);
                            RegmarksChanged?.Invoke(this, EventArgs.Empty);
                        }
                        return BuildState();
                    }

                case "addPoint":
                    {
                        double x = Math.Round(Num(msg, "x", double.NaN), 2);
                        double y = Math.Round(Num(msg, "y", double.NaN), 2);
                        if (double.IsNaN(x) || double.IsNaN(y)) return Failed("Geçersiz koordinat.");
                        EnsureRegmarkToolLayer();
                        VisuGCode.fiducialsCenter.Add(new XyPoint(x, y));
                        HasManualRegmarkEdits = true;
                        IsDirty = true;
                        RegmarksChanged?.Invoke(this, EventArgs.Empty);
                        return BuildState();
                    }

                case "remove":
                    {
                        int idx = (int)Num(msg, "index", -1);
                        if (idx >= 0 && idx < VisuGCode.fiducialsCenter.Count)
                        {
                            XyPoint removed = (XyPoint)VisuGCode.fiducialsCenter[idx];
                            VisuGCode.fiducialsCenter.RemoveAt(idx);
                            HasManualRegmarkEdits = true;
                            IsDirty = true;
                            UnassignRegmarkFigureRequested?.Invoke(this, removed);
                            RegmarksChanged?.Invoke(this, EventArgs.Empty);
                        }
                        return BuildState();
                    }

                case "clear":
                    {
                        var removedAll = new List<XyPoint>();
                        foreach (XyPoint pt in VisuGCode.fiducialsCenter) removedAll.Add(pt);
                        VisuGCode.fiducialsCenter.Clear();
                        HasManualRegmarkEdits = true;
                        IsDirty = true;
                        foreach (XyPoint pt in removedAll)
                            UnassignRegmarkFigureRequested?.Invoke(this, pt);
                        RegmarksChanged?.Invoke(this, EventArgs.Empty);
                        return BuildState();
                    }

                case "makeFirst":
                    {
                        int idx = (int)Num(msg, "index", -1);
                        if (idx > 0 && idx < VisuGCode.fiducialsCenter.Count)
                        {
                            EnsureRegmarkToolLayer();
                            XyPoint chosen = (XyPoint)VisuGCode.fiducialsCenter[idx];
                            VisuGCode.fiducialsCenter.RemoveAt(idx);
                            VisuGCode.fiducialsCenter.Insert(0, chosen);
                            HasManualRegmarkEdits = true;
                            IsDirty = true;
                            RegmarksChanged?.Invoke(this, EventArgs.Empty);
                        }
                        return BuildState();
                    }

                case "moveUp":
                    {
                        int idx = (int)Num(msg, "index", -1);
                        if (idx > 0 && idx < VisuGCode.fiducialsCenter.Count)
                        {
                            EnsureRegmarkToolLayer();
                            XyPoint item = (XyPoint)VisuGCode.fiducialsCenter[idx];
                            VisuGCode.fiducialsCenter[idx] = VisuGCode.fiducialsCenter[idx - 1];
                            VisuGCode.fiducialsCenter[idx - 1] = item;
                            HasManualRegmarkEdits = true;
                            IsDirty = true;
                            RegmarksChanged?.Invoke(this, EventArgs.Empty);
                        }
                        return BuildState();
                    }

                case "moveDown":
                    {
                        int idx = (int)Num(msg, "index", -1);
                        if (idx >= 0 && idx < VisuGCode.fiducialsCenter.Count - 1)
                        {
                            EnsureRegmarkToolLayer();
                            XyPoint item = (XyPoint)VisuGCode.fiducialsCenter[idx];
                            VisuGCode.fiducialsCenter[idx] = VisuGCode.fiducialsCenter[idx + 1];
                            VisuGCode.fiducialsCenter[idx + 1] = item;
                            HasManualRegmarkEdits = true;
                            IsDirty = true;
                            RegmarksChanged?.Invoke(this, EventArgs.Empty);
                        }
                        return BuildState();
                    }

                default:
                    return Failed("Bilinmeyen regmark komutu: " + cmd);
            }
        }

        private static Dictionary<string, object> Failed(string reason)
        {
            return new Dictionary<string, object> { { "type", "error" }, { "reason", reason } };
        }

        private static object Get(Dictionary<string, object> p, string key)
        {
            return p != null && p.TryGetValue(key, out object v) ? v : null;
        }

        private static string Text(object raw)
        {
            return raw == null ? "" : Convert.ToString(raw, CultureInfo.InvariantCulture);
        }

        private static bool Flag(object raw)
        {
            if (raw is bool b) return b;
            return string.Equals(Text(raw), "true", StringComparison.OrdinalIgnoreCase) || Text(raw) == "1";
        }

        private static double Num(Dictionary<string, object> p, string key, double fallback)
        {
            object raw = Get(p, key);
            if (raw == null) return fallback;
            if (StoredNumber.TryParse(Text(raw), out decimal dec)) return (double)dec;
            return double.TryParse(Text(raw), NumberStyles.Float, CultureInfo.InvariantCulture, out double d) ? d : fallback;
        }

        private static decimal Dec(object raw, decimal fallback)
        {
            if (raw == null) return fallback;
            if (StoredNumber.TryParse(Text(raw), out decimal dec)) return dec;
            return decimal.TryParse(Text(raw), NumberStyles.Float, CultureInfo.InvariantCulture, out decimal d) ? d : fallback;
        }
    }
}
