# Charge Lock

The electric car charging version of the screensaver: Matrix rain and a hacking terminal, themed on
**Ampeco** (charge point management), **Chargebee** (billing) and **Odoo** (ERP), with Person of
Interest touches.

- **Live charging all over Switzerland and across its borders.** The map shows Switzerland and the
  neighbouring countries (France, Germany, Austria, Italy and Liechtenstein) with their borders, the
  lakes and the motorways. About 70 Swiss locations (cities, towns, resorts and motorway stops) and
  about 40 abroad (Milan, Munich, Lyon, Strasbourg, Innsbruck and more, the roaming partners) sit at
  their real positions, each with charge points circling it. The map follows the shape of the screen,
  so a wide display shows more of France and Italy.
- **Cars on the motorways.** Cars drive the links between locations, over the Gotthard, along Lake
  Geneva and across the borders. When one arrives it plugs in and a charge point there starts a session.
- **Live numbers.** A box in the corner counts live charging sessions per country (CH, DE, FR, IT, AT,
  LI) and the power drawn in MW. It follows the charge points on the map. Ampeco, Chargebee and Odoo
  float off the map as the cloud.
- **Status and verdicts.** Each charge point has an OCPP status (available, reserved, faulted,
  charging) and the Machine's verdict on it (irrelevant, relevant, threat, asset), in the show's colours.
- **Sessions from plug to invoice.** A trace follows a charging session from the plug through its city
  and Ampeco to Chargebee for rating and into Odoo as an invoice.
- **The feed.** OCPP and OCPI messages, Ampeco / Chargebee / Odoo events, hacking commands and the
  Machine's verdicts, each system in its own colour, and jobs such as "firmware push fleet ac-22kw"
  or "posting invoices to Odoo" that run to a result.
- **The card scene** counts a charging session up, then watches Ampeco sync it, Chargebee rate it, Odoo
  post the invoice and the roaming record go out.

Hotkey: **Ctrl+Alt+E** starts it now. Windows has one idle screensaver slot and Hacker Lock holds it by
default; `install.ps1 -AsScreensaver` gives it to Charge Lock instead.

The engine (scenes, glitches, radar, scope, lock switch and so on) is shared with Hacker Lock and
lives in `../screensaver_core`; read its README for what each display shows and how to test.

## This folder

| File | What it is |
| --- | --- |
| `ThemeEv.cs` | Everything Charge Lock says: OCPP / OCPI / Ampeco / Chargebee / Odoo lines, jobs, alerts |
| `Swiss.cs` | The map data: Swiss border and lakes, the neighbouring countries, the charging locations and the motorway links |
| `SaverMap.cs` | Lays the graph out on the map, drives the cars, draws the live numbers (plugs into the shared engine) |
| `build.ps1` | Builds `ChargeLock.exe` and `.scr` (shared engine plus this theme and map) |
| `install.ps1` | Installs it (`-AsScreensaver` to make it the idle screensaver) |
| `uninstall.ps1` | Removes it; restores your original settings if it held the idle slot |

Install: `pwsh -File install.ps1`. It installs to `%LOCALAPPDATA%\ChargeLock`. The lock on wake
follows the shared switch (`../screensaver_core/set-lock.ps1 on|off`), which starts off while testing.
The map is hand-simplified: it looks like Switzerland and its neighbours, but it is not survey-accurate.
The charge points, sessions and numbers are simulated; the locations are real places, the data is not real.
