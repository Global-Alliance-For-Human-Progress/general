// The grid: every electric car, train and tram in the city, every charge point, substation and power plant.
// Cars drive along the real streets and, when their battery runs low, find a free charge point and
// charge; trains and trams run on the real tracks; the plants feed the city. Now and then something fails;
// a crew is sent across the street network to fix it. All of it is made up; the map is real.
using System;
using System.Collections.Generic;
using System.Globalization;

namespace ChargeLock
{
    // An electric car (or a service van) on its way along the streets.
    class Car
    {
        public int Id;
        public float Soc;                 // battery, percent
        public int State;                 // 0 driving, 1 on its way to charge, 2 charging
        public bool Van;                  // a service van sent to a fault
        public int A, B;                  // the street segment it is on, from node A to node B
        public float T, Len, Spd, Fac;
        public float Cur, Wait;   // the speed it is doing now, and how long it stands still
        public float X, Y, Dx = 1f, Dy;
        public bool Frozen, Arrived;
        public int Flash;
        public List<int> Path;
        public int PathI;
        public int Station = -1;
        public float Kw, Kwh, StartSoc;
        public DateTime SessionStart;
    }

    class Train
    {
        public string Id;
        public int Kind;                  // 0 train, 1 tram, 2 subway, 3 light rail
        public int A, B, From = -1;
        public float T, Len, Spd, Fac;
        public float Cur, Wait;
        public float X, Y, Dx = 1f, Dy;
        public bool Frozen;
    }

    class Station
    {
        public Charger C;
        public int Node;
        public readonly List<Car> Active = new List<Car>();
        public int Reserved;
        public bool Fault;
        public float Kw;
        public string Id;
        public int Free { get { return C.Cap - Active.Count - Reserved; } }
    }

    class Incident
    {
        public int Stage;                 // 0 fault detected, 1 dispatching a crew, 2 crew en route, 3 repairing, 4 restored
        public DateTime StageStart;
        public string Kind, Place, Label, Impact;
        public float Pct;
        public int SubjKind, SubjIdx;     // 0 charge point, 1 substation, 2 power plant, 3 train
        public float X, Y;
        public readonly List<Car> Crew = new List<Car>();
        public readonly List<Attempt> Attempts = new List<Attempt>();
        public int AttemptNo;
        public bool Remote;
    }

    // something the system tries while the assets are still on their way; now and then it works
    class Attempt
    {
        public string Text;
        public double Secs;
        public float Chance;
        public DateTime Start;
        public int State;        // 0 waiting, 1 running, 2 failed, 3 worked
    }

    class Flow { public int Line; public float D, Speed; }

    class Grid
    {
        public const float TS = 1.5f;     // the city runs a little faster than real time
        public static readonly string[] StageText = { "FAULT DETECTED", "DISPATCHING CREW", "CREW EN ROUTE", "REPAIRING", "RESTORED" };
        public static readonly double[] StageSecs = { 3.0, 2.6, 0, 6.0, 3.5 };
        static readonly string[] StationFaults = { "GROUND FAILURE", "OVERCURRENT FAILURE", "CONNECTOR LOCK FAILURE", "EV COMMUNICATION ERROR", "POWER METER FAILURE", "HIGH TEMPERATURE" };
        static readonly string[] SubFaults = { "TRANSFORMER OVERLOAD 118%", "TRANSFORMER HIGH TEMPERATURE", "BUSBAR PROTECTION TRIP", "TAP CHANGER FAULT" };
        static readonly string[] PlantFaults = { "PLANT TRIP", "TURBINE VIBRATION ALARM", "GRID SYNCHRONISATION LOST", "COOLING WATER LOW" };
        static readonly string[] TrainFaults = { "STOPPED: OVERHEAD LINE FAULT", "STOPPED: SIGNAL FAILURE", "STOPPED: DOOR FAULT", "STOPPED: POWER LOSS" };
        static readonly string[][] AttemptTexts = {
            new string[] { "SOFT RESET OF THE CHARGE POINT (OCPP RESET)", "HARD RESET THROUGH THE POWER RELAY", "FIRMWARE ROLLBACK TO THE LAST GOOD VERSION", "SWITCHING TO THE BACKUP CONNECTOR", "CALLING THE SITE HOST TO CHECK THE CONNECTOR", "RECALIBRATING THE POWER METER", "REBOOTING THE LOCAL CONTROL PANEL", "CLEARING THE ERROR STATE AND RESTARTING THE SESSION" },
            new string[] { "REBOOTING THE CONTROL PANEL", "RESETTING THE PROTECTION RELAY", "SWITCHING THE LOAD TO THE NEIGHBOURING FEEDER", "SHEDDING NON-CRITICAL LOAD", "CALLING THE OPERATOR ON SITE", "RESTARTING THE TAP CHANGER CONTROLLER", "LOWERING THE LOAD SETPOINT BY 10%", "RESTARTING THE SCADA LINK" },
            new string[] { "RESTARTING THE TURBINE CONTROLLER", "RESYNCHRONISING TO THE GRID", "CALLING THE PLANT OPERATOR", "SWITCHING TO THE BACKUP COOLING", "RAMPING DOWN AND UP AGAIN", "REBOOTING THE CONTROL PANEL", "RESETTING THE VIBRATION ALARM" },
            new string[] { "RESETTING THE SIGNAL BLOCK", "RESTARTING THE TRAIN CONTROL SYSTEM", "CALLING THE TRAIN DRIVER", "FEEDING POWER FROM THE NEXT SECTION", "REBOOTING THE OVERHEAD LINE CONTROLLER", "ASKING THE DRIVER TO RESTART THE TRAIN", "RESETTING THE DOOR CONTROLLER" }
        };
        static readonly float[] CarSpeed = { 24f, 16f, 13f, 11f, 8f, 5f, 3f };
        static readonly float[] TrainSpeed = { 22f, 8f, 18f, 15f };
        static readonly string[] TrainNames = { "IC", "S", "TRAM", "U", "S" };

