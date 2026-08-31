/*  Ayar ekranının şemasını WinForms tasarımcısından çıkarır.
 *
 *  NEDEN VAR: ayar ekranı web'e taşınıyor ama gerçek kaynak hâlâ
 *  ControlSetupForm.Designer.cs — 492 DataBindings, 49 sekme, 15.600 satır
 *  üretilmiş kod. Bunu elle kopyalamak hem uzun sürer hem de ilk ayar
 *  değişikliğinde bayatlar. Bu betik yeniden koşulabilir.
 *
 *  NE ÇIKARIR (hepsi tek tek doğrulanabilir kaynaklardan):
 *    - hangi ayar hangi kontrole bağlı   -> DataBindings.Add
 *    - kontrolün türü                     -> new System.Windows.Forms.X()
 *    - sayısal sınırlar                   -> Minimum/Maximum/DecimalPlaces/Increment
 *    - açılır liste seçenekleri           -> Items.AddRange
 *    - etiket (İngilizce + Türkçe)        -> .resx / .tr.resx
 *    - hangi sekmede                      -> Controls.Add zinciri
 *    - .NET tipi ve varsayılan            -> Settings.Designer.cs
 *
 *  NEYE GÜVENİLİR, NEYE GÜVENİLMEZ:
 *    Güvenilir - ayar adı, .NET tipi, varsayılan, sayısal sınırlar, sekme,
 *    grup, onay kutusu ve radyo düğmesi etiketleri. Hepsi doğrudan bir
 *    bildirimden geliyor.
 *
 *    Gözden geçirilmeli - sayısal alan / metin kutusu etiketleri. Tasarımcıda
 *    girdi ile etiketi arasında HİÇBİR bağ yok; ilişki yalnızca konumda.
 *    Bulunan etiketin kaynağı (labelFrom), yönü (labelHow) ve piksel uzaklığı
 *    (labelUzaklik) yazılıyor ki tahmin olduğu görünür kalsın.
 *
 *    Çözülemeyen - 90 ayarın etiketi kendisini tanımlamıyor (eksikler.
 *    etiketiPaylasan). Bunlar tablo yerleşimleri: joystick kılavuzunda "Pos 1"
 *    hem adım hem hız sütununa ait, sütun başlığı da ikisini kapsıyor. Bu
 *    belirsizlik BUGÜNKÜ arayüzde de var - kullanıcı hangisinin ne olduğunu
 *    sütun konumundan çıkarıyor. Web tarafında bunlara elle ad verilmeli.
 *
 *  DİKKAT - decimal kodlaması: tasarımcı sayıları
 *  new decimal(new int[] {lo, mid, hi, flags}) olarak yazıyor. flags'in
 *  16-23. bitleri ondalık basamak sayısı, 31. bit işaret. Bunu okumazsak
 *  0.05 gibi bir artış 5 olarak çıkar - sessizce.
 *
 *  Kullanım:  node scripts/extract-settings-schema.mjs
 */

