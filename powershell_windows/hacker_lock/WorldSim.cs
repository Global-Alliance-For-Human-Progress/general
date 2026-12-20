// The Machine's view of the whole world: every device on the planet, the numbers that matter moving between
// cities, the traffic between cities, the search for one number across the world's cameras, the threats that
// come up anywhere, and the assets that are flown in. A threat in the home town is played out in the street
// level watch (Sim.cs). All of it is made up; the map is real.
using System;
using System.Collections.Generic;
using System.Globalization;

namespace HackerLock
{
    // a number that matters: a phone, laptop, vehicle or passport somewhere in the world, possibly on the move
    class WMark
    {
        public int City, Id, Score, Cat = 1;   // 1 relevant, 2 threat
        public string Kind = "SUBJECT", Where = "", Number = "", Role = "ROLE UNKNOWN";
        public DateTime Since, Until, TrackUntil;
        public bool Moving;
        public int To;
        public DateTime TripStart;
        public double TripSecs;
        public float X, Y;
        public readonly List<float[]> Trail = new List<float[]>();
        public string Label { get { return "SUBJECT " + Id; } }
    }

    // an asset: an agent stationed in a city, who can be flown to wherever he is needed
    class Unit
    {
        public int Id, City, From, To, Region, Status;   // status: 0 standing by, 1 on the move, 2 engaged
        public DateTime StatusUntil;
        public bool Forced;
        public float X, Y;
        public bool Flying, Busy, Arrived;
        public DateTime Start;
        public double Dur;
        public float Bulge = 0.18f;
    }

    // two numbers that are connected: associates, family, colleagues
    class WLink { public WMark A, B; }

    class WIncident
    {
        public int Stage;
        public DateTime StageStart;
        public string Kind, Label, Place;
        public double Conf;
        public int City;
        public float X, Y, Pct;
        public bool Home, LocalStarted, Recruit;
        public bool Remote;
        public readonly List<Unit> Agents = new List<Unit>();
        public readonly List<Attempt> Attempts = new List<Attempt>();
        public int AttemptNo;
    }

    class WSearch
    {
        public WMark Mark;
        public readonly List<int> Order = new List<int>();
        public int Step;
        public DateTime Next;
    }

    class Globe
    {
        public static readonly DateTime T0 = DateTime.UtcNow;
        public static readonly string[] StageText = { "LOCKING ON", "CALCULATING RESPONSE", "ASSETS EN ROUTE", "NEUTRALIZING", "NEUTRALIZED" };
        public static readonly double[] StageSecs = { 6.0, 6.0, 0, 14.0, 6.0 };
        static readonly string[] Kinds = { "PHONE", "CAR", "CARD", "PASSPORT" };
        static readonly string[] Threats = {
            "POSSIBLE VICTIM: THREATENED BY A KNOWN GANG MEMBER", "HOSTAGE SITUATION", "ARMS DEAL", "ASSASSINATION ATTEMPT", "KIDNAPPING IN PROGRESS", "BOMB THREAT",
            "CONTRACT KILLING PLOT", "DOMESTIC VIOLENCE", "VIOLENT CRIME IN PROGRESS", "ARMED ROBBERY PLANNED", "STALKER CLOSING IN ON A VICTIM"
        };
        static readonly string[] AttemptTexts = {
            "CALLING THE SUBJECT'S PHONE", "ALERTING LOCAL POLICE", "ASKING A LOCAL CONTACT TO INTERVENE", "SENDING A WARNING TO THE SUBJECT'S PHONE",
            "ASKING THE NEAREST SECURITY GUARD TO CHECK", "CALLING A NEIGHBOUR TO CHECK", "CALLING THE SUBJECT'S FAMILY", "ALERTING THE LOCAL SECURITY SERVICE",
            "CALLING THE SUBJECT'S EMPLOYER", "SENDING A PATROL CAR TO THE ADDRESS", "ASKING A PASSER-BY TO CHECK ON THE SUBJECT"
        };
        static readonly string[] Sources = {
            "DMV RECORDS", "PHONE RECORDS", "TRANSIT CARDS", "CCTV ARCHIVE", "FINANCIAL RECORDS", "SATELLITE IMAGERY",
            "EMAIL METADATA", "PARKING CAMERAS", "HOSPITAL ADMISSIONS", "AIRLINE MANIFESTS"
        };
        public static readonly string[] RegionNames = { "ASIA", "EUROPE", "NORTH AMERICA", "AFRICA", "SOUTH AMERICA", "OCEANIA" };

