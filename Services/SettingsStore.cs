using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Serialization;
using Salter.Models;

namespace Salter.Services
{
    /// <summary>Ayarları XML dosyasına yazar / okur. Bozuk dosya yedeklenir ve varsayılanlarla devam edilir.</summary>
    public sealed class SettingsStore
    {
        private readonly string _path;

        public SettingsStore(string path)
        {
            _path = path;
        }

        public static string DefaultPath { get { return Path.Combine(AppPaths.DataFolder, "ayarlar.xml"); } }

        public string FilePath { get { return _path; } }

        /// <summary>Son yüklemede dosya bozuk çıktıysa yedeğin yolu (kullanıcıya bildirmek için).</summary>
        public string CorruptBackupPath { get; private set; }

        public AppSettings Load()
        {
            CorruptBackupPath = null;
            AppSettings settings = null;
            if (File.Exists(_path))
            {
                try
                {
                    var serializer = new XmlSerializer(typeof(AppSettings));
                    using (var stream = File.OpenRead(_path))
                        settings = (AppSettings)serializer.Deserialize(stream);
                }
                catch (Exception ex)
                {
                    if (!(ex is InvalidOperationException) && !(ex is XmlException) && !(ex is IOException)) throw;
                    Log.Warn("Ayar dosyası okunamadı, varsayılanlarla devam ediliyor: " + _path, ex);
                    CorruptBackupPath = BackupCorrupt();
                    settings = null;
                }
            }
            if (settings == null) settings = new AppSettings();
            Normalize(settings);
            foreach (var device in settings.Devices)
            {
                string community = CommunityProtector.Unprotect(device.CommunityProtected);
                device.Community = community ?? DeviceSettings.DefaultCommunity;
            }
            return settings;
        }

        public void Save(AppSettings settings)
        {
            Normalize(settings);
            foreach (var device in settings.Devices)
                device.CommunityProtected = CommunityProtector.Protect(device.Community ?? "");

            string folder = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
            string temp = _path + ".tmp";
            var serializer = new XmlSerializer(typeof(AppSettings));
            var xmlSettings = new XmlWriterSettings { Indent = true, Encoding = new UTF8Encoding(false) };
            using (var writer = XmlWriter.Create(temp, xmlSettings))
                serializer.Serialize(writer, settings);
            if (File.Exists(_path)) File.Replace(temp, _path, null);
            else File.Move(temp, _path);
        }

