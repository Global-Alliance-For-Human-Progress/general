// Where the charging bays are: on the real car parks of the city (OpenStreetMap), laid out the way a car park is
// (rows of bays, two rows nose to nose with an aisle between, aligned with the car park or with the bays that are
// mapped in it), or along the kerb of a real street (parallel bays on the street's own side). Every bay knows which
// way the nose points, where the charger post stands and how a car drives to it from the street.
using System;
using System.Collections.Generic;

namespace ChargeLock
{
    // one bay: its middle, which way the car's nose points, the charger post, the point on the aisle in front, and the way in from the street
    class Bay
    {
        public float X, Y, Fx, Fy, Px, Py, Ax, Ay;
        public float[] Rt;            // the way in, from the street: x, y pairs ending at the bay
        public int Lot = -1;          // the car park it is in (or -1 on the street)
        public int Slot = -1;         // its number in that car park
    }

    // what a station gets: its bays, where the line of waiting cars forms
    class Placement
    {
        public readonly List<Bay> Bays = new List<Bay>();
        public float Qx, Qy, Qdx = -1f, Qdy;
        public bool OnLot;
        public int Node = -1;         // the spot on the real street where the cars turn in (the street is cut there)
        public float GateX, GateY;    // where the way in meets the edge of the car park (or the kerb)
        public float Gap;             // how far it is from the street to the gate, in metres (a driveway); 0 on the kerb
    }

    class LotBay { public float X, Y, Fx, Fy, AisleU, AisleV; public bool Used; public byte Kind; }

    class Lot
    {
        public Poly P;
        public float Area, Ux, Uy;            // the u axis (along the rows); the bays point along v (perpendicular)
        public float Cx, Cy;
        public List<LotBay> Bays;
        public int Free;
        public float Fill;                    // how full the car park usually is
        public int Index;
    }

    class Geo
    {
        readonly City c;
        readonly RoadGraph g;
        readonly Random rnd;
        public readonly List<Lot> Lots = new List<Lot>();
        readonly Dictionary<long, List<int>> lotGrid = new Dictionary<long, List<int>>();
        readonly Dictionary<long, List<int>> roadGrid = new Dictionary<long, List<int>>();     // streets by cell: index into Roads
        const float LC = 120f;
        public const float BayW = 2.5f, BayL = 5.0f, Aisle = 6.0f;

        static long Key(int x, int y) { return ((long)x << 32) ^ (uint)y; }

        public Geo(City city, RoadGraph graph, Random r)
        {
            c = city; g = graph; rnd = r;
            for (int i = 0; i < c.Lots.Count; i++)
            {
                Poly p = c.Lots[i];
                if (p.X.Length < 4) continue;
                float area = Area(p);
                if (area < 80f || area > 90000f) continue;
                Lot l = new Lot(); l.P = p; l.Area = area; l.Index = Lots.Count;
                l.Cx = p.Cx; l.Cy = p.Cy;
                uint h = Hash((int)(p.Cx * 3.1f), (int)(p.Cy * 3.7f), 11);
                l.Fill = 0.35f + 0.55f * ((h & 255) / 255f);
                Lots.Add(l);
                for (int gx = (int)Math.Floor(p.MinX / LC); gx <= (int)Math.Floor(p.MaxX / LC); gx++)
                    for (int gy = (int)Math.Floor(p.MinY / LC); gy <= (int)Math.Floor(p.MaxY / LC); gy++)
                    {
                        List<int> lst; long k = Key(gx, gy);
                        if (!lotGrid.TryGetValue(k, out lst)) { lst = new List<int>(); lotGrid[k] = lst; }
                        lst.Add(l.Index);
                    }
            }
            for (int i = 0; i < c.Roads.Count; i++)
            {
                Poly p = c.Roads[i];
                if (p.Kind > 5) continue;
                // the cells the street runs through (walking along it, not the whole box round it)
                long last = long.MinValue;
                for (int k = 1; k < p.X.Length; k++)
                {
                    float ax = p.X[k - 1], ay = p.Y[k - 1], dx = p.X[k] - ax, dy = p.Y[k] - ay;
                    int steps = Math.Max(1, (int)(Math.Sqrt(dx * dx + dy * dy) / (LC * 0.5f)) + 1);
                    for (int st = 0; st <= steps; st++)
                    {
                        int gx = (int)Math.Floor((ax + dx * st / steps) / LC), gy = (int)Math.Floor((ay + dy * st / steps) / LC);
                        long key = Key(gx, gy);
                        if (key == last) continue;
                        last = key;
                        List<int> lst;
                        if (!roadGrid.TryGetValue(key, out lst)) { lst = new List<int>(); roadGrid[key] = lst; }
                        if (lst.Count == 0 || lst[lst.Count - 1] != i) lst.Add(i);
                    }
                }
            }
        }

