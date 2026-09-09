/*  GRBL-Plotter. Another GCode sender for GRBL.
    This file is part of the GRBL-Plotter application.
   
    Copyright (C) 2015-2026 Sven Hasemann contact: svenhb@web.de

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
 * 2019-06-14 add code markers: xmlMarker.figureStart
 * 2019-08-15 add logger
 * 2019-10-25 remove icon to reduce resx size, load icon on run-time
 * 2020-12-20 bug fix: missing xmlMarker.passEnd if cBNoZUp.Checked
 * 2020-12-23 bug fix: rect-pocket innerst path some times missing
 * 2021-01-07 add edge bevel / rounding
 * 2021-02-16 presets when switch between tabs
 * 2021-06-26 gcode.setup(false) disable InsertSubroutine, LineSegmentation. Tab 2,3 disable cBNoZUp
 * 2021-07-14 code clean up / code quality
 * 2021-11-23 set default for tprop
 * 2023-01-17 add try catch in ShapeToGCode_Load
 * 2023-03-04 add save/load/select shapes
 * 2023-03-14 l:1226 f:BtnApplyShape_Click check min/max before setting the value; save also avoidZUp, finalMove0, insertShape
 * 2023-06-05 allow X = 0.0, highlight CbInsertCode
 * 2023-07-31 l:156 f:BtnApply_Click fix group and figure tags
 * 2025-03-10 integrate INI settings
 * 2026-03-31 no use of tooltable anymore
*/

using GrblPlotter.UserControls;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using System.Xml;

namespace GrblPlotter
{
    public partial class GCodeFromShape : Form
    {
        private string shapegcode = "";
        public string ShapeGCode
        { get { return shapegcode; } }
        public GraphicsPath PathBackground = new GraphicsPath();
        private GraphicsPath path;

        private static readonly StringBuilder gcodeString = new StringBuilder();

        private float offsetX = 0, offsetY = 0;
        private static bool gcodeTangEnable = false;
        private Image picBevelOff = Properties.Resources.rndOff;
        private Image picBevelOn = Properties.Resources.rndOn;
        //    private ToolProperty tprop = new ToolProperty();
        //    private readonly ToolProperty torig = new ToolProperty();

        internal class AppProp
        {
            internal bool avoidZUp = false;
            internal bool finalMove0 = false;
            internal bool insertShape = false;
        }

        internal class PathProp
        {
            internal int origin = 7;	// 1 - 9
            internal int type = 1;		// 1 - 3 on, outside, inside shape
        }
        internal class ShapeProp
        {
            internal int type = 1;		// 1 - 3 rect, round-rect, circle
            internal double dimX = 10, dimY = 10, dimR = 1;
            internal bool pocket = false;
        }
        internal class ShapeFull
        {
            internal string name = "";
            internal ToolProperty tool = new ToolProperty();
            internal PathProp path = new PathProp();
            internal ShapeProp shape = new ShapeProp();
            internal AppProp app = new AppProp();
        }
        internal List<ShapeFull> Shapes = new List<ShapeFull>();

        // Trace, Debug, Info, Warn, Error, Fatal
        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();
        private static readonly CultureInfo culture = CultureInfo.InvariantCulture;

        public GCodeFromShape()
        {
            this.Icon = Properties.Resources.Icon;
            CultureInfo ci = new CultureInfo(Properties.Settings.Default.guiLanguage);
            Logger.Info("++++++ GCodeFromShape START ++++++");
            Thread.CurrentThread.CurrentCulture = ci;
            Thread.CurrentThread.CurrentUICulture = ci;
            InitializeComponent();
            UiTheme.Apply(this);   // sistem arayuz yuzu - bkz. UiTheme
        }

        private void BtnCancel_Click(object sender, EventArgs e)
        { this.Close(); }

        /* Uretim ShapeGenerator'a tasindi. Burada kalan iki is FORMUN isi:
         * tercihleri kaydetmek ve kontrolleri istek nesnesine cevirmek.          */
        public void BtnApply_Click(object sender, EventArgs e)
        {
            SaveSettings();
            shapegcode = ShapeGenerator.Create(BuildRequest());
        }

