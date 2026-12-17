using TridentControl.Core.Fan;
using TridentControl.Core.Sensors;
using TridentControl.Core.Sys;
using Xunit;

namespace TridentControl.Core.Tests;

public class BackgroundTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Early_fan_rises_at_once_and_falls_only_when_calm()
    {
        var p = new EarlyFanPolicy();
        Assert.Equal(EarlyFanStep.Auto, p.Decide(74, 60, T0));
        Assert.Equal(EarlyFanStep.Medium, p.Decide(75, 60, T0));
        Assert.Equal(EarlyFanStep.Top, p.Decide(70, 86, T0));
        Assert.Equal(EarlyFanStep.Top, p.Decide(72, 70, T0.AddSeconds(5)));  // hâlâ 65 üstü: seviye korunur
        Assert.Equal(EarlyFanStep.Top, p.Decide(60, 60, T0.AddSeconds(10)));
        Assert.Equal(EarlyFanStep.Auto, p.Decide(60, 60, T0.AddSeconds(41)));
    }

    [Fact]
    public void Early_fan_lets_go_when_temperature_is_unknown()
    {
        var p = new EarlyFanPolicy();
        p.Decide(90, 60, T0);
        Assert.Equal(EarlyFanStep.Auto, p.Decide(null, null, T0.AddSeconds(2)));
    }

    [Fact]
    public void Early_fan_levels_grow_and_end_at_the_top()
    {
        var t = new HpFanTable(Enumerable.Range(18, 20).Select(i => (i, i + 3)).ToList());
        var m = EarlyFanPolicy.LevelFor(EarlyFanStep.Medium, t);
        var h = EarlyFanPolicy.LevelFor(EarlyFanStep.High, t);
        Assert.True(m.Cpu < h.Cpu);
        Assert.Equal((37, 40), EarlyFanPolicy.LevelFor(EarlyFanStep.Top, t));
    }

    [Theory]
    [InlineData(@"C:\Program Files (x86)\Steam\steamapps\common\Counter-Strike Global Offensive\game\bin\win64\cs2.exe", true)]
    [InlineData(@"D:\Oyunlar\ozel.exe", true)]
    [InlineData(@"C:\Program Files (x86)\Steam\steamapps\common\wallpaper_engine\wallpaper64.exe", false)]
    [InlineData(@"C:\Program Files\Epic Games\Launcher\EpicGamesLauncher.exe", false)]
    [InlineData(@"C:\Windows\explorer.exe", false)]
    public void Games_are_told_apart(string path, bool game) =>
        Assert.Equal(game, GameWatcher.IsGame(path, new HashSet<string>(StringComparer.OrdinalIgnoreCase) { @"d:\oyunlar\OZEL.exe" }));

    [Fact]
    public void Discrete_only_needs_both_cards()
    {
        Assert.True(Hardware.DiscreteOnly([("AMD Radeon(TM) Graphics", false), ("NVIDIA GeForce RTX 4060", true)]));
        Assert.False(Hardware.DiscreteOnly([("AMD Radeon(TM) Graphics", true), ("NVIDIA GeForce RTX 4060", false)]));
        Assert.Null(Hardware.DiscreteOnly([("NVIDIA GeForce RTX 4060", true)]));
    }

    [Fact]
    public void Battery_reminder_speaks_once_per_charge()
    {
        var b = new BatteryReminder();
        Assert.False(b.ShouldRemind(79, true));
        Assert.True(b.ShouldRemind(80, true));
        Assert.False(b.ShouldRemind(85, true));
        Assert.False(b.ShouldRemind(84, false));
        Assert.True(b.ShouldRemind(84, true));
        Assert.False(b.ShouldRemind(null, true));
    }

    [Fact]
    public void History_survives_restart_and_drops_old_points()
    {
        var f = Path.Combine(Path.GetTempPath(), $"tc-{Guid.NewGuid():N}.csv");
        var h = new HeatHistory(f, T0);
        h.Add(new(T0.AddHours(-25), 50, null, null));
        h.Add(new(T0.AddMinutes(-1), 60.5, 55, 1800));
        File.AppendAllText(f, "bozuk satır\n");
        var p = Assert.Single(new HeatHistory(f, T0).Points);
        Assert.Equal((60.5, 55d, 1800), (p.CpuC!.Value, p.GpuC!.Value, p.Rpm!.Value));
        File.Delete(f);
    }

    [Fact]
    public void Buckets_keep_the_peak_and_leave_gaps_empty()
    {
        HeatPoint[] p = [new(T0.AddMinutes(-2), 60, null, null), new(T0.AddMinutes(-1), 80, null, null), new(T0.AddHours(-23.9), 40, null, null)];
        var b = HeatHistory.Buckets(p, x => x.CpuC, T0, 24);
        Assert.Equal(80, b[23]);
        Assert.Equal(40, b[0]);
        Assert.Null(b[12]);
    }
}
