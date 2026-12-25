/*  Kamera penceresindeki modern WebUI paneli - yerlestirme ve baglama.
 *
 *  NE YAPIYOR: eski ust menu (menuStripCamera), alt durum cubugu (statusStrip1),
 *  sekme seridi (tabControl1) ve sag-tik menusunu gizleyerek pencereyi yalnizca
 *  640x480 canli video kutusu + sagda 300px WebView2 kontrol sutunu haline
 *  getirir.
 *
 *  VIDEONUN BOYUTU DEGISMIYOR (640x480 sabit): cameraScaling piksel/mm oraninda
 *  640x480'e gore saklanir. Yalnizca Location (8, 8) tasiniyor; fare tiklamalari
 *  kontrol-goreli (e.X / e.Y / PointToClient) oldugu icin kalibrasyon bozulmaz.
 */

using GrblPlotter.WebUI;
using System;
using System.Drawing;
using System.Windows.Forms;

namespace GrblPlotter
{
    public partial class ControlCameraForm : Form
    {
        private const int PanelWidth = 306;
        private const int VideoMargin = 8;

        private WebPanel cameraPanel;
        private CameraBridge cameraBridge;
        private int lastReportedFps;
        private bool advancedVisible;

        private void InstallCameraPanel()
        {
            cameraBridge = new CameraBridge();
            cameraPanel = new WebPanel("camera/index.html")
            {
                Dock = DockStyle.Right,
                Width = PanelWidth
            };

            cameraPanel.MessageReceived += (s, json) =>
            {
                string reply = cameraBridge.Handle(json);
                if (reply != null) cameraPanel.Post(reply);
            };

            /* WebView2 Runtime yoksa klasik kontrole geri don ki pencere islevsiz kalmasin. */
            cameraPanel.RuntimeMissing += (s, err) =>
            {
                Logger.Warn(err, "Kamera paneli acilamadi - WebView2 Runtime yok");
                cameraPanel.Visible = false;
                RestoreLegacyCameraChrome();
            };

            cameraBridge.StateChanged += (s, json) => cameraPanel.Post(json);

            cameraBridge.ShapeDetectionRequested += (s, on) => { cBShapeDetection.Checked = on; PushCameraPanelState(lastReportedFps); };
            cameraBridge.ShowFilterRequested += (s, on) => { cBShapeShowFilter.Checked = on; PushCameraPanelState(lastReportedFps); };
            cameraBridge.SimulateRequested += (s, on) => { simulateCameraToolStripMenuItem.Checked = on; PushCameraPanelState(lastReportedFps); };
            cameraBridge.PresetRequested += (s, i) => { if (i >= 0 && i < comboBox1.Items.Count) comboBox1.SelectedIndex = i; PushCameraPanelState(lastReportedFps); };
            cameraBridge.DeviceRequested += OnPanelDeviceRequested;
            cameraBridge.GoToShapeRequested += (s, e) => BtnAutoCenter_Click(this, EventArgs.Empty);
            cameraBridge.AdvancedRequested += (s, on) =>
            {
                advancedVisible = on;
                Properties.Settings.Default.cameraShowAdvanced = on;
                try { Properties.Settings.Default.Save(); } catch { }
                PushCameraPanelState(lastReportedFps);
            };
            cameraBridge.MountRequested += OnPanelMountRequested;
            cameraBridge.RotationRequested += OnPanelRotationRequested;
            cameraBridge.ScalingRequested += OnPanelScalingRequested;
            cameraBridge.OverlayRequested += (s, on) =>
            {
                showOverlay = on;
                showOverlayGraphicsToolStripMenuItem.Checked = on;
                pictureBoxVideo.Invalidate();
                PushCameraPanelState(lastReportedFps);
            };
            cameraBridge.TeachCrosshairRequested += (s, e) =>
            {
                setup = SetupType.SetToolPos;
                SetToolStrip(Color.Yellow, "Nişangah merkezini belirlemek için görüntü üzerinde takım ucuna tıklayın.");
                PushCameraPanelState(lastReportedFps);
            };
            WireVisionRegistrationEvents();

            showOverlay = false;
            showOverlayGraphicsToolStripMenuItem.Checked = false;
            advancedVisible = Properties.Settings.Default.cameraShowAdvanced;

            ApplyModernCameraChrome();

            Controls.Add(cameraPanel);
            Controls.SetChildIndex(cameraPanel, 0);

            _ = cameraPanel.StartAsync();
        }

