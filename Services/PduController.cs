using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Salter.Models;
using Salter.Snmp;

namespace Salter.Services
{
    /// <summary>Çıkışları açar / kapatır: durum OID'ine SNMP SET ile Integer32 yazar.</summary>
    public sealed class PduController
    {
        private readonly ISnmpClient _client;
        private readonly OidMap _map;
        private readonly int _onValue;
        private readonly int _offValue;
        private readonly int _rebootValue;

        public PduController(ISnmpClient client, OidMap map, int onValue, int offValue, int rebootValue)
        {
            if (client == null) throw new ArgumentNullException("client");
            if (map == null) throw new ArgumentNullException("map");
            _client = client;
            _map = map;
            _onValue = onValue;
            _offValue = offValue;
            _rebootValue = rebootValue;
        }

        public bool RebootSupported { get { return _rebootValue > 0; } }

        public static string CommandVerb(OutletCommand command)
        {
            switch (command)
            {
                case OutletCommand.On: return "açma";
                case OutletCommand.Off: return "kapatma";
                default: return "yeniden başlatma";
            }
        }

        public async Task<OpResult> SendAsync(SnmpTarget target, int outlet, OutletCommand command, ICollection<int> lockedOutlets, CancellationToken cancellationToken)
        {
            if (lockedOutlets != null && lockedOutlets.Contains(outlet))
                return OpResult.Fail("Çıkış " + outlet + " kilitli; arayüzden değiştirilemez (kilit: Ayarlar › Cihaz).");

            int value;
            switch (command)
            {
                case OutletCommand.On: value = _onValue; break;
                case OutletCommand.Off: value = _offValue; break;
                default:
                    if (!RebootSupported)
                        return OpResult.Fail("Yeniden başlatma değeri ayarlanmadı (Ayarlar › Kontrol değerleri).");
                    value = _rebootValue;
                    break;
            }

            Oid oid;
            try
            {
                oid = _map.Resolve(OidField.OutletStatus, outlet);
            }
            catch (FormatException ex)
            {
                return OpResult.Fail("Durum OID'i geçersiz: " + ex.Message);
            }

            try
            {
                var session = new SnmpSession(_client, target);
                await session.SetAsync(oid, SnmpValue.FromInteger(value), cancellationToken).ConfigureAwait(false);
                Log.Info("Çıkış " + outlet + " " + CommandVerb(command) + " komutu gönderildi (" + oid + " = " + value + ", " + target + ")");
                return OpResult.Success("Çıkış " + outlet + " " + CommandVerb(command) + " komutu gönderildi.");
            }
            catch (SnmpException ex)
            {
                Log.Warn("Çıkış " + outlet + " " + CommandVerb(command) + " komutu başarısız (" + target + ")", ex);
                return OpResult.Fail("Çıkış " + outlet + ": " + ex.Message);
            }
        }
    }
}
