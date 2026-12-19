// Hacker Lock only: the Machine watching a real map (Switzerland, or wherever you are in the world).
// The numbers under watch are people in and around the real cities, linked by a road-like network.
// The Machine picks out a threat, works out a response and sends assets across the network to neutralise it.
// It plugs into the shared SaverForm through partial methods; the map data is in WorldMap.cs.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;

namespace Lock
{
    // A pulse of activity travelling along one link, and on along the next ones.
    class Spark
    {
        public int A, B, Hops;
        public float T, Len;
        public float V;   // pixels per frame
    }

    // An asset on its way through the network to a threat, or back home.
    class Agent
    {
        public string Label;
        public int Home;
        public List<int> Path = new List<int>();
        public float T, V;   // position along the path (in links) and speed in links per frame
        public bool Returning, Arrived, Gone;
    }

    // One threat from the moment the Machine flags it until it is dealt with.
    class Incident
    {
        public int Subject, Stage;   // 0 locking on, 1 calculating response, 2 assets en route, 3 neutralising, 4 neutralised
        public DateTime StageStart;
        public string Kind, Place;
        public double Conf;
        public bool Recruit;
        public float Pct;            // how far the neutralising has got, 0..1
        public List<int> Candidates = new List<int>();   // the assets the Machine is weighing up
        public List<Agent> Agents = new List<Agent>();
    }

    partial class SaverForm
    {
        static readonly Color Muted = Color.FromArgb(150, 172, 192);
        static readonly string[] ThreatKinds = {
            "VIOLENT CRIME IN PROGRESS", "ARMED ROBBERY PLANNED", "CONTRACT KILLING PLOT", "TERRORIST CELL ACTIVE", "HOSTAGE SITUATION",
            "BOMB THREAT", "KIDNAPPING IN PROGRESS", "ASSASSINATION ATTEMPT", "ARMS DEAL", "CYBER INTRUSION"
        };
        static readonly string[] StageText = { "LOCKING ON", "CALCULATING RESPONSE", "ASSETS EN ROUTE", "NEUTRALIZING", "NEUTRALIZED" };
        static readonly double[] StageSecs = { 3.2, 2.6, 0, 7.0, 4.5 };

        // the map and where it is centred
        Where spot;
        float mapK, mapX0, mapY0, mapTop, mapBottom;   // pixels per degree of latitude, and the map's edges
        double vLon0, vLat1, cosLat, lonSpan, latSpan;
        readonly List<PointF[]> wLand = new List<PointF[]>();
        readonly List<bool> wHome = new List<bool>();
        readonly List<PointF[]> wLakes = new List<PointF[]>();
        readonly List<object[]> wCountryLabels = new List<object[]>();   // text, position, is it home
        int hubEnd;
        Bitmap landBmp;   // the map, painted once, with a margin all round for the camera's slow zoom
        int landPadX, landPadY;
        bool watchMain;
        int seenLocation;

        // the watch
        readonly List<Spark> sparks = new List<Spark>();
        readonly List<Incident> incidents = new List<Incident>();
        readonly List<Agent> agents = new List<Agent>();
        readonly List<int> busyAssets = new List<int>();
        DateTime nextIncident, nextNumber;
        int maxIncidents, sparkTarget, resolved, numbersToday;
        long analyzed;

        // ------------------------------------------------------------------ building the map

        PointF Proj(double lon, double lat)
        {
            return new PointF(mapX0 + (float)((lon - vLon0) * cosLat) * mapK, mapY0 + (float)(vLat1 - lat) * mapK);
        }

