namespace TridentControl.Core.Fan;

/// <summary>
/// "Serinlet": fanları belli bir süre tam hızda döndürür, sonra ne olursa olsun otomatiğe bırakır.
/// Firmware kullanıcı ayarını 120 saniyede unuttuğu için komut dakikada bir yinelenir.
/// </summary>
public sealed class FanBoost(IFanBackend fan, TimeProvider? time = null)
{
    private static readonly TimeSpan Repeat = TimeSpan.FromSeconds(60);
    private readonly TimeProvider _time = time ?? TimeProvider.System;

    /// <returns>true: süre doldu; false: yarıda kesildi. İki durumda da fanlar otomatiğe dönmüştür.</returns>
    public async Task<bool> RunAsync(TimeSpan duration, Action<TimeSpan>? remaining = null, CancellationToken ct = default)
    {
        var start = _time.GetTimestamp();
        var sent = TimeSpan.Zero;
        try
        {
            fan.SetBoost();
            while (true)
            {
                var elapsed = _time.GetElapsedTime(start);
                if (elapsed >= duration) return true;
                if (elapsed - sent >= Repeat) { fan.SetBoost(); sent = elapsed; }
                remaining?.Invoke(duration - elapsed);
                await Task.Delay(TimeSpan.FromSeconds(1), _time, ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) { return false; }
        finally { fan.SetAuto(); }
    }
}
