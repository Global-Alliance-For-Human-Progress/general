# Hacker Lock

A live screensaver in the style of Person of Interest and God's Eye. You are the analyst: the Machine tracks
every electronic device on the planet, picks out the numbers that matter, follows them from city to city, and
when a threat comes up anywhere you watch the response live.

- **A spinning globe.** Display 1 is the planet turning slowly (Natural Earth: countries, borders, lakes,
  7,000 cities). Every city is lit by its devices (7 billion tracked), dotted arcs join the people who are
  connected (associates, family), and the numbers that matter (each a person: possible victim, possible
  perpetrator, role unknown, with a nine digit number) are marked in yellow and fly from city to city along
  great circle arcs. Search sweeps ("LOCATING LAPTOP 2251, scanning cameras worldwide 6 / 15") ping cameras
  around the world until one matches.
- **Zoom on what is found.** When a number is found the globe turns to that city and zooms in with a card
  (number, role, city, match). There are no camera pictures: they would have to be made up, and real live
  cameras cannot be used by a screensaver.
- **A threat anywhere.** A threat comes up every minute or so, mostly in the home town (a hostage situation in Kiev, a bomb threat in
  Lagos). Assets stationed in cities all over the world are flown in along arcs on the globe, so one from the
  other side of the world takes minutes; the card counts down "FIRST ON SCENE IN 01:48", and meanwhile the
  Machine tries other things (calling the subject, alerting local police, freezing accounts, cutting power),
  each with a small chance of working, which resolves it remotely and recalls the assets.
- **The home town from above.** A threat in the home town (Cessy by default) goes all the way down: a
  flash, then a bird's eye view of the real map from OpenStreetMap (every house is a device, every moving car and phone, 180
  cameras), the real street name, assets driving in over the real streets, and back out to the globe.
- **One map only.** Display 1 shows the globe. Other displays show the device registry (devices by region, a radar scope, live graphs of new devices, camera queries, face matches, network load and threat index, a 24 hour activity heat map by region,
  who matters, the forecast of violent events by city, the numbers that matter with where they were last
  seen, a live device stream) and the case file (the threat, the assets and their arrival times, what was
  tried, what was resolved, camera sightings), so the map is never repeated.
- **Calm and fast.** The maps are painted into pictures and copied to the screen; only the moving things are
  drawn per frame (about 5 ms a frame). Feeds come in bursts with quiet spells. No rain, no random
  glitches, the "session locked" message stays in the top left corner.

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
| `WorldScene.cs` | Display 1: the world map, traffic, numbers, assets, threats and the satellite dive |
| `WorldSim.cs`, `WorldData.cs` | The world: numbers moving between cities, assets, threats, searches; Natural Earth data |
| `MapScene.cs` | The home town at street level: the map pictures, the devices and the threat on the map |
| `Dash.cs` | The other displays: device registry and case file |
| `Sim.cs` | The watch: devices moving on the streets, relevance, threats, assets, what the Machine says |
| `Roads.cs` | The street network: where a car can drive, a person walk, and the shortest way between two places |
| `CityData.cs` | Reads the city files |
| `tools\MakeCity.cs`, `make-city.ps1` | Download a city from OpenStreetMap |
| `world\`, `city\` | The world map data and the home town map data (gzipped) |
| `build.ps1`, `install.ps1`, `uninstall.ps1`, `set-lock.ps1` | Build, install (to `%LOCALAPPDATA%\HackerLock`), remove, and the lock switch |

## Testing without taking over the screen

`HackerLock.exe /render shot.png 0 20` draws display 1 after 20 seconds of animation into a picture (scene
0 world, 1 registry, 2 case file, 3 the home town); a fifth argument folder saves a picture every half second, and the word
`time` as that argument writes how long a frame takes. No window is created, so it never appears on screen.
`/t` runs the real full-screen saver for 9 seconds. Errors go to `%LOCALAPPDATA%\HackerLock\error.log`
(and Windows is locked, never left open).

Install: `pwsh -File install.ps1`. The lock on wake starts off while testing (`set-lock.ps1 on` turns it on).
The map is real; the devices, threats and everything else on it are made up.
