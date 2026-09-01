/*  Metin üretecinin çıktısını donduran golden testler.
 *
 *  NEDEN ŞİMDİ: üretim mantığı GCodeFromText formundan TextGenerator'a taşındı ve
 *  bundan sonra bir de web arayüzünden çağrılacak. Bu üreteci bugüne kadar HİÇBİR
 *  test kapsamıyordu - yani iki arayüzün aynı G-code'u ürettiğini kanıtlayacak bir
 *  ölçüm yoktu. Golden o ölçüm.
 *
 *  NEDEN YALNIZCA HERSHEY: vektör fontları depoda gömülü, her makinede aynı. Windows
 *  sistem fontu yolu ise kurulu fontlara bağlı - aynı istek başka bir makinede başka
 *  G-code üretir, yani dondurulamaz. O yol elle doğrulanacak.
 *
 *  DİKKAT - Reset() İLE İZOLASYON: üretim statik Graphic durumuna yazıyor ve ToolList
 *  sızıntısı hâlâ açık bir hata (CLAUDE.md). TestEnv.Reset() her testte çağrılmazsa
 *  testler birbirini kirletir ve sonuç sıralamaya bağlı hale gelir.
 */


using Xunit;

namespace GrblPlotter.Tests
{
    public class TextGeneratorTests
    {
        /// <summary>
        /// Bilinen bir istek. Testler bunu kurup yalnızca ölçtükleri alanı değiştiriyor,
        /// böylece golden'lar arasındaki fark gerçekten o alandan geliyor.
        /// </summary>
        private static TextGeneratorRequest Basic()
        {
            return new TextGeneratorRequest
            {
                IsDevice = false,
                UseHersheyFont = true,
                HersheyFontName = "Sans 1-stroke",
                Text = "GRBL",
                FontSize = 10,
                LetterDistance = 1,
                LineDistance = 12,
                Outline = true,
                PenColorHtml = "#000000"
            };
        }

        private static string Run(TextGeneratorRequest request)
        {
            Assert.True(TextGenerator.Create(request), "Üretim false döndü.");
            return ImportGoldenTests.Normalize(Graphic.GCode?.ToString());
        }

        [Fact]
        public void Hershey_text_matches_golden()
        {
            TestEnv.Reset();

            string actual = Run(Basic());
            Assert.Equal(ImportGoldenTests.ReadOrCreateGolden("text_hershey_basic", actual), actual);
        }

        /// <summary>
        /// Çok satırlı + ortalanmış. Hizalama Hershey yolunda Graphic.AlignLines'a
        /// düşüyor; tek satırla ölçülemez, o yüzden metin bilerek iki satır.
        /// </summary>
        [Fact]
        public void Hershey_centered_multiline_matches_golden()
        {
            TestEnv.Reset();

            TextGeneratorRequest request = Basic();
            request.Text = "GRBL\nPlotter";
            request.Alignment = TextAlign.Center;

            string actual = Run(request);
            Assert.Equal(ImportGoldenTests.ReadOrCreateGolden("text_hershey_centered", actual), actual);
        }

        /// <summary>
        /// Türkçe harfler Hershey fontlarında YOK - ölçüldü: bu istek hiç yol
        /// üretmiyor, golden "No graphics path to export!" diyor.
        ///
        /// Bu test o eksikliği DOĞRU diye dondurmuyor; görünür kılıyor. Türkçe metin
        /// bugün yalnızca Windows sistem fontu yolundan çıkıyor, ve arayüz bunu
        /// kullanıcıya söylemeli - sessizce boş çıktı vermek en kötüsü.
        /// </summary>
        [Fact]
        public void Hershey_drops_turkish_characters()
        {
            TestEnv.Reset();

            TextGeneratorRequest request = Basic();
            request.Text = "ÇĞİÖŞÜ çğıöşü";

            string actual = Run(request);
            Assert.Contains("No graphics path to export", actual);
            Assert.Equal(ImportGoldenTests.ReadOrCreateGolden("text_hershey_turkish", actual), actual);
        }

        /// <summary>
        /// Karışık metinde ASCII harfler çiziliyor, Türkçe olanlar düşüyor - yani
        /// kullanıcı eksik bir kelime görüyor, boş bir sayfa değil. Arayüzün vereceği
        /// uyarının doğru cümlesi buna bağlı, o yüzden tahmin değil ölçüm.
        /// </summary>
        [Fact]
        public void Mixed_text_keeps_ascii_drops_turkish()
        {
            TestEnv.Reset();
            TextGeneratorRequest ascii = Basic();
            ascii.Text = "CINAR";
            string asciiOnly = Run(ascii);

            TestEnv.Reset();
            TextGeneratorRequest mixed = Basic();
            mixed.Text = "ÇINAR";
            string withTurkish = Run(mixed);

            Assert.DoesNotContain("No graphics path to export", withTurkish);
            Assert.NotEqual(asciiOnly, withTurkish);
        }

        /// <summary>
        /// Font seçilmemişse üretim YAPILMAMALI. Motor sessizce false dönüyor;
        /// "lütfen font seçin" kutusunu çıkarmak arayüzün kararı, motorun değil.
        /// </summary>
        [Fact]
        public void Missing_hershey_font_produces_nothing()
        {
            TestEnv.Reset();

            TextGeneratorRequest request = Basic();
            request.HersheyFontName = "";

            Assert.False(TextGenerator.Create(request));
        }

        /// <summary>
        /// Satır mesafesi FontSize'a bölünerek GCodeFromFont'a geçiyor - arayüz mutlak
        /// mm tutuyor, motor katsayı bekliyor. Bölme yanlış giderse satırlar üst üste
        /// biner ve bu ancak çıktıya bakarak görülür.
        /// </summary>
        [Fact]
        public void Line_distance_changes_output()
        {
            TestEnv.Reset();
            TextGeneratorRequest tight = Basic();
            tight.Text = "AB\nCD";
            tight.LineDistance = 8;
            string narrow = Run(tight);

            TestEnv.Reset();
            TextGeneratorRequest loose = Basic();
            loose.Text = "AB\nCD";
            loose.LineDistance = 24;
            string wide = Run(loose);

            Assert.NotEqual(narrow, wide);
        }
    }
}
