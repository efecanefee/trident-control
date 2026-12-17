using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Threading;
using Microsoft.Win32;
using TridentControl.Core.Ai;
using TridentControl.Core.Backup;
using TridentControl.Core.Bench;
using TridentControl.Core.Dev;
using TridentControl.Core.Fan;
using TridentControl.Core.Power;
using TridentControl.Core.Sensors;
using TridentControl.Core.Tweaks;

namespace TridentControl.App.ViewModels;

public sealed class MainViewModel : ObservableObject, IAsyncDisposable
{
    private readonly BackupStore _backup = new(BackupStore.DefaultPath);
    private readonly TweakEngine _engine;
    private readonly TemperatureMonitor _temps = new(new AcpiThermalZoneSource(), new NvidiaSmiSource());
    private readonly QuietModeService _quiet;
    private readonly DispatcherTimer _poll = new() { Interval = TimeSpan.FromSeconds(2) };

    private string _page = "Ana";
    private double? _cpu, _gpu;
    private string _status = "Hazır.";
    private string _quietReason = "Kapalı. Fanlar bilgisayarın kendi ayarında.";
    private string _benchResult = "";
    private string _aiResult = "";
    private string _aiReport = "";

    public MainViewModel()
    {
        var power = new PowerPlanService(_backup);
        _engine = new TweakEngine(_backup, power);
        _engine.Log += m => Status = m;

        var fan = FanBackendFactory.Create(power);
        FanBackend = fan.Description;
        FanHasManualLevels = fan.SupportsManualLevels;
        _quiet = new QuietModeService(fan, _temps, new QuietModeOptions());
        _quiet.Changed += (state, reading, reason) =>
            App.Current?.Dispatcher.Invoke(() => { QuietReason = reason; Raise(nameof(QuietOn)); Raise(nameof(Protecting)); });

        var catalogDir = Path.Combine(AppContext.BaseDirectory, "catalog");
        IReadOnlyList<TweakDefinition> defs;
        try { defs = TweakCatalog.LoadFolder(catalogDir); }
        catch (Exception ex) { defs = []; Status = $"Ayar kataloğu okunamadı: {ex.Message}"; }

        foreach (var d in defs)
        {
            var item = new TweakItem(d, _engine, m => Status = m);
            (d.Profile switch { "game" => Game, "dev" => Dev, _ => Quiet }).Add(item);
        }

        UndoAllCommand = new RelayCommand(UndoAll, () => HasBackup);
        RunBenchCommand = new RelayCommand(CompareCsv);
        PortsCommand = new RelayCommand(() => Ports = DevTools.ListeningPorts().Select(p => $"{p.Port,-6} {p.Protocol,-4} {p.ProcessName} (PID {p.Pid})").ToList());
        ToolsCommand = new RelayCommand(async () => Tools = await Task.Run(() => DevTools.CheckToolchain().Select(t => $"{t.Name}: {t.Version ?? "yok"}").ToList()));
        BuildReportCommand = new RelayCommand(BuildReport);
        AnalyzeCommand = new RelayCommand(Analyze, () => AiReport.Length > 0);

        _poll.Tick += (_, _) => ReadTemps();
        _poll.Start();
        ReadTemps();
    }

    // --- gezinme ---
    public IReadOnlyList<string> Pages { get; } = ["Ana", "Fan", "Ayarlar", "Geliştirici", "Ölçüm", "Yapay zekâ"];
    public string Page { get => _page; set => Set(ref _page, value); }

    // --- ısı ---
    public double? Cpu { get => _cpu; private set => Set(ref _cpu, value); }
    public double? Gpu { get => _gpu; private set => Set(ref _gpu, value); }
    public double CpuLimit => _quiet.Options.CpuLimitC;
    public double GpuLimit => _quiet.Options.GpuLimitC;

    private async void ReadTemps()
    {
        var r = await Task.Run(_temps.Read);
        Cpu = r.CpuC;
        Gpu = r.GpuC;
    }

    // --- sessiz mod ---
    public string FanBackend { get; }
    public bool FanHasManualLevels { get; }
    public string QuietReason { get => _quietReason; private set => Set(ref _quietReason, value); }
    public bool Protecting => _quiet.State == QuietState.Protecting;

