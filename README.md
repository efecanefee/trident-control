<p align="center">
  <img src="docs/gorseller/baslik.png" alt="TridentControl" width="100%">
</p>

<p align="center">
  <a href="https://github.com/efecanefee/trident-control/releases/latest"><img src="https://img.shields.io/github/v/release/efecanefee/trident-control?label=s%C3%BCr%C3%BCm&color=087CC1" alt="Sürüm"></a>
  <img src="https://img.shields.io/badge/Windows-10%20%7C%2011-13B8F5" alt="Windows 10 ve 11">
  <img src="https://img.shields.io/badge/.NET-10-64CEFF" alt=".NET 10">
  <a href="LICENSE"><img src="https://img.shields.io/badge/lisans-MIT-1D405C" alt="MIT lisansı"></a>
</p>

<p align="center">
  <a href="https://github.com/efecanefee/trident-control/releases/latest"><b>İndir</b></a> ·
  <a href="#neler-yapar">Neler yapar</a> ·
  <a href="#hangi-bilgisayarda-ne-çalışır">Uyumluluk</a> ·
  <a href="#english">English</a>
</p>

Windows için açık kaynak, geri alınabilir bir oyun ve sistem ayar aracı. Tek tıkla **Oyun**, **Tasarruf**, **Sessiz** ve **Serinlet** profilleri; canlı sıcaklık ve kullanım grafikleri. Değiştirdiği her ayarın eski halini saklar ve tek tuşla geri döner.

![Genel Bakış](docs/gorseller/genel-bakis.png)

## İndir ve çalıştır

