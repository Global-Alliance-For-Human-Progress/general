// Step 2: the city. A made up city seen from above, painted once into one big picture: districts that each have their
// own street grid (turned a different way, with blocks of a different size), wide avenues and a ring road that cut
// across them, a river and a lake with bridges where the avenues cross, parks, and lots and buildings along every block.
// The camera then drifts over it (CityScene).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Threading;

namespace HackerLock
{
    class CityMap
    {
        public const int MW = 5120, MH = 3200;
        const int G = 8;                              // the coarse grid for who owns what: one cell is 8 x 8 pixels
        const int GW = MW / G, GH = MH / G;

        public volatile Bitmap Img;                   // set when the picture is ready
        readonly Random rnd;
        readonly int nd;
        readonly float[] sx, sy, ang, bs, sw;         // the districts: where, which way the grid runs, block size, street width
        readonly byte[,] owner = new byte[GW, GH];
        readonly bool[,] water = new bool[GW, GH];
        readonly bool[,] avenue = new bool[GW, GH];
        readonly Dictionary<long, float[]> ranges = new Dictionary<long, float[]>();   // where each street of each district starts and stops, along itself

        // colours of the picture
        static readonly Color Land = Color.FromArgb(16, 19, 25);
        static readonly Color WaterC = Color.FromArgb(10, 22, 38);
        static readonly Color ParkC = Color.FromArgb(17, 34, 26);
        static readonly Color StreetC = Color.FromArgb(40, 45, 54);
        static readonly Color AvenueC = Color.FromArgb(54, 60, 71);

        public CityMap(int seed)
        {
            rnd = new Random(seed);
            nd = 18;
            sx = new float[nd]; sy = new float[nd]; ang = new float[nd]; bs = new float[nd]; sw = new float[nd];
            for (int i = 0; i < nd; i++)
            {
                // districts are spread out: no two seeds close together
                for (int tries = 0; tries < 200; tries++)
                {
                    float x = (float)rnd.NextDouble() * MW, y = (float)rnd.NextDouble() * MH;
                    bool ok = true;
                    for (int j = 0; j < i; j++) if ((sx[j] - x) * (sx[j] - x) + (sy[j] - y) * (sy[j] - y) < 640f * 640f) { ok = false; break; }
                    sx[i] = x; sy[i] = y;
                    if (ok) break;
                }
                ang[i] = (float)(rnd.NextDouble() * Math.PI);
                bs[i] = 78f + (float)rnd.NextDouble() * 70f;
                sw[i] = bs[i] > 120f ? 7f : 5.5f;
            }
        }

        public void BuildAsync()
        {
            Thread th = new Thread(delegate ()
            {
                try
                {
                    Img = Paint();
                    string dump = Environment.GetEnvironmentVariable("HL_MAPDUMP");   // test only: the whole city as one picture
                    if (dump != null)
                        using (Bitmap small = new Bitmap(2560, 1600))
                        using (Graphics sg = Graphics.FromImage(small))
                        {
                            sg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            sg.DrawImage(Img, new Rectangle(0, 0, 2560, 1600), 0, 0, MW, MH, GraphicsUnit.Pixel);
                            small.Save(dump, ImageFormat.Png);
                        }
                }
                catch (Exception ex) { Program.Fail(ex); }
            });
            th.IsBackground = true;
            th.Priority = ThreadPriority.BelowNormal;
            th.Start();
        }

        static long LineKey(int d, int dir, int k) { return ((long)d << 40) | ((long)dir << 36) | (uint)(k + 100000); }

        // ------------------------------------------------------------------ what walkers and cars need to know

