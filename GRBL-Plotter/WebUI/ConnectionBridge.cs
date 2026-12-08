/*  Baglanti Penceresi & Baglanti Kapisi koprusu — Faz E.
 *
 *  Operator USB/Seri veya Ag (IP/Telnet) uzerinden kesici-ciziciye baglanir.
 *  TCP baglantisi asenkron + zaman asimli + iptal edilebilir calisir (eski 20 sn
 *  donma tamamen kalkti). Onizleme -> Calistir gecisinde makine bagli degilse
 *  "Baglanti Kapisi" devreye girer ve baglanti saglaninca otomatik gecis yapar.
 */

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Ports;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace GrblPlotter.WebUI
{
    internal interface IConnectionBackend
    {
        bool IsConnected { get; }
        bool UseEthernet { get; }
        string EndpointSummary { get; }
        string SerialPortName { get; }
        int BaudRate { get; }
        string EthernetIp { get; }
        int EthernetPort { get; }
        string MachineStateLabel { get; }
        string[] ListPorts();
        bool ConnectSerial(string portName, int baudRate, out string error);
        Task<Tuple<bool, string>> ConnectEthernetAsync(string host, int port, int timeoutMs, CancellationToken cancellationToken);
        Task<string> ScanForGrblPortAsync(int baudRate, CancellationToken cancellationToken);
        void Disconnect();
    }

    internal sealed class SerialFormConnectionBackend : IConnectionBackend
    {
        private readonly Func<ControlSerialForm> formGetter;

        public SerialFormConnectionBackend(Func<ControlSerialForm> serialFormGetter)
        {
            formGetter = serialFormGetter ?? throw new ArgumentNullException(nameof(serialFormGetter));
        }

        private ControlSerialForm Form => formGetter();

        public bool IsConnected => Form != null ? Form.IsConnectedToGrbl() : Grbl.isConnected;
        public bool UseEthernet => Form != null && Form.IsUsingEthernet;
        public string EndpointSummary => Form != null ? Form.CurrentEndpointSummary : (Properties.Settings.Default.serialPort1 ?? "");
        public string SerialPortName => Form != null ? Form.ConfiguredSerialPort : (Properties.Settings.Default.serialPort1 ?? "COM3");
        public int BaudRate => Form != null ? Form.ConfiguredBaudRate : 115200;
        public string EthernetIp => Form != null ? Form.ConfiguredEthernetIp : (Properties.Settings.Default.serialEthernetIP1 ?? "192.168.1.100");
        public int EthernetPort => Form != null ? Form.ConfiguredEthernetPort : Properties.Settings.Default.serialEthernetPort1;
        public string MachineStateLabel => StateNames.Label(Grbl.Status);

        public string[] ListPorts()
        {
            if (Form != null) return Form.ListAvailablePorts();
            string[] ports = SerialPort.GetPortNames();
            Array.Sort(ports, StringComparer.OrdinalIgnoreCase);
            return ports;
        }

        public bool ConnectSerial(string portName, int baudRate, out string error)
        {
            if (Form == null)
            {
                error = "Seri port denetleyicisi henüz hazır değil.";
                return false;
            }
            return Form.ConnectSerialDirect(portName, baudRate, out error);
        }

        public Task<Tuple<bool, string>> ConnectEthernetAsync(string host, int port, int timeoutMs, CancellationToken cancellationToken)
        {
            if (Form == null)
                return Task.FromResult(Tuple.Create(false, "Ağ denetleyicisi henüz hazır değil."));
            return Form.ConnectEthernetAsync(host, port, timeoutMs, cancellationToken);
        }

        public async Task<string> ScanForGrblPortAsync(int baudRate, CancellationToken cancellationToken)
        {
            string[] ports = ListPorts();
            foreach (string port in ports)
            {
                cancellationToken.ThrowIfCancellationRequested();
                bool matched = await Task.Run(() => ProbeSinglePort(port, baudRate), cancellationToken).ConfigureAwait(true);
                if (matched) return port;
            }
            return "";
        }

        private static bool ProbeSinglePort(string portName, int baudRate)
        {
            try
            {
                using (var sp = new SerialPort(portName, baudRate, Parity.None, 8, StopBits.One))
                {
                    sp.ReadTimeout = 350;
                    sp.WriteTimeout = 350;
                    sp.DtrEnable = true;
                    sp.Open();
                    sp.Write("?\n");
                    Thread.Sleep(250);
                    string rx = sp.ReadExisting() ?? "";
                    return rx.IndexOf("Grbl", StringComparison.OrdinalIgnoreCase) >= 0 ||
                           rx.IndexOf("<Idle", StringComparison.OrdinalIgnoreCase) >= 0 ||
                           rx.IndexOf("<Alarm", StringComparison.OrdinalIgnoreCase) >= 0 ||
                           rx.IndexOf("ok", StringComparison.OrdinalIgnoreCase) >= 0;
                }
            }
            catch
            {
                return false;
            }
        }

        public void Disconnect()
        {
            Form?.DisconnectFromGrbl(null, null);
        }
    }

    internal sealed class ConnectionBridge
    {
        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();

        private readonly IConnectionBackend backend;
        private readonly Func<string> prefFileProvider;
        private readonly JavaScriptSerializer js = new JavaScriptSerializer();
        private CancellationTokenSource connectCts;

        public event EventHandler<string> StateChanged;
        public event EventHandler ConnectedSuccessfully;
        public event EventHandler CloseRequested;

        public bool IsConnecting { get; private set; }
        public bool IsScanning { get; private set; }
        public string LastError { get; set; } = "";
        public string StatusNotice { get; set; } = "";
        public string PendingGateMessage { get; set; } = "";
        public bool AutoConnectEnabled { get; set; } = true;
        public string SelectedTab { get; set; } = "serial"; // "serial" | "ethernet"

        public ConnectionBridge(IConnectionBackend connectionBackend, Func<string> autoConnectPrefPath = null)
        {
            backend = connectionBackend ?? throw new ArgumentNullException(nameof(connectionBackend));
            prefFileProvider = autoConnectPrefPath ?? (() => Path.Combine(Datapath.AppDataFolder, "auto_connect.txt"));
            LoadAutoConnectPreference();
            SelectedTab = backend.UseEthernet ? "ethernet" : "serial";
        }

        public void PushState()
        {
            StateChanged?.Invoke(this, js.Serialize(BuildState()));
        }

        /// <summary>
        /// Acilista veya Onizleme'ye giriste kayitli seri/IP hedefini arka planda
        /// sessizce dener. Basarisiz olursa pencere acip kullaniciyi rahatsiz etmez;
        /// yalnizca LastError guncellenir.
        /// </summary>
        public async Task<bool> TrySilentAutoConnectAsync(int timeoutMs = 2500)
        {
            if (!AutoConnectEnabled || backend.IsConnected || IsConnecting)
                return backend.IsConnected;

            if (backend.UseEthernet)
            {
                string ip = backend.EthernetIp;
                int port = backend.EthernetPort;
                if (string.IsNullOrWhiteSpace(ip)) return false;

                IsConnecting = true;
                PushState();
                try
                {
                    using (var cts = new CancellationTokenSource(timeoutMs))
                    {
                        var res = await backend.ConnectEthernetAsync(ip, port, timeoutMs, cts.Token).ConfigureAwait(true);
                        LastError = res.Item1 ? "" : (res.Item2 ?? "");
                        if (res.Item1) ConnectedSuccessfully?.Invoke(this, EventArgs.Empty);
                        return res.Item1;
                    }
                }
                finally
                {
                    IsConnecting = false;
                    PushState();
                }
            }
            else
            {
                string targetPort = backend.SerialPortName;
                string[] available = backend.ListPorts();
                bool exists = false;
                foreach (string p in available)
                {
                    if (string.Equals(p, targetPort, StringComparison.OrdinalIgnoreCase))
                    {
                        exists = true;
                        break;
                    }
                }
                if (!exists) return false;

                if (backend.ConnectSerial(targetPort, backend.BaudRate, out string err))
                {
                    LastError = "";
                    ConnectedSuccessfully?.Invoke(this, EventArgs.Empty);
                    PushState();
                    return true;
                }
                LastError = err ?? "";
                PushState();
                return false;
            }
        }

        public string Handle(string json)
        {
            Dictionary<string, object> msg;
            try { msg = js.Deserialize<Dictionary<string, object>>(json); }
            catch (Exception err)
            {
                Logger.Warn(err, "ConnectionBridge cozulemeyen mesaj: {0}", json);
                return null;
            }

            if (msg == null || !msg.TryGetValue("type", out object typeObj))
                return null;

            string type = Text(typeObj);
            switch (type)
            {
                case "load":
                case "refreshPorts":
                    return js.Serialize(BuildState());

                case "setTab":
                    SelectedTab = Text(Get(msg, "tab")) == "ethernet" ? "ethernet" : "serial";
                    LastError = "";
                    return js.Serialize(BuildState());

                case "setAutoConnect":
                    AutoConnectEnabled = Flag(Get(msg, "enabled"));
                    SaveAutoConnectPreference();
                    return js.Serialize(BuildState());

                case "connectSerial":
                    {
                        string port = Text(Get(msg, "port"));
                        int baud = (int)Num(msg, "baud", backend.BaudRate);
                        SelectedTab = "serial";
                        LastError = "";
                        StatusNotice = "";
                        if (backend.ConnectSerial(port, baud, out string error))
                        {
                            StatusNotice = port + " üzerinden bağlantı kuruldu.";
                            ConnectedSuccessfully?.Invoke(this, EventArgs.Empty);
                        }
                        else
                        {
                            LastError = error ?? "Seri bağlantı kurulamadı.";
                        }
                        return js.Serialize(BuildState());
                    }

                case "connectEthernet":
                    {
                        string ip = Text(Get(msg, "ip"));
                        int port = (int)Num(msg, "port", 23);
                        int timeout = (int)Num(msg, "timeoutMs", 3500);
                        SelectedTab = "ethernet";
                        _ = StartEthernetConnectAsync(ip, port, timeout);
                        return js.Serialize(BuildState());
                    }

                case "scanPorts":
                    {
                        int baud = (int)Num(msg, "baud", backend.BaudRate);
                        _ = StartPortScanAsync(baud);
                        return js.Serialize(BuildState());
                    }

                case "cancel":
                    connectCts?.Cancel();
                    return js.Serialize(BuildState());

                case "disconnect":
                    connectCts?.Cancel();
                    backend.Disconnect();
                    StatusNotice = "Bağlantı kapatıldı.";
                    LastError = "";
                    return js.Serialize(BuildState());

                case "close":
                    CloseRequested?.Invoke(this, EventArgs.Empty);
                    return js.Serialize(BuildState());

                default:
                    return null;
            }
        }

        public async Task<bool> StartEthernetConnectAsync(string ip, int port, int timeoutMs = 3500)
        {
            connectCts?.Cancel();
            connectCts = new CancellationTokenSource();
            IsConnecting = true;
            LastError = "";
            StatusNotice = "";
            PushState();

            try
            {
                var result = await backend.ConnectEthernetAsync(ip, port, timeoutMs, connectCts.Token).ConfigureAwait(true);
                if (result.Item1)
                {
                    StatusNotice = string.Format(CultureInfo.InvariantCulture, "{0}:{1} ağ bağlantısı kuruldu.", ip, port);
                    ConnectedSuccessfully?.Invoke(this, EventArgs.Empty);
                    return true;
                }
                LastError = result.Item2 ?? "Ağ bağlantısı kurulamadı.";
                return false;
            }
            finally
            {
                IsConnecting = false;
                PushState();
            }
        }

        public async Task<string> StartPortScanAsync(int baudRate)
        {
            connectCts?.Cancel();
            connectCts = new CancellationTokenSource();
            IsScanning = true;
            LastError = "";
            StatusNotice = "USB portlarında GRBL yanıtı aranıyor…";
            PushState();

            try
            {
                string foundPort = await backend.ScanForGrblPortAsync(baudRate, connectCts.Token).ConfigureAwait(true);
                if (!string.IsNullOrEmpty(foundPort))
                {
                    if (backend.ConnectSerial(foundPort, baudRate, out string err))
                    {
                        StatusNotice = foundPort + " portunda GRBL bulundu ve bağlandı.";
                        ConnectedSuccessfully?.Invoke(this, EventArgs.Empty);
                        return foundPort;
                    }
                    LastError = err ?? (foundPort + " bulundu ancak açılamadı.");
                }
                else
                {
                    LastError = "Tarama tamamlandı; yanıt veren GRBL cihazı bulunamadı.";
                    StatusNotice = "";
                }
                return foundPort;
            }
            catch (OperationCanceledException)
            {
                StatusNotice = "Port taraması iptal edildi.";
                return "";
            }
            finally
            {
                IsScanning = false;
                PushState();
            }
        }

        private void LoadAutoConnectPreference()
        {
            try
            {
                string path = prefFileProvider();
                if (File.Exists(path))
                    AutoConnectEnabled = !string.Equals(File.ReadAllText(path).Trim(), "0", StringComparison.Ordinal);
            }
            catch { AutoConnectEnabled = true; }
        }

        private void SaveAutoConnectPreference()
        {
            try
            {
                string path = prefFileProvider();
                File.WriteAllText(path, AutoConnectEnabled ? "1" : "0", Encoding.UTF8);
            }
            catch { }
        }

        private Dictionary<string, object> BuildState()
        {
            string[] ports;
            try { ports = backend.ListPorts() ?? new string[0]; }
            catch { ports = new string[0]; }

            return new Dictionary<string, object>
            {
                { "type", "state" },
                { "connected", backend.IsConnected },
                { "useEthernet", backend.UseEthernet },
                { "tab", SelectedTab },
                { "endpoint", backend.EndpointSummary ?? "" },
                { "machineState", backend.MachineStateLabel ?? "" },
                { "serialPort", backend.SerialPortName ?? "" },
                { "baudRate", backend.BaudRate },
                { "ports", ports },
                { "ethernetIp", backend.EthernetIp ?? "192.168.1.100" },
                { "ethernetPort", backend.EthernetPort },
                { "autoConnect", AutoConnectEnabled },
                { "isConnecting", IsConnecting },
                { "isScanning", IsScanning },
                { "lastError", LastError ?? "" },
                { "statusNotice", StatusNotice ?? "" },
                { "gateMessage", PendingGateMessage ?? "" }
            };
        }

        private static object Get(Dictionary<string, object> p, string key)
        {
            return p != null && p.TryGetValue(key, out object v) ? v : null;
        }

        private static string Text(object raw)
        {
            return raw == null ? "" : Convert.ToString(raw, CultureInfo.InvariantCulture);
        }

        private static bool Flag(object raw)
        {
            if (raw is bool b) return b;
            return string.Equals(Text(raw), "true", StringComparison.OrdinalIgnoreCase) || Text(raw) == "1";
        }

        private static double Num(Dictionary<string, object> p, string key, double fallback)
        {
            object raw = Get(p, key);
            if (raw == null) return fallback;
            if (StoredNumber.TryParse(Text(raw), out decimal dec)) return (double)dec;
            return double.TryParse(Text(raw), NumberStyles.Float, CultureInfo.InvariantCulture, out double d) ? d : fallback;
        }
    }
}
