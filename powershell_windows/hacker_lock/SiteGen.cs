// A place anywhere in the world that has no map of its own: streets, houses, fields, woods and water made up for it, in the
// same form as the real city packs, so the people, the cars, the lights and the assets all work on it exactly as they do in
// a real city. The same seed always gives the same place. Three kinds: a TOWN (a grid of streets with houses, a bypass road),
// a VILLAGE (a main street with side streets and houses along it, off a highway) and a CROSSROADS (a highway and a country
// road with a few farm buildings and a petrol station, and miles of fields).
using System;
using System.Collections.Generic;
using System.Drawing;

namespace HackerLock
{
    static class SiteGen
    {
        public const int Town = 0, Village = 1, Crossroads = 2;
        const float HW = 4200f, HH = 2625f;

        sealed class Ctx
        {
            public Random R;
            public RealCity C;
            public float Ox, Oy, Dx, Dy, Nx, Ny, Off;      // the centre, the way the highway runs, its normal, how far the highway is from the centre
            public int Hcls;
            public readonly List<float> Joints = new List<float>();
            public float Wob1, Wob2, Ph1, Ph2;
            public float F(double a, double b) { return (float)(a + R.NextDouble() * (b - a)); }
        }

        static Poly MakePoly(int kind, IList<PointF> pts)
        {
            Poly p = new Poly(); p.Kind = kind; p.X = new float[pts.Count]; p.Y = new float[pts.Count];
            for (int i = 0; i < pts.Count; i++) { p.X[i] = pts[i].X; p.Y[i] = pts[i].Y; }
            p.Finish(); return p;
        }

        static void Road(Ctx k, int cls, params PointF[] pts) { k.C.Roads.Add(MakePoly(cls, pts)); }

        static PointF[] Blob(Ctx k, float cx, float cy, float rx, float ry, int n)
        {
            PointF[] r = new PointF[n];
            float rot = k.F(0, 6.28);
            for (int i = 0; i < n; i++)
            {
                double a = i * 6.2832 / n, j = 0.72 + k.R.NextDouble() * 0.5;
                float ex = (float)(Math.Cos(a) * rx * j), ey = (float)(Math.Sin(a) * ry * j);
                r[i] = new PointF(cx + ex * (float)Math.Cos(rot) - ey * (float)Math.Sin(rot), cy + ex * (float)Math.Sin(rot) + ey * (float)Math.Cos(rot));
            }
            return r;
        }

        // the highway: a gently winding road across the whole picture; a point of it from where it is along (metres from the centre)
        static PointF Hw(Ctx k, float t)
        {
            float w = k.Wob1 * (float)Math.Sin(t / 700f + k.Ph1) + k.Wob2 * (float)Math.Sin(t / 230f + k.Ph2) + k.Off;
            return new PointF(k.Ox + k.Dx * t + k.Nx * w, k.Oy + k.Dy * t + k.Ny * w);
        }

        static bool Inside(PointF p, float m) { return Math.Abs(p.X) < HW - m && Math.Abs(p.Y) < HH - m; }

        static void Highway(Ctx k)
        {
            List<float> ts = new List<float>();
            for (float t = -9000f; t <= 9000f; t += 120f)
            {
                bool near = false; foreach (float j in k.Joints) if (Math.Abs(j - t) < 3f) near = true;
                if (!near) ts.Add(t);
            }
            foreach (float j in k.Joints) ts.Add(j);
            ts.Sort();
            List<PointF> pts = new List<PointF>();
            float last = float.MinValue;
            foreach (float t in ts)
            {
                if (t - last < 0.5f) continue; last = t;
                PointF p = Hw(k, t);
                if (!Inside(p, -10f)) { if (pts.Count > 1) break; pts.Clear(); continue; }
                pts.Add(p);
            }
            if (pts.Count > 1) Road(k, k.Hcls, pts.ToArray());
        }

