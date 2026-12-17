using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using Salter.Models;

namespace Salter.ViewModels
{
    /// <summary>Sayı biçimleri (Türkçe: ondalık virgül). Değer yoksa "—".</summary>
    public static class Fmt
    {
        public static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

        public static string Number(double? value, int decimals)
        {
            if (!value.HasValue || double.IsNaN(value.Value) || double.IsInfinity(value.Value)) return "—";
            return value.Value.ToString("N" + decimals, Tr);
        }
    }

    /// <summary>Tek çıkışın kartı ve detay paneli.</summary>
    public sealed class OutletViewModel : ObservableObject
    {
        public const int HistoryLength = 30;

        private readonly Func<OutletViewModel, OutletCommand, Task> _send;
        private readonly Action<OutletViewModel> _openDetail;
        private readonly Action<OutletViewModel> _confirmOff;
        private readonly Action<OutletViewModel> _confirmReboot;

        private string _name;
        private OutletStatus _status;
        private long? _statusCode;
        private double? _current;
        private double? _voltage;
        private double? _power;
        private double? _powerFactor;
        private double? _energy;
        private double[] _history = new double[0];
        private DateTime[] _historyTimes = new DateTime[0];
        private bool _isLocked;
        private bool _isBusy;
        private bool _isConnected;
        private bool _rebootSupported;
        private string _statusOid = "";
        private string _statusOidShort = "";
        private string _powerOid = "";

        public OutletViewModel(int number, Func<OutletViewModel, OutletCommand, Task> send, Action<OutletViewModel> openDetail,
            Action<OutletViewModel> confirmOff, Action<OutletViewModel> confirmReboot)
        {
            Number = number;
            _name = "Çıkış " + number;
            _send = send;
            _openDetail = openDetail;
            _confirmOff = confirmOff;
            _confirmReboot = confirmReboot;

            PowerCommand = new RelayCommand(TogglePower, () => CanToggle);
            DetailCommand = new RelayCommand(() => _openDetail(this));
            TurnOnCommand = new RelayCommand(() => Send(OutletCommand.On), () => CanTurnOn);
            TurnOffCommand = new RelayCommand(() => _confirmOff(this), () => CanTurnOff);
            RebootCommand = new RelayCommand(() => _confirmReboot(this), () => CanReboot);
        }

        public int Number { get; private set; }
        public string NumberText { get { return Number.ToString("00", CultureInfo.InvariantCulture); } }

        public string Name { get { return _name; } private set { Set(ref _name, value); } }

        public OutletStatus Status { get { return _status; } }
        public string StatusText { get { return OutletStatusInfo.Label(_status); } }
        public StatusTone Tone { get { return OutletStatusInfo.Tone(_status); } }
        public bool IsOn { get { return _status == OutletStatus.On; } }

        /// <summary>Çıkış kapalı (cihaz "kapalı" dedi): kart soluk ve farklı zeminle gösterilir.</summary>
        public bool IsOff { get { return _status == OutletStatus.Off; } }

        public string StatusCodeText
        {
            get { return _statusCode.HasValue ? _statusCode.Value + " (" + StatusText + ")" : "—"; }
        }

        public string PowerText { get { return Fmt.Number(_power, 0); } }
        public string CurrentText { get { return Fmt.Number(_current, 2); } }
        public string VoltageText { get { return Fmt.Number(_voltage, 1); } }
        public string PowerFactorText { get { return IsOn ? Fmt.Number(_powerFactor, 2) : "—"; } }
        public string EnergyText { get { return Fmt.Number(_energy, 1); } }

        public double? Power { get { return _power; } }
        public double? Current { get { return _current; } }
        public double? Energy { get { return _energy; } }

        /// <summary>Son 30 tam okumadaki güç (W); mini grafik için.</summary>
        public double[] History { get { return _history; } }

        /// <summary>History noktalarının okunma zamanları (aynı uzunlukta); grafikte üzerine gelince gösterilir.</summary>
        public DateTime[] HistoryTimes { get { return _historyTimes; } }

        public bool IsLocked
        {
            get { return _isLocked; }
            set { if (Set(ref _isLocked, value)) RefreshCommands(); }
        }

        /// <summary>Komut gönderiliyor.</summary>
        public bool IsBusy
        {
            get { return _isBusy; }
            set { if (Set(ref _isBusy, value)) RefreshCommands(); }
        }

        public bool IsConnected
        {
            get { return _isConnected; }
            set { if (Set(ref _isConnected, value)) RefreshCommands(); }
        }

        public bool RebootSupported
        {
            get { return _rebootSupported; }
            set { if (Set(ref _rebootSupported, value)) RefreshCommands(); }
        }

