// The electricity: the substations and the feeders between them (laid along the real streets), the lines
// that bring power in from the big plants outside the map, what every plant produces through the day, the
// grid frequency, the spot price and the CO2 of the mix; and the events that shake it (an evening peak that
// pushes a substation to its limit, a plant that trips, a feeder that drops out).
// The numbers follow the day clock: a quiet night on nuclear and hydro, the morning ramp, midday solar,
// the evening peak with imports and gas.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;

namespace ChargeLock
{
    // a substation
    class Sub
    {
        public Pt P;
        public string Name, Id;
        public float X, Y, Rating;        // rating in MVA
        public float U;                   // how full it gets at its busiest hour
        public int Type;                  // 0 homes, 1 offices and shops, 2 industry
        public double PvMwp;              // rooftop solar behind it
        public double Base, Pv, Ev, Load, Pct, Noise, Stress, StressT, Transfer, TransferT;
        public int TieTo = -1;
        public float Fac = 1f;            // the share of its charging load the grid allows
        public readonly List<int> Sites = new List<int>();
        public Series Hist = new Series(180);
        public double Mw { get { return Load; } }
    }

    // a line between two nodes (substations are 0..NS-1, the infeeds from outside come after them)
    class Feeder
    {
        public int A, B;
        public float[] X, Y, Cum;
        public float Len, Cap;
        public bool Tie, Hv, Tripped, InTree;
        public double Flow, Target;       // MW, positive from A to B
        public double Phase;              // where the moving dots are, in metres
        public float MinX, MinY, MaxX, MaxY;
    }

    // where power comes in from outside the map: the big plants out there, or the neighbouring countries
    class Infeed
    {
        public float X, Y;
        public string Name = "";
        public int Dir;                   // 0 east, 1 north east, 2 north ... 7 south east
        public readonly List<int> Plants = new List<int>();   // indices into City.Plants
        public double GenMw;              // what the plants out there produce
        public double Mw;                 // what flows into the city through here (negative: out of it)
        public bool Import;
        public string Country = "";
    }

    partial class Sim
    {
        public Sub[] Subs;
        public Feeder[] Feeders;
        public Infeed[] Ins;
        public int NS, NI;
        float[] nx, ny;
        List<int>[] adjF;
        int[] parentF, order;
        int orderN;

        // generation: nuclear, hydro, solar, wind, waste and biomass, gas, import
        public readonly double[] Mix = new double[7];
        public double Export, Pump, GenMw, LoadMw, CityMw, ForecastMw, Frequency = 50.0, Price = 60, Co2 = 40, Bess, RailMw;
        public double[] CrossBorder = new double[4];      // France, Germany, Italy, Austria (positive: into the country)
        public static readonly string[] CrossName = { "FR", "DE", "IT", "AT" };
        public float[] PlantOut, PlantCap;
        public int[] PlantCat;
        bool[] plantStore;
        double nucCap, riverCap, storeCap, gasCap, wasteCap, windCap;
        const double SolarSys = 1300.0;
        double bigK = 1.0, dayAmp = 1.0, cloud = 0.75, freqNoise, priceNoise, sysNoise, tripLoss;
        double[] mixSmooth = new double[7];
        double pumpSmooth;

        // the day curves for the price and the CO2 (a value every quarter of an hour; NaN where it has not happened yet)
        public readonly double[] PriceNow = new double[96], PriceFc = new double[96], Co2Now = new double[96], LoadFcDay = new double[96];
        // charging power by hour and how busy the biggest sites are by hour
        public readonly float[] HourMw = new float[24];
        public readonly bool[] HourLive = new bool[24];
        public float[][] Util;
        public int[] UtilSites;
        int curHour = -1, hourN; double hourSum;
        readonly bool[] hourRec = new bool[24];
        public double[] UtilAcc = new double[10];

        public Evt Ev;
        public double SunNow { get { return SunShape(Hour) * cloud; } }
        public int EvSeq;
        DateTime nextEvent;

        // the graphs: one sample a second
        public const int SMax = 300;
        public readonly Series sLoad = new Series(SMax), sFore = new Series(SMax), sGen = new Series(SMax), sFreq = new Series(SMax), sPrice = new Series(SMax), sCo2 = new Series(SMax),
            sExport = new Series(SMax), sBess = new Series(SMax), sCurtail = new Series(SMax), sCity = new Series(SMax), sRail = new Series(SMax),
            sAc = new Series(SMax), sDc = new Series(SMax), sActive = new Series(SMax), sQueue = new Series(SMax),
            sPer15 = new Series(SMax), sMsgs = new Series(SMax), sSubMax = new Series(SMax), sRenew = new Series(SMax), sDemand = new Series(SMax), sTot = new Series(SMax);
        public readonly Series[] sMix = new Series[7];

        static readonly double[] ResP = { 0.50, 0.47, 0.45, 0.45, 0.48, 0.56, 0.68, 0.80, 0.84, 0.76, 0.70, 0.68, 0.67, 0.66, 0.66, 0.70, 0.80, 0.93, 1.00, 0.99, 0.92, 0.80, 0.67, 0.57 };
        static readonly double[] ComP = { 0.40, 0.38, 0.37, 0.37, 0.38, 0.45, 0.62, 0.82, 0.95, 1.00, 1.00, 0.98, 0.94, 0.97, 1.00, 0.99, 0.95, 0.85, 0.70, 0.60, 0.52, 0.47, 0.44, 0.42 };
        static readonly double[] IndP = { 0.72, 0.70, 0.70, 0.70, 0.72, 0.78, 0.88, 0.97, 1.00, 1.00, 1.00, 0.98, 0.95, 0.98, 1.00, 1.00, 0.97, 0.92, 0.86, 0.82, 0.78, 0.76, 0.74, 0.73 };
        static readonly double[] GasAv = { 0.10, 0.10, 0.10, 0.10, 0.10, 0.15, 0.30, 0.45, 0.45, 0.30, 0.20, 0.20, 0.20, 0.20, 0.25, 0.35, 0.55, 0.80, 0.90, 0.85, 0.70, 0.45, 0.25, 0.15 };

