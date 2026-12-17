/*  Kesici-cizici (cutter-plotter) arac turleri katalogu.
 *
 *  Her arac turu (kalem, surukleme bicagi, tegetsel bicak, yarim kesim, katlama,
 *  firca, ozel) hangi ortak ve ozel ozellik gruplarini gosterecegini veriyle
 *  tanimlar. Yeni bir baslik eklendiginde yalnizca bu kataloga bir tanim eklenir
 *  veya Register(...) cagrilir; arayuz kodu degismez.
 */

using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace GrblPlotter
{
    public sealed class ToolTypeDefinition
    {
        public string Id { get; set; }
        public string LabelTr { get; set; }
        public string LabelEn { get; set; }
        public string DescriptionTr { get; set; }
        public string Badge { get; set; }
        public float DefaultDiameter { get; set; }
        public float DefaultFeedXY { get; set; }
        public float DefaultFeedZ { get; set; }
        public int DefaultPasses { get; set; }
        public float DefaultSaveZ { get; set; } = 5.0f;
        public float DefaultFinalZ { get; set; } = -0.5f;
        public float DefaultSaveS { get; set; } = 200f;
        public float DefaultFinalS { get; set; } = 800f;
        public string[] PropertyGroups { get; set; }
        public string[] SpecificFields { get; set; }
    }

    [DataContract]
    public sealed class ToolTypeDefaultOverride
    {
        [DataMember(Name = "id")] public string Id { get; set; }
        [DataMember(Name = "diameter")] public float Diameter { get; set; }
        [DataMember(Name = "feedXY")] public float FeedXY { get; set; }
        [DataMember(Name = "feedZ")] public float FeedZ { get; set; }
        [DataMember(Name = "passes")] public int Passes { get; set; }
        [DataMember(Name = "saveZ")] public float SaveZ { get; set; }
        [DataMember(Name = "finalZ")] public float FinalZ { get; set; }
        [DataMember(Name = "saveS")] public float SaveS { get; set; }
        [DataMember(Name = "finalS")] public float FinalS { get; set; }
    }

    [DataContract]
    internal sealed class ToolDefaultsFileModel
    {
        [DataMember(Name = "version")] public int Version { get; set; } = 1;
        [DataMember(Name = "items")] public List<ToolTypeDefaultOverride> Items { get; set; } = new List<ToolTypeDefaultOverride>();
    }

    public static class ToolTypeCatalog
    {
        private static readonly object Sync = new object();
        private static readonly List<ToolTypeDefinition> Items = new List<ToolTypeDefinition>();
        private static readonly Dictionary<string, ToolTypeDefinition> ById =
            new Dictionary<string, ToolTypeDefinition>(StringComparer.OrdinalIgnoreCase);

        public static readonly string[] CommonPropertyGroups = new[]
        {
            "core",      // Ad, renk, sira, aktiflik, XY ilerleme hizi
            "lift"       // Baslik kaldir/indir (Servo PWM veya Z Yukari/Asagi + gecikmeler)
        };

        static ToolTypeCatalog()
        {
            ResetDefaults();
        }

        public static void ResetDefaults()
        {
            lock (Sync)
            {
                Items.Clear();
                ById.Clear();

                RegisterInternal(new ToolTypeDefinition
                {
                    Id = "pen",
                    LabelTr = "Çizim kalemi / Keçeli",
                    LabelEn = "Drawing Pen / Marker",
                    DescriptionTr = "Çizgi çizimi, etiketleme ve taramalı dolgu (hatch fill).",
                    Badge = "ÇİZİM",
                    DefaultDiameter = 0.5f,
                    DefaultFeedXY = 2400f,
                    DefaultFeedZ = 800f,
                    DefaultPasses = 1,
                    PropertyGroups = new[] { "core", "size", "lift", "fill", "toolChange" },
                    SpecificFields = new[] { "diameter", "hatchFill", "hatchDistance", "hatchAngle", "hatchCross" }
                });

                RegisterInternal(new ToolTypeDefinition
                {
                    Id = "drag_knife",
                    LabelTr = "Sürükleme bıçağı (Drag knife)",
                    LabelEn = "Drag / Swivel Knife",
                    DescriptionTr = "Döner yataklı vinil/folyo/kağıt bıçağı; köşelerde ofset telafisi ve aşırı kesim uygular.",
                    Badge = "KESİM",
                    DefaultDiameter = 0.2f,
                    DefaultFeedXY = 1500f,
                    DefaultFeedZ = 600f,
                    DefaultPasses = 1,
                    PropertyGroups = new[] { "core", "lift", "depth", "knifePath", "toolChange" },
                    SpecificFields = new[] { "bladeOffset", "dragAngle", "overcutLength", "passes", "zIncrement" }
                });

                RegisterInternal(new ToolTypeDefinition
                {
                    Id = "pencil",
                    LabelTr = "Kurşun kalem (Pencil)",
                    LabelEn = "Graphite Pencil",
                    DescriptionTr = "Z ekseni baskı kontrollü teknik çizim, kalıp ve şablon işaretleme.",
                    Badge = "KALEM",
                    DefaultDiameter = 0.5f,
                    DefaultFeedXY = 2200f,
                    DefaultFeedZ = 700f,
                    DefaultPasses = 1,
                    PropertyGroups = new[] { "core", "size", "lift", "depth", "fill", "toolChange" },
                    SpecificFields = new[] { "diameter", "hatchFill", "hatchDistance", "hatchAngle" }
                });

                RegisterInternal(new ToolTypeDefinition
                {
                    Id = "tangential_knife",
                    LabelTr = "Teğetsel bıçak (Tangential knife)",
                    LabelEn = "Tangential Knife",
                    DescriptionTr = "Motorlu döner teğetsel eksen (A/B/C) ile yönlenen kesim bıçağı; keskin köşe dönüşleri ve kalın malzemeler.",
                    Badge = "TEĞETSEL",
                    DefaultDiameter = 0.4f,
                    DefaultFeedXY = 1400f,
                    DefaultFeedZ = 500f,
                    DefaultPasses = 1,
                    PropertyGroups = new[] { "core", "lift", "depth", "tangential", "knifePath", "toolChange" },
                    SpecificFields = new[] { "tangentialAxis", "swivelAngle", "tangentialShortening", "overcutLength", "passes" }
                });

                RegisterInternal(new ToolTypeDefinition
                {
                    Id = "oscillating_knife",
                    LabelTr = "Osilasyonlu (Titreşimli) bıçak",
                    LabelEn = "Oscillating Tangential Knife",
                    DescriptionTr = "Yüksek frekanslı dikey titreşim + teğetsel eksen ile karton, oluklu mukavva, deri, keçe ve köpük kesimi.",
                    Badge = "OSİLASYON",
                    DefaultDiameter = 0.8f,
                    DefaultFeedXY = 900f,
                    DefaultFeedZ = 400f,
                    DefaultPasses = 1,
                    PropertyGroups = new[] { "core", "lift", "depth", "tangential", "knifePath", "toolChange" },
                    SpecificFields = new[] { "tangentialAxis", "swivelAngle", "overcutLength", "passes", "zIncrement" }
                });

                RegisterInternal(new ToolTypeDefinition
                {
                    Id = "rotary_knife",
                    LabelTr = "Döner bıçak (Rotary)",
                    LabelEn = "Rotary Wheel Blade",
                    DescriptionTr = "Döner disk bıçak + teğetsel eksen; kumaş, deri, tekstil ve lifli malzemelerde çekme yapmadan temiz kesim.",
                    Badge = "DÖNER",
                    DefaultDiameter = 1.0f,
                    DefaultFeedXY = 1600f,
                    DefaultFeedZ = 500f,
                    DefaultPasses = 1,
                    PropertyGroups = new[] { "core", "lift", "depth", "tangential", "knifePath", "toolChange" },
                    SpecificFields = new[] { "tangentialAxis", "swivelAngle", "overcutLength", "passes" }
                });

                RegisterInternal(new ToolTypeDefinition
                {
                    Id = "kiss_cut",
                    LabelTr = "Yarım kesim (Kiss-cut)",
                    LabelEn = "Kiss-Cut Blade",
                    DescriptionTr = "Taşıyıcı kağıdı kesmeden yalnızca üst folyo/etiket katmanını keser.",
                    Badge = "ETİKET",
                    DefaultDiameter = 0.2f,
                    DefaultFeedXY = 1800f,
                    DefaultFeedZ = 600f,
                    DefaultPasses = 1,
                    PropertyGroups = new[] { "core", "lift", "depth", "knifePath", "toolChange" },
                    SpecificFields = new[] { "kissDepthOrPwm", "bladeOffset", "overcutLength" }
                });

                RegisterInternal(new ToolTypeDefinition
                {
                    Id = "crease",
                    LabelTr = "Katlama / Kırım tekerleği",
                    LabelEn = "Creasing / Scoring Wheel",
                    DescriptionTr = "Kutu ve ambalaj katlama izleri; kesimden önce uygulanması önerilir.",
                    Badge = "KIRIM",
                    DefaultDiameter = 1.2f,
                    DefaultFeedXY = 1600f,
                    DefaultFeedZ = 600f,
                    DefaultPasses = 2,
                    PropertyGroups = new[] { "core", "size", "lift", "depth", "toolChange" },
                    SpecificFields = new[] { "wheelWidth", "creaseDepthOrPwm", "passes" }
                });

                RegisterInternal(new ToolTypeDefinition
                {
                    Id = "brush",
                    LabelTr = "Fırça / Kaligrafi ucu",
                    LabelEn = "Brush / Calligraphy Pen",
                    DescriptionTr = "Çizgi kalınlığına göre Z derinliği ve periyodik mürekkep tazeleme (bölme/alt-rutin) destekler.",
                    Badge = "FIRÇA",
                    DefaultDiameter = 2.0f,
                    DefaultFeedXY = 1000f,
                    DefaultFeedZ = 400f,
                    DefaultPasses = 1,
                    PropertyGroups = new[] { "core", "size", "lift", "depth", "split", "fill", "toolChange" },
                    SpecificFields = new[] { "diameter", "depthFromWidth", "segmentLength", "subroutineDip" }
                });

                RegisterInternal(new ToolTypeDefinition
                {
                    Id = "regmark",
                    LabelTr = "Regmark / Kamera İşareti",
                    LabelEn = "Registration Mark (Camera)",
                    DescriptionTr = "Kamera hizalama işaretleri katmanı. Kesimde bıçakla kesilmez, kamera modunda otomatik regmark olarak okunur.",
                    Badge = "REGMARK",
                    DefaultDiameter = 6.0f,
                    DefaultFeedXY = 3000f,
                    DefaultFeedZ = 1000f,
                    DefaultPasses = 1,
                    PropertyGroups = new[] { "core" },
                    SpecificFields = new[] { "diameter" }
                });

                RegisterInternal(new ToolTypeDefinition
                {
                    Id = "custom",
                    LabelTr = "Özel başlık (Custom)",
                    LabelEn = "Custom Tool Head",
                    DescriptionTr = "Özel M/G komutları ve tüm gelişmiş parametre gruplarına açık genel başlık.",
                    Badge = "ÖZEL",
                    DefaultDiameter = 0.5f,
                    DefaultFeedXY = 1500f,
                    DefaultFeedZ = 500f,
                    DefaultPasses = 1,
                    PropertyGroups = new[] { "core", "size", "lift", "depth", "knifePath", "tangential", "fill", "split", "toolChange" },
                    SpecificFields = new[] { "customPenDownCmd", "customPenUpCmd", "diameter", "passes" }
                });
            }
        }

        public static IReadOnlyList<ToolTypeDefinition> GetAll()
        {
            lock (Sync)
            {
                return new List<ToolTypeDefinition>(Items);
            }
        }

        public static ToolTypeDefinition GetOrDefault(string id)
        {
            lock (Sync)
            {
                if (!string.IsNullOrWhiteSpace(id) && ById.TryGetValue(id.Trim(), out ToolTypeDefinition found))
                    return found;
                return ById["pen"];
            }
        }

        public static void Register(ToolTypeDefinition definition)
        {
            if (definition == null || string.IsNullOrWhiteSpace(definition.Id))
                throw new ArgumentException("ToolTypeDefinition.Id boş olamaz.", nameof(definition));

            lock (Sync)
            {
                RegisterInternal(definition);
            }
        }

        public static bool UpdateDefaults(string id, ToolTypeDefaultOverride patch)
        {
            if (string.IsNullOrWhiteSpace(id) || patch == null) return false;
            lock (Sync)
            {
                if (!ById.TryGetValue(id.Trim(), out ToolTypeDefinition def))
                    return false;

                if (patch.Diameter > 0f && !float.IsNaN(patch.Diameter) && !float.IsInfinity(patch.Diameter))
                    def.DefaultDiameter = Math.Max(0.01f, Math.Min(100f, patch.Diameter));
                if (patch.FeedXY > 0f && !float.IsNaN(patch.FeedXY) && !float.IsInfinity(patch.FeedXY))
                    def.DefaultFeedXY = Math.Max(10f, Math.Min(30000f, patch.FeedXY));
                if (patch.FeedZ > 0f && !float.IsNaN(patch.FeedZ) && !float.IsInfinity(patch.FeedZ))
                    def.DefaultFeedZ = Math.Max(10f, Math.Min(10000f, patch.FeedZ));
                if (patch.Passes >= 1)
                    def.DefaultPasses = Math.Max(1, Math.Min(50, patch.Passes));
                if (!float.IsNaN(patch.SaveZ) && !float.IsInfinity(patch.SaveZ))
                    def.DefaultSaveZ = Math.Max(-200f, Math.Min(200f, patch.SaveZ));
                if (!float.IsNaN(patch.FinalZ) && !float.IsInfinity(patch.FinalZ))
                    def.DefaultFinalZ = Math.Max(-200f, Math.Min(200f, patch.FinalZ));
                if (!float.IsNaN(patch.SaveS) && !float.IsInfinity(patch.SaveS))
                    def.DefaultSaveS = Math.Max(0f, Math.Min(10000f, patch.SaveS));
                if (!float.IsNaN(patch.FinalS) && !float.IsInfinity(patch.FinalS))
                    def.DefaultFinalS = Math.Max(0f, Math.Min(10000f, patch.FinalS));

                return true;
            }
        }

        public static void LoadUserDefaults(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
                return;

            try
            {
                byte[] raw = File.ReadAllBytes(filePath);
                var ser = new DataContractJsonSerializer(typeof(ToolDefaultsFileModel));
                using (var ms = new MemoryStream(raw))
                {
                    var model = ser.ReadObject(ms) as ToolDefaultsFileModel;
                    if (model?.Items == null) return;
                    foreach (ToolTypeDefaultOverride item in model.Items)
                    {
                        if (item != null && !string.IsNullOrWhiteSpace(item.Id))
                            UpdateDefaults(item.Id, item);
                    }
                }
            }
            catch
            {
                // Bozuk kullanici dosyasi uygulamayi dusurmemeli; fabrika varsayilanlari kalir.
            }
        }

        public static void SaveUserDefaults(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath)) return;

            var model = new ToolDefaultsFileModel();
            lock (Sync)
            {
                foreach (ToolTypeDefinition def in Items)
                {
                    model.Items.Add(new ToolTypeDefaultOverride
                    {
                        Id = def.Id,
                        Diameter = def.DefaultDiameter,
                        FeedXY = def.DefaultFeedXY,
                        FeedZ = def.DefaultFeedZ,
                        Passes = def.DefaultPasses,
                        SaveZ = def.DefaultSaveZ,
                        FinalZ = def.DefaultFinalZ,
                        SaveS = def.DefaultSaveS,
                        FinalS = def.DefaultFinalS
                    });
                }
            }

            string dir = Path.GetDirectoryName(Path.GetFullPath(filePath));
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            var ser = new DataContractJsonSerializer(typeof(ToolDefaultsFileModel));
            using (var ms = new MemoryStream())
            {
                ser.WriteObject(ms, model);
                string tmp = filePath + ".tmp";
                File.WriteAllBytes(tmp, ms.ToArray());
                if (File.Exists(filePath))
                    File.Delete(filePath);
                File.Move(tmp, filePath);
            }
        }

        public static bool ResetToolToFactory(string id, string filePath = null)
        {
            if (string.IsNullOrWhiteSpace(id)) return false;
            string key = id.Trim();

            var snapshot = new List<ToolTypeDefaultOverride>();
            lock (Sync)
            {
                if (!ById.ContainsKey(key)) return false;
                foreach (ToolTypeDefinition def in Items)
                {
                    if (string.Equals(def.Id, key, StringComparison.OrdinalIgnoreCase)) continue;
                    snapshot.Add(new ToolTypeDefaultOverride
                    {
                        Id = def.Id,
                        Diameter = def.DefaultDiameter,
                        FeedXY = def.DefaultFeedXY,
                        FeedZ = def.DefaultFeedZ,
                        Passes = def.DefaultPasses,
                        SaveZ = def.DefaultSaveZ,
                        FinalZ = def.DefaultFinalZ,
                        SaveS = def.DefaultSaveS,
                        FinalS = def.DefaultFinalS
                    });
                }
            }

            ResetDefaults();
            foreach (ToolTypeDefaultOverride item in snapshot)
                UpdateDefaults(item.Id, item);

            if (!string.IsNullOrWhiteSpace(filePath))
                SaveUserDefaults(filePath);
            return true;
        }

        public static void ResetAllToFactory(string filePath = null)
        {
            ResetDefaults();
            if (!string.IsNullOrWhiteSpace(filePath) && File.Exists(filePath))
            {
                try { File.Delete(filePath); } catch { }
            }
        }

        private static void RegisterInternal(ToolTypeDefinition definition)
        {
            string key = definition.Id.Trim();
            if (ById.TryGetValue(key, out ToolTypeDefinition existing))
            {
                int idx = Items.IndexOf(existing);
                if (idx >= 0) Items[idx] = definition;
            }
            else
            {
                Items.Add(definition);
            }
            ById[key] = definition;
        }
    }
}