        public readonly City City;
        public readonly RoadGraph G, R;   // streets and rails
        readonly Random rnd = new Random(Guid.NewGuid().GetHashCode());

        public Car[] Cars;
        public Train[] Trains;
        public Station[] Stations;
        public float[] PlantOut, PlantPhase, SubLoad;
        public readonly List<Flow> Flows = new List<Flow>();
        public readonly List<float[]> LineLen = new List<float[]>();
        public readonly List<string> Feed = new List<string>(), Stream = new List<string>(), History = new List<string>(), Sessions = new List<string>();
        public readonly List<float> LoadHist = new List<float>(), GenHist = new List<float>(), FreqHist = new List<float>();
        public Incident Cur;
        public int Resolved, SessionsToday;
        public double EnergyToday, Frequency = 50.0;
        public double GenMw, LoadMw;
        public double[] Mix = new double[6];   // hydro, nuclear, solar, wind, waste and biomass, gas and other
        public static readonly string[] MixNames = { "HYDRO", "NUCLEAR", "SOLAR", "WIND", "WASTE + BIO", "GAS + OTHER" };
        public int ChargingNow, TrainsRunning, EvsOnRoad;
        public double ChargeKw;
        public string Code;

        DateTime last, nextIncident, nextLine, nextStream, nextSecond;
        bool tickedOnce;
        int planCursor;

        public Grid(City city)
        {
            City = city;
            G = new RoadGraph(city.Roads, false);
            R = new RoadGraph(city.Rails, true);
            Code = (city.Name.Length >= 2 ? city.Name.Substring(0, 2) : "EV").ToUpperInvariant();

            List<Station> st = new List<Station>();
            foreach (Charger c in city.Chargers)
            {
                int node = G.Nearest(c.X, c.Y, 1);
                if (node < 0) continue;
                Station s = new Station();
                s.C = c; s.Node = node;
                s.Kw = c.Cap >= 6 ? 150f : c.Cap >= 3 ? 50f : 22f;
                s.Id = Code + "-" + (1000 + (st.Count * 7919 + 13) % 9000);
                st.Add(s);
            }
            Stations = st.ToArray();

            int nCars = Math.Max(300, Math.Min(900, Stations.Length * 12));
            Cars = new Car[nCars];
            for (int i = 0; i < nCars; i++) Cars[i] = NewCar();
            // the service vans: on patrol all over the city
            int nVans = Math.Max(10, nCars / 26);
            for (int i = 0; i < nVans; i++) Cars[(int)((long)i * nCars / nVans)].Van = true;

            float railKm = 0f;
            foreach (Poly p in city.Rails) for (int i = 1; i < p.X.Length; i++) railKm += (float)Math.Sqrt((p.X[i] - p.X[i - 1]) * (p.X[i] - p.X[i - 1]) + (p.Y[i] - p.Y[i - 1]) * (p.Y[i] - p.Y[i - 1]));
            railKm /= 1000f;
            int nTrains = R.Count == 0 ? 0 : (int)Math.Max(8, Math.Min(70, railKm / 1.1f));
            Trains = new Train[nTrains];
            for (int i = 0; i < nTrains; i++) Trains[i] = NewTrain(i);

            PlantOut = new float[city.Plants.Count]; PlantPhase = new float[city.Plants.Count];
            for (int i = 0; i < PlantPhase.Length; i++) PlantPhase[i] = (float)(rnd.NextDouble() * 6.28);
            SubLoad = new float[city.Substations.Count];
            for (int i = 0; i < SubLoad.Length; i++) SubLoad[i] = 35f + (float)rnd.NextDouble() * 45f;
            foreach (Poly p in city.PowerLines)
            {
                float[] cum = new float[p.X.Length];
                for (int i = 1; i < p.X.Length; i++) cum[i] = cum[i - 1] + (float)Math.Sqrt((p.X[i] - p.X[i - 1]) * (p.X[i] - p.X[i - 1]) + (p.Y[i] - p.Y[i - 1]) * (p.Y[i] - p.Y[i - 1]));
                LineLen.Add(cum);
            }
            for (int i = 0; i < 46 && LineLen.Count > 0; i++)
            {
                Flow f = new Flow();
                f.Line = rnd.Next(LineLen.Count);
                f.D = (float)rnd.NextDouble() * LineLen[f.Line][LineLen[f.Line].Length - 1];
                f.Speed = (rnd.Next(2) == 0 ? 1 : -1) * (60f + (float)rnd.NextDouble() * 120f);
                Flows.Add(f);
            }

            DateTime now = DateTime.UtcNow;
            last = now; nextIncident = now.AddSeconds(25); nextLine = now; nextStream = now; nextSecond = now;
            Resolved = rnd.Next(30, 90); SessionsToday = rnd.Next(2000, 4000); EnergyToday = 30000 + rnd.Next(9000);
            for (int i = 0; i < 12; i++) Feed.Add(Ambient());
            UpdatePower(now);
            for (int i = 0; i < 90; i++) { GenHist.Add((float)GenMw); LoadHist.Add((float)LoadMw); FreqHist.Add(50f); }
        }

