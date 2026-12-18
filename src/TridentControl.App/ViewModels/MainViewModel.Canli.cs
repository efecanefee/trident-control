using System.Collections.ObjectModel;
using System.Management;
using System.Windows;
using System.Windows.Threading;
using TridentControl.App.Views;
using TridentControl.Core;
using TridentControl.Core.Fan;
using TridentControl.Core.Sensors;
using TridentControl.Core.Sys;
using Forms = System.Windows.Forms;

namespace TridentControl.App.ViewModels;

/// <summary>İzleme sayfasındaki tek metrik: başlık, şimdiki değer ve seçili sürenin grafiği.</summary>
public sealed class MetricTile(string name, string unit, double max, int channel) : ObservableObject
{
    private string _value = "Ölçülüyor…";
    private IReadOnlyList<GrafikSeri> _series = [];
    private bool _available = true;
    public string Name => name;
    public string Unit => unit;
    public double Max => max;
    public int Channel => channel;
    public string Value { get => _value; set => Set(ref _value, value); }
    public bool Available { get => _available; set => Set(ref _available, value); }
    public IReadOnlyList<GrafikSeri> Series { get => _series; set => Set(ref _series, value); }
}

/// <summary>Sağ altta beliren kısa bildirim.</summary>
public sealed record Toast(string Text, bool Warning);

/// <summary>
/// Canlı ölçüm: 2 saniyede bir sıcaklık, kullanım, frekans, bellek ve fan hızı okunur, son 1 saat bellekte tutulur.
/// Okunamayan değer "okunamıyor" olarak gösterilir; hiçbir alan tahminle doldurulmaz.
/// </summary>
public sealed partial class MainViewModel
{
    /// <summary>Geliştirme önizlemesi: ekran açılır ama sisteme hiçbir değişiklik yapılmaz.</summary>
    public static bool Preview { get; } = Environment.GetEnvironmentVariable("TRIDENTCONTROL_ONIZLEME") == "1";
    private bool Blocked() { if (Preview) ShowToast("Önizleme kopyası: değişiklik yapılmaz.", true); return Preview; }

    // kanallar
    private const int CpuT = 0, GpuT = 1, CpuLoad = 2, GpuLoad = 3, Ram = 4, Rpm = 5, CpuMhz = 6, GpuMhz = 7;
    /// <summary>Ölçüm 2 sn'de bir; dilim 3 sn'den kısa olursa grafikte boşluk kalır.</summary>
    private static int Points(TimeSpan span) => (int)Math.Clamp(span.TotalSeconds / 3, 20, 120);
    private readonly LiveBuffer _live = new(8);
    private readonly CpuMeter _liveMeter = new();
    private readonly NvidiaSmiSource _nvidia;
    private CancellationTokenSource _liveCts = new();
    private ManualFanService _manual = null!;

    private string _cpuName = "İşlemci", _gpuName = "Ekran kartı";
    private double? _cpuLoad, _cpuMhz, _gpuLoad, _gpuMhz, _ramPercent;
    private string _gpuState = "Ölçülüyor…", _ramText = "", _fanText = "Ölçülüyor…", _updated = "";
    private IReadOnlyList<int> _rpm = [];
    private IReadOnlyList<GrafikSeri> _overview = [];
    private IReadOnlyList<double?> _cpuSpark = [], _gpuSpark = [];

    // --- donanım adları ---
    public string CpuName { get => _cpuName; private set => Set(ref _cpuName, value); }
    public string GpuName { get => _gpuName; private set => Set(ref _gpuName, value); }
    public string DeviceName { get; private set; } = "";
    public string Version { get; } = "Sürüm " + (typeof(MainViewModel).Assembly.GetName().Version?.ToString(3) ?? "?");

    // --- şimdiki değerler ---
    public double? CpuLoadNow { get => _cpuLoad; private set => Set(ref _cpuLoad, value); }
    public double? CpuMhzNow { get => _cpuMhz; private set => Set(ref _cpuMhz, value); }
    public double? GpuLoadNow { get => _gpuLoad; private set => Set(ref _gpuLoad, value); }
    public double? GpuMhzNow { get => _gpuMhz; private set => Set(ref _gpuMhz, value); }
    public double? RamPercent { get => _ramPercent; private set => Set(ref _ramPercent, value); }
    public string RamText { get => _ramText; private set => Set(ref _ramText, value); }
    /// <summary>Ekran kartı uykudaysa ya da yoksa açıklama, ölçülüyorsa boş.</summary>
    public string GpuState { get => _gpuState; private set { if (Set(ref _gpuState, value)) Raise(nameof(GpuAwake)); } }
    public bool GpuAwake => GpuState.Length == 0;
    public string FanText { get => _fanText; private set => Set(ref _fanText, value); }
    public string Updated { get => _updated; private set => Set(ref _updated, value); }

