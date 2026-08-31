/*  Kamera şekil tanıma — AForge değiştirilmeden ÖNCE bugünkü davranışı dondurur.
 *
 *  NEDEN VAR: AForge yukarı akışta 2020'den beri güncellenmiyor ve .NET 9'un
 *  önünde de o duruyor. Değiştirmenin tek güvenli yolu, değiştirmeden önce ne
 *  yaptığını ölçmek. Yeni kütüphane aynı görüntüde aynı şeyi bulmuyorsa bu
 *  testler düşer.
 *
 *  GÖRÜNTÜLER KODLA ÜRETİLİYOR: bir fotoğrafta kaç daire olduğu tartışmaya
 *  açık; kodla çizilen daire değil, yarıçapı da bilinen bir sayı. Gerçek kamera
 *  görüntüsüyle doğrulama kamera başında yapılacak ayrı bir iş.
 *
 *  SİYAH ZEMİNE BEYAZ ŞEKİL — tersi DEĞİL. Ölçüldü: BlobCounter siyahı arka
 *  plan sayıyor, yani dedektör koyu zeminde PARLAK nesne arıyor. İlk yazışta
 *  beyaz zemine siyah şekil çizmiştim; hiçbir şey bulunmuyordu ve testlerin
 *  yarısı "boş olmalı" dediği için geçtiklerinden bir süre fark etmedim.
 *
 *  SINIR: bu testler tanımanın DOĞRU olduğunu değil, DEĞİŞMEDİĞİNİ ölçüyor.
 *  Bugün yanlış bir şey yapıyorsa yanlışı donduruyorlar — golden testlerle aynı
 *  sözleşme (CLAUDE.md, değişmez #1).
 */

using System.Drawing;
using Xunit;

namespace GrblPlotter.Tests
{
    public class ShapeDetectorTests
    {
        private static Bitmap Canvas(int w = 400, int h = 300)
        {
            Bitmap bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
            using (Graphics g = Graphics.FromImage(bmp))
                g.Clear(Color.Black);
            return bmp;
        }

        private static void FillCircle(Bitmap bmp, int cx, int cy, int r)
        {
            using (Graphics g = Graphics.FromImage(bmp))
            using (Brush b = new SolidBrush(Color.White))
                g.FillEllipse(b, cx - r, cy - r, 2 * r, 2 * r);
        }

        private static void FillRect(Bitmap bmp, int x, int y, int w, int h)
        {
            using (Graphics g = Graphics.FromImage(bmp))
            using (Brush b = new SolidBrush(Color.White))
                g.FillRectangle(b, x, y, w, h);
        }

        /// <summary>
        /// Uygulamanın GERÇEK varsayılanları: aralık 0-64 ve
        /// FillOutsideRange=false (MainForm.Designer.cs), bozulma eşikleri
        /// camShapeDist=0.5 ve camShapeDistMax=0.03 (Settings.settings).
        /// Aralıktaki koyu pikseller siyaha boyanıyor, parlak olanlar blob
        /// olarak kalıyor.
        ///
        /// İlk yazışta RelativeDistortionLimit 0.1 yazmıştım — uydurmaydı ve
        /// gerçeğin üç katı gevşekti. Gevşek eşik daha ÇOK şeyi daire sayar:
        /// testler yine geçer ama uygulamanın çalıştığı ayardan başka bir şeyi
        /// dondururlar. Karakterizasyon testinin tek işi bugünkü davranışı
        /// dondurmak, o yüzden ayarın gerçek değeri önemli.
        ///
        /// Boyut sınırları burada YOK: onlar mm cinsinden ve zoom ile kamera
        /// ölçeğiyle çarpılıyor, yani piksel karşılığı montaj biçimine bağlı.
        /// </summary>
        private static ShapeDetectorRequest Request(bool circle = true, bool rect = false)
        {
            return new ShapeDetectorRequest
            {
                RedMin = 0,
                RedMax = 64,
                GreenMin = 0,
                GreenMax = 64,
                BlueMin = 0,
                BlueMax = 64,
                FillOutsideRange = false,
                MinSize = 20,
                MaxSize = 300,
                MinAcceptableDistortion = 0.5f,
                RelativeDistortionLimit = 0.03f,
                DetectCircle = circle,
                DetectRectangle = rect
            };
        }

