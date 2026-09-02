/*  GRBL-Plotter. Another GCode sender for GRBL.
    This file is part of the GRBL-Plotter application.
   
    Copyright (C) 2015-2025 Sven Hasemann contact: svenhb@web.de

    This program is free software: you can redistribute it and/or modify
    it under the terms of the GNU General Public License as published by
    the Free Software Foundation, either version 3 of the License, or
    (at your option) any later version.

    This program is distributed in the hope that it will be useful,
    but WITHOUT ANY WARRANTY; without even the implied warranty of
    MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
    GNU General Public License for more details.

    You should have received a copy of the GNU General Public License
    along with this program.  If not, see <http://www.gnu.org/licenses/>.
*/

/*  
 Load image				LoadExtern
 apply corrections		ProcessLoading	/ ApplyColorCorrections
 
 if (color mode)	use toolTable
	 count colors		CountResultColors - adjustedImage
	 show toolProp 		ListAvailableTools
	 
 else	 			use grayMap
	 count gray values
	 show gray values?
	 
 generate code			BtnGenerateClick
						GenerateResultImage / tmpToolNrArray (array with toolNumbers)
*/
/*
 * 2018-11  split code into ...Create and ...Outline
 * 2019-08-15 add logger
 * 2019-10-25 remove icon to reduce resx size, load icon on run-time
 * 2021-04-03 add preset for S value range
 * 2021-04-14 line 1124 only horizontal scanning for process tool
 * 2021-07-26 code clean up / code quality
 * 2021-11-23 line 309 check nUDMaxColors.maximum, line 1137 add catch
 * 2021-12-10 fix ThreadException LockBits line 1079, line 512
 * 2022-01-07 add try/catch for BtnLoadToolList_Click, LoadExtern, CountImageColors
 * 2022-02-17 function CountImageColors line 1388 switch from int to long
 * 2022-03-24 add drop-down for tool-files and tool-table entries
 * 2022-03-28 move some functions to new file GCodeFromImageMisc
 * 2022-09-14 add if (adjustedImage == null) 
 * 2023-04-10 l:279 f:LoadUrl add try catch
 * 2023-06-08 l:110 f:GCodeFromImage_FormClosing    set immages=null to avoid ThreadException: Except: Parameter is not valid. Source: System.Drawing Target: Int32 get_Width()
 * 2024-05-04 l:585 f:ApplyColorCorrections check if originalImage!=null
 * 2024-12-12 add PixelArt
*/

