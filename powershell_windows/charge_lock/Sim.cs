// The simulation every display reads from: a day that runs about 70 times faster than real time, the electric
// cars driving on the real streets, and the charging stations with their connectors. A driver's battery runs
// down while the car is on the road; when it is low the driver picks a station, drives there on the real
// streets, waits in the queue if every connector is taken, plugs in, charges along a real charging curve
// (constant power, then tapering off) while the station shares out what its supply connection allows, and drives
// on. Stats.cs holds the numbers that go into the graphs. Everything on the map and in the dashboards is made
// from these same numbers. The map is real; the numbers are made up.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;

namespace ChargeLock
{
    // Switches for testing, read from environment variables; a normal run never sets them.
    //   CHARGELOCK_HOUR  hour of the day to start at (default: the real time of day)     CHARGELOCK_SPEED  day speed (default 1: real time)
    //   CHARGELOCK_VIEW  map views in order, e.g. 2,0,3  CHARGELOCK_VIEWSECS  seconds per map view
    //   CHARGELOCK_SIZE  e.g. 1536x864, the size of a /render picture   CHARGELOCK_WARM  hours of day to run before the start (default 24)
    static class Dbg
    {
        public static double Hour = -1, Speed = 1, ViewSecs = -1, WarmH = 12;
        public static int SizeW = 0, SizeH = 0;
        public static readonly List<int> Views = new List<int>();

