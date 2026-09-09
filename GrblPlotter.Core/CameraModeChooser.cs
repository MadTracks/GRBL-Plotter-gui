/*  Kamera kipi (cozunurluk) secimi - SAF kisim.
 *
 *  NEDEN VAR: bu kural bir kez yanlisti ve belirtisi "siyah ekran"di, hata
 *  mesaji degil. Eski kod cozunurlugu yalnizca genisligi TAM istenen degere
 *  esit bir kip bulursa atiyordu; bulamazsa hic atamiyordu. Atanmamis
 *  VideoResolution "varsayilani kullan" demek DEGIL - AForge'un cihazi hic
 *  kare uretmiyor.
 *
 *  OLCULDU (2026-09-09, OBS Virtual Camera, 6 saniye):
 *      cozunurluk atanmadi   ->   0 kare
 *      en yakina dusuldu     -> 174 kare  (~29 fps)
 *  Ikisinde de VideoSourceError tetiklenmedi, yani hata sessiz.
 *
 *  BURADA OLMAYAN, BILEREK: AForge tipleri. Cagiran VideoCapabilities
 *  dizisinden genislikleri cikarip veriyor. Boylece kural Core'da test
 *  edilebiliyor ve AForge degistirildiginde bu dosyaya dokunulmuyor.
 */

using System;

namespace GrblPlotter
{
    internal static class CameraModeChooser
    {
        /// <summary>
        /// Istenen genislige en yakin kipin dizinini dondurur. Tam eslesme
        /// varsa fark 0 olacagi icin eski davranis aynen korunur.
        /// Kip yoksa -1 - cagiran o zaman atama YAPMAMALI, cunku atacak bir sey yok.
        /// </summary>
        internal static int PickClosestWidth(int[] widths, int wanted)
        {
            if (widths == null || widths.Length == 0)
                return -1;

            int best = 0;
            for (int i = 1; i < widths.Length; i++)
            {
                /* Kesin kucukluk: esitlikte ILK kip kazaniyor. Cihazlar kip
                 * listesini genelde tercih sirasiyla veriyor, yani esit uzaklikta
                 * once geleni secmek cihazin tercihine uymak demek. */
                if (Math.Abs(widths[i] - wanted) < Math.Abs(widths[best] - wanted))
                    best = i;
            }
            return best;
        }
    }
}
