using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Salter.Models;

namespace Salter.Services
{
    /// <summary>
    /// Ölçümleri CSV'ye yazar. Türkçe Excel'in doğrudan açabilmesi için ayırıcı ';', ondalık ',' ve dosya UTF-8 BOM'ludur.
    /// </summary>
    public static class CsvExport
    {
        private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

        public static string Header
        {
            get { return "Zaman;Çıkış;Ad;Durum;Akım (A);Gerilim (V);Güç (W);Güç faktörü;Enerji (kWh)"; }
        }

        /// <summary>Bir tam okumanın satırları: önce PDU toplamı (çıkış "Toplam"), sonra her çıkış.</summary>
        public static IEnumerable<string> Rows(PduSnapshot snapshot)
        {
            string time = snapshot.Time.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            yield return Join(time, "Toplam", snapshot.Name, "", Num(snapshot.TotalCurrent, 2), Num(snapshot.TotalVoltage, 1),
                Num(snapshot.TotalPower, 0), "", Num(snapshot.TotalEnergy, 1));
            foreach (var o in snapshot.Outlets)
            {
                yield return Join(time, o.Number.ToString(CultureInfo.InvariantCulture), o.Name, OutletStatusInfo.Label(o.Status),
                    Num(o.Current, 2), Num(o.Voltage, 1), Num(o.Power, 0), Num(o.PowerFactor, 2), Num(o.Energy, 1));
            }
        }

        public static string Build(IEnumerable<PduSnapshot> snapshots)
        {
            var sb = new StringBuilder();
            sb.AppendLine(Header);
            foreach (var s in snapshots)
                foreach (var row in Rows(s)) sb.AppendLine(row);
            return sb.ToString();
        }

        public static Encoding FileEncoding { get { return new UTF8Encoding(true); } }

        private static string Num(double? value, int decimals)
        {
            return value.HasValue ? value.Value.ToString("F" + decimals, Tr) : "";
        }

        private static string Join(params string[] fields)
        {
            var parts = new string[fields.Length];
            for (int i = 0; i < fields.Length; i++) parts[i] = Escape(fields[i]);
            return string.Join(";", parts);
        }

        internal static string Escape(string field)
        {
            if (field == null) return "";
            if (field.IndexOfAny(new[] { ';', '"', '\r', '\n' }) < 0) return field;
            return "\"" + field.Replace("\"", "\"\"") + "\"";
        }
    }
}
