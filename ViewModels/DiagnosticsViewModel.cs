using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Salter.Models;
using Salter.Services;
using Salter.Snmp;

namespace Salter.ViewModels
{
    /// <summary>Tanılama sonucundaki bir satır.</summary>
    public sealed class DiagnosticRow
    {
        public string Oid { get; set; }
        public string Type { get; set; }
        public string Raw { get; set; }
        public string Meaning { get; set; }
        public bool IsProblem { get; set; }
    }

    /// <summary>
    /// SNMP tanılama: herhangi bir OID'e GET / GETNEXT / WALK / SET gönderip ham yanıtı gösterir.
    /// Cihazın gerçekte ne döndürdüğünü görüp OID haritasını ve ölçekleri düzeltmek içindir.
    /// </summary>
    public sealed class DiagnosticsViewModel : ObservableObject
    {
        internal const int WalkLimit = 500;

        private readonly MainViewModel _main;
        private string _operation = "walk";
        private string _oidText = OidMap.DefaultBase;
        private bool _setInteger = true;
        private string _setValue = "";
        private string _summary = "Henüz istek gönderilmedi.";
        private bool _isBusy;
        private CancellationTokenSource _cts;

        public DiagnosticsViewModel(MainViewModel main)
        {
            _main = main;
            Rows = new ObservableCollection<DiagnosticRow>();
            SendCommand = new AsyncCommand(SendAsync, () => !_isBusy);
            CancelCommand = new RelayCommand(() => { if (_cts != null) _cts.Cancel(); }, () => _isBusy);
            SaveCommand = new RelayCommand(Save, () => Rows.Count > 0);
            CopyCommand = new RelayCommand(Copy, () => Rows.Count > 0);
            UseBaseCommand = new RelayCommand(() => OidText = _main.AppSettings.Oids.Base);
        }

        public ObservableCollection<DiagnosticRow> Rows { get; private set; }

        public bool IsGet { get { return _operation == "get"; } set { if (value) SetOperation("get"); } }
        public bool IsGetNext { get { return _operation == "next"; } set { if (value) SetOperation("next"); } }
        public bool IsWalk { get { return _operation == "walk"; } set { if (value) SetOperation("walk"); } }
        public bool IsSet { get { return _operation == "set"; } set { if (value) SetOperation("set"); } }

        private void SetOperation(string operation)
        {
            if (_operation == operation) return;
            _operation = operation;
            Raise("IsGet", "IsGetNext", "IsWalk", "IsSet", "SendText");
        }

        public string OidText { get { return _oidText; } set { Set(ref _oidText, value); } }

        public bool SetInteger
        {
            get { return _setInteger; }
            set { if (Set(ref _setInteger, value)) Raise("SetString"); }
        }

        public bool SetString
        {
            get { return !_setInteger; }
            set { SetInteger = !value; }
        }

        public string SetValue { get { return _setValue; } set { Set(ref _setValue, value); } }

        public string SendText { get { return _operation == "set" ? "SET gönder" : "Gönder"; } }

        public string Summary { get { return _summary; } private set { Set(ref _summary, value); } }

        public bool IsBusy
        {
            get { return _isBusy; }
            private set
            {
                if (!Set(ref _isBusy, value)) return;
                SendCommand.RaiseCanExecuteChanged();
                CancelCommand.RaiseCanExecuteChanged();
            }
        }

        public string TargetText
        {
            get
            {
                SnmpTarget t = _main.BuildTarget();
                return t == null ? "" : "Hedef: " + t + " · seçili cihazın ayarları";
            }
        }

        public AsyncCommand SendCommand { get; private set; }
        public RelayCommand CancelCommand { get; private set; }
        public RelayCommand SaveCommand { get; private set; }
        public RelayCommand CopyCommand { get; private set; }
        public RelayCommand UseBaseCommand { get; private set; }

