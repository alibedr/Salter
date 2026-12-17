using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;

// Bu bilgiler Salter.exe → sağ tık → Özellikler → Ayrıntılar sekmesinde görünür.
[assembly: AssemblyTitle("Şalter")]
[assembly: AssemblyDescription("Şalter — ATEN PDU izleme ve çıkış kontrolü (SNMP)")]
[assembly: AssemblyCompany("Ali Bedir")]
[assembly: AssemblyProduct("Şalter")]
[assembly: AssemblyCopyright("© 2026 Ali Bedir")]
[assembly: ComVisible(false)]
// Sürümleme: main'e her birleştirmede sürüm artar (ürün sahibi onaylar). Aşağıdaki üç öznitelik ve AppInfo.Version
// birlikte değişir; birleştirmeden sonra main derlemesi "vX.Y" etiketiyle kendiliğinden yayınlanır.
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]
[assembly: AssemblyInformationalVersion("1.0")]
[assembly: ThemeInfo(ResourceDictionaryLocation.None, ResourceDictionaryLocation.SourceAssembly)]
// Test projesi (SalterTests) iç sınıflara ve test kancalarına erişebilsin
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("SalterTests")]

namespace Salter
{
    /// <summary>Uygulamanın adı ve sürümü. Sürüm değişecekse burası ve yukarıdaki öznitelikler birlikte değişir.</summary>
    public static class AppInfo
    {
        public const string Name = "Şalter";
        public const string Version = "1.0";
    }
}
