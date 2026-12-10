using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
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

    /// <summary>Cihaz formundaki kilit kutusu: numara ve (açık cihazsa) cihazdan okunan çıkış adı.</summary>
    public sealed class LockItemViewModel : ObservableObject
    {
        private bool _isLocked;

        public LockItemViewModel(int number, bool isLocked, string name)
        {
            Number = number;
            _isLocked = isLocked;
            Name = name ?? "";
        }

        public int Number { get; private set; }
        public string Label { get { return Number.ToString("00", CultureInfo.InvariantCulture); } }
        public string Name { get; private set; }
        public bool IsLocked { get { return _isLocked; } set { Set(ref _isLocked, value); } }
    }

    /// <summary>Cihaz listesinin bir satırı.</summary>
    public sealed class DeviceRowViewModel : ObservableObject
    {
        private bool _isActive;
        private string _statusText;
        private StatusTone _statusTone;

        public DeviceRowViewModel(DeviceSettings settings, Action<DeviceRowViewModel> connect, Action<DeviceRowViewModel> remove)
        {
            Settings = settings;
            ConnectCommand = new RelayCommand(() => connect(this), () => !_isActive);
            RemoveCommand = new RelayCommand(() => remove(this));
        }

        public DeviceSettings Settings { get; private set; }
        public string Name { get { return Settings.Name; } }
        public string Ip { get { return Settings.Ip; } }

        public string Detail
        {
            get
            {
                int locks = Settings.LockedOutlets.Count;
                return "SNMP " + (Settings.Version == SnmpVersion.V1 ? "v1" : "v2c") + " · "
                    + (locks == 0 ? "kilit yok" : locks + " kilitli çıkış");
            }
        }

        /// <summary>Üst çubukta seçili (açık) cihaz.</summary>
        public bool IsActive { get { return _isActive; } }
        public string StatusText { get { return _statusText; } }
        public StatusTone StatusTone { get { return _statusTone; } }
        public string ConnectText { get { return _isActive ? "Açık" : "Bağlan"; } }

        public RelayCommand ConnectCommand { get; private set; }
        public RelayCommand RemoveCommand { get; private set; }

        public void Refresh(bool isActive, ConnectionState state)
        {
            _isActive = isActive;
            if (isActive && state == ConnectionState.Connected) { _statusText = "Bağlı · şu an açık"; _statusTone = StatusTone.On; }
            else if (isActive && state == ConnectionState.Connecting) { _statusText = "Bağlanıyor…"; _statusTone = StatusTone.Warn; }
            else if (Settings.LastStatus == "ok") { _statusText = "Bağlandı · " + When(Settings.LastTime); _statusTone = StatusTone.On; }
            else if (Settings.LastStatus == "bad") { _statusText = "Ulaşılamadı · " + When(Settings.LastTime); _statusTone = StatusTone.Bad; }
            else { _statusText = "Henüz denenmedi"; _statusTone = StatusTone.Off; }
            Raise("Name", "Ip", "Detail", "IsActive", "StatusText", "StatusTone", "ConnectText");
            ConnectCommand.RaiseCanExecuteChanged();
        }

        internal static string When(DateTime time)
        {
            DateTime today = DateTime.Today;
            if (time.Date == today) return "bugün " + time.ToString("HH:mm", Fmt.Tr);
            if (time.Date == today.AddDays(-1)) return "dün " + time.ToString("HH:mm", Fmt.Tr);
            return time.ToString("dd.MM.yyyy HH:mm", Fmt.Tr);
        }
    }

    /// <summary>
    /// Ayarlar sayfası, üç sekme:
    /// Cihazlar (liste + seçili / yeni cihazın formu, kendi Kaydet'i),
    /// OID haritası ve Genel (kontrol değerleri, eşikler; alttaki ortak Kaydet).
    /// Alanlar metin olarak düzenlenir, kaydederken denetlenip ayarlara yazılır.
    /// </summary>
    public sealed class SettingsViewModel : ObservableObject
    {
        private const string TestHint = "Kaydetmeden önce cihaza ulaşılıp ulaşılmadığını dener.";

        private readonly MainViewModel _main;
        private string _tab = "devices";

        // cihaz formu
        private DeviceRowViewModel _selectedRow;
        private bool _isNew;
        private string _name;
        private string _ip;
        private string _port;
        private string _community;
        private bool _isV1;
        private string _timeoutMs;
        private string _retries;
        private string _pollMs;
        private string _deviceErrors;
        private string _testText = TestHint;
        private StatusTone _testTone = StatusTone.Off;
        private bool _isTesting;

        // genel ayarlar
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
            Rows = new ObservableCollection<DeviceRowViewModel>();
            Locks = new ObservableCollection<LockItemViewModel>();
            OidRows = new ObservableCollection<OidRowViewModel>();
            StatusRows = new ObservableCollection<StatusOidRowViewModel>();

            NewDeviceCommand = new RelayCommand(StartNewDevice);
            SaveDeviceCommand = new RelayCommand(SaveDevice);
            CancelDeviceCommand = new RelayCommand(CancelDevice);
            TestCommand = new AsyncCommand(TestAsync, () => !_isTesting);

            SaveCommand = new RelayCommand(SaveGlobal);
            RevertCommand = new RelayCommand(() => { LoadGlobal(); _main.ShowToast("Değişiklikler geri alındı.", false); });
            DefaultOidsCommand = new RelayCommand(DefaultOids);
            OpenLogFolderCommand = new RelayCommand(OpenLogFolder);
        }

        // ---------------------------------------------------------------- sekmeler

        public bool IsDevicesTab { get { return _tab == "devices"; } set { if (value) SetTab("devices"); } }
        public bool IsOidsTab { get { return _tab == "oids"; } set { if (value) SetTab("oids"); } }
        public bool IsGeneralTab { get { return _tab == "general"; } set { if (value) SetTab("general"); } }

        /// <summary>Alttaki ortak Kaydet çubuğu yalnız OID ve Genel sekmelerinde.</summary>
        public bool ShowGlobalSave { get { return _tab != "devices"; } }

        private void SetTab(string tab)
        {
            if (_tab == tab) return;
            _tab = tab;
            Raise("IsDevicesTab", "IsOidsTab", "IsGeneralTab", "ShowGlobalSave");
        }

        // ---------------------------------------------------------------- cihaz listesi

        public ObservableCollection<DeviceRowViewModel> Rows { get; private set; }

        public string RowsTitle { get { return "Cihazlar (" + Rows.Count + ")"; } }

        public DeviceRowViewModel SelectedRow
        {
            get { return _selectedRow; }
            set
            {
                if (value == null || (value == _selectedRow && !_isNew)) return;
                _selectedRow = value;
                _isNew = false;
                LoadForm();
                Raise("SelectedRow");
            }
        }

        /// <summary>Satırların durumunu (açık cihaz, son bağlantı) günceller; formu değiştirmez.</summary>
        internal void RefreshRows()
        {
            DeviceSettings active = _main.SelectedDevice == null ? null : _main.SelectedDevice.Settings;
            foreach (var row in Rows) row.Refresh(row.Settings == active, _main.State);
        }

        private void RebuildRows(DeviceSettings select)
        {
            Rows.Clear();
            foreach (var d in _main.AppSettings.Devices) Rows.Add(new DeviceRowViewModel(d, ConnectRow, RemoveRow));
            RefreshRows();
            Raise("RowsTitle");
            DeviceRowViewModel match = select == null ? null : Rows.FirstOrDefault(r => r.Settings == select);
            if (match == null && _main.SelectedDevice != null) match = Rows.FirstOrDefault(r => r.Settings == _main.SelectedDevice.Settings);
            _selectedRow = match ?? Rows.FirstOrDefault();
            Raise("SelectedRow");
        }

        private void ConnectRow(DeviceRowViewModel row)
        {
            _main.ConnectDevice(row.Settings);
            RefreshRows();
        }

        private void RemoveRow(DeviceRowViewModel row)
        {
            if (_main.AppSettings.Devices.Count <= 1)
            {
                _main.ShowToast("Son cihaz silinemez; önce yeni bir cihaz ekleyin.", true);
                return;
            }
            DeviceSettings d = row.Settings;
            _main.AskConfirm("Cihaz silinsin mi?",
                "\"" + d.Name + "\" (" + d.Ip + ") listeden kaldırılacak. Cihazın kendisine hiçbir şey yapılmaz; yalnız Şalter'deki kaydı silinir.",
                "Evet, sil", () =>
                {
                    _main.RemoveDevice(d);
                    RebuildRows(null);
                    LoadForm();
                    _main.ShowToast("Silindi: " + d.Name, false);
                    return Task.FromResult(0);
                });
        }

        // ---------------------------------------------------------------- cihaz formu

        public bool IsNewDevice { get { return _isNew; } }
        public string FormModeLabel { get { return _isNew ? "YENİ CİHAZ" : "SEÇİLİ CİHAZ"; } }
        public string FormTitle { get { return _isNew ? "Cihaz ekle" : (_selectedRow == null ? "" : _selectedRow.Name); } }
        public string SaveDeviceText { get { return _isNew ? "Ekle" : "Kaydet"; } }

        public string Name { get { return _name; } set { Set(ref _name, value); } }
        public string Ip { get { return _ip; } set { Set(ref _ip, value); } }
        public string Port { get { return _port; } set { if (Set(ref _port, value)) Raise("AdvancedSummary"); } }
        public string Community { get { return _community; } set { Set(ref _community, value); } }
        public bool IsV1 { get { return _isV1; } set { if (Set(ref _isV1, value)) Raise("IsV2c"); } }
        public bool IsV2c { get { return !_isV1; } set { IsV1 = !value; } }
        public string TimeoutMs { get { return _timeoutMs; } set { if (Set(ref _timeoutMs, value)) Raise("AdvancedSummary"); } }
        public string Retries { get { return _retries; } set { if (Set(ref _retries, value)) Raise("AdvancedSummary"); } }
        public string PollMs { get { return _pollMs; } set { if (Set(ref _pollMs, value)) Raise("AdvancedSummary"); } }

        public string AdvancedSummary
        {
            get { return "Gelişmiş: port " + _port + " · zaman aşımı " + _timeoutMs + " ms · " + _retries + " tekrar · yoklama " + _pollMs + " ms"; }
        }

        public ObservableCollection<LockItemViewModel> Locks { get; private set; }

        public string DeviceErrors { get { return _deviceErrors; } private set { if (Set(ref _deviceErrors, value)) Raise("HasDeviceErrors"); } }
        public bool HasDeviceErrors { get { return !string.IsNullOrEmpty(_deviceErrors); } }

        public string TestText { get { return _testText; } private set { Set(ref _testText, value); } }
        public StatusTone TestTone { get { return _testTone; } private set { Set(ref _testTone, value); } }

        public RelayCommand NewDeviceCommand { get; private set; }
        public RelayCommand SaveDeviceCommand { get; private set; }
        public RelayCommand CancelDeviceCommand { get; private set; }
        public AsyncCommand TestCommand { get; private set; }

        private void LoadForm()
        {
            DeviceSettings d;
            if (_isNew || _selectedRow == null)
            {
                // Yeni cihaz: bağlantı ayarları açık cihazdan kopyalanır, ad ve IP boş
                d = _main.SelectedDevice != null ? _main.SelectedDevice.Settings.CloneConnection("", "") : new DeviceSettings { Name = "", Ip = "" };
            }
            else
            {
                d = _selectedRow.Settings;
            }
            Name = d.Name;
            Ip = d.Ip;
            Port = Str(d.Port);
            Community = d.Community;
            IsV1 = d.Version == SnmpVersion.V1;
            TimeoutMs = Str(d.TimeoutMs);
            Retries = Str(d.Retries);
            PollMs = Str(d.PollMs);

            // Açık cihazın formunda kilitlerin yanında cihazdan okunan çıkış adları
            bool active = !_isNew && _main.SelectedDevice != null && _main.SelectedDevice.Settings == d;
            Locks.Clear();
            for (int n = 1; n <= AppSettings.OutletCount; n++)
            {
                string outletName = active ? _main.Outlets[n - 1].Name : "";
                if (outletName == "Çıkış " + n) outletName = "";
                Locks.Add(new LockItemViewModel(n, d.LockedOutlets.Contains(n), outletName));
            }
            DeviceErrors = null;
            TestText = TestHint;
            TestTone = StatusTone.Off;
            Raise("IsNewDevice", "FormModeLabel", "FormTitle", "SaveDeviceText");
        }

        private void StartNewDevice()
        {
            _isNew = true;
            LoadForm();
        }

        private void CancelDevice()
        {
            _isNew = false;
            LoadForm();
        }

        /// <summary>Formu denetler; geçerliyse yeni bir cihaz ayarı nesnesi döner, değilse null (hatalar listede).</summary>
        internal DeviceSettings ValidateForm(List<string> errors)
        {
            if (string.IsNullOrWhiteSpace(Name)) errors.Add("Cihaz adı boş olamaz.");
            string ipError = IpAddressText.Validate(Ip);
            if (ipError != null) errors.Add(ipError);
            int port = ParseInt(Port, 1, 65535, "Port", errors);
            int timeout = ParseInt(TimeoutMs, 200, 30000, "Zaman aşımı", errors);
            int retries = ParseInt(Retries, 0, 5, "Tekrar sayısı", errors);
            int poll = ParseInt(PollMs, 1000, 60000, "Yoklama aralığı", errors);
            if (string.IsNullOrEmpty(Community)) errors.Add("Community adı boş olamaz.");
            string trimmedIp = (Ip ?? "").Trim();
            DeviceSettings same = _main.AppSettings.Devices.FirstOrDefault(x => x.Ip == trimmedIp
                && (_isNew || _selectedRow == null || x != _selectedRow.Settings));
            if (same != null && ipError == null) errors.Add("Bu IP zaten kayıtlı: " + same.Name + ".");
            if (errors.Count > 0) return null;
            return new DeviceSettings
            {
                Name = Name.Trim(),
                Ip = trimmedIp,
                Port = port,
                Community = Community,
                Version = IsV1 ? SnmpVersion.V1 : SnmpVersion.V2c,
                TimeoutMs = timeout,
                Retries = retries,
                PollMs = poll,
                LockedOutlets = Locks.Where(l => l.IsLocked).Select(l => l.Number).ToList()
            };
        }

        private void SaveDevice()
        {
            var errors = new List<string>();
            DeviceSettings form = ValidateForm(errors);
            if (form == null)
            {
                DeviceErrors = string.Join(Environment.NewLine, errors);
                _main.ShowToast("Cihaz kaydedilmedi: " + errors.Count + " sorun var.", true);
                return;
            }
            DeviceErrors = null;

            if (_isNew)
            {
                _main.AddDevice(form);
                _isNew = false;
                RebuildRows(form);
                LoadForm();
                _main.ShowToast("Cihaz eklendi: " + form.Name, false);
                Log.Info("Cihaz eklendi: " + form.Name + " (" + form.Ip + ")");
                return;
            }
            if (_selectedRow == null) return;

            DeviceSettings d = _selectedRow.Settings;
            d.Name = form.Name;
            d.Ip = form.Ip;
            d.Port = form.Port;
            d.Community = form.Community;
            d.Version = form.Version;
            d.TimeoutMs = form.TimeoutMs;
            d.Retries = form.Retries;
            d.PollMs = form.PollMs;
            d.LockedOutlets = form.LockedOutlets;
            _main.OnDeviceEdited(d);
            RefreshRows();
            LoadForm();
            _main.ShowToast("Kaydedildi: " + d.Name, false);
            Log.Info("Cihaz ayarları kaydedildi: " + d.Name + " (" + d.Ip + ")");
        }

        /// <summary>Formdaki ayarlarla PDU adını okur (kaydetmeden).</summary>
        private async Task TestAsync()
        {
            var errors = new List<string>();
            string ipError = IpAddressText.Validate(Ip);
            if (ipError != null) errors.Add(ipError);
            int port = ParseInt(Port, 1, 65535, "Port", errors);
            int timeout = ParseInt(TimeoutMs, 200, 30000, "Zaman aşımı", errors);
            int retries = ParseInt(Retries, 0, 5, "Tekrar sayısı", errors);
            if (errors.Count > 0)
            {
                TestText = errors[0];
                TestTone = StatusTone.Bad;
                return;
            }
            var target = new SnmpTarget
            {
                Host = Ip.Trim(),
                Port = port,
                Community = Community ?? "",
                Version = IsV1 ? SnmpVersion.V1 : SnmpVersion.V2c,
                TimeoutMs = timeout,
                Retries = retries
            };
            _isTesting = true;
            TestCommand.RaiseCanExecuteChanged();
            TestText = "Deneniyor…";
            TestTone = StatusTone.Warn;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                var session = new SnmpSession(_main.CreateClient(), target);
                IList<VarBind> result = await session.GetAsync(new[] { _main.AppSettings.Oids.Resolve(OidField.PduName, 0) }, CancellationToken.None);
                string name = result.Count > 0 ? (result[0].Value.Text ?? result[0].Value.Display) : "";
                TestText = "✓ Ulaşıldı: PDU adı \"" + name + "\" · " + clock.ElapsedMilliseconds + " ms";
                TestTone = StatusTone.On;
            }
            catch (SnmpException ex)
            {
                TestText = ex.Message;
                TestTone = StatusTone.Bad;
            }
            catch (FormatException ex)
            {
                TestText = "PDU adı OID'i geçersiz: " + ex.Message;
                TestTone = StatusTone.Bad;
            }
            finally
            {
                _isTesting = false;
                TestCommand.RaiseCanExecuteChanged();
            }
        }

        // ---------------------------------------------------------------- OID haritası ve genel ayarlar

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

        /// <summary>OID / Genel kaydındaki doğrulama hataları (satır satır).</summary>
        public string Errors { get { return _errors; } private set { if (Set(ref _errors, value)) Raise("HasErrors"); } }
        public bool HasErrors { get { return !string.IsNullOrEmpty(_errors); } }

        public string SettingsFile { get { return SettingsStore.DefaultPath; } }
        public string LogFolder { get { return Log.Folder; } }

        public RelayCommand SaveCommand { get; private set; }
        public RelayCommand RevertCommand { get; private set; }
        public RelayCommand DefaultOidsCommand { get; private set; }
        public RelayCommand OpenLogFolderCommand { get; private set; }

        /// <summary>Sayfayı kayıtlı ayarlardan doldurur (kaydedilmemiş değişiklikler atılır).</summary>
        public void Load()
        {
            _isNew = false;
            RebuildRows(_selectedRow == null ? null : _selectedRow.Settings);
            LoadForm();
            LoadGlobal();
        }

        private void LoadGlobal()
        {
            AppSettings s = _main.AppSettings;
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
        }

        private void SaveGlobal()
        {
            var errors = new List<string>();
            AppSettings s = _main.AppSettings;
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

            s.Oids = map;
            s.OnValue = on;
            s.OffValue = off;
            s.RebootValue = reboot;
            s.WarnCurrentA = warn;
            s.ChunkSize = chunk;
            s.DetailPollMs = detail;
            Errors = null;
            _main.SaveSettings();
            _main.OnSettingsChanged(true);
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
