# Installs both screensavers for the current user:
#   Hacker Lock  - Person of Interest plus hacking         (hotkey Ctrl+Alt+H)
#   Charge Lock  - Ampeco, Odoo and Chargebee plus Person of Interest plus hacking (hotkey Ctrl+Alt+E)
# Both are built into %LOCALAPPDATA%\HackerLock. Windows has one screensaver slot, so -Active
# picks which one starts by itself after the idle time (poi = Hacker Lock, ev = Charge Lock). The
# hotkeys start their own screensaver straight away, whichever one is active.
# With the lock on, either one locks Windows (the same lock as Win+L) the moment it is woken.
# Your previous screensaver settings are saved to prev.json so uninstall.ps1 can restore them.
# Examples:  pwsh -File install.ps1            (Hacker Lock is the idle screensaver)
#            pwsh -File install.ps1 -Active ev (Charge Lock is the idle screensaver)
# -Lock off (the default while testing): waking the screensaver just closes it, no lock.
# -Lock on: waking it locks Windows (same as Win+L), so your sign-in is asked for. Switch later with
# set-lock.ps1 on|off, no rebuild needed.
param(
    [int]$IdleSeconds = 600,
    [ValidateSet('poi', 'ev')][string]$Active = 'poi',
    [ValidateSet('on', 'off')][string]$Lock = 'off'
)
$ErrorActionPreference = 'Stop'
$dir = Join-Path $env:LOCALAPPDATA 'HackerLock'
& (Join-Path $PSScriptRoot 'build.ps1') -OutDir $dir

$key = 'HKCU:\Control Panel\Desktop'
$prevFile = Join-Path $dir 'prev.json'
if (-not (Test-Path $prevFile)) {
    $cur = Get-ItemProperty $key
    @{ 'SCRNSAVE.EXE' = $cur.'SCRNSAVE.EXE'; ScreenSaveActive = $cur.ScreenSaveActive
       ScreenSaverIsSecure = $cur.ScreenSaverIsSecure; ScreenSaveTimeOut = $cur.ScreenSaveTimeOut } |
        ConvertTo-Json | Set-Content $prevFile -Encoding UTF8
}
$activeName = if ($Active -eq 'ev') { 'ChargeLock' } else { 'HackerLock' }
Set-ItemProperty $key 'SCRNSAVE.EXE' (Join-Path $dir "$activeName.scr")
Set-ItemProperty $key 'ScreenSaveActive' '1'
Set-ItemProperty $key 'ScreenSaverIsSecure' $(if ($Lock -eq 'on') { '1' } else { '0' })   # Windows' own lock on wake follows the switch
Set-Content (Join-Path $dir 'lock.txt') $Lock
Set-ItemProperty $key 'ScreenSaveTimeOut' "$IdleSeconds"

# Tell Windows now, so no sign-out is needed.
Add-Type -Namespace HL -Name Native -MemberDefinition '[DllImport("user32.dll")] public static extern bool SystemParametersInfo(uint a, uint b, IntPtr c, uint d);'
[HL.Native]::SystemParametersInfo(0x11, 1, [IntPtr]::Zero, 3) | Out-Null                    # screensaver active
[HL.Native]::SystemParametersInfo(0x0F, [uint32]$IdleSeconds, [IntPtr]::Zero, 3) | Out-Null  # timeout

# One Start Menu shortcut per screensaver; the hotkey runs the program directly in saver mode.
$sh = New-Object -ComObject WScript.Shell
foreach ($item in @(
    @{ Name = 'Hacker Lock'; Exe = 'HackerLock.exe'; Hotkey = 'CTRL+ALT+H'; Text = 'Person of Interest plus hacking' },
    @{ Name = 'Charge Lock'; Exe = 'ChargeLock.exe'; Hotkey = 'CTRL+ALT+E'; Text = 'Ampeco, Odoo and Chargebee plus Person of Interest plus hacking' })) {
    $s = $sh.CreateShortcut((Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs\$($item.Name).lnk"))
    $s.TargetPath = Join-Path $dir $item.Exe
    $s.Arguments = '/s'
    $s.Hotkey = $item.Hotkey
    $s.WindowStyle = 7
    $s.Description = "Start $($item.Name) now ($($item.Text))"
    $s.Save()
}
Write-Host "Installed. Ctrl+Alt+H starts Hacker Lock, Ctrl+Alt+E starts Charge Lock."
Write-Host "Idle screensaver: $activeName, after $IdleSeconds seconds."
Write-Host "Lock on wake: $Lock (change with set-lock.ps1 on|off)."
