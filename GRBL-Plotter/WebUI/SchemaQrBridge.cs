/*  Hibrit QR Kod Sema Ice/Disa Aktarma Koprusu.
 *
 *  Iki kipi destekler:
 *    - "scan" (Tara / Ice Aktar): USB barkod okuyucu, kamera veya QR gorselinden
 *      gelen GP1:... kodunu cozer ve MainForm'a uygular.
 *    - "export" (QR Uret): Secili sema icin QRCoder ile taranabilir PNG QR uretir
 *      (Hibrit: ID + sikistirilmis ayarlar, veya Kisa: yalnizca ID/yol).
 */

using QRCoder;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Web.Script.Serialization;

namespace GrblPlotter.WebUI
{
    internal sealed class SchemaQrBridge
    {
        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();
        private readonly JavaScriptSerializer js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        private readonly SchemaStore store;

        public string ActiveTab { get; set; } = "scan"; // "scan" | "export"
        public string SelectedSchemaId { get; set; } = "";
        public bool IncludeSettings { get; set; } = true;
        public string OptionalExternalPath { get; set; } = "";
        public string LastGeneratedCode { get; private set; } = "";
        public byte[] LastGeneratedPng { get; private set; }

        public event EventHandler<string> StateChanged;
        public event EventHandler<SchemaQrPayload> QrImportRequested;
        public event EventHandler<byte[]> SaveQrPngRequested;
        public event EventHandler CloseRequested;

        public SchemaQrBridge(SchemaStore schemaStore)
        {
            store = schemaStore ?? new SchemaStore();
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
                Logger.Warn(err, "SchemaQrBridge cozulemeyen mesaj");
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

                    case "setTab":
                        ActiveTab = Text(Get(msg, "tab")) == "export" ? "export" : "scan";
                        return js.Serialize(BuildState());

                    case "selectSchema":
                        SelectedSchemaId = Text(Get(msg, "id"));
                        return js.Serialize(BuildState());

                    case "setExportOptions":
                        if (msg.ContainsKey("includeSettings"))
                            IncludeSettings = Flag(Get(msg, "includeSettings"));
                        if (msg.ContainsKey("externalPath"))
                            OptionalExternalPath = Text(Get(msg, "externalPath"));
                        return js.Serialize(BuildState());

                    case "importRaw":
                        {
                            string raw = Text(Get(msg, "raw"));
                            if (!SchemaQrCodec.TryDecode(raw, out SchemaQrPayload payload, out string err))
                                return js.Serialize(Failed(err));

                            QrImportRequested?.Invoke(this, payload);
                            return js.Serialize(BuildState("QR şema başarıyla okundu: " + DescribePayload(payload)));
                        }

                    case "savePng":
                        if (LastGeneratedPng == null || LastGeneratedPng.Length == 0)
                            return js.Serialize(Failed("Önce bir şema seçerek QR kod oluşturun."));
                        SaveQrPngRequested?.Invoke(this, LastGeneratedPng);
                        return null;

                    case "close":
                        CloseRequested?.Invoke(this, EventArgs.Empty);
                        return null;

                    default:
                        return null;
                }
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "SchemaQrBridge hata ({0})", type);
                return js.Serialize(Failed(ex.Message));
            }
        }

        private Dictionary<string, object> BuildState(string toast = "")
        {
            List<JobSchema> all = store.List();
            if (string.IsNullOrWhiteSpace(SelectedSchemaId) && all.Count > 0)
                SelectedSchemaId = all[0].Id;

            var schemaList = new List<Dictionary<string, object>>();
            JobSchema selected = null;
            foreach (JobSchema s in all)
            {
                schemaList.Add(new Dictionary<string, object>
                {
                    { "id", s.Id },
                    { "name", s.Name },
                    { "sourceType", s.SourceType ?? "" }
                });
                if (string.Equals(s.Id, SelectedSchemaId, StringComparison.OrdinalIgnoreCase))
                    selected = s;
            }

            string qrDataUrl = "";
            string qrCodeText = "";
            int payloadBytes = 0;

            if (selected != null)
            {
                SchemaQrPayload payload = SchemaQrCodec.BuildPayload(selected, IncludeSettings, OptionalExternalPath);
                qrCodeText = SchemaQrCodec.Encode(payload);
                payloadBytes = qrCodeText.Length;
                LastGeneratedCode = qrCodeText;
                LastGeneratedPng = RenderQrPng(qrCodeText);
                if (LastGeneratedPng != null && LastGeneratedPng.Length > 0)
                    qrDataUrl = "data:image/png;base64," + Convert.ToBase64String(LastGeneratedPng);
            }
            else
            {
                LastGeneratedCode = "";
                LastGeneratedPng = null;
            }

            return new Dictionary<string, object>
            {
                { "type", "state" },
                { "activeTab", ActiveTab },
                { "schemas", schemaList },
                { "selectedId", SelectedSchemaId ?? "" },
                { "includeSettings", IncludeSettings },
                { "externalPath", OptionalExternalPath ?? "" },
                { "qrDataUrl", qrDataUrl },
                { "qrText", qrCodeText },
                { "payloadChars", payloadBytes },
                { "toast", toast ?? "" }
            };
        }

        internal static byte[] RenderQrPng(string content)
        {
            if (string.IsNullOrWhiteSpace(content)) return null;
            using (var gen = new QRCodeGenerator())
            using (QRCodeData data = gen.CreateQrCode(content, QRCodeGenerator.ECCLevel.M))
            using (var code = new QRCode(data))
            using (Bitmap bmp = code.GetGraphic(8, Color.Black, Color.White, drawQuietZones: true))
            using (var ms = new MemoryStream())
            {
                bmp.Save(ms, ImageFormat.Png);
                return ms.ToArray();
            }
        }

        private static string DescribePayload(SchemaQrPayload p)
        {
            if (!string.IsNullOrWhiteSpace(p.Name)) return p.Name;
            if (!string.IsNullOrWhiteSpace(p.SchemaId)) return p.SchemaId;
            if (!string.IsNullOrWhiteSpace(p.ZipPath)) return Path.GetFileName(p.ZipPath);
            if (!string.IsNullOrWhiteSpace(p.SourcePath)) return Path.GetFileName(p.SourcePath);
            return "Şema Şablonu";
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

        private static bool Flag(object v)
        {
            if (v is bool b) return b;
            return string.Equals(Text(v), "true", StringComparison.OrdinalIgnoreCase);
        }
    }
}
