/*  Web koordinat sistemi ekrani ile makine arasindaki kopru.
 *
 *  ONCEKI DORT KOPRUDEN FARKI - VE BU FARK ONEMLI: bunlar G-code URETIYORDU,
 *  bu MAKINEYI HAREKET ETTIRIYOR. G28'e gitmek gercek bir eksen hareketi.
 *
 *  BU YUZDEN SAYFA SERBEST KOMUT GONDEREMEZ. Kopru yalnizca ADLANDIRILMIS
 *  eylemleri kabul ediyor ("select", "setWork", "g28move" ...) ve G-code
 *  dizesini KENDISI kuruyor. Sayfadan gelen tek sayisal deger koordinat sistemi
 *  numarasi ve o da 1..6 arasina kirpiliyor.
 *
 *  Sayfadan gelen metni porta gecirseydik, arayuzdeki bir hata - ya da sayfaya
 *  sizan herhangi bir icerik - dogrudan makine hareketine donusurdu. Kalip
 *  boyle kurulmali; sonraki makine ekranlari da bunu izlemeli.
 *
 *  KOMUTU KENDISI GONDERMIYOR: CommandReady olayini tetikliyor ve MainForm bunu
 *  eski formun kullandigi AYNI isleyiciye (OnRaiseCoordSystemEvent) bagliyor.
 */

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Web.Script.Serialization;

namespace GrblPlotter.WebUI
{
    internal sealed class CoordSystemBridge
    {
        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();

        /// <summary>Gonderilecek komut hazir. MainForm porta iletiyor.</summary>
        public event EventHandler<CmdEventArgs> CommandReady;

        public string Handle(string json)
        {
            JavaScriptSerializer js = new JavaScriptSerializer();
            Dictionary<string, object> msg;
            try { msg = js.Deserialize<Dictionary<string, object>>(json); }
            catch (Exception err) { Logger.Warn(err, "Cozulemeyen mesaj: {0}", json); return null; }

            object type;
            if (msg == null || !msg.TryGetValue("type", out type)) return null;

            switch (Text(type))
            {
                case "load":
                case "refresh":
                    return js.Serialize(BuildState());

                case "action":
                    return js.Serialize(Act(Text(Get(msg, "name")), (int)Num(msg, "system", 0)));

                default:
                    return null;
            }
        }

        /// <summary>Ekranda gosterilen butun koordinatlar ve baglanti durumu.</summary>
        private static Dictionary<string, object> BuildState()
        {
            Dictionary<string, object> systems = new Dictionary<string, object>();
            for (int i = 1; i <= 6; i++)
            {
                string name = "G5" + (i + 3).ToString(CultureInfo.InvariantCulture);
                systems[name] = Grbl.DisplayCoord(name);
            }

            return new Dictionary<string, object>
            {
                { "type", "state" },
                { "connected", Grbl.isConnected },
                { "systems", systems },
                { "g28", Grbl.DisplayCoord("G28") },
                { "g30", Grbl.DisplayCoord("G30") },
                { "g92", Grbl.DisplayCoord("G92") },
                { "prb", Grbl.DisplayCoord("PRB") },
                { "prbOk", Grbl.GetPRBStatus() },
                { "tlo", Grbl.DisplayCoord("TLO") },
                { "work", Coord(Grbl.posWork) },
                { "marker", Coord(Grbl.PosMarker) }
            };
        }

        /// <summary>
        /// Adlandirilmis eylemi G-code'a cevirir ve gonderir.
        ///
        /// BAGLI DEGILSE HICBIR SEY GONDERMIYOR: eski form da once bunu kontrol
        /// ediyordu. Baglantisiz gonderim sessizce kaybolur ve kullanici komutun
        /// ise yaradigini saniyor.
        /// </summary>
        private Dictionary<string, object> Act(string name, int system)
        {
            if (!Grbl.isConnected)
                return Failed("makine bağlı değil");

            /* 1..6 disina cikan bir numara G10 L2 P0 gibi anlamsiz - ya da yanlis -
             * bir komut uretirdi. Kirpma degil reddetme: sessizce baska bir sisteme
             * yazmak, yanlis yere sifir koymak demek. */
            bool needsSystem = name == "select" || name == "setWork"
                            || name == "setMarker" || name == "setZero";
            if (needsSystem && (system < 1 || system > 6))
                return Failed("geçersiz koordinat sistemi: " + system);

            string command;
            switch (name)
            {
                case "select":
                    command = "G5" + (system + 3).ToString(CultureInfo.InvariantCulture);
                    break;

                case "setWork": command = SetCoord(system, Grbl.posWork); break;
                case "setMarker": command = SetCoord(system, Grbl.PosMarker); break;
                case "setZero": command = SetCoord(system, new XyzPoint()); break;

                case "g28move": command = "G28"; break;
                case "g28set": command = "G28.1"; break;
                case "g30move": command = "G30"; break;
                case "g30set": command = "G30.1"; break;
                case "g92off": command = "G92.1"; break;

                case "g43":
                    command = string.Format(CultureInfo.InvariantCulture,
                                            "G43.1 Z{0:0.000}", Grbl.posWork.Z);
                    break;
                case "g49": command = "G49"; break;

                default:
                    Logger.Warn("Bilinmeyen eylem: {0}", name);
                    return Failed("bilinmeyen eylem: " + name);
            }

            CommandReady?.Invoke(this, new CmdEventArgs(command));

            Dictionary<string, object> reply = BuildState();
            reply["sent"] = command;
            return reply;
        }

        /// <summary>
        /// G10 L2 - bir koordinat sisteminin sifirini yazar. Eksen sayisi makineye
        /// gore degisiyor, o yuzden A/B/C yalnizca varsa ekleniyor.
        /// </summary>
        private static string SetCoord(int nr, XyzPoint point)
        {
            string cmd = string.Format(CultureInfo.InvariantCulture,
                "G10 L2 P{0} X{1:0.000} Y{2:0.000} Z{3:0.000}", nr, point.X, point.Y, point.Z);

            if (Grbl.axisA) cmd = string.Format(CultureInfo.InvariantCulture, "{0} A{1:0.000}", cmd, point.A);
            if (Grbl.axisB) cmd = string.Format(CultureInfo.InvariantCulture, "{0} B{1:0.000}", cmd, point.B);
            if (Grbl.axisC) cmd = string.Format(CultureInfo.InvariantCulture, "{0} C{1:0.000}", cmd, point.C);

            return cmd;
        }

        private static Dictionary<string, object> Coord(XyzPoint p)
        {
            return new Dictionary<string, object> {
                { "x", p.X }, { "y", p.Y }, { "z", p.Z } };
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
