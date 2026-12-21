// Makes a city up: where the water is comes from the world's terrain, the main roads are the highways the world map
// shows, and the rest grows out of districts (each with its own street grid) into a connected street network, with
// lots and buildings along the streets. The same city always comes out the same, and the world map at lower zoom
// shows the same footprint, highways and coast.
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace HackerLock
{
    static class CityGen
    {
        public static City Generate(WorldData world, WCity wc)
        {
            City c = new City(wc);
            new Gen(world, wc, c).Run();
            return c;
        }

        class Dist { public int Id, Type; public double X, Y, Th, S, Cs, Sn; }

        class Gen
        {
            readonly WorldData world; readonly WCity wc; readonly City city;
            readonly Random rnd;
            readonly double Ru, cosL0, mx0, my0;

            // the water
            const double GCell = 40.0;
            double gExt; int gN;
            float[] gE, gR;

            // the districts
            readonly List<Dist> dists = new List<Dist>();

            // the street graph
            readonly List<double> nx = new List<double>(), ny = new List<double>();
            readonly List<List<int>> adj = new List<List<int>>();
            readonly List<int> ea = new List<int>(), eb = new List<int>(), enm = new List<int>();
            readonly List<byte> ecl = new List<byte>();
            readonly Dictionary<long, List<int>> eGrid = new Dictionary<long, List<int>>(), nGrid = new Dictionary<long, List<int>>();
            readonly List<string> names = new List<string>();
            readonly Dictionary<long, int> lineNames = new Dictionary<long, int>();
            const double EC = 80.0, NC = 40.0;

            public Gen(WorldData w, WCity c0, City c)
            {
                world = w; wc = c0; city = c; Ru = c0.Ru; cosL0 = c.CosL0; mx0 = c.Mx0; my0 = c.My0;
                rnd = new Random((int)(c0.Seed & 0x7fffffff));
            }

            // ------------------------------------------------------------------ the land

            void BuildWet()
            {
                gExt = Ru * 1.5 + 400.0;
                gN = (int)(2 * gExt / GCell) + 2;
                gE = new float[gN * gN]; gR = new float[gN * gN];
                Parallel.For(0, gN, delegate (int j)
                {
                    for (int i = 0; i < gN; i++)
                    {
                        double x = -gExt + i * GCell, y = -gExt + j * GCell;
                        double lon = Merc.LonD(mx0 + x / cosL0) * Math.PI / 180, lat = Merc.LatD(my0 + y / cosL0) * Math.PI / 180;
                        double px, py, pz; Terrain.Vec(lon, lat, out px, out py, out pz);
                        double e = Terrain.Elev(lon, lat, px, py, pz, GCell);
                        double sd = 1e6;
                        if (e > 0)
                            for (int k = 0; k < 2; k++)
                            {
                                double rw, rd = Terrain.RiverDist(px, py, pz, k, out rw);
                                sd = Math.Min(sd, rd - rw * 0.5);
                            }
                        gE[j * gN + i] = (float)e; gR[j * gN + i] = (float)sd;
                    }
                });
            }

            bool Wet(double x, double y)
            {
                double fx = (x + gExt) / GCell, fy = (y + gExt) / GCell;
                if (fx < 0) fx = 0; if (fy < 0) fy = 0; if (fx > gN - 1.001) fx = gN - 1.001; if (fy > gN - 1.001) fy = gN - 1.001;
                int i = (int)fx, j = (int)fy; double tx = fx - i, ty = fy - j;
                int k = j * gN + i;
                double e = (gE[k] * (1 - tx) + gE[k + 1] * tx) * (1 - ty) + (gE[k + gN] * (1 - tx) + gE[k + gN + 1] * tx) * ty;
                if (e <= 0) return true;
                double r = Math.Min(Math.Min(gR[k], gR[k + 1]), Math.Min(gR[k + gN], gR[k + gN + 1]));
                return r < 2.0;
            }

            bool WetLine(double x0, double y0, double x1, double y1)
            {
                double L = Math.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0));
                int n = Math.Max(1, (int)(L / 25.0));
                for (int i = 0; i <= n; i++) if (Wet(x0 + (x1 - x0) * i / n, y0 + (y1 - y0) * i / n)) return true;
                return false;
            }

            bool Inside(double x, double y, double scale)
            {
                double r = Math.Sqrt(x * x + y * y);
                if (r < 1.0) return true;
                return r < wc.Edge(Math.Atan2(y, x)) * scale;
            }

            // ------------------------------------------------------------------ districts

            Dist District(double x, double y)
            {
                Dist best = null; double bd = double.MaxValue;
                for (int i = 0; i < dists.Count; i++)
                {
                    Dist d = dists[i];
                    double q = (d.X - x) * (d.X - x) + (d.Y - y) * (d.Y - y);
                    if (q < bd) { bd = q; best = d; }
                }
                return best;
            }

            void MakeDistricts()
            {
                int nd = 8 + (int)(Ru / 420.0);
                double mainTh = rnd.NextDouble() * Math.PI / 2;
                // where the land and water meet, streets like to run along it: the main grid follows the nearest shore if there is one
                for (int i = 0; i < nd; i++)
                {
                    Dist d = new Dist(); d.Id = i;
                    for (int t = 0; t < 60; t++)
                    {
                        double r = i == 0 ? 0 : Ru * 0.95 * Math.Sqrt(rnd.NextDouble()), a = rnd.NextDouble() * 2 * Math.PI;
                        d.X = r * Math.Cos(a); d.Y = r * Math.Sin(a);
                        bool far = true;
                        foreach (Dist o in dists) if ((o.X - d.X) * (o.X - d.X) + (o.Y - d.Y) * (o.Y - d.Y) < Math.Pow(Ru * 0.26, 2)) far = false;
                        if (far && Inside(d.X, d.Y, 1.0) && (i == 0 || !Wet(d.X, d.Y))) break;
                    }
                    double rr = Math.Sqrt(d.X * d.X + d.Y * d.Y) / Ru;
                    d.Th = rnd.NextDouble() < 0.5 ? mainTh + (rnd.NextDouble() - 0.5) * 0.25 : rnd.NextDouble() * Math.PI / 2;
                    d.S = (rr < 0.15 ? 100 : rr < 0.4 ? 130 : rr < 0.7 ? 165 : 215) * (0.9 + 0.25 * rnd.NextDouble());
                    d.Type = i == 0 ? 1 : rr < 0.2 ? (rnd.Next(3) == 0 ? 1 : 0) : (rnd.Next(100) < 20 ? 2 : rnd.Next(100) < 12 ? 3 : 0);
                    if (i == 0) d.Th = mainTh;
                    d.Cs = Math.Cos(d.Th); d.Sn = Math.Sin(d.Th);
                    dists.Add(d);
                }
            }

            // the street grid point of a district nearest to a place, nudged a little so it is not a perfect grid
            void Lattice(Dist d, double px, double py, out double qx, out double qy, out int li, out int lj)
            {
                double a = (px * d.Cs + py * d.Sn) / d.S, b = (-px * d.Sn + py * d.Cs) / d.S;
                li = (int)Math.Round(a); lj = (int)Math.Round(b);
                uint h = unchecked((uint)(li * 73856093) ^ (uint)(lj * 19349663) ^ (uint)(d.Id * 83492791) ^ wc.Seed);
                h = unchecked((h ^ (h >> 15)) * 2246822519u); h ^= h >> 13;
                double jx = ((h & 255) / 255.0 - 0.5) * 0.10 * d.S, jy = (((h >> 8) & 255) / 255.0 - 0.5) * 0.10 * d.S;
                double u = li * d.S + jx, v = lj * d.S + jy;
                qx = u * d.Cs - v * d.Sn; qy = u * d.Sn + v * d.Cs;
            }

            // ------------------------------------------------------------------ the street graph

            static long Key(int cx, int cy) { return ((long)cx << 32) ^ (uint)cy; }

            int NewNode(double x, double y)
            {
                int id = nx.Count;
                nx.Add(x); ny.Add(y); adj.Add(new List<int>());
                long k = Key((int)Math.Floor(x / NC), (int)Math.Floor(y / NC));
                List<int> l; if (!nGrid.TryGetValue(k, out l)) { l = new List<int>(); nGrid[k] = l; }
                l.Add(id);
                return id;
            }

            int FindNode(double x, double y, double r, int not)
            {
                int best = -1; double bd = r * r;
                int c0 = (int)Math.Floor((x - r) / NC), c1 = (int)Math.Floor((x + r) / NC), r0 = (int)Math.Floor((y - r) / NC), r1 = (int)Math.Floor((y + r) / NC);
                for (int cx = c0; cx <= c1; cx++)
                    for (int cy = r0; cy <= r1; cy++)
                    {
                        List<int> l;
                        if (!nGrid.TryGetValue(Key(cx, cy), out l)) continue;
                        foreach (int n in l)
                        {
                            if (n == not) continue;
                            double d = (nx[n] - x) * (nx[n] - x) + (ny[n] - y) * (ny[n] - y);
                            if (d < bd) { bd = d; best = n; }
                        }
                    }
                return best;
            }

            void RegEdge(int e)
            {
                double x0 = Math.Min(nx[ea[e]], nx[eb[e]]), x1 = Math.Max(nx[ea[e]], nx[eb[e]]), y0 = Math.Min(ny[ea[e]], ny[eb[e]]), y1 = Math.Max(ny[ea[e]], ny[eb[e]]);
                for (int cx = (int)Math.Floor(x0 / EC); cx <= (int)Math.Floor(x1 / EC); cx++)
                    for (int cy = (int)Math.Floor(y0 / EC); cy <= (int)Math.Floor(y1 / EC); cy++)
                    {
                        long k = Key(cx, cy);
                        List<int> l; if (!eGrid.TryGetValue(k, out l)) { l = new List<int>(); eGrid[k] = l; }
                        l.Add(e);
                    }
            }

            int AddEdge(int a, int b, byte cls, int name)
            {
                int e = ea.Count;
                ea.Add(a); eb.Add(b); ecl.Add(cls); enm.Add(name);
                adj[a].Add(e); adj[b].Add(e);
                RegEdge(e);
                return e;
            }

            bool Linked(int a, int b) { foreach (int e in adj[a]) if (ea[e] == b || eb[e] == b) return true; return false; }

            // the nearest place where the segment a to (tx, ty) crosses a street (not one that starts at a or at skip)
            bool Crossing(int a, int skip, double tx, double ty, out int edge, out double cxp, out double cyp)
            {
                edge = -1; cxp = cyp = 0;
                double ax = nx[a], ay = ny[a], rx = tx - ax, ry = ty - ay, bestT = 2.0;
                double x0 = Math.Min(ax, tx), x1 = Math.Max(ax, tx), y0 = Math.Min(ay, ty), y1 = Math.Max(ay, ty);
                for (int gx = (int)Math.Floor(x0 / EC); gx <= (int)Math.Floor(x1 / EC); gx++)
                    for (int gy = (int)Math.Floor(y0 / EC); gy <= (int)Math.Floor(y1 / EC); gy++)
                    {
                        List<int> l;
                        if (!eGrid.TryGetValue(Key(gx, gy), out l)) continue;
                        foreach (int e in l)
                        {
                            int p = ea[e], q = eb[e];
                            if (p == a || q == a || p == skip || q == skip) continue;
                            double sx = nx[q] - nx[p], sy = ny[q] - ny[p];
                            double den = rx * sy - ry * sx;
                            if (Math.Abs(den) < 1e-9) continue;
                            double t = ((nx[p] - ax) * sy - (ny[p] - ay) * sx) / den, u = ((nx[p] - ax) * ry - (ny[p] - ay) * rx) / den;
                            if (t > 0.0 && t < 1.0 && u > 0.0 && u < 1.0 && t < bestT) { bestT = t; edge = e; cxp = ax + rx * t; cyp = ay + ry * t; }
                        }
                    }
                return edge >= 0;
            }

            // the point on a street nearest to a place, for joining a street end to a street that runs past it
            bool NearEdge(int a, double x, double y, double r, out int edge, out double px, out double py)
            {
                edge = -1; px = py = 0; double bd = r * r;
                for (int gx = (int)Math.Floor((x - r) / EC); gx <= (int)Math.Floor((x + r) / EC); gx++)
                    for (int gy = (int)Math.Floor((y - r) / EC); gy <= (int)Math.Floor((y + r) / EC); gy++)
                    {
                        List<int> l;
                        if (!eGrid.TryGetValue(Key(gx, gy), out l)) continue;
                        foreach (int e in l)
                        {
                            int p = ea[e], q = eb[e];
                            if (p == a || q == a) continue;
                            double sx = nx[q] - nx[p], sy = ny[q] - ny[p], L2 = sx * sx + sy * sy;
                            if (L2 < 1e-6) continue;
                            double t = ((x - nx[p]) * sx + (y - ny[p]) * sy) / L2;
                            if (t < 0.15 || t > 0.85) continue;
                            double qx = nx[p] + sx * t, qy = ny[p] + sy * t;
                            double d = (qx - x) * (qx - x) + (qy - y) * (qy - y);
                            if (d < bd) { bd = d; edge = e; px = qx; py = qy; }
                        }
                    }
                return edge >= 0;
            }

            int Split(int e, double x, double y)
            {
                int p = ea[e], q = eb[e];
                if ((nx[p] - x) * (nx[p] - x) + (ny[p] - y) * (ny[p] - y) < 36.0) return p;
                if ((nx[q] - x) * (nx[q] - x) + (ny[q] - y) * (ny[q] - y) < 36.0) return q;
                int m = NewNode(x, y);
                adj[q].Remove(e);
                eb[e] = m; adj[m].Add(e);
                AddEdge(m, q, ecl[e], enm[e]);
                return m;
            }

            // Join node a towards a place with a street. Returns the node the new street ends at (or -1). Local streets stop at the first street
            // they meet; main roads cross it and go on.
            int Connect(int a, double tx, double ty, byte cls, int name, bool main, int depth)
            {
                double ax = nx[a], ay = ny[a], L = Math.Sqrt((tx - ax) * (tx - ax) + (ty - ay) * (ty - ay));
                if (L < 5.0 || depth > 8) return -1;
                if (!main && WetLine(ax, ay, tx, ty)) return -1;
                int q = FindNode(tx, ty, Math.Max(8.0, Math.Min(55.0, 0.38 * L)), a);
                if (q >= 0 && Linked(a, q)) return q;
                double ex = q >= 0 ? nx[q] : tx, ey = q >= 0 ? ny[q] : ty;
                int ce; double cx, cy;
                if (Crossing(a, q, ex, ey, out ce, out cx, out cy))
                {
                    int m = Split(ce, cx, cy);
                    if (m == a) return -1;
                    if (!Linked(a, m)) AddEdge(a, m, cls, name);
                    if (main && !(q >= 0 && m == q)) return Connect(m, ex, ey, cls, name, true, depth + 1);
                    return m;
                }
                if (q >= 0) { AddEdge(a, q, cls, name); return q; }
                int ne; double px, py;
                if (NearEdge(a, ex, ey, Math.Max(10.0, 0.30 * L), out ne, out px, out py) && !WetLine(ax, ay, px, py))
                {
                    int m = Split(ne, px, py);
                    if (m != a && !Linked(a, m)) { AddEdge(a, m, cls, name); return m; }
                    return -1;
                }
                int n2 = NewNode(ex, ey);
                AddEdge(a, n2, cls, name);
                return n2;
            }

            int NameFor(long key)
            {
                int id;
                if (lineNames.TryGetValue(key, out id)) return id;
                id = names.Count; names.Add(NameGen.Street(rnd)); lineNames[key] = id;
                return id;
            }

            int NewName() { names.Add(NameGen.Street(rnd)); return names.Count - 1; }

            // a main road along a list of points: nodes in water are left out, so a road crosses a river or a bay as a bridge
            void March(List<double[]> pts, byte cls, int name, double bridgeMax, double splitAt)
            {
                int last = -1; double gap = 0, lastX = 0, lastY = 0;
                foreach (double[] p in pts)
                {
                    double x = p[0], y = p[1];
                    byte c = cls;
                    if (splitAt > 0 && cls == 0 && Math.Sqrt(x * x + y * y) < splitAt) c = 1;
                    if (Wet(x, y)) { if (last >= 0) gap += Math.Sqrt((x - lastX) * (x - lastX) + (y - lastY) * (y - lastY)); lastX = x; lastY = y; continue; }
                    if (last < 0)
                    {
                        int s = FindNode(x, y, 25.0, -1);
                        last = s >= 0 ? s : NewNode(x, y); lastX = x; lastY = y; gap = 0;
                        continue;
                    }
                    if (gap > 0)
                    {
                        if (gap > bridgeMax) { int s = FindNode(x, y, 25.0, -1); last = s >= 0 ? s : NewNode(x, y); gap = 0; lastX = x; lastY = y; continue; }
                        // a bridge: straight across, crossing nothing
                        int far = FindNode(x, y, 25.0, -1); if (far < 0) far = NewNode(x, y);
                        if (far != last && !Linked(last, far)) AddEdge(last, far, c, name);
                        last = far; gap = 0; lastX = x; lastY = y;
                        continue;
                    }
                    int e = Connect(last, x, y, c, name, true, 0);
                    if (e >= 0) last = e; else { int s = FindNode(x, y, 25.0, -1); last = s >= 0 ? s : NewNode(x, y); }
                    lastX = x; lastY = y;
                }
            }

            // ------------------------------------------------------------------ the main roads

            // the first point of a main road leaving the middle: on the inner ring if there is one
            double[] StartPoint(double ang)
            {
                if (Ru < 2200) return new double[] { 0, 0 };
                double r0 = Ru * 0.10;
                int n = FindNode(r0 * Math.Cos(ang), r0 * Math.Sin(ang), 110.0, -1);
                if (n >= 0) return new double[] { nx[n], ny[n] };
                return new double[] { r0 * Math.Cos(ang), r0 * Math.Sin(ang) };
            }

            void Skeleton()
            {
                int spokes = Ru > 4200 ? 8 + rnd.Next(3) : Ru > 2600 ? 6 + rnd.Next(3) : 4 + rnd.Next(3);
                // the inner ring, round the middle of the city
                if (Ru >= 2200)
                {
                    List<double[]> pts = new List<double[]>();
                    double r0 = Ru * 0.10; int steps = Math.Max(14, (int)(2 * Math.PI * r0 / 110.0));
                    for (int s = 0; s <= steps; s++) { double a = s * 2 * Math.PI / steps; pts.Add(new double[] { r0 * Math.Cos(a), r0 * Math.Sin(a) }); }
                    March(pts, 2, NewName(), 300, 0);
                }
                // the highways of the world that start or end here come in as motorways
                List<double> highAng = new List<double>();
                foreach (WRoad wr in world.Roads)
                {
                    bool fromHere = wr.A == wc, toHere = wr.B == wc;
                    if (!fromHere && !toHere) continue;
                    List<double[]> pts = new List<double[]>();
                    int n = wr.X.Length;
                    int i0 = fromHere ? 0 : n - 1, di = fromHere ? 1 : -1;
                    double lim = Ru * 1.22;
                    double px = city.LocalX(wr.X[i0]), py = city.LocalY(wr.Y[i0]);
                    double first = -1;
                    for (int k = 1; k < n; k++)
                    {
                        int j = i0 + di * k;
                        double qx = city.LocalX(wr.X[j]), qy = city.LocalY(wr.Y[j]);
                        double seg = Math.Sqrt((qx - px) * (qx - px) + (qy - py) * (qy - py));
                        int steps = Math.Max(1, (int)(seg / 140.0));
                        bool done = false;
                        for (int s = 1; s <= steps; s++)
                        {
                            double x = px + (qx - px) * s / steps, y = py + (qy - py) * s / steps;
                            if (first < 0) first = Math.Atan2(y, x);
                            if (Math.Sqrt(x * x + y * y) > lim) { done = true; break; }
                            pts.Add(new double[] { x, y });
                        }
                        if (done) break;
                        px = qx; py = qy;
                    }
                    if (pts.Count < 2) continue;
                    pts.Insert(0, StartPoint(first));
                    March(pts, (byte)wr.Cls, NewName(), 900, Ru * 0.42);
                    highAng.Add(first);
                }
                // the rest of the main roads fan out from the middle
                for (int k = 0; k < spokes; k++)
                {
                    double a = (k + 0.15 + 0.7 * rnd.NextDouble()) * 2 * Math.PI / spokes;
                    bool near = false;
                    foreach (double h in highAng) { double dd = Math.Abs(((a - h + Math.PI * 3) % (2 * Math.PI)) - Math.PI); if (dd < 0.33) near = true; }
                    if (near) continue;
                    List<double[]> pts = new List<double[]>();
                    double[] st = k % 4 == 0 ? new double[] { 0, 0 } : StartPoint(a);
                    double x = st[0], y = st[1], ang = a, edge = wc.Edge(a) * 0.98;
                    pts.Add(st);
                    double wob = rnd.NextDouble() * 10;
                    for (double r = 0; r < edge; r += 130.0)
                    {
                        ang = a + 0.22 * Terrain.Noise(r / 1400.0 + wob, wob * 0.37, 0.5, 0x2468u);
                        x += 130.0 * Math.Cos(ang); y += 130.0 * Math.Sin(ang);
                        if (Math.Sqrt(x * x + y * y) > wc.Edge(Math.Atan2(y, x)) * 0.98) break;
                        pts.Add(new double[] { x, y });
                    }
                    March(pts, (byte)(k % 2 == 0 ? 1 : 2), NewName(), 600, 0);
                }
                // ring roads
                int rings = Ru > 3500 ? 2 : 1;
                for (int k = 0; k < rings; k++)
                {
                    double f = rings == 2 ? (k == 0 ? 0.36 : 0.70) : 0.50;
                    List<double[]> pts = new List<double[]>();
                    int nm = NewName();
                    int steps = Math.Max(24, (int)(2 * Math.PI * Ru * f / 130.0));
                    double ph = rnd.NextDouble() * 10;
                    for (int s = 0; s <= steps; s++)
                    {
                        double a = s * 2 * Math.PI / steps;
                        double r = wc.Edge(a) * f * (1 + 0.06 * Terrain.Noise(Math.Cos(a) * 2 + ph, Math.Sin(a) * 2, 0.7, 0x1357u));
                        pts.Add(new double[] { r * Math.Cos(a), r * Math.Sin(a) });
                    }
                    March(pts, (byte)(k == 0 && rings == 2 ? 2 : 1), nm, 500, 0);
                }
                // a couple of avenues straight across
                int diag = Ru > 3000 ? 2 : 1;
                for (int k = 0; k < diag; k++)
                {
                    double a = rnd.NextDouble() * Math.PI, off = (rnd.NextDouble() - 0.5) * Ru * 0.5;
                    double ca = Math.Cos(a), sa = Math.Sin(a);
                    List<double[]> pts = new List<double[]>();
                    for (double t = -Ru; t <= Ru; t += 130.0)
                    {
                        double x = t * ca - off * sa, y = t * sa + off * ca;
                        if (!Inside(x, y, 0.97)) continue;
                        pts.Add(new double[] { x, y });
                    }
                    if (pts.Count > 3) March(pts, 3, NewName(), 400, 0);
                }
            }

            // ------------------------------------------------------------------ the street grids

            void Grow()
            {
                List<int> frontier = new List<int>();
                for (int i = 0; i < nx.Count; i++) frontier.Add(i);
                int cap = (int)Math.Min(60000, Math.Max(2500, Math.PI * Ru * Ru / (160.0 * 160.0) * 3.2));
                while (frontier.Count > 0 && nx.Count < cap)
                {
                    int fi = rnd.Next(frontier.Count);
                    int n = frontier[fi]; frontier[fi] = frontier[frontier.Count - 1]; frontier.RemoveAt(frontier.Count - 1);
                    double x = nx[n], y = ny[n];
                    Dist d = District(x, y);
                    for (int k = 0; k < 4; k++)
                    {
                        double ang = d.Th + k * Math.PI / 2;
                        double dx = Math.Cos(ang), dy = Math.Sin(ang);
                        double t0x = x + d.S * dx, t0y = y + d.S * dy;
                        if (!Inside(t0x, t0y, 1.0)) continue;
                        Dist d2 = District(t0x, t0y);
                        if (d2.Type == 3 && rnd.Next(100) < 92) continue;
                        double tx, ty; int li, lj;
                        Lattice(d2, t0x, t0y, out tx, out ty, out li, out lj);
                        double L = Math.Sqrt((tx - x) * (tx - x) + (ty - y) * (ty - y));
                        if (L < 0.45 * d2.S || L > 1.7 * d2.S) continue;
                        if (!Inside(tx, ty, 1.0)) continue;
                        // nothing yet going that way
                        bool taken = false;
                        double want = Math.Atan2(ty - y, tx - x);
                        foreach (int e in adj[n])
                        {
                            int o = ea[e] == n ? eb[e] : ea[e];
                            double have = Math.Atan2(ny[o] - y, nx[o] - x);
                            double da = Math.Abs(((want - have + Math.PI * 3) % (2 * Math.PI)) - Math.PI);
                            if (da < 0.6) { taken = true; break; }
                        }
                        if (taken) continue;
                        double r = Math.Sqrt(tx * tx + ty * ty) / Ru;
                        if (rnd.NextDouble() < 0.05 + 0.16 * r * r) continue;   // some streets are never built
                        // the street keeps its name along the grid line
                        long lk = (long)d2.Id * 1000003L + (k % 2 == 0 ? (long)lj * 2 : (long)li * 2 + 1) * 13L + (k % 2);
                        int nm = NameFor(lk);
                        byte cls = (byte)((k % 2 == 0 ? Math.Abs(lj) : Math.Abs(li)) % 4 == 0 && d2.Type != 2 ? 3 : (rnd.Next(14) == 0 ? 5 : 4));
                        int ne = Connect(n, tx, ty, cls, nm, false, 0);
                        if (ne >= 0 && adj[ne].Count == 1) frontier.Add(ne);
                    }
                }
            }

            // ------------------------------------------------------------------ the picture: streets, parks and buildings

            static readonly float[] RoadHalf = { 8f, 6f, 5f, 4.2f, 3.4f, 2.4f, 1.0f };

            byte[] occ; double occX0; int occN; const double OC = 4.0;

            void Mark(double x, double y, double r)
            {
                double rr = Math.Max(r, OC * 0.72);
                int i0 = (int)Math.Floor((x - rr - occX0) / OC), i1 = (int)Math.Floor((x + rr - occX0) / OC), j0 = (int)Math.Floor((y - rr - occX0) / OC), j1 = (int)Math.Floor((y + rr - occX0) / OC);
                for (int j = Math.Max(0, j0); j <= Math.Min(occN - 1, j1); j++)
                {
                    double cy = occX0 + (j + 0.5) * OC;
                    for (int i = Math.Max(0, i0); i <= Math.Min(occN - 1, i1); i++)
                    {
                        double cx = occX0 + (i + 0.5) * OC;
                        if ((cx - x) * (cx - x) + (cy - y) * (cy - y) <= rr * rr) occ[j * occN + i] = 1;
                    }
                }
            }

            bool Taken(double x, double y)
            {
                int i = (int)Math.Floor((x - occX0) / OC), j = (int)Math.Floor((y - occX0) / OC);
                if (i < 0 || j < 0 || i >= occN || j >= occN) return true;
                return occ[j * occN + i] != 0;
            }

            void Emit()
            {
                // streets: join the runs of one street through the places where only two meet
                bool[] used = new bool[ea.Count];
                for (int e0 = 0; e0 < ea.Count; e0++)
                {
                    if (used[e0]) continue;
                    used[e0] = true;
                    List<int> fwd = new List<int>(), back = new List<int>();
                    int cur = eb[e0], pe = e0;
                    while (adj[cur].Count == 2)
                    {
                        int f = adj[cur][0] == pe ? adj[cur][1] : adj[cur][0];
                        if (used[f] || ecl[f] != ecl[e0] || enm[f] != enm[e0]) break;
                        used[f] = true; fwd.Add(f); cur = ea[f] == cur ? eb[f] : ea[f]; pe = f;
                    }
                    int endNode = cur;
                    cur = ea[e0]; pe = e0;
                    while (adj[cur].Count == 2)
                    {
                        int f = adj[cur][0] == pe ? adj[cur][1] : adj[cur][0];
                        if (used[f] || ecl[f] != ecl[e0] || enm[f] != enm[e0]) break;
                        used[f] = true; back.Add(f); cur = ea[f] == cur ? eb[f] : ea[f]; pe = f;
                    }
                    int startNode = cur;
                    // the nodes in order: start ... a b ... end
                    List<int> nodes = new List<int>();
                    int at = startNode;
                    nodes.Add(at);
                    for (int i = back.Count - 1; i >= 0; i--) { int f = back[i]; at = ea[f] == at ? eb[f] : ea[f]; nodes.Add(at); }
                    at = ea[e0] == at ? eb[e0] : ea[e0]; nodes.Add(at);
                    for (int i = 0; i < fwd.Count; i++) { int f = fwd[i]; at = ea[f] == at ? eb[f] : ea[f]; nodes.Add(at); }
                    Poly p = new Poly();
                    p.X = new float[nodes.Count]; p.Y = new float[nodes.Count];
                    for (int i = 0; i < nodes.Count; i++) { p.X[i] = (float)nx[nodes[i]]; p.Y[i] = (float)ny[nodes[i]]; }
                    p.Kind = ecl[e0]; p.Name = names[enm[e0]];
                    p.Finish();
                    city.Roads.Add(p);
                }
            }

            Poly Rect(double cx, double cy, double ux, double uy, double w, double h, int kind)
            {
                double vx = -uy, vy = ux, hw = w / 2, hh = h / 2;
                Poly p = new Poly();
                p.X = new float[] { (float)(cx - ux * hw - vx * hh), (float)(cx + ux * hw - vx * hh), (float)(cx + ux * hw + vx * hh), (float)(cx - ux * hw + vx * hh) };
                p.Y = new float[] { (float)(cy - uy * hw - vy * hh), (float)(cy + uy * hw - vy * hh), (float)(cy + uy * hw + vy * hh), (float)(cy - uy * hw + vy * hh) };
                p.Kind = kind; p.Finish();
                return p;
            }

            // free ground for a rectangle: the middle, the corners and the middles of the sides must be free and dry
            bool FreeRect(double cx, double cy, double ux, double uy, double w, double h)
            {
                double vx = -uy, vy = ux, hw = w / 2, hh = h / 2;
                for (int sx = -1; sx <= 1; sx++)
                    for (int sy = -1; sy <= 1; sy++)
                    {
                        double x = cx + ux * hw * sx + vx * hh * sy, y = cy + uy * hw * sx + vy * hh * sy;
                        if (Taken(x, y) || Wet(x, y)) return false;
                    }
                return Inside(cx, cy, 0.99);
            }

            void MarkRect(double cx, double cy, double ux, double uy, double w, double h)
            {
                double vx = -uy, vy = ux, hw = w / 2 + 1.0, hh = h / 2 + 1.0;
                double ext = Math.Abs(ux * hw) + Math.Abs(vx * hh), exy = Math.Abs(uy * hw) + Math.Abs(vy * hh);
                for (double y = cy - exy; y <= cy + exy + OC; y += OC * 0.7)
                    for (double x = cx - ext; x <= cx + ext + OC; x += OC * 0.7)
                    {
                        double lx = (x - cx) * ux + (y - cy) * uy, ly = (x - cx) * vx + (y - cy) * vy;
                        if (Math.Abs(lx) <= hw && Math.Abs(ly) <= hh) Mark(x, y, 0.1);
                    }
            }

            void Buildings()
            {
                int maxB = (int)Math.Min(90000, 2000 + Ru * Ru / 190.0 * 1.05);
                for (int e = 0; e < ea.Count && city.Buildings.Count < maxB; e++)
                {
                    int cls = ecl[e];
                    if (cls <= 0 || cls >= 6) continue;
                    double ax = nx[ea[e]], ay = ny[ea[e]], bx = nx[eb[e]], by = ny[eb[e]];
                    double L = Math.Sqrt((bx - ax) * (bx - ax) + (by - ay) * (by - ay));
                    if (L < 22.0) continue;
                    double ux = (bx - ax) / L, uy = (by - ay) / L, vx = -uy, vy = ux;
                    double mx = (ax + bx) / 2, my = (ay + by) / 2;
                    Dist d = District(mx, my);
                    double r = Math.Sqrt(mx * mx + my * my) / Ru;
                    for (int side = -1; side <= 1; side += 2)
                    {
                        double s = 7.0 + rnd.NextDouble() * 4.0;
                        while (s < L - 7.0)
                        {
                            int kind; double w, dep, gap, setback;
                            if (d.Type == 1 && r < 0.45) { kind = 1; w = 26 + rnd.NextDouble() * 24; dep = 24 + rnd.NextDouble() * 22; gap = 3 + rnd.NextDouble() * 5; setback = 2.5; }
                            else if (d.Type == 2) { kind = 2; w = 38 + rnd.NextDouble() * 70; dep = 28 + rnd.NextDouble() * 34; gap = 6 + rnd.NextDouble() * 10; setback = 5; }
                            else if (cls <= 2 && r < 0.7 && rnd.Next(100) < 55) { kind = 1; w = 22 + rnd.NextDouble() * 22; dep = 18 + rnd.NextDouble() * 18; gap = 3 + rnd.NextDouble() * 6; setback = 4; }
                            else { kind = 0; w = (11 + rnd.NextDouble() * 8) * (1.0 + 0.9 * r * r); dep = 9 + rnd.NextDouble() * 7; gap = 2.5 + rnd.NextDouble() * 5; setback = 3.5 + rnd.NextDouble() * 4; }
                            if (r > 0.80 && rnd.Next(100) < 35) { s += w + gap; continue; }       // empty lots on the edge of the city
                            double along = s + w / 2;
                            if (along > L - 5.0) break;
                            double off = RoadHalf[cls] + setback + dep / 2;
                            double cx = ax + ux * along + vx * off * side, cy = ay + uy * along + vy * off * side;
                            if (FreeRect(cx, cy, ux, uy, w, dep))
                            {
                                city.Buildings.Add(Rect(cx, cy, ux, uy, w, dep, kind));
                                MarkRect(cx, cy, ux, uy, w, dep);
                                if (kind == 0 && w > 12 && rnd.Next(100) < 30)
                                {
                                    double ow = 3.5 + rnd.NextDouble() * 3, od = 3 + rnd.NextDouble() * 3, oo = off + dep / 2 + od / 2 + 2.0;
                                    double ox = ax + ux * (along + (rnd.NextDouble() - 0.5) * w * 0.4) + vx * oo * side, oy = ay + uy * (along + (rnd.NextDouble() - 0.5) * w * 0.4) + vy * oo * side;
                                    if (FreeRect(ox, oy, ux, uy, ow, od)) { city.Buildings.Add(Rect(ox, oy, ux, uy, ow, od, 3)); MarkRect(ox, oy, ux, uy, ow, od); }
                                }
                            }
                            s += w + gap;
                        }
                    }
                }
            }

            void Parks()
            {
                int n = 3 + (int)(Ru / 650.0);
                // the green districts, and a few parks elsewhere
                List<double[]> spots = new List<double[]>();
                foreach (Dist d in dists) if (d.Type == 3) spots.Add(new double[] { d.X, d.Y, 220 + rnd.NextDouble() * 200 });
                for (int i = 0; i < n; i++)
                {
                    double r = Ru * 0.85 * Math.Sqrt(rnd.NextDouble()), a = rnd.NextDouble() * 2 * Math.PI;
                    spots.Add(new double[] { r * Math.Cos(a), r * Math.Sin(a), 90 + rnd.NextDouble() * 200 });
                }
                foreach (double[] sp in spots)
                {
                    if (!Inside(sp[0], sp[1], 0.95) || Wet(sp[0], sp[1])) continue;
                    int m = 14;
                    Poly p = new Poly(); p.X = new float[m]; p.Y = new float[m];
                    double ph = rnd.NextDouble() * 9;
                    for (int k = 0; k < m; k++)
                    {
                        double a = k * 2 * Math.PI / m, rr = sp[2] * (0.75 + 0.4 * Terrain.Noise(Math.Cos(a) * 1.6 + ph, Math.Sin(a) * 1.6, 0.3, 0x99u));
                        double x = sp[0] + rr * Math.Cos(a), y = sp[1] + rr * Math.Sin(a);
                        p.X[k] = (float)x; p.Y[k] = (float)y;
                    }
                    p.Kind = rnd.Next(3); p.Finish();
                    city.Green.Add(p);
                    // the buildings keep out of it
                    for (double y = p.MinY; y <= p.MaxY; y += OC)
                        for (double x = p.MinX; x <= p.MaxX; x += OC)
                            if (InPoly(p, x, y)) Mark(x, y, 0.1);
                }
            }

            static bool InPoly(Poly p, double x, double y)
            {
                bool inside = false;
                for (int i = 0, j = p.X.Length - 1; i < p.X.Length; j = i++)
                    if (((p.Y[i] > y) != (p.Y[j] > y)) && (x < (p.X[j] - p.X[i]) * (y - p.Y[i]) / (p.Y[j] - p.Y[i]) + p.X[i])) inside = !inside;
                return inside;
            }

            void MakePlaces()
            {
                Place c0 = new Place(); c0.Name = wc.Name; c0.Kind = 0; c0.X = 0; c0.Y = 0; city.Places.Add(c0);
                HashSet<string> used = new HashSet<string>(); used.Add(wc.Name);
                foreach (Dist d in dists)
                {
                    if (d.Id == 0) continue;
                    string nm = NameGen.District(rnd);
                    for (int t = 0; used.Contains(nm) && t < 20; t++) nm = NameGen.District(rnd);
                    used.Add(nm);
                    Place p = new Place(); p.Name = nm; p.Kind = 1; p.X = (float)d.X; p.Y = (float)d.Y; city.Places.Add(p);
                }
                for (int i = 0; i < 4; i++)
                {
                    double a = rnd.NextDouble() * 2 * Math.PI;
                    Place p = new Place(); p.Name = NameGen.City(rnd); p.Kind = 2; p.X = (float)(Ru * 0.97 * Math.Cos(a)); p.Y = (float)(Ru * 0.97 * Math.Sin(a)); city.Places.Add(p);
                }
            }

            public void Run()
            {
                BuildWet();
                MakeDistricts();
                Skeleton();
                Grow();
                Emit();
                // the ground that is taken: streets first, then parks, then the buildings
                occX0 = -gExt; occN = (int)(2 * gExt / OC) + 2;
                occ = new byte[occN * occN];
                for (int e = 0; e < ea.Count; e++)
                {
                    int cls = ecl[e];
                    double ax = nx[ea[e]], ay = ny[ea[e]], bx = nx[eb[e]], by = ny[eb[e]];
                    double L = Math.Sqrt((bx - ax) * (bx - ax) + (by - ay) * (by - ay));
                    int steps = Math.Max(1, (int)(L / 3.0));
                    double hw = RoadHalf[Math.Min(6, cls)] + 1.0;
                    for (int s = 0; s <= steps; s++) Mark(ax + (bx - ax) * s / steps, ay + (by - ay) * s / steps, hw);
                }
                Parks();
                Buildings();
                MakePlaces();
            }
        }
    }
}
