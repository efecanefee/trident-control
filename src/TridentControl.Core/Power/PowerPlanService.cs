using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using TridentControl.Core.Backup;

namespace TridentControl.Core.Power;

/// <summary>
/// powercfg.exe sarmalayıcısı. Sadece "prize takılıyken" (AC) değerlere dokunur; pil ayarları aynen kalır.
/// Prize takınca fanın bağırmasının en büyük sebebi işlemcinin turbo (boost) moduna geçmesidir;
/// burada onu yumuşatırız.
/// </summary>
public sealed partial class PowerPlanService(BackupStore backup)
{
    // powercfg takma adları (dil bağımsız)
    public const string SubProcessor = "SUB_PROCESSOR";
    public const string BoostMode = "PERFBOOSTMODE";   // 0 kapalı, 1 açık, 2 agresif, 3 verimli açık, 4 verimli agresif
    public const string MaxState = "PROCTHROTTLEMAX";  // yüzde

    public int? GetAcValue(string subgroup, string setting)
    {
        var output = Run($"/qh SCHEME_CURRENT {subgroup} {setting}");
        return ParseAcIndex(output);
    }

    /// <summary>TridentControl'ın bu ayar için sakladığı ilk değer; hiç değiştirmediyse null.</summary>
    public int? OriginalAc(string subgroup, string setting) =>
        backup.Get($"pwr:{subgroup}/{setting}")?.Value is { } v && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : null;

    public void SetAcValue(string subgroup, string setting, int value)
    {
        var current = GetAcValue(subgroup, setting);
        // Gizli ayarları yalnızca /qh gösterir. Eski değer okunamıyorsa değiştirmeyiz: yedeksiz değişiklik yok.
        if (current is null) throw new InvalidOperationException($"Güç ayarı okunamadı ({setting}), değiştirilmedi.");
        backup.RememberOriginal(new BackupEntry($"pwr:{subgroup}/{setting}", "powercfg", true, null,
                current.Value.ToString(CultureInfo.InvariantCulture), DateTimeOffset.Now));
        Run($"/setacvalueindex SCHEME_CURRENT {subgroup} {setting} {value}");
        Run("/setactive SCHEME_CURRENT");
    }

    public int? GetDcValue(string subgroup, string setting) => ParseDcIndex(Run($"/qh SCHEME_CURRENT {subgroup} {setting}"));

    /// <summary>Pildeyken geçerli değer. Yalnızca tasarruf modu kullanır.</summary>
    public void SetDcValue(string subgroup, string setting, int value)
    {
        var current = GetDcValue(subgroup, setting) ?? throw new InvalidOperationException($"Güç ayarı okunamadı ({setting}), değiştirilmedi.");
        backup.RememberOriginal(new BackupEntry($"pwrdc:{subgroup}/{setting}", "powercfg-dc", true, null,
            current.ToString(CultureInfo.InvariantCulture), DateTimeOffset.Now));
        Run($"/setdcvalueindex SCHEME_CURRENT {subgroup} {setting} {value}");
        Run("/setactive SCHEME_CURRENT");
    }

    public void RestoreFromBackup(BackupEntry e)
    {
        if (e.Kind == "powercfg-dc")
        {
            var dc = e.Key["pwrdc:".Length..].Split('/');
            Run($"/setdcvalueindex SCHEME_CURRENT {dc[0]} {dc[1]} {e.Value}");
            Run("/setactive SCHEME_CURRENT");
            return;
        }
        if (e.Kind == "scheme") { Run($"/setactive {e.Value}"); return; }
        var parts = e.Key["pwr:".Length..].Split('/');
        Run($"/setacvalueindex SCHEME_CURRENT {parts[0]} {parts[1]} {e.Value}");
        Run("/setactive SCHEME_CURRENT");
    }

    /// <summary>
    /// powercfg çıktısı Windows diline göre değişir ("Current AC Power Setting Index" / "Geçerli AC Güç Ayarı Dizini").
    /// O yüzden metne değil, sona yakın iki onaltılık sayıya bakarız: önce AC, sonra DC gelir.
    /// </summary>
    internal static int? ParseAcIndex(string output) => ParseIndex(output, 2);
    internal static int? ParseDcIndex(string output) => ParseIndex(output, 1);

    private static int? ParseIndex(string output, int fromEnd)
    {
        var hex = HexLine().Matches(output).Select(m => m.Groups[1].Value).ToList();
        if (hex.Count < 2) return null;
        return int.Parse(hex[^fromEnd], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
    }

    [GeneratedRegex(@":\s*0x([0-9a-fA-F]{8})\s*$", RegexOptions.Multiline)]
    private static partial Regex HexLine();

    private static string Run(string args)
    {
        using var p = Process.Start(new ProcessStartInfo("powercfg.exe", args)
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true,
        })!;
        var text = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        if (p.ExitCode != 0) throw new InvalidOperationException($"powercfg {args} başarısız ({p.ExitCode})");
        return text;
    }
}
