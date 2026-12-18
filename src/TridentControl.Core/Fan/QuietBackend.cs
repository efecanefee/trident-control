using TridentControl.Core.Power;

namespace TridentControl.Core.Fan;

/// <summary>
/// Sessiz mod: işlemciyi pildeki gibi sınırlar ve fan denetimi olan HP'lerde fanlardan BIOS'un izin verdiği en düşük hızı ister.
/// BIOS'a 0 göndermek "otomatik" demek olduğu için 1 (100 rpm) istenir; BIOS bunu durdurma ya da kendi en düşük
/// hızı olarak uygular. Isı sınırına gelince QuietModePolicy her şeyi otomatiğe bırakır.
/// </summary>
/// <param name="stop">true: fanlar durmaya zorlanır (ara ara kısa bir kalkma sesi olabilir); false: tablodaki en düşük dönen hız.</param>
/// <param name="rememberMode">Sessizden önceki güç modunu kalıcı olarak saklar (çökme sonrası kurtarma için); null siler.</param>
public sealed class QuietBackend(PowerOnlyFanBackend power, IFanBackend fan, Func<bool> stop, Action<Guid?>? rememberMode = null) : IFanBackend
{
    public const int LowestRequest = 1;
    private Guid? _modeBefore;

    public string Description => fan.SupportsManualLevels ? "İşlemci sınırı ve en düşük fan" : "İşlemci sınırı";
    public bool SupportsManualLevels => fan.SupportsManualLevels;

    public void SetQuiet(int cpuHundredsRpm, int gpuHundredsRpm)
    {
        power.SetQuiet(0, 0);
        // Her markada: Windows güç modunu en verimliye al. Pek çok üretici fan profilini buna bağlar.
        if (_modeBefore is null && PowerMode.Get() is { } before && before != PowerMode.Efficiency && PowerMode.TrySet(PowerMode.Efficiency))
        { _modeBefore = before; rememberMode?.Invoke(before); }
        if (!fan.SupportsManualLevels) return;
        if (!stop() && fan.ReadFanTable()?.Lowest is { } low) fan.SetLevel(low.Cpu, low.Gpu);
        else fan.SetLevel(LowestRequest, LowestRequest);
    }

    /// <summary>Biri başarısız olsa da öteki geri döner.</summary>
    public void SetAuto()
    {
        Exception? error = null;
        if (fan.SupportsManualLevels) { try { fan.SetAuto(); } catch (Exception ex) { error = ex; } }
        try { power.SetAuto(); } catch (Exception ex) { error ??= ex; }
        if (_modeBefore is { } m) { PowerMode.TrySet(m); _modeBefore = null; rememberMode?.Invoke(null); }
        if (error is not null) throw error;
    }

    public void KeepAlive() { if (fan.SupportsManualLevels) fan.KeepAlive(); }

    public IReadOnlyList<int> ReadFanRpm() => fan.ReadFanRpm();
}
