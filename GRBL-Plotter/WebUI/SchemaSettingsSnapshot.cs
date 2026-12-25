/*  Is Semasi <-> Properties.Settings + DeviceProfile anlik goruntu koprusu.
 *
 *  GARANTI: Bir sema uygulandiginda (Apply), once kapsam icindeki TUM ayarlar
 *  semanin kayitli degerlerine yazilir; semada eksik bir anahtar varsa derlenmis
 *  fabrika varsayilanina dondurulur. Boylece Sema A'dan Sema B'ye geciste hicbir
 *  gizli ayar sizmaz (CLAUDE.md kural #4 + #5).
 *
 *  Donanim/baglanti/pencere ayarlari (COM port, IP, pencere boyutu, tema, makine
 *  limitleri) bilerek kapsamin disindadir; operatorun makinesini bozmaz.
 */

using GrblPlotter.UserControls;
using System;
using System.Collections.Generic;
using System.Configuration;
using System.Globalization;
using System.IO;
using static GrblPlotter.DeviceToolProperties;

namespace GrblPlotter.WebUI
{
    internal static class SchemaSettingsSnapshot
    {
        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();

        private static readonly HashSet<string> ExtraExactKeys = new HashSet<string>(StringComparer.Ordinal)
        {
            "createTextHersheySmoothCurveFittingError",
            "colorPaletteLastLoaded",
            "toolTableLastLoaded",
            "toolTableOffsetX",
            "toolTableOffsetY",
            "toolTableOffsetZ",
            "toolTableOffsetA",
            "tabletSizePen",
            "multipleLoadByX",
            "multipleLoadGap",
            "multipleLoadLimitNo"
        };

        /// <summary>Makineye ait referans baslangic ayarlari; sema yukleme/sifirlama bunlari ezmez.</summary>
        private static readonly HashSet<string> MachineOriginKeys = new HashSet<string>(StringComparer.Ordinal)
        {
            "importGraphicOffsetOrigin",
            "importGraphicOffsetOriginX",
            "importGraphicOffsetOriginY",
            "DevicePlotterOffsetOrigin",
            "DevicePlotterOffsetOriginX",
            "DevicePlotterOffsetOriginY"
        };

        /// <summary>Bir ayarin uretim semasi recetesine dahil olup olmadigini belirler.</summary>
        public static bool IsRecipeSetting(string key)
        {
            if (string.IsNullOrEmpty(key)) return false;
            if (MachineOriginKeys.Contains(key)) return false;
            if (key.StartsWith("import", StringComparison.Ordinal)) return true;
            if (key.StartsWith("DevicePlotter", StringComparison.Ordinal)) return true;
            if (key.StartsWith("ctrlTool", StringComparison.Ordinal)) return true;
            if (key.StartsWith("ctrl4th", StringComparison.Ordinal)) return true;
            if (key.StartsWith("ctrlLine", StringComparison.Ordinal)) return true;
            return ExtraExactKeys.Contains(key);
        }

        /// <summary>Bellekteki guncel recete ayarlarinin invariant metin haritasini alir.</summary>
        public static Dictionary<string, string> Capture()
        {
            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (SettingsProperty prop in Properties.Settings.Default.Properties)
            {
                if (!IsRecipeSetting(prop.Name)) continue;
                try
                {
                    object val = Properties.Settings.Default[prop.Name];
                    result[prop.Name] = FormatInvariant(val, prop.PropertyType);
                }
                catch (Exception ex)
                {
                    Logger.Warn(ex, "Şema ayarı okunamadı: {0}", prop.Name);
                }
            }
            return result;
        }

        /// <summary>Tum recete ayarlarinin derlenmis fabrika varsayilanlarini dondurur.</summary>
        public static Dictionary<string, string> CaptureFactoryDefaults()
        {
            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (SettingsProperty prop in Properties.Settings.Default.Properties)
            {
                if (!IsRecipeSetting(prop.Name)) continue;
                try
                {
                    object defVal = ParseValue(Convert.ToString(prop.DefaultValue, CultureInfo.InvariantCulture), prop.PropertyType);
                    result[prop.Name] = FormatInvariant(defVal, prop.PropertyType);
                }
                catch (Exception ex)
                {
                    Logger.Warn(ex, "Fabrika varsayılanı okunamadı: {0}", prop.Name);
                }
            }
            return result;
        }

