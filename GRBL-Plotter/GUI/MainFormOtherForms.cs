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
 * 2020-09-18 split file
 * 2021-01-13 add 3rd serial com
 * 2021-07-15 code clean up / code quality
 * 2022-03-06 changed from form.show(this) to .show() to be able to stay behaind main form
 * 2022-04-06 add _projector_form with monitor selection
 * 2023-01-04 add _process_form
 * 2023-01-24 line 369 check if _diyControlPad != null
 * 2023-01-27 processAutomation removed fullScreen on start (like in ProjectorToolStrip)
 * 2023-12-01 l:682 f:OnRaiseProcessEvent add new action "Probing"
 * 2024-02-07 l:698 f:OnRaiseProcessEvent add Barcode, CreatText, 2D-View
 * 2024-02-12 split file, new  MainFormProcessAutomation.cs
 * 2025-06-03 add _tablet_form
 * 2026-04-09 GUI rework for vers. 1.8.0.0
 * 2026-06-11 l:365 f:Control2ndGRBLToolStripMenuItem_Click  if (_serial_form == null)
 * 2026-08-09 add ControlATC form
*/

//using GrblPlotter.GCodeCreation.CreateFromForm;
using GrblPlotter.MachineControl;
using System;
using System.Windows.Forms;

namespace GrblPlotter
{
    public partial class MainForm : Form
    {

        /********************************************************************
         * Handle additional Forms, which can be opened via Menu strip
         * Handles just open, close, add event handler
         ********************************************************************/
        GCodeFromText _text_form = null;					// 11
        GCodeForBarcode _barcode_form = null;				// 12
        GCodeFromImage _image_form = null;					// 13
        GCodeFromShape _shape_form = null;					// 14
        GCodeFromTablet _tablet_form = null;				// 15
        GCodeForWireCutter _wireCutter_form = null;			// 16
        ControlJogPathCreator _jogPathCreator_form = null;	// 17

        ControlProbing _probing_form = null;				// 21
        ControlHeightMapForm _heightmap_form = null;		// 22

        ControlLaser _laser_form = null;					// 31
        ControlCoordSystem _coordSystem_form = null;		// 32
        ControlDiyControlPad _diyControlPad = null;			// 33
        ControlCameraForm _camera_form = null;				// 34
        ControlStreamingForm _streaming_form = null;		// 35
        ControlStreamingForm2 _streaming_form2 = null;		// 36
		
        ControlSerialForm _serial_form2 = null;
        SimpleSerialForm _serial_form3 = null;
        Control2ndGRBL _2ndGRBL_form = null;
        ControlSetupForm _setup_form = null;
        ControlProjector _projector_form = null;
        ProcessAutomation _process_form = null;
        GrblSetupForm _grbl_setup_form = null;
        ControlATC _atc_setup_form = null;

        private void UpdateIniVariables()
        {
            _text_form?.UpdateIniVariables();
            _barcode_form?.UpdateIniVariables();
            _process_form?.UpdateIniVariables();
        }

        #region MAIN-MENU GCode creation

        /********************************************************************
         * Text
         * _wireCutter_form
         ********************************************************************/
        private void WireCutterToolStripMenuItem_Click(object sender, EventArgs e)
        {
            if (_wireCutter_form == null)
            {
                _wireCutter_form = new GCodeForWireCutter();
                _wireCutter_form.FormClosed += FormClosed_WireCutter;
                _wireCutter_form.btnApply.Click += GetGCodeForWireCutter;      // assign btn-click event
                EventCollector.SetOpenForm("Fwic");
            }
            else
            {
                _wireCutter_form.Visible = false;
            }

            if (showFormInFront) _wireCutter_form.Show(this);
            else _wireCutter_form.Show();  // this);

            showFormsToolStripMenuItem.Visible = true;
            _wireCutter_form.WindowState = FormWindowState.Normal;
        }
        private void FormClosed_WireCutter(object sender, FormClosedEventArgs e)
        { _wireCutter_form = null; EventCollector.SetOpenForm("FCwic"); }

        /********************************************************************
         * Text
         * _text_form
         ********************************************************************/
        private void TextWizzardToolStripMenuItem_Click(object sender, EventArgs e)
        {
            if (uiMode != UiMode.All) { FormOpenWebText(sender, e); return; }
            if (_text_form == null)
            {
                _text_form = new GCodeFromText();
                _text_form.FormClosed += FormClosed_TextToGCode;
                _text_form.btnApply.Click += GetGCodeFromText;      // assign btn-click event
                EventCollector.SetOpenForm("Ftxt");
                _text_form.SetActiveDevice(TC_RouterPlotterLaserLastSelected);
            }
            else
            {
                _text_form.Visible = false;
            }

            if (showFormInFront) _text_form.Show(this);
            else _text_form.Show();  // this);

            showFormsToolStripMenuItem.Visible = true;
            _text_form.WindowState = FormWindowState.Normal;
        }
        private void FormClosed_TextToGCode(object sender, FormClosedEventArgs e)
        { _text_form = null; EventCollector.SetOpenForm("FCtxt"); }

        /********************************************************************
         * ImageForm
         * _image_form
         ********************************************************************/
        private void ImageToolStripMenuItem_Click(object sender, EventArgs e)
        {
            if (uiMode != UiMode.All) { FormOpenWebImage(sender, e); return; }
            if (_image_form == null)
            {
                _image_form = new GCodeFromImage();
                _image_form.FormClosed += FormClosed_ImageToGCode;
                _image_form.RaiseGuiControlEvent += OnRaiseGuiControlEvent;
                _image_form.btnGenerate.Click += GetGCodeFromImage;      // assign btn-click event in MainFormgetCodetransform.cs
                _image_form.BtnReloadPattern.Click += LoadLastGraphic;
                _image_form.CBoxPatternFiles.SelectedIndexChanged += LoadSelectedGraphicImage;
                EventCollector.SetOpenForm("Fimg");
            }
            else
            {
                _image_form.Visible = false;
            }
            if (showFormInFront) _image_form.Show(this);
            else _image_form.Show();

            showFormsToolStripMenuItem.Visible = true;
            _image_form.WindowState = FormWindowState.Normal;
        }
        private void FormClosed_ImageToGCode(object sender, FormClosedEventArgs e)
        { _image_form = null; EventCollector.SetOpenForm("FCimg"); }

        /********************************************************************
         * Shape
         * _shape_form
         ********************************************************************/
        private void CreateSimpleShapesToolStripMenuItem_Click(object sender, EventArgs e)
        {
            if (uiMode != UiMode.All) { FormOpenWebShape(sender, e); return; }
            if (_shape_form == null)
            {
                _shape_form = new GCodeFromShape();
                _shape_form.FormClosed += FormClosed_ShapeToGCode;
                _shape_form.btnApply.Click += GetGCodeFromShape;      // assign btn-click event
                EventCollector.SetOpenForm("Fsis");
            }
            else
            {
                _shape_form.Visible = false;
            }

            if (showFormInFront) _shape_form.Show(this);
            else _shape_form.Show(); // this);

            showFormsToolStripMenuItem.Visible = true;
            _shape_form.WindowState = FormWindowState.Normal;
        }
        private void FormClosed_ShapeToGCode(object sender, FormClosedEventArgs e)
        { _shape_form = null; EventCollector.SetOpenForm("FCsis"); }