        public readonly WorldData W;
        public Watch Local;                  // the city being watched now (a street map exists for it)
        public int HomeIdx;                  // its place on the globe
        public readonly List<CityInfo> Catalog = new List<CityInfo>();   // every city with a street map
        public readonly List<int> CatalogIdx = new List<int>();          // their places on the globe
        public int CurrentCat = -1;
        readonly Random rnd = new Random(Guid.NewGuid().GetHashCode());
        public readonly List<WMark> Marks = new List<WMark>();
        public readonly List<Unit> Units = new List<Unit>();
        public readonly List<WLink> Links = new List<WLink>();
        public readonly List<string> Feed = new List<string>(), Stream = new List<string>(), History = new List<string>();
        public readonly List<Sighting> Sightings = new List<Sighting>();
        public readonly List<float[]> Pulses = new List<float[]>();   // x, y, start seconds, tone
        public WIncident Cur;
        public readonly TargetBoard Board = new TargetBoard();
        public readonly WorldOverlay Overlay;                  // satellites, aircraft, bases, ships and tunnels over the world   // the people the Machine has picked out, wherever the map is
        public WSearch Search;
        public WMark FoundMark;
        public DateTime FoundAt = DateTime.MinValue;
        public double DeviceBase, DeviceDrift;
        public long Analyzed;
        public int Resolved, NumbersToday;
        public double[] RegionShare = new double[6];
        public int[] RiskCity = new int[8];
        public float[] RiskVal = new float[8];
        public bool LocalActive;
        // the live graphs on the dashboards: one sample a second, newest last
        public const int SerLen = 120;
        public static readonly string[] SerNames = { "NEW DEVICES / SEC", "CAMERA QUERIES / SEC", "FACE MATCHES / MIN", "NETWORK LOAD %", "THREAT INDEX" };
        public readonly float[][] Ser = new float[5][];
        readonly float[] serLvl = { 5200f, 90000f, 420f, 58f, 22f };
        readonly float[] serBurst = new float[5];

        readonly double[] cum;
        readonly int pickable;
        DateTime last, nextMark, nextIncident, nextLine, nextStream, nextSecond, nextSearch, nextPulse;
        int feedBurst, streamBurst;

        public Globe(WorldData world, Watch local)
        {
            W = world; Local = local;
            Overlay = new WorldOverlay(world);
            // every city that has a street map is a place on the globe that can be picked
            Catalog.AddRange(City.Catalog());
            foreach (CityInfo ci in Catalog)
            {
                WCity wc = new WCity();
                wc.Name = ci.Name; wc.Iso = ci.Iso; wc.Lat = ci.Lat; wc.Lon = ci.Lon; wc.X = Merc.X(wc.Lon); wc.Y = Merc.Y(wc.Lat);
                wc.Pop = 4200; wc.Home = true;
                W.Cities.Add(wc);
                CatalogIdx.Add(W.Cities.Count - 1);
                if (string.Equals(ci.Name, local.City.Name, StringComparison.OrdinalIgnoreCase)) { HomeIdx = W.Cities.Count - 1; CurrentCat = Catalog.Count - 1; }
            }
            if (CurrentCat < 0)
            {
                City hc = local.City;
                WCity home = new WCity();
                home.Name = hc.Name; home.Iso = ""; home.Lat = hc.Lat0; home.Lon = hc.Lon0; home.X = Merc.X(home.Lon); home.Y = Merc.Y(home.Lat);
                home.Pop = 4200; home.Home = true;
                W.Cities.Add(home);
                HomeIdx = W.Cities.Count - 1;
            }

            pickable = Math.Min(W.Cities.Count - 1, 1800);
            cum = new double[pickable];
            double t = 0;
            for (int i = 0; i < pickable; i++) { t += Math.Pow(W.Cities[i].Pop, 0.62); cum[i] = t; }
            double allPop = 0;
            foreach (WCity c in W.Cities) allPop += c.Pop;
            DeviceBase = 8.2e9;   // everyone on Earth

            // the assets: agents stationed in cities in every region of the world
            for (int r = 0; r < 6; r++)
                for (int k = 0; k < 4; k++)
                {
                    Unit u = new Unit();
                    u.Id = rnd.Next(1000, 9999);
                    u.Region = r;
                    for (int tries = 0; tries < 200; tries++)
                    {
                        int c = rnd.Next(Math.Min(700, W.Cities.Count - 1));
                        if (RegionOf(W.Cities[c]) == r) { u.City = c; break; }
                    }
                    u.X = W.Cities[u.City].X; u.Y = W.Cities[u.City].Y;
                    u.Status = rnd.Next(3); u.StatusUntil = DateTime.UtcNow.AddSeconds(rnd.Next(5, 40));
                    Units.Add(u);
                }
            for (int i = 0; i < RiskCity.Length; i++) { RiskCity[i] = PickDistinctRisk(); RiskVal[i] = 10f + (float)rnd.NextDouble() * 50f; }

            DateTime now = DateTime.UtcNow;
            last = now; nextMark = now; nextIncident = now.AddYears(5); nextLine = now; nextStream = now; nextSecond = now; nextSearch = now.AddSeconds(25); nextPulse = now;
            Analyzed = 4800000000L + rnd.Next(0, 900000);
            Resolved = rnd.Next(300, 900); NumbersToday = rnd.Next(800, 4000);
            for (int i = 0; i < 8; i++) Feed.Add(Ambient());
            for (int i = 0; i < 9; i++) AddMark(now, true);
            UpdateRegions();
            for (int i = 0; i < 90; i++) SampleSeries();
        }

        // ------------------------------------------------------------------ cities

        public int PickCity()
        {
            double r = rnd.NextDouble() * cum[pickable - 1];
            int lo = 0, hi = pickable - 1;
            while (lo < hi) { int mid = (lo + hi) / 2; if (cum[mid] < r) lo = mid + 1; else hi = mid; }
            return lo;
        }

        int PickDistinctRisk()
        {
            for (int tries = 0; tries < 30; tries++)
            {
                int c = PickCity();
                bool dup = false;
                foreach (int o in RiskCity) if (o == c) dup = true;
                if (!dup) return c;
            }
            return PickCity();
        }

