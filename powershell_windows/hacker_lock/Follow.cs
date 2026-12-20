// One person, followed through a stretch of their day while the Machine takes over everything they touch:
// their phone, their car, the traffic signals on their route, the building they go into. They walk to their
// car and drive across town along the real streets. Assets (cars) are sent after them: one chases, others get
// ahead and block the road, and the Machine holds the subject at a red light or switches their engine off
// until the assets are there. The person is made up; the streets, the houses and the buildings are real.
using System;
using System.Collections.Generic;
using System.Globalization;

namespace HackerLock
{
    // a system the Machine is breaking into, then holds
    class Hack
    {
        public string Name, Detail = "";
        public DateTime Start;
        public float Secs;
        public int State;          // 1 breaking in, 2 owned
        public DateTime RetryUntil = DateTime.MinValue;   // the first attempt was refused: it is trying another way until then
        public float Pct(DateTime now) { return Math.Min(1f, (float)((now - Start).TotalSeconds / Secs)); }
    }

    // made up names, jobs and incomes for the people on the map (the same person always gets the same ones)
    static class Names
    {
        static readonly string[] First = { "MARCUS", "ELENA", "JAMES", "AIKO", "LUCAS", "NADIA", "OMAR", "SOFIA", "DANIEL", "MEI", "VICTOR", "AMARA", "ANDRE", "CLARA", "HASSAN", "IRINA", "TOMAS", "LEILA", "KENJI", "ROSA", "PAUL", "ANYA", "DIEGO", "HANNA", "SAMUEL", "YUKI", "FELIX", "NINA", "RAUL", "ELIF" };
        static readonly string[] Last = { "WEBER", "ROSSI", "KIM", "OKAFOR", "SILVA", "MULLER", "TANAKA", "PETROV", "DUBOIS", "SANTOS", "KHAN", "JENSEN", "MORENO", "LEVY", "HAYES", "NOVAK", "ABE", "FISCHER", "ORTIZ", "BRANDT", "NGUYEN", "KOVAC", "ADAMS", "BAKER", "ROY", "MARTIN", "LEON", "WOLF", "CHEN", "ALVES" };
        public static readonly string[] Jobs = { "ELECTRICIAN", "NURSE", "TEACHER", "ACCOUNTANT", "BAKER", "SOFTWARE DEVELOPER", "TAXI DRIVER", "PHARMACIST", "LAWYER", "CHEF", "CONSULTANT", "ENGINEER", "STUDENT", "WAREHOUSE MANAGER", "JOURNALIST", "PLUMBER", "CASHIER", "ARCHITECT", "COURIER", "DENTIST" };

        static int H(int id, int salt) { unchecked { int h = id * 73856093 ^ salt * 19349663; h ^= h >> 13; h *= 1274126177; h ^= h >> 16; return h & 0x7fffffff; } }
        public static string Of(int id) { return First[H(id, 1) % First.Length] + " " + Last[H(id, 2) % Last.Length]; }
        public static string JobOf(int id) { return Jobs[H(id, 3) % Jobs.Length]; }
        public static int IncomeOf(int id) { return 2800 + (H(id, 4) % 120) * 90; }
        public static int AgeOf(int id) { return 18 + H(id, 5) % 55; }
    }

    // a point moving along a route made of straight pieces (used by the assets)
    class Runner
    {
        public float X, Y, Dx = 1f, Dy, Cur;
        float[] px, py, plen;
        int pi, pn;
        float pt;
        public bool Set;

        public void Start(List<float[]> pts)
        {
            pn = pts.Count; px = new float[pn]; py = new float[pn]; plen = new float[pn];
            for (int i = 0; i < pn; i++) { px[i] = pts[i][0]; py[i] = pts[i][1]; }
            for (int i = 0; i + 1 < pn; i++) plen[i] = (float)Math.Sqrt((px[i + 1] - px[i]) * (px[i + 1] - px[i]) + (py[i + 1] - py[i]) * (py[i + 1] - py[i]));
            pi = 0; pt = 0f; Set = pn >= 2;
            X = px[0]; Y = py[0];
            if (Set && plen[0] > 0.01f) { Dx = (px[1] - px[0]) / plen[0]; Dy = (py[1] - py[0]) / plen[0]; }
        }

        public float Remaining()
        {
            if (!Set) return 0f;
            float d = plen[pi] - pt;
            for (int k = pi + 1; k + 1 < pn; k++) d += plen[k];
            return d;
        }

        public List<float[]> Ahead()
        {
            List<float[]> o = new List<float[]>();
            if (!Set) return o;
            o.Add(new float[] { X, Y });
            for (int i = pi + 1; i < pn; i++) o.Add(new float[] { px[i], py[i] });
            return o;
        }

        // moves up to the target speed; returns false when it has reached the end
        public bool Advance(float dt, float target)
        {
            if (!Set) return false;
            if (Cur < target) Cur = Math.Min(target, Cur + 5f * dt); else Cur = Math.Max(target, Cur - 9f * dt);
            float d = Cur * dt;
            bool more = true;
            for (int guard = 0; d > 0f && guard < 12; guard++)
            {
                float rem = plen[pi] - pt;
                if (d < rem) { pt += d; break; }
                d -= rem; pi++; pt = 0f;
                if (pi >= pn - 1) { pi = pn - 2; pt = plen[pi]; more = false; Cur = 0f; break; }
            }
            float f = plen[pi] > 0.01f ? pt / plen[pi] : 0f;
            X = px[pi] + (px[pi + 1] - px[pi]) * f; Y = py[pi] + (py[pi + 1] - py[pi]) * f;
            if (plen[pi] > 0.01f) { Dx = (px[pi + 1] - px[pi]) / plen[pi]; Dy = (py[pi + 1] - py[pi]) / plen[pi]; }
            return more;
        }
    }