        // ------------------------------------------------------------------ cars and trains

        Car NewCar()
        {
            Car m = new Car();
            m.Id = rnd.Next(1000, 9999);
            m.Fac = 0.8f + (float)rnd.NextDouble() * 0.4f;
            m.Soc = 22f + (float)rnd.NextDouble() * 70f;
            int start = G.CarNodes[rnd.Next(G.CarNodes.Count)];
            if (rnd.Next(100) < 85)
            {
                Poly bl = City.Buildings[rnd.Next(City.Buildings.Count)];
                int near = G.Nearest(bl.Cx, bl.Cy, 1);
                if (near >= 0) start = near;
            }
            int b = PickCar(start, -1);
            m.A = start; m.B = b < 0 ? start : b;
            SetSegment(m, start, m.B, true);
            m.T = (float)rnd.NextDouble() * m.Len;
            Place(m);
            return m;
        }

        int PickCar(int at, int from)
        {
            List<Edge> adj = G.Adj[at];
            int count = 0;
            for (int i = 0; i < adj.Count; i++) if ((adj[i].Mode & 1) != 0 && adj[i].To != from) count++;
            if (count == 0)
            {
                for (int i = 0; i < adj.Count; i++) if ((adj[i].Mode & 1) != 0) return adj[i].To;
                return -1;
            }
            int pick = rnd.Next(count);
            for (int i = 0; i < adj.Count; i++)
                if ((adj[i].Mode & 1) != 0 && adj[i].To != from) { if (pick-- == 0) return adj[i].To; }
            return -1;
        }

        void SetSegment(Car m, int a, int b, bool setSpeed)
        {
            m.A = a; m.B = b;
            float dx = G.NX[b] - G.NX[a], dy = G.NY[b] - G.NY[a];
            m.Len = (float)Math.Sqrt(dx * dx + dy * dy);
            if (m.Len > 0.01f) { m.Dx = dx / m.Len; m.Dy = dy / m.Len; }
            if (!setSpeed) return;
            byte cls = 4;
            foreach (Edge e in G.Adj[a]) if (e.To == b) { cls = e.Cls; break; }
            m.Spd = CarSpeed[cls] * m.Fac;
        }

        void Place(Car m)
        {
            float f = m.Len > 0.01f ? m.T / m.Len : 0f;
            m.X = G.NX[m.A] + (G.NX[m.B] - G.NX[m.A]) * f;
            m.Y = G.NY[m.A] + (G.NY[m.B] - G.NY[m.A]) * f;
        }

        void Move(Car m, float dt)
        {
            if (m.Flash > 0) m.Flash--;
            if (m.Frozen) return;
            float ds = dt * TS;
            if (m.Wait > 0f) { m.Wait -= ds; m.Cur = 0f; return; }
            float target = m.Spd;
            if (m.Path == null && m.Len - m.T < 30f && G.Adj[m.B].Count >= 3) target *= 0.4f;
            if (m.Cur < target) m.Cur = Math.Min(target, m.Cur + 2.2f * ds);
            else m.Cur = Math.Max(target, m.Cur - 4f * ds);
            float d = m.Cur * ds;
            if (!m.Van) m.Soc = Math.Max(1f, m.Soc - d * 0.008f);
            for (int guard = 0; d > 0f && guard < 8; guard++)
            {
                float rem = m.Len - m.T;
                if (d < rem) { m.T += d; break; }
                d -= rem; m.T = m.Len;
                int at = m.B, from = m.A;
                if (m.Path != null)
                {
                    if (m.PathI + 1 < m.Path.Count) { m.PathI++; SetSegment(m, at, m.Path[m.PathI], false); m.T = 0f; }
                    else { m.Arrived = true; m.Frozen = true; break; }
                }
                else
                {
                    int next = PickCar(at, from);
                    if (next < 0) { m.Frozen = true; break; }
                    SetSegment(m, at, next, true);
                    m.T = 0f;
                    if (G.Adj[at].Count >= 3 && rnd.NextDouble() < 0.14) { m.Wait = 2f + (float)rnd.NextDouble() * 9f; m.Cur = 0f; break; }
                }
            }
            Place(m);
        }

        Train NewTrain(int i)
        {
            Train t = new Train();
            t.Fac = 0.85f + (float)rnd.NextDouble() * 0.3f;
            int start = R.AllNodes[rnd.Next(R.AllNodes.Count)];
            Pick(t, start, -1);
            t.T = (float)rnd.NextDouble() * t.Len;
            TrainPlace(t);
            t.Id = (t.Kind == 1 ? "TRAM " : t.Kind == 2 ? "U" : t.Kind == 3 ? "LR " : i % 3 == 0 ? "IC " : "S") + rnd.Next(1, 99);
            return t;
        }

        // the next stretch of track, carrying straight on if it can
        void Pick(Train t, int at, int from)
        {
            List<Edge> adj = R.Adj[at];
            Edge best = null; float bestDot = -2f;
            foreach (Edge e in adj)
            {
                if (e.To == from) continue;
                float dx = R.NX[e.To] - R.NX[at], dy = R.NY[e.To] - R.NY[at];
                float len = (float)Math.Sqrt(dx * dx + dy * dy);
                float dot = len < 0.01f ? 0f : (dx * t.Dx + dy * t.Dy) / len;
                dot += (float)rnd.NextDouble() * 0.5f;
                if (dot > bestDot) { bestDot = dot; best = e; }
            }
            if (best == null && adj.Count > 0) best = adj[0];
            if (best == null) { t.Frozen = true; return; }
            t.From = from; t.A = at; t.B = best.To; t.Len = best.Len;
            float ddx = R.NX[t.B] - R.NX[at], ddy = R.NY[t.B] - R.NY[at];
            if (t.Len > 0.01f) { t.Dx = ddx / t.Len; t.Dy = ddy / t.Len; }
            t.Kind = best.Cls;
            t.Spd = TrainSpeed[Math.Min(3, (int)best.Cls)] * t.Fac;
        }

