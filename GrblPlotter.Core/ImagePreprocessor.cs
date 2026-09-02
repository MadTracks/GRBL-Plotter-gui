/*  Goruntu on isleme: renk duzeltme, indirgeme ve gri tonlama.
 *
 *  ImageGenerator'in PARTIAL'i, ayri bir sinif degil. Sebep: ikisi de ayni
 *  bitmap'ler (originalImage / adjustedImage / resultImage) ve ayni istek
 *  uzerinde calisiyor. Ayri sinif yapmak o durumu ikiye kopyalamak, yani
 *  zamanla birbirinden ayrilmasina davetiye cikarmak olurdu.
 *
 *  NEDEN AYRILDI: web ekrani onizleme gosterecek, yani "parametreleri al,
 *  suzgecleri uygula, sonucu don" isleminin formsuz calismasi gerekiyor.
 *  Olculdu: 800x800 onizlemeyi PNG'ye cevirip koprudden gecirmek 7 ms.
 *
 *  FORMDA KALAN: onizlemeyi cizmek (pictureBox), arac listesini tazelemek ve
 *  arayuz olaylarini susturmak. Motorun ekran diye bir kavrami yok; ikisi
 *  ToolsChanged ve rapor kancalarindan haberlesiyor.
 */

using GrblPlotter.Helper;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using AForge.Imaging.ColorReduction;
using AForge.Imaging.Filters;

namespace GrblPlotter
{
    internal static partial class ImageGenerator
    {
        /// <summary>Ek bilgi satiri - eskiden lblInfo1.</summary>
        public static Action<string> ProgressInfo { get; set; } = _ => { };

        /// <summary>Goruntu kaynagi bilgisi - eskiden lblImageSource.</summary>
        public static Action<string> ProgressSource { get; set; } = _ => { };

        /// <summary>
        /// Arac listesi degisti; arayuz tazelemeli. Parametre: hepsini goster mi,
        /// yoksa yalnizca kullanilanlari mi.
        /// </summary>
        public static Action<bool> ToolsChanged { get; set; } = _ => { };

        /// <summary>
        /// Renk duzeltmelerini uygular. Sonuc <see cref="AdjustedImage"/>,
        /// <see cref="ResultImage"/> ve <see cref="ResultToolNrArray"/> icinde;
        /// cagiran taraf onizlemeyi ondan ciziyor.
        /// </summary>
        public static void Preprocess(ImageGeneratorRequest incoming, string source)
        {
            Adopt(incoming);
            ApplyColorCorrections(source);
        }

        /// <summary>Duzeltmeler uygulanmis goruntu.</summary>
        public static Bitmap AdjustedImage { get { return adjustedImage; } }

        /// <summary>Uretimin piksel okuyacagi son goruntu.</summary>
        public static Bitmap ResultImage { get { return resultImage; } }

        /// <summary>Piksel-arac esleme haritasi.</summary>
        public static short[,] ResultToolNrArray { get { return resultToolNrArray; } }

        private static void ReportInfo(string text) { ProgressInfo(text); }
        private static void ReportSource(string text) { ProgressSource(text); }

        /* On isleme sirasinda tasinan durum - eskiden formun alanlari. */
        private static bool useFullReso = false;
        private static bool applyPercentLimit = false;
        private static bool redoColorAdjust = false;

        /// <summary>Islenmeyen alanlarin rengi. Formdan tasindi.</summary>
        private static readonly Color backgroundColor = Color.White;
        private static decimal resoFullX = 1, resoFullY = 1;
        private static int conversionMode = 0;

        /// <summary>Gri seviye - dithering yardimcisi. Formdan tasindi.</summary>
        private static double GetGreyLevel(byte r, byte g, byte b)
        { return ((double)(r * 0.299) + (double)(g * 0.587) + (double)(b * 0.114)) / (double)255; }

