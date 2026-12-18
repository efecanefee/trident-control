# HP Victus / Omen fan denetimi

## Sorun

Birçok Victus ve Omen modeli prize takılınca daha yüksek güç sınırına ve daha sert bir fan eğrisine geçer. Pilde işlemci az güç çektiği için fan sessizdir; prizde boşta bile fan döner.

## Neden fanları tamamen kapatmıyoruz

Bu cihazlarda işlemci ve ekran kartı ağır yükte birkaç saniyede 90 °C'yi geçebilir. Fan dururken ısı yükselirse işlemci kendini yavaşlatır (FPS düşer), uzun vadede de pil, menteşe çevresi ve VRM bileşenleri yıpranır. Bu yüzden sessiz mod fanı en düşük seviyeye indirir, sıcaklık sınırında otomatiğe döner, ve ısı okunamazsa hiç açılmaz.

## Arayüz

HP, BIOS'a `root\wmi` altındaki `hpqBIntM` sınıfıyla erişim verir. Girdi `hpqBDataIn` yapısıdır:

| Alan | Değer |
|---|---|
| Sign | "SECU" |
| Command | 0x20008 (oyun komutları) |
| CommandType | aşağıdaki tablo |
| Size | veri baytı sayısı |
| hpqBData | veri; dizinin boyu Size ile aynı olmalı, yoksa WMI "Invalid parameter" döner |

Çıktı boyutuna göre `hpqBIOSInt0/4/128/1024/4096` yöntemlerinden biri çağrılır.

| CommandType | Anlamı |
|---|---|
| 0x10 | Fan sayısı; manuel modu canlı tutmak için de kullanılır |
| 0x11 | Fan hızı (klasik) |
| 0x1A | Termal profil ayarla: veri {0xFF, profil} |
| 0x26 / 0x27 | Maksimum fan oku / ayarla |
| 0x28 | Sistem tasarım verisi; 4. bayt termal politika sürümü |
| 0x2D / 0x2E | Victus S fan hızı oku / ayarla (100 rpm birimi, 0 = otomatik) |
| 0x2F | Victus S fan tablosu: 2 bayt başlık, sonra üçlüler (işlemci fanı, ekran kartı fanı, ses) |

Termal profiller: klasik Victus Varsayılan 0x00, Performans 0x01, Sessiz 0x03. Victus S: Varsayılan 0x00, Performans 0x01. Omen v1: Varsayılan 0x30, Performans 0x31 (ikisinde de sessiz profil yok, sessizlik fan tablosunun en düşük seviyesiyle sağlanır). Omen v0: 0, 1, 2 (serin).

Firmware, elle verilen fan seviyesini 120 saniye sonra kendi moduna döndürür. Uygulama bu yüzden 90 saniyede bir canlı tutma komutu yollar. Uygulama çökerse bu güvenlik ağı fanları geri açar.

## Denenen cihaz

Victus 16-s0xxx, anakart 8BD4 (17 Aralık 2026): 0x28, 0x2D, 0x2F ve 0x26 okuma komutları çalışıyor, politika sürümü 1. Tablonun en düşük dönen seviyesi 1800 / 2100 rpm. 0x2D dönen fanda gerçek hızı veriyor (3200 / 3500 rpm okundu), boşta 0 dönmesi fanların gerçekten durduğunu gösterir; BIOS'ta "Fan Always On" kapalı. Pil için sabit %80 sınırı yok, HP'nin "Adaptive Battery Extender" ayarı açık. Yazma komutları denendi: Serinlet (0x27 tam hız) fanları hızlandırıyor, otomatiğe dönüş çalışıyor (18 Aralık 2026).

Bu tablo Linux çekirdeğindeki `hp-wmi` sürücüsünün davranışından ve topluluk araçlarından derlendi. Bu projedeki kod sıfırdan yazıldı; her cihazda önce `tools/hp-wmi-probe.ps1` ile doğrulanmalı.

## Kendi başına deneyebileceklerin

- HP Destek Asistanı'ndan BIOS ve sürücü güncellemesi.
- Bazı modellerde BIOS'ta "Fan Always On" seçeneği var; açıksa kapatmak boştaki fan sesini azaltabilir.
- OMEN Gaming Hub'da "Sessiz" ya da "Dengeli" mod.
- Fan ızgarası temizliği; birkaç yıllık cihazda termal macun yenileme.
