// One person, followed through a stretch of their day while the Machine takes over everything they touch:
// their phone, their car, the traffic signals on their route, the building they go into. They walk to their
// car, drive across town along the real streets, park and walk in. The person is made up; the streets, the
// houses and the buildings are real.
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
        public float Pct(DateTime now) { return Math.Min(1f, (float)((now - Start).TotalSeconds / Secs)); }
    }

    class Follow
    {
        static readonly float[] CarSpeed = { 24f, 16f, 13f, 11f, 8f, 5f, 3f };
        static readonly string[] Jobs = { "ELECTRICIAN", "NURSE", "TEACHER", "ACCOUNTANT", "BAKER", "SOFTWARE DEVELOPER", "TAXI DRIVER", "PHARMACIST", "LAWYER", "CHEF", "CONSULTANT", "ENGINEER", "STUDENT", "WAREHOUSE MANAGER", "JOURNALIST" };
        static readonly string[] Places = { "SUPERMARKET", "OFFICE", "BAKERY", "PHARMACY", "GYM", "RESTAURANT", "SCHOOL", "BANK BRANCH", "GARAGE", "HOSPITAL", "TRAIN STATION", "CAFE", "HARDWARE STORE" };

        public int Id, Age;
        public string Number, Job, Plate, Imei, HomeStreet = "", DestName = "", DestStreet = "", Status = "";
        public int Stage;                 // 0 inside home, 1 walking to the car, 2 getting in, 3 driving, 4 parking, 5 walking to the building, 6 inside
        public DateTime Started, StageStart, DoneAt;
        public bool Done, Hidden, InCar;
        public float X, Y, Dx = 1f, Dy, Speed;
        public float HomeX, HomeY, CarX, CarY, DestX, DestY, MidX, MidY, ParkX, ParkY, ParkDx = 1f, ParkDy;
        public readonly List<float[]> Trail = new List<float[]>();
        public readonly List<string> Log = new List<string>();
        public readonly List<string> Term = new List<string>();
        public readonly List<Hack> Hacks = new List<Hack>();
        public string Banner = "";
        public DateTime BannerAt = DateTime.MinValue;
        public string Label { get { return "SUBJECT " + Id; } }
        public int Seen;                  // cameras that have matched them so far
        public bool SignalsOwned;         // the traffic signals ahead are green for them

        readonly Watch w;
        readonly Random rnd;
        readonly Mover carM = new Mover();
        float[] px, py, plen;
        bool[] junction;
        byte[] cls;
        int pi, pn, signals;
        float pt, cur, wait, fac = 1f, stuck;
        bool car, moving;
        DateTime nextEvent, nextTrail, nextCam, nextTerm;
        List<float[]> drivePts, walk1, walk2;

        Follow(Watch watch, Random r) { w = watch; rnd = r; carM.Kind = 1; carM.Id = 0; }   // the lowest car number: other cars give way to it at crossings

        // ------------------------------------------------------------------ choosing a person and a day

        public static Follow Create(Watch w, Random rnd)
        {
            RoadGraph G = w.G;
            City city = w.City;
            for (int attempt = 0; attempt < 600; attempt++)
            {
                Poly home = city.Buildings[w.HouseB[rnd.Next(w.HouseB.Length)]];
                if (home.Kind != 0) continue;
                if (w.Density(home.Cx, home.Cy) < 12) continue;
                int wn = G.Nearest(home.Cx, home.Cy, 2);
                if (wn < 0) continue;
                // the car is parked on the street just outside
                List<int> parks = new List<int>();
                foreach (int n in G.CarNodes)
                {
                    if ((G.NodeModes[n] & 3) != 3 || G.Adj[n].Count < 2) continue;
                    float d = Dist(G.NX[n], G.NY[n], home.Cx, home.Cy);
                    if (d > 9f && d < 26f) parks.Add(n);
                }
                if (parks.Count == 0) continue;
                int carNode = parks[rnd.Next(parks.Count)];
                List<int> wp = G.Path(wn, carNode, 2);
                if (wp == null || G.PathLength(wp) > 70f) continue;
                // the destination: a business a few hundred metres on, right by a street
                Poly dest = null; int destNode = -1;
                for (int k = 0; k < 80 && dest == null; k++)
                {
                    Poly b = city.Buildings[rnd.Next(city.Buildings.Count)];
                    if (b.Kind != 1 && b.Kind != 2) continue;
                    float d = Dist(b.Cx, b.Cy, G.NX[carNode], G.NY[carNode]);
                    if (d < 300f || d > 750f) continue;
                    int dn = G.Nearest(b.Cx, b.Cy, 1);
                    if (dn < 0 || (G.NodeModes[dn] & 2) == 0) continue;
                    if (Dist(b.Cx, b.Cy, G.NX[dn], G.NY[dn]) > 45f) continue;
                    dest = b; destNode = dn;
                }
                if (dest == null) continue;
                List<int> dp = G.Path(carNode, destNode, 1);
                if (dp == null) continue;
                float dl = G.PathLength(dp);
                if (dl < 350f || dl > 1300f) continue;
                int dwn = G.Nearest(dest.Cx, dest.Cy, 2);
                List<int> wp2 = dwn < 0 ? null : G.Path(destNode, dwn, 2);
                if (wp2 == null) continue;

                Follow f = new Follow(w, rnd);
                f.Id = rnd.Next(1000, 9999);
                f.Number = rnd.Next(100, 999) + "-" + rnd.Next(10, 99) + "-" + rnd.Next(1000, 9999);
                f.Imei = rnd.Next(10, 99) + "-" + rnd.Next(100000, 999999) + "-" + rnd.Next(100000, 999999) + "-" + rnd.Next(0, 9);
                f.Age = 19 + rnd.Next(52);
                f.Job = Jobs[rnd.Next(Jobs.Length)];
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
                foreach (int n in dp) { bool j = G.Adj[n].Count >= 3; if (j) sig++; f.drivePts.Add(new float[] { G.NX[n], G.NY[n], j ? 1f : 0f }); }
                f.signals = sig;
                f.walk2 = new List<float[]>();
                foreach (int n in wp2) f.walk2.Add(new float[] { G.NX[n], G.NY[n] });
                f.walk2.Add(new float[] { dest.Cx, dest.Cy });

                f.Started = DateTime.UtcNow; f.StageStart = f.Started;
                f.X = home.Cx; f.Y = home.Cy; f.Hidden = true;
                f.nextEvent = f.Started.AddSeconds(6); f.nextCam = f.Started.AddSeconds(2); f.nextTrail = f.Started; f.nextTerm = f.Started;
                f.Say("SUBJECT " + f.Id + " SELECTED. NUMBER " + f.Number);
                f.Say("LOCATED INSIDE HOME" + (f.HomeStreet.Length > 0 ? ", " + f.HomeStreet : ""));
                f.Status = "INSIDE HOME";
                f.StartHack("HANDSET", 4.5f, "ROOT  IMEI " + f.Imei, "$ ./breach --imei " + f.Imei + " --vector baseband-lte");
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
        void StartHack(string name, float secs, string detail, string command)
        {
            Hack h = new Hack();
            h.Name = name; h.Secs = secs; h.Detail = detail; h.Start = DateTime.UtcNow; h.State = 1;
            Hacks.Add(h);
            T(command);
            T("[*] " + Pick("resolving target", "mapping the attack surface", "fingerprinting the firmware", "port scan, 65535 ports"));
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
                pool.Add("VEHICLE: NAVIGATION ROUTE READ, " + DestName);
                pool.Add("VEHICLE: INFOTAINMENT UNDER CONTROL");
            }
            if (Stage == 6 || Stage == 4) pool.Add("BANK: CARD PAYMENT CHF " + rnd.Next(3, 90) + "." + rnd.Next(10, 99) + " SEEN");
            Say(pool[rnd.Next(pool.Count)]);
        }

        // ------------------------------------------------------------------ moving along a route

        void Begin(List<float[]> pts, bool byCar)
        {
            pn = pts.Count;
            px = new float[pn]; py = new float[pn]; plen = new float[pn]; junction = new bool[pn]; cls = new byte[pn];
            for (int i = 0; i < pn; i++)
            {
                px[i] = pts[i][0]; py[i] = pts[i][1];
                junction[i] = byCar && pts[i].Length > 2 && pts[i][2] > 0.5f;
            }
            for (int i = 0; i + 1 < pn; i++) { plen[i] = Dist(px[i], py[i], px[i + 1], py[i + 1]); cls[i] = 4; }
            if (byCar)
            {
                // the class of each street it uses decides how fast it goes
                RoadGraph G = w.G;
                for (int i = 0; i + 1 < pn; i++)
                {
                    int a = G.Nearest(px[i], py[i], 1), b = G.Nearest(px[i + 1], py[i + 1], 1);
                    if (a < 0) continue;
                    foreach (Edge e in G.Adj[a]) if (e.To == b) { cls[i] = e.Cls; break; }
                }
            }
            pi = 0; pt = 0f; cur = 0f; wait = 0f; car = byCar; moving = true;
            X = px[0]; Y = py[0];
            if (pn > 1 && plen[0] > 0.01f) { Dx = (px[1] - px[0]) / plen[0]; Dy = (py[1] - py[0]) / plen[0]; }
        }

        // false when it has got there
        bool StepMove(float dt)
        {
            if (!moving) return false;
            if (wait > 0f) { wait -= dt; cur = 0f; Speed = 0f; return true; }
            float target = car ? CarSpeed[cls[pi]] * fac * 1.1f : 1.8f * fac;
            // a green wave: the signals ahead are ours, so it does not slow down for junctions
            bool slowForJunction = car && plen[pi] - pt < 28f && junction[pi + 1] && !SignalsOwned;
            if (slowForJunction) target *= 0.4f;
            if (car)
            {
                float lim = w.SpeedLimit(carM, X, Y, Dx, Dy);
                if (lim < 0.3f && target > 1f) { stuck += dt; if (stuck > 6f) { lim = 1000f; if (stuck > 8f) stuck = 0f; } }
                else stuck = Math.Max(0f, stuck - dt);
                target = Math.Min(target, lim);
            }
            if (cur < target) cur = Math.Min(target, cur + (car ? 2.6f : 3f) * dt); else cur = Math.Max(target, cur - 7f * dt);
            Speed = cur;
            float d = cur * dt;
            for (int guard = 0; d > 0f && guard < 12; guard++)
            {
                float rem = plen[pi] - pt;
                if (d < rem) { pt += d; break; }
                d -= rem; pi++; pt = 0f;
                if (pi >= pn - 1) { pi = pn - 2; pt = plen[pi]; moving = false; Speed = 0f; break; }
                if (car && junction[pi] && !SignalsOwned && rnd.NextDouble() < 0.14) { wait = 2f + (float)rnd.NextDouble() * 5f; cur = 0f; break; }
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

        // the junctions on the way, as far ahead as it is going to drive (their signals are being turned green)
        public List<float[]> SignalsAhead(float metres)
        {
            List<float[]> o = new List<float[]>();
            if (!moving || px == null || !car) return o;
            float acc = plen[pi] - pt;
            for (int i = pi + 1; i < pn && acc < metres; i++)
            {
                if (junction[i]) o.Add(new float[] { px[i], py[i] });
                if (i < pn - 1) acc += plen[i];
            }
            return o;
        }

        // ------------------------------------------------------------------ one step

        void GoTo(int stage, DateTime now) { Stage = stage; StageStart = now; }

        public void Step(DateTime now, float dt)
        {
            if (Done) { w.SubjectCar = null; return; }
            double el = (now - StageStart).TotalSeconds;
            switch (Stage)
            {
                case 0:
                    Hidden = true; X = HomeX; Y = HomeY;
                    Status = "INSIDE HOME";
                    if (el > 3.5)
                    {
                        Hidden = false; Begin(walk1, false); GoTo(1, now);
                        Say("LEFT THE HOUSE" + (HomeStreet.Length > 0 ? " ON " + HomeStreet : ""));
                        StartHack("MICROPHONE", 2.0f, "LIVE", "$ ./implant --mic --handset root");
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
                    if (el > 3.0)
                    {
                        Begin(drivePts, true); GoTo(3, now);
                        Say("DRIVING. DESTINATION " + DestName + (DestStreet.Length > 0 ? ", " + DestStreet : ""));
                    }
                    break;
                case 3:
                    w.SubjectCar = carM;
                    Status = "DRIVING " + (int)(Speed * 3.6f) + " KM/H";
                    if (!StepMove(dt))
                    {
                        GoTo(4, now); w.SubjectCar = null; SignalsOwned = false;
                        ParkX = X; ParkY = Y; ParkDx = Dx; ParkDy = Dy;
                        Say("VEHICLE STOPPED" + (DestStreet.Length > 0 ? " ON " + DestStreet : ""));
                        StartHack("BUILDING ACCESS", 3.5f, "DOOR LOCKS OPEN", "$ ./badge --clone --building \"" + DestName + "\"");
                    }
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
            }
            StepHacks(now);
            if (!Hidden && now >= nextTrail)
            {
                nextTrail = now.AddMilliseconds(700);
                Trail.Add(new float[] { X, Y });
                if (Trail.Count > 220) Trail.RemoveAt(0);
            }
            if (!Done && now >= nextEvent) Chatter(now);
            if (!Hidden && now >= nextCam) CamLook(now);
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
