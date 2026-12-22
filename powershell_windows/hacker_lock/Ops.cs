// What the Machine is working on: the incidents (threats found anywhere in the world, several at the same time, each in its own
// stage) and the field assets in every city. This is only the story (who is where in the story, when it changes, how it ends);
// the picture of it on the streets is made by CityScene, and only for the city the camera is in.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;

namespace HackerLock
{
    // one of the Machine's own people in a city: on foot or in a car, patrolling until it is sent
    class FieldAsset
    {
        public string Id;
        public int City;
        public Walker W = new Walker();
        public Incident Inc;                 // what it is sent to (null: patrolling)
        public double DownUntil;             // out of action until then
        public bool Placed;                  // has a place on the streets of the city on the screen
        public List<int[]> Path;
        public int PathI;
        public float PathLen, Speed;
        public bool OnSite;
        public double ArriveAt;              // when it gets there, while its city is not on the screen
        public double Replan;
        public int Reloc;
        public bool Free { get { return Inc == null && Ops.Now >= DownUntil; } }
        public string Status
        {
            get
            {
                if (Ops.Now < DownUntil) return "DOWN";
                if (Inc == null) return W.Car ? "PATROL  CAR" : "PATROL  FOOT";
                if (Inc.State == 5) return "STANDING DOWN";
                return OnSite || (!Inc.Live && Ops.Now >= ArriveAt) ? "ON SCENE  " + Inc.Tag : "EN ROUTE  " + Inc.Tag;
            }
        }
    }

    // an aircraft sent after somebody who is not caught: a police helicopter
    class AirUnit
    {
        public string Id;
        public int Kind;                     // 0 helicopter
        public double T0;                    // when it was launched
        public float Seed;                   // 0 to 1, so they do not all fly the same way
    }

    class Incident
    {
        public int Id, City, Sev, State, Needed, Tries, Cls;
        public string Tag, Kind, Name, Num, Line = "", Result = "";
        public bool Fp, Flees, Armed, Fleeing, Live, TeamArrived;
        public double Born, T0, Dur, LastSeen;
        public float X, Y;                    // where it is in its city (map pixels)
        public Walker Subj;
        public PointF[] Towers;
        public readonly List<FieldAsset> Team = new List<FieldAsset>();
        public string[] HackText = new string[0];
        public float[] HackAt = new float[0];
        public float Bias;                    // how much more the camera likes this one, settled once so it does not flicker
        public float Compare;                 // 0 to 1, how far the comparison with the target has got
        // the longer somebody is not caught, the more is sent: 0 none .. 5 a tactical unit boxes the vehicle in
        public int Heat, EndHeat;             // how much is out now, and the least it takes before they are caught
        public double ChaseT0, HeatT0;
        public string Source = "";
        // the roadblock ahead of a vehicle on the run (set by the scene when the level gets there)
        public bool RbSet, RbHit; public int RbE; public float RbT, RbX, RbY, RbDx, RbDy, RbW;
        public readonly List<AirUnit> Air = new List<AirUnit>();
        public double Elapsed { get { return Ops.Now - T0; } }
        public float P { get { return (float)Math.Max(0.0, Math.Min(1.0, (Ops.Now - T0) / Math.Max(0.5, Dur))); } }
        public bool Open { get { return State < 5; } }
    }

