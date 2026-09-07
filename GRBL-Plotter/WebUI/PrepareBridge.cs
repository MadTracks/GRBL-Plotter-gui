/*  Ana pencerenin HAZIRLIK kipi ile motor arasindaki kopru.
 *
 *  YON C'NIN MOCKUP'INDAKI iki panel: Katmanlar ve Ozellikler.
 *
 *  NE GOSTERIYOR, NE GOSTERMIYOR - bu ayrim bilerek yapildi:
 *
 *    Katmanlar   dosyadaki her kalem icin renk, ad, genislik. HEPSI BU.
 *                Arac tablosundaki feed hizi, mil devri ve Z derinligi BURAYA
 *                GELMIYOR: onlar makine kurulumuna ait, ise degil. Bugunku arac
 *                listesi hepsini gosteriyor ve kalabaligin bir sebebi bu.
 *
 *    Ozellikler  is basina degisen dort sey: boyut (salt okunur), kalem
 *                genisliginin kaynagi, yol siralamasi, orijin. Geri kalan 492
 *                ayar ayarlar ekraninda kaliyor.
 *
 *  Bu bir urun karari ve zayif noktasi su: hangi ayarin gercekten is basina
 *  degistigine dair OLCUM YOK. Dordu mockup'tan ve sagduyudan. Kullanimda
 *  "buna surekli ayarlara gidiyorum" denen bir ayar cikarsa buraya tasinmali.
 *
 *  KATMANLAR ARAC TABLOSUNDAN GELIYOR - denendi, geri alindi (2026-09-05).
 *
 *  Mockup'ta "Katmanlar" dosyanin renkleri. Kulagabatan dogru yol Graphic'in
 *  ice aktarma gruplarini (groupedGraphic) gostermek: her renk/katman icin bir
 *  kayit, ustelik yol uzunlugunu da tasiyorlar. Yazildi, sonra OLCULDU ve geri
 *  alindi:
 *
 *    - Uygulamanin VARSAYILANI importGroupObjects = false (MainForm.Designer.cs).
 *      Gruplama kapaliyken GroupAllGraphics false donuyor ve groupedGraphic BOS
 *      kaliyor. Yani varsayilan kurulumda panel hic satir gostermezdi - bugun
 *      hic degilse arac tablosunu gosteriyor.
 *    - 28 golden fixture'in HICBIRI birden fazla grup uretmiyor.
 *      graphic_grbl_4colors.svg'de dort ayri stroke rengi VAR (olculdu) ama
 *      cikti tek grup: PenColor="000000". Yani iyilesmeyi gosterecek bir ornek
 *      bile bulunamadi.
 *
 *  Kisacasi degisiklik varsayilan durumda paneli bosaltiyordu ve hicbir durumda
 *  daha iyi oldugu gosterilemedi. Gruplama acikken gerceki katmanlari gormek
 *  isteniyorsa once "gruplama acik + cok gruplu bir dosya" ornegi bulunmali;
 *  o ornek olmadan bu yol tekrar denenmemeli.
 */

using System;
using System.Collections.Generic;
using System.Drawing;
using GrblPlotter.Helper;
using System.Globalization;
using System.Web.Script.Serialization;

namespace GrblPlotter.WebUI
{
    internal sealed class PrepareBridge
    {
        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();

        /// <summary>
        /// Bir ayar degisti; dosyanin yeniden ice aktarilmasi gerekiyor. MainForm
        /// bunu bagliyor - kopru kendi basina yeniden yukleyemez, hangi dosyanin
        /// yuklu oldugunu bilmiyor.
        /// </summary>
        public event EventHandler ReimportNeeded;

        /// <summary>
        /// Kullanici hazirligi bitirdi, calistirmaya geciyor.
        ///
        /// Ust banttaki kip anahtari zaten iki yone de gidiyor; bu dugme
        /// GEZINME degil, IS AKISI: mockup'ta (design/Main.dc.html) Ozellikler
        /// panelinin altinda duruyor ve "burasi bitti, sirada su var" diyor.
        /// Kipi kopru degil MainForm uyguluyor - kip anahtariyla ayni gerekce.
        /// </summary>
        public event EventHandler SwitchToRun;

