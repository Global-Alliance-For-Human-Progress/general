# Hacker Lock

A live "hacking" screensaver for Windows in the style of Person of Interest. Matrix rain, a hacking
terminal and, in the middle of it, the Machine watching a real map: Switzerland, or wherever you are
in the world.

- **A detailed real map.** Real country borders and coastlines, state and province borders, lakes, rivers,
  motorways and main roads, railways, built-up areas, towns, airports (with their codes) and ports
  (Natural Earth, public domain, about 7 MB in `world\`), with a latitude and longitude grid and a scale bar. A country that is not
  huge (Switzerland, Japan, the UK and so on) fills the screen; for a big one (the USA, Russia,
  Australia) the screen is centred on where you are. Your own country is a shade brighter than its
  neighbours.
- **The numbers.** The people under watch are numbers in and around the real cities, more where there
  are more people, linked by a road-like network between the cities. Numbers are marked like in the
  show: white irrelevant, yellow relevant (in brackets), blue asset, red threat. Signals fire along
  the network all the time and new numbers keep arriving.
- **It finds a threat and sends agents.** The Machine picks out a number as a threat (violent crime,
  hostage situation, terrorist cell and so on) near a named city, locks on, weighs up the nearest
  assets with their distances in km, and dispatches them across the network with an ETA. When they are
  on site a reticle closes in, the threat is neutralised (or recruited as an asset) and the assets
  withdraw. A card by each threat shows its type, place, confidence, stage and progress, the side list
  shows each number's status, and the feed narrates every step ("ASSET 9608 DISPATCHED TO 6792 NEAR
  ANNECY. ETA 04:24").
- **A live intelligence map.** The view is a surveillance satellite, not a fixed map. When the Machine
  flags a threat the camera pulls out to a regional overview (borders, motorways, big cities and
  airports across several countries), then dives in on the threat down to about 5x, with the map
  repainted at each scale on the way so it stays sharp (roads, rivers, rail, towns and their names, a
  finer grid). It pulls back out to watch the assets cross the network, dives in again as they arrive for
  the net closing in, then out. Between threats it does the same dive on a number, tracks it with a box
  and runs a short file on it (facial match counting up, place, associates, pattern). While it moves:
  viewfinder corners, cross hairs with a ruler, a scan line, zoom streaks, a zoom ladder, and a readout
  of the latitude and longitude it is looking at and the ground metres per pixel.
- **Status corner.** The place, subjects analyzed, threats active, assets deployed, numbers received
  and threats resolved.
- **The rest.** The feed carries the Machine's analysis lines with quotes from the show's opening
  narration, next to the radar, scope, hex wall and terminal scenes.

Hotkey: **Ctrl+Alt+H** starts it now. By default it is also the idle screensaver (after 10 minutes).

## Where it shows

In order: a place you set yourself, where Windows' own location service says you are, the country of
your Windows region, and Switzerland. The location is asked for each time the saver starts (the very
first time it waits a few seconds for the answer), so the map follows you when you travel; if Windows
cannot answer, the last answer is used. Nothing is sent anywhere: the answer is a small file in
`%LOCALAPPDATA%\LockSavers`. Setting a place yourself, or `-Region`, stops the location being asked for.
Windows' location can be rough (it may put you just over a border), so `-Name` is the predictable choice.

    pwsh -File set-place.ps1 -Name Zurich              a city from the built-in list
    pwsh -File set-place.ps1 -Lat 47.37 -Lon 8.54
    pwsh -File set-place.ps1 -Auto                     follow Windows' location service again (the default)
    pwsh -File set-place.ps1 -Region                   stop asking for the location; use your Windows region
    pwsh -File set-place.ps1 -Clear                    forget the choices (back to following the location)
    pwsh -File set-place.ps1 -Show                     say what is set

The engine (scenes, glitches, radar, scope, lock switch and so on) is shared with Charge Lock and
lives in `../screensaver_core`; read its README for what each display shows and how to test.

## This folder

| File | What it is |
| --- | --- |
| `ThemePoi.cs` | Everything Hacker Lock says: feed lines, commands, alert headlines, the show's quotes |
| `SaverWatch.cs` | The watch: the map scene, the numbers, the threats and the assets sent after them, and the camera that zooms in on them (plugs into the shared engine) |
| `WorldMap.cs` | Loads the map data and works out where you are |
| `world\` | The map data (gzipped): countries, lakes, roads, railways, rivers, built-up areas, state borders, plus `places.txt` (7,342 cities) and `points.txt` (airports and ports) |
| `make-world.ps1`, `tools\MakeWorld.cs` | Rebuild `world\` from Natural Earth (only needed to refresh it) |
| `set-place.ps1` | Choose the place |
| `build.ps1` | Builds `HackerLock.exe` and `.scr` and puts `world\` beside it |
| `install.ps1` | Installs it, makes it the idle screensaver (`-NoIdle` to skip that) |
| `uninstall.ps1` | Removes it and restores your original screensaver settings |

Install: `pwsh -File install.ps1`. It installs to `%LOCALAPPDATA%\HackerLock`. The lock on wake
follows the shared switch (`../screensaver_core/set-lock.ps1 on|off`), which starts off while testing.
The map is real (the roads are the main road network, not every street); the people, threats and everything else on it are made up.
