using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Data;
using System.Windows.Threading;
using Salter.Models;
using Salter.Services;
using Salter.Snmp;
using Salter.Themes;

namespace Salter.ViewModels
{
    /// <summary>Cihaz seçicideki bir satır (kayıtlı PDU). Ad değişince seçici kendini günceller.</summary>
    public sealed class DeviceItem : ObservableObject
    {
        public DeviceItem(DeviceSettings settings)
        {
            Settings = settings;
        }

        public DeviceSettings Settings { get; private set; }
        public string Name { get { return Settings.Name; } }

        internal void RefreshName()
        {
            Raise("Name");
        }

        public override string ToString()
        {
            return Name;
        }
    }

    public sealed class ToastViewModel
    {
        public ToastViewModel(string message, bool isError)
        {
            Message = message;
            IsError = isError;
        }

        public string Message { get; private set; }
        public bool IsError { get; private set; }
    }

    /// <summary>Ana pencere: üst çubuk, pano, detay paneli, onay penceresi, bildirimler.</summary>
    public sealed class MainViewModel : ObservableObject, IDisposable
    {
        internal const int RecentSnapshotLimit = 300;
        private const int ToastMs = 3800;

        private readonly AppSettings _settings;
        private readonly SettingsStore _store;
        private readonly Dispatcher _dispatcher;
        private readonly List<PduSnapshot> _recent = new List<PduSnapshot>();

        private PduPoller _poller;
        private PduController _controller;
        private SnmpTarget _target;
        private ConnectionState _state = ConnectionState.Disconnected;
        private string _stateMessage;
        private bool _everConnected;
        private bool _overloadWarned;
        private int _latencyMs;

        private DeviceItem _selectedDevice;
        private string _ipText = "";
        private string _ipError;
        private Page _page = Page.Dashboard;
        private string _filter = "all";

        private string _pduName = "—";
        private double? _totalCurrent;
        private double? _totalVoltage;
        private double? _totalPower;
        private double? _totalEnergy;
        private double[] _totalHistory = new double[0];
        private DateTime? _lastUpdate;
        private int _missing;

        private OutletViewModel _selectedOutlet;
        private bool _isDetailOpen;

        private bool _isConfirmOpen;
        private string _confirmTitle;
        private string _confirmMessage;
        private string _confirmYesText;
        private string _confirmNoText;
        private string _confirmAltText;
        private bool _confirmIsDanger = true;
        private Func<Task> _confirmAction;
        private Func<Task> _confirmNoAction;
        private Func<Task> _confirmAltAction;

        public MainViewModel(AppSettings settings, SettingsStore store)
        {
            if (settings == null) throw new ArgumentNullException("settings");
            _settings = settings;
            _store = store;
            _dispatcher = Dispatcher.CurrentDispatcher;

            Devices = new ObservableCollection<DeviceItem>(settings.Devices.Select(d => new DeviceItem(d)));

            Outlets = new ObservableCollection<OutletViewModel>(Enumerable.Range(1, AppSettings.OutletCount)
                .Select(n => new OutletViewModel(n, SendCommandAsync, OpenDetail, ConfirmOff, ConfirmReboot)));
            OutletsView = CollectionViewSource.GetDefaultView(Outlets);
            OutletsView.Filter = FilterOutlet;
            Toasts = new ObservableCollection<ToastViewModel>();

            ConnectCommand = new RelayCommand(() => { if (IsActive) Disconnect(false); else Connect(); });
            ConnectFromIpCommand = new RelayCommand(Connect);
            OpenWebCommand = new RelayCommand(OpenWeb);
            ToggleThemeCommand = new RelayCommand(ToggleTheme);
            ExportCsvCommand = new RelayCommand(ExportCsv);
            CloseDetailCommand = new RelayCommand(CloseDetail);
            CloseOverlayCommand = new RelayCommand(CloseOverlay);
            ConfirmYesCommand = new AsyncCommand(ConfirmYesAsync);
            ConfirmNoCommand = new AsyncCommand(() => CloseConfirmAsync(_confirmNoAction));
            ConfirmAltCommand = new AsyncCommand(() => CloseConfirmAsync(_confirmAltAction));
            AsyncCommand.ErrorHandler = message => ShowToast(message, true);

            Diagnostics = new DiagnosticsViewModel(this);
            SettingsPage = new SettingsViewModel(this);

            int index = Math.Max(0, Math.Min(settings.LastDevice, Devices.Count - 1));
            SelectDevice(Devices[index]);
        }

        // ---------------------------------------------------------------- ortak erişim (diğer görünüm modelleri)

        internal AppSettings AppSettings { get { return _settings; } }
        internal SnmpTarget ActiveTarget { get { return _target; } }

        /// <summary>Seçili cihaz ve IP kutusundaki adresle SNMP hedefi.</summary>
        internal SnmpTarget BuildTarget()
        {
            var item = SelectedDevice;
            if (item == null) return null;
            SnmpTarget target = item.Settings.ToTarget();
            target.Host = (IpText ?? "").Trim();
            return target;
        }

