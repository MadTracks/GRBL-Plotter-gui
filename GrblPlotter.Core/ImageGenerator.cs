/*  Goruntuden G-code ureten motor.
 *
 *  KAPSAM: yalnizca URETIM. Goruntuyu yuklemek, renk duzeltmek, paleti duzenlemek
 *  ve onizlemeyi cizmek formda kaldi - o taraf 2.713 satir ve 273 kontrol okumasi,
 *  burasi 1.810 satir ve (tasimadan once) 89. Ayrim keyfi degil, olculdu: uretim
 *  yarisi arayuze uc kat daha az bagliydi.
 *
 *  NASIL TASINDI: sekil ureteciyle ayni mekanik yontem. Metin oldugu gibi cikarilip
 *  kontrol adlari degistirildi (nUDZTop.Value -> request.ZTop gibi), sonra "kac
 *  kontrol referansi kaldi" diye olculdu - sifir. Geometri ve tarama kodu birebir
 *  ayni baytlar, yani kopyalama hatasi imkansiz.
 *
 *  HER RADYO DUGMESI AYRI bool - enum'a indirilmedi. Enum daha duzgun okunurdu ama
 *  hangi dugmenin hangi kipe denk geldigini YORUMLAMAK gerekirdi; bool'da esleme
 *  bire bir ve yorum yok. Motor test edildikten sonra sadelestirilebilir.
 *
 *  ALANLAR decimal: NumericUpDown.Value decimal donuyordu ve tasinan kod her yerde
 *  cast yapiyor. Tipi korumak o cast'leri gecerli birakiyor.
 */

using GrblPlotter.Helper;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Text;
using static GrblPlotter.Graphic;

namespace GrblPlotter
{
    /// <summary>
    /// Goruntu uretecinin butun girdileri. Duz veri: WinForms'a da web'e de bagli degil.
    /// </summary>
    internal sealed class ImageGeneratorRequest
    {
        /* ---- islenmis goruntuler ----
         *
         * Motor bunlari URETMIYOR, aliyor: renk duzeltme ve olceklendirme AForge
         * suzgecleriyle form tarafinda yapiliyor. Sinir burada, cunku suzgec zinciri
         * arayuzun canli onizlemesiyle ic ice. */

        /// <summary>Kullanicinin yukledigi ham goruntu.</summary>
        public Bitmap OriginalImage { get; set; }

        /// <summary>Renk duzeltmeleri uygulanmis hali.</summary>
        public Bitmap AdjustedImage { get; set; }

        /// <summary>Uretimin piksel okudugu son goruntu.</summary>
        public Bitmap ResultImage { get; set; }

        /// <summary>Her pikselin hangi araca dustugu - renk kipinde doluyor.</summary>
        public short[,] ResultToolNrArray { get; set; }

        /* ---- cozunurluk ---- */

        public decimal ResoX { get; set; } = 1;
        public decimal ResoY { get; set; } = 1;
        public decimal Width { get; set; } = 100;
        public decimal Height { get; set; } = 100;

        /// <summary>Cozunurluk kalem genisliginden alinsin mi.</summary>
        public bool ResolutionFromPenWidth { get; set; }

        public int ResoFactorX { get; set; } = 1;
        public int ResoFactorY { get; set; } = 1;
        public decimal ResoDesiredX { get; set; } = 1;
        public decimal ResoDesiredY { get; set; } = 1;
        public int PixelCount { get; set; } = 100;

        /* ---- Z ve mil/lazer araligi ---- */

        public decimal ZTop { get; set; }
        public decimal ZBottom { get; set; }
        public decimal STop { get; set; }
        public decimal SBottom { get; set; }
        public decimal SpecialTop { get; set; }
        public decimal SpecialBottom { get; set; }

        /// <summary>Gri deger Z eksenine yansitilsin.</summary>
        public bool StartGrayZ { get; set; }

        /// <summary>Gri deger mil/lazer gucune yansitilsin.</summary>
        public bool StartGrayS { get; set; }

        /// <summary>Gri deger ozel bir komuta yansitilsin (asagidaki CodeValue alanlari).</summary>
        public bool StartGraySpecial { get; set; }

        /* ---- anahat ve dolgu ---- */

        public bool Outline { get; set; }
        public bool OutlineShrink { get; set; }
        public bool OutlineSmooth { get; set; }
        public decimal OutlineSmoothValue { get; set; }
        public bool Fill { get; set; }

        /* ---- gravur tarama ---- */

        public bool EngravingLine { get; set; }
        public bool EngravingTopDown { get; set; }
        public bool EngravingCross { get; set; }
        public bool OnlyLeftToRight { get; set; }

        public decimal SpiralCenterX { get; set; }
        public decimal SpiralCenterY { get; set; }

        /* ---- piksel sanati ---- */

        public bool PixelArt { get; set; }
        public bool PixelArtShape { get; set; }
        public bool PixelArtDrawShapeRect { get; set; }
        public bool PixelArtDrawShapeScript { get; set; }
        public bool PixelArtShapeFill { get; set; }
        public decimal PixelArtDotSize { get; set; } = 1;
        public decimal PixelArtGapSize { get; set; }
        public decimal PixelArtDotsPerPixel { get; set; } = 1;
        public decimal PixelArtShapePenDiameter { get; set; } = 1;

        /* ---- kod parcaciklari ---- */

        public string CodeBefore { get; set; } = "";
        public string CodeAfter { get; set; } = "";
        public string CodeValue1 { get; set; } = "";
        public string CodeValue2 { get; set; } = "";

        /* ---- cikti secenekleri ---- */

        public bool LaserOnly { get; set; }
        public bool LaserModeOnStart { get; set; }
        public bool LaserModeOffEnd { get; set; }
        public bool PenUpOnZero { get; set; }
        public bool Compress { get; set; }
        public bool SortInvert { get; set; }
        public bool SortToolsByPixel { get; set; }
        public bool SkipToolOrder { get; set; }

        /* ---- ilk taramanin kacirdigi kontroller ----
         * Desen kucuk harfle baslayan onekleri (cb, rb, Nud, Tb) atlamisti;
         * derleyici hepsini tek tek gosterdi. */
        public bool EngravingPattern1 { get; set; }
        public bool EngravingPattern2 { get; set; }
        public bool EngravingPattern3 { get; set; }
        public decimal EngravingAngle { get; set; }
        public string PixelArtDrawShapeScriptText { get; set; } = "";

        /// <summary>Bir rengi uretimin disinda birak.</summary>
        public bool ExceptColorEnabled { get; set; }
        public Color ExceptColor { get; set; } = Color.White;

        /// <summary>Gri deger haritasi - renk analizini form yapiyor, motor okuyor.</summary>
        public List<GrayProp> GrayValueMap { get; set; } = new List<GrayProp>();

        /// <summary>Mil komutu ac/kapa yerine toggle mi.</summary>
        public bool SpindleToggle { get; set; }

        /* ---- on isleme: renk duzeltme ve indirgeme ----
         *
         * Bu alanlar uretim DEGIL hazirlik icin. Ayni istek nesnesinde duruyorlar
         * cunku formda da ayni kontrol kumesi: kullanici bir kez ayarliyor, hem
         * onizleme hem uretim ondan besleniyor. Ikiye bolmek koprude de iki nesne
         * tasimak demekti. */

        /// <summary>Kaydirici degerleri (TrackBar.Value) - tamsayi.</summary>
        public int Brightness { get; set; }
        public int Contrast { get; set; }
        public int Gamma { get; set; } = 100;
        public int HueShift { get; set; }
        public int Saturation { get; set; }
        public int BWThreshold { get; set; } = 128;

        /// <summary>Kanal kirpma araliklari.</summary>
        public int RedMin { get; set; }
        public int RedMax { get; set; } = 255;
        public int GreenMin { get; set; }
        public int GreenMax { get; set; } = 255;
        public int BlueMin { get; set; }
        public int BlueMax { get; set; } = 255;

        public bool Grayscale { get; set; }
        public bool GrayscaleChannel { get; set; }
        public bool BlackWhiteEnable { get; set; }
        public bool Posterize { get; set; }
        public bool Preview { get; set; }

        /// <summary>Gri tonlamada hangi kanal baskin.</summary>
        public bool ChannelR { get; set; }
        public bool ChannelG { get; set; }
        public bool ChannelB { get; set; }
        public bool ChannelC { get; set; }
        public bool ChannelM { get; set; }
        public bool ChannelY { get; set; }
        public bool ChannelK { get; set; }

        public bool FilterEdge { get; set; }
        public bool FilterHistogram { get; set; }
        public bool FilterRemoveArtefact { get; set; }

        public bool ReduceColorsDithering { get; set; }
        public bool ReduceColorsToolTable { get; set; }
        public bool ModeDither { get; set; }

        public decimal ColorPercent { get; set; }
        public decimal MaxColors { get; set; } = 16;

        /// <summary>Renk sayisi kutusunun sinirlari - kirpma bunlara gore yapiliyor.</summary>
        public decimal MaxColorsMin { get; set; } = 2;
        public decimal MaxColorsMax { get; set; } = 256;

        /// <summary>Kod secim kutusu etkin mi - tam cozunurluk karari buna bagli.</summary>
        public bool GcodeSelectionEnabled { get; set; }

        /// <summary>Renk sekmesi indeksi: 0 renk kipi, digerleri gri tonlama.</summary>
        public int ColorTab { get; set; }

        /// <summary>Tanilama gunlugu acik mi - sicak yolda satir basina Logger cagrisi var.</summary>
        public bool LogEnable { get; set; }
    }

    internal static partial class ImageGenerator
    {
        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();

        /// <summary>
        /// Ilerleme bildirimi. Eski formda dogrudan lblStatus.Text'e yaziliyordu;
        /// motorun etiket diye bir kavrami yok, bunu gostermek cagiranin isi.
        /// Baglanmazsa sessizce yutulur.
        /// </summary>
        public static Action<string> Progress { get; set; } = _ => { };

        private static void Report(string text) { Progress(text); }

        /// <summary>
        /// Gri deger haritasini siralar. Uygulamadan tasindi; artik istegin
        /// listesini siraliyor, formun statik alanini degil.
        /// </summary>
        private static void SortByGrayValue(bool invert)
        {
            if ((request.GrayValueMap == null) || (request.GrayValueMap.Count == 0))
            {
                Logger.Error("SortByGrayValue GrayValueMap is empty - do Init");
                return;
            }
            request.GrayValueMap = invert
                ? request.GrayValueMap.OrderByDescending(o => o.GrayVal).ToList()
                : request.GrayValueMap.OrderBy(o => o.GrayVal).ToList();
        }

        /* Uretim sirasinda tasinan durum. Eskiden formun alanlariydi; cogu zaten
         * static idi. Uretim tek bir islem ve arayuz ipliginden cagriliyor. */
        /* Istek de motorun durumu, parametre degil. Tasinan ~30 metodun HEPSI
         * request okuyor; parametre olarak gecirmek otuz imzayi degistirmek
         * demekti - yani tasimayi verbatim olmaktan cikarmak. */
        private static ImageGeneratorRequest request = new ImageGeneratorRequest();

        private static Bitmap originalImage;
        private static Bitmap adjustedImage;
        private static Bitmap resultImage;
        private static short[,] resultToolNrArray;
        private static int resoFactorX = 1, resoFactorY = 1;
        private static decimal resoDesiredX = 1, resoDesiredY = 1;
        private static int pixelCount = 100;
        private static bool logEnable = false;

        /// <summary>Uretilen G-code. Cagiran taraf bunu aliyor - eskiden formun alaniydi.</summary>
        public static string ImageGCode { get { return imagegcode; } }
        private static string imagegcode = "";

        /// <summary>
        /// Yatay tarama ile uretim - renk kipi ve gri tonlamali vektor yolu.
        /// Sonuc <see cref="ImageGCode"/> icinde.
        /// </summary>
        public static void GenerateHorizontal(ImageGeneratorRequest incoming, bool withToolTable, bool applyPixelArt)
        {
            Adopt(incoming);
            GenerateGCodeHorizontal(withToolTable, applyPixelArt);
        }

        /// <summary>
        /// Yukseklik/kabartma uretimi - gri deger Z ya da mil gucune yansitiliyor.
        /// </summary>
        public static void GenerateHeight(ImageGeneratorRequest incoming, bool applyPixelArt)
        {
            Adopt(incoming);
            GenerateHeightData(applyPixelArt);
        }

        /// <summary>Uretim tamponunu bosaltir - renk kipinde form Graphic.CreateGCode oncesi cagiriyor.</summary>
        public static void ClearBuffer() { finalString.Clear(); }

