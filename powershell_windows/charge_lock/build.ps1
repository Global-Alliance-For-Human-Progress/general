# Builds Charge Lock (Ampeco, Odoo and Chargebee plus Person of Interest plus hacking).
# Usage: pwsh -File build.ps1 [-OutDir <folder>]
param([string]$OutDir = (Join-Path $PSScriptRoot 'bin'))
. (Join-Path $PSScriptRoot '..\screensaver_core\build-common.ps1')
Build-Saver -Name 'ChargeLock' -AppDir $PSScriptRoot -AppFiles 'ThemeEv.cs', 'Swiss.cs', 'SaverMap.cs' -OutDir $OutDir
