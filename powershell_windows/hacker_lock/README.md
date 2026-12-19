# Hacker Lock

A live "hacking" screensaver for Windows: Matrix rain and a fake terminal, with Person of Interest
touches layered on top. A live relationship graph of numbers (nodes coloured white irrelevant, yellow
relevant, red threat, blue asset) is pulled into shape like a real force-directed graph; every few
seconds a trace follows the links from one number to another and classifies the one it reaches. Plus
the Machine's analysis feed, a CAM/REC header, and lines from the show's opening narration. The moment
you wake it, the app locks Windows with the same call Win+L uses, so your sign-in (password or PIN) is
always asked for. It does not rely on Windows' own "lock on wake" setting, which skips the lock if you
wake within a few seconds.

**Each display shows something different**, as one extended screen rather than copies:

| Display | Shows |
| --- | --- |
| Primary | Matrix rain, hacking terminal, relationship graph behind it, SESSION LOCKED |
| Next (left to right) | RELATIONSHIP GRAPH: a large live graph over dimmed Matrix rain, with a live subject list (threats first) |
| Next | NETWORK: a full-height terminal beside a drifting node graph |
| Next | NUMBERS: rain with a "number received" card and analysis bars |

A fifth display starts the cycle again from RELATIONSHIP GRAPH. Every extra display has a slim "SESSION
LOCKED" bar at the bottom, and waking any display wakes them all.

- **Start it now:** Ctrl+Alt+H (a Start Menu shortcut running `HackerLock.exe /lock`, which sends
  Windows the same message it sends when the idle timer runs out).
- **Starts by itself:** after 600 seconds idle. Change it in Windows Screen Saver Settings.
- **Wake it:** move the mouse or press a key, then sign in.
- **Test without locking:** `HackerLock.exe /t` runs for 9 seconds and exits. Add a file name and a
  role to preview one layout on a single display: `HackerLock.exe /t shot.png 2` saves a picture of
  just its own window.

Install: `pwsh -File install.ps1`  
Remove (restores your old settings): `pwsh -File uninstall.ps1`

Built with the C# compiler that ships with Windows, so nothing else needs installing.

Limits: Windows has no way to show live content on its own lock screen (Win+L still shows the
normal lock screen). This replaces that with a screensaver that locks on wake instead.