        /// <summary>Testlerin gerçek ağ yerine sahte cihaz (SalterTests.SimulatedPdu) takabilmesi için. Uygulamada null.</summary>
        internal Func<ISnmpClient> ClientFactory { get; set; }

        internal ISnmpClient CreateClient()
        {
            Func<ISnmpClient> factory = ClientFactory;
            return factory != null ? factory() : new UdpSnmpClient();
        }

        internal void SaveSettings()
        {
            if (_store == null) return;
            try
            {
                _store.Save(_settings);
            }
            catch (Exception ex)
            {
                Log.Error("Ayarlar kaydedilemedi", ex);
                ShowToast("Ayarlar kaydedilemedi: " + ex.Message, true);
            }
        }

        /// <summary>Ayarlar değişti: kilitleri ve OID'leri yeniden uygula, bağlıysa yeniden bağlan.</summary>
        internal void OnSettingsChanged(bool reconnect)
        {
            ApplyDeviceToOutlets();
            Raise("FooterProtocolText", "FooterTimeoutText", "LastUpdateText", "LoadText");
            if (reconnect && IsActive) ConnectNow();
        }

        /// <summary>
        /// Cihaz listesini ayarlardan yeniler. Var olan satırlar korunur; açık cihaz değişmediyse bağlantıya dokunulmaz.
        /// <paramref name="select"/> null ise mevcut seçim (yoksa ilk cihaz) kalır.
        /// </summary>
        internal void RefreshDeviceList(DeviceSettings select)
        {
            DeviceItem current = _selectedDevice;
            // Listeyi baştan kurmak (Clear) seçiciyi boşaltır: yalnız silinenler çıkarılır, yeniler eklenir
            for (int i = Devices.Count - 1; i >= 0; i--)
                if (!_settings.Devices.Contains(Devices[i].Settings) && Devices[i] != current) Devices.RemoveAt(i);
            foreach (var d in _settings.Devices)
                if (!Devices.Any(x => x.Settings == d)) Devices.Add(new DeviceItem(d));
            foreach (var item in Devices) item.RefreshName();
            DeviceSettings wanted = select ?? (current == null ? null : current.Settings);
            DeviceItem match = wanted == null ? null : Devices.FirstOrDefault(x => x.Settings == wanted);
            match = match ?? Devices.FirstOrDefault();
            if (match == null) return;
            if (match != current) SelectDevice(match);
            else Raise("SelectedDevice");
            // Silinen açık cihaz, yenisi seçildikten sonra listeden çıkar
            if (current != null && !_settings.Devices.Contains(current.Settings)) Devices.Remove(current);
        }

        internal ConnectionState State { get { return _state; } }

        /// <summary>Cihaz listesinden "Bağlan": o cihazı seçer ve bağlanır.</summary>
        internal void ConnectDevice(DeviceSettings device)
        {
            DeviceItem item = Devices.FirstOrDefault(x => x.Settings == device);
            if (item == null) return;
            if (item != _selectedDevice) SelectDevice(item);
            if (!IsActive) ConnectNow();
        }

        /// <summary>Yeni cihazı ayarlara ekler ve kaydeder (açık cihaz değişmez).</summary>
        internal void AddDevice(DeviceSettings device)
        {
            _settings.Devices.Add(device);
            SaveSettings();
            RefreshDeviceList(null);
        }

        /// <summary>Cihazı siler; açık cihazsa bağlantı kesilir ve ilk cihaza geçilir.</summary>
        internal void RemoveDevice(DeviceSettings device)
        {
            if (_settings.Devices.Count <= 1 || !_settings.Devices.Contains(device)) return;
            bool wasOpen = _selectedDevice != null && _selectedDevice.Settings == device;
            if (wasOpen) Disconnect(true);
            _settings.Devices.Remove(device);
            _settings.LastDevice = 0;
            SaveSettings();
            RefreshDeviceList(wasOpen ? _settings.Devices[0] : null);
            Log.Info("Cihaz silindi: " + device.Name + " (" + device.Ip + ")");
        }

        /// <summary>Cihazın ayarları değişti: kaydet, listeyi yenile; açık cihazsa yeni ayarlarla yeniden bağlan.</summary>
        internal void OnDeviceEdited(DeviceSettings device)
        {
            SaveSettings();
            RefreshDeviceList(null);
            if (_selectedDevice != null && _selectedDevice.Settings == device)
            {
                IpText = device.Ip;
                IpError = null;
                OnSettingsChanged(true);
                Raise("PduInfoText");
            }
        }

        // ---------------------------------------------------------------- üst çubuk

        public ObservableCollection<DeviceItem> Devices { get; private set; }

        public DeviceItem SelectedDevice
        {
            get { return _selectedDevice; }
            set { if (value != null && value != _selectedDevice) SelectDevice(value); }
        }

