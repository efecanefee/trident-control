# TridentControl

Windows için açık kaynak, geri alınabilir bir oyun ve geliştirici ayar aracı. HP Victus ve Omen dizüstülerinde tek tuşla, ısıya karşı korumalı sessiz fan modu sunar.

[English below](#english)

## Neler yapar

- **Sessiz mod:** Prize takılıyken bağıran fanları tek anahtarla en düşük seviyeye indirir. İşlemci 90 °C ya da ekran kartı 80 °C olursa fanlar hemen kendi ayarına döner. Isı 10 °C düşüp 30 saniye öyle kalınca yeniden sessize geçer.
- **Oyun modu:** Windows oyun modu, Game DVR, donanım hızlandırmalı GPU zamanlaması gibi bilinen, düşük riskli ayarlar.
- **Geliştirici modu:** uzun dosya yolları, geliştirici modu, dosya uzantılarını gösterme; açık portlar, araç sürümleri, WSL bellek ayarı.
- **Önce ve sonra ölçümü:** iki PresentMon kaydını karşılaştırır: ortalama FPS, %1 ve %0,1 düşük FPS, takılma sayısı.
- **Yapay zekâ ile tanı (isteğe bağlı):** bilgisayarın anonim bir özetini gösterir, sen onaylarsan kendi Anthropic hesabınla gönderip öneri alır.

## Güvenlik ilkeleri

1. Her ayar açık bir JSON kataloğunda durur (`catalog/`). Şifreli ya da gizli ayar paketi yoktur.
2. Bir ayar değişmeden önce ilk hali `%ProgramData%\TridentControl\backup.json` dosyasına yazılır. Her anahtar ve "Tümünü geri al" bu yedekten döner.
3. Windows Defender, Windows Update, güvenlik duvarı, olay günlüğü ve hile koruma servisleri (Vanguard, EasyAntiCheat, BattlEye) katalogda yasaktır; doğrulama bunları reddeder.
4. Çekirdek sürücüsü kurulmaz. Isı ACPI ve `nvidia-smi` üzerinden okunur, fanlar HP'nin kendi BIOS WMI arayüzüyle yönetilir.
5. Fanlar asla tamamen durdurulmaz. Isı okunamazsa sessiz mod açılmaz; uygulama kapanınca fanlar otomatiğe döner, uygulama çökerse HP firmware'i en geç 120 saniyede kendi moduna geçer.

## Sessiz mod nasıl çalışır

| Cihaz | Yol |
|---|---|
| HP Victus (klasik) | BIOS termal profili "Quiet" (0x03) |
| HP Victus S / Omen (yeni) | Varsayılan termal profil + fan seviyesi elle, 90 sn'de bir tazelenir |
| Diğer bilgisayarlar | Güç planında prizdeyken işlemci boost'u kapatılır; fanlar ısı düştükçe yavaşlar |

Yeni bir cihazda önce `tools/hp-wmi-probe.ps1` betiğini yönetici olarak çalıştır. Betik yalnızca okur ve cihazın hangi komutları desteklediğini gösterir. Ayrıntılar: [docs/FAN.md](docs/FAN.md).

## Derleme

Gerekenler: Windows 10/11, .NET 10 SDK.

```powershell
dotnet build -c Release
dotnet test
dotnet run --project src/TridentControl.App
```

Uygulama yönetici izni ister, çünkü kayıt defteri (HKLM), servis ve güç planı ayarlarına yazar.

Yapay zekâ özelliği için: `ant auth login` ya da `ANTHROPIC_API_KEY` ortam değişkeni.

## Proje yapısı

```
catalog/                 ayar kataloğu (JSON, düz metin)
src/TridentControl.Core/      yedek, ayar motoru, güç planı, sensörler, fan, ölçüm, geliştirici araçları, yapay zekâ
src/TridentControl.App/       WPF arayüz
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
- **Game mode, developer mode:** well-known, low-risk tweaks from an open JSON catalog. Every change is backed up first and can be undone one by one or all at once.
- **Before/after benchmark** from two PresentMon CSV captures.
- **Optional AI diagnosis** that sends an anonymized, user-reviewed system summary with your own Anthropic account.

Never touched: Defender, Windows Update, firewall, event log, anti-cheat services. No kernel driver. Fans are never fully stopped.

Build: `dotnet build -c Release`, `dotnet test`, `dotnet run --project src/TridentControl.App` on Windows with the .NET 10 SDK. License: MIT.
