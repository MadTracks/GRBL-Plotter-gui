/*  Golden testlerin fixture listesi.
 *
 *  Dosyalar GRBL-Plotter/data/examples altından okunuyor - kopyalanmıyor, çünkü
 *  bunlar uygulamanın kendi örnek dosyaları ve tek kaynakta kalmaları gerekiyor.
 *
 *  CSV örnekleri (Stabilo_by_*.csv) bilinçli olarak dışarıda: onlar çizim değil,
 *  kalem/renk tablosu. Ayrı bir test sınıfını hak ediyorlar.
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
        };

        public static IEnumerable<object[]> AsTheoryData => All.Select(f => new object[] { f });
    }
}
