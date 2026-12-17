/*  Hibrit QR Kod Sema Kodlayici / Cozucu (GP1: formati).
 *
 *  QR kod kapasitesi ~2.5 KB oldugu icin iki kullanim tek formatta birlestirilir:
 *    1) Referans (id / zipPath / sourcePath + copies): Yerel kutuphanede veya
 *       paylasimli klasorde bulunan semayi tek taramada acar.
 *    2) Ayar Sablonu (settings + tools + meta): Baska bir bilgisayarda veya
 *       yeni bir iste tum plotter/alet ayarlarini iceri aktarir.
 *    3) Hibrit: Hem id/yol hem sikistirilmis (Deflate + Base64Url) ayar ozetini
 *       tek bir QR kodunda tasir.
 *
 *  Saf Core kodu: WinForms / GDI / QRCoder bagimliligi yoktur.
 */

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace GrblPlotter
{
    [DataContract]
    public sealed class SchemaQrPayload
    {
        [DataMember(Name = "v")] public int Version { get; set; } = 1;
        [DataMember(Name = "mode")] public string Mode { get; set; } = "hybrid"; // "ref" | "hybrid" | "preset"
        [DataMember(Name = "id")] public string SchemaId { get; set; } = "";
        [DataMember(Name = "name")] public string Name { get; set; } = "";
        [DataMember(Name = "notes")] public string Notes { get; set; } = "";
        [DataMember(Name = "copies")] public int DefaultCopies { get; set; } = 1;
        [DataMember(Name = "origin")] public int OriginCorner { get; set; } = 1;
        [DataMember(Name = "park")] public bool ParkOnFinish { get; set; } = true;
        [DataMember(Name = "vac")] public bool VacuumEnabled { get; set; } = true;
        [DataMember(Name = "plotterMode")] public string PlotterMode { get; set; } = "z";
        [DataMember(Name = "pressure")] public string PressureControlMode { get; set; } = "z_height";
        [DataMember(Name = "material")] public string MaterialPreset { get; set; } = "";
        [DataMember(Name = "zip")] public string ZipPath { get; set; } = "";
        [DataMember(Name = "src")] public string SourcePath { get; set; } = "";
        [DataMember(Name = "tools")] public List<SchemaToolSummary> Tools { get; set; } = new List<SchemaToolSummary>();
        [DataMember(Name = "settings")] public Dictionary<string, string> Settings { get; set; } = new Dictionary<string, string>();

        [OnDeserializing]
        private void OnDeserializing(StreamingContext context)
        {
            ParkOnFinish = true;
            VacuumEnabled = true;
        }
    }

    public static class SchemaQrCodec
    {
        public const string Prefix = "GP1:";

        // QR boyutunu kompakt tutmak icin en kritik kesim/plotter ayarlari
        private static readonly HashSet<string> CompactSettingKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "DevicePlotterControlIndex",
            "DevicePlotterSpeed",
            "DevicePlotterSpeedZ",
            "DevicePlotterZUp",
            "DevicePlotterZDown",
            "DevicePlotterToolDiameter",
            "DevicePlotterHatchFillEnable",
            "DevicePlotterHatchFillDistance",
            "DevicePlotterHatchFillAngle",
            "DevicePlotterPathOptimation",
            "DevicePlotterDepthControl",
            "importGCPWMEnable",
            "importGCPWMUp",
            "importGCPWMDown",
            "importGCPWMDlyUp",
            "importGCPWMDlyDown",
            "importGCZEnable",
            "importGCZUp",
            "importGCZDown",
            "importGCZFeed",
            "importGCXYFeed",
            "importGCToolListUse",
            "importGCDragKnifeEnable",
            "importGCDragKnifeLength",
            "importGCDragKnifeAngle",
            "importGCTangentialEnable",
            "importGCTangentialAxis",
            "importGCTangentialTurn",
            "importGCLineSegmentation",
            "importGCLineSegmentLength"
        };

        public static SchemaQrPayload BuildPayload(JobSchema schema, bool includeSettings = true, string optionalZipOrSourcePath = "")
        {
            if (schema == null) throw new ArgumentNullException(nameof(schema));

            var payload = new SchemaQrPayload
            {
                Version = 1,
                Mode = includeSettings ? "hybrid" : "ref",
                SchemaId = schema.Id ?? "",
                Name = schema.Name ?? "",
                Notes = Truncate(schema.Notes, 120),
                DefaultCopies = Math.Max(1, schema.DefaultCopies),
                OriginCorner = (schema.OriginCorner >= 1 && schema.OriginCorner <= 9) ? schema.OriginCorner : 1,
                ParkOnFinish = schema.ParkOnFinish,
                VacuumEnabled = schema.VacuumEnabled,
                PlotterMode = string.IsNullOrWhiteSpace(schema.PlotterMode) ? "z" : schema.PlotterMode,
                PressureControlMode = string.IsNullOrWhiteSpace(schema.PressureControlMode) ? "z_height" : schema.PressureControlMode,
                MaterialPreset = schema.MaterialPreset ?? ""
            };

            if (!string.IsNullOrWhiteSpace(optionalZipOrSourcePath))
            {
                string trimmed = optionalZipOrSourcePath.Trim();
                if (trimmed.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                    payload.ZipPath = trimmed;
                else
                    payload.SourcePath = trimmed;
            }

            if (includeSettings)
            {
                if (schema.Tools != null)
                {
                    foreach (SchemaToolSummary t in schema.Tools)
                    {
                        if (t == null) continue;
                        payload.Tools.Add(new SchemaToolSummary
                        {
                            ToolNr = t.ToolNr,
                            Name = Truncate(t.Name, 32),
                            ColorHex = t.ColorHex ?? "#1f1e1c",
                            ToolType = string.IsNullOrWhiteSpace(t.ToolType) ? "pen" : t.ToolType,
                            DiameterMm = t.DiameterMm,
                            FeedXY = t.FeedXY
                        });
                    }
                }

                if (schema.Settings != null)
                {
                    foreach (KeyValuePair<string, string> kv in schema.Settings)
                    {
                        if (CompactSettingKeys.Contains(kv.Key) && kv.Value != null)
                            payload.Settings[kv.Key] = kv.Value;
                    }
                }
            }

            return payload;
        }

        public static string Encode(SchemaQrPayload payload)
        {
            if (payload == null) throw new ArgumentNullException(nameof(payload));

            var ser = new DataContractJsonSerializer(typeof(SchemaQrPayload), new DataContractJsonSerializerSettings
            {
                UseSimpleDictionaryFormat = true
            });

            byte[] jsonBytes;
            using (var ms = new MemoryStream())
            {
                ser.WriteObject(ms, payload);
                jsonBytes = ms.ToArray();
            }

            byte[] compressed;
            using (var outMs = new MemoryStream())
            {
                using (var deflate = new DeflateStream(outMs, CompressionLevel.Optimal, leaveOpen: true))
                {
                    deflate.Write(jsonBytes, 0, jsonBytes.Length);
                }
                compressed = outMs.ToArray();
            }

            return Prefix + ToBase64Url(compressed);
        }

        public static bool TryDecode(string rawText, out SchemaQrPayload payload, out string error)
        {
            payload = null;
            error = "";

            if (string.IsNullOrWhiteSpace(rawText))
            {
                error = "QR içeriği boş.";
                return false;
            }

            string text = rawText.Trim();

            // 1. Standart sikistirilmis GP1:<base64url> veya kisa GP1:id=...;copies=...
            if (text.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
            {
                string body = text.Substring(Prefix.Length).Trim();
                if (body.IndexOf('=') >= 0 && body.IndexOf('{') < 0 && !LooksLikeBase64Url(body))
                {
                    return TryParseKeyValue(body, out payload, out error);
                }

                try
                {
                    byte[] compressed = FromBase64Url(body);
                    byte[] jsonBytes;
                    using (var inMs = new MemoryStream(compressed))
                    using (var deflate = new DeflateStream(inMs, CompressionMode.Decompress))
                    using (var outMs = new MemoryStream())
                    {
                        deflate.CopyTo(outMs);
                        jsonBytes = outMs.ToArray();
                    }
                    payload = DeserializeJson(jsonBytes);
                    if (payload == null)
                    {
                        error = "QR verisi çözümlenemedi.";
                        return false;
                    }
                    Normalize(payload);
                    return true;
                }
                catch
                {
                    // Kisa key=value olabilir mi?
                    if (body.IndexOf('=') >= 0)
                        return TryParseKeyValue(body, out payload, out error);

                    error = "Geçersiz veya bozuk GP1 QR verisi.";
                    return false;
                }
            }

            // 2. Ham JSON
            if (text.StartsWith("{", StringComparison.Ordinal))
            {
                try
                {
                    payload = DeserializeJson(Encoding.UTF8.GetBytes(text));
                    if (payload == null)
                    {
                        error = "JSON QR içeriği okunamadı.";
                        return false;
                    }
                    Normalize(payload);
                    return true;
                }
                catch
                {
                    error = "Geçersiz JSON QR formatı.";
                    return false;
                }
            }

            // 3. Dogrudan .zip veya cizim dosya yolu
            if (text.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                payload = new SchemaQrPayload { Mode = "ref", ZipPath = text };
                return true;
            }
            if (text.EndsWith(".svg", StringComparison.OrdinalIgnoreCase) ||
                text.EndsWith(".dxf", StringComparison.OrdinalIgnoreCase) ||
                text.EndsWith(".plt", StringComparison.OrdinalIgnoreCase) ||
                text.EndsWith(".nc", StringComparison.OrdinalIgnoreCase) ||
                text.EndsWith(".gcode", StringComparison.OrdinalIgnoreCase))
            {
                payload = new SchemaQrPayload { Mode = "ref", SourcePath = text };
                return true;
            }

            // 4. Duz sema kimligi (or. etiket-50x30-a1b2c3)
            if (SchemaStore.IsValidId(text))
            {
                payload = new SchemaQrPayload { Mode = "ref", SchemaId = text };
                return true;
            }

            error = "Tanınmayan QR kodu. 'GP1:' şema kodu, şema kimliği veya dosya yolu bekleniyor.";
            return false;
        }

        private static bool TryParseKeyValue(string body, out SchemaQrPayload payload, out string error)
        {
            error = "";
            payload = new SchemaQrPayload { Mode = "ref" };
            string[] parts = body.Split(new[] { ';', '&' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string part in parts)
            {
                int eq = part.IndexOf('=');
                if (eq <= 0) continue;
                string k = part.Substring(0, eq).Trim().ToLowerInvariant();
                string v = part.Substring(eq + 1).Trim();
                switch (k)
                {
                    case "id": payload.SchemaId = v; break;
                    case "name": payload.Name = v; break;
                    case "zip": payload.ZipPath = v; break;
                    case "src":
                    case "file": payload.SourcePath = v; break;
                    case "material": payload.MaterialPreset = v; break;
                    case "copies":
                        if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out int c))
                            payload.DefaultCopies = Math.Max(1, c);
                        break;
                }
            }

            if (string.IsNullOrWhiteSpace(payload.SchemaId) &&
                string.IsNullOrWhiteSpace(payload.ZipPath) &&
                string.IsNullOrWhiteSpace(payload.SourcePath))
            {
                error = "QR kodunda geçerli şema kimliği veya dosya yolu bulunamadı.";
                payload = null;
                return false;
            }
            return true;
        }

        private static SchemaQrPayload DeserializeJson(byte[] bytes)
        {
            var ser = new DataContractJsonSerializer(typeof(SchemaQrPayload), new DataContractJsonSerializerSettings
            {
                UseSimpleDictionaryFormat = true
            });
            using (var ms = new MemoryStream(bytes))
                return ser.ReadObject(ms) as SchemaQrPayload;
        }

        private static void Normalize(SchemaQrPayload p)
        {
            if (p.DefaultCopies < 1) p.DefaultCopies = 1;
            if (p.OriginCorner < 1 || p.OriginCorner > 9) p.OriginCorner = 1;
            if (string.IsNullOrWhiteSpace(p.PlotterMode)) p.PlotterMode = "z";
            if (string.IsNullOrWhiteSpace(p.PressureControlMode)) p.PressureControlMode = "z_height";
            if (p.Tools == null) p.Tools = new List<SchemaToolSummary>();
            if (p.Settings == null) p.Settings = new Dictionary<string, string>();
        }

        private static bool LooksLikeBase64Url(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                bool ok = (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '-' || c == '_';
                if (!ok) return false;
            }
            return true;
        }

        private static string ToBase64Url(byte[] data)
        {
            return Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        private static byte[] FromBase64Url(string s)
        {
            string b64 = s.Replace('-', '+').Replace('_', '/');
            int pad = b64.Length % 4;
            if (pad == 2) b64 += "==";
            else if (pad == 3) b64 += "=";
            return Convert.FromBase64String(b64);
        }

        private static string Truncate(string s, int maxLen)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Length <= maxLen ? s : s.Substring(0, maxLen);
        }
    }
}