    // an asset: a car sent after the subject. A chaser follows them; interceptors go ahead and block the road.
    class Asset
    {
        public int Id, Role;           // role 0 chaser, 1 interceptor
        public bool OnScene;
        public readonly Runner R = new Runner();
        public readonly Mover M = new Mover();
        public DateTime NextPlan;
        public float StopBefore;       // how far short of the end of its route it stops
        public float Stuck;
        public float Speed = 19f;
        public string Label { get { return "ASSET " + Id; } }
    }

    class Follow
    {
        static readonly float[] CarSpeed = { 24f, 16f, 13f, 11f, 8f, 5f, 3f };
        static readonly string[] Places = { "SUPERMARKET", "OFFICE", "BAKERY", "PHARMACY", "GYM", "RESTAURANT", "SCHOOL", "BANK BRANCH", "GARAGE", "HOSPITAL", "TRAIN STATION", "CAFE", "HARDWARE STORE" };

        public int Id, Age;
        public string Name, Number, Job, Plate, Imei, HomeStreet = "", DestName = "", DestStreet = "", Status = "";
        public int Income;
        public int Stage;                 // 0 inside home, 1 walking to the car, 2 getting in, 3 driving, 4 parking, 5 walking to the building, 6 inside, 7 intercepted
        public DateTime Started, StageStart, DoneAt;
        public bool Done, Hidden, InCar, Intercepted;
        public float X, Y, Dx = 1f, Dy, Speed;
        public float HomeX, HomeY, CarX, CarY, DestX, DestY, MidX, MidY, ParkX, ParkY, ParkDx = 1f, ParkDy;
        public float HoldX, HoldY;        // where the road is going to be blocked
        public readonly List<float[]> Trail = new List<float[]>();
        public readonly List<string> Log = new List<string>();
        public readonly List<string> Term = new List<string>();
        public readonly List<Hack> Hacks = new List<Hack>();
        public readonly List<Asset> Assets = new List<Asset>();
        public string Banner = "";
        public DateTime BannerAt = DateTime.MinValue;
        public string Label { get { return "SUBJECT " + Id; } }
        public int Seen;                  // cameras that have matched them so far
        public bool SignalsOwned;         // the traffic signals ahead are green for them
        public bool Dispatched;           // assets have been sent
        public int Scenario;              // 0 chase, 1 tail (no chase, they just go in), 2 diverted and chased
        bool startInCar;
        int nInter = 2, nChase = 1;
        double homeSecs = 3.5, dispatchAfter = 7.0;

        readonly Watch w;
        readonly Random rnd;
        readonly Mover carM = new Mover();
        float[] px, py, plen;
        int[] pnode;
        bool[] junction;
        byte[] cls;
        int pi, pn, signals;
        float pt, cur, wait, fac = 1f, stuck;
        bool car, moving;
        int holdIdx = -1;
        bool holdIsSignal, holdArmed;
        Hack holdHack;
        bool diverted;
        DateTime nextEvent, nextTrail, nextCam, nextTerm, nextHack;
        List<float[]> drivePts, walk1, walk2;

        Follow(Watch watch, Random r) { w = watch; rnd = r; carM.Kind = 1; carM.Id = 0; }   // the lowest car number: other cars give way to it at crossings

        // ------------------------------------------------------------------ choosing a person and a day

