/*  Web ayar ekrani ile Properties.Settings arasindaki kopru.
 *
 *  DAVRANIS BUGUNKUNUN AYNISI OLMALI. Mevcut ControlSetupForm'daki 492
 *  DataBindings'in hepsi DataSourceUpdateMode.OnPropertyChanged: kullanici bir
 *  kutuyu degistirir degistirmez ayar BELLEGE yaziliyor, diske ise form
 *  kapanirken (SaveSettings -> Settings.Default.Save). Burada da oyle:
 *  Write() bellege yazar, Persist() diske.
 *
 *  DIKKAT - KULTUR: sayfadan gelen sayilar her zaman nokta ondalikli (JSON
 *  boyle). Turkce arayuzde nokta binlik ayraci sayildigi icin donusum
 *  InvariantCulture ile yapiliyor. Bu proje bu hatayi bir kez yasadi: drill
 *  dosyasinda T1C0.0394 capi 394 inc okundu, 1 mm'lik delik 10 metre oldu.
 *  (CLAUDE.md, degismez #4.)
 *
 *  NEDEN JavaScriptSerializer: System.Web.Extensions zaten referansli ve
 *  Notifier.cs de onu kullaniyor - yeni bagimlilik eklemiyoruz.
 */

using System;
using System.Collections.Generic;
using System.Configuration;
using System.Globalization;
using System.Web.Script.Serialization;

namespace GrblPlotter.WebUI
{
    internal static class SettingsBridge
    {
        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();

        public static event EventHandler MachineLimitsChanged;

        /// <summary>Butun ayarlarin su anki degeri. Sayfa hangisini gosterecegini kendi bilir.</summary>
        public static Dictionary<string, object> ReadAll()
        {
            Dictionary<string, object> values = new Dictionary<string, object>();
            foreach (SettingsProperty p in Properties.Settings.Default.Properties)
            {
                try { values[p.Name] = Properties.Settings.Default[p.Name]; }
                catch (Exception err) { Logger.Warn(err, "Ayar okunamadi: {0}", p.Name); }
            }
            return values;
        }

        /// <summary>
        /// Bir ayari BELLEGE yazar - bugunku OnPropertyChanged davranisi.
        /// Basarisizsa false doner ve sebebi <paramref name="error"/> ile bildirilir;
        /// sessizce yutulmamali, cunku kullanici degeri girmis oluyor.
        /// </summary>
        public static bool Write(string key, object raw, out string error)
        {
            error = null;
            SettingsProperty prop = Properties.Settings.Default.Properties[key];
            if (prop == null) { error = "bilinmeyen ayar: " + key; return false; }

            try
            {
                Properties.Settings.Default[key] = Convert(raw, prop.PropertyType);
                if (key != null && key.StartsWith("machineLimits", StringComparison.OrdinalIgnoreCase))
                    MachineLimitsChanged?.Invoke(null, EventArgs.Empty);
                return true;
            }
            catch (Exception err)
            {
                error = err.Message;
                Logger.Warn(err, "Ayar yazilamadi: {0} = {1}", key, raw);
                return false;
            }
        }

        /// <summary>Bellekteki degerleri diske yazar - formun kapanista yaptigi.</summary>
        public static void Persist()
        {
            try
            {
                Properties.Settings.Default.Save();
                Logger.Info("Ayarlar kaydedildi (web ekrani)");
            }
            catch (Exception err)
            {
                Logger.Warn(err, "Ayarlar diske yazilamadi (user.config)");
            }
        }

        /// <summary>
        /// JSON'dan gelen degeri ayarin tipine cevirir.
        ///
        /// Sayilar HER ZAMAN InvariantCulture ile: JSON nokta ondalikli, Turkce
        /// kultur noktayi binlik ayraci sayar. bool icin JSON zaten true/false
        /// gonderiyor ama metin de gelebilir (eski istemci), o yuzden ikisi de
        /// karsilaniyor.
        /// </summary>
        private static object Convert(object raw, Type target)
        {
            if (raw == null) return target.IsValueType ? Activator.CreateInstance(target) : null;

            if (target == typeof(string)) return System.Convert.ToString(raw, CultureInfo.InvariantCulture);

            if (target == typeof(bool))
            {
                if (raw is bool b) return b;
                return bool.Parse(System.Convert.ToString(raw, CultureInfo.InvariantCulture));
            }

            string text = System.Convert.ToString(raw, CultureInfo.InvariantCulture);

            if (target == typeof(int)) return int.Parse(text, CultureInfo.InvariantCulture);
            if (target == typeof(long)) return long.Parse(text, CultureInfo.InvariantCulture);
            if (target == typeof(decimal)) return decimal.Parse(text, CultureInfo.InvariantCulture);
            if (target == typeof(double)) return double.Parse(text, CultureInfo.InvariantCulture);
            if (target == typeof(float)) return float.Parse(text, CultureInfo.InvariantCulture);

            return System.Convert.ChangeType(raw, target, CultureInfo.InvariantCulture);
        }

        /* ---- sayfadan gelen mesajlar ---- */

