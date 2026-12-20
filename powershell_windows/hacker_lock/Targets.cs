// The people the Machine picks out on the map: each one is detected, tracked, broken into (their phone) and then
// classified. Everything about them is made up; the streets they walk on are real.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;

namespace HackerLock
{
    // made up names, jobs and incomes (the same person always gets the same ones)
    static class Names
    {
        static readonly string[] First = { "MARCUS", "ELENA", "JAMES", "AIKO", "LUCAS", "NADIA", "OMAR", "SOFIA", "DANIEL", "MEI", "VICTOR", "AMARA", "ANDRE", "CLARA", "HASSAN", "IRINA", "TOMAS", "LEILA", "KENJI", "ROSA", "PAUL", "ANYA", "DIEGO", "HANNA", "SAMUEL", "YUKI", "FELIX", "NINA", "RAUL", "ELIF" };
        static readonly string[] Last = { "WEBER", "ROSSI", "KIM", "OKAFOR", "SILVA", "MULLER", "TANAKA", "PETROV", "DUBOIS", "SANTOS", "KHAN", "JENSEN", "MORENO", "LEVY", "HAYES", "NOVAK", "ABE", "FISCHER", "ORTIZ", "BRANDT", "NGUYEN", "KOVAC", "ADAMS", "BAKER", "ROY", "MARTIN", "LEON", "WOLF", "CHEN", "ALVES" };
        public static readonly string[] Jobs = { "ELECTRICIAN", "NURSE", "TEACHER", "ACCOUNTANT", "BAKER", "SOFTWARE DEVELOPER", "TAXI DRIVER", "PHARMACIST", "LAWYER", "CHEF", "CONSULTANT", "ENGINEER", "STUDENT", "WAREHOUSE MANAGER", "JOURNALIST", "PLUMBER", "CASHIER", "ARCHITECT", "COURIER", "DENTIST" };

        static int H(int id, int salt) { unchecked { int h = id * 73856093 ^ salt * 19349663; h ^= h >> 13; h *= 1274126177; h ^= h >> 16; return h & 0x7fffffff; } }
        public static string Of(int id) { return First[H(id, 1) % First.Length] + " " + Last[H(id, 2) % Last.Length]; }
        public static string JobOf(int id) { return Jobs[H(id, 3) % Jobs.Length]; }
        public static int AgeOf(int id) { return 18 + H(id, 5) % 55; }
        public static int Hash(int id, int salt) { return H(id, salt); }
    }

    class Target
    {
        public int Id, Age, State, Conf, Cls;   // state: 0 detected, 1 tracked, 2 being broken into, 3 classified
        public Mover M;
        public bool Car;
        public int Kind;                          // 0 on foot, 1 driver, 2 aircraft
        public string Name, Job, Number;
        public string KindText { get { return Kind == 2 ? "AIRCRAFT" : Kind == 1 ? "DRIVER" : "ON FOOT"; } }
        public DateTime Born, StateStart, ReleaseAt;
        public double DetectSecs, TrackSecs, BreachSecs;
        public bool Retry;                        // the first attempt on the phone is refused
        public float Fade = 1f;
        public float X, Y, Dx = 1f, Dy;
        public readonly List<string> Facts = new List<string>();
        public readonly List<float[]> Trail = new List<float[]>();
        public DateTime NextTrail;

        // how far the break in has got (0 to 1), with a stall where the phone refuses the first time
        public float Progress(DateTime now)
        {
            if (State < 2) return 0f;
            if (State > 2) return 1f;
            float p = Math.Min(1f, (float)((now - StateStart).TotalSeconds / BreachSecs));
            if (Retry && p > 0.38f && p < 0.56f) return 0.38f;
            return p;
        }

        public bool Refused(DateTime now)
        {
            float p = (float)((now - StateStart).TotalSeconds / BreachSecs);
            return State == 2 && Retry && p > 0.38f && p < 0.56f;
        }