        /********************************************************************
         * Direct control
         * _tablet_form
         ********************************************************************/
        private void DirectControlToolStripMenuItem_Click(object sender, EventArgs e)
        {
            if (_tablet_form == null)
            {
                _tablet_form = new GCodeFromTablet();
                _tablet_form.RaiseCmdEvent += OnRaiseTabletCmdEvent;
                _tablet_form.FormClosed += FormClosed_Tablet;
                //    _tablet_form.BtnImport.Click += GetGCodeFromTablet;      // assign btn-click event
                _tablet_form.importWholeDrawingToolStripMenuItem.Click += GetGCodeFromTablet;
                _tablet_form.BtnCreateGcode.Click += GetGCodeFromTablet;
                _tablet_form.SetActiveDevice(TC_RouterPlotterLaserLastSelected);
                EventCollector.SetOpenForm("Ftab");
            }
            else
            {
                _tablet_form.Visible = false;
            }

            if (showFormInFront) _tablet_form.Show(this);
            else _tablet_form.Show(); // this);

            showFormsToolStripMenuItem.Visible = true;
            _tablet_form.WindowState = FormWindowState.Normal;
        }
        private void FormClosed_Tablet(object sender, FormClosedEventArgs e)
        { _tablet_form = null; EventCollector.SetOpenForm("FCtab"); }
        private void OnRaiseTabletCmdEvent(object sender, CmdEventArgs e)
        {
            if (e.Command.Contains("update"))
            {
                Logger.Trace("OnRaiseTabletCmdEvent update");
                NewCodeStart(false);
                SetFctbCodeText(_tablet_form.GetCode().ToString());
                NewCodeEnd();
                fCTBCode.Refresh();
                FoldBlocks1();
                return;
            }
            else if (e.Command.Contains("setup"))
            {
                FormOpenSetupMain(sender, e);
                _setup_form?.ShowTab("setup");
            }
            else if (e.Command.Contains("tool"))
            {
                _setup_form?.UpdateToolTable();
            }
            else
            {
                string[] commands;
                commands = e.Command.Split(';');
                if (!_serial_form.SerialPortOpen)
                    return;
                foreach (string btncmd in commands)
                {
                    if (btncmd.Contains("stop"))
                    { if (!Grbl.isVersion_0) SendRealtimeCommand(133); }
                    else
                        SendCommand(btncmd.Trim());
                }
            }
        }
        private void GetGCodeFromTablet(object sender, EventArgs e)
        {
            if (!isStreaming)
            {
                string tmpCode = "(no gcode)";
                if (Graphic.GCode != null)
                {
                    tmpCode = Graphic.GCode.ToString();
                }
                InsertCodeFromForm(tmpCode, "from tablet");
                Properties.Settings.Default.counterImportText += 1;
                string source = "Iink";
                if (LoadProperties.MultipleImportFromForm)
                    source = "I" + source;
                AfterImport(source);
            }
            else
                MessageBox.Show(Localization.GetString("mainStreamingActive"), Localization.GetString("mainAttention"), MessageBoxButtons.OK, MessageBoxIcon.Stop);
        }

        /********************************************************************
         * Barcode
         * _barcode_form
         ********************************************************************/
        private void CreateBarcodeToolStripMenuItem_Click(object sender, EventArgs e)
        {
            if (uiMode != UiMode.All) { FormOpenWebBarcode(sender, e); return; }
            if (_barcode_form == null)
            {
                _barcode_form = new GCodeForBarcode();
                _barcode_form.FormClosed += FormClosed_BarcodeToGCode;
                _barcode_form.btnGenerateBarcode1D.Click += GetGCodeFromBarcode;      // assign btn-click event
                _barcode_form.btnGenerateBarcode2D.Click += GetGCodeFromBarcode;      // assign btn-click event
                EventCollector.SetOpenForm("Fbcd");
            }
            else
            {
                _barcode_form.Visible = false;
            }

            if (showFormInFront) _barcode_form.Show(this);
            else _barcode_form.Show();   // this);

            showFormsToolStripMenuItem.Visible = true;
            _barcode_form.WindowState = FormWindowState.Normal;
        }
        private void FormClosed_BarcodeToGCode(object sender, FormClosedEventArgs e)
        { _barcode_form = null; EventCollector.SetOpenForm("FCbcd"); }

        #endregion

        #region MAIN-Menu Control
        /********************************************************************
         * Streaming - Override Controls for grbl 0.9 or 1.1 - probably obsolet
         * _streaming_form, _streaming_form2
         ********************************************************************/
        private void ControlStreamingToolStripMenuItem_Click(object sender, EventArgs e)
        {
            if (Grbl.isVersion_0)
            {
                if (_streaming_form2 != null)
                    _streaming_form2.Visible = false;
                if (_streaming_form == null)
                {
                    _streaming_form = new ControlStreamingForm();
                    _streaming_form.FormClosed += FormClosed_StreamingForm;
                    _streaming_form.RaiseOverrideEvent += OnRaiseOverrideEvent;      // assign  event
                    _streaming_form.ShowValueFR(actualFR);
                    _streaming_form.ShowValueSS(actualSS);
                }
                else
                {
                    _streaming_form.Visible = false;
                }
                _streaming_form.Show(this);
                _streaming_form.WindowState = FormWindowState.Normal;

            }
            else
            {
                if (_streaming_form != null)
                    _streaming_form.Visible = false;
                if (_streaming_form2 == null)
                {
                    _streaming_form2 = new ControlStreamingForm2();
                    _streaming_form2.FormClosed += FormClosed_StreamingForm;
                    _streaming_form2.RaiseOverrideEvent += OnRaiseOverrideMessage;      // assign  event
                }
                else
                {
                    _streaming_form2.Visible = false;
                }
                _streaming_form2.Show(this);
                _streaming_form2.WindowState = FormWindowState.Normal;
            }
        }
        private void FormClosed_StreamingForm(object sender, FormClosedEventArgs e)
        { _streaming_form = null; _streaming_form2 = null; }

        /********************************************************************
         * Control 2nd grbl via 2nd COM
         * _serial_form2, _2ndGRBL_form
         ********************************************************************/
        private void Control2ndGRBLToolStripMenuItem_Click(object sender, EventArgs e)
        {
			if (_serial_form == null)
			{	Logger.Error(" Open 2nd GRBL form: 1st serial form is not available !!!"); return;}
            if (_2ndGRBL_form == null)
            {
                _2ndGRBL_form = new Control2ndGRBL(_serial_form2);
                if (_serial_form2 == null)
                {
                    _serial_form2 = new ControlSerialForm("COM Tool changer", 2);
                    _serial_form2.Show(this);
                }
                _2ndGRBL_form.Set2ndSerial(_serial_form2);
                _serial_form.Set2ndSerial(_serial_form2);
                _2ndGRBL_form.FormClosed += FormClosed_2ndGRBLForm;
                EventCollector.SetOpenForm("F2nd");
            }
            else
            {
                _2ndGRBL_form.Visible = false;
            }
            _2ndGRBL_form.Show(this);
            _2ndGRBL_form.WindowState = FormWindowState.Normal;
        }
        private void FormClosed_2ndGRBLForm(object sender, FormClosedEventArgs e)
        { _2ndGRBL_form = null; EventCollector.SetOpenForm("FC2nd"); }