        public static Follow Create(Watch w, Random rnd)
        {
            RoadGraph G = w.G;
            City city = w.City;
            for (int attempt = 0; attempt < 900; attempt++)
            {
                Poly home = city.Buildings[w.HouseB[rnd.Next(w.HouseB.Length)]];
                if (home.Kind != 0) continue;
                if (w.Density(home.Cx, home.Cy) < 12 && attempt < 500) continue;
                int wn = G.Nearest(home.Cx, home.Cy, 2);
                if (wn < 0) continue;
                // the car is parked on the street just outside
                float maxPark = attempt < 400 ? 26f : 45f;
                List<int> parks = new List<int>();
                foreach (int n in G.CarNodes)
                {
                    if ((G.NodeModes[n] & 3) != 3 || G.Adj[n].Count < 2) continue;
                    float d = Dist(G.NX[n], G.NY[n], home.Cx, home.Cy);
                    if (d > 6f && d < maxPark) parks.Add(n);
                }
                if (parks.Count == 0) continue;
                int carNode = parks[rnd.Next(parks.Count)];
                List<int> wp = G.Path(wn, carNode, 2);
                if (wp == null || G.PathLength(wp) > 90f) continue;
                // the destination: a business a few hundred metres on, right by a street
                Poly dest = null; int destNode = -1;
                for (int k = 0; k < 120 && dest == null; k++)
                {
                    Poly b = city.Buildings[rnd.Next(city.Buildings.Count)];
                    if (b.Kind != 1 && b.Kind != 2 && attempt < 500) continue;
                    float d = Dist(b.Cx, b.Cy, G.NX[carNode], G.NY[carNode]);
                    if (d < 380f || d > 850f) continue;
                    int dn = G.Nearest(b.Cx, b.Cy, 1);
                    if (dn < 0 || (G.NodeModes[dn] & 2) == 0) continue;
                    if (Dist(b.Cx, b.Cy, G.NX[dn], G.NY[dn]) > 60f) continue;
                    dest = b; destNode = dn;
                }
                if (dest == null) continue;
                List<int> dp = G.Path(carNode, destNode, 1);
                if (dp == null) continue;
                float dl = G.PathLength(dp);
                if (dl < 420f || dl > 1500f) continue;
                int dwn = G.Nearest(dest.Cx, dest.Cy, 2);
                List<int> wp2 = dwn < 0 ? null : G.Path(destNode, dwn, 2);
                if (wp2 == null) continue;

                Follow f = new Follow(w, rnd);
                f.Id = rnd.Next(1000, 9999);
                f.Name = Names.Of(f.Id);
                f.Number = rnd.Next(100, 999) + "-" + rnd.Next(10, 99) + "-" + rnd.Next(1000, 9999);
                f.Imei = rnd.Next(10, 99) + "-" + rnd.Next(100000, 999999) + "-" + rnd.Next(100000, 999999) + "-" + rnd.Next(0, 9);
                f.Age = Names.AgeOf(f.Id);
                f.Job = Names.JobOf(f.Id);
                f.Income = Names.IncomeOf(f.Id);
                f.Plate = (char)('A' + rnd.Next(26)) + "" + (char)('A' + rnd.Next(26)) + " " + rnd.Next(100, 999) + " " + rnd.Next(100, 999);
                f.HomeStreet = G.StreetAt(wn);
                f.DestStreet = G.StreetAt(destNode);
                f.DestName = dest.Name.Length > 0 ? dest.Name.ToUpperInvariant() : Places[rnd.Next(Places.Length)];
                f.HomeX = home.Cx; f.HomeY = home.Cy;
                f.CarX = G.NX[carNode]; f.CarY = G.NY[carNode];
                f.ParkX = f.CarX; f.ParkY = f.CarY;
                f.DestX = dest.Cx; f.DestY = dest.Cy;
                f.MidX = (f.HomeX + f.DestX) / 2f; f.MidY = (f.HomeY + f.DestY) / 2f;
                f.fac = 0.95f + (float)rnd.NextDouble() * 0.25f;

                f.walk1 = new List<float[]>();
                f.walk1.Add(new float[] { home.Cx, home.Cy });
                foreach (int n in wp) f.walk1.Add(new float[] { G.NX[n], G.NY[n] });
                f.walk1.Add(new float[] { f.CarX, f.CarY });
                f.drivePts = new List<float[]>();
                int sig = 0;
                foreach (int n in dp)
                {
                    bool j = G.Adj[n].Count >= 3;
                    if (w.SignalNode[n]) sig++;
                    f.drivePts.Add(new float[] { G.NX[n], G.NY[n], j ? 1f : 0f, n });
                }
                f.signals = sig;
                f.walk2 = new List<float[]>();
                foreach (int n in wp2) f.walk2.Add(new float[] { G.NX[n], G.NY[n] });
                f.walk2.Add(new float[] { dest.Cx, dest.Cy });

                // every follow is different: how it goes, how many assets, how long each part takes
                double sc = rnd.NextDouble();
                f.Scenario = sc < 0.5 ? 0 : sc < 0.78 ? 1 : 2;
                f.startInCar = rnd.Next(100) < 35;
                f.nInter = 1 + rnd.Next(3); f.nChase = rnd.Next(3);
                f.homeSecs = 2.5 + rnd.NextDouble() * 3.5; f.dispatchAfter = 5 + rnd.NextDouble() * 9;
                f.Started = DateTime.UtcNow; f.StageStart = f.Started;
                f.X = home.Cx; f.Y = home.Cy; f.Hidden = true;
                f.nextEvent = f.Started.AddSeconds(6); f.nextCam = f.Started.AddSeconds(2); f.nextTrail = f.Started; f.nextTerm = f.Started;
                f.Say("SUBJECT " + f.Id + " SELECTED: " + f.Name + ". NUMBER " + f.Number);
                f.StartHack("HANDSET", 4.5f, "ROOT  IMEI " + f.Imei, "$ ./breach --imei " + f.Imei + " --vector baseband-lte");
                if (f.startInCar)
                {
                    // picked up already on the road
                    f.Hidden = false; f.InCar = true; f.X = f.CarX; f.Y = f.CarY;
                    f.Begin(f.drivePts, true); f.Stage = 3; f.StageStart = f.Started;
                    f.Say("SUBJECT ACQUIRED ON " + (f.HomeStreet.Length > 0 ? f.HomeStreet : "THE ROAD") + ", DRIVING. PLATE " + f.Plate);
                    f.StartHack("VEHICLE ECU", 5.0f, "CAN BUS, THROTTLE AND BRAKE READ LIVE", "$ ./canbus --plate \"" + f.Plate + "\" --exploit telematics-cve");
                    f.StartHack("TRAFFIC SIGNALS", 3.5f, f.signals + " SIGNALS ON THE ROUTE, GREEN WAVE", "$ ./signals --override --route " + f.signals + " --phase green");
                    f.Status = "DRIVING";
                }
                else
                {
                    f.Say("LOCATED INSIDE HOME" + (f.HomeStreet.Length > 0 ? ", " + f.HomeStreet : ""));
                    f.Status = "INSIDE HOME";
                }
                return f;
            }
            return null;
        }

        static float Dist(float ax, float ay, float bx, float by) { return (float)Math.Sqrt((ax - bx) * (ax - bx) + (ay - by) * (ay - by)); }

        // ------------------------------------------------------------------ the log and the terminal

        public void Say(string text)
        {
            Log.Add(DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture) + "  " + text);
            while (Log.Count > 14) Log.RemoveAt(0);
            w.Feed.Add("[" + Label + "] " + text);
            while (w.Feed.Count > 40) w.Feed.RemoveAt(0);
        }

        void T(string line)
        {
            Term.Add(line);
            while (Term.Count > 40) Term.RemoveAt(0);
        }

        string Pick(params string[] s) { return s[rnd.Next(s.Length)]; }

        string HexLine()
        {
            string s = "0x" + rnd.Next(0x10000000, 0x7fffffff).ToString("x8") + ":";
            for (int i = 0; i < 8; i++) s += " " + rnd.Next(0, 255).ToString("x2");
            return s;
        }

