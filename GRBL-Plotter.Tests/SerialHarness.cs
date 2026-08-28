/*  GRBL protokol katmanını donanımsız sürmek için test koşumu.
 *
 *  NEDEN YANSIMA (reflection): ControlSerialForm bir Form ve ayrıştırma onun private
 *  üyelerinde — rxString alanı + ProcessMessages metodu. Amaç seri katmanı yeniden
 *  yapılandırmadan ÖNCE davranışını dondurmak, o yüzden üretim kodunu değiştirmeden
 *  dikişe giriyoruz. Ayrım yapıldıktan sonra bu yansıma gidecek.
 *
 *  Form headless kuruluyor (ölçüldü) ve port açmıyor; yapıcısı yalnızca kontrolleri
 *  kurup ayar okuyor.
 *
 *  DİKKAT: Grbl.Init() çağrılmazsa Grbl.statusConvert tablosu boş kalıyor ve
 *  ParseStatus bir StartsWith(null) ile patlıyor. Uygulama bunu açılışta çağırıyor.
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
        private readonly FieldInfo connectionField;
        private readonly MethodInfo processMessages;

        /// <summary>
        /// Grbl.Init() TEKRAR ÇAĞRILAMIYOR: SetMessageString sözlükleri temizlemeden
        /// dolduruyor, ikinci çağrı "An item with the same key has already been added"
        /// atıyor. Uygulama açılışta bir kez çağırdığı için bugüne dek fark edilmemiş.
        /// </summary>
        private static bool grblInitialised;

        public SerialHarness()
        {
            TestEnv.Reset();
            if (!grblInitialised) { Grbl.Init(); grblInitialised = true; }
            ResetGrblState();

            form = new ControlSerialForm("test", 1);

            Type t = typeof(ControlSerialForm);
            processMessages = t.GetMethod("ProcessMessages", BindingFlags.Instance | BindingFlags.NonPublic);

            // Gelen satır artık formda değil, GrblConnection.RxString'de.
            connectionField = t.GetField("connection", BindingFlags.Instance | BindingFlags.NonPublic);

            if (processMessages == null || connectionField == null)
                throw new InvalidOperationException(
                    "ControlSerialForm.ProcessMessages / connection bulunamadı - " +
                    "yeniden adlandırıldıysa koşum güncellenmeli.");
        }

        /// <summary>Grbl statiktir; testler arası taşınmasın diye sıfırlanıyor.</summary>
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

        /// <summary>Denetleyiciden bir satır gelmiş gibi davranır.</summary>
        public void Feed(string line)
        {
            object conn = connectionField.GetValue(form);
            conn.GetType().GetProperty("RxString").SetValue(conn, line);
            processMessages.Invoke(form, new object[] { null, EventArgs.Empty });
        }

        public void Feed(params string[] lines)
        {
            foreach (string l in lines) Feed(l);
        }

        /// <summary>
        /// Formun kendi alanını yansımayla okur.
        ///
        /// Makinenin ANLIK DURUMU statik Grbl sınıfında değil, ControlSerialForm'un
        /// grblStateNow alanında tutuluyor; Pn/Bf/Ln/FS de aynı şekilde formun
        /// machineState'inde. Ayrımın düzelteceği şey tam olarak bu - durum bir
        /// pencerenin içinde yaşıyor.
        /// </summary>
        private string FormField(string name)
        {
            object v = Resolve(name);
            return v == null ? "<null>" : v.ToString();
        }

        /// <summary>
        /// Formun bir üyesini ya da "connection.X" biçiminde bağlantı nesnesinin bir
        /// özelliğini okur. Durum GrblConnection'a taşındıkça yol buradan değişiyor.
        /// </summary>
        private object Resolve(string path)
        {
            object current = form;
            Type type = typeof(ControlSerialForm);

            foreach (string part in path.Split('.'))
            {
                if (current == null) return null;
                type = current.GetType();

                const BindingFlags any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
                FieldInfo f = type.GetField(part, any);
                if (f != null) { current = f.GetValue(current); continue; }

                PropertyInfo p = type.GetProperty(part, any);
                if (p != null) { current = p.GetValue(current); continue; }

                return "<üye yok: " + part + ">";
            }
            return current;
        }

        /// <summary>
        /// Bir alanın kendi alanlarını açar. machineState (ModState) Pn/Bf/Ln/FS gibi
        /// durum parçalarını taşıyor ama ToString'i yok, olduğu gibi basılınca yalnızca
        /// tip adı çıkıyor.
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

        /// <summary>Gözlenebilir durumun metin görüntüsü - golden ile karşılaştırılır.</summary>
        public string Snapshot()
        {
            CultureInfo inv = CultureInfo.InvariantCulture;
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("state       : " + FormField("connection.State"));
            sb.AppendLine("machine     : " + ExpandFields("connection.Machine"));
            sb.AppendLine("Grbl.Status : " + Grbl.Status);
            sb.AppendLine("posMachine  : " + Fmt(Grbl.posMachine, inv));
            sb.AppendLine("posWork     : " + Fmt(Grbl.posWork, inv));
            sb.AppendLine("posWCO      : " + Fmt(Grbl.posWCO, inv));
            sb.AppendLine("isConnected : " + Grbl.isConnected);
            sb.AppendLine("axisABC     : " + Grbl.axisA + " " + Grbl.axisB + " " + Grbl.axisC);
            sb.AppendLine("bufferSize  : " + Grbl.bufferSize.ToString(inv));
            sb.AppendLine("lastMessage : " + Grbl.lastMessage);

            // Log çıktısı da donduruluyor: AddToLog'u kancaya çevirdiğimizde
            // kullanıcının gördüğü satırların değişmediğini bu kanıtlayacak.
            sb.AppendLine("--- log ---");
            foreach (string line in LogLines()) sb.AppendLine(line);
            return sb.ToString();
        }

        /// <summary>Formun log kutusuna yazılanlar (AddToLog buraya yazıyor).</summary>
        private IEnumerable<string> LogLines()
        {
            FieldInfo f = typeof(ControlSerialForm).GetField("rtbLog",
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (f == null) return new[] { "<rtbLog yok>" };

            // rtbLog adına rağmen TextBox; rtbLog2 ise RichTextBox. TextBoxBase ikisini de kapsar.
            var box = f.GetValue(form) as System.Windows.Forms.TextBoxBase;
            if (box == null) return new[] { "<rtbLog null>" };

            return box.Lines.Where(l => !string.IsNullOrWhiteSpace(l));
        }

        private static string Fmt(XyzPoint p, CultureInfo c)
        {
            return p.X.ToString("0.000", c) + " " + p.Y.ToString("0.000", c) + " " +
                   p.Z.ToString("0.000", c) + " " + p.A.ToString("0.000", c);
        }

        /// <summary>
        /// Bir komsu baglantiyi baglar ve ona gonderilen satirlari toplayan listeyi
        /// dondurur. Gercek bir ikinci form gerekmiyor - PeerConnection zaten uc
        /// delegeden ibaret, testin saglamasi gereken de bu.
        /// </summary>
        public List<string> ConnectPeer(int number, bool open = true)
        {
            List<string> sent = new List<string>();

            object conn = connectionField.GetValue(form);
            object peer = conn.GetType().GetProperty("Peer" + number).GetValue(conn);
            Type pt = peer.GetType();

            pt.GetProperty("InUse").SetValue(peer, true);
            pt.GetProperty("IsOpen").SetValue(peer, new Func<bool>(() => open));
            pt.GetProperty("IsReady").SetValue(peer, new Func<bool>(() => true));
            pt.GetProperty("Send").SetValue(peer, new Action<string>(s => sent.Add(s)));

            return sent;
        }

        /// <summary>
        /// Formun private bir metodunu cagirir. Yansimanin sardigi istisnayi acar,
        /// yoksa test TargetInvocationException goruyor ve asil hata kayboluyor.
        /// </summary>
        public void Call(string method, params object[] args)
        {
            MethodInfo m = typeof(ControlSerialForm).GetMethod(method,
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (m == null)
                throw new InvalidOperationException("ControlSerialForm." + method + " bulunamadi.");

            try { m.Invoke(form, args); }
            catch (TargetInvocationException e)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e.InnerException).Throw();
            }
        }

        public void Dispose()
        {
            form?.Dispose();
        }
    }
}