using AForge.Imaging.ColorReduction;
using AForge.Imaging.Filters;
using GrblPlotter.Helper;
using GrblPlotter.UserControls;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace GrblPlotter
{
    public partial class GCodeFromImage : Form
    {
        private Bitmap originalImage;
        private Bitmap adjustedImage;
        private Bitmap resultImage;

        private static int toolTableCount = 0;      // amount of toolProp
        private static int imageColors = 0;         // amount of single colors

        private static int pixelCount = 100;
        private static bool useFullReso = false;
        private static decimal resoFullX = 1;
        private static decimal resoFullY = 1;
        private static decimal resoDesiredX = 1;
        private static decimal resoDesiredY = 1;
        private static int resoFactorX = 1;
        private static int resoFactorY = 1;

        private static readonly bool gcodeSpindleToggle = false; // Switch on/off spindle for Pen down/up (M3/M5)
        private static bool loadFromFile = false;
        private static readonly Color backgroundColor = Color.White;

        private static decimal AspectRatioOriginalImage; //Used to lock the aspect ratio when the option is selected
        private static decimal oldWidth = 0, oldHeight = 0;

        public string ImageGCode
        { get { return ImageGenerator.ImageGCode; } }   // uretim Core tarafinda

        private bool useColorMode = false;
        private bool applyPercentLimit = false;

        internal static List<GrayProp> GrayValueMap = new List<GrayProp>();   // load color palette into this array
        private static int GrayValueMapAmountOfValues = 0;

        // Replace orginal color by nearest color from tool table
        // FillToolListElements-up usedColor array
        private static short[,] resultToolNrArray;

        // Trace, Debug, Info, Warn, Error, Fatal
        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();
        private static bool logEnable = true;

        public event EventHandler<UserControlGuiControlEventArgs> RaiseGuiControlEvent;
        protected virtual void OnRaiseGuiControlEvent(UserControlGuiControlEventArgs e)
        { RaiseGuiControlEvent?.Invoke(this, e); }

        private void GCodeFromImage_FormClosing(object sender, FormClosingEventArgs e)
        {
            Logger.Info("++++++ GCodeFromImage STOP ++++++");
            Properties.Settings.Default.locationImageForm = Location;

            int processingMode = Properties.Settings.Default.importImageProcessingMode;
            if (RbGrayscalePattern.Checked) { Properties.Settings.Default.importImageProcessingMode = 0; }
            else if (RbGrayscaleVector.Checked) { Properties.Settings.Default.importImageProcessingMode = 1; }
            else if (RbPixelArt.Checked) { Properties.Settings.Default.importImageProcessingMode = 2; }

            if (RbStartGrayZ.Checked) { Properties.Settings.Default.importImageGrayAsMode = 0; }
            else if (RbStartGrayS.Checked) { Properties.Settings.Default.importImageGrayAsMode = 1; }
            else if (RbStartGraySpecial.Checked) { Properties.Settings.Default.importImageGrayAsMode = 2; }

            Properties.Settings.Default.Save();

            pictureBox1.Image = null;
            adjustedImage = null;
            originalImage = null;
            resultImage = null;
        }
        private void GCodeFromImage_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.V && e.Modifiers == Keys.Control)
            {
                LoadClipboard();
                e.SuppressKeyPress = true;
            }
        }
        private void GCodeFromImage_Resize(object sender, EventArgs e)
        {
            panel1.Width = Width - 560;
            pictureBox1.Width = Width - 560;
            panel1.Height = Height - 70;
            pictureBox1.Height = Height - 70;
            pictureBox1.Refresh();
        }

        public GCodeFromImage(bool loadFile = false)
        {
            CultureInfo ci = new CultureInfo(Properties.Settings.Default.guiLanguage);
            Logger.Info("++++++ GCodeFromImage loadFile:{0} START ++++++", loadFile);
            Thread.CurrentThread.CurrentCulture = ci;
            Thread.CurrentThread.CurrentUICulture = ci;
            InitializeComponent();

            GrayValueMap = new List<GrayProp>();
            for (int i = 0; i <= 255; i++)
            { GrayValueMap.Add(new GrayProp((byte)i, 0)); }	// preset list

            loadFromFile = loadFile;
            FillUseCaseFileList(Datapath.Usecases);
            FillPatternFilesList(Datapath.Examples);
            this.Icon = Properties.Resources.Icon;
            UpdateLogging();
        }

        #region load picture
        // load picture when form opens
        private void ImageToGCode_Load(object sender, EventArgs e)
        {
            Location = Properties.Settings.Default.locationImageForm;
            Size desktopSize = System.Windows.Forms.SystemInformation.PrimaryMonitorSize;
            if ((Location.X < -20) || (Location.X > (desktopSize.Width - 100)) || (Location.Y < -20) || (Location.Y > (desktopSize.Height - 100))) { CenterToScreen(); }

            RbPixelArtShape.Checked = !Properties.Settings.Default.importImagePixelArtDrawDot;
            RbPixelArtDrawShapeRect.Checked = !Properties.Settings.Default.importImagePixelArtDrawShapeCircle;

            DisableControlEvents();
            {
                if (Properties.Settings.Default.importImageColorMode)
                { tabControl2.SelectedTab = tabPage2Color; useColorMode = true; }           // show GroupColor Mode tab
                else
                { tabControl2.SelectedTab = tabPage2Gray; }

                int processingMode = Properties.Settings.Default.importImageProcessingMode;
                if (processingMode <= 0)
                {
                    RbGrayscalePattern.Checked = true;
                    GbOutputSizeSet.Visible = true;
                    GbOutputSizeShow.Visible = false;
                    RbGrayscaleVector_CheckedChanged(sender, e);
                }
                else if (processingMode == 1)
                {
                    RbGrayscaleVector.Checked = true;
                    GbOutputSizeSet.Visible = true;
                    GbOutputSizeShow.Visible = false;
                    RbGrayscaleVector_CheckedChanged(sender, e);
                }
                else if (processingMode >= 2)
                {
                    RbPixelArt.Checked = true;
                    GbOutputSizeSet.Visible = false;
                    GbOutputSizeShow.Visible = true;
                    RbGrayscaleVector_CheckedChanged(sender, e);
                }

                int grayMode = Properties.Settings.Default.importImageGrayAsMode;
                if (grayMode <= 0) { RbStartGrayZ.Checked = true; }
                else if (grayMode == 1) { RbStartGrayS.Checked = true; }
                else if (grayMode >= 2) { RbStartGraySpecial.Checked = true; }

                TabControl2_SelectedIndexChanged(null, null);           // don't 'ApplyColorCorrections'			
            }
            EnableControlEvents();

            ResetColorCorrectionControls();

            originalImage = new Bitmap(Properties.Resources.modell);
            if (loadFromFile) LoadExtern(lastFile, false);          // ProcessLoading later

            ProcessLoading();   		// reset color corrections
            UpdateColorPaletteList();		// show tool-files and last loaded toolProp
            Highlight();
        }

        private static string lastFile = "";
        //OpenFile, save picture grayscaled to originalImage and save the original aspect ratio to ratio
        private void BtnLoad_Click(object sender, EventArgs e)
        {
            try
            {
                using (OpenFileDialog sfd = new OpenFileDialog())
                {
                    sfd.Filter = "Images|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.tif;";
                    if (sfd.ShowDialog() == DialogResult.OK)
                    {
                        if (!File.Exists(sfd.FileName)) return;
                        lastFile = sfd.FileName;
                        try
                        {
                            originalImage = new Bitmap(System.Drawing.Image.FromFile(sfd.FileName));
                            Logger.Info("### btnLoad_Click: {0}", sfd.FileName);
                            ProcessLoading();   // reset color corrections
                        }
                        catch (Exception err)
                        {
                            Logger.Error(err, "BtnLoad_Click ");
                            MessageBox.Show("Error loading image:\r\n" + err.Message, "Error");
                        }
                    }
                }
            }
            catch (Exception err)
            {
                Logger.Error(err, "btnLoad_Click ");
                MessageBox.Show("Error opening file: " + err.Message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        public void LoadExtern(string file, bool process = true)		// called from MainFormLoadFile 466
        {
            if (!File.Exists(file)) return;
            lastFile = file;
            try
            {
                originalImage = new Bitmap(System.Drawing.Image.FromFile(file));
                Logger.Info("### LoadExtern: {0}", file);
                if (process) ProcessLoading();   // reset color corrections
            }
            catch (Exception err)
            {
                Logger.Error(err, "LoadExtern ");
                MessageBox.Show("Error loading image:\r\n" + err.Message, "Error");
            }
        }

        private void CopyToolStripMenuItem_Click(object sender, EventArgs e)
        { Clipboard.SetImage(pictureBox1.Image); }

        private void SetAsOriginalToolStripMenuItem_Click(object sender, EventArgs e)
        {
            originalImage = new Bitmap(pictureBox1.Image);
            ProcessLoading();
        }

        private void PasteFromClipboardToolStripMenuItem_Click(object sender, EventArgs e)
        { LoadClipboard(); }
        public void LoadClipboard()									// called from MainFormLoadFile 1383
        {
            try
            {
                IDataObject iData = Clipboard.GetDataObject();
                Logger.Info("### pasteFromClipboard");
                if ((iData != null) && (iData.GetDataPresent(DataFormats.Bitmap)))
                {
                    lastFile = "";
                    originalImage = new Bitmap(Clipboard.GetImage());
                    ProcessLoading();   // reset color corrections
                }
            }
            catch (Exception err)
            { Logger.Error(err, "LoadClipboard "); }
        }

        public void LoadUrl(string url)								// called from MainFormLoadFile 654
        {
            try
            {
                pictureBox1.Load(url);
                originalImage = new Bitmap(pictureBox1.Image);
                ProcessLoading();   // reset color corrections
            }
            catch (Exception err)
            {
                Logger.Error(err, "LoadUrl {0} ", url);
                MessageBox.Show(string.Format("Error on loading from URL '{0}'\r\n{1}", url, err.Message), "Error");
            }
        }

        private void GCodeFromImage_DragEnter(object sender, DragEventArgs e)
        { e.Effect = DragDropEffects.All; }

        private void GCodeFromImage_DragDrop(object sender, DragEventArgs e)
        {
            string[] files = (string[])e.Data.GetData(DataFormats.FileDrop);
            if (files != null)
            { LoadExtern(files[0]); }
        }

        /**** after loading an image *****/
        private void ProcessLoading()
        {
            useColorMode = (tabControl2.SelectedIndex == 0);
            // if (logEnable) 
            Logger.Trace("ProcessLoading useColorMode:{0}", useColorMode);

            lblStatus.Text = "Opening file...";
            adjustedImage = new Bitmap(originalImage);
            resultImage = new Bitmap(originalImage);

            AspectRatioOriginalImage = (decimal)((double)originalImage.Width / (double)originalImage.Height);         //Save ratio for future use if needled
            if (AspectRatioOriginalImage == 0)
            {
                Logger.Error("ProcessLoading ratio=0  width:{0}  height:{1}", originalImage.Width, originalImage.Height);
                AspectRatioOriginalImage = 1;
            }

            DisableControlEvents();
            {   /* set numeric-up/down controls */
                nUDHeight.ValueChanged -= NudWidthHeight_ValueChanged;
                oldWidth = Properties.Settings.Default.importImageWidth;    //nUDWidth.Value;
                oldHeight = (decimal)(oldWidth / AspectRatioOriginalImage);               //Initialize y size
                if (nUDHeight.Maximum < oldHeight) { nUDHeight.Maximum = oldHeight; }
                if (nUDHeight.Minimum > oldHeight) { nUDHeight.Minimum = oldHeight; }
                nUDHeight.Value = oldHeight;
                nUDHeight.ValueChanged += NudWidthHeight_ValueChanged;

                tabControl1.SelectedIndex = 0;      // switch to 1st tab after loading an image

                GetColorPaletteSettings();             // get max toolProp from tooltable or 255 in grayscale mode
                imageColors = CountImageColors();   // get amount of different colors in adjustedImage

                if (imageColors < toolTableCount)
                    nUDMaxColors.Value = imageColors;
            }
            EnableControlEvents();

            ListAvailableTools();                                   // FillToolListElements CheckedListBoxTools and enable all Items
            ApplyColorCorrections("ProcessLoading");                                // show current result

            Logger.Trace("ProcessLoading 2");
            if (useColorMode)
                GenerateResultImage(ref resultToolNrArray);         // FillToolListElements resultToolNrArray (Image-Pixel=ToolNr)
            else
                GenerateResultImageGray(ref resultToolNrArray);   	// FillToolListElements resultToolNrArray (Image-Pixel=GrayVal)
        }
        #endregion

        private void GetColorPaletteSettings()
        {
            if (useColorMode) // use color mode
            {
                toolTableCount = Colors.MyPalette.Count;// ToolTable.Init(" (GCodeFromImage)");// - 1;       // 1 entry reserved
            }
            else
            {
                toolTableCount = 255;
            }
            preventEvent = true;
            nUDMaxColors.ValueChanged -= ApplyColorCorrectionsEvent;        // avoid event after manual change
            nUDMaxColors.Maximum = toolTableCount;
            nUDMaxColors.Value = toolTableCount;
            nUDMaxColors.ValueChanged += ApplyColorCorrectionsEvent;
            preventEvent = false;

            if (logEnable) Logger.Trace("GetColorPaletteSettings {0}  useColorMode:{1}", toolTableCount, useColorMode);
        }

        /***** CheckedListBoxTools *****/
        private void ListAvailableTools(bool all = true)
        {
            CheckedListBoxTools.SelectedIndexChanged -= CheckedListBoxTools_SelectedIndexChanged;
            CheckedListBoxTools.Items.Clear();          // CheckedListBox
            int listed = 0;
            int used = 0;
            if (useColorMode)
            {
                Colors.SortByToolNR(false);
                int tmpCount = pixelCount;                  // keep original counter 
                                                            //     if (cbExceptColor.Checked)
                                                            //       tmpCount -= ToolTable.PixelCount(0);    // no color-except
                if (tmpCount < 1) { tmpCount = 1; }

                if (RbSortToolsByPixel.Checked)
                    Colors.SortByPixelCount(CbSortInvert.Checked);
                else
                    Colors.SortByToolNR(CbSortInvert.Checked);

                int toolPixelCount;
                float percent;
                //        if (logEnable) Logger.Info("ListAvailableTools cnt1:{0}  all:{1}  exception-cnt:{2}  tmpCount:{3}", ToolTable.PixelCount(1), pixelCount, ToolTable.PixelCount(0), tmpCount);
                for (int i = 0; i < Colors.MyPalette.Count; i++)
                {
                    //        ToolTable.SetIndex(i);
                    toolPixelCount = Colors.MyPalette[i].PixelCount;//  ToolTable.PixelCount(i);
                    percent = (toolPixelCount * 100 / tmpCount);
                    if ((all || Colors.MyPalette[i].Use) && (toolPixelCount > 0))
                    {
                        CheckedListBoxTools.Items.Add(string.Format("{0,2}) {1,10}    {2,5:##0.00}%    {3,6}", Colors.MyPalette[i].ToolNr, Colors.MyPalette[i].Name, percent, toolPixelCount), Colors.MyPalette[i].Use);
                        if (Colors.MyPalette[i].Use) used++;
                        listed++;
                    }
                }
                if (logEnable) Logger.Trace("ListAvailableTools all:{0}  listed:{1}  used:{2}", toolTableCount, listed, used);
            }
            else
            {
                ImageGenerator.SortByGrayAmount(true);
                long toolPixelCount;
                float percent;
                bool unCheckBackground = cbExceptColor.Checked;
                int backGray = (cbExceptColor.BackColor.R + cbExceptColor.BackColor.G + cbExceptColor.BackColor.B) / 3;
                if (logEnable) Logger.Trace("ListAvailableTools GetGreyLevel {0}    {1}  {2}  {3} ", backGray, cbExceptColor.BackColor.R, cbExceptColor.BackColor.G, cbExceptColor.BackColor.B);
                bool useGray;

                for (int i = 0; i < GrayValueMap.Count; i++)
                {
                    toolPixelCount = GrayValueMap[i].Count;
                    percent = (toolPixelCount * 100 / pixelCount);
                    if ((all && (GrayValueMap[i].Count > 0)) || GrayValueMap[i].Use)
                    {
                        useGray = GrayValueMap[i].Use;
                        if (unCheckBackground && (GrayValueMap[i].GrayVal == backGray))
                        { GrayValueMap[i].Use = useGray = false; }

                        CheckedListBoxTools.Items.Add(string.Format("{0,3}) {1,6:###}    {2,5:##0.00}%    {3,6}", i, GrayValueMap[i].GrayVal.ToString(), percent, toolPixelCount), useGray);

                        if (useGray) used++;

                        listed++;
                    }
                }
                GrayValueMapAmountOfValues = listed;
                if (logEnable) Logger.Trace("ListAvailableTools gray all:{0}  listed:{1}  used:{2}", 255, listed, used);
            }
            CheckedListBoxTools.SelectedIndexChanged += CheckedListBoxTools_SelectedIndexChanged;
        }

        /// <summary>
        /// UpdateToolTip result after deselecting toolProp
        /// </summary>
        private void CheckedListBoxTools_SelectedIndexChanged(object sender, EventArgs e)
        {
            int checkedCount = 0;
            if (useColorMode)
            {
                Colors.SortByToolNR(false);
                for (int i = 0; i < CheckedListBoxTools.Items.Count; i++)      // index = unknown
                {
                    if (Int32.TryParse((CheckedListBoxTools.Items[i].ToString().Split(')'))[0], out int toolNr))    // get toolNr from text
                    {
                        //         ToolTable.SetIndex(ToolTable.GetIndexByToolNR(toolNr));                     // get index from toolNr
                        //         ToolTable.SetSelected(CheckedListBoxTools.GetItemChecked(i));                          // set selected property of index
                        if (CheckedListBoxTools.GetItemChecked(i))
                            checkedCount++;
                        //				Logger.Trace("ClbTools_SelectedIndexChanged  i:{0}  toolNr:{1}   checked:{2}   IndexSelected:{3}", i, toolNr, CheckedListBoxTools.GetItemChecked(i), ToolTable.IndexSelected());
                    }
                }
                Logger.Trace("CheckedListBoxTools_SelectedIndexChanged");
                GenerateResultImage(ref resultToolNrArray);         // FillToolListElements resultToolNrArray (Image-Pixel=ToolNr)
            }
            else
            {
                SortByGrayValue(false);
                string txt;

                for (int i = 0; i <= 255; i++)
                { GrayValueMap[i].Use = false; }

                bool isCheck;

                for (int i = 0; i < CheckedListBoxTools.Items.Count; i++)
                {
                    txt = CheckedListBoxTools.Items[i].ToString().Substring(8, 3);
                    //    Logger.Info("{0} '{1}'", i, txt);
                    if (Int32.TryParse(txt, out int grayIndex))    // get toolNr from text
                    {
                        isCheck = CheckedListBoxTools.GetItemChecked(i);
                        GrayValueMap[grayIndex].Use = isCheck;

                        if (isCheck)
                        {
                            checkedCount++;
                            //                    Logger.Trace("Index:{0}  grayIndex:{1}   Val:{2}  Used", i, grayIndex, GrayValueMap[grayIndex].GrayVal);
                        }
                    }
                }
                GenerateResultImageGray(ref resultToolNrArray);
            }
            if (logEnable) Logger.Trace("##### CheckedListBoxTools_SelectedIndexChanged Items:{0}   Checked:{1}", CheckedListBoxTools.Items.Count, checkedCount);

            pictureBox1.Image = resultImage;
            lblImageSource.Text = "result";
            Refresh();
        }

        /*****************************************************************
        ********************* Apply filters  *****************************
        ******************************************************************/
        //Contrast adjusted by user
        private bool preventEvent = false;
        private void ApplyColorCorrectionsEvent(object sender, EventArgs e)		// nUDMaxColors.ValueChanged  nUDResoX/Y, GrayscaleChannels, Gamma, Contrast, Bright, Satur, Hue, tBR/G/B/ZMin/ZMax
        {
            if (logEnable) Logger.Trace("ApplyColorCorrectionsEvent  sender:{0}   preventEvent:{1} ", ((Control)sender).Name, preventEvent);
            if (preventEvent) return;
            if ((sender.GetType() == typeof(RadioButton)) && !((RadioButton)sender).Checked) return;
            //    if ((sender.GetType() == typeof(CheckBox)) && !((CheckBox)sender).Checked) return;

            DisableControlEvents();
            {
                if ((((Control)sender).Name == "cBReduceColorsToolTable") && cBReduceColorsToolTable.Checked && (GrayValueMapAmountOfValues > 0))
                { nUDMaxColors.Maximum = GrayValueMapAmountOfValues; nUDMaxColors.Value = GrayValueMapAmountOfValues; }
                if (nUDResoY.Value < nUDResoX.Value)
                { nUDResoY.Value = nUDResoX.Value; }
            }
            EnableControlEvents();

            ApplyColorCorrections("ApplyColorCorrectionsEvent");
        }

        private bool scrollBarClicked = false;
        private void ApplyColorCorrectionsEventScrollBar(object sender, EventArgs e)		// Gamma, Contrast, Bright, Satur, Hue, tBR/G/B/ZMin/ZMax
        {
            if (scrollBarClicked)
                return;
            ApplyColorCorrectionsEvent(sender, e);
        }
        private void ScrollBar_MouseDown(object sender, MouseEventArgs e)
        { scrollBarClicked = true; }

        private void ScrollBar_MouseUp(object sender, MouseEventArgs e)
        {
            if (!scrollBarClicked)
                return;
            scrollBarClicked = false;
            ApplyColorCorrectionsEvent(sender, e);
        }


        private void ShowResultImage(bool showResult = true)//, bool preview = false)
        {
            //  if (logEnable) 
            Logger.Trace("ShowResultImage showResult:{0}", showResult);

            if (adjustedImage == null) { Logger.Warn("ShowResultImage adjustedImage == null"); return; }//if no image, do nothing

            if (useColorMode)
                GenerateResultImage(ref resultToolNrArray);      // FillToolListElements countColors
            else
                GenerateResultImageGray(ref resultToolNrArray);

            if (showResult)
            {
                pictureBox1.Image = resultImage;
                lblImageSource.Text = "result";
            }
            Refresh();
        }

        /// <summary>
        /// Count usage of tool-colors
        /// </summary>


        /// <summary>
        /// Generate result image and FillToolListElements resultToolNrArray
        /// </summary>
        private void GenerateResultImage(ref short[,] tmpToolNrArray)      // and count tool colors
        {//https://www.codeproject.com/Articles/17162/Fast-GroupColor-Depth-Change-for-Bitmaps

            if (adjustedImage == null) { Logger.Warn("GenerateResultImage adjustedImage == null"); return; }//if no image, do nothing
            if (logEnable) Logger.Trace("GenerateResultImage ");

            Color originalColor, replaceColor;
            Colors.Clear();
            Colors.ExceptionColor.Col = cbExceptColor.BackColor;
            Colors.ExceptionColor.Use = cbExceptColor.Checked;

            int mode = conversionMode;
            BitmapData dataAdjusted = null;
            BitmapData dataResult = null;
            lblStatus.Text = "Generate result image...";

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

                    if (originalColor.A == 0)                 // skip exception, removed: cbExceptAlpha.Checked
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
                EventCollector.StoreException(errString + "  " + err.Message);
                resultImage?.UnlockBits(dataResult);
                adjustedImage?.UnlockBits(dataAdjusted);
            }
            lblStatus.Text = "Done";
            pictureBox1.Image = resultImage;
            lblImageSource.Text = "result";
            Refresh();
        }

        private void GenerateResultImageGray(ref short[,] tmpToolNrArray)      // and count tool colors
        {//https://www.codeproject.com/Articles/17162/Fast-GroupColor-Depth-Change-for-Bitmaps

            if (adjustedImage == null) { Logger.Warn("GenerateResultImageGray adjustedImage == null"); return; }//if no image, do nothing
            if (logEnable) Logger.Trace("GenerateResultImageGray pixelFormat:{0}", adjustedImage.PixelFormat);

            BitmapData dataAdjusted = null;
            BitmapData dataResult = null;
            lblStatus.Text = "Generate result image...";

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

                    if (!GrayValueMap[b].Use)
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
                EventCollector.StoreException(errString + "  " + err.Message);

                //	Logger.Error(err,"generateResultImage pixelFormat:{0} ", adjustedImage.PixelFormat);
                //    EventCollector.StoreException("generateResultImageGray: size:"+rectWidth+" x "+rectHeight+"  pixelFormat: " + adjustedImage.PixelFormat.ToString() + "  " +err.Message);
                resultImage?.UnlockBits(dataResult);
                adjustedImage?.UnlockBits(dataAdjusted);
            }
            lblStatus.Text = "Done";
            pictureBox1.Image = resultImage;
            lblImageSource.Text = "result";
            Refresh();
        }

        private bool updateLabelColorCount = false;
        private void Timer1_Tick(object sender, EventArgs e)
        {
            if (updateLabelColorCount)
            {
                if (logEnable) Logger.Trace("Timer1_Tick call CountImageColors");
                {
                    imageColors = CountImageColors();   // get amount of different colors in adjustedImage
                                                        //   if (imageColors < toolTableCount)
                    {
                        nUDMaxColors.ValueChanged -= ApplyColorCorrectionsEvent;        // avoid event after manual change
                        nUDMaxColors.Maximum = imageColors;
                        nUDMaxColors.Value = imageColors;
                        nUDMaxColors.ValueChanged += ApplyColorCorrectionsEvent;        // avoid event after manual change
                    }
                }
            }
        }

        /// <summary>
        /// Count amount of different colors in adjusted image
        /// </summary>
        private int CountImageColors()
        {   // Lock the bitmap's bits.  
            if (adjustedImage == null) { Logger.Warn("CountImageColors adjustedImage == null"); return 1; }//if no image, do nothing
            Rectangle rect;
            try
            {
                rect = new Rectangle(0, 0, adjustedImage.Width, adjustedImage.Height);
            }
            catch (Exception err)
            {
                EventCollector.StoreException("CountImageColors1: size:" + adjustedImage.Width + " x " + adjustedImage.Height + " " + err);
                Logger.Error(err, "CountImageColors ");
                MessageBox.Show("Error count image colors - width or height not ok?:\r\n" + err.Message, "Error");
                return 1;
            }

            BitmapData bmpData = adjustedImage.LockBits(rect, ImageLockMode.ReadWrite, adjustedImage.PixelFormat);
            IntPtr ptr = bmpData.Scan0;                         // Get the address of the first line.
            long bytes = bmpData.Stride * adjustedImage.Height;  // Declare an array to hold the bytes of the bitmap.
            byte[] rgbValues = new byte[bytes];
            byte r, g, b, a;
            Marshal.Copy(ptr, rgbValues, 0, (int)bytes);             // Copy the RGB values into the array.
                                                                     //      int count = 0;
            long stride = bmpData.Stride;
            var differentColor = new HashSet<System.Drawing.Color>();          // count each color once
            try
            {
                for (long column = 0; column < bmpData.Height; column++)
                {
                    for (long row = 0; row < bmpData.Width; row++)
                    {
                        b = (byte)(rgbValues[(column * stride) + (row * 4) + 0]);  // https://stackoverflow.com/questions/8104461/pixelformat-format32bppargb-seems-to-have-wrong-byte-order
                        g = (byte)(rgbValues[(column * stride) + (row * 4) + 1]);
                        r = (byte)(rgbValues[(column * stride) + (row * 4) + 2]);
                        a = (byte)(rgbValues[(column * stride) + (row * 4) + 3]);
                        differentColor.Add(Color.FromArgb(a, r, g, b));
                        //            count++;
                    }
                }
            }
            catch (Exception err)
            {
                string errString = string.Format("CountImageColors2: size:{0} x {1}  bits:{2}", adjustedImage.Width, adjustedImage.Height, Image.GetPixelFormatSize(adjustedImage.PixelFormat));
                Logger.Error(err, "{0}  ", errString);
                EventCollector.StoreException(errString + "  " + err.Message);

                //    EventCollector.StoreException("CountImageColors2: size:"+adjustedImage.Width+" x "+adjustedImage.Height+" " +err);
                //    Logger.Error(err, "CountImageColors ");
                //    MessageBox.Show("Error count image colors - width or height not ok?:\r\n" + err.Message, "Error");
                return 1;
            }
            finally
            { adjustedImage.UnlockBits(bmpData); }

            lblColors.Text = "Number of colors: " + differentColor.Count.ToString();
            if (logEnable) Logger.Trace("CountImageColors Count:{0}   update:{1}", differentColor.Count, updateLabelColorCount);
            updateLabelColorCount = false;
            return differentColor.Count;
        }

        //Quick preview of the original image. Todo: use a new image container for fas return to processed image
        private void BtnCheckOrig_MouseDown(object sender, MouseEventArgs e)
        { ShowResultImage(); }
        private void BtnCheckOrig_MouseUp(object sender, MouseEventArgs e)
        {
            if (adjustedImage == null) return;//if no image, do nothing
            pictureBox1.Image = adjustedImage;
            cBPreview.Checked = false;
            lblImageSource.Text = "modified";
        }

        private void BtnShowOrig_MouseDown(object sender, MouseEventArgs e)
        { pictureBox1.Image = originalImage; lblImageSource.Text = "original"; }

        private void BtnShowOrig_MouseUp(object sender, MouseEventArgs e)
        {
            if (cBPreview.Checked)
            { pictureBox1.Image = resultImage; lblImageSource.Text = "result"; }
            else
            { pictureBox1.Image = adjustedImage; lblImageSource.Text = "modified"; }
        }

        /* UpdateToolTip textbox */

        /*****************************************************************
        ********************* Generate GCode *****************************
        ******************************************************************/
        /// <summary>
        /// Kontrollerden motorun istek nesnesini kurar. Eslemeyi ELLE yazmadim -
        /// tasima sirasinda kullanilan donusum haritasi tersine cevrilerek uretildi,
        /// yani "hangi kontrol hangi alana" sorusunun tek bir kaynagi var.
        /// </summary>
        /* Renk duzeltme hatti ImageGenerator'a tasindi. Burada kalan uc is FORMUN:
         * arayuz olaylarini susturmak, motorun urettigi goruntuyu geri almak ve
         * onizlemeyi cizmek. Motorun ekran diye bir kavrami yok.                */
        private void ApplyColorCorrections(string source)
        {
            DisableControlEvents();

            ImageGenerator.Preprocess(BuildRequest(), source);

            /* Motor bitmap'leri kendi icinde tutuyor; form onizleme ve uretim icin
             * sonucu geri aliyor. Kopyalanan referans, goruntu degil. */
            adjustedImage = ImageGenerator.AdjustedImage;
            resultImage = ImageGenerator.ResultImage;
            resultToolNrArray = ImageGenerator.ResultToolNrArray;

            ShowResultImage();
            EnableControlEvents();
        }

        private ImageGeneratorRequest BuildRequest()
        {
            return new ImageGeneratorRequest
            {
                OutlineSmoothValue = nUDGCodeOutlineSmooth.Value,
                OutlineShrink = cBGCodeOutlineShrink.Checked,
                OutlineSmooth = cBGCodeOutlineSmooth.Checked,
                Outline = cBGCodeOutline.Checked,
                Fill = cBGCodeFill.Checked,
                ZTop = nUDZTop.Value,
                ZBottom = nUDZBottom.Value,
                STop = nUDSTop.Value,
                SBottom = nUDSBottom.Value,
                SpecialTop = nUDSpecialTop.Value,
                SpecialBottom = nUDSpecialBottom.Value,
                StartGraySpecial = RbStartGraySpecial.Checked,
                StartGrayZ = RbStartGrayZ.Checked,
                StartGrayS = RbStartGrayS.Checked,
                PixelArtDotsPerPixel = NuDPixelArtDotsPerPixel.Value,
                PixelArtShapePenDiameter = NuDPixelArtShapePenDiameter.Value,
                PixelArtDotSize = NuDPixelArtDotSize.Value,
                PixelArtGapSize = NuDPixelArtGapSize.Value,
                PixelArtDrawShapeScript = RbPixelArtDrawShapeScript.Checked,
                PixelArtDrawShapeRect = RbPixelArtDrawShapeRect.Checked,
                PixelArtShapeFill = CbPixelArtShapeFill.Checked,
                PixelArtShape = RbPixelArtShape.Checked,
                PixelArt = RbPixelArt.Checked,
                SpiralCenterX = NuDSpiralCenterX.Value,
                SpiralCenterY = NuDSpiralCenterY.Value,
                ResoX = nUDResoX.Value,
                ResoY = nUDResoY.Value,
                Width = nUDWidth.Value,
                Height = nUDHeight.Value,
                CodeValue1 = tBCodeValue1.Text,
                CodeValue2 = tBCodeValue2.Text,
                CodeBefore = tBCodeBefore.Text,
                CodeAfter = tBCodeAfter.Text,
                ResolutionFromPenWidth = cBResolutionPenWidth.Checked,
                OnlyLeftToRight = cBOnlyLeftToRight.Checked,
                LaserModeOnStart = cBLaserModeOnStart.Checked,
                LaserModeOffEnd = cBLaserModeOffEnd.Checked,
                Compress = cBCompress.Checked,
                SortInvert = CbSortInvert.Checked,
                PenUpOnZero = CbPenUpOn0.Checked,
                LaserOnly = CbLaserOnly.Checked,
                EngravingTopDown = CbEngravingTopDown.Checked,
                EngravingCross = CbEngravingCross.Checked,
                EngravingLine = RbEngravingLine.Checked,
                SortToolsByPixel = RbSortToolsByPixel.Checked,
                EngravingPattern1 = rbEngravingPattern1.Checked,
                EngravingPattern2 = rbEngravingPattern2.Checked,
                EngravingPattern3 = rbEngravingPattern3.Checked,
                EngravingAngle = NudEngravingAngle.Value,
                PixelArtDrawShapeScriptText = TbPixelArtDrawShapeScript.Text,
                ExceptColorEnabled = cbExceptColor.Checked,
                ExceptColor = cbExceptColor.BackColor,
                SkipToolOrder = cbSkipToolOrder.Checked,
                SpindleToggle = gcodeSpindleToggle,
                GrayValueMap = GrayValueMap,
                OriginalImage = originalImage,
                AdjustedImage = adjustedImage,
                ResultImage = resultImage,
                ResultToolNrArray = resultToolNrArray,
                ResoFactorX = resoFactorX,
                ResoFactorY = resoFactorY,
                ResoDesiredX = resoDesiredX,
                ResoDesiredY = resoDesiredY,
                PixelCount = pixelCount,
                LogEnable = logEnable,
                BWThreshold = tBarBWThreshold.Value,
                Brightness = tBarBrightness.Value,
                Contrast = tBarContrast.Value,
                Gamma = tBarGamma.Value,
                HueShift = tBarHueShift.Value,
                Saturation = tBarSaturation.Value,
                RedMin = tBRMin.Value,
                RedMax = tBRMax.Value,
                GreenMin = tBGMin.Value,
                GreenMax = tBGMax.Value,
                BlueMin = tBBMin.Value,
                BlueMax = tBBMax.Value,
                GrayscaleChannel = cbGrayscaleChannel.Checked,
                Grayscale = cbGrayscale.Checked,
                ColorTab = tabControl2.SelectedIndex,
                BlackWhiteEnable = CbBlackWhiteEnable.Checked,
                ChannelB = RbChannelB.Checked,
                ChannelC = RbChannelC.Checked,
                ChannelG = RbChannelG.Checked,
                ChannelK = RbChannelK.Checked,
                ChannelM = RbChannelM.Checked,
                ChannelR = RbChannelR.Checked,
                ChannelY = RbChannelY.Checked,
                FilterRemoveArtefact = cBFilterRemoveArtefact.Checked,
                FilterHistogram = cBFilterHistogram.Checked,
                FilterEdge = cBFilterEdge.Checked,
                Posterize = cBPosterize.Checked,
                Preview = cBPreview.Checked,
                ReduceColorsDithering = cBReduceColorsDithering.Checked,
                ReduceColorsToolTable = cBReduceColorsToolTable.Checked,
                ModeDither = rbModeDither.Checked,
                ColorPercent = nUDColorPercent.Value,
                MaxColors = nUDMaxColors.Value,
                MaxColorsMin = nUDMaxColors.Minimum,
                MaxColorsMax = nUDMaxColors.Maximum,
                GcodeSelectionEnabled = gBgcodeSelection.Enabled
            };
        }

        public void BtnGenerateClick(object sender, EventArgs e)
        {
            Logger.Trace("▼▼▼▼▼▼▼▼▼▼▼▼ BtnGenerateClick ");
            //    OnRaiseGuiControlEvent(new UserControlGuiControlEventArgs(GuiControl.guiUpdate, 13));

            UpdateLogging();
            Cursor.Current = Cursors.WaitCursor;
            bool applyPixelArt = RbPixelArt.Checked;
            if (applyPixelArt)
            {
                if (CbPixelArtLimit.Checked)
                {
                    int maxA = (int)NuDPixelArtLimitCount.Value * 1000;
                    int nowA = originalImage.Width * originalImage.Height;
                    if (nowA > maxA)
                    {
                        Logger.Trace("resize nowA:{0}   maxA:{1}", nowA, maxA);
                        int nowX = originalImage.Width;
                        int nowY = originalImage.Height;
                        double ratio = (double)nowY / (double)nowX;         // nowA=nowX*nowX*ratio
                        double maxX = Math.Sqrt(maxA / ratio);
                        double maxY = maxX * ratio;
                        Logger.Trace("resize old:{0} {1}  new:{2} {3}   ratio:{4:0.00}", nowX, nowY, (int)maxX, (int)maxY, ratio);
                        ResizeNearestNeighbor filterResize = new ResizeNearestNeighbor((int)maxX, (int)maxY);
                        originalImage = filterResize.Apply(originalImage);
                    }
                }
                UpdateSizeControls();
            }
            GetColorPaletteSettings();
            Gcode.Setup(false);

            ApplyColorCorrections("BtnGenerateClick");

            if (useColorMode)
                GenerateResultImage(ref resultToolNrArray);      // FillToolListElements countColors
            else
                GenerateResultImageGray(ref resultToolNrArray);

            if (useColorMode)	//tabControl2.SelectedIndex == 0)     // GroupColor mode
            {
                Logger.Info("▼▼▼▼ Generate GCode in color mode   {0}", resultToolNrArray.Length);
                cBPreview.Checked = true;
                ImageGenerator.GenerateHorizontal(BuildRequest(), true, applyPixelArt);	    // with or without tool-table	- GCodeFromImageCreate.cs
            }
            else
            {
                Logger.Info("▼▼▼▼ Generate GCode in grayscale mode mode - {0}", (RbGrayscaleVector.Checked ? "vectorize" : "height data"));
                if (RbGrayscaleVector.Checked)
                    ImageGenerator.GenerateHorizontal(BuildRequest(), false, applyPixelArt);	// with or without tool-table
                else
                    ImageGenerator.GenerateHeight(BuildRequest(), applyPixelArt);			// in GCodeFromImageCreateHeight.cs
            }
            Cursor.Current = Cursors.Default;
            //    ResetColorCorrectionControls();
            //     ApplyColorCorrections("BtnGenerateClick");                                // show current result
            if (useColorMode && !applyPixelArt)
            {
                ImageGenerator.ClearBuffer();
                Graphic.CreateGCode();          // result is saved as stringbuilder in Graphic.GCode;
            }

            return;
        }

        private void AutoZoomToolStripMenuItem_Click(object sender, EventArgs e)
        {
            pictureBox1.SizeMode = PictureBoxSizeMode.Zoom;
            pictureBox1.Width = panel1.Width;
            pictureBox1.Height = panel1.Height;
            pictureBox1.Top = 0;
            pictureBox1.Left = 0;
        }

        private void JustShowResult(object sender, EventArgs e)
        { ShowResultImage(); }

        private Point oldPoint = new Point(0, 0);
        private void PictureBox1_MouseMove(object sender, MouseEventArgs e)
        {
            if ((e.Location != oldPoint) || (e.Button == MouseButtons.Left))
            {
                Color clr = backgroundColor;// GetColorAt(e.Location);
                if (pictureBox1.Image != null)
                {
                    Bitmap bmp = new Bitmap(pictureBox1.ClientSize.Width, pictureBox1.ClientSize.Height);
                    pictureBox1.DrawToBitmap(bmp, pictureBox1.ClientRectangle);
                    if ((0 <= e.X) && (e.X < pictureBox1.ClientSize.Width) && (0 <= e.Y) && (e.Y < pictureBox1.ClientSize.Height))
                        clr = bmp.GetPixel(e.X, e.Y);
                    bmp.Dispose();
                }
                if (e.Button == MouseButtons.Left)
                {
                    if (tabPageSize.Visible)
                    {
                        decimal rX = (nUDWidth.Value / nUDHeight.Value) / ((decimal)pictureBox1.ClientSize.Width / (decimal)pictureBox1.ClientSize.Height);
                        decimal rY = 1 / rX;
                        if (rX > 1) { rY = 1; } else { rX = 1; }
                        decimal picBoxX = (decimal)e.X * rY / (decimal)pictureBox1.ClientSize.Width - (rY - 1) / 2;    // (decimal)pictureBox1.ClientSize.Width;
                        decimal picBoxY = (decimal)e.Y * rX / (decimal)pictureBox1.ClientSize.Height - (rX - 1) / 2;   // (decimal)pictureBox1.ClientSize.Height;
                        if (picBoxX < 0) { picBoxX = 0; }
                        if (picBoxX > 1) { picBoxX = 1; }
                        if (picBoxY < 0) { picBoxY = 0; }
                        if (picBoxY > 1) { picBoxY = 1; }
                        NuDSpiralCenterX.Value = picBoxX;
                        NuDSpiralCenterY.Value = 1 - picBoxY;
                    }
                    else
                    {
                        //int i = Colors.GetToolNRByColor(clr, conversionMode);
                        //lblStatus.Text = clr.ToString() + " = " + Colors.MyPalette[i].Name;
						lblStatus.Text = clr.ToString() + " = " +Colors.GetPaletteEntryByColor(clr, conversionMode).Name;
                        if (cbExceptColor.Checked)
                            LblExceptionValue.Text = HexConverter(clr);//.ToString();// + " = " + ToolTable.GetToolName(i);		
                        cbExceptColor.BackColor = clr;
                        ShowResultImage();
                    }
                }
                float zoom = (float)nUDWidth.Value / pictureBox1.Width;
                toolTip1.SetToolTip(pictureBox1, (e.X * zoom).ToString("0.##") + "  " + (e.Y * zoom).ToString("0.##") + "   " + clr.ToString());
                oldPoint = e.Location;
            }
        }

        private static String HexConverter(System.Drawing.Color c)
        {
            return "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2");
        }

        private void CbExceptColor_CheckedChanged(object sender, EventArgs e)
        {
            Colors.ExceptionColor.Col = cbExceptColor.BackColor;
            Colors.ExceptionColor.Use = cbExceptColor.Checked;

            if (cbExceptColor.Checked)
            {
                LblExceptionValue.Text = HexConverter(cbExceptColor.BackColor);//.ToString();		
            }
            else
            {
                LblExceptionValue.Text = "";
            }
            redoColorAdjust = true;
            ApplyColorCorrections("CbExceptColor_CheckedChanged");
        }

        /// <summary>
        /// Set contrast color for text
        /// </summary>
        private void CbExceptColor_BackColorChanged(object sender, EventArgs e)
        { cbExceptColor.ForeColor = ContrastColor(cbExceptColor.BackColor); }

        /// <summary>
        /// for 'diagonal' no outline
        /// </summary>
        /// 
        private void RbEngravingPattern2_CheckedChanged(object sender, EventArgs e)
        {
            cBOnlyLeftToRight.Enabled = !rbEngravingPattern2.Checked;
            ApplyColorCorrections("RbEngravingPattern2_CheckedChanged");
        }

        /// <summary>
        /// if 'Draw outline' is unchecked, disable smoothing
        /// </summary>
        private void CbGCodeOutline_CheckedChanged(object sender, EventArgs e)
        {
            cBGCodeOutlineSmooth.Enabled = cBGCodeOutline.Checked;
            nUDGCodeOutlineSmooth.Enabled = cBGCodeOutline.Checked;
            cBGCodeOutlineShrink.Enabled = cBGCodeOutline.Checked;
            ApplyColorCorrections("CbGCodeOutline_CheckedChanged");
        }

        /// <summary>
        /// Grayscale checked
        /// </summary>
        private void TabControl2_SelectedIndexChanged(object sender, EventArgs e)
        {
            useColorMode = (tabControl2.SelectedIndex == 0);
            GbConversionWizzard.Enabled = GbColorReduction.Enabled = GbColorReplacingMode.Enabled = GbToolEnable.Enabled = useColorMode;

            if (logEnable) Logger.Trace("TabControl2_SelectedIndexChanged  ColorMode:{0}", useColorMode);

            DisableControlEvents();
            {
                if (!useColorMode)      // Grayscale
                {
                    cbGrayscale.Checked = true; cbGrayscale.Enabled = false;        // set and tight
                    cbGrayscale.BackColor = Color.Yellow;
                    Properties.Settings.Default.importImageColorMode = false;
                    GbGrayscaleProcess.Enabled = true;
                    GbGrayscaleProcess.BackColor = Color.Yellow;
                    if (RbGrayscaleVector.Checked)
                    {
                        gBgcodeSelection.BackColor = Color.Yellow;
                    }
                    else
                    {
                        gBgcodeSelection.BackColor = Color.WhiteSmoke;
                    }
                    LblMode.Text = "Grayscale mode";
                    LblMode.BackColor = Color.Yellow;
                }
                else
                {
                    cbGrayscale.Checked = false; cbGrayscale.Enabled = true;
                    cbGrayscale.BackColor = Color.Transparent;
                    Properties.Settings.Default.importImageColorMode = true;
                    GbGrayscaleProcess.Enabled = false;
                    GbGrayscaleProcess.BackColor = Color.WhiteSmoke;
                    gBgcodeSelection.BackColor = Color.Yellow;
                    LblMode.Text = "Color mode";
                    LblMode.BackColor = Color.Yellow;

                    //	if (sender == null)
                    { toolTableCount = Colors.MyPalette.Count; }
                }
                cBPreview.Checked = useColorMode;
            }
            EnableControlEvents();

            Highlight();

            if (sender != null)
            {
                ResetColorCorrectionControls(); ApplyColorCorrections("TabControl2"); lblImageSource.Text = "original";
            }
        }

        private void TabControl3_SelectedIndexChanged(object sender, EventArgs e)
        {
            RbGrayscalePattern.CheckedChanged -= RbGrayscaleVector_CheckedChanged;
            RbGrayscaleVector.CheckedChanged -= RbGrayscaleVector_CheckedChanged;
            RbPixelArt.CheckedChanged -= RbGrayscaleVector_CheckedChanged;
            if (tabControl3.SelectedIndex == 0)
            {
                RbGrayscalePattern.Checked = true;
                GbOutputSizeSet.Visible = true;
                GbOutputSizeShow.Visible = false;
            }
            else if (tabControl3.SelectedIndex == 1)
            {
                RbGrayscaleVector.Checked = true;
                GbOutputSizeSet.Visible = true;
                GbOutputSizeShow.Visible = false;
            }
            else if (tabControl3.SelectedIndex == 2)
            {
                RbPixelArt.Checked = true;
                GbOutputSizeSet.Visible = false;
                GbOutputSizeShow.Visible = true;
            }
            RbPixelArt.CheckedChanged += RbGrayscaleVector_CheckedChanged;
            RbGrayscaleVector.CheckedChanged += RbGrayscaleVector_CheckedChanged;
            RbGrayscalePattern.CheckedChanged += RbGrayscaleVector_CheckedChanged;
        }


        /* Load useCase file */
        public string LaserModeReturnValue { get; set; }
        private void BtnLoadUseCase_Click(object sender, EventArgs e)
        {
            LaserModeReturnValue = "";
            if (string.IsNullOrEmpty(lBUseCase.Text))
                return;
            string path = Datapath.Usecases + "\\" + lBUseCase.Text;
            var MyIni = new IniFile(path);
            Logger.Trace("Load use case: '{0}'", path);
            MyIni.ReadAll();    // ReadImport();

            Properties.Settings.Default.useCaseLastLoaded = lBUseCase.Text; ;
            lblLastUseCase.Text = lBUseCase.Text;

            bool laseruse = Properties.Settings.Default.importGCSpindleToggleLaser;
            float lasermode = Grbl.GetSetting(32);
            FillUseCaseFileList(Datapath.Usecases);
            FillPatternFilesList(Datapath.Examples);

            if (lasermode >= 0)
            {
                if ((lasermode > 0) && !laseruse)
                {
                    DialogResult dialogResult = MessageBox.Show("grbl laser mode ($32) is activated, \r\nbut not recommended\r\n\r\n Press 'Yes' to fix this", "Attention", MessageBoxButtons.YesNo);
                    if (dialogResult == DialogResult.Yes)
                        LaserModeReturnValue = "$32=0 (laser mode off)";
                }

                if ((lasermode < 1) && laseruse)
                {
                    DialogResult dialogResult = MessageBox.Show("grbl laser mode ($32) is not activated, \r\nbut recommended if a laser will be used\r\n\r\n Press 'Yes' to fix this", "Attention", MessageBoxButtons.YesNo);
                    if (dialogResult == DialogResult.Yes)
                        LaserModeReturnValue = "$32=1 (laser mode on)";
                }
            }
            UpdateColorPaletteList();              // show tool-files and last loaded toolProp
            GetColorPaletteSettings();             // get max toolProp from tooltable or 255 in grayscale mode
        }

        private void BtnGetPWMValues_Click(object sender, EventArgs e)
        {
            nUDSTop.Value = Properties.Settings.Default.importGCPWMZero;
            nUDSBottom.Value = Properties.Settings.Default.importGCPWMDown;
        }

        private void Highlight()
        {
            if (RbStartGrayZ.Checked)
            { RbStartGrayZ.BackColor = GbStartGrayZ.BackColor = Color.Yellow; }
            else
            { RbStartGrayZ.BackColor = GbStartGrayZ.BackColor = Color.WhiteSmoke; }

            if (RbStartGrayS.Checked)
            { RbStartGrayS.BackColor = GbStartGrayS.BackColor = Color.Yellow; }
            else
            { RbStartGrayS.BackColor = GbStartGrayS.BackColor = Color.WhiteSmoke; }

            if (RbStartGraySpecial.Checked)
            { RbStartGraySpecial.BackColor = GbStartGraySpecial.BackColor = Color.Yellow; }
            else
            { RbStartGraySpecial.BackColor = GbStartGraySpecial.BackColor = Color.WhiteSmoke; }

            if (RbEngravingLine.Checked)
            { RbEngravingLine.BackColor = GbEngravingLine.BackColor = Color.Yellow; }
            else
            { RbEngravingLine.BackColor = GbEngravingLine.BackColor = Color.WhiteSmoke; }

            if (RbEngravingPattern.Checked)
            { RbEngravingPattern.BackColor = GbEngravingPattern.BackColor = Color.Yellow; }
            else
            { RbEngravingPattern.BackColor = GbEngravingPattern.BackColor = Color.WhiteSmoke; }
        }

        private void RbGrayZ_CheckedChanged(object sender, EventArgs e)
        {
            Highlight();
        }

        private void BtnHelp_Click(object sender, EventArgs e)
        {
            string url = "https://grbl-plotter.de/index.php?";
            try
            {
                Button clickedLink = sender as Button;
                Process.Start(url + clickedLink.Tag.ToString());
            }
            catch (Exception err)
            {
                Logger.Error(err, "BtnHelp_Click ");
                MessageBox.Show("Could not open the link: " + err.Message, "Error");
            }
        }

        private void RbEngravingLine_CheckedChanged(object sender, EventArgs e)
        {
            Highlight();
        }

        private void BtnReloadPattern_Click(object sender, EventArgs e)
        {
            // dummy function, 
        }

        private void TbPixelArtDrawShapeFileDialog_Click(object sender, EventArgs e)
        {
            SetFilePath(TbPixelArtDrawShapeScript);
        }

        private void SetFilePath(TextBox tmp, string filter = "GCode (*.nc)|*.nc|All Files (*.*)|*.*")
        {
            OpenFileDialog opnDlg = new OpenFileDialog();
            string ipath = Datapath.MakeAbsolutePath(tmp.Text);
            Logger.Info("SetFilePath initiial: box:{0}   makeAbsolute:{1}", tmp.Text, ipath);
            opnDlg.InitialDirectory = ipath.Substring(0, ipath.LastIndexOf("\\"));
            opnDlg.Filter = filter;  //"GCode (*.nc)|*.nc|All Files (*.*)|*.*";
            //            MessageBox.Show(opnDlg.InitialDirectory+"\r\n"+ Application.StartupPath);
            if (opnDlg.ShowDialog(this) == DialogResult.OK)
            {
                FileInfo f = new FileInfo(opnDlg.FileName);
                string path;
                Logger.Info("SetFilePath DirectoryName:{0}   Datapath.AppDataFolder:{1}", f.DirectoryName, Datapath.AppDataFolder);
                if (f.DirectoryName == Datapath.AppDataFolder)
                    path = f.Name;  // only file name
                else if (f.DirectoryName.StartsWith(Datapath.AppDataFolder))
                    path = f.FullName.Replace(Datapath.AppDataFolder, ".");
                else
                    path = f.FullName;  // Full path
                if (path.StartsWith(@".\"))
                    path = path.Substring(2);
                tmp.Text = path;
                Logger.Info("SetFilePath changed: box:{0}   makeAbsolute:{1}", path, opnDlg.FileName);
            }
            opnDlg.Dispose();
        }

    }
}