        private Task SendAsync()
        {
            Raise("TargetText");
            Oid oid;
            string error;
            if (!Oid.TryParse(OidText, out oid, out error))
            {
                _main.ShowToast(error, true);
                return Task.FromResult(0);
            }
            if (!_main.IsSimulatorSelected)
            {
                string ipError = IpAddressText.Validate(_main.IpText);
                if (ipError != null)
                {
                    _main.ShowToast(ipError, true);
                    return Task.FromResult(0);
                }
            }
            if (_operation == "set")
            {
                SnmpValue value;
                if (!TryBuildSetValue(out value, out error))
                {
                    _main.ShowToast(error, true);
                    return Task.FromResult(0);
                }
                _main.AskConfirm("SET gönderilsin mi?",
                    oid + " = " + value.Display + " (" + value.TypeName + ") yazılacak. Durum OID'lerine yazmak çıkışları açıp kapatır.",
                    "Evet, gönder", () => RunAsync(oid, value));
                return Task.FromResult(0);
            }
            return RunAsync(oid, null);
        }

        internal bool TryBuildSetValue(out SnmpValue value, out string error)
        {
            value = null;
            error = null;
            string text = (SetValue ?? "").Trim();
            if (SetInteger)
            {
                long number;
                if (!long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out number)
                    || number < int.MinValue || number > int.MaxValue)
                {
                    error = "SET değeri bir tamsayı olmalı (ör. 2 = aç, 1 = kapat).";
                    return false;
                }
                value = SnmpValue.FromInteger(number);
                return true;
            }
            value = SnmpValue.FromString(text);
            return true;
        }

        private async Task RunAsync(Oid oid, SnmpValue setValue)
        {
            SnmpTarget target = _main.BuildTarget();
            var session = new SnmpSession(_main.CreateClient(), target);
            _cts = new CancellationTokenSource();
            IsBusy = true;
            Summary = "Gönderiliyor…";
            var clock = Stopwatch.StartNew();
            string op = OperationName();
            try
            {
                IList<VarBind> result;
                switch (_operation)
                {
                    case "get": result = await session.GetAsync(new[] { oid }, _cts.Token); break;
                    case "next": result = new[] { await session.GetNextAsync(oid, _cts.Token) }; break;
                    case "set": result = new[] { await session.SetAsync(oid, setValue, _cts.Token) }; break;
                    default: result = await session.WalkAsync(oid, WalkLimit, _cts.Token); break;
                }
                ShowRows(result);
                string more = _operation == "walk" && result.Count >= WalkLimit ? " (sınır: " + WalkLimit + ")" : "";
                Summary = op + " · " + result.Count + " değişken" + more + " · " + clock.ElapsedMilliseconds + " ms";
                Log.Info("Tanılama " + op + " " + oid + " → " + result.Count + " değişken (" + target + ")");
                if (_operation == "set") _main.ShowToast("SET kabul edildi: " + oid, false);
            }
            catch (OperationCanceledException)
            {
                Summary = op + " iptal edildi.";
            }
            catch (SnmpException ex)
            {
                Summary = op + " başarısız: " + ex.Message;
                _main.ShowToast(ex.Message, true);
            }
            finally
            {
                IsBusy = false;
                SaveCommand.RaiseCanExecuteChanged();
                CopyCommand.RaiseCanExecuteChanged();
            }
        }

        private string OperationName()
        {
            switch (_operation)
            {
                case "get": return "GET";
                case "next": return "GETNEXT";
                case "set": return "SET";
                default: return "WALK";
            }
        }

        private void ShowRows(IList<VarBind> varBinds)
        {
            Rows.Clear();
            var lookup = BuildLookup(_main.AppSettings.Oids);
            string baseText = (_main.AppSettings.Oids.Base ?? "").Trim().TrimEnd('.');
            foreach (VarBind vb in varBinds) Rows.Add(Describe(vb, lookup, baseText, _main.AppSettings.Oids));
        }

