# Charge Lock

A live control room for electricity and electric charging in a real city (Zurich by default). The map is
real (OpenStreetMap: streets, buildings, rails, rivers, the real charging stations, substations, power
lines and power plants). The numbers are made up, but they follow one consistent simulation, so what the map
shows and what the graphs show always agree.

## The day

A grid day runs in 20 minutes of real time (72 times faster than the clock). It starts at a random hour,
with the graphs already full of history. It drives everything:

- **Demand.** Night valley, morning ramp, midday, the evening peak. Every substation follows its own curve
  (homes, offices and shops, industry).
- **Generation.** Nuclear and river hydro carry the night; solar follows the sun and the clouds (and can
  push a substation into exporting at midday); storage hydro, gas and imports cover the evening peak; a surplus
  pumps water uphill and is exported. Spot price and the CO2 of the mix move with it (cheap at midday, dear in
  the evening).
- **Charging.** Few cars charge at night, many in the evening. A car drives to a site, waits in the queue if it
  is full, plugs in, charges along a real curve (constant power, then it tapers off as the battery fills) and
  drives on. Each site shares out what its grid connection allows, and the grid asks the charge points to back
  off when a substation nears its limit or the frequency drops (smart charging).
- **Events.** An evening peak that pushes a substation to its limit (amber, then red) until the system hands
  load to a neighbour and holds charging back; a big plant that trips (frequency dips, batteries and smart
  charging respond); a feeder that drops out and its load is rerouted over the tie lines; connectors that fault
  and come back.

## Display 1: the energy map

A director changes the view every 20 to 40 seconds, so the map is never the same for long. The camera glides
between views like a satellite, and the layers fade in and out:

| View | What you see |
| --- | --- |
| Power flow | Lines along the streets with dots that run with the power (more dots, faster for more MW), substations sized by load and coloured by load percent, the big plants outside the map as arrows at the edge with their output and what the city draws from them, rooftop solar lit by the sun; sometimes the whole city, sometimes a district |
| Charging network | Every charge point coloured by use (free, charging, queue, fault, smart charging active) with live kW, cars heading for chargers with their route, a soft glow where demand is, a ring at every new session |
| Charging hub | A close-up of one hub from above: bays, cars queueing, pulling in, cable beams, battery rings filling along the charging curve, power bars, the transformer loading, and a card with the charge curve of the followed car |
| Peak load | A substation filling up, its charge points held back, the load shifted to a neighbour over a tie line, relief |
| Grid disturbance | A plant trip (frequency, batteries, smart charging) or a feeder trip (rerouted load) |
| Rail traction | Trains and trams, glowing with the power they draw from the overhead line |

The cards on the right say what the view is about, the box bottom right shows the grid clock, the day's
load, the mix, price, CO2 and frequency, the box bottom left is the live event feed, and the "session locked"
message stays in the top left corner.

## Displays 2 and 3: live graphs

Charts that scroll every second, with units and axes (the map is never repeated):

- **Display 2, the power grid.** Generation mix by source (stacked area), load against forecast, grid
  frequency around 50 Hz with the tolerance band, spot price over the day, carbon intensity gauge, substation
  load bars with thresholds, battery and smart charging response, cross-border flows, largest generators,
  alarm timeline and list, a system schematic.
- **Display 3, the charging network.** Charging power by kind (AC, DC fast) against what the cars want, active
  sessions and sessions started per 15 minutes, connector state donut, charging power by hour of the day,
  battery charge histogram of the cars charging, how busy the biggest sites are by hour (heat map), energy
  and sessions counters, the charge curve of a live session, the OCPP message stream and its rate, a site
  schematic.

Hotkey: **Ctrl+Alt+E** starts it now. By default it is also the idle screensaver (after 10 minutes); if
Hacker Lock holds that slot, only one of them can start by itself.

## Other cities

    pwsh -File make-city.ps1 -Name Bern                find the place by name
    pwsh -File make-city.ps1 -Here -Use                the place Windows says you are at now

`make-city.ps1` downloads the map from OpenStreetMap into `city\<name>`; `-Use` makes it the one shown (then run
`install.ps1` again so the map is copied to the installed program). It is the only thing that uses the network,
and only when you run it. The saver itself never connects to anything. A city with few stations or substations
on the map gets some made up ones. Map data (c) OpenStreetMap contributors, ODbL.

## Files

| File | What it is |
| --- | --- |
| `Program.cs` | Command line modes, the lock on wake, error handling |
| `Saver.cs` | The window, one per display, colours (every colour goes through clamping helpers), shared parts |
| `Sim.cs` | The simulation: the day clock, cars, trains, charging sites, queues, charging curves, smart charging |
| `Power.cs` | Substations, feeders along the streets, infeeds, generation, frequency, price, CO2, the events |
| `Series.cs` | The one-sample-a-second windows the graphs read |
| `MapScene.cs` | Display 1: the map pictures, the camera, the director, the layers |
| `MapHub.cs` | Display 1: the hub close-up, peak and trip markings, the cards |
| `Charts.cs`, `Dash.cs` | Displays 2 and 3: chart parts and the two dashboards |
| `Roads.cs` | The street and rail networks and shortest ways over them |
| `CityData.cs` | Reads the city files |
| `tools\MakeCity.cs`, `make-city.ps1` | Download a city from OpenStreetMap |
| `city\` | The map data (gzipped) |
| `build.ps1`, `install.ps1`, `uninstall.ps1`, `set-lock.ps1` | Build, install (to `%LOCALAPPDATA%\ChargeLock`), remove, and the lock switch |

## Testing without taking over the screen

`ChargeLock.exe /render shot.png 0 20` draws display 1 after 20 seconds of animation into a picture (scene 0 map,
1 power grid, 2 charging network); a fifth argument folder saves a picture every half second, and the word
`time` as that argument writes how long a frame takes. No window is created. `/t` runs the real full-screen
saver for 9 seconds. Errors go to `%LOCALAPPDATA%\ChargeLock\error.log` (next to the program in a `/render`), and
Windows is locked, never left open. A drawing error in a rare corner skips that frame and is logged; only a steady
stream of them ends the saver.

For tests there are environment variables: `CHARGELOCK_HOUR` (hour to start at), `CHARGELOCK_VIEW` (map views in
order, `0` flow, `1` network, `2` hub, `3` peak, `4` disturbance, `5` rail), `CHARGELOCK_VIEWSECS`,
`CHARGELOCK_EVENT` (seconds between events), `CHARGELOCK_EVENTKIND` (0 peak, 1 plant trip, 2 feeder trip),
`CHARGELOCK_SPEED` (day speed, default 72).

Install: `pwsh -File install.ps1`. The lock on wake starts off while testing (`set-lock.ps1 on` turns it on).
The map is real; the charging, the loads, the generation and everything else on it are made up.