    public string CpuStatus => TempStatus(Cpu);
    public string GpuStatus => GpuAwake ? TempStatus(Gpu) : GpuState;
    public bool CpuHot => Cpu >= 85;
    public bool CpuWarm => Cpu >= 75;
    public bool GpuWarm => Gpu >= 75;
    public bool GpuHot => Gpu >= 85;
    private static string TempStatus(double? t) => t switch { null => "Okunamıyor", >= 90 => "Çok sıcak", >= 75 => "Sıcak", _ => "Normal" };

    // --- sistem durumu ---
    public string HealthTitle => HeatAlertText.Length > 0 ? "Soğutmaya bak" : Cpu >= 90 || Gpu >= 90 ? "Bilgisayar çok sıcak" : "Sistem sağlıklı";
    public bool HealthWarning => HeatAlertText.Length > 0 || Cpu >= 90 || Gpu >= 90;
    public string PowerText
    {
        get
        {
            var p = Forms.SystemInformation.PowerStatus;
            if (p.BatteryChargeStatus.HasFlag(Forms.BatteryChargeStatus.NoSystemBattery)) return "Prizde";
            var pct = p.BatteryLifePercent <= 1 ? $" %{p.BatteryLifePercent * 100:0}" : "";
            return p.PowerLineStatus == Forms.PowerLineStatus.Online ? $"Prizde{pct}" : $"Pilde{pct}";
        }
    }
    public string ProfileText => (IsGame ? "Oyun" : IsSaver ? "Tasarruf" : "Profil yok") + (QuietOn ? " + Sessiz" : "") + (IsCooling ? " + Serinlet" : "");

    // --- grafikler ---
    public IReadOnlyList<string> Ranges { get; } = ["1 dk", "5 dk", "15 dk", "1 sa"];
    private string _range = "5 dk";
    public string Range { get => _range; set { if (value is not null && Set(ref _range, value)) { Raise(nameof(RangeSpan)); RefreshCharts(); } } }
    public TimeSpan RangeSpan => Range switch { "1 dk" => TimeSpan.FromMinutes(1), "15 dk" => TimeSpan.FromMinutes(15), "1 sa" => TimeSpan.FromHours(1), _ => TimeSpan.FromMinutes(5) };

    public IReadOnlyList<string> OverviewKinds { get; } = ["Sıcaklık", "Kullanım"];
    private string _overviewKind = "Sıcaklık";
    public string OverviewKind { get => _overviewKind; set { if (value is not null && Set(ref _overviewKind, value)) { Raise(nameof(OverviewUnit)); RefreshCharts(); } } }
    public string OverviewUnit => OverviewKind == "Sıcaklık" ? "°" : "%";

    public IReadOnlyList<GrafikSeri> Overview { get => _overview; private set { Set(ref _overview, value); Raise(nameof(OverviewCpuNow)); Raise(nameof(OverviewGpuNow)); } }
    public string OverviewCpuNow => Now(OverviewKind == "Sıcaklık" ? Cpu : CpuLoadNow);
    public string OverviewGpuNow => GpuAwake ? Now(OverviewKind == "Sıcaklık" ? Gpu : GpuLoadNow) : "uykuda";
    private string Now(double? v) => v is { } d ? $"{d:0}{(OverviewKind == "Sıcaklık" ? "°C" : " %")}" : "—";
    public IReadOnlyList<double?> CpuSpark { get => _cpuSpark; private set => Set(ref _cpuSpark, value); }
    public IReadOnlyList<double?> GpuSpark { get => _gpuSpark; private set => Set(ref _gpuSpark, value); }

    public IReadOnlyList<MetricTile> Tiles { get; } =
    [
        new("İşlemci sıcaklığı", "°", 100, CpuT), new("Ekran kartı sıcaklığı", "°", 100, GpuT),
        new("İşlemci kullanımı", "%", 100, CpuLoad), new("Ekran kartı kullanımı", "%", 100, GpuLoad),
        new("Bellek kullanımı", "%", 100, Ram), new("Fan hızı", " rpm", 0, Rpm),
        new("İşlemci frekansı", " MHz", 0, CpuMhz), new("Ekran kartı frekansı", " MHz", 0, GpuMhz),
    ];

