using System.Diagnostics;
using System.Text.RegularExpressions;

namespace TridentControl.Core.Dev;

/// <summary>Bilgisayar mühendisliği öğrencisinin her gün işine yarayan küçük araçlar.</summary>
public static partial class DevTools
{
    public sealed record PortOwner(string Protocol, string LocalAddress, int Port, int Pid, string ProcessName);

    /// <summary>"3000 portunu kim tutuyor?" sorusunun cevabı. netstat -ano çıktısını ayrıştırır.</summary>
    public static IReadOnlyList<PortOwner> ListeningPorts()
    {
        var output = Run("netstat", "-ano");
        return ParseNetstat(output)
            .Select(p => p with { ProcessName = ProcessNameOf(p.Pid) })
            .OrderBy(p => p.Port)
            .ToList();
    }

    internal static IEnumerable<PortOwner> ParseNetstat(string output)
    {
        foreach (Match m in NetstatLine().Matches(output))
        {
            var proto = m.Groups["proto"].Value;
            var state = m.Groups["state"].Value;
            if (proto == "TCP" && !state.Equals("LISTENING", StringComparison.OrdinalIgnoreCase) && state != "DİNLİYOR") continue;
            yield return new PortOwner(proto, m.Groups["addr"].Value, int.Parse(m.Groups["port"].Value), int.Parse(m.Groups["pid"].Value), "");
        }
    }

    [GeneratedRegex(@"^\s*(?<proto>TCP|UDP)\s+(?<addr>\[?[0-9a-fA-F\.:%\*]+\]?):(?<port>\d+)\s+\S+\s+(?:(?<state>\S+)\s+)?(?<pid>\d+)\s*$", RegexOptions.Multiline)]
    private static partial Regex NetstatLine();

    public sealed record ToolVersion(string Name, string? Version);

    /// <summary>Geliştirme ortamı kontrolü: hangi araç kurulu, hangi sürüm.</summary>
    public static IReadOnlyList<ToolVersion> CheckToolchain() =>
    [
        new("Git", FirstLine("git", "--version")),
        new("Node.js", FirstLine("node", "--version")),
        new("Python", FirstLine("python", "--version")),
        new(".NET SDK", FirstLine("dotnet", "--version")),
        new("Java", FirstLine("java", "-version", stderr: true)),
        new("WSL", FirstLine("wsl", "--version")),
        new("Docker", FirstLine("docker", "--version")),
    ];

    /// <summary>
    /// WSL2'nin RAM'i yemesini sınırlar (%UserProfile%\.wslconfig). Var olan dosya .bak olarak saklanır.
    /// </summary>
    public static string WriteWslConfig(int memoryGb, int processors)
    {
        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".wslconfig");
        if (File.Exists(path)) File.Copy(path, path + ".bak", overwrite: true);
        File.WriteAllText(path, $"[wsl2]\r\nmemory={memoryGb}GB\r\nprocessors={processors}\r\n");
        return path;
    }

    private static string ProcessNameOf(int pid)
    {
        try { return Process.GetProcessById(pid).ProcessName; } catch { return "?"; }
    }

    private static string? FirstLine(string exe, string args, bool stderr = false)
    {
        try
        {
            var psi = new ProcessStartInfo(exe, args)
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = System.Text.Encoding.UTF8,
            };
            psi.Environment["WSL_UTF8"] = "1"; // wsl.exe yoksa UTF-16 yazar
            using var p = Process.Start(psi);
            if (p is null) return null;
            var text = stderr ? p.StandardError.ReadToEnd() : p.StandardOutput.ReadToEnd();
            p.WaitForExit(3000);
            return text.Replace("\0", "").Split('\n', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim();
        }
        catch { return null; }
    }

    private static string Run(string exe, string args)
    {
        using var p = Process.Start(new ProcessStartInfo(exe, args)
        { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true })!;
        var text = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        return text;
    }
}
