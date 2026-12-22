// Display 1: the map of the charging stations and the drivers. A director changes the view every 10 to 40
// seconds, so the same city is never shown the same way for long: all the stations at once (coloured by how
// busy they are), a district with its stations, a close-up of one busy station where drivers queue, plug in and
// charge along their curve, one driver followed from the road to the connector and away again, and a sweep along
// the street the drivers take to a station. The camera glides between them like a satellite. The real map is
// dim (streets, buildings, water) so the stations and the cars stand out. It is painted into pictures (once for
// the overview, and at each closer scale before the camera dives in) and copied to the screen, because drawing
// all those buildings and streets on every frame would be far too slow; only the moving things are drawn per
// frame.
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

    // A picture that is still to be painted.
    // (it is painted a strip at a time, one strip per frame, so the frames do not stall)
    class BakeReq { public float Fx, Fy, Z, Pad; public Level L; public int Strip; public volatile bool Started, Finished; }

    // What the camera is looking at for a while.
    class View
    {
        public int Kind;                  // see MapScene.VAll and friends
        public string Name = "";
        public float Fx, Fy, Zoom = 1f;
        public double Dur;
        public bool Done;
        public int Site = -1;
        // following a driver
        public Car F;
        public int Stage;
        public bool Seen;                 // the driver has reached a bay
        public double StageT0;
        public float HubZoom, C1x, C1y, Pad1 = 0.3f;
        // a sweep along a street
        public List<PointF> Route;
        public float RouteLen, SweepSpeed, Cx, Cy, Pad = 0.3f;
    }

    partial class MapScene : Scene
    {
        public const int VAll = 0, VDistrict = 1, VHub = 2, VFollow = 3, VSweep = 4;
        static readonly string[] ViewName = { "ALL STATIONS", "DISTRICT", "CHARGING STATION", "FOLLOWING A DRIVER", "THE ROAD TO A STATION" };

        readonly SaverForm f;
        readonly Sim s;
        readonly City c;
        readonly Look look;
        readonly int W, H;
        readonly float k0;                // pixels per metre on the overview
        readonly float zs;                // how much wider the overview is than a city's (1 for a city, about 40 for a whole country): zooms scale with it
        float zn { get { return camZ / zs; } }   // the zoom as it would be on a single city: every look of the map follows it
        static readonly Color Bg = Color.FromArgb(4, 8, 13);

        // the camera
        float camLogZ, camVz, camFx, camFy, camVx, camVy, camAx, camAy, camZ = 1f, camTz = 1f, camTx, camTy, camFocusAmt, focusWant;
        DateTime camLast;
        bool camReady;
        Level baseLevel, curLevel;
        readonly List<Level> tiles = new List<Level>();
        readonly List<BakeReq> bakeQueue = new List<BakeReq>();
        readonly float[] Ladder;           // the zooms the pictures round a place are painted at, each a little under twice the one before

        // the director
        View cur, next;
        int phase;                        // 0 holding the view, 1 pulling out, 2 diving into the next one
        double holdT0, viewT0;
        int forcedIdx;
        readonly List<int> recentKinds = new List<int>(), recentSites = new List<int>();
        readonly Random rnd = new Random(Guid.NewGuid().GetHashCode());

        // per frame
        readonly List<RectangleF> taken = new List<RectangleF>();
        float vx0, vx1, vy0, vy1;         // the part of the map on the screen, in metres

        public MapScene(SaverForm form)
        {
            f = form; s = form.Sim; c = s.City; look = form.Look; W = form.W; H = form.H;
            k0 = Math.Max(W / (2f * c.HalfW), H / (2f * c.HalfH));
            zs = Math.Max(1f, 0.2286f / k0);
            List<float> lad = new List<float>();
            for (float z = 1.8f; z < 110f * zs * 0.98f; z *= 1.82f) lad.Add(z);
            Ladder = lad.ToArray();
            baseLevel = Bake(0f, 0f, 1f, W / 2f, H / 2f, 0.2f);
            camAx = W / 2f; camAy = H / 2f;
        }

        double Secs() { return (DateTime.UtcNow - f.Started).TotalSeconds; }

        // ------------------------------------------------------------------ painting the map into a picture

        const int Strips = 10;

        // a picture, all at once (the overview, made at the start)
        Level Bake(float fx, float fy, float z, float ax, float ay, float padFrac)
        {
            Level l = BeginBake(fx, fy, z, ax, ay, padFrac);
            for (int i = 0; i <= Strips; i++) BakeStrip(l, i);
            return l;
        }

        Level BeginBake(float fx, float fy, float z, float ax, float ay, float padFrac)
        {
            int padX = (int)(W * padFrac), padY = (int)(H * padFrac);
            Level l = new Level();
            l.Bmp = new Bitmap(W + 2 * padX, H + 2 * padY, PixelFormat.Format32bppPArgb);
            l.Fx = fx; l.Fy = fy; l.Z = z; l.Ax = ax; l.Ay = ay; l.PadX = padX; l.PadY = padY;
            using (Graphics g = Graphics.FromImage(l.Bmp)) g.Clear(Bg);
            return l;
        }

        // paints one horizontal strip of a picture (strip number Strips is the dark edge of a close picture)
        void BakeStrip(Level l, int strip)
        {
            float kk = l.Z * k0;
            int ph = l.Bmp.Height, ys = strip * ph / Strips, ye = (strip + 1) * ph / Strips;
            using (Graphics g = Graphics.FromImage(l.Bmp))
            {
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                g.TranslateTransform(l.PadX, l.PadY);
                if (strip >= Strips) { if (l.Z > 1.3f) Vignette(g, l.PadX, l.PadY); return; }
                g.SetClip(new RectangleF(-l.PadX, ys - l.PadY, l.Bmp.Width, ye - ys));
                // the part of the city that is in the strip, in metres (a little more, for wide streets and labels)
                float m = 18f + 40f / kk;
                float x0 = l.Fx + (-l.PadX - l.Ax) / kk - m, x1 = l.Fx + (W + l.PadX - l.Ax) / kk + m;
                float y1 = l.Fy + (l.Ay + l.PadY - ys) / kk + m, y0 = l.Fy + (l.Ay + l.PadY - ye) / kk - m;
                Paint(g, l.Fx, l.Fy, l.Ax, l.Ay, kk, x0, y0, x1, y1);
            }
        }

        static bool Hit(Poly p, float x0, float y0, float x1, float y1) { return p.MaxX >= x0 && p.MinX <= x1 && p.MaxY >= y0 && p.MinY <= y1; }

        PointF[] Pts(Poly p, float fx, float fy, float ax, float ay, float kk)
        {
            PointF[] r = new PointF[p.X.Length];
            for (int i = 0; i < r.Length; i++) r[i] = new PointF(ax + kk * (p.X[i] - fx), ay - kk * (p.Y[i] - fy));
            return r;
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
        float Ms() { return Math.Max(1f, Math.Min(2.2f, 1f + 0.3f * (zn - 1f))); }

        float LensAmount() { return Pal.Smooth((zn - 1.15f) / 1.0f); }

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
            StepAlerts();
            StepOps();
            // each channel is a critically damped spring toward where the director wants it, so every move eases in and out
            // (the zoom is limited to about a doubling a second, so a dive from the whole city to one station takes a few seconds)
            float kz = 4.0f, kp = 6f;
            float lz = (float)Math.Log(Math.Max(0.5f, camTz));
            float zerr = Math.Max(-0.7f, Math.Min(0.7f, lz - camLogZ));
            camVz += (kz * zerr - 2f * (float)Math.Sqrt(kz) * camVz) * dt;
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
            StepHubTrace(now);
        }

        // Pulling out: the camera first rises straight up from where it is, and only slides toward the middle of the city once it is high enough,
        // so the sharp pictures round the place it leaves stay under it for as long as possible.
        bool pulling;
        float pullX, pullY;

        void AimWide()
        {
            if (!pulling) { pulling = true; pullX = camFx; pullY = camFy; }
            float t = camZ > 1.05f ? Pal.Smooth((2.2f - camZ) / 1.2f) : 1f;
            camTz = 1f; camTx = pullX * (1f - t); camTy = pullY * (1f - t); focusWant = 0f;
        }

        void AimAt(float zoom, float tx, float ty) { pulling = false; camTz = zoom; camTx = tx; camTy = ty; focusWant = 1f; }

        bool HaveTile(float cx, float cy, float z)
        {
            foreach (Level l in tiles) if (Math.Abs(l.Fx - cx) < 0.5f && Math.Abs(l.Fy - cy) < 0.5f && Math.Abs(l.Z - z) < 0.001f) return true;
            return false;
        }

        bool Queued(float cx, float cy, float z)
        {
            foreach (BakeReq r in bakeQueue) if (Math.Abs(r.Fx - cx) < 0.5f && Math.Abs(r.Fy - cy) < 0.5f && Math.Abs(r.Z - z) < 0.001f) return true;
            return false;
        }

        // Makes sure the pictures of a place (a few, each sharper than the last) are painted, one per frame, and says
        // whether they all are. The camera does not go in until they are.
        bool Prepare(float cx, float cy, float zoom, float pad) { float rz; return Prepare(cx, cy, zoom, pad, out rz); }

        // rz: how far in the camera may go for now (the sharpest picture that is painted, with all the softer ones below it)
        bool Prepare(float cx, float cy, float zoom, float pad, out float rz)
        {
            bool ready = true, broken = false;
            rz = 1f;
            foreach (float z in Ladder)
            {
                if (z >= zoom * 0.9f) break;
                if (HaveTile(cx, cy, z)) { if (!broken) rz = z * 1.45f; }
                else
                {
                    ready = false; broken = true;
                    if (!Queued(cx, cy, z)) { BakeReq r = new BakeReq(); r.Fx = cx; r.Fy = cy; r.Z = z; r.Pad = Math.Min(pad, 0.12f); lock (bakeQueue) bakeQueue.Add(r); }
                }
            }
            if (HaveTile(cx, cy, zoom)) { if (!broken) rz = zoom; }
            else
            {
                ready = false;
                if (!Queued(cx, cy, zoom)) { BakeReq r = new BakeReq(); r.Fx = cx; r.Fy = cy; r.Z = zoom; r.Pad = pad; lock (bakeQueue) bakeQueue.Add(r); }
            }
            rz = Math.Min(rz, zoom);
            return ready;
        }
        // the pictures are painted by a thread of their own, so the screen never waits for one
        System.Threading.Thread bakeThread;
        volatile BakeReq painting;
        volatile bool bakeStop;

        void DisposeTiles()
        {
            foreach (Level l in tiles) l.Bmp.Dispose();
            // a picture that is being painted is let finish before it is thrown away
            for (int i = 0; i < 2000 && painting != null; i++) System.Threading.Thread.Sleep(2);
            foreach (BakeReq r in bakeQueue) if (r.L != null) { try { r.L.Bmp.Dispose(); } catch (Exception) { } }
            tiles.Clear(); bakeQueue.Clear(); curLevel = null;
        }

        void BakeWorker()
        {
            PointF p = FramePoint();
            while (!bakeStop)
            {
                BakeReq r = null;
                lock (bakeQueue) { foreach (BakeReq q in bakeQueue) if (!q.Started) { r = q; break; } if (r != null) r.Started = true; }
                if (r == null) { System.Threading.Thread.Sleep(8); continue; }
                painting = r;
                try
                {
                    r.L = BeginBake(r.Fx, r.Fy, r.Z, p.X, p.Y, r.Pad);
                    for (int i = 0; i <= Strips && !bakeStop; i++) BakeStrip(r.L, i);
                }
                catch (Exception ex) { Program.Log(ex); }
                r.Finished = true;
                painting = null;
            }
        }

        void StepBake()
        {
            if (bakeThread == null)
            {
                bakeThread = new System.Threading.Thread(BakeWorker);
                bakeThread.IsBackground = true; bakeThread.Priority = System.Threading.ThreadPriority.BelowNormal; bakeThread.Start();
            }
            lock (bakeQueue)
            {
                while (bakeQueue.Count > 0 && bakeQueue[0].Finished) { BakeReq r = bakeQueue[0]; bakeQueue.RemoveAt(0); if (r.L != null) tiles.Add(r.L); }
            }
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
            // only the part of the picture that is on the screen is drawn
            float px0 = Math.Max(0f, (0f - tx) / k + l.PadX), py0 = Math.Max(0f, (0f - ty) / k + l.PadY);
            float px1 = Math.Min(l.Bmp.Width, (W - tx) / k + l.PadX), py1 = Math.Min(l.Bmp.Height, (H - ty) / k + l.PadY);
            if (px1 - px0 > 1f && py1 - py0 > 1f)
                g.DrawImage(l.Bmp, new RectangleF(tx + k * (px0 - l.PadX), ty + k * (py0 - l.PadY), (px1 - px0) * k, (py1 - py0) * k), new RectangleF(px0, py0, px1 - px0, py1 - py0), GraphicsUnit.Pixel);
            g.Restore(st);
        }

        // ------------------------------------------------------------------ the director

        void Direct()
        {
            double now = Secs();
            if (cur == null)
            {
                cur = Plan();
                viewT0 = now; holdT0 = 0; phase = 2;
                Realize(cur);
            }
            if (phase == 0)
            {
                AimView(cur);
                bool due = cur.Done || now - holdT0 >= cur.Dur;
                if (due)
                {
                    End(cur);
                    next = Plan();
                    phase = 1;
                }
            }
            else if (phase == 1)
            {
                // pull back out; if the view we are leaving was the plain overview there is nothing to pull out of
                bool needs = cur.Zoom > 1.05f || cur.Kind == VFollow || cur.Kind == VSweep;
                if (needs) AimWide();
                if (!needs || (camZ < 1.08f && camFocusAmt < 0.08f))
                {
                    DisposeTiles();
                    cur = next; next = null;
                    viewT0 = now; phase = 2;
                    Realize(cur);
                }
            }
            if (phase == 2)
            {
                bool there = AimView(cur);
                if (there) { phase = 0; holdT0 = now; if (cur.Kind == VFollow) cur.StageT0 = now; }
            }
        }

        // the view is over
        void End(View v)
        {
            if (v.Kind == VFollow) s.Unfollow();
        }

        // Picks what to show next.
        View Plan()
        {
            View v = new View();
            int kind;
            if (Dbg.Views.Count > 0) kind = Dbg.Views[forcedIdx++ % Dbg.Views.Count];
            else kind = VAll;
            v.Kind = kind; v.Name = ViewName[Math.Max(0, Math.Min(ViewName.Length - 1, kind))];
            v.Dur = 1e9;      // the map is a dashboard: it stays on the whole country
            recentKinds.Add(kind); if (recentKinds.Count > 3) recentKinds.RemoveAt(0);
            return v;
        }

        // the kind of view to show next: the same one is not shown twice in a row
        int ChooseKind()
        {
            double[] w = { 20, 20, 28, 22, 14 };
            if (!HaveFollowCandidate()) w[VFollow] = 0;
            for (int i = 0; i < w.Length; i++) if (recentKinds.Count > 0 && recentKinds[recentKinds.Count - 1] == i) w[i] = 0;
            if (recentKinds.Count > 1 && recentKinds[recentKinds.Count - 2] == VHub) w[VHub] *= 0.5;
            double tot = 0; foreach (double x in w) tot += x;
            if (tot <= 0) return VAll;
            double r = rnd.NextDouble() * tot;
            for (int i = 0; i < w.Length; i++) { r -= w[i]; if (r <= 0 && w[i] > 0) return i; }
            return VAll;
        }

        float Clamp(float v, float lo, float hi) { return Math.Max(lo, Math.Min(hi, v)); }

        // fills in what the view needs, at the moment it begins (a driver to follow is picked now, not earlier, so he is still on the road)
        void Realize(View v)
        {
            if (v.Kind == VFollow && !SetupFollow(v)) { v.Kind = VHub; v.Name = ViewName[VHub]; v.Dur = 14.0 + rnd.NextDouble() * 10.0; }
            if (v.Kind == VSweep && !SetupSweep(v)) { v.Kind = VDistrict; v.Name = ViewName[VDistrict]; }
            if (v.Kind == VHub) SetupHub(v);
            else if (v.Kind == VDistrict) SetupDistrict(v);
            if (Dbg.ViewSecs > 0) v.Dur = Dbg.ViewSecs;
        }

        // a station with something going on: busy connectors, a queue; for a close-up one with a good number of connectors
        int BusySite(bool bigOnly)
        {
            int best = -1; double bs = -1;
            for (int i = 0; i < s.Sites.Length; i++)
            {
                Site st = s.Sites[i];
                if (bigOnly && st.Cn.Length < 6 && s.Sites.Length > 8) continue;
                if (recentSites.Contains(i)) continue;
                if (s.AnyDetail && !st.Detail) continue;
                double sc = st.Charging * 1.0 + st.Queue.Count * 2.5 + Math.Min(3.0, st.Cn.Length * 0.1) + rnd.NextDouble() * 4.0;
                if (sc > bs) { bs = sc; best = i; }
            }
            if (best < 0) { recentSites.Clear(); best = rnd.Next(s.Sites.Length); }
            recentSites.Add(best); if (recentSites.Count > 4) recentSites.RemoveAt(0);
            return best;
        }

        float HubZoomOf(Site st)
        {
            // a big station is not shown whole: the camera comes in on a handful of its bays, so the cars and the markings are big enough to see
            float ex = Math.Min(2f * st.Hw, 46f) + 22f, ey = Math.Min(2f * st.Hh, 30f) + 12f;
            // not too close: from nearer than about 4 pixels a metre the cars and bays look wrong (and the picture is much too sharp for the map)
            float hi = 4.2f / k0, lo = 2.2f / k0;
            return Math.Max(lo, Math.Min(hi, Math.Min(Math.Max(380f, W - 470f - 640f) * 0.9f / ex, 0.6f * H / ey) / k0));
        }

        void SetupHub(View v)
        {
            int si = BusySite(true);
            Site st = s.Sites[si];
            v.Site = si;
            // on the bay that is doing the most
            Conn focus = null; float fk = -1f;
            foreach (Conn cn in st.Cn) { float sc = (cn.Car != null ? 10f + cn.Kw : 0f) + (float)rnd.NextDouble() * 6f; if (sc > fk) { fk = sc; focus = cn; } }
            if (focus != null && st.Cn.Length > 8) { v.Fx = focus.Bx - 6f; v.Fy = focus.By; } else { v.Fx = st.X - 8f; v.Fy = st.Y; }
            v.Zoom = HubZoomOf(st);
            v.Dur = 22.0 + rnd.NextDouble() * 14.0;
        }

        void SetupDistrict(View v)
        {
            int si = BusySite(false);
            Site st = s.Sites[si];
            v.Site = si;
            float keep = zs > 1.5f ? 0.99f : 0.7f;   // a single city stays clear of its edges; a country goes right to its stations
            v.Fx = Clamp(st.X, -c.HalfW * keep, c.HalfW * keep); v.Fy = Clamp(st.Y, -c.HalfH * keep, c.HalfH * keep);
            v.Zoom = (2.7f + (float)rnd.NextDouble() * 1.4f) * zs;
        }

        // ---- following a driver

        // a driver on the way to a station: a route that is long enough to see and short enough to follow
        bool HaveFollowCandidate()
        {
            foreach (Car m in s.Cars) if (m.State == 1 && m.Path != null && FollowOk(m) && (!s.AnyDetail || s.Sites[m.Site].Detail)) return true;
            return false;
        }

        bool FollowOk(Car m)
        {
            float rem = s.RemainingM(m);
            return rem > 350f && rem < 1200f && m.Site >= 0;
        }

        bool SetupFollow(View v)
        {
            Car best = null; double bs = -1;
            foreach (Car m in s.Cars)
            {
                if (m.State != 1 || m.Path == null || !FollowOk(m)) continue;
                Site st = s.Sites[m.Site];
                if (s.AnyDetail && !st.Detail) continue;
                double sc = (m.WantDc ? 6.0 : 0.0) + Math.Min(6.0, st.Cn.Length * 0.3) + (m.Soc < 0.25f ? 2.0 : 0.0) + rnd.NextDouble() * 4.0 - Math.Abs(s.RemainingM(m) - 750f) / 400.0;
                if (sc > bs) { bs = sc; best = m; }
            }
            if (best == null) return false;
            Site site = s.Sites[best.Site];
            v.F = best; v.Site = best.Site; v.Stage = 0; v.StageT0 = Secs();
            v.C1x = (best.X + site.X) / 2f; v.C1y = (best.Y + site.Y) / 2f;
            float dx = best.X - site.X, dy = best.Y - site.Y, d = (float)Math.Sqrt(dx * dx + dy * dy);
            float freeW = Math.Max(500f, W - 470f - 640f);
            v.Zoom = Clamp(freeW * 0.80f / (Math.Max(300f, d * 1.35f + 250f) * k0), 2.2f * zs, 9f * zs);
            v.HubZoom = HubZoomOf(site);
            v.Pad1 = Clamp(((d / 2f + 250f) * v.Zoom * k0) / Math.Min(W, H), 0.2f, 0.6f);
            v.Fx = v.C1x; v.Fy = v.C1y;
            v.Dur = 110.0;
            s.Follow(best);
            return true;
        }

        // ---- the road to a station

        bool SetupSweep(View v)
        {
            if (s.Sites.Length == 0) return false;
            int si = BusySite(false);
            Site st = s.Sites[si];
            // a street corner a good way off, and the way the drivers take from there
            List<int> path = null;
            for (int tries = 0; tries < 40 && path == null; tries++)
            {
                int n = s.G.CarNodes[rnd.Next(s.G.CarNodes.Count)];
                float dx = s.G.NX[n] - st.X, dy = s.G.NY[n] - st.Y, d = (float)Math.Sqrt(dx * dx + dy * dy);
                if (d < 900f || d > 1800f) continue;
                List<int> p = s.G.Path(n, st.Node, 1);
                if (p != null && s.G.PathLength(p) > 1000f && s.G.PathLength(p) < 2600f) path = p;
            }
            if (path == null) return false;
            v.Route = new List<PointF>();
            float minx = 1e9f, maxx = -1e9f, miny = 1e9f, maxy = -1e9f;
            foreach (int n in path)
            {
                v.Route.Add(new PointF(s.G.NX[n], s.G.NY[n]));
                minx = Math.Min(minx, s.G.NX[n]); maxx = Math.Max(maxx, s.G.NX[n]); miny = Math.Min(miny, s.G.NY[n]); maxy = Math.Max(maxy, s.G.NY[n]);
            }
            v.RouteLen = s.G.PathLength(path);
            v.Site = si; v.Cx = (minx + maxx) / 2f; v.Cy = (miny + maxy) / 2f;
            v.Zoom = 2.6f * zs;
            float kk = v.Zoom * k0;
            v.Pad = Clamp(Math.Max(((maxx - minx) / 2f + 200f) * kk / W, ((maxy - miny) / 2f + 200f) * kk / H), 0.25f, 0.6f);
            v.SweepSpeed = v.RouteLen / (13f + (float)rnd.NextDouble() * 6f);
            v.Dur = v.RouteLen / v.SweepSpeed + 4.0;
            v.Fx = v.Route[0].X; v.Fy = v.Route[0].Y;
            return true;
        }

        PointF Along(List<PointF> route, float d)
        {
            if (route.Count == 0) return new PointF(0f, 0f);
            if (d <= 0f) return route[0];
            for (int i = 1; i < route.Count; i++)
            {
                float dx = route[i].X - route[i - 1].X, dy = route[i].Y - route[i - 1].Y, len = (float)Math.Sqrt(dx * dx + dy * dy);
                if (d <= len) { float u = len < 0.01f ? 0f : d / len; return new PointF(route[i - 1].X + dx * u, route[i - 1].Y + dy * u); }
                d -= len;
            }
            return route[route.Count - 1];
        }

        // ---- the camera for the view on the screen; true once it has got there

        bool AimView(View v)
        {
            double now = Secs();
            switch (v.Kind)
            {
                case VAll:
                    AimWide();
                    return camZ < 1.1f;
                case VDistrict:
                case VHub:
                    {
                        float rz;
                        bool ok = Prepare(v.Fx, v.Fy, v.Zoom, 0.15f, out rz);
                        if (rz < 1.3f) { AimWide(); return false; }
                        AimAt(rz, v.Fx, v.Fy);
                        return ok && Math.Abs(camLogZ - Math.Log(v.Zoom)) < 0.1;
                    }
                case VSweep:
                    {
                        bool ok = Prepare(v.Cx, v.Cy, v.Zoom, v.Pad);
                        if (!ok) { AimWide(); return false; }
                        float d = phase == 0 ? (float)(now - holdT0) * v.SweepSpeed : 0f;
                        PointF q = Along(v.Route, d);
                        AimAt(v.Zoom, q.X, q.Y);
                        if (phase == 0 && d >= v.RouteLen + v.SweepSpeed * 2.5f) v.Done = true;
                        return Math.Abs(camLogZ - Math.Log(v.Zoom)) < 0.1 && Math.Abs(camFx - q.X) * k0 * camZ < 60f;
                    }
                case VFollow:
                    return AimFollow(v, now);
            }
            return true;
        }

        bool AimFollow(View v, double now)
        {
            Car m = v.F; Site st = s.Sites[v.Site];
            if (m == null) { v.Done = true; return true; }
            if (v.Stage == 0)
            {
                bool ok = Prepare(v.C1x, v.C1y, v.Zoom, v.Pad1);
                if (!ok) { AimWide(); return false; }
                // both the driver and the station are in the picture, and the camera slides to the station as he gets there
                float tx = (m.X + st.X) / 2f, ty = (m.Y + st.Y) / 2f;
                AimAt(v.Zoom, tx, ty);
                bool ready2 = Prepare(st.X - 8f, st.Y, v.HubZoom, 0.15f);
                if (phase == 0 && (m.State >= 2 || s.RemainingM(m) < 300f) && ready2) { v.Stage = 1; v.StageT0 = now; }
                else if (phase == 0 && now - v.StageT0 > 90.0) v.Done = true;
                return Math.Abs(camLogZ - Math.Log(v.Zoom)) < 0.15;
            }
            Prepare(st.X - 8f, st.Y, v.HubZoom, 0.15f);
            AimAt(v.HubZoom, st.X - 8f, st.Y);
            if (m.State >= 3 && m.State <= 4) v.Seen = true;
            if (v.Stage == 1)
            {
                if (v.Seen && (m.State == 5 || m.State == 0)) { v.Stage = 2; v.StageT0 = now; }
                else if (m.State == 4 && now - v.StageT0 > 42.0) { v.Stage = 2; v.StageT0 = now; }
                else if (now - v.StageT0 > 70.0) v.Done = true;
            }
            else if (now - v.StageT0 > 4.0) v.Done = true;
            return true;
        }

        // ------------------------------------------------------------------ drawing

        static readonly bool PrfOn = Environment.GetEnvironmentVariable("CHARGELOCK_PROF") != null;
        readonly double[] prfD = new double[24];
        int prfFrames;
        static readonly string[] PartNames = { "DrawGlow(g);", "DrawRoutes(g, kk);", "DrawCars(g, kk);", "DrawSites(g, kk);", "DrawAlerts(g);", "DrawPulses(g);", "DrawHubDetail(g, kk);", "DrawFocus(g, kk);", "DrawLens(g);", "DrawTitle(g);", "DrawViewCard(g);", "DrawScale(g, kk);", "f.DrawLockBox(g);", "f.DrawFeed(g, s.Feed, CHARGING  //  LIVE EVENTS, 36, H - 36 - (9 * 19 + 50), 760, 9);", "DrawNetwork(g);", "f.DrawHud(g);", "DrawIssues(g);", "DrawOpsPanel(g);" };

        // one part of the picture, timed when CHARGELOCK_PROF is set
        void Part(int i, Graphics g, Action a)
        {
            if (!PrfOn) { Gfx.Part(g, a); return; }
            System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
            Gfx.Part(g, a);
            prfD[i] += sw.Elapsed.TotalMilliseconds;
            if (i == 0 && (++prfFrames % 150) == 0)
            {
                System.Text.StringBuilder sb = new System.Text.StringBuilder("frames " + prfFrames + "\r\n");
                for (int k = 0; k < PartNames.Length; k++) sb.AppendLine(PartNames[k].PadRight(28) + (prfD[k] / prfFrames).ToString("0.00") + " ms");
                System.IO.File.WriteAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "chargelock_draw.txt"), sb.ToString());
            }
        }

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
            taken.Add(new RectangleF(W - 480f, 100f, 460f, cur != null && (cur.Kind == VHub || cur.Kind == VFollow) ? 560f : 330f));   // the card for the view
            taken.Add(new RectangleF(W - 480f, H - 250f, 460f, 220f));          // the network box
            taken.Add(new RectangleF(W - 480f, 370f, 460f, 304f));              // the incident response panel
            taken.Add(new RectangleF(30f, H - 36f - (9 * 19 + 50) - 36f, 790f, 9 * 19 + 90));   // the live events
            taken.Add(new RectangleF((640f + (W - 480f)) / 2f - 330f, 30f, 660f, 100f));        // the title of the view
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Part(0, g, delegate { DrawGlow(g); });
            Part(1, g, delegate { DrawRoutes(g, kk); });
            Part(2, g, delegate { DrawCars(g, kk); });
            Part(3, g, delegate { DrawSites(g, kk); });
            Part(4, g, delegate { DrawAlerts(g); });
            Part(16, g, delegate { DrawIssues(g); });
            Part(5, g, delegate { DrawPulses(g); });
            Part(6, g, delegate { DrawHubDetail(g, kk); });
            Part(7, g, delegate { DrawFocus(g, kk); });
            Part(8, g, delegate { DrawLens(g); });
            Part(9, g, delegate { DrawTitle(g); });
            Part(10, g, delegate { DrawViewCard(g); });
            Part(17, g, delegate { DrawOpsPanel(g); });
            Part(11, g, delegate { DrawScale(g, kk); });
            Part(12, g, delegate { f.DrawLockBox(g); });
            Part(13, g, delegate { f.DrawFeed(g, s.Feed, "CHARGING  //  LIVE EVENTS", 36, H - 36 - (9 * 19 + 50), 760, 9); });
            Part(14, g, delegate { DrawNetwork(g); });
            Part(15, g, delegate { f.DrawHud(g); });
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

        static string Clip(string t, int n) { return Sim.Clip(t, n); }
        static string N0(double v) { return Math.Round(v).ToString("N0", CultureInfo.InvariantCulture); }

        // a soft glow under every station that is delivering, bigger and hotter for more power
        readonly List<Site> glowList = new List<Site>();
        readonly Dictionary<long, int> glowCells = new Dictionary<long, int>();
        readonly Dictionary<long, int> ringCells = new Dictionary<long, int>();

        void DrawGlow(Graphics g)
        {
            if (zn > 6f) return;
            // with thousands of stations only the busiest in each part of the country glow (a few per cell of the map), so that the
            // middle and the south light up as much as the cities do, unless the camera is close
            double thr = zn < 1.3f ? 11.0 : zn < 2.5f ? 8.0 : 5.0;
            float cell = zn < 1.3f ? 22000f : zn < 2.5f ? 9000f : 3500f;
            int cap = zn < 1.3f ? 2 : zn < 2.5f ? 3 : 6;
            glowList.Clear();
            foreach (Site st in s.Sites)
            {
                if (st.X < vx0 || st.X > vx1 || st.Y < vy0 || st.Y > vy1) continue;
                if (st.LoadKw + st.QN * 15.0 >= thr) glowList.Add(st);
            }
            glowList.Sort(delegate (Site a, Site b) { return (b.LoadKw + b.QN * 15.0).CompareTo(a.LoadKw + a.QN * 15.0); });
            glowCells.Clear();
            int glows = 0;
            foreach (Site st in glowList)
            {
                long ck = ((long)(int)Math.Floor(st.X / cell) << 32) ^ (uint)(int)Math.Floor(st.Y / cell);
                int have; glowCells.TryGetValue(ck, out have);
                if (have >= cap) continue;
                glowCells[ck] = have + 1;
                if (++glows > 90) break;
                double kw = st.LoadKw + st.QN * 15.0;
                double inten = Math.Max(0.4, Math.Min(1.0, Math.Sqrt(kw / Math.Max(60.0, st.LimitKw * 0.8))));
                PointF p = S(st.X, st.Y);
                float rM = 110f + 28f * (float)Math.Sqrt(st.Cn.Length);
                float r = Math.Min(150f * Math.Max(1f, zn * 0.8f), rM * camZ * k0 * (0.55f + 0.45f * (float)inten));
                Color hot = Pal.Lerp(Pal.Charging, Pal.Plugging, inten);
                g.SmoothingMode = SmoothingMode.HighSpeed;
                g.FillEllipse(Ink.B(Pal.Af(0.10, hot)), p.X - r * 0.6f, p.Y - r * 0.6f, r * 1.2f, r * 1.2f);
            }
            g.SmoothingMode = SmoothingMode.AntiAlias;
        }

        // ---- the way the drivers take to a station

        void DrawRoutes(Graphics g, float kk)
        {
            int stride = zn < 1.5f ? 6 : zn < 5f ? 2 : 1;
            for (int i = 0; i < s.Cars.Length; i++)
            {
                Car m = s.Cars[i];
                if (m.State != 1 || m.Path == null) continue;
                if (m != s.Followed && stride > 1 && (m.Id % stride) != 0) continue;     // from far out a few of the ways are enough
                if (m.X < vx0 || m.X > vx1 || m.Y < vy0 || m.Y > vy1) { if (zn > 1.5f) continue; }
                PointF p = S(m.X, m.Y);
                int n = Math.Min(m.Path.Count - m.PathI, 70);
                if (n < 1) continue;
                PointF[] route = new PointF[n + 1];
                route[0] = p;
                for (int k = 0; k < n; k++) { int node = m.Path[m.PathI + k]; route[k + 1] = S(s.G.NX[node], s.G.NY[node]); }
                bool foll = m == s.Followed;
                g.DrawLines(Ink.P(Pal.Af(foll ? 0.8 : 0.34, Pal.Cyan), foll ? 2.4f : 1.3f), route);
            }
        }

        // ---- the stations

        int siteFrame; List<int> visOrder;

        void DrawSites(Graphics g, float kk)
        {
            float ms = Ms();
            // the stations on the screen, the busiest first
            List<int> vis = new List<int>();
            for (int i = 0; i < s.Sites.Length; i++)
            {
                Site st = s.Sites[i];
                if (st.X < vx0 || st.X > vx1 || st.Y < vy0 || st.Y > vy1) continue;
                if (HubDetailAmount(st, kk) > 0.5f) continue;
                vis.Add(i);
            }
            if ((siteFrame++ % 8) == 0 || visOrder == null || visOrder.Count != vis.Count)
            {
                vis.Sort(delegate (int a, int b) { return (s.Sites[b].LoadKw + s.Sites[b].QN * 30.0).CompareTo(s.Sites[a].LoadKw + s.Sites[a].QN * 30.0); });
                visOrder = new List<int>(vis);
            }
            else vis = visOrder.FindAll(delegate (int i) { Site q = s.Sites[i]; return q.X >= vx0 && q.X <= vx1 && q.Y >= vy0 && q.Y <= vy1 && HubDetailAmount(q, kk) <= 0.5f; });
            // a few thousand stations cannot all be drawn as rings: the busiest are, the rest are a dot coloured by how busy they are
            int ringBudget = zn >= 5f ? 160 : zn >= 2.5f ? 110 : zn >= 1.4f ? 60 : 26;
            List<RectangleF>[] dots = new List<RectangleF>[6];
            for (int k = 0; k < dots.Length; k++) dots[k] = new List<RectangleF>();
            int rank = 0;
            // the rings too are shared out over the country: a few to a cell of the map, the busiest first
            float rcell = zn >= 5f ? 4000f : zn >= 2.5f ? 9000f : zn >= 1.4f ? 14000f : 24000f;
            int rcap = zn >= 5f ? 6 : zn >= 2.5f ? 3 : zn >= 1.4f ? 2 : 1;
            ringCells.Clear();
            for (int ti = 0; ti < vis.Count; ti++)
            {
                int i = vis[ti];
                Site st = s.Sites[i];
                bool followed = cur != null && cur.Site == i && cur.Kind != VAll;
                bool ring = followed;
                if (!ring && rank < ringBudget && (st.Cn.Length >= 3 || zn >= 2.5f))
                {
                    long ck = ((long)(int)Math.Floor(st.X / rcell) << 32) ^ (uint)(int)Math.Floor(st.Y / rcell);
                    int have; ringCells.TryGetValue(ck, out have);
                    if (have < rcap) { ringCells[ck] = have + 1; ring = true; }
                }
                PointF p = S(st.X, st.Y);
                if (!ring)
                {
                    double fr = st.Cn.Length > 0 ? (double)st.Busy / st.Cn.Length : 0.0;
                    int lv = Math.Max(0, Math.Min(5, (int)Math.Floor(fr * 5.999)));
                    float d = Math.Max(2.4f, (1.4f + 0.5f * (float)Math.Sqrt(st.Cn.Length)) * ms);
                    dots[lv].Add(new RectangleF(p.X - d / 2f, p.Y - d / 2f, d, d));
                    continue;
                }
                float r = (6f + 1.9f * (float)Math.Sqrt(st.Cn.Length)) * ms;
                DrawStationMarker(g, st, p, r);
                rank++;
                bool label = (zn > 1.9f && st.Cn.Length >= 2 && rank <= 120) || zn > 3.5f || (rank <= 6) || (st.Cn.Length >= 12 && zn > 0.9f && rank <= 40) || followed;
                if (label)
                {
                    string nm = (zn > 1.5f || rank <= 6 || st.Cn.Length >= 12 ? Clip(st.Title, 24) + "  " : "") + st.Busy + "/" + st.Cn.Length + "  " + (int)st.LoadKw + " KW" + (st.QN > 0 ? "  Q" + st.QN : "");
                    TextBox(g, nm, look.Tiny, Pal.Lerp(Pal.Pale, Pal.Busy(st.Cn.Length > 0 ? (double)st.Busy / st.Cn.Length : 0), 0.35), p.X + r + 6f, p.Y - 7f, 1f);
                }
            }
            SmoothingMode sm = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.HighSpeed;
            for (int k = 0; k < dots.Length; k++)
            {
                if (dots[k].Count == 0) continue;
                g.FillRectangles(Ink.B(Pal.Af(k == 0 ? 0.55 : 0.9, Pal.Busy((k + 0.5) / 6.0))), dots[k].ToArray());
            }
            g.SmoothingMode = sm;
        }

        // a ring of the connectors, each coloured by its state, and the number of drivers waiting
        void DrawStationMarker(Graphics g, Site st, PointF p, float r)
        {
            int n = st.Cn.Length;
            g.FillEllipse(Ink.B(Pal.Af(0.62, Pal.Black)), p.X - r - 2.5f, p.Y - r - 2.5f, r * 2f + 5f, r * 2f + 5f);
            float w = Math.Max(2.4f, r * 0.40f);
            float rr = r - w / 2f + 0.5f;
            if (n <= 8)
            {
                float step = 360f / n, gap = n > 1 ? Math.Min(14f, step * 0.3f) : 0f;
                for (int j = 0; j < n; j++)
                {
                    Conn cn = st.Cn[j];
                    Color col = ConnColor(cn);
                    float a0 = -90f + j * step + gap / 2f, sw = step - gap;
                    Gfx.Arc(g, Ink.P(Pal.Af(cn.Car == null && cn.State == 0 ? 0.42 : 1.0, col), w), p.X - rr, p.Y - rr, rr * 2f, rr * 2f, a0, sw);
                }
            }
            else
            {
                // many connectors: the ring is shared out by how many are in each state
                int[] cnt = new int[4];
                foreach (Conn cn in st.Cn) { if (cn.State == 2) cnt[3]++; else if (cn.Car != null && cn.Car.State == 4) cnt[0]++; else if (cn.Car != null) cnt[1]++; else cnt[2]++; }
                Color[] cols = { Pal.Charging, Pal.Plugging, Pal.Free, Pal.Fault };
                float a = -90f;
                for (int k = 0; k < 4; k++)
                {
                    float sw = 360f * cnt[k] / n;
                    if (sw < 0.5f) continue;
                    Gfx.Arc(g, Ink.P(Pal.Af(k == 2 ? 0.42 : 1.0, cols[k]), w), p.X - rr, p.Y - rr, rr * 2f, rr * 2f, a, Math.Max(0.6f, sw - 1.5f));
                    a += sw;
                }
            }
            // the kind in the middle: a purple dot for a station with fast chargers, a light blue one for slow ones only
            float dr = Math.Max(1.8f, r * 0.22f);
            g.FillEllipse(Ink.B(st.DcCount > 0 ? Pal.Dc : Pal.Ac), p.X - dr, p.Y - dr, dr * 2f, dr * 2f);
            if (st.QN > 0)
            {
                float bx = p.X + r * 0.75f, by = p.Y - r * 1.05f, bw = 5f + 3.5f * st.QN.ToString().Length;
                g.FillRectangle(Ink.B(Pal.Queued), bx, by - 5f, bw + 8f, 12f);
                Ink.T(g, st.QN.ToString(), look.Lab, Pal.Black, bx + 4f, by - 5f);
            }
        }

        static Color ConnColor(Conn cn)
        {
            if (cn.State == 2) return Pal.Fault;
            if (cn.Car == null) return Pal.Free;
            return cn.Car.State == 4 ? Pal.Charging : Pal.Plugging;
        }

        // a ring where a session starts (green) or ends (blue)
        void DrawPulses(Graphics g)
        {
            float ms = Ms(); DateTime now = DateTime.UtcNow;
            foreach (Pulse pl in s.Pulses)
            {
                Site st = s.Sites[pl.Site];
                if (st.X < vx0 || st.X > vx1 || st.Y < vy0 || st.Y > vy1) continue;
                double a = (now - pl.T0).TotalSeconds / 2.6;
                if (a < 0 || a > 1) continue;
                PointF p = S(st.X, st.Y);
                float r = (10f + (float)a * 60f) * ms * (zn > 6f ? 0.4f : 1f);
                Color pc = pl.Kind == 0 ? Pal.Free : Pal.Charging;
                g.DrawEllipse(Ink.P(Pal.Af((1.0 - a) * 0.8, pc), 1.6f), p.X - r, p.Y - r, r * 2f, r * 2f);
            }
        }

        // ---- the drivers

        // every driver is a dot (no car pictures: there are thousands of them, and a dot says as much)
        readonly List<RectangleF>[] carDots = { new List<RectangleF>(), new List<RectangleF>(), new List<RectangleF>(), new List<RectangleF>(), new List<RectangleF>(), new List<RectangleF>() };

        void DrawCars(Graphics g, float kk)
        {
            float k = camZ * k0;
            foreach (List<RectangleF> l in carDots) l.Clear();
            float basic = kk > 0.3f ? 3.6f : 2.8f;
            foreach (Car m in s.Cars)
            {
                if (m.X < vx0 || m.X > vx1 || m.Y < vy0 || m.Y > vy1) continue;
                if (m.State == 4 && kk < 0.75f) continue;                    // charging: the station marker shows it
                float sx = camAx + k * (m.X - camFx), sy = camAy - k * (m.Y - camFy);
                float sz = m.State == 1 ? 5.4f : m.State == 0 ? basic : 4.4f;
                carDots[m.State].Add(new RectangleF(sx - sz / 2f, sy - sz / 2f, sz, sz));
            }
            // a short streak behind each driver that is moving: from far away this is what shows that anything moves
            using (System.Drawing.Drawing2D.GraphicsPath tail0 = new System.Drawing.Drawing2D.GraphicsPath(), tail1 = new System.Drawing.Drawing2D.GraphicsPath())
            {
                foreach (Car m in s.Cars)
                {
                    if ((m.State != 0 && m.State != 1) || m.X < vx0 || m.X > vx1 || m.Y < vy0 || m.Y > vy1 || m.Cur < 1f) continue;
                    float sx = camAx + k * (m.X - camFx), sy = camAy - k * (m.Y - camFy);
                    float len = Math.Min(16f, 5f + m.Cur * 0.55f);
                    System.Drawing.Drawing2D.GraphicsPath tp = m.State == 1 ? tail1 : tail0;
                    tp.StartFigure(); tp.AddLine(sx - m.Vx * len, sy + m.Vy * len, sx, sy);
                }
                SmoothingMode sm0 = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.HighSpeed;
                if (tail0.PointCount > 1) g.DrawPath(Ink.P(Pal.Af(0.45, Color.FromArgb(140, 175, 220)), 1.2f), tail0);
                if (tail1.PointCount > 1) g.DrawPath(Ink.P(Pal.Af(0.8, Pal.Cyan), 1.6f), tail1);
                g.SmoothingMode = sm0;
            }
            Color[] col = { Pal.Af(0.75, Color.FromArgb(140, 175, 220)), Pal.Cyan, Pal.Queued, Pal.Plugging, Pal.Charging, Pal.Af(0.9, Pal.Free) };
            SmoothingMode sm = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.HighSpeed;
            for (int i = 0; i < carDots.Length; i++) if (carDots[i].Count > 0) g.FillRectangles(Ink.B(col[i]), carDots[i].ToArray());
            g.SmoothingMode = sm;
        }

        // the driver the dashboards follow, and the one the camera follows
        void DrawFocus(Graphics g, float kk)
        {
            Car m = s.Followed;
            if (m == null || m.State < 1 || m.State > 5) return;
            if (m.X < vx0 || m.X > vx1 || m.Y < vy0 || m.Y > vy1) return;
            PointF p = S(m.X, m.Y);
            double t = Secs();
            Brackets(g, Pal.Cyan, p.X, p.Y, Math.Max(11f, 2.6f * kk) + (float)(1.6 * Math.Sin(t * 6.0)));
            TextBox(g, m.Plate + "  " + (int)Math.Round(m.Soc * 100f) + "%", look.Tiny, Pal.Cyan, p.X + Math.Max(13f, 2.6f * kk) + 6f, p.Y - 22f, 1f);
        }

        static void Brackets(Graphics g, Color col, float x, float y, float h)
        {
            float k = Math.Max(4f, h * 0.45f);
            Pen p = Ink.P(col, 1.8f);
            g.DrawLines(p, new[] { new PointF(x - h, y - h + k), new PointF(x - h, y - h), new PointF(x - h + k, y - h) });
            g.DrawLines(p, new[] { new PointF(x + h - k, y - h), new PointF(x + h, y - h), new PointF(x + h, y - h + k) });
            g.DrawLines(p, new[] { new PointF(x - h, y + h - k), new PointF(x - h, y + h), new PointF(x - h + k, y + h) });
            g.DrawLines(p, new[] { new PointF(x + h - k, y + h), new PointF(x + h, y + h), new PointF(x + h, y + h - k) });
        }

        // ---- a lens, a scale, a title

        // viewfinder corners and a readout of where the satellite is looking
        void DrawLens(Graphics g)
        {
            float zf = LensAmount();
            if (zf <= 0.02f) return;
            if (zf < 0.6f || W < 1600) return;
            float zr = Pal.Smooth((zf - 0.6f) / 0.4f);
            double lat = c.Lat(camFy), lon = c.Lon(camFx);
            double metres = 1.0 / (k0 * camZ);
            CultureInfo ci = CultureInfo.InvariantCulture;
            string[] rd = {
                "POSITION",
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

        // the title of the view, top middle, for the first few seconds of it
        void DrawTitle(Graphics g)
        {
            if (cur == null || phase == 1) return;
            double age = Secs() - viewT0;
            if (age < 0 || age > 7.5) return;
            float a = Pal.Smooth((float)(age / 0.8)) * (1f - Pal.Smooth((float)((age - 6.0) / 1.5)));
            if (a < 0.03f) return;
            string l1 = cur.Name;
            string l2 = TitleDetail();
            float bw = Math.Max(g.MeasureString(l1, look.Mid).Width, g.MeasureString(l2, look.Small).Width) + 40f, bh = 64f;
            float cx = (640f + (W - 480f)) / 2f, x = cx - bw / 2f, y = 40f;
            Hud.Panel(g, x, y, bw, bh, Pal.Cyan, a, 14f);
            Ink.T(g, l1, look.Mid, Pal.Af(a, Pal.Cyan), x + 18f, y + 8f);
            Ink.T(g, l2, look.Small, Pal.Af(a, Pal.Pale), x + 18f, y + 36f);
        }

        string TitleDetail()
        {
            switch (cur.Kind)
            {
                case VAll: return N0(s.Sites.Length) + " STATIONS  //  " + N0(s.ConnTotal) + " CHARGE POINTS  //  " + N0(s.ChargingNow) + " OF " + N0(Sim.FleetDrivers) + " DRIVERS CHARGING";
                case VDistrict: return cur.Site >= 0 ? "AROUND " + Clip(s.Sites[cur.Site].Title, 30) : "";
                case VHub: return cur.Site >= 0 ? s.Sites[cur.Site].Id + "  " + Clip(s.Sites[cur.Site].Title, 30) + "  " + s.Sites[cur.Site].Cn.Length + " CONNECTORS" : "";
                case VFollow: return cur.F != null ? cur.F.Plate + "  //  " + cur.F.Model + "  //  BATTERY " + (int)Math.Round(cur.F.Soc * 100f) + "%" : "";
                default: return cur.Site >= 0 ? "DRIVERS HEADING FOR " + Clip(s.Sites[cur.Site].Title, 28) : "";
            }
        }
    }
}
