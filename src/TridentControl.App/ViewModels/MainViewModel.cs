using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using TridentControl.Core;
using TridentControl.Core.Ai;
using TridentControl.Core.Backup;
using TridentControl.Core.Dev;
using TridentControl.Core.Fan;
using TridentControl.Core.Power;
using TridentControl.Core.Profiles;
using TridentControl.Core.Sensors;
using TridentControl.Core.Sys;
using TridentControl.Core.Tweaks;

namespace TridentControl.App.ViewModels;

public sealed partial class MainViewModel : ObservableObject, IAsyncDisposable
{
    private readonly BackupStore _backup = new(BackupStore.DefaultPath);
    private readonly TweakEngine _engine;
    private readonly TemperatureMonitor _temps = new(new AcpiThermalZoneSource(), new NvidiaSmiSource());
    private readonly QuietModeService _quiet;
    private readonly IFanBackend _fan;
    private readonly DispatcherTimer _poll = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly SemaphoreSlim _gate = new(1, 1); // ayar değişiklikleri sırayla
    private bool _restorePointTried;

    private string _page = "Ana";
    private double? _cpu, _gpu;
    private string _status = "Hazır.";
    private string _quietReason = "Kapalı. Fanlar bilgisayarın kendi ayarında.";
    private string _aiResult = "";
    private string _aiReport = "";
    private bool _busy;

    public MainViewModel()
    {
        var power = new PowerPlanService(_backup);
        _engine = new TweakEngine(_backup, power);
        _engine.Log += m => Status = m;

        var fan = FanBackendFactory.Create(power);
        FanBackend = fan.Description;
        _fan = fan;
        // Sessiz mod fanlara dokunmaz, işlemciyi sınırlar: fanı ancak bilgisayar durdurabilir.
        _quiet = new QuietModeService(new PowerOnlyFanBackend(power), _temps, new QuietModeOptions());
        // BeginInvoke: kapanışta arayüz iş parçacığı döngünün bitmesini beklerken kilitlenmesin.
        _quiet.Changed += (_, _, reason) => Application.Current?.Dispatcher.BeginInvoke(() => { QuietReason = reason; RaiseQuiet(); if (!QuietOn && !ModeBusy) _ = SyncEarlyFanAsync(); });

        IReadOnlyList<TweakDefinition> defs;
        try { defs = TweakCatalog.LoadFolder(Path.Combine(AppContext.BaseDirectory, "catalog")); }
        catch (Exception ex) { defs = []; Status = $"Ayar kataloğu okunamadı: {ex.Message}"; }
        foreach (var d in defs)
        {
            var item = new TweakItem(d, _engine, Change);
            All.Add(item);
            (d.Profile switch
            {
                "game" => Game, "services" => Services, "privacy" => Privacy, "desktop" => Desktop,
                "update" => Update, "dev" => Dev, "saver" => Saver, _ => Quiet,
            }).Add(item);
        }

        Groups =
        [
            new("Oyun", "", Game), new("Arka plan servisleri", "Anahtar açıkken servis kapalıdır.", Services), new("Gizlilik", "", Privacy),
            new("Masaüstü", "Çoğu, oturumu kapatıp açınca görünür.", Desktop),
            new("Windows Update", "Güncellemeler tamamen kapatılamaz; güvenlik yamaları her durumda gelir.", Update),
        ];
        InitModes();

        void Say(string m) => Status = m;
        Pc = new SystemViewModel();
        Gpu3D = new GpuViewModel();
        Startup = new StartupViewModel(Say);
        Programs = new ProgramsViewModel(Say);
        Tools = new ToolsViewModel(Say);
        Bench = new BenchViewModel(Settings, Say);

        UndoAllCommand = new RelayCommand(UndoAll, () => HasBackup && !_busy);
        PortsCommand = new RelayCommand(async () => Ports = await Task.Run(() => DevTools.ListeningPorts().Select(p => $"{p.Port,-6} {p.Protocol,-4} {p.ProcessName} (PID {p.Pid})").ToList()));
        ToolchainCommand = new RelayCommand(async () => Toolchain = await Task.Run(() => DevTools.CheckToolchain().Select(t => $"{t.Name}: {t.Version ?? "yok"}").ToList()));
        BuildReportCommand = new RelayCommand(BuildReport);
        AnalyzeCommand = new RelayCommand(Analyze, () => AiReport.Length > 0);
        ExportCommand = new RelayCommand(ExportProfile);
        ImportCommand = new RelayCommand(ImportProfile);

        if (!Environment.IsPrivilegedProcess) Status = "Yönetici izni yok: sistem ayarları ve HP fan denetimi çalışmaz.";
        InitBackground();
        _poll.Tick += (_, _) => Tick();
        _poll.Start();
        Tick();
    }