        // houses along a road, on both sides, set back from it
        static void Frontage(Ctx k, PointF[] line, float spacing, float setBack, int kindMix, float fill)
        {
            float run = 0f;
            for (int i = 0; i + 1 < line.Length; i++)
            {
                float dx = line[i + 1].X - line[i].X, dy = line[i + 1].Y - line[i].Y, len = (float)Math.Sqrt(dx * dx + dy * dy);
                if (len < 1f) continue;
                float ux = dx / len, uy = dy / len, nx = -uy, ny = ux;
                float s = run;
                for (; s < len; s += spacing * k.F(0.8, 1.3))
                    for (int side = -1; side <= 1; side += 2)
                    {
                        if (k.R.NextDouble() > fill) continue;
                        float w = k.F(8, 15), d = k.F(7, 11), off = setBack + d / 2f + k.F(0, 5);
                        float cx = line[i].X + ux * s + nx * off * side, cy = line[i].Y + uy * s + ny * off * side;
                        if (!Inside(new PointF(cx, cy), 40f)) continue;
                        int kind = kindMix == 1 && k.R.NextDouble() < 0.35 ? 1 : k.R.NextDouble() < 0.12 ? 3 : 0;
                        AddBox(k, cx, cy, w, d, ux, uy, kind);
                    }
                run = s - len;
            }
        }

        static void AddBox(Ctx k, float cx, float cy, float w, float d, float ux, float uy, int kind)
        {
            float vx = -uy, vy = ux, a = w / 2f, b = d / 2f;
            PointF[] q = {
                new PointF(cx - ux * a - vx * b, cy - uy * a - vy * b), new PointF(cx + ux * a - vx * b, cy + uy * a - vy * b),
                new PointF(cx + ux * a + vx * b, cy + uy * a + vy * b), new PointF(cx - ux * a + vx * b, cy - uy * a + vy * b) };
            k.C.Buildings.Add(MakePoly(kind, q));
        }

        // fields, woods and water over the whole picture, left clear where the place is
        static void Land(Ctx k, float clearX, float clearY, float clearRx, float clearRy)
        {
            int fields = 14 + k.R.Next(8), woods = 7 + k.R.Next(6);
            for (int i = 0; i < fields; i++)
            {
                float cx = k.F(-HW, HW), cy = k.F(-HH, HH);
                if (Math.Abs(cx - clearX) < clearRx && Math.Abs(cy - clearY) < clearRy) continue;
                k.C.Green.Add(MakePoly(2, Blob(k, cx, cy, k.F(260, 800), k.F(200, 520), 9)));
            }
            for (int i = 0; i < woods; i++)
            {
                float cx = k.F(-HW, HW), cy = k.F(-HH, HH);
                if (Math.Abs(cx - clearX) < clearRx && Math.Abs(cy - clearY) < clearRy) continue;
                k.C.Green.Add(MakePoly(1, Blob(k, cx, cy, k.F(120, 420), k.F(100, 300), 9)));
            }
            if (k.R.NextDouble() < 0.6)
            {
                float cx = k.F(-HW * 0.8f, HW * 0.8f), cy = k.F(-HH * 0.8f, HH * 0.8f);
                if (!(Math.Abs(cx - clearX) < clearRx + 300f && Math.Abs(cy - clearY) < clearRy + 300f)) k.C.Water.Add(MakePoly(0, Blob(k, cx, cy, k.F(200, 520), k.F(140, 340), 12)));
            }
            if (k.R.NextDouble() < 0.7)
            {
                float y0 = k.F(-HH * 0.9f, HH * 0.9f), amp = k.F(120, 380), ph = k.F(0, 6.28f), lam = k.F(900, 1800), y = 0f;
                List<PointF> pts = new List<PointF>();
                for (float x = -HW - 50f; x <= HW + 50f; x += 90f) { y += k.F(-18, 18); pts.Add(new PointF(x, Math.Max(-HH - 60f, Math.Min(HH + 60f, y0 + amp * (float)Math.Sin(x / lam + ph) + y)))); }
                k.C.Water.Add(MakePoly(1, pts));
            }
        }

        // a street of the place: from where it starts, heading somewhere, curving a little; the points are on the street itself
        static PointF[] Wander(Ctx k, PointF from, float hx, float hy, float length, float step, float bend)
        {
            List<PointF> pts = new List<PointF> { from };
            float ang = (float)Math.Atan2(hy, hx);
            PointF p = from;
            for (float s = 0f; s < length; s += step)
            {
                ang += k.F(-bend, bend);
                p = new PointF(p.X + (float)Math.Cos(ang) * step, p.Y + (float)Math.Sin(ang) * step);
                if (!Inside(p, 30f)) break;
                pts.Add(p);
            }
            return pts.ToArray();
        }