        void TrainPlace(Train t)
        {
            float f = t.Len > 0.01f ? t.T / t.Len : 0f;
            t.X = R.NX[t.A] + (R.NX[t.B] - R.NX[t.A]) * f;
            t.Y = R.NY[t.A] + (R.NY[t.B] - R.NY[t.A]) * f;
        }

        void MoveTrain(Train t, float dt)
        {
            if (t.Frozen) return;
            float ds = dt * TS;
            if (t.Wait > 0f) { t.Wait -= ds; t.Cur = 0f; return; }
            if (t.Cur < t.Spd) t.Cur = Math.Min(t.Spd, t.Cur + 0.9f * ds); else t.Cur = Math.Max(t.Spd, t.Cur - 1.2f * ds);
            float d = t.Cur * ds;
            for (int guard = 0; d > 0f && guard < 8; guard++)
            {
                float rem = t.Len - t.T;
                if (d < rem) { t.T += d; break; }
                d -= rem;
                int at = t.B, from = t.A;
                Pick(t, at, from);
                t.T = 0f;
                if (t.Frozen) break;
                // a stop at a station: they stand a while
                foreach (Pt st in City.Stations)
                {
                    float sx = st.X - R.NX[at], sy = st.Y - R.NY[at];
                    if (sx * sx + sy * sy < 40f * 40f) { t.Wait = 12f + (float)rnd.NextDouble() * 20f; t.Cur = 0f; break; }
                }
                if (t.Wait > 0f) break;
            }
            TrainPlace(t);
        }

        // ------------------------------------------------------------------ the power

        void UpdatePower(DateTime now)
        {
            double t = now.Ticks * 1e-7;
            double[] mix = new double[6];
            for (int i = 0; i < PlantOut.Length; i++)
            {
                Plant p = City.Plants[i];
                double nameplate = p.Mw > 0 ? p.Mw : DefaultMw(p.Source);
                double f, ph = PlantPhase[i];
                int cat;
                switch (p.Source)
                {
                    case "nuclear": f = 0.9 + 0.03 * Math.Sin(t * 0.05 + ph); cat = 1; break;
                    case "hydro": f = 0.5 + 0.3 * Math.Sin(t * 0.04 + ph); cat = 0; break;
                    case "solar": f = 0.45 + 0.35 * Math.Sin(t * 0.03 + ph); cat = 2; break;
                    case "wind": f = 0.35 + 0.3 * Math.Sin(t * 0.06 + ph); cat = 3; break;
                    case "waste": case "biomass": case "biogas": f = 0.8 + 0.05 * Math.Sin(t * 0.07 + ph); cat = 4; break;
                    default: f = 0.5 + 0.3 * Math.Sin(t * 0.045 + ph); cat = 5; break;
                }
                double mw = nameplate * Math.Max(0.02, f);
                if (Cur != null && Cur.SubjKind == 2 && Cur.SubjIdx == i && Cur.Stage < 4) mw *= 0.3;
                PlantOut[i] = (float)mw;
                mix[cat] += mw;
            }
            // rooftop solar: many small ones
            double sun = Math.Max(0.1, 0.5 + 0.4 * Math.Sin(t * 0.03));
            mix[2] += City.Solar.Count * 0.012 * sun * 8.0;
            GenMw = 0;
            for (int i = 0; i < 6; i++) { Mix[i] = mix[i]; GenMw += mix[i]; }
            LoadMw = GenMw * (0.9 + 0.05 * Math.Sin(t * 0.021) + 0.01 * Math.Sin(t * 0.7));
            for (int i = 0; i < SubLoad.Length; i++) SubLoad[i] = Math.Max(15f, Math.Min(96f, SubLoad[i] + ((float)rnd.NextDouble() - 0.5f) * 3f));
            Frequency = 50.0 + Math.Max(-0.07, Math.Min(0.07, (Frequency - 50.0) * 0.9 + (rnd.NextDouble() - 0.5) * 0.012));
        }

        static double DefaultMw(string source)
        {
            switch (source)
            {
                case "nuclear": return 1000; case "hydro": return 60; case "waste": return 40; case "gas": return 150;
                case "biomass": case "biogas": return 8; case "wind": return 20; case "solar": return 5; default: return 30;
            }
        }

        // ------------------------------------------------------------------ one step

