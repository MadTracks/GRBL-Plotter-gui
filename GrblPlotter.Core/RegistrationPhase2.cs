/*  Kamera Destekli Kesim Konumlandirma — Faz 2 (Endustriyel Kompansasyon Motoru).
 *
 *  Saf Core modulu (WinForms / Properties.Settings bagimliligi yoktur):
 *    1) 5 Kompansasyon Kipi:
 *       - Placement (Rijit oteleme + donme, olcek=1)
 *       - Similarity (Oteleme + donme + tekduze olcek)
 *       - LinearAffine (3+ nokta en kucuk kareler: ayri Sx, Sy, donme, shear)
 *       - FullCompensation (4+ nokta Bowyer-Watson Delaunay Ucgenleme + ucgen basi afin)
 *       - RegisterCurve (Her kapali seklin CAD olcusunu koruyup merkezini/acisini yerelde oteler)
 *    2) Break Long Lines + Arc Linearization (GCodeCompensationTransformer):
 *       Uzun G01 dogrularini maxSegmentMm'e boler, G02/G03 yaylarini alt segmentlere ayirir
 *       ve her ara noktayi yerel deformasyon alanina gore donusturur.
 *    3) Coklu Isaret Geometrisi Algilayici (MarkDetector):
 *       Circle (Daire), Donut (Halka), Cross (Arti) ve Edge (Tabaka Kenar/Kose).
 */

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace GrblPlotter
{
    public enum CompensationKind
    {
        Placement = 0,
        Similarity = 1,
        LinearAffine = 2,
        FullCompensation = 3,
        RegisterCurve = 4
    }

    public enum RegMarkGeometry
    {
        Circle = 0,
        Donut = 1,
        Cross = 2,
        Edge = 3
    }

    public sealed class Affine2D
    {
        public double M00 { get; set; } = 1.0;
        public double M01 { get; set; }
        public double Tx { get; set; }
        public double M10 { get; set; }
        public double M11 { get; set; } = 1.0;
        public double Ty { get; set; }

        public RegistrationPoint2D Apply(double x, double y)
        {
            return new RegistrationPoint2D(
                M00 * x + M01 * y + Tx,
                M10 * x + M11 * y + Ty);
        }

        /// <summary>3 nokta ciftinden tam afin matris cozer.</summary>
        public static bool TryFrom3Points(
            RegistrationPoint2D d0, RegistrationPoint2D d1, RegistrationPoint2D d2,
            RegistrationPoint2D m0, RegistrationPoint2D m1, RegistrationPoint2D m2,
            out Affine2D affine)
        {
            affine = null;
            double det = d0.X * (d1.Y - d2.Y) - d0.Y * (d1.X - d2.X) + (d1.X * d2.Y - d2.X * d1.Y);
            if (Math.Abs(det) < 1e-9) return false;

            double invDet = 1.0 / det;
            double i00 = (d1.Y - d2.Y) * invDet;
            double i01 = (d2.Y - d0.Y) * invDet;
            double i02 = (d0.Y - d1.Y) * invDet;

            double i10 = (d2.X - d1.X) * invDet;
            double i11 = (d0.X - d2.X) * invDet;
            double i12 = (d1.X - d0.X) * invDet;

            double i20 = (d1.X * d2.Y - d2.X * d1.Y) * invDet;
            double i21 = (d2.X * d0.Y - d0.X * d2.Y) * invDet;
            double i22 = (d0.X * d1.Y - d1.X * d0.Y) * invDet;

            affine = new Affine2D
            {
                M00 = i00 * m0.X + i01 * m1.X + i02 * m2.X,
                M01 = i10 * m0.X + i11 * m1.X + i12 * m2.X,
                Tx = i20 * m0.X + i21 * m1.X + i22 * m2.X,
                M10 = i00 * m0.Y + i01 * m1.Y + i02 * m2.Y,
                M11 = i10 * m0.Y + i11 * m1.Y + i12 * m2.Y,
                Ty = i20 * m0.Y + i21 * m1.Y + i22 * m2.Y
            };
            return true;
        }
    }

    public sealed class DelaunayTriangle
    {
        public int I0 { get; set; }
        public int I1 { get; set; }
        public int I2 { get; set; }
        public RegistrationPoint2D D0 { get; set; }
        public RegistrationPoint2D D1 { get; set; }
        public RegistrationPoint2D D2 { get; set; }
        public Affine2D LocalAffine { get; set; }

        public bool ContainsOrNear(double x, double y, out double minBary)
        {
            double v0x = D2.X - D0.X, v0y = D2.Y - D0.Y;
            double v1x = D1.X - D0.X, v1y = D1.Y - D0.Y;
            double v2x = x - D0.X, v2y = y - D0.Y;

            double dot00 = v0x * v0x + v0y * v0y;
            double dot01 = v0x * v1x + v0y * v1y;
            double dot02 = v0x * v2x + v0y * v2y;
            double dot11 = v1x * v1x + v1y * v1y;
            double dot12 = v1x * v2x + v1y * v2y;

            double denom = dot00 * dot11 - dot01 * dot01;
            if (Math.Abs(denom) < 1e-12) { minBary = -1e9; return false; }

            double inv = 1.0 / denom;
            double u = (dot11 * dot02 - dot01 * dot12) * inv;
            double v = (dot00 * dot12 - dot01 * dot02) * inv;
            double w = 1.0 - u - v;

            minBary = Math.Min(w, Math.Min(u, v));
            return minBary >= -1e-6;
        }

        public double DistanceSqToCentroid(double x, double y)
        {
            double cx = (D0.X + D1.X + D2.X) / 3.0;
            double cy = (D0.Y + D1.Y + D2.Y) / 3.0;
            double dx = x - cx, dy = y - cy;
            return dx * dx + dy * dy;
        }
    }

    public sealed class MultiPointRegistrationResult
    {
        public bool Success { get; set; }
        public string Error { get; set; } = "";
        public List<string> Warnings { get; set; } = new List<string>();
        public CompensationKind Kind { get; set; }
        public int PointCount { get; set; }

        public double OffsetX { get; set; }
        public double OffsetY { get; set; }
        public double DeltaAngleDeg { get; set; }
        public double ScaleX { get; set; } = 1.0;
        public double ScaleY { get; set; } = 1.0;
        public double ShearDeg { get; set; }
        public double MaxResidualMm { get; set; }

        public Affine2D GlobalAffine { get; set; } = new Affine2D();
        public List<DelaunayTriangle> Triangles { get; set; } = new List<DelaunayTriangle>();

        public RegistrationPoint2D TransformPoint(double x, double y)
        {
            if (Kind == CompensationKind.FullCompensation && Triangles.Count > 0)
            {
                DelaunayTriangle bestTri = null;
                double bestBary = double.NegativeInfinity;
                double bestDistSq = double.MaxValue;

                for (int i = 0; i < Triangles.Count; i++)
                {
                    DelaunayTriangle tri = Triangles[i];
                    if (tri.LocalAffine == null) continue;
                    if (tri.ContainsOrNear(x, y, out double minBary))
                        return tri.LocalAffine.Apply(x, y);

                    // Disarida kalan noktalar icin en yakin ucgenin yerel afinini kullan
                    double d2 = tri.DistanceSqToCentroid(x, y);
                    if (minBary > bestBary + 1e-6 || (Math.Abs(minBary - bestBary) <= 1e-6 && d2 < bestDistSq))
                    {
                        bestBary = minBary;
                        bestDistSq = d2;
                        bestTri = tri;
                    }
                }
                if (bestTri != null && bestTri.LocalAffine != null)
                    return bestTri.LocalAffine.Apply(x, y);
            }

            return GlobalAffine.Apply(x, y);
        }

        /// <summary>Verilen noktadaki yerel donme acisini (derece) yaklasik turevle hesaplar.</summary>
        public double LocalRotationDegAt(double x, double y)
        {
            RegistrationPoint2D p0 = TransformPoint(x, y);
            RegistrationPoint2D px = TransformPoint(x + 1.0, y);
            return Math.Atan2(px.Y - p0.Y, px.X - p0.X) * (180.0 / Math.PI);
        }
    }

    public static class MultiPointRegistrationSolver
    {
        public static MultiPointRegistrationResult Solve(
            IReadOnlyList<RegistrationPoint2D> designPoints,
            IReadOnlyList<RegistrationPoint2D> measuredPoints,
            CompensationKind kind,
            double cameraToToolOffsetX = 0,
            double cameraToToolOffsetY = 0)
        {
            var res = new MultiPointRegistrationResult { Kind = kind };
            if (designPoints == null || measuredPoints == null || designPoints.Count != measuredPoints.Count || designPoints.Count < 2)
            {
                res.Error = "En az 2 eşleşmiş tasarım ve ölçülmüş nokta gereklidir.";
                return res;
            }

            int n = designPoints.Count;
            res.PointCount = n;

            var eff = new List<RegistrationPoint2D>(n);
            for (int i = 0; i < n; i++)
                eff.Add(new RegistrationPoint2D(measuredPoints[i].X + cameraToToolOffsetX, measuredPoints[i].Y + cameraToToolOffsetY));

            // 1. 2-nokta veya Placement/Similarity:
            //    3+ nokta varsa tum noktalarla en kucuk kareler (Umeyama/Kabsch) cozer;
            //    2 nokta varsa klasik 2-nokta cozucusunu kullanir.
            if (n == 2 || kind == CompensationKind.Placement || kind == CompensationKind.Similarity)
            {
                if (n > 2 && TrySolveLeastSquaresSimilarity(
                    designPoints, eff, kind == CompensationKind.Placement,
                    out Affine2D simAff, out double simScale, out double simAngleDeg))
                {
                    res.Success = true;
                    res.OffsetX = eff[0].X - designPoints[0].X;
                    res.OffsetY = eff[0].Y - designPoints[0].Y;
                    res.DeltaAngleDeg = simAngleDeg;
                    res.ScaleX = simScale;
                    res.ScaleY = simScale;
                    res.ShearDeg = 0;
                    res.GlobalAffine = simAff;
                    res.MaxResidualMm = ComputeMaxResidual(designPoints, eff, res);
                    if (Math.Abs(simScale - 1.0) > 0.05)
                        res.Warnings.Add(string.Format(CultureInfo.InvariantCulture,
                            "Yüksek ölçek sapması ({0:+0.0;-0.0}%).", (simScale - 1.0) * 100.0));
                    if (Math.Abs(simAngleDeg) > 90.0)
                        res.Warnings.Add(string.Format(CultureInfo.InvariantCulture,
                            "Büyük dönüklük ({0:+0.0;-0.0}°). İşaret sırasını kontrol edin.", simAngleDeg));
                    return res;
                }

                Registration2PointResult r2 = RegistrationTransform.Solve(new Registration2PointInput
                {
                    DesignP1 = designPoints[0],
                    DesignP2 = designPoints[1],
                    MeasuredP1 = measuredPoints[0],
                    MeasuredP2 = measuredPoints[1],
                    CameraToToolOffsetX = cameraToToolOffsetX,
                    CameraToToolOffsetY = cameraToToolOffsetY,
                    Mode = (kind == CompensationKind.Placement) ? RegistrationMode.Placement : RegistrationMode.Similarity
                });
                if (!r2.Success)
                {
                    res.Error = r2.Error;
                    return res;
                }
                res.Success = true;
                res.Warnings.AddRange(r2.Warnings);
                res.OffsetX = r2.OffsetX;
                res.OffsetY = r2.OffsetY;
                res.DeltaAngleDeg = r2.DeltaAngleDeg;
                res.ScaleX = r2.ScaleFactor;
                res.ScaleY = r2.ScaleFactor;
                res.ShearDeg = 0;
                res.GlobalAffine = new Affine2D
                {
                    M00 = r2.M00, M01 = r2.M01, Tx = r2.Tx,
                    M10 = r2.M10, M11 = r2.M11, Ty = r2.Ty
                };
                if ((kind == CompensationKind.LinearAffine || kind == CompensationKind.FullCompensation) && n < 3)
                    res.Warnings.Add("Seçilen kip için 3+ nokta gerekir; 2 nokta bulunduğu için Benzerlik kipine düşüldü.");
                res.MaxResidualMm = ComputeMaxResidual(designPoints, eff, res);
                return res;
            }

            // 2. 3+ nokta: Global En Kucuk Kareler Afin (Sx, Sy, Donme, Shear)
            if (!TrySolveLeastSquaresAffine(designPoints, eff, out Affine2D globalAff))
            {
                res.Error = "Referans noktaları doğrusal (aynı çizgi üzerinde) — afin dönüşüm çözülemedi.";
                return res;
            }

            res.GlobalAffine = globalAff;
            DecomposeAffine(globalAff, designPoints[0], eff[0], out double ox, out double oy, out double angDeg, out double sx, out double sy, out double shearDeg);
            res.OffsetX = ox;
            res.OffsetY = oy;
            res.DeltaAngleDeg = angDeg;
            res.ScaleX = sx;
            res.ScaleY = sy;
            res.ShearDeg = shearDeg;

            // 3. FullCompensation: 4+ nokta varsa Bowyer-Watson Delaunay ucgenleme kur
            if (kind == CompensationKind.FullCompensation)
            {
                if (n < 3)
                {
                    res.Warnings.Add("Tam Kompansasyon için en az 3-4 nokta gerekir.");
                }
                else
                {
                    res.Triangles = BuildDelaunayTriangles(designPoints, eff);
                    if (res.Triangles.Count == 0)
                        res.Warnings.Add("Üçgenleme kurulamadı — global afin dönüşüm kullanılacak.");
                }
            }

            res.Success = true;
            res.MaxResidualMm = ComputeMaxResidual(designPoints, eff, res);

            if (Math.Abs(sx - 1.0) > 0.05 || Math.Abs(sy - 1.0) > 0.05)
                res.Warnings.Add(string.Format(CultureInfo.InvariantCulture,
                    "Yüksek ölçek sapması (Sx:{0:+0.0;-0.0}%, Sy:{1:+0.0;-0.0}%).",
                    (sx - 1.0) * 100.0, (sy - 1.0) * 100.0));
            if (Math.Abs(angDeg) > 90.0)
                res.Warnings.Add(string.Format(CultureInfo.InvariantCulture,
                    "Büyük dönüklük ({0:+0.0;-0.0}°). İşaret sırasını kontrol edin.", angDeg));

            return res;
        }

        /// <summary>
        /// Basit Mod otomatik baslatma guvenlik kontrolu:
        /// olcek sapmasi, donukluk, artik hata veya uyarilar esik icindeyse true doner.
        /// </summary>
        public static bool IsDeviationSafeForAutoStart(
            MultiPointRegistrationResult result,
            out string rejectReason,
            double maxAngleDeg = 15.0,
            double maxScaleDelta = 0.05,
            double maxResidualMm = 2.0)
        {
            rejectReason = "";
            if (result == null || !result.Success)
            {
                rejectReason = result != null && !string.IsNullOrEmpty(result.Error)
                    ? result.Error
                    : "Hizalama çözülemedi.";
                return false;
            }
            if (Math.Abs(result.DeltaAngleDeg) > maxAngleDeg)
            {
                rejectReason = string.Format(CultureInfo.InvariantCulture,
                    "Açı sapması yüksek ({0:+0.0;-0.0}° > ±{1:0.#}°).", result.DeltaAngleDeg, maxAngleDeg);
                return false;
            }
            if (Math.Abs(result.ScaleX - 1.0) > maxScaleDelta || Math.Abs(result.ScaleY - 1.0) > maxScaleDelta)
            {
                rejectReason = string.Format(CultureInfo.InvariantCulture,
                    "Ölçek sapması yüksek (Sx:{0:+0.0;-0.0}%, Sy:{1:+0.0;-0.0}%).",
                    (result.ScaleX - 1.0) * 100.0, (result.ScaleY - 1.0) * 100.0);
                return false;
            }
            if (result.MaxResidualMm > maxResidualMm)
            {
                rejectReason = string.Format(CultureInfo.InvariantCulture,
                    "Nokta artık hatası yüksek ({0:0.00} mm > {1:0.#} mm).", result.MaxResidualMm, maxResidualMm);
                return false;
            }
            if (result.Warnings != null && result.Warnings.Count > 0)
            {
                rejectReason = string.Join(" · ", result.Warnings);
                return false;
            }
            return true;
        }

        /// <summary>
        /// 2D en kucuk kareler Benzerlik / Rijit (Kabsch/Umeyama): tum N noktayi kullanarak
        /// olcum gurultusunu azaltir. rigidOnly=true ise olcek=1.0 sabitlenir.
        /// </summary>
        private static bool TrySolveLeastSquaresSimilarity(
            IReadOnlyList<RegistrationPoint2D> d,
            IReadOnlyList<RegistrationPoint2D> m,
            bool rigidOnly,
            out Affine2D affine,
            out double scale,
            out double angleDeg)
        {
            affine = null;
            scale = 1.0;
            angleDeg = 0.0;
            int n = d.Count;
            if (n < 2) return false;

            double dcx = 0, dcy = 0, mcx = 0, mcy = 0;
            for (int i = 0; i < n; i++)
            {
                dcx += d[i].X; dcy += d[i].Y;
                mcx += m[i].X; mcy += m[i].Y;
            }
            dcx /= n; dcy /= n; mcx /= n; mcy /= n;

            double denom = 0, sumCos = 0, sumSin = 0;
            for (int i = 0; i < n; i++)
            {
                double dx = d[i].X - dcx, dy = d[i].Y - dcy;
                double mx = m[i].X - mcx, my = m[i].Y - mcy;
                denom += dx * dx + dy * dy;
                sumCos += dx * mx + dy * my;
                sumSin += dx * my - dy * mx;
            }
            if (denom < 1e-9) return false;

            double a, b;
            if (rigidOnly)
            {
                double norm = Math.Sqrt(sumCos * sumCos + sumSin * sumSin);
                if (norm < 1e-9) return false;
                a = sumCos / norm;
                b = sumSin / norm;
                scale = 1.0;
            }
            else
            {
                a = sumCos / denom;
                b = sumSin / denom;
                scale = Math.Sqrt(a * a + b * b);
                if (scale < 1e-6) return false;
            }

            angleDeg = Math.Atan2(b, a) * (180.0 / Math.PI);
            affine = new Affine2D
            {
                M00 = a,
                M01 = -b,
                Tx = mcx - (a * dcx - b * dcy),
                M10 = b,
                M11 = a,
                Ty = mcy - (b * dcx + a * dcy)
            };
            return true;
        }

        private static bool TrySolveLeastSquaresAffine(
            IReadOnlyList<RegistrationPoint2D> d,
            IReadOnlyList<RegistrationPoint2D> m,
            out Affine2D affine)
        {
            affine = null;
            // Normal denklemler: A^T A * [a, b, c]^T = A^T * rhs
            double sxx = 0, sxy = 0, sx1 = 0, syy = 0, sy1 = 0, s11 = d.Count;
            double bx0 = 0, bx1 = 0, bx2 = 0;
            double by0 = 0, by1 = 0, by2 = 0;

            for (int i = 0; i < d.Count; i++)
            {
                double x = d[i].X, y = d[i].Y;
                double mx = m[i].X, my = m[i].Y;
                sxx += x * x; sxy += x * y; sx1 += x;
                syy += y * y; sy1 += y;
                bx0 += x * mx; bx1 += y * mx; bx2 += mx;
                by0 += x * my; by1 += y * my; by2 += my;
            }

            double[,] mat =
            {
                { sxx, sxy, sx1 },
                { sxy, syy, sy1 },
                { sx1, sy1, s11 }
            };

            if (!Solve3x3(mat, new[] { bx0, bx1, bx2 }, out double[] px)) return false;
            if (!Solve3x3(mat, new[] { by0, by1, by2 }, out double[] py)) return false;

            affine = new Affine2D
            {
                M00 = px[0], M01 = px[1], Tx = px[2],
                M10 = py[0], M11 = py[1], Ty = py[2]
            };
            return true;
        }

        private static bool Solve3x3(double[,] aIn, double[] bIn, out double[] x)
        {
            x = new double[3];
            double[,] a = (double[,])aIn.Clone();
            double[] b = (double[])bIn.Clone();

            for (int col = 0; col < 3; col++)
            {
                int pivot = col;
                for (int r = col + 1; r < 3; r++)
                    if (Math.Abs(a[r, col]) > Math.Abs(a[pivot, col])) pivot = r;
                if (Math.Abs(a[pivot, col]) < 1e-10) return false;

                if (pivot != col)
                {
                    for (int k = col; k < 3; k++) { double t = a[col, k]; a[col, k] = a[pivot, k]; a[pivot, k] = t; }
                    double tb = b[col]; b[col] = b[pivot]; b[pivot] = tb;
                }

                for (int r = col + 1; r < 3; r++)
                {
                    double f = a[r, col] / a[col, col];
                    for (int k = col; k < 3; k++) a[r, k] -= f * a[col, k];
                    b[r] -= f * b[col];
                }
            }

            for (int r = 2; r >= 0; r--)
            {
                double sum = b[r];
                for (int k = r + 1; k < 3; k++) sum -= a[r, k] * x[k];
                x[r] = sum / a[r, r];
            }
            return true;
        }

        private static void DecomposeAffine(
            Affine2D aff,
            RegistrationPoint2D d0,
            RegistrationPoint2D m0,
            out double ox, out double oy,
            out double angDeg, out double sx, out double sy, out double shearDeg)
        {
            ox = m0.X - d0.X;
            oy = m0.Y - d0.Y;
            sx = Math.Sqrt(aff.M00 * aff.M00 + aff.M10 * aff.M10);
            double radX = Math.Atan2(aff.M10, aff.M00);
            angDeg = radX * (180.0 / Math.PI);

            // Y ekseninin X eksenine diklikten sapmasi (pozitif shear = +X yonunde yatma)
            double radY = Math.Atan2(aff.M11, aff.M01);
            double diffRad = (radX + Math.PI / 2.0) - radY;
            while (diffRad > Math.PI) diffRad -= 2 * Math.PI;
            while (diffRad < -Math.PI) diffRad += 2 * Math.PI;
            shearDeg = diffRad * (180.0 / Math.PI);
            sy = Math.Sqrt(aff.M01 * aff.M01 + aff.M11 * aff.M11) * Math.Cos(diffRad);
        }

        private static double ComputeMaxResidual(
            IReadOnlyList<RegistrationPoint2D> design,
            IReadOnlyList<RegistrationPoint2D> effective,
            MultiPointRegistrationResult res)
        {
            double maxR = 0;
            for (int i = 0; i < design.Count; i++)
            {
                RegistrationPoint2D p = res.TransformPoint(design[i].X, design[i].Y);
                double d = Math.Sqrt(Math.Pow(p.X - effective[i].X, 2) + Math.Pow(p.Y - effective[i].Y, 2));
                if (d > maxR) maxR = d;
            }
            return maxR;
        }

        /// <summary>Bowyer-Watson 2D Delaunay ucgenleme.</summary>
        private static List<DelaunayTriangle> BuildDelaunayTriangles(
            IReadOnlyList<RegistrationPoint2D> design,
            IReadOnlyList<RegistrationPoint2D> measured)
        {
            int n = design.Count;
            if (n < 3) return new List<DelaunayTriangle>();

            double minX = design.Min(p => p.X), maxX = design.Max(p => p.X);
            double minY = design.Min(p => p.Y), maxY = design.Max(p => p.Y);
            double span = Math.Max(maxX - minX, maxY - minY);
            if (span < 1.0) span = 100.0;
            double midX = (minX + maxX) * 0.5, midY = (minY + maxY) * 0.5;

            var pts = new List<RegistrationPoint2D>(design);
            int s0 = n, s1 = n + 1, s2 = n + 2;
            pts.Add(new RegistrationPoint2D(midX - 20 * span, midY - span));
            pts.Add(new RegistrationPoint2D(midX, midY + 20 * span));
            pts.Add(new RegistrationPoint2D(midX + 20 * span, midY - span));

            var tris = new List<int[]> { new[] { s0, s1, s2 } };

            for (int pIdx = 0; pIdx < n; pIdx++)
            {
                RegistrationPoint2D p = pts[pIdx];
                var bad = new List<int[]>();
                foreach (int[] t in tris)
                {
                    if (InCircumcircle(pts[t[0]], pts[t[1]], pts[t[2]], p))
                        bad.Add(t);
                }

                var edgeCounts = new Dictionary<long, int[]>();
                foreach (int[] t in bad)
                {
                    AddEdge(edgeCounts, t[0], t[1]);
                    AddEdge(edgeCounts, t[1], t[2]);
                    AddEdge(edgeCounts, t[2], t[0]);
                }

                foreach (int[] t in bad) tris.Remove(t);

                foreach (KeyValuePair<long, int[]> kv in edgeCounts)
                {
                    if (kv.Value[2] == 1) // sinir kenari (tek ucgene ait)
                        tris.Add(new[] { kv.Value[0], kv.Value[1], pIdx });
                }
            }

            var finalTris = new List<DelaunayTriangle>();
            foreach (int[] t in tris)
            {
                if (t[0] >= n || t[1] >= n || t[2] >= n) continue;
                if (Affine2D.TryFrom3Points(
                    design[t[0]], design[t[1]], design[t[2]],
                    measured[t[0]], measured[t[1]], measured[t[2]],
                    out Affine2D aff))
                {
                    finalTris.Add(new DelaunayTriangle
                    {
                        I0 = t[0], I1 = t[1], I2 = t[2],
                        D0 = design[t[0]], D1 = design[t[1]], D2 = design[t[2]],
                        LocalAffine = aff
                    });
                }
            }
            return finalTris;
        }

        private static void AddEdge(Dictionary<long, int[]> map, int a, int b)
        {
            int lo = Math.Min(a, b), hi = Math.Max(a, b);
            long key = ((long)lo << 32) | (uint)hi;
            if (map.TryGetValue(key, out int[] entry)) entry[2]++;
            else map[key] = new[] { a, b, 1 };
        }

        private static bool InCircumcircle(RegistrationPoint2D a, RegistrationPoint2D b, RegistrationPoint2D c, RegistrationPoint2D p)
        {
            double ax = a.X - p.X, ay = a.Y - p.Y;
            double bx = b.X - p.X, by = b.Y - p.Y;
            double cx = c.X - p.X, cy = c.Y - p.Y;

            double orient = (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
            double det = (ax * ax + ay * ay) * (bx * cy - cx * by)
                       - (bx * bx + by * by) * (ax * cy - cx * ay)
                       + (cx * cx + cy * cy) * (ax * by - bx * ay);
            return orient > 0 ? det > 1e-9 : det < -1e-9;
        }
    }

    /// <summary>
    /// G-code uzerinde Break Long Lines + Yay Parcalama + Full/Affine/RegisterCurve
    /// kompansasyon donusumu uygular (CLAUDE.md #4: tamamen InvariantCulture).
    /// </summary>
    public static class GCodeCompensationTransformer
    {
        private static readonly Regex WordRegex = new Regex(@"([A-Za-z])([+-]?\d+(?:\.\d+)?)", RegexOptions.Compiled);

        public static string Apply(
            string gcode,
            MultiPointRegistrationResult registration,
            double maxSegmentLengthMm = 5.0)
        {
            if (string.IsNullOrEmpty(gcode) || registration == null || !registration.Success)
                return gcode;

            double segLen = Math.Max(0.5, maxSegmentLengthMm);
            if (registration.Kind == CompensationKind.RegisterCurve)
                return ApplyRegisterCurve(gcode, registration);

            bool needSubdivide = (registration.Kind == CompensationKind.FullCompensation ||
                                  registration.Kind == CompensationKind.LinearAffine);

            string[] lines = gcode.Replace("\r\n", "\n").Split('\n');
            var sb = new StringBuilder(gcode.Length + 512);

            double curX = 0, curY = 0;
            bool hasCurPos = false;
            int modalG = 0; // 0=G00, 1=G01, 2=G02, 3=G03

            for (int idx = 0; idx < lines.Length; idx++)
            {
                string raw = lines[idx];
                string trimmed = raw.Trim();
                if (trimmed.Length == 0 || trimmed[0] == '(' || trimmed[0] == ';' || trimmed[0] == '$')
                {
                    sb.AppendLine(raw);
                    continue;
                }

                // Yorum kismini ayir
                string codePart = raw;
                string commentPart = "";
                int cStart = raw.IndexOf('(');
                if (cStart >= 0)
                {
                    codePart = raw.Substring(0, cStart);
                    commentPart = " " + raw.Substring(cStart).Trim();
                }

                MatchCollection matches = WordRegex.Matches(codePart);
                if (matches.Count == 0)
                {
                    sb.AppendLine(raw);
                    continue;
                }

                bool hasX = false, hasY = false, hasI = false, hasJ = false;
                double valX = curX, valY = curY, valI = 0, valJ = 0;
                int lineG = -1;
                var otherWords = new List<string>();

                foreach (Match m in matches)
                {
                    char letter = char.ToUpperInvariant(m.Groups[1].Value[0]);
                    double val = double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);

                    if (letter == 'G')
                    {
                        int gi = (int)Math.Round(val);
                        if (gi == 0 || gi == 1 || gi == 2 || gi == 3)
                        {
                            lineG = gi;
                            modalG = gi;
                        }
                        else
                        {
                            otherWords.Add(m.Value);
                        }
                    }
                    else if (letter == 'X') { hasX = true; valX = val; }
                    else if (letter == 'Y') { hasY = true; valY = val; }
                    else if (letter == 'I') { hasI = true; valI = val; }
                    else if (letter == 'J') { hasJ = true; valJ = val; }
                    else
                    {
                        otherWords.Add(m.Value);
                    }
                }

                if (!hasX && !hasY && !hasI && !hasJ)
                {
                    sb.AppendLine(raw);
                    continue;
                }

                string extra = otherWords.Count > 0 ? (" " + string.Join(" ", otherWords)) : "";
                int effectiveG = lineG >= 0 ? lineG : modalG;

                // 1) G02/G03 yaylari: Full/Affine kipinde kisa G01 segmentlerine bol
                if ((effectiveG == 2 || effectiveG == 3) && (hasI || hasJ) && hasCurPos)
                {
                    double cx = curX + valI, cy = curY + valJ;
                    double r = Math.Sqrt(valI * valI + valJ * valJ);
                    double a0 = Math.Atan2(curY - cy, curX - cx);
                    double a1 = Math.Atan2(valY - cy, valX - cx);
                    double sweep = a1 - a0;
                    if (effectiveG == 2) // CW
                    {
                        if (sweep >= 0) sweep -= 2.0 * Math.PI;
                        if (Math.Abs(valX - curX) < 1e-4 && Math.Abs(valY - curY) < 1e-4) sweep = -2.0 * Math.PI;
                    }
                    else // CCW
                    {
                        if (sweep <= 0) sweep += 2.0 * Math.PI;
                        if (Math.Abs(valX - curX) < 1e-4 && Math.Abs(valY - curY) < 1e-4) sweep = 2.0 * Math.PI;
                    }

                    double arcLen = Math.Abs(sweep) * r;
                    bool isFullCircle = Math.Abs(valX - curX) < 1e-4 && Math.Abs(valY - curY) < 1e-4;
                    // Maksimum kiris (chord) sapmasi <= 0.02 mm olacak sekilde dinamik adim
                    double chordStep = r > 0.1 ? 2.0 * Math.Sqrt(2.0 * r * 0.02) : 0.4;
                    double arcStep = Math.Max(0.4, Math.Min(Math.Min(segLen, 1.5), chordStep));
                    int steps = Math.Max(12, (int)Math.Ceiling(arcLen / arcStep));
                    for (int s = 1; s <= steps; s++)
                    {
                        double px, py;
                        if (s == steps && !isFullCircle)
                        {
                            px = valX;
                            py = valY;
                        }
                        else
                        {
                            double a = a0 + sweep * (s / (double)steps);
                            px = cx + r * Math.Cos(a);
                            py = cy + r * Math.Sin(a);
                        }
                        RegistrationPoint2D tp = registration.TransformPoint(px, py);
                        sb.AppendFormat(CultureInfo.InvariantCulture, "G01 X{0:0.000} Y{1:0.000}{2}{3}\r\n",
                            tp.X, tp.Y, s == 1 ? extra : "", s == 1 ? commentPart : "");
                    }
                    curX = valX; curY = valY; hasCurPos = true;
                    continue;
                }

                // 2) Uzun G01 dogrularini Break Long Lines ile alt segmentlere bol
                if (effectiveG == 1 && needSubdivide && hasCurPos)
                {
                    double dist = Math.Sqrt(Math.Pow(valX - curX, 2) + Math.Pow(valY - curY, 2));
                    if (dist > segLen)
                    {
                        int steps = (int)Math.Ceiling(dist / segLen);
                        for (int s = 1; s <= steps; s++)
                        {
                            double t = s / (double)steps;
                            double px = curX + (valX - curX) * t;
                            double py = curY + (valY - curY) * t;
                            RegistrationPoint2D tp = registration.TransformPoint(px, py);
                            sb.AppendFormat(CultureInfo.InvariantCulture, "G01 X{0:0.000} Y{1:0.000}{2}{3}\r\n",
                                tp.X, tp.Y, s == 1 ? extra : "", s == 1 ? commentPart : "");
                        }
                        curX = valX; curY = valY; hasCurPos = true;
                        continue;
                    }
                }

                // 3) Normal G00 / kisa G01 hareketi
                RegistrationPoint2D mapped = registration.TransformPoint(valX, valY);
                string gPrefix = effectiveG == 0 ? "G00" : "G01";
                sb.AppendFormat(CultureInfo.InvariantCulture, "{0} X{1:0.000} Y{2:0.000}{3}{4}\r\n",
                    gPrefix, mapped.X, mapped.Y, extra, commentPart);

                curX = valX; curY = valY; hasCurPos = true;
            }

            return sb.ToString();
        }

        /// <summary>
        /// Register Curve: Her &lt;Figure&gt; blogunun orijinal CAD olculerini %100 korur;
        /// yalnizca seklin agirlik merkezini ve yerel donme acisini en yakin isaretlere gore oteler/dondurur.
        /// </summary>
        private static string ApplyRegisterCurve(string gcode, MultiPointRegistrationResult reg)
        {
            string[] lines = gcode.Replace("\r\n", "\n").Split('\n');
            var sb = new StringBuilder(gcode.Length + 256);

            int i = 0;
            while (i < lines.Length)
            {
                if (lines[i].IndexOf("<Figure", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    int start = i;
                    int end = i;
                    while (end < lines.Length && lines[end].IndexOf("</Figure>", StringComparison.OrdinalIgnoreCase) < 0)
                        end++;
                    if (end >= lines.Length) end = lines.Length - 1;

                    // Sekil icindeki X/Y noktalarinin merkezini bul
                    double sumX = 0, sumY = 0;
                    int cnt = 0;
                    for (int k = start; k <= end; k++)
                    {
                        if (TryReadXY(lines[k], out double x, out double y))
                        {
                            sumX += x; sumY += y; cnt++;
                        }
                    }

                    if (cnt > 0)
                    {
                        double cx = sumX / cnt, cy = sumY / cnt;
                        RegistrationPoint2D mappedCenter = reg.TransformPoint(cx, cy);
                        double localRad = reg.LocalRotationDegAt(cx, cy) * (Math.PI / 180.0);
                        double cosA = Math.Cos(localRad), sinA = Math.Sin(localRad);

                        // Sekil ici rijit donusum (olcek=1.0, boyut %100 korunur)
                        var rigid = new MultiPointRegistrationResult
                        {
                            Success = true,
                            Kind = CompensationKind.Placement,
                            GlobalAffine = new Affine2D
                            {
                                M00 = cosA, M01 = -sinA, Tx = mappedCenter.X - (cx * cosA - cy * sinA),
                                M10 = sinA, M11 = cosA, Ty = mappedCenter.Y - (cx * sinA + cy * cosA)
                            }
                        };

                        var figBlock = new StringBuilder();
                        for (int k = start; k <= end; k++) figBlock.AppendLine(lines[k]);
                        sb.Append(Apply(figBlock.ToString(), rigid, 50.0));
                    }
                    else
                    {
                        for (int k = start; k <= end; k++) sb.AppendLine(lines[k]);
                    }
                    i = end + 1;
                }
                else
                {
                    sb.AppendLine(lines[i]);
                    i++;
                }
            }
            return sb.ToString();
        }

        private static bool TryReadXY(string line, out double x, out double y)
        {
            x = 0; y = 0;
            string t = line.Trim();
            if (t.Length == 0 || t[0] == '(' || t[0] == ';') return false;
            int c = t.IndexOf('(');
            if (c >= 0) t = t.Substring(0, c);
            bool hx = false, hy = false;
            foreach (Match m in WordRegex.Matches(t))
            {
                char ch = char.ToUpperInvariant(m.Groups[1].Value[0]);
                if (ch == 'X') { x = double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture); hx = true; }
                else if (ch == 'Y') { y = double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture); hy = true; }
            }
            return hx && hy;
        }
    }

    public sealed class MarkDetectionResult
    {
        public bool Found { get; set; }
        public RegMarkGeometry Geometry { get; set; }
        public PointF CenterPx { get; set; }
        public float DiameterPx { get; set; }
    }

    /// <summary>
    /// Faz 2 Coklu Isaret Geometrisi Algilayicisi:
    ///   - Circle (Daire), Donut (Halka), Cross (Arti) ve Edge (Tabaka Kose/Kenar).
    /// </summary>
    public static class MarkDetector
    {
        public static MarkDetectionResult Detect(Bitmap bitmap, RegMarkGeometry geometry, int darkThreshold = 110, int minSizePx = 18, int maxSizePx = 180)
        {
            var res = new MarkDetectionResult { Geometry = geometry };
            if (bitmap == null) return res;

            int w = bitmap.Width, h = bitmap.Height;
            bool[,] dark = BinarizeDark(bitmap, darkThreshold);

            if (geometry == RegMarkGeometry.Edge)
                return DetectSheetCornerEdge(dark, w, h);

            // Basit bagli bilesen (connected components) veya koyu piksel kutusu bul
            List<Rectangle> boxes = FindDarkComponents(dark, w, h, minSizePx, maxSizePx);
            if (boxes.Count == 0) return res;

            float cxImg = w * 0.5f, cyImg = h * 0.5f;
            MarkDetectionResult best = null;
            double bestDist = double.MaxValue;

            foreach (Rectangle box in boxes)
            {
                float bx = box.X + box.Width * 0.5f;
                float by = box.Y + box.Height * 0.5f;
                float aspect = (float)box.Width / Math.Max(1, box.Height);
                if (aspect < 0.72f || aspect > 1.38f) continue;

                // Agirlik merkezi + doluluk orani + merkez parlakligi hesapla
                long sumX = 0, sumY = 0, darkCnt = 0;
                for (int y = box.Top; y < box.Bottom; y++)
                {
                    for (int x = box.Left; x < box.Right; x++)
                    {
                        if (dark[y, x]) { sumX += x; sumY += y; darkCnt++; }
                    }
                }
                if (darkCnt == 0) continue;

                float area = box.Width * (float)box.Height;
                float fillRatio = darkCnt / area;
                int midX = (int)Math.Round(sumX / (double)darkCnt);
                int midY = (int)Math.Round(sumY / (double)darkCnt);
                bool centerIsDark = (midX >= 0 && midX < w && midY >= 0 && midY < h && dark[midY, midX]);

                bool matches = false;
                if (geometry == RegMarkGeometry.Circle)
                    matches = centerIsDark && fillRatio >= 0.55f && fillRatio <= 0.92f;
                else if (geometry == RegMarkGeometry.Donut)
                    matches = !centerIsDark && fillRatio >= 0.22f && fillRatio <= 0.72f;
                else if (geometry == RegMarkGeometry.Cross)
                    matches = centerIsDark && fillRatio >= 0.14f && fillRatio <= 0.56f;

                if (!matches) continue;

                double d = Math.Sqrt(Math.Pow(midX - cxImg, 2) + Math.Pow(midY - cyImg, 2));
                if (d < bestDist)
                {
                    bestDist = d;
                    best = new MarkDetectionResult
                    {
                        Found = true,
                        Geometry = geometry,
                        CenterPx = new PointF((float)(sumX / (double)darkCnt), (float)(sumY / (double)darkCnt)),
                        DiameterPx = (box.Width + box.Height) * 0.5f
                    };
                }
            }

            return best ?? res;
        }

        private static MarkDetectionResult DetectSheetCornerEdge(bool[,] dark, int w, int h)
        {
            // Tabaka (acik renk) ile koyu kesim tablasinin kesisim kosesini bul
            int minX = w, maxX = -1, minY = h, maxY = -1;
            int brightCount = 0;
            for (int y = 4; y < h - 4; y += 2)
            {
                for (int x = 4; x < w - 4; x += 2)
                {
                    if (!dark[y, x])
                    {
                        brightCount++;
                        if (x < minX) minX = x;
                        if (x > maxX) maxX = x;
                        if (y < minY) minY = y;
                        if (y > maxY) maxY = y;
                    }
                }
            }

            if (brightCount < 100 || (minX <= 6 && maxX >= w - 7 && minY <= 6 && maxY >= h - 7))
                return new MarkDetectionResult { Geometry = RegMarkGeometry.Edge, Found = false };

            bool leftEdgeVisible = minX > 8;
            bool bottomEdgeVisible = maxY < h - 9;

            // Dikey kenar icin (x = a*y + b) ve yatay kenar icin (y = c*x + d) dogru uydurma
            var vPts = new List<PointF>();
            int yStart = Math.Max(6, minY + 12);
            int yEnd = Math.Min(h - 7, maxY - 12);
            for (int y = yStart; y <= yEnd; y += 2)
            {
                if (leftEdgeVisible)
                {
                    for (int x = 2; x < w - 2; x++)
                        if (!dark[y, x]) { vPts.Add(new PointF(x, y)); break; }
                }
                else
                {
                    for (int x = w - 3; x >= 2; x--)
                        if (!dark[y, x]) { vPts.Add(new PointF(x, y)); break; }
                }
            }

            var hPts = new List<PointF>();
            int xStart = Math.Max(6, minX + 12);
            int xEnd = Math.Min(w - 7, maxX - 12);
            for (int x = xStart; x <= xEnd; x += 2)
            {
                if (bottomEdgeVisible)
                {
                    for (int y = h - 3; y >= 2; y--)
                        if (!dark[y, x]) { hPts.Add(new PointF(x, y)); break; }
                }
                else
                {
                    for (int y = 2; y < h - 2; y++)
                        if (!dark[y, x]) { hPts.Add(new PointF(x, y)); break; }
                }
            }

            float cornerX = leftEdgeVisible ? minX : maxX;
            float cornerY = bottomEdgeVisible ? maxY : minY;

            if (TryFitLine(vPts, invertXY: true, out double a, out double b) &&
                TryFitLine(hPts, invertXY: false, out double c, out double d))
            {
                double denom = 1.0 - a * c;
                if (Math.Abs(denom) > 1e-4)
                {
                    double ix = (a * d + b) / denom;
                    double iy = c * ix + d;
                    if (ix >= 0 && ix < w && iy >= 0 && iy < h)
                    {
                        cornerX = (float)ix;
                        cornerY = (float)iy;
                    }
                }
            }

            return new MarkDetectionResult
            {
                Found = true,
                Geometry = RegMarkGeometry.Edge,
                CenterPx = new PointF(cornerX, cornerY),
                DiameterPx = 30f
            };
        }

        private static bool TryFitLine(List<PointF> pts, bool invertXY, out double slope, out double intercept)
        {
            slope = 0; intercept = 0;
            if (pts == null || pts.Count < 4) return false;
            double sx = 0, sy = 0, sxx = 0, sxy = 0;
            int n = pts.Count;
            for (int i = 0; i < n; i++)
            {
                double x = invertXY ? pts[i].Y : pts[i].X;
                double y = invertXY ? pts[i].X : pts[i].Y;
                sx += x; sy += y; sxx += x * x; sxy += x * y;
            }
            double denom = n * sxx - sx * sx;
            if (Math.Abs(denom) < 1e-6) return false;
            slope = (n * sxy - sx * sy) / denom;
            intercept = (sy - slope * sx) / n;
            return true;
        }

        private static bool[,] BinarizeDark(Bitmap bmp, int threshold)
        {
            int w = bmp.Width, h = bmp.Height;
            bool[,] dark = new bool[h, w];
            BitmapData data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
            try
            {
                int stride = data.Stride;
                byte[] buf = new byte[stride * h];
                System.Runtime.InteropServices.Marshal.Copy(data.Scan0, buf, 0, buf.Length);
                for (int y = 0; y < h; y++)
                {
                    int row = y * stride;
                    for (int x = 0; x < w; x++)
                    {
                        int i = row + x * 3;
                        int lum = (buf[i] + buf[i + 1] + buf[i + 2]) / 3;
                        dark[y, x] = lum < threshold;
                    }
                }
            }
            finally
            {
                bmp.UnlockBits(data);
            }
            return dark;
        }

        private static List<Rectangle> FindDarkComponents(bool[,] dark, int w, int h, int minSize, int maxSize)
        {
            var boxes = new List<Rectangle>();
            bool[,] visited = new bool[h, w];
            var q = new Queue<int>();

            for (int y = 2; y < h - 2; y += 2)
            {
                for (int x = 2; x < w - 2; x += 2)
                {
                    if (!dark[y, x] || visited[y, x]) continue;

                    int minX = x, maxX = x, minY = y, maxY = y;
                    visited[y, x] = true;
                    q.Enqueue((y << 16) | x);

                    while (q.Count > 0)
                    {
                        int cur = q.Dequeue();
                        int cy = cur >> 16, cx = cur & 0xFFFF;
                        if (cx < minX) minX = cx; if (cx > maxX) maxX = cx;
                        if (cy < minY) minY = cy; if (cy > maxY) maxY = cy;

                        for (int dy = -1; dy <= 1; dy++)
                        {
                            int ny = cy + dy;
                            if (ny <= 0 || ny >= h - 1) continue;
                            for (int dx = -1; dx <= 1; dx++)
                            {
                                int nx = cx + dx;
                                if (nx <= 0 || nx >= w - 1) continue;
                                if (dark[ny, nx] && !visited[ny, nx])
                                {
                                    visited[ny, nx] = true;
                                    q.Enqueue((ny << 16) | nx);
                                }
                            }
                        }
                    }

                    int bw = maxX - minX + 1;
                    int bh = maxY - minY + 1;
                    if (bw >= minSize && bh >= minSize && bw <= maxSize && bh <= maxSize)
                        boxes.Add(new Rectangle(minX, minY, bw, bh));
                }
            }
            return boxes;
        }
    }
}
