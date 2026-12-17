using System.Runtime.InteropServices;
using System.Text;

namespace TridentControl.Core.Sys;

/// <summary>
/// Bir sürecin dosya yolunu en düşük yetkiyle (yalnızca "sınırlı bilgi") öğrenir. Sürecin belleğini açmadığı için
/// hile koruma yazılımlarını rahatsız etmez; Process.MainModule bellek okuma izni istediğinden kullanılmaz.
/// </summary>
internal static class ProcessPath
{
    private const uint QueryLimitedInformation = 0x1000;

    public static string? Of(int pid)
    {
        var h = OpenProcess(QueryLimitedInformation, false, pid);
        if (h == 0) return null;
        try
        {
            var sb = new StringBuilder(1024);
            var size = sb.Capacity;
            return QueryFullProcessImageName(h, 0, sb, ref size) ? sb.ToString(0, size) : null;
        }
        finally { CloseHandle(h); }
    }

    [DllImport("kernel32.dll")] private static extern nint OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(nint h);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "QueryFullProcessImageNameW")]
    private static extern bool QueryFullProcessImageName(nint h, uint flags, StringBuilder name, ref int size);
}
