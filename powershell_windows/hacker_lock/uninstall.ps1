# Removes Hacker Lock. If it was the idle screensaver, your original screensaver settings come back.
. (Join-Path $PSScriptRoot '..\screensaver_core\install-common.ps1')
Uninstall-Saver -Name 'Hacker Lock' -Exe 'HackerLock'