        public static uint Hash(int a, int b, int d)
        {
            uint h = unchecked((uint)(a * 73856093) ^ (uint)(b * 19349663) ^ (uint)(d * 83492791));
            h = unchecked((h ^ (h >> 13)) * 1274126177u); h ^= h >> 16;
            return h;
        }

        public static float Area(Poly p)
        {
            double a = 0;
            for (int i = 0, j = p.X.Length - 1; i < p.X.Length; j = i++) a += (double)p.X[j] * p.Y[i] - (double)p.X[i] * p.Y[j];
            return (float)Math.Abs(a / 2.0);
        }

        public static bool Inside(Poly p, float x, float y)
        {
            bool inside = false;
            for (int i = 0, j = p.X.Length - 1; i < p.X.Length; j = i++)
                if (((p.Y[i] > y) != (p.Y[j] > y)) && (x < (p.X[j] - p.X[i]) * (y - p.Y[i]) / (p.Y[j] - p.Y[i]) + p.X[i])) inside = !inside;
            return inside;
        }

        // the distance from a place to the edge of a polygon, and the nearest point on it
        static float EdgeDist(Poly p, float x, float y, out float nx, out float ny)
        {
            float best = float.MaxValue; nx = x; ny = y;
            for (int i = 0, j = p.X.Length - 1; i < p.X.Length; j = i++)
            {
                float ax = p.X[j], ay = p.Y[j], bx = p.X[i], by = p.Y[i], dx = bx - ax, dy = by - ay, L2 = dx * dx + dy * dy;
                float t = L2 < 1e-6f ? 0f : Math.Max(0f, Math.Min(1f, ((x - ax) * dx + (y - ay) * dy) / L2));
                float qx = ax + dx * t, qy = ay + dy * t, d = (qx - x) * (qx - x) + (qy - y) * (qy - y);
                if (d < best) { best = d; nx = qx; ny = qy; }
            }
            return (float)Math.Sqrt(best);
        }

        // ------------------------------------------------------------------ car parks

