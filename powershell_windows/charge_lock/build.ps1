# Builds Charge Lock with the C# compiler that ships with Windows (no SDK needed).
# Usage: pwsh -File build.ps1 [-OutDir <folder>]
param([string]$OutDir = (Join-Path $PSScriptRoot 'bin'))
$ErrorActionPreference = 'Stop'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { throw "csc.exe not found at $csc" }
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$sources = 'Program.cs', 'Saver.cs', 'CityData.cs', 'Roads.cs', 'Series.cs', 'Sim.cs', 'Stats.cs', 'Charts.cs', 'Dash.cs', 'MapScene.cs', 'MapHub.cs', 'MapAlerts.cs', 'MapOps.cs', 'Traffic.cs', 'Loader.cs', 'MapPaint.cs', 'Lots.cs', 'Art.cs', 'Hud.cs', 'Ops.cs', 'MapDeck.cs', 'Wall.cs' | ForEach-Object { Join-Path $PSScriptRoot $_ }
$exe = Join-Path $OutDir 'ChargeLock.exe'
& $csc /nologo /target:winexe /optimize+ /codepage:65001 "/out:$exe" /reference:System.Windows.Forms.dll /reference:System.Drawing.dll $sources
if ($LASTEXITCODE -ne 0) { throw 'Compile of ChargeLock failed' }
# A screensaver is just an exe named .scr. The .exe copy is for the hotkey shortcut, because running a
# .scr through the shell tacks on its own arguments.
Copy-Item $exe (Join-Path $OutDir 'ChargeLock.scr') -Force
# the city maps go beside the program
$dest = Join-Path $OutDir 'city'
if (Test-Path $dest) { Remove-Item $dest -Recurse -Force }
Copy-Item (Join-Path $PSScriptRoot 'city') $dest -Recurse -Force
Write-Host "Built $exe and ChargeLock.scr"
