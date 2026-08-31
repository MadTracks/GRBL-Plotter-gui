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
            Properties.Settings.Default.Save();
            Logger.Info("Ayarlar kaydedildi (web ekrani)");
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
                        { "type", "values" }, { "values", ReadAll() } });

                case "set":
                    {
                        object key, value;
                        msg.TryGetValue("key", out key);
                        msg.TryGetValue("value", out value);
                        string name = System.Convert.ToString(key, CultureInfo.InvariantCulture);
                        string error;
                        if (Write(name, value, out error)) return null;
                        return js.Serialize(new Dictionary<string, object> {
                            { "type", "error" }, { "key", name }, { "message", error } });
                    }

                case "save":
                    Persist();
                    return js.Serialize(new Dictionary<string, object> { { "type", "saved" } });

                default:
                    return null;
            }
        }
    }
}