        /********************************************************************
         * Control 3rd serial COM
         * _serial_form3
         ********************************************************************/
        private void Control3rdSerialCOMToolStripMenuItem_Click(object sender, EventArgs e)
        {
            if ((_serial_form3 == null) || (_serial_form3.Disposing) || (_serial_form3.IsDisposed))
            {
                _serial_form3 = new SimpleSerialForm();// "COM Tool changer", 3);
                _serial_form3.FormClosed += FormClosed_3rdSerialCOMForm;
                EventCollector.SetOpenForm("F3rd");
            }
            else
            {
                _serial_form3.Visible = false;
            }
            Logger.Info("control3rdSerialCOMToolStripMenuItem_Click {0}", _serial_form3);
            _serial_form.Set3rdSerial(_serial_form3);
            _serial_form3.Show(this);
            _serial_form3.WindowState = FormWindowState.Normal;
        }
        private void FormClosed_3rdSerialCOMForm(object sender, FormClosedEventArgs e)
        {
            _serial_form3 = null;
            _serial_form.Set3rdSerial(null);    // sign out
            Logger.Info("formClosed_3rdSerialCOMForm {0}", _serial_form3);
            EventCollector.SetOpenForm("FC3rd");
        }

        /********************************************************************
        * Camera 
        * _camera_form
        ********************************************************************/
        private void CameraToolStripMenuItem_Click(object sender, EventArgs e)
        {
            if (_camera_form == null)
            {
                _camera_form = new ControlCameraForm();
                _camera_form.FormClosed += FormClosed_CameraForm;
                _camera_form.RaiseXYEvent += OnRaiseCameraClickEvent;
                _camera_form.RaiseProcessEvent += OnRaiseCameraProcessEvent;
                _camera_form.MultiPointCompensationApplyRequested += OnRaiseCameraCompensationApply;
                _camera_form.AutoStartMachineRequested += OnRaiseCameraAutoStartMachine;
                _camera_form.RealtimeByteRequested += (s2, b) => SendRealtimeCommand(b);
                _camera_form.DesignMarksChanged += (s2, e2) => pictureBox1.Invalidate();
                _camera_form.ReadVacuumActive = () => _webrun_bridge != null && _webrun_bridge.VacuumActive;
                _camera_form.ToggleVacuumRequested += (s2, e2) =>
                {
                    if (!Grbl.isConnected) return;
                    if (_webrun_bridge != null)
                        _webrun_bridge.Handle("{\"type\":\"action\",\"name\":\"toggleVacuum\"}");
                    else
                        SendCommand("M8");
                };

                //               _camera_form.setPosMarker(grbl.posMarker);// visuGCode.GetPosMarker());
                EventCollector.SetOpenForm("Fcam");
            }
            else
            {
                _camera_form.Visible = false;
            }

            _camera_form.SetBasicMode(IsBasicMode);

            if (showFormInFront) _camera_form.Show(this);
            else _camera_form.Show();        // this);

            showFormsToolStripMenuItem.Visible = true;
            _camera_form.WindowState = FormWindowState.Normal;

            // Kamera penceresi acildiginda tabakayi sabitlemek icin vakumu (M8) ac (kapatinca kapatma)
            if (Grbl.isConnected)
            {
                if (_webrun_bridge != null)
                    _webrun_bridge.TurnVacuumOnNow();
                else
                    SendCommand("M8");
            }
        }
        private void FormClosed_CameraForm(object sender, FormClosedEventArgs e)
        { _camera_form = null; EventCollector.SetOpenForm("FCcam"); }

        private void OnRaiseCameraProcessEvent(object sender, ProcessEventArgs e)
        {
            if (e.Command == "Fiducial")
            {
                _process_form?.Feedback("Camera Automatic", e.Value, (e.Value == "finished"));
            }
        }

        private void OnRaiseCameraCompensationApply(object sender, Tuple<MultiPointRegistrationResult, double> payload)
        {
            if (payload == null || payload.Item1 == null || !payload.Item1.Success) return;
            if (fCTBCode.LinesCount <= 1) return;

            MultiPointRegistrationResult res = payload.Item1;
            double maxSegMm = payload.Item2;

            VisuGCode.MarkSelectedFigure(-1);
            TransformStart("Vision " + res.Kind.ToString());
            fCTBCode.Text = GCodeCompensationTransformer.Apply(fCTBCode.Text, res, maxSegMm);
            TransformEnd();
        }

        private void OnRaiseCameraAutoStartMachine(object sender, EventArgs e)
        {
            if (IsDisposed || !Grbl.isConnected || fCTBCode.LinesCount <= 1) return;
            BeginInvoke((Action)(() =>
            {
                if (IsDisposed || !Grbl.isConnected || fCTBCode.LinesCount <= 1) return;
                if (uiMode != UiMode.Run)
                    StartBatchRunFromPreview();
                if (_webrun_bridge != null)
                    _webrun_bridge.Handle("{\"type\":\"action\",\"name\":\"start\"}");
                else
                    StartStreaming(0, fCTBCode.LinesCount - 1);

                // Hizalama bitip kesim otomatik baslayinca kamera penceresini kapat
                if (_camera_form != null && !_camera_form.IsDisposed)
                {
                    try { _camera_form.Close(); } catch { }
                }
            }));
        }


        /********************************************************************
            * DIY control pad - take commands and Probe-results from outside
            * _diyControlPad
            ********************************************************************/
        private void DIYControlopen(object sender, EventArgs e)
        {
            if (_diyControlPad == null)
            {
                _diyControlPad = new ControlDiyControlPad();
                _diyControlPad.FormClosed += FormClosed_DIYControlForm;
                _diyControlPad.RaiseStreamEvent += OnRaiseDIYCommandEvent;
                EventCollector.SetOpenForm("Fdiy");
            }
            else
            {
                _diyControlPad.Visible = false;
            }
            _diyControlPad.Show(this);
            _diyControlPad.WindowState = FormWindowState.Normal;
            if (_heightmap_form != null)
            { _heightmap_form.DiyControlConnected = _diyControlPad.IsConnected; }
        }
        private void FormClosed_DIYControlForm(object sender, FormClosedEventArgs e)
        { _diyControlPad = null; EventCollector.SetOpenForm("FCdiy"); }

        private void OnRaiseDIYCommandEvent(object sender, CommandEventArgs e)
        {
            if (e.RealTimeCommand > 0x00)
            {
                if (!isStreaming || isStreamingPause)
                    SendRealtimeCommand(e.RealTimeCommand);
            }
            else
            {
                if ((!isStreaming || isStreamingPause) && !_serial_form.Connection.IsHeightProbing)    // only hand over DIY commands in normal mode
                    SendCommand(e.Command);
                if (e.Command.StartsWith("(PRB:Z"))
                {
                    string num = e.Command.Substring(6);
                    //     double myZ;
                    num = num.Trim(')');
                    alternateZ = null;
                    if (double.TryParse(num, out double myZ))
                    { alternateZ = myZ; }
                    else
                    {
                        _diyControlPad?.SendFeedback("Error in parsing " + num, true);
                    }
                }
            }
        }