        // the bays of a car park: the mapped ones if there are some, else rows laid out to fit the shape
        List<LotBay> BaysOf(Lot l)
        {
            if (l.Bays != null) return l.Bays;
            l.Bays = new List<LotBay>();
            Poly p = l.P;
            // the mapped bays inside it
            List<Poly> mine = new List<Poly>();
            foreach (Poly sp in c.Spaces)
                if (sp.Cx >= p.MinX && sp.Cx <= p.MaxX && sp.Cy >= p.MinY && sp.Cy <= p.MaxY && Inside(p, sp.Cx, sp.Cy)) mine.Add(sp);
            if (mine.Count >= 3)
            {
                double sx = 0, sy = 0;
                foreach (Poly sp in mine)
                {
                    float e0x = sp.X[1] - sp.X[0], e0y = sp.Y[1] - sp.Y[0], e1x = sp.X[2] - sp.X[1], e1y = sp.Y[2] - sp.Y[1];
                    bool first = e0x * e0x + e0y * e0y >= e1x * e1x + e1y * e1y;
                    double ax = first ? e0x : e1x, ay = first ? e0y : e1y;
                    double ang = Math.Atan2(ay, ax) * 2.0;
                    sx += Math.Cos(ang); sy += Math.Sin(ang);
                }
                double phi = Math.Atan2(sy, sx) / 2.0;              // the long axis of the bays
                l.Ux = (float)Math.Sin(phi); l.Uy = (float)-Math.Cos(phi);
                foreach (Poly sp in mine)
                {
                    LotBay b = new LotBay();
                    b.X = sp.Cx; b.Y = sp.Cy; b.Kind = (byte)sp.Kind;
                    // this bay's own long axis
                    float e0x = sp.X[1] - sp.X[0], e0y = sp.Y[1] - sp.Y[0], e1x = sp.X[2] - sp.X[1], e1y = sp.Y[2] - sp.Y[1];
                    bool first = e0x * e0x + e0y * e0y >= e1x * e1x + e1y * e1y;
                    float lx = first ? e0x : e1x, ly = first ? e0y : e1y, ll = (float)Math.Sqrt(lx * lx + ly * ly);
                    float vx = ll < 0.1f ? -l.Uy : lx / ll, vy = ll < 0.1f ? l.Ux : ly / ll;
                    // the nose points to the end of the bay that is nearer the edge of the car park
                    float ex, ey, d1 = EdgeDist(p, b.X + vx * 3f, b.Y + vy * 3f, out ex, out ey), d2 = EdgeDist(p, b.X - vx * 3f, b.Y - vy * 3f, out ex, out ey);
                    bool in1 = Inside(p, b.X + vx * 3f, b.Y + vy * 3f), in2 = Inside(p, b.X - vx * 3f, b.Y - vy * 3f);
                    float sgn = (in1 ? d1 : -d1) <= (in2 ? d2 : -d2) ? 1f : -1f;
                    b.Fx = vx * sgn; b.Fy = vy * sgn;
                    l.Bays.Add(b);
                }
                l.Free = l.Bays.Count;
                return l.Bays;
            }
            // else: the direction of the longest edge, rows nose to nose with an aisle between, in the phase that fits the most bays
            float bestLen = -1f; float ux = 1f, uy = 0f;
            for (int i = 0, j = p.X.Length - 1; i < p.X.Length; j = i++)
            {
                float dx = p.X[i] - p.X[j], dy = p.Y[i] - p.Y[j], L = (float)Math.Sqrt(dx * dx + dy * dy);
                if (L > bestLen) { bestLen = L; ux = dx / Math.Max(L, 1e-3f); uy = dy / Math.Max(L, 1e-3f); }
            }
            l.Ux = ux; l.Uy = uy;
            float vxx = -uy, vyy = ux;
            float umin = 1e9f, umax = -1e9f, vmin = 1e9f, vmax = -1e9f;
            for (int i = 0; i < p.X.Length; i++)
            {
                float u = p.X[i] * ux + p.Y[i] * uy, v = p.X[i] * vxx + p.Y[i] * vyy;
                if (u < umin) umin = u; if (u > umax) umax = u; if (v < vmin) vmin = v; if (v > vmax) vmax = v;
            }
            float pitch = 2f * BayL + Aisle;
            List<LotBay> best = null;
            float[] pvs = { 0f, 3f, 6f, 9f, 12f }, pus = { 0f, 1.25f };
            foreach (float pv in pvs)
                foreach (float pu in pus)
                {
                    List<LotBay> cand = new List<LotBay>();
                    for (float v0 = vmin + pv - pitch; v0 < vmax; v0 += pitch)
                        for (int row = 0; row < 2; row++)
                        {
                            float vc = row == 0 ? v0 + BayL / 2f : v0 + BayL + Aisle + BayL / 2f;
                            float aisleV = v0 + BayL + Aisle / 2f;
                            float nose = row == 0 ? -1f : 1f;                    // nose in: toward the closed end of the bay
                            for (float u = umin + pu + BayW / 2f; u < umax; u += BayW)
                            {
                                if (vc - BayL / 2f < vmin - 0.5f || vc + BayL / 2f > vmax + 0.5f) continue;
                                if (!RectIn(p, u, vc, ux, uy, vxx, vyy)) continue;
                                LotBay b = new LotBay();
                                b.X = u * ux + vc * vxx; b.Y = u * uy + vc * vyy;
                                b.Fx = vxx * nose; b.Fy = vyy * nose;
                                b.AisleU = u; b.AisleV = aisleV;
                                cand.Add(b);
                            }
                        }
                    if (best == null || cand.Count > best.Count) best = cand;
                }
            l.Bays = best ?? new List<LotBay>();
            l.Free = l.Bays.Count;
            return l.Bays;
        }

