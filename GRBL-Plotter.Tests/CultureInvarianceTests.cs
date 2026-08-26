/*  Import çıktısı UI diline göre değişmemeli.
 *
 *  Gerekçe: kod birkaç yerde CurrentCulture'ı UI diline eşitliyor, örn.
 *  GCodeFromShape.cs:106 -> new CultureInfo(Settings.Default.guiLanguage).
 *  tr-TR altında ondalık ayraç virgül olur; G-code'a "X10,5" yazılırsa GRBL kabul etmez.
 *
 *  Golden dosyalar en-US altında üretiliyor. Buradaki testler aynı fixture'ı tr-TR
 *  altında import edip aynı golden ile karşılaştırıyor. Test başına TEK import var:
 *  iki canlı import'u birbiriyle kıyaslasaydık, IdempotencyTests'te belgelenen
 *  ToolList sızıntısı bu testlere karışır ve kültür sinyalini bulandırırdı.
 */

using Xunit;

namespace GrblPlotter.Tests
{
    public class CultureInvarianceTests
    {
        [Theory]
        [MemberData(nameof(Fixtures.AsTheoryData), MemberType = typeof(Fixtures))]
        public void Output_under_tr_TR_matches_en_US_golden(string fixture)
        {
            TestEnv.Reset("tr-TR");

            string actual = ImportGoldenTests.Normalize(Import.Run(fixture));
            string golden = ImportGoldenTests.ReadOrCreateGolden(fixture, actual);

            Assert.Equal(golden, actual);
        }
    }
}
