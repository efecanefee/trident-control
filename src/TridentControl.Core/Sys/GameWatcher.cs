using System.Diagnostics;
using Microsoft.Win32;

namespace TridentControl.Core.Sys;

/// <summary>
/// Çalışan oyunu bulur. Liste elle tutulmaz: Windows'un kendi oyun kaydı (GameConfigStore) ve bilinen oyun klasörleri kullanılır.
/// Bu yüzden markadan bağımsız, her Windows 10/11'de çalışır.
/// </summary>
public sealed class GameWatcher
{
    private static readonly string[] GameFolders = [@"\steamapps\common\", @"\Epic Games\", @"\EA Games\", @"\Riot Games\", @"\GOG Galaxy\Games\", @"\XboxGames\", @"\Ubisoft Game Launcher\games\"];

    // Oyun klasöründe durup oyun olmayanlar
    private static readonly string[] NotGames =
    [
        "wallpaper32", "wallpaper64", "launcher", "crashhandler", "crashreport", "crashpad", "easyanticheat", "beservice", "battleye", "installer", "setup",
        "redist", "steamvr", "vrserver", "webhelper", "riotclient", "epicgames", "eos", "helper", "updater",
    ];

    private HashSet<string> _known = [];
    private DateTime _knownAt;
    // Her 5 saniyede bütün süreçlerin yolunu sormamak için: pid yeniden kullanılırsa diye ad da tutulur.
    private readonly Dictionary<int, (string Name, bool Game)> _seen = [];

    /// <returns>Oyunun süreç adı ya da null.</returns>
    public string? Running()
    {
        if (DateTime.UtcNow - _knownAt > TimeSpan.FromMinutes(5)) { _known = ReadKnown(); _knownAt = DateTime.UtcNow; }
        string? found = null;
        var alive = new HashSet<int>();
        foreach (var p in Process.GetProcesses())
            using (p)
            {
                alive.Add(p.Id);
                if (!_seen.TryGetValue(p.Id, out var s) || s.Name != p.ProcessName)
                    _seen[p.Id] = s = (p.ProcessName, ProcessPath.Of(p.Id) is { } path && IsGame(path, _known));
                if (s.Game) found ??= s.Name;
            }
        foreach (var dead in _seen.Keys.Where(k => !alive.Contains(k)).ToList()) _seen.Remove(dead);
        return found;
    }

    internal static bool IsGame(string path, IReadOnlySet<string> known)
    {
        var name = Path.GetFileNameWithoutExtension(path);
        if (NotGames.Any(n => name.Contains(n, StringComparison.OrdinalIgnoreCase))) return false;
        return known.Contains(path) || GameFolders.Any(f => path.Contains(f, StringComparison.OrdinalIgnoreCase));
    }

    private static HashSet<string> ReadKnown()
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var root = Registry.CurrentUser.OpenSubKey(@"System\GameConfigStore\Children");
            foreach (var id in root?.GetSubKeyNames() ?? [])
            {
                using var k = root!.OpenSubKey(id);
                if (k?.GetValue("MatchedExeFullPath") is string p) set.Add(p);
            }
        }
        catch { /* liste okunamazsa klasör kuralı yeter */ }
        return set;
    }
}
