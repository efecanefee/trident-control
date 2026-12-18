using TridentControl.Core.Fan;
using TridentControl.Core.Sensors;
using Xunit;

namespace TridentControl.Core.Tests;

public class LiveTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Series_averages_each_slice_and_leaves_gaps()
    {
        var b = new LiveBuffer(2, capacity: 100);
        b.Add(T0.AddSeconds(-50), 40, null);
        b.Add(T0.AddSeconds(-4), 60, 10);
        b.Add(T0.AddSeconds(-2), 80, 20);
        var s = b.Series(0, TimeSpan.FromMinutes(1), 6, T0);
        Assert.Equal(70, s[5]);
        Assert.Equal(40, s[0]);
        Assert.Null(s[2]);
        Assert.Equal(15, b.Series(1, TimeSpan.FromMinutes(1), 6, T0)[5]);
    }

    [Fact]
    public void Old_samples_fall_out_of_a_full_ring()
    {
        var b = new LiveBuffer(1, capacity: 3);
        for (var i = 0; i < 5; i++) b.Add(T0.AddSeconds(-10 + i), i);
        var s = b.Series(0, TimeSpan.FromMinutes(1), 60, T0);
        Assert.Equal(3, s.Count(v => v is not null));
        Assert.DoesNotContain(s, v => v is 0 or 1);
    }

    [Fact]
    public void Wrong_channel_count_is_rejected() =>
        Assert.Throws<ArgumentException>(() => new LiveBuffer(2).Add(T0, 1));

    [Theory]
    [InlineData(84.9, 60.0, false)]
    [InlineData(85.0, 60.0, true)]
    [InlineData(null, 86.0, true)]
    [InlineData(null, null, true)]
    public void Manual_fan_lets_go_when_hot_or_blind(double? cpu, double? gpu, bool release) =>
        Assert.Equal(release, ManualFanService.MustRelease(cpu, gpu));
}
