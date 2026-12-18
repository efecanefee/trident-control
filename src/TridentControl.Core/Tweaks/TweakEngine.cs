using System.Diagnostics;
using System.ServiceProcess;
using System.Text.Json;
using Microsoft.Win32;
using TridentControl.Core.Backup;
using TridentControl.Core.Power;

namespace TridentControl.Core.Tweaks;

/// <summary>
/// Ayarları uygular ve geri alır. Her eylemden ÖNCE eski değer BackupStore'a yazılır.
/// </summary>
public sealed class TweakEngine(BackupStore backup, PowerPlanService power)
{
    public event Action<string>? Log;

    /// <summary>Ayar bu bilgisayarda anlamlı mı? Servisi ya da aygıtı olmayan ayar arayüzde kapalı görünür.</summary>
    public bool IsSupported(TweakDefinition t)
    {
        if (t.OnlyOn == "laptop" && !TweakTargets.IsLaptop) return false;
        if (t.OnlyOn == "desktop" && TweakTargets.IsLaptop) return false;
        return Targets(t).Count > 0;
    }

    public TweakState GetState(TweakDefinition t)
    {
        var targets = Targets(t);
        if (targets.Count == 0) return TweakState.Off;
        var applied = targets.Count(IsActionApplied);
        return applied == 0 ? TweakState.Off : applied == targets.Count ? TweakState.On : TweakState.Partial;
    }

    public void Apply(TweakDefinition t)
    {
        if (!IsSupported(t)) throw new InvalidOperationException("Bu ayar bu bilgisayarda geçerli değil.");
        try
        {
            foreach (var a in Targets(t))
            {
                if (IsActionApplied(a)) continue; // zaten öyle: ne değiştir ne yedekle
                switch (a.Type)
                {
                    case "registry": ApplyRegistry(a); break;
                    case "service": ApplyService(a); break;
                    case "powercfg": power.SetAcValue(a.Subgroup!, a.Setting!, a.AcValue!.Value); break;
                    case "powercfg-dc": power.SetDcValue(a.Subgroup!, a.Setting!, a.DcValue!.Value); break;
                    case "bcd": ApplyBoot(a); break;
                    case "powermode": ApplyPowerMode(a); break;
                    default: throw new NotSupportedException(a.Type);
                }
            }
        }
        catch
        {
            // Yarım kalan ayar bırakma.
            try { Undo(t); } catch { }
            throw;
        }
        Log?.Invoke($"Uygulandı: {t.Title}");
    }

    /// <summary>İlk değere döner. Geri alınacak yedek yoksa false: ayar TridentControl'den önce de böyleydi.</summary>
    public bool Undo(TweakDefinition t)
    {
        var entries = backup.Entries.Where(e => t.Actions.Any(a => Owns(a, e.Key))).OrderByDescending(e => e.SavedAt).ToList();
        foreach (var e in entries) { Restore(e); backup.Forget(e.Key); }
        if (entries.Count > 0) Log?.Invoke($"Geri alındı: {t.Title}");
        return entries.Count > 0;
    }

    /// <summary>Yedekteki her şeyi, katalogda olmasa bile, geri yükler.</summary>
    public int UndoAll()
    {
        var count = 0;
        foreach (var e in backup.Entries.OrderByDescending(e => e.SavedAt))
        {
            try { Restore(e); backup.Forget(e.Key); count++; }
            catch (Exception ex) { Log?.Invoke($"Geri alınamadı ({e.Key}): {ex.Message}"); }
        }
        return count;
    }

    private void Restore(BackupEntry e)
    {
        switch (e.Kind)
        {
            case "registry": RestoreRegistry(e); break;
            case "service": RestoreService(e); break;
            case "powercfg":
            case "powercfg-dc":
            case "scheme": power.RestoreFromBackup(e); break;
            case "bcd": BootConfig.Write(e.Key["bcd:".Length..], e.Existed ? e.Value : null); break;
            case "powermode": if (Guid.TryParse(e.Value, out var g)) PowerMode.TrySet(g); break;
            default: throw new NotSupportedException(e.Kind);
        }
    }

    /// <summary>Yer tutucuları açar, bu bilgisayarda olmayan servisleri eler.</summary>
    private static List<TweakAction> Targets(TweakDefinition t) => t.Actions.SelectMany(a => a.Type switch
    {
        "registry" => TweakTargets.Expand(a.Path!).Select(p => a with { Path = p }),
        "service" => ServiceExists(a.Service!) ? [a] : [],
        "powermode" => PowerMode.Get() is not null ? [a] : [],
        _ => (IEnumerable<TweakAction>)[a],
    }).ToList();

