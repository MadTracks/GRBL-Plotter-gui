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
/*  Many thanks to:
    3dpBurner Sender. A GCODE sender for GRBL based devices.
    This file is part of 3dpBurner Sender application.   
    Copyright (C) 2014-2015  Adrian V. J. (villamany) contact: villamany@gmail.com

    This project was my starting point
*/
/* 2020-09-18 split file
 * 2020-12-18 add CodeBuffer max
 * 2020-12-27 add Marlin support
 * 2021-01-15 add lineEndRXTX
 * 2021-01-16 don't apply toUpper to comment (^2, (^3
 * 2021-02-01 line 880 remove waitForOk
 * 2021-03-05 add reset info to logger, check index-range in processGrblRealTimeStatus line 349
 * 2021-03-26 sendTo3rdCOM find 1st ')' not last
 * 2021-04-12 line 876 only send setup-command '$...' if system is IDLE
 * 2021-10-14 grbl 0.9 fix $10=3
 * 2021-11-23 line 446 check dataField.Length, line 793 add if (serialPort.IsOpen) 
 * 2021-12-13 replace serialPort.WriteXML by SerialPortDataSend (in ControlSerialForm.cs)
 * 2021-12-14 add run time for spindle, flood, mist
 * 2021-12-21 line 819 replace serialPort.WriteXML by 	SerialPortDataSend
 * 2022-01-03 InsertVariable error handling
 * 2022-01-07 rework ResetVariables
 * 2022-02-14 line 1035 use of 3rd, reset counter
 * 2022-04-08 line 120 force Marlin check
 * 2022-04-15 extend MarlinReset(), line 390 avoid sendBuffer.Clear, if Marlin
 * 2022-04-18 line 951 if (splt.Length < 2) return;
 * 2022-05-27 line 1496 add method MissingConfirmationLength()
 * 2022-06-23 line 1093 send $-command if  GrblState.idle OR GrblState.check
 * 2022-08-10 lock {sendBuffer.Clear(); + change order line 392
 * 2022-11-24 line 1313 InsertVariable check length
 * 2023-03-09 l:1165 sort out jog command
 * 2023-03-30 l:290 resort RESET message
 * 2023-03-31 l:1341 f:InsertVariable check if '#' inside a comment
 * 2023-04-04 l:945 f:RequestSend print only-comments directly, no add to sendBuffer
 * 2023-08-03 l:1642 f:MissingConfirmationLength lock loop
 * 2024-02-25 add some locks to secure buffer
 * 2024-03-20 l:952 f:RequestSend take care of (^2
 * 2026-04-09 GUI rework for vers. 1.8.0.0
 * 2026-04-29 l:500 f:ProcessGrblRealTimeStatus rework parsing of connection.Machine
 * 2026-07-26 l:550 f:ProcessGrblRealTimeStatus bug fix upate lblSrPn.Text
 * 2026-07-28 l:376 f:InsertVariable add check of gcodeVariableString
 * 2026-08-09 l:554 f:ProcessGrblRealTimeStatus bug fix display of pin state
*/

