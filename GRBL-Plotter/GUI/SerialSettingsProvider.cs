/*  Properties.Settings <-> SerialSettings sinir katmani.
 *
 *  Bu dosya BILEREK uygulama tarafinda kaliyor - Core'a tasinmayacak. Core'un
 *  Properties.Settings'i tanimamasi, derleyicinin bizim yerimize zorladigi sinir.
 *  ImportSettingsProvider ile ayni rol, tek farki: burada anlik goruntu yok,
 *  her ozellik cagrildiginda okuyor (gerekcesi SerialSettings.cs'te).
 *
 *  Install() uygulama acilisinda bir kez cagrilir; TestEnv testler icin kurar.
 */

using System;

namespace GrblPlotter
{
    internal sealed class SerialSettingsProvider : SerialSettings
    {
        /// <summary>Kaynagi uygulama ayarlarina baglar. Acilista cagrilmali.</summary>
        public static void Install()
        {
            SerialSettings.Current = new SerialSettingsProvider();
        }

        /* Arac degistirme */
        public override bool ctrlToolChange => Properties.Settings.Default.ctrlToolChange;
        public override bool ctrlToolChangeEmpty => Properties.Settings.Default.ctrlToolChangeEmpty;
        public override decimal ctrlToolChangeEmptyNr => Properties.Settings.Default.ctrlToolChangeEmptyNr;
        public override bool ctrlToolChangeM6PassThrough => Properties.Settings.Default.ctrlToolChangeM6PassThrough;
        public override string ctrlToolCommandGripperClose => Properties.Settings.Default.ctrlToolCommandGripperClose;
        public override string ctrlToolCommandGripperOpen => Properties.Settings.Default.ctrlToolCommandGripperOpen;
        public override decimal ctrlToolScriptDelay => Properties.Settings.Default.ctrlToolScriptDelay;
        public override string ctrlToolScriptGet => Properties.Settings.Default.ctrlToolScriptGet;
        public override string ctrlToolScriptProbe => Properties.Settings.Default.ctrlToolScriptProbe;
        public override string ctrlToolScriptPut => Properties.Settings.Default.ctrlToolScriptPut;
        public override string ctrlToolScriptSelect => Properties.Settings.Default.ctrlToolScriptSelect;

        /* Arac tablosu sifir noktasi */
        public override decimal toolTableOffsetX => Properties.Settings.Default.toolTableOffsetX;
        public override decimal toolTableOffsetY => Properties.Settings.Default.toolTableOffsetY;
        public override decimal toolTableOffsetZ => Properties.Settings.Default.toolTableOffsetZ;
        public override decimal toolTableOffsetA => Properties.Settings.Default.toolTableOffsetA;

        /* Akis */
        public override bool grblBufferAutomatic => Properties.Settings.Default.grblBufferAutomatic;
        public override decimal grblBufferSize => Properties.Settings.Default.grblBufferSize;
        public override bool grblPollIntervalReduce => Properties.Settings.Default.grblPollIntervalReduce;
        public override bool grblStreamingProtocol1 => Properties.Settings.Default.grblStreamingProtocol1;
        public override bool guiDisableProgramPause => Properties.Settings.Default.guiDisableProgramPause;

        public override bool grblTranslateMessage => Properties.Settings.Default.grblTranslateMessage;

        /* Loglama girdileri */
        public override uint importLoggerSettings => Properties.Settings.Default.importLoggerSettings;
        public override bool guiExtendedLoggingEnabled => Properties.Settings.Default.guiExtendedLoggingEnabled;
        public override bool guiExtendedLoggingCOMEnabled => Properties.Settings.Default.guiExtendedLoggingCOMEnabled;

        /// <summary>
        /// Ad eslemesi burada kaliyor: ayarin adi uygulamanin bilgisi, motorun degil.
        /// </summary>
        public override void AddRunTime(AccessoryTimer timer, long milliseconds)
        {
            string name = Name(timer);
            long total = (long)Properties.Settings.Default[name];
            Properties.Settings.Default[name] = total + milliseconds;
        }

        public override long GetRunTime(AccessoryTimer timer)
        {
            return (long)Properties.Settings.Default[Name(timer)];
        }

        private static string Name(AccessoryTimer timer)
        {
            switch (timer)
            {
                case AccessoryTimer.Spindle: return "grblRunTimeSpindle";
                case AccessoryTimer.Flood: return "grblRunTimeFlood";
                case AccessoryTimer.Mist: return "grblRunTimeMist";
                default: throw new ArgumentOutOfRangeException(nameof(timer));
            }
        }

        /// <summary>
        /// Eskiden GrblConnection.SaveLastPos() bu yedi ayari dogrudan
        /// yazip Save() cagiriyordu. Yuvarlama da buraya geldi: degerin nasil
        /// saklandigi saklayanin isi.
        /// </summary>
        public override void SaveLastOffset(XyzPoint pos, int coordSystem)
        {
            Properties.Settings.Default.grblLastOffsetX = Math.Round(pos.X, 3);
            Properties.Settings.Default.grblLastOffsetY = Math.Round(pos.Y, 3);
            Properties.Settings.Default.grblLastOffsetZ = Math.Round(pos.Z, 3);
            Properties.Settings.Default.grblLastOffsetA = Math.Round(pos.A, 3);
            Properties.Settings.Default.grblLastOffsetB = Math.Round(pos.B, 3);
            Properties.Settings.Default.grblLastOffsetC = Math.Round(pos.C, 3);
            Properties.Settings.Default.grblLastOffsetCoord = coordSystem;
            Properties.Settings.Default.Save();
        }
    }
}
