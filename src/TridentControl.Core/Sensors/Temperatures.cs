using System.Diagnostics;
using System.Globalization;
using System.Management;

namespace TridentControl.Core.Sensors;

public readonly record struct TemperatureReading(double? CpuC, double? GpuC, DateTimeOffset At)
{
    public double? Hottest => (CpuC, GpuC) switch
    {
        (null, null) => null,
        (null, var g) => g,
        (var c, null) => c,
        var (c, g) => Math.Max(c!.Value, g!.Value),
    };
}

public interface ITemperatureSource
{
    string Name { get; }
    /// <summary>Okuyamazsa null döner, ASLA uydurma değer vermez.</summary>
    double? Read();
}

/// <summary>
/// Windows'un ACPI termal bölgesi. Sürücü kurmadan okunur; çoğu dizüstünde işlemci sıcaklığını yakından izler.
/// Bazı cihazlarda sabit/sahte değer verir: Sensors ekranında doğrulama için ham değer gösterilir.
/// </summary>
public sealed class AcpiThermalZoneSource : ITemperatureSource
{
    public string Name => "ACPI termal bölge";

    public double? Read()
    {
        try
        {
            using var s = new ManagementObjectSearcher(@"root\cimv2",
                "SELECT Name, HighPrecisionTemperature FROM Win32_PerfFormattedData_Counters_ThermalZoneInformation");
            double? best = null;
            foreach (ManagementObject o in s.Get())
            {
                var tenthsKelvin = System.Convert.ToDouble(o["HighPrecisionTemperature"], CultureInfo.InvariantCulture);
                var c = tenthsKelvin / 10.0 - 273.15;
                if (c is > 5 and < 125) best = best is null ? c : Math.Max(best.Value, c);
            }
            return best;
        }
        catch { return null; }
    }
}

/// <summary>NVIDIA kartlarda nvidia-smi (sürücüyle gelir). AMD/Intel GPU için ileride ADLX / D3DKMT eklenebilir.</summary>
public sealed class NvidiaSmiSource : ITemperatureSource
{
    public string Name => "NVIDIA (nvidia-smi)";

    public double? Read()
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo("nvidia-smi", "--query-gpu=temperature.gpu --format=csv,noheader,nounits")
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
            });
            if (p is null) return null;
            var line = p.StandardOutput.ReadLine();
            p.WaitForExit(2000);
            return double.TryParse(line, NumberStyles.Float, CultureInfo.InvariantCulture, out var t) ? t : null;
        }
        catch { return null; }
    }
}

public sealed class TemperatureMonitor(ITemperatureSource cpu, ITemperatureSource gpu)
{
    public TemperatureReading Read() => new(cpu.Read(), gpu.Read(), DateTimeOffset.Now);
}