        public void Tick()
        {
            DateTime now = DateTime.UtcNow;
            float dt = (float)Math.Min(0.1, (now - last).TotalSeconds);
            if (tickedOnce && dt < 0.012f) return;
            tickedOnce = true;
            last = now;

            foreach (Car m in Cars) Move(m, dt);
            foreach (Train t in Trains) MoveTrain(t, dt);
            StepCharging(now, dt);
            foreach (Flow f in Flows)
            {
                float total = LineLen[f.Line][LineLen[f.Line].Length - 1];
                f.D += f.Speed * dt;
                if (f.D > total) f.D -= total; if (f.D < 0) f.D += total;
            }
            StepIncident(now);
            if (now >= nextLine) { AddFeed(Ambient()); nextLine = NextFeedTime(now); }
            if (now >= nextStream) { AddStream(); nextStream = NextStreamTime(now); }
            if (now >= nextSecond)
            {
                nextSecond = now.AddSeconds(1);
                UpdatePower(now);
                GenHist.Add((float)GenMw); LoadHist.Add((float)LoadMw); FreqHist.Add((float)Frequency);
                if (GenHist.Count > 120) { GenHist.RemoveAt(0); LoadHist.RemoveAt(0); FreqHist.RemoveAt(0); }
                int c = 0; double kw = 0; int tr = 0;
                foreach (Car m in Cars) if (m.State == 2) { c++; kw += m.Kw; }
                foreach (Train t in Trains) if (!t.Frozen) tr++;
                // some cars park for a while and others set off again
                for (int k = rnd.Next(0, 4); k > 0; k--)
                {
                    Car pk = Cars[rnd.Next(Cars.Length)];
                    if (pk.State == 0 && !pk.Van && !pk.Frozen && pk.Wait <= 0f && rnd.Next(100) < 70) { pk.Wait = 40f + (float)rnd.NextDouble() * 200f; pk.Cur = 0f; }
                }
                int onRoad = 0;
                foreach (Car m in Cars) if (m.State != 2 && !m.Frozen && m.Wait <= 8f) onRoad++;
                ChargingNow = c; ChargeKw = kw; TrainsRunning = tr; EvsOnRoad = onRoad;
            }
        }

        // Lines come in bursts with quiet spells between: sometimes a flurry, sometimes nothing for half a minute.
        int feedBurst, streamBurst;

        DateTime NextFeedTime(DateTime now)
        {
            if (feedBurst > 0) { feedBurst--; return now.AddMilliseconds(rnd.Next(50, 520)); }
            double r = rnd.NextDouble(), l = rnd.NextDouble();
            double gap = r < 0.5 ? 1.2 + rnd.NextDouble() * 3.5 : r < 0.85 ? 5 + rnd.NextDouble() * 10 : 15 + rnd.NextDouble() * 25;
            feedBurst = l < 0.3 ? 0 : l < 0.65 ? rnd.Next(1, 5) : rnd.Next(5, 20);
            return now.AddSeconds(gap);
        }

        DateTime NextStreamTime(DateTime now)
        {
            if (streamBurst > 0) { streamBurst--; return now.AddMilliseconds(rnd.Next(30, 260)); }
            double r = rnd.NextDouble();
            double gap = r < 0.6 ? 0.6 + rnd.NextDouble() * 2.5 : r < 0.9 ? 3 + rnd.NextDouble() * 8 : 12 + rnd.NextDouble() * 20;
            streamBurst = rnd.Next(2, 30);
            return now.AddSeconds(gap);
        }

        void AddFeed(string s) { Feed.Add(s); while (Feed.Count > 40) Feed.RemoveAt(0); }

        void AddStream(string line = null)
        {
            Stream.Add(line ?? Ambient());
            while (Stream.Count > 60) Stream.RemoveAt(0);
        }

        // ------------------------------------------------------------------ charging

        void StepCharging(DateTime now, float dt)
        {
            // cars on a charge point
            foreach (Car m in Cars)
            {
                if (m.State != 2) continue;
                Station s = Stations[m.Station];
                if (s.Fault) { LeaveStation(m, s, false, now); continue; }
                m.Soc = Math.Min(100f, m.Soc + m.Kw * 0.04f * dt);
                m.Kwh = (m.Soc - m.StartSoc) * 0.6f;
                if (m.Soc >= 85f) LeaveStation(m, s, true, now);
            }
            // a few cars at a time look for a charge point if they are low
            int n = Cars.Length, step = Math.Max(1, n / 20);
            for (int k = 0; k < step; k++)
            {
                Car m = Cars[planCursor++ % n];
                if (m.State != 0 || m.Van || m.Soc > 24f || Stations.Length == 0) continue;
                int best = -1; float bd = float.MaxValue;
                for (int i = 0; i < Stations.Length; i++)
                {
                    Station s = Stations[i];
                    if (s.Fault || s.Free <= 0) continue;
                    float dx = s.C.X - m.X, dy = s.C.Y - m.Y, d = dx * dx + dy * dy;
                    if (d < bd) { bd = d; best = i; }
                }
                if (best < 0) continue;
                List<int> path = G.Path(m.B, Stations[best].Node, 1);
                if (path == null) continue;
                m.Path = path; m.PathI = 0; m.State = 1; m.Station = best; m.Arrived = false;
                Stations[best].Reserved++;
            }
            // arrivals
            foreach (Car m in Cars)
            {
                if (m.State != 1) continue;
                Station s = Stations[m.Station];
                if (s.Fault) { s.Reserved = Math.Max(0, s.Reserved - 1); m.State = 0; m.Path = null; m.Station = -1; m.Frozen = false; SetSegment(m, m.A, m.B, true); continue; }
                if (!m.Arrived) continue;
                s.Reserved = Math.Max(0, s.Reserved - 1);
                m.State = 2; m.Frozen = true; m.Path = null;
                m.Kw = Math.Min(s.Kw, m.Fac > 1.05f ? 150f : 50f); m.StartSoc = m.Soc; m.SessionStart = now;
                s.Active.Add(m);
                m.X = s.C.X + ((float)rnd.NextDouble() - 0.5f) * 5f; m.Y = s.C.Y + ((float)rnd.NextDouble() - 0.5f) * 5f;
                string line = "[OCPP] -> StartTransaction " + s.Id + " idTag RFID-" + rnd.Next(0x100000, 0xFFFFFF).ToString("X6") + " accepted";
                AddStream(line);
                if (rnd.Next(3) == 0) AddFeed(line);
            }
        }

