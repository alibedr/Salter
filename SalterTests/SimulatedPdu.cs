using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Salter.Models;
using Salter.Snmp;

namespace SalterTests
{
    /// <summary>
    /// Testler için sahte PDU (uygulamada yok; arayüz duman testi bununla çalışır). Gerçek istemcinin yerine geçer (<see cref="ISnmpClient"/>):
    /// OID haritasına göre değer üretir, güçleri hafifçe oynatır, durum OID'ine yazılan açma / kapatma komutlarını uygular.
    /// Ölçek 1 olmayan alanlar tamsayı (değer ÷ ölçek), diğerleri metin olarak döner — gerçek cihazdaki iki biçimi de dener.
    /// </summary>
    public sealed class SimulatedPdu : ISnmpClient
    {
        internal static int PendingMs = 1200;

        private sealed class SimOutlet
        {
            public int Number;
            public string Name;
            public int Status;
            public double BaseCurrent;
            public double Voltage;
            public double BasePower;
            public double PowerFactor;
            public double Energy;
            public bool HasData;
            public double Power;
        }

        private readonly object _gate = new object();
        private readonly OidMap _map;
        private readonly int _onValue;
        private readonly int _offValue;
        private readonly int _rebootValue;
        private readonly Random _random = new Random(7);
        private readonly List<SimOutlet> _outlets = new List<SimOutlet>();

        public SimulatedPdu(OidMap map, int onValue, int offValue, int rebootValue)
        {
            _map = map.Clone();
            _onValue = onValue;
            _offValue = offValue;
            _rebootValue = rebootValue;
            Seed();
        }

        /// <summary>Gecikme taklidi (ms). Testlerde 0.</summary>
        public int LatencyMs { get; set; } = 20;

        private void Seed()
        {
            object[][] rows =
            {
                new object[] { "Core-Switch-01", 2, 1.42, 230.1, 318.0, 0.97, 412.6 },
                new object[] { "Firewall-01", 2, 0.61, 230.1, 134.0, 0.95, 188.3 },
                new object[] { "SRV-WEB01", 2, 1.08, 229.9, 241.0, 0.96, 305.9 },
                new object[] { "SRV-WEB02", 2, 1.02, 229.9, 228.0, 0.96, 296.4 },
                new object[] { "SRV-DB01", 2, 2.14, 229.8, 478.0, 0.98, 640.2 },
                new object[] { "SRV-DB02", 2, 2.03, 229.8, 455.0, 0.98, 611.7 },
                new object[] { "NAS-Yedekleme", 1, 0.62, 229.8, 132.0, 0.93, 152.0 },
                new object[] { "KVM-Konsol", 2, 0.18, 230.0, 37.0, 0.88, 41.5 },
                new object[] { "SRV-APP01", 2, 0.98, 229.9, 214.0, 0.95, 220.4 },
                new object[] { "SRV-APP02", 2, 0.96, 229.9, 212.0, 0.95, 270.1 },
                new object[] { "Test-Tezgahi", 1, 0.40, 229.9, 85.0, 0.90, 18.7 },
                new object[] { "UPS-Yonetim", 2, 0.09, 230.0, 19.0, 0.81, 22.3 },
                new object[] { "Lab-Switch", 2, 0.33, 230.0, 72.0, 0.92, 90.6 },
                new object[] { "Yedek-1", 5, 0.0, 0.0, 0.0, 0.0, 0.0 },
                new object[] { "Yedek-2", 7, 0.0, 0.0, 0.0, 0.0, 0.0 },
                new object[] { "Rack-Monitor", 2, 0.27, 230.1, 58.0, 0.90, 64.8 }
            };
            for (int i = 0; i < rows.Length; i++)
            {
                var r = rows[i];
                var o = new SimOutlet
                {
                    Number = i + 1,
                    Name = (string)r[0],
                    Status = (int)r[1],
                    BaseCurrent = (double)r[2],
                    Voltage = (double)r[3],
                    BasePower = (double)r[4],
                    PowerFactor = (double)r[5],
                    Energy = (double)r[6],
                    HasData = (int)r[1] != 5 && (int)r[1] != 7
                };
                o.Power = o.Status == 2 ? o.BasePower : 0;
                _outlets.Add(o);
            }
        }

