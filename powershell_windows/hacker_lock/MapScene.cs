// Display 1: the city. A still overview of the whole view while the Machine watches; when a threat comes up
// the camera zooms in on it like a satellite so you only see that part of the map, you watch the assets
// being dispatched to it, and then it pulls back out. The map is painted into pictures (once for the
// overview, once at each closer scale when a threat comes up) and copied to the screen, because drawing
// all those buildings and streets on every frame would be far too slow.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;

namespace HackerLock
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
        readonly Watch w;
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
        readonly List<float[]> bakeQueue = new List<float[]>();   // pictures to paint: zoom, centre x, centre y, padding
        float tilesFx, tilesFy;
        bool haveTiles;
        readonly float[] LevelZooms;   // the pictures painted round a threat; the camera ends on the last
        readonly float CloseZoom, FollowZoom;
        readonly float[] FollowZooms;
        float bakePad = 0.15f;
        static readonly Color Bg = Color.FromArgb(3, 8, 13);

        public MapScene(SaverForm form, Watch watch)
        {
            f = form; w = watch; c = w.City; look = form.Look; W = form.W; H = form.H;
            k0 = Math.Max(W / (2f * c.HalfW), H / (2f * c.HalfH));
            // close in until the ground is about a metre a pixel, however big the overview is
            CloseZoom = Math.Max(1.8f, Math.Min(4.5f, 0.9f / k0));
            LevelZooms = new float[] { 1f + (CloseZoom - 1f) * 0.45f, CloseZoom };
            FollowZoom = Math.Max(CloseZoom, Math.Min(14f, 2.4f / k0));   // right in on a person: about 0.4 m a pixel
            FollowZooms = new float[] { 1f + (FollowZoom - 1f) * 0.45f, FollowZoom };
            baseLevel = Bake(0f, 0f, 1f, W / 2f, H / 2f, 0.2f);
            camAx = W / 2f; camAy = H / 2f;
        }

        // let go of the pictures when the city is left
        public void Dispose()
        {
            DisposeTiles();
            if (baseLevel != null) { baseLevel.Bmp.Dispose(); baseLevel = null; }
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

            // buildings: each one carries a device
            Color[] fills = { Color.FromArgb(38, 58, 78), Color.FromArgb(72, 64, 40), Color.FromArgb(64, 46, 74), Color.FromArgb(28, 40, 54) };
            Color[] dots = { Color.FromArgb(70, 215, 185), Color.FromArgb(235, 195, 85), Color.FromArgb(195, 120, 235), Color.FromArgb(0, 0, 0, 0) };
            bool outline = kk > 0.3f;
            using (Pen edge = new Pen(Color.FromArgb(96, 126, 156), 1f))
            {
                SolidBrush[] bf = new SolidBrush[4];
                for (int i = 0; i < 4; i++) bf[i] = new SolidBrush(fills[i]);
                foreach (Poly p in c.Buildings)
                {
                    if (!Hit(p, x0, y0, x1, y1) || p.X.Length < 3) continue;
                    PointF[] pts = Pts(p, fx, fy, ax, ay, kk);
                    g.FillPolygon(bf[p.Kind], pts);
                    if (outline) g.DrawPolygon(edge, pts);
                }
                foreach (SolidBrush b in bf) b.Dispose();
            }
            float ds = Math.Max(1.6f, Math.Min(3.4f, kk * 5f));
            SolidBrush[] db = new SolidBrush[3];
            for (int i = 0; i < 3; i++) db[i] = new SolidBrush(dots[i]);
            foreach (Poly p in c.Buildings)
            {
                if (p.Kind > 2 || p.Cx < x0 || p.Cx > x1 || p.Cy < y0 || p.Cy > y1) continue;
                g.FillRectangle(db[p.Kind], ax + kk * (p.Cx - fx) - ds / 2f, ay - kk * (p.Cy - fy) - ds / 2f, ds, ds);
            }
            foreach (SolidBrush b in db) b.Dispose();

            // railways
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (Pen rail = new Pen(Color.FromArgb(150, 160, 176), Math.Max(1.3f, 3f * kk)))
            using (Pen tram = new Pen(Color.FromArgb(110, 120, 140), Math.Max(1f, 1.8f * kk)))
            {
                rail.DashPattern = new float[] { 4f, 2f }; tram.DashPattern = new float[] { 3f, 2f };
                foreach (Poly p in c.Rails) if (Hit(p, x0, y0, x1, y1) && p.X.Length >= 2) g.DrawLines(p.Kind == 1 ? tram : rail, Pts(p, fx, fy, ax, ay, kk));
            }

            // streets: the small ones first so the big ones lie on top
            float[] widthM = { 14f, 10f, 8f, 7f, 5.5f, 3.5f, 1.6f };
            float[] minPx = { 1.9f, 1.6f, 1.4f, 1.2f, 1.0f, 0.8f, 0.6f };
            Color[] roadCol = { Color.FromArgb(240, 246, 252), Color.FromArgb(214, 226, 238), Color.FromArgb(184, 200, 216), Color.FromArgb(156, 174, 194), Color.FromArgb(126, 146, 168), Color.FromArgb(92, 112, 132), Color.FromArgb(70, 90, 108) };
            for (int cls = 6; cls >= 0; cls--)
                using (Pen pen = new Pen(roadCol[cls], Math.Max(minPx[cls], widthM[cls] * kk)))
                {
                    pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
                    foreach (Poly p in c.Roads) if (p.Kind == cls && Hit(p, x0, y0, x1, y1) && p.X.Length >= 2) g.DrawLines(pen, Pts(p, fx, fy, ax, ay, kk));
                }

            // CCTV cameras
            using (Pen cam = new Pen(Color.FromArgb(230, 150, 60), 1.5f))
                foreach (Cam cm in w.Cams)
                {
                    if (cm.X < x0 || cm.X > x1 || cm.Y < y0 || cm.Y > y1) continue;
                    float sx = ax + kk * (cm.X - fx), sy = ay - kk * (cm.Y - fy);
                    g.DrawPolygon(cam, new[] { new PointF(sx, sy - 4f), new PointF(sx + 4f, sy), new PointF(sx, sy + 4f), new PointF(sx - 4f, sy) });
                }

            // names of the places
            foreach (Place pl in c.Places)
            {
                if (pl.X < x0 || pl.X > x1 || pl.Y < y0 || pl.Y > y1) continue;
                if (pl.Kind == 3 && kk < 0.3f) continue;
                string name = pl.Kind <= 1 ? Spaced(pl.Name.ToUpperInvariant()) : pl.Name.ToUpperInvariant();
                Font font = pl.Kind <= 1 ? look.Small : look.Tiny;
                SizeF sz = g.MeasureString(name, font);
                float sx = ax + kk * (pl.X - fx), sy = ay - kk * (pl.Y - fy);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(pl.Kind <= 1 ? 200 : 150, 190, 208, 228)))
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
                if (w.Cur == null && w.Sub == null && haveTiles) DisposeTiles();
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
                bakePad = 0.15f;
                tilesFx = fx; tilesFy = fy; haveTiles = true;
                foreach (float z in LevelZooms) bakeQueue.Add(new float[] { z, fx, fy, 0.15f });
            }
            if (bakeQueue.Count > 0) { AimWide(); return; }
            camTz = zoom; camTx = fx; camTy = fy; focusWant = 1f;
        }

        // the director: a still overview; the camera zooms in on a threat as the Machine locks on, pulls out to watch
        // the assets cross the map (they can come from anywhere), zooms in again as the first one nears, and
        // stays on the threat until it is dealt with, then pulls back out
        void Direct()
        {
            if (w.Sub != null) { AimFollow(w.Sub); return; }
            Incident inc = w.Cur;
            if (inc == null) { AimWide(); return; }
            double el = (DateTime.UtcNow - inc.StageStart).TotalSeconds;
            float near = float.MaxValue;
            foreach (Mover a in inc.Agents)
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

        // follow one person. The camera keeps changing how close it is: right in on them, a street or two, or the
        // whole neighbourhood with the assets coming in. The satellite pictures are painted ahead of the camera,
        // and it only goes to a new distance once the picture for it is there.
        Follow zoomFor;
        float curFz, wantFz;
        DateTime nextZoomPick;
        readonly Random zr = new Random(Guid.NewGuid().GetHashCode());

        bool HasTile(float z, float fx, float fy, float margin)
        {
            PointF fp = FramePoint();
            foreach (Level l in tiles)
            {
                if (Math.Abs(l.Z - z) > 0.01f) continue;
                if (SlackAt(l, fx, fy, z, fp.X, fp.Y, fp.X, fp.Y) > margin) return true;
            }
            return false;
        }

        void AimFollow(Follow s)
        {
            DateTime now = DateTime.UtcNow;
            float[] fzs = { FollowZoom, FollowZoom * 0.5f, Math.Max(1.25f, FollowZoom * 0.2f) };
            if (s != zoomFor)
            {
                zoomFor = s; curFz = wantFz = fzs[0];
                nextZoomPick = now.AddSeconds(5 + zr.NextDouble() * 6);
            }
            if (now >= nextZoomPick)
            {
                // pick how close to be next: more distant shots while the assets are coming in
                double r = zr.NextDouble();
                bool chase = s.Dispatched && s.Stage == 3;
                int idx = chase ? (r < 0.3 ? 0 : r < 0.65 ? 1 : 2) : (r < 0.55 ? 0 : r < 0.9 ? 1 : 2);
                wantFz = fzs[idx];
                nextZoomPick = now.AddSeconds(4 + zr.NextDouble() * 9);
            }
            // where to look: on them, or between them and the assets when pulled back
            float fx = s.X, fy = s.Y;
            if (wantFz < fzs[0] * 0.9f && s.Assets.Count > 0)
            {
                float sx = 0f, sy = 0f; int n = 0;
                foreach (Asset a in s.Assets)
                {
                    float dx = a.R.X - s.X, dy = a.R.Y - s.Y;
                    if (dx * dx + dy * dy < 700f * 700f) { sx += a.R.X; sy += a.R.Y; n++; }
                }
                if (n > 0) { fx = s.X * 0.6f + sx / n * 0.4f; fy = s.Y * 0.6f + sy / n * 0.4f; }
            }
            float ahead = Math.Min(s.Speed, 20f) * 3.5f;
            float lx = fx + s.Dx * ahead, ly = fy + s.Dy * ahead;
            bool covWant = HasTile(wantFz, lx, ly, 90f), hereWant = HasTile(wantFz, fx, fy, 0f);
            bool covCur = HasTile(curFz, lx, ly, 90f), hereCur = HasTile(curFz, fx, fy, 0f);
            if (bakeQueue.Count == 0)
            {
                haveTiles = true;
                if (tiles.Count == 0) bakeQueue.Add(new float[] { 1f + (curFz - 1f) * 0.45f, lx, ly, 0.3f });
                if (!covCur) bakeQueue.Add(new float[] { curFz, lx, ly, 0.3f });
                else if (!covWant && wantFz != curFz) bakeQueue.Add(new float[] { wantFz, lx, ly, 0.3f });
            }
            if (covWant && hereWant) curFz = wantFz;
            if (!(hereCur || hereWant) && camZ < 1.35f) { AimWide(); return; }   // the first pictures are not painted yet
            camTz = curFz; camTx = fx; camTy = fy; focusWant = 1f;
        }

        // true when the camera is back on the still overview
        public bool IsWide { get { return camFocusAmt < 0.03f && camZ < 1.02f; } }

        void DisposeTiles()
        {
            foreach (Level l in tiles) l.Bmp.Dispose();
            tiles.Clear(); bakeQueue.Clear(); haveTiles = false; curLevel = null;
        }

        void StepBake()
        {
            if (bakeQueue.Count == 0) return;
            float[] q = bakeQueue[0];
            bakeQueue.RemoveAt(0);
            PointF p = FramePoint();
            tiles.Add(Bake(q[1], q[2], q[0], p.X, p.Y, q[3]));
            // keep only the last few pictures
            while (tiles.Count > 7)
            {
                int victim = tiles[0] == curLevel ? 1 : 0;
                tiles[victim].Bmp.Dispose(); tiles.RemoveAt(victim);
            }
        }

        // how far inside the picture's edge the screen is (negative: the picture's edge would show)
        float Slack(Level l) { return SlackAt(l, camFx, camFy, camZ, camAx, camAy, l.Ax, l.Ay); }

        // the same for a camera that is somewhere else
        float SlackAt(Level l, float fx, float fy, float z, float ax, float ay, float lax, float lay)
        {
            float k = z / l.Z;
            float dx = ax + z * k0 * (l.Fx - fx) - k * l.Ax, dy = ay - z * k0 * (l.Fy - fy) - k * l.Ay;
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

            // devices pinging
            g.SmoothingMode = SmoothingMode.AntiAlias;
            DateTime utc = DateTime.UtcNow;
            Color[] tone = { Color.FromArgb(70, 215, 185), Color.FromArgb(255, 240, 170), Color.FromArgb(110, 255, 195) };
            foreach (Ring r in w.Rings)
            {
                double age = (utc - r.Start).TotalSeconds;
                if (age < 0 || age > 1.5) continue;
                PointF p = S(r.X, r.Y);
                if (p.X < -30 || p.X > W + 30 || p.Y < -30 || p.Y > H + 30) continue;
                float rad = (3f + (float)age * 9f) * ms;
                using (Pen pen = new Pen(Color.FromArgb((int)(170 * (1.0 - age / 1.5)), tone[r.Tone]), 1.2f))
                    g.DrawEllipse(pen, p.X - rad, p.Y - rad, rad * 2f, rad * 2f);
            }

            // the cars and people
            g.SmoothingMode = SmoothingMode.None;
            using (SolidBrush carB = new SolidBrush(Color.FromArgb(255, 255, 240, 170)))
            using (SolidBrush pedB = new SolidBrush(Color.FromArgb(240, 100, 255, 185)))
            using (Pen carP = new Pen(Color.FromArgb(255, 255, 240, 170), Math.Max(3.6f, 2.4f * kk)))
            {
                bool detail = kk > 0.35f;
                foreach (Mover m in w.Cars)
                {
                    if (m.Cat != 0) continue;
                    float px = camAx + kk * (m.X + m.Dy * 1.8f - camFx), py = camAy - kk * (m.Y - m.Dx * 1.8f - camFy);   // each car keeps to its own lane
                    if (px < -5 || px > W + 5 || py < -5 || py > H + 5) continue;
                    if (detail)
                    {
                        float hl = Math.Max(3f, 3.2f * kk);
                        g.DrawLine(carP, px - m.Dx * hl, py + m.Dy * hl, px + m.Dx * hl, py - m.Dy * hl);
                    }
                    else g.FillRectangle(carB, px - 1.6f, py - 1.6f, 3.2f, 3.2f);
                }
                float ps = Math.Max(2f, Math.Min(3.6f, kk * 3.5f));
                foreach (Mover m in w.Peds)
                {
                    if (m.Cat != 0) continue;
                    float px = camAx + kk * (m.X - camFx), py = camAy - kk * (m.Y - camFy);
                    if (px < -5 || px > W + 5 || py < -5 || py > H + 5) continue;
                    g.FillRectangle(pedB, px - ps / 2f, py - ps / 2f, ps, ps);
                }
            }

            DrawEye(g, now, ms);
            if (w.Sub != null) { DrawSignals(g, now, ms); DrawProfiles(g, w.Sub, now); DrawFollow(g, w.Sub, ms, now); }

            // the assets on patrol, all over the city
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush ab = new SolidBrush(Pal.Blue))
            using (Pen ae = new Pen(Color.FromArgb(230, 255, 255, 255), 1.2f))
            using (SolidBrush at = new SolidBrush(Color.FromArgb(230, 150, 200, 255)))
                foreach (Mover m in w.Cars)
                {
                    if (!(m.Cat == 3)) continue;
                    if (inc != null && inc.Agents.Contains(m)) continue;
                    PointF p = S(m.X, m.Y);
                    if (p.X < -20 || p.X > W + 20 || p.Y < -20 || p.Y > H + 20) continue;
                    float d = 4.6f * ms;
                    PointF[] dia = { new PointF(p.X, p.Y - d), new PointF(p.X + d, p.Y), new PointF(p.X, p.Y + d), new PointF(p.X - d, p.Y) };
                    g.FillPolygon(ab, dia); g.DrawPolygon(ae, dia);
                    if (kk > 0.6f) g.DrawString("ASSET " + m.Id, look.Tiny, at, p.X + d + 3f, p.Y - 7f);
                }
            if (inc != null) DrawIncidentUnder(g, inc, now, ms);

            // marked, threatened and assigned devices
            foreach (Mark mk in w.Marks) DrawSubject(g, mk.Kind, mk.Idx, ms, now);
            if (inc != null) DrawSubject(g, inc.SubjKind, inc.SubjIdx, ms, now);
            if (inc != null) foreach (Mover a in inc.Agents) DrawAgent(g, a, inc, ms);

            DrawLens(g);
            if (inc != null) DrawIncidentCard(g, inc);
            if (w.Sub != null) DrawDossier(g, w.Sub);
            DrawScale(g, kk);
            f.DrawLockBox(g);
            if (w.Sub != null) f.DrawFeed(g, w.Sub.Term, "ROOT@MACHINE  //  TERMINAL", 36, H - 36 - (10 * 19 + 50), 760, 10);
            else f.DrawFeed(g, w.Feed, "THE MACHINE  //  SURVEILLANCE FEED", 36, H - 36 - (10 * 19 + 50), 760, 10);
            if (w.Sub != null) DrawHacks(g, w.Sub);
            DrawStatus(g);
            f.DrawHud(g);
        }

        // God's eye: cameras lighting up as the Machine sweeps them or sees a number, and the trail of everyone that matters
        void DrawEye(Graphics g, double now, float ms)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            DateTime utc = DateTime.UtcNow;
            foreach (Cam cm in w.Cams)
            {
                double age = (utc - cm.Flash).TotalSeconds;
                if (age < 0 || age > 1.5) continue;
                PointF p = S(cm.X, cm.Y);
                if (p.X < -60 || p.X > W + 60 || p.Y < -60 || p.Y > H + 60) continue;
                float fade = (float)(1.0 - age / 1.5);
                if (cm.FlashKind == 0)
                {
                    float r = (5f + (float)age * 26f) * ms;
                    using (Pen pen = new Pen(Color.FromArgb((int)(190 * fade), 120, 230, 255), 1.5f)) g.DrawEllipse(pen, p.X - r, p.Y - r, r * 2f, r * 2f);
                    using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(230 * fade), 150, 235, 255))) g.FillRectangle(b, p.X - 3f, p.Y - 3f, 6f, 6f);
                }
                else
                {
                    PointF t = S(cm.TX, cm.TY);
                    using (Pen pen = new Pen(Color.FromArgb((int)(230 * fade), Pal.Yellow), 1.6f)) { pen.DashStyle = DashStyle.Dash; g.DrawLine(pen, p, t); }
                    float r = (8f + (float)age * 12f) * ms;
                    using (Pen pen = new Pen(Color.FromArgb((int)(230 * fade), Pal.Yellow), 2f)) g.DrawEllipse(pen, p.X - r, p.Y - r, r * 2f, r * 2f);
                    using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(240 * fade), Pal.Yellow))) g.DrawString("CAM " + cm.Id.ToString("00"), look.Tiny, b, p.X + r + 3f, p.Y - 7f);
                }
            }
            // trails: where the numbers that matter have been
            foreach (Mark mk in w.Marks)
            {
                if (mk.Kind == 0) continue;
                bool tracked = utc < mk.TrackUntil;
                DrawTrail(g, w.TrailOf(mk.Kind, mk.Idx), tracked ? Color.FromArgb(210, 255, 255, 255) : Color.FromArgb(130, Pal.Yellow), tracked ? 2.4f : 1.5f);
                if (tracked)
                {
                    float x, y; w.PosOf(mk.Kind, mk.Idx, out x, out y);
                    PointF p = S(x, y);
                    if (p.X > -50 && p.X < W + 50 && p.Y > -50 && p.Y < H + 50)
                        using (SolidBrush b = new SolidBrush(Color.White)) g.DrawString("TRACKING " + w.LabelOf(mk.Kind, mk.Idx) + "  " + (int)(mk.TrackUntil - utc).TotalSeconds + "S", look.Tiny, b, p.X + 14f, p.Y + 10f);
                }
            }
            if (w.Cur != null && w.Cur.SubjKind != 0) DrawTrail(g, w.TrailOf(w.Cur.SubjKind, w.Cur.SubjIdx), Color.FromArgb(220, Pal.Red), 2.2f);

            // the search in progress
            SearchOp op = w.Search;
            if (op != null && w.Cur == null)
            {
                float bw = 520f, bx = 660f, by = 36f;
                using (SolidBrush bg = new SolidBrush(Color.FromArgb(190, 0, 0, 0))) g.FillRectangle(bg, bx, by, bw, 74f);
                using (Pen edge = new Pen(Color.FromArgb(170, 120, 230, 255), 1f)) g.DrawRectangle(edge, bx, by, bw, 74f);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(150, 235, 255)))
                {
                    g.DrawString("LOCATING  " + op.Label, look.Mid, b, bx + 14f, by + 8f);
                    g.DrawString("SCANNING CAMERAS  " + Math.Min(op.Step, op.Order.Count) + " / " + op.Order.Count, look.Tiny, b, bx + 14f, by + 38f);
                    g.FillRectangle(b, bx + 14f, by + 58f, (bw - 28f) * Math.Min(1f, (float)op.Step / Math.Max(1, op.Order.Count)), 5f);
                }
            }
        }

        void DrawTrail(Graphics g, List<float[]> pts, Color col, float width)
        {
            if (pts.Count < 2) return;
            PointF[] sp = new PointF[pts.Count];
            for (int i = 0; i < sp.Length; i++) sp[i] = S(pts[i][0], pts[i][1]);
            bool any = false;
            foreach (PointF p in sp) if (p.X > -80 && p.X < W + 80 && p.Y > -80 && p.Y < H + 80) { any = true; break; }
            if (!any) return;
            using (Pen pen = new Pen(col, width)) { pen.LineJoin = LineJoin.Round; g.DrawLines(pen, sp); }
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

        // a relevant number, a threat, an asset: coloured brackets and its number
        void DrawSubject(Graphics g, int kind, int idx, float ms, double now)
        {
            int cat = w.CatOf(kind, idx);
            if (cat == 0) return;
            float x, y;
            w.PosOf(kind, idx, out x, out y);
            PointF p = S(x, y);
            if (p.X < -40 || p.X > W + 40 || p.Y < -40 || p.Y > H + 40) return;
            Color col = Pal.Class[cat];
            if (kind == 0)
            {
                Poly b = c.Buildings[w.HouseB[idx]];
                PointF[] pts = new PointF[b.X.Length];
                for (int i = 0; i < pts.Length; i++) pts[i] = S(b.X[i], b.Y[i]);
                using (SolidBrush fill = new SolidBrush(Color.FromArgb(120, col))) g.FillPolygon(fill, pts);
            }
            float r = (cat == 2 ? 4.8f : 3.6f) * ms;
            using (SolidBrush br = new SolidBrush(col)) g.FillEllipse(br, p.X - r, p.Y - r, r * 2f, r * 2f);
            float h = (cat == 2 ? 13f + (float)(2.0 * Math.Sin(now * 6 + idx)) : 9f) * ms;
            Brackets(g, col, p.X, p.Y, h);
            using (SolidBrush br = new SolidBrush(col)) g.DrawString(w.IdOf(kind, idx).ToString(), look.Tiny, br, p.X + h + 3f, p.Y - 7f);
        }

        void DrawAgent(Graphics g, Mover a, Incident inc, float ms)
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
                if (pts.Count >= 2)
                {
                    using (Pen route = new Pen(Color.FromArgb(200, col), 2.4f)) g.DrawLines(route, pts.ToArray());
                }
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
            string label = "ASSET " + a.Id + (a.Arrived ? "  ON SITE" : "  ETA " + w.Eta(a));
            SizeF ls = g.MeasureString(label, look.Tiny);
            using (SolidBrush strip = new SolidBrush(Color.FromArgb(160, 0, 0, 0))) g.FillRectangle(strip, p.X + d + 4f, p.Y - 8f, ls.Width - 2f, 15f);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(240, 170, 210, 255))) g.DrawString(label, look.Tiny, b, p.X + d + 5f, p.Y - 8f);
        }

        // rings round a new threat, the Machine weighing up the assets, the net closing in, the all clear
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
                // the assets being weighed up, with how far each one is
                using (Pen dash = new Pen(Color.FromArgb(140, Pal.Blue), 1.2f))
                using (SolidBrush tb = new SolidBrush(Color.FromArgb(220, 170, 210, 255)))
                {
                    dash.DashStyle = DashStyle.Dot;
                    foreach (Mover m in inc.Agents)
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
        }

        static Color StageColor(int stage) { return stage == 0 ? Pal.Red : stage == 1 ? Pal.Amber : stage < 4 ? Pal.Blue : Pal.Green; }

        static string Clip(string s, int n) { return s.Length <= n ? s : s.Substring(0, n - 1) + "."; }

        // a card by the threat: what it is, where, how sure the Machine is and how the response is going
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
                status = "ASSETS EN ROUTE   FIRST ON SCENE IN " + w.FirstEta(inc);
            }
            else if (inc.Stage == 3) status = Watch.StageText[3] + " " + (int)(inc.Pct * 100) + "%";
            else status = Watch.StageText[inc.Stage] + (inc.Stage == 4 && inc.Remote ? " REMOTELY" : "");
            double el = (DateTime.UtcNow - inc.StageStart).TotalSeconds;
            float overall;
            if (inc.Stage == 0) overall = (float)(0.15 * Math.Min(1.0, el / Watch.StageSecs[0]));
            else if (inc.Stage == 1) overall = 0.15f + (float)(0.15 * Math.Min(1.0, el / Watch.StageSecs[1]));
            else if (inc.Stage == 2)
            {
                float prog = 0f; int n = 0;
                foreach (Mover a in inc.Agents) { float rem = w.RemainingMetres(a); prog += a.Arrived ? 1f : (float)Math.Max(0.0, 1.0 - rem / 800.0); n++; }
                overall = 0.3f + 0.3f * (n == 0 ? 0f : prog / n);
            }
            else if (inc.Stage == 3) overall = 0.6f + 0.35f * inc.Pct;
            else overall = 1f;

            using (Pen lead = new Pen(Color.FromArgb(150, sc), 1f)) g.DrawLine(lead, sp.X, sp.Y, leftSide ? r.Right : r.X, r.Y + r.Height / 2f);
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(205, 0, 0, 0))) g.FillRectangle(bg, r);
            using (Pen edge = new Pen(Color.FromArgb(220, sc), 1.5f)) g.DrawRectangle(edge, r.X, r.Y, r.Width, r.Height);
            using (SolidBrush head = new SolidBrush(Pal.Red)) g.DrawString("THREAT " + inc.Label, look.Tiny, head, r.X + 10f, r.Y + 7f);
            using (SolidBrush pri = new SolidBrush(Color.FromArgb(220, Pal.Red)))
            {
                SizeF ps = g.MeasureString("PRIORITY HIGH", look.Tiny);
                g.DrawString("PRIORITY HIGH", look.Tiny, pri, r.Right - ps.Width - 10f, r.Y + 7f);
            }
            using (SolidBrush b = new SolidBrush(Pal.Pale))
            {
                g.DrawString(inc.Kind, look.Tiny, b, r.X + 10f, r.Y + 25f);
                g.DrawString(inc.Place, look.Tiny, b, r.X + 10f, r.Y + 41f);
                g.DrawString("CONFIDENCE " + inc.Conf.ToString("0.0", CultureInfo.InvariantCulture) + "%", look.Tiny, b, r.X + 10f, r.Y + 57f);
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

        // the person being followed: their trail, the way they are going, and a lock on them
        void DrawFollow(Graphics g, Follow s, float ms, double now)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            double el = (DateTime.UtcNow - s.Started).TotalSeconds;
            // where they are going next
            List<float[]> ahead = s.Ahead();
            if (ahead.Count > 1)
            {
                PointF[] pts = new PointF[ahead.Count];
                for (int i = 0; i < pts.Length; i++) pts[i] = S(ahead[i][0], ahead[i][1]);
                using (Pen pen = new Pen(Color.FromArgb(150, 120, 230, 255), 1.6f)) { pen.DashStyle = DashStyle.Dash; g.DrawLines(pen, pts); }
            }
            DrawTrail(g, s.Trail, Color.FromArgb(230, Pal.Yellow), 2.4f);
            // their parked car
            if (!(s.InCar || s.Stage == 3))
            {
                float pdx = s.Stage >= 4 ? s.ParkDx : 1f, pdy = s.Stage >= 4 ? s.ParkDy : 0f;
                PointF cp = S(s.Stage >= 4 ? s.ParkX : s.CarX, s.Stage >= 4 ? s.ParkY : s.CarY);
                float hl2 = Math.Max(5f, 3.6f * camZ * k0);
                using (Pen cp2 = new Pen(Color.FromArgb(235, Pal.Yellow), Math.Max(4.5f, 2.8f * camZ * k0))) g.DrawLine(cp2, cp.X - pdx * hl2, cp.Y + pdy * hl2, cp.X + pdx * hl2, cp.Y - pdy * hl2);
                using (SolidBrush pb = new SolidBrush(Color.FromArgb(230, Pal.Yellow))) g.DrawString("VEHICLE  " + s.Plate, look.Tiny, pb, cp.X + 12f, cp.Y + 6f);
            }
            if (s.Stage >= 1)
            {
                PointF d = S(s.DestX, s.DestY);
                float dd = 6f * ms;
                using (Pen pen = new Pen(Color.FromArgb(220, 120, 230, 255), 1.6f)) g.DrawRectangle(pen, d.X - dd, d.Y - dd, dd * 2f, dd * 2f);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(230, 150, 235, 255))) g.DrawString("DESTINATION  " + s.DestName, look.Tiny, b, d.X + dd + 4f, d.Y - 7f);
            }
            PointF p = S(s.X, s.Y);
            float lockR = el < 2.5 ? (float)(90.0 - 76.0 * Smooth((float)(el / 2.5))) : 14f;
            float pulse = 1f + 0.12f * (float)Math.Sin(now * 6.0);
            float h = lockR * ms * pulse;
            Color col = Color.White;
            Brackets(g, s.Hidden ? Color.FromArgb(160, Pal.Yellow) : col, p.X, p.Y, h);
            if (!s.Hidden)
            {
                using (SolidBrush b = new SolidBrush(col))
                {
                    if (s.InCar || s.Stage == 3)
                    {
                        float hl = Math.Max(5f, 3.6f * camZ * k0);
                        float lx = p.X + kk0() * s.Dy * 1.8f, ly = p.Y + kk0() * s.Dx * 1.8f;
                        using (Pen cp = new Pen(col, Math.Max(4.5f, 2.8f * camZ * k0))) g.DrawLine(cp, lx - s.Dx * hl, ly + s.Dy * hl, lx + s.Dx * hl, ly - s.Dy * hl);
                    }
                    else g.FillEllipse(b, p.X - 4.5f * ms, p.Y - 4.5f * ms, 9f * ms, 9f * ms);
                }
            }
            // the hold point, where the road is going to be blocked
            if (s.Dispatched && s.Stage == 3)
            {
                PointF hp = S(s.HoldX, s.HoldY);
                float hr = (12f + 5f * (float)Math.Sin(now * 7.0)) * ms;
                using (Pen hpn = new Pen(Color.FromArgb(230, Pal.Red), 2f)) { g.DrawEllipse(hpn, hp.X - hr, hp.Y - hr, hr * 2f, hr * 2f); g.DrawLine(hpn, hp.X - hr, hp.Y - hr, hp.X + hr, hp.Y + hr); g.DrawLine(hpn, hp.X - hr, hp.Y + hr, hp.X + hr, hp.Y - hr); }
                using (SolidBrush hb = new SolidBrush(Pal.Red)) g.DrawString("INTERCEPT POINT", look.Tiny, hb, hp.X + hr + 4f, hp.Y - 7f);
            }
            DrawAssets(g, s, ms, now);
            DrawProfileCard(g, s, p.X + h + 14f, p.Y - 70f, true, s.Name, s.Age, s.Job, s.Income, s.Label + "   " + s.Status);
        }

        // the people and cars around them, profiled like in ctOS
        void DrawProfiles(Graphics g, Follow s, double now)
        {
            if (kk0() < 1.2f) return;
            // the nearest few
            List<Mover> near = new List<Mover>();
            for (int pass = 0; pass < 2; pass++)
            {
                Mover[] arr = pass == 0 ? w.Peds : w.Cars;
                foreach (Mover m in arr)
                {
                    if (m.Cat != 0) continue;
                    float dx = m.X - s.X, dy = m.Y - s.Y;
                    if (dx * dx + dy * dy > 90f * 90f) continue;
                    PointF q = S(m.X, m.Y);
                    if (q.X < 60 || q.X > W - 260 || q.Y < 90 || q.Y > H - 110) continue;
                    near.Add(m);
                }
            }
            near.Sort(delegate (Mover a, Mover b) { return ((a.X - s.X) * (a.X - s.X) + (a.Y - s.Y) * (a.Y - s.Y)).CompareTo((b.X - s.X) * (b.X - s.X) + (b.Y - s.Y) * (b.Y - s.Y)); });
            int n = 0;
            List<RectangleF> used = new List<RectangleF>();
            foreach (Mover m in near)
            {
                if (n >= 4) break;
                PointF q = S(m.X, m.Y);
                RectangleF r = new RectangleF(q.X + 14f, q.Y - 46f, 168f, 46f);
                bool clash = false;
                foreach (RectangleF u in used) if (u.IntersectsWith(r)) clash = true;
                PointF sp = S(s.X, s.Y);
                if (new RectangleF(sp.X - 40f, sp.Y - 90f, 300f, 140f).IntersectsWith(r)) clash = true;
                if (clash) continue;
                used.Add(r); n++;
                DrawProfileCard(g, s, r.X, r.Y, false, Names.Of(m.Id), Names.AgeOf(m.Id), Names.JobOf(m.Id), Names.IncomeOf(m.Id), m.Kind == 1 ? "DRIVER" : "PEDESTRIAN");
                using (Pen lp = new Pen(Color.FromArgb(140, 170, 215, 255), 1f)) g.DrawLine(lp, q.X, q.Y, r.X, r.Y + r.Height);
            }
        }

        // a ctOS style card: name, age, job, income
        void DrawProfileCard(Graphics g, Follow s, float x, float y, bool main, string name, int age, string job, int income, string tag)
        {
            float cw = main ? 250f : 168f, ch = main ? 70f : 46f;
            Color edge = main ? Pal.Yellow : Color.FromArgb(190, 150, 205, 255);
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(main ? 225 : 175, 4, 10, 22))) g.FillRectangle(bg, x, y, cw, ch);
            using (Pen ep = new Pen(edge, main ? 1.8f : 1f)) g.DrawRectangle(ep, x, y, cw, ch);
            using (SolidBrush bar = new SolidBrush(edge)) g.FillRectangle(bar, x, y, 3f, ch);
            Font f1 = look.Tiny;
            using (SolidBrush wb = new SolidBrush(Color.White))
            using (SolidBrush mb = new SolidBrush(main ? Pal.Pale : Color.FromArgb(200, 190, 215, 245)))
            {
                g.DrawString(name, f1, wb, x + 9f, y + 4f);
                g.DrawString("AGE " + age + "   " + job, f1, mb, x + 9f, y + 4f + 15f);
                if (main)
                {
                    g.DrawString("INCOME  CHF " + income.ToString("N0", CultureInfo.InvariantCulture) + " / MO", f1, mb, x + 9f, y + 4f + 30f);
                    using (SolidBrush yb = new SolidBrush(Pal.Yellow)) g.DrawString(tag.Length > 38 ? tag.Substring(0, 38) : tag, f1, yb, x + 9f, y + 4f + 46f);
                }
                else g.DrawString(tag + "   CHF " + income.ToString("N0", CultureInfo.InvariantCulture), f1, mb, x + 9f, y + 4f + 29f);
            }
        }

        // the assets: cars sent after the subject, with their routes, and arrows at the edge for the ones off screen
        void DrawAssets(Graphics g, Follow s, float ms, double now)
        {
            bool flash = ((long)(now * 5.0)) % 2 == 0;
            foreach (Asset a in s.Assets)
            {
                List<float[]> route = a.R.Ahead();
                if (route.Count > 1 && !a.OnScene)
                {
                    PointF[] pts = new PointF[route.Count];
                    for (int i = 0; i < pts.Length; i++) pts[i] = S(route[i][0], route[i][1]);
                    using (Pen rp = new Pen(Color.FromArgb(150, Pal.Blue), 1.6f)) { rp.DashStyle = DashStyle.Dash; g.DrawLines(rp, pts); }
                }
                PointF p = S(a.R.X + a.R.Dy * 1.8f, a.R.Y - a.R.Dx * 1.8f);
                string label = a.Label + "  " + s.AssetStatus(a);
                bool on = p.X > 30 && p.X < W - 30 && p.Y > 30 && p.Y < H - 30;
                if (on)
                {
                    float hl = Math.Max(5f, 3.6f * kk0());
                    Color body = flash ? Pal.Blue : Pal.Red;
                    using (Pen cp = new Pen(Color.FromArgb(255, 255, 255, 255), Math.Max(6f, 3.4f * kk0()))) g.DrawLine(cp, p.X - a.R.Dx * hl, p.Y + a.R.Dy * hl, p.X + a.R.Dx * hl, p.Y - a.R.Dy * hl);
                    using (Pen cp2 = new Pen(body, Math.Max(3.4f, 2.0f * kk0()))) g.DrawLine(cp2, p.X - a.R.Dx * hl, p.Y + a.R.Dy * hl, p.X + a.R.Dx * hl, p.Y - a.R.Dy * hl);
                    float sr = (16f + 4f * (float)Math.Sin(now * 9.0)) * ms;
                    using (Pen sp = new Pen(Color.FromArgb(120, body), 1.5f)) g.DrawEllipse(sp, p.X - sr, p.Y - sr, sr * 2f, sr * 2f);
                    using (SolidBrush lb = new SolidBrush(Color.FromArgb(240, 170, 210, 255))) g.DrawString(label, look.Tiny, lb, p.X + sr + 3f, p.Y - 7f);
                }
                else
                {
                    // off screen: an arrow at the edge pointing to it
                    float cx0 = W / 2f, cy0 = H / 2f, dx = p.X - cx0, dy = p.Y - cy0;
                    float sc = Math.Min((W / 2f - 60f) / Math.Max(1f, Math.Abs(dx)), (H / 2f - 60f) / Math.Max(1f, Math.Abs(dy)));
                    PointF e = new PointF(cx0 + dx * sc, cy0 + dy * sc);
                    float ang = (float)Math.Atan2(dy, dx);
                    PointF[] tri = { new PointF(e.X + (float)Math.Cos(ang) * 14f, e.Y + (float)Math.Sin(ang) * 14f), new PointF(e.X + (float)Math.Cos(ang + 2.5) * 12f, e.Y + (float)Math.Sin(ang + 2.5) * 12f), new PointF(e.X + (float)Math.Cos(ang - 2.5) * 12f, e.Y + (float)Math.Sin(ang - 2.5) * 12f) };
                    using (SolidBrush tb = new SolidBrush(Pal.Blue)) g.FillPolygon(tb, tri);
                    float tx = Math.Max(10f, Math.Min(W - 260f, e.X - 120f)), ty = Math.Max(10f, Math.Min(H - 30f, e.Y - 8f + (dy < 0 ? 18f : -22f)));
                    using (SolidBrush lb = new SolidBrush(Color.FromArgb(230, 170, 210, 255))) g.DrawString(label, look.Tiny, lb, tx, ty);
                }
            }
        }

        // traffic lights: each junction with signals shows its two directions, and the ones the Machine has taken over
        void DrawSignals(Graphics g, double now, float ms)
        {
            if (kk0() < 0.45f) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color[] col = { Color.FromArgb(255, 80, 255, 120), Color.FromArgb(255, 255, 200, 60), Color.FromArgb(255, 255, 70, 70) };
            float r = Math.Max(2.2f, 1.3f * kk0());
            foreach (int n in w.SignalList)
            {
                PointF q = S(w.G.NX[n], w.G.NY[n]);
                if (q.X < -20 || q.X > W + 20 || q.Y < -20 || q.Y > H + 20) continue;
                float off = Math.Max(6f, 3.4f * kk0());
                int s0 = w.SignalState(n, 0), s1 = w.SignalState(n, 1);
                using (SolidBrush b0 = new SolidBrush(col[s0])) { g.FillEllipse(b0, q.X - off - r, q.Y - r, r * 2f, r * 2f); g.FillEllipse(b0, q.X + off - r, q.Y - r, r * 2f, r * 2f); }
                using (SolidBrush b1 = new SolidBrush(col[s1])) { g.FillEllipse(b1, q.X - r, q.Y - off - r, r * 2f, r * 2f); g.FillEllipse(b1, q.X - r, q.Y + off - r, r * 2f, r * 2f); }
                if (w.IsHacked(n))
                {
                    float hr = off + 7f + 2f * (float)Math.Sin(now * 6.0);
                    using (Pen hp = new Pen(Color.FromArgb(230, 60, 220, 255), 1.8f)) g.DrawEllipse(hp, q.X - hr, q.Y - hr, hr * 2f, hr * 2f);
                }
            }
        }


        float kk0() { return camZ * k0; }

        // the systems the Machine is breaking into and holds, and the banner when one falls
        void DrawHacks(Graphics g, Follow s)
        {
            DateTime now = DateTime.UtcNow;
            float x = W - 440f, y = 120f, bw = 404f;
            int n = Math.Min(s.Hacks.Count, 7);
            float bh = 34f + n * 36f;
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(205, 0, 0, 0))) g.FillRectangle(bg, x, y, bw, bh);
            using (Pen edge = new Pen(Color.FromArgb(200, Pal.Green), 1.5f)) g.DrawRectangle(edge, x, y, bw, bh);
            using (SolidBrush hb = new SolidBrush(Pal.Green)) g.DrawString("SYSTEMS UNDER MY CONTROL", look.Tiny, hb, x + 12f, y + 9f);
            for (int i = 0; i < n; i++)
            {
                Hack h = s.Hacks[s.Hacks.Count - n + i];
                float ry = y + 34f + i * 36f;
                bool owned = h.State == 2;
                Color col = owned ? Pal.Green : (now < h.RetryUntil ? Pal.Red : Pal.Amber);
                using (SolidBrush b = new SolidBrush(col))
                {
                    g.DrawString(h.Name, look.Tiny, b, x + 12f, ry);
                    string st = owned ? "OWNED" : now < h.RetryUntil ? "DENIED, RETRYING" : "BREAKING IN " + (int)(h.Pct(now) * 100f) + "%";
                    SizeF sz = g.MeasureString(st, look.Tiny);
                    g.DrawString(st, look.Tiny, b, x + bw - sz.Width - 12f, ry);
                    g.FillRectangle(b, x + 12f, ry + 20f, (bw - 24f) * (owned ? 1f : Math.Max(0.02f, h.Pct(now))), 4f);
                }
            }
            double age = (now - s.BannerAt).TotalSeconds;
            if (age >= 0 && age < 2.4)
            {
                float a = age < 0.25 ? (float)(age / 0.25) : age > 1.8 ? (float)((2.4 - age) / 0.6) : 1f;
                SizeF sz = g.MeasureString(s.Banner, look.Mid);
                float bx = W / 2f - sz.Width / 2f + 120f, by = 140f;
                using (SolidBrush bg = new SolidBrush(Color.FromArgb(Math.Max(0, Math.Min(255, (int)(200 * a))), 0, 20, 0))) g.FillRectangle(bg, bx - 24f, by - 10f, sz.Width + 48f, sz.Height + 20f);
                using (Pen edge = new Pen(Color.FromArgb(Math.Max(0, Math.Min(255, (int)(255 * a))), 90, 255, 130), 2f)) g.DrawRectangle(edge, bx - 24f, by - 10f, sz.Width + 48f, sz.Height + 20f);
                using (SolidBrush tb = new SolidBrush(Color.FromArgb(Math.Max(0, Math.Min(255, (int)(255 * a))), 120, 255, 150))) g.DrawString(s.Banner, look.Mid, tb, bx, by);
            }
        }

        // what the Machine knows about them, and what they have just done
        void DrawDossier(Graphics g, Follow s)
        {
            float x = 36f, y = 270f, bw = 560f;
            int rows = Math.Min(s.Log.Count, 10);
            float bh = 150f + rows * 17f;
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(205, 0, 0, 0))) g.FillRectangle(bg, x, y, bw, bh);
            using (Pen edge = new Pen(Color.FromArgb(220, Pal.Yellow), 1.5f)) g.DrawRectangle(edge, x, y, bw, bh);
            using (SolidBrush hb = new SolidBrush(Pal.Yellow)) g.DrawString("TRACKING  " + s.Label, look.Small, hb, x + 12f, y + 8f);
            using (SolidBrush b = new SolidBrush(Pal.Pale))
            {
                g.DrawString(s.Name + "     AGE " + s.Age + "     " + s.Job, look.Tiny, b, x + 12f, y + 36f);
                g.DrawString("HOME  " + (s.HomeStreet.Length > 0 ? s.HomeStreet + ", " : "") + c.Name.ToUpperInvariant(), look.Tiny, b, x + 12f, y + 54f);
                g.DrawString("ID " + s.Number + "   VEHICLE " + s.Plate + "   CAMERAS " + s.Seen, look.Tiny, b, x + 12f, y + 72f);
            }
            using (SolidBrush st = new SolidBrush(s.Stage >= 3 ? Pal.Amber : Pal.Green)) g.DrawString("NOW  " + s.Status + (s.Dispatched && s.Stage == 3 ? "   FIRST ASSET " + s.FirstAssetEta() : ""), look.Tiny, st, x + 12f, y + 94f);
            using (SolidBrush mb = new SolidBrush(Pal.Muted)) g.DrawString("ACTIVITY", look.Tiny, mb, x + 12f, y + 118f);
            g.SetClip(new RectangleF(x, y, bw, bh));
            for (int i = 0; i < rows; i++)
            {
                string line = s.Log[s.Log.Count - rows + i];
                using (SolidBrush lb = new SolidBrush(i == rows - 1 ? Pal.Yellow : Pal.Pale)) g.DrawString(line, look.Tiny, lb, x + 12f, y + 136f + i * 17f);
            }
            g.ResetClip();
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
            int active = w.Cur != null ? 1 : 0, deployed = w.Cur != null ? w.Cur.Agents.Count : 0;
            string[] l = {
                "THE MACHINE  //  ACTIVE  //  " + c.Name.ToUpperInvariant(),
                "SUBJECTS ANALYZED " + w.Analyzed.ToString("N0", ci),
                "HOMES " + w.HouseB.Length.ToString("N0", ci) + "   VEHICLES " + w.Cars.Length + "   PHONES " + w.Peds.Length,
                "FOLLOWING " + (w.Sub != null ? w.Sub.Label : "NO ONE") + "    CAMERAS " + w.Cams.Count,
                "PEOPLE FOLLOWED TODAY " + w.Followed
            };
            float bw = 0f;
            foreach (string s in l) bw = Math.Max(bw, g.MeasureString(s, look.Tiny).Width);
            bw += 24f;
            float bh = 20f + l.Length * 17f;
            float x = W - bw - 36f, y = H - bh - 36f;
            using (SolidBrush strip = new SolidBrush(Color.FromArgb(190, 0, 0, 0))) g.FillRectangle(strip, x, y, bw, bh);
            using (Pen edge = new Pen(Color.FromArgb(150, Pal.Pale), 1f)) g.DrawRectangle(edge, x, y, bw, bh);
            Color[] cols = { Pal.Pale, Pal.Pale, Pal.Blue, active > 0 ? Pal.Red : Pal.Pale, Pal.Yellow };
            for (int i = 0; i < l.Length; i++)
                using (SolidBrush b = new SolidBrush(cols[i])) g.DrawString(l[i], look.Tiny, b, x + 12f, y + 8f + i * 17f);
        }
    }
}