        public int Districts { get { return nd; } }
        public float Sx(int d) { return sx[d]; }
        public float Sy(int d) { return sy[d]; }
        public float Block(int d) { return bs[d]; }
        public void Axes(int d, out float e1x, out float e1y) { e1x = (float)Math.Cos(ang[d]); e1y = (float)Math.Sin(ang[d]); }
        public int DistrictAt(float x, float y) { return Owner(x, y); }
        // a place where a street of this district really is (not in another district's land, not in the water)
        public bool OnStreet(int d, float x, float y) { return Owner(x, y) == d && !Water(x, y); }
        // how far along a street (of district d, direction dir, number k) it runs
        public bool LineRange(int d, int dir, int k, out float t0, out float t1)
        {
            float[] r;
            if (ranges.TryGetValue(LineKey(d, dir, k), out r)) { t0 = r[0]; t1 = r[1]; return true; }
            t0 = t1 = 0f; return false;
        }

        // ------------------------------------------------------------------ the layout

        static float WarpX(float x, float y) { return x + 90f * (float)Math.Sin(y * 0.0031 + 1.7) + 45f * (float)Math.Sin(y * 0.0083 + 0.4); }
        static float WarpY(float x, float y) { return y + 90f * (float)Math.Sin(x * 0.0027 + 0.6) + 45f * (float)Math.Sin(x * 0.0079 + 2.1); }

        static float RiverY(float x) { return MH * 0.52f + 380f * (float)Math.Sin(x * 0.0012 + 1.3) + 140f * (float)Math.Sin(x * 0.0041); }
        static float RiverW(float x) { return 74f + 22f * (float)Math.Sin(x * 0.0023 + 0.5); }

        void Layout()
        {
            for (int gx = 0; gx < GW; gx++)
                for (int gy = 0; gy < GH; gy++)
                {
                    float x = gx * G + G / 2f, y = gy * G + G / 2f;
                    float wx = WarpX(x, y), wy = WarpY(x, y);
                    float bd = float.MaxValue; int best = 0;
                    for (int i = 0; i < nd; i++)
                    {
                        float d = (sx[i] - wx) * (sx[i] - wx) + (sy[i] - wy) * (sy[i] - wy);
                        if (d < bd) { bd = d; best = i; }
                    }
                    owner[gx, gy] = (byte)best;
                    bool w = Math.Abs(y - RiverY(x)) < RiverW(x) / 2f;
                    float lx = (x - MW * 0.22f) / 330f, ly = (y - MH * 0.2f) / 210f;
                    if (lx * lx + ly * ly < 1f) w = true;                      // a lake
                    water[gx, gy] = w;
                }
        }

        bool Water(float x, float y)
        {
            int gx = (int)(x / G), gy = (int)(y / G);
            return gx < 0 || gy < 0 || gx >= GW || gy >= GH || water[gx, gy];
        }

        bool Avenue(float x, float y)
        {
            int gx = (int)(x / G), gy = (int)(y / G);
            return gx >= 0 && gy >= 0 && gx < GW && gy < GH && avenue[gx, gy];
        }

        int Owner(float x, float y)
        {
            int gx = (int)(x / G), gy = (int)(y / G);
            if (gx < 0 || gy < 0 || gx >= GW || gy >= GH) return -1;
            return owner[gx, gy];
        }

        // the avenues and the ring road: smooth curves across the whole city
        List<PointF[]> Avenues()
        {
            List<PointF[]> list = new List<PointF[]>();
            for (int i = 0; i < 4; i++)
            {
                bool horizontal = i % 2 == 0;
                List<PointF> p = new List<PointF>();
                float a = (float)rnd.NextDouble(), b = (float)rnd.NextDouble();
                int n = 6;
                for (int k = 0; k <= n; k++)
                {
                    float t = k / (float)n;
                    float along = -200f + t * ((horizontal ? MW : MH) + 400f);
                    float across = (horizontal ? MH : MW) * (a + (b - a) * t) + 160f * (float)Math.Sin(t * 5.0 + i) + (float)(rnd.NextDouble() - 0.5) * 220f;
                    p.Add(horizontal ? new PointF(along, across) : new PointF(across, along));
                }
                list.Add(p.ToArray());
            }
            // the ring road
            List<PointF> ring = new List<PointF>();
            for (int k = 0; k < 28; k++)
            {
                double a = k * Math.PI * 2.0 / 28.0;
                float r = 1.0f + 0.12f * (float)Math.Sin(a * 3.0 + 0.7) + 0.05f * (float)rnd.NextDouble();
                ring.Add(new PointF(MW / 2f + (float)Math.Cos(a) * 1700f * r, MH / 2f + (float)Math.Sin(a) * 1050f * r));
            }
            list.Add(ring.ToArray());
            return list;
        }

