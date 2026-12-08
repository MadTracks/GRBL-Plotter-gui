/*  Faz F testleri: JogWatchdog (0x85 güvenlik iptali), geçici tek-kopya başlangıç
 *  noktası geri yükleme ve çoklu kopya üretim döngüsü doğrulamaları.
 */

using GrblPlotter.WebUI;
using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;
using Xunit;

namespace GrblPlotter.Tests
{
    public class RunWorkflowTests : IDisposable
    {
        private readonly string tempDir;
        private readonly JavaScriptSerializer js = new JavaScriptSerializer();

        public RunWorkflowTests()
        {
            tempDir = Path.Combine(Path.GetTempPath(), "grblplotter-runwf-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
        }

        public void Dispose()
        {
            Grbl.isConnected = false;
            try
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, recursive: true);
            }
            catch { }
        }

        private Dictionary<string, object> Send(RunBridge bridge, string payload)
        {
            string reply = bridge.Handle(payload);
            Assert.NotNull(reply);
            return js.Deserialize<Dictionary<string, object>>(reply);
        }

        [Fact]
        public void JogWatchdog_sends_0x85_jog_cancel_when_heartbeat_expires()
        {
            TestEnv.Reset("tr-TR");
            Grbl.isConnected = true;

            long fakeClockMs = 1000;
            var realtimeBytes = new List<byte>();
            var gcodeSent = new List<string>();

            using (var bridge = new RunBridge(
                watchdogTimeoutMs: 300,
                watchdogClockMs: () => fakeClockMs,
                enableWatchdogTimer: false))
            {
                bridge.RealtimeCommand += (s, e) => realtimeBytes.Add(e.Realtime);
                bridge.CommandReady += (s, e) => gcodeSent.Add(e.Command);

                // Analog kol ileri itildi
                Send(bridge, "{\"type\":\"jogHold\",\"vx\":0.5,\"vy\":0.75,\"vz\":0}");
                Assert.True(bridge.Watchdog.IsArmed);
                Assert.Single(gcodeSent);
                Assert.StartsWith("$J=G91", gcodeSent[0]);
                Assert.DoesNotContain(",", gcodeSent[0]); // tr-TR altında nokta ondalık zorunlu

                // 200 ms sonra kalp atışı geldi -> iptal olmamalı
                fakeClockMs = 1200;
                Assert.False(bridge.Watchdog.CheckExpired());
                bridge.Handle("{\"type\":\"jogHeartbeat\"}");

                // Kalp atışı kesildi ve 350 ms geçti -> otomatik 0x85 Jog Cancel gitmeli!
                fakeClockMs = 1560;
                Assert.True(bridge.Watchdog.CheckExpired());
                Assert.False(bridge.Watchdog.IsArmed);
                Assert.Contains((byte)0x85, realtimeBytes);
            }
        }

        [Fact]
        public void Temporary_single_copy_origin_restores_previous_work_zero_after_copy()
        {
            TestEnv.Reset("tr-TR");
            Grbl.isConnected = true;

            // Orijinal referans: makine (100, 50) iken iş (0, 0) -> WCO = (100, 50)
            Grbl.posMachine = new XyzPoint(100, 50, 0);
            Grbl.posWork = new XyzPoint(0, 0, 0);

            var commands = new List<string>();
            using (var bridge = new RunBridge(enableWatchdogTimer: false))
            {
                bridge.CommandReady += (s, e) => commands.Add(e.Command);
                bridge.BeginBatch("", "Etiket", totalCopies: 2);

                // Operatör başlığı makinede (130, 70) noktasına taşıdı -> posWork şu an (30, 20), WCO hâlâ (100, 50)
                Grbl.posMachine = new XyzPoint(130, 70, 0);
                Grbl.posWork = new XyzPoint(30, 20, 0);

                // "Sadece bu kopya için başlangıç yap" seçildi
                Send(bridge, "{\"type\":\"setOrigin\",\"scope\":\"singleCopy\"}");
                Assert.True(bridge.HasTemporaryCopyOrigin);
                Assert.Equal("G10 L20 P0 X0 Y0", commands[commands.Count - 1]);

                // Kopya çalışıp makine (145, 85) noktasında bittiğinde eski WCO=(100,50) geri yüklenmeli -> X45 Y35
                Grbl.posMachine = new XyzPoint(145, 85, 0);
                bridge.NotifyCopyFinishedCleanly();

                Assert.False(bridge.HasTemporaryCopyOrigin);
                Assert.Equal("G10 L20 P0 X45 Y35", commands[commands.Count - 1]);
            }
        }

        [Fact]
        public void Multi_copy_batch_tracks_produced_rejected_and_updates_SchemaStore()
        {
            TestEnv.Reset("tr-TR");
            Grbl.isConnected = true;

            var store = new SchemaStore(Path.Combine(tempDir, "schemas"));
            JobSchema s1 = store.Save(new SchemaSaveRequest
            {
                Schema = new JobSchema { Name = "Kutu Serisi", DefaultCopies = 2 },
                GCodeContent = "G90\nG0 X0 Y0\nG1 X10 Y10 F1000\nM30\n"
            });

            using (var bridge = new RunBridge(enableWatchdogTimer: false) { LineTotal = 4 })
            {
                bridge.BeginBatch(s1.Id, s1.Name, totalCopies: 2, store: store);
                Assert.Equal("prepare", bridge.Phase);

                // Kopya 1 başlat ve bitir
                Send(bridge, "{\"type\":\"batch\",\"cmd\":\"startCopy\"}");
                Assert.Equal("running", bridge.Phase);

                bridge.NotifyCopyFinishedCleanly();
                Assert.Equal("betweenCopies", bridge.Phase);
                Assert.Equal(1, bridge.CopiesProduced);

                // Kopya 1 hatalı çıktı -> tekrar bas
                Send(bridge, "{\"type\":\"batch\",\"cmd\":\"repeatFailedCopy\"}");
                Assert.Equal(0, bridge.CopiesProduced);
                Assert.Equal(1, bridge.CopiesRejected);
                Assert.Equal(1, bridge.CurrentCopy);

                // Kopya 1 yeniden basıldı
                Send(bridge, "{\"type\":\"batch\",\"cmd\":\"startCopy\"}");
                bridge.NotifyCopyFinishedCleanly();
                Assert.Equal(1, bridge.CopiesProduced);

                // Kopya 2 başlat ve bitir -> tüm iş tamamlanır ve SchemaStore güncellenir
                Send(bridge, "{\"type\":\"batch\",\"cmd\":\"startNextCopy\"}");
                Assert.Equal(2, bridge.CurrentCopy);
                bridge.NotifyCopyFinishedCleanly();

                Assert.Equal("completed", bridge.Phase);
                Assert.Equal(2, bridge.CopiesProduced);
                Assert.Equal(1, bridge.CopiesRejected);

                JobSchema updated = store.Load(s1.Id);
                Assert.Equal(1, updated.TotalRuns);
                Assert.Equal(2, updated.TotalCopiesProduced);
                Assert.Equal(1, updated.TotalCopiesRejected);
            }
        }
    }
}
