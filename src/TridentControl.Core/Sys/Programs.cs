using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TridentControl.Core.Sys;

/// <param name="Id">winget kimliği</param>
public sealed record ProgramEntry(string Id, string Name, string Group);

/// <summary>Program kurulumu: hepsi winget üzerinden, üreticinin resmî paketiyle.</summary>
public static partial class Programs
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    public static IReadOnlyList<ProgramEntry> Load(string file)
    {
        var list = JsonSerializer.Deserialize<List<ProgramEntry>>(File.ReadAllText(file), Json) ?? throw new InvalidDataException("Program listesi boş");
        if (list.FirstOrDefault(p => !IsValidId(p.Id)) is { } bad) throw new InvalidDataException($"Geçersiz paket kimliği: {bad.Id}");
        return list;
    }

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9.+\-]+\z")]
    private static partial Regex IdPattern();
    internal static bool IsValidId(string id) => IdPattern().IsMatch(id);

    public static async Task<HashSet<string>> InstalledAsync(IEnumerable<string> ids)
    {
        var (_, text) = await RunAsync("list --accept-source-agreements --disable-interactivity");
        // Tabloda kimlik ayrı bir sütundur; boşlukla ayrılmış tam eşleşme aranır.
        var words = text.Split([' ', '\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return ids.Where(words.Contains).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    public static async Task<(bool Ok, string Message)> InstallAsync(ProgramEntry p)
    {
        if (!IsValidId(p.Id)) return (false, "Geçersiz paket");
        var (code, _) = await RunAsync($"install --id {p.Id} --exact --source winget --silent --accept-package-agreements --accept-source-agreements --disable-interactivity");
        return code switch
        {
            0 => (true, $"{p.Name} kuruldu."),
            unchecked((int)0x8A15002B) => (true, $"{p.Name} zaten güncel."),
            _ => (false, $"{p.Name} kurulamadı (winget 0x{code:X8})."),
        };
    }

    public static async Task<string> UninstallOneDriveAsync()
    {
        var (code, _) = await RunAsync("uninstall --id Microsoft.OneDrive --exact --silent --accept-source-agreements --disable-interactivity");
        return code == 0 ? "OneDrive kaldırıldı. Buluttaki dosyaların onedrive.com'da duruyor." : $"OneDrive kaldırılamadı (winget 0x{code:X8}).";
    }

    private static async Task<(int Code, string Output)> RunAsync(string args)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo("winget", args)
            { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8 })!;
            var text = await p.StandardOutput.ReadToEndAsync();
            await p.WaitForExitAsync();
            return (p.ExitCode, text);
        }
        catch (System.ComponentModel.Win32Exception) { return (-1, ""); }
    }
}