        // ------------------------------------------------------------------ the painting

        Bitmap Paint()
        {
            Layout();
            List<PointF[]> av = Avenues();
            // where the avenues are, on the coarse grid, so that blocks keep clear of them
            using (Bitmap mask = new Bitmap(GW, GH, PixelFormat.Format32bppRgb))
            {
                using (Graphics mg = Graphics.FromImage(mask))
                using (Pen mp = new Pen(Color.White, 24f / G))
                {
                    mg.Clear(Color.Black);
                    mp.LineJoin = LineJoin.Round;
                    for (int i = 0; i < av.Count; i++)
                    {
                        PointF[] q = new PointF[av[i].Length];
                        for (int k = 0; k < q.Length; k++) q[k] = new PointF(av[i][k].X / G, av[i][k].Y / G);
                        if (i == av.Count - 1) mg.DrawClosedCurve(mp, q, 0.5f, FillMode.Winding); else mg.DrawCurve(mp, q, 0.5f);
                    }
                }
                BitmapData bd = mask.LockBits(new Rectangle(0, 0, GW, GH), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
                byte[] raw = new byte[bd.Stride * GH];
                System.Runtime.InteropServices.Marshal.Copy(bd.Scan0, raw, 0, raw.Length);
                for (int y = 0; y < GH; y++) for (int x = 0; x < GW; x++) avenue[x, y] = raw[y * bd.Stride + x * 4] > 100;
                mask.UnlockBits(bd);
            }

            Bitmap bmp = new Bitmap(MW, MH, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Land);
                // water
                using (SolidBrush wb = new SolidBrush(WaterC))
                    for (int gx = 0; gx < GW; gx++)
                        for (int gy = 0; gy < GH; gy++)
                            if (water[gx, gy]) g.FillRectangle(wb, gx * G - 0.5f, gy * G - 0.5f, G + 1f, G + 1f);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                // blocks and the buildings on them, district by district
                for (int d = 0; d < nd; d++) Blocks(g, d);
                // the streets of each district
                for (int d = 0; d < nd; d++) Streets(g, d);
                // the avenues on top, crossing the water as bridges
                using (Pen edge = new Pen(Color.FromArgb(30, 34, 42), 19f))
                using (Pen pen = new Pen(AvenueC, 14f))
                {
                    edge.LineJoin = LineJoin.Round; pen.LineJoin = LineJoin.Round;
                    edge.StartCap = edge.EndCap = LineCap.Round; pen.StartCap = pen.EndCap = LineCap.Round;
                    for (int i = 0; i < av.Count; i++)
                    {
                        if (i == av.Count - 1) { g.DrawClosedCurve(edge, av[i], 0.5f, FillMode.Winding); g.DrawClosedCurve(pen, av[i], 0.5f, FillMode.Winding); }
                        else { g.DrawCurve(edge, av[i], 0.5f); g.DrawCurve(pen, av[i], 0.5f); }
                    }
                }
            }
            return bmp;
        }

