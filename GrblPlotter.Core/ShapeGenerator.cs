/*  Basit sekillerden (dikdortgen, daire, pah, Z yuvarlatma) G-code ureten motor.
 *
 *  METIN VE BARKODDAN FARKI: bu ureteC Graphic boru hattini KULLANMIYOR. Dogrudan
 *  gcodeString'e yaziyor ve onizleme yolunu kendisi kuruyor. Tasima sirasinda bu
 *  degistirilmedi - amac motoru arayuzden ayirmakti, yeniden yazmak degil.
 *
 *  NASIL TASINDI: 639 satirlik geometri elle YENIDEN YAZILMADI. Metin oldugu gibi
 *  cikarilip kontrol adlari mekanik olarak degistirildi (nUDShapeX.Value ->
 *  request.SizeX gibi), sonra "hic kontrol referansi kaldi mi" diye olculdu -
 *  sifir. Boylece kopyalama hatasi imkansiz: geometri kodu birebir ayni baytlar.
 *
 *  ALANLAR NEDEN decimal: NumericUpDown.Value decimal donuyordu ve tasinan kodun
 *  her yerinde (float)/(double) cast'leri var. Alanlari decimal tutmak o cast'leri
 *  gecerli birakiyor, yani tek bir satiri daha degistirmek gerekmiyor.
 *
 *  DIKKAT - VIRGUL YAMASI TASIYICI, OLU DEGIL. Sonda gcodeString.Replace(',', '.')
 *  var. Silinmemeli: Core'daki Gcode sayilari number.ToString(formatNumber) ile,
 *  yani GECERLI KULTURLE bicimlendiriyor (Graphic2GCodeRelated.cs:771-778).
 *  tr-TR altinda koordinatlar "X10,5" olur ve GRBL bunu kabul etmez. Ayni yama
 *  ice aktarma yolunda da var (Graphic2GCode.cs:1256) - depo genelinde kalip bu.
 *  (Yan etkisi: yorum icindeki virguller de noktaya doner.)
 */

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Text;

namespace GrblPlotter
{
    /// <summary>Hangi sekme - uc ayri geometri ailesi.</summary>
    internal enum ShapeMode
    {
        /// <summary>Dikdortgen, yuvarlak koseli dikdortgen, daire.</summary>
        Shape = 0,
        /// <summary>Kose pahi / yuvarlatma.</summary>
        Bevel = 1,
        /// <summary>Kenar boyunca Z ekseninde yuvarlatma.</summary>
        RoundZ = 2
    }

    internal enum ShapeKind
    {
        Rectangle = 0,
        RoundedRectangle = 1,
        Circle = 2
    }

    /// <summary>Takim yolunun sekle gore nerede yurudugu.</summary>
    internal enum ShapeToolpath
    {
        /// <summary>Cizgi uzerinde - takim capi hesaba katilmaz.</summary>
        Engrave = 0,
        /// <summary>Disinda.</summary>
        Outside = 1,
        /// <summary>Icinde.</summary>
        Inside = 2
    }

    /// <summary>
    /// Sekil uretecinin butun girdileri. Duz veri: WinForms'a da web'e de bagli degil.
    /// </summary>
    internal sealed class ShapeGeneratorRequest
    {
        public ShapeMode Mode { get; set; } = ShapeMode.Shape;

        /* ---- takim ve kod ayarlari ---- */

        /// <summary>true ise olculer secili cihaz profilinden gelir, asagidaki
        /// feed/hiz/derinlik degerleri yok sayilir.</summary>
        public bool UseDeviceDefaults { get; set; } = true;

        public decimal ToolDiameter { get; set; } = 1;
        public decimal ToolOverlap { get; set; } = 80;      // yuzde
        public decimal FeedXY { get; set; } = 500;
        public decimal FeedZ { get; set; } = 100;
        public decimal SpindleSpeed { get; set; } = 1000;

        /// <summary>Bir gecisteki Z adimi.</summary>
        public decimal ZStep { get; set; } = 1;

        /// <summary>Nihai Z derinligi (negatif).</summary>
        public decimal ZDown { get; set; } = -1;

        public ShapeToolpath Toolpath { get; set; } = ShapeToolpath.Engrave;

        /// <summary>Ic alani tarayarak bosalt.</summary>
        public bool Pocket { get; set; }

        /// <summary>Gecisler arasinda kalemi kaldirma.</summary>
        public bool NoZUp { get; set; }

        /// <summary>Bitince 0,0'a don.</summary>
        public bool MoveToZero { get; set; }

        /// <summary>Sifir noktasinin sekle gore yeri: 1..9, sol ust'ten sag alt'a.</summary>
        public int Origin { get; set; } = 7;

        /* ---- Hedef katman / baslik (0 = varsayilan) ---- */
        public int TargetToolNr { get; set; } = 0;
        public string TargetToolName { get; set; } = "";
        public string TargetColorHex { get; set; } = "";

        /* ---- Sekil sekmesi ---- */

        public ShapeKind Shape { get; set; } = ShapeKind.Rectangle;
        public decimal SizeX { get; set; } = 10;
        public decimal SizeY { get; set; } = 10;

        /// <summary>Yuvarlak kose yaricapi; dairede yaricapin kendisi.</summary>
        public decimal CornerRadius { get; set; } = 2;

        /* ---- Pah sekmesi ---- */

        public decimal BevelRadius { get; set; } = 2;

        /// <summary>true: yuvarlatma, false: duz pah.</summary>
        public bool BevelRound { get; set; } = true;

        public bool Corner1 { get; set; }
        public bool Corner2 { get; set; }
        public bool Corner3 { get; set; }
        public bool Corner4 { get; set; }

