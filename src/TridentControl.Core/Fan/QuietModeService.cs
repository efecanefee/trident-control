using TridentControl.Core.Sensors;

namespace TridentControl.Core.Fan;

/// <summary>
/// Tek tuşla sessiz mod. 2 sn'de bir sıcaklığa bakar, QuietModePolicy'ye sorar, kararı donanıma uygular.
/// Uygulama kapanırsa fanlar otomatiğe döner; uygulama çökerse HP firmware'i en geç 120 sn sonra kendi döner.
/// </summary>
public sealed class QuietModeService : IAsyncDisposable
{
    private readonly IFanBackend _fan;
    private readonly TemperatureMonitor _temps;
    private readonly QuietModePolicy _policy;
    private readonly TimeSpan _keepAlive = TimeSpan.FromSeconds(90);
    private CancellationTokenSource? _cts;
    private Task? _loop;
    private DateTimeOffset _lastKeepAlive;

    public event Action<QuietState, TemperatureReading, string>? Changed;

    public QuietModeService(IFanBackend fan, TemperatureMonitor temps, QuietModeOptions options)
    {
        _fan = fan;
        _temps = temps;
        Options = options;
        _policy = new QuietModePolicy(options);
    }

    public QuietModeOptions Options { get; }
    public QuietState State => _policy.State;

    public void Toggle()
    {
        if (_policy.State == QuietState.Off) Start(); else _ = StopAsync();
    }

    public void Start()
    {
        if (State != QuietState.Off) return;
        var now = _temps.Read();
        IReadOnlyList<int> rpm = [];
        try { rpm = _fan.ReadFanRpm(); } catch { /* hız okunamazsa ısı kontrolü yeter */ }
        if (_policy.WhyNotStart(now.CpuC, now.GpuC, rpm) is { } why) { Changed?.Invoke(QuietState.Off, now, why); return; }
        if (!Apply(_policy.Enable())) return;
        Changed?.Invoke(State, default, _fan.SupportsManualLevels
            ? "Açık. Fanlar en düşük hızda, işlemci pildeki gibi sınırlı. Isı sınırda fanlar hemen devreye girer."
            : "Açık. İşlemci pildeki gibi sınırlı, Windows güç modu en verimlide. Fanları bilgisayarın kendisi yönetir.");
        _cts = new CancellationTokenSource();
        _loop = Task.Run(() => LoopAsync(_cts.Token));
    }

    public async Task StopAsync()
    {
        _cts?.Cancel();
        if (_loop is not null) { try { await _loop; } catch (OperationCanceledException) { } }
        Apply(_policy.Disable());
    }

    private async Task LoopAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
        while (await timer.WaitForNextTickAsync(ct))
        {
            var r = _temps.Read();
            var d = _policy.Decide(r.CpuC, r.GpuC, r.At);
            if (!Apply(d)) return; // hata mesajı zaten bildirildi
            if (_policy.State == QuietState.Quiet && _fan.SupportsManualLevels && r.At - _lastKeepAlive > _keepAlive)
            {
                try { _fan.KeepAlive(); _lastKeepAlive = r.At; }
                catch (Exception ex)
                {
                    try { _fan.SetAuto(); } catch { }
                    _policy.Disable();
                    Changed?.Invoke(QuietState.Off, r, $"Fan seviyesi korunamadı, otomatiğe dönüldü: {ex.Message}");
                    return;
                }
            }
            Changed?.Invoke(_policy.State, r, d.Reason);
        }
    }

    private bool Apply(QuietDecision d)
    {
        try
        {
            switch (d.Command)
            {
                case FanCommand.Quiet:
                    _fan.SetQuiet(Options.CpuFanHundreds, Options.GpuFanHundreds);
                    _lastKeepAlive = DateTimeOffset.Now;
                    break;
                case FanCommand.Auto:
                    _fan.SetAuto();
                    break;
            }
            return true;
        }
        catch (Exception ex)
        {
            // Donanım komutu başarısızsa en güvenli yol: otomatiğe dön ve modu kapat.
            try { _fan.SetAuto(); } catch { }
            _policy.Disable();
            Changed?.Invoke(QuietState.Off, _temps.Read(), $"Fan komutu başarısız: {ex.Message}");
            return false;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_policy.State != QuietState.Off) await StopAsync();
    }
}
