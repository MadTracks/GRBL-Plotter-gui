/*  Motorun cizici icin urettigi yardimci geometri.
 *
 *  NEDEN BURADA: bu GraphicsPath MachineControl/GCode2DViewpaths.cs icinde
 *  VisuGCode.pathBackground olarak duruyordu ve motor ona 19 yerde YAZIYORDU -
 *  yani bagimlilik yonu Core -> GUI seklinde tersti. Icerigi ureten motor, o
 *  yuzden sahibi de motor olmali; cizici yalnizca okuyor.
 *
 *  Graphic.pathBackground ile KARISTIRMA - o ayri bir yol:
 *    Graphic.pathBackground  : dosenme (tiling) etkinken tum grafigin arka plani
 *    ImportVisuals.PathBackground : gelistirme/acinim gorselleri (cetvel cizgileri,
 *                                   olcu yazilari) - GraphicGenerateSpecial uretiyor
 *  Ikisinin sifirlanma yasam dongusu farkli, o yuzden birlestirilmediler.
 */

using System.Drawing.Drawing2D;

namespace GrblPlotter
{
    public static class ImportVisuals
    {
        /// <summary>
        /// Motorun urettigi ek arka plan geometrisi. VisuGCode ve MainFormPictureBox
        /// bunu cizmek icin okur, sifirlamasini da cizici tarafi yapar.
        /// </summary>
        public static GraphicsPath PathBackground = new GraphicsPath();
    }
}
