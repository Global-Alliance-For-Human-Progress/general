# Restores the screensaver settings saved by install.ps1 and removes Hacker Lock and Charge Lock.
$ErrorActionPreference = 'Stop'
$dir = Join-Path $env:LOCALAPPDATA 'HackerLock'
$key = 'HKCU:\Control Panel\Desktop'
$prevFile = Join-Path $dir 'prev.json'
if (Test-Path $prevFile) {
    $prev = Get-Content $prevFile -Raw | ConvertFrom-Json
    foreach ($n in 'SCRNSAVE.EXE', 'ScreenSaveActive', 'ScreenSaverIsSecure', 'ScreenSaveTimeOut') {
        if ($null -ne $prev.$n -and "$($prev.$n)" -ne '') { Set-ItemProperty $key $n "$($prev.$n)" }
        else { Remove-ItemProperty $key $n -ErrorAction SilentlyContinue }
    }
} else {
    Remove-ItemProperty $key 'SCRNSAVE.EXE' -ErrorAction SilentlyContinue
    Set-ItemProperty $key 'ScreenSaverIsSecure' '0'
}
foreach ($name in 'Hacker Lock', 'Charge Lock') {
    Remove-Item (Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs\$name.lnk") -ErrorAction SilentlyContinue
}
Remove-Item $dir -Recurse -Force -ErrorAction SilentlyContinue
Write-Host 'Hacker Lock and Charge Lock removed and your previous screensaver settings restored.'