    public bool QuietOn
    {
        get => _quiet.State != QuietState.Off;
        set
        {
            if (value == QuietOn) return;
            if (value) _quiet.Start(); else _ = _quiet.StopAsync();
            Raise();
            Raise(nameof(Protecting));
        }
    }

    // --- ayarlar ---
    public ObservableCollection<TweakItem> Game { get; } = [];
    public ObservableCollection<TweakItem> Dev { get; } = [];
    public ObservableCollection<TweakItem> Quiet { get; } = [];

    public bool GameOn
    {
        get => Game.Where(t => t.Definition.EnabledByDefault).All(t => t.IsOn) && Game.Count > 0;
        set
        {
            foreach (var t in Game.Where(t => t.Definition.EnabledByDefault)) if (t.IsOn != value) t.IsOn = value;
            Raise(); Raise(nameof(HasBackup)); Raise(nameof(BackupInfo));
        }
    }

    public bool DevOn
    {
        get => Dev.Where(t => t.Definition.EnabledByDefault).All(t => t.IsOn) && Dev.Count > 0;
        set
        {
            foreach (var t in Dev.Where(t => t.Definition.EnabledByDefault)) if (t.IsOn != value) t.IsOn = value;
            Raise(); Raise(nameof(HasBackup)); Raise(nameof(BackupInfo));
        }
    }

    // --- yedek ---
    public bool HasBackup => _backup.Entries.Count > 0;
    public string BackupInfo => HasBackup
        ? $"{_backup.Entries.Count} ayarın ilk hali saklı, en eskisi {_backup.Entries.Min(e => e.SavedAt):d MMMM HH:mm}."
        : "Henüz değişiklik yok.";
    public RelayCommand UndoAllCommand { get; }

    private async Task UndoAll()
    {
        if (QuietOn) await _quiet.StopAsync();
        var n = _engine.UndoAll();
        foreach (var t in Game.Concat(Dev).Concat(Quiet)) t.Refresh();
        Status = $"{n} ayar ilk haline döndü.";
        Raise(nameof(GameOn)); Raise(nameof(DevOn)); Raise(nameof(QuietOn)); Raise(nameof(HasBackup)); Raise(nameof(BackupInfo));
    }

    public string Status { get => _status; private set => Set(ref _status, value); }

    // --- ölçüm ---
    public string BenchResult { get => _benchResult; private set => Set(ref _benchResult, value); }
    public RelayCommand RunBenchCommand { get; }

    private async Task CompareCsv()
    {
        var pick = new OpenFileDialog
        {
            Title = "Önce ve sonra kaydedilen iki PresentMon CSV dosyasını seç",
            Filter = "PresentMon CSV|*.csv",
            Multiselect = true,
        };
        if (pick.ShowDialog() != true) return;
        if (pick.FileNames.Length != 2) { BenchResult = "İki dosya seç: önce ve sonra."; return; }

        var files = pick.FileNames.OrderBy(File.GetLastWriteTime).ToArray();
        BenchResult = await Task.Run(() =>
        {
            var before = FrameStats.From(FrameStats.ReadPresentMonCsv(files[0]));
            var after = FrameStats.From(FrameStats.ReadPresentMonCsv(files[1]));
            return $"{Path.GetFileName(files[0])} → {Path.GetFileName(files[1])}\n{FrameStats.Compare(before, after)}";
        });
    }

    // --- geliştirici ---
    private IReadOnlyList<string> _ports = [];
    private IReadOnlyList<string> _tools = [];
    public IReadOnlyList<string> Ports { get => _ports; private set => Set(ref _ports, value); }
    public IReadOnlyList<string> Tools { get => _tools; private set => Set(ref _tools, value); }
    public RelayCommand PortsCommand { get; }
    public RelayCommand ToolsCommand { get; }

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
            $"Açık ayarlar: {string.Join(", ", Game.Concat(Dev).Concat(Quiet).Where(t => t.IsOn).Select(t => t.Definition.Id))}",
        };
        if (BenchResult.Length > 0) extra.Add("Son ölçüm: " + BenchResult.Replace('\n', ' '));
        AiReport = await Task.Run(() => SystemReport.Build(extra));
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

    public async ValueTask DisposeAsync()
    {
        _poll.Stop();
        await _quiet.DisposeAsync();
    }
}
