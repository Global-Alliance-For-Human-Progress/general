# Hacker Lock

A live "hacking" screensaver for Windows in the style of Person of Interest. Matrix rain, a hacking
terminal and, in the middle of it, the Machine: a brain that watches everyone and sends help.

- **The brain.** The graph is a brain. The numbers under watch are its neurons, fed by data hubs
  (cameras, cell towers, transit, facial match, network, satellite, license plates, voice) round a
  glowing core, "THE MACHINE". Signals fire along the synapses all the time and new numbers arrive.
  Numbers are marked like in the show: white irrelevant, yellow relevant (in brackets), blue asset,
  red threat.
- **It finds a threat and sends agents.** The Machine picks out a number as a threat (violent crime,
  hostage situation, terrorist cell and so on), traces it back to the core in red, works out a
  response and dispatches the nearest blue assets through the network with an ETA. When they are on
  site a reticle closes in, the threat is neutralised (or recruited as an asset) and the assets
  withdraw. A card by each threat shows its type, confidence, stage and progress, the side list shows
  each number's status, and the feed narrates every step ("ASSET 9608 DISPATCHED TO 6792. ETA 04:24").
- **Status corner.** Subjects analyzed, threats active, assets deployed, numbers received and
  threats resolved.
- **The rest.** The feed carries the Machine's analysis lines with quotes from the show's opening
  narration, next to the radar, scope, hex wall and terminal scenes.

Hotkey: **Ctrl+Alt+H** starts it now. By default it is also the idle screensaver (after 10 minutes).

The engine (scenes, glitches, radar, scope, lock switch and so on) is shared with Charge Lock and
lives in `../screensaver_core`; read its README for what each display shows and how to test.

## This folder

| File | What it is |
| --- | --- |
| `ThemePoi.cs` | Everything Hacker Lock says: feed lines, commands, alert headlines, the show's quotes |
| `SaverBrain.cs` | The brain: its layout, the firing signals, the threats and the assets sent after them (plugs into the shared engine) |
| `build.ps1` | Builds `HackerLock.exe` and `.scr` (shared engine plus this theme and brain) |
| `install.ps1` | Installs it, makes it the idle screensaver (`-NoIdle` to skip that) |
| `uninstall.ps1` | Removes it and restores your original screensaver settings |

Install: `pwsh -File install.ps1`. It installs to `%LOCALAPPDATA%\HackerLock`. The lock on wake
follows the shared switch (`../screensaver_core/set-lock.ps1 on|off`), which starts off while testing.
Everything on screen is made up.
