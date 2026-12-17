using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Salter.Models;
using Salter.Services;
using Salter.Snmp;
using Salter.ViewModels;

namespace SalterTests
{
    /// <summary>Ayarlar, IP denetimi, CSV, tanılama yorumları ve çıkış görünüm modeli.</summary>
    public class AppTests
    {
        private static string TempFile(string name)
        {
            string folder = Path.Combine(Path.GetTempPath(), "SalterTests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            return Path.Combine(folder, name);
        }

        // ------------------------------------------------------------------ ayarlar

        [Test]
        public void Ayar_KaydetVeYukle()
        {
            string path = TempFile("ayarlar.xml");
            var store = new SettingsStore(path);
            AppSettings s = store.Load();
            s.Theme = "light";
            s.Devices[0].Ip = "10.0.0.5";
            s.Devices[0].Community = "gizli-yazma";
            s.Devices[0].Version = SnmpVersion.V1;
            s.Devices[0].LockedOutlets = new List<int> { 2, 1, 2, 99 };
            s.Oids.Entries.First(e => e.Field == OidField.OutletCurrent).Scale = 0.01;
            s.RebootValue = 3;
            store.Save(s);

            Check.True(!File.ReadAllText(path).Contains("gizli-yazma"), "community dosyada düz metin olmamalı");

            AppSettings loaded = new SettingsStore(path).Load();
            Check.Equal("light", loaded.Theme, "tema");
            Check.Equal("10.0.0.5", loaded.Devices[0].Ip, "IP");
            Check.Equal("gizli-yazma", loaded.Devices[0].Community, "community çözüldü");
            Check.Equal(SnmpVersion.V1, loaded.Devices[0].Version, "sürüm");
            Check.Equal("1,2", string.Join(",", loaded.Devices[0].LockedOutlets), "kilitler sıralı, tekil, aralıkta");
            Check.Equal(0.01, loaded.Oids.ScaleOf(OidField.OutletCurrent), "ölçek");
            Check.Equal(3, loaded.RebootValue, "yeniden başlatma değeri");
            Check.Equal(Enum.GetValues(typeof(OidField)).Length, loaded.Oids.Entries.Count, "her alan bir kez");
            Check.Equal(16, loaded.Oids.StatusTable.Count, "durum tablosu kaydedildi");
            Check.Equal("{taban}.2.11.0", loaded.Oids.StatusRow(9).Template, "çıkış 9 durum satırı");
        }

        [Test]
        public void Ayar_EskiDosyadaDurumTablosuTamamlanir()
        {
            // 1.0 öncesi denemelerde kaydedilmiş, durum tablosu olmayan harita
            var s = new AppSettings();
            s.Oids.StatusTable.Clear();
            s.Oids.StatusTable.Add(new OutletOid(3, "{taban}.2.40.0")); // kullanıcının düzelttiği satır korunur
            SettingsStore.Normalize(s);
            Check.Equal(16, s.Oids.StatusTable.Count, "16 satır");
            Check.Equal("{taban}.2.40.0", s.Oids.StatusRow(3).Template, "elle girilen satır korundu");
            Check.Equal(OidMap.DefaultBase + ".2.11.0", s.Oids.Resolve(OidField.OutletStatus, 9).ToString(), "eksik satır varsayılandan");
        }

        [Test]
        public void Ayar_BozukDosyaYedeklenirVarsayilanlaAcilir()
        {
            string path = TempFile("ayarlar.xml");
            File.WriteAllText(path, "<SalterAyarlari><Devices><bozuk");
            var store = new SettingsStore(path);
            AppSettings s = store.Load();
            Check.NotNull(store.CorruptBackupPath, "yedek yolu");
            Check.True(File.Exists(store.CorruptBackupPath), "yedek dosyası");
            Check.Equal(1, s.Devices.Count, "varsayılan cihaz");
            Check.Equal("18.2.2.128", s.Devices[0].Ip, "varsayılan IP");
            Check.Equal(DeviceSettings.DefaultCommunity, s.Devices[0].Community, "varsayılan community");
        }

        [Test]
        public void Ayar_EksikVeAralikDisiDegerlerDuzeltilir()
        {
            var s = new AppSettings();
            s.Devices.Add(new DeviceSettings { Port = 0, TimeoutMs = 5, Retries = 9, PollMs = 0 });
            s.Oids.Entries.RemoveAll(e => e.Field == OidField.OutletEnergy);
            s.Oids.Entries.First(e => e.Field == OidField.OutletPower).Scale = 0;
            s.ChunkSize = 500;
            s.Theme = "mor";
            SettingsStore.Normalize(s);
            Check.Equal(161, s.Devices[0].Port, "port");
            Check.Equal(200, s.Devices[0].TimeoutMs, "zaman aşımı alt sınır");
            Check.Equal(5, s.Devices[0].Retries, "tekrar üst sınır");
            Check.Equal(2000, s.Devices[0].PollMs, "yoklama varsayılan");
            Check.True(s.Oids.Entries.Any(e => e.Field == OidField.OutletEnergy), "eksik OID alanı eklendi");
            Check.Equal(1.0, s.Oids.ScaleOf(OidField.OutletPower), "0 ölçek → 1");
            Check.Equal(60, s.ChunkSize, "grup üst sınır");
            Check.Equal("dark", s.Theme, "bilinmeyen tema → koyu");
        }

        [Test]
        public void Ayar_SayiAlanlariVirgulVeNoktaKabulEder()
        {
            var errors = new List<string>();
            Check.Equal(0.01, SettingsViewModel.ParseDouble("0,01", -10, 10, "ölçek", errors), "virgül");
            Check.Equal(0.01, SettingsViewModel.ParseDouble("0.01", -10, 10, "ölçek", errors), "nokta");
            Check.Equal(0, errors.Count, "hata yok");
            SettingsViewModel.ParseDouble("abc", -10, 10, "ölçek", errors);
            SettingsViewModel.ParseInt("70000", 1, 65535, "Port", errors);
            Check.Equal(2, errors.Count, "iki hata");
        }

        [Test]
        public void Ayar_EskiHaritaYeniDizilimeTasinir()
        {
            // 1.0 denemesinde kaydedilmiş (sürümsüz) dosya: çıkış sütunları ilk listedeki gibi bir kaymış
            var s = new AppSettings();
            s.Oids.Version = 0;
            s.Oids.Entries.First(e => e.Field == OidField.OutletName).Template = "{taban}.2.1.1.2.{n}";
            s.Oids.Entries.First(e => e.Field == OidField.OutletCurrent).Template = "{taban}.2.1.1.3.{n}";
            s.Oids.Entries.First(e => e.Field == OidField.OutletVoltage).Template = "{taban}.2.1.1.4.{n}";
            s.Oids.Entries.First(e => e.Field == OidField.OutletPower).Template = "{taban}.2.1.1.5.{n}";
            s.Oids.Entries.First(e => e.Field == OidField.OutletEnergy).Template = "{taban}.2.10.1.2.{n}";
            s.Oids.Entries.First(e => e.Field == OidField.OutletPowerFactor).Template = "{taban}.2.1.1.70.{n}"; // kullanıcı değiştirmiş
            SettingsStore.Normalize(s);
            Check.Equal(OidMap.CurrentVersion, s.Oids.Version, "sürüm güncellendi");
            Check.Equal("{taban}.2.10.1.2.{n}", s.Oids.Get(OidField.OutletName).Template, "ad: ayrı tablo");
            Check.Equal("{taban}.2.1.1.2.{n}", s.Oids.Get(OidField.OutletCurrent).Template, "akım .2");
            Check.Equal("{taban}.2.1.1.3.{n}", s.Oids.Get(OidField.OutletVoltage).Template, "gerilim .3");
            Check.Equal("{taban}.2.1.1.4.{n}", s.Oids.Get(OidField.OutletPower).Template, "güç .4");
            Check.Equal("{taban}.2.1.1.5.{n}", s.Oids.Get(OidField.OutletEnergy).Template, "enerji .5");
            Check.Equal("{taban}.2.1.1.70.{n}", s.Oids.Get(OidField.OutletPowerFactor).Template, "elle değiştirilen korunur");

            // Kaydedip yeniden yükleyince tekrar taşınmaz
            string path = TempFile("ayarlar.xml");
            var store = new SettingsStore(path);
            store.Save(s);
            s.Oids.Entries.First(e => e.Field == OidField.OutletCurrent).Template = "{taban}.2.1.1.3.{n}";
            store.Save(s);
            Check.Equal("{taban}.2.1.1.3.{n}", store.Load().Oids.Get(OidField.OutletCurrent).Template, "yeni sürümde kullanıcının seçimi korunur");
        }

        [Test]
        public void Ayar_Surum2AdSablonuTasinir()
        {
            var s = new AppSettings();
            s.Oids.Version = 2;
            s.Oids.Entries.First(e => e.Field == OidField.OutletName).Template = "";
            SettingsStore.Normalize(s);
            Check.Equal("{taban}.2.10.1.2.{n}", s.Oids.Get(OidField.OutletName).Template, "boş ad şablonu yeni yere");

            var t = new AppSettings();
            t.Oids.Version = 2;
            t.Oids.Entries.First(e => e.Field == OidField.OutletName).Template = "{taban}.9.9.{n}";
            SettingsStore.Normalize(t);
            Check.Equal("{taban}.9.9.{n}", t.Oids.Get(OidField.OutletName).Template, "kullanıcının yazdığı korunur");
        }

        [Test]
        public void Harita_KisaOidBicimi()
        {
            OidMap map = OidMap.CreateDefault();
            Check.Equal("{taban}.2.11.0", map.ShortForm(map.Resolve(OidField.OutletStatus, 9)), "tabana göre kısa");
            Check.Equal("1.3.6.1.2.1.1.1.0", map.ShortForm(Oid.Parse("1.3.6.1.2.1.1.1.0")), "taban dışı tam kalır");
            Check.Equal(OidMap.DefaultBase + "0.1", map.ShortForm(Oid.Parse(OidMap.DefaultBase + "0.1")), "benzer önek kısaltılmaz");
        }

        [Test]
        public void Cihaz_SonBaglantiMetni()
        {
            var d = new DeviceSettings { Name = "Rack A", Ip = "10.0.0.1" };
            var row = new DeviceRowViewModel(d, r => { }, r => { });
            row.Refresh(false, ConnectionState.Disconnected);
            Check.Equal("Denenmedi", row.StatusText, "hiç denenmedi");
            d.LastStatus = "ok";
            d.LastTime = DateTime.Today.AddHours(10).AddMinutes(36);
            row.Refresh(false, ConnectionState.Disconnected);
            Check.Equal("Bağlandı · bugün 10:36", row.StatusText, "bugün");
            Check.Equal(StatusTone.On, row.StatusTone, "yeşil");
            d.LastStatus = "bad";
            d.LastTime = DateTime.Today.AddDays(-1).AddHours(17).AddMinutes(12);
            row.Refresh(false, ConnectionState.Disconnected);
            Check.Equal("Ulaşılamadı · dün 17:12", row.StatusText, "dün");
            Check.Equal(StatusTone.Bad, row.StatusTone, "kırmızı");
            row.Refresh(true, ConnectionState.Connected);
            Check.Equal("Bağlı", row.StatusText, "açık cihaz");
            Check.True(!row.ConnectCommand.CanExecute(null), "açık cihaza yeniden bağlan kapalı");
            Check.Contains("kilit yok", row.Detail, "kilit sayısı");
        }

        [Test]
        public void Cihaz_BaglantiAyarlariKopyalanir()
        {
            var d = new DeviceSettings { Name = "A", Ip = "10.0.0.1", Port = 1161, Version = SnmpVersion.V1, Community = "yazma", TimeoutMs = 3000 };
            d.LockedOutlets.Add(1);
            d.LastStatus = "ok";
            DeviceSettings c = d.CloneConnection("B", "10.0.0.2");
            Check.Equal("B", c.Name, "ad");
            Check.Equal("10.0.0.2", c.Ip, "IP");
            Check.Equal(1161, c.Port, "port");
            Check.Equal(SnmpVersion.V1, c.Version, "sürüm");
            Check.Equal("yazma", c.Community, "community");
            Check.Equal(3000, c.TimeoutMs, "zaman aşımı");
            Check.Equal(0, c.LockedOutlets.Count, "kilitler kopyalanmaz");
            Check.Null(c.LastStatus, "geçmiş kopyalanmaz");
        }

        // ------------------------------------------------------------------ IP

        [Test]
        public void Ip_DogrulamaKurallari()
        {
            foreach (string ok in new[] { "18.2.2.128", "192.168.1.1", "0.0.0.0", "255.255.255.255", " 10.0.0.1 " })
                Check.True(IpAddressText.IsValidIPv4(ok), "geçerli: " + ok);
            foreach (string bad in new[] { "", "1.2.3", "1.2.3.4.5", "256.1.1.1", "01.2.3.4", "a.b.c.d", "1.2.3.-4", "18.2.2.128/24", null })
                Check.True(!IpAddressText.IsValidIPv4(bad), "geçersiz: " + bad);
            Check.Contains("boş", IpAddressText.Validate("  "), "boş mesajı");
            Check.Null(IpAddressText.Validate("18.2.2.128"), "geçerli adreste hata yok");
        }

        // ------------------------------------------------------------------ CSV

        [Test]
        public void Csv_TurkceBicimVeKacis()
        {
            var s = new PduSnapshot(16) { Name = "PDU;A", TotalCurrent = 10.126, Time = new DateTime(2026, 12, 9, 15, 0, 0) };
            s.Outlets[0].Name = "Core \"Switch\"";
            s.Outlets[0].StatusCode = 2;
            s.Outlets[0].Power = 318.4;
            s.Outlets[0].Current = 1.42;
            string csv = CsvExport.Build(new[] { s });
            string[] lines = csv.Split(new[] { Environment.NewLine }, StringSplitOptions.RemoveEmptyEntries);
            Check.Equal(CsvExport.Header, lines[0], "başlık");
            Check.Equal(18, lines.Length, "başlık + toplam + 16 çıkış");
            Check.Contains("\"PDU;A\"", lines[1], "ayırıcı içeren alan tırnaklı");
            Check.Contains("10,13", lines[1], "ondalık virgül");
            Check.Contains("\"Core \"\"Switch\"\"\"", lines[2], "tırnak kaçışı");
            Check.Contains(";Açık;1,42;", lines[2], "durum ve akım");
        }

        // ------------------------------------------------------------------ tanılama

        [Test]
        public void Tanilama_DegerlerYorumlanir()
        {
            OidMap map = OidMap.CreateDefault();
            map.Entries.First(e => e.Field == OidField.OutletCurrent).Scale = 0.01;
            var lookup = DiagnosticsViewModel.BuildLookup(map);
            string baseText = OidMap.DefaultBase;

            DiagnosticRow current = DiagnosticsViewModel.Describe(new VarBind(map.Resolve(OidField.OutletCurrent, 1), SnmpValue.FromInteger(142)), lookup, baseText, map);
            Check.Equal("{taban}.2.1.1.2.1", current.Oid, "tabana göre kısa OID");
            Check.Contains("1,42", current.Meaning, "ölçekli değer");
            Check.Contains("çıkış 1", current.Meaning, "hangi çıkış");

            DiagnosticRow status = DiagnosticsViewModel.Describe(new VarBind(map.Resolve(OidField.OutletStatus, 1), SnmpValue.FromInteger(2)), lookup, baseText, map);
            Check.Contains("Açık", status.Meaning, "durum etiketi");

            DiagnosticRow missing = DiagnosticsViewModel.Describe(new VarBind(map.Resolve(OidField.OutletStatus, 9), SnmpValue.FromException(Ber.NoSuchInstance)), lookup, baseText, map);
            Check.True(missing.IsProblem, "eksik değer işaretlenmeli");
            Check.Contains("yok", missing.Meaning, "eksik mesajı");

            DiagnosticRow unknown = DiagnosticsViewModel.Describe(new VarBind(Oid.Parse("1.3.6.1.2.1.1.1.0"), SnmpValue.FromString("ATEN")), lookup, baseText, map);
            Check.Equal("1.3.6.1.2.1.1.1.0", unknown.Oid, "taban dışı OID tam yazılır");
            Check.Equal("", unknown.Meaning, "bilinmeyen OID yorumsuz");
        }

        // ------------------------------------------------------------------ çıkış görünüm modeli

        private static OutletViewModel NewOutlet(List<string> log)
        {
            return new OutletViewModel(3,
                (o, cmd) => { log.Add("send:" + cmd); return Task.FromResult(0); },
                o => log.Add("detail"),
                o => log.Add("confirmOff"),
                o => log.Add("confirmReboot"));
        }

        [Test]
        public void Cikis_DugmeDurumlari()
        {
            var log = new List<string>();
            OutletViewModel o = NewOutlet(log);
            o.IsConnected = true;
            o.Update(new OutletReading(3) { Name = "SRV-WEB01", StatusCode = 2, Power = 241, Current = 1.08 }, true);
            Check.Equal("Kapat", o.PowerButtonText, "açık çıkışta Kapat");
            Check.True(o.CanTurnOff && !o.CanTurnOn, "yalnız kapatılabilir");
            o.PowerCommand.Execute(null);
            Check.Equal("confirmOff", log.Last(), "kapatma onay ister");

            o.Update(new OutletReading(3) { StatusCode = 1 }, true);
            Check.Equal("Aç", o.PowerButtonText, "kapalı çıkışta Aç");
            Check.True(o.PowerButtonIsPrimary, "Aç vurgulu");
            Check.Equal("SRV-WEB01", o.Name, "ad okunamazsa eskisi kalır");

            o.IsLocked = true;
            Check.Equal("Kilitli", o.PowerButtonText, "kilitli");
            Check.True(!o.PowerCommand.CanExecute(null), "kilitliyken komut kapalı");

            o.IsLocked = false;
            o.IsConnected = false;
            Check.True(!o.TurnOnCommand.CanExecute(null), "bağlı değilken komut kapalı");

            o.IsConnected = true;
            o.Update(new OutletReading(3) { StatusCode = 5 }, true);
            Check.True(!o.CanToggle, "arızada kontrol yok");
            Check.Equal("Arıza", o.StatusText, "arıza etiketi");
        }

        [Test]
        public void Cikis_GrafikGecmisiSinirli()
        {
            OutletViewModel o = NewOutlet(new List<string>());
            for (int i = 0; i < 50; i++) o.Update(new OutletReading(3) { StatusCode = 2, Power = i }, true);
            Check.Equal(OutletViewModel.HistoryLength, o.History.Length, "en çok 30 nokta");
            Check.Equal(49.0, o.History.Last(), "son nokta en yeni");
            o.Update(new OutletReading(3) { StatusCode = 2, Power = 1000 }, false);
            Check.Equal(49.0, o.History.Last(), "detay okuması grafiğe eklenmez");
            Check.Equal("1.000", o.PowerText, "Türkçe binlik ayırıcı");
            Check.Equal(o.History.Length, o.HistoryTimes.Length, "her noktanın okunma zamanı var");
            Check.True(o.HistoryTimes.Last() >= o.HistoryTimes.First(), "zamanlar eskiden yeniye");
        }

        [Test]
        public void Grafik_EnYakinNokta()
        {
            // 30 nokta, 290 px: noktalar 10 px arayla
            Check.Equal(0, Salter.Views.Sparkline.NearestIndex(-20, 290, 30), "solun dışı ilk nokta");
            Check.Equal(0, Salter.Views.Sparkline.NearestIndex(4, 290, 30), "ilk noktaya yakın");
            Check.Equal(1, Salter.Views.Sparkline.NearestIndex(6, 290, 30), "ikinci noktaya yakın");
            Check.Equal(15, Salter.Views.Sparkline.NearestIndex(150, 290, 30), "ortadaki nokta");
            Check.Equal(29, Salter.Views.Sparkline.NearestIndex(400, 290, 30), "sağın dışı son nokta");
        }
    }
}
