using TridentControl.Core.Power;

namespace TridentControl.Core.Fan;

/// <summary>
/// HP BIOS arayüzü olmayan cihazlar için yedek yol: fanlara dokunmaz, ısıyı azaltır.
/// Prizdeyken işlemci "boost" modunu kapatır; ısı düşünce fanlar da kendiliğinden yavaşlar.
/// Bu ayar yedeklenir ve SetAuto ile eski haline döner.
/// </summary>
public sealed class PowerOnlyFanBackend(PowerPlanService power) : IFanBackend
{
    private int? _original;

    public string Description => "Güç planı";
    public bool SupportsManualLevels => false;

    public void SetQuiet(int cpuHundredsRpm, int gpuHundredsRpm)
    {
        _original ??= power.GetAcValue(PowerPlanService.SubProcessor, PowerPlanService.BoostMode);
        power.SetAcValue(PowerPlanService.SubProcessor, PowerPlanService.BoostMode, 0);
    }

    public void SetAuto()
    {
        if (_original is { } v) power.SetAcValue(PowerPlanService.SubProcessor, PowerPlanService.BoostMode, v);
        _original = null;
    }

    public void KeepAlive() { }
}

public static class FanBackendFactory
{
    /// <summary>HP WMI varsa ve termal aile tanınıyorsa HP denetleyicisi, yoksa güç planı yedeği.</summary>
    public static IFanBackend Create(PowerPlanService power)
    {
        if (!OperatingSystem.IsWindows() || !HpWmiBios.IsAvailable()) return new PowerOnlyFanBackend(power);
        try
        {
            var bios = new HpWmiBios();
            var probe = new HpFanController(bios, HpThermalFamily.Unknown);
            // Önce anakart koduna bakılır. Listede yoksa model adı + termal politika sürümüyle tahmin edilir;
            // böyle bir cihazda önce tools/hp-wmi-probe ile doğrula.
            if (HpBoards.Lookup(ReadWmi("Win32_BaseBoard", "Product")) is { } known) return new HpFanController(bios, known);
            var model = ReadWmi("Win32_ComputerSystem", "Model");
            var version = probe.ReadThermalPolicyVersion();
            var family = model.Contains("victus", StringComparison.OrdinalIgnoreCase)
                ? HpThermalFamily.Victus
                : model.Contains("omen", StringComparison.OrdinalIgnoreCase)
                    ? (version == 0 ? HpThermalFamily.OmenV0 : HpThermalFamily.OmenV1)
                    : HpThermalFamily.Unknown;
            if (family == HpThermalFamily.Unknown) return new PowerOnlyFanBackend(power);
            return new HpFanController(bios, family);
        }
        catch
        {
            return new PowerOnlyFanBackend(power);
        }
    }

    private static string ReadWmi(string cls, string prop)
    {
        using var s = new System.Management.ManagementObjectSearcher($"SELECT {prop} FROM {cls}");
        foreach (var o in s.Get()) return o[prop]?.ToString() ?? "";
        return "";
    }
}