        static readonly string[] StepNames = { "RESOLVING THE HANDSET", "BASEBAND EXPLOIT", "ROOT SHELL", "PULLING THE PROFILE", "CROSS REFERENCING" };
        static readonly string[] PlaneSteps = { "RESOLVING THE TRANSPONDER", "ADS-B AND ACARS LINK", "FLIGHT SYSTEMS ACCESS", "PULLING THE MANIFEST", "CROSS REFERENCING" };

        public string StepText(DateTime now)
        {
            if (State == 0) return "DETECTED";
            if (State == 1) return "TRACKING";
            if (State == 3) return "CLASSIFIED";
            if (Refused(now)) return "REFUSED, RETRYING";
            float p = Progress(now);
            return (Kind == 2 ? PlaneSteps : StepNames)[Math.Min(4, (int)(p * 5f))];
        }
    }

    class TargetBoard
    {
        public static readonly string[] ClassNames = { "IRRELEVANT", "RELEVANT", "POSSIBLE VICTIM", "POSSIBLE PERPETRATOR", "UNKNOWN" };
        public static readonly Color[] ClassColors = { Color.FromArgb(170, 180, 190), Color.FromArgb(255, 215, 90), Color.FromArgb(90, 170, 255), Color.FromArgb(255, 80, 80), Color.FromArgb(225, 120, 255) };

        public readonly List<Target> Active = new List<Target>();
        public readonly List<string> Log = new List<string>();          // newest first
        public readonly List<int> LogCls = new List<int>();             // the class of each line
        public readonly int[] Counts = new int[5];
        public int Total;
        public float ViewX, ViewY, ViewR = 400f;
        public bool Watching;                    // a map is on screen: new people are picked out in view
        readonly Random rnd = new Random(Guid.NewGuid().GetHashCode());
        DateTime nextSpawn = DateTime.MinValue, last = DateTime.UtcNow;
        int nextId = 1000;

        public void Clear() { Active.Clear(); }

        static readonly string[][] FactPool = {
            new string[] { "NO LINKS TO KNOWN PERSONS", "ROUTINE DAILY PATTERN", "NOTHING OF INTEREST ON THE HANDSET", "WORKS AND LIVES IN THE SAME AREA", "PURCHASES AND TRAVEL ARE ORDINARY" },
            new string[] { "CALLED A NUMBER OF INTEREST", "TRAVELS TO {0} CITIES A MONTH", "MESSAGED A KNOWN ASSOCIATE", "VISITED THE SAME ADDRESS {0} TIMES THIS WEEK", "USES AN ENCRYPTED MESSENGER" },
            new string[] { "THREATENING MESSAGES RECEIVED, {0} THIS WEEK", "BEING FOLLOWED: SAME PHONE NEARBY {0} TIMES", "ADDRESS SEARCHED BY A PERSON OF INTEREST", "CHANGED ROUTINE AFTER A THREAT", "SPOUSE OR FAMILY ALSO AT RISK" },
            new string[] { "WEAPON PURCHASE FLAGGED", "ASSOCIATE OF SUBJECT {0}", "SEARCHED FOR A VICTIM'S ADDRESS", "FALSE ALIBI IN THE PHONE'S LOCATION LOG", "{0} PAYMENTS TO A SHELL COMPANY" },
            new string[] { "NO RECORD OF THIS PERSON", "FALSE IDENTITY SUSPECTED", "TWO PHONES, ONE OF THEM SWITCHED OFF", "RECENT ARRIVAL, NO HISTORY", "HANDSET REGISTERED UNDER ANOTHER NAME" }
        };

