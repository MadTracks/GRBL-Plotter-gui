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
 * 2020-09-13 split file
 * 2020-12-03 Bug fix invoke required in line 59
 * 2020-12-16 line 183 remove lock
 * 2020-12-23 adjust notifier handling: only notify if estimated process time > notifier intervall
 * 2021-03-05 line 118 error handling
 * 2021-07-02 code clean up / code quality
 * 2021-09-03 BtnStreamStart_Click switch from click to mouseUp event
 * 2021-11-23 line 121, 403, 406 add try/catch
 * 2021-11-30 check lineIsInRange(fCTBCodeClickedLineNow)
 * 2021-12-10 line 122 check if (e.CodeLineSent >= fCTBCode.LinesCount); line 340 = fCTBCode.LinesCount - 1;
 * 2022-01-05 bug fix GrblStreaming.pause: show tool change message
 * 2022-04-06 line 485 also PathId
 * 2022-06-28 line 132 don't update marker on line-nr if e.Status == GrblStreaming.setting
 * 2022-11-03 line 245 check InvoeRequired
 * 2023-01-04 add _process_form.Feedback
 * 2023-01-06 line 579 error handling - check if line is in range
 * 2023-01-29 line 182 ProcessedPathLine(actualCodeLine);//.CodeLineConfirmed);
 *            line 153 removed line selection (to hoghlight line)
 * 2023-03-09 simplify NULL check
 * 2023-03-30 l:360 f:OnRaiseStreamEvent GrblStreaming.pause: add message also on TxM06
 * 2023-03-31 l:504 f:StartStreaming SetEditMode(false)
 * 2023-04-07 l:368 f:OnRaiseStreamEvent check for "tool" in different languages (de, fr, it) 
 * 2023-04-10 l:368 f:OnRaiseStreamEvent check LineIsInRange(tmpLine) first
 * 2026-04-09 GUI rework for vers. 1.8.0.0
 * 2026-05-15 l:617 f:StartStreaming don't set lastrecentfile to lastProcessed.nc
 * 2026-06-06 clean-up after implementing ucStreaming
 * 2026-06-11 l:498 f:StartStreaming if (_serial_form == null)
*/

using GrblPlotter.GUI;
using GrblPlotter.Helper;
using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Windows.Forms;

namespace GrblPlotter
{
    public partial class MainForm : Form
    {
        #region Streaming

        TimeSpan elapsed;               //elapsed time 
        DateTime timeInit;              //time start 

        private uint delayedSend = 0;
        private uint delayedStatusStripClear0 = 0;
        private uint delayedStatusStripClear1 = 0;
        private uint delayedStatusStripClear2 = 0;
        private uint delayedMessageFormClose = 0;

        private bool isStreaming = false;
        private bool isStreamingPause = false;
        private bool isStreamingCheck = false;

        private bool isStreamingOk = true;
        private string lblInfoOkString = "Send G-Code";

        /***** thread save update *****/
        private void UpdateProgressBar(int codeProgress, int buffProgress)
        {
            try
            {
                int cPrgs = codeProgress;
                if (cPrgs < 0) cPrgs = 0; //if (cPrgs > pbFile.Maximum) cPrgs = pbFile.Maximum;
                int bPrgs = buffProgress;
                if (bPrgs < 0) bPrgs = 0; //if (bPrgs > pbBuffer.Maximum) bPrgs = pbBuffer.Maximum;

                ucStreaming.SetProgressFile(cPrgs); ;
                ucStreaming.SetProgressBuffer(bPrgs); ;

                string txt = string.Format("Progress {0}%", codeProgress);
                ucStreaming.SetTextProgress(txt);
            }
            catch (Exception err) { Logger.Error(err, "UpdateProgressBar "); }
        }