        public string Name(int city) { WCity c = W.Cities[city]; return c.Name.ToUpperInvariant() + ", " + c.Iso; }

        public static double Km(WCity a, WCity b)
        {
            double la1 = a.Lat * Math.PI / 180, la2 = b.Lat * Math.PI / 180, dl = (b.Lon - a.Lon) * Math.PI / 180, dp = la2 - la1;
            double h = Math.Sin(dp / 2) * Math.Sin(dp / 2) + Math.Cos(la1) * Math.Cos(la2) * Math.Sin(dl / 2) * Math.Sin(dl / 2);
            return 6371.0 * 2 * Math.Atan2(Math.Sqrt(h), Math.Sqrt(1 - h));
        }

        // a point on the curved line between two places (t from 0 to 1)
        public static void Bez(float ax, float ay, float bx, float by, float bulge, float t, out float x, out float y)
        {
            float mx = (ax + bx) / 2f, my = (ay + by) / 2f;
            float dx = bx - ax, dy = by - ay;
            float cx = mx - dy * bulge, cy = my + dx * bulge;
            float u = 1f - t;
            x = u * u * ax + 2f * u * t * cx + t * t * bx;
            y = u * u * ay + 2f * u * t * cy + t * t * by;
        }

        static int RegionOf(WCity c)
        {
            if (c.Lon < -30) return c.Lat > 12 ? 2 : 4;
            if (c.Lon > 110 && c.Lat < -10) return 5;
            if (c.Lon < 60 && c.Lat > 35) return 1;
            if (c.Lon < 52 && c.Lat <= 35) return 3;
            if (c.Lon >= 60 && c.Lat < -10) return 5;
            return 0;
        }

        void UpdateRegions()
        {
            double[] s = new double[6];
            foreach (WCity c in W.Cities) s[RegionOf(c)] += c.Pop;
            double t = 0;
            foreach (double v in s) t += v;
            for (int i = 0; i < 6; i++) RegionShare[i] = s[i] / t;
        }

        // ------------------------------------------------------------------ loading the next city in the background

        System.Threading.Thread loader;
        volatile Watch pendingW;
        volatile bool loadFailed;
        int pendingCat;

        public bool Loading { get { return loader != null; } }
        public bool LoadDone { get { return pendingW != null || loadFailed; } }

        public void BeginLoad(int cat)
        {
            if (loader != null) return;
            pendingCat = cat; pendingW = null; loadFailed = false;
            loader = new System.Threading.Thread(delegate ()
            {
                try { Watch wt = new Watch(City.Load(Catalog[cat].Dir)); wt.Manual = true; pendingW = wt; }
                catch (Exception) { loadFailed = true; }
            });
            loader.IsBackground = true;
            loader.Start();
        }

        // make the loaded city the one being watched; false if it could not be loaded
        public bool Commit()
        {
            bool ok = pendingW != null;
            if (ok) { Local = pendingW; HomeIdx = CatalogIdx[pendingCat]; CurrentCat = pendingCat; Board.Clear(); }
            pendingW = null; loader = null; loadFailed = false;
            return ok;
        }

        // everyone on Earth: a count that runs on with the clock, so it is never the same twice (about 2.2 more people a second)
        static readonly DateTime Epoch = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        public long Devices { get { return 8250000000L + (long)((DateTime.UtcNow - Epoch).TotalSeconds * 2.2); } }
        // what the Machine has looked at so far: also from the clock
        public long AnalyzedNow { get { return 3100000000L + (long)((DateTime.UtcNow - Epoch).TotalSeconds * 4100.0); } }

        // ------------------------------------------------------------------ one step

        public void Tick()
        {
            DateTime now = DateTime.UtcNow;
            if ((now - last).TotalMilliseconds < 12) return;
            float dt = (float)Math.Min(0.1, (now - last).TotalSeconds);
            last = now;
            Analyzed += rnd.Next(30000, 180000);
            Board.Step(Local, now);
            Overlay.Step();
            StepMarks(now);
            StepUnits(now);
            StepSearch(now);
            StepIncident(now);
            if (now >= nextLine) { AddFeed(Ambient()); nextLine = NextFeedTime(now); }
            if (now >= nextStream) { AddStream(); nextStream = NextStreamTime(now); }
            if (now >= nextPulse)
            {
                nextPulse = now.AddMilliseconds(500 + rnd.Next(1100));
                WCity c = W.Cities[PickCity()];
                Pulses.Add(new float[] { c.X, c.Y, (float)(now - T0).TotalSeconds, rnd.Next(3) });
                while (Pulses.Count > 14) Pulses.RemoveAt(0);
            }
            if (now >= nextSecond)
            {
                nextSecond = now.AddSeconds(1);
                DeviceDrift += rnd.Next(1, 5);   // births outnumber deaths by about three a second
                SampleSeries();
                for (int i = 0; i < RiskVal.Length; i++)
                {
                    RiskVal[i] += ((float)rnd.NextDouble() - 0.5f) * 5f + (rnd.Next(100) < 3 ? (float)rnd.NextDouble() * 22f - 8f : 0f);
                    RiskVal[i] = Math.Max(3f, Math.Min(96f, RiskVal[i] * 0.995f));
                    if (rnd.Next(100) < 1) { RiskCity[i] = PickDistinctRisk(); RiskVal[i] = 8f + (float)rnd.NextDouble() * 30f; }
                }
            }
        }