        // a curve through 24 hourly values, smooth, wrapping round midnight
        public static double Prof(double[] p, double h)
        {
            h = ((h % 24.0) + 24.0) % 24.0;
            int i = (int)h; double f = h - i;
            double a = p[i % 24], b = p[(i + 1) % 24];
            f = (1.0 - Math.Cos(f * Math.PI)) / 2.0;
            return a + (b - a) * f;
        }

        static double ProfType(int type, double h) { return Prof(type == 0 ? ResP : type == 1 ? ComP : IndP, h); }
        public static double SunShape(double h)
        {
            if (h < 6.5 || h > 19.5) return 0.0;
            return Math.Pow(Math.Max(0.0, Math.Sin(Math.PI * (h - 6.5) / 13.0)), 1.3);
        }

        static int HashPos(float x, float y) { return (int)(Math.Abs(x * 7.13f + y * 13.37f)) & 0xFFFF; }
        static double Frac(int h, int salt) { return ((h * 2654435761L + salt * 40503L) & 0xFFFF) / 65535.0; }

        // ------------------------------------------------------------------ building the network

        void BuildNet()
        {
            // substations (a city with none on the map gets a regular spread of them)
            List<Pt> pts = new List<Pt>(City.Substations);
            if (pts.Count < 6)
                for (int gx = 0; gx < 6; gx++) for (int gy = 0; gy < 4; gy++)
                    {
                        Pt p = new Pt(); p.X = (gx - 2.5f) * City.HalfW / 3f + (float)(rnd.NextDouble() - 0.5) * 300f; p.Y = (gy - 1.5f) * City.HalfH / 2f + (float)(rnd.NextDouble() - 0.5) * 300f;
                        pts.Add(p);
                    }
            NS = pts.Count;
            Subs = new Sub[NS];
            for (int i = 0; i < NS; i++)
            {
                Sub b = new Sub();
                b.P = pts[i]; b.X = pts[i].X; b.Y = pts[i].Y; b.Name = pts[i].Name ?? "";
                b.Id = Code + "-S" + (i + 1).ToString("00");
                string nm = b.Name.ToLowerInvariant();
                bool heavy = nm.StartsWith("unterwerk") || nm.StartsWith("gr");
                int h = HashPos(b.X, b.Y);
                b.Rating = heavy ? new[] { 25f, 31.5f, 40f, 40f }[h % 4] : new[] { 10f, 16f, 16f, 25f, 25f }[h % 5];
                b.U = 0.55f + 0.33f * (float)Frac(h, 1);
                if (i % 8 == 3) b.U = 0.88f + 0.06f * (float)Frac(h, 2);
                b.Type = (Math.Abs(b.X) < 1500f && Math.Abs(b.Y) < 1500f && Frac(h, 3) < 0.55) ? 1 : (int)(Frac(h, 4) * 3.0) % 3;
                Subs[i] = b;
            }
            foreach (Pt sp in City.Solar)
            {
                int bi = NearestSub(sp.X, sp.Y);
                if (bi >= 0) Subs[bi].PvMwp += 0.35;
            }
            for (int i = 0; i < Sites.Length; i++)
            {
                int bi = NearestSub(Sites[i].X, Sites[i].Y);
                Sites[i].Sub = bi;
                if (bi >= 0) Subs[bi].Sites.Add(i);
            }
            BuildPlants();
            BuildInfeeds();
            BuildFeeders();
        }

        int NearestSub(float x, float y)
        {
            int best = -1; float bd = float.MaxValue;
            for (int i = 0; i < NS; i++)
            {
                float dx = Subs[i].X - x, dy = Subs[i].Y - y, d = dx * dx + dy * dy;
                if (d < bd) { bd = d; best = i; }
            }
            return best;
        }

        void BuildPlants()
        {
            int n = City.Plants.Count;
            PlantOut = new float[n]; PlantCap = new float[n]; PlantCat = new int[n]; plantStore = new bool[n];
            for (int i = 0; i < n; i++)
            {
                Plant p = City.Plants[i];
                double cap = p.Mw;
                PlantCat[i] = -1;
                switch (p.Source)
                {
                    case "nuclear": PlantCat[i] = 0; if (cap <= 0) cap = 1000; nucCap += cap; break;
                    case "hydro":
                        PlantCat[i] = 1; if (cap <= 0) cap = 15;
                        string nm = p.Name.ToLowerInvariant();
                        if (cap >= 40 && (nm.Contains("wägital") || nm.Contains("wäggital") || nm.Contains("rempen") || nm.Contains("etzel") || nm.Contains("witznau") || nm.Contains("speicher") || nm.Contains("pump"))) { plantStore[i] = true; storeCap += cap; }
                        else riverCap += cap;
                        break;
                    case "solar": PlantCat[i] = 2; if (cap <= 0) cap = 3; break;
                    case "wind": PlantCat[i] = 3; if (cap <= 0) cap = 5; windCap += cap; break;
                    case "waste": case "biomass": case "biogas": case "woodchips": PlantCat[i] = 4; if (cap <= 0) cap = 4; wasteCap += cap; break;
                    case "gas": PlantCat[i] = 5; if (cap <= 0) cap = 100; gasCap += cap; break;
                }
                PlantCap[i] = (float)cap;
            }
            // the small plants that are not on the map are part of the totals
            riverCap *= 1.5; storeCap *= 1.5; windCap += 30.0;
            if (nucCap < 1) nucCap = 1500; if (riverCap < 1) riverCap = 800; if (storeCap < 1) storeCap = 400; if (gasCap < 1) gasCap = 300; if (wasteCap < 1) wasteCap = 100;
        }

