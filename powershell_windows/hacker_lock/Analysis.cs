// One pane that is not a terminal: a machine watching a made up city, picking people out one by one, putting a number on each, and
// sorting them (irrelevant, relevant, threat), like the Machine in Person of Interest. All the people, names and numbers are made up.
// The city is generated each run: an irregular street network (no grid), a river, parks, and buildings along the streets. The
// camera is a small director: it sweeps across the city in one of eight directions, now and then pulls back to an overview, then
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

        class Nd { public float X, Y; public List<int> E = new List<int>(); }
        class Ed { public int A, B; public float L, Ux, Uy; public bool Major, Dead; public float X0, Y0, X1, Y1; }
        class Bd { public PointF[] P; public float Cx, Cy, R; public int Shade; }
        class Pk { public PointF[] P; public float Cx, Cy, R; }

        static readonly string[] First = { "MARCUS", "ELENA", "DOMINIC", "SOFIA", "KENJI", "AMARA", "LUCAS", "NADIA", "VIKTOR", "IRENE", "TOMAS", "LEILA", "RAFAEL", "MEI", "JONAS", "AIDA", "PETER", "YUKI", "OMAR", "HANNA", "CARLOS", "PRIYA", "DANIEL", "ANNA", "KOFI", "SARAH", "LUKAS", "ZOE", "HASSAN", "INGRID", "ARJUN", "CLAIRE", "MATEO", "FATIMA", "NOAH", "ELISE" };
        static readonly string[] Last = { "VARGA", "OKAFOR", "MORENO", "HALLORAN", "TANAKA", "BRANDT", "SOUZA", "KOVAC", "ADEYEMI", "LINDQVIST", "REYES", "ARDEN", "FISCHER", "NOVAK", "CHEN", "ROSSI", "DUBOIS", "KHAN", "MULLER", "PATEL", "GARCIA", "SMITH", "NASSER", "ANDERSSON", "KIM", "WEBER", "COSTA", "MEYER", "BIANCHI", "OTIENO", "SHARMA", "LOPEZ" };
        static readonly string[] Flags = { "LINKED TO 2 OPEN CASES", "ON A WATCH LIST", "TRAVEL PATTERN CHANGED", "MEETING A KNOWN THREAT", "CARRYING A WEAPON", "OUTSTANDING WARRANT", "BURNER PHONE SEEN" };
        static readonly string[] ClsName = { "IRRELEVANT", "RELEVANT", "THREAT" };
        static readonly string[] Rows = { "FACE MATCH", "GAIT", "DEVICE", "SOCIAL GRAPH", "HISTORY" };
        static readonly string[] Compass = { "E", "SE", "S", "SW", "W", "NW", "N", "NE" };

        const float WW = 2800f, WH = 2400f;            // size of the city in world units (one unit is a pixel at zoom 1)
        const float Cell = 120f;

        readonly Random rnd = new Random(Guid.NewGuid().GetHashCode());
        readonly List<Person> people = new List<Person>();
        readonly List<string> log = new List<string>();
        readonly List<int> logCls = new List<int>();
        List<Nd> nodes; List<Ed> edges; List<Bd> blds; List<Pk> parks; PointF[] river; float riverW = 46f;
        SolidBrush[] shades;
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

        // ------------------------------------------------------------------ the city

        static float Dist(float ax, float ay, float bx, float by) { float dx = ax - bx, dy = ay - by; return (float)Math.Sqrt(dx * dx + dy * dy); }

        static float DistSeg(float px, float py, float x0, float y0, float x1, float y1)
        {
            float dx = x1 - x0, dy = y1 - y0, l2 = dx * dx + dy * dy;
            float u = l2 < 0.0001f ? 0f : Math.Max(0f, Math.Min(1f, ((px - x0) * dx + (py - y0) * dy) / l2));
            return Dist(px, py, x0 + dx * u, y0 + dy * u);
        }

        float DistRiver(float x, float y)
        {
            float best = 1e9f;
            for (int i = 0; i + 1 < river.Length; i++) best = Math.Min(best, DistSeg(x, y, river[i].X, river[i].Y, river[i + 1].X, river[i + 1].Y));
            return best;
        }

        void Generate()
        {
            Random r = new Random(rnd.Next());
            int gw = (int)(WW / Cell) + 1, gh = (int)(WH / Cell) + 1;

            // points: dense in the middle, sparse at the edges, never closer than a street block
            float mcx = WW * (0.4f + 0.2f * (float)r.NextDouble()), mcy = WH * (0.4f + 0.2f * (float)r.NextDouble());
            float maxD = (float)Math.Sqrt(WW * WW + WH * WH) * 0.42f;
            List<int>[,] grid = new List<int>[gw, gh];
            for (int i = 0; i < gw; i++) for (int j = 0; j < gh; j++) grid[i, j] = new List<int>();
            List<PointF> pts = new List<PointF>();
            for (int a = 0; a < 70000; a++)
            {
                float x = 8f + (float)r.NextDouble() * (WW - 16f), y = 8f + (float)r.NextDouble() * (WH - 16f);
                float dd = Math.Min(1f, Dist(x, y, mcx, mcy) / maxD);
                float rad = 42f + 70f * (float)Math.Pow(dd, 1.25);
                int gx = (int)(x / Cell), gy = (int)(y / Cell); bool ok = true;
                for (int i = Math.Max(0, gx - 1); i <= Math.Min(gw - 1, gx + 1) && ok; i++)
                    for (int j = Math.Max(0, gy - 1); j <= Math.Min(gh - 1, gy + 1) && ok; j++)
                        foreach (int k in grid[i, j]) { float dx = pts[k].X - x, dy = pts[k].Y - y; if (dx * dx + dy * dy < rad * rad) { ok = false; break; } }
                if (ok) { grid[gx, gy].Add(pts.Count); pts.Add(new PointF(x, y)); }
            }
            nodes = new List<Nd>();
            foreach (PointF p in pts) nodes.Add(new Nd { X = p.X, Y = p.Y });

            // streets: the Gabriel graph of the points (an edge when no other point lies in the circle on it), which gives the
            // irregular blocks of a real town instead of a grid
            List<Ed> raw = new List<Ed>();
            for (int i = 0; i < pts.Count; i++)
            {
                int gx = (int)(pts[i].X / Cell), gy = (int)(pts[i].Y / Cell);
                for (int ci = Math.Max(0, gx - 2); ci <= Math.Min(gw - 1, gx + 2); ci++)
                    for (int cj = Math.Max(0, gy - 2); cj <= Math.Min(gh - 1, gy + 2); cj++)
                        foreach (int j in grid[ci, cj])
                        {
                            if (j <= i) continue;
                            float dx = pts[j].X - pts[i].X, dy = pts[j].Y - pts[i].Y, d2 = dx * dx + dy * dy;
                            if (d2 > 230f * 230f) continue;
                            float mx = (pts[i].X + pts[j].X) / 2f, my = (pts[i].Y + pts[j].Y) / 2f, rr2 = d2 / 4f - 0.5f;
                            int mgx = (int)(mx / Cell), mgy = (int)(my / Cell); bool empty = true;
                            for (int a = Math.Max(0, mgx - 1); a <= Math.Min(gw - 1, mgx + 1) && empty; a++)
                                for (int b = Math.Max(0, mgy - 1); b <= Math.Min(gh - 1, mgy + 1) && empty; b++)
                                    foreach (int k in grid[a, b])
                                    {
                                        if (k == i || k == j) continue;
                                        float ex = pts[k].X - mx, ey = pts[k].Y - my;
                                        if (ex * ex + ey * ey < rr2) { empty = false; break; }
                                    }
                            if (empty) raw.Add(new Ed { A = i, B = j });
                        }
            }
            List<int>[] adj = new List<int>[nodes.Count];
            for (int i = 0; i < adj.Length; i++) adj[i] = new List<int>();
            for (int e = 0; e < raw.Count; e++)
            {
                Ed ed = raw[e]; ed.L = Dist(nodes[ed.A].X, nodes[ed.A].Y, nodes[ed.B].X, nodes[ed.B].Y);
                adj[ed.A].Add(e); adj[ed.B].Add(e);
            }

            // a few main roads: the shortest way across the town between far apart places
            for (int n = 0; n < 7; n++)
            {
                int s = -1, g = -1;
                for (int tries = 0; tries < 60; tries++)
                {
                    int a = r.Next(nodes.Count), b = r.Next(nodes.Count);
                    if (adj[a].Count == 0 || adj[b].Count == 0) continue;
                    if (Dist(nodes[a].X, nodes[a].Y, nodes[b].X, nodes[b].Y) > 1300f) { s = a; g = b; break; }
                }
                if (s < 0) continue;
                float[] dist = new float[nodes.Count]; int[] prevE = new int[nodes.Count]; bool[] done = new bool[nodes.Count];
                for (int i = 0; i < dist.Length; i++) { dist[i] = 1e9f; prevE[i] = -1; }
                dist[s] = 0;
                for (int it = 0; it < nodes.Count; it++)
                {
                    int u = -1; float bd = 1e9f;
                    for (int i = 0; i < dist.Length; i++) if (!done[i] && dist[i] < bd) { bd = dist[i]; u = i; }
                    if (u < 0 || u == g) break;
                    done[u] = true;
                    foreach (int e in adj[u])
                    {
                        int v = raw[e].A == u ? raw[e].B : raw[e].A;
                        float nd = dist[u] + raw[e].L * (raw[e].Major ? 0.6f : 1f);
                        if (nd < dist[v]) { dist[v] = nd; prevE[v] = e; }
                    }
                }
                int cur = g;
                while (cur != s && prevE[cur] >= 0) { Ed ed = raw[prevE[cur]]; ed.Major = true; cur = ed.A == cur ? ed.B : ed.A; }
            }

            // some streets are left out (dead ends and bigger blocks), never the main roads and never so that a place is cut off
            int[] deg = new int[nodes.Count];
            foreach (Ed ed in raw) { deg[ed.A]++; deg[ed.B]++; }
            foreach (Ed ed in raw)
                if (!ed.Major && r.NextDouble() < 0.24 && deg[ed.A] >= 3 && deg[ed.B] >= 3) { ed.Dead = true; deg[ed.A]--; deg[ed.B]--; }
            edges = new List<Ed>();
            foreach (Ed ed in raw)
            {
                if (ed.Dead) continue;
                Nd a = nodes[ed.A], b = nodes[ed.B];
                ed.Ux = (b.X - a.X) / ed.L; ed.Uy = (b.Y - a.Y) / ed.L;
                ed.X0 = Math.Min(a.X, b.X); ed.X1 = Math.Max(a.X, b.X); ed.Y0 = Math.Min(a.Y, b.Y); ed.Y1 = Math.Max(a.Y, b.Y);
                a.E.Add(edges.Count); b.E.Add(edges.Count); edges.Add(ed);
            }

            // a river across the town, in a lazy bend
            bool vert = r.Next(2) == 0;
            float ph1 = (float)r.NextDouble() * 6.28f, ph2 = (float)r.NextDouble() * 6.28f, slope = ((float)r.NextDouble() - 0.5f) * 0.5f;
            float along = vert ? WH : WW, across = vert ? WW : WH, c0 = across * (0.3f + 0.4f * (float)r.NextDouble());
            List<PointF> rv = new List<PointF>();
            for (float u = -40f; u < along + 80f; u += 50f)
            {
                float v = c0 + (u - along / 2f) * slope + 170f * (float)Math.Sin(u / 540f + ph1) + 70f * (float)Math.Sin(u / 210f + ph2);
                rv.Add(vert ? new PointF(v, u) : new PointF(u, v));
            }
            river = rv.ToArray();

            // parks
            parks = new List<Pk>();
            for (int tries = 0; tries < 80 && parks.Count < 7; tries++)
            {
                float rad = 60f + (float)r.NextDouble() * 90f, x = rad + (float)r.NextDouble() * (WW - 2 * rad), y = rad + (float)r.NextDouble() * (WH - 2 * rad);
                if (DistRiver(x, y) < rad + riverW) continue;
                bool far = true; foreach (Pk o in parks) if (Dist(x, y, o.Cx, o.Cy) < rad + o.R + 40f) far = false;
                if (!far) continue;
                Pk pk = new Pk { Cx = x, Cy = y, R = rad, P = new PointF[18] };
                for (int i = 0; i < 18; i++) { float a = i * 6.2832f / 18f, rr = rad * (0.78f + 0.3f * (float)r.NextDouble()); pk.P[i] = new PointF(x + (float)Math.Cos(a) * rr, y + (float)Math.Sin(a) * rr * 0.8f); }
                parks.Add(pk);
            }

            // buildings along the streets, on both sides, where there is room
            List<int>[,] eg = new List<int>[gw, gh];
            for (int i = 0; i < gw; i++) for (int j = 0; j < gh; j++) eg[i, j] = new List<int>();
            for (int e = 0; e < edges.Count; e++)
            {
                Ed ed = edges[e];
                for (int i = Math.Max(0, (int)((ed.X0 - 30f) / Cell)); i <= Math.Min(gw - 1, (int)((ed.X1 + 30f) / Cell)); i++)
                    for (int j = Math.Max(0, (int)((ed.Y0 - 30f) / Cell)); j <= Math.Min(gh - 1, (int)((ed.Y1 + 30f) / Cell)); j++) eg[i, j].Add(e);
            }
            const float bc = 40f;
            int bgw = (int)(WW / bc) + 1, bgh = (int)(WH / bc) + 1;
            List<int>[,] bg = new List<int>[bgw, bgh];
            for (int i = 0; i < bgw; i++) for (int j = 0; j < bgh; j++) bg[i, j] = new List<int>();
            blds = new List<Bd>();
            for (int e = 0; e < edges.Count; e++)
            {
                Ed ed = edges[e]; Nd a = nodes[ed.A];
                float half = ed.Major ? 5.5f : 3.6f;
                for (int side = -1; side <= 1; side += 2)
                {
                    float s = 5f + (float)r.NextDouble() * 6f;
                    while (s < ed.L - 9f)
                    {
                        float bw = 11f + (float)r.NextDouble() * 17f, bd = 11f + (float)r.NextDouble() * 18f;
                        if (s + bw > ed.L - 5f) break;
                        float off = half + 2.5f + bd / 2f, along2 = s + bw / 2f;
                        float cx = a.X - ed.Uy * side * off + ed.Ux * along2, cy = a.Y + ed.Ux * side * off + ed.Uy * along2;
                        s += bw + (r.NextDouble() < 0.25 ? 2f + (float)r.NextDouble() * 8f : 1.5f);
                        if (r.NextDouble() < 0.1) continue;
                        float reff = (bw + bd) / 4f * 1.15f;
                        if (cx < 6 || cy < 6 || cx > WW - 6 || cy > WH - 6) continue;
                        if (DistRiver(cx, cy) < riverW / 2f + 5f + reff) continue;
                        bool bad = false;
                        foreach (Pk pk in parks) if (Dist(cx, cy, pk.Cx, pk.Cy) < pk.R * 0.85f + reff) { bad = true; break; }
                        if (bad) continue;
                        int gx = Math.Min(gw - 1, (int)(cx / Cell)), gy = Math.Min(gh - 1, (int)(cy / Cell));
                        foreach (int o in eg[gx, gy])
                        {
                            if (o == e) continue;
                            Ed oe = edges[o];
                            if (DistSeg(cx, cy, nodes[oe.A].X, nodes[oe.A].Y, nodes[oe.B].X, nodes[oe.B].Y) < (oe.Major ? 5.5f : 3.6f) + 1.5f + reff) { bad = true; break; }
                        }
                        if (bad) continue;
                        int bx = Math.Min(bgw - 1, (int)(cx / bc)), by = Math.Min(bgh - 1, (int)(cy / bc));
                        for (int i = Math.Max(0, bx - 1); i <= Math.Min(bgw - 1, bx + 1) && !bad; i++)
                            for (int j = Math.Max(0, by - 1); j <= Math.Min(bgh - 1, by + 1) && !bad; j++)
                                foreach (int o in bg[i, j]) if (Dist(cx, cy, blds[o].Cx, blds[o].Cy) < (reff + blds[o].R) * 0.82f) { bad = true; break; }
                        if (bad) continue;
                        float hw = bw / 2f, hd = bd / 2f, ux = ed.Ux, uy = ed.Uy, nx = -ed.Uy * side, ny = ed.Ux * side;
                        Bd b = new Bd { Cx = cx, Cy = cy, R = reff };
                        b.P = new PointF[] { new PointF(cx - ux * hw - nx * hd, cy - uy * hw - ny * hd), new PointF(cx + ux * hw - nx * hd, cy + uy * hw - ny * hd), new PointF(cx + ux * hw + nx * hd, cy + uy * hw + ny * hd), new PointF(cx - ux * hw + nx * hd, cy - uy * hw + ny * hd) };
                        float dc = Math.Min(1f, Dist(cx, cy, mcx, mcy) / maxD);
                        b.Shade = Math.Min(15, r.Next(10) + (int)((1f - dc) * 6f));
                        bg[bx, by].Add(blds.Count); blds.Add(b);
                    }
                }
            }
            shades = new SolidBrush[16];
            for (int i = 0; i < 16; i++) { int c = 24 + i * 2; shades[i] = new SolidBrush(Color.FromArgb(c, c + 7, c + 15)); }
        }

        void Build(int mw, int mh)
        {
            mapW = mw; mapH = mh;
            if (nodes == null) Generate();
            camX = WW * (0.3f + 0.4f * (float)rnd.NextDouble()); camY = WH * (0.3f + 0.4f * (float)rnd.NextDouble()); camZ = 1f;
            moving = false; mode = Mode.Search; sweeps = 1; sel = null; lastOverview = false;
            StartSweep();
            people.Clear();
            for (int i = 0; i < 560; i++) people.Add(NewPerson(false, false));
            for (int i = 0; i < 90; i++) people.Add(NewPerson(true, false));
        }

        // ------------------------------------------------------------------ people on the streets

        Person NewPerson(bool car, bool awayFromView)
        {
            Person p = new Person();
            p.Car = car; p.Sp = car ? 55f + (float)rnd.NextDouble() * 45f : 11f + (float)rnd.NextDouble() * 9f;
            for (int tries = 0; tries < 12; tries++)
            {
                p.E = rnd.Next(edges.Count); Ed ed = edges[p.E];
                p.Dir = rnd.Next(2) == 0 ? 1 : -1; p.S = (float)rnd.NextDouble() * ed.L; p.Side = rnd.Next(2) == 0 ? 1f : -1f;
                Place(p);
                if (!awayFromView || !InView(p.X, p.Y, 60f)) break;
            }
            p.Id = NewId(); p.Name = First[rnd.Next(First.Length)] + " " + Last[rnd.Next(Last.Length)]; p.Age = rnd.Next(18, 83);
            return p;
        }

        void Place(Person p)
        {
            Ed e = edges[p.E]; Nd a = nodes[e.A], b = nodes[e.B];
            float x, y;
            if (p.Dir > 0) { x = a.X + e.Ux * p.S; y = a.Y + e.Uy * p.S; p.Hx = e.Ux; p.Hy = e.Uy; }
            else { x = b.X - e.Ux * p.S; y = b.Y - e.Uy * p.S; p.Hx = -e.Ux; p.Hy = -e.Uy; }
            float half = e.Major ? 5.5f : 3.6f;
            if (p.Car) { float k = half * 0.5f; x += -p.Hy * k; y += p.Hx * k; }                 // keeps to the right
            else { float k = (half + 2.2f) * p.Side; x += -e.Uy * k; y += e.Ux * k; }              // on the pavement
            p.X = x; p.Y = y;
        }

        void Walk(Person p, float dist)
        {
            p.S += dist;
            int guard = 0;
            while (guard++ < 4 && p.S >= edges[p.E].L)
            {
                Ed ed = edges[p.E];
                int at = p.Dir > 0 ? ed.B : ed.A;
                List<int> opt = nodes[at].E;
                int next = p.E;
                if (opt.Count > 1)
                {
                    float tot = 0f;
                    foreach (int o in opt) if (o != p.E) tot += p.Car && edges[o].Major ? 3f : 1f;
                    float pick = (float)rnd.NextDouble() * tot;
                    foreach (int o in opt)
                    {
                        if (o == p.E) continue;
                        pick -= p.Car && edges[o].Major ? 3f : 1f;
                        if (pick <= 0f) { next = o; break; }
                    }
                    if (next == p.E) foreach (int o in opt) if (o != p.E) next = o;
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

        string Sector(float x, float y) { return ((char)('A' + Math.Max(0, Math.Min(6, (int)(x / 400f))))).ToString() + (1 + Math.Max(0, Math.Min(5, (int)(y / 400f)))); }

        // ------------------------------------------------------------------ the camera

        static double Smoother(double u) { u = Math.Max(0.0, Math.Min(1.0, u)); return u * u * u * (u * (u * 6 - 15) + 10); }

        float MinZoom() { return Math.Max(0.62f, Math.Max(mapW / WW, mapH / WH)); }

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
                MoveTo(WW * (0.25f + 0.5f * (float)rnd.NextDouble()), WH * (0.25f + 0.5f * (float)rnd.NextDouble()), MinZoom() + 0.02f + 0.1f * (float)rnd.NextDouble(), 3.6 + rnd.NextDouble() * 1.4);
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
                if (moved > bestMove) { bestMove = moved; bestK = k; bx = tx; by = ty; }
                if (moved > dist * 0.75f) break;
            }
            float[] zs = { 0.9f, 1f, 1f, 1.15f, 1.3f };
            float z = zoomIn ? 1.25f + 0.2f * (float)rnd.NextDouble() : zs[rnd.Next(zs.Length)];
            camNote = (zoomIn ? "MOVING IN  " : "SWEEP  ") + Compass[(int)bestK];
            MoveTo(bx, by, z, 2.6 + bestMove / 150.0);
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
            if (edges == null || edges.Count == 0 || mapW == 0) return;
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
            // people who have been sorted are replaced after a while, out of sight
            if (rnd.NextDouble() < dt * 3.0)
            {
                int i = rnd.Next(people.Count);
                if (people[i].Cls >= 0 && people[i] != sel && !InView(people[i].X, people[i].Y, 80f)) people[i] = NewPerson(people[i].Car, true);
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
            if (edges == null || edges.Count == 0) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.FromArgb(7, 11, 15));
            StringFormat sf = StringFormat.GenericTypographic;
            // header
            using (SolidBrush b = new SolidBrush(Color.FromArgb(120, 255, 160))) g.DrawString("THE MACHINE  //  ANALYSIS", small, b, 6, 4, sf);
            string cam = "CAM 0412  " + DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
            SizeF cs = g.MeasureString(cam, small, 10000, sf);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(150, 172, 192))) g.DrawString(cam, small, b, w - cs.Width - 8, 4, sf);
            using (Pen p = new Pen(Color.FromArgb(60, 90, 120, 110), 1f)) g.DrawLine(p, 0, headH - 2, w, headH - 2);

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
            // the sector grid
            using (Pen gp = new Pen(Color.FromArgb(34, 90, 120, 140), 1f / z))
            {
                gp.DashStyle = DashStyle.Dash;
                for (float gxx = (float)Math.Ceiling(vx0 / 400f) * 400f; gxx <= vx1; gxx += 400f) g.DrawLine(gp, gxx, vy0, gxx, vy1);
                for (float gyy = (float)Math.Ceiling(vy0 / 400f) * 400f; gyy <= vy1; gyy += 400f) g.DrawLine(gp, vx0, gyy, vx1, gyy);
            }
            // water and parks
            using (Pen wp = new Pen(Color.FromArgb(10, 33, 52), riverW))
            {
                wp.StartCap = LineCap.Round; wp.EndCap = LineCap.Round; wp.LineJoin = LineJoin.Round;
                g.DrawCurve(wp, river, 0.5f);
            }
            using (SolidBrush pb = new SolidBrush(Color.FromArgb(14, 36, 30)))
            using (Pen pp = new Pen(Color.FromArgb(40, 70, 52), 1f / z))
                foreach (Pk pk in parks)
                {
                    if (pk.Cx + pk.R < vx0 || pk.Cx - pk.R > vx1 || pk.Cy + pk.R < vy0 || pk.Cy - pk.R > vy1) continue;
                    g.FillClosedCurve(pb, pk.P, FillMode.Winding, 0.4f); g.DrawClosedCurve(pp, pk.P, 0.4f, FillMode.Winding);
                }
            // buildings
            foreach (Bd b in blds)
            {
                if (b.Cx + b.R < vx0 || b.Cx - b.R > vx1 || b.Cy + b.R < vy0 || b.Cy - b.R > vy1) continue;
                g.FillPolygon(shades[b.Shade], b.P);
            }
            // streets: dark edges first, then the surface, main roads on top
            List<Ed> seen = new List<Ed>();
            foreach (Ed e in edges) if (!(e.X1 + 8 < vx0 || e.X0 - 8 > vx1 || e.Y1 + 8 < vy0 || e.Y0 - 8 > vy1)) seen.Add(e);
            using (Pen c1 = new Pen(Color.FromArgb(9, 14, 19), 8.2f)) using (Pen c2 = new Pen(Color.FromArgb(9, 14, 19), 12.2f))
            using (Pen f1 = new Pen(Color.FromArgb(33, 44, 55), 6f)) using (Pen f2 = new Pen(Color.FromArgb(58, 76, 94), 9.6f))
            {
                Pen[] all = { c1, c2, f1, f2 };
                foreach (Pen p in all) { p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; }
                foreach (Ed e in seen) g.DrawLine(e.Major ? c2 : c1, nodes[e.A].X, nodes[e.A].Y, nodes[e.B].X, nodes[e.B].Y);
                foreach (Ed e in seen) if (!e.Major) g.DrawLine(f1, nodes[e.A].X, nodes[e.A].Y, nodes[e.B].X, nodes[e.B].Y);
                foreach (Ed e in seen) if (e.Major) g.DrawLine(f2, nodes[e.A].X, nodes[e.A].Y, nodes[e.B].X, nodes[e.B].Y);
            }
            g.Restore(wst);

            // sector names
            using (SolidBrush b = new SolidBrush(Color.FromArgb(90, 130, 160, 180)))
                for (int i = 0; i < 7; i++)
                    for (int j = 0; j < 6; j++)
                    {
                        float sx = (i * 400f - camX) * z + mw / 2f + 4f, sy = (j * 400f - camY) * z + mh / 2f + 3f;
                        if (sx > -30 && sy > -20 && sx < mw - 20 && sy < mh - 14) g.DrawString(((char)('A' + i)).ToString() + (j + 1), small, b, sx, sy, sf);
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
    }
}
