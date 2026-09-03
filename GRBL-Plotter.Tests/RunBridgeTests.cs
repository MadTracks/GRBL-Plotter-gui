/*  Çalıştırma panelinin köprüsü.
 *
 *  BU KÖPRÜ DİĞERLERİNDEN FARKLI: makineye komut gönderiyor. Yanlış bir eylemin
 *  bedeli bozuk bir G-code satırı değil, hareket eden bir makine. O yüzden
 *  ölçülen şey "cevap döndü mü" değil, EYLEMİN NEYE ÇEVRİLDİĞİ.
 *
 *  Makine bu testlerde bağlı değil. Bu bir eksiklik gibi görünüyor ama asıl
 *  önemli iddia tam da o: bağlı değilken HİÇBİR komut çıkmamalı. Bağlıyken
 *  çıkanı ölçmek gerçek donanım ya da bir sahte bağlantı ister; o ayrı bir iş
 *  ve burada yapılmış gibi davranılmıyor.
 */

using System.Collections.Generic;
using System.Web.Script.Serialization;
using GrblPlotter.WebUI;
using Xunit;

namespace GrblPlotter.Tests
{
    public class RunBridgeTests
    {
        private static Dictionary<string, object> Send(RunBridge bridge, string message)
        {
            string reply = bridge.Handle(message);
            Assert.NotNull(reply);
            return new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(reply);
        }

        [Fact]
        public void Load_returns_position_and_state()
        {
            TestEnv.Reset();
            var reply = Send(new RunBridge(), "{\"type\":\"load\"}");

            Assert.Equal("state", reply["type"]);
            Assert.True(reply.ContainsKey("connected"));
            Assert.True(reply.ContainsKey("machineState"));

            /* Etiket ham enum adından AYRI bir alan. Sayfa etiketi gösteriyor,
             * ham adı günlük ve hata ayıklama kullanıyor - ikisi karışırsa
             * Türkçe metin protokol karşılaştırmasına girer. */
            Assert.True(reply.ContainsKey("stateLabel"));
            Assert.NotEqual(reply["machineState"], reply["stateLabel"]);

            foreach (string group in new[] { "work", "machine" })
            {
                var coord = (Dictionary<string, object>)reply[group];
                foreach (string axis in new[] { "x", "y", "z" })
                    Assert.True(coord.ContainsKey(axis), group + "." + axis);
            }
        }

        /// <summary>
        /// Bağlı değilken hiçbir eylem geçmemeli. Bu testin gerçekten bir şey
        /// ölçmesi için olayların DİNLENMESİ gerekiyor - yalnızca cevaba bakmak
        /// komutun sessizce çıkmadığını göstermez.
        /// </summary>
        [Theory]
        [InlineData("start")]
        [InlineData("pause")]
        [InlineData("stop")]
        [InlineData("check")]
        [InlineData("zeroXY")]
        [InlineData("home")]
        public void Disconnected_machine_receives_nothing(string action)
        {
            TestEnv.Reset();
            var bridge = new RunBridge();

            int commands = 0, guiActions = 0;
            bridge.CommandReady += (s, e) => commands++;
            bridge.GuiAction += (s, e) => guiActions++;

            var reply = Send(bridge, "{\"type\":\"action\",\"name\":\"" + action + "\"}");

            Assert.Equal("error", reply["type"]);
            Assert.Equal(0, commands);
            Assert.Equal(0, guiActions);
        }

        [Fact]
        public void Unknown_action_is_refused()
        {
            TestEnv.Reset();
            var bridge = new RunBridge();

            int commands = 0;
            bridge.CommandReady += (s, e) => commands++;

            var reply = Send(bridge, "{\"type\":\"action\",\"name\":\"kendini imha et\"}");

            Assert.Equal("error", reply["type"]);
            Assert.Equal(0, commands);
        }

        /// <summary>
        /// Sayfa serbest komut gönderemez. "name" alanına G-code koymak da bir
        /// eylem adı değil - bilinmeyen eylem olarak reddedilmeli. Koordinat
        /// sistemi köprüsüyle aynı kural; burada da yazılı olsun.
        /// </summary>
        [Fact]
        public void Page_cannot_smuggle_gcode()
        {
            TestEnv.Reset();
            var bridge = new RunBridge();

            string sent = null;
            bridge.CommandReady += (s, e) => sent = e.Command;

            Send(bridge, "{\"type\":\"action\",\"name\":\"G0 X100 Y100\"}");

            Assert.Null(sent);
        }

        [Fact]
        public void Unknown_message_type_is_ignored()
        {
            TestEnv.Reset();
            Assert.Null(new RunBridge().Handle("{\"type\":\"jog\"}"));
        }

        [Fact]
        public void Broken_json_does_not_throw()
        {
            TestEnv.Reset();
            Assert.Null(new RunBridge().Handle("{bu JSON değil"));
        }

        /// <summary>
        /// PushState dinleyici yokken sessiz kalmalı: OnRaisePosEvent bunu
        /// saniyede beş kez çağırıyor ve panel çoğu zaman kapalı.
        /// </summary>
        [Fact]
        public void PushState_without_listener_is_silent()
        {
            TestEnv.Reset();
            new RunBridge().PushState();
        }

        [Fact]
        public void PushState_hands_out_serialized_state()
        {
            TestEnv.Reset();
            var bridge = new RunBridge();

            string payload = null;
            bridge.StateChanged += (s, json) => payload = json;
            bridge.PushState();

            Assert.NotNull(payload);
            var state = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(payload);
            Assert.Equal("state", state["type"]);
        }
    }
}