        // break into something: it takes a few seconds, the terminal scrolls, and then it is ours
        Hack StartHack(string name, float secs, string detail, string command)
        {
            Hack h = new Hack();
            h.Name = name; h.Secs = secs * (0.8f + (float)rnd.NextDouble() * 0.6f); h.Detail = detail; h.Start = DateTime.UtcNow; h.State = 1;
            Hacks.Add(h);
            T(command);
            if (rnd.Next(100) < 25)
            {
                // the first attempt does not work: it is refused and the Machine tries another way
                h.Secs *= 1.7f; h.RetryUntil = h.Start.AddSeconds(h.Secs * 0.5);
                T("[-] " + Pick("ACCESS DENIED: exploit failed", "connection reset by peer", "patched firmware, signature mismatch"));
                T("[*] retrying through " + Pick("a relay", "a second vector", "the maintenance port"));
            }
            T("[*] " + Pick("resolving target", "mapping the attack surface", "fingerprinting the firmware", "port scan, 65535 ports"));
            return h;
        }

        void StepHacks(DateTime now)
        {
            foreach (Hack h in Hacks)
            {
                if (h.State != 1) continue;
                if ((now - h.Start).TotalSeconds >= h.Secs)
                {
                    h.State = 2;
                    T("[+] " + h.Name + ": ACCESS GRANTED");
                    T("root@" + h.Name.ToLowerInvariant().Replace(' ', '-') + ":~# id");
                    T("uid=0(root) gid=0(root) groups=0(root)");
                    Banner = "ACCESS GRANTED  //  " + h.Name; BannerAt = now;
                    Say(h.Name + " COMPROMISED. " + h.Detail);
                    if (h.Name == "TRAFFIC SIGNALS") SignalsOwned = true;
                    if (h == holdHack) holdArmed = true;
                }
            }
            if (now >= nextTerm)
            {
                bool cracking = false;
                foreach (Hack h in Hacks) if (h.State == 1) cracking = true;
                nextTerm = now.AddMilliseconds(cracking ? rnd.Next(120, 420) : rnd.Next(500, 2200));
                if (cracking)
                {
                    int k = rnd.Next(7);
                    if (k < 3) T(HexLine());
                    else if (k == 3) T("[*] trying credential " + rnd.Next(100000, 9999999).ToString("N0", CultureInfo.InvariantCulture) + " / 12,000,000");
                    else if (k == 4) T("[*] " + Pick("heap spray complete", "ROP chain built, " + rnd.Next(14, 80) + " gadgets", "bypassing ASLR", "kernel offset resolved", "sandbox escape in progress", "patching the signature check"));
                    else if (k == 5) T("[*] fuzzing packet " + rnd.Next(1000, 99999));
                    else T("[+] " + Pick("shellcode delivered", "session key recovered", "TLS pinning bypassed", "bootloader unlocked"));
                }
                else
                {
                    int k = rnd.Next(8);
                    if (k == 0) T("[+] SMS > \"" + Pick("running late, 10 min", "did you get the keys?", "see you at lunch", "call me when you can", "on my way") + "\"");
                    else if (k == 1) T("[+] CALL +" + rnd.Next(30, 49) + " " + rnd.Next(10, 99) + " " + rnd.Next(100, 999) + " " + rnd.Next(10, 99) + " " + rnd.Next(10, 99) + "  RECORDING");
                    else if (k == 2) T("[+] GPS " + w.City.Lat(Y).ToString("00.0000", CultureInfo.InvariantCulture) + " " + w.City.Lon(X).ToString("000.0000", CultureInfo.InvariantCulture) + " +-" + rnd.Next(1, 4) + " M");
                    else if (k == 3) T("[+] MIC LEVEL " + rnd.Next(20, 90) + " DB, SPEECH DETECTED");
                    else if (k == 4) T(HexLine());
                    else if (k == 5) T("[+] KEYSTROKES CAPTURED, " + rnd.Next(4, 60));
                    else T("root@machine:~# " + Pick("tail -f /taps/" + Id, "./watch --subject " + Id, "sync --live"));
                }
            }
        }

        void Chatter(DateTime now)
        {
            nextEvent = now.AddSeconds(rnd.NextDouble() < 0.3 ? 2 + rnd.NextDouble() * 3 : 6 + rnd.NextDouble() * 12);
            List<string> pool = new List<string>();
            pool.Add("PHONE: SMS INTERCEPTED, " + rnd.Next(1, 4) + " NEW");
            pool.Add("PHONE: CALL RECORDED, " + rnd.Next(0, 6) + ":" + rnd.Next(10, 59));
            pool.Add("PHONE: ENCRYPTED MESSENGER DECRYPTED, " + rnd.Next(1, 9) + " NEW");
            pool.Add("PHONE: BANKING APP SESSION CLONED");
            pool.Add("PHONE: BROWSER HISTORY COPIED, " + rnd.Next(40, 900) + " PAGES");
            pool.Add("PHONE: CONTACTS DOWNLOADED, " + rnd.Next(80, 700));
            pool.Add("CLOUD BACKUP OPENED, " + rnd.Next(2, 90) + " GB");
            if (Stage == 3)
            {
                pool.Add("VEHICLE: " + (int)(Speed * 3.6f) + " KM/H, THROTTLE AND BRAKE READ LIVE");
                pool.Add("VEHICLE: HANDS FREE CALL TAPPED");
                pool.Add("VEHICLE: INFOTAINMENT UNDER CONTROL");
            }
            Say(pool[rnd.Next(pool.Count)]);
        }

        // ------------------------------------------------------------------ moving along a route

