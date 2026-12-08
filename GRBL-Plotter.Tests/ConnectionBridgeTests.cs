/*  Faz E testleri: ConnectionBridge seri/asenkron TCP bağlantısı, iptal,
 *  port tarama ve sessiz otomatik bağlanma doğrulamaları.
 */

using GrblPlotter.WebUI;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Xunit;

namespace GrblPlotter.Tests
{
    public class ConnectionBridgeTests : IDisposable
    {
        private readonly string tempDir;
        private readonly JavaScriptSerializer js = new JavaScriptSerializer();

        public ConnectionBridgeTests()
        {
            tempDir = Path.Combine(Path.GetTempPath(), "grblplotter-conn-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
        }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, recursive: true);
            }
            catch { }
        }

        private sealed class FakeConnectionBackend : IConnectionBackend
        {
            public bool IsConnected { get; set; }
            public bool UseEthernet { get; set; }
            public string EndpointSummary => UseEthernet ? (EthernetIp + ":" + EthernetPort) : SerialPortName;
            public string SerialPortName { get; set; } = "COM4";
            public int BaudRate { get; set; } = 115200;
            public string EthernetIp { get; set; } = "192.168.1.50";
            public int EthernetPort { get; set; } = 23;
            public string MachineStateLabel => IsConnected ? "Boşta" : "Bilinmiyor";
            public string[] AvailablePorts { get; set; } = new[] { "COM1", "COM4", "COM7" };
            public string ScanMatchPort { get; set; } = "COM7";
            public int SimulatedEthernetDelayMs { get; set; } = 30;
            public bool EthernetShouldSucceed { get; set; } = true;

            public string[] ListPorts() => AvailablePorts;

            public bool ConnectSerial(string portName, int baudRate, out string error)
            {
                if (Array.Exists(AvailablePorts, p => string.Equals(p, portName, StringComparison.OrdinalIgnoreCase)))
                {
                    UseEthernet = false;
                    SerialPortName = portName;
                    BaudRate = baudRate;
                    IsConnected = true;
                    error = null;
                    return true;
                }
                IsConnected = false;
                error = "Port bulunamadı: " + portName;
                return false;
            }

            public async Task<Tuple<bool, string>> ConnectEthernetAsync(string host, int port, int timeoutMs, CancellationToken cancellationToken)
            {
                await Task.Delay(SimulatedEthernetDelayMs, cancellationToken);
                if (!EthernetShouldSucceed)
                {
                    IsConnected = false;
                    return Tuple.Create(false, "Hedef makine bağlantıyı reddetti.");
                }
                UseEthernet = true;
                EthernetIp = host;
                EthernetPort = port;
                IsConnected = true;
                return Tuple.Create(true, (string)null);
            }

            public Task<string> ScanForGrblPortAsync(int baudRate, CancellationToken cancellationToken)
            {
                cancellationToken.ThrowIfCancellationRequested();
                return Task.FromResult(ScanMatchPort);
            }

            public void Disconnect()
            {
                IsConnected = false;
            }
        }

        [Fact]
        public void Serial_connect_and_port_scan_trigger_connected_event()
        {
            TestEnv.Reset("tr-TR");
            var fake = new FakeConnectionBackend();
            string prefPath = Path.Combine(tempDir, "autoconn.txt");
            var bridge = new ConnectionBridge(fake, () => prefPath)
            {
                PendingGateMessage = "Çalıştırma adımına geçmek için makineye bağlanın."
            };

            int connectedEvents = 0;
            bridge.ConnectedSuccessfully += (s, e) => connectedEvents++;

            string failJson = bridge.Handle("{\"type\":\"connectSerial\",\"port\":\"COM99\",\"baud\":115200}");
            var failState = js.Deserialize<Dictionary<string, object>>(failJson);
            Assert.Equal(false, failState["connected"]);
            Assert.Contains("COM99", (string)failState["lastError"]);
            Assert.Equal(0, connectedEvents);

            string okJson = bridge.Handle("{\"type\":\"connectSerial\",\"port\":\"COM4\",\"baud\":115200}");
            var okState = js.Deserialize<Dictionary<string, object>>(okJson);
            Assert.Equal(true, okState["connected"]);
            Assert.Equal(1, connectedEvents);
        }

        [Fact]
        public async Task Async_ethernet_connect_cancellation_and_silent_autoconnect_work()
        {
            TestEnv.Reset("tr-TR");
            var fake = new FakeConnectionBackend { UseEthernet = true, SimulatedEthernetDelayMs = 250 };
            string prefPath = Path.Combine(tempDir, "autoconn_eth.txt");
            var bridge = new ConnectionBridge(fake, () => prefPath);

            // Uzun süren bağlantıyı iptal et — arayüz asla kilitlenmez
            Task<bool> pending = bridge.StartEthernetConnectAsync("10.0.0.99", 23, timeoutMs: 2000);
            bridge.Handle("{\"type\":\"cancel\"}");
            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await pending);
            Assert.False(fake.IsConnected);

            // Hızlı başarılı asenkron Ethernet bağlantısı ve sessiz otomatik bağlanma
            fake.SimulatedEthernetDelayMs = 10;
            bool autoOk = await bridge.TrySilentAutoConnectAsync(timeoutMs: 1000);
            Assert.True(autoOk);
            Assert.True(fake.IsConnected);

            // Port tarama COM7'yi bulup otomatik bağlar
            fake.Disconnect();
            string scanned = await bridge.StartPortScanAsync(115200);
            Assert.Equal("COM7", scanned);
            Assert.True(fake.IsConnected);
        }
    }
}
