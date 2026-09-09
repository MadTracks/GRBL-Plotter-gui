/*  Ayarlarda metin olarak saklanan sayilar - GERCEKTEN OLAN bir hatanin nobetcisi.
 *
 *  Kamera sekil on ayarlari "Paper|0|100|...|0.5|1|" gibi tek bir dizgede
 *  saklaniyor. Hem yazan hem okuyan taraf kultursuzdu ve tr-TR altinda nokta
 *  BINLIK ayraci sayiliyor:
 *
 *      Convert.ToDecimal("0.5")  ->  5      (10 kat)
 *      Convert.ToDecimal("2.0")  -> 20      (10 kat)
 *
 *  Bu degerler ShapeDetector'un MinAcceptableDistortion ve
 *  RelativeDistortionLimit alanlarina gidiyor. Esik 10 kat gevseyince
 *  dedektor neredeyse her seyi daire sayar - ve bu, makineyi konumlandiran
 *  bir ozellik. Hata mesaji yok, sadece yanlis sonuc.
 *
 *  Deponun 4 numarali degismezi (CLAUDE.md): sayi ayristirmasinda her zaman
 *  InvariantCulture. Matkap dosyasinda 1 mm'lik deligi 10 metre yapan hata
 *  ile ayni sinif.
 */

using System.Globalization;
using System.Threading;
using Xunit;

namespace GrblPlotter.Tests
{
    public class StoredNumberTests
    {
        /// <summary>
        /// Testin kendisi kulturden etkilenmemeli: iddia edilen sey zaten
        /// "hangi kulturde olursak olalim ayni sonuc".
        /// </summary>
        private static void InCulture(string name, System.Action body)
        {
            CultureInfo before = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo(name);
                body();
            }
            finally { Thread.CurrentThread.CurrentCulture = before; }
        }

        /// <summary>
        /// Asil hata buydu. "0.5" tr-TR altinda 5 okunuyordu - uygulamanin
        /// KENDI fabrika on ayarlari ("Paper", "PCB", "Wood") bu bicimde.
        /// </summary>
        [Theory]
        [InlineData("tr-TR")]
        [InlineData("en-US")]
        [InlineData("de-DE")]
        public void Dot_is_the_decimal_mark_in_every_culture(string culture)
        {
            InCulture(culture, () =>
            {
                Assert.True(StoredNumber.TryParse("0.5", out decimal half));
                Assert.Equal(0.5m, half);

                Assert.True(StoredNumber.TryParse("2.0", out decimal two));
                Assert.Equal(2.0m, two);
            });
        }

        /// <summary>
        /// Eski surum Turkce arayuzle kaydettiyse dizgede "0,5" var. Duz
        /// invariant'a gecmek onu HATA ATMADAN 5 okurdu - yani duzeltme eski
        /// kullanicinin ayarini ayni sekilde bozardi. Bu yuzden virgul de
        /// ondalik ayraci kabul ediliyor.
        /// </summary>
        [Fact]
        public void Comma_from_an_older_localised_save_still_reads()
        {
            Assert.True(StoredNumber.TryParse("0,5", out decimal value));
            Assert.Equal(0.5m, value);
        }

        /// <summary>
        /// Ikisi birden varsa gruplama yapilmis demektir ve hangisinin
        /// ondalik oldugu belirsiz. Tahmin etmek yerine reddediyoruz -
        /// cagiran eski degeri koruyor, sessizce 10 kat sapmiyor.
        /// </summary>
        [Theory]
        [InlineData("1.234,56")]
        [InlineData("1,234.56")]
        public void Ambiguous_grouping_is_refused(string text)
        {
            Assert.False(StoredNumber.TryParse(text, out _));
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData(null)]
        [InlineData("abc")]
        public void Rubbish_is_refused(string text)
        {
            Assert.False(StoredNumber.TryParse(text, out _));
        }

        [Fact]
        public void Negative_values_survive()
        {
            Assert.True(StoredNumber.TryParse("-1.25", out decimal value));
            Assert.Equal(-1.25m, value);
        }

        /// <summary>
        /// Yazma da dilden bagimsiz olmali, yoksa Turkce arayuzde kaydedilen
        /// on ayar Ingilizce arayuzde yanlis okunur - hatanin diger yuzu.
        /// </summary>
        [Theory]
        [InlineData("tr-TR")]
        [InlineData("en-US")]
        public void Format_always_writes_a_dot(string culture)
        {
            InCulture(culture, () => Assert.Equal("0.5", StoredNumber.Format(0.5m)));
        }

        /// <summary>
        /// Gidip gelme: yazilan her zaman geri okunabilmeli.
        /// </summary>
        [Theory]
        [InlineData("tr-TR")]
        [InlineData("en-US")]
        public void Round_trip_holds(string culture)
        {
            InCulture(culture, () =>
            {
                Assert.True(StoredNumber.TryParse(StoredNumber.Format(0.5m), out decimal back));
                Assert.Equal(0.5m, back);
            });
        }

        [Theory]
        [InlineData("tr-TR")]
        [InlineData("en-US")]
        public void Integer_fields_are_invariant_too(string culture)
        {
            InCulture(culture, () =>
            {
                Assert.True(StoredNumber.TryParseInt("120", out int value));
                Assert.Equal(120, value);
                Assert.Equal("120", StoredNumber.Format(120));
            });
        }
    }
}
