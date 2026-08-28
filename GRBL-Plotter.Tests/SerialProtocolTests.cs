/*  GRBL protokol katmanının davranışını dondurur.
 *
 *  Bu testler, ControlSerialForm'un içinden GrblConnection servisini çıkarmadan ÖNCE
 *  kuruldu. Import tarafındaki golden'larla aynı mantık: kaydedilmiş bir denetleyici
 *  oturumu besleniyor, ortaya çıkan durum donduruluyor. Ayrım sırasında bu dosyalar
 *  değişirse davranış bozulmuş demektir.
 *
 *  Donanım gerekmiyor - satırlar doğrudan ayrıştırıcıya veriliyor.
 */

using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;

namespace GrblPlotter.Tests
{
    public class SerialProtocolTests
    {
        /// <summary>Gerçek bir GRBL v1.1 oturumundan alınabilecek yanıt dizileri.</summary>
        public static IEnumerable<object[]> Sessions => new[]
        {
            new object[] { "startup" },
            new object[] { "status-idle" },
            new object[] { "status-run-wpos" },
            new object[] { "status-alarm" },
            new object[] { "error-and-ok" },
            new object[] { "axes-4th" },
            new object[] { "reset-after-status" },
        };

        private static string[] Lines(string name)
        {
            switch (name)
            {
                case "startup":
                    return new[] { "Grbl 1.1f ['$' for help]", "ok" };

                case "status-idle":
                    return new[] { "<Idle|MPos:0.000,0.000,0.000|FS:0,0>" };

                case "status-run-wpos":
                    // WPos verildiginde WCO'dan makine konumu turetilmeli
                    return new[]
                    {
                        "<Idle|MPos:10.000,20.000,0.000|FS:0,0|WCO:1.000,2.000,0.000>",
                        "<Run|WPos:9.000,18.000,0.000|FS:500,0>",
                    };

                case "status-alarm":
                    return new[] { "ALARM:1", "<Alarm|MPos:0.000,0.000,0.000|FS:0,0>" };

                case "error-and-ok":
                    return new[] { "error:20", "ok", "ok" };

                case "axes-4th":
                    return new[] { "<Idle|MPos:1.000,2.000,3.000,4.000|FS:0,0>" };

                case "reset-after-status":
                    // Once durum alanlarini doldur, sonra karsilama mesajiyla reset et.
                    // ProcessWelcomeMessage etiketleri temizliyordu ama connection.Machine'i
                    // temizlemiyordu; bu oturum o farki gorunur kiliyor.
                    return new[]
                    {
                        "<Run|MPos:5.000,6.000,0.000|FS:800,1000|Bf:14,127|Ln:99|Ov:100,100,100>",
                        "Grbl 1.1f ['$' for help]",
                    };

                default:
                    throw new KeyNotFoundException("Bilinmeyen oturum: " + name);
            }
        }

        [Theory]
        [MemberData(nameof(Sessions))]
        public void Session_state_matches_golden(string session)
        {
            string actual;
            using (SerialHarness h = new SerialHarness())
            {
                h.Feed(Lines(session));
                // Golden geri okunurken Normalize'dan geçiyor; actual da geçmeli,
                // yoksa yalnızca satır sonu farkı testi düşürür.
                actual = ImportGoldenTests.Normalize(h.Snapshot());
            }

            string name = "serial-" + session;
            Assert.Equal(ImportGoldenTests.ReadOrCreateGolden(name, actual, ".txt"), actual);
        }

        [Fact]
        public void Harness_is_isolated_between_runs()
        {
            // Grbl statik; koşum sıfırlamazsa testler birbirini kirletir.
            string first;
            using (SerialHarness h = new SerialHarness())
            {
                h.Feed("<Idle|MPos:7.000,8.000,9.000|FS:0,0>");
                first = h.Snapshot();
            }
            using (SerialHarness h = new SerialHarness())
            {
                Assert.DoesNotContain("7.000", h.Snapshot());
            }
            Assert.Contains("7.000", first);
        }
    }
}