        /// <summary>OID → (alan, çıkış) eşlemesi: yanıttaki değerin ne olduğunu yazmak için.</summary>
        internal static Dictionary<Oid, KeyValuePair<OidField, int>> BuildLookup(OidMap map)
        {
            var lookup = new Dictionary<Oid, KeyValuePair<OidField, int>>();
            foreach (OidField field in Enum.GetValues(typeof(OidField)))
            {
                bool outletField = OidMap.IsOutletField(field);
                for (int n = outletField ? 1 : 0; n <= (outletField ? AppSettings.OutletCount : 0); n++)
                {
                    try
                    {
                        Oid oid = map.Resolve(field, n);
                        if (!lookup.ContainsKey(oid)) lookup[oid] = new KeyValuePair<OidField, int>(field, n);
                    }
                    catch (FormatException) { }
                }
            }
            return lookup;
        }

        internal static DiagnosticRow Describe(VarBind vb, Dictionary<Oid, KeyValuePair<OidField, int>> lookup, string baseText, OidMap map)
        {
            string oidText = vb.Oid.ToString();
            if (!string.IsNullOrEmpty(baseText) && oidText.StartsWith(baseText + ".", StringComparison.Ordinal))
                oidText = "{taban}" + oidText.Substring(baseText.Length);

            var row = new DiagnosticRow { Oid = oidText, Type = vb.Value.TypeName, Raw = vb.Value.Display, Meaning = "" };
            KeyValuePair<OidField, int> known;
            bool isKnown = lookup.TryGetValue(vb.Oid, out known);
            string label = isKnown ? OidMap.FieldLabel(known.Key) + (known.Value > 0 ? " · çıkış " + known.Value : "") : null;

            if (vb.Value.IsException)
            {
                row.IsProblem = true;
                row.Meaning = (label != null ? label + ": " : "") + "cihazda bu değer yok";
                return row;
            }
            if (!isKnown) return row;

            if (known.Key == OidField.OutletStatus)
            {
                double code;
                row.Meaning = label + " → " + (vb.Value.TryGetNumber(out code)
                    ? OutletStatusInfo.Label(OutletStatusInfo.FromCode((long)Math.Round(code)))
                    : "çevrilemedi");
                return row;
            }
            if (known.Key == OidField.PduName || known.Key == OidField.OutletName)
            {
                row.Meaning = label;
                return row;
            }
            double number;
            if (vb.Value.TryGetNumber(out number))
            {
                double scale = map.ScaleOf(known.Key);
                string scaleText = Math.Abs(scale - 1) < 1e-12 ? "" : " (×" + scale.ToString("G", Fmt.Tr) + ")";
                row.Meaning = label + " → " + (number * scale).ToString("G6", Fmt.Tr) + scaleText;
            }
            else
            {
                row.IsProblem = true;
                row.Meaning = label + ": sayıya çevrilemedi";
            }
            return row;
        }

        private string RowsAsText()
        {
            var sb = new StringBuilder();
            sb.AppendLine("# " + Summary);
            sb.AppendLine("# Taban: " + _main.AppSettings.Oids.Base);
            sb.AppendLine("OID\tTip\tHam değer\tYorum");
            foreach (var r in Rows) sb.AppendLine(r.Oid + "\t" + r.Type + "\t" + r.Raw + "\t" + r.Meaning);
            return sb.ToString();
        }

        private void Copy()
        {
            try
            {
                Clipboard.SetText(RowsAsText());
                _main.ShowToast("Sonuç panoya kopyalandı.", false);
            }
            catch (Exception ex)
            {
                Log.Warn("Panoya kopyalanamadı", ex);
                _main.ShowToast("Panoya kopyalanamadı: " + ex.Message, true);
            }
        }

        private void Save()
        {
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Tanılama sonucunu kaydet",
                Filter = "Metin dosyası (*.txt)|*.txt",
                FileName = "Salter_tanilama_" + DateTime.Now.ToString("yyyyMMdd_HHmm") + ".txt"
            };
            if (dialog.ShowDialog() != true) return;
            try
            {
                File.WriteAllText(dialog.FileName, RowsAsText(), new UTF8Encoding(true));
                _main.ShowToast("Kaydedildi: " + Path.GetFileName(dialog.FileName), false);
            }
            catch (Exception ex)
            {
                Log.Warn("Tanılama sonucu yazılamadı", ex);
                _main.ShowToast("Kaydedilemedi: " + ex.Message, true);
            }
        }
    }
}
