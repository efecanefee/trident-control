using System.Text.Json;
using System.Text.Json.Serialization;

namespace TridentControl.Core.Tweaks;

/// <summary>
/// Ayarlar kodun içine gömülmez, şifrelenmez: catalog/*.json dosyalarında açıkça durur.
/// Kullanıcı neyin değiştiğini okuyabilir, katkı yapan biri yeni ayarı PR ile ekleyebilir.
/// </summary>
public sealed record TweakDefinition
{
    public required string Id { get; init; }
    public required string Title { get; init; }
    public required string Description { get; init; }
    /// <summary>game | dev | quiet | privacy | desktop | update | saver</summary>
    public required string Profile { get; init; }
    /// <summary>low | medium. "high" risk ayarlar kataloğa alınmaz.</summary>
    public string Risk { get; init; } = "low";
    public bool RequiresRestart { get; init; }
    /// <summary>true: ayar uygulanınca bir Windows özelliği kapanır. Arayüzdeki anahtar özelliğin kendisini gösterir (açık = özellik çalışıyor).</summary>
    public bool Inverted { get; init; }
    public bool EnabledByDefault { get; init; } = true;
    /// <summary>Sadece dizüstünde mi / masaüstünde mi uygulansın? null = her ikisi.</summary>
    public string? OnlyOn { get; init; }
    /// <summary>false: yazıcı, arama, dosya paylaşımı gibi iş araçlarını etkiler; "Oyun + İş" modunda atlanır.</summary>
    public bool WorkSafe { get; init; } = true;
    /// <summary>Aynı gruptaki ayarlardan yalnızca biri açık olabilir (ör. turbo verimli / turbo kapalı).</summary>
    public string? Group { get; init; }
    public required IReadOnlyList<TweakAction> Actions { get; init; }
}

public sealed record TweakAction
{
    /// <summary>registry | service | powercfg | powercfg-dc | bcd | powermode</summary>
    public required string Type { get; init; }

    // registry
    public string? Path { get; init; }
    public string? Name { get; init; }
    /// <summary>DWord | String | QWord</summary>
    public string? ValueKind { get; init; }
    public JsonElement? Value { get; init; }

    // service
    public string? Service { get; init; }
    /// <summary>Automatic | Manual | Disabled</summary>
    public string? StartMode { get; init; }

    // powercfg (aktif plan, prize takılıyken)
    public string? Subgroup { get; init; }
    public string? Setting { get; init; }
    public int? AcValue { get; init; }
    /// <summary>powercfg-dc: pildeyken geçerli değer.</summary>
    public int? DcValue { get; init; }
}

public static class TweakCatalog
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static IReadOnlyList<TweakDefinition> LoadFolder(string folder)
    {
        var list = new List<TweakDefinition>();
        foreach (var file in Directory.EnumerateFiles(folder, "*.json").OrderBy(f => f))
        {
            var items = JsonSerializer.Deserialize<List<TweakDefinition>>(File.ReadAllText(file), Json)
                        ?? throw new InvalidDataException($"{file} okunamadı");
            list.AddRange(items);
        }
        Validate(list);
        return list;
    }

    /// <summary>Kataloğa yanlışlıkla tehlikeli bir şey girmesin diye basit bir bekçi.</summary>
    internal static void Validate(IReadOnlyList<TweakDefinition> items)
    {
        var dup = items.GroupBy(i => i.Id).FirstOrDefault(g => g.Count() > 1);
        if (dup is not null) throw new InvalidDataException($"Aynı Id iki kez var: {dup.Key}");

        // Bu servislere hiçbir profil dokunamaz (güvenlik, güncelleme, anti-cheat uyumu).
        string[] protectedServices = ["WinDefend", "wuauserv", "UsoSvc", "WaaSMedicSvc", "mpssvc", "BFE", "EventLog", "vgc", "vgk", "EasyAntiCheat", "BEService"];
        // Servisi kapatmadan da aynı zararı veren yollar: Defender, çekirdek yalıtımı, güvenlik duvarı, güncellemeyi durdurma.
        string[] protectedPaths = ["Windows Defender", "DeviceGuard", "WindowsFirewall", "SharedAccess", "EnableLUA", "NoAutoUpdate", "DisableWindowsUpdateAccess", "SetDisableUXWUAccess", "FeatureSettingsOverride"];
        foreach (var t in items)
        {
            if (t.Risk is not ("low" or "medium"))
                throw new InvalidDataException($"{t.Id}: risk sadece low veya medium olabilir");
            foreach (var a in t.Actions)
            {
                if (a.Type == "service" && protectedServices.Contains(a.Service, StringComparer.OrdinalIgnoreCase))
                    throw new InvalidDataException($"{t.Id}: korunan servise dokunulamaz ({a.Service})");
                if (a.Type == "registry" && (a.Path is null || a.Name is null || a.ValueKind is null || a.Value is null))
                    throw new InvalidDataException($"{t.Id}: registry eyleminde Path/Name/ValueKind/Value eksik");
                if (a.Type == "registry")
                {
                    var full = $"{a.Path}\\{a.Name}";
                    if (protectedPaths.FirstOrDefault(p => full.Contains(p, StringComparison.OrdinalIgnoreCase)) is { } hit)
                        throw new InvalidDataException($"{t.Id}: korunan kayıt yolu ({hit})");
                    if (protectedServices.Any(s => (a.Path + "\\").Contains($"\\Services\\{s}\\", StringComparison.OrdinalIgnoreCase)))
                        throw new InvalidDataException($"{t.Id}: korunan servisin kaydına dokunulamaz");
                }
                if (a.Type == "powermode" && (a.Value is not { ValueKind: JsonValueKind.String } v || !Guid.TryParse(v.GetString(), out _)))
                    throw new InvalidDataException($"{t.Id}: güç modu bir GUID olmalı");
                if (a.Type == "bcd" && (!BootConfig.Allowed.Contains(a.Name) || a.Value is null))
                    throw new InvalidDataException($"{t.Id}: izin verilmeyen önyükleme ayarı ({a.Name})");
            }
        }
    }
}
