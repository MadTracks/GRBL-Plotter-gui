/*  Kamera Destekli N-Nokta Vision Registration (Faz 1 + Faz 2),
 *  5 Kompanzasyon Kipi, Coklu Isaret Geometrisi (Circle/Donut/Cross/Edge),
 *  Extended Search, Kamera-Bicak Ofset Sihirbazi ve Sanal Baski Tablasi.
 *
 *  Saf matematik GrblPlotter.Core\RegistrationTransform.cs ve RegistrationPhase2.cs icindedir.
 *  Bu partial sinif ControlCameraForm ile makine/video koprusunu kurar.
 */

using GrblPlotter.Helper;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace GrblPlotter
{
    public partial class ControlCameraForm : Form
    {
        private const double VirtualSheetPxPerMm = 10.0;

        /// <summary>
        /// Faz 2: G-code'a tam kompanzasyon (LinearAffine, FullCompensation, RegisterCurve,
        /// Break Long Lines, Arc Linearization) uygulamak icin MainForm tarafindan dinlenir.
        /// </summary>
        public event EventHandler<Tuple<MultiPointRegistrationResult, double>> MultiPointCompensationApplyRequested;

        private CompensationKind visionCompKind = CompensationKind.Similarity;
        private RegMarkGeometry visionMarkGeometry = RegMarkGeometry.Circle;
        private double visionMaxSegmentMm = 5.0;
        private readonly VirtualSheetConfig virtualSheetConfig = new VirtualSheetConfig();
        private MultiPointRegistrationResult lastMultiResult;

        // 2 adimli Kamera-Bicak Ofset ogretme durumu
        private int offsetTeachStage = 0; // 0: bosta, 1: bicak noktasi kaydedildi
        private XyPoint offsetTeachToolPos;

        // N-Nokta otomatik hizalama durum makinesi
        private Timer visionAlignTimer;
        private int visionAlignState = 0; // 0: bosta, 10: mevcut isarete git, 11: bekle/algila
        private bool visionAlignRunning = false;
        private string visionAlignStatus = "";
        private readonly List<RegistrationPoint2D> visionDesignMarks = new List<RegistrationPoint2D>();
        private readonly List<RegistrationPoint2D> visionMeasuredMarks = new List<RegistrationPoint2D>();
        private int visionMarkIndex = 0;
        private double visionFirstMarkDiameterPx = 0;
        private List<RegistrationPoint2D> visionSpiralOffsets = new List<RegistrationPoint2D>();
        private int visionSpiralIndex = 0;
        private int visionWaitTicks = 0;
        private int visionStallTicks = 0;
        private int visionDetectTicks = 0;
        private double visionTargetGoX = 0;
        private double visionTargetGoY = 0;
        private double visionLastPollX = 0;
        private double visionLastPollY = 0;

        /// <summary>
        /// Adaptive Registration (Run ekrani) icin harici olarak 2-kose veya tam hizalamayi baslatir.
        /// </summary>
        public void TriggerAdaptiveAlignment(int markCount)
        {
            if (markCount >= 2 && VisuGCode.fiducialsCenter.Count != markCount)
                AutoPopulateDesignMarksFromDrawing(markCount);
            Start2PointVisionAlign();
        }

        private void WireVisionRegistrationEvents()
        {
            if (cameraBridge == null) return;

            cameraBridge.RegModeRequested += (s, modeStr) =>
            {
                visionCompKind = ParseCompensationKind(modeStr);
                Properties.Settings.Default.cameraScaleOnRotate = (visionCompKind != CompensationKind.Placement);
                try { Properties.Settings.Default.Save(); } catch { }
                if (visionCompKind == CompensationKind.FullCompensation && VisuGCode.fiducialsCenter.Count < 4)
                    AutoPopulateDesignMarksFromDrawing(4);
                else if (visionCompKind == CompensationKind.LinearAffine && VisuGCode.fiducialsCenter.Count < 3)
                    AutoPopulateDesignMarksFromDrawing(4);
                PushCameraPanelState(lastReportedFps);
            };

            cameraBridge.MarkGeometryRequested += (s, geomStr) =>
            {
                visionMarkGeometry = ParseRegMarkGeometry(geomStr);
                virtualSheetConfig.MarkGeometry = visionMarkGeometry;
                visionAlignStatus = "İşaret geometrisi değiştirildi: " + FormatGeometryLabel(visionMarkGeometry);
                PushCameraPanelState(lastReportedFps);
            };

            cameraBridge.MaxSegmentRequested += (s, segMm) =>
            {
                visionMaxSegmentMm = Math.Max(0.0, Math.Min(100.0, segMm));
                PushCameraPanelState(lastReportedFps);
            };

            cameraBridge.ToolOffsetRequested += (s, xy) =>
            {
                Properties.Settings.Default.cameraToolOffsetX = xy.Item1;
                Properties.Settings.Default.cameraToolOffsetY = xy.Item2;
                virtualSheetConfig.CameraToToolOffsetX = xy.Item1;
                virtualSheetConfig.CameraToToolOffsetY = xy.Item2;
                try { Properties.Settings.Default.Save(); } catch { }
                visionAlignStatus = string.Format(CultureInfo.InvariantCulture,
                    "Kamera–Bıçak ofseti kaydedildi: ΔX={0:0.##} mm, ΔY={1:0.##} mm", xy.Item1, xy.Item2);
                PushCameraPanelState(lastReportedFps);
            };

            cameraBridge.TeachOffsetToolRequested += (s, e) =>
            {
                if (!Grbl.isConnected)
                {
                    visionAlignStatus = "Ofset öğretmek için önce makineye bağlanın.";
                    PushCameraPanelState(lastReportedFps);
                    return;
                }
                offsetTeachToolPos = new XyPoint(Grbl.posWork.X, Grbl.posWork.Y);
                offsetTeachStage = 1;
                visionAlignStatus = string.Format(CultureInfo.InvariantCulture,
                    "1/2 Bıçak konumu alındı (X:{0:0.00} Y:{1:0.00}). Şimdi kamerayı tam bu noktanın üstüne getirip '2. Kamera Merkezini Kaydet' deyin.",
                    offsetTeachToolPos.X, offsetTeachToolPos.Y);
                PushCameraPanelState(lastReportedFps);
            };

            cameraBridge.TeachOffsetCameraRequested += (s, e) =>
            {
                if (offsetTeachStage != 1 || !Grbl.isConnected)
                {
                    visionAlignStatus = "Önce '1. Bıçak Noktasını Kaydet' adımını tamamlayın.";
                    PushCameraPanelState(lastReportedFps);
                    return;
                }
                double offX = Math.Round(offsetTeachToolPos.X - Grbl.posWork.X, 2);
                double offY = Math.Round(offsetTeachToolPos.Y - Grbl.posWork.Y, 2);
                Properties.Settings.Default.cameraToolOffsetX = offX;
                Properties.Settings.Default.cameraToolOffsetY = offY;
                virtualSheetConfig.CameraToToolOffsetX = offX;
                virtualSheetConfig.CameraToToolOffsetY = offY;
                try { Properties.Settings.Default.Save(); } catch { }
                offsetTeachStage = 0;
                visionAlignStatus = string.Format(CultureInfo.InvariantCulture,
                    "Kamera–Bıçak ofseti öğretildi: ΔX={0:0.##} mm, ΔY={1:0.##} mm", offX, offY);
                PushCameraPanelState(lastReportedFps);
            };

            cameraBridge.AutoMarksCountRequested += (s, count) =>
            {
                AutoPopulateDesignMarksFromDrawing(count);
                PushCameraPanelState(lastReportedFps);
            };

            cameraBridge.ClearMarksRequested += (s, e) =>
            {
                VisuGCode.fiducialsCenter.Clear();
                ListFiducials();
                lastMultiResult = null;
                visionAlignStatus = "Referans işaret listesi temizlendi.";
                PushCameraPanelState(lastReportedFps);
            };

            cameraBridge.VirtualSheetRequested += (s, cfg) =>
            {
                ApplyVirtualSheetConfig(cfg);
                PushCameraPanelState(lastReportedFps);
            };

            cameraBridge.Start2PointAlignRequested += (s, e) => Start2PointVisionAlign();
            cameraBridge.Stop2PointAlignRequested += (s, e) => Stop2PointVisionAlign("Hizalama kullanıcı tarafından durduruldu.");
            cameraBridge.ApplyRegistrationRequested += (s, e) => ApplyLastVisionRegistration();
        }

        private void PushVisionRegistrationState()
        {
            if (cameraBridge == null) return;

            cameraBridge.RegMode = FormatCompensationKind(visionCompKind);
            cameraBridge.MarkGeometry = FormatRegMarkGeometry(visionMarkGeometry);
            cameraBridge.MaxSegmentMm = visionMaxSegmentMm;
            cameraBridge.ToolOffsetX = Properties.Settings.Default.cameraToolOffsetX;
            cameraBridge.ToolOffsetY = Properties.Settings.Default.cameraToolOffsetY;
            cameraBridge.OffsetTeachStage = offsetTeachStage;
            cameraBridge.DesignMarkCount = VisuGCode.fiducialsCenter.Count;

            if (VisuGCode.fiducialsCenter.Count >= 2)
            {
                XyPoint p1 = (XyPoint)VisuGCode.fiducialsCenter[0];
                XyPoint pLast = (XyPoint)VisuGCode.fiducialsCenter[VisuGCode.fiducialsCenter.Count - 1];
                cameraBridge.DesignMarksText = string.Format(CultureInfo.InvariantCulture,
                    "{0} işaret · P1({1:0.#}, {2:0.#}) … P{0}({3:0.#}, {4:0.#})",
                    VisuGCode.fiducialsCenter.Count, p1.X, p1.Y, pLast.X, pLast.Y);
            }
            else if (VisuGCode.fiducialsCenter.Count == 1)
            {
                XyPoint p1 = (XyPoint)VisuGCode.fiducialsCenter[0];
                cameraBridge.DesignMarksText = string.Format(CultureInfo.InvariantCulture,
                    "Yalnızca 1 işaret: P1({0:0.#}, {1:0.#})", p1.X, p1.Y);
            }
            else
            {
                cameraBridge.DesignMarksText = "İşaret yok — 2 Köşe, 4 Köşe veya 6 Nokta seçin";
            }

            cameraBridge.AlignRunning = visionAlignRunning;
            cameraBridge.AlignStatus = visionAlignStatus ?? "";
            cameraBridge.HasAlignResult = lastMultiResult != null && lastMultiResult.Success;
            if (cameraBridge.HasAlignResult)
            {
                cameraBridge.ResultOffsetX = lastMultiResult.OffsetX;
                cameraBridge.ResultOffsetY = lastMultiResult.OffsetY;
                cameraBridge.ResultAngleDeg = lastMultiResult.DeltaAngleDeg;
                cameraBridge.ResultScalePct = ((lastMultiResult.ScaleX + lastMultiResult.ScaleY) * 0.5 - 1.0) * 100.0;
                cameraBridge.ResultScaleXPct = (lastMultiResult.ScaleX - 1.0) * 100.0;
                cameraBridge.ResultScaleYPct = (lastMultiResult.ScaleY - 1.0) * 100.0;
                cameraBridge.ResultShearDeg = lastMultiResult.ShearDeg;
                cameraBridge.ResultTriangleCount = lastMultiResult.Triangles != null ? lastMultiResult.Triangles.Count : 0;
                cameraBridge.ResultMaxResidualMm = lastMultiResult.MaxResidualMm;
                cameraBridge.ResultWarnings = new List<string>(lastMultiResult.Warnings);
            }
            else
            {
                cameraBridge.ResultWarnings = new List<string>();
                cameraBridge.ResultTriangleCount = 0;
                cameraBridge.ResultMaxResidualMm = 0;
            }

            cameraBridge.VirtualSheetEnabled = virtualSheetConfig.Enabled;
            cameraBridge.VirtualOffsetX = virtualSheetConfig.SheetOffsetX;
            cameraBridge.VirtualOffsetY = virtualSheetConfig.SheetOffsetY;
            cameraBridge.VirtualAngleDeg = virtualSheetConfig.SheetAngleDeg;
            cameraBridge.VirtualScale = virtualSheetConfig.SheetScale;
            cameraBridge.VirtualScaleY = virtualSheetConfig.SheetScaleY;
            cameraBridge.VirtualShearDeg = virtualSheetConfig.SheetShearDeg;
            cameraBridge.VirtualCornerBowMm = virtualSheetConfig.CornerBowMm;
        }

        private void AutoPopulateDesignMarksFromDrawing(int count = 2)
        {
            Dimensions dim = VisuGCode.xyzSize;
            double x1 = dim.dimx > 1 ? dim.minx : 10.0;
            double y1 = dim.dimy > 1 ? dim.miny : 10.0;
            double x2 = dim.dimx > 1 ? dim.maxx : 160.0;
            double y2 = dim.dimy > 1 ? dim.maxy : 110.0;
            double xm = Math.Round((x1 + x2) * 0.5, 2);

            VisuGCode.fiducialsCenter.Clear();
            if (count >= 6)
            {
                // 3x2 izgara (Delaunay FullCompensation icin ideal)
                VisuGCode.fiducialsCenter.Add(new XyPoint(Math.Round(x1, 2), Math.Round(y1, 2)));
                VisuGCode.fiducialsCenter.Add(new XyPoint(xm, Math.Round(y1, 2)));
                VisuGCode.fiducialsCenter.Add(new XyPoint(Math.Round(x2, 2), Math.Round(y1, 2)));
                VisuGCode.fiducialsCenter.Add(new XyPoint(Math.Round(x2, 2), Math.Round(y2, 2)));
                VisuGCode.fiducialsCenter.Add(new XyPoint(xm, Math.Round(y2, 2)));
                VisuGCode.fiducialsCenter.Add(new XyPoint(Math.Round(x1, 2), Math.Round(y2, 2)));
            }
            else if (count >= 4)
            {
                // 4 kose (LinearAffine veya 4-nokta FullCompensation icin)
                VisuGCode.fiducialsCenter.Add(new XyPoint(Math.Round(x1, 2), Math.Round(y1, 2)));
                VisuGCode.fiducialsCenter.Add(new XyPoint(Math.Round(x2, 2), Math.Round(y1, 2)));
                VisuGCode.fiducialsCenter.Add(new XyPoint(Math.Round(x2, 2), Math.Round(y2, 2)));
                VisuGCode.fiducialsCenter.Add(new XyPoint(Math.Round(x1, 2), Math.Round(y2, 2)));
            }
            else
            {
                // 2 zit kose
                VisuGCode.fiducialsCenter.Add(new XyPoint(Math.Round(x1, 2), Math.Round(y1, 2)));
                VisuGCode.fiducialsCenter.Add(new XyPoint(Math.Round(x2, 2), Math.Round(y2, 2)));
            }

            ListFiducials();
            lastMultiResult = null;

            visionAlignStatus = string.Format(CultureInfo.InvariantCulture,
                "{0} referans işareti oluşturuldu ({1:0.#},{2:0.#}) – ({3:0.#},{4:0.#})",
                VisuGCode.fiducialsCenter.Count, x1, y1, x2, y2);
        }

        private void ApplyVirtualSheetConfig(VirtualSheetConfig cfg)
        {
            if (cfg == null) return;
            virtualSheetConfig.Enabled = cfg.Enabled;
            virtualSheetConfig.SheetOffsetX = cfg.SheetOffsetX;
            virtualSheetConfig.SheetOffsetY = cfg.SheetOffsetY;
            virtualSheetConfig.SheetAngleDeg = cfg.SheetAngleDeg;
            virtualSheetConfig.SheetScale = cfg.SheetScale;
            virtualSheetConfig.SheetScaleY = cfg.SheetScaleY;
            virtualSheetConfig.SheetShearDeg = cfg.SheetShearDeg;
            virtualSheetConfig.CornerBowMm = cfg.CornerBowMm;
            virtualSheetConfig.MarkGeometry = visionMarkGeometry;
            virtualSheetConfig.CameraToToolOffsetX = Properties.Settings.Default.cameraToolOffsetX;
            virtualSheetConfig.CameraToToolOffsetY = Properties.Settings.Default.cameraToolOffsetY;

            if (virtualSheetConfig.Enabled)
            {
                // Sanal tabla kafa-ustu (XY) kamera gibi calisir; Sabit Kamera seciliyse XY'ye al ki nisangah tam merkezde olsun
                if (CameraMount == CameraMounting.Fix)
                    OnPanelMountRequested(this, (int)CameraMounting.MoveXY);

                if (VisuGCode.fiducialsCenter.Count < 2)
                    AutoPopulateDesignMarksFromDrawing(visionCompKind == CompensationKind.FullCompensation ? 4 : 2);

                Properties.Settings.Default.camFilterRed1 = 0;
                Properties.Settings.Default.camFilterRed2 = 90;
                Properties.Settings.Default.camFilterGreen1 = 0;
                Properties.Settings.Default.camFilterGreen2 = 90;
                Properties.Settings.Default.camFilterBlue1 = 0;
                Properties.Settings.Default.camFilterBlue2 = 90;
                Properties.Settings.Default.camFilterOutside = true;
                Properties.Settings.Default.camShapeCircle = true;
                Properties.Settings.Default.camShapeRect = false;
                Properties.Settings.Default.camShapeSizeMin = 3m;
                Properties.Settings.Default.camShapeSizeMax = 12m;

                useFreezFrame = true;
                simulateCameraToolStripMenuItem.Checked = true;
                cBShapeDetection.Checked = true;
                shapeDetectionOn = true;
                timerFreezFrame.Start();
                visionAlignStatus = "Sanal baskı tablası aktif — fiziksel kamera olmadan tüm Faz 2 modlarını test edebilirsiniz.";
            }
            else
            {
                visionAlignStatus = "Sanal baskı tablası kapatıldı.";
            }
        }

        /// <summary>
        /// TimerFreezFrame_Tick icinden cagrilir. Sanal tabla aciksa o anki makine
        /// konumuna gore sentetik kamera karesi uretir ve true doner.
        /// </summary>
        private bool TryRenderVirtualSheetFrame()
        {
            if (!virtualSheetConfig.Enabled) return false;

            var marks = new List<RegistrationPoint2D>();
            foreach (XyPoint pt in VisuGCode.fiducialsCenter)
                marks.Add(new RegistrationPoint2D(pt.X, pt.Y));

            virtualSheetConfig.MarkGeometry = visionMarkGeometry;
            virtualSheetConfig.CameraToToolOffsetX = Properties.Settings.Default.cameraToolOffsetX;
            virtualSheetConfig.CameraToToolOffsetY = Properties.Settings.Default.cameraToolOffsetY;

            using (Bitmap frame = VirtualSheetRenderer.RenderFrame(
                640, 480,
                Grbl.posWork.X, Grbl.posWork.Y,
                VirtualSheetPxPerMm,
                marks,
                virtualSheetConfig))
            {
                if (shapeDetectionOn || fiducialDetection || visionAlignRunning)
                    ProcessVirtualSheetDetection(frame);
                else
                    ShowFrame((Bitmap)frame.Clone());
            }
            return true;
        }

        private void ProcessVirtualSheetDetection(Bitmap frame)
        {
            Bitmap display = (Bitmap)frame.Clone();
            shapeFound = false;
            lastShapeRadiusPx = 0;

            float foundX = 0, foundY = 0, foundRadius = 0;
            bool detected = false;

            if (visionMarkGeometry == RegMarkGeometry.Circle)
            {
                using (Bitmap clone = (Bitmap)frame.Clone())
                {
                    IReadOnlyList<DetectedShape> shapes = ShapeDetector.Detect(clone, new ShapeDetectorRequest
                    {
                        RedMin = 0, RedMax = 90,
                        GreenMin = 0, GreenMax = 90,
                        BlueMin = 0, BlueMax = 90,
                        FillOutsideRange = true,
                        MinSize = 20,
                        MaxSize = 140,
                        MinAcceptableDistortion = 0.8f,
                        RelativeDistortionLimit = 0.08f,
                        DetectCircle = true,
                        DetectRectangle = false
                    });

                    if (showFilteredOn)
                    {
                        display.Dispose();
                        display = (Bitmap)clone.Clone();
                    }

                    double bestDist = double.MaxValue;
                    float cx = frame.Width / 2f;
                    float cy = frame.Height / 2f;
                    foreach (DetectedShape sh in shapes)
                    {
                        if (sh.Kind != DetectedShapeKind.Circle) continue;
                        double diamPx = sh.Radius * 2.0;
                        if (visionAlignRunning && visionMarkIndex > 0 && visionFirstMarkDiameterPx > 0 &&
                            !RegistrationTransform.IsWithinSizeTolerance(visionFirstMarkDiameterPx, diamPx, 0.25))
                            continue;

                        double d = Math.Sqrt(Math.Pow(sh.Center.X - cx, 2) + Math.Pow(sh.Center.Y - cy, 2));
                        if (d < bestDist)
                        {
                            bestDist = d;
                            foundX = sh.Center.X;
                            foundY = sh.Center.Y;
                            foundRadius = sh.Radius;
                            detected = true;
                        }
                    }
                }
            }
            else
            {
                MarkDetectionResult md = MarkDetector.Detect(frame, visionMarkGeometry, darkThreshold: 110, minSizePx: 18, maxSizePx: 180);
                if (md != null && md.Found)
                {
                    bool sizeOk = true;
                    if (visionMarkGeometry != RegMarkGeometry.Edge &&
                        visionAlignRunning && visionMarkIndex > 0 && visionFirstMarkDiameterPx > 0)
                    {
                        sizeOk = RegistrationTransform.IsWithinSizeTolerance(visionFirstMarkDiameterPx, md.DiameterPx, 0.25);
                    }
                    if (sizeOk)
                    {
                        foundX = md.CenterPx.X;
                        foundY = md.CenterPx.Y;
                        foundRadius = md.DiameterPx * 0.5f;
                        detected = true;
                    }
                }
            }

            if (detected)
            {
                shapeFound = true;
                shapeCenterInPx = new AForge.Point(foundX, foundY);
                lastShapeRadiusPx = foundRadius;

                using (Graphics g = Graphics.FromImage(display))
                using (var pen = new Pen(Color.LimeGreen, 3f))
                {
                    float r = Math.Max(14f, foundRadius * 1.15f);
                    if (visionMarkGeometry == RegMarkGeometry.Edge)
                    {
                        g.DrawRectangle(pen, foundX - r, foundY - r, r * 2f, r * 2f);
                    }
                    else
                    {
                        g.DrawEllipse(pen, foundX - r, foundY - r, r * 2f, r * 2f);
                    }
                    g.DrawLine(pen, foundX - 10, foundY, foundX + 10, foundY);
                    g.DrawLine(pen, foundX, foundY - 10, foundX, foundY + 10);
                }
            }

            ShowFrame(display);
        }

        private void Start2PointVisionAlign()
        {
            int minRequired = visionCompKind == CompensationKind.FullCompensation ? 4
                            : visionCompKind == CompensationKind.LinearAffine ? 3
                            : 2;

            if (VisuGCode.fiducialsCenter.Count < minRequired)
                AutoPopulateDesignMarksFromDrawing(minRequired >= 4 ? 4 : (minRequired == 3 ? 4 : 2));

            if (VisuGCode.fiducialsCenter.Count < 2)
            {
                visionAlignStatus = "En az 2 tasarım referans işareti gereklidir.";
                PushCameraPanelState(lastReportedFps);
                return;
            }

            visionDesignMarks.Clear();
            visionMeasuredMarks.Clear();
            foreach (XyPoint pt in VisuGCode.fiducialsCenter)
                visionDesignMarks.Add(new RegistrationPoint2D(pt.X, pt.Y));

            lastMultiResult = null;
            visionFirstMarkDiameterPx = 0;
            visionMarkIndex = 0;

            // Makine bagli degil ama Sanal Tabla aciksa hizli sanal cozum sun
            if (!Grbl.isConnected)
            {
                if (virtualSheetConfig.Enabled)
                {
                    RunOfflineVirtualSheetSolve();
                }
                else
                {
                    visionAlignStatus = "Makine bağlı değil. Simülatöre bağlanın veya 'Sanal Tabla' kipini açın.";
                    PushCameraPanelState(lastReportedFps);
                }
                return;
            }

            visionSpiralOffsets = RegistrationTransform.GenerateExtendedSearchOffsets(stepMm: 12.0, maxRings: 2);
            visionSpiralIndex = 0;
            visionAlignRunning = true;
            visionAlignState = 10;
            visionWaitTicks = 0;
            visionStallTicks = 0;
            visionDetectTicks = 0;
            cBShapeDetection.Checked = true;
            shapeDetectionOn = true;
            visionAlignStatus = string.Format(CultureInfo.InvariantCulture,
                "1/{0}: 1. referans işaretine gidiliyor…", visionDesignMarks.Count);

            if (visionAlignTimer == null)
            {
                visionAlignTimer = new Timer { Interval = 250 };
                visionAlignTimer.Tick += (s, a) => TickMultiPointVisionAlign();
            }
            visionAlignTimer.Start();
            PushCameraPanelState(lastReportedFps);
        }

        private void RunOfflineVirtualSheetSolve()
        {
            virtualSheetConfig.CameraToToolOffsetX = Properties.Settings.Default.cameraToolOffsetX;
            virtualSheetConfig.CameraToToolOffsetY = Properties.Settings.Default.cameraToolOffsetY;
            virtualSheetConfig.MarkGeometry = visionMarkGeometry;

            RegistrationPoint2D pivot = visionDesignMarks[0];
            var measured = new List<RegistrationPoint2D>(visionDesignMarks.Count);
            for (int i = 0; i < visionDesignMarks.Count; i++)
            {
                RegistrationPoint2D sp = VirtualSheetRenderer.MapDesignToVirtualSheet(visionDesignMarks[i], pivot, virtualSheetConfig);
                measured.Add(new RegistrationPoint2D(
                    sp.X - virtualSheetConfig.CameraToToolOffsetX,
                    sp.Y - virtualSheetConfig.CameraToToolOffsetY));
            }

            lastMultiResult = MultiPointRegistrationSolver.Solve(
                visionDesignMarks,
                measured,
                visionCompKind,
                virtualSheetConfig.CameraToToolOffsetX,
                virtualSheetConfig.CameraToToolOffsetY);

            visionAlignStatus = lastMultiResult.Success
                ? string.Format(CultureInfo.InvariantCulture,
                    "Sanal tabladan {0} nokta çözüldü ({1}) — 'Hizalamayı Uygula' ile G-code'a işleyebilirsiniz.",
                    visionDesignMarks.Count, FormatCompensationLabel(visionCompKind))
                : ("Çözüm hatası: " + lastMultiResult.Error);
            PushCameraPanelState(lastReportedFps);
        }

        private void Stop2PointVisionAlign(string reason)
        {
            visionAlignRunning = false;
            visionAlignState = 0;
            visionAlignTimer?.Stop();
            visionAlignStatus = reason ?? "";
            PushCameraPanelState(lastReportedFps);
        }

        private void TickMultiPointVisionAlign()
        {
            if (!visionAlignRunning)
            {
                visionAlignTimer?.Stop();
                return;
            }
            if (!Grbl.isConnected)
            {
                Stop2PointVisionAlign("Makine bağlantısı kesildi — hizalama durduruldu.");
                return;
            }

            double camOffX = Properties.Settings.Default.cameraToolOffsetX;
            double camOffY = Properties.Settings.Default.cameraToolOffsetY;
            int total = visionDesignMarks.Count;

            switch (visionAlignState)
            {
                case 10: // Siradaki isaret + spiral ofsetine git
                    {
                        RegistrationPoint2D targetDesign = visionDesignMarks[visionMarkIndex];
                        RegistrationPoint2D sp = visionSpiralOffsets[Math.Min(visionSpiralIndex, visionSpiralOffsets.Count - 1)];

                        double goX = targetDesign.X - camOffX + sp.X;
                        double goY = targetDesign.Y - camOffY + sp.Y;

                        visionTargetGoX = goX;
                        visionTargetGoY = goY;
                        visionLastPollX = Grbl.posWork.X;
                        visionLastPollY = Grbl.posWork.Y;

                        shapeFound = false;
                        visionWaitTicks = 0;
                        visionStallTicks = 0;
                        visionDetectTicks = 0;
                        OnRaiseXYEvent(new XYEventArgs(0, 1, new XyPoint(goX, goY), "G90 G0"));

                        visionAlignStatus = string.Format(CultureInfo.InvariantCulture,
                            "{0}/{1}: İşaret aranıyor (adım {2}/{3}) → X:{4:0.#} Y:{5:0.#}",
                            visionMarkIndex + 1, total, visionSpiralIndex + 1, visionSpiralOffsets.Count, goX, goY);
                        visionAlignState = 11;
                        PushCameraPanelState(lastReportedFps);
                        break;
                    }

                case 11: // Hedefe varisi bekle ve algila
                    {
                        double remX = visionTargetGoX - Grbl.posWork.X;
                        double remY = visionTargetGoY - Grbl.posWork.Y;
                        double remDist = Math.Sqrt(remX * remX + remY * remY);
                        double movedSinceLast = Math.Sqrt(
                            Math.Pow(Grbl.posWork.X - visionLastPollX, 2) +
                            Math.Pow(Grbl.posWork.Y - visionLastPollY, 2));
                        visionLastPollX = Grbl.posWork.X;
                        visionLastPollY = Grbl.posWork.Y;

                        bool arrived = (Grbl.Status == GrblState.idle && remDist <= 0.6);
                        if (!arrived)
                        {
                            visionWaitTicks++;
                            if (movedSinceLast > 0.05)
                                visionStallTicks = 0;
                            else
                                visionStallTicks++;

                            if (visionWaitTicks % 4 == 0)
                            {
                                visionAlignStatus = string.Format(CultureInfo.InvariantCulture,
                                    "{0}/{1}: Hedefe gidiliyor… (kalan: {2:0.#} mm)",
                                    visionMarkIndex + 1, total, remDist);
                                PushCameraPanelState(lastReportedFps);
                            }

                            if (visionStallTicks > 80 || visionWaitTicks > 1200)
                                Stop2PointVisionAlign("Makine hedef konuma ulaşamadı (hareket durdu / zaman aşımı).");
                            break;
                        }

                        if (++visionDetectTicks < 2) break;

                        if (shapeFound)
                        {
                            double diamPx = 2.0 * lastShapeRadiusPx;
                            bool sizeOk = (visionMarkGeometry == RegMarkGeometry.Edge) ||
                                          (visionMarkIndex == 0) ||
                                          (visionFirstMarkDiameterPx <= 0) ||
                                          RegistrationTransform.IsWithinSizeTolerance(visionFirstMarkDiameterPx, diamPx, 0.25);

                            if (sizeOk)
                            {
                                double pxPerMm = virtualSheetConfig.Enabled
                                    ? VirtualSheetPxPerMm
                                    : (GetActualScaling() > 0.05 ? GetActualScaling() : 10.0);
                                double dxMm = (shapeCenterInPx.X - pictureBoxVideo.Width / 2.0) / pxPerMm;
                                double dyMm = -(shapeCenterInPx.Y - pictureBoxVideo.Height / 2.0) / pxPerMm;
                                var measured = new RegistrationPoint2D(Grbl.posWork.X + dxMm, Grbl.posWork.Y + dyMm);

                                if (visionMarkIndex == 0)
                                    visionFirstMarkDiameterPx = diamPx;

                                visionMeasuredMarks.Add(measured);
                                visionMarkIndex++;
                                visionSpiralIndex = 0;

                                if (visionMarkIndex >= total)
                                {
                                    FinishMultiPointVisionSolve();
                                }
                                else
                                {
                                    visionAlignState = 10;
                                    visionAlignStatus = string.Format(CultureInfo.InvariantCulture,
                                        "{0}/{1} İşaret bulundu (X:{2:0.00} Y:{3:0.00}). Sonraki işarete geçiliyor…",
                                        visionMarkIndex, total, measured.X, measured.Y);
                                    PushCameraPanelState(lastReportedFps);
                                }
                                break;
                            }
                        }

                        if (visionDetectTicks >= 6)
                        {
                            visionSpiralIndex++;
                            if (visionSpiralIndex >= visionSpiralOffsets.Count)
                            {
                                Stop2PointVisionAlign(string.Format(CultureInfo.InvariantCulture,
                                    "{0}. referans işareti Extended Search alanında bulunamadı.", visionMarkIndex + 1));
                                break;
                            }
                            visionAlignState = 10;
                        }
                        break;
                    }
            }
        }

        private void FinishMultiPointVisionSolve()
        {
            visionAlignRunning = false;
            visionAlignState = 0;
            visionAlignTimer?.Stop();

            lastMultiResult = MultiPointRegistrationSolver.Solve(
                visionDesignMarks,
                visionMeasuredMarks,
                visionCompKind,
                Properties.Settings.Default.cameraToolOffsetX,
                Properties.Settings.Default.cameraToolOffsetY);

            if (lastMultiResult.Success)
            {
                string triPart = lastMultiResult.Triangles != null && lastMultiResult.Triangles.Count > 0
                    ? string.Format(CultureInfo.InvariantCulture, " · {0} üçgen", lastMultiResult.Triangles.Count)
                    : "";
                visionAlignStatus = string.Format(CultureInfo.InvariantCulture,
                    "Hazır ({0})! ΔX:{1:+0.00;-0.00} ΔY:{2:+0.00;-0.00} · Açı:{3:+0.00;-0.00}° · Sx:{4:+0.00;-0.00}% Sy:{5:+0.00;-0.00}%{6}",
                    FormatCompensationLabel(visionCompKind),
                    lastMultiResult.OffsetX, lastMultiResult.OffsetY,
                    lastMultiResult.DeltaAngleDeg,
                    (lastMultiResult.ScaleX - 1.0) * 100.0,
                    (lastMultiResult.ScaleY - 1.0) * 100.0,
                    triPart);
            }
            else
            {
                visionAlignStatus = "Çözüm başarısız: " + lastMultiResult.Error;
            }
            PushCameraPanelState(lastReportedFps);
        }

        private void ApplyLastVisionRegistration()
        {
            if (lastMultiResult == null || !lastMultiResult.Success)
            {
                visionAlignStatus = "Önce otomatik hizalama çalıştırın.";
                PushCameraPanelState(lastReportedFps);
                return;
            }

            EventHandler<Tuple<MultiPointRegistrationResult, double>> handler = MultiPointCompensationApplyRequested;
            if (handler != null)
            {
                handler(this, Tuple.Create(lastMultiResult, visionMaxSegmentMm));
                visionAlignStatus = string.Format(CultureInfo.InvariantCulture,
                    "✓ {0} G-code'a uygulandı! 2D kanvasta güncel yolu görebilirsiniz.",
                    FormatCompensationLabel(lastMultiResult.Kind));
            }
            else
            {
                // Yedek yol (eski 2-nokta donusum olayi)
                var pivot = visionDesignMarks.Count > 0
                    ? new XyPoint(visionDesignMarks[0].X, visionDesignMarks[0].Y)
                    : new XyPoint(0, 0);
                double avgScale = (lastMultiResult.ScaleX + lastMultiResult.ScaleY) * 0.5;
                OnRaiseXYEvent(new XYEventArgs(-lastMultiResult.DeltaAngleDeg, avgScale, pivot, "a"));
                visionAlignStatus = "✓ Hizalama G-code'a uygulandı!";
            }
            PushCameraPanelState(lastReportedFps);
        }

        private static CompensationKind ParseCompensationKind(string s)
        {
            switch ((s ?? "").ToLowerInvariant())
            {
                case "placement": return CompensationKind.Placement;
                case "linear_affine": return CompensationKind.LinearAffine;
                case "full_compensation": return CompensationKind.FullCompensation;
                case "register_curve": return CompensationKind.RegisterCurve;
                default: return CompensationKind.Similarity;
            }
        }

        private static string FormatCompensationKind(CompensationKind k)
        {
            switch (k)
            {
                case CompensationKind.Placement: return "placement";
                case CompensationKind.LinearAffine: return "linear_affine";
                case CompensationKind.FullCompensation: return "full_compensation";
                case CompensationKind.RegisterCurve: return "register_curve";
                default: return "similarity";
            }
        }

        private static string FormatCompensationLabel(CompensationKind k)
        {
            switch (k)
            {
                case CompensationKind.Placement: return "Placement (Katı)";
                case CompensationKind.LinearAffine: return "Linear Affine (X/Y + Shear)";
                case CompensationKind.FullCompensation: return "Full Compensation (Delaunay)";
                case CompensationKind.RegisterCurve: return "Register Curve (Figür Bazlı)";
                default: return "Similarity (Tekdüze)";
            }
        }

        private static RegMarkGeometry ParseRegMarkGeometry(string s)
        {
            switch ((s ?? "").ToLowerInvariant())
            {
                case "donut": return RegMarkGeometry.Donut;
                case "cross": return RegMarkGeometry.Cross;
                case "edge": return RegMarkGeometry.Edge;
                default: return RegMarkGeometry.Circle;
            }
        }

        private static string FormatRegMarkGeometry(RegMarkGeometry g)
        {
            switch (g)
            {
                case RegMarkGeometry.Donut: return "donut";
                case RegMarkGeometry.Cross: return "cross";
                case RegMarkGeometry.Edge: return "edge";
                default: return "circle";
            }
        }

        private static string FormatGeometryLabel(RegMarkGeometry g)
        {
            switch (g)
            {
                case RegMarkGeometry.Donut: return "Halka (Donut)";
                case RegMarkGeometry.Cross: return "Artı (Cross)";
                case RegMarkGeometry.Edge: return "Tabaka Kenarı / Köşe (Edge)";
                default: return "Daire (Circle)";
            }
        }
    }
}
