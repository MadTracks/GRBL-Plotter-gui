/*  Onizleme (Preview) ekrani koprusu — Faz D.
 *
 *  Kayitli bir semanin output.nc + tools.xml + ayar anlik goruntusunu YENIDEN
 *  ICE AKTARMADAN dogrudan yukler; kopya sayisi secimi, cizim siniri gezdirme
 *  (framing), hazirlik kontrol listesi ve tek seferlik gecici degisiklik
 *  korumasini ("Bu is icin degistirildi" -> Semaya kaydet / Yeni sema olarak /
 *  Geri al) yonetir.
 */

using GrblPlotter.Helper;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Web.Script.Serialization;

namespace GrblPlotter.WebUI
{
    internal sealed class PreviewBridge
    {
        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();

        private readonly SchemaStore store;
        private readonly JavaScriptSerializer js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };

        public event EventHandler<string> StateChanged;
        public event EventHandler BackToSchemasRequested;
        public event EventHandler<string> EditInEditorRequested;
        public event EventHandler ProceedToRunRequested;
        public event EventHandler OpenConnectionRequested;
        public event EventHandler OpenCameraRequested;
        public event EventHandler OpenMachineLimitsRequested;
        public event EventHandler<string> GCodeReloadedFromSchema;
        public event EventHandler<string> MachineCommandRequested;
        public event EventHandler<string> QuickTransformRequested; // "mirrorX"|"mirrorY"|"rotCW"|"rotCCW"|"fit"

        public Func<string> ReadCurrentGCode { get; set; } = () => "";
        public Func<byte[]> CaptureThumbnailPng { get; set; } = () => null;
        public Func<double> ReadEstimatedSeconds { get; set; } = () => 0;

        public JobSchema CurrentSchema { get; private set; }
        public bool IsAdHocJob { get; private set; }
        public string AdHocTitle { get; private set; } = "";
        public int PlannedCopies { get; set; } = 1;
        public bool HasTemporaryChanges { get; set; }

        public PreviewBridge(SchemaStore explicitStore = null)
        {
            store = explicitStore ?? new SchemaStore();
        }

        public SchemaStore Store => store;

        /// <summary>Kayitli semayi yeniden import etmeden dogrudan yukler.</summary>
        public string LoadSchema(string schemaId)
        {
            JobSchema schema = store.Load(schemaId);
            string toolsPath = store.GetToolsXmlPath(schema.Id);
            SchemaSettingsSnapshot.Apply(schema.Settings, File.Exists(toolsPath) ? toolsPath : null);

            CurrentSchema = schema;
            IsAdHocJob = false;
            AdHocTitle = "";
            PlannedCopies = Math.Max(1, schema.DefaultCopies);
            HasTemporaryChanges = false;

            string gcode = store.ReadGCode(schema.Id);
            GCodeReloadedFromSchema?.Invoke(this, gcode);

            // Semada kayitli ozel regmark listesi varsa otomatik taramanin ustune onu yukle
            if (schema.Regmarks != null && schema.Regmarks.Count > 0)
            {
                VisuGCode.fiducialsCenter.Clear();
                foreach (SchemaRegmarkPoint rm in schema.Regmarks)
                    VisuGCode.fiducialsCenter.Add(new XyPoint(rm.X, rm.Y));
            }
            return gcode;
        }

        /// <summary>Sema disindan tek seferlik acilan dosya icin onizleme baslatir.</summary>
        public void LoadAdHocJob(string title, int copies = 1)
        {
            CurrentSchema = null;
            IsAdHocJob = true;
            AdHocTitle = string.IsNullOrWhiteSpace(title) ? "Tek Seferlik İş" : title.Trim();
            PlannedCopies = Math.Max(1, copies);
            HasTemporaryChanges = true;
        }

