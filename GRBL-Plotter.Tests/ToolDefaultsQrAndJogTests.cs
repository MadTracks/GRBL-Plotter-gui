/*  Regresyon testleri:
 *    1) Alet varsayilanlari (ToolTypeCatalog kaliciligi + ToolDefaultsBridge + SchemaEditorBridge.AddTool)
 *    2) Hibrit QR kod sema kodlayici / cozucu (SchemaQrCodec + SchemaQrBridge PNG)
 *    3) Klavye surekli jog hiz artisi (RunBridge jogHold boost=true vs false + jogCancel 0x85)
 */

using GrblPlotter.WebUI;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Xunit;

namespace GrblPlotter.Tests
{
    public class ToolDefaultsQrAndJogTests : IDisposable
    {
        private readonly string tempDir;
        private readonly JavaScriptSerializer js = new JavaScriptSerializer();

        public ToolDefaultsQrAndJogTests()
        {
            tempDir = Path.Combine(Path.GetTempPath(), "grblplotter-newfeat-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
        }

        public void Dispose()
        {
            ToolTypeCatalog.ResetDefaults();
            try
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, recursive: true);
            }
            catch { }
        }

        [Fact]
        public void ToolDefaults_SaveLoad_AppliesToNewSchemaTool_WithoutAffectingCatalogOnSchemaEdit()
        {
            TestEnv.Reset("tr-TR");
            ToolTypeCatalog.ResetDefaults();

            string defaultsPath = Path.Combine(tempDir, "tool-defaults.json");
            var bridge = new ToolDefaultsBridge(defaultsPath);

            string res = bridge.Handle("{\"type\":\"saveTool\",\"id\":\"drag_knife\",\"diameter\":0.35,\"feedXY\":1950,\"feedZ\":550,\"passes\":2,\"saveZ\":6.5,\"finalZ\":-0.45,\"saveS\":180,\"finalS\":760}");
            Assert.Contains("\"type\":\"state\"", res);
            Assert.True(File.Exists(defaultsPath));

            // Fabrika ayarina sifirlayip diskten tekrar yukle
            ToolTypeCatalog.ResetDefaults();
            Assert.NotEqual(1950f, ToolTypeCatalog.GetOrDefault("drag_knife").DefaultFeedXY);

            ToolTypeCatalog.LoadUserDefaults(defaultsPath);
            ToolTypeDefinition loaded = ToolTypeCatalog.GetOrDefault("drag_knife");
            Assert.Equal(0.35f, loaded.DefaultDiameter, 2);
            Assert.Equal(1950f, loaded.DefaultFeedXY, 1);
            Assert.Equal(550f, loaded.DefaultFeedZ, 1);
            Assert.Equal(2, loaded.DefaultPasses);
            Assert.Equal(6.5f, loaded.DefaultSaveZ, 2);
            Assert.Equal(-0.45f, loaded.DefaultFinalZ, 2);

            // Semaya yeni alet eklenince bu varsayilanlarla gelmeli
            var store = new SchemaStore(Path.Combine(tempDir, "schemas"));
            var editor = new SchemaEditorBridge(store);
            editor.BeginNew("Test Şema");
            editor.Handle("{\"type\":\"addTool\",\"toolType\":\"drag_knife\"}");

            ToolProperty added = ToolList.toolListArray[ToolList.toolListArray.Count - 1];
            Assert.Equal("drag_knife", added.ToolType);
            Assert.Equal(1950f, added.Plotter.FeedXY, 1);
            Assert.Equal(-0.45f, added.Plotter.FinalZ, 2);

            // Sema icinde degistirmek global katalog varsayilanini bozmamali
            editor.Handle("{\"type\":\"updateTool\",\"toolNr\":" + added.ToolNr + ",\"feedXY\":900}");
            Assert.Equal(900f, added.Plotter.FeedXY, 1);
            Assert.Equal(1950f, ToolTypeCatalog.GetOrDefault("drag_knife").DefaultFeedXY, 1);
        }

