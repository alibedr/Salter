# Arayüz

Tasarım önce bir tasarım tuvalinde (pano, detay paneli, açık tema, tanılama) onaylandı, sonra WPF'e aktarıldı.

## Tema

- `Themes/Dark.xaml`, `Themes/Light.xaml`: aynı anahtarlarla renkler (`BgBrush`, `PanelBrush`, `CardBrush`,
  `Card2Brush`, `LineBrush`, `TextBrush`, `MutedBrush`, `AccentBrush`, `OnBrush`, `OffBrush`, `WarnBrush`,
  `BadBrush` ve `…BgBrush` yüzeyleri, kapalı çıkış kartı için `OffCardBrush`, `OffCardLineBrush`,
  `OffContentOpacity`) ve gölgeler (`CardShadow`, `PopupShadow`).
- `ThemeManager.Apply("dark" | "light")` uygulama kaynaklarındaki ilk sözlüğü değiştirir. Stiller renklere
  `DynamicResource` ile bağlıdır: tema anında değişir. Başlık çubuğu DWM ile temaya uyar.
- Yeni bir renk gerekiyorsa iki temaya da aynı anahtarla eklenir; XAML'de sabit renk yazılmaz.

## Bileşenler (`Themes/Styles.xaml`, `Views/Controls.cs`)

| Ad | Kullanım |
|---|---|
| `Card` (ContentControl) | Gölgeli, yuvarlak köşeli kart. Gölge ayrı katmanda: yazı bulanıklaşmaz |
| `PrimaryButton`, `SecondaryButton`, `DangerButton`, `DangerSolidButton`, `GhostButton`, `IconButton` | Düğmeler |
| `SegmentRadio` + `SegmentGroup` | Sekme / filtre seçici |
| `Chip` (Tag = StatusTone) + `ChipDot` | Durum rozeti |
| `Input`, `MonoInput`, `IpInput`, `PasswordInput`, `Combo`, `Check`, `LoadBar` | Giriş alanları |
| `Icon` | 24×24 çizgi ikon (`Themes/Icons.xaml`), rengi üst denetimin yazı renginden |
| `Sparkline` | Mini güç grafiği (son 30 tam okuma ≈ 60 s). Detay panelinde `ShowHover`: fare üzerindeyken en yakın noktada kesikli çizgi, nokta ve "347 W · 14:05:32" etiketi (`Times` = `HistoryTimes`) |
| `ResponsiveGrid` | Genişliğe göre sütun (çıkışlar en çok 4, geniş pencerede 4×4); `Balanced` son satırda tek kart bırakmaz |

## Ekranlar

- **Pano:** özet kartları (cihaz, toplam akım + yük çubuğu, gerilim, toplam güç + grafik, enerji), çıkış filtresi
  (Tümü / Açık / Kapalı / Uyarı), CSV'ye aktarma, 16 çıkış kartı. Düzen sıkışıktır: özet ve 16 kart 1920 × 1080
  ekranda tam boy pencerede kaydırmadan sığar (duman testi `01b_pano_1920x1080` bunu ölçer). Kart (~145 px): numara,
  ad, kısa durum / kontrol OID'i (`{taban}.2.11.0`, üzerine gelince tam OID), kilit, durum; güç + mini grafik;
  akım · gerilim · GF · enerji tek satırda; Aç / Kapat ve Detay. Kapalı çıkışın kartı `OffCardBrush` zeminli ve
  içeriği soluktur (düğmeler soluklaşmaz).
- **Detay paneli:** sağdan açılır; canlı değerler (1 s), güç grafiği, Aç / Kapat / Yeniden başlat, teknik bilgi.
  Esc ya da karartılmış alana tıklama kapatır.
- **Onay penceresi:** kapatma, yeniden başlatma, tanılamadan SET ve cihaz silme için. Odak güvenli seçenekte (Vazgeç).
- **Bildirimler:** sağ altta, kendiliğinden kaybolur; arayüzü kilitlemez.
- **Tanılama:** GET / GETNEXT / WALK / SET, ham yanıt tablosu, yorum sütunu, kopyala / kaydet.
- **Ayarlar** (üç sekme):
  - **Cihazlar:** solda cihaz listesi (ad, IP, SNMP sürümü, kilit sayısı, son bağlantı; satırdan Bağlan ve onaylı
    Sil), sağda seçili cihazın formu (ad, IP, community, sürüm, Gelişmiş: port / zaman aşımı / tekrar / yoklama,
    kilitli çıkışlar cihazdan okunan adlarıyla). "Cihaz ekle" boş form açar; cihaz ancak Ekle'ye basınca kaydedilir.
    "Bağlantıyı test et" kaydetmeden PDU adını okur. Aynı IP iki kez eklenmez.
  - **OID haritası** ve **Genel** (kontrol değerleri, eşikler, günlük): tüm cihazlar için ortak, alttaki Kaydet ile.
- **Üst çubukta yeni IP:** kayıtlı olmayan bir IP ile bağlanınca sorulur: seçili cihaza kaydet / yeni cihaz olarak
  ekle / kaydetmeden bağlan (odak: kaydetmeden bağlan). IP başka bir kayıtlı cihazınsa soru sorulmadan o cihaza geçilir.

Klavye: Tab ile gezinme, odakta vurgu çerçevesi, IP kutusunda Enter = bağlan, OID kutusunda Enter = gönder,
Esc = panel / pencere kapat. Pencere en küçük 1024 × 660; üst çubuk dar pencerede iki satıra iner.