        /* ---- Z yuvarlatma sekmesi ---- */

        public decimal RoundZStep { get; set; } = 1;
        public decimal RoundZWidth { get; set; } = 10;
        public decimal RoundZRadius { get; set; } = 2;

        public bool RoundZLeft { get; set; }
        public bool RoundZRight { get; set; }
        public bool RoundZTop { get; set; }
        public bool RoundZBottom { get; set; }
    }

    internal static class ShapeGenerator
    {
        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();
        private static readonly CultureInfo culture = CultureInfo.InvariantCulture;

        /// <summary>
        /// Onizleme yolu. Cagiran taraf bunu 2D goruntuye veriyor - eskiden formun
        /// alaniydi, simdi motorun. Her uretimde sifirlaniyor.
        /// </summary>
        public static readonly GraphicsPath PathBackground = new GraphicsPath();

        /* Uretim sirasinda tasinan durum. Eskiden formun alanlariydi; gcodeString
         * zaten static idi. Uretim tek bir islem ve arayuz ipliginden cagriliyor,
         * o yuzden davranis degismiyor. */
        private static readonly StringBuilder gcodeString = new StringBuilder();
        private static GraphicsPath path;
        private static float offsetX = 0, offsetY = 0;
        private static bool gcodeTangEnable = false;

