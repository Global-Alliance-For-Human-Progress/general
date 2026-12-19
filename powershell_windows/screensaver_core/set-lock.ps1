# Switches the lock on wake on or off for both screensavers without rebuilding:
#   pwsh -File set-lock.ps1 on   |   pwsh -File set-lock.ps1 off
#   off: waking Hacker Lock / Charge Lock just closes it (use this while testing)
#   on:  waking it locks Windows, the same lock as Win+L, so the sign-in is always asked for
param([Parameter(Mandatory = $true)][ValidateSet('on', 'off')][string]$State)
$ErrorActionPreference = 'Stop'
$dir = Join-Path $env:LOCALAPPDATA 'LockSavers'
New-Item -ItemType Directory -Force -Path $dir | Out-Null
Set-Content (Join-Path $dir 'lock.txt') $State
Set-ItemProperty 'HKCU:\Control Panel\Desktop' 'ScreenSaverIsSecure' $(if ($State -eq 'on') { '1' } else { '0' })
Write-Host "Lock on wake is now $State."
