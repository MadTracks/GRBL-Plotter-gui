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

        /// <summary>
        /// Basit Mod: Tum noktalar bulunduktan sonra sapma guvenli esikteyse G-code uygulandiktan
        /// hemen sonra kesimi otomatik baslatmak icin MainForm tarafindan dinlenir.
        /// </summary>
        public event EventHandler AutoStartMachineRequested;

        /// <summary>Surekli jog iptali (0x85) gibi gercek-zamanli GRBL baytlari icin MainForm dinler.</summary>
        public event EventHandler<byte> RealtimeByteRequested;

        /// <summary>Regmark listesi degistiginde 2D kanvasin P1 rozetini aninda yeniden cizmesi icin MainForm dinler.</summary>
        public event EventHandler DesignMarksChanged;

        /// <summary>Kamera ekranindan vakumu acip kapatmak icin MainForm dinler.</summary>
        public event EventHandler ToggleVacuumRequested;
        public Func<bool> ReadVacuumActive { get; set; }

        private bool basicModeActive = false;
        private bool basicSettingsExpanded = false;
        private bool autoApplyAndStart = true;
        private bool visionSpiralSearchEnabled = false;
        private string lastNotifiedMarksSig = "";

        private static CompensationKind lastSelectedCompKind = CompensationKind.FullCompensation;
        private CompensationKind visionCompKind = lastSelectedCompKind;
        private RegMarkGeometry visionMarkGeometry = RegMarkGeometry.Circle;
        private double visionExpectedMarkDiameterMm = 6.0;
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
        private readonly List<double> visionSampleDx = new List<double>();
        private readonly List<double> visionSampleDy = new List<double>();
        private readonly List<double> visionSampleDiamPx = new List<double>();
        private int visionRecenterCount = 0;
        private bool visionStartFromCurrent = false;
        private RegistrationPoint2D visionStartAnchor;
        private int visionLastSampledFrameSeq = -1;
        private int visionSavedFrameCounterMax = 1;
        private int visionMinWaitTicks = 0;
        private bool visionEdgePending = false;
        private double visionEdgePendingDx = 0;
        private double visionEdgePendingDy = 0;
        private GrblPlotter.WebUI.JogWatchdog cameraJogWatchdog;

        /// <summary>
        /// Adaptive Registration (Run ekrani) icin harici olarak 2-kose veya tam hizalamayi baslatir.
        /// </summary>
        public void TriggerAdaptiveAlignment(int markCount)
        {
            if (markCount >= 2 && VisuGCode.fiducialsCenter.Count != markCount)
                AutoPopulateDesignMarksFromDrawing(markCount);
            Start2PointVisionAlign();
        }

        /// <summary>
        /// Basit Mod / Gelismis Mod durumunu kamera penceresine aktarir.
        /// Basit Modda sag ayar menusu varsayilan olarak kapali acilir ve oto-baslatma etkindir.
        /// </summary>
        public void SetBasicMode(bool basic)
        {
            basicModeActive = basic;
            if (basic)
            {
                basicSettingsExpanded = false;
                autoApplyAndStart = true;
            }
            PushCameraPanelState(lastReportedFps);
        }

        /// <summary>
        /// Basit Modda sema secildiginde kamera ekranini hizli P1 akisina hazirlar:
        /// sekil tanimayi varsayilan acik tutar ve regmark/kose isaretlerini yukler.
        /// </summary>
        public void PrepareForBasicCameraAlign()
        {
            cBShapeDetection.Checked = true;
            shapeDetectionOn = true;
            if (VisuGCode.fiducialsCenter.Count == 0)
            {
                int found = HasRegmarkToolInList() ? AutoDetectCircleRegMarksFromDrawing() : 0;
                if (found < 2)
                    AutoPopulateDesignMarksFromDrawing(visionCompKind == CompensationKind.FullCompensation ? 4 : 2);
            }
            PushCameraPanelState(lastReportedFps);
        }

        /// <summary>
        /// "Ayni Isi Bastan Calistir" denildiginde onceki tabakanin tum hizalama sonuclarini
        /// ve olculen noktalarini sifirlayip kamerayi yeni P1 hizalamasina hazirlar.
        /// </summary>
        public void ResetAlignmentForNewSheet()
        {
            visionAlignTimer?.Stop();
            visionAlignRunning = false;
            visionAlignState = 0;
            visionStartFromCurrent = false;
            visionRecenterCount = 0;
            visionEdgePending = false;
            visionMarkIndex = 0;
            visionFirstMarkDiameterPx = 0;
            visionSampleDx.Clear();
            visionSampleDy.Clear();
            visionSampleDiamPx.Clear();
            visionMeasuredMarks.Clear();
            lastMultiResult = null;
            cBShapeDetection.Checked = true;
            shapeDetectionOn = true;
            visionAlignStatus = "Yeni tabaka için önceki hizalama temizlendi — P1 üzerine gidip '📍 P1 Başlat' deyin.";
            pictureBoxVideo.Invalidate();
            PushCameraPanelState(lastReportedFps);
        }

        private void WireVisionRegistrationEvents()
        {
            if (cameraBridge == null) return;

            cameraBridge.RegModeRequested += (s, modeStr) =>
            {
                visionCompKind = ParseCompensationKind(modeStr);
                lastSelectedCompKind = visionCompKind;
                Properties.Settings.Default.cameraScaleOnRotate = (visionCompKind != CompensationKind.Placement);
                try { Properties.Settings.Default.Save(); } catch { }
                if (visionCompKind == CompensationKind.FullCompensation && VisuGCode.fiducialsCenter.Count < 4)
                    AutoPopulateDesignMarksFromDrawing(4);
                else if (visionCompKind == CompensationKind.LinearAffine && VisuGCode.fiducialsCenter.Count < 3)
                    AutoPopulateDesignMarksFromDrawing(4);

                // Halihazirda tum noktalar olculduyse yeniden taramaya gerek kalmadan yeni kiple aninda coz
                if (!visionAlignRunning && visionMeasuredMarks.Count >= 2 && visionMeasuredMarks.Count == visionDesignMarks.Count)
                {
                    SolveFromMeasuredMarks();
                    return;
                }
                PushCameraPanelState(lastReportedFps);
            };

            cameraBridge.MarkGeometryRequested += (s, geomStr) =>
            {
                visionMarkGeometry = ParseRegMarkGeometry(geomStr);
                virtualSheetConfig.MarkGeometry = visionMarkGeometry;
                visionAlignStatus = "İşaret geometrisi değiştirildi: " + FormatGeometryLabel(visionMarkGeometry);
                PushCameraPanelState(lastReportedFps);
            };

            cameraBridge.MarkDiameterRequested += (s, diamMm) =>
            {
                visionExpectedMarkDiameterMm = Math.Max(0.0, Math.Min(100.0, diamMm));
                visionAlignStatus = visionExpectedMarkDiameterMm > 0
                    ? string.Format(CultureInfo.InvariantCulture, "Regmark arama çapı: {0:0.#} mm (±%40)", visionExpectedMarkDiameterMm)
                    : "Regmark çap filtresi kapalı (genel boyut aralığı).";
                PushCameraPanelState(lastReportedFps);
            };

            cameraBridge.CameraJogRequested += (s, dxy) =>
            {
                if (!Grbl.isConnected)
                {
                    visionAlignStatus = "Jog için önce makineye bağlanın.";
                    PushCameraPanelState(lastReportedFps);
                    return;
                }
                double stepDist = Math.Sqrt(dxy.Item1 * dxy.Item1 + dxy.Item2 * dxy.Item2);
                int jogFeed = stepDist >= 25.0 ? 7500 : (stepDist >= 8.0 ? 4800 : 2400);
                string jogCmd = string.Format(CultureInfo.InvariantCulture,
                    "$J=G91 X{0:0.###} Y{1:0.###} F{2}", dxy.Item1, dxy.Item2, jogFeed);
                OnRaiseXYEvent(new XYEventArgs(0, 1, new XyPoint(dxy.Item1, dxy.Item2), jogCmd));
                PushCameraPanelState(lastReportedFps);
            };

            cameraJogWatchdog?.Dispose();
            cameraJogWatchdog = new GrblPlotter.WebUI.JogWatchdog(
                cancelJogCallback: () =>
                {
                    if (!Grbl.isConnected) return;
                    if (IsHandleCreated && InvokeRequired)
                    {
                        try { BeginInvoke((Action)(() => { if (Grbl.isConnected) RealtimeByteRequested?.Invoke(this, 0x85); })); }
                        catch { }
                    }
                    else
                    {
                        RealtimeByteRequested?.Invoke(this, 0x85);
                    }
                },
                watchdogTimeoutMs: 260);

            cameraBridge.CameraJogHoldRequested += (s, vxyb) =>
            {
                if (!Grbl.isConnected || (visionAlignRunning && visionAlignState != 12)) return;
                double vx = vxyb.Item1, vy = vxyb.Item2;
                double mag = Math.Sqrt(vx * vx + vy * vy);
                if (mag < 0.08)
                {
                    cameraJogWatchdog?.Disarm(sendCancel: true);
                    return;
                }
                // 50 ms JS tikine birebir (1:1) eslenmis dilim: tampon tasmasi (overshoot) ve dur-kalk (stutter) onlenir.
                double baseFeed = Math.Max(2400.0, (double)Properties.Settings.Default.DevicePlotterSpeed);
                double effectiveMaxFeed = vxyb.Item3
                    ? Math.Min(8400.0, Math.Max(7500.0, baseFeed * 3.0))
                    : baseFeed;
                int scaledFeed = (int)Math.Max(240.0, Math.Min(8400.0, effectiveMaxFeed * Math.Min(1.0, mag)));
                double sliceDist = Math.Max(0.25, (scaledFeed / 60.0) * 0.052); // ~52 ms dilim (50 ms tick ile 1:1)
                double dx = (vx / mag) * sliceDist;
                double dy = (vy / mag) * sliceDist;
                cameraJogWatchdog?.ArmOrRefresh();
                string jogCmd = string.Format(CultureInfo.InvariantCulture,
                    "$J=G91 X{0:0.###} Y{1:0.###} F{2}", dx, dy, scaledFeed);
                OnRaiseXYEvent(new XYEventArgs(0, 1, new XyPoint(dx, dy), jogCmd));
            };

            cameraBridge.CameraJogCancelRequested += (s, e) =>
            {
                if (cameraJogWatchdog != null)
                    cameraJogWatchdog.Disarm(sendCancel: Grbl.isConnected);
                else if (Grbl.isConnected)
                    RealtimeByteRequested?.Invoke(this, 0x85);
            };

            cameraBridge.CameraGotoZeroRequested += (s, e) => GotoZeroFromCamera();

            cameraBridge.StartFromHereRequested += (s, e) => StartAlignFromCurrentPoint();
            cameraBridge.MarkCurrentPointRequested += (s, e) => MarkCurrentPointAndContinue();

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

            cameraBridge.AddSelectedMarkRequested += (s, e) =>
            {
                XyPoint pt = new XyPoint(Math.Round(Grbl.PosMarker.X, 2), Math.Round(Grbl.PosMarker.Y, 2));
                VisuGCode.fiducialsCenter.Add(pt);
                ListFiducials();
                lastMultiResult = null;
                visionAlignStatus = string.Format(CultureInfo.InvariantCulture,
                    "P{0} eklendi: X={1:0.##}, Y={2:0.##} mm", VisuGCode.fiducialsCenter.Count, pt.X, pt.Y);
                PushCameraPanelState(lastReportedFps);
            };

            cameraBridge.RemoveMarkRequested += (s, index) =>
            {
                if (index >= 0 && index < VisuGCode.fiducialsCenter.Count)
                {
                    VisuGCode.fiducialsCenter.RemoveAt(index);
                    ListFiducials();
                    lastMultiResult = null;
                    visionAlignStatus = string.Format(CultureInfo.InvariantCulture,
                        "P{0} işaret listeden silindi.", index + 1);
                }
                PushCameraPanelState(lastReportedFps);
            };

            cameraBridge.DetectCircleMarksRequested += (s, e) =>
            {
                int found = AutoDetectCircleRegMarksFromDrawing();
                visionAlignStatus = found > 0
                    ? string.Format(CultureInfo.InvariantCulture,
                        "Çizimden {0} regmark dairesi otomatik eklendi.", found)
                    : "Çizimde küçük regmark dairesi (≤15 mm) bulunamadı.";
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
            cameraBridge.SettingsExpandedRequested += (s, exp) =>
            {
                basicSettingsExpanded = exp;
                PushCameraPanelState(lastReportedFps);
            };
            cameraBridge.AutoApplyAndStartRequested += (s, on) =>
            {
                autoApplyAndStart = on;
                PushCameraPanelState(lastReportedFps);
            };
            cameraBridge.SpiralSearchRequested += (s, on) =>
            {
                visionSpiralSearchEnabled = on;
                PushCameraPanelState(lastReportedFps);
            };
            cameraBridge.ToggleVacuumRequested += (s, e) =>
            {
                ToggleVacuumRequested?.Invoke(this, EventArgs.Empty);
                PushCameraPanelState(lastReportedFps);
            };

            // Sekil tanima operator kolayligi icin varsayilan olarak ACIK baslar
            cBShapeDetection.Checked = true;
            shapeDetectionOn = true;

            // Eger semada "regmark" turunde bir arac/katman tanimliysa kamera acilir acilmaz otomatik yukle
            if (VisuGCode.fiducialsCenter.Count == 0 && HasRegmarkToolInList())
            {
                int autoCount = AutoDetectCircleRegMarksFromDrawing();
                if (autoCount > 0)
                {
                    visionAlignStatus = string.Format(CultureInfo.InvariantCulture,
                        "Regmark katmanından {0} işaret otomatik yüklendi.", autoCount);
                }
            }
        }

        private void PushVisionRegistrationState()
        {
            if (cameraBridge == null) return;

            cameraBridge.RegMode = FormatCompensationKind(visionCompKind);
            cameraBridge.MarkGeometry = FormatRegMarkGeometry(visionMarkGeometry);
            cameraBridge.ExpectedMarkDiameterMm = visionExpectedMarkDiameterMm;
            cameraBridge.MaxSegmentMm = visionMaxSegmentMm;
            cameraBridge.ToolOffsetX = Properties.Settings.Default.cameraToolOffsetX;
            cameraBridge.ToolOffsetY = Properties.Settings.Default.cameraToolOffsetY;
            cameraBridge.OffsetTeachStage = offsetTeachStage;
            cameraBridge.DesignMarkCount = VisuGCode.fiducialsCenter.Count;
            cameraBridge.MarkerX = Grbl.PosMarker.X;
            cameraBridge.MarkerY = Grbl.PosMarker.Y;

            var marksList = new List<Dictionary<string, object>>(VisuGCode.fiducialsCenter.Count);
            for (int i = 0; i < VisuGCode.fiducialsCenter.Count; i++)
            {
                XyPoint pt = (XyPoint)VisuGCode.fiducialsCenter[i];
                marksList.Add(new Dictionary<string, object>
                {
                    { "index", i },
                    { "x", Math.Round(pt.X, 2) },
                    { "y", Math.Round(pt.Y, 2) }
                });
            }
            cameraBridge.DesignMarks = marksList;
            string marksSig = marksList.Count == 0
                ? "0"
                : string.Format(CultureInfo.InvariantCulture, "{0}:{1:0.##},{2:0.##}:{3:0.##},{4:0.##}",
                    marksList.Count,
                    ((XyPoint)VisuGCode.fiducialsCenter[0]).X, ((XyPoint)VisuGCode.fiducialsCenter[0]).Y,
                    ((XyPoint)VisuGCode.fiducialsCenter[marksList.Count - 1]).X, ((XyPoint)VisuGCode.fiducialsCenter[marksList.Count - 1]).Y);
            if (marksSig != lastNotifiedMarksSig)
            {
                lastNotifiedMarksSig = marksSig;
                DesignMarksChanged?.Invoke(this, EventArgs.Empty);
            }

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
            cameraBridge.WaitingManualMark = visionAlignRunning && visionAlignState == 12;
            cameraBridge.ActiveMarkIndex = visionMarkIndex;
            cameraBridge.MeasuredMarkCount = visionMeasuredMarks.Count;
            cameraBridge.BasicMode = basicModeActive;
            cameraBridge.SettingsExpanded = basicSettingsExpanded;
            cameraBridge.AutoApplyAndStart = autoApplyAndStart;
            cameraBridge.SpiralSearchEnabled = visionSpiralSearchEnabled;
            cameraBridge.VacuumActive = ReadVacuumActive != null && ReadVacuumActive();
            cameraBridge.MachineConnected = Grbl.isConnected;
            cameraBridge.WorkPosX = Grbl.posWork.X;
            cameraBridge.WorkPosY = Grbl.posWork.Y;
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

        private static bool HasRegmarkToolInList()
        {
            foreach (ToolProperty tp in ToolList.toolListArray)
            {
                if (tp != null && string.Equals(tp.ToolType, "regmark", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private static bool ColorMatchesAny(string penColor, List<Color> targetColors)
        {
            if (string.IsNullOrWhiteSpace(penColor) || targetColors.Count == 0) return false;
            string s = penColor.Trim();
            if (!s.StartsWith("#", StringComparison.Ordinal) && s.Length == 6) s = "#" + s;
            try
            {
                Color c = ColorTranslator.FromHtml(s);
                foreach (Color t in targetColors)
                {
                    if (Math.Abs(c.R - t.R) <= 18 && Math.Abs(c.G - t.G) <= 18 && Math.Abs(c.B - t.B) <= 18)
                        return true;
                }
            }
            catch { }
            return false;
        }

        private int AutoDetectCircleRegMarksFromDrawing()
        {
            int count = DetectRegmarksCore(onlyExplicitRegmarks: false, out double avgDiam);
            if (count <= 0) return 0;
            if (avgDiam > 0)
                visionExpectedMarkDiameterMm = avgDiam;
            ListFiducials();
            lastMultiResult = null;
            return count;
        }

        /// <summary>
        /// Sema Duzenleyici, Onizleme ve Gelismis Mod 2D kanvasinda baslangic regmarkini (P1)
        /// kamera acilmadan once de gostermek icin yuklu cizimden regmarklari senkronize eder.
        /// </summary>
        public static int SyncDesignRegmarksFromLoadedDrawing(bool onlyExplicitRegmarks = true)
        {
            return DetectRegmarksCore(onlyExplicitRegmarks, out _);
        }

        private static int DetectRegmarksCore(bool onlyExplicitRegmarks, out double avgDiameterMm)
        {
            avgDiameterMm = 0;
            const double MaxRegMarkDiameterMm = 15.0;
            const double MinRegMarkDiameterMm = 0.5;

            var regmarkToolNrs = new HashSet<int>();
            var regmarkColors = new List<Color>();
            foreach (ToolProperty tp in ToolList.toolListArray)
            {
                if (tp != null && string.Equals(tp.ToolType, "regmark", StringComparison.OrdinalIgnoreCase))
                {
                    regmarkToolNrs.Add(tp.ToolNr);
                    regmarkColors.Add(tp.GroupColor);
                }
            }

            var fromRegmarkTool = new List<XyPoint>();
            var preferred = new List<XyPoint>();
            var fallback = new List<XyPoint>();
            double diamSum = 0;
            int diamCount = 0;

            foreach (XmlMarker.BlockData fig in XmlMarker.listFigures)
            {
                if (fig == null) continue;
                bool isCircleGeom = !string.IsNullOrEmpty(fig.Geometry) &&
                    fig.Geometry.IndexOf("circle", StringComparison.OrdinalIgnoreCase) >= 0;

                Dimensions dim = new Dimensions();
                XyPoint? arcCenter = null;
                foreach (CoordByLine cl in VisuGCode.coordList)
                {
                    if (cl.lineNumber < fig.LineStart || cl.lineNumber > fig.LineEnd) continue;
                    if (cl.actualG == 0) continue;
                    dim.SetDimensionXY(cl.actualPos.X, cl.actualPos.Y);
                    if (cl.isArc && !arcCenter.HasValue)
                    {
                        foreach (CenterByLine cbl in VisuGCode.centerList)
                        {
                            if (cbl.lineNumber == cl.lineNumber)
                            {
                                arcCenter = (XyPoint)cbl.center;
                                break;
                            }
                        }
                    }
                }

                if (!dim.IsXYSet() && !arcCenter.HasValue) continue;

                XyPoint center = arcCenter ?? dim.GetCenter();
                center = new XyPoint(Math.Round(center.X, 2), Math.Round(center.Y, 2));

                // 1. Oncelik: Sema/Arac listesinde "Regmark" olarak isaretlenen katman/renk
                bool matchesRegmarkTool = (regmarkToolNrs.Count > 0) &&
                    (regmarkToolNrs.Contains(fig.ToolNr) || ColorMatchesAny(fig.PenColor, regmarkColors));
                if (matchesRegmarkTool)
                {
                    AddUniqueMark(fromRegmarkTool, center);
                    if (dim.IsXYSet() && dim.dimx >= 0.5 && dim.dimx <= 50.0)
                    {
                        diamSum += (dim.dimx + dim.dimy) * 0.5;
                        diamCount++;
                    }
                    continue;
                }

                double w = dim.IsXYSet() ? dim.dimx : 0;
                double h = dim.IsXYSet() ? dim.dimy : 0;
                double maxDim = Math.Max(w, h);
                double minDim = Math.Min(w, h);

                bool looksSmallRound = isCircleGeom
                    ? (maxDim >= MinRegMarkDiameterMm && maxDim <= MaxRegMarkDiameterMm)
                    : (maxDim >= MinRegMarkDiameterMm && maxDim <= MaxRegMarkDiameterMm && minDim > 0 && (maxDim / minDim) <= 1.25);

                if (!looksSmallRound) continue;

                bool isFiducialNamed =
                    (!string.IsNullOrEmpty(fig.Layer) && (fig.Layer.IndexOf("fiducial", StringComparison.OrdinalIgnoreCase) >= 0 || fig.Layer.IndexOf("regmark", StringComparison.OrdinalIgnoreCase) >= 0)) ||
                    (!string.IsNullOrEmpty(fig.PathId) && (fig.PathId.IndexOf("fiducial", StringComparison.OrdinalIgnoreCase) >= 0 || fig.PathId.IndexOf("regmark", StringComparison.OrdinalIgnoreCase) >= 0));

                if (isFiducialNamed || IsReddishColor(fig.PenColor))
                    AddUniqueMark(preferred, center);
                else if (isCircleGeom)
                    AddUniqueMark(fallback, center);
            }

            List<XyPoint> chosen;
            if (fromRegmarkTool.Count > 0)
                chosen = fromRegmarkTool;
            else if (preferred.Count >= 2)
                chosen = preferred;
            else if (!onlyExplicitRegmarks)
                chosen = fallback.Count > 0 ? fallback : preferred;
            else
                chosen = new List<XyPoint>();

            VisuGCode.fiducialsCenter.Clear();
            if (chosen.Count == 0) return 0;

            foreach (XyPoint pt in chosen)
                VisuGCode.fiducialsCenter.Add(pt);
            if (diamCount > 0)
                avgDiameterMm = Math.Round(diamSum / diamCount, 1);
            return chosen.Count;
        }

        private static void AddUniqueMark(List<XyPoint> list, XyPoint candidate)
        {
            foreach (XyPoint existing in list)
            {
                if (Math.Abs(existing.X - candidate.X) < 0.15 && Math.Abs(existing.Y - candidate.Y) < 0.15)
                    return;
            }
            list.Add(candidate);
        }

        private static bool IsReddishColor(string hexOrName)
        {
            if (string.IsNullOrWhiteSpace(hexOrName)) return false;
            string s = hexOrName.Trim();
            if (s.Equals("red", StringComparison.OrdinalIgnoreCase)) return true;
            if (!s.StartsWith("#", StringComparison.Ordinal) && s.Length == 6) s = "#" + s;
            try
            {
                Color c = ColorTranslator.FromHtml(s);
                return c.R >= 160 && c.G <= 100 && c.B <= 100;
            }
            catch { return false; }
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
            lastProcessedFrameWidth = frame.Width;
            lastProcessedFrameHeight = frame.Height;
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

            System.Threading.Interlocked.Increment(ref processedFrameSeq);
            ShowFrame(display);
        }

        private bool PrepareDesignMarksForAlign()
        {
            int minRequired = visionCompKind == CompensationKind.FullCompensation ? 4
                            : visionCompKind == CompensationKind.LinearAffine ? 3
                            : 2;

            if (VisuGCode.fiducialsCenter.Count < minRequired && HasRegmarkToolInList())
                AutoDetectCircleRegMarksFromDrawing();

            if (VisuGCode.fiducialsCenter.Count < minRequired)
                AutoPopulateDesignMarksFromDrawing(minRequired >= 4 ? 4 : (minRequired == 3 ? 4 : 2));

            if (VisuGCode.fiducialsCenter.Count < 2)
            {
                visionAlignStatus = "En az 2 tasarım referans işareti gereklidir.";
                PushCameraPanelState(lastReportedFps);
                return false;
            }

            visionDesignMarks.Clear();
            visionMeasuredMarks.Clear();
            foreach (XyPoint pt in VisuGCode.fiducialsCenter)
                visionDesignMarks.Add(new RegistrationPoint2D(pt.X, pt.Y));

            lastMultiResult = null;
            visionFirstMarkDiameterPx = 0;
            visionMarkIndex = 0;
            return true;
        }

        private RegistrationPoint2D PredictMachineTargetForMark(int index)
        {
            double camOffX = Properties.Settings.Default.cameraToolOffsetX;
            double camOffY = Properties.Settings.Default.cameraToolOffsetY;
            RegistrationPoint2D targetDesign = visionDesignMarks[index];

            // 3+ nokta olculduyse tum olculen noktalarla 2D Afin cozerek X/Y ayri olcek + shear dahil ongorelim!
            // Boylece P3 olculdukten sonra P4 ve P5 spiral atmadan dogrudan hedefin ustune oturur.
            int measuredCount = visionMeasuredMarks.Count;
            if (measuredCount >= 3 && visionDesignMarks.Count >= measuredCount)
            {
                var subDesign = visionDesignMarks.GetRange(0, measuredCount);
                MultiPointRegistrationResult pred = MultiPointRegistrationSolver.Solve(
                    subDesign, visionMeasuredMarks, CompensationKind.LinearAffine, 0.0, 0.0);
                if (pred.Success &&
                    pred.ScaleX >= 0.80 && pred.ScaleX <= 1.25 &&
                    pred.ScaleY >= 0.80 && pred.ScaleY <= 1.25)
                {
                    return pred.TransformPoint(targetDesign.X, targetDesign.Y);
                }
            }

            // 2 nokta (veya 3+ dogrusal nokta) olculduyse P1->P2 benzerlik donusumu ile donukluk+olcegi ongorelim
            if (measuredCount >= 2 && visionDesignMarks.Count >= 2)
            {
                RegistrationPoint2D d0 = visionDesignMarks[0];
                RegistrationPoint2D d1 = visionDesignMarks[1];
                RegistrationPoint2D m0 = visionMeasuredMarks[0];
                RegistrationPoint2D m1 = visionMeasuredMarks[1];

                double ddx = d1.X - d0.X, ddy = d1.Y - d0.Y;
                double mdx = m1.X - m0.X, mdy = m1.Y - m0.Y;
                double dLen2 = ddx * ddx + ddy * ddy;
                if (dLen2 > 1e-4)
                {
                    // (a, b) = (m1-m0) / (d1-d0) karmasik bolme
                    double a = (mdx * ddx + mdy * ddy) / dLen2;
                    double b = (mdy * ddx - mdx * ddy) / dLen2;
                    double rx = targetDesign.X - d0.X;
                    double ry = targetDesign.Y - d0.Y;
                    return new RegistrationPoint2D(
                        m0.X + a * rx - b * ry,
                        m0.Y + b * rx + a * ry);
                }
            }

            // 1 nokta (P1) olculduyse P1'i referans alip goreli mesafeyle git
            if (visionMeasuredMarks.Count == 1)
            {
                RegistrationPoint2D d0 = visionDesignMarks[0];
                RegistrationPoint2D m0 = visionMeasuredMarks[0];
                return new RegistrationPoint2D(
                    m0.X + (targetDesign.X - d0.X),
                    m0.Y + (targetDesign.Y - d0.Y));
            }

            // P1 Buradayiz modunda henuz nokta olculmediyse kullanicinin durdugu noktayi koru
            if (visionMeasuredMarks.Count == 0 && visionStartFromCurrent)
                return visionStartAnchor;

            // Hic nokta olculmediyse dogrudan tasarim koordinatina git
            return new RegistrationPoint2D(targetDesign.X - camOffX, targetDesign.Y - camOffY);
        }

        private RegistrationPoint2D SampleCurrentCameraMarkPosition(out double diamPx)
        {
            diamPx = 0;
            double pxPerMm = virtualSheetConfig.Enabled
                ? VirtualSheetPxPerMm
                : (GetActualScaling() > 0.05 ? GetActualScaling() : 10.0);
            int frameW = lastProcessedFrameWidth > 0 ? lastProcessedFrameWidth : pictureBoxVideo.Width;
            int frameH = lastProcessedFrameHeight > 0 ? lastProcessedFrameHeight : pictureBoxVideo.Height;

            if (shapeFound && lastShapeRadiusPx > 1.0)
            {
                double candDiamPx = 2.0 * lastShapeRadiusPx;
                double candDiamMm = candDiamPx / pxPerMm;
                bool diamOk = visionExpectedMarkDiameterMm <= 0.2 ||
                              Math.Abs(candDiamMm - visionExpectedMarkDiameterMm) <= visionExpectedMarkDiameterMm * 0.45;
                if (diamOk)
                {
                    diamPx = candDiamPx;
                    double dxMm = (shapeCenterInPx.X - frameW / 2.0) / pxPerMm;
                    double dyMm = -(shapeCenterInPx.Y - frameH / 2.0) / pxPerMm;
                    return new RegistrationPoint2D(Grbl.posWork.X + dxMm, Grbl.posWork.Y + dyMm);
                }
            }

            // Daire algilanmadiysa dogrudan nisangah (mevcut kamera) konumunu al
            return new RegistrationPoint2D(Grbl.posWork.X, Grbl.posWork.Y);
        }

        private double ComputeSpiralStepMm()
        {
            double pxPerMm = virtualSheetConfig.Enabled
                ? VirtualSheetPxPerMm
                : (GetActualScaling() > 0.05 ? GetActualScaling() : 10.0);
            int frameW = lastProcessedFrameWidth > 0 ? lastProcessedFrameWidth : pictureBoxVideo.Width;
            int frameH = lastProcessedFrameHeight > 0 ? lastProcessedFrameHeight : pictureBoxVideo.Height;
            double minFovMm = Math.Min(frameW, frameH) / pxPerMm;
            // Goruntu alaninin ~%42'si kadar adim (ornegin 40 px/mm -> 12 mm FOV -> ~5 mm adim):
            // 6 mm regmark kenarda yarim kalip bir sonraki adimda atlanmaz.
            return Math.Round(Math.Max(3.0, Math.Min(8.0, minFovMm * 0.42)), 1);
        }

        private void GotoZeroFromCamera()
        {
            if (!Grbl.isConnected)
            {
                visionAlignStatus = "Referans noktasına gitmek için önce makineye bağlanın.";
                PushCameraPanelState(lastReportedFps);
                return;
            }
            if (visionAlignRunning) return;
            double refX = (double)Properties.Settings.Default.importGraphicOffsetOriginX;
            double refY = (double)Properties.Settings.Default.importGraphicOffsetOriginY;
            OnRaiseXYEvent(new XYEventArgs(0, 1, new XyPoint(refX, refY), "G90 G0"));
            visionAlignStatus = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Referans noktasına (X:{0:0.##}, Y:{1:0.##}) gidiliyor…", refX, refY);
            PushCameraPanelState(lastReportedFps);
        }

        private void StartAlignFromCurrentPoint()
        {
            // Hizalama zaten calisiyorsa (or. P1 veya ara nokta elle onaylaniyorsa) dogrudan kaydet ve devam et
            if (visionAlignRunning)
            {
                MarkCurrentPointAndContinue();
                return;
            }

            if (!PrepareDesignMarksForAlign()) return;
            if (!Grbl.isConnected)
            {
                visionAlignStatus = "Önce makineye bağlanın, kamerayı P1 üzerine getirin.";
                PushCameraPanelState(lastReportedFps);
                return;
            }

            visionSpiralOffsets = RegistrationTransform.GenerateExtendedSearchOffsets(stepMm: ComputeSpiralStepMm(), maxRings: 3);
            visionSpiralIndex = 0;
            visionStartFromCurrent = true;
            visionStartAnchor = new RegistrationPoint2D(Grbl.posWork.X, Grbl.posWork.Y);
            visionTargetGoX = Grbl.posWork.X;
            visionTargetGoY = Grbl.posWork.Y;
            visionLastPollX = Grbl.posWork.X;
            visionLastPollY = Grbl.posWork.Y;
            visionWaitTicks = 0;
            visionMinWaitTicks = 0;
            visionStallTicks = 0;
            visionDetectTicks = 0;
            visionRecenterCount = 0;
            visionEdgePending = false;
            visionLastSampledFrameSeq = System.Threading.Interlocked.CompareExchange(ref processedFrameSeq, 0, 0);
            visionSampleDx.Clear();
            visionSampleDy.Clear();
            visionSampleDiamPx.Clear();

            visionSavedFrameCounterMax = frameCounterMax;
            frameCounterMax = 0; // Hizalama sirasinda her kareyi isle (~30 Hz, hizli kilitleme)
            visionAlignRunning = true;
            visionAlignState = 11; // P1'i de 7 kare ortanca + kapali cevrim ince merkezleme ile olc!
            cBShapeDetection.Checked = true;
            shapeDetectionOn = true;

            if (visionAlignTimer == null)
            {
                visionAlignTimer = new Timer { Interval = 35 };
                visionAlignTimer.Tick += (s, a) => TickMultiPointVisionAlign();
            }
            else
            {
                visionAlignTimer.Interval = 35;
            }

            visionAlignStatus = string.Format(CultureInfo.InvariantCulture,
                "P1/{0} hassas ölçülüyor ve merkezleniyor…", visionDesignMarks.Count);
            visionAlignTimer.Start();
            PushCameraPanelState(lastReportedFps);
        }

        private void MarkCurrentPointAndContinue()
        {
            if (!Grbl.isConnected)
            {
                visionAlignStatus = "Makine bağlı değil.";
                PushCameraPanelState(lastReportedFps);
                return;
            }
            if (!visionAlignRunning)
            {
                StartAlignFromCurrentPoint();
                return;
            }
            if (visionMarkIndex >= visionDesignMarks.Count)
                return;

            // El ile bulunan nokta kamerada gorunuyorsa, dogrudan gecmek yerine once otomatik ortala!
            if (visionAlignState == 12 && shapeFound && !virtualSheetConfig.Enabled)
            {
                visionTargetGoX = Grbl.posWork.X;
                visionTargetGoY = Grbl.posWork.Y;
                visionLastPollX = Grbl.posWork.X;
                visionLastPollY = Grbl.posWork.Y;
                visionWaitTicks = 3;
                visionMinWaitTicks = 3;
                visionStallTicks = 0;
                visionDetectTicks = 0;
                visionRecenterCount = 0;
                visionEdgePending = false;
                visionLastSampledFrameSeq = System.Threading.Interlocked.CompareExchange(ref processedFrameSeq, 0, 0);
                visionSampleDx.Clear();
                visionSampleDy.Clear();
                visionSampleDiamPx.Clear();
                visionAlignState = 11;
                visionAlignStatus = string.Format(CultureInfo.InvariantCulture,
                    "P{0}/{1} el ile bulundu — nişangaha ortalanıyor…",
                    visionMarkIndex + 1, visionDesignMarks.Count);
                pictureBoxVideo.Invalidate();
                PushCameraPanelState(lastReportedFps);
                return;
            }

            RegistrationPoint2D measured = SampleCurrentCameraMarkPosition(out double diamPx);
            if (visionMarkIndex == 0 && diamPx > 0)
                visionFirstMarkDiameterPx = diamPx;

            visionMeasuredMarks.Add(measured);
            visionMarkIndex++;
            visionSpiralIndex = 0;

            if (visionMarkIndex >= visionDesignMarks.Count)
            {
                FinishMultiPointVisionSolve();
            }
            else
            {
                visionAlignState = 10;
                visionAlignStatus = string.Format(CultureInfo.InvariantCulture,
                    "P{0}/{1} işaretlendi (X:{2:0.00} Y:{3:0.00}). P{4} noktasına gidiliyor…",
                    visionMarkIndex, visionDesignMarks.Count, measured.X, measured.Y, visionMarkIndex + 1);
                pictureBoxVideo.Invalidate();
                PushCameraPanelState(lastReportedFps);
            }
        }

        private void Start2PointVisionAlign()
        {
            if (!PrepareDesignMarksForAlign()) return;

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

            visionSpiralOffsets = RegistrationTransform.GenerateExtendedSearchOffsets(stepMm: ComputeSpiralStepMm(), maxRings: 3);
            visionSpiralIndex = 0;
            visionStartFromCurrent = false;
            visionSavedFrameCounterMax = frameCounterMax;
            frameCounterMax = 0;
            visionAlignRunning = true;
            visionAlignState = 10;
            visionWaitTicks = 0;
            visionMinWaitTicks = 0;
            visionStallTicks = 0;
            visionDetectTicks = 0;
            visionRecenterCount = 0;
            visionEdgePending = false;
            visionLastSampledFrameSeq = -1;
            cBShapeDetection.Checked = true;
            shapeDetectionOn = true;
            visionAlignStatus = string.Format(CultureInfo.InvariantCulture,
                "1/{0}: 1. referans işaretine gidiliyor…", visionDesignMarks.Count);

            if (visionAlignTimer == null)
            {
                visionAlignTimer = new Timer { Interval = 35 };
                visionAlignTimer.Tick += (s, a) => TickMultiPointVisionAlign();
            }
            else
            {
                visionAlignTimer.Interval = 35;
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
            visionStartFromCurrent = false;
            visionRecenterCount = 0;
            visionLastSampledFrameSeq = -1;
            frameCounterMax = Math.Max(1, visionSavedFrameCounterMax);
            visionSampleDx.Clear();
            visionSampleDy.Clear();
            visionSampleDiamPx.Clear();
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
                case 10: // Siradaki isaret + spiral ofsetine git (P1 referansina gore!)
                    {
                        RegistrationPoint2D predicted = PredictMachineTargetForMark(visionMarkIndex);
                        RegistrationPoint2D sp = visionSpiralOffsets[Math.Min(visionSpiralIndex, visionSpiralOffsets.Count - 1)];

                        double goX = predicted.X + sp.X;
                        double goY = predicted.Y + sp.Y;

                        visionTargetGoX = goX;
                        visionTargetGoY = goY;
                        visionLastPollX = Grbl.posWork.X;
                        visionLastPollY = Grbl.posWork.Y;

                        shapeFound = false;
                        visionWaitTicks = 0;
                        visionMinWaitTicks = 4; // Komut sonrasi Grbl status Run'a gecmeden erken 'idle' sayma (~140 ms)
                        visionStallTicks = 0;
                        visionDetectTicks = 0;
                        visionRecenterCount = 0;
                        visionEdgePending = false;
                        visionLastSampledFrameSeq = System.Threading.Interlocked.CompareExchange(ref processedFrameSeq, 0, 0);
                        visionSampleDx.Clear();
                        visionSampleDy.Clear();
                        visionSampleDiamPx.Clear();
                        OnRaiseXYEvent(new XYEventArgs(0, 1, new XyPoint(goX, goY), "G90 G0"));

                        visionAlignStatus = string.Format(CultureInfo.InvariantCulture,
                            "P{0}/{1} aranıyor (adım {2}/{3}) → X:{4:0.#} Y:{5:0.#}",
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

                        bool arrived = (visionWaitTicks >= visionMinWaitTicks && Grbl.Status == GrblState.idle && remDist <= 0.15);
                        if (!arrived)
                        {
                            visionWaitTicks++;
                            if (movedSinceLast > 0.05)
                                visionStallTicks = 0;
                            else
                                visionStallTicks++;

                            if (visionWaitTicks % 10 == 0)
                            {
                                visionAlignStatus = string.Format(CultureInfo.InvariantCulture,
                                    "P{0}/{1}: Hedefe gidiliyor… (kalan: {2:0.#} mm)",
                                    visionMarkIndex + 1, total, remDist);
                                PushCameraPanelState(lastReportedFps);
                            }

                            if (visionStallTicks > 240 || visionWaitTicks > 3400)
                                Stop2PointVisionAlign("Makine hedef konuma ulaşamadı (hareket durdu / zaman aşımı).");
                            break;
                        }

                        visionDetectTicks++;

                        int curFrameSeq = System.Threading.Interlocked.CompareExchange(ref processedFrameSeq, 0, 0);
                        if (shapeFound && curFrameSeq != visionLastSampledFrameSeq)
                        {
                            visionLastSampledFrameSeq = curFrameSeq;
                            double pxPerMm = virtualSheetConfig.Enabled
                                ? VirtualSheetPxPerMm
                                : (GetActualScaling() > 0.05 ? GetActualScaling() : 10.0);
                            int frameW = lastProcessedFrameWidth > 0 ? lastProcessedFrameWidth : pictureBoxVideo.Width;
                            int frameH = lastProcessedFrameHeight > 0 ? lastProcessedFrameHeight : pictureBoxVideo.Height;
                            double diamPx = 2.0 * lastShapeRadiusPx;
                            double diamMm = diamPx / pxPerMm;

                            bool expectedDiamOk = (visionMarkGeometry == RegMarkGeometry.Edge) ||
                                                  (visionExpectedMarkDiameterMm <= 0.2) ||
                                                  Math.Abs(diamMm - visionExpectedMarkDiameterMm) <= visionExpectedMarkDiameterMm * 0.40;
                            bool firstDiamOk = (visionMarkGeometry == RegMarkGeometry.Edge) ||
                                               (visionMarkIndex == 0) ||
                                               (visionFirstMarkDiameterPx <= 0) ||
                                               RegistrationTransform.IsWithinSizeTolerance(visionFirstMarkDiameterPx, diamPx, 0.30);

                            if (expectedDiamOk && firstDiamOk)
                            {
                                double dxMm = (shapeCenterInPx.X - frameW / 2.0) / pxPerMm;
                                double dyMm = -(shapeCenterInPx.Y - frameH / 2.0) / pxPerMm;

                                // Daire goruntu kenarina yapisiksa (kismen kesilmis) 2 tutarli kareyle dogrulayip merkeze cek
                                const double EdgeMarginPx = 4.0;
                                bool nearEdge = (visionMarkGeometry != RegMarkGeometry.Edge) &&
                                                (shapeCenterInPx.X - lastShapeRadiusPx < EdgeMarginPx ||
                                                 shapeCenterInPx.X + lastShapeRadiusPx > frameW - EdgeMarginPx ||
                                                 shapeCenterInPx.Y - lastShapeRadiusPx < EdgeMarginPx ||
                                                 shapeCenterInPx.Y + lastShapeRadiusPx > frameH - EdgeMarginPx);

                                if (nearEdge && !virtualSheetConfig.Enabled && visionRecenterCount < 3)
                                {
                                    double edgeErr = Math.Sqrt(dxMm * dxMm + dyMm * dyMm);
                                    if (edgeErr > 0.10 && edgeErr < 15.0)
                                    {
                                        if (!visionEdgePending ||
                                            Math.Sqrt(Math.Pow(dxMm - visionEdgePendingDx, 2) + Math.Pow(dyMm - visionEdgePendingDy, 2)) > 0.5)
                                        {
                                            visionEdgePending = true;
                                            visionEdgePendingDx = dxMm;
                                            visionEdgePendingDy = dyMm;
                                            break;
                                        }
                                        double avgDx = (dxMm + visionEdgePendingDx) * 0.5;
                                        double avgDy = (dyMm + visionEdgePendingDy) * 0.5;
                                        visionEdgePending = false;
                                        visionRecenterCount++;
                                        double recX = Grbl.posWork.X + avgDx;
                                        double recY = Grbl.posWork.Y + avgDy;
                                        visionTargetGoX = recX;
                                        visionTargetGoY = recY;
                                        visionLastPollX = Grbl.posWork.X;
                                        visionLastPollY = Grbl.posWork.Y;
                                        shapeFound = false;
                                        visionWaitTicks = 0;
                                        visionMinWaitTicks = 4;
                                        visionStallTicks = 0;
                                        visionDetectTicks = 0;
                                        visionSampleDx.Clear();
                                        visionSampleDy.Clear();
                                        visionSampleDiamPx.Clear();
                                        OnRaiseXYEvent(new XYEventArgs(0, 1, new XyPoint(recX, recY), "G90 G0"));
                                        visionAlignStatus = string.Format(CultureInfo.InvariantCulture,
                                            "P{0}/{1} kenardan merkeze alınıyor (Δ={2:0.00} mm · adım {3}/3)…",
                                            visionMarkIndex + 1, total, edgeErr, visionRecenterCount);
                                        PushCameraPanelState(lastReportedFps);
                                        break;
                                    }
                                }

                                visionEdgePending = false;
                                visionSampleDx.Add(dxMm);
                                visionSampleDy.Add(dyMm);
                                visionSampleDiamPx.Add(diamPx);

                                // 3 farkli kamera karesinin ortancasini (median) topla (hizli + gurultu korumali)
                                const int RequiredSamples = 3;
                                if (visionSampleDx.Count < RequiredSamples)
                                    break;

                                double medDx = MedianOf(visionSampleDx);
                                double medDy = MedianOf(visionSampleDy);
                                double medDiamPx = MedianOf(visionSampleDiamPx);
                                double medDiamMm = medDiamPx / pxPerMm;
                                double errDist = Math.Sqrt(medDx * medDx + medDy * medDy);

                                // Nokta merkezden belirgin sekilde (> 1.50 mm) kenardaysa merkeze cek;
                                // <= 1.50 mm icinde lens bozulmasi ihmal edilebilir ve alt-piksel ofset dogrudan eklenir (gereksiz ek hareket yapma!).
                                if (!virtualSheetConfig.Enabled && errDist > 1.50 && errDist < 15.0 && visionRecenterCount < 2)
                                {
                                    visionRecenterCount++;
                                    double recX = Grbl.posWork.X + medDx;
                                    double recY = Grbl.posWork.Y + medDy;
                                    visionTargetGoX = recX;
                                    visionTargetGoY = recY;
                                    visionLastPollX = Grbl.posWork.X;
                                    visionLastPollY = Grbl.posWork.Y;
                                    shapeFound = false;
                                    visionWaitTicks = 0;
                                    visionMinWaitTicks = 4;
                                    visionStallTicks = 0;
                                    visionDetectTicks = 0;
                                    visionSampleDx.Clear();
                                    visionSampleDy.Clear();
                                    visionSampleDiamPx.Clear();
                                    OnRaiseXYEvent(new XYEventArgs(0, 1, new XyPoint(recX, recY), "G90 G0"));
                                    visionAlignStatus = string.Format(CultureInfo.InvariantCulture,
                                        "P{0}/{1} ince merkezleniyor (Δ={2:0.00} mm · adım {3}/3)…",
                                        visionMarkIndex + 1, total, errDist, visionRecenterCount);
                                    PushCameraPanelState(lastReportedFps);
                                    break;
                                }

                                var measured = new RegistrationPoint2D(Grbl.posWork.X + medDx, Grbl.posWork.Y + medDy);

                                if (visionMarkIndex == 0)
                                    visionFirstMarkDiameterPx = medDiamPx;

                                visionMeasuredMarks.Add(measured);
                                visionMarkIndex++;
                                visionSpiralIndex = 0;
                                visionRecenterCount = 0;
                                visionSampleDx.Clear();
                                visionSampleDy.Clear();
                                visionSampleDiamPx.Clear();

                                if (visionMarkIndex >= total)
                                {
                                    FinishMultiPointVisionSolve();
                                }
                                else
                                {
                                    visionAlignState = 10;
                                    visionAlignStatus = string.Format(CultureInfo.InvariantCulture,
                                        "P{0}/{1} kilitlendi (Ø{2:0.##} mm · Δ={3:0.00} mm). P{4}'e geçiliyor…",
                                        visionMarkIndex, total, medDiamMm, errDist, visionMarkIndex + 1);
                                    PushCameraPanelState(lastReportedFps);
                                }
                                break;
                            }
                        }

                        if (visionDetectTicks >= (visionSampleDx.Count > 0 ? 36 : 16))
                        {
                            if (!visionSpiralSearchEnabled)
                            {
                                // Spiral arama kapali: dogrudan el ile bulma bekleme durumuna gec ve kamera ustunde bildirim goster
                                visionAlignState = 12;
                                visionAlignStatus = string.Format(CultureInfo.InvariantCulture,
                                    "P{0}/{1} bulunamadı — Jog ile noktayı el ile bulun ve '📍 P{0} Buradayız' butonuna basın.",
                                    visionMarkIndex + 1, total);
                                pictureBoxVideo.Invalidate();
                                PushCameraPanelState(lastReportedFps);
                                break;
                            }

                            visionSpiralIndex++;
                            if (visionSpiralIndex >= visionSpiralOffsets.Count)
                            {
                                // Bulunamadi: iptal etmek yerine tahmin edilen konuma donup elle isaretleme bekle
                                RegistrationPoint2D back = PredictMachineTargetForMark(visionMarkIndex);
                                OnRaiseXYEvent(new XYEventArgs(0, 1, new XyPoint(back.X, back.Y), "G90 G0"));
                                visionAlignState = 12;
                                visionAlignStatus = string.Format(CultureInfo.InvariantCulture,
                                    "P{0}/{1} otomatik bulunamadı — Jog ile P{0} üzerine gidip '📍 P{0} Buradayız' butonuna basın.",
                                    visionMarkIndex + 1, total);
                                pictureBoxVideo.Invalidate();
                                PushCameraPanelState(lastReportedFps);
                                break;
                            }
                            visionAlignState = 10;
                        }
                        break;
                    }

                case 12: // Elle jog + isaretleme bekleniyor (timer sadece anlik konumu gunceller)
                    {
                        PushCameraPanelState(lastReportedFps);
                        break;
                    }
            }
        }

        private void DrawVisionManualAlertOverlay(Graphics g)
        {
            if (!visionAlignRunning || visionAlignState != 12) return;
            int w = pictureBoxVideo.Width;
            int total = Math.Max(1, visionDesignMarks.Count);
            string title = string.Format(CultureInfo.InvariantCulture,
                "⚠  P{0}/{1} BULUNAMADI — NOKTAYI EL İLE BULUN",
                visionMarkIndex + 1, total);
            string sub = string.Format(CultureInfo.InvariantCulture,
                "Jog / ok tuşları ile P{0} üzerine gidin ve '📍 P{0} Buradayız' butonuna basın (otomatik ortalanır)",
                visionMarkIndex + 1);

            using (var bg = new SolidBrush(Color.FromArgb(215, 185, 28, 28)))
            using (var border = new Pen(Color.FromArgb(250, 254, 202, 202), 2f))
            using (var titleFont = new Font("Segoe UI", 11f, FontStyle.Bold))
            using (var subFont = new Font("Segoe UI", 8.5f, FontStyle.Regular))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center })
            {
                var rect = new RectangleF(12, 10, Math.Max(200, w - 24), 52);
                g.FillRectangle(bg, rect);
                g.DrawRectangle(border, rect.X, rect.Y, rect.Width, rect.Height);
                g.DrawString(title, titleFont, Brushes.White, new RectangleF(rect.X, rect.Y + 6, rect.Width, 22), sf);
                g.DrawString(sub, subFont, Brushes.White, new RectangleF(rect.X, rect.Y + 29, rect.Width, 18), sf);
            }
        }

        private static double MedianOf(List<double> values)
        {
            if (values == null || values.Count == 0) return 0;
            var sorted = new List<double>(values);
            sorted.Sort();
            int mid = sorted.Count / 2;
            return (sorted.Count % 2 == 1) ? sorted[mid] : (sorted[mid - 1] + sorted[mid]) * 0.5;
        }

        private void FinishMultiPointVisionSolve()
        {
            visionAlignRunning = false;
            visionAlignState = 0;
            visionStartFromCurrent = false;
            visionRecenterCount = 0;
            visionEdgePending = false;
            visionLastSampledFrameSeq = -1;
            frameCounterMax = Math.Max(1, visionSavedFrameCounterMax);
            visionSampleDx.Clear();
            visionSampleDy.Clear();
            visionSampleDiamPx.Clear();
            visionAlignTimer?.Stop();

            SolveFromMeasuredMarks();
        }

        private void SolveFromMeasuredMarks()
        {
            lastMultiResult = MultiPointRegistrationSolver.Solve(
                visionDesignMarks,
                visionMeasuredMarks,
                visionCompKind,
                Properties.Settings.Default.cameraToolOffsetX,
                Properties.Settings.Default.cameraToolOffsetY);

            if (lastMultiResult.Success)
            {
                if ((visionCompKind == CompensationKind.Similarity || visionCompKind == CompensationKind.Placement) &&
                    lastMultiResult.MaxResidualMm > 0.8 && visionMeasuredMarks.Count >= 3)
                {
                    lastMultiResult.Warnings.Add(string.Format(CultureInfo.InvariantCulture,
                        "Yüksek artık hata ({0:0.00} mm) — eksenler arası farklı ölçek için 'Doğrusal Afin' veya 'Tam Telafi (Delaunay)' seçin.",
                        lastMultiResult.MaxResidualMm));
                }

                Logger.Info(CultureInfo.InvariantCulture,
                    "VisionAlign OK kind={0} pts={1} dX={2:0.000} dY={3:0.000} ang={4:0.000} shear={5:0.000} sx={6:0.00000} sy={7:0.00000} maxRes={8:0.000}mm camOff=({9:0.00},{10:0.00})",
                    lastMultiResult.Kind, lastMultiResult.PointCount,
                    lastMultiResult.OffsetX, lastMultiResult.OffsetY,
                    lastMultiResult.DeltaAngleDeg, lastMultiResult.ShearDeg,
                    lastMultiResult.ScaleX, lastMultiResult.ScaleY, lastMultiResult.MaxResidualMm,
                    Properties.Settings.Default.cameraToolOffsetX, Properties.Settings.Default.cameraToolOffsetY);
                for (int i = 0; i < visionDesignMarks.Count && i < visionMeasuredMarks.Count; i++)
                {
                    Logger.Info(CultureInfo.InvariantCulture,
                        "  P{0}: design=({1:0.000},{2:0.000}) measured=({3:0.000},{4:0.000})",
                        i + 1, visionDesignMarks[i].X, visionDesignMarks[i].Y,
                        visionMeasuredMarks[i].X, visionMeasuredMarks[i].Y);
                }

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

                // Basit Modda (veya oto-baslatma aciksa): fazla sapma yoksa G-code'u otomatik uygula ve makineyi baslat
                if (basicModeActive && autoApplyAndStart)
                {
                    if (MultiPointRegistrationSolver.IsDeviationSafeForAutoStart(lastMultiResult, out string rejectReason))
                    {
                        ApplyLastVisionRegistration();
                        if (Grbl.isConnected)
                        {
                            visionAlignStatus = "✓ Sapma normal — G-code uygulandı ve makine otomatik başlatıldı!";
                            PushCameraPanelState(lastReportedFps);
                            AutoStartMachineRequested?.Invoke(this, EventArgs.Empty);
                            return;
                        }
                        else
                        {
                            visionAlignStatus = "✓ Sapma normal — G-code otomatik uygulandı (makine bağlı değil).";
                        }
                    }
                    else
                    {
                        if (!lastMultiResult.Warnings.Contains(rejectReason))
                            lastMultiResult.Warnings.Add(rejectReason);
                        visionAlignStatus = "⚠ Fazla sapma nedeniyle otomatik başlatma durduruldu: " + rejectReason;
                    }
                }
            }
            else
            {
                Logger.Warn("VisionAlign FAILED: {0}", lastMultiResult.Error);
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