        // one district's streets: two sets of lines, one along the grid and one across it, wherever the district owns the land
        void Streets(Graphics g, int d)
        {
            float a = ang[d], step = 6f, diag = (float)Math.Sqrt((double)MW * MW + (double)MH * MH);
            float e1x = (float)Math.Cos(a), e1y = (float)Math.Sin(a), e2x = -e1y, e2y = e1x;
            using (Pen pen = new Pen(StreetC, sw[d]))
            {
                pen.StartCap = pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
                for (int dir = 0; dir < 2; dir++)
                {
                    float ux = dir == 0 ? e1x : e2x, uy = dir == 0 ? e1y : e2y, vx = dir == 0 ? e2x : e1x, vy = dir == 0 ? e2y : e1y;
                    int kmax = (int)(diag / bs[d]) + 1;
                    for (int k = -kmax; k <= kmax; k++)
                    {
                        float ox = sx[d] + vx * k * bs[d], oy = sy[d] + vy * k * bs[d];
                        // some streets stop part of the way, so there are T junctions and dead ends
                        float t0 = -diag, t1 = diag;
                        if (rnd.NextDouble() < 0.16) { if (rnd.Next(2) == 0) t0 = (float)(rnd.NextDouble() - 0.5) * 1400f; else t1 = (float)(rnd.NextDouble() - 0.5) * 1400f; }
                        ranges[LineKey(d, dir, k)] = new float[] { t0, t1 };
                        List<PointF> run = new List<PointF>();
                        for (float t = t0; t <= t1; t += step)
                        {
                            float x = ox + ux * t, y = oy + uy * t;
                            bool inside = x > -20f && y > -20f && x < MW + 20f && y < MH + 20f && Owner(x, y) == d && !Water(x, y);
                            if (inside) run.Add(new PointF(x, y));
                            else { if (run.Count >= 2) g.DrawLines(pen, run.ToArray()); run.Clear(); }
                        }
                        if (run.Count >= 2) g.DrawLines(pen, run.ToArray());
                    }
                }
            }
        }

        // a rotated rectangle: centre, which way it runs, and how big
        static PointF[] Quad(float cx, float cy, float ux, float uy, float hw, float hh)
        {
            float vx = -uy, vy = ux;
            return new PointF[] {
                new PointF(cx - ux * hw - vx * hh, cy - uy * hw - vy * hh), new PointF(cx + ux * hw - vx * hh, cy + uy * hw - vy * hh),
                new PointF(cx + ux * hw + vx * hh, cy + uy * hw + vy * hh), new PointF(cx - ux * hw + vx * hh, cy - uy * hw + vy * hh) };
        }

        // the blocks of one district: parks and buildings
        void Blocks(Graphics g, int d)
        {
            float a = ang[d], b = bs[d], w = sw[d];
            float e1x = (float)Math.Cos(a), e1y = (float)Math.Sin(a), e2x = -e1y, e2y = e1x;
            float diag = (float)Math.Sqrt((double)MW * MW + (double)MH * MH);
            int kmax = (int)(diag / b) + 1;
            float inner = b / 2f - w / 2f - 1.5f;               // half the size of the land between the streets
            for (int i = -kmax; i <= kmax; i++)
                for (int j = -kmax; j <= kmax; j++)
                {
                    float cx = sx[d] + e1x * (i + 0.5f) * b + e2x * (j + 0.5f) * b, cy = sy[d] + e1y * (i + 0.5f) * b + e2y * (j + 0.5f) * b;
                    if (cx < -b || cy < -b || cx > MW + b || cy > MH + b) continue;
                    if (Owner(cx, cy) != d) continue;
                    // the block needs to be mostly in this district and out of the water; avenues are drawn on top of it
                    int outside = 0; bool wet = false;
                    for (int c = 0; c < 4; c++)
                    {
                        float px = cx + (c % 2 == 0 ? -inner : inner) * e1x + (c < 2 ? -inner : inner) * e2x, py = cy + (c % 2 == 0 ? -inner : inner) * e1y + (c < 2 ? -inner : inner) * e2y;
                        if (Owner(px, py) != d) outside++;
                        if (Water(px, py)) wet = true;
                    }
                    if (outside >= 2 || wet || Avenue(cx, cy)) continue;
                    // the further from the middle, the more open land between the blocks
                    float rx = (cx - MW / 2f) / (MW / 2f), ry = (cy - MH / 2f) / (MH / 2f), rr = (float)Math.Sqrt(rx * rx + ry * ry);
                    if (rnd.NextDouble() < Math.Max(0f, Math.Min(0.7f, (rr - 0.6f) * 1.1f))) continue;
                    double roll = rnd.NextDouble();
                    if (roll < 0.06)
                    {
                        // a park
                        using (SolidBrush pb = new SolidBrush(ParkC)) g.FillPolygon(pb, Quad(cx, cy, e1x, e1y, inner, inner));
                        using (SolidBrush tb = new SolidBrush(Color.FromArgb(22, 46, 32)))
                            for (int k = 0; k < 26; k++)
                            {
                                float u = ((float)rnd.NextDouble() * 2f - 1f) * inner * 0.9f, v = ((float)rnd.NextDouble() * 2f - 1f) * inner * 0.9f, r = 2.5f + (float)rnd.NextDouble() * 3f;
                                g.FillEllipse(tb, cx + e1x * u + e2x * v - r, cy + e1y * u + e2y * v - r, r * 2f, r * 2f);
                            }
                        continue;
                    }
                    Buildings(g, cx, cy, e1x, e1y, inner, roll < 0.2 && rr < 0.8f);
                }
        }

