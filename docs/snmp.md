# SNMP

## İstemci

Kendi SNMP v1/v2c istemcimiz (`Snmp/`): BER kodlama, UDP, istek numarası eşleştirme, zaman aşımı ve tekrar.
Dış kütüphane yok (karar D1, D2).

| Ayar | Varsayılan | Nerede |
|---|---|---|
| Port | UDP 161 | Ayarlar › Cihaz |
| Community | `administrator` (şifreli saklanır) | Ayarlar › Cihaz |
| Sürüm | v2c (v1 seçilebilir) | Ayarlar › Cihaz |
| Zaman aşımı / tekrar | 2000 ms / 1 | Ayarlar › Cihaz |
| Yoklama aralığı | 2000 ms | Ayarlar › Cihaz |
| Detay paneli yenileme | 1000 ms | Ayarlar › Kontrol |
| İstek başına en çok OID | 20 | Ayarlar › Kontrol |

Eski uygulama okumaları v1, komutları v2 ile yapıyordu; Şalter ikisini de aynı (ayarlanabilir) sürümle yapar.

## OID haritası

OID'ler kodda değil ayarlardadır (`OidMap`). Şablonlarda `{taban}` ve `{n}` (çıkış numarası, 1–16) kullanılır
(`{n+1}` de desteklenir).
Taban: `1.3.6.1.4.1.21317.1.3.2.2.2`.

| Değer | Şablon | Not |
|---|---|---|
| PDU adı | `{taban}.1.2.0` | |
| Toplam akım / gerilim / güç / enerji | `{taban}.1.3.1.2.1` … `.5.1` | Web arayüzüyle doğrulandı |
| Çıkış akımı | `{taban}.2.1.1.2.{n}` | Cihazda doğrulandı (09.12.2026) |
| Çıkış gerilimi | `{taban}.2.1.1.3.{n}` | Cihazda doğrulandı |
| Çıkış gücü | `{taban}.2.1.1.4.{n}` | Cihazda doğrulandı |
| Çıkış enerjisi | `{taban}.2.1.1.5.{n}` | Cihazda doğrulandı (ör. "36.2500" kWh) |
| (bilinmiyor) | `{taban}.2.1.1.6.{n}` | Integer32 (ör. 18); okunmuyor |
| Güç faktörü | `{taban}.2.1.1.7.{n}` | Cihazda doğrulandı |
| Çıkış adı | `{taban}.2.10.1.2.{n}` | Cihazda doğrulandı (10.12.2026), web arayüzündeki adlarla aynı. Ad verilmemiş çıkışta boş metin → kartta "Çıkış n" |
| Durum / kontrol | Sabit tablo (`OidMap.StatusTable`), aşağıda | |

### Durum / kontrol OID tablosu

`{taban}.2.10` dalı enerji tablosuna ayrıldığı için çıkış numaralandırması 10'u atlar; 9. çıkıştan itibaren numara bir
kayar (`{taban}.2.(n+1+(n>=9 ? 1 : 0)).0`). İstisna formüle bırakılmaz: ürün sahibinin verdiği eşleme sabit tablo
olarak tutulur ve Ayarlar sayfasında çıkış başına düzenlenebilir. Eski ayar dosyalarında eksik satırlar varsayılan
tablodan tamamlanır (`SettingsStore.Normalize`).

| Çıkış | OID | Çıkış | OID |
|---|---|---|---|
| 1 | `{taban}.2.2.0` | 9 | `{taban}.2.11.0` |
| 2 | `{taban}.2.3.0` | 10 | `{taban}.2.12.0` |
| 3 | `{taban}.2.4.0` | 11 | `{taban}.2.13.0` |
| 4 | `{taban}.2.5.0` | 12 | `{taban}.2.14.0` |
| 5 | `{taban}.2.6.0` | 13 | `{taban}.2.15.0` |
| 6 | `{taban}.2.7.0` | 14 | `{taban}.2.16.0` |
| 7 | `{taban}.2.8.0` | 15 | `{taban}.2.17.0` |
| 8 | `{taban}.2.9.0` | 16 | `{taban}.2.18.0` |

