/*  Kamera Destekli 2-Nokta Vision Registration, Extended Search,
 *  Kamera-Bicak Ofset Sihirbazi ve Sanal Baski Tablasi (Simulasyon).
 *
 *  Saf matematik GrblPlotter.Core\RegistrationTransform.cs icindedir.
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

        private RegistrationMode visionRegMode = RegistrationMode.Similarity;
        private readonly VirtualSheetConfig virtualSheetConfig = new VirtualSheetConfig();
        private Registration2PointResult lastVisionResult;

        // 2 adimli Kamera-Bicak Ofset ogretme durumu
        private int offsetTeachStage = 0; // 0: bosta, 1: bicak noktasi kaydedildi
        private XyPoint offsetTeachToolPos;

        // 2-Nokta otomatik hizalama durum makinesi
        private Timer visionAlignTimer;
        private int visionAlignState = 0; // 0: bosta, 10: P1 git, 11: P1 bekle/ara, 20: P2 git, 21: P2 bekle/ara
        private bool visionAlignRunning = false;
        private string visionAlignStatus = "";
        private RegistrationPoint2D visionDesignP1, visionDesignP2;
        private RegistrationPoint2D visionMeasuredP1, visionMeasuredP2;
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

        private void WireVisionRegistrationEvents()
        {
            if (cameraBridge == null) return;

            cameraBridge.RegModeRequested += (s, modeStr) =>
            {
                visionRegMode = string.Equals(modeStr, "placement", StringComparison.OrdinalIgnoreCase)
                    ? RegistrationMode.Placement
                    : RegistrationMode.Similarity;
                Properties.Settings.Default.cameraScaleOnRotate = (visionRegMode == RegistrationMode.Similarity);
                try { Properties.Settings.Default.Save(); } catch { }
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

            cameraBridge.AutoMarksRequested += (s, e) =>
            {
                AutoPopulateDesignMarksFromDrawing();
                PushCameraPanelState(lastReportedFps);
            };

            cameraBridge.ClearMarksRequested += (s, e) =>
            {
                VisuGCode.fiducialsCenter.Clear();
                ListFiducials();
                lastVisionResult = null;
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

            cameraBridge.RegMode = visionRegMode == RegistrationMode.Placement ? "placement" : "similarity";
            cameraBridge.ToolOffsetX = Properties.Settings.Default.cameraToolOffsetX;
            cameraBridge.ToolOffsetY = Properties.Settings.Default.cameraToolOffsetY;
            cameraBridge.OffsetTeachStage = offsetTeachStage;
            cameraBridge.DesignMarkCount = VisuGCode.fiducialsCenter.Count;

            if (VisuGCode.fiducialsCenter.Count >= 2)
            {
                XyPoint p1 = (XyPoint)VisuGCode.fiducialsCenter[0];
                XyPoint p2 = (XyPoint)VisuGCode.fiducialsCenter[1];
                cameraBridge.DesignMarksText = string.Format(CultureInfo.InvariantCulture,
                    "P1({0:0.#}, {1:0.#}) → P2({2:0.#}, {3:0.#})", p1.X, p1.Y, p2.X, p2.Y);
            }
            else if (VisuGCode.fiducialsCenter.Count == 1)
            {
                XyPoint p1 = (XyPoint)VisuGCode.fiducialsCenter[0];
                cameraBridge.DesignMarksText = string.Format(CultureInfo.InvariantCulture,
                    "Yalnızca 1 işaret: P1({0:0.#}, {1:0.#})", p1.X, p1.Y);
            }
            else
            {
                cameraBridge.DesignMarksText = "İşaret yok — 'Zıt Köşelerden 2 İşaret Ekle' kullanın";
            }

            cameraBridge.AlignRunning = visionAlignRunning;
            cameraBridge.AlignStatus = visionAlignStatus ?? "";
            cameraBridge.HasAlignResult = lastVisionResult != null && lastVisionResult.Success;
            if (cameraBridge.HasAlignResult)
            {
                cameraBridge.ResultOffsetX = lastVisionResult.OffsetX;
                cameraBridge.ResultOffsetY = lastVisionResult.OffsetY;
                cameraBridge.ResultAngleDeg = lastVisionResult.DeltaAngleDeg;
                cameraBridge.ResultScalePct = lastVisionResult.ScalePercentDelta;
                cameraBridge.ResultWarnings = new List<string>(lastVisionResult.Warnings);
            }
            else
            {
                cameraBridge.ResultWarnings = new List<string>();
            }

            cameraBridge.VirtualSheetEnabled = virtualSheetConfig.Enabled;
            cameraBridge.VirtualOffsetX = virtualSheetConfig.SheetOffsetX;
            cameraBridge.VirtualOffsetY = virtualSheetConfig.SheetOffsetY;
            cameraBridge.VirtualAngleDeg = virtualSheetConfig.SheetAngleDeg;
            cameraBridge.VirtualScale = virtualSheetConfig.SheetScale;
        }

        private void AutoPopulateDesignMarksFromDrawing()
        {
            Dimensions dim = VisuGCode.xyzSize;
            double x1 = dim.dimx > 1 ? dim.minx : 10.0;
            double y1 = dim.dimy > 1 ? dim.miny : 10.0;
            double x2 = dim.dimx > 1 ? dim.maxx : 160.0;
            double y2 = dim.dimy > 1 ? dim.maxy : 110.0;

            VisuGCode.fiducialsCenter.Clear();
            VisuGCode.fiducialsCenter.Add(new XyPoint(Math.Round(x1, 2), Math.Round(y1, 2)));
            VisuGCode.fiducialsCenter.Add(new XyPoint(Math.Round(x2, 2), Math.Round(y2, 2)));
            ListFiducials();
            lastVisionResult = null;

            visionAlignStatus = string.Format(CultureInfo.InvariantCulture,
                "Zıt köşelere 2 referans işareti eklendi: P1({0:0.#}, {1:0.#}) & P2({2:0.#}, {3:0.#})",
                x1, y1, x2, y2);
        }

        private void ApplyVirtualSheetConfig(VirtualSheetConfig cfg)
        {
            if (cfg == null) return;
            virtualSheetConfig.Enabled = cfg.Enabled;
            virtualSheetConfig.SheetOffsetX = cfg.SheetOffsetX;
            virtualSheetConfig.SheetOffsetY = cfg.SheetOffsetY;
            virtualSheetConfig.SheetAngleDeg = cfg.SheetAngleDeg;
            virtualSheetConfig.SheetScale = cfg.SheetScale;
            virtualSheetConfig.CameraToToolOffsetX = Properties.Settings.Default.cameraToolOffsetX;
            virtualSheetConfig.CameraToToolOffsetY = Properties.Settings.Default.cameraToolOffsetY;

            if (virtualSheetConfig.Enabled)
            {
                if (VisuGCode.fiducialsCenter.Count < 2)
                    AutoPopulateDesignMarksFromDrawing();

                // Sanal tabla: acik zemin uzerinde 6 mm siyah daire icin ideal filtre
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
                visionAlignStatus = "Sanal baskı tablası aktif — fiziksel kamera olmadan simülatörde test edebilirsiniz.";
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
            Bitmap clone = (Bitmap)frame.Clone();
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

            Bitmap display = showFilteredOn ? clone : (Bitmap)frame.Clone();
            shapeFound = false;
            lastShapeRadiusPx = 0;

            double bestDist = double.MaxValue;
            DetectedShape best = null;
            float cx = frame.Width / 2f;
            float cy = frame.Height / 2f;

            foreach (DetectedShape sh in shapes)
            {
                if (sh.Kind != DetectedShapeKind.Circle) continue;
                double diamPx = sh.Radius * 2.0;

                // 2. isaret araniyorsa +/- %25 dinamik boyut toleransi uygula
                if (visionAlignRunning && visionAlignState >= 20 && visionFirstMarkDiameterPx > 0)
                {
                    if (!RegistrationTransform.IsWithinSizeTolerance(visionFirstMarkDiameterPx, diamPx, 0.25))
                        continue;
                }

                double d = Math.Sqrt(Math.Pow(sh.Center.X - cx, 2) + Math.Pow(sh.Center.Y - cy, 2));
                if (d < bestDist)
                {
                    bestDist = d;
                    best = sh;
                }
            }

            if (best != null)
            {
                shapeFound = true;
                shapeCenterInPx = new AForge.Point(best.Center.X, best.Center.Y);
                lastShapeRadiusPx = best.Radius;

                using (Graphics g = Graphics.FromImage(display))
                using (var pen = new Pen(Color.LimeGreen, 3f))
                {
                    g.DrawEllipse(pen, best.Center.X - best.Radius * 1.15f, best.Center.Y - best.Radius * 1.15f,
                        best.Radius * 2.3f, best.Radius * 2.3f);
                    g.DrawLine(pen, best.Center.X - 8, best.Center.Y, best.Center.X + 8, best.Center.Y);
                    g.DrawLine(pen, best.Center.X, best.Center.Y - 8, best.Center.X, best.Center.Y + 8);
                }
            }

            if (display != clone) clone.Dispose();
            ShowFrame(display);
        }

        private void Start2PointVisionAlign()
        {
            if (VisuGCode.fiducialsCenter.Count < 2)
                AutoPopulateDesignMarksFromDrawing();

            if (VisuGCode.fiducialsCenter.Count < 2)
            {
                visionAlignStatus = "En az 2 tasarım referans işareti gereklidir.";
                PushCameraPanelState(lastReportedFps);
                return;
            }

            XyPoint dp1 = (XyPoint)VisuGCode.fiducialsCenter[0];
            XyPoint dp2 = (XyPoint)VisuGCode.fiducialsCenter[1];
            visionDesignP1 = new RegistrationPoint2D(dp1.X, dp1.Y);
            visionDesignP2 = new RegistrationPoint2D(dp2.X, dp2.Y);
            lastVisionResult = null;
            visionFirstMarkDiameterPx = 0;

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
            visionDetectTicks = 0;
            cBShapeDetection.Checked = true;
            shapeDetectionOn = true;
            visionAlignStatus = "1/2: 1. referans işaretine gidiliyor…";

            if (visionAlignTimer == null)
            {
                visionAlignTimer = new Timer { Interval = 250 };
                visionAlignTimer.Tick += (s, a) => Tick2PointVisionAlign();
            }
            visionAlignTimer.Start();
            PushCameraPanelState(lastReportedFps);
        }

        private void RunOfflineVirtualSheetSolve()
        {
            var marks = new List<RegistrationPoint2D> { visionDesignP1, visionDesignP2 };
            virtualSheetConfig.CameraToToolOffsetX = Properties.Settings.Default.cameraToolOffsetX;
            virtualSheetConfig.CameraToToolOffsetY = Properties.Settings.Default.cameraToolOffsetY;

            RegistrationPoint2D s1 = VirtualSheetRenderer.MapDesignToVirtualSheet(visionDesignP1, visionDesignP1, virtualSheetConfig);
            RegistrationPoint2D s2 = VirtualSheetRenderer.MapDesignToVirtualSheet(visionDesignP2, visionDesignP1, virtualSheetConfig);

            var m1 = new RegistrationPoint2D(s1.X - virtualSheetConfig.CameraToToolOffsetX, s1.Y - virtualSheetConfig.CameraToToolOffsetY);
            var m2 = new RegistrationPoint2D(s2.X - virtualSheetConfig.CameraToToolOffsetX, s2.Y - virtualSheetConfig.CameraToToolOffsetY);

            lastVisionResult = RegistrationTransform.Solve(new Registration2PointInput
            {
                DesignP1 = visionDesignP1,
                DesignP2 = visionDesignP2,
                MeasuredP1 = m1,
                MeasuredP2 = m2,
                CameraToToolOffsetX = virtualSheetConfig.CameraToToolOffsetX,
                CameraToToolOffsetY = virtualSheetConfig.CameraToToolOffsetY,
                Mode = visionRegMode
            });

            visionAlignStatus = lastVisionResult.Success
                ? "Sanal tabladan 2 nokta çözüldü — 'Hizalamayı Uygula' ile G-code'a işleyebilirsiniz."
                : ("Çözüm hatası: " + lastVisionResult.Error);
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

        private void Tick2PointVisionAlign()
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

            switch (visionAlignState)
            {
                case 10: // P1 + spiral ofsetine git
                case 20: // P2 + spiral ofsetine git
                    {
                        bool isFirst = (visionAlignState == 10);
                        RegistrationPoint2D targetDesign = isFirst ? visionDesignP1 : visionDesignP2;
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
                            "{0}/2: İşaret aranıyor (adım {1}/{2}) → X:{3:0.#} Y:{4:0.#}",
                            isFirst ? 1 : 2, visionSpiralIndex + 1, visionSpiralOffsets.Count, goX, goY);
                        visionAlignState = isFirst ? 11 : 21;
                        PushCameraPanelState(lastReportedFps);
                        break;
                    }

                case 11: // P1 bekle ve algila
                case 21: // P2 bekle ve algila
                    {
                        bool isFirst = (visionAlignState == 11);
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
                                visionStallTicks = 0; // Makine aktif hareket ediyor -> zaman asimini sifirla
                            else
                                visionStallTicks++;

                            if (visionWaitTicks % 4 == 0)
                            {
                                visionAlignStatus = string.Format(CultureInfo.InvariantCulture,
                                    "{0}/2: Hedefe gidiliyor… (kalan: {1:0.#} mm)",
                                    isFirst ? 1 : 2, remDist);
                                PushCameraPanelState(lastReportedFps);
                            }

                            // 20 sn boyunca hic hareket etmeden takili kalirsa veya toplam 5 dk asilirsa durdur
                            if (visionStallTicks > 80 || visionWaitTicks > 1200)
                                Stop2PointVisionAlign("Makine hedef konuma ulaşamadı (hareket durdu / zaman aşımı).");
                            break;
                        }

                        // En az 2 kare bekle ki goruntu otursun
                        if (++visionDetectTicks < 2) break;

                        if (shapeFound)
                        {
                            double diamPx = 2.0 * lastShapeRadiusPx;
                            if (!isFirst && visionFirstMarkDiameterPx > 0 &&
                                !RegistrationTransform.IsWithinSizeTolerance(visionFirstMarkDiameterPx, diamPx, 0.25))
                            {
                                // +/- %25 disinda -> sahte tespit, spiral aramaya devam
                            }
                            else
                            {
                                double pxPerMm = virtualSheetConfig.Enabled
                                    ? VirtualSheetPxPerMm
                                    : (GetActualScaling() > 0.05 ? GetActualScaling() : 10.0);
                                double dxMm = (shapeCenterInPx.X - pictureBoxVideo.Width / 2.0) / pxPerMm;
                                double dyMm = -(shapeCenterInPx.Y - pictureBoxVideo.Height / 2.0) / pxPerMm;
                                var measured = new RegistrationPoint2D(Grbl.posWork.X + dxMm, Grbl.posWork.Y + dyMm);

                                if (isFirst)
                                {
                                    visionMeasuredP1 = measured;
                                    visionFirstMarkDiameterPx = diamPx;
                                    visionSpiralIndex = 0;
                                    visionAlignState = 20;
                                    visionAlignStatus = string.Format(CultureInfo.InvariantCulture,
                                        "1/2 İşaret bulundu (X:{0:0.00} Y:{1:0.00}, Ø{2:0.0}px). 2. işarete geçiliyor…",
                                        measured.X, measured.Y, diamPx);
                                    PushCameraPanelState(lastReportedFps);
                                    break;
                                }
                                else
                                {
                                    visionMeasuredP2 = measured;
                                    Finish2PointVisionSolve();
                                    break;
                                }
                            }
                        }

                        if (visionDetectTicks >= 6) // ~1.5 sn kadrajda bulunamadi -> Extended Search sonraki spiral adimi
                        {
                            visionSpiralIndex++;
                            if (visionSpiralIndex >= visionSpiralOffsets.Count)
                            {
                                Stop2PointVisionAlign(string.Format(CultureInfo.InvariantCulture,
                                    "{0}. referans işareti Extended Search alanında bulunamadı.", isFirst ? 1 : 2));
                                break;
                            }
                            visionAlignState = isFirst ? 10 : 20;
                        }
                        break;
                    }
            }
        }

        private void Finish2PointVisionSolve()
        {
            visionAlignRunning = false;
            visionAlignState = 0;
            visionAlignTimer?.Stop();

            lastVisionResult = RegistrationTransform.Solve(new Registration2PointInput
            {
                DesignP1 = visionDesignP1,
                DesignP2 = visionDesignP2,
                MeasuredP1 = visionMeasuredP1,
                MeasuredP2 = visionMeasuredP2,
                CameraToToolOffsetX = Properties.Settings.Default.cameraToolOffsetX,
                CameraToToolOffsetY = Properties.Settings.Default.cameraToolOffsetY,
                Mode = visionRegMode
            });

            if (lastVisionResult.Success)
            {
                visionAlignStatus = string.Format(CultureInfo.InvariantCulture,
                    "Hazır! ΔX:{0:+0.00;-0.00} ΔY:{1:+0.00;-0.00} mm · Açı:{2:+0.00;-0.00}° · Ölçek:{3:+0.00;-0.00}%",
                    lastVisionResult.OffsetX, lastVisionResult.OffsetY,
                    lastVisionResult.DeltaAngleDeg, lastVisionResult.ScalePercentDelta);
            }
            else
            {
                visionAlignStatus = "Çözüm başarısız: " + lastVisionResult.Error;
            }
            PushCameraPanelState(lastReportedFps);
        }

        private void ApplyLastVisionRegistration()
        {
            if (lastVisionResult == null || !lastVisionResult.Success)
            {
                visionAlignStatus = "Önce 2-Nokta Hizalama çalıştırın.";
                PushCameraPanelState(lastReportedFps);
                return;
            }

            // 1) Makine bagliysa P1 otelemesini calisma koordinatina (G10 L20 P0) uygula
            if (Grbl.isConnected)
            {
                double newWcoX = Grbl.posWork.X - lastVisionResult.OffsetX;
                double newWcoY = Grbl.posWork.Y - lastVisionResult.OffsetY;
                OnRaiseXYEvent(new XYEventArgs(0, 1, new XyPoint(newWcoX, newWcoY), "G10 L20 P0"));
            }

            // 2) G-code'u P1 etrafinda dondur ve (Similarity kipindeyse) tekduze olcekle
            // Not: MainFormGetCodeTransform "a" komutu VisuGCode.TransformGCodeRotate(angle, scale, pivot, false) cagirir.
            var pivot = new XyPoint(lastVisionResult.PivotDesign.X, lastVisionResult.PivotDesign.Y);
            OnRaiseXYEvent(new XYEventArgs(-lastVisionResult.DeltaAngleDeg, lastVisionResult.ScaleFactor, pivot, "a"));

            visionAlignStatus = "✓ Hizalama G-code'a uygulandı! 2D kanvasta dönme ve ölçeklemeyi görebilirsiniz.";
            PushCameraPanelState(lastReportedFps);
        }
    }
}