        /// <summary>
        /// Kontrollerden motorun istek nesnesini kurar. Kontrol okuma BURADA
        /// bitiyor - motora bir daha WinForms degeri gecmiyor.
        ///
        /// Alanlar decimal: NumericUpDown.Value zaten decimal ve tasinan geometri
        /// kodu her yerde (float)/(double) cast'i yapiyor. Tipi korumak o kodun
        /// tek satirini bile degistirmeden calismasini sagliyor.
        /// </summary>
        private ShapeGeneratorRequest BuildRequest()
        {
            return new ShapeGeneratorRequest
            {
                Mode = tabControl1.SelectedTab == tabPage2 ? ShapeMode.Bevel
                     : tabControl1.SelectedTab == tabPage3 ? ShapeMode.RoundZ
                     : ShapeMode.Shape,

                UseDeviceDefaults = CbDeviceDefaults.Checked,
                ToolDiameter = nUDToolDiameter.Value,
                ToolOverlap = nUDToolOverlap.Value,
                FeedXY = nUDToolFeedXY.Value,
                FeedZ = nUDToolFeedZ.Value,
                SpindleSpeed = nUDToolSpindleSpeed.Value,
                ZStep = nUDToolZStep.Value,
                ZDown = nUDImportGCZDown.Value,

                Toolpath = rBToolpath1.Checked ? ShapeToolpath.Engrave
                         : rBToolpath3.Checked ? ShapeToolpath.Inside
                         : ShapeToolpath.Outside,

                Pocket = cBToolpathPocket.Checked,
                NoZUp = cBNoZUp.Checked,
                MoveToZero = cBMoveTo00.Checked,
                Origin = GetOriginID(),

                Shape = rBShape2.Checked ? ShapeKind.RoundedRectangle
                      : rBShape3.Checked ? ShapeKind.Circle
                      : ShapeKind.Rectangle,
                SizeX = nUDShapeX.Value,
                SizeY = nUDShapeY.Value,
                CornerRadius = nUDShapeR.Value,

                BevelRadius = nUDBevelR.Value,
                BevelRound = rBBevel1.Checked,
                Corner1 = rB1.Checked,
                Corner2 = rB2.Checked,
                Corner3 = rB3.Checked,
                Corner4 = rB4.Checked,

                RoundZStep = nUDRZStep.Value,
                RoundZWidth = nUDRZWidth.Value,
                RoundZRadius = nUDRZRadius.Value,
                RoundZLeft = rBRoundZXL.Checked,
                RoundZRight = rBRoundZXR.Checked,
                RoundZTop = rBRoundZYT.Checked,
                RoundZBottom = rBRoundZYB.Checked
            };
        }

