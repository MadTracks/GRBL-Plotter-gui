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
    }
}
