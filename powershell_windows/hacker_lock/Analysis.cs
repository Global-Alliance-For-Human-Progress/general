// One pane that is not a terminal: a machine watching a city, picking people out one by one, putting a number on each, and
// sorting them (irrelevant, relevant, threat), like the Machine in Person of Interest. The city is real (OpenStreetMap: every street,
// building, park and river of London, Paris, Berlin, Tokyo, Hong Kong or Sydney, one of them each run); the people, cars, names and
// numbers on it are made up. The camera is a small director: it sweeps across the city in one of eight directions, now and then pulls back to an overview, then
// picks somebody, zooms in on them, follows them while they are analysed, and zooms out again.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;

namespace HackerLock
{
    interface IPainter
    {
        void Size(int w, int h);
        void Step(double dt);
        void Draw(Graphics g, int w, int h);
    }

    class Analysis : IPainter
    {
        class Person
        {
            public float X, Y, Hx = 1, Hy, Sp;       // position and heading
            public int E, Dir;                         // the street (edge) and which way along it
            public float S, Side;                      // distance travelled along the street, which side of it
            public bool Car;
            public int Cls = -1;                       // -1 not looked at yet, 0 irrelevant, 1 relevant, 2 threat
            public string Id, Name, Flag, Grid;
            public int Age;
            public float[] Score = new float[5];
            public double ClsT;
            public bool Neut;                          // a threat that has been dealt with
            public int Seed;                           // decides which way they turn at crossings
            public float Pull;                         // how far a car has pulled over to the kerb to let an emergency vehicle by (0 to 1)
            public bool Held;                          // stopped for something in the way (a queue forms behind it)
            public float Fv = 1f;                      // how fast a car is moving off at the moment (0 to 1), so a queue pulls away gradually once the way is clear
        }

        class Ed { public int A, B; public float L, Ux, Uy; public byte Cls; public sbyte OneWay; }      // OneWay: 0 both ways, 1 cars only A to B, -1 cars only B to A (a roundabout)

        static readonly string[] First = { "MARCUS", "ELENA", "DOMINIC", "SOFIA", "KENJI", "AMARA", "LUCAS", "NADIA", "VIKTOR", "IRENE", "TOMAS", "LEILA", "RAFAEL", "MEI", "JONAS", "AIDA", "PETER", "YUKI", "OMAR", "HANNA", "CARLOS", "PRIYA", "DANIEL", "ANNA", "KOFI", "SARAH", "LUKAS", "ZOE", "HASSAN", "INGRID", "ARJUN", "CLAIRE", "MATEO", "FATIMA", "NOAH", "ELISE" };
        static readonly string[] Last = { "VARGA", "OKAFOR", "MORENO", "HALLORAN", "TANAKA", "BRANDT", "SOUZA", "KOVAC", "ADEYEMI", "LINDQVIST", "REYES", "ARDEN", "FISCHER", "NOVAK", "CHEN", "ROSSI", "DUBOIS", "KHAN", "MULLER", "PATEL", "GARCIA", "SMITH", "NASSER", "ANDERSSON", "KIM", "WEBER", "COSTA", "MEYER", "BIANCHI", "OTIENO", "SHARMA", "LOPEZ" };
        static readonly string[] Flags = { "LINKED TO 2 OPEN CASES", "KNOWN TO POLICE", "MATCHES SUSPECT DESCRIPTION", "ASSOCIATE OF KNOWN OFFENDER", "REPORTED ARMED", "OUTSTANDING WARRANT", "BREACH OF BAIL CONDITIONS" };
        static readonly string[] ClsName = { "NO RECORD", "OF INTEREST", "WANTED", "UNIDENTIFIED" };
        static readonly string[] Rows = { "FACE MATCH", "GAIT", "PHONE", "ASSOCIATES", "PRIOR RECORD" };
        static readonly string[] Compass = { "E", "SE", "S", "SW", "W", "NW", "N", "NE" };

        const float Scale = RealCity.Scale;
        const float Sect = 600f;                       // size of a sector in world units

        readonly Random rnd = new Random(Guid.NewGuid().GetHashCode());
        readonly List<Person> people = new List<Person>();
        readonly List<string> log = new List<string>();
        readonly List<int> logCls = new List<int>();
        static RealCity city;
        float WW = 1f, WH = 1f;
        float[] NX, NY; Ed[] edges; int[][] At; int[] goodNodes;
        readonly Dictionary<int, List<int>> nodeGrid = new Dictionary<int, List<int>>();
        const float NCell = 120f;
        readonly List<int> qa = new List<int>(), qb = new List<int>();
        int mapW, mapH;
        double t, nextAuto = 0.5, scanT0 = -100;
        Person sel; int selCls; double scanDur = 3.2, holdDur = 2.4;
        long classified = 18442113L;
        int relevant = 1203, threats = 41;
        Font small, mid, big;
        int fh = -1;

        // the camera and its director
        enum Mode { Search, Settle, Acquire, Analyse }

        // how the machine goes about it: a plain scan, a hunt for one named target, and the things that go wrong (lost, unresolved, not found)
        static readonly string[] FailMsgs = { "FACE NOT RESOLVED", "SUBJECT LOST", "LOW CONFIDENCE", "OCCLUDED", "NO RECORD FOUND", "FEED DEGRADED" };
        static readonly string[] Jobs = { "NURSE", "COURIER", "ACCOUNTANT", "CHEF", "DRIVER", "STUDENT", "LAWYER", "ENGINEER", "UNEMPLOYED", "SECURITY GUARD", "TEACHER", "BANKER", "PILOT", "DEALER" };
        const float MapShare = 0.66f;        // the share of the pane that is the street map, the rest is the side panel
        static readonly Color Orange = Color.FromArgb(255, 255, 140, 50);

        // law enforcement assets sent to a threat: ground units follow the real streets to them, air units fly straight in
        class Unit : Person { public int Kind; public List<int> Path = new List<int>(); public int Idx; public bool Direct, OnScene, Leaving, OffRoad, Away; public int Replans; public float StopR, V, Best = 1e9f; public double LeaveT; }
        class Incident { public Person T; public List<Unit> U = new List<Unit>(); public double T0, StateT, Hold, DriveT; public int State; public float TSp; public bool Driver; }      // State: 0 en route, 1 on scene (containing), 2 neutralized
        static readonly string[] UnitKind = { "PATROL", "TACTICAL", "DRONE", "AIR" };
        static readonly float[] UnitSpeed = { 11f, 10f, 13f, 24f };                    // metres per second (a patrol car in a city: about 40 km/h)
        readonly List<Incident> incidents = new List<Incident>();
        int neutralized = 36;

        class Cand { public Person P; public double T0, Dur; public int Pct, Seed; }
        readonly List<Cand> cands = new List<Cand>();
        readonly List<PointF> trail = new List<PointF>();
        double nextCand, trailT;
        int style, attempt;
        double failAt = -1, failT, retryAfter, huntT0, bannerUntil, acqT0;
        int progSeed;
        bool failed, lost, hunting, huntFound, huntLock;
        string failMsg = "", huntId = "", huntSector = "", huntBanner = "";
        int huntPct;
        float lastX, lastY;
        readonly string[] callouts = new string[3];
        readonly float[] jit = new float[48];
        Mode mode = Mode.Search;
        float camX, camY, camZ = 1f;
        bool moving; double mT0, mDur; float mx0, my0, mz0, mx1, my1, mz1;
        double settleUntil; int sweeps; bool lastOverview;
        string camNote = "SWEEP";

        public Analysis() { }

        public void Size(int w, int h)
        {
            Fonts(h);
            Build((int)(w * MapShare), h - (small.Height + 10));
        }

        string NewId() { return rnd.Next(1000, 9999) + " " + rnd.Next(1000, 9999) + " " + rnd.Next(1000, 9999); }

        void Fonts(int h)
        {
            if (fh == h) return;
            fh = h;
            int s = Math.Max(12, h / 46);
            small = new Font("Consolas", s, FontStyle.Regular, GraphicsUnit.Pixel);
            mid = new Font("Consolas", s * 3 / 2, FontStyle.Regular, GraphicsUnit.Pixel);
            big = new Font("Consolas", s * 5 / 2, FontStyle.Bold, GraphicsUnit.Pixel);
        }

        // ------------------------------------------------------------------ the city: a real one, from OpenStreetMap

        // A progress that never climbs evenly: it holds, jumps, creeps, now and then slips back, and settles somewhere
        // near the end value. The same seed gives the same course, so it does not shake from frame to frame.
        static double Ragged(double x, int seed, double lo, double hi)
        {
            x = Math.Max(0.0, Math.Min(1.0, x));
            Random r = new Random(seed);
            int n = 6 + r.Next(8);
            double[] ts = new double[n];
            for (int i = 0; i < n; i++) ts[i] = 0.03 + r.NextDouble() * 0.85;
            Array.Sort(ts);
            double v = r.NextDouble() * 0.05, shown = v;
            for (int i = 0; i <= n; i++)
            {
                double at, nv, len;
                if (i < n)
                {
                    at = ts[i]; double roll = r.NextDouble();
                    nv = roll < 0.15 ? v : roll < 0.3 ? v - (0.03 + r.NextDouble() * 0.1) : v + 0.02 + r.NextDouble() * r.NextDouble() * 0.4;
                    nv = Math.Max(0.01, Math.Min(0.95, nv));
                    len = r.NextDouble() < 0.5 ? 0.004 + r.NextDouble() * 0.012 : 0.04 + r.NextDouble() * 0.15;
                }
                else { at = 0.88; nv = lo + r.NextDouble() * (hi - lo); len = 0.12; }
                if (x < at) break;
                double k = Math.Min(1.0, (x - at) / len); k = k * k * (3.0 - 2.0 * k);
                shown = v + (nv - v) * k; v = nv;
            }
            return shown;
        }

        static float Dist(float ax, float ay, float bx, float by) { float dx = ax - bx, dy = ay - by; return (float)Math.Sqrt(dx * dx + dy * dy); }

        static readonly float[] RoadM = { 14f, 10f, 8f, 7f, 5.5f, 3.5f, 1.6f };           // width in metres of each class of street
        static float Half(int cls) { return RoadM[Math.Max(0, Math.Min(6, cls))] * Scale / 2f; }

        void LoadCity()
        {
            if (city == null)
            {
                List<string> packs = RealCity.Packs();
                if (packs.Count == 0) return;
                // a different city each run; if one cannot be read, try the next
                int start = rnd.Next(packs.Count);
                for (int k = 0; k < packs.Count && city == null; k++)
                {
                    try { city = RealCity.Load(packs[(start + k) % packs.Count]); }
                    catch (Exception ex) { Program.Log(ex); city = null; }
                }
                if (city == null) return;
            }
            WW = city.W; WH = city.H;
            if (edges != null) return;
            // the street network: a node where polylines meet, an edge for each piece between two points
            Dictionary<long, int> index = new Dictionary<long, int>();
            List<float> nx = new List<float>(), ny = new List<float>();
            List<Ed> list = new List<Ed>();
            foreach (Poly p in city.Roads)
            {
                if (p.Kind > 6) continue;
                int prev = -1, firstEdge = list.Count;
                for (int i = 0; i < p.P.Length; i++)
                {
                    long key = ((long)Math.Round(p.P[i].X) << 32) ^ (uint)(int)Math.Round(p.P[i].Y);
                    int id;
                    if (!index.TryGetValue(key, out id)) { id = nx.Count; nx.Add(p.P[i].X); ny.Add(p.P[i].Y); index[key] = id; }
                    if (prev >= 0 && id != prev)
                    {
                        float dx = nx[id] - nx[prev], dy = ny[id] - ny[prev], len = (float)Math.Sqrt(dx * dx + dy * dy);
                        if (len > 0.4f) list.Add(new Ed { A = prev, B = id, L = len, Ux = dx / len, Uy = dy / len, Cls = (byte)p.Kind });
                    }
                    prev = id;
                }
                // a small closed loop of street that is round is a roundabout: cars go round it one way only, the way traffic goes (anticlockwise, they keep to the right)
                if (p.Kind <= 5 && p.P.Length >= 5 && list.Count > firstEdge && IsRoundabout(p))
                {
                    double sa = 0.0;
                    for (int i = 0; i + 1 < p.P.Length; i++) sa += (double)p.P[i].X * p.P[i + 1].Y - (double)p.P[i + 1].X * p.P[i].Y;
                    sbyte ow = (sbyte)(sa < 0.0 ? 1 : -1);
                    for (int i = firstEdge; i < list.Count; i++) list[i].OneWay = ow;
                }
            }
            NX = nx.ToArray(); NY = ny.ToArray(); edges = list.ToArray();
            List<int>[] at = new List<int>[NX.Length];
            for (int i = 0; i < edges.Length; i++)
            {
                if (at[edges[i].A] == null) at[edges[i].A] = new List<int>(); at[edges[i].A].Add(i);
                if (at[edges[i].B] == null) at[edges[i].B] = new List<int>(); at[edges[i].B].Add(i);
            }
            At = new int[NX.Length][];
            for (int i = 0; i < At.Length; i++) At[i] = at[i] == null ? new int[0] : at[i].ToArray();
            // the biggest connected part of the streets is where people and cars go
            int[] comp = new int[NX.Length]; for (int i = 0; i < comp.Length; i++) comp[i] = -1;
            int best = -1, bestSize = 0, cid = 0; Stack<int> st = new Stack<int>();
            for (int s = 0; s < comp.Length; s++)
            {
                if (comp[s] >= 0 || At[s].Length == 0) continue;
                int size = 0; comp[s] = cid; st.Push(s);
                while (st.Count > 0)
                {
                    int u = st.Pop(); size++;
                    foreach (int ei in At[u]) { int v = edges[ei].A == u ? edges[ei].B : edges[ei].A; if (comp[v] < 0) { comp[v] = cid; st.Push(v); } }
                }
                if (size > bestSize) { bestSize = size; best = cid; }
                cid++;
            }
            List<int> good = new List<int>();
            for (int i = 0; i < comp.Length; i++)
            {
                if (comp[i] != best) continue;
                good.Add(i);
                int key = (int)(NX[i] / NCell) * 4096 + (int)(NY[i] / NCell);
                List<int> l; if (!nodeGrid.TryGetValue(key, out l)) { l = new List<int>(); nodeGrid[key] = l; }
                l.Add(i);
            }
            goodNodes = good.ToArray();
            // how built up a place is: the streets in the squares round it; the camera only goes where it is at least this much
            List<float> ds = new List<float>();
            for (int i = 0; i < 500 && goodNodes.Length > 0; i++) { int n = goodNodes[rnd.Next(goodNodes.Length)]; ds.Add(Density(NX[n], NY[n])); }
            ds.Sort();
            densThresh = ds.Count > 0 ? ds[(int)(ds.Count * 0.35)] * 0.6f : 0f;
        }