        private static void ApplyColorCorrections(string source)
        {
            // Imlec: arayuz isi.

            /**********************/
            // DisableControlEvents: arayuz olaylarini susturmak formun isi.

            bool _useColorMode = request.ColorTab == 0;
            useFullReso = (request.Outline && request.GcodeSelectionEnabled);             // && useColorMode
            // UpdateLabels: arayuz isi.
            Report("Apply color corrections...");

            resoDesiredX = request.ResoX;
            resoDesiredY = request.ResoX;
            //          if (nUDResoY.Enable) { resoDesiredY = request.ResoY; }
            if (originalImage == null)
            {
                Logger.Info("●●●● ApplyColorCorrections originalImage = null");
                return;
            }
            Logger.Info("●●●● ApplyColorCorrections  source:{0}  Out-Size-mm:{1:0.00} x {2:0.00}   Original:{3} x {4}   useFullReso:{5}   redoColorAdjust:{6}", source, request.Width, request.Height, originalImage.Width, originalImage.Height, useFullReso, redoColorAdjust);
            resoFactorX = 1;
            resoFactorY = 1;

            // Boyut etiketleri: arayuz isi.
            // Boyut etiketleri: arayuz isi.
            // UpdateSizeControls: arayuz isi.

            if (useFullReso && !request.PixelArt)                                        // if full resolution is needed
            {
                resoFullX = (request.Width / originalImage.Width);      // get max possible resolution
                resoFactorX = (int)Math.Ceiling(resoDesiredX / resoFullX); // get rounded factor to set resolution
                if (resoFactorX > 5)
                    resoFactorX = 5;
                resoDesiredX /= resoFactorX;              // set rounded value
                resoFullY = (request.Height / originalImage.Height);      // get max possible resolution
                resoFactorY = (int)Math.Ceiling(resoDesiredY / resoFullY); // get rounded factor to set resolution
                if (resoFactorY > 5)
                    resoFactorY = 5;
                resoDesiredY /= resoFactorY;              // set rounded value    
            }

            ReportInfo("ResoX: " + Math.Round(resoDesiredX, 3) + "  factorX: " + resoFactorX + "   ResoY: " + Math.Round(resoDesiredY, 3) + "  factorY: " + resoFactorY);
            int xSize = (int)(request.Width / resoDesiredX);  //Total X pixels of resulting image for GCode generation
            int ySize = (int)(request.Height / resoDesiredY); //Convert.ToInt32(float.Parse(tbHeight.Text, CultureInfo.InvariantCulture.NumberFormat) / float.Parse(tbRes.Text, CultureInfo.InvariantCulture.NumberFormat));

            if (request.PixelArt)
            {
                xSize = originalImage.Width * (int)request.PixelArtDotsPerPixel;
                ySize = originalImage.Height * (int)request.PixelArtDotsPerPixel;
            }
            pixelCount = xSize * ySize;
            Logger.Info("●●●  ApplyColorCorrections  pixelCount:{0}  Size:{1} x {2}   resoVal:{3:0.0000}  desiredX:{4:0.0000}  desiredY:{5:0.0000}", pixelCount, xSize, ySize, request.ResoX, resoDesiredX, resoDesiredY);

            try
            {
                if (adjustedImage == null) { Logger.Warn("ApplyColorCorrections adjustedImage == null"); return; }//if no image, do nothing

                ResizeNearestNeighbor filterResize = new ResizeNearestNeighbor(xSize, ySize);   // The class implements image resizing filter using nearest neighbor algorithm, which does not assume any interpolation.
                                                                                                // The filter accepts 8 and 16 bpp grayscale images and 24, 32, 48 and 64 bpp color images for processing.
                                                                                                //	ResizeBicubic filterResize = new ResizeBicubic(xSize, ySize);		// The class implements image resizing filter using bicubic interpolation algorithm. 
                                                                                                // It uses bicubic kernel W(x) as described on Wikipedia (coefficient a is set to -0.5). 
                                                                                                // The filter accepts 8 grayscale images and 24 bpp color images for processing.
                                                                                                //	ResizeBilinear filterResize = new ResizeBilinear(xSize, ySize);		// The class implements image resizing filter using bilinear interpolation algorithm. 
                                                                                                // The filter accepts 8 grayscale images and 24/32 bpp color images for processing.

                adjustedImage = filterResize.Apply(originalImage);
                if ((request.Brightness != 0) || (request.Contrast != 0) || (request.Gamma != 100))
                {
                    adjustedImage = ImgBalance(adjustedImage, request.Brightness, request.Contrast, request.Gamma);
                    if (logEnable) Logger.Trace("🛠 ImgBalance Brightness:{0}, Contrast:{1}, Gamma:{2}", request.Brightness, request.Contrast, request.Gamma);
                }
                adjustedImage = RemoveAlpha(adjustedImage);

                if (request.Saturation != 0)
                {
                    SaturationCorrection filterS = new SaturationCorrection((float)request.Saturation / 255);
                    filterS.ApplyInPlace(adjustedImage);
                }
                // create filter
                if ((request.RedMin != 0) || (request.GreenMin != 0) || (request.BlueMin != 0) || (request.RedMax != 255) || (request.GreenMax != 255) || (request.BlueMax != 255))
                {
                    ChannelFiltering filterC = new ChannelFiltering
                    {
                        // set channels' ranges to keep
                        Red = new AForge.IntRange((int)request.RedMin, (int)request.RedMax),
                        Green = new AForge.IntRange((int)request.GreenMin, (int)request.GreenMax),
                        Blue = new AForge.IntRange((int)request.BlueMin, (int)request.BlueMax)
                    };
                    filterC.ApplyInPlace(adjustedImage);
                    if (logEnable) Logger.Trace("🛠 ChannelFiltering R:{0} {1}  G:{2} {3}  B:{4} {5}", request.RedMin, request.RedMax, request.GreenMin, request.GreenMax, request.BlueMin, request.BlueMax);
                }

                if (request.HueShift != 0)
                {
                    HueShift filter1 = new HueShift((int)request.HueShift);   // self made filter, not part of AForge
                    filter1.ApplyInPlace(adjustedImage);
                    if (logEnable) Logger.Trace("🛠 HueShift {0}", request.HueShift);
                }

                if (request.FilterEdge)
                {
                    Edges filterEdge = new Edges();
                    filterEdge.ApplyInPlace(adjustedImage);
                }
                if (request.FilterHistogram)
                {
                    HistogramEqualization filterHisto = new HistogramEqualization();
                    filterHisto.ApplyInPlace(adjustedImage);
                }
                if (request.Posterize)
                {
                    SimplePosterization filter2 = new SimplePosterization();
                    filter2.ApplyInPlace(adjustedImage);
                }

                if (request.FilterRemoveArtefact)
                {
                    adjustedImage = AForge.Imaging.Image.Clone(adjustedImage, PixelFormat.Format24bppRgb);
                    RemoveArtefact filterRA = new RemoveArtefact(5, 3);
                    filterRA.ApplyInPlace(adjustedImage);
                }

                if (request.Grayscale)// request.DitheringMode == "Dirthering FS 1 bit")
                {
                    if (request.ModeDither)
                        adjustedImage = ImgDither(adjustedImage);
                    else
                        adjustedImage = ImgGrayscale(adjustedImage);

                    adjustedImage = AForge.Imaging.Image.Clone(adjustedImage, originalImage.PixelFormat); //Format32bppARGB

                }
                if (request.BlackWhiteEnable)
                {
                    Bitmap grayImage = Grayscale.CommonAlgorithms.BT709.Apply(adjustedImage);

                    Threshold filterBW = new Threshold((int)request.BWThreshold); // 0 to 255
                    filterBW.ApplyInPlace(grayImage);   // The filter accepts 8 and 16 bpp grayscale images for processing.

                    GrayscaleToRGB filterRGB = new GrayscaleToRGB();
                    adjustedImage = filterRGB.Apply(grayImage);
                }

                if (_useColorMode)
                    CountResultColors();            // get all applied toolTable-colors and its count
                else
                    CountResultColorsGray();        // get all applied gray-colors and its count

                /*********************
				***** COLOR MODE *****
				**********************/
                if (_useColorMode && request.ReduceColorsToolTable)		// for GroupColor Mode
                {
                    Colors.SetAllSelected(true);     //  enable all toolProp
                    List<Color> myPalette = new List<Color>();
                    ColorImageQuantizer ciq = new ColorImageQuantizer(new MedianCutQuantizer());

                    if (redoColorAdjust)        // CbExceptColor_CheckedChanged
                    {
                        redoColorAdjust = false;

                        int matchLimit = 0;
                        Colors.SortByToolNR(false);
                        int tmpCount = pixelCount;                // keep original counter 
                                                                  //     if (request.ExceptColorEnabled)
                                                                  //          tmpCount -=  Colors.MyPalette   ToolTable.PixelCount(0);  // no color-except
                        if (tmpCount < 1) { tmpCount = 1; }

                        int toolPixelCount;
                        decimal percent;

                        if (applyPercentLimit)
                        {
                            applyPercentLimit = false;
                            for (int i = 0; i < Colors.MyPalette.Count; i++)
                            {
                                toolPixelCount = Colors.MyPalette[i].PixelCount;
                                percent = (toolPixelCount * 100 / tmpCount);
                                if (percent >= request.ColorPercent)
                                { matchLimit++; }// tmp += toolTable.getName() + "  " + (toolTable.pixelCount(i) * 100 / tmpCount) + "\r\n"; }
                                else
                                { Colors.SetUse(i, false); }    // below limit, disable color / tool-nr
                            }
                            if (matchLimit < request.MaxColorsMin) { matchLimit = (int)request.MaxColorsMax; }
                            if (matchLimit > request.MaxColorsMax) { matchLimit = (int)request.MaxColorsMax; }
                            request.MaxColors = matchLimit;
                        }
                    }

                    if (request.ExceptColorEnabled)
                        myPalette.Add(request.ExceptColor);

                    if (request.SortToolsByPixel)
                        Colors.SortByPixelCount(request.SortInvert);
                    else
                        Colors.SortByToolNR(request.SortInvert);

                    //    Colors.SetAllSelected(false);                    // 

                    for (int i = 0; i < (int)request.MaxColors; i++)   // add colors to AForge filter
                    {
                        //    ToolTable.SetIndex(i);
                        if ((i < Colors.MyPalette.Count) && (Colors.MyPalette[i].ToolNr >= 0) && Colors.MyPalette[i].Use)
                        {
                            myPalette.Add(Colors.MyPalette[i].Col);
                            //       ToolTable.SetSelected(true);
                        }
                    }
                    ToolsChanged(false);      // show only applied colors

                    if (request.ReduceColorsDithering)
                    {
                        OrderedColorDithering dithering = new OrderedColorDithering
                        {
                            ColorTable = myPalette.ToArray()
                        };
                        adjustedImage = dithering.Apply(adjustedImage);
                    }
                    else
                        adjustedImage = ciq.ReduceColors(adjustedImage, myPalette.ToArray());// (int)request.MaxColors);                                                                                                 // adjustedImage = AForge.Imaging.Image.Clone(adjustedImage, originalImage.PixelFormat); //Format32bppARGB
                }
                /*************************
				***** Grayscale MODE *****
				**************************/
                else
                if (!_useColorMode && request.ReduceColorsToolTable)		// for Grayscale Mode!!!
                {
                    List<Color> myPalette = new List<Color>();
                    ColorImageQuantizer ciq = new ColorImageQuantizer(new MedianCutQuantizer());

                    if (redoColorAdjust)        // CbExceptColor_CheckedChanged
                    {
                        redoColorAdjust = false;

                        int matchLimit = 0;
                        int tmpCount = pixelCount;                // keep original counter 
                        if (tmpCount < 1) { tmpCount = 1; }

                        long toolPixelCount;
                        decimal percent;

                        if (applyPercentLimit)
                        {
                            applyPercentLimit = false;
                            for (int i = 0; i < request.GrayValueMap.Count; i++)        //	preset CheckListBox in ListAvailableTools
                            {
                                toolPixelCount = request.GrayValueMap[i].Count;
                                percent = (toolPixelCount * 100 / tmpCount);
                                if (percent >= request.ColorPercent)
                                { matchLimit++; request.GrayValueMap[i].Use = true; }
                                else
                                { request.GrayValueMap[i].Use = false; }
                            }
                            if (matchLimit < request.MaxColorsMin) { matchLimit = (int)request.MaxColorsMax; }
                            if (matchLimit > request.MaxColorsMax) { matchLimit = (int)request.MaxColorsMax; }
                            request.MaxColors = matchLimit;
                        }
                    }

                    if (request.ExceptColorEnabled)
                        myPalette.Add(request.ExceptColor);
                    SortByGrayAmount(true);
                    int col;
                    int maxIndex = Math.Min((int)request.MaxColors, request.GrayValueMap.Count - 1);
                    for (int i = 0; i < maxIndex; i++)   // add colors to AForge filter
                    {
                        if (request.GrayValueMap[i].Use)
                        {
                            col = request.GrayValueMap[i].GrayVal;
                            myPalette.Add(Color.FromArgb(255, col, col, col));	//ToolTable.IndexColor());
                        }
                    }
                    ToolsChanged(false);      // show only applied colors

                    if (request.ReduceColorsDithering)
                    {
                        OrderedColorDithering dithering = new OrderedColorDithering
                        {
                            ColorTable = myPalette.ToArray()
                        };
                        adjustedImage = dithering.Apply(adjustedImage);
                    }
                    else
                        adjustedImage = ciq.ReduceColors(adjustedImage, myPalette.ToArray());// (int)request.MaxColors);                                                                                                 // adjustedImage = AForge.Imaging.Image.Clone(adjustedImage, originalImage.PixelFormat); //Format32bppARGB
                }
                else
                    ToolsChanged(true);      // ListAvailableTools() varsayilani: hepsini goster

                adjustedImage = AForge.Imaging.Image.Clone(adjustedImage, originalImage.PixelFormat); //Format32bppARGB
                /* Burada "onizleme kapaliysa pictureBox.Image = adjustedImage" vardi.
                 * Onizlemeyi cizmek formun isi; motor AdjustedImage ile bildiriyor. */

                resultImage = new Bitmap(adjustedImage);
                Report("Done");
                ReportSource("modified");
                // Refresh: arayuz isi.
            }
            catch (Exception err)
            {
                Logger.Error(err, "applyColorCorrections ");
                ImportNotifier.Show("Error resizing/balancing image: " + err.Message, "Error");
            }
            // ShowResultImage: onizlemeyi cizmek formun isi.  // if checked, show final result with tool colors

            /**********************/
            // EnableControlEvents: ayni sekilde formda.

            // Imlec: arayuz isi.
        }
        private static void CountResultColors()    	// UpdateToolTip pixelCounts for specific tool-colors in ToolTable
        {
            Color originalColor;
            Colors.Clear();                  // Use = false; PixelCount = 0; Diff = int.MaxValue;
            Colors.ExceptionColor.Col = request.ExceptColor;
            Colors.ExceptionColor.Use = request.ExceptColorEnabled;

            int mode = conversionMode;
            BitmapData dataAdjusted = null;
            short myToolNr;//, myIndex;			// also -1 is possible
            Dictionary<Color, short> lookUpToolNr = new Dictionary<Color, short>();
            try
            {
                Rectangle rect = new Rectangle(0, 0, adjustedImage.Width, adjustedImage.Height);
                dataAdjusted = adjustedImage.LockBits(rect, ImageLockMode.ReadOnly, adjustedImage.PixelFormat);

                pixelCount = adjustedImage.Width * adjustedImage.Height;

                IntPtr ptrAdjusted = dataAdjusted.Scan0;
                int psize = 4;  // 32bppARGB GetPixelInfoSize(adjustedImage.PixelFormat);
                long bsize = dataAdjusted.Stride * adjustedImage.Height;
                byte[] pixelsAdjusted = new byte[bsize];
                Marshal.Copy(ptrAdjusted, pixelsAdjusted, 0, pixelsAdjusted.Length);

                PaletteEntry pEntry;
                byte r, g, b, a;

                for (long index = 0; index < pixelsAdjusted.Length; index += psize)
                {
                    b = pixelsAdjusted[index]; g = pixelsAdjusted[index + 1]; r = pixelsAdjusted[index + 2]; a = pixelsAdjusted[index + 3];
                    originalColor = Color.FromArgb(a, r, g, b);

                    if (originalColor.A == 0)                             // skip exception, removed: request.ExceptAlpha
                    { myToolNr = -1; }
                    else
                    {
                        if (lookUpToolNr.TryGetValue(originalColor, out myToolNr))                // originalColor already registered
                        {
                            pEntry = Colors.GetPaletteEntryByToolNR(myToolNr, true);
                        }
                        else
                        {
                            pEntry = Colors.GetPaletteEntryByColor(originalColor, mode, true);
                            myToolNr = (short)pEntry.ToolNr;
                            lookUpToolNr.Add(originalColor, myToolNr);
                        }
                    }
                }
            }
            finally
            {
                adjustedImage?.UnlockBits(dataAdjusted);
            }
            if (logEnable) Logger.Info(" CountResultColors - different colors: {0}", lookUpToolNr.Count);
        }