        /// <summary>Istegin tasidigi durumu motor alanlarina kopyalar.</summary>
        private static void Adopt(ImageGeneratorRequest incoming)
        {
            /* Ayar goruntusunu tazele. Sekil ureteciyle ayni gizli bagimlilik:
             * gri tonlama ve yukseklik yollari Graphic.Init'ten gecmiyor, yani
             * ImportSettings hic tazelenmiyordu ve Gcode.GetHeader icinde
             * importGCHeader null olabiliyordu. Ilk kez calistirildiginda cikti. */
            ImportSettings.Refresh();

            request = incoming;
            originalImage = incoming.OriginalImage;
            adjustedImage = incoming.AdjustedImage;
            resultImage = incoming.ResultImage;
            resultToolNrArray = incoming.ResultToolNrArray;
            resoFactorX = incoming.ResoFactorX;
            resoFactorY = incoming.ResoFactorY;
            resoDesiredX = incoming.ResoDesiredX;
            resoDesiredY = incoming.ResoDesiredY;
            pixelCount = incoming.PixelCount;
            logEnable = incoming.LogEnable;
        }

        private static readonly Dictionary<int, StringBuilder> gcodeByToolNr = new Dictionary<int, StringBuilder>();
        private static readonly StringBuilder finalString = new StringBuilder();

        private static readonly Dictionary<int, List<int>[]> colorMap = new Dictionary<int, List<int>[]>();
        private static int colorStart = -2, colorEnd = -2, lastTool = -2, lastLine = -2;
        private static int myToolNumber = 0;

        private static double cncCoordX;   //X
        private static double cncCoordY;   //Y
        private static double cncCoordLastX;    //Last x/y  coords for compare
        private static double cncCoordLastY;
        private static double cncPixelResoX;    // resolution = distance between pixels / lines / columns
        private static double cncPixelResoY;

        private static void GenerateGCodePreset(double startX, double startY, bool move=true)
        {
            Report("Generating GCode... ");    //Generate picture Gcode
            gcodeByToolNr.Clear();
            finalString.Clear();
            colorMap.Clear();
            colorStart = -2; colorEnd = -2; lastTool = -2; lastLine = -2;   // setColorMap startup
            Gcode.Setup(true);  // convertGraphics=true (repeat, inser sub)

            if (request.StartGrayS && request.LaserModeOnStart)
            { finalString.AppendLine("$32=1 (Lasermode on)"); }

			if (GcodeDefaults.ZEnable)
				Gcode.JobStart(finalString, "StartJob");

            if (move)
                Gcode.MoveToRapid(finalString, startX, startY, "");
            cncCoordLastZ = cncCoordZ = Gcode.OptionZAxis.Up;
        }

        private static void GenerateGCodeHorizontal(bool withToolTable, bool applyPixelArt)
        {
            if (resultImage == null)
            {
                Logger.Warn("▼▼▼ GenerateGCodeHorizontal   resultImage == null");
                return;          //if no image, do nothing
            }
            float resolX = (float)resoDesiredX;// (float)request.Reso;
            float resolY = (float)resoDesiredX;// (float)request.Reso;
            int pixelCount = resultImage.Width * resultImage.Height;
            int pixelProcessed = 0;
            int percentDone;// = 0;
            GenerateGCodePreset(0, resolY * (resultImage.Height - 1)); // 1st position
            Logger.Info("▼▼▼ GenerateGCodeHorizontal (vectorize)  pixelCount:{0}", pixelCount);

            //////////////////////////////////////////////
            // Generate Gcode lines by Horozontal scanning
            //////////////////////////////////////////////
            #region go through all pixels and setColorMap
            int positionY = resultImage.Height - 1;     //top tile
            int positionX = 0;                          //Left pixel
            Logger.Trace("    SetColorMap resultImage:{0} {1}", resultImage.Width, resultImage.Height);
            while (positionY >= 0)
            {   //Y coordinate
                cncCoordY = resolY * (float)positionY;
                while (positionX < resultImage.Width)             //From left to right
                {   //X coordinate
                    cncCoordX = resolX * (float)positionX;
                    SetColorMap(positionX, positionY);   // collect positions of same color
                    pixelProcessed++;
                    positionX++;
                }
                positionX--; positionY--; cncCoordY = resolY * (float)positionY;
                while ((positionX >= 0) & (positionY >= 0))         //From right to left
                {   //X coordinate
                    cncCoordX = resolX * (float)positionX;
                    SetColorMap(positionX, positionY);   // collect positions of same color
                    pixelProcessed++;
                    positionX--;
                }
                positionX++; positionY--;
                percentDone = (pixelProcessed * 100) / pixelCount;
                Report("Generating GCode... " + Convert.ToString(percentDone) + "%");
                /* Burada "her %10'da bir Refresh()" vardi - formun kendini yeniden
                 * cizmesi. Motorda karsiligi yok; ilerleme Report ile bildiriliyor. */
            }
            Logger.Trace("    SetColorMap colorMap:{0}", colorMap.Count);

            if ((myToolNumber >= 0) && (colorMap.ContainsKey(myToolNumber)))
                colorMap[myToolNumber][0].Add(colorEnd);

            #endregion

            imagegcode = "( Generated by GRBL-Plotter )\r\n";

            Gcode.ReduceGCode = true;
            bool useGraphics = false;
            if (withToolTable)
            {
             //   ToolTable.SortByPixelCount(false);      // sort by color area (max. first)
                if (request.SortToolsByPixel)
                    Colors.SortByPixelCount(request.SortInvert);
                else
                    Colors.SortByToolNR(request.SortInvert);

                if (applyPixelArt)
                    ConvertColorMapPixelArt();      // generate GCode from coleccted pixel positions	- GCodeFromImageCreatePixel.cs
                else
                { ConvertColorMapGraphic(resolX); useGraphics = true; }       	// generate GCode from coleccted pixel positions
            }
            else
            {
                SortByGrayValue(false);
				if (applyPixelArt)
					ConvertColorMapBWPixelArt(); 	// generate GCode from coleccted pixel positions	- GCodeFromImageCreatePixel.cs
				else
					ConvertColorMapBW(resolX);         	// generate GCode from coleccted pixel positions
            }

            Gcode.PenUp(finalString, "PU");                             // pen up
            if (!request.SpindleToggle) Gcode.SpindleOff(finalString, "Stop spindle");
            imagegcode += Gcode.GetHeader("Image import", "") + finalString.Replace(',', '.').ToString() + Gcode.GetFooter();

            if (useGraphics)
                finalString.Clear();
            Report("Done (" + Convert.ToString(pixelProcessed) + "/" + Convert.ToString(pixelCount) + ")");
            // Refresh(): formun kendini yeniden cizmesiydi - motorda karsiligi yok.
        }

        /// <summary>
        /// colorMap stores x-start and x-stop values for each line(y) in an array (color)
        /// </summary>
        private static void SetColorMap(int tmpX, int tmpY)
        {
            myToolNumber = resultToolNrArray[tmpX, (resultImage.Height - 1) - tmpY];	// will be filled in GenerateResultImage

            if ((myToolNumber >= 0) && (!colorMap.ContainsKey(myToolNumber)))   	// if ToolNr unknown, create new buffer
            {
                colorMap.Add(myToolNumber, new List<int>[resultImage.Height]);		// add array with lines
                for (int i = 0; i < resultImage.Height; i++)
                { colorMap[myToolNumber][i] = new List<int>(); }              		// add list to each line
            }

            if (lastTool != myToolNumber)                   	// if new color is in use
            {
                if (lastTool >= 0)
                    if (lastLine == tmpY)
                        colorMap[lastTool][tmpY].Add(colorEnd); // finish old color in same line
                    else if (lastLine >= 0)
                        colorMap[lastTool][lastLine].Add(colorEnd); // finish old color in last line
                colorStart = tmpX;
                colorEnd = tmpX;
                if (myToolNumber >= 0)                              // if regular toolNr
                    colorMap[myToolNumber][tmpY].Add(colorStart);   // start new color
            }
            else
            {
                if ((lastLine != tmpY) && (lastLine >= 0) && (myToolNumber >= 0)) // still same color but line change
                {
                    colorMap[myToolNumber][lastLine].Add(colorEnd); 	// finish old line
                    colorStart = tmpX;
                    colorMap[myToolNumber][tmpY].Add(colorStart);   // start new line
                }
                colorEnd = tmpX;    // still same line and same tool, just UpdateToolTip end-pos
            }
            lastTool = myToolNumber;
            lastLine = tmpY;
        }

        /// <summary>
        /// process color map and generate gcode
        /// </summary>
        private static void ConvertColorMap(float resol)
        {
            Logger.Info("▼▼  ConvertColorMap ");
            int toolNr, skipTooNr = 1;
            short key;
            List<List<PointF>> outlineList;// = new List<List<Point>>();
            PointF tmpP;
            float resoOutlineX = (float)resoDesiredX;
            float resoOutlineY = (float)resoDesiredY;
            string tmp = "";
            int pathCount = 0;
            float penWidth;
            bool useResoAsPenWidth = request.ResolutionFromPenWidth;

            for (int index = 0; index < Colors.MyPalette.Count; index++)  	// go through lists
            {
                toolNr = Colors.MyPalette[index].ToolNr;
                if (colorMap.ContainsKey(toolNr) && Colors.MyPalette[index].Use)
                {
                    finalString.AppendLine("\r\n( +++++ Tool change +++++ )");

                    Gcode.Tool(finalString, toolNr, 0, Colors.MyPalette[index].Name + " [" + ColorTranslator.ToHtml(Colors.MyPalette[index].Col) + "]");  // + svgPalette.pixelCount());
                 //   if (useResoAsPenWidth) 
                        penWidth = resoOutlineX;
                 //   else penWidth = ToolTable.IndexWidth();

                    //    Gcode.Comment(finalString, string.Format("{0} Id=\"{1}\" PenColor=\"{2}\" PenName=\"{3}\" PenWidth=\"{4:0.00}\">", XmlMarker.FigureStart, (++pathCount), ColorTranslator.ToHtml(ToolTable.IndexColor()).Substring(1), ToolTable.IndexName(), penWidth));		//toolTable.indexName()));
                    Gcode.Comment(finalString, string.Format("{0} Id=\"{1}\" PenColor=\"{2}\" PenName=\"{3}\" PenWidth=\"{4:0.00}\">", XmlMarker.GroupStart, (++pathCount), ColorTranslator.ToHtml(Colors.MyPalette[index].Col).Substring(1), Colors.MyPalette[index].Name, penWidth));		//toolTable.indexName()));
                    Gcode.ReduceGCode = false;
                    Gcode.PenUp(finalString, "PU"); // start
                    //                    gcode.MoveToRapid(finalString, 0, 0);          // move to start pos
                    Gcode.ReduceGCode = true;

                    tmp += Colors.MyPalette[index].Name + "\r\n";

                    if (request.Outline)
                    {
						Logger.Trace("ConvertColorMap -Outline  shrink:{0}  by:{1:0.000}", request.OutlineShrink, ((float)0.5 / resoOutlineX));
                        int smoothCnt = (int)request.OutlineSmoothValue;
                        if (!request.OutlineSmooth)
                            smoothCnt = 0;
                        outlineList = Vectorize.GetPaths(resultToolNrArray, adjustedImage.Width, adjustedImage.Height, (short)toolNr, smoothCnt, (float)0.5 / resoOutlineX, request.OutlineShrink);// half pen-width in pixels
                        int cnt = 0;
                        float tmpY;
                        foreach (List<PointF> path in outlineList)
                        {
                            if (path.Count > 0)
                            {
                                cnt++;
                                tmpP = path[0];
                                tmpY = (adjustedImage.Height - 1) - tmpP.Y; // start point
                                                                            //    Gcode.Comment(finalString, string.Format("{0} ToolNr=\"{1}\">", XmlMarker.ContourStart, cnt));
                                Gcode.Comment(finalString, string.Format("{0} Id=\"{1}\" Geometry=\"Contour\" PenColor=\"{2}\" PenWidth=\"{3:0.00}\">", XmlMarker.FigureStart, cnt, ColorTranslator.ToHtml(Colors.MyPalette[index].Col).Substring(1), penWidth));
                                Gcode.MoveToRapid(finalString, tmpP.X * resoOutlineX, tmpY * resoOutlineY, "");          // move to start pos
                                Gcode.PenDown(finalString, "PD");// " contour "+cnt);
                                foreach (PointF aP in path)
                                {
                                    tmpY = (adjustedImage.Height - 1) - aP.Y;
                                    Gcode.MoveTo(finalString, aP.X * resoOutlineX, tmpY * resoOutlineY, "");
                                }
                                tmpY = (adjustedImage.Height - 1) - tmpP.Y;
                                Gcode.PenUp(finalString, "PU");
                                //    Gcode.Comment(finalString, string.Format("{0}>", XmlMarker.ContourEnd));
                                Gcode.Comment(finalString, string.Format("{0}>", XmlMarker.FigureEnd));
                            }
                        }
                        shrink = 0.4f;// 0.8f;          // shrink value in pixels!
                        if (request.OutlineShrink)
                            shrink = resoOutlineX * resoFactorX * 1.2f;   // mm/px * factor * 1,6
                        tmp += "\r\nTool Nr " + toolNr + " Points: " + cnt + " \r\n" + Vectorize.logList.ToString();
                    }
                    else
                        shrink = 0;

                    if (request.Fill)
                    {
						Logger.Trace("ConvertColorMap -Fill  shrink:{0}  by:{1:0.000}", request.OutlineShrink, shrink);
                        int factor = resoFactorX;
                        int start = factor / 2;
                        // if (request.OutlineShrink)
                        //     start = factor; 
                        // if shrink, adapt start and stop posditions
                        //    Gcode.Comment(finalString, string.Format("{0}>", XmlMarker.FillStart));
                        Gcode.Comment(finalString, string.Format("{0} Id=\"{1}\" Geometry=\"Fill\" PenColor=\"{2}\" PenWidth=\"{3:0.00}\">", XmlMarker.FigureStart, pathCount, ColorTranslator.ToHtml(Colors.MyPalette[index].Col).Substring(1), penWidth));
                        if (shrink > 0)
                        {
                            int pos1, pos2, min, max, minO, maxO, center;
                            int pxOffset = (int)(shrink / (float)resoDesiredX);
                            key = (short)toolNr;
                            for (int y = start; y < resultImage.Height; y += factor)  // go through all lines
                            {
                                if (colorMap[key][y].Count > 1)
                                {
                                    for (int k = 0; k < colorMap[key][y].Count; k += 2)
                                    {
                                        pos1 = colorMap[key][y][k];
                                        pos2 = colorMap[key][y][k + 1];
                                        min = Math.Min(pos1, pos2);
                                        max = Math.Max(pos1, pos2);
                                        minO = min + pxOffset;
                                        maxO = max - pxOffset;
                                        center = (min + max) / 2;
                                        if (minO < maxO)
                                        {
                                            colorMap[key][y][k] = minO;
                                            colorMap[key][y][k + 1] = maxO;
                                        }
                                        else if ((minO > max) || (maxO < min))
                                        {
                                            colorMap[key][y][k] = -1;
                                            colorMap[key][y][k + 1] = -1;
                                        }
                                        else
                                        {
                                            colorMap[key][y][k] = center;
                                            colorMap[key][y][k + 1] = center;
                                        }
                                    }
                                }
                            }
                        }
                        key = (short)toolNr;
                        for (int y = start; y < resultImage.Height; y += factor)  // go through all lines
                        {
                            while (colorMap[key][y].Count > 1)          // start at line 0 and check line by line
                                DrawColorMap(resol, key, y, 0, true);
                        }
                        //    Gcode.Comment(finalString, string.Format("{0}>", XmlMarker.FillEnd));
                        Gcode.Comment(finalString, string.Format("{0}>", XmlMarker.FigureEnd));
                    }
                    //   Gcode.Comment(finalString, string.Format("{0}>", XmlMarker.FigureEnd));
                    Gcode.Comment(finalString, string.Format("{0}>", XmlMarker.GroupEnd));
                }
            }
            //            System.Windows.Forms.Clipboard.SetText(tmp);
        }


