# Charge Lock

A live view of electric charging in the whole of Switzerland: the charging stations and the drivers who
use them, and nothing else. The map is real (OpenStreetMap: streets, buildings, water, trees, crossings, the car parks
and every real charging station with its connectors). The map is dim at every scale, so the stations and the drivers stand out: every driver is a dot, every station a ring. The numbers are made up, but they
follow one consistent simulation, so what the map shows and what the graphs show always agree.

## The size of the network

The network has exactly **23,599 charge points** and **309,846 drivers**. The real stations on the map (OpenStreetMap)
come first; the rest of the 23,599 are made up and spread over the city, in small groups on the streets and bigger
ones at car parks, mostly slow (AC) with about one in eight fast (DC). Every charge point has drivers: at each
station other drivers of the network arrive so that about the share of its connectors that the hour calls for is in
use (a night valley, the commutes, a lunch bump), plug in, charge along the same curve and leave, and at a full
station a few wait. The 6,000 drivers you see on the streets are a sample of the fleet: they drive the real streets
and look for a station when their battery is low, and the "on the way" and "on the road" numbers for the whole fleet
are scaled from them. A few hundred charge points are out of service at any time. At the start the whole day before
is simulated (about six seconds).

## Where the bays are (in the simulation)

No bay floats in a box. Every charging bay is on a real car park of the city (the polygons and the mapped parking
bays of OpenStreetMap), laid out the way a car park is: rows of bays aligned with the car park (or with the bays that
are mapped in it), two rows nose to nose with an aisle between, a charger post at the head of each bay, the way in
from the street. The small stations are along the kerb of a real street, parallel to it, on the side traffic keeps to.
Real stations stand where the map says they do, the rest of the network on real car parks and kerbs, at most about
40% of a car park. The map stays dim and plain at every scale (no pictures of cars, roofs or parked cars: with thousands of drivers a dot says as much, and it keeps the picture smooth).

Cars only drive where a street is. The street is cut at the spot nearest to the car park (or to the first bay at the
kerb) and the cars turn in right there, never from some far corner across the map: a car park that is more than 30 m
from a street cars can use gets no charging bays. A car park that does not touch the street gets a driveway (painted
as asphalt with a kerb), the line of waiting cars forms along it and spills into the street, the bays the way in
crosses are left empty, and the cars in a car park use the aisle that starts at the gate. On the street they keep to
the right lane, come back to the middle at junctions and turn their nose smoothly round corners; driving in and out of
a bay takes as long as the way is long.

## The drivers and the day

The clock is the real one: the simulation starts at the actual time of day and runs at the speed of the wall clock (set
`CHARGELOCK_SPEED` to make it faster for a test). The demand follows the real hour (a night valley, the morning commute, a lunch
bump, the evening commute), a session lasts as long as a real one, and every graph shows real clock times. Before it is shown the
day before is run through at speed (a few seconds at the start), so every graph, every hour of the bar chart and every counter is
already full of history made by the same cars and stations you see. The drivers on the streets are a sample of the fleet and
their batteries run down faster than the clock so there are always some looking for a station.

- **A driver's battery runs down while the car is on the street.** When it is low the driver picks a station
  (near, not too busy, with fast chargers if the battery is nearly empty), drives there on the real streets, waits in
  the line if every connector is taken, plugs in, charges, unplugs and drives off. A driver who has waited too long
  gives up and looks for another station.
- **Charging follows a real curve:** constant power, then it tapers off as the battery fills, limited by the
  connector (AC 22 kW, DC 50 or 150 kW), by what the car can take, and by what the station's supply connection allows
  (load management holds the cars back when the station is at its limit).
- **The day drives the demand:** a night valley, the morning commute, a lunch bump, the evening commute. The batteries
  run down faster or slower so that about as many drivers are at the stations as the time of day calls for.
- **Connectors fault** now and then (ground failure, lock failure, ...), end the session that was running, and come
  back after a while.

## The look: a suit's heads-up display

