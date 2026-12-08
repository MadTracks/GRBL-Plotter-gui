/*  Faz D testleri: PreviewBridge şema yükleme, kopya hesabı, geçici değişiklik
 *  koruması ("Bu iş için değiştirildi") ve bağlantı kapısı tetiklemesi.
 */

using GrblPlotter.WebUI;
using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;
using Xunit;

namespace GrblPlotter.Tests
{
    public class PreviewBridgeTests : IDisposable
    {
        private readonly string tempDir;
        private readonly JavaScriptSerializer js = new JavaScriptSerializer();

        public PreviewBridgeTests()
        {
            tempDir = Path.Combine(Path.GetTempPath(), "grblplotter-preview-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
        }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, recursive: true);
            }
            catch { }
        }

        private Dictionary<string, object> Send(PreviewBridge bridge, string payload)
        {
            string reply = bridge.Handle(payload);
            Assert.NotNull(reply);
            return js.Deserialize<Dictionary<string, object>>(reply);
        }

        [Fact]
        public void LoadSchema_restores_saved_gcode_copies_and_handles_one_off_changes()
        {
            TestEnv.Reset("tr-TR");
            var store = new SchemaStore(Path.Combine(tempDir, "schemas"));
            JobSchema saved = store.Save(new SchemaSaveRequest
            {
                Schema = new JobSchema
                {
                    Name = "Vinil Logo",
                    DefaultCopies = 6,
                    WidthMm = 140.0,
                    HeightMm = 60.0,
                    EstimatedSeconds = 25.0
                },
                GCodeContent = "G90\nG0 X0 Y0\nG1 X140 Y60 F2000\nM30\n"
            });

            string currentCode = "";
            var preview = new PreviewBridge(store)
            {
                ReadCurrentGCode = () => currentCode
            };
            preview.GCodeReloadedFromSchema += (s, code) => currentCode = code;

            preview.LoadSchema(saved.Id);
            Assert.Contains("G1 X140 Y60 F2000", currentCode);

            var st1 = Send(preview, "{\"type\":\"load\"}");
            Assert.Equal(6, st1["copies"]);
            Assert.Equal(150, Convert.ToInt32(st1["totalSeconds"])); // 6 * 25s
            Assert.Equal(false, st1["hasTemporaryChanges"]);

            // Hızlı tek seferlik döndürme orijinal şemayı BOZMAZ, geçici bayrağı yakar
            preview.QuickTransformRequested += (s, act) => currentCode = "G90\n(ROTATED)\nM30\n";
            var st2 = Send(preview, "{\"type\":\"quickTransform\",\"action\":\"rotCW\"}");
            Assert.Equal(true, st2["hasTemporaryChanges"]);
            Assert.Contains("G1 X140 Y60 F2000", store.ReadGCode(saved.Id));

            // Değişikliği geri al orijinal G-code'u şemadan geri yükler
            var st3 = Send(preview, "{\"type\":\"revertChanges\"}");
            Assert.Equal(false, st3["hasTemporaryChanges"]);
            Assert.Contains("G1 X140 Y60 F2000", currentCode);

            // Yeni şema olarak kaydet ayrı kayıt açar
            Send(preview, "{\"type\":\"setCopies\",\"copies\":10}");
            Send(preview, "{\"type\":\"quickTransform\",\"action\":\"mirrorX\"}");
            var st4 = Send(preview, "{\"type\":\"saveAsNewSchema\",\"name\":\"Vinil Logo Aynalı\"}");
            Assert.Equal(false, st4["hasTemporaryChanges"]);
            Assert.Equal("Vinil Logo Aynalı", st4["name"]);
            Assert.Equal(2, store.List().Count);
        }

        [Fact]
        public void Framing_when_disconnected_requests_connection_modal()
        {
            TestEnv.Reset("tr-TR");
            Grbl.isConnected = false;

            var store = new SchemaStore(Path.Combine(tempDir, "frame"));
            var preview = new PreviewBridge(store);

            int connectPromptCount = 0;
            preview.OpenConnectionRequested += (s, e) => connectPromptCount++;

            Send(preview, "{\"type\":\"frame\",\"target\":\"rect\"}");
            Assert.Equal(1, connectPromptCount);
        }
    }
}