        private void ApplyModernCameraChrome()
        {
            bool isDark = MainForm.IsSavedWebThemeDark();
            BackColor = isDark ? ColorTranslator.FromHtml("#171923") : ColorTranslator.FromHtml("#d3d0c8");

            menuStripCamera.Visible = false;
            statusStrip1.Visible = false;
            tabControl1.Visible = false;
            pictureBoxVideo.ContextMenuStrip = null;

            /* Boyutu DEGISTIRMEDEN sol alanda ortalanacak sekilde yerlestir. */
            pictureBoxVideo.Location = new Point(VideoMargin, VideoMargin);

            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = true;
            MinimumSize = Size.Empty;
            MaximumSize = Size.Empty;

            int minW = pictureBoxVideo.Width + (VideoMargin * 2) + PanelWidth;
            int minH = pictureBoxVideo.Height + (VideoMargin * 2);
            int initialH = Math.Max(minH, 680);
            ClientSize = new Size(minW, initialH);
            MinimumSize = new Size(minW + (Width - ClientSize.Width), minH + (Height - ClientSize.Height));
            MaximumSize = Size.Empty;

            Resize -= OnModernCameraFormResize;
            Resize += OnModernCameraFormResize;
            CenterVideoInLeftArea();
        }

        private void OnModernCameraFormResize(object sender, EventArgs e)
        {
            if (cameraPanel != null && cameraPanel.Visible)
                CenterVideoInLeftArea();
        }

        private void CenterVideoInLeftArea()
        {
            int leftW = Math.Max(pictureBoxVideo.Width, ClientSize.Width - PanelWidth);
            int x = Math.Max(VideoMargin, (leftW - pictureBoxVideo.Width) / 2);
            int y = Math.Max(VideoMargin, (ClientSize.Height - pictureBoxVideo.Height) / 2);
            pictureBoxVideo.Location = new Point(x, y);
        }

        private void RestoreLegacyCameraChrome()
        {
            MinimumSize = Size.Empty;
            MaximumSize = Size.Empty;
            menuStripCamera.Visible = true;
            statusStrip1.Visible = true;
            tabControl1.Visible = true;
            pictureBoxVideo.ContextMenuStrip = cmsPictureBox;
            pictureBoxVideo.Location = new Point(0, 123);
            ClientSize = new Size(640, 627);
        }

        private void OnPanelDeviceRequested(object sender, int index)
        {
            if (videosources == null || index < 0 || index >= videosources.Count) return;
            cameraIndex = (byte)index;
            cameraIndexName = videosources[index].Name;
            SelectCameraSource(cameraIndex, cameraResolutionX);
            SaveCameraDependence();
            PushCameraPanelState(lastReportedFps);
        }

        private void OnPanelMountRequested(object sender, int index)
        {
            if (index < 0 || index > (int)CameraMounting.MoveXYZ) return;
            if (cameraMountToolStripMenuItem.DropDownItems.Count > index)
            {
                ToolStripCameraMount_SelectedIndexChanged(cameraMountToolStripMenuItem.DropDownItems[index], EventArgs.Empty);
            }
            else
            {
                CameraMount = (CameraMounting)index;
                Properties.Settings.Default.cameraMount = index;
                SetCameraMountDependence();
                SaveCameraDependence();
            }
            PushCameraPanelState(lastReportedFps);
        }

