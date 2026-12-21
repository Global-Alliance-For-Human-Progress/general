// God's Eye: the wall of camera feeds. Every tile is a made up camera (a street, a square, a corridor, a road) with
// people and cars moving in it, every face boxed and scored against the target's face, the feeds cutting to other
// cameras all over the world, until one of them matches. That one grows to fill the wall and the globe takes over.
// Nothing here is a real camera picture: every scene is painted from a seed.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;

namespace HackerLock
{
    class FeedWall : IDisposable
    {
        const float VW = 320f, VH = 224f;          // every feed is painted on this size and scaled to its tile
        const int BgW = 640, BgH = 448;

        class Tile
        {
            public RectangleF R;
            public uint Seed;
            public string City = "", Cam = "";
            public Bitmap Bg;
            public double CutAt;                    // the next time the feed cuts to another camera
            public double StaticUntil;              // the feed is noise until then
            public bool Hero;                       // the camera the target is seen on
        }

        class Cand { public int Tile; public double T0, T1; public float Score; }

        readonly Look look;
        readonly int Wd, Ht;
        readonly Random rnd = new Random(Guid.NewGuid().GetHashCode());
        readonly List<string> names;
        readonly Tile[] tiles;
        readonly int cols, rows, match;
        readonly RectangleF area, big;
        readonly uint faceSeed, heroSeed;
        readonly string subjectCity, targetName, alias;
        readonly List<Cand> cands = new List<Cand>();
        readonly TextureBrush scan;
        readonly Bitmap scanBmp;
        double nextCand = 1.8;
        double lastT = 0.0;
        public readonly double Total;
        public readonly float SideW;
        // work space for the people in one feed
        readonly float[] fx = new float[16], fd = new float[16], fh = new float[16], fp = new float[16];
        readonly int[] order = new int[16];

        static readonly string[] First = { "MARCUS", "ELENA", "DOMINIC", "SOFIA", "KENJI", "AMARA", "LUCAS", "NADIA", "VIKTOR", "IRENE", "TOMAS", "LEILA", "RAFAEL", "MEI" };
        static readonly string[] Last = { "VARGA", "OKAFOR", "MORENO", "HALLORAN", "TANAKA", "BRANDT", "SOUZA", "KOVAC", "ADEYEMI", "LINDQVIST", "REYES", "ARDEN" };

        public FeedWall(Look look, int w, int h, List<string> cityNames, string subjectCity, double total)
        {
            this.look = look; Wd = w; Ht = h; names = cityNames; this.subjectCity = subjectCity; Total = total;
            faceSeed = (uint)rnd.Next(1, int.MaxValue); heroSeed = (uint)rnd.Next(1, int.MaxValue);
            targetName = First[rnd.Next(First.Length)] + " " + Last[rnd.Next(Last.Length)];
            alias = Last[rnd.Next(Last.Length)].Substring(0, 3) + "-" + rnd.Next(100, 999);
            SideW = Math.Min(560f, Wd * 0.30f);
            float ax = 36f + SideW + 24f, ay = 36f, aw = Wd - ax - 36f, ah = Ht - 72f;
            area = new RectangleF(ax, ay, aw, ah);
            const float gap = 8f;
            cols = Wd >= 1600 ? 4 : 3;
            float tw = (aw - gap * (cols - 1)) / cols, th = tw * VH / VW;
            rows = Math.Max(2, (int)((ah + gap) / (th + gap)));
            tiles = new Tile[cols * rows];
            for (int i = 0; i < tiles.Length; i++)
            {
                Tile t = new Tile();
                t.R = new RectangleF(ax + (i % cols) * (tw + gap), ay + (i / cols) * (th + gap), tw, th);
                tiles[i] = t;
            }
            match = rnd.Next(tiles.Length);
            tiles[match].Hero = true;
            // the biggest picture of the match: as large as fits in the wall, same shape as a feed
            float bw = aw, bh = bw * VH / VW;
            if (bh > ah) { bh = ah; bw = bh * VW / VH; }
            big = new RectangleF(ax + (aw - bw) / 2f, ay + (ah - bh) / 2f, bw, bh);
            for (int i = 0; i < tiles.Length; i++) NewFeed(tiles[i], i * 0.09 + rnd.NextDouble() * 0.15, false);
            scanBmp = new Bitmap(4, 4, PixelFormat.Format32bppArgb);
            for (int y = 0; y < 4; y++)
                for (int x = 0; x < 4; x++) scanBmp.SetPixel(x, y, y == 0 ? Color.FromArgb(64, 0, 0, 0) : Color.FromArgb(0, 0, 0, 0));
            scan = new TextureBrush(scanBmp);
        }

        public void Dispose()
        {
            foreach (Tile t in tiles) if (t.Bg != null) { t.Bg.Dispose(); t.Bg = null; }
            scan.Dispose(); scanBmp.Dispose();
        }

        // ------------------------------------------------------------------ the feeds