    static class Ops
    {
        public static double Now;
        public static readonly List<Incident> Active = new List<Incident>();
        public static List<FieldAsset>[] Pool;
        public static int WatchA = -1, WatchB = -1;       // the places the camera is in or on its way to (set by the scene): a field site slot is not given a new place while it is watched
        public static readonly List<string> Log = new List<string>();
        public static int Opened, Dismissed, Neutralised, Detained, Escaped, Lost;
        public static readonly float[] HistActive = new float[120], HistDeployed = new float[120], HistAlerts = new float[120];
        public static Incident Focus;                     // what display 1 is looking at
        public const int AssetsPerCity = 6;
        public static readonly string[] HeatName = { "", "PURSUIT", "MORE UNITS", "AIR SUPPORT", "ROADBLOCK AND STOP STICKS", "TACTICAL UNIT" };
        // test only: HL_FAST shortens the stages, HL_HEATSEC the time per threat level, HL_CHASE makes every subject run, HL_ENDHEAT sets how far it goes
        static double EnvD(string n, double d) { string v = Environment.GetEnvironmentVariable(n); double r; return v != null && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out r) ? r : d; }
        static readonly double Ts = EnvD("HL_FAST", 1.0), HeatSec = EnvD("HL_HEATSEC", 14.0);
        static readonly int MaxOpen = (int)EnvD("HL_MAXOPEN", 0);
        static readonly bool ForceChase = Environment.GetEnvironmentVariable("HL_CHASE") != null;
        static int airNo = 10 + new Random().Next(60);
        public static readonly string[] StateName = { "DETECTED", "IDENTIFYING", "TRACKING", "RESPONDING", "INTERCEPT", "CLOSED" };
        static readonly Random rnd = new Random(Guid.NewGuid().GetHashCode());
        static int nextId = 380 + new Random().Next(200);
        static double nextSpawn = 0.5, nextTarget, nextSample;
        static int target = 3, surgeCity = -1, surgeLeft;
        static double nextSurge;

        static readonly string[][] KindsBySev = {
            new string[0],
            new string[] { "SUSPICIOUS PERSON", "STALKING", "DRUG DEALING", "FRAUD" },
            new string[] { "ROBBERY", "ASSAULT", "KIDNAPPING", "EXTORTION" },
            new string[] { "ARMED ROBBERY", "ARSON", "HIT AND RUN", "WEAPONS DEAL" },
            new string[] { "BOMB THREAT", "HOSTAGE SITUATION", "SHOOTING THREAT", "ARMED ATTACK PLANNED" } };
        // where the first signal came from, as it is in a real operations centre (shown in the file of the subject)
        public static readonly string[] Sources = { "CCTV  CAM ", "PLATE READER  ", "CALL TO EMERGENCY LINE  ", "GUNSHOT SENSOR  ", "CELL SITE ALERT  ", "TIP LINE  ", "TRANSIT CAM  ", "FUSION ALERT  " };

        public static void Init()
        {
            int n = Cities.All.Count;
            Pool = new List<FieldAsset>[n];
            for (int c = 0; c < n; c++)
            {
                Pool[c] = new List<FieldAsset>();
                if (Cities.All[c].Site) continue;
                for (int i = 0; i < AssetsPerCity; i++)
                {
                    FieldAsset a = new FieldAsset(); a.City = c; a.Id = Cities.All[c].Code + "-" + (i + 1).ToString("00", CultureInfo.InvariantCulture);
                    a.W.Car = rnd.Next(3) == 0; a.W.V = a.W.Car ? 8f : 1.3f;
                    Pool[c].Add(a);
                }
            }
            nextTarget = 0;
        }

        // the assets of a field site, new for every place
        static void MakeAssets(int c)
        {
            List<FieldAsset> l = new List<FieldAsset>();
            for (int i = 0; i < AssetsPerCity; i++)
            {
                FieldAsset a = new FieldAsset(); a.City = c; a.Id = Cities.All[c].Code + "-" + (i + 1).ToString("00", CultureInfo.InvariantCulture);
                a.W.Car = rnd.Next(3) != 0; a.W.V = a.W.Car ? 8f : 1.3f;
                l.Add(a);
            }
            Pool[c] = l;
        }

        // a free field site slot, given a new place anywhere on land: its own streets are made up for it
        static int NewSite()
        {
            int best = -1; double bt = double.MaxValue;
            for (int c = Cities.RealCount; c < Cities.All.Count; c++)
            {
                if (c == WatchA || c == WatchB) continue;
                bool busy = false; foreach (Incident i in Active) if (i.City == c) { busy = true; break; }
                if (busy) continue;
                double t = Cities.All[c].Used ? Cities.All[c].LastUsed : -1.0;
                if (t < bt) { bt = t; best = c; }
            }
            if (best < 0) return -1;
            CityInfo ci = Cities.All[best];
            double lon, lat; string name;
            WorldMap.RandomPlace(rnd, out lon, out lat, out name);
            ci.Lon = lon; ci.Lat = lat; ci.Name = name; ci.Seed = rnd.Next(); ci.Kind = rnd.Next(3);
            string fk = Environment.GetEnvironmentVariable("HL_SITEKIND");   // test only: always this kind of place
            if (fk != null) ci.Kind = int.Parse(fk, CultureInfo.InvariantCulture); ci.Gen++; ci.Used = true; ci.LastUsed = Now;
            ci.Coord = Math.Abs(lat).ToString("0.0", CultureInfo.InvariantCulture) + (lat < 0 ? "S " : "N ") + Math.Abs(lon).ToString("0.0", CultureInfo.InvariantCulture) + (lon < 0 ? "W" : "E");
            string code = name.StartsWith("NR ") ? name.Substring(3).Replace(" ", "") : "RMT";
            ci.Code = (code + "XX").Substring(0, 2) + (char)('0' + (best - Cities.RealCount));
            MakeAssets(best);
            return best;
        }