        static Dbg()
        {
            try
            {
                double d;
                string s = Environment.GetEnvironmentVariable("CHARGELOCK_HOUR");
                if (s != null && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) Hour = d;
                s = Environment.GetEnvironmentVariable("CHARGELOCK_SPEED");
                if (s != null && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d) && d > 0) Speed = d;
                s = Environment.GetEnvironmentVariable("CHARGELOCK_WARM");
                if (s != null && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d) && d > 0) WarmH = d;
                s = Environment.GetEnvironmentVariable("CHARGELOCK_SIZE");
                if (s != null && s.Contains("x")) { int.TryParse(s.Split('x')[0], out SizeW); int.TryParse(s.Split('x')[1], out SizeH); }
                s = Environment.GetEnvironmentVariable("CHARGELOCK_VIEWSECS");
                if (s != null && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d) && d > 0) ViewSecs = d;
                s = Environment.GetEnvironmentVariable("CHARGELOCK_VIEW");
                if (s != null) foreach (string p in s.Split(',')) { int v; if (int.TryParse(p.Trim(), out v)) Views.Add(v); }
            }
            catch (Exception) { }
        }
    }

    // A driver in an electric car, on the streets or at a charging station.
    class Car
    {
        public int Id;
        public string Plate = "", Model = "";
        public int State;                 // 0 driving, 1 on its way to a station, 2 queued at a station, 3 pulling into a bay, 4 charging, 5 leaving
        public float Soc;                 // battery, 0..1
        public float CapKwh, VMax, AcMax, Taper, Target;   // battery size, fastest DC and AC it takes, where the curve tapers, where it stops
        public float Low;                 // the battery level at which this driver looks for a charger
        public bool WantDc;
        public int A, B;                  // the street segment it is on, from node A to node B
        public float T, Len, Spd, Fac;
        public float Cur, Wait;           // the speed it is doing now, and how long it stands still
        public float X, Y, Dx = 1f, Dy;
        public float Vx = 1f, Vy;
        public float GapC = 1e9f, AheadC;  // the distance to the car in front and its speed, looked at every few steps          // the way it points on screen: eases round corners instead of snapping
        public float Lane;                 // how far right of the middle of the street it drives (traffic keeps right)
        public bool Frozen, Arrived;
        public List<int> Path;
        public int PathI;
        public int Site = -1, Conn = -1, Avoid = -1;
        public float Kw, SessKwh, StartSoc;
        public double SessStart;          // sim seconds
        public double ArrivedAt, Patience;   // when it got to the station, and how long it would wait for a connector
        public float WaitedMin;           // how long it waited for a connector, in minutes
        public float[] R = new float[14]; public int Rn;   // the way it is moving at a station (x, y pairs) and how far along it (Move, 0 to 1)
        public float Move, Hx = 1f, Hy;                     // and which way it points
        public int Paint;
        public bool Net;                  // a driver of the rest of the network: only seen at a charge point, never on the streets
    }

    // one connector (a plug) at a charging station
    class Conn
    {
        public float MaxKw;
        public bool Dc;
        public Car Car;
        public int State;                 // 0 free, 1 taken (a car is pulling in or charging), 2 fault
        public double FaultUntil, FaultSince;
        public string FaultKind = "";
        public float Kw, Demand;          // what it gives now, and what the car would take if nothing held it back
        public float Bx, By, Fx = 0f, Fy = 1f;   // the bay: its middle (metres on the map) and which way the nose points
        public float Postx, Posty;        // the charger post
        public float[] Rt;                // the way in from the street (x, y pairs ending at the bay)
    }

    // a charging station: a group of connectors behind one supply connection
    class Site
    {
        public string Id, Name, Title;
        public float X, Y;
        public int Cap, Node;
        public bool Gen;                  // made up to fill the network (the real stations come from the map)
        public float Pop = 1f;            // how busy this place is compared with the others
        public float PulseP = 1f / 12f;   // how often a session here is shown as a ring on the map: more where there are few stations around, so the country is not dark outside the cities
        public int VQ;                    // drivers of the network waiting for a connector here
        public int QN { get { return Queue.Count + VQ; } }
        public Conn[] Cn;
        public Placement Plc;
        public readonly List<Car> Queue = new List<Car>();
        public int Reserved;              // cars on their way here
        public float LimitKw;             // what the supply connection allows the whole station to draw
        public float Fac = 1f;            // how much of what the cars want they get: load management
        public double LoadKw, DemandKw, EnergyKwh;
        public float Hw, Hh;              // half size of the layout in metres
        public float Qx, Qy, Qdx = -1f, Qdy;   // where the line of waiting cars starts and which way it runs
        public bool OnLot;                // in a car park (else on the kerb of a street)
        public bool Detail = true;        // where the map has every street and building (the close views keep to these)
        public float Gx, Gy, Gap;         // where the way in meets the car park, and how long the driveway from the street is
        public float Tx = 1f, Ty;         // which way the street runs where the cars turn in
        public int Busy, Faults, Charging, Plugging;
        public int DcCount;
        public int Op, Canton;            // the operator it belongs to and the canton it is in (Ops.cs)
        public double LastLimitMsg;
        public bool Throttling { get { return Fac < 0.97f; } }
        public Series Hist = new Series(120);
        // the last 24 hours, hour by hour (a ring: slot = absolute hour mod 24)
        public readonly float[] HrKwh = new float[24], HrUtil = new float[24];
        public readonly int[] HrUtilN = new int[24], HrSess = new int[24];
        public readonly List<double> FaultTimes = new List<double>();
        public double Kwh24, Util24;
        public int Sessions24, Faults24;
    }

    // a ring that spreads from a station when a session starts or stops
    class Pulse { public int Site; public DateTime T0; public int Kind; }

    // a finished session
    class Done { public string Plate, Site; public float Kwh, Minutes; public bool Dc; public double T; }

    // a connector fault
    class FaultRec { public double T; public int Site, Conn; public string Kind; }

    partial class Sim
    {
        public const int ChargePoints = 23599, FleetDrivers = 309846;   // every charge point and every driver of the network
        public const float TS = 1.5f;     // streets: cars run a little faster than real time
        public readonly City City;
        public readonly RoadGraph G;
        public readonly bool StandIn;     // the empty stand-in shown while the real network is being built
        readonly Random rnd = new Random(Guid.NewGuid().GetHashCode());

        public Car[] Cars;
        public Site[] Sites;
        public readonly List<string> Feed = new List<string>(), Stream = new List<string>();
        public readonly List<Pulse> Pulses = new List<Pulse>();
        public string Code, PlatePrefix;

        // the day
        public double Speed = Dbg.Speed;          // simulated seconds per real second
        public double SimSec;
        static double RealHour() { return DateTime.Now.TimeOfDay.TotalHours; }
        public double Hour { get { return ((SimSec / 3600.0) % 24.0 + 24.0) % 24.0; } }
        public string Clock() { return ClockOf(Hour); }
        // how far into the current second we are (the graphs slide smoothly between samples)
        public double SecFrac() { double r = (nextSecond - DateTime.UtcNow).TotalSeconds; return Math.Max(0.0, Math.Min(0.999, 1.0 - r)); }
        public static string ClockOf(double hour)
        {
            hour = ((hour % 24.0) + 24.0) % 24.0;
            int m = (int)(hour * 60.0);
            return (m / 60).ToString("00") + ":" + (m % 60).ToString("00");
        }

        // a curve through 24 hourly values, smooth, wrapping round midnight
        public static double Prof(double[] p, double h)
        {
            h = ((h % 24.0) + 24.0) % 24.0;
            int i = (int)h; double f = h - i;
            double a = p[i % 24], b = p[(i + 1) % 24];
            f = (1.0 - Math.Cos(f * Math.PI)) / 2.0;
            return a + (b - a) * f;
        }

        public static string PhaseName(double hour)
        {
            return hour < 5.0 ? "NIGHT" : hour < 9.5 ? "MORNING COMMUTE" : hour < 12.0 ? "MORNING" : hour < 14.0 ? "LUNCH" : hour < 16.0 ? "AFTERNOON" : hour < 19.5 ? "EVENING COMMUTE" : hour < 22.0 ? "EVENING" : "NIGHT";
        }

        static readonly double WarmSeconds = Dbg.WarmH * 3600.0;
        bool warming;
        DateTime last, nextSecond, nextFault, nextStream, nextFeed, nextFeedLine;
        bool tickedOnce;
        const double DriveScale = 72.0;           // the drivers you see are a sample of the fleet: their batteries run down this much faster than the clock, so there are always some looking for a station
        double drainScale = 1.0;                  // how fast batteries run down: it adapts so that about as many cars are at the stations as the time of day calls for

        // An empty network (no stations, no drivers) with the real map, shown at once while the real one is built in the background:
        // the displays are the real ones, only with nothing on the map yet.
        public Sim(City city, RoadGraph graph, bool standIn)
        {
            City = city; G = graph; StandIn = true;
            Code = (city.Name.Length >= 2 ? city.Name.Substring(0, 2) : "EV").ToUpperInvariant();
            PlatePrefix = Code;
            Sites = new Site[0]; Cars = new Car[0];
            InitOps();
            SimSec = 3.0 * 86400.0 + RealHour() * 3600.0;
            hourAbs = (long)Math.Floor(SimSec / 3600.0);
            DateTime v = DateTime.UtcNow;
            last = v; nextSecond = v; nextFault = v.AddSeconds(8); nextStream = v; nextFeed = v.AddSeconds(2); nextFeedLine = v;
            Sample();
        }

        public Sim(City city) : this(city, new RoadGraph(city.Roads)) { }

        public Sim(City city, RoadGraph graph)
        {
            City = city;
            G = graph;
            Loading.Set("PLACING THE CHARGE POINTS", 0.34f);
            Code = (city.Name.Length >= 2 ? city.Name.Substring(0, 2) : "EV").ToUpperInvariant();
            PlatePrefix = city.Name.StartsWith("Z", StringComparison.OrdinalIgnoreCase) && city.Name.ToLowerInvariant().StartsWith("zu") ? "ZH" : Code;
            BuildSites();
            Loading.Set("PUTTING THE DRIVERS ON THE ROAD", 0.70f);
            BuildCars();
            InitOps();
            Loading.Set("RUNNING THE DAY BEFORE", 0.76f);
            // The day starts at a random hour. Before it is shown, the simulation runs through the whole day before
            // that (24 hours of day time, a few seconds of real time), so every graph, every hour of the heat map
            // and every counter is made by the same cars and stations you see.
            double h0 = Dbg.Hour >= 0 ? Dbg.Hour : RealHour();
            SimSec = 3.0 * 86400.0 + h0 * 3600.0 - WarmSeconds;
            hourAbs = (long)Math.Floor(SimSec / 3600.0);
            warming = true;
            DateTime v = DateTime.UtcNow;
            last = v; nextSecond = v; nextFault = v.AddSeconds(8); nextStream = v; nextFeed = v.AddSeconds(2); nextFeedLine = v;
            double realSpeed = Speed; Speed = 72.0;     // only the day before runs fast; from the start on the clock is the real one
            double dtw = Math.Max(2.0, WarmSeconds / Speed / 9000.0);   // coarse steps: a network of this size has to be run through its day quickly
            int steps = (int)Math.Ceiling(WarmSeconds / Speed / dtw);
            for (int i = 0; i < steps; i++) { v = v.AddMilliseconds(dtw * 1000.0); Step(v, (float)dtw); if ((i & 15) == 0) Loading.Pct = 0.76f + 0.23f * i / steps; }
            warming = false;
            Speed = realSpeed;
            if (Dbg.Hour < 0) SimSec = 3.0 * 86400.0 + RealHour() * 3600.0;      // the loading took a while: back in step with the clock on the wall
            if (PrfOn) System.IO.File.WriteAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "chargelock_prof.txt"), "cars " + PrfT[0].ToString("0") + " ms, sites " + PrfT[1].ToString("0") + " ms, seekers " + PrfT[2].ToString("0") + " ms, arrivals+faults+followed " + PrfT[3].ToString("0") + " ms, sample " + PrfT[4].ToString("0") + " ms");
            DateTime now = DateTime.UtcNow;
            last = now; nextSecond = now; nextFault = now.AddSeconds(8); nextStream = now; nextFeed = now.AddSeconds(2); nextFeedLine = now;
            Pulses.Clear(); Feed.Clear(); Stream.Clear();
            ResetOpsAfterWarm();
            for (int i = 0; i < 6; i++) AddFeed(Ambient());
            for (int i = 0; i < Events.Count; i++) Events[i].T = DateTime.Now.AddSeconds(-(Events.Count - i) * 6.5);
            for (int i = 0; i < 30; i++) AddStream(Ambient(), false);
            Sample();
        }

        // ------------------------------------------------------------------ the charging stations

        static readonly string[] Brands = { "EWZ", "Migrol", "Electra", "Swisscharge", "Tesla", "Green Motion", "Plug'n Roll", "energie360" };

        public Geo Geo;
        public bool AnyDetail;            // some stations are where the map has every street and building (then the close views keep to those)

        // number plates of the cantons, more of them where more people live
        static readonly string[] Cantons = { "ZH", "BE", "VD", "AG", "SG", "GE", "LU", "TI", "VS", "FR", "BS", "BL", "SO", "TG", "GR", "SZ", "NE", "ZG", "SH", "JU", "AR", "NW", "UR", "OW", "GL", "AI" };
        static readonly int[] CantonW = { 20, 12, 9, 8, 6, 6, 5, 4, 4, 4, 3, 3, 3, 3, 2, 2, 2, 2, 1, 1, 1, 1, 1, 1, 1, 1 };

        string NewPlate()
        {
            if (City.Name != "Switzerland") return PlatePrefix + " " + rnd.Next(100000, 999999);
            int r = rnd.Next(100), k = 0;
            while (k < Cantons.Length - 1 && (r -= CantonW[k]) >= 0) k++;
            return Cantons[k] + " " + rnd.Next(100000, 999999);
        }

        void BuildSites()
        {
            Geo = new Geo(City, G, rnd);
            List<Site> list = new List<Site>();
            foreach (Charger c in City.Chargers)
            {
                Site s = null;
                foreach (Site o in list)
                {
                    float dx = o.X - c.X, dy = o.Y - c.Y;
                    if (dx * dx + dy * dy < 40f * 40f) { s = o; break; }
                }
                if (s != null) { s.Cap = Math.Min(16, s.Cap + Math.Max(1, c.Cap)); if (s.Name.Length == 0 && c.Name != null) s.Name = c.Name; continue; }
                s = new Site();
                s.X = c.X; s.Y = c.Y; s.Cap = Math.Max(1, Math.Min(16, c.Cap)); s.Name = c.Name ?? "";
                list.Add(s);
            }
            List<Site> ok = new List<Site>();
            int have = 0;
            foreach (Site s in list)
            {
                s.Node = G.Nearest(s.X, s.Y, 1, true);
                if (s.Node < 0) continue;
                // on the real car park it stands in, or on the kerb of the street
                Placement pl = Geo.ForReal(s.X, s.Y, s.Cap, G.NX[s.Node], G.NY[s.Node]);
                if (pl == null || pl.Bays.Count == 0 || pl.Node < 0) continue;
                s.Node = pl.Node;
                s.Plc = pl; s.Cap = pl.Bays.Count; Geo.Reserve(pl);
                ok.Add(s); have += s.Cap;
                lock (LoadingForm.Dots) LoadingForm.Dots.Add(new PointF(s.X, s.Y));
                Loading.Placed = have; Loading.Pct = 0.34f + 0.36f * Math.Min(1f, have / (float)ChargePoints);
            }
            // The rest of the network: public charge points all over the city, in small groups at the kerb and in bigger ones at
            // the real car parks, until the whole network has exactly ChargePoints charge points.
            int[] sizes = { 1, 2, 2, 2, 2, 2, 2, 2, 2, 2, 2, 3, 3, 4, 4, 4, 6, 6, 8, 8, 12, 16 };
            int need = ChargePoints - have;
            for (int guard = 0; need > 0 && G.CarNodes.Count > 0 && guard < 60000; guard++)
            {
                int want = Math.Min(need, sizes[rnd.Next(sizes.Length)]);
                Placement pl = Geo.ForMade(want, 0f, 0f);
                if (pl == null || pl.Bays.Count == 0 || pl.Node < 0) continue;
                Site s = new Site();
                s.Gen = true; s.Plc = pl; s.Cap = pl.Bays.Count;
                float cx = 0f, cy = 0f;
                foreach (Bay b in pl.Bays) { cx += b.X; cy += b.Y; }
                s.X = cx / pl.Bays.Count; s.Y = cy / pl.Bays.Count;
                s.Node = pl.Node;
                Geo.Reserve(pl);
                s.Name = rnd.Next(100) < 30 ? "" : Brands[rnd.Next(Brands.Length)];
                s.Pop = 0.4f + 1.3f * (float)Math.Pow(rnd.NextDouble(), 1.5);
                ok.Add(s); need -= s.Cap;
                lock (LoadingForm.Dots) LoadingForm.Dots.Add(new PointF(s.X, s.Y));
                Loading.Placed = ChargePoints - need; Loading.Pct = 0.34f + 0.36f * Math.Min(1f, (ChargePoints - need) / (float)ChargePoints);
            }
            for (int i = 0; i < ok.Count; i++)
            {
                Site s = ok[i];
                string place = City.NearestPlace(s.X, s.Y), street = G.StreetAt(s.Node);
                string where = street.Length > 0 ? street : place;
                s.Title = s.Name.Length == 0 ? where : s.Name.ToUpperInvariant() + (s.Name.Length <= 14 ? " " + where : "");
                s.Id = Code + "-" + (10000 + (i * 7919 + 13) % 90000);
                MakeConnectors(s);
                s.Detail = City.InDetail(s.X, s.Y);
                if (s.Detail) AnyDetail = true;
            }
            Sites = ok.ToArray();
            // a ring on the map for a share of the sessions: more of them where few stations are near
            Dictionary<long, int> dens = new Dictionary<long, int>();
            foreach (Site q in Sites) { long k = CellKey((int)Math.Floor(q.X / 14000f), (int)Math.Floor(q.Y / 14000f)); int n0; dens.TryGetValue(k, out n0); dens[k] = n0 + 1; }
            foreach (Site q in Sites) { int n0 = dens[CellKey((int)Math.Floor(q.X / 14000f), (int)Math.Floor(q.Y / 14000f))]; q.PulseP = Math.Max(1f / 12f, Math.Min(1f, 0.6f / (float)Math.Sqrt(n0))); }
        }

        void MakeConnectors(Site s)
        {
            Placement pl = s.Plc;
            int n = s.Cap;
            s.Cn = new Conn[n];
            float sum = 0f;
            for (int j = 0; j < n; j++)
            {
                Conn c = new Conn();
                if (s.Gen) { c.Dc = n >= 4 && j % 8 == 0; c.MaxKw = c.Dc ? (n >= 12 ? 150f : 50f) : 22f; }
                else if (n >= 13) { c.Dc = j % 4 == 0; c.MaxKw = c.Dc ? 150f : 22f; }
                else if (n >= 6) { c.Dc = j < n / 2; c.MaxKw = c.Dc ? 150f : 22f; }
                else if (n >= 3) { c.Dc = true; c.MaxKw = 50f; }
                else { c.Dc = false; c.MaxKw = 22f; }
                if (c.Dc) s.DcCount++;
                sum += c.MaxKw;
                Bay b = pl.Bays[j];
                c.Bx = b.X; c.By = b.Y; c.Fx = b.Fx; c.Fy = b.Fy; c.Postx = b.Px; c.Posty = b.Py; c.Rt = b.Rt;
                s.Cn[j] = c;
            }
            // the supply connection holds back what a full station could draw
            s.LimitKw = Math.Max(44f, (float)Math.Round(sum * 0.45f / 10f) * 10f);
            // how big the layout is, and where the line of waiting cars forms
            float x0 = 1e9f, x1 = -1e9f, y0 = 1e9f, y1 = -1e9f;
            foreach (Bay b in pl.Bays) { x0 = Math.Min(x0, b.X); x1 = Math.Max(x1, b.X); y0 = Math.Min(y0, b.Y); y1 = Math.Max(y1, b.Y); }
            s.X = (x0 + x1) / 2f; s.Y = (y0 + y1) / 2f;
            s.Hw = (x1 - x0) / 2f + 4f; s.Hh = (y1 - y0) / 2f + 4f;
            s.Qx = pl.Qx; s.Qy = pl.Qy; s.Qdx = pl.Qdx; s.Qdy = pl.Qdy; s.OnLot = pl.OnLot;
            s.Gx = pl.GateX; s.Gy = pl.GateY; s.Gap = pl.Gap;
            if (pl.Node >= 0) G.Tangent(pl.Node, out s.Tx, out s.Ty);
        }

        // where the nth car in the queue waits: in a line out of the entrance, in the street
        public void QueuePos(Site s, int i, out float x, out float y)
        {
            if (!s.OnLot || s.Gap <= 4f) { x = s.Qx + s.Qdx * i * 5.0f; y = s.Qy + s.Qdy * i * 5.0f; return; }
            // a car park with a driveway: the line forms along the driveway, and what does not fit waits in the street
            float d = 3.5f + i * 5.0f;
            if (d <= s.Gap - 1f) { x = s.Gx + s.Qdx * d; y = s.Gy + s.Qdy * d; return; }
            float r = d - s.Gap + 3f;
            x = G.NX[s.Node] + s.Tx * r; y = G.NY[s.Node] + s.Ty * r;
        }

        // ------------------------------------------------------------------ cars

        static readonly float[] CarSpeed = { 24f, 16f, 13f, 11f, 8f, 5f, 3f };

        void BuildCars()
        {
            int conns = 0;
            foreach (Site s in Sites) conns += s.Cn.Length;
            int nCars = 6000;   // the drivers you see on the streets: a sample of the whole fleet
            // where drivers start: in the cities (next to the buildings) and spread over the whole country, one cell of roads as likely as the next,
            // so the middle and the south of the country have drivers on the road too and not only the big cities
            carCells0.Clear();
            foreach (int n in G.CarNodes)
            {
                long k = CellKey((int)Math.Floor(G.NX[n] / 10000f), (int)Math.Floor(G.NY[n] / 10000f));
                List<int> l; if (!carCells0.TryGetValue(k, out l)) { l = new List<int>(); carCells0[k] = l; }
                l.Add(n);
            }
            carCellList = new List<List<int>>(carCells0.Values);
            Cars = new Car[nCars];
            for (int i = 0; i < nCars; i++) Cars[i] = NewCar();
        }

        readonly Dictionary<long, List<int>> carCells0 = new Dictionary<long, List<int>>();
        List<List<int>> carCellList;

        Car NewCar()
        {
            Car m = new Car();
            m.Id = rnd.Next(1000, 9999);
            m.Plate = NewPlate();
            m.Fac = 0.8f + (float)rnd.NextDouble() * 0.4f;
            m.Paint = rnd.Next(6);
            int start = G.CarNodes[rnd.Next(G.CarNodes.Count)];
            if (carCellList != null && carCellList.Count > 0 && rnd.Next(100) < 62)
            {
                List<int> cell = carCellList[rnd.Next(carCellList.Count)];
                start = cell[rnd.Next(cell.Count)];
            }
            else if (rnd.Next(100) < 85 && City.Buildings.Count > 0)
            {
                Poly bl = City.Buildings[rnd.Next(City.Buildings.Count)];
                int near = G.Nearest(bl.Cx, bl.Cy, 1, true);
                if (near >= 0) start = near;
            }
            int b = PickCar(start, -1);
            m.A = start; m.B = b < 0 ? start : b;
            SetSegment(m, start, m.B, true);
            m.T = (float)rnd.NextDouble() * m.Len;
            m.Vx = m.Dx; m.Vy = m.Dy;
            Place(m);
            Profile(m);
            m.Soc = 0.3f + (float)rnd.NextDouble() * 0.62f;
            m.Low = 0.16f + (float)rnd.NextDouble() * 0.14f;
            return m;
        }

        // what kind of electric car it is: battery size, how fast it can take DC and AC
        void Profile(Car m)
        {
            int r = rnd.Next(100);
            if (r < 20) { m.CapKwh = 38f; m.VMax = 50f; m.AcMax = 7.4f; m.Model = "CITY CAR 38 KWH"; }
            else if (r < 65) { m.CapKwh = 60f; m.VMax = 120f; m.AcMax = 11f; m.Model = "HATCHBACK 60 KWH"; }
            else if (r < 90) { m.CapKwh = 82f; m.VMax = 170f; m.AcMax = 11f; m.Model = "SUV 82 KWH"; }
            else { m.CapKwh = 100f; m.VMax = 250f; m.AcMax = 22f; m.Model = "LONG RANGE 100 KWH"; }
            m.Taper = 0.45f + (float)rnd.NextDouble() * 0.35f;
        }

        int PickCar(int at, int from)
        {
            List<Edge> adj = G.Adj[at];
            int count = 0;
            for (int i = 0; i < adj.Count; i++) if ((adj[i].Mode & 1) != 0 && adj[i].To != from) count++;
            if (count == 0)
            {
                for (int i = 0; i < adj.Count; i++) if ((adj[i].Mode & 1) != 0) return adj[i].To;
                return -1;
            }
            int pick = rnd.Next(count);
            for (int i = 0; i < adj.Count; i++)
                if ((adj[i].Mode & 1) != 0 && adj[i].To != from) { if (pick-- == 0) return adj[i].To; }
            return -1;
        }

        void SetSegment(Car m, int a, int b, bool setSpeed)
        {
            m.A = a; m.B = b;
            float dx = G.NX[b] - G.NX[a], dy = G.NY[b] - G.NY[a];
            m.Len = (float)Math.Sqrt(dx * dx + dy * dy);
            if (m.Len > 0.01f) { m.Dx = dx / m.Len; m.Dy = dy / m.Len; }
            byte cls = 4;
            foreach (Edge e in G.Adj[a]) if (e.To == b) { cls = e.Cls; break; }
            m.Lane = Geo.HalfRoad[Math.Min(6, (int)cls)] * 0.45f;
            if (!setSpeed) return;
            m.Spd = CarSpeed[Math.Min(6, (int)cls)] * m.Fac;
        }

        void Place(Car m)
        {
            float f = m.Len > 0.01f ? m.T / m.Len : 0f;
            m.X = G.NX[m.A] + (G.NX[m.B] - G.NX[m.A]) * f;
            m.Y = G.NY[m.A] + (G.NY[m.B] - G.NY[m.A]) * f;
            // it drives in its own lane, on the right, and comes back to the middle at a junction
            if (m.Len > 3f && m.Lane > 0f)
            {
                float w = 1f;
                if (G.Adj[m.A].Count != 2) w *= Pal.Smooth(Math.Min(1f, m.T / 5f));
                if (G.Adj[m.B].Count != 2) w *= Pal.Smooth(Math.Min(1f, (m.Len - m.T) / 5f));
                m.X += m.Dy * m.Lane * w; m.Y -= m.Dx * m.Lane * w;
            }
        }

        // cars keep their distance: the cars on the street, by cell, so that each can see the one in front of it
        readonly Dictionary<long, List<Car>> carCells = new Dictionary<long, List<Car>>();
        const float CellM = 16f;

        static long CellKey(int x, int y) { return ((long)x << 32) ^ (uint)y; }

        void BuildCarCells()
        {
            foreach (List<Car> l in carCells.Values) l.Clear();
            foreach (Car m in Cars)
            {
                if (m.State >= 2) continue;
                long k = CellKey((int)Math.Floor(m.X / CellM), (int)Math.Floor(m.Y / CellM));
                List<Car> l;
                if (!carCells.TryGetValue(k, out l)) { l = new List<Car>(); carCells[k] = l; }
                l.Add(m);
            }
        }

        // how far it is to the car in front in the same lane (a big number when there is none), and how fast that one goes
        float GapAhead(Car m, out float aheadSpeed)
        {
            float best = 1e9f; aheadSpeed = 0f;
            int cx = (int)Math.Floor(m.X / CellM), cy = (int)Math.Floor(m.Y / CellM);
            for (int ix = cx - 2; ix <= cx + 2; ix++)
                for (int iy = cy - 2; iy <= cy + 2; iy++)
                {
                    List<Car> l;
                    if (!carCells.TryGetValue(CellKey(ix, iy), out l)) continue;
                    foreach (Car o in l)
                    {
                        if (o == m) continue;
                        float dx = o.X - m.X, dy = o.Y - m.Y;
                        float along = dx * m.Dx + dy * m.Dy, lat = Math.Abs(-dx * m.Dy + dy * m.Dx);
                        if (along <= 0.2f || along >= best || along > 34f || lat > 1.7f) continue;
                        if (o.Dx * m.Dx + o.Dy * m.Dy < 0.3f) continue;       // coming the other way, or across
                        best = along; aheadSpeed = o.Cur;
                    }
                }
            return best;
        }

        void MoveCar(Car m, float dt, double dSim)
        {
            if (m.State >= 2) return;
            if (m.Frozen) return;
            float ds = dt * TS;
            if (m.Wait > 0f) { m.Wait -= ds; m.Cur = 0f; return; }
            float target = m.Spd;
            if (m.Path == null && m.Len - m.T < 30f && G.Adj[m.B].Count >= 3) target *= 0.4f;
            float aheadV = 0f, gap = 1e9f;
            if (!warming)
            {
                if (((stepNo + m.Id) & 3) == 0) m.GapC = GapAhead(m, out m.AheadC);
                gap = m.GapC; aheadV = m.AheadC;
            }
            if (gap < 34f) target = gap < 8f ? 0f : Math.Min(target, aheadV + (gap - 8f) * 0.7f);
            if (m.Cur < target) m.Cur = Math.Min(target, m.Cur + 2.2f * ds);
            else m.Cur = Math.Max(target, m.Cur - 4f * ds);
            // the battery runs down while the car is driving
            m.Soc = Math.Max(0.02f, m.Soc - (float)((5.0 + 0.45 * m.Cur) * drainScale * dt * DriveScale / 3600.0) / m.CapKwh);
            float d = m.Cur * ds;
            for (int guard = 0; d > 0f && guard < 8; guard++)
            {
                float rem = m.Len - m.T;
                if (d < rem) { m.T += d; break; }
                d -= rem; m.T = m.Len;
                int at = m.B, from = m.A;
                if (m.Path != null)
                {
                    if (m.PathI + 1 < m.Path.Count) { m.PathI++; SetSegment(m, at, m.Path[m.PathI], false); m.T = 0f; }
                    else { m.Arrived = true; m.Frozen = true; break; }
                }
                else
                {
                    int next = PickCar(at, from);
                    if (next < 0) { m.Frozen = true; break; }
                    SetSegment(m, at, next, true);
                    m.T = 0f;
                    if (G.Adj[at].Count >= 3 && rnd.NextDouble() < 0.14) { m.Wait = 2f + (float)rnd.NextDouble() * 9f; m.Cur = 0f; break; }
                }
            }
            Place(m);
            float ease = Math.Min(1f, dt * 7f);
            m.Vx += (m.Dx - m.Vx) * ease; m.Vy += (m.Dy - m.Vy) * ease;
            float vl = (float)Math.Sqrt(m.Vx * m.Vx + m.Vy * m.Vy);
            if (vl > 0.01f) { m.Vx /= vl; m.Vy /= vl; } else { m.Vx = m.Dx; m.Vy = m.Dy; }
        }

        // ------------------------------------------------------------------ the day's demand for charging

        static readonly double[] RhoKeys = { 0.10, 0.08, 0.07, 0.07, 0.09, 0.15, 0.27, 0.42, 0.48, 0.38, 0.31, 0.32, 0.38, 0.35, 0.31, 0.35, 0.45, 0.58, 0.64, 0.56, 0.44, 0.32, 0.22, 0.14 };

        // how much of all the connectors should be in use at this hour: a night valley, a morning commute,
        // a lunch bump and the evening commute
        public static double Rho(double hour) { return Prof(RhoKeys, hour); }

        // ------------------------------------------------------------------ one step

        public void Tick()
        {
            DateTime now = DateTime.UtcNow;
            float dt = (float)Math.Min(0.1, (now - last).TotalSeconds);
            if (tickedOnce && dt < 0.012f) return;
            tickedOnce = true;
            last = now;
            Step(now, dt);
        }

        // one step of the whole simulation (also used to run the day before the start)
        int stepNo;
        double accDt, accSim;
        static readonly bool PrfOn = Environment.GetEnvironmentVariable("CHARGELOCK_PROF") != null;
        public static readonly double[] PrfT = new double[6];

        void Step(DateTime now, float dt)
        {
            double dSim = dt * Speed;
            SimSec += dSim;
            RollHour();
            rhoNow = Rho(Hour);
            if (StandIn)
            {
                // nothing to move yet: only the clock runs and the graphs get their sample every second
                if (now >= nextSecond) { nextSecond = now.AddSeconds(1); Sample(); }
                return;
            }

            System.Diagnostics.Stopwatch pw = PrfOn ? System.Diagnostics.Stopwatch.StartNew() : null;
            stepNo++;
            if (!warming && (stepNo & 3) == 0) BuildCarCells();      // (the day before the start is run without the cars keeping their distance: nobody sees it)
            foreach (Car m in Cars) MoveCar(m, dt, dSim);
            if (PrfOn) { PrfT[0] += pw.Elapsed.TotalMilliseconds; pw.Restart(); }
            accDt += dt; accSim += dSim;
            if (warming || (stepNo & 1) == 0) { StepSites(now, (float)accDt, accSim); accDt = 0.0; accSim = 0.0; }
            if (PrfOn) { PrfT[1] += pw.Elapsed.TotalMilliseconds; pw.Restart(); }
            StepSeekers();
            if (PrfOn) { PrfT[2] += pw.Elapsed.TotalMilliseconds; pw.Restart(); }
            StepArrivals();
            StepFaults(now);
            StepFollowed(now);
            if (PrfOn) { PrfT[3] += pw.Elapsed.TotalMilliseconds; pw.Restart(); }
            if (now >= nextFeed) { AddFeed(Ambient()); nextFeed = NextFeedTime(now); }
            if (now >= nextStream) { StreamAmbient(); nextStream = NextStreamTime(now); }
            if (now >= nextSecond)
            {
                nextSecond = now.AddSeconds(1);
                System.Diagnostics.Stopwatch sw2 = PrfOn ? System.Diagnostics.Stopwatch.StartNew() : null;
                Sample();
                if (PrfOn) PrfT[4] += sw2.Elapsed.TotalMilliseconds;
                // some cars park for a while and others set off again
                for (int k = rnd.Next(0, 4); k > 0; k--)
                {
                    Car pk = Cars[rnd.Next(Cars.Length)];
                    if (pk.State == 0 && !pk.Frozen && pk.Wait <= 0f && rnd.Next(100) < 70) { pk.Wait = 40f + (float)rnd.NextDouble() * 200f; pk.Cur = 0f; }
                }
            }
            for (int i = Pulses.Count - 1; i >= 0; i--) if ((now - Pulses[i].T0).TotalSeconds > 2.6) Pulses.RemoveAt(i);
            if (PrfOn && !warming && (++prfN % 200) == 0) System.IO.File.WriteAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "chargelock_run.txt"), "steps " + prfN + "  cars " + PrfT[0].ToString("0") + " ms, sites " + PrfT[1].ToString("0") + " ms, seekers " + PrfT[2].ToString("0") + " ms, arrivals+faults+followed " + PrfT[3].ToString("0") + " ms, sample " + PrfT[4].ToString("0") + " ms");
        }
        int prfN;

        // ------------------------------------------------------------------ stations: connectors, queues, load management

        // What a car would take from a connector now: the connector's limit, the car's limit and the charging curve.
        // Constant power up to where the battery is partly full, then the power falls away to a trickle.
        public static float CarDemand(Car m, Conn c)
        {
            float lim = c.Dc ? Math.Min(c.MaxKw, m.VMax) : Math.Min(c.MaxKw, m.AcMax);
            float curve = 1f;
            if (m.Soc > m.Taper)
            {
                float x = (m.Soc - m.Taper) / Math.Max(0.05f, 1f - m.Taper);
                curve = Math.Max(0.07f, (float)Math.Pow(Math.Max(0f, 1f - x), c.Dc ? 0.9 : 1.6));
            }
            return lim * curve;
        }

        // ------------------------------------------------------------------ the rest of the network

        // Every charge point has drivers, not only the ones on the streets of the map: at each station other drivers of
        // the network arrive so that about the share of its connectors that the hour calls for is in use. They plug in,
        // charge along the same curve and leave. At a full station a few of them wait.
        void StepNet(Site s, int si, double dSim, int slot)
        {
            int n = s.Cn.Length, busy = 0, free = 0;
            for (int j = 0; j < n; j++) { Conn c = s.Cn[j]; if (c.Car != null) busy++; else if (c.State == 0) free++; }
            double want = Math.Min(0.97, rhoNow * s.Pop * (1.0 + 0.12 * Math.Sin(SimSec * 0.0009 + si * 1.7)));
            double tgt = want * n;
            if (free == 0)
            {
                if (s.VQ < 3 && want > 0.9 && rnd.NextDouble() < dSim / 900.0) s.VQ++;
            }
            else if (s.VQ > 0 && s.Queue.Count == 0)
            {
                s.VQ--;
                StartNet(s, si, slot, 3.0 + rnd.NextDouble() * 15.0);
                return;
            }
            if (s.VQ > 0 && rnd.NextDouble() < dSim / 1200.0) { s.VQ--; HrGaveUp[slot]++; }
            if (free > 0 && s.VQ == 0 && s.Queue.Count == 0 && busy < tgt && rnd.NextDouble() < Math.Min(1.0, (tgt - busy) * dSim / 200.0))
                StartNet(s, si, slot, 0.0);
        }

        void StartNet(Site s, int si, int slot, double waitedMin)
        {
            int pick = -1, nf = 0;
            for (int j = 0; j < s.Cn.Length; j++)
            {
                Conn c = s.Cn[j];
                if (c.State == 0 && c.Car == null) { nf++; if (rnd.Next(nf) == 0) pick = j; }
            }
            if (pick < 0) return;
            Car m = new Car();
            m.Net = true; m.State = 6;
            m.Id = rnd.Next(1000, 9999);
            m.Plate = NewPlate();
            m.Paint = rnd.Next(6);
            Profile(m);
            Conn cn = s.Cn[pick];
            // a fast charger gets the drivers that can take it and need it
            m.Soc = cn.Dc ? 0.06f + (float)rnd.NextDouble() * 0.32f : 0.1f + (float)rnd.NextDouble() * 0.55f;
            m.ArrivedAt = SimSec - waitedMin * 60.0;
            float qx0, qy0; QueuePos(s, 0, out qx0, out qy0);
            m.X = qx0; m.Y = qy0; m.Hx = -s.Qdx; m.Hy = -s.Qdy;
            HrArr[slot]++;
            Plug(m, s, si, pick);
        }

        void StepSites(DateTime now, float dt, double dSim)
        {
            double dh = dSim / 3600.0;
            int slot = (int)(((hourAbs % 24) + 24) % 24);
            for (int si = 0; si < Sites.Length; si++)
            {
                Site s = Sites[si];
                StepNet(s, si, dSim, slot);
                // connectors that were out of service come back
                for (int cj = 0; cj < s.Cn.Length; cj++)
                {
                    Conn c = s.Cn[cj];
                    if (c.State == 2 && SimSec >= c.FaultUntil)
                    {
                        RecordRepair((SimSec - c.FaultSince) / 60.0);
                        c.State = 0; c.FaultKind = "";
                        if (!s.Gen) AddFeed("[OK] " + s.Id + "*" + (cj + 1) + " " + Clip(s.Title, 26) + " BACK IN SERVICE");
                        else FeedLine("[OK] " + s.Id + "*" + (cj + 1) + " " + Clip(s.Title, 26) + " BACK IN SERVICE", 0.1);
                        if (!s.Gen || rnd.Next(6) == 0) AddStream("[OCPP] <- StatusNotification " + s.Id + "*" + (cj + 1) + " Available");
                    }
                }
                // cars pulling into their bay
                for (int cj = 0; cj < s.Cn.Length; cj++)
                {
                    Conn c = s.Cn[cj];
                    Car m = c.Car;
                    if (m == null || m.State != 3) continue;
                    m.Move = Math.Min(1f, m.Move + dt / RouteSecs(m, 2.4f));
                    MoveAlong(m);
                    if (m.Move >= 1f)
                    {
                        m.State = 4; m.SessStart = SimSec; m.Frozen = true;
                        RecordStart(s, m, slot);
                        if (!m.Net || rnd.NextDouble() < s.PulseP) Pulses.Add(MakePulse(si, 0));
                        if (!m.Net || rnd.Next(12) == 0) AddStream("[OCPP] <- StartTransaction " + s.Id + "*" + (cj + 1) + " idTag RFID-" + rnd.Next(0x100000, 0xFFFFFF).ToString("X6") + " meterStart " + rnd.Next(1000, 90000));
                        FeedLine("[OK] " + m.Plate + " PLUGGED IN AT " + Clip(s.Title, 26) + " *" + (cj + 1) + "  " + (int)Math.Round(m.Soc * 100f) + "% " + (c.Dc ? "DC" : "AC"), m.Net ? 0.04 : 0.5);
                    }
                }
                // the line of waiting cars
                for (int qi = s.Queue.Count - 1; qi >= 0; qi--)
                {
                    Car m = s.Queue[qi];
                    if (SimSec - m.ArrivedAt > m.Patience)
                    {
                        // it has waited long enough and goes somewhere else
                        s.Queue.RemoveAt(qi);
                        SendAway(m, s, si);
                        GaveUp24Add(slot);
                        FeedLine("[WARN] " + m.Plate + " GAVE UP WAITING AT " + Clip(s.Title, 26) + ", LOOKING FOR ANOTHER STATION", 0.0);
                    }
                }
                for (int qi = 0; qi < s.Queue.Count; qi++)
                {
                    Car m = s.Queue[qi];
                    if (m.Move < 1f) m.Move = Math.Min(1f, m.Move + dt / RouteSecs(m, 1.8f));
                    // keep its place in the line
                    float qx, qy; QueuePos(s, qi, out qx, out qy);
                    if (m.Rn < 2 || Math.Abs(m.R[2 * m.Rn - 2] - qx) > 0.2f || Math.Abs(m.R[2 * m.Rn - 1] - qy) > 0.2f) GoTo(m, qx, qy);
                    MoveAlong(m);
                }
                // free connectors take the first car in the queue that wants that kind
                for (int j = 0; j < s.Cn.Length && s.Queue.Count > 0; j++)
                {
                    Conn c = s.Cn[j];
                    if (c.State != 0 || c.Car != null) continue;
                    for (int qi = 0; qi < s.Queue.Count; qi++)
                        if (s.Queue[qi].WantDc == c.Dc || !HasKind(s, s.Queue[qi].WantDc))
                        {
                            Car m = s.Queue[qi]; s.Queue.RemoveAt(qi);
                            Plug(m, s, si, j);
                            break;
                        }
                }

                // load management: what the cars want, what the supply connection of the station allows
                double demand = 0;
                foreach (Conn c in s.Cn)
                {
                    if (c.Car != null && c.Car.State == 4) { c.Demand = CarDemand(c.Car, c); demand += c.Demand; }
                    else { c.Demand = 0f; c.Kw = 0f; }
                }
                float want = (float)(demand > 1.0 ? Math.Min(1.0, s.LimitKw / demand) : 1.0);
                s.Fac += (want - s.Fac) * Math.Min(1f, dt * 3f);
                if (s.Fac < 0.9f && demand > 1.0 && SimSec - s.LastLimitMsg > 600)
                {
                    s.LastLimitMsg = SimSec;
                    AddStream("[SMART] -> SetChargingProfile " + s.Id + " station limit " + (int)s.LimitKw + " kW (" + (int)(s.Fac * 100f) + "% of demand)");
                    if (DateTime.UtcNow >= nextLimitEv) { nextLimitEv = DateTime.UtcNow.AddSeconds(3.5 + rnd.NextDouble() * 4.0); Ev(Sev.Info, "SMART", s.Id + "  LOAD MANAGEMENT: " + Math.Max(1, s.Charging) + " CARS GET " + (int)(s.Fac * 100f) + "% OF WHAT THEY WANT (LIMIT " + (int)s.LimitKw + " KW)"); }
                    msgAcc += 1; CountMsg(7, 1.0);
                }
                // charge
                for (int cj = 0; cj < s.Cn.Length; cj++)
                {
                    Conn c = s.Cn[cj];
                    Car m = c.Car;
                    if (m == null || m.State != 4) continue;
                    c.Kw = c.Demand * Math.Max(0f, Math.Min(1f, s.Fac));
                    m.Kw = c.Kw;
                    float de = (float)(c.Kw * dh);
                    m.Soc = Math.Min(1f, m.Soc + de / m.CapKwh);
                    m.SessKwh += de; s.EnergyKwh += de;
                    HrKwh[slot] += de; s.HrKwh[slot] += de; HrRev[slot] += (float)(de * (c.Dc ? PriceDc : PriceAc));
                    if (m.Soc >= m.Target - 0.0005f) EndSession(s, si, c, true);
                }
            }
            StepLeaving(dt);
            // every charging connector reports its meter every few minutes
            msgAcc += ChargingNow * dSim / 300.0 + Sites.Length * dSim / 300.0;
            CountMsg(0, ChargingNow * dSim / 300.0); CountMsg(1, Sites.Length * dSim / 300.0);
            StepOps(DateTime.UtcNow, dSim);
        }

        static bool HasKind(Site s, bool dc)
        {
            foreach (Conn c in s.Cn) if (c.Dc == dc) return true;
            return false;
        }

        Pulse MakePulse(int site, int kind)
        {
            Pulse p = new Pulse(); p.Site = site; p.T0 = DateTime.UtcNow; p.Kind = kind;
            return p;
        }

        // the car follows its route (x, y pairs) as far along as Move says, easing in and out, and points the way it is going
        void MoveAlong(Car m)
        {
            if (m.Rn < 2) return;
            float e = Pal.Smooth(m.Move), total = 0f;
            for (int i = 1; i < m.Rn; i++) total += (float)Math.Sqrt((m.R[2 * i] - m.R[2 * i - 2]) * (m.R[2 * i] - m.R[2 * i - 2]) + (m.R[2 * i + 1] - m.R[2 * i - 1]) * (m.R[2 * i + 1] - m.R[2 * i - 1]));
            float d = e * total;
            for (int i = 1; i < m.Rn; i++)
            {
                float ax = m.R[2 * i - 2], ay = m.R[2 * i - 1], bx = m.R[2 * i], by = m.R[2 * i + 1];
                float L = (float)Math.Sqrt((bx - ax) * (bx - ax) + (by - ay) * (by - ay));
                if (L > 0.05f) { m.Hx = (bx - ax) / L; m.Hy = (by - ay) / L; }
                if (d <= L || i == m.Rn - 1)
                {
                    float t = L < 0.01f ? 1f : Math.Min(1f, d / L);
                    m.X = ax + (bx - ax) * t; m.Y = ay + (by - ay) * t;
                    return;
                }
                d -= L;
            }
        }

        // how long a drive at a station takes: the length of the way over a walking-pace-for-a-car speed, so a long driveway
        // is not covered in the time of a short one
        static float RouteSecs(Car m, float least)
        {
            float total = 0f;
            for (int i = 1; i < m.Rn; i++)
            {
                float dx = m.R[2 * i] - m.R[2 * i - 2], dy = m.R[2 * i + 1] - m.R[2 * i - 1];
                total += (float)Math.Sqrt(dx * dx + dy * dy);
            }
            return Math.Max(least, Math.Min(16f, total / 4.5f));
        }

        void GoTo(Car m, float x, float y)
        {
            m.R[0] = m.X; m.R[1] = m.Y; m.R[2] = x; m.R[3] = y; m.Rn = 2; m.Move = 0f;
        }

        // cars that have finished and drive out of the bay back to the street
        public readonly List<Car> leaving = new List<Car>();

        void StepLeaving(float dt)
        {
            for (int i = leaving.Count - 1; i >= 0; i--)
            {
                Car m = leaving[i];
                m.Move = Math.Min(1f, m.Move + dt / RouteSecs(m, 2.2f));
                MoveAlong(m);
                if (m.Move >= 1f)
                {
                    leaving.RemoveAt(i);
                    if (m.Net) { m.State = 6; m.Site = -1; continue; }
                    m.State = 0; m.Site = -1; m.Conn = -1; m.Frozen = false; m.Arrived = false; m.Path = null; m.Cur = 0f; m.Wait = 0f;
                    int next = PickCar(m.A, -1);
                    SetSegment(m, m.A, next < 0 ? m.A : next, true);
                    m.Vx = m.Hx; m.Vy = m.Hy;
                    m.T = 0f; Place(m);
                }
            }
        }

        // a car takes a free connector: it pulls into the bay
        void Plug(Car m, Site s, int si, int j)
        {
            Conn c = s.Cn[j];
            c.State = 1; c.Car = m;
            m.Site = si; m.Conn = j; m.WantDc = c.Dc;
            m.StartSoc = m.Soc;
            m.Target = c.Dc ? 0.8f : 0.75f + (float)rnd.NextDouble() * 0.15f;
            if (m.Target < m.Soc + 0.06f) m.Target = Math.Min(1f, m.Soc + 0.06f);
            m.SessKwh = 0f; m.Kw = 0f; m.SessStart = SimSec;
            m.State = 3; m.Frozen = true; m.Path = null;
            m.WaitedMin = (float)Math.Max(0.0, (SimSec - m.ArrivedAt) / 60.0);
            m.R[0] = m.X; m.R[1] = m.Y;
            for (int i = 0; i < c.Rt.Length; i++) m.R[2 + i] = c.Rt[i];
            m.Rn = 1 + c.Rt.Length / 2; m.Move = 0f;
        }

        // the car leaves the line or the bay and drives out to the street
        void SendAway(Car m, Site s, int si)
        {
            m.State = 5; m.Frozen = true; m.Avoid = si;
            m.A = s.Node; m.B = s.Node;
            GoTo(m, G.NX[s.Node], G.NY[s.Node]);
            leaving.Add(m);
        }

        void EndSession(Site s, int si, Conn c, bool done)
        {
            Car m = c.Car;
            if (m == null) return;
            c.Car = null; c.Kw = 0f; c.Demand = 0f;
            if (c.State == 1) c.State = 0;
            int cj = Array.IndexOf(s.Cn, c);
            if (!m.Net || rnd.Next(12) == 0) AddStream("[OCPP] <- StopTransaction " + s.Id + "*" + (cj + 1) + " " + m.SessKwh.ToString("0.0", CultureInfo.InvariantCulture) + " kWh meterStop " + rnd.Next(1000, 90000));
            msgAcc += 2; CountMsg(4, 1.0); CountMsg(2, 1.0);
            if (!m.Net || rnd.NextDouble() < Math.Min(1f, s.PulseP * 4f)) Pulses.Add(MakePulse(si, 1));
            if (done)
            {
                RecordDone(s, m, c);
                FeedLine("[OK] " + m.Plate + " DONE AT " + Clip(s.Title, 26) + ": " + m.SessKwh.ToString("0.0", CultureInfo.InvariantCulture) + " KWH, " + (int)Math.Round(m.Soc * 100f) + "%", m.Net ? 0.04 : 0.5);
            }
            else m.Avoid = si;
            // it drives out of the bay to the nearest street corner
            m.State = 5; m.Frozen = true;
            m.A = s.Node; m.B = s.Node;
            // out of the bay, along the aisle, to the entrance and the street
            m.R[0] = c.Bx; m.R[1] = c.By; int rn = 1;
            for (int i = c.Rt.Length / 2 - 2; i >= 0; i--) { m.R[2 * rn] = c.Rt[2 * i]; m.R[2 * rn + 1] = c.Rt[2 * i + 1]; rn++; }
            m.R[2 * rn] = G.NX[s.Node]; m.R[2 * rn + 1] = G.NY[s.Node]; rn++;
            m.Rn = rn; m.Move = 0f; m.X = c.Bx; m.Y = c.By;
            m.Low = 0.16f + (float)rnd.NextDouble() * 0.14f;
            leaving.Add(m);
        }

        // ------------------------------------------------------------------ drivers whose battery is low look for a station

        int seekCursor;
        double rhoNow;

        void StepSeekers()
        {
            int budget = 2;
            int n = Cars.Length;
            // look at a slice of the cars each step
            for (int k = 0; k < n && budget > 0; k++)
            {
                Car m = Cars[(seekCursor + k) % n];
                if (m.State != 0 || m.Frozen || m.Path != null || m.Soc >= m.Low) continue;
                budget--;
                if (!SendToSite(m)) m.Low = Math.Max(0.05f, m.Low - 0.01f);   // nothing reachable now; try again a little later
            }
            seekCursor = (seekCursor + 40) % n;
        }

        // the driver picks a station: near, not too busy, with fast chargers if the battery is nearly empty
        bool SendToSite(Car m)
        {
            int best = -1; double bs = double.MaxValue;
            bool wantFast = m.VMax >= 100f && m.Soc < 0.28f;
            for (int i = 0; i < Sites.Length; i++)
            {
                Site s = Sites[i];
                if (i == m.Avoid) continue;
                int used = s.Busy + s.Queue.Count + s.Reserved;
                if (used >= s.Cn.Length + 3 || s.Faults >= s.Cn.Length) continue;
                double dx = s.X - m.X, dy = s.Y - m.Y;
                double d = Math.Sqrt(dx * dx + dy * dy) + 80.0;
                double load = Math.Min(1.6, used / (double)s.Cn.Length);
                double sc = d * (1.0 + 0.9 * load) * (0.85 + 0.3 * rnd.NextDouble());
                if (used >= s.Cn.Length) sc *= 2.2 + 0.4 * (used - s.Cn.Length);
                if (wantFast && s.DcCount > 0) sc *= 0.75;
                if (sc < bs) { bs = sc; best = i; }
            }
            m.Avoid = -1;
            if (best < 0) return false;
            Site site = Sites[best];
            List<int> path = G.Path(m.B, site.Node, 1);
            if (path == null) { m.Avoid = best; return false; }
            m.Path = path; m.PathI = 0; m.State = 1; m.Site = best; m.Arrived = false; m.Wait = 0f;
            m.Spd = Math.Max(m.Spd, 15f + 5f * m.Fac);
            bool hasAc = HasKind(site, false), hasDc = HasKind(site, true);
            double pDc = (m.VMax >= 100f ? 0.7 : 0.4) + (m.Soc < 0.2f ? 0.2 : 0.0);
            m.WantDc = !hasAc || (hasDc && rnd.NextDouble() < pDc);
            site.Reserved++;
            return true;
        }

        // cars that have reached their station: a free connector, or the queue
        void StepArrivals()
        {
            int slot = (int)(((hourAbs % 24) + 24) % 24);
            for (int i = 0; i < Cars.Length; i++)
            {
                Car m = Cars[i];
                if (m.State != 1 || !m.Arrived) continue;
                Site s = Sites[m.Site];
                s.Reserved = Math.Max(0, s.Reserved - 1);
                int free = -1, nfree = 0;
                for (int j = 0; j < s.Cn.Length; j++)
                {
                    Conn c = s.Cn[j];
                    if (c.State == 0 && c.Car == null && (c.Dc == m.WantDc || !HasKind(s, m.WantDc))) { nfree++; if (rnd.Next(nfree) == 0) free = j; }   // one of the free ones, at random
                }
                m.Path = null; m.Arrived = false;
                m.ArrivedAt = SimSec; m.Patience = (35.0 + rnd.NextDouble() * 55.0) * 60.0;
                HrArr[slot]++;
                if (free >= 0 && s.Queue.Count == 0) Plug(m, s, m.Site, free);
                else
                {
                    m.State = 2; m.Frozen = true;
                    float qx, qy; QueuePos(s, s.Queue.Count, out qx, out qy);
                    GoTo(m, qx, qy);
                    s.Queue.Add(m);
                    if (s.Queue.Count >= 3 && rnd.Next(3) == 0) FeedLine("[WARN] " + s.Id + " " + Clip(s.Title, 26) + ": " + s.Queue.Count + " DRIVERS WAITING FOR A CONNECTOR", 0.0);
                }
            }
        }

        // ------------------------------------------------------------------ connector faults

        void StepFaults(DateTime now)
        {
            if ((now - nextFault).TotalSeconds > 3.0) nextFault = now;
            for (int rep = 0; rep < 8 && now >= nextFault; rep++) StepFault1(now);
        }

        void StepFault1(DateTime now)
        {
            nextFault = nextFault.AddMilliseconds(120.0 + rnd.NextDouble() * 380.0);   // a network of this size always has a few hundred out of service
            if (Sites.Length == 0) return;
            if (FaultsNow > ConnTotal * 0.0092) return;      // a little under one charge point in a hundred is out of service; a new fault comes when another is back
            for (int tries = 0; tries < 10; tries++)
            {
                int si = rnd.Next(Sites.Length);
                Site s = Sites[si];
                int j = rnd.Next(s.Cn.Length);
                Conn c = s.Cn[j];
                if (c.State == 2) continue;
                string[] kinds = { "GROUND FAILURE", "OVERCURRENT FAILURE", "CONNECTOR LOCK FAILURE", "EV COMMUNICATION ERROR", "POWER METER FAILURE", "HIGH TEMPERATURE" };
                string kind = kinds[rnd.Next(kinds.Length)];
                if (c.Car != null && c.Car.State == 4) EndSession(s, si, c, false);
                else if (c.Car != null) continue;
                c.State = 2; c.FaultKind = kind; c.FaultSince = SimSec; c.FaultUntil = SimSec + (25 + rnd.NextDouble() * 50) * 72.0;      // half an hour to an hour and a half, whatever the speed of the day
                s.FaultTimes.Add(SimSec);
                FaultRec fr = new FaultRec(); fr.T = SimSec; fr.Site = si; fr.Conn = j; fr.Kind = kind;
                Faults.Add(fr); while (Faults.Count > 80) Faults.RemoveAt(0);
                FeedLine("[FAULT] " + s.Id + "*" + (j + 1) + " " + Clip(s.Title, 26) + ": " + kind, 0.12);
                if (rnd.Next(4) == 0) { AddStream("[OCPP] <- StatusNotification " + s.Id + "*" + (j + 1) + " Faulted " + kind.Replace(' ', '_')); AddStream("[OCPP] -> Reset " + s.Id + " Soft"); }
                msgAcc += 2; CountMsg(2, 2.0);
                Alarm(kind.StartsWith("GROUND") || kind.StartsWith("OVERCURRENT") || kind.StartsWith("HIGH") ? Sev.Crit : Sev.Warn);
                return;
            }
        }

        // ------------------------------------------------------------------ what the system says

        int feedBurst, streamBurst;
        DateTime nextLimitEv;

        // a line for the event feed, at most one every second or so (a rate of 0 always goes in)
        void FeedLine(string line, double keepFraction)
        {
            if (warming) return;
            DateTime now = DateTime.UtcNow;
            if (keepFraction > 0.0 && (now < nextFeedLine || rnd.NextDouble() > keepFraction)) return;
            nextFeedLine = now.AddMilliseconds(700);
            AddFeed(line);
        }

        DateTime NextFeedTime(DateTime now)
        {
            if (feedBurst > 0) { feedBurst--; return now.AddMilliseconds(rnd.Next(300, 1200)); }
            double r = rnd.NextDouble(), l = rnd.NextDouble();
            double gap = r < 0.5 ? 2.5 + rnd.NextDouble() * 4.5 : r < 0.85 ? 6 + rnd.NextDouble() * 9 : 12 + rnd.NextDouble() * 15;
            feedBurst = l < 0.5 ? 0 : l < 0.85 ? rnd.Next(1, 3) : rnd.Next(3, 6);
            return now.AddSeconds(gap);
        }

        // quicker when more cars are charging
        DateTime NextStreamTime(DateTime now)
        {
            double busy = Math.Max(0.15, Math.Min(2.5, ChargingNow / 60.0));
            if (streamBurst > 0) { streamBurst--; return now.AddMilliseconds(rnd.Next(40, 260) / busy); }
            double gap = (0.3 + rnd.NextDouble() * 1.8) / busy;
            streamBurst = rnd.Next(1, 12);
            return now.AddSeconds(gap);
        }

        public void AddFeed(string s) { Feed.Add(s); while (Feed.Count > 40) Feed.RemoveAt(0); EvFromFeed(s); }

        public void AddStream(string line, bool count)
        {
            Stream.Add(line);
            while (Stream.Count > 60) Stream.RemoveAt(0);
            if (count) { msgAcc += 1; CountMsg(MsgTypeOf(line), 1.0); }
        }
        public void AddStream(string line) { AddStream(line, true); }

        public static string Clip(string t, int n) { return t.Length <= n ? t : t.Substring(0, Math.Max(1, n - 1)) + "."; }

        string CpOf(Site s, int j) { return s.Id + "*" + (j + 1); }

        // a meter reading from a connector that is charging, else something else
        void StreamAmbient()
        {
            List<Site> act = new List<Site>();
            foreach (Site s in Sites) if (s.Charging > 0) act.Add(s);
            if (act.Count > 0 && rnd.Next(100) < 70)
            {
                Site s = act[rnd.Next(act.Count)];
                for (int tries = 0; tries < 6; tries++)
                {
                    int j = rnd.Next(s.Cn.Length);
                    Conn c = s.Cn[j];
                    if (c.Car == null || c.Car.State != 4) continue;
                    AddStream("[OCPP] <- MeterValues " + CpOf(s, j) + " " + c.Kw.ToString("0.0", CultureInfo.InvariantCulture) + " kW  SoC " + (int)Math.Round(c.Car.Soc * 100f) + "%  " + c.Car.SessKwh.ToString("0.0", CultureInfo.InvariantCulture) + " kWh");
                    return;
                }
            }
            AddStream(Ambient());
        }

        string Cp() { return Sites.Length > 0 ? Sites[rnd.Next(Sites.Length)].Id : Code + "-" + rnd.Next(1000, 9999); }

        string Ambient()
        {
            switch (rnd.Next(14))
            {
                case 0: return "[OCPP] <- BootNotification " + Cp();
                case 1: case 2: case 3: return "[OCPP] <- Heartbeat " + Cp();
                case 4: return "[OCPP] -> Authorize.conf accepted idTag RFID-" + rnd.Next(0x100000, 0xFFFFFF).ToString("X6");
                case 5: return "[OCPP] <- StatusNotification " + Cp() + " Available";
                case 6: return "[OCPP] <- StatusNotification " + Cp() + " Preparing";
                case 7: return "[OK] METER DATA: " + rnd.Next(1000, 9000) + " READINGS COLLECTED";
                case 8: return "[OK] " + ChargingNow + " DRIVERS CHARGING AT " + StationsBusy + " STATIONS, " + QueuedNow + " WAITING";
                case 9: return "[OK] " + Enroute + " DRIVERS ON THE WAY TO A STATION";
                case 10: return "[CPMS] CONFIGURATION SYNCED FOR " + Cp();
                case 11: return "[OK] CHARGING POWER " + (ChargeKw / 1000.0).ToString("0.00", CultureInfo.InvariantCulture) + " MW, " + (int)Math.Round(100.0 * ChargingNow / Math.Max(1, ConnTotal)) + "% OF CONNECTORS IN USE";
                default: return "[OCPP] <- Heartbeat " + Cp();
            }
        }
    }
}
