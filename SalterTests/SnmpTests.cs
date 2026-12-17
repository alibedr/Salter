using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Salter.Snmp;

namespace SalterTests
{
    /// <summary>BER kodlama, SNMP mesajı ve UDP istemcisi.</summary>
    public class SnmpTests
    {
        [Test]
        public void Ber_TamsayiEnKisaBicimde()
        {
            Check.SameBytes(new byte[] { 0x00 }, Ber.EncodeInteger(0), "0");
            Check.SameBytes(new byte[] { 0x7F }, Ber.EncodeInteger(127), "127");
            Check.SameBytes(new byte[] { 0x00, 0x80 }, Ber.EncodeInteger(128), "128");
            Check.SameBytes(new byte[] { 0x01, 0x00 }, Ber.EncodeInteger(256), "256");
            Check.SameBytes(new byte[] { 0xFF }, Ber.EncodeInteger(-1), "-1");
            Check.SameBytes(new byte[] { 0x80 }, Ber.EncodeInteger(-128), "-128");
            Check.SameBytes(new byte[] { 0xFF, 0x7F }, Ber.EncodeInteger(-129), "-129");
            foreach (long v in new long[] { 0, 1, -1, 2, 1000, -1000, int.MaxValue, int.MinValue, long.MaxValue, long.MinValue })
            {
                byte[] b = Ber.EncodeInteger(v);
                Check.Equal(v, Ber.DecodeInteger(b, 0, b.Length), "gidiş-dönüş " + v);
            }
        }

        [Test]
        public void Ber_IsaretsizTamsayi()
        {
            Check.SameBytes(new byte[] { 0x00, 0xFF, 0xFF, 0xFF, 0xFF }, Ber.EncodeUnsigned(uint.MaxValue), "uint.Max");
            byte[] b = Ber.EncodeUnsigned(uint.MaxValue);
            Check.Equal((ulong)uint.MaxValue, Ber.DecodeUnsigned(b, 0, b.Length), "çözme");
        }

        [Test]
        public void Ber_OidKodlama()
        {
            Check.SameBytes(new byte[] { 0x2B, 0x06, 0x01, 0x02, 0x01, 0x01, 0x01, 0x00 }, Ber.EncodeOid(Oid.Parse("1.3.6.1.2.1.1.1.0")), "sysDescr");
            // 21317 (ATEN kurumsal numarası) üç bayta yayılır
            Check.SameBytes(new byte[] { 0x2B, 0x06, 0x01, 0x04, 0x01, 0x81, 0xA6, 0x45 }, Ber.EncodeOid(Oid.Parse("1.3.6.1.4.1.21317")), "21317");
            var oid = Oid.Parse("1.3.6.1.4.1.21317.1.3.2.2.2.2.10.1.2.16");
            byte[] bytes = Ber.EncodeOid(oid);
            Check.Equal(oid, Ber.DecodeOid(bytes, 0, bytes.Length), "gidiş-dönüş");
        }

        [Test]
        public void Ber_UzunUzunlukAlani()
        {
            Check.SameBytes(new byte[] { 0x04, 0x81, 0xC8 }, Ber.Tlv(0x04, new byte[200]).Take(3).ToArray(), "200 bayt");
            Check.SameBytes(new byte[] { 0x04, 0x82, 0x01, 0x2C }, Ber.Tlv(0x04, new byte[300]).Take(4).ToArray(), "300 bayt");
        }

        [Test]
        public void Mesaj_GetIstegiBilinenBaytlar()
        {
            var pdu = SnmpPdu.Get(new[] { Oid.Parse("1.3.6.1.2.1.1.1.0") });
            pdu.RequestId = 1;
            byte[] expected =
            {
                0x30, 0x26, 0x02, 0x01, 0x01, 0x04, 0x06, 0x70, 0x75, 0x62, 0x6C, 0x69, 0x63, 0xA0, 0x19, 0x02, 0x01, 0x01,
                0x02, 0x01, 0x00, 0x02, 0x01, 0x00, 0x30, 0x0E, 0x30, 0x0C, 0x06, 0x08, 0x2B, 0x06, 0x01, 0x02, 0x01, 0x01,
                0x01, 0x00, 0x05, 0x00
            };
            Check.SameBytes(expected, new SnmpMessage(SnmpVersion.V2c, "public", pdu).Encode(), "GET paketi");
        }