        /// <summary>
        /// process color map and generate gcode
        /// </summary>
        private static void ConvertColorMapGraphic(float resol)
        {
            Logger.Info("▼▼  ConvertColorMap Graphic");
            int toolNr, skipTooNr = 1;
            short key;
            List<List<PointF>> outlineList;// = new List<List<Point>>();
            PointF tmpP;
            float resoOutlineX = (float)resoDesiredX;
            float resoOutlineY = (float)resoDesiredY;
            string toolColor;
            int pathCount = 0;
            float penWidth;
            bool useResoAsPenWidth = request.ResolutionFromPenWidth;
            double startX, startY;

            ImportVisuals.PathBackground.Reset();
            Graphic.CleanUp();
            Graphic.Init(Graphic.SourceType.ImageForm, "", null, null);
            Graphic.SetType("Image");


            for (int index = 0; index < Colors.MyPalette.Count; index++)  	// go through lists
            {
                toolNr = Colors.MyPalette[index].ToolNr;
                toolColor = ColorTranslator.ToHtml( Colors.MyPalette[index].Col).Substring(1);

                if (colorMap.ContainsKey(toolNr) && Colors.MyPalette[index].Use)
                {
                    Graphic.SetPenColor(toolColor);
                    Graphic.SetPenFill(toolColor);
                    Graphic.SetPenWidth(resoOutlineX.ToString());
                    Graphic.SetGeometry("Outline");

                    if (request.Outline)
                    {
                        Logger.Trace("ConvertColorMap -Outline  shrink:{0}  by:{1:0.000}", request.OutlineShrink, ((float)0.5 / resoOutlineX));
                        int smoothCnt = (int)request.OutlineSmoothValue;
                        if (!request.OutlineSmooth)
                            smoothCnt = 0;
                        outlineList = Vectorize.GetPaths(resultToolNrArray, adjustedImage.Width, adjustedImage.Height, (short)toolNr, smoothCnt, (float)0.5 / resoOutlineX, request.OutlineShrink);// half pen-width in pixels
                        int cnt = 0;
                        float tmpY;
                        foreach (List<PointF> path in outlineList)
                        {
                            if (path.Count > 0)
                            {
                                cnt++;
                                tmpP = path[0];
                                tmpY = (adjustedImage.Height - 1) - tmpP.Y; // start point

                                startX = tmpP.X * resoOutlineX;
                                startY = tmpY * resoOutlineY;
                                Graphic.StartPath(startX, startY);
                        //        Graphic.StartPath(tmpP.X * resoOutlineX, tmpY * resoOutlineY);
                                foreach (PointF aP in path)
                                {
                                    tmpY = (adjustedImage.Height - 1) - aP.Y;
                                    Graphic.AddLine(aP.X * resoOutlineX, tmpY * resoOutlineY);
                                }
                                tmpY = (adjustedImage.Height - 1) - tmpP.Y;
                                Graphic.AddLine(startX, startY);
                                Graphic.StopPath();
                            }
                        }
                        shrink = 0.4f;// 0.8f;          // shrink value in pixels!
                        if (request.OutlineShrink)
                            shrink = resoOutlineX * resoFactorX * 1.2f;   // mm/px * factor * 1,6
                    }
                    else
                        shrink = 0;

                    if (request.Fill)
                    {
                        Logger.Trace("ConvertColorMap -Fill  shrink:{0}  by:{1:0.000}", request.OutlineShrink, shrink);
                        int factor = resoFactorX;
                        int start = factor / 2;
                        // if (request.OutlineShrink)
                        //     start = factor; 
                        // if shrink, adapt start and stop posditions
                        //    Gcode.Comment(finalString, string.Format("{0}>", XmlMarker.FillStart));
                        Graphic.SetGeometry("Fill");
                  //      Gcode.Comment(finalString, string.Format("{0} Id=\"{1}\" Geometry=\"Fill\" PenColor=\"{2}\" PenWidth=\"{3:0.00}\">", XmlMarker.FigureStart, pathCount, ColorTranslator.ToHtml(Colors.MyPalette[index].Col).Substring(1), penWidth));
                        if (shrink > 0)
                        {
                            int pos1, pos2, min, max, minO, maxO, center;
                            int pxOffset = (int)(shrink / (float)resoDesiredX);
                            key = (short)toolNr;
                            for (int y = start; y < resultImage.Height; y += factor)  // go through all lines
                            {
                                if (colorMap[key][y].Count > 1)
                                {
                                    for (int k = 0; k < colorMap[key][y].Count; k += 2)
                                    {
                                        pos1 = colorMap[key][y][k];
                                        pos2 = colorMap[key][y][k + 1];
                                        min = Math.Min(pos1, pos2);
                                        max = Math.Max(pos1, pos2);
                                        minO = min + pxOffset;
                                        maxO = max - pxOffset;
                                        center = (min + max) / 2;
                                        if (minO < maxO)
                                        {
                                            colorMap[key][y][k] = minO;
                                            colorMap[key][y][k + 1] = maxO;
                                        }
                                        else if ((minO > max) || (maxO < min))
                                        {
                                            colorMap[key][y][k] = -1;
                                            colorMap[key][y][k + 1] = -1;
                                        }
                                        else
                                        {
                                            colorMap[key][y][k] = center;
                                            colorMap[key][y][k + 1] = center;
                                        }
                                    }
                                }
                            }
                        }
                        key = (short)toolNr;
                        for (int y = start; y < resultImage.Height; y += factor)  // go through all lines
                        {
                            while (colorMap[key][y].Count > 1)          // start at line 0 and check line by line
                                DrawColorMapGraphic(resol, key, y, 0, true);
                        }
                        //    Gcode.Comment(finalString, string.Format("{0}>", XmlMarker.FillEnd));
                   //     Gcode.Comment(finalString, string.Format("{0}>", XmlMarker.FigureEnd));
                    }
                    //   Gcode.Comment(finalString, string.Format("{0}>", XmlMarker.FigureEnd));
                //    Gcode.Comment(finalString, string.Format("{0}>", XmlMarker.GroupEnd));
                }
            }
            //            System.Windows.Forms.Clipboard.SetText(tmp);
            Logger.Trace("●●●● Create Image");
       //     Graphic.CreateGCode();      	// result is saved as stringbuilder in Graphic.GCode;

        }

