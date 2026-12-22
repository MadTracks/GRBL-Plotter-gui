/*  Kamera goruntusunde sekil bulma - SAF kisim.
 *
 *  NEDEN AYRILDI: bu kod AForge'a bagli ve AForge degistirilecek (yukari akista
 *  2020'den beri surum yok, .NET 9'un onunde de o duruyor). Kutuphaneyi
 *  degistirmenin tek guvenli yolu once BUGUNKU davranisi bir testle dondurmak;
 *  bunun icin de mantigin arayuzden ayrilmasi gerekiyordu. Eskiden ayni
 *  fonksiyon hem filtreliyor hem Graphics uzerine ciziyor hem
 *  Properties.Settings okuyordu - hicbiri test edilemezdi.
 *
 *  BURADA OLMAYAN, BILEREK: hangi seklin "secildigi". Daireler referans
 *  noktasina, dortgenler resim merkezine gore olculuyor - iki AYRI referans - ve
 *  bu bir SUNUM karari, tanima karari degil. Formda kaldi.
 *
 *  DIKKAT: goruntu YERINDE filtreleniyor. Cagiran taraf filtrelenmis hali
 *  gosterebiliyor (cBShapeShowFilter), yani kopyalamak davranisi degistirirdi.
 *  Filtrelenmemis hali lazimsa cagiran once klonlamali - bugun de oyle yapiyor.
 */

using AForge;
using AForge.Imaging;
using AForge.Imaging.Filters;
using AForge.Math.Geometry;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;

namespace GrblPlotter
{
    internal enum DetectedShapeKind { Circle, Quadrilateral }

    internal sealed class DetectedShape
    {
        public DetectedShapeKind Kind { get; set; }
        public PointF Center { get; set; }
        public float Radius { get; set; }

        /// <summary>Dortgenin koseleri; daire icin bos dizi.</summary>
        public System.Drawing.Point[] Corners { get; set; } = new System.Drawing.Point[0];
    }

    /// <summary>
    /// Tanima parametreleri. Hepsi cagiran tarafindan HESAPLANMIS halde geliyor -
    /// ozellikle MinSize/MaxSize: onlar ayardaki mm degerinin zoom ve kamera
    /// olcegiyle carpilmis hali ve o hesap kameranin montaj bicimine bagli,
    /// yani buraya ait degil.
    /// </summary>
    internal sealed class ShapeDetectorRequest
    {
        public int RedMin { get; set; }
        public int RedMax { get; set; }
        public int GreenMin { get; set; }
        public int GreenMax { get; set; }
        public int BlueMin { get; set; }
        public int BlueMax { get; set; }
        public bool FillOutsideRange { get; set; }

        public int MinSize { get; set; }
        public int MaxSize { get; set; }

        public float MinAcceptableDistortion { get; set; }
        public float RelativeDistortionLimit { get; set; }

        public bool DetectCircle { get; set; }
        public bool DetectRectangle { get; set; }
    }

    internal sealed class ShapeDetectorDiagnostics
    {
        public int RawBlobCount { get; set; }
        public int FilteredBlobCount { get; set; }
        public int LargestRawWidth { get; set; }
        public int LargestRawHeight { get; set; }
        public int MinSize { get; set; }
        public int MaxSize { get; set; }
    }

    internal static class ShapeDetector
    {
        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();

        /// <summary>
        /// Goruntuyu filtreler ve bulunan sekilleri dondurur. Goruntu YERINDE
        /// degisir (yukaridaki nota bak).
        /// </summary>
        internal static IReadOnlyList<DetectedShape> Detect(Bitmap bitmap, ShapeDetectorRequest request)
        {
            return Detect(bitmap, request, out _);
        }

