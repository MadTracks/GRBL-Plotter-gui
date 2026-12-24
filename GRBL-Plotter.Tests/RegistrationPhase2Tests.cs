using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using GrblPlotter;
using Xunit;

namespace GrblPlotter.Tests
{
    public class RegistrationPhase2Tests
    {
        [Fact]
        public void LinearAffine_Recovers_Independent_ScaleX_ScaleY_Angle_And_Shear()
        {
            var design = new List<RegistrationPoint2D>
            {
                new RegistrationPoint2D(10, 10),
                new RegistrationPoint2D(210, 10),
                new RegistrationPoint2D(210, 160),
                new RegistrationPoint2D(10, 160)
            };

            var cfg = new VirtualSheetConfig
            {
                Enabled = true,
                SheetOffsetX = 4.5,
                SheetOffsetY = -3.2,
                SheetAngleDeg = 3.5,
                SheetScale = 1.015,
                SheetScaleY = 0.992,
                SheetShearDeg = 1.2,
                CameraToToolOffsetX = 18.0,
                CameraToToolOffsetY = -12.0
            };

            var measured = design.Select(p =>
            {
                var sp = VirtualSheetRenderer.MapDesignToVirtualSheet(p, design[0], cfg);
                return new RegistrationPoint2D(sp.X - cfg.CameraToToolOffsetX, sp.Y - cfg.CameraToToolOffsetY);
            }).ToList();

            MultiPointRegistrationResult res = MultiPointRegistrationSolver.Solve(
                design, measured, CompensationKind.LinearAffine,
                cfg.CameraToToolOffsetX, cfg.CameraToToolOffsetY);

            Assert.True(res.Success, res.Error);
            Assert.InRange(res.DeltaAngleDeg, 3.4, 3.6);
            Assert.InRange(res.ScaleX, 1.014, 1.016);
            Assert.InRange(res.ScaleY, 0.991, 0.993);
            Assert.InRange(res.ShearDeg, 1.1, 1.3);
            Assert.True(res.MaxResidualMm < 0.01, "Residual too high: " + res.MaxResidualMm);

            // Interior point should map accurately
            var testPt = new RegistrationPoint2D(110, 85);
            var expected = VirtualSheetRenderer.MapDesignToVirtualSheet(testPt, design[0], cfg);
            var actual = res.TransformPoint(testPt.X, testPt.Y);
            Assert.InRange(actual.X, expected.X - 0.02, expected.X + 0.02);
            Assert.InRange(actual.Y, expected.Y - 0.02, expected.Y + 0.02);
        }

        [Fact]
        public void FullCompensation_Delaunay_Captures_NonLinear_CornerBow_On_6_Points()
        {
            var design = new List<RegistrationPoint2D>
            {
                new RegistrationPoint2D(0, 0),
                new RegistrationPoint2D(100, 0),
                new RegistrationPoint2D(200, 0),
                new RegistrationPoint2D(200, 150),
                new RegistrationPoint2D(100, 150),
                new RegistrationPoint2D(0, 150)
            };

            var cfg = new VirtualSheetConfig
            {
                Enabled = true,
                SheetOffsetX = 2.0,
                SheetOffsetY = 1.5,
                SheetAngleDeg = 1.8,
                SheetScale = 1.01,
                SheetScaleY = 1.005,
                CornerBowMm = 4.0 // non-linear local distortion!
            };

            var measured = design.Select(p =>
                VirtualSheetRenderer.MapDesignToVirtualSheet(p, design[0], cfg)).ToList();

            MultiPointRegistrationResult fullRes = MultiPointRegistrationSolver.Solve(
                design, measured, CompensationKind.FullCompensation);
            MultiPointRegistrationResult affineRes = MultiPointRegistrationSolver.Solve(
                design, measured, CompensationKind.LinearAffine);

            Assert.True(fullRes.Success, fullRes.Error);
            Assert.True(fullRes.Triangles.Count >= 4, "Expected at least 4 Delaunay triangles for 6 points");
            Assert.True(fullRes.MaxResidualMm < 0.001, "Delaunay must interpolate control points exactly");
            Assert.True(affineRes.MaxResidualMm > 0.5, "Affine should have non-zero residual on non-linear bow");

            // Check every control point maps with < 0.001 mm error
            for (int i = 0; i < design.Count; i++)
            {
                var mapped = fullRes.TransformPoint(design[i].X, design[i].Y);
                Assert.InRange(mapped.X, measured[i].X - 0.001, measured[i].X + 0.001);
                Assert.InRange(mapped.Y, measured[i].Y - 0.001, measured[i].Y + 0.001);
            }
        }