        static uint Mix(uint x) { x ^= x >> 16; x *= 0x7feb352dU; x ^= x >> 15; x *= 0x846ca68bU; x ^= x >> 16; return x; }
        static float Rf(uint seed, int k) { return (Mix(seed * 2654435761U + (uint)k * 0x9E3779B9U + 12345U) & 0xFFFFFF) / (float)0x1000000; }
        static Color C(int r, int g, int b) { return Color.FromArgb(r, g, b); }
        static Color C(int a, int r, int g, int b) { return Color.FromArgb(a, r, g, b); }
        static float Smooth(float x) { x = Math.Max(0f, Math.Min(1f, x)); return x * x * (3f - 2f * x); }

        string CityOf(Tile t, bool hero)
        {
            if (hero) return subjectCity;
            return names.Count > 0 ? names[rnd.Next(names.Count)] : "UNKNOWN";
        }

        // a tile cuts to another camera: a burst of noise, then a new picture
        void NewFeed(Tile t, double now, bool hero)
        {
            t.Seed = hero ? heroSeed : (uint)rnd.Next(1, int.MaxValue);
            t.City = CityOf(t, hero);
            t.Cam = rnd.Next(1000000, 99999999).ToString(CultureInfo.InvariantCulture);
            t.StaticUntil = now + 0.25 + rnd.NextDouble() * 0.2;
            t.CutAt = now + 2.4 + rnd.NextDouble() * 3.6;
            if (t.Bg == null) t.Bg = new Bitmap(BgW, BgH, PixelFormat.Format32bppPArgb);
            RenderBg(t.Bg, t.Seed);
        }

