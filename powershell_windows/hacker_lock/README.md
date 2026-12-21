# Hacker Lock

A Person of Interest style screensaver, built up one step at a time.

## Where it is now: step 4

- **Display 1** is a made up city from above (districts with their own street grids, avenues and a ring road, a river and
  a lake, parks, lots and buildings) with the camera drifting over it and thousands of people (white dots) and cars (amber
  bars) on its streets. They keep to the streets that are really there, people on the pavement and cars in their lane, each
  going its own way on its own side, and they keep their distance, stop behind the one in front, give way at crossings (the one nearer to it goes first), and do not turn or turn round into someone. Cars go at about 40 to 60 km/h and people at a brisk walk. The Machine puts a box
  round every one of them (white: irrelevant, yellow: relevant, red: threat) and writes the number of the relevant ones.
  Every half minute or so it picks one person who matters, the camera goes to them and follows them for a while, with
  their trail behind them and their file (number, name, class, where, speed, how long) top right, then lets go.
- **Display 2 and up** show what the Machine knows: the counters (numbers classified, relevant, threats, people and
  vehicles in view), the list of numbers as they are classified (time, number, name, district, class), how many are
  classified every second, and the subject being followed now.
- The "session locked" message is in the top left corner of every display and waking any display locks Windows.
  The next steps are added one by one (breaking into the subject's phone, then the rest).

Hotkey: **Ctrl+Alt+H** starts it now. By default it is also the idle screensaver (after 10 minutes).

## Files

| File | What it is |
| --- | --- |
| `Program.cs` | Command line modes, the lock on wake, error handling |
| `City.cs` | The city: the layout, the painting of the big picture, the people and cars, the boxes and the camera following one person |
| `Intel.cs` | What the Machine knows (counters, the list of classified numbers, the subject) and display 2 |
| `Saver.cs` | The window, one per display, the colours and fonts, the "session locked" corner |
| `build.ps1`, `install.ps1`, `uninstall.ps1`, `set-lock.ps1` | Build, install (to `%LOCALAPPDATA%\HackerLock`), remove, and the lock switch |

## Testing without taking over the screen

`HackerLock.exe /render shot.png 0 5` draws the scene into a picture (no window is created, so it never appears on
screen); a fifth argument folder saves a picture every half second. `/t` runs the real full-screen saver for 9 seconds.
Errors go to `%LOCALAPPDATA%\HackerLock\error.log`.

Install: `pwsh -File install.ps1`. The lock on wake starts off while testing (`set-lock.ps1 on` turns it on).
