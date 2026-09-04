/*  2D gorunumun renkleri.
 *
 *  SORUN: modernlestirilen pencerede cerceve yeni, ortadaki tuval eski. 2D
 *  gorunumun varsayilan renkleri doymus ana renkler (Fuchsia sinir, DeepPink
 *  imlec, Lime benzetim) ve yaninda WebView2 panelleriyle birlikte durunca iki
 *  ayri programdan parca gibi duruyor.
 *
 *  NEDEN AYARLARI YAZMIYORUZ: bu renklerin hepsi kullanicinin ayari
 *  (gui2DColor*) ve Setup'tan degistirilebiliyor. Uzerine yazmak, kullanicinin
 *  yillardir kullandigi bir tercihi sormadan silmek olurdu - ve geri almanin
 *  yolu "hangi renk neydi" diye hatirlamaktan geciyor.
 *
 *  BUNUN YERINE KIPE BAGLI: Hazirlik ve Calistirma kipleri Yon C paletini
 *  kullaniyor, "Tumu" kullanicinin ayarlarini. Bu, kiplerin geri kalaninda
 *  izlenen kuralla ayni - "Tumu" bugunku uygulama, kipler yeni gorunum. Hicbir
 *  ayar yazilmiyor, yani kip degistirmek geri donulemez bir sey yapmiyor.
 *
 *  Degerler WebUI/tokens.css ile ayni; ikisi ayrisirsa tuval ile paneller
 *  yeniden iki ayri programa benzer.
 */

using System.Drawing;
using System.Windows.Forms;

namespace GrblPlotter
{
    public partial class MainForm : Form
    {
        /// <summary>
        /// Yururlukteki kipin 2D paleti. "Tumu" kipinde kullanicinin ayari,
        /// digerlerinde Yon C.
        /// </summary>
        private Color Palette2D(Color userSetting, Color directionC)
        {
            return uiMode == UiMode.All ? userSetting : directionC;
        }

        /* tokens.css karsiliklari. Ad olarak degil DEGER olarak eslesiyorlar;
         * biri degisirse digeri de degismeli. */
        private static readonly Color TokenBg = ColorTranslator.FromHtml("#f4f2ef");
        private static readonly Color TokenInk = ColorTranslator.FromHtml("#1c1a17");
        private static readonly Color TokenLine = ColorTranslator.FromHtml("#ddd8d0");
        private static readonly Color TokenFaint = ColorTranslator.FromHtml("#c9c2b8");
        private static readonly Color TokenMuted2 = ColorTranslator.FromHtml("#9b948a");
        private static readonly Color TokenAccent = ColorTranslator.FromHtml("#a2540b");
        private static readonly Color TokenAlarm = ColorTranslator.FromHtml("#9a2f2f");
        private static readonly Color TokenPenBlue = ColorTranslator.FromHtml("#2f6f9e");
    }
}
