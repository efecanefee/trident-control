using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using TridentControl.Core;
using TridentControl.Core.Sys;

namespace TridentControl.App.ViewModels;

/// <summary>İlk açılış tanıtımı, Windows ile başlama varsayılanı, güncelleme denetimi ve kaldırma.</summary>
public sealed partial class MainViewModel
{
    private const string Repo = "efecanefee/trident-control";
    private int _tourStep;
    private string _updateText = "", _updateUrl = "";

    /// <summary>Kaldırma istendi: pencere kapanınca ProgramData klasörü silinir.</summary>
    public bool Uninstalling { get; private set; }
    public event Action? ExitRequested;

    /// <summary>Kurucunun sonunda çağrılır. İlk açılışta arka planda çalışmayı açar ve tanıtımı gösterir.</summary>
    private void InitFirstRun()
    {
        if (Preview) { if (Environment.GetEnvironmentVariable("TRIDENTCONTROL_TANITIM") == "1") TourStep = 1; return; }
        if (Environment.IsPrivilegedProcess) RecoverQuiet();
        var exe = Environment.ProcessPath ?? "";
        var fromExe = exe.EndsWith("TridentControl.exe", StringComparison.OrdinalIgnoreCase);
        if (!Settings.FirstRunDone)
        {
            // Varsayılan: Windows ile tepside başla, pencere kapanınca tepside çalışmayı sürdür. İkisi de Ayarlar > Genel'den kapatılır.
            Settings.CloseToTray = true;
            Settings.StartHidden = true;
            Settings.Save();
            if (fromExe && Environment.IsPrivilegedProcess)
                _ = Task.Run(() => { try { AutoStart.Enable(exe); _autoStart = true; } catch { } }).ContinueWith(_ => Raise(nameof(AutoStartOn)));
            TourStep = 1;
        }
        else if (fromExe && Environment.IsPrivilegedProcess)
        {
            // Exe taşındıysa görev eski yolu göstermesin.
            _ = Task.Run(() => { try { if (AutoStart.IsEnabled()) AutoStart.Enable(exe); } catch { } });
        }
    }

    /// <summary>
    /// Sessiz mod açıkken uygulama düzgün kapanmadıysa (çökme, elektrik kesintisi) işlemci sınırı ve güç modu kalmış olabilir.
    /// Yedekteki ilk değerlere döndürür; Tasarruf modu açıksa onun kapattığı turboya dokunmaz.
    /// </summary>
    private void RecoverQuiet()
    {
        if (!Settings.QuietWasOn && Settings.PowerModeBefore is null) return;
        try
        {
            var power = new TridentControl.Core.Power.PowerPlanService(_backup);
            const string sub = TridentControl.Core.Power.PowerPlanService.SubProcessor;
            if (Settings.ActiveMode != "saver" && power.OriginalAc(sub, TridentControl.Core.Power.PowerPlanService.BoostMode) is { } b)
                power.SetAcValue(sub, TridentControl.Core.Power.PowerPlanService.BoostMode, b);
            if (power.OriginalAc(sub, TridentControl.Core.Power.PowerPlanService.MaxState) is { } m)
                power.SetAcValue(sub, TridentControl.Core.Power.PowerPlanService.MaxState, m);
            if (Guid.TryParse(Settings.PowerModeBefore, out var mode)) TridentControl.Core.Power.PowerMode.TrySet(mode);
            try { _fan.SetAuto(); } catch { }
            Status = "Uygulama geçen sefer sessiz moddayken kapanmış; işlemci sınırı ve güç modu eski haline döndü.";
        }
        catch (Exception ex) { ErrorLog.Write("sessiz kurtarma", ex); }
        Settings.QuietWasOn = false;
        Settings.PowerModeBefore = null;
        Settings.Save();
    }

    public RelayCommand OpenLogCommand => new(() =>
    {
        Directory.CreateDirectory(AppSettings.Folder);
        Process.Start(new ProcessStartInfo("explorer.exe", File.Exists(ErrorLog.FilePath) ? $"/select,\"{ErrorLog.FilePath}\"" : $"\"{AppSettings.Folder}\"") { UseShellExecute = true });
    });