        void Begin(List<float[]> pts, bool byCar)
        {
            pn = pts.Count;
            px = new float[pn]; py = new float[pn]; plen = new float[pn]; junction = new bool[pn]; cls = new byte[pn]; pnode = new int[pn];
            for (int i = 0; i < pn; i++)
            {
                px[i] = pts[i][0]; py[i] = pts[i][1];
                junction[i] = byCar && pts[i].Length > 2 && pts[i][2] > 0.5f;
                pnode[i] = pts[i].Length > 3 ? (int)pts[i][3] : -1;
            }
            for (int i = 0; i + 1 < pn; i++) { plen[i] = Dist(px[i], py[i], px[i + 1], py[i + 1]); cls[i] = 4; }
            if (byCar)
            {
                // the class of each street it uses decides how fast it goes
                RoadGraph G = w.G;
                for (int i = 0; i + 1 < pn; i++)
                {
                    int a = pnode[i], b = pnode[i + 1];
                    if (a < 0) continue;
                    foreach (Edge e in G.Adj[a]) if (e.To == b) { cls[i] = e.Cls; break; }
                }
            }
            pi = 0; pt = 0f; cur = 0f; wait = 0f; car = byCar; moving = true;
            X = px[0]; Y = py[0];
            if (pn > 1 && plen[0] > 0.01f) { Dx = (px[1] - px[0]) / plen[0]; Dy = (py[1] - py[0]) / plen[0]; }
        }

        // how far along the route a point of it is
        float DistToIndex(int idx)
        {
            if (idx <= pi) return 0f;
            float d = plen[pi] - pt;
            for (int k = pi + 1; k < idx && k < pn; k++) d += plen[k];
            return d;
        }

        float RouteRemaining() { return moving ? DistToIndex(pn - 1) : 0f; }

        // false when it has got there
        bool StepMove(float dt)
        {
            if (!moving) return false;
            if (wait > 0f) { wait -= dt; cur = 0f; Speed = 0f; return true; }
            float target = car ? CarSpeed[cls[pi]] * fac * 1.1f * (Dispatched ? 1.2f : 1f) : 1.8f * fac;
            if (car)
            {
                // the signals ahead are ours (green), or it slows for a junction
                if (!SignalsOwned && plen[pi] - pt < 28f && junction[pi + 1]) target *= 0.4f;
                // held: the Machine stops the car short of where the road is blocked
                if (holdArmed && holdIdx > pi) { float dh = DistToIndex(holdIdx); if (dh < 50f) target = Math.Min(target, Math.Max(0f, dh - 5f) * 0.9f); }
                float lim = w.SpeedLimit(carM, X, Y, Dx, Dy);
                if (lim < 0.3f && target > 1f) { stuck += dt; if (stuck > 6f) { lim = 1000f; if (stuck > 8f) stuck = 0f; } }
                else stuck = Math.Max(0f, stuck - dt);
                target = Math.Min(target, lim);
            }
            if (cur < target) cur = Math.Min(target, cur + (car ? 2.8f : 3f) * dt); else cur = Math.Max(target, cur - 8f * dt);
            Speed = cur;
            float d = cur * dt;
            for (int guard = 0; d > 0f && guard < 12; guard++)
            {
                float rem = plen[pi] - pt;
                if (d < rem) { pt += d; break; }
                d -= rem; pi++; pt = 0f;
                if (pi >= pn - 1) { pi = pn - 2; pt = plen[pi]; moving = false; Speed = 0f; break; }
            }
            float f = plen[pi] > 0.01f ? pt / plen[pi] : 0f;
            X = px[pi] + (px[pi + 1] - px[pi]) * f; Y = py[pi] + (py[pi + 1] - py[pi]) * f;
            if (plen[pi] > 0.01f) { Dx = (px[pi + 1] - px[pi]) / plen[pi]; Dy = (py[pi + 1] - py[pi]) / plen[pi]; }
            if (car) { carM.X = X; carM.Y = Y; carM.Dx = Dx; carM.Dy = Dy; carM.Cur = cur; }
            return moving;
        }

        // what is still ahead on the current route (for the dotted line)
        public List<float[]> Ahead()
        {
            List<float[]> o = new List<float[]>();
            if (!moving || px == null) return o;
            o.Add(new float[] { X, Y });
            for (int i = pi + 1; i < pn; i++) o.Add(new float[] { px[i], py[i] });
            return o;
        }

        // the signals on the way, as far ahead as asked: x, y, node
        public List<float[]> SignalsAhead(float metres)
        {
            List<float[]> o = new List<float[]>();
            if (!moving || px == null || !car) return o;
            float acc = plen[pi] - pt;
            for (int i = pi + 1; i < pn && acc < metres; i++)
            {
                if (pnode[i] >= 0 && w.SignalNode[pnode[i]]) o.Add(new float[] { px[i], py[i], pnode[i] });
                if (i < pn - 1) acc += plen[i];
            }
            return o;
        }

