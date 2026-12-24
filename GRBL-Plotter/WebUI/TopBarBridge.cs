/*  Ana pencerenin ust bandi — operator adim cubugu, aktif sema/dosya bilgisi,
 *  tema anahtari ve tiklanabilir makine baglanti gostergesi.
 *
 *  Mevcut "all" | "prepare" | "run" kiplerinin yaninda yeni sema tabanli operator
 *  kiplerini ("schemas" | "editor" | "preview") destekler. Kipi veya cihazi kopru
 *  KENDI BASINA degistirmez — yalnizca MainForm'a olay bildirir; form uygulayip
 *  RefreshTopBar ile geri yazar.
 */

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Web.Script.Serialization;

namespace GrblPlotter.WebUI
{
    internal sealed class TopBarBridge
    {
        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();

        private static readonly HashSet<string> ValidModes = new HashSet<string>(StringComparer.Ordinal)
        {
            "all",
            "prepare",
            "run",
            "schemas",
            "editor",
            "preview"
        };

        /// <summary>Kullanici kip degistirdi.</summary>
        public event EventHandler<string> ModeChanged;

        /// <summary>Kullanici cihaz secti.</summary>
        public event EventHandler<int> DeviceChanged;

        /// <summary>Kullanici ust banttan baglanti penceresini acmak istedi.</summary>
        public event EventHandler OpenConnectionRequested;

        /// <summary>Kullanici ust banttan modern Araclar & Islemler penceresini acmak istedi.</summary>
        public event EventHandler OpenToolsRequested;

        /// <summary>Kullanici tema degistirdi ("te" | "dark").</summary>
        public event EventHandler<string> ThemeChanged;

        /// <summary>Kullanici Basit Mod / Gelismis Mod degistirdi.</summary>
        public event EventHandler<bool> BasicModeChanged;

        /// <summary>Sayfaya gonderilecek durum.</summary>
        public event EventHandler<string> StateChanged;

        private readonly JavaScriptSerializer js = new JavaScriptSerializer();

        public string FilePath { get; set; }
        public string Mode { get; set; } = "all";
        public string ActiveSchemaId { get; set; } = "";
        public string ActiveSchemaName { get; set; } = "";
        public bool IsDirty { get; set; }
        public bool CanPreview { get; set; }
        public bool BasicMode { get; set; }
        public string Theme { get; set; } = "te";
        public string ConnectionEndpoint { get; set; } = "";

        public IList<string> Devices { get; set; } = new List<string>();
        public int DeviceIndex { get; set; } = -1;

        public void PushState()
        {
            StateChanged?.Invoke(this, js.Serialize(BuildState()));
        }

        public string Handle(string json)
        {
            Dictionary<string, object> msg;
            try { msg = js.Deserialize<Dictionary<string, object>>(json); }
            catch (Exception err) { Logger.Warn(err, "Cozulemeyen mesaj: {0}", json); return null; }

            object type;
            if (msg == null || !msg.TryGetValue("type", out type)) return null;

            switch (Text(type))
            {
                case "load":
                    return js.Serialize(BuildState());

                case "setMode":
                    return js.Serialize(SetMode(Text(Get(msg, "mode"))));

                case "setDevice":
                    return js.Serialize(SetDevice((int)Num(msg, "index", -1)));

                case "openConnect":
                    OpenConnectionRequested?.Invoke(this, EventArgs.Empty);
                    return js.Serialize(BuildState());

                case "openTools":
                    OpenToolsRequested?.Invoke(this, EventArgs.Empty);
                    return js.Serialize(BuildState());

                case "setTheme":
                    {
                        string t = string.Equals(Text(Get(msg, "theme")), "dark", StringComparison.OrdinalIgnoreCase) ? "dark" : "te";
                        ThemeChanged?.Invoke(this, t);
                        return js.Serialize(BuildState());
                    }

                case "setBasicMode":
                    {
                        object raw = Get(msg, "basic");
                        bool on = raw is bool b ? b : string.Equals(Text(raw), "true", StringComparison.OrdinalIgnoreCase);
                        BasicModeChanged?.Invoke(this, on);
                        return js.Serialize(BuildState());
                    }

                default:
                    return null;
            }
        }

        private Dictionary<string, object> SetMode(string mode)
        {
            if (string.IsNullOrEmpty(mode) || !ValidModes.Contains(mode))
            {
                Logger.Warn("Bilinmeyen kip: {0}", mode);
                return Failed("bilinmeyen kip: " + mode);
            }

            ModeChanged?.Invoke(this, mode);
            return BuildState();
        }

        private Dictionary<string, object> SetDevice(int index)
        {
            if (index < 0 || index >= Devices.Count)
            {
                Logger.Warn("Gecersiz cihaz indeksi: {0}", index);
                return Failed("geçersiz cihaz: " + index);
            }

            DeviceChanged?.Invoke(this, index);
            return BuildState();
        }

        private static double Num(Dictionary<string, object> p, string key, double fallback)
        {
            object raw = Get(p, key);
            if (raw == null) return fallback;
            return double.TryParse(Text(raw), NumberStyles.Float,
                                   CultureInfo.InvariantCulture, out double parsed) ? parsed : fallback;
        }

        private Dictionary<string, object> BuildState()
        {
            string portLabel = !string.IsNullOrWhiteSpace(ConnectionEndpoint)
                ? ConnectionEndpoint
                : (Properties.Settings.Default.serialPort1 ?? "");

            return new Dictionary<string, object>
            {
                { "type", "state" },
                { "mode", Mode },
                { "fileName", ShortName(FilePath) },
                { "filePath", FilePath ?? "" },
                { "activeSchemaId", ActiveSchemaId ?? "" },
                { "activeSchemaName", ActiveSchemaName ?? "" },
                { "isDirty", IsDirty },
                { "canPreview", CanPreview },
                { "basicMode", BasicMode },
                { "theme", string.Equals(Theme, "dark", StringComparison.OrdinalIgnoreCase) ? "dark" : "te" },
                { "devices", Devices },
                { "deviceIndex", DeviceIndex },
                { "connected", Grbl.isConnected },
                { "port", portLabel },
                { "machineState", Grbl.Status.ToString() },
                { "stateLabel", StateNames.Label(Grbl.Status) },
                { "stateTone", StateNames.Tone(Grbl.Status) }
            };
        }

        private static string ShortName(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            try { return Path.GetFileName(path); }
            catch (ArgumentException) { return path; }
        }

        private static Dictionary<string, object> Failed(string reason)
        {
            return new Dictionary<string, object> {
                { "type", "error" }, { "reason", reason } };
        }

        private static object Get(Dictionary<string, object> p, string key)
        {
            return p.TryGetValue(key, out object value) ? value : null;
        }

        private static string Text(object raw, string fallback = "")
        {
            if (raw == null) return fallback;
            return Convert.ToString(raw, CultureInfo.InvariantCulture);
        }
    }
}
