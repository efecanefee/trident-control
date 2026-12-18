namespace TridentControl.Core.Fan;

/// <summary>Termal profil değerleri model ailesine göre değişir.</summary>
public enum HpThermalFamily
{
    Unknown,
    /// <summary>Klasik Victus 15/16: Default 0x00, Performance 0x01, Quiet 0x03.</summary>
    Victus,
    /// <summary>Victus S: Default 0x00, Performance 0x01. Sessizlik fan tablosunun en düşük seviyesiyle sağlanır.</summary>
    VictusS,
    /// <summary>Yeni Omen (v1): Default 0x30, Performance 0x31. Ayrı "sessiz" değeri yok.</summary>
    OmenV1,
    /// <summary>Eski Omen (v0): Default 0x00, Performance 0x01, Cool 0x02.</summary>
    OmenV0,
}

public interface IFanBackend
{
    string Description { get; }
    bool SupportsManualLevels { get; }
    void SetQuiet(int cpuHundredsRpm, int gpuHundredsRpm);
    void SetAuto();
    /// <summary>Firmware 120 sn sonra kendi moduna döner; manuel modu korumak için ~90 sn'de bir çağrılır.</summary>
    void KeepAlive();
    /// <summary>Fanları tam hıza alabilir mi?</summary>
    bool SupportsBoost => false;
    void SetBoost() => throw new NotSupportedException("Bu bilgisayarda fan hızı yükseltilemiyor.");
    /// <summary>Verilen seviyeyi (yüz rpm) ayarlar; yalnızca SupportsBoost olan cihazlarda.</summary>
    void SetLevel(int cpuHundredsRpm, int gpuHundredsRpm) => throw new NotSupportedException();
    HpFanTable? ReadFanTable() => null;
    /// <summary>Fan hızları; okunamıyorsa boş.</summary>
    IReadOnlyList<int> ReadFanRpm() => [];
}

/// <summary>HP Victus / Omen fan ve termal profil kontrolü (HP BIOS WMI üzerinden).</summary>
public sealed class HpFanController(HpWmiBios bios, HpThermalFamily family) : IFanBackend
{
    // komut tipleri (CommandGaming altında)
    private const uint FanCountGet = 0x10;
    private const uint FanSpeedGet = 0x11;
    private const uint SetPerformanceMode = 0x1A;
    private const uint FanMaxSet = 0x27;
    private const uint SystemDesignData = 0x28;
    private const uint VictusSFanSpeedGet = 0x2D;
    private const uint VictusSFanSpeedSet = 0x2E;
    private const uint VictusSFanTableGet = 0x2F;

    private (byte Cpu, byte Gpu)? _manual;

    public string Description => family switch
    {
        HpThermalFamily.VictusS => "HP BIOS, Victus S",
        HpThermalFamily.Victus => "HP BIOS, Victus",
        HpThermalFamily.OmenV1 or HpThermalFamily.OmenV0 => "HP BIOS, Omen",
        _ => "HP BIOS",
    };

    /// <summary>Manuel RPM seviyesi sadece Victus S / Omen v1 ailesinde belgeli.</summary>
    public bool SupportsManualLevels => family is HpThermalFamily.VictusS or HpThermalFamily.OmenV1;

    /// <summary>Sadece okur: termal politika sürümü (bayt 3). Modeli tanımak için ilk denenecek komut.</summary>
    public int? ReadThermalPolicyVersion()
    {
        var r = bios.Execute(HpWmiBios.CommandGaming, SystemDesignData, new byte[4], 128);
        return r.Ok ? r.Data[3] : null;
    }

    public IReadOnlyList<int> ReadFanRpm()
    {
        if (SupportsManualLevels)
        {
            var r = bios.Execute(HpWmiBios.CommandGaming, VictusSFanSpeedGet, new byte[4], 128);
            return r.Ok ? [r.Data[0] * 100, r.Data[1] * 100] : [];
        }
        var list = new List<int>();
        for (byte fan = 0; fan < 2; fan++)
        {
            var r = bios.Execute(HpWmiBios.CommandGaming, FanSpeedGet, [fan, 0, 0, 0], 128);
            if (r.Ok) list.Add((r.Data[2] << 8) | r.Data[3]);
        }
        return list;
    }

    public void SetThermalProfile(byte mode)
    {
        // OMEN yazılımı ilk baytı 0xFF gönderiyor; aynısını yapıyoruz.
        var r = bios.Execute(HpWmiBios.CommandGaming, SetPerformanceMode, [0xFF, mode], 0);
        if (!r.Ok) throw new InvalidOperationException($"Termal profil ayarlanamadı (kod {r.ReturnCode})");
    }