        // the Machine spoofs their navigation: the route changes and they are sent somewhere else
        bool Divert(DateTime now)
        {
            RoadGraph G = w.G;
            City city = w.City;
            int nextI = pi + 1;
            if (nextI >= pn - 1 || pnode[nextI] < 0) return false;
            int startNode = pnode[nextI];
            float odx = DestX - X, ody = DestY - Y, ol = Math.Max(1f, (float)Math.Sqrt(odx * odx + ody * ody));
            for (int tries = 0; tries < 300; tries++)
            {
                Poly b = city.Buildings[rnd.Next(city.Buildings.Count)];
                if (b.Kind != 1 && b.Kind != 2 && tries < 200) continue;
                float dx = b.Cx - X, dy = b.Cy - Y, d = (float)Math.Sqrt(dx * dx + dy * dy);
                if (d < 450f || d > 950f) continue;
                if ((dx * odx + dy * ody) / (d * ol) > 0.6f) continue;   // somewhere else, not the same way
                int dn = G.Nearest(b.Cx, b.Cy, 1);
                if (dn < 0 || (G.NodeModes[dn] & 2) == 0 || Dist(b.Cx, b.Cy, G.NX[dn], G.NY[dn]) > 60f) continue;
                List<int> path = G.Path(startNode, dn, 1);
                if (path == null) continue;
                float len = G.PathLength(path);
                if (len < 380f || len > 1300f) continue;
                int dwn = G.Nearest(b.Cx, b.Cy, 2);
                List<int> wp2 = dwn < 0 ? null : G.Path(dn, dwn, 2);
                if (wp2 == null) continue;
                List<float[]> pts = new List<float[]>();
                pts.Add(new float[] { X, Y, 0f, -1f });
                foreach (int n in path) pts.Add(new float[] { G.NX[n], G.NY[n], G.Adj[n].Count >= 3 ? 1f : 0f, n });
                float keep = cur;
                Begin(pts, true); cur = keep;
                walk2 = new List<float[]>();
                foreach (int n in wp2) walk2.Add(new float[] { G.NX[n], G.NY[n] });
                walk2.Add(new float[] { b.Cx, b.Cy });
                DestX = b.Cx; DestY = b.Cy; DestStreet = G.StreetAt(dn);
                DestName = b.Name.Length > 0 ? b.Name.ToUpperInvariant() : Places[rnd.Next(Places.Length)];
                Say("NAVIGATION SPOOFED. SUBJECT DIVERTED TOWARD " + DestName);
                StartHack("NAVIGATION", 2.5f, "ROUTE REPLACED OVER THE AIR", "$ ./gps --spoof --target \"" + Plate + "\" --route new");
                return true;
            }
            return false;
        }

        // ------------------------------------------------------------------ the chase

        void Dispatch(DateTime now)
        {
            Dispatched = true;
            RoadGraph G = w.G;
            // where the road will be blocked: a signal 150 to 450 m ahead if there is one, else any node there
            float acc = plen[pi] - pt;
            int hold = -1, any = -1;
            for (int i = pi + 1; i < pn - 1; i++)
            {
                if (acc > 150f && acc < 460f)
                {
                    if (pnode[i] >= 0 && w.SignalNode[pnode[i]] && hold < 0) hold = i;
                    if (any < 0) any = i;
                }
                acc += plen[i];
            }
            if (hold < 0) hold = any;
            if (hold < 0) { Dispatched = false; return; }
            holdIdx = hold; holdIsSignal = pnode[hold] >= 0 && w.SignalNode[pnode[hold]];
            HoldX = px[hold]; HoldY = py[hold];
            int holdNode = pnode[hold];
            Say("ASSETS DISPATCHED: " + (nInter + nChase) + " UNITS. INTERCEPT POINT SET");
            T("$ ./dispatch --assets " + (nInter + nChase) + " --target \"" + Plate + "\" --intercept " + (int)DistToIndex(holdIdx) + "m");
            Banner = "ASSETS DISPATCHED"; BannerAt = now;
            if (holdIsSignal) holdHack = StartHack("SIGNAL " + holdNode, 3.0f, "FORCED RED ON THE SUBJECT'S WAY, CROSS TRAFFIC GREEN", "$ ./signals --force red --node " + holdNode);
            else holdHack = StartHack("IMMOBILISER", 4.0f, "ENGINE CUT OVER THE CAN BUS", "$ ./canbus --inject 0x7e0 --engine off");

            // two interceptors that go ahead to the block point, from different directions
            List<float[]> dirs = new List<float[]>();
            for (int tries = 0; tries < 500 && Assets.Count < nInter; tries++)
            {
                int n = G.CarNodes[rnd.Next(G.CarNodes.Count)];
                float d1 = Dist(G.NX[n], G.NY[n], X, Y), d2 = Dist(G.NX[n], G.NY[n], px[hold], py[hold]);
                if (d1 < 330f || d1 > 1000f || d2 < 220f || d2 > 800f) continue;
                float ang = (float)Math.Atan2(G.NY[n] - py[hold], G.NX[n] - px[hold]);
                bool near = false;
                foreach (float[] a in dirs) if (Math.Abs(a[0] - ang) < 0.8f) near = true;
                if (near) continue;
                List<int> path = G.Path(n, holdNode >= 0 ? holdNode : G.Nearest(px[hold], py[hold], 1), 1);
                if (path == null) continue;
                Asset a2 = NewAsset(1);
                List<float[]> pts = new List<float[]>();
                foreach (int k in path) pts.Add(new float[] { G.NX[k], G.NY[k] });
                if (pts.Count < 2) continue;
                a2.R.Start(pts);
                a2.StopBefore = Assets.Count == 0 ? 0f : 9f;
                dirs.Add(new float[] { ang });
                Assets.Add(a2);
            }
            // chasers from behind
            int chasers = 0;
            for (int tries = 0; tries < 800 && chasers < nChase; tries++)
            {
                int n = G.CarNodes[rnd.Next(G.CarNodes.Count)];
                float d1 = Dist(G.NX[n], G.NY[n], X, Y);
                if (d1 < 220f || d1 > 800f) continue;
                if (((G.NX[n] - X) * Dx + (G.NY[n] - Y) * Dy) / d1 > -0.2f) continue;   // behind them
                Asset c = NewAsset(0);
                c.NextPlan = now;
                c.R.Start(new List<float[]>(new float[][] { new float[] { G.NX[n], G.NY[n] }, new float[] { G.NX[n] + 1f, G.NY[n] } }));
                Assets.Add(c); chasers++;
            }
            if (Assets.Count == 0) { Dispatched = false; holdIdx = -1; }
        }

        Asset NewAsset(int role)
        {
            Asset a = new Asset();
            a.Id = rnd.Next(1000, 9999); a.Role = role; a.Speed = 17f + (float)rnd.NextDouble() * 5f;
            a.M.Kind = 1; a.M.Id = 1 + Assets.Count;
            return a;
        }

