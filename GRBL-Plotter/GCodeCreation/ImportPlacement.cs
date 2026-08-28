/*  Cok dosyali import'ta yerlestirme imleci.
 *
 *  NEDEN BURADA: bu iki alan GUI/MainFormObjects.cs icindeki GuiVariables'ta
 *  duruyordu, ama davranisi motorun. Akis su:
 *
 *    1. Uygulama baslangic ofsetini kuruyor (ayarlardan ya da cihaz profilinden)
 *    2. Motor okuyup grafigi o noktaya yerlestiriyor
 *    3. Motor imleci BIR SONRAKI dosya icin ilerletiyor (GraphicCollectData:1060-1080)
 *    4. Uygulama ilerletilmis degeri okuyup sonraki dosyayi yukluyor
 *
 *  Yani tek yonlu bir ayar degil, iki yonlu bir imlec - ve ilerletme mantigi
 *  motorda. Sahibi motor olmali.
 *
 *  Adlar BILEREK degistirilmedi (camelCase): donusum saf metin degistirme kalsin.
 *  GuiVariables uzerinde ince yonlendiriciler duruyor, uygulama tarafindaki 19
 *  cagri yeri degismeden calisiyor.
 */

namespace GrblPlotter
{
    public static class ImportPlacement
    {
        /// <summary>Sonraki grafigin yerlestirilecegi X ofseti. Motor ilerletir.</summary>
        public static double offsetOriginX = 0;

        /// <summary>Sonraki grafigin yerlestirilecegi Y ofseti. Motor ilerletir.</summary>
        public static double offsetOriginY = 0;
    }
}
