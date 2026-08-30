/*  Bir WebPanel'i tek basina barindiran pencere.
 *
 *  Faz 4'un basi: web adalari once ayri pencerelerde dogrulanacak, ana pencereye
 *  yerlestirme sonra gelecek. Boylece WebView2 tesisati, tasarim dili ve kopru,
 *  MainForm'un yerlesimine dokunmadan calisir halde gorulebiliyor.
 *
 *  Boyut kasitli olarak uygulamanin kendi olculerinde: MainForm varsayilani
 *  1264x631, en kucugu 800x670. Responsive davranis bu araliklarda sinaniyor,
 *  mockup'in cizildigi 1440x900'de degil.
 */

using System;
using System.Drawing;
using System.Windows.Forms;

namespace GrblPlotter.WebUI
{
    internal sealed class WebPanelForm : Form
    {
        private readonly WebPanel panel;

        public WebPanelForm(string title, string pageFile)
        {
            Text = title;
            ClientSize = new Size(1264, 631);
            MinimumSize = new Size(800, 670);
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Color.FromArgb(0xF4, 0xF2, 0xEF);
            Icon = Properties.Resources.Icon;

            panel = new WebPanel(pageFile) { Dock = DockStyle.Fill };
            panel.RuntimeMissing += ShowRuntimeMissing;
            Controls.Add(panel);
        }

        /// <summary>Sayfadan gelen JSON.</summary>
        public event EventHandler<string> MessageReceived
        {
            add { panel.MessageReceived += value; }
            remove { panel.MessageReceived -= value; }
        }

        /// <summary>Sayfaya JSON gonderir.</summary>
        public void Post(string json) { panel.Post(json); }

        protected override async void OnShown(EventArgs e)
        {
            base.OnShown(e);
            await panel.StartAsync();
        }

        /// <summary>
        /// WebView2 Runtime yoksa uygulama cokmemeli - panel yerine ne yapilmasi
        /// gerektigini soyleyen bir metin gosteriliyor.
        /// </summary>
        private void ShowRuntimeMissing(object sender, Exception err)
        {
            Controls.Remove(panel);
            Controls.Add(new Label
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(28),
                Text = "WebView2 Runtime bulunamadi.\r\n\r\n" +
                       "Bu ekran gomulu bir tarayici kullaniyor. Windows 11'de hazir gelir; " +
                       "yoksa Microsoft'un 'WebView2 Evergreen Runtime' kurulumu gerekiyor.\r\n\r\n" +
                       err.Message,
                Font = new Font("Segoe UI", 10f),
                ForeColor = Color.FromArgb(0x1C, 0x1A, 0x17)
            });
        }
    }
}