        // the part of a picture that does not move: sky, buildings, ground, road
        void RenderBg(Bitmap bmp, uint seed)
        {
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float s = BgW / VW;
                g.ScaleTransform(s, s);
                bool night = Rf(seed, 1) < 0.5f;
                int kind = (int)(Rf(seed, 0) * 4f) % 4;
                float hz = VH * (0.36f + 0.14f * Rf(seed, 2));
                float vx = VW / 2f + (Rf(seed, 3) - 0.5f) * 70f;
                Color skyT = night ? C(8, 12, 30) : C(108, 138, 176), skyB = night ? C(62, 46, 64) : C(198, 210, 218);
                Color ground = night ? C(26, 28, 36) : C(96, 100, 104);
                if (kind == 2)
                {
                    // a corridor: ceiling, walls, floor, a bright door at the end
                    using (SolidBrush b = new SolidBrush(night ? C(14, 16, 22) : C(60, 66, 74))) g.FillRectangle(b, 0, 0, VW, VH);
                    float dw = 22f + Rf(seed, 4) * 14f;
                    PointF[] left = { new PointF(0, 0), new PointF(vx - dw, hz - 24), new PointF(vx - dw, hz + 16), new PointF(0, VH) };
                    PointF[] right = { new PointF(VW, 0), new PointF(vx + dw, hz - 24), new PointF(vx + dw, hz + 16), new PointF(VW, VH) };
                    PointF[] floor = { new PointF(0, VH), new PointF(vx - dw, hz + 16), new PointF(vx + dw, hz + 16), new PointF(VW, VH) };
                    PointF[] ceil = { new PointF(0, 0), new PointF(VW, 0), new PointF(vx + dw, hz - 24), new PointF(vx - dw, hz - 24) };
                    using (SolidBrush b = new SolidBrush(night ? C(32, 36, 46) : C(118, 126, 136))) { g.FillPolygon(b, left); g.FillPolygon(b, right); }
                    using (SolidBrush b = new SolidBrush(night ? C(24, 26, 34) : C(150, 154, 158))) g.FillPolygon(b, floor);
                    using (SolidBrush b = new SolidBrush(night ? C(10, 12, 16) : C(84, 90, 98))) g.FillPolygon(b, ceil);
                    using (SolidBrush b = new SolidBrush(C(night ? 255 : 230, 236, 214, 170))) g.FillRectangle(b, vx - dw + 2, hz - 20, dw * 2 - 4, 34);
                    for (int i = 1; i < 7; i++)
                    {
                        float z = i / 7f, zz = z * z;
                        float lx = vx + (VW / 2f - vx) * zz * 0.0f, ly = hz - 24f * (1f - zz) - 0f;
                        using (SolidBrush b = new SolidBrush(C(210, 255, 244, 214)))
                            g.FillRectangle(b, vx - 14f * (0.15f + zz), (hz - 24f) * (1f - zz), 28f * (0.15f + zz), 1.5f + 3f * zz);
                    }
                }
                else
                {
                    using (LinearGradientBrush lg = new LinearGradientBrush(new RectangleF(0, 0, VW, hz + 1), skyT, skyB, 90f)) g.FillRectangle(lg, 0, 0, VW, hz + 1);
                    // the buildings along the horizon
                    float x = -10f; int bi = 0;
                    while (x < VW)
                    {
                        float bw = 20f + Rf(seed, 100 + bi) * 36f, bh = 16f + Rf(seed, 200 + bi) * hz * 0.85f;
                        int tone = (int)(Rf(seed, 300 + bi) * 22f);
                        Color bc = night ? C(16 + tone, 18 + tone, 28 + tone) : C(120 + tone, 126 + tone, 134 + tone);
                        using (SolidBrush b = new SolidBrush(bc)) g.FillRectangle(b, x, hz - bh, bw, bh);
                        if (night)
                            for (float wy = hz - bh + 4; wy < hz - 4; wy += 8f)
                                for (float wx = x + 3; wx < x + bw - 4; wx += 7f)
                                    if (Rf(seed, (int)(wx * 31f + wy * 7f)) < 0.28f)
                                        using (SolidBrush wb = new SolidBrush(C(255, 214, 130))) g.FillRectangle(wb, wx, wy, 3f, 4f);
                        x += bw + Rf(seed, 400 + bi) * 5f; bi++;
                    }
                    using (LinearGradientBrush lg = new LinearGradientBrush(new RectangleF(0, hz, VW, VH - hz + 1), night ? C(34, 36, 46) : C(120, 124, 128), ground, 90f)) g.FillRectangle(lg, 0, hz, VW, VH - hz + 1);
                    if (kind == 0 || kind == 3)
                    {
                        float half = kind == 3 ? 150f : 118f;
                        PointF[] road = { new PointF(vx - 3, hz), new PointF(vx + 3, hz), new PointF(VW / 2f + half, VH), new PointF(VW / 2f - half, VH) };
                        if (kind == 0)
                        {
                            PointF[] wl = { new PointF(0, hz), new PointF(vx - 3, hz), new PointF(VW / 2f - half, VH), new PointF(0, VH) };
                            PointF[] wr = { new PointF(VW, hz), new PointF(vx + 3, hz), new PointF(VW / 2f + half, VH), new PointF(VW, VH) };
                            using (SolidBrush b = new SolidBrush(night ? C(50, 52, 60) : C(150, 152, 150))) { g.FillPolygon(b, wl); g.FillPolygon(b, wr); }
                        }
                        using (SolidBrush b = new SolidBrush(night ? C(28, 30, 38) : C(70, 72, 78))) g.FillPolygon(b, road);
                        if (kind == 3)
                            using (Pen rail = new Pen(night ? C(70, 74, 84) : C(170, 172, 174), 1.4f))
                            {
                                g.DrawLine(rail, vx - 3, hz, VW / 2f - half - 6f, VH); g.DrawLine(rail, vx + 3, hz, VW / 2f + half + 6f, VH);
                            }
                    }
                    else
                    {
                        // a square: paving in perspective
                        using (Pen p = new Pen(night ? C(40, 42, 52) : C(112, 116, 120), 1f))
                        {
                            for (int i = 1; i < 12; i++) { float y = hz + (VH - hz) * (float)Math.Pow(i / 12f, 1.8); g.DrawLine(p, 0, y, VW, y); }
                            for (int i = -8; i <= 8; i++) g.DrawLine(p, vx + i * 3f, hz, VW / 2f + i * 46f, VH);
                        }
                    }
                    // street lamps
                    for (int i = 0; i < 4; i++)
                    {
                        float z = 0.2f + 0.2f * i + Rf(seed, 500 + i) * 0.05f;
                        float lx = (i % 2 == 0 ? vx - 110f * z - 20f : vx + 110f * z + 20f), ly = hz + (VH - hz) * z * z;
                        float lh = 10f + 70f * z;
                        using (Pen p = new Pen(night ? C(60, 62, 70) : C(86, 88, 92), 1f + z * 1.5f)) g.DrawLine(p, lx, ly, lx, ly - lh);
                        if (night)
                            using (GraphicsPath gp = new GraphicsPath())
                            {
                                gp.AddEllipse(lx - 10f - 20f * z, ly - lh - 10f - 20f * z, 20f + 40f * z, 20f + 40f * z);
                                using (PathGradientBrush pg = new PathGradientBrush(gp)) { pg.CenterColor = C(150, 255, 220, 150); pg.SurroundColors = new Color[] { C(0, 255, 220, 150) }; g.FillPath(pg, gp); }
                            }
                    }
                }
                // everything a little cold and soft, like a camera
                using (SolidBrush tint = new SolidBrush(C(night ? 38 : 22, 10, 40, 60))) g.FillRectangle(tint, 0, 0, VW, VH);
            }
        }

        // ------------------------------------------------------------------ the timeline

        // the candidates that flash up as possible matches, and the match itself
        public void Update(double t)
        {
            lastT = t;
            double heroAt = Total - 9.5;
            for (int i = 0; i < tiles.Length; i++)
            {
                Tile tl = tiles[i];
                if (i == match)
                {
                    // the camera the target is on: it cuts like the others until the search finds it
                    if (t >= heroAt) { if (tl.Seed != heroSeed) { NewFeed(tl, t, true); tl.CutAt = 1e9; } }
                    else if (t >= tl.CutAt && t < heroAt - 1.0) NewFeed(tl, t, false);
                }
                else if (t >= tl.CutAt && t < Total - 3.0) NewFeed(tl, t, false);
            }
            while (t >= nextCand && t < Total - 8.0)
            {
                Cand c = new Cand();
                c.Tile = rnd.Next(tiles.Length);
                if (c.Tile == match) c.Tile = (c.Tile + 1) % tiles.Length;
                c.T0 = nextCand; c.T1 = nextCand + 1.1 + rnd.NextDouble() * 0.5; c.Score = 0.52f + (float)rnd.NextDouble() * 0.38f;
                cands.Add(c);
                if (cands.Count > 24) cands.RemoveAt(0);
                nextCand += 0.35 + rnd.NextDouble() * 0.6;
            }
        }