        public async Task<SnmpPdu> SendAsync(SnmpTarget target, SnmpPdu request, CancellationToken cancellationToken)
        {
            if (LatencyMs > 0) await Task.Delay(LatencyMs, cancellationToken).ConfigureAwait(false);
            lock (_gate)
            {
                Jitter();
                var values = BuildTable();
                var response = new SnmpPdu(PduType.Response, null);
                response.RequestId = request.RequestId;

                for (int i = 0; i < request.VarBinds.Count; i++)
                {
                    Oid oid = request.VarBinds[i].Oid;
                    if (request.Type == PduType.GetRequest)
                    {
                        SnmpValue value;
                        if (values.TryGetValue(oid, out value)) response.VarBinds.Add(new VarBind(oid, value));
                        else if (target.Version == SnmpVersion.V1) return Error(request, SnmpError.NoSuchName, i + 1);
                        else response.VarBinds.Add(new VarBind(oid, SnmpValue.FromException(Ber.NoSuchInstance)));
                    }
                    else if (request.Type == PduType.GetNextRequest)
                    {
                        Oid next = values.Keys.Where(k => k.CompareTo(oid) > 0).OrderBy(k => k).FirstOrDefault();
                        if (next != null) response.VarBinds.Add(new VarBind(next, values[next]));
                        else if (target.Version == SnmpVersion.V1) return Error(request, SnmpError.NoSuchName, i + 1);
                        else response.VarBinds.Add(new VarBind(oid, SnmpValue.FromException(Ber.EndOfMibView)));
                    }
                    else if (request.Type == PduType.SetRequest)
                    {
                        int status = ApplySet(oid, request.VarBinds[i].Value);
                        if (status != SnmpError.NoError) return Error(request, status, i + 1);
                        response.VarBinds.Add(request.VarBinds[i]);
                    }
                    else
                    {
                        return Error(request, SnmpError.GenErr, 0);
                    }
                }
                return response;
            }
        }

        private static SnmpPdu Error(SnmpPdu request, int status, int index)
        {
            var response = new SnmpPdu(PduType.Response, request.VarBinds);
            response.RequestId = request.RequestId;
            response.ErrorStatus = status;
            response.ErrorIndex = index;
            return response;
        }

        private int ApplySet(Oid oid, SnmpValue value)
        {
            SimOutlet outlet = _outlets.FirstOrDefault(o => _map.Resolve(OidField.OutletStatus, o.Number) == oid);
            if (outlet == null) return SnmpError.NotWritable;
            if (!value.Integer.HasValue) return SnmpError.WrongType;
            if (!outlet.HasData) return SnmpError.GenErr;
            long v = value.Integer.Value;
            if (v == _onValue) Transition(outlet, 3, 2);
            else if (v == _offValue) { outlet.Status = 1; outlet.Power = 0; }
            else if (_rebootValue > 0 && v == _rebootValue) { outlet.Power = 0; Transition(outlet, 4, 2); }
            else return SnmpError.WrongValue;
            return SnmpError.NoError;
        }

        /// <summary>Gerçek cihaz gibi önce ara duruma (bekliyor / yeniden başlıyor) geçer, sonra açılır.</summary>
        private void Transition(SimOutlet outlet, int interim, int final)
        {
            outlet.Status = interim;
            Task.Delay(PendingMs).ContinueWith(t =>
            {
                lock (_gate)
                {
                    if (outlet.Status == interim)
                    {
                        outlet.Status = final;
                        outlet.Power = outlet.BasePower;
                    }
                }
            });
        }

        private void Jitter()
        {
            foreach (var o in _outlets)
            {
                if (o.Status != 2) continue;
                o.Power = o.BasePower * (1 + (_random.NextDouble() - 0.5) * 0.06);
                o.Energy += o.Power * 2 / 3600000.0;
            }
        }

        private Dictionary<Oid, SnmpValue> BuildTable()
        {
            var table = new Dictionary<Oid, SnmpValue>();
            var live = _outlets.Where(o => o.Status == 2).ToList();
            double totalPower = live.Sum(o => o.Power);
            double totalCurrent = live.Sum(o => o.Power / (o.Voltage * o.PowerFactor));
            Put(table, OidField.PduName, 0, SnmpValue.FromString("PDU-SIMULATOR"));
            PutNumber(table, OidField.TotalCurrent, 0, totalCurrent);
            PutNumber(table, OidField.TotalVoltage, 0, 230.0);
            PutNumber(table, OidField.TotalPower, 0, totalPower);
            PutNumber(table, OidField.TotalEnergy, 0, _outlets.Sum(o => o.Energy));
            foreach (var o in _outlets)
            {
                int n = o.Number;
                Put(table, OidField.OutletName, n, SnmpValue.FromString(o.Name));
                Put(table, OidField.OutletStatus, n, SnmpValue.FromInteger(o.Status));
                if (!o.HasData) continue;
                bool on = o.Status == 2;
                PutNumber(table, OidField.OutletCurrent, n, on ? o.Power / (o.Voltage * o.PowerFactor) : 0);
                PutNumber(table, OidField.OutletVoltage, n, o.Voltage);
                PutNumber(table, OidField.OutletPower, n, on ? o.Power : 0);
                PutNumber(table, OidField.OutletPowerFactor, n, on ? o.PowerFactor : 0);
                PutNumber(table, OidField.OutletEnergy, n, o.Energy);
            }
            return table;
        }

        private void Put(Dictionary<Oid, SnmpValue> table, OidField field, int outlet, SnmpValue value)
        {
            Oid oid;
            try { oid = _map.Resolve(field, outlet); }
            catch (FormatException) { return; }
            table[oid] = value;
        }

        private void PutNumber(Dictionary<Oid, SnmpValue> table, OidField field, int outlet, double value)
        {
            double scale = _map.ScaleOf(field);
            if (Math.Abs(scale - 1) > 1e-9)
                Put(table, field, outlet, SnmpValue.FromInteger((long)Math.Round(value / scale)));
            else
                Put(table, field, outlet, SnmpValue.FromString(value.ToString("0.##", CultureInfo.InvariantCulture)));
        }
    }
}