        [Fact]
        public void GCodeTransformer_Breaks_Long_Lines_And_Linearizes_Arcs()
        {
            var design = new List<RegistrationPoint2D>
            {
                new RegistrationPoint2D(0, 0),
                new RegistrationPoint2D(100, 0),
                new RegistrationPoint2D(100, 100),
                new RegistrationPoint2D(0, 100)
            };
            var cfg = new VirtualSheetConfig
            {
                SheetOffsetX = 5.0,
                SheetOffsetY = 2.0,
                SheetAngleDeg = 0,
                SheetScale = 1.0,
                CornerBowMm = 3.0
            };
            var measured = design.Select(p => VirtualSheetRenderer.MapDesignToVirtualSheet(p, design[0], cfg)).ToList();
            var res = MultiPointRegistrationSolver.Solve(design, measured, CompensationKind.FullCompensation);

            string gcode = string.Join("\n", new[]
            {
                "G90",
                "G0 X0 Y0",
                "G1 X100 Y0 F1200",
                "G2 X100 Y20 I0 J10"
            });

            string transformed = GCodeCompensationTransformer.Apply(gcode, res, maxSegmentLengthMm: 10.0);
            string[] lines = transformed.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);

            // 100 mm G1 line broken into 10 segments + linearized G2 arc -> well over 15 G01 lines and NO G2 remaining
            int g1Count = lines.Count(l => l.StartsWith("G01 ") || l.StartsWith("G1 "));
            Assert.True(g1Count >= 14, "Expected subdivided G01 + linearized arc segments, got " + g1Count);
            Assert.DoesNotContain(lines, l => l.StartsWith("G2 ") || l.StartsWith("G02 "));
        }

        [Fact]
        public void GCodeTransformer_RegisterCurve_Preserves_Exact_CAD_Dimensions_Per_Figure()
        {
            // Sheet stretched by +5% in X and Y, rotated 0 deg, shifted +10,+10
            var design = new List<RegistrationPoint2D>
            {
                new RegistrationPoint2D(0, 0),
                new RegistrationPoint2D(200, 0),
                new RegistrationPoint2D(200, 200),
                new RegistrationPoint2D(0, 200)
            };
            var measured = design.Select(p => new RegistrationPoint2D(p.X * 1.05 + 10.0, p.Y * 1.05 + 10.0)).ToList();
            var res = MultiPointRegistrationSolver.Solve(design, measured, CompensationKind.RegisterCurve);
            Assert.True(res.Success);

            // A 20x20 mm square centered at (100, 100)
            string gcode = string.Join("\n", new[]
            {
                "(<Figure Id=\"1\" >)",
                "G0 X90 Y90",
                "G1 X110 Y90",
                "G1 X110 Y110",
                "G1 X90 Y110",
                "G1 X90 Y90",
                "(</Figure>)"
            });

            string outCode = GCodeCompensationTransformer.Apply(gcode, res, maxSegmentLengthMm: 0);

            // Parse all X/Y coordinates in the transformed figure
            var xs = new List<double>();
            var ys = new List<double>();
            foreach (string line in outCode.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (!line.StartsWith("G0") && !line.StartsWith("G1")) continue;
                foreach (string tok in line.Split(' '))
                {
                    if (tok.StartsWith("X")) xs.Add(double.Parse(tok.Substring(1), CultureInfo.InvariantCulture));
                    if (tok.StartsWith("Y")) ys.Add(double.Parse(tok.Substring(1), CultureInfo.InvariantCulture));
                }
            }

            double width = xs.Max() - xs.Min();
            double height = ys.Max() - ys.Min();
            double centerX = (xs.Max() + xs.Min()) * 0.5;
            double centerY = (ys.Max() + ys.Min()) * 0.5;

            // Dimensions MUST remain exact CAD 20x20 mm (NOT 21x21 mm!) while center moves to 100*1.05+10 = 115
            Assert.InRange(width, 19.95, 20.05);
            Assert.InRange(height, 19.95, 20.05);
            Assert.InRange(centerX, 114.9, 115.1);
            Assert.InRange(centerY, 114.9, 115.1);
        }