        void BuildInfeeds()
        {
            List<int>[] byDir = new List<int>[8];
            for (int k = 0; k < 8; k++) byDir[k] = new List<int>();
            for (int i = 0; i < City.Plants.Count; i++)
            {
                Plant p = City.Plants[i];
                if (!p.Outside || PlantCat[i] < 0 || PlantCap[i] < 10f || PlantCat[i] == 2) continue;
                int k = ((int)Math.Round(Math.Atan2(p.Y, p.X) / (Math.PI / 4.0)) + 8) % 8;
                byDir[k].Add(i);
            }
            string[] country = { "AT", "DE", "DE", "DE", "FR", "FR", "IT", "IT" };
            List<Infeed> list = new List<Infeed>();
            for (int k = 0; k < 8; k++)
            {
                if (byDir[k].Count == 0 && k % 2 == 1) continue;
                Infeed f = new Infeed();
                f.Dir = k; f.Country = country[k];
                double a = k * Math.PI / 4.0;
                float ux = (float)Math.Cos(a), uy = (float)Math.Sin(a);
                float sx = Math.Abs(ux) < 0.01f ? 1e9f : City.HalfW * 0.97f / Math.Abs(ux), sy = Math.Abs(uy) < 0.01f ? 1e9f : City.HalfH * 0.97f / Math.Abs(uy);
                float sc = Math.Min(sx, sy);
                f.X = ux * sc; f.Y = uy * sc;
                f.Plants.AddRange(byDir[k]);
                f.Plants.Sort(delegate (int p, int q) { return PlantCap[q].CompareTo(PlantCap[p]); });
                // named after the biggest plant out there, if it is a big one; otherwise this is the way in from a neighbouring country
                if (f.Plants.Count > 0 && PlantCap[f.Plants[0]] >= 100f) { Plant top = City.Plants[f.Plants[0]]; f.Name = top.Name.Length > 0 ? top.Name.ToUpperInvariant() : top.Source.ToUpperInvariant() + " PLANTS"; }
                f.Import = k % 2 == 0;
                if (f.Name.Length == 0) f.Name = "IMPORT " + f.Country;
                list.Add(f);
            }
            Ins = list.ToArray(); NI = Ins.Length;
        }

        void BuildFeeders()
        {
            int N = NS + NI;
            nx = new float[N]; ny = new float[N];
            for (int i = 0; i < NS; i++) { nx[i] = Subs[i].X; ny[i] = Subs[i].Y; }
            for (int i = 0; i < NI; i++) { nx[NS + i] = Ins[i].X; ny[NS + i] = Ins[i].Y; }
            List<Feeder> list = new List<Feeder>();
            HashSet<long> seen = new HashSet<long>();
            // every substation to its three nearest neighbours
            for (int i = 0; i < NS; i++)
            {
                List<int> near = NearestNodes(i, 0, NS, 3);
                foreach (int j in near) AddFeeder(list, seen, i, j, false);
            }
            // every infeed to its two nearest substations
            for (int k = 0; k < NI; k++)
            {
                List<int> near = NearestNodes(NS + k, 0, NS, 2);
                foreach (int j in near) AddFeeder(list, seen, NS + k, j, true);
            }
            // anything left on its own is tied to the nearest part that is connected
            for (int pass = 0; pass < 20; pass++)
            {
                int[] comp = Components(list, N);
                int c0 = comp[0]; bool all = true;
                for (int i = 0; i < N; i++) if (comp[i] != c0) { all = false; break; }
                if (all) break;
                int bi = -1, bj = -1; float bd = float.MaxValue;
                for (int i = 0; i < N; i++) if (comp[i] != c0)
                        for (int j = 0; j < N; j++) if (comp[j] == c0)
                            {
                                float dx = nx[i] - nx[j], dy = ny[i] - ny[j], d = dx * dx + dy * dy;
                                if (d < bd) { bd = d; bi = i; bj = j; }
                            }
                if (bi < 0) break;
                AddFeeder(list, seen, bi, bj, bi >= NS || bj >= NS);
            }
            Feeders = list.ToArray();
            adjF = new List<int>[N];
            for (int i = 0; i < N; i++) adjF[i] = new List<int>();
            for (int i = 0; i < Feeders.Length; i++) { adjF[Feeders[i].A].Add(i); adjF[Feeders[i].B].Add(i); }
            parentF = new int[N]; order = new int[N];
            // the size of each line: what it carries at the busiest hour, with room to spare
            double[] design = new double[N];
            for (int i = 0; i < NS; i++) design[i] = Subs[i].Rating * Subs[i].U;
            SolveTree(design);
            foreach (Feeder f in Feeders)
            {
                double a = Math.Abs(f.Target);
                f.Cap = (float)Math.Max(14.0, f.InTree ? a * 1.4 : Math.Min(Subs[Math.Min(NS - 1, f.A)].Rating, Subs[Math.Min(NS - 1, f.B)].Rating) * 0.8);
                f.Target = 0;
            }
        }

        List<int> NearestNodes(int from, int lo, int hi, int count)
        {
            List<int> idx = new List<int>();
            for (int j = lo; j < hi; j++) if (j != from) idx.Add(j);
            idx.Sort(delegate (int p, int q)
            {
                float dp = (nx[p] - nx[from]) * (nx[p] - nx[from]) + (ny[p] - ny[from]) * (ny[p] - ny[from]);
                float dq = (nx[q] - nx[from]) * (nx[q] - nx[from]) + (ny[q] - ny[from]) * (ny[q] - ny[from]);
                return dp.CompareTo(dq);
            });
            if (idx.Count > count) idx.RemoveRange(count, idx.Count - count);
            return idx;
        }

        int[] Components(List<Feeder> list, int n)
        {
            int[] c = new int[n];
            for (int i = 0; i < n; i++) c[i] = i;
            bool ch = true;
            while (ch)
            {
                ch = false;
                foreach (Feeder f in list)
                {
                    int m = Math.Min(c[f.A], c[f.B]);
                    if (c[f.A] != m) { c[f.A] = m; ch = true; }
                    if (c[f.B] != m) { c[f.B] = m; ch = true; }
                }
            }
            return c;
        }

        void AddFeeder(List<Feeder> list, HashSet<long> seen, int a, int b, bool hv)
        {
            int lo = Math.Min(a, b), hi = Math.Max(a, b);
            long key = ((long)lo << 20) | (long)(uint)hi;
            if (!seen.Add(key)) return;
            Feeder f = new Feeder();
            f.A = a; f.B = b; f.Hv = hv;
            Route(f);
            list.Add(f);
        }