        private void SelectDevice(DeviceItem item)
        {
            bool wasActive = IsActive;
            if (wasActive) Disconnect(true);
            _selectedDevice = item;
            IpText = item.Settings.Ip;
            IpError = null;
            int index = _settings.Devices.IndexOf(item.Settings);
            if (index >= 0 && index != _settings.LastDevice)
            {
                _settings.LastDevice = index;
                SaveSettings();
            }
            ApplyDeviceToOutlets();
            ResetReadings();
            Raise("SelectedDevice", "FooterProtocolText", "FooterTimeoutText", "PduInfoText");
            SettingsPage.RefreshRows();
            if (wasActive) ConnectNow();
        }


        public string IpText
        {
            get { return _ipText; }
            set
            {
                if (Set(ref _ipText, value) && _ipError != null) IpError = null;
            }
        }

        public string IpError
        {
            get { return _ipError; }
            private set
            {
                if (Set(ref _ipError, value)) Raise("HasIpError");
            }
        }

        public bool HasIpError { get { return _ipError != null; } }

        /// <summary>Bağlı ya da bağlanmaya / yeniden bağlanmaya çalışıyor.</summary>
        public bool IsActive { get { return _poller != null; } }

        public string ConnectButtonText { get { return IsActive ? "Bağlantıyı kes" : "Bağlan"; } }
        public bool ConnectButtonIsPrimary { get { return !IsActive; } }

        public string ConnectionText
        {
            get
            {
                switch (_state)
                {
                    case ConnectionState.Connected: return "Bağlı · " + _latencyMs + " ms";
                    case ConnectionState.Connecting: return "Bağlanıyor…";
                    case ConnectionState.Reconnecting: return _everConnected ? "Bağlantı koptu" : "Ulaşılamıyor";
                    default: return "Bağlı değil";
                }
            }
        }

        public StatusTone ConnectionTone
        {
            get
            {
                switch (_state)
                {
                    case ConnectionState.Connected: return StatusTone.On;
                    case ConnectionState.Connecting: return StatusTone.Warn;
                    case ConnectionState.Reconnecting: return StatusTone.Bad;
                    default: return StatusTone.Off;
                }
            }
        }

        public string ConnectionToolTip
        {
            get
            {
                if (_state == ConnectionState.Reconnecting && _stateMessage != null) return _stateMessage + " Otomatik olarak yeniden deneniyor.";
                if (_target != null) return _target.ToString();
                return "Bağlantı yok";
            }
        }

        public bool IsStale { get { return _state != ConnectionState.Connected; } }

        public bool IsDarkTheme { get { return _settings.Theme != "light"; } }
        public string ThemeToolTip { get { return IsDarkTheme ? "Açık temaya geç" : "Koyu temaya geç"; } }

        public RelayCommand ConnectCommand { get; private set; }
        public RelayCommand ConnectFromIpCommand { get; private set; }
        public RelayCommand OpenWebCommand { get; private set; }
        public RelayCommand ToggleThemeCommand { get; private set; }

        // ---------------------------------------------------------------- sayfalar

        public bool IsDashboard
        {
            get { return _page == Page.Dashboard; }
            set { if (value) SetPage(Page.Dashboard); }
        }

        public bool IsDiagnostics
        {
            get { return _page == Page.Diagnostics; }
            set { if (value) SetPage(Page.Diagnostics); }
        }

        public bool IsSettings
        {
            get { return _page == Page.Settings; }
            set { if (value) SetPage(Page.Settings); }
        }

        private void SetPage(Page page)
        {
            if (_page == page) return;
            if (_page == Page.Settings) SettingsPage.Load(); // kaydedilmemiş değişiklikleri bırak
            _page = page;
            if (page == Page.Settings) SettingsPage.Load();
            if (page != Page.Dashboard) CloseDetail();
            Raise("IsDashboard", "IsDiagnostics", "IsSettings");
        }

        public DiagnosticsViewModel Diagnostics { get; private set; }
        public SettingsViewModel SettingsPage { get; private set; }

        // ---------------------------------------------------------------- özet

        public string PduName { get { return _pduName; } }

        public string PduInfoText
        {
            get
            {
                var d = _selectedDevice == null ? null : _selectedDevice.Settings;
                if (d == null) return "";
                return "ATEN · " + d.Ip + " · SNMP " + (d.Version == SnmpVersion.V1 ? "v1" : "v2c");
            }
        }

        public string TotalCurrentText { get { return Fmt.Number(_totalCurrent, 2); } }
        public string TotalVoltageText { get { return Fmt.Number(_totalVoltage, 1); } }
        public string TotalPowerText { get { return Fmt.Number(_totalPower, 0); } }
        public string TotalEnergyText { get { return Fmt.Number(_totalEnergy, 1); } }
        public double[] TotalPowerHistory { get { return _totalHistory; } }

        public double LoadPercent
        {
            get
            {
                if (!_totalCurrent.HasValue || _settings.WarnCurrentA <= 0) return 0;
                return Math.Max(0, Math.Min(100, _totalCurrent.Value / _settings.WarnCurrentA * 100));
            }
        }

