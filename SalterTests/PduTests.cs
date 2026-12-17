using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Salter.Models;
using Salter.Services;
using Salter.Snmp;

namespace SalterTests
{
    /// <summary>Durum eşlemesi, OID haritası, okuyucu, kontrol ve yoklama.</summary>
    public class PduTests
    {
        private const string B = OidMap.DefaultBase;

        // ------------------------------------------------------------------ durum

        [Test]
        public void Durum_KodlarDogruEslenir()
        {
            Check.Equal(OutletStatus.Off, OutletStatusInfo.FromCode(1), "1");
            Check.Equal(OutletStatus.On, OutletStatusInfo.FromCode(2), "2");
            Check.Equal(OutletStatus.Pending, OutletStatusInfo.FromCode(3), "3");
            Check.Equal(OutletStatus.Reboot, OutletStatusInfo.FromCode(4), "4");
            Check.Equal(OutletStatus.Fault, OutletStatusInfo.FromCode(5), "5");
            Check.Equal(OutletStatus.NoAuth, OutletStatusInfo.FromCode(6), "6");
            Check.Equal(OutletStatus.NotAvailable, OutletStatusInfo.FromCode(7), "7");
            Check.Equal(OutletStatus.Unknown, OutletStatusInfo.FromCode(0), "0");
            Check.Equal(OutletStatus.Unknown, OutletStatusInfo.FromCode(99), "99");
            Check.Equal(OutletStatus.Unknown, OutletStatusInfo.FromCode(null), "okunamadı");
        }

        [Test]
        public void Durum_EtiketVeRenk()
        {
            Check.Equal("Açık", OutletStatusInfo.Label(OutletStatus.On), "açık etiketi");
            Check.Equal("Kapalı", OutletStatusInfo.Label(OutletStatus.Off), "kapalı etiketi");
            Check.Equal("Veri yok", OutletStatusInfo.Label(OutletStatus.Unknown), "bilinmeyen etiketi");
            Check.Equal(StatusTone.On, OutletStatusInfo.Tone(OutletStatus.On), "açık yeşil");
            Check.Equal(StatusTone.Off, OutletStatusInfo.Tone(OutletStatus.Off), "kapalı gri");
            Check.Equal(StatusTone.Warn, OutletStatusInfo.Tone(OutletStatus.Pending), "bekliyor amber");
            Check.Equal(StatusTone.Warn, OutletStatusInfo.Tone(OutletStatus.Reboot), "yeniden başlıyor amber");
            Check.Equal(StatusTone.Bad, OutletStatusInfo.Tone(OutletStatus.Fault), "arıza kırmızı");
            Check.Equal(StatusTone.Bad, OutletStatusInfo.Tone(OutletStatus.NoAuth), "yetki yok kırmızı");
            Check.True(OutletStatusInfo.IsControllable(OutletStatus.On) && OutletStatusInfo.IsControllable(OutletStatus.Off), "açık/kapalı kontrol edilebilir");
            Check.True(!OutletStatusInfo.IsControllable(OutletStatus.Fault) && !OutletStatusInfo.IsControllable(OutletStatus.Unknown), "arıza / bilinmeyen kontrol edilemez");
        }

        // ------------------------------------------------------------------ OID haritası

        [Test]
        public void Harita_VarsayilanOidlerVerilenListeyleAyni()
        {
            OidMap map = OidMap.CreateDefault();
            Check.Equal(B + ".1.2.0", map.Resolve(OidField.PduName, 0).ToString(), "PDU adı");
            Check.Equal(B + ".1.3.1.2.1", map.Resolve(OidField.TotalCurrent, 0).ToString(), "toplam akım");
            Check.Equal(B + ".1.3.1.5.1", map.Resolve(OidField.TotalEnergy, 0).ToString(), "toplam enerji");
            // Cihazda doğrulanan çıkış tablosu: 2 akım, 3 gerilim, 4 güç, 5 enerji, 7 güç faktörü
            Check.Equal(B + ".2.1.1.2.7", map.Resolve(OidField.OutletCurrent, 7).ToString(), "çıkış 7 akımı");
            Check.Equal(B + ".2.1.1.3.7", map.Resolve(OidField.OutletVoltage, 7).ToString(), "çıkış 7 gerilimi");
            Check.Equal(B + ".2.1.1.4.3", map.Resolve(OidField.OutletPower, 3).ToString(), "çıkış 3 gücü");
            Check.Equal(B + ".2.1.1.5.9", map.Resolve(OidField.OutletEnergy, 9).ToString(), "çıkış 9 enerjisi");
            Check.Equal(B + ".2.1.1.7.12", map.Resolve(OidField.OutletPowerFactor, 12).ToString(), "çıkış 12 güç faktörü");
            Check.Equal(B + ".2.10.1.2.7", map.Resolve(OidField.OutletName, 7).ToString(), "çıkış 7 adı (ayrı tablo)");
            Check.Equal(B + ".2.2.0", map.Resolve(OidField.OutletStatus, 1).ToString(), "çıkış 1 durumu");
            Check.Equal(0, map.Validate(AppSettings.OutletCount).Count, "varsayılan harita geçerli");
        }