        static bool IsRoundabout(Poly p)
        {
            PointF a = p.P[0], b = p.P[p.P.Length - 1];
            if (Math.Abs(a.X - b.X) > 0.6f || Math.Abs(a.Y - b.Y) > 0.6f || p.Len < 35f || p.Len > 450f) return false;
            double area = 0.0;
            for (int i = 0; i + 1 < p.P.Length; i++) area += (double)p.P[i].X * p.P[i + 1].Y - (double)p.P[i + 1].X * p.P[i].Y;
            return Math.Abs(area) / 2.0 / ((double)p.Len * p.Len) > 0.06;         // a circle is 0.08
        }

        // cars may only go the way round a roundabout; everything else goes both ways
        bool CanGo(bool car, int e, int dir) { return !car || edges[e].OneWay == 0 || edges[e].OneWay == dir; }
        int FixDir(bool car, int e, int dir) { return car && edges[e].OneWay != 0 ? edges[e].OneWay : dir; }

        float densThresh;

        float Density(float x, float y)
        {
            int cx = (int)(x / NCell), cy = (int)(y / NCell), n = 0;
            for (int i = cx - 2; i <= cx + 2; i++)
                for (int j = cy - 2; j <= cy + 2; j++)
                { List<int> l; if (nodeGrid.TryGetValue(i * 4096 + j, out l)) n += l.Count; }
            return n;
        }

        void Build(int mw, int mh)
        {
            mapW = mw; mapH = mh;
            LoadCity();
            if (edges == null || goodNodes == null || goodNodes.Length == 0) return;
            float bx, by; SpotOnMap(out bx, out by);
            camX = bx; camY = by; camZ = 1f; Clamp(ref camX, ref camY, camZ);
            moving = false; mode = Mode.Search; sweeps = 1; sel = null; lastOverview = false;
            hunting = false; failed = false; lost = false; huntLock = false; cands.Clear();
            StartSweep();
            people.Clear();
            for (int i = 0; i < 5200; i++) people.Add(NewPerson(false, false));
            for (int i = 0; i < 1600; i++) people.Add(NewPerson(true, false));
        }

        // ------------------------------------------------------------------ dispatch: assets sent to threats until they are neutralized

        Incident IncidentOf(Person p) { foreach (Incident i in incidents) if (i.T == p) return i; return null; }

        static long RKey(float f, int n) { return ((long)(f * 8f) << 22) | (uint)n; }

        // how fast a car can go on each class of street (the widest are the fastest): 1 is the unit's top speed
        static readonly float[] SpeedF = { 1.15f, 1.1f, 1f, 0.9f, 0.75f, 0.6f, 0.2f };
        static float SpeedOn(int cls) { return SpeedF[Math.Max(0, Math.Min(6, cls))]; }

        // the quickest (not the shortest) way along the streets cars may use between two crossings (A*, cost is the time at each street's speed), or null
        List<int> Route(int from, int to)
        {
            if (from == to) return new List<int>();
            if (NX.Length >= (1 << 22)) return null;
            Dictionary<int, float> g = new Dictionary<int, float>(); Dictionary<int, int> pe = new Dictionary<int, int>();
            SortedSet<long> open = new SortedSet<long>(); HashSet<int> done = new HashSet<int>();
            g[from] = 0f; open.Add(RKey(Dist(NX[from], NY[from], NX[to], NY[to]), from));
            int it = 0;
            while (open.Count > 0 && it++ < 150000)
            {
                long k = open.Min; open.Remove(k); int n = (int)(k & 0x3FFFFF);
                if (n == to)
                {
                    List<int> r = new List<int>(); int m = to;
                    while (m != from) { int e = pe[m]; r.Add(e); m = edges[e].A == m ? edges[e].B : edges[e].A; }
                    r.Reverse(); return r;
                }
                if (!done.Add(n)) continue;
                foreach (int e in At[n])
                {
                    Ed ed = edges[e]; int m = ed.A == n ? ed.B : ed.A;
                    if (done.Contains(m) || !Allowed(true, e) || !CanGo(true, e, ed.A == n ? 1 : -1)) continue;                  // never a footpath or anything else a car may not use, nor the wrong way round a roundabout
                    float ng = g[n] + ed.L / SpeedOn(ed.Cls), og;
                    if (g.TryGetValue(m, out og) && og <= ng) continue;
                    g[m] = ng; pe[m] = e; open.Add(RKey(ng + Dist(NX[m], NY[m], NX[to], NY[to]) / SpeedF[0], m));
                }
            }
            return null;
        }

        // a place on a street at some distance from a point
        bool SpotNear(float cx, float cy, float rmin, float rmax, bool car, out int edge, out int dir)
        {
            edge = 0; dir = 1;
            for (int tries = 0; tries < 60; tries++)
            {
                double ang = rnd.NextDouble() * Math.PI * 2.0;
                float rad = rmin + (float)rnd.NextDouble() * (rmax - rmin);
                float x = cx + (float)Math.Cos(ang) * rad, y = cy + (float)Math.Sin(ang) * rad;
                if (x < 0 || y < 0 || x >= WW || y >= WH) continue;
                List<int> l;
                if (!nodeGrid.TryGetValue((int)(x / NCell) * 4096 + (int)(y / NCell), out l)) continue;
                int n = l[rnd.Next(l.Count)];
                int[] opts = At[n];
                for (int k = 0; k < 4; k++)
                {
                    int e = opts[rnd.Next(opts.Length)];
                    if (!Allowed(car, e)) continue;
                    edge = e; dir = FixDir(car, e, edges[e].A == n ? 1 : -1); return true;
                }
            }
            return false;
        }

        Unit NewUnit(int kind, Person target)
        {
            Unit u = new Unit();
            u.Kind = kind; u.Car = kind < 2; u.Name = UnitKind[kind] + " " + rnd.Next(1, 40); u.Sp = UnitSpeed[kind] * Scale;
            u.V = u.Sp * 0.6f;
            u.StopR = kind < 2 ? 20f + (float)rnd.NextDouble() * 16f : 8f + (float)rnd.NextDouble() * 14f;
            int e, d;
            bool placed = false;
            // a car starts on a street and only ever drives streets cars may use, by the quickest way; if there is no way, it is not sent (a drone is instead)
            for (int tries = 0; kind < 2 && !placed && tries < 14; tries++)
            {
                if (!SpotNear(target.X, target.Y, 600f, 900f, true, out e, out d)) continue;
                int te = DriveEdgeNear(target.X, target.Y); if (te < 0) break;
                int n0 = d > 0 ? edges[e].B : edges[e].A, ta = edges[te].A, tb = edges[te].B;
                int tn = Dist(NX[n0], NY[n0], NX[ta], NY[ta]) <= Dist(NX[n0], NY[n0], NX[tb], NY[tb]) ? ta : tb;
                List<int> r = Route(n0, tn);
                if (r == null) continue;
                u.E = e; u.Dir = d; u.S = (float)rnd.NextDouble() * edges[e].L * 0.5f; Place(u); u.Path = r; placed = true;
            }
            if (kind < 2 && !placed) return null;
            if (!placed)
            {
                double ang = rnd.NextDouble() * Math.PI * 2.0; float rad = 800f + (float)rnd.NextDouble() * 300f;
                u.X = Math.Max(0f, Math.Min(WW, target.X + (float)Math.Cos(ang) * rad)); u.Y = Math.Max(0f, Math.Min(WH, target.Y + (float)Math.Sin(ang) * rad));
                u.Direct = true; u.OffRoad = true;
            }
            return u;
        }

        void StartIncident(Person p)
        {
            if (incidents.Count >= 2 || IncidentOf(p) != null || edges == null) return;
            Incident inc = new Incident(); inc.T = p; inc.T0 = t; inc.StateT = t; inc.Hold = 2.5 + rnd.NextDouble() * 2.5;
            int np = 1 + rnd.Next(2);
            for (int i = 0; i < np; i++) AddUnit(inc, 0, p);
            if (rnd.NextDouble() < 0.25) AddUnit(inc, 1, p);
            if (rnd.NextDouble() < 0.5) AddUnit(inc, 2, p);
            if (rnd.NextDouble() < 0.12) AddUnit(inc, 3, p);
            incidents.Add(inc);
            AddLog(p.Id + "  DISPATCHED", 4);
        }

        // the street a car may use that is nearest to a point (the subject walks on pavements and footpaths, which cars cannot drive), or -1
        int DriveEdgeNear(float x, float y)
        {
            int cx = (int)(x / NCell), cy = (int)(y / NCell), best = -1; float bd = 1e9f;
            for (int i = cx - 3; i <= cx + 3; i++)
                for (int j = cy - 3; j <= cy + 3; j++)
                {
                    List<int> l; if (!nodeGrid.TryGetValue(i * 4096 + j, out l)) continue;
                    foreach (int n in l)
                        foreach (int e in At[n])
                        {
                            if (!Allowed(true, e)) continue;
                            Ed ed = edges[e]; float ax = NX[ed.A], ay = NY[ed.A], bx = NX[ed.B], by = NY[ed.B], vx = bx - ax, vy = by - ay;
                            float u = Math.Max(0f, Math.Min(1f, ((x - ax) * vx + (y - ay) * vy) / Math.Max(0.001f, vx * vx + vy * vy)));
                            float d = Dist(x, y, ax + vx * u, ay + vy * u);
                            if (d < bd) { bd = d; best = e; }
                        }
                }
            return best;
        }

        void AddUnit(Incident inc, int kind, Person p)
        {
            Unit u = NewUnit(kind, p);
            if (u == null && kind < 2) u = NewUnit(2, p);          // no street route for a car: a drone goes instead
            if (u != null) inc.U.Add(u);
        }

        // at the end of its route a car drives on along the streets to the subject (who has walked on since); false when there is nowhere more to drive
        bool Replan(Unit u, Person tg, int at)
        {
            if (u.Replans++ >= 6) return false;
            int te = DriveEdgeNear(tg.X, tg.Y); if (te < 0) return false;
            int a = edges[te].A, b = edges[te].B, dest = at == a ? b : at == b ? a : (Dist(NX[at], NY[at], NX[a], NY[a]) < Dist(NX[at], NY[at], NX[b], NY[b]) ? a : b);
            List<int> r = Route(at, dest);
            if (r == null || r.Count == 0) return false;
            u.Path = r; u.Idx = 0; return true;
        }

        int Eta(Unit u, Person tg) { return (int)Math.Ceiling(Dist(u.X, u.Y, tg.X, tg.Y) * (u.Kind < 2 ? 1.3f : 1f) / u.Sp); }

        // a unit comes up behind a car in its own lane: it swings out into the other lane to pass it (the car pulls over to the kerb), and back in after
        bool CarAheadInLane(Unit u)
        {
            float half = Half(edges[u.E].Cls), band = half * 0.5f + 0.8f, shift = half * 0.42f * u.Pull;
            foreach (Person p in people)
            {
                if (!p.Car) continue;
                float dx = p.X - u.X, dy = p.Y - u.Y, d2 = dx * dx + dy * dy;
                if (d2 > 2500f || d2 < 0.25f) continue;
                float d = (float)Math.Sqrt(d2);
                if ((dx * u.Hx + dy * u.Hy) / d < 0.6f || p.Hx * u.Hx + p.Hy * u.Hy < 0.3f) continue;
                if (Math.Abs(-dx * u.Hy + dy * u.Hx + shift) <= band) return true;
            }
            return false;
        }

