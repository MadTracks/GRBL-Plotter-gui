/*  Seri katmanin ayar erisimini dogrular.
 *
 *  Iki iddia var, ikisi de test edilmezse sessizce yanlis olabilir:
 *
 *  1. Saglayici gercekten Properties.Settings'e baglaniyor - kurulmayi unutursak
 *     her sey tip varsayilanina duser ve derleyici bunu yakalamaz.
 *  2. Okuma CANLI. ImportSettings anlik goruntu aliyor; burasi almiyor, cunku bir
 *     baglanti saatlerce acik kaliyor ve kullanici ortada ayar degistirebiliyor.
 */

using Xunit;

namespace GrblPlotter.Tests
{
    public class SerialSettingsTests
    {
        [Fact]
        public void Provider_reads_through_to_application_settings()
        {
            TestEnv.Reset();

            Properties.Settings.Default.grblBufferSize = 128;
            Assert.Equal(128m, SerialSettings.Current.grblBufferSize);

            Properties.Settings.Default.ctrlToolScriptGet = "M6 T1";
            Assert.Equal("M6 T1", SerialSettings.Current.ctrlToolScriptGet);
        }

        [Fact]
        public void Reads_are_live_not_snapshotted()
        {
            TestEnv.Reset();

            Properties.Settings.Default.grblBufferSize = 128;
            Assert.Equal(128m, SerialSettings.Current.grblBufferSize);

            // Anlik goruntu olsaydi burada hala 128 gorurduk.
            Properties.Settings.Default.grblBufferSize = 254;
            Assert.Equal(254m, SerialSettings.Current.grblBufferSize);
        }

        /// <summary>
        /// Son is sifir noktasi eskiden ayristirmadan dogrudan yaziliyordu. Yuvarlama
        /// da saglayiciya tasindi - eski kodla ayni deger cikmali.
        /// </summary>
        [Fact]
        public void SaveLastOffset_rounds_to_three_decimals_and_persists()
        {
            TestEnv.Reset();

            SerialSettings.Current.SaveLastOffset(
                new XyzPoint(1.23456, -2.98765, 3.0, 4.5, 5.0, 6.0), 55);

            Assert.Equal(1.235, Properties.Settings.Default.grblLastOffsetX);
            Assert.Equal(-2.988, Properties.Settings.Default.grblLastOffsetY);
            Assert.Equal(4.5, Properties.Settings.Default.grblLastOffsetA);
            Assert.Equal(55, Properties.Settings.Default.grblLastOffsetCoord);
        }

        /// <summary>
        /// Aksesuar sayaclari eskiden ayarlara METINLE indeksleniyordu
        /// (Settings.Default["grblRunTimeSpindle"]). Ad eslemesi artik saglayicida;
        /// yanlis sayaca yazmak sessizce yanlis olurdu, o yuzden ucu de sinaniyor.
        /// </summary>
        [Fact]
        public void AddRunTime_accumulates_into_the_matching_accessory()
        {
            TestEnv.Reset();
            Properties.Settings.Default.grblRunTimeSpindle = 0;
            Properties.Settings.Default.grblRunTimeFlood = 0;
            Properties.Settings.Default.grblRunTimeMist = 0;

            SerialSettings.Current.AddRunTime(AccessoryTimer.Spindle, 100);
            SerialSettings.Current.AddRunTime(AccessoryTimer.Flood, 200);
            SerialSettings.Current.AddRunTime(AccessoryTimer.Mist, 300);
            SerialSettings.Current.AddRunTime(AccessoryTimer.Spindle, 50);

            Assert.Equal(150L, Properties.Settings.Default.grblRunTimeSpindle);
            Assert.Equal(200L, Properties.Settings.Default.grblRunTimeFlood);
            Assert.Equal(300L, Properties.Settings.Default.grblRunTimeMist);

            // Okuma yolu ayni ad eslemesini kullaniyor - yaziyla tutarli olmali.
            Assert.Equal(150L, SerialSettings.Current.GetRunTime(AccessoryTimer.Spindle));
            Assert.Equal(200L, SerialSettings.Current.GetRunTime(AccessoryTimer.Flood));
            Assert.Equal(300L, SerialSettings.Current.GetRunTime(AccessoryTimer.Mist));
        }

        /// <summary>Testin kendi ayar kaynagi - Properties.Settings'e dokunmadan.</summary>
        private sealed class FakeSettings : SerialSettings
        {
            public uint Flags;
            public bool Enabled;
            public bool ComLogging;

            public override uint importLoggerSettings => Flags;
            public override bool guiExtendedLoggingEnabled => Enabled;
            public override bool guiExtendedLoggingCOMEnabled => ComLogging;
        }

        /// <summary>
        /// Loglama anahtarlari iki kosula bagli: ana anahtar (Level4) acik olmali VE
        /// ilgili bit set olmali. Eskiden bunu ControlSerialForm.UpdateLogging
        /// hesapliyordu; GrblConnection'a tasindi ve o zamana kadar test edilmiyordu.
        /// </summary>
        [Fact]
        public void RefreshLogging_needs_both_the_master_switch_and_the_matching_bit()
        {
            TestEnv.Reset();
            FakeSettings fake = new FakeSettings
            {
                Enabled = true,
                Flags = (uint)LogEnables.Level4 | (uint)LogEnables.Coordinates,
            };
            SerialSettings.Current = fake;

            try
            {
                GrblConnection c = new GrblConnection(null);
                c.RefreshLogging();
                Assert.True(c.LogReceive);      // Coordinates biti set
                Assert.False(c.LogTransmit);    // Properties biti degil
                Assert.False(c.LogStartStop);

                // Ana anahtar kapaninca hepsi kapanmali, bitler set olsa bile.
                fake.Enabled = false;
                c.RefreshLogging();
                Assert.False(c.LogReceive);

                // COM loglamasi ayri bir ayardan geliyor, ana anahtara bagli degil.
                fake.ComLogging = true;
                c.RefreshLogging();
                Assert.True(c.LogStreamData);
            }
            finally
            {
                TestEnv.Reset();    // gercek saglayiciyi geri kur
            }
        }
    }
}
