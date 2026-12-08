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

/* 2022-01-09 split file for selection of serial or ethernet
 * 2026-04-09 GUI rework for vers. 1.8.0.0
*/

using System;
using System.IO;
using System.Net.Sockets;
using System.Windows.Forms;

namespace GrblPlotter
{
    public partial class ControlSerialForm : Form        // Form can be loaded twice!!! COM1, COM2
    {

        public bool IsConnectedToGrbl()
        {
            if (!useEthernet) { return serialPort.IsOpen; }
            else { return Connected; }
        }

        /***** ethernet preperations *****/

        private NetworkStream ethernetStream;    // eskiden "Connection" - GrblConnection ile karisiyordu
        private TcpClient ClientEthernet;
        private bool Connected = false;
        //    private bool UseSocket = true;
        private StreamReader reader;
        //     StreamWriter writer;

        public void ConnectToGrbl()
        { ConnectToGrbl(null, null); }
        public void ConnectToGrbl(object sender, EventArgs e)//, bool showMessageBox = true)
        {
            bool showMessageBox = false;	//true;
            connection.RxErrorCount = 0;
            tryDoSerialConnection = true;
            rtbLog.Clear();
            Grbl.isMarlin = connection.IsMarlin = Properties.Settings.Default.ctrlConnectMarlin;
            if (connection.IsMarlin)
                AddToLog("Force connection to Marlin");

            useEthernet = CbEthernetUse.Checked;
            if (!useEthernet)
            {
                AddToLog("\nTry to connect to serial " + cbPort.Text + " @ " + cbBaud.Text);
                EventCollector.SetCommunication("C" + cbPort.Text);
                Application.DoEvents();
                OpenPortSerial();
                if (serialPort.IsOpen)
                {
                    PanelEthernet.Visible = false;
                    CbEthernetUse.Enabled = false;
                    Connected = true;
                    tryDoSerialConnection = false;
                }
            }
            else
            {
                try
                {
                    Logger.Info("==== Connecting to {0}:{1} ====", TbEthernetIP.Text, TbEthernetPort.Text);
                    AddToLog("\nTry to connect via Ethernet - Telnet\nConnect to " + TbEthernetIP.Text + ":" + TbEthernetPort.Text + "\nIf fails, it takes up to 20 sec. to response!");
                    EventCollector.SetCommunication("CEther");
                    connection.PollInterval = 1000;
                    connection.StartPolling();

                    if (int.TryParse(TbEthernetPort.Text, out int port))
                    {

                        // https://docs.microsoft.com/de-de/dotnet/framework/network-programming/asynchronous-client-socket-example
                        //   if (UseSocket)
                        //   { }
                        // Telnet
                        //    else
                        {
                            if ((port >= 0) && (port <= 65535))
                            {
                                BtnOpenPortEthernet.Text = Localization.GetString("serialClose");
                                BtnOpenPortEthernet.Enabled = false;
                                CbEthernetUse.Enabled = false;
                                Application.DoEvents();
                                ClientEthernet = new TcpClient(TbEthernetIP.Text, port);        // Telnet
                                Connected = true;
                                ethernetStream = ClientEthernet.GetStream();
                                tryDoSerialConnection = false;

                                SaveSettings();
                                reader = new StreamReader(ethernetStream, System.Text.Encoding.ASCII);
                                AddToLog("Connect via Ethernet - Telnet " + TbEthernetIP.Text + ":" + TbEthernetPort.Text);

                                ConnectionSucceed("Connect to Ethernet " + TbEthernetIP.Text + ":" + TbEthernetPort.Text);

                                connection.PollInterval = 500;             // timerReload;

                                CbEthernetUse.Enabled = false;
                                BtnOpenPortEthernet.Enabled = true;
                                Application.DoEvents();
                            }
                            else
                            {
                                countMinimizeForm = 0;
                                string msg = string.Format("Port number must be between 0 and 65535: {0}", port);
                                Logger.Error(msg);
                                AddToLog(msg);
                                if (showMessageBox) MessageBox.Show(msg, "Error");
                            }
                        }
                    }
                    else
                    {
                        countMinimizeForm = 0;
                        string msg = string.Format("Port is not a valid number: {0}", TbEthernetPort.Text);
                        Logger.Error(msg);
                        AddToLog(msg);
                        if (showMessageBox) MessageBox.Show(msg, "Error");
                    }
                }
                catch (ArgumentNullException)
                {
                    countMinimizeForm = 0;
                    string msg = "ArgumentNullException - Invalid address or port.\nWrong port? Telnet on esp expects port 23.";
                    Logger.Error(msg);
                    AddToLog(msg);
                    if (showMessageBox) MessageBox.Show(msg, "Error");
                    CbEthernetUse.Enabled = true;
                    BtnOpenPortEthernet.Enabled = true;
                    BtnOpenPortEthernet.Text = Localization.GetString("serialOpen");
                    Connected = false;
                }
                catch (SocketException)
                {
                    countMinimizeForm = 0;
                    string msg = "SocketException - Connection failure.\nWrong port? Telnet on esp expects port 23.";
                    Logger.Error(msg);
                    AddToLog(msg);
                    if (showMessageBox) MessageBox.Show(msg, "Error");
                    CbEthernetUse.Enabled = true;
                    BtnOpenPortEthernet.Enabled = true;
                    BtnOpenPortEthernet.Text = Localization.GetString("serialOpen");
                    Connected = false;
                }
                tryDoSerialConnection = false;
            }
            UpdateControls();
        }

