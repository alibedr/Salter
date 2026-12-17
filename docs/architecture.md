# Mimari

Şalter tek bir WPF uygulamasıdır (`Salter.exe`, .NET Framework 4.6.1, dış paket yok). Kod dört katmana ayrılır;
bağımlılık yalnız aşağı doğrudur.

```
Views (XAML, kontroller)          MainWindow, DashboardView, DiagnosticsView, SettingsView, Icon, Sparkline, ResponsiveGrid
   │  bağlama (binding)
ViewModels                        MainViewModel, OutletViewModel, DiagnosticsViewModel, SettingsViewModel
   │
Services                          PduReader, PduController, PduPoller, SettingsStore, Log, CsvExport, ErrorText
   │
Snmp                              Ber, Oid, SnmpValue, SnmpMessage, UdpSnmpClient (ISnmpClient), SnmpSession
Models (her katman kullanır)      AppSettings, DeviceSettings, OidMap, PduSnapshot, OutletReading, OutletStatus
```

- **Views** yalnız bağlama ve görsel davranış içerir. Arka plan kodu (code-behind) en aza indirilmiştir: başlık
  çubuğu teması, örtüye tıklayınca paneli kapatma.
- **ViewModels** SNMP'yi doğrudan çağırmaz; servisleri kullanır. Tüm metinler (Türkçe biçimli sayılar) burada üretilir.
- **Services** WPF'e dokunmaz; test projesi bunları pencere açmadan dener.
- **Snmp** yalnız protokolü bilir: PDU'dan habersizdir.

## Akış

1. `App.OnStartup`: kültür `tr-TR`, genel hata yakalayıcılar, ayarlar (`SettingsStore`), tema (`ThemeManager`).
2. Kullanıcı "Bağlan"a basar → `MainViewModel.Connect`: IP doğrulanır, `ISnmpClient` (`UdpSnmpClient`; testlerde `ClientFactory` ile sahte cihaz),
   `PduReader`, `PduController`, `PduPoller` kurulur.
3. `PduPoller` arka planda döner: her `PollMs`'de (varsayılan 2 s) tam okuma (`PduReader.ReadAllAsync`), detay paneli
   açıksa aradaki her `DetailPollMs`'de (1 s) yalnız o çıkış. Hata olursa artan beklemeyle (2 s → 30 s) yeniden dener.
4. Olaylar (`SnapshotReady`, `OutletReady`, `StateChanged`) iş parçacığı havuzundan gelir; `MainViewModel` bunları
   `Dispatcher.BeginInvoke` ile arayüz iş parçacığına aktarır.
5. Aç / kapat: `OutletViewModel` → (kapatmada onay) → `MainViewModel.SendCommandAsync` → `PduController.SendAsync`
   (SET) → sonuç bildirimi → `PduPoller.RequestRefresh` ile hemen yeni okuma.

## İş parçacıkları

| Nerede | Ne çalışır |
|---|---|
| Arayüz iş parçacığı | Tüm görünüm modelleri, bağlamalar, bildirim zamanlayıcıları |
| İş parçacığı havuzu | `PduPoller` döngüsü, UDP gönderme / alma (`ConfigureAwait(false)`) |

Kurallar: arka plandan denetime dokunulmaz; `RelayCommand` / `AsyncCommand` `CanExecuteChanged` bildirimini kendi
`Dispatcher`'ına aktarır (duman testi bunun eksikliğini yakaladı). Ağ işlemlerinin hepsi `CancellationToken` alır.

## Hata yönetimi

- Beklenen hatalar Türkçe iletili `SnmpException` türleri (`SnmpTimeoutException`, `SnmpDecodeException`,
  `SnmpErrorException`) ya da `OpResult` olarak döner; kullanıcıya bildirim (sağ altta) olarak gösterilir.
- Okunamayan değer yalnız kendi alanını "—" yapar (`PduReader` gruplu okuma, v1 `noSuchName` işleme).
- Beklenmeyen hatalar `App` içindeki genel yakalayıcılarda günlüğe yazılır, arayüz çökmez.
- Günlük: `%APPDATA%\Salter\logs\salter.log`, 1 MB'da döner, son 5 dosya.

## Ayarlar

`%APPDATA%\Salter\ayarlar.xml` (`XmlSerializer`). Bozuk dosya `ayarlar.bozuk.xml` olarak yedeklenir, varsayılanlarla
açılır. Community adı DPAPI ile (Windows kullanıcısına bağlı) şifreli saklanır. Eksik / aralık dışı değerler
`SettingsStore.Normalize` ile düzeltilir; eski dosyalarda olmayan OID alanları eklenir.
