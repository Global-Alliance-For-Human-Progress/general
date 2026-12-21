// The city seen from above (a real one: New York) with the people and cars moving along its real streets, and the Machine
// at work over it: surveying the whole city, analysing candidates, finding the target, breaking into their phone, pulling
// back out and starting again somewhere else.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;

namespace HackerLock
{
    // someone on foot or in a car, on one of the streets
    class Walker
    {
        public int E;                  // the street (an edge of the network)
        public bool Fwd;               // going from its A end to its B end
        public float T, V, Slow = 1f;  // metres travelled along it, how fast it wants to go, and how much the one in front holds it back (0 to 1)
        public bool Car;
        public float CX, CY;           // the middle of the street where it is (map pixels)
        public float X, Y, Hx = 1f, Hy;
        public string Num = "", Name = "";
        public int Cls;                // 0 irrelevant, 1 relevant, 2 threat
        public bool Seen;              // the Machine has classified this number
        public int Id;
        public float StopT;
    }

    // the camera over the city, the people and cars on its streets, and what the Machine does
    class CityScene : Scene
    {
        readonly SaverForm f;
        readonly CityMap map;
        readonly DateTime start = DateTime.UtcNow;
        readonly Random rnd = new Random(Guid.NewGuid().GetHashCode());
        readonly List<Walker> walkers = new List<Walker>();
        readonly Dictionary<long, List<Walker>> lanes = new Dictionary<long, List<Walker>>();
        readonly Dictionary<int, List<Walker>> junctions = new Dictionary<int, List<Walker>>();
        readonly List<PointF> trail = new List<PointF>();
        const int Count = 2600;
        float cx = CityMap.MW / 2f, cy = CityMap.MH / 2f, zoom = 0.5f;
        DateTime last = DateTime.UtcNow, nextTrail = DateTime.UtcNow;
        double age;
        float vx0, vy0, vw, vh;        // the part of the map on the screen
        // what the Machine is doing: 0 surveying the whole city, 1 and 2 analysing a candidate that turns out not to be the one,
        // 3 the target is found, 4 breaking into their phone, 5 pulling back out; then it starts again somewhere else
        int stage = -1;
        double stageT0;
        float tx, ty, tz = 0.5f;       // where the camera is going
        float logz = (float)Math.Log(0.5);
        readonly PointF[] cand = new PointF[3];
        Walker subject, probe;
        float probeScore, probeFinal;
        string[] hackText = new string[0]; float[] hackAt = new float[0];
        readonly List<string> hackShown = new List<string>();
        int hackNext;
        float hackP;
        const double DSurvey = 8.0, DCand = 8.5, DFound = 4.0, DHack = 24.0, DOut = 5.0;
        // the live charts on the side
        readonly float[] chPeople = new float[90], chRate = new float[90], chMatch = new float[90], chNet = new float[90];
        double nextChart;

        static CityMap shared;
        static readonly object gate = new object();

        // the city, made once for every display
        public static CityMap Ensure()
        {
            lock (gate) { if (shared == null) { shared = new CityMap(); shared.BuildAsync(); } return shared; }
        }

        public CityScene(SaverForm form)
        {
            f = form;
            map = Ensure();
        }

        static float Smooth(float x) { x = Math.Max(0f, Math.Min(1f, x)); return x * x * (3f - 2f * x); }

        string Where(Walker w)
        {
            int col = Math.Max(0, Math.Min(7, (int)(w.CX / (CityMap.MW / 8f)))), row = Math.Max(0, Math.Min(5, (int)(w.CY / (CityMap.MH / 6f))));
            return "SECTOR " + (char)('A' + col) + (row + 1);
        }

        // ------------------------------------------------------------------ the people and cars

        // where a walker is, from the street it is on: people on the pavement and cars in their lane, each on the right of the way they go
        void Place(Walker w)
        {
            RoadNet net = map.Net;
            NetEdge e = net.E[w.E];
            float t = w.Fwd ? w.T : e.Len - w.T;
            float wx = net.NX[e.A] + e.Dx * t, wy = net.NY[e.A] + e.Dy * t;
            float dx = w.Fwd ? e.Dx : -e.Dx, dy = w.Fwd ? e.Dy : -e.Dy;
            float rx = dy, ry = -dx;
            float off = w.Car ? Math.Max(1.2f, e.Width * 0.26f) : (e.Cls <= 5 ? e.Width / 2f + 1.4f : 0.9f);
            w.CX = map.Px(wx); w.CY = map.Py(wy);
            w.X = map.Px(wx + rx * off); w.Y = map.Py(wy + ry * off);
            w.Hx = dx; w.Hy = -dy;
        }