        [Fact]
        public void SchemaQrCodec_HybridRoundTrip_And_ShortcutFormats_Work()
        {
            var schema = new JobSchema
            {
                Id = "etiket-vinil-a1b2c3",
                Name = "Vinil Etiket 50x30",
                Notes = "Müşteri A",
                DefaultCopies = 12,
                OriginCorner = 1,
                ParkOnFinish = true,
                PlotterMode = "z",
                MaterialPreset = "vinyl",
                Tools = new List<SchemaToolSummary>
                {
                    new SchemaToolSummary { ToolNr = 1, Name = "Kiss-cut", ColorHex = "#ff5a1f", ToolType = "kiss_cut", DiameterMm = 0.2f, FeedXY = 1800f }
                },
                Settings = new Dictionary<string, string>
                {
                    { "DevicePlotterControlIndex", "1" },
                    { "DevicePlotterSpeed", "1800" },
                    { "DevicePlotterZDown", "-0.25" },
                    { "UnrelatedHugeKey", new string('X', 5000) } // QR'a dahil edilmemeli
                }
            };

            SchemaQrPayload built = SchemaQrCodec.BuildPayload(schema, includeSettings: true);
            string encoded = SchemaQrCodec.Encode(built);

            Assert.StartsWith(SchemaQrCodec.Prefix, encoded);
            Assert.True(encoded.Length < 1200, "Hibrit QR kompakt kalmali, uzunluk: " + encoded.Length);

            Assert.True(SchemaQrCodec.TryDecode(encoded, out SchemaQrPayload decoded, out string err), err);
            Assert.Equal("etiket-vinil-a1b2c3", decoded.SchemaId);
            Assert.Equal("Vinil Etiket 50x30", decoded.Name);
            Assert.Equal(12, decoded.DefaultCopies);
            Assert.Single(decoded.Tools);
            Assert.Equal("kiss_cut", decoded.Tools[0].ToolType);
            Assert.Equal("-0.25", decoded.Settings["DevicePlotterZDown"]);
            Assert.False(decoded.Settings.ContainsKey("UnrelatedHugeKey"));

            // Kisa GP1:id=...;copies=... formati
            Assert.True(SchemaQrCodec.TryDecode("GP1:id=kutu-b1;copies=25", out SchemaQrPayload shortDec, out _));
            Assert.Equal("kutu-b1", shortDec.SchemaId);
            Assert.Equal(25, shortDec.DefaultCopies);

            // Dogrudan .zip yolu
            Assert.True(SchemaQrCodec.TryDecode(@"\\server\jobs\order42.zip", out SchemaQrPayload zipDec, out _));
            Assert.Equal(@"\\server\jobs\order42.zip", zipDec.ZipPath);

            // PNG uretimi
            byte[] png = SchemaQrBridge.RenderQrPng(encoded);
            Assert.NotNull(png);
            Assert.True(png.Length > 100);
        }

        [Fact]
        public void RunBridge_JogHold_BoostIncreasesFeedrate_And_JogCancelSends0x85()
        {
            TestEnv.Reset("tr-TR");
            Properties.Settings.Default.DevicePlotterSpeed = 1200m;
            Grbl.isConnected = true;

            try
            {
                var bridge = new RunBridge(enableWatchdogTimer: false);
                var commands = new List<string>();
                var realtimes = new List<byte>();
                bridge.CommandReady += (s, e) => commands.Add(e.Command);
                bridge.RealtimeCommand += (s, e) => realtimes.Add(e.Realtime);

                bridge.Handle("{\"type\":\"jogHold\",\"vx\":1,\"vy\":0,\"vz\":0,\"boost\":false}");
                bridge.Handle("{\"type\":\"jogHold\",\"vx\":1,\"vy\":0,\"vz\":0,\"boost\":true}");
                bridge.Handle("{\"type\":\"jogCancel\"}");

                Assert.Equal(2, commands.Count);
                int normalFeed = ExtractFeed(commands[0]);
                int boostFeed = ExtractFeed(commands[1]);

                Assert.Equal(1200, normalFeed);
                Assert.True(boostFeed > normalFeed, $"Boost ({boostFeed}) normal ({normalFeed}) hizindan yuksek olmali");
                Assert.Contains(RunBridge.JogCancelByte, realtimes);
            }
            finally
            {
                Grbl.isConnected = false;
            }
        }

