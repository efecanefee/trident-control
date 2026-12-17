using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Data;
using Microsoft.Win32;
using TridentControl.Core;
using TridentControl.Core.Bench;
using TridentControl.Core.Sensors;
using TridentControl.Core.Sys;

namespace TridentControl.App.ViewModels;

internal static class Shell
{
    /// <summary>Yalnızca https adresleri ve Windows ayar sayfaları açılır.</summary>
    public static void Open(string? link)
    {
        if (link is null || !(link.StartsWith("https://", StringComparison.Ordinal) || link.StartsWith("ms-settings:", StringComparison.Ordinal))) return;
        Process.Start(new ProcessStartInfo(link) { UseShellExecute = true });
    }
}

// ── Sistem ──

public sealed class HealthRow(HealthCheck c)
{
    public string Title => c.Title;
    public string Value => c.Value;
    public string Advice => c.Advice;
    public bool IsWarning => c.Level == HealthLevel.Warning;
    public string State => c.Level switch { HealthLevel.Warning => "Bakılmalı", HealthLevel.Info => "Öneri", _ => "İyi" };
    public bool HasLink => c.Link is not null;
    public RelayCommand OpenCommand { get; } = new(() => Shell.Open(c.Link));
}

public sealed class AppRow(BackgroundApp a) : ObservableObject
{
    private bool _selected;
    public BackgroundApp App => a;
    public string Title => a.Title;
    public string Memory => $"{a.MemoryMb} MB";
    public bool Selected { get => _selected; set => Set(ref _selected, value); }
}

public sealed class SystemViewModel : ObservableObject
{
    private IReadOnlyList<Usage> _usage = [];
    private IReadOnlyList<HealthRow> _checks = [];
    private IReadOnlyList<AppRow> _apps = [];
    private string _summary = "Bilgisayar kontrol ediliyor…";
    private bool _loaded;

    public SystemViewModel(Action<string> say)
    {
        RefreshCommand = new RelayCommand(LoadAsync);
        CloseAppsCommand = new RelayCommand(async () =>
        {
            var chosen = Apps.Where(a => a.Selected).ToList();
            if (MessageBox.Show($"Kapatılacak programlar:\n\n{string.Join("\n", chosen.Select(c => c.Title))}\n\nÖnce işini kaydet.", "Programları kapat", MessageBoxButton.OKCancel) != MessageBoxResult.OK) return;
            var before = SystemHealth.Memory();
            var messages = await Task.Run(() => chosen.Select(c => BackgroundApps.Close(c.App.ProcessName)).ToList());
            await Task.Delay(800);
            var freed = before.UsedGb - SystemHealth.Memory().UsedGb;
            say(string.Join(" ", messages) + (freed > 0.05 ? $" {freed:0.0} GB bellek açıldı." : ""));
            await LoadAsync();
        }, () => Apps.Any(a => a.Selected));
    }

    public IReadOnlyList<Usage> Usage { get => _usage; private set => Set(ref _usage, value); }
    public IReadOnlyList<HealthRow> Checks { get => _checks; private set => Set(ref _checks, value); }
    public IReadOnlyList<AppRow> Apps { get => _apps; private set => Set(ref _apps, value); }
    public string Summary { get => _summary; private set => Set(ref _summary, value); }
    public RelayCommand RefreshCommand { get; }
    public RelayCommand CloseAppsCommand { get; }

    public void EnsureLoaded() { if (!_loaded) { _loaded = true; _ = LoadAsync(); } }
    public void ReadUsage() => Usage = [SystemHealth.Memory(), .. SystemHealth.Disks()];

    private async Task LoadAsync()
    {
        ReadUsage();
        var (checks, apps) = await Task.Run(() => (SystemHealth.Run(), BackgroundApps.List()));
        Checks = checks.Select(c => new HealthRow(c)).ToList();
        Apps = apps.Select(a => new AppRow(a)).ToList();
        var bad = Checks.Count(c => c.IsWarning);
        Summary = bad == 0 ? "Bilgisayarı yavaşlatan bir şey bulunmadı." : $"{bad} konuya bakmak iyi olur.";
    }
}

// ── Ekran kartı ──