        /// <summary>
        /// process color map and generate gcode
        /// </summary>
        private static void ConvertColorMapBW(float resol)
        {
            Logger.Info("▼▼  ConvertColorMapBW ");
            short key;
            List<List<PointF>> outlineList;// = new List<List<Point>>();
            PointF tmpP;
            float resoOutlineX = (float)resoDesiredX;
            float resoOutlineY = (float)resoDesiredY;
            int pathCount = 0;
            SortByGrayValue(false);
            short grayVal;

            for (int index = 0; index <= 255; index++)  // go through possible gray values
            {
                key = (short)index;           // if tool-nr == known key go on
                if (request.GrayValueMap[index].Use)
                    if (logEnable) Logger.Trace("ConvertColorMapBW  index:{0}  key:{1}   use:{2}", index, key, request.GrayValueMap[index].Use);

                if (colorMap.ContainsKey(key) && (request.GrayValueMap[index].Use))
                {
                    finalString.AppendLine("\r\n( +++++ Tool change +++++ )");

                    //    Gcode.Comment(finalString, string.Format("{0} Id=\"{1}\" PenColor=\"{2}\" PenName=\"{3}\" PenWidth=\"{4:0.00}\">", XmlMarker.FigureStart, (++pathCount), ColorTranslator.ToHtml(GroupColor.FromArgb(key,key,key)).Substring(1), key, resol));        //toolTable.indexName()));
                    Gcode.Comment(finalString, string.Format("{0} Id=\"{1}\" PenColor=\"{2}\" PenName=\"{3}\" PenWidth=\"{4:0.00}\">", XmlMarker.GroupStart, (++pathCount), ColorTranslator.ToHtml(Color.FromArgb(key, key, key)).Substring(1), key, resol));     //toolTable.indexName()));
                    Gcode.ReduceGCode = false;
                    Gcode.PenUp(finalString, "PU"); // start
                    //                    gcode.MoveToRapid(finalString, 0, 0);          // move to start pos
                    Gcode.ReduceGCode = true;

                    if (request.Outline)
                    {
                        int smoothCnt = (int)request.OutlineSmoothValue;
                        if (!request.OutlineSmooth)
                            smoothCnt = 0;

                        grayVal = request.GrayValueMap[index].GrayVal;
                        outlineList = Vectorize.GetPaths(resultToolNrArray, adjustedImage.Width, adjustedImage.Height, grayVal, smoothCnt, (float)0.5 / resoOutlineX, request.OutlineShrink);// half pen-width in pixels
                        int cnt = 0;
                        float tmpY;
                        foreach (List<PointF> path in outlineList)
                        {
                            if (path.Count > 0)
                            {
                                cnt++;
                                tmpP = path[0];
                                tmpY = (adjustedImage.Height - 1) - tmpP.Y; // start point
                                                                            //    Gcode.Comment(finalString, string.Format("{0} ToolNr=\"{1}\">", XmlMarker.ContourStart, cnt));
                                Gcode.Comment(finalString, string.Format("{0} Id=\"{1}\" Geometry=\"Contour\" PenColor=\"{2}\" PenWidth=\"{3:0.00}\">", XmlMarker.FigureStart, cnt, ColorTranslator.ToHtml(Color.FromArgb(key, key, key)).Substring(1), resol));
                                Gcode.MoveToRapid(finalString, tmpP.X * resoOutlineX, tmpY * resoOutlineY, "");          // move to start pos
                                Gcode.PenDown(finalString, "PD");// " contour "+cnt);
                                foreach (PointF aP in path)
                                {
                                    tmpY = (adjustedImage.Height - 1) - aP.Y;
                                    Gcode.MoveTo(finalString, aP.X * resoOutlineX, tmpY * resoOutlineY, "");
                                }
                                tmpY = (adjustedImage.Height - 1) - tmpP.Y;
                                Gcode.PenUp(finalString, "PU");
                                //    Gcode.Comment(finalString, string.Format("{0}>", XmlMarker.ContourEnd));
                                Gcode.Comment(finalString, string.Format("{0}>", XmlMarker.FigureEnd));
                            }
                        }
                        shrink = 0.4f;// 0.8f;          // shrink value in pixels!
                        if (request.OutlineShrink)
                            shrink = resoOutlineX * resoFactorX * 1.2f;   // mm/px * factor * 1,6
                    }
                    else
                        shrink = 0;

                    if (request.Fill)
                    {
                        int factor = resoFactorX;
                        int start = factor / 2;
                        // if (request.OutlineShrink)
                        //     start = factor; 
                        // if shrink, adapt start and stop posditions
                        //   Gcode.Comment(finalString, string.Format("{0}>", XmlMarker.FillStart));
                        Gcode.Comment(finalString, string.Format("{0} Id=\"{1}\" Geometry=\"Fill\" PenColor=\"{2}\" PenWidth=\"{3:0.00}\">", XmlMarker.FigureStart, pathCount, ColorTranslator.ToHtml(Color.FromArgb(key, key, key)).Substring(1), resol));
                        if (shrink > 0)
                        {
                            int pos1, pos2, min, max, minO, maxO, center;
                            int pxOffset = (int)(shrink / (float)resoDesiredX);
                            for (int y = start; y < resultImage.Height; y += factor)  // go through all lines
                            {
                                if (colorMap[key][y].Count > 1)
                                {
                                    for (int k = 0; k < colorMap[key][y].Count; k += 2)
                                    {
                                        pos1 = colorMap[key][y][k];
                                        pos2 = colorMap[key][y][k + 1];
                                        min = Math.Min(pos1, pos2);
                                        max = Math.Max(pos1, pos2);
                                        minO = min + pxOffset;
                                        maxO = max - pxOffset;
                                        center = (min + max) / 2;
                                        if (minO < maxO)
                                        {
                                            colorMap[key][y][k] = minO;
                                            colorMap[key][y][k + 1] = maxO;
                                        }
                                        else if ((minO > max) || (maxO < min))
                                        {
                                            colorMap[key][y][k] = -1;
                                            colorMap[key][y][k + 1] = -1;
                                        }
                                        else
                                        {
                                            colorMap[key][y][k] = center;
                                            colorMap[key][y][k + 1] = center;
                                        }
                                    }
                                }
                            }
                        }

                        for (int y = start; y < resultImage.Height; y += factor)  // go through all lines
                        {
                            while (colorMap[key][y].Count > 1)          // start at line 0 and check line by line
                                DrawColorMap(resol, key, y, 0, true);
                        }
                        //    Gcode.Comment(finalString, string.Format("{0}>", XmlMarker.FillEnd));
                        Gcode.Comment(finalString, string.Format("{0}>", XmlMarker.FigureEnd));
                    }
                    //    Gcode.Comment(finalString, string.Format("{0}>", XmlMarker.FigureEnd));
                    Gcode.Comment(finalString, string.Format("{0}>", XmlMarker.GroupEnd));
                }
            }
        }



        private static float shrink = 0.5f;
        /// <summary>
        /// check recursive line by line for same color near by, by given x-value
        /// </summary>
        private static void DrawColorMap(float reso, int toolNr, int line, int startIndex, bool first)
        {
            int start, stop, newIndex;
            float coordY = reso * (float)line;
            int factor = resoFactorX;

            if (colorMap[toolNr][line].Count > 1)   // at least two numbers needed: start, stop
            {
                if ((startIndex % 2 == 0) && ((startIndex + 1) < colorMap[toolNr][line].Count)) // get start,stop pair
                {   // if startIndex is even, then start = start of gcode
                    start = colorMap[toolNr][line][startIndex];     // inital start of color
                    stop = colorMap[toolNr][line][startIndex + 1];  // inital stop of color
                    colorMap[toolNr][line].RemoveRange(startIndex, 2);  // remove pair from list - needs to be drawn just once
                }
                else
                {   // if its odd, get stop-pos first, but this is start for gcode
                    start = colorMap[toolNr][line][startIndex];     // inital stop of color
                    stop = colorMap[toolNr][line][startIndex - 1];    // inital start of color
                    colorMap[toolNr][line].RemoveRange(startIndex - 1, 2);  // remove pair from list - needs to be drawn just once
                }
                //     float tmpShrink = shrink;
                //     if (start > stop) tmpShrink = -shrink;
                float tmpShrink = 0;
                if ((start >= 0) && (stop >= 0) && (request.Fill))
                {
                    float coordX = reso * (float)start + tmpShrink;
                    if (first)                                              // is this inital first call?
                    {
                        Gcode.MoveToRapid(finalString, coordX, coordY, "1st pos.");     // move to start pos
                        Gcode.PenDown(finalString, "PD");
                        first = false;
                    }
                    else
                        Gcode.MoveTo(finalString, coordX, coordY, "");          // move to start pos
                    coordX = reso * (float)stop - tmpShrink;
                    Gcode.MoveTo(finalString, coordX, coordY, "");              // move to end pos
                }
                if (line < (resultImage.Height - factor - 1))
                {
                    var nextLine = colorMap[toolNr][line + factor];      // check for start-pos nearby in next line
                    bool end = true;
                    //int dir = Math.Sign(tmpShrink);
                    int sfactor = (int)(factor * 1.5);

                    if (start < stop)                                   // comming from left, search from rigth to left
                    {
                        for (int k = stop + sfactor; k >= start - sfactor; k--)
                        {
                            newIndex = nextLine.IndexOf(k);             // first check direction were I came from
                            if (newIndex >= 0)                          // entry found
                            {
                                DrawColorMap(reso, toolNr, line + factor, newIndex, first);  // go on with next line
                                end = false;
                                break;
                            }
                        }
                    }
                    else
                    {                                                   // comming from right, search from left to right
                        for (int k = stop - sfactor; k <= start + sfactor; k++)
                        {
                            newIndex = nextLine.IndexOf(k);             // first check direction were I came from
                            if (newIndex >= 0)                          // entry found
                            {
                                DrawColorMap(reso, toolNr, line + factor, newIndex, first);  // go on with next line
                                end = false;
                                break;
                            }
                        }
                    }

                    if (end)
                    { Gcode.PenUp(finalString, "PU"); } // end 1
                }
                else
                    Gcode.PenUp(finalString, "PU"); // end 2
            }
        }

        /// <summary>
        /// check recursive line by line for same color near by, by given x-value
        /// </summary>
        private static void DrawColorMapGraphic(float reso, int toolNr, int line, int startIndex, bool first)
        {
            int start, stop, newIndex;
            float coordY = reso * (float)line;
            int factor = resoFactorX;

            if (colorMap[toolNr][line].Count > 1)   // at least two numbers needed: start, stop
            {
                if ((startIndex % 2 == 0) && ((startIndex + 1) < colorMap[toolNr][line].Count)) // get start,stop pair
                {   // if startIndex is even, then start = start of gcode
                    start = colorMap[toolNr][line][startIndex];     // inital start of color
                    stop = colorMap[toolNr][line][startIndex + 1];  // inital stop of color
                    colorMap[toolNr][line].RemoveRange(startIndex, 2);  // remove pair from list - needs to be drawn just once
                }
                else
                {   // if its odd, get stop-pos first, but this is start for gcode
                    start = colorMap[toolNr][line][startIndex];     // inital stop of color
                    stop = colorMap[toolNr][line][startIndex - 1];    // inital start of color
                    colorMap[toolNr][line].RemoveRange(startIndex - 1, 2);  // remove pair from list - needs to be drawn just once
                }
                //     float tmpShrink = shrink;
                //     if (start > stop) tmpShrink = -shrink;
                float tmpShrink = 0;
                if ((start >= 0) && (stop >= 0) && (request.Fill))
                {
                    float coordX = reso * (float)start + tmpShrink;
                    if (first)                                              // is this inital first call?
                    {
                        Graphic.StartPath(coordX, coordY);
                        //    Gcode.MoveToRapid(finalString, coordX, coordY, "1st pos.");     // move to start pos
                        //    Gcode.PenDown(finalString, "PD");
                        first = false;
                    }
                    else
                        Graphic.AddLine(coordX, coordY);
                    //    Gcode.MoveTo(finalString, coordX, coordY, "");          // move to start pos
                    coordX = reso * (float)stop - tmpShrink;
                  //  Gcode.MoveTo(finalString, coordX, coordY, "");              // move to end pos
                    Graphic.AddLine(coordX, coordY);
                }
                if (line < (resultImage.Height - factor - 1))
                {
                    var nextLine = colorMap[toolNr][line + factor];      // check for start-pos nearby in next line
                    bool end = true;
                    //int dir = Math.Sign(tmpShrink);
                    int sfactor = (int)(factor * 1.5);

                    if (start < stop)                                   // comming from left, search from rigth to left
                    {
                        for (int k = stop + sfactor; k >= start - sfactor; k--)
                        {
                            newIndex = nextLine.IndexOf(k);             // first check direction were I came from
                            if (newIndex >= 0)                          // entry found
                            {
                                DrawColorMapGraphic(reso, toolNr, line + factor, newIndex, first);  // go on with next line
                                end = false;
                                break;
                            }
                        }
                    }
                    else
                    {                                                   // comming from right, search from left to right
                        for (int k = stop - sfactor; k <= start + sfactor; k++)
                        {
                            newIndex = nextLine.IndexOf(k);             // first check direction were I came from
                            if (newIndex >= 0)                          // entry found
                            {
                                DrawColorMapGraphic(reso, toolNr, line + factor, newIndex, first);  // go on with next line
                                end = false;
                                break;
                            }
                        }
                    }

                    if (end)
                    {
                        Graphic.StopPath();
                     //   Gcode.PenUp(finalString, "PU");
                    } // end 1
                }
                else
                    Graphic.StopPath();
                  //  Gcode.PenUp(finalString, "PU"); // end 2
            }
        }

        private static float cncCoordZ;
        private static float cncCoordLastZ;

