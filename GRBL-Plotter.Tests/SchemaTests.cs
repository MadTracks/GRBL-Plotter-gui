/*  Faz A testleri: SchemaStore, ToolTypeCatalog, ToolList tr-TR XML ve
 *  SchemaSettingsSnapshot sızıntısızlık (no-leakage) doğrulamaları.
 */

using GrblPlotter.WebUI;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using Xunit;

namespace GrblPlotter.Tests
{
    public class SchemaTests : IDisposable
    {
        private readonly string tempDir;

        public SchemaTests()
        {
            tempDir = Path.Combine(Path.GetTempPath(), "grblplotter-schema-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
        }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, recursive: true);
            }
            catch { /* temp cleanup */ }
        }

        [Fact]
        public void SchemaStore_crud_duplicate_and_run_counters_work()
        {
            TestEnv.Reset("tr-TR");
            var store = new SchemaStore(Path.Combine(tempDir, "schemas"));

            string svgPath = TestEnv.ResolveFixture("graphic_fiducial_circle.svg");
            byte[] fakePng = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

            JobSchema saved = store.Save(new SchemaSaveRequest
            {
                Schema = new JobSchema
                {
                    Name = "Kutu Kesim #1",
                    DefaultCopies = 5,
                    WidthMm = 120.5,
                    HeightMm = 80.25,
                    EstimatedSeconds = 42.5,
                    PlotterMode = "servo",
                    Tools = new List<SchemaToolSummary>
                    {
                        new SchemaToolSummary { ToolNr = 1, Name = "Sürükleme Bıçağı", ToolType = "drag_knife", ColorHex = "#ff5a1f", DiameterMm = 0.2, FeedXY = 1500 }
                    },
                    Settings = new Dictionary<string, string> { { "DevicePlotterSpeed", "1500" } }
                },
                SourceFilePath = svgPath,
                GCodeContent = "G90\nG0 X0 Y0\nG1 X10.5 Y20.25 F1500\nM30\n",
                ToolsXmlContent = "<ToolList Device=\"Plotter\" Amount=\"1\" />",
                ThumbnailPngBytes = fakePng
            });

            Assert.False(string.IsNullOrWhiteSpace(saved.Id));
            Assert.Equal("source.svg", saved.SourceFileName);
            Assert.True(File.Exists(store.GetSourceFilePath(saved.Id)));
            Assert.Contains("G1 X10.5 Y20.25 F1500", store.ReadGCode(saved.Id));
            Assert.Equal(fakePng, store.ReadThumbnailBytes(saved.Id));

            // List + Load under tr-TR verifies decimal invariant serialization
            List<JobSchema> all = store.List();
            Assert.Single(all);
            JobSchema loaded = store.Load(saved.Id);
            Assert.Equal(120.5, loaded.WidthMm, 3);
            Assert.Equal(80.25, loaded.HeightMm, 3);
            Assert.Equal(5, loaded.DefaultCopies);
            Assert.Equal("drag_knife", loaded.Tools[0].ToolType);

            // RecordRun increments counters and sets LastUsedUtc
            JobSchema afterRun = store.RecordRun(saved.Id, copiesProduced: 5, copiesRejected: 1);
            Assert.Equal(1, afterRun.TotalRuns);
            Assert.Equal(5, afterRun.TotalCopiesProduced);
            Assert.Equal(1, afterRun.TotalCopiesRejected);
            Assert.False(string.IsNullOrEmpty(afterRun.LastUsedUtc));

            // Duplicate copies assets but resets production counters
            JobSchema copy = store.Duplicate(saved.Id, "Kutu Kesim #2");
            Assert.NotEqual(saved.Id, copy.Id);
            Assert.Equal("Kutu Kesim #2", copy.Name);
            Assert.Equal(0, copy.TotalRuns);
            Assert.Equal(0, copy.TotalCopiesProduced);
            Assert.Contains("G1 X10.5 Y20.25 F1500", store.ReadGCode(copy.Id));

            Assert.Equal(2, store.List().Count);
            Assert.True(store.Delete(saved.Id));
            Assert.Single(store.List());
        }

        [Theory]
        [InlineData("../escape")]
        [InlineData("..\\escape")]
        [InlineData("sub/path")]
        [InlineData("C:\\abs")]
        [InlineData("")]
        public void SchemaStore_rejects_path_traversal_ids(string badId)
        {
            var store = new SchemaStore(Path.Combine(tempDir, "guard"));
            Assert.False(SchemaStore.IsValidId(badId));
            Assert.Throws<ArgumentException>(() => store.Load(badId));
        }

        [Fact]
        public void SchemaStore_zip_export_and_import_round_trip()
        {
            TestEnv.Reset("tr-TR");
            var srcStore = new SchemaStore(Path.Combine(tempDir, "src-schemas"));
            var dstStore = new SchemaStore(Path.Combine(tempDir, "dst-schemas"));

            JobSchema s1 = srcStore.Save(new SchemaSaveRequest
            {
                Schema = new JobSchema { Name = "Etiket A", DefaultCopies = 3, WidthMm = 45.5, HeightMm = 30.0 },
                SourceFileBytes = System.Text.Encoding.UTF8.GetBytes("<svg/>"),
                SourceExtension = ".svg",
                GCodeContent = "G0 X1 Y2\nM30",
                ToolsXmlContent = "<ToolList/>"
            });

            string singleZip = Path.Combine(tempDir, "etiket_a.zip");
            srcStore.ExportZip(s1.Id, singleZip);

            List<JobSchema> imported = dstStore.ImportZip(singleZip);
            Assert.Single(imported);
            Assert.Equal("Etiket A", imported[0].Name);
            Assert.Equal(3, imported[0].DefaultCopies);
            Assert.Equal(45.5, imported[0].WidthMm, 3);
            Assert.Equal("G0 X1 Y2\nM30", dstStore.ReadGCode(imported[0].Id));
        }

        [Fact]
        public void ToolList_xml_round_trip_is_invariant_under_Turkish_culture()
        {
            TestEnv.Reset("tr-TR");
            DeviceProfile.SelectedDevice = DeviceSelection.Plotter;

            ToolList.Reset();
            var tool = new ToolProperty
            {
                ToolNr = 1,
                ToolName = "Yarım Kesim Bıçağı",
                ToolType = "kiss_cut",
                GroupColor = ColorTranslator.FromHtml("#ff5a1f"),
                GroupWidth = 1.75f,
                GroupLayer = "CutLayer"
            };
            tool.Plotter.Diameter = 0.35f;
            tool.Plotter.FeedXY = 1450.5f;
            tool.Plotter.FeedZ = 550.25f;
            tool.Plotter.FinalZ = -0.45f;
            tool.Plotter.SaveZ = 2.5f;
            tool.Plotter.FinalS = 720f;
            tool.Plotter.SaveS = 180f;
            tool.Plotter.Fill.Enable = true;
            tool.Plotter.Fill.Distance = 0.65f;
            tool.Plotter.Fill.Angle = 45.5f;
            ToolList.Add(tool);

            string xmlPath = Path.Combine(tempDir, "tools_tr.xml");
            ToolList.WriteXML(xmlPath);

            string rawXml = File.ReadAllText(xmlPath);
            Assert.Contains("Width=\"1.75\"", rawXml);
            Assert.Contains("Type=\"kiss_cut\"", rawXml);
            Assert.Contains("Diameter=\"0.35\"", rawXml);
            Assert.Contains("Distance=\"0.65\"", rawXml);

            ToolList.Reset();
            ToolList.ReadXML(xmlPath);

            ToolProperty back = ToolList.GetToolProperties(1);
            Assert.Equal("kiss_cut", back.ToolType);
            Assert.Equal(1.75f, back.GroupWidth, 3);
            Assert.Equal(0.35f, back.Plotter.Diameter, 3);
            Assert.Equal(1450.5f, back.Plotter.FeedXY, 3);
            Assert.Equal(-0.45f, back.Plotter.FinalZ, 3);
            Assert.True(back.Plotter.Fill.Enable);
            Assert.Equal(0.65f, back.Plotter.Fill.Distance, 3);
            Assert.Equal(45.5f, back.Plotter.Fill.Angle, 3);
        }

        [Fact]
        public void ToolTypeCatalog_exposes_cutter_plotter_heads_and_extensibility()
        {
            ToolTypeCatalog.ResetDefaults();
            IReadOnlyList<ToolTypeDefinition> all = ToolTypeCatalog.GetAll();
            Assert.Contains(all, t => t.Id == "pen");
            Assert.Contains(all, t => t.Id == "drag_knife");
            Assert.Contains(all, t => t.Id == "tangential_knife");
            Assert.Contains(all, t => t.Id == "kiss_cut");
            Assert.Contains(all, t => t.Id == "crease");
            Assert.Contains(all, t => t.Id == "brush");
            Assert.Contains(all, t => t.Id == "custom");

            ToolTypeCatalog.Register(new ToolTypeDefinition
            {
                Id = "rotary_blade",
                LabelTr = "Döner Kumaş Bıçağı",
                LabelEn = "Rotary Fabric Blade",
                PropertyGroups = new[] { "core", "lift", "depth" },
                SpecificFields = new[] { "diameter", "passes" }
            });

            Assert.Equal("Döner Kumaş Bıçağı", ToolTypeCatalog.GetOrDefault("rotary_blade").LabelTr);
            Assert.Equal("pen", ToolTypeCatalog.GetOrDefault("non_existent_type").Id);
            ToolTypeCatalog.ResetDefaults();
        }

        [Fact]
        public void SchemaSettingsSnapshot_prevents_setting_leakage_across_schemas_end_to_end()
        {
            const string fixture = "graphic_grbl_4colors.svg";

            // 1. Temiz ortamda Şema B'yi (Servo kalem, sade çizim) tanımla ve referans G-code'u üret
            TestEnv.Reset("tr-TR");
            SchemaSettingsSnapshot.ResetToFactoryDefaultsForPlotter();
            Properties.Settings.Default.DevicePlotterControlIndex = 0; // Servo
            Properties.Settings.Default.DevicePlotterSpeed = 1250m;
            Properties.Settings.Default.DevicePlotterToolDiameter = 0.5m;
            Properties.Settings.Default.importGCPWMUp = 200m;
            Properties.Settings.Default.importGCPWMDown = 750m;
            Properties.Settings.Default.DevicePlotterHatchFillEnable = false;
            Properties.Settings.Default.importGCToolListUse = false;

            // Makineye özgü ayar şema geçişinde EZİLMEMELİ
            Properties.Settings.Default.machineLimitsRangeX = 610m;

            Dictionary<string, string> snapshotB = SchemaSettingsSnapshot.Capture();
            SchemaSettingsSnapshot.Apply(snapshotB);
            string expectedB = ImportGoldenTests.Normalize(Import.Run(fixture));

            // 2. Şimdi tamamen farklı ve agresif bir Şema A uygula (Z ekseni, tarama dolgulu, hızlı)
            Properties.Settings.Default.DevicePlotterControlIndex = 1; // Z-axis
            Properties.Settings.Default.DevicePlotterSpeed = 4800m;
            Properties.Settings.Default.DevicePlotterSpeedZ = 900m;
            Properties.Settings.Default.DevicePlotterZUp = 4.5m;
            Properties.Settings.Default.DevicePlotterZDown = -2.2m;
            Properties.Settings.Default.DevicePlotterHatchFillEnable = true;
            Properties.Settings.Default.DevicePlotterHatchFillDistance = 2.5m;
            Properties.Settings.Default.DevicePlotterPathOptimation = true;
            Properties.Settings.Default.importGCAddComments = false;
            Dictionary<string, string> snapshotA = SchemaSettingsSnapshot.Capture();

            SchemaSettingsSnapshot.Apply(snapshotA);
            string outputA = ImportGoldenTests.Normalize(Import.Run(fixture));
            Assert.NotEqual(expectedB, outputA);

            // 3. TestEnv.Reset() ÇAĞIRMADAN doğrudan Şema B'ye geri dön (hatta eksik anahtar senaryosunu da sına)
            var partialSnapshotB = new Dictionary<string, string>(snapshotB);
            partialSnapshotB.Remove("DevicePlotterHatchFillEnable"); // fabrika varsayılanı false'a dönmeli
            partialSnapshotB.Remove("DevicePlotterPathOptimation");

            SchemaSettingsSnapshot.Apply(partialSnapshotB);
            string actualBAfterA = ImportGoldenTests.Normalize(Import.Run(fixture));

            Assert.Equal(expectedB, actualBAfterA);
            Assert.Equal(610m, Properties.Settings.Default.machineLimitsRangeX);
        }

        [Fact]
        public void SchemaStore_ResaveExistingSchema_WithSameSourcePath_PreservesSourceFile()
        {
            string sourceSvg = Path.Combine(tempDir, "input.svg");
            const string svgContent = "<svg xmlns='http://www.w3.org/2000/svg'><rect width='10' height='10'/></svg>";
            File.WriteAllText(sourceSvg, svgContent);

            var store = new SchemaStore(Path.Combine(tempDir, "schemas"));
            JobSchema first = store.Save(new SchemaSaveRequest
            {
                Schema = new JobSchema { Name = "Düzenlenecek Şema", SourceType = "SVG" },
                SourceFilePath = sourceSvg,
                GCodeContent = "G0 X0 Y0\nG1 X10 Y10"
            });

            string persistedSource = store.GetSourceFilePath(first.Id);
            Assert.True(File.Exists(persistedSource));

            // Mevcut semayi kendi source.svg yoluyla tekrar kaydet (duzenleme akisi)
            JobSchema updated = store.Save(new SchemaSaveRequest
            {
                Schema = new JobSchema { Id = first.Id, Name = "Düzenlenmiş Şema", SourceType = "SVG" },
                SourceFilePath = persistedSource,
                GCodeContent = "G0 X0 Y0\nG1 X20 Y20"
            });

            string afterResave = store.GetSourceFilePath(updated.Id);
            Assert.Equal(first.Id, updated.Id);
            Assert.True(File.Exists(afterResave));
            Assert.Equal(svgContent, File.ReadAllText(afterResave));
            Assert.Equal("source.svg", updated.SourceFileName);
        }

        [Fact]
        public void SchemaStore_ResaveExistingSchema_WithDifferentSourceExtension_ReplacesSourceSafely()
        {
            string sourceSvg = Path.Combine(tempDir, "first.svg");
            string sourceDxf = Path.Combine(tempDir, "second.dxf");
            File.WriteAllText(sourceSvg, "<svg/>");
            File.WriteAllText(sourceDxf, "0\nEOF\n");

            var store = new SchemaStore(Path.Combine(tempDir, "schemas"));
            JobSchema first = store.Save(new SchemaSaveRequest
            {
                Schema = new JobSchema { Name = "Kaynak Değişen Şema", SourceType = "SVG" },
                SourceFilePath = sourceSvg,
                GCodeContent = "G0 X0 Y0"
            });

            string oldSvgPath = store.GetSourceFilePath(first.Id);
            Assert.True(File.Exists(oldSvgPath));

            JobSchema updated = store.Save(new SchemaSaveRequest
            {
                Schema = new JobSchema { Id = first.Id, Name = "Kaynak Değişen Şema", SourceType = "DXF" },
                SourceFilePath = sourceDxf,
                GCodeContent = "G0 X5 Y5"
            });

            string newSourcePath = store.GetSourceFilePath(updated.Id);
            Assert.False(File.Exists(oldSvgPath));
            Assert.True(File.Exists(newSourcePath));
            Assert.Equal("source.dxf", updated.SourceFileName);
            Assert.Equal("0\nEOF\n", File.ReadAllText(newSourcePath));
        }

        [Fact]
        public void Schema_vacuum_defaults_to_true_and_can_be_disabled_per_schema()
        {
            TestEnv.Reset("tr-TR");
            var store = new SchemaStore(Path.Combine(tempDir, "vacuum-schemas"));

            // 1. Yeni sema varsayilan olarak vakum acik gelir
            var editor = new SchemaEditorBridge(store);
            editor.BeginNew("Vakum Varsayılan");
            Assert.True(editor.VacuumEnabled);

            JobSchema defaultSaved = editor.SaveToStore();
            Assert.True(defaultSaved.VacuumEnabled);
            Assert.True(store.Load(defaultSaved.Id).VacuumEnabled);

            // 2. Semaya ozel vakum kapatilabilir ve saklanir
            editor.Handle("{\"type\":\"setMeta\",\"vacuumEnabled\":false}");
            Assert.False(editor.VacuumEnabled);
            JobSchema disabledSaved = editor.SaveToStore();
            Assert.False(disabledSaved.VacuumEnabled);
            Assert.False(store.Load(disabledSaved.Id).VacuumEnabled);

            // 3. Eski JSON'da vacuumEnabled anahtari yoksa yine varsayilan true okunur
            byte[] legacyJson = System.Text.Encoding.UTF8.GetBytes("{\"id\":\"legacy-1\",\"name\":\"Eski Şema\"}");
            JobSchema legacy = SchemaStore.DeserializeSchema(legacyJson);
            Assert.NotNull(legacy);
            Assert.True(legacy.VacuumEnabled);
        }

        [Fact]
        public void RunBridge_controls_vacuum_automatically_based_on_schema_setting()
        {
            TestEnv.Reset("tr-TR");
            bool prevConnected = Grbl.isConnected;
            Grbl.isConnected = true;
            try
            {
                var cmds = new List<string>();
                using (var run = new RunBridge(enableWatchdogTimer: false))
                {
                    run.LineTotal = 10;
                    run.CommandReady += (s, e) => cmds.Add(e.Command);

                    // Vakum acik sema: baslarken M8, bitince M9
                    run.BeginBatch("s1", "Vakumlu İş", 2, vacuumEnabled: true);
                    Assert.True(run.VacuumEnabled);
                    Assert.False(run.VacuumActive);

                    run.Handle("{\"type\":\"batch\",\"cmd\":\"startCopy\"}");
                    Assert.Contains("M8", cmds);
                    Assert.True(run.VacuumActive);

                    run.NotifyCopyFinishedCleanly();
                    Assert.Contains("M9", cmds);
                    Assert.False(run.VacuumActive);

                    // Vakum kapali sema: M8 gondermez
                    cmds.Clear();
                    run.BeginBatch("s2", "Vakumsuz İş", 1, vacuumEnabled: false);
                    Assert.False(run.VacuumEnabled);

                    run.Handle("{\"type\":\"batch\",\"cmd\":\"startCopy\"}");
                    Assert.DoesNotContain("M8", cmds);
                    Assert.False(run.VacuumActive);

                    // Manuel toggleVacuum ac/kapat
                    run.Handle("{\"type\":\"action\",\"name\":\"toggleVacuum\"}");
                    Assert.Contains("M8", cmds);
                    Assert.True(run.VacuumActive);

                    run.Handle("{\"type\":\"action\",\"name\":\"toggleVacuum\"}");
                    Assert.Contains("M9", cmds);
                    Assert.False(run.VacuumActive);
                }
            }
            finally
            {
                Grbl.isConnected = prevConnected;
            }
        }

        [Fact]
        public void Svg_CorelDraw_scientific_notation_matrix_transform_loads_without_error()
        {
            TestEnv.Reset("tr-TR");
            string svgPath = Path.Combine(tempDir, "coreldraw_matrix.svg");
            File.WriteAllText(svgPath, @"<?xml version=""1.0"" encoding=""UTF-8""?>
<svg xmlns=""http://www.w3.org/2000/svg"" width=""127.908mm"" height=""193.435mm"" viewBox=""0 0 138 209"">
  <g id=""Katman_x0020_1"">
    <circle fill=""none"" stroke=""#E31E24"" stroke-width=""0.216194"" cx=""3"" cy=""3"" r=""3""/>
    <rect fill=""none"" stroke=""#2B2A29"" stroke-width=""0.216194"" transform=""matrix(2.64845E-014 1 -1 2.64845E-014 83.8159 21.4064)"" width=""56.6749"" height=""77.2219""/>
    <polygon fill=""none"" stroke=""#2B2A29"" stroke-width=""0.216194"" points=""51,93 91,132 91,187 23,187 34,123 ""/>
  </g>
</svg>");

            bool ok = GCodeFromSvg.ConvertFromFile(svgPath, false, null, null);
            Assert.True(ok);
            Assert.False(string.IsNullOrWhiteSpace(Graphic.GCode?.ToString()));
            Assert.DoesNotContain("Error", GCodeFromSvg.ConversionInfo ?? "", StringComparison.OrdinalIgnoreCase);
        }
    }
}
