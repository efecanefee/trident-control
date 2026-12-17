using System.Management;
using System.Runtime.InteropServices;

namespace TridentControl.Core.Sensors;

public enum HeatAlert { None, FansStopped, HotWhileIdle }

/// <summary>
/// Soğutma arızasını fark etmeye çalışır: sıcakken 0 rpm okunan fan ya da boşta yüksek ısı.
/// Tek okumaya güvenmez; durum 30 saniye boyunca aralıksız sürmelidir. Saf mantık, testli.
/// </summary>
public sealed class HeatWatch
{
    public const double HotC = 80, IdleHotC = 85, IdleLoad = 25;
    private static readonly TimeSpan Hold = TimeSpan.FromSeconds(30);
    private DateTimeOffset? _stoppedSince, _idleSince;

    /// <param name="rpm">Boşsa fan hızı okunamıyor demektir; duran fan sayılmaz.</param>
    public HeatAlert Add(double? cpuC, double? gpuC, double? cpuLoad, IReadOnlyList<int> rpm, DateTimeOffset now)
    {
        var hottest = Math.Max(cpuC ?? 0, gpuC ?? 0);
        _stoppedSince = hottest >= HotC && rpm.Count > 0 && rpm.All(r => r == 0) ? _stoppedSince ?? now : null;
        _idleSince = hottest >= IdleHotC && cpuLoad < IdleLoad ? _idleSince ?? now : null;
        if (now - _stoppedSince >= Hold) return HeatAlert.FansStopped;
        return now - _idleSince >= Hold ? HeatAlert.HotWhileIdle : HeatAlert.None;
    }
}

/// <summary>İşlemcinin toplam yükü (iki okuma arası) ve anlık hızı.</summary>
public sealed class CpuMeter
{
    private long _idle, _total;

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemTimes(out long idle, out long kernel, out long user);

    /// <returns>Yüzde; ilk okumada null.</returns>
    public double? ReadLoad()
    {
        if (!GetSystemTimes(out var idle, out var kernel, out var user)) return null;
        var total = kernel + user; // kernel süresi boştaki süreyi de içerir
        var (di, dt) = (idle - _idle, total - _total);
        var first = _total == 0;
        (_idle, _total) = (idle, total);
        return first || dt <= 0 ? null : Math.Clamp(100d * (dt - di) / dt, 0, 100);
    }

    public static int? ReadMhz()
    {
        try
        {
            using var a = new ManagementObjectSearcher("SELECT MaxClockSpeed FROM Win32_Processor");
            using var b = new ManagementObjectSearcher("SELECT PercentProcessorPerformance FROM Win32_PerfFormattedData_Counters_ProcessorInformation WHERE Name='_Total'");
            var max = a.Get().Cast<ManagementObject>().Select(o => Convert.ToDouble(o["MaxClockSpeed"])).FirstOrDefault();
            var pct = b.Get().Cast<ManagementObject>().Select(o => Convert.ToDouble(o["PercentProcessorPerformance"])).FirstOrDefault();
            return max > 0 && pct > 0 ? (int)(max * pct / 100) : null;
        }
        catch { return null; }
    }
}
