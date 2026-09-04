/*  Hazırlık paneli — artık ana pencerenin sol yuvasında gömülü.
 *
 *  BU KÖPRÜ İKİ KEZ SESSİZCE YANLIŞ ÇALIŞTI ve ikisini de kullanıcı buldu:
 *
 *    1. Genişlik tool.GroupWidth'ten okunup GroupWidth'e yazılıyordu; cihaz
 *       profili etkinken GetToolDiameter başka bir alandan okuyor, yani değeri
 *       değiştirmek hiçbir şey yapmıyordu.
 *    2. "Araç tablosunu uygula" anahtarı importGCToolDefNrUse'a bağlanmıştı —
 *       o "sabit araç numarası kullan" demek. Motorun gerçekten okuduğu ayar
 *       importGCToolListUse (Graphic2GCode.cs:160).
 *
 *  İkisinin ortak yanı: derleyici yakalayamaz, ekran doğru görünür, yalnızca
 *  SONUÇ yanlış çıkar. Buradaki testler o iki bağlantıyı yazılı hale getiriyor.
 *
 *  Sınır: testler ayarın DOĞRU ayar olduğunu kanıtlayamaz, yalnızca bağın
 *  bozulmadığını. Doğruluğun kaynağı yukarıdaki dosya:satır — motoru
 *  değiştiren kişi buraya da bakmalı.
 */

using System.Collections.Generic;
using System.Web.Script.Serialization;
using GrblPlotter.WebUI;
using Xunit;

namespace GrblPlotter.Tests
{
    public class PrepareBridgeTests
    {
        private static Dictionary<string, object> Send(PrepareBridge bridge, string message)
        {
            string reply = bridge.Handle(message);
            Assert.NotNull(reply);
            return new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(reply);
        }

        [Fact]
        public void Load_returns_layers_size_and_properties()
        {
            TestEnv.Reset();
            var reply = Send(new PrepareBridge(), "{\"type\":\"load\"}");

            Assert.Equal("state", reply["type"]);
            Assert.NotNull(reply["layers"]);
            Assert.NotNull(reply["widthSource"]);

            var size = (Dictionary<string, object>)reply["size"];
            foreach (string key in new[] { "x", "y", "z", "loaded" })
                Assert.True(size.ContainsKey(key), key);

            var props = (Dictionary<string, object>)reply["properties"];
            foreach (string key in new[] { "widthFromToolTable", "sortByDistance", "origin", "unitMm" })
                Assert.True(props.ContainsKey(key), key);
        }

        /// <summary>
        /// "Araç tablosunu uygula" ile motorun okuduğu ayar arasındaki bağ.
        /// Yanlış ayara bağlandığında ekran çalışıyor görünüyordu ve kullanıcı
        /// değeri değiştirdiğinde hiçbir şey olmuyordu — iki kez bildirdi.
        /// </summary>
        [Fact]
        public void Tool_table_toggle_writes_the_setting_the_engine_reads()
        {
            TestEnv.Reset();
            var bridge = new PrepareBridge();

            Properties.Settings.Default.importGCToolListUse = false;
            Send(bridge, "{\"type\":\"setProperty\",\"key\":\"widthFromToolTable\",\"value\":true}");
            Assert.True(Properties.Settings.Default.importGCToolListUse);

            Send(bridge, "{\"type\":\"setProperty\",\"key\":\"widthFromToolTable\",\"value\":false}");
            Assert.False(Properties.Settings.Default.importGCToolListUse);

            /* "Sabit araç numarası" AYRI bir ayar ve buna dokunulmamalı - ilk
             * yazışta anahtar yanlışlıkla ona bağlanmıştı. */
            Assert.False(Properties.Settings.Default.importGCToolDefNrUse);
        }

        [Theory]
        [InlineData("sortByDistance")]
        [InlineData("origin")]
        [InlineData("unitMm")]
        public void Property_round_trips_through_the_state(string key)
        {
            TestEnv.Reset();
            var bridge = new PrepareBridge();

            var on = Send(bridge, "{\"type\":\"setProperty\",\"key\":\"" + key + "\",\"value\":true}");
            Assert.True((bool)((Dictionary<string, object>)on["properties"])[key]);

            var off = Send(bridge, "{\"type\":\"setProperty\",\"key\":\"" + key + "\",\"value\":false}");
            Assert.False((bool)((Dictionary<string, object>)off["properties"])[key]);
        }

        /// <summary>
        /// Bunlar içe aktarma ayarı: zaten üretilmiş G-code'u değiştirmiyorlar.
        /// Dosya yeniden okunmazsa kullanıcı ayarı değiştirir ve hiçbir şey olmaz.
        /// </summary>
        [Fact]
        public void Changing_a_property_asks_for_a_reimport()
        {
            TestEnv.Reset();
            var bridge = new PrepareBridge();

            int asked = 0;
            bridge.ReimportNeeded += (s, e) => asked++;

            Send(bridge, "{\"type\":\"setProperty\",\"key\":\"origin\",\"value\":true}");

            Assert.Equal(1, asked);
        }

