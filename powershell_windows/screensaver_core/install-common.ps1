# Shared install and uninstall steps for the screensavers. Dot-source this, then call
# Install-Saver or Uninstall-Saver from a screensaver's own install.ps1 / uninstall.ps1.
#
# Windows has one screensaver slot, so only one saver can start by itself after the idle time;
# the others still start from their hotkey. Settings shared by all savers live in
# %LOCALAPPDATA%\LockSavers: lock.txt (the lock switch), prev.json (your original screensaver
# settings, so uninstalling can put them back) and error.log.

$script:Shared = Join-Path $env:LOCALAPPDATA 'LockSavers'
$script:Key = 'HKCU:\Control Panel\Desktop'

function Install-Saver {
    param(
        [Parameter(Mandatory = $true)][string]$Name,      # "Hacker Lock"
        [Parameter(Mandatory = $true)][string]$Exe,       # HackerLock (also the install folder name)
        [Parameter(Mandatory = $true)][string]$Hotkey,    # CTRL+ALT+H
        [Parameter(Mandatory = $true)][string]$Text,      # one line saying what it is
        [Parameter(Mandatory = $true)][string]$AppDir,    # the saver's source folder (has build.ps1)
        [int]$IdleSeconds = 600,
        [bool]$SetIdle = $false,                          # take the idle screensaver slot
        [string]$Lock = 'keep'                            # on | off | keep
    )
    $ErrorActionPreference = 'Stop'
    $dir = Join-Path $env:LOCALAPPDATA $Exe
    & (Join-Path $AppDir 'build.ps1') -OutDir $dir

    New-Item -ItemType Directory -Force -Path $script:Shared | Out-Null
    # carry over settings from the old single-folder install, once
    $old = Join-Path $env:LOCALAPPDATA 'HackerLock'
    foreach ($f in 'prev.json', 'lock.txt') {
        $oldFile = Join-Path $old $f
        if ((Test-Path $oldFile) -and -not (Test-Path (Join-Path $script:Shared $f))) { Copy-Item $oldFile (Join-Path $script:Shared $f) }
        if (Test-Path $oldFile) { Remove-Item $oldFile -Force }
    }
    $prevFile = Join-Path $script:Shared 'prev.json'
    if (-not (Test-Path $prevFile)) {
        $cur = Get-ItemProperty $script:Key
        @{ 'SCRNSAVE.EXE' = $cur.'SCRNSAVE.EXE'; ScreenSaveActive = $cur.ScreenSaveActive
           ScreenSaverIsSecure = $cur.ScreenSaverIsSecure; ScreenSaveTimeOut = $cur.ScreenSaveTimeOut } |
            ConvertTo-Json | Set-Content $prevFile -Encoding UTF8
    }

    # The lock switch: off while testing. 'keep' leaves an existing choice alone; with none yet it starts off.
    $lockFile = Join-Path $script:Shared 'lock.txt'
    if ($Lock -ne 'keep') { Set-Content $lockFile $Lock }
    elseif (-not (Test-Path $lockFile)) { Set-Content $lockFile 'off' }
    $lockNow = (Get-Content $lockFile -Raw).Trim()

    if ($SetIdle) {
        Set-ItemProperty $script:Key 'SCRNSAVE.EXE' (Join-Path $dir "$Exe.scr")
        Set-ItemProperty $script:Key 'ScreenSaveActive' '1'
        Set-ItemProperty $script:Key 'ScreenSaveTimeOut' "$IdleSeconds"
    }
    # Windows' own "lock on wake" follows the switch, whichever saver is active
    Set-ItemProperty $script:Key 'ScreenSaverIsSecure' $(if ($lockNow -eq 'on') { '1' } else { '0' })
    if ($SetIdle) {
        Add-Type -Namespace HL -Name Native -ErrorAction SilentlyContinue -MemberDefinition '[DllImport("user32.dll")] public static extern bool SystemParametersInfo(uint a, uint b, IntPtr c, uint d);'
        [HL.Native]::SystemParametersInfo(0x11, 1, [IntPtr]::Zero, 3) | Out-Null                    # screensaver active
        [HL.Native]::SystemParametersInfo(0x0F, [uint32]$IdleSeconds, [IntPtr]::Zero, 3) | Out-Null  # timeout
    }

    # Start Menu shortcut; the hotkey runs the program directly in saver mode.
    $sh = New-Object -ComObject WScript.Shell
    $s = $sh.CreateShortcut((Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs\$Name.lnk"))
    $s.TargetPath = Join-Path $dir "$Exe.exe"
    $s.Arguments = '/s'
    $s.Hotkey = $Hotkey
    $s.WindowStyle = 7
    $s.Description = "Start $Name now ($Text)"
    $s.Save()

    Write-Host "Installed $Name to $dir. $Hotkey starts it now."
    if ($SetIdle) { Write-Host "It is the idle screensaver (after $IdleSeconds seconds)." } else { Write-Host 'It does not start by itself when idle (another saver, or none, holds that slot).' }
    Write-Host "Lock on wake: $lockNow (change with screensaver_core\set-lock.ps1 on|off)."
}

function Uninstall-Saver {
    param(
        [Parameter(Mandatory = $true)][string]$Name,
        [Parameter(Mandatory = $true)][string]$Exe
    )
    $ErrorActionPreference = 'Stop'
    $dir = Join-Path $env:LOCALAPPDATA $Exe
    $current = (Get-ItemProperty $script:Key).'SCRNSAVE.EXE'
    $prevFile = Join-Path $script:Shared 'prev.json'
    if ($current -eq (Join-Path $dir "$Exe.scr")) {
        # this saver held the idle slot: put the original settings back
        if (Test-Path $prevFile) {
            $prev = Get-Content $prevFile -Raw | ConvertFrom-Json
            foreach ($n in 'SCRNSAVE.EXE', 'ScreenSaveActive', 'ScreenSaverIsSecure', 'ScreenSaveTimeOut') {
                if ($null -ne $prev.$n -and "$($prev.$n)" -ne '') { Set-ItemProperty $script:Key $n "$($prev.$n)" }
                else { Remove-ItemProperty $script:Key $n -ErrorAction SilentlyContinue }
            }
        } else {
            Remove-ItemProperty $script:Key 'SCRNSAVE.EXE' -ErrorAction SilentlyContinue
            Set-ItemProperty $script:Key 'ScreenSaverIsSecure' '0'
        }
    }
    Remove-Item (Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs\$Name.lnk") -ErrorAction SilentlyContinue
    Remove-Item $dir -Recurse -Force -ErrorAction SilentlyContinue
    # the last one out removes the shared settings
    $left = @('HackerLock', 'ChargeLock') | Where-Object { Test-Path (Join-Path $env:LOCALAPPDATA $_) }
    if (-not $left) { Remove-Item $script:Shared -Recurse -Force -ErrorAction SilentlyContinue }
    Write-Host "$Name removed."
}
