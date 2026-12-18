namespace TridentControl.Core;

/// <summary>
/// Beklenmeyen hataları %ProgramData%\TridentControl\hata.log dosyasına yazar. Kullanıcı sorun bildirirken bu dosyayı ekler.
/// Ad, kullanıcı adı ya da seri numarası yazılmaz; yalnızca sürüm, Windows sürümü ve hatanın kendisi.
/// Dosya 512 KB'ı geçince eski yarısı atılır.
/// </summary>
public static class ErrorLog
{
    private const long MaxBytes = 512 * 1024;
    private static readonly object Gate = new();

    public static string FilePath => Path.Combine(AppSettings.Folder, "hata.log");

    public static void Write(string where, Exception ex)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(AppSettings.Folder);
                Trim();
                var version = typeof(ErrorLog).Assembly.GetName().Version?.ToString(3) ?? "?";
                File.AppendAllText(FilePath,
                    $"── {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz} · {where} · TridentControl {version} · {Environment.OSVersion.VersionString}{Environment.NewLine}{ex}{Environment.NewLine}{Environment.NewLine}");
            }
        }
        catch { /* günlük yazılamasa da uygulama sürsün */ }
    }

    private static void Trim()
    {
        var f = new FileInfo(FilePath);
        if (!f.Exists || f.Length < MaxBytes) return;
        var text = File.ReadAllText(FilePath);
        File.WriteAllText(FilePath, text[(text.Length / 2)..]);
    }
}