        void StepUnit(Unit u, Person tg, double dt)
        {
            if (u.Kind < 2 && !u.Direct && !u.Leaving)
            {
                float want = !u.OnScene && CarAheadInLane(u) ? -1.67f : 0f;
                u.Pull += (want - u.Pull) * (1f - (float)Math.Exp(-dt * 3.0));
            }
            if (u.OnScene) return;
            float d0 = Dist(u.X, u.Y, tg.X, tg.Y);
            float vt = d0 < 140f ? u.Sp * Math.Max(0.3f, d0 / 140f) : u.Sp;            // slows down for the last stretch
            if (!u.Direct) vt = Math.Min(vt, u.Sp * SpeedOn(edges[u.E].Cls));            // and keeps to the speed of the street it is on
            u.V += (vt - u.V) * (1f - (float)Math.Exp(-dt * 0.9));
            float m = u.V * (float)dt;
            if (!u.Direct)
            {
                u.S += m;
                int guard = 0;
                while (guard++ < 8 && u.S >= edges[u.E].L)
                {
                    Ed ed = edges[u.E];
                    int at = u.Dir > 0 ? ed.B : ed.A;
                    float left = u.S - ed.L;
                    if (u.Idx >= u.Path.Count && !Replan(u, tg, at)) { u.S = ed.L; u.OnScene = true; break; }       // the end of the street network: it stops on the street
                    float ohx = u.Dir > 0 ? ed.Ux : -ed.Ux, ohy = u.Dir > 0 ? ed.Uy : -ed.Uy;
                    int ne = u.Path[u.Idx++];
                    u.Dir = edges[ne].A == at ? 1 : -1; u.E = ne; u.S = left;
                    float nhx = u.Dir > 0 ? edges[ne].Ux : -edges[ne].Ux, nhy = u.Dir > 0 ? edges[ne].Uy : -edges[ne].Uy;
                    float dot = ohx * nhx + ohy * nhy;
                    if (dot < 0.7f) u.V = Math.Min(u.V, u.Sp * (0.3f + 0.4f * Math.Max(0f, dot)));       // slows for a sharp corner
                }
                Place(u);
                float dd = Dist(u.X, u.Y, tg.X, tg.Y);
                if (dd < u.StopR) u.OnScene = true;
                else if (dd < u.Best) u.Best = dd;
                else if (u.Best < 110f && dd > u.Best + 8f) u.OnScene = true;           // past the nearest point of the street to the subject: it stops there, on the street
                return;
            }
            float dx = tg.X - u.X, dy = tg.Y - u.Y, d = (float)Math.Sqrt(dx * dx + dy * dy);
            if (d > 0.001f) { u.Hx = dx / d; u.Hy = dy / d; }
            if (d <= u.StopR) { u.OnScene = true; return; }
            if (d - u.StopR <= m) { u.X += u.Hx * (d - u.StopR); u.Y += u.Hy * (d - u.StopR); u.OnScene = true; return; }
            u.X += u.Hx * m; u.Y += u.Hy * m;
        }

        // after the neutralizing: the cars go back to the street and into ordinary traffic, the air units fly off
        bool LeaveStep(Unit u, Incident inc, double dt)
        {
            if (t < u.LeaveT) return false;
            bool ground = u.Kind < 2 && !u.OffRoad;
            float vt = ground ? 8f * Scale : u.Sp * 0.8f;
            u.V += (vt - u.V) * (1f - (float)Math.Exp(-dt * 0.8));
            float m = u.V * (float)dt;
            if (ground)
            {
                if (u.Direct)
                {
                    float ox = u.X, oy = u.Y, hx = u.Hx, hy = u.Hy;
                    Place(u); float px = u.X, py = u.Y; u.X = ox; u.Y = oy; u.Hx = hx; u.Hy = hy;       // the point on the street under them
                    float dx = px - u.X, dy = py - u.Y, d = (float)Math.Sqrt(dx * dx + dy * dy);
                    if (d <= m + 0.5f) { u.X = px; u.Y = py; u.Direct = false; }
                    else { u.Hx = dx / d; u.Hy = dy / d; u.X += u.Hx * m; u.Y += u.Hy * m; }
                }
                else Walk(u, m);
                if (t - u.LeaveT > 10.0 && !u.Direct) { ToTraffic(u); return true; }
                return false;
            }
            if (!u.Away)
            {
                double ang = Math.Atan2(u.Y - inc.T.Y, u.X - inc.T.X) + (rnd.NextDouble() - 0.5) * 1.2;
                u.Hx = (float)Math.Cos(ang); u.Hy = (float)Math.Sin(ang); u.Away = true;
            }
            u.X += u.Hx * m; u.Y += u.Hy * m;
            return !InView(u.X, u.Y, 250f) || t - u.LeaveT > 40.0;
        }

        // the car carries on as one of the cars on the map (and one that was out of view makes room for it)
        void ToTraffic(Unit u)
        {
            Person p = new Person();
            p.Car = true; p.E = u.E; p.Dir = u.Dir; p.S = u.S; p.Side = 1f; p.Sp = (5.5f + (float)rnd.NextDouble() * 4.5f) * Scale;
            p.X = u.X; p.Y = u.Y; p.Hx = u.Hx; p.Hy = u.Hy;
            p.Id = NewId(); p.Name = First[rnd.Next(First.Length)] + " " + Last[rnd.Next(Last.Length)]; p.Age = rnd.Next(18, 83);
            for (int tries = 0; tries < 40; tries++)
            {
                int i = rnd.Next(people.Count); Person q = people[i];
                if (q.Car && q != sel && IncidentOf(q) == null && !InView(q.X, q.Y, 60f)) { people[i] = p; return; }
            }
            people.Add(p);
        }

        void StepIncidents(double dt)
        {
            for (int i = incidents.Count - 1; i >= 0; i--)
            {
                Incident inc = incidents[i];
                if (inc.State < 2) foreach (Unit u in inc.U) StepUnit(u, inc.T, dt);
                if (inc.State == 0)
                {
                    bool any = false; foreach (Unit u in inc.U) if (u.OnScene) any = true;
                    if (any) { inc.State = 1; inc.StateT = t; inc.TSp = inc.T.Sp; inc.T.Sp = 0f; AddLog(inc.T.Id + "  SCENE SECURED", 1); }
                }
                else if (inc.State == 1)
                {
                    bool all = true; foreach (Unit u in inc.U) if (!u.OnScene) all = false;
                    if ((all && t - inc.StateT > inc.Hold) || t - inc.StateT > 20.0)
                    {
                        inc.State = 2; inc.StateT = t; inc.T.Neut = true; neutralized++;
                        AddLog(inc.T.Id + "  IN CUSTODY", 4);
                    }
                }
                else if (inc.State == 2)
                {
                    if (t - inc.StateT > 3.0)
                    {
                        inc.State = 3; inc.StateT = t;
                        foreach (Unit u in inc.U) { u.OnScene = true; u.Leaving = true; u.V = 0f; u.LeaveT = t + rnd.NextDouble() * 2.0; }
                        if (inc.T.Car)
                        {
                            // the suspect's car is not left in the street: an officer drives it away (one from the helicopter, which sets down and waits for him, if there is one)
                            inc.Driver = true; inc.DriveT = t + 3.0 + rnd.NextDouble() * 2.0;
                            Unit heli = null; foreach (Unit u in inc.U) if (u.Kind == 3) heli = u;
                            if (heli != null) heli.LeaveT = inc.DriveT + 6.0;
                            AddLog(inc.T.Id + (heli != null ? "  OFFICER FROM " + heli.Name + " DRIVES VEHICLE AWAY" : "  OFFICER DRIVES VEHICLE AWAY"), 4);
                        }
                    }
                }
                else
                {
                    if (inc.Driver && t >= inc.DriveT) { inc.Driver = false; inc.T.Sp = inc.TSp > 0f ? inc.TSp * 0.8f : 7f * Scale; }       // the officer pulls away in the suspect's car
                    for (int j = inc.U.Count - 1; j >= 0; j--) if (LeaveStep(inc.U[j], inc, dt)) inc.U.RemoveAt(j);
                    if (inc.U.Count == 0) { if (inc.T.Car) { inc.T.Cls = 0; inc.T.Neut = false; } incidents.RemoveAt(i); }
                }
            }
        }

        // ------------------------------------------------------------------ people on the streets

        // a place on a street near the camera (people and cars only live in the part of the city around it)
        bool Spot(bool car, bool outOfView, out int edge, out int dir)
        {
            edge = 0; dir = 1;
            float inner = 0.5f * Dist(0f, 0f, mapW, mapH) / camZ + 40f;
            for (int tries = 0; tries < 30; tries++)
            {
                double ang = rnd.NextDouble() * Math.PI * 2.0;
                float rad = outOfView ? inner + (float)rnd.NextDouble() * Math.Min(900f, Math.Max(150f, LiveR() + 450f - inner)) : (float)Math.Sqrt(rnd.NextDouble()) * LiveR();
                float x = (spFocus ? spX : camX) + (float)Math.Cos(ang) * rad, y = (spFocus ? spY : camY) + (float)Math.Sin(ang) * rad;
                if (x < 0 || y < 0 || x >= WW || y >= WH) continue;
                List<int> l;
                if (!nodeGrid.TryGetValue((int)(x / NCell) * 4096 + (int)(y / NCell), out l)) continue;
                int n = l[rnd.Next(l.Count)];
                int[] opts = At[n];
                for (int k = 0; k < 4; k++)
                {
                    int e = opts[rnd.Next(opts.Length)];
                    if (!Allowed(car, e)) continue;
                    edge = e; dir = FixDir(car, e, edges[e].A == n ? 1 : -1); return true;
                }
            }
            return false;
        }

        // while the camera is on its way somewhere, the people left behind are put around where it is going (anywhere, in view or not, because that part of the map is not on screen yet)
        bool spFocus; float spX, spY;

        // how far from the camera the city is populated: always the whole view and some way beyond it, however far out it is zoomed
        float LiveR() { return Math.Max(1400f, 0.5f * Dist(0f, 0f, mapW, mapH) / MinZoom() + 100f); }

        // cars keep to streets, people avoid the motorways
        bool Allowed(bool car, int e) { return car ? edges[e].Cls <= 5 : edges[e].Cls >= 1; }

        Person NewPerson(bool car, bool outOfView)
        {
            Person p = new Person();
            p.Car = car; p.Sp = (car ? 5.5f + (float)rnd.NextDouble() * 4.5f : 2.1f + (float)rnd.NextDouble() * 1.4f) * Scale;
            int e, d;
            if (!Spot(car, outOfView, out e, out d) && !Spot(car, false, out e, out d)) { e = 0; d = 1; }
            p.E = e; p.Dir = d; p.S = (float)rnd.NextDouble() * edges[e].L * 0.98f; p.Side = rnd.Next(2) == 0 ? 1f : -1f;
            Place(p);
            p.Id = NewId(); p.Name = First[rnd.Next(First.Length)] + " " + Last[rnd.Next(Last.Length)]; p.Age = rnd.Next(18, 83);
            return p;
        }

        void Place(Person p)
        {
            Ed e = edges[p.E];
            float x, y;
            if (p.Dir > 0) { x = NX[e.A] + e.Ux * p.S; y = NY[e.A] + e.Uy * p.S; p.Hx = e.Ux; p.Hy = e.Uy; }
            else { x = NX[e.B] - e.Ux * p.S; y = NY[e.B] - e.Uy * p.S; p.Hx = -e.Ux; p.Hy = -e.Uy; }
            float half = Half(e.Cls);
            if (p.Car) { float k = half * (0.5f + 0.42f * p.Pull); x += -p.Hy * k; y += p.Hx * k; }                 // keeps to the right
            else { float k = e.Cls >= 6 ? 0.5f * p.Side : (half + 3.4f) * p.Side; x += -e.Uy * k; y += e.Ux * k; }              // on the pavement beside a street (clear of the carriageway), in the middle of a footpath
            p.X = x; p.Y = y;
        }

        // which street they take at a crossing: decided by the person and the crossing alone, so the projected route is the route they really take
        int PickNext(Person p, int at, int cur)
        {
            int[] opt = At[at];
            float tot = 0f;
            foreach (int o in opt) if (o != cur && Allowed(p.Car, o) && CanGo(p.Car, o, edges[o].A == at ? 1 : -1)) tot += p.Car && edges[o].Cls <= 3 ? 3f : 1f;
            if (tot <= 0f) return cur;
            if (p.Seed == 0) p.Seed = (p.Id ?? p.Name ?? "x").GetHashCode() | 1;
            float pick = (float)new Random(p.Seed ^ (at * 7919) ^ (cur * 104729)).NextDouble() * tot;
            int next = cur;
            foreach (int o in opt)
            {
                if (o == cur || !Allowed(p.Car, o) || !CanGo(p.Car, o, edges[o].A == at ? 1 : -1)) continue;
                next = o; pick -= p.Car && edges[o].Cls <= 3 ? 3f : 1f;
                if (pick <= 0f) break;
            }
            return next;
        }

        void Advance(Person p, float dist)
        {
            p.S += dist;
            int guard = 0;
            while (guard++ < 6 && p.S >= edges[p.E].L)
            {
                Ed ed = edges[p.E];
                int at = p.Dir > 0 ? ed.B : ed.A;
                int next = PickNext(p, at, p.E);
                float left = p.S - ed.L;
                p.E = next; p.Dir = edges[next].A == at ? 1 : -1; p.S = left;
            }
        }

        // ------------------------------------------------------------------ giving way: traffic and people make room for the assets, and nothing drives or walks through a unit that has stopped

        readonly List<float> obsX = new List<float>(), obsY = new List<float>(), obsH = new List<float>(), obsV = new List<float>();       // things in the way: stopped units and the cars queued behind them
        readonly List<float> sirX = new List<float>(), sirY = new List<float>(), sirH = new List<float>(), sirV = new List<float>();       // units on their way with their lights on
        readonly List<float> unX = new List<float>(), unY = new List<float>();         // every unit on the ground (people keep clear of them)
        readonly List<float> thX = new List<float>(), thY = new List<float>();         // threats that are being contained (people keep clear of them)
        readonly List<float> zoX = new List<float>(), zoY = new List<float>();         // closed zones around a threat that is being contained: no car drives in, they queue up outside until it is over
        const float ZoneR = 58f;