        private static int ExtractFeed(string cmd)
        {
            Match m = Regex.Match(cmd ?? "", @"F(\d+)");
            Assert.True(m.Success, "Komutta F hizi bulunamadi: " + cmd);
            return int.Parse(m.Groups[1].Value);
        }

        [Fact]
        public void ToolList_WriteXMLToString_And_ReadXML_PreservesMultipleToolsAndTypes()
        {
            TestEnv.Reset("tr-TR");
            ToolList.toolListArray.Clear();

            var t1 = new ToolProperty { ToolNr = 1, ToolName = "Sürükleme Bıçağı", ToolType = "drag_knife", GroupLayer = "1" };
            t1.Plotter.FeedXY = 1500f;
            var t2 = new ToolProperty { ToolNr = 2, ToolName = "Kırım Tekerleği", ToolType = "crease", GroupLayer = "2" };
            t2.Plotter.FeedXY = 1200f;
            var t3 = new ToolProperty { ToolNr = 3, ToolName = "Osilasyonlu", ToolType = "oscillating_knife", GroupLayer = "3" };
            t3.Plotter.FeedXY = 900f;
            ToolList.toolListArray.Add(t1);
            ToolList.toolListArray.Add(t2);
            ToolList.toolListArray.Add(t3);

            string xml = ToolList.WriteXMLToString();
            Assert.Contains("encoding=\"utf-8\"", xml, StringComparison.OrdinalIgnoreCase);

            string xmlPath = Path.Combine(tempDir, "tools.xml");
            File.WriteAllText(xmlPath, xml, new System.Text.UTF8Encoding(false));

            ToolList.toolListArray.Clear();
            ToolList.ReadXML(xmlPath);

            Assert.Equal(3, ToolList.toolListArray.Count);
            Assert.Equal("drag_knife", ToolList.toolListArray[0].ToolType);
            Assert.Equal("crease", ToolList.toolListArray[1].ToolType);
            Assert.Equal("oscillating_knife", ToolList.toolListArray[2].ToolType);

            // Eski kayitlardan kalan encoding="utf-16" baslikli UTF-8 dosyasi da bozulmadan okunmali
            string legacyXmlPath = Path.Combine(tempDir, "tools-legacy-utf16-decl.xml");
            File.WriteAllText(legacyXmlPath, xml.Replace("encoding=\"utf-8\"", "encoding=\"utf-16\""), new System.Text.UTF8Encoding(false));
            ToolList.toolListArray.Clear();
            ToolList.ReadXML(legacyXmlPath);
            Assert.Equal(3, ToolList.toolListArray.Count);
            Assert.Equal("crease", ToolList.toolListArray[1].ToolType);
        }

        [Fact]
        public void ShapeBridge_TargetLayer_CreatesNewToolAndTagsGeneratedGCode()
        {
            TestEnv.Reset("tr-TR");
            ToolTypeCatalog.ResetDefaults();
            ToolList.toolListArray.Clear();
            ToolList.toolListArray.Add(new ToolProperty { ToolNr = 1, ToolName = "Kalem", ToolType = "pen" });

            var bridge = new ShapeBridge();
            string reply = bridge.Handle("{\"type\":\"generate\",\"request\":{\"mode\":\"shape\",\"shape\":1,\"toolpath\":1,\"origin\":7,\"useDeviceDefaults\":true,\"sizeX\":40,\"sizeY\":25,\"targetToolNr\":-1,\"newToolType\":\"drag_knife\"}}");

            Assert.Contains("\"ok\":true", reply);
            Assert.Equal(2, ToolList.toolListArray.Count);
            Assert.Equal("drag_knife", ToolList.toolListArray[1].ToolType);
            Assert.Contains("ToolNr=\"2\"", bridge.LastGCode);
            Assert.Contains("Sürükleme bıçağı", bridge.LastGCode);
        }

