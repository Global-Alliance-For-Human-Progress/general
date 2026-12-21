# Hacker Lock

A Person of Interest style screensaver, built up one step at a time.

## Where it is now: step 5

- **Display 1** is a made up city seen from above (districts with their own street grids, avenues and a ring road, a river
  and a lake, parks, lots and buildings), with thousands of people and cars on its streets. Every crossing has a traffic
  light (two phases of a 30 second round, each crossing a little out of step): cars stop at a red and queue behind each
  other, people wait at the kerb for the green, and the lights are drawn at the crossings. People keep to the pavement and
  cars to their lane, at about 40 to 60 km/h.
- **The Machine analyses, then breaks in, then starts again.** The camera starts far out over the whole city with a radar
  sweep and three candidate places turning up. It dives in on the first, picks out a person, compares them with the target
  (a percentage climbing, then NO MATCH), pulls out and dives in on the second, then the third is the target: MATCH,
  a box closing in on them, their file (number, name, class, where, speed, time) top right and a terminal breaking into
  their phone step by step (silent message, handshake, exploits, one refused and retried, root access, contacts, messages,
  location history, microphone, COMPROMISED). Then the camera pulls back out over the city and does it all again somewhere
  else. Every person and car carries a box and a number (white irrelevant, yellow relevant, red threat).
- **Display 2 and up** show what the Machine knows: the counters, the list of numbers as they are classified, how many are
  classified every second, the subject, what the Machine is doing now and the break-in as it goes.
- The "session locked" message is in the top left corner of every display and waking any display locks Windows.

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
