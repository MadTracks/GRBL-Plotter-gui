/*  Sekil / Metin / Barkod ureticileri icin ortak "Hedef Katman / Baslik" yardimcisi.
 *
 *  Kullanici uretici penceresinden mevcut bir katmani (T1, T2...) secebilir ya da
 *  "+ Yeni Katman Olustur" diyerek sectigi alet turunun (kalem, surukleme bicagi,
 *  kirim tekerlegi vb.) varsayilan ayarlariyla yeni bir baslik olusturup uretilen
 *  G-code'u dogrudan o katmana baglayabilir.
 */

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace GrblPlotter.WebUI
{
    internal static class GeneratorLayerHelper
    {
        private static readonly string[] Palette = { "#1f1e1c", "#ff5a1f", "#2f6f9e", "#2f8f4e", "#8b7cff", "#c83228" };

        public static List<Dictionary<string, object>> BuildLayersPayload()
        {
            var list = new List<Dictionary<string, object>>();
            foreach (ToolProperty tp in ToolList.toolListArray)
            {
                ToolTypeDefinition def = ToolTypeCatalog.GetOrDefault(tp.ToolType);
                list.Add(new Dictionary<string, object>
                {
                    { "toolNr", (int)tp.ToolNr },
                    { "name", string.IsNullOrWhiteSpace(tp.ToolName) ? def.LabelTr : tp.ToolName },
                    { "toolType", def.Id },
                    { "badge", def.Badge },
                    { "colorHex", ToHex6(tp.GroupColor) },
                    { "feedXY", Math.Round(tp.Plotter.FeedXY, 0) },
                    { "feedZ", Math.Round(tp.Plotter.FeedZ, 0) },
                    { "diameter", Math.Round(tp.Plotter.Diameter, 2) },
                    { "finalZ", Math.Round(tp.Plotter.FinalZ, 2) }
                });
            }
            return list;
        }

        public static List<Dictionary<string, object>> BuildToolCatalogPayload()
        {
            return ToolTypeCatalog.GetAll().Select(c => new Dictionary<string, object>
            {
                { "id", c.Id },
                { "label", c.LabelTr },
                { "badge", c.Badge }
            }).ToList();
        }

        /// <summary>
        /// targetToolNr > 0 ise mevcut basligi doner.
        /// targetToolNr == -1 ise newToolType turunde yeni bir baslik/katman olusturur ve ToolList'e ekler.
        /// targetToolNr == 0 ise null doner (varsayilan davranis).
        /// </summary>
        public static ToolProperty ResolveOrCreateTool(int targetToolNr, string newToolType, out bool createdNew)
        {
            createdNew = false;
            if (targetToolNr > 0)
            {
                int idx = ToolList.GetToolListIndexByToolNr(targetToolNr);
                if (idx >= 0 && idx < ToolList.toolListArray.Count)
                    return ToolList.toolListArray[idx];
                return null;
            }

            if (targetToolNr == -1)
            {
                ToolTypeDefinition def = ToolTypeCatalog.GetOrDefault(newToolType);
                short nextNr = (short)(ToolList.toolListArray.Count == 0
                    ? 1
                    : (ToolList.toolListArray.Max(t => t.ToolNr) + 1));
                string hex = Palette[(nextNr - 1) % Palette.Length];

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
                createdNew = true;
                return tp;
            }

            return null;
        }

        /// <summary>
        /// Graphic.GCode (Metin / Barkod vb.) ciktisindaki Group/Figure XML etiketlerini
        /// secili katmanin rengi, ToolNr ve ToolName bilgisiyle gunceller.
        /// </summary>
        public static string RetagGCodeForTool(string gcode, ToolProperty tool)
        {
            if (string.IsNullOrEmpty(gcode) || tool == null) return gcode;

            string hexNoHash = ToHex6(tool.GroupColor).TrimStart('#');
            string nrStr = tool.ToolNr.ToString(CultureInfo.InvariantCulture);
            string safeName = (tool.ToolName ?? "Tool").Replace("\"", "'");
            string widthStr = tool.Plotter.Diameter.ToString("0.00", CultureInfo.InvariantCulture);

            string updated = Regex.Replace(gcode, @"PenColor=""[^""]*""", "PenColor=\"" + hexNoHash + "\"");
            updated = Regex.Replace(updated, @"ToolNr=""[^""]*""", "ToolNr=\"" + nrStr + "\"");
            updated = Regex.Replace(updated, @"ToolName=""[^""]*""", "ToolName=\"" + safeName + "\"");
            updated = Regex.Replace(updated, @"PenWidth=""[^""]*""", "PenWidth=\"" + widthStr + "\"");
            return updated;
        }

        public static string ToHex6(Color c)
        {
            return string.Format(CultureInfo.InvariantCulture, "#{0:x2}{1:x2}{2:x2}", c.R, c.G, c.B);
        }

        private static readonly Regex GroupToolNrRegex = new Regex(@"ToolNr=""(\d+)""", RegexOptions.Compiled);

        /// <summary>
        /// Sema duzenleyicide mevcut cizimin uzerine sonradan eklenen Sekil / Metin / Barkod
        /// (&lt;Group Type="Shape|Text|Barcode|QR"&gt; ... &lt;/Group&gt;) bloklarini ayiklar.
        /// Boylece kaynak SVG/DXF yeniden ice aktarildiginda eklenen sekiller silinmez.
        /// </summary>
        public static List<string> ExtractAddedGeneratorGroups(string gcode)
        {
            var result = new List<string>();
            if (string.IsNullOrEmpty(gcode)) return result;

            string[] lines = gcode.Replace("\r\n", "\n").Split('\n');
            bool capturing = false;
            var current = new StringBuilder();

            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (!capturing && line.IndexOf("<Group", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    if (IsAddedGeneratorGroupHeader(line))
                    {
                        capturing = true;
                        current.Clear();
                        current.AppendLine(line);
                        continue;
                    }
                }

                if (capturing)
                {
                    current.AppendLine(line);
                    if (line.IndexOf("</Group>", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        result.Add(current.ToString());
                        capturing = false;
                        current.Clear();
                    }
                }
            }
            return result;
        }

        private static bool IsAddedGeneratorGroupHeader(string line)
        {
            return line.IndexOf("Type=\"Shape\"", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   line.IndexOf("Type=\"Text\"", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   line.IndexOf("Type=\"Barcode\"", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   line.IndexOf("Type=\"QR\"", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>
        /// Ayiklanmis sekil/metin/barkod gruplarini yeniden ice aktarilmis G-code'un
        /// ilk &lt;Group&gt; (veya &lt;Figure&gt;) satirinin hemen onune geri yerlestirir.
        /// </summary>
        public static string ReinsertGeneratorGroups(string baseGCode, IReadOnlyList<string> preservedGroups)
        {
            if (string.IsNullOrEmpty(baseGCode) || preservedGroups == null || preservedGroups.Count == 0)
                return baseGCode;

            var insertedBlock = new StringBuilder();
            foreach (string grp in preservedGroups)
            {
                if (!string.IsNullOrWhiteSpace(grp))
                    insertedBlock.Append(grp.TrimEnd()).Append("\r\n");
            }
            if (insertedBlock.Length == 0) return baseGCode;

            string[] lines = baseGCode.Replace("\r\n", "\n").Split('\n');
            int insertIdx = -1;
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i].IndexOf("<Group", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    lines[i].IndexOf("<Figure", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    insertIdx = i;
                    break;
                }
            }

            var sb = new StringBuilder(baseGCode.Length + insertedBlock.Length + 32);
            if (insertIdx < 0)
            {
                sb.Append(baseGCode.TrimEnd()).Append("\r\n").Append(insertedBlock);
                return sb.ToString();
            }

            for (int i = 0; i < lines.Length; i++)
            {
                if (i == insertIdx)
                    sb.Append(insertedBlock);
                sb.Append(lines[i]);
                if (i < lines.Length - 1)
                    sb.Append("\r\n");
            }
            return sb.ToString();
        }

        /// <summary>
        /// G-code icindeki her &lt;Group ToolNr="N"&gt; ve icindeki &lt;Figure&gt; satirlarinin
        /// PenColor ve ToolName etiketlerini ToolList.toolListArray'deki guncel baslik rengiyle
        /// senkronize eder. Boylece editorde katman rengi degistiginde 2D kanvas rengi de aninda degisir.
        /// </summary>
        public static string SyncToolColorsInGCode(string gcode)
        {
            if (string.IsNullOrEmpty(gcode) || ToolList.toolListArray.Count == 0)
                return gcode;

            string[] lines = gcode.Replace("\r\n", "\n").Split('\n');
            ToolProperty activeTool = null;
            bool changed = false;

            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (line.IndexOf("<Group", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    Match m = GroupToolNrRegex.Match(line);
                    if (m.Success && int.TryParse(m.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int toolNr))
                    {
                        int idx = ToolList.GetToolListIndexByToolNr(toolNr);
                        activeTool = (idx >= 0 && idx < ToolList.toolListArray.Count) ? ToolList.toolListArray[idx] : null;
                    }
                    else
                    {
                        activeTool = null;
                    }

                    if (activeTool != null)
                    {
                        string updated = ApplyToolColorToTagLine(line, activeTool);
                        if (!string.Equals(updated, line, StringComparison.Ordinal))
                        {
                            lines[i] = updated;
                            changed = true;
                        }
                    }
                }
                else if (line.IndexOf("</Group>", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    activeTool = null;
                }
                else if (activeTool != null && line.IndexOf("<Figure", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    string updated = ApplyToolColorToTagLine(line, activeTool);
                    if (!string.Equals(updated, line, StringComparison.Ordinal))
                    {
                        lines[i] = updated;
                        changed = true;
                    }
                }
            }

            return changed ? string.Join("\r\n", lines) : gcode;
        }

        private static string ApplyToolColorToTagLine(string line, ToolProperty tool)
        {
            string hexNoHash = ToHex6(tool.GroupColor).TrimStart('#');
            string safeName = (tool.ToolName ?? "Tool").Replace("\"", "'");
            string updated = Regex.Replace(line, @"PenColor=""[^""]*""", "PenColor=\"" + hexNoHash + "\"");
            if (updated.IndexOf("ToolName=", StringComparison.OrdinalIgnoreCase) >= 0)
                updated = Regex.Replace(updated, @"ToolName=""[^""]*""", "ToolName=\"" + safeName + "\"");
            return updated;
        }
    }
}
