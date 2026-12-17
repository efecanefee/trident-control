using System.Diagnostics;
using System.Management;
using System.Text.RegularExpressions;

namespace TridentControl.Core.Tweaks;

/// <summary>Önyükleme ayarları (bcdedit). Yalnızca zamanlayıcı seçenekleri; BitLocker açıksa ya da durumu okunamıyorsa dokunmaz.</summary>
public static class BootConfig
{
    public static readonly string[] Allowed = ["disabledynamictick", "useplatformtick"];

    public static string? Read(string name) => Parse(Run("/enum {current}"), name);

    internal static string? Parse(string output, string name)
    {
        var m = Regex.Match(output, $@"^{Regex.Escape(name)}\s+(\S+)", RegexOptions.Multiline | RegexOptions.IgnoreCase);
        if (!m.Success) return null;
        return m.Groups[1].Value.ToLowerInvariant() is "yes" or "evet" or "true" or "on" ? "yes" : "no";
    }

    public static void Write(string name, string? value)
    {
        if (!Allowed.Contains(name)) throw new InvalidOperationException($"İzin verilmeyen önyükleme ayarı: {name}");
        if (value is not (null or "yes" or "no")) throw new ArgumentException(value);
        if (IsBitLockerOn() != false)
            throw new InvalidOperationException("BitLocker açık ya da durumu okunamadı. Kurtarma anahtarı istenmesin diye önyükleme ayarına dokunulmadı.");
        Run(value is null ? $"/deletevalue {{current}} {name}" : $"/set {{current}} {name} {value}");
    }

    private static bool? IsBitLockerOn()
    {
        try
        {
            var drive = Path.GetPathRoot(Environment.SystemDirectory)!.TrimEnd('\\');
            using var s = new ManagementObjectSearcher(@"root\cimv2\Security\MicrosoftVolumeEncryption",
                $"SELECT ProtectionStatus FROM Win32_EncryptableVolume WHERE DriveLetter='{drive}'");
            foreach (var o in s.Get()) return System.Convert.ToInt32(o["ProtectionStatus"]) != 0;
            return false;
        }
        catch { return null; }
    }

    private static string Run(string args)
    {
        using var p = Process.Start(new ProcessStartInfo("bcdedit.exe", args)
        { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true })!;
        var text = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        if (p.ExitCode != 0) throw new InvalidOperationException($"bcdedit başarısız ({p.ExitCode})");
        return text;
    }
}
