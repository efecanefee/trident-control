using System.Diagnostics;

namespace TridentControl.Core.Sys;

public sealed record BackgroundApp(string ProcessName, string Title, long MemoryMb);

/// <summary>Oyuna başlamadan önce bellek açmak için çok yer tutan programları listeler. Kapatılacakları kullanıcı seçer.</summary>
public static class BackgroundApps
{
    // Kapatılırsa ekranı, sesi, hile korumasını ya da bu uygulamayı bozan süreçler listeye hiç girmez.
    private static readonly HashSet<string> Never = new(StringComparer.OrdinalIgnoreCase)
    {
        "TridentControl", "dotnet", "explorer", "dwm", "csrss", "winlogon", "nvcontainer", "NVDisplay.Container", "RadeonSoftware",
        "SecurityHealthSystray", "MsMpEng", "vgtray", "vgc", "EasyAntiCheat", "BEService", "faceitservice",
    };

    public static IReadOnlyList<BackgroundApp> List(int minMb = 60)
    {
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\";
        var session = Process.GetCurrentProcess().SessionId;
        var all = new List<(string Name, string Title, long Bytes)>();
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                try
                {
                    if (p.SessionId != session || Never.Contains(p.ProcessName)) continue;
                    var path = p.MainModule?.FileName;
                    if (path is null || path.StartsWith(windows, StringComparison.OrdinalIgnoreCase)) continue;
                    var title = FileVersionInfo.GetVersionInfo(path).FileDescription?.Trim();
                    all.Add((p.ProcessName, string.IsNullOrEmpty(title) || title.Length > 40 ? p.ProcessName : title, p.WorkingSet64));
                }
                catch { /* erişilemeyen süreç bizim işimiz değil */ }
            }
        }
        return all.GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .Select(g => new BackgroundApp(g.Key, g.First().Title, g.Sum(p => p.Bytes) >> 20))
            .Where(a => a.MemoryMb >= minMb).OrderByDescending(a => a.MemoryMb).Take(14).ToList();
    }

    /// <summary>Önce pencereden kapatmayı ister; pencere 5 saniyede kapanmazsa dokunmaz, çünkü kaydedilmemiş iş olabilir.</summary>
    public static string Close(string processName)
    {
        if (Never.Contains(processName)) return $"{processName} kapatılmaz.";
        var procs = Process.GetProcessesByName(processName);
        var asked = procs.Where(p => { try { return p.MainWindowHandle != 0 && p.CloseMainWindow(); } catch { return false; } }).ToList();
        foreach (var p in asked) p.WaitForExit(5000);
        if (asked.Any(p => !p.HasExited)) return $"{processName} kapanmadı, belki kaydetmeni bekliyor.";
        foreach (var p in procs)
        {
            try { if (!p.HasExited && p.MainWindowHandle == 0) p.Kill(); } catch { /* kendiliğinden kapanmış olabilir */ }
            p.Dispose();
        }
        return $"{processName} kapatıldı.";
    }
}