        public void DisconnectFromGrbl(object sender, EventArgs e)
        {
            tryDoSerialConnection = false;
            Connected = false;
            //   reader = null;
            //     writer = null;
            CbEthernetUse.Enabled = true;

            EventCollector.SetCommunication("CDisc");
            useEthernet = CbEthernetUse.Checked;
            if (!useEthernet)
            {
                ClosePortSerial();
                BtnOpenPortSerial.Text = Localization.GetString("serialOpen");
            }
            else
            {
                ethernetLineCarry.Clear();
                if (ethernetStream != null)
                {
                    ethernetStream.Flush();
                    ethernetStream.Close();
                    ethernetStream.Dispose();
                    reader.Close();
                    ClientEthernet.Close();
                    AddToLog("==== Disconnected from Ethernet ====");
                }
                connection.PollInterval = 1000;
                //SaveSettings();
                ethernetStream = null;
                CbEthernetUse.Enabled = true;
                BtnOpenPortEthernet.Enabled = true;
                BtnOpenPortEthernet.Text = Localization.GetString("serialOpen");
            }
            if (connection.PortNumber == 1) { Grbl.isConnected = SerialPortOpen = IsConnectedToGrbl(); }
            connection.OnRaisePosEvent(new PosEventArgs(connection.posWork, connection.posMachine, GrblState.unknown, connection.Machine, connection.mParserState, ""));// lastCmd));
            UpdateControls();
        }

        private void ConnectionSucceed(string msg)
        {
            BtnOpenPortSerial.Text = Localization.GetString("serialClose");  // "Close";
            connection.isDataProcessing = true;
            if (connection.PortNumber == 1)
            {
                Grbl.isConnected = IsConnectedToGrbl();
                Grbl.lastMessage = msg;
                Grbl.Clear();           // reset internal grbl variables
            }

            connection.PollInterval = Grbl.pollInterval;               // timerReload;
            connection.CountMissingStatusReport = (int)(2000 / connection.PollInterval);

            if (Properties.Settings.Default.serialMinimize)
                countMinimizeForm = (int)(2000 / connection.PollInterval);     // minimize window after 3 sec.

            connection.PollingEnabled = true;
            serialPortError = false;

            connection.CountPreventOutput = 0; connection.CountPreventEvent = 0;
            connection.IsHeightProbing = false;
            if (Grbl.grblSimulate)
            {
                Grbl.grblSimulate = false;
                AddToLog("* Stop simulation\r\n");
            }
            GrblReset(false);           // reset controller, don't savePos, wait for reset response

            connection.OnRaisePosEvent(new PosEventArgs(connection.posWork, connection.posMachine, GrblState.unknown, connection.Machine, connection.mParserState, ""));// lastCmd));					
        }

        internal string CurrentEndpointSummary =>
            useEthernet
                ? string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0}:{1}", TbEthernetIP.Text, TbEthernetPort.Text)
                : cbPort.Text;

        internal bool IsUsingEthernet => CbEthernetUse.Checked;

        internal string ConfiguredEthernetIp => TbEthernetIP.Text ?? "";
        internal int ConfiguredEthernetPort => int.TryParse(TbEthernetPort.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int p) ? p : 23;
        internal string ConfiguredSerialPort => cbPort.Text ?? "";
        internal int ConfiguredBaudRate => int.TryParse(cbBaud.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int b) ? b : 115200;

