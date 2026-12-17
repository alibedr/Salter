using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Salter.Models;
using Salter.Snmp;

namespace Salter.Services
{
    /// <summary>
    /// PDU'nun tüm değerlerini okur. OID'ler gruplar halinde (ChunkSize) tek GET ile istenir.
    /// Hata yalıtımı: okunamayan bir değer yalnız kendi alanını boş bırakır; diğer çıkışlar etkilenmez.
    /// v1'de cihaz tek bir eksik OID için tüm isteği noSuchName ile reddeder: o OID çıkarılıp istek yenilenir.
    /// Tüm gruplar yanıtsız kalırsa cihaza ulaşılamıyor demektir: <see cref="SnmpTimeoutException"/> fırlatılır.
    /// </summary>
    public sealed class PduReader
    {
        private readonly ISnmpClient _client;
        private readonly OidMap _map;
        private readonly int _outletCount;
        private readonly int _chunkSize;
        private int _requestCount;

        public PduReader(ISnmpClient client, OidMap map, int outletCount, int chunkSize)
        {
            if (client == null) throw new ArgumentNullException("client");
            if (map == null) throw new ArgumentNullException("map");
            _client = client;
            _map = map;
            _outletCount = outletCount;
            _chunkSize = Math.Max(1, chunkSize);
        }

        /// <summary>Gönderilen GET isteği sayısı (testler için).</summary>
        internal int RequestCount { get { return _requestCount; } }

        public async Task<PduSnapshot> ReadAllAsync(SnmpTarget target, CancellationToken cancellationToken)
        {
            var clock = Stopwatch.StartNew();
            var snapshot = new PduSnapshot(_outletCount);
            var slots = new List<Slot>();
            Add(slots, Text(OidField.PduName, 0, v => snapshot.Name = v));
            Add(slots, Number(OidField.TotalCurrent, 0, v => snapshot.TotalCurrent = v));
            Add(slots, Number(OidField.TotalVoltage, 0, v => snapshot.TotalVoltage = v));
            Add(slots, Number(OidField.TotalPower, 0, v => snapshot.TotalPower = v));
            Add(slots, Number(OidField.TotalEnergy, 0, v => snapshot.TotalEnergy = v));
            foreach (OutletReading outlet in snapshot.Outlets) AddOutletSlots(outlet, slots);

            List<Slot> missing = await FillAsync(target, slots, cancellationToken).ConfigureAwait(false);
            // Arızalı, yetkisiz ya da kullanılamayan çıkışın değer döndürmemesi doğaldır: uyarı sayısına katılmaz
            snapshot.MissingValues = missing.Count(m => m.Outlet == 0 || !IsDataless(snapshot.Outlets[m.Outlet - 1].Status));
            snapshot.LatencyMs = (int)clock.ElapsedMilliseconds;
            snapshot.Time = DateTime.Now;
            return snapshot;
        }

        /// <summary>Tek çıkışı okur (detay paneli açıkken sık okuma için).</summary>
        public async Task<OutletReading> ReadOutletAsync(SnmpTarget target, int number, CancellationToken cancellationToken)
        {
            if (number < 1 || number > _outletCount) throw new ArgumentOutOfRangeException("number");
            var outlet = new OutletReading(number);
            var slots = new List<Slot>();
            AddOutletSlots(outlet, slots);
            await FillAsync(target, slots, cancellationToken).ConfigureAwait(false);
            return outlet;
        }

        private static bool IsDataless(OutletStatus status)
        {
            return status == OutletStatus.Fault || status == OutletStatus.NoAuth || status == OutletStatus.NotAvailable;
        }

        private void AddOutletSlots(OutletReading outlet, List<Slot> slots)
        {
            int n = outlet.Number;
            Add(slots, Text(OidField.OutletName, n, v => outlet.Name = v));
            Add(slots, Status(n, v => outlet.StatusCode = v));
            Add(slots, Number(OidField.OutletCurrent, n, v => outlet.Current = v));
            Add(slots, Number(OidField.OutletVoltage, n, v => outlet.Voltage = v));
            Add(slots, Number(OidField.OutletPower, n, v => outlet.Power = v));
            Add(slots, Number(OidField.OutletPowerFactor, n, v => outlet.PowerFactor = v));
            Add(slots, Number(OidField.OutletEnergy, n, v => outlet.Energy = v));
        }

        /// <summary>Şablonu boş (okunmayan) alanın yuvası null gelir, listeye eklenmez.</summary>
        private static void Add(List<Slot> slots, Slot slot)
        {
            if (slot != null) slots.Add(slot);
        }

