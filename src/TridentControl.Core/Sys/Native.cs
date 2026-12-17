using System.Runtime.InteropServices;

namespace TridentControl.Core.Sys;

internal static class Native
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct MemoryStatus
    {
        public uint Length, Load;
        public ulong TotalPhys, AvailPhys, TotalPage, AvailPage, TotalVirtual, AvailVirtual, AvailExtended;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GlobalMemoryStatusEx(ref MemoryStatus s);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct DevMode
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        public ushort SpecVersion, DriverVersion, Size, DriverExtra;
        public uint Fields;
        public int PositionX, PositionY;
        public uint DisplayOrientation, DisplayFixedOutput;
        public short Color, Duplex, YResolution, TTOption, Collate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string FormName;
        public ushort LogPixels;
        public uint BitsPerPel, PelsWidth, PelsHeight, DisplayFlags, DisplayFrequency;
        public uint IcmMethod, IcmIntent, MediaType, DitherType, Reserved1, Reserved2, PanningWidth, PanningHeight;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "EnumDisplaySettingsW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumDisplaySettings(string? device, int mode, ref DevMode dm);

    [DllImport("winmm.dll")] internal static extern uint timeBeginPeriod(uint ms);
    [DllImport("winmm.dll")] internal static extern uint timeEndPeriod(uint ms);

    /// <summary>Ana ekranın şimdiki ve aynı çözünürlükteki en yüksek yenileme hızı.</summary>
    internal static (int Current, int Max)? RefreshRate()
    {
        var size = (ushort)Marshal.SizeOf<DevMode>();
        var cur = new DevMode { Size = size };
        if (!EnumDisplaySettings(null, -1, ref cur)) return null;
        var max = cur.DisplayFrequency;
        for (var i = 0; ; i++)
        {
            var m = new DevMode { Size = size };
            if (!EnumDisplaySettings(null, i, ref m)) break;
            if (m.PelsWidth == cur.PelsWidth && m.PelsHeight == cur.PelsHeight) max = Math.Max(max, m.DisplayFrequency);
        }
        return ((int)cur.DisplayFrequency, (int)max);
    }
}
