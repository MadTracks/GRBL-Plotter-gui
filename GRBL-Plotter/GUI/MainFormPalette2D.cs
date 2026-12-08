/*  2D gorunumun renkleri — WebUI/tokens.css ile birebir senkron.
 *
 *  "Tumu" (UiMode.All) kipinde kullanicinin mevcut WinForms renk ayarlari korunur;
 *  yeni operator kiplerinde (Semalar, Duzenleyici, Onizleme, Hazirlik, Calistirma)
 *  aktif web temasina gore Yon T (taktil sicak acik gri + #ff5a1f turuncu) veya
 *  Yon D (koyu noromorfik #12141d + #8b7cff mor) paleti kullanilir.
 *  Kullanicinin gui2DColor* ayarlari asla uzerine yazilmaz.
 */

using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace GrblPlotter
{
    public partial class MainForm : Form
    {
        private string activeWebTheme = "te";

        internal string ActiveWebTheme
        {
            get => activeWebTheme;
            set => activeWebTheme = string.Equals(value, "dark", StringComparison.OrdinalIgnoreCase) ? "dark" : "te";
        }

        internal static bool IsSavedWebThemeDark()
        {
            try
            {
                string path = Path.Combine(Datapath.AppDataFolder, "web_theme.txt");
                return File.Exists(path) &&
                       string.Equals(File.ReadAllText(path).Trim(), "dark", StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        internal void LoadPersistedWebTheme()
        {
            try
            {
                string path = Path.Combine(Datapath.AppDataFolder, "web_theme.txt");
                if (File.Exists(path))
                    ActiveWebTheme = File.ReadAllText(path).Trim();
            }
            catch { /* varsayilan 'te' */ }
        }

        internal void SavePersistedWebTheme(string theme)
        {
            ActiveWebTheme = theme;
            try
            {
                string path = Path.Combine(Datapath.AppDataFolder, "web_theme.txt");
                File.WriteAllText(path, ActiveWebTheme);
            }
            catch { /* sandbox / salt-okunur klasorde sessiz gec */ }
        }

        private bool IsDarkWebTheme => string.Equals(activeWebTheme, "dark", StringComparison.OrdinalIgnoreCase);

        private Color Palette2D(Color userSetting, Color modernColor)
        {
            return uiMode == UiMode.All ? userSetting : modernColor;
        }

        /* Yon T (Acik Donanim) & Yon D (Koyu Noromorfik) 2D Kanvas Karsiliklari */
        private static readonly Color TeBg = ColorTranslator.FromHtml("#f7f6f2");
        private static readonly Color TeInk = ColorTranslator.FromHtml("#1f1e1c");
        private static readonly Color TeLine = ColorTranslator.FromHtml("#b5b0a5");
        private static readonly Color TeFaint = ColorTranslator.FromHtml("#a39e93");
        private static readonly Color TeMuted2 = ColorTranslator.FromHtml("#7a756b");
        private static readonly Color TeAccent = ColorTranslator.FromHtml("#ff5a1f");
        private static readonly Color TeAlarm = ColorTranslator.FromHtml("#d63a2f");
        private static readonly Color TePenBlue = ColorTranslator.FromHtml("#2f6f9e");

        private static readonly Color DarkBg = ColorTranslator.FromHtml("#12141d");
        private static readonly Color DarkInk = ColorTranslator.FromHtml("#eceef7");
        private static readonly Color DarkLine = ColorTranslator.FromHtml("#2d3144");
        private static readonly Color DarkFaint = ColorTranslator.FromHtml("#4a4f66");
        private static readonly Color DarkMuted2 = ColorTranslator.FromHtml("#7b8099");
        private static readonly Color DarkAccent = ColorTranslator.FromHtml("#8b7cff");
        private static readonly Color DarkAlarm = ColorTranslator.FromHtml("#ff6b7b");
        private static readonly Color DarkPenBlue = ColorTranslator.FromHtml("#5ca8ff");

        private Color TokenBg => IsDarkWebTheme ? DarkBg : TeBg;
        private Color TokenInk => IsDarkWebTheme ? DarkInk : TeInk;
        private Color TokenLine => IsDarkWebTheme ? DarkLine : TeLine;
        private Color TokenFaint => IsDarkWebTheme ? DarkFaint : TeFaint;
        private Color TokenMuted2 => IsDarkWebTheme ? DarkMuted2 : TeMuted2;
        private Color TokenAccent => IsDarkWebTheme ? DarkAccent : TeAccent;
        private Color TokenAlarm => IsDarkWebTheme ? DarkAlarm : TeAlarm;
        private Color TokenPenBlue => IsDarkWebTheme ? DarkPenBlue : TePenBlue;
    }
}
