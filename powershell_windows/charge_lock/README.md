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

A day runs in 20 minutes of real time (72 times faster than the clock). It starts at a random hour, after the
whole day before it has been simulated (a few seconds at the start), so every graph, every hour of the heat map and
every counter is already full of real history.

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

## Display 1: the map

A director changes the view every 10 to 40 seconds. The camera glides between views like a satellite (it pulls out
and dives in again, never cuts):

| View | What you see |
| --- | --- |
| All stations | Every station as a ring of its connectors, each coloured by state (free, charging, plugging in, fault), a purple dot for stations with fast chargers, an orange badge for drivers waiting, a glow where power is flowing, the drivers on the way with their route |
| District | A part of the city with its stations labelled (name, connectors in use, kW) |
| Charging station | A close-up from above: the bays, drivers queueing, pulling in, the cable beam, the battery ring that fills along the charging curve, the power bar, and a card with the station and the charge curve |
| Following a driver | One driver from the road to the connector and away: a route that fits on the screen, the camera sliding to the station as he gets there, then the close-up while he plugs in and charges, then he drives off. The dashboards follow the same driver |
| The road to a station | A sweep along the street the drivers take to one station, with the drivers heading there |

What is happening is called out on the map: a connector that has just failed, a queue forming, load management holding a station back, a station at its peak or with every connector in use. Each one rings the station, points a line at it and says what and where for a few seconds, and on the overview the three busiest stations carry a rank (#1 to #3).

The card on the right says what the view is about, the box bottom right shows the day clock, the drivers arriving
hour by hour, the connector states and the totals, the box bottom left is the live event feed (drivers plugging in,
sessions done, queues, drivers giving up, faults), and the "session locked" message stays in the top left corner.

## Displays 2 and 3: only things that move

Everything on them moves: charts that scroll every second, tables and lists whose rows change, and a live map of every
driver on the road (6,000 of them, as moving dots on the main roads: blue driving, cyan on their way to a station,
orange waiting, green charging, with a ring on the busiest stations). There is no heat map, ranking or histogram that
stays the same.

- **Display 2, the stations.** Charging power by kind (AC, DC) against what the cars want, power by station now, connector
  status, the live map, a line for each of the six busiest stations, free charge points and out of service as scrolling charts, and the OCPP message stream. The event log is only on display 1, nothing is shown twice.
- **Display 3, the drivers.** Drivers charging and sessions started per minute, the queue and the waiting time, a table
  of the drivers charging now (plate, car, station, kW, battery), the live map of the drivers on their way and at the
  stations, the charge curve of the followed driver, a scrolling chart of the drivers on the way, and the drivers on the way (ETA,
  battery).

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
| `MapAlerts.cs` | The callouts on the map (faults, queues, load management, peak load) and the rank of the busiest stations |
| `MapHub.cs` | Display 1: the station close-up, the cards, the network box |
| `MapPaint.cs`, `Art.cs` | The ground: the dim map from far away and the aerial look close up (asphalt, markings, parked cars, roofs, trees); the car and tree pictures |
| `Lots.cs` | Where the bays are: real car parks and street kerbs, bay layout, the way in from the street |
| `Charts.cs`, `Dash.cs`, `Traffic.cs` | Displays 2 and 3: chart parts, the two dashboards and the live map of the drivers |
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
`CHARGELOCK_VIEWSECS`, `CHARGELOCK_SPEED` (day speed, default 72), `CHARGELOCK_WARM` (hours of the day before to
simulate at the start, default 24), `CHARGELOCK_SIZE` (e.g. `1536x864`, the size of a picture).

Install: `pwsh -File install.ps1`. The lock on wake starts off while testing (`set-lock.ps1 on` turns it on).
The map is real; the charging, the drivers and everything else on it are made up.

## Starting

The map is read, the road network built, the 23,599 charge points placed and half a day before the start run in the
background (about 15 seconds) while every display shows a loading screen: the country coming together, a dot for every
charge point as it is placed, a sweep, and how far it has got. Waking the screen during that locks Windows as usual.
The pictures of the map for the camera dives are painted by a thread of their own, so the screen never waits for one.
