/*  GRBL durumunun kullaniciya gosterilen adi ve rengi.
 *
 *  NEDEN AYRI DOSYA: iki yer soyluyor - ust bant ve calistirma paneli. Ayni
 *  makinenin durumu iki ekranda farkli yazsaydi kullanici hangisine inanacagini
 *  bilemezdi. Kopyalama yerine tek kaynak.
 *
 *  Ham enum adi ("idle", "hold") protokolun kelimesi ve gunlukte kaliyor; buradan
 *  cikan sey yalnizca EKRAN metni.
 */

namespace GrblPlotter.WebUI
{
    internal static class StateNames
    {
        public static string Label(GrblState state)
        {
            switch (state)
            {
                case GrblState.idle: return "Boşta";
                case GrblState.run: return "Çalışıyor";
                case GrblState.hold: return "Duraklatıldı";
                case GrblState.jog: return "Elle hareket";
                case GrblState.alarm: return "ALARM";
                case GrblState.door: return "Kapak açık";
                case GrblState.check: return "Kod denetimi";
                case GrblState.home: return "Referansa gidiyor";
                case GrblState.sleep: return "Uyku";
                case GrblState.probe: return "Yoklama";
                case GrblState.reset: return "Sıfırlanıyor";
                case GrblState.notConnected: return "Bağlı değil";
                default: return "Bilinmiyor";
            }
        }

        /// <summary>
        /// Gostergenin rengi. Sayfa karar vermiyor cunku hangi durumun
        /// tehlikeli oldugunu bilen taraf burasi.
        ///
        /// DORT HAL: tehlike, hareket, BILGI YOK, sakin.
        ///
        /// "Bilgi yok" sonradan eklendi: unknown ve reset varsayilana dusuyordu
        /// ve varsayilanin rengi YESIL - yani "Bilinmiyor" yazan gostergenin
        /// noktasi "her sey yolunda" diyordu. Makine yokken tam bu goruldu.
        /// Gri dogru cevap: bilmiyoruz, iyi ya da kotu demiyoruz.
        /// </summary>
        public static string Tone(GrblState state)
        {
            switch (state)
            {
                case GrblState.alarm:
                case GrblState.door:
                case GrblState.notConnected:
                    return "alarm";

                case GrblState.run:
                case GrblState.jog:
                case GrblState.home:
                case GrblState.probe:
                    return "running";

                case GrblState.unknown:
                case GrblState.reset:
                    return "unknown";

                default:
                    return "";
            }
        }
    }
}
