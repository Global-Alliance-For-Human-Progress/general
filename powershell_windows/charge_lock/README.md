# Charge Lock

The electric car charging version of the screensaver: Matrix rain and a hacking terminal, themed on
**Ampeco** (charge point management), **Chargebee** (billing) and **Odoo** (ERP), with Person of
Interest touches.

- **A map of Switzerland.** Real cities (Zurich, Geneva, Basel, Bern, Lausanne, Lugano and more) sit
  at their real positions with the motorway links between them, the lakes drawn in, and charge points
  circling each city. Ampeco, Chargebee and Odoo float off the map as the cloud.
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
| `Swiss.cs` | The map data: border, lakes, cities and motorway links |
| `SaverMap.cs` | Lays the graph out on the map (plugs into the shared engine) |
| `build.ps1` | Builds `ChargeLock.exe` and `.scr` (shared engine plus this theme and map) |
| `install.ps1` | Installs it (`-AsScreensaver` to make it the idle screensaver) |
| `uninstall.ps1` | Removes it; restores your original settings if it held the idle slot |

Install: `pwsh -File install.ps1`. It installs to `%LOCALAPPDATA%\ChargeLock`. The lock on wake
follows the shared switch (`../screensaver_core/set-lock.ps1 on|off`), which starts off while testing.
The map is hand-simplified: it looks like Switzerland, but it is not survey-accurate.
