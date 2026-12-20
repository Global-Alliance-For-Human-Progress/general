// One person, followed through a stretch of their day: inside their home, out of the door, walking to their
// car, getting in, driving across town along the real streets, parking, walking to a building and going in.
// The Machine reads their phone, their plate and the cameras they pass as they go. The person is made up;
// the streets, the houses and the buildings are real.
using System;
using System.Collections.Generic;
using System.Globalization;

namespace HackerLock
{
    class Follow
    {
        static readonly float[] CarSpeed = { 24f, 16f, 13f, 11f, 8f, 5f, 3f };
        static readonly string[] Jobs = { "ELECTRICIAN", "NURSE", "TEACHER", "ACCOUNTANT", "BAKER", "SOFTWARE DEVELOPER", "TAXI DRIVER", "PHARMACIST", "LAWYER", "CHEF", "CONSULTANT", "ENGINEER", "STUDENT", "WAREHOUSE MANAGER", "JOURNALIST" };
        static readonly string[] Places = { "SUPERMARKET", "OFFICE", "BAKERY", "PHARMACY", "GYM", "RESTAURANT", "SCHOOL", "BANK BRANCH", "GARAGE", "HOSPITAL", "TRAIN STATION", "CAFE", "HARDWARE STORE" };

        public int Id, Age;
        public string Number, Job, Plate, HomeStreet = "", DestName = "", DestStreet = "", Status = "";
        public int Stage;                 // 0 inside home, 1 walking to the car, 2 getting in, 3 driving, 4 parking, 5 walking to the building, 6 inside
        public DateTime Started, StageStart, DoneAt;
        public bool Done, Hidden, InCar;
        public float X, Y, Dx = 1f, Dy, Speed;
        public float HomeX, HomeY, CarX, CarY, DestX, DestY, MidX, MidY;
        public readonly List<float[]> Trail = new List<float[]>();
        public readonly List<string> Log = new List<string>();
        public string Label { get { return "SUBJECT " + Id; } }
        public int Seen;                  // cameras that have matched them so far

        readonly Watch w;
        readonly Random rnd;
        float[] px, py, plen;
        bool[] junction;
        byte[] cls;
        int pi, pn;
        float pt, cur, wait, fac = 1f;
        bool car, moving;
        DateTime nextEvent, nextTrail, nextCam;
        List<float[]> drivePts;
        List<float[]> walk1, walk2;
        public int Phase;                 // counts up through the stages, for the log

        Follow(Watch watch, Random r) { w = watch; rnd = r; }

        // ------------------------------------------------------------------ choosing a person and a day

