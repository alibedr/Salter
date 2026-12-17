using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Salter.Snmp
{
    public enum SnmpVersion
    {
        V1 = 0,
        V2c = 1
    }

    /// <summary>PDU tipleri (BER bağlam etiketleri).</summary>
    public static class PduType
    {
        public const byte GetRequest = 0xA0;
        public const byte GetNextRequest = 0xA1;
        public const byte Response = 0xA2;
        public const byte SetRequest = 0xA3;
        public const byte GetBulkRequest = 0xA5;
        public const byte InformRequest = 0xA6;
        public const byte TrapV2 = 0xA7;
        public const byte Report = 0xA8;

        public static bool IsPdu(byte tag)
        {
            return tag >= 0xA0 && tag <= 0xA8 && tag != 0xA4;
        }
    }

    /// <summary>SNMP hata durumları (RFC 3416).</summary>
    public static class SnmpError
    {
        public const int NoError = 0;
        public const int TooBig = 1;
        public const int NoSuchName = 2;
        public const int BadValue = 3;
        public const int ReadOnly = 4;
        public const int GenErr = 5;
        public const int NoAccess = 6;
        public const int WrongType = 7;
        public const int WrongLength = 8;
        public const int WrongEncoding = 9;
        public const int WrongValue = 10;
        public const int NoCreation = 11;
        public const int InconsistentValue = 12;
        public const int ResourceUnavailable = 13;
        public const int CommitFailed = 14;
        public const int UndoFailed = 15;
        public const int AuthorizationError = 16;
        public const int NotWritable = 17;
        public const int InconsistentName = 18;

        private static readonly string[] Names =
        {
            "noError", "tooBig", "noSuchName", "badValue", "readOnly", "genErr", "noAccess", "wrongType",
            "wrongLength", "wrongEncoding", "wrongValue", "noCreation", "inconsistentValue", "resourceUnavailable",
            "commitFailed", "undoFailed", "authorizationError", "notWritable", "inconsistentName"
        };

        public static string Name(int status)
        {
            return status >= 0 && status < Names.Length ? Names[status] : "hata " + status;
        }

        /// <summary>Hata yazma yetkisiyle ilgili mi (community salt okunur olabilir).</summary>
        public static bool IsPermission(int status)
        {
            return status == ReadOnly || status == NoAccess || status == AuthorizationError || status == NotWritable;
        }

        /// <summary>Cihaz değeri ya da tipi beğenmedi.</summary>
        public static bool IsBadValue(int status)
        {
            return status == BadValue || status == WrongType || status == WrongLength || status == WrongEncoding
                || status == WrongValue || status == InconsistentValue;
        }
    }

    public sealed class VarBind
    {
        public VarBind(Oid oid, SnmpValue value)
        {
            if (oid == null) throw new ArgumentNullException("oid");
            Oid = oid;
            Value = value ?? SnmpValue.Null;
        }

        public Oid Oid { get; private set; }
        public SnmpValue Value { get; private set; }

        public override string ToString()
        {
            return Oid + " = " + Value.TypeName + ": " + Value.Display;
        }
    }

    public sealed class SnmpPdu
    {
        public SnmpPdu(byte type, IEnumerable<VarBind> varBinds)
        {
            Type = type;
            VarBinds = varBinds == null ? new List<VarBind>() : varBinds.ToList();
        }

        public byte Type { get; private set; }
        public int RequestId { get; set; }
        public int ErrorStatus { get; set; }
        public int ErrorIndex { get; set; }
        public List<VarBind> VarBinds { get; private set; }

        public static SnmpPdu Get(IEnumerable<Oid> oids)
        {
            return new SnmpPdu(PduType.GetRequest, oids.Select(o => new VarBind(o, SnmpValue.Null)));
        }

        public static SnmpPdu GetNext(Oid oid)
        {
            return new SnmpPdu(PduType.GetNextRequest, new[] { new VarBind(oid, SnmpValue.Null) });
        }

        public static SnmpPdu Set(Oid oid, SnmpValue value)
        {
            return new SnmpPdu(PduType.SetRequest, new[] { new VarBind(oid, value) });
        }
    }

    /// <summary>SNMP v1/v2c mesajı: sürüm, community ve PDU.</summary>
    public sealed class SnmpMessage
    {
        public SnmpMessage(SnmpVersion version, string community, SnmpPdu pdu)
        {
            if (pdu == null) throw new ArgumentNullException("pdu");
            Version = version;
            Community = community ?? "";
            Pdu = pdu;
        }

        public SnmpVersion Version { get; private set; }
        public string Community { get; private set; }
        public SnmpPdu Pdu { get; private set; }

        public byte[] Encode()
        {
            var varBinds = Pdu.VarBinds.Select(vb => Ber.Constructed(Ber.Sequence,
                Ber.Tlv(Ber.ObjectIdentifier, Ber.EncodeOid(vb.Oid)),
                vb.Value.Encode())).ToArray();

            byte[] pdu = Ber.Constructed(Pdu.Type,
                Ber.Tlv(Ber.Integer, Ber.EncodeInteger(Pdu.RequestId)),
                Ber.Tlv(Ber.Integer, Ber.EncodeInteger(Pdu.ErrorStatus)),
                Ber.Tlv(Ber.Integer, Ber.EncodeInteger(Pdu.ErrorIndex)),
                Ber.Constructed(Ber.Sequence, varBinds));

            return Ber.Constructed(Ber.Sequence,
                Ber.Tlv(Ber.Integer, Ber.EncodeInteger((int)Version)),
                Ber.Tlv(Ber.OctetString, Encoding.UTF8.GetBytes(Community)),
                pdu);
        }

        /// <summary>Gelen paketi çözer. Bozuk ya da eksik pakette <see cref="SnmpDecodeException"/>.</summary>
        public static SnmpMessage Decode(byte[] data)
        {
            return Decode(data, 0, data == null ? 0 : data.Length);
        }

        public static SnmpMessage Decode(byte[] data, int offset, int length)
        {
            if (data == null || length == 0) throw new SnmpDecodeException("Boş yanıt");
            var reader = new BerReader(data, offset, length);
            var message = reader.Enter(reader.Expect(Ber.Sequence, "SNMP mesajı"));

            var versionTlv = message.Expect(Ber.Integer, "sürüm");
            long version = Ber.DecodeInteger(data, versionTlv.Offset, versionTlv.Length);
            if (version != 0 && version != 1) throw new SnmpDecodeException("Desteklenmeyen SNMP sürümü: " + version);

            var communityTlv = message.Expect(Ber.OctetString, "community");
            string community = Encoding.UTF8.GetString(data, communityTlv.Offset, communityTlv.Length);

            var pduTlv = message.Read();
            if (!PduType.IsPdu(pduTlv.Tag)) throw new SnmpDecodeException("PDU bekleniyordu, gelen etiket 0x" + pduTlv.Tag.ToString("X2"));
            var pduReader = message.Enter(pduTlv);

            int requestId = ReadInt(pduReader, data, "istek numarası");
            int errorStatus = ReadInt(pduReader, data, "hata durumu");
            int errorIndex = ReadInt(pduReader, data, "hata sırası");

            var list = pduReader.Enter(pduReader.Expect(Ber.Sequence, "değişken listesi"));
            var varBinds = new List<VarBind>();
            while (list.HasMore)
            {
                var vb = list.Enter(list.Expect(Ber.Sequence, "değişken"));
                var oidTlv = vb.Expect(Ber.ObjectIdentifier, "OID");
                Oid oid = Ber.DecodeOid(data, oidTlv.Offset, oidTlv.Length);
                SnmpValue value = SnmpValue.Decode(data, vb.Read());
                varBinds.Add(new VarBind(oid, value));
            }

            var pdu = new SnmpPdu(pduTlv.Tag, varBinds);
            pdu.RequestId = requestId;
            pdu.ErrorStatus = errorStatus;
            pdu.ErrorIndex = errorIndex;
            return new SnmpMessage((SnmpVersion)version, community, pdu);
        }

        private static int ReadInt(BerReader reader, byte[] data, string what)
        {
            var tlv = reader.Expect(Ber.Integer, what);
            long value = Ber.DecodeInteger(data, tlv.Offset, tlv.Length);
            if (value < int.MinValue || value > int.MaxValue) throw new SnmpDecodeException(what + " aralık dışı: " + value);
            return (int)value;
        }
    }

    /// <summary>SNMP işlemlerinde beklenen hatalar; Message kullanıcıya gösterilebilir Türkçe metindir.</summary>
    public class SnmpException : Exception
    {
        public SnmpException(string message) : base(message) { }
        public SnmpException(string message, Exception inner) : base(message, inner) { }
    }

    public sealed class SnmpTimeoutException : SnmpException
    {
        public SnmpTimeoutException(string host, int timeoutMs, int attempts)
            : base("Cihaz yanıt vermedi (" + host + ", " + attempts + " deneme × " + timeoutMs + " ms). "
                + "IP adresini, community adını ve SNMP sürümünü kontrol edin.")
        {
        }
    }

    public sealed class SnmpDecodeException : SnmpException
    {
        public SnmpDecodeException(string detail) : base("Cihazdan bozuk ya da eksik yanıt geldi: " + detail) { }
    }

    /// <summary>Cihaz yanıtında hata durumu (error-status) sıfırdan farklı.</summary>
    public sealed class SnmpErrorException : SnmpException
    {
        public SnmpErrorException(int status, int index, Oid oid)
            : base(Describe(status, oid))
        {
            Status = status;
            Index = index;
            Oid = oid;
        }

        public int Status { get; private set; }
        public int Index { get; private set; }
        public Oid Oid { get; private set; }

        private static string Describe(int status, Oid oid)
        {
            string where = oid == null ? "" : " (" + oid + ")";
            if (SnmpError.IsPermission(status))
                return "Cihaz yazma iznini reddetti" + where + ". Community adının yazma yetkisi olduğundan emin olun.";
            if (SnmpError.IsBadValue(status))
                return "Cihaz bu değeri kabul etmedi" + where + ": " + SnmpError.Name(status) + ".";
            if (status == SnmpError.NoSuchName)
                return "Cihazda bu OID yok" + where + ".";
            return "Cihaz hata döndürdü: " + SnmpError.Name(status) + where + ".";
        }
    }
}