        private void ShapeToGCode_Load(object sender, EventArgs e)
        {
            Location = Properties.Settings.Default.locationShapeForm;
            Size desktopSize = System.Windows.Forms.SystemInformation.PrimaryMonitorSize;
            if ((Location.X < -20) || (Location.X > (desktopSize.Width - 100)) || (Location.Y < -20) || (Location.Y > (desktopSize.Height - 100))) { CenterToScreen(); }

            try
            {
                nUDToolDiameter.Value = Properties.Settings.Default.createShapeToolDiameter;
                nUDToolZStep.Value = Properties.Settings.Default.createShapeToolZStep;
                nUDToolFeedXY.Value = Properties.Settings.Default.createShapeToolFeedXY;
                nUDToolFeedZ.Value = Properties.Settings.Default.createShapeToolFeedZ;
                nUDToolOverlap.Value = Properties.Settings.Default.createShapeToolOverlap;
                nUDToolSpindleSpeed.Value = Properties.Settings.Default.createShapeToolSpindleSpeed;
                nUDShapeX.Value = Properties.Settings.Default.createShapeX;
                nUDShapeY.Value = Properties.Settings.Default.createShapeY;
                nUDShapeR.Value = Properties.Settings.Default.createShapeR;
                cBMoveTo00.Checked = Properties.Settings.Default.createShapeMovo00;
                cBNoZUp.Checked = Properties.Settings.Default.createShapeNoZUp;

                nUDRZRadius.Value = Properties.Settings.Default.createShapeRZRadius;
                nUDRZWidth.Value = Properties.Settings.Default.createShapeRZWidth;
                nUDRZStep.Value = Properties.Settings.Default.createShapeRZStep;

                nUDImportGCZDown.Value = Properties.Settings.Default.importGCZDown;
            }
            catch { }

            SetShapeID(Properties.Settings.Default.createShapeType);
            SetToolpathID(Properties.Settings.Default.createShapeToolPath);
            SetOriginID(Properties.Settings.Default.createShapeOrigin);

            SaveOrigToolProperties();	// needed in CBToolSet_CheckedChanged

            int toolCount = ToolList.Init(" (ShapeToGCode_Load)");   // get max index
            ToolProperty tmpTool;
            bool defaultToolFound = false;
            for (int i = 0; i < toolCount; i++)
            {
                tmpTool = ToolList.GetToolProperties(i);
                if (i == tmpTool.ToolNr)
                {
                    cBTool.Items.Add(i.ToString(culture) + ") " + tmpTool.ToolName);
                    if (i == Properties.Settings.Default.importGCToolDefNr)
                    {
                        cBTool.SelectedIndex = cBTool.Items.Count - 1;
                        defaultToolFound = true;
                    }
                }
            }
            if (!defaultToolFound)
            {
                cBTool.Items.Add("No tools found");
                cBTool.SelectedIndex = 0;
            }
            //    tprop = ToolList.GetToolProperties(1);
            CBToolSet_CheckedChanged(sender, e);

            rB1.Image = (Image)picBevelOff.Clone();
            rB2.Image = (Image)picBevelOff.Clone(); rB2.Image.RotateFlip((RotateFlipType.Rotate90FlipNone));
            rB3.Image = (Image)picBevelOff.Clone(); rB3.Image.RotateFlip((RotateFlipType.Rotate180FlipNone));
            rB4.Image = (Image)picBevelOff.Clone(); rB4.Image.RotateFlip((RotateFlipType.Rotate270FlipNone));

            LoadXML(Datapath.Data + "\\simpleshapes.xml");
            Update_ShapeSelection(-1);

            Highlight(CbInsertCode, CbInsertCode.Checked, Color.Yellow);
        }

