using System.Diagnostics;

namespace TridentControl.Core.Sys;

public enum CloseResult { NotRunning, Closed, Refused }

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
                    var path = ProcessPath.Of(p.Id);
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

    // Oyun sırasında genelde işe yaramayan arka plan programları; seçim ekranında işaretli gelir.
    private static readonly HashSet<string> UsuallyIdle = new(StringComparer.OrdinalIgnoreCase)
    {
        "EpicGamesLauncher", "EADesktop", "EABackgroundService", "GalaxyClient", "UbisoftConnect", "upc", "Zoom", "Teams", "ms-teams",
        "OneDrive", "Docker Desktop", "com.docker.backend", "AcroCEF", "Acrobat",
    };

    private static readonly HashSet<string> Launchers = new(StringComparer.OrdinalIgnoreCase)
    { "EpicGamesLauncher", "EADesktop", "EABackgroundService", "GalaxyClient", "UbisoftConnect", "upc", "steam", "RiotClientServices" };

    /// <summary>Oyun çalışırken kapatılırsa oyunu da kapatabilecek mağaza uygulaması.</summary>
    public static bool IsLauncher(string processName) => Launchers.Contains(processName);

    public static bool IsUsuallyIdle(string processName) => UsuallyIdle.Contains(processName);

    public static string Close(string processName) => TryClose(processName) switch
    {
        CloseResult.Closed => $"{processName} kapatıldı.",
        CloseResult.Refused => $"{processName} kapanmadı, belki kaydetmeni bekliyor.",
        _ => $"{processName} çalışmıyor.",
    };

    /// <summary>Önce pencereden kapatmayı ister; pencere 5 saniyede kapanmazsa dokunmaz, çünkü kaydedilmemiş iş olabilir.</summary>
    public static CloseResult TryClose(string processName)
    {
        if (Never.Contains(processName)) return CloseResult.Refused;
        var procs = Process.GetProcessesByName(processName);
        if (procs.Length == 0) return CloseResult.NotRunning;
        try
        {
            var asked = procs.Where(p => { try { return p.MainWindowHandle != 0 && p.CloseMainWindow(); } catch { return false; } }).ToList();
            foreach (var p in asked) p.WaitForExit(5000);
            if (asked.Any(p => !p.HasExited)) return CloseResult.Refused;
            foreach (var p in procs)
                try { p.Refresh(); if (!p.HasExited && p.MainWindowHandle == 0) p.Kill(); } catch { /* kendiliğinden kapanmış olabilir */ }
            return CloseResult.Closed;
        }
        finally { foreach (var p in procs) p.Dispose(); }
    }
}
