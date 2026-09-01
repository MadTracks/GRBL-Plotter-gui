/*  Ana pencerenin calisma kipleri - Yon C'nin "iki mod" fikri.
 *
 *  SORUN: bugun her sey ayni anda ekranda. Dosya hazirlarken jog kollari, akis
 *  kontrolu ve override'lar duruyor; is calisirken arac listesi ve cihaz profili
 *  sekmeleri duruyor. Kullanicinin o an ilgilenmedigi seyler yer kapliyor ve
 *  hangisine dokunmasi gerektigini gizliyor.
 *
 *  COZUM: Designer'a DOKUNMADAN, calisma aninda panelleri gosterip gizlemek.
 *  Yerlesimi yeniden cizmiyoruz - o, 4.965 satirlik Designer dosyasini elden
 *  gecirmek demek olurdu ve tek bir kip dugmesi icin orantisiz bir risk.
 *
 *  VARSAYILAN "Tumu" - yani BUGUNKU davranis. Kipler tercih; kimse bir seyini
 *  kaybetmiyor, ve secim ayarda saklandigi icin her acilista sifirlanmiyor.
 *
 *  DIKKAT - GIZLEMEK HER YERDE AYNI SEY DEGIL. Panellerin boyutlamasi farkli
 *  (olculdu, MainForm.resx'teki LayoutSettings):
 *
 *    tLPLinks              satirlar Absolute 160/245/115/100 -> kontrol gizlenince
 *                          satir DURUYOR, 160 px'lik bos delik kaliyor
 *    tLPRechtsUntenRechts  satirlar AutoSize -> temiz cokuyor
 *    tLPRechtsOben         ucdro AutoSize sutunda -> temiz cokuyor
 *
 *  Bu yuzden sol taraf icin ayrica satir yuksekligi sifirlaniyor ve ilk
 *  yukseklikler acilista saklaniyor. Yalnizca Visible ile birakilsa arayuz
 *  "bozuk" gorunurdu.
 *
 *  UST BANDA DOKUNMAK ISTEYENE UYARI: oradaki gorunurlugu ZATEN baska kod
 *  suruyor. TC_RouterPlotterLaser_SelectedIndexChanged (MainFormUserControls.cs)
 *  cihaz sekmesi her degistiginde ucToolList.Visible = true ve
 *  GbCustomButtons.Visible = false yapiyor. Kip mantigi o iki kontrole dokunsa,
 *  kullanici sekme degistirdigi anda sessizce ezilirdi - once o isleyiciyle
 *  anlasmak gerekiyor.
 */

