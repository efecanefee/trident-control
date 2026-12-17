#Requires -RunAsAdministrator
<#
  HP BIOS WMI arayüzünü yalnızca OKUYARAK yoklar. Hiçbir ayarı değiştirmez.
  Yeni bir HP Victus/Omen cihazda sessiz modu açmadan önce çalıştır ve çıktıyı sakla.

  Okunanlar:
    0x28 sistem tasarım verisi (termal politika sürümü = 4. bayt)
    0x10 fan sayısı
    0x11 fan hızı (klasik Victus / Omen)
    0x2D fan hızı (Victus S, 100 rpm birimi)
    0x26 maksimum fan durumu
#>
$ErrorActionPreference = 'Stop'

$bios = Get-CimInstance -Namespace root\wmi -ClassName hpqBIntM -ErrorAction SilentlyContinue
if (-not $bios) { Write-Host "Bu cihazda HP BIOS WMI arayüzü (hpqBIntM) bulunamadı."; exit 1 }

$model = (Get-CimInstance Win32_ComputerSystem).Model
$board = (Get-CimInstance Win32_BaseBoard).Product
Write-Host "Model: $model   Anakart: $board"

function Invoke-HpRead([uint32]$commandType, [int]$inputBytes = 4, [int]$outSize = 128) {
    $data = New-Object byte[] 128
    $in = New-CimInstance -Namespace root\wmi -ClassName hpqBDataIn -ClientOnly -Property @{
        Sign        = [byte[]][char[]]'SECU'
        Command     = [uint32]0x20008
        CommandType = $commandType
        Size        = [uint32]$inputBytes
        hpqBData    = $data
    }
    $method = "hpqBIOSInt$outSize"
    $r = Invoke-CimMethod -InputObject $bios -MethodName $method -Arguments @{ InData = $in }
    [pscustomobject]@{
        Code = $r.OutData.rwReturnCode
        Data = if ($r.OutData.Data) { [byte[]]$r.OutData.Data } else { @() }
    }
}

function Show($name, $type, $inBytes = 4, $out = 128) {
    try {
        $r = Invoke-HpRead $type $inBytes $out
        $hex = ($r.Data | Select-Object -First 8 | ForEach-Object { '{0:X2}' -f $_ }) -join ' '
        Write-Host ("{0,-28} kod={1}  ilk baytlar: {2}" -f $name, $r.Code, $hex)
        return $r
    } catch {
        Write-Host ("{0,-28} okunamadı: {1}" -f $name, $_.Exception.Message)
    }
}

$design = Show 'Sistem tasarım verisi (0x28)' 0x28 8
if ($design -and $design.Code -eq 0) { Write-Host ("  termal politika sürümü: {0}" -f $design.Data[3]) }
Show 'Fan sayısı (0x10)'            0x10 4 4   | Out-Null
Show 'Fan hızı (0x11)'              0x11 4     | Out-Null
Show 'Victus S fan hızı (0x2D)'     0x2D 1     | Out-Null
Show 'Maks. fan durumu (0x26)'      0x26 4     | Out-Null

Write-Host ""
Write-Host "kod=0 başarılı demek. kod=3 veya 4 bu komutun bu cihazda olmadığını gösterir."