        internal static IReadOnlyList<DetectedShape> Detect(Bitmap bitmap, ShapeDetectorRequest request, out ShapeDetectorDiagnostics diag)
        {
            if (bitmap == null) throw new ArgumentNullException(nameof(bitmap));
            if (request == null) throw new ArgumentNullException(nameof(request));

            diag = new ShapeDetectorDiagnostics
            {
                MinSize = request.MinSize,
                MaxSize = request.MaxSize
            };

            List<DetectedShape> found = new List<DetectedShape>();

            BitmapData bitmapData = bitmap.LockBits(
                new Rectangle(0, 0, bitmap.Width, bitmap.Height),
                ImageLockMode.ReadWrite, bitmap.PixelFormat);

            Blob[] blobs;
            BlobCounter blobCounter;
            try
            {
                // 1 - araligin disini siyaha cevir
                ColorFiltering colorFilter = new ColorFiltering
                {
                    Red = new IntRange(request.RedMin, request.RedMax),
                    Green = new IntRange(request.GreenMin, request.GreenMax),
                    Blue = new IntRange(request.BlueMin, request.BlueMax),
                    FillOutsideRange = request.FillOutsideRange
                };
                colorFilter.ApplyInPlace(bitmapData);

                // 2 - nesneleri bul (boyut filtresi olmadan ham blob istatistigi de topla)
                blobCounter = new BlobCounter
                {
                    FilterBlobs = false
                };
                blobCounter.ProcessImage(bitmapData);
                Blob[] allBlobs = blobCounter.GetObjectsInformation();
                diag.RawBlobCount = allBlobs.Length;

                var filtered = new List<Blob>();
                int maxArea = 0;
                foreach (Blob b in allBlobs)
                {
                    int w = b.Rectangle.Width;
                    int h = b.Rectangle.Height;
                    int area = w * h;
                    if (area > maxArea)
                    {
                        maxArea = area;
                        diag.LargestRawWidth = w;
                        diag.LargestRawHeight = h;
                    }
                    if (w >= request.MinSize && h >= request.MinSize && w <= request.MaxSize && h <= request.MaxSize)
                    {
                        filtered.Add(b);
                    }
                }
                blobs = filtered.ToArray();
                diag.FilteredBlobCount = blobs.Length;
            }
            finally
            {
                /* UnlockBits HER DURUMDA cagrilmali. Eskiden blob bulunamayinca
                 * fonksiyon UnlockBits'ten ONCE return ediyordu - goruntu kilitli
                 * kaliyordu. Kamera saniyede onlarca kare veriyor, yani bu sessiz
                 * bir sizinti. */
                bitmap.UnlockBits(bitmapData);
            }

            if (blobs.Length == 0)
                return found;

            // 3 - turunu belirle
            SimpleShapeChecker shapeChecker = new SimpleShapeChecker
            {
                MinAcceptableDistortion = request.MinAcceptableDistortion,
                RelativeDistortionLimit = request.RelativeDistortionLimit
            };

            foreach (Blob blob in blobs)
            {
                List<IntPoint> edgePoints = blobCounter.GetBlobsEdgePoints(blob);
                if (edgePoints.Count == 0)
                    continue;

                if (request.DetectCircle
                    && shapeChecker.IsCircle(edgePoints, out AForge.Point center, out float radius))
                {
                    /* Gercek alan agirlik merkezi (CenterOfGravity): IsCircle'in
                     * bounding-box ortasina kiyasla kenar piksel gurultusune karsi
                     * cok daha kararlidir (piksel-alti hassasiyet). Dolu dairelerde
                     * (Fullness >= 0.60) alan-esdeger yaricap da kenar cikintilarindan
                     * etkilenmez. */
                    AForge.Point refinedCenter = (blob.Area > 0) ? blob.CenterOfGravity : center;
                    float refinedRadius = (blob.Area > 0 && blob.Fullness >= 0.60)
                        ? (float)Math.Sqrt(blob.Area / Math.PI)
                        : radius;

                    /* Kenara yapisik sekiller atlaniyor - eski kodun kurali.
                     * Muhtemelen goruntu disina tasan bir nesnenin merkezi
                     * anlamsiz oldugu icin. */
                    if ((refinedCenter.X >= 1) && (refinedCenter.Y >= 1))
                    {
                        found.Add(new DetectedShape
                        {
                            Kind = DetectedShapeKind.Circle,
                            Center = new PointF(refinedCenter.X, refinedCenter.Y),
                            Radius = refinedRadius
                        });
                    }
                }

                if (!request.DetectRectangle)
                    continue;

                try
                {
                    /* AForge burada IndexOutOfRange atabiliyor - eski kodda da
                     * try/catch vardi ve sebebi yorumda yaziliydi. Kaldirmiyoruz:
                     * bir karede patlamak butun akisi durdurur. */
                    if (shapeChecker.IsQuadrilateral(edgePoints, out List<IntPoint> corners)
                        && (corners.Count > 0))
                    {
                        PointsCloud.GetBoundingRectangle(corners, out IntPoint minxy, out IntPoint maxxy);
                        IntPoint centxy = (minxy + maxxy) / 2;
                        if ((centxy.X < 1) || (centxy.Y < 1))
                            continue;

                        found.Add(new DetectedShape
                        {
                            Kind = DetectedShapeKind.Quadrilateral,
                            Center = new PointF(centxy.X, centxy.Y),
                            Radius = (float)(maxxy.DistanceTo(minxy) / 2),
                            Corners = ToPoints(corners)
                        });
                    }
                }
                catch (Exception err) { Logger.Error(err, "ShapeDetector dortgen koseleri"); }
            }

            return found;
        }

        private static System.Drawing.Point[] ToPoints(List<IntPoint> points)
        {
            System.Drawing.Point[] array = new System.Drawing.Point[points.Count];
            for (int i = 0; i < points.Count; i++)
                array[i] = new System.Drawing.Point(points[i].X, points[i].Y);
            return array;
        }
    }
}
