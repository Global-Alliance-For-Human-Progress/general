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
        }

        class Ed { public int A, B; public float L, Ux, Uy; public byte Cls; }

        static readonly string[] First = { "MARCUS", "ELENA", "DOMINIC", "SOFIA", "KENJI", "AMARA", "LUCAS", "NADIA", "VIKTOR", "IRENE", "TOMAS", "LEILA", "RAFAEL", "MEI", "JONAS", "AIDA", "PETER", "YUKI", "OMAR", "HANNA", "CARLOS", "PRIYA", "DANIEL", "ANNA", "KOFI", "SARAH", "LUKAS", "ZOE", "HASSAN", "INGRID", "ARJUN", "CLAIRE", "MATEO", "FATIMA", "NOAH", "ELISE" };
        static readonly string[] Last = { "VARGA", "OKAFOR", "MORENO", "HALLORAN", "TANAKA", "BRANDT", "SOUZA", "KOVAC", "ADEYEMI", "LINDQVIST", "REYES", "ARDEN", "FISCHER", "NOVAK", "CHEN", "ROSSI", "DUBOIS", "KHAN", "MULLER", "PATEL", "GARCIA", "SMITH", "NASSER", "ANDERSSON", "KIM", "WEBER", "COSTA", "MEYER", "BIANCHI", "OTIENO", "SHARMA", "LOPEZ" };
        static readonly string[] Flags = { "LINKED TO 2 OPEN CASES", "ON A WATCH LIST", "TRAVEL PATTERN CHANGED", "MEETING A KNOWN THREAT", "CARRYING A WEAPON", "OUTSTANDING WARRANT", "BURNER PHONE SEEN" };
        static readonly string[] ClsName = { "IRRELEVANT", "RELEVANT", "THREAT" };
        static readonly string[] Rows = { "FACE MATCH", "GAIT", "DEVICE", "SOCIAL GRAPH", "HISTORY" };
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
        Mode mode = Mode.Search;
        float camX, camY, camZ = 1f;
        bool moving; double mT0, mDur; float mx0, my0, mz0, mx1, my1, mz1;
        double settleUntil; int sweeps; bool lastOverview;
        string camNote = "SWEEP";

        public Analysis() { }

        public void Size(int w, int h)
        {
            Fonts(h);
            Build((int)(w * 0.62f), h - (small.Height + 10));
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
                int prev = -1;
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
            StartSweep();
            people.Clear();
            for (int i = 0; i < 640; i++) people.Add(NewPerson(false, false));
            for (int i = 0; i < 130; i++) people.Add(NewPerson(true, false));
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
                float rad = outOfView ? inner + (float)rnd.NextDouble() * 900f : (float)Math.Sqrt(rnd.NextDouble()) * 1400f;
                float x = camX + (float)Math.Cos(ang) * rad, y = camY + (float)Math.Sin(ang) * rad;
                if (x < 0 || y < 0 || x >= WW || y >= WH) continue;
                List<int> l;
                if (!nodeGrid.TryGetValue((int)(x / NCell) * 4096 + (int)(y / NCell), out l)) continue;
                int n = l[rnd.Next(l.Count)];
                int[] opts = At[n];
                for (int k = 0; k < 4; k++)
                {
                    int e = opts[rnd.Next(opts.Length)];
                    if (!Allowed(car, e)) continue;
                    edge = e; dir = edges[e].A == n ? 1 : -1; return true;
                }
            }
            return false;
        }

        // cars keep to streets, people avoid the motorways
        bool Allowed(bool car, int e) { return car ? edges[e].Cls <= 5 : edges[e].Cls >= 1; }

        Person NewPerson(bool car, bool outOfView)
        {
            Person p = new Person();
            p.Car = car; p.Sp = (car ? 9f + (float)rnd.NextDouble() * 7f : 2.1f + (float)rnd.NextDouble() * 1.4f) * Scale;
            int e, d;
            if (!Spot(car, outOfView, out e, out d) && !Spot(car, false, out e, out d)) { e = 0; d = 1; }
            p.E = e; p.Dir = d; p.S = 0f; p.Side = rnd.Next(2) == 0 ? 1f : -1f;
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
            if (p.Car) { float k = half * 0.5f; x += -p.Hy * k; y += p.Hx * k; }                 // keeps to the right
            else { float k = (half + 1.6f) * p.Side; x += -e.Uy * k; y += e.Ux * k; }              // on the pavement
            p.X = x; p.Y = y;
        }

        void Walk(Person p, float dist)
        {
            p.S += dist;
            int guard = 0;
            while (guard++ < 6 && p.S >= edges[p.E].L)
            {
                Ed ed = edges[p.E];
                int at = p.Dir > 0 ? ed.B : ed.A;
                int[] opt = At[at];
                int next = p.E; float tot = 0f;
                foreach (int o in opt) if (o != p.E && Allowed(p.Car, o)) tot += p.Car && edges[o].Cls <= 3 ? 3f : 1f;
                if (tot > 0f)
                {
                    float pick = (float)rnd.NextDouble() * tot;
                    foreach (int o in opt)
                    {
                        if (o == p.E || !Allowed(p.Car, o)) continue;
                        pick -= p.Car && edges[o].Cls <= 3 ? 3f : 1f;
                        if (pick <= 0f) { next = o; break; }
                    }
                    if (next == p.E) foreach (int o in opt) if (o != p.E && Allowed(p.Car, o)) next = o;
                }
                float left = p.S - ed.L;
                p.E = next; p.Dir = edges[next].A == at ? 1 : -1; p.S = left;
            }
            Place(p);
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
            else if (mode == Mode.Analyse && sel != null)
            {
                float k = 1f - (float)Math.Exp(-dt * 5.0), tx = sel.X, ty = sel.Y;
                Clamp(ref tx, ref ty, camZ);
                camX += (tx - camX) * k; camY += (ty - camY) * k;
            }
            Clamp(ref camX, ref camY, camZ);
        }

        void Director()
        {
            switch (mode)
            {
                case Mode.Search:
                    if (!moving)
                    {
                        if (sweeps > 0) StartSweep();
                        else { mode = Mode.Settle; settleUntil = t + 0.5 + rnd.NextDouble() * 1.1; camNote = "SCANNING"; }
                    }
                    break;
                case Mode.Settle:
                    if (t >= settleUntil)
                    {
                        Person s = PickSubject();
                        if (s == null) { mode = Mode.Search; sweeps = 1; StartSweep(); break; }
                        sel = s; mode = Mode.Acquire; camNote = "LOCKING ON";
                        double r = rnd.NextDouble(); selCls = r < 0.86 ? 0 : r < 0.96 ? 1 : 2;
                        sel.Flag = Flags[rnd.Next(Flags.Length)]; sel.Grid = Sector(sel.X, sel.Y);
                        for (int i = 0; i < 5; i++) sel.Score[i] = selCls == 0 ? 0.35f + (float)rnd.NextDouble() * 0.6f : 0.6f + (float)rnd.NextDouble() * 0.39f;
                        MoveTo(sel.X, sel.Y, 1.9f + 0.7f * (float)rnd.NextDouble(), 1.9 + rnd.NextDouble() * 0.8);
                    }
                    break;
                case Mode.Acquire:
                    if (!moving) { mode = Mode.Analyse; scanT0 = t; camNote = "TRACKING"; }
                    break;
                case Mode.Analyse:
                    double ph = t - scanT0;
                    if (sel.Cls < 0 && ph >= scanDur) Classify(sel, selCls);
                    if (ph > scanDur + holdDur)
                    {
                        sel = null; mode = Mode.Search; lastOverview = false;
                        sweeps = rnd.NextDouble() < 0.35 ? 2 : 1; camNote = "SWEEP"; StartSweep();
                    }
                    break;
            }
        }

        public void Step(double dt)
        {
            t += dt;
            if (edges == null || edges.Length == 0 || mapW == 0 || people.Count == 0) return;
            foreach (Person p in people) Walk(p, p.Sp * (float)dt);
            StepCamera(dt);
            Director();
            // everybody else who is in view is sorted in the background
            if (t >= nextAuto)
            {
                nextAuto = t + 0.35 + rnd.NextDouble() * 0.7;
                List<Person> open = new List<Person>();
                foreach (Person p in people) if (p.Cls < 0 && p != sel && InView(p.X, p.Y, 0f)) open.Add(p);
                if (open.Count > 0) { double r = rnd.NextDouble(); Classify(open[rnd.Next(open.Count)], r < 0.9 ? 0 : r < 0.98 ? 1 : 2); }
            }
            classified += (long)(dt * (2200 + rnd.Next(2400)));
            // the people live around the camera: those left far behind (and those that have been sorted) are replaced out of sight, near it
            for (int k = 0; k < 12; k++)
            {
                int i = rnd.Next(people.Count);
                Person q = people[i];
                if (q == sel || InView(q.X, q.Y, 60f)) continue;
                bool far = Dist(q.X, q.Y, camX, camY) > 1700f;
                if (far || (q.Cls >= 0 && rnd.NextDouble() < dt * 2.0)) people[i] = NewPerson(q.Car, true);
            }
        }

        void Classify(Person p, int cls)
        {
            p.Cls = cls; p.ClsT = t;
            if (cls == 1) relevant++; else if (cls == 2) threats++;
            log.Add(DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture) + "  " + p.Id + "  " + ClsName[cls]); logCls.Add(cls);
            if (log.Count > 40) { log.RemoveAt(0); logCls.RemoveAt(0); }
            classified++;
        }

        static Color ColorOf(int c, int a)
        {
            return c == 2 ? Color.FromArgb(a, 235, 58, 58) : c == 1 ? Color.FromArgb(a, 255, 206, 40) : Color.FromArgb(a, 214, 224, 234);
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
            int mw = (int)(w * 0.62f), mh = h - headH;
            if (mapW != mw || mapH != mh) Build(mw, mh);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.FromArgb(7, 11, 15));
            StringFormat sf = StringFormat.GenericTypographic;
            // header
            using (SolidBrush b = new SolidBrush(Color.FromArgb(120, 255, 160))) g.DrawString("THE MACHINE  //  ANALYSIS" + (city != null ? "  //  " + city.Name.ToUpperInvariant() : ""), small, b, 6, 4, sf);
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
                    using (Pen pen = new Pen(cls < 0 ? Color.FromArgb(70, 200, 210, 220) : ColorOf(cls, cls == 0 ? 120 : 235), cls >= 1 ? 1.5f : 1f)) Brackets(g, pen, sx, sy, bh);
                    if (cls >= 1 && p != sel && t - p.ClsT < 7.0)
                        using (SolidBrush b = new SolidBrush(ColorOf(cls, 220))) g.DrawString(p.Id + "  " + ClsName[cls], small, b, sx + 11, sy - small.Height / 2f, sf);
                }
            }
            // the one being looked at
            double ph = sel != null && mode == Mode.Analyse ? t - scanT0 : 0;
            if (sel != null)
            {
                float sx = (sel.X - camX) * z + mw / 2f, sy = (sel.Y - camY) * z + mh / 2f;
                float kk = (float)Math.Min(1.0, ph / 0.8);
                float hs = mode == Mode.Analyse ? 70f - 58f * kk * kk * (3f - 2f * kk) : 70f; if (hs < 12f) hs = 12f;
                Color c = sel.Cls >= 0 ? ColorOf(sel.Cls, 255) : Color.FromArgb(255, 120, 255, 170);
                using (Pen pen = new Pen(c, 1.8f))
                {
                    Brackets(g, pen, sx, sy, hs);
                    g.DrawLine(pen, sx - hs - 24, sy, sx - hs - 4, sy); g.DrawLine(pen, sx + hs + 4, sy, sx + hs + 24, sy);
                    g.DrawLine(pen, sx, sy - hs - 24, sx, sy - hs - 4); g.DrawLine(pen, sx, sy + hs + 4, sx, sy + hs + 24);
                }
                string tag = sel.Cls >= 0 ? sel.Id + "  " + ClsName[sel.Cls] : mode == Mode.Acquire ? "LOCKING ON" : "ANALYSING  " + (int)Math.Min(99.0, ph / scanDur * 100.0) + "%";
                SizeF ts = g.MeasureString(tag, small, 10000, sf);
                float tx = Math.Max(2f, Math.Min(sx + hs + 8, mw - ts.Width - 4)), ty = Math.Max(2f, Math.Min(mh - small.Height - 2, sy - hs - small.Height - 2));
                using (SolidBrush bg = new SolidBrush(Color.FromArgb(190, 0, 0, 0))) g.FillRectangle(bg, tx - 2, ty - 1, ts.Width + 4, small.Height + 2);
                using (SolidBrush b = new SolidBrush(c)) g.DrawString(tag, small, b, tx, ty, sf);
            }
            // what the camera is doing
            string note = camNote + "   x" + camZ.ToString("0.0", CultureInfo.InvariantCulture) + "   " + Sector(camX, camY);
            SizeF ns = g.MeasureString(note, small, 10000, sf);
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(170, 0, 0, 0))) g.FillRectangle(bg, 4, mh - small.Height - 6, ns.Width + 8, small.Height + 4);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(150, 172, 192))) g.DrawString(note, small, b, 8, mh - small.Height - 4, sf);
            g.Restore(st);

            // the right column: the file on the one being looked at, counters, and what has been sorted
            float cx = mw + 14, cw = w - cx - 8, y = headH + 6;
            using (Pen p = new Pen(Color.FromArgb(60, 90, 120, 110), 1f)) g.DrawLine(p, mw + 4, headH, mw + 4, h);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(150, 172, 192))) g.DrawString("IN VIEW " + inView + "    CLASSIFIED " + classified.ToString("N0", CultureInfo.InvariantCulture), small, b, cx, y, sf);
            y += small.Height + 4;
            using (SolidBrush b = new SolidBrush(Color.FromArgb(255, 206, 40))) g.DrawString("RELEVANT " + relevant.ToString("N0", CultureInfo.InvariantCulture), small, b, cx, y, sf);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(235, 58, 58))) g.DrawString("THREATS " + threats, small, b, cx + cw * 0.55f, y, sf);
            y += small.Height + 10;
            if (sel != null)
            {
                Color c = sel.Cls >= 0 ? ColorOf(sel.Cls, 255) : Color.FromArgb(255, 120, 255, 170);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(255, 120, 255, 170))) g.DrawString("SUBJECT", small, b, cx, y, sf);
                y += small.Height + 2;
                using (SolidBrush b = new SolidBrush(c)) g.DrawString(sel.Id, mid, b, cx, y, sf);
                y += mid.Height + 4;
                double a = Math.Min(1.0, ph / scanDur);
                string[] kv = { "NAME      " + (a > 0.2 ? sel.Name : "........"), "AGE       " + (a > 0.3 ? sel.Age.ToString() : "..") + "     GRID  " + (a > 0.3 ? sel.Grid : "..") };
                foreach (string line in kv) { using (SolidBrush b = new SolidBrush(Color.FromArgb(222, 228, 234))) g.DrawString(line, small, b, cx, y, sf); y += small.Height + 3; }
                for (int i = 0; i < 5; i++)
                {
                    double fi = Math.Max(0.0, Math.Min(1.0, (a - 0.25 - i * 0.12) / 0.2));
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(150, 172, 192))) g.DrawString(Rows[i], small, b, cx, y, sf);
                    float bx = cx + cw * 0.46f, bw = cw * 0.38f, v = sel.Score[i] * (float)fi;
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(50, 255, 255, 255))) g.FillRectangle(b, bx, y + 2, bw, small.Height - 4);
                    using (SolidBrush b = new SolidBrush(sel.Cls >= 1 && fi >= 1 ? ColorOf(sel.Cls, 255) : Color.FromArgb(255, 120, 255, 170))) g.FillRectangle(b, bx, y + 2, bw * v, small.Height - 4);
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(222, 228, 234))) g.DrawString((v * 100f).ToString("0", CultureInfo.InvariantCulture) + "%", small, b, bx + bw + 6, y, sf);
                    y += small.Height + 3;
                }
                y += 4;
                if (sel.Cls >= 0)
                {
                    string extra = sel.Cls >= 1 ? sel.Flag : "NO RECORD";
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(222, 228, 234))) g.DrawString(extra, small, b, cx, y, sf);
                    y += small.Height + 4;
                    using (SolidBrush b = new SolidBrush(c)) g.DrawString(ClsName[sel.Cls], mid, b, cx, y, sf);
                    y += mid.Height + 4;
                }
                else
                {
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(120, 255, 170))) g.DrawString("COMPARING  " + new string('.', 1 + (int)(t * 4) % 4), small, b, cx, y, sf);
                    y += small.Height + mid.Height + 8;
                }
            }
            else
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(150, 172, 192))) g.DrawString("SCANNING THE STREET", small, b, cx, y, sf);
                y += small.Height * 6;
            }
            // what has been sorted, newest on top
            y += 6;
            using (SolidBrush b = new SolidBrush(Color.FromArgb(120, 255, 160))) g.DrawString("SORTED", small, b, cx, y, sf);
            y += small.Height + 3;
            for (int i = log.Count - 1; i >= 0 && y < h - small.Height; i--)
            {
                using (SolidBrush b = new SolidBrush(ColorOf(logCls[i], logCls[i] == 0 ? 170 : 255))) g.DrawString(log[i], small, b, cx, y, sf);
                y += small.Height + 1;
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
