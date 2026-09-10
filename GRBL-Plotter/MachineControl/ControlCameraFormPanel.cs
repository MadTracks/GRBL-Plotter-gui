/*  Kamera penceresindeki web paneli - yerlestirme ve baglama.
 *
 *  NE YAPIYOR: canli videonun SAGINA dar bir WebView2 sutunu koyuyor ve
 *  CameraBridge ile formu birbirine bagliyor. Gunluk yol orada; kalibrasyon
 *  sekmeleri (otomatik kip, manuel kip, ofsetler) native kaliyor - kodu
 *  tasimak zor degil, engel DOGRULAMA: o akislar gercek kamera + gercek
 *  makine ister.
 *
 *  VIDEONUN KONUMU VE BOYUTU DEGISMIYOR - bilerek. pictureBoxVideo 0,123
 *  konumunda 640x480 duruyor ve PictureBoxVideo_Click ham e.X / e.Y degerlerini
 *  cameraZeroFixX/Y'ye yaziyor, yani KALIBRASYON piksel koordinatlarina bagli.
 *  Kutuyu buyutmek ya da Dock=Fill yapmak, ogretilmis olcegi sessizce
 *  gecersiz kilardi. Panel icin form GENISLETILIYOR, video oldugu yerde kaliyor.
 *
 *  YERLESTIRME SIRASI ONEMLI: WinForms'ta z-duzeninde ARKADA olan (yuksek
 *  indeks) once yerlesir. Panel Controls'e eklenince en arkaya gider ve menuden
 *  once yerlesip menunun yerini de alirdi; SetChildIndex(0) ile en one alinarak
 *  EN SON yerlesmesi saglaniyor - yani menu ustu, durum cubugu alti aliyor,
 *  panel kalan sag seridi.
 */

using GrblPlotter.WebUI;
using System;
using System.Drawing;
using System.Windows.Forms;

namespace GrblPlotter
{
    public partial class ControlCameraForm : Form
    {
        private const int PanelWidth = 280;

        private WebPanel cameraPanel;
        private CameraBridge cameraBridge;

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

            /* WebView2 Runtime yoksa panel bos kalir. Uygulamanin geri kalani
             * calismaya devam etmeli - kamera penceresi native sekmeleriyle
             * zaten kullanilabilir. */
            cameraPanel.RuntimeMissing += (s, err) =>
            {
                Logger.Warn(err, "Kamera paneli acilamadi - WebView2 Runtime yok");
                cameraPanel.Visible = false;
                Widen(-PanelWidth);          // panel yoksa bos serit de kalmasin
            };

            cameraBridge.StateChanged += (s, json) => cameraPanel.Post(json);

            cameraBridge.ShapeDetectionRequested += (s, on) => cBShapeDetection.Checked = on;
            cameraBridge.ShowFilterRequested += (s, on) => cBShapeShowFilter.Checked = on;
            cameraBridge.SimulateRequested += (s, on) => simulateCameraToolStripMenuItem.Checked = on;
            cameraBridge.PresetRequested += (s, i) => comboBox1.SelectedIndex = i;
            cameraBridge.DeviceRequested += OnPanelDeviceRequested;
            cameraBridge.GoToShapeRequested += (s, e) => BtnAutoCenter_Click(this, EventArgs.Empty);
            cameraBridge.AdvancedRequested += (s, on) => ShowAdvanced(on, remember: true);

            Widen(PanelWidth);
            Controls.Add(cameraPanel);
            Controls.SetChildIndex(cameraPanel, 0);   // en son yerlessin (yukaridaki nota bak)

            /* Kalibrasyon seridi varsayilan olarak KAPALI - "sade ekran" bu
             * demek. Kullanicinin secimi ayarda saklaniyor; her acilista
             * yeniden kapatmak, o seridi surekli kullanan birine eziyet olurdu. */
            advancedTop = pictureBoxVideo.Top;
            ShowAdvanced(Properties.Settings.Default.cameraShowAdvanced, remember: false);

            /* StartAsync bilerek beklenmiyor: yapicida await edilemez ve panel
             * hazir olana kadar form calismaya devam etmeli. Hazir olmayan
             * panele Post sessizce yutuluyor (WebPanel.Post). */
            _ = cameraPanel.StartAsync();
        }

        private int advancedTop;          // seridin acik halindeki video ust kenari
        private bool advancedVisible = true;