Every display is drawn like the HUD of a suit (`Hud.cs`): glass panels with two cut corners, gold brackets and a small ruler on
the edge, titles with a hexagon and a rule, a hexagon grid behind the dashboards, roads drawn as a faint blue hologram, an arc
reactor that turns beside the title (and in the "session locked" box) and tick rings round the connector status ring. The land
behind the map is tinted wherever there are streets, water, towns or stations, spread over the gaps (the Alps), so no part of the
country is a black hole.

## Display 1: the map

The map is a reporting dashboard and stays on the whole country: no zooming in and out. Every station is a ring of its
connectors coloured by state (free, charging, plugging in, fault), with a purple dot for fast chargers, an orange badge for
drivers waiting, a glow where power is flowing and the drivers on the way, each with a streak behind it.

**Incidents pop up on it and get solved** (`MapOps.cs`): a connector fails, a queue forms, a station hits its limit. Each
gets a number, a marker on the station and a label, and goes through detected, diagnosing and then the control code fixes it
by itself (an OCPP reset, a rollback, a meter restart, drivers sent to the next station with room, the limit raised). The
code does not always succeed (about three faults in ten): then a technician is sent from the nearest of six depots and drives
the real roads there at about 80 km/h (in real time, so a long way takes tens of minutes; at most three are on the road at once), with the road drawn and an ETA, repairs on site, and it is solved. A connector that is fixed really comes back in the simulation.
The panel on the right is a table of the incidents (severity, number, charge point, type, state, age) with the counts of what
is open by severity, how much was solved by the code, the median time to fix and the technicians on the road.

**An operations centre look.** Everything sits in places that are laid out once, so nothing is drawn over anything else
(`MapDeck.cs`): the "session locked" message stays in the top left corner; beside it a header says how the whole system is
("ALL SYSTEMS NOMINAL" in green, "ATTENTION: 3 CRITICAL, 2 WARNINGS, BEING HANDLED" in amber, "DEGRADED: ..." in red when
availability falls under 98% or five critical faults are open) and gives availability, utilisation, the energy, the money
and the carbon saved of the day, the numbers rolling to their new value. On the right: the network card with a power
chart, the incident table, and the operators by power now. Bottom left is the operations log (slowed down so that it can be read: a line every second or two at most, a quiet one every three to five seconds, a warning or critical alarm sooner): a table of time, severity,
source and message, the newest on top, each new line sliding in with a short flash (alarms, the control code's fixes,
technicians, remote commands, the rollout of firmware, load management, queues, drivers giving up, sessions now and then).
The box bottom right shows the day clock, the drivers arriving hour by hour, the connector states and the totals.

Labels on the map are placed with a collision check against the panels and against each other: the five busiest stations
get a numbered label if there is room (a station keeps its label while it stays among the best eight), up to four incidents
get a callout, and the rest only a marker with its number. The drivers on the street are drawn faint, so the stations and
the incidents stand out. An incident ring stays on its station until it is fixed (a critical one sends out a slow ping); a
session start or stop is a thin ring that fades out.

**Severity.** Every alarm has one of four levels: INFO (blue), OK (green, something was solved), WARN (amber) and CRIT (red).
A connector fault is CRIT if it is a safety fault (ground, overcurrent, temperature) or if the control code could not fix it
and a technician is on the way, else WARN; a queue is WARN; a station at its limit is INFO.

## Displays 2 and 3: only things that move

Everything on them moves: charts that scroll every second, tables and lists whose rows change. Display 2 has a station wall
(a honeycomb, see below), display 3 a live map of every driver on the road (6,000 of them, as moving dots on the main roads:
blue driving, cyan on their way to a station, orange waiting, green charging, with a ring on the busiest stations). There is no
heat map, ranking or histogram that stays the same.

- **Display 2, the stations (the operator's wall).** Eight tiles with the numbers of the day (stations online, availability,
  utilisation, power, energy today, revenue today in CHF, CO2 avoided, mean time to repair) that roll to their new value;
  charging power by kind (AC, DC) against what the cars want; the charge point operators ranked by power now with the
  availability of their charge points; the cantons by power now; the connector status and the three power classes (AC 22,
  DC 50, DC 150) in use; the station wall with the energy of each of the last 24 hours under it; the alarms and events table with
  severity and the alarm counts of the day; the OCPP traffic (the mix of message types a second, round trip latency p50 and
  p95, a few messages as they go by); a line for each of the six busiest stations; grid load against the limits of the supply
  connections (stations by share of their limit used, and how many are held back by load management); the remote commands of
  the day (reset, unlock, change availability, trigger message, charging profile, diagnostics, firmware update) with the
  share that worked, and the firmware rollout with its progress. A status line between the title and the clock says how the
  system is.