        // ------------------------------------------------------------------ drawing

        public void Draw(Graphics g, double t)
        {
            g.Clear(Color.Black);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            double expandT = Total - 3.0;
            float ex = Smooth((float)((t - expandT) / 2.3));
            for (int i = 0; i < tiles.Length; i++)
            {
                if (i == match && ex > 0f) continue;
                DrawTile(g, i, tiles[i].R, t, 1f);
                if (ex > 0f)
                    using (SolidBrush dim = new SolidBrush(C((int)(200 * ex), 0, 0, 0))) g.FillRectangle(dim, tiles[i].R);
            }
            if (ex > 0f)
            {
                RectangleF a = tiles[match].R;
                RectangleF r = new RectangleF(a.X + (big.X - a.X) * ex, a.Y + (big.Y - a.Y) * ex, a.Width + (big.Width - a.Width) * ex, a.Height + (big.Height - a.Height) * ex);
                DrawTile(g, match, r, t, ex);
            }
            DrawSide(g, t);
            // the end: down to black before the globe comes back
            float fade = Smooth((float)((t - (Total - 0.7)) / 0.7));
            if (fade > 0f) using (SolidBrush b = new SolidBrush(C((int)(255 * fade), 0, 0, 0))) g.FillRectangle(b, 0, 0, Wd, Ht);
        }

        void DrawTile(Graphics g, int index, RectangleF r, double t, float expand)
        {
            Tile tl = tiles[index];
            float sx = r.Width / VW;
            if (t < index * 0.09)
            {
                using (SolidBrush b = new SolidBrush(C(10, 14, 18))) g.FillRectangle(b, r);
                return;
            }
            if (t < tl.StaticUntil || tl.Bg == null)
            {
                Noise(g, r, t);
            }
            else
            {
                g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                g.DrawImage(tl.Bg, r, new RectangleF(0, 0, BgW, BgH), GraphicsUnit.Pixel);
                bool isHero = tl.Hero && tl.Seed == heroSeed;
                float lockAmt = isHero ? Smooth((float)((t - (Total - 9.0)) / 5.5)) : 0f;
                Cand cand = null;
                if (!isHero) foreach (Cand c in cands) if (c.Tile == index && t >= c.T0 && t <= c.T1 + 0.5) cand = c;
                DrawPeople(g, r, tl.Seed, t - tl.StaticUntil, isHero, lockAmt, cand, t, expand);
                // the sweep
                float sw = (float)((t * 0.5 + Rf(tl.Seed, 9)) % 1.0);
                using (SolidBrush b = new SolidBrush(C(38, 120, 255, 230))) g.FillRectangle(b, r.X + sw * r.Width, r.Y, 2f, r.Height);
                g.FillRectangle(scan, r);
            }
            // the label of the camera
            float lh = 16f;
            string head = "CAM " + tl.Cam + "  " + tl.City;
            using (SolidBrush plate = new SolidBrush(C(150, 0, 0, 0)))
            {
                SizeF sz = g.MeasureString(head, look.Tiny);
                g.FillRectangle(plate, r.X + 3, r.Y + 3, Math.Min(r.Width - 6, sz.Width + 8), lh);
            }
            using (SolidBrush b = new SolidBrush(C(200, 255, 230))) g.DrawString(head, look.Tiny, b, r.X + 6, r.Y + 4);
            string tc = DateTime.UtcNow.AddSeconds(index * 7).ToString("HH:mm:ss", CultureInfo.InvariantCulture);
            SizeF ts = g.MeasureString(tc, look.Tiny);
            using (SolidBrush b = new SolidBrush(C(200, 255, 230))) g.DrawString(tc, look.Tiny, b, r.Right - ts.Width - 18, r.Y + 4);
            if (((int)(t * 1.6)) % 2 == 0) using (SolidBrush b = new SolidBrush(C(235, 58, 58))) g.FillEllipse(b, r.Right - 14, r.Y + 7, 8, 8);
            Color edge = tl.Hero && tl.Seed == heroSeed && t > Total - 9.0 ? C(235, 58, 58) : C(40, 150, 140);
            using (Pen p = new Pen(edge, tl.Hero && tl.Seed == heroSeed && t > Total - 9.0 ? 2f : 1f)) g.DrawRectangle(p, r.X, r.Y, r.Width, r.Height);
        }

        void Noise(Graphics g, RectangleF r, double t)
        {
            using (SolidBrush b = new SolidBrush(C(16, 22, 24))) g.FillRectangle(b, r);
            GraphicsState st = g.Save();
            g.SetClip(r);
            using (SolidBrush w = new SolidBrush(C(120, 190, 220, 215)))
                for (int i = 0; i < 70; i++) g.FillRectangle(w, r.X + (float)rnd.NextDouble() * r.Width, r.Y + (float)rnd.NextDouble() * r.Height, 2f + (float)rnd.NextDouble() * 18f, 1f);
            g.Restore(st);
        }

