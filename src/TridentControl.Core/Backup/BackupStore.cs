using System.Text.Json;
using System.Text.Json.Serialization;

namespace TridentControl.Core.Backup;

/// <summary>
/// Her değişikliğin ESKİ değerini diske yazar. Uygulama çökse ya da bilgisayar kapansa bile
/// "Tümünü geri al" bu dosyadan çalışır. Kural: önce yedek, sonra değişiklik.
/// </summary>
public sealed class BackupStore
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly string _path;
    private readonly object _gate = new();
    private Dictionary<string, BackupEntry> _entries;

    public BackupStore(string path)
    {
        _path = path;
        _entries = Load(path);
    }

    public static string DefaultPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "TridentControl", "backup.json");

    public IReadOnlyCollection<BackupEntry> Entries
    {
        get { lock (_gate) return _entries.Values.ToList(); }
    }

    public bool Contains(string key)
    {
        lock (_gate) return _entries.ContainsKey(key);
    }

    /// <summary>İlk değeri saklar. Aynı anahtar ikinci kez gelirse ilk (gerçek orijinal) değer korunur.</summary>
    public void RememberOriginal(BackupEntry entry)
    {
        lock (_gate)
        {
            if (_entries.ContainsKey(entry.Key)) return;
            _entries[entry.Key] = entry;
            Save();
        }
    }

    public BackupEntry? Get(string key)
    {
        lock (_gate) return _entries.TryGetValue(key, out var e) ? e : null;
    }

    public void Forget(string key)
    {
        lock (_gate)
        {
            if (_entries.Remove(key)) Save();
        }
    }

    private void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var tmp = _path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(_entries, Json));
        File.Move(tmp, _path, overwrite: true); // yarım yazılmış dosya kalmasın
    }

    private static Dictionary<string, BackupEntry> Load(string path)
    {
        try
        {
            if (!File.Exists(path)) return new();
            return JsonSerializer.Deserialize<Dictionary<string, BackupEntry>>(File.ReadAllText(path), Json) ?? new();
        }
        catch (JsonException)
        {
            // Bozuk yedeği silmeyiz; kenara alıp yenisini başlatırız.
            File.Copy(path, path + ".corrupt-" + DateTime.Now.ToString("yyyyMMddHHmmss"), overwrite: true);
            return new();
        }
    }
}

/// <param name="Key">Benzersiz anahtar, ör. "reg:HKCU\Control Panel\Mouse\MouseSpeed".</param>
/// <param name="Kind">registry | service | powercfg | scheme | bcd</param>
/// <param name="Existed">Değer önceden var mıydı? Yoksa geri alırken silinir.</param>
/// <param name="CreatedKey">Kayıt anahtarının kendisini de biz açtıysak en üstteki yeni anahtar; geri alırken boşsa silinir.</param>
public sealed record BackupEntry(
    string Key,
    string Kind,
    bool Existed,
    string? ValueKind,
    string? Value,
    DateTimeOffset SavedAt,
    string? CreatedKey = null);
