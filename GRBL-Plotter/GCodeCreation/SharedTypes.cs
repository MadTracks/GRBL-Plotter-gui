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
}