        static bool RectIn(Poly p, float u, float v, float ux, float uy, float vx, float vy)
        {
            const float hw = BayW / 2f - 0.15f, hl = BayL / 2f - 0.15f;
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sy = -1; sy <= 1; sy += 2)
                {
                    float uu = u + sx * hw, vv = v + sy * hl;
                    if (!Inside(p, uu * ux + vv * vx, uu * uy + vv * vy)) return false;
                }
            return true;
        }

        public List<LotBay> BaysOfLot(Lot l) { return BaysOf(l); }

        // the car park a place is in, or very near
        public Lot LotAt(float x, float y, float within)
        {
            List<int> l; Lot best = null; float bd = within;
            if (!lotGrid.TryGetValue(Key((int)Math.Floor(x / LC), (int)Math.Floor(y / LC)), out l)) return null;
            foreach (int i in l)
            {
                Lot lt = Lots[i];
                if (x < lt.P.MinX - within || x > lt.P.MaxX + within || y < lt.P.MinY - within || y > lt.P.MaxY + within) continue;
                float d;
                if (Inside(lt.P, x, y)) d = 0f; else { float nx, ny; d = EdgeDist(lt.P, x, y, out nx, out ny); }
                if (d <= bd) { bd = d; best = lt; }
            }
            return best;
        }

        // where a car park meets a street: the point of its edge that is nearest a street cars can use, the spot on that
        // street, and how far apart they are (a car park with no street within 30 m cannot be reached)
        bool Mouth(Lot l, out float ex, out float ey, out int ea, out int eb, out float fx, out float fy, out float gap)
        {
            ex = ey = fx = fy = 0f; ea = eb = -1; gap = float.MaxValue;
            Poly p = l.P; int n = p.X.Length, step = Math.Max(1, n / 14);
            for (int i = 0; i < n; i += step)
                for (int h = 0; h < 2; h++)
                {
                    int j = (i + 1) % n;
                    float x = h == 0 ? p.X[i] : (p.X[i] + p.X[j]) / 2f, y = h == 0 ? p.Y[i] : (p.Y[i] + p.Y[j]) / 2f;
                    int a, b; float qx, qy, d;
                    if (!g.NearestEdge(x, y, 40f, out a, out b, out qx, out qy, out d)) continue;
                    if (d < gap) { gap = d; ex = x; ey = y; ea = a; eb = b; fx = qx; fy = qy; }
                }
            return ea >= 0 && gap <= 30f;
        }