        /// <summary>
        /// Kalibrasyon seridini (tabControl1) gosterir ya da gizler.
        ///
        /// VIDEO TASINIYOR, BOYUTU DEGISMIYOR - ayrim onemli. Tiklama
        /// koordinatlari (MouseEventArgs.X ve PointToClient) KONTROL-GORELI,
        /// yani kutuyu tasimak kalibrasyonu etkilemez; onu bozacak olan
        /// BOYUT degisikligiydi, cunku cameraScaling piksel/mm oraninda
        /// saklaniyor. Ilk yazista ikisini birden "dokunma" diye isaretlemistim,
        /// gereginden fazla temkinliydi.
        /// </summary>
        private void ShowAdvanced(bool visible, bool remember)
        {
            if (visible == advancedVisible) return;
            advancedVisible = visible;

            /* Serit gizlenince video menunun hemen altina cikiyor; acilinca
             * eski yerine donuyor. Fark kadar da pencere kisaliyor - yoksa
             * altta bos gri bir serit kalirdi. */
            int openTop = advancedTop;
            int closedTop = menuStripCamera.Bottom + 3;
            int delta = openTop - closedTop;

            tabControl1.Visible = visible;
            pictureBoxVideo.Top = visible ? openTop : closedTop;
            Heighten(visible ? delta : -delta);

            if (remember)
            {
                Properties.Settings.Default.cameraShowAdvanced = visible;
                Properties.Settings.Default.Save();
            }
        }

        /// <summary>Yuksekligi degistirir; Widen ile ayni civileme sorunu.</summary>
        private void Heighten(int delta)
        {
            Size min = MinimumSize, max = MaximumSize;
            if (delta > 0)
            {
                if (max.Height > 0) MaximumSize = new Size(max.Width, max.Height + delta);
                if (min.Height > 0) MinimumSize = new Size(min.Width, min.Height + delta);
            }
            else
            {
                if (min.Height > 0) MinimumSize = new Size(min.Width, min.Height + delta);
                if (max.Height > 0) MaximumSize = new Size(max.Width, max.Height + delta);
            }
            Height += delta;
        }

        /// <summary>
        /// Pencereyi genisletir. MinimumSize ve MaximumSize DE degismeli:
        /// bu form ikisi de 656x666 verilerek sabit boyuta CIVILENMIS, yani
        /// yalnizca Width atamak sessizce geri kirpiliyor.
        ///
        /// OLCULDU: ilk yazista yalnizca Width degistirilmisti; pencere 656'da
        /// kaldi, panel 280 aldi ve 640 genisligindeki video kutusu kesildi.
        /// Ekranda "kamera sigmamis" gibi gorunuyordu ve sebebi buydu.
        /// </summary>
        private void Widen(int delta)
        {
            Size min = MinimumSize, max = MaximumSize;

            /* Once tavani ac, sonra tabani - ters sirada Min > Max olur ve
             * WinForms Max'i Min'e cekerek duzeltir, yani delta kaybolur. */
            if (delta > 0)
            {
                if (max.Width > 0) MaximumSize = new Size(max.Width + delta, max.Height);
                if (min.Width > 0) MinimumSize = new Size(min.Width + delta, min.Height);
            }
            else
            {
                if (min.Width > 0) MinimumSize = new Size(min.Width + delta, min.Height);
                if (max.Width > 0) MaximumSize = new Size(max.Width + delta, max.Height);
            }

            Width += delta;
        }

        private void OnPanelDeviceRequested(object sender, int index)
        {
            if (videosources == null || index >= videosources.Count) return;
            cameraIndex = (byte)index;
            cameraIndexName = videosources[index].Name;
            SelectCameraSource(cameraIndex, cameraResolutionX);
        }

        /// <summary>
        /// Paneli tazeler. Saniyede bir, durum cubugu ile ayni vurusta -
        /// kameranin kendi temposundan bagimsiz, cunku panel kare gostermiyor.
        /// </summary>
        private void PushCameraPanelState(int fps)
        {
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

            /* mm karsiligi olcege bagli ve olcek OGRETILEREK bulunuyor. Olcek
             * yoksa mm degeri anlamsiz olurdu; 0 birakmak "bilmiyorum" demek. */
            double scale = (CameraMount == CameraMounting.Fix) ? cameraScalingFix : cameraScalingXy;
            cameraBridge.ShapeDiameterMm = (scale > 0) ? (2 * lastShapeRadiusPx / scale) : 0;

            cameraBridge.MountText = Localization.GetString(mountingText[(int)CameraMount]);
            cameraBridge.Advanced = advancedVisible;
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
