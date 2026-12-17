namespace Salter.Models
{
    /// <summary>Çıkış durumu. Sayısal değerler cihazın GET ile döndürdüğü kodlardır (1–7); 0 = okunamadı.</summary>
    public enum OutletStatus
    {
        Unknown = 0,
        Off = 1,
        On = 2,
        Pending = 3,
        Reboot = 4,
        Fault = 5,
        NoAuth = 6,
        NotAvailable = 7
    }

    /// <summary>Durumun ekrandaki renk grubu.</summary>
    public enum StatusTone
    {
        On,
        Off,
        Warn,
        Bad
    }

    /// <summary>Durum kodu ↔ durum ↔ Türkçe etiket ↔ renk eşlemesi (tek yer).</summary>
    public static class OutletStatusInfo
    {
        /// <summary>Cihazın döndürdüğü kodu duruma çevirir; bilinmeyen ya da eksik kod <see cref="OutletStatus.Unknown"/>.</summary>
        public static OutletStatus FromCode(long? code)
        {
            if (!code.HasValue) return OutletStatus.Unknown;
            switch (code.Value)
            {
                case 1: return OutletStatus.Off;
                case 2: return OutletStatus.On;
                case 3: return OutletStatus.Pending;
                case 4: return OutletStatus.Reboot;
                case 5: return OutletStatus.Fault;
                case 6: return OutletStatus.NoAuth;
                case 7: return OutletStatus.NotAvailable;
                default: return OutletStatus.Unknown;
            }
        }

        public static string Label(OutletStatus status)
        {
            switch (status)
            {
                case OutletStatus.Off: return "Kapalı";
                case OutletStatus.On: return "Açık";
                case OutletStatus.Pending: return "Bekliyor";
                case OutletStatus.Reboot: return "Yeniden başlıyor";
                case OutletStatus.Fault: return "Arıza";
                case OutletStatus.NoAuth: return "Yetki yok";
                case OutletStatus.NotAvailable: return "Kullanılamıyor";
                default: return "Veri yok";
            }
        }

        public static StatusTone Tone(OutletStatus status)
        {
            switch (status)
            {
                case OutletStatus.On: return StatusTone.On;
                case OutletStatus.Pending:
                case OutletStatus.Reboot: return StatusTone.Warn;
                case OutletStatus.Fault:
                case OutletStatus.NoAuth: return StatusTone.Bad;
                default: return StatusTone.Off;
            }
        }

        /// <summary>Kullanıcı bu durumdayken çıkışı açıp kapatabilir mi (arıza, yetki yok, bilinmiyor: hayır).</summary>
        public static bool IsControllable(OutletStatus status)
        {
            return status == OutletStatus.On || status == OutletStatus.Off;
        }

        /// <summary>Uyarı filtresine giren durumlar.</summary>
        public static bool IsAlert(OutletStatus status)
        {
            return status != OutletStatus.On && status != OutletStatus.Off;
        }
    }
}