        [Test]
        public void Harita_DurumOidleriSabitTablodan()
        {
            // Ürün sahibinin verdiği tablo: .2.10 enerji tablosu olduğu için 9. çıkıştan itibaren numara bir kayar
            string[] expected =
            {
                ".2.2.0", ".2.3.0", ".2.4.0", ".2.5.0", ".2.6.0", ".2.7.0", ".2.8.0", ".2.9.0",
                ".2.11.0", ".2.12.0", ".2.13.0", ".2.14.0", ".2.15.0", ".2.16.0", ".2.17.0", ".2.18.0"
            };
            OidMap map = OidMap.CreateDefault();
            for (int n = 1; n <= 16; n++)
                Check.Equal("1.3.6.1.4.1.21317.1.3.2.2.2" + expected[n - 1], map.Resolve(OidField.OutletStatus, n).ToString(), "çıkış " + n + " durumu");
            // Hiçbir durum OID'i enerji dalının (.2.10) altında olmamalı
            var energyBranch = Oid.Parse(B + ".2.10");
            for (int n = 1; n <= 16; n++)
                Check.True(!map.Resolve(OidField.OutletStatus, n).StartsWith(energyBranch), "çıkış " + n + " durumu enerji dalında değil");
        }

        [Test]
        public void Harita_GecersizSablonVeCakismaBildirilir()
        {
            OidMap map = OidMap.CreateDefault();
            map.Entries.First(e => e.Field == OidField.OutletPower).Template = "{taban}.2.1.1.5{n}x";
            Check.True(map.Validate(16).Any(p => p.Contains("Çıkış gücü")), "geçersiz şablon bildirilmeli");

            map = OidMap.CreateDefault();
            map.Entries.First(e => e.Field == OidField.OutletVoltage).Template = "{taban}.2.1.1.2.{n}"; // akım ile aynı
            Check.True(map.Validate(16).Any(p => p.Contains("Aynı OID")), "aynı OID'i iki değer okumamalı");

            map = OidMap.CreateDefault();
            map.StatusTable.First(r => r.Outlet == 9).Template = "{taban}.2.12.0"; // çıkış 10 ile aynı
            Check.True(map.Validate(16).Any(p => p.Contains("Aynı OID")), "durum tablosunda çakışma bildirilmeli");

            map = OidMap.CreateDefault();
            map.Base = "abc";
            Check.True(map.Validate(16).Any(p => p.Contains("Taban")), "geçersiz taban");
        }

        // ------------------------------------------------------------------ okuyucu

        /// <summary>Gerçek cihaz gibi tamsayı döndüren ajan: akım ×100, gerilim ×10, PF ×100, enerji ×10.</summary>
        private static FakeAgent ScaledAgent(OidMap map)
        {
            return FakeAgent.ForMap(map, (field, n) =>
            {
                switch (field)
                {
                    case OidField.PduName: return SnmpValue.FromString("PDU-RACK-A01");
                    case OidField.TotalCurrent: return SnmpValue.FromInteger(1013);
                    case OidField.TotalVoltage: return SnmpValue.FromInteger(2300);
                    case OidField.TotalPower: return SnmpValue.FromInteger(2252);
                    case OidField.TotalEnergy: return SnmpValue.FromInteger(33355);
                    case OidField.OutletName: return SnmpValue.FromString("Çıkış-" + n);
                    case OidField.OutletStatus: return SnmpValue.FromInteger(n % 2 == 0 ? 1 : 2);
                    case OidField.OutletCurrent: return SnmpValue.FromInteger(100 + n);
                    case OidField.OutletVoltage: return SnmpValue.FromInteger(2301);
                    case OidField.OutletPower: return SnmpValue.FromInteger(10 * n);
                    case OidField.OutletPowerFactor: return SnmpValue.FromInteger(97);
                    case OidField.OutletEnergy: return SnmpValue.FromInteger(4126);
                    default: return null;
                }
            });
        }

