# Hacker Lock

A Person of Interest style screensaver, built up one step at a time.

## Where it is now: step 7

- **Display 1** is a real city seen from above: Midtown Manhattan, New York, from OpenStreetMap (the streets, buildings, parks,
  rivers, bridges and zebra crossings are where they really are; map data (c) OpenStreetMap contributors, ODbL, in
  `city\newyork`, made by `..\charge_lock\make-city.ps1`). Thousands of people and cars move along the real streets,
  people on the pavement and cars in their lane, each on the right of the way they go, at about 40 km/h and a brisk walk.
  Real junctions with at least three streets and a real street among them have traffic lights (two phases of a 30
  second round): cars stop at a red and queue behind each other, people wait at the kerb for the green, and the lights
  are drawn at the stop lines. At junctions without lights the car nearer to it goes first. The Machine puts a box round
  every person and car (white irrelevant, yellow relevant, red threat) and writes the number of the relevant ones. Four live
  charts scroll at the bottom right (people and cars in view, numbers classified a second, match confidence, network traffic).
- **The Machine analyses, breaks in, decides, and starts again.** The camera starts far out over the whole city with three
  candidate places turning up, each placed by the three cell towers that hear the phone (lines from the towers with their
  signal strength). It dives in on the first, picks out a person, compares them with the target (a percentage climbing, then
  NO MATCH), pulls out and dives in on the second, then the third is the target: MATCH, a box closing in on them, their file
  top right and a terminal breaking into their phone step by step. Then the disposition: a threat is either **neutralised**
  (the nearest field asset is sent over the real streets, with its route, a flashing light and an ETA, arrives and the
  subject is neutralised) or the file is **handed off** to a law enforcement or intelligence agency (NYPD, FBI or the NSA:
  packaging, transmitting with packets running out of the picture, received, with a case number); somebody who is only
  relevant is handed off. Then the camera pulls back out and it all starts again somewhere else.
- **Assets.** Fourteen of the Machine's own people are in the field all the time, spread over the city on foot and in
  cars, each a blue diamond with its name; display 2 lists what each is doing.
- **Vehicles are arrowheads** pointing the way they go and people are dots, with a box and a number on each.
- **Display 2 and up** show what the Machine knows, all of it moving: the counters, the list of numbers as they are
  classified, a map of the city with every person and car as a moving dot and a frame where display 1 is looking, scrolling
  charts of people and vehicles in view and how many are classified every second, the subject, what the Machine is doing
  now and the break-in as it goes.
- The "session locked" message is in the top left corner of every display and waking any display locks Windows.

Hotkey: **Ctrl+Alt+H** starts it now. By default it is also the idle screensaver (after 10 minutes).

## Files

| File | What it is |
| --- | --- |
| `Program.cs` | Command line modes, the lock on wake, error handling |
| `RealCity.cs` | The real city: the map data, the network of real streets with its traffic lights, and the big picture painted from them |
| `City.cs` | The people and cars on the streets, the boxes, what the Machine does (survey, analyse, find, break in) and the camera |
| `Intel.cs` | What the Machine knows (counters, the list of classified numbers, the subject) and display 2 |
| `Saver.cs` | The window, one per display, the colours and fonts, the "session locked" corner |
| `build.ps1`, `install.ps1`, `uninstall.ps1`, `set-lock.ps1` | Build, install (to `%LOCALAPPDATA%\HackerLock`), remove, and the lock switch |

## Testing without taking over the screen

`HackerLock.exe /render shot.png 0 5` draws the scene into a picture (no window is created, so it never appears on
screen); a fifth argument folder saves a picture every half second. `/t` runs the real full-screen saver for 9 seconds.
Errors go to `%LOCALAPPDATA%\HackerLock\error.log`.

Install: `pwsh -File install.ps1`. The lock on wake starts off while testing (`set-lock.ps1 on` turns it on).
