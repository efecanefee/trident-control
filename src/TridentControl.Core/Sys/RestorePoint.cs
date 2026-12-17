using System.Management;

namespace TridentControl.Core.Sys;

/// <summary>Windows sistem geri yükleme noktası. Uygulamanın kendi yedeğine ek bir güvence.</summary>
public static class RestorePoint
{
    public static (bool Ok, string Message) Create(string description)
    {
        try
        {
            using var cls = new ManagementClass(@"root\default", "SystemRestore", null);
            using var p = cls.GetMethodParameters("CreateRestorePoint");
            p["Description"] = description;
            p["RestorePointType"] = 12; // MODIFY_SETTINGS
            p["EventType"] = 100;       // BEGIN_SYSTEM_CHANGE
            using var r = cls.InvokeMethod("CreateRestorePoint", p, null);
            return Convert.ToInt32(r["ReturnValue"]) switch
            {
                // Windows 24 saatte bir noktadan fazlasını sessizce atlar ve yine 0 döner.
                0 => (true, "Geri yükleme noktası istendi (Windows günde en çok bir tane oluşturur)."),
                1058 => (false, "Sistem Koruması kapalı, geri yükleme noktası oluşturulamadı."),
                var code => (false, $"Geri yükleme noktası oluşturulamadı ({code})."),
            };
        }
        catch (Exception ex) { return (false, $"Geri yükleme noktası oluşturulamadı: {ex.Message}"); }
    }
}