        public bool IsOverload
        {
            get { return _totalCurrent.HasValue && _totalCurrent.Value > _settings.WarnCurrentA; }
        }

        public string LoadText
        {
            get
            {
                string limit = Fmt.Number(_settings.WarnCurrentA, _settings.WarnCurrentA % 1 == 0 ? 0 : 1);
                if (!_totalCurrent.HasValue) return "Uyarı eşiği " + limit + " A";
                return "Uyarı eşiği " + limit + " A · %" + Math.Round(_totalCurrent.Value / _settings.WarnCurrentA * 100).ToString("0", Fmt.Tr);
            }
        }

        public string CountOnText { get { return Outlets.Count(o => o.Status == OutletStatus.On) + " açık"; } }
        public string CountOffText { get { return Outlets.Count(o => o.Status == OutletStatus.Off) + " kapalı"; } }
        public string CountWarnText { get { return Outlets.Count(o => OutletStatusInfo.Tone(o.Status) == StatusTone.Warn) + " bekliyor"; } }
        public bool HasWarn { get { return Outlets.Any(o => OutletStatusInfo.Tone(o.Status) == StatusTone.Warn); } }

        public bool HasBad
        {
            get
            {
                return Outlets.Any(o => o.Status == OutletStatus.Fault || o.Status == OutletStatus.NoAuth
                    || o.Status == OutletStatus.NotAvailable || o.Status == OutletStatus.Unknown);
            }
        }

        public string CountBadText
        {
            get
            {
                return Outlets.Count(o => o.Status == OutletStatus.Fault || o.Status == OutletStatus.NoAuth
                    || o.Status == OutletStatus.NotAvailable || o.Status == OutletStatus.Unknown) + " hata / veri yok";
            }
        }

        // ---------------------------------------------------------------- çıkışlar

        public ObservableCollection<OutletViewModel> Outlets { get; private set; }
        public ICollectionView OutletsView { get; private set; }

        public bool FilterAll { get { return _filter == "all"; } set { if (value) SetFilter("all"); } }
        public bool FilterOn { get { return _filter == "on"; } set { if (value) SetFilter("on"); } }
        public bool FilterOff { get { return _filter == "off"; } set { if (value) SetFilter("off"); } }
        public bool FilterAlert { get { return _filter == "alert"; } set { if (value) SetFilter("alert"); } }

        private void SetFilter(string filter)
        {
            if (_filter == filter) return;
            _filter = filter;
            OutletsView.Refresh();
            Raise("FilterAll", "FilterOn", "FilterOff", "FilterAlert", "ShownCountText");
        }

        private bool FilterOutlet(object item)
        {
            var o = item as OutletViewModel;
            if (o == null) return false;
            switch (_filter)
            {
                case "on": return o.Status == OutletStatus.On;
                case "off": return o.Status == OutletStatus.Off;
                case "alert": return OutletStatusInfo.IsAlert(o.Status);
                default: return true;
            }
        }

        public string ShownCountText
        {
            get { return Outlets.Count(o => FilterOutlet(o)) + " / " + Outlets.Count; }
        }

        public string LastUpdateText
        {
            get
            {
                int seconds = Math.Max(1, PollMs / 1000);
                if (!_lastUpdate.HasValue) return "Henüz okuma yok · her " + seconds + " sn";
                return "Son güncelleme " + _lastUpdate.Value.ToString("HH:mm:ss", Fmt.Tr) + " · her " + seconds + " sn";
            }
        }

        private int PollMs
        {
            get { return _selectedDevice == null ? 2000 : _selectedDevice.Settings.PollMs; }
        }

        public RelayCommand ExportCsvCommand { get; private set; }

        // ---------------------------------------------------------------- detay paneli

        public OutletViewModel SelectedOutlet
        {
            get { return _selectedOutlet; }
            private set { Set(ref _selectedOutlet, value); }
        }

        public bool IsDetailOpen
        {
            get { return _isDetailOpen; }
            private set { Set(ref _isDetailOpen, value); }
        }

        public RelayCommand CloseDetailCommand { get; private set; }
        public RelayCommand CloseOverlayCommand { get; private set; }

        private void OpenDetail(OutletViewModel outlet)
        {
            RefreshOids(outlet);
            SelectedOutlet = outlet;
            IsDetailOpen = true;
            if (_poller != null) _poller.FocusOutlet = outlet.Number;
        }

        private void CloseDetail()
        {
            IsDetailOpen = false;
            if (_poller != null) _poller.FocusOutlet = 0;
        }

        private void CloseOverlay()
        {
            if (IsConfirmOpen) IsConfirmOpen = false;
            else if (IsDetailOpen) CloseDetail();
        }

        private string SafeResolve(OidField field, int outlet)
        {
            try
            {
                return _settings.Oids.Resolve(field, outlet).ToString();
            }
            catch (FormatException)
            {
                return "geçersiz şablon";
            }
        }

        // ---------------------------------------------------------------- onay penceresi

        public bool IsConfirmOpen
        {
            get { return _isConfirmOpen; }
            private set { Set(ref _isConfirmOpen, value); }
        }