        public static string Create(ShapeGeneratorRequest request)
        {
            // SaveSettings: formun isi, motorda yok.

            /* Ayar goruntusunu tazele. Diger ureteCler bunu Graphic.Init uzerinden
             * bedava aliyor; sekil ureteci Graphic boru hattini kullanmadigi icin
             * ALMIYORDU ve ortamda ne kaldiysa onunla calisiyordu. Testler yalnizca
             * kendi baslarina kosturulunca ortaya cikti: Gcode.GetHeader icinde
             * ImportSettings.Current.importGCHeader null olup NullReference atiyor.
             * Uygulamada da ayni gizli bagimlilik vardi - once ne calistiysa o. */
            ImportSettings.Refresh();

            Gcode.Setup(false);                  // load defaults from setup-tab - disable InsertSubroutine, LineSegmentation
            double penWidth = (double)request.ToolDiameter;
            if (!request.UseDeviceDefaults)
            {
                Gcode.GcodeXYFeed = (float)request.FeedXY;    // override devault values
                Gcode.OptionZAxis.Feed = (float)request.FeedZ;    // override devault values
                Gcode.Spindle.Speed = (float)request.SpindleSpeed;    // override devault values
                Gcode.OptionZAxis.Down = (float)request.ZDown;
                gcodeTangEnable = ImportSettings.Current.importGCTangentialEnable;
            }
            else
            {
                penWidth = DeviceProfile.GetActualToolDiameter();
            }

            Logger.Debug(culture, "Create GCode {0}", Gcode.GetSettings());

            gcodeString.Clear();
            PathBackground.Reset();
            path = PathBackground;      // create background path
            path.StartFigure();

            //        Gcode.Tool(gcodeString, tprop.ToolNr, 0, tprop.ToolName + " [" + ColorTranslator.ToHtml(tprop.GroupColor) + "]");                                                                                                                                                //       if (!Properties.ListSettings.Default.importGCSpindleToggle) gcode.SpindleOn(gcodeString, "Start");

            float x, y, rShape, d, dTool, dToolOffset, overlap, rTool, rToolOffset, zStep;
            float zStart = 0;
            x = (float)request.SizeX;
            y = (float)request.SizeY;
            rShape = (float)request.CornerRadius;
            d = 2 * rShape;
            dTool = dToolOffset = (float)request.ToolDiameter;               // tool diameter;
            rTool = dTool / 2;
            overlap = dToolOffset * (float)request.ToolOverlap / 100;  // tool overlap
            if ((request.Toolpath == ShapeToolpath.Engrave)) { dToolOffset = 0; }             // engrave
            if ((request.Toolpath == ShapeToolpath.Inside)) { dToolOffset = -dToolOffset; }        // inside
            rToolOffset = dToolOffset / 2;                                  // tool radius

            int counter = 0, safety = 100;
            int zStepCount = 0;
            float dx, dy, rDelta;
            int passCount = 0;
            int figureCount = 1;
            Gcode.JobStart(gcodeString, "StartJob");
            //    gcode.PenUp(gcodeString);

            bool inOneStep = (request.ZStep >= -request.ZDown); // if step >= final Z

            /*     if (request.UseDeviceDefaults)
                 {
                     Gcode.Comment(gcodeString, string.Format("{0} Id=\"{1}\" Type=\"Shape\" PenColor=\"{2}\" ToolNr=\"{3}\" ToolName=\"{4}\">", XmlMarker.GroupStart, figureCount, ColorTranslator.ToHtml(tprop.GroupColor).Substring(1), tprop.ToolNr, tprop.ToolName));     //toolTable.indexName()));
                     Gcode.Comment(gcodeString, string.Format("{0} Id=\"{1}\" Geometry=\"Shape\" PenColor=\"{2}\" PenWidth=\"{3:0.00}\">", XmlMarker.FigureStart, figureCount, ColorTranslator.ToHtml(tprop.GroupColor).Substring(1), tprop.GroupWidth));
                 }
                 else*/
            {
                string penHex = string.IsNullOrWhiteSpace(request.TargetColorHex)
                    ? "000000"
                    : request.TargetColorHex.Trim().TrimStart('#');
                int toolNr = request.TargetToolNr > 0 ? request.TargetToolNr : 1;
                string toolName = string.IsNullOrWhiteSpace(request.TargetToolName)
                    ? "Black"
                    : request.TargetToolName.Replace("\"", "'");
                Gcode.Comment(gcodeString, string.Format(culture, "{0} Id=\"{1}\" Type=\"Shape\" PenColor=\"{2}\" ToolNr=\"{3}\" ToolName=\"{4}\" PenWidth=\"{5:0.00}\">", XmlMarker.GroupStart, figureCount, penHex, toolNr, toolName, penWidth));
                Gcode.Comment(gcodeString, string.Format(culture, "{0} Id=\"{1}\" Geometry=\"Shape\" PenColor=\"{2}\" PenWidth=\"{3:0.00}\">", XmlMarker.FigureStart, figureCount, penHex, penWidth));
            }

            if (request.Mode == ShapeMode.Shape)    // rectangle, circle
            {
                #region shape
                //!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!
                if ((request.Shape == ShapeKind.Rectangle))                               // rectangle
                {
                    GetOffset(x, y, request.Origin);

                    path.AddLine(offsetX, offsetY, offsetX + x, offsetY);           // create background path
                    path.AddLine(offsetX + x, offsetY, offsetX + x, offsetY + y);
                    path.AddLine(offsetX + x, offsetY + y, offsetX, offsetY + y);
                    path.AddLine(offsetX, offsetY + y, offsetX, offsetY);

                    offsetX -= rToolOffset; offsetY -= rToolOffset;
                    x += dToolOffset; y += dToolOffset;                          // width +/- tool diameter (outline / inline)
                    zStep = zStart;

                    while (zStep > (float)request.ZDown)   // request.ZDown e.g. -2
                    {
                        zStep -= (float)request.ZStep;         // request.ZStep e.g.  0.5
                        if (zStep < (float)request.ZDown)
                            zStep = (float)request.ZDown;

                        if ((overlap > x / 2) || (overlap > y / 2))
                        { overlap = (float)(Math.Min(x, y) / 2.1); }

                        //if ((zStepCount++ == 0) || !request.NoZUp)    // move up the 1st time 
                        if (!(zStepCount++ == 0))     // move up the 1st time 
                        {
                            if (!request.NoZUp) Gcode.PenUp(gcodeString, "PU");
                            if (!inOneStep) Gcode.Comment(gcodeString, XmlMarker.PassEnd + ">"); //+ "  " + passCount.ToString() + ">");
                        }
                        passCount++;

                        if (gcodeTangEnable)
                            Gcode.SetTangential(gcodeString, 90, true);

                        if (!inOneStep) Gcode.Comment(gcodeString, string.Format(culture, "{0} Nr=\"{1}\" step=\"{2:0.000}\" final=\"{3:0.000}\">", XmlMarker.PassStart, passCount, zStep, request.ZDown));

                        if (request.Pocket)
                            Gcode.MoveToRapid(gcodeString, offsetX + overlap, offsetY + overlap, "");
                        else
                            Gcode.MoveToRapid(gcodeString, offsetX, offsetY, "");
                        Gcode.OptionZAxis.Down = zStep;               // adapt Z-deepth
                        Gcode.PenDown(gcodeString, "PD");
                        if (request.Pocket)           // 1st pocket
                        {
                            if ((x > Math.Abs(dToolOffset)) && (y > Math.Abs(dToolOffset)))      // wide enough for pocket
                            {
                                dx = overlap; dy = overlap;
                                while (((dx < (x + overlap) / 2) && (dy < (y + overlap) / 2)) && (counter++ < safety))
                                {
                                    MakeRect(offsetX + dx, offsetY + dy, offsetX + x - dx, offsetY + y - dy, 0, false);  // rectangle clockwise
                                    dx += overlap; dy += overlap;
                                    if ((dx < (x + overlap) / 2) && (dy < (y + overlap) / 2))
                                        Gcode.MoveTo(gcodeString, offsetX + dx, offsetY + dy, "Pocket");
                                }
                                if (request.NoZUp)
                                    Gcode.MoveTo(gcodeString, offsetX, offsetY, "Pocket finish");
                                else
                                {
                                    Gcode.PenUp(gcodeString, "Pocket finish");
                                    Gcode.MoveToRapid(gcodeString, offsetX, offsetY, "Pocket finish");
                                    Gcode.PenDown(gcodeString, "PD");
                                }
                            }
                        }

                        MakeRect(offsetX, offsetY, offsetX + x, offsetY + y, 0, true);  // final rectangle clockwise
                    }
                    Gcode.PenUp(gcodeString, "PU");
                    if (!inOneStep) Gcode.Comment(gcodeString, XmlMarker.PassEnd + ">"); //+ " " + passCount.ToString() + ">");
                }
                //!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!
                else if ((request.Shape == ShapeKind.RoundedRectangle))           // rectangle with round edge
                {
                    GetOffset(x, y, request.Origin);

                    path.AddLine(offsetX + rShape, offsetY, offsetX + x - rShape, offsetY);     // create background path
                    path.AddArc(offsetX + x - d, offsetY, d, d, -90, 90);

                    path.AddLine(offsetX + x, offsetY + rShape, offsetX + x, offsetY + y - rShape);
                    path.AddArc(offsetX + x - d, offsetY + y - d, d, d, 0, 90);

                    path.AddLine(offsetX + x - rShape, offsetY + y, offsetX + rShape, offsetY + y);
                    path.AddArc(offsetX, offsetY + y - d, d, d, 90, 90);

                    path.AddLine(offsetX, offsetY + y - rShape, offsetX, offsetY + rShape);
                    path.AddArc(offsetX, offsetY, d, d, 180, 90);

                    offsetX -= rToolOffset; offsetY -= rToolOffset;
                    x += dToolOffset; y += dToolOffset;

                    if ((overlap > x / 2) || (overlap > y / 2))
                    { overlap = (float)(Math.Min(x, y) / 2.1); }
                    //                   gcode.Move(gcodeString, 0, offsetX, offsetY + r, false, "");
                    zStep = zStart;

                    while (zStep > (float)request.ZDown)
                    {
                        zStep -= (float)request.ZStep;
                        if (zStep < (float)request.ZDown)
                            zStep = (float)request.ZDown;

                        //                    if ((zStepCount++ == 0) || !request.NoZUp)    // move up the 1st time 
                        if (!(zStepCount++ == 0))     // move up the 1st time 
                        {
                            if (!request.NoZUp) Gcode.PenUp(gcodeString, "PU");
                            if (!inOneStep) Gcode.Comment(gcodeString, XmlMarker.PassEnd + ">"); //+ " " + passCount.ToString() + ">");
                        }
                        passCount++;

                        if (gcodeTangEnable)
                            Gcode.SetTangential(gcodeString, 90, true);

                        if (!inOneStep) Gcode.Comment(gcodeString, string.Format(culture, "{0} Nr=\"{1}\" step=\"{2:0.000}\" final=\"{3:0.000}\">", XmlMarker.PassStart, passCount, zStep, request.ZDown));

                        if (request.Pocket)
                            Gcode.MoveToRapid(gcodeString, offsetX + overlap, offsetY + rShape, "");
                        else
                            Gcode.MoveToRapid(gcodeString, offsetX, offsetY + rShape, "");
                        Gcode.OptionZAxis.Down = zStep;               // adapt Z-deepth
                        Gcode.PenDown(gcodeString, "PD");
                        if (request.Pocket)
                        {
                            dx = overlap; dy = overlap; rDelta = rShape - overlap;
                            while (((dx < (x + overlap) / 2) && (dy < (y + overlap) / 2)) && (counter++ < safety))
                            {
                                MakeRect(offsetX + dx, offsetY + dy, offsetX + x - dx, offsetY + y - dy, rDelta, false);  // rectangle clockwise
                                dx += overlap; dy += overlap; rDelta -= overlap;
                                if (dx > (x + overlap) / 2) { dx = (x + overlap) / 2; }
                                if (dy > (x + overlap) / 2) { dy = (y + overlap) / 2; }
                                if (rDelta < overlap) { rDelta = 0; }
                                if ((dx < (x + overlap) / 2) && (dy < (y + overlap) / 2))
                                    Gcode.MoveTo(gcodeString, offsetX + dx, offsetY + dy + rDelta, "");
                            }
                            if (request.NoZUp)
                                Gcode.MoveTo(gcodeString, offsetX, offsetY + rShape, "");
                            else
                            {
                                Gcode.PenUp(gcodeString, "PU");
                                Gcode.MoveToRapid(gcodeString, offsetX, offsetY + rShape, "");
                                Gcode.PenDown(gcodeString, "PD");
                            }
                        }
                        MakeRect(offsetX, offsetY, offsetX + x, offsetY + y, rShape, true);  // rectangle clockwise
                    }
                    Gcode.PenUp(gcodeString, "PU");
                    if (!inOneStep) Gcode.Comment(gcodeString, XmlMarker.PassEnd + ">"); //+ " " + passCount.ToString() + ">");
                }
                //!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!
                else if ((request.Shape == ShapeKind.Circle))           // circle
                {
                    GetOffset(d, d, request.Origin);
                    path.AddArc(offsetX, offsetY, d, d, 0, 360);        // create background path

                    offsetX -= rToolOffset; offsetY -= rToolOffset;
                    rShape += rToolOffset;                    // take care of tool diameter if set

                    if (overlap > rShape)
                    { overlap = (float)(rShape / 2.1); }

                    zStep = zStart;

                    while (zStep > (float)request.ZDown)
                    {
                        //if ((zStepCount++ == 0) || !request.NoZUp)    // move up the 1st time 
                        if (!(zStepCount++ == 0))     // move up the 1st time 
                        {
                            if (!request.NoZUp) Gcode.PenUp(gcodeString, "PU");
                            if (!inOneStep) Gcode.Comment(gcodeString, XmlMarker.PassEnd + ">"); //+ " " + passCount.ToString() + ">");
                        }
                        passCount++;

                        if (gcodeTangEnable)
                            Gcode.SetTangential(gcodeString, 90, true);


                        if (!inOneStep) Gcode.Comment(gcodeString, string.Format(culture, "{0} Nr=\"{1}\" step=\"{2:0.000}\" final=\"{3:0.000}\">", XmlMarker.PassStart, passCount, zStep, request.ZDown));

                        if (request.Pocket)
                            Gcode.MoveToRapid(gcodeString, offsetX + rShape - overlap, offsetY + rShape, "");
                        else
                            Gcode.MoveToRapid(gcodeString, offsetX, offsetY + rShape, "");
                        zStep -= (float)request.ZStep;
                        if (zStep < (float)request.ZDown)
                            zStep = (float)request.ZDown;
                        Gcode.OptionZAxis.Down = zStep;               // adapt Z-deepth
                        Gcode.PenDown(gcodeString, "PD");
                        rDelta = overlap;
                        counter = 0;
                        if ((request.Pocket) && (rShape > 2 * rToolOffset))
                        {
                            while ((rDelta < rShape) && (counter++ < safety))
                            {
                                Gcode.SetTangential(gcodeString, -270, false);  //
                                Gcode.Arc(gcodeString, 2, offsetX + rShape - rDelta, offsetY + rShape, rDelta, 0, "");
                                rDelta += overlap;
                                if (rDelta < rShape)
                                    Gcode.MoveTo(gcodeString, offsetX + rShape - rDelta, offsetY + rShape, "");
                            }
                            Gcode.MoveTo(gcodeString, offsetX, offsetY + rShape, "");
                        }
                        Gcode.SetTangential(gcodeString, -270, false);  //
                        Gcode.Arc(gcodeString, 2, offsetX, offsetY + rShape, rShape, 0, "");
                    }
                    Gcode.PenUp(gcodeString, "PU");
                    if (!inOneStep) Gcode.Comment(gcodeString, XmlMarker.PassEnd + ">"); //+ " " + passCount.ToString() + ">");
                }
                #endregion
            }
            else if (request.Mode == ShapeMode.Bevel)   // bevel / round off
            {
                {
                    rShape = (float)request.BevelRadius;
                    GetOffset(rShape, rShape, request.Origin);
                    double rPath = rShape + rToolOffset;                                // rTool is neg if inside shape, 0 if on shape, pos if outside shape
                    double xStart = 0, yStart = 0;
                    double xEnd = 0, yEnd = 0;
                    double xOff = 0, yOff = 0;
                    double i = 0, j = 0;
                    double aStart = 0, aEnd = 0;

                    bool isRound = request.BevelRound;

                    /* Calculate start-pos from circle-center, then move to lower left of quadrant*/
                    if (request.Corner1)
                    {  // add background path
                        xStart = 0; yStart = rPath; xOff = rShape; yOff = 0; aStart = isRound ? 180 : 225; aEnd = isRound ? 270 : 225;
                        xEnd = -rPath; yEnd = 0; i = 0; j = -rPath;
                        // create background path
                        path.AddLine((float)(rShape + xOff + offsetX), (float)(rShape + yOff + offsetY), (float)(-rShape + xOff + offsetX), (float)(rShape + yOff + offsetY));      // draw edge
                        path.AddLine((float)(-rShape + xOff + offsetX), (float)(rShape + yOff + offsetY), (float)(-rShape + xOff + offsetX), (float)(-rShape + yOff + offsetY));
                        path.StartFigure();
                        if (isRound)
                            path.AddArc((float)(-rShape + xOff + offsetX), (float)(-rShape + yOff + offsetY), (float)(2 * rShape), (float)(2 * rShape), 90, 90);      // draw edge
                        else
                            path.AddLine((float)(0 + xOff + offsetX), (float)(rShape + yOff + offsetY), (float)(-rShape + xOff + offsetX), (float)(0 + yOff + offsetY));
                    }
                    if (request.Corner2)
                    {  // add background path
                        xStart = rPath; yStart = 0; xOff = 0; yOff = 0; aStart = isRound ? 90 : 135; aEnd = isRound ? 180 : 135;
                        xEnd = 0; yEnd = rPath; i = -rPath; j = 0;
                        path.AddLine((float)(rShape + xOff + offsetX), (float)(-rShape + yOff + offsetY), (float)(rShape + xOff + offsetX), (float)(rShape + yOff + offsetY));
                        path.AddLine((float)(rShape + xOff + offsetX), (float)(rShape + yOff + offsetY), (float)(-rShape + xOff + offsetX), (float)(rShape + yOff + offsetY));
                        path.StartFigure();
                        if (isRound)
                            path.AddArc((float)(-rShape + xOff + offsetX), (float)(-rShape + yOff + offsetY), (float)(2 * rShape), (float)(2 * rShape), 0, 90);      // draw edge
                        else
                            path.AddLine((float)(rShape + xOff + offsetX), (float)(0 + yOff + offsetY), (float)(0 + xOff + offsetX), (float)(rShape + yOff + offsetY));
                    }
                    if (request.Corner3)
                    {  // add background path  
                        xStart = 0; yStart = -rPath; xOff = 0; yOff = rShape; aStart = isRound ? 0 : 45; aEnd = isRound ? 90 : 45;
                        xEnd = rPath; yEnd = 0; i = 0; j = rPath;
                        path.AddLine((float)(-rShape + xOff + offsetX), (float)(-rShape + yOff + offsetY), (float)(rShape + xOff + offsetX), (float)(-rShape + yOff + offsetY));
                        path.AddLine((float)(rShape + xOff + offsetX), (float)(-rShape + yOff + offsetY), (float)(rShape + xOff + offsetX), (float)(rShape + yOff + offsetY));
                        path.StartFigure();
                        if (isRound)
                            path.AddArc((float)(-rShape + xOff + offsetX), (float)(-rShape + yOff + offsetY), (float)(2 * rShape), (float)(2 * rShape), 270, 90);      // draw edge
                        else
                            path.AddLine((float)(0 + xOff + offsetX), (float)(-rShape + yOff + offsetY), (float)(rShape + xOff + offsetX), (float)(0 + yOff + offsetY));
                    }
                    if (request.Corner4)
                    {  // add background path  
                        xStart = -rPath; yStart = 0; xOff = rShape; yOff = rShape; aStart = isRound ? 270 : 315; aEnd = isRound ? 360 : 315;
                        xEnd = 0; yEnd = -rPath; i = rPath; j = 0;
                        path.AddLine((float)(-rShape + xOff + offsetX), (float)(rShape + yOff + offsetY), (float)(-rShape + xOff + offsetX), (float)(-rShape + yOff + offsetY));
                        path.AddLine((float)(-rShape + xOff + offsetX), (float)(-rShape + yOff + offsetY), (float)(rShape + xOff + offsetX), (float)(-rShape + yOff + offsetY));
                        path.StartFigure();
                        if (isRound)
                            path.AddArc((float)(-rShape + xOff + offsetX), (float)(-rShape + yOff + offsetY), (float)(2 * rShape), (float)(2 * rShape), 180, 90);      // draw edge
                        else
                            path.AddLine((float)(-rShape + xOff + offsetX), (float)(0 + yOff + offsetY), (float)(0 + xOff + offsetX), (float)(-rShape + yOff + offsetY));
                    }


                    //           x += dTool;y += dTool;                          // width +/- tool diameter (outline / inline)
                    zStep = zStart;
                    while (zStep > (float)request.ZDown)   // request.ZDown e.g. -2
                    {
                        zStep -= (float)request.ZStep;         // request.ZStep e.g.  0.5
                        if (zStep < (float)request.ZDown)
                            zStep = (float)request.ZDown;

                        if (!(zStepCount++ == 0))     // move up the 1st time 
                        {
                            //if (!request.NoZUp) 
                            Gcode.PenUp(gcodeString, "PU");
                            if (!inOneStep) Gcode.Comment(gcodeString, XmlMarker.PassEnd + ">"); //+ "  " + passCount.ToString() + ">");
                        }
                        passCount++;

                        if (!inOneStep) Gcode.Comment(gcodeString, string.Format(culture, "{0} Nr=\"{1}\" step=\"{2:0.000}\" final=\"{3:0.000}\">", XmlMarker.PassStart, passCount, zStep, request.ZDown));

                        if (gcodeTangEnable) Gcode.SetTangential(gcodeString, aStart, true);
                        Gcode.MoveToRapid(gcodeString, (float)(xStart + xOff + offsetX), (float)(yStart + yOff + offsetY), "");

                        Gcode.OptionZAxis.Down = zStep;               // adapt Z-deepth
                        Gcode.PenDown(gcodeString, "PD");

                        Gcode.SetTangential(gcodeString, aEnd, false);  //
                        if (isRound)
                            Gcode.Arc(gcodeString, 3, (float)(xEnd + xOff + offsetX), (float)(yEnd + yOff + offsetY), (float)i, (float)j, "");
                        else
                            Gcode.MoveTo(gcodeString, (float)(xEnd + xOff + offsetX), (float)(yEnd + yOff + offsetY), "");

                    }
                    Gcode.PenUp(gcodeString, "PU");
                    if (!inOneStep) Gcode.Comment(gcodeString, XmlMarker.PassEnd + ">"); //+ " " + passCount.ToString() + ">");
                }

            }
            else if (request.Mode == ShapeMode.RoundZ)   // round off Z
            {
                float xStart, yStart;
                float xEnd, yEnd;

                float roundR = (float)request.RoundZRadius;
                float stepZ = (float)request.RoundZStep;
                if (stepZ > roundR)
                { request.RoundZStep = (decimal)(stepZ = roundR); }

                float width = (float)request.RoundZWidth;

                float actualZ = roundR;
                float tmpX1, tmpX2 = 0, tmpY1, tmpY2 = 0;

                #region horizontal
                if (request.RoundZTop || request.RoundZBottom)
                {
                    GetOffset(width, roundR, request.Origin);
                    path.AddRectangle(new RectangleF(offsetX, offsetY, width, roundR));
                    path.StartFigure();

                    float noffX = width + (float)Math.Ceiling(rTool) + 1;
                    float lastZX = 0;
                    //               float tmpX1=0, tmpX2=0, tmpY1 = 0, tmpY2 = 0;
                    int cnt = 0;
                    float y1 = 0, y2 = 0;
                    float starta = 90;
                    PointF circlePos = new PointF
                    {
                        Y = roundR
                    };
                    float lastZ = circlePos.Y;
                    while (circlePos.Y > 0.001)    // add steps
                    {
                        circlePos = GetCirclePos(roundR, stepZ, circlePos.Y);
                        tmpX1 = roundR - lastZ;
                        tmpX2 = roundR - circlePos.Y;
                        tmpY1 = lastZX;
                        tmpY2 = circlePos.X;
                        if (request.RoundZBottom)
                        { tmpY1 = (roundR - lastZX); tmpY2 = (roundR - circlePos.X); }
                        if (cnt++ == 0)
                        { y1 = tmpY2; if (request.RoundZBottom) { y1 -= dTool; starta = 180; y2 = roundR; } }
                        path.AddLine((tmpX1 + noffX + offsetX), (tmpY1 + offsetY), (tmpX1 + noffX + offsetX), (tmpY2 + offsetY));   // draw steps
                        path.AddLine((tmpX1 + noffX + offsetX), (tmpY2 + offsetY), (tmpX2 + noffX + offsetX), (tmpY2 + offsetY));   // draw steps
                        lastZ = circlePos.Y;
                        lastZX = circlePos.X;
                    }
                    path.AddLine((roundR + noffX + offsetX), (tmpY2 + offsetY), (roundR + noffX + offsetX), (y2 + offsetY));    // draw final line
                    path.StartFigure();
                    path.AddArc((noffX + offsetX), (-tmpY2 + offsetY), (2 * roundR), (2 * roundR), starta, 90);                 // draw 1/4 circle
                    path.StartFigure();
                    path.AddArc((-rTool + width + offsetX), (y1 + offsetY), (dTool), (dTool), 0, 360);                          // draw tool diameter
                    path.StartFigure();

                    circlePos.Y = roundR;
                    xStart = -rToolOffset; xEnd = width + rToolOffset;
                    cnt = 0;
                    while (circlePos.Y > 0.001)
                    {   // horizontal zig zag
                        circlePos = GetCirclePos(roundR, stepZ, circlePos.Y);
                        yStart = yEnd = circlePos.X + rTool;
                        if (request.RoundZBottom)
                        { yStart = yEnd = (roundR - (circlePos.X + rTool)); }

                        if (cnt++ == 0)
                            Gcode.MoveToRapid(gcodeString, (xStart + offsetX), (yStart + offsetY), "");

                        Gcode.MoveTo(gcodeString, (xStart + offsetX), (yEnd + offsetY), "");
                        Gcode.OptionZAxis.Down = (circlePos.Y - roundR);               // adapt Z-deepth
                        Gcode.PenDown(gcodeString, "PD");
                        Gcode.MoveTo(gcodeString, (xEnd + offsetX), (yEnd + offsetY), "");
                        if (circlePos.Y <= 0)
                            break;

                        circlePos = GetCirclePos(roundR, stepZ, circlePos.Y);
                        yEnd = circlePos.X + rTool;
                        if (request.RoundZBottom)
                        { yEnd = (roundR - (circlePos.X + rTool)); }
                        Gcode.MoveTo(gcodeString, (xEnd + offsetX), (yEnd + offsetY), "");
                        Gcode.OptionZAxis.Down = (circlePos.Y - roundR);               // adapt Z-deepth
                        Gcode.PenDown(gcodeString, "PD");
                        Gcode.MoveTo(gcodeString, (xStart + offsetX), (yEnd + offsetY), "");
                    }
                    Gcode.PenUp(gcodeString, "PU");
                }
                #endregion
                #region vertical
                #region vpath
                else if (request.RoundZRight || request.RoundZLeft)
                {
                    GetOffset(roundR, width, request.Origin);
                    path.AddRectangle(new RectangleF(offsetX, offsetY, roundR, width));
                    path.StartFigure();

                    float noffY = -((float)Math.Ceiling(rTool) + 1);
                    float lastZ = actualZ;
                    float lastZX = 0;
                    int cnt = 0;
                    float starta = 0;
                    float x1 = 0, x2 = -roundR, x3 = 0;
                    PointF circlePos = new PointF
                    {
                        Y = roundR
                    };
                    while (circlePos.Y > 0.001)
                    {
                        circlePos = GetCirclePos(roundR, stepZ, circlePos.Y);
                        tmpY1 = -(roundR - lastZ);
                        tmpY2 = -(roundR - circlePos.Y);
                        tmpX1 = lastZX;
                        tmpX2 = circlePos.X;
                        if (request.RoundZLeft)
                        { tmpX1 = (roundR - lastZX); tmpX2 = (roundR - circlePos.X); }
                        if (cnt++ == 0)
                        { x1 = tmpX2; if (request.RoundZLeft) { x1 -= dTool; starta = 90; x2 = 0; x3 = roundR; } }
                        path.AddLine((tmpX1 + offsetX), (tmpY1 + noffY + offsetY), (tmpX2 + offsetX), (tmpY1 + noffY + offsetY)); // draw steps
                        path.AddLine((tmpX2 + offsetX), (tmpY1 + noffY + offsetY), (tmpX2 + offsetX), (tmpY2 + noffY + offsetY)); // draw steps
                        lastZ = circlePos.Y;
                        lastZX = circlePos.X;
                    }
                    path.AddLine((tmpX2 + offsetX), (tmpY2 + noffY + offsetY), (x3 + offsetX), (tmpY2 + noffY + offsetY)); // draw final line
                    path.StartFigure();
                    path.AddArc((x2 + offsetX), (-2 * roundR + noffY + offsetY), (2 * roundR), (2 * roundR), starta, 90);       // draw 1/4 circle
                    path.StartFigure();
                    path.AddArc((x1 + offsetX), (-rTool + offsetY), (dTool), (dTool), 0, 360);                              // draw tool diameter
                    path.StartFigure();
                    #endregion

                    circlePos.Y = roundR;
                    yStart = -rToolOffset; yEnd = width + rToolOffset;
                    //    if (request.RoundZLeft)
                    //    { xStart = xEnd = (roundR - (circlePos.X + rTool)); }
                    while (circlePos.Y > 0.001)
                    {   // vertical zig zag

                        circlePos = GetCirclePos(roundR, stepZ, circlePos.Y);
                        xStart = xEnd = circlePos.X + rTool;
                        if (request.RoundZLeft)
                        { xStart = xEnd = (roundR - (circlePos.X + rTool)); }

                        if (cnt++ == 0)
                            Gcode.MoveToRapid(gcodeString, (xStart + offsetX), (yStart + offsetY), "");

                        Gcode.MoveTo(gcodeString, (xStart + offsetX), (yStart + offsetY), "");
                        Gcode.OptionZAxis.Down = (circlePos.Y - roundR);               // adapt Z-deepth
                        Gcode.PenDown(gcodeString, "PD");
                        Gcode.MoveTo(gcodeString, (xEnd + offsetX), (yEnd + offsetY), "");

                        circlePos = GetCirclePos(roundR, stepZ, circlePos.Y);
                        xStart = xEnd = circlePos.X + rTool;
                        if (request.RoundZLeft)
                        { xStart = xEnd = (roundR - (circlePos.X + rTool)); }
                        if (circlePos.Y <= 0)
                            break;

                        Gcode.MoveTo(gcodeString, (xEnd + offsetX), (yEnd + offsetY), "");
                        Gcode.OptionZAxis.Down = (circlePos.Y - roundR);               // adapt Z-deepth
                        Gcode.PenDown(gcodeString, "PD");
                        Gcode.MoveTo(gcodeString, (xStart + offsetX), (yStart + offsetY), "");
                    }
                    Gcode.PenUp(gcodeString, "PU");
                }
                #endregion
                //        MessageBox.Show(tmp);
            }
            Gcode.Comment(gcodeString, string.Format(culture, "{0}>", XmlMarker.FigureEnd)); // Graphic2GCode.SetFigureEnd(figureCount));
            Gcode.Comment(gcodeString, string.Format(culture, "{0}>", XmlMarker.GroupEnd)); // Graphic2GCode.SetFigureEnd(figureCount));

            if (request.MoveToZero)
                Gcode.MoveToRapid(gcodeString, 0, 0, "");

            Gcode.JobEnd(gcodeString, "EndJob");      // Spindle / laser off
                                                      //    if (Properties.ListSettings.Default.importGCZEnable)
                                                      //         gcode.SpindleOff(gcodeString, "Finish - Spindle off");

            string header = Gcode.GetHeader("Simple Shape", "");
            string footer = Gcode.GetFooter();

            gcodeString.Replace(',', '.');
            return header + gcodeString.ToString() + footer;
        }

