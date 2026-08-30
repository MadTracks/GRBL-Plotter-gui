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
using System.Timers;

namespace GrblPlotter
{
    internal sealed partial class GrblConnection : IDisposable
    {
        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();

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

        /* Geri sayimlar. Hepsi ayni mekanikte: bir olay sayaci N'e kuruyor,
         * TimerSerial_Tick her yoklamada bir azaltiyor, sifira inene kadar adi gecen
         * sey bastiriliyor. Baslangic degerleri eski alan bildirimlerinden geliyor. */

        /// <summary>'?' gonderildikten sonra durum raporu beklenen yoklama sayisi.</summary>
        public int CountMissingStatusReport { get; set; } = 20;

        /// <summary>Bu sure boyunca konum olayi yayilmiyor.</summary>
        public uint CountPreventEvent { get; set; }

        /// <summary>
        /// Bu sure boyunca "Idle" islenmiyor - denetleyiciye Run'a gecmesi icin sans
        /// veriliyor. Sifira indiginde iki komsunun da Busy bayragi temizleniyor.
        /// </summary>
        public int CountPreventIdle { get; set; }

        /// <summary>Ayni gecikme, ikinci GRBL icin.</summary>
        public uint CountPreventIdle2nd { get; set; }

        /// <summary>Kilit (interlock) bu sure boyunca dikkate alinmiyor.</summary>
        public uint CountPreventInterlock { get; set; } = 100;

        /// <summary>Bu sure boyunca log yazilmiyor - ornegin acilistaki $$ dokumu.</summary>
        public uint CountPreventOutput { get; set; }

        /// <summary>Kapanis geri sayimi.</summary>
        public uint CountShutdown { get; set; }

        /// <summary>Reset sonrasi durum geri sayimi.</summary>
        public uint CountStateReset { get; set; } = 10;

        /// <summary>Bir sonraki periyodik logger tazelemesine kalan yoklama sayisi.</summary>
        public int CountLoggerUpdate { get; set; }

        /// <summary>Ust uste devam edilmeye calisilan GRBL hatasi sayisi; basarida sifirlanir.</summary>
        public int CountGrblError { get; set; }

        /// <summary>Ust uste alinan alim hatasi sayisi.</summary>
        public int RxErrorCount { get; set; }

        /* Loglama anahtarlari.
         *
         * NEDEN ONBELLEK, NEDEN CANLI OKUMA DEGIL: bu bayraklar sicak yolda - her
         * alinan satirdaki Logger.Trace cagrilarini koruyorlar. SerialSettings
         * uzerinden canli okumak her satirda bir ayar aramasi demek olurdu. Bugunku
         * "bir kez hesapla" modeli kasitli; RefreshLogging ayarin degismis olabilecegi
         * noktalarda cagriliyor (acilis, log temizleme, reset, akis basi).
         */
        public bool LogReceiveStatus { get; private set; }
        public bool LogReceive { get; private set; }
        public bool LogTransmit { get; private set; }
        public bool LogStartStop { get; private set; }
        public bool LogStreamData { get; private set; }

        /// <summary>Loglama anahtarlarini ayarlardan yeniden hesaplar.</summary>
        public void RefreshLogging()
        {
            uint flags = SerialSettings.Current.importLoggerSettings;
            bool enabled = SerialSettings.Current.guiExtendedLoggingEnabled
                           && ((flags & (uint)LogEnables.Level4) > 0);

            LogReceiveStatus = enabled && ((flags & (uint)LogEnables.Detailed) > 0);
            LogReceive = enabled && ((flags & (uint)LogEnables.Coordinates) > 0);
            LogTransmit = enabled && ((flags & (uint)LogEnables.Properties) > 0);
            LogStartStop = enabled && ((flags & (uint)LogEnables.Sort) > 0);
            LogStreamData = SerialSettings.Current.guiExtendedLoggingCOMEnabled;
        }

        /* Asagidakiler sabit degerler ama const degil ozellik: hem form hem ayristirma
         * ayni yoldan, connection uzerinden erisiyor. Sabite instance uzerinden
         * erisilemedigi icin bu sekilde. */

        /// <summary>Gelistirici anahtari - ikinci GRBL'e giden her satiri loglar.</summary>
        public bool Log2ndGrbl => false;

        /// <summary>Gelistirici anahtari - ucuncu porta giden her satiri loglar.</summary>
        public bool Log3rdCOM => false;

        /// <summary>Akisa verilen G-code'un dokuldugu dosya.</summary>
        public string LogFileGCode => "logStreamGCode.nc";