        public string ConfirmTitle { get { return _confirmTitle; } }
        public string ConfirmMessage { get { return _confirmMessage; } }
        public string ConfirmYesText { get { return _confirmYesText; } }
        public string ConfirmNoText { get { return _confirmNoText; } }
        public string ConfirmAltText { get { return _confirmAltText; } }
        public bool HasConfirmAlt { get { return !string.IsNullOrEmpty(_confirmAltText); } }

        /// <summary>Tehlikeli işlem (kırmızı) ya da bilgi sorusu (vurgu rengi).</summary>
        public bool ConfirmIsDanger { get { return _confirmIsDanger; } }
        public bool ConfirmIsInfo { get { return !_confirmIsDanger; } }

        public AsyncCommand ConfirmYesCommand { get; private set; }
        public AsyncCommand ConfirmNoCommand { get; private set; }
        public AsyncCommand ConfirmAltCommand { get; private set; }

        /// <summary>
        /// Onay penceresi. Odak her zaman güvenli seçenekte (sol düğme, <paramref name="noText"/>).
        /// İsteğe bağlı üçüncü seçenek (<paramref name="altText"/>) ve "hayır" eylemi verilebilir; Esc hiçbirini çalıştırmaz.
        /// </summary>
        internal void AskConfirm(string title, string message, string yesText, Func<Task> action,
            bool danger = true, string noText = "Vazgeç", Func<Task> noAction = null, string altText = null, Func<Task> altAction = null)
        {
            _confirmTitle = title;
            _confirmMessage = message;
            _confirmYesText = yesText;
            _confirmAction = action;
            _confirmIsDanger = danger;
            _confirmNoText = noText;
            _confirmNoAction = noAction;
            _confirmAltText = altText;
            _confirmAltAction = altAction;
            Raise("ConfirmTitle", "ConfirmMessage", "ConfirmYesText", "ConfirmNoText", "ConfirmAltText", "HasConfirmAlt",
                "ConfirmIsDanger", "ConfirmIsInfo");
            IsConfirmOpen = true;
        }

        private Task ConfirmYesAsync()
        {
            return CloseConfirmAsync(_confirmAction);
        }

        private async Task CloseConfirmAsync(Func<Task> action)
        {
            _confirmAction = _confirmNoAction = _confirmAltAction = null;
            IsConfirmOpen = false;
            if (action != null) await action();
        }

        private void ConfirmOff(OutletViewModel outlet)
        {
            AskConfirm("Çıkış " + outlet.Number + " kapatılsın mı?",
                outlet.Name + " çıkışının gücü hemen kesilecek. Bu çıkışa bağlı cihazlar kapanır.",
                "Evet, kapat", () => SendCommandAsync(outlet, OutletCommand.Off));
        }

        private void ConfirmReboot(OutletViewModel outlet)
        {
            AskConfirm("Çıkış " + outlet.Number + " yeniden başlatılsın mı?",
                outlet.Name + " çıkışının gücü kısa süre kesilip yeniden verilecek.",
                "Evet, yeniden başlat", () => SendCommandAsync(outlet, OutletCommand.Reboot));
        }

        // ---------------------------------------------------------------- bildirimler

        public ObservableCollection<ToastViewModel> Toasts { get; private set; }

        internal void ShowToast(string message, bool isError)
        {
            if (string.IsNullOrWhiteSpace(message)) return;
            if (!_dispatcher.CheckAccess())
            {
                _dispatcher.BeginInvoke(new Action(() => ShowToast(message, isError)));
                return;
            }
            var toast = new ToastViewModel(message, isError);
            Toasts.Add(toast);
            while (Toasts.Count > 4) Toasts.RemoveAt(0);
            var timer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher) { Interval = TimeSpan.FromMilliseconds(isError ? ToastMs + 2000 : ToastMs) };
            timer.Tick += (s, e) =>
            {
                timer.Stop();
                Toasts.Remove(toast);
            };
            timer.Start();
        }

        // ---------------------------------------------------------------- alt çubuk

        public string FooterProtocolText
        {
            get
            {
                var d = _selectedDevice == null ? null : _selectedDevice.Settings;
                if (d == null) return "";
                return "SNMP " + (d.Version == SnmpVersion.V1 ? "v1" : "v2c") + " · UDP " + d.Port;
            }
        }

        public string FooterTimeoutText
        {
            get
            {
                var d = _selectedDevice == null ? null : _selectedDevice.Settings;
                if (d == null) return "";
                return "Zaman aşımı " + d.TimeoutMs + " ms · " + d.Retries + " tekrar";
            }
        }

        public string LatencyText { get { return _lastUpdate.HasValue ? "Son okuma " + _latencyMs + " ms" : ""; } }

        public string MissingText
        {
            get { return _missing > 0 ? _missing + " değer okunamadı (Tanılama sayfasından OID'leri kontrol edin)" : ""; }
        }

        public bool HasMissing { get { return _missing > 0; } }

