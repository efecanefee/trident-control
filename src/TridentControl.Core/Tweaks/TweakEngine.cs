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

    public TweakState GetState(TweakDefinition t)
    {
        var applied = t.Actions.Count(a => IsActionApplied(a));
        return applied == 0 ? TweakState.Off : applied == t.Actions.Count ? TweakState.On : TweakState.Partial;
    }

    public void Apply(TweakDefinition t)
    {
        foreach (var a in t.Actions)
        {
            switch (a.Type)
            {
                case "registry": ApplyRegistry(a); break;
                case "service": ApplyService(a); break;
                case "powercfg": power.SetAcValue(a.Subgroup!, a.Setting!, a.AcValue!.Value); break;
                default: throw new NotSupportedException(a.Type);
            }
        }
        Log?.Invoke($"Uygulandı: {t.Title}");
    }

    public void Undo(TweakDefinition t)
    {
        foreach (var a in t.Actions.Reverse())
        {
            var key = KeyFor(a);
            var entry = backup.Get(key);
            if (entry is null) continue;
            switch (entry.Kind)
            {
                case "registry": RestoreRegistry(a, entry); break;
                case "service": SetStartMode(a.Service!, entry.Value!); break;
                case "powercfg": power.RestoreFromBackup(entry); break;
            }
            backup.Forget(key);
        }
        Log?.Invoke($"Geri alındı: {t.Title}");
    }

    /// <summary>Yedekteki her şeyi, katalogda olmasa bile, geri yükler.</summary>
    public int UndoAll()
    {
        var count = 0;
        foreach (var e in backup.Entries.OrderByDescending(e => e.SavedAt))
        {
            try
            {
                switch (e.Kind)
                {
                    case "registry":
                        var (path, name) = SplitRegKey(e.Key);
                        RestoreRegistry(new TweakAction { Type = "registry", Path = path, Name = name }, e);
                        break;
                    case "service":
                        SetStartMode(e.Key["svc:".Length..], e.Value!);
                        break;
                    case "powercfg":
                    case "scheme":
                        power.RestoreFromBackup(e);
                        break;
                }
                backup.Forget(e.Key);
                count++;
            }
            catch (Exception ex)
            {
                Log?.Invoke($"Geri alınamadı ({e.Key}): {ex.Message}");
            }
        }
        return count;
    }

    // ── registry ──

    private void ApplyRegistry(TweakAction a)
    {
        var key = KeyFor(a);
        using var k = OpenKey(a.Path!, writable: true, create: true);
        var old = k.GetValue(a.Name!, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        backup.RememberOriginal(new BackupEntry(key, "registry", old is not null,
            old is null ? null : k.GetValueKind(a.Name!).ToString(), old?.ToString(), DateTimeOffset.Now));
        var (kind, value) = Convert(a);
        k.SetValue(a.Name!, value, kind);
    }

    private static void RestoreRegistry(TweakAction a, BackupEntry e)
    {
        using var k = OpenKey(a.Path!, writable: true, create: true);
        if (!e.Existed) { k.DeleteValue(a.Name!, throwOnMissingValue: false); return; }
        var kind = Enum.Parse<RegistryValueKind>(e.ValueKind!);
        object value = kind switch
        {
            RegistryValueKind.DWord => unchecked((int)long.Parse(e.Value!)),
            RegistryValueKind.QWord => long.Parse(e.Value!),
            _ => e.Value!,
        };
        k.SetValue(a.Name!, value, kind);
    }

    private static bool IsActionApplied(TweakAction a)
    {
        try
        {
            switch (a.Type)
            {
                case "registry":
                    using (var k = OpenKey(a.Path!, writable: false, create: false))
                    {
                        var cur = k?.GetValue(a.Name!);
                        return cur is not null && cur.ToString() == Convert(a).value.ToString();
                    }
                case "service":
                    using (var sc = new ServiceController(a.Service!))
                        return sc.StartType.ToString() == a.StartMode;
                default:
                    return false; // powercfg durumu PowerPlanService üzerinden okunur
            }
        }
        catch { return false; }
    }

    private static (RegistryValueKind kind, object value) Convert(TweakAction a)
    {
        var v = a.Value!.Value;
        return a.ValueKind switch
        {
            "DWord" => (RegistryValueKind.DWord, v.ValueKind == JsonValueKind.Number ? v.GetInt32() : int.Parse(v.GetString()!)),
            "QWord" => (RegistryValueKind.QWord, v.GetInt64()),
            "String" => (RegistryValueKind.String, v.ValueKind == JsonValueKind.String ? v.GetString()! : v.ToString()),
            _ => throw new NotSupportedException(a.ValueKind),
        };
    }

    private static RegistryKey OpenKey(string path, bool writable, bool create)
    {
        var (hive, sub) = path.Split('\\', 2) switch
        {
            ["HKCU", var s] => (Registry.CurrentUser, s),
            ["HKLM", var s] => (Registry.LocalMachine, s),
            _ => throw new ArgumentException($"Desteklenmeyen kök: {path}"),
        };
        return create ? hive.CreateSubKey(sub, writable) : hive.OpenSubKey(sub, writable)!;
    }

    // ── service ──

    private void ApplyService(TweakAction a)
    {
        using var sc = new ServiceController(a.Service!);
        backup.RememberOriginal(new BackupEntry($"svc:{a.Service}", "service", true, null, sc.StartType.ToString(), DateTimeOffset.Now));
        SetStartMode(a.Service!, a.StartMode!);
    }

    private static void SetStartMode(string service, string mode)
    {
        var arg = mode switch { "Automatic" => "auto", "Manual" => "demand", "Disabled" => "disabled", _ => throw new ArgumentException(mode) };
        using var p = Process.Start(new ProcessStartInfo("sc.exe", $"config \"{service}\" start= {arg}")
        { CreateNoWindow = true, UseShellExecute = false })!;
        p.WaitForExit();
    }

    // ── yardımcılar ──

    internal static string KeyFor(TweakAction a) => a.Type switch
    {
        "registry" => $"reg:{a.Path}\\{a.Name}",
        "service" => $"svc:{a.Service}",
        "powercfg" => $"pwr:{a.Subgroup}/{a.Setting}",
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
