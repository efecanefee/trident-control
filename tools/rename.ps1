<#
  Projenin adını değiştirir: dosya/klasör adlarında ve dosya içlerinde "TridentControl" geçen her yeri yeni adla değiştirir.
  Kullanım:  ./tools/rename.ps1 -NewName KareLab
  Git'e eklemeden önce bir kez çalıştır. bin/ obj/ .git/ klasörlerine dokunmaz.
#>
param([Parameter(Mandatory)][ValidatePattern('^[A-Za-z][A-Za-z0-9]+$')][string]$NewName,
      [string]$OldName = 'TridentControl')

$root = Split-Path -Parent $PSScriptRoot
$skip = '\\(bin|obj|\.git)(\\|$)'

Get-ChildItem $root -Recurse -File | Where-Object { $_.FullName -notmatch $skip -and $_.Name -ne 'rename.ps1' } | ForEach-Object {
    $text = [IO.File]::ReadAllText($_.FullName)
    if ($text.Contains($OldName)) {
        [IO.File]::WriteAllText($_.FullName, $text.Replace($OldName, $NewName), [Text.UTF8Encoding]::new($false))
    }
}

Get-ChildItem $root -Recurse | Where-Object { $_.FullName -notmatch $skip -and $_.Name -like "*$OldName*" } |
    Sort-Object { $_.FullName.Length } -Descending |
    ForEach-Object { Rename-Item $_.FullName ($_.Name.Replace($OldName, $NewName)) }

Write-Host "Ad değişti: $OldName -> $NewName"
