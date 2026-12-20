# Hacker Lock

A live screensaver for the world's best hacker: a satellite looking down on the world's cities, picking out
people, breaking into their phones and classifying them.

- **The world.** Display 1 starts on a globe turning slowly (Natural Earth: countries, borders, lakes, 7,000
  cities), lit by the people on it, with a counter of everyone on Earth (8,200,000,000 and counting up). It
  looks at a random number of towns, some close and some from afar, then dives down to one.
- **A satellite picture.** The city looks like satellite imagery, painted from the real streets and buildings of
  OpenStreetMap: roofs in different colours with shadows, asphalt with kerbs and lane marks, grass and trees,
  water, and place names. Cars and people move on it as seen from above (a roof and a shadow), and every
  traffic light is live. 16 real cities (New York, London, Paris, Tokyo, Hong Kong, Rio, Dubai, Sydney,
  Singapore, Berlin, Mexico City, Mumbai, Cape Town, Chicago, Istanbul, Buenos Aires) plus the home town; they
  come in a shuffled order, all of them before any repeats.
- **The camera never stops.** It drops onto a busy street, tracks someone, sweeps across the town, pulls back
  to the whole neighbourhood, and goes somewhere else, with different distances each time (about 0.3 to 1.7
  metres a pixel). The pictures are painted ahead of the camera in the background.
- **Picking people out.** People near the middle get a box, most grey (irrelevant), a few yellow. Every few
  seconds someone is detected, tracked, and broken into: a ring fills while the phone is attacked in steps
  (resolving the handset, baseband exploit, root shell, pulling the profile, cross referencing), sometimes
  refused and retried. Then they are classified (irrelevant, relevant, possible victim, possible perpetrator,
  unknown) with a score and what was found, and the card fades away. Everything about them is made up.
- **Other displays.** Display 2: population by region, what the Machine controls (counting up), live
  intrusions by city, live graphs (new people and devices, camera queries, face matches, network load,
  threat index), a 24 hour activity heat map and how many people were classified as what. Display 3: the
  target file (everyone being worked on with their progress, who was classified, a chart by type). The map is
  never repeated on another display.
- **No camera pictures.** They would have to be made up, and real live cameras cannot be used by a
  screensaver.
- **Calm and fast.** The satellite pictures are copied to the screen and only the moving things are drawn per
  frame (about 10 ms). The next city is loaded in the background while the globe turns. The "session locked"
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
| `WorldScene.cs`, `GlobeRender.cs` | Display 1: the globe, choosing a town, diving in and pulling back out |
| `WorldSim.cs`, `WorldData.cs` | The world: population, live graphs, pings; Natural Earth data |
| `SatScene.cs` | The satellite view of a city: the painted pictures, the camera director, the people and cars, the target cards |
| `Targets.cs` | The people the Machine picks out: detect, track, break into, classify |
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