        // the people and cars of one feed, each face boxed and scored
        void DrawPeople(Graphics g, RectangleF r, uint seed, double t, bool hero, float lockAmt, Cand cand, double wallT, float expand)
        {
            GraphicsState gs = g.Save();
            g.SetClip(r);
            g.TranslateTransform(r.X, r.Y);
            float sc = r.Width / VW;
            g.ScaleTransform(sc, sc);
            bool night = Rf(seed, 1) < 0.5f;
            int kind = (int)(Rf(seed, 0) * 4f) % 4;
            float hz = VH * (0.36f + 0.14f * Rf(seed, 2));
            float vx = VW / 2f + (Rf(seed, 3) - 0.5f) * 70f;
            float t0 = (float)t;

            // lane marks sliding towards the camera
            if (kind == 0 || kind == 3)
                for (int k = 0; k < 8; k++)
                {
                    float z = ((k + t0 * 0.7f) % 8f) / 8f;
                    float zz = z * z;
                    float y = hz + (VH - hz) * zz, lw = 0.5f + 4f * zz, ll = 2f + 20f * zz;
                    using (SolidBrush b = new SolidBrush(C(190, 230, 230, 215))) g.FillRectangle(b, vx + (VW / 2f - vx) * zz - lw / 2f, y, lw, ll);
                }
            // cars
            int ncars = kind == 3 ? 4 : kind == 0 ? 2 : 0;
            for (int i = 0; i < ncars; i++)
            {
                float dir = Rf(seed, 600 + i) < 0.5f ? 1f : -1f;
                float z = ((Rf(seed, 610 + i) + dir * t0 * (0.05f + 0.06f * Rf(seed, 620 + i))) % 1f + 1f) % 1f;
                float zz = z * z;
                float lane = (dir > 0 ? 0.28f : -0.28f) * (kind == 3 ? 1.1f : 0.9f);
                float cx = vx + (VW / 2f + lane * 220f - vx) * zz, cy = hz + (VH - hz) * zz;
                float cw = 4f + 56f * zz, ch = 3f + 26f * zz;
                Color body = C(40 + (int)(Rf(seed, 630 + i) * 160f), 40 + (int)(Rf(seed, 640 + i) * 120f), 50 + (int)(Rf(seed, 650 + i) * 120f));
                using (SolidBrush b = new SolidBrush(body)) g.FillRectangle(b, cx - cw / 2f, cy - ch, cw, ch);
                using (SolidBrush b = new SolidBrush(C(30, 40, 50))) g.FillRectangle(b, cx - cw * 0.38f, cy - ch * 0.95f, cw * 0.76f, ch * 0.4f);
                Color lamp = dir > 0 ? C(255, 255, 220) : C(255, 50, 40);
                using (SolidBrush b = new SolidBrush(lamp)) { g.FillRectangle(b, cx - cw * 0.46f, cy - ch * 0.35f, cw * 0.18f, ch * 0.18f); g.FillRectangle(b, cx + cw * 0.28f, cy - ch * 0.35f, cw * 0.18f, ch * 0.18f); }
                if (zz > 0.04f)
                    using (Pen p = new Pen(C(150, 120, 255, 230), 1f)) g.DrawRectangle(p, cx - cw / 2f - 1.5f, cy - ch - 1.5f, cw + 3f, ch + 3f);
            }
            // people, far ones first
            int n = 5 + (int)(Rf(seed, 700) * 9f);
            for (int i = 0; i < n; i++)
            {
                float d = 0.05f + 0.9f * Rf(seed, 710 + i) * Rf(seed, 720 + i);
                float dir = Rf(seed, 730 + i) < 0.5f ? 1f : -1f;
                float speed = (6f + 30f * d) * (0.6f + Rf(seed, 740 + i) * 0.8f);
                float x = ((Rf(seed, 750 + i) * (VW + 60f) + dir * speed * t0) % (VW + 60f) + (VW + 60f)) % (VW + 60f) - 30f;
                fx[i] = x; fd[i] = d; fh[i] = 8f + 56f * d; fp[i] = Rf(seed, 760 + i) * 6.28f; order[i] = i;
            }
            for (int a = 1; a < n; a++) { int v = order[a], b2 = a - 1; while (b2 >= 0 && fd[order[b2]] > fd[v]) { order[b2 + 1] = order[b2]; b2--; } order[b2 + 1] = v; }
            int biggest = order[n - 1];
            for (int oi = 0; oi < n; oi++)
            {
                int i = order[oi];
                bool isCand = cand != null && i == biggest;
                FigureAt(g, fx[i], hz + (VH - hz) * (0.14f + 0.84f * fd[i]), fh[i], fp[i] + t0 * 5f * (0.4f + fd[i]), seed, i, false);
                float headD = fh[i] * 0.15f, hxc = fx[i], hyc = hz + (VH - hz) * (0.14f + 0.84f * fd[i]) - fh[i] * 0.9f;
                float side = headD * 1.9f;
                float px = side * sc;
                if (px < 4f) continue;
                Color col = C(150, 120, 255, 230);
                string label = null;
                if (isCand)
                {
                    bool over = wallT > cand.T1;
                    col = over ? C(200, 150, 150, 150) : C(255, 255, 200, 60);
                    label = over ? "NO MATCH" : "POSSIBLE " + (int)(cand.Score * 100f * Smooth((float)((wallT - cand.T0) / 0.5))) + "%";
                }
                using (Pen p = new Pen(col, Math.Max(0.6f, 1.2f / Math.Max(0.6f, sc * 0.8f))))
                    Brackets(g, p, hxc, hyc, side / 2f);
                if (px >= 12f && (i == biggest || expand > 0.5f && fd[i] > 0.35f) || label != null)
                {
                    float score = 0.05f + 0.45f * Rf(seed * 31U + (uint)i, (int)(wallT * 7.0));
                    if (label == null) label = "F" + (Mix(seed + (uint)i) % 100000).ToString("00000", CultureInfo.InvariantCulture) + " " + score.ToString("0.00", CultureInfo.InvariantCulture);
                    PendingLabels.Add(new PointF(r.X + hxc * sc + side * sc / 2f + 3f, r.Y + hyc * sc - side * sc / 2f));
                    PendingTexts.Add(label); PendingCols.Add(col);
                }
            }
            if (hero)
            {
                float hh = 62f, hyF = hz + (VH - hz) * 0.9f, hx = VW / 2f + 26f * (float)Math.Sin(t0 * 0.35f) + (1f - lockAmt) * 30f * (float)Math.Cos(t0 * 0.5f);
                FigureAt(g, hx, hyF, hh, t0 * 4.2f, heroSeed, 99, true);
                float headD = hh * 0.15f, hyc = hyF - hh * 0.9f;
                float side = headD * 1.9f * (1f + (1f - lockAmt) * 2.2f);
                Color col = lockAmt < 0.5f ? C(255, 255, 200, 60) : C(235, 58, 58);
                using (Pen p = new Pen(col, Math.Max(0.8f, 1.8f / Math.Max(0.6f, sc * 0.6f)))) Brackets(g, p, hx, hyc, side / 2f);
                if (lockAmt > 0.45f)
                {
                    // the face is measured: a mesh of points over the head
                    using (Pen p = new Pen(C(200, 255, 80, 80), 0.5f))
                    using (SolidBrush b = new SolidBrush(C(255, 255, 120, 120)))
                        for (int k = 0; k < 12; k++)
                        {
                            float a = k * 0.5236f, rr = headD * (0.35f + 0.25f * (k % 2));
                            float lx = hx + (float)Math.Cos(a) * rr, ly = hyc + (float)Math.Sin(a) * rr * 1.2f;
                            g.FillEllipse(b, lx - 0.5f, ly - 0.5f, 1f, 1f);
                            g.DrawLine(p, hx, hyc, lx, ly);
                        }
                }
                float pc = 0.31f + 0.689f * lockAmt;
                PendingLabels.Add(new PointF(r.X + hx * sc + side * sc / 2f + 4f, r.Y + hyc * sc - side * sc / 2f));
                PendingTexts.Add((lockAmt < 0.5f ? "ANALYSING " : "MATCH ") + (int)(pc * 100f) + "." + ((int)(pc * 1000f) % 10) + "%");
                PendingCols.Add(col);
                if (lockAmt > 0.8f)
                {
                    PendingLabels.Add(new PointF(r.X + hx * sc + side * sc / 2f + 4f, r.Y + hyc * sc - side * sc / 2f + 16f));
                    PendingTexts.Add(targetName); PendingCols.Add(C(255, 255, 255));
                }
            }
            g.Restore(gs);
            for (int i = 0; i < PendingTexts.Count; i++)
            {
                PointF p = PendingLabels[i];
                SizeF sz = g.MeasureString(PendingTexts[i], look.Tiny);
                float lx = Math.Min(p.X, r.Right - sz.Width - 4f), ly = Math.Max(r.Y + 20f, Math.Min(p.Y, r.Bottom - 16f));
                using (SolidBrush bg = new SolidBrush(C(150, 0, 0, 0))) g.FillRectangle(bg, lx - 1, ly, sz.Width, 14f);
                using (SolidBrush b = new SolidBrush(PendingCols[i])) g.DrawString(PendingTexts[i], look.Tiny, b, lx, ly - 1f);
            }
            PendingLabels.Clear(); PendingTexts.Clear(); PendingCols.Clear();
        }

