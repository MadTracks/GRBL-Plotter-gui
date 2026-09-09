/*  Ayarlarda METIN olarak saklanan sayilar.
 *
 *  NEDEN VAR: kamera sekil on ayarlari tek bir dizgede saklaniyor
 *  ("Paper|0|100|...|0.5|1|") ve hem yazan hem okuyan taraf kultursuzdu.
 *  OLCULDU (2026-09-09): tr-TR altinda Convert.ToDecimal("0.5") = 5 ve
 *  ("2.0") = 20 - nokta binlik ayraci sayiliyor. Bu degerler dedektorun
 *  bozulma esiklerine gidiyor, yani Turkce arayuzde esik 10 kat gevsiyordu
 *  ve dedektor neredeyse her seyi daire sayiyordu. Sessizce.
 *
 *  Deponun 4 numarali degismezi: sayi ayristirmasinda HER ZAMAN
 *  InvariantCulture. Ama duz invariant'a gecmek yetmiyordu - eski surumde
 *  Turkce arayuzle KAYDEDILMIS on ayarlar "0,5" iceriyor ve invariant onu
 *  virgulu binlik ayraci sayip yine 5 okur, ustelik HATA ATMADAN. Yani
 *  "once invariant dene, olmazsa yakala" calismaz.
 *
 *  KURAL: bu alanlar kucuk sayilar, binlik gruplamasi YOK. O yuzden tek bir
 *  ayrac gorunuyorsa o ayrac ondalik ayracidir - nokta da olsa virgul de
 *  olsa. Ikisi birden varsa deger belirsizdir ve reddedilir.
 */

using System;
using System.Globalization;

namespace GrblPlotter
{
    internal static class StoredNumber
    {
        /// <summary>
        /// Saklanmis bir sayiyi okur. Hem "0.5" hem "0,5" kabul edilir -
        /// ilki bugunun bicimi, ikincisi eski surumun yerel bicimde
        /// kaydettigi. Ikisi birden varsa belirsizdir, false doner.
        /// </summary>
        internal static bool TryParse(string text, out decimal value)
        {
            value = 0m;
            if (string.IsNullOrWhiteSpace(text))
                return false;

            string trimmed = text.Trim();

            bool hasDot = trimmed.IndexOf('.') >= 0;
            bool hasComma = trimmed.IndexOf(',') >= 0;

            /* "1.234,56" ya da "1,234.56" - gruplama var demektir ve bu
             * alanlarda gruplama beklenmiyor. Tahmin etmektense reddet:
             * cagiran eski degeri koruyor, sessizce 10 kat sapmiyor. */
            if (hasDot && hasComma)
                return false;

            if (hasComma)
                trimmed = trimmed.Replace(',', '.');

            /* AllowThousands YOK - "0.5"i 5 yapan tam olarak oydu. */
            return decimal.TryParse(
                trimmed,
                NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture,
                out value);
        }

        /// <summary>
        /// Saklamak icin bicimlendirir - her zaman nokta ondalikli, yani
        /// uretilen dizge arayuz dilinden bagimsiz.
        /// </summary>
        internal static string Format(decimal value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>Tam sayi alani; ayni invariant kurali.</summary>
        internal static bool TryParseInt(string text, out int value)
        {
            value = 0;
            if (string.IsNullOrWhiteSpace(text))
                return false;

            return int.TryParse(
                text.Trim(),
                NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture,
                out value);
        }

        /// <summary>Tam sayi bicimlendirme - dilden bagimsiz.</summary>
        internal static string Format(int value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }
    }
}
