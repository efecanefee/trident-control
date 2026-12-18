using System.Runtime.InteropServices;

namespace TridentControl.Core.Power;

/// <summary>
/// Windows 10/11 "Güç modu" (En iyi güç verimliliği / Dengeli / En iyi performans). Ayarlar > Sistem > Güç'teki seçimin aynısı.
/// Marka bağımsızdır; ASUS, MSI, Lenovo, Dell gibi pek çok üretici kendi fan profilini bu seçime bağlar.
/// Yalnızca Dengeli güç planındayken kullanılabilir; başka planda Windows reddeder, o zaman desteklenmiyor sayılır.
/// </summary>
public static class PowerMode
{
    public static readonly Guid Efficiency = new("961cc777-2547-4f9d-8174-7d86181b8a7a");
    public static readonly Guid Balanced = Guid.Empty;
    public static readonly Guid Performance = new("ded574b5-45a0-4f42-8737-46345c09c238");

    public static string Name(Guid g) => g == Efficiency ? "En iyi güç verimliliği" : g == Performance ? "En iyi performans" : g == Balanced ? "Dengeli" : g.ToString();

    /// <summary>Şu anki güç modu; okunamazsa null (eski Windows ya da başka güç planı).</summary>
    public static Guid? Get()
    {
        try { return PowerGetEffectiveOverlayScheme(out var g) == 0 ? g : null; }
        catch (Exception ex) when (ex is EntryPointNotFoundException or DllNotFoundException) { return null; }
    }

    public static void Set(Guid mode)
    {
        uint r;
        try { r = PowerSetActiveOverlayScheme(mode); }
        catch (Exception ex) when (ex is EntryPointNotFoundException or DllNotFoundException)
        { throw new InvalidOperationException("Bu Windows sürümünde güç modu yok."); }
        if (r != 0) throw new InvalidOperationException($"Güç modu değiştirilemedi (kod {r}). Güç planı Dengeli olmalı.");
    }

    /// <summary>Hata vermeden dener; başarılıysa true.</summary>
    public static bool TrySet(Guid mode)
    {
        try { Set(mode); return true; } catch { return false; }
    }

    [DllImport("powrprof.dll")] private static extern uint PowerGetEffectiveOverlayScheme(out Guid overlay);
    [DllImport("powrprof.dll")] private static extern uint PowerSetActiveOverlayScheme(Guid overlay);
}