        private static string GetTimeStampString()
        { return DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"); }

        /***** Receive streaming status from serial COM *****/
        private bool notifierUpdateFlag = false;
        private bool notifierUpdateMarkerFinish = false;
        private bool loggerUpdateMarker = false;
        private int lastErrorLine = 0;
        /// <summary>
        /// Web calistirma panelinin akis bilgisini besler.
        ///
        /// NEDEN FORMDAN: yuzde akis olayindan, toplam satir duzenleyiciden,
        /// gecen sure formun sayacindan geliyor. Kopru bunlari kendisi
        /// hesaplayamaz ve hesaplamaya kalkarsa ikinci bir dogruluk kaynagi olur.
        ///
        /// PushState BURADA CAGRILMIYOR: konum raporu zaten saniyede bes kez
        /// (OnRaisePosEvent) itiyor ve akis olayi da o sikliktan hizli gelebiliyor.
        /// Iki yerden itmek sayfaya gereksiz mesaj yagdirirdi; degerleri burada
        /// birakip itmeyi tek yere birakiyoruz.
        /// </summary>
        private void FeedWebRunFlow(StreamEventArgs e)
        {
            if (_webrun_bridge == null) return;

            FeedWebRunFlow();
            _webrun_bridge.ProgressPercent = e.CodeProgress;
            _webrun_bridge.LineSent = e.CodeLineSent;
            _webrun_bridge.Elapsed = elapsed;
        }

        /// <summary>
        /// Akis DISINDA da gecerli olan alanlar: akiyor mu, duraklatildi mi, kac
        /// satir kod var.
        ///
        /// NEDEN AYRI: ilk yazista bunlarin hepsi akis olayindan besleniyordu,
        /// yani akis BASLAMADAN once LineTotal sifirdi - panel kod yuklu olsa
        /// bile "-" gosteriyordu, ve "kod var mi" kontrolu de yapilamiyordu.
        /// Kod yuklendiginde ve her akis eyleminden sonra cagriliyor.
        /// </summary>
        internal void FeedWebRunFlow()
        {
            if (_webrun_bridge == null) return;

            _webrun_bridge.Streaming = isStreaming;
            _webrun_bridge.Paused = isStreamingPause;
            _webrun_bridge.LineTotal = fCTBCode.LinesCount;

            if (!isStreaming)
            {
                /* Akis bitti ya da hic baslamadi: ilerleme sayilarini birakmak
                 * "beklemede" yazarken %47 gostermek olurdu. */
                _webrun_bridge.ProgressPercent = 0;
                _webrun_bridge.LineSent = 0;
                _webrun_bridge.Elapsed = TimeSpan.Zero;
            }
        }
        private void OnRaiseStreamEvent(object sender, StreamEventArgs e)
        {
            if (IsDisposed || Disposing) return;
            if (InvokeRequired)
            {
                try { BeginInvoke(new EventHandler<StreamEventArgs>(OnRaiseStreamEvent), sender, e); } catch { }
                return;
            }
            // only notify if estimated process-time > notifier intervall
            bool notifierEnable = ((double)Properties.Settings.Default.notifierMessageProgressInterval < VisuGCode.gcodeExecutionSeconds / 60);
            if (isStreaming)
            {
                UpdateProgressBar(e.CodeProgress, e.BuffProgress);
                FeedWebRunFlow(e);
                _webrun_bridge?.PushState();

                if ((e.CodeProgress % 5) == 0)
                {
                    if (loggerUpdateMarker)
                    {
                        loggerUpdateMarker = false;
                        Logger.Info("●●● OnRaiseStreamEvent Progress:{0,3}%  Duration:{1}  Line:{2,5}   Status:{3,6}   WCO.X:{4:0000.000}  Y:{5:0000.000}  Z:{6:0000.000}  A:{6:0000.000}  B:{6:0000.000}  C:{6:0000.000}", e.CodeProgress, elapsed.ToString(@"hh\:mm\:ss"), e.CodeLineSent, e.Status, Grbl.posWork.X, Grbl.posWork.Y, Grbl.posWork.Z, Grbl.posWork.A, Grbl.posWork.B, Grbl.posWork.C);
                    }
                }
                else { loggerUpdateMarker = true; }

                if (notifierEnable && Properties.Settings.Default.notifierMessageProgressEnable)
                {
                    if ((elapsed.Seconds % (int)(60 * Properties.Settings.Default.notifierMessageProgressInterval)) == 5) // offset 5 sec. to get message at start
                    {
                        if (notifierUpdateFlag)
                        {
                            notifierUpdateFlag = false;
                            string etime = string.Format("{0:00}:{1:00} hrs", elapsed.Hours, elapsed.Minutes);
                            string msg = string.Format("{0}Duration   : {1} \r\nCode line  : {2,6}\r\nProcessed: {3,4:0.0} %\r\nGrbl Buffer: {4,3:0} %\r\nTime stamp: {5}", "", etime, e.CodeLineSent, e.CodeProgress, e.BuffProgress, GetTimeStampString());//Properties.ListSettings.Default.notifierMessageProgress
                            if (Properties.Settings.Default.notifierMessageProgressTitle)
                                Notifier.SendMessage(msg, string.Format("{0,4:0.0} %", e.CodeProgress));
                            else
                                Notifier.SendMessage(msg);
                        }
                    }
                    else
                        notifierUpdateFlag = true;
                }
            }

            int actualCodeLine = e.CodeLineSent;
            if (e.Status != GrblStreaming.setting)      // if setting, e.CodeLineSent contains $$-nr, not line-nr.
            {
                if (actualCodeLine < 0) actualCodeLine = 0;
                if (e.CodeLineSent >= fCTBCode.LinesCount)
                    actualCodeLine = fCTBCode.LinesCount - 1;

                if (logStreaming)
                    Logger.Trace("### OnRaiseStreamEvent  {0}  line sent:{1} confirmed:{2}  buffer:{3}", e.Status.ToString(), e.CodeLineSent, e.CodeLineConfirmed, e.BuffProgress);

                fCTBCodeClickedLineNow = actualCodeLine - 1;
                if (fCTBCodeClickedLineNow < 0) fCTBCodeClickedLineNow = 0;

                FctbSetBookmark();          // set Bookmark and marker in 2D-View

                VisuGCode.SetPosMarkerLine(fCTBCodeClickedLineNow, false);
            }

            _diyControlPad?.SendFeedback("[" + e.Status.ToString() + "]");

            VisuGCode.ProcessedPath.ProcessedPathLine(actualCodeLine);//.CodeLineConfirmed);		// in GCodeSimulate.cs

            //    if (logStreaming)
            //        Logger.Trace("### OnRaiseStreamEvent  {0}  line {1} ", e.Status.ToString(), e.CodeLineSent);

            switch (e.Status)
            {
                case GrblStreaming.ok:
                    if (!isStreamingCheck)
                    {
                        if (Grbl.lastErrorNr <= 0)
                        {
                            SetInfoLabel(lblInfoOkString + "(" + (e.CodeLineSent + 1).ToString() + ")", Color.Lime);
                            //     ucStreaming.SetStatusStreamStart(true, false, false);
                        }
                    }
                    lastErrorLine = 0;
                    break;

                case GrblStreaming.waitidle:
                    ucStreaming.SetStatusStreamStart(true, true, false);
                    SetInfoLabel(Localization.GetString("mainInfoWaitIdle") + e.CodeLineSent.ToString() + ")", Color.Yellow);
                    break;

                case GrblStreaming.pause:
                    SetInfoLabel(Localization.GetString("mainInfoPause") + e.CodeLineSent.ToString() + ")", Color.Yellow);
                    ucStreaming.SetStatusStreamStart(true, false, true);
                    isStreamingPause = true;
                    MainTimer.Stop();
                    MainTimer.Start();
                    timerUpdateControls = true; timerUpdateControlSource = "grblStreaming.pause";//updateControls(true);

                    SaveStreamingStatus(e.CodeLineSent, "Pause", "");

                    if (Properties.Settings.Default.flowControlEnable) // send extra Pause-Code in MainTimer_Tick from Properties.ListSettings.Default.flowControlText
                        delayedSend = 2;

                    if (logStreaming)
                    {
                        if (LineIsInRange(fCTBCodeClickedLineNow))
                            Logger.Trace("OnRaiseStreamEvent - pause: {0}  in line:{1}", fCTBCode.Lines[fCTBCodeClickedLineNow], fCTBCodeClickedLineNow);
                        else
                            Logger.Trace("OnRaiseStreamEvent - fCTBCodeClickedLineNow is out of range:{0}  count:{1}", fCTBCodeClickedLineNow, fCTBCode.Lines.Count);
                    }

                    /***** Show tool exchange message box *****/
                    for (int tmpLine = (fCTBCodeClickedLineNow - 4); tmpLine <= (fCTBCodeClickedLineNow + 2); tmpLine++)
                    {   // find correct line - GRBL-Plotter generated = "M0 (Tool:46  GroupColor:Black (46) = 000000)"
                        // other tool generated: "( Tool #6 "Bohrer 0.8mm" / Diameter 0.8 mm )"

                        if (LineIsInRange(tmpLine))
                        {
                            if (fCTBCode.Lines[tmpLine].Contains("++++"))
                                continue;
                            string toTest = fCTBCode.Lines[tmpLine].ToLower();
                            bool containsTool = toTest.Contains("tool") || toTest.Contains("werkzeug") || toTest.Contains("outil") || toTest.Contains("utensil") || toTest.Contains("erram") || toTest.Contains("具");
                            if ((!fCTBCode.Lines[tmpLine].Contains("(<")) && containsTool)
                            {
                                signalShowToolExchangeMessage = true;
                                signalShowToolExchangeLine = tmpLine;
                                if (logStreaming) { Logger.Trace("OnRaiseStreamEvent trigger ToolExchangeMessage"); }
                                break;
                            }
                        }
                    }

                    if (notifierEnable) Notifier.SendMessage("grbl Pause", "Pause");
                    break;

                case GrblStreaming.toolchange:
                    timerUpdateControls = true; timerUpdateControlSource = "grblStreaming.toolchange";// updateControls();
                    ucStreaming.SetStatusStreamStart(true, false, false);
                    SetInfoLabel(Localization.GetString("mainInfoToolChange"), Color.Yellow);
                    break;

                case GrblStreaming.lasermode:
                    ShowLaserMode();
                    break;

                case GrblStreaming.setting:
                    UpdateGrblSettings(e.CodeLineSent);
                    _webgrbl_bridge?.PushState();
                    if (_serial_form.FlagGrblSettingClick == true)
                    {
                        _serial_form.FlagGrblSettingClick = false;
                        if (uiMode == UiMode.All) FormOpenGrblSetup(sender, e);
                        else FormOpenWebGrblSettings();
                    }
                    break;

                case GrblStreaming.reset:
                    Logger.Info("### OnRaiseStreamEvent - GrblStreaming.reset  '{0}'", Grbl.lastMessage);
                    ResetDetected = true;
                    lastErrorLine = 0;
                    ShowGrblLastMessage();
                    SaveStreamingStatus(e.CodeLineSent, "Reset", "");
                    StopStreaming(false);
                    if (e.CodeProgress < 0)
                    { SetInfoLabel(_serial_form.lastError, Color.Fuchsia); }
                    else
                    { SetInfoLabel("Vers. " + _serial_form.Connection.GrblVers, Color.Lime); }

                    timerUpdateControls = true; timerUpdateControlSource = "grblStreaming.reset";//updateControls();
                    _coordSystem_form?.ShowValues();

                    ControlPowerSaving.EnableStandby();
                    VisuGCode.ProcessedPath.ProcessedPathClear();
                    //        SetGRBLBuffer();

                    _process_form?.Feedback("G-Code Stream", "reset", false);

                    break;

                case GrblStreaming.error:
                    string tmpMessage = Grbl.lastMessage;
                    Logger.Info("streaming error at line:{0}  last:{1}   message:{2}", e.CodeLineConfirmed, lastErrorLine, tmpMessage);
                    EventCollector.SetStreaming("Serr" + Grbl.lastErrorNr.ToString());
                    StatusStripSet(0, Grbl.lastMessage, Color.Fuchsia);

                    if (tmpMessage.StartsWith("Lost connection"))
                    {
                        isStreaming = false;
                        UpdateControlEnables();
                        _webrun_bridge?.NotifyConnectionLost();
                    }

                    if (lastErrorLine != e.CodeLineConfirmed)
                    {
                        SaveStreamingStatus(e.CodeLineSent, "Streaming error", tmpMessage);

                        int errorLine = e.CodeLineConfirmed - 1;
                        if (isStreamingCheck)
                            errorLine = e.CodeLineConfirmed - 2;
                        ErrorLines.Add(errorLine);
                        MarkErrorLine(errorLine);

                        /* Ayni bilgi web Calistirma paneline de gidiyor: orada
                         * kod duzenleyici gizli, yani yukaridaki isaret
                         * gorunmuyor. */
                        if (_webrun_bridge != null)
                        {
                            _webrun_bridge.ErrorMessage = tmpMessage;
                            _webrun_bridge.ErrorLine = errorLine;
                        }

                        SetInfoLabel(Localization.GetString("mainInfoErrorLine") + errorLine.ToString(), Color.Fuchsia);
                        try
                        {
                            if (LineIsInRange(actualCodeLine - 1))
                            {    //fCTBCode.BookmarkLine(actualCodeLine - 1);
                                if (this.fCTBCode.InvokeRequired)
                                { this.fCTBCode.BeginInvoke((MethodInvoker)delegate () { this.fCTBCode.BookmarkLine(actualCodeLine - 1); }); }
                                else
                                { this.fCTBCode.BookmarkLine(actualCodeLine - 1); }
                            }

                            if (this.fCTBCode.InvokeRequired)
                            { this.fCTBCode.BeginInvoke((MethodInvoker)delegate () { this.fCTBCode.DoSelectionVisible(); }); }
                            else
                            { this.fCTBCode.DoSelectionVisible(); }
                        }
                        catch (Exception er)
                        {
                            Logger.Error(er, "OnRaiseStreamEvent fCTBCode GrblStreaming.error ");
                            EventCollector.SetStreaming("Sfctb2");
                        }

                    }
                    lastErrorLine = e.CodeLineConfirmed;

                    if (notifierEnable) Notifier.SendMessage(string.Format("Streaming error at line {0}\r\nTime stamp: {1}", e.CodeLineConfirmed, GetTimeStampString()), "Error");

                    if (Grbl.lastErrorNr == 9)  // G-code locked out during alarm or jog state -> stop streaming
                    { StopStreaming(false); }

                    _process_form?.Feedback("G-Code Stream", "error", false);

                    break;

                case GrblStreaming.finish:
                    Logger.Info("streaming finished ok {0}", isStreamingOk);
                    EventCollector.SetStreaming("Sfin");
                    if (isStreamingOk)
                    {
                        if (isStreamingCheck)
                        {
                            SetInfoLabel(Localization.GetString("mainInfoFinishCheck"), Color.Lime);    // "Finish checking G-Code"; }
                        }
                        else
                        {
                            SetInfoLabel(Localization.GetString("mainInfoFinishSend"), Color.Lime);    // "Finish sending G-Code"; }
                        }
                        StatusStripSet(1, string.Format("{0} {1}: {2}", DateTime.Now.ToString("HH:mm:ss"), Localization.GetString("statusStripeStreamingFinish"), elapsed.ToString(@"hh\:mm\:ss")), Color.Lime);    // Streaming FINISHED after
                        StatusStripColor(0, Color.White);

                        MainTimer.Stop();
                        MainTimer.Start();
                        timerUpdateControls = true; timerUpdateControlSource = "grblStreaming.finish";//updateControls();
                        SaveStreamingStatus(0, "", "");
                        showPicBoxBgImage = false;                     // don't show background image anymore
                        pictureBox1.BackgroundImage = null;
                        bool wasCheckOnly = isStreamingCheck;
                        ResetStreaming();
                        if (!wasCheckOnly)
                            _webrun_bridge?.NotifyCopyFinishedCleanly();

                        if (notifierEnable && !notifierUpdateMarkerFinish)    // just notify once
                        {
                            notifierUpdateMarkerFinish = true;
                            string msg = string.Format("{0}\r\nDuration  : {1} (hh:mm:ss)\r\nCode line : {2}\r\nTime stamp: {3}", Properties.Settings.Default.notifierMessageFinish, elapsed.ToString(@"hh\:mm\:ss"), fCTBCode.LinesCount, GetTimeStampString());
                            if (Properties.Settings.Default.notifierMessageProgressTitle)
                                Notifier.SendMessage(msg, "100 %");
                            else
                                Notifier.SendMessage(msg);
                        }
                        _process_form?.Feedback("G-Code Stream", elapsed.ToString(@"hh\:mm\:ss"), true);
                    }
                    else
                    {
                        ResetStreaming();
                        if (_webrun_bridge != null)
                        {
                            _webrun_bridge.Streaming = false;
                            _webrun_bridge.Paused = false;
                            if (_webrun_bridge.Phase == "running") _webrun_bridge.Phase = "prepare";
                            _webrun_bridge.PushState();
                        }
                    }
                    break;

                case GrblStreaming.stop:
                    SaveStreamingStatus(e.CodeLineSent, "Stop", "");
                    timerUpdateControls = true; timerUpdateControlSource = "grblStreaming.stop";// updateControls();
                    SetInfoLabel(Localization.GetString("mainInfoStopStream") + e.CodeLineSent.ToString() + ")", Color.Fuchsia);
                    if (Properties.Settings.Default.flowControlEnable) // send extra Pause-Code in MainTimer_Tick from Properties.ListSettings.Default.flowControlText
                        delayedSend = 2;

                    _process_form?.Feedback("G-Code Stream", "", false);
                    FeedWebRunFlow();
                    _webrun_bridge?.PushState();

                    break;

                default:
                    break;
            }

            lastLabelInfoText = ucStreaming.GetStatusTextStreaming(); //lbInfo.Text;
            SetInfoLabel(lastLabelInfoText + overrideMessage);
        }

        private bool signalShowToolExchangeMessage = false;
        private int signalShowToolExchangeLine = 0;

        private void ShowToolChangeMessage()		// triggert by signalShowToolExchangeMessage at GrblStreaming.pause
        {
            if (logStreaming) Logger.Trace("showToolChangeMessage");
            Console.Beep();

            if (uiMode != UiMode.All && _webrun_bridge != null)
            {
                string webTool = "Yeni başlık / kalem";
                string webHex = "";
                if (LineIsInRange(signalShowToolExchangeLine))
                {
                    webTool = fCTBCode.Lines[signalShowToolExchangeLine];
                    int c1 = webTool.IndexOf('(');
                    if ((c1 > 0) && (c1 < (webTool.Length - 1)))
                    {
                        webTool = webTool.Substring(c1 + 1);
                        if (webTool.EndsWith(")")) webTool = webTool.Substring(0, webTool.Length - 1);
                    }
                    int r1 = webTool.IndexOf('[');
                    int r2 = webTool.IndexOf(']');
                    if ((r1 >= 0) && (r2 > r1))
                    {
                        string hex = webTool.Substring(r1 + 1, r2 - r1 - 1).Trim();
                        webTool = (webTool.Substring(0, r1) + webTool.Substring(r2 + 1)).Trim();
                        if (int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out _))
                            webHex = "#" + hex;
                        else if (hex.StartsWith("#"))
                            webHex = hex;
                    }
                }
                Logger.Info("ShowToolChangeMessage (WebUI): {0} {1}", webTool, webHex);
                _webrun_bridge.NotifyToolChangeRequired(webTool, webHex);
                return;
            }

            using (MessageForm f = new MessageForm())
            {
                string tool = "No tool information";
                string toolHtml = "<table width='100%' border>";
                string HtmlMessage = MessageText.HtmlHeader;
                HtmlMessage += "<body class='highlightInfo'>\r\n";
                HtmlMessage += string.Format("<h2 class='highlightInfo'>{0}</h2>\r\n", Localization.GetString("mainToolChange1"));

                if (LineIsInRange(signalShowToolExchangeLine))
                {
                    tool = fCTBCode.Lines[signalShowToolExchangeLine];  // "M0 (Tool:46  GroupColor:Black (46)=[000000])"
                    int c1 = tool.IndexOf('(');
                    if ((c1 > 0) && (c1 < (tool.Length - 1)))
                    {
                        tool = tool.Substring(c1 + 1);
                        tool = tool.Substring(0, tool.Length - 1);
                        if (tool.Contains("Color"))
                        {
                            //		var parts = tool.Split("GroupColor");

                        }
                        //	tool = tool.Replace("GroupColor", "\r  GroupColor");
                        toolHtml += "<tr><td>" + tool + "</td></tr>";
                    }
                    else
                    { toolHtml += "<tr><td>" + tool + "</td></tr>"; }

                    int r1 = tool.IndexOf('[');
                    int r2 = tool.IndexOf(']');
                    if ((r1 > 0) && (r2 > r1))
                    {
                        string hex = tool.Substring(r1 + 1, r2 - r1 - 1);
                        tool = tool.Substring(0, r1) + tool.Substring(r2 + 1);

                        if (Int32.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int numericValue))
                        { hex = "#" + hex; }        // then # is missing

                        try
                        {
                            Color BackColor = System.Drawing.ColorTranslator.FromHtml(hex);
                            Color ForeColor = Colors.ContrastColor(System.Drawing.ColorTranslator.FromHtml(hex));
                            toolHtml += "<tr style='background-color:" + ColorTranslator.ToHtml(BackColor) + ";'><td>" +
                                "<span style='background-color:" + ColorTranslator.ToHtml(BackColor) + ";color:" + ColorTranslator.ToHtml(ForeColor) + ";'>" + hex + "</span></td></tr>";
                        }
                        catch { }
                    }
                }
                else
                { toolHtml += "<tr><td>Line out of range</td></tr>"; }

                HtmlMessage += toolHtml;
                HtmlMessage += "</body></html>\r\n";

                Logger.Info("ShowToolChangeMessage: {0}", tool);
                string msg = Localization.GetString("mainToolChange1") + "  " + tool + "\r" + Localization.GetString("mainToolChange2");
                Notifier.SendMessage(msg, "Tool change");
                f.ShowMessage(300, 240, Localization.GetString("mainToolChange"), HtmlMessage, 2);	// Tool change message ShowDialog
                var result = f.ShowDialog(this);
                if (result == DialogResult.Yes)
                { StartStreaming(0, fCTBCode.LinesCount - 1); }
            }
        }