        // bays for n connectors in a car park, the ones nearest to (x, y) first; fewer if the car park is smaller
        Placement InLot(Lot l, float x, float y, int n, float nodeX, float nodeY)
        {
            List<LotBay> all = BaysOf(l);
            List<LotBay> free = new List<LotBay>();
            foreach (LotBay b in all) if (!b.Used && b.Kind == 0) free.Add(b);
            if (free.Count == 0) return null;
            // the way in: where the car park's edge is nearest to a street cars can use (a real street, not a straight line
            // from some far away corner), and the spot on that street
            float ex, ey, fx, fy, gap; int ea, eb;
            if (!Mouth(l, out ex, out ey, out ea, out eb, out fx, out fy, out gap)) return null;
            float cdx = l.Cx - ex, cdy = l.Cy - ey, cl = (float)Math.Sqrt(cdx * cdx + cdy * cdy);
            if (cl < 0.1f) cl = 1f;
            float inx = ex + cdx / cl * 2f, iny = ey + cdy / cl * 2f;
            if (!Inside(l.P, inx, iny)) { inx = ex; iny = ey; }
            float ux0 = l.Ux, uy0 = l.Uy, vx0 = -l.Uy, vy0 = l.Ux;
            // rows of bays: the cars use the aisle nearest to the gate, and the bays that the way in crosses are left empty
            bool rows = all.Count > 0 && (all[0].AisleU != 0f || all[0].AisleV != 0f);
            float aisleStar = 0f;
            if (rows)
            {
                float ev = inx * vx0 + iny * vy0, bd = float.MaxValue;
                foreach (LotBay b in free) { float dd = Math.Abs(b.AisleV - ev); if (dd < bd) { bd = dd; aisleStar = b.AisleV; } }
                List<LotBay> same = new List<LotBay>();
                foreach (LotBay b in free) if (Math.Abs(b.AisleV - aisleStar) < 0.5f) same.Add(b);
                if (same.Count >= Math.Min(n, 3)) free = same;
                else rows = false;
            }
            // the bays nearest to the entrance, but together (a growing patch round the first one)
            LotBay first = null; float fd = float.MaxValue;
            foreach (LotBay b in free) { float d = (b.X - x) * (b.X - x) + (b.Y - y) * (b.Y - y); if (d < fd) { fd = d; first = b; } }
            List<LotBay> picked = new List<LotBay>();
            free.Sort(delegate (LotBay a, LotBay b2)
            {
                float da = (a.X - first.X) * (a.X - first.X) + (a.Y - first.Y) * (a.Y - first.Y), db = (b2.X - first.X) * (b2.X - first.X) + (b2.Y - first.Y) * (b2.Y - first.Y);
                return da.CompareTo(db);
            });
            for (int i = 0; i < free.Count && picked.Count < n; i++) picked.Add(free[i]);
            Placement pl = new Placement(); pl.OnLot = true;
            float ux = l.Ux, uy = l.Uy, vx = -l.Uy, vy = l.Ux;
            if (rows)
            {
                // bays in the way of the way in (between the gate and the aisle) are left empty
                float eu0 = inx * ux + iny * uy, ev0 = inx * vx + iny * vy;
                float vlo = Math.Min(ev0, aisleStar), vhi = Math.Max(ev0, aisleStar);
                foreach (LotBay b in all)
                {
                    if (b.Used) continue;
                    float bu = b.X * ux + b.Y * uy, bv = b.X * vx + b.Y * vy;
                    if (Math.Abs(bu - eu0) < BayW * 0.9f + 0.6f && bv > vlo - BayL / 2f && bv < vhi + BayL / 2f && Math.Abs(b.AisleV - aisleStar) > 0.5f) b.Used = true;
                }
            }
            foreach (LotBay b in picked)
            {
                b.Used = true;
                Bay by = new Bay();
                by.X = b.X; by.Y = b.Y; by.Fx = b.Fx; by.Fy = b.Fy;
                by.Px = b.X + b.Fx * (BayL / 2f + 0.35f); by.Py = b.Y + b.Fy * (BayL / 2f + 0.35f);
                by.Ax = b.X - b.Fx * (BayL / 2f + Aisle / 2f); by.Ay = b.Y - b.Fy * (BayL / 2f + Aisle / 2f);
                by.Lot = l.Index;
                // in from the street: to the aisle in front of the bay along the aisle, then in
                float eu = inx * ux + iny * uy, av = rows ? aisleStar : by.Ax * vx + by.Ay * vy;
                float mx = eu * ux + av * vx, my = eu * uy + av * vy;
                by.Rt = new float[] { inx, iny, mx, my, by.Ax, by.Ay, by.X, by.Y };
                pl.Bays.Add(by);
            }
            // the way in is a driveway from the street to the gate; the line of waiting cars forms along it
            pl.GateX = ex; pl.GateY = ey; pl.Gap = gap;
            pl.Node = g.SplitAt(ea, eb, fx, fy);
            float qdx = g.NX[pl.Node] - ex, qdy = g.NY[pl.Node] - ey, ql = (float)Math.Sqrt(qdx * qdx + qdy * qdy);
            if (ql < 1f) { qdx = -cdx; qdy = -cdy; ql = (float)Math.Sqrt(qdx * qdx + qdy * qdy); if (ql < 0.1f) { qdx = 1f; ql = 1f; } }
            pl.Qdx = qdx / ql; pl.Qdy = qdy / ql;
            pl.Qx = ex + pl.Qdx * 3.5f; pl.Qy = ey + pl.Qdy * 3.5f;
            l.Free = 0; foreach (LotBay b in all) if (!b.Used && b.Kind == 0) l.Free++;
            return pl;
        }

        // ------------------------------------------------------------------ the kerb of a street

