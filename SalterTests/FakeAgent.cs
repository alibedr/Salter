using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Salter.Models;
using Salter.Snmp;

namespace SalterTests
{
    /// <summary>
    /// Bellek içi sahte SNMP ajanı (<see cref="ISnmpClient"/>). v1'de eksik OID tüm isteği noSuchName ile reddeder,
    /// v2c'de yalnız o değişken noSuchInstance döner — gerçek ajanlar gibi.
    /// </summary>
    internal sealed class FakeAgent : ISnmpClient
    {
        public readonly Dictionary<Oid, SnmpValue> Values = new Dictionary<Oid, SnmpValue>();
        public readonly List<SnmpPdu> Received = new List<SnmpPdu>();

        /// <summary>Bu sayıdan çok OID'li GET'e tooBig döner (0 = sınır yok).</summary>
        public int TooBigAbove;

        /// <summary>Hiç yanıt vermez (zaman aşımı).</summary>
        public bool Silent;

        /// <summary>SET'e bu hata durumuyla yanıt verir (0 = kabul).</summary>
        public int SetErrorStatus;

        private int _requests;
        public int Requests { get { return _requests; } }

        public static FakeAgent ForMap(OidMap map, Func<OidField, int, SnmpValue> value)
        {
            var agent = new FakeAgent();
            foreach (OidField field in Enum.GetValues(typeof(OidField)))
            {
                bool outletField = OidMap.IsOutletField(field);
                for (int n = outletField ? 1 : 0; n <= (outletField ? AppSettings.OutletCount : 0); n++)
                {
                    if (!map.IsDefined(field, n)) continue;
                    SnmpValue v = value(field, n);
                    if (v != null) agent.Values[map.Resolve(field, n)] = v;
                }
            }
            return agent;
        }

        public Task<SnmpPdu> SendAsync(SnmpTarget target, SnmpPdu request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _requests);
            lock (Received) Received.Add(request);
            if (Silent) throw new SnmpTimeoutException(target.Host, target.TimeoutMs, target.Retries + 1);

            var response = new SnmpPdu(PduType.Response, null) { RequestId = request.RequestId };
            if (request.Type == PduType.GetRequest)
            {
                if (TooBigAbove > 0 && request.VarBinds.Count > TooBigAbove) return Task.FromResult(Error(request, SnmpError.TooBig, 0));
                for (int i = 0; i < request.VarBinds.Count; i++)
                {
                    Oid oid = request.VarBinds[i].Oid;
                    SnmpValue value;
                    if (Values.TryGetValue(oid, out value)) response.VarBinds.Add(new VarBind(oid, value));
                    else if (target.Version == SnmpVersion.V1) return Task.FromResult(Error(request, SnmpError.NoSuchName, i + 1));
                    else response.VarBinds.Add(new VarBind(oid, SnmpValue.FromException(Ber.NoSuchInstance)));
                }
            }
            else if (request.Type == PduType.SetRequest)
            {
                if (SetErrorStatus != 0) return Task.FromResult(Error(request, SetErrorStatus, 1));
                foreach (var vb in request.VarBinds)
                {
                    Values[vb.Oid] = vb.Value;
                    response.VarBinds.Add(vb);
                }
            }
            else if (request.Type == PduType.GetNextRequest)
            {
                Oid oid = request.VarBinds[0].Oid;
                Oid next = Values.Keys.Where(k => k.CompareTo(oid) > 0).OrderBy(k => k).FirstOrDefault();
                if (next == null) response.VarBinds.Add(new VarBind(oid, SnmpValue.FromException(Ber.EndOfMibView)));
                else response.VarBinds.Add(new VarBind(next, Values[next]));
            }
            return Task.FromResult(response);
        }

        private static SnmpPdu Error(SnmpPdu request, int status, int index)
        {
            return new SnmpPdu(PduType.Response, request.VarBinds) { RequestId = request.RequestId, ErrorStatus = status, ErrorIndex = index };
        }

        public static SnmpTarget Target(SnmpVersion version)
        {
            return new SnmpTarget { Host = "test", Community = "administrator", Version = version, TimeoutMs = 200, Retries = 0 };
        }
    }
}