        internal string[] ListAvailablePorts()
        {
            RefreshPorts();
            var ports = System.IO.Ports.SerialPort.GetPortNames();
            Array.Sort(ports, StringComparer.OrdinalIgnoreCase);
            return ports;
        }

        internal bool ConnectSerialDirect(string portName, int baudRate, out string error)
        {
            error = null;
            if (string.IsNullOrWhiteSpace(portName))
            {
                error = "Lütfen geçerli bir USB / COM portu seçin.";
                return false;
            }

            try
            {
                if (IsConnectedToGrbl())
                    DisconnectFromGrbl(null, null);

                CbEthernetUse.Checked = false;
                useEthernet = false;
                cbPort.Text = portName.Trim();
                cbBaud.Text = baudRate.ToString(System.Globalization.CultureInfo.InvariantCulture);

                ConnectToGrbl(null, null);
                if (IsConnectedToGrbl())
                    return true;

                error = string.Format(System.Globalization.CultureInfo.CurrentCulture,
                    "{0} portu açılamadı (başka bir uygulama kullanıyor veya kablo takılı değil).", portName);
                return false;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        internal async System.Threading.Tasks.Task<Tuple<bool, string>> ConnectEthernetAsync(
            string host,
            int port,
            int timeoutMs,
            System.Threading.CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(host))
                return Tuple.Create(false, "IP adresi veya sunucu adı boş olamaz.");
            if (port <= 0 || port > 65535)
                return Tuple.Create(false, "Port numarası 1 ile 65535 arasında olmalıdır.");

            if (IsConnectedToGrbl())
                DisconnectFromGrbl(null, null);

            string cleanHost = host.Trim();
            int effectiveTimeout = Math.Max(500, timeoutMs);
            TcpClient client = new TcpClient();
            tryDoSerialConnection = true;

            try
            {
                var connectTask = client.ConnectAsync(cleanHost, port);
                var delayTask = System.Threading.Tasks.Task.Delay(effectiveTimeout, cancellationToken);
                var completed = await System.Threading.Tasks.Task.WhenAny(connectTask, delayTask).ConfigureAwait(true);

                if (completed != connectTask)
                {
                    try { client.Close(); } catch { }
                    tryDoSerialConnection = false;
                    if (cancellationToken.IsCancellationRequested)
                        return Tuple.Create(false, "Bağlantı isteği iptal edildi.");
                    return Tuple.Create(false, string.Format(System.Globalization.CultureInfo.InvariantCulture,
                        "{0}:{1} adresine {2:0.0} sn içinde ulaşılamadı.", cleanHost, port, effectiveTimeout / 1000.0));
                }

                await connectTask.ConfigureAwait(true); // varsa SocketException firlatir

                CbEthernetUse.Checked = true;
                useEthernet = true;
                TbEthernetIP.Text = cleanHost;
                TbEthernetPort.Text = port.ToString(System.Globalization.CultureInfo.InvariantCulture);

                ClientEthernet = client;
                Connected = true;
                ethernetStream = ClientEthernet.GetStream();
                tryDoSerialConnection = false;

                SaveSettings();
                reader = new StreamReader(ethernetStream, System.Text.Encoding.ASCII);
                AddToLog("Connect via Ethernet - Telnet " + cleanHost + ":" + port.ToString(System.Globalization.CultureInfo.InvariantCulture));
                ConnectionSucceed("Connect to Ethernet " + cleanHost + ":" + port.ToString(System.Globalization.CultureInfo.InvariantCulture));
                connection.PollInterval = 200;
                CbEthernetUse.Enabled = false;
                BtnOpenPortEthernet.Text = Localization.GetString("serialClose");
                BtnOpenPortEthernet.Enabled = true;
                UpdateControls();
                return Tuple.Create(true, (string)null);
            }
            catch (OperationCanceledException)
            {
                try { client.Close(); } catch { }
                tryDoSerialConnection = false;
                return Tuple.Create(false, "Bağlantı isteği iptal edildi.");
            }
            catch (Exception ex)
            {
                try { client.Close(); } catch { }
                tryDoSerialConnection = false;
                Connected = false;
                UpdateControls();
                return Tuple.Create(false, "Ağ bağlantı hatası: " + ex.Message);
            }
        }
    }
}
