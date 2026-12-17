namespace TridentControl.Core.Fan;

/// <summary>Termal profil değerleri model ailesine göre değişir.</summary>
public enum HpThermalFamily
{
    Unknown,
    /// <summary>Klasik Victus 15/16: Default 0x00, Performance 0x01, Quiet 0x03.</summary>
    Victus,
    /// <summary>Victus S / yeni Omen (v1): Default 0x30, Performance 0x31. Ayrı "sessiz" değeri yok.</summary>
    VictusSOrOmenV1,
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

    public string Description => $"HP BIOS WMI ({family})";

    /// <summary>Manuel RPM seviyesi sadece Victus S / Omen v1 ailesinde belgeli.</summary>
    public bool SupportsManualLevels => family == HpThermalFamily.VictusSOrOmenV1;

    /// <summary>Sadece okur: termal politika sürümü (bayt 3). Modeli tanımak için ilk denenecek komut.</summary>
    public int? ReadThermalPolicyVersion()
    {
        var r = bios.Execute(HpWmiBios.CommandGaming, SystemDesignData, new byte[8], 128);
        return r.Ok ? r.Data[3] : null;
    }

    public IReadOnlyList<int> ReadFanRpm()
    {
        if (family == HpThermalFamily.VictusSOrOmenV1)
        {
            var r = bios.Execute(HpWmiBios.CommandGaming, VictusSFanSpeedGet, new byte[1], 128);
            return r.Ok ? [r.Data[0] * 100, r.Data[1] * 100] : [];
        }
        var list = new List<int>();
        for (byte fan = 0; fan < 2; fan++)
        {
            var r = bios.Execute(HpWmiBios.CommandGaming, FanSpeedGet, [fan], 128);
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
        HpThermalFamily.VictusSOrOmenV1 => 0x30, // sessiz yok, varsayılan
        _ => throw new InvalidOperationException("Model ailesi bilinmiyor"),
    };

    public byte DefaultProfile => family == HpThermalFamily.VictusSOrOmenV1 ? (byte)0x30 : (byte)0x00;

    public void SetMaxFan(bool on)
    {
        var r = bios.Execute(HpWmiBios.CommandGaming, FanMaxSet, BitConverter.GetBytes(on ? 1 : 0), 0);
        if (!r.Ok) throw new InvalidOperationException($"Fan max ayarlanamadı (kod {r.ReturnCode})");
    }

    public void SetQuiet(int cpuHundredsRpm, int gpuHundredsRpm)
    {
        SetThermalProfile(QuietProfile);
        if (!SupportsManualLevels) return; // klasik Victus: sadece sessiz termal profil
        KeepAlive();
        SetMaxFan(false);
        var r = bios.Execute(HpWmiBios.CommandGaming, VictusSFanSpeedSet,
            [(byte)Math.Clamp(cpuHundredsRpm, 0, 255), (byte)Math.Clamp(gpuHundredsRpm, 0, 255)], 0);
        if (!r.Ok) throw new InvalidOperationException($"Fan seviyesi ayarlanamadı (kod {r.ReturnCode})");
    }

    public void SetAuto()
    {
        if (SupportsManualLevels)
            bios.Execute(HpWmiBios.CommandGaming, VictusSFanSpeedSet, [0, 0], 0); // 0 = otomatik
        SetThermalProfile(DefaultProfile);
    }

    public void KeepAlive()
    {
        // Fan sayısını okumak, BIOS'a "kullanıcı ayarı hâlâ geçerli" demenin yolu.
        bios.Execute(HpWmiBios.CommandGaming, FanCountGet, new byte[1], 4);
    }
}
