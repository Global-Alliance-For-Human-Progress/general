# Hacker Lock

A screensaver that looks like somebody is hard at work at a wall of terminals. Everything on it is made up: it is only meant
to look busy, not to be real output of real tools or about a real target.

- **A tmux style wall.** Every display is tiled into panes (a different layout on each display), with a status bar at the
  bottom (`[ops] 0:capture* 1:monitor- ...`, host and time). One pane at a time is the active one (green border, blinking block
  cursor); the others show a hollow cursor.
- **Slow enough to read.** The output of a session runs at half speed and no line comes faster than about one every 0.14 seconds, so logs
  and dumps scroll at a pace that looks like a person watching them (typing speed is unchanged).
- **Progress bars that behave.** A progress bar (the archive being opened, the sweep, the file copy, the build percentage) never
  ramps up smoothly: it runs fast for a while, then slow, sticks at some odd percentage for a few seconds (the rate drops and the ETA
  grows while it does), bursts ahead, crawls over the last per cent and sometimes hangs at 99% before it finishes.
- **Sessions that look typed.** Each pane types a command at a human speed (with the odd hesitation), then its output arrives
  line by line: a packet capture, a hex dump, an archive being opened block by block with a progress bar, a system monitor that
  redraws in place, a log being followed, a disassembly, a compile, a sweep of a made up network, files being copied, a table of
  link status, a stream of data. When one ends the pane is cleared and another starts. Colours follow the usual terminal palette.
- **A machine that looks at people.** One pane on display 1 is not a terminal: a real city seen from above. The map is OpenStreetMap
  (every street, building, park and river, with the street names) of London, Paris, Berlin, Tokyo, Hong Kong or Sydney, a different
  one each run. People walk the real pavements and cars drive the real streets (not the motorways for people), each in a box. The
  camera decides what to do: it sweeps across the city in one of eight directions (E, SE, S, SW, W, NW, N, NE) but only over built up
  streets, now and then pulls back to an overview and moves in on another district, picks somebody, zooms in on them, follows them while
  the machine closes in, builds up a file (a number, a name, face, gait, phone, associates, prior record, each with a bar) and sorts them:
  irrelevant (most), relevant (yellow, with a reason) or threat (red). It does not always work: the face is not resolved, the subject
  is lost (rings spread out from the last place seen, a few wrong candidates are tried and thrown out), the signal degrades, and the
  machine never gives up: it keeps retrying (less and less likely to fail) until it works. Now and then it hunts for one named target:
  a banner says who and where they were last seen, people light up with a match percentage and are rejected, and the search ends either
  with a lock on the target or with TARGET NOT FOUND. Every lock looks different (shrinking brackets, a turning reticle, a trail with a
  projected path that follows the streets they will really take, or facts on lines coming out of the subject), and the timings change
  each time. A threat is never left alone: law enforcement assets (one or two patrol cars, now and then a tactical van, a drone, rarely a helicopter, all at realistic speeds: about 40 km/h for a patrol car, ordinary traffic slower and slower on smaller streets and round roundabouts; the route a patrol car will take to the subject is drawn on the streets) are dispatched from out of view, the cars drive the real streets to the subject by the quickest route (never a footpath, never off the road, slower on small streets and round sharp corners, and they stop on the street at the nearest point to the subject; if a car has no way there, a drone goes instead) (shown at the edge of the map with their time to go while they are still out of view), the assets are marked on the map (blue brackets, a pulsing ring while they are on the way, a tag with their time to go), and the camera keeps the threat and the units in view together: it pulls back while they are far and moves in as they close, and stays on the subject until they are contained and then neutralized. The other traffic gives way: cars pull over to the kerb and stop for a unit coming up behind them or heading at them (oncoming, crossing), queue behind one that has stopped and follow one that is moving instead of driving through it, and the unit swings out round them; the street is closed around a threat being contained: cars heading into that zone stop outside it and queue up behind each other, a traffic jam that pulls away gradually, front car first, once the units have left; cars go round a roundabout one way only (anticlockwise, like the traffic keeps to the right); the wording is a police one (wanted, of interest, scene secured, in custody, BOLO); a suspect's car is not left in the street: once they are in custody an officer drives it away (one from the helicopter, which sets down and waits for him, if there is one); people stand back from the units and do not walk into a threat being contained. Then it zooms out and moves on. A threat found in the background (while the machine sorts everybody in view) takes over the camera too: it drops what it was doing and goes to them (`THREAT FOUND`); if it is already on a threat, the new one is next. A note in the corner says what the
  camera is doing (`SWEEP NE`, `OVERVIEW`, `LOCKING ON`, `TRACKING`), the zoom and the sector. Everybody else is sorted in the
  background, and what has been sorted scrolls down the side. The people, cars, names and numbers are made up; the map is not.
- **No repeats.** There are 24 kinds of session. No two panes run the same kind at once, a kind is not picked again until about
  ten others have been, and kinds that look alike (logs, monitors, code, progress bars, network) are spread over the screens. Inside
  a session nothing comes twice before everything else has come once (log messages, kernel messages, and so on).
- **Made up network.** Addresses are in private ranges and the host names are invented (`edge02`, `vault05`); the same ones come
  back in the different panes.
- **Lock.** The "session locked" box stays in the top left of every display. Waking any display locks Windows with the same call
  Win+L uses (unless it is switched off with `set-lock.ps1`).

## Files

| File | What it is |
| --- | --- |
| `Program.cs` | Command line (`/s` run, `/c` settings, `/p` preview, `/t` test, `/render`, `/lock`) |
| `Saver.cs` | One window per display, the lock box, waking up |
| `Term.cs` | The panes: text with colours, typing, wrapping, redrawing in place, the layouts and the status bar |
| `Scripts.cs`, `Scripts2.cs` | What each pane runs (24 kinds), how the next one is chosen, and the made up network |
| `Analysis.cs` | The machine that looks at people (the one pane that draws itself): the street network, the people on it, the camera and the drawing |
| `Map.cs` | Reads a city pack from `city\` (buildings, roads with names, water, parks) and cuts it into squares so only what the camera sees is drawn |
| `city\` | The six city packs (gzipped, from OpenStreetMap, made by `charge_lock\make-city.ps1`; map data (c) OpenStreetMap contributors, ODbL) |
| `build.ps1`, `install.ps1`, `uninstall.ps1`, `set-lock.ps1` | Build, install (to `%LOCALAPPDATA%\HackerLock`), remove, and the lock switch |

`HackerLock.exe /render shot.png 0 6` draws display 0 (the number picks the layout) into a picture after 6 seconds, with no window.
Errors go to `%LOCALAPPDATA%\HackerLock\error.log`. Built with the C# compiler that ships with Windows, so no SDK is needed.