        private static OidMap ScaledMap()
        {
            OidMap map = OidMap.CreateDefault();
            map.Entries.First(e => e.Field == OidField.OutletName).Template = "{taban}.9.1.{n}"; // testte ad da okunsun
            foreach (var e in map.Entries)
            {
                if (e.Field == OidField.TotalCurrent || e.Field == OidField.OutletCurrent || e.Field == OidField.OutletPowerFactor) e.Scale = 0.01;
                if (e.Field == OidField.TotalVoltage || e.Field == OidField.OutletVoltage || e.Field == OidField.TotalEnergy || e.Field == OidField.OutletEnergy) e.Scale = 0.1;
            }
            return map;
        }

        [Test]
        public async Task Okuma_TumDegerlerOlcekliOkunur()
        {
            OidMap map = ScaledMap();
            var agent = ScaledAgent(map);
            var reader = new PduReader(agent, map, 16, 20);
            PduSnapshot s = await reader.ReadAllAsync(FakeAgent.Target(SnmpVersion.V2c), CancellationToken.None);
            Check.Equal("PDU-RACK-A01", s.Name, "PDU adı");
            Check.Near(10.13, s.TotalCurrent, 1e-9, "toplam akım ×0,01");
            Check.Near(230.0, s.TotalVoltage, 1e-9, "gerilim ×0,1");
            Check.Near(2252, s.TotalPower, 1e-9, "güç ×1");
            Check.Near(3335.5, s.TotalEnergy, 1e-9, "enerji ×0,1");
            Check.Equal("Çıkış-5", s.Outlets[4].Name, "çıkış 5 adı");
            Check.Equal(OutletStatus.On, s.Outlets[4].Status, "çıkış 5 açık");
            Check.Equal(OutletStatus.Off, s.Outlets[5].Status, "çıkış 6 kapalı");
            Check.Near(1.05, s.Outlets[4].Current, 1e-9, "çıkış 5 akımı");
            Check.Near(0.97, s.Outlets[15].PowerFactor, 1e-9, "çıkış 16 PF");
            Check.Near(412.6, s.Outlets[0].Energy, 1e-9, "çıkış 1 enerji");
            Check.Equal(0, s.MissingValues, "eksik değer yok");
        }

        [Test]
        public async Task Okuma_BosSablonluAlanIstenmez()
        {
            OidMap map = OidMap.CreateDefault();
            map.Entries.First(e => e.Field == OidField.OutletName).Template = ""; // boş = okunmaz
            var agent = FakeAgent.ForMap(map, (field, n) => field == OidField.PduName ? SnmpValue.FromString("PDU") : SnmpValue.FromString("1.00"));
            var reader = new PduReader(agent, map, 16, 20);
            PduSnapshot s = await reader.ReadAllAsync(FakeAgent.Target(SnmpVersion.V2c), CancellationToken.None);
            Check.Null(s.Outlets[0].Name, "ad okunmadı");
            Check.Equal(0, s.MissingValues, "boş şablon eksik sayılmaz");
            Check.Equal(101, agent.Received.Sum(r => r.VarBinds.Count), "5 toplam + 16 × 6 OID istendi (ad yok)");
        }

        [Test]
        public async Task Okuma_AdiOlmayanCikisBosMetinDoner()
        {
            OidMap map = OidMap.CreateDefault();
            var agent = FakeAgent.ForMap(map, (field, n) =>
                field == OidField.OutletName ? SnmpValue.FromString(n <= 3 || n == 14 || n == 15 ? "Sunucu-" + n : "")
                : field == OidField.PduName ? SnmpValue.FromString("PDU") : SnmpValue.FromString("1.00"));
            var reader = new PduReader(agent, map, 16, 20);
            PduSnapshot s = await reader.ReadAllAsync(FakeAgent.Target(SnmpVersion.V2c), CancellationToken.None);
            Check.Equal("Sunucu-2", s.Outlets[1].Name, "adı olan çıkış");
            Check.Equal("", s.Outlets[4].Name, "adı olmayan çıkış boş metin");
            Check.Equal(0, s.MissingValues, "boş ad eksik değer değil");

            var vm = new Salter.ViewModels.OutletViewModel(5, (o, c) => Task.FromResult(0), o => { }, o => { }, o => { });
            vm.Update(s.Outlets[4], true);
            Check.Equal("Çıkış 5", vm.Name, "boş adda kartta numara yazar");
        }

