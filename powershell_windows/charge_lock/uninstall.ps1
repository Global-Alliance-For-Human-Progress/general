# Removes Charge Lock. If it was the idle screensaver, your original screensaver settings come back.
$ErrorActionPreference = 'Stop'
$name = 'Charge Lock'; $exeName = 'ChargeLock'
$dir = Join-Path $env:LOCALAPPDATA $exeName
$key = 'HKCU:\Control Panel\Desktop'
$current = (Get-ItemProperty $key).'SCRNSAVE.EXE'
$prevFile = Join-Path $dir 'prev.json'
if ($current -eq (Join-Path $dir "$exeName.scr")) {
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
}
Remove-Item (Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs\$name.lnk") -ErrorAction SilentlyContinue
Remove-Item $dir -Recurse -Force -ErrorAction SilentlyContinue
Write-Host "$name removed."
