using System.Windows;
using TridentControl.App.Views;
using TridentControl.Core.Fan;
using TridentControl.Core.Sensors;
using TridentControl.Core.Sys;

namespace TridentControl.App.ViewModels;

/// <summary>"Ne değişti?" listesinin satırı. Önceki değer yoksa yalnızca sonuç yazılır.</summary>
public sealed record ChangeRow(string Label, string? Before, string After, bool Good)
{
    public bool HasBefore => Before is not null;
}

/// <summary>Sol menüdeki bölüm ve üstteki sekmeleri.</summary>
public sealed record Section(string Name, string Icon, IReadOnlyList<string> Tabs, string Subtitle);

/// <summary>Ayar sayfasında açılıp kapanan grup.</summary>
public sealed class TweakGroup(string title, string note, IReadOnlyList<TweakItem> items) : ObservableObject
{
    public string Title => title;
    public string Note => note;
    public IReadOnlyList<TweakItem> Items => items;
    public string Summary => items.Count > 0 && items[0].Inverted
        ? $"{items.Count(i => i.Switch)} / {items.Count} çalışıyor"
        : $"{items.Count(i => i.IsOn)} / {items.Count} açık";
    public void Refresh() => Raise(nameof(Summary));
}

/// <summary>Tek tık modlar. Oyun ve Tasarruf birbirinin yerine geçer; Sessiz ikisiyle birlikte de açılabilir.
/// Kapatınca yalnızca o modun değiştirdikleri geri döner.</summary>
public sealed partial class MainViewModel
{
    private sealed record Snapshot(double FreeGb, double? Hottest, int? Mhz);

    private string _mode = "";
    private bool _modeBusy;
    private string _modeSummary = "Bir mod seç. İstediğin an aynı düğmeye basıp eski haline dönersin.";
    private IReadOnlyList<ChangeRow> _changes = [];
    private List<ChangeRow> _fixedChanges = [];
    private Snapshot? _before;

    public RelayCommand GameCommand { get; private set; } = null!;
    public RelayCommand SaverCommand { get; private set; } = null!;
    public RelayCommand QuietCommand { get; private set; } = null!;
    public RelayCommand ChooseAppsCommand { get; private set; } = null!;

    public string Mode { get => _mode; private set { if (Set(ref _mode, value)) { Raise(nameof(IsGame)); Raise(nameof(IsSaver)); } } }
    public bool IsGame => Mode == "game";
    public bool IsSaver => Mode == "saver";
    public bool IsQuiet => QuietOn;
    public bool ModeBusy { get => _modeBusy; private set { if (Set(ref _modeBusy, value)) Raise(nameof(ModeIdle)); } }
    public bool ModeIdle => !_modeBusy;
    public string ModeSummary { get => _modeSummary; private set => Set(ref _modeSummary, value); }
    public IReadOnlyList<ChangeRow> Changes { get => _changes; private set => Set(ref _changes, value); }

    public string AppsToCloseText => Settings.GameCloseApps is not { } a ? "Oyun modunu ilk açışında sorulacak."
        : a.Count == 0 ? "Hiçbir program kapatılmıyor." : string.Join(", ", a);

    private void InitModes()
    {
        GameCommand = new RelayCommand(() => ToggleModeAsync("game"));
        SaverCommand = new RelayCommand(() => ToggleModeAsync("saver"));
        QuietCommand = new RelayCommand(ToggleQuietAsync);
        CoolCommand = new RelayCommand(() => { _ = ToggleCoolAsync(); });
        ChooseAppsCommand = new RelayCommand(async () => await AskAppsAsync());
        // Uygulama kapalıyken bilgisayar yeniden başlamış olabilir: kayıtlı mod ancak ayarları duruyorsa açık sayılır.
        if (Settings.ActiveMode is "game" or "saver" && All.Any(t => Settings.ModeTweaks.Contains(t.Definition.Id) && t.IsOn))
        {
            _mode = Settings.ActiveMode;
            _modeSummary = $"{ModeName(_mode)} açık. Kapatmak için aynı düğmeye bas.";
        }
    }

    private static string ModeName(string m) => m == "game" ? "Oyun modu" : "Tasarruf modu";

