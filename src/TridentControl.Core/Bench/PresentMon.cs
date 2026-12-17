using System.Diagnostics;

namespace TridentControl.Core.Bench;

/// <summary>PresentMon konsol sürümünü başlatıp bir oyunun kare sürelerini CSV'ye kaydeder. Yönetici izni ister.</summary>
public static class PresentMon
{
    public const string WingetId = "Intel.PresentMon.Console";

    public static string? Find()
    {
        var dirs = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Append(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WinGet", "Links"))
            .Append(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "WinGet", "Links"));
        return dirs.Select(d => Path.Combine(d, "presentmon.exe")).FirstOrDefault(File.Exists);
    }

    /// <summary>Penceresi olan ve oyun olabilecek kadar bellek kullanan süreçler.</summary>
    public static IReadOnlyList<string> Candidates()
    {
        var list = new List<string>();
        foreach (var p in Process.GetProcesses())
            using (p)
                try { if (p.MainWindowHandle != 0 && p.WorkingSet64 > 200L << 20) list.Add(p.ProcessName + ".exe"); } catch { }
        return list.Distinct().Order().ToList();
    }

    public static async Task<string> CaptureAsync(string exe, string processName, TimeSpan duration, string folder)
    {
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, $"{Path.GetFileNameWithoutExtension(processName)}-{DateTime.Now:yyyyMMdd-HHmmss}.csv");
        var psi = new ProcessStartInfo(exe) { CreateNoWindow = true, UseShellExecute = false };
        foreach (var a in Arguments(processName, duration, file)) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        await p.WaitForExitAsync();
        return File.Exists(file) ? file : throw new InvalidOperationException($"{processName} için kare kaydedilemedi. Oyun açık ve ön planda mı?");
    }

    internal static string[] Arguments(string processName, TimeSpan duration, string file) =>
        ["--process_name", processName, "--output_file", file, "--timed", ((int)duration.TotalSeconds).ToString(), "--terminate_after_timed", "--no_console_stats", "--stop_existing_session"];
}
