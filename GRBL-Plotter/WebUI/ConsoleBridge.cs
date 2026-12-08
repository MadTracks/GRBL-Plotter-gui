/*  Seri Komut Konsolu & Tanilama WebUI Koprusu — eski "COM CNC" penceresinin
 *  modern WebUI karsiligi.
 *
 *  Canli seri/TCP gunluk satirlarini aktarir, hizli tanilama sorgularini ($I, $$,
 *  $G, $#, $X, $H) ve akis disinda manuel komut gonderimini yonetir.
 */

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Web.Script.Serialization;

namespace GrblPlotter.WebUI
{
    internal sealed class ConsoleBridge
    {
        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();
        private const int MaxBufferedLines = 400;

        private readonly List<string> buffer = new List<string>();
        private readonly JavaScriptSerializer js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };

        public event EventHandler<string> StateChanged;
        public event EventHandler<string> CommandRequested;
        public event EventHandler<byte> RealtimeRequested;
        public event EventHandler ClearBackendLogRequested;
        public event EventHandler OpenConnectionRequested;
        public event EventHandler CloseRequested;

        public Func<bool> IsStreamingGetter { get; set; } = () => false;
        public Func<string> EndpointGetter { get; set; } = () => "";

        public void SeedInitialLines(IEnumerable<string> lines)
        {
            buffer.Clear();
            if (lines == null) return;
            foreach (string line in lines)
            {
                if (!string.IsNullOrWhiteSpace(line))
                    AppendLineInternal(line);
            }
        }

        public void AppendLine(string line)
        {
            if (string.IsNullOrEmpty(line)) return;
            AppendLineInternal(line);
            StateChanged?.Invoke(this, js.Serialize(new Dictionary<string, object>
            {
                { "type", "append" },
                { "line", line },
                { "connected", Grbl.isConnected },
                { "stateLabel", StateNames.Label(Grbl.Status) }
            }));
        }

        private void AppendLineInternal(string line)
        {
            buffer.Add(line.TrimEnd('\r', '\n'));
            if (buffer.Count > MaxBufferedLines)
                buffer.RemoveRange(0, buffer.Count - MaxBufferedLines);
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
                Logger.Warn(err, "ConsoleBridge cozulemeyen mesaj: {0}", json);
                return null;
            }

            if (msg == null || !msg.TryGetValue("type", out object typeObj))
                return null;

            switch (Text(typeObj))
            {
                case "load":
                    return js.Serialize(BuildState());

                case "send":
                    return js.Serialize(SendLine(Text(Get(msg, "command"))));

                case "realtime":
                    return js.Serialize(SendRealtime(Text(Get(msg, "name"))));

                case "clear":
                    buffer.Clear();
                    ClearBackendLogRequested?.Invoke(this, EventArgs.Empty);
                    return js.Serialize(BuildState());

                case "openConnect":
                    OpenConnectionRequested?.Invoke(this, EventArgs.Empty);
                    return js.Serialize(BuildState());

                case "close":
                    CloseRequested?.Invoke(this, EventArgs.Empty);
                    return null;

                default:
                    return null;
            }
        }

        private Dictionary<string, object> SendLine(string rawCmd)
        {
            if (!Grbl.isConnected)
                return Failed("Makine bağlı değil.");
            if (IsStreamingGetter != null && IsStreamingGetter())
                return Failed("Üretim akışı sürerken manuel konsol komutu gönderilemez.");

            string trimmed = (rawCmd ?? "").Trim();
            if (string.IsNullOrEmpty(trimmed))
                return BuildState();

            AppendLineInternal("> " + trimmed);
            CommandRequested?.Invoke(this, trimmed);
            return BuildState();
        }

        private Dictionary<string, object> SendRealtime(string name)
        {
            if (!Grbl.isConnected)
                return Failed("Makine bağlı değil.");

            byte code = 0;
            switch (name)
            {
                case "status": code = (byte)'?'; break;
                case "hold": code = 0x21; break;
                case "resume": code = 0x7E; break;
                case "softReset": code = 0x18; break;
            }
            if (code == 0) return Failed("Bilinmeyen gerçek zamanlı sinyal: " + name);

            RealtimeRequested?.Invoke(this, code);
            return BuildState();
        }

        private Dictionary<string, object> BuildState()
        {
            return new Dictionary<string, object>
            {
                { "type", "state" },
                { "connected", Grbl.isConnected },
                { "streaming", IsStreamingGetter != null && IsStreamingGetter() },
                { "endpoint", EndpointGetter != null ? (EndpointGetter() ?? "") : "" },
                { "stateLabel", StateNames.Label(Grbl.Status) },
                { "lines", new List<string>(buffer) }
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
    }
}
