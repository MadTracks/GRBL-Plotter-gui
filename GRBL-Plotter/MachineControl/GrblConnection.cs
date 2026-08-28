/*  Bir GRBL bağlantısının durumu ve dış dünyaya kanalı.
 *
 *  NEDEN VAR: bugün bağlantı bir PENCERE. ControlSerialForm hem seri portu, hem
 *  protokol durumunu, hem streaming durum makinesini, hem de log kutusunu tutuyor;
 *  makinenin anlık durumu (grblStateNow) formun private alanında yaşıyor.
 *
 *  Bu sınıf o durumun yeni evi. Ayrıştırma metotları henüz formda; sonraki
 *  dilimlerde buraya taşınacaklar. Şimdilik form bir örneğine sahip ve durumu
 *  buradan okuyup yazıyor.
 *
 *  NEDEN STATİK DEĞİL: ControlSerialForm iki kez yükleniyor (COM1 ve COM2 için,
 *  dosyanın başındaki nota bakın). Statik bir durum ya da log kancası iki portu
 *  birbirine karıştırırdı - ImportNotifier kalıbı burada işe yaramaz.
 */

using System;

namespace GrblPlotter
{
    internal sealed class GrblConnection
    {
        private readonly Action<string> logSink;

        /// <param name="logSink">
        /// Kullanıcıya gösterilecek satırları alan hedef. Form kendi log kutusunu
        /// bağlıyor; testler bağlamayabilir.
        /// </param>
        public GrblConnection(Action<string> logSink)
        {
            this.logSink = logSink;
        }
        /// <summary>Denetleyiciden gelen son satir.</summary>
        public string RxString { get; set; } = "";

        /// <summary>Kacinci seri baglanti (1=CNC, 2=arac degistirici, 3=diger).</summary>
        public int PortNumber { get; set; } = 1;

        /// <summary>Karsi taraf Marlin mi (GRBL degil)?</summary>
        public bool IsMarlin { get; set; }

        /// <summary>Son hata metni.</summary>
        public string LastError { get; set; } = "";


        /// <summary>Denetleyicinin bildirdiği son durum (Idle, Run, Alarm ...).</summary>
        public GrblState State { get; set; } = GrblState.unknown;

        /// <summary>Durum raporundan gelen alanlar: Bf, Ln, FS, Pn, Ov, A.</summary>
        public ModState Machine { get; } = new ModState();

        /* Görüntüleme tercihleri: ayrıştırma ne kadar ayrıntı loglayacağına bunlara
         * bakarak karar veriyor. Eskiden doğrudan onay kutuları okunuyordu. */
        public bool ShowStatusReport { get; set; }
        public bool ShowStatusReport1 { get; set; }

        /// <summary>
        /// Kullanicinin dikkatini pencereye ceker. Ayristirma bunu hata ve parser-durum
        /// mesajlarinda yapiyordu; kod olarak 'kucult, goster, geri al' seklinde
        /// dogrudan WindowState oynatmasiydi - bir protokol katmaninin isi degil.
        /// </summary>
        public Action RequestAttention { get; set; } = () => { };

        /// <summary>
        /// GRBL ayarlari okunmaya baslandi - uygulama 'ayarlari kontrol et' dugmesini
        /// sonuc gelene kadar kapatiyor. Ayristirma dugmeye dogrudan dokunuyordu.
        /// </summary>
        public Action SettingsReadStarted { get; set; } = () => { };

        /// <summary>Log penceresini bosaltir (yeni akis baslarken).</summary>
        public Action ClearLog { get; set; } = () => { };

        public void Log(string text)
        {
            logSink?.Invoke(text);
        }
    }
}
