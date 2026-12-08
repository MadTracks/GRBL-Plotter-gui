/*  Bir WebPanel'i tek basina barindiran pencere.
 *
 *  Tema duyarli arka plan (#d3d0c8 / #171923), esnek minimum boyut ve Escape ile
 *  hizli kapatma destegi sunar.
 */

using System;
using System.Drawing;
using System.Windows.Forms;

namespace GrblPlotter.WebUI
{
    internal sealed class WebPanelForm : Form
    {
        private readonly WebPanel panel;

        public WebPanelForm(string title, string pageFile, Size? clientSize = null, Size? minimumSize = null)
        {
            Text = title;
            MinimumSize = minimumSize ?? new Size(340, 200);
            ClientSize = clientSize ?? new Size(1040, 620);
            StartPosition = FormStartPosition.CenterParent;

            bool isDark = MainForm.IsSavedWebThemeDark();
            BackColor = isDark ? ColorTranslator.FromHtml("#171923") : ColorTranslator.FromHtml("#d3d0c8");
            Icon = Properties.Resources.Icon;
            KeyPreview = true;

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

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape)
            {
                e.Handled = true;
                Close();
            }
        }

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