        /// <summary>
        /// Sayfaya gonderilecek durum. MainForm WebPanel.Post'a bagliyor.
        /// </summary>
        public event EventHandler<string> StateChanged;

        /// <summary>
        /// Disaridan bir sey degisti; sayfayi tazele.
        ///
        /// NEDEN GEREKLI: sayfa durumu bir kez aciliste soruyor, sonra yalnizca
        /// KENDI gonderdigi mesajlarin cevabiyla tazeleniyor. Ana pencereye
        /// gomulu panel ise hep acik: kullanici dosya yukledigi anda katman
        /// listesi ve boyut BAYATLAR ve panel eski dosyayi gostermeye devam eder.
        /// Bagimsiz pencerede fark edilmiyordu cunku pencere dosyadan SONRA
        /// aciliyordu.
        /// </summary>
        public void PushState()
        {
            if (StateChanged == null) return;
            StateChanged(this, new JavaScriptSerializer { MaxJsonLength = int.MaxValue }
                                   .Serialize(BuildState()));
        }

        public string Handle(string json)
        {
            JavaScriptSerializer js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            Dictionary<string, object> msg;
            try { msg = js.Deserialize<Dictionary<string, object>>(json); }
            catch (Exception err) { Logger.Warn(err, "Cozulemeyen mesaj: {0}", json); return null; }

            object type;
            if (msg == null || !msg.TryGetValue("type", out type)) return null;

            switch (Text(type))
            {
                case "load":
                    return js.Serialize(BuildState());

                case "setProperty":
                    return js.Serialize(SetProperty(Text(Get(msg, "key")), Get(msg, "value")));

                case "switchToRun":
                    SwitchToRun?.Invoke(this, EventArgs.Empty);
                    return js.Serialize(BuildState());

                case "setWidth":
                    return js.Serialize(SetWidth((int)Num(msg, "tool", -1), Num(msg, "width", 0)));

                default:
                    return null;
            }
        }

        private static Dictionary<string, object> BuildState()
        {
            ImportSettings.Refresh();

            List<Dictionary<string, object>> layers = new List<Dictionary<string, object>>();
            foreach (ToolProperty tool in ToolList.toolListArray)
            {
                /* GENISLIK ToolList.GetToolDiameter'DAN OKUNUYOR, tool.GroupWidth'ten
                 * DEGIL. Ikisi ayni sey degil: arac listesi uygulaniyorsa genislik
                 * cihaza ozel alandan (Laser/Plotter/Router.Diameter) geliyor ve
                 * GroupWidth yok sayiliyor.
                 *
                 * Ilk yazista GroupWidth gosterilip GroupWidth yaziliyordu; cihaz
                 * profili etkinken degeri degistirmek hicbir sey yapmiyordu -
                 * denemede cikti. */
                layers.Add(new Dictionary<string, object> {
                    { "tool", (int)tool.ToolNr },
                    { "name", tool.ToolName ?? "" },
                    { "layer", tool.GroupLayer ?? "" },
                    { "color", ColorTranslator.ToHtml(tool.GroupColor) },
                    { "width", ToolList.GetToolDiameter(tool.ToolNr) } });
            }

            return new Dictionary<string, object>
            {
                { "type", "state" },
                { "layers", layers },
                { "size", Size() },
                /* Genisligin hangi alandan geldigi. Kullanici degeri degistirdiginde
                 * neyi degistirdigini bilmeli - ayni sayi iki farkli yerde durabilir. */
                { "widthSource", DeviceProfile.ApplyToolList
                    ? DeviceProfile.GetSelectedDeviceName() + " profili"
                    : "araç listesi (genel)" },
                { "properties", new Dictionary<string, object> {
                    { "widthFromToolTable", ImportSettings.Current.importGCToolListUse },
                    { "sortByDistance", ImportSettings.Current.importGraphicSortDistance },
                    { "origin", ImportSettings.Current.importGraphicOffsetOrigin },
                    { "unitMm", ImportSettings.Current.importUnitmm } } }
            };
        }

