/*  Alet Varsayilanlari (Tool Defaults) WebUI koprusu.
 *
 *  Her alet turunun (kalem, surukleme bicagi, tegetsel bicak, osilasyonlu bicak,
 *  doner bicak, kiss-cut, kirim, firca, ozel) varsayilan cap, hiz, paso, Z ve PWM
 *  degerlerini kalici olarak (data/tool-defaults.json) duzenlemeyi saglar.
 *
 *  Bir semaya yeni alet eklendiginde bu varsayilanlarla gelir; sema icinde
 *  yapilan degisiklikler yalnizca o semayi etkiler.
 */

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Web.Script.Serialization;

namespace GrblPlotter.WebUI
{
    internal sealed class ToolDefaultsBridge
    {
        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();
        private readonly JavaScriptSerializer js = new JavaScriptSerializer();
        private readonly string storagePath;

        public event EventHandler<string> StateChanged;
        public event EventHandler DefaultsUpdated;
        public event EventHandler CloseRequested;

        public ToolDefaultsBridge(string defaultsFilePath)
        {
            storagePath = defaultsFilePath ?? "";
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
                Logger.Warn(err, "ToolDefaultsBridge cozulemeyen mesaj");
                return null;
            }
            if (msg == null || !msg.TryGetValue("type", out object tObj))
                return null;

            string type = Text(tObj);
            try
            {
                switch (type)
                {
                    case "load":
                        return js.Serialize(BuildState());

                    case "saveTool":
                        {
                            string id = Text(Get(msg, "id"));
                            if (string.IsNullOrWhiteSpace(id))
                                return js.Serialize(Failed("Geçersiz alet türü."));

                            var patch = new ToolTypeDefaultOverride
                            {
                                Id = id,
                                Diameter = (float)Num(msg, "diameter", 0.5),
                                FeedXY = (float)Num(msg, "feedXY", 1500),
                                FeedZ = (float)Num(msg, "feedZ", 500),
                                Passes = Math.Max(1, (int)Math.Round(Num(msg, "passes", 1))),
                                SaveZ = (float)Num(msg, "saveZ", 5.0),
                                FinalZ = (float)Num(msg, "finalZ", -0.5),
                                SaveS = (float)Num(msg, "saveS", 200),
                                FinalS = (float)Num(msg, "finalS", 800)
                            };

                            if (!ToolTypeCatalog.UpdateDefaults(id, patch))
                                return js.Serialize(Failed("Alet türü bulunamadı: " + id));

                            ToolTypeCatalog.SaveUserDefaults(storagePath);
                            DefaultsUpdated?.Invoke(this, EventArgs.Empty);
                            return js.Serialize(BuildState("'" + ToolTypeCatalog.GetOrDefault(id).LabelTr + "' varsayılanları kaydedildi."));
                        }

                    case "resetTool":
                        {
                            string id = Text(Get(msg, "id"));
                            if (!ToolTypeCatalog.ResetToolToFactory(id, storagePath))
                                return js.Serialize(Failed("Alet türü bulunamadı."));
                            DefaultsUpdated?.Invoke(this, EventArgs.Empty);
                            return js.Serialize(BuildState("Seçili alet fabrika varsayılanına döndürüldü."));
                        }

                    case "resetAll":
                        ToolTypeCatalog.ResetAllToFactory(storagePath);
                        DefaultsUpdated?.Invoke(this, EventArgs.Empty);
                        return js.Serialize(BuildState("Tüm aletler fabrika varsayılanlarına döndürüldü."));

                    case "close":
                        CloseRequested?.Invoke(this, EventArgs.Empty);
                        return null;

                    default:
                        return null;
                }
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "ToolDefaultsBridge hata ({0})", type);
                return js.Serialize(Failed(ex.Message));
            }
        }

        private Dictionary<string, object> BuildState(string toast = "")
        {
            var list = new List<Dictionary<string, object>>();
            foreach (ToolTypeDefinition d in ToolTypeCatalog.GetAll())
            {
                list.Add(new Dictionary<string, object>
                {
                    { "id", d.Id },
                    { "label", d.LabelTr },
                    { "description", d.DescriptionTr },
                    { "badge", d.Badge },
                    { "diameter", Math.Round(d.DefaultDiameter, 3) },
                    { "feedXY", Math.Round(d.DefaultFeedXY, 1) },
                    { "feedZ", Math.Round(d.DefaultFeedZ, 1) },
                    { "passes", d.DefaultPasses },
                    { "saveZ", Math.Round(d.DefaultSaveZ, 3) },
                    { "finalZ", Math.Round(d.DefaultFinalZ, 3) },
                    { "saveS", Math.Round(d.DefaultSaveS, 1) },
                    { "finalS", Math.Round(d.DefaultFinalS, 1) }
                });
            }

            return new Dictionary<string, object>
            {
                { "type", "state" },
                { "items", list },
                { "toast", toast ?? "" }
            };
        }

        private static Dictionary<string, object> Failed(string reason)
        {
            return new Dictionary<string, object> { { "type", "error" }, { "reason", reason ?? "Hata" } };
        }

        private static object Get(Dictionary<string, object> d, string key)
        {
            return d != null && d.TryGetValue(key, out object v) ? v : null;
        }

        private static string Text(object v)
        {
            return v == null ? "" : Convert.ToString(v, CultureInfo.InvariantCulture);
        }

        private static double Num(Dictionary<string, object> d, string key, double fallback)
        {
            object raw = Get(d, key);
            if (raw == null) return fallback;
            if (raw is double dd) return dd;
            if (raw is int ii) return ii;
            if (raw is decimal dec) return (double)dec;
            string s = Text(raw).Replace(',', '.');
            return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed) ? parsed : fallback;
        }
    }
}
