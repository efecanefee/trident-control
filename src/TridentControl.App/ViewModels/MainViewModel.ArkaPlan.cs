using System.IO;
using System.Windows.Threading;
using TridentControl.Core;
using TridentControl.Core.Fan;
using TridentControl.Core.Sensors;
using TridentControl.Core.Sys;
using Forms = System.Windows.Forms;

namespace TridentControl.App.ViewModels;

/// <summary>Bilgisayarda bir özelliğin çalışıp çalışmadığı.</summary>
public sealed record Capability(string Name, bool Works, string Text);

/// <summary>Pencere tepsideyken de çalışanlar: oyun tanıma, erken fan, ısı geçmişi ve hatırlatmalar.</summary>
public sealed partial class MainViewModel
{
    private readonly DispatcherTimer _background = new() { Interval = TimeSpan.FromSeconds(5) };
    private readonly GameWatcher _games = new();
    private readonly BatteryReminder _battery = new();
    private HeatHistory _history = null!;
    private EarlyFanService _early = null!;
    private DateTimeOffset _lastMinute = DateTimeOffset.MinValue;
    private DateTimeOffset? _gameGoneSince;
    private bool _autoGame, _backgroundBusy;
    private string _skipGame = ""; // kullanıcı oyun sırasında modu kapattıysa o oyunda yeniden açma

    /// <summary>Başlık, metin, tıklayınca yapılacak iş.</summary>
    public event Action<string, string, Action?>? Notify;

    private void InitBackground()
    {
        _history = new HeatHistory(Path.Combine(AppSettings.Folder, "isi-gecmisi.csv"), DateTimeOffset.Now);
        _early = new EarlyFanService(_fan, _temps);
        _early.Changed += m => global::System.Windows.Application.Current?.Dispatcher.BeginInvoke(() => EarlyFanText = m);
        if (Settings.EarlyFan && !Preview) _early.Start();
        _background.Tick += async (_, _) => await BackgroundAsync();
        _background.Start();
    }

    private async Task BackgroundAsync()
    {
        if (_backgroundBusy) return;
        _backgroundBusy = true;
        try
        {
            if (Settings.AutoGame && !Preview) await WatchGameAsync();
            var now = DateTimeOffset.Now;
            if (now - _lastMinute < TimeSpan.FromMinutes(1)) return;
            _lastMinute = now;
            var p = await Task.Run(() =>
            {
                var r = _temps.Read();
                int? rpm = null;
                try { if (_fan.ReadFanRpm() is { Count: > 0 } f) rpm = f.Max(); } catch { /* hız yoksa grafik boş kalır */ }
                return new HeatPoint(now, r.CpuC, r.GpuC, rpm);
            });
            _history.Add(p);
            if (Page == "Son 24 saat") LoadHistory();

            var power = Forms.SystemInformation.PowerStatus;
            int? percent = power.BatteryChargeStatus.HasFlag(Forms.BatteryChargeStatus.NoSystemBattery) || power.BatteryLifePercent > 1 ? null : (int)Math.Round(power.BatteryLifePercent * 100);
            if (_battery.ShouldRemind(percent, power.PowerLineStatus == Forms.PowerLineStatus.Online) && Settings.RemindBattery)
                Notify?.Invoke("Pil %80 doldu", "Pilin ömrü için şimdi prizden çekebilirsin.", null);
        }
        catch (Exception ex) { Status = $"Arka plan kontrolü yapılamadı: {ex.Message}"; }
        finally { _backgroundBusy = false; }
    }

    // --- oyunu tanıma ---
    private async Task WatchGameAsync()
    {
        var game = await Task.Run(_games.Running);
        if (game is not null)
        {
            _gameGoneSince = null;
            if (_autoGame && !IsGame) { _autoGame = false; _skipGame = game; }
            if (Mode.Length > 0 || ModeBusy || _autoGame || game == _skipGame) return;
            _autoGame = true;
            await ToggleModeAsync("game", automatic: true);
            if (!IsGame) { _autoGame = false; _skipGame = game; return; } // açılamadıysa her 5 saniyede yeniden deneme
            ModeSummary = $"{game} açıldı, Oyun modu kendiliğinden devrede.";
            Notify?.Invoke("Oyun modu açık", $"{game} çalışıyor. Oyunu kapatınca mod da kapanır.", null);
            return;
        }
        _skipGame = "";
        if (!_autoGame) return;
        // Harita değişimi ya da yeniden başlatma sırasında mod kapanıp açılmasın.
        _gameGoneSince ??= DateTimeOffset.Now;
        if (DateTimeOffset.Now - _gameGoneSince < TimeSpan.FromSeconds(20) || ModeBusy) return;
        _gameGoneSince = null;
        _autoGame = false;
        if (IsGame) await ToggleModeAsync("game", automatic: true);
    }

    public bool AutoGame
    {
        get => Settings.AutoGame;
        set { Settings.AutoGame = value; Settings.Save(); Raise(); }
    }

    // --- erken fan ---
    private string _earlyFanText = "Bilgisayarın kendisi fanı geç açıyorsa 75°'de devreye sokar. Biraz daha fazla ses, daha düşük ısı.";
    public string EarlyFanText { get => _earlyFanText; private set => Set(ref _earlyFanText, value); }

