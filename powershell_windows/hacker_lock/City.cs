// The world seen from above: the camera flies between cities, goes down over the real streets of one, and follows whatever the
// Machine is working on there. Several incidents run at the same time anywhere in the world (see Ops.cs); the camera goes where
// the most is happening, shows the assets the Machine sends and how it ends, and then goes somewhere else.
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
        public bool Keep;              // an incident's subject: never given a new place
        public int Id;
        public float StopT;
    }

    // the camera over the world and the cities, the people and cars on the streets of the city it is in, and what the Machine does there
    class CityScene : Scene
    {
        readonly SaverForm f;
        CityMap map;                       // the city on the screen (null while in the air)
        readonly Dictionary<int, CityMap> maps = new Dictionary<int, CityMap>();
        readonly List<int> mapOrder = new List<int>();
        int curCity = -1, dstCity = -1;
        readonly DateTime start = DateTime.UtcNow;
        readonly Random rnd = new Random(Guid.NewGuid().GetHashCode());
        readonly List<Walker> walkers = new List<Walker>();
        readonly Dictionary<long, List<Walker>> lanes = new Dictionary<long, List<Walker>>();
        readonly Dictionary<int, List<Walker>> junctions = new Dictionary<int, List<Walker>>();
        readonly List<PointF> trail = new List<PointF>();
        static readonly float AssetX = Environment.GetEnvironmentVariable("HL_ASSETX") != null ? float.Parse(Environment.GetEnvironmentVariable("HL_ASSETX"), CultureInfo.InvariantCulture) : 1f;   // test only
        const int MaxCount = 2600;
        int Count = MaxCount;              // how many people and cars: fewer where there are few streets
        float cx = CityMap.MW / 2f, cy = CityMap.MH / 2f, zoom = 0.5f;
        DateTime last = DateTime.UtcNow, nextTrail = DateTime.UtcNow;
        double age;
        float vx0, vy0, vw, vh;        // the part of the map on the screen
        float tx, ty, tz = 0.5f;       // where the camera is going
        float logz = (float)Math.Log(0.5);
        // where the camera is: 0 in a city, 1 leaving it (going up and dark), 2 over the world
        int phase = 2;
        double phaseT0, enterT0, arriveT0 = -1, holdUntil, pullOutUntil, flightT0, flightDur = 6.5;
        double wlon = 12.0, wlat = 30.0, fromLon, fromLat, toLon, toLat;
        float wppd, fromPpd, toPpd;
        float black = 1f;
        bool flying;
        Incident focus;
        // the live charts on the side
        readonly float[] chPeople = new float[90], chRate = new float[90], chMatch = new float[90], chNet = new float[90];
        double nextChart;

        public CityScene(SaverForm form)
        {
            f = form;
            Ops.Init();
            wppd = PpdLo;
            phaseT0 = 0;
        }

        float PpdLo { get { return f.W / 330f; } }
        const float Kz = 0.6095f * 111320f;   // world pixels a degree when the city picture is at zoom 1: the city and the world line up
        const float PpdHi = 700f;
        float ZoomLo { get { return PpdLo / Kz; } }
        float logz1, zoom1;
        double nextEval;

        static float Smooth(float x) { x = Math.Max(0f, Math.Min(1f, x)); return x * x * (3f - 2f * x); }
        static float Lerp(float a, float b, float t) { return a + (b - a) * t; }

        string Where(Walker w)
        {
            int col = Math.Max(0, Math.Min(7, (int)(w.CX / (CityMap.MW / 8f)))), row = Math.Max(0, Math.Min(5, (int)(w.CY / (CityMap.MH / 6f))));
            return (curCity >= 0 ? Cities.All[curCity].Code : "---") + " " + (char)('A' + col) + (row + 1);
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

        // a new walker on a street near a place (map pixels); mode -1 either, 0 on foot, 1 in a car
        bool Spawn(Walker w, float nearX, float nearY, float spread, bool checkCrowd) { return Spawn(w, nearX, nearY, spread, checkCrowd, -1); }

        bool Spawn(Walker w, float nearX, float nearY, float spread, bool checkCrowd, int mode)
        {
            RoadNet net = map.Net;
            for (int tries = 0; tries < 16; tries++)
            {
                float px = nearX + ((float)rnd.NextDouble() * 2f - 1f) * spread, py = nearY + ((float)rnd.NextDouble() * 2f - 1f) * spread * 0.7f;
                if (px < 0 || py < 0 || px >= CityMap.MW || py >= CityMap.MH) continue;
                float x = px / map.S - map.City.HalfW, y = map.City.HalfH - py / map.S;
                bool car = mode < 0 ? rnd.NextDouble() < map.City.CarShare : mode == 1;
                float along, dist;
                int ei = net.Nearest(x, y, car, out along, out dist);
                if (ei < 0 || dist > 60f) continue;
                NetEdge e = net.E[ei];
                if (!car && e.Cls <= 1) continue;                      // nobody walks along a motorway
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
                int rg = Intel.RegionOf(Cities.All[curCity].Lon, Cities.All[curCity].Lat); w.Num = Intel.NewNumber(rg); w.Name = Intel.NewName(rg); w.Cls = Intel.NewClass(); w.Seen = false; w.Id = rnd.Next(); w.StopT = 0f;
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
                if (at[i] == from || (car && !e.CarOk) || (!car && e.Cls <= 1)) continue;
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
        // everybody on the streets that has to wait for the one in front and for the lights: the crowd, and the Machine's own assets
        readonly List<Walker> traffic = new List<Walker>();

        void KeepApart()
        {
            foreach (List<Walker> l in lanes.Values) l.Clear();
            foreach (Walker w in traffic)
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
            foreach (Walker w in traffic)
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

        // ------------------------------------------------------------------ cities: loading, and coming and going

        CityMap MapOf(int city)
        {
            CityMap m;
            if (maps.TryGetValue(city, out m))
            {
                // a field site slot that has been given a new place needs a new map
                if (m.Gen == Cities.All[city].Gen) { mapOrder.Remove(city); mapOrder.Add(city); return m; }
                maps.Remove(city); mapOrder.Remove(city); m.Dispose();
            }
            m = new CityMap(); m.Gen = Cities.All[city].Gen; m.BuildAsync(Cities.All[city].Pack, Cities.All[city].Site ? Cities.All[city] : null);
            maps[city] = m; mapOrder.Add(city);
            // only the city on the screen and the one it is going to are kept
            while (mapOrder.Count > 2)
            {
                int old = mapOrder[0];
                if (old == curCity || old == dstCity) { mapOrder.RemoveAt(0); mapOrder.Add(old); if (mapOrder[0] == old) break; continue; }
                mapOrder.RemoveAt(0);
                CityMap om; if (maps.TryGetValue(old, out om)) { maps.Remove(old); om.Dispose(); }
            }
            return m;
        }

        // the people of a city on the screen are made when the camera comes down over it
        void EnterCity(int city)
        {
            curCity = city; map = MapOf(city);
            float total = 0f; foreach (NetEdge ne in map.Net.E) total += ne.Len;
            Count = Math.Max(50, Math.Min(MaxCount, (int)(total / (map.City.Generated ? 260f : 70f))));
            walkers.Clear(); lanes.Clear(); junctions.Clear(); trail.Clear();
            cx = CityMap.MW / 2f; cy = CityMap.MH / 2f; logz = (float)Math.Log(ZoomLo); zoom = ZoomLo; tz = 0.5f; tx = cx; ty = cy;
            foreach (FieldAsset a in Ops.Pool[city])
            {
                a.Placed = Spawn(a.W, 300f + (float)rnd.NextDouble() * (CityMap.MW - 600f), 300f + (float)rnd.NextDouble() * (CityMap.MH - 600f), 10f, false, a.W.Car ? 1 : 0);
                if (a.Placed) { a.W.V = a.W.Car ? 8f : 1.3f; a.Path = null; }
            }
            foreach (Incident i in Ops.Active) i.Live = false;
            phase = 3; phaseT0 = age; enterT0 = age; pullOutUntil = age + 4.0; holdUntil = age + 12.0 + rnd.NextDouble() * 5.0; nextEval = age + 6.0; logz1 = logz;
            Intel.Map = map;
        }

        // up and away from the city: the picture shrinks until it is a dot on the map of the world
        void BeginAscent() { phase = 1; phaseT0 = age; logz1 = logz; zoom1 = zoom; }

        void LeaveCity()
        {
            foreach (Incident i in Ops.Active)
            {
                if (!i.Live) continue;
                foreach (FieldAsset a in i.Team)
                {
                    if (a.Path != null && a.Speed > 1f && !a.OnSite) a.ArriveAt = age + Math.Max(0f, a.PathLen - PathDone(a)) / a.Speed * 1.35f;
                    else if (!a.OnSite) a.ArriveAt = Math.Max(a.ArriveAt, age + 4.0);
                    a.Path = null;
                }
                i.Live = false; i.Subj = null;
            }
            foreach (List<FieldAsset> l in Ops.Pool) foreach (FieldAsset a in l) a.Placed = false;
            walkers.Clear(); trail.Clear();
            map = null; Intel.Map = null;
        }

        void StartFlight(int dst)
        {
            flying = true; dstCity = dst;
            fromLon = wlon; fromLat = wlat; fromPpd = PpdLo;
            if (dst >= 0)
            {
                toLon = Cities.All[dst].Lon; toLat = Cities.All[dst].Lat; toPpd = PpdLo; MapOf(dst);
                double dd = Math.Sqrt((toLon - fromLon) * (toLon - fromLon) + (toLat - fromLat) * (toLat - fromLat));
                flightDur = Math.Max(1.2, Math.Min(3.2, 1.0 + dd / 60.0));
            }
            else { toLon = wlon; toLat = wlat; toPpd = PpdLo; flightDur = 3.0; }
            flightT0 = age; arriveT0 = -1;
        }

        // ------------------------------------------------------------------ what the camera looks at

        double Interest(Incident i)
        {
            double[] st = { 3, 6, 6.5, 9, 10, 2 };
            double s = st[i.State] + i.Sev * 1.6 + Math.Min(9.0, (Ops.Now - i.LastSeen) * 0.18) + i.Bias;
            if (i.City == curCity) s += 1.5;
            s += i.Heat * 1.2;
            return s;
        }

        void PickFocus()
        {
            Incident best = null; double bs = double.MinValue;
            foreach (Incident i in Ops.Active)
            {
                if (i.State == 5 && Ops.Now - i.T0 > 4.0) continue;
                double s = Interest(i) - (i == focus ? 5.0 : 0.0);
                if (s > bs) { bs = s; best = i; }
            }
            holdUntil = age + 6.0 + rnd.NextDouble() * 5.0; nextEval = age + 2.0;
            if (best == null)
            {
                focus = null; Ops.Focus = null;
                if (phase == 0) { holdUntil = age + 4.0; if (curCity >= 0 && Ops.OpenCount == 0 && Ops.Active.Count == 0) { BeginAscent(); dstCity = -1; } }
                return;
            }
            best.LastSeen = Ops.Now;
            if (best.City != curCity && phase == 0) { focus = best; Ops.Focus = best; BeginAscent(); dstCity = best.City; MapOf(best.City); return; }
            if (phase == 0 && focus != best) pullOutUntil = age + 1.8;
            if (focus != best) trail.Clear();
            focus = best; Ops.Focus = best;
        }

        // ------------------------------------------------------------------ the incidents on the streets

        void Materialize(Incident inc)
        {
            Walker w = new Walker();
            bool ok = false;
            int mode0 = inc.Fleeing ? 1 : 0;
            for (int t = 0; t < 12 && !ok; t++)
            {
                if (t == 0) ok = Spawn(w, inc.X, inc.Y, 25f, false, mode0);
                else if (t < 4) ok = Spawn(w, inc.X, inc.Y, 40f * t * t, false, mode0);
                else
                {
                    // out in the country there may be no street anywhere near: it is put on one, at random
                    RoadNet net = map.Net;
                    NetEdge e = net.E[rnd.Next(net.E.Length)];
                    if (e.Cls > 5 || (mode0 == 1 && !e.CarOk)) continue;
                    float mx = (net.NX[e.A] + net.NX[e.B]) / 2f, my = (net.NY[e.A] + net.NY[e.B]) / 2f;
                    ok = Spawn(w, map.Px(mx), map.Py(my), 4f, false, mode0);
                }
            }
            if (!ok) return;
            w.Keep = true; w.Num = inc.Num; w.Name = inc.Name; w.Cls = inc.Cls; w.Seen = true;
            inc.Subj = w; inc.X = w.CX; inc.Y = w.CY; inc.Live = true; inc.TeamArrived = false;
            walkers.Add(w);
            Intel.Report(w.Num, w.Name, Where(w), w.Cls);
            inc.Towers = new PointF[3];
            double a0 = rnd.NextDouble() * 6.28;
            for (int k = 0; k < 3; k++)
            {
                double a = a0 + k * 2.09 + rnd.NextDouble() * 0.5, d = 320.0 + rnd.NextDouble() * 380.0;
                inc.Towers[k] = new PointF(Math.Max(60f, Math.Min(CityMap.MW - 60f, inc.X + (float)(Math.Cos(a) * d))), Math.Max(60f, Math.Min(CityMap.MH - 60f, inc.Y + (float)(Math.Sin(a) * d))));
            }
            // the assets that were already on their way are somewhere between where they were and the subject
            foreach (FieldAsset a in inc.Team)
            {
                float left = (float)Math.Max(2.0, a.ArriveAt - age);
                if (left > 3f && inc.State == 3) { a.Placed = Spawn(a.W, inc.X, inc.Y, Math.Min(900f, 40f * left), false, 1); a.W.Car = true; }
                a.Path = null;
            }
        }

        // moves a walker onto the nearest street a car can use (somebody who takes a car)
        void SnapToCar(Walker w)
        {
            RoadNet net = map.Net;
            float x = w.CX / map.S - map.City.HalfW, y = map.City.HalfH - w.CY / map.S, along, dist;
            int ei = net.Nearest(x, y, true, out along, out dist);
            if (ei < 0) return;
            NetEdge e = net.E[ei];
            w.E = ei; w.Fwd = rnd.Next(2) == 0; w.T = w.Fwd ? along : e.Len - along; w.Car = true; Place(w);
        }

        // the asset gets a way over the streets to the subject: it takes the time it should, but never drives like a madman.
        // A new plan never moves the asset: it carries on along the street it is on, in the direction it is going (or, when it has
        // no plan yet, drives off from where it stands towards the nearer end of its street), so a chase that is re-planned
        // every couple of seconds does not throw it back to the start of its street each time.
        bool PlanRoute(FieldAsset a, Incident inc)
        {
            RoadNet net = map.Net;
            Walker s = inc.Subj;
            if (s == null) return false;
            float sx = s.CX / map.S - map.City.HalfW, sy = map.City.HalfH - s.CY / map.S, sl, d2;
            int sei = net.Nearest(sx, sy, true, out sl, out d2);
            if (sei < 0) return false;
            NetEdge se = net.E[sei];
            int to = sl < se.Len / 2f ? se.A : se.B;
            bool keep = a.Path != null && a.PathI < a.Path.Count && a.W.E >= 0 && a.W.E < net.E.Length && net.E[a.W.E].CarOk;
            int curE, from; bool curFwd; float curT;
            if (keep)
            {
                curE = a.W.E; curFwd = a.W.Fwd; curT = a.W.T;
                NetEdge ce = net.E[curE]; from = curFwd ? ce.B : ce.A;
            }
            else
            {
                float ax = a.W.CX / map.S - map.City.HalfW, ay = map.City.HalfH - a.W.CY / map.S, al, d1;
                int aei = net.Nearest(ax, ay, true, out al, out d1);
                if (aei < 0) return false;
                NetEdge ae = net.E[aei];
                from = al < ae.Len / 2f ? ae.A : ae.B;
                curE = aei; curFwd = from == ae.B; curT = curFwd ? al : ae.Len - al;
            }
            List<int[]> path = net.Path(from, to);
            if (path == null) return false;
            path.Insert(0, new int[] { curE, curFwd ? 1 : 0 });
            float len = 0f; foreach (int[] st in path) len += net.E[st[0]].Len;
            len -= curT;
            if (!keep)
            {
                float osx = (a.W.X - vx0) * zoom, osy = (a.W.Y - vy0) * zoom;
                bool seen = osx > -60f && osy > -60f && osx < f.W + 60f && osy < f.H + 60f;
                if (len / 11f > 60f && !seen && !inc.Fleeing && a.Reloc < 2)
                {
                    a.Reloc++;
                    if (Spawn(a.W, s.X, s.Y, 520f, false, 1)) return PlanRoute(a, inc);
                }
            }
            a.W.E = curE; a.W.Fwd = curFwd; a.W.T = curT; a.W.Car = true;
            a.Path = path; a.PathI = 0; a.PathLen = len; a.OnSite = false;
            a.Speed = inc.Fleeing ? 17f : Math.Max(8f, Math.Min(13.9f, len / (float)Math.Max(3.0, a.ArriveAt - age)));   // 50 to 60 km/h in a city at the most
            a.Speed *= AssetX;
            Place(a.W);
            return true;
        }

        float PathDone(FieldAsset a)
        {
            RoadNet net = map.Net; float d = 0f;
            for (int i = 0; i < a.PathI && i < a.Path.Count; i++) d += net.E[a.Path[i][0]].Len;
            return d + a.W.T;
        }

        void MoveAlongPath(FieldAsset a, float dt)
        {
            if (a.OnSite) return;
            RoadNet net = map.Net;
            a.W.T += a.Speed * a.W.Slow * dt;      // like everybody else it waits at red lights and behind the car in front
            while (a.PathI < a.Path.Count)
            {
                int[] st = a.Path[a.PathI];
                NetEdge e = net.E[st[0]];
                a.W.E = st[0]; a.W.Fwd = st[1] == 1;
                if (a.W.T < e.Len) break;
                a.W.T -= e.Len; a.PathI++;
            }
            if (a.PathI >= a.Path.Count) { a.OnSite = true; a.PathI = a.Path.Count - 1; a.W.T = net.E[a.Path[a.PathI][0]].Len; }
            Place(a.W);
        }

        // a roadblock with stop sticks a little way ahead of the vehicle on the same street; the vehicle crawls on after it has hit them
        void UpdateRoadblock(Incident inc, Walker s)
        {
            if (inc.Heat < 4) { inc.RbSet = false; inc.RbHit = false; return; }
            RoadNet net = map.Net;
            if (!inc.RbSet)
            {
                NetEdge e = net.E[s.E];
                float cur = s.T, rb = Math.Min(cur + 130f, e.Len - 4f);
                inc.RbSet = true; inc.RbE = s.E; inc.RbW = e.Width;
                if (rb < cur + 12f) { rb = cur; inc.RbHit = true; }
                inc.RbT = rb;
                float tt = s.Fwd ? rb : e.Len - rb;
                inc.RbX = map.Px(net.NX[e.A] + e.Dx * tt); inc.RbY = map.Py(net.NY[e.A] + e.Dy * tt);
                inc.RbDx = s.Fwd ? e.Dx : -e.Dx; inc.RbDy = s.Fwd ? -e.Dy : e.Dy;
            }
            if (!inc.RbHit && (s.E != inc.RbE || s.T >= inc.RbT)) inc.RbHit = true;
        }

        void LiveStep(float dt)
        {
            // incidents that are in this city get their people
            foreach (Incident inc in Ops.Active)
                if (inc.City == curCity && !inc.Live) Materialize(inc);
            foreach (Incident inc in Ops.Active)
            {
                if (inc.City != curCity || !inc.Live || inc.Subj == null) continue;
                Walker s = inc.Subj;
                // the subject: walks about; flees in a car after an escape; stands still when the assets are on them
                if (inc.State >= 4) s.V = 0f;
                // on the run: at full speed until enough has been sent to stop the vehicle (then it is slowed, boxed in), or until it hits the stop sticks
                else if (inc.Fleeing) { if (!s.Car) SnapToCar(s); UpdateRoadblock(inc, s); s.V = (inc.State == 3 && inc.Heat >= inc.EndHeat && inc.EndHeat < 5) || inc.RbHit ? 3.5f : 15f; }
                else if (s.V < 0.5f) s.V = 1.2f;
                if (inc.State == 5 || (inc.State == 4 && inc.Team.Count == 0)) continue;
                bool all = inc.Team.Count > 0;
                foreach (FieldAsset a in inc.Team)
                {
                    if (!a.Placed) { a.Placed = Spawn(a.W, inc.X, inc.Y, 700f, false, 1); if (!a.Placed) continue; }
                    if (inc.State == 3 || inc.State == 4)
                    {
                        bool chase = inc.Fleeing && inc.State == 3;
                        if (a.Path == null ? age >= a.Replan : (chase && age >= a.Replan))
                        {
                            bool had = a.Path != null;
                            if (!PlanRoute(a, inc) && !had) { a.OnSite = true; a.Path = null; }
                            a.Replan = age + 2.0;
                        }
                        if (a.Path != null) MoveAlongPath(a, dt);
                    }
                    float dx = a.W.CX - s.CX, dy = a.W.CY - s.CY;
                    if (!a.OnSite && dx * dx + dy * dy < 30f * map.S * 30f * map.S) a.OnSite = true;
                    if (!a.OnSite) all = false;
                }
                if (inc.State == 3) inc.TeamArrived = all && inc.Team.Count >= inc.Needed;
            }
            // the others patrol
            foreach (FieldAsset a in Ops.Pool[curCity])
            {
                if (!a.Placed) continue;
                if (a.Inc != null && a.Inc.Live && a.Inc.State <= 4 && a.Inc.State >= 3) continue;
                if (a.Inc != null) continue;
                if (a.Path != null) a.Path = null;
                a.W.V = Ops.Now < a.DownUntil ? 0f : a.W.Car ? 8f : 1.3f;
                Move(a.W, dt);
            }
        }

        // ------------------------------------------------------------------ the camera

        void FitPoints(List<PointF> pts, float minSize, float maxZoom, out float mx, out float my, out float z)
        {
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
            foreach (PointF p in pts) { x0 = Math.Min(x0, p.X); x1 = Math.Max(x1, p.X); y0 = Math.Min(y0, p.Y); y1 = Math.Max(y1, p.Y); }
            mx = (x0 + x1) / 2f; my = (y0 + y1) / 2f;
            float bw = Math.Max(minSize, x1 - x0), bh = Math.Max(minSize * 0.7f, y1 - y0);
            z = Math.Max(0.55f, Math.Min(maxZoom, Math.Min(Math.Max(300f, f.W - 1060f) / bw, (f.H - 320f) / bh)));
        }

        void AimCamera()
        {
            tx = CityMap.MW / 2f; ty = CityMap.MH / 2f; tz = 0.5f;
            if (focus == null || focus.City != curCity || !focus.Live || focus.Subj == null) { tx = CityMap.MW / 2f + 500f * (float)Math.Sin(age * 0.05); ty = CityMap.MH / 2f + 300f * (float)Math.Cos(age * 0.04); return; }
            if (age < pullOutUntil) return;
            // the one looked at, and what is happening next to it
            List<PointF> pts = new List<PointF>();
            pts.Add(new PointF(focus.Subj.X, focus.Subj.Y));
            if (focus.State >= 3 && focus.State <= 4)
                foreach (FieldAsset a in focus.Team)
                {
                    if (!a.Placed) continue;
                    float ax = a.W.X - focus.Subj.X, ay = a.W.Y - focus.Subj.Y;
                    if (ax * ax + ay * ay < (focus.Fleeing ? 420f * 420f : 900f * 900f)) pts.Add(new PointF(a.W.X, a.W.Y));
                }
            foreach (Incident o in Ops.Active)
            {
                if (o == focus || o.City != curCity || !o.Live || o.Subj == null || !o.Open) continue;
                float dx = o.Subj.X - focus.Subj.X, dy = o.Subj.Y - focus.Subj.Y;
                if (dx * dx + dy * dy < 750f * 750f) pts.Add(new PointF(o.Subj.X, o.Subj.Y));
            }
            float z, mx, my;
            FitPoints(pts, 300f, focus.State <= 2 ? 3.2f : 3.0f, out mx, out my, out z);
            tx = mx; ty = my; tz = z;
        }

        public override void Step()
        {
            DateTime now = DateTime.UtcNow;
            float dt = (float)Math.Min(0.1, (now - last).TotalSeconds);
            last = now;
            age = (now - start).TotalSeconds;
            Intel.Tick();
            Ops.Update(age);

            if (focus != null && !Ops.Active.Contains(focus)) { focus = null; holdUntil = 0; }

            switch (phase)
            {
                case 0:
                    {
                        if (map == null || map.Img == null || map.Net == null) break;
                        // the camera stays on its incident until it is closed (State 5); only then does it look for the next one
                        if (focus == null || (focus.State == 5 && Ops.Now - focus.T0 > 2.5)) { nextEval = age + 2.0; PickFocus(); }
                        if (phase != 0) break;
                        LiveStep(dt);
                        AimCamera();
                        float kp = focus != null && focus.State >= 3 && focus.State <= 4 ? 3.2f : 1.8f;
                        cx += (tx - cx) * (1f - (float)Math.Exp(-kp * dt)); cy += (ty - cy) * (1f - (float)Math.Exp(-kp * dt));
                        logz += ((float)Math.Log(tz) - logz) * (1f - (float)Math.Exp(-1.7f * dt));
                        zoom = (float)Math.Exp(logz);
                        PopulateAndMove(dt);
                        if (focus != null && focus.Subj != null && now >= nextTrail) { nextTrail = now.AddMilliseconds(250); trail.Add(new PointF(focus.Subj.X, focus.Subj.Y)); if (trail.Count > 90) trail.RemoveAt(0); }
                        if (focus != null && focus.Subj != null) { Intel.SubSpeed = focus.Subj.V * focus.Subj.Slow; Intel.SubWhere = Where(focus.Subj); }
                    }
                    break;
                case 1:
                    {
                        // going up: the city shrinks into a dot on the map of the world, with no break in the picture
                        double t = age - phaseT0;
                        float e = Smooth((float)(t / 1.8));
                        logz = Lerp(logz1, (float)Math.Log(ZoomLo), e); zoom = (float)Math.Exp(logz);
                        float pc = 1f - (float)Math.Exp(-3f * dt);
                        cx += (CityMap.MW / 2f - cx) * pc; cy += (CityMap.MH / 2f - cy) * pc;
                        if (t < 0.8) PopulateAndMove(dt);
                        if (t >= 1.8)
                        {
                            if (curCity >= 0) { wlon = Cities.All[curCity].Lon; wlat = Cities.All[curCity].Lat; wppd = PpdLo; LeaveCity(); }
                            curCity = -1; phase = 2; phaseT0 = age; StartFlight(dstCity);
                        }
                    }
                    break;
                case 3:
                    {
                        // coming down over the next city
                        double t = age - phaseT0;
                        float e = Smooth((float)(t / 2.1));
                        logz = Lerp((float)Math.Log(ZoomLo), (float)Math.Log(0.5), e); zoom = (float)Math.Exp(logz);
                        cx = CityMap.MW / 2f; cy = CityMap.MH / 2f;
                        PopulateAndMove(dt);
                        if (t >= 2.1) { phase = 0; enterT0 = age; pullOutUntil = age; logz = (float)Math.Log(0.5); zoom = 0.5f; }
                    }
                    break;
                case 2:
                    StepWorld(dt);
                    break;
            }
            // the live charts, a new point every half second
            if (age >= nextChart)
            {
                nextChart = age + 0.5;
                Push(chPeople, Intel.PeopleInView + Intel.CarsInView);
                Push(chRate, Intel.PerSecond[Intel.PerSecond.Length - 1] + (float)rnd.NextDouble() * 2f);
                float cmp = focus != null && focus.State == 1 ? 10f + focus.P * focus.Compare * 90f : focus != null && focus.State >= 2 && focus.State <= 4 ? 88f + (float)rnd.NextDouble() * 10f : 8f + (float)rnd.NextDouble() * 12f;
                Push(chMatch, cmp + (float)rnd.NextDouble() * 3f);
                Push(chNet, 30f + 25f * (float)Math.Sin(age * 0.7) + (float)rnd.NextDouble() * 20f + Ops.OpenCount * 8f);
            }
            Ops.WatchA = curCity; Ops.WatchB = dstCity;
            Intel.Phase = focus == null ? "SURVEYING THE WORLD" : focus.Tag + "  " + Ops.StateName[focus.State];
        }

        void PopulateAndMove(float dt)
        {
            float spread = Math.Max(f.W, f.H) / Math.Max(zoom, 1f) * 0.95f;
            int budget = 60;
            while (walkers.Count < Count && budget-- > 0)
            {
                Walker w = new Walker();
                if (Spawn(w, cx, cy, spread, true)) walkers.Add(w);
            }
            traffic.Clear(); traffic.AddRange(walkers);
            if (curCity >= 0 && Ops.Pool != null) foreach (FieldAsset a in Ops.Pool[curCity]) if (a.Placed && a.W.E >= 0) traffic.Add(a.W);
            KeepApart();
            Signals();
            if (curCity >= 0 && Ops.Pool != null) foreach (FieldAsset a in Ops.Pool[curCity]) if (a.Placed) a.W.StopT = a.W.Slow < 0.05f ? a.W.StopT + dt : 0f;
            for (int i = 0; i < walkers.Count; i++)
            {
                Walker w = walkers[i];
                w.StopT = w.Slow < 0.05f ? w.StopT + dt : 0f;
                Move(w, dt);
                float dx = w.X - cx, dy = w.Y - cy;
                if (!w.Keep && zoom > 1f && (dx * dx + dy * dy > spread * spread * 1.6f) && budget-- > 0) Spawn(w, cx, cy, spread, true);
            }
        }

        // over the world: idle, or flying to the city something is happening in
        void StepWorld(float dt)
        {
            black = 0f;
            wppd = PpdLo;
            if (!flying)
            {
                // nothing to go to yet: a slow look over the world; the director picks as soon as something turns up
                wlon += dt * 0.6; if (wlon > 150) wlon = -150;
                Incident best = null; double bs = double.MinValue;
                foreach (Incident i in Ops.Active) { if (i.State == 5) continue; double s = Interest(i); if (s > bs) { bs = s; best = i; } }
                if (best != null) { focus = best; Ops.Focus = best; best.LastSeen = Ops.Now; StartFlight(best.City); }
                return;
            }
            double u = Math.Min(1.0, (age - flightT0) / flightDur);
            float s2 = Smooth((float)u);
            wlon = fromLon + (toLon - fromLon) * s2; wlat = fromLat + (toLat - fromLat) * s2;
            if (u >= 1.0)
            {
                if (dstCity < 0) { flying = false; return; }
                CityMap m = MapOf(dstCity);
                if (m.Failed) { Ops.Say("NO IMAGERY OF " + Cities.All[dstCity].Name + ", MOVING ON"); flying = false; dstCity = -1; return; }
                if (m.Img != null && m.Net != null) { flying = false; EnterCity(dstCity); }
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
        static Color SevColor(int sev) { return sev >= 4 ? Pal.Red : sev == 3 ? Color.FromArgb(255, 120, 50) : sev == 2 ? Pal.Yellow : Pal.Blue; }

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
            Look look = f.Look;
            if (phase == 2 || map == null || map.Img == null || map.Net == null) DrawWorld(g, look);
            else DrawCity(g, look);
        }

        // ---- the city

        void DrawCity(Graphics g, Look look)
        {
            g.Clear(Color.Black);
            Bitmap img = map.Img;
            vw = f.W / zoom; vh = f.H / zoom;
            vx0 = vw >= CityMap.MW ? (CityMap.MW - vw) / 2f + (cx - CityMap.MW / 2f) : Math.Max(0f, Math.Min(CityMap.MW - vw, cx - vw / 2f));
            vy0 = vh >= CityMap.MH ? (CityMap.MH - vh) / 2f + (cy - CityMap.MH / 2f) : Math.Max(0f, Math.Min(CityMap.MH - vh, cy - vh / 2f));
            // from far out the world is under the city: they line up, so going up and down is one continuous move
            float alpha = 1f;
            if (zoom < 0.45f)
            {
                CityInfo ci0 = Cities.All[curCity];
                double lon = ci0.Lon + (vx0 + vw / 2f - CityMap.MW / 2f) / Kz, lat = ci0.Lat - (vy0 + vh / 2f - CityMap.MH / 2f) / Kz;
                WorldMap.Draw(g, f.W, f.H, lon, lat, zoom * Kz, true);
                DrawPins(g, look, lon, lat, zoom * Kz);
                alpha = Smooth((float)((Math.Log(zoom) - Math.Log(0.004)) / (Math.Log(0.45) - Math.Log(0.004))));
            }
            if (alpha > 0.01f)
            {
                GraphicsState st0 = g.Save();
                g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.SmoothingMode = SmoothingMode.None;
                float sx0 = Math.Max(0f, vx0), sy0 = Math.Max(0f, vy0), sx1 = Math.Min(CityMap.MW, vx0 + vw), sy1 = Math.Min(CityMap.MH, vy0 + vh);
                RectangleF src = new RectangleF(sx0, sy0, sx1 - sx0, sy1 - sy0), dst = new RectangleF((sx0 - vx0) * zoom, (sy0 - vy0) * zoom, (sx1 - sx0) * zoom, (sy1 - sy0) * zoom);
                if (src.Width > 1f && src.Height > 1f)
                {
                    if (alpha >= 0.99f) { g.CompositingMode = CompositingMode.SourceCopy; g.DrawImage(img, dst, src, GraphicsUnit.Pixel); }
                    else
                        using (System.Drawing.Imaging.ImageAttributes ia = new System.Drawing.Imaging.ImageAttributes())
                        {
                            ia.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix(new float[][] { new float[] { 1, 0, 0, 0, 0 }, new float[] { 0, 1, 0, 0, 0 }, new float[] { 0, 0, 1, 0, 0 }, new float[] { 0, 0, 0, alpha, 0 }, new float[] { 0, 0, 0, 0, 1 } }));
                            g.DrawImage(img, Rectangle.Round(dst), (int)src.X, (int)src.Y, (int)src.Width, (int)src.Height, GraphicsUnit.Pixel, ia);
                        }
                }
                g.Restore(st0);
            }
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float sc = zoom;

            if (sc >= 0.95f) DrawLights(g);

            // where the one being followed has been
            if (focus != null && focus.Subj != null && focus.State >= 2 && trail.Count > 1)
            {
                PointF[] tp = new PointF[trail.Count];
                for (int i = 0; i < tp.Length; i++) tp[i] = ToScreen(trail[i].X, trail[i].Y);
                using (Pen tr = new Pen(Color.FromArgb(150, ClassColor(focus.Cls)), 1.6f)) g.DrawLines(tr, tp);
            }

            // the people and cars, and the box the Machine puts round each (not from far out, where they would be specks)
            int people = 0, cars = 0;
            List<Walker> labelled = new List<Walker>();
            if (sc >= 0.95f)
            {
                float carLen = 4.5f * map.S * sc * 1.15f + 4f;
                using (SolidBrush person = new SolidBrush(Color.FromArgb(235, 232, 240, 255)))
                using (Pen irr = new Pen(Color.FromArgb(110, 222, 228, 234), 1f))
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
                            // a vehicle is drawn as one: the colour, a windscreen, headlights in front and tail lights behind (vans and lorries longer)
                            int vk = (w.Id & 0x7fffffff) % 23;
                            float len = vk == 0 ? carLen * 1.5f : vk < 3 ? carLen * 1.25f : carLen;
                            DrawCar(g, sx, sy, w.Hx, w.Hy, len, len * (vk < 3 ? 0.4f : 0.43f), BCar[(w.Id & 0x7fffffff) % BCar.Length], 0);
                        }
                        if (w.Keep) continue;
                        // the Machine boxes everyone it has classified as relevant, and the rest only where it is not crowded
                        bool box = w.Cls > 0 || sc >= 2.2f || (w.Id & 0x7fffffff) % 5 == 0;
                        if (!box) continue;
                        float h = (w.Car ? 8.5f : 6f) * Math.Min(2.2f, 0.7f + 0.55f * sc);
                        Brackets(g, w.Cls == 2 ? thr : w.Cls == 1 ? rel : irr, sx, sy, h);
                        if (w.Cls > 0 && labelled.Count < 5) labelled.Add(w);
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

            DrawAssets(g, look);
            foreach (Incident inc in Ops.Active) if (inc.City == curCity && inc.Live && inc.Subj != null) DrawIncident(g, look, inc);
            DrawAir(g, look);

            // what display 2 shows of this: where everybody is, and where the camera is
            int dn = 0;
            foreach (Walker w in walkers) { if (dn >= Intel.DotX.Length) break; Intel.DotX[dn] = w.X; Intel.DotY[dn] = w.Y; Intel.DotK[dn] = (byte)((w.Car ? 4 : 0) + w.Cls); dn++; }
            Intel.DotN = dn; Intel.CamX = vx0; Intel.CamY = vy0; Intel.CamW = vw; Intel.CamH = vh;
            Intel.SubX = focus != null && focus.Subj != null && focus.State >= 2 ? focus.Subj.X : -1f; Intel.SubY = focus != null && focus.Subj != null ? focus.Subj.Y : -1f;

            if (phase == 1 || phase == 3) DrawBanner(g, look, "TRANSIT  //  " + (dstCity >= 0 ? Cities.All[dstCity].Full : "THE WORLD"), focus != null ? focus.Tag + "  //  " + focus.Kind + "  //  PRIORITY " + focus.Sev : "", Pal.Yellow);
            else DrawFocusBanner(g, look);
            DrawIncidentList(g, look);
            if (phase == 0 && focus != null && focus.Subj != null)
            {
                if (focus.State >= 2 && focus.State <= 5) DrawFile(g, look, focus, 1f);
                if (focus.State == 2) DrawHack(g, look, focus, 1f);
                else if (focus.State >= 3) DrawResponse(g, look, focus, 1f);
            }
            // the live charts, bottom right
            float cw = 300f, ch = 82f, cxr = f.W - cw - 36f, cyb = f.H - 36f - ch;
            DrawChart(g, look, new RectangleF(cxr, cyb, cw, ch), chNet, "NETWORK TRAFFIC  GB/S", "", Pal.Blue, 100f);
            DrawChart(g, look, new RectangleF(cxr, cyb - ch - 8f, cw, ch), chMatch, "MATCH CONFIDENCE  %", "", Pal.Yellow, 100f);
            DrawChart(g, look, new RectangleF(cxr, cyb - 2 * (ch + 8f), cw, ch), chRate, "NUMBERS CLASSIFIED / S", "", Pal.Green, 10f);
            DrawChart(g, look, new RectangleF(cxr, cyb - 3 * (ch + 8f), cw, ch), chPeople, "PEOPLE AND CARS IN VIEW", "", Pal.Pale, 50f);
        }

        static Color body0(bool down, Color blue) { return down ? Color.FromArgb(150, 150, 150) : blue; }
        static readonly SolidBrush BHead = new SolidBrush(Color.FromArgb(235, 255, 246, 205)), BTail = new SolidBrush(Color.FromArgb(225, 230, 40, 40)), BGlass = new SolidBrush(Color.FromArgb(165, 16, 22, 30));
        static readonly SolidBrush BRed = new SolidBrush(Color.FromArgb(255, 255, 50, 40)), BBlue = new SolidBrush(Color.FromArgb(255, 70, 140, 255)), BPatrol = new SolidBrush(Color.FromArgb(244, 246, 250)), BDown = new SolidBrush(Color.FromArgb(120, 120, 120)), BTac = new SolidBrush(Color.FromArgb(34, 38, 46));
        static readonly Pen PEdge = new Pen(Color.FromArgb(170, 8, 10, 14), 1f);
        static readonly SolidBrush[] BCar = {
            new SolidBrush(Color.FromArgb(232, 234, 238)), new SolidBrush(Color.FromArgb(188, 192, 200)), new SolidBrush(Color.FromArgb(120, 126, 136)), new SolidBrush(Color.FromArgb(52, 56, 64)),
            new SolidBrush(Color.FromArgb(54, 78, 128)), new SolidBrush(Color.FromArgb(150, 52, 52)), new SolidBrush(Color.FromArgb(214, 200, 168)), new SolidBrush(Color.FromArgb(70, 110, 90)) };

        // a vehicle seen from above: body, windscreen and rear window, headlights in front, tail lights behind; lights 1 and 2 are the red and the blue of a police car, 3 both
        void DrawCar(Graphics g, float sx, float sy, float hx, float hy, float len, float wid, Brush body, int lights)
        {
            float nx = -hy, ny = hx, hl = len * 0.5f, hw = wid * 0.5f;
            PointF[] q = {
                new PointF(sx + hx * hl + nx * hw * 0.8f, sy + hy * hl + ny * hw * 0.8f), new PointF(sx + hx * hl - nx * hw * 0.8f, sy + hy * hl - ny * hw * 0.8f),
                new PointF(sx - hx * hl - nx * hw, sy - hy * hl - ny * hw), new PointF(sx - hx * hl + nx * hw, sy - hy * hl + ny * hw) };
            g.FillPolygon(body, q);
            g.DrawPolygon(PEdge, q);
            if (len >= 7.5f)
            {
                float a0 = 0.22f, a1 = 0.34f, b0 = -0.2f, b1 = -0.3f;
                PointF[] ws = {
                    new PointF(sx + hx * hl * a1 + nx * hw * 0.7f, sy + hy * hl * a1 + ny * hw * 0.7f), new PointF(sx + hx * hl * a1 - nx * hw * 0.7f, sy + hy * hl * a1 - ny * hw * 0.7f),
                    new PointF(sx + hx * hl * a0 - nx * hw * 0.78f, sy + hy * hl * a0 - ny * hw * 0.78f), new PointF(sx + hx * hl * a0 + nx * hw * 0.78f, sy + hy * hl * a0 + ny * hw * 0.78f) };
                g.FillPolygon(BGlass, ws);
                PointF[] rw = {
                    new PointF(sx + hx * hl * b0 + nx * hw * 0.78f, sy + hy * hl * b0 + ny * hw * 0.78f), new PointF(sx + hx * hl * b0 - nx * hw * 0.78f, sy + hy * hl * b0 - ny * hw * 0.78f),
                    new PointF(sx + hx * hl * b1 - nx * hw * 0.7f, sy + hy * hl * b1 - ny * hw * 0.7f), new PointF(sx + hx * hl * b1 + nx * hw * 0.7f, sy + hy * hl * b1 + ny * hw * 0.7f) };
                g.FillPolygon(BGlass, rw);
            }
            float lr = Math.Max(0.9f, len * 0.09f);
            g.FillEllipse(BHead, sx + hx * hl * 0.92f + nx * hw * 0.55f - lr, sy + hy * hl * 0.92f + ny * hw * 0.55f - lr, lr * 2f, lr * 2f);
            g.FillEllipse(BHead, sx + hx * hl * 0.92f - nx * hw * 0.55f - lr, sy + hy * hl * 0.92f - ny * hw * 0.55f - lr, lr * 2f, lr * 2f);
            g.FillEllipse(BTail, sx - hx * hl * 0.94f + nx * hw * 0.6f - lr * 0.8f, sy - hy * hl * 0.94f + ny * hw * 0.6f - lr * 0.8f, lr * 1.6f, lr * 1.6f);
            g.FillEllipse(BTail, sx - hx * hl * 0.94f - nx * hw * 0.6f - lr * 0.8f, sy - hy * hl * 0.94f - ny * hw * 0.6f - lr * 0.8f, lr * 1.6f, lr * 1.6f);
            if (lights != 0)
            {
                float lb = Math.Max(1.6f, len * 0.17f);
                bool redOn = lights == 1 || lights == 3, blueOn = lights == 2 || lights == 3;
                if (lights == 3) { redOn = ((int)(age * 7.0)) % 2 == 0; blueOn = !redOn; }
                float ox = nx * hw * 0.42f, oy = ny * hw * 0.42f;
                if (redOn) { using (SolidBrush gl = new SolidBrush(Color.FromArgb(70, 255, 50, 40))) g.FillEllipse(gl, sx + ox - lb * 2.6f, sy + oy - lb * 2.6f, lb * 5.2f, lb * 5.2f); g.FillEllipse(BRed, sx + ox - lb, sy + oy - lb, lb * 2f, lb * 2f); }
                if (blueOn) { using (SolidBrush gl = new SolidBrush(Color.FromArgb(70, 70, 140, 255))) g.FillEllipse(gl, sx - ox - lb * 2.6f, sy - oy - lb * 2.6f, lb * 5.2f, lb * 5.2f); g.FillEllipse(BBlue, sx - ox - lb, sy - oy - lb, lb * 2f, lb * 2f); }
            }
        }

        // the Machine's own units in the city: a white patrol car with a light bar or an officer on foot, in a blue ring; the ones that have been sent drive their way over the streets
        void DrawAssets(Graphics g, Look look)
        {
            RoadNet net = map.Net;
            Color blue = Color.FromArgb(84, 163, 255);
            foreach (FieldAsset a in Ops.Pool[curCity])
            {
                if (!a.Placed) continue;
                float sx = (a.W.X - vx0) * zoom, sy = (a.W.Y - vy0) * zoom;
                bool go = a.Inc != null && a.Inc.State >= 3 && a.Inc.State <= 4;
                if (sx < -30f || sy < -30f || sx > f.W + 30f || sy > f.H + 30f) continue;
                bool down = Ops.Now < a.DownUntil;
                if (go && a.Path != null && !a.OnSite)
                {
                    // the way it is going, to the subject
                    List<PointF> route = new List<PointF>(); route.Add(new PointF(sx, sy));
                    for (int i = a.PathI; i < a.Path.Count; i++)
                    {
                        NetEdge e = net.E[a.Path[i][0]]; int n = a.Path[i][1] == 1 ? e.B : e.A;
                        route.Add(ToScreen(map.Px(net.NX[n]), map.Py(net.NY[n])));
                    }
                    if (route.Count > 1) using (Pen rp = new Pen(Color.FromArgb(200, blue), 2.2f)) { rp.DashStyle = DashStyle.Dash; g.DrawLines(rp, route.ToArray()); }
                }
                float r = (zoom >= 0.95f ? 6f * Math.Min(2f, 0.8f + 0.4f * zoom) : 5f);
                bool flip = ((int)(age * 5.0)) % 2 == 0;
                if (a.W.Car)
                {
                    float len = 4.5f * map.S * zoom * 1.15f * 1.25f + 5f;
                    r = len * 0.85f;
                    using (Pen p = new Pen(Color.FromArgb(go ? 200 : 110, body0(down, blue)), 1.2f)) g.DrawEllipse(p, sx - r, sy - r, r * 2f, r * 2f);
                    DrawCar(g, sx, sy, a.W.Hx, a.W.Hy, len, len * 0.44f, down ? BDown : BPatrol, go && !a.OnSite ? (flip ? 1 : 2) : go ? 3 : 0);
                }
                else
                {
                    using (Pen p = new Pen(Color.FromArgb(go ? 220 : 130, body0(down, blue)), 1.4f)) g.DrawEllipse(p, sx - 6f, sy - 6f, 12f, 12f);
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(240, body0(down, blue)))) g.FillEllipse(b, sx - 3f, sy - 3f, 6f, 6f);
                    r = 6f;
                }
                if (zoom >= 0.95f || go || down)
                {
                    string t = a.Id + (down ? "  OUT OF SERVICE" : go ? (a.OnSite ? "  ON SCENE" : "  EN ROUTE") : "");
                    SizeF sz = g.MeasureString(t, look.Tiny);
                    using (SolidBrush plate = new SolidBrush(Color.FromArgb(150, 0, 0, 0))) g.FillRectangle(plate, sx + r + 4f, sy - 8f, sz.Width, 14f);
                    using (SolidBrush b = new SolidBrush(down ? Pal.Red : blue)) g.DrawString(t, look.Tiny, b, sx + r + 4f, sy - 9f);
                }
            }
        }

        // one incident on the streets: where it is and how far along
        void DrawIncident(Graphics g, Look look, Incident inc)
        {
            PointF p = ToScreen(inc.Subj.X, inc.Subj.Y);
            if (p.X < -300f || p.Y < -300f || p.X > f.W + 300f || p.Y > f.H + 300f) return;
            bool isFocus = inc == focus;
            Color c = inc.State == 5 ? (inc.Result.StartsWith("NO MATCH") ? Pal.Muted : inc.Result.StartsWith("CONTACT") ? Pal.Yellow : Pal.Green) : SevColor(inc.Sev);
            double st = inc.Elapsed;
            float pulse = 1f + 0.12f * (float)Math.Sin(age * 5.0);
            if (inc.State <= 1)
            {
                // somebody to be placed by the cell towers, and compared with the target
                float a = Math.Min(1f, (float)(st / 0.8));
                for (int k = 0; k < 3 && inc.Towers != null; k++)
                {
                    PointF tp = ToScreen(inc.Towers[k].X, inc.Towers[k].Y);
                    using (Pen lp = new Pen(Color.FromArgb((int)(150 * a), 90, 200, 255), 1.2f)) { lp.DashStyle = DashStyle.Dash; lp.DashOffset = (float)(-age * 6.0); g.DrawLine(lp, tp, p); }
                    PointF[] tri = { new PointF(tp.X, tp.Y - 6f), new PointF(tp.X + 5f, tp.Y + 4f), new PointF(tp.X - 5f, tp.Y + 4f) };
                    using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(220 * a), 90, 200, 255))) g.FillPolygon(b, tri);
                    if (isFocus || zoom > 1.2f) using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(170 * a), 90, 200, 255))) g.DrawString("CELL " + (1000 + (inc.Id * 7 + k * 137) % 9000) + "  -" + (62 + (inc.Id + k * 5) % 30) + " DBM", look.Tiny, b, tp.X + 8f, tp.Y - 6f);
                }
                float rr = (zoom > 1.2f ? 34f : 13f) * pulse;
                using (Pen e = new Pen(Color.FromArgb((int)(230 * a), c), 2f)) g.DrawEllipse(e, p.X - rr, p.Y - rr, rr * 2f, rr * 2f);
                string t1 = inc.State == 0 ? inc.Tag + "  //  UNIDENTIFIED SIGNAL" : (inc.P > 0.8f ? (inc.Fp ? "NO MATCH  " : "MATCH  ") + (int)(inc.Compare * 1000f) / 10f + "%" : "COMPARING  " + (int)(inc.P * inc.Compare * 100f) + "%") + "  //  " + inc.Tag;
                DrawTag(g, look, p, rr, t1, inc.State == 1 && inc.P > 0.8f && inc.Fp ? Pal.Red : c, inc.State == 1 ? inc.P * (inc.Fp ? 1f : 1f) : -1f);
                return;
            }
            float h = (zoom > 1.2f ? 24f : 11f) * pulse;
            if (inc.State == 4)
            {
                // the assets are closing in: a ring round the place, turning red and blue
                float cr = (zoom > 1.2f ? 90f : 40f) * (1f + 0.06f * (float)Math.Sin(age * 6.0));
                bool flip = ((int)(age * 4.0)) % 2 == 0;
                using (Pen cp = new Pen(Color.FromArgb(210, flip ? Pal.Red : Pal.Blue), 2f)) { cp.DashStyle = DashStyle.Dash; cp.DashOffset = (float)(age * 3.0); g.DrawEllipse(cp, p.X - cr, p.Y - cr, cr * 2f, cr * 2f); }
            }
            float closing = inc.State == 2 ? 1f - Smooth((float)(st / 3.5)) : 0f;
            h += 40f * closing * (zoom > 1.2f ? 1f : 0.3f);
            using (Pen pen = new Pen(Color.FromArgb(240, c), isFocus ? 2.4f : 1.8f)) Brackets(g, pen, p.X, p.Y, h);
            if (isFocus) using (Pen pen = new Pen(Color.FromArgb(120, c), 1f)) { g.DrawLine(pen, p.X - h - 24f, p.Y, p.X - h - 4f, p.Y); g.DrawLine(pen, p.X + h + 4f, p.Y, p.X + h + 24f, p.Y); g.DrawLine(pen, p.X, p.Y - h - 24f, p.X, p.Y - h - 4f); g.DrawLine(pen, p.X, p.Y + h + 4f, p.X, p.Y + h + 24f); }
            string head = inc.Tag + "  " + inc.Kind;
            string sub = inc.State == 5 ? inc.Result : inc.State == 2 ? "TRACKING  " + inc.Name : inc.Line;
            DrawTag(g, look, p, h, head, c, -1f);
            using (SolidBrush plate = new SolidBrush(Color.FromArgb(150, 0, 0, 0)))
            using (SolidBrush b = new SolidBrush(inc.State == 5 ? c : Pal.Pale))
            {
                SizeF sz = g.MeasureString(sub, look.Tiny);
                g.FillRectangle(plate, p.X + h + 8f, p.Y - 6f, sz.Width, 14f);
                g.DrawString(sub, look.Tiny, b, p.X + h + 8f, p.Y - 7f);
            }
        }

        void DrawTag(Graphics g, Look look, PointF p, float h, string text, Color c, float bar)
        {
            SizeF sz = g.MeasureString(text, look.Small);
            using (SolidBrush plate = new SolidBrush(Color.FromArgb(180, 0, 0, 0))) g.FillRectangle(plate, p.X + h + 8f, p.Y - 24f, Math.Max(sz.Width, 150f) + 6f, bar >= 0f ? 36f : 18f);
            using (SolidBrush b = new SolidBrush(c)) g.DrawString(text, look.Small, b, p.X + h + 10f, p.Y - 23f);
            if (bar >= 0f)
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(70, 255, 255, 255))) g.FillRectangle(b, p.X + h + 10f, p.Y - 1f, 150f, 4f);
                using (SolidBrush b = new SolidBrush(c)) g.FillRectangle(b, p.X + h + 10f, p.Y - 1f, 150f * Math.Min(1f, bar), 4f);
            }
        }

        // the banner at the top: what the Machine is looking at now
        void DrawFocusBanner(Graphics g, Look look)
        {
            if (focus == null) { DrawBanner(g, look, "WATCHING " + Cities.All[curCity].Full, Ops.OpenCount + " INCIDENTS OPEN IN THE WORLD", Pal.Green); return; }
            string city = Cities.All[curCity].Full;
            Color c = focus.State == 5 ? Pal.Green : SevColor(focus.Sev);
            string l1, l2;
            switch (focus.State)
            {
                case 0: l1 = "DETECTED  //  " + city; l2 = focus.Tag + "  //  AN UNIDENTIFIED SIGNAL"; break;
                case 1: l1 = "IDENTIFYING  //  " + city; l2 = "COMPARING " + focus.Num + " WITH THE RECORD  " + (int)(focus.P * focus.Compare * 100f) + "%"; break;
                case 2: l1 = "TRACKING  //  " + focus.Kind; l2 = focus.Tag + "  //  " + focus.Name + "  //  SOURCES MATCHED " + (int)(focus.P * 100f) + "%"; break;
                case 3:
                    l1 = (focus.Heat > 0 ? "PURSUIT  //  " : "RESPONDING  //  ") + focus.Kind;
                    l2 = focus.Tag + "  //  " + (focus.Heat > 0 ? Ops.HeatName[focus.Heat] + (focus.Air.Count > 0 ? "  //  " + Ops.AirSummary(focus) : "") : focus.Line); break;
                case 4: l1 = "INTERCEPT  //  " + focus.Kind; l2 = focus.Tag + "  //  " + focus.Line; break;
                default: l1 = focus.Result; l2 = focus.Tag + "  //  " + city; break;
            }
            if (focus.Heat > 0 && focus.State >= 3 && focus.State <= 4) c = Pal.Red;
            DrawBanner(g, look, l1, l2, c);
            if (focus.Heat > 0 && focus.State <= 4)
            {
                float x0 = 640f, x1 = f.W - 480f, w = Math.Min(x1 - x0, 760f), bx = (x0 + x1) / 2f - w / 2f;
                float sx = bx + w - 124f;
                DrawStars(g, sx, 56f, 9f, focus.Heat, focus.State <= 4);
                string hn = Ops.HeatName[focus.Heat];
                using (SolidBrush b = new SolidBrush(c)) g.DrawString("PURSUIT LEVEL " + focus.Heat, look.Tiny, b, sx, 74f);
            }
        }

        // every open incident, left, under the lock box
        void DrawIncidentList(Graphics g, Look look)
        {
            float x = 36f, y = 240f, w = 470f, rh = 24f;
            List<Incident> show = new List<Incident>();
            foreach (Incident i in Ops.Active) show.Add(i);
            show.Sort(delegate (Incident a, Incident b) { return a.Born.CompareTo(b.Born); });
            int n = Math.Min(show.Count, 9);
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(150, 0, 10, 16))) g.FillRectangle(bg, x, y, w, 30f + Math.Max(1, n) * rh + 6f);
            using (Pen e = new Pen(Color.FromArgb(120, Pal.Green), 1f)) g.DrawRectangle(e, x, y, w, 30f + Math.Max(1, n) * rh + 6f);
            using (SolidBrush b = new SolidBrush(Pal.Green)) g.DrawString("OPEN INCIDENTS  " + Ops.OpenCount + "   UNITS OUT  " + Ops.Deployed, look.Tiny, b, x + 10f, y + 8f);
            if (n == 0) using (SolidBrush b = new SolidBrush(Pal.Muted)) g.DrawString("NOTHING OPEN", look.Small, b, x + 10f, y + 32f);
            for (int i = 0; i < n; i++)
            {
                Incident inc = show[i];
                float ry = y + 30f + i * rh;
                Color c = inc.State == 5 ? Pal.Muted : SevColor(inc.Sev);
                if (inc == focus) using (SolidBrush hi = new SolidBrush(Color.FromArgb(50, c))) g.FillRectangle(hi, x + 2f, ry - 2f, w - 4f, rh);
                using (SolidBrush b = new SolidBrush(c)) g.FillRectangle(b, x + 8f, ry, 4f, rh - 6f);
                using (SolidBrush b = new SolidBrush(inc.State == 5 ? Pal.Muted : Pal.Pale)) g.DrawString(inc.Tag.Substring(4) + "  " + Ops.CityOf(inc) + "  P" + inc.Sev + "  " + Ops.StateName[inc.State], look.Small, b, x + 20f, ry);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(inc.State == 5 ? 150 : 255, c))) g.DrawString(inc.Team.Count > 0 ? inc.Team.Count + "/" + inc.Needed : "", look.Small, b, x + w - 46f, ry);
                if (inc.Heat > 0 && inc.State < 5) DrawStars(g, x + w - 140f, ry + 7f, 5f, inc.Heat, false);
            }
        }

        // ---- what is sent after somebody who is not caught: more units, a helicopter, a roadblock, a tactical unit

        // the level of the pursuit as five bars; while somebody is on the run they flash red and blue
        void DrawStars(Graphics g, float x, float cy, float r, int level, bool flash)
        {
            bool flip = ((int)(age * 3.0)) % 2 == 0;
            for (int k = 0; k < 5; k++)
            {
                bool on = k < level;
                Color fc = flash ? (flip ? Pal.Red : Color.FromArgb(70, 140, 255)) : Pal.Yellow;
                float bh = r * (0.9f + 0.4f * k), bx = x + k * (r * 0.9f + 3f), by = cy + r * 1.1f - bh;
                if (on) using (SolidBrush b = new SolidBrush(fc)) g.FillRectangle(b, bx, by, r * 0.9f, bh);
                using (Pen p = new Pen(on ? Color.FromArgb(240, 255, 255, 255) : Color.FromArgb(110, 150, 150, 150), 1.1f)) g.DrawRectangle(p, bx, by, r * 0.9f, bh);
            }
        }

        void DrawAir(Graphics g, Look look)
        {
            foreach (Incident inc in Ops.Active)
            {
                if (inc.City != curCity || !inc.Live || inc.Subj == null) continue;
                PointF p = ToScreen(inc.Subj.X, inc.Subj.Y);
                float m2s = map.S * zoom;
                if (inc.Fleeing && inc.Heat >= 4 && inc.RbSet) DrawRoadblock(g, look, inc, m2s);
                if (inc.Fleeing && inc.Heat >= 5 && inc.State >= 3) DrawTactical(g, look, inc, p, m2s);
                if (inc.State == 5) continue;
                foreach (AirUnit u in inc.Air)
                {
                    double t = Ops.Now - u.T0;
                    if (t >= 0.0) DrawHeli(g, look, u, p, m2s, t);
                }
            }
        }

        // the stop sticks across the street, a patrol car on each side
        void DrawRoadblock(Graphics g, Look look, Incident inc, float m2s)
        {
            PointF c = ToScreen(inc.RbX, inc.RbY);
            if (c.X < -200f || c.Y < -200f || c.X > f.W + 200f || c.Y > f.H + 200f) return;
            float dx = inc.RbDx, dy = inc.RbDy, nx = -dy, ny = dx;
            float half = Math.Max(inc.RbW, 7f) * 0.5f * m2s + 3f;
            float len = 4.5f * m2s * 1.15f * 1.25f + 5f;
            bool flip = ((int)(age * 5.0)) % 2 == 0;
            using (Pen sp = new Pen(Color.FromArgb(235, 255, 190, 40), 2.4f))
            {
                g.DrawLine(sp, c.X - nx * half, c.Y - ny * half, c.X + nx * half, c.Y + ny * half);
                for (float k = -half; k <= half; k += 3.5f) g.DrawLine(sp, c.X + nx * k, c.Y + ny * k, c.X + nx * k - dx * 3.5f, c.Y + ny * k - dy * 3.5f);
            }
            float cx0 = c.X - dx * len * 0.9f, cy0 = c.Y - dy * len * 0.9f;
            DrawCar(g, cx0 + nx * (half + len * 0.2f), cy0 + ny * (half + len * 0.2f), -dx * 0.9f + nx * 0.35f, -dy * 0.9f + ny * 0.35f, len, len * 0.44f, BPatrol, flip ? 1 : 2);
            DrawCar(g, cx0 - nx * (half + len * 0.2f), cy0 - ny * (half + len * 0.2f), -dx * 0.9f - nx * 0.35f, -dy * 0.9f - ny * 0.35f, len, len * 0.44f, BPatrol, flip ? 2 : 1);
            Plate(g, look, c.X + nx * (half + len) + 6f, c.Y + ny * (half + len) - 7f, inc.RbHit ? "STOP STICKS HIT" : "ROADBLOCK  STOP STICKS", inc.RbHit ? Pal.Green : Pal.Yellow);
        }

        // three dark vehicles take up their places round the stopped vehicle
        void DrawTactical(Graphics g, Look look, Incident inc, PointF p, float m2s)
        {
            double t = Ops.Now - inc.HeatT0;
            float a = Smooth((float)Math.Min(1.0, t / 5.0));
            float hx = inc.Subj.Hx, hy = inc.Subj.Hy, nx = -hy, ny = hx;
            float len = 4.5f * m2s * 1.15f * 1.3f + 5f, d = (1f - a) * 90f * Math.Max(0.5f, m2s) + len * 0.95f;
            bool flip = ((int)(age * 6.0)) % 2 == 0;
            DrawCar(g, p.X + hx * d, p.Y + hy * d, -hx, -hy, len, len * 0.46f, BTac, flip ? 1 : 2);
            DrawCar(g, p.X - hx * d, p.Y - hy * d, hx, hy, len, len * 0.46f, BTac, flip ? 2 : 1);
            DrawCar(g, p.X + nx * (d * 0.8f), p.Y + ny * (d * 0.8f), -nx * 0.6f + hx * 0.8f, -ny * 0.6f + hy * 0.8f, len, len * 0.46f, BTac, 3);
            if (t > 2.0) Plate(g, look, p.X + len + 12f, p.Y + len * 0.8f, "TAC-1  BOXING IN", Pal.Red);
        }

        // circles over the subject with a searchlight on them
        void DrawHeli(Graphics g, Look look, AirUnit u, PointF p, float m2s, double t)
        {
            float rs = Math.Max(80f, 150f * m2s), far = Math.Max(f.W * 0.7f, 2200f * m2s), ang0 = u.Seed * 6.283f;
            double inT = 7.0; float dir = u.Seed < 0.5f ? 1f : -1f;
            float dist = t < inT ? Lerp(far, rs, Smooth((float)(t / inT))) : rs + 10f * (float)Math.Sin(t * 0.8);
            float ang = ang0 + (t > inT ? (float)((t - inT) * 0.55) * dir : 0f);
            PointF h = new PointF(p.X + (float)Math.Cos(ang) * dist, p.Y + (float)Math.Sin(ang) * dist);
            float hd = ang + dir * 1.5708f; if (t < inT) hd = ang + 3.1416f;
            if (t > 1.0)
            {
                float nx = -(h.Y - p.Y), ny = h.X - p.X, nl = (float)Math.Sqrt(nx * nx + ny * ny); if (nl < 1f) nl = 1f; nx = nx / nl * 22f; ny = ny / nl * 22f;
                using (GraphicsPath cone = new GraphicsPath())
                {
                    cone.AddPolygon(new PointF[] { h, new PointF(p.X + nx, p.Y + ny), new PointF(p.X - nx, p.Y - ny) });
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(44, 255, 250, 210))) g.FillPath(b, cone);
                }
                using (SolidBrush b = new SolidBrush(Color.FromArgb(50, 255, 250, 210))) g.FillEllipse(b, p.X - 26f, p.Y - 18f, 52f, 36f);
            }
            float k = Math.Max(0.8f, Math.Min(1.6f, 0.7f + 0.5f * zoom));
            using (SolidBrush b = new SolidBrush(Color.FromArgb(70, 0, 0, 0))) g.FillEllipse(b, h.X + 10f * k, h.Y + 16f * k, 22f * k, 9f * k);
            GraphicsState st = g.Save();
            g.TranslateTransform(h.X, h.Y); g.RotateTransform(hd * 57.2958f); g.ScaleTransform(k, k);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(235, 40, 48, 60))) g.FillEllipse(b, -10f, -5f, 20f, 10f);
            using (Pen pn = new Pen(Color.FromArgb(235, 230, 238, 245), 1.4f)) { g.DrawEllipse(pn, -10f, -5f, 20f, 10f); g.DrawLine(pn, -10f, 0f, -24f, 0f); g.DrawLine(pn, -24f, -4f, -24f, 4f); }
            g.Restore(st);
            // the rotor: a blur and two blades
            float ra = (float)(t * 38.0);
            using (Pen pn = new Pen(Color.FromArgb(55, 230, 238, 245), 1f)) g.DrawEllipse(pn, h.X - 15f * k, h.Y - 15f * k, 30f * k, 30f * k);
            using (Pen pn = new Pen(Color.FromArgb(170, 230, 238, 245), 1.6f)) for (int b2 = 0; b2 < 2; b2++) { float a2 = ra + b2 * 3.1416f; g.DrawLine(pn, h.X, h.Y, h.X + (float)Math.Cos(a2) * 15f * k, h.Y + (float)Math.Sin(a2) * 15f * k); }
            bool flip = ((int)(age * 4.0)) % 2 == 0;
            using (SolidBrush b = new SolidBrush(flip ? Pal.Red : Color.FromArgb(70, 140, 255))) g.FillEllipse(b, h.X - 2.5f, h.Y - 2.5f, 5f, 5f);
            Plate(g, look, h.X + 20f * k, h.Y - 8f, u.Id + (t < inT ? "  INBOUND" : "  OVERHEAD"), Pal.Yellow);
        }

        void Plate(Graphics g, Look look, float x, float y, string text, Color c)
        {
            SizeF sz = g.MeasureString(text, look.Tiny);
            using (SolidBrush plate = new SolidBrush(Color.FromArgb(150, 0, 0, 0))) g.FillRectangle(plate, x, y, sz.Width, 14f);
            using (SolidBrush b = new SolidBrush(c)) g.DrawString(text, look.Tiny, b, x, y - 1f);
        }

        // ---- the world

        void DrawWorld(Graphics g, Look look)
        {
            float W = f.W, H = f.H;
            WorldMap.Draw(g, W, H, wlon, wlat, wppd, true);
            // the line of the flight
            if (flying && dstCity >= 0)
            {
                PointF a = WorldMap.ToScreen(fromLon, fromLat, wlon, wlat, wppd, W, H), b = WorldMap.ToScreen(toLon, toLat, wlon, wlat, wppd, W, H);
                if (Math.Abs(a.X) < 1e6f && Math.Abs(b.X) < 1e6f)
                    using (Pen p = new Pen(Color.FromArgb(120, Pal.Yellow), 1.4f)) { p.DashStyle = DashStyle.Dash; g.DrawLine(p, a, b); }
            }
            DrawPins(g, look, wlon, wlat, wppd);
            DrawWorldBanner(g, look);
        }

        // the cities and what is happening in them
        void DrawPins(Graphics g, Look look, double wlon, double wlat, float wppd)
        {
            float W = f.W, H = f.H;
            for (int c = 0; c < Cities.All.Count; c++)
            {
                if (!Cities.Visible(c)) continue;
                CityInfo ci = Cities.All[c];
                PointF p = WorldMap.ToScreen(ci.Lon, ci.Lat, wlon, wlat, wppd, W, H);
                if (p.X < -60f || p.Y < -60f || p.X > W + 60f || p.Y > H + 60f) continue;
                int open = 0, top = 0;
                foreach (Incident i in Ops.Active) if (i.City == c && i.State < 5) { open++; top = Math.Max(top, i.Sev); }
                Color col = open == 0 ? Pal.Blue : SevColor(top);
                float s = wppd > 100f ? Math.Min(40f, 6f + wppd * 0.04f) : 5f;
                using (Pen e = new Pen(Color.FromArgb(220, col), 1.6f)) g.DrawEllipse(e, p.X - s, p.Y - s, s * 2f, s * 2f);
                using (SolidBrush b = new SolidBrush(col)) g.FillEllipse(b, p.X - 2.5f, p.Y - 2.5f, 5f, 5f);
                if (open > 0)
                {
                    float rr = s + 6f + 14f * (float)((age * 0.8 + c * 0.37) % 1.0);
                    using (Pen e = new Pen(Color.FromArgb((int)(200 * (1.0 - (rr - s - 6f) / 14f)), col), 1.6f)) g.DrawEllipse(e, p.X - rr, p.Y - rr, rr * 2f, rr * 2f);
                }
                string t = ci.Code + "  " + ci.Name + (open > 0 ? "   " + open + " OPEN" : "");
                using (SolidBrush plate = new SolidBrush(Color.FromArgb(150, 0, 0, 0))) { SizeF sz = g.MeasureString(t, look.Tiny); g.FillRectangle(plate, p.X + s + 4f, p.Y - 8f, sz.Width, 14f); }
                using (SolidBrush b = new SolidBrush(open > 0 ? col : Pal.Muted)) g.DrawString(t, look.Tiny, b, p.X + s + 4f, p.Y - 9f);
            }
        }

        void DrawWorldBanner(Graphics g, Look look)
        {
            string l1, l2;
            if (flying && dstCity >= 0 && focus != null) { l1 = "TRANSIT  //  " + Cities.All[dstCity].Full; l2 = focus.Tag + "  //  " + focus.Kind + "  //  PRIORITY " + focus.Sev; }
            else if (flying) { l1 = "SURVEYING THE WORLD"; l2 = Ops.OpenCount + " INCIDENTS OPEN"; }
            else { l1 = "SURVEYING THE WORLD"; l2 = "LISTENING  //  " + Cities.All.Count + " CITIES  //  " + Ops.OpenCount + " INCIDENTS OPEN"; }
            if (flying && dstCity >= 0 && maps.ContainsKey(dstCity) && maps[dstCity].Img == null && age - flightT0 >= flightDur) l2 = "ACQUIRING IMAGERY OF " + Cities.All[dstCity].Full + new string('.', (int)(age * 3) % 4);
            DrawBanner(g, look, l1, l2, flying ? Pal.Yellow : Pal.Green);
            DrawIncidentList(g, look);
        }

        // ---- the panels

        // the subject's file, top right
        void DrawFile(Graphics g, Look look, Incident inc, float a)
        {
            float x = f.W - 460f, y = 36f, w = 424f, h = 258f;
            Color c = SevColor(inc.Sev);
            using (SolidBrush bg = new SolidBrush(Color.FromArgb((int)(185 * a), 0, 10, 16))) g.FillRectangle(bg, x, y, w, h);
            using (Pen e = new Pen(Color.FromArgb((int)(220 * a), c), 1f)) g.DrawRectangle(e, x, y, w, h);
            double since = Math.Max(0.0, Ops.Now - inc.Born);
            CultureInfo ci = CultureInfo.InvariantCulture;
            string[] lines = {
                "NAME      " + inc.Name, "TYPE      " + inc.Kind, "WHERE     " + Cities.All[inc.City].Full + "  " + Intel.SubWhere.Replace(Ops.CityOf(inc) + " ", ""),
                "SPEED     " + (inc.Subj != null ? inc.Subj.V * inc.Subj.Slow : 0f).ToString("0.0", ci) + " M/S" + (inc.Fleeing ? "  IN A VEHICLE" : ""), "FOLLOWED  " + ((int)since / 60).ToString("00", ci) + ":" + ((int)since % 60).ToString("00", ci), "SOURCE    " + (inc.Source.Length > 30 ? inc.Source.Substring(0, 30) : inc.Source) };
            using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(255 * a), Pal.Green))) g.DrawString("SUBJECT  //  " + inc.Tag + "  //  PRIORITY " + inc.Sev, look.Tiny, b, x + 14f, y + 10f);
            using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(255 * a), c))) g.DrawString(inc.Num, g.MeasureString(inc.Num, look.Big).Width > w - 20f ? look.Mid : look.Big, b, x + 12f, y + 28f);
            for (int i = 0; i < lines.Length; i++) using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(255 * a), Pal.Pale))) g.DrawString(lines[i], look.Term, b, x + 14f, y + 96f + i * 24f);
        }

        // the terminal that breaks into the phone, step by step
        void DrawHack(Graphics g, Look look, Incident inc, float a)
        {
            float x = f.W - 460f, y = 312f, w = 424f, h = 360f;
            float prog = inc.P;
            using (SolidBrush bg = new SolidBrush(Color.FromArgb((int)(190 * a), 0, 8, 6))) g.FillRectangle(bg, x, y, w, h);
            using (Pen e = new Pen(Color.FromArgb((int)(200 * a), Pal.Green), 1f)) g.DrawRectangle(e, x, y, w, h);
            using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(255 * a), Pal.Green))) g.DrawString("DATA FUSION  //  SOURCES", look.Tiny, b, x + 14f, y + 10f);
            int shown = 0; while (shown < inc.HackText.Length && prog >= inc.HackAt[shown]) shown++;
            int rows = 15, from = Math.Max(0, shown - rows);
            for (int i = from; i < shown; i++)
            {
                Color col = Color.FromArgb(150, 200, 180);
                string line = inc.HackText[i];
                if (line.StartsWith("[+]")) col = Color.FromArgb(120, 255, 150); else if (line.StartsWith("[-]")) col = Color.FromArgb(255, 190, 80);
                using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(255 * a), col))) g.DrawString(line.Length > 52 ? line.Substring(0, 52) : line, look.Term, b, x + 14f, y + 34f + (i - from) * 20f);
            }
            float shownProg = prog > 0.36f && prog < 0.5f ? 0.34f : prog;
            using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(70 * a), 255, 255, 255))) g.FillRectangle(b, x + 14f, y + h - 30f, w - 28f, 8f);
            using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(255 * a), shownProg >= 0.99f ? Pal.Green : Pal.Red))) g.FillRectangle(b, x + 14f, y + h - 30f, (w - 28f) * Math.Max(0f, Math.Min(1f, shownProg)), 8f);
            using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(255 * a), Pal.Pale))) g.DrawString("SOURCES MATCHED " + (int)(shownProg * 100f) + "%", look.Tiny, b, x + 14f, y + h - 50f);
        }

        // the response: the assets that have been sent and where they are
        void DrawResponse(Graphics g, Look look, Incident inc, float a)
        {
            float x = f.W - 460f, y = 312f, w = 424f, h = 360f;
            Color col = inc.State == 5 ? Pal.Green : Pal.Blue;
            using (SolidBrush bg = new SolidBrush(Color.FromArgb((int)(190 * a), 0, 8, 14))) g.FillRectangle(bg, x, y, w, h);
            using (Pen e = new Pen(Color.FromArgb((int)(220 * a), col), 1f)) g.DrawRectangle(e, x, y, w, h);
            using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(255 * a), Pal.Green))) g.DrawString("RESPONSE  //  " + inc.Tag, look.Tiny, b, x + 14f, y + 10f);
            using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(255 * a), col))) g.DrawString(inc.State == 5 ? "CLOSED" : inc.State == 4 ? "ON SCENE" : inc.Heat > 0 ? "PURSUIT" : "DISPATCHED", look.Big, b, x + 12f, y + 28f);
            using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(255 * a), Pal.Pale))) g.DrawString("REQUIRED   " + inc.Needed + "    DISPATCHED   " + inc.Team.Count + (inc.Tries > 0 ? "    ESCAPES   " + inc.Tries : ""), look.Term, b, x + 14f, y + 100f);
            float yy = y + 132f;
            foreach (FieldAsset s in inc.Team)
            {
                string eta;
                if (s.OnSite || (!inc.Live && Ops.Now >= s.ArriveAt)) eta = "ON SCENE";
                else if (inc.Live && s.Path != null) eta = "ETA " + (int)(Math.Max(0f, s.PathLen - PathDone(s)) / Math.Max(1f, s.Speed) + 1f) + " S";
                else eta = "ETA " + (int)Math.Max(1.0, s.ArriveAt - age) + " S";
                using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(255 * a), eta == "ON SCENE" ? Pal.Green : Pal.Blue))) g.DrawString(s.Id + "   " + eta, look.Term, b, x + 14f, yy);
                yy += 22f;
                if (yy > y + h - 90f) break;
            }
            foreach (AirUnit u in inc.Air)
            {
                if (yy > y + h - 90f) break;
                string st = "HELICOPTER OVERHEAD";
                using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(255 * a), Pal.Yellow))) g.DrawString(u.Id + "   " + st, look.Term, b, x + 14f, yy);
                yy += 22f;
            }
            if (inc.Heat >= 4 && yy <= y + h - 90f) { using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(255 * a), Pal.Yellow))) g.DrawString(inc.RbHit ? "ROADBLOCK   STOP STICKS HIT" : "ROADBLOCK   AHEAD", look.Term, b, x + 14f, yy); yy += 22f; }
            if (inc.Heat >= 5 && yy <= y + h - 90f) { using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(255 * a), Pal.Red))) g.DrawString("TAC-1   BOXING IN", look.Term, b, x + 14f, yy); yy += 22f; }
            if (inc.Team.Count == 0 && inc.Air.Count == 0) using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(255 * a), Pal.Yellow))) g.DrawString("NO UNIT FREE, WAITING", look.Term, b, x + 14f, yy);
            using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(255 * a), inc.State == 5 ? Pal.Green : Pal.Yellow))) g.DrawString(inc.State == 5 ? inc.Result : inc.Line, look.Small, b, x + 14f, y + h - 70f);
            float p = inc.State == 4 ? inc.P : inc.State == 5 ? 1f : 0f;
            using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(70 * a), 255, 255, 255))) g.FillRectangle(b, x + 14f, y + h - 34f, w - 28f, 8f);
            using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(255 * a), col))) g.FillRectangle(b, x + 14f, y + h - 34f, (w - 28f) * p, 8f);
        }
    }
}
