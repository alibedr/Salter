# Kararlar

Bir karara ters düşen bir değişiklik önermeden önce nedenini okuyun ve neyin değiştiğini açıklayın.

## Teknik

| # | Karar | Neden | Reddedilen | Kaynak |
|---|---|---|---|---|
| D1 | .NET Framework 4.6.1 + WPF, dış paket yok, kurulum yok | Vision'daki gibi: kapalı ağda klasörden çalışsın, Windows 10/11'de ek kurulum gerekmesin; exe ~250 KB | .NET 8 + NuGet paketleri (ilk istem; tek dosya exe ~70 MB) | Oturum kararı 09.12.2026 |
| D2 | Kendi SNMP v1/v2c istemcisi | D1; ihtiyaç GET / GETNEXT / SET ile sınırlı; testle güvence altında | SharpSnmpLib, SNMPSharpNet | Oturum kararı 09.12.2026 |
| D3 | Tüm işlemler aynı, ayarlanabilir SNMP sürümüyle (varsayılan v2c) | Eski uygulamada okuma v1, yazma v2 idi; v2c'de eksik değer isteği düşürmez | Eski karışık düzen | İlk istem |
| D4 | OID'ler, ölçekler ve kontrol değerleri ayarlarda | Verilen OID listesi elle yazılmıştı; cihazda deneme yanılmayla düzeltilecek, yeniden derleme gerekmesin | Kodda sabit OID | Oturum kararı 09.12.2026 |
| D5 | Tanılama sayfası (GET / GETNEXT / WALK / SET) | `snmpwalk` çıktısı alınamıyor; cihazın yanıtları uygulama içinden görülsün | Dış araç zorunluluğu | Oturum kararı 09.12.2026 |
| D6 | 20'lik gruplu GET, çıkış bazında hata yalıtımı | 117 OID tek pakette cihaz sınırına takılabilir; bir değer tüm panoyu boşaltmasın | Tek dev GET; OID başına istek | Mimari |
| D7 | Ayarlar XML (`%APPDATA%\Salter\ayarlar.xml`), community DPAPI ile şifreli | Program Files yazılamaz; yazma community'si bir paroladır | `appsettings.json` exe yanında; düz metin | Mimari |
| D9 | Çıkış durum / kontrol OID'leri sabit tablo (16 satır), formül değil | `{taban}.2.10` enerji tablosu olduğu için numaralandırma 10'u atlar (çıkış 9 → .2.11.0); istisna formülde saklanırsa gözden kaçar | `{taban}.2.{n+1}.0` formülü (9–16 için yanlış) | Ürün sahibi, 09.12.2026 |
| D10 | Çıkış sütunları cihazda doğrulanan dizilim (.2 akım, .3 gerilim, .4 güç, .5 enerji, .7 PF); harita sürümlü, eski kayıtlar taşınır | İlk liste bir sütun kaymıştı; WALK ve web arayüzü karşılaştırması gerçek dizilimi gösterdi | İlk liste; konumla (sıra ile) eşleme — Şalter değerleri OID ile eşler | Ürün sahibi, 09.12.2026 |
| D11 | Çıkış adları `{taban}.2.10.1.2.n`'den; boş ad → "Çıkış n" | Tanılama WALK'unda adlar burada, web arayüzüyle aynı; `.2.1.1.2.n` akımdır | Eski koddaki `.2.1.1.2.n` (ad sanılıyordu); yerel ad girme | Ürün sahibi, 10.12.2026 |
| D8 | Kendi test koşucusu, arayüz duman testi + ekran görüntüleri | Vision ile aynı düzen; Linux'taki geliştirici arayüzü derlemeden görebilsin | Test çatısı paketi | Oturum kararı 09.12.2026 |

## Ürün ve arayüz

| # | Karar | Neden |
|---|---|---|
| P1 | Çıkış detayı ayrı pencere değil, sağdan açılan panel | Çok pencere ve kapanma sorunu kalmaz; pano görünür kalır |
| P2 | Kapatma ve yeniden başlatma onaylı, odak Vazgeç'te | Yanlış tıklama bir sunucuyu kapatmasın |
| P3 | Kartta toggle anahtarı yerine Aç / Kapat düğmesi | Anahtar yanlışlıkla çevrilebilir; düğme + onay daha güvenli |
| P4 | Kilitli çıkışlar (cihaz başına) | Çekirdek switch, güvenlik duvarı gibi çıkışlar arayüzden kapatılamasın |
| P5 | Yeniden başlatma değeri doğrulanana kadar 0 (düğme kapalı) | SET için yalnız 1 / 2 değerleri biliniyor |
| P6 | Koyu tema varsayılan, açık tema düğmesi | İlk istem |
| P7 | Arayüz dili Türkçe; çoklu dil şimdilik yok | Ürün sahibi kararı 09.12.2026 |
| P9 | Ayarlar'da cihaz listesi + form (öneri A, tuvalde onaylandı); üst çubuktaki IP kutusu kalır, yeni IP kaydedilsin mi diye sorulur | Birden çok PDU var; yeni cihaz yanlışlıkla kaydedilmesin; IP bir kez yazılsın (ürün sahibi, 10.12.2026) |
| P8 | Simülatör (demo) cihaz listesinden kaldırıldı; sahte cihaz yalnız testlerde | Uygulama gerçek cihazda doğrulandı; listede gereksiz seçenek kalmasın (ürün sahibi, 10.12.2026) |
| P10 | Uygulama simgesi: topraklı priz (B), kehribar palet; isim Şalter kalır. 24 px ve altı için sadeleştirilmiş çizim `.ico` içinde ayrı karedir; üst çubuktaki logo aynı çizimin XAML hali | Simge çalışması v2 ve karar ekranı (tuval); PDU'nun işi olan çıkışları anlatır. Kehribar mavi Windows simgeleri arasında ayrışır (ürün sahibi, 10.12.2026; renk ürün sahibi belirtmediği için öneriyle seçildi) |
