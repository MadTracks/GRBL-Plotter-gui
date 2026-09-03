/*  Ana pencerenin üst bandı.
 *
 *  BANDIN İŞİ BİLGİ VERMEK, EYLEM YAPMAK DEĞİL — tek istisnası kip anahtarı.
 *  Bu yüzden ölçülen şey iki taraflı: durumun doğru derlendiği, ve kip
 *  isteğinin forma DOĞRU HALİYLE ulaştığı.
 *
 *  Kipi köprü kendi başına DEĞİŞTİRMİYOR: yalnızca haber veriyor, uygulayan
 *  MainForm.ApplyMode. Bu ayrımı test ediyoruz çünkü köprü kendi kopyasını
 *  güncelleseydi, form isteği reddettiğinde bant yalan söylerdi.
 */

using System.Collections.Generic;
using System.Web.Script.Serialization;
using GrblPlotter.WebUI;
using Xunit;

namespace GrblPlotter.Tests
{
    public class TopBarBridgeTests
    {
        private static Dictionary<string, object> Send(TopBarBridge bridge, string message)
        {
            string reply = bridge.Handle(message);
            Assert.NotNull(reply);
            return new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(reply);
        }

        [Fact]
        public void Load_reports_mode_file_and_connection()
        {
            TestEnv.Reset();
            var bridge = new TopBarBridge { Mode = "prepare", FilePath = @"C:\isler\kapak-plakasi.svg" };

            var reply = Send(bridge, "{\"type\":\"load\"}");

            Assert.Equal("state", reply["type"]);
            Assert.Equal("prepare", reply["mode"]);

            /* Bantta yalnızca dosya ADI duruyor; tam yol ipucu olarak gidiyor. */
            Assert.Equal("kapak-plakasi.svg", reply["fileName"]);
            Assert.Equal(@"C:\isler\kapak-plakasi.svg", reply["filePath"]);

            Assert.True(reply.ContainsKey("connected"));
            Assert.True(reply.ContainsKey("stateLabel"));
        }

        /// <summary>
        /// Üretilen G-code'un dosyası yok; MainForm o zaman kaynak açıklamasını
        /// veriyor ("Data from image"). Ayraç içermeyen metin olduğu gibi kalmalı.
        /// </summary>
        [Fact]
        public void Source_without_a_path_survives_intact()
        {
            TestEnv.Reset();
            var bridge = new TopBarBridge { FilePath = "Data from image" };

            var reply = Send(bridge, "{\"type\":\"load\"}");

            Assert.Equal("Data from image", reply["fileName"]);
        }

        [Fact]
        public void No_file_reports_empty_name()
        {
            TestEnv.Reset();
            var reply = Send(new TopBarBridge(), "{\"type\":\"load\"}");

            Assert.Equal("", reply["fileName"]);
            Assert.Equal("", reply["filePath"]);
        }

        [Theory]
        [InlineData("all")]
        [InlineData("prepare")]
        [InlineData("run")]
        public void Mode_request_reaches_the_form(string mode)
        {
            TestEnv.Reset();
            var bridge = new TopBarBridge();

            string asked = null;
            bridge.ModeChanged += (s, m) => asked = m;

            Send(bridge, "{\"type\":\"setMode\",\"mode\":\"" + mode + "\"}");

            Assert.Equal(mode, asked);
        }

        /// <summary>
        /// Köprü kipi KENDİ yazmıyor. Form olayı dinlemezse (ya da reddederse)
        /// bandın gösterdiği kip değişmemeli - yoksa bant uygulanmamış bir kipi
        /// seçili gösterirdi.
        /// </summary>
        [Fact]
        public void Bridge_does_not_apply_the_mode_itself()
        {
            TestEnv.Reset();
            var bridge = new TopBarBridge { Mode = "all" };

            var reply = Send(bridge, "{\"type\":\"setMode\",\"mode\":\"run\"}");

            Assert.Equal("all", reply["mode"]);
            Assert.Equal("all", bridge.Mode);
        }

        [Fact]
        public void Unknown_mode_is_refused()
        {
            TestEnv.Reset();
            var bridge = new TopBarBridge();

            int raised = 0;
            bridge.ModeChanged += (s, m) => raised++;

            var reply = Send(bridge, "{\"type\":\"setMode\",\"mode\":\"kamera\"}");

            Assert.Equal("error", reply["type"]);
            Assert.Equal(0, raised);
        }

        [Fact]
        public void Unknown_message_type_is_ignored()
        {
            TestEnv.Reset();
            Assert.Null(new TopBarBridge().Handle("{\"type\":\"jog\"}"));
        }

        [Fact]
        public void Broken_json_does_not_throw()
        {
            TestEnv.Reset();
            Assert.Null(new TopBarBridge().Handle("]["));
        }

        [Fact]
        public void PushState_without_listener_is_silent()
        {
            TestEnv.Reset();
            new TopBarBridge().PushState();
        }

        /// <summary>
        /// Durum adı ile çalıştırma panelininki AYNI tablodan gelmeli; iki ekran
        /// aynı makine için farklı yazsaydı kullanıcı hangisine inanacağını
        /// bilemezdi. StateNames tek kaynak olduğu için bu ölçülebiliyor.
        /// </summary>
        [Fact]
        public void State_label_matches_the_run_panel()
        {
            TestEnv.Reset();

            var top = Send(new TopBarBridge(), "{\"type\":\"load\"}");
            string runJson = new RunBridge().Handle("{\"type\":\"load\"}");
            var run = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(runJson);

            Assert.Equal(run["stateLabel"], top["stateLabel"]);
            Assert.Equal(run["stateTone"], top["stateTone"]);
        }
    }
}
