/*  Şekil üretecinin çıktısını donduran testler.
 *
 *  NEDEN ÖNEMLİ: taşınan gövde 639 satır ve bu üreteci hiçbir test kapsamıyordu.
 *  Taşıma elle yeniden yazılarak değil, metin olduğu gibi çıkarılıp kontrol adları
 *  mekanik olarak değiştirilerek yapıldı (sonuç ölçüldü: sıfır kontrol referansı
 *  kaldı). Yine de "aynı G-code" iddiasını ölçen bir şey yoktu; buradaki golden'lar
 *  o boşluğu bundan sonrası için kapatıyor.
 *
 *  UseDeviceDefaults = false: açık olsaydı ölçüler seçili cihaz profilinden gelir
 *  ve test makinenin ayarına bağlı olurdu.
 */

using System.Text.RegularExpressions;
using Xunit;

namespace GrblPlotter.Tests
{
    public class ShapeGeneratorTests
    {
        private static ShapeGeneratorRequest Basic()
        {
            return new ShapeGeneratorRequest
            {
                Mode = ShapeMode.Shape,
                Shape = ShapeKind.Rectangle,
                UseDeviceDefaults = false,
                ToolDiameter = 3,
                ToolOverlap = 80,
                FeedXY = 500,
                FeedZ = 100,
                SpindleSpeed = 1000,
                ZStep = 1,
                ZDown = -2,
                Toolpath = ShapeToolpath.Engrave,
                Origin = 7,
                SizeX = 20,
                SizeY = 10,
                CornerRadius = 3
            };
        }

        /// <summary>
        /// Başlıkta süre ve sürüm var; import golden'larıyla aynı normalleştirme
        /// kullanılıyor ki çalıştırmadan çalıştırmaya değişen alanlar testi
        /// düşürmesin.
        /// </summary>
        private static string Run(ShapeGeneratorRequest request)
        {
            return ImportGoldenTests.Normalize(ShapeGenerator.Create(request));
        }

        [Fact]
        public void Rectangle_matches_golden()
        {
            TestEnv.Reset();
            string actual = Run(Basic());
            Assert.Equal(ImportGoldenTests.ReadOrCreateGolden("shape_rectangle", actual), actual);
        }

        [Fact]
        public void Circle_matches_golden()
        {
            TestEnv.Reset();
            ShapeGeneratorRequest request = Basic();
            request.Shape = ShapeKind.Circle;

            string actual = Run(request);
            Assert.Equal(ImportGoldenTests.ReadOrCreateGolden("shape_circle", actual), actual);
        }

        [Fact]
        public void Rounded_rectangle_matches_golden()
        {
            TestEnv.Reset();
            ShapeGeneratorRequest request = Basic();
            request.Shape = ShapeKind.RoundedRectangle;

            string actual = Run(request);
            Assert.Equal(ImportGoldenTests.ReadOrCreateGolden("shape_rounded", actual), actual);
        }

        /// <summary>
        /// Sıfır noktası seçimi koordinatları kaydırmalı. GetOffset taşıma sırasında
        /// parametreye çevrilen tek metottu (statik sınıfta request'i göremiyordu),
        /// yani yanlış bağlanma ihtimali en yüksek olan yer burası.
        /// </summary>
        [Fact]
        public void Origin_shifts_the_output()
        {
            TestEnv.Reset();
            ShapeGeneratorRequest lowerLeft = Basic();
            lowerLeft.Origin = 7;
            string atCorner = Run(lowerLeft);

            TestEnv.Reset();
            ShapeGeneratorRequest centre = Basic();
            centre.Origin = 5;

            Assert.NotEqual(atCorner, Run(centre));
        }

        /// <summary>
        /// Takım yolu tarafı çapı hesaba katıyor: oyma çizgi üzerinde, içeriden ve
        /// dışarıdan olanlar takım yarıçapı kadar kaymalı. Üçü de aynı çıkarsa
        /// çap hiç uygulanmıyor demektir.
        /// </summary>
        [Fact]
        public void Toolpath_side_changes_the_geometry()
        {
            TestEnv.Reset();
            ShapeGeneratorRequest engrave = Basic();
            engrave.Toolpath = ShapeToolpath.Engrave;
            string onLine = Run(engrave);

            TestEnv.Reset();
            ShapeGeneratorRequest inside = Basic();
            inside.Toolpath = ShapeToolpath.Inside;
            string within = Run(inside);

            TestEnv.Reset();
            ShapeGeneratorRequest outside = Basic();
            outside.Toolpath = ShapeToolpath.Outside;
            string beyond = Run(outside);

            Assert.NotEqual(onLine, within);
            Assert.NotEqual(onLine, beyond);
            Assert.NotEqual(within, beyond);
        }

        /// <summary>
        /// tr-TR altında koordinatlarda virgül olmamalı — GRBL "X10,5" kabul etmez.
        ///
        /// Bu üreteçte koruma sondaki gcodeString.Replace(',', '.') satırı. ÖLÜ KOD
        /// DEĞİL: Core'daki Gcode sayıları geçerli kültürle biçimlendiriyor
        /// (Graphic2GCodeRelated.cs:771-778). Bu test o satırın silinmesini yakalar.
        /// </summary>
        [Fact]
        public void Decimal_point_survives_turkish_culture()
        {
            TestEnv.Reset("tr-TR");
            string actual = Run(Basic());

            foreach (string line in actual.Split('\n'))
            {
                if (Regex.IsMatch(line, @"^G[0-9]"))
                    Assert.DoesNotContain(",", line);
            }
        }
    }
}