        readonly List<PointF> PendingLabels = new List<PointF>();
        readonly List<string> PendingTexts = new List<string>();
        readonly List<Color> PendingCols = new List<Color>();

        static void Brackets(Graphics g, Pen p, float cx, float cy, float h)
        {
            float k = h * 0.55f;
            g.DrawLines(p, new PointF[] { new PointF(cx - h, cy - h + k), new PointF(cx - h, cy - h), new PointF(cx - h + k, cy - h) });
            g.DrawLines(p, new PointF[] { new PointF(cx + h - k, cy - h), new PointF(cx + h, cy - h), new PointF(cx + h, cy - h + k) });
            g.DrawLines(p, new PointF[] { new PointF(cx - h, cy + h - k), new PointF(cx - h, cy + h), new PointF(cx - h + k, cy + h) });
            g.DrawLines(p, new PointF[] { new PointF(cx + h - k, cy + h), new PointF(cx + h, cy + h), new PointF(cx + h, cy + h - k) });
        }

        // one walking person: legs, a coat, a head
        static void FigureAt(Graphics g, float x, float footY, float h, float phase, uint seed, int i, bool hero)
        {
            float sw = (float)Math.Sin(phase) * h * 0.12f;
            Color coat = hero ? C(150, 30, 34) : C(30 + (int)(Rf(seed, 800 + i) * 150f), 30 + (int)(Rf(seed, 810 + i) * 120f), 40 + (int)(Rf(seed, 820 + i) * 140f));
            Color legs = C(24, 26, 34);
            Color skin = C(150 + (int)(Rf(seed, 830 + i) * 80f), 110 + (int)(Rf(seed, 830 + i) * 70f), 90 + (int)(Rf(seed, 830 + i) * 60f));
            float lw = Math.Max(0.8f, h * 0.07f);
            using (Pen p = new Pen(legs, lw)) { g.DrawLine(p, x - h * 0.04f, footY - h * 0.45f, x - h * 0.04f + sw, footY); g.DrawLine(p, x + h * 0.04f, footY - h * 0.45f, x + h * 0.04f - sw, footY); }
            using (SolidBrush b = new SolidBrush(coat)) g.FillRectangle(b, x - h * 0.12f, footY - h * 0.82f, h * 0.24f, h * 0.4f);
            using (Pen p = new Pen(coat, lw * 0.8f)) { g.DrawLine(p, x - h * 0.12f, footY - h * 0.78f, x - h * 0.15f - sw * 0.5f, footY - h * 0.5f); g.DrawLine(p, x + h * 0.12f, footY - h * 0.78f, x + h * 0.15f + sw * 0.5f, footY - h * 0.5f); }
            using (SolidBrush b = new SolidBrush(skin)) g.FillEllipse(b, x - h * 0.075f, footY - h * 0.98f, h * 0.15f, h * 0.17f);
        }

