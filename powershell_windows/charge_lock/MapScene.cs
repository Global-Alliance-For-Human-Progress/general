// Display 1: the energy map. A director changes the view every 20 to 40 seconds, so the same city is never
// shown the same way for long: the power flowing along the lines, the charging network with every charge point
// and the cars heading for them, a close-up of one charging hub where cars queue, plug in and charge along their
// curve while the site shares out what its transformer can give, an evening peak that pushes a substation to
// its limit, a plant or a feeder that trips, and the rail traction power. The camera glides between them
// like a satellite. The map is painted into pictures (once for the overview, once at each closer scale when
// the camera is going to dive in) and copied to the screen, because drawing all those buildings and streets
// on every frame would be far too slow; only the moving things are drawn per frame.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;

namespace ChargeLock
{
    // One picture of the map at one scale.
    class Level
    {
        public Bitmap Bmp;
        public float Fx, Fy, Z, Ax, Ay;   // the map point it is centred on, its zoom and where on the screen that point sits
        public int PadX, PadY;            // the margin round the screen
    }

    // What the camera is looking at for a while.
    class View
    {
        public int Kind;                  // see MapScene.VGrid and friends
        public float Fx, Fy, Zoom = 1f;
        public double Dur;
        public int Site = -1, Sub = -1;
        public Evt Ev;
        public string Name = "";
    }

    partial class MapScene : Scene
    {
        public const int VGrid = 0, VNet = 1, VHub = 2, VPeak = 3, VTrip = 4, VRail = 5;
        static readonly string[] ViewName = { "POWER FLOW", "CHARGING NETWORK", "CHARGING HUB", "PEAK LOAD", "GRID DISTURBANCE", "RAIL TRACTION" };

        // how visible each layer is in each view:   feeders, substations, generation, sites, cars, heat, rail, solar
        const int LFeed = 0, LSub = 1, LGen = 2, LSite = 3, LCar = 4, LHeat = 5, LRail = 6, LSolar = 7, LCount = 8;
        static readonly float[][] LayerSets = {
            new float[] { 1.0f, 1.0f, 1.0f, 0.40f, 0.30f, 0.0f, 0.0f, 1.0f },
            new float[] { 0.22f, 0.30f, 0.0f, 1.0f, 1.0f, 1.0f, 0.0f, 0.0f },
            new float[] { 0.25f, 0.40f, 0.0f, 1.0f, 1.0f, 0.0f, 0.0f, 0.0f },
            new float[] { 1.0f, 1.0f, 0.30f, 1.0f, 0.60f, 0.15f, 0.0f, 0.0f },
            new float[] { 1.0f, 1.0f, 1.0f, 0.35f, 0.20f, 0.0f, 0.0f, 0.0f },
            new float[] { 0.25f, 0.25f, 0.0f, 0.0f, 0.15f, 0.0f, 1.0f, 0.0f }
        };

        readonly SaverForm f;
        readonly Sim s;
        readonly City c;
        readonly Look look;
        readonly int W, H;
        readonly float k0;                // pixels per metre on the overview
        static readonly Color Bg = Color.FromArgb(3, 7, 12);

        // the camera
        float camLogZ, camVz, camFx, camFy, camVx, camVy, camAx, camAy, camZ = 1f, camTz = 1f, camTx, camTy, camFocusAmt, focusWant;
        DateTime camLast;
        bool camReady;
        Level baseLevel, curLevel;
        readonly List<Level> tiles = new List<Level>();
        readonly List<float> bakeQueue = new List<float>();
        float tilesFx, tilesFy;
        bool haveTiles;
        static readonly float[] Ladder = { 2.5f, 6.25f, 15.6f, 39f, 97f };   // the zooms the pictures round a place are painted at

        // the director
        View cur, next;
        int phase;                        // 0 holding the view, 1 pulling out, 2 diving into the next one
        double holdT0, viewT0;
        int lastEvSeen, forcedIdx;
        readonly List<int> recentKinds = new List<int>(), recentHubs = new List<int>();
        readonly Random rnd = new Random(Guid.NewGuid().GetHashCode());
        readonly float[] lay = new float[LCount], layT = new float[LCount];

        // per frame
        readonly List<RectangleF> taken = new List<RectangleF>();
        float vx0, vx1, vy0, vy1;         // the part of the map on the screen, in metres
        List<int> topSubs = new List<int>(), topTrains = new List<int>();
        DateTime nextTop = DateTime.MinValue;

        public MapScene(SaverForm form)
        {
            f = form; s = form.Sim; c = s.City; look = form.Look; W = form.W; H = form.H;
            k0 = Math.Max(W / (2f * c.HalfW), H / (2f * c.HalfH));
            baseLevel = Bake(0f, 0f, 1f, W / 2f, H / 2f, 0.2f);
            camAx = W / 2f; camAy = H / 2f;
        }

        double Secs() { return (DateTime.UtcNow - f.Started).TotalSeconds; }

        // ------------------------------------------------------------------ painting the map into a picture

        Level Bake(float fx, float fy, float z, float ax, float ay, float padFrac)
        {
            int padX = (int)(W * padFrac), padY = (int)(H * padFrac);
            Bitmap bmp = new Bitmap(W + 2 * padX, H + 2 * padY, PixelFormat.Format32bppPArgb);
            float kk = z * k0;
            // the part of the city that is in the picture, in metres
            float x0 = fx + (-padX - ax) / kk, x1 = fx + (W + padX - ax) / kk;
            float y1 = fy + (ay + padY) / kk, y0 = fy - (H + padY - ay) / kk;
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                g.Clear(Bg);
                g.TranslateTransform(padX, padY);
                Paint(g, fx, fy, ax, ay, kk, x0, y0, x1, y1);
                // a little darker, so what is drawn on top stands out (painted in once, not on every frame)
                g.SmoothingMode = SmoothingMode.None;
                g.FillRectangle(Ink.B(Color.FromArgb(70, 0, 0, 0)), -padX, -padY, W + 2 * padX, H + 2 * padY);
                if (z > 1.3f) Vignette(g, padX, padY);
            }
            Level l = new Level();
            l.Bmp = bmp; l.Fx = fx; l.Fy = fy; l.Z = z; l.Ax = ax; l.Ay = ay; l.PadX = padX; l.PadY = padY;
            return l;
        }

        static bool Hit(Poly p, float x0, float y0, float x1, float y1) { return p.MaxX >= x0 && p.MinX <= x1 && p.MaxY >= y0 && p.MinY <= y1; }

        PointF[] Pts(Poly p, float fx, float fy, float ax, float ay, float kk)
        {
            PointF[] r = new PointF[p.X.Length];
            for (int i = 0; i < r.Length; i++) r[i] = new PointF(ax + kk * (p.X[i] - fx), ay - kk * (p.Y[i] - fy));
            return r;
        }

