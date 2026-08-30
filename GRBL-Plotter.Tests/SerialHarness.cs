/*  GRBL protokol katmanini donanimsiz surmek icin test kosumu.
 *
 *  YANSIMA ARTIK GEREKMIYOR. Kosum kuruldugunda ayristirma ControlSerialForm'un
 *  private uyelerindeydi ve dikise ancak yansimayla girilebiliyordu. Artik
 *  GrblConnection'in icinde ve internal - testler InternalsVisibleTo ile goruyor,
 *  yani cagrilar dogrudan. Kalan tek yansima Call(): iletme metotlari hala private.
 *
 *  Bu bedava bir sadelesme degil, olculmus bir kazanc: eskiden bir yeniden
 *  adlandirma kosumu calisma aninda dusururdu, artik derleyici yakaliyor.
 *
 *  Form hala headless kuruluyor ve port acmiyor - baglantinin kancalari onun
 *  yapicisinda baglaniyor, testin istedigi de o baglanmis baglanti.
 *
 *  DIKKAT: Grbl.Init() cagrilmazsa Grbl.statusConvert tablosu bos kaliyor ve
 *  ParseStatus bir StartsWith(null) ile patliyor. Uygulama bunu acilista cagiriyor.
 */

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;

namespace GrblPlotter.Tests
{
    internal sealed class SerialHarness : IDisposable
    {
        private readonly ControlSerialForm form;
        private readonly GrblConnection conn;

        /// <summary>
        /// Grbl.Init() TEKRAR CAGRILAMIYOR: SetMessageString sozlukleri temizlemeden
        /// dolduruyor, ikinci cagri "An item with the same key has already been added"
        /// atiyor. Uygulama acilista bir kez cagirdigi icin bugune dek fark edilmemis.
        /// </summary>
        private static bool grblInitialised;

        public SerialHarness()
        {
            TestEnv.Reset();
            if (!grblInitialised) { Grbl.Init(); grblInitialised = true; }
            ResetGrblState();

            form = new ControlSerialForm("test", 1);
            conn = form.Connection;
        }

        /// <summary>Grbl statiktir; testler arasi tasinmasin diye sifirlaniyor.</summary>
        private static void ResetGrblState()
        {
            Grbl.Status = GrblState.unknown;
            Grbl.posMachine = new XyzPoint(0, 0, 0);
            Grbl.posWork = new XyzPoint(0, 0, 0);
            Grbl.posWCO = new XyzPoint(0, 0, 0);
            Grbl.isConnected = false;
            Grbl.axisA = Grbl.axisB = Grbl.axisC = false;
            Grbl.lastMessage = "";
            Grbl.bufferSize = -1;
        }

        /// <summary>Denetleyiciden bir satir gelmis gibi davranir.</summary>
        public void Feed(string line)
        {
            conn.RxString = line;
            conn.ProcessMessages(null, EventArgs.Empty);
        }

        public void Feed(params string[] lines)
        {
            foreach (string l in lines) Feed(l);
        }

        /// <summary>
        /// Bir komsu baglantiyi baglar ve ona gonderilen satirlari toplayan listeyi
        /// dondurur. Gercek bir ikinci form gerekmiyor - PeerConnection zaten uc
        /// delegeden ibaret, testin saglamasi gereken de bu.
        /// </summary>
        public List<string> ConnectPeer(int number, bool open = true)
        {
            List<string> sent = new List<string>();
            PeerConnection peer = (number == 2) ? conn.Peer2 : conn.Peer3;

            peer.InUse = true;
            peer.IsOpen = () => open;
            peer.IsReady = () => true;
            peer.Send = s => sent.Add(s);

            return sent;
        }

        /// <summary>
        /// Baglantinin private bir metodunu cagirir. Yansimanin sardigi istisnayi acar,
        /// yoksa test TargetInvocationException goruyor ve asil hata kayboluyor.
        /// </summary>
        public void Call(string method, params object[] args)
        {
            MethodInfo m = typeof(GrblConnection).GetMethod(method,
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (m == null)
                throw new InvalidOperationException("GrblConnection." + method + " bulunamadi.");

            try { m.Invoke(conn, args); }
            catch (TargetInvocationException e)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e.InnerException).Throw();
            }
        }

