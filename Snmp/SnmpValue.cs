using System;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Salter.Snmp
{
    /// <summary>Bir değişkenin değeri: tipi (BER etiketi) ve çözülmüş içeriği.</summary>
    public sealed class SnmpValue
    {
        private SnmpValue(byte tag)
        {
            Tag = tag;
        }

        /// <summary>BER etiketi (0x02 Integer, 0x04 OctetString, 0x81 noSuchInstance …).</summary>
        public byte Tag { get; private set; }

        /// <summary>Integer32 değeri.</summary>
        public long? Integer { get; private set; }

        /// <summary>Counter32, Gauge32, TimeTicks, Counter64 değeri.</summary>
        public ulong? Unsigned { get; private set; }

        /// <summary>OCTET STRING ham baytları.</summary>
        public byte[] Bytes { get; private set; }

        public Oid ObjectId { get; private set; }

        /// <summary>noSuchObject, noSuchInstance ya da endOfMibView: değer yok.</summary>
        public bool IsException
        {
            get { return Tag == Ber.NoSuchObject || Tag == Ber.NoSuchInstance || Tag == Ber.EndOfMibView; }
        }

        public static readonly SnmpValue Null = new SnmpValue(Ber.Null);

        public static SnmpValue FromInteger(long value)
        {
            var v = new SnmpValue(Ber.Integer);
            v.Integer = value;
            return v;
        }

        public static SnmpValue FromString(string text)
        {
            var v = new SnmpValue(Ber.OctetString);
            v.Bytes = Encoding.UTF8.GetBytes(text ?? "");
            return v;
        }

        public static SnmpValue FromBytes(byte[] bytes)
        {
            var v = new SnmpValue(Ber.OctetString);
            v.Bytes = (byte[])bytes.Clone();
            return v;
        }

        public static SnmpValue FromUnsigned(byte tag, ulong value)
        {
            if (tag != Ber.Counter32 && tag != Ber.Gauge32 && tag != Ber.TimeTicks && tag != Ber.Counter64)
                throw new ArgumentException("İşaretsiz tip değil: 0x" + tag.ToString("X2"));
            var v = new SnmpValue(tag);
            v.Unsigned = value;
            return v;
        }

        public static SnmpValue FromOid(Oid oid)
        {
            var v = new SnmpValue(Ber.ObjectIdentifier);
            v.ObjectId = oid;
            return v;
        }

        public static SnmpValue FromException(byte tag)
        {
            if (tag != Ber.NoSuchObject && tag != Ber.NoSuchInstance && tag != Ber.EndOfMibView)
                throw new ArgumentException("İstisna tipi değil: 0x" + tag.ToString("X2"));
            return new SnmpValue(tag);
        }

        /// <summary>Kullanıcıya gösterilecek tip adı.</summary>
        public string TypeName
        {
            get
            {
                switch (Tag)
                {
                    case Ber.Integer: return "Integer32";
                    case Ber.OctetString: return "OctetString";
                    case Ber.Null: return "Null";
                    case Ber.ObjectIdentifier: return "OID";
                    case Ber.IpAddress: return "IpAddress";
                    case Ber.Counter32: return "Counter32";
                    case Ber.Gauge32: return "Gauge32";
                    case Ber.TimeTicks: return "TimeTicks";
                    case Ber.Opaque: return "Opaque";
                    case Ber.Counter64: return "Counter64";
                    case Ber.NoSuchObject: return "noSuchObject";
                    case Ber.NoSuchInstance: return "noSuchInstance";
                    case Ber.EndOfMibView: return "endOfMibView";
                    default: return "0x" + Tag.ToString("X2");
                }
            }
        }

        /// <summary>OCTET STRING'i metin olarak verir; yazdırılamayan bayt varsa null.</summary>
        public string Text
        {
            get
            {
                if (Bytes == null) return null;
                string s = Encoding.UTF8.GetString(Bytes).TrimEnd('\0');
                if (s.Any(c => char.IsControl(c) && c != '\r' && c != '\n' && c != '\t')) return null;
                return s;
            }
        }

        /// <summary>Ham değerin okunur hali (tanılama ekranı için).</summary>
        public string Display
        {
            get
            {
                if (Integer.HasValue) return Integer.Value.ToString(CultureInfo.InvariantCulture);
                if (Unsigned.HasValue) return Unsigned.Value.ToString(CultureInfo.InvariantCulture);
                if (ObjectId != null) return ObjectId.ToString();
                if (Tag == Ber.IpAddress && Bytes != null && Bytes.Length == 4)
                    return string.Join(".", Bytes.Select(b => b.ToString(CultureInfo.InvariantCulture)));
                if (Bytes != null)
                {
                    string text = Text;
                    if (text != null) return "\"" + text + "\"";
                    return BitConverter.ToString(Bytes).Replace('-', ' ');
                }
                if (IsException || Tag == Ber.Null) return "—";
                return "";
            }
        }

        /// <summary>
        /// Değeri sayıya çevirir. Tamsayı tipleri doğrudan; metin "1.42", "1,42" ya da "1.42 A" gibi olabilir
        /// (cihaz değeri metin döndürüyorsa baştaki sayı alınır). Çevrilemezse false.
        /// </summary>
        public bool TryGetNumber(out double number)
        {
            number = 0;
            if (Integer.HasValue) { number = Integer.Value; return true; }
            if (Unsigned.HasValue) { number = Unsigned.Value; return true; }
            if (Bytes != null)
            {
                string text = Text;
                if (text == null) return false;
                return NumberText.TryParseLeading(text, out number);
            }
            return false;
        }

        internal static SnmpValue Decode(byte[] buffer, BerTlv tlv)
        {
            switch (tlv.Tag)
            {
                case Ber.Integer:
                    return FromInteger(Ber.DecodeInteger(buffer, tlv.Offset, tlv.Length));
                case Ber.OctetString:
                case Ber.Opaque:
                case Ber.IpAddress:
                    {
                        var v = new SnmpValue(tlv.Tag);
                        v.Bytes = new byte[tlv.Length];
                        System.Buffer.BlockCopy(buffer, tlv.Offset, v.Bytes, 0, tlv.Length);
                        return v;
                    }
                case Ber.Null:
                    return Null;
                case Ber.ObjectIdentifier:
                    return FromOid(Ber.DecodeOid(buffer, tlv.Offset, tlv.Length));
                case Ber.Counter32:
                case Ber.Gauge32:
                case Ber.TimeTicks:
                case Ber.Counter64:
                    return FromUnsigned(tlv.Tag, Ber.DecodeUnsigned(buffer, tlv.Offset, tlv.Length));
                case Ber.NoSuchObject:
                case Ber.NoSuchInstance:
                case Ber.EndOfMibView:
                    return FromException(tlv.Tag);
                default:
                    {
                        var v = new SnmpValue(tlv.Tag);
                        v.Bytes = new byte[tlv.Length];
                        System.Buffer.BlockCopy(buffer, tlv.Offset, v.Bytes, 0, tlv.Length);
                        return v;
                    }
            }
        }

        internal byte[] Encode()
        {
            switch (Tag)
            {
                case Ber.Integer: return Ber.Tlv(Tag, Ber.EncodeInteger(Integer.GetValueOrDefault()));
                case Ber.Null:
                case Ber.NoSuchObject:
                case Ber.NoSuchInstance:
                case Ber.EndOfMibView:
                    return new byte[] { Tag, 0x00 };
                case Ber.ObjectIdentifier: return Ber.Tlv(Tag, Ber.EncodeOid(ObjectId));
                case Ber.Counter32:
                case Ber.Gauge32:
                case Ber.TimeTicks:
                case Ber.Counter64:
                    return Ber.Tlv(Tag, Ber.EncodeUnsigned(Unsigned.GetValueOrDefault()));
                default:
                    return Ber.Tlv(Tag, Bytes ?? new byte[0]);
            }
        }
    }

    /// <summary>Cihazların metin olarak döndürdüğü sayıları çözer.</summary>
    internal static class NumberText
    {
        /// <summary>Metnin başındaki sayıyı okur: "230.1", "230,1", " 1.42 A", "-3". Binlik ayırıcı desteklenmez.</summary>
        public static bool TryParseLeading(string text, out double number)
        {
            number = 0;
            if (text == null) return false;
            string s = text.Trim();
            int i = 0;
            var sb = new StringBuilder();
            if (i < s.Length && (s[i] == '-' || s[i] == '+')) sb.Append(s[i++]);
            bool digits = false;
            bool separator = false;
            while (i < s.Length)
            {
                char c = s[i];
                if (char.IsDigit(c)) { sb.Append(c); digits = true; }
                else if ((c == '.' || c == ',') && !separator) { sb.Append('.'); separator = true; }
                else break;
                i++;
            }
            if (!digits) return false;
            return double.TryParse(sb.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out number);
        }
    }
}
