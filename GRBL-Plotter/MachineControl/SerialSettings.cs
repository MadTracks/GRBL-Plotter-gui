/*  Seri katmanin okudugu ayarlar.
 *
 *  NEDEN ANLIK GORUNTU DEGIL: ImportSettings snapshot aliyor, cunku bir import
 *  sinirli bir islem - ortasinda ayar degisirse cikti degisir ve bu istenmez.
 *  Bir baglanti ise saatlerce acik kaliyor. Kullanici arac degistirme betigini
 *  ya da tampon boyutunu calisma sirasinda degistirebiliyor; bir sonraki okumanin
 *  YENI degeri gormesi gerekiyor. Burada bayat goruntu hatanin ta kendisi olurdu.
 *  O yuzden her okuma uygulamaya gidiyor.
 *
 *  NEDEN camelCase: ImportSettings ile ayni gerekce - ozellik adlari ayar adlariyla
 *  birebir ayni, boylece donusum saf metin degistirmeye iniyor.
 *
 *  Bu dosya Properties.Settings'i TANIMIYOR; GrblConnection ile birlikte Core'a
 *  tasinacak. Doldurma isi uygulama tarafinda, SerialSettingsProvider'da.
 */

namespace GrblPlotter
{
    internal class SerialSettings
    {
        /// <summary>
        /// Yururlukteki kaynak. Uygulama acilista, TestEnv testler icin kurar.
        /// Kurulmazsa butun degerler tip varsayilaninda kalir.
        /// </summary>
        public static SerialSettings Current { get; set; } = new SerialSettings();

        /* Arac degistirme */
        public virtual bool ctrlToolChange => false;
        public virtual bool ctrlToolChangeEmpty => false;
        public virtual decimal ctrlToolChangeEmptyNr => 0;
        public virtual bool ctrlToolChangeM6PassThrough => false;
        public virtual string ctrlToolCommandGripperClose => "";
        public virtual string ctrlToolCommandGripperOpen => "";
        public virtual decimal ctrlToolScriptDelay => 0;
        public virtual string ctrlToolScriptGet => "";
        public virtual string ctrlToolScriptProbe => "";
        public virtual string ctrlToolScriptPut => "";
        public virtual string ctrlToolScriptSelect => "";

        /* Arac tablosu sifir noktasi */
        public virtual decimal toolTableOffsetX => 0;
        public virtual decimal toolTableOffsetY => 0;
        public virtual decimal toolTableOffsetZ => 0;
        public virtual decimal toolTableOffsetA => 0;

        /* Akis */
        public virtual bool grblBufferAutomatic => false;
        public virtual decimal grblBufferSize => 0;
        public virtual bool grblPollIntervalReduce => false;
        public virtual bool grblStreamingProtocol1 => false;
        public virtual bool guiDisableProgramPause => false;

        /// <summary>Denetleyici mesajlarini yerellestir mi.</summary>
        public virtual bool grblTranslateMessage => false;

        /* Loglama girdileri - turetilmis bayraklari GrblConnection.RefreshLogging
         * hesapliyor. */
        public virtual uint importLoggerSettings => 0;
        public virtual bool guiExtendedLoggingEnabled => false;
        public virtual bool guiExtendedLoggingCOMEnabled => false;

        /// <summary>
        /// Aksesuar calisma suresine ekler. Eskiden ayristirma ayarlara METINLE
        /// indeksliyordu (Settings.Default["grblRunTimeSpindle"]); hangi sayac oldugu
        /// artik tipten belli.
        /// </summary>
        public virtual void AddRunTime(AccessoryTimer timer, long milliseconds) { }

        /// <summary>Aksesuar calisma suresini okur.</summary>
        public virtual long GetRunTime(AccessoryTimer timer) => 0;

        /// <summary>
        /// Son is sifir noktasini kalici olarak saklar. Yuvarlamayi saklayan yapiyor -
        /// degerin nasil tutuldugu onun isi. Eskiden ayristirma dogrudan
        /// Properties.Settings'e yazip Save() cagiriyordu.
        /// </summary>
        public virtual void SaveLastOffset(XyzPoint pos, int coordSystem) { }
    }

    /// <summary>Calisma suresi tutulan aksesuarlar.</summary>
    internal enum AccessoryTimer { Spindle, Flood, Mist }
}