        void StepAssets(DateTime now, float dt)
        {
            RoadGraph G = w.G;
            foreach (Asset a in Assets)
            {
                float target = a.Speed;
                if (a.Role == 1)
                {
                    if (!a.OnScene && a.R.Remaining() <= a.StopBefore + 0.5f) { a.OnScene = true; a.R.Cur = Math.Min(a.R.Cur, 2f); }
                    if (a.OnScene) target = 0f;
                }
                else
                {
                    // the chaser re-plans its way to the subject every couple of seconds and keeps close behind
                    if (now >= a.NextPlan)
                    {
                        a.NextPlan = now.AddSeconds(2);
                        int from = G.Nearest(a.R.X, a.R.Y, 1), to = G.Nearest(X, Y, 1);
                        List<int> path = from >= 0 && to >= 0 ? G.Path(from, to, 1) : null;
                        if (path != null && path.Count >= 1)
                        {
                            List<float[]> pts = new List<float[]>();
                            pts.Add(new float[] { a.R.X, a.R.Y });
                            foreach (int k in path) pts.Add(new float[] { G.NX[k], G.NY[k] });
                            if (pts.Count < 2) pts.Add(new float[] { a.R.X + 1f, a.R.Y });
                            float keep = a.R.Cur;
                            a.R.Start(pts); a.R.Cur = keep;
                        }
                    }
                    float ds = Dist(a.R.X, a.R.Y, X, Y);
                    float stopAt = Intercepted ? 9f : 14f;
                    target = ds > stopAt + 50f ? 23f : Math.Max(0f, Speed + (ds - stopAt) * 0.8f);
                    if (ds < stopAt && Speed < 0.5f) target = 0f;
                    a.OnScene = ds < 22f && Speed < 0.5f;
                }
                float lim = w.SpeedLimit(a.M, a.R.X, a.R.Y, a.R.Dx, a.R.Dy);
                if (lim < 0.3f && target > 1f) { a.Stuck += dt; if (a.Stuck > 2.5f) { lim = 1000f; if (a.Stuck > 4f) a.Stuck = 0f; } }
                else a.Stuck = Math.Max(0f, a.Stuck - dt);
                a.R.Advance(dt, Math.Min(target, lim));
                a.M.X = a.R.X; a.M.Y = a.R.Y; a.M.Dx = a.R.Dx; a.M.Dy = a.R.Dy; a.M.Cur = a.R.Cur;
            }
        }

        public string AssetStatus(Asset a)
        {
            if (a.Role == 1) return a.OnScene ? "BLOCKING" : "ETA " + Eta(a.R.Remaining() - a.StopBefore, a.Speed);
            return a.OnScene ? "ON THE SUBJECT" : "PURSUING";
        }

        static string Eta(float metres, float speed)
        {
            int s = (int)Math.Max(0f, metres / speed);
            return (s / 60).ToString("00") + ":" + (s % 60).ToString("00");
        }

        // the soonest an interceptor is on scene, as text
        public string FirstAssetEta()
        {
            float best = float.MaxValue;
            foreach (Asset a in Assets) if (a.Role == 1 && !a.OnScene) best = Math.Min(best, a.R.Remaining() - a.StopBefore);
            return best == float.MaxValue ? "ON SCENE" : Eta(best, 19f);
        }

        // ------------------------------------------------------------------ one step

        void GoTo(int stage, DateTime now) { Stage = stage; StageStart = now; }

        public void Step(DateTime now, float dt)
        {
            if (Done) { w.Extra.Clear(); return; }
            double el = (now - StageStart).TotalSeconds;
            switch (Stage)
            {
                case 0:
                    Hidden = true; X = HomeX; Y = HomeY;
                    Status = "INSIDE HOME";
                    if (el > homeSecs)
                    {
                        Hidden = false; Begin(walk1, false); GoTo(1, now);
                        Say("LEFT THE HOUSE" + (HomeStreet.Length > 0 ? " ON " + HomeStreet : ""));
                        if (rnd.Next(100) < 70) StartHack("MICROPHONE", 2.0f, "LIVE", "$ ./implant --mic --handset root");
                        if (rnd.Next(100) < 45) StartHack(rnd.Next(2) == 0 ? "SMARTWATCH" : "CLOUD ACCOUNT", 3.0f, "OPEN", "$ ./pivot --account " + Id + " --token stolen");
                        StartHack("VEHICLE ECU", 6.0f, "CAN BUS, THROTTLE AND BRAKE READ LIVE", "$ ./canbus --plate \"" + Plate + "\" --exploit telematics-cve");
                    }
                    break;
                case 1:
                    Status = "WALKING TO THE VEHICLE";
                    if (!StepMove(dt)) { GoTo(2, now); Say("AT THE VEHICLE, PLATE " + Plate); StartHack("TRAFFIC SIGNALS", 3.5f, signals + " SIGNALS ON THE ROUTE, GREEN WAVE", "$ ./signals --override --route " + signals + " --phase green"); }
                    break;
                case 2:
                    Speed = 0f; Status = "GETTING INTO THE VEHICLE";
                    if (el > 1.0 && !InCar) { InCar = true; Say("ENTERED THE VEHICLE. ENGINE START"); }
                    if (el > 3.8)
                    {
                        Begin(drivePts, true); GoTo(3, now);
                        Say("DRIVING. DESTINATION " + DestName + (DestStreet.Length > 0 ? ", " + DestStreet : ""));
                    }
                    break;
                case 3:
                    DriveStage(now, dt, el);
                    break;
                case 4:
                    Speed = 0f; Status = "PARKING";
                    if (el > 1.5 && InCar) { InCar = false; Say("LEFT THE VEHICLE. ENGINE OFF"); }
                    if (el > 2.5) { Begin(walk2, false); GoTo(5, now); StartHack("BUILDING CAMERAS", 3.0f, rnd.Next(8, 40) + " FEEDS", "$ ./rtsp-grab --building \"" + DestName + "\""); }
                    break;
                case 5:
                    Status = "WALKING TO " + DestName;
                    if (!StepMove(dt)) { GoTo(6, now); Hidden = true; X = DestX; Y = DestY; Say("ENTERED " + DestName + ". PHONE ON ITS WIFI"); }
                    break;
                case 6:
                    Hidden = true; Status = "INSIDE " + DestName;
                    if (el > 6.0) { Done = true; DoneAt = now; Say("SUBJECT " + Id + " INSIDE " + DestName + ". ALL SYSTEMS HELD"); }
                    break;
                case 7:
                    Speed = 0f; Status = "INTERCEPTED";
                    if (el > 7.0) { Done = true; DoneAt = now; Say("SUBJECT " + Id + " IN CUSTODY. ALL SYSTEMS HELD"); }
                    break;
            }
            StepHacks(now);
            if (Dispatched) StepAssets(now, dt);
            // the cars that other cars have to keep clear of
            w.Extra.Clear();
            if (Stage == 3 || Stage == 7) w.Extra.Add(carM);
            foreach (Asset a in Assets) w.Extra.Add(a.M);
            if (!Hidden && now >= nextTrail)
            {
                nextTrail = now.AddMilliseconds(700);
                Trail.Add(new float[] { X, Y });
                if (Trail.Count > 220) Trail.RemoveAt(0);
            }
            if (!Done && now >= nextEvent) Chatter(now);
            if (!Hidden && now >= nextCam) CamLook(now);
        }

