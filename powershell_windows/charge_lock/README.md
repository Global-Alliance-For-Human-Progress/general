# Charge Lock

A live operations room for electric mobility in a real city (Zurich by default): every electric car on
the road, every train and tram, every charge point, substation and power plant.

- **A real city.** The map is OpenStreetMap: buildings, streets, the railways and tramways, rivers and the
  lake, green areas, place names, and the real charging stations, substations, power lines and power plants.
- **All the electric cars.** Every car drives along the real streets (green). When its battery runs low it
  heads (cyan) for the nearest free charge point, charges (the point turns cyan, with the power and the
  connectors in use) and drives on.
- **Trains and trams.** Every train, tram and underground runs on the real tracks (amber, coral and violet
  lines), with their own names.
- **Power.** Plants are marked with their output; the big ones outside the view (nuclear, hydro) are arrows at
  the edge of the screen with the distance. Power flows along the lines to the substations, with their load.
- **A still overview, then a satellite zoom.** The map sits still. When something fails (a charge point with a
  ground failure, a substation overloaded, a plant tripped, a train stopped on the line) the camera zooms
  in on it like a satellite, a service van is dispatched from the area over the real streets, you watch it
  arrive and repair it, and the camera pulls back out.
- **One map only.** Display 1 shows the map. Other displays show the power grid (generation by source,
  load, frequency, the plants) and the charging network (charge points, live sessions, finished sessions,
  the OCPP stream, faults dealt with), so the map is never repeated.
- **Calm and fast.** The map is painted once and copied to the screen; only the moving things are drawn per
  frame. No rain, no random glitches, the "session locked" message stays in the top left corner.

Hotkey: **Ctrl+Alt+E** starts it now. By default it is also the idle screensaver (after 10 minutes); if
Hacker Lock holds that slot, only one of them can start by itself.

## Other cities

    pwsh -File make-city.ps1 -Name Bern                find the place by name
    pwsh -File make-city.ps1 -Here -Use                the place Windows says you are at now

`make-city.ps1` downloads the map from OpenStreetMap into `city\<name>`; `-Use` makes it the one shown (then run
`install.ps1` again so the map is copied to the installed program). It is the only thing that uses the network,
and only when you run it. The saver itself never connects to anything. Map data (c) OpenStreetMap
contributors, ODbL.

## Files

| File | What it is |
| --- | --- |
| `Program.cs` | Command line modes, the lock on wake, error handling |
| `Saver.cs` | The window, one per display, and the parts every scene shares |
| `MapScene.cs` | Display 1: the map pictures, the satellite camera, the cars, trains, charge points, plants and faults |
| `Dash.cs` | The other displays: power grid and charging network |
| `Sim.cs` | The grid: cars charging, trains, plants and load, faults and the crew |
| `Roads.cs` | The street and rail networks and shortest ways over them |
| `CityData.cs` | Reads the city files |
| `tools\MakeCity.cs`, `make-city.ps1` | Download a city from OpenStreetMap |
| `city\` | The map data (gzipped) |
| `build.ps1`, `install.ps1`, `uninstall.ps1`, `set-lock.ps1` | Build, install (to `%LOCALAPPDATA%\ChargeLock`), remove, and the lock switch |

## Testing without taking over the screen

`ChargeLock.exe /render shot.png 0 20` draws display 1 after 20 seconds of animation into a picture (scene 0 map,
1 power grid, 2 charging network); a fifth argument folder saves a picture every half second, and the word
`time` as that argument writes how long a frame takes. No window is created. `/t` runs the real full-screen
saver for 9 seconds. Errors go to `%LOCALAPPDATA%\ChargeLock\error.log` (and Windows is locked, never left open).

Install: `pwsh -File install.ps1`. The lock on wake starts off while testing (`set-lock.ps1 on` turns it on).
The map is real; the cars' batteries, the plants' output, the faults and everything else on it are made up.