        [Fact]
        public void Unknown_property_is_refused_without_a_reimport()
        {
            TestEnv.Reset();
            var bridge = new PrepareBridge();

            int asked = 0;
            bridge.ReimportNeeded += (s, e) => asked++;

            var reply = Send(bridge, "{\"type\":\"setProperty\",\"key\":\"lazerGucu\",\"value\":true}");

            Assert.Equal("error", reply["type"]);
            Assert.Equal(0, asked);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-1.5)]
        public void Width_must_be_positive(double width)
        {
            TestEnv.Reset();
            var bridge = new PrepareBridge();

            int asked = 0;
            bridge.ReimportNeeded += (s, e) => asked++;

            var reply = Send(bridge,
                "{\"type\":\"setWidth\",\"tool\":1,\"width\":" +
                width.ToString(System.Globalization.CultureInfo.InvariantCulture) + "}");

            Assert.Equal("error", reply["type"]);
            Assert.Equal(0, asked);
        }

        [Fact]
        public void Unknown_tool_is_refused()
        {
            TestEnv.Reset();
            var bridge = new PrepareBridge();

            int asked = 0;
            bridge.ReimportNeeded += (s, e) => asked++;

            var reply = Send(bridge, "{\"type\":\"setWidth\",\"tool\":9999,\"width\":0.5}");

            Assert.Equal("error", reply["type"]);
            Assert.Equal(0, asked);
        }

        /// <summary>
        /// JSON her zaman nokta ondalıklı. tr-TR altında 0.35 değeri 35 okunursa
        /// kalem yüz kat kalınlaşır — bu deponun bir kez yaşadığı hatanın aynısı
        /// (CLAUDE.md, değişmez #4).
        /// </summary>
        [Fact]
        public void Width_is_read_with_an_invariant_decimal_point()
        {
            TestEnv.Reset("tr-TR");

            /* TestEnv.Reset arac listesini de sifirliyor (ToolList sizintisi -
             * CLAUDE.md), yani liste BOS geliyor. Genisligin nereye yazildigini
             * gormek icin bir kalem gerekiyor; testin kendi kalemini koymasi
             * hem deterministik hem de neyi olctugunu acik birakiyor. */
            ToolList.toolListArray.Add(new ToolProperty { ToolNr = 7, GroupWidth = 1.0f });

            var bridge = new PrepareBridge();
            const int tool = 7;

            var reply = Send(bridge,
                "{\"type\":\"setWidth\",\"tool\":" + tool + ",\"width\":0.35}");

            Assert.Equal("state", reply["type"]);
            Assert.Equal(0.35, WidthOf(reply, tool), 3);
        }

        /// <summary>
        /// Gömülü panel hep açık: dosya yüklenince katman listesi kendiliğinden
        /// tazelenmeli. Bağımsız pencerede fark edilmiyordu çünkü pencere
        /// dosyadan SONRA açılıyordu.
        /// </summary>
        [Fact]
        public void PushState_hands_out_serialized_state()
        {
            TestEnv.Reset();
            var bridge = new PrepareBridge();

            string payload = null;
            bridge.StateChanged += (s, json) => payload = json;
            bridge.PushState();

            Assert.NotNull(payload);
            var state = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(payload);
            Assert.Equal("state", state["type"]);
        }

        [Fact]
        public void PushState_without_listener_is_silent()
        {
            TestEnv.Reset();
            new PrepareBridge().PushState();
        }

        [Fact]
        public void Broken_json_does_not_throw()
        {
            TestEnv.Reset();
            Assert.Null(new PrepareBridge().Handle("{"));
        }

        private static double WidthOf(Dictionary<string, object> state, int tool)
        {
            foreach (Dictionary<string, object> layer in (System.Collections.IEnumerable)state["layers"])
                if ((int)layer["tool"] == tool)
                    return System.Convert.ToDouble(layer["width"],
                        System.Globalization.CultureInfo.InvariantCulture);

            throw new Xunit.Sdk.XunitException("Kalem durumda yok: " + tool);
        }

        /// <summary>
        /// "Çalıştırmaya geç" kipi KÖPRÜDE uygulanmıyor, yalnızca haber
        /// veriliyor — kip anahtarıyla aynı gerekçe: tek doğru kaynak
        /// MainForm.ApplyMode, ve köprü kendi kararını verirse form reddettiğinde
        /// ikisi ayrışır.
        /// </summary>
        [Fact]
        public void Switch_to_run_is_only_announced()
        {
            TestEnv.Reset();
            var bridge = new PrepareBridge();

            int asked = 0;
            bridge.SwitchToRun += (s, e) => asked++;

            var reply = Send(bridge, "{\"type\":\"switchToRun\"}");

            Assert.Equal(1, asked);
            Assert.Equal("state", reply["type"]);
        }

        /// <summary>
        /// Geçiş isteği yeniden içe aktarma TETİKLEMEMELİ - kip değiştirmek
        /// dosyaya dokunmuyor, ve gereksiz bir yeniden okuma büyük bir dosyada
        /// saniyeler sürer.
        /// </summary>
        [Fact]
        public void Switch_to_run_does_not_reimport()
        {
            TestEnv.Reset();
            var bridge = new PrepareBridge();

            int reimports = 0;
            bridge.ReimportNeeded += (s, e) => reimports++;

            Send(bridge, "{\"type\":\"switchToRun\"}");

            Assert.Equal(0, reimports);
        }    }
}