        static float Gap(float ax, float ay, float bx, float by)
        {
            float dx = ax - bx, dy = ay - by;
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        partial void BuildWatch(bool main)
        {
            watchMain = main; seenLocation = World.LocationVersion;
            sparks.Clear(); incidents.Clear(); agents.Clear(); busyAssets.Clear();
            DateTime now = DateTime.UtcNow;
            nextIncident = now.AddSeconds(2.5);
            nextNumber = now.AddSeconds(rnd.Next(3, 7));
            maxIncidents = main ? 1 : 2;
            sparkTarget = main ? 16 : 34;
            resolved = rnd.Next(30, 90); numbersToday = rnd.Next(8, 40);
            analyzed = 4800000 + rnd.Next(0, 90000);

            World.Load();
            World.RefreshFromWindows();
            spot = World.Resolve();

            // the view: a country that is not huge fills the screen, otherwise the screen is centred on where you are
            float regionW = gx1 - gx0, regionH = Height - 215 - 104;
            double aspect = regionW / regionH;
            double clat = spot.Lat, clon = spot.Lon;
            double span = 3.4;
            if (spot.FitCountry && spot.Home != null)
            {
                Country h = spot.Home;
                clat = (h.MinLat + h.MaxLat) / 2; clon = (h.MinLon + h.MaxLon) / 2;
                double cosC = Math.Max(0.2, Math.Cos(clat * Math.PI / 180.0));
                span = Math.Max((h.MaxLat - h.MinLat) * 1.1, (h.MaxLon - h.MinLon) * 1.1 * cosC / aspect);
            }
            latSpan = Math.Max(0.8, Math.Min(8.0, span));
            cosLat = Math.Max(0.2, Math.Cos(clat * Math.PI / 180.0));
            lonSpan = latSpan * aspect / cosLat;
            mapK = (float)(regionH / latSpan);
            mapX0 = gx0; mapY0 = 104;
            vLon0 = clon - lonSpan / 2; vLat1 = clat + latSpan / 2;
            mapTop = 112; mapBottom = 104 + regionH - 6;

            ProjectLand();
            World.LoadDetail(vLon0 - lonSpan * 0.3, vLat1 - latSpan * 1.3, vLon0 + lonSpan * 1.3, vLat1 + latSpan * 0.3);
            BakeLand(main ? 0.6f : 1f);

            // the cities that are on the screen, biggest first, kept apart from each other
            int hubCap = main ? 30 : 70, labelled = main ? 14 : 30;
            float apart = main ? 28f : 22f;
            List<long> hubPop = new List<long>();
            List<bool> hubHome = new List<bool>();
            foreach (City c in World.Cities)
            {
                if (subjects.Count >= hubCap) break;
                if (c.Lon < vLon0 || c.Lon > vLon0 + lonSpan || c.Lat > vLat1 || c.Lat < vLat1 - latSpan) continue;
                PointF p = Proj(c.Lon, c.Lat);
                if (p.X < gx0 + 18 || p.X > gx1 - 18 || p.Y < mapTop + 6 || p.Y > mapBottom - 6) continue;
                if (p.X > gx1 - 420 && p.Y > mapBottom - 125) continue;   // the corner is kept free for the numbers
                bool tooClose = false;
                foreach (Subject h in subjects) if (Gap(p.X, p.Y, h.BX, h.BY) < apart) { tooClose = true; break; }
                if (tooClose) continue;
                bool home = spot.Home != null && c.Iso == spot.Home.Iso;
                Subject hub = NewHub(1, c.Name.ToUpperInvariant(), home ? Theme.Pale : Muted, p.X, p.Y);
                hub.BX = p.X; hub.BY = p.Y; hub.Ph = (float)(rnd.NextDouble() * 6.28);
                hub.Minor = subjects.Count >= labelled;
                subjects.Add(hub); hubPop.Add(c.Pop); hubHome.Add(home);
            }
            // nowhere with cities (open sea, or no data): invent a few places so there is still something to watch
            if (subjects.Count < 4)
            {
                for (int i = subjects.Count; i < 12; i++)
                {
                    float x = gx0 + 60 + (float)rnd.NextDouble() * (regionW - 120), y = mapTop + 40 + (float)rnd.NextDouble() * (regionH - 120);
                    Subject hub = NewHub(1, "SECTOR " + (i + 1).ToString("00"), Muted, x, y);
                    hub.BX = x; hub.BY = y; hub.Ph = (float)(rnd.NextDouble() * 6.28); hub.Minor = i > 6;
                    subjects.Add(hub); hubPop.Add(200000 + rnd.Next(800000)); hubHome.Add(true);
                }
            }
            hubEnd = subjects.Count;
            LinkHubs();

            // the numbers: people in and around the cities, more where there are more people
            int target = main ? 46 : 92;
            double[] cum = new double[hubEnd];
            double total = 0;
            for (int i = 0; i < hubEnd; i++) { total += Math.Pow(hubPop[i], 0.75) * (hubHome[i] ? 1.6 : 1.0); cum[i] = total; }
            float scale = Math.Max(0.8f, Math.Min(1.7f, mapK / 250f));
            List<PointF> pts = new List<PointF>();
            for (int tries = 0; pts.Count < target && tries < 4000; tries++)
            {
                double roll = rnd.NextDouble() * total;
                int h = 0;
                while (h < hubEnd - 1 && cum[h] < roll) h++;
                double reach = 9 + 30 * Math.Min(1.0, Math.Log10(Math.Max(10, hubPop[h])) / 7.0);
                double ang = rnd.NextDouble() * 6.283, rad = Math.Sqrt(rnd.NextDouble()) * reach * scale;
                PointF p = new PointF(subjects[h].BX + (float)(Math.Cos(ang) * rad), subjects[h].BY + (float)(Math.Sin(ang) * rad));
                if (p.X < gx0 + 12 || p.X > gx1 - 12 || p.Y < mapTop || p.Y > mapBottom) continue;
                if (p.X > gx1 - 420 && p.Y > mapBottom - 125) continue;
                bool ok = true;
                for (int i = 0; i < hubEnd && ok; i++) if (Gap(p.X, p.Y, subjects[i].BX, subjects[i].BY) < 7f) ok = false;
                foreach (PointF q in pts) if (ok && Gap(p.X, p.Y, q.X, q.Y) < 7f) { ok = false; break; }
                if (ok) pts.Add(p);
            }
            // closest to a hub first, so the network grows out from the cities
            pts.Sort(delegate (PointF a, PointF b) { return NearestHubGap(a).CompareTo(NearestHubGap(b)); });
            List<int> placed = new List<int>();
            for (int i = 0; i < hubEnd; i++) placed.Add(i);
            foreach (PointF p in pts)
            {
                Subject s = NewLeaf(p.X, p.Y);
                s.BX = p.X; s.BY = p.Y; s.Ph = (float)(rnd.NextDouble() * 6.28);
                int roll = rnd.Next(100);
                s.Cat = roll < 78 ? 0 : roll < 90 ? 1 : 3;
                s.Timer = rnd.Next(200, 900);
                subjects.Add(s);
                int si = subjects.Count - 1;
                int best = 0, second = -1; float bd = float.MaxValue, sd = float.MaxValue;
                foreach (int q in placed)
                {
                    float d = Gap(p.X, p.Y, subjects[q].BX, subjects[q].BY);
                    if (d < bd) { sd = bd; second = best; bd = d; best = q; }
                    else if (d < sd) { sd = d; second = q; }
                }
                AddEdge(si, best);
                if (second >= 0 && sd < bd * 1.6f && rnd.Next(100) < 70) AddEdge(si, second);
                placed.Add(si);
            }
            // enough assets to send out
            int assetsWanted = main ? 4 : 8, have = 0;
            foreach (Subject s in subjects) if (s.Kind == 0 && s.Cat == 3) have++;
            for (int i = hubEnd; i < subjects.Count && have < assetsWanted; i++)
                if (subjects[i].Cat == 0 && rnd.Next(5) == 0) { subjects[i].Cat = 3; have++; }
        }

        // the land, borders and lakes that are on the screen, as screen points
        void ProjectLand()
        {
            wLand.Clear(); wHome.Clear(); wLakes.Clear(); wCountryLabels.Clear();
            double lon1 = vLon0 + lonSpan, lat0 = vLat1 - latSpan;
            double mLon = lonSpan * 0.12, mLat = latSpan * 0.12;
            foreach (Country c in World.Countries)
            {
                bool home = spot.Home != null && c.Iso == spot.Home.Iso;
                foreach (Piece p in c.Pieces)
                {
                    if (p.MaxLon < vLon0 - mLon || p.MinLon > lon1 + mLon || p.MaxLat < lat0 - mLat || p.MinLat > vLat1 + mLat) continue;
                    if ((p.MaxLon - p.MinLon) * cosLat * mapK < 1.5 && (p.MaxLat - p.MinLat) * mapK < 1.5) continue;
                    PointF[] pts = new PointF[p.Lon.Length];
                    for (int i = 0; i < pts.Length; i++) pts[i] = Proj(p.Lon[i], p.Lat[i]);
                    wLand.Add(pts); wHome.Add(home);
                }
                double cx = (c.MinLon + c.MaxLon) / 2, cy = (c.MinLat + c.MaxLat) / 2;
                if (c.Iso != "" && cx > vLon0 + lonSpan * 0.04 && cx < lon1 - lonSpan * 0.04 && cy < vLat1 - latSpan * 0.04 && cy > lat0 + latSpan * 0.04)
                    wCountryLabels.Add(new object[] { c.Name.ToUpperInvariant(), Proj(cx, cy), home });
            }
            foreach (Country c in World.Lakes)
                foreach (Piece p in c.Pieces)
                {
                    if (p.MaxLon < vLon0 || p.MinLon > lon1 || p.MaxLat < lat0 || p.MinLat > vLat1) continue;
                    if ((p.MaxLon - p.MinLon) * cosLat * mapK < 3 && (p.MaxLat - p.MinLat) * mapK < 3) continue;
                    PointF[] pts = new PointF[p.Lon.Length];
                    for (int i = 0; i < pts.Length; i++) pts[i] = Proj(p.Lon[i], p.Lat[i]);
                    wLakes.Add(pts);
                }
        }

        // The cities are joined into one network, like the main roads: each city to its nearest, plus a few more.
        void LinkHubs()
        {
            if (hubEnd == 0) return;
            List<int> linked = new List<int>();
            linked.Add(0);
            while (linked.Count < hubEnd)
            {
                int bi = -1, bj = -1; float bd = float.MaxValue;
                for (int j = 0; j < hubEnd; j++)
                {
                    if (linked.Contains(j)) continue;
                    foreach (int i in linked)
                    {
                        float d = Gap(subjects[i].BX, subjects[i].BY, subjects[j].BX, subjects[j].BY);
                        if (d < bd) { bd = d; bi = i; bj = j; }
                    }
                }
                AddEdge(bi, bj);
                linked.Add(bj);
            }
            for (int i = 0; i < hubEnd; i++)
            {
                int near = -1; float nd = float.MaxValue;
                for (int j = 0; j < hubEnd; j++)
                {
                    if (j == i || subjects[i].Links.Contains(j)) continue;
                    float d = Gap(subjects[i].BX, subjects[i].BY, subjects[j].BX, subjects[j].BY);
                    if (d < nd) { nd = d; near = j; }
                }
                if (near >= 0 && nd < 150f * Math.Max(1f, mapK / 250f) && rnd.Next(100) < 60) AddEdge(i, near);
            }
        }

        float NearestHubGap(PointF p)
        {
            float best = float.MaxValue;
            for (int i = 0; i < hubEnd; i++) best = Math.Min(best, Gap(p.X, p.Y, subjects[i].BX, subjects[i].BY));
            return best;
        }

        int NearestHub(Subject s)
        {
            int best = 0; float bd = float.MaxValue;
            for (int i = 0; i < hubEnd; i++)
            {
                float d = Gap(s.BX, s.BY, subjects[i].BX, subjects[i].BY);
                if (d < bd) { bd = d; best = i; }
            }
            return best;
        }

        // ------------------------------------------------------------------ finding a way through the network

        List<int> NetPath(int from, int to)
        {
            int n = subjects.Count;
            int[] prev = new int[n];
            for (int i = 0; i < n; i++) prev[i] = -2;
            Queue<int> q = new Queue<int>();
            prev[from] = -1; q.Enqueue(from);
            while (q.Count > 0)
            {
                int u = q.Dequeue();
                if (u == to) break;
                foreach (int v in subjects[u].Links) if (prev[v] == -2) { prev[v] = u; q.Enqueue(v); }
            }
            if (prev[to] == -2) return null;
            List<int> path = new List<int>();
            for (int v = to; v != -1; v = prev[v]) path.Add(v);
            path.Reverse();
            return path;
        }

        PointF OnPath(List<int> path, float t)
        {
            int i = (int)Math.Floor(t);
            if (i >= path.Count - 1) return new PointF(subjects[path[path.Count - 1]].X, subjects[path[path.Count - 1]].Y);
            if (i < 0) i = 0;
            float f = t - i;
            Subject a = subjects[path[i]], b = subjects[path[i + 1]];
            return new PointF(a.X + (b.X - a.X) * f, a.Y + (b.Y - a.Y) * f);
        }

        bool InIncident(int idx)
        {
            foreach (Incident inc in incidents) if (inc.Subject == idx) return true;
            return false;
        }

        double Km(float px) { return px / mapK * 111.32; }

        // ------------------------------------------------------------------ one step of the watch

        partial void StepWatch()
        {
            if (World.LocationVersion != seenLocation) { subjects.Clear(); edges.Clear(); BuildWatch(watchMain); return; }   // Windows has told us where we are
            DateTime now = DateTime.UtcNow;
            double t = (now - started).TotalSeconds;
            analyzed += rnd.Next(300, 1800);
            for (int i = 0; i < subjects.Count; i++)
            {
                Subject s = subjects[i];
                s.X = s.BX + (float)Math.Sin(t * 0.35 + s.Ph * 1.3) * 1.5f;
                s.Y = s.BY + (float)Math.Cos(t * 0.3 + s.Ph) * 1.5f;
                if (s.Flash > 0) s.Flash--;
                // numbers drift between irrelevant and relevant; threats and assets only change through what the Machine does
                if (s.Kind == 0 && s.Cat < 2 && --s.Timer <= 0)
                {
                    s.Timer = rnd.Next(300, 900);
                    int old = s.Cat;
                    s.Cat = s.Cat == 0 ? (rnd.Next(100) < 10 ? 1 : 0) : (rnd.Next(100) < 70 ? 0 : 1);
                    if (s.Cat != old) { s.Flash = 22; if (rnd.Next(3) == 0) lines.AddRange(theme.EventLines(rnd, s.Cat, s.Name)); }
                }
            }
            StepSparks();
            if (now >= nextNumber) { NumberReceived(); nextNumber = now.AddSeconds(rnd.Next(4, 11)); }
            if (incidents.Count < maxIncidents && now >= nextIncident)
                nextIncident = NewIncident(now) ? now.AddSeconds(rnd.Next(4, 10)) : now.AddSeconds(2);
            StepIncidents(now);
            StepAgents();
        }

        void StepSparks()
        {
            List<int[]> es = edges;
            while (sparks.Count < sparkTarget && es.Count > 0)
            {
                int[] e = es[rnd.Next(es.Count)];
                bool flip = rnd.Next(2) == 0;
                Spark sp = new Spark();
                sp.A = flip ? e[1] : e[0]; sp.B = flip ? e[0] : e[1];
                sp.Hops = rnd.Next(2, 6);
                sp.V = 1.5f + (float)rnd.NextDouble() * 2.5f;
                sp.Len = Gap(subjects[sp.A].X, subjects[sp.A].Y, subjects[sp.B].X, subjects[sp.B].Y) + 1f;
                sparks.Add(sp);
            }
            for (int i = sparks.Count - 1; i >= 0; i--)
            {
                Spark sp = sparks[i];
                sp.T += sp.V / sp.Len;
                if (sp.T < 1f) continue;
                Subject b = subjects[sp.B];
                sp.Hops--;
                if (sp.Hops <= 0 || b.Links.Count < 2) { sparks.RemoveAt(i); continue; }
                int next = b.Links[rnd.Next(b.Links.Count)];
                if (next == sp.A) next = b.Links[rnd.Next(b.Links.Count)];
                sp.A = sp.B; sp.B = next; sp.T = 0f;
                sp.Len = Gap(subjects[sp.A].X, subjects[sp.A].Y, subjects[sp.B].X, subjects[sp.B].Y) + 1f;
            }
        }

        // A new number arrives: an irrelevant one is replaced.
        void NumberReceived()
        {
            List<int> pool = new List<int>();
            for (int i = 0; i < subjects.Count; i++) if (subjects[i].Kind == 0 && subjects[i].Cat == 0 && !InIncident(i)) pool.Add(i);
            if (pool.Count == 0) return;
            Subject s = subjects[pool[rnd.Next(pool.Count)]];
            int cand;
            s.Id = -1;
            do cand = rnd.Next(1000, 9999); while (IdTaken(cand));
            s.Id = cand; s.Name = cand.ToString();
            s.Flash = 30;
            numbersToday++;
            lines.Add("[SYS] NUMBER RECEIVED " + rnd.Next(100, 999) + "-" + rnd.Next(10, 99) + "-" + rnd.Next(1000, 9999));
        }

        // ------------------------------------------------------------------ threats and the response

        bool NewIncident(DateTime now)
        {
            List<int> pool = new List<int>();
            for (int i = 0; i < subjects.Count; i++)
            {
                Subject s = subjects[i];
                if (s.Kind != 0 || s.Cat > 1 || InIncident(i)) continue;
                pool.Add(i);
                if (s.Cat == 1) { pool.Add(i); pool.Add(i); }   // relevant numbers are the likelier threats
            }
            if (pool.Count == 0) return false;
            int idx = pool[rnd.Next(pool.Count)];
            Subject sub = subjects[idx];
            sub.Cat = 2; sub.Flash = 40; sub.Timer = int.MaxValue / 2;
            Incident inc = new Incident();
            inc.Subject = idx; inc.Stage = 0; inc.StageStart = now;
            inc.Kind = ThreatKinds[rnd.Next(ThreatKinds.Length)];
            inc.Place = subjects[NearestHub(sub)].Name;
            inc.Conf = 91 + rnd.NextDouble() * 8.9;
            inc.Recruit = rnd.Next(100) < 25;
            incidents.Add(inc);
            lines.Add("[THR] SUBJECT " + sub.Name + " ASSESSED THREAT. PRIORITY HIGH");
            lines.Add("[THR] " + inc.Kind + " NEAR " + inc.Place + ". CONFIDENCE " + inc.Conf.ToString("0.0", CultureInfo.InvariantCulture) + "%");
            return true;
        }

        // the free assets, nearest first
        List<int> FreeAssets(Subject near)
        {
            List<int> free = new List<int>();
            for (int i = 0; i < subjects.Count; i++) if (subjects[i].Kind == 0 && subjects[i].Cat == 3 && !busyAssets.Contains(i)) free.Add(i);
            free.Sort(delegate (int a, int b)
            {
                return Gap(subjects[a].X, subjects[a].Y, near.X, near.Y).CompareTo(Gap(subjects[b].X, subjects[b].Y, near.X, near.Y));
            });
            return free;
        }

        void StepIncidents(DateTime now)
        {
            for (int i = incidents.Count - 1; i >= 0; i--)
            {
                Incident inc = incidents[i];
                Subject sub = subjects[inc.Subject];
                double el = (now - inc.StageStart).TotalSeconds;
                if (inc.Stage == 0 && el >= StageSecs[0])
                {
                    inc.Stage = 1; inc.StageStart = now;
                    List<int> free = FreeAssets(sub);
                    for (int k = 0; k < free.Count && k < 4; k++) inc.Candidates.Add(free[k]);
                    lines.Add("[SYS] POSITION OF " + sub.Name + " FIXED NEAR " + inc.Place + ". CALCULATING RESPONSE");
                }
                else if (inc.Stage == 1 && el >= StageSecs[1])
                {
                    Dispatch(inc);
                    inc.Stage = 2; inc.StageStart = now;
                }
                else if (inc.Stage == 2)
                {
                    bool all = true;
                    foreach (Agent a in inc.Agents) if (!a.Arrived) all = false;
                    if (all)
                    {
                        inc.Stage = 3; inc.StageStart = now;
                        foreach (Agent a in inc.Agents) lines.Add("[AST] " + a.Label + " ON SITE. NEUTRALIZING " + sub.Name);
                    }
                }
                else if (inc.Stage == 3)
                {
                    inc.Pct = (float)Math.Min(1.0, el / StageSecs[3]);
                    if (el >= StageSecs[3])
                    {
                        inc.Stage = 4; inc.StageStart = now; inc.Pct = 1f;
                        sub.Flash = 40;
                        if (inc.Recruit)
                        {
                            sub.Cat = 3;
                            lines.Add("[AST] THREAT " + sub.Name + " NEUTRALIZED. SUBJECT RECRUITED AS ASSET");
                        }
                        else
                        {
                            sub.Cat = 0;
                            lines.Add("[AST] THREAT " + sub.Name + " NEUTRALIZED. ASSETS WITHDRAWING");
                            lines.Add("[SYS] SUBJECT " + sub.Name + " DOWNGRADED. IRRELEVANT");
                        }
                        sub.Timer = rnd.Next(400, 900);
                        foreach (Agent a in inc.Agents) a.Returning = true;
                        resolved++;
                    }
                }
                else if (inc.Stage == 4 && el >= StageSecs[4])
                {
                    incidents.RemoveAt(i);
                }
            }
        }

        // The Machine picks the nearest free assets and sends them across the network to the threat.
        void Dispatch(Incident inc)
        {
            Subject sub = subjects[inc.Subject];
            List<int> free = FreeAssets(sub);
            int want = 1 + (rnd.Next(100) < 55 ? 1 : 0) + (rnd.Next(100) < 20 ? 1 : 0);
            for (int k = 0; k < want; k++)
            {
                // with no free asset left, a team is sent from the biggest city
                int home = k < free.Count ? free[k] : 0;
                List<int> path = NetPath(home, inc.Subject);
                if (path == null || path.Count < 2) continue;
                Agent a = new Agent();
                a.Home = home; a.Path = path;
                a.Label = "ASSET " + (home < hubEnd ? rnd.Next(1000, 9999).ToString() : subjects[home].Name);
                double secs = 9 + rnd.NextDouble() * 6;
                a.V = (float)((path.Count - 1) / (secs * 25.0));
                if (home >= hubEnd) busyAssets.Add(home);
                agents.Add(a); inc.Agents.Add(a);
                lines.Add("[AST] " + a.Label + " DISPATCHED TO " + sub.Name + " NEAR " + inc.Place + ". ETA " + EtaText(a));
            }
            if (inc.Agents.Count == 0) lines.Add("[AST] NO ASSET IN RANGE. THREAT " + sub.Name + " ESCALATED");
        }

        // The show runs in minutes, the screensaver in seconds, so the time left is stretched.
        string EtaText(Agent a)
        {
            double secs = a.V <= 0 ? 0 : (a.Path.Count - 1 - a.T) / (a.V * 25.0) * 18.0;
            int s = (int)Math.Max(0, secs);
            return (s / 60).ToString("00") + ":" + (s % 60).ToString("00");
        }

        void StepAgents()
        {
            for (int i = agents.Count - 1; i >= 0; i--)
            {
                Agent a = agents[i];
                if (!a.Returning)
                {
                    a.T += a.V;
                    if (a.T >= a.Path.Count - 1) { a.T = a.Path.Count - 1; a.Arrived = true; }
                }
                else
                {
                    a.T -= a.V * 1.4f;
                    if (a.T <= 0f) { a.T = 0f; a.Gone = true; }
                }
                if (a.Gone) { busyAssets.Remove(a.Home); agents.RemoveAt(i); }
            }
        }

        partial void WatchStatus(Subject s, ref string text)
        {
            int idx = subjects.IndexOf(s);
            foreach (Incident inc in incidents)
            {
                if (inc.Subject != idx) continue;
                if (inc.Stage == 0) text = "LOCKING ON";
                else if (inc.Stage == 1) text = "RESPONSE CALC";
                else if (inc.Stage == 2)
                {
                    string eta = "--:--";
                    foreach (Agent a in inc.Agents) if (!a.Arrived) { eta = EtaText(a); break; }
                    text = "AGENTS ETA " + eta;
                }
                else if (inc.Stage == 3) text = "NEUTRALIZING " + (int)(inc.Pct * 100) + "%";
                else text = "NEUTRALIZED";
                return;
            }
            if (s.Cat == 3 && busyAssets.Contains(idx)) text = "DEPLOYED";
        }

        // ------------------------------------------------------------------ drawing

        static Color StageColor(int stage)
        {
            return stage == 0 ? Theme.Red : stage == 1 ? Theme.Amber : stage < 4 ? Theme.Blue : Theme.Green;
        }

        partial void DrawWatch(Graphics g, float dim)
        {
            double t = (DateTime.UtcNow - started).TotalSeconds;
            Color pale = Theme.Pale;

            DrawLand(g, dim);

            // the network: main roads between cities, and the links out to the numbers
            using (Pen link = new Pen(Color.FromArgb(60, pale), 1f))
                foreach (int[] e in edges)
                {
                    Subject a = subjects[e[0]], b = subjects[e[1]];
                    int top = Math.Max(a.Kind == 0 ? a.Cat : 0, b.Kind == 0 ? b.Cat : 0);
                    bool road = a.Kind != 0 && b.Kind != 0;
                    Color c = top == 2 ? Theme.Red : top == 1 ? Theme.Yellow : top == 3 ? Theme.Blue : pale;
                    int alpha = top == 2 ? 160 : top == 0 ? (road ? 80 : 34) : 70;
                    link.Color = Color.FromArgb((int)(alpha * dim + 8), c);
                    link.Width = road ? 1.4f : 1f;
                    link.DashStyle = road ? DashStyle.Dot : DashStyle.Solid;
                    g.DrawLine(link, a.X, a.Y, b.X, b.Y);
                }

            foreach (Incident inc in incidents) DrawIncidentUnder(g, inc, t);

            // activity firing through the network
            using (SolidBrush dot = new SolidBrush(Color.FromArgb(235, Color.White)))
            using (SolidBrush halo = new SolidBrush(Color.FromArgb(55, 190, 220, 255)))
            using (Pen tail = new Pen(Color.FromArgb(120, 200, 225, 255), 1.5f))
                foreach (Spark sp in sparks)
                {
                    Subject a = subjects[sp.A], b = subjects[sp.B];
                    float x = a.X + (b.X - a.X) * sp.T, y = a.Y + (b.Y - a.Y) * sp.T;
                    float dx = (b.X - a.X) / sp.Len, dy = (b.Y - a.Y) / sp.Len;
                    g.DrawLine(tail, x, y, x - dx * 12f, y - dy * 12f);
                    g.FillEllipse(halo, x - 4f, y - 4f, 8f, 8f);
                    g.FillEllipse(dot, x - 1.5f, y - 1.5f, 3f, 3f);
                }

            // the cities
            for (int i = 0; i < hubEnd; i++)
            {
                Subject s = subjects[i];
                double pulse = 0.5 + 0.5 * Math.Sin(t * 1.6 + s.Ph);
                using (Pen ring = new Pen(Color.FromArgb((int)((80 + 90 * pulse) * dim + 20), s.Brand), 1.3f))
                    g.DrawEllipse(ring, s.X - 6f, s.Y - 6f, 12f, 12f);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(230, s.Brand)))
                {
                    g.FillRectangle(b, s.X - 2.5f, s.Y - 2.5f, 5f, 5f);
                    if (!s.Minor) g.DrawString(s.Name, look.Tiny, b, s.X + 9f, s.Y - 15f);
                }
            }

