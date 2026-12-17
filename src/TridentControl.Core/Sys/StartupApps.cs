using Microsoft.Win32;

namespace TridentControl.Core.Sys;

public sealed record StartupApp(string Name, string Command, bool Enabled, bool AllUsers, string ApprovedKey);

/// <summary>
/// Açılışta başlayan programlar. Görev Yöneticisi'nin kullandığı StartupApproved işaretini değiştirir;
/// program kaydı silinmez, bu yüzden istenince geri açılır.
/// </summary>
public static class StartupApps
{
    private const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Run32 = @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run";
    private const string Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";

    // Windows Güvenliği ve hile koruma simgeleri listede çıkmaz: kapatılmaları önerilmez.
    private static readonly HashSet<string> Protected = new(StringComparer.OrdinalIgnoreCase) { "SecurityHealth", "Riot Vanguard" };

    public static IReadOnlyList<StartupApp> List()
    {
        var list = new List<StartupApp>();
        FromRun(list, Registry.CurrentUser, Run, "Run", false);
        FromRun(list, Registry.LocalMachine, Run, "Run", true);
        FromRun(list, Registry.LocalMachine, Run32, "Run32", true);
        FromFolder(list, Registry.CurrentUser, Environment.SpecialFolder.Startup, false);
        FromFolder(list, Registry.LocalMachine, Environment.SpecialFolder.CommonStartup, true);
        return list.OrderByDescending(a => a.Enabled).ThenBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public static void Set(StartupApp app, bool enabled)
    {
        var hive = app.AllUsers ? Registry.LocalMachine : Registry.CurrentUser;
        using var k = hive.CreateSubKey(Approved + app.ApprovedKey, writable: true);
        k.SetValue(app.Name, Flag(enabled, DateTime.UtcNow), RegistryValueKind.Binary);
    }

    /// <summary>12 bayt: ilk bayt 2 açık, 3 kapalı; kapalıysa son 8 bayt kapatıldığı an.</summary>
    internal static byte[] Flag(bool enabled, DateTime utc)
    {
        var b = new byte[12];
        b[0] = enabled ? (byte)2 : (byte)3;
        if (!enabled) BitConverter.GetBytes(utc.ToFileTimeUtc()).CopyTo(b, 4);
        return b;
    }

    /// <summary>Tek sayı kapalı demek. Kayıt yoksa program açıktır.</summary>
    internal static bool IsEnabled(object? flag) => flag is not byte[] { Length: > 0 } b || (b[0] & 1) == 0;

    private static void FromRun(List<StartupApp> list, RegistryKey hive, string path, string approved, bool all)
    {
        using var k = hive.OpenSubKey(path);
        using var a = hive.OpenSubKey(Approved + approved);
        foreach (var n in k?.GetValueNames() ?? [])
            if (n.Length > 0 && !Protected.Contains(n)) list.Add(new(n, k!.GetValue(n)?.ToString() ?? "", IsEnabled(a?.GetValue(n)), all, approved));
    }

    private static void FromFolder(List<StartupApp> list, RegistryKey hive, Environment.SpecialFolder folder, bool all)
    {
        var dir = Environment.GetFolderPath(folder);
        if (!Directory.Exists(dir)) return;
        using var a = hive.OpenSubKey(Approved + "StartupFolder");
        foreach (var f in Directory.EnumerateFiles(dir).Where(f => !f.EndsWith("desktop.ini", StringComparison.OrdinalIgnoreCase)))
            list.Add(new(Path.GetFileName(f), f, IsEnabled(a?.GetValue(Path.GetFileName(f))), all, "StartupFolder"));
    }
}