        // the buildings of one block: lots along its edges and, in a big block, one or two in the middle
        void Buildings(Graphics g, float cx, float cy, float e1x, float e1y, float inner, bool tall)
        {
            float e2x = -e1y, e2y = e1x;
            int tone = rnd.Next(0, 10);
            Color baseC = tall ? Color.FromArgb(46 + tone, 52 + tone, 62 + tone) : Color.FromArgb(32 + tone, 37 + tone, 46 + tone);
            using (Pen outline = new Pen(Color.FromArgb(52 + tone, 58 + tone, 70 + tone), 1f))
            {
                // the four sides: lots one after another along each, as deep as a building is
                for (int side = 0; side < 4; side++)
                {
                    float ux = side % 2 == 0 ? e1x : e2x, uy = side % 2 == 0 ? e1y : e2y;          // along the side
                    float nx = side % 2 == 0 ? e2x : e1x, ny = side % 2 == 0 ? e2y : e1y;          // across the block
                    float sign = side < 2 ? -1f : 1f;
                    float pos = -inner + 1f;
                    while (pos < inner - 8f)
                    {
                        float lw = 11f + (float)rnd.NextDouble() * 20f;
                        if (pos + lw > inner) lw = inner - pos;
                        float depth = (tall ? 20f : 12f) + (float)rnd.NextDouble() * (tall ? 28f : 18f);
                        depth = Math.Min(depth, inner * 0.82f);
                        float mu = pos + lw / 2f, mv = sign * (inner - depth / 2f - 1f);
                        float qx = cx + ux * mu + nx * mv, qy = cy + uy * mu + ny * mv;
                        Color c = Color.FromArgb(Math.Min(255, baseC.R + rnd.Next(-5, 6)), Math.Min(255, baseC.G + rnd.Next(-5, 6)), Math.Min(255, baseC.B + rnd.Next(-5, 6)));
                        PointF[] q = Quad(qx, qy, ux, uy, Math.Max(1f, lw / 2f - 0.8f), depth / 2f);
                        using (SolidBrush sb = new SolidBrush(c)) g.FillPolygon(sb, q);
                        g.DrawPolygon(outline, q);
                        pos += lw + 0.8f;
                    }
                }
                // the middle of a big block
                if (inner > 40f && rnd.NextDouble() < 0.7)
                {
                    float hw = inner * (0.22f + (float)rnd.NextDouble() * 0.2f), hh = inner * (0.2f + (float)rnd.NextDouble() * 0.2f);
                    PointF[] q = Quad(cx, cy, e1x, e1y, hw, hh);
                    using (SolidBrush sb = new SolidBrush(Color.FromArgb(baseC.R + 4, baseC.G + 4, baseC.B + 4))) g.FillPolygon(sb, q);
                    g.DrawPolygon(outline, q);
                }
            }
        }
    }

    // someone on foot or in a car, moving along the streets of the city
    class Walker
    {
        public int D, Dir, K;          // the district, which way the street runs, which street
        public float T, V;             // how far along it, and how fast (a minus is the other way)
        public bool Car;
        public float X, Y, Hx = 1f, Hy;
    }

