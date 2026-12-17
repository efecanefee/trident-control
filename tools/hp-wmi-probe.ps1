#Requires -RunAsAdministrator
<#
  HP BIOS WMI arayüzünü yalnızca OKUYARAK yoklar. Hiçbir ayarı değiştirmez.
  Yeni bir HP Victus/Omen cihazda sessiz modu açmadan önce çalıştır ve çıktıyı sakla.

  Okunanlar:
    0x28 sistem tasarım verisi (termal politika sürümü = 4. bayt)
    0x11 fan hızı (klasik Victus / Omen)
    0x2D fan hızı (Victus S, 100 rpm birimi)
    0x2F fan tablosu (Victus S: işlemci fanı, ekran kartı fanı, ses düzeyi)
    0x26 maksimum fan durumu
    0x52 ekran kartı modu, 0x2B şarj modu ve BIOS'un pil/grafik ayarlarının adları
  0x10 (fan sayısı) bilerek yok: o komut fanları kısa süre "kullanıcı ayarı" durumuna alır.
#>
$ErrorActionPreference = 'Stop'

$bios = Get-CimInstance -Namespace root\wmi -ClassName hpqBIntM -ErrorAction SilentlyContinue
if (-not $bios) { Write-Host "Bu cihazda HP BIOS WMI arayüzü (hpqBIntM) bulunamadı."; exit 1 }
$sinif = Get-CimClass -Namespace root\wmi -ClassName hpqBDataIn

$model = (Get-CimInstance Win32_ComputerSystem).Model
$board = (Get-CimInstance Win32_BaseBoard).Product
Write-Host "Model: $model   Anakart: $board"

function Invoke-HpRead([uint32]$commandType, [byte[]]$girdi, [int]$outSize, [uint32]$komut = 0x20008) {
    # Sınıf tanımında hpqBData'nın boyu Size alanına bağlı; ikisi eşit değilse WMI "Invalid parameter" döner.
    $in = New-CimInstance -CimClass $sinif -ClientOnly -Property @{
        Sign        = [byte[]](0x53, 0x45, 0x43, 0x55)   # "SECU"
        Command     = $komut
        CommandType = $commandType
        Size        = [uint32]$girdi.Length
        hpqBData    = $girdi
    }
    $r = Invoke-CimMethod -InputObject $bios -MethodName "hpqBIOSInt$outSize" -Arguments @{ InData = [ciminstance]$in }
    [pscustomobject]@{
        Code = $r.OutData.rwReturnCode
        Data = if ($r.OutData.Data) { [byte[]]$r.OutData.Data } else { [byte[]]@() }
    }
}

function Show($name, [uint32]$type, [byte[]]$girdi, $out = 128, $adet = 8, [uint32]$komut = 0x20008) {
    try {
        $r = Invoke-HpRead $type $girdi $out $komut
        $hex = ($r.Data | Select-Object -First $adet | ForEach-Object { '{0:X2}' -f $_ }) -join ' '
        Write-Host ("{0,-30} kod={1}  baytlar: {2}" -f $name, $r.Code, $hex)
        return $r
    } catch {
        Write-Host ("{0,-30} okunamadı: {1}" -f $name, $_.Exception.Message)
    }
}

$sifir4 = [byte[]](0, 0, 0, 0)
$design = Show 'Sistem tasarım verisi (0x28)' 0x28 $sifir4
if ($design -and $design.Code -eq 0) { Write-Host ("  termal politika sürümü: {0}" -f $design.Data[3]) }
Show 'Fan hızı (0x11)' 0x11 $sifir4 | Out-Null
$hiz = Show 'Victus S fan hızı (0x2D)' 0x2D $sifir4
if ($hiz -and $hiz.Code -eq 0) { Write-Host ("  işlemci fanı {0} rpm, ekran kartı fanı {1} rpm" -f ($hiz.Data[0] * 100), ($hiz.Data[1] * 100)) }
Show 'Victus S fan tablosu (0x2F)' 0x2F $sifir4 128 48 | Out-Null
Show 'Maks. fan durumu (0x26)' 0x26 $sifir4 4 | Out-Null

# Komut 1 = genel okuma
Show 'Ekran kartı modu (0x52)' 0x52 $sifir4 4 4 1 | Out-Null
Show 'Şarj modu (0x2B)' 0x2B $sifir4 4 4 1 | Out-Null

Write-Host ""
Write-Host "BIOS'ta pil ve ekran kartıyla ilgili ayarlar:"
try {
    $ayarlar = Get-CimInstance -Namespace root\HP\InstrumentedBIOS -ClassName HP_BIOSEnumeration -ErrorAction Stop |
        Where-Object { $_.Name -match 'batt|charg|graph|fan|thermal' }
    if ($ayarlar) { $ayarlar | ForEach-Object { Write-Host "  $($_.Name) = $($_.CurrentValue)  [$($_.PossibleValues -join ' | ')]" } }
    else { Write-Host "  bulunamadı" }
} catch { Write-Host "  okunamadı: $($_.Exception.Message)" }

Write-Host ""
Write-Host "kod=0 başarılı demek. kod=3 veya 4 bu komutun bu cihazda olmadığını gösterir."
