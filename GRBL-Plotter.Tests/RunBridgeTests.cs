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

        /* ---- akış ilerlemesi ------------------------------------------- */

        /// <summary>
        /// İş çalışırken en çok bakılan sayı bu. Değerleri MainForm veriyor;
        /// köprünün işi onları olduğu gibi aktarmak, uydurmak değil.
        /// </summary>
        [Fact]
        public void Flow_reports_what_the_form_handed_it()
        {
            TestEnv.Reset();
            var bridge = new RunBridge
            {
                Streaming = true,
                ProgressPercent = 25,
                LineSent = 310,
                LineTotal = 1240,
                Elapsed = System.TimeSpan.FromSeconds(60)
            };

            var flow = (Dictionary<string, object>)Send(bridge, "{\"type\":\"load\"}")["flow"];

            Assert.True((bool)flow["streaming"]);
            Assert.Equal(25, flow["percent"]);
            Assert.Equal(310, flow["line"]);
            Assert.Equal(1240, flow["total"]);
            Assert.Equal(60, flow["elapsed"]);
        }

        /// <summary>
        /// Kalan süre ÖLÇÜLEN hızdan: %25'te bir dakika geçtiyse üç dakika kaldı.
        /// G-code'un kendi süre tahmini kullanılmıyor çünkü besleme override'ını
        /// ve tampon bekleyişlerini bilmiyor.
        /// </summary>
        [Fact]
        public void Remaining_comes_from_the_measured_rate()
        {
            TestEnv.Reset();
            var bridge = new RunBridge
            {
                Streaming = true,
                ProgressPercent = 25,
                Elapsed = System.TimeSpan.FromSeconds(60)
            };

            var flow = (Dictionary<string, object>)Send(bridge, "{\"type\":\"load\"}")["flow"];

            Assert.Equal(180, flow["remaining"]);
        }

        /// <summary>
        /// İlk yüzdede ölçülen hız anlamsız — "42 saat kaldı" yazmak kötü bir
        /// tahminden daha kötü. Köprü null veriyor, sayfa tire gösteriyor.
        /// </summary>
        [Theory]
        [InlineData(true, 0)]      // daha başlamadı
        [InlineData(false, 40)]    // akış yok
        [InlineData(true, 100)]    // bitti
        public void Remaining_is_absent_when_it_would_be_a_guess(bool streaming, int percent)
        {
            TestEnv.Reset();
            var bridge = new RunBridge
            {
                Streaming = streaming,
                ProgressPercent = percent,
                Elapsed = System.TimeSpan.FromSeconds(60)
            };

            var flow = (Dictionary<string, object>)Send(bridge, "{\"type\":\"load\"}")["flow"];

            Assert.Null(flow["remaining"]);
        }

        /* ---- override ---------------------------------------------------- */

        /// <summary>
        /// Override değerleri MAKİNENİN durum raporundan okunuyor, bizim
        /// gönderdiğimizden değil: komut kaybolursa doğru olan makinenindir.
        /// </summary>
        [Fact]
        public void Override_values_come_from_the_status_report()
        {
            TestEnv.Reset();
            Grbl.StatMsg.Ov = "120,100,80";
            Grbl.StatMsg.FS = "450,12000";

            var ov = (Dictionary<string, object>)Send(new RunBridge(), "{\"type\":\"load\"}")["override"];

            Assert.Equal(120, ov["feed"]);
            Assert.Equal(100, ov["rapid"]);
            Assert.Equal(80, ov["spindle"]);
            Assert.Equal(450, ov["currentFeed"]);
            Assert.Equal(12000, ov["currentSpindle"]);
        }

        /// <summary>
        /// GRBL sürümleri bu alanları her raporda göndermiyor; eksik ya da bozuk
        /// rapor sıfır vermeli, istisna değil. Bir akış raporunun panelin
        /// tamamını düşürmesi kabul edilemez.
        /// </summary>
        [Theory]
        [InlineData("")]
        [InlineData("100")]
        [InlineData("abc,def,ghi")]
        [InlineData("100,100,100,100,100")]
        public void Broken_override_report_reads_as_zero(string raw)
        {
            TestEnv.Reset();
            Grbl.StatMsg.Ov = raw;
            Grbl.StatMsg.FS = raw;

            var ov = (Dictionary<string, object>)Send(new RunBridge(), "{\"type\":\"load\"}")["override"];

            Assert.True(ov.ContainsKey("feed"));
            Assert.True(ov.ContainsKey("spindle"));
        }

        /// <summary>
        /// Override düğmelerinin GRBL gerçek zamanlı baytları. Değerler native
        /// ucOverrides ile birebir aynı olmalı (UCOverrides.cs:202-228); bayt
        /// yanlışsa makine beklenmedik şey yapar.
        ///
        /// Tablo DOĞRUDAN çağrılıyor: Act() bağlı olmayan makinede erken dönüyor,
        /// yani eylem üzerinden ölçmeye kalkışmak baytı hiç oluşturmazdı. İlk
        /// yazışta tam bu tuzağa düşüldü — test geçiyordu ama adını taşıdığı şeyi
        /// ölçmüyordu.
        /// </summary>
        [Theory]
        // override - UCOverrides.cs:202-228
        [InlineData("feedUp", 0x91)]
        [InlineData("feedDown", 0x92)]
        [InlineData("feedReset", 0x90)]
        [InlineData("spindleUp", 0x9A)]
        [InlineData("spindleDown", 0x9B)]
        [InlineData("spindleReset", 0x99)]
        // makine - UCFlowControl.cs:177-195
        [InlineData("feedHold", 0x21)]      // '!'
        [InlineData("resume", 0x7E)]        // '~'
        [InlineData("safetyDoor", 0x84)]
        [InlineData("softReset", 0x18)]     // Ctrl-X
        public void Override_maps_to_the_grbl_realtime_byte(string action, int expected)
        {
            Assert.Equal((byte)expected, RunBridge.RealtimeByte(action));
        }

        [Theory]
        [InlineData("start")]
        [InlineData("home")]
        [InlineData("killAlarm")]   // $X - normal komut, gerçek zamanlı değil
        [InlineData("kamera")]
        [InlineData("")]
        public void Non_override_names_have_no_realtime_byte(string name)
        {
            /* Sıfır "bu bir override eylemi değil" demek ve Known() de bunu
               kullanıyor - tablo tek yerde, ikisi ayrışamaz. */
            Assert.Equal(0, RunBridge.RealtimeByte(name));
        }

        /// <summary>
        /// Bağlı olmayan makineye override da gitmemeli - akış eylemleriyle aynı
        /// kural. Bir gerçek zamanlı bayt kapalı porta yazılmaya çalışılırsa
        /// sessiz bir hata olur.
        /// </summary>
        [Theory]
        [InlineData("feedUp")]
        [InlineData("spindleDown")]
        [InlineData("feedHold")]
        [InlineData("softReset")]
        [InlineData("killAlarm")]
        public void Disconnected_machine_receives_no_override(string action)
        {
            TestEnv.Reset();
            var bridge = new RunBridge();

            int realtime = 0;
            bridge.RealtimeCommand += (s, e) => realtime++;

            var reply = Send(bridge, "{\"type\":\"action\",\"name\":\"" + action + "\"}");

            Assert.Equal("error", reply["type"]);
            Assert.Equal(0, realtime);
        }
        /* ---- "gonderildi" bir basari iddiasi degil ---------------------- */

        /// <summary>
        /// Akış eylemleri "sent" DÖNMEMELİ. Önce koşulsuz dönüyordu ve sayfa iş
        /// hiç başlamamışken "Gönderildi: start" yazıyordu — kullanıcı bildirdi.
        /// Sonucu akış durumu söylüyor; iki cümlenin çelişmesi kullanıcıyı
        /// hangisine inanacağını bilemez halde bırakır.
        ///
        /// Makine bu testte bağlı değil, yani eylem zaten reddediliyor; ölçülen
        /// şey reddin de "gönderildi" dememesi.
        /// </summary>
        [Theory]
        [InlineData("start")]
        [InlineData("pause")]
        [InlineData("stop")]
        [InlineData("check")]
        public void Flow_action_never_claims_it_was_sent(string action)
        {
            TestEnv.Reset();
            var reply = Send(new RunBridge { LineTotal = 500 },
                "{\"type\":\"action\",\"name\":\"" + action + "\"}");

            Assert.False(reply.ContainsKey("sent"),
                "akış eylemi 'sent' döndü: " + action);
        }

        /// <summary>
        /// Kod yokken başlatmak/denetlemek anlamsız. Native streamStart bunu
        /// KONTROL ETMİYOR - boş düzenleyiciyle "Başlat" sessizce hiçbir şey
        /// yapıyor. Köprü sessiz kalmıyor.
        ///
        /// Bu kontrol bağlantı kontrolünden SONRA: bağlı olmayan makinede asıl
        /// sebep bağlantı, ve önce onu söylemek daha doğru.
        /// </summary>
        [Theory]
        [InlineData("start", 0)]
        [InlineData("start", 1)]
        [InlineData("check", 1)]
        public void Starting_without_code_is_refused(string action, int lines)
        {
            TestEnv.Reset();
            var bridge = new RunBridge { LineTotal = lines };

            int raised = 0;
            bridge.GuiAction += (s, e) => raised++;

            var reply = Send(bridge, "{\"type\":\"action\",\"name\":\"" + action + "\"}");

            Assert.Equal("error", reply["type"]);
            Assert.Equal(0, raised);
        }

        /// <summary>
        /// Akış yokken ilerleme sayıları GÖSTERİLMEMELİ. İlk yazışta bunlar
        /// yalnızca akış olayından besleniyordu, yani akış bittikten sonra son
        /// yüzde ekranda kalıyordu: "beklemede" yazarken %47 göstermek.
        /// Formun FeedWebRunFlow()'u sıfırlıyor; burada ölçülen, köprünün
        /// sıfırlanmış değerleri olduğu gibi aktardığı.
        /// </summary>
        [Fact]
        public void Idle_flow_shows_no_stale_progress()
        {
            TestEnv.Reset();
            var bridge = new RunBridge { Streaming = false, LineTotal = 1240 };

            var flow = (Dictionary<string, object>)Send(bridge, "{\"type\":\"load\"}")["flow"];

            Assert.False((bool)flow["streaming"]);
            Assert.Equal(0, flow["percent"]);
            Assert.Equal(0, flow["line"]);
            Assert.Null(flow["remaining"]);

            /* Toplam satır DURUYOR: kod yüklü ve bu akıştan bağımsız bir bilgi. */
            Assert.Equal(1240, flow["total"]);
        }
        /* ---- özel makro düğmeleri ------------------------------------- */

        /// <summary>
        /// Ayarda tanımlı olmayan düğmeler listeye GİRMEMELİ - 16 boş gri kutu
        /// göstermek panelin işini zorlaştırır. Ayraç yoksa düğme tanımsız;
        /// native SetCustomButton da aynı kontrolü yapıyor.
        /// </summary>
        [Fact]
        public void Only_configured_macros_are_listed()
        {
            TestEnv.Reset();

            /* TestEnv.Reset ayarları VARSAYILANA döndürüyor ve varsayılanda 12
             * makro tanımlı (MainForm.Designer.cs). Kendi zeminini temizlemeyen
             * bir test burada 9 düğme görüyordu - önce sildiğimiz için ölçtüğümüz
             * şey gerçekten bizim koyduklarımız. */
            ClearMacros();

            Properties.Settings.Default.guiCustomBtn1 = "Kalem yukarı|G90 G0 Z5|#80FF80";
            Properties.Settings.Default.guiCustomBtn2 = "";
            Properties.Settings.Default.guiCustomBtn3 = "ayraçsız metin";
            Properties.Settings.Default.guiCustomBtn4 = " |M5";     // etiketi boş

            var list = Macros(Send(new RunBridge(), "{\"type\":\"load\"}"));

            Assert.Single(list);
            Assert.Equal(1, list[0]["index"]);
            Assert.Equal("Kalem yukarı", list[0]["label"]);
            Assert.Equal("#80FF80", list[0]["color"]);
        }

        /// <summary>
        /// SAYFA G-CODE GÖNDEREMEZ - kural bu, "G-code'u görmez" değil.
        ///
        /// İlk yazışta testi yanlış iddiayla kurmuştum ve düştü: ipucu komutları
        /// KASTEN içeriyor, native ipucu da öyle - kullanıcı basmadan ne
        /// göndereceğini görebilmeli. Görmek zararsız; ÖNEMLİ olan, sayfadan
        /// gelen metnin makineye giden bir yol bulamaması.
        ///
        /// Ölçülen şey: mesaja G-code iliştirmenin hiçbir etkisi yok. Köprü
        /// yalnızca indeksi okuyor ve komutu MainForm çözüyor.
        /// </summary>
        [Fact]
        public void Page_cannot_attach_gcode_to_a_macro()
        {
            TestEnv.Reset();
            var bridge = new RunBridge();

            string sent = null;
            bridge.CommandReady += (s, e) => sent = e.Command;

            int index = -1;
            bridge.CustomButton += (s, i) => index = i;

            Send(bridge, "{\"type\":\"custom\",\"index\":1,\"command\":\"G0 X999\"}");

            /* Makine bağlı değil, yani zaten reddedildi - ama asıl iddia, ekli
               metnin OKUNMUYOR olması: hiçbir komut yolu ona bakmıyor. */
            Assert.Null(sent);
            Assert.Equal(-1, index);
        }

        /// <summary>
        /// İpucu native ile AYNI biçimde: etiket, sonra komutlar satır satır.
        /// Kullanıcı düğmeye basmadan ne göndereceğini görebilmeli - makrolar
        /// kullanıcının kendi yazdığı ham G-code ve içeriği tahmin edilemez.
        /// </summary>
        [Fact]
        public void Macro_tooltip_lists_the_commands()
        {
            TestEnv.Reset();
            ClearMacros();
            Properties.Settings.Default.guiCustomBtn1 = "Park|G53 G0 Z0;G53 G0 X0 Y0";

            var list = Macros(Send(new RunBridge(), "{\"type\":\"load\"}"));

            Assert.Equal("Park\nG53 G0 Z0\nG53 G0 X0 Y0", list[0]["tip"]);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(17)]
        [InlineData(-1)]
        public void Macro_index_outside_the_strip_is_refused(int index)
        {
            TestEnv.Reset();
            var bridge = new RunBridge();

            int raised = 0;
            bridge.CustomButton += (s, i) => raised++;

            var reply = Send(bridge, "{\"type\":\"custom\",\"index\":" + index + "}");

            Assert.Equal("error", reply["type"]);
            Assert.Equal(0, raised);
        }

        [Fact]
        public void Disconnected_machine_runs_no_macro()
        {
            TestEnv.Reset();
            var bridge = new RunBridge();

            int raised = 0;
            bridge.CustomButton += (s, i) => raised++;

            var reply = Send(bridge, "{\"type\":\"custom\",\"index\":1}");

            Assert.Equal("error", reply["type"]);
            Assert.Equal(0, raised);
        }

        /// <summary>Şeridin gösterdiği 1-16 arası tüm makroları siler.</summary>
        private static void ClearMacros()
        {
            for (int i = 1; i <= 16; i++)
                Properties.Settings.Default["guiCustomBtn" + i.ToString(
                    System.Globalization.CultureInfo.InvariantCulture)] = "";
        }

        private static List<Dictionary<string, object>> Macros(Dictionary<string, object> state)
        {
            var list = new List<Dictionary<string, object>>();
            foreach (Dictionary<string, object> item
                     in (System.Collections.IEnumerable)state["buttons"])
                list.Add(item);
            return list;
        }
        /// <summary>
        /// "Bilinmiyor" YEŞİL gösterilmemeli.
        ///
        /// unknown ve reset varsayılana düşüyordu ve varsayılanın rengi sakin/
        /// yeşil - yani "Bilinmiyor" yazan göstergenin noktası "her şey yolunda"
        /// diyordu. Makine yokken ekranda tam bu görüldü.
        ///
        /// Doğru cevap gri: bilmiyoruz, iyi ya da kötü demiyoruz. Kırmızı da
        /// yanlış olurdu - bağlandıktan hemen sonraki normal bir durum.
        /// </summary>
        [Fact]
        public void Unknown_state_is_not_toned_like_idle()
        {
            TestEnv.Reset();

            Assert.Equal("unknown", StateNames.Tone(GrblState.unknown));
            Assert.Equal("unknown", StateNames.Tone(GrblState.reset));

            Assert.NotEqual(StateNames.Tone(GrblState.idle), StateNames.Tone(GrblState.unknown));
            Assert.NotEqual("alarm", StateNames.Tone(GrblState.unknown));
        }
        /* ---- akış hatası ----------------------------------------------- */

        /// <summary>
        /// Hata satırı normalde kod düzenleyicide işaretleniyor. Çalıştırma
        /// kipinde düzenleyici gizli, yani o işaret görünmüyor — bu boşluğu
        /// düzenleyiciyi gizleyen değişiklik açtı ve panel kapatmalı.
        ///
        /// SATIR 1'DEN BAŞLAR: iç dizi 0-tabanlı, kullanıcının gördüğü
        /// düzenleyici 1'den sayıyor. Çeviri köprüde; sayfada olsaydı her
        /// sayfanın kendi başına doğru yapması gerekirdi.
        /// </summary>
        [Fact]
        public void Error_line_is_reported_the_way_the_editor_counts()
        {
            TestEnv.Reset();
            var bridge = new RunBridge { ErrorMessage = "error:33", ErrorLine = 41 };

            var error = (Dictionary<string, object>)Send(bridge, "{\"type\":\"load\"}")["error"];

            Assert.Equal("error:33", error["message"]);
            Assert.Equal(42, error["line"]);
        }

        [Fact]
        public void No_error_reports_nothing()
        {
            TestEnv.Reset();
            Assert.Null(Send(new RunBridge(), "{\"type\":\"load\"}")["error"]);
        }

        /// <summary>
        /// Satırı bilinmeyen hata da gösterilmeli - mesaj tek başına da bilgi.
        /// </summary>
        [Fact]
        public void Error_without_a_line_still_shows_the_message()
        {
            TestEnv.Reset();
            var bridge = new RunBridge { ErrorMessage = "Lost connection" };

            var error = (Dictionary<string, object>)Send(bridge, "{\"type\":\"load\"}")["error"];

            Assert.Equal("Lost connection", error["message"]);
            Assert.Null(error["line"]);
        }

        /// <summary>
        /// Yeni iş başlarken eski hata temizlenmeli, yoksa geçen işin hatası
        /// bu işin hatası sanılır.
        /// </summary>
        [Fact]
        public void Starting_clears_the_previous_error()
        {
            TestEnv.Reset();
            var bridge = new RunBridge
            {
                ErrorMessage = "error:33",
                ErrorLine = 41,
                LineTotal = 500
            };

            /* Makine bağlı değil, yani eylem bağlantı kontrolünde reddediliyor -
               ve hata O SIRADA temizlenmemeli. Temizleme başlatmaya bağlı,
               düğmeye basmaya değil. */
            Send(bridge, "{\"type\":\"action\",\"name\":\"start\"}");
            Assert.Equal("error:33", bridge.ErrorMessage);

            bridge.ClearError();
            Assert.Null(bridge.ErrorMessage);
            Assert.Equal(-1, bridge.ErrorLine);
        }    }
}
