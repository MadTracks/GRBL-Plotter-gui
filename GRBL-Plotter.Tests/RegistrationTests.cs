/*  Faz 1 Kamera Destekli 2-Nokta Konumlandirma (Vision Registration) Testleri:
 *    - Benzerlik (Similarity: oteleme + donme + olcek) ve Yerlesim (Placement) cozumu
 *    - Kamera-Bicak ofseti entegrasyonu
 *    - Guvenlik uyarilari (<30mm mesafe, >%5 olcek sapmasi, >90° ters yerlesim)
 *    - Extended Search spiral ofset uretimi ve +/-%25 boyut toleransi filtresi
 *    - Kapali dongu: VirtualSheetRenderer -> ShapeDetector -> RegistrationTransform
 */

using System;
using System.Collections.Generic;
using System.Drawing;
using Xunit;

namespace GrblPlotter.Tests
{
    public class RegistrationTests
    {
        [Fact]
        public void SimilarityMode_RecoversExactTranslationRotationScaleAndCameraOffset()
        {
            var p1 = new RegistrationPoint2D(10.0, 20.0);
            var p2 = new RegistrationPoint2D(210.0, 120.0);
            var cfg = new VirtualSheetConfig
            {
                SheetOffsetX = 4.5,
                SheetOffsetY = -2.25,
                SheetAngleDeg = 3.2,
                SheetScale = 1.015,
                CameraToToolOffsetX = 35.0,
                CameraToToolOffsetY = -12.0
            };

            RegistrationPoint2D sheet1 = VirtualSheetRenderer.MapDesignToVirtualSheet(p1, p1, cfg);
            RegistrationPoint2D sheet2 = VirtualSheetRenderer.MapDesignToVirtualSheet(p2, p1, cfg);

            // Kamera merkezinin gordugu konum = gercek nokta - kamera/bicak ofseti
            var meas1 = new RegistrationPoint2D(sheet1.X - cfg.CameraToToolOffsetX, sheet1.Y - cfg.CameraToToolOffsetY);
            var meas2 = new RegistrationPoint2D(sheet2.X - cfg.CameraToToolOffsetX, sheet2.Y - cfg.CameraToToolOffsetY);

            Registration2PointResult res = RegistrationTransform.Solve(new Registration2PointInput
            {
                DesignP1 = p1,
                DesignP2 = p2,
                MeasuredP1 = meas1,
                MeasuredP2 = meas2,
                CameraToToolOffsetX = cfg.CameraToToolOffsetX,
                CameraToToolOffsetY = cfg.CameraToToolOffsetY,
                Mode = RegistrationMode.Similarity
            });

            Assert.True(res.Success, res.Error);
            Assert.Empty(res.Warnings);
            Assert.InRange(Math.Abs(res.OffsetX - 4.5), 0, 1e-6);
            Assert.InRange(Math.Abs(res.OffsetY - (-2.25)), 0, 1e-6);
            Assert.InRange(Math.Abs(res.DeltaAngleDeg - 3.2), 0, 1e-6);
            Assert.InRange(Math.Abs(res.ScaleFactor - 1.015), 0, 1e-6);

            // Donusturulen P1 ve P2 sanal tabladaki gercek noktalarla birebir eslesmeli
            RegistrationPoint2D t1 = res.TransformPoint(p1.X, p1.Y);
            RegistrationPoint2D t2 = res.TransformPoint(p2.X, p2.Y);
            Assert.InRange(Math.Abs(t1.X - sheet1.X), 0, 1e-6);
            Assert.InRange(Math.Abs(t1.Y - sheet1.Y), 0, 1e-6);
            Assert.InRange(Math.Abs(t2.X - sheet2.X), 0, 1e-6);
            Assert.InRange(Math.Abs(t2.Y - sheet2.Y), 0, 1e-6);
        }

        [Fact]
        public void PlacementMode_KeepsScaleAtOne_WhileRecoveringRotationAndOffset()
        {
            var res = RegistrationTransform.Solve(new Registration2PointInput
            {
                DesignP1 = new RegistrationPoint2D(0, 0),
                DesignP2 = new RegistrationPoint2D(100, 0),
                MeasuredP1 = new RegistrationPoint2D(5, -3),
                MeasuredP2 = new RegistrationPoint2D(5 + 102 * Math.Cos(0.1), -3 + 102 * Math.Sin(0.1)),
                Mode = RegistrationMode.Placement
            });

            Assert.True(res.Success);
            Assert.Equal(1.0, res.ScaleFactor, 6);
            Assert.Equal(0.0, res.ScalePercentDelta, 6);
            Assert.InRange(Math.Abs(res.DeltaAngleDeg - (0.1 * 180.0 / Math.PI)), 0, 1e-5);
        }

        [Fact]
        public void SafetyWarnings_TriggerForShortBaseline_LargeScale_AndFlippedOrientation()
        {
            var res = RegistrationTransform.Solve(new Registration2PointInput
            {
                DesignP1 = new RegistrationPoint2D(0, 0),
                DesignP2 = new RegistrationPoint2D(20, 0), // < 30 mm -> uyari
                MeasuredP1 = new RegistrationPoint2D(0, 0),
                MeasuredP2 = new RegistrationPoint2D(-25, 0), // 180 deg + %25 olcek -> iki uyari daha
                Mode = RegistrationMode.Similarity
            });

            Assert.True(res.Success);
            Assert.Equal(3, res.Warnings.Count);
        }

