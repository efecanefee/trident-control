using System.Management;

namespace TridentControl.Core.Fan;

/// <summary>
/// HP dizüstülerin BIOS'unun Windows'a açtığı WMI arayüzü (root\wmi, hpqBIntM).
/// OMEN Gaming Hub da fan ve performans modlarını bu kapıdan değiştirir.
///
/// Arayüzün düzeni (imza "SECU", komut, komut tipi, veri) Linux çekirdeğindeki hp-wmi sürücüsünde
/// herkese açık olarak belgelenmiştir. Buradaki kod o belgelere bakılarak sıfırdan yazılmıştır.
///
/// DİKKAT: Model bazında fark var. Yeni bir cihazda önce sadece okuma komutlarını dene
/// (tools/hp-wmi-probe), yazma komutlarını ondan sonra aç.
/// </summary>
public sealed class HpWmiBios
{
    private static readonly byte[] Signature = "SECU"u8.ToArray(); // 0x55434553

    public const uint CommandRead = 0x01;
    public const uint CommandWrite = 0x02;
    public const uint CommandGaming = 0x20008;

    public static bool IsAvailable()
    {
        try
        {
            using var s = new ManagementObjectSearcher(@"root\wmi", "SELECT * FROM hpqBIntM");
            return s.Get().Count > 0;
        }
        catch { return false; }
    }

    /// <summary>
    /// BIOS'a bir sorgu gönderir. outSize: 0, 4, 128, 1024 veya 4096 olabilir; hangi WMI metodunun
    /// çağrılacağını belirler (hpqBIOSInt0 / 4 / 128 / 1024 / 4096).
    /// </summary>
    public HpBiosResult Execute(uint command, uint commandType, byte[] input, int outSize)
    {
        var method = outSize switch
        {
            0 => "hpqBIOSInt0",
            4 => "hpqBIOSInt4",
            128 => "hpqBIOSInt128",
            1024 => "hpqBIOSInt1024",
            4096 => "hpqBIOSInt4096",
            _ => throw new ArgumentOutOfRangeException(nameof(outSize)),
        };

        // Sınıf tanımında hpqBData dizisinin boyu Size alanına bağlı (WmiSizeIs). Eşit değilse WMI "Invalid parameter" döner.
        var payload = input.Length == 0 ? new byte[4] : input;

        using var dataInClass = new ManagementClass(@"root\wmi", "hpqBDataIn", null);
        using var dataIn = dataInClass.CreateInstance();
        dataIn["Sign"] = Signature;
        dataIn["Command"] = command;
        dataIn["CommandType"] = commandType;
        dataIn["Size"] = (uint)payload.Length;
        dataIn["hpqBData"] = payload;

        using var searcher = new ManagementObjectSearcher(@"root\wmi", "SELECT * FROM hpqBIntM");
        using var bios = searcher.Get().Cast<ManagementObject>().FirstOrDefault()
                         ?? throw new PlatformNotSupportedException("Bu cihazda HP BIOS WMI arayüzü yok.");

        using var inParams = bios.GetMethodParameters(method);
        inParams["InData"] = dataIn;
        using var outParams = bios.InvokeMethod(method, inParams, null);
        var outData = (ManagementBaseObject)outParams["OutData"];

        var code = System.Convert.ToUInt32(outData["rwReturnCode"]);
        var data = outSize == 0 ? [] : (byte[])outData["Data"];
        return new HpBiosResult(code, data);
    }
}

/// <param name="ReturnCode">0 = başarılı. 3/4 = bu model komutu tanımıyor.</param>
public sealed record HpBiosResult(uint ReturnCode, byte[] Data)
{
    public bool Ok => ReturnCode == 0;
}
