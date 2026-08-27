/*  Cihaz profilinin G-code çıktısına etkisini dondurur.
 *
 *  NEDEN GEREKLİ: MyControl.OverideGcodeSetup() motorun Gcode durumundaki 25 alanı,
 *  ChangeGraphicOptionsDeviceSpecific() ise bir Core nesnesinin 12+ alanını uygulama
 *  tarafından yazıyor. Bu ters akışı veriye çevirmeden önce davranışın dondurulması
 *  gerekiyor; mevcut 28 golden'ın hepsi Laser altında koşuyor, diğer üç seçenek hiç
 *  test edilmemiş durumda.
 *
 *  NE KAPSIYOR: dört seçimin ürettiği çıktı belirgin şekilde farklı - aynı fixture
 *  için 2096 / 2184 / 2133 / 1840 satır. Yani cihaza özgü dallar gerçekten
 *  çalışıyor ve donduruluyor. Individual ayrı bir dal: UseSpecificDevice() false
 *  döner, motor cihaz profilini hiç uygulamaz (feed F2000 = ayar varsayılanı).
 *
 *  NE KAPSAMIYOR: "doğru cihazın DEĞERLERİ okundu mu" sorusunu cevaplamıyor.
 *  TestEnv.InstallDeviceProfiles(distinct: true) her cihaza farklı FeedXY/FinalS
 *  veriyor ve MyControl.GetActualDevice() bunları doğru döndürüyor (ölçüldü), ama
 *  çıktıdaki F/S değerleri hâlâ DeviceToolProperties varsayılanları (F999, S9).
 *  Demek ki emit edilen feed MyControl'ün cihaz özelliklerinden değil, muhtemelen
 *  ToolList girdilerinin kendi DeviceToolProperties'lerinden geliyor
 *  (bkz. ToolList.GetToolFill(toolNr, MyControl.SelectedDevice)).
 *
 *  Cihaz profilini veriye çevirmeden ÖNCE bunun izi sürülmeli: değer yolu
 *  anlaşılmadan yapılan bir dönüşümü bu testler yakalayamaz.
 */

using GrblPlotter.UserControls;   // MyControl, DeviceSelection
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace GrblPlotter.Tests
{
    public class DeviceProfileTests
    {
        /// <summary>
        /// Fixture çeşitliliği importer yollarını, cihaz çeşitliliği çıktı yollarını
        /// kapsıyor - ikisi dik. O yüzden 28 fixture'ın hepsini değil, temsilci üçünü
        /// dört cihazla çarpıyoruz: 12 test, ~28 yerine.
        /// </summary>
        private static readonly string[] Representative =
        {
            "graphic_grbl_popup.svg",   // gruplar, figürler, kalem inip kalkması
            "graphic_fiducial.dxf",     // katmanlar
            "test_holes.drl",           // nokta (dot) yolu
        };

        private static readonly DeviceSelection[] Devices =
        {
            DeviceSelection.Laser,
            DeviceSelection.Plotter,
            DeviceSelection.Router,
            DeviceSelection.Individual,
        };

        public static IEnumerable<object[]> Matrix =>
            Representative.SelectMany(f => Devices.Select(d => new object[] { f, d }));

        [Theory]
        [MemberData(nameof(Matrix))]
        public void Import_matches_golden_per_device(string fixture, DeviceSelection device)
        {
            TestEnv.Reset();
            TestEnv.InstallDeviceProfiles(distinct: true);
            MyControl.SelectedDevice = device;

            string actual = ImportGoldenTests.Normalize(Import.Run(fixture));
            string goldenName = fixture + "." + device;

            Assert.Equal(ImportGoldenTests.ReadOrCreateGolden(goldenName, actual), actual);
        }
    }
}
