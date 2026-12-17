using System.Text.Json;
using TridentControl.Core.Bench;

namespace TridentControl.Core;

/// <summary>Uygulamanın kendi tercihleri. Bozuksa varsayılanla açılır; yedek dosyasından ayrıdır.</summary>
public sealed class AppSettings
{
    /// <summary>system | light | dark</summary>
    public string Theme { get; set; } = "system";
    public bool CloseToTray { get; set; }
    public bool Hotkey { get; set; } = true;
    public bool SuggestQuietOnAc { get; set; } = true;
    /// <summary>true: yazıcı, arama gibi iş araçları oyun modunda da çalışır.</summary>
    public bool KeepWorkTools { get; set; } = true;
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