// OnRaiseStreamEvent(new StreamEventArgs((int)lineNr, codeFinish, buffFinish, status));
// OnRaisePosEvent(new PosEventArgs(posWork, posMachine, connection.State, connection.Machine, mParserState, connection.RxString));// lastCmd));

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace GrblPlotter
{
    public partial class ControlSerialForm : Form					// Form can be loaded twice!!! COM1, COM2
    {
        private XyzPoint posWCO, posWork, posMachine;
        internal XyzPoint posPause, posProbe, posProbeOld;
        // connection.Machine -> connection.Machine  (GrblConnection.cs)
        private ParsState mParserState = new ParsState();			// keep info about last M and G settings from GCode
        private bool resetProcessed = false;
        // connection.State -> connection.State    (GrblConnection.cs)
        private GrblState grblStateLast = GrblState.unknown;
        private string lastMessage = "";
        private int machineStateAOccured = 10;

        public bool IsGrblVers0 { get; private set; } = false;		// use as default grbl 1.x -> ProcessGrblRealTimeStatus
        public string GrblVers { get; private set; } = "";
        public bool IsLasermode { get; private set; } = false;
        public bool ToolInSpindle { get; set; } = false;
        public bool IsHeightProbing { get; set; } = false;			// automatic height probing -> less feedback
        internal List<string> GRBLSettings = new List<string>();          // keep $$ settings
        private readonly Queue<string> lastSentToCOM = new Queue<string>();      // store last sent commands via COM
        private int rtsrResponse = 0;     // real time status report sent / receive differnence - should be zero.                    

        private readonly Dictionary<string, double> gcodeVariable = new Dictionary<string, double>();    // keep variables "PRBX" etc.
        internal string parserStateGC = "";                  // keep parser state response [GC:G0 G54 G17 G21 G90 G94 M5 M9 T0 F0.0 S0]

        private int grblBufferSize = Grbl.RX_BUFFER_SIZE;               //rx bufer size of grbl on arduino 127
        private int grblBufferFree = Grbl.RX_BUFFER_SIZE;               //actual suposed free bytes on grbl buffer
        private bool grblCharacterCounting = true;                      //if false, then Simple Send-Response https://github.com/gnea/grbl/wiki/Grbl-v1.1-Interface#streaming-a-g-code-program-to-grbl
                                                                        // https://github.com/Smoothieware/Smoothieware/issues/1369
        private readonly CodeBuffer sendBuffer = new CodeBuffer();

        private bool waitForIdle = false;
        private bool waitForOk = false;
        private bool externalProbe = false;
        private bool isHoming = false;

        private int useSerial3LastBufferFree = 0;       // avoid lock in line 1020 "process 3rd free:109  size:127"
        private int useSerial3LastBufferFreeSame = 0;


        private readonly Stopwatch stopwatchSpindle = new Stopwatch();
        private readonly Stopwatch stopwatchFlood = new Stopwatch();
        private readonly Stopwatch stopwatchMist = new Stopwatch();

        private readonly object sendDataLock = new object();
        private readonly object receiveDataLock = new object();

        public event EventHandler<PosEventArgs> RaisePosEvent;
        protected virtual void OnRaisePosEvent(PosEventArgs e)
        { RaisePosEvent?.Invoke(this, e); }

        public int GetFreeBuffer()
        { return ((int)(100 * grblBufferFree / (float)grblBufferSize)); }

        private string ListInfoSend()
        { return string.Format("{0}sendBuffer snt:{1,3}  cnfrmnd:{2,3}  cnt:{3,5}  BFree:{4,3}  lineNr:{5}  code:'{6}' state:{7}", "", sendBuffer.IndexSent, sendBuffer.IndexConfirmed, sendBuffer.Count, grblBufferFree, sendBuffer.GetConfirmedLineNr(), sendBuffer.GetConfirmedLine(), connection.State.ToString()); }


        #region processGRBL
        /***** Seperate grbl / Marlin support *****/
        private void ProcessMessages(object sender, EventArgs e)	// https://github.com/gnea/grbl/wiki/Grbl-v1.1-Interface#message-summary
        {
            if (string.IsNullOrEmpty(connection.RxString)) { isDataProcessing = false; return; }     // unlock serialPort1_DataReceived
            if (countShutdown > 0) { isDataProcessing = false; return; }
            if ((connection.RxString[0] < 32))
            {
                connection.Log("-" + connection.RxString);
                if (connection.RxString.Contains("M11"))
                    connection.IsMarlin = true;
                isDataProcessing = false;                   // unlock serialPort1_DataReceived
                return;
            }

            if (!connection.IsMarlin)
                ProcessGrblMessages(sender, e);
            else
                ProcessMarlinMessages(sender, e);

            isDataProcessing = false;                   // unlock serialPort1_DataReceived
        }

        private void ProcessMarlinMessages(object sender, EventArgs e)	// https://github.com/gnea/grbl/wiki/Grbl-v1.1-Interface#message-summary
        {
            bool isOk = connection.RxString.StartsWith("ok");
            bool isMarlinEcho = connection.RxString.StartsWith("echo:") || connection.RxString.StartsWith("start") || connection.RxString.StartsWith("Marlin");

            /***** buffer processed *****/
            if (isOk)
            {
                ProcessGrblOkMessage();
                ProcessOkStreaming();                          // process all other messages
                if (!getMarlinPositionWasSent)
                {
                    if (!isStreaming || isStreamingPause)
                    {
                        if (!(IsHeightProbing || (connection.ShowStatusReport1 || connection.ShowStatusReport || (countPreventOutput > 0))))
                            connection.Log("< ok");   // string.Format("< {0}", connection.RxString)); // < ok
                    }
                }
                //    else
                getMarlinPositionWasSent = false;

                if (isStreaming)
                {
                    if (streamingBuffer.IndexConfirmed >= streamingBuffer.Count)
                    {
                        Logger.Info("ProcessMarlinMessages [Program end]");
                        StreamingFinish();
                    }
                }
            }
            /***** Marlin start up *****/
            else if (isMarlinEcho)
            {
                if (connection.RxString.Contains("Marlin"))
                {
                    MarlinReset();
                }    // set global flag
                connection.Log(connection.RxString);
            }

            else
            {
                // M114 response: X:0.00 Y:0.00 Z:0.00 E:0.00 Count X:0 Y:0 Z:0
                if (connection.RxString.Contains("X:") && connection.RxString.Contains("Y:") && connection.RxString.Contains("Z:"))
                {
                    string[] axis = connection.RxString.Split(' ');	// get array["X:0.00","Y:0.00","Z:0.00","E:0.00"]
                    if (axis.Length > 3)					// synthesize grbl message for analysis
                        axisCount = Grbl.GetPosition(connection.PortNumber, "WPOS:" + axis[0].Substring(2) + "," + axis[1].Substring(2) + "," + axis[2].Substring(2) + "," + axis[3].Substring(2) + " ", ref posWork);
                    else if (axis.Length > 2)
                        axisCount = Grbl.GetPosition(connection.PortNumber, "WPOS:" + axis[0].Substring(2) + "," + axis[1].Substring(2) + "," + axis[2].Substring(2) + " ", ref posWork);
                    else if (axis.Length > 1)
                        axisCount = Grbl.GetPosition(connection.PortNumber, "WPOS:" + axis[0].Substring(2) + "," + axis[1].Substring(2) + " ", ref posWork);
                    posMachine = posWork;
                    ProcessGrblPositionUpdate();        // 1st status would be reset
                    connection.State = GrblState.Marlin;
                    rtsrResponse--;
                    if (connection.ShowStatusReport) connection.Log(connection.RxString);
                    //                    timerSerial.Interval = 250;
                }
                else
                    connection.Log(connection.RxString);
            }

            isDataProcessing = false;                   // unlock serialPort1_DataReceived
        }

        private void MarlinReset()
        {
            connection.IsMarlin = true;
            connection.State = GrblState.reset;
            if (isStreaming) SendStreamEvent(GrblStreaming.reset);
            if (connection.PortNumber == 1) { Grbl.isMarlin = true; }
            connection.Log("Set Marlin mode");
            ProcessWelcomeMessage();
            SerialPortDataSend("M114" + lineEndTXmarlin);       // marlin
            getMarlinPositionWasSent = true;
            EventCollector.SetStreaming("Marlin");
            SendResetEvent();
        }

        /********************************************************************************* 
        * processGrblMessages - called in RX event chain, from serialPort1_DataReceived()
        * 1) processGrblOkMessage() processOkStreaming();   			process 'ok'
        * 2) processGrblRealTimeStatus, processGrblPositionUpdate, 	process '< Idle | MPos:0.000,0.000,0.000 | FS:0,0 | WCO:0.000,0.000,0.000 >'
        *    processGrblStateChange
        * 3) processGrblWelcomeMessage		'Reset'
        * 4) processGrblFeedbackMessage	'[GC:G0 G54 G17 G21 G90 G94 M5 M9 T0 F0.0 S0]'
        * 5) processGrblAlarmMessage
        * 6) processGrblErrorMessage
        * 7) processGrblUserQuery			'$$'
        *********************************************************************************/
        private void ProcessGrblMessages(object sender, EventArgs e)	// https://github.com/gnea/grbl/wiki/Grbl-v1.1-Interface#message-summary
        {
            int tmp;
            char[] charsToTrim = { '<', '>', '[', ']', ' ' };
            bool isStatusReport = (((tmp = connection.RxString.IndexOf('<')) >= 0) && (connection.RxString.IndexOf('>') > tmp));
            bool isOk = connection.RxString.StartsWith("ok");
            bool isMarlinEcho = false;

            if (isStatusReport)	// generate logger output
            {
                if (logReceiveStatus) Logger.Trace("s{0} RX '{1}'", connection.PortNumber, connection.RxString);
                if (!resetProcessed)
                { Logger.Info("RESET_grbl {0}: s{1} RX '{2}'", countStateReset, connection.PortNumber, connection.RxString); }
            }
            else
            {
                if (isOk)   // sendBuffer.GetConfirmedLine = index = sinnlos wg. FeedbackMessage
                { }//if (logReceive) Logger.Trace("Ser:{0} RX '{1}'  sent:'{2}'  line:{3}   BufferFree:{4}", connection.PortNumber, connection.RxString, sendBuffer.GetConfirmedLine(), streamingBuffer.GetConfirmedLineNr(), grblBufferFree); }
                else
                {
                    if (logReceive) Logger.Trace("s{0} RX '{1}'", connection.PortNumber, connection.RxString);
                    isMarlinEcho = connection.RxString.StartsWith("echo:") || connection.RxString.StartsWith("start") || connection.RxString.StartsWith("Marlin");
                }
            }

            /***** action by occurance / importance *****/
            /***** grbl buffer processed *****/
            if (isOk)
            {
                ProcessGrblOkMessage();
                ProcessOkStreaming();                          // process all other messages
                connection.RxString = "";                              // clear if simulation is on
                if (!isStreaming || isStreamingPause)
                {
                    if (!(IsHeightProbing || (connection.ShowStatusReport1 || connection.ShowStatusReport || (countPreventOutput > 0))))
                        connection.Log("< ok");   // string.Format("< {0}", connection.RxString)); // < ok
                }
            }
            /***** Marlin start up *****/
            else if (isMarlinEcho)
            {
                if (connection.RxString.Contains("Marlin") || connection.RxString.Contains("Unknown command:"))
                { MarlinReset(); }    // set global flag
                connection.Log(connection.RxString);
            }

            /***** Process status message with coordinates <...>, triggered by '?' *****/
            else if (isStatusReport)	// <...>
            {
                ProcessGrblRealTimeStatus(connection.RxString.Trim(charsToTrim));  // https://github.com/gnea/grbl/wiki/Grbl-v1.1-Interface#real-time-status-reports
                ProcessGrblPositionUpdate();
                ProcessGrblStateChange();
                rtsrResponse--;                             			// real time status report received                    			
                if (connection.ShowStatusReport) connection.Log(connection.RxString);
            }

            /***** reset message *****/
            /*    else if (connection.RxString.ToLower().IndexOf("['$' for help]") >= 0)
                {
                    Grbl.isMarlin = connection.IsMarlin = false;
                    ProcessGrblWelcomeMessage(connection.RxString);    // https://github.com/gnea/grbl/wiki/Grbl-v1.1-Interface#welcome-message
                }*/

            /***** Process feedback messages [...]  MSG, GC, HLP, VER, OPT, echo, *****/
            else if (((tmp = connection.RxString.IndexOf('[')) >= 0) && (connection.RxString.IndexOf(']') > tmp))
            {
                /***** reset message *****/
                if (connection.RxString.ToLower().IndexOf("'$' for help") >= 0)
                {
                    Grbl.isMarlin = connection.IsMarlin = false;
                    ProcessGrblWelcomeMessage(connection.RxString);    // https://github.com/gnea/grbl/wiki/Grbl-v1.1-Interface#welcome-message
                }
                else
                {
                    ProcessGrblFeedbackMessage(connection.RxString.Trim(charsToTrim).Split(':'));  // https://github.com/gnea/grbl/wiki/Grbl-v1.1-Interface#feedback-messages
                    if (connection.ShowStatusReport1 || connection.ShowStatusReport)
                    {
                        connection.Log(string.Format("RX> {0} ", connection.RxString));
                        Logger.Info("RX> {0} ", connection.RxString);
                    }
                    else if (!IsHeightProbing || connection.ShowStatusReport)
                    {
                        if (countPreventOutput == 0)
                            connection.Log(connection.RxString);         // output [MSG:Pgm End]
                    }
                }
            }

            else if (connection.RxString.ToUpper().IndexOf("ALARM") >= 0)
            { ProcessGrblAlarmMessage(connection.RxString); }  // https://github.com/gnea/grbl/wiki/Grbl-v1.1-Interface#alarm-message

            else if (connection.RxString.ToUpper().IndexOf("ERROR") >= 0)
            { ProcessGrblErrorMessage(connection.RxString); }   // https://github.com/gnea/grbl/wiki/Grbl-v1.1-Interface#grbl-response-messages

            /***** Show GRBL ListSettings Info if Version is >= 1.0  *****/
            else if ((connection.RxString.IndexOf("$") >= 0) && (connection.RxString.IndexOf("=") >= 0))
            { ProcessGrblUserQuery(connection.RxString); }

            isDataProcessing = false;                   // unlock serialPort1_DataReceived
        }

        /***** processGrblOkMessage 'Ok' *****/
        private void ProcessGrblOkMessage()
        {
            int receivedByteCount;	// = sendBuffer.LengthConfirmed() + 1;   // + "\r"
            Grbl.UpdateParserState(connection.PortNumber, sendBuffer.GetConfirmedLine(), ref mParserState);

            /***** increase free buffer if ok was received *****/
            lock (receiveDataLock)
            {
                receivedByteCount = sendBuffer.LengthConfirmed() + 1;   // + "\r"
                grblBufferFree += receivedByteCount;   	                // update bytes supose to be free on grbl rx bufer
                if (!grblCharacterCounting)
                    grblBufferFree = Grbl.RX_BUFFER_SIZE;

                if (logReceive || connection.ShowStatusReport1 || connection.ShowStatusReport) Logger.Trace("s{0} RX:{1,-20} length:{2,2}  BufferFree:{3,3}  Index:{4,3}  max:{5,3}  lineNr:{6}", connection.PortNumber, "'" + sendBuffer.GetConfirmedLine() + "'", receivedByteCount, grblBufferFree, sendBuffer.IndexConfirmed, sendBuffer.Count, (sendBuffer.GetConfirmedLineNr() + 1));
                sendBuffer.LineWasReceived();           // confirmed++

                if (grblBufferFree >= Grbl.RX_BUFFER_SIZE)
                {
                    waitForOk = false;  // matching ok was received
                                        //                    if (logReceive) Logger.Trace("waitForOk = false", grblBufferFree);
                }

                if (grblBufferFree > Grbl.RX_BUFFER_SIZE)
                {
                    grblBufferFree = Grbl.RX_BUFFER_SIZE;
                    waitForOk = false;
                    if (sendBuffer.Count > 0)
                    {
                        Logger.Warn("⚠ grblBufferFree too big! {0} rx:'{1}' in processGrblOkMessage() - fix | last RX:'{2}' RX-1:'{3}' RX-2:'{4}'", grblBufferFree, connection.RxString, sendBuffer.GetConfirmedLine(), sendBuffer.GetConfirmedLine(-1), sendBuffer.GetConfirmedLine(-2));
                        Logger.Info("⚠ {0}", ListInfoSend());
                        Logger.Info("⚠ {0}", ListInfoStream());
                    }
                }
            }   // lock
            string rxLine = sendBuffer.GetConfirmedLine();

            if ((connection.ShowStatusReport1 || connection.ShowStatusReport) && (!connection.IsMarlin || isStreaming))  // TX in line 737
            { connection.Log(string.Format("RX< {0,-30} {1,2} {2,3}  line-Nr:{3}", sendBuffer.GetConfirmedLine(-1), (receivedByteCount - 1), grblBufferFree, sendBuffer.GetConfirmedLineNr())); }   // edit 20230328

            if ((mParserState.changed) && (connection.State != GrblState.probe))    // probe will be send later
            {
                OnRaisePosEvent(new PosEventArgs(posWork, posMachine, connection.State, connection.Machine, mParserState, connection.RxString));// lastCmd));
                mParserState.changed = false;
            }
            if (isHoming)
            { isHoming = false; rtsrResponse = 0; countMissingStatusReport = (int)(10000 / timerSerial.Interval); }

            if (!waitForOk)
            {
                if (logReceive) Logger.Trace("in RX start processSend");
                if (isStreaming && !isStreamingRequestPause && !isStreamingPause)
                {
                    // TODO: ayristirmanin ortasinda mesaj dongusu pompalaniyor. Kaldirmak
                    // zamanlamayi degistirir, o yuzden dokunulmadi - GrblConnection'a
                    // tasinmadan once ayri bir karar gerektiriyor.
                    Application.DoEvents();
                    PreProcessStreaming();              // ProcessGrblOkMessage
                }
            }

            if (!isStreaming)
            {
                if (!connection.IsMarlin && (sendBuffer.IndexConfirmed > sendBuffer.Count))  // nok
                {
                    Logger.Warn("⚠ processGrblOkMessage  fix overflow  IndexSent:{0}  IndexConfirmed:{1}  Count:{2}", sendBuffer.IndexSent, sendBuffer.IndexConfirmed, sendBuffer.Count);
                    lock (receiveDataLock)
                    {
                        sendBuffer.Clear();     // fix overflow
                    }
                }
            }

            if (rxLine.Contains("($TS")) { connection.Log("[Tool change start]"); }
            else if (rxLine.Contains("($TO")) { connection.Log("[Tool " + rxLine.Substring(4).Trim(')') + " removed]"); ToolInSpindle = false; }
            else if (rxLine.Contains("($TI")) { connection.Log("[Tool " + rxLine.Substring(4).Trim(')') + " selected]"); ToolInSpindle = true; }
            else if (rxLine == "($TE)") { connection.Log("[Tool change finished]"); }
            else if (rxLine == "($END)")
            {
                connection.Log("[Program end: " + GetTimeStampString() + " ]");
                Logger.Info("ProcessGrblOkMessage [Program end]");
                StreamingFinish();      // reset streaming, clear sendBuffer, streamingBuffer, ListAccessoryStateRunTime
            }
        }

        /**********************************************************************************************
         * processGrblRealTimeStatus
         * should occur with same frequent as timer interrupt -> each 200ms
         * old:         <Idle,MPos:0.000,0.000,0.000,WPos:0.000,0.000,0.000>
         * new in 1.1   < Idle | MPos:0.000,0.000,0.000 | FS:0,0 | WCO:0.000,0.000,0.000 >
		 * from atomstack: <Idle|WPos:0.000,64.938,3.000|Bf:511,2048,2048|FS:0,0|WCO:100.000,100.000,0.000|APP:33|USB:0>
		 *				   <Idle|WPos:0.000,64.938,3.000|Bf:511,2048,2048|FS:0,10|Ov:100,100,100|A:S|APP:33|USB:0>
         **********************************************************************************************/
        private void ProcessGrblRealTimeStatus(string text)    // '<' and '>' already removed
        {
            char splitAt = '|';
            if (IsGrblVers0)
                splitAt = ',';
            string[] dataField = text.Split(splitAt);
            if (dataField.Length < 1)   //<= 2)
            {
                Logger.Error("processGrblRealTimeStatus dataField.Length<=2: '{0}'", text);
                return;
            }
            string _machineState = dataField[0].Trim(' ');
            connection.State = Grbl.ParseStatus(_machineState);            // get actual state - Valid states types: Idle, Run, Hold, Jog, Alarm, Door, Check, Home, Sleep
                                                                       // The first (Machine State) and second (Current Position) data fields are always included in every report.
                                                                       // Assume any following data field may or may not exist and can be in any order.

            if (IsGrblVers0)	//	handle old format from grbl vers. 0.9
            {
                if (dataField.Length > 3)   // get 1st part
                {
                    if (dataField[1].StartsWith("WPos"))
                    {
                        axisCount = Grbl.GetPosition(connection.PortNumber, dataField[1] + "," + dataField[2] + "," + dataField[3] + " ", ref posWork);
                        posMachine = posWork + posWCO;
                    }
                    else
                    {
                        axisCount = Grbl.GetPosition(connection.PortNumber, dataField[1] + "," + dataField[2] + "," + dataField[3] + " ", ref posMachine);
                        posWork = posMachine - posWCO;
                    }
                }
                if (dataField.Length > 6)   // get 2nd part -index 1-3 = posMachine
                {
                    Grbl.GetPosition(connection.PortNumber, dataField[4] + "," + dataField[5] + "," + dataField[6] + " ", ref posWork);
                    posWCO = posMachine - posWork;
                }
            }
            else
            {
                if (dataField.Length >= 2)
                {
                    this.connection.Machine.Pn = "";
                    for (int i = 1; i < dataField.Length; i++)
                    {
                        if (dataField[i].Contains("MPos"))      // Current position as MPos or WPos
                        {
                            axisCount = Grbl.GetPosition(connection.PortNumber, dataField[1], ref posMachine);
                            posWork = posMachine - posWCO;
                            continue;
                        }
                        else if (dataField[i].Contains("WPos"))
                        {
                            axisCount = Grbl.GetPosition(connection.PortNumber, dataField[1], ref posWork);
                            posMachine = posWork + posWCO;
                            continue;
                        }
                        else if (dataField[i].Contains("WCO"))           // Work Coordinate Offset
                        {
                            Grbl.GetPosition(connection.PortNumber, dataField[i], ref posWCO);
                            continue;
                        }

                        string[] data = dataField[i].Split(':');
                        if (data.Length > 1)
                        {
                            if (data[0].Contains("APP"))
                                continue;
                            else if (data[0].Contains("USB"))
                                continue;
                            else if (data[0].Contains("Bf"))            // Buffer state - needs to be enabled in config.h file
                            { this.connection.Machine.Bf = data[1]; continue; }
                            else if (data[0].Contains("Ln"))            // Line number - needs to be enabled in config.h file
                            { this.connection.Machine.Ln = data[1]; continue; }
                            else if (data[0].Contains("FS"))            // Current FeedXY and Speed - This data field will always appear, unless it was explicitly disabled in the config.h file
                            { this.connection.Machine.FS = data[1]; continue; }
                            else if (data[0].Contains("F"))             // Current FeedXY - see above is speed is disabled in config.h
                            { this.connection.Machine.FS = data[1]; continue; }
                            else if (data[0].Contains("Pn"))            // Input Pin State - will not appear if No input pins are detected as triggered.
                            { this.connection.Machine.Pn = data[1]; continue; }
                            else if (data[0].Contains("Ov"))            // Override Values - This data field will not appear if It is disabled in the config.h file
                            {
                                this.connection.Machine.Ov = data[1];
                                if (!text.Contains("|A:"))
                                {
                                    AddToRunTimer(stopwatchSpindle, "grblRunTimeSpindle");
                                    AddToRunTimer(stopwatchFlood, "grblRunTimeFlood");
                                    AddToRunTimer(stopwatchMist, "grblRunTimeMist");
                                }
                                continue;
                            }

                            else if (data[0].Contains("A"))
                            {
                                this.connection.Machine.A = data[1];	//dataField[dataField.Length - 1].Split(':')[1];
                                machineStateAOccured = 15;
                                if (connection.PortNumber == 1)
                                {
                                    if (this.connection.Machine.A.Contains("S") || this.connection.Machine.A.Contains("C"))
                                    { stopwatchSpindle.Start(); }
                                    else
                                    { AddToRunTimer(stopwatchSpindle, "grblRunTimeSpindle"); }

                                    if (this.connection.Machine.A.Contains("F"))
                                    { stopwatchFlood.Start(); }
                                    else
                                    { AddToRunTimer(stopwatchFlood, "grblRunTimeFlood"); }

                                    if (this.connection.Machine.A.Contains("M"))
                                    { stopwatchMist.Start(); }
                                    else
                                    { AddToRunTimer(stopwatchMist, "grblRunTimeMist"); }
                                }
                                continue;
                            }
                        }
                    }   // for-loop dataField
                    if (machineStateAOccured-- < 0)
                    {
                        this.connection.Machine.A = "";
                        AddToRunTimer(stopwatchSpindle, "grblRunTimeSpindle");
                        AddToRunTimer(stopwatchFlood, "grblRunTimeFlood");
                        AddToRunTimer(stopwatchMist, "grblRunTimeMist");
                    }
                }
            }   // if (isGrblVers0)
            RenderMachineState();

        }

        private void AddToRunTimer(Stopwatch sw, string timerVar)
        {
            if (sw.IsRunning)
            {
                sw.Stop();
                try
                {
                    if (connection.PortNumber == 1)
                    {
                        long tmp = (long)Properties.Settings.Default[timerVar];
                        tmp += (long)sw.ElapsedMilliseconds;        // Elapsed.TotalMilliseconds;
                        Properties.Settings.Default[timerVar] = tmp;
                    }
                }
                catch (Exception err)
                { Logger.Error(err, "AddToRunTimer failed {0} ", timerVar); }
                sw.Reset();
            }
        }

        /***** process position change *****/
        private void ProcessGrblPositionUpdate()
        {
            if (connection.PortNumber == 1)
            {
                if (!Grbl.posChanged)
                    Grbl.posChanged = posChangedMonitor = !(XyzPoint.AlmostEqual(Grbl.posWCO, posWCO) && XyzPoint.AlmostEqual(Grbl.posMachine, posMachine));
                if (!Grbl.wcoChanged)
                    Grbl.wcoChanged = !(XyzPoint.AlmostEqual(Grbl.posWCO, posWCO));
                Grbl.posWCO = posWCO; Grbl.posWork = posWork; Grbl.posMachine = posMachine;
            }
            OnRaisePosEvent(new PosEventArgs(posWork, posMachine, connection.State, connection.Machine, mParserState, connection.RxString));

            // set local variables
            gcodeVariable["MACX"] = posMachine.X; gcodeVariable["MACY"] = posMachine.Y; gcodeVariable["MACZ"] = posMachine.Z;
            gcodeVariable["WACX"] = posWork.X; gcodeVariable["WACY"] = posWork.Y; gcodeVariable["WACZ"] = posWork.Z;

            mParserState.changed = false;
        }

        /***** process IDLE state *****/
        private void ProcessGrblStateChange()
        {
            if ((connection.State != grblStateLast) || (countPreventIdle > 0))
            {
                if ((connection.State == GrblState.idle) || (connection.State == GrblState.check))
                {
                    if (externalProbe)
                    {
                        posProbe = posMachine;
                        externalProbe = false;
                        OnRaisePosEvent(new PosEventArgs(posWork, posMachine, GrblState.probe, connection.Machine, mParserState, "($PROBE)"));
                        mParserState.changed = false;
                    }
                    if (isStreaming) StreamingIDLE(); // streaming reached idle
                    if (countPreventIdle <= 1) waitForIdle = false;
                    countPreventInterlock = 50;
                }
            }
            grblStateLast = connection.State;
        }

        /***** processGrblWelcomeMessage  RESET *****/
        /* 2023-03-30 invert version assumption: expect vers 1.x until 0.x is read */
        private void ProcessGrblWelcomeMessage(string rxStringTmp)
        {
            bool stream = isStreaming;
            ProcessWelcomeMessage();

            if (stream || resetProcessed)	// unexpected reset
            {
                if (stream)
                {
                    Logger.Info("RESET_grbl while streaming ⚠⚠⚠ ProcessGrblWelcomeMessage - SendStreamEvent");
                    connection.LastError = "RESET grbl while streaming ⚠⚠⚠⚠⚠";
                }
                else
                {
                    Logger.Info("RESET_grbl externally - ProcessGrblWelcomeMessage - SendStreamEvent");
                    connection.LastError = "RESET grbl externally ⚠⚠⚠⚠⚠";
                }

                if (connection.PortNumber == 1)
                {
                    Grbl.Clear();						// reset flags to force update
                    Grbl.lastMessage = connection.LastError;
                    SendResetEvent();					// start reset procedure in main GUI
                }
            }
            resetProcessed = false;

            connection.Log("* RESET\r\n< " + rxStringTmp);
            IsGrblVers0 = false;    // default, if no welcome message received

            if (rxStringTmp.ToLower().IndexOf("grbl 0") >= 0)
            { IsGrblVers0 = true; IsLasermode = false; }
            if (rxStringTmp.ToLower().IndexOf("grbl 1") >= 0)
            { IsGrblVers0 = false; connection.Log("* Version 1.x"); }

            if (connection.PortNumber == 1)
            {
                Grbl.axisCount = 0;
                Grbl.isVersion_0 = IsGrblVers0;
            }

            if (rxStringTmp.Contains('['))
                GrblVers = rxStringTmp.Substring(0, rxStringTmp.IndexOf('['));
            else
                GrblVers = rxStringTmp;

            Logger.Info("RESET_grbl {0}: '{1}'  isGrblVers0:{2}  connection.IsMarlin:{3}", countStateReset, rxStringTmp, IsGrblVers0, connection.IsMarlin);

            string tmp = "Rst " + GrblVers + " A" + axisCount.ToString();
            EventCollector.SetStreaming(tmp);       // RstGrbl 1.1f ['$' for help] COM9

            if (logStreamData) connection.Log("* Logging enabled");
            connection.Log("* Read grbl settings, hide response from '$$', '$#'");

            if (Grbl.isVersion_0)
                RequestSend("$10=3");   // grbl v 0.9 get WPos and MPos
            else
                RequestSend("$10=2");   // grbl v 1.1 Enable WPos: Disable MPos: Enable Buf:
            ReadSettings();
            return;
        }

        private void ProcessWelcomeMessage()	// reset for Marlin and grbl
        {
            countMissingStatusReport = 10;     // reset error counter
            waitForIdle = false;
            waitForOk = false;
            externalProbe = false;
            countStateReset = 8;    // reset message received
            rxErrorCount = 0;
            rtsrResponse = 0;       // real time status report sent / receive differnence                    
            isHoming = false;
            ResetStreaming();       // handleRX_Reset
            //	IsGrblVers0 = true;	
            //	resetProcessed = false;
            /* Denetleyici sifirlandi - MODEL de sifirlanmali.
             * Eskiden yalnizca etiketler temizleniyordu; connection.Machine bayat
             * kaliyordu ve ayristirma o bayat A alanina bakarak spindle/flood/mist
             * kararlari veriyordu. Kullanicinin gordugu sonuc ayni (alanlar bosalir),
             * fark modelin tutarli hale gelmesi. */
            connection.Machine.Bf = "";
            connection.Machine.FS = "";
            connection.Machine.Pn = "";
            connection.Machine.Ln = "";
            connection.Machine.Ov = "";
            connection.Machine.A = "";
            RenderMachineState();
            connection.LastError = "";
            timerSerial.Enabled = true;
        }

        public void ReadSettings()
        {
            countPreventOutput = 10; countPreventEvent = 10;
            RequestSend("$$");  // get setup
            RequestSend("$#");  // get parameter
            RequestSend("$I");  // get infos
        }

        /****************************************************************
         * processGrblFeedbackMessage
         * FeedXY back values in [ ] G54-G59,G28,G92,TLO,PRB,GC 
         ****************************************************************/
        private void ProcessGrblFeedbackMessage(string[] dataField)  // dataField = connection.RxString.Trim(charsToTrim).Split(':')
        {
            if (dataField.Length <= 1)
            { return; }
            if (connection.PortNumber == 1 && dataField.Length > 1)
            {
                string info = "";
                if (dataField.Length > 2)
                    info = dataField[2];
                // store gcode parameters https://github.com/gnea/grbl/wiki/Grbl-v1.1-Commands#---view-gcode-parameters
                // store coordinates of PRB,G54,G55,G56,G57,G58,G59,G28,G30,G92,TLO
                Grbl.SetCoordinates(dataField[0], dataField[1], info);
            }
            if (dataField[0].IndexOf("GC") >= 0)            // handle G-Code parser state [GC:G0 G54 G17 G21 G90 G94 M5 M9 T0 F0.0 S0]
            {
                parserStateGC = dataField[1];
                Grbl.UpdateParserState(connection.PortNumber, dataField[1], ref mParserState);
                if (IsGrblVers0)
                    parserStateGC = parserStateGC.Replace("M0 ", "");
                getParserState = false;
                //		if (connection.PortNumber == 1)
                OnRaisePosEvent(new PosEventArgs(posWork, posMachine, connection.State, connection.Machine, mParserState, connection.RxString));// lastCmd));
                mParserState.changed = false;
            }
            else if (dataField[0].IndexOf("PRB") >= 0)                // Probe message with coordinates // [PRB:-155.000,-160.000,-28.208:1]
            {
                if (countPreventEvent == 0)
                    connection.State = GrblState.probe;
                posProbeOld = posProbe;
                Grbl.GetPosition(connection.PortNumber, "PRB:" + dataField[1], ref posProbe);  // get numbers from string
                gcodeVariable["PRBX"] = posProbe.X; gcodeVariable["PRBY"] = posProbe.Y; gcodeVariable["PRBZ"] = posProbe.Z;
                gcodeVariable["PRDX"] = posProbe.X - posProbeOld.X; gcodeVariable["PRDY"] = posProbe.Y - posProbeOld.Y; gcodeVariable["PRDZ"] = posProbe.Z - posProbeOld.Z;

                if (countPreventEvent == 0)   // (connection.PortNumber == 1)
                {
                    OnRaisePosEvent(new PosEventArgs(posWork, posMachine, connection.State, connection.Machine, mParserState, connection.RxString));// lastCmd));
                    mParserState.changed = false;
                }
            }

            else if (dataField[0].IndexOf("MSG") >= 0) //[MSG:Pgm End]
            {
                Grbl.GetOtherFeedbackMessage(dataField);
            }
            // [VER:], [AXS:] and [OPT:]: Indicates build info data from a $I user query. 
            // https://github.com/fra589/grbl-Mega-5X/wiki/grbl-Mega-5X-v1.2-interface#feedback-messages
            else if (dataField[0].IndexOf("VER") >= 0)
            {
                Grbl.GetOtherFeedbackMessage(dataField);
                Logger.Info("Feedback> {0} ", connection.RxString);
            }
            else if (dataField[0].IndexOf("OPT") >= 0)
            {
                Grbl.GetOtherFeedbackMessage(dataField);
                Logger.Info("Feedback> {0} ", connection.RxString);
            }
            else if (dataField[0].IndexOf("AXS") >= 0)
            {
                Grbl.GetOtherFeedbackMessage(dataField);
                Logger.Info("Feedback> {0} ", connection.RxString);
            }
            else if (dataField[0].IndexOf("echo") >= 0)
            {
                if (logStreamData)
                {
                    string echo = dataField[1];
                    if (dataField.Length <= 1)
                    { echo = connection.RxString; }
                    System.IO.File.AppendAllText(Datapath.LogFiles + "\\" + logFileEcho, echo.Trim() + "\r\n");
                }
            }
        }

        /***** process [ALARM... *****/
        private void ProcessGrblAlarmMessage(string rxStringTmp)
        {
            waitForOk = false;
            waitForIdle = false;
            connection.LastError = "";
            lastMessage = string.Format("grbl ALARM '{0}' {1}", rxStringTmp, Grbl.GetAlarmDescription(rxStringTmp));
            Logger.Warn("⚠ Ser:{0}  {1}", connection.PortNumber, lastMessage);
            connection.Log("\r\n!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!");
            connection.Log(string.Format("< {0} \t{1}", rxStringTmp, Grbl.GetAlarmDescription(rxStringTmp)));
            connection.LastError = rxStringTmp + " " + Grbl.GetAlarmDescription(rxStringTmp) + "\r\n";
            ResetStreaming();   // ALARM
            if (connection.PortNumber == 1)
                Grbl.lastMessage = connection.LastError;
            IsHeightProbing = false;
            connection.State = GrblState.alarm;
            if (connection.PortNumber == 1)
            {
                Grbl.lastMessage = lastMessage;
            }
            OnRaisePosEvent(new PosEventArgs(posWork, posMachine, connection.State, connection.Machine, mParserState, rxStringTmp));// lastCmd));

            mParserState.changed = false;
            connection.RequestAttention();

        }

        /***** process [ERROR... *****/
        private void ProcessGrblErrorMessage(string rxStringTmp)
        {
            waitForOk = false;
            waitForIdle = false;
            string errNr = Grbl.GetMsgNr(rxStringTmp);
            //   string errTxt = grbl.getErrorDescription(rxStringTmp);
            lastMessage = string.Format("grbl ERROR '{0}' {1}", rxStringTmp, Grbl.GetErrorDescription(rxStringTmp));
            connection.LastError = rxStringTmp + " " + Grbl.GetErrorDescription(rxStringTmp) + "\r\n";
            if (connection.PortNumber == 1)
                Grbl.lastMessage = connection.LastError;

            Logger.Warn("⚠ Ser:{0}  {1}", connection.PortNumber, lastMessage);
            connection.Log("\r\n!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!");
            connection.Log(string.Format("< {0} \t{1}", rxStringTmp, Grbl.GetErrorDescription(rxStringTmp)));
            connection.RequestAttention();


            streamingStateNow = GrblStreaming.error;
            if (isStreaming)
            {
                Logger.Warn("⚠ Last RX '{0}'  BufferFree:{1,3}  Index:{2,3}  max:{3,3}  lineNr:{4}", sendBuffer.GetConfirmedLine(), grblBufferFree, sendBuffer.IndexConfirmed, sendBuffer.Count, (sendBuffer.GetConfirmedLineNr() + 1));
                connection.Log(string.Format("! Last processed '{0}'  line-Nr:{1}", sendBuffer.GetConfirmedLine(), (sendBuffer.GetConfirmedLineNr() + 1)));
                SendStreamEvent(streamingStateNow);         // processGrblErrorMessage

                if (Grbl.lastErrorNr == 9)  // G-code locked out during alarm or jog state -> stop streaming
                {
                    connection.Log(string.Format("⚠⚠⚠\nPress $X to 'Kill Alarm'! Stop streaming now.\n⚠⚠⚠"));
                    StopStreaming(true);
                }
                else
                { connection.Log(string.Format("Try to continue, err-count:{0}", ++countGrblError)); }
            }

            lock (receiveDataLock)  // error appears instead of ok, keep counting characters
            {
                grblBufferFree += sendBuffer.LengthConfirmed() + 1;
                if (!grblCharacterCounting)
                    grblBufferFree = Grbl.RX_BUFFER_SIZE;
                sendBuffer.LineWasReceived();
            }

            OnRaisePosEvent(new PosEventArgs(posWork, posMachine, connection.State, connection.Machine, mParserState, rxStringTmp));// lastCmd));

            if (errNr == "33")
            { RealtimeCommand((byte)'!'); }
            return;
        }

        /***** process $$ *****/
        private void ProcessGrblUserQuery(string rxStringTmp)	// see also FeedBackSettings
        {
            timerSerial.Interval = Grbl.pollInterval;
            countMissingStatusReport = (int)(10000 / timerSerial.Interval);

            try
            {
                string[] splt = rxStringTmp.Split('=');     // $123=456
                if (splt[0].Length < 2)
                    return;
                if (connection.PortNumber != 1)
                    return;

                string key = splt[0].Substring(1);
                string val = splt[1];
                if (val.Contains('('))
                    val = val.Substring(0, val.IndexOf('('));

                if (int.TryParse(key, out int id))
                {
                    if (!IsGrblVers0)
                    {
                        string msgNr = key.Trim();      //splt[0]
                        if (countPreventOutput == 0)
                            connection.Log(string.Format("< {0} ({1})", rxStringTmp.PadRight(14, ' '), Grbl.GetSettingDescription(msgNr)));   // output $$ response
                        if (id == 32)
                        {
                            if (val.IndexOf("1") >= 0)      // splt[1]
                                IsLasermode = true;
                            else
                                IsLasermode = false;
                            OnRaiseStreamEvent(new StreamEventArgs(0, 0, 0, 0, GrblStreaming.lasermode));
                        }
                    }
                    else
                        connection.Log(string.Format("< {0}", rxStringTmp));

                    GRBLSettings.Add(rxStringTmp);
                    Grbl.Settings.Add(rxStringTmp);
                    Grbl.SetSettings(id, val);              // splt[1]
                    OnRaiseStreamEvent(new StreamEventArgs(id, 0, 0, 0, GrblStreaming.setting));
                }
                else
                    connection.Log(string.Format("!< {0}", rxStringTmp));
            }
            catch (Exception err)
            { Logger.Error(err, "ProcessGrblUserQuery rx:'{0}' ", rxStringTmp); }
        }

        #endregion

        #region send

        /***** Send real time command immediately *****/
        public void RealtimeCommand(byte cmd)
        {
            var dataArray = new byte[] { Convert.ToByte(cmd) };
            if (dataArray.Length > 0)// && !blockSend)
                SerialPortDataSend(dataArray, 0, 1);
            connection.Log("> '0x" + cmd.ToString("X") + "' " + Grbl.GetRealtimeDescription(cmd));
            if ((cmd == 0x85) && !(isStreaming && !isStreamingPause))                   //  Jog Cancel
            {
                sendBuffer.Clear();     // RealtimeCommand = jog cancel
                grblBufferFree = grblBufferSize;
            }
        }

        /**********************************************************************************
         * requestSend FillToolListElements up send buffer, called by main-prog for single commands or by preProcessStreaming
         * or called by preProcessStreaming to stream GCode data
         * requestSend -> processSend -> sendLine
         **********************************************************************************/
        public bool RequestSend(string data)
        { return RequestSend(data, false); }
        public bool RequestSend(string data, bool keepComments)
        { return RequestSend(data, 0, keepComments); }
        public bool RequestSend(string data, int lineNr, bool keepComments)
        {
            if (!string.IsNullOrEmpty(data))
            {
                if ((isStreamingRequestPause) && (connection.State == GrblState.run))
                {
                    connection.Log("!!! Command blocked - wait for IDLE " + data);
                    Logger.Info("requestSend waitForIdle:{0}", waitForIdle);
                    Logger.Info("requestSend infoStream:{0}", ListInfoStream());
                    Logger.Info("requestSend infoSend:  {0}", ListInfoSend());
                }
                else
                {
                    if (data.StartsWith("(^"))
                        keepComments = false;

                    if (keepComments && data.StartsWith("("))       	// just print comment
                    {
                        connection.Log("*** " + data);
                        return true;
                    }

                    var tmp = CleanUpCodeLine(data, keepComments);
                    if ((!string.IsNullOrEmpty(tmp)) && (!tmp.StartsWith(";")))  //(tmp[0] != ';'))    // trim lines and remove all empty lines and comment lines
                    {
                        if (tmp == "$#") { countPreventEvent = 5; }                 // no response echo for parser state
                        if (tmp == "$H") { isHoming = true; connection.Log("Homing"); Logger.Info("requestSend Start Homing"); }

                        if (tmp == "$X")
                        {
                            SerialPortDataSend(tmp + lineEndTXgrbl);
                            return IsConnectedToGrbl();
                        }
                        lock (sendDataLock)
                        { sendBuffer.Add(tmp, lineNr); }

                        ProcessSend();          // RequestSend
                        if (IsConnectedToGrbl())
                            FeedBackSettings(tmp);
                    }
                }
            }
            return IsConnectedToGrbl();
        }

        /*******************************************************
         * cleanUpCodeLine
         * remove unneccessary chars but keep keywords
         * called from requestSend() 
         *******************************************************/
        private string CleanUpCodeLine(string data, bool keepComments = false)
        {
            if (data == null)
                return "";

            var line = data.Replace("\r", "").Replace("\n", "");  //remove CR LF
                                                                  //            line = line.Replace("\n", "");      //remove LF
            if (!keepComments)
            {
                var orig = line;
                int start = orig.IndexOf('(');
                int end = orig.LastIndexOf(')');
                if (start >= 0) line = orig.Substring(0, start);    // get line without comment
                if (end > start) line += orig.Substring(end + 1);
                line = line.ToUpper();                              //all uppercase

                // extract GCode for 2nd / 3rd COM Port
                if ((start >= 0) && (end > start))  // send data to 2nd COM-Port
                {
                    var cmt = orig.Substring(start, end - start + 1);
                    if ((cmt.IndexOf("(^2") >= 0) || (cmt.IndexOf("(^3") >= 0) || (cmt.IndexOf("($") == 0))
                    {
                        line += cmt;                // keep 2nd / 3rd COM port data for further use
                    }
                    if (cmt.Contains("(SKIP M30)"))
                    { skipM30 = true; connection.Log("Skip M30"); }
                }
            }
            else
            {
                var orig = line;
                int start = orig.IndexOf('(');
                if (start > 1)
                {
                    line = orig.Substring(0, start).ToUpper();
                    line += orig.Substring(start);
                }
                else
                    line = line.ToUpper();                              //all uppercase
            }

            line = line.TrimEnd(';', ' ');
            line = line.Trim();
            return line;
        }

        /*******************************************************
         * feedBackSettings
         * called from requestSend() to notify main GUI
         *******************************************************/
        private void FeedBackSettings(string tmp)
        {
            if (!isStreaming || isStreamingPause)
            {
                if (string.IsNullOrEmpty(tmp))
                    return;
                if (connection.PortNumber != 1)
                    return;
                if (tmp.IndexOf("$") >= 0)
                {
                    try
                    {
                        string[] splt = tmp.Split('=');     // $123=456
                        if (splt.Length < 2)
                            return;
                        if (splt[0].Length < 2)
                            return;

                        string key = splt[0].Substring(1);
                        string val = splt[1];
                        if (val.Contains('('))
                            val = val.Substring(0, val.IndexOf('('));

                        connection.SettingsReadStarted();
                        if (int.TryParse(key, out int id))
                        {
                            if (id == 32)
                            {
                                if (val.IndexOf("1") >= 0)
                                    IsLasermode = true;
                                else
                                    IsLasermode = false;
                                OnRaiseStreamEvent(new StreamEventArgs(0, 0, 0, 0, GrblStreaming.lasermode));
                            }
                            Grbl.SetSettings(id, val);
                            OnRaiseStreamEvent(new StreamEventArgs(id, 0, 0, 0, GrblStreaming.setting));
                        }
                    }
                    catch (Exception err)
                    { Logger.Error(err, "FeedBackSettings txt:'{0}' ", tmp); }
                }
            }
        }

        /*********************************************************************
         * processSend 
         * send data if GRBL-buffer is ready to take new data
         * called by timer
         * take care of keywords
         *********************************************************************/
        // https://github.com/gnea/grbl/wiki/Grbl-v1.1-Interface#eeprom-issues
        private readonly string[] eeprom1 = { "G54", "G55", "G56", "G57", "G58", "G59" };
        private readonly string[] eeprom2 = { "G10", "G28", "G30" };
        public void ProcessSend()
        {
            // Logger.Trace("processSend grblBufferFree:{0}  waitForIdle:{1}", grblBufferFree, waitForIdle);
            // OkToSend = grblBufferFree >= buffer[sent].Length + 1

            bool isConnected = IsConnectedToGrbl(); // reduce polling serial com
            while (sendBuffer.OkToSend(grblBufferFree) && (!waitForIdle))		//((sent < buffer.Count) && (bufferSize >= (buffer[sent].Length + 1)));}
            {
                var line = sendBuffer.GetSentLine();

                bool replaced = false;
                #region replace
                if (!isStreaming)       // check tool change coordinates
                {
                    if (line.Contains("#T"))
                    { }
                    else if (line.Contains("$T"))
                    { }
                    else if (line.Contains('T'))
                    {
                        int cmdTNr = Gcode.GetCodeNrFromGCode('T', line);
                        if (cmdTNr >= 0)
                        {
                            //                    ToolList.Init(" (ProcessSend)");       // FillToolListElements structure
                            SetToolChangeCoordinates(cmdTNr, line);
                            // save actual tool info as last tool info
                            gcodeVariable["TOLN"] = gcodeVariable["TOAN"];
                            gcodeVariable["TOLX"] = gcodeVariable["TOAX"];
                            gcodeVariable["TOLY"] = gcodeVariable["TOAY"];
                            gcodeVariable["TOLZ"] = gcodeVariable["TOAZ"];
                            gcodeVariable["TOLA"] = gcodeVariable["TOAA"];
                        }
                    }
                }
                if (line.Contains('#'))                      // check if variable neededs to be replaced
                {
                    line = InsertVariable(line);
                    replaced = true;
                }

                #endregion
                if ((!waitForOk) || (connection.State == GrblState.alarm))    // (!waitForIdle) ||
                {
                    if (replaced)
                        sendBuffer.SetSentLine(line);
                    if (isConnected || Grbl.grblSimulate)
                    {
                        // Delay "IDLE" to give the controler a chance to switch to "RUN"
                        // as long as delayed, do nothing
                        if ((countPreventIdle > 0) || (countPreventIdle2nd > 0))
                        { break; }
                        // If connected and command is for 2nd grbl						
                        if (useSerial2 && (connection.PortNumber == 1) && line.Contains("(^2"))// && (connection.State == grblState.idle))
                        {
                            serial2Busy = true;                 // avoid further copy from streamingBuffer to sendBuffer
                            if (connection.State != GrblState.idle)	// only send if 1st grbl is IDLE
                                break;
                            if (grblBufferFree < (Grbl.RX_BUFFER_SIZE - 1))	//  added 2021-04-07 
                                break;

                            lock (sendDataLock)
                            {
                                SendTo2ndGrbl(line);			// send to 2nd grbl
                                sendBuffer.LineWasSent();		// mark as sent
                                sendBuffer.LineWasReceived();   // mark as received, because will not get 'ok'
                            }
                            countPreventIdle = (int)(1000 / timerSerial.Interval); // wait 1 sec, give 2nd grbl a chance to change from IDLE to run
                            serial2Busy = false;
                        }
                        // If connected and command is for 3rd serial com 					
                        if (useSerial3 && (connection.PortNumber == 1) && line.Contains("(^3"))// && (connection.State == grblState.idle))
                        {
                            serial3Busy = true;                 // avoid further copy from streamingBuffer to sendBuffer
                            if (connection.State != GrblState.idle)	// only send if 1st grbl is IDLE
                                break;
                            Logger.Trace("process 3rd BufferFree:{0}  BufferSize:{1}  BufferState:{2}  lineNr:{3}  line:{4}", grblBufferFree, Grbl.RX_BUFFER_SIZE, connection.Machine.Bf, sendBuffer.LineNr, line);
                            if (grblBufferFree < (Grbl.RX_BUFFER_SIZE - 1)) //  added 2021-04-07 
                            {
                                if (useSerial3LastBufferFree != grblBufferFree) // any progress? - yes:
                                {
                                    useSerial3LastBufferFree = grblBufferFree;  // new reference
                                    useSerial3LastBufferFreeSame = 0;           // reset counter 2022-02-14
                                }
                                else
                                { useSerial3LastBufferFreeSame++; }         // no progress

                                if (useSerial3LastBufferFreeSame > 10)          // assume miscounting
                                {
                                    useSerial3LastBufferFreeSame = 0;
                                    Logger.Warn("use 3rd: no progress in increasing BufferFree ({0}) -> set BufferFree to BufferSize ({1}) to force continuation", grblBufferFree, Grbl.RX_BUFFER_SIZE);
                                    grblBufferFree = Grbl.RX_BUFFER_SIZE;   // reset buffer - must be empty
                                }
                                else
                                    break;
                            }
                            lock (sendDataLock)
                            {
                                SendTo3rdCOM(line);			    // send to 3rd serial
                                sendBuffer.LineWasSent();		// mark as sent
                                sendBuffer.LineWasReceived();   // mark as received, because will not get 'ok'
                            }
                            countPreventIdle = (int)(1000 / timerSerial.Interval); // wait 1 sec, give 3rd com a chance to change from IDLE to busy
                            serial3Busy = false;
                        }
                        // If one grbl, or 2 grbl and command is for 1st						
                        else if (ExternalCOMReady() && (countPreventIdle <= 0))
                        {
                            lock (sendDataLock)
                            {
                                line = sendBuffer.GetSentLine();    // needed?
                                int sendLength = (line.Length + 1);
                                if (line.StartsWith("$J"))          // sort out jog command
                                { }
                                else if (line.StartsWith("$"))
                                {
                                    if (!((connection.State == GrblState.idle) || (connection.State == GrblState.check)))	// only send if 1st grbl is IDLE
                                        break;
                                }
                                if (isConnected && (grblBufferFree >= sendLength) && (line != "OV") && (!waitForOk))// && !blockSend)
                                {
                                    /***** Send data to 1st grbl *****************************/
                                    if (SerialPortDataSend(line + lineEndTXgrbl))         // grbl accepts '\n' or '\r'			
                                    {
                                        grblBufferFree -= sendLength;
                                        if (!grblCharacterCounting)
                                            grblBufferFree = 0;
                                        sendBuffer.LineWasSent();       // RX in 189
                                        if (logTransmit || connection.ShowStatusReport1 || connection.ShowStatusReport) Logger.Trace("s{0} TX:{1,-20} length:{2,2}  BufferFree:{3,3}  Index:{4,3}  max:{5,3}  lineNr:{6}", connection.PortNumber, "'" + line + "'", sendLength, grblBufferFree, sendBuffer.IndexSent, sendBuffer.Count, sendBuffer.GetSentLineNr());
                                    }
                                    else
                                        break;  // SerialPortDataSend was not successful
                                    /***** Send data to 1st grbl end *************************/
                                }
                                else
                                    break;
                            }

                            if (!IsHeightProbing && (!(isStreaming && !isStreamingPause)))// || (connection.ShowStatusReport1 || connection.ShowStatusReport))
                            {
                                if (!(connection.ShowStatusReport1 || connection.ShowStatusReport || (countPreventOutput > 0)))
                                    connection.Log(string.Format("> {0}", line));     //if not in transfer log the txLine
                            }
                            if (connection.ShowStatusReport1 || connection.ShowStatusReport)
                            { connection.Log(string.Format("TX> {0,-30} {1,2} {2,3}  line-Nr:{3}", line, line.Length, grblBufferFree, (sendBuffer.GetSentLineNr() + 1))); }


                            //https://github.com/gnea/grbl/wiki/Grbl-v1.1-Interface#eeprom-issues				
                            for (int i = 0; i < eeprom1.Length; i++)           // wait for IDLE beacuse of EEPROM access
                            {
                                if (line.IndexOf(eeprom1[i]) >= 0)          // is eeprom command?
                                {  // waitForOk = true;
                                   //  countPreventWaitForOkLock = 5;
                                    if (logTransmit) Logger.Trace("EEPROM1 wait for ok {0}", grblBufferFree);
                                    //    return;
                                    break;
                                }
                            }
                            for (int i = 0; i < eeprom2.Length; i++)        // wait for IDLE beacuse of EEPROM access
                            {
                                if (line.IndexOf(eeprom2[i]) >= 0)          // is eeprom command?
                                {   //waitForOk = true;
                                    //countPreventWaitForOkLock = 5;
                                    if (logTransmit) Logger.Trace("EEPROM2 wait for ok {0}", grblBufferFree);
                                    //  return;
                                    break;
                                }
                            }

                            lastSentToCOM.Enqueue(line);
                            if (lastSentToCOM.Count > 10)
                                lastSentToCOM.Dequeue();            // store last sent commands via COM for error analysis

                            // wait 1 sec, give 1st grbl a chance to change from IDLE
                            //                   if (useSerial2 || useSerial3)
                            //                      countPreventIdle2nd = (int)(1000/timerSerial.Interval); // wait 1 sec
                        }
                        if ((useSerial2 && (_serial_form2.connection.State != GrblState.idle))
                            || (useSerial3 && _serial_form3.Busy))
                        { break; }
                    }
                    else
                    {
                        connection.Log(line + " !!! Port is closed !!! ");
                        ResetStreaming();   // ALARM
                        break;
                    }

                    if (line == "($PROBE)")
                    { waitForIdle = true; waitForOk = true; externalProbe = true; grblStateLast = GrblState.unknown; countPreventIdle = 0; }
                }
            }   // while
        }

        private void SendTo2ndGrbl(string line)
        {
            if ((_serial_form2 != null) && (_serial_form2.SerialPortOpen))
            {
                int start = line.IndexOf('(');
                int end = line.IndexOf(')');		// find 1st index to avoid sending real comment - old: line.LastIndexOf(')');
                if ((start >= 0) && (end > start))  // send data to 2nd COM-Port
                {
                    var cmt = line.Substring(start, end - start + 1);

                    string txt = cmt.Substring(start + 3, cmt.Length - 4).Trim();
                    if (log2ndGrbl) Logger.Trace("processSend 2nd '{0}' ", txt);
                    if (logTransmit || connection.ShowStatusReport1 || connection.ShowStatusReport) Logger.Trace("s{0} TX '{1,-20}'   lineNr:{2}", connection.PortNumber, line, sendBuffer.GetSentLineNr());
                    _serial_form2.RequestSend(txt);
                }
            }
        }
        private void SendTo3rdCOM(string line)
        {
            if ((_serial_form3 != null) && (_serial_form3.SerialPortOpen))
            {
                int start = line.IndexOf('(');
                int end = line.IndexOf(')');		// find 1st index to avoid sending real comment - old: line.LastIndexOf(')');
                if ((start >= 0) && (end > start))  // send data to 2nd COM-Port
                {
                    var cmt = line.Substring(start, end - start + 1);

                    string txt = cmt.Substring(start + 3, cmt.Length - 4).Trim();
                    if (log3rdCOM) Logger.Trace("processSend 3rd '{0}' ", txt);
                    if (logTransmit || connection.ShowStatusReport1 || connection.ShowStatusReport) Logger.Trace("s{0} TX '{1,-20}'   lineNr:{2}", connection.PortNumber, line, sendBuffer.GetSentLineNr());
                    _serial_form3.SerialPortDataSend(txt);
                }
            }
        }

        /*********************************************************************
         * sendLine - now really send data to Arduino
         * called from processSend()
         *********************************************************************/
        private void SendLine(string data)
        {
            try
            {
                if (connection.IsMarlin)
                    SerialPortDataSend(data + lineEndTXmarlin);         // sendLine single command
                else
                    SerialPortDataSend(data + lineEndTXgrbl);         // sendLine single command

                if (!IsHeightProbing && (!(isStreaming && !isStreamingPause)))// || (connection.ShowStatusReport1 || connection.ShowStatusReport))
                {
                    if (!(connection.ShowStatusReport1 || connection.ShowStatusReport || (countPreventOutput > 0)))
                        connection.Log(string.Format("> {0}", data));     // if not in transfer log the txLine
                }
            }
            catch (Exception err)
            {
                Logger.Error(err, "Ser:{0} -sendLine-", connection.PortNumber);
                if (!Grbl.grblSimulate)
                    LogError("! Sending line", err);
                UpdateControls();
            }
            if (logTransmit) Logger.Trace("Ser:{0} TX '{1}'", connection.PortNumber, data);
        }
        #endregion

        /*********************************************************************
         *   - replace variable e.g. '#WACX' by real value
         * called from processSend()
         *********************************************************************/
        private string InsertVariable(string line)
        {
            int pos, posold = 0;
            //    double myvalueDouble;
            string myvalueString;
            string myvar, mykey;
            int pcmt = line.IndexOf('(');
            if (pcmt < 0) { pcmt = 1000; }
            int safetyExit = 6;
            if (line.Length >= 5)        // min length needed to be replaceable: x#TOLX
            {
                do
                {
                    pos = line.IndexOf('#', posold);                // not found, pos = -1
                    if ((pos >= 0) && (pos < pcmt))                  // don*t care about '#' inside a comment
                    {
                        if (pos <= (line.Length - 5))               // max pos exceeded?
                        {
                            myvalueString = "";
                            myvar = line.Substring(pos, 5);
                            mykey = myvar.Substring(1);                         // get variable

                            SetToolChangeCommand();
                            if (gcodeVariable.ContainsKey(mykey))               // find value in gcode
                            { myvalueString = string.Format("{0:0.000}", gcodeVariable[mykey]).Replace(",", "."); }
                            else if (gcodeVariableString.ContainsKey(mykey))               // find value in gcode
                            { myvalueString = gcodeVariableString[mykey]; }
                            else if (GuiVariables.variable.ContainsKey(mykey))  // find value in gui
                            { myvalueString = string.Format("{0:0.000}", GuiVariables.variable[mykey]).Replace(",", "."); }
                            else
                            {
                                line += " (" + mykey + " not found)";
                                connection.Log("< replace NOK " + mykey + " = " + myvalueString);
                                Logger.Error("InsertVariable '{0}' not found in '{1}'", mykey, line);
                            }

                            if (connection.ShowStatusReport1 || connection.ShowStatusReport)
                            { connection.Log("< replace " + mykey + " = " + myvalueString); }

                            line = line.Replace(myvar, myvalueString);// string.Format("{0:0.000}", myvalueDouble));
                            Logger.Trace("⚠⚠⚠ InsertVariable var:{0}  value:{1} in line:{2}", mykey, myvalueString, line);
                        }
                        else
                        {
                            Logger.Error("⚠⚠⚠ InsertVariable pos:{0} string is too short in '{1}'", pos, line); pos = -1;
                            connection.Log("< replacement NOK, send " + line);
                        }
                    }
                    posold = pos + 5;
                } while ((pos > 0) && (safetyExit-- > 0));
            }
            return line.Replace(',', '.');
        }

        public void UpdateGrblBufferSettings()
        {
            if (!Properties.Settings.Default.grblBufferAutomatic)
                Grbl.RX_BUFFER_SIZE = (int)Properties.Settings.Default.grblBufferSize;
            grblBufferSize = Grbl.RX_BUFFER_SIZE;  //rx bufer size of grbl on arduino 127
            grblBufferFree = Grbl.RX_BUFFER_SIZE;
            timerSerial.Interval = Grbl.pollInterval;
            countMissingStatusReport = (int)(10000 / timerSerial.Interval);
        }

        private void ResetVariables(bool resetToolCoord = false)
        {
            Logger.Trace("resetVariables  keep last tool:{0}", resetToolCoord);
            double toln = 0, tolx = 0, toly = 0, tolz = 0, tola = 0;
            if (!resetToolCoord)    // try to keep last tool informations
            {
                if (gcodeVariable.ContainsKey("TOLN")) { toln = gcodeVariable["TOLN"]; }
                if (gcodeVariable.ContainsKey("TOLX")) { tolx = gcodeVariable["TOLX"]; }
                if (gcodeVariable.ContainsKey("TOLY")) { toly = gcodeVariable["TOLY"]; }
                if (gcodeVariable.ContainsKey("TOLZ")) { tolz = gcodeVariable["TOLZ"]; }
                if (gcodeVariable.ContainsKey("TOLY")) { tola = gcodeVariable["TOLA"]; }
            }

            gcodeVariable.Clear();
            gcodeVariable.Add("PRBX", 0.0); // Probing coordinates
            gcodeVariable.Add("PRBY", 0.0);
            gcodeVariable.Add("PRBZ", 0.0);
            gcodeVariable.Add("PRDX", 0.0); // Probing delta coordinates
            gcodeVariable.Add("PRDY", 0.0); // delta = actual - last
            gcodeVariable.Add("PRDZ", 0.0);
            gcodeVariable.Add("MACX", 0.0); // actual Machine coordinates
            gcodeVariable.Add("MACY", 0.0);
            gcodeVariable.Add("MACZ", 0.0);
            gcodeVariable.Add("WACX", 0.0); // actual Work coordinates
            gcodeVariable.Add("WACY", 0.0);
            gcodeVariable.Add("WACZ", 0.0);
            gcodeVariable.Add("MLAX", 0.0); // last Machine coordinates (before break)
            gcodeVariable.Add("MLAY", 0.0);
            gcodeVariable.Add("MLAZ", 0.0);
            gcodeVariable.Add("WLAX", 0.0); // last Work coordinates (before break)
            gcodeVariable.Add("WLAY", 0.0);
            gcodeVariable.Add("WLAZ", 0.0);
            gcodeVariable.Add("TOAN", 0.0); // Tool Actual Number
            gcodeVariable.Add("TOAX", 0.0); // Tool change position
            gcodeVariable.Add("TOAY", 0.0);
            gcodeVariable.Add("TOAZ", 0.0);
            gcodeVariable.Add("TOAA", 0.0);

            gcodeVariable.Add("TOLN", toln); // Tool Last Number
            gcodeVariable.Add("TOLX", tolx); // Tool change position
            gcodeVariable.Add("TOLY", toly);
            gcodeVariable.Add("TOLZ", tolz);
            gcodeVariable.Add("TOLA", tola);

            if (resetToolCoord)
                SetToolChangeCoordinates(1);    // 2026-07-28 init with tool nr 1
            SetToolChangeCommand();
        }
        private void SaveLastPos()
        {
            if (connection.PortNumber == 1)
            {
                connection.Log("\r[Save last pos.: " + posWork.Print(false, (Grbl.axisCount > 3)) + "]");    // print in single lines
                Properties.Settings.Default.grblLastOffsetX = Math.Round(posWork.X, 3);
                Properties.Settings.Default.grblLastOffsetY = Math.Round(posWork.Y, 3);
                Properties.Settings.Default.grblLastOffsetZ = Math.Round(posWork.Z, 3);
                Properties.Settings.Default.grblLastOffsetA = Math.Round(posWork.A, 3);
                Properties.Settings.Default.grblLastOffsetB = Math.Round(posWork.B, 3);
                Properties.Settings.Default.grblLastOffsetC = Math.Round(posWork.C, 3);
                int gNr = mParserState.coord_select;
                gNr = ((gNr >= 54) && (gNr <= 59)) ? gNr : 54;
                Properties.Settings.Default.grblLastOffsetCoord = gNr;    //global.grblParserState.coord_select;
                Properties.Settings.Default.Save();
            }
        }


        /********************************************************************* 
         * Class CodeBuffer:
         * keep Code, track index for sent and received lines
         *********************************************************************/
        private class CodeBuffer
        {
            private List<string> buffer = new List<string>();   // max size = 2147483647
            private List<int> lineNr = new List<int>();
            private int sent = 0;              // actual sent line
            private int confirmed = 0;         // already received line
            private int max = 0;

            private readonly object bufferLock = new object();

            public CodeBuffer()
            {
                buffer = new List<string>();
                lineNr = new List<int>();
                sent = 0;
                confirmed = 0;
                max = 0;
            }
            public List<string> Buffer
            {
                get { return buffer; }
                set { buffer = value; }
            }
            public List<int> LineNr
            {
                get { return lineNr; }
                set { lineNr = value; }
            }
            public int IndexSent
            {
                get { return sent; }
                set { sent = value; }
            }
            public int IndexConfirmed
            {
                get { return confirmed; }
                set { confirmed = value; }
            }
            public int Count
            {
                get { return buffer.Count; }
            }
            public int Capacity
            {
                get { return buffer.Capacity; }
            }
            public int MaxLineNr
            {
                get { return max; }
            }
            public void Clear()
            {
                sent = 0;
                confirmed = 0;
                max = 0;
                lock (bufferLock)
                {
                    buffer.Clear();
                    lineNr.Clear();
                }
            }
            public void Add(string txt)
            {
                lock (bufferLock)
                {
                    buffer.Add(txt);
                    lineNr.Add(0);
                }
                max++;
            }
            public void Add(string txt, int nr)
            {
                lock (bufferLock)
                {
                    buffer.Add(txt);
                    lineNr.Add(nr);
                }
                max = Math.Max(max, nr);
            }
            public bool DeleteLine()	// ReleaseMemory
            {
                if ((buffer.Count > 2) && (sent > 1) && (confirmed == sent))
                {
                    {
                        buffer.RemoveAt(0);
                        lineNr.RemoveAt(0);
                        confirmed--;
                        sent--;
                    }
                    return true;
                }
                return false;
            }
            public bool IsBufferEmpty()
            { return (confirmed == buffer.Count); }

            public int LengthSent()
            {
                if (buffer.Count < 1)
                    return 0;
                if ((sent >= 0) && (sent < buffer.Count))
                    return buffer[sent].Length;
                else
                    return 0;
            }
            public int LengthConfirmed()
            {
                if (buffer.Count < 1)
                    return 0;
                if ((confirmed >= 0) && (confirmed < buffer.Count))
                    return buffer[confirmed].Length;
                else
                    return 0;
            }
            public string GetSentLine()
            {
                if (buffer.Count < 1)
                    return "C0";
                if ((sent >= 0) && (sent < buffer.Count))
                    return buffer[sent];
                else if (sent >= buffer.Count)
                    return "OV";// buffer[buffer.Count-1];
                else
                    return "UR";
            }
            public int GetSentLineNr()
            {
                if (lineNr.Count < 1)
                    return 0;
                else if ((sent >= 0) && (sent < lineNr.Count))
                    return lineNr[sent];
                else if (sent >= lineNr.Count)
                    return lineNr[lineNr.Count - 1];
                else
                    return 0;
            }
            public string GetConfirmedLine(int off = 0)
            {
                if (buffer.Count < 1)
                    return "";
                int tmpIndex = confirmed + off;
                if (tmpIndex < 0)
                    tmpIndex = 0;
                if (tmpIndex < buffer.Count)
                    return buffer[tmpIndex];
                else if (tmpIndex >= buffer.Count)
                    return buffer[buffer.Count - 1];
                else
                    return "";
            }
            public int GetConfirmedLineNr()
            {
                if (lineNr.Count < 1)
                    return 0;
                else if ((confirmed >= 0) && (confirmed < lineNr.Count))
                    return lineNr[confirmed];
                else if (confirmed >= lineNr.Count)
                    return lineNr[lineNr.Count - 1];
                else
                    return 0;
            }
            public void SetSentLine(string txt)
            {
                if ((sent >= 0) && (sent < buffer.Count))
                    buffer[sent] = txt;
            }
            public void LineWasSent()
            { sent++; }
            public void LineWasReceived()
            { confirmed++; }
            public bool OkToSend(int bufferSize)
            {
                if ((buffer == null) || (sent >= buffer.Count) || (sent < 0))
                    return false;
                int blen = buffer[sent].Length + 1;
                return (bufferSize >= blen);
            }
            public int MissingConfirmationLength()
            {
                if ((buffer == null) || (confirmed + 1 >= buffer.Count) || (confirmed < 0))
                    return 0;
                int blen = 0;
                lock (bufferLock)
                {
                    for (int i = confirmed + 1; i < buffer.Count; i++)
                    { blen += buffer[i].Length + 1; }    // length + \r
                }
                return blen;
            }

            public bool Insert(int index, string cmt)
            {
                if ((index >= 0) && (index < buffer.Count))
                {
                    lock (bufferLock)
                    {
                        buffer.Insert(index, cmt);
                        lineNr.Insert(index, 0);
                    }
                    return true;
                }
                return false;
            }
            public bool Insert(int index, string cmt, int nr)
            {
                if ((index >= 0) && (index < buffer.Count))
                {
                    lock (bufferLock)
                    {
                        buffer.Insert(index, cmt);
                        lineNr.Insert(index, nr);
                    }
                    return true;
                }
                return false;
            }

        }
    }
}