        void Paint(Graphics g, float fx, float fy, float ax, float ay, float kk, float x0, float y0, float x1, float y1)
        {
            // a grid, every so many metres
            float[] steps = { 100f, 250f, 500f, 1000f, 2000f, 5000f };
            float gs = steps[steps.Length - 1];
            foreach (float st in steps) if (st * kk >= 130f) { gs = st; break; }
            g.SmoothingMode = SmoothingMode.HighSpeed;
            Pen grid = new Pen(Color.FromArgb(18, 150, 190, 230), 1f);
            SolidBrush lab = new SolidBrush(Color.FromArgb(90, 150, 190, 230));
            for (float gx = (float)Math.Ceiling(x0 / gs) * gs; gx < x1; gx += gs)
            {
                float sx = ax + kk * (gx - fx);
                g.DrawLine(grid, sx, ay - kk * (y1 - fy), sx, ay - kk * (y0 - fy));
                g.DrawString(Math.Abs(c.Lon(gx)).ToString("0.000", CultureInfo.InvariantCulture) + "E", look.Tiny, lab, sx + 3f, ay - kk * (y1 - fy) + 3f);
            }
            for (float gy = (float)Math.Ceiling(y0 / gs) * gs; gy < y1; gy += gs)
            {
                float sy = ay - kk * (gy - fy);
                g.DrawLine(grid, ax + kk * (x0 - fx), sy, ax + kk * (x1 - fx), sy);
                g.DrawString(Math.Abs(c.Lat(gy)).ToString("0.000", CultureInfo.InvariantCulture) + "N", look.Tiny, lab, ax + kk * (x0 - fx) + 4f, sy - 14f);
            }
            grid.Dispose(); lab.Dispose();

            // green areas and water
            Color[] greens = { Color.FromArgb(10, 34, 24), Color.FromArgb(8, 28, 20), Color.FromArgb(9, 22, 18) };
            foreach (Poly p in c.Green)
            {
                if (!Hit(p, x0, y0, x1, y1) || p.X.Length < 3) continue;
                using (SolidBrush b = new SolidBrush(greens[Math.Min(2, p.Kind)])) g.FillPolygon(b, Pts(p, fx, fy, ax, ay, kk));
            }
            using (SolidBrush water = new SolidBrush(Color.FromArgb(8, 24, 50)))
            using (Pen river = new Pen(Color.FromArgb(40, 100, 190), Math.Max(1.2f, 3f * kk)))
                foreach (Poly p in c.Water)
                {
                    if (!Hit(p, x0, y0, x1, y1)) continue;
                    if (p.Kind == 1) { if (p.X.Length >= 2) g.DrawLines(river, Pts(p, fx, fy, ax, ay, kk)); }
                    else if (p.X.Length >= 3) g.FillPolygon(water, Pts(p, fx, fy, ax, ay, kk));
                }

            // buildings, only for context
            bool outline = kk > 0.3f;
            using (SolidBrush bf = new SolidBrush(Color.FromArgb(22, 32, 44)))
            using (Pen edge = new Pen(Color.FromArgb(54, 74, 94), 1f))
                foreach (Poly p in c.Buildings)
                {
                    if (!Hit(p, x0, y0, x1, y1) || p.X.Length < 3) continue;
                    PointF[] pts = Pts(p, fx, fy, ax, ay, kk);
                    g.FillPolygon(bf, pts);
                    if (outline) g.DrawPolygon(edge, pts);
                }

            // streets: the small ones first so the big ones lie on top
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float[] widthM = { 14f, 10f, 8f, 7f, 5.5f, 3.5f, 1.6f };
            float[] minPx = { 1.9f, 1.6f, 1.4f, 1.2f, 1.0f, 0.8f, 0.6f };
            Color[] roadCol = { Color.FromArgb(170, 184, 200), Color.FromArgb(148, 162, 180), Color.FromArgb(124, 138, 156), Color.FromArgb(102, 116, 134), Color.FromArgb(82, 96, 114), Color.FromArgb(62, 76, 92), Color.FromArgb(46, 60, 74) };
            for (int cls = 6; cls >= 0; cls--)
                using (Pen pen = new Pen(roadCol[cls], Math.Max(minPx[cls], widthM[cls] * kk)))
                {
                    pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
                    foreach (Poly p in c.Roads) if (p.Kind == cls && Hit(p, x0, y0, x1, y1) && p.X.Length >= 2) g.DrawLines(pen, Pts(p, fx, fy, ax, ay, kk));
                }

            // railways: trains, trams, the underground
            Color[] railCol = { Color.FromArgb(255, 178, 70), Color.FromArgb(255, 120, 96), Color.FromArgb(190, 140, 255), Color.FromArgb(255, 150, 60) };
            for (int k = 0; k < 4; k++)
                using (Pen rail = new Pen(Color.FromArgb(k == 1 ? 120 : 130, railCol[k]), Math.Max(k == 1 ? 1.0f : 1.1f, (k == 1 ? 1.4f : 1.8f) * kk)))
                {
                    if (k == 2) rail.DashPattern = new float[] { 3f, 3f };
                    foreach (Poly p in c.Rails) if (p.Kind == k && Hit(p, x0, y0, x1, y1) && p.X.Length >= 2) g.DrawLines(rail, Pts(p, fx, fy, ax, ay, kk));
                }

            // the real high voltage lines, faint (the feeders and what flows on them are drawn live)
            using (Pen hv = new Pen(Color.FromArgb(110, 255, 205, 70), Math.Max(1.2f, 1.6f * kk)))
                foreach (Poly p in c.PowerLines)
                    if (Hit(p, x0, y0, x1, y1) && p.X.Length >= 2) g.DrawLines(hv, Pts(p, fx, fy, ax, ay, kk));

            // railway stations and places
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush b = new SolidBrush(Color.FromArgb(210, 255, 200, 110)))
                foreach (Pt st in c.Stations)
                {
                    if (st.X < x0 || st.X > x1 || st.Y < y0 || st.Y > y1) continue;
                    float sx = ax + kk * (st.X - fx), sy = ay - kk * (st.Y - fy);
                    if (st.Kind == 0) { g.FillEllipse(b, sx - 3f, sy - 3f, 6f, 6f); if (kk > 0.4f) g.DrawString(st.Name.ToUpperInvariant(), look.Tiny, b, sx + 6f, sy - 6f); }
                    else if (kk > 0.5f) g.FillEllipse(b, sx - 2f, sy - 2f, 4f, 4f);
                }
            foreach (Place pl in c.Places)
            {
                if (pl.X < x0 || pl.X > x1 || pl.Y < y0 || pl.Y > y1) continue;
                if (pl.Kind == 3 && kk < 0.3f) continue;
                string name = pl.Kind <= 1 ? Spaced(pl.Name.ToUpperInvariant()) : pl.Name.ToUpperInvariant();
                Font font = pl.Kind <= 1 ? look.Small : look.Tiny;
                SizeF sz = g.MeasureString(name, font);
                float sx = ax + kk * (pl.X - fx), sy = ay - kk * (pl.Y - fy);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(pl.Kind <= 1 ? 200 : 140, 170, 200, 225)))
                    g.DrawString(name, font, b, sx - sz.Width / 2f, sy - 7f);
            }
        }

        static string Spaced(string str)
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            for (int i = 0; i < str.Length; i++) { if (i > 0) sb.Append(' '); sb.Append(str[i]); }
            return sb.ToString();
        }

        // the edges of a satellite picture are darker (painted in once, not on every frame)
        void Vignette(Graphics g, int padX, int padY)
        {
            float vw = W * 0.2f, vh = H * 0.22f;
            Color dark = Color.FromArgb(190, 0, 0, 0), clear = Color.FromArgb(0, 0, 0, 0);
            g.SmoothingMode = SmoothingMode.None;
            using (SolidBrush solid = new SolidBrush(dark))
            {
                g.FillRectangle(solid, -padX, -padY, padX, H + 2 * padY);
                g.FillRectangle(solid, W, -padY, padX, H + 2 * padY);
                g.FillRectangle(solid, 0, -padY, W, padY);
                g.FillRectangle(solid, 0, H, W, padY);
            }
            using (LinearGradientBrush l1 = new LinearGradientBrush(new RectangleF(0f, 0f, vw + 1f, H), dark, clear, LinearGradientMode.Horizontal)) g.FillRectangle(l1, 0f, 0f, vw, H);
            using (LinearGradientBrush r1 = new LinearGradientBrush(new RectangleF(W - vw - 1f, 0f, vw + 1f, H), clear, dark, LinearGradientMode.Horizontal)) g.FillRectangle(r1, W - vw, 0f, vw, H);
            using (LinearGradientBrush t1 = new LinearGradientBrush(new RectangleF(0f, 0f, W, vh + 1f), dark, clear, LinearGradientMode.Vertical)) g.FillRectangle(t1, 0f, 0f, W, vh);
            using (LinearGradientBrush b1 = new LinearGradientBrush(new RectangleF(0f, H - vh - 1f, W, vh + 1f), clear, dark, LinearGradientMode.Vertical)) g.FillRectangle(b1, 0f, H - vh, W, vh);
        }

        // ------------------------------------------------------------------ the camera

        PointF S(float x, float y) { float kk = camZ * k0; return new PointF(camAx + kk * (x - camFx), camAy - kk * (y - camFy)); }

        bool On(PointF p, float m) { return p.X > -m && p.X < W + m && p.Y > -m && p.Y < H + m; }

        // markers and rings grow a little as the camera closes in
        float Ms() { return Math.Max(1f, Math.Min(2.2f, 1f + 0.3f * (camZ - 1f))); }

        float LensAmount() { return Pal.Smooth((camZ - 1.15f) / 1.0f); }

        // where on the screen the target sits while the camera is on it: clear of the lock message (top left), the
        // feed (bottom left) and the cards on the right
        PointF FramePoint() { return new PointF((620f + (W - 470f)) / 2f, H * 0.49f); }

        public override void Step()
        {
            DateTime now = DateTime.UtcNow;
            float dt = camReady ? (float)Math.Max(0.001, Math.Min(0.1, (now - camLast).TotalSeconds)) : 0.033f;
            camLast = now; camReady = true;
            Direct();
            StepBake();
            // each channel is a critically damped spring toward where the director wants it, so every move eases in and out
            float kz = camTz > camZ ? 5.0f : 6.0f, kp = 7f;
            float lz = (float)Math.Log(Math.Max(0.5f, camTz));
            camVz += (kz * (lz - camLogZ) - 2f * (float)Math.Sqrt(kz) * camVz) * dt;
            camLogZ += camVz * dt;
            camVx += (kp * (camTx - camFx) - 2f * (float)Math.Sqrt(kp) * camVx) * dt; camFx += camVx * dt;
            camVy += (kp * (camTy - camFy) - 2f * (float)Math.Sqrt(kp) * camVy) * dt; camFy += camVy * dt;
            camZ = (float)Math.Exp(camLogZ);
            camFocusAmt += (focusWant - camFocusAmt) * Math.Min(1f, dt * 3.5f);
            float zf = Pal.Smooth(camFocusAmt);
            PointF p = FramePoint();
            camAx = W / 2f + (p.X - W / 2f) * zf;
            camAy = H / 2f + (p.Y - H / 2f) * zf;
            // back on the still overview: settle exactly, so it is copied without any scaling
            if (focusWant == 0f && Math.Abs(camLogZ) < 0.004f && Math.Abs(camVz) < 0.02f && Math.Abs(camFx * k0) < 0.6f && Math.Abs(camFy * k0) < 0.6f && camFocusAmt < 0.01f)
            {
                camLogZ = 0f; camVz = 0f; camZ = 1f; camFx = 0f; camFy = 0f; camVx = 0f; camVy = 0f; camFocusAmt = 0f;
                camAx = W / 2f; camAy = H / 2f;
            }
            // layers fade in and out
            float lk = Math.Min(1f, dt * 2.2f);
            for (int i = 0; i < LCount; i++) lay[i] += (layT[i] - lay[i]) * lk;
            StepLayers(dt, now);
        }

        void AimWide() { camTz = 1f; camTx = 0f; camTy = 0f; focusWant = 0f; }

        // Put the camera on a place at a zoom. The pictures of the place (a few, each sharper than the last) are
        // painted first, one per frame; the camera does not go in until they are all there.
        void AimTarget(float fx, float fy, float zoom)
        {
            if (zoom <= 1.05f) { AimWide(); return; }
            if (!haveTiles || Math.Abs(tilesFx - fx) > 1f || Math.Abs(tilesFy - fy) > 1f)
            {
                if (haveTiles && camZ > 1.35f) { AimWide(); return; }
                DisposeTiles();
                tilesFx = fx; tilesFy = fy; haveTiles = true;
                foreach (float z in Ladder) if (z < zoom * 0.9f) bakeQueue.Add(z);
                bakeQueue.Add(zoom);
            }
            if (bakeQueue.Count > 0) { AimWide(); return; }
            camTz = zoom; camTx = fx; camTy = fy; focusWant = 1f;
        }

        void DisposeTiles()
        {
            foreach (Level l in tiles) l.Bmp.Dispose();
            tiles.Clear(); bakeQueue.Clear(); haveTiles = false; curLevel = null;
        }

        void StepBake()
        {
            if (bakeQueue.Count == 0) return;
            float z = bakeQueue[0];
            bakeQueue.RemoveAt(0);
            PointF p = FramePoint();
            tiles.Add(Bake(tilesFx, tilesFy, z, p.X, p.Y, 0.15f));
        }

        // how far inside the picture's edge the screen is (negative: the picture's edge would show)
        float Slack(Level l)
        {
            float k = camZ / l.Z;
            float dx = camAx + camZ * k0 * (l.Fx - camFx) - k * l.Ax, dy = camAy - camZ * k0 * (l.Fy - camFy) - k * l.Ay;
            float qx0 = -dx / k, qx1 = (W - dx) / k, qy0 = -dy / k, qy1 = (H - dy) / k;
            return Math.Min(Math.Min(qx0 + l.PadX, l.PadX + W - qx1), Math.Min(qy0 + l.PadY, l.PadY + H - qy1));
        }

        // the sharpest picture that covers the whole screen
        Level PickLevel()
        {
            Level best = baseLevel; float bs = float.MaxValue;
            for (int i = -1; i < tiles.Count; i++)
            {
                Level l = i < 0 ? baseLevel : tiles[i];
                if (Slack(l) < (l == curLevel ? 0f : 12f)) continue;
                float lk = (float)Math.Log(camZ / l.Z);
                float score = lk >= 0f ? lk * 1.6f : -lk;   // looking too big (soft) is worse than too small
                if (l == curLevel) score -= 0.12f;
                if (score < bs) { bs = score; best = l; }
            }
            curLevel = best;
            return best;
        }

        void DrawLand(Graphics g)
        {
            Level l = PickLevel();
            float k = camZ / l.Z;
            float tx = camAx + camZ * k0 * (l.Fx - camFx) - k * l.Ax, ty = camAy - camZ * k0 * (l.Fy - camFy) - k * l.Ay;
            if (Math.Abs(k - 1f) < 0.0005f)
            {
                // the same scale: a plain copy of the part that is on the screen, which is several times faster
                int ox = (int)Math.Round(tx) - l.PadX, oy = (int)Math.Round(ty) - l.PadY;
                GraphicsState st1 = g.Save();
                g.CompositingMode = CompositingMode.SourceCopy; g.InterpolationMode = InterpolationMode.NearestNeighbor; g.PixelOffsetMode = PixelOffsetMode.Half;
                int sx0 = Math.Max(0, -ox), sy0 = Math.Max(0, -oy);
                int sw = Math.Min(l.Bmp.Width - sx0, W - Math.Max(0, ox)), sh = Math.Min(l.Bmp.Height - sy0, H - Math.Max(0, oy));
                if (sw > 0 && sh > 0) g.DrawImage(l.Bmp, new Rectangle(Math.Max(0, ox), Math.Max(0, oy), sw, sh), sx0, sy0, sw, sh, GraphicsUnit.Pixel);
                g.Restore(st1);
                return;
            }
            GraphicsState st = g.Save();
            // the pictures are opaque, so they are copied rather than blended (blending big pictures is very slow)
            g.SmoothingMode = SmoothingMode.None; g.CompositingMode = CompositingMode.SourceCopy; g.CompositingQuality = CompositingQuality.HighSpeed;
            g.PixelOffsetMode = PixelOffsetMode.HighSpeed;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;   // the only scaling mode that is fast
            g.TranslateTransform(tx, ty);
            g.ScaleTransform(k, k);
            g.DrawImage(l.Bmp, new Rectangle(-l.PadX, -l.PadY, l.Bmp.Width, l.Bmp.Height));
            g.Restore(st);
        }

        // ------------------------------------------------------------------ the director

        void SetLayers(int kind) { for (int i = 0; i < LCount; i++) layT[i] = LayerSets[kind][i]; }

        void Direct()
        {
            double now = Secs();
            if (cur == null)
            {
                cur = Plan();
                SetLayers(cur.Kind);
                viewT0 = now; holdT0 = 0; phase = 2;
            }
            if (phase == 0)
            {
                AimView(cur);
                bool due = now - holdT0 >= cur.Dur;
                bool eventNow = s.Ev != null && s.Ev.Seq != lastEvSeen && s.Ev.Age < s.Ev.Dur - 14.0 && now - holdT0 > 8.0 && Dbg.Views.Count == 0;
                if (due || eventNow)
                {
                    next = Plan();
                    SetLayers(next.Kind);
                    phase = 1;
                }
            }
            else if (phase == 1)
            {
                // pull back out; if the view we are leaving was the plain overview there is nothing to pull out of
                bool needs = cur.Zoom > 1.05f;
                if (needs) AimWide();
                if (!needs || (camZ < 1.08f && camFocusAmt < 0.08f))
                {
                    DisposeTiles();
                    cur = next; next = null;
                    viewT0 = now; phase = 2;
                }
            }
            if (phase == 2)
            {
                AimView(cur);
                bool there = cur.Zoom <= 1.05f ? (camZ < 1.1f) : (bakeQueue.Count == 0 && haveTiles && Math.Abs(camLogZ - Math.Log(cur.Zoom)) < 0.1);
                if (there) { phase = 0; holdT0 = now; }
            }
        }

        void AimView(View v)
        {
            if (v.Zoom <= 1.05f) AimWide(); else AimTarget(v.Fx, v.Fy, v.Zoom);
        }

        // picks what to show next
        View Plan()
        {
            View v = new View();
            int kind;
            Evt ev = s.Ev;
            if (Dbg.Views.Count > 0) kind = Dbg.Views[forcedIdx++ % Dbg.Views.Count];
            else if (ev != null && ev.Seq != lastEvSeen && ev.Age < ev.Dur - 14.0) { kind = ev.Kind == 0 ? VPeak : VTrip; }
            else kind = ChooseKind();
            double hour = s.Hour;
            v.Kind = kind; v.Name = ViewName[kind];
            v.Dur = 22.0 + rnd.NextDouble() * 16.0;
            if (kind == VGrid)
            {
                // the whole city, or a part of it where something is going on
                if (rnd.NextDouble() < 0.45 && s.Subs.Length > 0)
                {
                    List<int> idx = BusiestSubs(8);
                    Sub b = s.Subs[idx[rnd.Next(idx.Count)]];
                    v.Fx = Pal.Clamp(b.X, -c.HalfW * 0.6f, c.HalfW * 0.6f); v.Fy = Pal.Clamp(b.Y, -c.HalfH * 0.6f, c.HalfH * 0.6f); v.Zoom = 2.3f; v.Sub = idx[0];
                }
            }
            else if (kind == VNet)
            {
                if (rnd.NextDouble() < 0.5 && s.Sites.Length > 0)
                {
                    int si = BusySite(true);
                    v.Fx = Pal.Clamp(s.Sites[si].X, -c.HalfW * 0.6f, c.HalfW * 0.6f); v.Fy = Pal.Clamp(s.Sites[si].Y, -c.HalfH * 0.6f, c.HalfH * 0.6f); v.Zoom = 2.7f;
                }
            }
            else if (kind == VHub)
            {
                int si = BusySite(false);
                Site st = s.Sites[si];
                v.Site = si; v.Fx = st.X; v.Fy = st.Y;
                float ex = 2f * st.Hw + 36f, ey = 2f * st.Hh + 12f;
                v.Zoom = Math.Max(14f, Math.Min(110f, Math.Min(Math.Min(0.42f * W, Math.Max(380f, W - 470f - 640f)) / ex, 0.55f * H / ey) / k0));
                v.Dur = 26.0 + rnd.NextDouble() * 14.0;
                recentHubs.Add(si); if (recentHubs.Count > 3) recentHubs.RemoveAt(0);
            }
            else if (kind == VPeak)
            {
                int si = ev != null && ev.Kind == 0 ? ev.Sub : BusiestWithSites();
                Sub b = s.Subs[si];
                v.Sub = si; v.Fx = b.X; v.Fy = b.Y; v.Zoom = 3.0f; v.Ev = ev;
                if (ev != null && ev.Kind == 0) { lastEvSeen = ev.Seq; v.Dur = Math.Max(20.0, Math.Min(44.0, ev.Dur - ev.Age + 4.0)); }
            }
            else if (kind == VTrip)
            {
                v.Ev = ev;
                if (ev != null)
                {
                    lastEvSeen = ev.Seq;
                    v.Dur = Math.Max(20.0, Math.Min(42.0, ev.Dur - ev.Age + 4.0));
                    if (ev.Kind == 2)
                    {
                        Feeder fd = s.Feeders[ev.Feeder];
                        v.Fx = Pal.Clamp((fd.X[0] + fd.X[fd.X.Length - 1]) / 2f, -c.HalfW * 0.6f, c.HalfW * 0.6f); v.Fy = Pal.Clamp((fd.Y[0] + fd.Y[fd.Y.Length - 1]) / 2f, -c.HalfH * 0.6f, c.HalfH * 0.6f); v.Zoom = 2.2f;
                    }
                }
            }
            else if (kind == VRail) v.Dur = 18.0 + rnd.NextDouble() * 10.0;
            if (Dbg.ViewSecs > 0) v.Dur = Dbg.ViewSecs;
            recentKinds.Add(kind); if (recentKinds.Count > 3) recentKinds.RemoveAt(0);
            return v;
        }

        // the kind of view to show next: it depends on the time of day, and the same one is not shown twice in a row
        int ChooseKind()
        {
            double h = s.Hour;
            bool night = h < 5.5 || h > 22.0, eve = h >= 16.5 && h <= 21.5;
            double[] w = { night ? 40 : 26, eve ? 30 : 24, night ? 12 : 28, 0, 0, night ? 16 : 8 };
            Sub top = s.BusiestSub();
            if (top != null && top.Pct > 0.82) w[VPeak] = 14;
            for (int i = 0; i < w.Length; i++) if (recentKinds.Count > 0 && recentKinds[recentKinds.Count - 1] == i) w[i] = 0;
            if (recentKinds.Count > 1 && recentKinds[recentKinds.Count - 2] == VHub) w[VHub] *= 0.4;
            double tot = 0; foreach (double x in w) tot += x;
            double r = rnd.NextDouble() * tot;
            for (int i = 0; i < w.Length; i++) { r -= w[i]; if (r <= 0 && w[i] > 0) return i; }
            return VGrid;
        }

        // the busiest substation that has charge points behind it
        int BusiestWithSites()
        {
            int best = -1;
            for (int i = 0; i < s.Subs.Length; i++)
                if (s.Subs[i].Sites.Count > 0 && (best < 0 || s.Subs[i].Pct > s.Subs[best].Pct)) best = i;
            return best >= 0 ? best : BusiestSubs(1)[0];
        }

        List<int> BusiestSubs(int n)
        {
            List<int> idx = new List<int>();
            for (int i = 0; i < s.Subs.Length; i++) idx.Add(i);
            idx.Sort(delegate (int a, int b) { return s.Subs[b].Pct.CompareTo(s.Subs[a].Pct); });
            if (idx.Count > n) idx.RemoveRange(n, idx.Count - n);
            return idx;
        }

        // a site with something going on: busy connectors, a queue; for a close-up one with a good number of connectors
        int BusySite(bool any)
        {
            int best = 0; double bs = -1;
            for (int i = 0; i < s.Sites.Length; i++)
            {
                Site st = s.Sites[i];
                if (!any && st.Cn.Length < 6 && s.Sites.Length > 8) continue;
                if (recentHubs.Contains(i) && !any) continue;
                double sc = st.Charging * 1.0 + st.Queue.Count * 2.0 + st.Cn.Length * 0.15 + (st.Throttling ? 8.0 : 0.0) + rnd.NextDouble() * 4.0;
                if (sc > bs) { bs = sc; best = i; }
            }
            return best;
        }

        // ------------------------------------------------------------------ what is updated every frame

        void StepLayers(float dt, DateTime now)
        {
            foreach (Feeder fd in s.Feeders)
            {
                double mw = Math.Abs(fd.Flow);
                float v = (float)Math.Min(340.0, 70.0 + 4.0 * mw);
                fd.Phase += Math.Sign(fd.Flow) * v * dt;
                if (fd.Phase > 1e6 || fd.Phase < -1e6) fd.Phase = 0;
            }
            if (now >= nextTop)
            {
                nextTop = now.AddSeconds(1.5);
                topSubs = BusiestSubs(7);
                List<int> tr = new List<int>();
                for (int i = 0; i < s.Trains.Length; i++) tr.Add(i);
                tr.Sort(delegate (int a, int b) { return s.Trains[b].Mw.CompareTo(s.Trains[a].Mw); });
                if (tr.Count > 10) tr.RemoveRange(10, tr.Count - 10);
                topTrains = tr;
            }
            StepHubTrace(now);
        }

        // ------------------------------------------------------------------ drawing

        public override void Draw(Graphics g)
        {
            g.ResetTransform(); g.ResetClip();
            g.CompositingMode = CompositingMode.SourceOver;
            DrawLand(g);
            float kk = camZ * k0;
            vx0 = camFx + (0f - camAx) / kk - 40f; vx1 = camFx + (W - camAx) / kk + 40f;
            vy1 = camFy + (camAy - 0f) / kk + 40f; vy0 = camFy - (H - camAy) / kk - 40f;
            taken.Clear();
            taken.Add(new RectangleF(30f, 30f, 600f, 250f));                    // the lock message
            taken.Add(new RectangleF(W - 470f, 26f, 440f, 70f));                // the clock and camera
            taken.Add(new RectangleF(W - 480f, 100f, 460f, cur != null && cur.Kind == VHub ? 560f : 330f));   // the card for the view
            taken.Add(new RectangleF(W - 480f, H - 250f, 460f, 220f));          // the system box
            taken.Add(new RectangleF(30f, H - 36f - (9 * 19 + 50) - 36f, 790f, 9 * 19 + 90));   // the live events
            if (BannerOn()) taken.Add(new RectangleF((640f + (W - 480f)) / 2f - 330f, 30f, 660f, 100f));
            g.SmoothingMode = SmoothingMode.AntiAlias;
            DrawDark(g);
            if (lay[LHeat] > 0.02f) DrawHeat(g);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (lay[LSolar] > 0.02f) DrawSolar(g);
            if (lay[LRail] > 0.02f) DrawRail(g, kk);
            if (lay[LFeed] > 0.02f) DrawFeeders(g, kk);
            if (lay[LCar] > 0.02f) DrawCars(g, kk);
            if (lay[LSite] > 0.02f) DrawSites(g, kk);
            DrawPulses(g);
            DrawHubDetail(g, kk);
            if (lay[LSub] > 0.02f) DrawSubs(g, kk);
            if (lay[LGen] > 0.02f) DrawGen(g, kk);
            DrawEventMarks(g, kk);
            DrawLens(g);
            DrawBanner(g);
            DrawViewCard(g);
            DrawScale(g, kk);
            f.DrawLockBox(g);
            f.DrawFeed(g, s.Feed, "THE GRID  //  LIVE EVENTS", 36, H - 36 - (9 * 19 + 50), 760, 9);
            DrawSystem(g);
            f.DrawHud(g);
        }

        // the night: a deep blue over the whole map (only when it is dark, it costs a few milliseconds)
        void DrawDark(Graphics g)
        {
            double sun = Sim.SunShape(s.Hour);
            float night = 1f - Pal.Smooth((float)(sun * 4.0));
            float a = night * 0.26f;
            if (a < 0.03f) return;
            g.CompositingMode = CompositingMode.SourceOver;
            g.FillRectangle(Ink.B(Pal.Af(a, Color.FromArgb(0, 8, 40))), 0, 0, W, H);
        }

        // a soft glow where cars are charging, bigger and hotter for more power
        void DrawHeat(Graphics g)
        {
            foreach (Site st in s.Sites)
            {
                if (st.X < vx0 || st.X > vx1 || st.Y < vy0 || st.Y > vy1) continue;
                double kw = st.LoadKw + st.Queue.Count * 15.0;
                if (kw < 2.0) continue;
                double inten = Math.Min(1.0, kw / Math.Max(60.0, st.LimitKw * 0.8));
                PointF p = S(st.X, st.Y);
                float rM = 220f + 45f * (float)Math.Sqrt(st.Cn.Length);
                float r = Math.Min(170f * Math.Max(1f, camZ * 0.8f), rM * camZ * k0 * (0.55f + 0.45f * (float)inten));
                Color hot = Pal.Lerp(Pal.Orange, Pal.Red, inten);
                float al = lay[LHeat];
                g.SmoothingMode = SmoothingMode.HighSpeed;
                g.FillEllipse(Ink.B(Pal.Af(0.11 * al, hot)), p.X - r, p.Y - r, r * 2f, r * 2f);
                g.FillEllipse(Ink.B(Pal.Af(0.16 * al, hot)), p.X - r * 0.55f, p.Y - r * 0.55f, r * 1.1f, r * 1.1f);
                g.FillEllipse(Ink.B(Pal.Af(0.24 * al, hot)), p.X - r * 0.22f, p.Y - r * 0.22f, r * 0.44f, r * 0.44f);
            }
        }

        // rooftop solar, lit by the sun (so it follows the day)
        void DrawSolar(Graphics g)
        {
            double sun = s.SunNow;
            if (sun < 0.03) return;
            float al = lay[LSolar] * (float)Math.Min(1.0, sun * 1.4);
            float sz = Math.Max(3f, Math.Min(8f, camZ * k0 * 12f));
            foreach (Pt sp in c.Solar)
            {
                if (sp.X < vx0 || sp.X > vx1 || sp.Y < vy0 || sp.Y > vy1) continue;
                PointF p = S(sp.X, sp.Y);
                g.FillRectangle(Ink.B(Pal.Af(0.9 * al, Pal.Src[2])), p.X - sz / 2f, p.Y - sz / 2f, sz, sz);
            }
        }

        // ---- feeders and the power flowing on them

        void DrawFeeders(Graphics g, float kk)
        {
            float al = lay[LFeed];
            bool faint = al < 0.5f;       // behind the other layers: only the lines that carry a lot
            foreach (Feeder fd in s.Feeders)
            {
                if (fd.MaxX < vx0 || fd.MinX > vx1 || fd.MaxY < vy0 || fd.MinY > vy1) continue;
                if (faint && !fd.Tripped && Math.Abs(fd.Flow) < 6.0) continue;
                PointF[] pts = new PointF[fd.X.Length];
                for (int i = 0; i < pts.Length; i++) pts[i] = S(fd.X[i], fd.Y[i]);
                double mw = Math.Abs(fd.Flow);
                double load = fd.Cap > 0 ? mw / fd.Cap : 0.0;
                if (fd.Tripped)
                {
                    Pen dash = new Pen(Pal.Af(0.8 * al, Pal.Red), 2.2f); dash.DashPattern = new float[] { 3f, 3f };
                    g.DrawLines(dash, pts); dash.Dispose();
                    continue;
                }
                if (fd.Tie && mw < 0.4)
                {
                    Pen dash = new Pen(Pal.Af(0.30 * al, Pal.Cyan), 1f); dash.DashPattern = new float[] { 4f, 6f };
                    g.DrawLines(dash, pts); dash.Dispose();
                    continue;
                }
                Color col = fd.Tie ? Pal.Violet : Pal.Load(load * 0.95);
                float w = (float)(1.4 + 2.6 * Math.Min(1.0, mw / 40.0)) * Math.Min(1.6f, 0.8f + 0.25f * camZ);
                g.SmoothingMode = SmoothingMode.HighSpeed;
                if (!faint) g.DrawLines(Ink.P(Pal.Af(0.16 * al, col), w + 5f), pts);
                g.DrawLines(Ink.P(Pal.Af(0.60 * al, col), w), pts);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                Particles(g, fd, col, al, kk);
                if (fd.Hv && mw > 4.0 && al > 0.5f && camZ < 1.5f)
                {
                    int m = Math.Min(pts.Length - 1, 1);
                    PointF lp = new PointF(pts[m].X * 0.65f + pts[0].X * 0.35f, pts[m].Y * 0.65f + pts[0].Y * 0.35f);
                    TextBox(g, (fd.Flow > 0 == (fd.A >= s.NS) ? "IN " : "OUT ") + (int)mw + " MW", look.Tiny, Pal.Pale, lp.X + 6f, lp.Y - 7f, al);
                }
            }
        }

        // the moving dots: more of them and faster for more power; they run the way the power flows
        void Particles(Graphics g, Feeder fd, Color col, float al, float kk)
        {
            double mw = Math.Abs(fd.Flow);
            if (mw < 0.25 || fd.Len < 5f || al < 0.2f) return;
            float sp = Pal.Clamp((float)(1700.0 / (mw + 3.0)) / (float)Math.Sqrt(Math.Max(1f, camZ)), 26f, 320f);
            float ph = (float)(((fd.Phase % sp) + sp) % sp);
            float size = Math.Max(2.6f, Math.Min(5f, 2f + 0.5f * camZ));
            SolidBrush b = Ink.B(Pal.Af(0.95 * al, Pal.Lerp(col, Pal.White, 0.55)));
            int seg = 1;
            for (float d = ph; d < fd.Len; d += sp)
            {
                while (seg < fd.Cum.Length - 1 && fd.Cum[seg] < d) seg++;
                float len = fd.Cum[seg] - fd.Cum[seg - 1];
                float u = len < 0.01f ? 0f : (d - fd.Cum[seg - 1]) / len;
                float x = fd.X[seg - 1] + (fd.X[seg] - fd.X[seg - 1]) * u, y = fd.Y[seg - 1] + (fd.Y[seg] - fd.Y[seg - 1]) * u;
                if (x < vx0 || x > vx1 || y < vy0 || y > vy1) continue;
                PointF q = S(x, y);
                g.FillRectangle(b, q.X - size / 2f, q.Y - size / 2f, size, size);
            }
        }

        // text on a dark strip, kept out of the way of other labels; returns false if there was no room
        bool TextBox(Graphics g, string text, Font font, Color col, float x, float y, float al)
        {
            if (al < 0.05f) return false;
            SizeF sz = g.MeasureString(text, font);
            RectangleF r = new RectangleF(x - 2f, y - 1f, sz.Width, sz.Height - 2f);
            foreach (RectangleF o in taken) if (o.IntersectsWith(r)) return false;
            taken.Add(r);
            g.FillRectangle(Ink.B(Pal.Af(0.55 * al, Pal.Black)), r);
            Ink.T(g, text, font, Pal.Af(al, col), x, y - 1f);
            return true;
        }

        // ---- substations

        void DrawSubs(Graphics g, float kk)
        {
            float al = lay[LSub], ms = Ms();
            double t = Secs();
            for (int i = 0; i < s.Subs.Length; i++)
            {
                Sub b = s.Subs[i];
                if (b.X < vx0 || b.X > vx1 || b.Y < vy0 || b.Y > vy1) continue;
                PointF p = S(b.X, b.Y);
                bool exporting = b.Load < -0.3;
                Color col = exporting ? Pal.Cyan : Pal.Load(b.Pct);
                float r = (3.2f + 1.5f * (float)Math.Sqrt(Math.Abs(b.Load))) * ms * (camZ > 1.5f ? 1.15f : 1f);
                if (b.Pct > 0.92)
                {
                    float pr = r + 6f + (float)(4.0 * Math.Abs(Math.Sin(t * 4.0)));
                    g.DrawEllipse(Ink.P(Pal.Af(0.8 * al, Pal.Red), 2f), p.X - pr, p.Y - pr, pr * 2f, pr * 2f);
                }
                g.FillRectangle(Ink.B(Pal.Af(0.30 * al, col)), p.X - r - 3f, p.Y - r - 3f, r * 2f + 6f, r * 2f + 6f);
                g.FillRectangle(Ink.B(Pal.Af(0.95 * al, col)), p.X - r, p.Y - r, r * 2f, r * 2f);
                g.DrawRectangle(Ink.P(Pal.Af(0.9 * al, Pal.White), 1f), p.X - r, p.Y - r, r * 2f, r * 2f);
                bool label = camZ > 1.8f || topSubs.Contains(i) || (cur != null && cur.Kind == VPeak && cur.Sub == i);
                if (label && lay[LSub] > 0.5f)
                    TextBox(g, (b.Name.Length > 0 ? Clip(b.Name.ToUpperInvariant(), 22) + " " : "") + (exporting ? "EXPORT " + (-b.Load).ToString("0.0", CultureInfo.InvariantCulture) + " MW" : (int)(b.Pct * 100.0) + "%  " + b.Load.ToString("0.0", CultureInfo.InvariantCulture) + " MW"), look.Tiny, Pal.Lerp(Pal.Pale, col, 0.6), p.X + r + 6f, p.Y - 7f, al);
            }
        }

        static string Clip(string t, int n) { return t.Length <= n ? t : t.Substring(0, Math.Max(1, n - 1)) + "."; }

        // ---- plants and the lines in from outside

        void DrawGen(Graphics g, float kk)
        {
            float al = lay[LGen];
            double t = Secs();
            // the plants on the map
            for (int i = 0; i < c.Plants.Count; i++)
            {
                Plant p = c.Plants[i];
                if (p.Outside || s.PlantCat[i] < 0 || p.X < vx0 || p.X > vx1 || p.Y < vy0 || p.Y > vy1) continue;
                PointF q = S(p.X, p.Y);
                Color col = Pal.Src[Math.Max(0, Math.Min(6, s.PlantCat[i]))];
                float r = 6f * Ms();
                g.DrawEllipse(Ink.P(Pal.Af(0.9 * al, col), 1.6f), q.X - r, q.Y - r, r * 2f, r * 2f);
                g.FillEllipse(Ink.B(Pal.Af(0.9 * al, col)), q.X - 2.5f, q.Y - 2.5f, 5f, 5f);
                if (camZ > 1.8f && s.PlantOut[i] > 0.5f) TextBox(g, (p.Name.Length > 0 ? Clip(p.Name.ToUpperInvariant(), 22) + " " : "") + (int)s.PlantOut[i] + " MW", look.Tiny, col, q.X + r + 4f, q.Y - 7f, al);
            }
            if (camZ > 1.3f) return;
            // the big ones outside, as arrows at the edge of the map: what they make and what the city draws from there
            foreach (Infeed inf in s.Ins)
            {
                PointF q = S(inf.X, inf.Y);
                float cx = Pal.Clamp(q.X, 70f, W - 70f), cy = Pal.Clamp(q.Y, 120f, H - 90f);
                bool into = inf.Mw >= 0;
                float dirx = (float)Math.Cos(inf.Dir * Math.PI / 4.0), diry = -(float)Math.Sin(inf.Dir * Math.PI / 4.0);
                // a chevron pointing into the city (or out of it if the city is exporting)
                float sgn = into ? -1f : 1f;
                Color col = inf.Plants.Count > 0 ? Pal.Src[Math.Max(0, Math.Min(6, s.PlantCat[inf.Plants[0]]))] : Pal.Src[6];
                float pulse = 1f + 0.12f * (float)Math.Sin(t * 3.0 + inf.Dir);
                for (int k = 0; k < 3; k++)
                {
                    float off = (k - 1) * 13f * sgn;
                    float bx = cx + dirx * (off + 6f), by = cy + diry * (off + 6f);
                    float nx2 = -diry, ny2 = dirx;
                    PointF[] ch = { new PointF(bx - dirx * 9f * sgn + nx2 * 11f, by - diry * 9f * sgn + ny2 * 11f), new PointF(bx + dirx * 5f * sgn, by + diry * 5f * sgn), new PointF(bx - dirx * 9f * sgn - nx2 * 11f, by - diry * 9f * sgn - ny2 * 11f) };
                    g.DrawLines(Ink.P(Pal.Af((0.35 + 0.22 * k) * al, col), 2.2f * pulse), ch);
                }
                string l1 = inf.Name.Length > 26 ? inf.Name.Substring(0, 25) + "." : inf.Name;
                string l2 = inf.GenMw > 20 ? "OUTPUT " + N0(inf.GenMw) + " MW" : "TRADE";
                string l3 = (into ? "TO CITY " : "FROM CITY ") + (int)Math.Abs(inf.Mw) + " MW";
                float lw = Math.Max(g.MeasureString(l1, look.Tiny).Width, Math.Max(g.MeasureString(l2, look.Tiny).Width, g.MeasureString(l3, look.Tiny).Width));
                bool rightSide = cx < W / 2f;
                float lx = rightSide ? cx + 26f : cx - 26f - lw, ly = cy - 24f;
                RectangleF box = new RectangleF(lx - 4f, ly - 2f, lw + 8f, 52f);
                if (Clash(box)) { ly = cy + 10f; box = new RectangleF(lx - 4f, ly - 2f, lw + 8f, 52f); }
                if (Clash(box)) { lx = rightSide ? cx - 26f - lw : cx + 26f; ly = cy - 24f; box = new RectangleF(lx - 4f, ly - 2f, lw + 8f, 52f); }
                if (Clash(box)) { ly = cy - 70f; box = new RectangleF(lx - 4f, ly - 2f, lw + 8f, 52f); }
                if (Clash(box)) continue;
                taken.Add(box);
                g.FillRectangle(Ink.B(Pal.Af(0.55 * al, Pal.Black)), box);
                Ink.T(g, l1, look.Tiny, Pal.Af(al, col), lx, ly);
                Ink.T(g, l2, look.Tiny, Pal.Af(al, Pal.Pale), lx, ly + 16f);
                Ink.T(g, l3, look.Tiny, Pal.Af(al, into ? Pal.Cyan : Pal.Green), lx, ly + 32f);
            }
        }

        bool Clash(RectangleF r)
        {
            foreach (RectangleF o in taken) if (o.IntersectsWith(r)) return true;
            return false;
        }

        static string N0(double v) { return Math.Round(v).ToString("N0", CultureInfo.InvariantCulture); }

        // ---- the charge points

        void DrawSites(Graphics g, float kk)
        {
            float al = lay[LSite], ms = Ms();
            float hubFade = 1f - Pal.Smooth((camZ - 6f) / 8f);
            if (hubFade <= 0.02f) { /* the close-up draws the connectors itself */ }
            for (int i = 0; i < s.Sites.Length; i++)
            {
                Site st = s.Sites[i];
                if (st.X < vx0 || st.X > vx1 || st.Y < vy0 || st.Y > vy1) continue;
                bool hubHere = cur != null && cur.Kind == VHub && cur.Site == i && camZ > 6f;
                if (hubHere) continue;
                PointF p = S(st.X, st.Y);
                float r = (3.4f + 1.5f * (float)Math.Sqrt(st.Cn.Length)) * ms;
                double occ = st.Cn.Length > 0 ? (double)st.Busy / st.Cn.Length : 0.0;
                Color fill = st.Faults > 0 && st.Faults >= st.Cn.Length ? Pal.Red : st.Busy == 0 ? Pal.EvGreen : Pal.Lerp(Pal.Cyan, Pal.Yellow, Math.Max(0.0, occ - 0.6) / 0.4);
                g.FillEllipse(Ink.B(Pal.Af(0.55 * al, Pal.Black)), p.X - r - 2f, p.Y - r - 2f, r * 2f + 4f, r * 2f + 4f);
                g.FillEllipse(Ink.B(Pal.Af(0.30 * al, fill)), p.X - r, p.Y - r, r * 2f, r * 2f);
                if (occ > 0.01) g.DrawArc(Ink.P(Pal.Af(0.95 * al, fill), Math.Max(2f, r * 0.42f)), p.X - r * 0.72f, p.Y - r * 0.72f, r * 1.44f, r * 1.44f, -90f, (float)(360.0 * Math.Min(1.0, occ)));
                g.DrawEllipse(Ink.P(Pal.Af(0.9 * al, fill), 1.4f), p.X - r, p.Y - r, r * 2f, r * 2f);
                if (st.Queue.Count > 0) g.DrawEllipse(Ink.P(Pal.Af(0.9 * al, Pal.Yellow), 2f), p.X - r - 4f, p.Y - r - 4f, r * 2f + 8f, r * 2f + 8f);
                if (st.Throttling) g.DrawEllipse(Ink.P(Pal.Af(0.9 * al, Pal.Violet), 1.6f), p.X - r - (st.Queue.Count > 0 ? 8f : 4f), p.Y - r - (st.Queue.Count > 0 ? 8f : 4f), r * 2f + (st.Queue.Count > 0 ? 16f : 8f), r * 2f + (st.Queue.Count > 0 ? 16f : 8f));
                if (st.Faults > 0) g.FillEllipse(Ink.B(Pal.Af(al, Pal.Red)), p.X + r * 0.6f, p.Y - r * 1.0f, 6f, 6f);
                bool label = (camZ > 1.9f && st.Cn.Length >= 3) || camZ > 3.5f || (st.Cn.Length >= 12 && camZ > 0.9f);
                if (label && lay[LSite] > 0.5f)
                    TextBox(g, (camZ > 1.9f ? Clip(st.Name.ToUpperInvariant(), 20) + " " : "") + st.Busy + "/" + st.Cn.Length + "  " + (int)st.LoadKw + " KW", look.Tiny, Pal.Lerp(Pal.Pale, fill, 0.4), p.X + r + 6f, p.Y - 7f, al);
            }
        }

        // a ring where a session starts (green) or ends (cyan)
        void DrawPulses(Graphics g)
        {
            if (lay[LSite] < 0.1f) return;
            float ms = Ms(); DateTime now = DateTime.UtcNow;
            foreach (Pulse pl in s.Pulses)
            {
                Site st = s.Sites[pl.Site];
                if (st.X < vx0 || st.X > vx1 || st.Y < vy0 || st.Y > vy1) continue;
                double a = (now - pl.T0).TotalSeconds / 2.6;
                if (a < 0 || a > 1) continue;
                PointF p = S(st.X, st.Y);
                float r = (8f + (float)a * 36f) * ms * (camZ > 6f ? 0.4f : 1f);
                g.DrawEllipse(Ink.P(Pal.Af((1.0 - a) * 0.8 * lay[LSite], pl.Kind == 0 ? Pal.EvGreen : Pal.Cyan), 1.6f), p.X - r, p.Y - r, r * 2f, r * 2f);
            }
        }

        // ---- cars

        void DrawCars(Graphics g, float kk)
        {
            float al = lay[LCar];
            bool detail = kk > 0.75f;
            float carLen = Math.Max(3f, 4.2f * kk), carW = Math.Max(2f, 1.8f * kk);
            foreach (Car m in s.Cars)
            {
                if (m.X < vx0 || m.X > vx1 || m.Y < vy0 || m.Y > vy1) continue;
                if (m.State >= 2 && camZ > 6f && cur != null && cur.Kind == VHub && m.Site == cur.Site) continue;   // drawn in the close-up
                PointF p = S(m.X, m.Y);
                if (m.State == 4 && !detail) continue;                    // charging: the site marker shows it
                if (m.State == 1 && al > 0.45f && m.Path != null)
                {
                    // the way still to go to the charger, as a fading line
                    int n = Math.Min(m.Path.Count - m.PathI, 60);
                    PointF[] route = new PointF[n + 1];
                    route[0] = p;
                    for (int i = 0; i < n; i++) { int node = m.Path[m.PathI + i]; route[i + 1] = S(s.G.NX[node], s.G.NY[node]); }
                    if (n >= 1) g.DrawLines(Ink.P(Pal.Af(0.45 * al, Pal.Cyan), 1.5f), route);
                }
                Color col = m.State == 1 ? Pal.Cyan : m.State == 2 ? Pal.Yellow : m.State == 0 ? Pal.EvGreen : Pal.Pale;
                float a2 = al * (m.State == 0 ? 0.85f : 1f);
                if (detail && (m.State == 0 || m.State == 1))
                {
                    g.DrawLine(Ink.P(Pal.Af(a2, col), carW), p.X - m.Dx * carLen / 2f, p.Y + m.Dy * carLen / 2f, p.X + m.Dx * carLen / 2f, p.Y - m.Dy * carLen / 2f);
                }
                else
                {
                    float sz = m.State == 1 ? 4.2f : 3.2f;
                    g.FillRectangle(Ink.B(Pal.Af(a2, col)), p.X - sz / 2f, p.Y - sz / 2f, sz, sz);
                }
            }
        }

        // ---- trains and the traction power

        void DrawRail(Graphics g, float kk)
        {
            float al = lay[LRail];
            Color[] trainCol = { Color.FromArgb(255, 245, 220), Color.FromArgb(255, 170, 140), Color.FromArgb(215, 185, 255), Color.FromArgb(255, 200, 120) };
            for (int i = 0; i < s.Trains.Length; i++)
            {
                Train t = s.Trains[i];
                if (t.X < vx0 || t.X > vx1 || t.Y < vy0 || t.Y > vy1) continue;
                PointF p = S(t.X, t.Y);
                float hl = Math.Max(6f, (t.Kind == 1 ? 18f : 45f) * kk);
                Color col = trainCol[Math.Min(3, (int)t.Kind)];
                // the more power it draws, the brighter and fatter its glow
                float glow = 6f + (float)Math.Min(1.0, t.Mw / 3.0) * 14f;
                g.DrawLine(Ink.P(Pal.Af(0.40 * al, Pal.Lerp(col, Pal.Orange, Math.Min(1.0, t.Mw / 3.0))), glow), p.X - t.Dx * hl, p.Y + t.Dy * hl, p.X + t.Dx * hl, p.Y - t.Dy * hl);
                g.DrawLine(Ink.P(Pal.Af(al, col), 3.2f), p.X - t.Dx * hl, p.Y + t.Dy * hl, p.X + t.Dx * hl, p.Y - t.Dy * hl);
                if (al > 0.5f && topTrains.IndexOf(i) >= 0)
                    TextBox(g, t.Id + "  " + t.Mw.ToString("0.0", CultureInfo.InvariantCulture) + " MW", look.Tiny, col, p.X + hl + 4f, p.Y - 7f, al);
            }
        }

        // ---- a lens, a scale, a banner

        // viewfinder corners and a readout of where the satellite is looking
        void DrawLens(Graphics g)
        {
            float zf = LensAmount();
            if (zf <= 0.02f) return;
            float inset = 26f + (1f - zf) * 50f, len = 54f;
            Pen vf = Ink.P(Pal.Af(0.8 * zf, Pal.Pale), 2f);
            g.DrawLines(vf, new[] { new PointF(inset, inset + len), new PointF(inset, inset), new PointF(inset + len, inset) });
            g.DrawLines(vf, new[] { new PointF(W - inset - len, inset), new PointF(W - inset, inset), new PointF(W - inset, inset + len) });
            g.DrawLines(vf, new[] { new PointF(inset, H - inset - len), new PointF(inset, H - inset), new PointF(inset + len, H - inset) });
            g.DrawLines(vf, new[] { new PointF(W - inset - len, H - inset), new PointF(W - inset, H - inset), new PointF(W - inset, H - inset - len) });
            if (zf < 0.6f || W < 1600) return;
            float zr = Pal.Smooth((zf - 0.6f) / 0.4f);
            double lat = c.Lat(camFy), lon = c.Lon(camFx);
            double metres = 1.0 / (k0 * camZ);
            CultureInfo ci = CultureInfo.InvariantCulture;
            string[] rd = {
                "SATELLITE FEED  //  LIVE",
                Math.Abs(lat).ToString("00.0000", ci) + (lat < 0 ? " S   " : " N   ") + Math.Abs(lon).ToString("000.0000", ci) + (lon < 0 ? " W" : " E"),
                "GROUND " + metres.ToString("0.00", ci) + " M/PX   ZOOM " + camZ.ToString("0.0", ci) + "X"
            };
            float rw = 0f;
            foreach (string r in rd) rw = Math.Max(rw, g.MeasureString(r, look.Tiny).Width);
            float rx = 840f, ry = H - 78f;
            g.FillRectangle(Ink.B(Pal.Af(0.66 * zr, Pal.Black)), rx - 8f, ry - 4f, rw + 16f, rd.Length * 16f + 8f);
            for (int i = 0; i < rd.Length; i++) Ink.T(g, rd[i], look.Tiny, Pal.Af(0.94 * zr, Pal.Pale), rx, ry + i * 16f);
        }

        // how far apart things are
        void DrawScale(Graphics g, float kk)
        {
            float[] nice = { 5f, 10f, 20f, 50f, 100f, 200f, 500f, 1000f, 2000f, 5000f };
            float m = nice[nice.Length - 1];
            foreach (float n in nice) if (n * kk >= 90f) { m = n; break; }
            float px = m * kk;
            float x = 36f + 20f, y = H - 36f - (9 * 19 + 50) - 24f;
            Pen p = Ink.P(Pal.Af(0.75, Pal.Pale), 1.5f);
            g.DrawLine(p, x, y, x + px, y);
            g.DrawLine(p, x, y - 4f, x, y + 4f);
            g.DrawLine(p, x + px, y - 4f, x + px, y + 4f);
            Ink.T(g, m >= 1000f ? (m / 1000f) + " KM" : m + " M", look.Tiny, Pal.Af(0.75, Pal.Pale), x, y - 18f);
        }
    }
}
