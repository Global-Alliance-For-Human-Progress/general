// The watch: every house, car and phone in the city is a device the Machine tracks. Cars drive and people
// walk along the real streets; the Machine marks some as relevant, picks out a threat, sends assets (cars)
// across the street network to it, and neutralises it. All of it is made up; the map is real.
using System;
using System.Collections.Generic;
using System.Globalization;

namespace HackerLock
{
    // A car or a person on its way along the streets.
    class Mover
    {
        public int Kind;          // 1 car, 2 person
        public int Id;
        public int Cat;           // 0 irrelevant, 1 relevant, 2 threat, 3 asset
        public int A, B;          // the street segment it is on, from node A to node B
        public float T, Len, Spd, Fac;
        public float Cur, Wait;    // the speed it is doing now (it speeds up and slows down), and how long it stands still (junctions, pauses)
        public float X, Y, Dx = 1f, Dy;
        public bool Frozen, Arrived;
        public readonly float[] Tx = new float[60], Ty = new float[60];   // where it has been (a point every second or so)
        public int Tn, Th;
        public float TrailT;
        public int Flash;
        public float Stuck;       // how long it has been held up by other cars (after a while it edges through)
        public List<int> Path;    // an asset's route: the nodes after the one it is heading for now
        public int PathI;
    }

    class Incident
    {
        public int Stage;         // 0 locking on, 1 calculating response, 2 assets en route, 3 neutralising, 4 neutralised
        public DateTime StageStart, Started;
        public string Kind, Place, Label;
        public double Conf;
        public bool Recruit;
        public float Pct;
        public int SubjKind, SubjIdx;
        public float X, Y;
        public readonly List<Mover> Agents = new List<Mover>();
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

    class Ring { public float X, Y; public DateTime Start; public int Tone; }

    class Mark { public int Kind, Idx, Score; public DateTime Until, Since, LastSight, TrackUntil; public string Where = ""; }

    // a camera: the ones OpenStreetMap knows of and the many more the Machine has tapped into (shops, junctions, cash machines)
    class Cam { public float X, Y, TX, TY; public int Id; public DateTime Flash; public int FlashKind; }   // flash: 0 scanning, 1 sighting

    class Sighting { public DateTime At; public int CamId; public string Subject, Where; public double Match; }

    // a search for one number: the Machine sweeps the cameras until a face or a phone matches
    class SearchOp
    {
        public int Kind, Idx;
        public readonly List<int> Order = new List<int>();
        public int Step;
        public DateTime Next;
        public string Label;
    }

    class Watch
    {
        public const float TS = 1.0f;  // the city runs in real time
        public static readonly string[] StageText = { "LOCKING ON", "CALCULATING RESPONSE", "ASSETS EN ROUTE", "NEUTRALIZING", "NEUTRALIZED" };
        public static readonly double[] StageSecs = { 6.0, 6.0, 0, 14.0, 6.0 };
        static readonly string[] HomeThreats = { "HOSTAGE SITUATION", "ARMS DEAL", "BOMB THREAT", "DOMESTIC VIOLENCE", "CONTRACT KILLING PLOT", "TERRORIST CELL ACTIVE" };
        static readonly string[] CarThreats = { "KIDNAPPING IN PROGRESS", "ARMED ROBBERY PLANNED", "ARMS DEAL", "ASSASSINATION ATTEMPT", "FLEEING VIOLENT CRIME" };
        static readonly string[] PedThreats = { "VIOLENT CRIME IN PROGRESS", "ASSASSINATION ATTEMPT", "TERRORIST CELL ACTIVE", "CONTRACT KILLING PLOT", "HOSTAGE SITUATION" };
        static readonly string[][] AttemptTexts = {
            new string[] { "CALLING THE OCCUPANT BY PHONE", "SENDING A WARNING TO THE OCCUPANT'S PHONE", "CALLING A NEIGHBOUR TO CHECK", "ALERTING LOCAL POLICE OFFICERS", "ASKING A PASSER-BY TO KNOCK AT THE DOOR", "SENDING A PATROL CAR TO DRIVE PAST", "CALLING A FAMILY MEMBER", "CALLING THE OCCUPANT'S EMPLOYER" },
            new string[] { "CALLING THE DRIVER", "ALERTING A POLICE PATROL NEARBY", "SENDING THE PLATE TO LOCAL POLICE", "CALLING THE OWNER'S PHONE", "ASKING TRAFFIC POLICE TO STOP THE VEHICLE", "CALLING A PASSENGER", "SENDING A WARNING TO THE DRIVER'S PHONE" },
            new string[] { "CALLING THE SUBJECT'S PHONE", "SENDING A TEXT MESSAGE WARNING", "DIRECTING A LOCAL PATROL TO THE SUBJECT", "ASKING A BYSTANDER NEARBY TO INTERVENE", "CALLING THE SUBJECT'S CONTACT", "ALERTING THE NEAREST SECURITY GUARD", "CALLING THE SUBJECT'S FAMILY" }
        };
        static readonly float[] CarSpeed = { 24f, 16f, 13f, 11f, 8f, 5f, 3f };

        public readonly City City;
        public readonly RoadGraph G;
        readonly Random rnd = new Random(Guid.NewGuid().GetHashCode());

        public Mover[] Cars, Peds;
        public int[] HouseB;          // the buildings that carry a device
        public byte[] HCat;           // their status
        public readonly List<Mark> Marks = new List<Mark>();
        public readonly List<Cam> Cams = new List<Cam>();
        public readonly List<Sighting> Sightings = new List<Sighting>();
        public SearchOp Search;
        DateTime nextSearch, nextSight;
        DateTime incLastSight;
        public readonly List<Ring> Rings = new List<Ring>();
        public readonly List<string> Feed = new List<string>();
        public readonly List<string> Stream = new List<string>();
        public readonly List<string> History = new List<string>();
        public readonly List<float> PingHist = new List<float>();
        public Incident Cur;
        public Follow Sub;                                        // the person being followed now
        public readonly List<string> SubHistory = new List<string>();
        public int Followed;

        // start following a made up person through their day; false if no good day could be found
        public bool StartFollow()
        {
            if (Sub != null) return true;
            Sub = Follow.Create(this, rnd);
            if (Sub != null) Followed++;
            return Sub != null;
        }
        public bool Manual;   // the world watch decides when a threat comes up here

        // a threat in the home town, started by the world watch
        public bool StartIncident() { return NewIncident(DateTime.UtcNow); }
        public long Analyzed;
        public int Resolved, NumbersToday;
        public double PingsPerSec;

