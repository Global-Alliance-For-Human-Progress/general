// The simulation every display reads from: a day that runs about 70 times faster than real time, the electric
// cars on the real streets, the charging sites with their connectors, the trains and trams, and (in
// Power.cs) the substations, feeders, generation, frequency and price. Cars drive to a charging site, wait
// in the queue if it is full, plug in, charge along a real charging curve (constant power, then tapering off)
// while the site shares out what its transformer can give, and drive on. Everything on the map and in the
// graphs is made from these same numbers. The map is real; the numbers are made up.
using System;
using System.Collections.Generic;
using System.Globalization;

namespace ChargeLock
{
    // Switches for testing, read from environment variables; a normal run never sets them.
    //   CHARGELOCK_HOUR  hour of the day to start at     CHARGELOCK_SPEED  day speed (default 72)
    //   CHARGELOCK_VIEW  map views in order, e.g. 2,0,3  CHARGELOCK_EVENT seconds between events
    //   CHARGELOCK_EVENTKIND  0 load peak, 1 plant trip, 2 feeder trip: only that kind;  CHARGELOCK_VIEWSECS  seconds per map view;  CHARGELOCK_SIZE  e.g. 1536x864, the size of a /render picture
    static class Dbg
    {
        public static double Hour = -1, Speed = 72, EventGap = -1, ViewSecs = -1;
        public static int EventKind = -1, SizeW = 0, SizeH = 0;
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
                s = Environment.GetEnvironmentVariable("CHARGELOCK_EVENT");
                if (s != null && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d) && d > 0) EventGap = d;
                s = Environment.GetEnvironmentVariable("CHARGELOCK_EVENTKIND");
                int ek; if (s != null && int.TryParse(s, out ek)) EventKind = ek;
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

    // An electric car on its way along the streets, or at a charging site.
    class Car
    {
        public int Id;
        public int State;                 // 0 driving, 1 on its way to a site, 2 queued at a site, 3 pulling into a bay, 4 charging, 5 leaving
        public float Soc;                 // battery, 0..1
        public float CapKwh, VMax, AcMax, Taper, Target;   // battery size, fastest DC and AC it takes, where the curve tapers, where it stops
        public bool WantDc;
        public int A, B;                  // the street segment it is on, from node A to node B
        public float T, Len, Spd, Fac;
        public float Cur, Wait;           // the speed it is doing now, and how long it stands still
        public float X, Y, Dx = 1f, Dy;
        public bool Frozen, Arrived;
        public List<int> Path;
        public int PathI;
        public int Site = -1, Conn = -1;
        public float Kw, SessKwh, StartSoc;
        public double SessStart;          // sim seconds
        public float Px, Py, Tx, Ty, Move;   // moving between two places at a site: from, to, how far (0..1)
        public int Paint;
    }

    class Train
    {
        public string Id;
        public int Kind;                  // 0 train, 1 tram, 2 subway, 3 light rail
        public int A, B, From = -1;
        public float T, Len, Spd, Fac;
        public float Cur, Wait;
        public float X, Y, Dx = 1f, Dy;
        public bool Frozen;
        public float Mw;                  // what it draws from the overhead line now
    }

    // one connector (a plug) at a charging site
    class Conn
    {
        public float MaxKw;
        public bool Dc;
        public Car Car;
        public int State;                 // 0 free, 1 taken (a car is pulling in or charging), 2 fault
        public double FaultUntil;
        public float Kw, Demand;          // what it gives now, and what the car would take if nothing held it back
        public float Bx, By, Face;        // the bay: its middle (metres on the map) and which way the nose points
    }

    // a charging site: a group of connectors behind one grid connection
    class Site
    {
        public string Id, Name;
        public float X, Y;
        public int Cap, Node, Sub = -1;
        public Conn[] Cn;
        public readonly List<Car> Queue = new List<Car>();
        public int Reserved;              // cars on their way here
        public float LimitKw, TrafoKva;   // what the grid connection allows, and the transformer behind it
        public float Fac = 1f, GridFac = 1f;   // how much of what the cars want they get: smart charging
        public double LoadKw, DemandKw, EnergyKwh;
        public float Hw, Hh;              // half size of the layout in metres
        public int Busy, Faults, Charging;
        public double LastLimitMsg;
        public bool Throttling { get { return Fac < 0.97f; } }
        public Series Hist = new Series(120);
    }

    // something that happens to the grid: a load peak, a plant trip, a line trip
    class Evt
    {
        public int Seq, Kind;             // 0 load peak at a substation, 1 power plant trip, 2 line trip
        public DateTime Start;
        public double Dur;
        public int Sub = -1, Plant = -1, Feeder = -1;
        public float Mw;
        public string Title = "", Detail = "";
        public double Age { get { return (DateTime.UtcNow - Start).TotalSeconds; } }
    }

    class Alarm { public double SimSec; public int Sev; public string Text; }

    // a ring that spreads from a site when a session starts or stops
    class Pulse { public int Site; public DateTime T0; public int Kind; }

    partial class Sim
    {
        public const float TS = 1.5f;     // streets: cars and trains run a little faster than real time
        public readonly City City;
        public readonly RoadGraph G, R;   // streets and rails
        readonly Random rnd = new Random(Guid.NewGuid().GetHashCode());