        private string BackupCorrupt()
        {
            try
            {
                string backup = Path.Combine(Path.GetDirectoryName(_path) ?? "", "ayarlar.bozuk.xml");
                File.Copy(_path, backup, true);
                return backup;
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        /// <summary>Eksik / aralık dışı değerleri düzeltir; eski dosyalarda olmayan OID alanlarını ekler.</summary>
        internal static void Normalize(AppSettings s)
        {
            if (s.Theme != "light") s.Theme = "dark";
            if (s.Devices == null) s.Devices = new List<DeviceSettings>();
            if (s.Devices.Count == 0) s.Devices.Add(new DeviceSettings());
            foreach (var d in s.Devices)
            {
                if (string.IsNullOrWhiteSpace(d.Name)) d.Name = "PDU";
                if (d.Ip == null) d.Ip = "";
                d.Ip = d.Ip.Trim();
                d.Port = Clamp(d.Port, 1, 65535, 161);
                d.TimeoutMs = Clamp(d.TimeoutMs, 200, 30000, 2000);
                d.Retries = Math.Max(0, Math.Min(5, d.Retries));
                d.PollMs = Clamp(d.PollMs, 1000, 60000, 2000);
                if (d.LockedOutlets == null) d.LockedOutlets = new List<int>();
                d.LockedOutlets = d.LockedOutlets.Where(n => n >= 1 && n <= AppSettings.OutletCount).Distinct().OrderBy(n => n).ToList();
            }
            if (s.LastDevice < 0 || s.LastDevice >= s.Devices.Count) s.LastDevice = 0;

            if (s.Oids == null) s.Oids = OidMap.CreateDefault();
            if (string.IsNullOrWhiteSpace(s.Oids.Base)) s.Oids.Base = OidMap.DefaultBase;
            if (s.Oids.Entries == null) s.Oids.Entries = new List<OidEntry>();
            // Dosyada hiç şablon yoksa (yeni ya da çok eski dosya) varsayılanlarla en güncel sürümdür
            if (s.Oids.Entries.Count == 0) s.Oids.Version = OidMap.CurrentVersion;
            s.Oids.Entries = s.Oids.Entries.Where(e => e != null).GroupBy(e => e.Field).Select(g => g.First()).ToList();
            foreach (var def in OidMap.DefaultEntries())
                if (!s.Oids.Entries.Any(e => e.Field == def.Field)) s.Oids.Entries.Add(def);
            foreach (var e in s.Oids.Entries)
            {
                if (e.Template == null) e.Template = "";
                // Boş şablon = okunmaz; yalnız durum şablonu (tablonun yedeği) boş bırakılamaz
                if (e.Field == OidField.OutletStatus && string.IsNullOrWhiteSpace(e.Template))
                    e.Template = OidMap.DefaultEntries().First(x => x.Field == e.Field).Template;
                if (e.Scale == 0 || double.IsNaN(e.Scale) || double.IsInfinity(e.Scale)) e.Scale = 1;
            }
            s.Oids.Entries = s.Oids.Entries.OrderBy(e => e.Field).ToList();
            if (s.Oids.Migrate()) Log.Info("OID haritası sürüm " + OidMap.CurrentVersion + " varsayılanlarına taşındı");

            // Durum tablosu: eski dosyalarda yok; eksik çıkışlar varsayılan tablodan tamamlanır
            if (s.Oids.StatusTable == null) s.Oids.StatusTable = new List<OutletOid>();
            s.Oids.StatusTable = s.Oids.StatusTable
                .Where(r => r != null && r.Outlet >= 1 && r.Outlet <= AppSettings.OutletCount && !string.IsNullOrWhiteSpace(r.Template))
                .GroupBy(r => r.Outlet).Select(g => g.First()).ToList();
            foreach (var def in OidMap.DefaultStatusTable())
                if (!s.Oids.StatusTable.Any(r => r.Outlet == def.Outlet)) s.Oids.StatusTable.Add(def);
            s.Oids.StatusTable = s.Oids.StatusTable.OrderBy(r => r.Outlet).ToList();

            s.ChunkSize = Clamp(s.ChunkSize, 1, 60, 20);
            s.DetailPollMs = Clamp(s.DetailPollMs, 500, 10000, 1000);
            if (s.WarnCurrentA <= 0 || double.IsNaN(s.WarnCurrentA)) s.WarnCurrentA = 16;
        }

        private static int Clamp(int value, int min, int max, int fallback)
        {
            if (value == 0) return fallback;
            return Math.Max(min, Math.Min(max, value));
        }
    }

    /// <summary>Community adını Windows DPAPI ile (bu kullanıcıya bağlı) şifreler.</summary>
    public static class CommunityProtector
    {
        private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("Salter.Community");

        public static string Protect(string plain)
        {
            byte[] data = ProtectedData.Protect(Encoding.UTF8.GetBytes(plain ?? ""), Entropy, DataProtectionScope.CurrentUser);
            return Convert.ToBase64String(data);
        }

        /// <summary>Çözülemezse (başka kullanıcı / makine, bozuk veri) null.</summary>
        public static string Unprotect(string protectedText)
        {
            if (string.IsNullOrEmpty(protectedText)) return null;
            try
            {
                byte[] data = ProtectedData.Unprotect(Convert.FromBase64String(protectedText), Entropy, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(data);
            }
            catch (FormatException) { return null; }
            catch (CryptographicException) { return null; }
        }
    }
}
