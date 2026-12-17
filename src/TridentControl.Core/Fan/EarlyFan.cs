using TridentControl.Core.Sensors;

namespace TridentControl.Core.Fan;

public enum EarlyFanStep { Auto, Medium, High, Top }

/// <summary>
/// "Erken fan" kararı: bilgisayarın kendi eğrisi geç kaldığında fanı 75 °C'de devreye sokar. Saf mantık, testli.
/// Elle seviye verilince firmware'in eğrisi devre dışı kaldığından 85 °C ve üstünde hep en yüksek seviye istenir.
/// </summary>
public sealed class EarlyFanPolicy
{
    public const double StartC = 75, HighC = 80, TopC = 85, StopC = 65;
    private static readonly TimeSpan Calm = TimeSpan.FromSeconds(30);
    private DateTimeOffset? _coolSince;

    public EarlyFanStep Step { get; private set; } = EarlyFanStep.Auto;

    public EarlyFanStep Decide(double? cpuC, double? gpuC, DateTimeOffset now)
    {
        if (cpuC is null && gpuC is null) { _coolSince = null; return Step = EarlyFanStep.Auto; } // bilmiyorsak karışmayız
        var t = Math.Max(cpuC ?? 0, gpuC ?? 0);
        var want = t >= TopC ? EarlyFanStep.Top : t >= HighC ? EarlyFanStep.High : t >= StartC ? EarlyFanStep.Medium : EarlyFanStep.Auto;
        if (want >= Step) { _coolSince = null; return Step = want; } // yükselme hemen

        // Alçalma: 65 °C altında 30 sn kalınca doğrudan otomatiğe; arada seviye değişip ses dalgalanmasın.
        if (t >= StopC) { _coolSince = null; return Step; }
        _coolSince ??= now;
        if (now - _coolSince < Calm) return Step;
        _coolSince = null;
        return Step = EarlyFanStep.Auto;
    }

    public void Reset() { Step = EarlyFanStep.Auto; _coolSince = null; }

    /// <summary>Basamağın fan tablosundaki karşılığı. Tablo küçükten büyüğe sıralıdır.</summary>
    public static (int Cpu, int Gpu) LevelFor(EarlyFanStep step, HpFanTable table)
    {
        var l = table.Levels.OrderBy(x => x.Cpu + x.Gpu).ToList();
        return step switch
        {
            EarlyFanStep.Medium => l[(int)Math.Round((l.Count - 1) * 0.4)],
            EarlyFanStep.High => l[(int)Math.Round((l.Count - 1) * 0.7)],
            _ => l[^1],
        };
    }
}

/// <summary>Erken fan döngüsü. Durunca ya da hata olunca fanlar otomatiğe döner; uygulama çökerse firmware 120 sn'de geri alır.</summary>
public sealed class EarlyFanService(IFanBackend fan, TemperatureMonitor temps) : IAsyncDisposable
{
    private readonly EarlyFanPolicy _policy = new();
    private CancellationTokenSource? _cts;
    private Task _loop = Task.CompletedTask;

    public event Action<string>? Changed;
    public bool Running => _cts is not null;

    public void Start()
    {
        if (Running || !fan.SupportsBoost) return;
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        _loop = Task.Run(() => LoopAsync(ct));
    }

    public async Task StopAsync()
    {
        _cts?.Cancel();
        await _loop.ConfigureAwait(false);
        _cts = null;
    }

    private async Task LoopAsync(CancellationToken ct)
    {
        var applied = EarlyFanStep.Auto;
        var sent = DateTimeOffset.MinValue;
        HpFanTable? table = null;
        try
        {
            table = fan.ReadFanTable() ?? throw new InvalidOperationException("Fan tablosu okunamadı");
            Changed?.Invoke("Açık. 75°'de fanlar hızlanmaya başlar.");
            while (true)
            {
                var r = temps.Read();
                var step = _policy.Decide(r.CpuC, r.GpuC, r.At);
                if (step != applied || (step != EarlyFanStep.Auto && r.At - sent > TimeSpan.FromSeconds(60)))
                {
                    if (step == EarlyFanStep.Auto) fan.SetAuto();
                    else { var (c, g) = EarlyFanPolicy.LevelFor(step, table); fan.SetLevel(c, g); }
                    if (step != applied)
                        Changed?.Invoke(step == EarlyFanStep.Auto ? "Açık. Bilgisayar serin, fanlar otomatikte." : $"Bilgisayar {r.Hottest:0}°, fanlar erken devrede.");
                    applied = step;
                    sent = r.At;
                }
                await Task.Delay(2000, ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Changed?.Invoke($"Erken fan durdu: {ex.Message}"); }
        finally
        {
            _policy.Reset();
            if (applied != EarlyFanStep.Auto) try { fan.SetAuto(); } catch { /* firmware 120 sn'de kendi döner */ }
        }
    }

    public async ValueTask DisposeAsync() => await StopAsync();
}