        public Car[] Cars;
        public Train[] Trains;
        public Site[] Sites;
        public readonly List<string> Feed = new List<string>(), Stream = new List<string>();
        public readonly List<Alarm> Alarms = new List<Alarm>();
        public readonly List<Pulse> Pulses = new List<Pulse>();
        public string Code;

        // the day
        public double Speed = Dbg.Speed;          // simulated seconds per real second
        public double SimSec;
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

        // charging, summed up each second
        public int ChargingNow, QueuedNow, FaultsNow, EvsOnRoad, Enroute, TrainsRunning, ConnTotal, DcCharging, AcCharging;
        public double ChargeKw, AcKw, DcKw, CurtailKw, DemandKw;
        public double EnergyToday;                // kWh delivered today
        public int SessionsToday;
        readonly List<double> startTimes = new List<double>();   // when sessions started (sim seconds), for sessions per minute
        public double SessionsPer15;              // sessions started in the last 15 simulated minutes
        public double MsgRate;
        double msgAcc;

        const int WarmSteps = 3100;
        bool warming;
        DateTime last, nextSecond, nextArrival, nextFault, nextStream, nextFeed;
        bool tickedOnce;

        public Sim(City city)
        {
            City = city;
            G = new RoadGraph(city.Roads, false);
            R = new RoadGraph(city.Rails, true);
            Code = (city.Name.Length >= 2 ? city.Name.Substring(0, 2) : "EV").ToUpperInvariant();
            BuildSites();
            BuildCars();
            BuildTrains();
            BuildNet();                           // Power.cs: substations, feeders, infeeds, plants
            // The day starts at a random hour. Before it is shown, the simulation runs ahead for 310 seconds
            // (about five hours of grid time) so every graph already has its history and the sessions are
            // in their usual pattern; the clock is set back so that the run ends at the hour it starts at.
            double h0 = Dbg.Hour >= 0 ? Dbg.Hour : rnd.NextDouble() * 24.0;
            SimSec = 86400.0 + h0 * 3600.0 - WarmSteps * 0.1 * Speed;
            PreWarm();
            StepSites(DateTime.UtcNow, 0.001f, 0.0);   // what the cars already charging draw
            InitPower();                          // Power.cs
            warming = true;
            DateTime v = DateTime.UtcNow;
            last = v; nextSecond = v; nextArrival = v; nextFault = v.AddSeconds(8); nextStream = v; nextFeed = v.AddSeconds(2);
            for (int i = 0; i < 8; i++) AddFeed(Ambient());
            for (int i = 0; i < 30; i++) AddStream(Ambient(), false);
            Sample();
            for (int i = 0; i < WarmSteps; i++) { v = v.AddMilliseconds(100); Step(v, 0.1f); }
            warming = false;
            DateTime now = DateTime.UtcNow;
            last = now; nextSecond = now; nextArrival = now; nextFault = now.AddSeconds(8); nextStream = now; nextFeed = now.AddSeconds(2);
            Feed.Clear(); for (int i = 0; i < 8; i++) AddFeed(Ambient());
            Calibrate();                          // Power.cs
            SeedAlarms();                         // Power.cs
            Sample();
        }

        // ------------------------------------------------------------------ the charging sites

        static readonly string[] Brands = { "EWZ", "Migrol", "Electra", "Swisscharge", "Tesla", "Green Motion", "Plug'n Roll", "energie360" };

        void BuildSites()
        {
            List<Site> list = new List<Site>();
            foreach (Charger c in City.Chargers)
            {
                Site s = null;
                foreach (Site o in list)
                {
                    float dx = o.X - c.X, dy = o.Y - c.Y;
                    if (dx * dx + dy * dy < 40f * 40f) { s = o; break; }
                }
                if (s != null) { s.Cap += Math.Max(1, c.Cap); if (s.Name.Length == 0 && c.Name != null) s.Name = c.Name; continue; }
                s = new Site();
                s.X = c.X; s.Y = c.Y; s.Cap = Math.Max(1, Math.Min(60, c.Cap)); s.Name = c.Name ?? "";
                list.Add(s);
            }
            // a city with few charging stations on the map gets some more, at random corners of the street grid
            int extra = Math.Max(0, 24 - list.Count);
            for (int i = 0; i < extra && G.CarNodes.Count > 0; i++)
            {
                int n = G.CarNodes[rnd.Next(G.CarNodes.Count)];
                Site s = new Site();
                s.X = G.NX[n]; s.Y = G.NY[n]; s.Cap = new[] { 2, 2, 2, 4, 6, 8, 12 }[rnd.Next(7)]; s.Name = Brands[rnd.Next(Brands.Length)] + " " + City.NearestPlace(s.X, s.Y);
                list.Add(s);
            }
            List<Site> ok = new List<Site>();
            foreach (Site s in list)
            {
                s.Node = G.Nearest(s.X, s.Y, 1);
                if (s.Node < 0) continue;
                if (s.Name.Length == 0) s.Name = City.NearestPlace(s.X, s.Y);
                s.Id = Code + "-" + (1000 + (ok.Count * 7919 + 13) % 9000);
                MakeConnectors(s);
                ok.Add(s);
            }
            Sites = ok.ToArray();
        }