        [Test]
        public void Mesaj_YanitGidisDonus()
        {
            var vbs = new[]
            {
                new VarBind(Oid.Parse("1.3.6.1.4.1.21317.1.3.2.2.2.1.2.0"), SnmpValue.FromString("PDU-RACK-A01")),
                new VarBind(Oid.Parse("1.3.6.1.4.1.21317.1.3.2.2.2.2.2.0"), SnmpValue.FromInteger(2)),
                new VarBind(Oid.Parse("1.3.6.1.4.1.21317.1.3.2.2.2.2.10.0"), SnmpValue.FromException(Ber.NoSuchInstance)),
                new VarBind(Oid.Parse("1.3.6.1.2.1.1.3.0"), SnmpValue.FromUnsigned(Ber.TimeTicks, 123456)),
                new VarBind(Oid.Parse("1.3.6.1.2.1.2.2.1.10.1"), SnmpValue.FromUnsigned(Ber.Counter32, 4000000000))
            };
            var pdu = new SnmpPdu(PduType.Response, vbs) { RequestId = 77 };
            byte[] packet = new SnmpMessage(SnmpVersion.V2c, "administrator", pdu).Encode();
            SnmpMessage decoded = SnmpMessage.Decode(packet);
            Check.Equal(SnmpVersion.V2c, decoded.Version, "sürüm");
            Check.Equal("administrator", decoded.Community, "community");
            Check.Equal(77, decoded.Pdu.RequestId, "istek no");
            Check.Equal(5, decoded.Pdu.VarBinds.Count, "değişken sayısı");
            Check.Equal("PDU-RACK-A01", decoded.Pdu.VarBinds[0].Value.Text, "metin");
            Check.Equal(2L, decoded.Pdu.VarBinds[1].Value.Integer.Value, "tamsayı");
            Check.True(decoded.Pdu.VarBinds[2].Value.IsException, "noSuchInstance istisna olmalı");
            Check.Equal("noSuchInstance", decoded.Pdu.VarBinds[2].Value.TypeName, "tip adı");
            Check.Equal(123456UL, decoded.Pdu.VarBinds[3].Value.Unsigned.Value, "TimeTicks");
            Check.Equal(4000000000UL, decoded.Pdu.VarBinds[4].Value.Unsigned.Value, "Counter32 (üst bit 1)");
        }

        [Test]
        public void Mesaj_BozukPaketHataVerir()
        {
            var pdu = SnmpPdu.Get(new[] { Oid.Parse("1.3.6.1.2.1.1.1.0") });
            byte[] good = new SnmpMessage(SnmpVersion.V2c, "public", pdu).Encode();
            for (int cut = 1; cut < good.Length; cut++)
            {
                byte[] truncated = good.Take(cut).ToArray();
                Check.Throws<SnmpDecodeException>(() => SnmpMessage.Decode(truncated), "kesik paket (" + cut + " bayt)");
            }
            Check.Throws<SnmpDecodeException>(() => SnmpMessage.Decode(new byte[] { 0x30, 0x84, 0xFF, 0xFF, 0xFF, 0xFF }), "aşırı uzunluk");
            Check.Throws<SnmpDecodeException>(() => SnmpMessage.Decode(new byte[] { 0x04, 0x01, 0x00 }), "SEQUENCE değil");
            Check.Throws<SnmpDecodeException>(() => SnmpMessage.Decode(new byte[0]), "boş");
        }

        [Test]
        public void Deger_MetinSayiyaCevrilir()
        {
            double n;
            Check.True(SnmpValue.FromString("1.42").TryGetNumber(out n) && Math.Abs(n - 1.42) < 1e-9, "1.42");
            Check.True(SnmpValue.FromString("1,42").TryGetNumber(out n) && Math.Abs(n - 1.42) < 1e-9, "1,42");
            Check.True(SnmpValue.FromString(" 230.1 V").TryGetNumber(out n) && Math.Abs(n - 230.1) < 1e-9, "230.1 V");
            Check.True(SnmpValue.FromString("-3").TryGetNumber(out n) && n == -3, "-3");
            Check.True(!SnmpValue.FromString("yok").TryGetNumber(out n), "metin sayı değil");
            Check.True(SnmpValue.FromInteger(142).TryGetNumber(out n) && n == 142, "Integer32");
            Check.True(SnmpValue.FromUnsigned(Ber.Gauge32, 7).TryGetNumber(out n) && n == 7, "Gauge32");
            Check.True(!SnmpValue.FromException(Ber.NoSuchInstance).TryGetNumber(out n), "istisna sayı değil");
        }

        [Test]
        public void Oid_CozumlemeVeSira()
        {
            Check.Equal(Oid.Parse("1.3.6.1"), Oid.Parse(".1.3.6.1"), "baştaki nokta");
            Oid oid;
            string error;
            Check.True(!Oid.TryParse("1.3.6.1.4.1.21317.1.3.2.2.2.2.1.1.5<n>", out oid, out error), "yer tutucu kalmış OID geçersiz");
            Check.True(!Oid.TryParse("1..3", out oid, out error), "boş parça");
            Check.True(!Oid.TryParse("", out oid, out error), "boş");
            Check.True(Oid.Parse("1.3.6.1.2").CompareTo(Oid.Parse("1.3.6.1.10")) < 0, "sayısal sıra (2 < 10)");
            Check.True(Oid.Parse("1.3.6").CompareTo(Oid.Parse("1.3.6.0")) < 0, "kısa önce");
            Check.True(Oid.Parse("1.3.6.1.4").StartsWith(Oid.Parse("1.3.6")), "alt ağaç");
            Check.True(!Oid.Parse("1.3.60").StartsWith(Oid.Parse("1.3.6")), "metin öneki alt ağaç değil");
        }

