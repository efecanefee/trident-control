using TridentControl.Core.Backup;
using TridentControl.Core.Dev;
using TridentControl.Core.Power;
using TridentControl.Core.Tweaks;
using Xunit;

namespace TridentControl.Core.Tests;

public class ParsingTests
{
    [Fact]
    public void Powercfg_parse_works_in_turkish_output()
    {
        const string tr = """
            Güç Düzeni GUID'si: 381b4222-f694-41f0-9685-ff5bb260df2e  (Dengeli)
              Alt Grup GUID'si: 54533251-82be-4824-96c1-47b60b740d00  (İşlemci güç yönetimi)
                Güç Ayarı GUID'si: be337238-0d82-4146-a960-4f3749d470c7  (İşlemci performans artırma modu)
                  Geçerli AC Güç Ayarı Dizini: 0x00000002
                  Geçerli DC Güç Ayarı Dizini: 0x00000001
            """;
        Assert.Equal(2, PowerPlanService.ParseAcIndex(tr));
    }

    [Fact]
    public void Netstat_listening_ports_are_parsed()
    {
        const string output = """
              Proto  Local Address          Foreign Address        State           PID
              TCP    0.0.0.0:135            0.0.0.0:0              LISTENING       1180
              TCP    127.0.0.1:3000         0.0.0.0:0              LISTENING       9876
              TCP    192.168.1.5:51000      140.82.112.4:443       ESTABLISHED     4321
              TCP    [::]:5432              [::]:0                 LISTENING       2222
              UDP    0.0.0.0:5353           *:*                                    1500
            """;
        var ports = DevTools.ParseNetstat(output).ToList();
        Assert.Contains(ports, p => p.Port == 3000 && p.Pid == 9876);
        Assert.Contains(ports, p => p.Port == 5432);
        Assert.Contains(ports, p => p.Protocol == "UDP" && p.Port == 5353);
        Assert.DoesNotContain(ports, p => p.Port == 51000);
    }

    [Fact]
    public void Catalog_files_load_and_pass_validation()
    {
        var items = TweakCatalog.LoadFolder(Path.Combine(AppContext.BaseDirectory, "catalog"));
        Assert.Contains(items, i => i.Profile == "game");
        Assert.Contains(items, i => i.Profile == "quiet");
        Assert.Contains(items, i => i.Profile == "dev");
    }

    [Fact]
    public void Catalog_rejects_protected_services()
    {
        var bad = new TweakDefinition
        {
            Id = "x", Title = "x", Description = "x", Profile = "game",
            Actions = [new TweakAction { Type = "service", Service = "WinDefend", StartMode = "Disabled" }],
        };
        Assert.Throws<InvalidDataException>(() => TweakCatalog.Validate([bad]));
    }

    [Fact]
    public void Backup_keeps_the_first_original_value()
    {
        var path = Path.Combine(Path.GetTempPath(), $"sk-{Guid.NewGuid():N}.json");
        var store = new BackupStore(path);
        store.RememberOriginal(new BackupEntry("reg:HKCU\\A\\B", "registry", true, "DWord", "1", DateTimeOffset.Now));
        store.RememberOriginal(new BackupEntry("reg:HKCU\\A\\B", "registry", true, "DWord", "0", DateTimeOffset.Now));
        var reloaded = new BackupStore(path);
        Assert.Equal("1", reloaded.Get("reg:HKCU\\A\\B")!.Value);
        File.Delete(path);
    }

    [Fact]
    public void Registry_backup_key_round_trips()
    {
        var key = TweakEngine.KeyFor(new TweakAction { Type = "registry", Path = "HKCU\\Control Panel\\Mouse", Name = "MouseSpeed" });
        Assert.Equal(("HKCU\\Control Panel\\Mouse", "MouseSpeed"), TweakEngine.SplitRegKey(key));
    }
}
