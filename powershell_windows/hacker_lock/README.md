# Hacker Lock

A live screensaver for the world's best hacker: a hacker map that follows one person, or one aircraft, from
orbit down to the street, tracks them for a while and breaks into their phone.

- **One look.** The globe, the flat world map and the city are all the same dark blue and teal: the same sea, land,
  borders, graticule and glowing cities, so zooming from one to the next never changes the colours.
- **The globe.** Display 1 starts on a globe turning slowly (Natural Earth: countries, borders, lakes, 7,000
  cities) with a counter of everyone on Earth. The count runs on with the clock (about 2.2 more people a second
  from 8,250,000,000 at the start of 2026), so it is never the same number twice, and so are the other big
  counters. The Machine looks at some places, close and from afar, and picks one subject: someone on foot, someone
  in a car, or an aircraft on a long flight.
- **One continuous zoom.** The globe turns to the subject and zooms in until it is nearly flat. Then the flat
  world map fades in at exactly the same scale and the zoom carries on through the map of the world, the region,
  the city and right down to the street (about 0.15 to 0.2 metres a pixel on foot). All the pictures for the zoom
  are painted ahead of time in a background thread, so nothing is skipped, and at the end the zoom runs backwards.
- **Busy skies and busy streets.** Over the world: 34 satellites on their orbits with ground tracks and imaging
  footprints, hundreds of aircraft on their routes with callsign, flight level and heading, military aircraft in
  red boxes with their data, ships, bases with their radars and warning zones (air bases, naval bases and
  listening posts), data tunnels between cities with packets running along them, and a live list of what the
  Machine is breaking into (routers, air traffic radar, SCADA, CCTV hubs). In the city: thousands of cars and
  people (more than half in the middle of the city), every house a device, every traffic light live.
- **Tracking and hacking.** The subject is locked on, a satellite beam comes down on them, a terminal runs
  commands and hex dumps, and a ring fills while their phone (or the aircraft's transponder, ACARS and flight
  systems) is attacked in steps, sometimes refused and retried. Then they are classified (irrelevant, relevant,
  possible victim, possible perpetrator, unknown) with a score and what was found. Everything about them is made up.
- **Other displays.** Display 2: population by region, what the Machine controls (also running on the clock), live
  intrusions by city, live graphs, a 24 hour activity heat map and how many were classified as what. Display 3:
  the target file (who is being worked on with their progress, who was classified, a chart by type). The map is
  never repeated on another display.
- **No camera pictures.** They would have to be made up, and real live cameras cannot be used by a screensaver.
- **Calm and fast.** The pictures are copied to the screen and only the moving things are drawn per frame
  (about 15 ms). The next city is loaded in the background while the globe turns. The "session locked" message
  stays in the top left corner.

Hotkey: **Ctrl+Alt+H** starts it now. By default it is also the idle screensaver (after 10 minutes).

## Adding cities

Every folder in `city\` that has a `meta.txt` is a place the Machine can pick.

    pwsh -File make-city.ps1 -Name Gex                 find the place by name
    pwsh -File make-city.ps1 -Here -Use                the place Windows says you are at now
    pwsh -File make-city.ps1 -Name Zurich -HalfKm 4 -Use

`make-city.ps1` downloads the map from OpenStreetMap into `city\<name>`; `-Use` makes it the one shown (then
run `install.ps1` again so the map is copied to the installed program). It is the only thing that uses the
network, and only when you run it: the place name goes to nominatim.openstreetmap.org and the area to
overpass-api.de. The saver itself never connects to anything. Map data (c) OpenStreetMap contributors, ODbL.

## Files

| File | What it is |
| --- | --- |
| `Program.cs` | Command line modes, the lock on wake, error handling |
| `Saver.cs` | The window, one per display, and the parts every scene shares |
| `WorldScene.cs`, `GlobeRender.cs` | Display 1: the globe, choosing the subject, and the fade from the globe to the flat map and back |
| `WorldSim.cs`, `WorldData.cs` | The world: population, live graphs, pings; Natural Earth data |
| `SatScene.cs` | The flat map from the world down to the street: the painted pictures, the zoom, the people, cars and aircraft, the target card |
| `Targets.cs` | The subject: detect, track, break into, classify |
| `Overlay.cs` | What moves over the world: satellites, aircraft, military tracks, ships, bases, data tunnels and the intrusion list |
| `Dash.cs` | The other displays: registry and subject file |
| `Sim.cs` | The watch: devices moving on the streets, relevance, threats, assets, what the Machine says |
| `Roads.cs` | The street network: where a car can drive, a person walk, and the shortest way between two places |
| `CityData.cs` | Reads the city files |
| `tools\MakeCity.cs`, `make-city.ps1` | Download a city from OpenStreetMap |
| `world\`, `city\` | The world map data and the home town map data (gzipped) |
| `build.ps1`, `install.ps1`, `uninstall.ps1`, `set-lock.ps1` | Build, install (to `%LOCALAPPDATA%\HackerLock`), remove, and the lock switch |

## Testing without taking over the screen

`HackerLock.exe /render shot.png 0 20` draws display 1 after 20 seconds of animation into a picture (scene
0 world, 1 registry, 2 subject file, 3 the home town); a fifth argument folder saves a picture every half second, and the word
`time` as that argument writes how long a frame takes. No window is created, so it never appears on screen.
`/t` runs the real full-screen saver for 9 seconds. Errors go to `%LOCALAPPDATA%\HackerLock\error.log`
(and Windows is locked, never left open).

Install: `pwsh -File install.ps1`. The lock on wake starts off while testing (`set-lock.ps1 on` turns it on).
The map is real; the devices, threats and everything else on it are made up.
