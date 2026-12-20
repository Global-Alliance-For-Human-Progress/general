// Display 1: the whole world, God's eye. A still map of the planet with every city lit by its devices, traffic
// arcing between cities, the numbers that matter moving around, the search for one number across the world's
// cameras. When a threat comes up anywhere the camera dives on it like a satellite, assets are flown in from
// wherever they are stationed, and then it pulls back out. A threat in the home town goes all the way down to
// street level (MapScene).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;

namespace HackerLock
{
    class WorldScene : Scene
    {
        readonly SaverForm f;
        readonly Globe g;
        readonly WorldData W;
        readonly Look look;
        readonly MapScene home;
        readonly int Wd, Ht;
        readonly float k0, cy0;

        float camLogZ, camVz, camFx, camFy, camVx, camVy, camAx, camAy, camZ = 1f, camTz = 1f, camTx, camTy, camFocusAmt, focusWant;
        DateTime camLast, flashStart = DateTime.MinValue;
        bool camReady, wasLocal;
        Level baseLevel, curLevel;
        readonly List<Level> tiles = new List<Level>();
        readonly List<float> bakeQueue = new List<float>();
        float tilesFx, tilesFy;
        bool haveTiles;
        static readonly float[] LevelZooms = { 4f, 20f };
        const float RegionZoom = 20f;
        static readonly Color Bg = Color.FromArgb(2, 6, 12);

        public WorldScene(SaverForm form)
        {
            f = form; g = form.Globe; W = g.W; look = form.Look; Wd = form.W; Ht = form.H;
            home = new MapScene(form);
            k0 = Wd / 40075017f;
            cy0 = (Merc.Y(78) + Merc.Y(-57)) / 2f;
            camFy = camTy = cy0;
            baseLevel = Bake(0f, cy0, 1f, Wd / 2f, Ht / 2f, 0.1f);
            camAx = Wd / 2f; camAy = Ht / 2f;
        }

        // ------------------------------------------------------------------ painting the map into a picture

        static bool Hit(WPiece p, float x0, float y0, float x1, float y1) { return p.MaxX >= x0 && p.MinX <= x1 && p.MaxY >= y0 && p.MinY <= y1; }

        PointF[] Pts(WPiece p, float fx, float fy, float ax, float ay, float kk)
        {
            PointF[] r = new PointF[p.X.Length];
            for (int i = 0; i < r.Length; i++) r[i] = new PointF(ax + kk * (p.X[i] - fx), ay - kk * (p.Y[i] - fy));
            return r;
        }

        Level Bake(float fx, float fy, float z, float ax, float ay, float padFrac)
        {
            int padX = (int)(Wd * padFrac), padY = (int)(Ht * padFrac);
            Bitmap bmp = new Bitmap(Wd + 2 * padX, Ht + 2 * padY, PixelFormat.Format32bppPArgb);
            float kk = z * k0;
            float x0 = fx + (-padX - ax) / kk, x1 = fx + (Wd + padX - ax) / kk;
            float y1 = fy + (ay + padY) / kk, y0 = fy - (Ht + padY - ay) / kk;
            using (Graphics gr = Graphics.FromImage(bmp))
            {
                gr.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                gr.Clear(Bg);
                gr.TranslateTransform(padX, padY);
                Paint(gr, fx, fy, ax, ay, kk, z, x0, y0, x1, y1);
                if (z > 1.3f) Vignette(gr, padX, padY);
            }
            Level l = new Level();
            l.Bmp = bmp; l.Fx = fx; l.Fy = fy; l.Z = z; l.Ax = ax; l.Ay = ay; l.PadX = padX; l.PadY = padY;
            return l;
        }

