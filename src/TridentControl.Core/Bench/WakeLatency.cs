using System.Diagnostics;
using TridentControl.Core.Sys;

namespace TridentControl.Core.Bench;

/// <summary>
/// Windows'un bir iş parçacığını söz verdiği andan ne kadar geç uyandırdığını ölçer (mikrosaniye).
/// Yönetici izni ya da sürücü gerekmez. Mutlak değer değil, aynı bilgisayarda önce/sonra farkı anlamlıdır.
/// </summary>
public sealed record WakeLatency(double TypicalUs, double P99Us, double WorstUs, DateTimeOffset At)
{
    public static WakeLatency Measure(TimeSpan duration, Action<double>? progress = null)
    {
        var late = new List<double>();
        var t = new Thread(() =>
        {
            Native.timeBeginPeriod(1);
            try
            {
                var total = Stopwatch.StartNew();
                var lastReport = 0L;
                while (total.Elapsed < duration)
                {
                    var s = Stopwatch.GetTimestamp();
                    Thread.Sleep(1);
                    late.Add(Math.Max(0, Stopwatch.GetElapsedTime(s).TotalMicroseconds - 1000));
                    if (total.ElapsedMilliseconds - lastReport < 250) continue;
                    lastReport = total.ElapsedMilliseconds;
                    progress?.Invoke(Math.Min(1, total.Elapsed / duration));
                }
            }
            finally { Native.timeEndPeriod(1); }
        }) { Priority = ThreadPriority.Highest, IsBackground = true };
        t.Start();
        t.Join();
        return From(late);
    }

    internal static WakeLatency From(IReadOnlyList<double> lateUs)
    {
        if (lateUs.Count == 0) throw new InvalidOperationException("Ölçüm yapılamadı");
        var s = lateUs.Order().ToArray();
        return new(FrameStats.Percentile(s, 0.5), FrameStats.Percentile(s, 0.99), s[^1], DateTimeOffset.Now);
    }
}

/// <summary>Farenin gerçek rapor hızı: art arda gelen ham girdi zamanlarından hesaplanır.</summary>
public static class MouseRate
{
    public static int? Hz(IReadOnlyList<double> timestampsMs)
    {
        double active = 0;
        var n = 0;
        for (var i = 1; i < timestampsMs.Count; i++)
        {
            // 20 ms'den uzun ara farenin durduğunu gösterir, hesaba katılmaz.
            var gap = timestampsMs[i] - timestampsMs[i - 1];
            if (gap is < 0 or > 20) continue;
            active += gap;
            n++;
        }
        return n < 50 || active <= 0 ? null : (int)Math.Round(n / active * 1000);
    }
}