        private static void GenerateHeightData(bool applyPixelArt)
        {
            Logger.Debug("generateHeightData horizontal:{0}  useZ:{1}", request.EngravingPattern1, request.StartGrayZ);
            if (adjustedImage == null) return;                //if no image, do nothing

            cncPixelResoX = (float)request.ResoX;           // resolution = distance between pixels / lines / columns
            cncPixelResoY = (float)request.ResoY;
            double resoRatioYX = cncPixelResoY / cncPixelResoX;
            double penWidth = cncPixelResoY;

            resultImage = new Bitmap(adjustedImage);        // adjustedImage is shown in preview, resultImage will be scanned

            if (request.EngravingPattern1)        // horizontal no change
            { }
            else if (request.EngravingPattern2)                // if diagonal, take account of 45° angle
            {
                int factor = (int)Math.Round(resoRatioYX) + 1;
                //          resoRatioYX = factor;
                cncPixelResoX = cncPixelResoY * 1.414f / factor;
                cncPixelResoY = cncPixelResoX;// cncPixelResoY * 1.414f; 
            }
            else
            { cncPixelResoY = cncPixelResoX; }

            int newWidth = (int)((float)request.Width / cncPixelResoX);
            int newHeigth = (int)((float)request.Height / cncPixelResoY);

            if (request.PixelArt)
            {
                newWidth = originalImage.Width * (int)request.PixelArtDotsPerPixel;
                newHeigth = originalImage.Height * (int)request.PixelArtDotsPerPixel;
            }

            if ((newWidth > 0) && (newHeigth > 0))
            {
                AForge.Imaging.Filters.ResizeNearestNeighbor filterResize = new AForge.Imaging.Filters.ResizeNearestNeighbor(newWidth, newHeigth);
                resultImage = filterResize.Apply(adjustedImage);
            }
            //     int pixelCount = resultImage.Width * resultImage.Height;
            //     int pixelProcessed = 0;
            int percentDone;

            int pixelPosY;                  			// top/botom pixel
            int pixelPosX;                  			// Left/right pixel
            bool useZnotS = request.StartGrayZ;       // calculate Z-value or S-value
                                                        //       bool useLaserOnly = request.LaserOnly;
                                                        //     bool backAndForth = !request.OnlyLeftToRight;
            bool relative = request.Compress;         // true;
                                                        //     bool firstValue;//, firstLine=true;

            int pixelValLast, pixelValNow, pixelValNext;    // gray-values at pixel pos
            cncCoordLastX = cncCoordX = 0;
            cncCoordLastY = cncCoordY = 0;

            if (request.EngravingLine)        // horizontal
                GenerateGCodePreset(0, cncPixelResoY * (resultImage.Height - 1), false);    // gcode.setup, -jobStart, PenUp, -G0 to 1st pos.
            else if (request.EngravingPattern2)
                GenerateGCodePreset(0, 0, false);    // gcode.setup, -jobStart, PenUp, -G0 to 1st pos.
            else
            {
                cncCoordLastX = cncCoordX = cncPixelResoX * resultImage.Width * (float)request.SpiralCenterX;  // start pos
                cncCoordLastY = cncCoordY = cncPixelResoY * resultImage.Height * (float)request.SpiralCenterY;
                GenerateGCodePreset(cncCoordX, cncCoordY);
            }

            bool pixelArtSpecial = applyPixelArt && request.StartGraySpecial;
            string pixelArtSource = "";
            long lineCount = 0;

            if (applyPixelArt)
            {
                penWidth = (double)request.PixelArtDotSize;
            }
            if (pixelArtSpecial)
            {
                Gcode.OptionZAxis.Enable = false;
                Gcode.OptionPWM.Enable = false;
                Gcode.Comment(finalString, string.Format("{0} Min=\"{1:0.000}\" Max=\"{2:0.000}\" Width=\"{3:0.000}\" />", XmlMarker.HalftoneZ, request.SpecialTop, request.SpecialBottom, penWidth));
                specialCodeValue1 = request.CodeValue1;
                if (specialCodeValue1.Length > 0)
                    pixelArtSource = specialCodeValue1.Substring(specialCodeValue1.Length - 1);
            }
            else if (useZnotS)   // set 2D-View display option to translate S/Z value to pen width
            {
                Gcode.OptionZAxis.Enable = true;
                Gcode.OptionPWM.Enable = false;
                Gcode.Comment(finalString, string.Format("{0} Min=\"{1:0.000}\" Max=\"{2:0.000}\" Width=\"{3:0.000}\" />", XmlMarker.HalftoneZ, request.ZTop, request.ZBottom, penWidth));
                pixelArtSource = "Z";
            }
            else
            {
                Gcode.OptionZAxis.Enable = false;
                Gcode.OptionPWM.Enable = true;
                Gcode.Comment(finalString, string.Format("{0} Min=\"{1:0.000}\" Max=\"{2:0.000}\" Width=\"{3:0.000}\" />", XmlMarker.HalftoneS, request.STop, request.SBottom, penWidth));
                pixelArtSource = "S";
            }
            if (applyPixelArt)
            {
                Gcode.Comment(finalString, string.Format("{0} Source=\"{1}\" />", XmlMarker.PixelArt, pixelArtSource));
                Gcode.Comment(finalString, string.Format("{0} Id=\"{1}\" PenColor=\"black\" PenWidth=\"{2:0.00}\">", XmlMarker.FigureStart, 1, 0.01));
            }
            else
                Gcode.Comment(finalString, string.Format("{0} Id=\"{1}\" PenColor=\"black\" >", XmlMarker.FigureStart, 1));
            finalString.AppendFormat("F{0}\r\n", Gcode.GcodeXYFeed);    // set feedrate

            if (applyPixelArt)
            {
                Logger.Info("Create halftone Pixel Art width:{0} height:{1} resoX:{2} resoY:{3}", resultImage.Width, resultImage.Height, cncPixelResoX, cncPixelResoY);
                lineCount=CreatePixelPatternHeight(resultImage.Width, resultImage.Height, useZnotS, pixelArtSpecial);
            }
            else if (request.EngravingLine)        // line by line with angle
            {
                Logger.Info("Create halftone spiral width:{0} height:{1} resoX:{2} resoY:{3}", resultImage.Width, resultImage.Height, cncPixelResoX, cncPixelResoY);
                scanCNCPos.Clear();
                CreateLinePattern((double)request.ResoY, cncPixelResoX, (double)request.EngravingAngle, resultImage.Width, resultImage.Height);
                if (request.EngravingCross)
                    CreateLinePattern((double)request.ResoY, cncPixelResoX, 90 + (double)request.EngravingAngle, resultImage.Width, resultImage.Height);
                // FillToolListElements path with brightnes values
                CreateScanPath(resultImage.Width, resultImage.Height, 0, 0);// resultImage.Width, resultImage.Height);
                                                                            // improove path
                                                                            //    RemoveIntermediateSteps();
                ApplyScanPath(useZnotS, relative, true);
            }
            else if (request.EngravingPattern3)        // spiral
            {
                Logger.Info("Create halftone spiral width:{0} height:{1} resoX:{2} resoY:{3}", resultImage.Width, resultImage.Height, cncPixelResoX, cncPixelResoY);
                CreateSpiral((double)request.ResoY, cncPixelResoX, Math.Sqrt(resultImage.Width * resultImage.Width + resultImage.Height * resultImage.Height));
                // FillToolListElements path with brightnes values
                CreateScanPath(resultImage.Width, resultImage.Height, resultImage.Width * (double)request.SpiralCenterX, resultImage.Height * (double)request.SpiralCenterY);
                // improove path
                RemoveIntermediateSteps();
                ApplyScanPath(useZnotS, relative);
            }
            else
            {
                Logger.Info("Create halftone external path width:{0} height:{1} resoX:{2} resoY:{3}", resultImage.Width, resultImage.Height, cncPixelResoX, cncPixelResoY);
                CreateFrom2DView(cncPixelResoX);
                CreateScanPath(resultImage.Width, resultImage.Height, resultImage.Width * (double)request.SpiralCenterX, resultImage.Height * (double)request.SpiralCenterY);
                RemoveIntermediateSteps();
                ApplyScanPath(useZnotS, relative);
            }


            if (relative) { finalString.AppendLine("G90"); }
            Gcode.Comment(finalString, string.Format("{0}>", XmlMarker.FigureEnd));
            Gcode.JobEnd(finalString, "EndJob");
            if (request.StartGrayS && request.LaserModeOffEnd)
            { finalString.AppendLine("$32=0 (Lasermode off)"); }

            imagegcode = "";// "( Generated by GRBL-Plotter )\r\n";
            imagegcode += Gcode.GetHeader("Image import", "", lineCount) + finalString.Replace(',', '.').ToString() + Gcode.GetFooter();
        }

        /*      private int GetPixelValue(int picX, int picY, bool useZ)
              {
                  if ((picX < 0) || (picY < 0) || (picX >= resultImage.Width) || (picY >= resultImage.Height))
                      return useZ ? 255 : 0;
                  GroupColor myColor = resultImage.GetPixel(picX, (resultImage.Height - 1) - picY);    // Get pixel color
                  int brightness = (int)Math.Round((double)(myColor.R + myColor.G + myColor.B) / 3);        // calc height FF=white, 0=black
                  if (myColor.A < 128)        // assume transparency as white
                      return useZ ? 255 : 0;
                  if ((request.ExceptColorEnabled) && (request.ExceptColor == myColor))    //added 2021-12-24
                      return useZ ? 255 : 0;
                  if (useZ)
                  { return brightness; }      // calc height FF=white, 0=black
                  else
                  { return (int)((255 - brightness) * (float)(request.SBottom - request.STop)) / 255; }
              }*/
        private static int GetPixelBrightnes(double picX, double picY)
        {
            if ((picX < 0) || (picY < 0) || (picX >= resultImage.Width) || (picY >= resultImage.Height))
                return 255;
            Color myColor = resultImage.GetPixel((int)picX, (resultImage.Height - 1) - (int)picY);    // Get pixel color
            int brightness = (int)Math.Round((double)(myColor.R + myColor.G + myColor.B) / 3);        // calc height FF=white, 0=black
            if (myColor.A < 128)        // assume transparency as white
                return 255;
            if ((request.ExceptColorEnabled) && (request.ExceptColor == myColor))    //added 2021-12-24
                return 255;
            return brightness;       // calc height FF=white, 0=black
        }

        private static void SetCommandFloat(double pixelPosX, double pixelPosY, int bright, bool useZnotS, bool relative)
        {
            if (bright > 255) { bright = 255; }
            if (bright < 0) { bright = 0; }
            int height = 255 - bright;    // pixelVal 0=black, 255=white
            string SZ;
            if (useZnotS)
            {
                cncCoordZ = (float)request.ZTop - height * (float)(request.ZTop - request.ZBottom) / 255;    // calc Z value
                if (relative) { SZ = string.Format("Z{0}", Gcode.FrmtNum(cncCoordZ - cncCoordLastZ)); }
                else { SZ = string.Format("Z{0}", Gcode.FrmtNum(cncCoordZ)); }
                if (SetXYCommandFloat(pixelPosX, pixelPosY, SZ, useZnotS, relative))
                    cncCoordLastZ = cncCoordZ;
            }
            else
            {
                int sVal = (int)Math.Abs((float)request.STop + (((255 - bright) * (float)(request.SBottom - request.STop)) / 255));
                SZ = string.Format("S{0}", sVal);// Math.Round(request.STop + sVal)); 
                SetXYCommandFloat(pixelPosX, pixelPosY, SZ, useZnotS, relative);
            }

        }
        /*       private void SetCommand(int pixelPosX, int pixelPosY, int pixelVal, bool useZnotS, bool relative)
               {
                   int height = 255 - pixelVal;    // pixelVal 0=black, 255=white
                   string SZ;
                   if (useZnotS)
                   {
                       cncCoordZ = (float)request.ZTop - height * (float)(request.ZTop - request.ZBottom) / 255;    // calc Z value
                       if (relative) { SZ = string.Format("Z{0:0.##}", (cncCoordZ - cncCoordLastZ)); }
                       else { SZ = string.Format("Z{0}", Gcode.FrmtNum(cncCoordZ)); }
                       cncCoordLastZ = cncCoordZ;
                   }
                   else
                   { SZ = string.Format("S{0}", Math.Round(request.STop + pixelVal)); }

                   SetXYCommand(pixelPosX, pixelPosY, SZ, relative);
               }*/
        private static bool SetXYCommandFloat(double pixelPosX, double pixelPosY, string SZ, bool useZnotS, bool relative)
        {
            cncCoordX = cncPixelResoX * pixelPosX;
            cncCoordY = cncPixelResoY * pixelPosY;
            double difX = cncCoordX - cncCoordLastX;
            double difY = cncCoordY - cncCoordLastY;
            bool wasSend = false;
            if (relative)
            {
                string x = (difX != 0) ? string.Format("X{0:0.##}", difX) : "";
                string y = (difY != 0) ? string.Format("Y{0:0.##}", difY) : "";
                if ((x != "") || (y != ""))
                {
                    string finalCommand = string.Format("{0}{1}{2}\r\n", x, y, SZ);
                    if (finalCommand.Length > 1)
                    {
                        finalString.AppendFormat("{0}", finalCommand); //finalString.AppendFormat("{0}{1}{2}\r\n", x,y,SZ);
                        wasSend = true;
                    }
                }
            }
            else
            {
                if ((difX != 0) || (difY != 0))
                {
                    finalString.AppendFormat("G{0} X{1} Y{2} {3}\r\n", Gcode.FrmtCode(1), Gcode.FrmtNum(cncCoordX), Gcode.FrmtNum(cncCoordY), SZ);
                    wasSend = true;
                }      // set absolute position
            }
            cncCoordLastX = cncCoordX;
            cncCoordLastY = cncCoordY;
            return wasSend;
        }
        /*    private static void SetXYCommand(int pixelPosX, int pixelPosY, string SZ, bool relative)
            {
                cncCoordX = cncPixelResoX * (float)pixelPosX;
                cncCoordY = cncPixelResoY * (float)pixelPosY;
                if (relative)
                {
                    double difX = cncCoordX - cncCoordLastX; string x = (difX != 0) ? string.Format("X{0:0.##}", difX) : "";
                    double difY = cncCoordY - cncCoordLastY; string y = (difY != 0) ? string.Format("Y{0:0.##}", difY) : "";
                    if ((x != "") || (y != ""))
                        finalString.AppendFormat("{0}{1}{2}\r\n", x, y, SZ);
                }
                else
                { finalString.AppendFormat("G{0} X{1} Y{2} {3}\r\n", Gcode.FrmtCode(1), Gcode.FrmtNum(cncCoordX), Gcode.FrmtNum(cncCoordY), SZ); }      // set absolute position
                cncCoordLastX = cncCoordX;
                cncCoordLastY = cncCoordY;
            }*/

