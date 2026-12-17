# Şalter 1.0

İlk sürüm.

- ATEN PDU'ya SNMP (v2c, istenirse v1) ile bağlanma; IP doğrulama, otomatik yeniden bağlanma
- Pano: PDU toplam akım / gerilim / güç / enerji, 16 çıkış kartı, 2 saniyede bir yenileme, durum filtresi
- Çıkış aç / kapat (kapatmada onay), kilitli çıkışlar
- Sağdan açılan detay paneli: saniyede bir yenilenen değerler, güç grafiği, çıkış OID'leri
- Koyu / açık tema, cihazın web arayüzünü açma
- Tanılama sayfası: GET / GETNEXT / WALK / SET ile cihazın ham yanıtları
- Ayarlar: birden çok cihaz, OID haritası ve ölçekler, kontrol değerleri, akım uyarı eşiği
- Birden çok PDU: Ayarlar'da cihaz listesi, cihaz ekleme / silme, bağlantı testi, son bağlantı durumu
- Ölçümleri CSV'ye aktarma, dönen günlük dosyası

- Çıkış durum / kontrol OID'leri sabit tablodan (9–16. çıkışlar .2.11.0–.2.18.0); Ayarlar'dan çıkış başına düzenlenebilir
- Çıkış değerleri cihazda doğrulanan OID'lerden (akım .2, gerilim .3, güç .4, enerji .5, güç faktörü .7); eski ayarlar otomatik taşınır

- Çıkış adları cihazdan (`.2.10.1.2.n`); adı olmayan çıkışta "Çıkış n"

- Pano sıkışık düzende: 16 çıkış özetle birlikte 1920 × 1080 ekranda kaydırmadan görünür
- Kapalı çıkış kartı farklı zemin ve soluk içerikle gösterilir (iki temada)

Gerçek cihazda doğrulanacaklar: değerlerin ölçeği, yeniden başlatma komut değeri.