        private void ShapeToGCode_FormClosing(object sender, FormClosingEventArgs e)
        {
            Logger.Trace("++++++ GCodeFromShape STOP ++++++");
            Properties.Settings.Default.locationShapeForm = Location;
            SaveSettings();
        }
        private void SaveSettings()
        {
            Properties.Settings.Default.createShapeToolDiameter = nUDToolDiameter.Value;
            Properties.Settings.Default.createShapeToolZStep = nUDToolZStep.Value;
            Properties.Settings.Default.createShapeToolFeedXY = nUDToolFeedXY.Value;
            Properties.Settings.Default.createShapeToolFeedZ = nUDToolFeedZ.Value;
            Properties.Settings.Default.createShapeToolOverlap = nUDToolOverlap.Value;
            Properties.Settings.Default.createShapeToolSpindleSpeed = nUDToolSpindleSpeed.Value;
            Properties.Settings.Default.createShapeX = nUDShapeX.Value;
            Properties.Settings.Default.createShapeY = nUDShapeY.Value;
            Properties.Settings.Default.createShapeR = nUDShapeR.Value;
            Properties.Settings.Default.createShapeMovo00 = cBMoveTo00.Checked;
            Properties.Settings.Default.createShapeNoZUp = cBNoZUp.Checked;

            Properties.Settings.Default.createShapeRZRadius = nUDRZRadius.Value;
            Properties.Settings.Default.createShapeRZWidth = nUDRZWidth.Value;
            Properties.Settings.Default.createShapeRZStep = nUDRZStep.Value;

            Properties.Settings.Default.createShapeType = GetShapeID();

            Properties.Settings.Default.importGCZDown = nUDImportGCZDown.Value;
            Properties.Settings.Default.createShapeToolPath = GetToolpathID();

            Properties.Settings.Default.createShapeOrigin = GetOriginID();
            Properties.Settings.Default.Save();
        }
        private int GetShapeID()
        {
            int id = 1;
            if (rBShape2.Checked) id = 2;
            else if (rBShape3.Checked) id = 3;
            return id;
        }
        private void SetShapeID(int id)
        {
            if (id == 1) { rBShape1.Checked = true; }        // rectangle
            else if (id == 2) { rBShape2.Checked = true; }
            else if (id == 3) { rBShape3.Checked = true; }
            else { rBShape1.Checked = true; }
        }
        private int GetToolpathID()
        {
            int id = 1;
            if (rBToolpath2.Checked) id = 2;
            else if (rBToolpath3.Checked) id = 3;
            return id;
        }
        private void SetToolpathID(int id)
        {
            if (id == 1) { rBToolpath1.Checked = true; }
            else if (id == 2) { rBToolpath2.Checked = true; }
            else if (id == 3) { rBToolpath3.Checked = true; }
            else { rBToolpath1.Checked = true; }
        }
        private int GetOriginID()
        {
            int id = 0;
            if (rBOrigin1.Checked) id = 1;
            else if (rBOrigin2.Checked) id = 2;
            else if (rBOrigin3.Checked) id = 3;
            else if (rBOrigin4.Checked) id = 4;
            else if (rBOrigin5.Checked) id = 5;
            else if (rBOrigin6.Checked) id = 6;
            else if (rBOrigin7.Checked) id = 7;
            else if (rBOrigin8.Checked) id = 8;
            else if (rBOrigin9.Checked) id = 9;
            return id;
        }
        private void SetOriginID(int id)
        {
            if (id == 1) { rBOrigin1.Checked = true; }
            else if (id == 2) { rBOrigin2.Checked = true; }
            else if (id == 3) { rBOrigin3.Checked = true; }
            else if (id == 4) { rBOrigin4.Checked = true; }
            else if (id == 5) { rBOrigin5.Checked = true; }
            else if (id == 6) { rBOrigin6.Checked = true; }
            else if (id == 7) { rBOrigin7.Checked = true; }
            else if (id == 8) { rBOrigin8.Checked = true; }
            else if (id == 9) { rBOrigin9.Checked = true; }
            else { rBOrigin5.Checked = true; }
        }
        private void NudShapeR_ValueChanged(object sender, EventArgs e)
        {
            if (rBShape2.Checked)
            {
                decimal min = Math.Min(nUDShapeX.Value, nUDShapeY.Value);
                if (nUDShapeR.Value > min / 2)
                    CheckSetValue(nUDShapeR, min / 2);
            }
            CreateSaveName();
            CheckInsideShape();
        }
        private void CheckInsideShape()
        {
            decimal min = Math.Min(nUDShapeX.Value, nUDShapeY.Value);
            bool nok = min < nUDToolDiameter.Value;
            Highlight(rBToolpath3, nok, Color.Fuchsia);
        }
        private void CBToolSet_CheckedChanged(object sender, EventArgs e)
        {
            bool valueFromToolTable = CbDeviceDefaults.Checked;
            label10.Enabled = nUDToolFeedXY.Enabled = !valueFromToolTable;
            label14.Enabled = nUDToolFeedZ.Enabled = !valueFromToolTable;

            /*      label1.Enabled = valueFromToolTable;
                  cBTool.Enabled = valueFromToolTable;
                  if (valueFromToolTable)                     // switch to tooltable - save current settings
                  {
                      SaveOrigToolProperties();
                      RefreshToolPropertiesFromSelectedTool();        // CBTool_SelectedIndexChanged(sender, e);
                  }
                  else
                  {
                  //    SetToolProperties(torig);               // switch back to manual tool settings
                      SetToolProperties(GetDeviceProperties(torig));
                  }
                  EnableToolPropertiesControls(!valueFromToolTable);*/
        }

        private void EnableToolPropertiesControls(bool state)
        {
            nUDToolDiameter.Enabled = state;
            nUDToolFeedXY.Enabled = state;
            nUDToolZStep.Enabled = state;
            nUDToolFeedZ.Enabled = state;
            nUDToolOverlap.Enabled = state;
            nUDToolSpindleSpeed.Enabled = state;
        }

