# Hacker Lock

A live screensaver for the world's best hacker: a hacker map that follows one person, on foot or in a car, from
orbit down to the street, tracks them for a while and breaks into their phone.

- **One map.** The world is made up but realistic (continents roughly where Earth's are, fractal coasts, lakes, rivers,
  relief, forest, countries, 2,200 cities and the highways between them), and it is one function of position
  (`Terrain.cs`). The globe's texture, the flat world map, the region, the city and the street are all painted from it by
  the same code, so zooming never changes the land: the same coast, the same river, the same city outline and the same
  highway, only sharper. Nothing is real and nothing is downloaded. It is the same world every time.
- **The globe.** Display 1 starts on a globe turning slowly with a counter of everyone on Earth. The count runs on
  with the clock (about 2.2 more people a second from 8,250,000,000 at the start of 2026), so it is never the same
  number twice, and so are the other big counters. The search then follows one target's data trail and picks one
  subject: someone on foot or someone in a car, in any of the big cities.
- **One continuous zoom.** The globe turns to the subject and zooms in until it is nearly flat. Then the flat map fades
  in at exactly the same scale and the zoom carries on through the world, the region, the city and right down to the
  street (about 0.15 to 0.2 metres a pixel on foot). The pictures for the zoom are painted ahead of time in a background
  thread, each at its own scale, and the camera blends from one to the next, so nothing is skipped, and at the end the
  zoom runs backwards.
- **Busy skies and busy streets.** Over the world: 34 satellites on their orbits with ground tracks and imaging
  footprints, ships, bases with their radars and warning zones (air bases, naval bases and
  listening posts), data tunnels between cities with packets running along them, and a live list of what the
  Machine is breaking into (routers, air traffic radar, SCADA, CCTV hubs). In the city: thousands of cars and
  people (more than half in the middle of the city), every house a device, every traffic light live.
- **God's Eye.** Display 1 follows one person by what they leave behind, never by a camera picture (they would
  have to be made up). The globe turns with the network connecting, then the search follows the target's data trail
  from place to place: a phone on a cell tower, a card payment, a passport scan, a boarding pass, a hotel check-in.
  Each record is a place on the globe, tied to the one before it by a line with a packet running along it and a route
  that could really be travelled in the time between them (distance, by car, train or flight, how long). A panel on the
  left shows the target's face as a measured mesh, a name, and the trail of records so far, and an identity confidence
  that climbs to 99.x % when the last record, now, is found. The globe then zooms down to that spot. About seven
  seconds a record, so every link can be read.
- **Tracking and hacking.** The subject is locked on, a satellite beam comes down on them, a terminal runs
  commands and hex dumps, and a ring fills while their phone is attacked in steps, sometimes refused and retried. Then they are classified (irrelevant, relevant,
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

## Cities

Every city of the world (the 2,200 on the map) can be the place the Machine picks. Its streets are made up when it
is wanted (`CityGen.cs`, about a fifth of a second): districts with their own street grids, a ring road and main roads
that run out along the world's highways, parks, and lots and buildings along the streets, all on the terrain, so rivers
and coasts cut through the city. To start in a particular city, put its name in `city.txt` next to the settings
(`%LOCALAPPDATA%\HackerLock`).

## Files

| File | What it is |
| --- | --- |
| `Program.cs` | Command line modes, the lock on wake, error handling |
| `Saver.cs` | The window, one per display, and the parts every scene shares |
| `Terrain.cs`, `TerrainRaster.cs` | The made up planet: coasts, lakes, relief, rivers, borders, and the painter that turns it into a picture of any scale |
| `WorldScene.cs`, `GlobeRender.cs` | Display 1: the globe, choosing the subject, and the fade from the globe to the flat map and back |
| `WorldSim.cs`, `WorldData.cs` | The world: population, live graphs, pings; the made up countries, cities and highways |
| `SatScene.cs`, `MapPaint.cs` | The flat map from the world down to the street: the painter (one for every scale), the pictures, the zoom, the people and cars, the target card |
| `Targets.cs` | The subject: detect, track, break into, classify |
| `Eye.cs` | God's Eye side panel: the target's face as a mesh, name, the data trail and the identity confidence |
| `Overlay.cs` | What moves over the world: satellites, ships, bases, data tunnels and the intrusion list |
| `Dash.cs` | The other displays: registry and subject file |
| `Sim.cs` | The watch: devices moving on the streets, relevance, threats, assets, what the Machine says |
| `Roads.cs` | The street network: where a car can drive, a person walk, and the shortest way between two places |
| `CityData.cs`, `CityGen.cs` | A city's streets, parks and buildings, made up on the terrain |
| `build.ps1`, `install.ps1`, `uninstall.ps1`, `set-lock.ps1` | Build, install (to `%LOCALAPPDATA%\HackerLock`), remove, and the lock switch |

## Testing without taking over the screen

`HackerLock.exe /render shot.png 0 20` draws display 1 after 20 seconds of animation into a picture (scene
0 world, 1 registry, 2 subject file, 3 the home town); a fifth argument folder saves a picture every half second, and the word
`time` as that argument writes how long a frame takes. No window is created, so it never appears on screen.
`/t` runs the real full-screen saver for 9 seconds. Errors go to `%LOCALAPPDATA%\HackerLock\error.log`
(and Windows is locked, never left open).

Install: `pwsh -File install.ps1`. The lock on wake starts off while testing (`set-lock.ps1 on` turns it on).
Everything on the map is made up.