        readonly Dictionary<long, int> houseGrid = new Dictionary<long, int>();
        static long Cell(float x, float y) { return ((long)Math.Floor(x / 150f) << 32) ^ (uint)(int)Math.Floor(y / 150f); }

        // how many homes there are round a place (within about 225 m)
        public int Density(float x, float y)
        {
            int n = 0;
            for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                {
                    int c;
                    if (houseGrid.TryGetValue(Cell(x + dx * 150f, y + dy * 150f), out c)) n += c;
                }
            return n;
        }

        DateTime last, nextMark, nextIncident, nextLine, nextRing, nextStream, nextSecond;
        bool tickedOnce;

        public Watch(City city)
        {
            City = city;
            G = new RoadGraph(city);
            List<int> hb = new List<int>();
            for (int i = 0; i < city.Buildings.Count; i++) if (city.Buildings[i].Kind <= 2) hb.Add(i);
            HouseB = hb.ToArray();
            HCat = new byte[HouseB.Length];
            MakeSignals();
            foreach (int bi in HouseB)
            {
                long key = Cell(city.Buildings[bi].Cx, city.Buildings[bi].Cy);
                int n; houseGrid.TryGetValue(key, out n); houseGrid[key] = n + 1;
            }

            float carKm = 0f;
            foreach (Poly r in city.Roads)
                if (r.Kind <= 5)
                    for (int i = 1; i < r.X.Length; i++) carKm += (float)Math.Sqrt((r.X[i] - r.X[i - 1]) * (r.X[i] - r.X[i - 1]) + (r.Y[i] - r.Y[i - 1]) * (r.Y[i] - r.Y[i - 1]));
            carKm /= 1000f;
            int nCars = (int)Math.Max(250, Math.Min(700, HouseB.Length / 15));
            int nPeds = (int)Math.Max(500, Math.Min(1900, HouseB.Length / 6));
            Cars = new Mover[nCars]; Peds = new Mover[nPeds];
            for (int i = 0; i < nCars; i++) Cars[i] = NewMover(1);
            // the Machine's assets: cars on patrol all over the city
            int nAssets = Math.Max(12, nCars / 28);
            for (int i = 0; i < nPeds; i++) Peds[i] = NewMover(2);

            int camId = 1;
            foreach (float[] cm in city.Cams) { Cam c0 = new Cam(); c0.X = cm[0]; c0.Y = cm[1]; c0.Id = camId++; Cams.Add(c0); }
            int camTarget = Math.Max(40, Math.Min(400, HouseB.Length / 40));
            for (int tries = 0; tries < 30000 && Cams.Count < camTarget; tries++)
            {
                int nd = G.CarNodes[rnd.Next(G.CarNodes.Count)];
                if (G.Adj[nd].Count < 3) continue;
                float cx = G.NX[nd], cy = G.NY[nd];
                if (Density(cx, cy) < 30) continue;
                bool near = false;
                foreach (Cam o in Cams) if ((o.X - cx) * (o.X - cx) + (o.Y - cy) * (o.Y - cy) < 110f * 110f) { near = true; break; }
                if (near) continue;
                Cam c1 = new Cam(); c1.X = cx; c1.Y = cy; c1.Id = camId++; Cams.Add(c1);
            }

            DateTime now = DateTime.UtcNow;
            last = now; nextSearch = now.AddSeconds(14);
            nextMark = now.AddSeconds(1.5); nextIncident = now.AddSeconds(25); nextLine = now; nextRing = now; nextStream = now; nextSecond = now.AddSeconds(1);
            Analyzed = 4800000 + rnd.Next(0, 90000);
            Resolved = rnd.Next(30, 90); NumbersToday = rnd.Next(8, 40);
            List<Place> towns = new List<Place>();
            foreach (Place pl in city.Places) if (pl.Kind <= 2) towns.Add(pl);
            towns.Sort(delegate (Place a, Place b) { return (a.X * a.X + a.Y * a.Y).CompareTo(b.X * b.X + b.Y * b.Y); });
            int na = Math.Min(7, towns.Count);
            AreaName = new string[Math.Max(na, 1)]; AreaRisk = new float[Math.Max(na, 1)];
            for (int i = 0; i < AreaName.Length; i++) { AreaName[i] = i < na ? towns[i].Name.ToUpperInvariant() : city.Name.ToUpperInvariant(); AreaRisk[i] = 8f + (float)rnd.NextDouble() * 40f; }
            for (int i = 0; i < 12; i++) Feed.Add(Ambient());
            for (int i = 0; i < 60; i++) PingHist.Add((float)(DevicesTracked * 0.61 + rnd.NextDouble() * 400));
        }

        // every device the Machine knows: the houses, cars and phones, the cameras, and the others (wearables, tablets, TVs) that join and drop off all the time
        public int Others = 400;
        public int DevicesTracked { get { return HouseB.Length + Cars.Length + Peds.Length + City.Cams.Count + Others; } }

        // the Machine's forecast of violent events in the next hour, by area
        public string[] AreaName;
        public float[] AreaRisk;
        public int PredictedEvents { get { float t = 0f; foreach (float r in AreaRisk) t += r; return (int)(t / 45f); } }

        // ------------------------------------------------------------------ traffic signals

        public bool[] SignalNode;                // junctions with traffic lights
        public readonly List<int> SignalList = new List<int>();
        float[] sigOff;
        public double SigT;                      // the clock the signals run on
        public class HackedSig { public int GreenAxis; public DateTime Until; }
        public readonly Dictionary<int, HackedSig> HackedSignals = new Dictionary<int, HackedSig>();

        void MakeSignals()
        {
            int n = G.NX.Count;
            SignalNode = new bool[n]; sigOff = new float[n];
            for (int i = 0; i < n; i++)
            {
                if (G.Adj[i].Count < 3) continue;
                int big = 0;
                foreach (Edge e in G.Adj[i]) if ((e.Mode & 1) != 0 && e.Cls <= 3) big++;
                if (big < 2) continue;
                SignalNode[i] = true; sigOff[i] = (float)(rnd.NextDouble() * 44.0);
                SignalList.Add(i);
            }
        }

        // 0 green, 1 yellow, 2 red for traffic on an axis (0 along east-west, 1 along north-south)
        public int SignalState(int node, int axis)
        {
            HackedSig h;
            if (HackedSignals.Count > 0 && HackedSignals.TryGetValue(node, out h) && DateTime.UtcNow < h.Until) return axis == h.GreenAxis ? 0 : 2;
            double t = (SigT + sigOff[node] + (axis == 0 ? 0.0 : 22.0)) % 44.0;
            return t < 18.0 ? 0 : t < 21.0 ? 1 : 2;
        }