        /********************************************************************
         * Coordinate systems
         * _coordSystem_form
         ********************************************************************/
        private void CoordSystemopen(object sender, EventArgs e)
        {
            if (uiMode != UiMode.All) { FormOpenWebCoords(sender, e); return; }
            if (_coordSystem_form == null)
            {
                _coordSystem_form = new ControlCoordSystem();
                _coordSystem_form.FormClosed += FormClosed_CoordSystemForm;
                _coordSystem_form.RaiseCmdEvent += OnRaiseCoordSystemEvent;
                EventCollector.SetOpenForm("Fcord");
            }
            else
            {
                _coordSystem_form.Visible = false;
            }

            if (showFormInFront) _coordSystem_form.Show(this);
            else _coordSystem_form.Show();       // this);

            showFormsToolStripMenuItem.Visible = true;
            _coordSystem_form.WindowState = FormWindowState.Normal;
        }
        private void FormClosed_CoordSystemForm(object sender, FormClosedEventArgs e)
        { _coordSystem_form = null; EventCollector.SetOpenForm("FCcord"); }

        private void OnRaiseCoordSystemEvent(object sender, CmdEventArgs e)
        {
            SendCommand(e.Command);
            if (uiMode == UiMode.All && _serial_form != null) _serial_form.BringToFront();
        }


        /********************************************************************
         * Laser setup
         * _laser_form
         ********************************************************************/
        private void FormOpenLaserTools(object sender, EventArgs e)
        {
            if (_laser_form == null)
            {
                _laser_form = new ControlLaser();
                _laser_form.FormClosed += FormClosed_LaserForm;
                _laser_form.RaiseCmdEvent += OnRaiseLaserEvent;
                _laser_form.BtnMaterialTest.Click += GetGCodeFromLaser;      // assign btn-click event
                _laser_form.BtnMaterialSingleTest.Click += GetGCodeFromLaser;      // assign btn-click event
                EventCollector.SetOpenForm("Flas");
            }
            else
            {
                _laser_form.Visible = false;
            }

            if (showFormInFront) _laser_form.Show(this);
            else _laser_form.Show();     // this);

            showFormsToolStripMenuItem.Visible = true;
            _laser_form.WindowState = FormWindowState.Normal;
        }
        private void FormClosed_LaserForm(object sender, FormClosedEventArgs e)
        { _laser_form = null; EventCollector.SetOpenForm("FClas"); }

        private void OnRaiseLaserEvent(object sender, CmdEventArgs e)
        {
            if (!_serial_form.Connection.RequestSend(e.Command, true))     // check if COM is still open
                UpdateControlEnables();
            Properties.Settings.Default.counterUseLaserSetup += 1;
        }

        private void GetGCodeFromLaser(object sender, EventArgs e)
        {
            if (!isStreaming)
            {
                ClearWorkspace();
                NewCodeStart(false);
                SetFctbCodeText(_laser_form.LaserGCode);
                NewCodeEnd();
                FoldBlocks1();
                foldLevelSelected = 1;
            }
            else
                MessageBox.Show(Localization.GetString("mainStreamingActive"));
        }

        /********************************************************************
         * Edge finder
         * _probing_form
         ********************************************************************/
        private void FormOpenEdgeFinder(object sender, EventArgs e)
        {
            if (_probing_form == null)
            {
                _probing_form = new ControlProbing();
                _probing_form.FormClosed += FormClosed_ProbingForm;
                _probing_form.RaiseCmdEvent += OnRaiseProbingEvent;
                _probing_form.btnGetAngleEF.Click += BtnGetAngleEF_Click;
                _probing_form.RaiseProcessEvent += OnRaiseProbingProcessEvent;
                _probing_form.RaiseXYEvent += OnRaiseCameraClickEvent;
                EventCollector.SetOpenForm("Fprb");
            }
            else
            {
                _probing_form.Visible = false;
            }

            if (showFormInFront) _probing_form.Show(this);
            else _probing_form.Show();       // this);

            showFormsToolStripMenuItem.Visible = true;
            _probing_form.WindowState = FormWindowState.Normal;
        }
        private void FormClosed_ProbingForm(object sender, FormClosedEventArgs e)
        { _probing_form = null; EventCollector.SetOpenForm("FCprb"); }

        private void BtnGetAngleEF_Click(object sender, EventArgs e)
        {
            if ((VisuGCode.xyzSize.dimx > 0) && (VisuGCode.xyzSize.dimy > 0))
            {
                TransformStart("Rotate");
                fCTBCode.Text = VisuGCode.TransformGCodeRotate(_probing_form.GetAngle, 1, new XyPoint(0, 0), false);    // use given center
                TransformEnd();
            }
        }
        private void OnRaiseProbingEvent(object sender, CmdEventArgs e)
        {
            string[] commands;
            commands = e.Command.Split(';');
            if (!_serial_form.SerialPortOpen)
                return;
            foreach (string btncmd in commands)
            {
                SendCommand(btncmd.Trim());
            }
            Properties.Settings.Default.counterUseProbing += 1;
        }

        private void OnRaiseProbingProcessEvent(object sender, ProcessEventArgs e)
        {
            if (e.Command == "Probe")
            {
                _process_form?.Feedback("Probe Automatic", e.Value, (e.Value == "finished"));
            }
        }

        /********************************************************************
         * Height map
         * _heightmap_form
         ********************************************************************/
        private void FormOpenHeightMap(object sender, EventArgs e)
        {
            if (_heightmap_form == null)
            {
                _heightmap_form = new ControlHeightMapForm();
                _heightmap_form.FormClosed += FormClosed_HeightmapForm;
                _heightmap_form.btnStartHeightScan.Click += GetGCodeScanHeightMap;      // in MainFormGetCodeTransform
                _heightmap_form.loadHeightMapToolStripMenuItem.Click += LoadHeightMap;	// in MainFormGetCodeTransform
                _heightmap_form.btnApply.Click += ApplyHeightMap;						// in MainFormGetCodeTransform
                _heightmap_form.RaiseXyzEvent += OnRaisePositionClickEvent;				// in MainForm
                _heightmap_form.btnGCode.Click += GetGCodeFromHeightMap;                // in MainFormGetCodeTransform
                EventCollector.SetOpenForm("Fmap");
            }
            else
            {
                _heightmap_form.Visible = false;
            }

            if (showFormInFront) _heightmap_form.Show(this);
            else _heightmap_form.Show(); // this);

            showFormsToolStripMenuItem.Visible = true;
            _heightmap_form.WindowState = FormWindowState.Normal;
            if (_diyControlPad != null)
            { _heightmap_form.DiyControlConnected = _diyControlPad.IsConnected; }
        }
        private void FormClosed_HeightmapForm(object sender, FormClosedEventArgs e)
        {
            _heightmap_form = null;
            VisuGCode.ClearHeightMap();
            _serial_form.Connection.StopStreaming(true);   // isNotStartup = true
            EventCollector.SetOpenForm("FCmap");
        }


