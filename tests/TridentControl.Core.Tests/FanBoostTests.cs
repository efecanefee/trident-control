using TridentControl.Core.Fan;
using Xunit;

namespace TridentControl.Core.Tests;

public class FanBoostTests
{
    private sealed class FakeFan(int failAt = 0) : IFanBackend
    {
        public List<string> Log { get; } = [];
        public string Description => "";
        public bool SupportsManualLevels => true;
        public void SetQuiet(int cpuHundredsRpm, int gpuHundredsRpm) { }
        public void KeepAlive() { }
        public void SetAuto() => Log.Add("oto");
        public void SetBoost()
        {
            Log.Add("tam");
            if (Log.Count == failAt) throw new InvalidOperationException("BIOS");
        }
    }

    /// <summary>Her bekleme anında biter ve saat o kadar ilerler.</summary>
    private sealed class FastTime : TimeProvider
    {
        private long _ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => _ticks;
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            if (dueTime > TimeSpan.Zero) { _ticks += dueTime.Ticks; ThreadPool.QueueUserWorkItem(_ => callback(state)); }
            return new Nothing();
        }
        private sealed class Nothing : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period) => true;
            public void Dispose() { }
            public ValueTask DisposeAsync() => default;
        }
    }

    [Fact]
    public async Task Repeats_the_command_and_ends_on_auto()
    {
        var fan = new FakeFan();
        Assert.True(await new FanBoost(fan, new FastTime()).RunAsync(TimeSpan.FromMinutes(3)));
        Assert.Equal(["tam", "tam", "tam", "oto"], fan.Log);
    }

    [Fact]
    public async Task Cancelling_returns_fans_to_auto()
    {
        var fan = new FakeFan();
        using var cts = new CancellationTokenSource();
        var ticks = 0;
        Assert.False(await new FanBoost(fan, new FastTime()).RunAsync(TimeSpan.FromMinutes(3), _ => { if (++ticks == 5) cts.Cancel(); }, cts.Token));
        Assert.Equal("oto", fan.Log[^1]);
    }

    [Fact]
    public async Task A_failed_command_still_returns_fans_to_auto()
    {
        var fan = new FakeFan(failAt: 1);
        await Assert.ThrowsAsync<InvalidOperationException>(() => new FanBoost(fan, new FastTime()).RunAsync(TimeSpan.FromMinutes(3)));
        Assert.Equal("oto", fan.Log[^1]);
    }
}
