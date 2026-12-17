using System;

namespace Salter.Models
{
    /// <summary>Bir çıkışın tek okumadaki değerleri. Okunamayan değer null.</summary>
    public sealed class OutletReading
    {
        public OutletReading(int number)
        {
            Number = number;
        }

        public int Number { get; private set; }
        public string Name { get; set; }
        public long? StatusCode { get; set; }
        public double? Current { get; set; }
        public double? Voltage { get; set; }
        public double? Power { get; set; }
        public double? PowerFactor { get; set; }
        public double? Energy { get; set; }

        public OutletStatus Status { get { return OutletStatusInfo.FromCode(StatusCode); } }

        public bool HasAnyData
        {
            get
            {
                return Name != null || StatusCode.HasValue || Current.HasValue || Voltage.HasValue || Power.HasValue
                    || PowerFactor.HasValue || Energy.HasValue;
            }
        }
    }

    /// <summary>PDU'nun tek bir tam okuması: toplam değerler + tüm çıkışlar.</summary>
    public sealed class PduSnapshot
    {
        public PduSnapshot(int outletCount)
        {
            Outlets = new OutletReading[outletCount];
            for (int i = 0; i < outletCount; i++) Outlets[i] = new OutletReading(i + 1);
            Time = DateTime.Now;
        }

        public string Name { get; set; }
        public double? TotalCurrent { get; set; }
        public double? TotalVoltage { get; set; }
        public double? TotalPower { get; set; }
        public double? TotalEnergy { get; set; }
        public OutletReading[] Outlets { get; private set; }
        public DateTime Time { get; set; }

        /// <summary>Okumanın toplam süresi.</summary>
        public int LatencyMs { get; set; }

        /// <summary>Okunamayan (yanıtsız, cihazda olmayan ya da çevrilemeyen) değer sayısı.</summary>
        public int MissingValues { get; set; }
    }

    /// <summary>Beklenen başarısızlıklar için sonuç: Message kullanıcıya gösterilecek Türkçe metin.</summary>
    public sealed class OpResult
    {
        private OpResult(bool ok, string message)
        {
            Ok = ok;
            Message = message;
        }

        public bool Ok { get; private set; }
        public string Message { get; private set; }

        public static OpResult Success(string message) { return new OpResult(true, message); }
        public static OpResult Fail(string message) { return new OpResult(false, message); }
    }

    public enum OutletCommand
    {
        On,
        Off,
        Reboot
    }

    public enum ConnectionState
    {
        Disconnected,
        Connecting,
        Connected,
        Reconnecting
    }
}