    public AppSettings Settings { get; } = AppSettings.Load();
    public SystemViewModel Pc { get; }
    public GpuViewModel Gpu3D { get; }
    public StartupViewModel Startup { get; }
    public ProgramsViewModel Programs { get; }
    public ToolsViewModel Tools { get; }
    public BenchViewModel Bench { get; }

    // --- gezinme ---
    public IReadOnlyList<Section> Sections { get; } =
    [
        new("Ana", "\uE80F", ["Ana"]),
        new("Performans", "\uEC4A", ["Oyun ve Windows", "Fan", "Ekran kartı", "Isı geçmişi"]),
        new("Bakım", "\uE90F", ["Sistem", "Açılış", "Programlar", "Araçlar"]),
        new("Ölçüm", "\uE9D9", ["Ölçüm"]),
        new("Ayarlar", "\uE713", ["Tercihler", "Geliştirici", "Yapay zekâ"]),
    ];
    private readonly Dictionary<string, string> _lastTab = [];
    private Section? _section;

    public Section Section
    {
        get => _section ??= Sections[0];
        set
        {
            if (value is null || value == Section) return;
            _section = value;
            Raise(nameof(Section)); Raise(nameof(Tabs)); Raise(nameof(HasTitle));
            Page = _lastTab.GetValueOrDefault(value.Name, value.Tabs[0]);
        }
    }

    /// <summary>Tek sayfalık bölümde sekme satırı görünmez.</summary>
    public IReadOnlyList<string> Tabs => Section.Tabs.Count > 1 ? Section.Tabs : [];
    public bool HasTitle => Section.Name != "Ana";

    public string Page
    {
        get => _page;
        set
        {
            if (value is null || !Set(ref _page, value)) return;
            _lastTab[Section.Name] = value;
            switch (value)
            {
                case "Sistem": Pc.EnsureLoaded(); Raise(nameof(Capabilities)); break;
                case "Isı geçmişi": LoadHistory(); break;
                case "Açılış": Startup.Load(); break;
                case "Programlar": Programs.EnsureLoaded(); break;
                case "Araçlar": Tools.EnsureLoaded(); break;
            }
            Tick();
        }
    }

    // --- ısı ---
    public double? Cpu { get => _cpu; private set => Set(ref _cpu, value); }
    public double? Gpu { get => _gpu; private set => Set(ref _gpu, value); }
    public double CpuLimit => _quiet.Options.CpuLimitC;
    public double GpuLimit => _quiet.Options.GpuLimitC;

    /// <summary>Pencere gizliyken okuma yapılmaz; sessiz mod kendi döngüsünde ısıyı izlemeyi sürdürür.</summary>
    public bool Visible { get; set; } = true;
    private bool _reading;

    private async void Tick()
    {
        if (!Visible || _reading) return;
        _reading = true;
        try
        {
            if (Page is "Ana" or "Fan" or "Yapay zekâ")
            {
                var (r, rpm) = await Task.Run(() =>
                {
                    IReadOnlyList<int> fans = [];
                    try { fans = _fan.ReadFanRpm(); } catch { /* bu okumada hız yok */ }
                    return (_temps.Read(), fans);
                });
                Cpu = r.CpuC;
                Gpu = r.GpuC;
                WatchHeat(r, rpm);
                if (Page == "Ana" && !ModeBusy) await UpdateChangesAsync();
            }
            else if (Page == "Ekran kartı") await Gpu3D.SampleAsync();
            else if (Page == "Sistem") Pc.ReadUsage();
        }
        finally { _reading = false; }
    }