        /********************************************************************
         * Setup Form
         * _setup_form
         ********************************************************************/
        private void FormOpenSetupMain(object sender, EventArgs e)
        {
            if (uiMode != UiMode.All) { FormOpenWebSettings(sender, e); return; }
            if (_setup_form == null)
            {
                _setup_form = new ControlSetupForm();
                _setup_form.FormClosed += FormClosed_SetupForm;
                _setup_form.btnApplyChangings.Click += LoadSettings;
                _setup_form.BtnApply2DViewChanges.Click += Update2DView;
                _setup_form.btnReloadFile.Click += ReStartConvertFileFromSetup;
                _setup_form.btnMoveToolXY.Click += MoveToPickup;
                _setup_form.btnGCPWMUp.Click += MoveToPickup;
                _setup_form.btnGCPWMDown.Click += MoveToPickup;
                _setup_form.btnGCPWMZero.Click += MoveToPickup;
                _setup_form.BtnSetGrblCustomString.Click += MoveToPickup;
                _setup_form.nUDImportGCPWMP93.ValueChanged += MoveToPickup;
                _setup_form.nUDImportGCPWMP94.ValueChanged += MoveToPickup;
                _setup_form.TbImportGCPWMSlider.ValueChanged += MoveToPickup;
                _setup_form.SetLastLoadedFile(lastLoadSource);
                gamePadTimer.Enabled = false;
                EventCollector.SetOpenForm("Fstp");
            }
            else
            {
                _setup_form.Visible = false;
            }

            if (showFormInFront) _setup_form.Show(this);
            else _setup_form.Show();// null);// this);

            showFormsToolStripMenuItem.Visible = true;
            _setup_form.WindowState = FormWindowState.Normal;
        }
        private void FormClosed_SetupForm(object sender, FormClosedEventArgs e)
        {
            LoadSettings(sender, e);
            _setup_form = null;
            VisuGCode.DrawMachineLimit();// ToolTable.GetToolCordinates());
            pictureBox1.Invalidate();                                   // resfresh view
            gamePadTimer.Enabled = Properties.Settings.Default.gamePadEnable;
            EventCollector.SetOpenForm("FCstp");
        }

        /********************************************************************
         * Jog Path creator
         * _setup_form
         ********************************************************************/
        private void JogCreatorToolStripMenuItem_Click(object sender, EventArgs e)
        {
            if (_jogPathCreator_form == null)
            {
                _jogPathCreator_form = new ControlJogPathCreator();
                _jogPathCreator_form.FormClosed += FormClosed_JogCreator;
                _jogPathCreator_form.btnJogStart.Click += GetGCodeJogCreator;      // assign btn-click event
                _jogPathCreator_form.btnExport.Click += GetGCodeJogCreator2;      // assign btn-click event
                _jogPathCreator_form.btnJogStop.Click += BtnJogStop_Click;      // assign btn-click event
                EventCollector.SetOpenForm("Fjog");
            }
            else
            {
                _jogPathCreator_form.Visible = false;
            }
            _jogPathCreator_form.Show(null);// this);
            _jogPathCreator_form.WindowState = FormWindowState.Normal;
        }
        private void FormClosed_JogCreator(object sender, FormClosedEventArgs e)
        { _jogPathCreator_form = null; EventCollector.SetOpenForm("FCjog"); }


        /********************************************************************
         * Projector - a form to be displayed via a projector on the workpiece
         * _projector_form
         ********************************************************************/
        private void ProjectorToolStripMenuItem_Click(object sender, EventArgs e)
        {
            if (_projector_form == null)
            {
                _projector_form = new ControlProjector();
                _projector_form.FormClosed += FormClosed_Projector;
                EventCollector.SetOpenForm("Fprj");
            }
            else
            {
                _projector_form.Visible = false;
            }

            if (Screen.AllScreens.Length > 1)
            {
                if ((int)Properties.Settings.Default.projectorMonitorIndex >= Screen.AllScreens.Length)
                    Properties.Settings.Default.projectorMonitorIndex = Screen.AllScreens.Length - 1;

                _projector_form.StartPosition = FormStartPosition.Manual;
                _projector_form.Location = Screen.AllScreens[(int)Properties.Settings.Default.projectorMonitorIndex].WorkingArea.Location;  // selectable index
                _projector_form.FormBorderStyle = FormBorderStyle.None;     // default = Sizable
                _projector_form.Show();
                _projector_form.WindowState = FormWindowState.Maximized;
            }
            else
            {
                _projector_form.Show(this);
                _projector_form.WindowState = FormWindowState.Normal;
            }
        }
        private void FormClosed_Projector(object sender, FormClosedEventArgs e)
        { _projector_form = null; EventCollector.SetOpenForm("FCprj"); }


        /********************************************************************
         * GRBL Setup
         * _grbl_setup_form
         ********************************************************************/
        private void FormOpenGrblSetup(object sender, EventArgs e)
        {
            if (uiMode != UiMode.All) { FormOpenWebGrblSettings(); return; }
            if (_grbl_setup_form == null)
            {
                _grbl_setup_form = new GrblSetupForm();
                _grbl_setup_form.FormClosed += FormClosed_GrblSetup;
                _grbl_setup_form.RaiseCmdEvent += OnRaiseCoordSystemEvent;  // line 389
                EventCollector.SetOpenForm("Fgrbl");
            }
            else
            {
                _grbl_setup_form.Visible = false;
            }
            _grbl_setup_form.Show(null);// this);
            _grbl_setup_form.WindowState = FormWindowState.Normal;
        }
        private void FormClosed_GrblSetup(object sender, FormClosedEventArgs e)
        { _grbl_setup_form = null; EventCollector.SetOpenForm("FCgrbl"); }

        /********************************************************************
        * Automatic pen changer Setup
        * _atc_setup_form
        ********************************************************************/
        private void FormOpenAutomaticToolChanger(object sender, EventArgs e)
        {
            if (_atc_setup_form == null)
            {
                _atc_setup_form = new ControlATC();
                _atc_setup_form.FormClosed += FormClosed_ATCSetup;
                _atc_setup_form.RaiseCmdEvent += OnRaiseCmdEvent;
                _atc_setup_form.RaiseGuiControlEvent += OnRaiseGuiControlEvent;
                EventCollector.SetOpenForm("Fatc");
            }
            else
            {
                _atc_setup_form.Visible = false;
            }
            _atc_setup_form.Show(null);// this);
            _atc_setup_form.WindowState = FormWindowState.Normal;
        }
        private void FormClosed_ATCSetup(object sender, FormClosedEventArgs e)
        { _atc_setup_form = null; EventCollector.SetOpenForm("FCatc"); }

        /********************************************************************
        * About Form
        ********************************************************************/
        private void AboutToolStripMenuItem_Click(object sender, EventArgs e)
        {
            Form frmAbout = new AboutForm();
            frmAbout.ShowDialog();
        }

        #region webui
        /* Faz 4 baslangici: web arayuz adalari once ayri pencerede dogrulaniyor.
         * Menu ogesi Designer yerine kodla ekleniyor - uretilmis dosyaya ve resx e
         * dokunmadan, tek satirla geri alinabilsin diye. */

