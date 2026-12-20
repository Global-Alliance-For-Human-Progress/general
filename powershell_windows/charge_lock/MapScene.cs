// Display 1: the city. A still overview of the whole view while the grid runs; when something fails the
// camera zooms in on it like a satellite so you only see that part of the map, you watch the crew being
// dispatched to it, and then it pulls back out. The map is painted into pictures (once for the
// overview, once at each closer scale when a threat comes up) and copied to the screen, because drawing
// all those buildings and streets on every frame would be far too slow.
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

    class MapScene : Scene
    {
        readonly SaverForm f;
        readonly Grid w;
        readonly City c;
        readonly Look look;
        readonly int W, H;
        readonly float k0;                // pixels per metre on the overview

        // the camera
        float camLogZ, camVz, camFx, camFy, camVx, camVy, camAx, camAy, camZ = 1f, camTz = 1f, camTx, camTy, camFocusAmt, focusWant;
        DateTime camLast;
        bool camReady;
        Level baseLevel, curLevel;
        readonly List<Level> tiles = new List<Level>();
        readonly List<float> bakeQueue = new List<float>();
        float tilesFx, tilesFy;
        bool haveTiles;
        static readonly float[] LevelZooms = { 2.2f, 4.5f };   // the pictures painted round a threat; the camera ends on the last
        const float CloseZoom = 4.5f;
        static readonly Color Bg = Color.FromArgb(3, 7, 12);

        public MapScene(SaverForm form)
        {
            f = form; w = form.Grid; c = w.City; look = form.Look; W = form.W; H = form.H;
            k0 = Math.Max(W / (2f * c.HalfW), H / (2f * c.HalfH));
            baseLevel = Bake(0f, 0f, 1f, W / 2f, H / 2f, 0.2f);
            camAx = W / 2f; camAy = H / 2f;
        }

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
            foreach (float s in steps) if (s * kk >= 130f) { gs = s; break; }
            g.SmoothingMode = SmoothingMode.HighSpeed;
            using (Pen grid = new Pen(Color.FromArgb(18, 150, 190, 230), 1f))
            using (SolidBrush lab = new SolidBrush(Color.FromArgb(90, 150, 190, 230)))
            {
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
            }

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

            // streets: the small ones first so the big ones lie on top (dim, the grid is what matters)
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
                using (Pen rail = new Pen(Color.FromArgb(k == 1 ? 170 : 200, railCol[k]), Math.Max(k == 1 ? 1.1f : 1.3f, (k == 1 ? 1.6f : 2.2f) * kk)))
                {
                    if (k == 2) rail.DashPattern = new float[] { 3f, 3f };
                    foreach (Poly p in c.Rails) if (p.Kind == k && Hit(p, x0, y0, x1, y1) && p.X.Length >= 2) g.DrawLines(rail, Pts(p, fx, fy, ax, ay, kk));
                }

            // power lines: high voltage heavier, medium voltage and cables thin
            using (Pen hv = new Pen(Color.FromArgb(220, 255, 205, 70), Math.Max(1.5f, 2.2f * kk)))
            using (Pen mv = new Pen(Color.FromArgb(150, 226, 160, 50), Math.Max(1f, 1.2f * kk)))
            {
                mv.DashPattern = new float[] { 6f, 3f };
                foreach (Poly p in c.PowerLines)
                    if (Hit(p, x0, y0, x1, y1) && p.X.Length >= 2) g.DrawLines(p.Kind == 0 ? hv : mv, Pts(p, fx, fy, ax, ay, kk));
            }

            // rooftop solar and substations
            g.SmoothingMode = SmoothingMode.HighSpeed;
            using (SolidBrush sun = new SolidBrush(Color.FromArgb(235, 255, 215, 60)))
                foreach (Pt s in c.Solar)
                {
                    if (s.X < x0 || s.X > x1 || s.Y < y0 || s.Y > y1) continue;
                    g.FillRectangle(sun, ax + kk * (s.X - fx) - 1.5f, ay - kk * (s.Y - fy) - 1.5f, 3f, 3f);
                }
            g.SmoothingMode = SmoothingMode.AntiAlias;

            // railway stations and places
            using (SolidBrush b = new SolidBrush(Color.FromArgb(210, 255, 200, 110)))
                foreach (Pt s in c.Stations)
                {
                    if (s.X < x0 || s.X > x1 || s.Y < y0 || s.Y > y1) continue;
                    float sx = ax + kk * (s.X - fx), sy = ay - kk * (s.Y - fy);
                    if (s.Kind == 0) { g.FillEllipse(b, sx - 3f, sy - 3f, 6f, 6f); if (kk > 0.4f) g.DrawString(s.Name.ToUpperInvariant(), look.Tiny, b, sx + 6f, sy - 6f); }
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

        static string Spaced(string s)
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            for (int i = 0; i < s.Length; i++) { if (i > 0) sb.Append(' '); sb.Append(s[i]); }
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

        static float Smooth(float x) { x = Math.Max(0f, Math.Min(1f, x)); return x * x * (3f - 2f * x); }

        PointF S(float x, float y) { float kk = camZ * k0; return new PointF(camAx + kk * (x - camFx), camAy - kk * (y - camFy)); }

        // markers and rings grow a little as the camera closes in
        float Ms() { return Math.Max(1f, Math.Min(2.2f, 1f + 0.3f * (camZ - 1f))); }

        float LensAmount() { return Smooth((camZ - 1.15f) / 1.0f); }

        // where on the screen the target sits while the camera is on it: clear of the lock message (top left),
        // the feed (bottom left) and the status box (bottom right)
        PointF FramePoint() { return new PointF(W * 0.62f, H * 0.44f); }

        public override void Step()
        {
            DateTime now = DateTime.UtcNow;
            float dt = camReady ? (float)Math.Max(0.001, Math.Min(0.1, (now - camLast).TotalSeconds)) : 0.033f;
            camLast = now; camReady = true;
            Direct();
            StepBake();
            // each channel is a critically damped spring toward where the director wants it, so every move eases in and out
            float kz = camTz > camZ ? 5.5f : 6.5f, kp = 8f;
            float lz = (float)Math.Log(Math.Max(0.5f, camTz));
            camVz += (kz * (lz - camLogZ) - 2f * (float)Math.Sqrt(kz) * camVz) * dt;
            camLogZ += camVz * dt;
            camVx += (kp * (camTx - camFx) - 2f * (float)Math.Sqrt(kp) * camVx) * dt; camFx += camVx * dt;
            camVy += (kp * (camTy - camFy) - 2f * (float)Math.Sqrt(kp) * camVy) * dt; camFy += camVy * dt;
            camZ = (float)Math.Exp(camLogZ);
            camFocusAmt += (focusWant - camFocusAmt) * Math.Min(1f, dt * 3.5f);
            float zf = Smooth(camFocusAmt);
            PointF p = FramePoint();
            float sway = LensAmount();
            camAx = W / 2f + (p.X - W / 2f) * zf + (float)Math.Sin(DateTime.Now.Ticks * 1.3e-7) * 1.2f * sway;
            camAy = H / 2f + (p.Y - H / 2f) * zf + (float)Math.Cos(DateTime.Now.Ticks * 1.7e-7) * 0.9f * sway;
            // back on the still overview: settle exactly, so it is copied without any scaling
            if (focusWant == 0f && Math.Abs(camLogZ) < 0.004f && Math.Abs(camVz) < 0.02f && Math.Abs(camFx * k0) < 0.6f && Math.Abs(camFy * k0) < 0.6f && camFocusAmt < 0.01f)
            {
                camLogZ = 0f; camVz = 0f; camZ = 1f; camFx = 0f; camFy = 0f; camVx = 0f; camVy = 0f; camFocusAmt = 0f;
                camAx = W / 2f; camAy = H / 2f;
                if (w.Cur == null && haveTiles) DisposeTiles();
            }
        }

        void AimWide() { camTz = 1f; camTx = 0f; camTy = 0f; focusWant = 0f; }

        // Put the camera on a place at a zoom. The satellite pictures of the place are painted first (one per
        // frame); the camera does not go in until they are all there.
        void AimTarget(float fx, float fy, float zoom)
        {
            if (!haveTiles || Math.Abs(tilesFx - fx) > 1f || Math.Abs(tilesFy - fy) > 1f)
            {
                if (haveTiles && camZ > 1.35f) { AimWide(); return; }
                DisposeTiles();
                tilesFx = fx; tilesFy = fy; haveTiles = true;
                foreach (float z in LevelZooms) bakeQueue.Add(z);
            }
            if (bakeQueue.Count > 0) { AimWide(); return; }
            camTz = zoom; camTx = fx; camTy = fy; focusWant = 1f;
        }

        // the director: a still overview; the camera zooms in on a threat as the Machine locks on, pulls out to watch
        // the assets cross the map (they can come from anywhere), zooms in again as the first one nears, and
        // stays on the threat until it is dealt with, then pulls back out
        void Direct()
        {
            Incident inc = w.Cur;
            if (inc == null) { AimWide(); return; }
            double el = (DateTime.UtcNow - inc.StageStart).TotalSeconds;
            float near = float.MaxValue;
            foreach (Car a in inc.Crew)
            {
                if (a.Arrived) { near = 0f; break; }
                float rem = inc.Stage >= 2 ? w.RemainingMetres(a) : (float)Math.Sqrt((a.X - inc.X) * (a.X - inc.X) + (a.Y - inc.Y) * (a.Y - inc.Y));
                near = Math.Min(near, rem);
            }
            if (near == float.MaxValue) near = 0f;
            if (inc.Stage == 0) AimTarget(inc.X, inc.Y, CloseZoom);
            else if (inc.Stage <= 2) { if (near < 700f) AimTarget(inc.X, inc.Y, CloseZoom); else AimWide(); }
            else if (inc.Stage == 3 || el < 1.6) AimTarget(inc.X, inc.Y, CloseZoom);
            else AimWide();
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
            GraphicsState st = g.Save();
            // the pictures are opaque, so they are copied rather than blended (blending big pictures is very slow)
            g.SmoothingMode = SmoothingMode.None; g.CompositingMode = CompositingMode.SourceCopy; g.CompositingQuality = CompositingQuality.HighSpeed;
            g.PixelOffsetMode = PixelOffsetMode.HighSpeed;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;   // the only scaling mode that is fast
            g.TranslateTransform(camAx + camZ * k0 * (l.Fx - camFx) - k * l.Ax, camAy - camZ * k0 * (l.Fy - camFy) - k * l.Ay);
            g.ScaleTransform(k, k);
            g.DrawImage(l.Bmp, new Rectangle(-l.PadX, -l.PadY, l.Bmp.Width, l.Bmp.Height));
            g.Restore(st);
        }

        // ------------------------------------------------------------------ drawing the watch

        public override void Draw(Graphics g)
        {
            g.CompositingMode = CompositingMode.SourceOver;
            DrawLand(g);
            float ms = Ms();
            float kk = camZ * k0;
            double now = (DateTime.UtcNow - f.Started).TotalSeconds;
            Incident inc = w.Cur;
            bool detail = kk > 0.35f;

            // power flowing along the lines
            g.SmoothingMode = SmoothingMode.None;
            using (SolidBrush flow = new SolidBrush(Color.FromArgb(255, 255, 235, 120)))
                foreach (Flow fl in w.Flows)
                {
                    Poly p = c.PowerLines[fl.Line];
                    float[] cum = w.LineLen[fl.Line];
                    int seg = 1;
                    while (seg < cum.Length - 1 && cum[seg] < fl.D) seg++;
                    float len = cum[seg] - cum[seg - 1];
                    float u = len < 0.01f ? 0f : (fl.D - cum[seg - 1]) / len;
                    PointF q = S(p.X[seg - 1] + (p.X[seg] - p.X[seg - 1]) * u, p.Y[seg - 1] + (p.Y[seg] - p.Y[seg - 1]) * u);
                    if (q.X < -5 || q.X > W + 5 || q.Y < -5 || q.Y > H + 5) continue;
                    g.FillRectangle(flow, q.X - 2f, q.Y - 2f, 4f, 4f);
                }

            // substations
            for (int i = 0; i < c.Substations.Count; i++)
            {
                Pt s = c.Substations[i];
                PointF p = S(s.X, s.Y);
                if (p.X < -20 || p.X > W + 20 || p.Y < -20 || p.Y > H + 20) continue;
                bool bad = inc != null && inc.SubjKind == 1 && inc.SubjIdx == i && inc.Stage < 4;
                float r = 4.5f * ms;
                using (SolidBrush b = new SolidBrush(bad ? Pal.Red : Color.FromArgb(255, 205, 70))) g.FillRectangle(b, p.X - r, p.Y - r, r * 2f, r * 2f);
                if (detail) using (SolidBrush b = new SolidBrush(Color.FromArgb(220, 255, 205, 70))) g.DrawString((s.Name.Length > 0 ? s.Name.ToUpperInvariant() + "  " : "") + (int)w.SubLoad[i] + "%", look.Tiny, b, p.X + r + 3f, p.Y - 7f);
            }

            // charge points: green free, cyan charging, red fault
            using (SolidBrush free = new SolidBrush(Pal.EvGreen))
            using (SolidBrush busy = new SolidBrush(Pal.Cyan))
            using (SolidBrush bad = new SolidBrush(Pal.Red))
            using (SolidBrush lab = new SolidBrush(Color.FromArgb(210, 160, 255, 200)))
            {
                float sz = Math.Max(4f, Math.Min(8f, kk * 9f)) * 1f;
                foreach (Station s in w.Stations)
                {
                    PointF p = S(s.C.X, s.C.Y);
                    if (p.X < -20 || p.X > W + 20 || p.Y < -20 || p.Y > H + 20) continue;
                    g.FillRectangle(s.Fault ? bad : s.Active.Count > 0 ? busy : free, p.X - sz / 2f, p.Y - sz / 2f, sz, sz);
                    if (detail) g.DrawString(s.Fault ? "FAULT" : s.Active.Count > 0 ? s.Active.Count + "/" + s.C.Cap + "  " + (int)s.Active[0].Kw + " KW" : s.C.Cap + " x " + (int)s.Kw + " KW", look.Tiny, lab, p.X + sz, p.Y - 7f);
                }
            }

            // the electric cars: green; cyan on their way to charge
            using (SolidBrush carB = new SolidBrush(Pal.EvGreen))
            using (SolidBrush goB = new SolidBrush(Pal.Cyan))
            using (Pen carP = new Pen(Pal.EvGreen, Math.Max(3.6f, 2.4f * kk)))
            using (Pen goP = new Pen(Pal.Cyan, Math.Max(3.6f, 2.4f * kk)))
                foreach (Car m in w.Cars)
                {
                    if (m.State == 2 || m.Van) continue;
                    float px = camAx + kk * (m.X - camFx), py = camAy - kk * (m.Y - camFy);
                    if (px < -5 || px > W + 5 || py < -5 || py > H + 5) continue;
                    if (detail)
                    {
                        float hl = Math.Max(3f, 3.2f * kk);
                        g.DrawLine(m.State == 1 ? goP : carP, px - m.Dx * hl, py + m.Dy * hl, px + m.Dx * hl, py - m.Dy * hl);
                    }
                    else g.FillRectangle(m.State == 1 ? goB : carB, px - 1.6f, py - 1.6f, 3.2f, 3.2f);
                }

            // the assets on patrol, all over the city
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush ab = new SolidBrush(Pal.Blue))
            using (Pen ae = new Pen(Color.FromArgb(230, 255, 255, 255), 1.2f))
            using (SolidBrush at = new SolidBrush(Color.FromArgb(230, 150, 200, 255)))
                foreach (Car m in w.Cars)
                {
                    if (!(m.Van)) continue;
                    if (inc != null && inc.Crew.Contains(m)) continue;
                    PointF p = S(m.X, m.Y);
                    if (p.X < -20 || p.X > W + 20 || p.Y < -20 || p.Y > H + 20) continue;
                    float d = 4.6f * ms;
                    PointF[] dia = { new PointF(p.X, p.Y - d), new PointF(p.X + d, p.Y), new PointF(p.X, p.Y + d), new PointF(p.X - d, p.Y) };
                    g.FillPolygon(ab, dia); g.DrawPolygon(ae, dia);
                    if (kk > 0.6f) g.DrawString("VAN " + m.Id, look.Tiny, at, p.X + d + 3f, p.Y - 7f);
                }
            // trains and trams
            Color[] trainCol = { Color.FromArgb(255, 245, 220), Color.FromArgb(255, 170, 140), Color.FromArgb(215, 185, 255), Color.FromArgb(255, 200, 120) };
            foreach (Train t in w.Trains)
            {
                PointF p = S(t.X, t.Y);
                if (p.X < -80 || p.X > W + 80 || p.Y < -80 || p.Y > H + 80) continue;
                float hl = Math.Max(7f, (t.Kind == 1 ? 18f : 45f) * kk);
                bool bad = t.Frozen;
                Color col = bad ? Pal.Red : trainCol[Math.Min(3, (int)t.Kind)];
                using (Pen glow = new Pen(Color.FromArgb(70, col), 7f)) g.DrawLine(glow, p.X - t.Dx * hl, p.Y + t.Dy * hl, p.X + t.Dx * hl, p.Y - t.Dy * hl);
                using (Pen body = new Pen(col, 3.4f)) g.DrawLine(body, p.X - t.Dx * hl, p.Y + t.Dy * hl, p.X + t.Dx * hl, p.Y - t.Dy * hl);
                if (detail) using (SolidBrush b = new SolidBrush(col)) g.DrawString(t.Id, look.Tiny, b, p.X + hl + 4f, p.Y - 7f);
            }

            // power plants
            DrawPlants(g, ms, detail);

            if (inc != null) DrawIncidentUnder(g, inc, now, ms);
            if (inc != null) foreach (Car a in inc.Crew) DrawCrew(g, a, inc, ms);

            DrawLens(g);
            if (inc != null) DrawIncidentCard(g, inc);
            DrawScale(g, kk);
            f.DrawLockBox(g);
            f.DrawFeed(g, w.Feed, "THE GRID  //  LIVE EVENTS", 36, H - 36 - (10 * 19 + 50), 760, 10);
            DrawStatus(g);
            f.DrawHud(g);
        }

        static Color SourceColor(string source)
        {
            switch (source)
            {
                case "hydro": return Pal.Cyan;
                case "nuclear": return Color.FromArgb(255, 240, 110);
                case "solar": return Color.FromArgb(255, 215, 60);
                case "wind": return Color.FromArgb(170, 255, 225);
                case "waste": case "biomass": case "biogas": return Pal.Orange;
                default: return Color.FromArgb(255, 120, 100);
            }
        }

        // plants in the view, and arrows at the edge for the big ones outside it
        void DrawPlants(Graphics g, float ms, bool detail)
        {
            List<RectangleF> taken = new List<RectangleF>();
            taken.Add(new RectangleF(30f, 30f, 580f, 230f));   // the lock message
            // the biggest plants outside the view get an arrow, the rest would only crowd the edge
            List<int> big = new List<int>();
            for (int i = 0; i < c.Plants.Count; i++) if (c.Plants[i].Outside && c.Plants[i].Mw >= 40f) big.Add(i);
            big.Sort(delegate (int a, int b) { return c.Plants[b].Mw.CompareTo(c.Plants[a].Mw); });
            if (big.Count > 8) big.RemoveRange(8, big.Count - 8);
            for (int i = 0; i < c.Plants.Count; i++)
            {
                Plant p = c.Plants[i];
                Color col = SourceColor(p.Source);
                string name = p.Name.Length > 0 ? p.Name.ToUpperInvariant() : p.Source.ToUpperInvariant() + " PLANT";
                string text = name + "  " + (int)w.PlantOut[i] + " MW";
                PointF q = S(p.X, p.Y);
                if (!p.Outside)
                {
                    if (q.X < -40 || q.X > W + 40 || q.Y < -40 || q.Y > H + 40) continue;
                    bool bad = w.Cur != null && w.Cur.SubjKind == 2 && w.Cur.SubjIdx == i && w.Cur.Stage < 4;
                    float r = 8f * ms;
                    using (SolidBrush glow = new SolidBrush(Color.FromArgb(50, bad ? Pal.Red : col))) g.FillEllipse(glow, q.X - r * 2f, q.Y - r * 2f, r * 4f, r * 4f);
                    using (Pen ring = new Pen(bad ? Pal.Red : col, 2f)) g.DrawEllipse(ring, q.X - r, q.Y - r, r * 2f, r * 2f);
                    using (SolidBrush b = new SolidBrush(bad ? Pal.Red : col)) { g.FillEllipse(b, q.X - 3f, q.Y - 3f, 6f, 6f); g.DrawString(text, look.Tiny, b, q.X + r + 4f, q.Y - 7f); }
                }
                else if (camZ < 1.3f && big.Contains(i))
                {
                    // an arrow at the edge of the screen towards it
                    float cx = W / 2f, cy = H / 2f, dx = q.X - cx, dy = q.Y - cy;
                    float sx = (W / 2f - 150f) / Math.Max(1f, Math.Abs(dx)), sy = (H / 2f - 170f) / Math.Max(1f, Math.Abs(dy));
                    float s = Math.Min(sx, sy);
                    PointF e = new PointF(cx + dx * s, cy + dy * s);
                    float ang = (float)Math.Atan2(dy, dx);
                    PointF[] tri = { new PointF(e.X + (float)Math.Cos(ang) * 12f, e.Y + (float)Math.Sin(ang) * 12f), new PointF(e.X + (float)Math.Cos(ang + 2.5) * 9f, e.Y + (float)Math.Sin(ang + 2.5) * 9f), new PointF(e.X + (float)Math.Cos(ang - 2.5) * 9f, e.Y + (float)Math.Sin(ang - 2.5) * 9f) };
                    string far = name + "  " + (int)w.PlantOut[i] + " MW  " + (int)(p.Dist / 1000f) + " KM";
                    SizeF ts = g.MeasureString(far, look.Tiny);
                    float tx = e.X < cx ? e.X + 16f : e.X - 16f - ts.Width, ty = e.Y - 7f;
                    RectangleF box = new RectangleF(tx - 2f, ty - 2f, ts.Width + 4f, 18f);
                    bool clash = false;
                    foreach (RectangleF o in taken) if (o.IntersectsWith(box)) { clash = true; break; }
                    if (clash) continue;
                    taken.Add(box);
                    using (SolidBrush b = new SolidBrush(col))
                    {
                        g.FillPolygon(b, tri);
                        g.DrawString(far, look.Tiny, b, tx, ty);
                    }
                }
            }
        }

        static void Brackets(Graphics g, Color col, float x, float y, float h)
        {
            float k = Math.Max(4f, h * 0.45f);
            using (Pen p = new Pen(col, 1.6f))
            {
                g.DrawLines(p, new[] { new PointF(x - h, y - h + k), new PointF(x - h, y - h), new PointF(x - h + k, y - h) });
                g.DrawLines(p, new[] { new PointF(x + h - k, y - h), new PointF(x + h, y - h), new PointF(x + h, y - h + k) });
                g.DrawLines(p, new[] { new PointF(x - h, y + h - k), new PointF(x - h, y + h), new PointF(x - h + k, y + h) });
                g.DrawLines(p, new[] { new PointF(x + h - k, y + h), new PointF(x + h, y + h), new PointF(x + h, y + h - k) });
            }
        }

        void DrawCrew(Graphics g, Car a, Incident inc, float ms)
        {
            Color col = Pal.Blue;
            PointF p = S(a.X, a.Y);
            // the way still to go
            if (a.Path != null && !a.Arrived)
            {
                List<PointF> pts = new List<PointF>();
                pts.Add(p);
                pts.Add(S(w.G.NX[a.B], w.G.NY[a.B]));
                for (int i = a.PathI + 1; i < a.Path.Count; i++) pts.Add(S(w.G.NX[a.Path[i]], w.G.NY[a.Path[i]]));
                if (pts.Count >= 2) using (Pen route = new Pen(Color.FromArgb(200, col), 2.4f)) g.DrawLines(route, pts.ToArray());
            }
            else if (a.Arrived)
            {
                PointF t = S(inc.X, inc.Y);
                using (Pen dash = new Pen(Color.FromArgb(150, col), 1.2f)) { dash.DashStyle = DashStyle.Dot; g.DrawLine(dash, p, t); }
            }
            if (p.X < -80 || p.X > W + 80 || p.Y < -80 || p.Y > H + 80) return;
            float d = 7f * ms;
            using (SolidBrush glow = new SolidBrush(Color.FromArgb(60, col))) g.FillEllipse(glow, p.X - d * 1.85f, p.Y - d * 1.85f, d * 3.7f, d * 3.7f);
            PointF[] diamond = { new PointF(p.X, p.Y - d), new PointF(p.X + d, p.Y), new PointF(p.X, p.Y + d), new PointF(p.X - d, p.Y) };
            using (SolidBrush fill = new SolidBrush(col)) g.FillPolygon(fill, diamond);
            using (Pen edge = new Pen(Color.White, 1.5f)) g.DrawPolygon(edge, diamond);
            string label = "VAN " + a.Id + (a.Arrived ? "  ON SITE" : "  ETA " + w.Eta(a));
            SizeF ls = g.MeasureString(label, look.Tiny);
            using (SolidBrush strip = new SolidBrush(Color.FromArgb(160, 0, 0, 0))) g.FillRectangle(strip, p.X + d + 4f, p.Y - 8f, ls.Width - 2f, 15f);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(240, 170, 210, 255))) g.DrawString(label, look.Tiny, b, p.X + d + 5f, p.Y - 8f);
        }

        // rings round a new fault, the crew being weighed up, the repair, the all clear
        void DrawIncidentUnder(Graphics g, Incident inc, double t, float ms)
        {
            PointF c0 = S(inc.X, inc.Y);
            double el = (DateTime.UtcNow - inc.StageStart).TotalSeconds;
            if (inc.Stage == 0)
            {
                for (int k = 0; k < 3; k++)
                {
                    float fr = (float)((el * 80.0 + k * 45.0) % 135.0);
                    float r = fr * ms;
                    using (Pen p = new Pen(Color.FromArgb((int)(180 * (1.0 - fr / 135.0)), Pal.Red), 2f)) g.DrawEllipse(p, c0.X - r, c0.Y - r, r * 2f, r * 2f);
                }
                float len = (float)Math.Min(1.0, el / 0.8) * 90f * ms;
                using (Pen cross = new Pen(Color.FromArgb(170, Pal.Red), 1f))
                {
                    g.DrawLine(cross, c0.X - len, c0.Y, c0.X + len, c0.Y);
                    g.DrawLine(cross, c0.X, c0.Y - len, c0.X, c0.Y + len);
                }
            }
            else if (inc.Stage == 1)
            {
                float a = 24f * ms;
                using (Pen p = new Pen(Color.FromArgb(200, Pal.Amber), 2f))
                {
                    g.DrawArc(p, c0.X - a, c0.Y - a, a * 2f, a * 2f, (float)(t * 200 % 360), 90f);
                    g.DrawArc(p, c0.X - a, c0.Y - a, a * 2f, a * 2f, (float)(t * 200 % 360) + 180f, 90f);
                }
                using (Pen dash = new Pen(Color.FromArgb(140, Pal.Blue), 1.2f))
                using (SolidBrush tb = new SolidBrush(Color.FromArgb(220, 170, 210, 255)))
                {
                    dash.DashStyle = DashStyle.Dot;
                    foreach (Car m in inc.Crew)
                    {
                        PointF pc = S(m.X, m.Y);
                        float dx = m.X - inc.X, dy = m.Y - inc.Y;
                        g.DrawLine(dash, c0, pc);
                        g.DrawString(((int)Math.Sqrt(dx * dx + dy * dy)) + " M", look.Tiny, tb, (c0.X + pc.X) / 2f + 4f, (c0.Y + pc.Y) / 2f - 14f);
                    }
                }
            }
            else if (inc.Stage == 3)
            {
                float r = (52f - 44f * inc.Pct) * ms;
                using (Pen p = new Pen(Color.FromArgb(210, Pal.Blue), 2f))
                {
                    g.DrawEllipse(p, c0.X - r, c0.Y - r, r * 2f, r * 2f);
                    g.DrawEllipse(p, c0.X - r * 0.6f, c0.Y - r * 0.6f, r * 1.2f, r * 1.2f);
                }
                using (Pen cross = new Pen(Color.FromArgb(220, Color.White), 1.5f))
                {
                    float o = r + 8f;
                    g.DrawLine(cross, c0.X - o, c0.Y, c0.X - o + 10f, c0.Y); g.DrawLine(cross, c0.X + o, c0.Y, c0.X + o - 10f, c0.Y);
                    g.DrawLine(cross, c0.X, c0.Y - o, c0.X, c0.Y - o + 10f); g.DrawLine(cross, c0.X, c0.Y + o, c0.X, c0.Y + o - 10f);
                }
            }
            else if (inc.Stage == 4)
            {
                float r = (float)(el * 40.0) * ms;
                using (Pen p = new Pen(Color.FromArgb((int)Math.Max(0, 220 - el * 50), Pal.Green), 2f)) g.DrawEllipse(p, c0.X - r, c0.Y - r, r * 2f, r * 2f);
            }
            if (inc.Stage < 4) Brackets(g, inc.Stage == 3 ? Pal.Blue : Pal.Red, c0.X, c0.Y, (13f + (float)(2.0 * Math.Sin(t * 6))) * ms);
        }

        static Color StageColor(int stage) { return stage == 0 ? Pal.Red : stage == 1 ? Pal.Amber : stage < 4 ? Pal.Blue : Pal.Green; }

        static string Clip(string s, int n) { return s.Length <= n ? s : s.Substring(0, n - 1) + "."; }

        // a card by the fault: what it is, where, the impact and how the repair is going
        void DrawIncidentCard(Graphics g, Incident inc)
        {
            PointF sp = S(inc.X, inc.Y);
            Color sc = StageColor(inc.Stage);
            float cw = 420f, ch = 150f;
            bool leftSide = sp.X > W * 0.55f;
            float x = leftSide ? sp.X - 40f - cw : sp.X + 40f, y = sp.Y - ch / 2f - 24f;
            x = Math.Max(8f, Math.Min(W - cw - 8f, x));
            y = Math.Max(108f, Math.Min(H - ch - 8f, y));
            RectangleF r = new RectangleF(x, y, cw, ch);

            string status;
            if (inc.Stage == 2)
            {
                status = "CREW EN ROUTE   FIRST ON SCENE IN " + w.FirstEta(inc);
            }
            else if (inc.Stage == 3) status = Grid.StageText[3] + " " + (int)(inc.Pct * 100) + "%";
            else status = Grid.StageText[inc.Stage] + (inc.Stage == 4 && inc.Remote ? " REMOTELY" : "");
            double el = (DateTime.UtcNow - inc.StageStart).TotalSeconds;
            float overall;
            if (inc.Stage == 0) overall = (float)(0.15 * Math.Min(1.0, el / Grid.StageSecs[0]));
            else if (inc.Stage == 1) overall = 0.15f + (float)(0.15 * Math.Min(1.0, el / Grid.StageSecs[1]));
            else if (inc.Stage == 2)
            {
                float prog = 0f; int n = 0;
                foreach (Car a in inc.Crew) { float rem = w.RemainingMetres(a); prog += a.Arrived ? 1f : (float)Math.Max(0.0, 1.0 - rem / 800.0); n++; }
                overall = 0.3f + 0.3f * (n == 0 ? 0f : prog / n);
            }
            else if (inc.Stage == 3) overall = 0.6f + 0.35f * inc.Pct;
            else overall = 1f;

            using (Pen lead = new Pen(Color.FromArgb(150, sc), 1f)) g.DrawLine(lead, sp.X, sp.Y, leftSide ? r.Right : r.X, r.Y + r.Height / 2f);
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(205, 0, 0, 0))) g.FillRectangle(bg, r);
            using (Pen edge = new Pen(Color.FromArgb(220, sc), 1.5f)) g.DrawRectangle(edge, r.X, r.Y, r.Width, r.Height);
            using (SolidBrush head = new SolidBrush(Pal.Red)) g.DrawString("FAULT  " + inc.Label, look.Tiny, head, r.X + 10f, r.Y + 7f);
            using (SolidBrush b = new SolidBrush(Pal.Pale))
            {
                g.DrawString(inc.Kind, look.Tiny, b, r.X + 10f, r.Y + 25f);
                g.DrawString(inc.Place, look.Tiny, b, r.X + 10f, r.Y + 41f);
                g.DrawString(inc.Impact, look.Tiny, b, r.X + 10f, r.Y + 57f);
            }
            using (SolidBrush st = new SolidBrush(sc))
            {
                g.DrawString(status, look.Tiny, st, r.X + 10f, r.Y + 74f);
                if (inc.Stage == 2 && inc.AttemptNo < inc.Attempts.Count && inc.Attempts[inc.AttemptNo].State == 1)
                {
                    Attempt at = inc.Attempts[inc.AttemptNo];
                    int pct = (int)Math.Min(99.0, (DateTime.UtcNow - at.Start).TotalSeconds / at.Secs * 100.0);
                    using (SolidBrush ab = new SolidBrush(Pal.Amber)) g.DrawString(Clip("TRYING: " + at.Text, 52) + "  " + pct + "%", look.Tiny, ab, r.X + 10f, r.Y + 92f);
                }
                if (inc.AttemptNo > 0)
                {
                    Attempt lp = inc.Attempts[inc.AttemptNo - 1];
                    using (SolidBrush mb = new SolidBrush(lp.State == 3 ? Pal.Green : Pal.Muted)) g.DrawString(Clip((lp.State == 3 ? "WORKED: " : "NO EFFECT: ") + lp.Text, 58), look.Tiny, mb, r.X + 10f, r.Y + 108f);
                }
                g.FillRectangle(st, r.X + 10f, r.Bottom - 14f, (r.Width - 20f) * Math.Max(0.02f, Math.Min(1f, overall)), 5f);
            }
            using (Pen track = new Pen(Color.FromArgb(120, sc), 1f)) g.DrawRectangle(track, r.X + 10f, r.Bottom - 14f, r.Width - 20f, 5f);
        }

        // viewfinder corners and a readout of where the satellite is looking
        void DrawLens(Graphics g)
        {
            float zf = LensAmount();
            if (zf <= 0.02f) return;
            Color pale = Pal.Pale;
            float inset = 26f + (1f - zf) * 50f, len = 54f;
            using (Pen vf = new Pen(Color.FromArgb((int)(200 * zf), pale), 2f))
            {
                g.DrawLines(vf, new[] { new PointF(inset, inset + len), new PointF(inset, inset), new PointF(inset + len, inset) });
                g.DrawLines(vf, new[] { new PointF(W - inset - len, inset), new PointF(W - inset, inset), new PointF(W - inset, inset + len) });
                g.DrawLines(vf, new[] { new PointF(inset, H - inset - len), new PointF(inset, H - inset), new PointF(inset + len, H - inset) });
                g.DrawLines(vf, new[] { new PointF(W - inset - len, H - inset), new PointF(W - inset, H - inset), new PointF(W - inset, H - inset - len) });
            }
            if (zf < 0.6f) return;
            float zr = Smooth((zf - 0.6f) / 0.4f);
            double lat = c.Lat(camFy), lon = c.Lon(camFx);
            double metres = 1.0 / (k0 * camZ);
            CultureInfo ci = CultureInfo.InvariantCulture;
            string[] rd = {
                "SATELLITE FEED  //  LIVE",
                Math.Abs(lat).ToString("00.0000", ci) + (lat < 0 ? " S   " : " N   ") + Math.Abs(lon).ToString("000.0000", ci) + (lon < 0 ? " W" : " E"),
                "GROUND " + metres.ToString("0.0", ci) + " M/PX   ZOOM " + camZ.ToString("0.0", ci) + "X"
            };
            float rw = 0f;
            foreach (string r in rd) rw = Math.Max(rw, g.MeasureString(r, look.Tiny).Width);
            float rx = Math.Max(40f, Math.Min(W - rw - 52f, camAx - rw / 2f)), ry = camAy + 84f;
            using (SolidBrush strip = new SolidBrush(Color.FromArgb((int)(170 * zr), 0, 0, 0))) g.FillRectangle(strip, rx - 8f, ry - 4f, rw + 16f, rd.Length * 16f + 8f);
            using (SolidBrush tb = new SolidBrush(Color.FromArgb((int)(240 * zr), pale)))
                for (int i = 0; i < rd.Length; i++) g.DrawString(rd[i], look.Tiny, tb, rx, ry + i * 16f);
        }

        // how far apart things are
        void DrawScale(Graphics g, float kk)
        {
            float[] nice = { 20f, 50f, 100f, 200f, 500f, 1000f, 2000f, 5000f };
            float m = nice[nice.Length - 1];
            foreach (float n in nice) if (n * kk >= 90f) { m = n; break; }
            float px = m * kk;
            float x = W - 470f, y = H - 36f - 160f;
            using (Pen p = new Pen(Color.FromArgb(190, Pal.Pale), 1.5f))
            {
                g.DrawLine(p, x, y, x + px, y);
                g.DrawLine(p, x, y - 4f, x, y + 4f);
                g.DrawLine(p, x + px, y - 4f, x + px, y + 4f);
            }
            using (SolidBrush b = new SolidBrush(Color.FromArgb(190, Pal.Pale))) g.DrawString(m >= 1000f ? (m / 1000f) + " KM" : m + " M", look.Tiny, b, x, y - 18f);
        }

        // the state of the whole system, bottom right
        void DrawStatus(Graphics g)
        {
            CultureInfo ci = CultureInfo.InvariantCulture;
            int total = w.Stations.Length, taken = 0, faulty = 0;
            foreach (Station s in w.Stations) { if (s.Active.Count > 0) taken++; if (s.Fault) faulty++; }
            int active = w.Cur != null ? 1 : 0;
            string[] l = {
                "THE GRID  //  LIVE  //  " + c.Name.ToUpperInvariant(),
                "GENERATION " + ((int)w.GenMw).ToString("N0", ci) + " MW    LOAD " + ((int)w.LoadMw).ToString("N0", ci) + " MW",
                "EVS ON ROAD " + w.EvsOnRoad.ToString("N0", ci) + "   CHARGING " + w.ChargingNow + "   TRAINS " + w.TrainsRunning,
                "CHARGE POINTS " + total + "   IN USE " + taken + "   FAULTS " + faulty,
                "SESSIONS TODAY " + w.SessionsToday.ToString("N0", ci) + "    RESOLVED " + w.Resolved
            };
            float bw = 0f;
            foreach (string s in l) bw = Math.Max(bw, g.MeasureString(s, look.Tiny).Width);
            bw += 24f;
            float bh = 20f + l.Length * 17f;
            float x = W - bw - 36f, y = H - bh - 36f;
            using (SolidBrush strip = new SolidBrush(Color.FromArgb(190, 0, 0, 0))) g.FillRectangle(strip, x, y, bw, bh);
            using (Pen edge = new Pen(Color.FromArgb(150, Pal.Pale), 1f)) g.DrawRectangle(edge, x, y, bw, bh);
            Color[] cols = { Pal.Pale, Pal.Cyan, Pal.EvGreen, active > 0 || faulty > 0 ? Pal.Red : Pal.Pale, Pal.Yellow };
            for (int i = 0; i < l.Length; i++)
                using (SolidBrush b = new SolidBrush(cols[i])) g.DrawString(l[i], look.Tiny, b, x + 12f, y + 8f + i * 17f);
        }
    }
}