        [Fact]
        public void ExtendedSearchAndSizeTolerance_WorkAsExpected()
        {
            List<RegistrationPoint2D> spiral = RegistrationTransform.GenerateExtendedSearchOffsets(12.0, maxRings: 2);
            Assert.Equal(25, spiral.Count); // (2*2+1)^2
            Assert.Equal(0.0, spiral[0].X);
            Assert.Equal(0.0, spiral[0].Y);

            Assert.True(RegistrationTransform.IsWithinSizeTolerance(60.0, 60.0, 0.25));
            Assert.True(RegistrationTransform.IsWithinSizeTolerance(60.0, 45.0, 0.25));
            Assert.True(RegistrationTransform.IsWithinSizeTolerance(60.0, 75.0, 0.25));
            Assert.False(RegistrationTransform.IsWithinSizeTolerance(60.0, 44.0, 0.25));
            Assert.False(RegistrationTransform.IsWithinSizeTolerance(60.0, 76.0, 0.25));
        }

        [Fact]
        public void ClosedLoop_VirtualSheet_ShapeDetector_RegistrationTransform_RecoversSubMillimeterAccuracy()
        {
            var p1 = new RegistrationPoint2D(20, 20);
            var p2 = new RegistrationPoint2D(220, 140);
            var marks = new List<RegistrationPoint2D> { p1, p2 };
            var cfg = new VirtualSheetConfig
            {
                Enabled = true,
                SheetOffsetX = 3.5,
                SheetOffsetY = -2.0,
                SheetAngleDeg = 2.8,
                SheetScale = 1.012,
                MarkDiameterMm = 6.0,
                CameraToToolOffsetX = 18.0,
                CameraToToolOffsetY = -7.5
            };

            const double pxPerMm = 10.0;
            const int w = 640, h = 480;

            // 1. Kamera P1 - offset konumuna gider ve sentetik kare ceker
            double cam1X = p1.X - cfg.CameraToToolOffsetX;
            double cam1Y = p1.Y - cfg.CameraToToolOffsetY;
            RegistrationPoint2D meas1;
            double firstDiamPx;
            using (Bitmap f1 = VirtualSheetRenderer.RenderFrame(w, h, cam1X, cam1Y, pxPerMm, marks, cfg))
            {
                var found1 = ShapeDetector.Detect(f1, new ShapeDetectorRequest
                {
                    RedMin = 0, RedMax = 90, GreenMin = 0, GreenMax = 90, BlueMin = 0, BlueMax = 90,
                    FillOutsideRange = true, MinSize = 20, MaxSize = 140,
                    MinAcceptableDistortion = 0.8f, RelativeDistortionLimit = 0.08f,
                    DetectCircle = true, DetectRectangle = false
                });
                Assert.Single(found1);
                firstDiamPx = found1[0].Radius * 2.0;
                meas1 = new RegistrationPoint2D(
                    cam1X + (found1[0].Center.X - w / 2.0) / pxPerMm,
                    cam1Y - (found1[0].Center.Y - h / 2.0) / pxPerMm);
            }

            // 2. Kamera P2 - offset konumuna gider ve +/-%25 boyut filtresiyle 2. isareti yakalar
            double cam2X = p2.X - cfg.CameraToToolOffsetX;
            double cam2Y = p2.Y - cfg.CameraToToolOffsetY;
            RegistrationPoint2D meas2;
            using (Bitmap f2 = VirtualSheetRenderer.RenderFrame(w, h, cam2X, cam2Y, pxPerMm, marks, cfg))
            {
                var found2 = ShapeDetector.Detect(f2, new ShapeDetectorRequest
                {
                    RedMin = 0, RedMax = 90, GreenMin = 0, GreenMax = 90, BlueMin = 0, BlueMax = 90,
                    FillOutsideRange = true, MinSize = 20, MaxSize = 140,
                    MinAcceptableDistortion = 0.8f, RelativeDistortionLimit = 0.08f,
                    DetectCircle = true, DetectRectangle = false
                });
                Assert.Single(found2);
                Assert.True(RegistrationTransform.IsWithinSizeTolerance(firstDiamPx, found2[0].Radius * 2.0, 0.25));
                meas2 = new RegistrationPoint2D(
                    cam2X + (found2[0].Center.X - w / 2.0) / pxPerMm,
                    cam2Y - (found2[0].Center.Y - h / 2.0) / pxPerMm);
            }

            Registration2PointResult solved = RegistrationTransform.Solve(new Registration2PointInput
            {
                DesignP1 = p1,
                DesignP2 = p2,
                MeasuredP1 = meas1,
                MeasuredP2 = meas2,
                CameraToToolOffsetX = cfg.CameraToToolOffsetX,
                CameraToToolOffsetY = cfg.CameraToToolOffsetY,
                Mode = RegistrationMode.Similarity
            });

            Assert.True(solved.Success);
            Assert.InRange(Math.Abs(solved.OffsetX - 3.5), 0, 0.15);
            Assert.InRange(Math.Abs(solved.OffsetY - (-2.0)), 0, 0.15);
            Assert.InRange(Math.Abs(solved.DeltaAngleDeg - 2.8), 0, 0.1);
            Assert.InRange(Math.Abs(solved.ScaleFactor - 1.012), 0, 0.002);
        }
    }
}
