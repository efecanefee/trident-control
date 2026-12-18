using System.Diagnostics;

namespace TridentControl.Core.Sys;

/// <summary>
/// Windows ile başlama. Uygulama yönetici izni istediği için "Başlangıç" kaydı her açılışta izin sorardı;
/// bunun yerine Görev Zamanlayıcısı'na en yüksek yetkiyle oturum açılışında çalışan bir görev eklenir.
/// </summary>
public static class AutoStart
{
    public const string TaskName = "TridentControl";
    public const string TrayArgument = "--tepsi";

    public static bool IsEnabled() => Run("/Query", "/TN", TaskName) == 0;

    /// <param name="exe">Çalışan TridentControl.exe'nin tam yolu.</param>
    public static void Enable(string exe)
    {
        if (!exe.EndsWith("TridentControl.exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(exe))
            throw new InvalidOperationException("Windows ile başlama yalnızca TridentControl.exe'den açılınca ayarlanabilir.");
        if (Run("/Create", "/TN", TaskName, "/TR", $"\"{exe}\" {TrayArgument}", "/SC", "ONLOGON", "/RL", "HIGHEST", "/F") != 0)
            throw new InvalidOperationException("Görev oluşturulamadı. TridentControl'ü yönetici olarak aç.");
    }

    public static void Disable()
    {
        if (IsEnabled() && Run("/Delete", "/TN", TaskName, "/F") != 0)
            throw new InvalidOperationException("Görev silinemedi.");
    }

    private static int Run(params string[] args)
    {
        var psi = new ProcessStartInfo("schtasks.exe") { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        p.StandardOutput.ReadToEnd();
        p.StandardError.ReadToEnd();
        p.WaitForExit();
        return p.ExitCode;
    }
}