    /// <param name="automatic">Oyun tanınınca açıldı: soru sorulmaz, mağaza uygulamaları kapatılmaz, yeniden başlatma isteyen ayarlar atlanır.</param>
    public async Task ToggleModeAsync(string mode, bool automatic = false)
    {
        if (Blocked()) return;
        if (ModeBusy) return;
        ModeBusy = true;
        try
        {
            var previous = Mode;
            if (mode == "game" && previous != "game" && Settings.GameCloseApps is null && !automatic && !await AskAppsAsync()) return;
            _before = null; // süren canlı ölçümün sonucu artık yazılmasın
            Changes = [];
            _fixedChanges = [];
            var before = await Task.Run(() => Measure(mode == "saver" || previous == "saver"));
            if (previous.Length > 0) await LeaveAsync(previous);
            if (previous == mode)
            {
                _before = null;
                ModeSummary = $"{ModeName(mode)} kapandı, değiştirdiği ayarlar eski haline döndü.";
                ShowToast(ModeSummary);
                return;
            }
            _before = before;
            ModeSummary = $"{ModeName(mode)} açılıyor…";
            var ok = mode == "game" ? await EnterGameAsync(automatic) : await EnterSaverAsync();
            if (!ok) { _before = null; ShowToast(ModeSummary, true); return; }
            Mode = mode;
            if (!automatic) ShowToast(ModeSummary);
            Raise(nameof(ProfileText));
            await Task.Delay(1200); // kapanan programların belleği geri dönsün
            await UpdateChangesAsync();
        }
        finally { ModeBusy = false; }
    }

    private async Task LeaveAsync(string mode)
    {
        var ids = Settings.ModeTweaks.ToHashSet();
        await ApplyMany(All.Where(t => ids.Contains(t.Definition.Id)).ToList(), false, $"{ModeName(mode)} kapatıldı");
        SaveMode("", []);
    }

    private void SaveMode(string mode, IEnumerable<string> tweaks)
    {
        Settings.ActiveMode = mode;
        Settings.ModeTweaks = tweaks.ToList();
        Settings.Save();
        Mode = mode;
    }

    private async Task<bool> EnterGameAsync(bool automatic)
    {
        var closed = new List<string>();
        var kept = new List<string>();
        foreach (var name in (Settings.GameCloseApps ?? []).Where(n => !automatic || !BackgroundApps.IsLauncher(n)))
        {
            var r = await Task.Run(() => BackgroundApps.TryClose(name));
            if (r == CloseResult.Closed) closed.Add(name); else if (r == CloseResult.Refused) kept.Add(name);
        }

        var todo = GameSet.Where(t => !t.IsOn && !(automatic && t.Definition.RequiresRestart)).ToList();
        var services = todo.Count(t => t.Definition.Profile == "services");
        var (changed, failed) = await ApplyMany(todo, true, "Oyun modu açıldı", restorePoint: !automatic);
        var done = todo.Where(t => t.IsOn).ToList();
        if (done.Count == 0 && closed.Count == 0 && todo.Count > 0)
        {
            ModeSummary = $"Oyun modu açılamadı. {failed.FirstOrDefault() ?? ""} TridentControl'ü yönetici olarak aç.";
            return false;
        }
        SaveMode("game", done.Select(t => t.Definition.Id));
        ModeSummary = "Oyun modu açık. Kapatmak için aynı düğmeye bas.";

        if (closed.Count > 0) _fixedChanges.Add(new("Kapanan program", null, string.Join(", ", closed), true));
        if (kept.Count > 0) _fixedChanges.Add(new("Kapanmadı, kaydetmeni bekliyor olabilir", null, string.Join(", ", kept), false));
        var stopped = done.Count(t => t.Definition.Profile == "services");
        if (stopped > 0) _fixedChanges.Add(new("Kapatılan servis grubu", null, $"{stopped}", true));
        if (changed - stopped > 0) _fixedChanges.Add(new("Uygulanan Windows ayarı", null, $"{changed - stopped}", true));
        if (changed == 0 && failed.Count == 0) _fixedChanges.Add(new("Windows ayarları", null, "Zaten oyuna uygundu", true));
        if (failed.Count > 0) _fixedChanges.Add(new("Uygulanamayan ayar", null, $"{failed.Count}", false));
        var restart = done.Count(t => t.Definition.RequiresRestart);
        if (restart > 0) _fixedChanges.Add(new("Yeniden başlatınca geçerli olacak", null, $"{restart} ayar", false));
        return true;
    }

