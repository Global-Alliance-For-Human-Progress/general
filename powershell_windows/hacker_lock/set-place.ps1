# Chooses the place Hacker Lock shows on its map. Without a choice it uses where Windows' location
# service says the computer is (asked at each start), then the country of your Windows region, then Switzerland.
# Everything stays on this computer: the choice is a small file in %LOCALAPPDATA%\LockSavers.
#
#   pwsh -File set-place.ps1 -Name Zurich        a city from the built-in list (biggest match)
#   pwsh -File set-place.ps1 -Lat 47.37 -Lon 8.54
#   pwsh -File set-place.ps1 -Auto               follow Windows' location service again (the default): asks it now
#   pwsh -File set-place.ps1 -Region             stop asking for the location; use the country of your Windows region
#   pwsh -File set-place.ps1 -Clear              forget the choices (back to following the location)
#   pwsh -File set-place.ps1 -Show               say what is set
param([string]$Name, [double]$Lat = [double]::NaN, [double]$Lon = [double]::NaN, [switch]$Auto, [switch]$Region, [switch]$Clear, [switch]$Show)
$ErrorActionPreference = 'Stop'
$shared = Join-Path $env:LOCALAPPDATA 'LockSavers'
$manualFile = Join-Path $shared 'place.txt'
$autoFile = Join-Path $shared 'place.auto.txt'
New-Item -ItemType Directory -Force -Path $shared | Out-Null

if ($Show) {
    foreach ($f in $manualFile, $autoFile) { if (Test-Path $f) { "$(Split-Path $f -Leaf): $((Get-Content $f -TotalCount 1))" } }
    if (-not (Test-Path $manualFile) -and -not (Test-Path $autoFile)) { 'No place set: Windows region, then Switzerland.' }
    return
}
if ($Region) { Set-Content $manualFile 'region'; Remove-Item $autoFile -ErrorAction SilentlyContinue; 'Done: the location is no longer asked for; Hacker Lock uses the country of your Windows region.'; return }
if ($Clear) { Remove-Item $manualFile, $autoFile -ErrorAction SilentlyContinue; 'Cleared.'; return }

if ($Auto) {
    Remove-Item $manualFile -ErrorAction SilentlyContinue
    Add-Type -AssemblyName System.Device
    $w = New-Object System.Device.Location.GeoCoordinateWatcher([System.Device.Location.GeoPositionAccuracy]::Default)
    if ($w.TryStart($false, [TimeSpan]::FromSeconds(10)) -and -not $w.Position.Location.IsUnknown) {
        $l = $w.Position.Location
        Set-Content $autoFile ('{0},{1}' -f $l.Latitude.ToString('0.0000', [Globalization.CultureInfo]::InvariantCulture), $l.Longitude.ToString('0.0000', [Globalization.CultureInfo]::InvariantCulture))
        "Windows says you are at $($l.Latitude), $($l.Longitude). Saved."
    } else {
        'Windows did not give a location (the location service may be off: Settings, Privacy and security, Location).'
        'Hacker Lock will use your Windows region. Use -Name or -Lat and -Lon to choose a place yourself.'
    }
    return
}

if ($Name) {
    $places = Join-Path $PSScriptRoot 'world\places.txt'
    $hit = Get-Content $places | Where-Object { $_.Split('|')[0] -ieq $Name } | Select-Object -First 1
    if (-not $hit) { $hit = Get-Content $places | Where-Object { $_.Split('|')[0] -like "$Name*" } | Select-Object -First 1 }
    if (-not $hit) { throw "No place called '$Name' in the list. Try -Lat and -Lon." }
    $f = $hit.Split('|')
    Set-Content $manualFile ('{0},{1},{2}' -f $f[2], $f[3], $f[0])
    "Place set to $($f[0]) ($($f[1])), $($f[2]), $($f[3])."
    return
}
if (-not [double]::IsNaN($Lat) -and -not [double]::IsNaN($Lon)) {
    Set-Content $manualFile ('{0},{1}' -f $Lat.ToString([Globalization.CultureInfo]::InvariantCulture), $Lon.ToString([Globalization.CultureInfo]::InvariantCulture))
    "Place set to $Lat, $Lon."
    return
}
Get-Help $PSCommandPath | Out-Null
'Give -Name, -Lat and -Lon, -Auto, -Clear or -Show.'
