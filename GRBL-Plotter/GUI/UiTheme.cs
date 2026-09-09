/*  Arayuz yuzu - tek yerden.
 *
 *  NEDEN VAR: 26 formun HICBIRI font tanimlamiyordu (olculdu), yani hepsi
 *  WinForms varsayilanini miras aliyor: Microsoft Sans Serif 8.25pt. O yuz
 *  Windows 98'den kalma; Windows Vista'dan (2007) beri sistem yuzu Segoe UI.
 *  Uygulamanin "cok eski duruyor" izleniminin tek en buyuk sebebi bu.
 *
 *  NEDEN GUVENLI: 54 kapsayicinin 50'si AutoScaleMode.Dpi kullaniyor (kamera
 *  penceresi dahil), yalnizca 3'u Font. Dpi kipinde font degisikligi duzeni
 *  YENIDEN OLCEKLEMEZ - yani kademeli kayma riski yok. Kalan tek risk, dar
 *  etiketlerde metnin kirpilmasi: Segoe UI 9pt, MS Sans Serif 8.25pt'den bir
 *  miktar genis. O yuzden form form goz ile dogrulanmali, toptan uygulanmamali.
 *
 *  KENDI FONTUNU TANIMLAYAN KONTROLLER ETKILENMEZ - WinForms yalnizca miras
 *  alanlara yayiyor. Kamera penceresindeki 6 metin kutusu boyle; onlarin fontu
 *  bilerek secilmis, oyle kaliyor.
 */

using System.Drawing;
using System.Drawing.Text;
using System.Windows.Forms;

namespace GrblPlotter
{
    internal static class UiTheme
    {
        private const string PreferredFamily = "Segoe UI";
        private const float PreferredSize = 9f;

        private static Font baseFont;

        /// <summary>
        /// Sistem arayuz yuzu. Segoe UI yoksa (Vista oncesi ya da kirpilmis
        /// kurulum) WinForms varsayilanina duser - yani hicbir sey bozulmaz,
        /// sadece eski goruntu kalir.
        /// </summary>
        internal static Font BaseFont
        {
            get
            {
                if (baseFont == null)
                    baseFont = HasFamily(PreferredFamily)
                        ? new Font(PreferredFamily, PreferredSize)
                        : Control.DefaultFont;
                return baseFont;
            }
        }

        /// <summary>
        /// Formun yuzunu ayarlar. InitializeComponent'ten SONRA cagrilmali:
        /// once cagrilirsa Designer kendi degerini geri yazar.
        /// </summary>
        internal static void Apply(Form form)
        {
            if (form == null) return;
            form.Font = BaseFont;
        }

        private static bool HasFamily(string name)
        {
            using (InstalledFontCollection installed = new InstalledFontCollection())
            {
                foreach (FontFamily family in installed.Families)
                {
                    if (string.Equals(family.Name, name, System.StringComparison.OrdinalIgnoreCase))
                        return true;
                }
            }
            return false;
        }
    }
}
