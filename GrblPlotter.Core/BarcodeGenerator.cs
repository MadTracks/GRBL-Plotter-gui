/*  Barkod ve QR kodundan G-code ureten motor.
 *
 *  METIN URETECIYLE AYNI KALIP: girdi duz bir nesne, cikti Graphic.GCode'da
 *  birikiyor. Kimin doldurdugu motorun umurunda degil - form da olur, web
 *  koprusu de.
 *
 *  KODLAMA BURADA DEGIL. Cizgi desenini (1D) ve kare gorseli (2D) ureten
 *  kutuphane uygulamada duruyor ve VENDORED kod (CLAUDE.md, degismez #3), yani
 *  tasinmiyor. Motor kodlanmis sonucu ALIYOR: 1D icin "1011001..." bit dizisi,
 *  2D icin hazir Bitmap. Boylece vendored koda hic dokunmadan sinir cizilmis
 *  oluyor.
 *
 *  AYARLAR ISTEK ICINDE, snapshot'tan okunmuyor: importBarcode1D* anahtarlari
 *  ImportSettings'te YOK (bakildi). Ayrica 1D bunlari ayardan, 2D ise ekrandaki
 *  kutulardan aliyordu; istege koymak ikisini ayni hale getiriyor ve test
 *  edilebilir kiliyor.
 */

using System.Drawing;
using System.Globalization;

/* Iki ad alaninda da Point var (System.Drawing ve System.Windows) ve ikisi de
 * gerekiyor: Bitmap birinden, Graphic'in bekledigi nokta tipi otekinden.
 * Takma ad belirsizligi kaldiriyor ve hangisinin kullanildigini gorunur yapiyor. */
using Point = System.Windows.Point;

namespace GrblPlotter
{
    /// <summary>Cizgi (1D) barkod uretiminin girdileri.</summary>
    internal sealed class Barcode1DRequest
    {
        /// <summary>Kodlanmis bit dizisi, ornegin "10110010". Kodlayici uygulamada.</summary>
        public string EncodedBits { get; set; } = "";

        /// <summary>Barkod turu - yalnizca basliga yaziliyor.</summary>
        public string BarcodeType { get; set; } = "";

        /// <summary>Kodlanan metin - baslik ve katman adi.</summary>
        public string Text { get; set; } = "";

        /// <summary>Cizgi yuksekligi (mm).</summary>
        public double Height { get; set; } = 10;

        /// <summary>Tarama araligi - en ince cizginin genisligi (mm).</summary>
        public double ScanGap { get; set; } = 0.25;

        /// <summary>Bir bitin kac tarama araligi genisliginde cizilecegi.</summary>
        public int LineWidth { get; set; } = 1;
    }

    /// <summary>QR (2D) uretiminin girdileri.</summary>
    internal sealed class Barcode2DRequest
    {
        /// <summary>Hazir QR gorseli. Siyah piksel = cizilecek alan.</summary>
        public Bitmap Image { get; set; }

        public string Text { get; set; } = "";

        /// <summary>Bir pikselin mm karsiligi.</summary>
        public double ScanGap { get; set; } = 0.25;

        /// <summary>Kodun etrafina cerceve cizilsin mi.</summary>
        public bool Border { get; set; }
    }

    internal static class BarcodeGenerator
    {
        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();

        /// <summary>
        /// Cizgi barkodu cizer. Sonuc <c>Graphic.GCode</c> icinde birikir.
        /// </summary>
        /// <returns>Kodun toplam genisligi (mm) - arayuz kullaniciya gosteriyor.</returns>
        public static double Create1D(Barcode1DRequest request)
        {
            if (request == null || string.IsNullOrEmpty(request.EncodedBits))
                return 0;

            double scanGap = request.ScanGap;
            int xwidth = request.LineWidth;
            double width = scanGap * xwidth * request.EncodedBits.Length;

            Begin("Barcode", request.BarcodeType, request.Text, scanGap,
                  string.Format(CultureInfo.InvariantCulture,
                                " Barcode type :{0} ", request.BarcodeType),
                  string.Format(CultureInfo.InvariantCulture,
                                " Barcode width:{0} height:{1}", width, request.Height));

            Logger.Trace(CultureInfo.InvariantCulture,
                "Create1D scanGap:{0} factor:{1} bits:{2} width:{3}",
                scanGap, xwidth, request.EncodedBits.Length, width);

            /* Cizim serpantin: kalem yukari-asagi gidip gelerek her bit'i
             * dolduruyor, boylece ardisik siyah bitler arasinda kalem
             * kaldirilmiyor. lastUp o yonu, last1 ise onceki bit'in dolu olup
             * olmadigini tutuyor.
             *
             * DAL YAPISI BIREBIR KORUNDU. Bunlar ternary'ye indirilebilir ve
             * daha kisa okunur, ama bu bir TASIMA: bu ureteci kapsayan hicbir
             * test yok, yani "ayni sey" iddiasini olcecek bir sey de yok.
             * Once golden gelsin, sadelestirme sonra. */
            string code = request.EncodedBits;
            double height = request.Height;
            bool last1 = false;
            bool lastUp = false;
            double xpos = 0;

            for (int pos = 0; pos < code.Length; pos++)
            {
                if (code[pos] == '1')
                {
                    if (!last1)
                    {
                        if (!lastUp)
                            Graphic.StartPath(new Point(xpos, 0));
                        else
                            Graphic.StartPath(new Point(xpos, height));
                    }
                    else
                    {
                        if (!lastUp)
                            Graphic.AddLine(new Point(xpos, 0));
                        else
                            Graphic.AddLine(new Point(xpos, height));
                    }
                    for (int i = 0; i < xwidth; i++)
                    {
                        if (i > 0)
                        {
                            if (!lastUp)
                                Graphic.AddLine(new Point(xpos, 0));        // dikeyleri birlestir
                            else
                                Graphic.AddLine(new Point(xpos, height));
                        }
                        if (!lastUp)
                            Graphic.AddLine(new Point(xpos, height));       // yukari
                        else
                            Graphic.AddLine(new Point(xpos, 0));            // asagi

                        xpos += scanGap;
                        lastUp = !lastUp;
                    }
                    last1 = true;
                }
                else
                {
                    if (last1)
                        Graphic.StopPath();
                    xpos += scanGap * xwidth;
                    last1 = false;
                }
            }

            Graphic.CreateGCode();          // sonuc Graphic.GCode icinde
            return width;
        }