        void BuildObstacles()
        {
            obsX.Clear(); obsY.Clear(); obsH.Clear(); obsV.Clear(); sirX.Clear(); sirY.Clear(); sirH.Clear(); sirV.Clear(); unX.Clear(); unY.Clear(); thX.Clear(); thY.Clear(); zoX.Clear(); zoY.Clear();
            foreach (Incident inc in incidents)
            {
                if (inc.State >= 1 && inc.State < 3) { thX.Add(inc.T.X); thY.Add(inc.T.Y); zoX.Add(inc.T.X); zoY.Add(inc.T.Y); }
                foreach (Unit u in inc.U)
                {
                    if (u.Kind >= 2) continue;
                    unX.Add(u.X); unY.Add(u.Y);
                    if (!u.OnScene && !u.Leaving) { sirX.Add(u.X); sirY.Add(u.Y); sirH.Add(u.Hx); sirV.Add(u.Hy); }
                    obsX.Add(u.X); obsY.Add(u.Y); obsH.Add(u.Hx); obsV.Add(u.Hy);
                }
            }
            if (obsX.Count > 0 || zoX.Count > 0) foreach (Person p in people) if (p.Car && p.Held) { obsX.Add(p.X); obsY.Add(p.Y); obsH.Add(p.Hx); obsV.Add(p.Hy); }
        }

        // how fast they may go this moment (0 to 1 of their pace); cars also pull over to the kerb for a unit coming up behind them
        float Yield(Person p, double dt)
        {
            float f = 1f, pull = 0f;
            if (p.Car)
            {
                f = Math.Min(1f, SpeedOn(edges[p.E].Cls) * 1.15f) * (edges[p.E].OneWay != 0 ? 0.6f : 1f);        // keeps to the speed of the street, and goes slowly round a roundabout
                if (obsX.Count > 0 || sirX.Count > 0 || zoX.Count > 0)
                {
                    float half = Half(edges[p.E].Cls), band = half * 0.6f + 1.5f;
                    for (int i = 0; i < zoX.Count; i++)
                    {
                        // the street is closed around a threat that is being contained: a car heading into the zone stops outside it (and the cars behind it queue up), one leaving it carries on
                        float dx = zoX[i] - p.X, dy = zoY[i] - p.Y, d2 = dx * dx + dy * dy;
                        if (d2 > (ZoneR + 40f) * (ZoneR + 40f) || d2 < 0.25f) continue;
                        float d = (float)Math.Sqrt(d2);
                        if ((dx * p.Hx + dy * p.Hy) / d < 0.15f) continue;
                        f = Math.Min(f, Math.Max(0f, Math.Min(1f, (d - ZoneR) / 40f)));
                    }
                    for (int i = 0; i < obsX.Count; i++)
                    {
                        float dx = obsX[i] - p.X, dy = obsY[i] - p.Y, d2 = dx * dx + dy * dy;
                        if (d2 > 2500f || d2 < 0.25f) continue;
                        float d = (float)Math.Sqrt(d2);
                        if ((dx * p.Hx + dy * p.Hy) / d < 0.6f || Math.Abs(-dx * p.Hy + dy * p.Hx) > band || obsH[i] * p.Hx + obsV[i] * p.Hy < 0.3f) continue;      // only what is ahead of it in its own lane and facing the same way (not the oncoming traffic)
                        f = Math.Min(f, Math.Max(0f, Math.Min(1f, (d - 11f) / 30f)));
                    }
                    for (int i = 0; i < sirX.Count; i++)
                    {
                        float dx = sirX[i] - p.X, dy = sirY[i] - p.Y, d2 = dx * dx + dy * dy;
                        if (d2 > 6400f || d2 < 0.25f) continue;
                        float d = (float)Math.Sqrt(d2);
                        if (sirH[i] * p.Hx + sirV[i] * p.Hy >= 0.3f)
                        {
                            // going the same way and coming up behind it, in its lane: it pulls over to the kerb and slows to let it by
                            float ac = dx * p.Hx + dy * p.Hy;                                    // how far ahead of the car the unit is (negative: behind it)
                            if (ac > 8f || ac < -80f || Math.Abs(-dx * p.Hy + dy * p.Hx) > band) continue;
                            pull = 1f; f = Math.Min(f, 0.8f * Math.Max(0f, Math.Min(1f, (-ac - 18f) / 60f)));       // it stays at the kerb until the unit is clearly past
                        }
                        else
                        {
                            // oncoming or crossing, and the unit is heading at it (it may swing into this lane to pass): it stops at the kerb until the unit is through
                            float al = -(dx * sirH[i] + dy * sirV[i]) / d;                       // positive: the car is in front of the unit
                            if (al < 0.5f || Math.Abs(-dx * sirV[i] + dy * sirH[i]) > half * 1.2f + 3f || d > 60f) continue;
                            pull = 1f; f = Math.Min(f, Math.Max(0f, Math.Min(1f, (d - 18f) / 40f)));
                        }
                    }
                }
                p.Held = f < 0.05f;
                float ramp = p.Fv + (float)dt * 0.3f;                                        // a stopped queue pulls away gradually, front car first, not all at once
                if (f > ramp) f = ramp;
                p.Fv = f;
            }
            else if (unX.Count > 0)
            {
                for (int i = 0; i < unX.Count; i++)
                {
                    float dx = unX[i] - p.X, dy = unY[i] - p.Y, d2 = dx * dx + dy * dy;
                    if (d2 > 2500f) continue;
                    f = Math.Min(f, Math.Max(0f, Math.Min(1f, ((float)Math.Sqrt(d2) - 28f) / 22f)));      // they stand back from the assets
                }
                for (int i = 0; i < thX.Count && f > 0f; i++)
                {
                    float dx = thX[i] - p.X, dy = thY[i] - p.Y, d2 = dx * dx + dy * dy;
                    if (d2 > 400f || d2 < 0.25f) continue;
                    float d = (float)Math.Sqrt(d2);
                    if ((dx * p.Hx + dy * p.Hy) / d > 0.5f) f = 0f;                                        // nor walk into a threat that is being contained
                }
            }
            float k = 1f - (float)Math.Exp(-dt * 4.0);
            p.Pull += (pull - p.Pull) * k;
            return f;
        }

        void Walk(Person p, float dist) { Advance(p, dist); Place(p); }

        // the way ahead along the streets for the given distance, as points on the map
        List<PointF> Ahead(Person p, float dist)
        {
            List<PointF> pts = new List<PointF>();
            Person q = new Person(); q.Car = p.Car; q.E = p.E; q.Dir = p.Dir; q.S = p.S; q.Side = p.Side; q.Seed = p.Seed; q.Id = p.Id; q.Name = p.Name;
            pts.Add(new PointF(p.X, p.Y));
            float step = 10f;
            for (float d = 0f; d < dist; d += step) { Advance(q, Math.Min(step, dist - d)); Place(q); pts.Add(new PointF(q.X, q.Y)); }
            return pts;
        }

        bool InView(float x, float y, float pad)
        {
            float hw = mapW / (2f * camZ) + pad, hh = mapH / (2f * camZ) + pad;
            return Math.Abs(x - camX) < hw && Math.Abs(y - camY) < hh;
        }

        string Sector(float x, float y) { return ((char)('A' + Math.Max(0, Math.Min(25, (int)(x / Sect))))).ToString() + (1 + Math.Max(0, Math.Min(99, (int)(y / Sect)))); }

        // a place on the map where there are streets (for the camera to go to)
        void SpotOnMap(out float x, out float y)
        {
            x = WW / 2f; y = WH / 2f;
            for (int i = 0; i < 300; i++)
            {
                int n = goodNodes[rnd.Next(goodNodes.Length)];
                if (Density(NX[n], NY[n]) >= densThresh * 1.3f) { x = NX[n]; y = NY[n]; return; }
            }
            int m = goodNodes[rnd.Next(goodNodes.Length)]; x = NX[m]; y = NY[m];
        }

        // ------------------------------------------------------------------ the camera

        static double Smoother(double u) { u = Math.Max(0.0, Math.Min(1.0, u)); return u * u * u * (u * (u * 6 - 15) + 10); }

        float MinZoom() { return Math.Max(0.55f, Math.Max(mapW / WW, mapH / WH)); }

        void Clamp(ref float x, ref float y, float z)
        {
            float hw = mapW / (2f * z), hh = mapH / (2f * z);
            x = Math.Max(hw, Math.Min(WW - hw, x)); y = Math.Max(hh, Math.Min(WH - hh, y));
        }

        void MoveTo(float x, float y, float z, double dur)
        {
            z = Math.Max(MinZoom(), z);
            Clamp(ref x, ref y, z);
            mx0 = camX; my0 = camY; mz0 = camZ; mx1 = x; my1 = y; mz1 = z; mT0 = t; mDur = Math.Max(0.3, dur); moving = true;
        }

        // one decision of the director: go a distance in one of eight directions (or pull back for an overview, or move in on a new place)
        void StartSweep()
        {
            sweeps--;
            if (rnd.NextDouble() < 0.2 && !lastOverview)
            {
                lastOverview = true; camNote = "OVERVIEW";
                float ox, oy; SpotOnMap(out ox, out oy);
                MoveTo(ox, oy, MinZoom() + 0.02f + 0.1f * (float)rnd.NextDouble(), 3.6 + rnd.NextDouble() * 1.4);
                return;
            }
            float far = lastOverview ? 1.9f : 1f; bool zoomIn = lastOverview;
            lastOverview = false;
            float bestK = 0, bx = camX, by = camY, bestMove = -1f;
            for (int tries = 0; tries < 8; tries++)
            {
                int k = rnd.Next(8); double ang = k * Math.PI / 4.0;
                float dist = (260f + (float)rnd.NextDouble() * 380f) * far;
                float tx = camX + (float)Math.Cos(ang) * dist, ty = camY + (float)Math.Sin(ang) * dist;
                Clamp(ref tx, ref ty, camZ);
                float moved = Dist(camX, camY, tx, ty);
                if (Density(tx, ty) < densThresh) continue;
                if (moved > bestMove) { bestMove = moved; bestK = k; bx = tx; by = ty; }
                if (moved > dist * 0.75f) break;
            }
            if (bestMove < 0f)
            {
                // nothing built up that way: go to a street somewhere else
                SpotOnMap(out bx, out by);
                bestMove = Dist(camX, camY, bx, by); bestK = (int)(((Math.Atan2(by - camY, bx - camX) / (Math.PI / 4.0)) + 8.5) % 8.0);
            }
            float[] zs = { 0.9f, 1f, 1f, 1.15f, 1.3f };
            float z = zoomIn ? 1.25f + 0.2f * (float)rnd.NextDouble() : zs[rnd.Next(zs.Length)];
            camNote = (zoomIn ? "MOVING IN  " : "SWEEP  ") + Compass[(int)bestK];
            MoveTo(bx, by, z, Math.Min(7.0, 2.6 + bestMove / 150.0));
        }

        Person PickSubject()
        {
            List<Person> open = new List<Person>();
            foreach (Person p in people)
            {
                if (p.Cls >= 0 || p.Car) continue;
                float sx = (p.X - camX) * camZ + mapW / 2f, sy = (p.Y - camY) * camZ + mapH / 2f;
                if (sx > mapW * 0.15f && sx < mapW * 0.85f && sy > mapH * 0.18f && sy < mapH * 0.82f) open.Add(p);
            }
            return open.Count > 0 ? open[rnd.Next(open.Count)] : null;
        }

        void StepCamera(double dt)
        {
            if (moving)
            {
                if (mode == Mode.Acquire && sel != null) { mx1 = sel.X; my1 = sel.Y; Clamp(ref mx1, ref my1, mz1); }
                double u = (t - mT0) / mDur;
                if (u >= 1.0) { camX = mx1; camY = my1; camZ = mz1; moving = false; }
                else
                {
                    double e = Smoother(u), ez = Smoother(u * 1.25);
                    camX = mx0 + (float)((mx1 - mx0) * e); camY = my0 + (float)((my1 - my0) * e); camZ = mz0 + (float)((mz1 - mz0) * ez);
                }
            }
            else if (mode == Mode.Analyse && sel != null && !(lost && sel.Cls < 0))
            {
                float k = 1f - (float)Math.Exp(-dt * 5.0), tx = sel.X, ty = sel.Y;
                Incident fi = sel.Cls == 2 ? IncidentOf(sel) : null; float fz;
                if (fi != null && fi.State < 2 && FrameIncident(fi, out tx, out ty, out fz))
                {
                    // a threat with units on the way: the camera keeps the threat and the units in view, so it moves in as they close
                    float kc = 1f - (float)Math.Exp(-dt * 2.2);
                    camZ += (fz - camZ) * (1f - (float)Math.Exp(-dt * 1.6));
                    Clamp(ref tx, ref ty, camZ);
                    camX += (tx - camX) * kc; camY += (ty - camY) * kc;
                }
                else { Clamp(ref tx, ref ty, camZ); camX += (tx - camX) * k; camY += (ty - camY) * k; }
            }
            Clamp(ref camX, ref camY, camZ);
        }

        // the box round the threat and the units that can be fitted in with it (nearest first, as far as the widest zoom out allows): where to look and how far to zoom
        bool FrameIncident(Incident inc, out float cx, out float cy, out float zoom)
        {
            cx = inc.T.X; cy = inc.T.Y; zoom = 1f;
            float x0 = inc.T.X, x1 = inc.T.X, y0 = inc.T.Y, y1 = inc.T.Y, zmin = MinZoom();
            List<Unit> us = new List<Unit>();
            foreach (Unit u in inc.U) if (!u.Leaving) us.Add(u);
            Person tg = inc.T; us.Sort((a, b) => Dist(a.X, a.Y, tg.X, tg.Y).CompareTo(Dist(b.X, b.Y, tg.X, tg.Y)));
            foreach (Unit u in us)
            {
                float nx0 = Math.Min(x0, u.X), nx1 = Math.Max(x1, u.X), ny0 = Math.Min(y0, u.Y), ny1 = Math.Max(y1, u.Y);
                if (FitZoom(nx1 - nx0, ny1 - ny0) < zmin) continue;
                x0 = nx0; x1 = nx1; y0 = ny0; y1 = ny1;
            }
            cx = (x0 + x1) / 2f; cy = (y0 + y1) / 2f;
            zoom = Math.Max(zmin, Math.Min(2.6f, FitZoom(x1 - x0, y1 - y0)));
            return true;
        }

