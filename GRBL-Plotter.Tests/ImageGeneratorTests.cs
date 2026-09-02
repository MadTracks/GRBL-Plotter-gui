/*  Görüntü üretecinin çıktısını donduran testler.
 *
 *  NEDEN ŞİMDİ: 1.810 satır Core'a taşındı ve o kod bir kez bile ÇALIŞTIRILMADI -
 *  yalnızca derlendi. Metin, barkod ve şekilde her taşımadan sonra golden yazıldı;
 *  burada o boşluk açık kalmıştı. Derlenmek çalışmak demek değil.
 *
 *  GÖRÜNTÜ TESTTE ÜRETİLİYOR: gerçek bir fotoğraf deterministik değil (kodlayıcı
 *  sürümü, renk profili). Küçük ve elle kurulmuş bir desen hem tekrarlanabilir hem
 *  de golden'ı okunabilir tutuyor.
 */

using System.Drawing;
using System.Text.RegularExpressions;
using Xunit;

namespace GrblPlotter.Tests
{
    public class ImageGeneratorTests
    {
        /// <summary>
        /// Basit bir gri tonlama deseni. Köşegen bantlar, çünkü düz renk
        /// tarama mantığını hiç çalıştırmazdı - her piksel aynı olurdu.
        /// </summary>
        private static Bitmap Pattern(int size)
        {
            Bitmap image = new Bitmap(size, size);
            for (int x = 0; x < size; x++)
                for (int y = 0; y < size; y++)
                {
                    int v = ((x + y) % 4) * 80;
                    if (v > 255) v = 255;
                    image.SetPixel(x, y, Color.FromArgb(v, v, v));
                }
            return image;
        }

        /// <summary>
        /// Her pikselin hangi araca düştüğü. Uygulamada bunu renk analizi dolduruyor
        /// (GenerateResultImageGray); motor hazır bekliyor ve doldurulmamışsa
        /// SetColorMap ilk pikselde null'a düşüyor - taşımadan sonra ilk çalıştırmada
        /// bulundu.
        /// </summary>
        private static short[,] ToolMap(int size)
        {
            short[,] map = new short[size, size];
            for (int x = 0; x < size; x++)
                for (int y = 0; y < size; y++)
                    map[x, y] = (short)((x + y) % 4);
            return map;
        }

        /// <summary>
        /// Gri değer haritası. Motor bunu 0..255 arasında indeksliyor, yani listenin
        /// TAM 256 girişi olmalı - eksikse ConvertColorMapBW aralık dışına düşüyor.
        /// Uygulamada renk analizi böyle kuruyor; testin de aynısını yapması gerekiyor.
        /// </summary>
        private static System.Collections.Generic.List<GrayProp> GrayMap()
        {
            var map = new System.Collections.Generic.List<GrayProp>();
            for (int i = 0; i <= 255; i++)
                map.Add(new GrayProp((byte)i, 1));
            return map;
        }

        private static ImageGeneratorRequest Basic(Bitmap image)
        {
            return new ImageGeneratorRequest
            {
                GrayValueMap = GrayMap(),
                OriginalImage = image,
                AdjustedImage = image,
                ResultImage = image,
                ResultToolNrArray = ToolMap(image.Width),
                ResoDesiredX = 0.5m,
                ResoDesiredY = 0.5m,
                PixelCount = image.Width * image.Height,
                ZTop = 0,
                ZBottom = -1,
                STop = 1000,
                SBottom = 0,
                StartGrayS = true,
                Outline = true,
                Fill = true,
                EngravingPattern1 = true,
                LaserOnly = true
            };
        }

        private static string Code()
        {
            return ImportGoldenTests.Normalize(ImageGenerator.ImageGCode);
        }

        [Fact]
        public void Horizontal_scan_matches_golden()
        {
            TestEnv.Reset();

            using (Bitmap image = Pattern(8))
                ImageGenerator.GenerateHorizontal(Basic(image), false, false);

            string actual = Code();
            Assert.NotEmpty(actual);
            Assert.Equal(ImportGoldenTests.ReadOrCreateGolden("image_horizontal", actual), actual);
        }

        [Fact]
        public void Height_scan_matches_golden()
        {
            TestEnv.Reset();

            using (Bitmap image = Pattern(8))
            {
                /* Kabartma yolu yatay taramadan BAŞKA alanları okuyor: ResoX/Y ile
                 * Width/Height. Varsayılanlarıyla bırakınca çıktı boş kalıyordu -
                 * testi kurarken görüldü, motorun hatası değil. */
                ImageGeneratorRequest relief = Basic(image);
                relief.ResoX = relief.ResoY = 0.5m;      // piksel başına mm
                relief.Width = relief.Height = 4;        // 8 piksel x 0.5 mm
                relief.StartGrayZ = true;                // gri değer Z eksenine
                relief.StartGrayS = false;
                relief.LaserOnly = false;
                relief.EngravingLine = true;             // yatay tarama kapisi
                ImageGenerator.GenerateHeight(relief, false);
            }

            string actual = Code();
            Assert.NotEmpty(actual);
            Assert.Equal(ImportGoldenTests.ReadOrCreateGolden("image_height", actual), actual);
        }

