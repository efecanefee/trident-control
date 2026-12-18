using TridentControl.Core.Fan;
using Xunit;

namespace TridentControl.Core.Tests;

public class QuietModePolicyTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 17, 20, 0, 0, TimeSpan.FromHours(3));
    private static QuietModePolicy NewPolicy() => new(new QuietModeOptions { CpuLimitC = 90, GpuLimitC = 80, HysteresisC = 10, CoolDown = TimeSpan.FromSeconds(30) });

    [Fact]
    public void Off_policy_does_nothing()
    {
        var p = NewPolicy();
        Assert.Equal(FanCommand.None, p.Decide(95, 90, T0).Command);
    }

    [Fact]
    public void Enabling_sends_quiet()
    {
        var p = NewPolicy();
        Assert.Equal(FanCommand.Quiet, p.Enable().Command);
        Assert.Equal(QuietState.Quiet, p.State);
    }

    [Fact]
    public void Hot_cpu_returns_fans_to_auto_immediately()
    {
        var p = NewPolicy();
        p.Enable();
        var d = p.Decide(91, 50, T0);
        Assert.Equal(FanCommand.Auto, d.Command);
        Assert.Equal(QuietState.Protecting, p.State);
    }

    [Fact]
    public void Cpu_just_below_limit_stays_quiet()
    {
        var p = NewPolicy();
        p.Enable();
        Assert.Equal(FanCommand.None, p.Decide(89, 70, T0).Command);
        Assert.Equal(QuietState.Quiet, p.State);
    }

    [Fact]
    public void Default_limits_are_cpu_90_gpu_80()
    {
        var o = new QuietModeOptions();
        Assert.Equal(90, o.CpuLimitC);
        Assert.Equal(80, o.GpuLimitC);
    }

    [Fact]
    public void Unknown_temperature_is_treated_as_unsafe()
    {
        var p = NewPolicy();
        p.Enable();
        Assert.Equal(FanCommand.Auto, p.Decide(null, null, T0).Command);
    }

    [Fact]
    public void Returns_to_quiet_only_after_hysteresis_and_cooldown()
    {
        var p = NewPolicy();
        p.Enable();
        p.Decide(92, 60, T0);                                                  // koruma
        Assert.Equal(FanCommand.None, p.Decide(85, 60, T0.AddSeconds(5)).Command);  // 85 > 80: hâlâ sıcak sayılır
        Assert.Equal(FanCommand.None, p.Decide(70, 60, T0.AddSeconds(10)).Command); // soğudu, bekleme başladı
        Assert.Equal(FanCommand.None, p.Decide(70, 60, T0.AddSeconds(30)).Command); // 20 sn oldu
        Assert.Equal(FanCommand.Quiet, p.Decide(70, 60, T0.AddSeconds(41)).Command); // 31 sn
        Assert.Equal(QuietState.Quiet, p.State);
    }

    [Fact]
    public void Heat_spike_during_cooldown_resets_the_timer()
    {
        var p = NewPolicy();
        p.Enable();
        p.Decide(92, 60, T0);
        p.Decide(70, 60, T0.AddSeconds(1));
        p.Decide(83, 60, T0.AddSeconds(20));   // histerezis bandında: sayaç sıfırlanır
        Assert.Equal(FanCommand.None, p.Decide(70, 60, T0.AddSeconds(35)).Command);
        Assert.Equal(FanCommand.Quiet, p.Decide(70, 60, T0.AddSeconds(66)).Command);
    }

    [Fact]
    public void Only_gpu_reading_is_enough_to_protect()
    {
        var p = NewPolicy();
        p.Enable();
        Assert.Equal(FanCommand.Auto, p.Decide(null, 82, T0).Command);
    }

    [Fact]
    public void Without_fan_control_unknown_temperature_keeps_cpu_limit()
    {
        var p = new QuietModePolicy(new QuietModeOptions { NeedTemperature = false });
        Assert.Null(p.WhyNotStart(null, null, []));
        p.Enable();
        Assert.Equal(FanCommand.None, p.Decide(null, null, T0).Command);
        Assert.Equal(QuietState.Quiet, p.State);
        Assert.Equal(FanCommand.Auto, p.Decide(95, null, T0).Command);
    }

    [Fact]
    public void With_fan_control_unknown_temperature_blocks_start()
    {
        Assert.NotNull(NewPolicy().WhyNotStart(null, null, []));
    }
}