        // the line follows the real streets between the two ends; if there is no sensible way, it goes straight
        void Route(Feeder f)
        {
            float ax = nx[f.A], ay = ny[f.A], bx = nx[f.B], by = ny[f.B];
            float direct = (float)Math.Sqrt((ax - bx) * (ax - bx) + (ay - by) * (ay - by));
            List<PointF> pts = new List<PointF>();
            pts.Add(new PointF(ax, ay));
            if (!f.Hv)
            {
                int na = G.Nearest(ax, ay, 1), nb = G.Nearest(bx, by, 1);
                List<int> path = (na >= 0 && nb >= 0) ? G.Path(na, nb, 1) : null;
                if (path != null && G.PathLength(path) <= direct * 1.7f + 250f)
                {
                    PointF lastP = pts[0];
                    foreach (int v in path)
                    {
                        float dx = G.NX[v] - lastP.X, dy = G.NY[v] - lastP.Y;
                        if (dx * dx + dy * dy < 16f * 16f) continue;
                        lastP = new PointF(G.NX[v], G.NY[v]); pts.Add(lastP);
                    }
                }
            }
            pts.Add(new PointF(bx, by));
            int n = pts.Count;
            f.X = new float[n]; f.Y = new float[n]; f.Cum = new float[n];
            f.MinX = f.MinY = float.MaxValue; f.MaxX = f.MaxY = float.MinValue;
            for (int i = 0; i < n; i++)
            {
                f.X[i] = pts[i].X; f.Y[i] = pts[i].Y;
                if (i > 0) f.Cum[i] = f.Cum[i - 1] + (float)Math.Sqrt((f.X[i] - f.X[i - 1]) * (f.X[i] - f.X[i - 1]) + (f.Y[i] - f.Y[i - 1]) * (f.Y[i] - f.Y[i - 1]));
                f.MinX = Math.Min(f.MinX, f.X[i]); f.MaxX = Math.Max(f.MaxX, f.X[i]); f.MinY = Math.Min(f.MinY, f.Y[i]); f.MaxY = Math.Max(f.MaxY, f.Y[i]);
            }
            f.Len = f.Cum[n - 1];
        }

        // Works out who feeds whom: from the infeeds outwards along the shortest lines that are not tripped, and
        // what flows on every line (everything below it, added up). Lines that are not used are ties.
        void SolveTree(double[] net)
        {
            int N = NS + NI;
            double[] dist = new double[N]; bool[] done = new bool[N]; double[] below = new double[N];
            for (int i = 0; i < N; i++) { dist[i] = double.MaxValue; parentF[i] = -1; }
            for (int k = 0; k < NI; k++) dist[NS + k] = 0.0;
            orderN = 0;
            for (int step = 0; step < N; step++)
            {
                int u = -1; double bd = double.MaxValue;
                for (int i = 0; i < N; i++) if (!done[i] && dist[i] < bd) { bd = dist[i]; u = i; }
                if (u < 0) break;
                done[u] = true; order[orderN++] = u;
                foreach (int fi in adjF[u])
                {
                    Feeder f = Feeders[fi];
                    if (f.Tripped) continue;
                    int v = f.A == u ? f.B : f.A;
                    double nd = dist[u] + f.Len * (f.Hv ? 0.35 : 1.0);
                    if (nd < dist[v] && !done[v]) { dist[v] = nd; parentF[v] = fi; }
                }
            }
            foreach (Feeder f in Feeders) { f.InTree = false; f.Target = 0.0; f.Tie = true; }
            for (int oi = orderN - 1; oi >= 0; oi--)
            {
                int u = order[oi];
                if (parentF[u] < 0) continue;
                Feeder f = Feeders[parentF[u]];
                int parent = f.A == u ? f.B : f.A;
                double flowIn = (u < NS ? net[u] : 0.0) + below[u];   // into u from its parent
                below[parent] += flowIn;
                f.InTree = true; f.Tie = false;
                f.Target = f.A == parent ? flowIn : -flowIn;
            }
            for (int k = 0; k < NI; k++) Ins[k].Mw = below[NS + k];
        }

        // ------------------------------------------------------------------ the numbers at the start

        void InitPower()
        {
            dayAmp = 0.96 + rnd.NextDouble() * 0.08;
            // the system is as big as the city is, times a factor that puts the peak at about 6 GW
            double peak = 0;
            for (int q = 0; q < 96; q++) peak = Math.Max(peak, CityDet(q / 4.0));
            bigK = 6000.0 / Math.Max(1.0, peak);
            for (int i = 0; i < 7; i++) sMix[i] = new Series(SMax);
            for (int i = 0; i < Subs.Length; i++) Subs[i].Fac = 1f;
            // the day so far, so the curves are not empty
            for (int q = 0; q < 96; q++)
            {
                double h = q / 4.0;
                PriceFc[q] = DetPrice(h); LoadFcDay[q] = DetLoad(h) ;
                Co2Now[q] = double.NaN; PriceNow[q] = double.NaN;
            }
            for (int q = 0; q < (int)(Hour * 4.0); q++) { PriceNow[q] = PriceFc[q] + (rnd.NextDouble() - 0.5) * 8.0; Co2Now[q] = DetCo2(q / 4.0) * (0.92 + 0.16 * rnd.NextDouble()); }
            // charging by hour, and the biggest sites by hour
            double connKw = 0;
            foreach (Site s in Sites) foreach (Conn c in s.Cn) connKw += c.MaxKw;
            for (int h = 0; h < 24; h++) { HourMw[h] = (float)(Rho(h + 0.5) * connKw * 0.34 / 1000.0 * (0.9 + 0.2 * rnd.NextDouble())); HourLive[h] = h < (int)Hour; }
            List<int> idx = new List<int>();
            for (int i = 0; i < Sites.Length; i++) idx.Add(i);
            idx.Sort(delegate (int a, int b) { return Sites[b].Cap.CompareTo(Sites[a].Cap); });
            int nu = Math.Min(10, idx.Count);
            UtilSites = new int[nu]; Util = new float[nu][];
            for (int i = 0; i < nu; i++)
            {
                UtilSites[i] = idx[i]; Util[i] = new float[24];
                double sf = 0.7 + 0.6 * rnd.NextDouble();
                for (int h = 0; h < 24; h++) Util[i][h] = (float)Math.Max(0.0, Math.Min(1.0, Rho(h + 0.5) * sf * (0.8 + 0.4 * rnd.NextDouble()) * 1.3));
            }
            curHour = (int)Hour;
            nextEvent = DateTime.UtcNow.AddSeconds(Dbg.EventGap > 0 ? Math.Min(Dbg.EventGap, 20) : 22 + rnd.NextDouble() * 14);
            UpdatePower(true);
            foreach (Feeder f in Feeders) f.Flow = f.Target;
        }