        private static PointF GetCirclePos(float r, float err, float startZ)
        {
            float rextend = r + err;
            float actualZX = (float)Math.Sqrt(rextend * rextend - startZ * startZ);
            if (actualZX > r) actualZX = r;
            double actualA = Math.Asin(actualZX / r);
            float actualZ = (float)Math.Cos(actualA) * r;
            if (actualZ < 0) actualZ = 0;
            return new PointF(actualZX, actualZ);
        }

        /*     private static void CreateGraphicsPathAddCorner()
             {
                 GraphicsPath path = ImportVisuals.PathBackground;
                 path.StartFigure();
             }*/

        private static void MakeRect(float x1, float y1, float x2, float y2, float r, bool cw = true)
        {   // start bottom left
            if (cw)
            {
                Gcode.MoveTo(gcodeString, x1, y2 - r, "cw 1");          //BL to TL
                SetTangentialUpDown(0, !(r > 0));
                if (r > 0) { Gcode.Arc(gcodeString, 2, x1 + r, y2, r, 0, ""); }
                Gcode.MoveTo(gcodeString, x2 - r, y2, "cw 2");          // TL to TR
                SetTangentialUpDown(-90, !(r > 0));
                if (r > 0) { Gcode.Arc(gcodeString, 2, x2, y2 - r, 0, -r, ""); }
                Gcode.MoveTo(gcodeString, x2, y1 + r, "cw 3");          // TR to BR
                SetTangentialUpDown(-180, !(r > 0));
                if (r > 0) { Gcode.Arc(gcodeString, 2, x2 - r, y1, -r, 0, ""); }
                Gcode.MoveTo(gcodeString, x1 + r, y1, "cw 4");          // BR to BL
                if (r > 0) Gcode.SetTangential(gcodeString, -270, !(r > 0));  //
                if (r > 0) { Gcode.Arc(gcodeString, 2, x1, y1 + r, 0, r, ""); }
            }
            else
            {
                SetTangentialUpDown(0, !(r > 0));
                if (r > 0) { Gcode.Arc(gcodeString, 3, x1 + r, y1, r, 0, ""); }
                Gcode.MoveTo(gcodeString, x2 - r, y1, "ccw 1");          // to BR
                SetTangentialUpDown(90, !(r > 0));
                if (r > 0) { Gcode.Arc(gcodeString, 3, x2, y1 + r, 0, r, ""); }
                Gcode.MoveTo(gcodeString, x2, y2 - r, "ccw 2");           // to TR
                SetTangentialUpDown(180, !(r > 0));
                if (r > 0) { Gcode.Arc(gcodeString, 3, x2 - r, y2, -r, 0, ""); }
                Gcode.MoveTo(gcodeString, x1 + r, y2, "ccw 3");           // to TL
                SetTangentialUpDown(270, !(r > 0));
                if (r > 0) { Gcode.Arc(gcodeString, 3, x1, y2 - r, 0, -r, ""); }
                Gcode.MoveTo(gcodeString, x1, y1 + r, "ccw 4");           // to BL 
            }
        }