        static readonly string[][] PlaneFacts = {
            new string[] { "ROUTINE FLIGHT, NOTHING ON THE MANIFEST", "{0} PASSENGERS, ALL CLEARED", "FLIGHT PLAN AS FILED", "CREW AND CARGO ORDINARY" },
            new string[] { "{0} PASSENGERS, 1 OF INTEREST ON BOARD", "A PASSENGER BOOKED AT THE LAST MINUTE", "CARGO MANIFEST AMENDED {0} H AGO", "TWO PASSENGERS TRAVELLING ON ONE CARD" },
            new string[] { "A PASSENGER IS BEING FOLLOWED", "THREAT MADE AGAINST A PASSENGER BEFORE THE FLIGHT", "{0} PASSENGERS WITH A SHARED ADDRESS AT RISK", "SEAT CHANGED AFTER A THREAT" },
            new string[] { "A PASSENGER IS A SUSPECT IN {0} CASES", "WEAPON PURCHASE FLAGGED FOR A PASSENGER", "CARGO DOES NOT MATCH ITS DECLARATION", "PASSENGER LISTED UNDER TWO NAMES" },
            new string[] { "UNLISTED PASSENGER, NO RECORD", "TRANSPONDER CODE CHANGED IN FLIGHT", "FLIGHT PLAN FILED {0} MIN BEFORE TAKE OFF", "CARGO OWNER REGISTERED THIS WEEK" }
        };

        // pick one person or aircraft to work on: it is tracked, broken into and classified (a bit slower than the ones picked automatically)
        public Target Pick(Watch w, Mover m, int kind, string name, string job, int age)
        {
            DateTime now = DateTime.UtcNow;
            Target t = new Target();
            t.Id = nextId++; t.M = m; t.Kind = kind; t.Car = kind == 1;
            t.Name = name; t.Job = job; t.Age = age;
            t.Number = rnd.Next(100, 999) + "-" + rnd.Next(10, 99) + "-" + rnd.Next(1000, 9999);
            t.Born = now; t.StateStart = now;
            t.DetectSecs = 1.6; t.TrackSecs = 4.0 + rnd.NextDouble() * 3.0;
            t.BreachSecs = 11.0 + rnd.NextDouble() * 5.0; t.Retry = rnd.Next(100) < 35;
            if (t.Retry) t.BreachSecs *= 1.4;
            t.X = m.X; t.Y = m.Y; t.NextTrail = now;
            Active.Add(t);
            Say(w, "[SYS] TARGET " + t.Id + " ACQUIRED, " + (kind == 2 ? "AIRCRAFT" : kind == 1 ? "VEHICLE" : "PERSON"));
            return t;
        }

        public void Step(Watch w, DateTime now)
        {
            float dt = (float)Math.Min(0.2, (now - last).TotalSeconds);
            last = now;
            for (int i = Active.Count - 1; i >= 0; i--)
            {
                Target t = Active[i];
                t.X = t.M.X; t.Y = t.M.Y;
                if (t.M.Dx != 0f || t.M.Dy != 0f) { t.Dx = t.M.Dx; t.Dy = t.M.Dy; }
                double el = (now - t.StateStart).TotalSeconds;
                if (t.State == 0 && el > t.DetectSecs) { t.State = 1; t.StateStart = now; }
                else if (t.State == 1 && el > t.TrackSecs)
                {
                    t.State = 2; t.StateStart = now;
                    Say(w, "[NET] TARGET " + t.Id + ": BREAKING INTO THE HANDSET");
                }
                else if (t.State == 2 && el >= t.BreachSecs) Classify(w, t, now);
                if (t.State >= 1 && now >= t.NextTrail)
                {
                    t.NextTrail = now.AddMilliseconds(600);
                    t.Trail.Add(new float[] { t.X, t.Y });
                    if (t.Trail.Count > 60) t.Trail.RemoveAt(0);
                }
                // far out of view: let go
                float dx = t.X - ViewX, dy = t.Y - ViewY;
                if (Watching && t.State < 3 && dx * dx + dy * dy > ViewR * ViewR * 5f) { Active.RemoveAt(i); continue; }
                if (t.State == 3 && now > t.ReleaseAt)
                {
                    t.Fade -= dt * 0.8f;
                    if (t.Fade <= 0f) Active.RemoveAt(i);
                }
            }
            if (!Watching || now < nextSpawn) return;
            int max = ViewR > 1100f ? 3 : 5;
            if (Active.Count >= max) { nextSpawn = now.AddSeconds(1); return; }
            nextSpawn = now.AddSeconds(1.2 + rnd.NextDouble() * 3.5);
            for (int tries = 0; tries < 80; tries++)
            {
                bool car = rnd.Next(100) < 25;
                Mover[] arr = car ? w.Cars : w.Peds;
                Mover m = arr[rnd.Next(arr.Length)];
                if (m.Cat != 0 || m.Frozen) continue;
                float dx = m.X - ViewX, dy = m.Y - ViewY;
                if (dx * dx + dy * dy > ViewR * ViewR * 0.5f) continue;
                bool used = false;
                foreach (Target o in Active) if (o.M == m) used = true;
                if (used) continue;
                Add(w, m, car, now);
                break;
            }
        }

