using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Serialization;
using Salter.Snmp;

namespace Salter.Models
{
    /// <summary>Okunan / yazılan her değerin adı.</summary>
    public enum OidField
    {
        PduName,
        TotalCurrent,
        TotalVoltage,
        TotalPower,
        TotalEnergy,
        OutletName,
        OutletCurrent,
        OutletVoltage,
        OutletPower,
        OutletPowerFactor,
        OutletEnergy,
        OutletStatus
    }

    /// <summary>Bir değerin OID şablonu ve ölçek çarpanı. Şablonda {taban}, {n} ve {n+1} yer tutucuları kullanılabilir.</summary>
    public sealed class OidEntry
    {
        public OidEntry() { Scale = 1; }

        public OidEntry(OidField field, string template, double scale)
        {
            Field = field;
            Template = template;
            Scale = scale;
        }

        [XmlAttribute]
        public OidField Field { get; set; }

        [XmlAttribute]
        public string Template { get; set; }

        /// <summary>Ham sayı bu çarpanla çarpılır (ör. cihaz 142 döndürüp 1,42 A kastediyorsa 0,01).</summary>
        [XmlAttribute]
        public double Scale { get; set; }
    }

    /// <summary>Bir çıkışın durum / kontrol OID'i (sabit eşleme tablosunun bir satırı).</summary>
    public sealed class OutletOid
    {
        public OutletOid() { }

        public OutletOid(int outlet, string template)
        {
            Outlet = outlet;
            Template = template;
        }

        [XmlAttribute]
        public int Outlet { get; set; }

        [XmlAttribute]
        public string Template { get; set; }
    }

    /// <summary>
    /// Cihazın OID haritası. OID'ler kodda değil ayarlarda durur: cihazda yanlış çıkan bir OID ya da ölçek,
    /// yeniden derlemeden Ayarlar sayfasından düzeltilir.
    /// </summary>
    public sealed class OidMap
    {
        public const string DefaultBase = "1.3.6.1.4.1.21317.1.3.2.2.2";

        /// <summary>
        /// Varsayılan haritanın sürümü. Eski sürümle kaydedilmiş ayarlar yüklenirken, kullanıcının değiştirmediği
        /// (eski varsayılanla aynı kalan) şablonlar yeni varsayılana taşınır (<see cref="Migrate"/>).
        /// 1: ilk liste (sütunlar bir kaymış). 2: cihazda doğrulanan dizilim (09.12.2026).
        /// 3: çıkış adları {taban}.2.10.1.2.n (cihazda doğrulandı, 10.12.2026).
        /// </summary>
        public const int CurrentVersion = 3;

        public OidMap()
        {
            Base = DefaultBase;
            Entries = new List<OidEntry>();
            StatusTable = new List<OutletOid>();
        }

        /// <summary>Haritanın hangi varsayılan sürümüne göre kaydedildiği (eski dosyalarda 0).</summary>
        [XmlAttribute("Surum")]
        public int Version { get; set; }

        public string Base { get; set; }

        public List<OidEntry> Entries { get; set; }

        /// <summary>
        /// Çıkış başına durum / kontrol OID'i. Tabloda satırı olan çıkış için OutletStatus şablonu yerine bu kullanılır.
        /// Formül yerine sabit tablo: cihaz {taban}.2.10 dalını enerji tablosuna ayırdığı için numaralandırma 10'u atlar.
        /// </summary>
        public List<OutletOid> StatusTable { get; set; }

        /// <summary>ATEN PDU için başlangıç haritası (ürün sahibinin verdiği OID listesi; güç OID'indeki eksik nokta düzeltildi).</summary>
        public static OidMap CreateDefault()
        {
            var map = new OidMap { Version = CurrentVersion };
            map.Entries.AddRange(DefaultEntries());
            map.StatusTable.AddRange(DefaultStatusTable());
            return map;
        }