        public static RealCity Make(int seed, int kind)
        {
            Ctx k = new Ctx(); k.R = new Random(seed);
            k.C = new RealCity(); k.C.HalfW = HW; k.C.HalfH = HH;
            k.C.Name = kind == Town ? "TOWN" : kind == Village ? "VILLAGE" : "CROSSROADS";
            k.C.Generated = true;
            k.C.CarShare = kind == Town ? 0.45f : 0.8f;
            float ang = k.F(0, 3.1416f);
            k.Dx = (float)Math.Cos(ang); k.Dy = (float)Math.Sin(ang); k.Nx = -k.Dy; k.Ny = k.Dx;
            k.Ox = k.F(-500, 500); k.Oy = k.F(-300, 300);
            k.Wob1 = k.F(60, 260); k.Wob2 = k.F(8, 35); k.Ph1 = k.F(0, 6.28f); k.Ph2 = k.F(0, 6.28f);
            k.Hcls = k.R.NextDouble() < 0.35 ? 0 : 1;
            if (kind == Town) MakeTown(k); else if (kind == Village) MakeVillage(k); else MakeCrossroads(k);
            Highway(k);
            return k.C;
        }

        // ------------------------------------------------------------------------------------------ a town

        static void MakeTown(Ctx k)
        {
            float bx = k.F(100, 140), by = k.F(80, 110), rx = k.F(1400, 2200), ry = k.F(900, 1400);
            k.Off = (k.R.NextDouble() < 0.5 ? -1f : 1f) * (ry + k.F(250, 500));      // the highway passes by the edge of the town
            float th = k.F(0, 6.28f), ct = (float)Math.Cos(th), st = (float)Math.Sin(th);
            int nx = (int)(rx / bx) + 1, ny = (int)(ry / by) + 1;
            PointF[,] v = new PointF[2 * nx + 1, 2 * ny + 1];
            bool[,] on = new bool[2 * nx + 1, 2 * ny + 1];
            for (int i = -nx; i <= nx; i++)
                for (int j = -ny; j <= ny; j++)
                {
                    float lx = i * bx + k.F(-9, 9), ly = j * by + k.F(-8, 8);
                    v[i + nx, j + ny] = new PointF(k.Ox + lx * ct - ly * st, k.Oy + lx * st + ly * ct);
                    float ex = i * bx / rx, ey = j * by / ry;
                    on[i + nx, j + ny] = ex * ex + ey * ey <= 1f && Inside(v[i + nx, j + ny], 60f);
                }
            Land(k, k.Ox, k.Oy, rx * 1.1f, ry * 1.1f);
            for (int i = -nx; i <= nx; i++)
                for (int j = -ny; j <= ny; j++)
                {
                    if (!on[i + nx, j + ny]) continue;
                    PointF a = v[i + nx, j + ny];
                    float ratio = (float)Math.Sqrt((i * bx / rx) * (i * bx / rx) + (j * by / ry) * (j * by / ry));
                    for (int dir = 0; dir < 2; dir++)
                    {
                        int ii = i + (dir == 0 ? 1 : 0), jj = j + (dir == 1 ? 1 : 0);
                        if (ii > nx || jj > ny || !on[ii + nx, jj + ny]) continue;
                        bool arterial = dir == 0 ? j % 4 == 0 : i % 5 == 0;
                        if (!arterial && k.R.NextDouble() < 0.07) continue;
                        int cls = (dir == 0 && j == 0) || (dir == 1 && i == 0) ? 2 : arterial ? 3 : ratio > 0.85f ? 5 : 4;
                        PointF b = v[ii + nx, jj + ny];
                        Road(k, cls, a, b);
                        if (arterial && k.R.NextDouble() < 0.3) k.C.Crossings.Add(new float[] { (a.X + b.X) / 2f, (a.Y + b.Y) / 2f });
                    }
                }
            // the houses: in every block that has all four corners
            for (int i = -nx; i < nx; i++)
                for (int j = -ny; j < ny; j++)
                {
                    if (!(on[i + nx, j + ny] && on[i + 1 + nx, j + ny] && on[i + 1 + nx, j + 1 + ny] && on[i + nx, j + 1 + ny])) continue;
                    PointF a = v[i + nx, j + ny], b = v[i + 1 + nx, j + ny], c = v[i + 1 + nx, j + 1 + ny], d = v[i + nx, j + 1 + ny];
                    float ratio = (float)Math.Sqrt(((i + 0.5f) * bx / rx) * ((i + 0.5f) * bx / rx) + ((j + 0.5f) * by / ry) * ((j + 0.5f) * by / ry));
                    if (k.R.NextDouble() < 0.06)
                    {
                        k.C.Green.Add(MakePoly(0, new PointF[] { Mix(a, b, c, d, 0.1f, 0.1f), Mix(a, b, c, d, 0.9f, 0.1f), Mix(a, b, c, d, 0.9f, 0.9f), Mix(a, b, c, d, 0.1f, 0.9f) }));
                        continue;
                    }
                    int want = ratio < 0.3f ? 6 : ratio < 0.7f ? 5 : 3, placed = 0;
                    List<PointF> got = new List<PointF>();
                    for (int t = 0; t < 16 && placed < want; t++)
                    {
                        PointF p = Mix(a, b, c, d, k.F(0.2, 0.8), k.F(0.2, 0.8));
                        float w = k.F(8, 20), dd = k.F(7, 14);
                        bool clash = false; foreach (PointF o in got) if ((o.X - p.X) * (o.X - p.X) + (o.Y - p.Y) * (o.Y - p.Y) < w * w * 0.85f) { clash = true; break; }
                        if (clash) continue;
                        got.Add(p); placed++;
                        int kind = ratio < 0.3f && k.R.NextDouble() < 0.55 ? 1 : ratio > 0.8f && k.R.NextDouble() < 0.25 ? 2 : k.R.NextDouble() < 0.08 ? 3 : 0;
                        AddBox(k, p.X, p.Y, w, dd, ct, st, kind);
                    }
                }
            // the town is joined to the highway by two roads from its nearest corners
            LinkTown(k, v, on, nx, ny);
        }

