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

    // One picture of the map at one scale: the wide one, or a close-up or overview painted around a target.
    class Level
    {
        public Bitmap Bmp;
        public float Fx, Fy, Z, Ax, Ay;   // the map point it is centred on, its scale and where on the screen that point sits
        public int PadX, PadY;            // the margin round the screen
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
        static readonly double[] StageSecs = { 4.4, 3.2, 0, 7.0, 4.5 };

        // the map and where it is centred
        Where spot;
        float mapK, mapX0, mapY0, mapTop, mapBottom;   // pixels per degree of latitude, and the map's edges
        double vLon0, vLat1, cosLat, lonSpan, latSpan;
        List<PointF[]> wLand = new List<PointF[]>();
        List<bool> wHome = new List<bool>();
        List<PointF[]> wLakes = new List<PointF[]>();
        List<object[]> wCountryLabels = new List<object[]>();   // text, position, is it home
        int hubEnd;
        Bitmap landBmp;   // the map, painted once, with a margin all round for the camera's slow zoom
        int landPadX, landPadY;
        bool watchMain;
        int seenLocation;
        float landDim = 1f;

        // The camera: it closes in on a target like a surveillance satellite and pulls back out again.
        // The wide picture is the baked map above; a close-up is a second picture baked at the closer scale
        // (the tile) so the roads stay sharp. Everything is drawn through S(), the map to screen mapping.
        float camLogZ, camVz, camFx, camFy, camVx, camVy, camAx, camAy, camZ = 1f, camTz = 1f, camTx, camTy;
        double camT;
        DateTime camLast;
        bool camReady;
        Level baseLevel, curLevelRef;
        readonly List<Level> tiles = new List<Level>();
        readonly List<float> bakeQueue = new List<float>();
        static readonly float[] LevelZooms = { 0.42f, 1.7f, 3.0f, 5.2f };   // the overview, then three steps in
        float tilesFx, tilesFy, camFocusAmt, focusWant;
        bool haveTiles;
        float paintK = 1f;       // line weights while painting another scale
        float paintZ = 1f;
        bool paintTile;
        int scanSubject = -1;    // a number the camera is looking at between threats
        DateTime scanStart, nextScan;
        string scanPlace, scanPattern;
        int scanCam, scanAssoc;
        double scanMatch;
        static readonly string[] ScanPatterns = {
            "DAILY COMMUTE", "NIGHT MOVEMENTS", "FREQUENT TRAVEL", "UNREGISTERED PHONE", "CASH TRANSACTIONS",
            "ENCRYPTED CALLS", "MEETS THE SAME 3 PEOPLE", "SAFE HOUSE VISITS", "FALSE IDENTITY", "BORDER CROSSINGS"
        };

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
            DisposeTiles(); camFocusAmt = 0f; focusWant = 0f; scanSubject = -1; camReady = false; camLogZ = 0f; camVz = 0f; camVx = 0f; camVy = 0f; camZ = 1f; camTz = 1f;
            sparks.Clear(); incidents.Clear(); agents.Clear(); busyAssets.Clear();
            DateTime now = DateTime.UtcNow;
            nextIncident = now.AddSeconds(2.5);
            nextNumber = now.AddSeconds(rnd.Next(3, 7));
            nextScan = now.AddSeconds(rnd.Next(4, 8));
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
            World.LoadDetail(vLon0 - lonSpan * 1.1, vLat1 - latSpan * 2.1, vLon0 + lonSpan * 2.1, vLat1 + latSpan * 1.1);   // room for the overview too
            BakeLand(main ? 0.6f : 1f);
            camFx = camTx = (gx0 + gx1) / 2f; camFy = camTy = Height / 2f; camAx = camFx; camAy = camFy;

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
            StepCamera(now, t);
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
            for (int i = 0; i < subjects.Count; i++) if (subjects[i].Kind == 0 && subjects[i].Cat == 0 && !InIncident(i) && i != scanSubject) pool.Add(i);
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
                    // a pause with no threat: the camera goes looking at the numbers
                    DateTime quiet = now.AddSeconds(rnd.Next(8, 14));
                    if (nextIncident < quiet) nextIncident = quiet;
                    nextScan = now.AddSeconds(2.5);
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

        // ------------------------------------------------------------------ the camera

        static float Smooth(float x) { x = Math.Max(0f, Math.Min(1f, x)); return x * x * (3f - 2f * x); }

        // map position to screen position, through the camera
        PointF S(float x, float y) { return new PointF(camAx + camZ * (x - camFx), camAy + camZ * (y - camFy)); }

        // markers and rings grow a little as the camera closes in and shrink as it pulls out
        float Ms() { return Math.Max(0.7f, Math.Min(2.2f, 1f + (camZ > 1f ? 0.3f : 0.5f) * (camZ - 1f))); }

        // 0 on the normal picture, 1 once the camera is well in or well out
        float LensAmount() { return Math.Max(Smooth((camZ - 1.2f) / 1.2f), Smooth((0.85f - camZ) / 0.3f)); }

        bool SegOff(PointF a, PointF b)
        {
            return (a.X < 0 && b.X < 0) || (a.X > Width && b.X > Width) || (a.Y < 0 && b.Y < 0) || (a.Y > Height && b.Y > Height);
        }

        // Where on the screen the target sits while the camera is on it: clear of the log panel and the lock message.
        PointF FramePoint()
        {
            float w = Width, h = Height;
            if (scene != MAIN) return new PointF((gx0 + gx1) / 2f, (mapTop + mapBottom) / 2f);
            if (logCorner == 0) return new PointF(w * 0.25f, h * 0.72f);
            if (logCorner == 1) return new PointF(w * 0.25f, h * 0.30f);
            return new PointF(w * 0.76f, h * 0.34f);
        }

        void StepCamera(DateTime now, double t)
        {
            float dt = camReady ? (float)Math.Max(0.001, Math.Min(0.1, (now - camLast).TotalSeconds)) : 0.04f;
            camLast = now; camReady = true; camT = t;
            DirectCamera(now, t);
            StepBake();
            // Each channel is a critically damped spring toward where the director wants it, so every move eases in and out.
            float kz = camTz > camZ ? (camTz > 2f * camZ ? 4.2f : 5.5f) : 6.5f, kp = 8f;
            float lz = (float)Math.Log(Math.Max(0.2f, camTz));
            camVz += (kz * (lz - camLogZ) - 2f * (float)Math.Sqrt(kz) * camVz) * dt;
            camLogZ += camVz * dt;
            camVx += (kp * (camTx - camFx) - 2f * (float)Math.Sqrt(kp) * camVx) * dt; camFx += camVx * dt;
            camVy += (kp * (camTy - camFy) - 2f * (float)Math.Sqrt(kp) * camVy) * dt; camFy += camVy * dt;
            camZ = (float)Math.Exp(camLogZ);
            // the picture is centred on the map while idle and on the framing point while the camera is on a target
            camFocusAmt += (focusWant - camFocusAmt) * Math.Min(1f, dt * 3.5f);
            float ccx = (gx0 + gx1) / 2f, ccy = Height / 2f;
            float zf = Smooth(camFocusAmt);
            PointF p = FramePoint();
            float sway = LensAmount();
            camAx = ccx + (p.X - ccx) * zf + (float)Math.Sin(t * 1.3) * 1.6f * sway;
            camAy = ccy + (p.Y - ccy) * zf + (float)Math.Cos(t * 1.7) * 1.2f * sway;
            // the close-up pictures are not needed once the camera is back on the normal picture with nothing to look at
            if (haveTiles && incidents.Count == 0 && scanSubject < 0 && camZ > 0.85f && camZ < 1.12f && camTz > 0.85f && camTz < 1.12f) DisposeTiles();
        }

        void AimWide(double t)
        {
            float ccx = (gx0 + gx1) / 2f, ccy = Height / 2f;
            camTz = 1.03f + 0.025f * (float)Math.Sin(t * 0.21 + ph1);
            camTx = ccx - (float)Math.Sin(t * 0.13 + ph2) * Width * 0.015f;
            camTy = ccy - (float)Math.Cos(t * 0.11 + ph3) * Height * 0.012f;
            focusWant = 0f;
        }

        // Put the camera on a map position at a zoom. Pictures of the place at several scales are painted first (one
        // per frame); the camera does not go in until they are all there, and if it is still on somewhere else it
        // pulls back out before it starts on the new place.
        void AimTarget(float fx, float fy, float zoom)
        {
            if (!haveTiles || Gap(tilesFx, tilesFy, fx, fy) > 1.5f)
            {
                if (haveTiles && (camZ > 1.35f || camZ < 0.8f)) { AimWide(camT); return; }
                DisposeTiles();
                WantLevels(fx, fy);
            }
            if (zoom > 1.3f && bakeQueue.Count > 0) zoom = Math.Min(zoom, camTz > 1.3f ? camTz : 1.0f);
            camTz = zoom; camTx = fx; camTy = fy; focusWant = 1f;
        }

        // The overview: out to a regional view with the target in the middle, as the intelligence map does before it dives.
        void AimOverview(float fx, float fy) { AimTarget(fx, fy, LevelZooms[0]); }

        // The director: out to the overview and a dive in on each threat as the Machine locks on, back out to watch the
        // assets cross the network, in again as they arrive, then out; between threats it dives on a number.
        void DirectCamera(DateTime now, double t)
        {
            Incident inc = incidents.Count > 0 ? incidents[0] : null;
            if (inc != null)
            {
                scanSubject = -1;
                Subject s = subjects[inc.Subject];
                double el = (now - inc.StageStart).TotalSeconds;
                if (inc.Stage == 0)
                {
                    if (el < 0.9) AimOverview(s.BX, s.BY); else AimTarget(s.BX, s.BY, LevelZooms[LevelZooms.Length - 1]);
                }
                else if (inc.Stage == 1)
                {
                    if (el < 0.8) AimTarget(s.BX, s.BY, LevelZooms[LevelZooms.Length - 1]); else AimWide(t);   // then the whole picture: the assets being weighed up
                }
                else if (inc.Stage == 2)
                {
                    float left = 0f;
                    foreach (Agent a in inc.Agents) if (!a.Arrived) left = Math.Max(left, 1f - a.T / Math.Max(1f, a.Path.Count - 1));
                    if (left > 0f && left < 0.4f) AimTarget(s.BX, s.BY, LevelZooms[2]); else AimWide(t);
                }
                else if (inc.Stage == 3) AimTarget(s.BX, s.BY, LevelZooms[2] + (LevelZooms[3] - LevelZooms[2]) * inc.Pct);
                else if (el < 1.8) AimTarget(s.BX, s.BY, LevelZooms[2]);
                else AimWide(t);
                return;
            }
            if (scanSubject >= 0)
            {
                double el = (now - scanStart).TotalSeconds;
                if (scanSubject >= subjects.Count || el > 9.0)
                {
                    scanSubject = -1;
                    nextScan = now.AddSeconds(rnd.Next(5, 10));
                    AimWide(t);
                }
                else
                {
                    Subject s = subjects[scanSubject];
                    if (el < 0.7) AimOverview(s.BX, s.BY);
                    else if (el < 6.6) AimTarget(s.BX, s.BY, LevelZooms[2]);
                    else AimWide(t);
                }
                return;
            }
            AimWide(t);
            if (now >= nextScan && camZ < 1.25f && camZ > 0.8f) StartScan(now);
        }

        // The camera picks a number to look at: relevant numbers and assets more often than the rest.
        void StartScan(DateTime now)
        {
            List<int> pool = new List<int>();
            for (int i = hubEnd; i < subjects.Count; i++)
            {
                Subject s = subjects[i];
                if (s.Kind != 0 || InIncident(i)) continue;
                if (s.BX > gx1 - 420 && s.BY > mapBottom - 125) continue;   // not under the status corner
                if (s.BX < gx0 + 120 || s.BX > gx1 - 120 || s.BY < mapTop + 100 || s.BY > mapBottom - 100) continue;   // keep some map round it
                pool.Add(i);
                if (s.Cat == 1 || s.Cat == 3) { pool.Add(i); pool.Add(i); }
            }
            if (pool.Count == 0) { nextScan = now.AddSeconds(6); return; }
            scanSubject = pool[rnd.Next(pool.Count)];
            scanStart = now;
            Subject sub = subjects[scanSubject];
            scanPlace = subjects[NearestHub(sub)].Name;
            scanPattern = ScanPatterns[rnd.Next(ScanPatterns.Length)];
            scanCam = rnd.Next(1, 99); scanAssoc = rnd.Next(2, 9);
            scanMatch = 90 + rnd.NextDouble() * 9.5;
            lines.Add("[CAM " + scanCam.ToString("00") + "] SUBJECT " + sub.Name + " ACQUIRED NEAR " + scanPlace + ". ZOOMING");
        }

        // ------------------------------------------------------------------ the pictures at each scale

        void DisposeTiles()
        {
            foreach (Level l in tiles) l.Bmp.Dispose();
            tiles.Clear(); bakeQueue.Clear(); haveTiles = false; curLevelRef = null;
        }

        void WantLevels(float fx, float fy)
        {
            tilesFx = fx; tilesFy = fy; haveTiles = true;
            bakeQueue.Clear();
            foreach (float z in LevelZooms) bakeQueue.Add(z);
        }

        void StepBake()
        {
            if (bakeQueue.Count == 0) return;
            float z = bakeQueue[0];
            bakeQueue.RemoveAt(0);
            BakeTile(tilesFx, tilesFy, z);
        }

        // Paints the map again at another scale around one place, into a picture that covers the screen with a margin,
        // with the place at the framing point. The wide picture's numbers are put back afterwards.
        void BakeTile(float fx, float fy, float zt)
        {
            PointF p = FramePoint();
            float sK = mapK, sX0 = mapX0, sY0 = mapY0, sTop = mapTop, sBottom = mapBottom, sG0 = gx0, sG1 = gx1;
            double sLon0 = vLon0, sLat1 = vLat1, sLonSpan = lonSpan, sLatSpan = latSpan;
            List<PointF[]> sLand = wLand, sLakes = wLakes; List<bool> sHome = wHome; List<object[]> sLabels = wCountryLabels;
            try
            {
                int padX = (int)(Width * 0.15f), padY = (int)(Height * 0.15f);
                float k2 = sK * zt;
                float x0 = p.X + zt * (sX0 - fx), y0 = p.Y + zt * (sY0 - fy);
                double lonLeft = sLon0 + (-padX - x0) / (cosLat * k2);
                double latTop = sLat1 - (-padY - y0) / k2;
                mapK = k2; mapX0 = -padX; mapY0 = -padY; vLon0 = lonLeft; vLat1 = latTop;
                lonSpan = (Width + 2 * padX) / (cosLat * k2); latSpan = (Height + 2 * padY) / k2;
                gx0 = -padX; gx1 = Width + padX; mapTop = -padY; mapBottom = Height + padY;
                wLand = new List<PointF[]>(); wHome = new List<bool>(); wLakes = new List<PointF[]>(); wCountryLabels = new List<object[]>();
                paintK = Math.Max(0.85f, Math.Min(2.2f, 1f + 0.25f * (zt - 1f))); paintTile = true; paintZ = zt;
                ProjectLand();
                Bitmap bmp = new Bitmap(Width + 2 * padX, Height + 2 * padY, PixelFormat.Format32bppPArgb);
                using (Graphics bgx = Graphics.FromImage(bmp))
                {
                    bgx.SmoothingMode = SmoothingMode.AntiAlias;
                    bgx.TranslateTransform(padX, padY);
                    PaintLand(bgx, landDim);
                }
                Level l = new Level();
                l.Bmp = bmp; l.Fx = fx; l.Fy = fy; l.Z = zt; l.Ax = p.X; l.Ay = p.Y; l.PadX = padX; l.PadY = padY;
                tiles.Add(l);
            }
            finally
            {
                mapK = sK; mapX0 = sX0; mapY0 = sY0; mapTop = sTop; mapBottom = sBottom; gx0 = sG0; gx1 = sG1;
                vLon0 = sLon0; vLat1 = sLat1; lonSpan = sLonSpan; latSpan = sLatSpan;
                wLand = sLand; wLakes = sLakes; wHome = sHome; wCountryLabels = sLabels;
                paintK = 1f; paintTile = false; paintZ = 1f;
            }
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
            float ms = Ms();
            float W = Width, H = Height;

            DrawLand(g);

            // the network: main roads between cities, and the links out to the numbers
            using (Pen link = new Pen(Color.FromArgb(60, pale), 1f))
                foreach (int[] e in edges)
                {
                    Subject a = subjects[e[0]], b = subjects[e[1]];
                    PointF pa = S(a.X, a.Y), pb = S(b.X, b.Y);
                    if (SegOff(pa, pb)) continue;
                    int top = Math.Max(a.Kind == 0 ? a.Cat : 0, b.Kind == 0 ? b.Cat : 0);
                    bool road = a.Kind != 0 && b.Kind != 0;
                    Color c = top == 2 ? Theme.Red : top == 1 ? Theme.Yellow : top == 3 ? Theme.Blue : pale;
                    int alpha = top == 2 ? 160 : top == 0 ? (road ? 80 : 34) : 70;
                    link.Color = Color.FromArgb((int)(alpha * dim + 8), c);
                    link.Width = road ? 1.4f : 1f;
                    link.DashStyle = road ? DashStyle.Dot : DashStyle.Solid;
                    g.DrawLine(link, pa, pb);
                }

            foreach (Incident inc in incidents) DrawIncidentUnder(g, inc, t, ms);

            // activity firing through the network
            using (SolidBrush dot = new SolidBrush(Color.FromArgb(235, Color.White)))
            using (SolidBrush halo = new SolidBrush(Color.FromArgb(55, 190, 220, 255)))
            using (Pen tail = new Pen(Color.FromArgb(120, 200, 225, 255), 1.5f))
                foreach (Spark sp in sparks)
                {
                    Subject a = subjects[sp.A], b = subjects[sp.B];
                    PointF q = S(a.X + (b.X - a.X) * sp.T, a.Y + (b.Y - a.Y) * sp.T);
                    if (q.X < -20 || q.X > W + 20 || q.Y < -20 || q.Y > H + 20) continue;
                    float dx = (b.X - a.X) / sp.Len, dy = (b.Y - a.Y) / sp.Len;
                    g.DrawLine(tail, q.X, q.Y, q.X - dx * 12f * ms, q.Y - dy * 12f * ms);
                    g.FillEllipse(halo, q.X - 4f * ms, q.Y - 4f * ms, 8f * ms, 8f * ms);
                    g.FillEllipse(dot, q.X - 1.5f * ms, q.Y - 1.5f * ms, 3f * ms, 3f * ms);
                }

            // the cities
            for (int i = 0; i < hubEnd; i++)
            {
                Subject s = subjects[i];
                PointF q = S(s.X, s.Y);
                if (q.X < -40 || q.X > W + 40 || q.Y < -40 || q.Y > H + 40) continue;
                double pulse = 0.5 + 0.5 * Math.Sin(t * 1.6 + s.Ph);
                using (Pen ring = new Pen(Color.FromArgb((int)((80 + 90 * pulse) * dim + 20), s.Brand), 1.3f))
                    g.DrawEllipse(ring, q.X - 6f * ms, q.Y - 6f * ms, 12f * ms, 12f * ms);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(230, s.Brand)))
                {
                    g.FillRectangle(b, q.X - 2.5f * ms, q.Y - 2.5f * ms, 5f * ms, 5f * ms);
                    if (!s.Minor || camZ > 1.8f) g.DrawString(s.Name, look.Tiny, b, q.X + 9f * ms, q.Y - 15f * ms);
                }
            }

            // the numbers
            for (int i = hubEnd; i < subjects.Count; i++)
            {
                Subject s = subjects[i];
                PointF q = S(s.X, s.Y);
                if (q.X < -40 || q.X > W + 40 || q.Y < -40 || q.Y > H + 40) continue;
                Color c = theme.ClassColors[s.Cat];
                float r = (s.Cat == 2 ? 4.8f : s.Cat == 0 ? 2.6f : 3.6f) * ms;
                using (SolidBrush b = new SolidBrush(Color.FromArgb(s.Cat == 0 ? (int)(230 * dim) : 255, c)))
                {
                    g.FillEllipse(b, q.X - r, q.Y - r, r * 2f, r * 2f);
                    if (s.Cat > 0)
                    {
                        float h = (s.Cat == 2 ? 13f + (float)(2.0 * Math.Sin(t * 6 + s.Ph)) : 8.5f) * ms;
                        DrawBrackets(g, c, q.X, q.Y, h);
                        if (s.Cat != 3 || busyAssets.Contains(i) || s.Flash > 0 || camZ > 1.8f)
                            g.DrawString(s.Name, look.Tiny, b, q.X + h + 3f, q.Y - 7f);
                    }
                    else if (s.Flash > 0 || camZ > 2.2f) g.DrawString(s.Name, look.Tiny, b, q.X + r + 4f, q.Y - 7f);
                }
                if (s.Flash > 0)
                {
                    float fr = (7f + (40 - Math.Min(40, s.Flash)) * 0.9f) * ms;
                    using (Pen ring = new Pen(Color.FromArgb(Math.Min(255, s.Flash * 8), Color.White), 1.5f))
                        g.DrawEllipse(ring, q.X - fr, q.Y - fr, fr * 2f, fr * 2f);
                }
            }

            foreach (Agent a in agents) DrawAgent(g, a, t, ms);

            DrawLens(g, t);

            List<RectangleF> placed = new List<RectangleF>();
            foreach (Incident inc in incidents) DrawIncidentCard(g, inc, placed);
            DrawScanCard(g, t, ms);

            DrawScale(g);
            DrawMachineStatus(g);
        }

        // The picture that suits the camera's scale best out of the wide one and the ones painted round the target:
        // the sharpest that covers the whole screen. (Blending two big pictures is too slow to do while the camera moves.)
        void DrawLand(Graphics g)
        {
            Level l = PickLevel();
            if (l == null || l.Bmp == null) return;
            float k = camZ / l.Z;
            GraphicsState st = g.Save();
            g.TranslateTransform(camAx + camZ * (l.Fx - camFx) - k * l.Ax, camAy + camZ * (l.Fy - camFy) - k * l.Ay);
            g.ScaleTransform(k, k);
            g.DrawImage(l.Bmp, new Rectangle(-l.PadX, -l.PadY, l.Bmp.Width, l.Bmp.Height));
            g.Restore(st);
        }

        // how far inside the picture's edge the screen is (negative: the picture's edge would show)
        float Slack(Level l)
        {
            float k = camZ / l.Z;
            float ox = camAx + camZ * (l.Fx - camFx), oy = camAy + camZ * (l.Fy - camFy);
            float qx0 = l.Ax + (0f - ox) / k, qx1 = l.Ax + (Width - ox) / k;
            float qy0 = l.Ay + (0f - oy) / k, qy1 = l.Ay + (Height - oy) / k;
            return Math.Min(Math.Min(qx0 + l.PadX, l.PadX + Width - qx1), Math.Min(qy0 + l.PadY, l.PadY + Height - qy1));
        }

        Level PickLevel()
        {
            Level best = baseLevel; float bs = float.MaxValue;
            for (int i = -1; i < tiles.Count; i++)
            {
                Level l = i < 0 ? baseLevel : tiles[i];
                if (l == null) continue;
                if (Slack(l) < (l == curLevelRef ? 0f : 12f)) continue;   // would show its edge
                float lk = (float)Math.Log(camZ / l.Z);
                float score = lk >= 0f ? lk * 1.6f : -lk;                 // looking too big (soft) is worse than too small
                if (l == curLevelRef) score -= 0.12f;                     // stay on the picture in use unless another is clearly better
                if (score < bs) { bs = score; best = l; }
            }
            curLevelRef = best;
            return best;
        }

        // The map does not change while a scene runs, so it is painted once into a picture and drawn from that.
        void BakeLand(float dim)
        {
            if (landBmp != null) landBmp.Dispose();
            landDim = dim;
            landPadX = (int)(Width * 0.08f); landPadY = (int)(Height * 0.08f);
            landBmp = new Bitmap(Width + 2 * landPadX, Height + 2 * landPadY, PixelFormat.Format32bppPArgb);
            using (Graphics bg = Graphics.FromImage(landBmp))
            {
                bg.SmoothingMode = SmoothingMode.AntiAlias;
                bg.TranslateTransform(landPadX, landPadY);
                PaintLand(bg, dim);
            }
            baseLevel = new Level();
            baseLevel.Bmp = landBmp; baseLevel.Z = 1f; baseLevel.PadX = landPadX; baseLevel.PadY = landPadY;
            baseLevel.Fx = baseLevel.Ax = (gx0 + gx1) / 2f; baseLevel.Fy = baseLevel.Ay = Height / 2f;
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
            float k = paintK;
            bool far = paintZ < 0.7f;   // the overview: only the big things
            // a grid of latitude and longitude
            double step = latSpan <= 2.6 ? 0.5 : latSpan <= 6 ? 1 : latSpan <= 14 ? 2 : 5;
            if (paintTile) step = latSpan <= 0.45 ? 0.05 : latSpan <= 0.9 ? 0.1 : latSpan <= 1.8 ? 0.2 : latSpan <= 2.6 ? 0.5 : latSpan <= 6 ? 1 : latSpan <= 14 ? 2 : 5;
            using (Pen grid = new Pen(Color.FromArgb((int)(20 * dim + 8), 150, 190, 230), 1f))
            using (SolidBrush lab = new SolidBrush(Color.FromArgb(90, 150, 190, 230)))
            {
                for (double lon = Math.Ceiling(vLon0 / step) * step; lon < vLon0 + lonSpan; lon += step)
                {
                    float x = Proj(lon, 0).X;
                    g.DrawLine(grid, x, mapTop, x, mapBottom);
                    g.DrawString(Math.Abs(lon).ToString("0.###", CultureInfo.InvariantCulture) + (lon < 0 ? "W" : "E"), look.Tiny, lab, x + 3f, mapTop);
                }
                for (double lat = Math.Ceiling((vLat1 - latSpan) / step) * step; lat < vLat1; lat += step)
                {
                    float y = Proj(0, lat).Y;
                    g.DrawLine(grid, gx0, y, gx1, y);
                    g.DrawString(Math.Abs(lat).ToString("0.###", CultureInfo.InvariantCulture) + (lat < 0 ? "S" : "N"), look.Tiny, lab, gx0 + 4f, y - 14f);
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
            using (Pen region = new Pen(Color.FromArgb((int)(100 * dim + 30), Muted), 1f * k))
            {
                region.DashStyle = DashStyle.Dot;
                foreach (Piece p in World.Admin1) if (PieceInView(p) && p.Lon.Length >= 2) g.DrawLines(region, ProjPiece(p));
            }
            using (Pen river = new Pen(Color.FromArgb((int)(140 * dim + 50), 70, 140, 215), 1.3f * k))
                foreach (Piece p in World.Rivers) if (PieceInView(p) && p.Lon.Length >= 2) g.DrawLines(river, ProjPiece(p));
            using (Pen rail = new Pen(Color.FromArgb((int)(110 * dim + 40), 160, 175, 195), 1f * k))
            {
                rail.DashPattern = new float[] { 5f, 3f };
                if (!far) foreach (Piece p in World.Rail) if (PieceInView(p) && p.Lon.Length >= 2) g.DrawLines(rail, ProjPiece(p));
            }

            // roads: the small ones first so the motorways lie on top
            using (Pen minor = new Pen(Color.FromArgb((int)(66 * dim + 24), 130, 150, 170), 0.9f * k))
            using (Pen main = new Pen(Color.FromArgb((int)(120 * dim + 40), 180, 198, 216), 1.2f * k))
            using (Pen motorway = new Pen(Color.FromArgb((int)(180 * dim + 50), 232, 240, 248), 1.7f * k))
            {
                Pen[] pens = { motorway, main, minor };
                for (int kind = 2; kind >= 0; kind--)
                    if (!(far && kind > 0)) foreach (Piece p in World.Roads)
                        if (p.Kind == kind && PieceInView(p) && p.Lon.Length >= 2) g.DrawLines(pens[kind], ProjPiece(p));
            }

            // borders on top of the roads
            using (Pen homeBorder = new Pen(Color.FromArgb((int)(170 * dim + 50), 150, 200, 235), 2f * k))
            using (Pen otherBorder = new Pen(Color.FromArgb((int)(150 * dim + 60), Muted), 1.2f * k))
                for (int i = 0; i < wLand.Count; i++) g.DrawPolygon(wHome[i] ? homeBorder : otherBorder, wLand[i]);
            using (SolidBrush water = new SolidBrush(Color.FromArgb(150, 4, 10, 20)))
            using (Pen shore = new Pen(Color.FromArgb(110, 120, 180, 235), 1f * k))
                foreach (PointF[] lake in wLakes) { g.FillPolygon(water, lake); g.DrawPolygon(shore, lake); }

            // towns, airports and ports
            List<RectangleF> taken = new List<RectangleF>();
            using (SolidBrush town = new SolidBrush(Color.FromArgb((int)(150 * dim + 40), Muted)))
            using (SolidBrush townText = new SolidBrush(Color.FromArgb(175, 170, 190, 210)))
                foreach (City c in World.Cities)
                {
                    if (c.Lon < vLon0 || c.Lon > vLon0 + lonSpan || c.Lat > vLat1 || c.Lat < vLat1 - latSpan) continue;
                    if (far && c.Pop < 250000) continue;
                    PointF p = Proj(c.Lon, c.Lat);
                    float r = 1.8f * k;
                    g.FillEllipse(town, p.X - r, p.Y - r, r * 2f, r * 2f);
                    // a close-up names the towns too (the cities the Machine watches carry their own names)
                    if (paintTile && taken.Count < 80 && (far ? c.Pop >= 1000000 : paintZ >= 1.5f) && !IsHub(c.Name))
                    {
                        string name = c.Name.ToUpperInvariant();
                        SizeF sz = g.MeasureString(name, look.Tiny);
                        RectangleF box = new RectangleF(p.X + r + 3f, p.Y - 8f, sz.Width, 14f);
                        bool clash = false;
                        foreach (RectangleF o in taken) if (o.IntersectsWith(box)) { clash = true; break; }
                        if (clash) continue;
                        taken.Add(box);
                        g.DrawString(name, look.Tiny, townText, box.X, box.Y - 1f);
                    }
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
                        if (far && o.Size < 2) continue;
                        float r = (o.Size == 2 ? 6f : 4.5f) * (paintTile ? 1.3f : 1f);
                        g.DrawEllipse(air, p.X - r, p.Y - r, r * 2f, r * 2f);
                        g.DrawLine(air, p.X - r + 1.5f, p.Y, p.X + r - 1.5f, p.Y);
                        g.DrawLine(air, p.X, p.Y - r + 1.5f, p.X, p.Y + r - 1.5f);
                        if (o.Size >= 1 || paintTile) g.DrawString(o.Code, look.Tiny, airText, p.X + r + 2f, p.Y - 7f);
                    }
                    else if (latSpan <= 4.0 && !far)
                    {
                        float r = 4f * (paintTile ? 1.3f : 1f);
                        g.DrawPolygon(port, new[] { new PointF(p.X, p.Y - r), new PointF(p.X + r, p.Y), new PointF(p.X, p.Y + r), new PointF(p.X - r, p.Y) });
                    }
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

        bool IsHub(string name)
        {
            string up = name.ToUpperInvariant();
            for (int i = 0; i < hubEnd; i++) if (subjects[i].Name == up) return true;
            return false;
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
            float pxPerKm = mapK * camZ / 111.32f;
            double[] nice = { 1, 2, 5, 10, 20, 50, 100, 200, 500, 1000 };
            double km = nice[nice.Length - 1];
            foreach (double n in nice) if (n * pxPerKm >= 90) { km = n; break; }
            float px = (float)(km * pxPerKm);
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

        // ------------------------------------------------------------------ the lens: what the camera adds when it closes in

        // Viewfinder, cross hairs with a ruler, a sweeping scan line, zoom rush, a vignette, a readout of where it is looking.
        void DrawLens(Graphics g, double t)
        {
            float zf = LensAmount();
            float W = Width, H = Height;
            Color pale = Theme.Pale;
            Color rc = incidents.Count > 0 ? StageColor(incidents[0].Stage) : scanSubject >= 0 ? Theme.Yellow : pale;

            // the edges darken as the camera closes in
            if (zf > 0.02f)
            {
                int va = (int)(190 * zf);
                float vw = W * 0.2f, vh = H * 0.22f;
                using (LinearGradientBrush l = new LinearGradientBrush(new RectangleF(0f, 0f, vw + 1f, H), Color.FromArgb(va, 0, 0, 0), Color.FromArgb(0, 0, 0, 0), LinearGradientMode.Horizontal))
                    g.FillRectangle(l, 0f, 0f, vw, H);
                using (LinearGradientBrush r = new LinearGradientBrush(new RectangleF(W - vw - 1f, 0f, vw + 1f, H), Color.FromArgb(0, 0, 0, 0), Color.FromArgb(va, 0, 0, 0), LinearGradientMode.Horizontal))
                    g.FillRectangle(r, W - vw, 0f, vw, H);
                using (LinearGradientBrush tp = new LinearGradientBrush(new RectangleF(0f, 0f, W, vh + 1f), Color.FromArgb(va, 0, 0, 0), Color.FromArgb(0, 0, 0, 0), LinearGradientMode.Vertical))
                    g.FillRectangle(tp, 0f, 0f, W, vh);
                using (LinearGradientBrush bt = new LinearGradientBrush(new RectangleF(0f, H - vh - 1f, W, vh + 1f), Color.FromArgb(0, 0, 0, 0), Color.FromArgb(va, 0, 0, 0), LinearGradientMode.Vertical))
                    g.FillRectangle(bt, 0f, H - vh, W, vh);
            }

            // zoom rush: streaks out from the aim point while the zoom is moving fast
            float spd = Math.Abs(camVz);
            if (spd > 0.25f)
            {
                int alpha = (int)Math.Min(120, (spd - 0.25f) * 220f);
                using (Pen rush = new Pen(Color.FromArgb(alpha, 190, 220, 255), 1.2f))
                    for (int i = 0; i < 36; i++)
                    {
                        double ang = i * 0.1745 + Math.Sin(i * 7.3) * 0.08;
                        float r0 = 90f + (float)((Math.Sin(i * 12.9 + t * 9.0) * 0.5 + 0.5) * 140.0), r1 = r0 + 60f + (float)((Math.Sin(i * 3.1) * 0.5 + 0.5) * 120.0) * Math.Min(2f, spd);
                        g.DrawLine(rush, camAx + (float)Math.Cos(ang) * r0, camAy + (float)Math.Sin(ang) * r0 * 0.8f, camAx + (float)Math.Cos(ang) * r1, camAy + (float)Math.Sin(ang) * r1 * 0.8f);
                    }
            }

            if (zf <= 0.02f) return;

            // the viewfinder: corner brackets that snap in
            float inset = 26f + (1f - zf) * 60f, len = 54f;
            using (Pen vf = new Pen(Color.FromArgb((int)(210 * zf), pale), 2f))
            {
                g.DrawLines(vf, new[] { new PointF(inset, inset + len), new PointF(inset, inset), new PointF(inset + len, inset) });
                g.DrawLines(vf, new[] { new PointF(W - inset - len, inset), new PointF(W - inset, inset), new PointF(W - inset, inset + len) });
                g.DrawLines(vf, new[] { new PointF(inset, H - inset - len), new PointF(inset, H - inset), new PointF(inset + len, H - inset) });
                g.DrawLines(vf, new[] { new PointF(W - inset - len, H - inset), new PointF(W - inset, H - inset), new PointF(W - inset, H - inset - len) });
            }

            // a scan line sweeping across the picture
            float sx = (float)((t * 0.22) % 1.0) * W;
            using (LinearGradientBrush trail = new LinearGradientBrush(new RectangleF(sx - 180f, 0f, 181f, H), Color.FromArgb(0, 150, 200, 255), Color.FromArgb((int)(34 * zf), 150, 200, 255), LinearGradientMode.Horizontal))
                g.FillRectangle(trail, sx - 180f, 0f, 180f, H);
            using (Pen sweep = new Pen(Color.FromArgb((int)(70 * zf), 190, 225, 255), 1f))
                g.DrawLine(sweep, sx, 0f, sx, H);

            if (zf < 0.35f) return;
            float zr = Smooth((zf - 0.35f) / 0.65f);
            // cross hairs through the aim point, with a ruler
            using (Pen hair = new Pen(Color.FromArgb((int)(46 * zr), rc), 1f))
            using (Pen tick = new Pen(Color.FromArgb((int)(150 * zr), rc), 1f))
            {
                g.DrawLine(hair, 0f, camAy, W, camAy);
                g.DrawLine(hair, camAx, 0f, camAx, H);
                for (int i = -12; i <= 12; i++)
                {
                    if (i == 0) continue;
                    float l = i % 5 == 0 ? 9f : 5f;
                    g.DrawLine(tick, camAx + i * 20f, camAy - l, camAx + i * 20f, camAy + l);
                    g.DrawLine(tick, camAx - l, camAy + i * 20f, camAx + l, camAy + i * 20f);
                }
                // a turning ring round the aim point
                float rot = (float)(t * 60.0 % 360.0);
                using (Pen ring = new Pen(Color.FromArgb((int)(170 * zr), rc), 1.6f))
                    for (int i = 0; i < 4; i++) g.DrawArc(ring, camAx - 64f, camAy - 64f, 128f, 128f, rot + i * 90f, 52f);
            }

            // where it is looking
            double lon = vLon0 + (camFx - mapX0) / (cosLat * mapK), lat = vLat1 - (camFy - mapY0) / mapK;
            double metres = 111320.0 / (mapK * camZ);
            CultureInfo ci = CultureInfo.InvariantCulture;
            string[] rd = {
                camZ < 0.85f ? "SAT-7  WIDE AREA  LIVE" : "SAT-7  NADIR  LIVE",
                Math.Abs(lat).ToString("00.0000", ci) + (lat < 0 ? " S   " : " N   ") + Math.Abs(lon).ToString("000.0000", ci) + (lon < 0 ? " W" : " E"),
                "GROUND " + (metres < 100 ? metres.ToString("0.0", ci) : metres.ToString("0", ci)) + " M/PX   ZOOM " + camZ.ToString("0.0", ci) + "X"
            };
            float rw = 0f;
            foreach (string r in rd) rw = Math.Max(rw, g.MeasureString(r, look.Tiny).Width);
            float rx = Math.Max(40f, Math.Min(W - rw - 52f, camAx - rw / 2f)), ry = camAy + 84f;
            using (SolidBrush strip = new SolidBrush(Color.FromArgb((int)(170 * zr), 0, 0, 0)))
                g.FillRectangle(strip, rx - 8f, ry - 4f, rw + 16f, rd.Length * 16f + 8f);
            using (SolidBrush tb = new SolidBrush(Color.FromArgb((int)(240 * zr), pale)))
                for (int i = 0; i < rd.Length; i++) g.DrawString(rd[i], look.Tiny, tb, rx, ry + i * 16f);

            // a zoom ladder on the left edge, one tick for each doubling
            float gy0 = 160f, gh = 190f;
            float lo = (float)Math.Log(0.4), hi = (float)Math.Log(6.0);
            using (Pen gp = new Pen(Color.FromArgb((int)(150 * zr), pale), 1f))
            using (SolidBrush gb = new SolidBrush(Color.FromArgb((int)(220 * zr), pale)))
            {
                g.DrawLine(gp, 12f, gy0, 12f, gy0 + gh);
                float[] marks = { 0.5f, 1f, 2f, 4f };
                foreach (float z in marks)
                {
                    float yy = gy0 + gh - ((float)Math.Log(z) - lo) / (hi - lo) * gh;
                    g.DrawLine(gp, 12f, yy, 20f, yy);
                    g.DrawString(z.ToString("0.#", CultureInfo.InvariantCulture) + "X", look.Tiny, gb, 20f, yy - 7f);
                }
                float my = gy0 + gh - (float)Math.Max(0.0, Math.Min(1.0, (Math.Log(camZ) - lo) / (hi - lo))) * gh;
                g.FillPolygon(gb, new[] { new PointF(1f, my - 5f), new PointF(10f, my), new PointF(1f, my + 5f) });
            }
        }

        // The number the camera is looking at between threats: a tracking box and a short file on it.
        void DrawScanCard(Graphics g, double t, float ms)
        {
            if (scanSubject < 0 || scanSubject >= subjects.Count || incidents.Count > 0) return;
            float fade = Smooth((camZ - 1.8f) / 1.4f);
            if (fade <= 0.01f) return;
            Subject s = subjects[scanSubject];
            PointF p = S(s.X, s.Y);
            double el = (DateTime.UtcNow - scanStart).TotalSeconds;
            Color c = theme.ClassColors[s.Cat];
            Color box = Color.FromArgb((int)(255 * fade), c);

            // the box closes on the subject
            float h = (16f + 34f * (1f - Smooth((float)(el / 3.0))) + (float)Math.Sin(t * 5.0) * 1.5f) * Math.Max(1f, ms * 0.8f);
            DrawBrackets(g, box, p.X, p.Y, h);

            float w = 290f, ch = 92f;
            bool leftSide = p.X > Width * 0.55f;
            float x = leftSide ? p.X - 40f - w : p.X + 40f, y = p.Y - ch / 2f - 22f;
            x = Math.Max(8f, Math.Min(Width - w - 8f, x)); y = Math.Max(108f, Math.Min(Height - ch - 8f, y));
            RectangleF r = new RectangleF(x, y, w, ch);

            // the facial match works up to its result
            float prog = (float)Math.Max(0.0, Math.Min(1.0, (el - 0.9) / 3.2));
            bool done = prog >= 1f;
            string match = prog <= 0f ? "IDENTIFYING..." : "FACIAL MATCH " + (scanMatch * prog).ToString("0.0", CultureInfo.InvariantCulture) + "%" + (done ? "  RECORD LINKED" : "");

            using (Pen lead = new Pen(Color.FromArgb((int)(150 * fade), c), 1f))
                g.DrawLine(lead, p.X, p.Y, leftSide ? r.Right : r.X, r.Y + r.Height / 2f);
            using (SolidBrush bg = new SolidBrush(Color.FromArgb((int)(205 * fade), 0, 0, 0)))
                g.FillRectangle(bg, r);
            using (Pen edge = new Pen(Color.FromArgb((int)(220 * fade), c), 1.5f))
                g.DrawRectangle(edge, r.X, r.Y, r.Width, r.Height);
            using (SolidBrush head = new SolidBrush(Color.FromArgb((int)(255 * fade), c)))
            {
                g.DrawString("SUBJECT " + s.Name, look.Tiny, head, r.X + 10f, r.Y + 7f);
                string st = theme.StateNames[s.Cat];
                SizeF ss = g.MeasureString(st, look.Tiny);
                g.DrawString(st, look.Tiny, head, r.Right - ss.Width - 10f, r.Y + 7f);
            }
            using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(235 * fade), Theme.Pale)))
            {
                g.DrawString("NEAR " + scanPlace + "   CAM " + scanCam.ToString("00"), look.Tiny, b, r.X + 10f, r.Y + 25f);
                g.DrawString(match, look.Tiny, b, r.X + 10f, r.Y + 41f);
                g.DrawString(done ? "ASSOCIATES " + scanAssoc + "   " + scanPattern : "CROSS-REFERENCING RECORDS", look.Tiny, b, r.X + 10f, r.Y + 58f);
            }
            using (SolidBrush fill = new SolidBrush(Color.FromArgb((int)(255 * fade), c)))
            {
                g.FillRectangle(fill, r.X + 10f, r.Bottom - 14f, (r.Width - 20f) * Math.Max(0.02f, prog), 5f);
            }
            using (Pen track = new Pen(Color.FromArgb((int)(120 * fade), c), 1f))
                g.DrawRectangle(track, r.X + 10f, r.Bottom - 14f, r.Width - 20f, 5f);
        }

        // ------------------------------------------------------------------ threats on the map

        // Rings round a new threat, the Machine weighing up the assets, the net closing in, the all clear.
        void DrawIncidentUnder(Graphics g, Incident inc, double t, float ms)
        {
            Subject s = subjects[inc.Subject];
            PointF c0 = S(s.X, s.Y);
            double el = (DateTime.UtcNow - inc.StageStart).TotalSeconds;
            if (inc.Stage == 0)
            {
                for (int k = 0; k < 3; k++)
                {
                    float f = (float)((el * 80.0 + k * 45.0) % 135.0);
                    float r = f * ms;
                    using (Pen p = new Pen(Color.FromArgb((int)(180 * (1.0 - f / 135.0)), Theme.Red), 2f))
                        g.DrawEllipse(p, c0.X - r, c0.Y - r, r * 2f, r * 2f);
                }
                // the Machine locks on: long cross hairs through the threat
                float len = (float)Math.Min(1.0, el / 0.8) * 90f * ms;
                using (Pen cross = new Pen(Color.FromArgb(170, Theme.Red), 1f))
                {
                    g.DrawLine(cross, c0.X - len, c0.Y, c0.X + len, c0.Y);
                    g.DrawLine(cross, c0.X, c0.Y - len, c0.X, c0.Y + len);
                }
            }
            else if (inc.Stage == 1)
            {
                float a = 24f * ms;
                using (Pen p = new Pen(Color.FromArgb(200, Theme.Amber), 2f))
                {
                    g.DrawArc(p, c0.X - a, c0.Y - a, a * 2f, a * 2f, (float)(t * 200 % 360), 90f);
                    g.DrawArc(p, c0.X - a, c0.Y - a, a * 2f, a * 2f, (float)(t * 200 % 360) + 180f, 90f);
                }
                // the assets being weighed up, with how far each one is
                using (Pen dash = new Pen(Color.FromArgb(140, Theme.Blue), 1.2f))
                using (SolidBrush tb = new SolidBrush(Color.FromArgb(220, 170, 210, 255)))
                {
                    dash.DashStyle = DashStyle.Dot;
                    foreach (int ci in inc.Candidates)
                    {
                        Subject c = subjects[ci];
                        PointF pc = S(c.X, c.Y);
                        g.DrawLine(dash, c0, pc);
                        g.DrawString(Km(Gap(s.X, s.Y, c.X, c.Y)).ToString("0") + " KM", look.Tiny, tb, (c0.X + pc.X) / 2f + 4f, (c0.Y + pc.Y) / 2f - 14f);
                    }
                }
            }
            else if (inc.Stage == 3)
            {
                // the net closes: rings shrink onto the threat and a reticle locks on
                float r = (52f - 44f * inc.Pct) * ms;
                using (Pen p = new Pen(Color.FromArgb(210, Theme.Blue), 2f))
                {
                    g.DrawEllipse(p, c0.X - r, c0.Y - r, r * 2f, r * 2f);
                    g.DrawEllipse(p, c0.X - r * 0.6f, c0.Y - r * 0.6f, r * 1.2f, r * 1.2f);
                }
                using (Pen cross = new Pen(Color.FromArgb(220, Color.White), 1.5f))
                {
                    float o = r + 8f;
                    g.DrawLine(cross, c0.X - o, c0.Y, c0.X - o + 10f, c0.Y); g.DrawLine(cross, c0.X + o, c0.Y, c0.X + o - 10f, c0.Y);
                    g.DrawLine(cross, c0.X, c0.Y - o, c0.X, c0.Y - o + 10f); g.DrawLine(cross, c0.X, c0.Y + o, c0.X, c0.Y + o - 10f);
                }
            }
            else if (inc.Stage == 4)
            {
                float r = (float)(el * 40.0) * ms;
                using (Pen p = new Pen(Color.FromArgb((int)Math.Max(0, 220 - el * 50), Theme.Green), 2f))
                    g.DrawEllipse(p, c0.X - r, c0.Y - r, r * 2f, r * 2f);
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
                {
                    PointF a = S(subjects[path[i]].X, subjects[path[i]].Y), b = S(subjects[path[i + 1]].X, subjects[path[i + 1]].Y);
                    if (!SegOff(a, b)) g.DrawLine(p, a, b);
                }
                if (full + 1 < path.Count)
                {
                    PointF head = OnPath(path, upTo);
                    g.DrawLine(p, S(subjects[path[full]].X, subjects[path[full]].Y), S(head.X, head.Y));
                }
            }
        }

        void DrawAgent(Graphics g, Agent a, double t, float ms)
        {
            Color c = Theme.Blue;
            // the way it has come, and the way still to go
            DrawRoute(g, a.Path, a.T, Color.FromArgb(190, c), 2.5f);
            using (Pen ahead = new Pen(Color.FromArgb(80, c), 1.2f))
            {
                ahead.DashStyle = DashStyle.Dot;
                int from = (int)Math.Ceiling(a.T);
                for (int i = Math.Max(0, from); i + 1 < a.Path.Count; i++)
                {
                    PointF pa = S(subjects[a.Path[i]].X, subjects[a.Path[i]].Y), pb = S(subjects[a.Path[i + 1]].X, subjects[a.Path[i + 1]].Y);
                    if (!SegOff(pa, pb)) g.DrawLine(ahead, pa, pb);
                }
            }
            PointF w = OnPath(a.Path, a.T);
            PointF p = S(w.X, w.Y);
            if (p.X < -80 || p.X > Width + 80 || p.Y < -80 || p.Y > Height + 80) return;
            float d = 7f * ms;
            using (SolidBrush glow = new SolidBrush(Color.FromArgb(60, c))) g.FillEllipse(glow, p.X - d * 1.85f, p.Y - d * 1.85f, d * 3.7f, d * 3.7f);
            PointF[] diamond = { new PointF(p.X, p.Y - d), new PointF(p.X + d, p.Y), new PointF(p.X, p.Y + d), new PointF(p.X - d, p.Y) };
            using (SolidBrush fill = new SolidBrush(c)) g.FillPolygon(fill, diamond);
            using (Pen edge = new Pen(Color.White, 1.5f)) g.DrawPolygon(edge, diamond);
            string label = a.Label + (a.Returning ? "  RETURNING" : a.Arrived ? "  ON SITE" : "  ETA " + EtaText(a));
            SizeF ls = g.MeasureString(label, look.Tiny);
            using (SolidBrush strip = new SolidBrush(Color.FromArgb(160, 0, 0, 0)))
                g.FillRectangle(strip, p.X + d + 4f, p.Y - 8f, ls.Width - 2f, 15f);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(240, 170, 210, 255)))
                g.DrawString(label, look.Tiny, b, p.X + d + 5f, p.Y - 8f);
        }

        // A card by each threat: what it is, where, how sure the Machine is and how the response is going.
        void DrawIncidentCard(Graphics g, Incident inc, List<RectangleF> placed)
        {
            Subject s = subjects[inc.Subject];
            PointF sp = S(s.X, s.Y);
            Color sc = StageColor(inc.Stage);
            float w = 290f, h = 92f;
            float mx0 = Math.Max(0f, gx0), mx1 = Math.Min(Width, gx1);
            bool leftSide = sp.X > mx0 + (mx1 - mx0) * 0.55f;
            float x = leftSide ? sp.X - 34f - w : sp.X + 34f, y = sp.Y - h / 2f - 22f;
            x = Math.Max(mx0 + 4f, Math.Min(mx1 - w - 4f, x));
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
                g.DrawLine(lead, sp.X, sp.Y, leftSide ? r.Right : r.X, r.Y + r.Height / 2f);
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