            // the numbers
            for (int i = hubEnd; i < subjects.Count; i++)
            {
                Subject s = subjects[i];
                Color c = theme.ClassColors[s.Cat];
                float r = s.Cat == 2 ? 4.8f : s.Cat == 0 ? 2.6f : 3.6f;
                using (SolidBrush b = new SolidBrush(Color.FromArgb(s.Cat == 0 ? (int)(230 * dim) : 255, c)))
                {
                    g.FillEllipse(b, s.X - r, s.Y - r, r * 2f, r * 2f);
                    if (s.Cat > 0)
                    {
                        float h = s.Cat == 2 ? 13f + (float)(2.0 * Math.Sin(t * 6 + s.Ph)) : 8.5f;
                        DrawBrackets(g, c, s.X, s.Y, h);
                        if (s.Cat != 3 || busyAssets.Contains(i) || s.Flash > 0)
                            g.DrawString(s.Name, look.Tiny, b, s.X + h + 3f, s.Y - 7f);
                    }
                    else if (s.Flash > 0) g.DrawString(s.Name, look.Tiny, b, s.X + 6f, s.Y - 7f);
                }
                if (s.Flash > 0)
                {
                    float fr = 7f + (40 - Math.Min(40, s.Flash)) * 0.9f;
                    using (Pen ring = new Pen(Color.FromArgb(Math.Min(255, s.Flash * 8), Color.White), 1.5f))
                        g.DrawEllipse(ring, s.X - fr, s.Y - fr, fr * 2f, fr * 2f);
                }
            }

