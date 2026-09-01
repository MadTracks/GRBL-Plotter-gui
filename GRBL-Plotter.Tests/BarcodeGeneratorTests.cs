/*  Barkod üretecinin çıktısını donduran testler.
 *
 *  NEDEN ŞİMDİ: üretim GCodeFromBarcode formundan Core'a taşındı ve bu üreteci de
 *  hiçbir test kapsamıyordu. Taşırken çizim döngüsünü sadeleştirmeye kalkıştım -
 *  ternary'ye indirilebiliyordu - ama geri aldım: "aynı şey" iddiasını ölçecek bir
 *  şey yokken sadeleştirmek, taşımayı doğrulanamaz hale getirir. Golden önce gelir.
 *
 *  QR İÇİN GERÇEK KODLAYICI KULLANILMIYOR: kütüphane uygulamada ve vendored. Motor
 *  zaten hazır bir Bitmap alıyor, o yüzden testler kendi desenlerini kuruyor -
 *  deterministik ve kütüphaneden bağımsız.
 */

using System.Drawing;
using System.Globalization;
using Xunit;

namespace GrblPlotter.Tests
{
    public class BarcodeGeneratorTests
    {
        /// <summary>Bilinen bir 1D isteği. Testler yalnızca ölçtükleri alanı değiştiriyor.</summary>
        private static Barcode1DRequest Basic1D()
        {
            return new Barcode1DRequest
            {
                EncodedBits = "10110010111001",
                BarcodeType = "CODE128",
                Text = "GRBL",
                Height = 10,
                ScanGap = 0.25,
                LineWidth = 2
            };
        }

        /// <summary>
        /// Test için QR benzeri desen. Gerçek kodlayıcı gerekmiyor - motor
        /// piksellerin parlaklığına bakıyor, nereden geldiğine değil.
        /// </summary>
        private static Bitmap Pattern(int size)
        {
            Bitmap image = new Bitmap(size, size);
            for (int x = 0; x < size; x++)
                for (int y = 0; y < size; y++)
                    image.SetPixel(x, y, ((x + y) % 3 == 0) ? Color.Black : Color.White);
            return image;
        }

        private static string Code()
        {
            return ImportGoldenTests.Normalize(Graphic.GCode?.ToString());
        }

        [Fact]
        public void Barcode_1d_matches_golden()
        {
            TestEnv.Reset();

            double width = BarcodeGenerator.Create1D(Basic1D());

            // 14 bit x 2 kalinlik x 0.25 mm
            Assert.Equal(7.0, width, 6);

            string actual = Code();
            Assert.Equal(ImportGoldenTests.ReadOrCreateGolden("barcode_1d", actual), actual);
        }

        /// <summary>
        /// Çizgi kalınlığı gerçekten çizime yansımalı. Yalnızca genişlik hesabında
        /// kalsaydı G-code aynı çıkar ve hata sessiz olurdu.
        /// </summary>
        [Fact]
        public void Line_width_changes_the_drawing()
        {
            TestEnv.Reset();
            Barcode1DRequest thin = Basic1D();
            thin.LineWidth = 1;
            BarcodeGenerator.Create1D(thin);
            string narrow = Code();

            TestEnv.Reset();
            Barcode1DRequest thick = Basic1D();
            thick.LineWidth = 3;
            BarcodeGenerator.Create1D(thick);

            Assert.NotEqual(narrow, Code());
        }

        [Fact]
        public void Empty_code_produces_nothing()
        {
            TestEnv.Reset();
            Barcode1DRequest empty = Basic1D();
            empty.EncodedBits = "";

            Assert.Equal(0, BarcodeGenerator.Create1D(empty));
        }

        [Fact]
        public void Qr_matches_golden()
        {
            TestEnv.Reset();

            using (Bitmap image = Pattern(9))
            {
                double width = BarcodeGenerator.Create2D(new Barcode2DRequest
                {
                    Image = image,
                    Text = "GRBL",
                    ScanGap = 0.5
                });

                Assert.Equal(4.5, width, 6);
            }

            string actual = Code();
            Assert.Equal(ImportGoldenTests.ReadOrCreateGolden("barcode_qr", actual), actual);
        }

        /// <summary>Çerçeve seçeneği kodun etrafına dört kenar eklemeli.</summary>
        [Fact]
        public void Border_adds_geometry()
        {
            TestEnv.Reset();
            string plain, framed;

            using (Bitmap image = Pattern(9))
            {
                BarcodeGenerator.Create2D(new Barcode2DRequest { Image = image, ScanGap = 0.5 });
                plain = Code();

                TestEnv.Reset();
                BarcodeGenerator.Create2D(new Barcode2DRequest
                { Image = image, ScanGap = 0.5, Border = true });
                framed = Code();
            }

            Assert.NotEqual(plain, framed);
            Assert.True(framed.Length > plain.Length, "çerçeve çıktıyı büyütmeli");
        }

        [Fact]
        public void Missing_image_produces_nothing()
        {
            TestEnv.Reset();
            Assert.Equal(0, BarcodeGenerator.Create2D(new Barcode2DRequest { Image = null }));
        }

        /// <summary>
        /// tr-TR altında 0.25'lik tarama aralığı "0,25" olmamalı. Kalem genişliği
        /// Graphic'e METİN olarak geçiyor - virgüle dönerse ayrıştırma bozulur, ve
        /// üretilen koordinatlarda virgül GRBL'i kırar (CLAUDE.md, değişmez #4).
        /// </summary>
        [Fact]
        public void Decimal_point_survives_turkish_culture()
        {
            TestEnv.Reset("tr-TR");

            BarcodeGenerator.Create1D(Basic1D());
            string actual = Code();

            foreach (string line in actual.Split('\n'))
            {
                if (line.StartsWith("G"))
                    Assert.DoesNotContain(",", line);
            }

            // 0.25 -> "0.25", "0,25" degil
            Assert.Contains((0.25).ToString(CultureInfo.InvariantCulture), actual);
        }
    }
}