        void MakeConnectors(Site s)
        {
            int n = s.Cap;
            s.Cn = new Conn[n];
            float sum = 0f;
            for (int j = 0; j < n; j++)
            {
                Conn c = new Conn();
                if (n >= 13) { c.Dc = j % 4 == 0; c.MaxKw = c.Dc ? 150f : 22f; }
                else if (n >= 6) { c.Dc = j < n / 2; c.MaxKw = c.Dc ? 150f : 22f; }
                else if (n >= 3) { c.Dc = true; c.MaxKw = 50f; }
                else { c.Dc = false; c.MaxKw = 22f; }
                sum += c.MaxKw;
                s.Cn[j] = c;
            }
            // the grid connection holds back what a full site could draw
            s.LimitKw = Math.Max(44f, (float)Math.Round(sum * 0.45f / 10f) * 10f);
            s.TrafoKva = (float)Math.Round(s.LimitKw / 0.9f / 50f) * 50f;
            // the layout: rows of up to ten bays, facing each other in pairs with a lane between
            const float pitch = 3.2f, bayL = 5.2f, lane = 6.5f, gap = 4f;
            int per = n <= 12 ? n : Math.Min(24, (int)Math.Ceiling(Math.Sqrt(n) * 2.4)), rows = (n + per - 1) / per, pairs = (rows + 1) / 2;
            float pairH = 2f * bayL + lane, totalH = pairs * pairH + (pairs - 1) * gap;
            for (int j = 0; j < n; j++)
            {
                int r = j / per, i = j % per, rowN = Math.Min(per, n - r * per), pair = r / 2;
                float yc = -totalH / 2f + pair * (pairH + gap) + pairH / 2f;
                float off = lane / 2f + bayL / 2f;
                bool top = r % 2 == 0;
                s.Cn[j].Bx = s.X + (i - (rowN - 1) / 2f) * pitch;
                s.Cn[j].By = s.Y + yc + (top ? -off : off);
                s.Cn[j].Face = top ? 1f : -1f;
            }
            s.Hw = per * pitch / 2f + 2f; s.Hh = totalH / 2f + 2f;
        }

        // where the nth car in the queue waits: in a line out of the site's entrance (the west side)
        public void QueuePos(Site s, int i, out float x, out float y)
        {
            x = s.X - s.Hw - 6f - i * 4.8f; y = s.Y;
        }

        // ------------------------------------------------------------------ cars and trains

        static readonly float[] CarSpeed = { 24f, 16f, 13f, 11f, 8f, 5f, 3f };
        static readonly float[] TrainSpeed = { 22f, 8f, 18f, 15f };

        void BuildCars()
        {
            int nCars = Math.Max(300, Math.Min(900, Sites.Length * 14));
            Cars = new Car[nCars];
            for (int i = 0; i < nCars; i++) Cars[i] = NewCar();
        }

        Car NewCar()
        {
            Car m = new Car();
            m.Id = rnd.Next(1000, 9999);
            m.Fac = 0.8f + (float)rnd.NextDouble() * 0.4f;
            m.Paint = rnd.Next(6);
            int start = G.CarNodes[rnd.Next(G.CarNodes.Count)];
            if (rnd.Next(100) < 85 && City.Buildings.Count > 0)
            {
                Poly bl = City.Buildings[rnd.Next(City.Buildings.Count)];
                int near = G.Nearest(bl.Cx, bl.Cy, 1);
                if (near >= 0) start = near;
            }
            int b = PickCar(start, -1);
            m.A = start; m.B = b < 0 ? start : b;
            SetSegment(m, start, m.B, true);
            m.T = (float)rnd.NextDouble() * m.Len;
            Place(m);
            Profile(m);
            return m;
        }

        // what kind of electric car it is: battery size, how fast it can take DC and AC
        void Profile(Car m)
        {
            int r = rnd.Next(100);
            if (r < 20) { m.CapKwh = 38f; m.VMax = 50f; m.AcMax = 7.4f; }
            else if (r < 65) { m.CapKwh = 60f; m.VMax = 120f; m.AcMax = 11f; }
            else if (r < 90) { m.CapKwh = 82f; m.VMax = 170f; m.AcMax = 11f; }
            else { m.CapKwh = 100f; m.VMax = 250f; m.AcMax = 22f; }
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
            if (!setSpeed) return;
            byte cls = 4;
            foreach (Edge e in G.Adj[a]) if (e.To == b) { cls = e.Cls; break; }
            m.Spd = CarSpeed[Math.Min(6, (int)cls)] * m.Fac;
        }

        void Place(Car m)
        {
            float f = m.Len > 0.01f ? m.T / m.Len : 0f;
            m.X = G.NX[m.A] + (G.NX[m.B] - G.NX[m.A]) * f;
            m.Y = G.NY[m.A] + (G.NY[m.B] - G.NY[m.A]) * f;
        }