        // a new walker on a street near a place (map pixels)
        bool Spawn(Walker w, float nearX, float nearY, float spread, bool checkCrowd)
        {
            RoadNet net = map.Net;
            for (int tries = 0; tries < 12; tries++)
            {
                float px = nearX + ((float)rnd.NextDouble() * 2f - 1f) * spread, py = nearY + ((float)rnd.NextDouble() * 2f - 1f) * spread * 0.7f;
                if (px < 0 || py < 0 || px >= CityMap.MW || py >= CityMap.MH) continue;
                float x = px / map.S - map.City.HalfW, y = map.City.HalfH - py / map.S;
                bool car = rnd.NextDouble() < 0.3;
                float along, dist;
                int ei = net.Nearest(x, y, car, out along, out dist);
                if (ei < 0 || dist > 60f) continue;
                NetEdge e = net.E[ei];
                w.E = ei; w.Car = car; w.Fwd = rnd.Next(2) == 0;
                w.T = w.Fwd ? along : e.Len - along;
                float baseV = car ? (e.Cls <= 1 ? 11f : e.Cls == 2 ? 10f : e.Cls == 3 ? 9f : 8f) : 1.15f;
                w.V = baseV * (car ? 0.8f + 0.4f * (float)rnd.NextDouble() : 1f + 0.45f * (float)rnd.NextDouble());
                w.Slow = 1f;
                Place(w);
                if (checkCrowd)
                {
                    bool crowded = false;
                    float rr = (car ? 6f : 1f) * map.S; rr *= rr;
                    foreach (Walker o in walkers)
                    {
                        if (o == w) continue;
                        float ox = o.X - w.X, oy = o.Y - w.Y;
                        if (ox * ox + oy * oy < ((w.Car || o.Car) ? rr : 0.7f * map.S * 0.7f * map.S)) { crowded = true; break; }
                    }
                    if (crowded) continue;
                }
                w.Num = Intel.NewNumber(); w.Name = Intel.NewName(); w.Cls = Intel.NewClass(); w.Seen = false; w.Id = rnd.Next(); w.StopT = 0f;
                return true;
            }
            return false;
        }

        // the next street at a junction: mostly straight on, now and then a turn
        int ChooseNext(int node, int from, bool car, float hx, float hy)
        {
            RoadNet net = map.Net;
            int[] at = net.At[node];
            float total = 0f; int pick = -1;
            float[] wgt = new float[at.Length];
            for (int i = 0; i < at.Length; i++)
            {
                NetEdge e = net.E[at[i]];
                if (at[i] == from || (car && !e.CarOk)) continue;
                float ox = e.A == node ? e.Dx : -e.Dx, oy = e.A == node ? e.Dy : -e.Dy, dot = ox * hx + oy * hy;
                wgt[i] = dot > 0.8f ? 4f : dot > -0.3f ? 1.2f : 0.3f;
                total += wgt[i];
            }
            if (total <= 0f) return -1;
            float r = (float)rnd.NextDouble() * total;
            for (int i = 0; i < at.Length; i++) { if (wgt[i] <= 0f) continue; r -= wgt[i]; if (r <= 0f) { pick = at[i]; break; } }
            if (pick < 0) for (int i = at.Length - 1; i >= 0; i--) if (wgt[i] > 0f) { pick = at[i]; break; }
            return pick;
        }

        void Move(Walker w, float dt)
        {
            RoadNet net = map.Net;
            NetEdge e = net.E[w.E];
            w.T += w.V * w.Slow * dt;
            for (int guard = 0; guard < 4 && w.T >= e.Len; guard++)
            {
                float over = w.T - e.Len;
                int node = w.Fwd ? e.B : e.A;
                float hx = w.Fwd ? e.Dx : -e.Dx, hy = w.Fwd ? e.Dy : -e.Dy;
                int ni = ChooseNext(node, w.E, w.Car, hx, hy);
                if (ni < 0) { w.Fwd = !w.Fwd; w.T = over; }                       // a dead end: turn round
                else { w.E = ni; e = net.E[ni]; w.Fwd = e.A == node; w.T = over; }
            }
            Place(w);
        }

        static long LaneKey(int e, bool fwd, bool car) { return ((long)e << 2) | (fwd ? 2L : 0L) | (car ? 1L : 0L); }

        // each one keeps its distance from the one in front in the same lane of the same street, and stops if it has to
        void KeepApart()
        {
            foreach (List<Walker> l in lanes.Values) l.Clear();
            foreach (Walker w in walkers)
            {
                long key = LaneKey(w.E, w.Fwd, w.Car);
                List<Walker> l;
                if (!lanes.TryGetValue(key, out l)) { l = new List<Walker>(); lanes[key] = l; }
                l.Add(w);
                w.Slow = 1f;
            }
            foreach (List<Walker> l in lanes.Values)
            {
                if (l.Count < 2) continue;
                l.Sort(delegate (Walker a, Walker b) { return b.T.CompareTo(a.T); });     // the one furthest along first
                for (int i = 1; i < l.Count; i++)
                {
                    Walker w = l[i], lead = l[i - 1];
                    float gap = lead.T - w.T, min = w.Car ? 7.5f : 0.9f;
                    w.Slow = gap < min ? 0f : Math.Min(1f, (gap - min) / (min * 1.6f));
                }
            }
        }

        // the traffic lights and the give way at junctions without them
        void Signals()
        {
            RoadNet net = map.Net;
            foreach (List<Walker> l in junctions.Values) l.Clear();
            foreach (Walker w in walkers)
            {
                NetEdge e = net.E[w.E];
                float rem = e.Len - w.T;
                int node = w.Fwd ? e.B : e.A;
                if (net.Signal[node])
                {
                    int ls = net.Light(node, w.Fwd ? e.GroupB : e.GroupA, age);
                    if (ls == 0) continue;
                    if (w.Car) { if (rem < 16f && (ls == 2 || rem > 6f)) w.Slow = Math.Min(w.Slow, rem > 4f ? (rem - 4f) / 12f : 0f); }
                    else if (rem < 2.2f && rem > 0.3f) w.Slow = Math.Min(w.Slow, (rem - 0.3f) / 1.9f < 0.15f ? 0f : (rem - 0.3f) / 1.9f);
                }
                else if (w.Car && rem < 12f && net.At[node].Length >= 3)
                {
                    List<Walker> l;
                    if (!junctions.TryGetValue(node, out l)) { l = new List<Walker>(); junctions[node] = l; }
                    l.Add(w);
                }
            }
            foreach (List<Walker> l in junctions.Values)
            {
                if (l.Count < 2) continue;
                foreach (Walker a in l)
                {
                    float ra = net.E[a.E].Len - a.T;
                    foreach (Walker o in l)
                    {
                        if (a == o || a.E == o.E) continue;
                        float ro = net.E[o.E].Len - o.T;
                        if (ro < ra - 0.5f || (Math.Abs(ro - ra) <= 0.5f && o.Id < a.Id)) { if (a.StopT < 8f) a.Slow = 0f; break; }
                    }
                }
            }
        }

