using System.Text.Json;
using Microsoft.Win32;
using TridentControl.Core.Backup;
using TridentControl.Core.Bench;
using TridentControl.Core.Fan;
using TridentControl.Core.Power;
using TridentControl.Core.Profiles;
using TridentControl.Core.Sensors;
using TridentControl.Core.Sys;
using TridentControl.Core.Tweaks;
using Xunit;

namespace TridentControl.Core.Tests;

public class FanTests
{
    // Gerçek bir Victus 16-s0xxx (8BD4) cihazından okunan tablonun başı.
    private static readonly byte[] Real = Convert.FromHexString("022A00000F12151913161A14171A15181B16191C171A1E181B1F191C20");

    [Fact]
    public void Victus_16_s0_is_victus_s() => Assert.Equal(HpThermalFamily.VictusS, HpBoards.Lookup("8BD4"));

    [Fact]
    public void Unknown_board_is_not_guessed() => Assert.Null(HpBoards.Lookup("0000"));

    [Fact]
    public void Lowest_level_skips_the_fans_off_row()
    {
        var t = HpFanTable.Parse(Real)!;
        Assert.Equal((0x12, 0x15), t.Lowest);
        Assert.Equal(8, t.Levels.Count);
    }

    [Fact]
    public void Empty_table_is_rejected() => Assert.Null(HpFanTable.Parse(new byte[128]));
}

public class TweakEngineTests : IDisposable
{
    private const string Root = @"Software\TridentControl.Tests";
    private readonly string _key = $@"{Root}\{Guid.NewGuid():N}";
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"tc-{Guid.NewGuid():N}.json");
    private readonly BackupStore _store;
    private readonly TweakEngine _engine;

    public TweakEngineTests()
    {
        _store = new BackupStore(_file);
        _engine = new TweakEngine(_store, new PowerPlanService(_store));
    }

    public void Dispose()
    {
        Registry.CurrentUser.DeleteSubKeyTree(_key, throwOnMissingSubKey: false);
        using (var k = Registry.CurrentUser.OpenSubKey(Root))
            if (k is { SubKeyCount: 0 }) Registry.CurrentUser.DeleteSubKey(Root, false);
        File.Delete(_file);
    }

    private TweakDefinition Tweak(string sub, string name, string kind, object value) => new()
    {
        Id = "t", Title = "t", Description = "t", Profile = "game",
        Actions = [new TweakAction { Type = "registry", Path = $@"HKCU\{_key}{sub}", Name = name, ValueKind = kind, Value = JsonSerializer.SerializeToElement(value) }],
    };

    [Fact]
    public void Apply_then_undo_restores_existing_value()
    {
        using (var k = Registry.CurrentUser.CreateSubKey(_key)) k.SetValue("A", 7, RegistryValueKind.DWord);
        var t = Tweak("", "A", "DWord", 1);
        _engine.Apply(t);
        Assert.Equal(TweakState.On, _engine.GetState(t));
        Assert.True(_engine.Undo(t));
        using var after = Registry.CurrentUser.OpenSubKey(_key)!;
        Assert.Equal(7, after.GetValue("A"));
        Assert.Empty(_store.Entries);
    }

    [Fact]
    public void Undo_removes_keys_we_created()
    {
        Registry.CurrentUser.CreateSubKey(_key).Dispose();
        var t = Tweak(@"\Yeni\Alt", "", "String", "");
        _engine.Apply(t);
        Assert.Equal(TweakState.On, _engine.GetState(t));
        _engine.Undo(t);
        Assert.Null(Registry.CurrentUser.OpenSubKey($@"{_key}\Yeni"));
        Assert.NotNull(Registry.CurrentUser.OpenSubKey(_key));
    }

    [Fact]
    public void Undo_keeps_created_key_if_someone_else_used_it()
    {
        Registry.CurrentUser.CreateSubKey(_key).Dispose();
        var t = Tweak(@"\Yeni", "A", "DWord", 1);
        _engine.Apply(t);
        using (var k = Registry.CurrentUser.CreateSubKey($@"{_key}\Yeni")) k.SetValue("Baska", 1);
        _engine.Undo(t);
        using var after = Registry.CurrentUser.OpenSubKey($@"{_key}\Yeni")!;
        Assert.Equal(["Baska"], after.GetValueNames());
    }

    [Fact]
    public void Already_applied_tweak_leaves_no_backup_and_reports_it()
    {
        using (var k = Registry.CurrentUser.CreateSubKey(_key)) k.SetValue("A", 1, RegistryValueKind.DWord);
        var t = Tweak("", "A", "DWord", 1);
        _engine.Apply(t);
        Assert.Empty(_store.Entries);
        Assert.False(_engine.Undo(t));
    }

    [Fact]
    public void Binary_values_are_never_overwritten()
    {
        using (var k = Registry.CurrentUser.CreateSubKey(_key)) k.SetValue("A", new byte[] { 1, 2 }, RegistryValueKind.Binary);
        Assert.Throws<InvalidOperationException>(() => _engine.Apply(Tweak("", "A", "DWord", 1)));
        using var after = Registry.CurrentUser.OpenSubKey(_key)!;
        Assert.Equal(new byte[] { 1, 2 }, after.GetValue("A"));
    }

    [Fact]
    public void Boost_mode_can_be_read_so_it_can_be_backed_up() =>
        Assert.True(!OperatingSystem.IsWindows() || Environment.GetEnvironmentVariable("CI") is not null
            || new PowerPlanService(_store).GetAcValue(PowerPlanService.SubProcessor, PowerPlanService.BoostMode) is not null);
}