        public bool IsHacked(int node)
        {
            HackedSig h;
            return HackedSignals.TryGetValue(node, out h) && DateTime.UtcNow < h.Until;
        }

        // take over a signal: green for one axis and red for the other until a moment from now
        public void HackSignal(int node, int greenAxis, double secs)
        {
            HackedSig h;
            if (!HackedSignals.TryGetValue(node, out h)) { h = new HackedSig(); HackedSignals[node] = h; }
            h.GreenAxis = greenAxis; h.Until = DateTime.UtcNow.AddSeconds(secs);
        }

        // ------------------------------------------------------------------ traffic: cars keep their distance and give way

        readonly Dictionary<long, List<Mover>> carGrid = new Dictionary<long, List<Mover>>();
        readonly List<List<Mover>> gridPool = new List<List<Mover>>();
        static readonly bool NoAvoid = Environment.GetEnvironmentVariable("HL_NOAVOID") != null;   // test only
        public readonly List<Mover> Extra = new List<Mover>();   // the followed person's car and the assets' cars, while they are on the road

        static long TCell(float x, float y) { return ((long)Math.Floor(x / 20f) << 32) ^ (uint)(int)Math.Floor(y / 20f); }

        void BuildCarGrid()
        {
            foreach (List<Mover> l in carGrid.Values) { l.Clear(); gridPool.Add(l); }
            carGrid.Clear();
            for (int i = 0; i < Cars.Length + Extra.Count; i++)
            {
                Mover m = i < Cars.Length ? Cars[i] : Extra[i - Cars.Length];
                if (m == null) continue;
                long key = TCell(m.X, m.Y);
                List<Mover> l;
                if (!carGrid.TryGetValue(key, out l))
                {
                    if (gridPool.Count > 0) { l = gridPool[gridPool.Count - 1]; gridPool.RemoveAt(gridPool.Count - 1); } else l = new List<Mover>();
                    carGrid[key] = l;
                }
                l.Add(m);
            }
        }

        // test only: how many pairs of cars are on top of each other (closer than 3.5 m, not in opposite lanes)
        public string OverlapInfo = "";
        public int Overlaps()
        {
            int n = 0; OverlapInfo = "";
            foreach (List<Mover> l in carGrid.Values)
                for (int i = 0; i < l.Count; i++)
                    for (int j = i + 1; j < l.Count; j++)
                    {
                        float dx = l[i].X - l[j].X, dy = l[i].Y - l[j].Y;
                        if (dx * dx + dy * dy < 3.5f * 3.5f && l[i].Dx * l[j].Dx + l[i].Dy * l[j].Dy > -0.7f) { n++; if (n <= 6) OverlapInfo += string.Format("d={0:0.0} A(id{1} cur{2:0.0} wait{3:0.0} stuck{4:0.0} T{5:0}/{6:0} path{7} fro{8}) B(id{9} cur{10:0.0} wait{11:0.0} stuck{12:0.0} T{13:0}/{14:0} path{15} fro{16}) same{17:0.00}\r\n", Math.Sqrt(dx * dx + dy * dy), l[i].Id, l[i].Cur, l[i].Wait, l[i].Stuck, l[i].T, l[i].Len, l[i].Path != null, l[i].Frozen, l[j].Id, l[j].Cur, l[j].Wait, l[j].Stuck, l[j].T, l[j].Len, l[j].Path != null, l[j].Frozen, l[i].Dx * l[j].Dx + l[i].Dy * l[j].Dy); }
                    }
            return n;
        }

        // the fastest a car at a place, heading a way, may go: it stays behind the car in front and gives way
        // at a crossing to the car that has the right of way (the lower number). A very large number means free road.
        public float SpeedLimit(Mover me, float x, float y, float dx, float dy)
        {
            float limit = 1000f;
            if (NoAvoid) return limit;
            for (int ox = -1; ox <= 1; ox++)
                for (int oy = -1; oy <= 1; oy++)
                {
                    List<Mover> l;
                    if (!carGrid.TryGetValue(TCell(x + ox * 20f, y + oy * 20f), out l)) continue;
                    foreach (Mover o in l)
                    {
                        if (o == me) continue;
                        float vx = o.X - x, vy = o.Y - y;
                        float d2 = vx * vx + vy * vy;
                        if (d2 > 18f * 18f || d2 < 0.0001f) continue;
                        float d = (float)Math.Sqrt(d2);
                        float fwd = d < 0.6f ? (o.Id < me.Id ? 1f : -1f) : (vx * dx + vy * dy) / d;
                        float lateral = Math.Abs(vx * dy - vy * dx);
                        float same = o.Dx * dx + o.Dy * dy;
                        if (same > 0.7f)
                        {
                            if (fwd < 0.45f) continue;
                            // the same way: keep a gap
                            if (lateral < 3.2f) { if (d < 7f) limit = 0f; else limit = Math.Min(limit, o.Cur + (d - 7f) * 0.6f); }
                        }
                        else if (same > -0.7f)
                        {
                            // crossing: the car with the lower number goes first
                            if (fwd > 0.1f && d < 10f && o.Id < me.Id && o.Cur > 0.5f) limit = 0f;
                        }
                    }
                }
            return limit;
        }

        // ------------------------------------------------------------------ movers

        Mover NewMover(int kind)
        {
            Mover m = new Mover();
            m.Kind = kind;
            m.Id = rnd.Next(1000, 9999);
            m.Fac = 0.8f + (float)rnd.NextDouble() * 0.4f;
            m.Cur = 0f;
            List<int> nodes = kind == 1 ? G.CarNodes : G.WalkNodes;
            int start = nodes[rnd.Next(nodes.Count)];
            if (rnd.Next(100) < 85)
            {
                // most of the people are where the houses are
                Poly bl = City.Buildings[HouseB[rnd.Next(HouseB.Length)]];
                int near = G.Nearest(bl.Cx, bl.Cy, kind == 1 ? (byte)1 : (byte)2);
                if (near >= 0) start = near;
            }
            int b = Pick(start, -1, kind == 1 ? (byte)1 : (byte)2);
            m.A = start; m.B = b < 0 ? start : b;
            SetSegment(m, start, m.B, true);
            m.T = (float)rnd.NextDouble() * m.Len;
            Place(m);
            return m;
        }

