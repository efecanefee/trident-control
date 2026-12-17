using System.Diagnostics;
using System.Globalization;

namespace TridentControl.Core.Sensors;

/// <summary>NVIDIA kartın anlık durumu. Sürücünün vermediği alan null kalır (dizüstünde fan hızı çoğunlukla yoktur).</summary>
public sealed record GpuSample(string Name, double? TempC, double? UsagePercent, double? ClockMhz,
    double? MemoryUsedMb, double? MemoryTotalMb, double? PowerW, double? FanPercent)
{
    private const string Query = "name,temperature.gpu,utilization.gpu,clocks.gr,memory.used,memory.total,power.draw,fan.speed";

    public static GpuSample? Read()
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo("nvidia-smi", $"--query-gpu={Query} --format=csv,noheader,nounits")
            { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true });
            if (p is null) return null;
            var line = p.StandardOutput.ReadLine();
            p.WaitForExit(2000);
            return Parse(line);
        }
        catch { return null; }
    }

    internal static GpuSample? Parse(string? line)
    {
        var c = line?.Split(',');
        if (c is not { Length: >= 8 }) return null;
        double? N(int i) => double.TryParse(c[i].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;
        return new(c[0].Trim(), N(1), N(2), N(3), N(4), N(5), N(6), N(7));
    }
}