    // --- sessiz mod ---
    public string FanBackend { get; }
    public string QuietReason { get => _quietReason; private set => Set(ref _quietReason, value); }
    public event Action? QuietChanged;

    public bool QuietOn
    {
        get => _quiet.State != QuietState.Off;
        set { if (value != QuietOn) _ = SetQuietAsync(value); }
    }

    public async Task SetQuietAsync(bool on)
    {
        // Fan komutları birbirini ezmesin: önce serinletme ve erken fan durur.
        if (on) { await StopCoolingAsync(); await _early.StopAsync(); }
        await _gate.WaitAsync();
        try
        {
            if (on == QuietOn) return;
            if (on) await Task.Run(_quiet.Start); else await Task.Run(_quiet.StopAsync);
            if (!on) QuietReason = "Kapalı. Fanlar bilgisayarın kendi ayarında.";
        }
        catch (Exception ex) { QuietReason = $"Sessiz mod değiştirilemedi: {ex.Message}"; }
        finally { _gate.Release(); RaiseQuiet(); await SyncEarlyFanAsync(); }
    }

    private void RaiseQuiet()
    {
        Raise(nameof(QuietOn));
        Raise(nameof(IsQuiet));
        RaiseBackup();
        QuietChanged?.Invoke();
    }

    // --- ayarlar ---
    public List<TweakItem> All { get; } = [];
    public ObservableCollection<TweakItem> Game { get; } = [];
    public ObservableCollection<TweakItem> Services { get; } = [];
    public ObservableCollection<TweakItem> Privacy { get; } = [];
    public ObservableCollection<TweakItem> Desktop { get; } = [];
    public ObservableCollection<TweakItem> Update { get; } = [];
    public ObservableCollection<TweakItem> Dev { get; } = [];
    public ObservableCollection<TweakItem> Quiet { get; } = [];
    public ObservableCollection<TweakItem> Saver { get; } = []; // yalnızca Tasarruf düğmesiyle değişir
    public IReadOnlyList<TweakGroup> Groups { get; private set; } = [];

    public bool Busy { get => _busy; private set { if (Set(ref _busy, value)) Raise(nameof(Idle)); } }
    public bool Idle => !_busy;

    /// <summary>true ise yazıcı, arama dizini, dosya paylaşımı gibi servisler oyun modunda kapanmaz.</summary>
    public bool KeepWorkTools
    {
        get => Settings.KeepWorkTools;
        set { Settings.KeepWorkTools = value; Settings.Save(); Raise(); }
    }

    private List<TweakItem> GameSet => Game.Concat(Services).Concat(Privacy)
        .Where(t => t.IsSupported && t.Definition.EnabledByDefault && (t.Definition.WorkSafe || !KeepWorkTools)).ToList();
    private void Change(TweakItem item, bool on) => _ = ApplyMany([item], on, null);