        private void SaveOrigToolProperties()
        {
            //        FillToolProp(GetDeviceProperties(torig));
            //       Logger.Info(culture, "Save Tool dia:{0}, feedXY:{1}, finalZ:{2}, stepZ:{3}, feedZ:{4}, overlap:{5}, spindle:{6}", torig.Diameter, torig.FeedXY, torig.FinalZ, torig.StepZ, torig.FeedZ, torig.Overlap, torig.SpindleSpeed);
        }
        private void CBTool_SelectedIndexChanged(object sender, EventArgs e)
        {
            RefreshToolPropertiesFromSelectedTool();
        }
        private void RefreshToolPropertiesFromSelectedTool()
        {
            string tmp = cBTool.SelectedItem.ToString();
            if (tmp.IndexOf(")") > 0)
            {
                int tnr = int.Parse(tmp.Substring(0, tmp.IndexOf(")")), culture);
                Properties.Settings.Default.importGCToolDefNr = tnr;
                if (CbDeviceDefaults.Checked)
                {
                    //         tprop = ToolList.GetToolProperties(tnr);
                    //          SetToolProperties(GetDeviceProperties(tprop));
                }
            }
        }
        private DeviceToolProperties GetDeviceProperties(ToolProperty tprop)
        {
            DeviceSelection SelectedDevice = MyControl.SelectedDevice;
            if (SelectedDevice == DeviceSelection.Laser)
                return (tprop.Laser);
            else if (SelectedDevice == DeviceSelection.Plotter)
                return (tprop.Plotter);
            else
                return (tprop.Router);
        }
        /*    private void SetToolProperties(DeviceToolProperties tmp)
            {
           //     Logger.Info(culture, "Set Tool dia:{0}, feedXY:{1}, finalZ:{2}, stepZ:{3}, feedZ:{4}, overlap:{5}, spindle:{6}", tmp.Diameter, tmp.FeedXY, tmp.FinalZ, tmp.StepZ, tmp.FeedZ, tmp.Overlap, tmp.SpindleSpeed);
                try
                {
                    CheckSetValue(nUDToolDiameter, (decimal)tmp.Diameter);
                    CheckSetValue(nUDToolFeedXY, (decimal)tmp.FeedXY);
                    CheckSetValue(nUDImportGCZDown, (decimal)tmp.FinalZ);
                    //    CheckSetValue(nUDToolZStep, (decimal)Math.Abs(tmp.StepZ));
                    CheckSetValue(nUDToolFeedZ, (decimal)tmp.FeedZ);
                    //    CheckSetValue(nUDToolOverlap, (decimal)tmp.Overlap);
                    CheckSetValue(nUDToolSpindleSpeed, (decimal)tmp.FinalS);
                }
                catch (Exception err)
                {
                    Logger.Error(err, "CBTool_SelectedIndexChanged Set numeric Up Downs");
                }
            }*/

        private static void CheckSetValue(NumericUpDown nUDcontrol, decimal val, bool setExtreme = false)
        {
            if (setExtreme)
            {
                if (val < nUDcontrol.Minimum) { val = nUDcontrol.Minimum; }
                if (val > nUDcontrol.Maximum) { val = nUDcontrol.Maximum; }
                nUDcontrol.Value = val;
                return;
            }

            if ((val <= nUDcontrol.Maximum) && (val >= nUDcontrol.Minimum))
            { nUDcontrol.Value = val; }
            else
            {
                Logger.Error(culture, "{0} Value:{1} out of range min:{2} max:{3}", nUDcontrol.Name, val, nUDcontrol.Minimum, nUDcontrol.Maximum);
                nUDcontrol.Enabled = true;
            }
        }


        RadioButton cBold = null, cBnow = null;
        private void RB1_CheckedChanged(object sender, EventArgs e)
        {
            cBnow = ((RadioButton)sender);
            SetImage(cBnow, true);
            if (cBnow.Name == "rB1") rBOrigin1.PerformClick();
            if (cBnow.Name == "rB2") rBOrigin3.PerformClick();
            if (cBnow.Name == "rB3") rBOrigin9.PerformClick();
            if (cBnow.Name == "rB4") rBOrigin7.PerformClick();
            if (cBold != null)
            { SetImage(cBold, false); }
            cBold = cBnow;
            btnApply.Enabled = true;
        }
        private void SetImage(RadioButton tmp, bool on)
        {
            if (tmp.Name == "rB1") { tmp.Image = on ? (Image)picBevelOn.Clone() : (Image)picBevelOff.Clone(); }
            if (tmp.Name == "rB2") { tmp.Image = on ? (Image)picBevelOn.Clone() : (Image)picBevelOff.Clone(); tmp.Image.RotateFlip((RotateFlipType.Rotate90FlipNone)); }
            if (tmp.Name == "rB3") { tmp.Image = on ? (Image)picBevelOn.Clone() : (Image)picBevelOff.Clone(); tmp.Image.RotateFlip((RotateFlipType.Rotate180FlipNone)); }
            if (tmp.Name == "rB4") { tmp.Image = on ? (Image)picBevelOn.Clone() : (Image)picBevelOff.Clone(); tmp.Image.RotateFlip((RotateFlipType.Rotate270FlipNone)); }
        }

