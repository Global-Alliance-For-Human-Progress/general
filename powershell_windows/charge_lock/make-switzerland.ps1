# Builds the map of the whole of Switzerland for Charge Lock (city\switzerland): the nation wide roads, lakes, rivers,
# towns and every charging station from OpenStreetMap, and the detailed packs of the big cities (data-src\<city>, made by
# make-switzerland-cities.ps1) merged in. A run that stopped half way carries on where it was.
#
#   pwsh -File make-switzerland.ps1            download what is missing and merge
#   pwsh -File make-switzerland.ps1 -Mode merge         only merge what is already downloaded
param([ValidateSet('all', 'download', 'merge')][string]$Mode = 'all')
$ErrorActionPreference = 'Stop'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$tool = Join-Path $env:TEMP ("MakeCountry_" + $Mode + "_" + $env:CH_ROWS + ".exe")
& $csc /nologo /optimize+ /codepage:65001 "/out:$tool" /reference:System.Web.Extensions.dll (Join-Path $PSScriptRoot 'tools\MakeCountry.cs')
if ($LASTEXITCODE -ne 0) { throw 'Compile of MakeCountry failed' }
& $tool (Join-Path $PSScriptRoot 'data-src') (Join-Path $PSScriptRoot 'city\switzerland') $Mode
if ($LASTEXITCODE -ne 0) { throw 'MakeCountry failed' }
