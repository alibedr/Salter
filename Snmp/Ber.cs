using System;
using System.Collections.Generic;

namespace Salter.Snmp
{
    /// <summary>
    /// BER (ASN.1 Basic Encoding Rules) kodlama yardımcıları. Yalnız SNMP v1/v2c mesajları için gereken alt küme:
    /// INTEGER, OCTET STRING, NULL, OBJECT IDENTIFIER, SEQUENCE ve SNMP uygulama tipleri.
    /// Dış SNMP kütüphanesi kullanılmaz (karar D2): kapalı ağda derlenebilsin, bağımlılık olmasın.
    /// </summary>
    internal static class Ber
    {
        public const byte Integer = 0x02;
        public const byte OctetString = 0x04;
        public const byte Null = 0x05;
        public const byte ObjectIdentifier = 0x06;
        public const byte Sequence = 0x30;

        public const byte IpAddress = 0x40;
        public const byte Counter32 = 0x41;
        public const byte Gauge32 = 0x42;
        public const byte TimeTicks = 0x43;
        public const byte Opaque = 0x44;
        public const byte Counter64 = 0x46;

        public const byte NoSuchObject = 0x80;
        public const byte NoSuchInstance = 0x81;
        public const byte EndOfMibView = 0x82;

        /// <summary>Etiket + uzunluk + içerik.</summary>
        public static byte[] Tlv(byte tag, byte[] content)
        {
            var result = new List<byte>(content.Length + 6);
            result.Add(tag);
            WriteLength(result, content.Length);
            result.AddRange(content);
            return result.ToArray();
        }

        /// <summary>Birden çok TLV'yi bir SEQUENCE (ya da PDU etiketi) içine koyar.</summary>
        public static byte[] Constructed(byte tag, params byte[][] parts)
        {
            int total = 0;
            foreach (var p in parts) total += p.Length;
            var content = new byte[total];
            int pos = 0;
            foreach (var p in parts)
            {
                Buffer.BlockCopy(p, 0, content, pos, p.Length);
                pos += p.Length;
            }
            return Tlv(tag, content);
        }

        public static void WriteLength(List<byte> buffer, int length)
        {
            if (length < 0) throw new ArgumentOutOfRangeException("length");
            if (length < 0x80)
            {
                buffer.Add((byte)length);
                return;
            }
            var bytes = new List<byte>();
            int value = length;
            while (value > 0)
            {
                bytes.Insert(0, (byte)(value & 0xFF));
                value >>= 8;
            }
            buffer.Add((byte)(0x80 | bytes.Count));
            buffer.AddRange(bytes);
        }

        /// <summary>İşaretli tamsayı: en kısa ikiye tümleyen gösterim.</summary>
        public static byte[] EncodeInteger(long value)
        {
            var bytes = new byte[8];
            for (int i = 7; i >= 0; i--)
            {
                bytes[i] = (byte)(value & 0xFF);
                value >>= 8;
            }
            int start = 0;
            while (start < 7)
            {
                bool redundantZero = bytes[start] == 0x00 && (bytes[start + 1] & 0x80) == 0;
                bool redundantFf = bytes[start] == 0xFF && (bytes[start + 1] & 0x80) != 0;
                if (!redundantZero && !redundantFf) break;
                start++;
            }
            var result = new byte[8 - start];
            Buffer.BlockCopy(bytes, start, result, 0, result.Length);
            return result;
        }

        /// <summary>İşaretsiz tamsayı (Counter32, Gauge32, TimeTicks, Counter64): üst bit 1 ise başa 0 eklenir.</summary>
        public static byte[] EncodeUnsigned(ulong value)
        {
            var bytes = new List<byte>();
            do
            {
                bytes.Insert(0, (byte)(value & 0xFF));
                value >>= 8;
            } while (value > 0);
            if ((bytes[0] & 0x80) != 0) bytes.Insert(0, 0x00);
            return bytes.ToArray();
        }

        public static byte[] EncodeOid(Oid oid)
        {
            var arcs = oid.Arcs;
            if (arcs.Length < 2) throw new ArgumentException("OID en az iki parçalı olmalı: " + oid);
            if (arcs[0] > 2) throw new ArgumentException("OID ilk parçası 0, 1 ya da 2 olmalı: " + oid);
            if (arcs[0] < 2 && arcs[1] > 39) throw new ArgumentException("OID ikinci parçası geçersiz: " + oid);
            var result = new List<byte>();
            WriteBase128(result, (ulong)arcs[0] * 40 + arcs[1]);
            for (int i = 2; i < arcs.Length; i++) WriteBase128(result, arcs[i]);
            return result.ToArray();
        }

        private static void WriteBase128(List<byte> buffer, ulong value)
        {
            var groups = new List<byte>();
            groups.Add((byte)(value & 0x7F));
            value >>= 7;
            while (value > 0)
            {
                groups.Insert(0, (byte)(0x80 | (value & 0x7F)));
                value >>= 7;
            }
            buffer.AddRange(groups);
        }