        // ------------------------------------------------------------------ what the Machine does

        // everybody near a place is given a place near it (while the camera is too far out to show them)
        void Repopulate(float x, float y, float spread)
        {
            foreach (Walker w in walkers) Spawn(w, x, y, spread, false);
        }

        Walker NearestPerson(float x, float y)
        {
            Walker best = null; float bd = float.MaxValue;
            foreach (Walker w in walkers) { if (w.Car) continue; float dx = w.X - x, dy = w.Y - y, d = dx * dx + dy * dy; if (d < bd) { bd = d; best = w; } }
            return best;
        }

        void EnterStage(int next)
        {
            stage = next; stageT0 = age;
            Intel.Phase = new string[] { "SURVEYING THE CITY", "ANALYSING A CANDIDATE", "ANALYSING A CANDIDATE", "TARGET FOUND", "BREAKING INTO THE PHONE", "ACCESS COMPLETE" }[next];
            if (next == 0)
            {
                subject = null; probe = null; Intel.Tracking = false; trail.Clear();
                // three places that need a look, a good way apart
                int got = 0;
                for (int tries = 0; tries < 400 && got < 3; tries++)
                {
                    Walker tmp = new Walker();
                    if (!Spawn(tmp, 500f + (float)rnd.NextDouble() * (CityMap.MW - 1000f), 500f + (float)rnd.NextDouble() * (CityMap.MH - 1000f), 10f, false)) continue;
                    bool ok = true;
                    for (int i = 0; i < got; i++) { float dx = cand[i].X - tmp.CX, dy = cand[i].Y - tmp.CY; if (dx * dx + dy * dy < 1100f * 1100f) ok = false; }
                    if (ok) cand[got++] = new PointF(tmp.CX, tmp.CY);
                }
                while (got < 3) { cand[got] = new PointF(CityMap.MW * (0.3f + 0.2f * got), CityMap.MH * (0.35f + 0.15f * got)); got++; }
            }
            else if (next == 1 || next == 2) { Repopulate(cand[next - 1].X, cand[next - 1].Y, 1300f); probe = null; probeScore = 0f; probeFinal = 0.18f + (float)rnd.NextDouble() * 0.3f; }
            else if (next == 3)
            {
                Repopulate(cand[2].X, cand[2].Y, 1300f);
                subject = NearestPerson(cand[2].X, cand[2].Y);
                if (subject != null)
                {
                    subject.Cls = rnd.Next(100) < 70 ? 1 : 2; subject.Seen = true;
                    Intel.Report(subject.Num, subject.Name, Where(subject), subject.Cls);
                    Intel.Tracking = true; Intel.SubNumber = subject.Num; Intel.SubName = subject.Name; Intel.SubClass = subject.Cls; Intel.SubSince = DataScene.Now();
                    trail.Clear(); trail.Add(new PointF(subject.X, subject.Y));
                }
                MakeHack();
            }
        }

        void MakeHack()
        {
            CultureInfo ci = CultureInfo.InvariantCulture;
            string imei = ""; for (int i = 0; i < 15; i++) imei += rnd.Next(10);
            string[] t = {
                "[*] TARGET " + (subject != null ? subject.Num : "?"), "[*] LOCATING THE PHONE ON CELL TOWER " + rnd.Next(1000, 9999), "[+] PHONE FOUND  IMEI " + imei,
                "[*] SENDING A SILENT MESSAGE", "[+] HANDSHAKE ESTABLISHED", "[*] EXPLOIT 3 OF 12", "[-] REFUSED, TRYING ANOTHER WAY", "[*] EXPLOIT 7 OF 12",
                "[+] SANDBOX ESCAPED", "[+] ROOT ACCESS", "[*] COPYING CONTACTS", "[+] CONTACTS  " + rnd.Next(140, 420), "[+] MESSAGES  " + rnd.Next(2000, 9000).ToString("N0", ci),
                "[+] LOCATION HISTORY  90 DAYS", "[+] MICROPHONE ON", "[+] TARGET COMPROMISED" };
            float[] at = { 0f, 0.04f, 0.10f, 0.16f, 0.22f, 0.28f, 0.36f, 0.44f, 0.52f, 0.60f, 0.66f, 0.72f, 0.78f, 0.84f, 0.90f, 0.96f };
            hackText = t; hackAt = at; hackNext = 0; hackP = 0f; hackShown.Clear(); Intel.HackLines.Clear(); Intel.HackProgress = 0f;
        }

