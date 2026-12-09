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

    /// <summary>
    /// Cihazın OID haritası. OID'ler kodda değil ayarlarda durur: cihazda yanlış çıkan bir OID ya da ölçek,
    /// yeniden derlemeden Ayarlar sayfasından düzeltilir.
    /// </summary>
    public sealed class OidMap
    {
        public const string DefaultBase = "1.3.6.1.4.1.21317.1.3.2.2.2";

        public OidMap()
        {
            Base = DefaultBase;
            Entries = new List<OidEntry>();
        }

        public string Base { get; set; }

        public List<OidEntry> Entries { get; set; }

        /// <summary>ATEN PDU için başlangıç haritası (ürün sahibinin verdiği OID listesi; güç OID'indeki eksik nokta düzeltildi).</summary>
        public static OidMap CreateDefault()
        {
            var map = new OidMap();
            map.Entries.AddRange(DefaultEntries());
            return map;
        }

        public static IEnumerable<OidEntry> DefaultEntries()
        {
            yield return new OidEntry(OidField.PduName, "{taban}.1.2.0", 1);
            yield return new OidEntry(OidField.TotalCurrent, "{taban}.1.3.1.2.1", 1);
            yield return new OidEntry(OidField.TotalVoltage, "{taban}.1.3.1.3.1", 1);
            yield return new OidEntry(OidField.TotalPower, "{taban}.1.3.1.4.1", 1);
            yield return new OidEntry(OidField.TotalEnergy, "{taban}.1.3.1.5.1", 1);
            yield return new OidEntry(OidField.OutletName, "{taban}.2.1.1.2.{n}", 1);
            yield return new OidEntry(OidField.OutletCurrent, "{taban}.2.1.1.3.{n}", 1);
            yield return new OidEntry(OidField.OutletVoltage, "{taban}.2.1.1.4.{n}", 1);
            yield return new OidEntry(OidField.OutletPower, "{taban}.2.1.1.5.{n}", 1);
            yield return new OidEntry(OidField.OutletPowerFactor, "{taban}.2.1.1.7.{n}", 1);
            yield return new OidEntry(OidField.OutletEnergy, "{taban}.2.10.1.2.{n}", 1);
            yield return new OidEntry(OidField.OutletStatus, "{taban}.2.{n+1}.0", 1);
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
                case OidField.OutletStatus: return "Durum / kontrol";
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
                if (!Oid.TryParse(Expand(entry.Template ?? "", sample), out oid, out error))
                    problems.Add(FieldLabel(field) + ": " + error);
                if (entry.Scale == 0 || double.IsNaN(entry.Scale)) problems.Add(FieldLabel(field) + ": ölçek 0 olamaz");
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
            copy.Base = Base;
            copy.Entries = Entries.Select(e => new OidEntry(e.Field, e.Template, e.Scale)).ToList();
            return copy;
        }
    }
}