        // ------------------------------------------------------------------ the side: the target

        void DrawSide(Graphics g, double t)
        {
            float x = 36f, w = SideW;
            float y = 36f + 232f;
            // the title
            using (SolidBrush b = new SolidBrush(Pal.Pale)) g.DrawString("GOD'S EYE", look.Big, b, x - 2f, y);
            float y2 = y + 66f;
            using (SolidBrush b = new SolidBrush(Pal.Green)) g.DrawString("EVERY CAMERA  //  EVERY PHONE  //  EVERY SATELLITE", look.Tiny, b, x, y2);
            // the face
            float fy = y2 + 26f, fh = Ht - fy - 330f;
            fh = Math.Max(220f, Math.Min(fh, 380f));
            RectangleF fr = new RectangleF(x, fy, w, fh);
            using (SolidBrush bg = new SolidBrush(C(150, 0, 14, 20))) g.FillRectangle(bg, fr);
            using (Pen p = new Pen(C(150, 90, 230, 255), 1f)) g.DrawRectangle(p, fr.X, fr.Y, fr.Width, fr.Height);
            using (SolidBrush b = new SolidBrush(C(90, 230, 255))) g.DrawString("TARGET  //  " + (t > Total - 5.0 ? "LOCATED" : "SEARCHING"), look.Tiny, b, fr.X + 10, fr.Y + 8);
            DrawFace(g, new RectangleF(fr.X + w * 0.5f - fh * 0.27f, fr.Y + 28f, fh * 0.54f, fh - 40f), t);
            float ty = fr.Bottom + 12f;
            string[] rows = {
                "NAME       " + targetName,
                "ALIAS      " + alias,
                "LAST SEEN  " + (t > Total - 5.0 ? subjectCity : "UNKNOWN"),
                "METHOD     FACE  GAIT  VOICE  PHONE",
            };
            for (int i = 0; i < rows.Length; i++) using (SolidBrush b = new SolidBrush(i == 2 && t > Total - 5.0 ? Pal.Red : Pal.Pale)) g.DrawString(rows[i], look.Term, b, x, ty + i * 22f);
            ty += rows.Length * 22f + 10f;
            long compared = (long)(4800000000L + t * 36500000.0);
            using (SolidBrush b = new SolidBrush(Pal.Green)) g.DrawString("FACES COMPARED", look.Tiny, b, x, ty);
            using (SolidBrush b = new SolidBrush(Pal.Pale)) g.DrawString(compared.ToString("N0", CultureInfo.InvariantCulture), look.Mid, b, x, ty + 14f);
            using (SolidBrush b = new SolidBrush(Pal.Green)) g.DrawString("CAMERAS ONLINE", look.Tiny, b, x, ty + 46f);
            using (SolidBrush b = new SolidBrush(Pal.Pale)) g.DrawString((4731206115L + (long)(t * 913.0)).ToString("N0", CultureInfo.InvariantCulture), look.Mid, b, x, ty + 60f);
            // the search bar
            float prog = (float)Math.Min(1.0, t / (Total - 3.0));
            float by = Ht - 36f - 12f;
            using (SolidBrush b = new SolidBrush(C(70, 255, 255, 255))) g.FillRectangle(b, x, by, w, 5f);
            using (SolidBrush b = new SolidBrush(t > Total - 5.0 ? Pal.Red : Pal.Green)) g.FillRectangle(b, x, by, w * prog, 5f);
        }