        /// <summary>Porta gonderilen ham verinin dokuldugu dosya.</summary>
        public string LogFileSentData => "logSendBuffer.nc";

        /// <summary>Denetleyicinin geri yankiladigi verinin dokuldugu dosya.</summary>
        public string LogFileEcho => "logGrblEcho.nc";

        /* Denetleyiciye gonderilen satir sonu. Sabit degerler; ozellik olmalarinin
         * sebebi hem formun hem ayristirmanin ayni yoldan erismesi. */

        /// <summary>GRBL'e gonderilen satir sonu.</summary>
        public string LineEndTxGrbl => "\r";

        /// <summary>Marlin'e gonderilen satir sonu.</summary>
        public string LineEndTxMarlin => "\n";

        /// <summary>Denetleyicinin bildirdigi eksen sayisi.</summary>
        public int AxisCount { get; set; }

        /// <summary>
        /// Yoklama araligi dusuruldu mu. grblPollIntervalReduce ayarindan hesaplaniyor;
        /// loglama anahtarlari gibi onbellekleniyor, cunku akis dongusunde okunuyor.
        /// </summary>
        public bool LowLevelPerformance { get; set; }

        /* Marlin konum sorgusu. M114 gonderilip cevabi bekleniyor. */

        /// <summary>M114 gonderildi, cevabi bekleniyor.</summary>
        public bool MarlinPositionRequested { get; set; }

        /// <summary>Konum tazelemesi gerekiyor - bir sonraki firsatta M114 gonderilecek.</summary>
        public bool MarlinPositionDue { get; set; }

        /* Akis sirasinda F ve S degerlerinin ezilmesi.
         *
         * Kullanici ilerleme hizini ya da mil devrini akis surerken degistirdiginde,
         * giden satirdaki F.../S... degeri Cmd ile degistiriliyor ve orijinali
         * CmdOld'da tutuluyor ki ezme kapatildiginda geri konabilsin. */

        public bool ReplaceFeedRate { get; set; }
        public string ReplaceFeedRateCmd { get; set; } = "";
        public string ReplaceFeedRateCmdOld { get; set; } = "";

        public bool ReplaceSpindleSpeed { get; set; }
        public string ReplaceSpindleSpeedCmd { get; set; } = "";
        public string ReplaceSpindleSpeedCmdOld { get; set; } = "";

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

        /// <summary>
        /// Baglantinin durumu degisti: baglandi/koptu, akis basladi/durdu/duraklatildi.
        /// Uygulama kullanicinin neye dokunabilecegini buna gore tazeliyor - port
        /// secimi, gonder dugmesi, GRBL komut dugmeleri.
        /// </summary>
        public Action StateChanged { get; set; } = () => { };

        /// <summary>
        /// Durum raporundaki alanlar degisti: konum, Bf, Ln, FS, Ov, Pn ve durum adi.
        /// Uygulama gostergeyi tazeliyor.
        /// </summary>
        public Action MachineStateChanged { get; set; } = () => { };

        /* Tasima (transport) kancalari.
         *
         * NEDEN FORMDA KALDI: gonderme yolu yalnizca porta yazmiyor - seri ile ethernet
         * arasinda secim yapiyor, IO hatasinda baglantiyi kesiyor ve pencereyi geri
         * getiriyor. Bunlar bir protokol katmaninin isi degil, uygulamanin isi.
         * Ayristirma neyin uzerinden gonderildigini bilmemeli; sadece 'sunu gonder'
         * diyebilmeli.
         *
         * Varsayilanlar bagli degilken bugunku test davranisini birebir tutuyor:
         * port kapaliyken SerialPortDataSend zaten false donuyor / hicbir sey yapmiyordu.
         */

        /// <summary>Metin gonderir. Basarisizsa false - cagiran akisi durduruyor.</summary>
        public Func<string, bool> SendText { get; set; } = _ => false;

        /// <summary>
        /// Baglanti acik mi. Tasima formda kaldigi icin (seri port mu ethernet mi,
        /// hangisi acik) bu da kanca - SendText / SendBytes ile ayni gerekce.
        /// </summary>
        public Func<bool> IsOpen { get; set; } = () => false;

        /// <summary>Ham bayt gonderir; gercek zamanli komutlar icin (?, ~, !, 0x18).</summary>
        public Action<byte[], int, int> SendBytes { get; set; } = (buffer, offset, count) => { };

