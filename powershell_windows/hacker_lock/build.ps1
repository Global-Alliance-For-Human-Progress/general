# Builds Hacker Lock with the C# compiler that ships with Windows (no SDK needed).
# Usage: pwsh -File build.ps1 [-OutDir <folder>]
param([string]$OutDir = (Join-Path $PSScriptRoot 'bin'))
$ErrorActionPreference = 'Stop'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { throw "csc.exe not found at $csc" }
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$sources = 'Program.cs', 'Saver.cs', 'CityData.cs', 'CityGen.cs', 'Roads.cs', 'Sim.cs', 'WorldData.cs', 'WorldSim.cs', 'WorldScene.cs', 'SatScene.cs', 'Targets.cs', 'Overlay.cs', 'Eye.cs', 'GlobeRender.cs', 'Dash.cs', 'Terrain.cs', 'TerrainRaster.cs', 'MapPaint.cs' | ForEach-Object { Join-Path $PSScriptRoot $_ }
$exe = Join-Path $OutDir 'HackerLock.exe'
& $csc /nologo /target:winexe /optimize+ /codepage:65001 "/out:$exe" /reference:System.Windows.Forms.dll /reference:System.Drawing.dll $sources
if ($LASTEXITCODE -ne 0) { throw 'Compile of HackerLock failed' }
# A screensaver is just an exe named .scr. The .exe copy is for the hotkey shortcut, because running a
# .scr through the shell tacks on its own arguments.
Copy-Item $exe (Join-Path $OutDir 'HackerLock.scr') -Force
Write-Host "Built $exe and HackerLock.scr"