        /// <summary>
        /// QR kodunu cizer. Sonuc <c>Graphic.GCode</c> icinde birikir.
        /// </summary>
        /// <returns>Kodun toplam genisligi (mm).</returns>
        public static double Create2D(Barcode2DRequest request)
        {
            if (request == null || request.Image == null)
                return 0;

            Bitmap image = request.Image;
            double scanGap = request.ScanGap;
            double width = scanGap * image.Width;

            Begin("QR-Code", "QR-Code", request.Text, scanGap,
                  string.Format(CultureInfo.InvariantCulture, " QR-Code text :{0} ", request.Text),
                  string.Format(CultureInfo.InvariantCulture, " Barcode width:{0} ", width));

            Logger.Trace(CultureInfo.InvariantCulture,
                "Create2D scanGap:{0} QR width:{1}", scanGap, image.Width);

            /* Sutun sutun, yukari-asagi donerek taraniyor (boustrophedon):
             * her sutunun sonunda yon degisiyor, boylece kalem sutun basina
             * geri donmek zorunda kalmiyor. */
            bool lastWasBlack = false;
            int xi = 0, yi = 0;
            while (xi < image.Width)
            {
                while (yi < image.Height)
                {
                    CheckPixel(image, xi, yi, true, scanGap, ref lastWasBlack);
                    yi++;
                }
                yi--; xi++;
                while ((yi >= 0) && (xi < image.Width))
                {
                    CheckPixel(image, xi, yi, false, scanGap, ref lastWasBlack);
                    yi--;
                }
                yi++; xi++;
            }

            if (request.Border)
            {
                double min = -scanGap;                              // hem sol hem alt kenar
                double right = scanGap * (image.Width + 1);
                double top = scanGap * (image.Height + 1);

                Graphic.StartPath(new Point(min, min));
                Graphic.AddLine(new Point(min, top));
                Graphic.AddLine(new Point(right, top));
                Graphic.AddLine(new Point(right, min));
                Graphic.AddLine(new Point(min, min));
                Graphic.StopPath();
            }

            Graphic.CreateGCode();          // sonuc Graphic.GCode icinde
            return width;
        }

        /// <summary>
        /// Iki uretecin de ayni sekilde yaptigi hazirlik.
        ///
        /// NOT: kalem genisligi yazilirken eskiden .Replace(',', '.') vardi.
        /// Olu koddu - bicimlendirme zaten InvariantCulture ile yapiliyor ve
        /// virgul uretmiyor. Kultur duzeltmesinden kalmis, dusuruldu.
        /// </summary>
        private static void Begin(string type, string geometry, string layer,
                                  double scanGap, string headerText, string headerSize)
        {
            Graphic.CleanUp();
            Graphic.Init(Graphic.SourceType.Barcode, "", null, null);
            Graphic.graphicInformation.ResetOptions(false);
            Graphic.graphicInformation.SetGroup(Graphic.GroupOption.ByType, Graphic.SortOption.none);

            Graphic.SetHeaderInfo(headerText);
            Graphic.SetHeaderInfo(headerSize);
            Graphic.SetType(type);
            Graphic.SetLayer(layer);
            Graphic.SetPenColor("black");
            Graphic.SetPenWidth(scanGap.ToString(CultureInfo.InvariantCulture));
            Graphic.SetGeometry(geometry);
        }

        /// <summary>
        /// Bir pikseli inceler ve siyahtan beyaza gecerken yolu kapatir.
        /// <paramref name="lastWasBlack"/> tarama boyunca tasindigi icin ref.
        /// </summary>
        private static void CheckPixel(Bitmap image, int xp, int yp, bool goUp,
                                       double factor, ref bool lastWasBlack)
        {
            int ycnc = image.Height - yp;               // dikey cevirme
            int dir = goUp ? 0 : -1;
            bool isBlack = image.GetPixel(xp, yp).GetBrightness() < 0.5;

            if (isBlack)
            {
                if (!lastWasBlack)
                    Graphic.StartPath(new Point(factor * xp, factor * (ycnc + dir)));
                lastWasBlack = true;
            }
            else
            {
                if (lastWasBlack)
                {
                    Graphic.AddLine(new Point(factor * xp, factor * (ycnc + dir)));
                    Graphic.StopPath();
                }
                lastWasBlack = false;
            }
        }
    }
}