    private async Task<bool> EnterSaverAsync()
    {
        var items = All.Where(t => t.Definition.Profile == "saver" && t.IsSupported).ToList();
        var (_, failed) = await ApplyMany(items, true, "Tasarruf modu açıldı");
        if (!items.Any(t => t.IsOn))
        {
            ModeSummary = $"Tasarruf modu açılamadı. {failed.FirstOrDefault() ?? ""}";
            return false;
        }
        SaveMode("saver", items.Select(t => t.Definition.Id));
        ModeSummary = "Tasarruf modu açık. Isı birkaç dakika içinde yavaş yavaş düşer.";
        _fixedChanges.Add(new("İşlemci turbosu", "Açık", "Kapalı", true));
        return true;
    }

    public async Task ToggleQuietAsync()
    {
        if (ModeBusy) return;
        ModeBusy = true;
        var want = !QuietOn;
        try { await SetQuietAsync(want); ShowToast(want && QuietOn ? "Sessiz mod açık." : !want ? "Sessiz mod kapandı." : QuietReason, want && !QuietOn); }
        finally { ModeBusy = false; Raise(nameof(IsQuiet)); }
    }

    private Snapshot Measure(bool withClock)
    {
        var m = SystemHealth.Memory();
        var t = _temps.Read();
        return new(m.TotalGb - m.UsedGb, t.Hottest, withClock ? CpuMeter.ReadMhz() : null);
    }

    /// <summary>Canlı satırlar her ölçümde yenilenir; kullanıcı farkın büyüdüğünü görür.</summary>
    private async Task UpdateChangesAsync()
    {
        if (_before is not { } b || Mode.Length == 0) return;
        var mode = Mode;
        var now = await Task.Run(() => Measure(mode == "saver"));
        if (Mode != mode || !ReferenceEquals(_before, b)) return;
        var rows = new List<ChangeRow>();
        if (mode == "game") rows.Add(new("Boş bellek", $"{b.FreeGb:0.0} GB", $"{now.FreeGb:0.0} GB", now.FreeGb > b.FreeGb + 0.05));
        if (mode == "saver" && b.Mhz is { } m0 && now.Mhz is { } m1) rows.Add(new("İşlemci hızı", $"{m0 / 1000d:0.0} GHz", $"{m1 / 1000d:0.0} GHz", m1 < m0 - 50));
        if (b.Hottest is { } h0 && now.Hottest is { } h1) rows.Add(new("En sıcak nokta", $"{h0:0}°", $"{h1:0}°", h1 < h0 - 0.5));
        rows.AddRange(_fixedChanges);
        Changes = rows;
    }

    /// <returns>false: kullanıcı vazgeçti.</returns>
    private async Task<bool> AskAppsAsync()
    {
        var running = await Task.Run(() => BackgroundApps.List());
        var chosen = Settings.GameCloseApps;
        var rows = running.Select(a => new AppRow(a) { Selected = chosen?.Contains(a.ProcessName) ?? BackgroundApps.IsUsuallyIdle(a.ProcessName) }).ToList();
        var dialog = new ProgramSecimi(rows) { Owner = Application.Current.MainWindow };
        if (dialog.ShowDialog() != true) return false;
        // Şu an çalışmayan ama önceden seçilmiş programlar listede kalır.
        var notRunning = (chosen ?? []).Where(c => running.All(r => r.ProcessName != c));
        Settings.GameCloseApps = rows.Where(r => r.Selected).Select(r => r.App.ProcessName).Concat(notRunning).ToList();
        Settings.Save();
        Raise(nameof(AppsToCloseText));
        return true;
    }

    // --- serinlet ---
    private static readonly TimeSpan CoolTime = TimeSpan.FromMinutes(3);
    private CancellationTokenSource? _coolCts;
    private Task _coolTask = Task.CompletedTask;
    private string _coolText = "";
    private string _coolButton = "Fanlar 3 dakika tam hızda";

