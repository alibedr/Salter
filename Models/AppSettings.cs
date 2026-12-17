using System;
using System.Collections.Generic;
using System.Xml.Serialization;
using Salter.Snmp;

namespace Salter.Models
{
    /// <summary>Kalıcı kullanıcı ayarları (%APPDATA%\Salter\ayarlar.xml).</summary>
    [XmlRoot("SalterAyarlari")]
    public sealed class AppSettings
    {
        public const int OutletCount = 16;

        public AppSettings()
        {
            Theme = "dark";
            Devices = new List<DeviceSettings>();
            Oids = OidMap.CreateDefault();
            OnValue = 2;
            OffValue = 1;
            RebootValue = 0;
            WarnCurrentA = 16;
            ChunkSize = 20;
            DetailPollMs = 1000;
        }

        /// <summary>"dark" ya da "light".</summary>
        public string Theme { get; set; }

        /// <summary>Son seçilen cihazın sırası (Devices içinde).</summary>
        public int LastDevice { get; set; }

        public List<DeviceSettings> Devices { get; set; }

        public OidMap Oids { get; set; }

        /// <summary>Açmak için durum OID'ine yazılan değer.</summary>
        public int OnValue { get; set; }

        /// <summary>Kapatmak için durum OID'ine yazılan değer.</summary>
        public int OffValue { get; set; }

        /// <summary>Yeniden başlatmak için yazılan değer; 0 = cihazda doğrulanmadı, düğme kapalı.</summary>
        public int RebootValue { get; set; }

        /// <summary>Toplam akım bu değeri aşınca uyarı verilir (A).</summary>
        public double WarnCurrentA { get; set; }

        /// <summary>Tek GET isteğindeki en çok OID sayısı (cihazın paket sınırına takılmamak için).</summary>
        public int ChunkSize { get; set; }

        /// <summary>Detay paneli açıkken o çıkışın okunma aralığı (ms).</summary>
        public int DetailPollMs { get; set; }
    }

    /// <summary>Bir PDU'nun bağlantı ayarları.</summary>
    public sealed class DeviceSettings
    {
        public const string DefaultCommunity = "administrator";

        public DeviceSettings()
        {
            Name = "PDU";
            Ip = "18.2.2.128";
            Port = 161;
            Version = SnmpVersion.V2c;
            TimeoutMs = 2000;
            Retries = 1;
            PollMs = 2000;
            LockedOutlets = new List<int>();
            Community = DefaultCommunity;
        }

        public string Name { get; set; }
        public string Ip { get; set; }
        public int Port { get; set; }
        public SnmpVersion Version { get; set; }
        public int TimeoutMs { get; set; }
        public int Retries { get; set; }
        public int PollMs { get; set; }

        /// <summary>Son bağlantı denemesinin sonucu: "ok", "bad" ya da null (hiç denenmedi). Cihaz listesinde gösterilir.</summary>
        public string LastStatus { get; set; }

        /// <summary>Son bağlantı denemesinin zamanı (LastStatus null ise anlamsız).</summary>
        public DateTime LastTime { get; set; }

        /// <summary>Bağlantı ayarları aynı, adı / IP'si / kilitleri farklı yeni bir cihaz için kopya.</summary>
        public DeviceSettings CloneConnection(string name, string ip)
        {
            return new DeviceSettings
            {
                Name = name,
                Ip = ip,
                Port = Port,
                Version = Version,
                TimeoutMs = TimeoutMs,
                Retries = Retries,
                PollMs = PollMs,
                Community = Community
            };
        }

        /// <summary>Arayüzden açılıp kapatılamayan çıkış numaraları (kritik cihazlar).</summary>
        public List<int> LockedOutlets { get; set; }

        /// <summary>Community adı; dosyaya DPAPI ile şifreli yazılır (<see cref="CommunityProtected"/>).</summary>
        [XmlIgnore]
        public string Community { get; set; }

        /// <summary>Dosyadaki şifreli community (yalnız bu Windows kullanıcısı çözebilir).</summary>
        public string CommunityProtected { get; set; }

        public SnmpTarget ToTarget()
        {
            var target = new SnmpTarget();
            target.Host = Ip;
            target.Port = Port;
            target.Community = Community ?? "";
            target.Version = Version;
            target.TimeoutMs = TimeoutMs;
            target.Retries = Retries;
            return target;
        }
    }
}
