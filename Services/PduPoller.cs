using System;
using System.Threading;
using System.Threading.Tasks;
using Salter.Models;
using Salter.Snmp;

namespace Salter.Services
{
    /// <summary>
    /// Arka planda PDU'yu düzenli okur; görünümden bağımsızdır. Olaylar iş parçacığı havuzundan gelir:
    /// arayüz kendi Dispatcher'ına aktarır.
    /// Bağlantı koparsa artan aralıklarla (2 s, 4 s, 8 s … en çok 30 s) yeniden dener.
    /// </summary>
    public sealed class PduPoller : IDisposable
    {
        internal static int BackoffBaseMs = 2000;
        internal static int BackoffMaxMs = 30000;

        private readonly PduReader _reader;
        private readonly SnmpTarget _target;
        private readonly int _pollMs;
        private readonly int _detailMs;
        private readonly SemaphoreSlim _wake = new SemaphoreSlim(0, 1);
        private CancellationTokenSource _cts;
        private Task _loop;
        private int _focusOutlet;
        private int _refreshRequested;

        public PduPoller(PduReader reader, SnmpTarget target, int pollMs, int detailMs)
        {
            if (reader == null) throw new ArgumentNullException("reader");
            if (target == null) throw new ArgumentNullException("target");
            _reader = reader;
            _target = target;
            _pollMs = Math.Max(200, pollMs);
            _detailMs = Math.Max(200, detailMs);
            State = ConnectionState.Disconnected;
        }

        public event Action<PduSnapshot> SnapshotReady;
        public event Action<OutletReading> OutletReady;

        /// <summary>Durum değişti: yeni durum ve (hata varsa) Türkçe açıklama.</summary>
        public event Action<ConnectionState, string> StateChanged;

        public ConnectionState State { get; private set; }

        public SnmpTarget Target { get { return _target; } }

        /// <summary>Detay paneli açık olan çıkış (0 = yok). Bu çıkış tam okumalar arasında da okunur.</summary>
        public int FocusOutlet
        {
            get { return Volatile.Read(ref _focusOutlet); }
            set { Volatile.Write(ref _focusOutlet, value); Wake(); }
        }

        public void Start()
        {
            if (_loop != null) return;
            _cts = new CancellationTokenSource();
            CancellationToken token = _cts.Token;
            _loop = Task.Run(() => RunAsync(token));
        }

        /// <summary>Bir sonraki tam okumayı hemen yaptırır (ör. SET'ten sonra sonucu görmek için).</summary>
        public void RequestRefresh()
        {
            Interlocked.Exchange(ref _refreshRequested, 1);
            Wake();
        }

        public void Stop()
        {
            if (_cts == null) return;
            _cts.Cancel();
            Wake();
            _loop = null;
            SetState(ConnectionState.Disconnected, null);
        }

        public void Dispose()
        {
            Stop();
        }

        private async Task RunAsync(CancellationToken token)
        {
            SetState(ConnectionState.Connecting, null);
            int failures = 0;
            DateTime lastFull = DateTime.MinValue;
            while (!token.IsCancellationRequested)
            {
                int waitMs;
                try
                {
                    bool fullDue = (DateTime.UtcNow - lastFull).TotalMilliseconds >= _pollMs
                        || Interlocked.Exchange(ref _refreshRequested, 0) == 1
                        || failures > 0;
                    int focus = FocusOutlet;
                    if (fullDue)
                    {
                        PduSnapshot snapshot = await _reader.ReadAllAsync(_target, token).ConfigureAwait(false);
                        if (token.IsCancellationRequested) break;
                        lastFull = DateTime.UtcNow;
                        failures = 0;
                        SetState(ConnectionState.Connected, null);
                        Raise(SnapshotReady, snapshot);
                    }
                    else if (focus > 0)
                    {
                        OutletReading reading = await _reader.ReadOutletAsync(_target, focus, token).ConfigureAwait(false);
                        if (token.IsCancellationRequested) break;
                        Raise(OutletReady, reading);
                    }
                    int untilFull = _pollMs - (int)(DateTime.UtcNow - lastFull).TotalMilliseconds;
                    waitMs = FocusOutlet > 0 ? Math.Min(_detailMs, untilFull) : untilFull;
                }
                catch (OperationCanceledException)
                {
                    if (token.IsCancellationRequested) break;
                    waitMs = _pollMs;
                }
                catch (Exception ex)
                {
                    failures++;
                    string message = ErrorText.Describe(ex);
                    if (failures == 1) Log.Warn("Okuma başarısız (" + _target + "): " + message, ex is SnmpException ? null : ex);
                    if (token.IsCancellationRequested) break;
                    SetState(ConnectionState.Reconnecting, message);
                    waitMs = BackoffDelay(failures);
                }

                if (waitMs < 50) waitMs = 50;
                try
                {
                    await _wake.WaitAsync(waitMs, token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }

        /// <summary>Art arda başarısız denemeden sonra bekleme süresi.</summary>
        internal static int BackoffDelay(int failures)
        {
            long delay = BackoffBaseMs;
            for (int i = 1; i < failures && delay < BackoffMaxMs; i++) delay *= 2;
            return (int)Math.Min(delay, BackoffMaxMs);
        }

        private void Wake()
        {
            try
            {
                if (_wake.CurrentCount == 0) _wake.Release();
            }
            catch (SemaphoreFullException) { }
        }

        private void SetState(ConnectionState state, string message)
        {
            // Durdurulduktan sonra geç biten bir okuma durumu yeniden "bağlı" yapmasın
            if (_cts != null && _cts.IsCancellationRequested && state != ConnectionState.Disconnected) return;
            if (State == state && message == null) return;
            bool changed = State != state;
            State = state;
            var handler = StateChanged;
            if (handler != null && (changed || message != null)) handler(state, message);
        }

        private static void Raise<T>(Action<T> handler, T value)
        {
            if (handler == null) return;
            try
            {
                handler(value);
            }
            catch (Exception ex)
            {
                Log.Error("Okuma sonucu işlenirken hata", ex);
            }
        }
    }
}
