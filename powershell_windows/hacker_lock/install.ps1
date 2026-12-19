# Installs Hacker Lock for the current user:
#   - builds it into %LOCALAPPDATA%\HackerLock
#   - makes it the Windows screensaver, with "On resume, display logon screen" ON
#   - adds a Start Menu shortcut with the hotkey Ctrl+Alt+H that starts it immediately
# Your previous screensaver settings are saved to prev.json so uninstall.ps1 can restore them.
param([int]$IdleSeconds = 600, [string]$Hotkey = 'CTRL+ALT+H')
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
Set-ItemProperty $key 'SCRNSAVE.EXE' (Join-Path $dir 'HackerLock.scr')
Set-ItemProperty $key 'ScreenSaveActive' '1'
Set-ItemProperty $key 'ScreenSaverIsSecure' '1'      # ask for the Windows sign-in on wake
Set-ItemProperty $key 'ScreenSaveTimeOut' "$IdleSeconds"

# Tell Windows now, so no sign-out is needed.
Add-Type -Namespace HL -Name Native -MemberDefinition '[DllImport("user32.dll")] public static extern bool SystemParametersInfo(uint a, uint b, IntPtr c, uint d);'
[HL.Native]::SystemParametersInfo(0x11, 1, [IntPtr]::Zero, 3) | Out-Null                    # screensaver active
[HL.Native]::SystemParametersInfo(0x0F, [uint32]$IdleSeconds, [IntPtr]::Zero, 3) | Out-Null  # timeout

$lnk = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs\Hacker Lock.lnk'
$sh = New-Object -ComObject WScript.Shell
$s = $sh.CreateShortcut($lnk)
$s.TargetPath = Join-Path $dir 'HackerLock.exe'
$s.Arguments = '/lock'
$s.Hotkey = $Hotkey
$s.WindowStyle = 7
$s.Description = 'Start the Hacker Lock screensaver now (it asks for your Windows sign-in on wake)'
$s.Save()
Write-Host "Installed. Press $Hotkey to start it now; it also starts after $IdleSeconds seconds idle."