        void DriveStage(DateTime now, float dt, double el)
        {
            // keep the signals ahead green for them, and red for the cross traffic
            if (SignalsOwned && now >= nextHack)
            {
                nextHack = now.AddSeconds(1);
                for (int i = pi + 1; i < pn; i++)
                {
                    if (DistToIndex(i) > 420f) break;
                    if (pnode[i] < 0 || !w.SignalNode[pnode[i]]) continue;
                    if (i == holdIdx && holdIsSignal && holdArmed) continue;
                    bool first = !w.IsHacked(pnode[i]);
                    int axis = Math.Abs(px[i] - px[i - 1]) > Math.Abs(py[i] - py[i - 1]) ? 0 : 1;
                    w.HackSignal(pnode[i], axis, 9.0);
                    if (first && rnd.Next(3) == 0) Say("SIGNAL " + pnode[i] + " FORCED GREEN, CROSS TRAFFIC HELD");
                }
            }
            // a forced red at the point where the road is going to be blocked
            if (holdIdx > pi && holdIsSignal && holdArmed)
            {
                int i = holdIdx;
                int axis = Math.Abs(px[i] - px[i - 1]) > Math.Abs(py[i] - py[i - 1]) ? 0 : 1;
                w.HackSignal(pnode[i], 1 - axis, 30.0);
            }
            if (Scenario != 1 && !Dispatched && !Intercepted && el > dispatchAfter && RouteRemaining() > 330f) { if (Scenario == 2 && !diverted) { diverted = true; if (!Divert(now)) { } } if (RouteRemaining() > 330f) Dispatch(now); }

            Status = Dispatched ? (cur < 0.5f && holdArmed ? "HELD, ASSETS CLOSING" : "PURSUED  " + (int)(Speed * 3.6f) + " KM/H") : "DRIVING " + (int)(Speed * 3.6f) + " KM/H";
            bool going = StepMove(dt);

            // held and stopped, with an interceptor in place: it is over
            if (Dispatched && holdArmed && cur < 0.3f)
            {
                bool blocked = false;
                foreach (Asset a in Assets) if (a.Role == 1 && a.OnScene) blocked = true;
                if (blocked)
                {
                    Intercepted = true; GoTo(7, now); InCar = true;
                    Say("SUBJECT STOPPED. ASSETS ON SCENE");
                    T("[+] ASSETS ON SCENE. SUBJECT " + Id + " CONTAINED");
                    Banner = "SUBJECT INTERCEPTED"; BannerAt = now;
                    return;
                }
            }
            if (!going)
            {
                GoTo(4, now); SignalsOwned = false;
                ParkX = X; ParkY = Y; ParkDx = Dx; ParkDy = Dy;
                Say("VEHICLE STOPPED" + (DestStreet.Length > 0 ? " ON " + DestStreet : ""));
                StartHack("BUILDING ACCESS", 3.5f, "DOOR LOCKS OPEN", "$ ./badge --clone --building \"" + DestName + "\"");
            }
        }

        // a camera that the subject passes sees them
        void CamLook(DateTime now)
        {
            nextCam = now.AddMilliseconds(400);
            foreach (Cam c in w.Cams)
            {
                if ((now - c.Flash).TotalSeconds < 25) continue;
                if (Dist(c.X, c.Y, X, Y) > 65f) continue;
                double match = 88 + rnd.NextDouble() * 11.5;
                c.Flash = now; c.FlashKind = 1; c.TX = X; c.TY = Y;
                nextCam = now.AddSeconds(4.5);
                Seen++;
                Sighting sg = new Sighting(); sg.At = DateTime.Now; sg.CamId = c.Id; sg.Subject = Label; sg.Where = Stage == 3 ? DestStreet : HomeStreet; sg.Match = match;
                w.Sightings.Insert(0, sg);
                while (w.Sightings.Count > 14) w.Sightings.RemoveAt(w.Sightings.Count - 1);
                Say("CAM " + c.Id.ToString("00") + " HIJACKED. " + (InCar ? "PLATE " + Plate + " MATCH " : "FACE MATCH ") + match.ToString("0.0", CultureInfo.InvariantCulture) + "%");
                break;
            }
        }
    }
}