        /// <summary>Tüm yuvaları gruplar halinde okur; okunamayan yuvaları döndürür.</summary>
        private async Task<List<Slot>> FillAsync(SnmpTarget target, List<Slot> slots, CancellationToken cancellationToken)
        {
            var missing = new List<Slot>();
            int succeeded = 0;
            SnmpException firstFailure = null;
            for (int start = 0; start < slots.Count; start += _chunkSize)
            {
                var chunk = slots.Skip(start).Take(_chunkSize).ToList();
                try
                {
                    missing.AddRange(await ReadChunkAsync(target, chunk, cancellationToken).ConfigureAwait(false));
                    succeeded++;
                }
                catch (SnmpTimeoutException)
                {
                    // İlk grup yanıtsızsa cihaz kapalı / ulaşılamaz: diğer grupları da bekleyip süreyi uzatma
                    if (succeeded == 0) throw;
                    missing.AddRange(chunk);
                }
                catch (SnmpDecodeException ex)
                {
                    if (firstFailure == null) firstFailure = ex;
                    missing.AddRange(chunk);
                    Log.Warn("Bozuk yanıt (" + target + "): " + ex.Message);
                }
            }
            if (succeeded == 0 && firstFailure != null) throw firstFailure;
            return missing;
        }

        private async Task<List<Slot>> ReadChunkAsync(SnmpTarget target, List<Slot> chunk, CancellationToken cancellationToken)
        {
            var pending = new List<Slot>(chunk);
            var missing = new List<Slot>();
            while (pending.Count > 0)
            {
                SnmpPdu response = await _client.SendAsync(target, SnmpPdu.Get(pending.Select(s => s.Oid)), cancellationToken).ConfigureAwait(false);
                Interlocked.Increment(ref _requestCount);

                if (response.ErrorStatus == SnmpError.NoError)
                {
                    missing.AddRange(Apply(pending, response.VarBinds));
                    return missing;
                }
                if (response.ErrorStatus == SnmpError.NoSuchName && response.ErrorIndex >= 1 && response.ErrorIndex <= pending.Count)
                {
                    // v1: bir OID cihazda yok; onu çıkarıp kalanları yeniden iste
                    missing.Add(pending[response.ErrorIndex - 1]);
                    pending.RemoveAt(response.ErrorIndex - 1);
                    continue;
                }
                if (response.ErrorStatus == SnmpError.TooBig && pending.Count > 1)
                {
                    int half = pending.Count / 2;
                    missing.AddRange(await ReadChunkAsync(target, pending.Take(half).ToList(), cancellationToken).ConfigureAwait(false));
                    missing.AddRange(await ReadChunkAsync(target, pending.Skip(half).ToList(), cancellationToken).ConfigureAwait(false));
                    return missing;
                }
                Log.Warn("Cihaz okuma isteğini reddetti (" + target + "): " + SnmpError.Name(response.ErrorStatus)
                    + ", sıra " + response.ErrorIndex);
                missing.AddRange(pending);
                return missing;
            }
            return missing;
        }

        /// <summary>Yanıttaki değerleri yuvalara yazar. Eşleşme OID ile; OID farklı dönmüşse sırayla.</summary>
        private static List<Slot> Apply(List<Slot> slots, List<VarBind> varBinds)
        {
            var byOid = new Dictionary<Oid, VarBind>();
            foreach (var vb in varBinds)
                if (!byOid.ContainsKey(vb.Oid)) byOid[vb.Oid] = vb;

            var missing = new List<Slot>();
            for (int i = 0; i < slots.Count; i++)
            {
                VarBind vb;
                if (!byOid.TryGetValue(slots[i].Oid, out vb)) vb = i < varBinds.Count ? varBinds[i] : null;
                if (vb == null || vb.Value.IsException || vb.Value.Tag == Ber.Null || !slots[i].Apply(vb.Value)) missing.Add(slots[i]);
            }
            return missing;
        }

        private Slot Number(OidField field, int outlet, Action<double?> set)
        {
            if (!_map.IsDefined(field, outlet)) return null;
            double scale = _map.ScaleOf(field);
            return new Slot(_map.Resolve(field, outlet), outlet, value =>
            {
                double number;
                if (!value.TryGetNumber(out number)) return false;
                set(number * scale);
                return true;
            });
        }

        private Slot Text(OidField field, int outlet, Action<string> set)
        {
            if (!_map.IsDefined(field, outlet)) return null;
            return new Slot(_map.Resolve(field, outlet), outlet, value =>
            {
                string text = value.Text;
                if (text == null && value.Bytes == null) text = value.Display;
                if (text == null) return false;
                set(text.Trim());
                return true;
            });
        }

        private Slot Status(int outlet, Action<long?> set)
        {
            return new Slot(_map.Resolve(OidField.OutletStatus, outlet), outlet, value =>
            {
                double number;
                if (!value.TryGetNumber(out number)) return false;
                set((long)Math.Round(number));
                return true;
            });
        }

        private sealed class Slot
        {
            public Slot(Oid oid, int outlet, Func<SnmpValue, bool> apply)
            {
                Oid = oid;
                Outlet = outlet;
                Apply = apply;
            }

            public Oid Oid { get; private set; }

            /// <summary>Çıkış numarası (PDU toplam değerlerinde 0).</summary>
            public int Outlet { get; private set; }
            public Func<SnmpValue, bool> Apply { get; private set; }
        }
    }
}