        [Test]
        public async Task Okuma_GruplaraBolunur()
        {
            OidMap map = ScaledMap();
            var agent = ScaledAgent(map);
            var reader = new PduReader(agent, map, 16, 20);
            await reader.ReadAllAsync(FakeAgent.Target(SnmpVersion.V2c), CancellationToken.None);
            // 5 toplam + 16 × 7 = 117 OID → 20'lik 6 istek
            Check.Equal(6, agent.Requests, "istek sayısı");
            Check.True(agent.Received.All(r => r.VarBinds.Count <= 20), "hiçbir istek 20 OID'i aşmamalı");
        }

        [Test]
        public async Task Okuma_EksikCikisDigerleriniEtkilemez()
        {
            OidMap map = ScaledMap();
            var agent = ScaledAgent(map);
            foreach (OidField f in new[] { OidField.OutletCurrent, OidField.OutletVoltage, OidField.OutletPower, OidField.OutletPowerFactor, OidField.OutletEnergy })
                agent.Values.Remove(map.Resolve(f, 9));
            var reader = new PduReader(agent, map, 16, 20);
            PduSnapshot s = await reader.ReadAllAsync(FakeAgent.Target(SnmpVersion.V2c), CancellationToken.None);
            Check.Null(s.Outlets[8].Power, "çıkış 9 gücü okunamadı");
            Check.Equal("Çıkış-9", s.Outlets[8].Name, "çıkış 9 adı yine okundu");
            Check.Near(80, s.Outlets[7].Power, 1e-9, "çıkış 8 etkilenmedi");
            Check.Near(100, s.Outlets[9].Power, 1e-9, "çıkış 10 etkilenmedi");
            Check.Equal(5, s.MissingValues, "eksik değer sayısı");
        }

        [Test]
        public async Task Okuma_V1EksikOidCikarilipYenidenIstenir()
        {
            OidMap map = ScaledMap();
            var agent = ScaledAgent(map);
            agent.Values.Remove(map.Resolve(OidField.OutletPowerFactor, 2));
            var reader = new PduReader(agent, map, 16, 20);
            PduSnapshot s = await reader.ReadAllAsync(FakeAgent.Target(SnmpVersion.V1), CancellationToken.None);
            Check.Null(s.Outlets[1].PowerFactor, "eksik OID boş kaldı");
            Check.Near(20, s.Outlets[1].Power, 1e-9, "aynı gruptaki diğer değerler okundu");
            Check.Equal(1, s.MissingValues, "yalnız bir eksik");
            Check.Equal(7, agent.Requests, "eksik OID için bir istek daha");
        }

        [Test]
        public async Task Okuma_TooBigYanitindaIstekBolunur()
        {
            OidMap map = ScaledMap();
            var agent = ScaledAgent(map);
            agent.TooBigAbove = 8;
            var reader = new PduReader(agent, map, 16, 20);
            PduSnapshot s = await reader.ReadAllAsync(FakeAgent.Target(SnmpVersion.V2c), CancellationToken.None);
            Check.Equal(0, s.MissingValues, "bölünce tüm değerler okundu");
            Check.Near(160, s.Outlets[15].Power, 1e-9, "son çıkış");
        }

        [Test]
        public async Task Okuma_MetinDegerlerCozulur()
        {
            OidMap map = OidMap.CreateDefault();
            var agent = FakeAgent.ForMap(map, (field, n) =>
                field == OidField.OutletName || field == OidField.PduName ? SnmpValue.FromString("X")
                : field == OidField.OutletStatus ? SnmpValue.FromInteger(2)
                : SnmpValue.FromString("1.42"));
            var reader = new PduReader(agent, map, 16, 20);
            PduSnapshot s = await reader.ReadAllAsync(FakeAgent.Target(SnmpVersion.V2c), CancellationToken.None);
            Check.Near(1.42, s.Outlets[0].Current, 1e-9, "metin \"1.42\" → 1,42");
        }

        [Test]
        public async Task Okuma_CihazYanitsizsaZamanAsimi()
        {
            var agent = new FakeAgent { Silent = true };
            var reader = new PduReader(agent, OidMap.CreateDefault(), 16, 20);
            await Check.ThrowsAsync<SnmpTimeoutException>(() => reader.ReadAllAsync(FakeAgent.Target(SnmpVersion.V2c), CancellationToken.None), "yanıtsız cihaz");
            Check.Equal(1, agent.Requests, "ilk grup yanıtsızsa diğerleri beklenmemeli");
        }