        private void StreamSection()
        {
            if (fCTBCodeClickedLineNow < 0)
                fCTBCodeClickedLineNow = 0;

            int lineStart = fCTBCodeClickedLineNow;
            int lineEnd = fCTBCode.LinesCount - 1;
            int selStart = fCTBCode.Selection.FromLine;
            int selEnd = fCTBCode.Selection.ToLine;

            if (selStart < selEnd)
            {
                lineStart = selStart;
                lineEnd = selEnd;
            }

            using (MainFormStreamSection f = new MainFormStreamSection())
            {
                f.LineMax = fCTBCode.LinesCount - 1;
                f.LineStart = lineStart + 1;    // Editor starts at 1
                f.LineEnd = lineEnd + 1;        // Editor starts at 1
                f.Parser = VisuGCode.GetParserState(lineStart);
                f.Position = VisuGCode.GetActualPosition(f.LineStart);
                var result = f.ShowDialog(this);
                if (result == DialogResult.OK)
                {
                    fCTBCodeClickedLineNow = f.LineStart;
                    string parserState = VisuGCode.GetParserState(f.LineStart - 1);
                    XyzPoint tmpPos = VisuGCode.GetActualPosition(f.LineStart - 1); ;
                    Logger.Info("StreamSection start:{0} stop:{1}  state:{2} posX:{0:0.000} posY:{0:0.000} posZ:{0:0.000}", f.LineStart, f.LineEnd, parserState, tmpPos.X, tmpPos.Y, tmpPos.Z);
                    FctbSetBookmark();
                    VisuGCode.SetPosMarkerLine(fCTBCodeClickedLineNow, false);
                    _serial_form.Connection.parserStateGC = parserState;   //   <Parser State="G1 G54 G17 G21 G90 G94 M3 M9 T0 F1000 S10000" />
                    _serial_form.Connection.posPause = tmpPos;
                    StartStreaming(f.LineStart, f.LineEnd);
                }
            }
        }