            foreach (Agent a in agents) DrawAgent(g, a, t);

            List<RectangleF> placed = new List<RectangleF>();
            foreach (Incident inc in incidents) DrawIncidentCard(g, inc, placed);

            DrawScale(g);
            DrawMachineStatus(g);
        }

        void DrawLand(Graphics g, float dim)
        {
            if (landBmp != null) g.DrawImage(landBmp, -landPadX, -landPadY);
        }

        // The map does not change while a scene runs, so it is painted once into a picture and drawn from that.
        void BakeLand(float dim)
        {
            if (landBmp != null) landBmp.Dispose();
            landPadX = (int)(Width * 0.08f); landPadY = (int)(Height * 0.08f);
            landBmp = new Bitmap(Width + 2 * landPadX, Height + 2 * landPadY, PixelFormat.Format32bppPArgb);
            using (Graphics bg = Graphics.FromImage(landBmp))
            {
                bg.SmoothingMode = SmoothingMode.AntiAlias;
                bg.TranslateTransform(landPadX, landPadY);
                PaintLand(bg, dim);
            }
        }

        bool PieceInView(Piece p)
        {
            double mLon = lonSpan * 0.12, mLat = latSpan * 0.12;
            return p.MaxLon >= vLon0 - mLon && p.MinLon <= vLon0 + lonSpan + mLon && p.MaxLat >= vLat1 - latSpan - mLat && p.MinLat <= vLat1 + mLat;
        }

