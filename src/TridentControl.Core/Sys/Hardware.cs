using System.Management;
using System.Runtime.InteropServices;

namespace TridentControl.Core.Sys;

/// <summary>Ekran kartı bağlantısı ve güç durumu. Markaya özel komut kullanmaz.</summary>
public static class Hardware
{
    /// <summary>
    /// Dizüstünde dahili ekran kartı varken görüntüyü yalnızca harici kart mı veriyor? (OMEN Hub'daki "Discrete" mod)
    /// null: tek kart var ya da okunamadı.
    /// </summary>
    public static bool? DiscreteOnly()
    {
        try
        {
            using var s = new ManagementObjectSearcher("SELECT Name, CurrentHorizontalResolution FROM Win32_VideoController");
            return DiscreteOnly(s.Get().Cast<ManagementObject>().Select(o => (o["Name"]?.ToString() ?? "", o["CurrentHorizontalResolution"] is not null)).ToList());
        }
        catch { return null; }
    }

    internal static bool? DiscreteOnly(IReadOnlyList<(string Name, bool Active)> cards)
    {
        bool IsNvidia(string n) => n.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase);
        var inner = cards.Where(c => !IsNvidia(c.Name) && (c.Name.Contains("AMD", StringComparison.OrdinalIgnoreCase) || c.Name.Contains("Intel", StringComparison.OrdinalIgnoreCase))).ToList();
        var outer = cards.Where(c => IsNvidia(c.Name)).ToList();
        if (inner.Count == 0 || outer.Count == 0) return null;
        return outer.Any(c => c.Active) && !inner.Any(c => c.Active);
    }

    private static string? _nvidiaId;

    /// <summary>
    /// NVIDIA kart uykuda mı (D3)? Kartı uyandırmadan sorar. nvidia-smi ise uyandırır; Hybrid modda
    /// sürekli sormak pili ve ısıyı boşa harcar, bu yüzden önce buraya bakılır.
    /// </summary>
    public static bool NvidiaAsleep()
    {
        try
        {
            if (_nvidiaId is null)
            {
                using var s = new ManagementObjectSearcher("SELECT Name, PNPDeviceID FROM Win32_VideoController");
                _nvidiaId = s.Get().Cast<ManagementObject>().Where(o => (o["Name"]?.ToString() ?? "").Contains("NVIDIA", StringComparison.OrdinalIgnoreCase))
                    .Select(o => o["PNPDeviceID"]?.ToString()).FirstOrDefault() ?? "";
            }
            if (_nvidiaId.Length == 0 || CM_Locate_DevNode(out var node, _nvidiaId, 0) != 0) return false;
            var key = new PropertyKey { Id = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), Pid = 32 }; // DEVPKEY_Device_PowerData
            var buf = new byte[128];
            var size = (uint)buf.Length;
            return CM_Get_DevNode_Property(node, ref key, out _, buf, ref size, 0) == 0 && size >= 8 && BitConverter.ToInt32(buf, 4) == 4; // PowerDeviceD3
        }
        catch { return false; }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropertyKey { public Guid Id; public uint Pid; }

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, EntryPoint = "CM_Locate_DevNodeW")]
    private static extern int CM_Locate_DevNode(out uint node, string id, uint flags);

    [DllImport("cfgmgr32.dll", EntryPoint = "CM_Get_DevNode_PropertyW")]
    private static extern int CM_Get_DevNode_Property(uint node, ref PropertyKey key, out uint type, byte[] buffer, ref uint size, uint flags);
}

/// <summary>Pili %80'de bırakma hatırlatması: her takışta bir kez söyler, %75'in altına inince yeniden kurulur.</summary>
public sealed class BatteryReminder
{
    public const int Limit = 80;
    private bool _told;

    public bool ShouldRemind(int? percent, bool plugged)
    {
        if (percent is not { } p) return false;
        if (!plugged || p < Limit - 5) { _told = false; return false; }
        if (p < Limit || _told) return false;
        return _told = true;
    }
}
