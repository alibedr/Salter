using System;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using Salter.Snmp;

namespace Salter.Services
{
    /// <summary>Hataları kullanıcıya gösterilecek kısa Türkçe metne çevirir; teknik ayrıntı günlüğe gider.</summary>
    public static class ErrorText
    {
        public static string Describe(Exception ex)
        {
            if (ex == null) return "Bilinmeyen hata.";
            var aggregate = ex as AggregateException;
            if (aggregate != null && aggregate.InnerExceptions.Count == 1) return Describe(aggregate.InnerExceptions[0]);
            if (ex is SnmpException) return ex.Message;
            var socket = ex as SocketException;
            if (socket != null)
            {
                switch (socket.SocketErrorCode)
                {
                    case SocketError.HostUnreachable:
                    case SocketError.NetworkUnreachable:
                        return "Cihaza ağ yolu yok (IP adresini ve ağ bağlantısını kontrol edin).";
                    case SocketError.AccessDenied:
                        return "Ağ erişimi engellendi (güvenlik duvarı UDP 161'i engelliyor olabilir).";
                    default:
                        return "Ağ hatası: " + socket.Message;
                }
            }
            if (ex is OperationCanceledException) return "İşlem iptal edildi.";
            return "Beklenmeyen hata: " + ex.Message;
        }
    }

    /// <summary>IPv4 adres denetimi.</summary>
    public static class IpAddressText
    {
        private static readonly Regex Ipv4 = new Regex(
            @"^(25[0-5]|2[0-4]\d|1\d\d|[1-9]?\d)(\.(25[0-5]|2[0-4]\d|1\d\d|[1-9]?\d)){3}$", RegexOptions.CultureInvariant);

        public static bool IsValidIPv4(string text)
        {
            return text != null && Ipv4.IsMatch(text.Trim());
        }

        /// <summary>Geçersizse kullanıcıya gösterilecek hata, geçerliyse null.</summary>
        public static string Validate(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return "IP adresi boş.";
            if (!IsValidIPv4(text)) return "Geçersiz IPv4 adresi: " + text.Trim() + " (örnek: 18.2.2.128)";
            return null;
        }
    }
}