    /// <summary>Servis durdurmak saniyeler sürebildiği için arka planda, ama her zaman tek sırada çalışır.</summary>
    private async Task<(int Changed, List<string> Failed)> ApplyMany(IReadOnlyList<TweakItem> items, bool on, string? doneMessage, bool restorePoint = true)
    {
        var (changed, untouched, failed) = (0, 0, new List<string>());
        await _gate.WaitAsync();
        Busy = true;
        try
        {
            // Kapatırken kısmen uygulanmış ayarlar da geri alınır.
            var todo = items.Where(t => !on || !t.IsOn).ToList();
            if (on && restorePoint && doneMessage is not null && !_restorePointTried)
            {
                _restorePointTried = true;
                Status = "Önce geri yükleme noktası oluşturuluyor.";
                await Task.Run(() => RestorePoint.Create("TridentControl: ayarlardan önce"));
            }
            foreach (var t in todo)
            {
                Status = $"{(on ? "Uygulanıyor" : "Geri alınıyor")}: {t.Title}";
                try
                {
                    var did = await Task.Run(() => { if (on) { _engine.Apply(t.Definition); return true; } return _engine.Undo(t.Definition); });
                    if (did) changed++; else untouched++;
                }
                catch (Exception ex) { failed.Add($"{t.Title}: {ex.Message}"); }
            }
            Status = failed.Count > 0 ? $"{changed} ayar değişti, {failed.Count} ayar değiştirilemedi. {failed[0]}"
                : doneMessage is not null ? $"{doneMessage}: {changed} ayar değişti."
                : untouched > 0 ? $"{todo[0].Title}: bu ayar TridentControl'den önce de açıktı, geri alınacak bir değişiklik yok."
                : changed > 0 ? $"{(on ? "Uygulandı" : "Geri alındı")}: {todo[0].Title}" : Status;
        }
        finally { Busy = false; _gate.Release(); RefreshAll(); }
        return (changed, failed);
    }

    private void RefreshAll()
    {
        foreach (var t in All) t.Refresh();
        foreach (var g in Groups) g.Refresh();
        RaiseBackup();
    }

    // --- yedek ---
    public bool HasBackup => _backup.Entries.Count > 0;
    public string BackupInfo => HasBackup
        ? $"{_backup.Entries.Count} değerin ilk hali saklı, en eskisi {_backup.Entries.Min(e => e.SavedAt):d MMMM HH:mm}."
        : "Henüz değişiklik yok.";
    private void RaiseBackup() { Raise(nameof(HasBackup)); Raise(nameof(BackupInfo)); }
    public RelayCommand UndoAllCommand { get; }

    private async Task UndoAll()
    {
        if (QuietOn) await SetQuietAsync(false);
        await StopCoolingAsync();
        SaveMode("", []);
        _before = null;
        Changes = [];
        ModeSummary = "Bütün ayarlar ilk haline döndü.";
        await _gate.WaitAsync();
        Busy = true;
        try
        {
            var total = _backup.Entries.Count;
            var n = await Task.Run(_engine.UndoAll);
            Status = n == total ? $"{n} değer ilk haline döndü." : $"{n} değer ilk haline döndü, {total - n} değer döndürülemedi. Yönetici olarak açıp yeniden dene.";
        }
        finally { Busy = false; _gate.Release(); RefreshAll(); RaiseQuiet(); }
    }

    public string Status { get => _status; private set => Set(ref _status, value); }

    // --- profil ---
    public RelayCommand ExportCommand { get; }
    public RelayCommand ImportCommand { get; }

    private void ExportProfile()
    {
        var d = new SaveFileDialog { Title = "Profili kaydet", Filter = "TridentControl profili|*.json", FileName = "trident-profil.json" };
        if (d.ShowDialog() != true) return;
        var on = All.Where(t => t.IsOn).Select(t => t.Definition.Id).ToList();
        ProfileFile.Export(d.FileName, on);
        Status = $"{on.Count} ayar profile kaydedildi.";
    }

    private async Task ImportProfile()
    {
        var d = new OpenFileDialog { Title = "Profil aç", Filter = "TridentControl profili|*.json" };
        if (d.ShowDialog() != true) return;
        IReadOnlyList<TweakDefinition> known;
        IReadOnlyList<string> unknown;
        try { (known, unknown) = ProfileFile.Import(d.FileName, All.Select(t => t.Definition).ToList()); }
        catch (Exception ex) when (ex is InvalidDataException or IOException) { Status = ex.Message; return; }
        var ids = known.Select(k => k.Id).ToHashSet();
        var items = All.Where(t => ids.Contains(t.Definition.Id) && t.IsSupported && !t.IsOn).ToList();
        if (items.Count == 0) { Status = "Profildeki ayarların hepsi zaten açık."; return; }
        var text = $"{items.Count} ayar açılacak:\n\n{string.Join("\n", items.Select(i => i.Title))}" + (unknown.Count > 0 ? $"\n\n{unknown.Count} ayar bu sürümde yok, atlanacak." : "");
        if (MessageBox.Show(text, "Profili uygula", MessageBoxButton.OKCancel) == MessageBoxResult.OK)
            await ApplyMany(items, true, "Profil uygulandı");
    }