        float FitZoom(float w, float h) { return Math.Min(mapW * 0.7f / Math.Max(w, 260f), mapH * 0.7f / Math.Max(h, 260f)); }

        // a few pings on people near a point: the machine checks them against the file and throws them out
        void Ping(float cx, float cy, float rad, bool viewOnly, int lo, int hi)
        {
            if (cands.Count >= 5) return;
            List<Person> pool = new List<Person>();
            foreach (Person p in people)
            {
                if (p == sel || p.Car || p.Cls >= 0) continue;
                if (Dist(p.X, p.Y, cx, cy) > rad) continue;
                if (viewOnly && !InView(p.X, p.Y, 20f)) continue;
                bool dup = false;
                foreach (Cand c in cands) if (c.P == p) dup = true;
                if (!dup) pool.Add(p);
            }
            if (pool.Count == 0) return;
            Cand n = new Cand(); n.P = pool[rnd.Next(pool.Count)]; n.T0 = t; n.Dur = 1.0 + rnd.NextDouble() * 0.9; n.Pct = rnd.Next(lo, hi); n.Seed = rnd.Next();
            cands.Add(n);
        }

        void StartHunt()
        {
            hunting = true; huntId = NewId(); huntFound = rnd.NextDouble() < 0.4; huntT0 = t; huntBanner = "";
            float hx, hy; SpotOnMap(out hx, out hy); huntSector = Sector(hx, hy);
            sweeps = 2 + rnd.Next(3); camNote = "BOLO SEARCH"; lastOverview = false;
            StartSweep();
        }

        void NextCycle()
        {
            sel = null; mode = Mode.Search; lastOverview = false; failed = false; lost = false; huntLock = false; failAt = -1;
            Person pt = pendingThreat; pendingThreat = null;
            if (pt != null && !pt.Neut && IncidentOf(pt) != null) { FocusThreat(pt); return; }
            if (rnd.NextDouble() < 0.35) { StartHunt(); return; }
            sweeps = rnd.NextDouble() < 0.35 ? 2 : 1; camNote = "SWEEP"; StartSweep();
        }

        // one go at analysing the subject: it may work, or fail at a random moment
        void BeginAttempt()
        {
            attempt++; failed = false; lost = false; scanT0 = t; progSeed = rnd.Next();
            scanDur = 2.4 + rnd.NextDouble() * 3.4;
            if (rnd.NextDouble() < (huntLock ? 0.15 : 0.45) * Math.Pow(0.6, attempt - 1)) { failAt = scanDur * (0.25 + 0.7 * rnd.NextDouble()); failMsg = FailMsgs[rnd.Next(FailMsgs.Length)]; }
            else failAt = -1;
            retryAfter = 1.6 + rnd.NextDouble() * 1.8;
        }

        void LockOn(Person s)
        {
            sel = s; mode = Mode.Acquire; camNote = "IDENTIFYING"; acqT0 = t; progSeed = rnd.Next();
            double r = rnd.NextDouble();
            if (hunting && huntFound)
            {
                huntLock = true; selCls = rnd.NextDouble() < 0.55 ? 2 : 1; huntPct = rnd.Next(88, 100);
                camNote = "SUBJECT LOCATED"; huntBanner = "SUBJECT LOCATED  " + huntId + "  " + huntPct + "%"; bannerUntil = t + 7.0;
            }
            else { huntLock = false; selCls = r < 0.86 ? 0 : r < 0.96 ? 1 : 2; }
            hunting = false;
            BuildFile();
            MoveTo(sel.X, sel.Y, 1.5f + 1.3f * (float)rnd.NextDouble(), 1.0 + rnd.NextDouble() * 2.3);
        }

        // the file on the subject that the side panel and the lock draw from
        void BuildFile()
        {
            sel.Flag = Flags[rnd.Next(Flags.Length)]; sel.Grid = Sector(sel.X, sel.Y);
            for (int i = 0; i < 5; i++) sel.Score[i] = selCls == 0 ? 0.35f + (float)rnd.NextDouble() * 0.6f : 0.6f + (float)rnd.NextDouble() * 0.39f;
            style = rnd.Next(4); attempt = 0; failed = false; lost = false; failAt = -1;
            holdDur = 1.4 + rnd.NextDouble() * 2.2;
            for (int i = 0; i < jit.Length; i++) jit[i] = (float)(rnd.NextDouble() * 2.0 - 1.0);
            string[] pool = { "OCCUPATION  " + Jobs[rnd.Next(Jobs.Length)], "ASSOCIATES  " + rnd.Next(1, 15), "LAST SEEN  " + DateTime.Now.AddMinutes(-rnd.Next(2, 600)).ToString("HH:mm", CultureInfo.InvariantCulture) + "  " + Sector(sel.X - rnd.Next(-900, 900), sel.Y - rnd.Next(-900, 900)), "PHONE  " + rnd.Next(0x1000, 0xFFFF).ToString("X4") + "-" + rnd.Next(0x1000, 0xFFFF).ToString("X4"), "PRIOR STOPS  " + rnd.Next(0, 9) };
            for (int i = 0; i < 3; i++) { int j = i + rnd.Next(pool.Length - i); string tmp = pool[i]; pool[i] = pool[j]; pool[j] = tmp; callouts[i] = pool[i]; }
            trail.Clear();
            for (int i = 24; i >= 1; i--) trail.Add(new PointF(sel.X - sel.Hx * i * 0.9f, sel.Y - sel.Hy * i * 0.9f));
        }

        // a threat the machine finds on the map (while sorting everybody in view) takes over the camera: it drops what it was doing and goes to them
        Person pendingThreat;
        bool OnThreat() { return sel != null && sel.Cls == 2 && IncidentOf(sel) != null; }

        void FocusThreat(Person p)
        {
            if (p == sel || p.Cls != 2 || IncidentOf(p) == null) return;
            if (OnThreat()) { if (pendingThreat == null) pendingThreat = p; return; }      // already on one: this one is next
            pendingThreat = null;
            sel = p; selCls = 2; hunting = false; huntLock = false; huntBanner = ""; cands.Clear();
            BuildFile();
            mode = Mode.Acquire; camNote = "WARRANT HIT"; acqT0 = t; progSeed = rnd.Next();
            MoveTo(sel.X, sel.Y, 1.3f + 0.6f * (float)rnd.NextDouble(), 1.4 + rnd.NextDouble() * 1.2);
        }

        void Director()
        {
            switch (mode)
            {
                case Mode.Search:
                    if (!moving)
                    {
                        if (sweeps > 0) StartSweep();
                        else if (hunting && !huntFound)
                        {
                            // the search ends with nothing
                            hunting = false; huntBanner = "SUBJECT NOT LOCATED  " + huntId; bannerUntil = t + 3.4;
                            AddLog(huntId + "  NOT FOUND", 3);
                            mode = Mode.Settle; settleUntil = t + 2.6; camNote = "NOT LOCATED";
                        }
                        else { mode = Mode.Settle; settleUntil = t + 0.5 + rnd.NextDouble() * 1.1; camNote = hunting ? "CANDIDATE" : "SCANNING"; }
                    }
                    break;
                case Mode.Settle:
                    if (t >= settleUntil)
                    {
                        Person s = PickSubject();
                        if (s == null) { hunting = false; mode = Mode.Search; sweeps = 1; StartSweep(); break; }
                        LockOn(s);
                    }
                    break;
                case Mode.Acquire:
                    if (!moving) { mode = Mode.Analyse; BeginAttempt(); camNote = "TRACKING"; }
                    break;
                case Mode.Analyse:
                    {
                        double ph = t - scanT0;
                        if (sel.Cls < 0)
                        {
                            if (!failed)
                            {
                                if (failAt >= 0 && ph >= failAt) { failed = true; failT = t; lost = failMsg == "SUBJECT LOST"; lastX = sel.X; lastY = sel.Y; camNote = failMsg; }
                                else if (failAt < 0 && ph >= scanDur) Classify(sel, selCls);
                            }
                            else if (t - failT >= retryAfter)
                            {
                                // it never gives up: it goes again until it works
                                bool wasLost = lost; BeginAttempt(); camNote = wasLost ? "REACQUIRED" : "RETRYING";
                            }
                        }
                        else if (sel.Cls == 2 && IncidentOf(sel) != null && !(IncidentOf(sel).State == 3 && t - IncidentOf(sel).StateT > 12.0)) { /* stays on them until they are neutralized and the units have left */ }
                        else if (t - sel.ClsT > (sel.Cls == 3 ? holdDur * 0.6 : holdDur)) NextCycle();
                    }
                    break;
            }
        }

        public void Step(double dt)
        {
            t += dt;
            if (edges == null || edges.Length == 0 || mapW == 0 || people.Count == 0) return;
            BuildObstacles();
            foreach (Person p in people) Walk(p, p.Sp * Yield(p, dt) * (float)dt);
            StepCamera(dt);
            Director();
            StepIncidents(dt);
            for (int i = cands.Count - 1; i >= 0; i--) if (t - cands[i].T0 > cands[i].Dur) cands.RemoveAt(i);
            if (t >= nextCand)
            {
                if (hunting && (mode == Mode.Search || mode == Mode.Settle)) { nextCand = t + 0.22 + rnd.NextDouble() * 0.5; Ping(camX, camY, 520f, true, 8, 71); }
                else if (sel != null && lost && sel.Cls < 0) { nextCand = t + 0.3 + rnd.NextDouble() * 0.4; Ping(lastX, lastY, 170f, false, 10, 58); }
                else nextCand = t + 0.3;
            }
            if (sel != null && t >= trailT) { trailT = t + 0.12; trail.Add(new PointF(sel.X, sel.Y)); if (trail.Count > 40) trail.RemoveAt(0); }
            // everybody else who is in view is sorted in the background
            if (t >= nextAuto)
            {
                nextAuto = t + 0.35 + rnd.NextDouble() * 0.7;
                List<Person> open = new List<Person>();
                foreach (Person p in people) if (p.Cls < 0 && p != sel && InView(p.X, p.Y, 0f)) open.Add(p);
                if (open.Count > 0)
                {
                    double r = rnd.NextDouble(); Person f = open[rnd.Next(open.Count)];
                    Classify(f, r < 0.94 ? 0 : r < 0.99 ? 1 : 2);
                    FocusThreat(f);
                }
            }
            classified += (long)(dt * (2200 + rnd.Next(2400)));
            // the people live around the camera: those left far behind (and those that have been sorted) are replaced out of sight, near it
            float cull = LiveR() + 500f;
            bool jump = moving && !InView(mx1, my1, 0f);         // heading for a part of the map that is not on screen yet
            float fx = jump ? mx1 : camX, fy = jump ? my1 : camY;
            for (int k = 0; k < 400; k++)
            {
                int i = rnd.Next(people.Count);
                Person q = people[i];
                if (q == sel || IncidentOf(q) != null || InView(q.X, q.Y, 60f)) continue;
                bool far = Dist(q.X, q.Y, fx, fy) > cull;
                if (far && jump) { spFocus = true; spX = mx1; spY = my1; people[i] = NewPerson(q.Car, false); spFocus = false; }
                else if (far || (q.Cls >= 0 && rnd.NextDouble() < dt * 2.0)) people[i] = NewPerson(q.Car, true);
            }
        }

        void Classify(Person p, int cls)
        {
            p.Cls = cls; p.ClsT = t;
            if (cls == 2) StartIncident(p);
            if (cls == 1) relevant++; else if (cls == 2) threats++;
            AddLog(p.Id + "  " + ClsName[cls], cls);
            classified++;
        }

        void AddLog(string text, int cls)
        {
            log.Add(DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture) + "  " + text); logCls.Add(cls);
            if (log.Count > 40) { log.RemoveAt(0); logCls.RemoveAt(0); }
        }

        static Color ColorOf(int c, int a)
        {
            return c == 4 ? Color.FromArgb(a, 120, 255, 170) : c == 3 ? Color.FromArgb(a, 255, 140, 50) : c == 2 ? Color.FromArgb(a, 235, 58, 58) : c == 1 ? Color.FromArgb(a, 255, 206, 40) : Color.FromArgb(a, 214, 224, 234);
        }

        static void Brackets(Graphics g, Pen p, float x, float y, float h)
        {
            float k = Math.Max(2.5f, h * 0.5f);
            g.DrawLines(p, new PointF[] { new PointF(x - h, y - h + k), new PointF(x - h, y - h), new PointF(x - h + k, y - h) });
            g.DrawLines(p, new PointF[] { new PointF(x + h - k, y - h), new PointF(x + h, y - h), new PointF(x + h, y - h + k) });
            g.DrawLines(p, new PointF[] { new PointF(x - h, y + h - k), new PointF(x - h, y + h), new PointF(x - h + k, y + h) });
            g.DrawLines(p, new PointF[] { new PointF(x + h - k, y + h), new PointF(x + h, y + h), new PointF(x + h, y + h - k) });
        }

