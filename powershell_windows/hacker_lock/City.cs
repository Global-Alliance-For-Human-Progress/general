// Step 2: the city. A made up city seen from above, painted once into one big picture: districts that each have their
// own street grid (turned a different way, with blocks of a different size), wide avenues and a ring road that cut
// across them, a river and a lake with bridges where the avenues cross, parks, and lots and buildings along every block.
// The camera then drifts over it (CityScene).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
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
        public float T, V, Slow = 1f;  // how far along it, how fast it wants to go (a minus is the other way), and how much the one in front holds it back (0 to 1)
        public bool Car;
        public float CX, CY;           // the middle of the street where it is
        public float X, Y, Hx = 1f, Hy;
        public string Num = "", Name = "";
        public int Cls;                // 0 irrelevant, 1 relevant, 2 threat
        public bool Seen;              // the Machine has classified this number
        public int Id;
        public float StopT, JDist;     // how long it has stood still, and how far it is from the next crossing
    }

    // the camera drifting over the city, the people and cars on its streets, and the one person the Machine follows
    class CityScene : Scene
    {
        readonly SaverForm f;
        readonly CityMap map;
        readonly DateTime start = DateTime.UtcNow;
        readonly Random rnd = new Random(Guid.NewGuid().GetHashCode());
        readonly List<Walker> walkers = new List<Walker>();
        readonly Dictionary<long, List<Walker>> lanes = new Dictionary<long, List<Walker>>();
        readonly List<PointF> trail = new List<PointF>();
        const int Count = 2600;
        float cx = CityMap.MW / 2f, cy = CityMap.MH / 2f, zoom = 1.2f;
        DateTime last = DateTime.UtcNow, nextTrail = DateTime.UtcNow;
        double age;
        float vx0, vy0, vw, vh;        // the part of the map on the screen
        // what the Machine is doing: 0 surveying the whole city, 1 and 2 analysing a candidate that turns out not to be the one,
        // 3 the target is found, 4 breaking into their phone, 5 pulling back out; then it starts again somewhere else
        int stage = -1;
        double stageT0;
        float tx, ty, tz = 0.5f;       // where the camera is going
        float logz = (float)Math.Log(1.2);
        readonly PointF[] cand = new PointF[3];
        Walker subject, probe;
        float probeScore, probeFinal;
        string[] hackText = new string[0]; float[] hackAt = new float[0];
        readonly List<string> hackShown = new List<string>();
        int hackNext;
        float hackP;
        const double DSurvey = 8.0, DCand = 8.5, DFound = 4.0, DHack = 24.0, DOut = 5.0;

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

        static float Smooth(float x) { x = Math.Max(0f, Math.Min(1f, x)); return x * x * (3f - 2f * x); }

        // where a walker is, from the street it is on: people keep to the pavement and cars to their lane, each going its own way on its own side
        void Place(Walker w)
        {
            float e1x, e1y; map.Axes(w.D, out e1x, out e1y);
            float e2x = -e1y, e2y = e1x, b = map.Block(w.D);
            float ux = w.Dir == 0 ? e1x : e2x, uy = w.Dir == 0 ? e1y : e2y, vx = w.Dir == 0 ? e2x : e1x, vy = w.Dir == 0 ? e2y : e1y;
            w.CX = map.Sx(w.D) + vx * w.K * b + ux * w.T; w.CY = map.Sy(w.D) + vy * w.K * b + uy * w.T;
            float s = w.V >= 0f ? 1f : -1f, off = (w.Car ? 1.7f : 3.3f) * s;
            w.X = w.CX - uy * off; w.Y = w.CY + ux * off;
            w.Hx = ux * s; w.Hy = uy * s;
        }

        // a new walker on a street near the camera
        bool Spawn(Walker w, float nearX, float nearY, float spread, bool checkCrowd)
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
                float speed = w.Car ? 7f + (float)rnd.NextDouble() * 5f : 1.6f + (float)rnd.NextDouble() * 0.9f;   // about 40 to 60 km/h and a brisk walk, a map pixel being about 1.3 m
                w.V = rnd.Next(2) == 0 ? speed : -speed;
                w.Slow = 1f;
                Place(w);
                if (!map.OnStreet(d, w.CX, w.CY)) continue;
                bool crowded = false;
                if (checkCrowd) foreach (Walker o in walkers)
                {
                    if (o == w) continue;
                    float ox = o.X - w.X, oy = o.Y - w.Y;
                    if (ox * ox + oy * oy < (w.Car || o.Car ? 14f * 14f : 3f * 3f)) { crowded = true; break; }
                }
                if (crowded) continue;
                w.Num = Intel.NewNumber(); w.Name = Intel.NewName(); w.Cls = Intel.NewClass(); w.Seen = false; w.Id = rnd.Next(); w.StopT = 0f;
                return true;
            }
            return false;
        }

        void Move(Walker w, float dt)
        {
            float b = map.Block(w.D), oldT = w.T, step = w.V * w.Slow * dt;
            w.T += step;
            // at a crossing, some turn into the other street
            float lo = Math.Min(oldT, w.T), hi = Math.Max(oldT, w.T);
            int m = (int)Math.Floor(hi / b);
            if (m * b > lo && m * b <= hi && rnd.NextDouble() < 0.4)
            {
                int oldDir = w.Dir, oldK = w.K; float oldV = w.V, newT = w.T;
                int nd = 1 - w.Dir, nk = m;
                float nt = w.K * b, t0, t1;
                bool nup = rnd.Next(2) == 0;
                float range = w.Car ? 12f : 3.5f;
                if (map.LineRange(w.D, nd, nk, out t0, out t1) && nt >= t0 && nt <= t1 && !LaneBusy(w.D, nd, nk, w.Car, nup, nt, range, w))
                {
                    float speed = Math.Abs(w.V);
                    w.Dir = nd; w.K = nk; w.T = nt; w.V = nup ? speed : -speed;
                    Place(w);
                    if (map.OnStreet(w.D, w.CX, w.CY)) return;
                    w.Dir = oldDir; w.K = oldK; w.V = oldV; w.T = newT;
                }
            }
            float r0, r1;
            Place(w);
            if (!map.LineRange(w.D, w.Dir, w.K, out r0, out r1) || w.T < r0 || w.T > r1 || !map.OnStreet(w.D, w.CX, w.CY))
            {
                // the street ends (or the river is there): turn round, when there is room in the other lane
                w.T = oldT;
                if (w.StopT > 9f || !LaneBusy(w.D, w.Dir, w.K, w.Car, w.V < 0f, w.T, w.Car ? 12f : 3.5f, w)) w.V = -w.V;
                Place(w);
            }
        }

        static long LaneKey(int d, int dir, int k, bool car, bool up) { return ((long)d << 40) | ((long)dir << 38) | ((long)(car ? 1 : 0) << 37) | ((long)(up ? 1 : 0) << 36) | (uint)(k + 100000); }

        // is somebody of the same kind already in that lane near that place (so nobody turns or turns round into them)
        bool LaneBusy(int d, int dir, int k, bool car, bool up, float t, float range, Walker except)
        {
            List<Walker> l;
            if (!lanes.TryGetValue(LaneKey(d, dir, k, car, up), out l)) return false;
            foreach (Walker o in l) if (o != except && Math.Abs(o.T - t) < range) return true;
            return false;
        }

        // each one keeps its distance from the one in front on the same side of the same street, and stops if it has to
        void KeepApart()
        {
            foreach (List<Walker> l in lanes.Values) l.Clear();
            foreach (Walker w in walkers)
            {
                long key = LaneKey(w.D, w.Dir, w.K, w.Car, w.V >= 0f);
                List<Walker> l;
                if (!lanes.TryGetValue(key, out l)) { l = new List<Walker>(); lanes[key] = l; }
                l.Add(w);
            }
            foreach (List<Walker> l in lanes.Values)
            {
                if (l.Count == 0) continue;
                bool up = l[0].V >= 0f;
                l.Sort(delegate (Walker a, Walker b2) { return up ? b2.T.CompareTo(a.T) : a.T.CompareTo(b2.T); });   // the one in front first
                for (int i = 0; i < l.Count; i++)
                {
                    Walker w = l[i];
                    if (i == 0) { w.Slow = 1f; continue; }
                    Walker lead = l[i - 1];
                    float gap = Math.Abs(lead.T - w.T), min = w.Car ? 9f : 2.6f;
                    w.Slow = gap < min ? 0f : Math.Min(1f, (gap - min) / (min * 1.5f));
                }
            }
        }

        // the traffic lights: every crossing has one, two phases of a 30 second round (one street green while the other is red),
        // each crossing a little out of step with the next
        int LightState(int d, int a, int c, int dir)
        {
            double t = (age + ((d * 131 + a * 17 + c * 29) & 31)) % 30.0;
            int dir0 = t < 13.0 ? 0 : t < 15.0 ? 1 : 2, dir1 = t < 15.0 ? 2 : t < 28.0 ? 0 : 1;      // 0 green, 1 amber, 2 red
            return dir == 0 ? dir0 : dir1;
        }

        // cars stop at a red light (and an amber one they cannot get through), people wait at the kerb for the green
        void Signals()
        {
            foreach (Walker w in walkers)
            {
                float b = map.Block(w.D);
                int m = w.V >= 0f ? (int)Math.Ceiling(w.T / b + 1e-4f) : (int)Math.Floor(w.T / b - 1e-4f);
                w.JDist = Math.Abs(m * b - w.T);
                int a = w.Dir == 0 ? m : w.K, c = w.Dir == 0 ? w.K : m;
                int ls = LightState(w.D, a, c, w.Dir);
                if (ls == 0) continue;
                if (w.Car)
                {
                    if (w.JDist < 14f && (ls == 2 || w.JDist > 5f)) w.Slow = Math.Min(w.Slow, w.JDist > 3.5f ? (w.JDist - 3.5f) / 10.5f : 0f);
                }
                else if (w.JDist < 2.6f && w.JDist > 0.4f) w.Slow = Math.Min(w.Slow, (w.JDist - 0.4f) / 2.2f < 0.15f ? 0f : (w.JDist - 0.4f) / 2.2f);
            }
        }

        // test only (HL_CRASH): how many pairs of cars overlap right now
        public static int Overlaps; public static long OverlapSum, OverlapFrames;
        void CountOverlaps()
        {
            int n = 0;
            for (int i = 0; i < walkers.Count; i++)
            {
                Walker a = walkers[i];
                if (!a.Car) continue;
                for (int j = i + 1; j < walkers.Count; j++)
                {
                    Walker b = walkers[j];
                    if (!b.Car) continue;
                    float dx = b.X - a.X, dy = b.Y - a.Y;
                    if (Math.Abs(dx) > 9f || Math.Abs(dy) > 9f) continue;
                    float along = Math.Abs(dx * a.Hx + dy * a.Hy), lat = Math.Abs(-dx * a.Hy + dy * a.Hx);
                    float bl = Math.Abs(b.Hx * a.Hx + b.Hy * a.Hy) > 0.7f ? 8.4f : 5.5f;   // lengthwise or across
                    if (along < bl * 0.95f && lat < (bl > 8f ? 2.6f : 5.5f)) n++;
                }
            }
            Overlaps = n; OverlapSum += n; OverlapFrames++;
        }

        // ------------------------------------------------------------------ what the Machine does

        // everybody near a place is given a place near it (while the camera is too far out to show them)
        void Repopulate(float x, float y, float spread)
        {
            foreach (Walker w in walkers) Spawn(w, x, y, spread, false);
        }

        void EnterStage(int next)
        {
            stage = next; stageT0 = age;
            Intel.Phase = new string[] { "SURVEYING THE CITY", "ANALYSING A CANDIDATE", "ANALYSING A CANDIDATE", "TARGET FOUND", "BREAKING INTO THE PHONE", "ACCESS COMPLETE" }[next];
            if (next == 0)
            {
                subject = null; probe = null; Intel.Tracking = false; trail.Clear();
                // three places that need a look, a good way apart
                int got = 0;
                for (int tries = 0; tries < 400 && got < 3; tries++)
                {
                    Walker tmp = new Walker();
                    if (!Spawn(tmp, 400f + (float)rnd.NextDouble() * (CityMap.MW - 800f), 400f + (float)rnd.NextDouble() * (CityMap.MH - 800f), 10f, false)) continue;
                    bool ok = true;
                    for (int i = 0; i < got; i++) { float dx = cand[i].X - tmp.CX, dy = cand[i].Y - tmp.CY; if (dx * dx + dy * dy < 1000f * 1000f) ok = false; }
                    if (ok) cand[got++] = new PointF(tmp.CX, tmp.CY);
                }
                while (got < 3) { cand[got] = new PointF(CityMap.MW * (0.3f + 0.2f * got), CityMap.MH * 0.5f); got++; }
            }
            else if (next == 1 || next == 2) { Repopulate(cand[next - 1].X, cand[next - 1].Y, 1300f); probe = null; probeScore = 0f; probeFinal = 0.18f + (float)rnd.NextDouble() * 0.3f; }
            else if (next == 3)
            {
                Repopulate(cand[2].X, cand[2].Y, 1300f);
                Walker best = NearestPerson(cand[2].X, cand[2].Y);
                subject = best;
                if (subject != null)
                {
                    subject.Cls = rnd.Next(100) < 70 ? 1 : 2; subject.Seen = true;
                    Intel.Report(subject.Num, subject.Name, "DISTRICT " + (subject.D + 1).ToString("00", CultureInfo.InvariantCulture), subject.Cls);
                    Intel.Tracking = true; Intel.SubNumber = subject.Num; Intel.SubName = subject.Name; Intel.SubClass = subject.Cls; Intel.SubSince = DataScene.Now();
                    trail.Clear(); trail.Add(new PointF(subject.X, subject.Y));
                }
                MakeHack();
            }
        }

        void MakeHack()
        {
            CultureInfo ci = CultureInfo.InvariantCulture;
            string imei = ""; for (int i = 0; i < 15; i++) imei += rnd.Next(10);
            string[] t = {
                "[*] TARGET " + (subject != null ? subject.Num : "?"), "[*] LOCATING THE PHONE ON CELL TOWER " + rnd.Next(1000, 9999), "[+] PHONE FOUND  IMEI " + imei,
                "[*] SENDING A SILENT MESSAGE", "[+] HANDSHAKE ESTABLISHED", "[*] EXPLOIT 3 OF 12", "[-] REFUSED, TRYING ANOTHER WAY", "[*] EXPLOIT 7 OF 12",
                "[+] SANDBOX ESCAPED", "[+] ROOT ACCESS", "[*] COPYING CONTACTS", "[+] CONTACTS  " + rnd.Next(140, 420), "[+] MESSAGES  " + rnd.Next(2000, 9000).ToString("N0", ci),
                "[+] LOCATION HISTORY  90 DAYS", "[+] MICROPHONE ON", "[+] TARGET COMPROMISED" };
            float[] at = { 0f, 0.04f, 0.10f, 0.16f, 0.22f, 0.28f, 0.36f, 0.44f, 0.52f, 0.60f, 0.66f, 0.72f, 0.78f, 0.84f, 0.90f, 0.96f };
            hackText = t; hackAt = at; hackNext = 0; hackP = 0f; hackShown.Clear(); Intel.HackLines.Clear(); Intel.HackProgress = 0f;
        }

        public override void Step()
        {
            DateTime now = DateTime.UtcNow;
            float dt = (float)Math.Min(0.1, (now - last).TotalSeconds);
            last = now;
            age = (now - start).TotalSeconds;
            Intel.Tick();
            if (map.Img == null) { cx = CityMap.MW / 2f; cy = CityMap.MH / 2f; zoom = 0.5f; logz = (float)Math.Log(0.5); return; }
            if (stage < 0) { cx = CityMap.MW / 2f; cy = CityMap.MH / 2f; logz = (float)Math.Log(0.5); EnterStage(0); }

            double st = age - stageT0;
            float zoomWide = 0.5f;
            switch (stage)
            {
                case 0:
                    tx = CityMap.MW / 2f + 500f * (float)Math.Sin(age * 0.05); ty = CityMap.MH / 2f + 300f * (float)Math.Cos(age * 0.04); tz = zoomWide;
                    if (st > DSurvey) EnterStage(1);
                    break;
                case 1:
                case 2:
                    {
                        PointF c = cand[stage - 1];
                        tx = c.X; ty = c.Y; tz = st < 0.9 || st > DCand - 1.6 ? zoomWide : 1.7f;
                        if (probe == null && st > 2.4) probe = NearestPerson(c.X, c.Y);
                        probeScore = (float)Math.Max(0.0, Math.Min(1.0, (st - 3.0) / 3.3)) * probeFinal;
                        if (st > DCand) EnterStage(stage + 1);
                    }
                    break;
                case 3:
                    if (subject != null) { tx = subject.X; ty = subject.Y; }
                    tz = st < 0.8 ? zoomWide : 2.6f;
                    if (st > DFound) EnterStage(4);
                    break;
                case 4:
                    if (subject != null) { tx = subject.X; ty = subject.Y; }
                    tz = 2.6f;
                    hackP = (float)Math.Min(1.0, st / DHack);
                    while (hackNext < hackText.Length && hackP >= hackAt[hackNext])
                    {
                        hackShown.Add(hackText[hackNext]); Intel.HackLines.Add(hackText[hackNext]);
                        if (Intel.HackLines.Count > 14) Intel.HackLines.RemoveAt(0);
                        if (hackShown.Count > 22) hackShown.RemoveAt(0);
                        hackNext++;
                    }
                    Intel.HackProgress = hackP > 0.36f && hackP < 0.5f ? 0.34f : hackP;
                    if (st > DHack) EnterStage(5);
                    break;
                case 5:
                    tx = CityMap.MW / 2f; ty = CityMap.MH / 2f; tz = zoomWide;
                    if (st > DOut) EnterStage(0);
                    break;
            }
            // the camera glides to where it is told: position and zoom each ease in and out
            float kp = (stage == 4 || stage == 3) && tz > 2f ? 5f : 1.5f;
            cx += (tx - cx) * (1f - (float)Math.Exp(-kp * dt)); cy += (ty - cy) * (1f - (float)Math.Exp(-kp * dt));
            logz += ((float)Math.Log(tz) - logz) * (1f - (float)Math.Exp(-1.7f * dt));
            zoom = (float)Math.Exp(logz);
            if (subject != null && stage >= 3 && now >= nextTrail) { nextTrail = now.AddMilliseconds(250); trail.Add(new PointF(subject.X, subject.Y)); if (trail.Count > 90) trail.RemoveAt(0); }
            if (subject != null) { Intel.SubSpeed = Math.Abs(subject.V * subject.Slow); Intel.SubWhere = "DISTRICT " + (subject.D + 1).ToString("00", CultureInfo.InvariantCulture); }

            // the people and cars: the ones that have fallen far behind are given a new place near the camera
            float spread = Math.Max(f.W, f.H) / Math.Max(zoom, 1f) * 0.95f;
            int budget = 60;
            while (walkers.Count < Count && budget-- > 0)
            {
                Walker w = new Walker();
                if (Spawn(w, cx, cy, spread, true)) walkers.Add(w);
            }
            KeepApart();
            Signals();
            if (Environment.GetEnvironmentVariable("HL_CRASH") != null) CountOverlaps();
            for (int i = 0; i < walkers.Count; i++)
            {
                Walker w = walkers[i];
                Move(w, dt);
                float dx = w.X - cx, dy = w.Y - cy;
                if (w != subject && w != probe && zoom > 1f && (dx * dx + dy * dy > spread * spread * 1.6f) && budget-- > 0) Spawn(w, cx, cy, spread, true);
            }
        }

        Walker NearestPerson(float x, float y)
        {
            Walker best = null; float bd = float.MaxValue;
            foreach (Walker w in walkers) { if (w.Car) continue; float dx = w.X - x, dy = w.Y - y, d = dx * dx + dy * dy; if (d < bd) { bd = d; best = w; } }
            return best;
        }

        static void Brackets(Graphics g, Pen p, float x, float y, float h)
        {
            float k = Math.Max(2.5f, h * 0.5f);
            g.DrawLines(p, new PointF[] { new PointF(x - h, y - h + k), new PointF(x - h, y - h), new PointF(x - h + k, y - h) });
            g.DrawLines(p, new PointF[] { new PointF(x + h - k, y - h), new PointF(x + h, y - h), new PointF(x + h, y - h + k) });
            g.DrawLines(p, new PointF[] { new PointF(x - h, y + h - k), new PointF(x - h, y + h), new PointF(x - h + k, y + h) });
            g.DrawLines(p, new PointF[] { new PointF(x + h - k, y + h), new PointF(x + h, y + h), new PointF(x + h, y + h - k) });
        }

        static Color ClassColor(int c) { return c == 2 ? Pal.Red : c == 1 ? Pal.Yellow : Pal.Pale; }

        PointF ToScreen(float x, float y) { return new PointF((x - vx0) * zoom, (y - vy0) * zoom); }

        // the traffic light heads at every crossing on the screen: a dot on each of the four sides, in the colour of the street it faces
        void DrawLights(Graphics g)
        {
            float rad = Math.Max(1.4f, 1.5f * zoom);
            Color[] lc = { Color.FromArgb(60, 255, 110), Color.FromArgb(255, 190, 40), Color.FromArgb(255, 60, 50) };
            for (int d = 0; d < map.Districts; d++)
            {
                float e1x, e1y; map.Axes(d, out e1x, out e1y);
                float e2x = -e1y, e2y = e1x, b = map.Block(d), sx = map.Sx(d), sy = map.Sy(d);
                float amin = 1e9f, amax = -1e9f, bmin = 1e9f, bmax = -1e9f;
                for (int c = 0; c < 4; c++)
                {
                    float px = (c % 2 == 0 ? vx0 : vx0 + vw) - sx, py = (c < 2 ? vy0 : vy0 + vh) - sy;
                    float a = (px * e1x + py * e1y) / b, bb = (px * e2x + py * e2y) / b;
                    amin = Math.Min(amin, a); amax = Math.Max(amax, a); bmin = Math.Min(bmin, bb); bmax = Math.Max(bmax, bb);
                }
                for (int a = (int)Math.Floor(amin); a <= (int)Math.Ceiling(amax); a++)
                    for (int c = (int)Math.Floor(bmin); c <= (int)Math.Ceiling(bmax); c++)
                    {
                        float x = sx + e1x * a * b + e2x * c * b, y = sy + e1y * a * b + e2y * c * b;
                        if (x < vx0 - 10f || x > vx0 + vw + 10f || y < vy0 - 10f || y > vy0 + vh + 10f || !map.OnStreet(d, x, y)) continue;
                        float t0, t1;
                        if (!map.LineRange(d, 0, c, out t0, out t1) || a * b < t0 || a * b > t1) continue;
                        if (!map.LineRange(d, 1, a, out t0, out t1) || c * b < t0 || c * b > t1) continue;
                        PointF p = ToScreen(x, y);
                        int s0 = LightState(d, a, c, 0), s1 = LightState(d, a, c, 1);
                        float o = 4.8f * zoom;
                        using (SolidBrush b0 = new SolidBrush(lc[s0])) { g.FillEllipse(b0, p.X + e1x * o - rad, p.Y + e1y * o - rad, rad * 2f, rad * 2f); g.FillEllipse(b0, p.X - e1x * o - rad, p.Y - e1y * o - rad, rad * 2f, rad * 2f); }
                        using (SolidBrush b1 = new SolidBrush(lc[s1])) { g.FillEllipse(b1, p.X + e2x * o - rad, p.Y + e2y * o - rad, rad * 2f, rad * 2f); g.FillEllipse(b1, p.X - e2x * o - rad, p.Y - e2y * o - rad, rad * 2f, rad * 2f); }
                    }
            }
        }

        // a banner at the top: what the Machine is doing now
        void DrawBanner(Graphics g, Look look, string l1, string l2, Color col)
        {
            float x0 = 640f, x1 = f.W - 480f, w = Math.Min(x1 - x0, 760f), x = (x0 + x1) / 2f - w / 2f, y = 36f;
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(185, 0, 10, 16))) g.FillRectangle(bg, x, y, w, 66f);
            using (Pen e = new Pen(Color.FromArgb(220, col), 1.4f)) g.DrawRectangle(e, x, y, w, 66f);
            using (SolidBrush b = new SolidBrush(col)) g.FillRectangle(b, x, y, 5f, 66f);
            using (SolidBrush b = new SolidBrush(col)) g.DrawString(l1, look.Mid, b, x + 18f, y + 8f);
            using (SolidBrush b = new SolidBrush(Pal.Pale)) g.DrawString(l2, look.Small, b, x + 18f, y + 38f);
        }

        public override void Draw(Graphics g)
        {
            g.Clear(Color.Black);
            Bitmap img = map.Img;
            if (img == null) return;
            vw = f.W / zoom; vh = f.H / zoom;
            vx0 = Math.Max(0f, Math.Min(CityMap.MW - vw, cx - vw / 2f)); vy0 = Math.Max(0f, Math.Min(CityMap.MH - vh, cy - vh / 2f));
            GraphicsState st0 = g.Save();
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.SmoothingMode = SmoothingMode.None;
            g.CompositingMode = CompositingMode.SourceCopy;
            g.DrawImage(img, new RectangleF(0, 0, f.W, f.H), new RectangleF(vx0, vy0, vw, vh), GraphicsUnit.Pixel);
            g.Restore(st0);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float sc = zoom;
            Look look = f.Look;
            double st = age - stageT0;

            if (sc >= 0.95f) DrawLights(g);

            // where the one being followed has been
            if (subject != null && trail.Count > 1 && stage >= 3)
            {
                PointF[] tp = new PointF[trail.Count];
                for (int i = 0; i < tp.Length; i++) tp[i] = ToScreen(trail[i].X, trail[i].Y);
                using (Pen tr = new Pen(Color.FromArgb(150, ClassColor(subject.Cls)), 1.6f)) g.DrawLines(tr, tp);
            }

            // the people and cars, and the box the Machine puts round each (not from far out, where they would be specks)
            int people = 0, cars = 0;
            List<Walker> labelled = new List<Walker>();
            if (sc >= 0.95f)
            {
                using (SolidBrush person = new SolidBrush(Color.FromArgb(235, 232, 240, 255)))
                using (SolidBrush carB = new SolidBrush(Color.FromArgb(235, 255, 214, 120)))
                using (Pen irr = new Pen(Color.FromArgb(120, 222, 228, 234), 1f))
                using (Pen rel = new Pen(Color.FromArgb(230, 255, 206, 40), 1.4f))
                using (Pen thr = new Pen(Color.FromArgb(240, 235, 58, 58), 1.6f))
                    foreach (Walker w in walkers)
                    {
                        float sx = (w.X - vx0) * sc, sy = (w.Y - vy0) * sc;
                        if (sx < -10f || sy < -10f || sx > f.W + 10f || sy > f.H + 10f) continue;
                        if (w.Car) cars++; else people++;
                        if (!w.Seen) { w.Seen = true; Intel.Report(w.Num, w.Name, "DISTRICT " + (w.D + 1).ToString("00", CultureInfo.InvariantCulture), w.Cls); }
                        if (!w.Car) g.FillEllipse(person, sx - 1.8f, sy - 1.8f, 3.6f, 3.6f);
                        else
                        {
                            float hl = 4.2f * sc, hw = 1.3f * sc;
                            PointF[] q = { new PointF(sx - w.Hx * hl - w.Hy * hw, sy - w.Hy * hl + w.Hx * hw), new PointF(sx + w.Hx * hl - w.Hy * hw, sy + w.Hy * hl + w.Hx * hw), new PointF(sx + w.Hx * hl + w.Hy * hw, sy + w.Hy * hl - w.Hx * hw), new PointF(sx - w.Hx * hl + w.Hy * hw, sy - w.Hy * hl - w.Hx * hw) };
                            g.FillPolygon(carB, q);
                        }
                        if (w == subject || w == probe) continue;
                        float h = (w.Car ? 8.5f : 6f) * Math.Min(2.2f, 0.7f + 0.55f * sc);
                        Brackets(g, w.Cls == 2 ? thr : w.Cls == 1 ? rel : irr, sx, sy, h);
                        if (w.Cls > 0 && labelled.Count < 7) labelled.Add(w);
                    }
                Intel.PeopleInView = people; Intel.CarsInView = cars;
            }
            using (SolidBrush plate = new SolidBrush(Color.FromArgb(140, 0, 0, 0)))
                foreach (Walker w in labelled)
                {
                    float sx = (w.X - vx0) * sc, sy = (w.Y - vy0) * sc;
                    string t = w.Num + "  " + Intel.ClassName[w.Cls];
                    SizeF sz = g.MeasureString(t, look.Tiny);
                    g.FillRectangle(plate, sx + 10f, sy - 18f, sz.Width, 14f);
                    using (SolidBrush b = new SolidBrush(ClassColor(w.Cls))) g.DrawString(t, look.Tiny, b, sx + 10f, sy - 19f);
                }

            switch (stage)
            {
                case 0: DrawSurvey(g, look, st); break;
                case 1:
                case 2: DrawProbe(g, look, st); break;
                case 3:
                case 4:
                case 5: DrawTarget(g, look, st); break;
            }
        }

        // the whole city from far out: a sweep, and the places that need a look turning up one by one
        void DrawSurvey(Graphics g, Look look, double st)
        {
            float w = f.W, h = f.H;
            PointF c = new PointF(w / 2f, h / 2f);
            float ang = (float)(age * 1.2);
            float rmax = (float)Math.Sqrt(w * w + h * h) / 2f;
            using (Pen ring = new Pen(Color.FromArgb(50, 90, 230, 255), 1f))
                for (int i = 1; i <= 5; i++) g.DrawEllipse(ring, c.X - rmax * i / 5f, c.Y - rmax * i / 5f, rmax * 2f * i / 5f, rmax * 2f * i / 5f);
            for (int k = 0; k < 22; k++)
            {
                float a = ang - k * 0.035f;
                using (Pen p = new Pen(Color.FromArgb(Math.Max(0, 120 - k * 5), 90, 230, 255), 2f)) g.DrawLine(p, c.X, c.Y, c.X + (float)Math.Cos(a) * rmax, c.Y + (float)Math.Sin(a) * rmax);
            }
            for (int i = 0; i < 3; i++)
            {
                double born = 2.0 + i * 1.7;
                if (st < born) continue;
                PointF p = ToScreen(cand[i].X, cand[i].Y);
                float a = Math.Min(1f, (float)((st - born) / 0.6));
                float r = 16f + (float)((st - born) * 22.0 % 30.0);
                using (Pen e = new Pen(Color.FromArgb((int)(220 * a), Pal.Yellow), 2f)) { g.DrawEllipse(e, p.X - 14f, p.Y - 14f, 28f, 28f); }
                using (Pen e = new Pen(Color.FromArgb((int)(110 * a * (1f - (r - 16f) / 30f)), Pal.Yellow), 1.4f)) g.DrawEllipse(e, p.X - r, p.Y - r, r * 2f, r * 2f);
                using (SolidBrush plate = new SolidBrush(Color.FromArgb((int)(170 * a), 0, 0, 0))) g.FillRectangle(plate, p.X + 18f, p.Y - 10f, 150f, 18f);
                using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(255 * a), Pal.Yellow))) g.DrawString("CANDIDATE " + (i + 1) + "  //  " + (int)(30 + 40 * (0.5 + 0.5 * Math.Sin(age * 3 + i))) + "%", look.Tiny, b, p.X + 22f, p.Y - 8f);
            }
            long scanned = (long)(Intel.Classified % 1000000000L + st * 3200000.0);
            DrawBanner(g, look, "SURVEYING THE CITY", "SCANNING " + scanned.ToString("N0", CultureInfo.InvariantCulture) + " NUMBERS  //  LOOKING FOR A MATCH", Pal.Green);
        }

        // one candidate looked at closely: a person is picked out, compared, and dismissed
        void DrawProbe(Graphics g, Look look, double st)
        {
            int n = stage;
            if (probe != null && zoom > 1.2f)
            {
                PointF p = ToScreen(probe.X, probe.Y);
                float close = 1f - Smooth((float)((st - 2.4) / 0.8));
                float h = 14f + 50f * close;
                bool done = st > DCand - 2.1;
                Color col = done ? Pal.Red : Pal.Yellow;
                using (Pen pen = new Pen(Color.FromArgb(240, col), 2f)) Brackets(g, pen, p.X, p.Y, h);
                string t1 = (done ? "NO MATCH  " : "COMPARING  ") + (int)(probeScore * 100f) + "%";
                SizeF sz = g.MeasureString(t1, look.Small);
                using (SolidBrush plate = new SolidBrush(Color.FromArgb(180, 0, 0, 0))) g.FillRectangle(plate, p.X + h + 8f, p.Y - 22f, Math.Max(sz.Width, 170f) + 6f, 40f);
                using (SolidBrush b = new SolidBrush(col)) g.DrawString(t1, look.Small, b, p.X + h + 10f, p.Y - 21f);
                using (SolidBrush b = new SolidBrush(Pal.Pale)) g.DrawString(probe.Num, look.Tiny, b, p.X + h + 10f, p.Y - 2f);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(70, 255, 255, 255))) g.FillRectangle(b, p.X + h + 10f, p.Y + 12f, 150f, 4f);
                using (SolidBrush b = new SolidBrush(col)) g.FillRectangle(b, p.X + h + 10f, p.Y + 12f, 150f * Math.Min(1f, probeScore / Math.Max(0.01f, probeFinal)), 4f);
            }
            DrawBanner(g, look, "ANALYSING  //  CANDIDATE " + n + " OF 3", probe != null && st > 2.4 ? "COMPARING " + probe.Num + " AGAINST THE TARGET" : "GOING IN ON THE PLACE", Pal.Yellow);
        }

        // the target found, then their phone broken into
        void DrawTarget(Graphics g, Look look, double st)
        {
            if (subject == null) return;
            float a = stage == 5 ? 1f - Smooth((float)(st / 1.6)) : Smooth((float)(st / 0.8));
            if (a < 0.02f) { if (stage == 5) DrawBanner(g, look, "ACCESS COMPLETE", "EVERYTHING ON THE PHONE IS COPIED  //  BACK TO THE CITY", Pal.Green); return; }
            PointF p = ToScreen(subject.X, subject.Y);
            Color c = ClassColor(subject.Cls);
            float closing = stage == 3 ? 1f - Smooth((float)(st / 3.5)) : 0f;
            float h = 15f + 60f * closing + 2.5f * (float)Math.Sin(age * 5.0);
            if (zoom > 1.2f)
            {
                using (Pen pen = new Pen(Color.FromArgb((int)(240 * a), c), 2.2f)) Brackets(g, pen, p.X, p.Y, h);
                using (Pen pen = new Pen(Color.FromArgb((int)(120 * a), c), 1f)) { g.DrawLine(pen, p.X - h - 24f, p.Y, p.X - h - 4f, p.Y); g.DrawLine(pen, p.X + h + 4f, p.Y, p.X + h + 24f, p.Y); g.DrawLine(pen, p.X, p.Y - h - 24f, p.X, p.Y - h - 4f); g.DrawLine(pen, p.X, p.Y + h + 4f, p.X, p.Y + h + 24f); }
                using (SolidBrush plate = new SolidBrush(Color.FromArgb((int)(170 * a), 0, 0, 0)))
                using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(255 * a), c)))
                {
                    string t1 = (stage == 3 ? "MATCH 98.7%  " : subject.Cls == 2 ? "THREAT  " : "RELEVANT  ") + subject.Num;
                    SizeF sz = g.MeasureString(t1, look.Small);
                    g.FillRectangle(plate, p.X + h + 8f, p.Y - 22f, sz.Width + 6f, 18f);
                    g.DrawString(t1, look.Small, b, p.X + h + 10f, p.Y - 21f);
                }
            }
            DrawFile(g, look, a);
            if (stage == 3) DrawBanner(g, look, "TARGET FOUND", "MATCH 98.7%  //  " + subject.Name, Pal.Red);
            else if (stage == 4) DrawBanner(g, look, "BREAKING INTO THE PHONE", ((int)(Intel.HackProgress * 100f)) + "%  //  " + subject.Num, Pal.Red);
            else DrawBanner(g, look, "ACCESS COMPLETE", "EVERYTHING ON THE PHONE IS COPIED  //  BACK TO THE CITY", Pal.Green);
            if (stage >= 4) DrawHack(g, look, a);
        }

        // the terminal that breaks into the phone, step by step
        void DrawHack(Graphics g, Look look, float a)
        {
            float x = f.W - 460f, y = 290f, w = 424f, h = 372f;
            using (SolidBrush bg = new SolidBrush(Color.FromArgb((int)(190 * a), 0, 8, 6))) g.FillRectangle(bg, x, y, w, h);
            using (Pen e = new Pen(Color.FromArgb((int)(200 * a), Pal.Green), 1f)) g.DrawRectangle(e, x, y, w, h);
            using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(255 * a), Pal.Green))) g.DrawString("ROOT@MACHINE  //  PHONE", look.Tiny, b, x + 14f, y + 10f);
            int rows = 15;
            int from = Math.Max(0, hackShown.Count - rows);
            for (int i = from; i < hackShown.Count; i++)
            {
                Color col = Color.FromArgb(150, 200, 180);
                string line = hackShown[i];
                if (line.StartsWith("[+]")) col = Color.FromArgb(120, 255, 150); else if (line.StartsWith("[-]")) col = Color.FromArgb(255, 190, 80);
                using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(255 * a), col))) g.DrawString(line.Length > 52 ? line.Substring(0, 52) : line, look.Term, b, x + 14f, y + 34f + (i - from) * 20f);
            }
            float p = Intel.HackProgress;
            using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(70 * a), 255, 255, 255))) g.FillRectangle(b, x + 14f, y + h - 30f, w - 28f, 8f);
            using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(255 * a), p >= 0.99f ? Pal.Green : Pal.Red))) g.FillRectangle(b, x + 14f, y + h - 30f, (w - 28f) * Math.Max(0f, Math.Min(1f, p)), 8f);
            using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(255 * a), Pal.Pale))) g.DrawString("BREACH " + (int)(p * 100f) + "%", look.Tiny, b, x + 14f, y + h - 50f);
        }

        // the subject's file, top right
        void DrawFile(Graphics g, Look look, float a)
        {
            float x = f.W - 460f, y = 36f, w = 424f, h = 232f;
            Color c = ClassColor(subject.Cls);
            using (SolidBrush bg = new SolidBrush(Color.FromArgb((int)(185 * a), 0, 10, 16))) g.FillRectangle(bg, x, y, w, h);
            using (Pen e = new Pen(Color.FromArgb((int)(220 * a), c), 1f)) g.DrawRectangle(e, x, y, w, h);
            double since = Math.Max(0.0, DataScene.Now() - Intel.SubSince);
            CultureInfo ci = CultureInfo.InvariantCulture;
            string[] lines = {
                "NAME      " + subject.Name, "CLASS     " + Intel.ClassName[subject.Cls], "WHERE     " + Intel.SubWhere,
                "SPEED     " + (Intel.SubSpeed * 1.3f).ToString("0.0", ci) + " M/S", "FOLLOWED  " + ((int)since / 60).ToString("00", ci) + ":" + ((int)since % 60).ToString("00", ci) };
            using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(255 * a), Pal.Green))) g.DrawString("SUBJECT  //  BEING FOLLOWED", look.Tiny, b, x + 14f, y + 10f);
            using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(255 * a), c))) g.DrawString(subject.Num, look.Big, b, x + 12f, y + 28f);
            for (int i = 0; i < lines.Length; i++) using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(255 * a), Pal.Pale))) g.DrawString(lines[i], look.Term, b, x + 14f, y + 96f + i * 24f);
        }
    }
}