    // the camera drifting over the city, slowly, and the people and cars moving on its streets
    class CityScene : Scene
    {
        readonly SaverForm f;
        readonly CityMap map;
        readonly DateTime start = DateTime.UtcNow;
        readonly Random rnd = new Random(Guid.NewGuid().GetHashCode());
        readonly List<Walker> walkers = new List<Walker>();
        const int Count = 2600;
        float cx = CityMap.MW / 2f, cy = CityMap.MH / 2f, zoom = 1.2f;
        DateTime last = DateTime.UtcNow;
        double age;
        float vx0, vy0, vw, vh;        // the part of the map on the screen

        static CityMap shared;
        static readonly object gate = new object();

        public CityScene(SaverForm form)
        {
            f = form;
            lock (gate)
            {
                if (shared == null) { shared = new CityMap(20260427); shared.BuildAsync(); }
                map = shared;
            }
        }

        // where a walker is, from the street it is on
        void Place(Walker w)
        {
            float e1x, e1y; map.Axes(w.D, out e1x, out e1y);
            float e2x = -e1y, e2y = e1x, b = map.Block(w.D);
            float ux = w.Dir == 0 ? e1x : e2x, uy = w.Dir == 0 ? e1y : e2y, vx = w.Dir == 0 ? e2x : e1x, vy = w.Dir == 0 ? e2y : e1y;
            w.X = map.Sx(w.D) + vx * w.K * b + ux * w.T; w.Y = map.Sy(w.D) + vy * w.K * b + uy * w.T;
            float s = w.V >= 0f ? 1f : -1f;
            w.Hx = ux * s; w.Hy = uy * s;
        }

        // a new walker on a street near the camera
        bool Spawn(Walker w, float nearX, float nearY, float spread)
        {
            for (int tries = 0; tries < 12; tries++)
            {
                float px = nearX + ((float)rnd.NextDouble() * 2f - 1f) * spread, py = nearY + ((float)rnd.NextDouble() * 2f - 1f) * spread * 0.7f;
                if (px < 0 || py < 0 || px >= CityMap.MW || py >= CityMap.MH) continue;
                int d = map.DistrictAt(px, py);
                if (d < 0) continue;
                float e1x, e1y; map.Axes(d, out e1x, out e1y);
                float e2x = -e1y, e2y = e1x, b = map.Block(d), dx = px - map.Sx(d), dy = py - map.Sy(d);
                int dir = rnd.Next(2);
                float along = dir == 0 ? dx * e1x + dy * e1y : dx * e2x + dy * e2y, across = dir == 0 ? dx * e2x + dy * e2y : dx * e1x + dy * e1y;
                int k = (int)Math.Round(across / b);
                float t0, t1;
                if (!map.LineRange(d, dir, k, out t0, out t1) || along < t0 || along > t1) continue;
                w.D = d; w.Dir = dir; w.K = k; w.T = along;
                w.Car = rnd.NextDouble() < 0.28;
                float speed = w.Car ? 26f + (float)rnd.NextDouble() * 22f : 5f + (float)rnd.NextDouble() * 5f;
                w.V = rnd.Next(2) == 0 ? speed : -speed;
                Place(w);
                if (!map.OnStreet(d, w.X, w.Y)) continue;
                return true;
            }
            return false;
        }

        void Move(Walker w, float dt)
        {
            float b = map.Block(w.D), oldT = w.T;
            w.T += w.V * dt;
            // at a crossing, some turn into the other street
            float lo = Math.Min(oldT, w.T), hi = Math.Max(oldT, w.T);
            int m = (int)Math.Floor(hi / b);
            if (m * b > lo && m * b <= hi && rnd.NextDouble() < 0.4)
            {
                int oldDir = w.Dir, oldK = w.K; float oldV = w.V, newT = w.T;
                int nd = 1 - w.Dir, nk = m;
                float nt = w.K * b, t0, t1;
                if (map.LineRange(w.D, nd, nk, out t0, out t1) && nt >= t0 && nt <= t1)
                {
                    float speed = Math.Abs(w.V);
                    w.Dir = nd; w.K = nk; w.T = nt; w.V = rnd.Next(2) == 0 ? speed : -speed;
                    Place(w);
                    if (map.OnStreet(w.D, w.X, w.Y)) return;
                    w.Dir = oldDir; w.K = oldK; w.V = oldV; w.T = newT;
                }
            }
            float r0, r1;
            Place(w);
            if (!map.LineRange(w.D, w.Dir, w.K, out r0, out r1) || w.T < r0 || w.T > r1 || !map.OnStreet(w.D, w.X, w.Y))
            {
                // the street ends (or the river is there): turn round
                w.T = oldT; w.V = -w.V;
                Place(w);
            }
        }