        public string VersionText { get { return AppInfo.Name + " " + AppInfo.Version; } }

        public string LogFolder { get { return Log.Folder; } }

        // ---------------------------------------------------------------- bağlantı

        /// <summary>
        /// Üst çubuktan bağlan. IP kutusundaki adres seçili cihazın kayıtlı adresinden farklıysa sorar:
        /// bu cihaza kaydet, yeni cihaz olarak ekle ya da kaydetmeden bağlan.
        /// </summary>
        private void Connect()
        {
            DeviceItem item = SelectedDevice;
            if (item == null) return;
            string error = IpAddressText.Validate(IpText);
            IpError = error;
            if (error != null)
            {
                ShowToast(error, true);
                return;
            }
            string ip = IpText.Trim();
            if (item.Settings.Ip == ip)
            {
                ConnectNow();
                return;
            }
            DeviceSettings known = _settings.Devices.FirstOrDefault(d => d.Ip == ip);
            if (known != null)
            {
                // Adres başka bir kayıtlı cihazın: soru sormadan o cihaza geç
                ConnectDevice(known);
                return;
            }
            AskConfirm("Bu IP kaydedilsin mi?",
                ip + " adresi \"" + item.Name + "\" cihazının kayıtlı adresinden (" + item.Settings.Ip + ") farklı. "
                + "Kaydederseniz bir dahaki sefere yeniden yazmanız gerekmez.",
                "\"" + item.Name + "\" cihazına kaydet",
                () => { SaveIpToDevice(item.Settings, ip); ConnectNow(); return Task.FromResult(0); },
                false, "Kaydetmeden bağlan", () => { ConnectNow(); return Task.FromResult(0); },
                "Yeni cihaz olarak ekle", () => { AddDeviceFromIp(item.Settings, ip); return Task.FromResult(0); });
        }

        private void SaveIpToDevice(DeviceSettings device, string ip)
        {
            device.Ip = ip;
            SaveSettings();
            SettingsPage.Load();
            Raise("PduInfoText");
            Log.Info("Cihaz IP'si güncellendi: " + device.Name + " → " + ip);
        }

        private void AddDeviceFromIp(DeviceSettings template, string ip)
        {
            DeviceSettings device = template.CloneConnection("PDU " + ip, ip);
            _settings.Devices.Add(device);
            SaveSettings();
            RefreshDeviceList(device); // yeni cihazı seçer (IP kutusu da onun adresi olur)
            SettingsPage.Load();
            if (!IsActive) ConnectNow(); // açık bağlantı varsa cihaz değişince zaten yeniden bağlanıldı
            ShowToast("Yeni cihaz eklendi: " + device.Name + ". Adını Ayarlar › Cihazlar'dan değiştirebilirsiniz.", false);
            Log.Info("Cihaz eklendi (üst çubuktan): " + device.Name);
        }

        /// <summary>IP kutusundaki adresle, soru sormadan bağlanır.</summary>
        private void ConnectNow()
        {
            DeviceItem item = SelectedDevice;
            if (item == null) return;
            string error = IpAddressText.Validate(IpText);
            IpError = error;
            if (error != null)
            {
                ShowToast(error, true);
                return;
            }

            Disconnect(true);
            ResetReadings();
            _target = BuildTarget();
            ISnmpClient client = CreateClient();
            OidMap map = _settings.Oids.Clone();
            var reader = new PduReader(client, map, AppSettings.OutletCount, _settings.ChunkSize);
            _controller = new PduController(client, map, _settings.OnValue, _settings.OffValue, _settings.RebootValue);
            _poller = new PduPoller(reader, _target, item.Settings.PollMs, _settings.DetailPollMs);
            _poller.SnapshotReady += OnSnapshot;
            _poller.OutletReady += OnOutletReading;
            _poller.StateChanged += OnStateChanged;
            _everConnected = false;
            _overloadWarned = false;
            ApplyState(ConnectionState.Connecting, null);
            if (IsDetailOpen && SelectedOutlet != null) _poller.FocusOutlet = SelectedOutlet.Number;
            foreach (var o in Outlets) o.RebootSupported = _controller.RebootSupported;
            Log.Info("Bağlanılıyor: " + _target);
            _poller.Start();
            Raise("IsActive", "ConnectButtonText", "ConnectButtonIsPrimary");
        }

        private void Disconnect(bool silent)
        {
            if (_poller == null) return;
            PduPoller poller = _poller;
            _poller = null;
            _controller = null;
            poller.SnapshotReady -= OnSnapshot;
            poller.OutletReady -= OnOutletReading;
            poller.StateChanged -= OnStateChanged;
            poller.Dispose();
            ApplyState(ConnectionState.Disconnected, null);
            Log.Info("Bağlantı kesildi: " + poller.Target);
            if (!silent) ShowToast("Bağlantı kesildi.", false);
            Raise("IsActive", "ConnectButtonText", "ConnectButtonIsPrimary");
        }