        /// <summary>
        /// ATEN PDU çıkış durum / kontrol OID'leri. {taban}.2.10 enerji tablosu olduğu için 9. çıkıştan itibaren
        /// numara bir kayar: 1–8 → .2.2–.2.9, 9–16 → .2.11–.2.18 (ürün sahibinin verdiği tablo).
        /// </summary>
        public static IEnumerable<OutletOid> DefaultStatusTable()
        {
            yield return new OutletOid(1, "{taban}.2.2.0");
            yield return new OutletOid(2, "{taban}.2.3.0");
            yield return new OutletOid(3, "{taban}.2.4.0");
            yield return new OutletOid(4, "{taban}.2.5.0");
            yield return new OutletOid(5, "{taban}.2.6.0");
            yield return new OutletOid(6, "{taban}.2.7.0");
            yield return new OutletOid(7, "{taban}.2.8.0");
            yield return new OutletOid(8, "{taban}.2.9.0");
            yield return new OutletOid(9, "{taban}.2.11.0");
            yield return new OutletOid(10, "{taban}.2.12.0");
            yield return new OutletOid(11, "{taban}.2.13.0");
            yield return new OutletOid(12, "{taban}.2.14.0");
            yield return new OutletOid(13, "{taban}.2.15.0");
            yield return new OutletOid(14, "{taban}.2.16.0");
            yield return new OutletOid(15, "{taban}.2.17.0");
            yield return new OutletOid(16, "{taban}.2.18.0");
        }

        /// <summary>Tablodaki satır (yoksa null).</summary>
        public OutletOid StatusRow(int outlet)
        {
            return StatusTable == null ? null : StatusTable.FirstOrDefault(r => r.Outlet == outlet && !string.IsNullOrWhiteSpace(r.Template));
        }

        /// <summary>
        /// Cihazda doğrulanan çıkış tablosu ({taban}.2.1.1.X.n): 2 akım, 3 gerilim, 4 güç, 5 enerji, 6 bilinmiyor
        /// (tamsayı), 7 güç faktörü. Çıkış adları ayrı tabloda: {taban}.2.10.1.2.n (ad verilmemiş çıkışta boş metin,
        /// kartta "Çıkış n" yazar).
        /// </summary>
        public static IEnumerable<OidEntry> DefaultEntries()
        {
            yield return new OidEntry(OidField.PduName, "{taban}.1.2.0", 1);
            yield return new OidEntry(OidField.TotalCurrent, "{taban}.1.3.1.2.1", 1);
            yield return new OidEntry(OidField.TotalVoltage, "{taban}.1.3.1.3.1", 1);
            yield return new OidEntry(OidField.TotalPower, "{taban}.1.3.1.4.1", 1);
            yield return new OidEntry(OidField.TotalEnergy, "{taban}.1.3.1.5.1", 1);
            yield return new OidEntry(OidField.OutletName, "{taban}.2.10.1.2.{n}", 1);
            yield return new OidEntry(OidField.OutletCurrent, "{taban}.2.1.1.2.{n}", 1);
            yield return new OidEntry(OidField.OutletVoltage, "{taban}.2.1.1.3.{n}", 1);
            yield return new OidEntry(OidField.OutletPower, "{taban}.2.1.1.4.{n}", 1);
            yield return new OidEntry(OidField.OutletPowerFactor, "{taban}.2.1.1.7.{n}", 1);
            yield return new OidEntry(OidField.OutletEnergy, "{taban}.2.1.1.5.{n}", 1);
            yield return new OidEntry(OidField.OutletStatus, "{taban}.2.{n+1}.0", 1);
        }

        /// <summary>Sürüm 1'in (ilk verilen listenin) varsayılan şablonları: taşıma için.</summary>
        private static readonly Dictionary<OidField, string> Version1Templates = new Dictionary<OidField, string>
        {
            { OidField.OutletName, "{taban}.2.1.1.2.{n}" },
            { OidField.OutletCurrent, "{taban}.2.1.1.3.{n}" },
            { OidField.OutletVoltage, "{taban}.2.1.1.4.{n}" },
            { OidField.OutletPower, "{taban}.2.1.1.5.{n}" },
            { OidField.OutletEnergy, "{taban}.2.10.1.2.{n}" }
        };

