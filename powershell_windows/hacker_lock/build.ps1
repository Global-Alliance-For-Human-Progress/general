# Builds Hacker Lock (Person of Interest plus hacking). Usage: pwsh -File build.ps1 [-OutDir <folder>]
param([string]$OutDir = (Join-Path $PSScriptRoot 'bin'))
. (Join-Path $PSScriptRoot '..\screensaver_core\build-common.ps1')
Build-Saver -Name 'HackerLock' -AppDir $PSScriptRoot -AppFiles 'ThemePoi.cs', 'WorldMap.cs', 'SaverWatch.cs' -OutDir $OutDir -DataDir (Join-Path $PSScriptRoot 'world')