        public override void Step()
        {
            DateTime now = DateTime.UtcNow;
            float dt = (float)Math.Min(0.1, (now - last).TotalSeconds);
            last = now;
            age = (now - start).TotalSeconds;
            // a slow wandering path
            double t = age;
            cx = CityMap.MW / 2f + 1500f * (float)Math.Sin(t * 0.021) + 500f * (float)Math.Sin(t * 0.047 + 1.0);
            cy = CityMap.MH / 2f + 800f * (float)Math.Sin(t * 0.015 + 0.8) + 300f * (float)Math.Sin(t * 0.039);
            zoom = 1.25f + 0.22f * (float)Math.Sin(t * 0.011 + 2.0);
            if (map.Img == null) return;
            float spread = Math.Max(f.W, f.H) / zoom * 0.95f;
            // the walkers: people and cars come up near the camera, and the ones that have fallen far behind are given a new place
            int budget = 60;
            while (walkers.Count < Count && budget-- > 0)
            {
                Walker w = new Walker();
                if (Spawn(w, cx, cy, spread)) walkers.Add(w);
            }
            for (int i = 0; i < walkers.Count; i++)
            {
                Walker w = walkers[i];
                Move(w, dt);
                float dx = w.X - cx, dy = w.Y - cy;
                if ((dx * dx + dy * dy > spread * spread * 1.6f) && budget-- > 0) Spawn(w, cx, cy, spread);
            }
        }

        public override void Draw(Graphics g)
        {
            g.Clear(Color.Black);
            Bitmap img = map.Img;
            if (img == null) return;
            vw = f.W / zoom; vh = f.H / zoom;
            vx0 = Math.Max(0f, Math.Min(CityMap.MW - vw, cx - vw / 2f)); vy0 = Math.Max(0f, Math.Min(CityMap.MH - vh, cy - vh / 2f));
            GraphicsState st = g.Save();
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.SmoothingMode = SmoothingMode.None;
            g.CompositingMode = CompositingMode.SourceCopy;
            g.DrawImage(img, new RectangleF(0, 0, f.W, f.H), new RectangleF(vx0, vy0, vw, vh), GraphicsUnit.Pixel);
            g.Restore(st);
            // the people and cars
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float sc = zoom;
            using (SolidBrush person = new SolidBrush(Color.FromArgb(235, 232, 240, 255)))
            using (SolidBrush carB = new SolidBrush(Color.FromArgb(235, 255, 214, 120)))
                foreach (Walker w in walkers)
                {
                    float sx = (w.X - vx0) * sc, sy = (w.Y - vy0) * sc;
                    if (sx < -10f || sy < -10f || sx > f.W + 10f || sy > f.H + 10f) continue;
                    if (!w.Car) { g.FillEllipse(person, sx - 1.8f, sy - 1.8f, 3.6f, 3.6f); continue; }
                    // a car is a short bar along the street
                    float hl = 4.2f * sc, hw = 1.7f * sc;
                    PointF[] q = { new PointF(sx - w.Hx * hl - w.Hy * hw, sy - w.Hy * hl + w.Hx * hw), new PointF(sx + w.Hx * hl - w.Hy * hw, sy + w.Hy * hl + w.Hx * hw), new PointF(sx + w.Hx * hl + w.Hy * hw, sy + w.Hy * hl - w.Hx * hw), new PointF(sx - w.Hx * hl + w.Hy * hw, sy - w.Hy * hl - w.Hx * hw) };
                    g.FillPolygon(carB, q);
                }
        }
    }
}
