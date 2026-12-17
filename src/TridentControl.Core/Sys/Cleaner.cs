using System.Diagnostics;

namespace TridentControl.Core.Sys;

/// <summary>Geçici dosya, gölgelendirici önbelleği ve DNS temizliği; Windows'un kendi onarım araçları.</summary>
public static class Cleaner
{
    /// <param name="Skipped">Kullanımda olduğu için bırakılan dosyalar.</param>
    public readonly record struct Result(long Bytes, int Files, int Skipped)
    {
        public override string ToString() =>
            $"{Files} dosya silindi, {Format(Bytes)} yer açıldı." + (Skipped > 0 ? $" Kullanımda olan {Skipped} dosya bırakıldı." : "");
    }

    /// <summary>Bir günden yeni dosyalara dokunmaz: kurulum yapan programlar onları hâlâ kullanıyor olabilir.</summary>
    public static Result TempFiles() => Clean(
        [Path.GetTempPath(), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp")], TimeSpan.FromDays(1));

    public static Result ShaderCache()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Clean(new[] { @"D3DSCache", @"NVIDIA\DXCache", @"NVIDIA\GLCache", @"AMD\DxCache", @"AMD\DxcCache", @"Intel\ShaderCache" }
            .Select(d => Path.Combine(local, d)), TimeSpan.Zero);
    }

    internal static Result Clean(IEnumerable<string> folders, TimeSpan minAge)
    {
        long bytes = 0;
        int files = 0, skipped = 0;
        // Bağlantılı klasörlerin (junction) içine girilmez; yoksa başka yerdeki dosyalar silinebilir.
        var opt = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
        foreach (var dir in folders.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            foreach (var f in new DirectoryInfo(dir).EnumerateFiles("*", opt))
            {
                try
                {
                    if (minAge > TimeSpan.Zero && DateTime.UtcNow - f.LastWriteTimeUtc < minAge) continue;
                    var len = f.Length;
                    f.Delete();
                    bytes += len;
                    files++;
                }
                catch { skipped++; }
            }
        }
        return new(bytes, files, skipped);
    }

    public static string FlushDns() => Run("ipconfig", "/flushdns") == 0 ? "DNS önbelleği temizlendi." : "DNS önbelleği temizlenemedi.";

    /// <summary>DISM ve SFC. 10-20 dakika sürebilir.</summary>
    public static string RepairSystem(Action<string> progress)
    {
        progress("Windows görüntüsü onarılıyor (DISM). Birkaç dakika sürer.");
        var dism = Run("dism", "/Online /Cleanup-Image /RestoreHealth");
        progress("Sistem dosyaları denetleniyor (SFC).");
        var sfc = Run("sfc", "/scannow");
        return dism == 0 && sfc == 0
            ? "Onarım bitti. Bilgisayarı yeniden başlat."
            : $"Onarım tamamlanamadı (DISM {dism}, SFC {sfc}). Ayrıntı: C:\\Windows\\Logs\\CBS\\CBS.log";
    }

    public static string Format(long bytes) => bytes >= 1L << 30 ? $"{bytes / (double)(1L << 30):0.0} GB" : $"{bytes / (double)(1L << 20):0} MB";

    private static int Run(string exe, string args)
    {
        using var p = Process.Start(new ProcessStartInfo(exe, args) { CreateNoWindow = true, UseShellExecute = false })!;
        p.WaitForExit();
        return p.ExitCode;
    }
}