        [Fact]
        public void Finds_a_circle_where_one_was_drawn()
        {
            using (Bitmap bmp = Canvas())
            {
                FillCircle(bmp, 200, 150, 50);

                var shapes = ShapeDetector.Detect(bmp, Request());

                Assert.Single(shapes);
                Assert.Equal(DetectedShapeKind.Circle, shapes[0].Kind);
                /* TAM EŞİTLİK DEĞİL, TOLERANS. Bu testin işi kütüphane
                   değişimini yakalamak; iki görüntü işleme kitaplığının
                   piksel-altı sonuçları zaten aynı olmaz. Ölçülen şey "aynı
                   yerde, aynı büyüklükte bir daire" - 3 piksel kayma önemsiz,
                   30 piksel önemli. */                Assert.InRange(shapes[0].Center.X, 197, 203);
                Assert.InRange(shapes[0].Center.Y, 147, 153);
                Assert.InRange(shapes[0].Radius, 47, 53);
            }
        }

        [Fact]
        public void Finds_every_circle()
        {
            using (Bitmap bmp = Canvas())
            {
                FillCircle(bmp, 90, 90, 40);
                FillCircle(bmp, 280, 200, 35);

                Assert.Equal(2, ShapeDetector.Detect(bmp, Request()).Count);
            }
        }

        /// <summary>
        /// Boyut süzgeci gerçekten süzmeli — kamera görüntüsündeki gürültüyü
        /// eleyen tek şey bu. Sınır blob'un KUTUSUNA göre: yarıçapı 60 olan
        /// dairenin kutusu 120, yarıçapı 12 olanınki 24.
        /// </summary>
        [Fact]
        public void Size_filter_drops_shapes_outside_the_range()
        {
            using (Bitmap bmp = Canvas())
            {
                FillCircle(bmp, 100, 150, 12);
                FillCircle(bmp, 280, 150, 60);

                var request = Request();
                request.MinSize = 80;

                var shapes = ShapeDetector.Detect(bmp, request);

                Assert.Single(shapes);
                Assert.InRange(shapes[0].Radius, 57, 63);
            }
        }

        [Fact]
        public void Circle_detection_can_be_turned_off()
        {
            using (Bitmap bmp = Canvas())
            {
                FillCircle(bmp, 200, 150, 50);

                Assert.Empty(ShapeDetector.Detect(bmp, Request(circle: false)));
            }
        }

        [Fact]
        public void Finds_a_rectangle_with_its_corners()
        {
            using (Bitmap bmp = Canvas())
            {
                FillRect(bmp, 120, 90, 160, 110);

                var shapes = ShapeDetector.Detect(bmp, Request(circle: false, rect: true));

                Assert.Single(shapes);
                Assert.Equal(DetectedShapeKind.Quadrilateral, shapes[0].Kind);
                Assert.Equal(4, shapes[0].Corners.Length);
                Assert.InRange(shapes[0].Center.X, 197, 203);
                Assert.InRange(shapes[0].Center.Y, 142, 148);
            }
        }

        [Fact]
        public void Empty_image_finds_nothing()
        {
            using (Bitmap bmp = Canvas())
                Assert.Empty(ShapeDetector.Detect(bmp, Request()));
        }

        /// <summary>
        /// Şekil bulunamayınca bile görüntünün kilidi açılmalı. Eski kod blob
        /// yoksa UnlockBits'ten ÖNCE return ediyordu; kamera saniyede onlarca
        /// kare verdiği için bu sessiz bir sızıntıydı. Kilit açık kalsaydı
        /// ikinci LockBits patlardı — test onu ölçüyor.
        /// </summary>
        [Fact]
        public void Image_is_unlocked_even_when_nothing_is_found()
        {
            using (Bitmap bmp = Canvas())
            {
                ShapeDetector.Detect(bmp, Request());
                Assert.Empty(ShapeDetector.Detect(bmp, Request()));
            }
        }
    }
}
