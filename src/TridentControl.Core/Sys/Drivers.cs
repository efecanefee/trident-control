using System.Management;

namespace TridentControl.Core.Sys;

/// <summary>Eksik ya da sorunlu sürücüleri bulur ve doğru resmî sayfaya yönlendirir. Sürücü indirmez.</summary>
public static class Drivers
{
    public sealed record Device(string Name, int Code)
    {
        public string Problem => Code switch
        {
            1 => "Ayarı eksik",
            10 => "Başlatılamadı",
            22 => "Devre dışı bırakılmış",
            28 => "Sürücüsü yüklü değil",
            31 or 39 => "Sürücüsü yüklenemedi",
            43 => "Aygıt hata bildirdi",
            _ => $"Windows hata kodu {Code}",
        };
    }

    public sealed record Page(string Title, string Description, string Url);

    public static IReadOnlyList<Device> ProblemDevices()
    {
        using var s = new ManagementObjectSearcher("SELECT Name, DeviceID, ConfigManagerErrorCode FROM Win32_PnPEntity WHERE ConfigManagerErrorCode <> 0");
        return s.Get().Cast<ManagementObject>()
            .Select(o => new Device(o["Name"]?.ToString() ?? o["DeviceID"]?.ToString() ?? "Bilinmeyen aygıt", Convert.ToInt32(o["ConfigManagerErrorCode"])))
            .Where(d => d.Code != 45) // 45: şu an takılı değil, sorun değil
            .ToList();
    }

    private static bool Has(string s, string part) => s.Contains(part, StringComparison.OrdinalIgnoreCase);

    public static string GpuDriverPage(string gpu) =>
        Has(gpu, "NVIDIA") ? "https://www.nvidia.com/tr-tr/drivers/"
        : Has(gpu, "AMD") || Has(gpu, "Radeon") ? "https://www.amd.com/en/support/download/drivers.html"
        : "https://www.intel.com/content/www/us/en/download-center/home.html";

    public static IReadOnlyList<Page> Pages()
    {
        var list = Values("Win32_VideoController", "Name").Select(g => new Page(g, "Ekran kartı sürücüsü", GpuDriverPage(g))).ToList();
        var cpu = Values("Win32_Processor", "Name").FirstOrDefault() ?? "";
        if (Has(cpu, "AMD")) list.Add(new(cpu, "Yonga seti sürücüsü", "https://www.amd.com/en/support/download/drivers.html"));
        else if (Has(cpu, "Intel")) list.Add(new(cpu, "Intel Driver & Support Assistant", "https://www.intel.com/content/www/us/en/support/intel-driver-support-assistant.html"));
        var maker = Values("Win32_ComputerSystem", "Manufacturer").FirstOrDefault() ?? "";
        if (Has(maker, "HP") || Has(maker, "Hewlett"))
            list.Add(new(Values("Win32_ComputerSystem", "Model").FirstOrDefault() ?? "HP", "HP sürücü ve BIOS sayfası", "https://support.hp.com/tr-tr/drivers"));
        list.Add(new("Windows Update", "İsteğe bağlı sürücü güncellemeleri", "ms-settings:windowsupdate-optionalupdates"));
        return list;
    }

    private static List<string> Values(string cls, string prop)
    {
        try
        {
            using var s = new ManagementObjectSearcher($"SELECT {prop} FROM {cls}");
            return s.Get().Cast<ManagementObject>().Select(o => o[prop]?.ToString()?.Trim() ?? "").Where(x => x.Length > 0).ToList();
        }
        catch { return []; }
    }
}
