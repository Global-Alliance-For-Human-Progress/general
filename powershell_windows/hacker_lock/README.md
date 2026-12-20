# Hacker Lock

A live screensaver in the style of Person of Interest. You are the analyst: the Machine tracks every
single electronic device in a real city (Cessy, next to Geneva, by default), picks out the threats, and
you watch the response live.

- **A real city.** The map is OpenStreetMap: every building, street, railway, river and lake, green
  areas, place names and the CCTV cameras (24,000 buildings for Cessy, Gex and Divonne). A small town is
  zoomed out until a couple of towns are in the picture; a big city fills the screen with the city itself.
- **Every device.** Every house is a device (a dot on the building), every moving car (yellow) and every
  phone on a walking person (green) is tracked and moves along the real streets. Devices ping, some are
  flagged relevant (yellow brackets and their number), the Machine analyses them continuously.
- **God's eye, with a Person of Interest focus.** About 180 cameras (the ones OpenStreetMap knows of and many
  more the Machine has tapped into) cover the town. The Machine sweeps them looking for one number ("LOCATING
  VEHICLE 3282, scanning cameras 6 / 15", each camera lighting up as it is scanned) until a face or a plate matches,
  then tracks it: a trail of where it has been, a line from the camera that sees it, and every sighting (camera,
  street, match percentage) in the feed and on the case file display. The registry display lists the numbers that
  matter right now with where they were last seen, and forecasts violent events by area. The total of devices
  moves as devices join and drop off, and the feed comes in bursts with quiet spells between.
- **A still overview, then a satellite zoom.** The map sits still while the Machine watches. When a threat
  comes up (a hostage situation in a house, a kidnapping in a car, an assassination attempt on a phone) the
  camera zooms in on it like a satellite, so you only see that part of the map: the buildings, the real
  street name ("ON CHEMIN DE LA NOYELLE, GEX"), the devices around it. Assets (cars of the area) are
  dispatched to it over the street network and you watch them arrive, the net closes, the threat is
  neutralised (or recruited as an asset) and the camera pulls back out to the overview. Then it is quiet
  for a few seconds until the next one.
- **One map only.** Display 1 shows the map. Other displays show the device registry (totals, kinds,
  who matters, pings per second, a live device stream) and the case file (the current threat, the ones
  resolved, the feed), so the map is never repeated.
- **Calm and fast.** The map is painted once and copied to the screen; only the moving things are drawn
  per frame (about 6 ms a frame). No rain, no random glitches, the "session locked" message stays in the
  top left corner.

Hotkey: **Ctrl+Alt+H** starts it now. By default it is also the idle screensaver (after 10 minutes).

## Other cities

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
| `MapScene.cs` | Display 1: the map pictures, the satellite camera, the devices and the threat on the map |
| `Dash.cs` | The other displays: device registry and case file |
| `Sim.cs` | The watch: devices moving on the streets, relevance, threats, assets, what the Machine says |
| `Roads.cs` | The street network: where a car can drive, a person walk, and the shortest way between two places |
| `CityData.cs` | Reads the city files |
| `tools\MakeCity.cs`, `make-city.ps1` | Download a city from OpenStreetMap |
| `city\` | The map data (gzipped) |
| `build.ps1`, `install.ps1`, `uninstall.ps1`, `set-lock.ps1` | Build, install (to `%LOCALAPPDATA%\HackerLock`), remove, and the lock switch |

## Testing without taking over the screen

`HackerLock.exe /render shot.png 0 20` draws display 1 after 20 seconds of animation into a picture (scene
0 map, 1 registry, 2 case file); a fifth argument folder saves a picture every half second, and the word
`time` as that argument writes how long a frame takes. No window is created, so it never appears on screen.
`/t` runs the real full-screen saver for 9 seconds. Errors go to `%LOCALAPPDATA%\HackerLock\error.log`
(and Windows is locked, never left open).

Install: `pwsh -File install.ps1`. The lock on wake starts off while testing (`set-lock.ps1 on` turns it on).
The map is real; the devices, threats and everything else on it are made up.