public sealed class Metric(string name, string unit, double max) : ObservableObject
{
    private IReadOnlyList<double?> _values = [];
    private string _text = "--";
    public string Name => name;
    public string Unit => unit;
    public double Max => max;
    public string Text { get => _text; private set => Set(ref _text, value); }
    public IReadOnlyList<double?> Values { get => _values; private set => Set(ref _values, value); }

    public void Add(double? v)
    {
        Values = _values.Append(v).TakeLast(30).ToList();
        Text = v is null ? "Okunamıyor" : $"{v:0} {unit}";
    }
}

public sealed record GuideStep(string Title, string Where, string Text);

public sealed class GpuViewModel : ObservableObject
{
    private string _name = "Ekran kartı okunuyor…";
    private bool _isNvidia;

    public string Name { get => _name; private set => Set(ref _name, value); }
    public bool IsNvidia { get => _isNvidia; private set => Set(ref _isNvidia, value); }
    public IReadOnlyList<Metric> Metrics { get; } =
    [
        new("Sıcaklık", "°C", 100), new("Kullanım", "%", 100), new("Saat hızı", "MHz", 0),
        new("Bellek", "MB", 0), new("Güç", "W", 0), new("Fan", "%", 100),
    ];

    public async Task SampleAsync()
    {
        var s = await Task.Run(GpuSample.Read);
        if (s is null) { Name = "NVIDIA kart ya da sürücüsü bulunamadı. Canlı izleme yalnızca NVIDIA kartlarda çalışır."; return; }
        Name = s.Name;
        IsNvidia = true;
        double?[] v = [s.TempC, s.UsagePercent, s.ClockMhz, s.MemoryUsedMb, s.PowerW, s.FanPercent];
        for (var i = 0; i < v.Length; i++) Metrics[i].Add(v[i]);
    }

    public IReadOnlyList<GuideStep> Guide { get; } =
    [
        new("Kendi 3D ayarlarını etkinleştir", "3D Ayarları, Görüntü ayarlarını önayarla yap",
            "\"Gelişmiş 3D görüntü ayarlarını kullan\"ı seçip Uygula'ya bas. Bu seçilmezse sonraki adımlar oyunlarda geçerli olmaz."),
        new("Düşük gecikme modu: Ultra", "3D Ayarları, 3D ayarlarını yönet",
            "Kareler önceden sıraya girmez, fareden ekrana süre kısalır. Oyunda Reflex varsa onu aç; Reflex bu ayardan önceliklidir."),
        new("Güç yönetimi: en yüksek performansı tercih et", "3D Ayarları, 3D ayarlarını yönet",
            "Oyun sırasında saat hızı düşmez. Dizüstünde ısıyı ve fan sesini artırır; yalnızca oyun profiline uygula."),
        new("Düşey eşitleme: kapalı", "3D Ayarları, 3D ayarlarını yönet",
            "V-Sync gecikme ekler. G-SYNC kullanıyorsan açık bırakıp FPS'i ekran hızının birkaç altında sınırlamak da iyi sonuç verir."),
        new("Gölgelendirici önbelleği: 10 GB", "3D Ayarları, 3D ayarlarını yönet",
            "Gölgelendiriciler yeniden derlenmez, harita açılışlarındaki takılmalar azalır."),
        new("Tam ekran ölçekleme: GPU", "Ekran, Masaüstü boyutunu ve konumunu ayarla",
            "Yalnızca 4:3 gibi esnetilmiş çözünürlükte oynuyorsan gerekli."),
    ];
}

// ── Açılış ──

public sealed class StartupRow(StartupApp app, Action<StartupApp, bool> change) : ObservableObject
{
    public string Name => app.Name;
    public string Command => app.Command;
    public string Scope => app.AllUsers ? "Bütün kullanıcılar" : "Yalnızca sen";
    public bool Enabled { get => app.Enabled; set => change(app, value); }
}

public sealed class StartupViewModel(Action<string> say) : ObservableObject
{
    private IReadOnlyList<StartupRow> _items = [];
    public IReadOnlyList<StartupRow> Items { get => _items; private set => Set(ref _items, value); }

    public void Load()
    {
        try { Items = StartupApps.List().Select(a => new StartupRow(a, Change)).ToList(); }
        catch (Exception ex) { say($"Açılış programları okunamadı: {ex.Message}"); }
    }