        void Add(Watch w, Mover m, bool car, DateTime now)
        {
            Target t = new Target();
            t.Id = nextId++; t.M = m; t.Car = car;
            int key = t.Id * 31 + m.Id;
            t.Name = Names.Of(key); t.Job = Names.JobOf(key); t.Age = Names.AgeOf(key);
            t.Number = rnd.Next(100, 999) + "-" + rnd.Next(10, 99) + "-" + rnd.Next(1000, 9999);
            t.Born = now; t.StateStart = now;
            t.DetectSecs = 1.0 + rnd.NextDouble() * 1.2; t.TrackSecs = 2.0 + rnd.NextDouble() * 3.0;
            t.BreachSecs = 4.0 + rnd.NextDouble() * 5.0; t.Retry = rnd.Next(100) < 25;
            if (t.Retry) t.BreachSecs *= 1.5;
            t.X = m.X; t.Y = m.Y; t.NextTrail = now;
            Active.Add(t);
            Say(w, "[SYS] TARGET " + t.Id + " ACQUIRED, " + (car ? "VEHICLE" : "PERSON"));
        }

        void Classify(Watch w, Target t, DateTime now)
        {
            int r = rnd.Next(100);
            t.Cls = r < 52 ? 0 : r < 74 ? 1 : r < 85 ? 2 : r < 95 ? 3 : 4;
            t.Conf = t.Cls == 0 ? 80 + rnd.Next(19) : 58 + rnd.Next(41);
            t.State = 3; t.StateStart = now;
            t.ReleaseAt = now.AddSeconds(14 + rnd.NextDouble() * 10);
            string[] pool = t.Kind == 2 ? PlaneFacts[t.Cls] : FactPool[t.Cls];
            List<int> idx = new List<int>();
            while (idx.Count < 3) { int k = rnd.Next(pool.Length); if (!idx.Contains(k)) idx.Add(k); }
            foreach (int k in idx) t.Facts.Add(string.Format(CultureInfo.InvariantCulture, pool[k], t.Kind == 2 ? rnd.Next(120, 330) : rnd.Next(2, 19)));
            Counts[t.Cls]++; Total++;
            string line = DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture) + "  " + t.Name + "  " + ClassNames[t.Cls] + "  " + t.Conf + "%";
            Log.Insert(0, line); LogCls.Insert(0, t.Cls);
            while (Log.Count > 14) { Log.RemoveAt(Log.Count - 1); LogCls.RemoveAt(LogCls.Count - 1); }
            Say(w, (t.Cls == 0 ? "[ID ] " : "[REL] ") + "TARGET " + t.Id + " CLASSIFIED " + ClassNames[t.Cls] + ", " + t.Conf + "%");
        }

        static void Say(Watch w, string s)
        {
            w.Feed.Add(s);
            while (w.Feed.Count > 40) w.Feed.RemoveAt(0);
        }
    }
}