        private static void SetTangentialUpDown(double angle, bool penUp)
        {
            double angleNew = (double)ImportSettings.Current.importGCTangentialTurn * angle / 360;
            if (gcodeTangEnable)
            {
                if (penUp)
                {
                    Gcode.PenUp(gcodeString, "PU");
                    gcodeString.AppendFormat("G00 {0}{1:0.000}\r\n", ImportSettings.Current.importGCTangentialAxis, angleNew);
                    Gcode.PenDown(gcodeString, "PD");
                }
                Gcode.SetTangential(gcodeString, angle, false);  //
            }
        }

        private static void GetOffset(float x, float y, int origin)
        {
            if ((origin == 1)) { offsetX = 0; offsetY = -y; }               // upper left
            if ((origin == 2)) { offsetX = -x / 2; offsetY = -y; }
            if ((origin == 3)) { offsetX = -x; offsetY = -y; }              // upper right
            if ((origin == 4)) { offsetX = 0; offsetY = -y / 2; }
            if ((origin == 5)) { offsetX = -x / 2; offsetY = -y / 2; }        // center
            if ((origin == 6)) { offsetX = -x; offsetY = -y / 2; }
            if ((origin == 7)) { offsetX = 0; offsetY = 0; }                // origin - lower left
            if ((origin == 8)) { offsetX = -x / 2; offsetY = 0; }
            if ((origin == 9)) { offsetX = -x; offsetY = 0; }               // lower right
        }

    }
}