        /// <summary>
        /// Yuklu grafigin olculeri. SALT OKUNUR: boyut degistirmek bir donusum,
        /// ayar degil - o is donusum araclarinda kaliyor.
        /// </summary>
        private static Dictionary<string, object> Size()
        {
            Dimensions d = VisuGCode.xyzSize;
            return new Dictionary<string, object> {
                { "x", d.dimx }, { "y", d.dimy }, { "z", d.dimz },
                { "loaded", d.dimx > 0 || d.dimy > 0 } };
        }

        /// <summary>
        /// Bir ozelligi degistirir ve yeniden ice aktarma gerektigini bildirir.
        ///
        /// NEDEN YENIDEN ICE AKTARMA: bunlarin hepsi IMPORT ayari, yani zaten
        /// uretilmis G-code'u degistirmiyorlar. Dosya yeniden okunmazsa kullanici
        /// ayari degistirir ve hicbir sey olmaz - sessiz bir yalan.
        /// </summary>
        private Dictionary<string, object> SetProperty(string key, object raw)
        {
            bool changed;

            switch (key)
            {
                case "widthFromToolTable":
                    Properties.Settings.Default.importGCToolListUse = Flag(raw);
                    changed = true;
                    break;

                case "sortByDistance":
                    Properties.Settings.Default.importGraphicSortDistance = Flag(raw);
                    changed = true;
                    break;

                case "origin":
                    Properties.Settings.Default.importGraphicOffsetOrigin = Flag(raw);
                    changed = true;
                    break;

                case "unitMm":
                    Properties.Settings.Default.importUnitmm = Flag(raw);
                    changed = true;
                    break;

                default:
                    Logger.Warn("Bilinmeyen ozellik: {0}", key);
                    return Failed("bilinmeyen özellik: " + key);
            }

            if (changed) ReimportNeeded?.Invoke(this, EventArgs.Empty);
            return BuildState();
        }

        /// <summary>
        /// Bir kalemin genisligini degistirir. En sik yapilan is: genislik yolun
        /// nasil ciziliecegini belirliyor, ve dosyadan gelen deger cogu zaman
        /// gercek kalemle ayni degil.
        /// </summary>
        private Dictionary<string, object> SetWidth(int toolNr, double width)
        {
            if (width <= 0) return Failed("genişlik sıfırdan büyük olmalı");

            bool found = false;
            foreach (ToolProperty tool in ToolList.toolListArray)
            {
                if (tool.ToolNr != toolNr) continue;

                /* YURURLUKTEKI alana yaz. Esleme ToolList.GetToolDiameter ile ayni
                 * olmali - okunan alandan baskasina yazmak, degeri degistirip
                 * hicbir sey olmamasi demek. */
                if (!DeviceProfile.ApplyToolList)
                    tool.GroupWidth = (float)width;
                else if (DeviceProfile.SelectedDevice == DeviceSelection.Laser)
                    tool.Laser.Diameter = (float)width;
                else if (DeviceProfile.SelectedDevice == DeviceSelection.Plotter)
                    tool.Plotter.Diameter = (float)width;
                else if (DeviceProfile.SelectedDevice == DeviceSelection.Router)
                    tool.Router.Diameter = (float)width;
                else
                    tool.GroupWidth = (float)width;

                found = true;
                break;
            }

            if (!found) return Failed("kalem bulunamadı: " + toolNr);

            ReimportNeeded?.Invoke(this, EventArgs.Empty);
            return BuildState();
        }

        private static Dictionary<string, object> Failed(string reason)
        {
            return new Dictionary<string, object> {
                { "type", "error" }, { "reason", reason } };
        }

        private static object Get(Dictionary<string, object> p, string key)
        {
            object value;
            return p.TryGetValue(key, out value) ? value : null;
        }

        private static string Text(object raw, string fallback = "")
        {
            if (raw == null) return fallback;
            return Convert.ToString(raw, CultureInfo.InvariantCulture);
        }

        private static bool Flag(object raw)
        {
            if (raw is bool b) return b;
            bool parsed;
            return bool.TryParse(Text(raw), out parsed) && parsed;
        }

        private static double Num(Dictionary<string, object> p, string key, double fallback)
        {
            object raw = Get(p, key);
            if (raw == null) return fallback;
            double parsed;
            return double.TryParse(Text(raw), NumberStyles.Float,
                                   CultureInfo.InvariantCulture, out parsed) ? parsed : fallback;
        }
    }
}
