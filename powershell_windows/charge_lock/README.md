# Charge Lock

A screensaver that looks like a live operations dashboard for electric car charging and the power
grid in Switzerland: Matrix rain, a hacking terminal and a big map. All of it is made up, but it is
meant to look real and important.

- **Live charging all over Switzerland and across its borders.** The map shows Switzerland and the
  neighbouring countries (France, Germany, Austria, Italy and Liechtenstein) with their borders, the
  lakes and the motorways. About 70 Swiss locations (cities, towns, resorts and motorway stops) and
  about 40 abroad (Milan, Munich, Lyon, Strasbourg, Innsbruck and more, the roaming partners) sit at
  their real positions, each with charge points circling it. The map follows the shape of the screen,
  so a wide display shows more of France and Italy.
- **The power grid.** Real nuclear stations (Leibstadt, Beznau, Goesgen), hydro and pumped storage
  (Grande Dixence, Nant de Drance, Linth-Limmern, Grimsel and more) and 380 kV border links
  (Laufenburg, Bassecourt, Campocologno) are diamonds with a live output in MW, joined by amber
  power lines with power flowing along them.
- **Cars on the motorways.** Cars drive the links between locations, over the Gotthard, along Lake
  Geneva and across the borders. When one arrives it plugs in and a charge point there starts a session.
- **Live numbers.** A box in the corner counts live charging sessions per country (CH, DE, FR, IT, AT,
  LI), the EV load in MW, the grid frequency, the national load, nuclear and hydro output and the net
  export or import. It follows the charge points and power stations on the map.
- **Status.** Each charge point has an OCPP status (available, reserved, faulted, charging) in the
  dashboard colours.
- **Power flows.** A trace follows power from a station along the lines to a location and on to a
  charging charge point.
- **The feed.** OCPP and OCPI messages, CPMS, grid, SCADA, meter and roaming events, hacking commands
  and jobs such as "firmware push fleet ac-22kw" or "uploading balancing forecast to grid operator"
  that run to a result.
- **The card scene** counts a charging session up, then shows the grid load balanced, the meter
  reading sent, the settlement posted and the roaming record going out.

Hotkey: **Ctrl+Alt+E** starts it now. Windows has one idle screensaver slot and Hacker Lock holds it by
default; `install.ps1 -AsScreensaver` gives it to Charge Lock instead.

The engine (scenes, glitches, radar, scope, lock switch and so on) is shared with Hacker Lock and
lives in `../screensaver_core`; read its README for what each display shows and how to test.

## This folder

| File | What it is |
| --- | --- |
| `ThemeEv.cs` | Everything Charge Lock says: OCPP / OCPI / CPMS / grid / SCADA lines, jobs, alerts |
| `Swiss.cs` | The map data: Swiss border and lakes, the neighbouring countries, the charging locations, the power stations and the motorway links |
| `SaverMap.cs` | Lays the graph out on the map, drives the cars and the power flows, draws the live numbers (plugs into the shared engine) |
| `build.ps1` | Builds `ChargeLock.exe` and `.scr` (shared engine plus this theme and map) |
| `install.ps1` | Installs it (`-AsScreensaver` to make it the idle screensaver) |
| `uninstall.ps1` | Removes it; restores your original settings if it held the idle slot |

Install: `pwsh -File install.ps1`. It installs to `%LOCALAPPDATA%\ChargeLock`. The lock on wake
follows the shared switch (`../screensaver_core/set-lock.ps1 on|off`), which starts off while testing.
The map is hand-simplified: it looks like Switzerland and its neighbours, but it is not survey-accurate.
The charge points, sessions and numbers are simulated; the locations and power stations are real
places, the data is not real.
