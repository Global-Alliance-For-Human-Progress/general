# Compiles both screensavers with the C# compiler that ships with Windows (no SDK needed).
# They are built from the same sources; the program's name picks the theme:
#   HackerLock  - Person of Interest plus hacking
#   ChargeLock  - Ampeco, Odoo and Chargebee plus Person of Interest plus hacking
# Usage: pwsh -File build.ps1 [-OutDir <folder>]   (default: .\bin)
param([string]$OutDir = (Join-Path $PSScriptRoot 'bin'))
$ErrorActionPreference = 'Stop'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { throw "csc.exe not found at $csc" }
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$sources = 'Program.cs', 'Theme.cs', 'Scenes.cs', 'Swiss.cs', 'Saver.cs' | ForEach-Object { Join-Path $PSScriptRoot $_ }

foreach ($name in 'HackerLock', 'ChargeLock') {
    $exe = Join-Path $OutDir "$name.exe"
    & $csc /nologo /target:winexe /optimize+ /codepage:65001 "/out:$exe" `
        /reference:System.Windows.Forms.dll /reference:System.Drawing.dll $sources
    if ($LASTEXITCODE -ne 0) { throw "Compile of $name failed" }
    # A screensaver is just an exe named .scr. The .exe copy is for the hotkey shortcut, because
    # running a .scr through the shell tacks on its own arguments.
    Copy-Item $exe (Join-Path $OutDir "$name.scr") -Force
    Write-Host "Built $exe and $name.scr"
}
