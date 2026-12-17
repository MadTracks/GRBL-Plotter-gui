/*  Bir WebView2 panelini barindiran yeniden kullanilabilir kontrol.
 *
 *  NEDEN VAR: arayuz kademeli olarak web adalarina tasiniyor. Her ada icin
 *  WebView2 kurulumunu, dosya sunumunu ve C# <-> sayfa kopruusunu bastan yazmak
 *  yerine tek yerde toplaniyor.
 *
 *  NEDEN VIRTUAL HOST: sayfalar file:// ile acilirsa tarayici onlari opak kaynak
 *  sayiyor - fetch, modul import ve localStorage kirilir. SetVirtualHostName-
 *  ToFolderMapping cikti klasorunu https://grblplotter.local/ altinda sunuyor,
 *  yani sayfa normal bir origin'de calisiyor.
 *
 *  DIKKAT - WebView2 Runtime: hedef makinede kurulu olmali. Windows 11 ile
 *  geliyor; yoksa EnsureCoreWebView2Async patlar. Bu durum RuntimeMissing ile
 *  bildiriliyor ki cagiran taraf panel yerine bir aciklama gosterebilsin -
 *  uygulamanin geri kalani calismaya devam etmeli.
 */

using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace GrblPlotter.WebUI
{
    internal sealed class WebPanel : UserControl
    {
        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();

        /// <summary>Sayfalarin sunuldugu sanal ana bilgisayar adi.</summary>
        public const string VirtualHost = "grblplotter.local";

        /// <summary>URL yol ayraci - Windows ayracini buna cevirmek icin.</summary>
        private const char UrlSeparator = '/';

        private static readonly object EnvLock = new object();
        private static Task<CoreWebView2Environment> sharedEnvTask;

        private readonly WebView2 view = new WebView2();
        private readonly string pageFile;
        private bool ready;
        private bool starting;

        /// <summary>
        /// Sayfadan gelen mesaj. Icerik JSON metni; yorumlamak cagiranin isi.
        /// </summary>
        public event EventHandler<string> MessageReceived;

        /// <summary>
        /// WebView2 Runtime bulunamadi. Panel bos kalir; cagiran taraf kullaniciya
        /// ne yapmasi gerektigini soyleyebilsin diye ayri bir olay.
        /// </summary>
        public event EventHandler<Exception> RuntimeMissing;

        /// <param name="pageFile">
        /// WebUI klasorune gore sayfa adi, ornegin "settings/index.html".
        /// </param>
        public WebPanel(string pageFile)
        {
            this.pageFile = pageFile;

            view.Dock = DockStyle.Fill;
            view.DefaultBackgroundColor = System.Drawing.Color.FromArgb(0xF4, 0xF2, 0xEF);   // tokens.css --bg
            Controls.Add(view);
        }

        private static Task<CoreWebView2Environment> GetSharedEnvironmentAsync()
        {
            lock (EnvLock)
            {
                if (sharedEnvTask == null || sharedEnvTask.IsFaulted || sharedEnvTask.IsCanceled)
                {
                    string userDataFolder = Path.Combine(Datapath.AppDataFolder, "webview2");
                    sharedEnvTask = CoreWebView2Environment.CreateAsync(null, userDataFolder);
                }
                return sharedEnvTask;
            }
        }

        /// <summary>
        /// WebView2'yi baslatir ve sayfayi yukler. Yapicida degil ayri bir cagri,
        /// cunku asenkron ve basarisiz olabilir.
        /// </summary>
        public async Task StartAsync()
        {
            if (ready || starting || IsDisposed || view.IsDisposed) return;
            starting = true;
            try
            {
                // Kullanici verisi uygulamanin kendi klasorunde kalsin; tum paneller
                // tek bir paylasimli CoreWebView2Environment ornegini kullanir (es zamanli
                // baslatma yarisini ve cokmeyi onler).
                CoreWebView2Environment env = await GetSharedEnvironmentAsync();
                if (IsDisposed || view.IsDisposed) return;

                await view.EnsureCoreWebView2Async(env);
                if (IsDisposed || view.IsDisposed) return;

                CoreWebView2 core = view.CoreWebView2;
                if (core == null) return;

                core.SetVirtualHostNameToFolderMapping(
                    VirtualHost, RootFolder, CoreWebView2HostResourceAccessKind.Allow);

                // Bunlar bir arayuz paneli icin gereksiz ve kaza kaynagi.
                core.Settings.AreDefaultContextMenusEnabled = false;
                core.Settings.IsStatusBarEnabled = false;
                core.Settings.AreBrowserAcceleratorKeysEnabled = false;
                core.Settings.IsSwipeNavigationEnabled = false;

                core.WebMessageReceived += (s, e) =>
                {
                    string msg;
                    try { msg = e.TryGetWebMessageAsString(); }
                    catch (Exception ex)
                    {
                        Logger.Warn(ex, "WebView2 mesaji okunamadi");
                        return;
                    }

                    // WebView2 COM geri cagrisi icinde es zamanli mod degisimi / modal pencere
                    // / yeni WebView2 baslatma (re-entrancy) cokmesini onlemek icin BeginInvoke kullan.
                    if (IsDisposed || !IsHandleCreated) return;
                    BeginInvoke((Action)(() =>
                    {
                        if (IsDisposed) return;
                        try { MessageReceived?.Invoke(this, msg); }
                        catch (Exception ex) { Logger.Error(ex, "WebPanel mesaj isleme hatasi ({0})", pageFile); }
                    }));
                };

                ready = true;

                /* Sayfa adi kendi sorgusunu tasiyabiliyor ("prepare/index.html?embed=1"),
                 * o zaman onbellek kirici & ile ekleniyor. Kosulsuz "?" yazmak ikinci
                 * bir soru isareti birakir ve sorgu SESSIZCE cozulmez hale gelir. */
                string page = pageFile.Replace(Path.DirectorySeparatorChar, UrlSeparator);
                core.Navigate("https://" + VirtualHost + "/" + page
                              + (page.IndexOf('?') >= 0 ? "&" : "?") + "v=" + BuildStamp);
            }
            catch (Exception err)
            {
                Logger.Error(err, "WebView2 baslatilamadi ({0}) - Runtime kurulu mu?", pageFile);
                RuntimeMissing?.Invoke(this, err);
            }
            finally
            {
                starting = false;
            }
        }

        /// <summary>
        /// Onbellek kirici. WebView2 sanal host icerigini onbellege aliyor, yani
        /// yeniden derledikten sonra ESKI sayfa acilabiliyor - sessizce, ve bu
        /// gelistirirken saatler yiyen turden bir sey.
        ///
        /// Anahtar exe'nin yazilma zamani: uygulama calisirken sabit (onbellek
        /// calisiyor), yeniden derleyince degisiyor (onbellek atlaniyor).
        /// </summary>
        private static string BuildStamp
        {
            get
            {
                try
                {
                    return File.GetLastWriteTimeUtc(Application.ExecutablePath)
                               .ToString("yyyyMMddHHmmss",
                                   System.Globalization.CultureInfo.InvariantCulture);
                }
                catch { return "0"; }
            }
        }

        /// <summary>Sayfaya JSON gonderir. Panel hazir degilse sessizce yutulur.</summary>
        public void Post(string json)
        {
            if (!ready || IsDisposed || view.IsDisposed) return;
            try
            {
                CoreWebView2 core = view.CoreWebView2;
                if (core == null) return;
                core.PostWebMessageAsString(json);
            }
            catch (Exception err)
            {
                Logger.Warn(err, "WebView2 mesaj gonderilemedi ({0})", pageFile);
            }
        }

        /// <summary>
        /// Sayfalarin bulundugu klasor. Derleme ciktisinin yaninda duruyor, cunku
        /// WebUI/** iceriGi csproj tarafindan cikti klasorune kopyalaniyor.
        /// </summary>
        internal static string RootFolder
        {
            get
            {
                return Path.Combine(
                    Path.GetDirectoryName(Application.ExecutablePath) ?? ".", "WebUI");
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) view.Dispose();
            base.Dispose(disposing);
        }
    }
}