public class CatalogRuleTests
{
    private static TweakDefinition With(TweakAction a) => new() { Id = "x", Title = "x", Description = "x", Profile = "game", Actions = [a] };
    private static readonly JsonElement One = JsonSerializer.SerializeToElement(1);

    [Theory]
    [InlineData(@"HKLM\SOFTWARE\Policies\Microsoft\Windows Defender", "DisableAntiSpyware")]
    [InlineData(@"HKLM\SYSTEM\CurrentControlSet\Services\WinDefend", "Start")]
    [InlineData(@"HKLM\SYSTEM\CurrentControlSet\Control\DeviceGuard", "EnableVirtualizationBasedSecurity")]
    [InlineData(@"HKLM\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU", "NoAutoUpdate")]
    public void Security_paths_are_rejected(string path, string name) =>
        Assert.Throws<InvalidDataException>(() => TweakCatalog.Validate([With(new() { Type = "registry", Path = path, Name = name, ValueKind = "DWord", Value = One })]));

    [Fact]
    public void Only_timer_boot_settings_are_allowed() =>
        Assert.Throws<InvalidDataException>(() => TweakCatalog.Validate([With(new() { Type = "bcd", Name = "testsigning", Value = One })]));

    [Fact]
    public void Templates_match_their_concrete_paths()
    {
        const string t = @"{PCI:display}\Affinity Policy";
        Assert.True(TweakTargets.Matches(t, @"HKLM\SYSTEM\X\Device Parameters\Interrupt Management\Affinity Policy"));
        Assert.False(TweakTargets.Matches(t, @"HKLM\SYSTEM\X\Interrupt Management\MessageSignaledInterruptProperties"));
    }

    [Fact]
    public void Boot_setting_is_parsed()
    {
        const string o = "identifier              {current}\r\ndisabledynamictick      Evet\r\n";
        Assert.Equal("yes", BootConfig.Parse(o, "disabledynamictick"));
        Assert.Null(BootConfig.Parse(o, "useplatformtick"));
    }
}

public class HeatTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 18, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Stopped_fans_are_reported_only_after_thirty_seconds()
    {
        var w = new HeatWatch();
        Assert.Equal(HeatAlert.None, w.Add(88, 86, 50, [0, 0], T0));
        Assert.Equal(HeatAlert.None, w.Add(88, 86, 50, [0, 0], T0.AddSeconds(29)));
        Assert.Equal(HeatAlert.FansStopped, w.Add(88, 86, 50, [0, 0], T0.AddSeconds(30)));
        Assert.Equal(HeatAlert.None, w.Add(88, 86, 50, [1800, 2100], T0.AddSeconds(32)));
    }

    [Fact]
    public void Unreadable_fan_speed_is_not_a_stopped_fan()
    {
        var w = new HeatWatch();
        w.Add(88, 86, 60, [], T0);
        Assert.Equal(HeatAlert.None, w.Add(88, 86, 60, [], T0.AddMinutes(1)));
    }

    [Fact]
    public void Hot_while_idle_is_reported()
    {
        var w = new HeatWatch();
        w.Add(88, 86, 5, [], T0);
        Assert.Equal(HeatAlert.HotWhileIdle, w.Add(88, 86, 5, [], T0.AddMinutes(1)));
    }

    [Fact]
    public void Quiet_mode_refuses_to_start_when_unsafe()
    {
        var p = new QuietModePolicy(new QuietModeOptions());
        Assert.NotNull(p.WhyNotStart(90, 60, [2000, 2000]));
        Assert.NotNull(p.WhyNotStart(60, 80, [2000, 2000]));
        Assert.NotNull(p.WhyNotStart(null, null, []));
        Assert.Null(p.WhyNotStart(88, 79, [0, 0]));   // durmuş fan bu bilgisayarda olağan: boştayken firmware durduruyor
        Assert.Null(p.WhyNotStart(60, 55, [5300, 5300]));
    }

    [Fact]
    public void Battery_value_is_the_last_index() =>
        Assert.Equal(1, PowerPlanService.ParseDcIndex("  AC: 0x00000002\n  DC: 0x00000001\n"));
}

