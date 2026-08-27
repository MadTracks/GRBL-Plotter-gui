/*  Hangi G-code varsayilaninin DIS bir kaynaktan geldigini kaydeder.
 *
 *  GcodeDefaults.Set() bir deger SVG metadata'sindan ya da arac tablosundan
 *  geldiginde buradaki bayragi kaldirir. Kullanicinin ayarlarindan gelen degerler
 *  isaretlenmez - fark budur.
 *
 *  NEDEN AYRI BIR SINIF: bu bayraklar once GUI/GcodeSummary'de duruyordu ve motor
 *  oraya yaziyordu, yani bagimlilik yonu Core -> GUI seklinde tersti. Bayraklar
 *  motorun URETTIGI bilgi; raporu hazirlayan GUI ise onlari sadece OKUYAN taraf.
 *  Boylece motor rapor bicimini hic tanimadan ne yaptigini bildirebiliyor.
 */

namespace GrblPlotter
{
    public static class GcodeDefaultsApplied
    {
        /// <summary>Import edilen dosya kendi G-code varsayilanlarini tasiyor (SVG metadata).</summary>
        public static bool MetadataUse { get; set; }

        public static bool SetFeedXY { get; set; }
        public static bool SetFeedZ { get; set; }
        public static bool SetZEnable { get; set; }
        public static bool SetZUp { get; set; }
        public static bool SetZDown { get; set; }
        public static bool SetPWMEnable { get; set; }
        public static bool SetPWMUp { get; set; }
        public static bool SetPWMZero { get; set; }
        public static bool SetPWMDown { get; set; }
        public static bool SetSpindleEnable { get; set; }
        public static bool SetSpindleSpeed { get; set; }
        public static bool SetLaserEnable { get; set; }

        /// <summary>
        /// MetadataUse BILEREK sifirlanmiyor: onu import baslamadan once uygulama
        /// tarafi belirliyor (MainFormLoadFile, SVG metadata bulununca). Eski
        /// GcodeSummary.Reset() de ayni sekilde ona dokunmuyordu.
        /// </summary>
        public static void Reset()
        {
            SetFeedXY = SetFeedZ = SetZEnable = SetZUp = SetZDown = false;
            SetPWMEnable = SetPWMUp = SetPWMZero = SetPWMDown = false;
            SetSpindleEnable = SetSpindleSpeed = SetLaserEnable = false;
        }
    }
}