        // once the first real numbers are in: the hours of the day so far are scaled to match, and the day's
        // energy and sessions counted up to now
        void Calibrate()
        {
            double connKw = 0;
            foreach (Site s in Sites) foreach (Conn c in s.Cn) connKw += c.MaxKw;
            double model = Math.Max(0.05, Rho(Hour) * connKw * 0.34 / 1000.0);
            double factor = Math.Max(0.3, Math.Min(3.0, ChargeKw / 1000.0 / model));
            for (int h = 0; h < 24; h++) if (!hourRec[h]) HourMw[h] = (float)(HourMw[h] * factor);
            double e = 0;
            for (int h = 0; h < (int)Hour; h++) e += HourMw[h] * 1000.0;
            e += HourMw[(int)Hour] * 1000.0 * (Hour - (int)Hour);
            EnergyToday = e;
            SessionsToday = (int)(e / 29.0);
            nextEvent = DateTime.UtcNow.AddSeconds(Dbg.EventGap > 0 ? Math.Min(Dbg.EventGap, 20) : 22 + rnd.NextDouble() * 14);
        }

        // a day's alarms in the past, so the timeline is not empty
        void SeedAlarms()
        {
            Alarms.Clear();
            List<Alarm> list = new List<Alarm>();
            int n = 7 + rnd.Next(5);
            for (int i = 0; i < n; i++)
            {
                double t = SimSec - 600.0 - rnd.NextDouble() * (86400.0 - 1200.0);
                int kind = rnd.Next(4);
                Alarm a = new Alarm(); a.SimSec = t;
                if (kind == 0 && Sites.Length > 0) { Site st = Sites[rnd.Next(Sites.Length)]; a.Sev = 1; a.Text = "CONNECTOR " + st.Id + "*" + (1 + rnd.Next(st.Cn.Length)) + ": " + new[] { "GROUND FAILURE", "OVERCURRENT FAILURE", "EV COMMUNICATION ERROR", "HIGH TEMPERATURE" }[rnd.Next(4)]; }
                else if (kind == 1 && NS > 0) { Sub b = Subs[rnd.Next(NS)]; a.Sev = 1; a.Text = "LOAD " + (88 + rnd.Next(10)) + "% AT SUBSTATION " + (b.Name.Length > 0 ? b.Name.ToUpperInvariant() : b.Id); }
                else if (kind == 2 && NI > 0) { a.Sev = 2; a.Text = "FEEDER " + Subs[rnd.Next(NS)].Id + " - " + Subs[rnd.Next(NS)].Id + " TRIP"; }
                else { a.Sev = 0; a.Text = "SMART CHARGING SCHEDULES RECALCULATED"; }
                list.Add(a);
                if (a.Sev > 0) { Alarm r = new Alarm(); r.SimSec = t + 120.0 + rnd.NextDouble() * 1500.0; r.Sev = 0; r.Text = a.Text.StartsWith("CONNECTOR") ? a.Text.Substring(0, a.Text.IndexOf(':')) + " BACK IN SERVICE" : "RELIEVED: " + a.Text; if (r.SimSec < SimSec) list.Add(r); }
            }
            list.Sort(delegate (Alarm x, Alarm y) { return x.SimSec.CompareTo(y.SimSec); });
            Alarms.AddRange(list);
        }

        // the city's load without events or noise, at an hour: what the forecast is made from
        double CityDet(double h)
        {
            double s = 0;
            foreach (Sub b in Subs) s += b.Rating * b.U * ProfType(b.Type, h) * dayAmp - b.PvMwp * SunShape(h) * 0.75;
            return s;
        }
        public double DetLoad(double h) { return CityDet(h) * bigK; }

        // what the market would pay: dear when a lot has to come from gas and imports, cheap when the sun is out
        double DetPrice(double h)
        {
            double load = DetLoad(h);
            double[] m = new double[7]; double pump, exp;
            DispatchCalc(h, load, 0.75, 0.0, m, out pump, out exp);
            double res = Math.Max(0.0, (m[5] + m[6]) / Math.Max(1.0, load));
            double p = 30.0 + 850.0 * Math.Pow(res, 1.4) - 26.0 * SunShape(h) * 0.9 - 22.0 * (pump > 1 ? 1.0 : 0.0);
            return Math.Max(2.0, p);
        }

        double DetCo2(double h)
        {
            double load = DetLoad(h);
            double[] m = new double[7]; double pump, exp;
            DispatchCalc(h, load, 0.75, 0.0, m, out pump, out exp);
            return CarbonOf(m);
        }

        static readonly double[] CarbonFactor = { 12, 24, 40, 11, 330, 490, 380 };
        static double CarbonOf(double[] m)
        {
            double s = 0, t = 0;
            for (int i = 0; i < 7; i++) { s += m[i] * CarbonFactor[i]; t += m[i]; }
            return t > 1.0 ? s / t : 0.0;
        }

        // who produces what to meet the load at an hour: nuclear, river hydro and what the sun and wind give come first;
        // then storage hydro, gas, and imports for the rest; a surplus pumps water uphill and is exported
        void DispatchCalc(double h, double load, double cl, double trip, double[] mix, out double pump, out double export)
        {
            double nuc = Math.Max(0.0, nucCap * 0.94 - trip);
            double river = riverCap * (0.60 + 0.06 * Math.Sin(h / 24.0 * 2.0 * Math.PI + 1.0));
            double solar = SolarSys * SunShape(h) * cl;
            double wind = windCap * (0.28 + 0.18 * Math.Sin(h * 0.55 + 2.0)) ;
            double waste = wasteCap * 0.86;
            double res = load - (nuc + river + solar + wind + waste);
            double stor = 0, gas = 0, imp = 0;
            pump = 0; export = 0;
            if (res > 0)
            {
                stor = Math.Min(res, storeCap * 0.95); res -= stor;
                gas = Math.Min(res * 0.6, gasCap * Prof(GasAv, h)); res -= gas;
                imp = res;
            }
            else
            {
                pump = Math.Min(-res, storeCap * 0.7);
                export = -res - pump;
            }
            mix[0] = nuc; mix[1] = river + stor; mix[2] = solar; mix[3] = wind; mix[4] = waste; mix[5] = gas; mix[6] = imp;
        }

