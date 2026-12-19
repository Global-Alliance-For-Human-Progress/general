# Removes Charge Lock. If it was the idle screensaver, your original screensaver settings come back.
. (Join-Path $PSScriptRoot '..\screensaver_core\install-common.ps1')
Uninstall-Saver -Name 'Charge Lock' -Exe 'ChargeLock'
