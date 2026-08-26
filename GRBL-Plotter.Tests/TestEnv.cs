/*  GRBL-Plotter test altyapısı
 *  Import hattını deterministik hale getirir: ayarlar, kültür ve veri yolları
 *  makineye değil, repoya bağlanır. Aksi hâlde golden dosyalar başka bir
 *  makinede (ya da başka bir UI dilinde) anlamsız şekilde kırılır.
 */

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

            CultureInfo ci = CultureInfo.GetCultureInfo(culture);
            Thread.CurrentThread.CurrentCulture = ci;
            Thread.CurrentThread.CurrentUICulture = ci;

            // Datapath.AppDataFolder varsayılanı MyDocuments -> makineye göre değişir,
            // araç tablosu / palet okumaları üzerinden import çıktısını kirletebilir.
            Datapath.AppDataFolder = Path.Combine(RepoRoot, "GRBL-Plotter");
        }
    }
}