        /// <summary>
        /// Çözünürlük çıktının ölçeğini belirliyor. Aynı kalırsa piksel-mm çevrimi
        /// hiç uygulanmıyor demektir ve bu ancak koordinatlara bakarak görülür.
        /// </summary>
        [Fact]
        public void Resolution_scales_the_output()
        {
            TestEnv.Reset();
            using (Bitmap image = Pattern(8))
            {
                ImageGeneratorRequest fine = Basic(image);
                fine.ResoDesiredX = fine.ResoDesiredY = 0.25m;
                ImageGenerator.GenerateHorizontal(fine, false, false);
            }
            string small = Code();

            TestEnv.Reset();
            using (Bitmap image = Pattern(8))
            {
                ImageGeneratorRequest coarse = Basic(image);
                coarse.ResoDesiredX = coarse.ResoDesiredY = 1.0m;
                ImageGenerator.GenerateHorizontal(coarse, false, false);
            }

            Assert.NotEqual(small, Code());
        }

        /// <summary>
        /// KÖPRÜNÜN YAPTIĞI SIRAYI olduğu gibi koşturur: düzeltmeler → araç
        /// haritası → üretim.
        ///
        /// Neden ayrı bir test: diğerleri ResultToolNrArray'i ELLE dolduruyor, yani
        /// motorun adımlarını tek tek ölçüyorlar, aralarındaki sırayı değil. Web
        /// ekranı ilk denendiğinde tam bu boşluktan iki hata çıktı — ortadaki adım
        /// atlanmıştı ve Colors.ExceptionColor hiç kurulmuyordu. İkisi de derlendi,
        /// ikisi de testten geçti, ikisi de kullanıcının elinde patladı.
        ///
        /// Bu test hiçbir ara sonucu elle doldurmuyor: elinde yalnızca bir görüntü
        /// olan bir çağıranı taklit ediyor.
        /// </summary>
        [Fact]
        public void Bridge_pipeline_runs_end_to_end()
        {
            TestEnv.Reset();

            using (Bitmap image = Pattern(32))
            {
                ImageGeneratorRequest request = new ImageGeneratorRequest
                {
                    OriginalImage = image,
                    AdjustedImage = image,
                    ResultImage = image,
                    PixelCount = image.Width * image.Height,

                    Width = 16,
                    Height = 16,
                    ResoX = 0.5m,
                    ResoY = 0.5m,
                    ResoDesiredX = 0.5m,
                    ResoDesiredY = 0.5m,

                    Grayscale = true,
                    MaxColors = 16,
                    MaxColorsMin = 2,
                    MaxColorsMax = 256,

                    STop = 1000,
                    SBottom = 0,
                    StartGrayS = true,
                    LaserOnly = true,
                    EngravingLine = true,
                    EngravingPattern1 = true,
                    Outline = true,
                    Fill = true,

                    GrayValueMap = GrayMap()
                };

                // 1) renk düzeltmeleri
                ImageGenerator.Preprocess(request, "test");

                // 2) araç haritası - ATLANIRSA üretim ilk pikselde null'a düşer
                short[,] toolMap = null;
                ImageGenerator.GenerateResultImageGray(ref toolMap);

                request.ResultImage = ImageGenerator.ResultImage;
                request.AdjustedImage = ImageGenerator.AdjustedImage;
                request.ResultToolNrArray = toolMap ?? ImageGenerator.ResultToolNrArray;

                Assert.NotNull(request.ResultToolNrArray);

                // 3) üretim
                ImageGenerator.GenerateHorizontal(request, false, false);
            }

            string actual = Code();
            Assert.NotEmpty(actual);
            Assert.Contains("G", actual);
        }

        /// <summary>Görüntü yoksa üretim yapılmamalı, çökmemeli.</summary>
        [Fact]
        public void Missing_image_is_survivable()
        {
            TestEnv.Reset();
            ImageGeneratorRequest empty = new ImageGeneratorRequest();
            empty.ResultImage = null;

            ImageGenerator.GenerateHorizontal(empty, false, false);      // patlamamali
        }

        /// <summary>
        /// tr-TR altında koordinatlarda virgül olmamalı. Görüntü üreteci de
        /// diğerleri gibi sonda Replace(',', '.') yamasına dayanıyor
        /// (CLAUDE.md, değişmez #4).
        /// </summary>
        [Fact]
        public void Decimal_point_survives_turkish_culture()
        {
            TestEnv.Reset("tr-TR");

            using (Bitmap image = Pattern(8))
                ImageGenerator.GenerateHorizontal(Basic(image), false, false);

            foreach (string line in Code().Split('\n'))
            {
                if (Regex.IsMatch(line, @"^G[0-9]"))
                    Assert.DoesNotContain(",", line);
            }
        }
    }
}