    // --- bildirimler ---
    public ObservableCollection<Toast> Toasts { get; } = [];

    public void ShowToast(string text, bool warning = false)
    {
        var t = new Toast(text, warning);
        Toasts.Add(t);
        while (Toasts.Count > 3) Toasts.RemoveAt(0);
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(warning ? 7 : 4) };
        timer.Tick += (_, _) => { timer.Stop(); Toasts.Remove(t); };
        timer.Start();
    }

    private void InitLive()
    {
        _manual = new ManualFanService(_fan, _temps);
        _manual.Released += why => Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            ShowToast(why, true);
            RaiseCooling();
            _ = SyncEarlyFanAsync();
        });
        _ = Task.Run(ReadNames);
        var ct = _liveCts.Token;
        _ = Task.Run(() => LiveLoopAsync(ct));
    }

    private void ReadNames()
    {
        static string First(string cls, string prop)
        {
            try
            {
                using var s = new ManagementObjectSearcher($"SELECT {prop} FROM {cls}");
                return s.Get().Cast<ManagementObject>().Select(o => o[prop]?.ToString()?.Trim() ?? "").FirstOrDefault(x => x.Length > 0) ?? "";
            }
            catch { return ""; }
        }
        var cpu = First("Win32_Processor", "Name");
        var cut = cpu.IndexOf(" w/", StringComparison.Ordinal);
        if (cut > 0) cpu = cpu[..cut];
        var model = First("Win32_ComputerSystem", "Model");
        Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            if (cpu.Length > 0) CpuName = cpu;
            DeviceName = model;
            Raise(nameof(DeviceName));
        });
    }

    private async Task LiveLoopAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
        do
        {
            try
            {
                var r = _temps.Read();
                var load = _liveMeter.ReadLoad();
                var mhz = CpuMeter.ReadMhz();
                var g = _nvidia.Asleep ? null : _nvidia.Last;
                var mem = SystemHealth.Memory();
                IReadOnlyList<int> rpm = [];
                try { rpm = _fan.ReadFanRpm(); } catch { /* okunamıyor */ }
                var now = DateTimeOffset.Now;
                _live.Add(now, r.CpuC, r.GpuC, load, g?.UsagePercent, mem.TotalGb > 0 ? mem.Percent : null, rpm.Count > 0 ? rpm.Max() : null, mhz, g?.ClockMhz);
                await Application.Current.Dispatcher.InvokeAsync(() => ApplyLive(r, load, mhz, g, mem, rpm, now));
            }
            catch (Exception) when (!ct.IsCancellationRequested) { /* bir okuma düşerse sonrakini bekle */ }
        }
        while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false));
    }

    private void ApplyLive(TemperatureReading r, double? load, int? mhz, GpuSample? g, Usage mem, IReadOnlyList<int> rpm, DateTimeOffset now)
    {
        Cpu = r.CpuC;
        Gpu = r.GpuC;
        CpuLoadNow = load;
        CpuMhzNow = mhz;
        GpuLoadNow = g?.UsagePercent;
        GpuMhzNow = g?.ClockMhz;
        if (g is not null) GpuName = g.Name;
        GpuState = _nvidia.Asleep ? "Uykuda, güç harcamıyor" : r.GpuC is null ? "Okunamıyor" : "";
        RamPercent = mem.TotalGb > 0 ? mem.Percent : null;
        RamText = mem.Text;
        _rpm = rpm;
        FanText = rpm.Count == 0 ? (Environment.IsPrivilegedProcess ? "Fan hızı bu bilgisayarda okunamıyor" : "Fan hızı yönetici izniyle okunur")
            : rpm.All(x => x == 0) ? "Fanlar duruyor" : string.Join(", ", rpm.Select((v, i) => $"{(i == 0 ? "işlemci" : "ekran kartı")} {v} rpm"));
        Updated = $"{now:dd.MM.yyyy HH:mm:ss}";
        WatchHeat(r, rpm);
        foreach (var n in new[] { nameof(CpuStatus), nameof(GpuStatus), nameof(CpuHot), nameof(GpuHot), nameof(CpuWarm), nameof(GpuWarm), nameof(HealthTitle), nameof(HealthWarning), nameof(PowerText), nameof(ProfileText), nameof(CoolingText) })
            Raise(n);
        if (Visible) RefreshCharts();
        if (Page == "Genel Bakış" && !ModeBusy) _ = UpdateChangesAsync();
    }

    /// <summary>Yalnızca görünen grafikler yeniden hesaplanır.</summary>
    private void RefreshCharts()
    {
        var now = DateTimeOffset.Now;
        IReadOnlyList<double?> S(int ch, TimeSpan span) => _live.Series(ch, span, Points(span), now);
        if (Page == "Genel Bakış")
        {
            var temp = OverviewKind == "Sıcaklık";
            Overview = [new("İşlemci", S(temp ? CpuT : CpuLoad, RangeSpan), "Seri1"), new("Ekran kartı", S(temp ? GpuT : GpuLoad, RangeSpan), "Seri2")];
            CpuSpark = _live.Series(CpuT, TimeSpan.FromMinutes(1), 20, now);
            GpuSpark = _live.Series(GpuT, TimeSpan.FromMinutes(1), 20, now);
        }
        else if (Page == "Canlı")
        {
            foreach (var t in Tiles)
            {
                var v = S(t.Channel, RangeSpan);
                var last = v.LastOrDefault(x => x is not null);
                t.Available = v.Any(x => x is not null);
                t.Value = last is { } l ? $"{l:0}{t.Unit}" : t.Channel switch
                {
                    GpuT or GpuLoad or GpuMhz => GpuState.Length > 0 ? GpuState : "Yalnızca NVIDIA kartlarda",
                    Rpm => FanText,
                    _ => "Bu bilgisayarda okunamıyor",
                };
                t.Series = [new(t.Name, v, "Seri1")];
            }
        }
    }

    // --- soğutma modu ---
    public IReadOnlyList<(int Cpu, int Gpu)> FanLevels => _manual.Levels;
    public bool HasManual => CanCool && _manual.Levels.Count > 0;
    private int _manualLevel;
    public int ManualMax => Math.Max(0, _manual.Levels.Count - 1);
    public int ManualLevel
    {
        get => _manualLevel;
        set
        {
            if (!Set(ref _manualLevel, value)) return;
            Raise(nameof(ManualText)); Raise(nameof(ManualPercent));
            if (_manual.Running && value >= 0 && value < _manual.Levels.Count) _manual.Start(value);
        }
    }
    public string ManualText => _manual.Levels.Count == 0 ? "" :
        $"Seviye {ManualLevel + 1} / {_manual.Levels.Count}: işlemci fanı {_manual.Levels[ManualLevel].Cpu * 100} rpm, ekran kartı fanı {_manual.Levels[ManualLevel].Gpu * 100} rpm";

    /// <summary>Soğutma sayfasındaki tek seçim. Sırayla: Serinlet, Elle, Sessiz, Erken fan, Otomatik.</summary>
    public string CoolingMode => IsCooling ? "boost" : _manual.Running ? "manual" : QuietOn ? "quiet" : Settings.EarlyFan && CanCool ? "early" : "auto";
    public string CoolingText => CoolingMode switch
    {
        "boost" => $"Serinletiliyor, {CoolButton}",
        "manual" => "Elle seviye",
        "quiet" => "Sessiz",
        "early" => "Erken fan",
        _ => "Otomatik",
    };

    public bool CoolAuto { get => CoolingMode == "auto"; set { if (value) _ = SetCoolingAsync("auto"); } }
    public bool CoolEarly { get => CoolingMode == "early"; set { if (value) _ = SetCoolingAsync("early"); } }
    public bool CoolQuiet { get => CoolingMode == "quiet"; set { if (value) _ = SetCoolingAsync("quiet"); } }
    public bool CoolBoost { get => CoolingMode == "boost"; set { if (value) _ = SetCoolingAsync("boost"); } }
    public bool CoolManual { get => CoolingMode == "manual"; set { if (value) _ = SetCoolingAsync("manual"); } }

    /// <summary>Genel Bakış'taki anahtar: kapatınca elle seviyeye (yoksa erken fana) geçer.</summary>
    public bool FanAuto { get => CoolingMode == "auto"; set => _ = SetCoolingAsync(value ? "auto" : HasManual ? "manual" : "early"); }
    public string ManualPercent => _manual.Levels.Count == 0 ? "" : $"%{(ManualLevel + 1) * 100 / _manual.Levels.Count}";

    private void RaiseCooling()
    {
        foreach (var n in new[] { nameof(CoolingMode), nameof(CoolingText), nameof(CoolAuto), nameof(CoolEarly), nameof(CoolQuiet), nameof(CoolBoost), nameof(CoolManual), nameof(FanAuto), nameof(ManualPercent), nameof(ProfileText), nameof(EarlyFan), nameof(IsQuiet) })
            Raise(n);
    }

    /// <summary>Fan yöntemleri birbirini ezmesin: yenisi açılmadan öncekiler kapanır.</summary>
    public async Task SetCoolingAsync(string mode)
    {
        if (Blocked()) return;
        if (mode == CoolingMode) { RaiseCooling(); return; }
        if (mode != "boost" && IsCooling) await StopCoolingAsync();
        if (mode != "manual" && _manual.Running) await _manual.StopAsync();
        if (mode != "quiet" && QuietOn) await SetQuietAsync(false);
        Settings.EarlyFan = mode == "early";
        Settings.Save();
        switch (mode)
        {
            case "quiet": await SetQuietAsync(true); if (!QuietOn) ShowToast(QuietReason, true); break;
            case "boost": _ = ToggleCoolAsync(); break;
            case "manual":
                await _early.StopAsync();
                if (_manual.Levels.Count == 0) _manual.LoadLevels();
                if (_manual.Levels.Count == 0) { ShowToast("Fan tablosu okunamadı, elle seviye açılamadı.", true); break; }
                Raise(nameof(ManualMax)); Raise(nameof(HasManual));
                _manual.Start(Math.Clamp(ManualLevel, 0, ManualMax));
                Raise(nameof(ManualText));
                ShowToast("Elle fan açık. 85°'de kendiliğinden otomatiğe döner.");
                break;
        }
        await SyncEarlyFanAsync();
        RaiseCooling();
    }

    // --- pencere genişliğine uyum ---
    private double _width = 1200;

    /// <summary>Pencere ekranın yarısına sığacak kadar daralınca menü ikonlara iner, kartlar alt alta dizilir.</summary>
    public void SetWidth(double width)
    {
        if (Math.Abs(width - _width) < 1) return;
        _width = width;
        foreach (var n in new[] { nameof(Compact), nameof(SidebarWidth), nameof(CardColumns), nameof(ProfileColumns), nameof(TileColumns), nameof(Wide) }) Raise(n);
    }

    public bool Compact => _width < 1000;
    public GridLength SidebarWidth => new(Compact ? 68 : 232);
    private double ContentWidth => _width - SidebarWidth.Value - 64;
    public int CardColumns => ContentWidth >= 640 ? 2 : 1;
    public int ProfileColumns => ContentWidth >= 720 ? ModeColumns : 2;
    public int TileColumns => ContentWidth >= 600 ? 3 : 1;
    /// <summary>Grafik ile soğutma özeti yan yana sığıyor mu?</summary>
    public bool Wide => ContentWidth >= 780;

    // --- Windows ile başlama ---
    private bool? _autoStart;
    public bool AutoStartOn
    {
        get => _autoStart ??= SafeIsEnabled();
        set
        {
            try
            {
                if (value) AutoStart.Enable(Environment.ProcessPath ?? ""); else AutoStart.Disable();
                _autoStart = value;
                ShowToast(value ? "TridentControl Windows ile birlikte tepside başlayacak." : "Windows ile başlama kapatıldı.");
            }
            catch (Exception ex) { ShowToast(ex.Message, true); }
            Raise();
        }
    }

    private static bool SafeIsEnabled()
    {
        try { return AutoStart.IsEnabled(); } catch { return false; }
    }

    public bool QuietFansStop
    {
        get => Settings.QuietFansStop;
        set { Settings.QuietFansStop = value; Settings.Save(); Raise(); Raise(nameof(QuietFansLow)); if (QuietOn) ShowToast("Sessiz modu kapatıp açınca geçerli olur."); }
    }
    public bool QuietFansLow { get => !Settings.QuietFansStop; set => QuietFansStop = !value; }

    public bool StartHidden { get => Settings.StartHidden; set { Settings.StartHidden = value; Settings.Save(); Raise(); } }

    public void GoTo(string section, string? tab = null)
    {
        Section = Sections.First(s => s.Name == section);
        if (tab is not null) Page = tab;
    }

    public RelayCommand OpenRepoCommand => new(() => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://github.com/efecanefee/trident-control") { UseShellExecute = true }));
    public RelayCommand GoCoolingCommand => new(() => GoTo("Soğutma"));
    public RelayCommand GoProfilesCommand => new(() => GoTo("Performans", "Profiller"));
}