        // a second of the graphs: each series wanders, has bursts, and reacts to what the Machine is doing
        void SampleSeries()
        {
            float[] basev = { 5200f, 90000f, 420f, 58f, 22f };
            float[] noise = { 900f, 22000f, 90f, 7f, 5f };
            for (int i = 0; i < Ser.Length; i++)
            {
                float target = basev[i];
                if (i == 1 && Search != null) target *= 2.6f;
                if (i == 2 && FoundAt > DateTime.UtcNow.AddSeconds(-20)) target *= 2.2f;
                if (i == 3 && Cur != null) target += 22f;
                if (i == 4) target += Cur != null ? 45f : 0f;
                if (rnd.Next(100) < 4) serBurst[i] = (float)rnd.NextDouble() * noise[i] * 4f;
                serBurst[i] *= 0.82f;
                serLvl[i] += (target - serLvl[i]) * 0.15f + ((float)rnd.NextDouble() - 0.5f) * noise[i] * 0.9f;
                float v = serLvl[i] + serBurst[i];
                if (i == 3 || i == 4) v = Math.Max(2f, Math.Min(99f, v)); else v = Math.Max(0f, v);
                if (Ser[i] == null) { Ser[i] = new float[SerLen]; for (int k = 0; k < SerLen; k++) Ser[i][k] = target; }
                Array.Copy(Ser[i], 1, Ser[i], 0, SerLen - 1);
                Ser[i][SerLen - 1] = v;
            }
        }

        // lines come in bursts with quiet spells between
        DateTime NextFeedTime(DateTime now)
        {
            if (feedBurst > 0) { feedBurst--; return now.AddMilliseconds(rnd.Next(400, 1800)); }
            double r = rnd.NextDouble(), l = rnd.NextDouble();
            double gap = r < 0.4 ? 4 + rnd.NextDouble() * 6 : r < 0.8 ? 10 + rnd.NextDouble() * 15 : 25 + rnd.NextDouble() * 45;
            feedBurst = l < 0.55 ? 0 : l < 0.85 ? rnd.Next(1, 4) : rnd.Next(4, 9);
            return now.AddSeconds(gap);
        }

        DateTime NextStreamTime(DateTime now)
        {
            if (streamBurst > 0) { streamBurst--; return now.AddMilliseconds(rnd.Next(200, 900)); }
            double r = rnd.NextDouble();
            double gap = r < 0.5 ? 3 + rnd.NextDouble() * 5 : 8 + rnd.NextDouble() * 14;
            streamBurst = rnd.Next(1, 8);
            return now.AddSeconds(gap);
        }

        void AddFeed(string s) { Feed.Add(s); while (Feed.Count > 40) Feed.RemoveAt(0); }

        void AddStream()
        {
            WCity c = W.Cities[PickCity()];
            string kind = Kinds[rnd.Next(Kinds.Length)];
            string line = "[" + kind + " " + rnd.Next(1000, 9999) + "] " + Coord(c.Lat + (rnd.NextDouble() - 0.5) * 0.2, c.Lon + (rnd.NextDouble() - 0.5) * 0.2) + "  " + c.Name.ToUpperInvariant() + ", " + c.Iso;
            Stream.Add(line);
            while (Stream.Count > 60) Stream.RemoveAt(0);
        }

        static string Coord(double lat, double lon)
        {
            return Math.Abs(lat).ToString("00.0000", CultureInfo.InvariantCulture) + (lat < 0 ? "S " : "N ") + Math.Abs(lon).ToString("000.0000", CultureInfo.InvariantCulture) + (lon < 0 ? "W" : "E");
        }

        // ------------------------------------------------------------------ the numbers that matter

        void AddMark(DateTime now, bool backdate)
        {
            WMark m = new WMark();
            m.City = PickCity();
            m.Id = rnd.Next(1000, 9999); m.Number = Ssn();
            int rr = rnd.Next(100);
            m.Role = rr < 45 ? "POSSIBLE VICTIM" : rr < 80 ? "POSSIBLE PERPETRATOR" : "ROLE UNKNOWN";
            m.Since = backdate ? now.AddSeconds(-rnd.Next(5, 120)) : now;
            m.Until = now.AddSeconds(90 + rnd.Next(150));
            m.Score = 52 + rnd.Next(46);
            m.X = W.Cities[m.City].X; m.Y = W.Cities[m.City].Y;
            m.Where = Name(m.City);
            Marks.Add(m);
            if (Marks.Count > 1 && rnd.Next(100) < 40)
            {
                WMark other = Marks[rnd.Next(Marks.Count - 1)];
                WLink lk = new WLink(); lk.A = m; lk.B = other;
                Links.Add(lk);
                if (!backdate) AddFeed("[SYS] " + m.Label + " IS CONNECTED TO " + other.Label + " (" + (rnd.Next(2) == 0 ? "ASSOCIATE" : "FAMILY") + ")");
            }
            if (!backdate) AddFeed("[REL] NUMBER " + m.Number + " RECEIVED. " + m.Label + " RELEVANT: " + m.Role + ". LAST SEEN IN " + m.Where);
        }

