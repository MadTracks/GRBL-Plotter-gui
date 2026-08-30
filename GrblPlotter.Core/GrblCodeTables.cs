/*  GRBL alarm, hata ve ayar kodu tablolari.
 *
 *  NEDEN CORE'DA: bunlar GRBL protokolunun verisi, uygulamanin degil. Eskiden
 *  uygulamanin Resources.resx dosyasinda ResXFileRef olarak duruyorlardi ve
 *  Properties.Resources uzerinden okunuyorlardi - yani motor tabloyu gormek icin
 *  uygulamaya bagimliydi.
 *
 *  AppHost'a kanca EKLEMEDIK bilerek: CLAUDE.md'deki kural, bilgi Core'a aitse
 *  tipi tasimak, kanca eklememek. Bu tablolar denetleyicinin ne dedigini anlamak
 *  icin; hangi pencerede gosterildigiyle ilgileri yok.
 *
 *  Uc CSV artik Core'un icinde gomulu kaynak. Hepsi saf ASCII (olculdu), o yuzden
 *  eski Windows-1252 okumasiyla UTF-8 okumasi ayni sonucu veriyor.
 */

using System;
using System.IO;
using System.Reflection;

namespace GrblPlotter
{
    internal static class GrblCodeTables
    {
        /// <summary>Alarm kodlari (ALARM:n).</summary>
        public static string Alarm { get { return Read("alarm_codes_en_US.csv"); } }

        /// <summary>Hata kodlari (error:n).</summary>
        public static string Error { get { return Read("error_codes_en_US.csv"); } }

        /// <summary>Ayar kodlari ($n).</summary>
        public static string Setting { get { return Read("setting_codes_en_US.csv"); } }

        private static string Read(string fileName)
        {
            // Gomulu kaynak adi: <varsayilan namespace>.<klasor>.<dosya>
            string resource = "GrblPlotter.Resources." + fileName;    // RootNamespace = GrblPlotter

            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
            {
                if (stream == null)
                    throw new InvalidOperationException(
                        "Gomulu kaynak bulunamadi: " + resource +
                        " - mevcut olanlar: " +
                        string.Join(", ", Assembly.GetExecutingAssembly().GetManifestResourceNames()));

                using (StreamReader reader = new StreamReader(stream))
                {
                    return reader.ReadToEnd();
                }
            }
        }
    }
}