Tabloda satırı olmayan bir çıkış için yedek olarak `OutletStatus` şablonu kullanılır.

### İlk listedeki kayma ve harita sürümü

İlk verilen listede çıkış sütunları bir kaymıştı (`.2` ad, `.3` akım, `.4` gerilim, `.5` güç, `.2.10.1.2` enerji);
`.2.10.1.2.n` aslında çıkış adlarıdır.
Cihazdaki WALK çıktısı ve web arayüzüyle karşılaştırma gerçek dizilimi gösterdi (yukarıdaki tablo). `OidMap.Version`
(dosyada `Surum`) haritanın hangi varsayılana göre kaydedildiğini tutar: eski sürümle kaydedilmiş ayarlarda,
kullanıcının değiştirmediği (eski varsayılanla aynı kalan) şablonlar yüklenirken yeni varsayılana taşınır; elle
değiştirilenler korunur (`OidMap.Migrate`). Varsayılan harita değişirse `CurrentVersion` artırılır ve taşıma eklenir. Sürüm 3: boş bırakılmış ad şablonu
`{taban}.2.10.1.2.{n}` olur.

Şablon boş bırakılan değer okunmaz ve "okunamadı" uyarısına sayılmaz (durum şablonu hariç).

## Ölçek

Cihaz değeri metin (`"1.42"`, `"1,42"`, `"1.42 A"`) ya da tamsayı (`142`) döndürebilir. Metin doğrudan çözülür;
tamsayı ölçekle çarpılır (ör. akım için 0,01). Varsayılan ölçek 1'dir; gerçek cihazda Tanılama sayfasındaki
"Yorum" sütununa bakılıp Ayarlar'dan düzeltilir.

## Okuma (`PduReader`)

- 5 toplam + 16 × 7 çıkış değeri = 117 OID, 20'lik gruplarla 6 GET isteği.
- v2c: eksik değer yalnız kendi değişkeninde `noSuchInstance` döner → o alan "—".
- v1: eksik bir OID tüm isteği `noSuchName` ile reddeder → o OID çıkarılıp istek yenilenir.
- `tooBig` → grup ikiye bölünür.
- İlk grup yanıtsızsa cihaz ulaşılamaz sayılır (diğer gruplar beklenmez). Sonraki gruplardan biri yanıtsızsa yalnız o
  değerler boş kalır.
- Arızalı / yetkisiz / kullanılamayan çıkışın boş değerleri "okunamadı" uyarısına sayılmaz.

## Durum kodları

| Kod | Durum | Etiket | Renk |
|---|---|---|---|
| 1 | Off | Kapalı | gri |
| 2 | On | Açık | yeşil |
| 3 | Pending | Bekliyor | amber |
| 4 | Reboot | Yeniden başlıyor | amber |
| 5 | Fault | Arıza | kırmızı |
| 6 | NoAuth | Yetki yok | kırmızı |
| 7 | NotAvailable | Kullanılamıyor | gri |
| — | Unknown | Veri yok | gri |

## Kontrol (`PduController`)

Durum OID'ine Integer32 yazılır: açma 2, kapatma 1 (Ayarlar › Kontrol değerleri). Yeniden başlatma değeri cihazda
doğrulanana kadar 0'dır ve düğme kapalıdır. Kilitli çıkışa komut gönderilmez. Yazma reddi (`noAccess`, `readOnly`,
`notWritable`, `authorizationError`) kullanıcıya "Community adının yazma yetkisi olduğundan emin olun" diye bildirilir.

## Sahte cihaz (yalnız testler)

`SalterTests/SimulatedPdu.cs`: OID haritasına göre değer üretir, güçleri oynatır, açma komutunda önce "Bekliyor" sonra
"Açık" olur. Uygulamada yoktur (ürün sahibi kararı P8); testler ve arayüz duman testi
`MainViewModel.ClientFactory` ile gerçek UDP istemcisi yerine bunu takar.