    // --- tanıtım ---
    public int TourStep
    {
        get => _tourStep;
        private set { if (Set(ref _tourStep, value)) { Raise(nameof(TourVisible)); Raise(nameof(TourTitle)); Raise(nameof(TourText)); Raise(nameof(TourCount)); Raise(nameof(TourLast)); Raise(nameof(TourFirst)); } }
    }
    public bool TourVisible => _tourStep > 0;
    public bool TourFirst => _tourStep == 1;
    public bool TourLast => _tourStep == 3;
    public string TourCount => $"{_tourStep} / 3";
    public string TourTitle => _tourStep switch
    {
        1 => "TridentControl'e hoş geldin",
        2 => "Tek tıkla profiller",
        _ => "Arka planda çalışır",
    };
    public string TourText => _tourStep switch
    {
        1 => "Bilgisayarını tek tıkla oyuna, sessize ya da serinliğe alırsın. Değiştirilen her ayarın eski hali saklanır; alttaki \"Tümünü geri al\" her sayfada durur.",
        2 => "Genel Bakış'taki kartlar: Oyun, Tasarruf, Sessiz, Serinlet. Bir karta basınca açılır, yeniden basınca eski haline döner. "
             + (CanCool
                 ? "Bu bilgisayarda fan denetimi var; Serinlet, Erken fan ve Elle kullanılabilir."
                 : "Bu bilgisayarda fan denetimi yok: Sessiz işlemciyi sınırlar ve Windows güç modunu en verimliye alır, fanları bilgisayarın kendisi yönetir."),
        _ => "TridentControl Windows ile birlikte saatin yanındaki simgede başlar; pencereyi kapatınca orada çalışmayı sürdürür. İstemezsen Ayarlar > Genel'den kapatabilirsin.",
    };
    public RelayCommand TourNextCommand => new(() => { if (_tourStep >= 3) EndTour(); else TourStep++; });
    public RelayCommand TourBackCommand => new(() => { if (_tourStep > 1) TourStep--; });
    public RelayCommand TourSkipCommand => new(EndTour);

    private void EndTour()
    {
        TourStep = 0;
        Settings.FirstRunDone = true;
        Settings.Save();
    }

    // --- güncelleme ---
    public string UpdateText { get => _updateText; private set => Set(ref _updateText, value); }
    public string UpdateUrl { get => _updateUrl; private set { if (Set(ref _updateUrl, value)) Raise(nameof(HasUpdate)); } }
    public bool HasUpdate => _updateUrl.Length > 0;

    /// <summary>Yalnızca düğmeye basınca GitHub'a bakar; kendiliğinden internete çıkmaz.</summary>
    public RelayCommand CheckUpdateCommand => new(async () =>
    {
        UpdateText = "Denetleniyor…";
        UpdateUrl = "";
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("TridentControl");
            using var doc = JsonDocument.Parse(await http.GetStringAsync($"https://api.github.com/repos/{Repo}/releases/latest"));
            var tag = doc.RootElement.GetProperty("tag_name").GetString() ?? "";
            var current = typeof(MainViewModel).Assembly.GetName().Version ?? new Version(0, 0);
            if (System.Version.TryParse(tag.TrimStart('v', 'V'), out var latest) && latest > new Version(current.Major, current.Minor, Math.Max(current.Build, 0)))
            {
                UpdateText = $"Yeni sürüm var: {tag}.";
                UpdateUrl = doc.RootElement.GetProperty("html_url").GetString() ?? $"https://github.com/{Repo}/releases";
            }
            else UpdateText = "En güncel sürümü kullanıyorsun.";
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.NotFound) { UpdateText = "Henüz yayımlanmış bir sürüm yok."; }
        catch (Exception) { UpdateText = "Denetlenemedi. İnternet bağlantını kontrol et."; }
    });

    public RelayCommand OpenUpdateCommand => new(() => Process.Start(new ProcessStartInfo(UpdateUrl) { UseShellExecute = true }));

    // --- kaldırma ---
    public RelayCommand UninstallCommand => new(Uninstall);

    private async Task Uninstall()
    {
        if (Blocked()) return;
        if (MessageBox.Show(
                "TridentControl değiştirdiği her ayarı eski haline getirecek, Windows ile başlama görevini ve ProgramData\\TridentControl klasörünü silecek, sonra kapanacak.\n\n"
                + "Ardından TridentControl.exe dosyasını silmen yeterli. Kurulan programlar ve yapılan temizlik geri gelmez.\n\nDevam edilsin mi?",
                "Uygulamayı kaldır", MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK) return;

        await UndoAll();
        if (_backup.Entries.Count > 0 && MessageBox.Show(
                $"{_backup.Entries.Count} değer eski haline döndürülemedi. Yine de kaldırılsın mı? Kaldırırsan bu değerlerin yedeği de silinir.",
                "Uygulamayı kaldır", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;

        try { AutoStart.Disable(); } catch { }
        if (Environment.ProcessPath is { } exe && File.Exists(exe))
            try { Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{exe}\"") { UseShellExecute = true }); } catch { }
        Uninstalling = true;
        ExitRequested?.Invoke();
    }

    /// <summary>Pencere kapandıktan sonra çağrılır; ayarlar ve yedek o ana kadar yazılmış olur.</summary>
    public static void DeleteData()
    {
        try { Directory.Delete(AppSettings.Folder, recursive: true); } catch { }
    }
}