    private void Change(StartupApp app, bool on)
    {
        try { StartupApps.Set(app, on); say($"{app.Name} {(on ? "açılışta başlayacak" : "artık açılışta başlamayacak")}."); }
        catch (Exception ex) { say($"{app.Name} değiştirilemedi: {ex.Message}"); }
        Load();
    }
}

// ── Programlar ──

public sealed class ProgramRow(ProgramEntry p) : ObservableObject
{
    private bool _installed, _selected;
    private string _state = "";
    public ProgramEntry Entry => p;
    public string Name => p.Name;
    public string Group => p.Group;
    public bool Installed { get => _installed; set { if (Set(ref _installed, value)) { Raise(nameof(CanSelect)); State = value ? "Kurulu" : ""; } } }
    public bool CanSelect => !_installed;
    public bool Selected { get => _selected; set => Set(ref _selected, value); }
    public string State { get => _state; set => Set(ref _state, value); }
}

public sealed class ProgramsViewModel : ObservableObject
{
    private readonly Action<string> _say;
    private bool _loaded;

    public ProgramsViewModel(Action<string> say)
    {
        _say = say;
        IReadOnlyList<ProgramEntry> list = [];
        try { list = Programs.Load(Path.Combine(AppContext.BaseDirectory, "data", "programs.json")); }
        catch (Exception ex) { say($"Program listesi okunamadı: {ex.Message}"); }
        Items = list.Select(p => new ProgramRow(p)).ToList();
        View = new ListCollectionView(Items);
        View.GroupDescriptions!.Add(new PropertyGroupDescription(nameof(ProgramRow.Group)));
        InstallCommand = new RelayCommand(InstallAsync, () => Items.Any(i => i.Selected));
    }

    public List<ProgramRow> Items { get; }
    public ListCollectionView View { get; }
    public RelayCommand InstallCommand { get; }

    public async void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;
        _say("Kurulu programlar kontrol ediliyor.");
        var installed = await Programs.InstalledAsync(Items.Select(i => i.Entry.Id));
        foreach (var i in Items) i.Installed = installed.Contains(i.Entry.Id);
        _say($"{installed.Count} program zaten kurulu.");
    }

    private async Task InstallAsync()
    {
        foreach (var i in Items.Where(i => i.Selected).ToList())
        {
            i.State = "Kuruluyor…";
            _say($"{i.Name} indiriliyor ve kuruluyor.");
            var (ok, message) = await Programs.InstallAsync(i.Entry);
            i.Selected = false;
            if (ok) i.Installed = true; else i.State = "Kurulamadı";
            _say(message);
        }
    }
}

// ── Araçlar ──

public sealed class LinkRow(Drivers.Page p)
{
    public string Title => p.Title;
    public string Description => p.Description;
    public RelayCommand OpenCommand { get; } = new(() => Shell.Open(p.Url));
}

public sealed class ToolsViewModel : ObservableObject
{
    private IReadOnlyList<LinkRow> _pages = [];
    private IReadOnlyList<Drivers.Device> _problems = [];
    private string _driverSummary = "Sürücüler kontrol ediliyor…";
    private bool _loaded;