        /// <summary>Sürüm 2'nin farklı olan varsayılanları (sürüm 1'den taşırken ara adım).</summary>
        private static readonly Dictionary<OidField, string> Version2Templates = new Dictionary<OidField, string>
        {
            { OidField.OutletName, "" }
        };

        /// <summary>
        /// Eski sürümle kaydedilmiş haritayı günceller: eski varsayılanla aynı kalan şablon yeni varsayılana geçer,
        /// kullanıcının elle değiştirdiği şablon korunur. Değişiklik olduysa true.
        /// </summary>
        public bool Migrate()
        {
            if (Version >= CurrentVersion) return false;
            bool changed = false;
            if (Version < 2)
            {
                foreach (OidEntry entry in Entries)
                {
                    string old;
                    if (!Version1Templates.TryGetValue(entry.Field, out old)) continue;
                    if (string.Equals((entry.Template ?? "").Trim(), old, StringComparison.Ordinal))
                    {
                        entry.Template = Version2Templates.ContainsKey(entry.Field)
                            ? Version2Templates[entry.Field]
                            : DefaultEntries().First(e => e.Field == entry.Field).Template;
                        changed = true;
                    }
                }
            }
            if (Version < 3)
            {
                // Sürüm 2'de çıkış adının yeri bilinmiyordu (boş şablon): kullanıcı bir şey yazmadıysa yeni yere geçer
                OidEntry name = Entries.FirstOrDefault(e => e.Field == OidField.OutletName);
                if (name != null && string.IsNullOrWhiteSpace(name.Template))
                {
                    name.Template = DefaultEntries().First(e => e.Field == OidField.OutletName).Template;
                    changed = true;
                }
            }
            Version = CurrentVersion;
            return changed;
        }

        /// <summary>Şablon boşsa değer okunmaz (ör. cihazda yeri bilinmeyen çıkış adı).</summary>
        public bool IsDefined(OidField field, int outlet)
        {
            if (field == OidField.OutletStatus && StatusRow(outlet) != null) return true;
            return !string.IsNullOrWhiteSpace(Get(field).Template);
        }

        public static bool IsOutletField(OidField field)
        {
            return field >= OidField.OutletName;
        }

        public static string FieldLabel(OidField field)
        {
            switch (field)
            {
                case OidField.PduName: return "PDU adı";
                case OidField.TotalCurrent: return "Toplam akım (A)";
                case OidField.TotalVoltage: return "Gerilim (V)";
                case OidField.TotalPower: return "Toplam güç (W)";
                case OidField.TotalEnergy: return "Toplam enerji (kWh)";
                case OidField.OutletName: return "Çıkış adı";
                case OidField.OutletCurrent: return "Çıkış akımı (A)";
                case OidField.OutletVoltage: return "Çıkış gerilimi (V)";
                case OidField.OutletPower: return "Çıkış gücü (W)";
                case OidField.OutletPowerFactor: return "Güç faktörü";
                case OidField.OutletEnergy: return "Çıkış enerjisi (kWh)";
                case OidField.OutletStatus: return "Durum / kontrol (tabloda olmayan çıkışlar)";
                default: return field.ToString();
            }
        }

        public OidEntry Get(OidField field)
        {
            OidEntry entry = Entries.FirstOrDefault(e => e.Field == field);
            if (entry == null) entry = DefaultEntries().First(e => e.Field == field);
            return entry;
        }

        public double ScaleOf(OidField field)
        {
            double scale = Get(field).Scale;
            return scale == 0 || double.IsNaN(scale) || double.IsInfinity(scale) ? 1 : scale;
        }

        /// <summary>Alanın OID'ini çözer. Çıkış alanlarında <paramref name="outlet"/> 1'den başlar.</summary>
        public Oid Resolve(OidField field, int outlet)
        {
            if (field == OidField.OutletStatus)
            {
                OutletOid row = StatusRow(outlet);
                if (row != null) return Oid.Parse(Expand(row.Template, outlet));
            }
            return Oid.Parse(Expand(Get(field).Template, outlet));
        }

