using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using Salter.Models;
using Salter.Services;
using Salter.Snmp;

namespace Salter.ViewModels
{
    /// <summary>OID haritasının düzenlenebilir satırı.</summary>
    public sealed class OidRowViewModel : ObservableObject
    {
        private string _template;
        private string _scale;

        public OidRowViewModel(OidEntry entry)
        {
            Field = entry.Field;
            _template = entry.Template;
            _scale = entry.Scale.ToString("G", CultureInfo.InvariantCulture);
        }

        public OidField Field { get; private set; }
        public string Label { get { return OidMap.FieldLabel(Field); } }
        public string Template { get { return _template; } set { Set(ref _template, value); } }
        public string Scale { get { return _scale; } set { Set(ref _scale, value); } }
    }

    /// <summary>Durum tablosunun düzenlenebilir satırı.</summary>
    public sealed class StatusOidRowViewModel : ObservableObject
    {
        private string _template;

        public StatusOidRowViewModel(int outlet, string template)
        {
            Outlet = outlet;
            _template = template;
        }

        public int Outlet { get; private set; }
        public string Label { get { return "Çıkış " + Outlet.ToString("00", CultureInfo.InvariantCulture); } }
        public string Template { get { return _template; } set { Set(ref _template, value); } }
    }

    public sealed class LockItemViewModel : ObservableObject
    {
        private bool _isLocked;

        public LockItemViewModel(int number, bool isLocked)
        {
            Number = number;
            _isLocked = isLocked;
        }

        public int Number { get; private set; }
        public string Label { get { return Number.ToString("00", CultureInfo.InvariantCulture); } }
        public bool IsLocked { get { return _isLocked; } set { Set(ref _isLocked, value); } }
    }

    /// <summary>
    /// Ayarlar sayfası: seçili cihazın bağlantı ayarları, kilitli çıkışlar, OID haritası ve kontrol değerleri.
    /// Alanlar metin olarak düzenlenir, "Kaydet"te denetlenip ayarlara yazılır.
    /// </summary>
    public sealed class SettingsViewModel : ObservableObject
    {
        private readonly MainViewModel _main;
        private string _name;
        private string _ip;
        private string _port;
        private string _community;
        private bool _isV1;
        private string _timeoutMs;
        private string _retries;
        private string _pollMs;
        private string _base;
        private string _onValue;
        private string _offValue;
        private string _rebootValue;
        private string _warnCurrent;
        private string _chunkSize;
        private string _detailPollMs;
        private string _errors;

        public SettingsViewModel(MainViewModel main)
        {
            _main = main;
            Locks = new ObservableCollection<LockItemViewModel>();
            OidRows = new ObservableCollection<OidRowViewModel>();
            StatusRows = new ObservableCollection<StatusOidRowViewModel>();
            SaveCommand = new RelayCommand(Save);
            RevertCommand = new RelayCommand(() => { Load(); _main.ShowToast("Değişiklikler geri alındı.", false); });
            DefaultOidsCommand = new RelayCommand(DefaultOids);
            AddDeviceCommand = new RelayCommand(AddDevice);
            RemoveDeviceCommand = new RelayCommand(RemoveDevice, () => !IsSimulator && _main.AppSettings.Devices.Count > 1);
            OpenLogFolderCommand = new RelayCommand(OpenLogFolder);
        }

        private DeviceSettings Device { get { return _main.SelectedDevice == null ? null : _main.SelectedDevice.Settings; } }

        public bool IsSimulator { get { return _main.IsSimulatorSelected; } }
        public bool IsDeviceEditable { get { return !IsSimulator; } }

        public string Name { get { return _name; } set { Set(ref _name, value); } }
        public string Ip { get { return _ip; } set { Set(ref _ip, value); } }
        public string Port { get { return _port; } set { Set(ref _port, value); } }
        public string Community { get { return _community; } set { Set(ref _community, value); } }
        public bool IsV1 { get { return _isV1; } set { if (Set(ref _isV1, value)) Raise("IsV2c"); } }
        public bool IsV2c { get { return !_isV1; } set { IsV1 = !value; } }
        public string TimeoutMs { get { return _timeoutMs; } set { Set(ref _timeoutMs, value); } }
        public string Retries { get { return _retries; } set { Set(ref _retries, value); } }
        public string PollMs { get { return _pollMs; } set { Set(ref _pollMs, value); } }

        public ObservableCollection<LockItemViewModel> Locks { get; private set; }

        public string Base { get { return _base; } set { Set(ref _base, value); } }
        public ObservableCollection<OidRowViewModel> OidRows { get; private set; }

        /// <summary>Çıkış başına durum / kontrol OID'leri (16 satır).</summary>
        public ObservableCollection<StatusOidRowViewModel> StatusRows { get; private set; }