using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace GrblPlotter
{
    public partial class MainForm : Form
    {
        /// <summary>Ana pencerenin gosterim kipi.</summary>
        private enum UiMode
        {
            /// <summary>Bugunku davranis: her sey gorunur.</summary>
            All = 0,
            /// <summary>Dosya hazirlama: makineyi surme kontrolleri gizli.</summary>
            Prepare = 1,
            /// <summary>Is calistirma: hazirlik ve profil kontrolleri gizli.</summary>
            Run = 2
        }

        private UiMode uiMode = UiMode.All;
        private ToolStrip modeStrip;
        private readonly Dictionary<int, float> tLPLinksRowHeights = new Dictionary<int, float>();

        /* tLPLinks satir indeksleri - MainForm.resx'teki LayoutSettings ile ayni.
         * Degistirilirse burasi da degismeli; sabit sayi yerine ad kullanmak
         * yanlis satiri sifirlama hatasini gorunur kiliyor. */
        private const int RowStreaming = 0;
        private const int RowOverrides = 1;
        private const int RowFlowControl = 2;
        private const int RowSetOffset = 3;

        /// <summary>
        /// Kip secicisini menunun altina yerlestirir. MainForm_Load'dan cagriliyor.
        /// </summary>
        private void InstallModeSwitch()
        {
            foreach (KeyValuePair<int, float> row in new Dictionary<int, float> {
                { RowStreaming, 0 }, { RowOverrides, 0 }, { RowFlowControl, 0 }, { RowSetOffset, 0 } })
            {
                tLPLinksRowHeights[row.Key] = tLPLinks.RowStyles[row.Key].Height;
            }

            modeStrip = new ToolStrip
            {
                GripStyle = ToolStripGripStyle.Hidden,
                RenderMode = ToolStripRenderMode.System,
                Dock = DockStyle.Top
            };

            modeStrip.Items.Add(NewModeButton("Tümü", UiMode.All));
            modeStrip.Items.Add(NewModeButton("Hazırlık", UiMode.Prepare));
            modeStrip.Items.Add(NewModeButton("Çalıştırma", UiMode.Run));

            Controls.Add(modeStrip);
            /* Menu en ustte kalmali. WinForms Dock'u koleksiyonun SONUNDAN basa
             * dogru uyguluyor, yani en son eleman ust kenari aliyor. */
            menuStrip1.SendToBack();

            ApplyMode((UiMode)Properties.Settings.Default.guiMainMode);
        }

        private ToolStripButton NewModeButton(string text, UiMode mode)
        {
            ToolStripButton button = new ToolStripButton(text)
            {
                DisplayStyle = ToolStripItemDisplayStyle.Text,
                Tag = mode,
                AutoToolTip = false
            };
            button.Click += (s, e) => ApplyMode(mode);
            return button;
        }

        /// <summary>
        /// Kipi uygular: hangi panel gorunur, hangi satir yer kaplar.
        /// </summary>
        private void ApplyMode(UiMode mode)
        {
            uiMode = mode;
            Properties.Settings.Default.guiMainMode = (int)mode;

            bool prepare = mode != UiMode.Run;      // hazirlik araclari
            bool run = mode != UiMode.Prepare;      // makineyi surme araclari

            SuspendLayout();
            try
            {
                /* --- sol sutun: akis ve override'lar yalnizca calistirmada --- */
                SetLeftRow(RowStreaming, ucStreaming, run);
                SetLeftRow(RowOverrides, ucOverrides, run);
                SetLeftRow(RowFlowControl, ucFlowControl, run);
                SetLeftRow(RowSetOffset, ucSetOffset, prepare);

                /* --- sag sutun: AutoSize, Visible yetiyor --- */
                ucdro.Visible = run;
                ucJogControlAll.Visible = run;
                ucMoveToZero.Visible = run;
                ucSetCoordinateSystem.Visible = run;
                ucMoveToGraphic.Visible = prepare;

                /* --- UST BANDA DOKUNULMUYOR: arac listesi, ozel dugmeler, cihaz
                 * sekmeleri her iki kipte de duruyor.
                 *
                 * Iki yol denendi, ikisi de kotu gorundu. Icerigi gizlemek: kap
                 * yerinde kaliyor, iki bos gri kutu. Panel1Collapsed: bosluk gidiyor
                 * ama cihaz sekmeleri tum bant boyunca geriliyor ve ortasi bos
                 * kaliyor - kullanici hakli olarak "cirkin" dedi.
                 *
                 * SEBEP, gizlemenin yontemi degil: tLPRechts'in ust satiri sabit
                 * 182 px (MainForm.resx) ve Calistirma kipinde orayi dolduracak
                 * kadar icerik YOK. Duzgun gorunmesi icin bandin kendisinin yeniden
                 * kurulmasi gerekiyor; onu buradan uydurmak yerine ayri bir ise
                 * birakiyoruz. O zamana kadar bant bugunku halinde - arac listesi
                 * is calisirken de bilgi veriyor (hangi kalem/renk kullaniliyor),
                 * yani durmasi zaten savunulabilir. */

                /* --- menuler ---
                 *
                 * Siniflandirma ADLARDAN degil, iceriklerinden cikarildi - ad
                 * yaniltiyor: "workpiece" hazirlik gibi duruyor ama icinde is
                 * parcasi probing'i, yuzey taramasi ve jog yolu var, hepsi makine
                 * isi. Ada bakip gecseydik yanlis kipe koyuyorduk.
                 *
                 * "file" ve "view" ikisinde de duruyor: dosya acmak/kaydetmek bir
                 * kipe ait degil ve gizlemek kullaniciyi kilitler.
                 *
                 * BEDELI: gizli menunun kisayolu da calismaz. Alt+H / Alt+V
                 * (aynala) gCode menusunde, yani Calistirma kipinde olu. Aynalama
                 * hazirlik islemi oldugu icin kabul edilebilir - ama sessiz degil,
                 * yazili. */
                createGCodeToolStripMenuItem.Visible = prepare;
                gCodeToolStripMenuItem.Visible = prepare;
                machineToolStripMenuItem.Visible = run;
                workpieceToolStripMenuItem.Visible = run;

                foreach (ToolStripItem item in modeStrip.Items)
                {
                    ToolStripButton button = item as ToolStripButton;
                    if (button != null) button.Checked = (UiMode)button.Tag == mode;
                }
            }
            finally
            {
                ResumeLayout(true);
            }

            Logger.Info("Arayuz kipi: {0}", mode);
        }

        /// <summary>
        /// Sol sutunda bir satiri gosterir/gizler. Visible TEK BASINA yetmiyor -
        /// satirlar Absolute, yani gizlenen kontrolun yeri bos delik olarak kalir.
        /// </summary>
        private void SetLeftRow(int row, Control control, bool visible)
        {
            control.Visible = visible;
            tLPLinks.RowStyles[row].Height = visible ? tLPLinksRowHeights[row] : 0;
        }
    }
}