        // the nearest stretch of residential or service street to a place: the street, the distance along it, how far away it is
        bool NearStreet(float x, float y, out int road, out float s0, out float dist, out float len)
        {
            road = -1; s0 = 0f; dist = float.MaxValue; len = 0f;
            int gx = (int)Math.Floor(x / LC), gy = (int)Math.Floor(y / LC);
            for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                {
                    List<int> l;
                    if (!roadGrid.TryGetValue(Key(gx + dx, gy + dy), out l)) continue;
                    foreach (int ri in l)
                    {
                        Poly p = c.Roads[ri];
                        if (p.Kind < 3 || p.Kind > 5) continue;
                        float acc = 0f, total = 0f;
                        for (int i = 1; i < p.X.Length; i++) total += Dist(p.X[i - 1], p.Y[i - 1], p.X[i], p.Y[i]);
                        if (total < 24f) continue;
                        for (int i = 1; i < p.X.Length; i++)
                        {
                            float ax = p.X[i - 1], ay = p.Y[i - 1], bx = p.X[i], by = p.Y[i], sx = bx - ax, sy = by - ay, L = (float)Math.Sqrt(sx * sx + sy * sy);
                            if (L < 0.01f) continue;
                            float t = Math.Max(0f, Math.Min(1f, ((x - ax) * sx + (y - ay) * sy) / (L * L)));
                            float qx = ax + sx * t, qy = ay + sy * t, d = (float)Math.Sqrt((qx - x) * (qx - x) + (qy - y) * (qy - y));
                            if (d < dist) { dist = d; road = ri; s0 = acc + L * t; len = total; }
                            acc += L;
                        }
                    }
                }
            return road >= 0;
        }

        static float Dist(float ax, float ay, float bx, float by) { return (float)Math.Sqrt((bx - ax) * (bx - ax) + (by - ay) * (by - ay)); }

        // a point and direction at a distance along a street
        static void At(Poly p, float s, out float x, out float y, out float tx, out float ty)
        {
            float acc = 0f;
            x = p.X[0]; y = p.Y[0]; tx = 1f; ty = 0f;
            for (int i = 1; i < p.X.Length; i++)
            {
                float L = Dist(p.X[i - 1], p.Y[i - 1], p.X[i], p.Y[i]);
                if (L < 0.01f) continue;
                tx = (p.X[i] - p.X[i - 1]) / L; ty = (p.Y[i] - p.Y[i - 1]) / L;
                if (acc + L >= s || i == p.X.Length - 1)
                {
                    float t = Math.Max(0f, Math.Min(1f, (s - acc) / L));
                    x = p.X[i - 1] + (p.X[i] - p.X[i - 1]) * t; y = p.Y[i - 1] + (p.Y[i] - p.Y[i - 1]) * t;
                    return;
                }
                acc += L;
            }
        }

        public static readonly float[] HalfRoad = { 7f, 5f, 4f, 3.5f, 2.8f, 2.0f, 0.8f };

        // parallel bays along the kerb of the nearest street
        Placement AtKerb(float x, float y, int n)
        {
            int ri; float s0, dist, len;
            if (!NearStreet(x, y, out ri, out s0, out dist, out len) || dist > 60f) return null;
            Poly p = c.Roads[ri];
            const float pitchK = 5.8f;
            n = Math.Max(1, Math.Min(n, (int)((len - 8f) / pitchK)));
            if (n < 1) return null;
            // the side of the street the place is on
            float px, py, tx, ty;
            At(p, s0, out px, out py, out tx, out ty);
            float rx = ty, ry = -tx;                                  // to the right of the way the street goes
            float side = (x - px) * rx + (y - py) * ry >= 0f ? 1f : -1f;
            float start = Math.Max(4f, Math.Min(len - 4f - (n - 1) * pitchK, s0 - (n - 1) * pitchK / 2f));
            Placement pl = new Placement();
            float half = HalfRoad[Math.Max(0, Math.Min(6, p.Kind))] + 1.2f;
            for (int i = 0; i < n; i++)
            {
                float sx, sy, stx, sty;
                At(p, start + i * pitchK, out sx, out sy, out stx, out sty);
                float nrx = sty * side, nry = -stx * side;            // away from the middle of the street, on the chosen side
                Bay b = new Bay();
                b.X = sx + nrx * half; b.Y = sy + nry * half;
                b.Fx = stx * side; b.Fy = sty * side;                 // traffic keeps right: the nose points the way the traffic goes on that side
                b.Px = b.X + nrx * 1.55f + b.Fx * 0.4f; b.Py = b.Y + nry * 1.55f + b.Fy * 0.4f;
                b.Ax = b.X - nrx * 2.0f - b.Fx * 6.5f; b.Ay = b.Y - nry * 2.0f - b.Fy * 6.5f;
                b.Rt = new float[] { b.Ax, b.Ay, b.X, b.Y };
                pl.Bays.Add(b);
            }
            Bay f0 = pl.Bays[0];
            pl.Qdx = -f0.Fx; pl.Qdy = -f0.Fy;
            pl.Qx = f0.Ax + pl.Qdx * 2f; pl.Qy = f0.Ay + pl.Qdy * 2f;
            // the cars turn in from the street itself, right where the line of waiting cars starts
            int ka, kb; float kfx, kfy, kd;
            if (!g.NearestEdge(pl.Qx, pl.Qy, 25f, out ka, out kb, out kfx, out kfy, out kd)) return null;
            pl.Node = g.SplitAt(ka, kb, kfx, kfy);
            pl.GateX = pl.Qx; pl.GateY = pl.Qy; pl.Gap = 0f;
            return pl;
        }

