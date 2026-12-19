# Hacker Lock and Charge Lock

Two live "hacking" screensavers for Windows. Both are Matrix rain and a fake terminal with Person of
Interest touches, and both lock Windows the moment you wake them (the app calls the same lock as
Win+L, so your sign-in, password or PIN, is always asked for; it does not rely on Windows' own
"lock on wake" setting, which skips the lock if you wake within a few seconds).

| | Hacker Lock | Charge Lock |
| --- | --- | --- |
| Theme | Person of Interest plus hacking | Ampeco, Odoo and Chargebee plus Person of Interest plus hacking |
| Hotkey (starts it now) | Ctrl+Alt+H | Ctrl+Alt+E |
| The graph | Numbers linked in a web, coloured white irrelevant, yellow relevant, red threat, blue asset | A map of Switzerland: real cities as sites at their real positions with motorway links between them, charge points circling each city, and Ampeco (charge point management), Chargebee (billing) and Odoo (ERP) floating off the map as the cloud; each charge point has a status and the Machine's verdict |
| Traces | A trace follows the links from one number to another and classifies the one it reaches | A trace follows a charging session from the plug to Ampeco, Chargebee and an Odoo invoice |
| The feed | The Machine's analysis lines mixed with hacking commands | OCPP and OCPI messages, Ampeco / Chargebee / Odoo events, hacking commands and the Machine's verdicts |

## Each display always shows the same thing

Every display keeps its own scene for good, so screen 1 is always the same kind of screen:

| Display | Scene | What it is |
| --- | --- | --- |
| 1 | Main | Rain, the live graph behind it, a log panel in a random corner, and a lock message that wanders across the screen |
| 2 | Graph | A large live graph over dimmed rain with a live list (left or right at random) |
| 3 | Radar | Rain falling behind a radar: compass ring, contacts that drift and leave trails and light up as the sweep passes, lock-ons with brackets, a live contact table, a feed panel, and a sector scan that runs its sweeps to 100%, reports a result and starts again |
| 4 | Backend | A full-height event feed beside drifting nodes that flare red |
| 5 | Scope | Five to eight oscilloscope channels, each a different signal, with the odd spike |
| 6 | Hex wall | Columns of memory dump scrolling at different speeds, hot rows, and a roaming scan box that scans to 100% and reports a match |
| 7 | Terminal | Commands typed a character at a time, then bursts of output and progress bars |
| 8 | Card | A charging session counting up to an invoice (Charge Lock), or a number received searched against each source in turn (Hacker Lock) |

A ninth display starts the list again. What happens inside a scene is random and never repeats:

- **Real progress.** Scans and jobs run from 0% to 100% at an uneven pace (they speed up and stall),
  then turn into a result line ("[ OK ] 187 payments reconciled", "scan of 10.0.4.0/24 complete: 14
  hosts, 3 open ports"). A few fail instead ("[WARN] ... source timed out"). Nothing sits on a
  random percentage.
- **A living graph.** Charge points / numbers drop out and new ones arrive, links move to a new
  parent, up to three traces run at once, and the camera slowly zooms and pans. Each graph is built
  fresh with a different size and shape.
- **Glitches and alerts.** Random screen glitches (torn strips, flicker, a bright band rolling down),
  and every 3 to 8 minutes a red alert interrupts for 8 to 13 seconds ("FAULT DETECTED: CP-4838",
  "THREAT DETECTED", the rain turns red) before the display goes back to its own scene.
- **The rain** speeds up, slows down and surges.

## Using them

- **Start one now:** Ctrl+Alt+H (Hacker Lock) or Ctrl+Alt+E (Charge Lock).
- **Starts by itself:** after 600 seconds idle. Windows has one screensaver slot, so one of the two
  does this. `install.ps1` makes Hacker Lock the idle one; `install.ps1 -Active ev` makes it
  Charge Lock. Change the time with `-IdleSeconds`, or in Windows Screen Saver Settings.
- **Wake it:** move the mouse or press a key. With the lock **on**, Windows then asks for your
  sign-in; with it **off** (the default while testing) the screensaver just closes.
- **Lock switch:** `pwsh -File set-lock.ps1 off` or `on`, no rebuild needed. It writes
  `%LOCALAPPDATA%\HackerLock\lock.txt` and sets Windows' own "On resume, display logon screen" to
  match. With no file, the lock is on.
- **If something goes wrong:** an error never leaves a dialog on screen. It is written to
  `%LOCALAPPDATA%\HackerLock\error.log`, Windows is locked, and the program quits.

Install: `pwsh -File install.ps1`  
Remove (restores your old settings): `pwsh -File uninstall.ps1`

## Testing without taking over the screen

`HackerLock.exe /render shot.png 4 6` draws scene 4 (radar) after 6 seconds of animation straight
into a picture file. No window is created, so it never appears on screen or steals keystrokes.
Scene numbers for `/render`: 0 Main, 1 Graph, 2 Backend, 3 Card, 4 Radar, 5 Scope, 6 Hex wall, 7 Terminal. (`/t` runs
the real full-screen saver for 9 seconds, which does take over the display; use `/render` instead.)

## Sources

`Program.cs` (modes, lock), `Theme.cs` (what each one says and its colours), `Swiss.cs` (the map: border, lakes, cities, motorways), `Scenes.cs` (glitch,
alert, radar, scope, hex wall, terminal), `Saver.cs` (the window, scene director, graph). One set of
sources builds both programs; the program's name picks the theme (a name containing "Charge" is
Charge Lock). `build.ps1` compiles them with the C# compiler that ships with Windows, so nothing
else needs installing.

Limits: Windows has no way to show live content on its own lock screen (Win+L still shows the
normal lock screen). These replace that with a screensaver that locks on wake instead.
