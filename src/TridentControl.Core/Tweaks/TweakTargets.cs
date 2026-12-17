using System.Management;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace TridentControl.Core.Tweaks;

/// <summary>
/// Katalogda sabit yazılamayan kayıt yolları. Ağ kartı ve PCI aygıtlarının yolu her bilgisayarda farklı olduğundan
/// JSON'da yer tutucu durur, burada gerçek yollara açılır.
///   {NIC}            IP adresi olan ağ arayüzleri
///   {PCI:display}    MSI modunu destekleyen PCI aygıtları; sınıf: display, net, usb
/// </summary>
public static partial class TweakTargets
{
    private const string Interfaces = @"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces";
    private const string Pci = @"SYSTEM\CurrentControlSet\Enum\PCI";

    private static readonly Dictionary<string, string> PciClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        ["display"] = "{4d36e968-e325-11ce-bfc1-08002be10318}",
        ["net"] = "{4d36e972-e325-11ce-bfc1-08002be10318}",
        ["usb"] = "{36fc9e60-c465-11cf-8056-444553540000}",
    };

    [GeneratedRegex(@"\{NIC\}|\{PCI:(?<cls>[a-z]+)\}", RegexOptions.IgnoreCase)]
    private static partial Regex Placeholder();

    public static bool IsTemplate(string path) => Placeholder().IsMatch(path);

    public static IReadOnlyList<string> Expand(string path)
    {
        var m = Placeholder().Match(path);
        if (!m.Success) return [path];
        var roots = m.Groups["cls"].Success ? PciDevices(m.Groups["cls"].Value) : NetworkInterfaces();
        return roots.Select(r => path.Replace(m.Value, r)).ToList();
    }

    /// <summary>Yer tutuculu yolun yedekteki karşılıklarını bulur; aygıt sonradan sökülse de geri alma çalışır.</summary>
    internal static bool Matches(string template, string concretePath)
    {
        const string mark = "\u0001";
        var pattern = Regex.Escape(Placeholder().Replace(template, mark)).Replace(mark, ".+");
        return Regex.IsMatch(concretePath, "^" + pattern + "$", RegexOptions.IgnoreCase);
    }

    private static List<string> NetworkInterfaces()
    {
        var list = new List<string>();
        using var root = Registry.LocalMachine.OpenSubKey(Interfaces);
        foreach (var id in root?.GetSubKeyNames() ?? [])
        {
            using var k = root!.OpenSubKey(id);
            var ip = k?.GetValue("DhcpIPAddress") as string ?? (k?.GetValue("IPAddress") as string[])?.FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(ip) && ip != "0.0.0.0") list.Add($@"HKLM\{Interfaces}\{id}");
        }
        return list;
    }

    private static List<string> PciDevices(string cls)
    {
        if (!PciClasses.TryGetValue(cls, out var guid)) throw new InvalidDataException($"Bilinmeyen aygıt sınıfı: {cls}");
        var list = new List<string>();
        using var root = Registry.LocalMachine.OpenSubKey(Pci);
        foreach (var dev in root?.GetSubKeyNames() ?? [])
        {
            using var d = root!.OpenSubKey(dev);
            foreach (var inst in d?.GetSubKeyNames() ?? [])
            {
                using var i = d!.OpenSubKey(inst);
                if (!guid.Equals(i?.GetValue("ClassGUID") as string, StringComparison.OrdinalIgnoreCase)) continue;
                // Bu anahtar yalnızca aygıt MSI'ı destekliyorsa vardır.
                using var msi = i!.OpenSubKey(@"Device Parameters\Interrupt Management\MessageSignaledInterruptProperties");
                if (msi?.GetValue("MSISupported") is not null)
                    list.Add($@"HKLM\{Pci}\{dev}\{inst}\Device Parameters\Interrupt Management");
            }
        }
        return list;
    }

    private static readonly Lazy<bool> Laptop = new(() =>
    {
        try
        {
            using var s = new ManagementObjectSearcher("SELECT DeviceID FROM Win32_Battery");
            return s.Get().Count > 0;
        }
        catch { return false; }
    });

    public static bool IsLaptop => Laptop.Value;
}