        public override void Step()
        {
            DateTime now = DateTime.UtcNow;
            float dt = (float)Math.Min(0.1, (now - last).TotalSeconds);
            last = now;
            age = (now - start).TotalSeconds;
            Intel.Tick();
            if (map.Img == null) { cx = CityMap.MW / 2f; cy = CityMap.MH / 2f; zoom = 0.5f; logz = (float)Math.Log(0.5); return; }
            if (stage < 0) { cx = CityMap.MW / 2f; cy = CityMap.MH / 2f; logz = (float)Math.Log(0.5); EnterStage(0); }

            double st = age - stageT0;
            float zoomWide = 0.5f;
            switch (stage)
            {
                case 0:
                    tx = CityMap.MW / 2f + 500f * (float)Math.Sin(age * 0.05); ty = CityMap.MH / 2f + 300f * (float)Math.Cos(age * 0.04); tz = zoomWide;
                    if (st > DSurvey) EnterStage(1);
                    break;
                case 1:
                case 2:
                    {
                        PointF c = cand[stage - 1];
                        tx = c.X; ty = c.Y; tz = st < 0.9 || st > DCand - 1.6 ? zoomWide : 1.7f;
                        if (probe == null && st > 2.4) probe = NearestPerson(c.X, c.Y);
                        probeScore = (float)Math.Max(0.0, Math.Min(1.0, (st - 3.0) / 3.3)) * probeFinal;
                        if (st > DCand) EnterStage(stage + 1);
                    }
                    break;
                case 3:
                    if (subject != null) { tx = subject.X; ty = subject.Y; }
                    tz = st < 0.8 ? zoomWide : 2.6f;
                    if (st > DFound) EnterStage(4);
                    break;
                case 4:
                    if (subject != null) { tx = subject.X; ty = subject.Y; }
                    tz = 2.6f;
                    hackP = (float)Math.Min(1.0, st / DHack);
                    while (hackNext < hackText.Length && hackP >= hackAt[hackNext])
                    {
                        hackShown.Add(hackText[hackNext]); Intel.HackLines.Add(hackText[hackNext]);
                        if (Intel.HackLines.Count > 14) Intel.HackLines.RemoveAt(0);
                        if (hackShown.Count > 22) hackShown.RemoveAt(0);
                        hackNext++;
                    }
                    Intel.HackProgress = hackP > 0.36f && hackP < 0.5f ? 0.34f : hackP;
                    if (st > DHack) EnterStage(5);
                    break;
                case 5:
                    tx = CityMap.MW / 2f; ty = CityMap.MH / 2f; tz = zoomWide;
                    if (st > DOut) EnterStage(0);
                    break;
            }
            // the camera glides to where it is told: position and zoom each ease in and out
            float kp = (stage == 4 || stage == 3) && tz > 2f ? 5f : 1.5f;
            cx += (tx - cx) * (1f - (float)Math.Exp(-kp * dt)); cy += (ty - cy) * (1f - (float)Math.Exp(-kp * dt));
            logz += ((float)Math.Log(tz) - logz) * (1f - (float)Math.Exp(-1.7f * dt));
            zoom = (float)Math.Exp(logz);
            if (subject != null && stage >= 3 && now >= nextTrail) { nextTrail = now.AddMilliseconds(250); trail.Add(new PointF(subject.X, subject.Y)); if (trail.Count > 90) trail.RemoveAt(0); }
            if (subject != null) { Intel.SubSpeed = subject.V * subject.Slow; Intel.SubWhere = Where(subject); }

            // the people and cars: the ones that have fallen far behind are given a new place near the camera
            float spread = Math.Max(f.W, f.H) / Math.Max(zoom, 1f) * 0.95f;
            int budget = 60;
            while (walkers.Count < Count && budget-- > 0)
            {
                Walker w = new Walker();
                if (Spawn(w, cx, cy, spread, true)) walkers.Add(w);
            }
            KeepApart();
            Signals();
            for (int i = 0; i < walkers.Count; i++)
            {
                Walker w = walkers[i];
                w.StopT = w.Slow < 0.05f ? w.StopT + dt : 0f;
                Move(w, dt);
                float dx = w.X - cx, dy = w.Y - cy;
                if (w != subject && w != probe && zoom > 1f && (dx * dx + dy * dy > spread * spread * 1.6f) && budget-- > 0) Spawn(w, cx, cy, spread, true);
            }
            // the charts on the side, a new point every half second
            if (age >= nextChart)
            {
                nextChart = age + 0.5;
                Push(chPeople, Intel.PeopleInView + Intel.CarsInView);
                Push(chRate, Intel.PerSecond[Intel.PerSecond.Length - 1] + (float)rnd.NextDouble() * 2f);
                Push(chMatch, stage == 4 ? 60f + hackP * 38f + (float)rnd.NextDouble() * 2f : (stage == 1 || stage == 2) ? 10f + probeScore * 100f + (float)rnd.NextDouble() * 4f : 8f + (float)rnd.NextDouble() * 12f);
                Push(chNet, 30f + 25f * (float)Math.Sin(age * 0.7) + (float)rnd.NextDouble() * 20f + (stage == 4 ? 30f : 0f));
            }
        }

        static void Push(float[] a, float v) { for (int i = 0; i + 1 < a.Length; i++) a[i] = a[i + 1]; a[a.Length - 1] = v; }

        // ------------------------------------------------------------------ drawing

        static void Brackets(Graphics g, Pen p, float x, float y, float h)
        {
            float k = Math.Max(2.5f, h * 0.5f);
            g.DrawLines(p, new PointF[] { new PointF(x - h, y - h + k), new PointF(x - h, y - h), new PointF(x - h + k, y - h) });
            g.DrawLines(p, new PointF[] { new PointF(x + h - k, y - h), new PointF(x + h, y - h), new PointF(x + h, y - h + k) });
            g.DrawLines(p, new PointF[] { new PointF(x - h, y + h - k), new PointF(x - h, y + h), new PointF(x - h + k, y + h) });
            g.DrawLines(p, new PointF[] { new PointF(x + h - k, y + h), new PointF(x + h, y + h), new PointF(x + h, y + h - k) });
        }