        private void TabControl1_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (tabControl1.SelectedTab == tabPage1)
            { cBNoZUp.Enabled = true; }

            if (tabControl1.SelectedTab == tabPage2)    // Bevel
            {
                cBNoZUp.Enabled = false;
                btnApply.Enabled = (rB1.Checked || rB2.Checked || rB3.Checked || rB4.Checked);
                rBToolpath2.PerformClick();             // preset 'Outside the shape'
            }
            else
                btnApply.Enabled = true;

            if (tabControl1.SelectedTab == tabPage3)    // Round off Z
            {
                cBNoZUp.Enabled = false;
                RBRoundZYT_CheckedChanged(sender, e);
            }
        }

        private void RBRoundZYT_CheckedChanged(object sender, EventArgs e)
        {
            if (rBRoundZYT.Checked) rBOrigin1.PerformClick();
            else if (rBRoundZYB.Checked) rBOrigin7.PerformClick();
            else if (rBRoundZXR.Checked) rBOrigin9.PerformClick();
            else if (rBRoundZXL.Checked) rBOrigin7.PerformClick();

        }

        private void RBBevel1_CheckedChanged(object sender, EventArgs e)
        {
            if (rBBevel1.Checked)
            {
                picBevelOff = Properties.Resources.rndOff;
                picBevelOn = Properties.Resources.rndOn;
            }
            else
            {
                picBevelOff = Properties.Resources.bevOff;
                picBevelOn = Properties.Resources.bevOn;
            }
            SetImage(rB1, rB1.Checked);
            SetImage(rB2, rB2.Checked);
            SetImage(rB3, rB3.Checked);
            SetImage(rB4, rB4.Checked);
        }



        private readonly XmlReaderSettings settings = new XmlReaderSettings()
        { DtdProcessing = DtdProcessing.Prohibit };

        private void SaveXML(string fileName)
        {
            if (File.Exists(fileName))
                File.Delete(fileName);

            XmlWriterSettings set = new XmlWriterSettings
            {
                Indent = true
            };
            XmlWriter xmlWrite = XmlWriter.Create(fileName, set);
            xmlWrite.WriteStartDocument();
            xmlWrite.WriteStartElement("simpleshapes");

            // https://www.c-sharpcorner.com/UploadFile/mahesh/understanding-and-using-graphics-paths-in-gdi/
            foreach (var shape in Shapes)
            {

                xmlWrite.WriteStartElement("simpleshape");
                xmlWrite.WriteAttributeString("name", shape.name);

                xmlWrite.WriteStartElement("tool");
                //         shape.tool.WriteAttributes(xmlWrite);
                xmlWrite.WriteEndElement();

                xmlWrite.WriteStartElement("path");
                xmlWrite.WriteAttributeString("origin", shape.path.origin.ToString().Replace(',', '.'));
                xmlWrite.WriteAttributeString("type", shape.path.type.ToString().Replace(',', '.'));
                xmlWrite.WriteEndElement();

                xmlWrite.WriteStartElement("shape");
                xmlWrite.WriteAttributeString("type", shape.shape.type.ToString().Replace(',', '.'));
                xmlWrite.WriteAttributeString("x", shape.shape.dimX.ToString().Replace(',', '.'));
                xmlWrite.WriteAttributeString("y", shape.shape.dimY.ToString().Replace(',', '.'));
                xmlWrite.WriteAttributeString("r", shape.shape.dimR.ToString().Replace(',', '.'));
                xmlWrite.WriteAttributeString("p", shape.shape.pocket.ToString());
                xmlWrite.WriteEndElement();

                xmlWrite.WriteStartElement("app");
                xmlWrite.WriteAttributeString("azup", shape.app.avoidZUp.ToString());
                xmlWrite.WriteAttributeString("finm", shape.app.finalMove0.ToString());
                xmlWrite.WriteAttributeString("insh", shape.app.insertShape.ToString());
                xmlWrite.WriteEndElement();

                xmlWrite.WriteEndElement();
            }
            xmlWrite.WriteEndElement();
            xmlWrite.Close();
            Logger.Trace("SaveXML to '{0}'", fileName);
        }