public class SystemFeatureTests
{
    [Fact]
    public void Gpu_line_keeps_missing_values_null()
    {
        var s = GpuSample.Parse("NVIDIA GeForce RTX 4060 Laptop GPU, 75, 0, 2250, 1276, 8188, 19.99, [N/A]")!;
        Assert.Equal(75, s.TempC);
        Assert.Equal(19.99, s.PowerW);
        Assert.Null(s.FanPercent);
    }

    [Fact]
    public void Startup_flag_round_trips()
    {
        Assert.True(StartupApps.IsEnabled(StartupApps.Flag(true, DateTime.UtcNow)));
        Assert.False(StartupApps.IsEnabled(StartupApps.Flag(false, DateTime.UtcNow)));
        Assert.True(StartupApps.IsEnabled(null));
    }

    [Fact]
    public void Cleaner_leaves_new_files_alone()
    {
        var dir = Directory.CreateTempSubdirectory("tc-temizlik").FullName;
        File.WriteAllText(Path.Combine(dir, "eski"), "1234");
        File.SetLastWriteTimeUtc(Path.Combine(dir, "eski"), DateTime.UtcNow.AddDays(-3));
        File.WriteAllText(Path.Combine(dir, "yeni"), "1");
        var r = Cleaner.Clean([dir], TimeSpan.FromDays(1));
        Assert.Equal((4L, 1), (r.Bytes, r.Files));
        Assert.True(File.Exists(Path.Combine(dir, "yeni")));
        Directory.Delete(dir, true);
    }

    [Fact]
    public void Program_list_is_valid_and_ids_cannot_carry_arguments()
    {
        Assert.True(Programs.Load(Path.Combine(AppContext.BaseDirectory, "data", "programs.json")).Count >= 30);
        Assert.False(Programs.IsValidId("Valve.Steam --override x"));
    }

    [Fact]
    public void Mouse_rate_ignores_pauses()
    {
        var t = Enumerable.Range(0, 200).Select(i => (double)i).ToList();
        t.AddRange(Enumerable.Range(0, 200).Select(i => 5000d + i));
        Assert.Equal(1000, MouseRate.Hz(t));
        Assert.Null(MouseRate.Hz([1, 2, 3]));
    }

    [Fact]
    public void Ping_result_counts_loss()
    {
        var r = new PingResult(new("a", "b", "c"), [10, null, 20, 10]);
        Assert.Equal(25, r.LossPercent);
        Assert.Equal(10, r.Jitter);
    }

    [Fact]
    public void Steam_relays_are_parsed()
    {
        const string json = """{"pops":{"vie":{"relays":[{"ipv4":"146.66.155.1"}]},"fra":{"relays":[]}}}""";
        var t = Assert.Single(PingTest.ParseRelays(json, [("vie", "Viyana"), ("fra", "Frankfurt"), ("ist", "İstanbul")]));
        Assert.Equal("146.66.155.1", t.Address);
    }

    [Fact]
    public void Profile_round_trips_and_skips_unknown_ids()
    {
        var catalog = TweakCatalog.LoadFolder(Path.Combine(AppContext.BaseDirectory, "catalog"));
        var f = Path.GetTempFileName();
        ProfileFile.Export(f, [catalog[0].Id, "yok.boyle"]);
        var (known, unknown) = ProfileFile.Import(f, catalog);
        Assert.Equal(catalog[0].Id, Assert.Single(known).Id);
        Assert.Equal("yok.boyle", Assert.Single(unknown));
        File.WriteAllText(f, "{}");
        Assert.Throws<InvalidDataException>(() => ProfileFile.Import(f, catalog));
        File.Delete(f);
    }
}