        [Test]
        public async Task Okuma_TekCikis()
        {
            OidMap map = ScaledMap();
            var agent = ScaledAgent(map);
            var reader = new PduReader(agent, map, 16, 20);
            OutletReading o = await reader.ReadOutletAsync(FakeAgent.Target(SnmpVersion.V2c), 3, CancellationToken.None);
            Check.Equal(3, o.Number, "numara");
            Check.Near(30, o.Power, 1e-9, "güç");
            Check.Equal(1, agent.Requests, "tek istek");
        }

        // ------------------------------------------------------------------ kontrol

        [Test]
        public async Task Kontrol_KapatmaDurumOidineSetGonderir()
        {
            var agent = new FakeAgent();
            var controller = new PduController(agent, OidMap.CreateDefault(), 2, 1, 0);
            OpResult r = await controller.SendAsync(FakeAgent.Target(SnmpVersion.V2c), 5, OutletCommand.Off, new List<int>(), CancellationToken.None);
            Check.True(r.Ok, "başarılı olmalı: " + r.Message);
            SnmpPdu set = agent.Received.Single();
            Check.Equal(PduType.SetRequest, set.Type, "SET");
            Check.Equal(B + ".2.6.0", set.VarBinds[0].Oid.ToString(), "çıkış 5 → n+1 = 6");
            Check.Equal(1L, set.VarBinds[0].Value.Integer.Value, "kapat = 1");

            await controller.SendAsync(FakeAgent.Target(SnmpVersion.V2c), 5, OutletCommand.On, null, CancellationToken.None);
            Check.Equal(2L, agent.Received.Last().VarBinds[0].Value.Integer.Value, "aç = 2");

            await controller.SendAsync(FakeAgent.Target(SnmpVersion.V2c), 9, OutletCommand.Off, null, CancellationToken.None);
            Check.Equal(B + ".2.11.0", agent.Received.Last().VarBinds[0].Oid.ToString(), "çıkış 9 → .2.11.0 (.2.10 atlanır)");
            await controller.SendAsync(FakeAgent.Target(SnmpVersion.V2c), 16, OutletCommand.Off, null, CancellationToken.None);
            Check.Equal(B + ".2.18.0", agent.Received.Last().VarBinds[0].Oid.ToString(), "çıkış 16 → .2.18.0");
        }

        [Test]
        public async Task Kontrol_KilitliCikisaKomutGitmez()
        {
            var agent = new FakeAgent();
            var controller = new PduController(agent, OidMap.CreateDefault(), 2, 1, 0);
            OpResult r = await controller.SendAsync(FakeAgent.Target(SnmpVersion.V2c), 1, OutletCommand.Off, new List<int> { 1 }, CancellationToken.None);
            Check.True(!r.Ok, "reddedilmeli");
            Check.Contains("kilitli", r.Message, "mesaj");
            Check.Equal(0, agent.Requests, "cihaza istek gitmemeli");
        }

        [Test]
        public async Task Kontrol_YazmaIzniYoksaAnlasilirMesaj()
        {
            var agent = new FakeAgent { SetErrorStatus = SnmpError.NoAccess };
            var controller = new PduController(agent, OidMap.CreateDefault(), 2, 1, 0);
            OpResult r = await controller.SendAsync(FakeAgent.Target(SnmpVersion.V2c), 2, OutletCommand.Off, null, CancellationToken.None);
            Check.True(!r.Ok, "başarısız olmalı");
            Check.Contains("yazma", r.Message, "yetki mesajı");
        }

        [Test]
        public async Task Kontrol_YenidenBaslatmaAyarlanmadiysaGonderilmez()
        {
            var agent = new FakeAgent();
            var controller = new PduController(agent, OidMap.CreateDefault(), 2, 1, 0);
            Check.True(!controller.RebootSupported, "değer 0 iken desteklenmiyor");
            OpResult r = await controller.SendAsync(FakeAgent.Target(SnmpVersion.V2c), 2, OutletCommand.Reboot, null, CancellationToken.None);
            Check.True(!r.Ok && agent.Requests == 0, "istek gitmemeli");
        }

        // ------------------------------------------------------------------ simülatör