        private static void CountResultColorsGray()    // UpdateToolTip pixelCounts for specific gray values in request.GrayValueMap
        {
            BitmapData dataAdjusted = null;

            SortByGrayValue(false);
            foreach (GrayProp tmp in request.GrayValueMap)      // clear list
            { tmp.Count = 0; tmp.Use = false; }

            Dictionary<byte, long> lookUpGrayVal = new Dictionary<byte, long>();

            try
            {
                Rectangle rect = new Rectangle(0, 0, adjustedImage.Width, adjustedImage.Height);
                dataAdjusted = adjustedImage.LockBits(rect, ImageLockMode.ReadOnly, adjustedImage.PixelFormat);

                pixelCount = adjustedImage.Width * adjustedImage.Height;

                IntPtr ptrAdjusted = dataAdjusted.Scan0;
                int psize = 4;  // 32bppARGB GetPixelInfoSize(adjustedImage.PixelFormat);
                long bsize = dataAdjusted.Stride * adjustedImage.Height;
                byte[] pixelsAdjusted = new byte[bsize];
                Marshal.Copy(ptrAdjusted, pixelsAdjusted, 0, pixelsAdjusted.Length);
                byte b;
                for (long index = 0; index < pixelsAdjusted.Length; index += psize)
                {
                    b = pixelsAdjusted[index]; //g = pixelsAdjusted[index + 1]; r = pixelsAdjusted[index + 2]; a = pixelsAdjusted[index + 3];
                    {
                        if (lookUpGrayVal.TryGetValue(b, out long amount))                // originalColor already registered
                        {
                            lookUpGrayVal[b]++;
                        }
                        else
                        {
                            lookUpGrayVal.Add(b, 1);
                        }
                    }
                }
            }
            finally
            {
                adjustedImage?.UnlockBits(dataAdjusted);
            }

            foreach (KeyValuePair<byte, long> gray in lookUpGrayVal)
            {
                request.GrayValueMap[gray.Key].Count = gray.Value;
                request.GrayValueMap[gray.Key].Use = true;
            }
            if (logEnable) Logger.Info("countResultColorsGray - different grays: {0}", lookUpGrayVal.Count);
        }
        private static Bitmap ImgDither(Bitmap input)
        {
            Report("Dithering...");
            // Refresh: arayuz isi.
            var masks = new byte[] { 0x80, 0x40, 0x20, 0x10, 0x08, 0x04, 0x02, 0x01 };
            var output = new Bitmap(input.Width, input.Height, PixelFormat.Format1bppIndexed);
            var data = new sbyte[input.Width, input.Height];
            var inputData = input.LockBits(new Rectangle(0, 0, input.Width, input.Height), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
            try
            {
                var scanLine = inputData.Scan0;
                var line = new byte[inputData.Stride];
                for (var y = 0; y < inputData.Height; y++, scanLine += inputData.Stride)
                {
                    Marshal.Copy(scanLine, line, 0, line.Length);
                    for (var x = 0; x < input.Width; x++)
                    {
                        data[x, y] = (sbyte)(64 * (GetGreyLevel(line[x * 3 + 2], line[x * 3 + 1], line[x * 3 + 0]) - 0.5));
                    }
                }
            }
            finally
            {
                input.UnlockBits(inputData);
            }

            var outputData = output.LockBits(new Rectangle(0, 0, output.Width, output.Height), ImageLockMode.WriteOnly, PixelFormat.Format1bppIndexed);
            try
            {
                var scanLine = outputData.Scan0;
                for (var y = 0; y < outputData.Height; y++, scanLine += outputData.Stride)
                {
                    var line = new byte[outputData.Stride];
                    for (var x = 0; x < input.Width; x++)
                    {
                        var j = data[x, y] > 0;
                        if (j) line[x / 8] |= masks[x % 8];
                        var error = (sbyte)(data[x, y] - (j ? 32 : -32));
                        if (x < input.Width - 1) data[x + 1, y] += (sbyte)(7 * error / 16);
                        if (y < input.Height - 1)
                        {
                            if (x > 0) data[x - 1, y + 1] += (sbyte)(3 * error / 16);
                            data[x, y + 1] += (sbyte)(5 * error / 16);
                            if (x < input.Width - 1) data[x + 1, y + 1] += (sbyte)(1 * error / 16);
                        }
                    }
                    Marshal.Copy(line, 0, scanLine, outputData.Stride);
                }
            }
            finally
            {
                output.UnlockBits(outputData);
            }
            Report("Done");
            // Refresh: arayuz isi.
            return (output);
        }
        public static Bitmap ImgBalance(Bitmap img, int brigh, int cont, int gam)
        {
            ImageAttributes imageAttributes;
            float brightness = (brigh / 100.0f) + 1.0f;
            float contrast = (cont / 100.0f) + 1.0f;
            float gamma = 1 / (gam / 100.0f);
            float adjustedBrightness = brightness - 1.0f;
            Bitmap output;
            // create matrix that will brighten and contrast the image
            float[][] ptsArray ={
            new float[] {contrast, 0, 0, 0, 0}, // scale red
            new float[] {0, contrast, 0, 0, 0}, // scale green
            new float[] {0, 0, contrast, 0, 0}, // scale blue
            new float[] {0, 0, 0, 1.0f, 0}, // don't scale alpha
            new float[] {adjustedBrightness, adjustedBrightness, adjustedBrightness, 0, 1}};

            output = new Bitmap(img);
            imageAttributes = new ImageAttributes();
            imageAttributes.ClearColorMatrix();
            imageAttributes.SetColorMatrix(new ColorMatrix(ptsArray), ColorMatrixFlag.Default, ColorAdjustType.Bitmap);
            imageAttributes.SetGamma(gamma, ColorAdjustType.Bitmap);
            Graphics g = Graphics.FromImage(output);
            //            g.DrawRectangle(new Pen(new SolidBrush(GroupColor.White)), 0, 0, output.Width, output.Height);   // remove transparency
            g.DrawImage(output, new Rectangle(0, 0, output.Width, output.Height)
            , 0, 0, output.Width, output.Height,
            GraphicsUnit.Pixel, imageAttributes);
            imageAttributes.Dispose();
            return (output);
        }

        private static Bitmap RemoveAlpha(Bitmap img)
        {

            Color myColor;
            for (int y = 0; y < img.Height; y++)
            {
                for (int x = 0; x < img.Width; x++)
                {
                    myColor = img.GetPixel(x, y);    // Get pixel color
                    if (myColor.A < 128)
                    {
                        myColor = Color.FromArgb(255, 255, 255, 255);
                        img.SetPixel(x, y, myColor);
                    }
                }
            }
            return img;
            /*        Bitmap output = new Bitmap(img.Width, img.Height);//, PixelFormat.Format24bppRgb);
                    Graphics g = Graphics.FromImage(output);
                    g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceOver;
                    g.DrawRectangle(new Pen(new SolidBrush(GroupColor.White)), 0, 0, output.Width, output.Height);   // remove transparency
                    g.DrawImage(img, 0, 0);
                    return (output);*/
        }
        private static Bitmap ImgGrayscale(Bitmap original)
        {
            Bitmap newBitmap = new Bitmap(original.Width, original.Height);//create a blank bitmap the same size as original
            Graphics g = Graphics.FromImage(newBitmap);//get a graphics object from the new image
                                                       //create the grayscale ColorMatrix
            bool useCMYK = false;
            ImageAttributes cmykAttributes = new ImageAttributes();
            ColorMatrix colorMatrixChannel;
            colorMatrixChannel = new ColorMatrix(
                    new float[][]
                    {
                        new float[] {.299f, .299f, .299f, 0, 0},
                        new float[] {.587f, .587f, .587f, 0, 0},
                        new float[] {.114f, .114f, .114f, 0, 0},
                        new float[] {    0,     0,     0, 1, 0},
                        new float[] {    0,     0,     0, 0, 1}
                    });
            if (request.GrayscaleChannel)
            {
                if (request.ChannelR)
                {
                    colorMatrixChannel = new ColorMatrix(
                    new float[][]
                    {
                    //    new float[] {0, 0, 0, 0, 0},
                        //new float[] {0.5f, 0.5f, 0.5f, 0, 0},   //new float[] {1, 1, 1, 0, 0},   //new float[] {.84f, .84f, .84f, 0, 0},
                        //new float[] {0.5f, 0.5f, 0.5f, 0, 0},   //new float[] {1, 1, 1, 0, 0},   //new float[] {.16f, .16f, .16f, 0, 0},
                        new float[] {-1, -1, -1, 0, 0}, //
                        new float[] {1, 1, 1, 0, 0},    //
                        new float[] {1, 1, 1, 0, 0},
                        new float[] {0, 0, 0, 1, 0},
                        new float[] {0, 0, 0, 0, 1}
                    });
                }
                else if (request.ChannelG)
                {
                    colorMatrixChannel = new ColorMatrix(
                    new float[][]
                    {
                        new float[] {1, 1, 1, 0, 0},    //new float[] {0.5f, 0.5f, 0.5f, 0, 0},   //new float[] {1, 1, 1, 0, 0},   //new float[] {.73f, .73f, .73f, 0, 0},
                        new float[] {-1, -1, -1, 0, 0}, //new float[] {0, 0, 0, 0, 0},
                        new float[] {1, 1, 1, 0, 0},    //new float[] {0.5f, 0.5f, 0.5f, 0, 0},   //new float[] {1, 1, 1, 0, 0},   //new float[] {.27f, .27f, .27f, 0, 0},
                        new float[] {0, 0, 0, 1, 0},
                        new float[] {0, 0, 0, 0, 1}
                    });
                }
                else if (request.ChannelB)
                {
                    colorMatrixChannel = new ColorMatrix(
                    new float[][]
                    {
                        new float[] {1, 1, 1, 0, 0},    //new float[] {0.5f, 0.5f, 0.5f, 0, 0},   //new float[] {1, 1, 1, 0, 0},   //new float[] {.34f, .34f, .34f, 0, 0},
                        new float[] {1, 1, 1, 0, 0},    //new float[] {0.5f, 0.5f, 0.5f, 0, 0},   //new float[] {1, 1, 1, 0, 0},   //new float[] {.66f, .66f, .66f, 0, 0},
                        new float[] {-1, -1, -1, 0, 0}, //new float[] {0, 0, 0, 0, 0},
                        new float[] {0, 0, 0, 1, 0},
                        new float[] {0, 0, 0, 0, 1}
                    });
                }
                else if (request.ChannelC)
                {
                    cmykAttributes.SetOutputChannel(ColorChannelFlag.ColorChannelC,
                                    System.Drawing.Imaging.ColorAdjustType.Bitmap);
                    useCMYK = true;
                }
                else if (request.ChannelM)
                {
                    cmykAttributes.SetOutputChannel(ColorChannelFlag.ColorChannelM,
                                    System.Drawing.Imaging.ColorAdjustType.Bitmap);
                    useCMYK = true;
                }
                else if (request.ChannelY)
                {
                    cmykAttributes.SetOutputChannel(ColorChannelFlag.ColorChannelY,
                                    System.Drawing.Imaging.ColorAdjustType.Bitmap);
                    useCMYK = true;
                }
                else if (request.ChannelK)
                {
                    cmykAttributes.SetOutputChannel(ColorChannelFlag.ColorChannelK,
                                    System.Drawing.Imaging.ColorAdjustType.Bitmap);
                    useCMYK = true;
                }
            }

            ImageAttributes attributes = new ImageAttributes();     //create some image attributes
            if (useCMYK)
            {
                g.DrawImage(original, new Rectangle(0, 0, original.Width, original.Height),
                    0, 0, original.Width, original.Height, GraphicsUnit.Pixel, cmykAttributes);
            }
            else
            {
                attributes.SetColorMatrix(colorMatrixChannel);       //set the color matrix attribute
                                                                     //draw the original image on the new image using the grayscale color matrix
                g.DrawImage(original, new Rectangle(0, 0, original.Width, original.Height),
                    0, 0, original.Width, original.Height, GraphicsUnit.Pixel, attributes);
            }
            g.Dispose();//dispose the Graphics object
            attributes.Dispose();
            return (newBitmap);
        }
        public static void SortByGrayAmount(bool invert)
        {
            if ((request.GrayValueMap == null) || (request.GrayValueMap.Count == 0))
            {
                Logger.Error("SortByGrayAmount toolTableArray is empty - do Init");
            }
            List<GrayProp> SortedList;
            if (!invert)
                SortedList = request.GrayValueMap.OrderBy(o => o.Count).ToList();
            else
                SortedList = request.GrayValueMap.OrderByDescending(o => o.Count).ToList();
            request.GrayValueMap = SortedList;
        }

        public static void GenerateResultImage(ref short[,] tmpToolNrArray)      // and count tool colors
        {//https://www.codeproject.com/Articles/17162/Fast-GroupColor-Depth-Change-for-Bitmaps

            if (adjustedImage == null) { Logger.Warn("GenerateResultImage adjustedImage == null"); return; }//if no image, do nothing
            if (logEnable) Logger.Trace("GenerateResultImage ");

            Color originalColor, replaceColor;
            Colors.Clear();
            Colors.ExceptionColor.Col = request.ExceptColor;
            Colors.ExceptionColor.Use = request.ExceptColorEnabled;

            int mode = conversionMode;
            BitmapData dataAdjusted = null;
            BitmapData dataResult = null;
            Report("Generate result image...");

            Dictionary<Color, short> lookUpToolNr = new Dictionary<Color, short>();
            int rectWidth = -1, rectHeight = -1;
            try
            {
                rectWidth = Math.Min(adjustedImage.Width, resultImage.Width);
                rectHeight = Math.Min(adjustedImage.Height, resultImage.Height);
                Rectangle rectAdjusted = new Rectangle(0, 0, rectWidth, rectHeight);	//adjustedImage.Width, adjustedImage.Height);
                Rectangle rectResult = new Rectangle(0, 0, rectWidth, rectHeight);      //resultImage.Width, resultImage.Height);

                Logger.Trace("GenerateResultImage: size:{0} x {1}  bits:{2}", rectWidth, rectHeight, Image.GetPixelFormatSize(adjustedImage.PixelFormat));

                dataAdjusted = adjustedImage.LockBits(rectAdjusted, ImageLockMode.ReadOnly, adjustedImage.PixelFormat);
                dataResult = resultImage.LockBits(rectResult, ImageLockMode.WriteOnly, adjustedImage.PixelFormat);

                IntPtr ptrAdjusted = dataAdjusted.Scan0;
                IntPtr ptrResult = dataResult.Scan0;
                int psize = 4;  // 32bppARGB GetPixelInfoSize(adjustedImage.PixelFormat);
                long bsize = dataAdjusted.Stride * rectHeight;	//adjustedImage.Height;
                byte[] pixelsAdjusted = new byte[bsize];
                byte[] pixelsResult = new byte[bsize];
                tmpToolNrArray = new short[rectWidth, rectHeight];	//adjustedImage.Width, adjustedImage.Height];
                Marshal.Copy(ptrAdjusted, pixelsAdjusted, 0, pixelsAdjusted.Length);

                PaletteEntry pEntry; //= new PaletteEntry();
                byte r, g, b, a;
                int bx = 0, by = 0;

                for (long index = 0; index < pixelsAdjusted.Length; index += psize)
                {
                    b = pixelsAdjusted[index];      // https://stackoverflow.com/questions/8104461/pixelformat-format32bppargb-seems-to-have-wrong-byte-order
                    g = pixelsAdjusted[index + 1];
                    r = pixelsAdjusted[index + 2];
                    a = pixelsAdjusted[index + 3];

                    /***** index current color *****/
                    originalColor = Color.FromArgb(a, r, g, b);
                    if (lookUpToolNr.TryGetValue(originalColor, out short myToolNr))
                    {
                        pEntry = Colors.GetPaletteEntryByToolNR(myToolNr, true);
                    }
                    else
                    {
                        pEntry = Colors.GetPaletteEntryByColor(originalColor, mode, true);
                        myToolNr = (short)pEntry.ToolNr;
                        lookUpToolNr.Add(originalColor, myToolNr);
                    }

                    if (originalColor.A == 0)                 // skip exception, removed: request.ExceptAlpha
                    {
                        replaceColor = backgroundColor; myToolNr = -1;
                    }
                    else
                    {
                        replaceColor = pEntry.Col;
                        //      if ((myToolNr < 0) || (!Colors.MyPalette[colorIndex].Use))  // -1 = alpha, -1 = exception color
                        //      { replaceColor = backgroundColor; myToolNr = -1; }
                        //       else
                        //          replaceColor = Colors.MyPalette[colorIndex].Col;   // GroupColor.FromArgb(255, r, g, b);
                    }

                    tmpToolNrArray[bx++, by] = myToolNr;

                    if (bx >= rectWidth)	//adjustedImage.Width)
                    { bx = 0; by++; }
                    // apply new color
                    pixelsResult[index] = replaceColor.B;// replaceColor.A;
                    pixelsResult[index + 1] = replaceColor.G;
                    pixelsResult[index + 2] = replaceColor.R;
                    pixelsResult[index + 3] = 255;
                }
                Marshal.Copy(pixelsResult, 0, ptrResult, pixelsResult.Length);
                resultImage?.UnlockBits(dataResult);
                adjustedImage?.UnlockBits(dataAdjusted);
            }
            catch (Exception err)
            {
                string errString = string.Format("GenerateResultImage: size:{0} x {1}  bits:{2}", rectWidth, rectHeight, Image.GetPixelFormatSize(adjustedImage.PixelFormat));
                Logger.Error(err, "{0}  ", errString);
                AppHost.ReportException(errString + "  " + err.Message);
                resultImage?.UnlockBits(dataResult);
                adjustedImage?.UnlockBits(dataAdjusted);
            }
            Report("Done");
            // pictureBox1.Image: onizlemeyi cizmek formun isi - motor ResultImage ile bildiriyor.
            ReportSource("result");
            // Refresh: arayuz isi.
        }

        public static void GenerateResultImageGray(ref short[,] tmpToolNrArray)      // and count tool colors
        {//https://www.codeproject.com/Articles/17162/Fast-GroupColor-Depth-Change-for-Bitmaps

            if (adjustedImage == null) { Logger.Warn("GenerateResultImageGray adjustedImage == null"); return; }//if no image, do nothing
            if (logEnable) Logger.Trace("GenerateResultImageGray pixelFormat:{0}", adjustedImage.PixelFormat);

            BitmapData dataAdjusted = null;
            BitmapData dataResult = null;
            Report("Generate result image...");

            SortByGrayValue(false);
            int rectWidth = -1, rectHeight = -1;
            try
            {
                rectWidth = Math.Min(adjustedImage.Width, resultImage.Width);
                rectHeight = Math.Min(adjustedImage.Height, resultImage.Height);
                Rectangle rectAdjusted = new Rectangle(0, 0, rectWidth, rectHeight);	//adjustedImage.Width, adjustedImage.Height);
                Rectangle rectResult = new Rectangle(0, 0, rectWidth, rectHeight);  //resultImage.Width, resultImage.Height);

                dataAdjusted = adjustedImage.LockBits(rectAdjusted, ImageLockMode.ReadOnly, adjustedImage.PixelFormat);
                dataResult = resultImage.LockBits(rectResult, ImageLockMode.WriteOnly, adjustedImage.PixelFormat);

                IntPtr ptrAdjusted = dataAdjusted.Scan0;
                IntPtr ptrResult = dataResult.Scan0;
                int psize = 4;  // 32bppARGB GetPixelInfoSize(adjustedImage.PixelFormat);
                long bsize = dataAdjusted.Stride * rectHeight;	//adjustedImage.Height;
                byte[] pixelsAdjusted = new byte[bsize];
                byte[] pixelsResult = new byte[bsize];
                tmpToolNrArray = new short[rectWidth, rectHeight];	//adjustedImage.Width, adjustedImage.Height];
                Marshal.Copy(ptrAdjusted, pixelsAdjusted, 0, pixelsAdjusted.Length);

                byte b;
                int bx = 0, by = 0;
                byte background = 255;
                for (long index = 0; index < pixelsAdjusted.Length; index += psize)
                {
                    b = pixelsAdjusted[index];      // https://stackoverflow.com/questions/8104461/pixelformat-format32bppargb-seems-to-have-wrong-byte-order

                    if (!request.GrayValueMap[b].Use)
                        b = background;                     // set white;

                    tmpToolNrArray[bx++, by] = b;	//myToolNr;

                    if (bx >= rectWidth)	//adjustedImage.Width)
                    { bx = 0; by++; }
                    // apply new color
                    pixelsResult[index] = b;// replaceColor.A;
                    pixelsResult[index + 1] = b;
                    pixelsResult[index + 2] = b;
                    pixelsResult[index + 3] = 255;
                }
                Marshal.Copy(pixelsResult, 0, ptrResult, pixelsResult.Length);
                resultImage?.UnlockBits(dataResult);
                adjustedImage?.UnlockBits(dataAdjusted);
            }
            catch (Exception err)
            {
                string errString = string.Format("GenerateResultImageGray: size:{0} x {1}  bits:{2}", rectWidth, rectHeight, Image.GetPixelFormatSize(adjustedImage.PixelFormat));
                Logger.Error(err, "{0}  ", errString);
                AppHost.ReportException(errString + "  " + err.Message);

                //	Logger.Error(err,"generateResultImage pixelFormat:{0} ", adjustedImage.PixelFormat);
                //    AppHost.ReportException("generateResultImageGray: size:"+rectWidth+" x "+rectHeight+"  pixelFormat: " + adjustedImage.PixelFormat.ToString() + "  " +err.Message);
                resultImage?.UnlockBits(dataResult);
                adjustedImage?.UnlockBits(dataAdjusted);
            }
            Report("Done");
            // pictureBox1.Image: onizlemeyi cizmek formun isi - motor ResultImage ile bildiriyor.
            ReportSource("result");
            // Refresh: arayuz isi.
        }
    }
}
