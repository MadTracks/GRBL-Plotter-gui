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
        private readonly FieldInfo rxStringField;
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
            rxStringField = t.GetField("rxString", BindingFlags.Instance | BindingFlags.NonPublic);
            processMessages = t.GetMethod("ProcessMessages", BindingFlags.Instance | BindingFlags.NonPublic);

            if (rxStringField == null || processMessages == null)
                throw new InvalidOperationException(
                    "ControlSerialForm.rxString / ProcessMessages bulunamadı - " +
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
            rxStringField.SetValue(form, line);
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
            FieldInfo f = typeof(ControlSerialForm).GetField(name,
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (f == null) return "<alan yok: " + name + ">";
            object v = f.GetValue(form);
            return v == null ? "<null>" : v.ToString();
        }

        /// <summary>
        /// Bir alanın kendi alanlarını açar. machineState (ModState) Pn/Bf/Ln/FS gibi
        /// durum parçalarını taşıyor ama ToString'i yok, olduğu gibi basılınca yalnızca
        /// tip adı çıkıyor.
        /// </summary>
        private string ExpandFields(string name)
        {
            FieldInfo f = typeof(ControlSerialForm).GetField(name,
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (f == null) return "<alan yok: " + name + ">";
            object v = f.GetValue(form);
            if (v == null) return "<null>";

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
            sb.AppendLine("grblStateNow: " + FormField("grblStateNow"));
            sb.AppendLine("machineState: " + ExpandFields("machineState"));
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

        public void Dispose()
        {
            form?.Dispose();
        }
    }
}