import { readFileSync, writeFileSync, mkdirSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = join(dirname(fileURLToPath(import.meta.url)), '..');
const P = (...p) => join(root, ...p);

const designer = readFileSync(P('GRBL-Plotter/MachineControl/ControlSetupForm.Designer.cs'), 'utf8');
const settingsCs = readFileSync(P('GRBL-Plotter/Properties/Settings.Designer.cs'), 'utf8');
const resxEn = readFileSync(P('GRBL-Plotter/MachineControl/ControlSetupForm.resx'), 'utf8');
const resxTr = readFileSync(P('GRBL-Plotter/MachineControl/ControlSetupForm.tr.resx'), 'utf8');

/* ---- tasarımcının decimal dizisini gerçek sayıya çevirir ---- */
function decodeDecimal(lo, mid, hi, flags) {
  const scale = (flags >> 16) & 0xff;
  const negative = (flags & 0x80000000) !== 0;
  // 96 bitlik değer; ayar sınırları için Number yeterli (hi pratikte 0).
  const magnitude = (Number(BigInt(hi >>> 0) * 4294967296n * 4294967296n
                   + BigInt(mid >>> 0) * 4294967296n
                   + BigInt(lo >>> 0))) / Math.pow(10, scale);
  return negative ? -magnitude : magnitude;
}

/* ---- kontrol adı -> tür ---- */
const controlType = new Map();
for (const m of designer.matchAll(
  /this\.([A-Za-z_][\w]*)\s*=\s*new System\.Windows\.Forms\.(\w+)\(\)/g)) {
  controlType.set(m[1], m[2]);
}

/* ---- kontrol adı -> sayısal özellikler ---- */
const numeric = new Map();
const decimalProp = /this\.([A-Za-z_][\w]*)\.(Minimum|Maximum|Increment)\s*=\s*new decimal\(new int\[\]\s*\{\s*(-?\d+),\s*(-?\d+),\s*(-?\d+),\s*(-?\d+)\s*\}\)/g;
for (const m of designer.matchAll(decimalProp)) {
  const [, name, prop, lo, mid, hi, flags] = m;
  if (!numeric.has(name)) numeric.set(name, {});
  numeric.get(name)[prop.toLowerCase()] =
    decodeDecimal(Number(lo), Number(mid), Number(hi), Number(flags));
}
for (const m of designer.matchAll(/this\.([A-Za-z_][\w]*)\.DecimalPlaces\s*=\s*(\d+)/g)) {
  if (!numeric.has(m[1])) numeric.set(m[1], {});
  numeric.get(m[1]).decimals = Number(m[2]);
}

/* ---- açılır liste seçenekleri ---- */
const comboItems = new Map();
for (const m of designer.matchAll(
  /this\.([A-Za-z_][\w]*)\.Items\.AddRange\(new object\[\]\s*\{([\s\S]*?)\}\)/g)) {
  const items = [...m[2].matchAll(/"((?:[^"\\]|\\.)*)"/g)].map(x => x[1]);
  if (items.length) comboItems.set(m[1], items);
}

/* ---- kapsayan -> içerilen (sekme yolunu bulmak için) ---- */
const parentOf = new Map();
for (const m of designer.matchAll(
  /this\.([A-Za-z_][\w]*)\.Controls\.Add\(this\.([A-Za-z_][\w]*)\)/g)) {
  parentOf.set(m[2], m[1]);
}
function ancestry(name) {
  const chain = [];
  let cur = parentOf.get(name);
  const seen = new Set();
  while (cur && !seen.has(cur)) { seen.add(cur); chain.push(cur); cur = parentOf.get(cur); }
  return chain;
}

/* ---- resx etiketleri ---- */
function labels(xml) {
  const map = new Map();
  for (const m of xml.matchAll(
    /<data name="([^"]+)\.Text"[^>]*>\s*<value>([\s\S]*?)<\/value>/g)) {
    map.set(m[1], m[2].replace(/&amp;/g, '&').replace(/&lt;/g, '<').replace(/&gt;/g, '>').trim());
  }
  return map;
}
const enText = labels(resxEn);
const trText = labels(resxTr);

/* ---- konumlar: etiketleri girdilere eşleştirmek için ----
 *
 * Onay kutusu ve radyo düğmesi kendi metnini taşıyor, ama sayısal alan, metin
 * kutusu ve açılır listenin etiketi AYRI bir Label kontrolü. Tasarımcıda hiçbir
 * bağ yok - ilişki yalnızca konumda. WinForms alışkanlığı: etiket ya girdinin
 * solunda ya da üstünde durur, aynı kapsayıcı içinde.
 *
 * Konumlar .cs'te değil resx'te, çünkü form resources.ApplyResources kullanıyor. */
const geometry = new Map();
for (const m of resxEn.matchAll(
  /<data name="([\w]+)\.(Location|Size)"[^>]*>\s*<value>\s*(-?\d+),\s*(-?\d+)\s*<\/value>/g)) {
  const [, name, kind, a, b] = m;
  if (!geometry.has(name)) geometry.set(name, {});
  const g = geometry.get(name);
  if (kind === 'Location') { g.x = Number(a); g.y = Number(b); }
  else { g.w = Number(a); g.h = Number(b); }
}

const childrenOf = new Map();
for (const [child, parent] of parentOf) {
  if (!childrenOf.has(parent)) childrenOf.set(parent, []);
  childrenOf.get(parent).push(child);
}

/** Girdinin komşu metinlerini konumdan bulur: soldaki ve üstteki.
 *
 * NEDEN İKİSİ BİRDEN: bu formda tablo yerleşimleri var. "Drawing colors"
 * grubunda satır başlığı bir BUTTON ("Pen Up"), sütun başlığı bir LABEL
 * ("Pen width"). Yalnızca birini almak yanlış: altı ayar da "Pen width"
 * etiketiyle çıkıyordu, hangisi olduğu belirsizdi.
 *
 * Soldaki her metin taşıyan kontrol olabilir (Label, Button, CheckBox);
 * üstteki yalnızca Label - sütun başlıkları öyle yazılmış. */