        public static long DecodeInteger(byte[] buffer, int offset, int length)
        {
            if (length < 1 || length > 8) throw new SnmpDecodeException("Geçersiz tamsayı uzunluğu: " + length);
            long value = (buffer[offset] & 0x80) != 0 ? -1L : 0L;
            for (int i = 0; i < length; i++) value = (value << 8) | buffer[offset + i];
            return value;
        }

        public static ulong DecodeUnsigned(byte[] buffer, int offset, int length)
        {
            if (length < 1) throw new SnmpDecodeException("Geçersiz tamsayı uzunluğu: 0");
            int start = offset;
            int end = offset + length;
            while (start < end - 1 && buffer[start] == 0x00) start++;
            if (end - start > 8) throw new SnmpDecodeException("Tamsayı 64 biti aşıyor");
            ulong value = 0;
            for (int i = start; i < end; i++) value = (value << 8) | buffer[i];
            return value;
        }

        public static Oid DecodeOid(byte[] buffer, int offset, int length)
        {
            if (length < 1) throw new SnmpDecodeException("Boş OID");
            var subIds = new List<ulong>();
            ulong current = 0;
            int bits = 0;
            for (int i = offset; i < offset + length; i++)
            {
                byte b = buffer[i];
                current = (current << 7) | (uint)(b & 0x7F);
                bits += 7;
                if (bits > 63) throw new SnmpDecodeException("OID parçası çok büyük");
                if ((b & 0x80) == 0)
                {
                    subIds.Add(current);
                    current = 0;
                    bits = 0;
                }
            }
            if (bits != 0) throw new SnmpDecodeException("OID yarım kaldı");

            var arcs = new List<uint>(subIds.Count + 1);
            ulong first = subIds[0];
            if (first < 40) { arcs.Add(0); arcs.Add((uint)first); }
            else if (first < 80) { arcs.Add(1); arcs.Add((uint)(first - 40)); }
            else { arcs.Add(2); arcs.Add(checked((uint)(first - 80))); }
            for (int i = 1; i < subIds.Count; i++)
            {
                if (subIds[i] > uint.MaxValue) throw new SnmpDecodeException("OID parçası 32 biti aşıyor");
                arcs.Add((uint)subIds[i]);
            }
            return new Oid(arcs.ToArray());
        }
    }

    /// <summary>Okunan bir TLV'nin konumu.</summary>
    internal struct BerTlv
    {
        public byte Tag;
        public int Offset;
        public int Length;
    }

    /// <summary>Sınır denetimli BER okuyucu: bozuk ya da eksik paket <see cref="SnmpDecodeException"/> fırlatır.</summary>
    internal sealed class BerReader
    {
        private readonly byte[] _buffer;
        private readonly int _end;
        private int _position;

        public BerReader(byte[] buffer, int offset, int length)
        {
            if (buffer == null) throw new ArgumentNullException("buffer");
            if (offset < 0 || length < 0 || offset + length > buffer.Length) throw new SnmpDecodeException("Geçersiz arabellek aralığı");
            _buffer = buffer;
            _position = offset;
            _end = offset + length;
        }

        public byte[] Buffer { get { return _buffer; } }

        public bool HasMore { get { return _position < _end; } }

        public BerTlv Read()
        {
            if (_end - _position < 2) throw new SnmpDecodeException("Yanıt beklenenden kısa");
            var tlv = new BerTlv();
            tlv.Tag = _buffer[_position++];
            int length = ReadLength();
            if (length > _end - _position) throw new SnmpDecodeException("Yanıt eksik (uzunluk paketi aşıyor)");
            tlv.Offset = _position;
            tlv.Length = length;
            _position += length;
            return tlv;
        }

        public BerTlv Expect(byte tag, string what)
        {
            var tlv = Read();
            if (tlv.Tag != tag)
                throw new SnmpDecodeException(what + " bekleniyordu, gelen etiket 0x" + tlv.Tag.ToString("X2"));
            return tlv;
        }

        public BerReader Enter(BerTlv tlv)
        {
            return new BerReader(_buffer, tlv.Offset, tlv.Length);
        }

        private int ReadLength()
        {
            if (_position >= _end) throw new SnmpDecodeException("Uzunluk alanı eksik");
            byte first = _buffer[_position++];
            if (first < 0x80) return first;
            int count = first & 0x7F;
            if (count == 0) throw new SnmpDecodeException("Belirsiz uzunluk desteklenmiyor");
            if (count > 4) throw new SnmpDecodeException("Uzunluk alanı çok büyük");
            if (_end - _position < count) throw new SnmpDecodeException("Uzunluk alanı eksik");
            long length = 0;
            for (int i = 0; i < count; i++) length = (length << 8) | _buffer[_position++];
            if (length > int.MaxValue) throw new SnmpDecodeException("Uzunluk çok büyük");
            return (int)length;
        }
    }
}