1. [Releases](https://github.com/efecanefee/trident-control/releases/latest) sayfasından `TridentControl.exe` dosyasını indir. Kurulum yok, tek dosya.
2. Çift tıkla. Exe imzalı olmadığı için Windows "Bilgisayarınız korundu" uyarısı gösterebilir: **Ek bilgi**, sonra **Yine de çalıştır**'a bas. İstersen indirdiğin dosyanın SHA256 özetini Releases sayfasındaki `.sha256` dosyasıyla karşılaştır.
3. Uygulama yönetici izni ister; kayıt defteri, servis ve güç planı ayarlarına yazmak için gerekir.

İlk açılışta kısa bir tanıtım çıkar. TridentControl bundan sonra Windows ile birlikte saatin yanındaki simgede başlar ve pencereyi kapatınca orada çalışmayı sürdürür. İkisi de **Ayarlar > Genel**'den kapatılır.

Kaldırmak için **Ayarlar > Hakkında > Uygulamayı kaldır**: her ayarı eski haline getirir, Windows ile başlamayı kapatır ve bıraktığı dosyaları siler. Sonra exe'yi silmen yeterli.

### Sorun olursa

- Altta her sayfada duran **Tümünü geri al**, TridentControl'ün değiştirdiği her şeyi ilk haline döndürür. Oyun profili ilk açılışta Windows'un kendi geri yükleme noktasını da oluşturur.
- Uygulama sessiz moddayken çökerse ya da elektrik kesilirse, bir sonraki açılışta işlemci sınırı ve güç modu kendiliğinden eski haline döner. HP fanları zaten en geç 120 saniyede kendi moduna geçer.
- Sorunu [GitHub Issues](https://github.com/efecanefee/trident-control/issues)'ta bildir ve **Ayarlar > Hakkında > Hata günlüğünü göster** ile açılan `hata.log` dosyasını ekle. Dosyada adın, kullanıcı adın ya da seri numaran yazmaz.
- Bazı antivirüsler imzasız ve servis ayarı değiştiren programlara temkinli yaklaşır. Exe'yi yalnızca bu sayfanın Releases bölümünden indir; kaynak kodun tamamı burada.

## Neler yapar

- **Genel Bakış:** işlemci ve ekran kartının sıcaklığı, kullanımı ve frekansı canlı; 1 dakikadan 1 saate grafikler; tek tık profiller ve fan kartı.
- **Oyun:** seçtiğin arka plan programlarını kapatıp bellek açar; oyun önceliği, Game DVR, kullanılmayan servisler, veri toplama ve Windows güç modu ayarlarını tek tıkla uygular. Kapatınca yalnızca onun değiştirdikleri geri döner.
- **Tasarruf:** işlemci turbosunu prizde ve pilde kapatır.
- **Sessiz:** işlemciyi pildeki gibi sınırlar (turbo kapalı, en çok %80) ve Windows güç modunu "En iyi güç verimliliği"ne alır. Fan denetimi olan HP'lerde fanları da durdurur ya da en düşük hızda tutar (Soğutma sayfasında seçilir).
- **Serinlet, Erken fan, Elle:** fanları 3 dakika tam hızda döndürme, 75 °C'de erken devreye sokma ve BIOS tablosundan seviye seçme (yalnızca fan denetimi olan HP'ler).
- **Oyunu tanıma:** oyun başlayınca Oyun profilini açar, bitince kapatır.
- **Windows ayarları:** oyun, servis, gizlilik, masaüstü ve Windows Update ayarları tek tek. Anahtar özelliğin gerçek durumunu gösterir; her açıklama açıkken ve kapatınca ne olacağını söyler.
- **İzleme:** canlı grafikler, son 24 saatin ısı ve fan geçmişi, FPS kaydı (PresentMon) ve önce/sonra karşılaştırması, Windows gecikmesi, CS2 sunucularına ping, fare hızı, darboğaz arayan sistem kontrolü.
- **Araçlar:** açılışta başlayan programlar, 40'tan fazla programı winget ile kurma, geçici dosya ve önbellek temizliği, Windows dosyalarını onarma, sorunlu sürücüleri bulma, geri yükleme noktası.
- **Tepsi ve kısayol:** Ctrl + Alt + Q oyun içindeyken de Sessiz'i açıp kapatır; prize takınca Sessiz'i önerir. Koyu ve açık tema, profil dışa ve içe aktarma.

## Ekranlar

| Profiller | Soğutma |
|---|---|
| ![Profiller](docs/gorseller/profiller.png) | ![Soğutma](docs/gorseller/sogutma.png) |
| **Windows ayarları** | **İzleme** |
| ![Windows ayarları](docs/gorseller/windows-ayarlari.png) | ![İzleme](docs/gorseller/izleme.png) |

Windows ayarlarında her anahtar özelliğin gerçek durumunu gösterir; açıklama, açıkken ve kapatınca ne olacağını söyler. Sistem kontrolü bilgisayarı yavaşlatan gerçek darboğazları arar:

![Sistem kontrolü](docs/gorseller/sistem-kontrolu.png)

## Hangi bilgisayarda ne çalışır

| Özellik | HP Victus S / yeni Omen | Diğer HP, MSI, ASUS, Monster, Lenovo, Dell… |
|---|---|---|
| Profiller, Windows ayarları, izleme, araçlar | ✓ | ✓ |
| Sessiz: işlemci sınırı ve Windows güç modu | ✓ | ✓ |
| Sessiz: fanları durdurma ya da en düşük hız | ✓ | — |
| Serinlet, Erken fan, Elle | ✓ | — |
| Fan hızını okuma | ✓ | — |
| İşlemci sıcaklığı | ✓ | Bilgisayar Windows'a bildiriyorsa |
| Ekran kartı sıcaklığı | NVIDIA | NVIDIA |

Windows güç modu (Ayarlar > Sistem > Güç'teki seçim) markadan bağımsızdır; ASUS, MSI, Lenovo ve Dell gibi pek çok üretici kendi fan profilini bu seçime bağlar, bu yüzden Sessiz ve Oyun çoğu bilgisayarda fan sesini de etkiler. Fanlara doğrudan komut ise yalnızca HP'nin BIOS arayüzüyle verilir; MSI, ASUS ve Monster'ın fan denetimi çekirdek sürücüsü ya da üreticinin kendi programını gerektirir ve TridentControl çekirdek sürücüsü kurmaz.

Fan denetimi olan bilgisayarda Sessiz, ısı okunamazsa açılmaz. Fan denetimi olmayan bilgisayarda Sessiz yalnızca işlemciyi sınırladığı için ısı okunmasa da açılır; sınır bilgisayarı yalnızca serinletir.

Yeni bir HP'de `tools/hp-wmi-probe.ps1` betiğini yönetici olarak çalıştırınca hangi fan komutlarının desteklendiği görünür; betik yalnızca okur. Ayrıntılar: [docs/FAN.md](docs/FAN.md).

## Güvenlik ilkeleri

1. Her ayar açık bir JSON kataloğunda durur (`catalog/`). Şifreli ya da gizli ayar paketi yoktur.
2. Bir ayar değişmeden önce ilk hali `%ProgramData%\TridentControl\backup.json` dosyasına yazılır. Her anahtar ve "Tümünü geri al" bu yedekten döner.
3. Windows Defender, Windows Update, güvenlik duvarı, olay günlüğü ve hile koruma servisleri (Vanguard, EasyAntiCheat, BattlEye) katalogda yasaktır; doğrulama bunları reddeder. Windows Update yalnızca ertelenebilir, kapatılamaz.
4. Çekirdek sürücüsü kurulmaz. Isı ACPI ve `nvidia-smi` üzerinden okunur, HP fanları HP'nin kendi BIOS WMI arayüzüyle yönetilir.
5. Sessiz modda fanlar durdurulsa da ısı izlenir: işlemci 90 °C ya da ekran kartı 80 °C olursa fanlar hemen otomatiğe döner, ısı 10 °C düşüp 30 saniye öyle kalınca yeniden sessize geçilir. Uygulama kapanınca fanlar otomatiğe döner; uygulama çökerse HP firmware'i en geç 120 saniyede kendi moduna geçer.
6. Geri alınamayan tek işler temizlik, program kurma ve OneDrive'ı kaldırmadır; "Tümünü geri al" bunları kapsamaz.
7. TridentControl veri toplamaz. İnternete yalnızca sen "Güncellemeleri denetle"ye, ping ölçümüne ya da program kurmaya basınca çıkar.

## Derleme

Gerekenler: Windows 10/11, .NET 10 SDK.

```powershell
dotnet build -c Release
dotnet test
dotnet run --project src/TridentControl.App
```

Tek dosyalık exe:

```powershell
dotnet publish src/TridentControl.App -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeAllContentForSelfExtract=true -p:IncludeNativeLibrariesForSelfExtract=true -o yayin
```

`v` ile başlayan bir etiket (ör. `v1.0.0`) push edilince GitHub Actions exe'yi derleyip Releases sayfasına koyar.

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

TridentControl is an open, reversible gaming and system tuning tool for Windows: one-click Game, Saver, Quiet and Cool profiles, live temperature and load graphs, and a backup of every value it changes so everything can be undone.

- **Download:** grab `TridentControl.exe` from [Releases](https://github.com/efecanefee/trident-control/releases/latest). It is a single unsigned file, so Windows SmartScreen may warn; choose *More info*, then *Run anyway*. It asks for administrator rights.
- **Runs in the background:** after the first launch it starts with Windows in the tray and keeps running when the window is closed. Both can be turned off in Settings > General. Settings > About > Uninstall reverts everything and removes its files.
- **Quiet mode:** limits the CPU as on battery and switches the Windows power mode to best efficiency, which many vendors (ASUS, MSI, Lenovo, Dell) tie to their fan profile. On HP Victus S / new Omen it also stops the fans or holds them at the lowest speed, and hands them back to automatic at 90 °C CPU or 80 °C GPU.
- **Direct fan control** (Cool, Early fan, Manual) works only on HP models with the BIOS fan interface. MSI, ASUS and Monster fan control would need a kernel driver, which TridentControl never installs.
- **Settings, measurements and tools:** tweaks from an open JSON catalog, PresentMon FPS capture, wake latency, CS2 ping, system check, startup manager, winget installer, cleanup.

Never touched: Defender, Windows Update, firewall, event log, anti-cheat services. No kernel driver, no telemetry.

Build: `dotnet build -c Release`, `dotnet test`, `dotnet run --project src/TridentControl.App` on Windows with the .NET 10 SDK. License: MIT.
