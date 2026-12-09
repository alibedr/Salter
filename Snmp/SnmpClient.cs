using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace Salter.Snmp
{
    /// <summary>Bir cihaza ulaşmak için gereken SNMP ayarları.</summary>
    public sealed class SnmpTarget
    {
        public SnmpTarget()
        {
            Port = 161;
            Community = "";
            Version = SnmpVersion.V2c;
            TimeoutMs = 2000;
            Retries = 1;
        }

        public string Host { get; set; }
        public int Port { get; set; }
        public string Community { get; set; }
        public SnmpVersion Version { get; set; }
        public int TimeoutMs { get; set; }

        /// <summary>İlk denemeden sonraki ek deneme sayısı.</summary>
        public int Retries { get; set; }

        public override string ToString()
        {
            return Host + ":" + Port + " (" + (Version == SnmpVersion.V1 ? "v1" : "v2c") + ")";
        }
    }

    /// <summary>Tek bir SNMP isteğini gönderip yanıtını döndüren taşıyıcı. Testlerde ve simülatörde sahtesi kullanılır.</summary>
    public interface ISnmpClient
    {
        /// <summary>
        /// İsteği gönderir, aynı istek numaralı yanıtı döndürür. Yanıtın hata durumu çağırana bırakılır.
        /// Yanıt gelmezse <see cref="SnmpTimeoutException"/>, bozuk yanıtta <see cref="SnmpDecodeException"/>.
        /// </summary>
        Task<SnmpPdu> SendAsync(SnmpTarget target, SnmpPdu request, CancellationToken cancellationToken);
    }

    /// <summary>UDP üzerinden gerçek SNMP istemcisi. Her istek kendi soketini açar; zaman aşımı ve tekrar ayarlıdır.</summary>
    public sealed class UdpSnmpClient : ISnmpClient
    {
        private static int _nextRequestId = new Random().Next(1, 0x3FFFFFFF);

        public async Task<SnmpPdu> SendAsync(SnmpTarget target, SnmpPdu request, CancellationToken cancellationToken)
        {
            if (target == null) throw new ArgumentNullException("target");
            if (request == null) throw new ArgumentNullException("request");

            IPEndPoint endPoint = await ResolveAsync(target).ConfigureAwait(false);
            request.RequestId = Interlocked.Increment(ref _nextRequestId) & 0x7FFFFFFF;
            byte[] packet = new SnmpMessage(target.Version, target.Community, request).Encode();
            int attempts = Math.Max(1, target.Retries + 1);
            int timeout = Math.Max(100, target.TimeoutMs);

            for (int attempt = 1; attempt <= attempts; attempt++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                SnmpPdu response = await TryOnceAsync(endPoint, packet, request.RequestId, timeout, cancellationToken).ConfigureAwait(false);
                if (response != null) return response;
            }
            throw new SnmpTimeoutException(target.Host, timeout, attempts);
        }

        /// <summary>Bir deneme: yanıt gelirse PDU, süre dolarsa null.</summary>
        private static async Task<SnmpPdu> TryOnceAsync(IPEndPoint endPoint, byte[] packet, int requestId, int timeoutMs, CancellationToken cancellationToken)
        {
            using (var udp = new UdpClient(endPoint.AddressFamily))
            {
                udp.Connect(endPoint);
                await udp.SendAsync(packet, packet.Length).ConfigureAwait(false);
                var clock = Stopwatch.StartNew();
                while (true)
                {
                    int remaining = timeoutMs - (int)clock.ElapsedMilliseconds;
                    if (remaining <= 0) return null;

                    Task<UdpReceiveResult> receive = udp.ReceiveAsync();
                    // Soket kapanınca bekleyen alım hata ile biter: gözlenmemiş görev hatası kalmasın
                    Task observed = receive.ContinueWith(t => { var ignored = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);

                    Task delay = Task.Delay(remaining, cancellationToken);
                    Task finished = await Task.WhenAny(receive, delay).ConfigureAwait(false);
                    if (finished != receive)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        return null;
                    }

                    UdpReceiveResult result;
                    try
                    {
                        result = await receive.ConfigureAwait(false);
                    }
                    catch (SocketException ex)
                    {
                        // Windows, ICMP "port ulaşılamaz" yanıtını ConnectionReset olarak bildirir
                        if (ex.SocketErrorCode == SocketError.ConnectionReset) return null;
                        throw new SnmpException("Ağ hatası: " + ex.Message, ex);
                    }

                    SnmpMessage message;
                    try
                    {
                        message = SnmpMessage.Decode(result.Buffer);
                    }
                    catch (SnmpDecodeException)
                    {
                        // Başka bir paket ya da bozuk yanıt: beklemeye devam (süre dolarsa tekrar denenir)
                        continue;
                    }
                    if (message.Pdu.RequestId != requestId) continue; // eski bir denemenin geç gelen yanıtı
                    return message.Pdu;
                }
            }
        }

        private static async Task<IPEndPoint> ResolveAsync(SnmpTarget target)
        {
            if (string.IsNullOrWhiteSpace(target.Host)) throw new SnmpException("IP adresi boş.");
            IPAddress address;
            if (IPAddress.TryParse(target.Host.Trim(), out address)) return new IPEndPoint(address, target.Port);
            IPAddress[] all;
            try
            {
                all = await Dns.GetHostAddressesAsync(target.Host.Trim()).ConfigureAwait(false);
            }
            catch (SocketException ex)
            {
                throw new SnmpException("Adres çözülemedi: " + target.Host, ex);
            }
            IPAddress v4 = all.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork);
            if (v4 == null) throw new SnmpException("Adres çözülemedi: " + target.Host);
            return new IPEndPoint(v4, target.Port);
        }
    }

    /// <summary>GET / GETNEXT / WALK / SET kolaylıkları. Hata durumlu yanıtlar <see cref="SnmpErrorException"/> olur.</summary>
    public sealed class SnmpSession
    {
        private readonly ISnmpClient _client;
        private readonly SnmpTarget _target;

        public SnmpSession(ISnmpClient client, SnmpTarget target)
        {
            if (client == null) throw new ArgumentNullException("client");
            if (target == null) throw new ArgumentNullException("target");
            _client = client;
            _target = target;
        }

        public SnmpTarget Target { get { return _target; } }

        /// <summary>Ham GET: yanıt PDU'su hata durumuyla birlikte döner (okuyucu v1 hatalarını kendisi işler).</summary>
        public Task<SnmpPdu> GetRawAsync(IList<Oid> oids, CancellationToken cancellationToken)
        {
            return _client.SendAsync(_target, SnmpPdu.Get(oids), cancellationToken);
        }

        public async Task<IList<VarBind>> GetAsync(IList<Oid> oids, CancellationToken cancellationToken)
        {
            SnmpPdu response = await GetRawAsync(oids, cancellationToken).ConfigureAwait(false);
            ThrowIfError(response, oids);
            return response.VarBinds;
        }

        public async Task<VarBind> GetNextAsync(Oid oid, CancellationToken cancellationToken)
        {
            SnmpPdu response = await _client.SendAsync(_target, SnmpPdu.GetNext(oid), cancellationToken).ConfigureAwait(false);
            ThrowIfError(response, new[] { oid });
            if (response.VarBinds.Count == 0) throw new SnmpDecodeException("GETNEXT yanıtında değişken yok");
            return response.VarBinds[0];
        }

        /// <summary>Kökün altındaki tüm değişkenleri GETNEXT ile sırayla okur (en çok <paramref name="maxCount"/>).</summary>
        public async Task<IList<VarBind>> WalkAsync(Oid root, int maxCount, CancellationToken cancellationToken)
        {
            var result = new List<VarBind>();
            Oid current = root;
            while (result.Count < maxCount)
            {
                SnmpPdu response = await _client.SendAsync(_target, SnmpPdu.GetNext(current), cancellationToken).ConfigureAwait(false);
                if (response.ErrorStatus == SnmpError.NoSuchName) break; // v1: alt ağacın sonu
                ThrowIfError(response, new[] { current });
                if (response.VarBinds.Count == 0) break;
                VarBind vb = response.VarBinds[0];
                if (vb.Value.Tag == Ber.EndOfMibView || !vb.Oid.StartsWith(root)) break;
                if (vb.Oid.CompareTo(current) <= 0) throw new SnmpException("Cihaz sırasız OID döndürdü (" + vb.Oid + "); tarama durduruldu.");
                result.Add(vb);
                current = vb.Oid;
            }
            return result;
        }

        public async Task<VarBind> SetAsync(Oid oid, SnmpValue value, CancellationToken cancellationToken)
        {
            SnmpPdu response = await _client.SendAsync(_target, SnmpPdu.Set(oid, value), cancellationToken).ConfigureAwait(false);
            ThrowIfError(response, new[] { oid });
            return response.VarBinds.Count > 0 ? response.VarBinds[0] : new VarBind(oid, value);
        }

        private static void ThrowIfError(SnmpPdu response, IList<Oid> requested)
        {
            if (response.ErrorStatus == SnmpError.NoError) return;
            Oid oid = null;
            if (response.ErrorIndex >= 1 && response.ErrorIndex <= requested.Count) oid = requested[response.ErrorIndex - 1];
            throw new SnmpErrorException(response.ErrorStatus, response.ErrorIndex, oid);
        }
    }
}