        // if startline > 0 start with pause
        private void StartStreaming(int startLine, int endLine)
        {
			if (_serial_form == null)
			{	Logger.Error(" StartStreaming: 1st serial form is not available !!!"); return;}
		
            Logger.Trace("startStreaming serialPortOpen:{0} ", _serial_form.SerialPortOpen);
            lblInfoOkString = Localization.GetString("mainInfoSendCode");
            notifierUpdateFlag = false;
            notifierUpdateMarkerFinish = false;
            SelectionHandle.ClearSelected();
            if (fCTBCode.LinesCount > 1)
            {
                if (Grbl.Status == GrblState.alarm)
                {
                    MessageBox.Show("Press 'Kill Alarm'! Otherwise no streaming is possible.");
                    return;
                }

                if (!isStreaming)
                {
                    ClearErrorLines();
                    SetEditMode(false);
                    Logger.Info("►►►►  Start streaming at line:{0} to line:{1} showProgress:{2}  backgroundImage:{3}", startLine, endLine, Properties.Settings.Default.guiProgressShow, Properties.Settings.Default.guiBackgroundImageEnable);
                    StatusStripSet(0, string.Format("{0} {1}: {2} to {3}", DateTime.Now.ToString("HH:mm:ss"), Localization.GetString("statusStripeStreamingStart"), startLine, endLine), Color.Lime);   // Streaming START from line
                    StatusStripClear(1, 2);

                    EventCollector.SetStreaming("Strt");
                    try { fCTBCode.ExpandAllFoldingBlocks(); foldLevel = 0; fCTBCode.DoCaretVisible(); }
                    catch (Exception err) { Logger.Error(err, "StartStreaming  ExpandAllFoldingBlocks"); }

                    VisuGCode.ProcessedPath.ProcessedPathClear();
                    MainTimer.Stop();
                    MainTimer.Start();

                    isStreaming = true;
                    isStreamingPause = false;
                    isStreamingCheck = false;
                    isStreamingOk = true;
                    ucStreaming.ResetProgress();

                    VisuGCode.MarkSelectedFigure(0);
                    if (startLine > 0)
                    {
                        ucStreaming.SetStatusStreamStart(false, false, false);
                    }

                    timerUpdateControlSource = "startStreaming";

                    timeInit = DateTime.UtcNow;
                    elapsed = TimeSpan.Zero;
                    SetInfoLabel(Localization.GetString("mainInfoSendCode"), Color.Lime);
                    fCTBCode.Bookmarks.Clear();

                    //save gcode
                    string file1stName = Datapath.AppDataFolder + "\\" + fileLastProcessed; // in MainForm.cs = "lastProcessed";
                    string fileName = "fN";
                    string txt = fCTBCode.Text;

                    try
                    {
                        fileName = file1stName + ".xml";
                        if (File.Exists(fileName)) 						// remove old process-state
                            File.Delete(fileName);

                        fileName = file1stName + ".nc";
                        // File.WriteAllText(fileName, txt);               // save current GCode		
                        //
                        int encodeIndex = Properties.Settings.Default.FCTBSaveEncodingIndex;
                        if ((encodeIndex < 0) || (encodeIndex >= GuiVariables.SaveEncoding.Length))
                            encodeIndex = 0;

                        string encoding = GuiVariables.SaveEncoding[encodeIndex].BodyName;
                        try
                        {
                            System.IO.File.WriteAllLines(fileName, fCTBCode.Lines, GuiVariables.SaveEncoding[encodeIndex]);
                        }
                        catch (Exception err)
                        {
                            Logger.Error(err, "StartStreaming save code ");
                            MessageBox.Show("Could not save the file: \r\n" + err.Message, "Error");
                        }

                        //    SaveRecentFile(fileLastProcessed + ".nc");      // update last processed file
                        //    SetLastLoadedFile("Start streaming", fileName);
                    }
                    catch (IOException err)
                    {
                        EventCollector.StoreException("StartStreaming: IOEx-folder: " + Datapath.AppDataFolder + " ");
                        Datapath.AppDataFolder = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                        Logger.Error(err, "StartStreaming fileName: {0}, new Datapath.AppDataFolder: {1} ", fileName, Datapath.AppDataFolder);
                        MessageBox.Show("Path does not exist and could not be created to save: " + fileName + "\r\nPath will be modified to " + Datapath.AppDataFolder, "Error");
                    }
                    catch (Exception err)
                    {
                        EventCollector.StoreException("StartStreaming: " + err.Message + "  " + fileName + " ");
                        Logger.Error(err, "StartStreaming fileName: {0}, new Datapath.AppDataFolder: {1} ", fileName, Datapath.AppDataFolder);
                        MessageBox.Show("'last processed' file could not be created: " + fileName + "\r\nError: " + err.Message, "Error");
                        //  throw;		// unknown exception...  access denied 
                    }

                    var regmarkToolNrs = new System.Collections.Generic.HashSet<int>();
                    var regmarkToolColors = new System.Collections.Generic.List<Color>();
                    foreach (ToolProperty tp in ToolList.toolListArray)
                    {
                        if (tp != null && string.Equals(tp.ToolType, "regmark", StringComparison.OrdinalIgnoreCase))
                        {
                            regmarkToolNrs.Add(tp.ToolNr);
                            regmarkToolColors.Add(tp.GroupColor);
                        }
                    }

                    bool hasRegmarkTools = regmarkToolNrs.Count > 0;
                    bool removeFiducials = (Properties.Settings.Default.importFiducialSkipCode && (VisuGCode.fiducialsCenter.Count > 0)) || hasRegmarkTools;
                    //    bool removeHatchFill = (Properties.ListSettings.Default.importGraphicHatchFillOnlyShow );
                    if (removeFiducials)// || removeHatchFill)    // copy code
                    {
                        UnDo.SetCode(fCTBCode.Text, removeFiducials ? "remove fiducials" : "remove hatch fill", this);
                        string fiducialLabel = Properties.Settings.Default.importFiducialLabel;
                        fCTBCode.TextChanged -= FctbCode_TextChanged;       // disable textChanged events
                        foreach (XmlMarker.BlockData tmp in XmlMarker.listFigures)
                        {
                            bool isFiducialByName = Properties.Settings.Default.importFiducialSkipCode &&
                                ((tmp.Layer.IndexOf(fiducialLabel, StringComparison.OrdinalIgnoreCase) >= 0) ||
                                 (tmp.PathId.IndexOf(fiducialLabel, StringComparison.OrdinalIgnoreCase) >= 0));
                            bool isRegmarkByTool = hasRegmarkTools &&
                                (regmarkToolNrs.Contains(tmp.ToolNr) || PenColorMatchesRegmark(tmp.PenColor, regmarkToolColors));

                            if (isFiducialByName || isRegmarkByTool)
                            {
                                Logger.Info("StartStreaming fiducials/regmark: exclude line:{0} to:{1}", tmp.LineStart, tmp.LineEnd);
                                for (int lnr = tmp.LineStart; lnr <= tmp.LineEnd; lnr++)
                                {
                                    if (LineIsInRange(lnr))
                                    {
                                        Logger.Trace(" - {0}", fCTBCode.GetLineText(lnr));
                                        fCTBCode.Selection = fCTBCode.GetLine(lnr);
                                        fCTBCode.SelectedText = "(" + fCTBCode.GetLineText(lnr) + ")";  // remove fiducial code
                                    }
                                    else
                                    { Logger.Error("StartStreaming, remove fiducials at line {0}", lnr); }
                                }
                            }
                        }
                        fCTBCode.TextChanged += FctbCode_TextChanged;       // enable textChanged events
                    }

                    System.Collections.Generic.IList<string> linesToStream = fCTBCode.Lines;
                    int effectiveEndLine = endLine;
                    bool parkOnFinish = (previewBridge?.CurrentSchema != null)
                        ? previewBridge.CurrentSchema.ParkOnFinish
                        : true;
                    if (parkOnFinish && fCTBCode.LinesCount > 1)
                    {
                        var copy = new System.Collections.Generic.List<string>(fCTBCode.Lines);
                        bool hasG30 = false;
                        int m30Idx = -1;
                        for (int i = copy.Count - 1; i >= 0; i--)
                        {
                            string t = (copy[i] ?? "").Trim().ToUpperInvariant();
                            if (t.StartsWith("G30")) { hasG30 = true; break; }
                            if (m30Idx < 0 && (t == "M30" || t.StartsWith("M30 ") || t.StartsWith("M30(") ||
                                               t == "M2" || t.StartsWith("M2 ") || t.StartsWith("M2(") ||
                                               t == "M02" || t.StartsWith("M02 ") || t.StartsWith("M02(")))
                            {
                                m30Idx = i;
                            }
                        }
                        if (!hasG30)
                        {
                            if (m30Idx >= 0)
                                copy.Insert(m30Idx, "G30 (PARK)");
                            else
                                copy.Add("G30 (PARK)");
                            if (effectiveEndLine >= fCTBCode.LinesCount - 1)
                                effectiveEndLine = copy.Count - 1;
                            else
                                effectiveEndLine++;
                            linesToStream = copy;
                        }
                    }

                    _serial_form.Connection.StartStreaming(linesToStream, startLine, effectiveEndLine, false);  // no check

                    if (removeFiducials)    // restore original code with fiducials
                    {
                        fCTBCode.Text = UnDo.GetCode();
                    }

                    ucStreaming.SetStatusStreamStart(false, false, false);
                    OnPaint_setBackground();                // Generante a background-image for pictureBox to avoid frequent drawing of pen-up/down paths
                    VisuGCode.SetPathAsLandMark(false);//clear = false
                    ControlPowerSaving.SuppressStandby();

                    UpdateControlEnables();
                    Application.DoEvents();
                }
                else
                {
                    if (!isStreamingPause)
                    {
                        Logger.Info("⏸⏸  Pause streaming - pause stream");
                        EventCollector.SetStreaming("Spap");
                        ucStreaming.SetStatusStreamStart(true, false, false);
                        _serial_form.Connection.PauseStreaming();
                        StatusStripSet(2, Localization.GetString("statusStripeStreamingStatusSaved"), Color.LightGreen);
                        StatusStripSet(1, string.Format("{0} {1}", DateTime.Now.ToString("HH:mm:ss"), Localization.GetString("statusStripeStreamingPause")), Color.Yellow);     // Streaming PAUSE
                        StatusStripColor(0, Color.White);
                    }
                    else
                    {
                        Logger.Info("⏸⏸  Pause streaming - continue stream");
                        EventCollector.SetStreaming("Spac");
                        ucStreaming.SetStatusStreamStart(false, false, false);
                        isStreamingPause = false;
                        StatusStripSet(1, Localization.GetString("statusStripeStreamingContinue"), Color.Lime);         // Continue streaming
                        StatusStripColor(0, Color.White);
                        delayedStatusStripClear1 = 8;
                        _serial_form.Connection.PauseStreaming();
                    }
                }
            }
        }

