# Hacker Lock

A Person of Interest style screensaver, built up one step at a time.

## Where it is now: step 3

Display 1 shows a made up city from above, painted once into one big picture (about 5,000 x 3,000 pixels): districts that
each have their own street grid (turned a different way, blocks of a different size, some streets that stop part of the
way), wide avenues and a ring road across them, a river and a lake, parks, and lots and buildings along every block. The
middle is dense and it thins out towards the edges. The camera drifts slowly over it, and thousands of people (white dots) and cars (amber bars) move along its streets:
they keep to the streets that are really there, turn at some crossings and turn round where a street ends or the river is.
They come up near the camera, so the screen is always busy. The other displays are black. The
"session locked" message is in the top left corner and waking any display locks Windows. Nothing else yet; the next steps
are added one by one (the white boxes and labels on the people, then the subject).

Hotkey: **Ctrl+Alt+H** starts it now. By default it is also the idle screensaver (after 10 minutes).

## Files

| File | What it is |
| --- | --- |
| `Program.cs` | Command line modes, the lock on wake, error handling |
| `City.cs` | The city: the layout, the painting of the big picture, and the camera drifting over it |
| `Saver.cs` | The window, one per display, the colours and fonts, the "session locked" corner |
| `build.ps1`, `install.ps1`, `uninstall.ps1`, `set-lock.ps1` | Build, install (to `%LOCALAPPDATA%\HackerLock`), remove, and the lock switch |

## Testing without taking over the screen

`HackerLock.exe /render shot.png 0 5` draws the scene into a picture (no window is created, so it never appears on
screen); a fifth argument folder saves a picture every half second. `/t` runs the real full-screen saver for 9 seconds.
Errors go to `%LOCALAPPDATA%\HackerLock\error.log`.

Install: `pwsh -File install.ps1`. The lock on wake starts off while testing (`set-lock.ps1 on` turns it on).