        public string OnValue { get { return _onValue; } set { Set(ref _onValue, value); } }
        public string OffValue { get { return _offValue; } set { Set(ref _offValue, value); } }
        public string RebootValue { get { return _rebootValue; } set { Set(ref _rebootValue, value); } }
        public string WarnCurrent { get { return _warnCurrent; } set { Set(ref _warnCurrent, value); } }
        public string ChunkSize { get { return _chunkSize; } set { Set(ref _chunkSize, value); } }
        public string DetailPollMs { get { return _detailPollMs; } set { Set(ref _detailPollMs, value); } }

        /// <summary>Son kaydetmedeki doğrulama hataları (satır satır).</summary>
        public string Errors { get { return _errors; } private set { if (Set(ref _errors, value)) Raise("HasErrors"); } }
        public bool HasErrors { get { return !string.IsNullOrEmpty(_errors); } }

        public string SettingsFile { get { return SettingsStore.DefaultPath; } }
        public string LogFolder { get { return Log.Folder; } }

        public RelayCommand SaveCommand { get; private set; }
        public RelayCommand RevertCommand { get; private set; }
        public RelayCommand DefaultOidsCommand { get; private set; }
        public RelayCommand AddDeviceCommand { get; private set; }
        public RelayCommand RemoveDeviceCommand { get; private set; }
        public RelayCommand OpenLogFolderCommand { get; private set; }

        /// <summary>Alanları kayıtlı ayarlardan doldurur (kaydedilmemiş değişiklikler atılır).</summary>
        public void Load()
        {
            DeviceSettings d = Device;
            AppSettings s = _main.AppSettings;
            if (d != null)
            {
                Name = d.Name;
                Ip = d.Ip;
                Port = Str(d.Port);
                Community = d.Community;
                IsV1 = d.Version == SnmpVersion.V1;
                TimeoutMs = Str(d.TimeoutMs);
                Retries = Str(d.Retries);
                PollMs = Str(d.PollMs);
                Locks.Clear();
                for (int n = 1; n <= AppSettings.OutletCount; n++) Locks.Add(new LockItemViewModel(n, d.LockedOutlets.Contains(n)));
            }
            Base = s.Oids.Base;
            OidRows.Clear();
            foreach (OidField field in Enum.GetValues(typeof(OidField)))
                if (field != OidField.OutletStatus) OidRows.Add(new OidRowViewModel(s.Oids.Get(field)));
            LoadStatusRows(s.Oids);
            OnValue = Str(s.OnValue);
            OffValue = Str(s.OffValue);
            RebootValue = Str(s.RebootValue);
            WarnCurrent = s.WarnCurrentA.ToString("G", Fmt.Tr);
            ChunkSize = Str(s.ChunkSize);
            DetailPollMs = Str(s.DetailPollMs);
            Errors = null;
            Raise("IsSimulator", "IsDeviceEditable");
            RemoveDeviceCommand.RaiseCanExecuteChanged();
        }

        private void Save()
        {
            var errors = new List<string>();
            DeviceSettings d = Device;
            AppSettings s = _main.AppSettings;

            // Önce her şeyi denetle, sonra yaz: yarım kayıt olmasın
            int port = 0, timeout = 0, retries = 0, poll = 0;
            if (!IsSimulator)
            {
                if (string.IsNullOrWhiteSpace(Name)) errors.Add("Cihaz adı boş olamaz.");
                string ipError = IpAddressText.Validate(Ip);
                if (ipError != null) errors.Add(ipError);
                port = ParseInt(Port, 1, 65535, "Port", errors);
                timeout = ParseInt(TimeoutMs, 200, 30000, "Zaman aşımı", errors);
                retries = ParseInt(Retries, 0, 5, "Tekrar sayısı", errors);
                poll = ParseInt(PollMs, 1000, 60000, "Yoklama aralığı", errors);
                if (string.IsNullOrEmpty(Community)) errors.Add("Community adı boş olamaz.");
            }
            int on = ParseInt(OnValue, int.MinValue, int.MaxValue, "Açma değeri", errors);
            int off = ParseInt(OffValue, int.MinValue, int.MaxValue, "Kapatma değeri", errors);
            int reboot = ParseInt(RebootValue, 0, int.MaxValue, "Yeniden başlatma değeri", errors);
            if (on == off) errors.Add("Açma ve kapatma değerleri aynı olamaz.");
            double warn = ParseDouble(WarnCurrent, 0.1, 1000, "Akım uyarı eşiği", errors);
            int chunk = ParseInt(ChunkSize, 1, 60, "İstek başına OID", errors);
            int detail = ParseInt(DetailPollMs, 500, 10000, "Detay yenileme", errors);

            var map = new OidMap { Base = (Base ?? "").Trim(), Version = OidMap.CurrentVersion };
            foreach (var row in OidRows)
            {
                double scale = ParseDouble(row.Scale, -1e9, 1e9, row.Label + " ölçeği", errors);
                map.Entries.Add(new OidEntry(row.Field, (row.Template ?? "").Trim(), scale == 0 ? 1 : scale));
            }
            // Durum şablonu (tabloda olmayan çıkışlar için yedek) sayfada gösterilmez, olduğu gibi korunur
            OidEntry statusEntry = s.Oids.Get(OidField.OutletStatus);
            map.Entries.Add(new OidEntry(OidField.OutletStatus, statusEntry.Template, statusEntry.Scale));
            foreach (var row in StatusRows)
            {
                string template = (row.Template ?? "").Trim();
                if (template.Length == 0) errors.Add(row.Label + " durum OID'i boş olamaz.");
                map.StatusTable.Add(new OutletOid(row.Outlet, template));
            }
            if (errors.Count == 0) errors.AddRange(map.Validate(AppSettings.OutletCount));

            if (errors.Count > 0)
            {
                Errors = string.Join(Environment.NewLine, errors);
                _main.ShowToast("Ayarlar kaydedilmedi: " + errors.Count + " sorun var.", true);
                return;
            }

            if (!IsSimulator && d != null)
            {
                d.Name = Name.Trim();
                d.Ip = Ip.Trim();
                d.Port = port;
                d.Community = Community;
                d.Version = IsV1 ? SnmpVersion.V1 : SnmpVersion.V2c;
                d.TimeoutMs = timeout;
                d.Retries = retries;
                d.PollMs = poll;
            }
            if (d != null) d.LockedOutlets = Locks.Where(l => l.IsLocked).Select(l => l.Number).ToList();
            s.Oids = map;
            s.OnValue = on;
            s.OffValue = off;
            s.RebootValue = reboot;
            s.WarnCurrentA = warn;
            s.ChunkSize = chunk;
            s.DetailPollMs = detail;
            Errors = null;
            _main.SaveSettings();
            _main.RefreshDeviceList(_main.SelectedDevice);
            _main.OnSettingsChanged(false); // RefreshDeviceList bağlıysa zaten yeniden bağlanır
            _main.ShowToast("Ayarlar kaydedildi.", false);
            Log.Info("Ayarlar kaydedildi");
        }