        private void StopStreaming(bool showMessage)
        {
            Logger.Info("⏹⏹  Stop streaming at line {0}", (fCTBCodeClickedLineNow + 1));
            StatusStripSet(1, string.Format("{0} {1} {2}", DateTime.Now.ToString("HH:mm:ss"), Localization.GetString("statusStripeStreamingStop"), (fCTBCodeClickedLineNow + 1)), Color.Yellow);        // Streaming STOP at line
            StatusStripColor(0, Color.White);

            showPicBoxBgImage = false;                 // don't show background image anymore

            _serial_form.Connection.StopStreaming(showMessage);

            if (isStreaming || isStreamingCheck)
            {
                SetInfoLabel(Localization.GetString("mainInfoStopStream2") + (fCTBCodeClickedLineNow + 1).ToString() + " )", Color.Fuchsia);
                EventCollector.SetStreaming("Stps");
            }
            else
            { EventCollector.SetStreaming("Stpp"); }

            ResetStreaming();
            this.Icon = Properties.Resources.Icon;  // set icon
        }

        private void ResetStreaming(bool updateCtrls = true)
        {
            isStreaming = false;
            isStreamingPause = false;
            isStreamingCheck = false;
            ucStreaming.ResetProgress();
            ucStreaming.EnableButtonsStreaming(true);
            ucStreaming.SetStatusStreamStart(true, false, false);

            VisuGCode.ProcessedPath.ProcessedPathClear();
            timerUpdateControlSource = "resetStreaming";
            if (updateCtrls)
            {
                UpdateControlEnables();
                pictureBox1.Invalidate();
            }
            FeedWebRunFlow();
            _webrun_bridge?.PushState();
            ControlPowerSaving.EnableStandby();
        }

        private static bool PenColorMatchesRegmark(string penColor, System.Collections.Generic.List<Color> targetColors)
        {
            if (string.IsNullOrWhiteSpace(penColor) || targetColors == null || targetColors.Count == 0) return false;
            string s = penColor.Trim();
            if (!s.StartsWith("#", StringComparison.Ordinal) && s.Length == 6) s = "#" + s;
            try
            {
                Color c = ColorTranslator.FromHtml(s);
                foreach (Color t in targetColors)
                {
                    if (Math.Abs(c.R - t.R) <= 18 && Math.Abs(c.G - t.G) <= 18 && Math.Abs(c.B - t.B) <= 18)
                        return true;
                }
            }
            catch { }
            return false;
        }
        #endregion
    }
}
