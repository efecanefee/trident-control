using TridentControl.Core.Bench;
using Xunit;

namespace TridentControl.Core.Tests;

public class FrameStatsTests
{
    [Fact]
    public void Steady_frames_give_equal_avg_and_lows()
    {
        var frames = Enumerable.Repeat(4.0, 1000).ToList(); // 250 FPS
        var s = FrameStats.From(frames);
        Assert.Equal(250, s.AvgFps, 3);
        Assert.Equal(250, s.OnePercentLowFps, 3);
        Assert.Equal(0, s.StutterCount);
    }

    [Fact]
    public void One_percent_low_reflects_slowest_frames()
    {
        var frames = Enumerable.Repeat(5.0, 990).Concat(Enumerable.Repeat(20.0, 10)).ToList();
        var s = FrameStats.From(frames);
        Assert.Equal(50, s.OnePercentLowFps, 3);   // en yavaş 10 kare = 20 ms
        Assert.True(s.AvgFps > 180);
    }

    [Fact]
    public void Spikes_are_counted_as_stutter()
    {
        var frames = Enumerable.Repeat(5.0, 100).ToList();
        frames[50] = 30;
        frames[80] = 30;
        Assert.Equal(2, FrameStats.From(frames).StutterCount);
    }

    [Fact]
    public void Invalid_frames_are_ignored()
    {
        var s = FrameStats.From([0, -1, 5000, 10, 10]);
        Assert.Equal(2, s.Frames);
    }

    [Fact]
    public void Percentile_interpolates()
    {
        Assert.Equal(2.5, FrameStats.Percentile([1, 2, 3, 4], 0.5), 6);
    }
}
