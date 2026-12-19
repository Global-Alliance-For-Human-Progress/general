# Installs Charge Lock (hotkey Ctrl+Alt+E). It does not take the idle screensaver slot unless you
# pass -AsScreensaver (Windows has one slot; Hacker Lock holds it by default). The lock on wake
# follows the shared switch, which starts off while testing (screensaver_core\set-lock.ps1 on|off).
param([int]$IdleSeconds = 600, [switch]$AsScreensaver, [ValidateSet('on', 'off', 'keep')][string]$Lock = 'keep')
. (Join-Path $PSScriptRoot '..\screensaver_core\install-common.ps1')
Install-Saver -Name 'Charge Lock' -Exe 'ChargeLock' -Hotkey 'CTRL+ALT+E' -Text 'Ampeco, Odoo and Chargebee plus Person of Interest plus hacking' `
    -AppDir $PSScriptRoot -IdleSeconds $IdleSeconds -SetIdle ([bool]$AsScreensaver) -Lock $Lock
