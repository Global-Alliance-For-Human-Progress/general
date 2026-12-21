// The world: its countries, cities and the highways between them, all made up (the terrain is Terrain.cs). The
// world is generated the same way every time, so the same cities are in the same places. Positions are
// Mercator metres (see Merc).
using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;

namespace HackerLock
{
    static class Merc
    {
        public const double R = 6378137.0;
        public static float X(double lon) { return (float)(R * lon * Math.PI / 180.0); }
        public static float Y(double lat)
        {
            lat = Math.Max(-84.0, Math.Min(84.0, lat));
            return (float)(R * Math.Log(Math.Tan(Math.PI / 4.0 + lat * Math.PI / 360.0)));
        }
        public static double Lon(float x) { return x / R * 180.0 / Math.PI; }
        public static double Lat(float y) { return (2.0 * Math.Atan(Math.Exp(y / R)) - Math.PI / 2.0) * 180.0 / Math.PI; }
        // the same in double, for where float is not precise enough
        public static double XD(double lon) { return R * lon * Math.PI / 180.0; }
        public static double YD(double lat) { lat = Math.Max(-84.0, Math.Min(84.0, lat)); return R * Math.Log(Math.Tan(Math.PI / 4.0 + lat * Math.PI / 360.0)); }
        public static double LonD(double x) { return x / R * 180.0 / Math.PI; }
        public static double LatD(double y) { return (2.0 * Math.Atan(Math.Exp(y / R)) - Math.PI / 2.0) * 180.0 / Math.PI; }
    }

    class WCountry
    {
        public string Iso, Name;
        public int Region;
    }

    class WCity
    {
        public string Name, Iso;
        public double Lat, Lon;
        public float X, Y;
        public long Pop;
        public bool Capital, Home;
        public int Idx;
        public uint Seed;
        public float Ru;               // the radius of the built up area in metres (the street map covers it)
        public float[] Shape;          // how far out the edge of the built up area is in 64 directions, as a fraction of Ru
        public WCountry Country;

        // the edge of the built up area at a bearing (radians, 0 east, counter clockwise), in metres
        public float Edge(double ang)
        {
            double t = ang / (2 * Math.PI) * Shape.Length;
            t = ((t % Shape.Length) + Shape.Length) % Shape.Length;
            int i = (int)t, j = (i + 1) % Shape.Length; double f = t - i;
            return (float)((Shape[i] * (1 - f) + Shape[j] * f) * Ru);
        }
    }

    // a highway between two cities, as points in Mercator metres
    class WRoad
    {
        public WCity A, B;
        public double[] X, Y;
        public int Cls;                // 0 motorway, 1 main road
    }

    static class NameGen
    {
        static readonly string[] On = { "b", "br", "c", "ch", "d", "dr", "f", "fr", "g", "gr", "h", "j", "k", "kr", "l", "m", "n", "p", "pr", "r", "s", "sh", "st", "t", "tr", "v", "w", "z", "th", "kh", "br", "mar", "sel", "tan" };
        static readonly string[] Vo = { "a", "e", "i", "o", "u", "a", "e", "o", "ai", "ou", "ea", "ia", "a", "o" };
        static readonly string[] Co = { "", "", "", "n", "r", "l", "s", "m", "th", "k", "nd", "rt", "ng", "x", "sk", "n", "r" };
        static readonly string[] Trees = { "Oak", "Maple", "Cedar", "Elm", "Pine", "Birch", "Willow", "Linden", "Ash", "Poplar", "Chestnut", "Spruce", "Alder", "Hazel", "Walnut", "Aspen" };
        static readonly string[] Plain = { "Market", "Station", "Bridge", "Harbour", "Mill", "Church", "School", "Garden", "Park", "Castle", "Hill", "River", "Lake", "Meadow", "Forest", "Union", "Victory", "Liberty", "Central", "Canal", "Cathedral", "Orchard" };
        static readonly string[] Kinds = { "Street", "Avenue", "Road", "Lane", "Boulevard", "Drive", "Way", "Place", "Terrace", "Row" };

        static string Cap(string s) { return s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s.Substring(1); }

