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

    private static readonly TimeSpan IdleInterval = TimeSpan.FromSeconds(20);
    private (DateTime At, GpuSample? Sample, bool Idle) _last;

    /// <summary>Son ölçümün tamamı (kullanım, saat hızı, güç). Kart uykudaysa ya da yoksa null.</summary>
    public GpuSample? Last => _last.Sample;
    public bool Asleep { get; private set; }

    /// <summary>
    /// Kart uykudaysa null döner ve uyandırmaz. Boştaysa 20 saniyede bir sorulur; sık soru kartın uyumasını engeller.
    /// </summary>
    public double? Read()
    {
        Asleep = Sys.Hardware.NvidiaAsleep();
        if (Asleep) { _last = default; return null; }
        if (_last.Idle && DateTime.UtcNow - _last.At < IdleInterval) return _last.Sample?.TempC;
        var s = GpuSample.Read();
        _last = (DateTime.UtcNow, s, s is { TempC: < 70, UsagePercent: 0 }); // sıcakken ya da yükteyken her seferinde sor
        return s?.TempC;
    }
}

public sealed class TemperatureMonitor(ITemperatureSource cpu, ITemperatureSource gpu)
{
    private readonly object _gate = new();
    private TemperatureReading _last;

    /// <summary>Arayüz, sessiz mod ve erken fan aynı anda sorabilir; 1,5 saniyeden yeni ölçüm paylaşılır.</summary>
    public TemperatureReading Read()
    {
        lock (_gate)
        {
            if (DateTimeOffset.Now - _last.At < TimeSpan.FromSeconds(1.5)) return _last;
            return _last = new(cpu.Read(), gpu.Read(), DateTimeOffset.Now);
        }
    }
}