- **The station wall** (`Wall.cs`): a honeycomb with one hex for each of about 400 stations (a sample of the network, the same ones every
  run). The fill is how many of the connectors are in use (violet for stations that are mostly fast chargers), orange is a queue, a red
  outline and dot a fault, a violet dot load management holding the cars back, and a ring spreads from a hex when a session starts
  (green) or ends (amber) there. A diagonal band of light crosses the wall every 14 seconds.
- **Display 3, the drivers.** Drivers charging and sessions started per minute, the queue and the waiting time, a table
  of the drivers charging now (plate, car, station, kW, battery), the live map of the drivers on their way and at the
  stations, the charge curve of the followed driver, how long the last sessions took (AC and DC, median and slowest tenth),
  the drivers on the way (ETA, metres, battery), and who is charging now (home canton of the plates, battery level, kind of car).

What is real and what is made up on these displays: the power, the energy, the sessions, the queues, the faults, the utilisation
and the stations are the simulation's own. The prices (CHF 0.42 a kWh on AC, CHF 0.61 on DC) and the carbon saved (0.55 kg for
every kWh, what a petrol car would have burnt) are assumptions. The operator of a station is the brand in its name; stations
without a brand are shared between the national roaming network, the utility of their canton and the small ones. A canton is
the one whose centre is nearest, so the breakdown is good enough for a bar chart and not a border. The OCPP latency follows the
message rate but is made up. The remote commands and the firmware rollout run in the background at a steady pace (the resets and
unlocks that the control code sends to fix an incident are counted too). "Today" is the time since midnight.

Hotkey: **Ctrl+Alt+E** starts it now. By default it is also the idle screensaver (after 10 minutes); if
Hacker Lock holds that slot, only one of them can start by itself.

## Switzerland, and other places

The map is the whole country (`city\switzerland`): the main roads (motorways down to tertiary roads), lakes, rivers, cities,
towns and villages and every charging station of OpenStreetMap all over Switzerland, and, in the big cities (Zurich, Bern,
Basel, Geneva, Lausanne, Lucerne, St. Gallen, Winterthur, Lugano), every street, building, car park, parking bay, tree and
crossing for about 8 x 5 km round the middle. The camera comes down from the whole country to a single bay (a dive takes
a number of pictures, each sharper than the last, so the first dive takes a while; it never comes closer than about 0.75 m a pixel). Stations outside the cities, where no
car park is mapped, get a small car park of their own beside the nearest street. The number plates are those of the cantons.

    pwsh -File make-switzerland-cities.ps1     download the big cities into data-src\<city>    (about an hour)
    pwsh -File make-switzerland.ps1            download the nation wide layers into data-src\national and merge everything
                                               into city\switzerland  (about two hours; carries on where it stopped)
    pwsh -File make-city.ps1 -Name Bern        one city on its own into city\bern (put its name in city.txt next to the settings)

They download from OpenStreetMap (through the public Overpass API) and are the only things that use the network, and only
when you run them. The saver itself never connects to anything. Map data (c) OpenStreetMap contributors, ODbL. Run
`install.ps1` again afterwards so the map is copied to the installed program.

## Files