        void MoveCar(Car m, float dt)
        {
            if (m.State >= 2) return;
            if (m.Frozen) return;
            float ds = dt * TS;
            if (m.Wait > 0f) { m.Wait -= ds; m.Cur = 0f; return; }
            float target = m.Spd;
            if (m.Path == null && m.Len - m.T < 30f && G.Adj[m.B].Count >= 3) target *= 0.4f;
            if (m.Cur < target) m.Cur = Math.Min(target, m.Cur + 2.2f * ds);
            else m.Cur = Math.Max(target, m.Cur - 4f * ds);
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
        }

        void BuildTrains()
        {
            float railKm = 0f;
            foreach (Poly p in City.Rails) for (int i = 1; i < p.X.Length; i++) railKm += (float)Math.Sqrt((p.X[i] - p.X[i - 1]) * (p.X[i] - p.X[i - 1]) + (p.Y[i] - p.Y[i - 1]) * (p.Y[i] - p.Y[i - 1]));
            railKm /= 1000f;
            int nTrains = R.Count == 0 ? 0 : (int)Math.Max(8, Math.Min(70, railKm / 1.1f));
            Trains = new Train[nTrains];
            for (int i = 0; i < nTrains; i++) Trains[i] = NewTrain(i);
        }

        Train NewTrain(int i)
        {
            Train t = new Train();
            t.Fac = 0.85f + (float)rnd.NextDouble() * 0.3f;
            int start = R.AllNodes[rnd.Next(R.AllNodes.Count)];
            Pick(t, start, -1);
            t.T = (float)rnd.NextDouble() * t.Len;
            TrainPlace(t);
            t.Id = (t.Kind == 1 ? "TRAM " : t.Kind == 2 ? "U" : t.Kind == 3 ? "LR " : i % 3 == 0 ? "IC " : "S") + rnd.Next(1, 99);
            return t;
        }

        // the next stretch of track, carrying straight on if it can
        void Pick(Train t, int at, int from)
        {
            List<Edge> adj = R.Adj[at];
            Edge best = null; float bestDot = -2f;
            foreach (Edge e in adj)
            {
                if (e.To == from) continue;
                float dx = R.NX[e.To] - R.NX[at], dy = R.NY[e.To] - R.NY[at];
                float len = (float)Math.Sqrt(dx * dx + dy * dy);
                float dot = len < 0.01f ? 0f : (dx * t.Dx + dy * t.Dy) / len;
                dot += (float)rnd.NextDouble() * 0.5f;
                if (dot > bestDot) { bestDot = dot; best = e; }
            }
            if (best == null && adj.Count > 0) best = adj[0];
            if (best == null) { t.Frozen = true; return; }
            t.From = from; t.A = at; t.B = best.To; t.Len = best.Len;
            float ddx = R.NX[t.B] - R.NX[at], ddy = R.NY[t.B] - R.NY[at];
            if (t.Len > 0.01f) { t.Dx = ddx / t.Len; t.Dy = ddy / t.Len; }
            t.Kind = best.Cls;
            t.Spd = TrainSpeed[Math.Min(3, (int)best.Cls)] * t.Fac;
        }

        void TrainPlace(Train t)
        {
            float f = t.Len > 0.01f ? t.T / t.Len : 0f;
            t.X = R.NX[t.A] + (R.NX[t.B] - R.NX[t.A]) * f;
            t.Y = R.NY[t.A] + (R.NY[t.B] - R.NY[t.A]) * f;
        }

        void MoveTrain(Train t, float dt)
        {
            if (t.Frozen) return;
            float ds = dt * TS;
            if (t.Wait > 0f) { t.Wait -= ds; t.Cur = 0f; t.Mw = 0.15f; return; }
            bool accel = t.Cur < t.Spd * 0.97f;
            if (t.Cur < t.Spd) t.Cur = Math.Min(t.Spd, t.Cur + 0.9f * ds); else t.Cur = Math.Max(t.Spd, t.Cur - 1.2f * ds);
            // power from the overhead line: a lot while speeding up, less at a steady pace
            float peak = t.Kind == 0 ? 3.6f : t.Kind == 1 ? 0.5f : t.Kind == 2 ? 2.2f : 1.4f;
            t.Mw = peak * (accel ? 1f : 0.32f + 0.18f * t.Cur / Math.Max(1f, t.Spd)) + 0.15f;
            float d = t.Cur * ds;
            for (int guard = 0; d > 0f && guard < 8; guard++)
            {
                float rem = t.Len - t.T;
                if (d < rem) { t.T += d; break; }
                d -= rem;
                int at = t.B, from = t.A;
                Pick(t, at, from);
                t.T = 0f;
                if (t.Frozen) break;
                // a stop at a station: they stand a while
                foreach (Pt st in City.Stations)
                {
                    float sx = st.X - R.NX[at], sy = st.Y - R.NY[at];
                    if (sx * sx + sy * sy < 40f * 40f) { t.Wait = 12f + (float)rnd.NextDouble() * 20f; t.Cur = 0f; break; }
                }
                if (t.Wait > 0f) break;
            }
            TrainPlace(t);
        }

        // ------------------------------------------------------------------ the day's demand for charging

        static readonly double[] RhoKeys = { 0.12, 0.10, 0.09, 0.09, 0.10, 0.14, 0.20, 0.26, 0.28, 0.27, 0.28, 0.30, 0.32, 0.31, 0.30, 0.32, 0.38, 0.52, 0.60, 0.58, 0.50, 0.38, 0.26, 0.17 };