        // the next node to head for from a node, not going straight back unless there is no other way
        int Pick(int at, int from, byte mode)
        {
            List<Edge> adj = G.Adj[at];
            int count = 0;
            for (int i = 0; i < adj.Count; i++) if ((adj[i].Mode & mode) != 0 && adj[i].To != from) count++;
            if (count == 0)
            {
                for (int i = 0; i < adj.Count; i++) if ((adj[i].Mode & mode) != 0) return adj[i].To;
                return -1;
            }
            int pick = rnd.Next(count);
            for (int i = 0; i < adj.Count; i++)
                if ((adj[i].Mode & mode) != 0 && adj[i].To != from) { if (pick-- == 0) return adj[i].To; }
            return -1;
        }

        void SetSegment(Mover m, int a, int b, bool setSpeed)
        {
            m.A = a; m.B = b;
            float dx = G.NX[b] - G.NX[a], dy = G.NY[b] - G.NY[a];
            m.Len = (float)Math.Sqrt(dx * dx + dy * dy);
            if (m.Len > 0.01f) { m.Dx = dx / m.Len; m.Dy = dy / m.Len; }
            if (!setSpeed) return;
            byte cls = 4;
            foreach (Edge e in G.Adj[a]) if (e.To == b) { cls = e.Cls; break; }
            m.Spd = m.Kind == 1 ? CarSpeed[cls] * m.Fac : 1.25f * m.Fac;
        }

        void Place(Mover m)
        {
            float f = m.Len > 0.01f ? m.T / m.Len : 0f;
            m.X = G.NX[m.A] + (G.NX[m.B] - G.NX[m.A]) * f;
            m.Y = G.NY[m.A] + (G.NY[m.B] - G.NY[m.A]) * f;
        }

        void Move(Mover m, float dt)
        {
            if (m.Flash > 0) m.Flash--;
            if (m.Frozen) return;
            float ds = dt * TS;   // seconds of city time
            if (m.Wait > 0f) { m.Wait -= ds; m.Cur = 0f; return; }
            // cars slow down for a junction and speed up again; people keep their pace
            float target = m.Spd;
            if (m.Kind == 1 && m.Path == null)
            {
                float lim = SpeedLimit(m, m.X, m.Y, m.Dx, m.Dy);
                if (lim < 0.3f && target > 1f) { m.Stuck += ds; if (m.Stuck > 15f) { lim = 1000f; if (m.Stuck > 18f) m.Stuck = 0f; } }
                else m.Stuck = Math.Max(0f, m.Stuck - ds);
                target = Math.Min(target, lim);
            }
            if (m.Path == null && m.Kind == 1)
            {
                float rem0 = m.Len - m.T;
                if (SignalNode[m.B])
                {
                    // a traffic light: stop for red (and yellow, if it can still stop), go on green
                    int st = SignalState(m.B, Math.Abs(m.Dx) > Math.Abs(m.Dy) ? 0 : 1);
                    if (rem0 < 40f && (st == 2 || (st == 1 && rem0 > 8f))) target = Math.Min(target, Math.Max(0f, rem0 - 3.5f) * 0.9f);
                }
                else if (rem0 < 30f && G.Adj[m.B].Count >= 3) target *= 0.5f;
            }
            if (m.Cur < target) m.Cur = Math.Min(target, m.Cur + (m.Kind == 1 ? 2.2f : 1.5f) * ds);
            else m.Cur = Math.Max(target, m.Cur - 7f * ds);
            float d = m.Cur * ds;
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
                    int next = Pick(at, from, m.Kind == 1 ? (byte)1 : (byte)2);
                    if (next < 0) { m.Frozen = true; break; }
                    SetSegment(m, at, next, true);
                    m.T = 0f;
                    // stopped at a junction for a while (cars), a pause on the pavement (people)
                    
                    if (m.Kind == 2 && rnd.NextDouble() < 0.2) { m.Wait = 2f + (float)rnd.NextDouble() * 10f; m.Cur = 0f; break; }
                }
            }
            Place(m);
            m.TrailT += ds;
            if (m.TrailT >= 1.5f)
            {
                m.TrailT = 0f;
                m.Tx[m.Th] = m.X; m.Ty[m.Th] = m.Y; m.Th = (m.Th + 1) % 60; if (m.Tn < 60) m.Tn++;
            }
        }

        // ------------------------------------------------------------------ subjects (house 0, car 1, person 2)

        public void PosOf(int kind, int idx, out float x, out float y)
        {
            if (kind == 0) { Poly b = City.Buildings[HouseB[idx]]; x = b.Cx; y = b.Cy; }
            else { Mover m = kind == 1 ? Cars[idx] : Peds[idx]; x = m.X; y = m.Y; }
        }

        // where a car or person has been lately, oldest first
        public List<float[]> TrailOf(int kind, int idx)
        {
            List<float[]> pts = new List<float[]>();
            Mover m = kind == 1 ? Cars[idx] : Peds[idx];
            int start = m.Tn < 60 ? 0 : m.Th;
            for (int i = 0; i < m.Tn; i++) { int k = (start + i) % 60; pts.Add(new float[] { m.Tx[k], m.Ty[k] }); }
            pts.Add(new float[] { m.X, m.Y });
            return pts;
        }

        public int CatOf(int kind, int idx) { return kind == 0 ? HCat[idx] : (kind == 1 ? Cars[idx] : Peds[idx]).Cat; }

        public void SetCat(int kind, int idx, int cat)
        {
            if (kind == 0) HCat[idx] = (byte)cat;
            else { Mover m = kind == 1 ? Cars[idx] : Peds[idx]; m.Cat = cat; m.Flash = 30; }
        }

        public int IdOf(int kind, int idx)
        {
            if (kind == 0) return 1000 + (int)(((long)idx * 7919L + 13L) % 9000L);
            return (kind == 1 ? Cars[idx] : Peds[idx]).Id;
        }

        public string LabelOf(int kind, int idx) { return (kind == 0 ? "HOME " : kind == 1 ? "VEHICLE " : "PHONE ") + IdOf(kind, idx); }

        // ------------------------------------------------------------------ one step

