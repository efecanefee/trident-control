using TridentControl.Core.Power;

namespace TridentControl.Core.Fan;

/// <summary>
/// Sessiz modun kullandığı yol: prizdeyken işlemciyi pildeki gibi sınırlar (turbo kapalı, en çok %80 hız),
/// fanlara hiç komut vermez. Isı düşünce bilgisayarın kendisi fanları yavaşlatır ya da durdurur; fiş çekilince
/// olan da budur. Elle verilen en düşük fan seviyesi ise fanı hiç durdurmaz, bu yüzden kullanılmaz.
/// Değerler yedeklenir ve SetAuto ile eski haline döner.
/// </summary>
public sealed class PowerOnlyFanBackend(PowerPlanService power) : IFanBackend
{
    public const int MaxStatePercent = 80;
    private int? _boost, _max;

    public string Description => "Güç planı";
    public bool SupportsManualLevels => false;

    public void SetQuiet(int cpuHundredsRpm, int gpuHundredsRpm)
    {
        // Yedekteki ilk değer önceliklidir: başka bir kopya sınırı zaten uyguladıysa onu "eski değer" sanmayalım.
        _boost ??= power.OriginalAc(PowerPlanService.SubProcessor, PowerPlanService.BoostMode) ?? power.GetAcValue(PowerPlanService.SubProcessor, PowerPlanService.BoostMode);
        _max ??= power.OriginalAc(PowerPlanService.SubProcessor, PowerPlanService.MaxState) ?? power.GetAcValue(PowerPlanService.SubProcessor, PowerPlanService.MaxState);
        power.SetAcValue(PowerPlanService.SubProcessor, PowerPlanService.BoostMode, 0);
        if (_max is null || _max > MaxStatePercent) power.SetAcValue(PowerPlanService.SubProcessor, PowerPlanService.MaxState, MaxStatePercent);
    }

    public void SetAuto()
    {
        // Biri başarısız olsa da öteki geri dönsün.
        Exception? error = null;
        try { if (_boost is { } b) power.SetAcValue(PowerPlanService.SubProcessor, PowerPlanService.BoostMode, b); } catch (Exception ex) { error = ex; }
        try { if (_max is { } m) power.SetAcValue(PowerPlanService.SubProcessor, PowerPlanService.MaxState, m); } catch (Exception ex) { error ??= ex; }
        _boost = _max = null;
        if (error is not null) throw error;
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