        /// <summary>
        /// Yeni sema olustururken temiz baslangic icin tum recete ayarlarini fabrika
        /// varsayilanlarina dondurur ve Plotter modunu etkinlestirir.
        /// </summary>
        public static void ResetToFactoryDefaultsForPlotter()
        {
            Apply(null, toolsXmlPath: null);
            /* Makine donanimi Z ekseni ile iniyor; yeni semalar Z ekseni kipinde baslar. */
            Properties.Settings.Default.DevicePlotterControlIndex = 1;
            SyncPlotterDeviceProfileFromMemory();
        }

        /// <summary>
        /// Verilen sema anlik goruntusunu ve varsa tools.xml dosyasini uygular.
        /// Haritada bulunmayan tum recete anahtarlari fabrika varsayilanina sifirlanir.
        /// </summary>
        public static void Apply(IDictionary<string, string> snapshot, string toolsXmlPath = null)
        {
            foreach (SettingsProperty prop in Properties.Settings.Default.Properties)
            {
                if (!IsRecipeSetting(prop.Name)) continue;

                string raw = null;
                bool hasCustom = snapshot != null && snapshot.TryGetValue(prop.Name, out raw);

                try
                {
                    if (hasCustom)
                    {
                        Properties.Settings.Default[prop.Name] = ParseValue(raw, prop.PropertyType);
                    }
                    else
                    {
                        string defText = Convert.ToString(prop.DefaultValue, CultureInfo.InvariantCulture);
                        Properties.Settings.Default[prop.Name] = ParseValue(defText, prop.PropertyType);
                    }
                }
                catch (Exception ex)
                {
                    Logger.Warn(ex, "Şema ayarı uygulanamadı ({0}='{1}'), varsayılana dönülüyor.", prop.Name, raw);
                    try
                    {
                        string defText = Convert.ToString(prop.DefaultValue, CultureInfo.InvariantCulture);
                        Properties.Settings.Default[prop.Name] = ParseValue(defText, prop.PropertyType);
                    }
                    catch { /* ignore */ }
                }
            }

            SyncPlotterDeviceProfile(toolsXmlPath);
        }

        /// <summary>
        /// Bellekteki mevcut ToolList dizisini SIFIRLAMADAN Plotter profili ve ImportSettings'i yeniler.
        /// </summary>
        public static void SyncPlotterDeviceProfileFromMemory()
        {
            SyncPlotterCoreOnly();
            ImportSettings.Refresh();
        }

        /// <summary>
        /// Properties.Settings.Default icindeki Plotter ayarlarini DeviceProfile (2. katman),
        /// ToolList (3. katman) ve ImportSettings (1. katman) ile senkronize eder.
        /// </summary>
        public static void SyncPlotterDeviceProfile(string toolsXmlPath = null)
        {
            SyncPlotterCoreOnly();

            // 1. katman anlik goruntusunu yenile (ToolList.ReadXML toolTableOffset* okuyor)
            ImportSettings.Refresh();

            // 3. katman arac listesini yukle veya temizle
            if (!string.IsNullOrWhiteSpace(toolsXmlPath) && File.Exists(toolsXmlPath))
            {
                ToolList.ReadXML(toolsXmlPath);
                DeviceProfile.SelectedDevice = DeviceSelection.Plotter;
            }
            else
            {
                ToolList.Reset();
            }

            ImportSettings.Refresh();
        }

