using System.Management;
using System.Text;

namespace TridentControl.Core.Ai;

/// <summary>
/// AI asistanına gönderilecek özet. Kişisel bilgi YOK: kullanıcı adı, bilgisayar adı, seri numarası,
/// IP, dosya yolları gönderilmez. Kullanıcı göndermeden önce metnin tamamını ekranda görür.
/// </summary>
public static class SystemReport
{
    public static string Build(IEnumerable<string> extraLines)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"İşletim sistemi: {Environment.OSVersion.VersionString}");
        sb.AppendLine($"İşlemci: {Wmi("Win32_Processor", "Name")} ({Environment.ProcessorCount} mantıksal çekirdek)");
        sb.AppendLine($"Ekran kartı: {string.Join(" + ", WmiAll("Win32_VideoController", "Name"))}");
        var ramBytes = WmiAll("Win32_PhysicalMemory", "Capacity").Sum(s => long.TryParse(s, out var b) ? b : 0);
        sb.AppendLine($"RAM: {ramBytes / (1024 * 1024 * 1024)} GB");
        sb.AppendLine($"Model: {Wmi("Win32_ComputerSystem", "Model")}");
        foreach (var line in extraLines) sb.AppendLine(line);
        return sb.ToString();
    }

    private static string Wmi(string cls, string prop) => WmiAll(cls, prop).FirstOrDefault() ?? "?";

    private static IEnumerable<string> WmiAll(string cls, string prop)
    {
        try
        {
            using var s = new ManagementObjectSearcher($"SELECT {prop} FROM {cls}");
            return s.Get().Cast<ManagementObject>().Select(o => o[prop]?.ToString()?.Trim() ?? "").Where(x => x.Length > 0).ToList();
        }
        catch { return []; }
    }
}