        /// <summary>
        /// Uzun bir akis sirasinda uygulamanin yanit verebilir kalmasi icin denetimi
        /// birakir. Uygulamada Application.DoEvents(), testlerde hicbir sey.
        ///
        /// DIKKAT - bu bilinen bir problem, cozumu degil. DoEvents ayristirmanin
        /// ortasinda mesaj dongusunu pompaliyor, yani ProcessMessages kendi icine
        /// yeniden girebiliyor. Kaldirmak dogru olabilir ama akis zamanlamasini
        /// degistirir ve golden'lar zamanlamayi kapsamiyor; donanimla dogrulanmasi
        /// gereken ayri bir karar. Kancaya alinma sebebi, davranisi korurken
        /// ayristirmanin tasinabilmesi.
        /// </summary>
        public Action YieldToHost { get; set; } = () => { };

        /* Komsu baglantilar. 1. port bir G-code satirinda (^2 ...) / (^3 ...) yorumu
         * gorunce icindekini komsuya iletiyor. */

        /// <summary>Ikinci GRBL.</summary>
        public PeerConnection Peer2 { get; } = new PeerConnection();

        /// <summary>Ucuncu port - duz bir seri cihaz, GRBL degil.</summary>
        public PeerConnection Peer3 { get; } = new PeerConnection();


        /* Yoklama zamanlayicisi.
         *
         * NEDEN BURADA: "her N ms'de bir ? gonder" protokol davranisi, pencere
         * davranisi degil. System.Timers.Timer'in UI bagimliligi yok - ayristirma
         * tasindiginda bu da Core'a girebilir.
         *
         * Vurus isleyicisi hala formda (TimerSerial_Tick), o yuzden form Tick'e
         * abone oluyor. Ayristirma yalnizca PollInterval okuyor: geri sayimlarin
         * kac vurus surecegini ondan hesapliyor.
         */
        private readonly Timer pollTimer = new Timer();

        /// <summary>Zamanlayicinin her vurusu.</summary>
        public event ElapsedEventHandler Tick
        {
            add { pollTimer.Elapsed += value; }
            remove { pollTimer.Elapsed -= value; }
        }

        /// <summary>Yoklama araligi (ms).</summary>
        public double PollInterval
        {
            get { return pollTimer.Interval; }
            set { pollTimer.Interval = value; }
        }

        /// <summary>Yoklama calisiyor mu.</summary>
        public bool PollingEnabled
        {
            get { return pollTimer.Enabled; }
            set { pollTimer.Enabled = value; }
        }

        public void StartPolling() { pollTimer.Start(); }
        public void StopPolling() { pollTimer.Stop(); }

        public void Dispose() { pollTimer.Dispose(); }
        public void Log(string text)
        {
            logSink?.Invoke(text);
        }
    }

    /// <summary>
    /// Bir komsu baglanti: ikinci GRBL ya da ucuncu porttaki duz seri cihaz.
    ///
    /// NEDEN VAR: ayristirma bir G-code satirindaki (^2 ...) / (^3 ...) yorumunu
    /// ayiklayip komsuya iletiyor. Yorumu ayiklamak protokolun isi; hedefin ne oldugu
    /// uygulamanin isi. Eskiden ayristirma _serial_form2 / _serial_form3 alanlarina
    /// dogrudan uzaniyordu - iki farkli forma, iki farkli API ile (RequestSend'e karsi
    /// SerialPortDataSend, connection.State == idle'a karsi Busy).
    ///
    /// Oysa ikisinden de ayni uc sey soruluyor: acik misin, is alabilir misin, sunu
    /// gonder. Tek kavram o yuzden yeterli.
    /// </summary>
    internal sealed class PeerConnection
    {
        /// <summary>
        /// Bu komsu kullanimda mi. Bir tutamac verilince acilir; akis baslarken portu
        /// kapali cikarsa ayristirma tekrar kapatiyor.
        /// </summary>
        public bool InUse { get; set; }

        /// <summary>
        /// Ona bir satir gonderildi, isini bitirmesi bekleniyor. Bu sirada akis
        /// tamponundan yeni satir kopyalanmiyor.
        /// </summary>
        public bool Busy { get; set; }

        /// <summary>Portu acik mi.</summary>
        public Func<bool> IsOpen { get; set; } = () => false;

        /// <summary>
        /// Yeni is alabilir durumda mi. Ikinci GRBL icin 'idle', ucuncu cihaz icin
        /// 'mesgul degil' anlamina geliyor - fark uygulamada kaliyor.
        /// </summary>
        public Func<bool> IsReady { get; set; } = () => true;

        /// <summary>Bir satir iletir.</summary>
        public Action<string> Send { get; set; } = _ => { };
    }
}
