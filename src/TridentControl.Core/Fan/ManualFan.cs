using TridentControl.Core.Sensors;

namespace TridentControl.Core.Fan;

/// <summary>
/// Elle fan seviyesi: BIOS fan tablosundaki bir basamak sabitlenir. Elle seviyede firmware'in kendi eğrisi devre dışı
/// kaldığı için 85 °C'de ya da ısı okunamazsa seviye bırakılır ve fanlar otomatiğe döner.
/// </summary>
public sealed class ManualFanService(IFanBackend fan, TemperatureMonitor temps) : IAsyncDisposable
{
    public const double ReleaseC = 85;
    private CancellationTokenSource? _cts;
    private Task _loop = Task.CompletedTask;
    private volatile int _level = -1;

    /// <summary>Seviye bırakıldığında nedeni.</summary>
    public event Action<string>? Released;
    public bool Running => _cts is not null;

    /// <summary>Tablodaki seviyeler, küçükten büyüğe. Okunamazsa boş.</summary>
    public IReadOnlyList<(int Cpu, int Gpu)> Levels { get; private set; } = [];

    public IReadOnlyList<(int Cpu, int Gpu)> LoadLevels()
    {
        try { Levels = fan.ReadFanTable()?.Levels.OrderBy(l => l.Cpu + l.Gpu).ToList() ?? []; }
        catch { Levels = []; }
        return Levels;
    }

    public static bool MustRelease(double? cpuC, double? gpuC) =>
        (cpuC is null && gpuC is null) || cpuC >= ReleaseC || gpuC >= ReleaseC;

    /// <summary>Çalışıyorsa yalnızca seviyeyi değiştirir.</summary>
    public void Start(int level)
    {
        if (Levels.Count == 0 || level < 0 || level >= Levels.Count) throw new ArgumentOutOfRangeException(nameof(level));
        _level = level;
        if (Running) return;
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
        var sent = -1;
        var sentAt = DateTimeOffset.MinValue;
        string? why = null;
        try
        {
            while (true)
            {
                var r = temps.Read();
                if (MustRelease(r.CpuC, r.GpuC))
                {
                    why = r.CpuC is null && r.GpuC is null ? "Sıcaklık okunamadı, fanlar otomatiğe döndü." : $"Bilgisayar {r.Hottest:0}° oldu, fanlar otomatiğe döndü.";
                    return;
                }
                // Firmware kullanıcı ayarını 120 sn'de unutur: seviye değişince ya da dakikada bir yeniden gönderilir.
                if (sent != _level || r.At - sentAt > TimeSpan.FromSeconds(60))
                {
                    var (c, g) = Levels[_level];
                    fan.SetLevel(c, g);
                    (sent, sentAt) = (_level, r.At);
                }
                await Task.Delay(2000, ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { why = $"Elle fan durdu: {ex.Message}"; }
        finally
        {
            try { fan.SetAuto(); } catch { /* firmware 120 sn'de kendi döner */ }
            if (why is not null) { _cts = null; Released?.Invoke(why); }
        }
    }

    public async ValueTask DisposeAsync() => await StopAsync();
}
