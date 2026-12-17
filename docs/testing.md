# Testler

Her davranış değişikliği `SalterTests` içinde testle gelir; CI her gönderimde tüm testleri çalıştırır ve bir test bile
kalırsa paket oluşmaz.

| Öğe | Değer |
|---|---|
| Proje | `SalterTests/SalterTests.csproj` (konsol exe, .NET Framework 4.6.1), `Salter.csproj`'a başvurur |
| Çalıştırıcı | Kendi koşucumuz (`SalterTests/Program.cs`, Vision'daki gibi): `[Test]` yöntemlerini bulur, `GEÇTİ` / `KALDI` yazar, başarısızlıkta çıkış kodu 1 |
| Doğrulamalar | `SalterTests/Check.cs` (`True`, `Equal`, `Near`, `Contains`, `SameBytes`, `Throws`, `ThrowsAsync`, `Eventually`) |
| Yerelde | `SalterTests\bin\Release\SalterTests.exe [ad-filtresi]` |

## Dosyalar

| Dosya | Kapsam |
|---|---|
| `SnmpTests.cs` | BER kodlama (tamsayı, işaretsiz, OID, uzun uzunluk), bilinen GET paketi baytları, yanıt gidiş-dönüş, bozuk paket, metin → sayı, OID sırası; gerçek UDP soketiyle istemci (yanıt, zaman aşımı + tekrar, yanlış istek numarası) |
| `PduTests.cs` | Durum eşlemesi, varsayılan OID haritası, şablon doğrulama, okuyucu (ölçek, gruplama, hata yalıtımı, v1 noSuchName, tooBig, metin değer, yanıtsız cihaz), kontrol (SET değeri ve OID, kilit, yazma reddi, yeniden başlatma), simülatör, yoklama (bekleme süreleri, yeniden bağlanma, odak çıkışı) |
| `AppTests.cs` | Ayar kaydet / yükle (community şifreli), bozuk dosya, normalleştirme, sayı alanları, IP denetimi, CSV, tanılama yorumları, çıkış görünüm modeli (düğme durumları, grafik geçmişi) |
| `UiSmokeTests.cs` | Arayüz duman testi (aşağıda) |
| `SimulatedPdu.cs` | Yaşayan sahte PDU (değerler oynar, aç / kapat uygulanır); yalnız testlerde |
| `FakeAgent.cs` | Bellek içi sahte SNMP ajanı: v1 / v2c davranışı, tooBig, sessiz, SET hatası |

## Arayüz duman testi

`Arayuz_TumEkranlarSimulatorleAcilir` gerçek pencereyi sahte cihazla (`SimulatedPdu`, `MainViewModel.ClientFactory`) açar: pano, detay paneli, onay, kapatma, filtre,
açık tema, tanılama WALK, ayarlar ve dar pencere. XAML hatası, eksik kaynak, beklenmeyen hata ya da bağlama yol hatası
(`BindingExpression path error`) testi düşürür. Her adımın ekran görüntüsü `Ekranlar/` klasörüne yazılır; CI bunları
dal ön sürümüne `ekranlar.zip` olarak ekler. Geliştirici arayüzü derlemeden bu dosyadan görebilir.

Not: CI ekranı 1024 × 768 olduğu için görüntüler dar pencere düzenindedir.

## Otomatik olmayanlar

Gerçek PDU ile okuma / yazma, gerçek ölçekler ve OID çakışması (bkz. [snmp.md](snmp.md)) ürün sahibi tarafından
cihazda denenir.