        private static readonly List<ImgPoint> scanCNCPos = new List<ImgPoint>();
        private static void ApplyScanPath(bool useZnotS, bool relative, bool linearMove = false)
        {
            int pixelValLast, pixelValNow, pixelValNext;
            double pixelPosX, pixelPosY;    // gray-values at pixel pos
            if (scanCNCPos.Count <= 2)
                return;

            bool isPenUp = false;
            bool noPen = !useZnotS && request.LaserOnly;
            bool doPenUpLater = false;
            Logger.Trace("applyScanPath noPen:{0}", noPen);

            cncCoordLastZ = cncCoordZ = Gcode.OptionZAxis.Up;
            pixelValLast = -1; pixelValNow = pixelValNext = scanCNCPos[0].brightnes;    // GetPixelValue(scanCNCPos[0].X, scanCNCPos[0].Y, useZnotS);

            if (relative) { finalString.AppendLine("G91G1 (relative mode)"); }
            for (int i = 1; i < scanCNCPos.Count - 1; i++)
            {
                pixelPosX = scanCNCPos[i].X;
                pixelPosY = scanCNCPos[i].Y;
                if ((pixelPosX < 0) || (pixelPosY < 0) || (scanCNCPos[i].brightnes < 0))
                {   // do pen-up
                    if (!noPen && !isPenUp)
                    {
                        if (relative)
                        {
                            doPenUpLater = true;
                        }
                        else
                        {
                            //       finalString.AppendLine("G90 (absolute mode 1)"); }  // switch to absolute
                            Gcode.PenUp(finalString, "PU");
                            cncCoordLastZ = cncCoordZ = Gcode.OptionZAxis.Up;
                            //    if (relative) { finalString.AppendLine("G91G1 (relative mode 1)"); }
                        }
                    }
                    isPenUp = true;
                    continue;
                }
                else
                {
                    cncCoordX = cncPixelResoX * pixelPosX;
                    cncCoordY = cncPixelResoY * pixelPosY;
                    if (scanCNCPos[i].brightnes < 0)    // keep pen-up
                    {
                        if (!noPen && !isPenUp)
                        {
                            if (relative)
                            {
                                doPenUpLater = true;
                            }
                            else
                            {
                                //finalString.AppendLine("G90 (absolute mode 2 )"); }  // switch to absolute
                                Gcode.PenUp(finalString, "PU");
                                cncCoordLastZ = cncCoordZ = Gcode.OptionZAxis.Up;
                            } //if (relative) { finalString.AppendLine("G91G1 (relative mode 2)"); }
                        }
                        isPenUp = true;
                        continue;
                    }
                    // do pen-down
                    if (isPenUp)
                    {
                        if (relative)
                        {
                            finalString.AppendLine("G90 (absolute mode 3)");
                            if (doPenUpLater)
                            {
                                Gcode.PenUp(finalString, "PU");
                                cncCoordLastZ = cncCoordZ = Gcode.OptionZAxis.Up;
                            }
                        }  // switch to absolute
                        //Gcode.MoveToRapid(finalString, cncCoordX, cncCoordY,"");
                        //   finalString.AppendFormat("G{0} X{1} Y{2} F10000\r\n", Gcode.FrmtCode(1), Gcode.FrmtNum(cncCoordX), Gcode.FrmtNum(cncCoordY));
                        //   if (useZnotS) finalString.AppendFormat("G{0} Z{1} (PU)\r\n", Gcode.FrmtCode(0), Gcode.FrmtNum(Gcode.Up)); //Gcode.PenUp(finalString, "PU");
                        //   cncCoordLastZ = cncCoordZ = Gcode.Up;
                        finalString.AppendFormat("G{0} X{1} Y{2}\r\n", Gcode.FrmtCode(0), Gcode.FrmtNum(cncCoordX), Gcode.FrmtNum(cncCoordY));

                        if (useZnotS)
                        {   // move z down
                            //    finalString.AppendFormat("G{0} X{1} Y{2} Z{3} F{4} (PD)\r\n", Gcode.FrmtCode(1), Gcode.FrmtNum(cncCoordX), Gcode.FrmtNum(cncCoordY), Gcode.FrmtNum(request.ZTop), Gcode.GcodeXYFeed);
                            finalString.AppendFormat("Z{0} F{1} (PD)\r\n", Gcode.FrmtNum(request.ZTop), Gcode.GcodeXYFeed);
                            cncCoordLastZ = cncCoordZ = (float)request.ZTop;
                        }
                        else
                        {   // move servo down and delay
                            //   finalString.AppendFormat("G{0} X{1} Y{2} F{3} S{4} (PD)\r\n", Gcode.FrmtCode(1), Gcode.FrmtNum(cncCoordX), Gcode.FrmtNum(cncCoordY), Gcode.GcodeXYFeed, Math.Round(request.STop));
                            if (!noPen)
                            {
                                finalString.AppendFormat("F{0} S{1} (PD)\r\n", Gcode.GcodeXYFeed, Math.Round(request.STop));
                                finalString.AppendFormat("G{0} P{1}\r\n", Gcode.FrmtCode(4), Gcode.FrmtNum(ImportSettings.Current.importGCPWMDlyUp));
                            }
                        }
                        cncCoordLastZ = cncCoordZ = (float)request.ZTop;
                        if (relative) { finalString.AppendFormat("G91G1 (relative mode 3)\r\n"); }

                        isPenUp = false;
                        cncCoordLastX = cncCoordX;
                        cncCoordLastY = cncCoordY;
                    }

                    pixelValNext = scanCNCPos[i + 1].brightnes;

                    if ((pixelValNow != pixelValLast) || (pixelValNow != pixelValNext))
                    { SetCommandFloat(pixelPosX, pixelPosY, pixelValNow, useZnotS, relative); }
                    else
                    { if (!linearMove && useZnotS) SetXYCommandFloat(pixelPosX, pixelPosY, "", useZnotS, relative); }

                    Gcode.lastz = cncCoordZ;
                }
                pixelValLast = pixelValNow; pixelValNow = pixelValNext;
            }
        }

        private static void CreateScanPath(int width, int height, double offsetX, double offsetY)
        {   //scanPixelPos.Clear();
            Logger.Trace("createScanPath width:{0:0.00} height:{1:0.00}", width, height);
            double x, y;
            int brightnes;
            for (int k = 0; k < scanCNCPos.Count; k++)
            {
                x = (scanCNCPos[k].X / cncPixelResoX + offsetX);
                y = (scanCNCPos[k].Y / cncPixelResoX + offsetY);
                if (scanCNCPos[k].brightnes == 0)
                {
                    scanCNCPos[k] = new ImgPoint(x, y, -2);
                    continue;
                }
                //if ((x != oldX) || (y != oldY))
                {
                    if ((x < 0) || (x >= width)) { x = -1; }
                    if ((y < 0) || (y >= height)) { y = -1; }
                    brightnes = GetPixelBrightnes(x, y);
                    if ((request.PenUpOnZero) && (brightnes == 255))
                        brightnes = -1;
                    scanCNCPos[k] = new ImgPoint(x, y, brightnes);
                }
            }
        }

        private static void CreateLinePattern(double distance, double step, double angle, double width, double height)
        {
            bool oneDirection = request.OnlyLeftToRight;
            Logger.Trace("CreateLinePattern distance:{0} step:{1} angle:{2}", distance, step, angle);
            if ((distance <= 0))
                return;

            double r = Math.Sqrt(width * width + height * height) / 2;

            // Rotation information
            double ca = Math.Cos((angle - 90) * Math.PI / 180);
            double sa = Math.Sin((angle - 90) * Math.PI / 180);

            // Translation information
            double cx = 0 + (width / 2);
            double cy = 0 + (height / 2);

            double x1, y1, x2, y2, dx, dy, deltaX, deltaY;
            bool changeDirection = false;

            if (request.EngravingTopDown)
                for (double i = -r; i < r; i += distance)
                { if (!CreateLine(i)) continue; }
            else
                for (double i = r; i > -r; i -= distance)
                { if (!CreateLine(i)) continue; }

            bool CreateLine(double i)
            {
                x1 = cx + (i * ca) + (r * sa);
                y1 = cy + (i * sa) - (r * ca);
                x2 = cx + (i * ca) - (r * sa);
                y2 = cy + (i * sa) + (r * ca);

                if ((x1 < 0 && x2 < 0) || (x1 > width && x2 > width))
                    return false;   // continue;
                if ((y1 < 0 && y2 < 0) || (y1 > height && y2 > height))
                    return false;   // continue;

                if (!oneDirection && changeDirection)
                {
                    dx = x2; dy = y2;
                    x2 = x1; y2 = y1;
                    x1 = dx; y1 = dy;
                    deltaX = -step * Math.Cos(angle * Math.PI / 180);
                    deltaY = -step * Math.Sin(angle * Math.PI / 180);
                }
                else
                {
                    dx = x1; dy = y1;
                    deltaX = step * Math.Cos(angle * Math.PI / 180);
                    deltaY = step * Math.Sin(angle * Math.PI / 180);
                }
                scanCNCPos.Add(new ImgPoint(x1, y1, 1));

                int safe = (int)(Math.Sqrt((x2 - x1) * (x2 - x1) + (y2 - y1) * (y2 - y1)) / step * 1.5);//1000;
                while ((safe-- > 0))
                {
                    dx += deltaX;
                    dy += deltaY;
                    scanCNCPos.Add(new ImgPoint(dx, dy, 1));

                    if ((Math.Abs(dx - x2) <= Math.Abs(deltaX)) && (Math.Abs(dy - y2) <= Math.Abs(deltaY)))
                        break;
                }

                scanCNCPos.Add(new ImgPoint(x2, y2, 0));
                changeDirection = !changeDirection;
                return true;
            }
        }

        private static void CreateSpiral(double distance, double step, double maxR)
        {
            scanCNCPos.Clear();
            Logger.Trace("CreateSpiral distance:{0} step:{1} maxR:{2}", distance, step, maxR);
            if ((distance <= 0) || (maxR <= distance))
                return;
            double r = 0, a = 0, x, y;
            double aDeg = 0, deltaDeg;

            try
            {
                while (r < maxR)
                {
                    x = Math.Cos(a) * r;
                    y = -Math.Sin(a) * r;
                    scanCNCPos.Add(new ImgPoint(x, y, 1));
                    deltaDeg = (Math.Atan(step / r) * 180 / Math.PI);   // step width should be pixel distance
                    aDeg += deltaDeg; r += distance * deltaDeg / 360;                // 1 deg step, 1 distance/turn
                    a = (aDeg * Math.PI / 180);
                }
            }
            catch (Exception err)
            {
                AppHost.ReportException("CreateSpiral scanCNCPos.Count=" + scanCNCPos.Count + " " + err.Message + " ---");
                Logger.Error(err, "Could not create spiral, scanCNCPos.Count:{0}  r:{1}   maxR:{2}", scanCNCPos.Count, r, maxR);
                ImportNotifier.Show("Error: " + err.Message + " \r\n\r\nPattern is may not complete.\r\nTry with higher Line distance", "Error");
            }
        }

        private static void CreateFrom2DView(double step)
        {
            scanCNCPos.Clear();
            Logger.Trace("createFrom2DView G2G3:{0}", AppHost.LoadedCodeHasArcs());

            if (AppHost.LoadedCodePath(scanCNCPos, (float)step))  // get X,Y-pos and G-nr
            { }
        }