function neighbours(control) {
  const g = geometry.get(control);
  const parent = parentOf.get(control);
  if (!g || g.x == null || parent == null) return {};

  const withText = (types) => (childrenOf.get(parent) ?? [])
    .filter(n => types.includes(controlType.get(n)) && enText.has(n) && enText.get(n))
    .map(n => ({ name: n, type: controlType.get(n), g: geometry.get(n) }))
    .filter(s => s.g && s.g.x != null && s.g.w != null);

  const cy = g.y + (g.h ?? 20) / 2;

  // EN YAKIN seçilmeli. Sıralayıcıyı bir kez ters yazdım ve en UZAK etiketi
  // seçti: 'gui2DInfoTranparency' 17 piksel üstündeki "Transparency of the
  // background" yerine 50 piksel üstündeki "Text size info" ile etiketlendi.
  // Sessiz bir hataydı, elle örnekleme yakaladı.

  // solda: sağ kenarı girdinin solunda, dikeyde örtüşüyor. EN YAKIN seçilir -
  // sıralayıcıyı bir kez ters yazdım ve en UZAK etiketi seçti:
  // 'gui2DInfoTranparency' 17 piksel üstündeki doğru etiket yerine 50 piksel
  // yukarıdakini aldı. Sessiz bir hataydı, elle örnekleme yakaladı.
  const left = withText(['Label', 'Button', 'CheckBox', 'RadioButton'])
    .filter(s => s.g.x + s.g.w <= g.x + 4
              && cy >= s.g.y - 4 && cy <= s.g.y + (s.g.h ?? 13) + 4)
    .map(s => ({ ...s, d: g.x - (s.g.x + s.g.w) }))
    .sort((a, b) => a.d - b.d)[0];

  // üstte: alt kenarı girdinin üstünde, yatayda örtüşüyor
  const above = withText(['Label'])
    .filter(s => s.g.y + (s.g.h ?? 13) <= g.y + 4
              && s.g.x < g.x + (g.w ?? 48) && s.g.x + s.g.w > g.x)
    .map(s => ({ ...s, d: g.y - (s.g.y + (s.g.h ?? 13)) }))
    .sort((a, b) => a.d - b.d)[0];

  return { left, above };
}

