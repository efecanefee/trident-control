namespace TridentControl.Core.Fan;

/// <summary>
/// "Sessiz mod" karar mantığı. Saf (yan etkisiz) bir sınıf: sıcaklığı alır, ne yapılacağını söyler.
/// Böylece donanım olmadan birim testiyle doğrulanabilir.
///
/// Kurallar:
///  1. Sıcaklık okunamıyorsa → fanlar OTOMATİK (bilmediğimiz şeyi susturmayız).
///  2. CPU veya GPU sınırı aşarsa → hemen OTOMATİK (koruma).
///  3. Korumadan çıkmak için her ikisi de (sınır - histerezis) altına inmeli ve bu en az CoolDown süresi sürmeli.
///     Böylece fan 1 saniyede bir aç-kapa yapmaz.
/// </summary>
public sealed class QuietModePolicy(QuietModeOptions options)
{
    private DateTimeOffset? _coolSince;
    public QuietState State { get; private set; } = QuietState.Off;

    public QuietDecision Decide(double? cpuC, double? gpuC, DateTimeOffset now)
    {
        if (State == QuietState.Off) return new(FanCommand.None, "Sessiz mod kapalı");

        if (cpuC is null && gpuC is null && !options.NeedTemperature)
            return new(FanCommand.None, "Sessiz (ısı okunamıyor, yalnızca işlemci sınırlı)");
        if (cpuC is null && gpuC is null)
            return Go(QuietState.Protecting, FanCommand.Auto, "Sıcaklık okunamadı, fanlar otomatiğe bırakıldı");

        var hot = (cpuC >= options.CpuLimitC) || (gpuC >= options.GpuLimitC);
        if (hot)
        {
            _coolSince = null;
            return Go(QuietState.Protecting, FanCommand.Auto,
                $"Isınma: CPU {Fmt(cpuC)}, GPU {Fmt(gpuC)}. Fanlar devrede");
        }

        if (State == QuietState.Protecting)
        {
            var cool = (cpuC is null || cpuC < options.CpuLimitC - options.HysteresisC)
                    && (gpuC is null || gpuC < options.GpuLimitC - options.HysteresisC);
            if (!cool) { _coolSince = null; return new(FanCommand.None, "Soğuması bekleniyor"); }
            _coolSince ??= now;
            if (now - _coolSince < options.CoolDown) return new(FanCommand.None, "Soğudu, kısa bir süre daha bekleniyor");
            _coolSince = null;
            return Go(QuietState.Quiet, FanCommand.Quiet, "Soğudu, sessiz moda dönüldü");
        }

        return new(FanCommand.None, "Sessiz");
    }

    /// <summary>Sessiz mod açılmadan önceki güvenlik kontrolü. null: açılabilir; değilse nedeni.</summary>
    public string? WhyNotStart(double? cpuC, double? gpuC, IReadOnlyList<int> rpm)
    {
        if (cpuC is null && gpuC is null && options.NeedTemperature) return "Sıcaklık okunamadığı için sessiz mod açılmadı.";
        if (cpuC >= options.CpuLimitC || gpuC >= options.GpuLimitC)
            return $"Bilgisayar şu an sınırda (işlemci {Fmt(cpuC)}, ekran kartı {Fmt(gpuC)}). Sessiz mod açılmadı; işlemci {options.CpuLimitC:0}°, ekran kartı {options.GpuLimitC:0}° altına inince açılabilir.";
        return null;
    }

    public QuietDecision Enable() => Go(QuietState.Quiet, FanCommand.Quiet, "Sessiz mod açıldı");

    public QuietDecision Disable() => Go(QuietState.Off, FanCommand.Auto, "Sessiz mod kapatıldı");

    private QuietDecision Go(QuietState s, FanCommand c, string why)
    {
        var changed = s != State;
        State = s;
        return new(changed || c == FanCommand.Quiet ? c : FanCommand.None, why);
    }

    private static string Fmt(double? t) => t is null ? "?" : $"{t:0}°C";
}

public sealed record QuietModeOptions
{
    public double CpuLimitC { get; init; } = 90;
    public double GpuLimitC { get; init; } = 80;
    public double HysteresisC { get; init; } = 10;
    public TimeSpan CoolDown { get; init; } = TimeSpan.FromSeconds(30);
    /// <summary>Fanlara komut veriliyorsa ısı okunmadan sessiz mod açılmaz. Yalnızca işlemci sınırlanıyorsa
    /// (fan denetimi olmayan bilgisayarlar) ısı gerekmez: sınır bilgisayarı yalnızca serinletir.</summary>
    public bool NeedTemperature { get; init; } = true;
    /// <summary>Victus S'de manuel seviye (yüz RPM). 0 = BIOS fan tablosundaki en düşük seviye.</summary>
    public int CpuFanHundreds { get; init; } = 0;
    public int GpuFanHundreds { get; init; } = 0;
}

public enum QuietState { Off, Quiet, Protecting }
public enum FanCommand { None, Quiet, Auto }
public readonly record struct QuietDecision(FanCommand Command, string Reason);