        private static void RemoveIntermediateSteps()
        {
            Logger.Trace("RemoveIntermediateSteps start");

            int brightnesNext, brightnesNow, brightnesLast;
            double angleNext;                       // when adjacent line segments have the same angle - end point of first can be removed 
            double angleNow = 0;                       // when adjacent line segments have the same angle - end point of first can be removed 
            double angleLast = 0;
            int removed = 0;
            if (scanCNCPos.Count > 3)
            {
                System.Windows.Point pointNext;
                System.Windows.Point pointNow = new System.Windows.Point(scanCNCPos[scanCNCPos.Count - 2].X, scanCNCPos[scanCNCPos.Count - 2].Y);
                brightnesNow = scanCNCPos[scanCNCPos.Count - 2].brightnes;
                brightnesLast = scanCNCPos[scanCNCPos.Count - 1].brightnes;
                for (int i = (scanCNCPos.Count - 3); i > 0; i--)
                {
                    brightnesNext = scanCNCPos[i].brightnes;
                    pointNext = new System.Windows.Point(scanCNCPos[i].X, scanCNCPos[i].Y);
                    angleNext = GcodeMath.GetAlpha(pointNext, pointNow);
                    if ((brightnesNext == brightnesNow) && (brightnesNow == brightnesLast) && (brightnesNow >= 0) && IsEqual(angleNext, angleNow) && IsEqual(angleNow, angleLast))
                    {
                        if (((i + 2) < scanCNCPos.Count))
                        {
                            scanCNCPos.RemoveAt(i + 1);
                            removed++;
                        }
                    }
                    else
                    {
                        angleLast = angleNow;
                        angleNow = angleNext;
                    }

                    pointNow = pointNext;
                    brightnesLast = brightnesNow;
                    brightnesNow = brightnesNext;
                }
            }
            Logger.Trace("RemoveIntermediateSteps removed:{0}", removed);
        }
        private static bool IsEqual(double a, double b)
        { return (Math.Abs(a - b) < 0.001); }
        /// <summary>
        /// process color map and generate gcode
        /// </summary>
        private static double pixelArtDotWidth = 1;
        private static double pixelArtGapWidth = 0.1;
        private static double pixelArtDistance = 1.1;
        private static double pixelArtPenRadius = 0.2;
        private static bool pixelArtFill = false;

        private static string specialCodeBefore = "G90 G1 Z1 F1000";
        private static string specialCodeValue1 = "G91 A";
        private static string specialCodeValue2 = "F10000";
        private static string specialCodeAfter = "G90 G0 Z5";


        private static StringBuilder pixelArtShapeScript = new StringBuilder();
        private static void ConvertColorMapPixelArt()
        {
            pixelArtDotWidth = (double)request.PixelArtDotSize;
            pixelArtGapWidth = (double)request.PixelArtGapSize;
            pixelArtDistance = pixelArtDotWidth + pixelArtGapWidth;
            pixelArtPenRadius = (double)request.PixelArtShapePenDiameter / 2;
            pixelArtFill = request.PixelArtShapeFill;
            pixelArtShapeScript.Clear();

            string pixelArtSource = "S";
            if (request.StartGrayZ)
                pixelArtSource = "Z";
            specialCodeValue1 = request.CodeValue1;
            if (request.StartGraySpecial && (specialCodeValue1.Length > 1))
            {
                pixelArtSource = specialCodeValue1.Substring(specialCodeValue1.Length - 1);
            }
            Logger.Info("▼▼  ConvertColorMapPixelArt  px-dist:{0}  colorMapCount:{1}", pixelArtDistance, colorMap.Count);
            Gcode.Comment(finalString, string.Format("{0} Source=\"{1}\" Dot-count=\"{2}\"/>", XmlMarker.PixelArt, pixelArtSource, (resultImage.Width * resultImage.Height)));
            int toolNr, skipTooNr = 1;
        //   short key;
            PointF tmpP;
            int pathCount = 0;

            double gCodeWidth = pixelArtDotWidth / 2;
            if (request.PixelArtShape)
                gCodeWidth = pixelArtPenRadius * 2;

            int drawType = CheckDrawShapeType();

            for (int index = 0; index < Colors.MyPalette.Count; index++)  	// go through lists
            {
         //       ToolTable.SetIndex(index);                      	// set index in class
          //      key = (short)ToolTable.IndexToolNR();               // if tool-nr == known key go on
             //   key = (short)(index + 1);                                             //    if (ToolTable.IndexSelected())
                                                                                      //        if (logEnable) Logger.Trace("ConvertColorMapPixelArt  index:{0}  key:{1}   IndexSelected:{2}  colorMap.ContainsKey:{3}  color:{4}", index, key, ToolTable.IndexSelected(), colorMap.ContainsKey(key), ToolTable.IndexColor());
                toolNr = Colors.MyPalette[index].ToolNr;
                if (colorMap.ContainsKey(toolNr) && Colors.MyPalette[index].Use)//                ToolTable.IndexSelected())
                {
                  //  toolNr = key;                               // use tool in palette order
                 //   if (request.SkipToolOrder)
                 //       toolNr = skipTooNr++;                   // or start tool-nr at 1

                    finalString.AppendLine("\r\n( +++++ Tool change +++++ )");

                    Gcode.Tool(finalString, toolNr, 0, Colors.MyPalette[index].Name + " [" + ColorTranslator.ToHtml(Colors.MyPalette[index].Col) + "]");  // + svgPalette.pixelCount());

                    Gcode.Comment(finalString, string.Format("{0} Id=\"{1}\" PenColor=\"{2}\" PenName=\"{3}\" PenWidth=\"{4:0.00}\">", XmlMarker.GroupStart, (++pathCount), ColorTranslator.ToHtml(Colors.MyPalette[index].Col).Substring(1), Colors.MyPalette[index].Name, gCodeWidth));		//toolTable.indexName()));
                    Gcode.ReduceGCode = false;
                    Gcode.PenUp(finalString, "PU"); // start

                    if (drawType < 2)
                        Gcode.ReduceGCode = true;

                    int factor = resoFactorX;
                    int start = 0;// factor / 2;

                    Gcode.Comment(finalString, string.Format("{0} Id=\"{1}\" Geometry=\"Pixel\" PenColor=\"{2}\" PenWidth=\"{3:0.00}\">", XmlMarker.FigureStart, pathCount, ColorTranslator.ToHtml(Colors.MyPalette[index].Col).Substring(1), gCodeWidth));
                    Logger.Trace("adaptRadius = pixelArtDotWidth / 2 - pixelArtPenRadius; {0}  {1}", pixelArtDotWidth, pixelArtPenRadius);

                    Logger.Trace("▼▼▼ DrawColorMapPixelArt toolNr:{0}  start:{1}  drawType:{2}", toolNr, start, drawType);
                    for (int y = start; y < resultImage.Height; y += factor)  // go through all lines
                    {
                        while (colorMap[toolNr][y].Count > 1)          // start at line 0 and check line by line
                            DrawColorMapPixelArt(toolNr, y, 0, drawType);
                    }
                    Gcode.Comment(finalString, string.Format("{0}>", XmlMarker.FigureEnd));
                    Gcode.Comment(finalString, string.Format("{0}>", XmlMarker.GroupEnd));
                }
            }
        }

        /// <summary>
        /// process color map and generate gcode
        /// </summary>
        private static void ConvertColorMapBWPixelArt()
        {
            pixelArtDotWidth = (double)request.PixelArtDotSize;
            pixelArtGapWidth = (double)request.PixelArtGapSize;
            pixelArtDistance = pixelArtDotWidth + pixelArtGapWidth;
            pixelArtPenRadius = (double)request.PixelArtShapePenDiameter / 2;
            pixelArtFill = request.PixelArtShapeFill;
            pixelArtShapeScript.Clear();

            string pixelArtSource = "S";
            if (request.StartGrayZ)
                pixelArtSource = "Z";
            if (request.StartGraySpecial)
                pixelArtSource = specialCodeValue1.Substring(specialCodeValue1.Length - 1);

            Logger.Info("▼▼  ConvertColorMapBWPixelArt reso:{0}", pixelArtDistance);
            Gcode.Comment(finalString, string.Format("{0} Source=\"{1}\" />", XmlMarker.PixelArt, pixelArtSource));
            short key;
            PointF tmpP;
            int pathCount = 0;
            SortByGrayValue(false);
            short grayVal;

            int drawType = CheckDrawShapeType();

            for (int index = 0; index <= 255; index++)  // go through possible gray values
            {
                key = (short)index;           // if tool-nr == known key go on
                if (request.GrayValueMap[index].Use)
                    if (logEnable) Logger.Trace("ConvertColorMapBWPixelArt  index:{0}  key:{1}   use:{2}  colorMap.ContainsKey:{3}", index, key, request.GrayValueMap[index].Use, colorMap.ContainsKey(key));

                if (colorMap.ContainsKey(key) && (request.GrayValueMap[index].Use))
                {
                    finalString.AppendLine("\r\n( +++++ Tool change +++++ )");

                    Gcode.Comment(finalString, string.Format("{0} Id=\"{1}\" PenColor=\"{2}\" PenName=\"{3}\" PenWidth=\"{4:0.00}\">", XmlMarker.GroupStart, (++pathCount), ColorTranslator.ToHtml(Color.FromArgb(key, key, key)).Substring(1), key, pixelArtDistance));     //toolTable.indexName()));
                    Gcode.ReduceGCode = false;
                    Gcode.PenUp(finalString, "PU"); // start

                    if (drawType < 2)
                        Gcode.ReduceGCode = true;

                    int factor = resoFactorX;
                    int start = factor / 2;

                    Gcode.Comment(finalString, string.Format("{0} Id=\"{1}\" Geometry=\"Pixel\" PenColor=\"{2}\" PenWidth=\"{3:0.00}\">", XmlMarker.FigureStart, pathCount, ColorTranslator.ToHtml(Color.FromArgb(key, key, key)).Substring(1), pixelArtDistance));

                    Logger.Trace("▼▼▼ DrawColorMapPixelArt toolNr:{0}  start:{1}  drawType:{2}", key, start, drawType);
                    for (int y = start; y < resultImage.Height; y += factor)  // go through all lines
                    {
                        while (colorMap[key][y].Count > 1)          // start at line 0 and check line by line
                            DrawColorMapPixelArt(key, y, 0, drawType);
                    }
                    Gcode.Comment(finalString, string.Format("{0}>", XmlMarker.FigureEnd));
                    Gcode.Comment(finalString, string.Format("{0}>", XmlMarker.GroupEnd));
                }
            }
        }

        private static int CheckDrawShapeType()
        {
            int drawType = 0;
            if (request.PixelArtDrawShapeRect)
            { drawType = 1; }
            if (request.PixelArtDrawShapeScript)
            {
                drawType = 2;
                Gcode.ReduceGCode = false;

                string command = request.PixelArtDrawShapeScriptText;
                if (string.IsNullOrEmpty(command))
                    return drawType;

                if (!command.StartsWith("(") && command.Contains("\\"))
                {
                    string file = AppHost.ResolvePath(command);
                    if (File.Exists(file))
                    {
                        Gcode.SetSubroutine(command, 89);

                        Gcode.PenDown(pixelArtShapeScript, "PD");
                        pixelArtShapeScript.AppendFormat("M98 P89 (pixel art)\r\n");
                        Gcode.PenUp(pixelArtShapeScript, "PU");
                        return drawType;
                    }
                    else
                    {
                        Gcode.PenDown(pixelArtShapeScript, "PD");
                        pixelArtShapeScript.AppendFormat("(Script not found)\r\n");
                        Gcode.PenUp(pixelArtShapeScript, "PU");
                        Logger.Warn("ProcessCommands Script/file does not exists: {0} -> {1}", command, file);
                    }
                }
                else
                {
                    string[] commands = command.Split(';');

                    Gcode.PenDown(pixelArtShapeScript, "PD");
                    foreach (string cmd in commands)
                    { pixelArtShapeScript.AppendFormat("{0}\r\n", cmd); }
                    Gcode.PenUp(pixelArtShapeScript, "PU");
                }
            }
            return drawType;
        }