        public void Tick()
        {
            DateTime now = DateTime.UtcNow;
            float dt = (float)Math.Min(0.1, (now - last).TotalSeconds);
            if (tickedOnce && dt < 0.012f) return;
            tickedOnce = true;
            last = now;

            SigT = (now - Globe.T0).TotalSeconds;
            BuildCarGrid();
            foreach (Mover m in Cars) Move(m, dt);
            foreach (Mover m in Peds) Move(m, dt);
            Analyzed += rnd.Next(300, 1800);

            for (int i = Rings.Count - 1; i >= 0; i--) if ((now - Rings[i].Start).TotalSeconds > 1.5) Rings.RemoveAt(i);
            StepMarks(now);
            StepCameras(now);
            StepIncident(now);
            if (Sub != null)
            {
                Sub.Step(now, dt);
                if (Sub.Done && (now - Sub.DoneAt).TotalSeconds > 3.0)
                {
                    SubHistory.Insert(0, DateTime.Now.ToString("HH:mm:ss") + "  " + Sub.Label + "  " + Sub.Job + ", " + Sub.Age + "   HOME > VEHICLE > " + Sub.DestName + "   " + (int)(now - Sub.Started).TotalSeconds + " S, " + Sub.Seen + " CAMERAS");
                    while (SubHistory.Count > 12) SubHistory.RemoveAt(SubHistory.Count - 1);
                    Sub = null; Extra.Clear();
                }
            }
            if (now >= nextRing && Rings.Count < 8) { AddRing(now); nextRing = now.AddMilliseconds(500 + rnd.Next(1100)); }
            if (now >= nextLine) { AddFeed(Ambient()); nextLine = NextFeedTime(now); }
            if (now >= nextStream) { AddStream(); nextStream = NextStreamTime(now); }
            if (now >= nextSecond)
            {
                nextSecond = now.AddSeconds(1);
                PingsPerSec = DevicesTracked * (0.55 + rnd.NextDouble() * 0.12) + Math.Sin(now.Ticks * 1e-8) * 300;
                PingHist.Add((float)PingsPerSec);
                Others = Math.Max(0, Math.Min(2500, Others + rnd.Next(-22, 24)));
                if (rnd.Next(100) < 2) Others = Math.Max(0, Others - rnd.Next(40, 260));   // a stretch of devices going offline
                for (int i = 0; i < AreaRisk.Length; i++)
                {
                    AreaRisk[i] += ((float)rnd.NextDouble() - 0.5f) * 5f + (rnd.Next(100) < 3 ? (float)rnd.NextDouble() * 22f - 8f : 0f);
                    AreaRisk[i] = Math.Max(3f, Math.Min(96f, AreaRisk[i] * 0.995f));
                }
                if (PingHist.Count > 120) PingHist.RemoveAt(0);
            }
        }

        // Lines come in bursts with quiet spells between: sometimes a flurry, sometimes nothing for half a minute.
        int feedBurst, streamBurst;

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

        void AddFeed(string s)
        {
            Feed.Add(s);
            while (Feed.Count > 40) Feed.RemoveAt(0);
        }

        void AddStream()
        {
            int kind = rnd.Next(3);
            string line;
            if (kind == 0)
            {
                int i = rnd.Next(HouseB.Length);
                Poly b = City.Buildings[HouseB[i]];
                line = "[HOME " + IdOf(0, i) + "] " + Coord(b.Cx, b.Cy) + "  " + new[] { "ROUTER ONLINE", "PHONE HOME", "SMART METER", "TV ON", "WIFI 12 DEVICES", "CAMERA ARMED" }[rnd.Next(6)];
            }
            else if (kind == 1)
            {
                int i = rnd.Next(Cars.Length); Mover m = Cars[i];
                line = "[VEHICLE " + m.Id + "] " + Coord(m.X, m.Y) + "  " + (int)(m.Spd * 3.6f) + " KM/H  " + Heading(m);
            }
            else
            {
                int i = rnd.Next(Peds.Length); Mover m = Peds[i];
                line = "[PHONE " + m.Id + "] " + Coord(m.X, m.Y) + "  " + (int)(m.Spd * 3.6f) + " KM/H  " + Heading(m);
            }
            Stream.Add(line);
            while (Stream.Count > 60) Stream.RemoveAt(0);
        }

        string Coord(float x, float y)
        {
            double lat = City.Lat(y), lon = City.Lon(x);
            return Math.Abs(lat).ToString("00.0000", CultureInfo.InvariantCulture) + (lat < 0 ? "S " : "N ") + Math.Abs(lon).ToString("000.0000", CultureInfo.InvariantCulture) + (lon < 0 ? "W" : "E");
        }

        static string Heading(Mover m)
        {
            if (m.Frozen) return "STATIONARY";
            double a = Math.Atan2(m.Dx, m.Dy) * 180.0 / Math.PI;
            if (a < 0) a += 360.0;
            return new[] { "NORTH", "NORTH EAST", "EAST", "SOUTH EAST", "SOUTH", "SOUTH WEST", "WEST", "NORTH WEST" }[(int)((a + 22.5) / 45.0) % 8];
        }

        void AddRing(DateTime now)
        {
            Ring r = new Ring();
            int roll = rnd.Next(10);
            float x, y;
            if (roll < 4) PosOf(0, rnd.Next(HouseB.Length), out x, out y);
            else if (roll < 7) PosOf(1, rnd.Next(Cars.Length), out x, out y);
            else PosOf(2, rnd.Next(Peds.Length), out x, out y);
            r.X = x; r.Y = y; r.Start = now; r.Tone = roll < 4 ? 0 : roll < 7 ? 1 : 2;
            Rings.Add(r);
        }

        // ------------------------------------------------------------------ relevant numbers

        void StepMarks(DateTime now)
        {
            if (Manual) return;
            for (int i = Marks.Count - 1; i >= 0; i--)
            {
                Mark mk = Marks[i];
                if (now < mk.Until || now < mk.TrackUntil) continue;
                if (CatOf(mk.Kind, mk.Idx) == 1) SetCat(mk.Kind, mk.Idx, 0);
                Marks.RemoveAt(i);
            }
            if (now < nextMark || Marks.Count >= 14) return;
            nextMark = now.AddMilliseconds(rnd.Next(4000, 12000));
            int roll = rnd.Next(10);
            int kind = roll < 3 ? 0 : roll < 6 ? 1 : 2;
            int idx = kind == 0 ? rnd.Next(HouseB.Length) : kind == 1 ? rnd.Next(Cars.Length) : rnd.Next(Peds.Length);
            if (CatOf(kind, idx) != 0 || InIncident(kind, idx)) return;
            SetCat(kind, idx, 1);
            Mark mk2 = new Mark(); mk2.Kind = kind; mk2.Idx = idx; mk2.Until = now.AddSeconds(45 + rnd.Next(90)); mk2.Since = now; mk2.Score = 52 + rnd.Next(46);
            { float mx, my; PosOf(kind, idx, out mx, out my); int nd = G.Nearest(mx, my, 2); string st = nd >= 0 ? G.StreetAt(nd) : ""; mk2.Where = (st.Length > 0 ? st + ", " : "") + City.NearestPlace(mx, my); }
            Marks.Add(mk2);
            if (rnd.Next(4) == 0) AddFeed("[REL] " + LabelOf(kind, idx) + " FLAGGED RELEVANT");
        }