        void LeaveStation(Car m, Station s, bool done, DateTime now)
        {
            s.Active.Remove(m);
            m.State = 0; m.Station = -1; m.Frozen = false; m.Arrived = false; m.Path = null; m.Flash = 12;
            SetSegment(m, m.A, m.B, true);
            m.T = m.Len * 0.99f; Place(m);
            if (!done) return;
            SessionsToday++; EnergyToday += m.Kwh;
            double mins = (now - m.SessionStart).TotalSeconds / 60.0 * 12.0;
            Sessions.Insert(0, now.ToLocalTime().ToString("HH:mm:ss") + "  " + s.Id + "  " + m.Kwh.ToString("0.0", CultureInfo.InvariantCulture) + " KWH  " + ((int)mins) + " MIN  CHF " + (m.Kwh * 0.4f).ToString("0.00", CultureInfo.InvariantCulture));
            while (Sessions.Count > 14) Sessions.RemoveAt(Sessions.Count - 1);
            AddStream("[OCPP] <- StopTransaction " + s.Id + " " + m.Kwh.ToString("0.0", CultureInfo.InvariantCulture) + " kWh");
        }

        // ------------------------------------------------------------------ faults and the crew

        void StepIncident(DateTime now)
        {
            if (Cur == null)
            {
                if (now >= nextIncident && !NewIncident(now)) nextIncident = now.AddSeconds(2);
                return;
            }
            Incident inc = Cur;
            double el = (now - inc.StageStart).TotalSeconds;
            if (inc.Stage == 0 && el >= StageSecs[0])
            {
                inc.Stage = 1; inc.StageStart = now;
                AddFeed("[GRID] " + inc.Label + " FAULT LOCATED " + inc.Place + ". DISPATCHING CREW");
            }
            else if (inc.Stage == 1 && el >= StageSecs[1])
            {
                Dispatch(inc);
                inc.Stage = 2; inc.StageStart = now;
            }
            else if (inc.Stage == 2)
            {
                StepAttempts(inc, now);
                if (inc.Stage != 2) return;   // it was dealt with remotely
                bool all = true;
                foreach (Car a in inc.Crew) if (!a.Arrived) all = false;
                if (all || el > 300)
                {
                    inc.Stage = 3; inc.StageStart = now;
                    foreach (Car a in inc.Crew) { a.Arrived = true; a.Frozen = true; AddFeed("[CREW] VAN " + a.Id + " ON SITE. REPAIRING " + inc.Label); }
                }
            }
            else if (inc.Stage == 3)
            {
                inc.Pct = (float)Math.Min(1.0, el / StageSecs[3]);
                if (el >= StageSecs[3]) Finish(inc, now, false);
            }
            else if (inc.Stage == 4 && el >= StageSecs[4])
            {
                Cur = null;
                nextIncident = now.AddSeconds(rnd.Next(45, 100));   // a long quiet spell on the overview
            }
        }

        // the fault is fixed, by the crew or remotely before it arrives
        void Finish(Incident inc, DateTime now, bool remote)
        {
            inc.Stage = 4; inc.StageStart = now; inc.Pct = 1f; inc.Remote = remote;
            Restore(inc);
            foreach (Car a in inc.Crew) { a.Frozen = false; a.Arrived = false; a.Path = null; a.Flash = 20; SetSegment(a, a.A, a.B, true); }
            AddFeed(remote ? "[OK] " + inc.Label + " RESTORED REMOTELY. CREW RECALLED" : "[OK] " + inc.Label + " RESTORED. CREW RETURNING");
            Resolved++;
            History.Insert(0, DateTime.Now.ToString("HH:mm:ss") + "  " + inc.Label + (remote ? "  RESTORED REMOTELY" : "  RESTORED"));
            while (History.Count > 14) History.RemoveAt(History.Count - 1);
        }

        // ------------------------------------------------------------------ trying other things while they are on their way

        // seconds until the first one is on scene
        public double FirstEtaSecs(Incident inc)
        {
            double best = double.MaxValue;
            foreach (Car a in inc.Crew)
            {
                if (a.Arrived) return 0;
                best = Math.Min(best, RemainingMetres(a) / (Math.Max(a.Spd, 1f) * TS));
            }
            return best;
        }

        public string FirstEta(Incident inc)
        {
            double s = FirstEtaSecs(inc);
            if (s == double.MaxValue) return "--:--";
            int n = (int)s;
            return (n / 60).ToString("00") + ":" + (n % 60).ToString("00");
        }