        private void OnPanelRotationRequested(object sender, double deg)
        {
            cameraRotation = deg;
            toolStripTextBox1.Text = deg.ToString(System.Globalization.CultureInfo.InvariantCulture);
            SaveCameraDependence();
            pictureBoxVideo.Invalidate();
            PushCameraPanelState(lastReportedFps);
        }

        private void OnPanelScalingRequested(object sender, double pxPerMm)
        {
            if (pxPerMm <= 0.001) return;
            if (CameraMount == CameraMounting.Fix)
            {
                cameraScalingFix = pxPerMm;
                Properties.Settings.Default.cameraScalingFix = pxPerMm;
            }
            else
            {
                cameraScalingXy = pxPerMm;
                Properties.Settings.Default.cameraScalingXy = pxPerMm;
            }
            try { Properties.Settings.Default.Save(); } catch { }
            pictureBoxVideo.Invalidate();
            PushCameraPanelState(lastReportedFps);
        }

        /// <summary>
        /// Paneli tazeler. Saniyede bir, akis denetim zamanlayicisiyla ayni vurusta.
        /// </summary>
        private void PushCameraPanelState(int fps)
        {
            lastReportedFps = fps;
            if (cameraBridge == null) return;

            cameraBridge.DeviceName = cameraIndexName ?? "";
            cameraBridge.Devices = DeviceNames();
            cameraBridge.DeviceIndex = cameraIndex;
            cameraBridge.ModeText = DescribeMode();
            cameraBridge.Fps = fps;
            cameraBridge.Simulated = useFreezFrame;
            cameraBridge.ShapeDetection = cBShapeDetection.Checked;
            cameraBridge.ShowFilter = cBShapeShowFilter.Checked;
            cameraBridge.Presets = PresetNames();
            cameraBridge.PresetIndex = comboBox1.SelectedIndex;
            cameraBridge.ShapeFound = shapeFound;
            cameraBridge.ShapeDiameterPx = 2 * lastShapeRadiusPx;
            cameraBridge.DetectDiagText = lastDetectDiagText ?? "";

            double scale = (CameraMount == CameraMounting.Fix) ? cameraScalingFix : cameraScalingXy;
            cameraBridge.ScalingPxPerMm = scale > 0 ? Math.Round(scale, 3) : 1.0;
            cameraBridge.ShapeDiameterMm = (scale > 0) ? (2 * lastShapeRadiusPx / scale) : 0;

            cameraBridge.MountIndex = (int)CameraMount;
            cameraBridge.MountText = Localization.GetString(mountingText[(int)CameraMount]);
            cameraBridge.RotationDeg = Math.Round(cameraRotation, 2);
            cameraBridge.OverlayGraphics = showOverlayGraphicsToolStripMenuItem.Checked;
            cameraBridge.StatusHint = toolStripStatusLabel1 != null ? (toolStripStatusLabel1.Text ?? "") : "";
            cameraBridge.Advanced = advancedVisible;
            PushVisionRegistrationState();
            cameraBridge.PushState();
        }

        private System.Collections.Generic.List<string> DeviceNames()
        {
            var names = new System.Collections.Generic.List<string>();
            if (videosources != null)
                for (int i = 0; i < videosources.Count; i++)
                    names.Add(videosources[i].Name);
            return names;
        }

        private System.Collections.Generic.List<string> PresetNames()
        {
            var names = new System.Collections.Generic.List<string>();
            foreach (object item in comboBox1.Items)
                names.Add(Convert.ToString(item, culture));
            return names;
        }

        private string DescribeMode()
        {
            if (videoSource == null) return "";
            AForge.Video.DirectShow.VideoCapabilities mode = videoSource.VideoResolution;
            return (mode == null)
                ? ""
                : string.Format(culture, "{0}x{1}", mode.FrameSize.Width, mode.FrameSize.Height);
        }
    }
}
