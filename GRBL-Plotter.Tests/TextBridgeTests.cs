/*  Web metin ekranının köprüsü: sayfadan gelen JSON -> motor -> cevap.
 *
 *  NEDEN BU TESTLER VAR: köprü derleniyor diye çalıştığı sanılmasın. Motorun
 *  kendi testleri var ama köprünün tek bir mesajı işlediğini gösteren hiçbir şey
 *  yoktu - sayfa açılmadan bilinemiyordu. Buradaki testler mesaj yolunu uçtan uca
 *  koşturuyor; geriye yalnızca sayfanın GÖRÜNÜŞÜ kalıyor, o gerçekten göz istiyor.
 *
 *  KÜLTÜR: JSON her zaman nokta ondalıklı. tr-TR altında "12.5" yanlışlıkla 125
 *  okunursa harf yüksekliği on katına çıkar. Bu depo bu hatayı bir kez yaşadı
 *  (CLAUDE.md, değişmez #4), o yüzden köprüde de ölçülüyor - tahmin edilmiyor.
 */

using System.Web.Script.Serialization;
using GrblPlotter.WebUI;
using Xunit;

namespace GrblPlotter.Tests
{
    public class TextBridgeTests
    {
        private static JavaScriptSerializer Json => new JavaScriptSerializer();

        /// <summary>Köprüyü çağırır ve cevabı sözlük olarak döner.</summary>
        private static System.Collections.Generic.Dictionary<string, object> Send(
            TextBridge bridge, string message)
        {
            string reply = bridge.Handle(message);
            Assert.NotNull(reply);
            return Json.Deserialize<System.Collections.Generic.Dictionary<string, object>>(reply);
        }

        private const string HersheyRequest =
            "{\"type\":\"generate\",\"request\":{" +
            "\"useHershey\":true,\"fontName\":\"Sans 1-stroke\",\"text\":\"GRBL\"," +
            "\"fontSize\":10,\"letterDistance\":1,\"lineDistance\":12," +
            "\"alignment\":\"left\",\"outline\":true,\"colorHtml\":\"#000000\"}}";

        [Fact]
        public void Load_returns_fonts_and_values()
        {
            TestEnv.Reset();
            var reply = Send(new TextBridge(), "{\"type\":\"load\"}");

            Assert.Equal("state", reply["type"]);
            Assert.NotEmpty((System.Collections.IEnumerable)reply["hersheyFonts"]);
            Assert.NotNull(reply["values"]);
            Assert.NotNull(reply["device"]);
        }

        /// <summary>
        /// Sayfanın yazarken sorduğu soru: bu fontta bu harfler var mı? Boş cevap
        /// gelirse uyarı hiç görünmez - yani sessiz başarısızlık geri döner.
        /// </summary>
        [Fact]
        public void Check_reports_missing_turkish_characters()
        {
            TestEnv.Reset();
            var reply = Send(new TextBridge(),
                "{\"type\":\"check\",\"font\":\"Sans 1-stroke\",\"text\":\"Çınar\"}");

            string missing = (string)reply["missing"];
            Assert.Contains("Ç", missing);
            Assert.Contains("ı", missing);
            Assert.DoesNotContain("n", missing);      // ASCII harfler çiziliyor
        }

        [Fact]
        public void Check_stays_quiet_for_ascii()
        {
            TestEnv.Reset();
            var reply = Send(new TextBridge(),
                "{\"type\":\"check\",\"font\":\"Sans 1-stroke\",\"text\":\"CINAR\"}");

            Assert.Equal("", (string)reply["missing"]);
        }

        /// <summary>
        /// Uçtan uca: mesaj gelir, G-code üretilir, Generated tetiklenir. Generated
        /// tetiklenmezse MainForm eklemeyi hiç yapmaz - kullanıcı düğmeye basar,
        /// hiçbir şey olmaz. Derleyicinin göremeyeceği türden bir kopukluk.
        /// </summary>
        [Fact]
        public void Generate_produces_gcode_and_raises_event()
        {
            TestEnv.Reset();
            TextBridge bridge = new TextBridge();

            int raised = 0;
            bridge.Generated += (s, e) => raised++;

            var reply = Send(bridge, HersheyRequest);

            Assert.True((bool)reply["ok"]);
            Assert.True((int)reply["lines"] > 10);
            Assert.Equal(1, raised);
            Assert.Contains("G01", Graphic.GCode.ToString());     // kesme hareketi var
        }