        private void LoadXML(string fileName)
        {

            if (!File.Exists(fileName))
                return;// false;

            Shapes.Clear();
            int shapeIndex = -1;
            XmlReader xmlRead = XmlReader.Create(fileName, settings);
            while (xmlRead.Read())
            {
                if (!xmlRead.IsStartElement())
                    continue;

                switch (xmlRead.Name)
                {
                    case "simpleshape":
                        Shapes.Add(new ShapeFull());
                        shapeIndex = Shapes.Count - 1;
                        if (xmlRead["name"].Length > 0) { Shapes[shapeIndex].name = xmlRead["name"]; }
                        break;
                    case "tool":
                        if (shapeIndex >= 0)
                        {
                            //           Shapes[shapeIndex].tool.ReadAttributes(xmlRead);
                        }
                        break;
                    case "path":
                        if (shapeIndex >= 0)
                        {
                            if (xmlRead["origin"].Length > 0) { Shapes[shapeIndex].path.origin = int.Parse(xmlRead["origin"], NumberFormatInfo.InvariantInfo); }
                            if (xmlRead["type"].Length > 0) { Shapes[shapeIndex].path.type = int.Parse(xmlRead["type"], NumberFormatInfo.InvariantInfo); }
                        }
                        break;
                    case "shape":
                        {
                            if (xmlRead["type"].Length > 0) { Shapes[shapeIndex].shape.type = int.Parse(xmlRead["type"], NumberFormatInfo.InvariantInfo); }
                            if (xmlRead["x"].Length > 0) { Shapes[shapeIndex].shape.dimX = double.Parse(xmlRead["x"].Replace(',', '.'), NumberFormatInfo.InvariantInfo); }
                            if (xmlRead["y"].Length > 0) { Shapes[shapeIndex].shape.dimY = double.Parse(xmlRead["y"].Replace(',', '.'), NumberFormatInfo.InvariantInfo); }
                            if (xmlRead["r"].Length > 0) { Shapes[shapeIndex].shape.dimR = double.Parse(xmlRead["r"].Replace(',', '.'), NumberFormatInfo.InvariantInfo); }
                            if (xmlRead["p"].Length > 0) { Shapes[shapeIndex].shape.pocket = (xmlRead["p"].ToLower() == "true"); }
                        }
                        break;
                    case "app":
                        {
                            if (xmlRead["azup"].Length > 0) { Shapes[shapeIndex].app.avoidZUp = (xmlRead["azup"].ToLower() == "true"); }
                            if (xmlRead["finm"].Length > 0) { Shapes[shapeIndex].app.finalMove0 = (xmlRead["finm"].ToLower() == "true"); }
                            if (xmlRead["insh"].Length > 0) { Shapes[shapeIndex].app.insertShape = (xmlRead["insh"].ToLower() == "true"); }
                        }
                        break;
                }
            }
            xmlRead.Close();

        }

        private void Update_ShapeSelection(int select)
        {
            CbShapeSelection.Items.Clear();
            if (Shapes.Count > 0)
            {
                foreach (var shape in Shapes)
                { CbShapeSelection.Items.Add(shape.name); }

                int index = 0;
                if (select >= 0)
                {
                    if (select < Shapes.Count)
                        index = select;

                    CbShapeSelection.SelectedItem = index;

                    CbShapeSelection.Text = CbShapeSelection.Items[index].ToString();
                }
            }
        }

        private void BtnAddShape_Click(object sender, EventArgs e)
        {
            Shapes.Add(new ShapeFull());
            int shapeIndex = Shapes.Count - 1;

            FillToolProp(GetDeviceProperties(Shapes[shapeIndex].tool));

            Shapes[shapeIndex].path.type = GetToolpathID();
            Shapes[shapeIndex].path.origin = GetOriginID();

            Shapes[shapeIndex].shape.dimX = (double)nUDShapeX.Value;
            Shapes[shapeIndex].shape.dimY = (double)nUDShapeY.Value;
            Shapes[shapeIndex].shape.dimR = (double)nUDShapeR.Value;
            Shapes[shapeIndex].shape.pocket = cBToolpathPocket.Checked;
            Shapes[shapeIndex].shape.type = GetShapeID();

            Shapes[shapeIndex].app.avoidZUp = cBNoZUp.Checked;
            Shapes[shapeIndex].app.finalMove0 = cBMoveTo00.Checked;
            Shapes[shapeIndex].app.insertShape = CbInsertCode.Checked;

            Shapes[shapeIndex].name = TbShapeName.Text;

            SaveXML(Datapath.Data + "\\simpleshapes.xml");
            Update_ShapeSelection(shapeIndex);
        }

