# Hacker Lock

A Person of Interest style screensaver, built up one step at a time.

## Where it is now: step 1

Every display is black with the "session locked" message in the top left corner. Waking any display locks Windows with
the same call Win+L uses. Nothing else yet; the next steps are added one by one.

Hotkey: **Ctrl+Alt+H** starts it now. By default it is also the idle screensaver (after 10 minutes).

## Files

| File | What it is |
| --- | --- |
| `Program.cs` | Command line modes, the lock on wake, error handling |
| `Saver.cs` | The window, one per display, the colours and fonts, the "session locked" corner |
| `build.ps1`, `install.ps1`, `uninstall.ps1`, `set-lock.ps1` | Build, install (to `%LOCALAPPDATA%\HackerLock`), remove, and the lock switch |

## Testing without taking over the screen

`HackerLock.exe /render shot.png 0 5` draws the scene into a picture (no window is created, so it never appears on
screen); a fifth argument folder saves a picture every half second. `/t` runs the real full-screen saver for 9 seconds.
Errors go to `%LOCALAPPDATA%\HackerLock\error.log`.

Install: `pwsh -File install.ps1`. The lock on wake starts off while testing (`set-lock.ps1 on` turns it on).
