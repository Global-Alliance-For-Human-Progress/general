# Gets the map of a city for Charge Lock from OpenStreetMap: buildings, streets, rivers and lakes,
# green areas, place names and electric car charging stations. Zurich is already included; run this to get another
# place, or the place you are at now.
#
#   pwsh -File make-city.ps1 -Name Zurich              find the place by name
#   pwsh -File make-city.ps1 -Here                    the place Windows says you are at now
#   pwsh -File make-city.ps1 -Lat 47.37 -Lon 8.54 -Name Zurich
#   add -HalfKm 6 to choose the size of the view yourself (half its width in km); without it a big
#   city gets a city-sized view and a small town is zoomed out until a couple of towns are in it
#   add -Use to make Charge Lock show it from now on (it is rebuilt and reinstalled by install.ps1)
#
# This is the only thing that uses the network, and only when you run it: the place name goes to
# nominatim.openstreetmap.org and the area to overpass-api.de. The saver itself never connects to anything.
param([string]$Name, [double]$Lat = [double]::NaN, [double]$Lon = [double]::NaN, [switch]$Here, [double]$HalfKm = 0, [switch]$Use, [string]$OutRoot)
$ErrorActionPreference = 'Stop'
$ci = [Globalization.CultureInfo]::InvariantCulture
if ($Here) {
    Add-Type -AssemblyName System.Device
    $w = New-Object System.Device.Location.GeoCoordinateWatcher([System.Device.Location.GeoPositionAccuracy]::Default)
    if (-not ($w.TryStart($false, [TimeSpan]::FromSeconds(10)))) { throw 'Windows location service is not available (Settings, Privacy and security, Location).' }
    for ($i = 0; $i -lt 40 -and $w.Position.Location.IsUnknown; $i++) { Start-Sleep -Milliseconds 500 }
    $l = $w.Position.Location
    if ($l.IsUnknown) { throw 'Windows did not give a location. Use -Name or -Lat and -Lon.' }
    $Lat = $l.Latitude; $Lon = $l.Longitude
    if (-not $Name) { $Name = 'here' }
}
if ([double]::IsNaN($Lat) -or [double]::IsNaN($Lon)) {
    if (-not $Name) { throw 'Give -Name, -Here, or -Lat and -Lon.' }
    $hit = Invoke-RestMethod -Uri ('https://nominatim.openstreetmap.org/search?format=json&limit=1&q=' + [Uri]::EscapeDataString($Name)) -UserAgent 'city-screensaver-data/1.0'
    if (-not $hit) { throw "No place called '$Name' found." }
    $Lat = [double]::Parse($hit[0].lat, $ci); $Lon = [double]::Parse($hit[0].lon, $ci)
    Write-Host "Found $($hit[0].display_name)"
}
$slug = ($Name.ToLowerInvariant() -replace '[^a-z0-9]+', '-').Trim('-')
$out = if ($OutRoot) { Join-Path $OutRoot $slug } else { Join-Path $PSScriptRoot "city\$slug" }

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$tool = Join-Path $env:TEMP 'MakeCity.exe'
& $csc /nologo /optimize+ /codepage:65001 "/out:$tool" /reference:System.Web.Extensions.dll (Join-Path $PSScriptRoot 'tools\MakeCity.cs')
if ($LASTEXITCODE -ne 0) { throw 'Compile of MakeCity failed' }
& $tool $out $Name $Lat.ToString($ci) $Lon.ToString($ci) $HalfKm.ToString($ci)
if ($LASTEXITCODE -ne 0) { throw 'MakeCity failed' }

if ($Use) {
    $dir = Join-Path $env:LOCALAPPDATA 'ChargeLock'
    New-Item -ItemType Directory -Force -Path $dir | Out-Null
    Set-Content (Join-Path $dir 'city.txt') $slug
    Write-Host "Charge Lock will show $slug. Run install.ps1 to copy the map to the installed program."
}
Write-Host "Saved to $out"