        void StepMarks(DateTime now)
        {
            for (int i = Marks.Count - 1; i >= 0; i--)
            {
                WMark m = Marks[i];
                if (m.Cat == 2) continue;
                if (m.Moving)
                {
                    double t = (now - m.TripStart).TotalSeconds / m.TripSecs;
                    if (t >= 1.0) { m.Moving = false; m.City = m.To; m.X = W.Cities[m.City].X; m.Y = W.Cities[m.City].Y; m.Where = Name(m.City); m.Trail.Clear(); Sight(m, now, true); }
                    else
                    {
                        WCity a = W.Cities[m.City], b = W.Cities[m.To];
                        Bez(a.X, a.Y, b.X, b.Y, 0.15f, (float)t, out m.X, out m.Y);
                        if (m.Trail.Count == 0 || (now - m.TripStart).TotalMilliseconds % 400 < 40) m.Trail.Add(new float[] { m.X, m.Y });
                    }
                    continue;
                }
                if (now > m.Until && now > m.TrackUntil && (Cur == null || Cur.City != m.City)) { Marks.RemoveAt(i); Links.RemoveAll(delegate (WLink k) { return k.A == m || k.B == m; }); continue; }
                // now and then a number travels to another city and is picked up there
                if (rnd.Next(6000) == 0 && Search == null)
                {
                    m.To = PickCity();
                    if (m.To != m.City)
                    {
                        m.Moving = true; m.TripStart = now; m.TripSecs = 40 + rnd.NextDouble() * 50;
                        m.Until = now.AddSeconds(m.TripSecs + 30);
                        m.Trail.Clear();
                        if (rnd.Next(2) == 0) AddFeed("[SYS] " + m.Label + " LEFT " + Name(m.City) + " FOR " + Name(m.To));
                    }
                }
            }
            if (now >= nextMark && Marks.Count < 16)
            {
                nextMark = now.AddMilliseconds(rnd.Next(6000, 20000));
                AddMark(now, false);
            }
        }

        void Sight(WMark m, DateTime now, bool arrive)
        {
            Sighting s = new Sighting();
            s.At = DateTime.Now; s.CamId = rnd.Next(100, 9999); s.Subject = m.Label; s.Where = Name(m.City); s.Match = 88 + rnd.NextDouble() * 11;
            Sightings.Insert(0, s);
            while (Sightings.Count > 14) Sightings.RemoveAt(Sightings.Count - 1);
            m.Where = "CAM " + s.CamId + "  " + s.Where;
            AddFeed("[CAM " + s.CamId + "] " + m.Label + " SIGHTED IN " + s.Where + ". MATCH " + s.Match.ToString("0.0", CultureInfo.InvariantCulture) + "%");
        }

        // ------------------------------------------------------------------ the search

        void StepSearch(DateTime now)
        {
            if (Search == null)
            {
                if (now >= nextSearch && Cur == null)
                {
                    List<WMark> cand = new List<WMark>();
                    foreach (WMark m in Marks) if (!m.Moving && m.Cat == 1) cand.Add(m);
                    if (cand.Count == 0) { nextSearch = now.AddSeconds(8); return; }
                    WSearch s = new WSearch();
                    s.Mark = cand[rnd.Next(cand.Count)];
                    int steps = 10 + rnd.Next(7);
                    for (int i = 0; i < steps; i++) s.Order.Add(PickCity());
                    s.Next = now.AddMilliseconds(1500);
                    s.Mark.Until = now.AddSeconds(120);
                    Search = s;
                    AddFeed("[SYS] LOCATE REQUEST: " + s.Mark.Label + ". SCANNING CAMERAS WORLDWIDE");
                }
            }
            else if (now >= Search.Next)
            {
                WSearch s = Search;
                if (s.Mark.Moving) { Search = null; nextSearch = now.AddSeconds(40); return; }
                if (s.Step < s.Order.Count)
                {
                    int c = s.Order[s.Step++];
                    Pulses.Add(new float[] { W.Cities[c].X, W.Cities[c].Y, (float)(now - T0).TotalSeconds, 3 });
                    if (s.Step % 4 == 0) AddFeed("[CAM] SCANNING FACES IN " + Name(c));
                    s.Next = now.AddMilliseconds(700 + rnd.Next(600));
                }
                else
                {
                    Pulses.Add(new float[] { s.Mark.X, s.Mark.Y, (float)(now - T0).TotalSeconds, 4 });
                    Sight(s.Mark, now, false);
                    FoundMark = s.Mark; FoundAt = now; s.Mark.TrackUntil = now.AddSeconds(30); s.Mark.Score = Math.Min(99, s.Mark.Score + 12);
                    AddFeed("[SYS] " + s.Mark.Label + " LOCATED IN " + Name(s.Mark.City) + ". TRACKING");
                    Search = null;
                    nextSearch = now.AddSeconds(60 + rnd.Next(90));
                }
            }
        }

        // ------------------------------------------------------------------ the assets

        // how many assets are active in a region, and how many of them are engaged right now
        public void RegionCounts(int r, out int active, out int engaged)
        {
            active = 0; engaged = 0;
            foreach (Unit u in Units) if (u.Region == r) { if (u.Status > 0) active++; if (u.Status == 2) engaged++; }
        }

        // an operation needs assets: some in the region of that city are engaged for a while
        public void Engage(int cityIdx, int n, double secs)
        {
            int r = RegionOf(W.Cities[cityIdx]), left = n;
            foreach (Unit u in Units)
                if (u.Region == r && left > 0 && u.Status != 2) { u.Status = 2; u.Forced = true; u.StatusUntil = DateTime.UtcNow.AddSeconds(secs); left--; }
        }