    public byte QuietProfile => family switch
    {
        HpThermalFamily.Victus => 0x03,
        HpThermalFamily.OmenV0 => 0x02,         // "Cool"
        HpThermalFamily.VictusS => 0x00,         // sessiz profil yok, varsayılan + en düşük seviye
        HpThermalFamily.OmenV1 => 0x30,
        _ => throw new InvalidOperationException("Model ailesi bilinmiyor"),
    };

    public byte DefaultProfile => family == HpThermalFamily.OmenV1 ? (byte)0x30 : (byte)0x00;

    public void SetMaxFan(bool on)
    {
        var r = bios.Execute(HpWmiBios.CommandGaming, FanMaxSet, BitConverter.GetBytes(on ? 1 : 0), 0);
        if (!r.Ok) throw new InvalidOperationException($"Fan max ayarlanamadı (kod {r.ReturnCode})");
    }

    public HpFanTable? ReadFanTable()
    {
        var r = bios.Execute(HpWmiBios.CommandGaming, VictusSFanTableGet, new byte[4], 128);
        return r.Ok ? HpFanTable.Parse(r.Data) : null;
    }

    /// <summary>0 verilirse seviye BIOS'un fan tablosundan okunur. BIOS'a 0 yollamak "otomatik" demektir, sessiz değil.</summary>
    public void SetQuiet(int cpuHundredsRpm, int gpuHundredsRpm)
    {
        SetThermalProfile(QuietProfile);
        if (!SupportsManualLevels) return; // klasik Victus: sadece sessiz termal profil
        if (cpuHundredsRpm <= 0 || gpuHundredsRpm <= 0)
        {
            var low = ReadFanTable()?.Lowest ?? throw new InvalidOperationException("Fan tablosu okunamadı, sessiz seviye bilinmiyor");
            (cpuHundredsRpm, gpuHundredsRpm) = low;
        }
        SetLevel(cpuHundredsRpm, gpuHundredsRpm);
    }

    public bool SupportsBoost => SupportsManualLevels;

    /// <summary>Seviyeyi hemen uygular. Sonrasında KeepAlive yalnızca gerekirse yeniden gönderir.</summary>
    public void SetLevel(int cpuHundredsRpm, int gpuHundredsRpm)
    {
        _manual = ((byte)Math.Clamp(cpuHundredsRpm, 1, 255), (byte)Math.Clamp(gpuHundredsRpm, 1, 255));
        bios.Execute(HpWmiBios.CommandGaming, FanCountGet, new byte[4], 4);
        SendLevel(_manual.Value);
    }

    private void SendLevel((byte Cpu, byte Gpu) m)
    {
        SetMaxFan(false);
        var r = bios.Execute(HpWmiBios.CommandGaming, VictusSFanSpeedSet, [m.Cpu, m.Gpu], 0);
        if (!r.Ok) throw new InvalidOperationException($"Fan seviyesi ayarlanamadı (kod {r.ReturnCode})");
    }

    public void SetBoost()
    {
        _manual = null;
        bios.Execute(HpWmiBios.CommandGaming, FanCountGet, new byte[4], 4);
        SetMaxFan(true);
    }

    public void SetAuto()
    {
        if (SupportsManualLevels)
        {
            _manual = null;
            // Tam hız ayrı bir bayraktır, açıkça kapatılmazsa fanlar bağırmayı sürdürür.
            bios.Execute(HpWmiBios.CommandGaming, FanMaxSet, BitConverter.GetBytes(0), 0);
            bios.Execute(HpWmiBios.CommandGaming, VictusSFanSpeedSet, [0, 0], 0); // 0 = otomatik
        }
        SetThermalProfile(DefaultProfile);
    }

    public void KeepAlive()
    {
        // Fan sayısını okumak, BIOS'a "kullanıcı ayarı hâlâ geçerli" demenin yolu.
        bios.Execute(HpWmiBios.CommandGaming, FanCountGet, new byte[4], 4);
        if (_manual is not { } m) return;
        // Seviyeyi her seferinde yeniden göndermek fanı bir an kaldırıp tıkırtı yapıyordu.
        // Yalnızca fan istenenden belirgin hızlı dönüyorsa (firmware ayarı bıraktıysa) yeniden gönderilir.
        var rpm = ReadFanRpm();
        if (rpm.Count > 0 && rpm.Max() > Math.Max(m.Cpu, m.Gpu) * 100 + 1500) SendLevel(m);
    }
}
