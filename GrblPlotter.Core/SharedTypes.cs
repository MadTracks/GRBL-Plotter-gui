/*  Motorun uygulamayla paylastigi kucuk veri tipleri.
 *
 *  CodeMessageLevel: motor G-code yorumlarina bu isaretleri yaziyor, GUI ise
 *  editorde uzerine gelindiginde aciklama gostermek icin okuyor. Sabitlerin
 *  kendisi motorun urettigi cikti, o yuzden Core tarafinda. GUI/MainFormFCTB'deki
 *  CodeMessage sinifi burayi referans aliyor - tek kaynak.
 *
 *  DeviceSelection: UserControls/UserControl.cs icinde tanimliydi, ama motor 14
 *  yerde kullaniyor (hatch fill ve tekrar sayisi cihaza gore degisiyor). Saf enum,
 *  GUI'ye hicbir bagi yok.
 */

namespace GrblPlotter
{
    public static class CodeMessageLevel
    {
        public const string Attention = "Attention";
        public const string Warning = "Warning";
        public const string Error = "Error";
    }

    public enum DeviceSelection { Laser, Plotter, Router, Individual }

    /// <summary>
    /// Parlaklik tasiyan bir nokta. Goruntu ureteci tarama yolunu bunlarla kuruyor.
    ///
    /// Uygulamadan (MainFormObjects.cs) Core'a tasindi: motorun ihtiyaci olan bir tip
    /// uygulamada duramaz. Uygulama da kullanmaya devam ediyor - Core
    /// InternalsVisibleTo ile goruyor.
    /// </summary>
    internal struct ImgPoint
    {
        public double X;
        public double Y;
        public int brightnes;

        public ImgPoint(double x, double y, int z)
        { X = x; Y = y; brightnes = z; }

        public double DistanceTo(ImgPoint anotherPoint)
        {
            double distanceCodeX = X - anotherPoint.X;
            double distanceCodeY = Y - anotherPoint.Y;
            return System.Math.Sqrt(distanceCodeX * distanceCodeX + distanceCodeY * distanceCodeY);
        }
    }

    /// <summary>
    /// Bir gri tonun uretimde kullanilip kullanilmayacagi ve kac piksel tuttugu.
    /// Uygulamadan (GCodeFromImageMisc.cs) tasindi: goruntu ureteci okuyor.
    /// </summary>
    internal class GrayProp
    {
        public byte GrayVal { get; set; }
        public long Count { get; set; }
        public bool Use { get; set; }

        public GrayProp() { ResetToolProperties(); }

        public GrayProp(byte gray, long cnt)
        { GrayVal = gray; Count = cnt; Use = true; }

        public void ResetToolProperties()
        { GrayVal = 0; Use = true; Count = 0; }
    }
}
