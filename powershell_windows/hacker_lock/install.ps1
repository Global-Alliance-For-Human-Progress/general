# Installs Hacker Lock to %LOCALAPPDATA%\HackerLock (hotkey Ctrl+Alt+H) and makes it the idle screensaver
# (-NoIdle to leave the idle slot alone). The lock on wake starts off while testing: set-lock.ps1 on|off
# (or -Lock on|off here). Windows has one screensaver slot, so if Charge Lock holds it, only one of them
# starts by itself when idle; the other still starts from its hotkey.
param([int]$IdleSeconds = 600, [switch]$NoIdle, [ValidateSet('on', 'off', 'keep')][string]$Lock = 'keep')
$ErrorActionPreference = 'Stop'
$name = 'Hacker Lock'; $exeName = 'HackerLock'; $hotkey = 'CTRL+ALT+H'
$dir = Join-Path $env:LOCALAPPDATA $exeName
$key = 'HKCU:\Control Panel\Desktop'
& (Join-Path $PSScriptRoot 'build.ps1') -OutDir $dir

# remember the screensaver settings you had, so uninstalling can put them back
$prevFile = Join-Path $dir 'prev.json'
$cur = Get-ItemProperty $key
$ours = "$($cur.'SCRNSAVE.EXE')" -match '(HackerLock|ChargeLock)\.scr$'
if (-not (Test-Path $prevFile)) {
    $other = Join-Path $env:LOCALAPPDATA 'ChargeLock\prev.json'
    if ($ours -and (Test-Path $other)) { Copy-Item $other $prevFile }
    elseif (-not $ours) {
        @{ 'SCRNSAVE.EXE' = $cur.'SCRNSAVE.EXE'; ScreenSaveActive = $cur.ScreenSaveActive
           ScreenSaverIsSecure = $cur.ScreenSaverIsSecure; ScreenSaveTimeOut = $cur.ScreenSaveTimeOut } |
            ConvertTo-Json | Set-Content $prevFile -Encoding UTF8
    }
}

# the lock switch: off while testing. 'keep' leaves an existing choice alone; with none yet it starts off.
$lockFile = Join-Path $dir 'lock.txt'
if ($Lock -ne 'keep') { Set-Content $lockFile $Lock }
elseif (-not (Test-Path $lockFile)) { Set-Content $lockFile 'off' }
$lockNow = (Get-Content $lockFile -Raw).Trim()

if (-not $NoIdle) {
    Set-ItemProperty $key 'SCRNSAVE.EXE' (Join-Path $dir "$exeName.scr")
    Set-ItemProperty $key 'ScreenSaveActive' '1'
    Set-ItemProperty $key 'ScreenSaveTimeOut' "$IdleSeconds"
    Add-Type -Namespace HL -Name Native -ErrorAction SilentlyContinue -MemberDefinition '[DllImport("user32.dll")] public static extern bool SystemParametersInfo(uint a, uint b, IntPtr c, uint d);'
    [HL.Native]::SystemParametersInfo(0x11, 1, [IntPtr]::Zero, 3) | Out-Null                    # screensaver active
    [HL.Native]::SystemParametersInfo(0x0F, [uint32]$IdleSeconds, [IntPtr]::Zero, 3) | Out-Null  # timeout
}
# Windows' own "lock on wake" follows the switch
Set-ItemProperty $key 'ScreenSaverIsSecure' $(if ($lockNow -eq 'on') { '1' } else { '0' })

# Start Menu shortcut; the hotkey runs the program directly in saver mode.
$sh = New-Object -ComObject WScript.Shell
$s = $sh.CreateShortcut((Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs\$name.lnk"))
$s.TargetPath = Join-Path $dir "$exeName.exe"
$s.Arguments = '/s'
$s.Hotkey = $hotkey
$s.WindowStyle = 7
$s.Description = "Start $name now (Person of Interest in a made up world)"
$s.Save()

Write-Host "Installed $name to $dir. $hotkey starts it now."
if (-not $NoIdle) { Write-Host "It is the idle screensaver (after $IdleSeconds seconds)." } else { Write-Host 'It does not start by itself when idle.' }
Write-Host "Lock on wake: $lockNow (change with set-lock.ps1 on|off)."