        public static Follow Create(Watch w, Random rnd)
        {
            RoadGraph G = w.G;
            City city = w.City;
            for (int attempt = 0; attempt < 500; attempt++)
            {
                Poly home = city.Buildings[w.HouseB[rnd.Next(w.HouseB.Length)]];
                if (home.Kind != 0) continue;
                if (w.Density(home.Cx, home.Cy) < 12) continue;
                int wn = G.Nearest(home.Cx, home.Cy, 2);
                if (wn < 0) continue;
                // the car is parked on a street a little way from the door
                List<int> parks = new List<int>();
                foreach (int n in G.CarNodes)
                {
                    if ((G.NodeModes[n] & 3) != 3 || G.Adj[n].Count < 2) continue;
                    float d = Dist(G.NX[n], G.NY[n], home.Cx, home.Cy);
                    if (d > 25f && d < 65f) parks.Add(n);
                }
                if (parks.Count == 0) continue;
                int carNode = parks[rnd.Next(parks.Count)];
                List<int> wp = G.Path(wn, carNode, 2);
                if (wp == null) continue;
                // the destination: a business a few hundred metres on
                Poly dest = null; int destNode = -1;
                for (int k = 0; k < 60 && dest == null; k++)
                {
                    Poly b = city.Buildings[rnd.Next(city.Buildings.Count)];
                    if (b.Kind != 1 && b.Kind != 2) continue;
                    float d = Dist(b.Cx, b.Cy, G.NX[carNode], G.NY[carNode]);
                    if (d < 300f || d > 750f) continue;
                    int dn = G.Nearest(b.Cx, b.Cy, 1);
                    if (dn < 0 || (G.NodeModes[dn] & 2) == 0) continue;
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
                f.Age = 19 + rnd.Next(52);
                f.Job = Jobs[rnd.Next(Jobs.Length)];
                f.Plate = (char)('A' + rnd.Next(26)) + "" + (char)('A' + rnd.Next(26)) + " " + rnd.Next(100, 999) + " " + rnd.Next(100, 999);
                int hn = wn; f.HomeStreet = G.StreetAt(hn);
                f.DestStreet = G.StreetAt(destNode);
                f.DestName = dest.Name.Length > 0 ? dest.Name.ToUpperInvariant() : Places[rnd.Next(Places.Length)];
                f.HomeX = home.Cx; f.HomeY = home.Cy;
                f.CarX = G.NX[carNode]; f.CarY = G.NY[carNode];
                f.DestX = dest.Cx; f.DestY = dest.Cy;
                f.MidX = (f.HomeX + f.DestX) / 2f; f.MidY = (f.HomeY + f.DestY) / 2f;
                f.fac = 0.85f + (float)rnd.NextDouble() * 0.3f;

                f.walk1 = new List<float[]>();
                f.walk1.Add(new float[] { home.Cx, home.Cy });
                foreach (int n in wp) f.walk1.Add(new float[] { G.NX[n], G.NY[n] });
                f.walk1.Add(new float[] { f.CarX, f.CarY });
                f.drivePts = new List<float[]>();
                foreach (int n in dp) f.drivePts.Add(new float[] { G.NX[n], G.NY[n], G.Adj[n].Count >= 3 ? 1f : 0f });
                f.walk2 = new List<float[]>();
                foreach (int n in wp2) f.walk2.Add(new float[] { G.NX[n], G.NY[n] });
                f.walk2.Add(new float[] { dest.Cx, dest.Cy });

                f.Started = DateTime.UtcNow; f.StageStart = f.Started;
                f.X = home.Cx; f.Y = home.Cy; f.Hidden = true;
                f.nextEvent = f.Started.AddSeconds(3); f.nextCam = f.Started.AddSeconds(2); f.nextTrail = f.Started;
                f.Say("SUBJECT " + f.Id + " SELECTED. NUMBER " + f.Number);
                f.Say("LOCATED INSIDE HOME" + (f.HomeStreet.Length > 0 ? ", " + f.HomeStreet : "") + ". PHONE ON HOME WIFI");
                f.Status = "INSIDE HOME";
                return f;
            }
            return null;
        }

        static float Dist(float ax, float ay, float bx, float by) { return (float)Math.Sqrt((ax - bx) * (ax - bx) + (ay - by) * (ay - by)); }

        // ------------------------------------------------------------------ the log

        public void Say(string text)
        {
            Log.Add(DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture) + "  " + text);
            while (Log.Count > 14) Log.RemoveAt(0);
            w.Feed.Add("[" + Label + "] " + text);
            while (w.Feed.Count > 40) w.Feed.RemoveAt(0);
        }

        string Pick(params string[] s) { return s[rnd.Next(s.Length)]; }

        void Chatter(DateTime now)
        {
            nextEvent = now.AddSeconds(rnd.NextDouble() < 0.3 ? 2 + rnd.NextDouble() * 3 : 6 + rnd.NextDouble() * 14);
            CultureInfo ci = CultureInfo.InvariantCulture;
            List<string> pool = new List<string>();
            pool.Add("PHONE: SMS SENT TO A KNOWN CONTACT");
            pool.Add("PHONE: OUTGOING CALL " + rnd.Next(0, 6) + ":" + rnd.Next(10, 59) + ", RECORDED");
            pool.Add("PHONE: INCOMING CALL FROM " + Pick("FAMILY", "AN EMPLOYER", "A FRIEND", "AN UNKNOWN NUMBER"));
            pool.Add("PHONE: SEARCH \"" + Pick("OPENING HOURS", "WEATHER", "TRAIN TIMES", "RECIPES", "NEWS") + "\"");
            pool.Add("APP: MESSAGES READ, " + rnd.Next(1, 6) + " NEW");
            pool.Add("WEARABLE: HEART RATE " + rnd.Next(58, 104) + " BPM");
            if (Stage == 1 || Stage == 5) { pool.Add("WEARABLE: " + rnd.Next(300, 4200).ToString("N0", ci) + " STEPS TODAY"); pool.Add("LOCATION SHARED WITH 1 CONTACT"); }
            if (Stage == 3)
            {
                pool.Add("VEHICLE: " + (int)(Speed * 3.6f) + " KM/H, " + Pick("50", "50", "80", "30") + " ZONE");
                pool.Add("VEHICLE: HANDS FREE CALL ACTIVE");
                pool.Add("VEHICLE: NAVIGATION ROUTE SET TO " + DestName);
                pool.Add("VEHICLE: RADIO ON, " + Pick("NEWS", "MUSIC", "TRAFFIC"));
            }
            if (Stage == 6 || Stage == 4) pool.Add("BANK: CARD PAYMENT CHF " + rnd.Next(3, 90) + "." + rnd.Next(10, 99));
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
            for (int i = 0; i + 1 < pn; i++)
            {
                plen[i] = Dist(px[i], py[i], px[i + 1], py[i + 1]);
                cls[i] = 4;
            }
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
        }