        // ------------------------------------------------------------------ every tick and every second

        // the share of the charging load a substation allows (smart charging backs off as it fills up)
        public float SubFactor(int sub)
        {
            if (sub < 0 || sub >= NS) return 1f;
            return Subs[sub].Fac;
        }

        // when the frequency drops, charging backs off to help
        float FreqFactor()
        {
            if (Frequency >= 49.94) return 1f;
            return (float)Math.Max(0.45, 1.0 - (49.94 - Frequency) / 0.10 * 0.5);
        }

        void StepNet(DateTime now, float dt)
        {
            StepEvents(now);
            float k = Math.Min(1f, dt * 2.5f);
            foreach (Feeder f in Feeders) f.Flow += (f.Target - f.Flow) * k;
            foreach (Sub b in Subs) b.Transfer += (b.TransferT - b.Transfer) * Math.Min(1.0, dt * 1.5);
        }

        // once a second: every substation, the generation, the frequency, the price
        void UpdatePower(bool first)
        {
            double h = Hour;
            // the weather: clouds come and go, the wind picks up and drops
            cloud = Math.Max(0.25, Math.Min(1.0, cloud + (0.78 - cloud) * 0.01 + (rnd.NextDouble() - 0.5) * 0.05));
            sysNoise += (-sysNoise * 0.1 + (rnd.NextDouble() - 0.5) * 0.006);
            double sun = SunShape(h) * cloud;

            double[] raw = new double[NS];
            for (int i = 0; i < NS; i++)
            {
                Sub b = Subs[i];
                b.Noise += -b.Noise * 0.05 + (rnd.NextDouble() - 0.5) * 0.012;
                b.Stress += (b.StressT - b.Stress) * 0.35;
                b.Base = b.Rating * b.U * ProfType(b.Type, h) * dayAmp * (1.0 + b.Noise);
                b.Pv = b.PvMwp * sun;
                double ev = 0;
                foreach (int si in b.Sites) ev += Sites[si].LoadKw / 1000.0;
                b.Ev = ev;
                raw[i] = Math.Max(-0.5 * b.Rating, b.Base * (1.0 + b.Stress) - b.Pv + ev);   // below zero: the sun feeds more than the area uses
            }
            // a substation near its limit hands part of its load to the neighbour with most room, over a tie line
            double[] adj = new double[NS];
            for (int i = 0; i < NS; i++) { Subs[i].TransferT = 0.0; Subs[i].TieTo = -1; }
            for (int i = 0; i < NS; i++)
            {
                Sub b = Subs[i];
                if (raw[i] / b.Rating < 1.0) continue;
                int bj = -1; double bp = 1.0;
                foreach (int fi in adjF[i])
                {
                    Feeder f = Feeders[fi];
                    if (f.Tripped) continue;
                    int j = f.A == i ? f.B : f.A;
                    if (j >= NS) continue;
                    double pj = (raw[j] + adj[j]) / Subs[j].Rating;
                    if (pj < bp) { bp = pj; bj = j; }
                }
                if (bj < 0 || bp > 0.82) continue;
                double amt = Math.Min(raw[i] - 0.93 * b.Rating, Math.Min(0.3 * b.Rating, 0.85 * Subs[bj].Rating - raw[bj] - adj[bj]));
                if (amt <= 0.2) continue;
                adj[i] -= amt; adj[bj] += amt;
                b.TransferT = amt; b.TieTo = bj;
            }
            double city = 0;
            double[] net = new double[NS + NI];
            for (int i = 0; i < NS; i++)
            {
                Sub b = Subs[i];
                b.Load = raw[i] + adj[i];
                b.Pct = b.Load / b.Rating;
                // smart charging: above 85% the charge points are asked to back off, down to 40% at the limit
                float want = (float)Math.Max(0.4, Math.Min(1.0, 1.0 - Math.Max(0.0, b.Pct - 0.85) / 0.15 * 0.6));
                b.Fac += (want - b.Fac) * 0.4f;
                net[i] = b.Load;
                city += b.Load;
            }
            CityMw = city;
            SolveTree(net);
            // the tie line that carries a transferred load shows it
            foreach (Feeder f in Feeders)
            {
                if (!f.Tie) continue;
                double t = 0;
                if (f.A < NS && Subs[f.A].TieTo == f.B) t = Subs[f.A].Transfer;
                else if (f.B < NS && Subs[f.B].TieTo == f.A) t = -Subs[f.B].Transfer;
                f.Target = t;
            }

            // the system: the city is a part of it
            LoadMw = Math.Max(1.0, city * bigK * (1.0 + sysNoise));
            ForecastMw = DetLoad(h);
            double trip = tripLoss;
            double pump, exp; double[] tgt = new double[7];
            DispatchCalc(h, LoadMw, cloud, trip, tgt, out pump, out exp);
            for (int i = 0; i < 7; i++)
            {
                if (first) mixSmooth[i] = tgt[i];
                else mixSmooth[i] += (tgt[i] - mixSmooth[i]) * (i == 0 ? 0.6 : 0.3);
            }
            pumpSmooth = first ? pump : pumpSmooth + (pump - pumpSmooth) * 0.3;
            // the rest is imported or exported, so what comes in always equals what goes out
            double others = 0;
            for (int i = 0; i < 6; i++) others += mixSmooth[i];
            double bal = LoadMw + pumpSmooth - others;
            for (int i = 0; i < 6; i++) Mix[i] = mixSmooth[i];
            Mix[6] = Math.Max(0.0, bal); Export = Math.Max(0.0, -bal); Pump = pumpSmooth;
            GenMw = 0;
            for (int i = 0; i < 7; i++) GenMw += Mix[i];
            double fr = 0.34 + 0.05 * Math.Sin(SimSec * 0.0004), de = 0.30 + 0.04 * Math.Sin(SimSec * 0.0003 + 1), it = 0.22, at = 1.0 - fr - de - it;
            double net2 = Mix[6] - Export;
            CrossBorder[0] = net2 * fr; CrossBorder[1] = net2 * de; CrossBorder[2] = net2 * it; CrossBorder[3] = net2 * at;
            Co2 = CarbonOf(Mix);

            // the plants out on the map
            for (int i = 0; i < PlantOut.Length; i++)
            {
                double cap = PlantCap[i], f = 0;
                switch (PlantCat[i])
                {
                    case 0: f = 0.94; break;
                    case 1: f = plantStore[i] ? Math.Max(0.0, Math.Min(1.0, (Mix[1] - riverCap * (0.60 + 0.06 * Math.Sin(h / 24.0 * 2.0 * Math.PI + 1.0))) / Math.Max(1.0, storeCap))) : 0.60 + 0.06 * Math.Sin(h / 24.0 * 2.0 * Math.PI + 1.0); break;
                    case 2: f = sun; break;
                    case 3: f = 0.28 + 0.18 * Math.Sin(h * 0.55 + 2.0); break;
                    case 4: f = 0.86; break;
                    case 5: f = Mix[5] / Math.Max(1.0, gasCap); break;
                }
                double o = cap * f;
                if (Ev != null && Ev.Kind == 1 && Ev.Plant == i) o = Math.Max(0.0, o - tripLoss);
                PlantOut[i] = (float)Math.Max(0.0, o);
            }
            foreach (Infeed inf in Ins)
            {
                double g = 0;
                foreach (int pi in inf.Plants) g += PlantOut[pi];
                inf.GenMw = g;
            }

            // price and frequency
            priceNoise += -priceNoise * 0.1 + (rnd.NextDouble() - 0.5) * 3.0;
            double res = Math.Max(0.0, (Mix[5] + Mix[6]) / Math.Max(1.0, LoadMw));
            double bump = (Ev != null && Ev.Kind == 1) ? 45.0 * Math.Min(1.0, tripLoss / 300.0) : 0.0;
            Price = Math.Max(1.0, 30.0 + 850.0 * Math.Pow(res, 1.4) - 26.0 * sun * 0.9 - 22.0 * (Pump > 1 ? 1.0 : 0.0) + priceNoise + bump);
            double dip = 0;
            if (Ev != null && Ev.Kind == 1)
            {
                double a = Ev.Age - 0.5;
                if (a > 0) dip = -Math.Min(0.30, Ev.Mw * 0.00048) * (1.0 - Math.Exp(-a / 1.2)) * Math.Exp(-a / 15.0);
            }
            freqNoise += -freqNoise * 0.12 + (rnd.NextDouble() - 0.5) * 0.012;
            Frequency = 50.0 + Math.Max(-0.35, Math.Min(0.1, freqNoise + dip + (Pump > 1 ? 0.0 : 0.0)));
            Bess = Math.Max(-80.0, Math.Min(80.0, (50.0 - Frequency) * 1900.0));
            double rail = 0;
            foreach (Train t in Trains) rail += t.Mw;
            RailMw = rail;
        }

