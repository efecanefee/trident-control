using System.Text.Json;
using TridentControl.Core.Tweaks;

namespace TridentControl.Core.Profiles;

/// <summary>
/// Açık ayarların paylaşılabilir listesi. Yalnızca katalogdaki ayar kimliklerini taşır; kayıt yolu ya da komut taşımaz.
/// Başkasından gelen bir dosya bu yüzden katalogda olmayan bir şey yaptıramaz.
/// </summary>
public sealed record ProfileFile(int Version, string App, DateTimeOffset SavedAt, IReadOnlyList<string> Tweaks)
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };

    public static void Export(string path, IEnumerable<string> enabledIds) =>
        File.WriteAllText(path, JsonSerializer.Serialize(new ProfileFile(1, "TridentControl", DateTimeOffset.Now, enabledIds.Order().ToList()), Json));

    /// <returns>Katalogdaki karşılıklar ve bu sürümün tanımadığı kimlikler.</returns>
    public static (IReadOnlyList<TweakDefinition> Known, IReadOnlyList<string> Unknown) Import(string path, IReadOnlyList<TweakDefinition> catalog)
    {
        ProfileFile? p;
        try { p = JsonSerializer.Deserialize<ProfileFile>(File.ReadAllText(path), Json); }
        catch (JsonException) { p = null; }
        if (p is not { App: "TridentControl", Tweaks: not null }) throw new InvalidDataException("Bu dosya bir TridentControl profili değil.");
        if (p.Version != 1) throw new InvalidDataException($"Profil sürümü tanınmıyor ({p.Version}).");
        var byId = catalog.ToDictionary(t => t.Id);
        return (p.Tweaks.Distinct().Where(byId.ContainsKey).Select(i => byId[i]).ToList(), p.Tweaks.Where(i => !byId.ContainsKey(i)).ToList());
    }
}