        static Color ClassColor(int c) { return c == 2 ? Pal.Red : c == 1 ? Pal.Yellow : Pal.Pale; }

        PointF ToScreen(float x, float y) { return new PointF((x - vx0) * zoom, (y - vy0) * zoom); }

        // the traffic lights: a dot on each street that comes into a junction with lights, in the colour its cars see
        void DrawLights(Graphics g)
        {
            RoadNet net = map.Net;
            float rad = Math.Max(1.5f, 1.4f * zoom);
            Color[] lc = { Color.FromArgb(60, 255, 110), Color.FromArgb(255, 190, 40), Color.FromArgb(255, 60, 50) };
            foreach (int n in net.SignalNodes)
            {
                float mx = map.Px(net.NX[n]), my = map.Py(net.NY[n]);
                if (mx < vx0 - 20f || mx > vx0 + vw + 20f || my < vy0 - 20f || my > vy0 + vh + 20f) continue;
                foreach (int ei in net.At[n])
                {
                    NetEdge e = net.E[ei];
                    if (!e.CarOk) continue;
                    bool atA = e.A == n;
                    float ox = atA ? e.Dx : -e.Dx, oy = atA ? e.Dy : -e.Dy;
                    float off = Math.Max(1.2f, e.Width * 0.26f);
                    // the stop line, a few metres out along the street and on the side the cars come in
                    float px = net.NX[n] + ox * 5.5f + oy * off * -1f, py = net.NY[n] + oy * 5.5f + ox * off;
                    PointF p = ToScreen(map.Px(px), map.Py(py));
                    int ls = net.Light(n, atA ? e.GroupA : e.GroupB, age);
                    using (SolidBrush b = new SolidBrush(lc[ls])) g.FillEllipse(b, p.X - rad, p.Y - rad, rad * 2f, rad * 2f);
                }
            }
        }