        // a sample for every graph
        void SamplePower()
        {
            double h = Hour;
            int hr = (int)h;
            if (hr != curHour)
            {
                if (curHour >= 0 && hourN > 0) { HourMw[curHour] = (float)(hourSum / hourN / 1000.0); HourLive[curHour] = true; }
                if (hr < curHour)
                {
                    // a new day: counters start again and the day curves are empty
                    for (int i = 0; i < 24; i++) HourLive[i] = false;
                    for (int q = 0; q < 96; q++) { PriceNow[q] = double.NaN; Co2Now[q] = double.NaN; }
                    EnergyToday = 0; SessionsToday = 0;
                }
                curHour = hr; hourSum = 0; hourN = 0;
            }
            UpdatePower(false);
            hourSum += ChargeKw; hourN++;
            HourMw[hr] = (float)(hourSum / hourN / 1000.0); HourLive[hr] = true; hourRec[hr] = true;
            int qi = Math.Min(95, (int)(h * 4.0));
            PriceNow[qi] = Price; Co2Now[qi] = Co2;
            for (int i = 0; i < UtilSites.Length; i++)
            {
                Site s = Sites[UtilSites[i]];
                double bf = (s.Busy + s.Queue.Count) / (double)s.Cn.Length;
                Util[i][hr] += (float)((Math.Min(1.0, bf) - Util[i][hr]) * 0.12);
            }
            double maxPct = 0;
            foreach (Sub b in Subs) { b.Hist.Push(b.Pct * 100.0); maxPct = Math.Max(maxPct, b.Pct); }

            sLoad.Push(LoadMw); sFore.Push(ForecastMw); sGen.Push(GenMw); sFreq.Push(Frequency); sPrice.Push(Price); sCo2.Push(Co2);
            for (int i = 0; i < 7; i++) sMix[i].Push(Mix[i]);
            sExport.Push(Export + Pump); sBess.Push(Bess); sCurtail.Push(CurtailKw / 1000.0); sCity.Push(CityMw); sRail.Push(RailMw);
            sAc.Push(AcKw / 1000.0); sDc.Push(DcKw / 1000.0); sTot.Push(ChargeKw / 1000.0); sActive.Push(ChargingNow); sQueue.Push(QueuedNow);
            sPer15.Push(SessionsPer15); sMsgs.Push(MsgRate); sSubMax.Push(maxPct * 100.0); sDemand.Push(DemandKw / 1000.0);
            sRenew.Push((Mix[1] + Mix[2] + Mix[3] + Mix[4] + Mix[0]) / Math.Max(1.0, GenMw) * 100.0);
        }

        // ------------------------------------------------------------------ events