        public void MarkTemporaryChange()
        {
            HasTemporaryChanges = true;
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
                Logger.Warn(err, "PreviewBridge cozulemeyen mesaj: {0}", json);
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

                    case "setCopies":
                        PlannedCopies = Math.Max(1, Math.Min(9999, (int)Num(msg, "copies", PlannedCopies)));
                        return js.Serialize(BuildState());

                    case "backToSchemas":
                        BackToSchemasRequested?.Invoke(this, EventArgs.Empty);
                        return js.Serialize(BuildState());

                    case "openEditor":
                        EditInEditorRequested?.Invoke(this, CurrentSchema?.Id ?? "");
                        return js.Serialize(BuildState());

                    case "openConnect":
                        OpenConnectionRequested?.Invoke(this, EventArgs.Empty);
                        return js.Serialize(BuildState());

                    case "openCamera":
                        OpenCameraRequested?.Invoke(this, EventArgs.Empty);
                        return js.Serialize(BuildState());

                    case "openMachineLimits":
                        OpenMachineLimitsRequested?.Invoke(this, EventArgs.Empty);
                        return js.Serialize(BuildState());

                    case "proceedToRun":
                        ProceedToRunRequested?.Invoke(this, EventArgs.Empty);
                        return js.Serialize(BuildState());

                    case "frame":
                        return js.Serialize(SendFramingCommands(Text(Get(msg, "target"))));

                    case "quickTransform":
                        {
                            string act = Text(Get(msg, "action"));
                            QuickTransformRequested?.Invoke(this, act);
                            if (act != "fit")
                                HasTemporaryChanges = true;
                            return js.Serialize(BuildState());
                        }

                    case "revertChanges":
                        if (CurrentSchema != null)
                        {
                            LoadSchema(CurrentSchema.Id);
                        }
                        return js.Serialize(BuildState());

                    case "saveToSchema":
                        return js.Serialize(OverwriteCurrentSchema());

                    case "saveAsNewSchema":
                        return js.Serialize(SaveAsNewSchema(Text(Get(msg, "name"))));

                    default:
                        return null;
                }
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "PreviewBridge hata ({0})", type);
                return js.Serialize(Failed(ex.Message));
            }
        }

        private Dictionary<string, object> SendFramingCommands(string target)
        {
            if (!Grbl.isConnected)
            {
                OpenConnectionRequested?.Invoke(this, EventArgs.Empty);
                return BuildState();
            }

            Dimensions d = VisuGCode.xyzSize;
            double minX = d.dimx > 0 ? d.minx : 0;
            double maxX = d.dimx > 0 ? d.maxx : (CurrentSchema?.WidthMm ?? 0);
            double minY = d.dimy > 0 ? d.miny : 0;
            double maxY = d.dimy > 0 ? d.maxy : (CurrentSchema?.HeightMm ?? 0);
            double cenX = (minX + maxX) * 0.5;
            double cenY = (minY + maxY) * 0.5;

            var s = Properties.Settings.Default;
            string safePenUp = s.DevicePlotterControlIndex == 1
                ? string.Format(CultureInfo.InvariantCulture, "G90 G0 Z{0:0.###}", s.DevicePlotterZUp)
                : string.Format(CultureInfo.InvariantCulture, "M3 S{0:0.###}", s.importGCPWMUp);

            int feed = 3000;
            MachineCommandRequested?.Invoke(this, safePenUp);

            switch (target)
            {
                case "bl":
                    EmitJogXY(minX, minY, feed);
                    break;
                case "tl":
                    EmitJogXY(minX, maxY, feed);
                    break;
                case "tr":
                    EmitJogXY(maxX, maxY, feed);
                    break;
                case "br":
                    EmitJogXY(maxX, minY, feed);
                    break;
                case "center":
                    EmitJogXY(cenX, cenY, feed);
                    break;
                default: // tam dikdortgen sinir gezdirme
                    EmitJogXY(minX, minY, feed);
                    EmitJogXY(minX, maxY, feed);
                    EmitJogXY(maxX, maxY, feed);
                    EmitJogXY(maxX, minY, feed);
                    EmitJogXY(minX, minY, feed);
                    break;
            }

            return BuildState();
        }

        private void EmitJogXY(double x, double y, int feed)
        {
            string cmd = string.Format(CultureInfo.InvariantCulture, "$J=G90 X{0:0.###} Y{1:0.###} F{2}", x, y, feed);
            MachineCommandRequested?.Invoke(this, cmd);
        }

        private Dictionary<string, object> OverwriteCurrentSchema()
        {
            if (CurrentSchema == null)
                return SaveAsNewSchema(AdHocTitle);

            Dimensions d = VisuGCode.xyzSize;
            CurrentSchema.DefaultCopies = PlannedCopies;
            if (d.dimx > 0 || d.dimy > 0)
            {
                CurrentSchema.WidthMm = d.dimx;
                CurrentSchema.HeightMm = d.dimy;
                CurrentSchema.MinXMm = d.minx;
                CurrentSchema.MinYMm = d.miny;
            }
            double est = ReadEstimatedSeconds?.Invoke() ?? 0;
            if (est > 0) CurrentSchema.EstimatedSeconds = est;
            CurrentSchema.Settings = SchemaSettingsSnapshot.Capture();

            CurrentSchema = store.Save(new SchemaSaveRequest
            {
                Schema = CurrentSchema,
                GCodeContent = ReadCurrentGCode?.Invoke() ?? store.ReadGCode(CurrentSchema.Id),
                ToolsXmlContent = ToolList.WriteXMLToString(),
                ThumbnailPngBytes = CaptureThumbnailPng?.Invoke()
            });

            HasTemporaryChanges = false;
            return BuildState();
        }

        private Dictionary<string, object> SaveAsNewSchema(string requestedName)
        {
            string finalName = !string.IsNullOrWhiteSpace(requestedName)
                ? requestedName.Trim()
                : ((CurrentSchema?.Name ?? AdHocTitle) + " (Yeni)");

            Dimensions d = VisuGCode.xyzSize;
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

            string sourcePath = CurrentSchema != null ? store.GetSourceFilePath(CurrentSchema.Id) : null;

            var newSchema = new JobSchema
            {
                Name = finalName,
                Notes = CurrentSchema?.Notes ?? "",
                DefaultCopies = PlannedCopies,
                WidthMm = d.dimx > 0 ? d.dimx : (CurrentSchema?.WidthMm ?? 0),
                HeightMm = d.dimy > 0 ? d.dimy : (CurrentSchema?.HeightMm ?? 0),
                MinXMm = d.minx,
                MinYMm = d.miny,
                EstimatedSeconds = Math.Max(0, ReadEstimatedSeconds?.Invoke() ?? (CurrentSchema?.EstimatedSeconds ?? 0)),
                OriginCorner = CurrentSchema?.OriginCorner ?? 1,
                ParkOnFinish = CurrentSchema?.ParkOnFinish ?? true,
                VacuumEnabled = CurrentSchema?.VacuumEnabled ?? true,
                PlotterMode = Properties.Settings.Default.DevicePlotterControlIndex == 1 ? "z" : "servo",
                Tools = toolSummaries,
                Settings = SchemaSettingsSnapshot.Capture()
            };

            CurrentSchema = store.Save(new SchemaSaveRequest
            {
                Schema = newSchema,
                SourceFilePath = (!string.IsNullOrEmpty(sourcePath) && File.Exists(sourcePath)) ? sourcePath : null,
                GCodeContent = ReadCurrentGCode?.Invoke() ?? "",
                ToolsXmlContent = ToolList.WriteXMLToString(),
                ThumbnailPngBytes = CaptureThumbnailPng?.Invoke()
            });

            IsAdHocJob = false;
            HasTemporaryChanges = false;
            return BuildState();
        }

        private Dictionary<string, object> BuildState()
        {
            Dimensions d = VisuGCode.xyzSize;
            double width = d.dimx > 0 ? d.dimx : (CurrentSchema?.WidthMm ?? 0);
            double height = d.dimy > 0 ? d.dimy : (CurrentSchema?.HeightMm ?? 0);
            double singleSec = ReadEstimatedSeconds?.Invoke() ?? 0;
            if (singleSec <= 0 && CurrentSchema != null)
                singleSec = CurrentSchema.EstimatedSeconds;

            string gcode = ReadCurrentGCode?.Invoke() ?? "";
            int lines = !string.IsNullOrEmpty(gcode)
                ? gcode.Split('\n').Length
                : (CurrentSchema?.LineCount ?? 0);

            double maxRangeX = (double)Properties.Settings.Default.machineLimitsRangeX;
            double maxRangeY = (double)Properties.Settings.Default.machineLimitsRangeY;
            bool fitsLimits = (maxRangeX <= 0 || width <= maxRangeX) && (maxRangeY <= 0 || height <= maxRangeY);

            var tools = new List<Dictionary<string, object>>();
            if (CurrentSchema?.Tools != null && CurrentSchema.Tools.Count > 0)
            {
                foreach (SchemaToolSummary t in CurrentSchema.Tools)
                {
                    ToolTypeDefinition def = ToolTypeCatalog.GetOrDefault(t.ToolType);
                    tools.Add(new Dictionary<string, object>
                    {
                        { "toolNr", t.ToolNr },
                        { "name", t.Name ?? def.LabelTr },
                        { "colorHex", t.ColorHex ?? "#1f1e1c" },
                        { "badge", def.Badge },
                        { "feedXY", Math.Round(t.FeedXY, 0) }
                    });
                }
            }
            else
            {
                foreach (ToolProperty tp in ToolList.toolListArray)
                {
                    ToolTypeDefinition def = ToolTypeCatalog.GetOrDefault(tp.ToolType);
                    tools.Add(new Dictionary<string, object>
                    {
                        { "toolNr", (int)tp.ToolNr },
                        { "name", tp.ToolName ?? def.LabelTr },
                        { "colorHex", ColorTranslator.ToHtml(tp.GroupColor) },
                        { "badge", def.Badge },
                        { "feedXY", Math.Round(tp.Plotter.FeedXY, 0) }
                    });
                }
            }

            return new Dictionary<string, object>
            {
                { "type", "state" },
                { "hasSchema", CurrentSchema != null },
                { "isAdHoc", IsAdHocJob },
                { "schemaId", CurrentSchema?.Id ?? "" },
                { "name", CurrentSchema?.Name ?? (string.IsNullOrEmpty(AdHocTitle) ? "Seçili İş Yok" : AdHocTitle) },
                { "notes", CurrentSchema?.Notes ?? "" },
                { "copies", PlannedCopies },
                { "defaultCopies", CurrentSchema?.DefaultCopies ?? PlannedCopies },
                { "vacuumEnabled", CurrentSchema?.VacuumEnabled ?? true },
                { "widthMm", Math.Round(width, 1) },
                { "heightMm", Math.Round(height, 1) },
                { "singleSeconds", Math.Round(singleSec, 0) },
                { "totalSeconds", Math.Round(singleSec * PlannedCopies, 0) },
                { "lineCount", lines },
                { "plotterMode", CurrentSchema?.PlotterMode ?? (Properties.Settings.Default.DevicePlotterControlIndex == 1 ? "z" : "servo") },
                { "hasTemporaryChanges", HasTemporaryChanges },
                { "connected", Grbl.isConnected },
                { "machineState", StateNames.Label(Grbl.Status) },
                { "tools", tools },
                { "checks", new Dictionary<string, object>
                    {
                        { "codeReady", lines > 1 || width > 0 || height > 0 },
                        { "fitsLimits", fitsLimits },
                        { "rangeX", Math.Round(maxRangeX, 0) },
                        { "rangeY", Math.Round(maxRangeY, 0) },
                        { "toolsReady", tools.Count > 0 },
                        { "connected", Grbl.isConnected }
                    }
                }
            };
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

        private static double Num(Dictionary<string, object> p, string key, double fallback)
        {
            object raw = Get(p, key);
            if (raw == null) return fallback;
            if (StoredNumber.TryParse(Text(raw), out decimal dec)) return (double)dec;
            return double.TryParse(Text(raw), NumberStyles.Float, CultureInfo.InvariantCulture, out double d) ? d : fallback;
        }
    }
}