        private WebUI.WebPanelForm _webui_form;
        private WebUI.WebPanelForm _websettings_form;
        private WebUI.WebPanelForm _webtext_form;
        private WebUI.TextBridge _webtext_bridge;
        private WebUI.WebPanelForm _webbarcode_form;
        private WebUI.BarcodeBridge _webbarcode_bridge;
        private WebUI.WebPanelForm _webrun_form;
        private WebUI.RunBridge _webrun_bridge;
        private WebUI.WebPanelForm _webprepare_form;
        private WebUI.PrepareBridge _webprepare_bridge;
        private WebUI.WebPanelForm _webcoords_form;
        private WebUI.CoordSystemBridge _webcoords_bridge;
        private WebUI.WebPanelForm _webimage_form;
        private WebUI.ImageBridge _webimage_bridge;
        private WebUI.WebPanelForm _webshape_form;
        private WebUI.ShapeBridge _webshape_bridge;

        private void InstallWebUiMenu()
        {
            ToolStripItemCollection menu = setupToolStripMenuItem1.Owner.Items;
            int at = menu.IndexOf(setupToolStripMenuItem1);

            ToolStripMenuItem settings = new ToolStripMenuItem("Ayarlar (yeni arayüz)");
            settings.Click += FormOpenWebSettings;
            menu.Insert(at + 1, settings);

            ToolStripMenuItem text = new ToolStripMenuItem("Metin (yeni arayüz)");
            text.Click += FormOpenWebText;
            menu.Insert(at + 2, text);

            ToolStripMenuItem barcode = new ToolStripMenuItem("Barkod (yeni arayüz)");
            barcode.Click += FormOpenWebBarcode;
            menu.Insert(at + 3, barcode);

            ToolStripMenuItem shape = new ToolStripMenuItem("Şekil (yeni arayüz)");
            shape.Click += FormOpenWebShape;
            menu.Insert(at + 4, shape);

            ToolStripMenuItem image = new ToolStripMenuItem("Görüntü (yeni arayüz)");
            image.Click += FormOpenWebImage;
            menu.Insert(at + 5, image);

            ToolStripMenuItem coords = new ToolStripMenuItem("Koordinat sistemleri (yeni arayüz)");
            coords.Click += FormOpenWebCoords;
            menu.Insert(at + 6, coords);

            ToolStripMenuItem prepare = new ToolStripMenuItem("Hazırlık paneli (yeni arayüz)");
            prepare.Click += FormOpenWebPrepare;
            menu.Insert(at + 7, prepare);

            ToolStripMenuItem run = new ToolStripMenuItem("Çalıştırma paneli (yeni arayüz)");
            run.Click += FormOpenWebRun;
            menu.Insert(at + 8, run);

            ToolStripMenuItem probe = new ToolStripMenuItem("Web arayüzü (tanı)");
            probe.Click += FormOpenWebUiProbe;
            menu.Insert(at + 9, probe);
        }

        /// <summary>
        /// Faz 4 pilotu: ayar ekraninin web surumu. Eski ControlSetupForm duruyor -
        /// ikisi ayni Properties.Settings'i yaziyor, yani yan yana kullanilabilirler
        /// ve yeni ekranin dogru davrandigi eskisine bakarak dogrulanabilir.
        /// </summary>
        private void FormOpenWebSettings(object sender, EventArgs e)
        {
            FormOpenWebSettingsTab(null);
        }

        internal void FormOpenWebMachineLimits()
        {
            FormOpenWebSettingsTab("machineLimits");
        }

        private void FormOpenWebSettingsTab(string initialTab)
        {
            string url = string.IsNullOrEmpty(initialTab)
                ? "settings/index.html"
                : ("settings/index.html?tab=" + Uri.EscapeDataString(initialTab));

            if (_websettings_form == null)
            {
                _websettings_form = new WebUI.WebPanelForm("Ayarlar", url);
                _websettings_form.FormClosed += (s, a) =>
                {
                    // Eski form da kapanista diske yaziyor; ayni davranis.
                    WebUI.SettingsBridge.Persist();
                    VisuGCode.DrawMachineLimit();
                    pictureBox1.Invalidate();
                    previewBridge?.PushState();
                    _websettings_form = null;
                };
                _websettings_form.MessageReceived += (s, json) =>
                {
                    string reply = WebUI.SettingsBridge.Handle(json);
                    if (reply != null) _websettings_form?.Post(reply);
                };
                _websettings_form.Show(this);
            }
            else
            {
                _websettings_form.Visible = true;
                _websettings_form.WindowState = FormWindowState.Normal;
                _websettings_form.BringToFront();
                if (string.Equals(initialTab, "machineLimits", StringComparison.OrdinalIgnoreCase))
                    _websettings_form.Post("{\"type\":\"selectTab\",\"tab\":\"__machineLimits__\"}");
            }
        }

        /// <summary>
        /// Faz 5.2: metin ureteci ekraninin web surumu. Eski GCodeFromText duruyor -
        /// ikisi ayni TextGenerator'i cagiriyor ve ayni ayarlari yaziyor, yani yan
        /// yana kullanilip karsilastirilabilirler.
        ///
        /// DIKKAT: uretim sonucunu MainForm'a eklemek icin eski formla AYNI isleyici
        /// kullaniliyor (GetGCodeFromText). Ekleme, sayac ve AfterImport yolu tek
        /// yerde kaliyor - iki arayuz icin iki insert mantigi olmuyor.
        /// </summary>
        private void FormOpenWebText(object sender, EventArgs e)
        {
            FormOpenWebTextWithContent(null);
        }

        internal void FormOpenWebTextWithContent(string initialText)
        {
            if (_webtext_form == null)
            {
                _webtext_bridge = new WebUI.TextBridge
                {
                    ActiveDevice = TC_RouterPlotterLaserLastSelected,
                    InitialTextOverride = initialText
                };
                _webtext_bridge.Generated += GetGCodeFromText;

                _webtext_form = new WebUI.WebPanelForm("Metin Oluştur", "text/index.html", new System.Drawing.Size(960, 610), new System.Drawing.Size(580, 440));
                _webtext_form.FormClosed += (s, a) =>
                {
                    try { Properties.Settings.Default.Save(); } catch { }
                    _webtext_bridge = null;
                    _webtext_form = null;
                };
                _webtext_form.MessageReceived += (s, json) =>
                {
                    string reply = _webtext_bridge?.Handle(json);
                    if (reply != null) _webtext_form?.Post(reply);
                };
                _webtext_form.Show(this);
            }
            else
            {
                if (_webtext_bridge != null)
                {
                    _webtext_bridge.ActiveDevice = TC_RouterPlotterLaserLastSelected;
                    if (!string.IsNullOrEmpty(initialText))
                    {
                        _webtext_bridge.InitialTextOverride = initialText;
                        string stateReply = _webtext_bridge.Handle("{\"type\":\"load\"}");
                        if (stateReply != null) _webtext_form.Post(stateReply);
                    }
                }
                _webtext_form.Visible = true;
                _webtext_form.WindowState = FormWindowState.Normal;
                _webtext_form.BringToFront();
            }
        }

