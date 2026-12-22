# Hacker Lock

A Person of Interest style screensaver, built up one step at a time.

## Where it is now: step 8, the whole world

- **The world.** The camera starts far out over the world (coastlines from Natural Earth, public domain, in `world`) and flies to
  wherever something is happening: out over the ocean, then down over a real city. Ten cities from OpenStreetMap (`city`:
  New York, London, Paris, Tokyo, Berlin, Dubai, Sao Paulo, Singapore, Sydney, Hong Kong; map data (c) OpenStreetMap
  contributors, ODbL, made by `..\charge_lock\make-city.ps1`), each with its real streets, buildings, parks, rivers, bridges,
  zebra crossings and traffic lights. Thousands of people and cars move along the real streets (cars stop at red lights and
  queue, people wait at the kerb), every one boxed and numbered by the Machine. Only the city on the screen is simulated.
- **Any spot in the world.** About two in three incidents are not in one of the ten cities but at a random spot on land anywhere
  (a town in the Sahara, a village in Siberia, a crossroads in the Outback). There is no map of those, so the streets are made up
  for the place (`SiteGen.cs`, always the same for the same place): a town with a grid of streets and houses, a village along a
  main street off a highway, or a crossroads in open country with a farm and a petrol station. They work exactly like the real
  cities: people, cars, traffic lights, routes. Eight such places are kept (a slot is given a new place when its incidents are
  over and the camera is not there), each with its own six local assets. The place is named by coordinates and the nearest
  town when one is within 500 km ("NR KANO  12.0N 8.5E"), else "REMOTE".
- **Several threats at the same time, anywhere.** Incidents turn up at random times (two to six open at once;
  now and then several in one city together, or an accomplice found while somebody is followed). Each runs through its own
  stages: DETECTED (an unidentified signal), IDENTIFYING (placed by three cell towers, compared with the target: about one in
  five turns out not to be a threat and is dismissed), TRACKING (the ID, the name, data fusion from the sources),
  RESPONDING (assets are sent), INTERCEPT, CLOSED. The camera goes to where the most is happening (the more serious and the
  more urgent, the more likely) and stays on it until it is closed, never leaving for something more urgent; others go on in the
  background and are listed on the left.
- **Units, not agencies.** Every city has six field units (a white patrol car with a light bar, or an officer on foot, in a blue
  ring, with names like `NYC-03`). The nearest free one is dispatched, over the real streets, with its route, flashing lights and an ETA,
  and goes through DISPATCHED, EN ROUTE and ON SCENE as in a real dispatch system. It drives like everybody else: at most about 50 to 60 km/h
  in the city, stopping at red lights and queueing behind the car in front. One unit is usually enough to solve it alone; now and then
  (more often the more serious) two or three are sent, or the unit on scene asks for backup. When none is free it waits, and a more
  serious incident takes a unit from a less serious one.
- **Real call types, real sources, real IDs.** Incidents are ordinary call types (robbery, assault, arson, hit and run, bomb threat,
  hostage situation and so on) and each has a source (a CCTV camera, a plate reader, a call to the emergency line, a gunshot sensor,
  a cell site alert, the tip line, a transit camera). The data fusion terminal queries cell site records, CCTV and face match, plate
  reads, transit card taps, bank card use and registered vehicles. Names and ID numbers fit the place: a social security number in
  North America, a taxpayer number in Latin America, and national ID formats elsewhere.
- **Vehicles look like vehicles.** Cars are drawn from above in different colours with a windscreen, headlights in front and tail
  lights behind (some vans and lorries are longer); only people the system has classified (and a share of the rest) get a box.
- **The longer somebody is not caught, the more is sent.** When a subject gets away in a vehicle the pursuit has a level, shown as
  five bars at the top, on the incident board and in the response panel. It goes up every 14 seconds the subject is still free:
  level 1 a second unit, level 2 all units in the area, level 3 a police helicopter with a searchlight circling the vehicle,
  level 4 a roadblock with stop sticks across the street ahead (the vehicle slows once it has hit them), level 5 a tactical unit
  boxes the vehicle in. It always ends in an arrest. How far it goes is not fixed. Helicopter, roadblock and tactical unit only turn up
  on screen when the camera is over that place; elsewhere the same story runs as text in the log and on the board.
- **It does not always go the same way.** An armed subject can put an asset down (it is out of action for a minute) and the
  Machine asks for backup; a subject can get into a car and the assets chase them over the streets; they can get away
  ("CONTACT LOST"); otherwise they are arrested or surrender, are taken to hospital, or are warned and watched.
- **Display 2 and up** are the operations room: the board of every incident with its stage, assets and what it is doing
  now, what has just happened, the world with a pin for each city and its open incidents, the city on display 1 as a live map
  with the assets and the incidents, how many assets are busy in every city, and scrolling charts.
- The "session locked" message is in the top left corner of every display and waking any display locks Windows.

Hotkey: **Ctrl+Alt+H** starts it now. By default it is also the idle screensaver (after 10 minutes).

## Files

| File | What it is |
| --- | --- |
| `Program.cs` | Command line modes, the lock on wake, error handling |
| `RealCity.cs` | The real city: the map data, the network of real streets with its traffic lights, and the big picture painted from them |
| `World.cs` | The cities, the field sites (places anywhere on land) and the coastlines of the world |
| `SiteGen.cs` | The made-up streets, houses, fields and water of a field site |
| `Ops.cs` | The story: the incidents, their stages, the assets in every city and how things end |
| `City.cs` | The camera over the world and the cities, the people and cars on the streets, and the picture of the incidents and assets |
| `Intel.cs` | What the Machine knows (counters, numbers) and display 2 |
| `Saver.cs` | The window, one per display, the colours and fonts, the "session locked" corner |
| `build.ps1`, `install.ps1`, `uninstall.ps1`, `set-lock.ps1` | Build, install (to `%LOCALAPPDATA%\HackerLock`), remove, and the lock switch |

## Testing without taking over the screen

`HackerLock.exe /render shot.png 0 5` draws the scene into a picture (no window is created, so it never appears on
screen); a fifth argument folder saves a picture every half second. `/t` runs the real full-screen saver for 9 seconds. For testing, `HL_CHASE=1` makes every subject run, `HL_ENDHEAT=5` sets how far the
chase goes, `HL_HEATSEC` the seconds per pursuit level, `HL_FAST` shortens the stages, `HL_MAXOPEN` limits open incidents, `HL_SITES=only` (or `0`)
and `HL_SITEKIND` pick the made-up places, and `HL_SHOTS=30,60` also saves pictures at those seconds.
Errors go to `%LOCALAPPDATA%\HackerLock\error.log`.

Install: `pwsh -File install.ps1`. The lock on wake starts off while testing (`set-lock.ps1 on` turns it on).
