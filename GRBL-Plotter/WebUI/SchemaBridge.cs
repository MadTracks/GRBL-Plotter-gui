/*  Semalar (Kutuphane) ekrani koprusu.
 *
 *  Operator uygulamayi actiginda ilk gordugu ekrandir: kayitli is semalarini
 *  listeler, arar, onizlemeye secer ("select"), duzenleyiciye acar ("edit"),
 *  yeni sema baslatir ("create"), cogaltir ("duplicate"), siler ("delete")
 *  veya .zip disa/ice aktarir.
 */

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Web.Script.Serialization;

namespace GrblPlotter.WebUI
{
    internal sealed class SchemaBridge
    {
        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();

        private readonly SchemaStore store;
        private readonly JavaScriptSerializer js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };

        public event EventHandler<string> SchemaSelected;
        public event EventHandler<string> SchemaEditRequested;
        public event EventHandler NewSchemaRequested;
        public event EventHandler OpenQuickFileRequested;
        public event EventHandler ImportZipRequested;
        public event EventHandler<string> ExportZipRequested;
        public event EventHandler ImportQrRequested;
        public event EventHandler<string> ExportQrRequested;
        public event EventHandler<string> StateChanged;

        public string SelectedId { get; set; } = "";

        public SchemaBridge(SchemaStore explicitStore = null)
        {
            store = explicitStore ?? new SchemaStore();
        }

        public SchemaStore Store => store;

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
                Logger.Warn(err, "SchemaBridge cozulemeyen mesaj: {0}", json);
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

                    case "focus":
                        SelectedId = Text(Get(msg, "id"));
                        return js.Serialize(BuildState());

                    case "select":
                        {
                            string id = Text(Get(msg, "id"));
                            if (!store.Exists(id))
                                return js.Serialize(Failed("Şema bulunamadı: " + id));
                            SelectedId = id;
                            SchemaSelected?.Invoke(this, id);
                            return js.Serialize(BuildState());
                        }

                    case "edit":
                        {
                            string id = Text(Get(msg, "id"));
                            if (!store.Exists(id))
                                return js.Serialize(Failed("Şema bulunamadı: " + id));
                            SelectedId = id;
                            SchemaEditRequested?.Invoke(this, id);
                            return js.Serialize(BuildState());
                        }

                    case "create":
                        NewSchemaRequested?.Invoke(this, EventArgs.Empty);
                        return js.Serialize(BuildState());

                    case "openQuickFile":
                        OpenQuickFileRequested?.Invoke(this, EventArgs.Empty);
                        return js.Serialize(BuildState());

                    case "duplicate":
                        {
                            string id = Text(Get(msg, "id"));
                            string newName = Text(Get(msg, "name"));
                            JobSchema copy = store.Duplicate(id, string.IsNullOrWhiteSpace(newName) ? null : newName);
                            SelectedId = copy.Id;
                            return js.Serialize(BuildState());
                        }

                    case "delete":
                        {
                            string id = Text(Get(msg, "id"));
                            if (!store.Delete(id))
                                return js.Serialize(Failed("Şema silinemedi: " + id));
                            if (string.Equals(SelectedId, id, StringComparison.Ordinal))
                                SelectedId = "";
                            return js.Serialize(BuildState());
                        }

                    case "importZip":
                        ImportZipRequested?.Invoke(this, EventArgs.Empty);
                        return js.Serialize(BuildState());

                    case "exportZip":
                        {
                            string id = Text(Get(msg, "id"));
                            ExportZipRequested?.Invoke(this, id);
                            return js.Serialize(BuildState());
                        }

                    case "importQr":
                        ImportQrRequested?.Invoke(this, EventArgs.Empty);
                        return js.Serialize(BuildState());

                    case "exportQr":
                        {
                            string id = Text(Get(msg, "id"));
                            ExportQrRequested?.Invoke(this, id);
                            return js.Serialize(BuildState());
                        }

                    default:
                        return null;
                }
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "SchemaBridge islem hatasi ({0})", type);
                return js.Serialize(Failed(ex.Message));
            }
        }

        private Dictionary<string, object> BuildState()
        {
            List<JobSchema> list;
            try
            {
                list = store.List();
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "Şema listesi okunamadı");
                list = new List<JobSchema>();
            }

            if (list.Count > 0 && (string.IsNullOrEmpty(SelectedId) || !list.Any(s => s.Id == SelectedId)))
            {
                SelectedId = list[0].Id;
            }

            var items = new List<Dictionary<string, object>>(list.Count);
            foreach (JobSchema s in list)
            {
                string thumbDataUrl = "";
                try
                {
                    byte[] thumb = store.ReadThumbnailBytes(s.Id);
                    if (thumb != null && thumb.Length > 0)
                        thumbDataUrl = "data:image/png;base64," + Convert.ToBase64String(thumb);
                }
                catch { /* bozuk kucuk resmi atla */ }

                var tools = new List<Dictionary<string, object>>();
                if (s.Tools != null)
                {
                    foreach (SchemaToolSummary t in s.Tools)
                    {
                        ToolTypeDefinition def = ToolTypeCatalog.GetOrDefault(t.ToolType);
                        tools.Add(new Dictionary<string, object>
                        {
                            { "toolNr", t.ToolNr },
                            { "name", t.Name ?? "" },
                            { "colorHex", string.IsNullOrEmpty(t.ColorHex) ? "#1f1e1c" : t.ColorHex },
                            { "toolType", def.Id },
                            { "toolTypeLabel", def.LabelTr },
                            { "badge", def.Badge },
                            { "diameterMm", Math.Round(t.DiameterMm, 2) },
                            { "feedXY", Math.Round(t.FeedXY, 0) }
                        });
                    }
                }

                items.Add(new Dictionary<string, object>
                {
                    { "id", s.Id },
                    { "name", s.Name ?? "" },
                    { "notes", s.Notes ?? "" },
                    { "sourceType", s.SourceType ?? "" },
                    { "defaultCopies", s.DefaultCopies },
                    { "widthMm", Math.Round(s.WidthMm, 1) },
                    { "heightMm", Math.Round(s.HeightMm, 1) },
                    { "estimatedSeconds", Math.Round(s.EstimatedSeconds, 0) },
                    { "lineCount", s.LineCount },
                    { "originCorner", s.OriginCorner },
                    { "plotterMode", s.PlotterMode ?? "servo" },
                    { "vacuumEnabled", s.VacuumEnabled },
                    { "createdUtc", s.CreatedUtc ?? "" },
                    { "updatedUtc", s.UpdatedUtc ?? "" },
                    { "lastUsedUtc", s.LastUsedUtc ?? "" },
                    { "totalRuns", s.TotalRuns },
                    { "totalCopiesProduced", s.TotalCopiesProduced },
                    { "totalCopiesRejected", s.TotalCopiesRejected },
                    { "thumbDataUrl", thumbDataUrl },
                    { "tools", tools }
                });
            }

            return new Dictionary<string, object>
            {
                { "type", "state" },
                { "selectedId", SelectedId ?? "" },
                { "schemas", items }
            };
        }

        private static Dictionary<string, object> Failed(string reason)
        {
            return new Dictionary<string, object>
            {
                { "type", "error" },
                { "reason", reason ?? "Bilinmeyen hata" }
            };
        }

        private static object Get(Dictionary<string, object> p, string key)
        {
            return p != null && p.TryGetValue(key, out object v) ? v : null;
        }

        private static string Text(object raw)
        {
            return raw == null ? "" : Convert.ToString(raw, CultureInfo.InvariantCulture);
        }
    }
}
