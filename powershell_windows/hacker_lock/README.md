# Hacker Lock

A live "hacking" screensaver for Windows in the style of Person of Interest. Matrix rain, a hacking
terminal and, in the middle of it, the Machine watching a real map: Switzerland, or wherever you are
in the world.

- **A real map.** Real country borders, coastlines, lakes and cities (Natural Earth, public domain,
  about 1 MB in `world\`), with a latitude and longitude grid and a scale bar. A country that is not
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
- **Status corner.** The place, subjects analyzed, threats active, assets deployed, numbers received
  and threats resolved.
- **The rest.** The feed carries the Machine's analysis lines with quotes from the show's opening
  narration, next to the radar, scope, hex wall and terminal scenes.

Hotkey: **Ctrl+Alt+H** starts it now. By default it is also the idle screensaver (after 10 minutes).

## Where it shows

In order: a place you set yourself, the place Windows' own location service last reported (asked in
the background each time it starts; if the service is off nothing happens), the country of your
Windows region, and Switzerland. Nothing is sent anywhere; the place is a small file in
`%LOCALAPPDATA%\LockSavers`.

    pwsh -File set-place.ps1 -Name Zurich              a city from the built-in list
    pwsh -File set-place.ps1 -Lat 47.37 -Lon 8.54
    pwsh -File set-place.ps1 -Auto                     ask Windows' location service now
    pwsh -File set-place.ps1 -Clear                    forget the choices
    pwsh -File set-place.ps1 -Show                     say what is set

The engine (scenes, glitches, radar, scope, lock switch and so on) is shared with Charge Lock and
lives in `../screensaver_core`; read its README for what each display shows and how to test.

## This folder

| File | What it is |
| --- | --- |
| `ThemePoi.cs` | Everything Hacker Lock says: feed lines, commands, alert headlines, the show's quotes |
| `SaverWatch.cs` | The watch: the map scene, the numbers, the threats and the assets sent after them (plugs into the shared engine) |
| `WorldMap.cs` | Loads the map data and works out where you are |
| `world\` | The map data: `countries.txt`, `lakes.txt`, `places.txt` (7,342 cities) |
| `make-world.ps1`, `tools\MakeWorld.cs` | Rebuild `world\` from Natural Earth (only needed to refresh it) |
| `set-place.ps1` | Choose the place |
| `build.ps1` | Builds `HackerLock.exe` and `.scr` and puts `world\` beside it |
| `install.ps1` | Installs it, makes it the idle screensaver (`-NoIdle` to skip that) |
| `uninstall.ps1` | Removes it and restores your original screensaver settings |

Install: `pwsh -File install.ps1`. It installs to `%LOCALAPPDATA%\HackerLock`. The lock on wake
follows the shared switch (`../screensaver_core/set-lock.ps1 on|off`), which starts off while testing.
The map is real; the people, threats and everything else on it are made up.
