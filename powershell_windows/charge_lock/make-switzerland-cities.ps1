# Downloads the detailed map packs of the big Swiss cities into data-src\<city> (about 8 x 5 km each, around the middle
# of the city), one after the other. Zurich is already there. Run make-switzerland.ps1 afterwards to build the whole country.
$cities = @(
    @{ Name = 'Bern'; Lat = 46.9480; Lon = 7.4474 },
    @{ Name = 'Basel'; Lat = 47.5596; Lon = 7.5886 },
    @{ Name = 'Geneva'; Lat = 46.2044; Lon = 6.1432 },
    @{ Name = 'Lausanne'; Lat = 46.5197; Lon = 6.6323 },
    @{ Name = 'Lucerne'; Lat = 47.0502; Lon = 8.3093 },
    @{ Name = 'St Gallen'; Lat = 47.4245; Lon = 9.3767 },
    @{ Name = 'Winterthur'; Lat = 47.5006; Lon = 8.7240 },
    @{ Name = 'Lugano'; Lat = 46.0037; Lon = 8.9511 }
)
foreach ($c in $cities) {
    $slug = ($c.Name.ToLowerInvariant() -replace '[^a-z0-9]+', '-').Trim('-')
    if (Test-Path (Join-Path $PSScriptRoot "data-src\$slug\meta.txt")) { Write-Host "$($c.Name) is already there"; continue }
    Write-Host "=== $($c.Name)"
    & (Join-Path $PSScriptRoot 'make-city.ps1') -Name $c.Name -Lat $c.Lat -Lon $c.Lon -HalfKm 4.2 -OutRoot (Join-Path $PSScriptRoot 'data-src')
}