        // false when it has got there
        bool StepMove(float dt)
        {
            if (!moving) return false;
            if (wait > 0f) { wait -= dt; cur = 0f; Speed = 0f; return true; }
            float target = car ? CarSpeed[cls[pi]] * fac : 1.7f * fac;
            if (car && plen[pi] - pt < 28f && junction[pi + 1]) target *= 0.4f;
            if (cur < target) cur = Math.Min(target, cur + (car ? 2.2f : 3f) * dt); else cur = Math.Max(target, cur - 4f * dt);
            Speed = cur;
            float d = cur * dt;
            for (int guard = 0; d > 0f && guard < 12; guard++)
            {
                float rem = plen[pi] - pt;
                if (d < rem) { pt += d; break; }
                d -= rem; pi++; pt = 0f;
                if (pi >= pn - 1) { pi = pn - 2; pt = plen[pi]; moving = false; Speed = 0f; break; }
                if (car && junction[pi] && rnd.NextDouble() < 0.14) { wait = 2f + (float)rnd.NextDouble() * 6f; cur = 0f; break; }
            }
            float f = plen[pi] > 0.01f ? pt / plen[pi] : 0f;
            X = px[pi] + (px[pi + 1] - px[pi]) * f; Y = py[pi] + (py[pi + 1] - py[pi]) * f;
            if (plen[pi] > 0.01f) { Dx = (px[pi + 1] - px[pi]) / plen[pi]; Dy = (py[pi + 1] - py[pi]) / plen[pi]; }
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

        // ------------------------------------------------------------------ one step

        void GoTo(int stage, DateTime now) { Stage = stage; StageStart = now; }

        public void Step(DateTime now, float dt)
        {
            if (Done) return;
            double el = (now - StageStart).TotalSeconds;
            switch (Stage)
            {
                case 0:
                    Hidden = true; X = HomeX; Y = HomeY;
                    Status = "INSIDE HOME";
                    if (el > 6.0)
                    {
                        Hidden = false; Begin(walk1, false); GoTo(1, now);
                        Say("LEFT THE HOUSE. WALKING" + (HomeStreet.Length > 0 ? " ON " + HomeStreet : ""));
                    }
                    break;
                case 1:
                    Status = "WALKING TO THE VEHICLE";
                    if (!StepMove(dt)) { GoTo(2, now); Say("AT THE VEHICLE, PLATE " + Plate); }
                    break;
                case 2:
                    Speed = 0f; Status = "GETTING INTO THE VEHICLE";
                    if (el > 2.0 && !InCar) { InCar = true; Say("ENTERED THE VEHICLE. ENGINE START. BLUETOOTH PAIRED"); }
                    if (el > 4.5)
                    {
                        Begin(drivePts, true); GoTo(3, now);
                        Say("DRIVING. DESTINATION " + DestName + (DestStreet.Length > 0 ? ", " + DestStreet : ""));
                    }
                    break;
                case 3:
                    Status = "DRIVING " + (int)(Speed * 3.6f) + " KM/H";
                    if (!StepMove(dt)) { GoTo(4, now); Say("VEHICLE STOPPED" + (DestStreet.Length > 0 ? " ON " + DestStreet : "")); }
                    break;
                case 4:
                    Speed = 0f; Status = "PARKING";
                    if (el > 2.5 && InCar) { InCar = false; Say("LEFT THE VEHICLE. ENGINE OFF"); }
                    if (el > 4.0) { Begin(walk2, false); GoTo(5, now); }
                    break;
                case 5:
                    Status = "WALKING TO " + DestName;
                    if (!StepMove(dt)) { GoTo(6, now); Hidden = true; X = DestX; Y = DestY; Say("ENTERED " + DestName + ". PHONE ON ITS WIFI"); }
                    break;
                case 6:
                    Hidden = true; Status = "INSIDE " + DestName;
                    if (el > 7.0) { Done = true; DoneAt = now; Say("SUBJECT " + Id + " INSIDE " + DestName + ". FOLLOW ENDED"); }
                    break;
            }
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
                Say("CAM " + c.Id.ToString("00") + (InCar ? " PLATE " + Plate + " MATCH " : " FACE MATCH ") + match.ToString("0.0", CultureInfo.InvariantCulture) + "%");
                break;
            }
        }
    }
}