        // where the next incident is: in one of the real cities, or out at some spot in the world
        static int PickPlace()
        {
            if (Cities.UseSites && (Cities.OnlySites || rnd.NextDouble() < 0.65))
            {
                int s = NewSite();
                if (s >= 0) return s;
            }
            return rnd.Next(Cities.RealCount);
        }

        // how many assets the Machine has in the places it has
        public static int AssetTotal { get { int n = 0; for (int c = 0; c < Pool.Length; c++) if (Cities.Visible(c)) n += Pool[c].Count; return n; } }

        public static int Deployed { get { int d = 0; foreach (List<FieldAsset> l in Pool) foreach (FieldAsset a in l) if (a.Inc != null) d++; return d; } }
        public static int OpenCount { get { int d = 0; foreach (Incident i in Active) if (i.Open) d++; return d; } }

        public static void Say(string text)
        {
            Log.Add(DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture) + "  " + text);
            if (Log.Count > 60) Log.RemoveAt(0);
        }

        public static string CityOf(Incident i) { return Cities.All[i.City].Code; }

        static float Rnd(double a, double b) { return (float)(a + rnd.NextDouble() * (b - a)); }

        // a new incident somewhere in the world
        static Incident Spawn(int city, int sev, string kind, float x, float y)
        {
            Incident i = new Incident();
            i.Id = nextId++; i.Tag = "INC-" + i.Id.ToString("0000", CultureInfo.InvariantCulture); i.City = city; i.Sev = sev;
            string[] k = KindsBySev[sev];
            i.Kind = kind ?? k[rnd.Next(k.Length)];
            int rg = Intel.RegionOf(Cities.All[city].Lon, Cities.All[city].Lat);
            i.Name = Intel.NewName(rg); i.Num = Intel.NewNumber(rg); i.Cls = sev >= 3 ? 2 : 1;
            i.Fp = rnd.NextDouble() < 0.22; i.Flees = sev >= 2 && rnd.NextDouble() < 0.55; i.Armed = sev >= 3 && rnd.NextDouble() < 0.55;
            // one asset is usually enough; the more serious, the more often it takes more (and any one of them can still ask for backup on site)
            if (ForceChase) { i.Flees = true; if (sev < 3) { sev = 3; i.Sev = 3; } i.Fp = false; i.Armed = false; }
            double nr = rnd.NextDouble();
            i.Needed = sev <= 2 ? 1 : sev == 3 ? (nr < 0.75 ? 1 : 2) : (nr < 0.5 ? 1 : nr < 0.88 ? 2 : 3);
            i.Bias = (float)(rnd.NextDouble() * 3.5); i.State = 0; i.T0 = Now; i.Dur = Rnd(4, 8) * Ts; i.Born = Now; i.LastSeen = Now - rnd.Next(30);
            i.X = x; i.Y = y;
            i.Compare = i.Fp ? Rnd(0.2, 0.55) : Rnd(0.93, 0.995);
            i.Line = "UNIDENTIFIED SIGNAL";
            i.Source = Sources[rnd.Next(Sources.Length)]; if (i.Source.EndsWith("CAM ")) i.Source += rnd.Next(100, 9999).ToString(CultureInfo.InvariantCulture); else if (i.Source.EndsWith("  ")) i.Source = i.Source.TrimEnd() + (i.Source.StartsWith("GUN") ? " " + rnd.Next(10, 99) : "");
            MakeHack(i);
            Active.Add(i); Opened++;
            Say("[" + Cities.All[city].Code + "] " + i.Tag + " DETECTED  " + i.Kind + "  PRIORITY " + sev + "  SOURCE " + i.Source);
            return i;
        }

        static void MakeHack(Incident s)
        {
            string imei = ""; for (int i = 0; i < 15; i++) imei += rnd.Next(10);
            CultureInfo ci = CultureInfo.InvariantCulture;
            int cam = rnd.Next(100, 900);
            s.HackText = new string[] {
                "[*] SUBJECT " + s.Num, "[*] CELL SITE RECORDS  TOWER " + rnd.Next(1000, 9999), "[+] DEVICE FOUND  IMEI " + imei,
                "[*] CCTV  CAM " + cam + " TO " + (cam + 6), "[+] FACE MATCH  CAM " + (cam + 2) + "  " + rnd.Next(91, 99) + "%", "[*] PLATE READER  LAST 24 H",
                "[-] NO RECORD, TRYING ANOTHER SOURCE", "[*] TRANSIT CARD TAPS", "[+] LAST TAP  " + rnd.Next(2, 40) + " MIN AGO",
                "[*] BANK CARD TRANSACTIONS", "[+] LAST CARD USE  " + rnd.Next(3, 55) + " MIN AGO", "[*] REGISTERED VEHICLES",
                "[+] ASSOCIATES  " + rnd.Next(4, 23), "[+] LOCATION HISTORY  90 DAYS", "[+] PATTERN OF LIFE BUILT", "[+] SUBJECT LOCATED" };
            s.HackAt = new float[] { 0f, 0.04f, 0.10f, 0.16f, 0.22f, 0.28f, 0.36f, 0.44f, 0.52f, 0.60f, 0.66f, 0.72f, 0.78f, 0.84f, 0.90f, 0.96f };
        }

        static void Enter(Incident i, int state, double dur)
        {
            i.State = state; i.T0 = Now; i.Dur = dur * Ts;
            dur = i.Dur;
            string c = "[" + CityOf(i) + "] " + i.Tag + "  ";
            if (state == 1) { i.Line = "LOCATING THE DEVICE ON CELL TOWERS"; Say(c + "IDENTIFYING"); }
            else if (state == 2) { i.Line = "IDENTITY CONFIRMED  " + i.Name; Say(c + "MATCH " + (int)(i.Compare * 1000f) / 10f + "%  " + i.Name + "  TRACKING"); }
            else if (state == 3) { i.TeamArrived = false; i.Line = "SENDING ASSETS"; Say(c + "DISPATCH  " + i.Needed + " UNIT" + (i.Needed > 1 ? "S" : "") + " REQUIRED"); }
            else if (state == 4)
            {
                i.Line = "UNITS ON SCENE"; Say(c + "UNITS ON SCENE");
                if (i.Fleeing && i.Heat >= 5) { i.Line = "TACTICAL UNIT BOXING THE VEHICLE IN"; }
                else if (i.Fleeing && i.Heat == 4) { i.Line = "VEHICLE STOPPED AT THE ROADBLOCK"; }
                else if (i.Fleeing && i.Heat == 3) { i.Line = "HELICOPTER AND UNITS BOXING IT IN"; }
            }
        }

        // an asset is the nearest free one in the city; if there is none and this is more serious than something else, one is taken from that
        static void TryAssign(Incident inc)
        {
            List<FieldAsset> pool = Pool[inc.City];
            while (inc.Team.Count < inc.Needed)
            {
                FieldAsset best = null; double bd = double.MaxValue;
                foreach (FieldAsset a in pool)
                {
                    if (!a.Free) continue;
                    double d = rnd.NextDouble() * 1000.0;
                    if (inc.Live && a.Placed && inc.Subj != null) { double dx = a.W.X - inc.Subj.X, dy = a.W.Y - inc.Subj.Y; d = dx * dx + dy * dy; }
                    if (d < bd) { bd = d; best = a; }
                }
                if (best == null)
                {
                    Incident victim = null;
                    foreach (Incident o in Active)
                        if (o != inc && o.City == inc.City && o.Open && o.State >= 3 && o.State <= 4 && o.Sev < inc.Sev && o.Team.Count > 1 && (victim == null || o.Sev < victim.Sev)) victim = o;
                    if (victim == null) { if (inc.Team.Count == 0) inc.Line = "NO UNIT FREE, WAITING"; return; }
                    best = victim.Team[victim.Team.Count - 1];
                    victim.Team.Remove(best); best.Inc = null;
                    victim.Line = best.Id + " PULLED FOR " + inc.Tag;
                    Say("[" + CityOf(inc) + "] " + best.Id + " TAKEN FROM " + victim.Tag + " FOR " + inc.Tag + "  (PRIORITY " + inc.Sev + " OVER " + victim.Sev + ")");
                }
                best.Inc = inc; best.OnSite = false; best.Path = null; best.Reloc = 0; best.ArriveAt = Now + Rnd(12, 28); best.Replan = 0;
                inc.Team.Add(best);
                inc.Line = best.Id + " SENT";
                Say("[" + CityOf(inc) + "] " + best.Id + " DISPATCHED TO " + inc.Tag);
            }
        }

        static void Free(Incident i)
        {
            foreach (FieldAsset a in i.Team) { a.Inc = null; a.Path = null; a.OnSite = false; }
            i.Team.Clear();
        }

        static void Close(Incident i, string result, int kind)
        {
            i.State = 5; i.T0 = Now; i.Dur = 11; i.Result = result; i.Line = result;
            Free(i);
            if (kind == 1) Neutralised++; else if (kind == 2) Detained++; else if (kind == 3) Dismissed++; else if (kind == 4) Lost++;
            Say("[" + CityOf(i) + "] " + i.Tag + "  " + result);
        }

        static void AddAir(Incident i, int kind, string prefix)
        {
            AirUnit u = new AirUnit(); u.Kind = kind; u.T0 = Now; u.Seed = (float)rnd.NextDouble();
            u.Id = prefix + "-" + (airNo++ % 90 + 10).ToString(CultureInfo.InvariantCulture);
            i.Air.Add(u);
        }

        public static string AirSummary(Incident i)
        {
            int h = 0;
            foreach (AirUnit u in i.Air) h++;
            string t = "";
            if (h > 0) t += h + " HELICOPTER" + (h > 1 ? "S" : "");
            if (i.Heat >= 4) t += (t.Length > 0 ? "  " : "") + "ROADBLOCK";
            if (i.Heat >= 5) t += (t.Length > 0 ? "  " : "") + "TACTICAL UNIT";
            return t.Trim();
        }

        // one more level: the longer somebody is not caught, the more is sent after them
        static void Escalate(Incident i, int h)
        {
            i.Heat = h; i.HeatT0 = Now;
            string c = "[" + CityOf(i) + "] " + i.Tag + "  PURSUIT LEVEL " + h + "  ";
            switch (h)
            {
                case 1: i.Needed = Math.Min(4, i.Needed + 1); i.Line = "PURSUIT, A SECOND UNIT CALLED"; Say(c + "PURSUIT  ANOTHER UNIT CALLED"); break;
                case 2: i.Needed = Math.Min(4, i.Needed + 1); i.Line = "MORE UNITS ON THE ROADS"; Say(c + "ALL UNITS IN THE AREA ARE COMING"); break;
                case 3: AddAir(i, 0, "AIR"); i.Line = i.Air[i.Air.Count - 1].Id + " HELICOPTER LAUNCHED"; Say(c + "AIR SUPPORT  " + i.Air[i.Air.Count - 1].Id + " HELICOPTER LAUNCHED"); break;
                case 4: i.Needed = Math.Min(4, i.Needed + 1); i.Line = "ROADBLOCK AND STOP STICKS AHEAD"; Say(c + "ROADBLOCK AND STOP STICKS BEING SET UP AHEAD OF THE VEHICLE"); break;
                case 5: i.Line = "TACTICAL UNIT TO BOX THE VEHICLE IN"; Say(c + "TACTICAL UNIT ON THE WAY  VEHICLE TO BE BOXED IN"); break;
            }
        }

        // what happens when the assets get there: not always what was wanted
        static void Intercept(Incident i)
        {
            if (i.Armed && i.Team.Count > 0 && rnd.NextDouble() < 0.4)
            {
                FieldAsset down = i.Team[rnd.Next(i.Team.Count)];
                down.DownUntil = Now + Rnd(40, 70); down.Inc = null; down.Path = null; i.Team.Remove(down);
                i.Armed = false; i.Needed = Math.Min(4, i.Needed + 1);
                Say("[" + CityOf(i) + "] " + down.Id + " DOWN  " + i.Tag + " IS ARMED  BACKUP REQUESTED");
                i.Line = down.Id + " DOWN, BACKUP REQUESTED";
                Enter(i, 3, 0); i.Line = down.Id + " DOWN, BACKUP REQUESTED";
                foreach (FieldAsset a in i.Team) { a.ArriveAt = Now; }
                TryAssign(i);
                return;
            }
            if (i.Team.Count == 1 && i.Needed == 1 && i.Sev >= 2 && !i.Fleeing && rnd.NextDouble() < 0.2)
            {
                i.Needed = 2;
                Say("[" + CityOf(i) + "] " + i.Team[0].Id + " ON SCENE  " + i.Tag + " NOT ALONE  BACKUP REQUESTED");
                Enter(i, 3, 0); i.Line = i.Team[0].Id + " NEEDS BACKUP";
                foreach (FieldAsset a in i.Team) a.ArriveAt = Now;
                TryAssign(i);
                return;
            }
            // after a long chase the air has done it: the more was sent, the harder the end
            if (i.Fleeing && i.Heat >= 3)
            {
                if (i.Heat >= 5) Close(i, "VEHICLE BOXED IN BY A TACTICAL UNIT, SUBJECT ARRESTED", 2);
                else if (i.Heat == 4) Close(i, "VEHICLE STOPPED AT THE ROADBLOCK, SUBJECT ARRESTED", 2);
                else Close(i, "VEHICLE BOXED IN, SUBJECT ARRESTED", 2);
                return;
            }
            if (i.Flees && i.Tries < 2 && rnd.NextDouble() < (ForceChase ? 2.0 : i.Tries == 0 ? 0.8 : 0.35))
            {
                i.Tries++; i.Fleeing = true; Escaped++;
                i.ChaseT0 = Now; i.Heat = 0; i.Air.Clear(); i.RbSet = false; i.RbHit = false;
                double er = rnd.NextDouble(); i.EndHeat = er < 0.25 ? 2 : er < 0.55 ? 3 : er < 0.8 ? 4 : 5;
                if (Environment.GetEnvironmentVariable("HL_ENDHEAT") != null) i.EndHeat = int.Parse(Environment.GetEnvironmentVariable("HL_ENDHEAT"), CultureInfo.InvariantCulture);
                Say("[" + CityOf(i) + "] " + i.Tag + "  SUBJECT ESCAPED IN A VEHICLE  PURSUIT");
                Enter(i, 3, 0); i.Line = "SUBJECT ESCAPED, PURSUIT";
                foreach (FieldAsset a in i.Team) { a.ArriveAt = Now + Rnd(10, 22); a.OnSite = false; a.Path = null; }
                return;
            }
            if (i.Fleeing && rnd.NextDouble() < 0.3) { Close(i, "CONTACT LOST, SEARCH CONTINUES", 4); return; }
            double r = rnd.NextDouble();
            if (i.Sev >= 3) Close(i, r < 0.6 ? "SUBJECT ARRESTED" : r < 0.9 ? "SUBJECT SURRENDERED" : "SUBJECT INJURED, TAKEN TO HOSPITAL", 2);
            else Close(i, r < 0.7 ? "SUBJECT ARRESTED" : "SUBJECT WARNED AND RELEASED, WATCHED", 2);
        }

        public static void Update(double now)
        {
            Now = now;
            // new incidents: a few at a time, anywhere, at random intervals; now and then several in one city together
            if (now >= nextTarget) { nextTarget = now + Rnd(40, 90); target = 2 + rnd.Next(5); }
            if (MaxOpen > 0) target = Math.Min(target, MaxOpen);
            if (surgeLeft > 0 && now >= nextSurge)
            {
                surgeLeft--; nextSurge = now + Rnd(2, 5);
                Spawn(surgeCity, 2 + rnd.Next(3), null, Rnd(700, CityMap.MW - 700), Rnd(500, CityMap.MH - 500));
            }
            else if (now >= nextSpawn && OpenCount < target)
            {
                nextSpawn = now + Rnd(5, 17);
                int city = PickPlace();
                Spawn(city, 1 + (int)(Math.Pow(rnd.NextDouble(), 0.8) * 4), null, Rnd(700, CityMap.MW - 700), Rnd(500, CityMap.MH - 500));
                if (rnd.NextDouble() < 0.1) { surgeCity = city; surgeLeft = 1 + rnd.Next(3); nextSurge = now + Rnd(3, 6); Say("[" + Cities.All[city].Code + "] COORDINATED ACTIVITY IN THE AREA"); }
            }
            // the more serious ones are served first
            Active.Sort(delegate (Incident a, Incident b) { int c = b.Sev.CompareTo(a.Sev); return c != 0 ? c : a.Id.CompareTo(b.Id); });
            for (int n = 0; n < Active.Count; n++)
            {
                Incident i = Active[n];
                switch (i.State)
                {
                    case 0: if (now - i.T0 >= i.Dur) Enter(i, 1, Rnd(8, 14)); break;
                    case 1:
                        if (now - i.T0 >= i.Dur)
                        {
                            if (i.Fp) Close(i, "NO MATCH, DISMISSED", 3);
                            else Enter(i, 2, Rnd(12, 22));
                        }
                        break;
                    case 2:
                        if (now - i.T0 >= i.Dur)
                        {
                            if (OpenCount < 8 && rnd.NextDouble() < 0.2 && i.Sev >= 2)
                            {
                                Incident acc = Spawn(i.City, Math.Max(1, i.Sev - 1), "ACCOMPLICE OF " + i.Tag, Math.Max(500f, Math.Min(CityMap.MW - 500f, i.X + Rnd(-300, 300))), Math.Max(400f, Math.Min(CityMap.MH - 400f, i.Y + Rnd(-250, 250))));
                                acc.Fp = false; acc.Compare = Rnd(0.93, 0.99);
                            }
                            Enter(i, 3, 0);
                        }
                        break;
                    case 3:
                        if (i.Fleeing) { int h = Math.Min(5, 1 + (int)((now - i.ChaseT0) / HeatSec)); while (i.Heat < h) Escalate(i, i.Heat + 1); }
                        if (i.Team.Count < i.Needed) TryAssign(i);
                        if (i.Team.Count == 0) break;
                        {
                            bool arrived;
                            if (i.Live) arrived = i.TeamArrived;
                            else { arrived = true; foreach (FieldAsset a in i.Team) if (now < a.ArriveAt) arrived = false; }
                            if (i.Fleeing)
                            {
                                // not caught until enough has been sent (and, at a roadblock, until the vehicle has reached it)
                                bool ready = i.Heat >= i.EndHeat && (i.EndHeat < 4 || i.RbHit || !i.Live) && (i.EndHeat < 5 || now - i.HeatT0 >= 8.0);
                                if (!ready) arrived = false;
                                else if (!arrived && now - i.HeatT0 > (i.Heat >= 4 ? 14.0 : 25.0)) arrived = true;
                            }
                            else if (!arrived && now - i.T0 > 200.0) arrived = true;
                            if (arrived) Enter(i, 4, Rnd(5, 9));
                            else if (i.Line.EndsWith("SENT") || i.Line.StartsWith("NO UNIT")) i.Line = "UNITS EN ROUTE";
                        }
                        break;
                    case 4: if (now - i.T0 >= i.Dur) Intercept(i); break;
                    case 5:
                        if (now - i.T0 >= i.Dur) { Free(i); Active.RemoveAt(n); n--; }
                        break;
                }
            }
            if (Focus != null && !Active.Contains(Focus)) Focus = null;
            if (now >= nextSample)
            {
                nextSample = now + 1.0;
                Push(HistActive, OpenCount); Push(HistDeployed, Deployed); Push(HistAlerts, Intel.PerSecond[Intel.PerSecond.Length - 1] / 100f + OpenCount * 3f);
            }
        }

        static void Push(float[] a, float v) { for (int i = 0; i + 1 < a.Length; i++) a[i] = a[i + 1]; a[a.Length - 1] = v; }
    }
}