    public ToolsViewModel(Action<string> say)
    {
        RelayCommand Job(string start, Func<string> run) => new(async () =>
        {
            say(start);
            try { say(await Task.Run(run)); } catch (Exception ex) { say($"Tamamlanamadı: {ex.Message}"); }
        });
        TempCommand = Job("Geçici dosyalar temizleniyor.", () => Cleaner.TempFiles().ToString());
        ShaderCommand = Job("Gölgelendirici önbelleği temizleniyor.", () => Cleaner.ShaderCache() + " Oyunların ilk açılışı biraz uzun sürebilir.");
        DnsCommand = Job("DNS önbelleği temizleniyor.", Cleaner.FlushDns);
        RepairCommand = Job("Sistem onarımı başladı.", () => Cleaner.RepairSystem(say));
        RestoreCommand = Job("Geri yükleme noktası oluşturuluyor.", () => RestorePoint.Create("TridentControl: elle").Message);
        OneDriveCommand = new RelayCommand(async () =>
        {
            if (MessageBox.Show("OneDrive kaldırılacak. Bilgisayarındaki dosyalar silinmez, ama yalnızca bulutta duranlara onedrive.com'dan erişirsin.\n\nBu işlem \"Tümünü geri al\" ile dönmez; istersen Programlar'dan ya da Microsoft'tan yeniden kurarsın.", "OneDrive'ı kaldır", MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK) return;
            say("OneDrive kaldırılıyor.");
            say(await Programs.UninstallOneDriveAsync());
        });
    }

    public RelayCommand TempCommand { get; }
    public RelayCommand ShaderCommand { get; }
    public RelayCommand DnsCommand { get; }
    public RelayCommand RepairCommand { get; }
    public RelayCommand RestoreCommand { get; }
    public RelayCommand OneDriveCommand { get; }
    public IReadOnlyList<LinkRow> Pages { get => _pages; private set => Set(ref _pages, value); }
    public IReadOnlyList<Drivers.Device> Problems { get => _problems; private set => Set(ref _problems, value); }
    public string DriverSummary { get => _driverSummary; private set => Set(ref _driverSummary, value); }

    public async void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;
        try
        {
            var (problems, pages) = await Task.Run(() => (Drivers.ProblemDevices(), Drivers.Pages()));
            Problems = problems;
            Pages = pages.Select(p => new LinkRow(p)).ToList();
            DriverSummary = problems.Count == 0 ? "Eksik ya da sorunlu sürücü yok." : $"{problems.Count} aygıtta sorun var.";
        }
        catch (Exception ex) { DriverSummary = $"Sürücüler okunamadı: {ex.Message}"; }
    }
}

// ── Ölçüm ──

public sealed class PingRow(PingResult r)
{
    public string Name => r.Target.Name;
    public string Detail => r.Target.Detail;
    public string Summary => r.Summary;
    public IReadOnlyList<double?> Samples => r.Samples;
}

public sealed class BenchViewModel : ObservableObject
{
    private readonly AppSettings _settings;
    private readonly Action<string> _say;
    private string _compareResult = "", _mouseResult = "Düğmeye basıp fareyi 4 saniye boyunca hızlıca gezdir.", _game = "";
    private double _progress;
    private IReadOnlyList<PingRow> _pings = [];
    private IReadOnlyList<string> _games = [];
    private string? _lastCapture;

    public BenchViewModel(AppSettings settings, Action<string> say)
    {
        _settings = settings;
        _say = say;
        CompareCommand = new RelayCommand(CompareCsv);
        LatencyBeforeCommand = new RelayCommand(() => MeasureAsync(true));
        LatencyAfterCommand = new RelayCommand(() => MeasureAsync(false));
        PingCommand = new RelayCommand(PingAsync);
        MouseCommand = new RelayCommand(MouseAsync);
        ListGamesCommand = new RelayCommand(async () =>
        {
            Games = await Task.Run(PresentMon.Candidates);
            if (Game.Length == 0) Game = Games.FirstOrDefault() ?? "";
        });
        CaptureCommand = new RelayCommand(CaptureAsync, () => Game.Trim().Length > 0);
    }

    /// <summary>Ana pencere açılınca verilir: ham fare girdisi pencere tanıtıcısı ister.</summary>
    public Func<TimeSpan, Task<IReadOnlyList<double>>>? MouseSource { get; set; }

    public RelayCommand CompareCommand { get; }
    public RelayCommand LatencyBeforeCommand { get; }
    public RelayCommand LatencyAfterCommand { get; }
    public RelayCommand PingCommand { get; }
    public RelayCommand MouseCommand { get; }
    public RelayCommand ListGamesCommand { get; }
    public RelayCommand CaptureCommand { get; }

    public string CompareResult { get => _compareResult; private set => Set(ref _compareResult, value); }
    public string MouseResult { get => _mouseResult; private set => Set(ref _mouseResult, value); }
    public double Progress { get => _progress; private set => Set(ref _progress, value); }
    public IReadOnlyList<PingRow> Pings { get => _pings; private set => Set(ref _pings, value); }
    public IReadOnlyList<string> Games { get => _games; private set => Set(ref _games, value); }
    public string Game { get => _game; set => Set(ref _game, value ?? ""); }