        public static string Word(Random r, int syll)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < syll; i++)
            {
                sb.Append(On[r.Next(On.Length)]);
                sb.Append(Vo[r.Next(Vo.Length)]);
                if (i == syll - 1 || r.Next(3) == 0) sb.Append(Co[r.Next(Co.Length)]);
            }
            return Cap(sb.ToString());
        }

        public static string City(Random r)
        {
            string w = Word(r, 2 + r.Next(2));
            int k = r.Next(18);
            if (k == 0) return "Port " + w;
            if (k == 1) return "New " + w;
            if (k == 2) return "St " + w;
            if (k == 3) return w + " Falls";
            if (k == 4) return "Mount " + w;
            return w;
        }

        public static string Country(Random r)
        {
            string[] ends = { "ia", "land", "stan", "ar", "ora", "ania", "ica", "or", "ium", "ia", "uay", "ea" };
            string w = Word(r, 1 + r.Next(2));
            if (w.EndsWith("a") || w.EndsWith("e") || w.EndsWith("i") || w.EndsWith("o") || w.EndsWith("u")) w = w.Substring(0, w.Length - 1);
            return w + ends[r.Next(ends.Length)];
        }

        public static string Street(Random r)
        {
            int k = r.Next(10);
            string kind = Kinds[r.Next(Kinds.Length)];
            if (k < 4) return Trees[r.Next(Trees.Length)] + " " + kind;
            if (k < 7) return Plain[r.Next(Plain.Length)] + " " + kind;
            if (k < 9) return Word(r, 2) + " " + kind;
            return (1 + r.Next(60)) + "th " + kind;
        }

        public static string District(Random r)
        {
            int k = r.Next(8);
            string w = Word(r, 2);
            if (k == 0) return w + " Heights";
            if (k == 1) return "North " + w;
            if (k == 2) return w + " Park";
            if (k == 3) return "Old " + w;
            if (k == 4) return w + "ville";
            return w;
        }
    }

    class WorldData
    {
        public readonly List<WCountry> Countries = new List<WCountry>();
        public readonly List<WCity> Cities = new List<WCity>();
        public readonly List<WRoad> Roads = new List<WRoad>();
        public WCity HomeCity;

        // how many people live in the city of this rank (the biggest first)
        public static double PopOfRank(int k)
        {
            if (k < 900) return 38e6 * Math.Pow(k + 1, -0.56);
            return 38e6 * Math.Pow(901, -0.56) * Math.Pow(k / 900.0, -1.1);
        }

        public static float RadiusOf(long pop) { return (float)Math.Max(1500.0, Math.Min(6000.0, 1300.0 + 1500.0 * Math.Sqrt(pop / 1e6))); }

        public static WorldData Generate()
        {
            WorldData w = new WorldData();
            Random rnd = new Random(20261221);
            const int Cand = 36000, Total = 2200;

            // places a city could be: on land, better by the coast or a river, on low ground, and not too cold
            double[] cLon = new double[Cand], cLat = new double[Cand], cScore = new double[Cand];
            for (int i = 0; i < Cand; i++)
            {
                double z = rnd.NextDouble() * 2 - 1;
                cLat[i] = Math.Asin(z); cLon[i] = (rnd.NextDouble() - 0.5) * 2 * Math.PI;
                cScore[i] = rnd.NextDouble();
            }
            Parallel.For(0, Cand, delegate (int i)
            {
                double lon = cLon[i], lat = cLat[i], x, y, z;
                Terrain.Vec(lon, lat, out x, out y, out z);
                double e = Terrain.Elev(lon, lat, x, y, z, 15000);
                double deg = Math.Abs(lat) * 180 / Math.PI;
                if (e < 0.04 || e > 0.80 || deg > 74) { cScore[i] = -1; return; }
                double sc = 0.5 * cScore[i];
                // coast: water within about 60 km
                bool coast = false;
                for (int k = 0; k < 6 && !coast; k++)
                {
                    double a = k * Math.PI / 3, d = 60000.0 / Terrain.R;
                    double lo2 = lon + Math.Cos(a) * d / Math.Max(0.2, Math.Cos(lat)), la2 = lat + Math.Sin(a) * d;
                    if (la2 > 1.5 || la2 < -1.5) continue;
                    if (Terrain.Elev(lo2, la2, 15000) < 0) coast = true;
                }
                if (coast) sc += 0.9;
                double wd; double rd = Terrain.RiverDist(x, y, z, 0, out wd);
                double wd1; double rd1 = Terrain.RiverDist(x, y, z, 1, out wd1);
                if (rd < 25000 || rd1 < 15000) sc += 0.5;
                sc += 0.4 * (1.0 - Math.Min(1.0, e / 0.6));
                sc += 0.3 * Math.Max(-0.4, Math.Min(0.6, Terrain.Wet(lon, lat, x, y, z, 15000)));
                sc -= 0.8 * Terrain.Smooth(50, 74, deg);
                cScore[i] = sc;
            });
            List<int> order = new List<int>();
            for (int i = 0; i < Cand; i++) if (cScore[i] > -0.5) order.Add(i);
            order.Sort(delegate (int a, int b) { return cScore[b].CompareTo(cScore[a]); });

            // cities, the most important first, kept apart (far apart for the big ones)
            List<double[]> placed = new List<double[]>();
            int[] roundCount = { 22, 70, 210, Total };
            double[] roundKm = { 950, 520, 270, 110 };
            for (int rd = 0; rd < roundCount.Length; rd++)
            {
                double minDot = Math.Cos(roundKm[rd] * 1000.0 / Terrain.R);
                foreach (int i in order)
                {
                    if (placed.Count >= roundCount[rd]) break;
                    double x, y, z; Terrain.Vec(cLon[i], cLat[i], out x, out y, out z);
                    bool ok = true;
                    for (int k = 0; k < placed.Count; k++)
                        if (placed[k][0] * x + placed[k][1] * y + placed[k][2] * z > minDot) { ok = false; break; }
                    if (!ok) continue;
                    placed.Add(new double[] { x, y, z, cLon[i], cLat[i] });
                }
            }

            // names, countries, sizes
            HashSet<string> names = new HashSet<string>();
            Dictionary<int, WCountry> countries = new Dictionary<int, WCountry>();
            HashSet<string> isos = new HashSet<string>();
            for (int k = 0; k < placed.Count; k++)
            {
                double[] p = placed[k];
                WCity c = new WCity();
                c.Idx = k; c.Lon = p[3] * 180 / Math.PI; c.Lat = p[4] * 180 / Math.PI;
                c.X = Merc.X(c.Lon); c.Y = Merc.Y(c.Lat);
                c.Pop = (long)(PopOfRank(k) * (0.92 + 0.16 * rnd.NextDouble()));
                Random nr = new Random(1000 + k * 7919);
                string nm = NameGen.City(nr);
                for (int t = 0; names.Contains(nm) && t < 50; t++) nm = NameGen.City(nr);
                names.Add(nm); c.Name = nm;
                c.Seed = (uint)(k * 2654435761u + 12345u);
                c.Ru = RadiusOf(c.Pop);
                c.Shape = new float[64];
                for (int a = 0; a < 64; a++)
                {
                    double th = a * 2 * Math.PI / 64;
                    double sx = Math.Cos(th) * 1.3, sy = Math.Sin(th) * 1.3;
                    double f = 1.0 + 0.30 * Terrain.Noise(sx + 3.1, sy + 7.7, c.Seed % 977 * 0.013, c.Seed) + 0.12 * Terrain.Noise(sx * 3 + 1.7, sy * 3, c.Seed % 313 * 0.02, c.Seed ^ 0x77u);
                    c.Shape[a] = (float)Math.Max(0.62, Math.Min(1.40, f));
                }
                double bd; int reg = Terrain.Region(p[0], p[1], p[2], out bd);
                WCountry co;
                if (!countries.TryGetValue(reg, out co))
                {
                    co = new WCountry(); co.Region = reg;
                    Random cr = new Random(reg);
                    string cn = NameGen.Country(cr);
                    for (int t = 0; names.Contains(cn) && t < 50; t++) cn = NameGen.Country(cr);
                    names.Add(cn); co.Name = cn;
                    string iso = (cn.Substring(0, 1) + cn.Substring(Math.Min(cn.Length - 1, 1 + cr.Next(Math.Max(1, cn.Length - 1))), 1)).ToUpperInvariant();
                    for (int t = 0; isos.Contains(iso) && t < 200; t++) iso = ((char)('A' + cr.Next(26))).ToString() + (char)('A' + cr.Next(26));
                    isos.Add(iso); co.Iso = iso;
                    countries[reg] = co; w.Countries.Add(co);
                    c.Capital = true;
                }
                c.Country = co; c.Iso = co.Iso;
                w.Cities.Add(c);
            }
            // the first (biggest) city of each country is its capital: they were placed biggest first, so that is the city that created it
            w.HomeCity = w.Cities[Math.Min(30, w.Cities.Count - 1)];
            w.HomeCity.Home = true;
            w.MakeRoads();
            return w;
        }

        // highways: every city to its nearest neighbours on the same land, where the way is dry
        void MakeRoads()
        {
            int n = Cities.Count;
            double[][] v = new double[n][];
            for (int i = 0; i < n; i++) { double x, y, z; Terrain.Vec(Cities[i].Lon * Math.PI / 180, Cities[i].Lat * Math.PI / 180, out x, out y, out z); v[i] = new double[] { x, y, z }; }
            List<int[]>[] cand = new List<int[]>[n];
            Parallel.For(0, n, delegate (int i)
            {
                List<double[]> near = new List<double[]>();
                for (int j = 0; j < n; j++)
                {
                    if (j == i) continue;
                    double d = Math.Acos(Math.Max(-1, Math.Min(1, v[i][0] * v[j][0] + v[i][1] * v[j][1] + v[i][2] * v[j][2]))) * Terrain.R;
                    if (d < 1100000.0) near.Add(new double[] { d, j });
                }
                near.Sort(delegate (double[] a, double[] b) { return a[0].CompareTo(b[0]); });
                List<int[]> ok = new List<int[]>();
                for (int k = 0; k < near.Count && k < 7 && ok.Count < 4; k++)
                {
                    int j = (int)near[k][1];
                    if (DryWay(Cities[i], Cities[j], near[k][0])) ok.Add(new int[] { i, j });
                }
                cand[i] = ok;
            });
            // the shortest links first; each is built if it joins two parts not yet joined, or is a short extra link
            List<double[]> edges = new List<double[]>();
            HashSet<long> seen = new HashSet<long>();
            for (int i = 0; i < n; i++)
                foreach (int[] e in cand[i])
                {
                    int a = Math.Min(e[0], e[1]), b = Math.Max(e[0], e[1]);
                    long key = ((long)a << 20) | (long)b;
                    if (!seen.Add(key)) continue;
                    double d = Math.Acos(Math.Max(-1, Math.Min(1, v[a][0] * v[b][0] + v[a][1] * v[b][1] + v[a][2] * v[b][2]))) * Terrain.R;
                    edges.Add(new double[] { d, a, b });
                }
            edges.Sort(delegate (double[] a, double[] b) { return a[0].CompareTo(b[0]); });
            int[] uf = new int[n];
            for (int i = 0; i < n; i++) uf[i] = i;
            int[] deg = new int[n];
            foreach (double[] e in edges)
            {
                int a = (int)e[1], b = (int)e[2];
                int ra = Find(uf, a), rb = Find(uf, b);
                bool join = ra != rb;
                bool extra = !join && e[0] < 330000.0 && deg[a] < 3 && deg[b] < 3 && ((a * 31 + b * 17) % 3 != 0);
                if (!join && !extra) continue;
                if (join) uf[ra] = rb;
                deg[a]++; deg[b]++;
                Roads.Add(MakeRoad(Cities[a], Cities[b], e[0]));
            }
        }

        static int Find(int[] uf, int a) { while (uf[a] != a) { uf[a] = uf[uf[a]]; a = uf[a]; } return a; }

        // a point on the way between two cities: along the great circle, with a gentle sideways wander (the same every time)
        static void WayPoint(WCity a, WCity b, double len, double t, out double lon, out double lat)
        {
            double[] p = WorldOverlay.Slerp(a.Lat, a.Lon, b.Lat, b.Lon, t);
            double sway = 0.05 * len * Math.Sin(t * Math.PI);
            double side = sway * Terrain.Noise(t * 5.3 + a.Idx * 0.37, b.Idx * 0.11, 1.9, 0x3c6ef372u) * 1.4;
            double brg = WorldOverlay.Bearing(p[0], p[1], b.Lat, b.Lon) + 90.0;
            double d = side / Terrain.R, br = brg * Math.PI / 180, la = p[0] * Math.PI / 180, lo = p[1] * Math.PI / 180;
            double la2 = Math.Asin(Math.Sin(la) * Math.Cos(d) + Math.Cos(la) * Math.Sin(d) * Math.Cos(br));
            double lo2 = lo + Math.Atan2(Math.Sin(br) * Math.Sin(d) * Math.Cos(la), Math.Cos(d) - Math.Sin(la) * Math.Sin(la2));
            lat = la2 * 180 / Math.PI; lon = lo2 * 180 / Math.PI;
        }

        static bool DryWay(WCity a, WCity b, double len)
        {
            int steps = (int)Math.Max(4, len / 12000.0), wet = 0, run = 0, worst = 0;
            for (int s = 1; s < steps; s++)
            {
                double lon, lat; WayPoint(a, b, len, s / (double)steps, out lon, out lat);
                if (Terrain.Elev(lon * Math.PI / 180, lat * Math.PI / 180, 8000) < 0.0) { wet++; run++; worst = Math.Max(worst, run); }
                else run = 0;
            }
            return worst <= 1 && wet <= Math.Max(1, steps / 12);
        }

        static WRoad MakeRoad(WCity a, WCity b, double len)
        {
            WRoad r = new WRoad();
            r.A = a; r.B = b; r.Cls = (a.Pop > 2500000 && b.Pop > 2500000) ? 0 : 1;
            int steps = (int)Math.Max(4, len / 10000.0);
            r.X = new double[steps + 1]; r.Y = new double[steps + 1];
            for (int s = 0; s <= steps; s++)
            {
                double lon, lat;
                if (s == 0) { lon = a.Lon; lat = a.Lat; }
                else if (s == steps) { lon = b.Lon; lat = b.Lat; }
                else WayPoint(a, b, len, s / (double)steps, out lon, out lat);
                r.X[s] = Merc.XD(lon); r.Y[s] = Merc.YD(lat);
            }
            return r;
        }

        public static bool IsLand(double lat, double lon)
        {
            return Terrain.Elev(lon * Math.PI / 180, lat * Math.PI / 180, 8000) > 0.0;
        }
    }
}