        /// <summary>Baglantinin bir uyesini "Machine.Bf" gibi noktali yoldan okur.</summary>
        private object Resolve(string path)
        {
            object current = conn;

            foreach (string part in path.Split('.'))
            {
                if (current == null) return null;
                Type type = current.GetType();

                const BindingFlags any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
                FieldInfo f = type.GetField(part, any);
                if (f != null) { current = f.GetValue(current); continue; }

                PropertyInfo p = type.GetProperty(part, any);
                if (p != null) { current = p.GetValue(current); continue; }

                return "<uye yok: " + part + ">";
            }
            return current;
        }

        private string Field(string name)
        {
            object v = Resolve(name);
            return v == null ? "<null>" : v.ToString();
        }

        /// <summary>
        /// Bir alanin kendi alanlarini acar. Machine (ModState) Pn/Bf/Ln/FS gibi durum
        /// parcalarini tasiyor ama ToString'i yok, oldugu gibi basilinca yalnizca tip
        /// adi cikiyor.
        /// </summary>
        private string ExpandFields(string name)
        {
            object v = Resolve(name);
            if (v == null) return "<null>";
            if (v is string s) return s;

            List<string> parts = new List<string>();
            foreach (FieldInfo inner in v.GetType()
                         .GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                         .OrderBy(x => x.Name, StringComparer.Ordinal))
            {
                object iv = inner.GetValue(v);
                parts.Add(inner.Name + "=" + (iv == null ? "" : iv.ToString()));
            }
            return string.Join(" ", parts);
        }

        /// <summary>Gozlenebilir durumun metin goruntusu - golden ile karsilastirilir.</summary>
        public string Snapshot()
        {
            CultureInfo inv = CultureInfo.InvariantCulture;
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("state       : " + Field("State"));
            sb.AppendLine("machine     : " + ExpandFields("Machine"));
            sb.AppendLine("Grbl.Status : " + Grbl.Status);
            sb.AppendLine("posMachine  : " + Fmt(Grbl.posMachine, inv));
            sb.AppendLine("posWork     : " + Fmt(Grbl.posWork, inv));
            sb.AppendLine("posWCO      : " + Fmt(Grbl.posWCO, inv));
            sb.AppendLine("isConnected : " + Grbl.isConnected);
            sb.AppendLine("axisABC     : " + Grbl.axisA + " " + Grbl.axisB + " " + Grbl.axisC);
            sb.AppendLine("bufferSize  : " + Grbl.bufferSize.ToString(inv));
            sb.AppendLine("lastMessage : " + Grbl.lastMessage);

            // Log ciktisi da donduruluyor: kullanicinin gordugu satirlarin
            // degismedigini bu kanitliyor.
            sb.AppendLine("--- log ---");
            foreach (string line in LogLines()) sb.AppendLine(line);
            return sb.ToString();
        }

        /// <summary>Formun log kutusuna yazilanlar (connection.Log buraya varir).</summary>
        private IEnumerable<string> LogLines()
        {
            FieldInfo f = typeof(ControlSerialForm).GetField("rtbLog",
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (f == null) return new[] { "<rtbLog yok>" };

            // rtbLog adina ragmen TextBox; rtbLog2 ise RichTextBox. TextBoxBase ikisini de kapsar.
            var box = f.GetValue(form) as System.Windows.Forms.TextBoxBase;
            if (box == null) return new[] { "<rtbLog null>" };

            return box.Lines.Where(l => !string.IsNullOrWhiteSpace(l));
        }

        private static string Fmt(XyzPoint p, CultureInfo c)
        {
            return p.X.ToString("0.000", c) + " " + p.Y.ToString("0.000", c) + " " +
                   p.Z.ToString("0.000", c) + " " + p.A.ToString("0.000", c);
        }

        public void Dispose()
        {
            form?.Dispose();
        }
    }
}