        void StepAttempts(Incident inc, DateTime now)
        {
            if (inc.Attempts.Count == 0)
            {
                List<string> pool = new List<string>(AttemptTexts[inc.SubjKind]);
                int n = Math.Min(pool.Count, 8);
                for (int i = 0; i < n; i++)
                {
                    int k = rnd.Next(pool.Count);
                    Attempt a = new Attempt();
                    a.Text = pool[k]; pool.RemoveAt(k);
                    a.Secs = 7 + rnd.NextDouble() * 7;
                    a.Chance = 0.07f + (float)rnd.NextDouble() * 0.06f;
                    inc.Attempts.Add(a);
                }
            }
            if (inc.AttemptNo >= inc.Attempts.Count) return;
            Attempt cur = inc.Attempts[inc.AttemptNo];
            if (cur.State == 0)
            {
                if (FirstEtaSecs(inc) < 14) return;   // nearly there: no point starting another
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

        void Restore(Incident inc)
        {
            if (inc.SubjKind == 0) Stations[inc.SubjIdx].Fault = false;
            else if (inc.SubjKind == 3) Trains[inc.SubjIdx].Frozen = false;
        }

        bool NewIncident(DateTime now)
        {
            for (int tries = 0; tries < 40; tries++)
            {
                int roll = rnd.Next(100);
                int kind = roll < 55 ? 0 : roll < 72 ? 1 : roll < 87 ? 3 : 2;
                int idx; float x, y; string label, impact;
                string[] kinds;
                if (kind == 0)
                {
                    if (Stations.Length == 0) continue;
                    idx = rnd.Next(Stations.Length);
                    Station s = Stations[idx];
                    if (s.Fault) continue;
                    x = s.C.X; y = s.C.Y; label = "CHARGE POINT " + s.Id; kinds = StationFaults;
                    impact = "OUT OF SERVICE, " + s.C.Cap + " CONNECTORS";
                }
                else if (kind == 1)
                {
                    if (City.Substations.Count == 0) continue;
                    idx = rnd.Next(City.Substations.Count);
                    x = City.Substations[idx].X; y = City.Substations[idx].Y;
                    label = "SUBSTATION " + (City.Substations[idx].Name.Length > 0 ? City.Substations[idx].Name.ToUpperInvariant() : Code + "-" + (idx + 1).ToString("00"));
                    kinds = SubFaults; impact = "LOAD SHED " + rnd.Next(8, 60) + " MW";
                }
                else if (kind == 3)
                {
                    if (Trains.Length == 0) continue;
                    idx = rnd.Next(Trains.Length);
                    Train t = Trains[idx];
                    if (t.Frozen) continue;
                    x = t.X; y = t.Y; label = (t.Kind == 1 ? "TRAM " : "TRAIN ") + t.Id; kinds = TrainFaults;
                    impact = rnd.Next(120, 1400) + " PASSENGERS ON BOARD";
                }
                else
                {
                    idx = -1;
                    for (int i = 0; i < City.Plants.Count; i++) if (!City.Plants[i].Outside && rnd.Next(2) == 0) { idx = i; break; }
                    if (idx < 0) continue;
                    x = City.Plants[idx].X; y = City.Plants[idx].Y;
                    label = "PLANT " + (City.Plants[idx].Name.Length > 0 ? City.Plants[idx].Name.ToUpperInvariant() : City.Plants[idx].Source.ToUpperInvariant());
                    kinds = PlantFaults; impact = "OUTPUT DOWN " + (int)(PlantOut[idx] * 0.7f) + " MW";
                }
                // well inside the view, so the zoomed picture has map all round it
                if (Math.Abs(x) > City.HalfW * 0.7f || Math.Abs(y) > City.HalfH * 0.7f) continue;
                Incident inc = new Incident();
                inc.SubjKind = kind; inc.SubjIdx = idx; inc.X = x; inc.Y = y;
                inc.Stage = 0; inc.StageStart = now;
                inc.Kind = kinds[rnd.Next(kinds.Length)];
                inc.Label = label; inc.Impact = impact;
                int node = G.Nearest(x, y, 1);
                string street = node >= 0 ? G.StreetAt(node) : "";
                inc.Place = (street.Length > 0 ? "ON " + street + ", " : "NEAR ") + City.NearestPlace(x, y);
                if (kind == 0) { Station s = Stations[idx]; s.Fault = true; }
                else if (kind == 3) { Trains[idx].Frozen = true; }
                Cur = inc;
                ChooseCrew(inc);
                AddFeed("[FAULT] " + inc.Label + ": " + inc.Kind);
                AddFeed("[GRID] " + inc.Impact + " " + inc.Place);
                return true;
            }
            return false;
        }

        // The service vans are on patrol all over the city. The nearest free ones are sent; they can be anywhere,
        // so a far one has to cross the map to get there.
        void ChooseCrew(Incident inc)
        {
            List<Car> cand = new List<Car>();
            foreach (Car m in Cars) if (m.Van && !m.Frozen && m.Path == null) cand.Add(m);
            float tx = inc.X, ty = inc.Y;
            cand.Sort(delegate (Car a, Car b)
            {
                return ((a.X - tx) * (a.X - tx) + (a.Y - ty) * (a.Y - ty)).CompareTo((b.X - tx) * (b.X - tx) + (b.Y - ty) * (b.Y - ty));
            });
            int roll = rnd.Next(100);
            int want = roll < 65 ? 1 : 2;
            for (int i = 0; i < cand.Count && inc.Crew.Count < want; i++)
            {
                cand[i].Flash = 30;
                inc.Crew.Add(cand[i]);
                float dx = cand[i].X - tx, dy = cand[i].Y - ty;
                AddFeed("[CREW] VAN " + cand[i].Id + " IS " + ((float)Math.Sqrt(dx * dx + dy * dy) / 1000f).ToString("0.0", CultureInfo.InvariantCulture) + " KM FROM " + inc.Label);
            }
        }

        public float RemainingMetres(Car a)
        {
            float rem = Math.Max(0f, a.Len - a.T);
            if (a.Path != null)
                for (int i = a.PathI; i + 1 < a.Path.Count; i++)
                {
                    float dx = G.NX[a.Path[i + 1]] - G.NX[a.Path[i]], dy = G.NY[a.Path[i + 1]] - G.NY[a.Path[i]];
                    rem += (float)Math.Sqrt(dx * dx + dy * dy);
                }
            return rem;
        }

        public string Eta(Car a)
        {
            float v = Math.Max(a.Spd, 1f) * TS;
            double secs = RemainingMetres(a) / v;
            int s = (int)Math.Max(0, secs);
            return (s / 60).ToString("00") + ":" + (s % 60).ToString("00");
        }

        void Dispatch(Incident inc)
        {
            int target = G.Nearest(inc.X, inc.Y, 1);
            foreach (Car a in inc.Crew.ToArray())
            {
                List<int> path = G.Path(a.B, target, 1);
                if (path == null) { inc.Crew.Remove(a); continue; }
                a.Path = path; a.PathI = 0; a.Arrived = false; a.Frozen = false; a.Wait = 0f;
                a.Spd = 12f + (float)rnd.NextDouble() * 4f;   // a service van at a brisk pace
                a.Spd = Math.Max(a.Spd, (Math.Max(0f, a.Len - a.T) + G.PathLength(path)) / (130f * TS));   // from the far side of the map it is faster, but still takes a while
                AddFeed("[CREW] VAN " + a.Id + " DISPATCHED TO " + inc.Label + " " + inc.Place + ". ETA " + Eta(a));
            }
            if (inc.Crew.Count == 0) AddFeed("[WARN] NO CREW IN RANGE. " + inc.Label + " ESCALATED");
        }

        // ------------------------------------------------------------------ what the system says

        string Cp() { return Stations.Length > 0 ? Stations[rnd.Next(Stations.Length)].Id : Code + "-" + rnd.Next(1000, 9999); }
        string PlantName()
        {
            if (City.Plants.Count == 0) return "PLANT " + rnd.Next(1, 9);
            Plant p = City.Plants[rnd.Next(City.Plants.Count)];
            return p.Name.Length > 0 ? p.Name.ToUpperInvariant() : p.Source.ToUpperInvariant() + " PLANT";
        }
        static string Kwh(Random r) { return (r.Next(30, 780) / 10.0).ToString("0.0", CultureInfo.InvariantCulture); }

        string Ambient()
        {
            switch (rnd.Next(24))
            {
                case 0: return "[OCPP] <- BootNotification " + Cp();
                case 1: case 2: return "[OCPP] <- Heartbeat " + Cp();
                case 3: return "[OCPP] -> StartTransaction accepted idTag RFID-" + rnd.Next(0x100000, 0xFFFFFF).ToString("X6");
                case 4: case 5: return "[OCPP] <- MeterValues " + Cp() + " " + rnd.Next(7, 150) + " kW";
                case 6: return "[OCPP] <- StopTransaction " + Cp() + " " + Kwh(rnd) + " kWh";
                case 7: return "[CPMS] SESSION " + rnd.Next(100000, 999999) + " STOPPED " + Kwh(rnd) + " KWH DELIVERED";
                case 8: return "[CPMS] FIRMWARE 2." + rnd.Next(1, 9) + "." + rnd.Next(0, 9) + " INSTALLED ON " + Cp();
                case 9: return "[CPMS] LOAD BALANCING: SITE " + City.NearestPlace((float)(rnd.NextDouble() - 0.5) * City.HalfW, (float)(rnd.NextDouble() - 0.5) * City.HalfH) + " LIMITED TO " + rnd.Next(2, 9) * 100 + "A";
                case 10: return "[GRID] FREQUENCY " + Frequency.ToString("0.000", CultureInfo.InvariantCulture) + " HZ, WITHIN BAND";
                case 11: return "[GRID] GENERATION " + (int)GenMw + " MW, LOAD " + (int)LoadMw + " MW";
                case 12: return "[GRID] " + PlantName() + " OUTPUT " + rnd.Next(20, 400) + " MW";
                case 13: return "[GRID] EV CHARGING LOAD " + ((int)(ChargeKw / 1000.0 * 10) / 10.0).ToString("0.0", CultureInfo.InvariantCulture) + " MW";
                case 14: return "[GRID] IMPORT FROM " + new[] { "FR", "DE", "IT", "AT" }[rnd.Next(4)] + " " + rnd.Next(80, 900) + " MW";
                case 15: return "[GRID] SUBSTATION LOAD " + rnd.Next(30, 92) + "%, WITHIN LIMITS";
                case 16: return "[RAIL] " + (Trains.Length > 0 ? Trains[rnd.Next(Trains.Length)].Id : "S1") + " ON TIME, " + rnd.Next(120, 900) + " PASSENGERS";
                case 17: return "[RAIL] " + (Trains.Length > 0 ? Trains[rnd.Next(Trains.Length)].Id : "S1") + " TRACTION POWER " + rnd.Next(1, 9) + "." + rnd.Next(0, 9) + " MW";
                case 18: return "[RAIL] CATENARY VOLTAGE " + (15.0 + rnd.Next(-3, 4) / 10.0).ToString("0.0", CultureInfo.InvariantCulture) + " KV";
                case 19: return "[OK] METER DATA: " + rnd.Next(1000, 9000) + " READINGS COLLECTED";
                case 20: return "[OK] SMART CHARGING SCHEDULES UPDATED: " + rnd.Next(100, 900);
                case 21: return "[WARN] " + new[] { "REACTIVE POWER HIGH", "CHARGE POINT OFFLINE, RETRYING", "FORECAST DEVIATION 4%", "PEAK LOAD APPROACHING" }[rnd.Next(4)];
                case 22: return "[OCPP] <- StatusNotification " + Cp() + " Available";
                default: return "[OK] FIRMWARE FLEET AC-22KW: " + rnd.Next(80, 400) + " CHARGE POINTS UPDATED";
            }
        }
    }
}
