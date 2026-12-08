/*  Faz C testleri: SchemaEditorBridge başlık yönetimi, plotter ayarları,
 *  kayıt akışı ve sızıntısızlık doğrulamaları.
 */

using GrblPlotter.WebUI;
using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;
using Xunit;

namespace GrblPlotter.Tests
{
    public class SchemaEditorBridgeTests : IDisposable
    {
        private readonly string tempDir;
        private readonly JavaScriptSerializer js = new JavaScriptSerializer();

        public SchemaEditorBridgeTests()
        {
            tempDir = Path.Combine(Path.GetTempPath(), "grblplotter-editorbridge-" + Guid.NewGuid().ToString("N"));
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

        private Dictionary<string, object> Send(SchemaEditorBridge bridge, string payload)
        {
            string reply = bridge.Handle(payload);
            Assert.NotNull(reply);
            return js.Deserialize<Dictionary<string, object>>(reply);
        }

        [Fact]
        public void BeginNew_starts_clean_and_saves_full_schema_package()
        {
            TestEnv.Reset("tr-TR");
            var store = new SchemaStore(Path.Combine(tempDir, "schemas"));
            var editor = new SchemaEditorBridge(store)
            {
                ReadCurrentGCode = () => "G90\nG0 X0 Y0\nG1 X50 Y30 F1800\nM30\n",
                CaptureThumbnailPng = () => new byte[] { 0x89, 0x50, 0x4E, 0x47 },
                ReadEstimatedSeconds = () => 34.0
            };

            editor.BeginNew("Karton Kutu B1");
            editor.SourceFilePath = TestEnv.ResolveFixture("graphic_fiducial_circle.svg");

            // Başlık ekle (drag_knife) ve Z eksenine geç
            Send(editor, "{\"type\":\"addTool\",\"toolType\":\"drag_knife\"}");
            Send(editor, "{\"type\":\"setPlotter\",\"key\":\"plotterMode\",\"value\":\"z\"}");
            Send(editor, "{\"type\":\"setPlotter\",\"key\":\"zDown\",\"value\":-1.35}");
            Send(editor, "{\"type\":\"setMeta\",\"defaultCopies\":8,\"notes\":\"350gr kuşe\"}");

            Assert.True(editor.IsDirty);

            JobSchema saved = null;
            editor.SchemaSaved += (s, sc) => saved = sc;

            Send(editor, "{\"type\":\"save\"}");

            Assert.NotNull(saved);
            Assert.False(editor.IsDirty);
            Assert.Equal("Karton Kutu B1", saved.Name);
            Assert.Equal(8, saved.DefaultCopies);
            Assert.Equal("z", saved.PlotterMode);
            Assert.Equal(2, saved.Tools.Count);
            Assert.Equal("drag_knife", saved.Tools[1].ToolType);
            Assert.Contains("G1 X50 Y30 F1800", store.ReadGCode(saved.Id));

            // Save as new creates distinct schema ID
            Send(editor, "{\"type\":\"saveAsNew\",\"name\":\"Karton Kutu B1 - Kalın\"}");
            Assert.Equal(2, store.List().Count);
        }

        [Fact]
        public void TestHead_emits_invariant_servo_and_z_gcode_commands()
        {
            TestEnv.Reset("tr-TR");
            var store = new SchemaStore(Path.Combine(tempDir, "headtest"));
            var editor = new SchemaEditorBridge(store);
            editor.BeginNew();

            var sent = new List<string>();
            editor.MachineCommandRequested += (s, cmd) => sent.Add(cmd);

            Send(editor, "{\"type\":\"setPlotter\",\"key\":\"plotterMode\",\"value\":\"servo\"}");
            Send(editor, "{\"type\":\"setPlotter\",\"key\":\"pwmUp\",\"value\":180}");
            Send(editor, "{\"type\":\"setPlotter\",\"key\":\"pwmDown\",\"value\":720}");
            Send(editor, "{\"type\":\"testHead\",\"action\":\"down\"}");

            Assert.Contains("M3 S720", sent[sent.Count - 1]);

            Send(editor, "{\"type\":\"setPlotter\",\"key\":\"plotterMode\",\"value\":\"z\"}");
            Send(editor, "{\"type\":\"setPlotter\",\"key\":\"zDown\",\"value\":-0.75}");
            Send(editor, "{\"type\":\"testHead\",\"action\":\"down\"}");

            Assert.Contains("Z-0.75", sent[sent.Count - 1]);
            Assert.DoesNotContain(",", sent[sent.Count - 1]);
        }
    }
}