        [Fact]
        public void SettingsBridge_MachineLimits_ManualAndTaughtCorners_UpdateSettings()
        {
            TestEnv.Reset("tr-TR");
            bool fired = false;
            EventHandler onChanged = (s, e) => fired = true;
            SettingsBridge.MachineLimitsChanged += onChanged;
            try
            {
                string r1 = SettingsBridge.Handle("{\"type\":\"applyMachineLimits\",\"rangeX\":1200,\"rangeY\":850,\"homeX\":0,\"homeY\":0,\"show\":true}");
                Assert.Contains("\"type\":\"values\"", r1);
                Assert.True(fired);
                Assert.Equal(1200m, Properties.Settings.Default.machineLimitsRangeX);
                Assert.Equal(850m, Properties.Settings.Default.machineLimitsRangeY);
                Assert.True(Properties.Settings.Default.machineLimitsShow);

                string r2 = SettingsBridge.Handle("{\"type\":\"applyTaughtCorners\",\"x1\":15.5,\"y1\":-10,\"x2\":615.5,\"y2\":390}");
                Assert.Contains("\"type\":\"values\"", r2);
                Assert.Equal(600m, Properties.Settings.Default.machineLimitsRangeX);
                Assert.Equal(400m, Properties.Settings.Default.machineLimitsRangeY);
                Assert.Equal(15.5m, Properties.Settings.Default.machineLimitsHomeX);
                Assert.Equal(-10m, Properties.Settings.Default.machineLimitsHomeY);
            }
            finally
            {
                SettingsBridge.MachineLimitsChanged -= onChanged;
            }
        }

        [Fact]
        public void GeneratorLayerHelper_PreservesShapeGroupsAndSyncsToolColors()
        {
            ToolList.toolListArray.Clear();
            ToolList.toolListArray.Add(new ToolProperty
            {
                ToolNr = 1,
                ToolName = "Kalem",
                ToolType = "pen",
                GroupColor = System.Drawing.ColorTranslator.FromHtml("#00aa55")
            });
            ToolList.toolListArray.Add(new ToolProperty
            {
                ToolNr = 5,
                ToolName = "Kesim Bıçağı",
                ToolType = "drag_knife",
                GroupColor = System.Drawing.ColorTranslator.FromHtml("#ff00aa")
            });

            string originalWithShape =
                "G90\r\n" +
                "(<Group Id=\"5\" Type=\"Shape\" PenColor=\"8b7cff\" ToolNr=\"5\" ToolName=\"Eski Ad\">\r\n" +
                "(<Figure Id=\"1\" Geometry=\"Shape\" PenColor=\"8b7cff\" PenWidth=\"0.40\">\r\n" +
                "G00 X10 Y10\r\nG01 X50 Y10\r\n" +
                "(</Figure>)\r\n" +
                "(</Group>)\r\n" +
                "(<Group Id=\"1\" PenColor=\"000000\" ToolNr=\"1\" ToolName=\"Black\">\r\n" +
                "(<Figure Id=\"2\" Geometry=\"path\" PenColor=\"000000\">\r\n" +
                "G01 X20 Y20\r\n" +
                "(</Figure>)\r\n" +
                "(</Group>)\r\n";

            List<string> preserved = GeneratorLayerHelper.ExtractAddedGeneratorGroups(originalWithShape);
            Assert.Single(preserved);
            Assert.Contains("Type=\"Shape\"", preserved[0]);

            string freshReimport =
                "G90\r\n" +
                "(<Group Id=\"1\" PenColor=\"000000\" ToolNr=\"1\" ToolName=\"Black\">\r\n" +
                "(<Figure Id=\"2\" Geometry=\"path\" PenColor=\"000000\">\r\n" +
                "G01 X20 Y20\r\n" +
                "(</Figure>)\r\n" +
                "(</Group>)\r\n";

            string merged = GeneratorLayerHelper.ReinsertGeneratorGroups(freshReimport, preserved);
            string synced = GeneratorLayerHelper.SyncToolColorsInGCode(merged);

            Assert.Contains("Type=\"Shape\"", synced);
            Assert.Contains("PenColor=\"ff00aa\"", synced);
            Assert.Contains("ToolName=\"Kesim Bıçağı\"", synced);
            Assert.Contains("PenColor=\"00aa55\"", synced);
            Assert.DoesNotContain("PenColor=\"8b7cff\"", synced);
        }
    }
}