        [Fact]
        public void Generate_without_font_reports_failure()
        {
            TestEnv.Reset();
            TextBridge bridge = new TextBridge();

            int raised = 0;
            bridge.Generated += (s, e) => raised++;

            var reply = Send(bridge,
                "{\"type\":\"generate\",\"request\":{\"useHershey\":true,\"text\":\"GRBL\"}}");

            Assert.False((bool)reply["ok"]);
            Assert.Equal(0, raised);      // basarisizlikta ekleme tetiklenmemeli
        }

        /// <summary>
        /// tr-TR altında "12.5" hâlâ 12.5 olmalı. Virgül kültüründe nokta binlik
        /// ayracı sayılırsa 125 okunur ve harfler on kat büyür - sessizce.
        /// </summary>
        [Fact]
        public void Decimal_point_survives_turkish_culture()
        {
            TestEnv.Reset("tr-TR");
            TextBridge bridge = new TextBridge();

            Send(bridge, "{\"type\":\"generate\",\"request\":{" +
                 "\"useHershey\":true,\"fontName\":\"Sans 1-stroke\",\"text\":\"A\"," +
                 "\"fontSize\":12.5,\"letterDistance\":0,\"lineDistance\":15," +
                 "\"alignment\":\"left\",\"outline\":true,\"colorHtml\":\"#000000\"}}");

            string small = Graphic.GCode.ToString();

            TestEnv.Reset("tr-TR");
            Send(new TextBridge(), "{\"type\":\"generate\",\"request\":{" +
                 "\"useHershey\":true,\"fontName\":\"Sans 1-stroke\",\"text\":\"A\"," +
                 "\"fontSize\":125,\"letterDistance\":0,\"lineDistance\":150," +
                 "\"alignment\":\"left\",\"outline\":true,\"colorHtml\":\"#000000\"}}");

            string large = Graphic.GCode.ToString();

            /* 12.5 ile 125 aynı çıktıyı veriyorsa nokta yutulmuş demektir. */
            Assert.NotEqual(small, large);

            /* Ve hiçbir hareket satırında virgül olmamalı - GRBL "X10,5" kabul etmez.
             * Yorum satırlarında virgül olabilir, o yüzden yalnızca G ile başlayan
             * satırlara bakılıyor. */
            foreach (string line in small.Split('\n'))
            {
                if (line.StartsWith("G"))
                    Assert.DoesNotContain(",", line);
            }
        }

        /// <summary>
        /// Değerler Properties.Settings'e yazılmalı: eski formda bunu DataBindings
        /// yapıyordu ve iki ekran aynı ayarları paylaşıyor. Yazılmazsa web ekranında
        /// girilen boyut eski formu açınca kayboluyor.
        /// </summary>
        [Fact]
        public void Generate_persists_values_for_the_old_form()
        {
            TestEnv.Reset();
            Send(new TextBridge(), HersheyRequest);

            Assert.Equal("GRBL", GrblPlotter.Properties.Settings.Default.createTextFontText);
            Assert.Equal("Sans 1-stroke", GrblPlotter.Properties.Settings.Default.createTextHersheyFontName);
            Assert.Equal(10m, GrblPlotter.Properties.Settings.Default.createTextHersheyFontSize);
        }

        /// <summary>Bozuk JSON köprüyü düşürmemeli - sayfa her şeyi gönderebilir.</summary>
        [Fact]
        public void Malformed_message_is_ignored()
        {
            TestEnv.Reset();
            TextBridge bridge = new TextBridge();

            Assert.Null(bridge.Handle("{bu json degil"));
            Assert.Null(bridge.Handle("{\"type\":\"bilinmeyen\"}"));
        }
    }
}
