# screensaver_core

The shared engine behind **Hacker Lock** (`../hacker_lock`) and **Charge Lock** (`../charge_lock`).
Each screensaver builds this together with its own theme into its own program, so the two never
have to be kept in sync by hand.

## What it does

Live "hacking" screensavers for Windows: Matrix rain and a fake terminal, spread across every
display as one extended screen. **Each display always shows the same kind of scene**, so screen 1
is always the main scene, screen 2 the graph, and so on:

| Display | Scene | What it is |
| --- | --- | --- |
| 1 | Main | Rain, the live graph (Hacker Lock: the Machine's brain, Charge Lock: the map) behind it, a log panel in a random corner, and a lock message that wanders across the screen |
| 2 | Graph | The large live graph over dimmed rain with a live list (left or right at random) |
| 3 | Radar | Rain falling behind a radar: compass ring, drifting contacts with trails that light up as the sweep passes, lock-ons, a live contact table, a feed panel, and a sector scan that runs its sweeps to 100%, reports a result and starts again |
| 4 | Backend | A full-height event feed beside drifting nodes that flare red |
| 5 | Scope | Five to eight oscilloscope channels, each a different signal, with the odd spike |
| 6 | Hex wall | Columns of memory dump scrolling at different speeds, hot rows, and a roaming scan box that scans to 100% and reports a match |
| 7 | Terminal | Commands typed a character at a time, then bursts of output and progress bars |
| 8 | Card | A number or a charging session worked through step by step to a result |

A ninth display starts the list again. What happens inside a scene is random:

- **Real progress.** Scans and jobs run from 0% to 100% at an uneven pace (they speed up and stall),
  then turn into a result line. A few fail instead. Nothing sits on a random percentage.
- **A living graph.** In Hacker Lock threats appear, are traced and answered by assets; in Charge Lock cars drive and power flows. Several
  power flows run at once, and the camera slowly zooms and pans. Hacker Lock steers its own camera: it
  stays on a still overview and zooms in on each threat (see `../hacker_lock`). A theme can ask for a
  calm screen (`Theme.Calm`, used by Hacker Lock): no rain behind the map, a fixed lock message, no random
  glitches or alerts.
- **Glitches and alerts.** Random screen glitches, and every 3 to 8 minutes a red alert interrupts for
  8 to 13 seconds before the display goes back to its own scene.
- **The rain** speeds up, slows down and surges.

## The lock switch

Waking the screensaver either just closes it or locks Windows (the same lock as Win+L, so your
sign-in is asked for). It starts **off** while testing:

    pwsh -File set-lock.ps1 on      (or off)

That writes `%LOCALAPPDATA%\LockSavers\lock.txt` and sets Windows' own "On resume, display logon
screen" to match. With no file, the lock is on. The same switch covers both screensavers.

## Testing without taking over the screen

`HackerLock.exe /render shot.png 4 6` draws scene 4 (radar) after 6 seconds of animation into a
picture file. No window is created, so it never appears on screen or steals keystrokes. Scene
numbers: 0 Main, 1 Graph, 2 Backend, 3 Card, 4 Radar, 5 Scope, 6 Hex wall, 7 Terminal. (`/t` runs
the real full-screen saver for 9 seconds, which does take over the display.)

If the program hits an error it never leaves a dialog on screen: it writes
`%LOCALAPPDATA%\LockSavers\error.log`, locks Windows (when the lock is on) and quits.

## Files

| File | What it is |
| --- | --- |
| `Program.cs` | Command line modes, the lock, error handling |
| `Theme.cs` | What a theme provides (fields, colours, helpers); each screensaver adds its own `Theme.Create()` |
| `Scenes.cs` | Glitch, alert, radar, oscilloscope, hex wall, typing terminal, progress jobs |
| `Saver.cs` | The window, one per display, the graph, backend, card and panels |
| `build-common.ps1`, `install-common.ps1` | Shared build and install steps the two folders call |
| `set-lock.ps1` | The lock switch |

Settings shared by both screensavers live in `%LOCALAPPDATA%\LockSavers` (`lock.txt`, `prev.json`
with your original screensaver settings, `error.log`). Each screensaver installs to its own folder
under `%LOCALAPPDATA%`. Built with the C# compiler that ships with Windows, so nothing else needs
installing.

Limits: Windows has no way to show live content on its own lock screen (Win+L still shows the
normal lock screen). These replace that with a screensaver.