        [Test]
        public async Task Simulator_OkumaVeAcmaKapatma()
        {
            int oldPending = SimulatedPdu.PendingMs;
            SimulatedPdu.PendingMs = 400;
            try
            {
                OidMap map = OidMap.CreateDefault();
                var sim = new SimulatedPdu(map, 2, 1, 0) { LatencyMs = 0 };
                var target = FakeAgent.Target(SnmpVersion.V2c);
                var reader = new PduReader(sim, map, 16, 20);
                PduSnapshot s = await reader.ReadAllAsync(target, CancellationToken.None);
                Check.Equal("PDU-SIMULATOR", s.Name, "ad");
                Check.Equal(0, s.MissingValues, "arızalı ve kullanılamayan çıkışların boş değerleri uyarı sayılmaz");
                Check.Equal(OutletStatus.Fault, s.Outlets[13].Status, "çıkış 14 arıza");

                var controller = new PduController(sim, map, 2, 1, 0);
                Check.True((await controller.SendAsync(target, 3, OutletCommand.Off, null, CancellationToken.None)).Ok, "kapat");
                Check.Equal(OutletStatus.Off, (await reader.ReadOutletAsync(target, 3, CancellationToken.None)).Status, "kapandı");
                Check.True((await controller.SendAsync(target, 3, OutletCommand.On, null, CancellationToken.None)).Ok, "aç");
                Check.Equal(OutletStatus.Pending, (await reader.ReadOutletAsync(target, 3, CancellationToken.None)).Status, "önce bekliyor");
                await Check.Eventually(() => reader.ReadOutletAsync(target, 3, CancellationToken.None).Result.Status == OutletStatus.On, 2000, "sonra açık");
            }
            finally
            {
                SimulatedPdu.PendingMs = oldPending;
            }
        }

        // ------------------------------------------------------------------ yoklama

        [Test]
        public void Yoklama_BeklemeSureleriArtar()
        {
            Check.Equal(PduPoller.BackoffBaseMs, PduPoller.BackoffDelay(1), "ilk");
            Check.Equal(PduPoller.BackoffBaseMs * 2, PduPoller.BackoffDelay(2), "ikinci");
            Check.Equal(PduPoller.BackoffBaseMs * 4, PduPoller.BackoffDelay(3), "üçüncü");
            Check.Equal(PduPoller.BackoffMaxMs, PduPoller.BackoffDelay(50), "üst sınır");
        }

        [Test]
        public async Task Yoklama_KopunceYenidenBaglanir()
        {
            int oldBase = PduPoller.BackoffBaseMs;
            PduPoller.BackoffBaseMs = 30;
            try
            {
                OidMap map = ScaledMap();
                var agent = ScaledAgent(map);
                agent.Silent = true;
                var states = new List<ConnectionState>();
                int snapshots = 0;
                using (var poller = new PduPoller(new PduReader(agent, map, 16, 20), FakeAgent.Target(SnmpVersion.V2c), 200, 200))
                {
                    poller.StateChanged += (st, msg) => { lock (states) states.Add(st); };
                    poller.SnapshotReady += s => Interlocked.Increment(ref snapshots);
                    poller.Start();
                    await Check.Eventually(() => { lock (states) return states.Contains(ConnectionState.Reconnecting); }, 2000, "yanıtsızken yeniden deneme durumu");
                    agent.Silent = false;
                    await Check.Eventually(() => { lock (states) return states.LastOrDefault() == ConnectionState.Connected; }, 3000, "cihaz dönünce bağlandı");
                    await Check.Eventually(() => Volatile.Read(ref snapshots) > 0, 2000, "okuma geldi");
                }
                lock (states) Check.Equal(ConnectionState.Disconnected, states.Last(), "kapatınca bağlantı kesik");
            }
            finally
            {
                PduPoller.BackoffBaseMs = oldBase;
            }
        }

        [Test]
        public async Task Yoklama_OdakCikisSikOkunur()
        {
            OidMap map = ScaledMap();
            var agent = ScaledAgent(map);
            int outletReadings = 0;
            using (var poller = new PduPoller(new PduReader(agent, map, 16, 20), FakeAgent.Target(SnmpVersion.V2c), 5000, 100))
            {
                poller.OutletReady += o => { if (o.Number == 4) Interlocked.Increment(ref outletReadings); };
                poller.FocusOutlet = 4;
                poller.Start();
                await Check.Eventually(() => Volatile.Read(ref outletReadings) >= 3, 3000, "detay paneli çıkışı tam okumalar arasında okunmalı");
            }
        }
    }
}