        // a banner at the top: what the Machine is doing now
        void DrawBanner(Graphics g, Look look, string l1, string l2, Color col)
        {
            float x0 = 640f, x1 = f.W - 480f, w = Math.Min(x1 - x0, 760f), x = (x0 + x1) / 2f - w / 2f, y = 36f;
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(185, 0, 10, 16))) g.FillRectangle(bg, x, y, w, 66f);
            using (Pen e = new Pen(Color.FromArgb(220, col), 1.4f)) g.DrawRectangle(e, x, y, w, 66f);
            using (SolidBrush b = new SolidBrush(col)) g.FillRectangle(b, x, y, 5f, 66f);
            using (SolidBrush b = new SolidBrush(col)) g.DrawString(l1, look.Mid, b, x + 18f, y + 8f);
            using (SolidBrush b = new SolidBrush(Pal.Pale)) g.DrawString(l2, look.Small, b, x + 18f, y + 38f);
        }

        // a small scrolling chart
        void DrawChart(Graphics g, Look look, RectangleF r, float[] v, string title, string unit, Color col, float floor)
        {
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(150, 0, 10, 16))) g.FillRectangle(bg, r);
            using (Pen e = new Pen(Color.FromArgb(120, col), 1f)) g.DrawRectangle(e, r.X, r.Y, r.Width, r.Height);
            float max = floor; foreach (float x in v) max = Math.Max(max, x);
            PointF[] pts = new PointF[v.Length + 2];
            for (int i = 0; i < v.Length; i++) pts[i] = new PointF(r.X + 6f + (r.Width - 12f) * i / (v.Length - 1), r.Bottom - 6f - (r.Height - 26f) * Math.Max(0f, v[i]) / max);
            pts[v.Length] = new PointF(r.Right - 6f, r.Bottom - 6f); pts[v.Length + 1] = new PointF(r.X + 6f, r.Bottom - 6f);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(60, col))) g.FillPolygon(b, pts);
            PointF[] line = new PointF[v.Length]; Array.Copy(pts, line, v.Length);
            using (Pen p = new Pen(col, 1.6f)) g.DrawLines(p, line);
            using (SolidBrush b = new SolidBrush(Pal.Muted)) g.DrawString(title, look.Tiny, b, r.X + 8f, r.Y + 4f);
            using (SolidBrush b = new SolidBrush(col)) g.DrawString(((int)v[v.Length - 1]).ToString("N0", CultureInfo.InvariantCulture) + unit, look.Tiny, b, r.Right - 80f, r.Y + 4f);
        }

        public override void Draw(Graphics g)
        {
            g.Clear(Color.Black);
            Bitmap img = map.Img;
            if (img == null || map.Net == null) { DrawWaiting(g); return; }
            vw = f.W / zoom; vh = f.H / zoom;
            vx0 = Math.Max(0f, Math.Min(CityMap.MW - vw, cx - vw / 2f)); vy0 = Math.Max(0f, Math.Min(CityMap.MH - vh, cy - vh / 2f));
            GraphicsState st0 = g.Save();
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.SmoothingMode = SmoothingMode.None;
            g.CompositingMode = CompositingMode.SourceCopy;
            g.DrawImage(img, new RectangleF(0, 0, f.W, f.H), new RectangleF(vx0, vy0, vw, vh), GraphicsUnit.Pixel);
            g.Restore(st0);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float sc = zoom;
            Look look = f.Look;
            double st = age - stageT0;

            if (sc >= 0.95f) DrawLights(g);

            // where the one being followed has been
            if (subject != null && trail.Count > 1 && stage >= 3)
            {
                PointF[] tp = new PointF[trail.Count];
                for (int i = 0; i < tp.Length; i++) tp[i] = ToScreen(trail[i].X, trail[i].Y);
                using (Pen tr = new Pen(Color.FromArgb(150, ClassColor(subject.Cls)), 1.6f)) g.DrawLines(tr, tp);
            }

            // the people and cars, and the box the Machine puts round each (not from far out, where they would be specks)
            int people = 0, cars = 0;
            List<Walker> labelled = new List<Walker>();
            if (sc >= 0.95f)
            {
                using (SolidBrush person = new SolidBrush(Color.FromArgb(235, 232, 240, 255)))
                using (SolidBrush carB = new SolidBrush(Color.FromArgb(235, 255, 214, 120)))
                using (Pen irr = new Pen(Color.FromArgb(120, 222, 228, 234), 1f))
                using (Pen rel = new Pen(Color.FromArgb(230, 255, 206, 40), 1.4f))
                using (Pen thr = new Pen(Color.FromArgb(240, 235, 58, 58), 1.6f))
                    foreach (Walker w in walkers)
                    {
                        float sx = (w.X - vx0) * sc, sy = (w.Y - vy0) * sc;
                        if (sx < -10f || sy < -10f || sx > f.W + 10f || sy > f.H + 10f) continue;
                        if (w.Car) cars++; else people++;
                        if (!w.Seen) { w.Seen = true; Intel.Report(w.Num, w.Name, Where(w), w.Cls); }
                        if (!w.Car) g.FillEllipse(person, sx - 1.8f, sy - 1.8f, 3.6f, 3.6f);
                        else
                        {
                            float hl = 3.4f * sc + 1.5f, hw = 1.2f * sc + 0.4f;
                            PointF[] q = { new PointF(sx - w.Hx * hl - w.Hy * hw, sy - w.Hy * hl + w.Hx * hw), new PointF(sx + w.Hx * hl - w.Hy * hw, sy + w.Hy * hl + w.Hx * hw), new PointF(sx + w.Hx * hl + w.Hy * hw, sy + w.Hy * hl - w.Hx * hw), new PointF(sx - w.Hx * hl + w.Hy * hw, sy - w.Hy * hl - w.Hx * hw) };
                            g.FillPolygon(carB, q);
                        }
                        if (w == subject || w == probe) continue;
                        float h = (w.Car ? 8.5f : 6f) * Math.Min(2.2f, 0.7f + 0.55f * sc);
                        Brackets(g, w.Cls == 2 ? thr : w.Cls == 1 ? rel : irr, sx, sy, h);
                        if (w.Cls > 0 && labelled.Count < 7) labelled.Add(w);
                    }
                Intel.PeopleInView = people; Intel.CarsInView = cars;
            }
            using (SolidBrush plate = new SolidBrush(Color.FromArgb(140, 0, 0, 0)))
                foreach (Walker w in labelled)
                {
                    float sx = (w.X - vx0) * sc, sy = (w.Y - vy0) * sc;
                    string t = w.Num + "  " + Intel.ClassName[w.Cls];
                    SizeF sz = g.MeasureString(t, look.Tiny);
                    g.FillRectangle(plate, sx + 10f, sy - 18f, sz.Width, 14f);
                    using (SolidBrush b = new SolidBrush(ClassColor(w.Cls))) g.DrawString(t, look.Tiny, b, sx + 10f, sy - 19f);
                }

            switch (stage)
            {
                case 0: DrawSurvey(g, look, st); break;
                case 1:
                case 2: DrawProbe(g, look, st); break;
                case 3:
                case 4:
                case 5: DrawTarget(g, look, st); break;
            }
            // what display 2 shows of this: where everybody is, and where the camera is
            int dn = 0;
            foreach (Walker w in walkers) { if (dn >= Intel.DotX.Length) break; Intel.DotX[dn] = w.X; Intel.DotY[dn] = w.Y; Intel.DotK[dn] = (byte)((w.Car ? 4 : 0) + w.Cls); dn++; }
            Intel.DotN = dn; Intel.CamX = vx0; Intel.CamY = vy0; Intel.CamW = vw; Intel.CamH = vh;
            Intel.SubX = subject != null && stage >= 3 ? subject.X : -1f; Intel.SubY = subject != null ? subject.Y : -1f;
            // the live charts, bottom right
            float cw = 300f, ch = 82f, cxr = f.W - cw - 36f, cyb = f.H - 36f - ch;
            DrawChart(g, look, new RectangleF(cxr, cyb, cw, ch), chNet, "NETWORK TRAFFIC  GB/S", "", Pal.Blue, 100f);
            DrawChart(g, look, new RectangleF(cxr, cyb - ch - 8f, cw, ch), chMatch, "MATCH CONFIDENCE  %", "", Pal.Yellow, 100f);
            DrawChart(g, look, new RectangleF(cxr, cyb - 2 * (ch + 8f), cw, ch), chRate, "NUMBERS CLASSIFIED / S", "", Pal.Green, 10f);
            DrawChart(g, look, new RectangleF(cxr, cyb - 3 * (ch + 8f), cw, ch), chPeople, "PEOPLE AND CARS IN VIEW", "", Pal.Pale, 50f);
        }

        // before the city is ready
        void DrawWaiting(Graphics g)
        {
            Look look = f.Look;
            string t = "READING THE CITY" + new string('.', (int)(age * 3) % 4);
            using (SolidBrush b = new SolidBrush(Pal.Green)) g.DrawString(t, look.Mid, b, f.W / 2f - 130f, f.H / 2f);
        }

        // the whole city from far out: a sweep, and the places that need a look turning up one by one
        void DrawSurvey(Graphics g, Look look, double st)
        {
            float w = f.W, h = f.H;
            PointF c = new PointF(w / 2f, h / 2f);
            float ang = (float)(age * 1.2);
            float rmax = (float)Math.Sqrt(w * w + h * h) / 2f;
            using (Pen ring = new Pen(Color.FromArgb(50, 90, 230, 255), 1f))
                for (int i = 1; i <= 5; i++) g.DrawEllipse(ring, c.X - rmax * i / 5f, c.Y - rmax * i / 5f, rmax * 2f * i / 5f, rmax * 2f * i / 5f);
            for (int k = 0; k < 22; k++)
            {
                float a = ang - k * 0.035f;
                using (Pen p = new Pen(Color.FromArgb(Math.Max(0, 120 - k * 5), 90, 230, 255), 2f)) g.DrawLine(p, c.X, c.Y, c.X + (float)Math.Cos(a) * rmax, c.Y + (float)Math.Sin(a) * rmax);
            }
            for (int i = 0; i < 3; i++)
            {
                double born = 2.0 + i * 1.7;
                if (st < born) continue;
                PointF p = ToScreen(cand[i].X, cand[i].Y);
                float a = Math.Min(1f, (float)((st - born) / 0.6));
                float r = 16f + (float)((st - born) * 22.0 % 30.0);
                using (Pen e = new Pen(Color.FromArgb((int)(220 * a), Pal.Yellow), 2f)) { g.DrawEllipse(e, p.X - 14f, p.Y - 14f, 28f, 28f); }
                using (Pen e = new Pen(Color.FromArgb((int)(110 * a * (1f - (r - 16f) / 30f)), Pal.Yellow), 1.4f)) g.DrawEllipse(e, p.X - r, p.Y - r, r * 2f, r * 2f);
                using (SolidBrush plate = new SolidBrush(Color.FromArgb((int)(170 * a), 0, 0, 0))) g.FillRectangle(plate, p.X + 18f, p.Y - 10f, 150f, 18f);
                using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(255 * a), Pal.Yellow))) g.DrawString("CANDIDATE " + (i + 1) + "  //  " + (int)(30 + 40 * (0.5 + 0.5 * Math.Sin(age * 3 + i))) + "%", look.Tiny, b, p.X + 22f, p.Y - 8f);
            }
            long scanned = (long)(Intel.Classified % 1000000000L + st * 3200000.0);
            DrawBanner(g, look, "SURVEYING THE CITY", "SCANNING " + scanned.ToString("N0", CultureInfo.InvariantCulture) + " NUMBERS  //  LOOKING FOR A MATCH", Pal.Green);
        }

        // one candidate looked at closely: a person is picked out, compared, and dismissed
        void DrawProbe(Graphics g, Look look, double st)
        {
            int n = stage;
            if (probe != null && zoom > 1.2f)
            {
                PointF p = ToScreen(probe.X, probe.Y);
                float close = 1f - Smooth((float)((st - 2.4) / 0.8));
                float h = 14f + 50f * close;
                bool done = st > DCand - 2.1;
                Color col = done ? Pal.Red : Pal.Yellow;
                using (Pen pen = new Pen(Color.FromArgb(240, col), 2f)) Brackets(g, pen, p.X, p.Y, h);
                string t1 = (done ? "NO MATCH  " : "COMPARING  ") + (int)(probeScore * 100f) + "%";
                SizeF sz = g.MeasureString(t1, look.Small);
                using (SolidBrush plate = new SolidBrush(Color.FromArgb(180, 0, 0, 0))) g.FillRectangle(plate, p.X + h + 8f, p.Y - 22f, Math.Max(sz.Width, 170f) + 6f, 40f);
                using (SolidBrush b = new SolidBrush(col)) g.DrawString(t1, look.Small, b, p.X + h + 10f, p.Y - 21f);
                using (SolidBrush b = new SolidBrush(Pal.Pale)) g.DrawString(probe.Num, look.Tiny, b, p.X + h + 10f, p.Y - 2f);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(70, 255, 255, 255))) g.FillRectangle(b, p.X + h + 10f, p.Y + 12f, 150f, 4f);
                using (SolidBrush b = new SolidBrush(col)) g.FillRectangle(b, p.X + h + 10f, p.Y + 12f, 150f * Math.Min(1f, probeScore / Math.Max(0.01f, probeFinal)), 4f);
            }
            DrawBanner(g, look, "ANALYSING  //  CANDIDATE " + n + " OF 3", probe != null && st > 2.4 ? "COMPARING " + probe.Num + " AGAINST THE TARGET" : "GOING IN ON THE PLACE", Pal.Yellow);
        }

        // the target found, then their phone broken into
        void DrawTarget(Graphics g, Look look, double st)
        {
            if (subject == null) return;
            float a = stage == 5 ? 1f - Smooth((float)(st / 1.6)) : Smooth((float)(st / 0.8));
            if (a < 0.02f) { if (stage == 5) DrawBanner(g, look, "ACCESS COMPLETE", "EVERYTHING ON THE PHONE IS COPIED  //  BACK TO THE CITY", Pal.Green); return; }
            PointF p = ToScreen(subject.X, subject.Y);
            Color c = ClassColor(subject.Cls);
            float closing = stage == 3 ? 1f - Smooth((float)(st / 3.5)) : 0f;
            float h = 15f + 60f * closing + 2.5f * (float)Math.Sin(age * 5.0);
            if (zoom > 1.2f)
            {
                using (Pen pen = new Pen(Color.FromArgb((int)(240 * a), c), 2.2f)) Brackets(g, pen, p.X, p.Y, h);
                using (Pen pen = new Pen(Color.FromArgb((int)(120 * a), c), 1f)) { g.DrawLine(pen, p.X - h - 24f, p.Y, p.X - h - 4f, p.Y); g.DrawLine(pen, p.X + h + 4f, p.Y, p.X + h + 24f, p.Y); g.DrawLine(pen, p.X, p.Y - h - 24f, p.X, p.Y - h - 4f); g.DrawLine(pen, p.X, p.Y + h + 4f, p.X, p.Y + h + 24f); }
                using (SolidBrush plate = new SolidBrush(Color.FromArgb((int)(170 * a), 0, 0, 0)))
                using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(255 * a), c)))
                {
                    string t1 = (stage == 3 ? "MATCH 98.7%  " : subject.Cls == 2 ? "THREAT  " : "RELEVANT  ") + subject.Num;
                    SizeF sz = g.MeasureString(t1, look.Small);
                    g.FillRectangle(plate, p.X + h + 8f, p.Y - 22f, sz.Width + 6f, 18f);
                    g.DrawString(t1, look.Small, b, p.X + h + 10f, p.Y - 21f);
                }
            }
            DrawFile(g, look, a);
            if (stage == 3) DrawBanner(g, look, "TARGET FOUND", "MATCH 98.7%  //  " + subject.Name, Pal.Red);
            else if (stage == 4) DrawBanner(g, look, "BREAKING INTO THE PHONE", ((int)(Intel.HackProgress * 100f)) + "%  //  " + subject.Num, Pal.Red);
            else DrawBanner(g, look, "ACCESS COMPLETE", "EVERYTHING ON THE PHONE IS COPIED  //  BACK TO THE CITY", Pal.Green);
            if (stage >= 4) DrawHack(g, look, a);
        }

        // the terminal that breaks into the phone, step by step
        void DrawHack(Graphics g, Look look, float a)
        {
            float x = f.W - 460f, y = 290f, w = 424f, h = 372f;
            using (SolidBrush bg = new SolidBrush(Color.FromArgb((int)(190 * a), 0, 8, 6))) g.FillRectangle(bg, x, y, w, h);
            using (Pen e = new Pen(Color.FromArgb((int)(200 * a), Pal.Green), 1f)) g.DrawRectangle(e, x, y, w, h);
            using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(255 * a), Pal.Green))) g.DrawString("ROOT@MACHINE  //  PHONE", look.Tiny, b, x + 14f, y + 10f);
            int rows = 15;
            int from = Math.Max(0, hackShown.Count - rows);
            for (int i = from; i < hackShown.Count; i++)
            {
                Color col = Color.FromArgb(150, 200, 180);
                string line = hackShown[i];
                if (line.StartsWith("[+]")) col = Color.FromArgb(120, 255, 150); else if (line.StartsWith("[-]")) col = Color.FromArgb(255, 190, 80);
                using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(255 * a), col))) g.DrawString(line.Length > 52 ? line.Substring(0, 52) : line, look.Term, b, x + 14f, y + 34f + (i - from) * 20f);
            }
            float p = Intel.HackProgress;
            using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(70 * a), 255, 255, 255))) g.FillRectangle(b, x + 14f, y + h - 30f, w - 28f, 8f);
            using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(255 * a), p >= 0.99f ? Pal.Green : Pal.Red))) g.FillRectangle(b, x + 14f, y + h - 30f, (w - 28f) * Math.Max(0f, Math.Min(1f, p)), 8f);
            using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(255 * a), Pal.Pale))) g.DrawString("BREACH " + (int)(p * 100f) + "%", look.Tiny, b, x + 14f, y + h - 50f);
        }

        // the subject's file, top right
        void DrawFile(Graphics g, Look look, float a)
        {
            float x = f.W - 460f, y = 36f, w = 424f, h = 232f;
            Color c = ClassColor(subject.Cls);
            using (SolidBrush bg = new SolidBrush(Color.FromArgb((int)(185 * a), 0, 10, 16))) g.FillRectangle(bg, x, y, w, h);
            using (Pen e = new Pen(Color.FromArgb((int)(220 * a), c), 1f)) g.DrawRectangle(e, x, y, w, h);
            double since = Math.Max(0.0, DataScene.Now() - Intel.SubSince);
            CultureInfo ci = CultureInfo.InvariantCulture;
            string[] lines = {
                "NAME      " + subject.Name, "CLASS     " + Intel.ClassName[subject.Cls], "WHERE     " + Intel.SubWhere,
                "SPEED     " + Intel.SubSpeed.ToString("0.0", ci) + " M/S", "FOLLOWED  " + ((int)since / 60).ToString("00", ci) + ":" + ((int)since % 60).ToString("00", ci) };
            using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(255 * a), Pal.Green))) g.DrawString("SUBJECT  //  BEING FOLLOWED", look.Tiny, b, x + 14f, y + 10f);
            using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(255 * a), c))) g.DrawString(subject.Num, look.Big, b, x + 12f, y + 28f);
            for (int i = 0; i < lines.Length; i++) using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(255 * a), Pal.Pale))) g.DrawString(lines[i], look.Term, b, x + 14f, y + 96f + i * 24f);
        }
    }
}
