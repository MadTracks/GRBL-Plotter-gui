/*  Faz B testleri: SchemaBridge ve genişletilmiş TopBarBridge doğrulamaları.
 */

using GrblPlotter.WebUI;
using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;
using Xunit;

namespace GrblPlotter.Tests
{
    public class SchemaBridgeTests : IDisposable
    {
        private readonly string tempDir;
        private readonly JavaScriptSerializer js = new JavaScriptSerializer();

        public SchemaBridgeTests()
        {
            tempDir = Path.Combine(Path.GetTempPath(), "grblplotter-schemabridge-" + Guid.NewGuid().ToString("N"));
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

        private Dictionary<string, object> Send(SchemaBridge bridge, string payload)
        {
            string reply = bridge.Handle(payload);
            Assert.NotNull(reply);
            return js.Deserialize<Dictionary<string, object>>(reply);
        }

        [Fact]
        public void Load_lists_saved_schemas_with_thumbnails_and_tool_catalog_badges()
        {
            TestEnv.Reset("tr-TR");
            var store = new SchemaStore(Path.Combine(tempDir, "schemas"));
            byte[] png = new byte[] { 0x89, 0x50, 0x4E, 0x47 };

            JobSchema s1 = store.Save(new SchemaSaveRequest
            {
                Schema = new JobSchema
                {
                    Name = "Folyo Etiket",
                    DefaultCopies = 12,
                    WidthMm = 90.5,
                    HeightMm = 50.0,
                    EstimatedSeconds = 75,
                    PlotterMode = "servo",
                    Tools = new List<SchemaToolSummary>
                    {
                        new SchemaToolSummary { ToolNr = 1, Name = "Kiss-Cut", ToolType = "kiss_cut", ColorHex = "#ff5a1f", DiameterMm = 0.2, FeedXY = 1800 }
                    }
                },
                GCodeContent = "G0 X0 Y0\nM30",
                ThumbnailPngBytes = png
            });

            var bridge = new SchemaBridge(store);
            var reply = Send(bridge, "{\"type\":\"load\"}");

            Assert.Equal("state", reply["type"]);
            Assert.Equal(s1.Id, reply["selectedId"]);

            var schemas = (System.Collections.ArrayList)reply["schemas"];
            Assert.Single(schemas);
            var first = (Dictionary<string, object>)schemas[0];
            Assert.Equal("Folyo Etiket", first["name"]);
            Assert.Equal(12, first["defaultCopies"]);
            Assert.StartsWith("data:image/png;base64,", (string)first["thumbDataUrl"]);

            var tools = (System.Collections.ArrayList)first["tools"];
            var t0 = (Dictionary<string, object>)tools[0];
            Assert.Equal("ETİKET", t0["badge"]);
        }

        [Fact]
        public void Select_edit_create_duplicate_and_delete_dispatch_cleanly()
        {
            TestEnv.Reset("tr-TR");
            var store = new SchemaStore(Path.Combine(tempDir, "actions"));
            JobSchema s1 = store.Save(new SchemaSaveRequest
            {
                Schema = new JobSchema { Name = "Karton Kutu", DefaultCopies = 4 },
                GCodeContent = "G0 X10 Y10\nM30"
            });

            var bridge = new SchemaBridge(store);
            string selected = null;
            string edited = null;
            int createCount = 0;

            bridge.SchemaSelected += (s, id) => selected = id;
            bridge.SchemaEditRequested += (s, id) => edited = id;
            bridge.NewSchemaRequested += (s, e) => createCount++;

            Send(bridge, "{\"type\":\"select\",\"id\":\"" + s1.Id + "\"}");
            Assert.Equal(s1.Id, selected);

            Send(bridge, "{\"type\":\"edit\",\"id\":\"" + s1.Id + "\"}");
            Assert.Equal(s1.Id, edited);

            Send(bridge, "{\"type\":\"create\"}");
            Assert.Equal(1, createCount);

            var dupReply = Send(bridge, "{\"type\":\"duplicate\",\"id\":\"" + s1.Id + "\",\"name\":\"Karton Kutu V2\"}");
            var schemasAfterDup = (System.Collections.ArrayList)dupReply["schemas"];
            Assert.Equal(2, schemasAfterDup.Count);

            var delReply = Send(bridge, "{\"type\":\"delete\",\"id\":\"" + s1.Id + "\"}");
            var schemasAfterDel = (System.Collections.ArrayList)delReply["schemas"];
            Assert.Single(schemasAfterDel);
        }

        [Fact]
        public void TopBarBridge_supports_operator_workflow_modes_connect_and_theme()
        {
            TestEnv.Reset("tr-TR");
            var top = new TopBarBridge { Mode = "schemas", ActiveSchemaName = "Etiket Şeması", IsDirty = true };

            string askedMode = null;
            string askedTheme = null;
            int openConn = 0;
            int openTools = 0;

            top.ModeChanged += (s, m) => askedMode = m;
            top.ThemeChanged += (s, t) => askedTheme = t;
            top.OpenConnectionRequested += (s, e) => openConn++;
            top.OpenToolsRequested += (s, e) => openTools++;

            top.Handle("{\"type\":\"setMode\",\"mode\":\"preview\"}");
            Assert.Equal("preview", askedMode);

            top.Handle("{\"type\":\"setMode\",\"mode\":\"editor\"}");
            Assert.Equal("editor", askedMode);

            top.Handle("{\"type\":\"setTheme\",\"theme\":\"dark\"}");
            Assert.Equal("dark", askedTheme);

            top.Handle("{\"type\":\"openConnect\"}");
            Assert.Equal(1, openConn);

            top.Handle("{\"type\":\"openTools\"}");
            Assert.Equal(1, openTools);

            var state = js.Deserialize<Dictionary<string, object>>(top.Handle("{\"type\":\"load\"}"));
            Assert.Equal("Etiket Şeması", state["activeSchemaName"]);
            Assert.Equal(true, state["isDirty"]);
        }
    }
}