        public void Draw(Graphics g, int w, int h)
        {
            Fonts(h);
            int headH = small.Height + 10;
            int mw = (int)(w * MapShare), mh = h - headH;
            if (mapW != mw || mapH != mh) Build(mw, mh);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.FromArgb(7, 11, 15));
            StringFormat sf = StringFormat.GenericTypographic;
            // header
            using (SolidBrush b = new SolidBrush(Color.FromArgb(120, 255, 160))) g.DrawString("REAL TIME CRIME CENTER  //  LIVE CAMERAS" + (city != null ? "  //  " + city.Name.ToUpperInvariant() : ""), small, b, 6, 4, sf);
            string cam = "CAM 0412  " + DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
            SizeF cs = g.MeasureString(cam, small, 10000, sf);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(150, 172, 192))) g.DrawString(cam, small, b, w - cs.Width - 8, 4, sf);
            using (Pen p = new Pen(Color.FromArgb(60, 90, 120, 110), 1f)) g.DrawLine(p, 0, headH - 2, w, headH - 2);
            if (edges == null || edges.Length == 0 || city == null)
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(150, 172, 192))) g.DrawString("NO MAP DATA", small, b, 12, headH + 12, sf);
                return;
            }

            // the city, seen through the camera
            GraphicsState st = g.Save();
            g.SetClip(new RectangleF(0, headH, mw, mh));
            g.TranslateTransform(0, headH);
            float z = camZ;
            float hw = mw / (2f * z), hh = mh / (2f * z);
            float vx0 = camX - hw, vx1 = camX + hw, vy0 = camY - hh, vy1 = camY + hh;
            g.Clear(Color.FromArgb(13, 19, 25));
            GraphicsState wst = g.Save();
            g.TranslateTransform(mw / 2f, mh / 2f); g.ScaleTransform(z, z); g.TranslateTransform(-camX, -camY);
            DrawCity(g, vx0, vy0, vx1, vy1, z);
            g.Restore(wst);
            DrawNames(g, mw, mh, z, sf);

            // sector names
            using (SolidBrush b = new SolidBrush(Color.FromArgb(90, 130, 160, 180)))
                for (int i = Math.Max(0, (int)(vx0 / Sect)); i <= (int)(vx1 / Sect); i++)
                    for (int j = Math.Max(0, (int)(vy0 / Sect)); j <= (int)(vy1 / Sect); j++)
                    {
                        float sx = (i * Sect - camX) * z + mw / 2f + 4f, sy = (j * Sect - camY) * z + mh / 2f + 3f;
                        if (sx > -30 && sy > -20 && sx < mw - 20 && sy < mh - 14) g.DrawString(((char)('A' + Math.Min(25, i))).ToString() + (j + 1), small, b, sx, sy, sf);
                    }
            // a slow scan line
            float sly = (float)((t * 70.0) % (mh + 120)) - 60f;
            using (LinearGradientBrush lb = new LinearGradientBrush(new RectangleF(0, sly - 30, mw, 60), Color.FromArgb(0, 90, 255, 150), Color.FromArgb(30, 90, 255, 150), LinearGradientMode.Vertical))
            { ColorBlend cb = new ColorBlend(3); cb.Colors = new Color[] { Color.FromArgb(0, 90, 255, 150), Color.FromArgb(34, 90, 255, 150), Color.FromArgb(0, 90, 255, 150) }; cb.Positions = new float[] { 0f, 0.5f, 1f }; lb.InterpolationColors = cb; g.FillRectangle(lb, 0, sly - 30, mw, 60); }
            // people and cars
            int inView = 0;
            float k = Math.Max(1f, z * 0.9f);
            using (SolidBrush person = new SolidBrush(Color.FromArgb(235, 232, 240, 255)))
            using (SolidBrush carB = new SolidBrush(Color.FromArgb(215, 190, 200, 214)))
            {
                // one pen for each kind of mark, made once for the frame (there are thousands of people)
                Pen[] bp = new Pen[6];
                for (int q = 0; q < 6; q++) { int cq = q == 5 ? 2 : q - 1; bp[q] = new Pen(cq < 0 ? Color.FromArgb(70, 200, 210, 220) : ColorOf(q == 5 ? 4 : cq, cq == 0 ? 120 : 235), cq >= 1 ? 1.5f : 1f); }
                foreach (Person p in people)
                {
                    float sx = (p.X - camX) * z + mw / 2f, sy = (p.Y - camY) * z + mh / 2f;
                    if (sx < -10 || sy < -10 || sx > mw + 10 || sy > mh + 10) continue;
                    inView++;
                    if (p.Car)
                    {
                        float hl = 4.4f * k, hwid = 2f * k, fx = p.Hx, fy = p.Hy, nx = -p.Hy, ny = p.Hx;
                        g.FillPolygon(carB, new PointF[] { new PointF(sx - fx * hl - nx * hwid, sy - fy * hl - ny * hwid), new PointF(sx + fx * hl - nx * hwid, sy + fy * hl - ny * hwid), new PointF(sx + fx * hl + nx * hwid, sy + fy * hl + ny * hwid), new PointF(sx - fx * hl + nx * hwid, sy - fy * hl + ny * hwid) });
                    }
                    else { float rr = Math.Max(2.2f, 1.5f * z); g.FillEllipse(person, sx - rr, sy - rr, rr * 2, rr * 2); }
                    float bh = p.Car ? 8.5f : 6.5f;
                    int cls = p.Cls;
                    Brackets(g, bp[p.Neut ? 5 : cls + 1], sx, sy, bh);
                    if (cls >= 1 && p != sel && (t - p.ClsT < 7.0 || (cls == 2 && (p.Neut || IncidentOf(p) != null))))
                        using (SolidBrush b = new SolidBrush(ColorOf(p.Neut ? 4 : cls, 220))) g.DrawString(p.Id + "  " + (p.Neut ? "IN CUSTODY" : ClsName[cls]), small, b, sx + 11, sy - small.Height / 2f, sf);
                }
                foreach (Pen pp in bp) pp.Dispose();
            }
            DrawCands(g, sf, mw, mh);
            DrawUnits(g, sf, mw, mh, z, k);
            // the one being looked at
            double ph = sel != null && mode == Mode.Analyse ? t - scanT0 : 0;
            double pe = failed && failAt >= 0 ? Math.Min(ph, failAt) : ph;
            if (sel != null) DrawLock(g, sf, ph, pe, mw, mh);
            DrawBanner(g, sf, mw);
            // what the camera is doing
            string note = camNote + "   x" + camZ.ToString("0.0", CultureInfo.InvariantCulture) + "   " + Sector(camX, camY);
            SizeF ns = g.MeasureString(note, small, 10000, sf);
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(170, 0, 0, 0))) g.FillRectangle(bg, 4, mh - small.Height - 6, ns.Width + 8, small.Height + 4);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(150, 172, 192))) g.DrawString(note, small, b, 8, mh - small.Height - 4, sf);
            g.Restore(st);

            // the right column: the file on the one being looked at, counters, and what has been sorted
            float cx = mw + 14, cw = w - cx - 8, y = headH + 6;
            using (Pen p = new Pen(Color.FromArgb(60, 90, 120, 110), 1f)) g.DrawLine(p, mw + 4, headH, mw + 4, h);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(150, 172, 192))) g.DrawString("IN VIEW " + inView + "    CHECKED " + classified.ToString("N0", CultureInfo.InvariantCulture), small, b, cx, y, sf);
            y += small.Height + 4;
            using (SolidBrush b = new SolidBrush(Color.FromArgb(255, 206, 40))) g.DrawString("OF INTEREST " + relevant.ToString("N0", CultureInfo.InvariantCulture), small, b, cx, y, sf);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(235, 58, 58))) g.DrawString("WANTED " + threats, small, b, cx + cw * 0.55f, y, sf);
            y += small.Height + 4;
            using (SolidBrush b = new SolidBrush(ColorOf(4, 255))) g.DrawString("ARRESTS " + neutralized + "    ACTIVE CALLS " + incidents.Count, small, b, cx, y, sf);
            y += small.Height + 10;
            if (sel != null)
            {
                Color c = sel.Cls >= 0 ? ColorOf(sel.Neut ? 4 : sel.Cls, 255) : failed ? Orange : Color.FromArgb(255, 120, 255, 170);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(255, 120, 255, 170))) g.DrawString("SUBJECT", small, b, cx, y, sf);
                y += small.Height + 2;
                using (SolidBrush b = new SolidBrush(c)) g.DrawString(sel.Id, mid, b, cx, y, sf);
                y += mid.Height + 4;
                double a = Math.Min(1.0, pe / scanDur);
                string[] kv = { "NAME      " + (a > 0.2 ? sel.Name : "........"), "AGE       " + (a > 0.3 ? sel.Age.ToString() : "..") + "     GRID  " + (a > 0.3 ? sel.Grid : "..") };
                foreach (string line in kv) { using (SolidBrush b = new SolidBrush(Color.FromArgb(222, 228, 234))) g.DrawString(line, small, b, cx, y, sf); y += small.Height + 3; }
                for (int i = 0; i < 5; i++)
                {
                    double fr = Math.Max(0.0, Math.Min(1.0, (a - 0.2 - i * 0.1 - 0.05 * jit[10 + i]) / (0.3 + 0.1 * jit[20 + i])));
                    double fi = fr >= 1.0 ? 1.0 : Ragged(fr, progSeed + 1 + i, 1.0, 1.0);
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(150, 172, 192))) g.DrawString(Rows[i], small, b, cx, y, sf);
                    float bx = cx + cw * 0.46f, bw = cw * 0.38f, v = sel.Score[i] * (float)fi;
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(50, 255, 255, 255))) g.FillRectangle(b, bx, y + 2, bw, small.Height - 4);
                    using (SolidBrush b = new SolidBrush(failed ? Orange : sel.Cls >= 1 && fi >= 1 ? ColorOf(sel.Cls, 255) : Color.FromArgb(255, 120, 255, 170))) g.FillRectangle(b, bx, y + 2, bw * v, small.Height - 4);
                    bool err = failed && fi < 1.0;
                    using (SolidBrush b = new SolidBrush(err ? Orange : Color.FromArgb(222, 228, 234))) g.DrawString(err ? "ERR" : (v * 100f).ToString("0", CultureInfo.InvariantCulture) + "%", small, b, bx + bw + 6, y, sf);
                    y += small.Height + 3;
                }
                y += 4;
                if (sel.Cls >= 0)
                {
                    string extra = sel.Cls >= 1 ? sel.Flag : "NO RECORD";
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(222, 228, 234))) g.DrawString(extra, small, b, cx, y, sf);
                    y += small.Height + 4;
                    using (SolidBrush b = new SolidBrush(c)) g.DrawString(sel.Neut ? "IN CUSTODY" : ClsName[sel.Cls], mid, b, cx, y, sf);
                    y += mid.Height + 4;
                    Incident dinc = IncidentOf(sel);
                    if (dinc != null)
                    {
                        string dst = dinc.State == 0 ? "UNITS DISPATCHED" : dinc.State == 1 ? "SCENE SECURED" : dinc.State == 2 ? "SUSPECT IN CUSTODY" : "UNITS CLEARING";
                        using (SolidBrush b = new SolidBrush(dinc.State >= 2 ? ColorOf(4, 255) : Color.FromArgb(255, 84, 163, 255))) g.DrawString(dst, small, b, cx, y, sf);
                        y += small.Height + 2;
                        foreach (Unit u in dinc.U)
                        {
                            using (SolidBrush b = new SolidBrush(Color.FromArgb(222, 228, 234))) g.DrawString(u.Name.PadRight(12) + (u.Leaving ? (t < u.LeaveT ? (u.Kind == 3 && dinc.T.Car ? "LANDED" : "ON SCENE") : u.Kind < 2 && !u.OffRoad ? "BACK TO PATROL" : "RETURNING") : u.OnScene ? "ON SCENE" : "ETA " + Eta(u, sel) + "S"), small, b, cx, y, sf);
                            y += small.Height + 1;
                        }
                        y += 3;
                    }
                }
                else if (failed)
                {
                    using (SolidBrush b = new SolidBrush(Orange)) g.DrawString(failMsg + "   RETRY " + (attempt + 1), small, b, cx, y, sf);
                    y += small.Height + mid.Height + 8;
                }
                else
                {
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(120, 255, 170))) g.DrawString((attempt > 1 ? "RETRY " + attempt + "  " : "") + "CHECKING RECORDS  " + new string('.', 1 + (int)(t * 4) % 4), small, b, cx, y, sf);
                    y += small.Height + mid.Height + 8;
                }
            }
            else
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(150, 172, 192))) g.DrawString(hunting ? "BOLO ACTIVE  " + huntId : "WATCHING THE STREET", small, b, cx, y, sf);
                y += small.Height * 6;
            }
            // what has been sorted, newest on top
            y += 6;
            using (SolidBrush b = new SolidBrush(Color.FromArgb(120, 255, 160))) g.DrawString("CHECKED", small, b, cx, y, sf);
            y += small.Height + 3;
            for (int i = log.Count - 1; i >= 0 && y < h - small.Height; i--)
            {
                using (SolidBrush b = new SolidBrush(ColorOf(logCls[i], logCls[i] == 0 ? 170 : 255))) g.DrawString(log[i], small, b, cx, y, sf);
                y += small.Height + 1;
            }
        }

        // the machine checks somebody against the target and throws them out
        void DrawCands(Graphics g, StringFormat sf, int mw, int mh)
        {
            foreach (Cand cd in cands)
            {
                double u = (t - cd.T0) / cd.Dur;
                if (u < 0 || u > 1) continue;
                float sx = (cd.P.X - camX) * camZ + mw / 2f, sy = (cd.P.Y - camY) * camZ + mh / 2f;
                if (sx < -20 || sy < -20 || sx > mw + 20 || sy > mh + 20) continue;
                bool rej = u > 0.62;
                int al = Math.Max(0, Math.Min(235, (int)(235 * Math.Min(1.0, Math.Min(u / 0.1, (1.0 - u) / 0.25)))));
                Color col = rej ? Color.FromArgb(al, 150, 160, 170) : Color.FromArgb(al, 255, 206, 40);
                float hs = rej ? 9f : 9f + 14f * (float)(1.0 - Math.Min(1.0, u / 0.3));
                using (Pen pen = new Pen(col, 1.4f))
                {
                    if (rej) { g.DrawLine(pen, sx - 7, sy - 7, sx + 7, sy + 7); g.DrawLine(pen, sx - 7, sy + 7, sx + 7, sy - 7); }
                    else Brackets(g, pen, sx, sy, hs);
                }
                string s = rej ? "REJECTED" : "MATCH " + (int)(cd.Pct * Ragged(Math.Min(1.0, u / 0.4), cd.Seed, 0.9, 1.0)) + "%";
                using (SolidBrush b = new SolidBrush(col)) g.DrawString(s, small, b, sx + hs + 4, sy - small.Height / 2f, sf);
            }
        }

        void DrawBanner(Graphics g, StringFormat sf, int mw)
        {
            string s = null; Color col = Color.FromArgb(255, 206, 40);
            if (hunting) { s = "BOLO  SUBJECT " + huntId + "  LAST SEEN " + huntSector + "  T+" + (int)(t - huntT0) + "S"; if (((int)(t * 2.5)) % 2 == 1) col = Color.FromArgb(150, 255, 206, 40); }
            else if (t < bannerUntil) { s = huntBanner; col = huntBanner.StartsWith("SUBJECT NOT", StringComparison.Ordinal) ? Orange : Color.FromArgb(255, 235, 58, 58); }
            if (s == null) return;
            SizeF ss = g.MeasureString(s, small, 10000, sf);
            float x = (mw - ss.Width) / 2f;
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(180, 0, 0, 0))) g.FillRectangle(bg, x - 6, 8, ss.Width + 12, small.Height + 4);
            using (SolidBrush b = new SolidBrush(col)) g.DrawString(s, small, b, x, 10, sf);
        }

        // the lock on the subject, in one of five ways, and what it looks like when it goes wrong
        void DrawLock(Graphics g, StringFormat sf, double ph, double pe, int mw, int mh)
        {
            bool lostNow = lost && sel.Cls < 0;
            float sx = ((lostNow ? lastX : sel.X) - camX) * camZ + mw / 2f, sy = ((lostNow ? lastY : sel.Y) - camY) * camZ + mh / 2f;
            float kk = (float)Math.Min(1.0, ph / 0.8), ease = kk * kk * (3f - 2f * kk);
            bool an = mode == Mode.Analyse;
            double frac = Math.Min(1.0, pe / scanDur);
            Color c = sel.Cls >= 0 ? ColorOf(sel.Neut ? 4 : sel.Cls, 255) : failed ? Orange : Color.FromArgb(255, 120, 255, 170);
            float flick = failed && sel.Cls < 0 ? (((int)(t * 9)) % 2 == 0 ? 1f : 0.35f) : 1f;
            Color cf = Color.FromArgb((int)(255 * flick), c);
            float hs = an ? 70f - 58f * ease : 70f; if (hs < 12f) hs = 12f;
            float ext = hs;
            if (style == 1)
            {
                float R = an ? 78f - 62f * ease : 78f; if (R < 14f) R = 14f;
                ext = R;
                using (Pen pen = new Pen(cf, 1.8f))
                {
                    g.DrawEllipse(pen, sx - R, sy - R, 2 * R, 2 * R);
                    float a0 = (float)(t * 130.0 % 360.0);
                    for (int i = 0; i < 3; i++) g.DrawArc(pen, sx - R - 9, sy - R - 9, 2 * R + 18, 2 * R + 18, a0 + i * 120f, 64f);
                    for (int i = 0; i < 12; i++) { double ang = i * Math.PI / 6.0; float cs = (float)Math.Cos(ang), sn = (float)Math.Sin(ang); g.DrawLine(pen, sx + cs * (R - 5), sy + sn * (R - 5), sx + cs * R, sy + sn * R); }
                    g.DrawLine(pen, sx - R - 18, sy, sx - R + 8, sy); g.DrawLine(pen, sx + R - 8, sy, sx + R + 18, sy);
                    g.DrawLine(pen, sx, sy - R - 18, sx, sy - R + 8); g.DrawLine(pen, sx, sy + R - 8, sx, sy + R + 18);
                }
            }
            else
            {
                using (Pen pen = new Pen(cf, 1.8f))
                {
                    Brackets(g, pen, sx, sy, hs);
                    g.DrawLine(pen, sx - hs - 24, sy, sx - hs - 4, sy); g.DrawLine(pen, sx + hs + 4, sy, sx + hs + 24, sy);
                    g.DrawLine(pen, sx, sy - hs - 24, sx, sy - hs - 4); g.DrawLine(pen, sx, sy + hs + 4, sx, sy + hs + 24);
                }
            }
            if (lostNow)
            {
                // the signal is gone: rings spread out from where it was last seen
                for (int i = 0; i < 3; i++)
                {
                    double u = ((t - failT) * 0.55 + i / 3.0) % 1.0; float R = 14f + (float)u * 110f;
                    using (Pen pen = new Pen(Color.FromArgb((int)(190 * (1.0 - u)), Orange), 1.4f)) g.DrawEllipse(pen, sx - R, sy - R, 2 * R, 2 * R);
                }
            }
            if (style == 2 && !lostNow)
            {
                // where they have been, and where they are going
                if (trail.Count > 1)
                    for (int i = 1; i < trail.Count; i++)
                        using (Pen pen = new Pen(Color.FromArgb(40 + 190 * i / trail.Count, c), 1.4f))
                            g.DrawLine(pen, (trail[i - 1].X - camX) * camZ + mw / 2f, (trail[i - 1].Y - camY) * camZ + mh / 2f, (trail[i].X - camX) * camZ + mw / 2f, (trail[i].Y - camY) * camZ + mh / 2f);
                float secs = (sel.Car ? 6f + 8f * (float)frac : 14f + 26f * (float)frac);
                float reach = sel.Sp * secs;
                if (reach > 1f && !sel.Neut)
                {
                    List<PointF> ahead = Ahead(sel, reach);
                    PointF[] sp = new PointF[ahead.Count];
                    for (int i = 0; i < sp.Length; i++) sp[i] = new PointF((ahead[i].X - camX) * camZ + mw / 2f, (ahead[i].Y - camY) * camZ + mh / 2f);
                    float ex = sp[sp.Length - 1].X, ey = sp[sp.Length - 1].Y;
                    using (Pen pen = new Pen(Color.FromArgb(200, c), 1.4f))
                    {
                        pen.DashStyle = DashStyle.Dot;
                        if (sp.Length > 1) g.DrawLines(pen, sp);
                        pen.DashStyle = DashStyle.Solid;
                        g.DrawPolygon(pen, new PointF[] { new PointF(ex, ey - 6), new PointF(ex + 6, ey), new PointF(ex, ey + 6), new PointF(ex - 6, ey) });
                    }
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(220, c))) g.DrawString("LIKELY ROUTE  +" + (int)secs + "S", small, b, ex + 9, ey - small.Height / 2f, sf);
                }
            }
            if (style == 3 && !lostNow)
            {
                // facts about them appear on lines coming out of the subject
                float[] dx = { 1f, 1f, -1f }, dy = { -1f, 1f, -0.5f };
                for (int i = 0; i < 3; i++)
                {
                    double r = Math.Min(1.0, (frac - 0.12 - i * 0.2) / 0.18);
                    if (r <= 0) continue;
                    string full = callouts[i];
                    string txt = full.Substring(0, Math.Max(1, (int)(full.Length * r)));
                    SizeF ts = g.MeasureString(full, small, 10000, sf);
                    float ax = sx + dx[i] * (hs + 46), ay = sy + dy[i] * (hs + 28 + i * 16);
                    float bx0 = dx[i] > 0 ? ax : ax - ts.Width - 6, by0 = ay - small.Height - 2;
                    bx0 = Math.Max(4f, Math.Min(mw - ts.Width - 12f, bx0)); by0 = Math.Max(40f, Math.Min(mh - small.Height * 2f - 8f, by0));
                    using (Pen pen = new Pen(Color.FromArgb(170, c), 1f))
                    {
                        g.DrawLine(pen, sx + dx[i] * hs * 0.75f, sy + dy[i] * hs * 0.75f, dx[i] > 0 ? bx0 : bx0 + ts.Width + 6, by0 + small.Height + 2);
                        g.DrawLine(pen, bx0, by0 + small.Height + 2, bx0 + ts.Width + 6, by0 + small.Height + 2);
                    }
                    using (SolidBrush bg = new SolidBrush(Color.FromArgb(170, 0, 0, 0))) g.FillRectangle(bg, bx0, by0, ts.Width + 6, small.Height + 2);
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(235, 222, 228, 234))) g.DrawString(txt, small, b, bx0 + 3, by0 + 1, sf);
                }
            }
            string tag;
            if (sel.Cls >= 0)
            {
                Incident ti = IncidentOf(sel);
                tag = sel.Id + "  " + (sel.Neut ? "IN CUSTODY" : ClsName[sel.Cls]) + (ti == null ? "" : ti.State == 0 ? "  UNITS EN ROUTE" : ti.State == 1 ? "  SCENE SECURED" : "");
            }
            else if (failed) tag = (lost ? "FEED LOST" : failMsg) + "  RETRY " + (attempt + 1);
            else if (mode == Mode.Acquire) tag = huntLock ? "ID MATCH " + (int)(huntPct * Ragged(Math.Min(1.0, (t - acqT0) / 1.5), progSeed, 0.92, 1.0)) + "%" : "IDENTIFYING";
            else tag = (attempt > 1 ? "RETRY " + attempt + "  " : "") + "CHECKING RECORDS  " + (int)Math.Min(99.0, Ragged(frac, progSeed, 0.82, 0.99) * 100.0) + "%";
            SizeF tsz = g.MeasureString(tag, small, 10000, sf);
            float tx = Math.Max(2f, Math.Min(sx + ext + 8, mw - tsz.Width - 4)), ty = Math.Max(2f, Math.Min(mh - small.Height - 2, sy - ext - small.Height - 2));
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(190, 0, 0, 0))) g.FillRectangle(bg, tx - 2, ty - 1, tsz.Width + 4, small.Height + 2);
            using (SolidBrush b = new SolidBrush(c)) g.DrawString(tag, small, b, tx, ty, sf);
        }

        // where a patrol car goes from here: to the end of the street it is on, along the rest of its route, and on to the subject
        List<PointF> UnitRoute(Unit u, Person tg)
        {
            List<PointF> pts = new List<PointF>(); pts.Add(new PointF(u.X, u.Y));
            int at = u.Dir > 0 ? edges[u.E].B : edges[u.E].A;
            pts.Add(new PointF(NX[at], NY[at]));
            for (int i = u.Idx; i < u.Path.Count; i++)
            {
                Ed ed = edges[u.Path[i]];
                at = ed.A == at ? ed.B : ed.A;
                pts.Add(new PointF(NX[at], NY[at]));
            }
            pts.Add(new PointF(tg.X, tg.Y));
            return pts;
        }

        // the assets: cars with flashing lights, drones, a helicopter; the ones out of view are shown at the edge with their time to go
        void DrawUnits(Graphics g, StringFormat sf, int mw, int mh, float z, float k)
        {
            bool fl = ((int)(t * 7.0)) % 2 == 0;
            Color blue = Color.FromArgb(255, 84, 163, 255), red = Color.FromArgb(255, 235, 58, 58);
            foreach (Incident inc in incidents)
            {
                float tx = (inc.T.X - camX) * z + mw / 2f, ty = (inc.T.Y - camY) * z + mh / 2f;
                foreach (Unit u in inc.U)
                {
                    float sx = (u.X - camX) * z + mw / 2f, sy = (u.Y - camY) * z + mh / 2f;
                    string label = u.Name + (u.OnScene ? "  ON SCENE" : "  " + Eta(u, inc.T) + "S");
                    if (inc.State < 2 && !u.OnScene && u.Kind < 2 && !u.Direct)
                    {
                        // the projected path: along the streets the car will take from where it is to the subject
                        List<PointF> rt = UnitRoute(u, inc.T);
                        PointF[] rp = new PointF[rt.Count];
                        for (int i = 0; i < rp.Length; i++) rp[i] = new PointF((rt[i].X - camX) * z + mw / 2f, (rt[i].Y - camY) * z + mh / 2f);
                        if (rp.Length > 1)
                            using (Pen lp = new Pen(Color.FromArgb(185, 84, 163, 255), 2f)) { lp.DashStyle = DashStyle.Dash; lp.LineJoin = LineJoin.Round; g.DrawLines(lp, rp); }
                    }
                    else if (inc.State < 2 && !u.OnScene && inc.T == sel)
                        using (Pen lp = new Pen(Color.FromArgb(70, 84, 163, 255), 1f)) { lp.DashStyle = DashStyle.Dot; g.DrawLine(lp, sx, sy, tx, ty); }
                    if (sx < 6 || sy < 6 || sx > mw - 6 || sy > mh - 6)
                    {
                        if (inc.T != sel || inc.State >= 2) continue;          // only the incident the camera is on gets arrows at the edge, and only while they are coming in
                        float ddx = sx - mw / 2f, ddy = sy - mh / 2f, dl = (float)Math.Sqrt(ddx * ddx + ddy * ddy); if (dl < 1f) continue;
                        float ux = ddx / dl, uy = ddy / dl;
                        float sc = Math.Min((mw / 2f - 14f) / Math.Max(0.001f, Math.Abs(ux)), (mh / 2f - 14f) / Math.Max(0.001f, Math.Abs(uy)));
                        float ex = mw / 2f + ux * sc, ey = mh / 2f + uy * sc;
                        using (SolidBrush b = new SolidBrush(blue))
                        {
                            g.FillPolygon(b, new PointF[] { new PointF(ex + ux * 7f, ey + uy * 7f), new PointF(ex - ux * 5f - uy * 5f, ey - uy * 5f + ux * 5f), new PointF(ex - ux * 5f + uy * 5f, ey - uy * 5f - ux * 5f) });
                            SizeF ls = g.MeasureString(label, small, 10000, sf);
                            float lx = ex > mw / 2f ? ex - ls.Width - 12f : ex + 12f, ly = Math.Max(2f, Math.Min(mh - small.Height - 2f, ey - small.Height / 2f));
                            g.DrawString(label, small, b, lx, ly, sf);
                        }
                        continue;
                    }
                    float fx = u.Hx, fy = u.Hy, nx = -u.Hy, ny = u.Hx;
                    Color lc = fl ? blue : red, rc = fl ? red : blue;
                    if (u.Kind < 2)
                    {
                        // once they leave the lights go off and they turn into an ordinary car
                        float tone = u.Leaving ? (float)Math.Max(0.0, Math.Min(1.0, (t - u.LeaveT - 3.0) / 4.0)) : 0f;
                        bool lights = tone < 0.5f;
                        float hl = ((u.Kind == 0 ? 5.4f : 6.4f) * (1f - tone) + 4.4f * tone) * k, hwid = ((u.Kind == 0 ? 2.3f : 2.7f) * (1f - tone) + 2f * tone) * k;
                        int br = u.Kind == 0 ? 236 : 38, bgc = u.Kind == 0 ? 240 : 48, bb = u.Kind == 0 ? 248 : 68;
                        if (lights) using (SolidBrush gl = new SolidBrush(Color.FromArgb(50, lc))) g.FillEllipse(gl, sx - 10f * k, sy - 10f * k, 20f * k, 20f * k);
                        using (SolidBrush body = new SolidBrush(Color.FromArgb(240, (int)(br * (1f - tone) + 190 * tone), (int)(bgc * (1f - tone) + 200 * tone), (int)(bb * (1f - tone) + 214 * tone))))
                            g.FillPolygon(body, new PointF[] { new PointF(sx - fx * hl - nx * hwid, sy - fy * hl - ny * hwid), new PointF(sx + fx * hl - nx * hwid, sy + fy * hl - ny * hwid), new PointF(sx + fx * hl + nx * hwid, sy + fy * hl + ny * hwid), new PointF(sx - fx * hl + nx * hwid, sy - fy * hl + ny * hwid) });
                        if (lights) using (SolidBrush b1 = new SolidBrush(lc)) g.FillEllipse(b1, sx - nx * hwid * 0.5f - 1.8f * k, sy - ny * hwid * 0.5f - 1.8f * k, 3.6f * k, 3.6f * k);
                        if (lights) using (SolidBrush b2 = new SolidBrush(rc)) g.FillEllipse(b2, sx + nx * hwid * 0.5f - 1.8f * k, sy + ny * hwid * 0.5f - 1.8f * k, 3.6f * k, 3.6f * k);
                    }
                    else if (u.Kind == 2)
                    {
                        float r = 4.5f * k;
                        using (Pen pen = new Pen(blue, 1.4f))
                        {
                            g.DrawPolygon(pen, new PointF[] { new PointF(sx, sy - r), new PointF(sx + r, sy), new PointF(sx, sy + r), new PointF(sx - r, sy) });
                            g.DrawEllipse(pen, sx - r - 2f * k, sy - r - 2f * k, 4f * k, 4f * k); g.DrawEllipse(pen, sx + r - 2f * k, sy - r - 2f * k, 4f * k, 4f * k);
                            g.DrawEllipse(pen, sx - r - 2f * k, sy + r - 2f * k, 4f * k, 4f * k); g.DrawEllipse(pen, sx + r - 2f * k, sy + r - 2f * k, 4f * k, 4f * k);
                        }
                        using (SolidBrush b = new SolidBrush(lc)) g.FillEllipse(b, sx - 1.8f * k, sy - 1.8f * k, 3.6f * k, 3.6f * k);
                    }
                    else
                    {
                        if (inc.State < 2) using (Pen sp = new Pen(Color.FromArgb(55, 255, 255, 255), 1.2f)) g.DrawLine(sp, sx, sy, tx, ty);
                        if (inc.State < 2) using (SolidBrush sb = new SolidBrush(Color.FromArgb(34, 255, 255, 255))) g.FillEllipse(sb, tx - 16f * k, ty - 16f * k, 32f * k, 32f * k);
                        float r = 6.5f * k, ang = (float)(t * (u.Leaving && t < u.LeaveT && inc.T.Car ? 2.5 : 14.0));
                        using (SolidBrush b = new SolidBrush(Color.FromArgb(240, 84, 163, 255))) g.FillEllipse(b, sx - r, sy - r, 2 * r, 2 * r);
                        using (Pen pen = new Pen(Color.FromArgb(200, 222, 228, 234), 1.4f))
                            for (int q = 0; q < 2; q++) { float a = ang + q * 1.5708f; g.DrawLine(pen, sx - (float)Math.Cos(a) * 2f * r, sy - (float)Math.Sin(a) * 2f * r, sx + (float)Math.Cos(a) * 2f * r, sy + (float)Math.Sin(a) * 2f * r); }
                        using (SolidBrush b = new SolidBrush(lc)) g.FillEllipse(b, sx - 1.8f * k, sy - 1.8f * k, 3.6f * k, 3.6f * k);
                    }
                    if (!u.Leaving)
                    {
                        // the assets are marked like the people: brackets (a ring that pulses while they are on the way) and a tag
                        float bh = Math.Max(7f, (u.Kind == 3 ? 14f : 9f) * k);
                        using (Pen hp = new Pen(Color.FromArgb(fl || u.OnScene ? 255 : 170, 84, 163, 255), 1.6f)) Brackets(g, hp, sx, sy, bh);
                        if (!u.OnScene)
                        {
                            float pr = bh + 4f + (float)((t * 18.0) % 14.0);
                            using (Pen rp = new Pen(Color.FromArgb((int)(150 * (1.0 - ((t * 18.0) % 14.0) / 14.0)), 84, 163, 255), 1f)) g.DrawEllipse(rp, sx - pr, sy - pr, 2 * pr, 2 * pr);
                        }
                        using (SolidBrush b = new SolidBrush(Color.FromArgb(235, 84, 163, 255))) g.DrawString(label, small, b, sx + bh + 3f, sy - small.Height / 2f - bh, sf);
                    }
                }
            }
        }

        // the layers: water, parks, buildings, streets
        void DrawCity(Graphics g, float vx0, float vy0, float vx1, float vy1, float z)
        {
            float pad = 6f;
            using (Pen gp = new Pen(Color.FromArgb(30, 90, 120, 140), 1f / z))
            {
                gp.DashStyle = DashStyle.Dash;
                for (float x = (float)Math.Ceiling(vx0 / Sect) * Sect; x <= vx1; x += Sect) g.DrawLine(gp, x, vy0, x, vy1);
                for (float y = (float)Math.Ceiling(vy0 / Sect) * Sect; y <= vy1; y += Sect) g.DrawLine(gp, vx0, y, vx1, y);
            }
            // water and parks
            city.WaterGrid.Query(vx0 - pad, vy0 - pad, vx1 + pad, vy1 + pad, qa);
            using (SolidBrush wb = new SolidBrush(Color.FromArgb(10, 33, 52)))
            using (Pen wp = new Pen(Color.FromArgb(10, 33, 52), 8f * Scale))
            {
                wp.LineJoin = LineJoin.Round; wp.StartCap = LineCap.Round; wp.EndCap = LineCap.Round;
                foreach (int i in qa)
                {
                    Poly p = city.Water[i];
                    if (p.Kind == 1 || p.P.Length < 3) { if (p.P.Length >= 2) g.DrawLines(wp, p.P); }
                    else g.FillPolygon(wb, p.P);
                }
            }
            city.GreenGrid.Query(vx0 - pad, vy0 - pad, vx1 + pad, vy1 + pad, qa);
            using (SolidBrush gb = new SolidBrush(Color.FromArgb(14, 36, 30)))
                foreach (int i in qa) { Poly p = city.Green[i]; if (p.P.Length >= 3) g.FillPolygon(gb, p.P); }
            // buildings (the small ones are left out when far away)
            city.BuildingGrid.Query(vx0 - pad, vy0 - pad, vx1 + pad, vy1 + pad, qa);
            Color[] bc = { Color.FromArgb(30, 38, 48), Color.FromArgb(38, 48, 62), Color.FromArgb(32, 37, 44), Color.FromArgb(24, 30, 38) };
            SolidBrush[] bb = new SolidBrush[4];
            for (int i = 0; i < 4; i++) bb[i] = new SolidBrush(bc[i]);
            float minSize = z < 0.9f ? 10f / z : z < 1.3f ? 4f : 0f;
            SmoothingMode sm = g.SmoothingMode;
            if (z < 1.1f) g.SmoothingMode = SmoothingMode.HighSpeed;
            foreach (int i in qa)
            {
                Poly p = city.Buildings[i];
                if (p.P.Length < 3) continue;
                if (p.MaxX - p.MinX < minSize && p.MaxY - p.MinY < minSize) continue;
                if (z < 0.9f && p.Kind == 3) continue;
                g.FillPolygon(bb[Math.Max(0, Math.Min(3, p.Kind))], p.P);
            }
            g.SmoothingMode = sm;
            foreach (SolidBrush b in bb) b.Dispose();
            // streets: dark edges first, then the surface, the big roads on top
            city.RoadGrid.Query(vx0 - pad, vy0 - pad, vx1 + pad, vy1 + pad, qb);
            List<int>[] byCls = new List<int>[7];
            for (int i = 0; i < 7; i++) byCls[i] = new List<int>();
            foreach (int i in qb) { Poly p = city.Roads[i]; if (p.Kind <= 6 && p.P.Length >= 2) byCls[p.Kind].Add(i); }
            Color[] fc = { Color.FromArgb(78, 96, 116), Color.FromArgb(66, 84, 102), Color.FromArgb(56, 72, 88), Color.FromArgb(46, 60, 74), Color.FromArgb(37, 49, 61), Color.FromArgb(30, 40, 51), Color.FromArgb(34, 46, 52) };
            int lowest = z < 0.8f ? 4 : z < 1.1f ? 5 : 6;
            for (int pass = 0; pass < 2; pass++)
                for (int cls = lowest; cls >= 0; cls--)
                {
                    if (byCls[cls].Count == 0) continue;
                    if (cls == 6 && pass == 0) continue;
                    float wd = cls == 6 ? 1.2f / z + 0.6f : RoadM[cls] * Scale;
                    using (Pen pen = new Pen(pass == 0 ? Color.FromArgb(8, 13, 18) : fc[cls], pass == 0 ? wd + 2.4f / z : wd))
                    {
                        pen.LineJoin = LineJoin.Round; pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                        foreach (int i in byCls[cls]) g.DrawLines(pen, city.Roads[i].P);
                    }
                }
        }

        // the names of the bigger streets, along them, when the camera is close enough to read them
        void DrawNames(Graphics g, int mw, int mh, float z, StringFormat sf)
        {
            if (z < 1.25f) return;
            HashSet<string> done = new HashSet<string>();
            int shown = 0;
            using (SolidBrush b = new SolidBrush(Color.FromArgb(150, 150, 172, 192)))
                foreach (int i in qb)
                {
                    if (shown >= 9) break;
                    Poly p = city.Roads[i];
                    if (p.Kind > 4 || p.Name.Length == 0 || done.Contains(p.Name)) continue;
                    SizeF ts = g.MeasureString(p.Name, small, 10000, sf);
                    if (p.Len * z < ts.Width + 24f) continue;
                    // the middle of the street
                    float acc = 0f, half = p.Len / 2f, mx = p.P[0].X, my = p.P[0].Y, ang = 0f; bool ok = false;
                    for (int k = 1; k < p.P.Length; k++)
                    {
                        float dx = p.P[k].X - p.P[k - 1].X, dy = p.P[k].Y - p.P[k - 1].Y, l = (float)Math.Sqrt(dx * dx + dy * dy);
                        if (acc + l >= half && l > 0.01f) { float u = (half - acc) / l; mx = p.P[k - 1].X + dx * u; my = p.P[k - 1].Y + dy * u; ang = (float)(Math.Atan2(dy, dx) * 180.0 / Math.PI); ok = true; break; }
                        acc += l;
                    }
                    if (!ok) continue;
                    float sx = (mx - camX) * z + mw / 2f, sy = (my - camY) * z + mh / 2f;
                    if (sx < 20 || sy < 10 || sx > mw - 20 || sy > mh - 10) continue;
                    if (ang > 90f) ang -= 180f; else if (ang < -90f) ang += 180f;
                    GraphicsState gs = g.Save();
                    g.TranslateTransform(sx, sy); g.RotateTransform(ang);
                    g.DrawString(p.Name, small, b, -ts.Width / 2f, -ts.Height / 2f, sf);
                    g.Restore(gs);
                    done.Add(p.Name); shown++;
                }
        }

    }
}