        void StepUnits(DateTime now)
        {
            foreach (Unit u in Units)
                if (now >= u.StatusUntil)
                {
                    u.Forced = false;
                    u.Status = rnd.Next(100) < 45 ? 0 : rnd.Next(100) < 60 ? 1 : 2;
                    u.StatusUntil = now.AddSeconds(6 + rnd.Next(40));
                    if (u.Status == 1 && !u.Flying)
                    {
                        int c = rnd.Next(Math.Min(700, W.Cities.Count - 1));
                        if (RegionOf(W.Cities[c]) == u.Region) Fly(u, c, 40 + rnd.NextDouble() * 50, now);
                    }
                }
            foreach (Unit u in Units)
            {
                if (!u.Flying) continue;
                double t = (now - u.Start).TotalSeconds / u.Dur;
                if (t >= 1.0)
                {
                    u.Flying = false; u.City = u.To; u.X = W.Cities[u.City].X; u.Y = W.Cities[u.City].Y;
                    if (Cur != null && Cur.Agents.Contains(u)) u.Arrived = true; else u.Busy = false;
                    continue;
                }
                WCity a = W.Cities[u.From], b = W.Cities[u.To];
                Bez(a.X, a.Y, b.X, b.Y, u.Bulge, (float)t, out u.X, out u.Y);
            }
        }

        void Fly(Unit u, int to, double secs, DateTime now)
        {
            u.From = u.City; u.To = to; u.Flying = true; u.Start = now; u.Dur = secs; u.Arrived = false;
            u.Bulge = (rnd.Next(2) == 0 ? 1 : -1) * (0.12f + (float)rnd.NextDouble() * 0.1f);
        }

        public double SecsLeft(Unit u, DateTime now)
        {
            if (u.Arrived) return 0;
            if (!u.Flying) return double.MaxValue;
            return Math.Max(0, u.Dur - (now - u.Start).TotalSeconds);
        }

        public double FirstEtaSecs()
        {
            if (Cur == null) return double.MaxValue;
            double best = double.MaxValue;
            DateTime now = DateTime.UtcNow;
            foreach (Unit u in Cur.Agents) best = Math.Min(best, SecsLeft(u, now));
            return best;
        }

        public string FirstEta()
        {
            double s = FirstEtaSecs();
            if (s == double.MaxValue) return "--:--";
            int n = (int)s;
            return (n / 60).ToString("00") + ":" + (n % 60).ToString("00");
        }

        public string EtaOf(Unit u)
        {
            int n = (int)Math.Max(0, SecsLeft(u, DateTime.UtcNow));
            return (n / 60).ToString("00") + ":" + (n % 60).ToString("00");
        }

        // ------------------------------------------------------------------ threats

        public void StartLocal()
        {
            if (Cur == null || !Cur.Home || Cur.LocalStarted) return;
            Cur.LocalStarted = true;
            LocalActive = true;
            Local.StartIncident();
        }

        void StepIncident(DateTime now)
        {
            if (Cur == null)
            {
                if (now >= nextIncident && !NewIncident(now)) nextIncident = now.AddSeconds(3);
                return;
            }
            WIncident inc = Cur;
            double el = (now - inc.StageStart).TotalSeconds;
            if (inc.Home && inc.LocalStarted)
            {
                // the street level watch plays it out
                if (Local.Cur == null)
                {
                    LocalActive = false;
                    if (Local.History.Count > 0) History.Insert(0, DateTime.Now.ToString("HH:mm:ss") + "  " + inc.Kind + "  " + inc.Place + "  " + Local.History[0].Substring(Math.Min(Local.History[0].Length, Local.History[0].LastIndexOf("  ") + 2)));
                    while (History.Count > 14) History.RemoveAt(History.Count - 1);
                    Resolved++;
                    FinishMark(inc);
                    Cur = null;
                    nextIncident = now.AddSeconds(rnd.Next(40, 90));
                }
                return;
            }
            if (inc.Stage == 0 && el >= StageSecs[0])
            {
                if (inc.Home) { inc.StageStart = now; return; }   // waiting for the camera to get there, then the street level takes over
                inc.Stage = 1; inc.StageStart = now;
                AddFeed("[SYS] POSITION OF " + inc.Label + " FIXED IN " + inc.Place + ". CALCULATING RESPONSE");
            }
            else if (inc.Stage == 1 && el >= StageSecs[1])
            {
                Dispatch(inc, now);
                inc.Stage = 2; inc.StageStart = now;
            }
            else if (inc.Stage == 2)
            {
                StepAttempts(inc, now);
                if (inc.Stage != 2) return;
                bool all = true;
                foreach (Unit u in inc.Agents) if (!u.Arrived) all = false;
                if (all || el > 400)
                {
                    inc.Stage = 3; inc.StageStart = now;
                    foreach (Unit u in inc.Agents) { u.Arrived = true; AddFeed("[AST] ASSET " + u.Id + " ON SITE IN " + inc.Place + ". NEUTRALIZING " + inc.Label); }
                }
            }
            else if (inc.Stage == 3)
            {
                inc.Pct = (float)Math.Min(1.0, el / StageSecs[3]);
                if (el >= StageSecs[3]) Finish(inc, now, false);
            }
            else if (inc.Stage == 4 && el >= StageSecs[4])
            {
                foreach (Unit u in inc.Agents) u.Busy = false;
                FinishMark(inc);
                Cur = null;
                nextIncident = now.AddSeconds(rnd.Next(40, 90));
            }
        }