        // ------------------------------------------------------------------ the cameras: sightings and searches

        Mover MoverOf(int kind, int idx) { return kind == 1 ? Cars[idx] : kind == 2 ? Peds[idx] : null; }

        void Sight(Cam cam, int kind, int idx, DateTime now, ref DateTime lastSight, Mark mk)
        {
            Mover m = MoverOf(kind, idx);
            double match = 88 + rnd.NextDouble() * 11;
            cam.Flash = now; cam.FlashKind = 1; cam.TX = m.X; cam.TY = m.Y;
            lastSight = now;
            int nd = G.Nearest(m.X, m.Y, 2); string st = nd >= 0 ? G.StreetAt(nd) : "";
            string where = (st.Length > 0 ? st + ", " : "") + City.NearestPlace(m.X, m.Y);
            if (mk != null) mk.Where = "CAM " + cam.Id + "  " + where;
            Sighting sg = new Sighting(); sg.At = DateTime.Now; sg.CamId = cam.Id; sg.Subject = LabelOf(kind, idx); sg.Where = where; sg.Match = match;
            Sightings.Insert(0, sg);
            while (Sightings.Count > 14) Sightings.RemoveAt(Sightings.Count - 1);
            AddFeed("[CAM " + cam.Id.ToString("00") + "] " + LabelOf(kind, idx) + " SIGHTED. MATCH " + match.ToString("0.0", CultureInfo.InvariantCulture) + "%");
        }

        void StepCameras(DateTime now)
        {
            // a number that matters walks or drives past a camera: it is seen
            if (now >= nextSight)
            {
                nextSight = now.AddMilliseconds(250);
                foreach (Mark mk in Marks)
                {
                    if (mk.Kind == 0 || (now - mk.LastSight).TotalSeconds < 9) continue;
                    Mover m = MoverOf(mk.Kind, mk.Idx);
                    foreach (Cam c in Cams)
                    {
                        float dx = c.X - m.X, dy = c.Y - m.Y;
                        if (dx * dx + dy * dy < 45f * 45f) { Sight(c, mk.Kind, mk.Idx, now, ref mk.LastSight, mk); break; }
                    }
                }
                if (Cur != null && Cur.SubjKind != 0 && (now - incLastSight).TotalSeconds > 9)
                {
                    Mover m = MoverOf(Cur.SubjKind, Cur.SubjIdx);
                    foreach (Cam c in Cams)
                    {
                        float dx = c.X - m.X, dy = c.Y - m.Y;
                        if (dx * dx + dy * dy < 60f * 60f) { Sight(c, Cur.SubjKind, Cur.SubjIdx, now, ref incLastSight, null); break; }
                    }
                }
            }
            // a search: the Machine sweeps the cameras for one number until it finds it
            if (Search == null)
            {
                if (!Manual && now >= nextSearch && Cur == null && Marks.Count > 0)
                {
                    List<Mark> cand = new List<Mark>();
                    foreach (Mark mk in Marks) if (mk.Kind != 0) cand.Add(mk);
                    if (cand.Count == 0 || Cams.Count < 20) { nextSearch = now.AddSeconds(10); return; }
                    Mark t = cand[rnd.Next(cand.Count)];
                    Mover m = MoverOf(t.Kind, t.Idx);
                    SearchOp op = new SearchOp(); op.Kind = t.Kind; op.Idx = t.Idx; op.Label = LabelOf(t.Kind, t.Idx);
                    List<int> pool = new List<int>();
                    for (int i = 0; i < Cams.Count; i++) pool.Add(i);
                    int steps = 10 + rnd.Next(10);
                    for (int i = 0; i < steps && pool.Count > 1; i++) { int k = rnd.Next(pool.Count); op.Order.Add(pool[k]); pool.RemoveAt(k); }
                    op.Next = now.AddMilliseconds(600);
                    t.Until = now.AddSeconds(45);   // it stays flagged while it is being found
                    Search = op;
                    AddFeed("[SYS] LOCATE REQUEST: " + op.Label + ". SCANNING " + Cams.Count + " CAMERAS");
                }
            }
            else if (now >= Search.Next)
            {
                SearchOp op = Search;
                Mover m = MoverOf(op.Kind, op.Idx);
                if (op.Step < op.Order.Count)
                {
                    Cam c = Cams[op.Order[op.Step]];
                    c.Flash = now; c.FlashKind = 0; c.TX = c.X; c.TY = c.Y;
                    op.Step++;
                    op.Next = now.AddMilliseconds(260 + rnd.Next(300));
                }
                else
                {
                    // found: the camera nearest to where it is now
                    Cam best = Cams[0]; float bd = float.MaxValue;
                    foreach (Cam c in Cams) { float d = (c.X - m.X) * (c.X - m.X) + (c.Y - m.Y) * (c.Y - m.Y); if (d < bd) { bd = d; best = c; } }
                    Mark mk = null;
                    foreach (Mark k in Marks) if (k.Kind == op.Kind && k.Idx == op.Idx) mk = k;
                    DateTime dummy = DateTime.MinValue;
                    Sight(best, op.Kind, op.Idx, now, ref dummy, mk);
                    if (mk != null) { mk.TrackUntil = now.AddSeconds(30); mk.Score = Math.Min(99, mk.Score + 12); }
                    AddFeed("[SYS] " + op.Label + " LOCATED. TRACKING");
                    Search = null;
                    nextSearch = now.AddSeconds(35 + rnd.Next(60));
                }
            }
        }

        bool InIncident(int kind, int idx) { return Cur != null && Cur.SubjKind == kind && Cur.SubjIdx == idx; }

        // ------------------------------------------------------------------ the threat and the response