        [Theory]
        [InlineData(RegMarkGeometry.Circle)]
        [InlineData(RegMarkGeometry.Donut)]
        [InlineData(RegMarkGeometry.Cross)]
        [InlineData(RegMarkGeometry.Edge)]
        public void ClosedLoop_VirtualSheetRenderer_To_MarkDetector_All_Geometries(RegMarkGeometry geometry)
        {
            var design = new List<RegistrationPoint2D>
            {
                new RegistrationPoint2D(20, 20),
                new RegistrationPoint2D(180, 20),
                new RegistrationPoint2D(180, 120),
                new RegistrationPoint2D(20, 120)
            };
            var cfg = new VirtualSheetConfig
            {
                Enabled = true,
                SheetOffsetX = 3.0,
                SheetOffsetY = -1.5,
                SheetAngleDeg = 2.0,
                SheetScale = 1.0,
                MarkGeometry = geometry,
                MarkDiameterMm = 6.0
            };

            const double pxPerMm = 10.0;
            RegistrationPoint2D expectedWorld = VirtualSheetRenderer.MapDesignToVirtualSheet(design[0], design[0], cfg);

            // Position camera near expected corner (off by 2 mm so detector has to locate it)
            double camX = design[0].X;
            double camY = design[0].Y;

            using (Bitmap frame = VirtualSheetRenderer.RenderFrame(640, 480, camX, camY, pxPerMm, design, cfg))
            {
                MarkDetectionResult det = MarkDetector.Detect(frame, geometry, darkThreshold: 110, minSizePx: 18, maxSizePx: 180);
                Assert.True(det.Found, "Detector failed for geometry: " + geometry);

                double measuredX = camX + (det.CenterPx.X - 320.0) / pxPerMm;
                double measuredY = camY - (det.CenterPx.Y - 240.0) / pxPerMm;

                double tol = geometry == RegMarkGeometry.Edge ? 0.6 : 0.25;
                Assert.InRange(measuredX, expectedWorld.X - tol, expectedWorld.X + tol);
                Assert.InRange(measuredY, expectedWorld.Y - tol, expectedWorld.Y + tol);
            }
        }

        [Fact]
        public void Similarity_With_5_Points_Uses_All_Points_Via_Least_Squares()
        {
            // 5 nokta: P1..P5 — P2'de +0.6 mm olcum gurultusu var; tum noktalarla cozuldugunde
            // yalnizca P1-P2 kullanan 2-nokta cozumune kiyasla olcek ve konum hatasi cok dusuk olmali.
            var design = new List<RegistrationPoint2D>
            {
                new RegistrationPoint2D(2.78, 2.78),
                new RegistrationPoint2D(125.13, 2.78),
                new RegistrationPoint2D(125.13, 38.88),
                new RegistrationPoint2D(125.13, 190.66),
                new RegistrationPoint2D(2.78, 190.66)
            };
            var measured = new List<RegistrationPoint2D>
            {
                new RegistrationPoint2D(12.78, 22.78),
                new RegistrationPoint2D(135.73, 22.78), // +0.60 mm gurultu
                new RegistrationPoint2D(135.13, 58.88),
                new RegistrationPoint2D(135.13, 210.66),
                new RegistrationPoint2D(12.78, 210.66)
            };

            MultiPointRegistrationResult res = MultiPointRegistrationSolver.Solve(
                design, measured, CompensationKind.Similarity);

            Assert.True(res.Success, res.Error);
            // 2-nokta sadece P1-P2 ile scale = 1.0049 (+0.49%) cikarirdi; 5-nokta LS <= 0.15%
            Assert.InRange(res.ScaleX, 0.998, 1.002);
            Assert.InRange(res.DeltaAngleDeg, -0.2, 0.2);
        }

