/*  Tüm WebView2 panelleri için ortak tema senkronizasyonu (Yön T <-> Yön D).
 *  Aynı origin (https://grblplotter.local) üzerinde çalışan tüm adalar
 *  localStorage 'storage' olayı ve köprü mesajları üzerinden anında güncellenir.
 */
(function () {
  const KEY = 'grbl_theme';

  function applyTheme(theme) {
    const clean = theme === 'dark' ? 'dark' : 'te';
    if (clean === 'dark') {
      document.documentElement.setAttribute('data-theme', 'dark');
    } else {
      document.documentElement.removeAttribute('data-theme');
    }
    return clean;
  }

  try {
    applyTheme(localStorage.getItem(KEY) || 'te');
  } catch (_) {}

  window.addEventListener('storage', function (e) {
    if (e.key === KEY) applyTheme(e.newValue || 'te');
  });

  if (window.chrome && window.chrome.webview) {
    window.chrome.webview.addEventListener('message', function (e) {
      try {
        const msg = typeof e.data === 'string' ? JSON.parse(e.data) : e.data;
        if (msg && (msg.type === 'theme' || msg.theme)) {
          const t = msg.theme || 'te';
          try { localStorage.setItem(KEY, t); } catch (_) {}
          applyTheme(t);
        }
      } catch (_) {}
    });
  }

  window.GrblTheme = {
    get: function () {
      try { return localStorage.getItem(KEY) === 'dark' ? 'dark' : 'te'; }
      catch (_) { return 'te'; }
    },
    set: function (theme) {
      const clean = applyTheme(theme);
      try { localStorage.setItem(KEY, clean); } catch (_) {}
      return clean;
    },
    toggle: function () {
      return this.set(this.get() === 'dark' ? 'te' : 'dark');
    }
  };
})();
