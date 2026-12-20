# Hacker Lock

A live screensaver for the world's best hacker, in the spirit of Watch Dogs. The Machine can see everyone: 8.2
billion people. You pick one, take over everything around them, and follow them through the streets of a
real city somewhere in the world until your assets catch them.

- **The world.** Display 1 starts on a globe turning slowly (Natural Earth: countries, borders, lakes, 7,000
  cities), lit by the people on it, with a counter of everyone on Earth (8,200,000,000 and counting up).
  Blue diamonds are your assets, four in every region (standing by, on the move, or engaged in red).
- **A different place every time.** The Machine runs through the faces of people in one town after another,
  settles on one of the cities that have a street map (New York, London, Paris, Tokyo, Hong Kong, Rio, Dubai,
  Sydney, Singapore, Berlin, Mexico City, Mumbai, Cape Town, Chicago, Istanbul, Buenos Aires and the home
  town, see below for adding more), and the view dives in to the real streets (OpenStreetMap), close enough to
  see individual people and cars (about 0.4 m a pixel).
- **Never the same twice.** Cities come in a shuffled order (all of them before any repeats). The globe looks at
  a random number of towns, some close up and some from afar. Each follow is a different story: on foot from
  home or already driving; a chase, a quiet tail that just goes into a building, or a chase after the
  Machine spoofs their navigation and diverts them; one to three interceptors and up to two chasers; hacks
  that sometimes get refused and are retried; extra hacks (smartwatch, cloud account) now and then. The
  camera keeps changing how close it is: right in on them, a street or two, or the whole neighbourhood with
  the assets coming in.
- **ctOS.** Everyone around the subject is profiled (name, age, job, income); the subject gets a full card.
  Every traffic light is live (green, yellow, red, with queues at the red ones). Cars keep their distance and
  their lane and give way at crossings.
- **Taking over.** A made up person walks a few steps to their car. The Machine breaks into their handset
  (root, microphone, messages, calls), their car (CAN bus), cameras they pass, and the traffic signals on
  their route: signals ahead turn green for them and red for the cross traffic (cyan rings), with a live
  terminal (commands, hex dumps, `ACCESS GRANTED`, `uid=0(root)`) and a panel of the systems under control.
- **The chase.** Assets are sent after them: one chases from behind, two go ahead to an intercept point,
  and the Machine forces a red light (or cuts the engine over the CAN bus) so the subject is held there.
  The assets arrive with their routes, ETAs and sirens, arrows at the edge of the screen point to the ones
  off screen, and the subject is intercepted. Then the view pulls back out to the globe and it picks someone
  else somewhere else.
- **Other displays.** Display 2: population by region, what the Machine controls (counting up), live
  intrusions by city, live graphs (new people and devices, camera queries, face matches, network load,
  threat index), a 24 hour activity heat map and assets by region (active, engaged, standing by).
  Display 3: the subject file (who, where in the chase, the systems under control, the log, a speed graph,
  the cameras hijacked, the people followed so far). The map is never repeated on another display.
- **No camera pictures.** They would have to be made up, and real live cameras cannot be used by a
  screensaver.
- **Calm and fast.** The maps are painted into pictures ahead of the camera and copied to the screen; only
  the moving things are drawn per frame (about 10 ms). The next city is loaded in the background while the
  globe turns. The "session locked" message stays in the top left corner.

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
| `WorldScene.cs`, `GlobeRender.cs` | Display 1: the globe, choosing a person, diving in and pulling back out |
| `WorldSim.cs`, `WorldData.cs` | The world: population, live graphs, pings; Natural Earth data |
| `MapScene.cs` | The home town from above: the map pictures, the devices, the camera that follows a person |
| `Follow.cs` | One person's stretch of day, the systems the Machine breaks into, and the assets that chase and intercept them |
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