        void FinishMark(WIncident inc)
        {
            foreach (WMark m in Marks) if (m.Cat == 2) m.Cat = 1;
            Marks.RemoveAll(delegate (WMark m) { return m.City == inc.City && m.Cat == 1 && m.Until < DateTime.UtcNow.AddSeconds(5); });
        }

        bool NewIncident(DateTime now)
        {
            WMark target = null;
            bool home = rnd.Next(100) < 80;
            if (!home)
            {
                List<WMark> cand = new List<WMark>();
                foreach (WMark m in Marks) if (!m.Moving && m.Cat == 1 && m.City != HomeIdx) cand.Add(m);
                if (cand.Count == 0) return false;
                target = cand[rnd.Next(cand.Count)];
            }
            WIncident inc = new WIncident();
            inc.Home = home;
            inc.City = home ? HomeIdx : target.City;
            WCity c = W.Cities[inc.City];
            inc.X = c.X; inc.Y = c.Y;
            inc.Kind = Threats[rnd.Next(Threats.Length)];
            inc.Place = Name(inc.City);
            inc.Label = home ? "PHONE " + rnd.Next(1000, 9999) : target.Label;
            inc.Conf = 91 + rnd.NextDouble() * 8.9;
            inc.Recruit = rnd.Next(100) < 25;
            inc.Stage = 0; inc.StageStart = now;
            if (target != null) { target.Cat = 2; target.Until = now.AddMinutes(10); }
            Cur = inc;
            AddFeed("[THR] " + inc.Label + " ASSESSED THREAT. PRIORITY HIGH");
            AddFeed("[THR] " + inc.Kind + " IN " + inc.Place + ". CONFIDENCE " + inc.Conf.ToString("0.0", CultureInfo.InvariantCulture) + "%");
            return true;
        }

        void Dispatch(WIncident inc, DateTime now)
        {
            WCity target = W.Cities[inc.City];
            List<Unit> free = new List<Unit>();
            foreach (Unit u in Units) if (!u.Busy && !u.Flying) free.Add(u);
            free.Sort(delegate (Unit a, Unit b) { return Km(W.Cities[a.City], target).CompareTo(Km(W.Cities[b.City], target)); });
            int roll = rnd.Next(100);
            int want = roll < 70 ? 1 : 2;
            for (int i = 0; i < free.Count && inc.Agents.Count < want; i++)
            {
                Unit u = free[i];
                double km = Km(W.Cities[u.City], target);
                u.Busy = true; inc.Agents.Add(u);
                if (km < 5) { u.Arrived = true; continue; }
                Fly(u, inc.City, Math.Min(240.0, 40 + km / 45.0), now);
                AddFeed("[AST] ASSET " + u.Id + " DISPATCHED FROM " + Name(u.From) + " (" + ((int)km).ToString("N0", CultureInfo.InvariantCulture) + " KM). ETA " + EtaOf(u));
            }
            if (inc.Agents.Count == 0) AddFeed("[AST] NO ASSET FREE. THREAT " + inc.Label + " ESCALATED");
        }

        void StepAttempts(WIncident inc, DateTime now)
        {
            if (inc.Attempts.Count == 0)
            {
                List<string> pool = new List<string>(AttemptTexts);
                for (int i = 0; i < 8; i++)
                {
                    int k = rnd.Next(pool.Count);
                    Attempt a = new Attempt();
                    a.Text = pool[k]; pool.RemoveAt(k);
                    a.Secs = 12 + rnd.NextDouble() * 14;
                    a.Chance = 0.06f + (float)rnd.NextDouble() * 0.05f;
                    inc.Attempts.Add(a);
                }
            }
            if (inc.AttemptNo >= inc.Attempts.Count) return;
            Attempt cur = inc.Attempts[inc.AttemptNo];
            if (cur.State == 0)
            {
                if (FirstEtaSecs() < 20) return;
                cur.State = 1; cur.Start = now;
                AddFeed("[SYS] TRYING: " + cur.Text);
            }
            else if (cur.State == 1 && (now - cur.Start).TotalSeconds >= cur.Secs)
            {
                bool ok = rnd.NextDouble() < cur.Chance;
                cur.State = ok ? 3 : 2;
                inc.AttemptNo++;
                if (ok) { AddFeed("[OK] WORKED: " + cur.Text); Finish(inc, now, true); }
                else AddFeed("[WARN] NO EFFECT: " + cur.Text);
            }
        }