| File | What it is |
| --- | --- |
| `Program.cs` | Command line modes, the lock on wake, error handling |
| `Saver.cs` | The window, one per display, colours (every colour goes through clamping helpers), shared parts |
| `Sim.cs` | The simulation: the day clock, the drivers and their batteries, stations, connectors, queues, charging curves, load management, faults |
| `Stats.cs` | The numbers for the graphs: counters, the last 24 hours hour by hour, finished sessions, waiting times, the followed driver |
| `Series.cs` | The one-sample-a-second windows the graphs read |
| `MapScene.cs` | Display 1: the map pictures, the camera, the director, the stations and the drivers |
| `MapAlerts.cs` | The rank of the busiest stations and their labels (placed where there is room) |
| `MapDeck.cs` | Display 1: the layout of the panels, the header with the system status, the network card, the operators, the operations log, the box with the day |
| `Ops.cs` | What an operator watches: operators and cantons of the stations, availability, utilisation, energy, money and carbon of the day, severity, the operations log, OCPP message mix and latency, remote commands and firmware rollout, grid load; the rolling numbers |
| `MapOps.cs` | The incidents on the map and how they are solved: the control code, or a technician from a depot |
| `MapHub.cs` | Display 1: the station close-up, the cards, the network box |
| `MapPaint.cs`, `Art.cs` | The ground: the dim map from far away and the aerial look close up (asphalt, markings, parked cars, roofs, trees); the car and tree pictures |
| `Hud.cs` | The heads-up display parts: glass panels, titles, the arc reactor, reticles, tick rings, the hexagon grid |
| `Lots.cs` | Where the bays are: real car parks and street kerbs, bay layout, the way in from the street |
| `Charts.cs`, `Dash.cs`, `Traffic.cs` | Displays 2 and 3: chart parts, the two dashboards and the live map of the drivers (display 3) |
| `Wall.cs` | The station wall on display 2 |
| `Roads.cs` | The street network and shortest ways over it |
| `CityData.cs` | Reads the city files |
| `tools\MakeCity.cs`, `make-city.ps1`, `make-switzerland-cities.ps1` | Download a city (or the big Swiss cities) from OpenStreetMap |
| `tools\MakeCountry.cs`, `make-switzerland.ps1` | Download the nation wide layers and merge the cities into the map of Switzerland |
| `city\` | The map data (gzipped) |
| `data-src\` | The downloaded packs the map is merged from (not in git; made by the scripts above) |
| `build.ps1`, `install.ps1`, `uninstall.ps1`, `set-lock.ps1` | Build, install (to `%LOCALAPPDATA%\ChargeLock`), remove, and the lock switch |

## Testing without taking over the screen

`ChargeLock.exe /render shot.png 0 20` draws display 1 after 20 seconds of animation into a picture (scene 0 map,
1 stations, 2 drivers); a fifth argument folder saves a picture every half second, and the word `time` as that
argument writes how long a frame takes. No window is created. `/t` runs the real full-screen saver for 9 seconds.
Errors go to `%LOCALAPPDATA%\ChargeLock\error.log` (next to the program in a `/render`), and Windows is locked,
never left open. A drawing error in a rare corner skips that part of the frame and is logged; only a steady stream
of them ends the saver.

For tests there are environment variables: `CHARGELOCK_HOUR` (hour to start at), `CHARGELOCK_VIEW` (map views in
order, `0` all stations, `1` district, `2` station, `3` follow a driver, `4` the road to a station),
`CHARGELOCK_VIEWSECS`, `CHARGELOCK_SPEED` (day speed, default 1: real time), `CHARGELOCK_WARM` (hours of the day before to
simulate at the start, default 24), `CHARGELOCK_SIZE` (e.g. `1536x864`, the size of a picture).

Install: `pwsh -File install.ps1`. The lock on wake starts off while testing (`set-lock.ps1 on` turns it on).
The map is real; the charging, the drivers and everything else on it are made up.

## Starting

The map is read, the road network built, the 23,599 charge points placed and half a day before the start run in the
background (about 15 seconds) while every display shows a loading screen: the country coming together, a dot for every
charge point as it is placed, a sweep, and how far it has got. Waking the screen during that locks Windows as usual.
The pictures of the map for the camera dives are painted by a thread of their own, so the screen never waits for one.

## Activity all over the country

The drivers on the map start in the cities (next to the buildings) and spread over the whole country, one cell of roads as
likely as the next, so Valais, Graubuenden, central Switzerland and Ticino have drivers on the road too. The rings and glows on
the map are shared out a few to a cell, the busiest first, so the middle and the south light up as much as the cities, and a
session at a station with few stations around it is shown as a ring more often than one in a city.