        /// <summary>Şablondaki yer tutucuları doldurur: {taban} → Base, {n+1} → outlet+1, {n} → outlet.</summary>
        public string Expand(string template, int outlet)
        {
            if (template == null) throw new FormatException("OID şablonu boş");
            string baseText = (Base ?? DefaultBase).Trim().TrimEnd('.');
            return template.Trim()
                .Replace("{taban}", baseText)
                .Replace("{n+1}", (outlet + 1).ToString(CultureInfo.InvariantCulture))
                .Replace("{n}", outlet.ToString(CultureInfo.InvariantCulture));
        }

        /// <summary>OID tabanın altındaysa kısaltır: 1.3.6.1.4.1.21317.1.3.2.2.2.2.11.0 → {taban}.2.11.0</summary>
        public string ShortForm(Oid oid)
        {
            string text = oid.ToString();
            string baseText = (Base ?? DefaultBase).Trim().TrimEnd('.');
            return text.StartsWith(baseText + ".", StringComparison.Ordinal) ? "{taban}" + text.Substring(baseText.Length) : text;
        }

        /// <summary>Haritayı denetler; her sorun için Türkçe bir satır döndürür (boşsa geçerli).</summary>
        public IList<string> Validate(int outletCount)
        {
            var problems = new List<string>();
            Oid baseOid;
            string error;
            if (!Oid.TryParse(Base, out baseOid, out error)) problems.Add("Taban OID geçersiz: " + error);
            foreach (OidField field in Enum.GetValues(typeof(OidField)))
            {
                OidEntry entry = Get(field);
                int sample = IsOutletField(field) ? 1 : 0;
                Oid oid;
                if (field != OidField.OutletStatus && string.IsNullOrWhiteSpace(entry.Template)) continue; // okunmaz
                if (!Oid.TryParse(Expand(entry.Template ?? "", sample), out oid, out error))
                    problems.Add(FieldLabel(field) + ": " + error);
                if (entry.Scale == 0 || double.IsNaN(entry.Scale)) problems.Add(FieldLabel(field) + ": ölçek 0 olamaz");
            }
            if (StatusTable != null)
            {
                foreach (OutletOid row in StatusTable.Where(r => !string.IsNullOrWhiteSpace(r.Template)))
                {
                    Oid oid;
                    if (!Oid.TryParse(Expand(row.Template, row.Outlet), out oid, out error))
                        problems.Add("Çıkış " + row.Outlet + " durum OID'i: " + error);
                }
            }
            if (problems.Count == 0)
            {
                // Aynı OID'i iki değer için okumak çoğunlukla yazım hatasıdır
                var seen = new Dictionary<Oid, string>();
                foreach (OidField field in Enum.GetValues(typeof(OidField)))
                {
                    int last = IsOutletField(field) ? outletCount : 0;
                    for (int n = IsOutletField(field) ? 1 : 0; n <= last; n++)
                    {
                        if (!IsDefined(field, n)) continue;
                        Oid oid = Resolve(field, n);
                        string label = FieldLabel(field) + (IsOutletField(field) ? " (çıkış " + n + ")" : "");
                        string other;
                        if (seen.TryGetValue(oid, out other)) problems.Add("Aynı OID iki değerde: " + other + " ve " + label + " → " + oid);
                        else seen[oid] = label;
                    }
                }
            }
            return problems;
        }

        public OidMap Clone()
        {
            var copy = new OidMap();
            copy.Version = Version;
            copy.Base = Base;
            copy.Entries = Entries.Select(e => new OidEntry(e.Field, e.Template, e.Scale)).ToList();
            copy.StatusTable = (StatusTable ?? new List<OutletOid>()).Select(r => new OutletOid(r.Outlet, r.Template)).ToList();
            return copy;
        }
    }
}