        /// <summary>
        /// Sayfadan gelen JSON'u isler ve varsa cevap dondurur (yoksa null).
        /// Mesaj bicimleri:
        ///   {"type":"load"}                     -> {"type":"values","values":{...}}
        ///   {"type":"set","key":"x","value":1}  -> hata varsa {"type":"error",...}
        ///   {"type":"save"}                     -> {"type":"saved"}
        /// </summary>
        public static string Handle(string json)
        {
            JavaScriptSerializer js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            Dictionary<string, object> msg;
            try { msg = js.Deserialize<Dictionary<string, object>>(json); }
            catch (Exception err) { Logger.Warn(err, "Cozulemeyen mesaj: {0}", json); return null; }

            object type;
            if (msg == null || !msg.TryGetValue("type", out type)) return null;

            switch (System.Convert.ToString(type, CultureInfo.InvariantCulture))
            {
                case "load":
                    return js.Serialize(new Dictionary<string, object> {
                        { "type", "values" },
                        { "values", ReadAll() },
                        { "machine", ReadMachineSnapshot() } });

                case "set":
                    {
                        object key, value;
                        msg.TryGetValue("key", out key);
                        msg.TryGetValue("value", out value);
                        string name = System.Convert.ToString(key, CultureInfo.InvariantCulture);
                        string error;
                        if (Write(name, value, out error))
                        {
                            if (name == "importGraphicOffsetOriginX" || name == "importGraphicOffsetOriginY" || name == "importGraphicOffsetOrigin")
                                SyncReferenceOriginSettings();
                            return null;
                        }
                        return js.Serialize(new Dictionary<string, object> {
                            { "type", "error" }, { "key", name }, { "message", error } });
                    }

                case "save":
                    Persist();
                    MachineLimitsChanged?.Invoke(null, EventArgs.Empty);
                    return js.Serialize(new Dictionary<string, object> { { "type", "saved" } });

                case "readMachinePos":
                    return js.Serialize(new Dictionary<string, object> {
                        { "type", "machinePos" },
                        { "machine", ReadMachineSnapshot() } });

                case "syncLimitsFromGrbl":
                    return js.Serialize(SyncLimitsFromGrbl());

                case "applyMachineLimits":
                    return js.Serialize(ApplyMachineLimits(msg));

                case "applyTaughtCorners":
                    return js.Serialize(ApplyTaughtCorners(msg));

                default:
                    return null;
            }
        }

        public static Dictionary<string, object> ReadMachineSnapshot()
        {
            double maxX = Grbl.GetSetting(130);
            double maxY = Grbl.GetSetting(131);
            return new Dictionary<string, object>
            {
                { "connected", Grbl.isConnected },
                { "posX", Math.Round(Grbl.posWork.X, 3) },
                { "posY", Math.Round(Grbl.posWork.Y, 3) },
                { "mposX", Math.Round(Grbl.posMachine.X, 3) },
                { "mposY", Math.Round(Grbl.posMachine.Y, 3) },
                { "grblMaxX", maxX > 0 ? Math.Round(maxX, 2) : 0 },
                { "grblMaxY", maxY > 0 ? Math.Round(maxY, 2) : 0 }
            };
        }

        public static Dictionary<string, object> SyncLimitsFromGrbl()
        {
            double maxX = Grbl.GetSetting(130);
            double maxY = Grbl.GetSetting(131);
            if (!Grbl.isConnected)
                return new Dictionary<string, object> { { "type", "error" }, { "key", "machineLimits" }, { "message", "Makine bağlı değil. Önce makineye bağlanın." } };
            if (maxX <= 0 || maxY <= 0)
                return new Dictionary<string, object> { { "type", "error" }, { "key", "machineLimits" }, { "message", "GRBL $130 / $131 (Max Travel) değerleri okunamadı. Konsoldan $$ gönderip tekrar deneyin." } };

            var s = Properties.Settings.Default;
            s.machineLimitsRangeX = (decimal)Math.Round(maxX, 2);
            s.machineLimitsRangeY = (decimal)Math.Round(maxY, 2);
            s.machineLimitsShow = true;
            Persist();
            MachineLimitsChanged?.Invoke(null, EventArgs.Empty);

            return new Dictionary<string, object>
            {
                { "type", "values" },
                { "values", ReadAll() },
                { "machine", ReadMachineSnapshot() },
                { "toast", string.Format(CultureInfo.InvariantCulture, "GRBL $130/$131 çekildi: {0:0.##} × {1:0.##} mm", maxX, maxY) }
            };
        }

        private static void SyncReferenceOriginSettings()
        {
            var s = Properties.Settings.Default;
            s.importGraphicOffsetOrigin = true;
            s.DevicePlotterOffsetOrigin = true;
            s.DevicePlotterOffsetOriginX = s.importGraphicOffsetOriginX;
            s.DevicePlotterOffsetOriginY = s.importGraphicOffsetOriginY;
            s.DeviceRouterOffsetOrigin = true;
            s.DeviceRouterOffsetOriginX = s.importGraphicOffsetOriginX;
            s.DeviceRouterOffsetOriginY = s.importGraphicOffsetOriginY;
            s.DeviceLaserOffsetOrigin = true;
            s.DeviceLaserOffsetOriginX = s.importGraphicOffsetOriginX;
            s.DeviceLaserOffsetOriginY = s.importGraphicOffsetOriginY;
            ImportPlacement.offsetOriginX = (double)s.importGraphicOffsetOriginX;
            ImportPlacement.offsetOriginY = (double)s.importGraphicOffsetOriginY;
            ImportSettings.Refresh();
        }