        [Fact]
        public void GCodeTransformer_FullCircle_Has_Sub003mm_Chord_Accuracy()
        {
            var design = new List<RegistrationPoint2D>
            {
                new RegistrationPoint2D(0, 0),
                new RegistrationPoint2D(100, 0),
                new RegistrationPoint2D(100, 100),
                new RegistrationPoint2D(0, 100)
            };
            var res = MultiPointRegistrationSolver.Solve(design, design, CompensationKind.LinearAffine);
            Assert.True(res.Success);

            // r = 18.5 mm tam daire (merkez 50, 50)
            string gcode = "G90\nG0 X68.5 Y50\nG2 X68.5 Y50 I-18.5 J0\n";
            string outCode = GCodeCompensationTransformer.Apply(gcode, res, maxSegmentLengthMm: 5.0);

            var pts = new List<RegistrationPoint2D>();
            foreach (string line in outCode.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (!line.StartsWith("G01 ")) continue;
                double x = 0, y = 0;
                foreach (string tok in line.Split(' '))
                {
                    if (tok.StartsWith("X")) x = double.Parse(tok.Substring(1), CultureInfo.InvariantCulture);
                    if (tok.StartsWith("Y")) y = double.Parse(tok.Substring(1), CultureInfo.InvariantCulture);
                }
                pts.Add(new RegistrationPoint2D(x, y));
            }

            // 116 mm cevre / ~1.5 mm -> en az 70 segment, her nokta r=18.5 uzerinde
            Assert.True(pts.Count >= 70, "Expected fine circle linearization, got " + pts.Count);
            foreach (RegistrationPoint2D pt in pts)
            {
                double r = Math.Sqrt(Math.Pow(pt.X - 50.0, 2) + Math.Pow(pt.Y - 50.0, 2));
                Assert.InRange(r, 18.49, 18.51);
            }
            // Baslangic ve bitis tam kapanmali
            Assert.InRange(pts[pts.Count - 1].X, 68.49, 68.51);
            Assert.InRange(pts[pts.Count - 1].Y, 49.99, 50.01);
        }

        [Fact]
        public void IsDeviationSafeForAutoStart_Allows_Normal_And_Blocks_Excessive_Deviations()
        {
            var ok = new MultiPointRegistrationResult
            {
                Success = true,
                DeltaAngleDeg = 2.4,
                ScaleX = 1.008,
                ScaleY = 0.996,
                MaxResidualMm = 0.25
            };
            Assert.True(MultiPointRegistrationSolver.IsDeviationSafeForAutoStart(ok, out string rOk));
            Assert.Equal("", rOk);

            var badAngle = new MultiPointRegistrationResult
            {
                Success = true,
                DeltaAngleDeg = 22.0,
                ScaleX = 1.0,
                ScaleY = 1.0,
                MaxResidualMm = 0.1
            };
            Assert.False(MultiPointRegistrationSolver.IsDeviationSafeForAutoStart(badAngle, out string rAng));
            Assert.Contains("Açı", rAng);

            var badScale = new MultiPointRegistrationResult
            {
                Success = true,
                DeltaAngleDeg = 1.0,
                ScaleX = 1.08,
                ScaleY = 1.0,
                MaxResidualMm = 0.1
            };
            Assert.False(MultiPointRegistrationSolver.IsDeviationSafeForAutoStart(badScale, out string rScl));
            Assert.Contains("Ölçek", rScl);

            var badResidual = new MultiPointRegistrationResult
            {
                Success = true,
                DeltaAngleDeg = 1.0,
                ScaleX = 1.0,
                ScaleY = 1.0,
                MaxResidualMm = 3.5
            };
            Assert.False(MultiPointRegistrationSolver.IsDeviationSafeForAutoStart(badResidual, out string rRes));
            Assert.Contains("artık", rRes);
        }

        [Fact]
        public void TopBarBridge_And_CameraBridge_Handle_BasicMode_Messages()
        {
            var top = new GrblPlotter.WebUI.TopBarBridge();
            bool? changed = null;
            top.BasicModeChanged += (s, on) => { changed = on; top.BasicMode = on; };
            string reply = top.Handle("{\"type\":\"setBasicMode\",\"basic\":true}");
            Assert.Equal(true, changed);
            Assert.Contains("\"basicMode\":true", reply);

            var cam = new GrblPlotter.WebUI.CameraBridge { BasicMode = true };
            bool? exp = null;
            bool? autoSt = null;
            cam.SettingsExpandedRequested += (s, v) => exp = v;
            cam.AutoApplyAndStartRequested += (s, v) => autoSt = v;
            string r1 = cam.Handle("{\"type\":\"action\",\"name\":\"toggleSettings\",\"value\":true}");
            string r2 = cam.Handle("{\"type\":\"action\",\"name\":\"setAutoStart\",\"value\":false}");
            Assert.Equal(true, exp);
            Assert.Equal(false, autoSt);
            Assert.Contains("\"settingsExpanded\":true", r1);
            Assert.Contains("\"autoApplyAndStart\":false", r2);
        }