        private static void SyncPlotterCoreOnly()
        {
            var s = Properties.Settings.Default;

            s.importGraphicOffsetOrigin = true;
            s.DevicePlotterOffsetOrigin = true;
            s.DevicePlotterOffsetOriginX = s.importGraphicOffsetOriginX;
            s.DevicePlotterOffsetOriginY = s.importGraphicOffsetOriginY;
            ImportPlacement.offsetOriginX = (double)s.importGraphicOffsetOriginX;
            ImportPlacement.offsetOriginY = (double)s.importGraphicOffsetOriginY;

            DeviceProfile.SelectedDevice = DeviceSelection.Plotter;
            DeviceProfile.SelectedPlotterMode = s.DevicePlotterControlIndex;
            DeviceProfile.ApplyToolList = s.importGCToolListUse;

            var fill = new OptionPropHatchFill
            {
                Enable = s.DevicePlotterHatchFillEnable,
                Cross = s.DevicePlotterHatchFillCross,
                Distance = (float)s.DevicePlotterHatchFillDistance,
                Gradient = (float)s.DevicePlotterHatchFillGradient,
                Angle = (float)s.DevicePlotterHatchFillAngle,
                AngleIncrementEnable = s.DevicePlotterHatchFillAngleIncrementEnable,
                AngleIncrement = (float)s.DevicePlotterHatchFillAngleIncrement,
                InsetDistance = (float)s.DevicePlotterHatchFillInsetDistance,
                DeletePath = s.DevicePlotterHatchFillDeletePath
            };
            fill.InsetEnable = fill.InsetDistance > 0f;

            var toolProp = new ToolProperty();
            toolProp.Plotter.Diameter = (float)s.DevicePlotterToolDiameter;
            toolProp.Plotter.FeedXY = (float)s.DevicePlotterSpeed;
            toolProp.Plotter.FeedZ = (float)s.DevicePlotterSpeedZ;
            toolProp.Plotter.FinalZ = (float)s.DevicePlotterZDown;
            toolProp.Plotter.SaveZ = (float)s.DevicePlotterZUp;
            toolProp.Plotter.FinalS = (float)s.importGCPWMDown;
            toolProp.Plotter.SaveS = (float)s.importGCPWMUp;
            toolProp.Plotter.UseM3 = true;
            toolProp.Plotter.UseAir = false;
            toolProp.Plotter.UseSorZ = false;
            toolProp.Plotter.Passes = 1;
            toolProp.Plotter.Fill = fill;

            DeviceProfile.SetToolsProperties(DeviceSelection.Plotter, toolProp);
        }

        public static string FormatInvariant(object value, Type targetType)
        {
            if (value == null) return "";
            if (targetType == typeof(string)) return (string)value;
            if (targetType == typeof(bool)) return ((bool)value) ? "true" : "false";
            if (value is IFormattable formattable)
                return formattable.ToString(null, CultureInfo.InvariantCulture);
            return Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
        }

        public static object ParseValue(string raw, Type targetType)
        {
            if (targetType == typeof(string))
                return raw ?? "";

            if (string.IsNullOrWhiteSpace(raw))
                return targetType.IsValueType ? Activator.CreateInstance(targetType) : null;

            string trimmed = raw.Trim();

            if (targetType == typeof(bool))
            {
                if (string.Equals(trimmed, "1", StringComparison.Ordinal)) return true;
                if (string.Equals(trimmed, "0", StringComparison.Ordinal)) return false;
                return bool.Parse(trimmed);
            }

            if (targetType == typeof(int))
            {
                if (StoredNumber.TryParseInt(trimmed, out int iv)) return iv;
                return int.Parse(trimmed, CultureInfo.InvariantCulture);
            }

            if (targetType == typeof(long))
                return long.Parse(trimmed, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);

            if (targetType == typeof(short))
                return short.Parse(trimmed, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);

            if (targetType == typeof(byte))
                return byte.Parse(trimmed, NumberStyles.None, CultureInfo.InvariantCulture);

            if (targetType == typeof(decimal))
            {
                if (StoredNumber.TryParse(trimmed, out decimal dv)) return dv;
                return decimal.Parse(trimmed, CultureInfo.InvariantCulture);
            }

            if (targetType == typeof(double))
            {
                if (StoredNumber.TryParse(trimmed, out decimal dv)) return (double)dv;
                return double.Parse(trimmed, CultureInfo.InvariantCulture);
            }

            if (targetType == typeof(float))
            {
                if (StoredNumber.TryParse(trimmed, out decimal dv)) return (float)dv;
                return float.Parse(trimmed, CultureInfo.InvariantCulture);
            }

            return Convert.ChangeType(trimmed, targetType, CultureInfo.InvariantCulture);
        }
    }
}
