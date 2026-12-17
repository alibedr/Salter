# Şalter

ATEN PDU (akıllı güç dağıtım ünitesi) cihazlarını SNMP üzerinden canlı izleyen ve 16 çıkışını uzaktan açıp kapatan
Windows masaüstü uygulaması.

![Şalter simgesi](docs/simge.png)

## Kurulum

1. [Releases](https://github.com/alibedr/Salter/releases) sayfasından `Salter.zip`'i indirin.
2. Açın, `Salter.exe`'yi çalıştırın. Kurulum gerekmez; Windows 10 / 11'de hazır gelen .NET Framework 4.6.1+ yeterlidir.

Güncel sürümün çalışır hali depoda da durur: [`release/Salter/`](release/Salter/) (`Salter.exe`) ve sürüm notları
[`release/SurumNotlari.md`](release/SurumNotlari.md). Eski sürümlerin derlenmiş halleri tutulmaz.

## Kullanım

- **Bağlanma:** Üst çubuğa PDU'nun IP adresini yazıp **Bağlan**'a (ya da Enter'a) basın. Bağlantı durumu yanındaki
  rozette görünür; bağlantı koparsa uygulama kendiliğinden yeniden dener.
- **Pano:** Üstte PDU'nun toplam akım, gerilim, güç ve enerji değerleri; altta 16 çıkışın kartları (2 saniyede bir
  yenilenir). Filtreyle yalnız açık, kapalı ya da uyarıdaki çıkışlar gösterilebilir.
- **Aç / Kapat:** Karttaki düğme. Kapatma onay ister. Kilitli çıkışlar (Ayarlar) arayüzden değiştirilemez.
- **Detay:** Karttaki **Detay** sağdan bir panel açar: saniyede bir yenilenen değerler, son 60 saniyenin güç grafiği,
  kontrol düğmeleri ve çıkışın OID'leri. Esc ile kapanır.
- **Web arayüzü:** Küre simgesi cihazın kendi web sayfasını tarayıcıda açar.
- **Tema:** Güneş / ay simgesi koyu ve açık tema arasında geçer.
- **CSV:** Son 10 dakikanın ölçümleri Excel'in açabileceği CSV dosyasına aktarılır.
- **Tanılama:** Cihaza istenen OID ile GET / GETNEXT / WALK / SET gönderip ham yanıtı görür. Bir değer yanlış ya da
  boş görünüyorsa önce buradan bakın.
- **Ayarlar › Cihazlar:** PDU listesi ve seçili cihazın ayarları (IP, community, SNMP sürümü, kilitli çıkışlar).
  "Cihaz ekle" ile yeni PDU eklenir, "Bağlantıyı test et" kaydetmeden dener. Üst çubuğa yeni bir IP yazıp bağlanırsanız
  bu IP'nin kaydedilmesi ya da yeni cihaz olarak eklenmesi sorulur.
- **Ayarlar › OID haritası / Genel:** OID'ler ve ölçekler, kontrol değerleri, akım uyarı eşiği (tüm cihazlar için ortak).

Ayarlar `%APPDATA%\Salter\ayarlar.xml`, günlükler `%APPDATA%\Salter\logs\` klasöründedir.

## Geliştirme

`Salter.sln` (Visual Studio 2019+, .NET Framework 4.6.1, WPF, dış paket yok). Belgeler: [docs/](docs/README.md).
Yapay zekâ asistanları için kurallar: [AGENTS.md](AGENTS.md), [CLAUDE.md](CLAUDE.md).
