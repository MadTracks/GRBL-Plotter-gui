using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Web.Script.Serialization;
using GrblPlotter.UserControls;
using GrblPlotter.WebUI;
using Xunit;

namespace GrblPlotter.Tests
{
    public class GrblAndConsoleBridgeTests
    {
        private readonly JavaScriptSerializer js = new JavaScriptSerializer();

        [Fact]
        public void GrblSettingsBridge_formats_decimal_with_invariant_dot_under_tr_TR()
        {
            CultureInfo prev = Thread.CurrentThread.CurrentCulture;
            bool prevConn = Grbl.isConnected;
            try
            {
                Thread.CurrentThread.CurrentCulture = new CultureInfo("tr-TR");
                Grbl.isConnected = true;

                var bridge = new GrblSettingsBridge();
                var sent = new List<string>();
                bridge.CommandRequested += (s, cmd) => sent.Add(cmd);

                string replyJson = bridge.Handle("{\"type\":\"set\",\"id\":100,\"value\":\"80,25\"}");
                Assert.NotNull(replyJson);
                var reply = js.Deserialize<Dictionary<string, object>>(replyJson);
                Assert.Equal("state", reply["type"]);
                Assert.Contains("$100=80.25", sent);
            }
            finally
            {
                Grbl.isConnected = prevConn;
                Thread.CurrentThread.CurrentCulture = prev;
            }
        }

        [Fact]
        public void GrblSettingsBridge_refuses_refresh_and_write_when_disconnected()
        {
            bool prevConn = Grbl.isConnected;
            try
            {
                Grbl.isConnected = false;
                var bridge = new GrblSettingsBridge();
                int sent = 0;
                bridge.CommandRequested += (s, cmd) => sent++;

                var r1 = js.Deserialize<Dictionary<string, object>>(bridge.Handle("{\"type\":\"refresh\"}"));
                var r2 = js.Deserialize<Dictionary<string, object>>(bridge.Handle("{\"type\":\"set\",\"id\":110,\"value\":2500}"));

                Assert.Equal("error", r1["type"]);
                Assert.Equal("error", r2["type"]);
                Assert.Equal(0, sent);
            }
            finally
            {
                Grbl.isConnected = prevConn;
            }
        }

        [Fact]
        public void GrblSettingsBridge_apply_backup_lines_parses_and_emits_commands()
        {
            bool prevConn = Grbl.isConnected;
            try
            {
                Grbl.isConnected = true;
                var bridge = new GrblSettingsBridge();
                var sent = new List<string>();
                bridge.CommandRequested += (s, cmd) => sent.Add(cmd);

                int count = bridge.ApplyBackupLines(new[]
                {
                    "; GRBL yedek",
                    "$100=80.5 ; X steps/mm",
                    "$32=0 ; plotter mode"
                });

                Assert.Equal(2, count);
                Assert.Equal("$100=80.5", sent[0]);
                Assert.Equal("$32=0", sent[1]);
            }
            finally
            {
                Grbl.isConnected = prevConn;
            }
        }

        [Fact]
        public void ConsoleBridge_blocks_manual_commands_during_streaming_and_allows_when_idle()
        {
            bool prevConn = Grbl.isConnected;
            try
            {
                Grbl.isConnected = true;
                bool streaming = true;
                var sent = new List<string>();

                var bridge = new ConsoleBridge
                {
                    IsStreamingGetter = () => streaming,
                    EndpointGetter = () => "USB COM4"
                };
                bridge.CommandRequested += (s, c) => sent.Add(c);

                var blocked = js.Deserialize<Dictionary<string, object>>(
                    bridge.Handle("{\"type\":\"send\",\"command\":\"$I\"}"));
                Assert.Equal("error", blocked["type"]);
                Assert.Empty(sent);

                streaming = false;
                var allowed = js.Deserialize<Dictionary<string, object>>(
                    bridge.Handle("{\"type\":\"send\",\"command\":\"$I\"}"));
                Assert.Equal("state", allowed["type"]);
                Assert.Single(sent);
                Assert.Equal("$I", sent[0]);
            }
            finally
            {
                Grbl.isConnected = prevConn;
            }
        }

        [Fact]
        public void ConsoleBridge_streams_live_appended_lines_and_realtime_bytes()
        {
            bool prevConn = Grbl.isConnected;
            try
            {
                Grbl.isConnected = true;
                var bridge = new ConsoleBridge();
                bridge.SeedInitialLines(new[] { "> Grbl 1.1h ['$' for help]" });

                string pushed = null;
                bridge.StateChanged += (s, payload) => pushed = payload;
                bridge.AppendLine("ok");

                Assert.NotNull(pushed);
                var appendMsg = js.Deserialize<Dictionary<string, object>>(pushed);
                Assert.Equal("append", appendMsg["type"]);
                Assert.Equal("ok", appendMsg["line"]);

                byte gotRt = 0;
                bridge.RealtimeRequested += (s, b) => gotRt = b;
                bridge.Handle("{\"type\":\"realtime\",\"name\":\"status\"}");
                Assert.Equal((byte)'?', gotRt);
            }
            finally
            {
                Grbl.isConnected = prevConn;
            }
        }