        static PointF Mix(PointF a, PointF b, PointF c, PointF d, float u, float w)
        {
            float x0 = a.X + (b.X - a.X) * u, y0 = a.Y + (b.Y - a.Y) * u, x1 = d.X + (c.X - d.X) * u, y1 = d.Y + (c.Y - d.Y) * u;
            return new PointF(x0 + (x1 - x0) * w, y0 + (y1 - y0) * w);
        }

        static void LinkTown(Ctx k, PointF[,] v, bool[,] on, int nx, int ny)
        {
            float[] used = new float[2]; int n = 0;
            for (int pass = 0; pass < 2; pass++)
            {
                float best = float.MaxValue; PointF bp = new PointF(); float bt = 0f;
                for (int i = 0; i < v.GetLength(0); i++)
                    for (int j = 0; j < v.GetLength(1); j++)
                    {
                        if (!on[i, j]) continue;
                        PointF p = v[i, j];
                        float t = (p.X - k.Ox) * k.Dx + (p.Y - k.Oy) * k.Dy;
                        if (pass == 1 && Math.Abs(t - used[0]) < 700f) continue;
                        PointF h = Hw(k, t);
                        float d = (h.X - p.X) * (h.X - p.X) + (h.Y - p.Y) * (h.Y - p.Y);
                        if (d < best && Inside(h, 20f)) { best = d; bp = p; bt = t; }
                    }
                if (best == float.MaxValue) continue;
                used[n++] = bt; k.Joints.Add(bt);
                Road(k, 2, bp, Hw(k, bt));
            }
        }

        // ------------------------------------------------------------------------------------------ a village