        /// <summary>
        /// Faz 7: barkod ureteci ekraninin web surumu. Metin ekraniyla ayni kalip -
        /// uretim sonucu MainForm'a eski formun kullandigi AYNI isleyiciden
        /// giriyor (GetGCodeFromBarcode).
        ///
        /// Eski GCodeForBarcode duruyor: QR ortasina logo koyma yalnizca orada var,
        /// cunku gorseli koprunun oteki tarafina gecirmek ayri bir yetenek.
        /// </summary>
        private void FormOpenWebBarcode(object sender, EventArgs e)
        {
            if (_webbarcode_form == null)
            {
                _webbarcode_bridge = new WebUI.BarcodeBridge();
                _webbarcode_bridge.Generated += GetGCodeFromBarcode;

                _webbarcode_form = new WebUI.WebPanelForm("Barkod", "barcode/index.html");
                _webbarcode_form.FormClosed += (s, a) =>
                {
                    Properties.Settings.Default.Save();
                    _webbarcode_bridge = null;
                    _webbarcode_form = null;
                };
                _webbarcode_form.MessageReceived += (s, json) =>
                {
                    string reply = _webbarcode_bridge?.Handle(json);
                    if (reply != null) _webbarcode_form?.Post(reply);
                };
                _webbarcode_form.Show(this);
            }
            else
            {
                _webbarcode_form.Visible = true;
                _webbarcode_form.WindowState = FormWindowState.Normal;
            }
        }

        /// <summary>
        /// Faz 7: sekil ureteci ekraninin web surumu. Eski GCodeFromShape duruyor
        /// ve ikisi ayni ayarlari paylasiyor, yani yan yana karsilastirilabilirler.
        /// </summary>
        private void FormOpenWebShape(object sender, EventArgs e)
        {
            if (_webshape_form == null)
            {
                _webshape_bridge = new WebUI.ShapeBridge();
                _webshape_bridge.Generated += GetGCodeFromWebShape;

                _webshape_form = new WebUI.WebPanelForm("Şekil", "shape/index.html");
                _webshape_form.FormClosed += (s, a) =>
                {
                    Properties.Settings.Default.Save();
                    _webshape_bridge = null;
                    _webshape_form = null;
                };
                _webshape_form.MessageReceived += (s, json) =>
                {
                    string reply = _webshape_bridge?.Handle(json);
                    if (reply != null) _webshape_form?.Post(reply);
                };
                _webshape_form.Show(this);
            }
            else
            {
                _webshape_form.Visible = true;
                _webshape_form.WindowState = FormWindowState.Normal;
            }
        }

        /// <summary>
        /// Faz 7: goruntu ureteci ekraninin web surumu. Digerlerinden farki canli
        /// onizleme: kaydirici oynatildikca motor suzgecleri uyguluyor ve sonuc
        /// PNG olarak sayfaya donuyor.
        ///
        /// Eski GCodeFromImage duruyor - renk paleti ve arac tablosu esleme gibi
        /// ileri secenekler yalnizca orada.
        /// </summary>
        private void FormOpenWebImage(object sender, EventArgs e)
        {
            FormOpenWebImageCore(null, null, null);
        }

        internal void FormOpenWebImageWithFile(string filePath)
        {
            FormOpenWebImageCore(filePath, null, null);
        }

        internal void FormOpenWebImageWithBitmap(System.Drawing.Bitmap bmp, string displayName)
        {
            FormOpenWebImageCore(null, bmp, displayName);
        }

        private void FormOpenWebImageCore(string filePath, System.Drawing.Bitmap bmp, string displayName)
        {
            if (_webimage_form == null)
            {
                _webimage_bridge = new WebUI.ImageBridge();
                _webimage_bridge.Generated += GetGCodeFromWebImage;
                _webimage_bridge.CloseRequested += (s, a) => _webimage_form?.Close();

                if (!string.IsNullOrWhiteSpace(filePath))
                    _webimage_bridge.LoadExternalFile(filePath);
                else if (bmp != null)
                    _webimage_bridge.LoadExternalBitmap(bmp, displayName);

                _webimage_form = new WebUI.WebPanelForm("Görüntüden Çizim & Kesim Üret", "image/index.html", new System.Drawing.Size(980, 620), new System.Drawing.Size(600, 440));
                _webimage_form.FormClosed += (s, a) =>
                {
                    _webimage_bridge?.Dispose();
                    _webimage_bridge = null;
                    _webimage_form = null;
                };
                _webimage_form.MessageReceived += (s, json) =>
                {
                    string reply = _webimage_bridge?.Handle(json);
                    if (reply != null) _webimage_form?.Post(reply);
                };
                _webimage_form.Show(this);
            }
            else
            {
                if (_webimage_bridge != null)
                {
                    if (!string.IsNullOrWhiteSpace(filePath))
                        _webimage_bridge.LoadExternalFile(filePath);
                    else if (bmp != null)
                        _webimage_bridge.LoadExternalBitmap(bmp, displayName);

                    string stateReply = _webimage_bridge.Handle("{\"type\":\"load\"}");
                    if (stateReply != null) _webimage_form.Post(stateReply);
                }
                _webimage_form.Visible = true;
                _webimage_form.WindowState = FormWindowState.Normal;
                _webimage_form.BringToFront();
            }
        }

        /// <summary>
        /// Ilk MAKINE ekrani. Onceki dordu G-code uretiyordu; bu makineyi hareket
        /// ettirebiliyor, o yuzden komut yolu eski formunkiyle AYNI isleyiciden
        /// geciyor (OnRaiseCoordSystemEvent) - port erisimi tek yerde kaliyor.
        /// </summary>
        private void FormOpenWebCoords(object sender, EventArgs e)
        {
            if (_webcoords_form == null)
            {
                _webcoords_bridge = new WebUI.CoordSystemBridge();
                _webcoords_bridge.CommandReady += OnRaiseCoordSystemEvent;

                _webcoords_form = new WebUI.WebPanelForm("Koordinat sistemleri", "coords/index.html");
                _webcoords_form.FormClosed += (s, a) =>
                {
                    _webcoords_bridge = null;
                    _webcoords_form = null;
                };
                _webcoords_form.MessageReceived += (s, json) =>
                {
                    string reply = _webcoords_bridge?.Handle(json);
                    if (reply != null) _webcoords_form?.Post(reply);
                };
                _webcoords_form.Show(this);
            }
            else
            {
                _webcoords_form.Visible = true;
                _webcoords_form.WindowState = FormWindowState.Normal;
            }
        }

