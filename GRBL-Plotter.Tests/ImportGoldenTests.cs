/*  Golden-file testleri: import motorunun çıktısını dondurur.
 *
 *  Kapsam sınırı: MainForm.StartConvert() test edilemiyor (Application.DoEvents,
 *  StatusStripSet, UseCaseDialog gibi UI çağrıları içeriyor). Seam bir kat aşağıda:
 *  GCodeFrom*.ConvertFromFile() -> Graphic.Init/CreateGCode -> Graphic.GCode.
 *  Faz 2'de orkestrasyon Core'a taşındıkça kapsam kendiliğinden büyüyecek.
 */

using System;
using System.IO;
using System.Text.RegularExpressions;
using Xunit;

namespace GrblPlotter.Tests
{
    public class ImportGoldenTests
    {
        [Theory]
        [MemberData(nameof(Fixtures.AsTheoryData), MemberType = typeof(Fixtures))]
        public void Import_matches_golden(string fixture)
        {
            TestEnv.Reset();

            string actual = Normalize(Import.Run(fixture));
            Assert.Equal(ReadOrCreateGolden(fixture, actual), actual);
        }

        /// <summary>
        /// Golden dosya yolu. Uzantı parametrik: import golden'ları G-code olduğu için
        /// .nc, seri protokol golden'ları durum görüntüsü olduğu için .txt kullanıyor.
        /// </summary>
        internal static string GoldenPathFor(string fixture, string ext = ".nc")
        {
            return Path.Combine(TestEnv.GoldenDir, fixture + ext);
        }

        /// <summary>
        /// Golden dosyayı okur. Yoksa (ya da GRBLPLOTTER_UPDATE_GOLDEN=1 ise)
        /// üretip testi düşürür - üretilen çıktı gözden geçirilmeden yeşil sayılmasın.
        /// </summary>
        internal static string ReadOrCreateGolden(string fixture, string actual, string ext = ".nc")
        {
            string goldenPath = GoldenPathFor(fixture, ext);

            if (TestEnv.UpdateGolden || !File.Exists(goldenPath))
            {
                Directory.CreateDirectory(TestEnv.GoldenDir);
                File.WriteAllText(goldenPath, actual);
                Assert.Fail("Golden dosya üretildi: " + goldenPath +
                            Environment.NewLine +
                            "İçeriği gözden geçirip commit'le, sonra testi tekrar çalıştır.");
            }

            // Golden da normalize'dan geçiriliyor: git'in satır sonu dönüşümü
            // sahte fark üretmesin.
            return Normalize(File.ReadAllText(goldenPath));
        }

        /// <summary>
        /// Çalıştırmadan çalıştırmaya değişen alanları sabitler.
        /// Buradan geçen her şey gerçek bir davranış farkı sayılır, o yüzden
        /// listeyi dar tut - fazla normalize etmek testi körleştirir.
        /// </summary>
        internal static string Normalize(string gcode)
        {
            if (gcode == null) return "";

            string s = gcode.Replace("\r\n", "\n").Replace("\r", "\n");

            // ( Source: D:\...\data\examples\x.svg )  -> makineye göre değişir
            s = s.Replace(TestEnv.RepoRoot, "<REPO>");

            // ( SVG import by GRBL-Plotter 18.6.0-release-26329-109 )
            s = Regex.Replace(s, "GRBL-Plotter [0-9][^ )]*", "GRBL-Plotter <VERSION>");

            // ( Conv. time : 00:00:00.0004170 ) -> her çalıştırmada farklı.
            // ( Duration ca. : 00:01:20 h:m:s ) kesirsiz ve yol uzunluğundan
            // hesaplanıyor; deterministik, bu yüzden KORUNUYOR.
            s = Regex.Replace(s, "[0-9]{2}:[0-9]{2}:[0-9]{2}[.][0-9]+", "<ELAPSED>");

            // Olası ISO tarih damgaları
            s = Regex.Replace(s, "[0-9]{4}-[0-9]{2}-[0-9]{2}[ T][0-9]{2}:[0-9]{2}(:[0-9]{2})?", "<DATETIME>");

            return s;
        }
    }

    /// <summary>Uzantıya göre doğru importer'a yönlendirir.</summary>
    internal static class Import
    {
        public static string Run(string fixtureName)
        {
            string path = TestEnv.ResolveFixture(fixtureName);

            // Uzantı eşlemesi MainFormLoadFile.cs:125-131'deki listelerle aynı olmalı.
            bool ok;
            switch (Path.GetExtension(path).ToLowerInvariant())
            {
                case ".svg": ok = GCodeFromSvg.ConvertFromFile(path, null, null); break;
                case ".dxf": ok = GCodeFromDxf.ConvertFromFile(path, null, null); break;
                case ".csv":
                case ".dat": ok = GCodeFromCsv.ConvertFromFile(path, null, null); break;
                case ".plt":
                case ".hpgl": ok = GCodeFromHpgl.ConvertFromFile(path, null, null); break;
                case ".gbr":
                case ".ger": ok = GCodeFromGerber.ConvertFromFile(path, null, null); break;
                case ".drl":
                case ".drd": ok = GCodeFromDrill.ConvertFromFile(path, null, null); break;
                case ".pdn-json": ok = GCodeFromPDNJson.ConvertFromFile(path, null, null); break;
                default:
                    throw new NotSupportedException("Desteklenmeyen fixture uzantısı: " + fixtureName);
            }

            Assert.True(ok, "Import false döndü: " + fixtureName);
            return Graphic.GCode?.ToString();
        }
    }
}