        static void MakeVillage(Ctx k)
        {
            k.Off = k.F(-80, 80);
            float t0 = k.F(-500, 500);
            k.Joints.Add(t0);
            PointF h = Hw(k, t0);
            float side = k.R.NextDouble() < 0.5 ? -1f : 1f;
            float len = k.F(700, 1200);
            PointF[] main = Wander(k, h, k.Nx * side, k.Ny * side, len, 55f, 0.12f);
            Land(k, main[main.Length - 1].X, main[main.Length - 1].Y, 600f, 400f);
            if (main.Length > 1) Road(k, 3, main);
            List<PointF[]> streets = new List<PointF[]> { main };
            for (int m = 3; m < main.Length - 1; m += 2 + k.R.Next(2))
                for (int sd = -1; sd <= 1; sd += 2)
                {
                    if (k.R.NextDouble() < 0.35) continue;
                    float dx = main[m + 1].X - main[m - 1].X, dy = main[m + 1].Y - main[m - 1].Y, l = (float)Math.Sqrt(dx * dx + dy * dy);
                    if (l < 1f) continue;
                    PointF[] sidest = Wander(k, main[m], -dy / l * sd, dx / l * sd, k.F(110, 330), 45f, 0.18f);
                    if (sidest.Length > 1) { Road(k, 5, sidest); streets.Add(sidest); }
                }
            if (main.Length > 1) k.C.Crossings.Add(new float[] { main[Math.Min(main.Length - 1, 4)].X, main[Math.Min(main.Length - 1, 4)].Y });
            foreach (PointF[] s in streets) Frontage(k, s, s == main ? 26f : 34f, s == main ? 11f : 9f, s == main ? 1 : 0, s == main ? 0.8f : 0.6f);
            if (main.Length > 3) k.C.Green.Add(MakePoly(0, Blob(k, main[main.Length / 2].X + side * 120f * k.Nx, main[main.Length / 2].Y + side * 120f * k.Ny, 60f, 45f, 8)));
        }

        // ------------------------------------------------------------------------------------------ a crossroads in open country

        static void MakeCrossroads(Ctx k)
        {
            k.Off = k.F(-120, 120);
            float t0 = k.F(-700, 700);
            k.Joints.Add(t0);
            PointF h = Hw(k, t0);
            Land(k, h.X, h.Y, 500f, 350f);
            PointF[] a = Wander(k, h, k.Nx, k.Ny, k.F(2000, 4000), 70f, 0.05f), b = Wander(k, h, -k.Nx, -k.Ny, k.F(2000, 4000), 70f, 0.05f);
            if (a.Length > 1) Road(k, 3, a);
            if (b.Length > 1) Road(k, 3, b);
            // a farm track off one side, with the farm
            PointF[] side = a.Length > 6 ? a : b;
            if (side.Length > 6)
            {
                int m = 4 + k.R.Next(Math.Max(1, side.Length - 6));
                float dx = side[m + 1].X - side[m - 1].X, dy = side[m + 1].Y - side[m - 1].Y, l = (float)Math.Sqrt(dx * dx + dy * dy);
                if (l > 1f)
                {
                    PointF[] track = Wander(k, side[m], -dy / l, dx / l, k.F(180, 420), 40f, 0.1f);
                    if (track.Length > 1)
                    {
                        Road(k, 5, track);
                        PointF e = track[track.Length - 1];
                        float ux = dx / l, uy = dy / l;
                        AddBox(k, e.X, e.Y, 22f, 11f, ux, uy, 0);
                        AddBox(k, e.X + 26f * -uy, e.Y + 26f * ux, 30f, 14f, ux, uy, 3);
                        AddBox(k, e.X - 24f * -uy, e.Y - 24f * ux, 16f, 12f, ux, uy, 3);
                    }
                }
            }
            // the petrol station and a few buildings at the junction
            float hx = h.X, hy = h.Y;
            AddBox(k, hx + k.Dx * 38f + k.Nx * 34f, hy + k.Dy * 38f + k.Ny * 34f, 24f, 14f, k.Dx, k.Dy, 1);
            AddBox(k, hx - k.Dx * 42f - k.Nx * 36f, hy - k.Dy * 42f - k.Ny * 36f, 18f, 12f, k.Dx, k.Dy, 0);
            AddBox(k, hx - k.Dx * 70f + k.Nx * 40f, hy - k.Dy * 70f + k.Ny * 40f, 14f, 10f, k.Dx, k.Dy, 0);
            k.C.Crossings.Add(new float[] { hx + k.Dx * 14f, hy + k.Dy * 14f });
            foreach (PointF[] s in new PointF[][] { a, b }) if (s.Length > 4) Frontage(k, s, 120f, 14f, 0, 0.35f);
        }
    }
}