        public bool CanTurnOn { get { return CanControl && _status == OutletStatus.Off; } }
        public bool CanTurnOff { get { return CanControl && _status == OutletStatus.On; } }
        public bool CanReboot { get { return CanControl && _rebootSupported && _status == OutletStatus.On; } }
        public bool CanToggle { get { return CanTurnOn || CanTurnOff; } }

        private bool CanControl { get { return _isConnected && !_isLocked && !_isBusy; } }

        /// <summary>Karttaki ana düğmenin metni.</summary>
        public string PowerButtonText
        {
            get
            {
                if (_isLocked) return "Kilitli";
                if (_isBusy) return "Gönderiliyor…";
                if (_status == OutletStatus.Pending || _status == OutletStatus.Reboot) return "Bekliyor…";
                return IsOn ? "Kapat" : "Aç";
            }
        }

        /// <summary>Kapalı çıkışta "Aç" vurgulu (birincil) düğmedir.</summary>
        public bool PowerButtonIsPrimary { get { return CanTurnOn; } }

        public string LockText { get { return _isLocked ? "Kilitli" : "Yok"; } }

        public string DetailHint
        {
            get
            {
                if (_isLocked) return "Bu çıkış kilitli. Kilidi Ayarlar sayfasından kaldırabilirsiniz.";
                if (!_isConnected) return "Cihaza bağlı değil; komut gönderilemez.";
                if (!OutletStatusInfo.IsControllable(_status)) return "Bu durumda çıkış kontrol edilemez (" + StatusText + ").";
                return "Kapatma onay ister. Komut SNMP SET ile gönderilir, sonuç bir sonraki okumada görünür.";
            }
        }

        /// <summary>Durum / kontrol OID'i (tam hali, detay panelinde ve ipucunda).</summary>
        public string StatusOid { get { return _statusOid; } set { Set(ref _statusOid, value); } }

        /// <summary>Durum / kontrol OID'inin kısa hali ({taban}.2.11.0): kartta çıkış numarasının yanında.</summary>
        public string StatusOidShort { get { return _statusOidShort; } set { Set(ref _statusOidShort, value); } }
        public string PowerOid { get { return _powerOid; } set { Set(ref _powerOid, value); } }

        public RelayCommand PowerCommand { get; private set; }
        public RelayCommand DetailCommand { get; private set; }
        public RelayCommand TurnOnCommand { get; private set; }
        public RelayCommand TurnOffCommand { get; private set; }
        public RelayCommand RebootCommand { get; private set; }

        /// <summary>Okunan değerleri uygular. <paramref name="appendHistory"/>: tam okumada grafiğe nokta ekler.</summary>
        public void Update(OutletReading reading, bool appendHistory)
        {
            if (reading == null) return;
            if (!string.IsNullOrWhiteSpace(reading.Name)) Name = reading.Name;
            _statusCode = reading.StatusCode;
            _status = reading.Status;
            _current = reading.Current;
            _voltage = reading.Voltage;
            _power = reading.Power;
            _powerFactor = reading.PowerFactor;
            _energy = reading.Energy;
            if (appendHistory)
            {
                double point = _power.HasValue && IsOn ? _power.Value : 0;
                int skip = Math.Max(0, _history.Length + 1 - HistoryLength);
                _historyTimes = _historyTimes.Concat(new[] { DateTime.Now }).Skip(skip).ToArray();
                _history = _history.Concat(new[] { point }).Skip(skip).ToArray();
            }
            Raise("Status", "StatusText", "Tone", "IsOn", "IsOff", "StatusCodeText", "PowerText", "CurrentText", "VoltageText",
                "PowerFactorText", "EnergyText", "HistoryTimes", "History", "Power", "Current", "Energy");
            RefreshCommands();
        }

        private void TogglePower()
        {
            if (CanTurnOff) _confirmOff(this);
            else if (CanTurnOn) Send(OutletCommand.On);
        }

        private async void Send(OutletCommand command)
        {
            // Beklenen hatalar _send içinde sonuç olarak döner; beklenmeyen hata arayüzü düşürmesin
            try
            {
                await _send(this, command);
            }
            catch (Exception ex)
            {
                Salter.Services.Log.Error("Çıkış " + Number + " komutu", ex);
            }
        }

        private void RefreshCommands()
        {
            Raise("CanTurnOn", "CanTurnOff", "CanReboot", "CanToggle", "PowerButtonText", "PowerButtonIsPrimary", "LockText", "DetailHint");
            PowerCommand.RaiseCanExecuteChanged();
            TurnOnCommand.RaiseCanExecuteChanged();
            TurnOffCommand.RaiseCanExecuteChanged();
            RebootCommand.RaiseCanExecuteChanged();
        }
    }
}