        private static Dictionary<string, object> ApplyMachineLimits(Dictionary<string, object> msg)
        {
            double rx = ReadDouble(msg, "rangeX", (double)Properties.Settings.Default.machineLimitsRangeX);
            double ry = ReadDouble(msg, "rangeY", (double)Properties.Settings.Default.machineLimitsRangeY);
            double hx = ReadDouble(msg, "homeX", (double)Properties.Settings.Default.machineLimitsHomeX);
            double hy = ReadDouble(msg, "homeY", (double)Properties.Settings.Default.machineLimitsHomeY);
            double ox = ReadDouble(msg, "importOriginX", (double)Properties.Settings.Default.importGraphicOffsetOriginX);
            double oy = ReadDouble(msg, "importOriginY", (double)Properties.Settings.Default.importGraphicOffsetOriginY);
            bool show = msg.TryGetValue("show", out object shObj) &&
                        (shObj is bool b ? b : string.Equals(System.Convert.ToString(shObj, CultureInfo.InvariantCulture), "true", StringComparison.OrdinalIgnoreCase));

            if (rx < 10 || ry < 10)
                return new Dictionary<string, object> { { "type", "error" }, { "key", "machineLimits" }, { "message", "Tabla genişliği ve uzunluğu en az 10 mm olmalıdır." } };

            var s = Properties.Settings.Default;
            s.machineLimitsRangeX = (decimal)Math.Round(rx, 2);
            s.machineLimitsRangeY = (decimal)Math.Round(ry, 2);
            s.machineLimitsHomeX = (decimal)Math.Round(hx, 2);
            s.machineLimitsHomeY = (decimal)Math.Round(hy, 2);
            s.machineLimitsShow = show;
            s.importGraphicOffsetOrigin = true;
            s.importGraphicOffsetOriginX = (decimal)Math.Round(ox, 2);
            s.importGraphicOffsetOriginY = (decimal)Math.Round(oy, 2);
            SyncReferenceOriginSettings();
            Persist();
            MachineLimitsChanged?.Invoke(null, EventArgs.Empty);

            return new Dictionary<string, object>
            {
                { "type", "values" },
                { "values", ReadAll() },
                { "machine", ReadMachineSnapshot() },
                { "toast", string.Format(CultureInfo.InvariantCulture, "Makine sınırları kaydedildi: {0:0.##} × {1:0.##} mm (Referans başlangıcı: X={2:0.##}, Y={3:0.##})", rx, ry, ox, oy) }
            };
        }

        private static Dictionary<string, object> ApplyTaughtCorners(Dictionary<string, object> msg)
        {
            double x1 = ReadDouble(msg, "x1", 0);
            double y1 = ReadDouble(msg, "y1", 0);
            double x2 = ReadDouble(msg, "x2", 0);
            double y2 = ReadDouble(msg, "y2", 0);

            double rx = Math.Abs(x2 - x1);
            double ry = Math.Abs(y2 - y1);
            if (rx < 10 || ry < 10)
                return new Dictionary<string, object> { { "type", "error" }, { "key", "machineLimits" }, { "message", "İki köşe arasındaki X ve Y mesafesi en az 10 mm olmalıdır." } };

            double hx = Math.Min(x1, x2);
            double hy = Math.Min(y1, y2);

            var s = Properties.Settings.Default;
            s.machineLimitsRangeX = (decimal)Math.Round(rx, 2);
            s.machineLimitsRangeY = (decimal)Math.Round(ry, 2);
            s.machineLimitsHomeX = (decimal)Math.Round(hx, 2);
            s.machineLimitsHomeY = (decimal)Math.Round(hy, 2);
            s.machineLimitsShow = true;
            Persist();
            MachineLimitsChanged?.Invoke(null, EventArgs.Empty);

            return new Dictionary<string, object>
            {
                { "type", "values" },
                { "values", ReadAll() },
                { "machine", ReadMachineSnapshot() },
                { "toast", string.Format(CultureInfo.InvariantCulture, "2 köşeden sınır hesaplandı: {0:0.##} × {1:0.##} mm (Home: {2:0.##}, {3:0.##})", rx, ry, hx, hy) }
            };
        }

        private static double ReadDouble(Dictionary<string, object> d, string key, double fallback)
        {
            if (d == null || !d.TryGetValue(key, out object raw) || raw == null) return fallback;
            if (raw is double dd) return dd;
            if (raw is int ii) return ii;
            if (raw is decimal dec) return (double)dec;
            string s = System.Convert.ToString(raw, CultureInfo.InvariantCulture).Replace(',', '.');
            return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed) ? parsed : fallback;
        }
    }
}