        [Test]
        public async Task Udp_GetYanitiAlinir()
        {
            using (var agent = new UdpAgent())
            {
                agent.Respond = req => new SnmpPdu(PduType.Response, new[] { new VarBind(req.VarBinds[0].Oid, SnmpValue.FromInteger(2)) }) { RequestId = req.RequestId };
                var target = new SnmpTarget { Host = "127.0.0.1", Port = agent.Port, Community = "administrator", TimeoutMs = 1000, Retries = 0 };
                SnmpPdu response = await new UdpSnmpClient().SendAsync(target, SnmpPdu.Get(new[] { Oid.Parse("1.3.6.1.4.1.21317.1.3.2.2.2.2.2.0") }), CancellationToken.None);
                Check.Equal(2L, response.VarBinds[0].Value.Integer.Value, "durum kodu");
                Check.Equal("administrator", agent.LastCommunity, "community gönderildi");
            }
        }

        [Test]
        public async Task Udp_YanitYoksaZamanAsimiVeTekrar()
        {
            using (var agent = new UdpAgent())
            {
                agent.Respond = req => null; // sessiz
                var target = new SnmpTarget { Host = "127.0.0.1", Port = agent.Port, TimeoutMs = 200, Retries = 1 };
                var started = DateTime.UtcNow;
                await Check.ThrowsAsync<SnmpTimeoutException>(
                    () => new UdpSnmpClient().SendAsync(target, SnmpPdu.Get(new[] { Oid.Parse("1.3.6.1.2.1.1.1.0") }), CancellationToken.None),
                    "yanıtsız cihaz");
                await Check.Eventually(() => agent.Received == 2, 1000, "iki deneme (1 tekrar) gönderilmeli");
                Check.True((DateTime.UtcNow - started).TotalMilliseconds >= 380, "iki zaman aşımı beklenmeli");
            }
        }

        [Test]
        public async Task Udp_YanlisIstekNumarasiYoksayilir()
        {
            using (var agent = new UdpAgent())
            {
                agent.Respond = req => new SnmpPdu(PduType.Response, new[] { new VarBind(req.VarBinds[0].Oid, SnmpValue.FromInteger(1)) }) { RequestId = req.RequestId };
                agent.SendStaleFirst = true;
                var target = new SnmpTarget { Host = "127.0.0.1", Port = agent.Port, TimeoutMs = 1000, Retries = 0 };
                SnmpPdu response = await new UdpSnmpClient().SendAsync(target, SnmpPdu.Get(new[] { Oid.Parse("1.3.6.1.2.1.1.1.0") }), CancellationToken.None);
                Check.Equal(1L, response.VarBinds[0].Value.Integer.Value, "doğru istek numaralı yanıt alınmalı");
            }
        }
    }

    /// <summary>Yerel UDP ajanı: gerçek soketle istemciyi dener.</summary>
    internal sealed class UdpAgent : IDisposable
    {
        private readonly UdpClient _udp;
        private readonly CancellationTokenSource _cts = new CancellationTokenSource();
        private int _received;

        public UdpAgent()
        {
            _udp = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
            Port = ((IPEndPoint)_udp.Client.LocalEndPoint).Port;
            Task.Run(() => LoopAsync());
        }

        public int Port { get; private set; }
        public Func<SnmpPdu, SnmpPdu> Respond { get; set; }
        public bool SendStaleFirst { get; set; }
        public string LastCommunity { get; private set; }
        public int Received { get { return Volatile.Read(ref _received); } }

        private async Task LoopAsync()
        {
            while (!_cts.IsCancellationRequested)
            {
                UdpReceiveResult result;
                try { result = await _udp.ReceiveAsync(); }
                catch (ObjectDisposedException) { return; }
                catch (SocketException) { continue; }
                Interlocked.Increment(ref _received);
                SnmpMessage request = SnmpMessage.Decode(result.Buffer);
                LastCommunity = request.Community;
                var handler = Respond;
                SnmpPdu response = handler == null ? null : handler(request.Pdu);
                if (response == null) continue;
                if (SendStaleFirst)
                {
                    var stale = new SnmpPdu(PduType.Response, new[] { new VarBind(Oid.Parse("1.3.6.1.2.1.1.1.0"), SnmpValue.FromInteger(99)) })
                    {
                        RequestId = response.RequestId + 1
                    };
                    byte[] stalePacket = new SnmpMessage(request.Version, request.Community, stale).Encode();
                    await _udp.SendAsync(stalePacket, stalePacket.Length, result.RemoteEndPoint);
                }
                byte[] packet = new SnmpMessage(request.Version, request.Community, response).Encode();
                await _udp.SendAsync(packet, packet.Length, result.RemoteEndPoint);
            }
        }

        public void Dispose()
        {
            _cts.Cancel();
            _udp.Close();
        }
    }
}