        // the street nearest to a place (any up to a service road), for painting: which way it runs and how far away it is
        public bool RoadDirAt(float x, float y, float within, out float tx, out float ty, out int kind)
        {
            tx = 1f; ty = 0f; kind = 6; float bd = within;
            bool found = false;
            int gx = (int)Math.Floor(x / LC), gy = (int)Math.Floor(y / LC);
            for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                {
                    List<int> l;
                    if (!roadGrid.TryGetValue(Key(gx + dx, gy + dy), out l)) continue;
                    foreach (int ri in l)
                    {
                        Poly p = c.Roads[ri];
                        if (x < p.MinX - within || x > p.MaxX + within || y < p.MinY - within || y > p.MaxY + within) continue;
                        for (int i = 1; i < p.X.Length; i++)
                        {
                            float ax = p.X[i - 1], ay = p.Y[i - 1], sx = p.X[i] - ax, sy = p.Y[i] - ay, L2 = sx * sx + sy * sy;
                            if (L2 < 0.01f) continue;
                            float t = Math.Max(0f, Math.Min(1f, ((x - ax) * sx + (y - ay) * sy) / L2));
                            float qx = ax + sx * t, qy = ay + sy * t, d = (float)Math.Sqrt((qx - x) * (qx - x) + (qy - y) * (qy - y));
                            if (d < bd) { bd = d; float L = (float)Math.Sqrt(L2); tx = sx / L; ty = sy / L; kind = p.Kind; found = true; }
                        }
                    }
                }
            return found;
        }