        void StepEvents(DateTime now)
        {
            if (Ev == null)
            {
                if (!warming && now >= nextEvent) NewEvent(now);
                return;
            }
            double age = Ev.Age;
            if (Ev.Kind == 0)
            {
                // the load builds up over ten seconds, holds, and eases off for the last ten
                Sub b = Subs[Ev.Sub];
                double up = Pal.Smooth((float)(age / 10.0)), down = Pal.Smooth((float)((age - (Ev.Dur - 12.0)) / 10.0));
                b.StressT = Ev.Mw * up * (1.0 - down);
            }
            else if (Ev.Kind == 1)
            {
                double up = Pal.Smooth((float)(age / 3.0)), down = Pal.Smooth((float)((age - (Ev.Dur - 6.0)) / 14.0));
                tripLoss = Ev.Mw * up * (1.0 - down);
            }
            else if (Ev.Kind == 2)
            {
                Feeder f = Feeders[Ev.Feeder];
                bool out1 = age > 1.5 && age < Ev.Dur - 6.0;
                if (f.Tripped != out1) { f.Tripped = out1; if (!out1) { AddFeed("[OK] FEEDER " + Ev.Detail + " BACK IN SERVICE"); AddAlarm(0, "FEEDER " + Ev.Detail + " RESTORED"); } }
            }
            if (age > Ev.Dur)
            {
                if (Ev.Kind == 0) { Subs[Ev.Sub].StressT = 0; AddFeed("[OK] " + Subs[Ev.Sub].Id + " LOAD BACK TO " + (int)(Subs[Ev.Sub].Pct * 100) + "%, RELIEF COMPLETE"); AddAlarm(0, Subs[Ev.Sub].Id + " LOAD RELIEVED"); }
                if (Ev.Kind == 1) { tripLoss = 0; AddFeed("[OK] " + Ev.Detail + " BACK ONLINE, RAMPING UP"); AddAlarm(0, Ev.Detail + " BACK ONLINE"); }
                if (Ev.Kind == 2) Feeders[Ev.Feeder].Tripped = false;
                Ev = null;
                double gap = Dbg.EventGap > 0 ? Dbg.EventGap : (Hour >= 16.5 && Hour <= 21.5 ? 30 + rnd.NextDouble() * 35 : 55 + rnd.NextDouble() * 60);
                nextEvent = now.AddSeconds(gap);
            }
        }

        void NewEvent(DateTime now)
        {
            bool eve = Hour >= 16.5 && Hour <= 21.5;
            int roll = rnd.Next(100);
            int kind = roll < (eve ? 55 : 38) ? 0 : roll < (eve ? 78 : 72) ? 1 : 2;
            if (Dbg.EventKind >= 0) kind = Dbg.EventKind;
            Evt e = new Evt();
            e.Start = now; e.Seq = ++EvSeq;
            if (kind == 1)
            {
                // the big plants: a unit drops out
                List<int> cand = new List<int>();
                for (int i = 0; i < City.Plants.Count; i++) if (City.Plants[i].Outside && PlantCap[i] >= 200f && (PlantCat[i] == 0 || PlantCat[i] == 5 || PlantCat[i] == 1)) cand.Add(i);
                if (cand.Count == 0) kind = 0;
                else
                {
                    int pi = cand[rnd.Next(cand.Count)];
                    e.Kind = 1; e.Plant = pi; e.Mw = (float)Math.Min(PlantCap[pi] * 0.5, 600.0) ;
                    e.Dur = 40; e.Detail = (City.Plants[pi].Name.Length > 0 ? City.Plants[pi].Name.ToUpperInvariant() : City.Plants[pi].Source.ToUpperInvariant() + " PLANT");
                    e.Title = "PLANT TRIP";
                    AddFeed("[FAULT] " + e.Detail + " TRIPPED: " + (int)e.Mw + " MW LOST");
                    AddFeed("[GRID] FREQUENCY FALLING. PRIMARY RESERVE, BATTERIES AND SMART CHARGING RESPOND");
                    AddAlarm(2, e.Detail + " TRIP -" + (int)e.Mw + " MW");
                }
            }
            if (kind == 2)
            {
                List<int> cand = new List<int>();
                for (int i = 0; i < Feeders.Length; i++) if (Feeders[i].InTree && !Feeders[i].Hv && Math.Abs(Feeders[i].Target) > 4.0 && Feeders[i].A < NS && Feeders[i].B < NS) cand.Add(i);
                cand.Sort(delegate (int a, int b) { return Math.Abs(Feeders[b].Target).CompareTo(Math.Abs(Feeders[a].Target)); });
                if (cand.Count == 0) kind = 0;
                else
                {
                    int fi = cand[rnd.Next(Math.Min(8, cand.Count))];
                    e.Kind = 2; e.Feeder = fi; e.Mw = (float)Math.Abs(Feeders[fi].Target); e.Dur = 36;
                    e.Detail = Subs[Feeders[fi].A].Id + " - " + Subs[Feeders[fi].B].Id;
                    e.Title = "FEEDER TRIP";
                    AddFeed("[FAULT] FEEDER " + e.Detail + " TRIPPED, " + (int)e.Mw + " MW REROUTED");
                    AddAlarm(2, "FEEDER " + e.Detail + " TRIP");
                }
            }
            if (kind == 0)
            {
                // a substation with charge points on it, that is already busy
                List<int> cand = new List<int>();
                for (int i = 0; i < NS; i++) if (Subs[i].Sites.Count > 0) cand.Add(i);
                if (cand.Count == 0) for (int i = 0; i < NS; i++) cand.Add(i);
                // the busy ones, and the ones with a lot of charging behind them
                cand.Sort(delegate (int a, int b) { return SubScore(b).CompareTo(SubScore(a)); });
                int si = cand[rnd.Next(Math.Min(5, cand.Count))];
                Sub sb = Subs[si];
                double basePct = Math.Max(0.25, sb.Base / sb.Rating);
                e.Kind = 0; e.Sub = si; e.Mw = (float)Math.Max(0.12, Math.Min(0.65, 1.04 / basePct - 1.0)); e.Dur = 44;
                e.Title = eve ? "EVENING PEAK" : "LOAD SPIKE";
                e.Detail = (sb.Name.Length > 0 ? sb.Name.ToUpperInvariant() : sb.Id);
                AddFeed("[WARN] " + e.Title + " AT SUBSTATION " + e.Detail + ": LOAD RISING");
                AddAlarm(1, e.Title + " " + e.Detail);
            }
            Ev = e;
        }

        double SubScore(int i)
        {
            double caps = 0;
            foreach (int si in Subs[i].Sites) caps += Sites[si].Cn.Length;
            return Subs[i].Base / Subs[i].Rating + 0.02 * Math.Min(60.0, caps) - 0.00015 * (Math.Abs(Subs[i].X) + Math.Abs(Subs[i].Y));
        }

        // the substation load the map and the dashboards agree on
        public Sub BusiestSub()
        {
            Sub best = null;
            foreach (Sub b in Subs) if (best == null || b.Pct > best.Pct) best = b;
            return best;
        }
    }
}
