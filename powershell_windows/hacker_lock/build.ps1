# Builds Hacker Lock with the C# compiler that ships with Windows (no SDK needed).
# Usage: pwsh -File build.ps1 [-OutDir <folder>]
param([string]$OutDir = (Join-Path $PSScriptRoot 'bin'))
$ErrorActionPreference = 'Stop'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { throw "csc.exe not found at $csc" }
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$sources = 'Program.cs', 'Saver.cs', 'City.cs', 'RealCity.cs', 'Intel.cs', 'World.cs', 'Ops.cs', 'SiteGen.cs' | ForEach-Object { Join-Path $PSScriptRoot $_ }
$exe = Join-Path $OutDir 'HackerLock.exe'
& $csc /nologo /target:winexe /optimize+ /codepage:65001 "/out:$exe" /reference:System.Windows.Forms.dll /reference:System.Drawing.dll $sources
if ($LASTEXITCODE -ne 0) { throw 'Compile of HackerLock failed' }
# A screensaver is just an exe named .scr. The .exe copy is for the hotkey shortcut, because running a
# .scr through the shell tacks on its own arguments.
Copy-Item $exe (Join-Path $OutDir 'HackerLock.scr') -Force
# the map of the city goes beside the program
$dest = Join-Path $OutDir 'city'
if (Test-Path $dest) { Remove-Item $dest -Recurse -Force }
Copy-Item (Join-Path $PSScriptRoot 'city') $dest -Recurse -Force
# the coastlines for the view of the world
$wdest = Join-Path $OutDir 'world'
if (Test-Path $wdest) { Remove-Item $wdest -Recurse -Force }
Copy-Item (Join-Path $PSScriptRoot 'world') $wdest -Recurse -Force
Write-Host "Built $exe and HackerLock.scr"
