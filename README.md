# TridentControl

Windows için açık kaynak, geri alınabilir bir oyun ve geliştirici ayar aracı. HP Victus ve Omen dizüstülerinde tek tuşla, ısıya karşı korumalı sessiz fan modu sunar.

[English below](#english)

## Neler yapar

- **Arayüz:** koyu lacivert ve elektrik mavisi tema (açık tema da var), beş bölüm: Genel Bakış, Performans, Soğutma, İzleme, Ayarlar. İşlemci ve ekran kartının sıcaklığı, kullanımı ve frekansı canlı; 1 dakikadan 1 saate grafikler.
- **Sessiz mod:** prize takılıyken işlemciyi pildeki gibi sınırlar (turbo kapalı, en çok %80 hız). Fanlara komut vermez; bilgisayar soğuyunca fanları kendisi yavaşlatır ya da durdurur. İşlemci 90 °C ya da ekran kartı 80 °C olursa sınır hemen kalkar, ısı 10 °C düşüp 30 saniye öyle kalınca yeniden sessize geçer.
- **Oyun modu:** seçtiğin arka plan programlarını kapatıp bellek açar, oyun önceliği, Game DVR, kullanılmayan servisler ve veri toplama ayarlarını tek tıkla uygular. Ana ekranda neyin değiştiği hemen görünür.
- **Tasarruf modu:** işlemci turbosunu prizde ve pilde kapatır; kapatınca eski değer döner.
- **Serinlet:** fanları 3 dakika tam hızda döndürür, sonra otomatiğe bırakır (Victus S ve yeni Omen).
- **Erken fan:** bilgisayar fanı geç açıyorsa 75 °C'de devreye sokar, 85 °C'de en yüksek seviyeye çıkar (aynı HP modelleri).
- **Elle fan:** BIOS fan tablosundan seviye seçilir; 85 °C'de kendiliğinden otomatiğe döner (aynı HP modelleri).
- **Oyunu tanıma:** oyun başlayınca Oyun modunu açar, bitince kapatır. Liste Windows'un kendi oyun kaydından gelir.
- **Isı geçmişi ve hatırlatmalar:** son 24 saatin grafiği; pildeyken harici kart hep açıksa ve pil %80 dolunca bildirim.
- **Soğutma uyarısı:** bilgisayar boştayken çok sıcaksa ya da sıcakken fan hızı 0 okunuyorsa uyarır. Sessiz mod bu durumda açılmaz.
- **Ayarlar:** oyun, servis, gizlilik, masaüstü ve Windows Update ayarları tek tek açılıp kapanır. MSI modu ve ağ ayarları yalnızca bilgisayarın desteklediği aygıtlara uygulanır.
- **Sistem:** yenileme hızı, bellek modülleri, disk, sürücü yaşı gibi gerçek darboğazları arar; oyundan önce bellek açar.
- **Ekran kartı:** NVIDIA kartta canlı sıcaklık, kullanım, saat, bellek ve güç grafikleri; Denetim Masası rehberi.
- **Ölçüm:** PresentMon ile FPS kaydı ve önce/sonra karşılaştırması, Windows gecikmesi, CS2 sunucularına ping, fare hızı.
- **Açılış, programlar, araçlar:** açılışta başlayanları yönetir, 40'tan fazla programı winget ile kurar, geçici dosyaları temizler, sistemi onarır, sorunlu sürücüleri bulur.
- **Geliştirici modu:** uzun dosya yolları, geliştirici modu, dosya uzantılarını gösterme; açık portlar ve araç sürümleri.
- **Tepsi ve kısayol:** Ctrl + Alt + Q oyun içindeyken de sessiz modu açar; prize takınca önerir. Açık ve koyu tema, profil dışa ve içe aktarma. Windows ile tepside başlayabilir.
- **Yapay zekâ ile tanı (isteğe bağlı):** bilgisayarın anonim bir özetini gösterir, sen onaylarsan kendi Anthropic hesabınla gönderip öneri alır.

## Güvenlik ilkeleri

1. Her ayar açık bir JSON kataloğunda durur (`catalog/`). Şifreli ya da gizli ayar paketi yoktur.
2. Bir ayar değişmeden önce ilk hali `%ProgramData%\TridentControl\backup.json` dosyasına yazılır. Her anahtar ve "Tümünü geri al" bu yedekten döner.
3. Windows Defender, Windows Update, güvenlik duvarı, olay günlüğü ve hile koruma servisleri (Vanguard, EasyAntiCheat, BattlEye) katalogda yasaktır; doğrulama bunları reddeder. Aynı sonucu veren kayıt yolları da (çekirdek yalıtımı, güncellemeyi kapatma, güvenlik duvarı) reddedilir. Windows Update yalnızca ertelenebilir, kapatılamaz.
4. Çekirdek sürücüsü kurulmaz. Isı ACPI ve `nvidia-smi` üzerinden okunur, fanlar HP'nin kendi BIOS WMI arayüzüyle yönetilir.
5. Uygulama fanı hiçbir zaman kendisi durdurmaz; durdurma kararı bilgisayarın kendi fan ayarındadır. Isı okunamazsa sessiz mod açılmaz; uygulama kapanınca fanlar otomatiğe döner, uygulama çökerse HP firmware'i en geç 120 saniyede kendi moduna geçer.
6. Geri alınamayan tek işler temizlik, program kurma ve OneDrive'ı kaldırmadır; "Tümünü geri al" bunları kapsamaz.

## Sessiz mod nasıl çalışır

| Cihaz | Yol |
|---|---|
| Bütün bilgisayarlar | Prizdeyken işlemci turbosu kapanır, en yüksek hız %80'e iner; fan bilgisayarın kendi ayarında kalır |
| HP Victus S / Omen (yeni) | Ek olarak Serinlet ve erken fan, BIOS fan komutlarıyla |

Yeni bir cihazda önce `tools/hp-wmi-probe.ps1` betiğini yönetici olarak çalıştır. Betik yalnızca okur ve cihazın hangi komutları desteklediğini gösterir. Ayrıntılar: [docs/FAN.md](docs/FAN.md).

### Başka bilgisayarlarda

Modlar, ayarlar, ölçüm, temizlik, oyun tanıma, ısı geçmişi ve hatırlatmalar her Windows 10/11'de çalışır. Serinlet ve erken fan yalnızca tanınan HP Victus S ve yeni Omen modellerinde açılır; diğerlerinde gizlenir ve Bakım > Sistem sayfası neyin desteklendiğini yazar. Sıcaklığı Windows'a bildirmeyen bilgisayarda sessiz mod açılmaz.

## Derleme

Gerekenler: Windows 10/11, .NET 10 SDK.

```powershell
dotnet build -c Release
dotnet test
dotnet run --project src/TridentControl.App
```

Uygulama yönetici izni ister, çünkü kayıt defteri (HKLM), servis ve güç planı ayarlarına yazar.

Yapay zekâ özelliği için: `ant auth login` ya da `ANTHROPIC_API_KEY` ortam değişkeni.

## MCP sunucusu

`trident-mcp` sıcaklık, ekran kartı, sistem kontrolü, ayar durumu, açılış programları ve açık portları bir yapay zekâ istemcisine okutur. Ayar değiştiren aracı yoktur, ağa bağlanmaz.

```json
{ "mcpServers": { "trident": { "command": "C:\\yol\\trident-mcp.exe" } } }
```

## Proje yapısı

```
catalog/                 ayar kataloğu (JSON, düz metin)
src/TridentControl.Core/      yedek, ayar motoru, güç planı, sensörler, fan, ölçüm, geliştirici araçları, yapay zekâ
src/TridentControl.App/       WPF arayüz
src/TridentControl.Mcp/       salt okunur yerel MCP sunucusu
data/                    winget program listesi
tests/                   xUnit testleri
tools/                   hp-wmi-probe.ps1 (salt okunur), rename.ps1
docs/                    fan araştırması ve mimari notları
```

## Katkı

Yeni bir ayar eklemek için `catalog/` altındaki JSON dosyasına bir öğe ekle; `risk` yalnızca `low` ya da `medium` olabilir. Testler katalog kurallarını denetler.

## Lisans

MIT. Bkz. [LICENSE](LICENSE).

---

## English

TridentControl is an open, reversible gaming and developer tuning tool for Windows, with a one-click, temperature-guarded quiet fan mode for HP Victus and Omen laptops.

- **Quiet mode:** drops the fans to their lowest level while on AC power. If the CPU reaches 90 °C or the GPU 80 °C, the fans go back to automatic at once; they return to quiet after cooling 10 °C for 30 seconds.
- **Game mode, services, privacy, desktop and developer settings:** well-known, low-risk tweaks from an open JSON catalog. Every change is backed up first and can be undone one by one or all at once.
- **Measurements:** PresentMon capture and before/after comparison, wake latency, ping to CS2 relays, mouse report rate.
- **System check, live NVIDIA graphs, startup manager, winget installer, cleanup tools,** tray icon with a global hotkey, light and dark themes, and a read-only local MCP server.
- **Optional AI diagnosis** that sends an anonymized, user-reviewed system summary with your own Anthropic account.

Never touched: Defender, Windows Update, firewall, event log, anti-cheat services. No kernel driver. Fans are never fully stopped.

Build: `dotnet build -c Release`, `dotnet test`, `dotnet run --project src/TridentControl.App` on Windows with the .NET 10 SDK. License: MIT.
