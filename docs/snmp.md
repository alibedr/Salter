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

OID'ler kodda değil ayarlardadır (`OidMap`). Şablonlarda `{taban}`, `{n}` (çıkış numarası, 1–16) ve `{n+1}` kullanılır.
Taban: `1.3.6.1.4.1.21317.1.3.2.2.2`.

| Değer | Şablon | Not |
|---|---|---|
| PDU adı | `{taban}.1.2.0` | |
| Toplam akım / gerilim / güç / enerji | `{taban}.1.3.1.2.1` … `.5.1` | |
| Çıkış adı | `{taban}.2.1.1.2.{n}` | |
| Çıkış akım / gerilim / güç | `{taban}.2.1.1.3.{n}` / `.4.{n}` / `.5.{n}` | Verilen listede güçte nokta eksikti (`5<n>`), düzeltildi |
| Güç faktörü | `{taban}.2.1.1.7.{n}` | |
| Çıkış enerjisi | `{taban}.2.10.1.2.{n}` | |
| Durum / kontrol | `{taban}.2.{n+1}.0` | |

**Cihazda doğrulanacak:** çıkış 9'un durum OID'i (`{taban}.2.10.0`) enerji tablosunun düğümüyle (`{taban}.2.10.1…`)
aynı yerde. SNMP'de bir düğüm hem tekil değer hem tablo olamaz: ya formül ya enerji OID'i yanlış olabilir.
Tanılama sayfasında WALK ile kontrol edilmeli.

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

## Simülatör

Cihaz seçicideki "Simülatör (demo)": `SimulatedPdu`, OID haritasına göre değer üretir, güçleri oynatır, açma
komutunda önce "Bekliyor" sonra "Açık" olur. Ölçeği 1 olmayan alanlar tamsayı, diğerleri metin döner.
