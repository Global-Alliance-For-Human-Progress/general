# Installs Hacker Lock (hotkey Ctrl+Alt+H) and makes it the idle screensaver (-NoIdle to leave the
# idle slot alone). The lock on wake follows the shared switch, which starts off while testing
# (screensaver_core\set-lock.ps1 on|off; -Lock on|off here sets it too).
param([int]$IdleSeconds = 600, [switch]$NoIdle, [ValidateSet('on', 'off', 'keep')][string]$Lock = 'keep')
. (Join-Path $PSScriptRoot '..\screensaver_core\install-common.ps1')
Install-Saver -Name 'Hacker Lock' -Exe 'HackerLock' -Hotkey 'CTRL+ALT+H' -Text 'Person of Interest plus hacking' `
    -AppDir $PSScriptRoot -IdleSeconds $IdleSeconds -SetIdle (-not $NoIdle) -Lock $Lock
