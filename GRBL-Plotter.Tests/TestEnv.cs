/*  GRBL-Plotter test altyapısı
 *  Import hattını deterministik hale getirir: ayarlar, kültür ve veri yolları
 *  makineye değil, repoya bağlanır. Aksi hâlde golden dosyalar başka bir
 *  makinede (ya da başka bir UI dilinde) anlamsız şekilde kırılır.
 */

using GrblPlotter.UserControls;   // MyControl, DeviceSelection
using System;
using System.Globalization;
using System.IO;
using System.Threading;

namespace GrblPlotter.Tests
{
    internal static class TestEnv
    {
        private static string repoRoot;

        public static string RepoRoot
        {
            get
            {
                if (repoRoot != null) return repoRoot;

                DirectoryInfo dir = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
                while ((dir != null) && !File.Exists(Path.Combine(dir.FullName, "GRBL-Plotter.sln")))
                { dir = dir.Parent; }

                if (dir == null)
                    throw new InvalidOperationException("GRBL-Plotter.sln bulunamadı, repo kökü tespit edilemedi.");

                return repoRoot = dir.FullName;
            }
        }

        public static string ExamplesDir => Path.Combine(RepoRoot, "GRBL-Plotter", "data", "examples");
        public static string GoldenDir => Path.Combine(RepoRoot, "GRBL-Plotter.Tests", "golden");

        /// <summary>
        /// Teste özel fixture'lar. Uygulamanın örnek dosyaları arasında HPGL, Gerber,
        /// Drill ve koordinat-CSV örneği yok; bunlar formatlarına uygun şekilde elle
        /// yazıldı. Uygulamanın kendi örnekleri data/examples altında kalıyor.
        /// </summary>
        public static string TestFixturesDir => Path.Combine(RepoRoot, "GRBL-Plotter.Tests", "fixtures");

        /// <summary>Fixture'ı önce uygulamanın örnekleri, sonra teste özel klasörde arar.</summary>
        public static string ResolveFixture(string fileName)
        {
            string fromExamples = Path.Combine(ExamplesDir, fileName);
            if (File.Exists(fromExamples)) return fromExamples;

            string fromTests = Path.Combine(TestFixturesDir, fileName);
            if (File.Exists(fromTests)) return fromTests;

            throw new FileNotFoundException(
                "Fixture bulunamadı: " + fileName +
                " (bakılan: " + ExamplesDir + ", " + TestFixturesDir + ")");
        }

        /// <summary>Golden dosyaları yeniden üretmek için: GRBLPLOTTER_UPDATE_GOLDEN=1</summary>
        public static bool UpdateGolden =>
            Environment.GetEnvironmentVariable("GRBLPLOTTER_UPDATE_GOLDEN") == "1";

