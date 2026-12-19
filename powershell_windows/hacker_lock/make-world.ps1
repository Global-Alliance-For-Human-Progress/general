# Rebuilds the map data in hacker_lock\world from Natural Earth (public domain). You only need this to
# refresh the data: the generated files are checked in. Downloads about 170 MB the first time.
# Usage: pwsh -File make-world.ps1
$ErrorActionPreference = 'Stop'
$work = Join-Path ([IO.Path]::GetTempPath()) 'hl-world'
New-Item -ItemType Directory -Force -Path $work | Out-Null
$base = 'https://raw.githubusercontent.com/nvkelso/natural-earth-vector/master/geojson'
foreach ($f in 'ne_10m_admin_0_countries', 'ne_10m_lakes', 'ne_10m_roads', 'ne_10m_railroads', 'ne_10m_rivers_lake_centerlines',
               'ne_10m_urban_areas', 'ne_10m_admin_1_states_provinces_lines', 'ne_10m_airports', 'ne_10m_ports', 'ne_10m_populated_places_simple') {
    $file = Join-Path $work "$f.geojson"
    if (-not (Test-Path $file)) { Invoke-WebRequest "$base/$f.geojson" -OutFile $file }
}
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$exe = Join-Path $work 'MakeWorld.exe'
& $csc /nologo /out:$exe /reference:System.Web.Extensions.dll (Join-Path $PSScriptRoot 'tools\MakeWorld.cs')
if ($LASTEXITCODE -ne 0) { throw 'Compile of MakeWorld failed' }
& $exe $work (Join-Path $PSScriptRoot 'world')
