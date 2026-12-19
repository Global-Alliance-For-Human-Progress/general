# Hacker Lock and Charge Lock

Two live "hacking" screensavers for Windows. Both are Matrix rain and a fake terminal with Person of
Interest touches, and both lock Windows the moment you wake them (the app calls the same lock as
Win+L, so your sign-in, password or PIN, is always asked for; it does not rely on Windows' own
"lock on wake" setting, which skips the lock if you wake within a few seconds).

| | Hacker Lock | Charge Lock |
| --- | --- | --- |
| Theme | Person of Interest plus hacking | Ampeco, Odoo and Chargebee plus Person of Interest plus hacking |
| Hotkey (starts it now) | Ctrl+Alt+H | Ctrl+Alt+E |
| The graph | Numbers linked in a web, coloured white irrelevant, yellow relevant, red threat, blue asset. A trace follows the links from one number to another and classifies the one it reaches. | Ampeco (charge point management), Chargebee (billing) and Odoo (ERP) tied together, sites hanging off Ampeco, charge points off their site. Charge points are coloured by status and by the Machine's verdict (available = irrelevant, reserved = relevant, faulted = threat, charging = asset). A trace follows a charging session from the plug to Ampeco, Chargebee and an Odoo invoice. |
| The feed | The Machine's analysis lines mixed with hacking commands | OCPP and OCPI messages, Ampeco / Chargebee / Odoo events, hacking commands and the Machine's verdicts, each system in its own colour |
| Extra touches | CAM / REC header, lines from the show's opening narration | CAM / REC header, "charge points online", a driver number and verdict on every session |

**Each display shows something different**, as one extended screen rather than copies. The first
display is the primary one, the rest follow left to right:

| Display | Hacker Lock | Charge Lock |
| --- | --- | --- |
| Primary | Rain, terminal, relationship graph, SESSION LOCKED | Rain, operations terminal, charging network, SESSION LOCKED |
| Next | Relationship graph over dimmed rain, with a live subject list (threats first) | Charging network over dimmed rain, with a live charge point list |
| Next | Network: a full-height terminal beside a drifting node graph | OCPP backend: a full-height event feed beside a drifting node graph |
| Next | Numbers: a "number received" card and analysis bars | Live session: kWh counting up, then Ampeco sync, Chargebee rating, Odoo invoice, OCPI roaming record |

A fifth display starts the cycle again from the second. Every extra display has a slim "SESSION
LOCKED" bar at the bottom, and waking any display wakes them all.

## Using them

- **Start one now:** Ctrl+Alt+H (Hacker Lock) or Ctrl+Alt+E (Charge Lock). These are Start Menu
  shortcuts that run the program in saver mode.
- **Starts by itself:** after 600 seconds idle. Windows has one screensaver slot, so one of the two
  does this. `install.ps1` makes Hacker Lock the idle one; `install.ps1 -Active ev` makes it
  Charge Lock. Change the time with `-IdleSeconds`, or in Windows Screen Saver Settings.
- **Wake it:** move the mouse or press a key, then sign in.
- **Test without locking:** `HackerLock.exe /t` or `ChargeLock.exe /t` runs for 9 seconds and exits.
  Add a file name and a layout number (0 to 3) to preview one layout on a single display:
  `ChargeLock.exe /t shot.png 2` saves a picture of just its own window.

Install: `pwsh -File install.ps1`  
Remove (restores your old settings): `pwsh -File uninstall.ps1`

Sources: `HackerLock.cs` and `ChargeLock.cs`, built by `build.ps1` with the C# compiler that ships
with Windows, so nothing else needs installing.

Limits: Windows has no way to show live content on its own lock screen (Win+L still shows the
normal lock screen). These replace that with a screensaver that locks on wake instead.