        /// <summary>
        /// Her testin başında çağrılmalı. 1004 ayarı derlenmiş varsayılanlara döndürür,
        /// kültürü sabitler ve Datapath'i "Belgelerim"den repo içine çeker.
        /// </summary>
        public static void Reset(string culture = "en-US")
        {
            GrblPlotter.Properties.Settings.Default.Reset();

            // Motor artık Properties.Settings'i doğrudan okumuyor; sınır katmanını
            // kurmazsak tüm ayarlar tip varsayılanında kalır ve golden'lar anlamsızlaşır.
            ImportSettingsProvider.Install();
            SerialSettingsProvider.Install();

            // Motorun uygulamadan aldığı servisler. Uygulamadakiyle aynı kaynaklara
            // bağlanıyor ki golden'lar gerçek davranışı dondurmuş olsun.
            AppHost.Version = MyApplication.GetVersion;
            AppHost.Localize = Localization.GetString;
            AppHost.ReportException = EventCollector.StoreException;
            AppHost.DataFolder = () => Datapath.Data;
            AppHost.LogFolder = () => Datapath.LogFiles;
            AppHost.ResolvePath = Datapath.MakeAbsolutePath;
            AppHost.ReportStreamingEvent = EventCollector.SetStreaming;
            AppHost.GuiVariable = key => GuiVariables.variable.ContainsKey(key) ? GuiVariables.variable[key] : (double?)null;
            AppHost.ToolsFolder = () => Datapath.Tools;
            AppHost.SchemasFolder = () => Datapath.Schemas;
            AppHost.FontsFolder = () => Datapath.Fonts;
            AppHost.CanReversePaths = () => !VisuGCode.ContainsG2G3Command() && !VisuGCode.ContainsG91Command() && !VisuGCode.ContainsTangential();
            AppHost.LoadedCodeHasArcs = () => VisuGCode.ContainsG2G3Command();
            AppHost.LoadedCodePath = (points, step) => VisuGCode.GetPathCordinates(points, step);
            AppHost.ColorPaletteFolder = () => Datapath.ColorPalette;
            AppHost.PersistSettings = () => ImportSettingsProvider.WriteBack();

            CultureInfo ci = CultureInfo.GetCultureInfo(culture);
            Thread.CurrentThread.CurrentCulture = ci;
            Thread.CurrentThread.CurrentUICulture = ci;

            // Datapath.AppDataFolder varsayılanı MyDocuments -> makineye göre değişir,
            // araç tablosu / palet okumaları üzerinden import çıktısını kirletebilir.
            Datapath.AppDataFolder = Path.Combine(RepoRoot, "GRBL-Plotter");

            // Cihaz seçimi statik ve testler arası taşınır. Şimdiye kadar DeviceSelection
            // enum'unun varsayılanına (0 = Laser) güveniliyordu; DeviceProfileTests bunu
            // değiştirdiği için artık açıkça sıfırlanmalı, yoksa golden'lar test sırasına
            // göre değişir.
            MyControl.SelectedDevice = DeviceSelection.Laser;

            // ToolList statik ve import'lar arası sıfırlanmıyor (CLAUDE.md'deki açık
            // hata). Testler arasında da sızıyordu: DeviceProfileTests kendi araçlarını
            // yerleştirince sonraki 68 test onları görüyordu. Burada temizliyoruz;
            // liste boşken ToolList.ReadXML tek bir varsayılan araç ekliyor, yani
            // testler yine eskisiyle aynı başlangıç durumundan başlıyor.
            ToolList.Reset();

            // Cihaz modeli Core'a taşındığında ChangeGraphicOptionsDeviceSpecific
            // içindeki "if (!ProcessAutomationRunning) LoadProperties.Off();" bir
            // kancaya dönüştü. Uygulamadakiyle aynı şekilde bağlanmazsa testler o
            // çağrıyı kaybeder ve davranış sessizce değişir.
            DeviceProfile.BeforeApplyDeviceOptions = () =>
            {
                if (!MyControl.ProcessAutomationRunning)
                    LoadProperties.Off();
            };

            InstallDeviceProfiles(distinct: false);
        }

        /// <summary>
        /// Cihaz özelliklerini yükler.
        /// <para><c>distinct: false</c> — üçü de <see cref="DeviceToolProperties"/>
        /// varsayılanı (FeedXY 999, FeedZ 99 ...). Mevcut golden'ların dayandığı hâl.</para>
        /// <para><c>distinct: true</c> — her cihaza farklı değerler. Cihaz matrisinde
        /// şart: varsayılanlarla üç cihaz da birebir aynı G-code üretir ve test
        /// "doğru cihazın değerleri okundu mu" sorusuna cevap veremez.</para>
        /// </summary>
        public static void InstallDeviceProfiles(bool distinct)
        {
            ToolProperty p = new ToolProperty();

            if (distinct)
            {
                p.Laser.FeedXY = 111; p.Laser.FinalS = 11; p.Laser.Diameter = 1.1f;
                p.Plotter.FeedXY = 222; p.Plotter.FinalS = 22; p.Plotter.Diameter = 2.2f;
                p.Router.FeedXY = 333; p.Router.FinalS = 33; p.Router.Diameter = 3.3f;
            }

            MyControl.SetToolsProperties(DeviceSelection.Laser, p);
            MyControl.SetToolsProperties(DeviceSelection.Plotter, p);
            MyControl.SetToolsProperties(DeviceSelection.Router, p);

            if (!distinct) return;

            // 3. KATMAN: araç listesi. Gcode.GetValuesFromToolList bunu en son
            // uyguluyor, yani yukarıdaki cihaz profilini eziyor. Testlerde
            // data/tools/_currentToolList.xml yok; ToolList.ReadXML bu durumda
            // TEK bir varsayılan araç ekliyor (FeedXY 999, FinalS 9) ve üç cihaz
            // da aynı değerleri alıyor. Matrisi değer düzeyinde anlamlı kılmak
            // için burada cihaz başına farklı bir araç yerleştiriyoruz.
            //
            // distinct=false yolunda BİLEREK dokunulmuyor: mevcut 28 golden
            // otomatik oluşan varsayılan araca dayanıyor.
            ToolProperty t = new ToolProperty { ToolNr = 1 };
            t.Laser.FeedXY = 1111; t.Laser.FinalS = 111;
            t.Plotter.FeedXY = 2222; t.Plotter.FinalS = 222;
            t.Router.FeedXY = 3333; t.Router.FinalS = 333;

            ToolList.Reset();
            ToolList.Add(t);
        }
    }
}