        // how much of all the connectors should be in use at this hour: a night valley, a morning bump,
        // a busy afternoon and the evening peak
        public static double Rho(double hour) { return Prof(RhoKeys, hour); }

        // ------------------------------------------------------------------ cars already charging when it starts

        void PreWarm()
        {
            double rho = Rho(Hour);
            int car = 0;
            foreach (Site s in Sites)
                for (int j = 0; j < s.Cn.Length; j++)
                {
                    // fast chargers are busy for a short time only, so fewer of them are in use at any moment
                    if (rnd.NextDouble() > rho * (s.Cn[j].Dc ? 0.5 : 1.0) * (0.85 + 0.3 * rnd.NextDouble()) || car >= Cars.Length) continue;
                    Car m = Cars[car++];
                    SetupSession(m, s, j, true);
                    float tg = m.Target;
                    m.Soc = m.StartSoc + (tg - m.StartSoc) * (float)rnd.NextDouble() * 0.9f;
                    m.SessKwh = (m.Soc - m.StartSoc) * m.CapKwh;
                    m.SessStart = SimSec - m.SessKwh / Math.Max(5f, 0.6f * (m.WantDc ? 100f : 11f)) * 3600.0;
                    m.State = 4; m.Move = 1f; m.Frozen = true;
                    m.X = s.Cn[j].Bx; m.Y = s.Cn[j].By;
                    s.Cn[j].State = 1; s.Cn[j].Car = m;
                }
        }

        // a car takes a connector: what it wants, from what charge to what charge
        void SetupSession(Car m, Site s, int j, bool silent)
        {
            Conn c = s.Cn[j];
            m.Site = Array.IndexOf(Sites, s); m.Conn = j;
            m.WantDc = c.Dc;
            m.StartSoc = c.Dc ? 0.08f + (float)rnd.NextDouble() * 0.27f : 0.15f + (float)rnd.NextDouble() * 0.5f;
            m.Target = c.Dc ? 0.8f : 0.9f + (float)rnd.NextDouble() * 0.1f;
            m.Soc = m.StartSoc; m.SessKwh = 0f; m.Kw = 0f;
            m.SessStart = SimSec;
        }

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

        // one step of the whole simulation (also used to run it ahead at the start)
        void Step(DateTime now, float dt)
        {
            double dSim = dt * Speed;
            SimSec += dSim;

            foreach (Car m in Cars) MoveCar(m, dt);
            foreach (Train t in Trains) MoveTrain(t, dt);
            StepSites(now, dt, dSim);
            StepArrivals(now);
            StepFaults(now);
            StepNet(now, dt);                      // Power.cs: loads, flows, events
            if (now >= nextFeed) { AddFeed(Ambient()); nextFeed = NextFeedTime(now); }
            if (now >= nextStream) { StreamAmbient(); nextStream = NextStreamTime(now); }
            if (now >= nextSecond)
            {
                nextSecond = now.AddSeconds(1);
                Sample();
                // some cars park for a while and others set off again
                for (int k = rnd.Next(0, 4); k > 0; k--)
                {
                    Car pk = Cars[rnd.Next(Cars.Length)];
                    if (pk.State == 0 && !pk.Frozen && pk.Wait <= 0f && rnd.Next(100) < 70) { pk.Wait = 40f + (float)rnd.NextDouble() * 200f; pk.Cur = 0f; }
                }
            }
            for (int i = Pulses.Count - 1; i >= 0; i--) if ((now - Pulses[i].T0).TotalSeconds > 2.6) Pulses.RemoveAt(i);
        }

        // the numbers that go into the graphs, once a second
        void Sample()
        {
            int ch = 0, dc = 0, q = 0, fl = 0, tr = 0, on = 0, en = 0, nconn = 0;
            double kw = 0, akw = 0, dkw = 0, dem = 0;
            foreach (Site s in Sites)
            {
                int busy = 0, chg = 0, f = 0; double load = 0, demand = 0;
                foreach (Conn c in s.Cn)
                {
                    nconn++;
                    if (c.State == 2) f++;
                    if (c.Car != null) busy++;
                    if (c.Car != null && c.Car.State == 4) { chg++; load += c.Kw; demand += c.Demand; if (c.Dc) { dc++; dkw += c.Kw; } else akw += c.Kw; }
                }
                s.Busy = busy; s.Charging = chg; s.Faults = f; s.LoadKw = load; s.DemandKw = demand;
                s.Hist.Push(load);
                ch += chg; q += s.Queue.Count; fl += f; kw += load; dem += demand;
            }
            foreach (Train t in Trains) if (!t.Frozen) tr++;
            foreach (Car m in Cars)
            {
                if (m.State == 1) { en++; on++; }
                else if (m.State == 0 && !m.Frozen && m.Wait <= 8f) on++;
            }
            ChargingNow = ch; DcCharging = dc; AcCharging = ch - dc; QueuedNow = q; FaultsNow = fl; TrainsRunning = tr; EvsOnRoad = on; Enroute = en; ConnTotal = nconn;
            ChargeKw = kw; AcKw = akw; DcKw = dkw; DemandKw = dem; CurtailKw = Math.Max(0.0, dem - kw);
            while (startTimes.Count > 0 && startTimes[0] < SimSec - 900.0) startTimes.RemoveAt(0);
            SessionsPer15 = startTimes.Count;
            MsgRate = msgAcc; msgAcc = 0;
            SamplePower();                          // Power.cs: pushes every series
        }