        PointF[] ProjPiece(Piece p)
        {
            PointF[] pts = new PointF[p.Lon.Length];
            for (int i = 0; i < pts.Length; i++) pts[i] = Proj(p.Lon[i], p.Lat[i]);
            return pts;
        }

        void PaintLand(Graphics g, float dim)
        {
            // a grid of latitude and longitude
            double step = latSpan <= 2.6 ? 0.5 : latSpan <= 6 ? 1 : latSpan <= 14 ? 2 : 5;
            using (Pen grid = new Pen(Color.FromArgb((int)(20 * dim + 8), 150, 190, 230), 1f))
            using (SolidBrush lab = new SolidBrush(Color.FromArgb(90, 150, 190, 230)))
            {
                for (double lon = Math.Ceiling(vLon0 / step) * step; lon < vLon0 + lonSpan; lon += step)
                {
                    float x = Proj(lon, 0).X;
                    g.DrawLine(grid, x, mapTop, x, mapBottom);
                    g.DrawString(Math.Abs(lon).ToString("0.#", CultureInfo.InvariantCulture) + (lon < 0 ? "W" : "E"), look.Tiny, lab, x + 3f, mapTop);
                }
                for (double lat = Math.Ceiling((vLat1 - latSpan) / step) * step; lat < vLat1; lat += step)
                {
                    float y = Proj(0, lat).Y;
                    g.DrawLine(grid, gx0, y, gx1, y);
                    g.DrawString(Math.Abs(lat).ToString("0.#", CultureInfo.InvariantCulture) + (lat < 0 ? "S" : "N"), look.Tiny, lab, gx0 + 4f, y - 14f);
                }
            }

            // the land: your own country a shade brighter, its neighbours dimmer
            using (SolidBrush homeFill = new SolidBrush(Color.FromArgb((int)(76 * dim + 40), 16, 100, 112)))
            using (SolidBrush otherFill = new SolidBrush(Color.FromArgb((int)(70 * dim + 40), 66, 82, 124)))
                for (int i = 0; i < wLand.Count; i++) g.FillPolygon(wHome[i] ? homeFill : otherFill, wLand[i], FillMode.Winding);

            // built-up areas
            using (SolidBrush urban = new SolidBrush(Color.FromArgb((int)(50 * dim + 16), 232, 204, 120)))
                foreach (Piece p in World.Urban)
                    if (PieceInView(p) && p.Lon.Length >= 3) g.FillPolygon(urban, ProjPiece(p), FillMode.Winding);

            // state and province borders, rivers, railways
            using (Pen region = new Pen(Color.FromArgb((int)(100 * dim + 30), Muted), 1f))
            {
                region.DashStyle = DashStyle.Dot;
                foreach (Piece p in World.Admin1) if (PieceInView(p) && p.Lon.Length >= 2) g.DrawLines(region, ProjPiece(p));
            }
            using (Pen river = new Pen(Color.FromArgb((int)(140 * dim + 50), 70, 140, 215), 1.3f))
                foreach (Piece p in World.Rivers) if (PieceInView(p) && p.Lon.Length >= 2) g.DrawLines(river, ProjPiece(p));
            using (Pen rail = new Pen(Color.FromArgb((int)(110 * dim + 40), 160, 175, 195), 1f))
            {
                rail.DashPattern = new float[] { 5f, 3f };
                foreach (Piece p in World.Rail) if (PieceInView(p) && p.Lon.Length >= 2) g.DrawLines(rail, ProjPiece(p));
            }

            // roads: the small ones first so the motorways lie on top
            using (Pen minor = new Pen(Color.FromArgb((int)(66 * dim + 24), 130, 150, 170), 0.9f))
            using (Pen main = new Pen(Color.FromArgb((int)(120 * dim + 40), 180, 198, 216), 1.2f))
            using (Pen motorway = new Pen(Color.FromArgb((int)(180 * dim + 50), 232, 240, 248), 1.7f))
            {
                Pen[] pens = { motorway, main, minor };
                for (int kind = 2; kind >= 0; kind--)
                    foreach (Piece p in World.Roads)
                        if (p.Kind == kind && PieceInView(p) && p.Lon.Length >= 2) g.DrawLines(pens[kind], ProjPiece(p));
            }

            // borders on top of the roads
            using (Pen homeBorder = new Pen(Color.FromArgb((int)(170 * dim + 50), 150, 200, 235), 2f))
            using (Pen otherBorder = new Pen(Color.FromArgb((int)(150 * dim + 60), Muted), 1.2f))
                for (int i = 0; i < wLand.Count; i++) g.DrawPolygon(wHome[i] ? homeBorder : otherBorder, wLand[i]);
            using (SolidBrush water = new SolidBrush(Color.FromArgb(150, 4, 10, 20)))
            using (Pen shore = new Pen(Color.FromArgb(110, 120, 180, 235), 1f))
                foreach (PointF[] lake in wLakes) { g.FillPolygon(water, lake); g.DrawPolygon(shore, lake); }

            // towns, airports and ports
            using (SolidBrush town = new SolidBrush(Color.FromArgb((int)(150 * dim + 40), Muted)))
                foreach (City c in World.Cities)
                {
                    if (c.Lon < vLon0 || c.Lon > vLon0 + lonSpan || c.Lat > vLat1 || c.Lat < vLat1 - latSpan) continue;
                    PointF p = Proj(c.Lon, c.Lat);
                    g.FillEllipse(town, p.X - 1.8f, p.Y - 1.8f, 3.6f, 3.6f);
                }
            using (Pen air = new Pen(Color.FromArgb(200, 235, 240, 250), 1.3f))
            using (SolidBrush airText = new SolidBrush(Color.FromArgb(170, 220, 230, 245)))
            using (Pen port = new Pen(Color.FromArgb(190, 90, 170, 240), 1.3f))
                foreach (Poi o in World.Points)
                {
                    if (o.Lon < vLon0 || o.Lon > vLon0 + lonSpan || o.Lat > vLat1 || o.Lat < vLat1 - latSpan) continue;
                    PointF p = Proj(o.Lon, o.Lat);
                    if (p.X < gx0 + 8 || p.X > gx1 - 8 || p.Y < mapTop || p.Y > mapBottom) continue;
                    if (o.Airport)
                    {
                        if (o.Size == 0 && latSpan > 3.0) continue;
                        float r = o.Size == 2 ? 6f : 4.5f;
                        g.DrawEllipse(air, p.X - r, p.Y - r, r * 2f, r * 2f);
                        g.DrawLine(air, p.X - r + 1.5f, p.Y, p.X + r - 1.5f, p.Y);
                        g.DrawLine(air, p.X, p.Y - r + 1.5f, p.X, p.Y + r - 1.5f);
                        if (o.Size >= 1) g.DrawString(o.Code, look.Tiny, airText, p.X + r + 2f, p.Y - 7f);
                    }
                    else if (latSpan <= 4.0)
                        g.DrawPolygon(port, new[] { new PointF(p.X, p.Y - 4f), new PointF(p.X + 4f, p.Y), new PointF(p.X, p.Y + 4f), new PointF(p.X - 4f, p.Y) });
                }

            foreach (object[] lab in wCountryLabels)
            {
                PointF p = (PointF)lab[1];
                if (p.X < gx0 || p.X > gx1 || p.Y < mapTop || p.Y > mapBottom) continue;
                string text = Spaced((string)lab[0]);
                SizeF sz = g.MeasureString(text, look.Tiny);
                bool home = (bool)lab[2];
                using (SolidBrush b = new SolidBrush(Color.FromArgb(home ? 150 : 80, home ? Color.FromArgb(150, 200, 235) : Muted)))
                    g.DrawString(text, look.Tiny, b, p.X - sz.Width / 2f, p.Y - 6f);
            }
        }