        /// <summary>
        /// check recursive line by line for same color near by, by given x-value
        /// </summary>
        private static void DrawColorMapPixelArt(int toolNr, int line, int startIndex, int drawType)
        {
            int start, stop, newIndex;
            int factor = resoFactorX;
            bool useZnotS = request.StartGrayZ;
            bool drawShape = request.PixelArtShape;
            bool drawSpecial = request.StartGraySpecial;
            double coordY = pixelArtDistance * (double)line + pixelArtDistance / 2;
        //    Logger.Trace("▼▼▼ DrawColorMapPixelArt special:{0}  useZ:{1}  shape:{2}", drawSpecial, useZnotS, drawShape);

            if (colorMap[toolNr][line].Count > 1)   // at least two numbers needed: start, stop
            {
                if ((startIndex % 2 == 0) && ((startIndex + 1) < colorMap[toolNr][line].Count)) // get start,stop pair
                {   // if startIndex is even, then start = start of gcode
                    start = colorMap[toolNr][line][startIndex];     // inital start of color
                    stop = colorMap[toolNr][line][startIndex + 1];  // inital stop of color
                    colorMap[toolNr][line].RemoveRange(startIndex, 2);  // remove pair from list - needs to be drawn just once
                }
                else
                {   // if its odd, get stop-pos first, but this is start for gcode
                    start = colorMap[toolNr][line][startIndex];     // inital stop of color
                    stop = colorMap[toolNr][line][startIndex - 1];    // inital start of color
                    colorMap[toolNr][line].RemoveRange(startIndex - 1, 2);  // remove pair from list - needs to be drawn just once
                }

                if ((start >= 0) && (stop >= 0))
                {
                    double coordX;

                    int pdir = 1;
                    if (stop < start) pdir = -1;
                    for (int px = start; px != stop; px += pdir)
                    {
                        coordX = pixelArtDistance * (double)px + pixelArtDistance / 2;
                        //    Gcode.MoveToRapid(finalString, coordX, coordY, "pixel");     // move to start pos
                        if (drawShape)
                            SetShapeColorMap(finalString, drawType, coordX, coordY);
                        else
                        {
                            Gcode.MoveToRapid(finalString, coordX, coordY, "pixel");     // move to start pos
                            SetPixelColorMap(finalString, useZnotS);
                        }
                    }
                    coordX = pixelArtDistance * stop + pixelArtDistance / 2;
                    //    Gcode.MoveToRapid(finalString, coordX, coordY, "pixel");     // move to start pos
                    if (drawShape)
                        SetShapeColorMap(finalString, drawType, coordX, coordY);
                    else
                    {
                        Gcode.MoveToRapid(finalString, coordX, coordY, "pixel");     // move to start pos
                        SetPixelColorMap(finalString, useZnotS);
                    }
                }
                if (line < (resultImage.Height - factor - 1))
                {
                    var nextLine = colorMap[toolNr][line + factor];      // check for start-pos nearby in next line

                    int sfactor = 0;// (int)(factor * 1.5);

                    if (start < stop)                                   // comming from left, search from rigth to left
                    {
                        for (int k = stop + sfactor; k >= start - sfactor; k--)
                        {
                            newIndex = nextLine.IndexOf(k);             // first check direction were I came from
                            if (newIndex >= 0)                          // entry found
                            {
                                DrawColorMapPixelArt(toolNr, line + factor, newIndex, drawType);  // go on with next line
                                                                                                  //   end = false;
                                break;
                            }
                        }
                    }
                    else
                    {                                                   // comming from right, search from left to right
                        for (int k = stop - sfactor; k <= start + sfactor; k++)
                        {
                            newIndex = nextLine.IndexOf(k);             // first check direction were I came from
                            if (newIndex >= 0)                          // entry found
                            {
                                DrawColorMapPixelArt(toolNr, line + factor, newIndex, drawType);  // go on with next line
                                                                                                  //     end = false;
                                break;
                            }
                        }
                    }
                }
            }
        }

        private static void SetShapeColorMap(StringBuilder finalString, int drawType, double centerX, double centerY, bool upDown = true)
        {
            double adaptRadius = pixelArtDotWidth / 2 - pixelArtPenRadius;
            if (drawType == 0)
            {
                /* circle */
                if (upDown)
                {
                    Gcode.MoveToRapid(finalString, centerX - adaptRadius, centerY, "");
                    Gcode.PenDown(finalString, "(PD)");
                }
                Gcode.Arc(finalString, 2, centerX - adaptRadius, centerY, adaptRadius, 0, "");

                if (pixelArtFill && (adaptRadius - pixelArtPenRadius > pixelArtPenRadius))
                {
                    for (double i = adaptRadius - pixelArtPenRadius; i > 0; i -= pixelArtPenRadius)
                    {
                        Gcode.MoveTo(finalString, centerX - i, centerY, "");
                        Gcode.Arc(finalString, 2, centerX - i, centerY, i, 0, "");
                    }
                }
                if (upDown) Gcode.PenUp(finalString, "(PU)");
            }
            else if (drawType == 1)
            {
                /* rectangle */
                if (upDown)
                {
                    Gcode.MoveToRapid(finalString, centerX - adaptRadius, centerY - adaptRadius, "");
                    Gcode.PenDown(finalString, "(PD)");
                }
                Gcode.MoveTo(finalString, centerX - adaptRadius, centerY + adaptRadius, "");
                Gcode.MoveTo(finalString, centerX + adaptRadius, centerY + adaptRadius, "");
                Gcode.MoveTo(finalString, centerX + adaptRadius, centerY - adaptRadius, "");
                Gcode.MoveTo(finalString, centerX - adaptRadius, centerY - adaptRadius, "");
                if (pixelArtFill && (adaptRadius - pixelArtPenRadius > pixelArtPenRadius))
                {
                    for (double i = adaptRadius - pixelArtPenRadius; i > 0; i -= pixelArtPenRadius)
                    {
                        Gcode.MoveTo(finalString, centerX - i, centerY + i, "");
                        Gcode.MoveTo(finalString, centerX + i, centerY + i, "");
                        Gcode.MoveTo(finalString, centerX + i, centerY - i, "");
                        Gcode.MoveTo(finalString, centerX - i, centerY - i, "");
                    }
                }

                if (upDown) Gcode.PenUp(finalString, "(PU)");
            }
            else if (drawType == 2)
            {
                string command = request.PixelArtDrawShapeScriptText;
                upDown = true;// request.PixelArtShapeUpDown;
                Gcode.MoveToRapid(finalString, centerX - adaptRadius, centerY - adaptRadius, "");

                finalString.Append(pixelArtShapeScript);
            }
        }

        private static void SetPixelColorMap(StringBuilder finalString, bool useZnotS)
        {
            if (useZnotS)
            {
                finalString.AppendFormat("G{0} Z{1} F{2} (PD)\r\n", Gcode.FrmtCode(1), Gcode.FrmtNum(request.ZBottom), Gcode.OptionZAxis.Feed);
                finalString.AppendFormat("G{0} Z{1} (PU)\r\n", Gcode.FrmtCode(0), Gcode.FrmtNum(Gcode.OptionZAxis.Up));
                cncCoordLastZ = cncCoordZ = (float)request.ZTop;
            }
            else
            {
                finalString.AppendFormat("S{0} (PD)\r\n", Math.Round(request.SBottom));
                finalString.AppendFormat("G{0} P{1}\r\n", Gcode.FrmtCode(4), Gcode.FrmtNum(ImportSettings.Current.importGCPWMDlyDown));
                finalString.AppendFormat("S{0} (PU DOT)\r\n", Math.Round(request.STop));
                finalString.AppendFormat("G{0} P{1}\r\n", Gcode.FrmtCode(4), Gcode.FrmtNum(ImportSettings.Current.importGCPWMDlyUp));
            }
        }

        private static long CreatePixelPatternHeight(int width, int height, bool useZnotS, bool special)
        {
            pixelArtDotWidth = (double)request.PixelArtDotSize;
            pixelArtGapWidth = (double)request.PixelArtGapSize;
            pixelArtDistance = pixelArtDotWidth + pixelArtGapWidth;

            specialCodeBefore = request.CodeBefore;
            specialCodeValue1 = request.CodeValue1;
            specialCodeValue2 = request.CodeValue2;
            specialCodeAfter = request.CodeAfter;

            bool drawShape = request.PixelArtShape;
            int drawType = 0;
            if (request.PixelArtDrawShapeRect)
                drawType = 1;

            int dotLineCount = 4;
            if (!special)
            {
                if (useZnotS) { dotLineCount = 3; }
                else { dotLineCount = 5; }
            }
            long lineCount = width * height * dotLineCount;

            Logger.Trace("▼▼▼ CreatePixelPatternHeight  Img-width:{0}  Img-heigth:{1} resultImg-w:{2}  resultImg-h:{3:0.0000}  cncPixelResoX:{4:0.0000}  resoDesiredX:{5:0.0000}  useZ:{6}  special:{7}", width, height, resultImage.Width, resultImage.Height, cncPixelResoX, resoDesiredX, useZnotS, special);
            int x, y;
            for (y = 0; y < height; y++)
            {
                for (x = 0; x < width; x++)
                {
                    ApplyPixelValueHeight(x, y);		// left to right
                }
                if (++y < height)
                {
                    for (x = width - 1; x >= 0; x--)
                    {
                        ApplyPixelValueHeight(x, y);	// right to left
                    }
                }
            }
            return lineCount;

            void ApplyPixelValueHeight(int xx, int yy)
            {
                double pixelPosX = pixelArtDistance * xx;
                double pixelPosY = pixelArtDistance * yy;
                double adaptRadius = pixelArtDotWidth / 2 - pixelArtPenRadius;
                int brightnes = GetPixelBrightnes(xx, yy);          // resultImage
                if ((request.PenUpOnZero) && (brightnes == 255))
                {
                    brightnes = -1;
                    return;
                }
                cncCoordLastZ = cncCoordZ = Gcode.OptionZAxis.Up;

                // move to xy position
                if (drawShape)
                    finalString.AppendFormat("G{0} X{1} Y{2}\r\n", Gcode.FrmtCode(0), Gcode.FrmtNum(pixelPosX - adaptRadius), Gcode.FrmtNum(pixelPosY));
                else
                    finalString.AppendFormat("G{0} X{1} Y{2}\r\n", Gcode.FrmtCode(0), Gcode.FrmtNum(pixelPosX), Gcode.FrmtNum(pixelPosY));

                // apply brightnes as Gcode value as Z, S or special
                SetPixelHeight(brightnes, useZnotS, special, false);

                if (!special)
                {	// apply up movement for Z or S
                    if (drawShape)
                    {
                        Gcode.Arc(finalString, 2, pixelPosX - adaptRadius, pixelPosY, adaptRadius, 0, "");
                        // SetShapeColorMap(finalString, drawType, pixelPosX, pixelPosX, false);
                    }

                    if (useZnotS)
                    {
                        finalString.AppendFormat("G{0} Z{1} (PU)\r\n", Gcode.FrmtCode(0), Gcode.FrmtNum(request.ZTop), Gcode.GcodeXYFeed);
                        cncCoordLastZ = cncCoordZ = (float)request.ZTop;
                    }
                    else
                    {
                        finalString.AppendFormat("G{0} P{1} (PD)\r\n", Gcode.FrmtCode(4), Gcode.FrmtNum(ImportSettings.Current.importGCPWMDlyDown));
                        finalString.AppendFormat("S{0} (PU DOT)\r\n", Math.Round(request.STop));
                        finalString.AppendFormat("G{0} P{1}\r\n", Gcode.FrmtCode(4), Gcode.FrmtNum(ImportSettings.Current.importGCPWMDlyUp));
                    }
                }
                cncCoordLastZ = cncCoordZ = (float)request.ZTop;

            }
        }

        private static void SetPixelHeight(int bright, bool useZnotS, bool special, bool relative)
        {
            if (bright > 255) { bright = 255; }
            if (bright < 0) { bright = 0; }
            int height = 255 - bright;    // pixelVal 0=black, 255=white
            string SZ;

            if (special)
            {	// apply code for down and up
                float sval = (float)request.SpecialTop - height * (float)(request.SpecialTop - request.SpecialBottom) / 255;
                if (specialCodeBefore != "")
                {
                    finalString.AppendFormat("{0}\r\n", specialCodeBefore);
                    finalString.AppendFormat("{0}{1}{2} (PD DOT)\r\n", specialCodeValue1, Gcode.FrmtNum(sval), specialCodeValue2);
                }
                else
                    finalString.AppendFormat("{0}{1}{2} (PD DOT)\r\n", specialCodeValue1, Gcode.FrmtNum(sval), specialCodeValue2);

                finalString.AppendFormat("{0} (PU)\r\n", specialCodeAfter);
            }
            else
            {	// apply code only for down
                if (useZnotS)
                {
                    cncCoordZ = (float)request.ZTop - height * (float)(request.ZTop - request.ZBottom) / 255;    // calc Z value
                    if (relative) { SZ = string.Format("Z{0}", Gcode.FrmtNum(cncCoordZ - cncCoordLastZ)); }
                    else { SZ = string.Format("Z{0}", Gcode.FrmtNum(cncCoordZ)); }
                    finalString.AppendFormat("G{0} {1} F{2} (PD)\r\n", Gcode.FrmtCode(1), SZ, Gcode.OptionZAxis.Feed);
                }
                else
                {
                    int sVal = (int)Math.Abs((float)request.STop + (((255 - bright) * (float)(request.SBottom - request.STop)) / 255));
                    SZ = string.Format("S{0}", sVal);
                    finalString.AppendFormat("{0} (PD)\r\n", SZ);
                }
            }
        }
    }
}
