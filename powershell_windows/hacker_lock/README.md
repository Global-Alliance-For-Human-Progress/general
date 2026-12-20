# Hacker Lock

A live screensaver in the style of Person of Interest and God's Eye. The Machine can see everyone: 8.2
billion people. It picks one, and you follow them through their day.

- **The world.** Display 1 starts on a globe turning slowly (Natural Earth: countries, borders, lakes, 7,000
  cities), lit by the people on it, with a counter of everyone on Earth (8,200,000,000 and counting up).
- **Picking one person.** The Machine runs through the faces of people in one town after another ("SCANNING
  FACES", "SELECTING A SUBJECT FROM 8.2 BILLION"), settles on one, and the view dives in to the real map of
  the home town (Cessy by default).
- **Following them.** A made up person, on the real streets and houses from OpenStreetMap: inside their home,
  out of the door, walking to their car, getting in, driving across town along the real roads (slowing for
  junctions, stopping now and then), parking, walking to a building and going in. The camera stays on them
  with a trail, the way they are going (dotted) and where they are heading. A dossier card shows who they
  are, what they are doing, and the Machine's log of what it reads as it goes: phone calls and messages, the
  plate read by traffic cameras, face matches, card payments, heart rate. Then the view pulls back out to the
  globe and it picks someone else.
- **Other displays.** Display 2 is the registry: population by region, a radar scope, live graphs (new
  people and devices, camera queries, face matches, network load, threat index), a 24 hour activity heat map
  by region and a live stream. Display 3 is the subject file: the person being followed, where they are in
  their day, their log, a speed graph, the people followed so far and the camera matches. The map is never
  repeated on another display.
- **No camera pictures.** They would have to be made up, and real live cameras cannot be used by a
  screensaver. A street map exists for the home town only (see below for others).
- **Calm and fast.** The maps are painted into pictures and copied to the screen; only the moving things are
  drawn per frame. Feeds come in bursts with quiet spells. The "session locked" message stays in the top
  left corner.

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
| `WorldScene.cs`, `GlobeRender.cs` | Display 1: the globe, choosing a person, diving in and pulling back out |
| `WorldSim.cs`, `WorldData.cs` | The world: population, live graphs, pings; Natural Earth data |
| `MapScene.cs` | The home town from above: the map pictures, the devices, the camera that follows a person |
| `Follow.cs` | One person's stretch of day: home, car, drive, building, and what the Machine reads |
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