    public RelayCommand CoolCommand { get; private set; } = null!;
    public bool IsCooling => _coolCts is not null;
    public bool CanCool => _fan.SupportsBoost;
    public string CoolText { get => _coolText; private set => Set(ref _coolText, value); }
    public string CoolButton { get => _coolButton; private set => Set(ref _coolButton, value); }

    /// <summary>Düğmeye ikinci basış süreyi beklemeden fanları otomatiğe bırakır.</summary>
    public async Task ToggleCoolAsync()
    {
        if (Blocked()) return;
        if (IsCooling) { await StopCoolingAsync(); return; }
        if (!CanCool)
        {
            CoolText = Environment.IsPrivilegedProcess ? "Bu bilgisayarda fan hızı yükseltilemiyor." : "Serinletmek için TridentControl'ü yönetici olarak aç.";
            return;
        }
        _coolCts = new CancellationTokenSource(); // ikinci basış beklerken gelirse iptal sayılsın
        Raise(nameof(IsCooling));
        RaiseCooling();
        if (_manual.Running) await _manual.StopAsync();
        if (QuietOn) await SetQuietAsync(false);
        await SyncEarlyFanAsync();
        _coolTask = CoolAsync(_coolCts.Token);
        await _coolTask;
    }

    private async Task CoolAsync(CancellationToken ct)
    {
        var start = Hottest;
        try
        {
            var done = await Task.Run(() => new FanBoost(_fan).RunAsync(CoolTime, left => Application.Current?.Dispatcher.BeginInvoke(() =>
            {
                if (!IsCooling) return;
                CoolButton = $"{left:m\\:ss} kaldı";
                CoolText = $"Fanlar tam hızda. {Change(start)}";
            }), ct));
            _coolCts = null;
            CoolText = $"{(done ? "Serinletme bitti" : "Serinletme durduruldu")}, fanlar otomatikte. {Change(start)}";
        }
        catch (Exception ex) { _coolCts = null; CoolText = $"Serinletilemedi: {ex.Message}"; }
        finally { CoolButton = "Fanlar 3 dakika tam hızda"; Raise(nameof(IsCooling)); RaiseCooling(); _ = SyncEarlyFanAsync(); }

        string Change(double? from) => from is { } a && Hottest is { } b ? $"En sıcak nokta {a:0}°'den {b:0}°'ye geldi." : "";
    }

    private double? Hottest => Cpu is null ? Gpu : Gpu is null ? Cpu : Math.Max(Cpu.Value, Gpu.Value);

    private async Task StopCoolingAsync()
    {
        _coolCts?.Cancel();
        await _coolTask;
    }

    // --- soğutma uyarısı ---
    private readonly HeatWatch _heat = new();
    private readonly CpuMeter _meter = new();
    private string _heatAlert = "", _fanSpeed = "Okunuyor…";
    public string HeatAlertText { get => _heatAlert; private set => Set(ref _heatAlert, value); }
    public string FanSpeed { get => _fanSpeed; private set => Set(ref _fanSpeed, value); }

    private void WatchHeat(TemperatureReading r, IReadOnlyList<int> rpm)
    {
        FanSpeed = rpm.Count == 0 ? "Bu bilgisayarda okunamıyor" : string.Join(", ", rpm.Select((v, i) => $"{(i == 0 ? "işlemci" : "ekran kartı")} {v} rpm"));
        HeatAlertText = _heat.Add(r.CpuC, r.GpuC, _meter.ReadLoad(), rpm, r.At) switch
        {
            HeatAlert.FansStopped => "Bilgisayar sıcak ama fan hızı 0 okunuyor. Havalandırmadan hava gelip gelmediğine bak. Gelmiyorsa bilgisayarı kapat ve servise göster.",
            HeatAlert.HotWhileIdle => "Bilgisayar boştayken bile çok sıcak. Havalandırma kapalı olabilir ya da soğutma düzgün çalışmıyor. Oyun açmadan önce kontrol ettir.",
            _ => "",
        };
    }
}
