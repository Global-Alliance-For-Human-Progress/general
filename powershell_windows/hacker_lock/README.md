# Hacker Lock

A live screensaver for the world's best hacker: a map that follows one person, or one aircraft, from orbit
down to the street, tracks them for a while and breaks into their phone.

- **The globe.** Display 1 starts on a globe turning slowly (Natural Earth: countries, borders, lakes, 7,000
  cities), lit by the people on it, with a counter of everyone on Earth (8,200,000,000 and counting up). The
  Machine looks at some places, close and from afar, and picks one subject: someone on foot, someone in a car,
  or an aircraft on a long flight.
- **One continuous zoom.** The globe turns to the subject and zooms in until it is nearly flat. Then the flat
  world map fades in at exactly the same scale and the zoom carries on through the map of the world (coasts,
  borders, rivers, built up areas, town names, lines of latitude and longitude), the region, and down to the
  city as a satellite picture and finally the street, about one and a half minutes of camera in all. The
  pictures for the whole zoom are painted ahead of time in a background thread, so nothing is skipped. At the
  end the same zoom runs backwards to the globe.
- **A satellite picture.** The city is painted from the real streets and buildings of OpenStreetMap: roofs with
  shadows, asphalt with kerbs and lane marks, grass and trees, water, place names. Cars and people move on it
  as seen from above and every traffic light is live. 16 real cities (New York, London, Paris, Tokyo, Hong Kong,
  Rio, Dubai, Sydney, Singapore, Berlin, Mexico City, Mumbai, Cape Town, Chicago, Istanbul, Buenos Aires) plus
  the home town, in a shuffled order. An aircraft is shown over the open map with its shadow, trail and the
  way it is going.
- **Tracking and hacking.** The subject is locked on (brackets), tracked, and broken into: a ring fills while
  the phone (or the aircraft's transponder, ACARS and flight systems) is attacked in steps, sometimes refused
  and retried. Then they are classified (irrelevant, relevant, possible victim, possible perpetrator,
  unknown) with a score and what was found, and the camera goes back up. Everything about them is made up.
- **Other displays.** Display 2: population by region, what the Machine controls (counting up), live
  intrusions by city, live graphs (new people and devices, camera queries, face matches, network load,
  threat index), a 24 hour activity heat map and how many were classified as what. Display 3: the target file
  (who is being worked on with their progress, who was classified, a chart by type). The map is never
  repeated on another display.
- **No camera pictures.** They would have to be made up, and real live cameras cannot be used by a
  screensaver.
- **Calm and fast.** The pictures are copied to the screen and only the moving things are drawn per frame
  (about 15 ms). The next city is loaded in the background while the globe turns. The "session locked"
  message stays in the top left corner.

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
