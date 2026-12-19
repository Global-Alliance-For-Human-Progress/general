# Hacker Lock

A live "hacking" screensaver for Windows with Person of Interest touches. Matrix rain, a hacking
terminal, and a relationship graph of numbers coloured like the show's classifications (white
irrelevant, yellow relevant, red threat, blue asset). A trace follows the links from one number to
another and classifies the one it reaches, and the Machine's analysis lines run through the feed
with quotes from the show's opening narration.

Hotkey: **Ctrl+Alt+H** starts it now. By default it is also the idle screensaver (after 10 minutes).

The engine (scenes, glitches, radar, scope, lock switch and so on) is shared with Charge Lock and
lives in `../screensaver_core`; read its README for what each display shows and how to test.

## This folder

| File | What it is |
| --- | --- |
| `ThemePoi.cs` | Everything Hacker Lock says: feed lines, commands, alert headlines, the show's quotes |
| `build.ps1` | Builds `HackerLock.exe` and `.scr` (shared engine plus this theme) |
| `install.ps1` | Installs it, makes it the idle screensaver (`-NoIdle` to skip that) |
| `uninstall.ps1` | Removes it and restores your original screensaver settings |

Install: `pwsh -File install.ps1`. It installs to `%LOCALAPPDATA%\HackerLock`. The lock on wake
follows the shared switch (`../screensaver_core/set-lock.ps1 on|off`), which starts off while testing.
