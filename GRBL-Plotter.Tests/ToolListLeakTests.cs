/*  ToolList sızıntısı — ve ÜRETİLEMEDİ.
 *
 *  CLAUDE.md "kalem genişlikleri import'lar arasında sızıyor, uygulamada hâlâ
 *  düzeltilmedi" diyor. Düzeltmeye girişmeden önce hatayı üretmeye çalıştım.
 *  Üretemedim.
 *
 *  ÖLÇÜLEN: sıfırlama olmadan iki farklı dosya arka arkaya import edildiğinde
 *  ToolList.toolListArray 1 -> 1; büyümüyor. İkinci dosyanın çıktısı, tek başına
 *  import edildiğindekiyle birebir aynı. Denenen koşullar:
 *
 *      varsayılan ayarlar
 *      + importGraphicHatchFillEnable
 *      + importGroupObjects
 *      + DeviceProfile.ApplyToolList = false   (Add'in tek çalıştığı hâl)
 *
 *  SIZINTININ ANLATILAN MEKANİZMASI: GraphicGenerateHatchFill.cs:128 dolgu rengi
 *  başına listeye sentetik bir kalem ekliyor. O satıra bu fixture'larla
 *  ULAŞILAMADI - ekleme yalnızca kapalı ve dolgulu yollarda, belirli gruplama
 *  seçenekleriyle çalışıyor.
 *
 *  SINIR: iki SVG denendi, 28 fixture'ın tamamı değil. "Hata yok" DEMİYORUM;
 *  "bu koşullarda üremiyor" diyorum. Testler bu yüzden duruyor: bir gün üremeye
 *  başlarsa yakalasınlar.
 *
 *  IdempotencyTests aynı dosyayı iki kez import ediyor ama ARALARINDA
 *  TestEnv.Reset() çağırıyor - yani sızıntının olmadığı bir dünyayı ölçüyor.
 *  Buradakiler sıfırlamıyor: uygulamanın gerçekten yaptığı şey bu.
 */

using Xunit;

namespace GrblPlotter.Tests
{
    public class ToolListLeakTests
    {
        /// <summary>
        /// Araç listesi import'lar arasında BÜYÜMEMELİ.
        ///
        /// GraphicGenerateHatchFill.cs:128 dolgu rengi başına listeye sentetik
        /// bir kalem ekliyor (yalnızca araç tablosu uygulanmıyorken) ve kimse
        /// çıkarmıyor. Uygulamada A dosyasını açıp B'yi açmak, B'nin import'unu
        /// A'nın renkleriyle dolu bir listeyle karşılaştırıyor.
        /// </summary>
        [Fact]
        public void Tool_list_does_not_grow_across_imports()
        {
            TestEnv.Reset();
            EnableHatchFill();

            Import.Run("graphic_grbl_4colors.svg");
            int afterFirst = ToolList.toolListArray.Count;

            Import.Run("graphic_grbl_5colors.svg");
            int afterSecond = ToolList.toolListArray.Count;

            Assert.True(afterSecond <= afterFirst,
                $"araç listesi import'lar arasında büyüdü: {afterFirst} -> {afterSecond}");
        }

        /// <summary>
        /// Bir dosyanın çıktısı, ONDAN ÖNCE başka bir dosya açılmış olmasından
        /// ETKİLENMEMELİ. Bu, sızıntının kullanıcıya ulaşan hâli: aynı dosya,
        /// aynı ayarlar, farklı kalem genişliği.
        /// </summary>
        [Fact]
        public void Output_does_not_depend_on_the_previously_imported_file()
        {
            TestEnv.Reset();
            EnableHatchFill();
            string alone = ImportGoldenTests.Normalize(Import.Run("graphic_grbl_5colors.svg"));

            TestEnv.Reset();
            EnableHatchFill();
            Import.Run("graphic_grbl_4colors.svg");
            string afterOther = ImportGoldenTests.Normalize(Import.Run("graphic_grbl_5colors.svg"));

            Assert.Equal(alone, afterOther);
        }

        /// <summary>
        /// Sızıntının KOŞULU: dolgu tarama açık ve araç tablosu uygulanmıyor.
        /// İkisi birden olmadan GraphicGenerateHatchFill listeye hiçbir şey
        /// eklemiyor - ilk deneme tam bu yüzden hatayı üretemedi.
        /// </summary>
        private static void EnableHatchFill()
        {
            Properties.Settings.Default.importGraphicHatchFillEnable = true;
            Properties.Settings.Default.importGroupObjects = true;
            Properties.Settings.Default.importGCToolListUse = false;
            DeviceProfile.ApplyToolList = false;
            ImportSettings.Refresh();
        }    }
}