        private void OnStateChanged(ConnectionState state, string message)
        {
            _dispatcher.BeginInvoke(new Action(() =>
            {
                if (_poller == null) return; // bu arada bağlantı kesildi
                ApplyState(state, message);
            }));
        }

        private void ApplyState(ConnectionState state, string message)
        {
            ConnectionState previous = _state;
            _state = state;
            _stateMessage = message;
            string host = _target == null ? "" : _target.Host;
            if (state == ConnectionState.Connected)
            {
                if (!_everConnected)
                {
                    _everConnected = true;
                    ShowToast(host + " adresine bağlanıldı.", false);
                    RememberResult("ok");
                }
                else if (previous == ConnectionState.Reconnecting)
                {
                    ShowToast("Bağlantı yeniden kuruldu.", false);
                }
            }
            else if (state == ConnectionState.Reconnecting)
            {
                if (previous == ConnectionState.Connected) ShowToast("Bağlantı koptu: " + message + " Yeniden deneniyor…", true);
                else if (previous == ConnectionState.Connecting) ShowToast("Cihaza ulaşılamadı: " + message, true);
                if (previous != ConnectionState.Reconnecting) RememberResult("bad");
            }
            foreach (var o in Outlets) o.IsConnected = state == ConnectionState.Connected;
            Raise("ConnectionText", "ConnectionTone", "ConnectionToolTip", "IsStale");
            if (SettingsPage != null) SettingsPage.RefreshRows();
        }

        /// <summary>Cihaz listesindeki "son bağlantı" bilgisi (yalnız kayıtlı adresle bağlanıldıysa).</summary>
        private void RememberResult(string result)
        {
            if (_selectedDevice == null || _target == null || _target.Host != _selectedDevice.Settings.Ip) return;
            _selectedDevice.Settings.LastStatus = result;
            _selectedDevice.Settings.LastTime = DateTime.Now;
            SaveSettings();
        }

        private void OnSnapshot(PduSnapshot snapshot)
        {
            _dispatcher.BeginInvoke(new Action(() =>
            {
                if (_poller == null) return;
                ApplySnapshot(snapshot);
            }));
        }

        private void OnOutletReading(OutletReading reading)
        {
            _dispatcher.BeginInvoke(new Action(() =>
            {
                if (_poller == null || reading.Number < 1 || reading.Number > Outlets.Count) return;
                Outlets[reading.Number - 1].Update(reading, false);
            }));
        }

        internal void ApplySnapshot(PduSnapshot snapshot)
        {
            _pduName = string.IsNullOrWhiteSpace(snapshot.Name) ? "—" : snapshot.Name;
            for (int i = 0; i < Outlets.Count && i < snapshot.Outlets.Length; i++) Outlets[i].Update(snapshot.Outlets[i], true);

            // Cihaz toplamı okunamazsa çıkışların toplamı gösterilir
            _totalCurrent = snapshot.TotalCurrent ?? SumOrNull(snapshot.Outlets.Select(o => o.Current));
            _totalPower = snapshot.TotalPower ?? SumOrNull(snapshot.Outlets.Select(o => o.Power));
            _totalVoltage = snapshot.TotalVoltage ?? AverageOrNull(snapshot.Outlets.Select(o => o.Voltage).Where(v => v.HasValue && v.Value > 0));
            _totalEnergy = snapshot.TotalEnergy ?? SumOrNull(snapshot.Outlets.Select(o => o.Energy));
            double point = _totalPower ?? 0;
            _totalHistory = _totalHistory.Concat(new[] { point })
                .Skip(Math.Max(0, _totalHistory.Length + 1 - OutletViewModel.HistoryLength)).ToArray();
            _lastUpdate = snapshot.Time;
            _latencyMs = snapshot.LatencyMs;
            _missing = snapshot.MissingValues;

            _recent.Add(snapshot);
            if (_recent.Count > RecentSnapshotLimit) _recent.RemoveRange(0, _recent.Count - RecentSnapshotLimit);

            CheckOverload();
            if (_filter != "all") OutletsView.Refresh();
            Raise("PduName", "TotalCurrentText", "TotalVoltageText", "TotalPowerText", "TotalEnergyText", "TotalPowerHistory",
                "LoadPercent", "LoadText", "IsOverload", "CountOnText", "CountOffText", "CountWarnText", "CountBadText", "HasWarn", "HasBad",
                "ShownCountText", "LastUpdateText", "LatencyText", "MissingText", "HasMissing", "ConnectionText");
        }

        private void CheckOverload()
        {
            if (!_totalCurrent.HasValue) return;
            double limit = _settings.WarnCurrentA;
            if (_totalCurrent.Value > limit && !_overloadWarned)
            {
                _overloadWarned = true;
                ShowToast("Toplam akım uyarı eşiğini aştı: " + Fmt.Number(_totalCurrent, 2) + " A (eşik " + Fmt.Number(limit, 1) + " A).", true);
                Log.Warn("Toplam akım eşiği aşıldı: " + _totalCurrent.Value + " A > " + limit + " A");
            }
            else if (_totalCurrent.Value < limit * 0.95)
            {
                _overloadWarned = false;
            }
        }

