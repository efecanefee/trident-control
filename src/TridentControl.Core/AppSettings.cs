using System.Text.Json;
using TridentControl.Core.Bench;

namespace TridentControl.Core;

/// <summary>Uygulamanın kendi tercihleri. Bozuksa varsayılanla açılır; yedek dosyasından ayrıdır.</summary>
public sealed class AppSettings
{
    /// <summary>system | light | dark</summary>
    public string Theme { get; set; } = "dark";
    public bool CloseToTray { get; set; } = true;
    /// <summary>İlk açılış ayarları ve tanıtım bitti mi?</summary>
    public bool FirstRunDone { get; set; }
    /// <summary>Sessiz mod açıkken uygulama kapanmadan sona erdiyse (çökme, güç kesintisi) bir sonraki açılışta sınırlar geri alınır.</summary>
    public bool QuietWasOn { get; set; }
    /// <summary>Sessiz moddan önceki Windows güç modu; kurtarmada geri yüklenir.</summary>
    public string? PowerModeBefore { get; set; }
    public bool Hotkey { get; set; } = true;
    public bool SuggestQuietOnAc { get; set; } = true;
    public bool EarlyFan { get; set; }
    /// <summary>Sessiz modda fanlar tamamen dursun mu, en düşük hızda mı dönsün?</summary>
    public bool QuietFansStop { get; set; } = true;
    /// <summary>Windows ile başlayınca pencere açılmasın, tepside beklesin.</summary>
    public bool StartHidden { get; set; } = true;
    public bool AutoGame { get; set; }
    public bool RemindBattery { get; set; } = true;
    public bool RemindHybrid { get; set; } = true;
    /// <summary>true: yazıcı, arama gibi iş araçları oyun modunda da çalışır.</summary>
    public bool KeepWorkTools { get; set; } = true;
    /// <summary>Oyun modunda kapanacak süreçler; null ise henüz sorulmadı.</summary>
    public List<string>? GameCloseApps { get; set; }
    /// <summary>Boş, game ya da saver. Sessiz mod uygulama kapanınca biter, saklanmaz.</summary>
    public string ActiveMode { get; set; } = "";
    /// <summary>Açık modun kendisinin açtığı ayarlar; mod kapanınca yalnızca bunlar geri döner.</summary>
    public List<string> ModeTweaks { get; set; } = [];
    public WakeLatency? LatencyBefore { get; set; }
    public WakeLatency? LatencyAfter { get; set; }

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "TridentControl");
    private static string FilePath => Path.Combine(Folder, "settings.json");

    public static AppSettings Load()
    {
        try { return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new(); }
        catch { return new(); }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Json));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* tercih kaydedilemese de uygulama çalışsın */ }
    }
}
