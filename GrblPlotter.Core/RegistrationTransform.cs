/*  Kamera Destekli 2-Nokta Konumlandirma (Vision Registration) — Faz 1.
 *
 *  Saf Core modulu (WinForms / Properties.Settings bagimliligi yoktur):
 *    1) 2-Nokta Benzerlik / Rijit Donusum (Similarity: oteleme + donme + tekduze olcek;
 *       Placement: yalnizca oteleme + donme, olcek = 1.0).
 *    2) Kamera-Bicak Ofseti (cameraToolOffsetX/Y) entegrasyonu.
 *    3) Guvenlik uyarilari (kisa taban mesafesi, >%5 asiri olcek sapmasi, >90 derece donukluk).
 *    4) Extended Search (isaret kadrajda yoksa spiral arama ofsetleri).
 *    5) Dinamik +/-%25 boyut toleransi filtresi.
 *    6) Sanal Baski Tablasi (VirtualSheetRenderer): gercek kamera olmadan
 *       grblHAL_sim.exe ile uctan uca test icin sentetik kamera karesi uretir.
 */

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace GrblPlotter
{
    public enum RegistrationMode
    {
        /// <summary>Yalnizca oteleme + donme (olcek = 1.0; kutu/kirim geometrisi korunur).</summary>
        Placement = 0,
        /// <summary>Oteleme + donme + tekduze olcek (etiket/vinil/kagit esneme telafisi).</summary>
        Similarity = 1
    }

    public sealed class RegistrationPoint2D
    {
        public double X { get; set; }
        public double Y { get; set; }

        public RegistrationPoint2D() { }
        public RegistrationPoint2D(double x, double y) { X = x; Y = y; }
    }

    public sealed class Registration2PointInput
    {
        public RegistrationPoint2D DesignP1 { get; set; }
        public RegistrationPoint2D DesignP2 { get; set; }

        /// <summary>Kameranin 1. isareti gordugu gercek makine/calisma koordinati (mm).</summary>
        public RegistrationPoint2D MeasuredP1 { get; set; }

        /// <summary>Kameranin 2. isareti gordugu gercek makine/calisma koordinati (mm).</summary>
        public RegistrationPoint2D MeasuredP2 { get; set; }

        /// <summary>Kamera merkezinden kesici bicak ucuna fiziksel X ofseti (mm).</summary>
        public double CameraToToolOffsetX { get; set; }

        /// <summary>Kamera merkezinden kesici bicak ucuna fiziksel Y ofseti (mm).</summary>
        public double CameraToToolOffsetY { get; set; }

        public RegistrationMode Mode { get; set; } = RegistrationMode.Similarity;
    }

    public sealed class Registration2PointResult
    {
        public bool Success { get; set; }
        public string Error { get; set; } = "";
        public List<string> Warnings { get; set; } = new List<string>();

        public RegistrationMode Mode { get; set; }
        public double DesignDistanceMm { get; set; }
        public double MeasuredDistanceMm { get; set; }

        /// <summary>Malzemenin acisal sapmasi (derece, pozitif = saat yonunun tersi).</summary>
        public double DeltaAngleDeg { get; set; }

        /// <summary>Tekduze olcek katsayisi (Placement kipinde daima 1.0).</summary>
        public double ScaleFactor { get; set; } = 1.0;

        /// <summary>Yuzde cinsinden olcek farki (orn. +1.25 = %1.25 uzama).</summary>
        public double ScalePercentDelta { get; set; }

        /// <summary>1. referans noktasindaki X/Y oteleme farki (ofset dahil, mm).</summary>
        public double OffsetX { get; set; }
        public double OffsetY { get; set; }

        /// <summary>Tasarim pivot noktasi (P1).</summary>
        public RegistrationPoint2D PivotDesign { get; set; } = new RegistrationPoint2D();

        /// <summary>Kamera-bicak ofseti uygulanmis hedef P1' noktasi.</summary>
        public RegistrationPoint2D EffectiveP1 { get; set; } = new RegistrationPoint2D();

        /// <summary>Kamera-bicak ofseti uygulanmis hedef P2' noktasi.</summary>
        public RegistrationPoint2D EffectiveP2 { get; set; } = new RegistrationPoint2D();

        // 2x3 afin matris bilesenleri: x' = M00*x + M01*y + Tx, y' = M10*x + M11*y + Ty
        public double M00 { get; set; } = 1.0;
        public double M01 { get; set; }
        public double Tx { get; set; }
        public double M10 { get; set; }
        public double M11 { get; set; } = 1.0;
        public double Ty { get; set; }

        public RegistrationPoint2D TransformPoint(double x, double y)
        {
            return new RegistrationPoint2D(
                M00 * x + M01 * y + Tx,
                M10 * x + M11 * y + Ty);
        }
    }

    public static class RegistrationTransform
    {
        public const double MinBaselineMm = 1.0;
        public const double ShortBaselineWarnMm = 30.0;
        public const double MaxNormalScaleDeviation = 0.05; // %5

        public static Registration2PointResult Solve(Registration2PointInput input)
        {
            var res = new Registration2PointResult();
            if (input == null || input.DesignP1 == null || input.DesignP2 == null ||
                input.MeasuredP1 == null || input.MeasuredP2 == null)
            {
                res.Error = "2 tasarım ve 2 ölçülmüş referans noktası gereklidir.";
                return res;
            }

            double dxD = input.DesignP2.X - input.DesignP1.X;
            double dyD = input.DesignP2.Y - input.DesignP1.Y;
            double distD = Math.Sqrt(dxD * dxD + dyD * dyD);
            if (distD < MinBaselineMm)
            {
                res.Error = "Tasarım referans işaretleri üst üste veya çok yakın (< 1 mm).";
                return res;
            }

            // Kamera merkezinin gordugu nokta -> bicak ucunun gelmesi gereken koordinat
            var effP1 = new RegistrationPoint2D(
                input.MeasuredP1.X + input.CameraToToolOffsetX,
                input.MeasuredP1.Y + input.CameraToToolOffsetY);
            var effP2 = new RegistrationPoint2D(
                input.MeasuredP2.X + input.CameraToToolOffsetX,
                input.MeasuredP2.Y + input.CameraToToolOffsetY);

            double dxM = effP2.X - effP1.X;
            double dyM = effP2.Y - effP1.Y;
            double distM = Math.Sqrt(dxM * dxM + dyM * dyM);
            if (distM < MinBaselineMm)
            {
                res.Error = "Ölçülen referans işaretleri üst üste veya çok yakın (< 1 mm).";
                return res;
            }

            double thetaD = Math.Atan2(dyD, dxD);
            double thetaM = Math.Atan2(dyM, dxM);
            double deltaRad = NormalizeAngleRad(thetaM - thetaD);
            double deltaDeg = deltaRad * (180.0 / Math.PI);

            double rawScale = distM / distD;
            double scale = (input.Mode == RegistrationMode.Placement) ? 1.0 : rawScale;

            double cosA = Math.Cos(deltaRad);
            double sinA = Math.Sin(deltaRad);

            double m00 = scale * cosA;
            double m01 = -scale * sinA;
            double m10 = scale * sinA;
            double m11 = scale * cosA;

            double tx = effP1.X - (m00 * input.DesignP1.X + m01 * input.DesignP1.Y);
            double ty = effP1.Y - (m10 * input.DesignP1.X + m11 * input.DesignP1.Y);

            res.Success = true;
            res.Mode = input.Mode;
            res.DesignDistanceMm = distD;
            res.MeasuredDistanceMm = distM;
            res.DeltaAngleDeg = deltaDeg;
            res.ScaleFactor = scale;
            res.ScalePercentDelta = (scale - 1.0) * 100.0;
            res.OffsetX = effP1.X - input.DesignP1.X;
            res.OffsetY = effP1.Y - input.DesignP1.Y;
            res.PivotDesign = new RegistrationPoint2D(input.DesignP1.X, input.DesignP1.Y);
            res.EffectiveP1 = effP1;
            res.EffectiveP2 = effP2;
            res.M00 = m00;
            res.M01 = m01;
            res.Tx = tx;
            res.M10 = m10;
            res.M11 = m11;
            res.Ty = ty;

            if (distD < ShortBaselineWarnMm)
                res.Warnings.Add("İşaretler birbirine yakın (< 30 mm); açısal hassasiyet için zıt köşelere koymanız önerilir.");

            if (Math.Abs(rawScale - 1.0) > MaxNormalScaleDeviation)
                res.Warnings.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "Ölçek sapması yüksek ({0:+0.0;-0.0}%). Yanlış bir işaret yakalanmış olabilir — uygulamadan önce doğrulayın.",
                    (rawScale - 1.0) * 100.0));

            if (Math.Abs(deltaDeg) > 90.0)
                res.Warnings.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "Büyük dönüklük ({0:+0.0;-0.0}°). Malzeme 180° ters konulmuş veya 1. ile 2. işaret yer değiştirmiş olabilir.",
                    deltaDeg));

            return res;
        }

        /// <summary>
        /// Ilk okunan isaretin capini referans alarak +/-%25 boyut toleransi filtresi uygular.
        /// </summary>
        public static bool IsWithinSizeTolerance(double referenceDiameterPx, double candidateDiameterPx, double toleranceFraction = 0.25)
        {
            if (referenceDiameterPx <= 0 || candidateDiameterPx <= 0) return false;
            double tol = Math.Max(0.01, Math.Min(0.95, toleranceFraction));
            double minOk = referenceDiameterPx * (1.0 - tol);
            double maxOk = referenceDiameterPx * (1.0 + tol);
            return candidateDiameterPx >= minOk && candidateDiameterPx <= maxOk;
        }

        /// <summary>
        /// Extended Search: isaret ilk kadrajda bulunamazsa kamerayi merkezden disariya
        /// ortusen spiral adimlarla gezdirmek icin (dx, dy) mm ofset dizisi uretir.
        /// </summary>
        public static List<RegistrationPoint2D> GenerateExtendedSearchOffsets(double stepMm, int maxRings = 2)
        {
            var pts = new List<RegistrationPoint2D> { new RegistrationPoint2D(0, 0) };
            if (stepMm <= 0.1 || maxRings <= 0) return pts;

            int x = 0, y = 0;
            int[] dx = { 1, 0, -1, 0 };
            int[] dy = { 0, 1, 0, -1 };
            int dir = 0;
            int segLen = 1;
            int maxPts = (2 * maxRings + 1) * (2 * maxRings + 1);

            while (pts.Count < maxPts)
            {
                for (int repeat = 0; repeat < 2 && pts.Count < maxPts; repeat++)
                {
                    for (int step = 0; step < segLen && pts.Count < maxPts; step++)
                    {
                        x += dx[dir];
                        y += dy[dir];
                        if (Math.Abs(x) <= maxRings && Math.Abs(y) <= maxRings)
                            pts.Add(new RegistrationPoint2D(x * stepMm, y * stepMm));
                    }
                    dir = (dir + 1) % 4;
                }
                segLen++;
            }
            return pts;
        }

        private static double NormalizeAngleRad(double rad)
        {
            while (rad > Math.PI) rad -= 2.0 * Math.PI;
            while (rad < -Math.PI) rad += 2.0 * Math.PI;
            return rad;
        }
    }

    /// <summary>
    /// Fiziksel kamera olmadan simülatörde 2-nokta / çok-nokta hizalama testi için
    /// sentetik baskı tablası (Daire, Halka, Artı veya Tabaka Kenarı) görüntüsü üretir.
    /// </summary>
    public sealed class VirtualSheetConfig
    {
        public bool Enabled { get; set; }
        public double SheetOffsetX { get; set; } = 3.5;
        public double SheetOffsetY { get; set; } = -2.0;
        public double SheetAngleDeg { get; set; } = 2.8;
        public double SheetScale { get; set; } = 1.012;
        /// <summary>Y ekseni bagimsiz olcegi. 0 veya negatifse SheetScale ile ayni (uniform) kullanilir.</summary>
        public double SheetScaleY { get; set; } = 0.0;
        /// <summary>X eksenine uygulanan kayma (shear) acisi (derece). 0 = dik aci.</summary>
        public double SheetShearDeg { get; set; } = 0.0;
        /// <summary>Bolgesel dogrusal-olmayan egrilik (mm). Delaunay FullCompensation testi icin.</summary>
        public double CornerBowMm { get; set; } = 0.0;
        public RegMarkGeometry MarkGeometry { get; set; } = RegMarkGeometry.Circle;
        public double MarkDiameterMm { get; set; } = 6.0;
        public double CameraToToolOffsetX { get; set; }
        public double CameraToToolOffsetY { get; set; }

        public double EffectiveScaleY => SheetScaleY > 0.1 ? SheetScaleY : SheetScale;
    }

    public static class VirtualSheetRenderer
    {
        /// <summary>
        /// Tasarimdaki bir regmark noktasinin sanal baski tablasindaki gercek
        /// (kaymis, donmus, X/Y esnemis, shear ve bolgesel egrilik uygulanmis) konumunu hesaplar.
        /// </summary>
        public static RegistrationPoint2D MapDesignToVirtualSheet(
            RegistrationPoint2D designPoint,
            RegistrationPoint2D pivotDesign,
            VirtualSheetConfig cfg)
        {
            if (designPoint == null || cfg == null) return designPoint ?? new RegistrationPoint2D();
            double px = pivotDesign != null ? pivotDesign.X : 0;
            double py = pivotDesign != null ? pivotDesign.Y : 0;
            double rad = cfg.SheetAngleDeg * (Math.PI / 180.0);
            double c = Math.Cos(rad);
            double s = Math.Sin(rad);
            double sx = cfg.SheetScale;
            double sy = cfg.EffectiveScaleY;
            double shearTan = Math.Abs(cfg.SheetShearDeg) > 1e-6
                ? Math.Tan(cfg.SheetShearDeg * (Math.PI / 180.0))
                : 0.0;

            double rawDx = designPoint.X - px;
            double rawDy = designPoint.Y - py;
            double dx = rawDx * sx + rawDy * sy * shearTan;
            double dy = rawDy * sy;

            // Bolgesel dogrusal-olmayan egrilik (non-linear corner bow)
            if (Math.Abs(cfg.CornerBowMm) > 1e-6)
            {
                double u = Math.Max(-2.0, Math.Min(2.0, rawDx / 200.0));
                double v = Math.Max(-2.0, Math.Min(2.0, rawDy / 200.0));
                dx += cfg.CornerBowMm * (u * v);
                dy += cfg.CornerBowMm * 0.65 * (u * u * v);
            }

            return new RegistrationPoint2D(
                px + cfg.SheetOffsetX + (dx * c - dy * s),
                py + cfg.SheetOffsetY + (dx * s + dy * c));
        }

        /// <summary>
        /// Verilen kamera merkez koordinati (camWorldX, camWorldY) icin sentetik
        /// kamera karesi uretir. Circle, Donut, Cross ve Edge (isaretsiz tabaka kenari) destekler.
        /// </summary>
        public static Bitmap RenderFrame(
            int widthPx,
            int heightPx,
            double camWorldX,
            double camWorldY,
            double pxPerMm,
            IReadOnlyList<RegistrationPoint2D> designMarks,
            VirtualSheetConfig cfg)
        {
            int w = Math.Max(64, widthPx);
            int h = Math.Max(64, heightPx);
            double scale = pxPerMm > 0.1 ? pxPerMm : 10.0;
            RegMarkGeometry geom = cfg != null ? cfg.MarkGeometry : RegMarkGeometry.Circle;

            var bmp = new Bitmap(w, h, PixelFormat.Format24bppRgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;

                if (geom == RegMarkGeometry.Edge && designMarks != null && designMarks.Count >= 2 && cfg != null)
                {
                    // Isaretsiz tabaka kenari modu: koyu makine tablasi uzerinde acik renkli tabaka
                    g.Clear(Color.FromArgb(24, 24, 28));
                    RegistrationPoint2D pivot = designMarks[0];
                    double minX = double.MaxValue, minY = double.MaxValue;
                    double maxX = double.MinValue, maxY = double.MinValue;
                    for (int i = 0; i < designMarks.Count; i++)
                    {
                        if (designMarks[i].X < minX) minX = designMarks[i].X;
                        if (designMarks[i].Y < minY) minY = designMarks[i].Y;
                        if (designMarks[i].X > maxX) maxX = designMarks[i].X;
                        if (designMarks[i].Y > maxY) maxY = designMarks[i].Y;
                    }
                    if (maxX - minX < 10) { minX -= 50; maxX += 50; }
                    if (maxY - minY < 10) { minY -= 50; maxY += 50; }

                    var cornersDesign = new[]
                    {
                        new RegistrationPoint2D(minX, minY),
                        new RegistrationPoint2D(maxX, minY),
                        new RegistrationPoint2D(maxX, maxY),
                        new RegistrationPoint2D(minX, maxY)
                    };
                    var poly = new PointF[4];
                    for (int i = 0; i < 4; i++)
                    {
                        RegistrationPoint2D sp = MapDesignToVirtualSheet(cornersDesign[i], pivot, cfg);
                        double mx = sp.X - cfg.CameraToToolOffsetX;
                        double my = sp.Y - cfg.CameraToToolOffsetY;
                        poly[i] = new PointF(
                            (float)(w / 2.0 + (mx - camWorldX) * scale),
                            (float)(h / 2.0 - (my - camWorldY) * scale));
                    }
                    using (var sheetBrush = new SolidBrush(Color.FromArgb(242, 240, 234)))
                    {
                        g.FillPolygon(sheetBrush, poly);
                    }
                    return bmp;
                }

                // Acik kagit zemini (yuksek kontrast)
                Color paperColor = Color.FromArgb(242, 240, 234);
                g.Clear(paperColor);

                // Hafif tabaka dokusu (filtreyi bozmayacak kadar acik grid)
                using (var gridPen = new Pen(Color.FromArgb(228, 225, 218), 1f))
                {
                    float stepPx = (float)(10.0 * scale);
                    if (stepPx >= 12f)
                    {
                        float ox = (float)((w / 2.0) - (camWorldX % 10.0) * scale);
                        float oy = (float)((h / 2.0) + (camWorldY % 10.0) * scale);
                        for (float x = ox % stepPx; x < w; x += stepPx) g.DrawLine(gridPen, x, 0, x, h);
                        for (float y = oy % stepPx; y < h; y += stepPx) g.DrawLine(gridPen, 0, y, w, y);
                    }
                }

                if (designMarks != null && designMarks.Count > 0 && cfg != null)
                {
                    RegistrationPoint2D pivot = designMarks[0];
                    float diamPx = (float)Math.Max(6.0, cfg.MarkDiameterMm * scale);
                    float radPx = diamPx / 2f;

                    // Tasarimin sanal tabladaki cercevesini acik gri kesikli cizgiyle goster (algilamayi etkilemez: lum > 175)
                    if (designMarks.Count >= 2)
                    {
                        double bMinX = double.MaxValue, bMinY = double.MaxValue;
                        double bMaxX = double.MinValue, bMaxY = double.MinValue;
                        for (int i = 0; i < designMarks.Count; i++)
                        {
                            if (designMarks[i].X < bMinX) bMinX = designMarks[i].X;
                            if (designMarks[i].Y < bMinY) bMinY = designMarks[i].Y;
                            if (designMarks[i].X > bMaxX) bMaxX = designMarks[i].X;
                            if (designMarks[i].Y > bMaxY) bMaxY = designMarks[i].Y;
                        }
                        var boxCorners = new[]
                        {
                            new RegistrationPoint2D(bMinX, bMinY),
                            new RegistrationPoint2D(bMaxX, bMinY),
                            new RegistrationPoint2D(bMaxX, bMaxY),
                            new RegistrationPoint2D(bMinX, bMaxY)
                        };
                        var boxPoly = new PointF[4];
                        for (int i = 0; i < 4; i++)
                        {
                            RegistrationPoint2D sp = MapDesignToVirtualSheet(boxCorners[i], pivot, cfg);
                            double mx = sp.X - cfg.CameraToToolOffsetX;
                            double my = sp.Y - cfg.CameraToToolOffsetY;
                            boxPoly[i] = new PointF(
                                (float)(w / 2.0 + (mx - camWorldX) * scale),
                                (float)(h / 2.0 - (my - camWorldY) * scale));
                        }
                        using (var boxPen = new Pen(Color.FromArgb(175, 185, 200), 1.5f) { DashStyle = DashStyle.Dash })
                        {
                            g.DrawPolygon(boxPen, boxPoly);
                        }
                    }

                    using (var markBrush = new SolidBrush(Color.FromArgb(14, 14, 16)))
                    using (var paperBrush = new SolidBrush(paperColor))
                    using (var lblBrush = new SolidBrush(Color.FromArgb(165, 172, 185)))
                    using (var lblFont = new Font("Segoe UI", 9f, FontStyle.Bold))
                    {
                        for (int idx = 0; idx < designMarks.Count; idx++)
                        {
                            RegistrationPoint2D dm = designMarks[idx];
                            // Sanal tabladaki gercek bicak koordinati
                            RegistrationPoint2D sheetPt = MapDesignToVirtualSheet(dm, pivot, cfg);
                            // Kameranin bu noktayi gormesi icin kamera-bicak ofsetini dus
                            double markForCamX = sheetPt.X - cfg.CameraToToolOffsetX;
                            double markForCamY = sheetPt.Y - cfg.CameraToToolOffsetY;

                            float sx = (float)(w / 2.0 + (markForCamX - camWorldX) * scale);
                            float sy = (float)(h / 2.0 - (markForCamY - camWorldY) * scale);

                            if (sx + radPx >= -4 && sx - radPx <= w + 4 && sy + radPx >= -4 && sy - radPx <= h + 4)
                            {
                                if (geom == RegMarkGeometry.Donut)
                                {
                                    g.FillEllipse(markBrush, sx - radPx, sy - radPx, diamPx, diamPx);
                                    float holeDiam = diamPx * 0.48f;
                                    float holeRad = holeDiam / 2f;
                                    g.FillEllipse(paperBrush, sx - holeRad, sy - holeRad, holeDiam, holeDiam);
                                }
                                else if (geom == RegMarkGeometry.Cross)
                                {
                                    float thick = Math.Max(2.5f, diamPx * 0.22f);
                                    var state = g.Save();
                                    g.TranslateTransform(sx, sy);
                                    g.RotateTransform((float)(-cfg.SheetAngleDeg));
                                    g.FillRectangle(markBrush, -radPx, -thick / 2f, diamPx, thick);
                                    g.FillRectangle(markBrush, -thick / 2f, -radPx, thick, diamPx);
                                    g.Restore(state);
                                }
                                else
                                {
                                    g.FillEllipse(markBrush, sx - radPx, sy - radPx, diamPx, diamPx);
                                }
                                g.DrawString("P" + (idx + 1), lblFont, lblBrush, sx + radPx + 4f, sy - radPx);
                            }
                        }
                    }

                    // Sol ustte acik gri koordinat bilgisi (koyu algilamayi etkilemez: lum > 170)
                    using (var hudBrush = new SolidBrush(Color.FromArgb(165, 172, 185)))
                    using (var hudFont = new Font("Consolas", 9f, FontStyle.Regular))
                    {
                        string hud = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                            "SANAL TABLA · Kamera: X={0:0.0} Y={1:0.0} mm · {2} işaret",
                            camWorldX, camWorldY, designMarks.Count);
                        g.DrawString(hud, hudFont, hudBrush, 10f, 8f);
                    }
                }
            }
            return bmp;
        }
    }
}