        private static double? SumOrNull(IEnumerable<double?> values)
        {
            var list = values.Where(v => v.HasValue).Select(v => v.Value).ToList();
            return list.Count == 0 ? (double?)null : list.Sum();
        }

        private static double? AverageOrNull(IEnumerable<double?> values)
        {
            var list = values.Where(v => v.HasValue).Select(v => v.Value).ToList();
            return list.Count == 0 ? (double?)null : list.Average();
        }

        private void ResetReadings()
        {
            _pduName = "—";
            _totalCurrent = _totalVoltage = _totalPower = _totalEnergy = null;
            _totalHistory = new double[0];
            _lastUpdate = null;
            _missing = 0;
            _recent.Clear();
            foreach (var o in Outlets) o.Update(new OutletReading(o.Number) { Name = "Çıkış " + o.Number }, false);
            Raise("PduName", "TotalCurrentText", "TotalVoltageText", "TotalPowerText", "TotalEnergyText", "TotalPowerHistory",
                "LoadPercent", "LoadText", "IsOverload", "CountOnText", "CountOffText", "CountWarnText", "CountBadText", "HasWarn", "HasBad",
                "ShownCountText", "LastUpdateText", "LatencyText", "MissingText", "HasMissing");
        }

        private void ApplyDeviceToOutlets()
        {
            var locked = _selectedDevice == null ? new List<int>() : _selectedDevice.Settings.LockedOutlets;
            foreach (var o in Outlets)
            {
                o.IsLocked = locked.Contains(o.Number);
                RefreshOids(o);
            }
        }

        /// <summary>Kartta ve detay panelinde gösterilen OID'ler (ayarlardaki haritaya göre).</summary>
        private void RefreshOids(OutletViewModel outlet)
        {
            try
            {
                Oid status = _settings.Oids.Resolve(OidField.OutletStatus, outlet.Number);
                outlet.StatusOid = status.ToString();
                outlet.StatusOidShort = _settings.Oids.ShortForm(status);
            }
            catch (FormatException)
            {
                outlet.StatusOid = outlet.StatusOidShort = "geçersiz şablon";
            }
            outlet.PowerOid = SafeResolve(OidField.OutletPower, outlet.Number);
        }

        // ---------------------------------------------------------------- komutlar

        private async Task SendCommandAsync(OutletViewModel outlet, OutletCommand command)
        {
            if (_controller == null || _state != ConnectionState.Connected)
            {
                ShowToast("Cihaza bağlı değil; komut gönderilemedi.", true);
                return;
            }
            PduController controller = _controller;
            PduPoller poller = _poller;
            outlet.IsBusy = true;
            try
            {
                OpResult result = await controller.SendAsync(_target, outlet.Number, command,
                    _selectedDevice.Settings.LockedOutlets, CancellationToken.None);
                ShowToast(result.Ok ? outlet.Name + ": " + PduController.CommandVerb(command) + " komutu gönderildi." : result.Message, !result.Ok);
                if (result.Ok && poller != null) poller.RequestRefresh();
            }
            finally
            {
                outlet.IsBusy = false;
            }
        }

        private void OpenWeb()
        {
            string error = IpAddressText.Validate(IpText);
            if (error != null)
            {
                IpError = error;
                ShowToast(error, true);
                return;
            }
            string url = "http://" + IpText.Trim() + "/";
            try
            {
                Process.Start(url);
            }
            catch (Exception ex)
            {
                Log.Warn("Tarayıcı açılamadı: " + url, ex);
                ShowToast("Tarayıcı açılamadı: " + ex.Message, true);
            }
        }

        private void ToggleTheme()
        {
            _settings.Theme = IsDarkTheme ? "light" : "dark";
            ThemeManager.Apply(_settings.Theme);
            SaveSettings();
            Raise("IsDarkTheme", "ThemeToolTip");
        }

        private void ExportCsv()
        {
            if (_recent.Count == 0)
            {
                ShowToast("Dışa aktarılacak ölçüm yok; önce cihaza bağlanın.", true);
                return;
            }
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Ölçümleri CSV olarak kaydet",
                Filter = "CSV dosyası (*.csv)|*.csv",
                FileName = "Salter_olcumler_" + DateTime.Now.ToString("yyyyMMdd_HHmm") + ".csv"
            };
            if (dialog.ShowDialog() != true) return;
            try
            {
                File.WriteAllText(dialog.FileName, CsvExport.Build(_recent), CsvExport.FileEncoding);
                ShowToast(_recent.Count + " ölçüm kaydedildi: " + Path.GetFileName(dialog.FileName), false);
            }
            catch (Exception ex)
            {
                Log.Warn("CSV yazılamadı: " + dialog.FileName, ex);
                ShowToast("CSV yazılamadı: " + ex.Message, true);
            }
        }

        public void Dispose()
        {
            Disconnect(true);
        }
    }

    public enum Page
    {
        Dashboard,
        Diagnostics,
        Settings
    }
}