        // ------------------------------------------------------------------ sites: connectors, queues, smart charging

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

        void StepSites(DateTime now, float dt, double dSim)
        {
            double dh = dSim / 3600.0;
            float freqFac = FreqFactor();
            for (int si = 0; si < Sites.Length; si++)
            {
                Site s = Sites[si];
                // connectors that were out of service come back
                foreach (Conn c in s.Cn)
                    if (c.State == 2 && SimSec >= c.FaultUntil)
                    {
                        c.State = 0;
                        int cj = Array.IndexOf(s.Cn, c);
                        AddAlarm(0, "CONNECTOR " + s.Id + "*" + (cj + 1) + " BACK IN SERVICE");
                        AddStream("[OCPP] <- StatusNotification " + s.Id + "*" + (cj + 1) + " Available");
                    }
                // cars arriving, moving into their bay, leaving
                foreach (Conn c in s.Cn)
                {
                    Car m = c.Car;
                    if (m == null) continue;
                    if (m.State == 3)
                    {
                        m.Move = Math.Min(1f, m.Move + dt / 2.4f);
                        MoveAlong(m);
                        if (m.Move >= 1f)
                        {
                            m.State = 4; m.SessStart = SimSec; m.Frozen = true;
                            startTimes.Add(SimSec); if (!warming) SessionsToday++; msgAcc += 2;
                            Pulses.Add(MakePulse(si, 0));
                            AddStream("[OCPP] <- StartTransaction " + s.Id + "*" + (Array.IndexOf(s.Cn, c) + 1) + " idTag RFID-" + rnd.Next(0x100000, 0xFFFFFF).ToString("X6") + " meterStart " + rnd.Next(1000, 90000));
                            if (rnd.Next(4) == 0) AddFeed("[OCPP] " + s.Id + " SESSION STARTED, CAR PLUGGED IN (" + (int)Math.Round(m.Soc * 100f) + "%)");
                        }
                    }
                }
                for (int qi = 0; qi < s.Queue.Count; qi++)
                {
                    Car m = s.Queue[qi];
                    if (m.Move < 1f) m.Move = Math.Min(1f, m.Move + dt / 1.8f);
                    // keep its place in the line
                    float qx, qy; QueuePos(s, qi, out qx, out qy);
                    if (Math.Abs(m.Tx - qx) > 0.2f || Math.Abs(m.Ty - qy) > 0.2f) { m.Px = m.X; m.Py = m.Y; m.Tx = qx; m.Ty = qy; m.Move = 0f; }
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

                // smart charging: what the cars want, what the grid connection and the grid allow
                double demand = 0;
                foreach (Conn c in s.Cn)
                {
                    if (c.Car != null && c.Car.State == 4) { c.Demand = CarDemand(c.Car, c); demand += c.Demand; }
                    else { c.Demand = 0f; c.Kw = 0f; }
                }
                float gridFac = Math.Min(SubFactor(s.Sub), freqFac);
                s.GridFac += (gridFac - s.GridFac) * Math.Min(1f, dt * 2f);
                float want = (float)(demand > 1.0 ? Math.Min(1.0, Math.Min(s.GridFac, s.LimitKw / demand)) : 1.0);
                s.Fac += (want - s.Fac) * Math.Min(1f, dt * 3f);
                if (s.Fac < 0.9f && demand > 1.0 && SimSec - s.LastLimitMsg > 600)
                {
                    s.LastLimitMsg = SimSec;
                    AddStream("[SMART] -> SetChargingProfile " + s.Id + " site limit " + (int)(s.LimitKw * Math.Min(1f, s.GridFac)) + " kW (" + (int)(s.Fac * 100f) + "% of demand)");
                    msgAcc += 1;
                }
                // charge
                foreach (Conn c in s.Cn)
                {
                    Car m = c.Car;
                    if (m == null || m.State != 4) continue;
                    c.Kw = c.Demand * Math.Max(0f, Math.Min(1f, s.Fac));
                    m.Kw = c.Kw;
                    float de = (float)(c.Kw * dh);
                    m.Soc = Math.Min(1f, m.Soc + de / m.CapKwh);
                    m.SessKwh += de; s.EnergyKwh += de; if (!warming) EnergyToday += de;
                    if (m.Soc >= m.Target - 0.0005f) EndSession(s, si, c, true);
                }
            }
            StepLeaving(dt);
            // every charging connector reports its meter every few minutes
            msgAcc += ChargingNow * dSim / 300.0;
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

        void MoveAlong(Car m)
        {
            float e = Pal.Smooth(m.Move);
            m.X = m.Px + (m.Tx - m.Px) * e; m.Y = m.Py + (m.Ty - m.Py) * e;
        }

        // cars that have finished and drive out of the bay back to the street
        readonly List<Car> leaving = new List<Car>();

        void StepLeaving(float dt)
        {
            for (int i = leaving.Count - 1; i >= 0; i--)
            {
                Car m = leaving[i];
                m.Move = Math.Min(1f, m.Move + dt / 2.2f);
                MoveAlong(m);
                if (m.Move >= 1f)
                {
                    leaving.RemoveAt(i);
                    m.State = 0; m.Site = -1; m.Conn = -1; m.Frozen = false; m.Arrived = false; m.Path = null; m.Cur = 0f; m.Wait = 0f;
                    int next = PickCar(m.A, -1);
                    SetSegment(m, m.A, next < 0 ? m.A : next, true);
                    m.T = 0f; Place(m);
                }
            }
        }

        // a car takes a free connector: it pulls into the bay
        void Plug(Car m, Site s, int si, int j)
        {
            Conn c = s.Cn[j];
            c.State = 1; c.Car = m;
            SetupSession(m, s, j, false);
            m.State = 3; m.Frozen = true; m.Path = null;
            m.Px = m.X; m.Py = m.Y; m.Tx = c.Bx; m.Ty = c.By; m.Move = 0f;
        }

        void EndSession(Site s, int si, Conn c, bool done)
        {
            Car m = c.Car;
            if (m == null) return;
            c.Car = null; c.Kw = 0f; c.Demand = 0f;
            if (c.State == 1) c.State = 0;
            AddStream("[OCPP] <- StopTransaction " + s.Id + "*" + (Array.IndexOf(s.Cn, c) + 1) + " " + m.SessKwh.ToString("0.0", CultureInfo.InvariantCulture) + " kWh meterStop " + rnd.Next(1000, 90000));
            msgAcc += 2;
            Pulses.Add(MakePulse(si, 1));
            // it drives out of the bay to the nearest street corner
            m.State = 5; m.Frozen = true;
            m.Px = c.Bx; m.Py = c.By; m.A = s.Node; m.B = s.Node;
            m.Tx = G.NX[s.Node]; m.Ty = G.NY[s.Node]; m.Move = 0f;
            leaving.Add(m);
        }

        // ------------------------------------------------------------------ cars heading for a charger

        void StepArrivals(DateTime now)
        {
            // cars that have reached their site: a free connector, or the queue
            for (int i = 0; i < Cars.Length; i++)
            {
                Car m = Cars[i];
                if (m.State != 1 || !m.Arrived) continue;
                Site s = Sites[m.Site];
                s.Reserved = Math.Max(0, s.Reserved - 1);
                int free = -1;
                for (int j = 0; j < s.Cn.Length; j++)
                {
                    Conn c = s.Cn[j];
                    if (c.State == 0 && c.Car == null && (c.Dc == m.WantDc || !HasKind(s, m.WantDc))) { free = j; break; }
                }
                m.Path = null; m.Arrived = false;
                if (free >= 0 && s.Queue.Count == 0) Plug(m, s, m.Site, free);
                else
                {
                    m.State = 2; m.Frozen = true;
                    float qx, qy; QueuePos(s, s.Queue.Count, out qx, out qy);
                    m.Px = m.X; m.Py = m.Y; m.Tx = qx; m.Ty = qy; m.Move = 0f;
                    s.Queue.Add(m);
                    if (s.Queue.Count >= 3 && rnd.Next(3) == 0) AddFeed("[WARN] " + s.Id + " " + s.Name.ToUpperInvariant() + ": " + s.Queue.Count + " CARS WAITING FOR A CONNECTOR");
                }
            }
            if (now < nextArrival) return;
            // how many cars should be charging, queueing or on their way right now
            int busy = 0, open = 0;
            foreach (Site s in Sites)
            {
                foreach (Conn c in s.Cn) { if (c.State != 2) open++; if (c.Car != null) busy++; }
                busy += s.Queue.Count + s.Reserved;
            }
            double want = Rho(Hour) * open * (0.94 + 0.12 * Math.Sin(SimSec * 0.0007));
            if (busy >= want) { nextArrival = now.AddSeconds(0.25); return; }
            nextArrival = now.AddSeconds(0.12 + rnd.NextDouble() * 0.5);
            // a site, favouring big ones with room
            double total = 0; double[] w = new double[Sites.Length];
            for (int i = 0; i < Sites.Length; i++)
            {
                Site s = Sites[i];
                int used = s.Busy + s.Queue.Count + s.Reserved;
                if (used >= s.Cn.Length + 3) continue;
                int dcN = 0; foreach (Conn c in s.Cn) if (c.Dc) dcN++;
                w[i] = Math.Pow(s.Cn.Length, 0.8) * (1.0 + 1.2 * dcN / s.Cn.Length) * (0.15 + Math.Max(0.0, 1.0 - used / (double)s.Cn.Length));
                total += w[i];
            }
            if (total <= 0) return;
            double pickW = rnd.NextDouble() * total; int sel = 0;
            for (int i = 0; i < w.Length; i++) { pickW -= w[i]; if (pickW <= 0) { sel = i; break; } }
            Site site = Sites[sel];
            // the nearest of a few driving cars
            Car best = null; float bd = float.MaxValue;
            for (int k = 0; k < 36; k++)
            {
                Car m = Cars[rnd.Next(Cars.Length)];
                if (m.State != 0 || m.Frozen || m.Path != null) continue;
                float dx = m.X - site.X, dy = m.Y - site.Y, d = dx * dx + dy * dy;
                if (d < bd) { bd = d; best = m; }
            }
            if (best == null) return;
            List<int> path = G.Path(best.B, site.Node, 1);
            if (path == null) return;
            best.Path = path; best.PathI = 0; best.State = 1; best.Site = sel; best.Arrived = false; best.Wait = 0f;
            best.Spd = Math.Max(best.Spd, 11f + 4f * best.Fac);
            bool hasAc = HasKind(site, false), hasDc = HasKind(site, true);
            best.WantDc = !hasAc || (hasDc && rnd.NextDouble() < (best.VMax >= 100f ? 0.75 : 0.4));
            site.Reserved++;
        }

        // ------------------------------------------------------------------ connector faults

        void StepFaults(DateTime now)
        {
            if (now < nextFault) return;
            nextFault = now.AddSeconds(14 + rnd.NextDouble() * 26);
            if (Sites.Length == 0) return;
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
                c.State = 2; c.FaultUntil = SimSec + (25 + rnd.NextDouble() * 50) * Speed;
                AddAlarm(1, "CONNECTOR " + s.Id + "*" + (j + 1) + ": " + kind);
                AddFeed("[FAULT] " + s.Id + "*" + (j + 1) + " " + s.Name.ToUpperInvariant() + ": " + kind);
                AddStream("[OCPP] <- StatusNotification " + s.Id + "*" + (j + 1) + " Faulted " + kind.Replace(' ', '_'));
                AddStream("[OCPP] -> Reset " + s.Id + " Soft");
                msgAcc += 2;
                return;
            }
        }

        public void AddAlarm(int sev, string text)
        {
            Alarm a = new Alarm(); a.SimSec = SimSec; a.Sev = sev; a.Text = text;
            Alarms.Add(a);
            while (Alarms.Count > 60) Alarms.RemoveAt(0);
        }

        // ------------------------------------------------------------------ what the system says

        int feedBurst, streamBurst;

        DateTime NextFeedTime(DateTime now)
        {
            if (feedBurst > 0) { feedBurst--; return now.AddMilliseconds(rnd.Next(120, 900)); }
            double r = rnd.NextDouble(), l = rnd.NextDouble();
            double gap = r < 0.5 ? 1.5 + rnd.NextDouble() * 3.5 : r < 0.85 ? 5 + rnd.NextDouble() * 8 : 12 + rnd.NextDouble() * 15;
            feedBurst = l < 0.4 ? 0 : l < 0.8 ? rnd.Next(1, 4) : rnd.Next(4, 9);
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

        public void AddFeed(string s) { Feed.Add(s); while (Feed.Count > 40) Feed.RemoveAt(0); }

        public void AddStream(string line, bool count)
        {
            Stream.Add(line);
            while (Stream.Count > 60) Stream.RemoveAt(0);
            if (count) msgAcc += 1;
        }
        public void AddStream(string line) { AddStream(line, true); }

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
            switch (rnd.Next(18))
            {
                case 0: return "[OCPP] <- BootNotification " + Cp();
                case 1: case 2: case 3: return "[OCPP] <- Heartbeat " + Cp();
                case 4: return "[OCPP] -> Authorize.conf accepted idTag RFID-" + rnd.Next(0x100000, 0xFFFFFF).ToString("X6");
                case 5: return "[OCPP] <- StatusNotification " + Cp() + " Available";
                case 6: return "[OCPP] <- StatusNotification " + Cp() + " Preparing";
                case 7: return "[OK] METER DATA: " + rnd.Next(1000, 9000) + " READINGS COLLECTED";
                case 8: return "[OK] SMART CHARGING SCHEDULES UPDATED: " + rnd.Next(100, 900);
                case 9: return "[GRID] FREQUENCY " + Frequency.ToString("0.000", CultureInfo.InvariantCulture) + " HZ, WITHIN BAND";
                case 10: return "[GRID] SYSTEM LOAD " + (int)LoadMw + " MW, GENERATION " + (int)GenMw + " MW";
                case 11: return "[GRID] SPOT PRICE " + (int)Price + " EUR/MWH, CO2 " + (int)Co2 + " G/KWH";
                case 12: return "[GRID] EV CHARGING LOAD " + (ChargeKw / 1000.0).ToString("0.00", CultureInfo.InvariantCulture) + " MW";
                case 13: return "[SMART] PRICE SIGNAL SENT TO " + rnd.Next(20, Math.Max(21, Math.Max(Sites.Length, 21))) + " SITES";
                case 14: return "[RAIL] TRACTION POWER " + (int)RailMw + " MW, " + TrainsRunning + " TRAINS RUNNING";
                case 15: return "[CPMS] FIRMWARE 2." + rnd.Next(1, 9) + "." + rnd.Next(0, 9) + " INSTALLED ON " + Cp();
                case 16: return "[GRID] IMPORT " + (int)Math.Max(0, Mix[6]) + " MW, EXPORT " + (int)Export + " MW";
                default: return "[OCPP] <- Heartbeat " + Cp();
            }
        }
    }
}