        void Paint(Graphics gr, float fx, float fy, float ax, float ay, float kk, float z, float x0, float y0, float x1, float y1)
        {
            gr.SmoothingMode = SmoothingMode.AntiAlias;
            // lines of latitude and longitude
            double[] steps = { 30, 10, 5, 2, 1, 0.5 };
            double gs = 0.5;
            foreach (double s in steps) if (s * 111320.0 * kk >= 110.0) { gs = s; break; }
            using (Pen grid = new Pen(Color.FromArgb(22, 120, 170, 220), 1f))
            using (SolidBrush lab = new SolidBrush(Color.FromArgb(80, 140, 180, 220)))
            {
                for (double lon = Math.Ceiling(Merc.Lon(x0) / gs) * gs; lon < Merc.Lon(x1); lon += gs)
                {
                    float sx = ax + kk * (Merc.X(lon) - fx);
                    gr.DrawLine(grid, sx, 0f, sx, Ht + 2000f);
                    gr.DrawLine(grid, sx, -2000f, sx, 0f);
                    gr.DrawString(Math.Abs(lon).ToString("0.#", CultureInfo.InvariantCulture) + (lon < 0 ? "W" : "E"), look.Tiny, lab, sx + 3f, 2f);
                }
                for (double lat = Math.Ceiling(Merc.Lat(y0) / gs) * gs; lat < Merc.Lat(y1) && lat < 84; lat += gs)
                {
                    float sy = ay - kk * (Merc.Y(lat) - fy);
                    gr.DrawLine(grid, -2000f, sy, Wd + 2000f, sy);
                    gr.DrawString(Math.Abs(lat).ToString("0.#", CultureInfo.InvariantCulture) + (lat < 0 ? "S" : "N"), look.Tiny, lab, 4f, sy - 14f);
                }
            }

            // the land
            Color[] land = { Color.FromArgb(18, 30, 42), Color.FromArgb(20, 33, 44), Color.FromArgb(16, 28, 40), Color.FromArgb(21, 31, 42), Color.FromArgb(17, 31, 43) };
            SolidBrush[] lb = new SolidBrush[land.Length];
            for (int i = 0; i < lb.Length; i++) lb[i] = new SolidBrush(land[i]);
            using (Pen border = new Pen(Color.FromArgb(120, 100, 130, 160), z > 3f ? 1.4f : 0.8f))
            using (Pen coast = new Pen(Color.FromArgb(150, 110, 150, 190), 1f))
                foreach (WCountry c in W.Countries)
                    foreach (WPiece p in c.Pieces)
                    {
                        if (!Hit(p, x0, y0, x1, y1) || p.X.Length < 3) continue;
                        if ((p.MaxX - p.MinX) * kk < 1.2f && (p.MaxY - p.MinY) * kk < 1.2f) continue;
                        PointF[] pts = Pts(p, fx, fy, ax, ay, kk);
                        gr.FillPolygon(lb[c.Shade], pts);
                        gr.DrawPolygon(z > 3f ? border : coast, pts);
                    }
            foreach (SolidBrush b in lb) b.Dispose();
            using (SolidBrush water = new SolidBrush(Color.FromArgb(5, 14, 28)))
            using (Pen shore = new Pen(Color.FromArgb(90, 90, 140, 200), 1f))
                foreach (WPiece p in W.Lakes)
                {
                    if (!Hit(p, x0, y0, x1, y1) || p.X.Length < 3) continue;
                    if ((p.MaxX - p.MinX) * kk < 3f && (p.MaxY - p.MinY) * kk < 3f) continue;
                    PointF[] pts = Pts(p, fx, fy, ax, ay, kk);
                    gr.FillPolygon(water, pts); gr.DrawPolygon(shore, pts);
                }

            // closer in: state borders, rivers, built-up areas
            if (z >= 3f)
            {
                using (Pen st = new Pen(Color.FromArgb(90, 120, 150, 180), 1f))
                {
                    st.DashStyle = DashStyle.Dot;
                    foreach (WPiece p in W.Admin1) if (Hit(p, x0, y0, x1, y1) && p.X.Length >= 2) gr.DrawLines(st, Pts(p, fx, fy, ax, ay, kk));
                }
                using (Pen rv = new Pen(Color.FromArgb(120, 50, 110, 190), 1.2f))
                    foreach (WPiece p in W.Rivers) if (Hit(p, x0, y0, x1, y1) && p.X.Length >= 2) gr.DrawLines(rv, Pts(p, fx, fy, ax, ay, kk));
                using (SolidBrush ur = new SolidBrush(Color.FromArgb(70, 235, 200, 110)))
                    foreach (WPiece p in W.Urban) if (Hit(p, x0, y0, x1, y1) && p.X.Length >= 3) gr.FillPolygon(ur, Pts(p, fx, fy, ax, ay, kk));
            }

            // the cities, lit by their devices
            long minPop = z < 2f ? 900000 : z < 6f ? 250000 : 40000;
            List<RectangleF> taken = new List<RectangleF>();
            int labels = 0;
            gr.SmoothingMode = SmoothingMode.AntiAlias;
            foreach (WCity c in W.Cities)
            {
                if (c.Pop < minPop && !c.Home) continue;
                if (c.X < x0 || c.X > x1 || c.Y < y0 || c.Y > y1) continue;
                float sx = ax + kk * (c.X - fx), sy = ay - kk * (c.Y - fy);
                float r = (float)Math.Max(1.6, Math.Min(7.0, Math.Log10(Math.Max(1000, c.Pop)) * 0.95 - 2.0)) * (z > 3f ? 1.5f : 1f);
                using (SolidBrush glow = new SolidBrush(Color.FromArgb(c.Home ? 70 : 34, 80, 220, 200))) gr.FillEllipse(glow, sx - r * 2.2f, sy - r * 2.2f, r * 4.4f, r * 4.4f);
                using (SolidBrush dot = new SolidBrush(Color.FromArgb(c.Home ? 255 : 210, 110, 240, 215))) gr.FillEllipse(dot, sx - r * 0.7f, sy - r * 0.7f, r * 1.4f, r * 1.4f);
                bool label = c.Home || (z < 2f ? labels < 34 && c.Pop > 4000000 : z < 6f ? c.Pop > 600000 : c.Pop > 150000);
                if (label && !(c.Home && z < 2f))
                {
                    string name = c.Name.ToUpperInvariant();
                    SizeF sz = gr.MeasureString(name, look.Tiny);
                    RectangleF box = new RectangleF(sx + r + 3f, sy - 7f, sz.Width, 14f);
                    bool clash = false;
                    foreach (RectangleF o in taken) if (o.IntersectsWith(box)) { clash = true; break; }
                    if (clash) continue;
                    taken.Add(box); labels++;
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(190, 175, 205, 230))) gr.DrawString(name, look.Tiny, b, box.X, box.Y - 1f);
                }
            }
        }

        void Vignette(Graphics gr, int padX, int padY)
        {
            float vw = Wd * 0.2f, vh = Ht * 0.22f;
            Color dark = Color.FromArgb(190, 0, 0, 0), clear = Color.FromArgb(0, 0, 0, 0);
            gr.SmoothingMode = SmoothingMode.None;
            using (SolidBrush solid = new SolidBrush(dark))
            {
                gr.FillRectangle(solid, -padX, -padY, padX, Ht + 2 * padY);
                gr.FillRectangle(solid, Wd, -padY, padX, Ht + 2 * padY);
                gr.FillRectangle(solid, 0, -padY, Wd, padY);
                gr.FillRectangle(solid, 0, Ht, Wd, padY);
            }
            using (LinearGradientBrush l1 = new LinearGradientBrush(new RectangleF(0f, 0f, vw + 1f, Ht), dark, clear, LinearGradientMode.Horizontal)) gr.FillRectangle(l1, 0f, 0f, vw, Ht);
            using (LinearGradientBrush r1 = new LinearGradientBrush(new RectangleF(Wd - vw - 1f, 0f, vw + 1f, Ht), clear, dark, LinearGradientMode.Horizontal)) gr.FillRectangle(r1, Wd - vw, 0f, vw, Ht);
            using (LinearGradientBrush t1 = new LinearGradientBrush(new RectangleF(0f, 0f, Wd, vh + 1f), dark, clear, LinearGradientMode.Vertical)) gr.FillRectangle(t1, 0f, 0f, Wd, vh);
            using (LinearGradientBrush b1 = new LinearGradientBrush(new RectangleF(0f, Ht - vh - 1f, Wd, vh + 1f), clear, dark, LinearGradientMode.Vertical)) gr.FillRectangle(b1, 0f, Ht - vh, Wd, vh);
        }

        // ------------------------------------------------------------------ the camera

        static float Smooth(float x) { x = Math.Max(0f, Math.Min(1f, x)); return x * x * (3f - 2f * x); }
        PointF S(float x, float y) { float kk = camZ * k0; return new PointF(camAx + kk * (x - camFx), camAy - kk * (y - camFy)); }
        float Ms() { return Math.Max(1f, Math.Min(2.2f, 1f + 0.12f * (camZ - 1f))); }
        float LensAmount() { return Smooth((camZ - 2f) / 6f); }
        PointF FramePoint() { return new PointF(Wd * 0.62f, Ht * 0.44f); }

        // kilometres between two points of the map near where the camera is looking
        float KmBetween(float ax, float ay, float bx, float by)
        {
            float dx = bx - ax, dy = by - ay;
            return (float)(Math.Sqrt(dx * dx + dy * dy) * Math.Cos(Merc.Lat(camFy) * Math.PI / 180.0) / 1000.0);
        }

        public override void Step()
        {
            if (g.LocalActive)
            {
                if (!wasLocal) { wasLocal = true; flashStart = DateTime.UtcNow; }
                home.Step();
                return;
            }
            if (wasLocal) { wasLocal = false; flashStart = DateTime.UtcNow; }
            DateTime now = DateTime.UtcNow;
            float dt = camReady ? (float)Math.Max(0.001, Math.Min(0.1, (now - camLast).TotalSeconds)) : 0.033f;
            camLast = now; camReady = true;
            Direct();
            StepBake();
            float kz = camTz > camZ ? 4.6f : 5.4f, kp = 7f;
            float lz = (float)Math.Log(Math.Max(0.5f, camTz));
            camVz += (kz * (lz - camLogZ) - 2f * (float)Math.Sqrt(kz) * camVz) * dt;
            camLogZ += camVz * dt;
            float panScale = 1f;
            camVx += (kp * (camTx - camFx) - 2f * (float)Math.Sqrt(kp) * camVx) * dt * panScale; camFx += camVx * dt;
            camVy += (kp * (camTy - camFy) - 2f * (float)Math.Sqrt(kp) * camVy) * dt * panScale; camFy += camVy * dt;
            camZ = (float)Math.Exp(camLogZ);
            camFocusAmt += (focusWant - camFocusAmt) * Math.Min(1f, dt * 3.5f);
            float zf = Smooth(camFocusAmt);
            PointF p = FramePoint();
            camAx = Wd / 2f + (p.X - Wd / 2f) * zf;
            camAy = Ht / 2f + (p.Y - Ht / 2f) * zf;
            if (focusWant == 0f && Math.Abs(camLogZ) < 0.004f && Math.Abs(camVz) < 0.02f && Math.Abs(camFx * k0) < 0.6f && Math.Abs((camFy - cy0) * k0) < 0.6f && camFocusAmt < 0.01f)
            {
                camLogZ = 0f; camVz = 0f; camZ = 1f; camFx = 0f; camFy = cy0; camVx = 0f; camVy = 0f; camFocusAmt = 0f;
                camAx = Wd / 2f; camAy = Ht / 2f;
                if (g.Cur == null && haveTiles) DisposeTiles();
            }
        }

        void AimWide() { camTz = 1f; camTx = 0f; camTy = cy0; focusWant = 0f; }

        void AimTarget(float fx, float fy, float zoom)
        {
            if (!haveTiles || Math.Abs(tilesFx - fx) > 1000f || Math.Abs(tilesFy - fy) > 1000f)
            {
                if (haveTiles && camZ > 2f) { AimWide(); return; }
                DisposeTiles();
                tilesFx = fx; tilesFy = fy; haveTiles = true;
                foreach (float z in LevelZooms) bakeQueue.Add(z);
            }
            if (bakeQueue.Count > 0) { AimWide(); return; }
            camTz = zoom; camTx = fx; camTy = fy; focusWant = 1f;
        }

        // a still world; the camera dives on a threat, pulls out to watch the assets come in from all over the world,
        // dives in again when the first is near, stays until it is dealt with, then pulls back out
        void Direct()
        {
            WIncident inc = g.Cur;
            if (inc == null) { AimWide(); return; }
            double el = (DateTime.UtcNow - inc.StageStart).TotalSeconds;
            if (inc.Home)
            {
                AimTarget(inc.X, inc.Y, RegionZoom);
                if (camZ > RegionZoom * 0.9f && inc.Stage == 0 && el >= 0.2) g.StartLocal();
                return;
            }
            float near = float.MaxValue;
            DateTime now = DateTime.UtcNow;
            foreach (Unit u in inc.Agents)
            {
                if (u.Arrived) { near = 0f; break; }
                near = Math.Min(near, KmBetween(u.X, u.Y, inc.X, inc.Y));
            }
            if (near == float.MaxValue) near = 0f;
            if (inc.Stage == 0) AimTarget(inc.X, inc.Y, RegionZoom);
            else if (inc.Stage <= 2) { if (near < 650f) AimTarget(inc.X, inc.Y, RegionZoom); else AimWide(); }
            else if (inc.Stage == 3 || el < 1.6) AimTarget(inc.X, inc.Y, RegionZoom);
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

        float Slack(Level l)
        {
            float k = camZ / l.Z;
            float dx = camAx + camZ * k0 * (l.Fx - camFx) - k * l.Ax, dy = camAy - camZ * k0 * (l.Fy - camFy) - k * l.Ay;
            float qx0 = -dx / k, qx1 = (Wd - dx) / k, qy0 = -dy / k, qy1 = (Ht - dy) / k;
            return Math.Min(Math.Min(qx0 + l.PadX, l.PadX + Wd - qx1), Math.Min(qy0 + l.PadY, l.PadY + Ht - qy1));
        }

        Level PickLevel()
        {
            Level best = baseLevel; float bs = float.MaxValue;
            for (int i = -1; i < tiles.Count; i++)
            {
                Level l = i < 0 ? baseLevel : tiles[i];
                if (Slack(l) < (l == curLevel ? 0f : 12f)) continue;
                float lk = (float)Math.Log(camZ / l.Z);
                float score = lk >= 0f ? lk * 1.6f : -lk;
                if (l == curLevel) score -= 0.12f;
                if (score < bs) { bs = score; best = l; }
            }
            curLevel = best;
            return best;
        }

        void DrawLand(Graphics gr)
        {
            Level l = PickLevel();
            float k = camZ / l.Z;
            GraphicsState st = gr.Save();
            gr.SmoothingMode = SmoothingMode.None; gr.CompositingMode = CompositingMode.SourceCopy; gr.CompositingQuality = CompositingQuality.HighSpeed;
            gr.PixelOffsetMode = PixelOffsetMode.HighSpeed;
            gr.InterpolationMode = InterpolationMode.NearestNeighbor;
            gr.TranslateTransform(camAx + camZ * k0 * (l.Fx - camFx) - k * l.Ax, camAy - camZ * k0 * (l.Fy - camFy) - k * l.Ay);
            gr.ScaleTransform(k, k);
            gr.DrawImage(l.Bmp, new Rectangle(-l.PadX, -l.PadY, l.Bmp.Width, l.Bmp.Height));
            gr.Restore(st);
        }

        // ------------------------------------------------------------------ drawing

        static readonly Color[] ArcCol = { Color.FromArgb(120, 225, 255), Color.FromArgb(255, 210, 60), Color.FromArgb(255, 80, 80) };

        public override void Draw(Graphics gr)
        {
            if (g.LocalActive)
            {
                home.Draw(gr);
                DrawFlash(gr);
                return;
            }
            gr.CompositingMode = CompositingMode.SourceOver;
            DrawLand(gr);
            float ms = Ms();
            DateTime utc = DateTime.UtcNow;
            double nowS = (utc - Globe.T0).TotalSeconds;
            WIncident inc = g.Cur;
            gr.SmoothingMode = SmoothingMode.AntiAlias;

            // traffic between cities: waves of pulses
            foreach (WArc a in g.Arcs)
            {
                double t = (utc - a.Start).TotalSeconds / a.Dur;
                if (t < 0 || t > 1) continue;
                WCity ca = W.Cities[a.A], cb = W.Cities[a.B];
                Color col = ArcCol[a.Tone];
                PointF[] line = new PointF[14];
                bool vis = false;
                for (int i = 0; i < line.Length; i++)
                {
                    float x, y; Globe.Bez(ca.X, ca.Y, cb.X, cb.Y, 0.2f, i / (float)(line.Length - 1), out x, out y);
                    line[i] = S(x, y);
                    if (line[i].X > -50 && line[i].X < Wd + 50 && line[i].Y > -50 && line[i].Y < Ht + 50) vis = true;
                }
                if (!vis) continue;
                int alpha = (int)(120 * (1.0 - Math.Abs(t - 0.5) * 1.1));
                using (Pen faint = new Pen(Color.FromArgb(Math.Max(14, alpha), col), 1.3f)) gr.DrawLines(faint, line);
                int h = (int)(t * (line.Length - 1)), tl = Math.Max(0, h - 6);
                if (h > tl) using (Pen bright = new Pen(Color.FromArgb(240, col), 2.4f)) gr.DrawLines(bright, SubArray(line, tl, h));
                PointF hp = line[h];
                using (SolidBrush hb = new SolidBrush(Color.FromArgb(255, col))) gr.FillEllipse(hb, hp.X - 2f, hp.Y - 2f, 4f, 4f);
                if (t > 0.93) { float r = (float)((t - 0.93) * 140); using (Pen ring = new Pen(Color.FromArgb(160, col), 1.2f)) gr.DrawEllipse(ring, line[line.Length - 1].X - r, line[line.Length - 1].Y - r, r * 2f, r * 2f); }
            }

            // pulses: devices pinging, cameras being scanned
            foreach (float[] pl in g.Pulses)
            {
                double age = nowS - pl[2];
                double life = pl[3] >= 3 ? 1.1 : 1.6;
                if (age < 0 || age > life) continue;
                PointF p = S(pl[0], pl[1]);
                if (p.X < -40 || p.X > Wd + 40 || p.Y < -40 || p.Y > Ht + 40) continue;
                float fade = (float)(1.0 - age / life);
                float r = (float)((pl[3] >= 3 ? 6 : 3) + age * (pl[3] >= 3 ? 34 : 14)) * ms;
                Color c = pl[3] == 4 ? Pal.Yellow : pl[3] == 3 ? Color.FromArgb(120, 230, 255) : pl[3] == 1 ? Color.FromArgb(255, 220, 120) : Color.FromArgb(110, 240, 215);
                using (Pen pen = new Pen(Color.FromArgb((int)(190 * fade), c), pl[3] >= 3 ? 1.8f : 1.1f)) gr.DrawEllipse(pen, p.X - r, p.Y - r, r * 2f, r * 2f);
            }

            DrawMarks(gr, utc, ms);
            DrawUnits(gr, utc, ms);
            if (inc != null) DrawIncident(gr, inc, nowS, ms);
            DrawSearch(gr);
            DrawLens(gr);
            if (inc != null) DrawCard(gr, inc);
            DrawScale(gr);
            f.DrawLockBox(gr);
            f.DrawFeed(gr, g.Feed, "THE MACHINE  //  SURVEILLANCE FEED", 36, Ht - 36 - (10 * 19 + 50), 760, 10);
            DrawStatus(gr);
            f.DrawHud(gr);
            DrawFlash(gr);
        }

        static PointF[] SubArray(PointF[] a, int from, int to)
        {
            PointF[] r = new PointF[to - from + 1];
            Array.Copy(a, from, r, 0, r.Length);
            return r;
        }

        void DrawFlash(Graphics gr)
        {
            double age = (DateTime.UtcNow - flashStart).TotalSeconds;
            if (age < 0 || age > 0.8) return;
            using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(230 * (1.0 - age / 0.8)), 220, 240, 255))) gr.FillRectangle(b, 0, 0, Wd, Ht);
        }

        static void Brackets(Graphics gr, Color col, float x, float y, float h)
        {
            float k = Math.Max(3f, h * 0.45f);
            using (Pen p = new Pen(col, 1.5f))
            {
                gr.DrawLines(p, new[] { new PointF(x - h, y - h + k), new PointF(x - h, y - h), new PointF(x - h + k, y - h) });
                gr.DrawLines(p, new[] { new PointF(x + h - k, y - h), new PointF(x + h, y - h), new PointF(x + h, y - h + k) });
                gr.DrawLines(p, new[] { new PointF(x - h, y + h - k), new PointF(x - h, y + h), new PointF(x - h + k, y + h) });
                gr.DrawLines(p, new[] { new PointF(x + h - k, y + h), new PointF(x + h, y + h), new PointF(x + h, y + h - k) });
            }
        }

        // the numbers that matter, wherever they are; the ones in transit leave a trail
        void DrawMarks(Graphics gr, DateTime utc, float ms)
        {
            bool near = camZ > 3f;
            foreach (WMark m in g.Marks)
            {
                PointF p = S(m.X, m.Y);
                if (p.X < -40 || p.X > Wd + 40 || p.Y < -40 || p.Y > Ht + 40) continue;
                bool tracked = utc < m.TrackUntil;
                Color col = m.Cat == 2 ? Pal.Red : tracked ? Color.White : Pal.Yellow;
                if (m.Trail.Count > 1)
                {
                    PointF[] tr = new PointF[m.Trail.Count + 1];
                    for (int i = 0; i < m.Trail.Count; i++) tr[i] = S(m.Trail[i][0], m.Trail[i][1]);
                    tr[tr.Length - 1] = p;
                    using (Pen pen = new Pen(Color.FromArgb(200, col), 1.8f)) gr.DrawLines(pen, tr);
                }
                float r = (m.Cat == 2 ? 3.6f : 2.6f) * ms;
                using (SolidBrush b = new SolidBrush(col)) gr.FillEllipse(b, p.X - r, p.Y - r, r * 2f, r * 2f);
                float h = (tracked || m.Cat == 2 ? 9f : 6f) * ms;
                Brackets(gr, col, p.X, p.Y, h);
                if (tracked || near || m.Moving || m.Cat == 2)
                    using (SolidBrush b = new SolidBrush(col))
                        gr.DrawString((tracked ? "TRACKING " : "") + m.Label + (m.Moving ? "" : "  " + W.Cities[m.City].Name.ToUpperInvariant()), look.Tiny, b, p.X + h + 3f, p.Y - 7f);
            }
        }

        // the assets: parked in cities, or flying to a threat
        void DrawUnits(Graphics gr, DateTime utc, float ms)
        {
            WIncident inc = g.Cur;
            using (SolidBrush ab = new SolidBrush(Pal.Blue))
            using (Pen ae = new Pen(Color.FromArgb(230, 255, 255, 255), 1.2f))
            using (SolidBrush at = new SolidBrush(Color.FromArgb(235, 160, 205, 255)))
                foreach (Unit u in g.Units)
                {
                    PointF p = S(u.X, u.Y);
                    bool mine = inc != null && inc.Agents.Contains(u);
                    if (u.Flying)
                    {
                        WCity a = W.Cities[u.From], b = W.Cities[u.To];
                        PointF[] line = new PointF[16];
                        for (int i = 0; i < line.Length; i++)
                        {
                            float x, y; Globe.Bez(a.X, a.Y, b.X, b.Y, u.Bulge, i / 15f, out x, out y);
                            line[i] = S(x, y);
                        }
                        using (Pen route = new Pen(Color.FromArgb(mine ? 190 : 90, Pal.Blue), mine ? 2.2f : 1.2f)) { route.DashStyle = DashStyle.Dot; gr.DrawLines(route, line); }
                    }
                    if (p.X < -30 || p.X > Wd + 30 || p.Y < -30 || p.Y > Ht + 30) continue;
                    float d = (u.Flying || mine ? 5.5f : 3.6f) * ms;
                    PointF[] dia = { new PointF(p.X, p.Y - d), new PointF(p.X + d, p.Y), new PointF(p.X, p.Y + d), new PointF(p.X - d, p.Y) };
                    gr.FillPolygon(ab, dia); gr.DrawPolygon(ae, dia);
                    if (u.Flying || mine) gr.DrawString("ASSET " + u.Id + (u.Arrived ? "  ON SITE" : u.Flying ? "  ETA " + g.EtaOf(u) : ""), look.Tiny, at, p.X + d + 3f, p.Y - 7f);
                    else if (camZ > 3f) gr.DrawString("ASSET " + u.Id, look.Tiny, at, p.X + d + 3f, p.Y - 7f);
                }
        }

        void DrawIncident(Graphics gr, WIncident inc, double t, float ms)
        {
            PointF c0 = S(inc.X, inc.Y);
            double el = (DateTime.UtcNow - inc.StageStart).TotalSeconds;
            float sc = Math.Max(1f, ms);
            if (inc.Stage == 0)
            {
                for (int k = 0; k < 3; k++)
                {
                    float fr = (float)((el * 80.0 + k * 45.0) % 135.0), r = fr * sc;
                    using (Pen p = new Pen(Color.FromArgb((int)(180 * (1.0 - fr / 135.0)), Pal.Red), 2f)) gr.DrawEllipse(p, c0.X - r, c0.Y - r, r * 2f, r * 2f);
                }
                float len = (float)Math.Min(1.0, el / 0.8) * 90f * sc;
                using (Pen cross = new Pen(Color.FromArgb(170, Pal.Red), 1f)) { gr.DrawLine(cross, c0.X - len, c0.Y, c0.X + len, c0.Y); gr.DrawLine(cross, c0.X, c0.Y - len, c0.X, c0.Y + len); }
            }
            else if (inc.Stage == 1)
            {
                float a = 24f * sc;
                using (Pen p = new Pen(Color.FromArgb(200, Pal.Amber), 2f))
                {
                    gr.DrawArc(p, c0.X - a, c0.Y - a, a * 2f, a * 2f, (float)(t * 200 % 360), 90f);
                    gr.DrawArc(p, c0.X - a, c0.Y - a, a * 2f, a * 2f, (float)(t * 200 % 360) + 180f, 90f);
                }
                using (Pen dash = new Pen(Color.FromArgb(140, Pal.Blue), 1.2f))
                using (SolidBrush tb = new SolidBrush(Color.FromArgb(220, 170, 210, 255)))
                {
                    dash.DashStyle = DashStyle.Dot;
                    foreach (Unit u in inc.Agents)
                    {
                        PointF pc = S(W.Cities[u.City].X, W.Cities[u.City].Y);
                        gr.DrawLine(dash, c0, pc);
                        gr.DrawString(((int)Globe.Km(W.Cities[u.City], W.Cities[inc.City])).ToString("N0", CultureInfo.InvariantCulture) + " KM", look.Tiny, tb, (c0.X + pc.X) / 2f + 4f, (c0.Y + pc.Y) / 2f - 14f);
                    }
                }
            }
            else if (inc.Stage == 3)
            {
                float r = (52f - 44f * inc.Pct) * sc;
                using (Pen p = new Pen(Color.FromArgb(210, Pal.Blue), 2f)) { gr.DrawEllipse(p, c0.X - r, c0.Y - r, r * 2f, r * 2f); gr.DrawEllipse(p, c0.X - r * 0.6f, c0.Y - r * 0.6f, r * 1.2f, r * 1.2f); }
                using (Pen cross = new Pen(Color.FromArgb(220, Color.White), 1.5f))
                {
                    float o = r + 8f;
                    gr.DrawLine(cross, c0.X - o, c0.Y, c0.X - o + 10f, c0.Y); gr.DrawLine(cross, c0.X + o, c0.Y, c0.X + o - 10f, c0.Y);
                    gr.DrawLine(cross, c0.X, c0.Y - o, c0.X, c0.Y - o + 10f); gr.DrawLine(cross, c0.X, c0.Y + o, c0.X, c0.Y + o - 10f);
                }
            }
            else if (inc.Stage == 4)
            {
                float r = (float)(el * 40.0) * sc;
                using (Pen p = new Pen(Color.FromArgb((int)Math.Max(0, 220 - el * 50), Pal.Green), 2f)) gr.DrawEllipse(p, c0.X - r, c0.Y - r, r * 2f, r * 2f);
            }
            if (inc.Stage < 4) Brackets(gr, inc.Stage == 3 ? Pal.Blue : Pal.Red, c0.X, c0.Y, (11f + (float)(2.0 * Math.Sin(t * 6))) * sc);
        }

        static Color StageColor(int stage) { return stage == 0 ? Pal.Red : stage == 1 ? Pal.Amber : stage < 4 ? Pal.Blue : Pal.Green; }
        static string Clip(string s, int n) { return s.Length <= n ? s : s.Substring(0, n - 1) + "."; }

        void DrawCard(Graphics gr, WIncident inc)
        {
            PointF sp = S(inc.X, inc.Y);
            Color sc = StageColor(inc.Stage);
            float cw = 420f, ch = 150f;
            bool leftSide = sp.X > Wd * 0.55f;
            float x = leftSide ? sp.X - 40f - cw : sp.X + 40f, y = sp.Y - ch / 2f - 24f;
            x = Math.Max(8f, Math.Min(Wd - cw - 8f, x));
            y = Math.Max(108f, Math.Min(Ht - ch - 8f, y));
            RectangleF r = new RectangleF(x, y, cw, ch);
            string status = inc.Stage == 2 ? "ASSETS EN ROUTE   FIRST ON SCENE IN " + g.FirstEta()
                          : inc.Stage == 3 ? Globe.StageText[3] + " " + (int)(inc.Pct * 100) + "%"
                          : Globe.StageText[inc.Stage] + (inc.Stage == 4 && inc.Remote ? " REMOTELY" : "");
            double el = (DateTime.UtcNow - inc.StageStart).TotalSeconds;
            float overall;
            if (inc.Stage == 0) overall = (float)(0.15 * Math.Min(1.0, el / Globe.StageSecs[0]));
            else if (inc.Stage == 1) overall = 0.15f + (float)(0.15 * Math.Min(1.0, el / Globe.StageSecs[1]));
            else if (inc.Stage == 2) { double s = g.FirstEtaSecs(); overall = 0.3f + 0.3f * (s == double.MaxValue ? 0f : (float)Math.Max(0.0, 1.0 - s / 130.0)); }
            else if (inc.Stage == 3) overall = 0.6f + 0.35f * inc.Pct;
            else overall = 1f;
            using (Pen lead = new Pen(Color.FromArgb(150, sc), 1f)) gr.DrawLine(lead, sp.X, sp.Y, leftSide ? r.Right : r.X, r.Y + r.Height / 2f);
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(205, 0, 0, 0))) gr.FillRectangle(bg, r);
            using (Pen edge = new Pen(Color.FromArgb(220, sc), 1.5f)) gr.DrawRectangle(edge, r.X, r.Y, r.Width, r.Height);
            using (SolidBrush head = new SolidBrush(Pal.Red)) gr.DrawString("THREAT " + inc.Label, look.Tiny, head, r.X + 10f, r.Y + 7f);
            using (SolidBrush pri = new SolidBrush(Color.FromArgb(220, Pal.Red)))
            {
                SizeF ps = gr.MeasureString("PRIORITY HIGH", look.Tiny);
                gr.DrawString("PRIORITY HIGH", look.Tiny, pri, r.Right - ps.Width - 10f, r.Y + 7f);
            }
            using (SolidBrush b = new SolidBrush(Pal.Pale))
            {
                gr.DrawString(inc.Kind, look.Tiny, b, r.X + 10f, r.Y + 25f);
                gr.DrawString(inc.Place, look.Tiny, b, r.X + 10f, r.Y + 41f);
                gr.DrawString("CONFIDENCE " + inc.Conf.ToString("0.0", CultureInfo.InvariantCulture) + "%", look.Tiny, b, r.X + 10f, r.Y + 57f);
            }
            using (SolidBrush st = new SolidBrush(sc))
            {
                gr.DrawString(status, look.Tiny, st, r.X + 10f, r.Y + 74f);
                if (inc.Stage == 2 && inc.AttemptNo < inc.Attempts.Count && inc.Attempts[inc.AttemptNo].State == 1)
                {
                    Attempt at = inc.Attempts[inc.AttemptNo];
                    int pct = (int)Math.Min(99.0, (DateTime.UtcNow - at.Start).TotalSeconds / at.Secs * 100.0);
                    using (SolidBrush ab = new SolidBrush(Pal.Amber)) gr.DrawString(Clip("TRYING: " + at.Text, 52) + "  " + pct + "%", look.Tiny, ab, r.X + 10f, r.Y + 92f);
                }
                if (inc.AttemptNo > 0)
                {
                    Attempt lp = inc.Attempts[inc.AttemptNo - 1];
                    using (SolidBrush mb = new SolidBrush(lp.State == 3 ? Pal.Green : Pal.Muted)) gr.DrawString(Clip((lp.State == 3 ? "WORKED: " : "NO EFFECT: ") + lp.Text, 58), look.Tiny, mb, r.X + 10f, r.Y + 108f);
                }
                gr.FillRectangle(st, r.X + 10f, r.Bottom - 14f, (r.Width - 20f) * Math.Max(0.02f, Math.Min(1f, overall)), 5f);
            }
            using (Pen track = new Pen(Color.FromArgb(120, sc), 1f)) gr.DrawRectangle(track, r.X + 10f, r.Bottom - 14f, r.Width - 20f, 5f);
        }

        void DrawSearch(Graphics gr)
        {
            WSearch op = g.Search;
            if (op == null || g.Cur != null) return;
            float bw = 520f, bx = 660f, by = 36f;
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(190, 0, 0, 0))) gr.FillRectangle(bg, bx, by, bw, 74f);
            using (Pen edge = new Pen(Color.FromArgb(170, 120, 230, 255), 1f)) gr.DrawRectangle(edge, bx, by, bw, 74f);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(150, 235, 255)))
            {
                gr.DrawString("LOCATING  " + op.Mark.Label, look.Mid, b, bx + 14f, by + 8f);
                gr.DrawString("SCANNING CAMERAS WORLDWIDE  " + Math.Min(op.Step, op.Order.Count) + " / " + op.Order.Count, look.Tiny, b, bx + 14f, by + 38f);
                gr.FillRectangle(b, bx + 14f, by + 58f, (bw - 28f) * Math.Min(1f, (float)op.Step / Math.Max(1, op.Order.Count)), 5f);
            }
        }

        void DrawLens(Graphics gr)
        {
            float zf = LensAmount();
            if (zf <= 0.02f) return;
            Color pale = Pal.Pale;
            float inset = 26f + (1f - zf) * 50f, len = 54f;
            using (Pen vf = new Pen(Color.FromArgb((int)(200 * zf), pale), 2f))
            {
                gr.DrawLines(vf, new[] { new PointF(inset, inset + len), new PointF(inset, inset), new PointF(inset + len, inset) });
                gr.DrawLines(vf, new[] { new PointF(Wd - inset - len, inset), new PointF(Wd - inset, inset), new PointF(Wd - inset, inset + len) });
                gr.DrawLines(vf, new[] { new PointF(inset, Ht - inset - len), new PointF(inset, Ht - inset), new PointF(inset + len, Ht - inset) });
                gr.DrawLines(vf, new[] { new PointF(Wd - inset - len, Ht - inset), new PointF(Wd - inset, Ht - inset), new PointF(Wd - inset, Ht - inset - len) });
            }
            if (zf < 0.6f) return;
            float zr = Smooth((zf - 0.6f) / 0.4f);
            double lat = Merc.Lat(camFy), lon = Merc.Lon(camFx);
            CultureInfo ci = CultureInfo.InvariantCulture;
            string[] rd = {
                "SATELLITE FEED  //  LIVE",
                Math.Abs(lat).ToString("00.0000", ci) + (lat < 0 ? " S   " : " N   ") + Math.Abs(lon).ToString("000.0000", ci) + (lon < 0 ? " W" : " E"),
                "VIEW " + ((int)KmBetween(0f, 0f, Wd / (k0 * camZ), 0f)).ToString("N0", ci) + " KM ACROSS   ZOOM " + camZ.ToString("0", ci) + "X"
            };
            float rw = 0f;
            foreach (string r in rd) rw = Math.Max(rw, gr.MeasureString(r, look.Tiny).Width);
            float rx = Math.Max(40f, Math.Min(Wd - rw - 52f, camAx - rw / 2f)), ry = camAy + 84f;
            using (SolidBrush strip = new SolidBrush(Color.FromArgb((int)(170 * zr), 0, 0, 0))) gr.FillRectangle(strip, rx - 8f, ry - 4f, rw + 16f, rd.Length * 16f + 8f);
            using (SolidBrush tb = new SolidBrush(Color.FromArgb((int)(240 * zr), pale)))
                for (int i = 0; i < rd.Length; i++) gr.DrawString(rd[i], look.Tiny, tb, rx, ry + i * 16f);
        }

        void DrawScale(Graphics gr)
        {
            double cosLat = Math.Cos(Merc.Lat(camFy) * Math.PI / 180.0);
            float pxPerKm = (float)(camZ * k0 * 1000.0 / cosLat);
            float[] nice = { 10f, 20f, 50f, 100f, 200f, 500f, 1000f, 2000f, 5000f, 10000f };
            float m = nice[nice.Length - 1];
            foreach (float n in nice) if (n * pxPerKm >= 90f) { m = n; break; }
            float px = m * pxPerKm;
            float x = Wd - 470f, y = Ht - 36f - 160f;
            using (Pen p = new Pen(Color.FromArgb(190, Pal.Pale), 1.5f)) { gr.DrawLine(p, x, y, x + px, y); gr.DrawLine(p, x, y - 4f, x, y + 4f); gr.DrawLine(p, x + px, y - 4f, x + px, y + 4f); }
            using (SolidBrush b = new SolidBrush(Color.FromArgb(190, Pal.Pale))) gr.DrawString(m.ToString("N0", CultureInfo.InvariantCulture) + " KM", look.Tiny, b, x, y - 18f);
        }

        void DrawStatus(Graphics gr)
        {
            CultureInfo ci = CultureInfo.InvariantCulture;
            int active = g.Cur != null ? 1 : 0, deployed = g.Cur != null ? g.Cur.Agents.Count : 0, flying = 0;
            foreach (Unit u in g.Units) if (u.Flying) flying++;
            string[] l = {
                "THE MACHINE  //  ACTIVE  //  WORLDWIDE",
                "SUBJECTS ANALYZED " + g.Analyzed.ToString("N0", ci),
                "DEVICES " + g.Devices.ToString("N0", ci),
                "THREATS ACTIVE " + active + "    ASSETS DEPLOYED " + deployed + " OF " + g.Units.Count,
                "NUMBERS TODAY " + g.NumbersToday.ToString("N0", ci) + "    RESOLVED " + g.Resolved
            };
            float bw = 0f;
            foreach (string s in l) bw = Math.Max(bw, gr.MeasureString(s, look.Tiny).Width);
            bw += 24f;
            float bh = 20f + l.Length * 17f;
            float x = Wd - bw - 36f, y = Ht - bh - 36f;
            using (SolidBrush strip = new SolidBrush(Color.FromArgb(190, 0, 0, 0))) gr.FillRectangle(strip, x, y, bw, bh);
            using (Pen edge = new Pen(Color.FromArgb(150, Pal.Pale), 1f)) gr.DrawRectangle(edge, x, y, bw, bh);
            Color[] cols = { Pal.Pale, Pal.Pale, Pal.Green, active > 0 ? Pal.Red : Pal.Blue, Pal.Yellow };
            for (int i = 0; i < l.Length; i++)
                using (SolidBrush b = new SolidBrush(cols[i])) gr.DrawString(l[i], look.Tiny, b, x + 12f, y + 8f + i * 17f);
        }
    }
}