    private static bool Owns(TweakAction a, string key)
    {
        if (a.Type != "registry" || !TweakTargets.IsTemplate(a.Path!)) return key == KeyFor(a);
        if (!key.StartsWith("reg:", StringComparison.Ordinal)) return false;
        var (path, name) = SplitRegKey(key);
        return name == a.Name && TweakTargets.Matches(a.Path!, path);
    }

    private bool IsActionApplied(TweakAction a)
    {
        try
        {
            switch (a.Type)
            {
                case "registry":
                    using (var k = OpenKey(a.Path!, writable: false))
                    {
                        var cur = k?.GetValue(a.Name!);
                        return cur is not null && cur.ToString() == Convert(a).value.ToString();
                    }
                case "service":
                    using (var sc = new ServiceController(a.Service!))
                        return sc.StartType.ToString() == a.StartMode;
                case "powercfg":
                    return power.GetAcValue(a.Subgroup!, a.Setting!) == a.AcValue;
                case "powercfg-dc":
                    return power.GetDcValue(a.Subgroup!, a.Setting!) == a.DcValue;
                case "bcd":
                    return BootConfig.Read(a.Name!) == a.Value!.Value.GetString();
                case "powermode":
                    return PowerMode.Get() == Guid.Parse(a.Value!.Value.GetString()!);
                default:
                    return false;
            }
        }
        catch { return false; }
    }

    // ── registry ──

    private void ApplyRegistry(TweakAction a)
    {
        var created = FirstMissingKey(a.Path!);
        object? old = null;
        string? oldKind = null;
        using (var r = OpenKey(a.Path!, writable: false))
        {
            old = r?.GetValue(a.Name!, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            if (old is not null) oldKind = r!.GetValueKind(a.Name!).ToString();
        }
        if (oldKind is not (null or "DWord" or "QWord" or "String" or "ExpandString"))
            throw new InvalidOperationException($"{a.Name}: beklenmeyen değer türü ({oldKind}), dokunulmadı");
        backup.RememberOriginal(new BackupEntry(KeyFor(a), "registry", old is not null, oldKind, old?.ToString(), DateTimeOffset.Now, created));
        var (kind, value) = Convert(a);
        using var k = CreateKey(a.Path!);
        k.SetValue(a.Name!, value, kind);
    }

    private static void RestoreRegistry(BackupEntry e)
    {
        var (path, name) = SplitRegKey(e.Key);
        if (!e.Existed)
        {
            using (var k = OpenKey(path, writable: true)) k?.DeleteValue(name, throwOnMissingValue: false);
            if (e.CreatedKey is not null) RemoveEmptyKeys(path, e.CreatedKey);
            return;
        }
        var kind = Enum.Parse<RegistryValueKind>(e.ValueKind!);
        object value = kind switch
        {
            RegistryValueKind.DWord => unchecked((int)long.Parse(e.Value!)),
            RegistryValueKind.QWord => long.Parse(e.Value!),
            _ => e.Value!,
        };
        using var w = CreateKey(path);
        w.SetValue(name, value, kind);
    }

    /// <summary>Yolun henüz var olmayan en üst anahtarı; hepsi varsa null.</summary>
    private static string? FirstMissingKey(string path)
    {
        string? missing = null;
        for (var p = path; p.Contains('\\'); p = p[..p.LastIndexOf('\\')])
        {
            using var k = OpenKey(p, writable: false);
            if (k is not null) break;
            missing = p;
        }
        return missing;
    }

    /// <summary>Bizim açtığımız anahtarları aşağıdan yukarı, yalnızca tamamen boşsa siler.</summary>
    private static void RemoveEmptyKeys(string path, string top)
    {
        for (var p = path; p.Length >= top.Length && p.StartsWith(top, StringComparison.OrdinalIgnoreCase); p = p[..p.LastIndexOf('\\')])
        {
            using (var k = OpenKey(p, writable: false))
                if (k is not null && (k.ValueCount > 0 || k.SubKeyCount > 0)) return;
            var (hive, sub) = SplitHive(p);
            hive.DeleteSubKey(sub, throwOnMissingSubKey: false);
        }
    }

    private static (RegistryValueKind kind, object value) Convert(TweakAction a)
    {
        var v = a.Value!.Value;
        return a.ValueKind switch
        {
            "DWord" => (RegistryValueKind.DWord, v.ValueKind == JsonValueKind.Number ? unchecked((int)v.GetInt64()) : int.Parse(v.GetString()!)),
            "QWord" => (RegistryValueKind.QWord, v.GetInt64()),
            "String" => (RegistryValueKind.String, v.ValueKind == JsonValueKind.String ? v.GetString()! : v.ToString()),
            _ => throw new NotSupportedException(a.ValueKind),
        };
    }

    private static (RegistryKey hive, string sub) SplitHive(string path) => path.Split('\\', 2) switch
    {
        ["HKCU", var s] => (Registry.CurrentUser, s),
        ["HKLM", var s] => (Registry.LocalMachine, s),
        _ => throw new ArgumentException($"Desteklenmeyen kök: {path}"),
    };

    private static RegistryKey? OpenKey(string path, bool writable)
    {
        var (hive, sub) = SplitHive(path);
        return hive.OpenSubKey(sub, writable);
    }

    private static RegistryKey CreateKey(string path)
    {
        var (hive, sub) = SplitHive(path);
        return hive.CreateSubKey(sub, writable: true);
    }

    // ── service ──

    private static bool ServiceExists(string name)
    {
        using var k = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\{name}");
        return k is not null;
    }

    private void ApplyService(TweakAction a)
    {
        using var sc = new ServiceController(a.Service!);
        var running = sc.Status is ServiceControllerStatus.Running or ServiceControllerStatus.StartPending;
        var mode = sc.StartType == ServiceStartMode.Automatic && IsDelayed(a.Service!) ? "AutomaticDelayed" : sc.StartType.ToString();
        backup.RememberOriginal(new BackupEntry($"svc:{a.Service}", "service", true, running ? "Running" : "Stopped", mode, DateTimeOffset.Now));
        SetStartMode(a.Service!, a.StartMode!);
        if (a.StartMode != "Automatic" && running && sc.CanStop)
        {
            // Durdurulamazsa sorun değil: yeni başlangıç türü bir sonraki açılışta geçerli olur.
            try { sc.Stop(stopDependentServices: false); sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(5)); } catch { }
        }
    }