        private void BtnApplyShape_Click(object sender, EventArgs e)
        {
            int index = CbShapeSelection.SelectedIndex;
            if ((index >= 0) && (index < Shapes.Count))
            {
                CbDeviceDefaults.Checked = false;

                //        SetToolProperties(GetDeviceProperties(Shapes[index].tool));
                SetToolpathID(Shapes[index].path.type);
                SetOriginID(Shapes[index].path.origin);

                SetShapeID(Shapes[index].shape.type);
                CheckSetValue(nUDShapeX, (decimal)Shapes[index].shape.dimX, true);
                CheckSetValue(nUDShapeY, (decimal)Shapes[index].shape.dimY, true);
                CheckSetValue(nUDShapeR, (decimal)Shapes[index].shape.dimR, true);
                cBToolpathPocket.Checked = Shapes[index].shape.pocket;

                cBNoZUp.Checked = Shapes[index].app.avoidZUp;
                cBMoveTo00.Checked = Shapes[index].app.finalMove0;
                CbInsertCode.Checked = Shapes[index].app.insertShape;

                TbShapeName.Text = Shapes[index].name;

                Highlight(CbInsertCode, CbInsertCode.Checked, Color.Yellow);
            }
        }

        private void BtnDeleteShape_Click(object sender, EventArgs e)
        {
            int index = CbShapeSelection.SelectedIndex;
            if ((index >= 0) && (index < Shapes.Count))
            {
                Shapes.RemoveAt(index);
            }
            else
            { CbShapeSelection.Text = "-"; }
            SaveXML(Datapath.Data + "\\simpleshapes.xml");
            Update_ShapeSelection(index);
        }

        private void FillToolProp(DeviceToolProperties tmp)
        {
            tmp.Diameter = (float)nUDToolDiameter.Value;
            tmp.FeedXY = (float)nUDToolFeedXY.Value;
            tmp.FinalZ = (float)nUDImportGCZDown.Value;
            //    tmp.StepZ = (float)nUDToolZStep.Value;
            tmp.FeedZ = (float)nUDToolFeedZ.Value;
            //    tmp.Overlap = (float)nUDToolOverlap.Value;
            tmp.FinalS = (float)nUDToolSpindleSpeed.Value;
        }

        private void CbInsertCode_CheckedChanged(object sender, EventArgs e)
        {
            Highlight(CbInsertCode, CbInsertCode.Checked, Color.Yellow);
        }

        private void NudToolDiameter_ValueChanged(object sender, EventArgs e)
        {
            CheckInsideShape();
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

        private void CreateSaveName()
        {
            string[] shapes = { "", "Rect", "RndRect", "Circle", "" };
            string name = string.Format("{0}_{1:0.0}_{2:0.0}_{3:0.0}", shapes[GetShapeID()], nUDShapeX.Value, nUDShapeY.Value, nUDShapeR.Value);
            TbShapeName.Text = name;
        }

        private void Highlight(Control ctrl, bool highlight, Color color)
        {
            if (highlight)
                ctrl.BackColor = color;
            else
                ctrl.BackColor = Color.Transparent;
        }
    }

    public partial class IniFile
    {
        internal static string sectionShapeTool = "Shape Tool";
        internal static string[,] keyValueShapeTool = {
            {"Diameter",     "createShapeToolDiameter"   },
            {"Z Step",       "createShapeToolZStep" },
            {"XY Feedrate",  "createShapeToolFeedXY"  },
            {"Z Feedrate",   "createShapeToolFeedZ"    },
            {"Overlap",      "createShapeToolOverlap"   },
            {"Spindle Speed","createShapeToolSpindleSpeed" },

            {"Z Final", "importGCZDown"  },
            {"Origin",  "createShapeOrigin"},
            {"Path",    "createShapeToolPath" },
            {"Shape",   "createShapeType"   },
            {"X Value", "createShapeX"   },
            {"Y Value", "createShapeY"   },
            {"R Value", "createShapeR"   }
        };
    }
}
