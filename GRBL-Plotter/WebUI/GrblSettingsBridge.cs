/*  GRBL Donanim Parametreleri ($$) WebUI Koprusu — eski GrblSetupForm'un tam karsiligi.
 *
 *  Bagli makineden okunan $0..$199 ayarlarini kategori, arama, aciklama (GrblCodeTables)
 *  ve dogrudan $N=deger yazma destegiyle sunar; ayrica .txt yedek disa/ice aktarmayi destekler.
 */

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Web.Script.Serialization;

namespace GrblPlotter.WebUI
{
    internal sealed class GrblSettingsBridge
    {
        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();
        private readonly JavaScriptSerializer js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };

        public event EventHandler<string> StateChanged;
        public event EventHandler<string> CommandRequested; // "$$" veya "$100=80.000"
        public event EventHandler ExportRequested;
        public event EventHandler ImportRequested;
        public event EventHandler CloseRequested;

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
                Logger.Warn(err, "GrblSettingsBridge cozulemeyen mesaj: {0}", json);
                return null;
            }

            if (msg == null || !msg.TryGetValue("type", out object typeObj))
                return null;

            string type = Text(typeObj);
            switch (type)
            {
                case "load":
                    return js.Serialize(BuildState());

                case "refresh":
                    if (!Grbl.isConnected)
                        return js.Serialize(Failed("Makine bağlı değil — önce bağlantı kurun."));
                    CommandRequested?.Invoke(this, "$$");
                    return js.Serialize(BuildState());

                case "set":
                    return js.Serialize(WriteSingleSetting(msg));

                case "export":
                    ExportRequested?.Invoke(this, EventArgs.Empty);
                    return js.Serialize(BuildState());

                case "import":
                    ImportRequested?.Invoke(this, EventArgs.Empty);
                    return js.Serialize(BuildState());

                case "close":
                    CloseRequested?.Invoke(this, EventArgs.Empty);
                    return null;

                default:
                    return null;
            }
        }

        private Dictionary<string, object> WriteSingleSetting(Dictionary<string, object> msg)
        {
            if (!Grbl.isConnected)
                return Failed("Makine bağlı değil.");

            int id = (int)Num(msg, "id", -1);
            if (id < 0 || id > 255)
                return Failed("Geçersiz parametre numarası: $" + id);

            object rawVal = Get(msg, "value");
            if (rawVal == null || !StoredNumber.TryParse(Text(rawVal), out decimal val))
                return Failed("Geçersiz sayısal değer.");

            bool isFloat = (id >= 100) || id == 11 || id == 12 || id == 24 || id == 25 || id == 27;
            string formatted = isFloat
                ? val.ToString("0.###", CultureInfo.InvariantCulture)
                : Math.Round(val, 0).ToString("0", CultureInfo.InvariantCulture);

            string cmd = "$" + id.ToString(CultureInfo.InvariantCulture) + "=" + formatted;
            Grbl.SetSettings(id, formatted);
            CommandRequested?.Invoke(this, cmd);
            return BuildState();
        }

        public static string ExportBackupText()
        {
            var sb = new StringBuilder();
            sb.AppendLine("; GRBL-Plotter Donanım Parametre Yedeği");
            for (int i = 0; i < 200; i++)
            {
                float val = Grbl.GetSetting(i);
                if (val > -1f)
                {
                    bool isFloat = (i >= 100) || i == 11 || i == 12 || i == 24 || i == 25 || i == 27;
                    string vStr = isFloat
                        ? val.ToString("0.###", CultureInfo.InvariantCulture)
                        : val.ToString("0", CultureInfo.InvariantCulture);
                    string desc = Grbl.GetSettingDescription(i.ToString(CultureInfo.InvariantCulture));
                    sb.AppendFormat(CultureInfo.InvariantCulture, "${0}={1} ; {2}\r\n", i, vStr, desc);
                }
            }
            return sb.ToString();
        }

        public int ApplyBackupLines(IEnumerable<string> lines)
        {
            if (!Grbl.isConnected || lines == null) return 0;
            int sent = 0;
            foreach (string rawLine in lines)
            {
                string line = (rawLine ?? "").Trim();
                int semi = line.IndexOf(';');
                if (semi >= 0) line = line.Substring(0, semi).Trim();
                if (!line.StartsWith("$", StringComparison.Ordinal) || !line.Contains("=")) continue;

                string[] parts = line.Substring(1).Split(new[] { '=' }, 2);
                if (parts.Length != 2) continue;
                if (!StoredNumber.TryParseInt(parts[0], out int id) || id < 0 || id > 255) continue;
                if (!StoredNumber.TryParse(parts[1], out decimal val)) continue;

                string cleanVal = val.ToString("0.###", CultureInfo.InvariantCulture);
                Grbl.SetSettings(id, cleanVal);
                CommandRequested?.Invoke(this, "$" + id.ToString(CultureInfo.InvariantCulture) + "=" + cleanVal);
                sent++;
            }
            return sent;
        }

        private static string CategoryFor(int id)
        {
            if (id >= 100 && id < 110) return "steps";     // Step/mm kalibrasyonu
            if (id >= 110 && id < 130) return "motion";    // Maks hiz & ivme
            if (id >= 130 && id < 140) return "limits";    // Calisma alani
            if (id >= 20 && id <= 27) return "limits";     // Yumusak/sert limit & Homing
            if (id >= 30 && id <= 32) return "spindle";    // PWM / Lazer / Servo
            return "general";                              // Darbe, maske, raporlama
        }

        private static Dictionary<string, object> BuildState()
        {
            var items = new List<Dictionary<string, object>>();
            for (int i = 0; i < 200; i++)
            {
                float val = Grbl.GetSetting(i);
                if (val <= -1f) continue;

                bool isFloat = (i >= 100) || i == 11 || i == 12 || i == 24 || i == 25 || i == 27;
                items.Add(new Dictionary<string, object>
                {
                    { "id", i },
                    { "code", "$" + i.ToString(CultureInfo.InvariantCulture) },
                    { "value", isFloat ? Math.Round(val, 3) : Math.Round(val, 0) },
                    { "isFloat", isFloat },
                    { "category", CategoryFor(i) },
                    { "description", Grbl.GetSettingDescription(i.ToString(CultureInfo.InvariantCulture)) ?? "" }
                });
            }

            return new Dictionary<string, object>
            {
                { "type", "state" },
                { "connected", Grbl.isConnected },
                { "version", Grbl.isConnected ? (StateNames.Label(Grbl.Status)) : "Bağlı değil" },
                { "items", items }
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
