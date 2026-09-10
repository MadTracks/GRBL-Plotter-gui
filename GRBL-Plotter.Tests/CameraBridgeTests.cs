/*  Kamera paneli koprusu.
 *
 *  BU KOPRUDE MAKINEYI OYNATAN TEK EYLEM VAR: goToShape. Kamera bir sey
 *  bulamamisken bunu kabul etmek, makineyi son bilinen ya da hic olmayan bir
 *  noktaya surmek olurdu - ve kamera hizalamasi gercekten kafayi hareket
 *  ettiriyor. Testlerin agirligi orada.
 *
 *  Geri kalani ayni sozlesme: sayfa EYLEM ADI gonderir, koordinat ya da G-code
 *  degil; bilinmeyen ad reddedilir; bozuk JSON uygulamayi dusurmez.
 *
 *  SINIR: bu testler koprunun SOZLESMESINI olcuyor, kamerayi degil. "Gercekten
 *  dogru sekle gidiyor mu" sorusu ancak kamera ve makine ile olculur ve
 *  olculmedi (bkz. CLAUDE.md, donanimla denenecekler).
 */

using System.Collections.Generic;
using System.Web.Script.Serialization;
using GrblPlotter.WebUI;
using Xunit;

namespace GrblPlotter.Tests
{
    public class CameraBridgeTests
    {
        private static Dictionary<string, object> Send(CameraBridge bridge, string message)
        {
            string reply = bridge.Handle(message);
            Assert.NotNull(reply);
            return new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(reply);
        }

        private static CameraBridge Ready()
        {
            return new CameraBridge
            {
                DeviceName = "OBS Virtual Camera",
                Devices = new List<string> { "OBS Virtual Camera" },
                DeviceIndex = 0,
                ModeText = "1920x1080",
                Presets = new List<string> { "Fiducials", "Paper", "PCB", "Wood" },
                PresetIndex = 0
            };
        }

        [Fact]
        public void Load_returns_the_whole_state()
        {
            var reply = Send(Ready(), "{\"type\":\"load\"}");

            Assert.Equal("state", reply["type"]);
            foreach (string key in new[] { "device", "devices", "mode", "fps", "simulated",
                                           "shapeDetection", "showFilter", "presets",
                                           "presetIndex", "shapeFound", "mount" })
                Assert.True(reply.ContainsKey(key), key);
        }

        /// <summary>
        /// Makineyi oynatan tek eylem. Sekil yokken kabul edilmemeli - kamera
        /// bos bir goruntuye bakarken "bulunan sekle git" gidilecek yer
        /// olmadigi anlamina gelir.
        /// </summary>
        [Fact]
        public void Go_to_shape_is_refused_when_nothing_was_found()
        {
            var bridge = Ready();
            bridge.ShapeFound = false;

            int asked = 0;
            bridge.GoToShapeRequested += (s, e) => asked++;

            var reply = Send(bridge, "{\"type\":\"action\",\"name\":\"goToShape\"}");

            Assert.Equal("error", reply["type"]);
            Assert.Equal(0, asked);
        }

        [Fact]
        public void Go_to_shape_is_announced_when_a_shape_is_there()
        {
            var bridge = Ready();
            bridge.ShapeFound = true;

            int asked = 0;
            bridge.GoToShapeRequested += (s, e) => asked++;

            var reply = Send(bridge, "{\"type\":\"action\",\"name\":\"goToShape\"}");

            Assert.Equal(1, asked);
            Assert.Equal("state", reply["type"]);
        }

        /// <summary>
        /// Sayfa yalnizca haber verir; ayara YAZMAK formun isi. Kopru kendi
        /// karar verirse ve form reddederse ikisi ayrisir - ayni gerekce
        /// PrepareBridge'in kip anahtarinda da yazili.
        /// </summary>
        [Theory]
        [InlineData("shapeDetection")]
        [InlineData("showFilter")]
        [InlineData("simulate")]
        [InlineData("advanced")]
        public void Toggles_are_only_announced(string action)
        {
            var bridge = Ready();
            bool? got = null;

            if (action == "shapeDetection") bridge.ShapeDetectionRequested += (s, v) => got = v;
            if (action == "showFilter") bridge.ShowFilterRequested += (s, v) => got = v;
            if (action == "simulate") bridge.SimulateRequested += (s, v) => got = v;
            if (action == "advanced") bridge.AdvancedRequested += (s, v) => got = v;

            Send(bridge, "{\"type\":\"action\",\"name\":\"" + action + "\",\"value\":true}");
            Assert.True(got);

            Send(bridge, "{\"type\":\"action\",\"name\":\"" + action + "\",\"value\":false}");
            Assert.False(got);
        }

        [Fact]
        public void Preset_index_must_be_in_range()
        {
            var bridge = Ready();
            int asked = 0;
            bridge.PresetRequested += (s, i) => asked++;

            Assert.Equal("error", Send(bridge, "{\"type\":\"action\",\"name\":\"selectPreset\",\"value\":9}")["type"]);
            Assert.Equal("error", Send(bridge, "{\"type\":\"action\",\"name\":\"selectPreset\",\"value\":-1}")["type"]);
            Assert.Equal(0, asked);

            Send(bridge, "{\"type\":\"action\",\"name\":\"selectPreset\",\"value\":2}");
            Assert.Equal(1, asked);
        }

        [Fact]
        public void Device_index_must_be_in_range()
        {
            var bridge = Ready();
            int asked = 0;
            bridge.DeviceRequested += (s, i) => asked++;

            Assert.Equal("error", Send(bridge, "{\"type\":\"action\",\"name\":\"selectDevice\",\"value\":5}")["type"]);
            Assert.Equal(0, asked);

            Send(bridge, "{\"type\":\"action\",\"name\":\"selectDevice\",\"value\":0}");
            Assert.Equal(1, asked);
        }

        /// <summary>
        /// Sayfanin uydurdugu bir ad hicbir olayi tetiklememeli. Adin
        /// dogrulanmasi diger kontrollerden ONCE geliyor, yoksa test yanlis
        /// nedenle gecer.
        /// </summary>
        [Fact]
        public void Unknown_action_is_refused()
        {
            var bridge = Ready();
            bridge.ShapeFound = true;

            int any = 0;
            bridge.GoToShapeRequested += (s, e) => any++;
            bridge.PresetRequested += (s, i) => any++;
            bridge.DeviceRequested += (s, i) => any++;

            var reply = Send(bridge, "{\"type\":\"action\",\"name\":\"jog\",\"value\":10}");

            Assert.Equal("error", reply["type"]);
            Assert.Equal(0, any);
        }

        [Fact]
        public void Broken_json_does_not_throw()
        {
            Assert.Null(new CameraBridge().Handle("{"));
        }

        [Fact]
        public void PushState_hands_out_serialized_state()
        {
            var bridge = Ready();
            string payload = null;
            bridge.StateChanged += (s, json) => payload = json;
            bridge.PushState();

            Assert.NotNull(payload);
            var state = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(payload);
            Assert.Equal("state", state["type"]);
            Assert.Equal("1920x1080", state["mode"]);
        }

        [Fact]
        public void PushState_without_listener_is_silent()
        {
            new CameraBridge().PushState();
        }
    }
}