    // --- geliştirici ---
    private IReadOnlyList<string> _ports = [];
    private IReadOnlyList<string> _toolchain = [];
    public IReadOnlyList<string> Ports { get => _ports; private set => Set(ref _ports, value); }
    public IReadOnlyList<string> Toolchain { get => _toolchain; private set => Set(ref _toolchain, value); }
    public RelayCommand PortsCommand { get; }
    public RelayCommand ToolchainCommand { get; }

    // --- yapay zekâ ---
    public string AiReport { get => _aiReport; set => Set(ref _aiReport, value); }
    public string AiResult { get => _aiResult; private set => Set(ref _aiResult, value); }
    public RelayCommand BuildReportCommand { get; }
    public RelayCommand AnalyzeCommand { get; }

    private async Task BuildReport()
    {
        var extra = new List<string>
        {
            $"CPU sıcaklığı: {Cpu?.ToString("0") ?? "okunamadı"} °C",
            $"GPU sıcaklığı: {Gpu?.ToString("0") ?? "okunamadı"} °C",
            $"Fan denetimi: {FanBackend}",
            $"Açık ayarlar: {string.Join(", ", All.Where(t => t.IsOn).Select(t => t.Definition.Id))}",
        };
        if (Bench.CompareResult.Length > 0) extra.Add("Son ölçüm: " + Bench.CompareResult.Replace('\n', ' '));
        AiReport = await Task.Run(() =>
        {
            extra.AddRange(SystemHealth.Run().Where(c => c.Level == HealthLevel.Warning).Select(c => $"Uyarı: {c.Title}: {c.Value}"));
            return SystemReport.Build(extra);
        });
    }

    private async Task Analyze()
    {
        AiResult = "Rapor gönderiliyor…";
        try { AiResult = await new AiAdvisor().AnalyzeAsync(AiReport); }
        catch (Exception ex)
        {
            AiResult = "Analiz yapılamadı. Anthropic hesabınla giriş yaptığından emin ol (ant auth login ya da ANTHROPIC_API_KEY).\n" + ex.Message;
        }
    }

    // --- tercihler ---
    public event Action? PreferencesChanged;

    public bool ThemeSystem { get => Settings.Theme == "system"; set { if (value) SetTheme("system"); } }
    public bool ThemeLight { get => Settings.Theme == "light"; set { if (value) SetTheme("light"); } }
    public bool ThemeDark { get => Settings.Theme == "dark"; set { if (value) SetTheme("dark"); } }

    private void SetTheme(string t)
    {
        Settings.Theme = t;
        Settings.Save();
        Tema.Apply(t);
        Raise(nameof(ThemeSystem)); Raise(nameof(ThemeLight)); Raise(nameof(ThemeDark));
    }

    public bool CloseToTray { get => Settings.CloseToTray; set { Settings.CloseToTray = value; SavePreference(); } }
    public bool Hotkey { get => Settings.Hotkey; set { Settings.Hotkey = value; SavePreference(); } }
    public bool SuggestQuietOnAc { get => Settings.SuggestQuietOnAc; set { Settings.SuggestQuietOnAc = value; SavePreference(); } }

    private void SavePreference()
    {
        Settings.Save();
        Raise(nameof(CloseToTray)); Raise(nameof(Hotkey)); Raise(nameof(SuggestQuietOnAc));
        PreferencesChanged?.Invoke();
    }

    public void Say(string message) => Status = message;

    public async ValueTask DisposeAsync()
    {
        _poll.Stop();
        _background.Stop();
        _coolCts?.Cancel();
        try { await _coolTask.WaitAsync(TimeSpan.FromSeconds(3)); } catch (TimeoutException) { }
        await _early.DisposeAsync();
        await _quiet.DisposeAsync();
    }
}