        [Fact]
        public void CameraBridge_supports_web_mount_rotation_and_scaling_controls()
        {
            var bridge = new CameraBridge();
            int gotMount = -1;
            double gotRot = 0;
            double gotScale = 0;
            bridge.MountRequested += (s, m) => gotMount = m;
            bridge.RotationRequested += (s, r) => gotRot = r;
            bridge.ScalingRequested += (s, sc) => gotScale = sc;

            bridge.Handle("{\"type\":\"action\",\"name\":\"selectMount\",\"value\":1}");
            bridge.Handle("{\"type\":\"action\",\"name\":\"setRotation\",\"value\":\"-12,5\"}");
            bridge.Handle("{\"type\":\"action\",\"name\":\"setScaling\",\"value\":\"14.25\"}");

            Assert.Equal(1, gotMount);
            Assert.Equal(-12.5, gotRot, 3);
            Assert.Equal(14.25, gotScale, 3);
        }

        [Fact]
        public void RunBridge_tool_change_notification_and_confirmation_resumes_stream()
        {
            bool prevConn = Grbl.isConnected;
            try
            {
                Grbl.isConnected = true;
                using (var bridge = new RunBridge(enableWatchdogTimer: false))
                {
                    bridge.LineTotal = 120;
                    GuiControl? resumed = null;
                    bridge.GuiAction += (s, e) => resumed = e.Gc;

                    bridge.NotifyToolChangeRequired("Kalem #2 — Kırmızı", "#ff5a1f");
                    Assert.True(bridge.ToolChangePending);
                    Assert.True(bridge.Paused);

                    var loadState = js.Deserialize<Dictionary<string, object>>(bridge.Handle("{\"type\":\"load\"}"));
                    var tc = (Dictionary<string, object>)loadState["toolChange"];
                    Assert.Equal(true, tc["pending"]);
                    Assert.Equal("#ff5a1f", tc["colorHex"]);

                    bridge.Handle("{\"type\":\"action\",\"name\":\"confirmToolChange\"}");
                    Assert.False(bridge.ToolChangePending);
                    Assert.Equal(GuiControl.streamStart, resumed);
                }
            }
            finally
            {
                Grbl.isConnected = prevConn;
            }
        }

        [Fact]
        public void ImageBridge_preloads_external_bitmap_and_generates_vector_and_engrave_gcode()
        {
            TestEnv.Reset("tr-TR");
            using (var bmp = new System.Drawing.Bitmap(40, 40))
            using (var g = System.Drawing.Graphics.FromImage(bmp))
            using (var bridge = new ImageBridge())
            {
                g.Clear(System.Drawing.Color.White);
                g.FillRectangle(System.Drawing.Brushes.Black, 8, 8, 24, 24);

                Assert.True(bridge.LoadExternalBitmap(bmp, "KareLogo.png"));

                var state = js.Deserialize<Dictionary<string, object>>(bridge.Handle("{\"type\":\"load\"}"));
                Assert.True((bool)state["hasImage"]);
                var initImg = (Dictionary<string, object>)state["initialImage"];
                Assert.Equal("KareLogo.png", initImg["name"]);
                Assert.Equal(40, initImg["width"]);

                int generatedEvents = 0;
                int closedEvents = 0;
                bridge.Generated += (s, e) => generatedEvents++;
                bridge.CloseRequested += (s, e) => closedEvents++;

                var vecReply = js.Deserialize<Dictionary<string, object>>(bridge.Handle(
                    "{\"type\":\"generate\",\"request\":{\"mode\":\"vector\",\"closeAfter\":true,\"width\":50,\"height\":50,\"bwThreshold\":128,\"blackWhite\":true}}"));
                Assert.True((bool)vecReply["ok"]);
                Assert.Equal(1, generatedEvents);
                Assert.Equal(1, closedEvents);
                Assert.Contains("G", bridge.LastGCode);
            }
        }

        [Fact]
        public void TextBridge_InitialTextOverride_populates_state_text_on_load()
        {
            TestEnv.Reset("tr-TR");
            var bridge = new TextBridge { InitialTextOverride = "ETIKET-2026" };
            var state = js.Deserialize<Dictionary<string, object>>(bridge.Handle("{\"type\":\"load\"}"));
            var values = (Dictionary<string, object>)state["values"];
            Assert.Equal("ETIKET-2026", values["text"]);
        }
    }
}