/* ---- ayar adı -> .NET tipi + varsayılan ---- */
const settingMeta = new Map();
const settingBlock = /\[global::System\.Configuration\.DefaultSettingValueAttribute\("([\s\S]*?)"\)\]\s*\]?\s*public\s+([\w.<>\[\]]+)\s+(\w+)\s*\{/g;
for (const m of settingsCs.matchAll(settingBlock)) {
  settingMeta.set(m[3], { type: m[2], default: m[1] });
}
for (const m of settingsCs.matchAll(/public\s+([\w.<>\[\]]+)\s+(\w+)\s*\{\s*\r?\n\s*get\s*\{/g)) {
  if (!settingMeta.has(m[2])) settingMeta.set(m[2], { type: m[1], default: null });
}

/* ---- bağlamalar: asıl liste ---- */
const bindings = [];
const bindRe = /this\.([A-Za-z_][\w]*)\.DataBindings\.Add\(new System\.Windows\.Forms\.Binding\("(\w+)",\s*global::GrblPlotter\.Properties\.Settings\.Default,\s*"(\w+)"/g;
for (const m of designer.matchAll(bindRe)) {
  const [, control, property, setting] = m;
  const type = controlType.get(control) ?? 'unknown';
  const chain = ancestry(control);
  const tab = chain.find(c => (controlType.get(c) === 'TabPage'));
  const group = chain.find(c => (controlType.get(c) === 'GroupBox'));
  const meta = settingMeta.get(setting) ?? { type: 'unknown', default: null };

  const entry = {
    setting,
    control,
    controlType: type,
    boundProperty: property,
    clrType: meta.type,
    default: meta.default,
    tab: tab ?? null,
    tabLabel: tab ? (enText.get(tab) ?? null) : null,
    tabLabelTr: tab ? (trText.get(tab) ?? null) : null,
    group: group ?? null,
    groupLabel: group ? (enText.get(group) ?? null) : null,
    groupLabelTr: group ? (trText.get(group) ?? null) : null,
    label: enText.get(control) ?? null,
    labelTr: trText.get(control) ?? null,
  };

  // Kendi metni yoksa etiketi komşu Label'dan al ve NEREDEN aldığını yaz -
  // konuma dayalı bir tahmin, gözden geçirilebilir olmalı.
  if (!entry.label) {
    const { left, above } = neighbours(control);

    // Soldaki satiri, ustteki sutunu adlandiriyor. Tablo yerlesiminde ikisi de
    // gerekiyor: "Pen Up" + "Pen width". Tek basina hicbiri ayari tanimlamiyor.
    if (left) {
      entry.label = enText.get(left.name) ?? null;
      entry.labelTr = trText.get(left.name) ?? null;
      entry.labelFrom = left.name;
      entry.labelHow = left.type === 'Label' ? 'sol' : 'sol/' + left.type;
      entry.labelUzaklik = left.d;
    }
    if (above) {
      entry.ustBaslik = enText.get(above.name) ?? null;
      entry.ustBaslikTr = trText.get(above.name) ?? null;
      entry.ustBaslikUzaklik = above.d;
      if (!entry.label) {
        entry.label = entry.ustBaslik;
        entry.labelTr = entry.ustBaslikTr;
        entry.labelFrom = above.name;
        entry.labelHow = 'ust';
        entry.labelUzaklik = above.d;
      }
    }
  }
  if (numeric.has(control)) entry.numeric = numeric.get(control);
  if (comboItems.has(control)) entry.options = comboItems.get(control);
  bindings.push(entry);
}

bindings.sort((a, b) =>
  (a.tabLabel ?? 'zzz').localeCompare(b.tabLabel ?? 'zzz') || a.setting.localeCompare(b.setting));

/* ---- rapor: neyin eksik olduğunu SAKLAMA ---- */
const gaps = {
  toplam: bindings.length,
  sekmesiBulunamayan: bindings.filter(b => !b.tab).length,
  ingilizceEtiketiOlmayan: bindings.filter(b => !b.label).length,
  turkceEtiketiOlmayan: bindings.filter(b => !b.labelTr).length,
  etiketiKomsudan: bindings.filter(b => b.labelFrom).length,
  tipiBilinmeyenAyar: bindings.filter(b => b.clrType === 'unknown').length,
  varsayilaniOlmayan: bindings.filter(b => b.default === null).length,
  sayisalAmaSinirsiz: bindings.filter(
    b => b.controlType === 'NumericUpDown' && !b.numeric).length,
  // Konuma dayali eslesme sessizce yanilabilir; bu iki sayi onu gorunur tutuyor.
  etiketiUzaktan: bindings.filter(b => (b.labelUzaklik ?? 0) > 24).length,
  etiketiPaylasan: 0,   // asagida dolduruluyor
};

/* Ayni grup icinde ayni etikete sahip ayarlar: etiket dogru olsa bile ayari
 * TANIMLAMIYOR demektir - genellikle bir tablo satir basligi (ornegin joystick
 * kilavuzunda "Pos 4" hem A adimi hem Z hizi icin). Web tarafinda bunlara
 * sutun basligi da gerekecek. */
const sharedLabel = new Map();
for (const b of bindings) {
  if (!b.label) continue;
  const key = (b.group ?? b.tab ?? '') + '|' + b.label;
  if (!sharedLabel.has(key)) sharedLabel.set(key, []);
  sharedLabel.get(key).push(b);
}
for (const group of sharedLabel.values()) {
  if (group.length > 1) for (const b of group) b.etiketPaylasimli = group.length;
}
gaps.etiketiPaylasan = bindings.filter(b => b.etiketPaylasimli).length;

const out = {
  uretildi: 'scripts/extract-settings-schema.mjs',
  kaynak: 'GRBL-Plotter/MachineControl/ControlSetupForm.Designer.cs',
  eksikler: gaps,
  ayarlar: bindings,
};

const target = P('GRBL-Plotter/WebUI/settings/schema.json');
mkdirSync(dirname(target), { recursive: true });
writeFileSync(target, JSON.stringify(out, null, 2) + '\n', 'utf8');

console.log('schema.json yazildi:', bindings.length, 'ayar');
for (const [k, v] of Object.entries(gaps)) console.log('  ' + k + ': ' + v);
const tabs = new Set(bindings.map(b => b.tabLabel ?? '(yok)'));
console.log('  farkli sekme: ' + tabs.size);