        // the bays that charging stations use (so nothing else is parked there)
        readonly HashSet<long> reserved = new HashSet<long>();
        public void Reserve(Placement pl)
        {
            foreach (Bay b in pl.Bays) reserved.Add(Key((int)Math.Floor(b.X / 6f), (int)Math.Floor(b.Y / 6f)));
        }
        public bool ReservedNear(float x, float y)
        {
            int cx = (int)Math.Floor(x / 6f), cy = (int)Math.Floor(y / 6f);
            for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++) if (reserved.Contains(Key(cx + dx, cy + dy))) return true;
            return false;
        }

        // ------------------------------------------------------------------ the choices

        // a station in the open, where no car park is mapped: a small car park of its own beside the nearest street
        Placement FreeStanding(float x, float y, int n)
        {
            int ea, eb; float fx, fy, d;
            if (!g.NearestEdge(x, y, 200f, out ea, out eb, out fx, out fy, out d)) return null;
            float tx = g.NX[eb] - g.NX[ea], ty = g.NY[eb] - g.NY[ea], tl = (float)Math.Sqrt(tx * tx + ty * ty);
            if (tl < 0.5f) return null;
            tx /= tl; ty /= tl;
            float nx = -ty, ny = tx;
            if ((x - fx) * nx + (y - fy) * ny < 0f) { nx = -nx; ny = -ny; }       // the side of the street the station is on
            int perRow = Math.Max(2, (n + 1) / 2);
            float len = perRow * BayW + 7f, wid = 2f * BayL + Aisle + 3f;
            // the car park lies beside the street, a few metres off it, at the station (as near as that allows)
            float off = Math.Max(wid / 2f + 4f, Math.Min(d, wid / 2f + 24f));
            float cx = fx + nx * off, cy = fy + ny * off;
            float along = (x - fx) * tx + (y - fy) * ty;
            cx += tx * Math.Max(-60f, Math.Min(60f, along)); cy += ty * Math.Max(-60f, Math.Min(60f, along));
            Poly p = new Poly();
            p.X = new float[] { cx - tx * len / 2f - nx * wid / 2f, cx + tx * len / 2f - nx * wid / 2f, cx + tx * len / 2f + nx * wid / 2f, cx - tx * len / 2f + nx * wid / 2f, cx - tx * len / 2f - nx * wid / 2f };
            p.Y = new float[] { cy - ty * len / 2f - ny * wid / 2f, cy + ty * len / 2f - ny * wid / 2f, cy + ty * len / 2f + ny * wid / 2f, cy - ty * len / 2f + ny * wid / 2f, cy - ty * len / 2f - ny * wid / 2f };
            p.Finish();
            Lot l = new Lot(); l.P = p; l.Area = len * wid; l.Index = Lots.Count; l.Cx = p.Cx; l.Cy = p.Cy; l.Fill = 0.12f;
            Lots.Add(l);
            for (int gx = (int)Math.Floor(p.MinX / LC); gx <= (int)Math.Floor(p.MaxX / LC); gx++)
                for (int gy = (int)Math.Floor(p.MinY / LC); gy <= (int)Math.Floor(p.MaxY / LC); gy++)
                {
                    List<int> lst; long k = Key(gx, gy);
                    if (!lotGrid.TryGetValue(k, out lst)) { lst = new List<int>(); lotGrid[k] = lst; }
                    lst.Add(l.Index);
                }
            return InLot(l, cx, cy, n, 0f, 0f);
        }

        // a real station: in the car park it stands in (or next to), else on the kerb of the street
        public Placement ForReal(float x, float y, int n, float nodeX, float nodeY)
        {
            Lot l = LotAt(x, y, 22f);
            if (l != null)
            {
                Placement pl = InLot(l, x, y, n, nodeX, nodeY);
                if (pl != null) return pl;
            }
            Placement kerb = AtKerb(x, y, Math.Min(n, 8));
            if (kerb != null) return kerb;
            return FreeStanding(x, y, n);
        }

        // a made up one: big ones in big car parks, small ones in car parks or at a kerb
        public Placement ForMade(int n, float nodeX, float nodeY)
        {
            bool lotWanted = n >= 5 || rnd.Next(100) < 45;
            if (lotWanted && Lots.Count > 0)
                for (int tries = 0; tries < 14; tries++)
                {
                    Lot l = Lots[rnd.Next(Lots.Count)];
                    if (l.Area < n * 22f) continue;
                    List<LotBay> bays = BaysOf(l);
                    if (l.Free < Math.Min(n, 3)) continue;
                    int total = bays.Count;
                    if (total - l.Free + n > Math.Max(3f, total * 0.22f)) continue;      // most of a car park is for everyone else
                    // the entrance is on the street nearest to the car park
                    int node = g.Nearest(l.Cx, l.Cy, 1, true);
                    if (node < 0) continue;
                    Placement pl = InLot(l, l.Cx, l.Cy, n, g.NX[node], g.NY[node]);
                    if (pl != null && pl.Bays.Count >= Math.Min(n, 2)) { pl.Node = node; return pl; }
                }
            // at a kerb: pick a street at random
            for (int tries = 0; tries < 30; tries++)
            {
                Poly r = c.Roads[rnd.Next(c.Roads.Count)];
                if (r.Kind < 3 || r.Kind > 5) continue;
                int k = rnd.Next(r.X.Length);
                Placement pl = AtKerb(r.X[k], r.Y[k], Math.Min(n, 8));
                if (pl != null) return pl;
            }
            return null;
        }
    }
}