        // the target's face as a measured mesh
        void DrawFace(Graphics g, RectangleF r, double t)
        {
            float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f;
            float a = r.Width * (0.40f + 0.06f * Rf(faceSeed, 1)), bb = r.Height * (0.44f + 0.03f * Rf(faceSeed, 2));
            float eyeW = a * (0.34f + 0.08f * Rf(faceSeed, 3)), eyeY = cy - bb * 0.12f, eyeX = a * (0.42f + 0.1f * Rf(faceSeed, 4));
            float noseL = bb * (0.28f + 0.1f * Rf(faceSeed, 5)), mouthY = cy + bb * (0.46f + 0.08f * Rf(faceSeed, 6)), mouthW = a * (0.46f + 0.1f * Rf(faceSeed, 7));
            Color mesh = C(150, 90, 230, 255), dot = C(255, 150, 255, 235);
            List<PointF> pts = new List<PointF>();
            // the jaw and the brow line
            for (int i = 0; i <= 16; i++)
            {
                double th = Math.PI * (i / 16.0);
                float jx = cx + (float)Math.Cos(th) * a, jy = cy + (float)Math.Sin(th) * bb * (th > 0.2 && th < 2.94 ? 1f : 0.9f) - bb * 0.02f;
                pts.Add(new PointF(jx, jy));
            }
            for (int i = 1; i < 16; i++) pts.Add(new PointF(cx + (float)Math.Cos(Math.PI + Math.PI * i / 16.0) * a * 0.96f, cy - (float)Math.Sin(Math.PI * i / 16.0) * bb * 0.98f));
            PointF le = new PointF(cx - eyeX, eyeY), re = new PointF(cx + eyeX, eyeY), nt = new PointF(cx, eyeY + noseL), ml = new PointF(cx - mouthW / 2f, mouthY), mr = new PointF(cx + mouthW / 2f, mouthY);
            PointF nl = new PointF(cx - a * 0.2f, eyeY + noseL + bb * 0.04f), nr = new PointF(cx + a * 0.2f, eyeY + noseL + bb * 0.04f), mu = new PointF(cx, mouthY - bb * 0.05f), md = new PointF(cx, mouthY + bb * 0.08f);
            PointF bl = new PointF(cx - eyeX, eyeY - bb * 0.18f), br = new PointF(cx + eyeX, eyeY - bb * 0.18f), ch = new PointF(cx, cy + bb * 0.98f), nb = new PointF(cx, eyeY);
            PointF[] key = { le, re, nt, ml, mr, nl, nr, mu, md, bl, br, ch, nb, new PointF(le.X - eyeW / 2f, le.Y), new PointF(le.X + eyeW / 2f, le.Y), new PointF(re.X - eyeW / 2f, re.Y), new PointF(re.X + eyeW / 2f, re.Y) };
            foreach (PointF k in key) pts.Add(k);
            using (Pen p = new Pen(mesh, 1f))
            {
                // the mesh: every key point to its neighbours
                for (int i = 0; i < pts.Count; i++)
                    for (int j = i + 1; j < pts.Count; j++)
                    {
                        float dx = pts[i].X - pts[j].X, dy = pts[i].Y - pts[j].Y;
                        if (dx * dx + dy * dy < a * a * 0.17f && ((i + j) % 3 != 0)) g.DrawLine(p, pts[i], pts[j]);
                    }
                g.DrawEllipse(p, cx - a, cy - bb, a * 2f, bb * 2f);
                g.DrawEllipse(p, le.X - eyeW / 2f, le.Y - eyeW * 0.2f, eyeW, eyeW * 0.4f);
                g.DrawEllipse(p, re.X - eyeW / 2f, re.Y - eyeW * 0.2f, eyeW, eyeW * 0.4f);
            }
            using (SolidBrush b = new SolidBrush(dot)) foreach (PointF k in pts) g.FillEllipse(b, k.X - 1.8f, k.Y - 1.8f, 3.6f, 3.6f);
            // the scan across the face
            float sy = r.Y + (float)((t * 0.7) % 1.0) * r.Height;
            using (Pen p = new Pen(C(200, 255, 255, 255), 1.4f)) g.DrawLine(p, r.X - 10, sy, r.Right + 10, sy);
            using (SolidBrush b = new SolidBrush(C(120, 90, 230, 255)))
            {
                g.DrawString("IPD " + (58f + 8f * Rf(faceSeed, 3)).ToString("0.0", CultureInfo.InvariantCulture) + " MM", look.Tiny, b, r.Right - 6f, eyeY - 6f);
                g.DrawString("JAW " + (0.7f + 0.2f * Rf(faceSeed, 1)).ToString("0.00", CultureInfo.InvariantCulture), look.Tiny, b, r.Right - 6f, cy + bb * 0.7f);
                g.DrawString("NOSE " + (noseL / bb).ToString("0.00", CultureInfo.InvariantCulture), look.Tiny, b, r.X - 78f, eyeY + noseL * 0.6f);
            }
        }
    }
}