        static string Spaced(string s)
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            for (int i = 0; i < s.Length; i++) { if (i > 0) sb.Append(' '); sb.Append(s[i]); }
            return sb.ToString();
        }

        // how far apart things are
        void DrawScale(Graphics g)
        {
            double km = latSpan <= 2.0 ? 50 : latSpan <= 5 ? 100 : latSpan <= 12 ? 200 : 500;
            float px = (float)(km / 111.32 * mapK);
            float x = gx0 + 10f, y = mapBottom - 12f;
            using (Pen p = new Pen(Color.FromArgb(190, Theme.Pale), 1.5f))
            {
                g.DrawLine(p, x, y, x + px, y);
                g.DrawLine(p, x, y - 4f, x, y + 4f);
                g.DrawLine(p, x + px, y - 4f, x + px, y + 4f);
            }
            using (SolidBrush b = new SolidBrush(Color.FromArgb(190, Theme.Pale)))
                g.DrawString(km + " KM", look.Tiny, b, x, y - 18f);
        }

        static void DrawBrackets(Graphics g, Color c, float x, float y, float h)
        {
            float k = Math.Max(4f, h * 0.45f);
            using (Pen p = new Pen(c, 1.6f))
            {
                g.DrawLines(p, new[] { new PointF(x - h, y - h + k), new PointF(x - h, y - h), new PointF(x - h + k, y - h) });
                g.DrawLines(p, new[] { new PointF(x + h - k, y - h), new PointF(x + h, y - h), new PointF(x + h, y - h + k) });
                g.DrawLines(p, new[] { new PointF(x - h, y + h - k), new PointF(x - h, y + h), new PointF(x - h + k, y + h) });
                g.DrawLines(p, new[] { new PointF(x + h - k, y + h), new PointF(x + h, y + h), new PointF(x + h, y + h - k) });
            }
        }

        // Rings round a new threat, the Machine weighing up the assets, the net closing in, the all clear.
        void DrawIncidentUnder(Graphics g, Incident inc, double t)
        {
            Subject s = subjects[inc.Subject];
            double el = (DateTime.UtcNow - inc.StageStart).TotalSeconds;
            if (inc.Stage == 0)
            {
                for (int k = 0; k < 3; k++)
                {
                    float r = (float)((el * 80.0 + k * 45.0) % 135.0);
                    using (Pen p = new Pen(Color.FromArgb((int)(180 * (1.0 - r / 135.0)), Theme.Red), 2f))
                        g.DrawEllipse(p, s.X - r, s.Y - r, r * 2f, r * 2f);
                }
                // the Machine locks on: long cross hairs through the threat
                float len = (float)Math.Min(1.0, el / 0.8) * 90f;
                using (Pen cross = new Pen(Color.FromArgb(170, Theme.Red), 1f))
                {
                    g.DrawLine(cross, s.X - len, s.Y, s.X + len, s.Y);
                    g.DrawLine(cross, s.X, s.Y - len, s.X, s.Y + len);
                }
            }
            else if (inc.Stage == 1)
            {
                using (Pen p = new Pen(Color.FromArgb(200, Theme.Amber), 2f))
                {
                    g.DrawArc(p, s.X - 24f, s.Y - 24f, 48f, 48f, (float)(t * 200 % 360), 90f);
                    g.DrawArc(p, s.X - 24f, s.Y - 24f, 48f, 48f, (float)(t * 200 % 360) + 180f, 90f);
                }
                // the assets being weighed up, with how far each one is
                using (Pen dash = new Pen(Color.FromArgb(140, Theme.Blue), 1.2f))
                using (SolidBrush tb = new SolidBrush(Color.FromArgb(220, 170, 210, 255)))
                {
                    dash.DashStyle = DashStyle.Dot;
                    foreach (int ci in inc.Candidates)
                    {
                        Subject c = subjects[ci];
                        g.DrawLine(dash, s.X, s.Y, c.X, c.Y);
                        g.DrawString(Km(Gap(s.X, s.Y, c.X, c.Y)).ToString("0") + " KM", look.Tiny, tb, (s.X + c.X) / 2f + 4f, (s.Y + c.Y) / 2f - 14f);
                    }
                }
            }
            else if (inc.Stage == 3)
            {
                // the net closes: rings shrink onto the threat and a reticle locks on
                float r = 52f - 44f * inc.Pct;
                using (Pen p = new Pen(Color.FromArgb(210, Theme.Blue), 2f))
                {
                    g.DrawEllipse(p, s.X - r, s.Y - r, r * 2f, r * 2f);
                    g.DrawEllipse(p, s.X - r * 0.6f, s.Y - r * 0.6f, r * 1.2f, r * 1.2f);
                }
                using (Pen cross = new Pen(Color.FromArgb(220, Color.White), 1.5f))
                {
                    float o = r + 8f;
                    g.DrawLine(cross, s.X - o, s.Y, s.X - o + 10f, s.Y); g.DrawLine(cross, s.X + o, s.Y, s.X + o - 10f, s.Y);
                    g.DrawLine(cross, s.X, s.Y - o, s.X, s.Y - o + 10f); g.DrawLine(cross, s.X, s.Y + o, s.X, s.Y + o - 10f);
                }
            }
            else if (inc.Stage == 4)
            {
                float r = (float)(el * 40.0);
                using (Pen p = new Pen(Color.FromArgb((int)Math.Max(0, 220 - el * 50), Theme.Green), 2f))
                    g.DrawEllipse(p, s.X - r, s.Y - r, r * 2f, r * 2f);
            }
        }

        // The part of a route up to a point (in links) as a bright line with a head.
        void DrawRoute(Graphics g, List<int> path, float upTo, Color c, float width)
        {
            if (path.Count < 2) return;
            using (Pen p = new Pen(c, width))
            {
                int full = (int)Math.Floor(Math.Min(upTo, path.Count - 1));
                for (int i = 0; i < full && i + 1 < path.Count; i++)
                    g.DrawLine(p, subjects[path[i]].X, subjects[path[i]].Y, subjects[path[i + 1]].X, subjects[path[i + 1]].Y);
                if (full + 1 < path.Count)
                {
                    PointF head = OnPath(path, upTo);
                    g.DrawLine(p, subjects[path[full]].X, subjects[path[full]].Y, head.X, head.Y);
                }
            }
        }

        void DrawAgent(Graphics g, Agent a, double t)
        {
            Color c = Theme.Blue;
            // the way it has come, and the way still to go
            DrawRoute(g, a.Path, a.T, Color.FromArgb(190, c), 2.5f);
            using (Pen ahead = new Pen(Color.FromArgb(80, c), 1.2f))
            {
                ahead.DashStyle = DashStyle.Dot;
                int from = (int)Math.Ceiling(a.T);
                for (int i = Math.Max(0, from); i + 1 < a.Path.Count; i++)
                    g.DrawLine(ahead, subjects[a.Path[i]].X, subjects[a.Path[i]].Y, subjects[a.Path[i + 1]].X, subjects[a.Path[i + 1]].Y);
            }
            PointF p = OnPath(a.Path, a.T);
            using (SolidBrush glow = new SolidBrush(Color.FromArgb(60, c))) g.FillEllipse(glow, p.X - 13f, p.Y - 13f, 26f, 26f);
            PointF[] diamond = { new PointF(p.X, p.Y - 7f), new PointF(p.X + 7f, p.Y), new PointF(p.X, p.Y + 7f), new PointF(p.X - 7f, p.Y) };
            using (SolidBrush fill = new SolidBrush(c)) g.FillPolygon(fill, diamond);
            using (Pen edge = new Pen(Color.White, 1.5f)) g.DrawPolygon(edge, diamond);
            string label = a.Label + (a.Returning ? "  RETURNING" : a.Arrived ? "  ON SITE" : "  ETA " + EtaText(a));
            SizeF ls = g.MeasureString(label, look.Tiny);
            using (SolidBrush strip = new SolidBrush(Color.FromArgb(160, 0, 0, 0)))
                g.FillRectangle(strip, p.X + 11f, p.Y - 8f, ls.Width - 2f, 15f);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(240, 170, 210, 255)))
                g.DrawString(label, look.Tiny, b, p.X + 12f, p.Y - 8f);
        }

        // A card by each threat: what it is, where, how sure the Machine is and how the response is going.
        void DrawIncidentCard(Graphics g, Incident inc, List<RectangleF> placed)
        {
            Subject s = subjects[inc.Subject];
            Color sc = StageColor(inc.Stage);
            float w = 290f, h = 92f;
            bool leftSide = s.X > gx0 + (gx1 - gx0) * 0.55f;
            float x = leftSide ? s.X - 34f - w : s.X + 34f, y = s.Y - h / 2f - 22f;
            x = Math.Max(gx0 + 4f, Math.Min(gx1 - w - 4f, x));
            y = Math.Max(108f, Math.Min(mapBottom - h, y));
            RectangleF r = new RectangleF(x, y, w, h);
            for (int guard = 0; guard < 6; guard++)
            {
                bool hit = false;
                foreach (RectangleF o in placed) if (o.IntersectsWith(r)) { r = new RectangleF(r.X, o.Bottom + 6f, w, h); hit = true; }
                if (!hit) break;
            }
            placed.Add(r);

            string status;
            if (inc.Stage == 2)
            {
                string eta = "--:--";
                foreach (Agent a in inc.Agents) if (!a.Arrived) { eta = EtaText(a); break; }
                status = StageText[2] + "  ETA " + eta;
            }
            else if (inc.Stage == 3) status = StageText[3] + " " + (int)(inc.Pct * 100) + "%";
            else status = StageText[inc.Stage];
            double el = (DateTime.UtcNow - inc.StageStart).TotalSeconds;
            float overall;
            if (inc.Stage == 0) overall = (float)(0.15 * Math.Min(1.0, el / StageSecs[0]));
            else if (inc.Stage == 1) overall = 0.15f + (float)(0.15 * Math.Min(1.0, el / StageSecs[1]));
            else if (inc.Stage == 2)
            {
                float prog = 0f; int n = 0;
                foreach (Agent a in inc.Agents) { prog += a.T / Math.Max(1f, a.Path.Count - 1); n++; }
                overall = 0.3f + 0.3f * (n == 0 ? 0f : prog / n);
            }
            else if (inc.Stage == 3) overall = 0.6f + 0.35f * inc.Pct;
            else overall = 1f;

            using (Pen lead = new Pen(Color.FromArgb(150, sc), 1f))
                g.DrawLine(lead, s.X, s.Y, leftSide ? r.Right : r.X, r.Y + r.Height / 2f);
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(205, 0, 0, 0)))
                g.FillRectangle(bg, r);
            using (Pen edge = new Pen(Color.FromArgb(220, sc), 1.5f))
                g.DrawRectangle(edge, r.X, r.Y, r.Width, r.Height);
            using (SolidBrush head = new SolidBrush(Theme.Red))
                g.DrawString("THREAT " + s.Name, look.Tiny, head, r.X + 10f, r.Y + 7f);
            using (SolidBrush pri = new SolidBrush(Color.FromArgb(220, Theme.Red)))
            {
                SizeF ps = g.MeasureString("PRIORITY HIGH", look.Tiny);
                g.DrawString("PRIORITY HIGH", look.Tiny, pri, r.Right - ps.Width - 10f, r.Y + 7f);
            }
            using (SolidBrush b = new SolidBrush(Theme.Pale))
            {
                g.DrawString(inc.Kind, look.Tiny, b, r.X + 10f, r.Y + 25f);
                g.DrawString("NEAR " + inc.Place + "   CONFIDENCE " + inc.Conf.ToString("0.0", CultureInfo.InvariantCulture) + "%", look.Tiny, b, r.X + 10f, r.Y + 41f);
            }
            using (SolidBrush st = new SolidBrush(sc))
            {
                g.DrawString(status, look.Tiny, st, r.X + 10f, r.Y + 58f);
                g.FillRectangle(st, r.X + 10f, r.Bottom - 14f, (r.Width - 20f) * Math.Max(0.02f, Math.Min(1f, overall)), 5f);
            }
            using (Pen track = new Pen(Color.FromArgb(120, sc), 1f))
                g.DrawRectangle(track, r.X + 10f, r.Bottom - 14f, r.Width - 20f, 5f);
        }

        // Status of the whole system in the corner of the map.
        void DrawMachineStatus(Graphics g)
        {
            CultureInfo ci = CultureInfo.InvariantCulture;
            int deployed = busyAssets.Count, active = incidents.Count;
            string[] l = {
                "THE MACHINE  //  ACTIVE  //  " + spot.Label,
                "SUBJECTS ANALYZED " + analyzed.ToString("N0", ci),
                "THREATS ACTIVE " + active + "    ASSETS DEPLOYED " + deployed,
                "NUMBERS TODAY " + numbersToday + "    RESOLVED " + resolved,
                "NETWORK 99.98%    LATENCY " + (9 + (int)(Math.Abs(Math.Sin(analyzed * 0.00003)) * 6)) + " MS"
            };
            float w = 0f;
            foreach (string s in l) w = Math.Max(w, g.MeasureString(s, look.Tiny).Width);
            w += 24f;
            float h = 20f + l.Length * 17f;
            float x = gx1 - w - 10f, y = mapBottom - h - 4f;
            using (SolidBrush strip = new SolidBrush(Color.FromArgb(190, 0, 0, 0)))
                g.FillRectangle(strip, x, y, w, h);
            using (Pen edge = new Pen(Color.FromArgb(150, Theme.Pale), 1f))
                g.DrawRectangle(edge, x, y, w, h);
            Color[] cols = { Theme.Pale, Theme.Pale, active > 0 ? Theme.Red : Theme.Pale, Theme.Yellow, Theme.Blue };
            for (int i = 0; i < l.Length; i++)
                using (SolidBrush b = new SolidBrush(cols[i]))
                    g.DrawString(l[i], look.Tiny, b, x + 12f, y + 8f + i * 17f);
        }
    }
}