        private void LoadStatusRows(OidMap map)
        {
            StatusRows.Clear();
            for (int n = 1; n <= AppSettings.OutletCount; n++)
            {
                OutletOid row = map.StatusRow(n);
                StatusRows.Add(new StatusOidRowViewModel(n, row != null ? row.Template : map.Get(OidField.OutletStatus).Template));
            }
        }

        private void DefaultOids()
        {
            Base = OidMap.DefaultBase;
            OidRows.Clear();
            foreach (var entry in OidMap.DefaultEntries())
                if (entry.Field != OidField.OutletStatus) OidRows.Add(new OidRowViewModel(entry));
            LoadStatusRows(OidMap.CreateDefault());
            _main.ShowToast("Varsayılan OID'ler yüklendi; kalıcı olması için Kaydet'e basın.", false);
        }

        private void AddDevice()
        {
            var device = new DeviceSettings { Name = "PDU " + (_main.AppSettings.Devices.Count + 1) };
            _main.AppSettings.Devices.Add(device);
            _main.SaveSettings();
            _main.RefreshDeviceList(new DeviceItem(device, false));
            Load();
            _main.ShowToast("Yeni cihaz eklendi; IP adresini girip kaydedin.", false);
        }

        private void RemoveDevice()
        {
            DeviceSettings d = Device;
            if (d == null || IsSimulator || _main.AppSettings.Devices.Count <= 1) return;
            _main.AskConfirm("Cihaz silinsin mi?", "\"" + d.Name + "\" (" + d.Ip + ") cihaz listesinden kaldırılacak.", "Evet, sil", () =>
            {
                _main.AppSettings.Devices.Remove(d);
                _main.AppSettings.LastDevice = 0;
                _main.SaveSettings();
                _main.RefreshDeviceList(null);
                Load();
                _main.ShowToast("Cihaz silindi.", false);
                return System.Threading.Tasks.Task.FromResult(0);
            });
        }

        private void OpenLogFolder()
        {
            try
            {
                System.IO.Directory.CreateDirectory(Log.Folder);
                System.Diagnostics.Process.Start(Log.Folder);
            }
            catch (Exception ex)
            {
                _main.ShowToast("Klasör açılamadı: " + ex.Message, true);
            }
        }

        private static string Str(int value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }

        internal static int ParseInt(string text, int min, int max, string what, List<string> errors)
        {
            int value;
            if (!int.TryParse((text ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
            {
                errors.Add(what + ": tamsayı olmalı.");
                return 0;
            }
            if (value < min || value > max)
            {
                errors.Add(what + ": " + min + " ile " + max + " arasında olmalı.");
                return 0;
            }
            return value;
        }

        /// <summary>Hem "0,01" hem "0.01" kabul edilir.</summary>
        internal static double ParseDouble(string text, double min, double max, string what, List<string> errors)
        {
            double value;
            string normalized = (text ?? "").Trim().Replace(',', '.');
            if (!double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
            {
                errors.Add(what + ": sayı olmalı (ör. 0,01).");
                return 0;
            }
            if (value < min || value > max)
            {
                errors.Add(what + ": aralık dışı.");
                return 0;
            }
            return value;
        }
    }
}