        void StepIncident(DateTime now)
        {
            if (Cur == null)
            {
                if (!Manual && now >= nextIncident && !NewIncident(now)) nextIncident = now.AddSeconds(2);
                return;
            }
            Incident inc = Cur;
            double el = (now - inc.StageStart).TotalSeconds;
            if (inc.Stage == 0 && el >= StageSecs[0])
            {
                inc.Stage = 1; inc.StageStart = now;
                AddFeed("[SYS] POSITION OF " + inc.Label + " FIXED " + inc.Place + ". CALCULATING RESPONSE");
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
                foreach (Mover a in inc.Agents) if (!a.Arrived) all = false;
                if (all || el > 300)
                {
                    inc.Stage = 3; inc.StageStart = now;
                    foreach (Mover a in inc.Agents) { a.Arrived = true; a.Frozen = true; AddFeed("[AST] ASSET " + a.Id + " ON SITE. NEUTRALIZING " + inc.Label); }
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

        // the threat is dealt with, by the assets or remotely before they arrive
        void Finish(Incident inc, DateTime now, bool remote)
        {
            inc.Stage = 4; inc.StageStart = now; inc.Pct = 1f; inc.Remote = remote;
            int cat = 0;
            if (inc.Recruit && inc.SubjKind != 0 && !remote) cat = 3;
            SetCat(inc.SubjKind, inc.SubjIdx, cat);
            if (inc.SubjKind != 0) { Mover m = inc.SubjKind == 1 ? Cars[inc.SubjIdx] : Peds[inc.SubjIdx]; m.Frozen = false; m.Arrived = false; m.Path = null; }
            if (remote) { AddFeed("[AST] THREAT " + inc.Label + " RESOLVED REMOTELY. ASSETS RECALLED"); AddFeed("[SYS] SUBJECT " + inc.Label + " DOWNGRADED. IRRELEVANT"); }
            else if (cat == 3) AddFeed("[AST] THREAT " + inc.Label + " NEUTRALIZED. SUBJECT RECRUITED AS ASSET");
            else { AddFeed("[AST] THREAT " + inc.Label + " NEUTRALIZED. ASSETS WITHDRAWING"); AddFeed("[SYS] SUBJECT " + inc.Label + " DOWNGRADED. IRRELEVANT"); }
            foreach (Mover a in inc.Agents) { a.Cat = 3; a.Frozen = false; a.Arrived = false; a.Path = null; a.Flash = 20; SetSegment(a, a.A, a.B, true); }
            Resolved++;
            History.Insert(0, DateTime.Now.ToString("HH:mm:ss") + "  " + inc.Kind + "  " + inc.Place + "  " + (remote ? "RESOLVED REMOTELY" : cat == 3 ? "RECRUITED" : "NEUTRALIZED"));
            while (History.Count > 14) History.RemoveAt(History.Count - 1);
        }

        // ------------------------------------------------------------------ trying other things while they are on their way

        // seconds until the first one is on scene
        public double FirstEtaSecs(Incident inc)
        {
            double best = double.MaxValue;
            foreach (Mover a in inc.Agents)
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
                    a.Secs = 12 + rnd.NextDouble() * 14;
                    a.Chance = 0.06f + (float)rnd.NextDouble() * 0.05f;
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

        bool NewIncident(DateTime now)
        {
            // a relevant number is the likelier threat
            int kind = -1, idx = -1;
            for (int tries = 0; tries < 40; tries++)
            {
                if (Marks.Count > 0 && rnd.Next(100) < 60) { Mark mk = Marks[rnd.Next(Marks.Count)]; kind = mk.Kind; idx = mk.Idx; }
                else
                {
                    int roll = rnd.Next(10);
                    kind = roll < 3 ? 0 : roll < 6 ? 1 : 2;
                    idx = kind == 0 ? rnd.Next(HouseB.Length) : kind == 1 ? rnd.Next(Cars.Length) : rnd.Next(Peds.Length);
                }
                float x, y;
                PosOf(kind, idx, out x, out y);
                int cat = CatOf(kind, idx);
                // well inside the view, so the zoomed picture has map all round it
                if (cat > 1 || Math.Abs(x) > City.HalfW * 0.7f || Math.Abs(y) > City.HalfH * 0.7f || Density(x, y) < 40) continue;
                Incident inc = new Incident();
                inc.SubjKind = kind; inc.SubjIdx = idx; inc.X = x; inc.Y = y;
                inc.Stage = 0; inc.StageStart = now; inc.Started = now;
                string[] kinds = kind == 0 ? HomeThreats : kind == 1 ? CarThreats : PedThreats;
                inc.Kind = kinds[rnd.Next(kinds.Length)];
                inc.Label = LabelOf(kind, idx);
                int node = G.Nearest(x, y, 2);
                string street = node >= 0 ? G.StreetAt(node) : "";
                string town = City.NearestPlace(x, y);
                inc.Place = (street.Length > 0 ? "ON " + street + ", " : "NEAR ") + town;
                inc.Conf = 91 + rnd.NextDouble() * 8.9;
                inc.Recruit = rnd.Next(100) < 25;
                SetCat(kind, idx, 2);
                if (kind != 0) { Mover m = kind == 1 ? Cars[idx] : Peds[idx]; m.Frozen = true; m.Flash = 40; }
                Cur = inc;
                ChooseAssets(inc);
                { int bi = 0; float bd = float.MaxValue; for (int ai = 0; ai < AreaName.Length; ai++) { foreach (Place pl in City.Places) if (pl.Name.ToUpperInvariant() == AreaName[ai]) { float d = (pl.X - x) * (pl.X - x) + (pl.Y - y) * (pl.Y - y); if (d < bd) { bd = d; bi = ai; } } } AreaRisk[bi] = Math.Min(96f, AreaRisk[bi] + 25f); }
                AddFeed("[THR] " + inc.Label + " ASSESSED THREAT. PRIORITY HIGH");
                AddFeed("[THR] " + inc.Kind + " " + inc.Place + ". CONFIDENCE " + inc.Conf.ToString("0.0", CultureInfo.InvariantCulture) + "%");
                return true;
            }
            return false;
        }

        // The Machine's assets are cars all over the city, on patrol. The nearest free ones are sent; they can be
        // anywhere, so a far one has to cross the map to get there.
        void ChooseAssets(Incident inc)
        {
            List<Mover> cand = new List<Mover>();
            foreach (Mover m in Cars) if (m.Cat == 3 && !m.Frozen && m.Path == null) cand.Add(m);
            float tx = inc.X, ty = inc.Y;
            cand.Sort(delegate (Mover a, Mover b)
            {
                return ((a.X - tx) * (a.X - tx) + (a.Y - ty) * (a.Y - ty)).CompareTo((b.X - tx) * (b.X - tx) + (b.Y - ty) * (b.Y - ty));
            });
            int roll = rnd.Next(100);
            int want = roll < 55 ? 1 : roll < 90 ? 2 : 3;
            for (int i = 0; i < cand.Count && inc.Agents.Count < want; i++)
            {
                cand[i].Flash = 30;
                inc.Agents.Add(cand[i]);
                float dx = cand[i].X - tx, dy = cand[i].Y - ty;
                AddFeed("[AST] ASSET " + cand[i].Id + " IS " + ((float)Math.Sqrt(dx * dx + dy * dy) / 1000f).ToString("0.0", CultureInfo.InvariantCulture) + " KM FROM " + inc.Label);
            }
        }

        public float RemainingMetres(Mover a)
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

        public string Eta(Mover a)
        {
            float v = Math.Max(a.Spd, 1f) * TS;
            double secs = RemainingMetres(a) / v;
            int s = (int)Math.Max(0, secs);
            return (s / 60).ToString("00") + ":" + (s % 60).ToString("00");
        }

        void Dispatch(Incident inc)
        {
            int target = G.Nearest(inc.X, inc.Y, 1);
            foreach (Mover a in inc.Agents.ToArray())
            {
                List<int> path = G.Path(a.B, target, 1);
                if (path == null) { inc.Agents.Remove(a); continue; }
                a.Path = path; a.PathI = 0; a.Arrived = false; a.Frozen = false; a.Wait = 0f;
                a.Spd = 13f + (float)rnd.NextDouble() * 4f;   // an emergency run: about 50 to 60 km/h through town
                a.Spd = Math.Max(a.Spd, (Math.Max(0f, a.Len - a.T) + G.PathLength(path)) / (200f * TS));   // from the far side of the map it is faster, but still takes a while
                AddFeed("[AST] ASSET " + a.Id + " DISPATCHED TO " + inc.Label + " " + inc.Place + ". ETA " + Eta(a));
            }
            if (inc.Agents.Count == 0) AddFeed("[AST] NO ASSET IN RANGE. THREAT " + inc.Label + " ESCALATED");
        }

        // ------------------------------------------------------------------ what the Machine says

        static readonly string[] Sources = {
            "DMV RECORDS", "PHONE RECORDS", "TRANSIT CARDS", "CCTV ARCHIVE", "FINANCIAL RECORDS", "SATELLITE IMAGERY",
            "EMAIL METADATA", "PARKING CAMERAS", "HOSPITAL ADMISSIONS", "AIRLINE MANIFESTS"
        };

        string Ssn() { return rnd.Next(100, 999) + "-" + rnd.Next(10, 99) + "-" + rnd.Next(1000, 9999); }

        string Ambient()
        {
            switch (rnd.Next(26))
            {
                case 0: return "[SYS] SURVEILLANCE NODES ONLINE: " + rnd.Next(41000, 49999);
                case 1: return "[CAM " + rnd.Next(1, 99).ToString("00") + "] SUBJECT " + rnd.Next(1000, 9999) + " ACQUIRED";
                case 2: return "[ID ] FACIAL MATCH " + (88 + rnd.NextDouble() * 11).ToString("0.0", CultureInfo.InvariantCulture) + "%  RECORD LINKED";
                case 3: case 4: return "[NET] CROSS-REFERENCING " + Sources[rnd.Next(Sources.Length)];
                case 5: return "[NET] " + Sources[rnd.Next(Sources.Length)] + ": " + rnd.Next(2, 90) + " MATCHES";
                case 6: NumbersToday++; return "[SYS] NUMBER RECEIVED " + Ssn();
                case 7: return "[SYS] ANOMALY SCORE " + (rnd.Next(1, 90) / 100.0).ToString("0.00", CultureInfo.InvariantCulture) + " ON " + Sources[rnd.Next(Sources.Length)];
                case 8: return "[SYS] " + rnd.Next(2, 40) + " NUMBERS UNDER OBSERVATION IN SECTOR " + rnd.Next(1, 40).ToString("00");
                case 9: return "[SYS] NEURAL LINKS RECALCULATED, " + rnd.Next(100, 9000) + " SYNAPSES";
                case 10: return "[SYS] THREAT MODEL UPDATED, " + rnd.Next(2, 60) + " NEW INDICATORS";
                case 11: return "[SYS] BEHAVIOUR MODEL UPDATED, " + rnd.Next(2, 400) + " NEW PATTERNS";
                case 12: return "[SYS] PREDICTING " + rnd.Next(2, 9) + " VIOLENT EVENTS IN THE NEXT HOUR";
                case 13: return "[SYS] CORRELATING " + rnd.Next(120, 9000) + " PATTERNS ACROSS " + rnd.Next(3, 9) + " SOURCES";
                case 14: return "[SYS] RELEVANT NUMBER " + rnd.Next(1000, 9999) + " QUEUED FOR ASSET REVIEW";
                case 15: return "[AST] ASSET " + rnd.Next(1000, 9999) + " STANDING BY";
                case 16: return "[SYS] ANALYZING " + rnd.Next(300, 900) + " SUBJECTS IN VIEW";
                case 17: return "[NET] CELL TOWER " + rnd.Next(1, 60).ToString("00") + " HANDOVER, " + rnd.Next(80, 900) + " DEVICES";
                case 18: { int n = rnd.Next(40, 400); Others += n; return "[NET] " + n + " NEW DEVICES JOINED THE REGISTRY"; }
                case 19: return "[CAM " + rnd.Next(1, 99).ToString("00") + "] PLATE READ " + new[] { "01", "74", "73", "38", "69" }[rnd.Next(5)] + "-" + rnd.Next(100, 999) + "-" + (char)('A' + rnd.Next(26)) + (char)('A' + rnd.Next(26));
                case 20: return "[SYS] LINK " + rnd.Next(1000, 9999) + " TO " + rnd.Next(1000, 9999) + " ESTABLISHED";
                case 21: return "[ID ] VOICE MATCH " + (86 + rnd.NextDouble() * 13).ToString("0.0", CultureInfo.InvariantCulture) + "%  SPEAKER LINKED";
                case 22: return "[SYS] SUBJECT " + rnd.Next(1000, 9999) + ": " + rnd.Next(2, 9) + " ASSOCIATES FOUND";
                case 23: return "[SYS] NUMBER " + Ssn() + " RECEIVED: IRRELEVANT";
                case 24: return "[SYS] SUBJECT " + rnd.Next(1000, 9999) + " ROLE ASSESSED: " + (rnd.Next(2) == 0 ? "POSSIBLE VICTIM" : "POSSIBLE PERPETRATOR");
                default: return "[SYS] SUBJECT " + rnd.Next(1000, 9999) + " DOWNGRADED. IRRELEVANT";
            }
        }
    }
}
