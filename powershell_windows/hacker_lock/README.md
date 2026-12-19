# Hacker Lock and Charge Lock

Two live "hacking" screensavers for Windows. Both are Matrix rain and a fake terminal with Person of
Interest touches, and both lock Windows the moment you wake them (the app calls the same lock as
Win+L, so your sign-in, password or PIN, is always asked for; it does not rely on Windows' own
"lock on wake" setting, which skips the lock if you wake within a few seconds).

| | Hacker Lock | Charge Lock |
| --- | --- | --- |
| Theme | Person of Interest plus hacking | Ampeco, Odoo and Chargebee plus Person of Interest plus hacking |
| Hotkey (starts it now) | Ctrl+Alt+H | Ctrl+Alt+E |
| The graph | Numbers linked in a web, coloured white irrelevant, yellow relevant, red threat, blue asset | Ampeco (charge point management), Chargebee (billing) and Odoo (ERP) tied together, sites off Ampeco, charge points off their site; each charge point has a status and the Machine's verdict |
| Traces | A trace follows the links from one number to another and classifies the one it reaches | A trace follows a charging session from the plug to Ampeco, Chargebee and an Odoo invoice |
| The feed | The Machine's analysis lines mixed with hacking commands | OCPP and OCPI messages, Ampeco / Chargebee / Odoo events, hacking commands and the Machine's verdicts |

## It never repeats the same thing

Every display runs its own **scene director**. It picks a scene at random, holds it for 11 to 25
seconds, then glitches into another. No two displays show the same scene at the same time.

| Scene | What it is |
| --- | --- |
| Main | Rain, the live graph behind it, a log panel in a random corner, and a lock message that wanders across the screen |
| Graph | A large live graph over dimmed rain with a live list (left or right at random) |
| Backend | A full-height event feed beside drifting nodes that flare red |
| Card | A charging session counting up to an invoice (Charge Lock), or a number received with analysis bars (Hacker Lock) |
| Radar | A sweep over rings, contacts that light up and fade; position, size, speed and direction change every time |
| Scope | Five to eight oscilloscope channels, each a different signal, with the odd spike |
| Hex wall | Columns of memory dump scrolling at different speeds, hot rows, and a roaming scan box |
| Terminal | Commands typed a character at a time, then bursts of output |

On top of that, nothing stays still:

- The graph keeps changing: charge points / numbers drop out and new ones arrive, links move to a
  new parent, up to three traces run at once, and the camera slowly zooms and pans. Each time a
  graph scene starts, it is built fresh with a different size and shape.
- Random screen glitches (torn strips, flicker, a bright band rolling down) and a fade between scenes.
- Random red alerts interrupt whatever is showing for a few seconds ("FAULT DETECTED: CP-4838",
  "THREAT DETECTED", the rain turns red), every 30 to 75 seconds.
- The rain speeds up, slows down and surges.

## Using them

- **Start one now:** Ctrl+Alt+H (Hacker Lock) or Ctrl+Alt+E (Charge Lock).
- **Starts by itself:** after 600 seconds idle. Windows has one screensaver slot, so one of the two
  does this. `install.ps1` makes Hacker Lock the idle one; `install.ps1 -Active ev` makes it
  Charge Lock. Change the time with `-IdleSeconds`, or in Windows Screen Saver Settings.
- **Wake it:** move the mouse or press a key, then sign in.
- **If something goes wrong:** an error never leaves a dialog on screen. It is written to
  `%LOCALAPPDATA%\HackerLock\error.log`, Windows is locked, and the program quits.

Install: `pwsh -File install.ps1`  
Remove (restores your old settings): `pwsh -File uninstall.ps1`

## Testing without taking over the screen

`HackerLock.exe /render shot.png 4 6` draws scene 4 (radar) after 6 seconds of animation straight
into a picture file. No window is created, so it never appears on screen or steals keystrokes.
Scenes are 0 Main, 1 Graph, 2 Backend, 3 Card, 4 Radar, 5 Scope, 6 Hex wall, 7 Terminal. (`/t` runs
the real full-screen saver for 9 seconds, which does take over the display; use `/render` instead.)

## Sources

`Program.cs` (modes, lock), `Theme.cs` (what each one says and its colours), `Scenes.cs` (glitch,
alert, radar, scope, hex wall, terminal), `Saver.cs` (the window, scene director, graph). One set of
sources builds both programs; the program's name picks the theme (a name containing "Charge" is
Charge Lock). `build.ps1` compiles them with the C# compiler that ships with Windows, so nothing
else needs installing.

Limits: Windows has no way to show live content on its own lock screen (Win+L still shows the
normal lock screen). These replace that with a screensaver that locks on wake instead.