    private static void RestoreService(BackupEntry e)
    {
        var name = e.Key["svc:".Length..];
        if (!ServiceExists(name)) return;
        SetStartMode(name, e.Value!);
        if (e.ValueKind != "Running") return;
        using var sc = new ServiceController(name);
        if (sc.Status == ServiceControllerStatus.Stopped) { try { sc.Start(); } catch { } }
    }

    private static bool IsDelayed(string service)
    {
        using var k = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\{service}");
        return k?.GetValue("DelayedAutostart") is 1;
    }

    private static void SetStartMode(string service, string mode)
    {
        var arg = mode switch
        {
            "Automatic" => "auto",
            "AutomaticDelayed" => "delayed-auto",
            "Manual" => "demand",
            "Disabled" => "disabled",
            _ => throw new ArgumentException(mode),
        };
        using var p = Process.Start(new ProcessStartInfo("sc.exe", $"config \"{service}\" start= {arg}")
        { CreateNoWindow = true, UseShellExecute = false })!;
        p.WaitForExit();
        if (p.ExitCode != 0) throw new InvalidOperationException($"{service} servisi değiştirilemedi ({p.ExitCode})");
    }

    // ── önyükleme ──

    private void ApplyBoot(TweakAction a)
    {
        var old = BootConfig.Read(a.Name!);
        backup.RememberOriginal(new BackupEntry(KeyFor(a), "bcd", old is not null, null, old, DateTimeOffset.Now));
        BootConfig.Write(a.Name!, a.Value!.Value.GetString());
    }

    // ── Windows güç modu ──

    private void ApplyPowerMode(TweakAction a)
    {
        var old = PowerMode.Get() ?? throw new InvalidOperationException("Güç modu okunamadı.");
        backup.RememberOriginal(new BackupEntry(KeyFor(a), "powermode", true, null, old.ToString(), DateTimeOffset.Now));
        PowerMode.Set(Guid.Parse(a.Value!.Value.GetString()!));
    }

    // ── yardımcılar ──

    internal static string KeyFor(TweakAction a) => a.Type switch
    {
        "registry" => $"reg:{a.Path}\\{a.Name}",
        "service" => $"svc:{a.Service}",
        "powercfg" => $"pwr:{a.Subgroup}/{a.Setting}",
        "powercfg-dc" => $"pwrdc:{a.Subgroup}/{a.Setting}",
        "bcd" => $"bcd:{a.Name}",
        "powermode" => "powermode",
        _ => throw new NotSupportedException(a.Type),
    };

    internal static (string path, string name) SplitRegKey(string key)
    {
        var body = key["reg:".Length..];
        var i = body.LastIndexOf('\\');
        return (body[..i], body[(i + 1)..]);
    }
}

public enum TweakState { Off, Partial, On }
