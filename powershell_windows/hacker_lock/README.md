# Hacker Lock

A live surveillance-screen screensaver for Windows in the style of Person of Interest, on every
display: tracked people with corner brackets colour-coded white (irrelevant), yellow (relevant), red
(threat) and blue (asset), a feed of fake analysis, and "YOU ARE BEING WATCHED". The moment you wake
it, the app locks Windows with the same call Win+L uses, so your sign-in (password or PIN) is always
asked for. It does not rely on Windows' own "lock on wake" setting, which skips the lock if you wake
within a few seconds.

- **Start it now:** Ctrl+Alt+H (a Start Menu shortcut running `HackerLock.exe /lock`, which sends
  Windows the same message it sends when the idle timer runs out).
- **Starts by itself:** after 600 seconds idle. Change it in Windows Screen Saver Settings.
- **Wake it:** move the mouse or press a key, then sign in.
- **Test without locking:** `HackerLock.exe /t` runs for 8 seconds and exits.

Install: `pwsh -File install.ps1`  
Remove (restores your old settings): `pwsh -File uninstall.ps1`

Built with the C# compiler that ships with Windows, so nothing else needs installing.

Limits: Windows has no way to show live content on its own lock screen (Win+L still shows the
normal lock screen). This replaces that with a screensaver that locks on wake instead.