        void Finish(WIncident inc, DateTime now, bool remote)
        {
            inc.Stage = 4; inc.StageStart = now; inc.Pct = 1f; inc.Remote = remote;
            bool recruit = inc.Recruit && !remote;
            if (remote) { AddFeed("[AST] THREAT " + inc.Label + " RESOLVED REMOTELY. ASSETS RECALLED"); AddFeed("[SYS] SUBJECT " + inc.Label + " DOWNGRADED. IRRELEVANT"); }
            else if (recruit) AddFeed("[AST] THREAT " + inc.Label + " NEUTRALIZED. SUBJECT RECRUITED AS ASSET");
            else { AddFeed("[AST] THREAT " + inc.Label + " NEUTRALIZED. ASSETS WITHDRAWING"); AddFeed("[SYS] SUBJECT " + inc.Label + " DOWNGRADED. IRRELEVANT"); }
            foreach (Unit u in inc.Agents) { if (u.Flying) { u.Flying = false; u.City = u.From; u.X = W.Cities[u.City].X; u.Y = W.Cities[u.City].Y; } u.Busy = false; u.Arrived = false; }
            Resolved++;
            History.Insert(0, DateTime.Now.ToString("HH:mm:ss") + "  " + inc.Kind + "  " + inc.Place + "  " + (remote ? "RESOLVED REMOTELY" : recruit ? "RECRUITED" : "NEUTRALIZED"));
            while (History.Count > 14) History.RemoveAt(History.Count - 1);
        }

        // ------------------------------------------------------------------ what the Machine says

        string Ssn() { return rnd.Next(100, 999) + "-" + rnd.Next(10, 99) + "-" + rnd.Next(1000, 9999); }

        string Ambient()
        {
            WCity c = W.Cities[PickCity()];
            string cn = c.Name.ToUpperInvariant() + ", " + c.Iso;
            switch (rnd.Next(26))
            {
                case 0: return "[SYS] SURVEILLANCE NODES ONLINE: " + rnd.Next(4100000, 4999999).ToString("N0", CultureInfo.InvariantCulture);
                case 1: return "[CAM " + rnd.Next(100, 9999) + "] SUBJECT " + rnd.Next(1000, 9999) + " ACQUIRED IN " + cn;
                case 2: return "[ID ] FACIAL MATCH " + (88 + rnd.NextDouble() * 11).ToString("0.0", CultureInfo.InvariantCulture) + "% IN " + cn;
                case 3: case 4: return "[NET] CROSS-REFERENCING " + Sources[rnd.Next(Sources.Length)];
                case 5: return "[NET] " + Sources[rnd.Next(Sources.Length)] + ": " + rnd.Next(2, 9000) + " MATCHES";
                case 6: NumbersToday++; return "[SYS] NUMBER RECEIVED " + Ssn();
                case 7: return "[SYS] ANOMALY SCORE " + (rnd.Next(1, 90) / 100.0).ToString("0.00", CultureInfo.InvariantCulture) + " ON " + Sources[rnd.Next(Sources.Length)];
                case 8: return "[SYS] " + rnd.Next(2, 4000) + " NUMBERS UNDER OBSERVATION IN " + cn;
                case 9: return "[SYS] NEURAL LINKS RECALCULATED, " + rnd.Next(100, 90000) + " SYNAPSES";
                case 10: return "[SYS] THREAT MODEL UPDATED, " + rnd.Next(2, 600) + " NEW INDICATORS";
                case 11: return "[SYS] BEHAVIOUR MODEL UPDATED, " + rnd.Next(2, 4000) + " NEW PATTERNS";
                case 12: return "[SYS] PREDICTING " + rnd.Next(20, 900) + " VIOLENT EVENTS IN THE NEXT HOUR WORLDWIDE";
                case 13: return "[SYS] CORRELATING " + rnd.Next(1200, 90000) + " PATTERNS ACROSS " + rnd.Next(3, 9) + " SOURCES";
                case 14: return "[SYS] RELEVANT NUMBER " + rnd.Next(1000, 9999) + " QUEUED FOR ASSET REVIEW";
                case 15: return "[AST] ASSET " + Units[rnd.Next(Units.Count)].Id + " STANDING BY IN " + Name(Units[rnd.Next(Units.Count)].City);
                case 16: return "[NET] CELL TOWER HANDOVER IN " + cn + ", " + rnd.Next(800, 90000) + " DEVICES";
                case 17: return "[NET] " + rnd.Next(4000, 400000) + " NEW DEVICES JOINED THE REGISTRY IN " + cn;
                case 18: return "[CAM " + rnd.Next(100, 9999) + "] PLATE READ " + (char)('A' + rnd.Next(26)) + (char)('A' + rnd.Next(26)) + "-" + rnd.Next(100, 999) + " IN " + cn;
                case 19: return "[SYS] LINK " + rnd.Next(1000, 9999) + " TO " + rnd.Next(1000, 9999) + " ESTABLISHED";
                case 20: return "[ID ] VOICE MATCH " + (86 + rnd.NextDouble() * 13).ToString("0.0", CultureInfo.InvariantCulture) + "% IN " + cn;
                case 21: return "[SYS] SUBJECT " + rnd.Next(1000, 9999) + ": " + rnd.Next(2, 9) + " ASSOCIATES FOUND IN " + cn;
                case 22: return "[SYS] NUMBER " + Ssn() + " RECEIVED: IRRELEVANT";
                case 23: return "[SYS] SUBJECT " + rnd.Next(1000, 9999) + " ROLE ASSESSED: " + (rnd.Next(2) == 0 ? "POSSIBLE VICTIM" : "POSSIBLE PERPETRATOR");
                case 24: return "[SYS] SUBJECT " + rnd.Next(1000, 9999) + " DOWNGRADED. IRRELEVANT";
                default: return "[NET] " + cn + ": " + rnd.Next(10, 9000) + " CAMERAS ONLINE";
            }
        }
    }
}