    public bool EarlyFan
    {
        get => Settings.EarlyFan && CanCool;
        set
        {
            _ = SetCoolingAsync(value ? "early" : "auto");
            if (!value) EarlyFanText = "Kapalı. Fanlar bilgisayarın kendi ayarında.";
            Raise();
        }
    }

    /// <summary>Sessiz mod ya da Serinlet çalışırken bekler; ikisi de bitince kaldığı yerden sürer.</summary>
    private async Task SyncEarlyFanAsync()
    {
        var want = Settings.EarlyFan && !QuietOn && !IsCooling && !_manual.Running;
        if (want) _early.Start(); else await _early.StopAsync();
    }

    // --- ısı geçmişi ---
    private const int HistorySlots = 144; // 10 dakikalık dilimler // 5 dakikalık dilimler
    private IReadOnlyList<double?> _cpuHistory = [], _gpuHistory = [], _rpmHistory = [];
    private string _historyText = "";
    public int HistoryCapacity => HistorySlots;
    public IReadOnlyList<double?> CpuHistory { get => _cpuHistory; private set => Set(ref _cpuHistory, value); }
    public IReadOnlyList<double?> GpuHistory { get => _gpuHistory; private set => Set(ref _gpuHistory, value); }
    public IReadOnlyList<double?> RpmHistory { get => _rpmHistory; private set { Set(ref _rpmHistory, value); Raise(nameof(HasRpmHistory)); } }
    public IReadOnlyList<Views.GrafikSeri> HistoryTemps => [new("İşlemci", CpuHistory, "Seri1"), new("Ekran kartı", GpuHistory, "Seri2")];
    public IReadOnlyList<Views.GrafikSeri> HistoryRpm => [new("Fan", RpmHistory, "Seri1")];
    public bool HasRpmHistory => _rpmHistory.Any(v => v is not null);
    public string HistoryText { get => _historyText; private set => Set(ref _historyText, value); }

    private void LoadHistory()
    {
        var now = DateTimeOffset.Now;
        var points = _history.Points;
        CpuHistory = HeatHistory.Buckets(points, p => p.CpuC, now, HistorySlots);
        GpuHistory = HeatHistory.Buckets(points, p => p.GpuC, now, HistorySlots);
        RpmHistory = HeatHistory.Buckets(points, p => p.Rpm, now, HistorySlots);
        Raise(nameof(HistoryTemps)); Raise(nameof(HistoryRpm));
        var hot = points.Where(p => p.CpuC is not null || p.GpuC is not null).OrderByDescending(p => Math.Max(p.CpuC ?? 0, p.GpuC ?? 0)).FirstOrDefault();
        HistoryText = hot == default ? "Henüz kayıt yok. Uygulama açık ya da tepsideyken dakikada bir ölçülür."
            : $"En sıcak an {hot.At.ToLocalTime():d MMMM HH:mm}: {Math.Max(hot.CpuC ?? 0, hot.GpuC ?? 0):0}°. Uygulama kapalıyken ölçülmez, o aralar boş kalır.";
    }

    // --- hatırlatmalar ---
    public bool RemindBattery { get => Settings.RemindBattery; set { Settings.RemindBattery = value; Settings.Save(); Raise(); } }
    public bool RemindHybrid { get => Settings.RemindHybrid; set { Settings.RemindHybrid = value; Settings.Save(); Raise(); } }

    /// <summary>Prizden çekilince ve açılışta bakılır.</summary>
    public async Task CheckHybridAsync()
    {
        if (!Settings.RemindHybrid || Forms.SystemInformation.PowerStatus.PowerLineStatus != Forms.PowerLineStatus.Offline) return;
        if (await Task.Run(Hardware.DiscreteOnly) == true)
            Notify?.Invoke("Ekran kartı hep açık", "Pildesin ve görüntüyü yalnızca harici ekran kartı veriyor. OMEN Hub gibi üretici uygulamasından Hybrid moda geçersen pil daha uzun gider, bilgisayar serinler.", null);
    }

    // --- bu bilgisayarda neler çalışıyor ---
    public int ModeColumns => CanCool || !Environment.IsPrivilegedProcess ? 4 : 3;
    public bool ShowCool => ModeColumns == 4;
    public string QuietCardText => CanCool ? "Fanlar en düşük hızda" : "Pildeki gibi, fanlar durabilir";

    public IReadOnlyList<Capability> Capabilities
    {
        get
        {
            var why = Environment.IsPrivilegedProcess ? "Bu bilgisayarda yok" : "Yönetici izniyle açınca belli olur";
            var full = _fan.SupportsBoost;
                return
            [
                new("Oyun ve Tasarruf modları, ayarlar, temizlik, ölçüm", true, "Her Windows 10/11'de çalışır"),
                new("Oyunu tanıma, ısı geçmişi, hatırlatmalar", true, "Her Windows 10/11'de çalışır"),
                new("İşlemci sıcaklığı", Cpu is not null, Cpu is not null ? "Okunuyor" : "Bu bilgisayar sıcaklığı Windows'a bildirmiyor"),
                new("Ekran kartı grafikleri", Gpu is not null || GpuName != "Ekran kartı", Gpu is not null || GpuName != "Ekran kartı" ? "NVIDIA kart bulundu" : "Yalnızca NVIDIA kartlarda"),
                new("Sessiz mod", true, "İşlemciyi sınırlayarak"),
                new("Serinlet ve erken fan", full, full ? "HP fan denetimiyle" : why),
            ];
        }
    }
}