        /// <summary>
        /// Yon C'nin HAZIRLIK kipi - Katmanlar ve Ozellikler panelleri.
        ///
        /// SIMDILIK AYRI PENCERE. Ana pencereye yerlestirmek Designer ameliyati
        /// demek; once ekranin dogru calistigi ve dogru gorundugu dogrulanacak,
        /// sonra yerine konacak. Dort ureteC ekrani da boyle gitti.
        ///
        /// Bir ozellik degisince dosya yeniden okunmali - bunlar ice aktarma
        /// ayarlari, yani zaten uretilmis G-code'u degistirmiyorlar. Kopru
        /// ReimportNeeded ile bildiriyor, eski formlarin kullandigi AYNI isleyici
        /// (ReStartConvertFileFromSetup) isi yapiyor - ayar ekrani da bunu kullaniyor.
        /// </summary>
        private void FormOpenWebPrepare(object sender, EventArgs e)
        {
            if (_webprepare_form == null)
            {
                _webprepare_bridge = new WebUI.PrepareBridge();
                _webprepare_bridge.ReimportNeeded += ReStartConvertFileFromSetup;

                _webprepare_form = new WebUI.WebPanelForm("Hazırlık", "prepare/index.html");
                _webprepare_form.FormClosed += (s, a) =>
                {
                    Properties.Settings.Default.Save();
                    _webprepare_bridge = null;
                    _webprepare_form = null;
                };
                _webprepare_form.MessageReceived += (s, json) =>
                {
                    string reply = _webprepare_bridge?.Handle(json);
                    if (reply != null) _webprepare_form?.Post(reply);
                };
                _webprepare_form.Show(this);
            }
            else
            {
                _webprepare_form.Visible = true;
                _webprepare_form.WindowState = FormWindowState.Normal;
            }
        }

        /// <summary>
        /// CALISTIRMA paneli. Onceki web panellerinden bir yapisal farki var:
        /// veri sayfaya KENDILIGINDEN gidiyor. Konum raporu saniyede bes kez
        /// geliyor ve gosterge onlarla tazeleniyor - sayfa sormuyor.
        ///
        /// Bag su sirayla kuruluyor: kopru StateChanged'i yayinliyor, MainForm
        /// onu panele bagliyor, ve OnRaisePosEvent her raporda PushState()
        /// cagiriyor. Kopru paneli TANIMIYOR; boylece test edilebilir kaliyor.
        ///
        /// Akis eylemleri (baslat/duraklat/durdur/denetle) eski akis kontrolunun
        /// kullandigi AYNI GuiControl yolundan gidiyor - baslatma mantigi tek
        /// yerde. Jog burada YOK: gecikme olculdu ve engel degil, ama birakma
        /// olayinin kacmasi bir gozcu tasarimi gerektiriyor (CLAUDE.md).
        /// </summary>
        /// <summary>
        /// Calistirma koprusunu kurar - TEK bir tane.
        ///
        /// NEDEN PAYLASILIYOR: koprüyü hem gomulu yuva hem bagimsiz pencere
        /// kullaniyor. Ikisine ayri kopru vermek konum itmesini bolerdi
        /// (OnRaisePosEvent tek bir _webrun_bridge biliyor), ve akis bilgisini
        /// besleyen FeedWebRunFlow da tek koprüyü tanıyor - ikincisi sessizce
        /// bos kalirdi.
        ///
        /// KOPRU HIC YOK EDILMIYOR: pencere kapaninca eskiden null'lanıyordu,
        /// ama simdi yuva da ona bagli. Durum itmesi panellere null-guvenli
        /// gidiyor, yani yasayan bir kopru maliyetsiz.
        /// </summary>
        private void EnsureRunBridge()
        {
            if (_webrun_bridge != null) return;

            _webrun_bridge = new WebUI.RunBridge();
            _webrun_bridge.GuiAction += OnRaiseWebRunGuiAction;
            _webrun_bridge.CommandReady += OnRaiseWebRunCommand;
            _webrun_bridge.RealtimeCommand += OnRaiseCmdEvent;
            _webrun_bridge.CustomButton += OnRaiseWebRunCustomButton;

            /* Durum IKI hedefe birden gidiyor; hangisinin acik oldugunu kopru
             * bilmiyor ve bilmemeli. */
            _webrun_bridge.StateChanged += (s, payload) =>
            {
                PostToRunDocks(payload);
            };
        }

        private void FormOpenWebRun(object sender, EventArgs e)
        {
            if (_webrun_form == null)
            {
                EnsureRunBridge();

                _webrun_form = new WebUI.WebPanelForm("Çalıştırma", "run/index.html");
                _webrun_form.FormClosed += (s, a) => _webrun_form = null;
                _webrun_form.MessageReceived += (s, json) =>
                {
                    string reply = _webrun_bridge?.Handle(json);
                    if (reply != null) _webrun_form?.Post(reply);
                };
                _webrun_form.Show(this);
            }
            else
            {
                _webrun_form.Visible = true;
                _webrun_form.WindowState = FormWindowState.Normal;
            }
        }

        /// <summary>
        /// Calistirma panelinin komutu. OnRaiseCoordSystemEvent'ten AYRI olmasinin
        /// tek sebebi: o isleyici seri penceresini one getiriyor. Koordinat
        /// ekraninda dogru - cevabi gormek istiyorsun. Burada degil: kullanici
        /// zaten calistirma panelini izliyor ve her sifirlamada pencere zipliyor.
        /// </summary>
        private void OnRaiseWebRunCommand(object sender, CmdEventArgs e)
        {
            SendCommand(e.Command);
        }

        /// <summary>
        /// Akis eylemi: eski akis kontrolunun kullandigi AYNI yola giriyor, ve
        /// hemen ardindan koprunun akis durumu tazeleniyor.
        ///
        /// NEDEN TAZELEME: olay ES ZAMANLI, yani donduğunde is ya baslamistir ya
        /// baslamamistir. Tazelemezsek kopru cevabi ESKI durumla kurar ve sayfa
        /// "baslatildi" der ama panel "beklemede" gosterir - birbiriyle celisen
        /// iki cumle.
        /// </summary>
        /// <summary>
        /// Ozel makro dugmesi: NATIVE YOLUN AYNISI. Sayfa yalnizca indeks
        /// gonderiyor, komutu (ve #GMIX gibi degisken yerine koymalari)
        /// BtnCustomButtonProcess cozuyor - yani makro mantiginin ikinci bir
        /// kopyasi yok.
        ///
        /// "right: false": sag tik dugme duzenleme kutusunu aciyor ve bu bir
        /// AYAR islemi; calistirma panelinden makro duzenlemek istemiyoruz.
        /// </summary>
        private void OnRaiseWebRunCustomButton(object sender, int index)
        {
            if (CustomButtonBlocked("web:" + index)) return;
            BtnCustomButtonProcess(index, false, "");
        }

        private void OnRaiseWebRunGuiAction(object sender, UserControls.UserControlGuiControlEventArgs e)
        {
            OnRaiseGuiControlEvent(sender, e);
            FeedWebRunFlow();
        }

        private void FormOpenWebUiProbe(object sender, EventArgs e)
        {
            if (_webui_form == null)
            {
                _webui_form = new WebUI.WebPanelForm("Web arayüzü — tanı", "probe/index.html");
                _webui_form.FormClosed += (s, a) => _webui_form = null;
                _webui_form.MessageReceived += (s, json) =>
                {
                    Logger.Info("WebUI mesaji: {0}", json);
                    _webui_form.Post("{\"ok\":true,\"echo\":" + json + "}");
                };
                _webui_form.Show(this);
            }
            else { _webui_form.Visible = true; _webui_form.WindowState = FormWindowState.Normal; }
        }
        #endregion
        #endregion
    }
}