        [Fact]
        public void SchemaEditorBridge_Manages_And_Persists_Manual_Regmarks_And_Order()
        {
            string tempDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "grbl_rm_test_" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new SchemaStore(tempDir);
                var editor = new GrblPlotter.WebUI.SchemaEditorBridge(store)
                {
                    ReadCurrentGCode = () => "G90\nG0 X0 Y0\nG1 X100 Y100\n"
                };
                editor.BeginNew("Regmark Test");

                editor.Handle("{\"type\":\"regmark\",\"cmd\":\"addPoint\",\"x\":10,\"y\":10}");
                editor.Handle("{\"type\":\"regmark\",\"cmd\":\"addPoint\",\"x\":200,\"y\":10}");
                editor.Handle("{\"type\":\"regmark\",\"cmd\":\"addPoint\",\"x\":200,\"y\":150}");
                Assert.Equal(3, VisuGCode.fiducialsCenter.Count);
                Assert.True(editor.HasManualRegmarkEdits);
                Assert.Contains(ToolList.toolListArray, t => t != null && t.ToolType == "regmark");

                // Basit Mod: P3'u P1 yap
                editor.Handle("{\"type\":\"regmark\",\"cmd\":\"makeFirst\",\"index\":2}");
                Assert.Equal(200.0, ((XyPoint)VisuGCode.fiducialsCenter[0]).X, 2);
                Assert.Equal(150.0, ((XyPoint)VisuGCode.fiducialsCenter[0]).Y, 2);

                // Gelismis Mod: P2'yi (10,10) asagi tasi -> P3 olsun
                editor.Handle("{\"type\":\"regmark\",\"cmd\":\"moveDown\",\"index\":1}");
                Assert.Equal(200.0, ((XyPoint)VisuGCode.fiducialsCenter[1]).X, 2);
                Assert.Equal(10.0, ((XyPoint)VisuGCode.fiducialsCenter[1]).Y, 2);

                // P3'u (10,10) cikar
                editor.Handle("{\"type\":\"regmark\",\"cmd\":\"remove\",\"index\":2}");
                Assert.Equal(2, VisuGCode.fiducialsCenter.Count);

                // Kaydet ve yeniden yukle: sira korunmali
                JobSchema saved = editor.SaveToStore();
                Assert.Equal(2, saved.Regmarks.Count);
                Assert.Equal(150.0, saved.Regmarks[0].Y, 2);

                VisuGCode.fiducialsCenter.Clear();
                editor.BeginEdit(saved.Id);
                Assert.Equal(2, VisuGCode.fiducialsCenter.Count);
                Assert.Equal(200.0, ((XyPoint)VisuGCode.fiducialsCenter[0]).X, 2);
                Assert.Equal(150.0, ((XyPoint)VisuGCode.fiducialsCenter[0]).Y, 2);
            }
            finally
            {
                VisuGCode.fiducialsCenter.Clear();
                try { if (System.IO.Directory.Exists(tempDir)) System.IO.Directory.Delete(tempDir, true); } catch { }
            }
        }

        [Fact]
        public void UnDo_Supports_MultiStep_Undo_And_Redo()
        {
            UnDo.Clear();
            UnDo.SetCode("step0", "Rotate 1", null);
            UnDo.SetCode("step1", "Mirror X", null);
            UnDo.SetCode("step2", "Scale", null);

            Assert.True(UnDo.CanUndo);
            Assert.False(UnDo.CanRedo);

            Assert.True(UnDo.TryUndo("step3", out string r1, out _));
            Assert.Equal("step2", r1);
            Assert.True(UnDo.TryUndo(r1, out string r2, out _));
            Assert.Equal("step1", r2);
            Assert.True(UnDo.TryUndo(r2, out string r3, out _));
            Assert.Equal("step0", r3);
            Assert.False(UnDo.CanUndo);
            Assert.True(UnDo.CanRedo);

            Assert.True(UnDo.TryRedo(r3, out string f1, out _));
            Assert.Equal("step1", f1);
            Assert.True(UnDo.TryRedo(f1, out string f2, out _));
            Assert.Equal("step2", f2);
            Assert.True(UnDo.TryRedo(f2, out string f3, out _));
            Assert.Equal("step3", f3);
            Assert.False(UnDo.CanRedo);
            UnDo.Clear();
        }
    }
}
