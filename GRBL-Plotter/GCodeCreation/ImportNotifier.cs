/*  Import sirasindaki kullanici bildirimleri.
 *
 *  NEDEN: motor 39 yerde dogrudan MessageBox.Show cagiriyordu. Bir kutuphanenin
 *  kullaniciyla dogrudan konusmasi hem Core'un WinForms'a bagimli kalmasi hem de
 *  test edilemez olmasi demek - headless bir import modal kutuda kilitlenebilir.
 *
 *  Davranis BILEREK ayni tutuldu: uygulama tarafi Sink'i MessageBox.Show'a
 *  bagliyor, yani kullanici acisindan hicbir sey degismiyor. Toplanip import
 *  sonunda gosterilmesi ayri bir karar; simdilik davranisi korumak oncelikli.
 *
 *  Testler Sink'i atamadigi icin varsayilan bos delegate calisir - import
 *  hicbir sey gostermeden devam eder.
 */

using System;

namespace GrblPlotter
{
    public static class ImportNotifier
    {
        /// <summary>
        /// Bildirimi kullaniciya ulastiran hedef. (metin, baslik) - baslik null ise
        /// eski MessageBox.Show(text) davranisi, degilse basliklı/ikonlu hali.
        /// </summary>
        public static Action<string, string> Sink { get; set; } = (text, title) => { };

        public static void Show(string text)
        {
            Sink?.Invoke(text, null);
        }

        public static void Show(string text, string title)
        {
            Sink?.Invoke(text, title);
        }
    }
}
