/*  Aynı dosyayı aynı süreçte iki kez import etmek aynı G-code'u üretmeli.
 *
 *  BULGU (2026-08-26): üretmiyor. Kalem genişlikleri (PenWidth) statik
 *  ToolList.toolListArray'den geliyor (Graphic2GCode.cs:295 ->
 *  ToolList.GetToolDiameter) ve bu tablo import'lar arasında sıfırlanmıyor.
 *  MainFormLoadFile.cs:1604'te sıfırlama çağrısı yorum satırında duruyor:
 *
 *      if (Properties.Settings.Default.importGroupObjects)
 *      {
 *          //        ToolList.Init(" (StartConvert with GroupObjects)");
 *      }
 *
 *  Etkisi test kapsamının dışında da: uygulamada A dosyasını açıp ardından
 *  B'yi açmak, B'yi tek başına açmaktan farklı kalem genişlikleri verebilir.
 */

using Xunit;

namespace GrblPlotter.Tests
{
    public class IdempotencyTests
    {
        [Theory]
        [MemberData(nameof(Fixtures.AsTheoryData), MemberType = typeof(Fixtures))]
        public void Two_consecutive_imports_produce_identical_output(string fixture)
        {
            TestEnv.Reset();
            string first = ImportGoldenTests.Normalize(Import.Run(fixture));

            TestEnv.Reset();
            string second = ImportGoldenTests.Normalize(Import.Run(fixture));

            Assert.Equal(first, second);
        }
    }
}
