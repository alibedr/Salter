# Derleme ve sürüm

## Yerel derleme

Visual Studio 2019 (16.11) ya da sonrası, ".NET masaüstü geliştirme" iş yükü. `Salter.sln` açılır, Release derlenir:
`bin\Release\Salter.exe`. Dış paket olmadığı için NuGet geri yüklemesi gerekmez; kapalı ağda da derlenir.

Çalıştırmak için hedef makinede .NET Framework 4.6.1 ya da sonrası yeterlidir (Windows 10 / 11'de hazır gelir).
Kurulum yok: `Salter.exe` tek başına kopyalanıp çalıştırılır.

## CI (`.github/workflows/build-exe.yml`)

Her dala gönderimde Windows'ta:

1. .NET 4.6.1 başvuru derlemeleri (NuGet'ten; güncel imajlarda hedefleme paketi yok)
2. `Salter.csproj` Release derlemesi (uyarılar ve hatalar işaretlenir)
3. `SalterTests` derlenir ve çalışır (özet satırı: `N test, N geçti, 0 kaldı`)
4. Paket: `Salter.zip` (içinde `Salter\Salter.exe`) ve duman testi görüntüleri `ekranlar.zip`
5. Dalda: `build-<dal>` ön sürümü güncellenir. `main`'de: `AppInfo.Version`'dan `v<sürüm>` resmî sürümü yayınlanır,
   eski sürümler ve tüm ön sürümler temizlenir.

Yalnız `.md` / `docs/` değişikliği CI'yi tetiklemez.

## Sürüm numarası

`AppInfo.cs` içinde `Version` ve üç `Assembly…Version` özniteliği birlikte değişir. `main`'e her birleştirmede artar;
numarayı ürün sahibi onaylar (özellik: küçük sürüm, hata düzeltme: yama). Aynı numara yeniden kullanılmaz.
## Depodaki `release/` klasörü

Vision'daki gibi `release/` klasöründe yalnız **güncel sürüm** bulunur:

- `release/Salter/Salter.exe`: güncel sürümün çalışır hali (`Salter.zip`'ten çıkarılmış). Klasör kopyalanıp exe
  çalıştırılır.
- `release/SurumNotlari.md`: sürüm notları. Resmî sürümün açıklaması bu dosyadan gelir; dosya sürüme ek olarak da konur.

Eski sürümlerin derlenmiş halleri tutulmaz. Kod değişikliği birleştirilmeden önce dalın derlemesindeki `Salter.zip`
açılıp `release/Salter/` yenisiyle değiştirilir ve notlar güncellenir. `release/**` değişikliği tek başına CI'yi
tetiklemez; sürüm zaten yayınlanmışsa CI yalnız notlarını günceller.
