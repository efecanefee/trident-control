using System.Management;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace TridentControl.Core.Sys;

public sealed record Usage(string Name, double UsedGb, double TotalGb)
{
    public double Percent => TotalGb <= 0 ? 0 : 100 * UsedGb / TotalGb;
    public string Text => $"{UsedGb:0.#} / {TotalGb:0.#} GB";
}

public enum HealthLevel { Good, Info, Warning }

/// <param name="Link">İsteğe bağlı: sorunu çözen Windows ayar sayfası ya da site.</param>
public sealed record HealthCheck(HealthLevel Level, string Title, string Value, string Advice, string? Link = null);

/// <summary>Bilgisayarı gerçekten yavaşlatan şeyleri arar. Yalnızca okur.</summary>
public static class SystemHealth
{
    private const double Gb = 1024d * 1024 * 1024;

    public static Usage Memory()
    {
        var s = new Native.MemoryStatus { Length = (uint)Marshal.SizeOf<Native.MemoryStatus>() };
        return Native.GlobalMemoryStatusEx(ref s) ? new("Bellek", (s.TotalPhys - s.AvailPhys) / Gb, s.TotalPhys / Gb) : new("Bellek", 0, 0);
    }

    public static IReadOnlyList<Usage> Disks() =>
        DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady)
            .Select(d => new Usage($"Disk {d.Name.TrimEnd('\\')}", (d.TotalSize - d.AvailableFreeSpace) / Gb, d.TotalSize / Gb)).ToList();

    public static IReadOnlyList<HealthCheck> Run()
    {
        var list = new List<HealthCheck>();
        foreach (var check in new Func<HealthCheck?>[] { RefreshRate, MemoryModules, SystemDisk, GpuDriver, Startup, Mouse, Devices })
        {
            try { if (check() is { } c) list.Add(c); }
            catch { /* okunamayan kontrol atlanır, uydurma sonuç verilmez */ }
        }
        return list.OrderByDescending(c => c.Level).ToList();
    }

    private static HealthCheck? RefreshRate() => Native.RefreshRate() is not { } r ? null
        : r.Max >= r.Current + 5
            ? new(HealthLevel.Warning, "Ekran yenileme hızı", $"{r.Current} Hz, ekran {r.Max} Hz destekliyor",
                $"FPS ne olursa olsun en fazla {r.Current} kare görürsün. Gelişmiş ekran ayarlarından {r.Max} Hz seç.", "ms-settings:display-advanced")
            : new(HealthLevel.Good, "Ekran yenileme hızı", $"{r.Current} Hz", "Ekran en yüksek hızında çalışıyor.");

    private static HealthCheck? MemoryModules()
    {
        using var s = new ManagementObjectSearcher("SELECT Capacity, ConfiguredClockSpeed FROM Win32_PhysicalMemory");
        var mods = s.Get().Cast<ManagementObject>()
            .Select(m => (Gb: Convert.ToInt64(m["Capacity"]) >> 30, Mhz: Convert.ToInt32(m["ConfiguredClockSpeed"] ?? 0))).ToList();
        if (mods.Count == 0) return null;
        var text = $"{mods.Sum(m => m.Gb)} GB, {mods.Count} modül, {mods.Max(m => m.Mhz)} MT/s";
        return mods.Count == 1
            ? new(HealthLevel.Warning, "Bellek modülleri", text, "Tek modül tek kanal çalışır ve oyunlarda işlemciyi yavaşlatır. İkinci bir eş modül FPS'i belirgin artırabilir.")
            : new(HealthLevel.Good, "Bellek modülleri", text, "Bellek çift kanal çalışabiliyor.");
    }

    private static HealthCheck SystemDisk()
    {
        var d = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)!);
        var free = d.AvailableFreeSpace / Gb;
        return free < 20 || d.AvailableFreeSpace < d.TotalSize / 10
            ? new(HealthLevel.Warning, "Sistem diski", $"{free:0} GB boş", "Dolu disk takılmaya ve güncelleme hatalarına yol açar. Araçlar sayfasından geçici dosyaları temizle.", "ms-settings:storagesense")
            : new(HealthLevel.Good, "Sistem diski", $"{free:0} GB boş", "Yeterli boş alan var.");
    }

    private static HealthCheck? GpuDriver()
    {
        using var s = new ManagementObjectSearcher("SELECT Name, DriverDate FROM Win32_VideoController");
        // Dizüstünde iki kart olur; oyunu çalıştıran harici karta bakılır.
        var gpu = s.Get().Cast<ManagementObject>()
            .OrderByDescending(g => (g["Name"]?.ToString() ?? "").Contains("NVIDIA", StringComparison.OrdinalIgnoreCase)).FirstOrDefault();
        if (gpu?["DriverDate"] is not string raw) return null;
        var date = ManagementDateTimeConverter.ToDateTime(raw);
        var name = gpu["Name"]?.ToString() ?? "Ekran kartı";
        return (DateTime.Now - date).TotalDays > 180
            ? new(HealthLevel.Warning, "Ekran kartı sürücüsü", $"{date:d MMMM yyyy}", $"{name} sürücüsü altı aydan eski. Yeni sürüm yeni oyunlarda performans düzeltmeleri getirir.", Drivers.GpuDriverPage(name))
            : new(HealthLevel.Good, "Ekran kartı sürücüsü", $"{date:d MMMM yyyy}", $"{name} sürücüsü yeni sayılır.");
    }

    private static HealthCheck Startup()
    {
        var on = StartupApps.List().Count(a => a.Enabled);
        return on > 8
            ? new(HealthLevel.Warning, "Açılışta başlayan programlar", $"{on} program", "Açılış sayfasından her gün kullanmadıklarını kapat.")
            : new(HealthLevel.Good, "Açılışta başlayan programlar", $"{on} program", "Makul sayıda.");
    }

    private static HealthCheck Mouse()
    {
        using var k = Registry.CurrentUser.OpenSubKey(@"Control Panel\Mouse");
        return k?.GetValue("MouseSpeed")?.ToString() == "0"
            ? new(HealthLevel.Good, "Fare ivmesi", "Kapalı", "Fareyi aynı mesafe oynatınca imleç hep aynı yere gider.")
            : new(HealthLevel.Info, "Fare ivmesi", "Açık", "Nişan oyunlarında kapalı olması önerilir. Ayarlar sayfasından kapatabilirsin.");
    }

    private static HealthCheck Devices()
    {
        var bad = Drivers.ProblemDevices();
        return bad.Count == 0
            ? new(HealthLevel.Good, "Sürücüler", "Sorunlu aygıt yok", "Bütün aygıtların sürücüsü çalışıyor.")
            : new(HealthLevel.Warning, "Sürücüler", $"{bad.Count} sorunlu aygıt", string.Join(", ", bad.Select(b => b.Name)), "ms-settings:windowsupdate-optionalupdates");
    }
}
