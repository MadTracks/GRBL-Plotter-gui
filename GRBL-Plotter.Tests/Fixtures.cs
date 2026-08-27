/*  Golden testlerin fixture listesi.
 *
 *  Fixture'lar iki yerden geliyor (bkz. TestEnv.ResolveFixture):
 *    - GRBL-Plotter/data/examples : uygulamanın kendi örnekleri, kopyalanmıyor
 *    - GRBL-Plotter.Tests/fixtures: teste özel, elle yazılmış dosyalar
 *
 *  Amaç, Core'a taşınacak HER importer'ın en az bir golden'ı olması. HPGL, Gerber,
 *  Drill ve koordinat-CSV için uygulamanın örnekleri arasında dosya yoktu.
 *
 *  data/examples/Stabilo_by_*.csv bilinçli olarak kullanılmıyor: onlar çizim değil,
 *  kalem/renk tablosu. Yerine koordinat içeren test_points.csv yazıldı.
 */

using System.Collections.Generic;
using System.Linq;

namespace GrblPlotter.Tests
{
    public static class Fixtures
    {
        public static readonly string[] All =
        {
            // SVG
            "addon_frame_stamp1.svg",
            "addon_frame_stamp2.svg",
            "addon_frame_stamp3.svg",
            "addon_sign_mysign.svg",
            "graphic_Hershey_Fonts.svg",
            "graphic_Testbild.svg",
            "graphic_bunny_string_art.svg",
            "graphic_fiducial_circle.svg",
            "graphic_grbl_4colors.svg",
            "graphic_grbl_5colors.svg",
            "graphic_grbl_popup.svg",
            "pattern_spiral.svg",
            "pattern_wave.svg",
            "rect_circle.svg",

            // DXF
            "fonts-in-librecad-examples-sheet1.dxf",
            "fonts-in-librecad-examples-sheet2.dxf",
            "fonts-in-librecad-examples-sheet3.dxf",
            "fonts-in-librecad-examples-sheet4.dxf",
            "graphic_bunny.dxf",
            "graphic_fiducial.dxf",
            "pattern_rect.dxf",
            "pattern_star1.dxf",
            "pattern_star2.dxf",

            // Paint.NET JSON - uygulamanın kendi örneği
            "bunny_new.pdn-json",

            // Teste özel fixture'lar (GRBL-Plotter.Tests/fixtures) - bu formatlar için
            // uygulamanın örnekleri arasında dosya yok, formatına uygun elle yazıldı.
            "test_shapes.plt",
            "test_pads.gbr",
            "test_holes.drl",
            "test_points.csv",
        };

        public static IEnumerable<object[]> AsTheoryData => All.Select(f => new object[] { f });
    }
}
