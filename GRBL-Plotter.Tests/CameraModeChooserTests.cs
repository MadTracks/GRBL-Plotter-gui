/*  Kamera kip secimi - GERCEKTEN OLAN bir hatanin nobetcisi.
 *
 *  Belirti: kamera penceresinde hicbir goruntu yok, log temiz, hata kutusu yok.
 *  Sebep: cozunurluk yalnizca genisligi tam 640 olan bir kip bulunursa
 *  atanıyordu. OBS Virtual Camera tek kip bildiriyor - 1920x1080 - yani atama
 *  hic yapilmiyordu ve atanmamis cihaz kare uretmiyor.
 *
 *  Bu OBS'e ozel degil: 640 genisliginde kip sunmayan her kamera ayni sekilde
 *  kararirdi. Cogu modern webcam 1280'den basliyor.
 *
 *  SINIR: bu testler SECIM KURALINI olcuyor, kamerayi degil. "Atanan kip
 *  gercekten kare uretiyor mu" sorusu ancak cihazla olculur ve olculdu
 *  (0 kare -> 174 kare); o olcum burada tekrarlanamaz.
 */

using Xunit;

namespace GrblPlotter.Tests
{
    public class CameraModeChooserTests
    {
        /// <summary>
        /// Asil hata buydu: tam eslesme YOKKEN eski kod hicbir sey secmiyordu.
        /// Tek kipli bir cihazda o kip secilmeli.
        /// </summary>
        [Fact]
        public void Falls_back_when_nothing_matches_exactly()
        {
            Assert.Equal(0, CameraModeChooser.PickClosestWidth(new[] { 1920 }, 640));
        }

        [Fact]
        public void Exact_match_still_wins()
        {
            Assert.Equal(1, CameraModeChooser.PickClosestWidth(new[] { 1920, 640, 1280 }, 640));
        }

        [Fact]
        public void Picks_the_nearest_of_several()
        {
            Assert.Equal(1, CameraModeChooser.PickClosestWidth(new[] { 1920, 800, 1280 }, 640));
        }

        /// <summary>
        /// Esit uzaklikta ILK kip: cihazlar kip listesini tercih sirasiyla
        /// veriyor, yani beraberlikte cihazin tercihine uyuyoruz.
        /// </summary>
        [Fact]
        public void Ties_keep_the_first_mode()
        {
            Assert.Equal(0, CameraModeChooser.PickClosestWidth(new[] { 320, 960 }, 640));
        }

        /// <summary>
        /// Kip yoksa secilecek bir sey de yok. -1 "atama yapma" demek;
        /// 0 dondurmek cagiranı olmayan bir diziye indekslemeye iterdi.
        /// </summary>
        [Theory]
        [InlineData(null)]
        [InlineData(new int[0])]
        public void No_modes_means_no_choice(int[] widths)
        {
            Assert.Equal(-1, CameraModeChooser.PickClosestWidth(widths, 640));
        }
    }
}