    public string LatencyBefore => Describe(_settings.LatencyBefore);
    public string LatencyAfter => Describe(_settings.LatencyAfter);
    private static string Describe(WakeLatency? l) => l is null ? "Ölçülmedi"
        : $"Tipik {l.TypicalUs:0} µs, en yavaş %1 {l.P99Us:0} µs, en kötü {l.WorstUs:0} µs ({l.At:d MMMM HH:mm})";

    private async Task MeasureAsync(bool before)
    {
        _say("Gecikme 15 saniye ölçülüyor. Bu sırada bilgisayarı kullanma.");
        var r = await Task.Run(() => WakeLatency.Measure(TimeSpan.FromSeconds(15), p => Progress = p * 100));
        if (before) { _settings.LatencyBefore = r; _settings.LatencyAfter = null; } else _settings.LatencyAfter = r;
        _settings.Save();
        Progress = 0;
        Raise(nameof(LatencyBefore)); Raise(nameof(LatencyAfter));
        _say("Gecikme ölçüldü.");
    }

    private async Task PingAsync()
    {
        _say("Sunuculara ping atılıyor.");
        var targets = await PingTest.TargetsAsync();
        var last = await PingTest.RunAsync(targets, 20, r => Pings = r.Select(x => new PingRow(x)).ToList());
        var modem = last.FirstOrDefault(r => r.Target.Name == "Modem");
        _say(modem is { LossPercent: > 0 } or { Jitter: > 5 }
            ? "Sorun modemle arandaki bağlantıda başlıyor. Kabloyla bağlanmayı dene."
            : "İnternet testi bitti.");
    }

    private async Task MouseAsync()
    {
        if (MouseSource is null) return;
        MouseResult = "Fareyi şimdi hızlıca gezdir…";
        var hz = MouseRate.Hz(await MouseSource(TimeSpan.FromSeconds(4)));
        MouseResult = hz is null ? "Yeterli hareket olmadı, yeniden dene." : $"Fare saniyede yaklaşık {hz} kez konum bildiriyor ({hz} Hz).";
    }

    private async Task CaptureAsync()
    {
        var exe = PresentMon.Find();
        if (exe is null)
        {
            _say("PresentMon kurulu değil. Programlar sayfasındaki \"Stres ve ölçüm\" bölümünden kurabilirsin.");
            return;
        }
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "TridentControl");
        _say($"{Game} 60 saniye kaydediliyor. Oyuna geç ve aynı sahneyi oyna.");
        try
        {
            var file = await PresentMon.CaptureAsync(exe, Game.Trim(), TimeSpan.FromSeconds(60), folder);
            if (_lastCapture is not null) await CompareFilesAsync(_lastCapture, file);
            else CompareResult = "İlk kayıt alındı. Ayarları değiştirip bir kayıt daha al, ikisi karşılaştırılsın.";
            _lastCapture = file;
            _say($"Kaydedildi: {file}");
        }
        catch (Exception ex) { _say(ex.Message); }
    }

    private async Task CompareCsv()
    {
        var pick = new OpenFileDialog { Title = "Önce ve sonra kaydedilen iki PresentMon CSV dosyasını seç", Filter = "PresentMon CSV|*.csv", Multiselect = true };
        if (pick.ShowDialog() != true) return;
        if (pick.FileNames.Length != 2) { CompareResult = "İki dosya seç: önce ve sonra."; return; }
        var files = pick.FileNames.OrderBy(File.GetLastWriteTime).ToArray();
        await CompareFilesAsync(files[0], files[1]);
    }

    private async Task CompareFilesAsync(string before, string after)
    {
        try
        {
            CompareResult = await Task.Run(() =>
                $"Önce: {Path.GetFileName(before)}\nSonra: {Path.GetFileName(after)}\n" +
                FrameStats.Compare(FrameStats.From(FrameStats.ReadPresentMonCsv(before)), FrameStats.From(FrameStats.ReadPresentMonCsv(after))));
        }
        catch (Exception ex) when (ex is IOException or ArgumentException) { CompareResult = $"Karşılaştırılamadı: {ex.Message}"; }
    }
}
