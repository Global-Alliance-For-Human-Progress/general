// The map under the globe. One person (on foot or in a car) is picked, and the camera comes down to them from the
// globe in one continuous zoom: the world, the region, the city and the street. It is one map at every scale (MapPainter):
// the pictures for the whole zoom are painted ahead of time in a background thread, each at its own scale, and the
// camera blends from one to the next, so the land never changes, it only gets sharper. The camera stays on them while the
// Machine tracks them and breaks into their phone, then goes back up the same way. The people and streets are made up.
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
        public float Fx, Fy, Z, Ax, Ay;   // the map point it is centred on (metres east and north of the origin), its scale in pixels a metre, and where on the screen that point sits
        public int PadX, PadY;            // the margin round the screen
    }

    class SatScene : Scene
    {
        readonly SaverForm f;
        readonly Watch w;
        readonly Globe gl;
        readonly WorldData world;
        readonly City c;
        readonly Look look;
        readonly int W, H;
        readonly Random rnd = new Random(Guid.NewGuid().GetHashCode());

        // what is being followed
        public readonly int Kind;         // 0 on foot, 1 in a car
        readonly double lat0, lon0, cosL0;
        readonly double mx0, my0;         // the origin in Mercator metres
        readonly Mover subM;
        Target subT;
        public double SubjectLat, SubjectLon;

        // the camera: metres east and north of the origin, and pixels a metre (it zooms by easing the logarithm)
        float camLogP, camFx, camFy, camVx, camVy, camP;
        readonly float ppm0, ppmTrack, lp0, lpTrack;
        DateTime camLast;
        bool camReady;
        readonly List<Level> tiles = new List<Level>();
        readonly List<float[]> bakeQueue = new List<float[]>();   // pictures to paint: scale, centre x, centre y, padding
        readonly Font bakeSmall, bakeTiny;      // the painting thread has its own fonts
        readonly MapPainter painter;
        volatile Level bakeDone;
        volatile bool bakeBusy, disposed;
        int prefetchTotal, baked;
        bool Baking { get { return bakeBusy || bakeQueue.Count > 0; } }

        // the flight
        public int Phase;                 // 0 getting the pictures ready, 1 waiting at the globe's scale, 2 coming down, 3 following, 4 going back up, 5 done
        DateTime phaseStart;
        readonly double descendSecs, ascendSecs;
        bool picked;
        float ascendFrom;

        readonly SolidBrush shadowBrush;

        // follow someone (on foot or in a car) in the city of this watch, coming down from the globe at startPpm pixels a metre
        public SatScene(SaverForm form, Globe globe, Watch watch, int kind, float startPpm)
        {
            f = form; gl = globe; w = watch; world = globe.W; c = w.City; look = form.Look; W = form.W; H = form.H;
            Kind = kind;
            shadowBrush = new SolidBrush(Color.FromArgb(110, 0, 0, 0));
            bakeSmall = new Font(look.Small.FontFamily, look.Small.Size, look.Small.Style);
            bakeTiny = new Font(look.Tiny.FontFamily, look.Tiny.Size, look.Tiny.Style);

            ppm0 = startPpm;
            lat0 = c.Lat0; lon0 = c.Lon0; cosL0 = c.CosL0; mx0 = c.Mx0; my0 = c.My0;
            subM = ChooseMover();
            ppmTrack = kind == 1 ? 4.5f : 6.0f;
            SubjectLat = c.Lat(subM.Y); SubjectLon = c.Lon(subM.X);
            lp0 = (float)Math.Log(ppm0); lpTrack = (float)Math.Log(ppmTrack);
            camLogP = lp0; camP = ppm0;
            camFx = subM.X; camFy = subM.Y;
            descendSecs = Math.Max(5.5, (lpTrack - lp0) / 1.0);
            ascendSecs = Math.Max(4.5, (lpTrack - lp0) / 1.2);
            painter = new MapPainter(world, gl.CityOf, lat0, lon0, W, H, bakeSmall, bakeTiny, (float)(2 * Math.PI * ppm0 * Merc.R / 4096.0));
            Prefetch();
        }

        // let go of the pictures when the scene is left
        public void Dispose()
        {
            disposed = true;
            foreach (Level l in tiles) l.Bmp.Dispose();
            tiles.Clear(); bakeQueue.Clear();
        }

        // a person or car to follow: moving, near the middle of the city
        Mover ChooseMover()
        {
            Mover[] arr = Kind == 1 ? w.Cars : w.Peds;
            Mover best = null; float bd = float.MaxValue;
            for (int i = 0; i < 300; i++)
            {
                Mover m = arr[rnd.Next(arr.Length)];
                if (m.Frozen || m.Cat != 0) continue;
                float d = (float)Math.Sqrt(m.X * m.X + m.Y * m.Y);
                if (d > 1300f) continue;
                float score = d + (Kind == 1 && m.Cur < 3f ? 400f : 0f) + rnd.Next(300);
                if (score < bd) { bd = score; best = m; }
            }
            if (best == null) best = arr[0];
            return best;
        }

        // the pictures for the whole zoom, from the globe's scale to the street, all centred where the camera comes down
        void Prefetch()
        {
            float fx = subM.X, fy = subM.Y;
            int n = Math.Max(2, (int)Math.Ceiling(Math.Log(ppmTrack / ppm0) / Math.Log(2.0)));
            float r = (float)Math.Pow(ppmTrack / ppm0, 1.0 / n);
            for (int k = 0; k <= n; k++)
            {
                float ppm = k == n ? ppmTrack : ppm0 * (float)Math.Pow(r, k);
                bakeQueue.Add(new float[] { ppm, fx, fy, k == n ? 0.3f : 0.12f });
            }
            prefetchTotal = bakeQueue.Count;
        }

        // all the pictures for the zoom are painted
        public bool Ready { get { return baked >= prefetchTotal && !bakeBusy; } }

        public void StartDescent() { if (Phase <= 1) { Phase = 2; phaseStart = DateTime.UtcNow; } }
        public bool Done { get { return Phase >= 5; } }
        // where the subject is now
        public double CurLat { get { return c.Lat(subM.Y); } }
        public double CurLon { get { return c.Lon(subM.X); } }
        public bool AtGlobe { get { return Phase == 1 || Phase >= 5; } }

        PointF Anchor() { return new PointF(W * 0.5f, H * 0.5f); }

        // ------------------------------------------------------------------ the pictures

        static float Smooth(float x) { x = Math.Max(0f, Math.Min(1f, x)); return x * x * (3f - 2f * x); }

        // a place on the earth (latitude, longitude) as a point on the flat map
        bool FlatPt(double lat, double lon, out PointF p)
        {
            PointF a = Anchor();
            double kk = camP * cosL0;
            double mxc = mx0 + camFx / cosL0, myc = my0 + camFy / cosL0;
            p = new PointF((float)(a.X + kk * (Merc.XD(lon) - mxc)), (float)(a.Y - kk * (Merc.YD(lat) - myc)));
            return p.X > -200 && p.X < W + 200 && p.Y > -200 && p.Y < H + 200;
        }

        PointF S(float x, float y) { PointF a = Anchor(); return new PointF(a.X + camP * (x - camFx), a.Y - camP * (y - camFy)); }

        bool HasTile(float ppm, float fx, float fy, float margin)
        {
            PointF a = Anchor();
            foreach (Level l in tiles)
            {
                if (Math.Abs(l.Z - ppm) > 0.005f * ppm) continue;
                if (SlackAt(l, fx, fy, ppm, a.X, a.Y) > margin) return true;
            }
            return false;
        }

        // how far inside the picture's edge the screen is (negative: the picture's edge would show)
        float SlackAt(Level l, float fx, float fy, float ppm, float ax, float ay)
        {
            float k = ppm / l.Z;
            float dx = ax + ppm * (l.Fx - fx) - k * l.Ax, dy = ay - ppm * (l.Fy - fy) - k * l.Ay;
            float qx0 = -dx / k, qx1 = (W - dx) / k, qy0 = -dy / k, qy1 = (H - dy) / k;
            return Math.Min(Math.Min(qx0 + l.PadX, l.PadX + W - qx1), Math.Min(qy0 + l.PadY, l.PadY + H - qy1));
        }

        // pictures are painted by a background thread, one at a time, so the screen never stops while one is made
        void StepBake()
        {
            Level done = bakeDone;
            if (done != null)
            {
                bakeDone = null; bakeBusy = false; baked++;
                if (disposed) done.Bmp.Dispose();
                else
                {
                    tiles.Add(done);
                    while (tiles.Count > 20) { tiles[0].Bmp.Dispose(); tiles.RemoveAt(0); }
                }
            }
            if (bakeBusy || bakeQueue.Count == 0) return;
            float[] q = bakeQueue[0];
            bakeQueue.RemoveAt(0);
            PointF a = Anchor();
            bakeBusy = true;
            System.Threading.Thread th = new System.Threading.Thread(delegate ()
            {
                try
                {
                    System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
                    int padX = (int)(W * q[3]), padY = (int)(H * q[3]);
                    Bitmap bmp = painter.Paint(q[1], q[2], q[0], a.X, a.Y, q[3]);
                    Level l = new Level();
                    l.Bmp = bmp; l.Fx = q[1]; l.Fy = q[2]; l.Z = q[0]; l.Ax = a.X; l.Ay = a.Y; l.PadX = padX; l.PadY = padY;
                    bakeDone = l;
                    if (Environment.GetEnvironmentVariable("HL_BAKELOG") != null) System.IO.File.AppendAllText(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "bake.log"), "ppm " + q[0].ToString("0.0000", CultureInfo.InvariantCulture) + " " + sw.ElapsedMilliseconds + " ms\r\n");   // test only
                }
                catch (Exception ex)
                {
                    try { System.IO.File.AppendAllText(System.IO.Path.Combine(Program.SettingsDir, "error.log"), DateTime.Now.ToString("s") + "  map picture failed: " + ex + "\r\n\r\n"); } catch (Exception) { }
                    bakeBusy = false; baked++;
                }
            });
            th.IsBackground = true;
            th.Start();
        }

        // The two pictures to show: the sharpest one that is not magnified much, and the next finer one that fades in over it as
        // the camera comes closer. Both are the same map, so all that changes is the sharpness.
        void PickPair(out Level lo, out Level hi, out float t)
        {
            PointF a = Anchor();
            lo = null; hi = null; t = 0f;
            float loSlack = 0f, hiSlack = 0f, bestSlack = float.MinValue; Level safest = null;
            foreach (Level l in tiles)
            {
                float slack = SlackAt(l, camFx, camFy, camP, a.X, a.Y);
                if (slack > bestSlack) { bestSlack = slack; safest = l; }
                if (slack < 8f) continue;
                if (l.Z <= camP * 1.03f) { if (lo == null || l.Z > lo.Z * 1.001f || (l.Z > lo.Z * 0.999f && slack > loSlack)) { lo = l; loSlack = slack; } }
                else { if (hi == null || l.Z < hi.Z * 0.999f || (l.Z < hi.Z * 1.001f && slack > hiSlack)) { hi = l; hiSlack = slack; } }
            }
            if (lo == null && hi == null) { lo = safest; return; }
            if (lo != null && hi != null)
            {
                float r = (float)Math.Log(hi.Z / lo.Z), u = (float)Math.Log(camP / lo.Z) / Math.Max(1e-3f, r);
                t = Smooth((u - 0.45f) / 0.30f);
            }
        }

        // copy one picture to the screen (opaque, or faded over what is there)
        void DrawLevel(Graphics g, Level l, float alpha)
        {
            PointF a = Anchor();
            float k = camP / l.Z;
            GraphicsState st = g.Save();
            g.SmoothingMode = SmoothingMode.None; g.CompositingQuality = CompositingQuality.HighSpeed;
            g.PixelOffsetMode = PixelOffsetMode.HighSpeed;
            g.InterpolationMode = Math.Abs(k - 1f) < 0.12f ? InterpolationMode.NearestNeighbor : InterpolationMode.Bilinear;
            g.TranslateTransform(a.X + camP * (l.Fx - camFx) - k * l.Ax, a.Y - camP * (l.Fy - camFy) - k * l.Ay);
            g.ScaleTransform(k, k);
            Rectangle dest = new Rectangle(-l.PadX, -l.PadY, l.Bmp.Width, l.Bmp.Height);
            if (alpha >= 0.999f)
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.DrawImage(l.Bmp, dest);
            }
            else
            {
                g.CompositingMode = CompositingMode.SourceOver;
                ColorMatrix cm = new ColorMatrix();
                cm.Matrix33 = Math.Max(0f, Math.Min(1f, alpha));
                using (ImageAttributes ia = new ImageAttributes())
                {
                    ia.SetColorMatrix(cm, ColorMatrixFlag.Default, ColorAdjustType.Bitmap);
                    g.DrawImage(l.Bmp, dest, 0, 0, l.Bmp.Width, l.Bmp.Height, GraphicsUnit.Pixel, ia);
                }
            }
            g.Restore(st);
        }

        void DrawLand(Graphics g)
        {
            Level lo, hi; float t;
            PickPair(out lo, out hi, out t);
            g.CompositingMode = CompositingMode.SourceCopy;
            g.Clear(Color.FromArgb(4, 13, 28));
            if (lo != null && t < 0.999f) DrawLevel(g, lo, 1f);
            if (hi != null && (t > 0.001f || lo == null)) DrawLevel(g, hi, lo == null || t >= 0.999f ? 1f : t);
            g.CompositingMode = CompositingMode.SourceOver;
        }

        // ------------------------------------------------------------------ the flight

        public override void Step()
        {
            DateTime now = DateTime.UtcNow;
            float dt = camReady ? (float)Math.Max(0.001, Math.Min(0.1, (now - camLast).TotalSeconds)) : 0.033f;
            camLast = now; camReady = true;
            StepBake();
            if (Phase == 0 && Ready) { Phase = 1; phaseStart = now; }
            if (Phase >= 2) StepTerm(now);

            double t = (now - phaseStart).TotalSeconds;
            float sx = subM.X, sy = subM.Y;
            switch (Phase)
            {
                case 2:
                    {
                        // coming down from the globe: one smooth zoom, centred on them
                        float s = Smooth((float)(t / descendSecs));
                        camLogP = lp0 + (lpTrack - lp0) * s;
                        FollowCentre(sx, sy, dt, 4f);
                        if (!picked && s > 0.55f) { picked = true; PickSubject(); }
                        if (t >= descendSecs) { Phase = 3; phaseStart = now; }
                        break;
                    }
                case 3:
                    {
                        // following them: a slow breath in and out so it is never quite still
                        float wob = 0.10f * (float)Math.Sin(t * 0.35);
                        camLogP += ((lpTrack + wob) - camLogP) * Math.Min(1f, dt * 2f);
                        FollowCentre(sx, sy, dt, 6f);
                        KeepPicturesAhead(sx, sy);
                        bool over = subT == null || !gl.Board.Active.Contains(subT) || subT.Fade < 0.35f;
                        if ((over && t > 12) || t > 150) { Phase = 4; phaseStart = now; ascendFrom = camLogP; }
                        break;
                    }
                case 4:
                    {
                        float s = Smooth((float)(t / ascendSecs));
                        camLogP = ascendFrom + (lp0 - ascendFrom) * s;
                        FollowCentre(sx, sy, dt, 3f);
                        if (t >= ascendSecs) { Phase = 5; phaseStart = now; }
                        break;
                    }
                default:
                    if (Phase >= 5) camLogP = lp0;
                    break;
            }
            camP = (float)Math.Exp(camLogP);
        }

        // the centre of the picture eases toward the subject
        void FollowCentre(float tx, float ty, float dt, float kp)
        {
            camVx += (kp * (tx - camFx) - 2f * (float)Math.Sqrt(kp) * camVx) * dt; camFx += camVx * dt;
            camVy += (kp * (ty - camFy) - 2f * (float)Math.Sqrt(kp) * camVy) * dt; camFy += camVy * dt;
        }

        // while they move, new pictures are painted ahead of them
        void KeepPicturesAhead(float sx, float sy)
        {
            if (Baking) return;
            float sp = subM.Cur;
            float lx = sx + subM.Dx * sp * 6f, ly = sy + subM.Dy * sp * 6f;
            if (!HasTile(ppmTrack, lx, ly, 120f)) bakeQueue.Add(new float[] { ppmTrack, lx, ly, 0.3f });
        }

        // what the terminal says: commands, hex dumps and what comes back, run on with the break in
        readonly List<string> term = new List<string>();
        DateTime nextTerm = DateTime.MinValue;
        int lastTermState = -1;

        static string Pick(Random r, params string[] a) { return a[r.Next(a.Length)]; }

        string HexLine()
        {
            string h = "0x" + rnd.Next(0x10000000, 0x7fffffff).ToString("x8") + ":";
            for (int i = 0; i < 8; i++) h += " " + rnd.Next(0, 255).ToString("x2");
            return h;
        }

        void T(string line) { term.Add(line); while (term.Count > 40) term.RemoveAt(0); }

        void StepTerm(DateTime now)
        {
            if (subT == null) return;
            if (subT.State != lastTermState)
            {
                lastTermState = subT.State;
                string who = subT.Name;
                if (subT.State == 0) T("$ ./locate --target \"" + who + "\" --sat 14");
                else if (subT.State == 1) T("$ ./track --id " + subT.Id + " --feed cell,gps");
                else if (subT.State == 2) T("$ ./breach --imei " + rnd.Next(10, 99) + "-" + rnd.Next(100000, 999999) + " --vector baseband-lte");
                else { T("[+] HANDSET: ACCESS GRANTED"); T("root@target:~# id"); T("uid=0(root) gid=0(root) groups=0(root)"); }
            }
            if (now < nextTerm) return;
            bool cracking = subT.State == 2;
            nextTerm = now.AddMilliseconds(cracking ? rnd.Next(110, 380) : rnd.Next(450, 1800));
            if (cracking)
            {
                int k = rnd.Next(7);
                if (k < 3) T(HexLine());
                else if (k == 3) T("[*] trying credential " + rnd.Next(100000, 9999999).ToString("N0", CultureInfo.InvariantCulture) + " / 12,000,000");
                else if (k == 4) T("[*] " + Pick(rnd, "heap spray complete", "ROP chain built, " + rnd.Next(14, 80) + " gadgets", "bypassing ASLR", "kernel offset resolved", "sandbox escape in progress", "patching the signature check"));
                else if (k == 5) T("[*] fuzzing packet " + rnd.Next(1000, 99999));
                else T("[+] " + Pick(rnd, "shellcode delivered", "session key recovered", "TLS pinning bypassed", "bootloader unlocked"));
            }
            else
            {
                int k = rnd.Next(7);
                if (k == 0) T("[+] GPS " + (CurLat).ToString("00.0000", CultureInfo.InvariantCulture) + " " + (CurLon).ToString("000.0000", CultureInfo.InvariantCulture) + " +-" + rnd.Next(1, 4) + " M");
                else if (k == 1) T("[+] " + Pick(rnd, "SMS INTERCEPTED", "CALL RECORDING", "MIC LEVEL " + rnd.Next(20, 90) + " DB", "KEYSTROKES CAPTURED, " + rnd.Next(4, 60)));
                else if (k == 2) T(HexLine());
                else if (k == 3) T("[*] " + Pick(rnd, "relay " + rnd.Next(1, 40) + " ok", "tunnel to " + Pick(rnd, "FRANKFURT", "SINGAPORE", "VIRGINIA", "SYDNEY") + " up", "packets " + rnd.Next(100, 99999)));
                else T("root@machine:~# " + Pick(rnd, "tail -f /taps/" + subT.Id, "./watch --subject " + subT.Id, "sync --live", "ls /nodes"));
            }
        }

        void PickSubject()
        {
            string name, job; int age;
            int key = subM.Id * 7 + 3;
            name = Names.Of(key); job = Names.JobOf(key); age = Names.AgeOf(key);
            subT = gl.Board.Pick(w, subM, Kind, name, job, age);
        }

        // ------------------------------------------------------------------ drawing

        public override void Draw(Graphics g)
        {
            g.CompositingMode = CompositingMode.SourceOver;
            DrawLand(g);
            float kk = camP;
            DateTime now = DateTime.UtcNow;

            // a drawing error (graphics library quirks with odd sizes) skips that part of the frame instead of ending the saver
            gl.Overlay.Ppm = camP;
            Guard(delegate () { if (camP < 0.05f) gl.Overlay.Draw(g, FlatPt, camP, look, false); });
            Guard(delegate () { if (kk >= 1.4f) DrawSignals(g, kk); });
            Guard(delegate () { if (kk >= 0.5f) DrawMovers(g, kk); });
            Guard(delegate () { DrawBeam(g, now, kk); });
            Guard(delegate () { DrawTargets(g, now, kk); });
            Guard(delegate () { DrawGlass(g); });
            Guard(delegate () { f.DrawLockBox(g); });
            Guard(delegate () {
                if (Phase >= 2 && term.Count > 0) f.DrawFeed(g, term, "ROOT@MACHINE  //  TERMINAL", 36, H - 36 - (10 * 19 + 50), 760, 10);
                else f.DrawFeed(g, w.Feed, "THE MACHINE  //  SURVEILLANCE FEED", 36, H - 36 - (10 * 19 + 50), 760, 10);
            });
            Guard(delegate () { DrawReadout(g, kk); });
            Guard(delegate () { if (camP < 0.05f) gl.Overlay.DrawLog(g, W - 510f, 380f, 474f, look); });
            Guard(delegate () { DrawQueue(g); });
            g.ResetClip();
            Guard(delegate () { DrawScale(g, kk); });
            Guard(delegate () { f.DrawHud(g); });
        }

        int drawErrors;

        void Guard(Action part)
        {
            try { part(); }
            catch (System.Runtime.InteropServices.ExternalException) { drawErrors++; }
            catch (OutOfMemoryException) { drawErrors++; }
            catch (ArgumentException) { drawErrors++; }
            catch (OverflowException) { drawErrors++; }
            if (drawErrors > 3000) throw new InvalidOperationException("too many drawing errors");
        }

        // traffic lights, when the camera is close
        void DrawSignals(Graphics g, float kk)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color[] col = { Color.FromArgb(235, 90, 255, 130), Color.FromArgb(235, 255, 200, 60), Color.FromArgb(235, 255, 70, 70) };
            float r = Math.Max(1.8f, 0.7f * kk), off = Math.Max(5f, 3.0f * kk);
            foreach (int n in w.SignalList)
            {
                PointF q = S(w.G.NX[n], w.G.NY[n]);
                if (q.X < -20 || q.X > W + 20 || q.Y < -20 || q.Y > H + 20) continue;
                int s0 = w.SignalState(n, 0), s1 = w.SignalState(n, 1);
                using (SolidBrush b0 = new SolidBrush(col[s0])) { g.FillEllipse(b0, q.X - off - r, q.Y - r, r * 2f, r * 2f); g.FillEllipse(b0, q.X + off - r, q.Y - r, r * 2f, r * 2f); }
                using (SolidBrush b1 = new SolidBrush(col[s1])) { g.FillEllipse(b1, q.X - r, q.Y - off - r, r * 2f, r * 2f); g.FillEllipse(b1, q.X - r, q.Y + off - r, r * 2f, r * 2f); }
            }
        }

        // the cars and people on the map, as bright marks
        void DrawMovers(Graphics g, float kk)
        {
            g.SmoothingMode = kk > 1.4f ? SmoothingMode.AntiAlias : SmoothingMode.None;
            using (SolidBrush carB = new SolidBrush(Color.FromArgb(255, 255, 240, 170)))
            using (SolidBrush glow = new SolidBrush(Color.FromArgb(50, 255, 240, 170)))
            using (SolidBrush pedB = new SolidBrush(Color.FromArgb(240, 100, 255, 185)))
            {
                foreach (Mover m in w.Cars)
                {
                    PointF q = S(m.X + m.Dy * 1.8f, m.Y - m.Dx * 1.8f);
                    if (q.X < -20 || q.X > W + 20 || q.Y < -20 || q.Y > H + 20) continue;
                    if (kk >= 1.1f)
                    {
                        float fx = m.Dx, fy = -m.Dy;               // forward, on the screen
                        float L = Math.Max(5f, 4.4f * kk) / 2f, Wd = Math.Max(2.6f, 1.9f * kk) / 2f;
                        float rx = -fy, ry = fx;
                        PointF[] car = {
                            new PointF(q.X + fx * L + rx * Wd, q.Y + fy * L + ry * Wd), new PointF(q.X + fx * L - rx * Wd, q.Y + fy * L - ry * Wd),
                            new PointF(q.X - fx * L - rx * Wd, q.Y - fy * L - ry * Wd), new PointF(q.X - fx * L + rx * Wd, q.Y - fy * L + ry * Wd) };
                        if (kk > 2.5f) g.FillEllipse(glow, q.X - L * 1.6f, q.Y - L * 1.6f, L * 3.2f, L * 3.2f);
                        g.FillPolygon(carB, car);
                    }
                    else g.FillRectangle(carB, q.X - 1.5f, q.Y - 1.5f, 3f, 3f);
                }
                float ps = Math.Max(2.4f, Math.Min(7f, 0.9f * kk));
                foreach (Mover m in w.Peds)
                {
                    PointF q = S(m.X, m.Y);
                    if (q.X < -10 || q.X > W + 10 || q.Y < -10 || q.Y > H + 10) continue;
                    g.FillEllipse(pedB, q.X - ps / 2f, q.Y - ps / 2f, ps, ps);
                }
            }
        }

        // the satellite that is looking at them: a beam down from the top of the screen and a ring that turns on the subject
        void DrawBeam(Graphics g, DateTime now, float kk)
        {
            if (Phase < 2 || Phase > 4 || subT == null) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            PointF q = S(subM.X, subM.Y);
            float fade = Phase == 3 ? 1f : 0.6f;
            using (Pen beam = new Pen(Color.FromArgb(A(110 * fade), 120, 230, 255), 1.4f))
            {
                beam.DashStyle = DashStyle.Dash;
                g.DrawLine(beam, W * 0.5f - 140f, -10f, q.X, q.Y);
                g.DrawLine(beam, W * 0.5f + 140f, -10f, q.X, q.Y);
            }
            float rr = 70f + 10f * (float)Math.Sin(now.Ticks * 4e-8);
            using (Pen ring = new Pen(Color.FromArgb(A(120 * fade), 120, 230, 255), 1.2f)) { ring.DashStyle = DashStyle.Dot; g.DrawEllipse(ring, q.X - rr, q.Y - rr, rr * 2f, rr * 2f); }
            using (SolidBrush b = new SolidBrush(Color.FromArgb(A(210 * fade), 150, 235, 255))) g.DrawString("SAT 14  //  UPLINK  //  LOCK", look.Tiny, b, q.X + rr * 0.7f, q.Y - rr - 14f);
        }

        static void Brackets(Graphics g, Color col, float x, float y, float h, float width)
        {
            float k = Math.Max(3f, h * 0.45f);
            using (Pen p = new Pen(col, width))
            {
                g.DrawLines(p, new[] { new PointF(x - h, y - h + k), new PointF(x - h, y - h), new PointF(x - h + k, y - h) });
                g.DrawLines(p, new[] { new PointF(x + h - k, y - h), new PointF(x + h, y - h), new PointF(x + h, y - h + k) });
                g.DrawLines(p, new[] { new PointF(x - h, y + h - k), new PointF(x - h, y + h), new PointF(x - h + k, y + h) });
                g.DrawLines(p, new[] { new PointF(x + h - k, y + h), new PointF(x + h, y + h), new PointF(x + h, y + h - k) });
            }
        }

        static int A(float v) { return Math.Max(0, Math.Min(255, (int)v)); }

        // the one being worked on: brackets, a trail and a card
        void DrawTargets(Graphics g, DateTime now, float kk)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            foreach (Target t in gl.Board.Active)
            {
                PointF q = S(t.X + (t.Kind == 1 ? t.Dy * 1.8f : 0f), t.Y - (t.Kind == 1 ? t.Dx * 1.8f : 0f));
                float fade = Math.Max(0f, Math.Min(1f, t.Fade));
                Color cc = t.State == 3 ? TargetBoard.ClassColors[t.Cls] : t.State == 2 ? Pal.Amber : t.State == 1 ? Pal.Yellow : Color.White;
                cc = Color.FromArgb(A(255 * fade), cc);
                if (t.Kind != 2 && t.Trail.Count > 1)
                {
                    PointF[] pts = new PointF[t.Trail.Count + 1];
                    for (int i = 0; i < t.Trail.Count; i++) pts[i] = S(t.Trail[i][0], t.Trail[i][1]);
                    pts[pts.Length - 1] = q;
                    using (Pen tp = new Pen(Color.FromArgb(A(170 * fade), cc), 1.8f)) g.DrawLines(tp, pts);
                }
                float h = t.State == 0 ? 30f : 24f;
                if (t.State == 0) h += 8f * (float)Math.Abs(Math.Sin((now - t.Born).TotalSeconds * 6.0));
                Brackets(g, cc, q.X, q.Y, h, 2f);
                if (t.State == 2)
                {
                    float p = t.Progress(now), rr = h + 7f;
                    using (Pen rp = new Pen(Color.FromArgb(A(220 * fade), t.Refused(now) ? Pal.Red : Pal.Amber), 2.4f))
                        if (p > 0.02f) g.DrawArc(rp, q.X - rr, q.Y - rr, rr * 2f, rr * 2f, -90f, Math.Min(359.5f, 360f * p));
                }
                // the card
                float cw = 282f, ch = t.State == 3 ? 112f : 70f;
                RectangleF r0 = new RectangleF(q.X + h + 16f, q.Y - ch - 6f, cw, ch);
                if (r0.Right > W - 20) r0.X = q.X - h - 16f - cw;
                if (r0.Y < 20) r0.Y = q.Y + h + 8f;
                if (r0.Bottom > H - 20) r0.Y = H - 20 - ch;
                using (Pen lp = new Pen(Color.FromArgb(A(150 * fade), cc), 1f)) g.DrawLine(lp, q.X + h * 0.7f, q.Y - h * 0.7f, r0.X < q.X ? r0.Right : r0.X, r0.Bottom - 8f);
                using (SolidBrush bg = new SolidBrush(Color.FromArgb(A(215 * fade), 3, 8, 16))) g.FillRectangle(bg, r0);
                using (Pen ep = new Pen(cc, 1.5f)) g.DrawRectangle(ep, r0.X, r0.Y, r0.Width, r0.Height);
                using (SolidBrush bar = new SolidBrush(cc)) g.FillRectangle(bar, r0.X, r0.Y, 3f, r0.Height);
                using (SolidBrush wb = new SolidBrush(Color.FromArgb(A(255 * fade), 255, 255, 255)))
                using (SolidBrush mb = new SolidBrush(Color.FromArgb(A(230 * fade), 190, 205, 225)))
                using (SolidBrush cb = new SolidBrush(cc))
                {
                    g.DrawString(t.Name + "   #" + t.Id, look.Tiny, wb, r0.X + 10f, r0.Y + 5f);
                    g.DrawString(t.KindText + "   AGE " + t.Age + "   " + t.Job, look.Tiny, mb, r0.X + 10f, r0.Y + 21f);
                    if (t.State < 3)
                    {
                        g.DrawString(t.StepText(now) + (t.State == 2 ? "  " + (int)(t.Progress(now) * 100f) + "%" : ""), look.Tiny, cb, r0.X + 10f, r0.Y + 38f);
                        if (t.State == 2)
                        {
                            g.DrawRectangle(Pens.DimGray, r0.X + 10f, r0.Bottom - 10f, cw - 20f, 4f);
                            g.FillRectangle(cb, r0.X + 10f, r0.Bottom - 10f, (cw - 20f) * t.Progress(now), 4f);
                        }
                    }
                    else
                    {
                        g.DrawString(TargetBoard.ClassNames[t.Cls] + "   " + t.Conf + "%", look.Small, cb, r0.X + 10f, r0.Y + 36f);
                        for (int i = 0; i < t.Facts.Count && i < 3; i++)
                        {
                            string fact = t.Facts[i];
                            g.DrawString(fact.Length > 44 ? fact.Substring(0, 44) : fact, look.Tiny, mb, r0.X + 10f, r0.Y + 62f + i * 14f);
                        }
                    }
                }
            }
        }

        // the glass of the instrument: corner marks
        void DrawGlass(Graphics g)
        {
            float inset = 26f, len = 54f;
            using (Pen vf = new Pen(Color.FromArgb(190, Pal.Pale), 2f))
            {
                g.DrawLines(vf, new[] { new PointF(inset, inset + len), new PointF(inset, inset), new PointF(inset + len, inset) });
                g.DrawLines(vf, new[] { new PointF(W - inset - len, inset), new PointF(W - inset, inset), new PointF(W - inset, inset + len) });
                g.DrawLines(vf, new[] { new PointF(inset, H - inset - len), new PointF(inset, H - inset), new PointF(inset + len, H - inset) });
                g.DrawLines(vf, new[] { new PointF(W - inset - len, H - inset), new PointF(W - inset, H - inset), new PointF(W - inset, H - inset - len) });
            }
        }

        // what the satellite is looking at, top centre
        void DrawReadout(Graphics g, float kk)
        {
            double lat = c.Lat(camFy), lon = c.Lon(camFx);
            CultureInfo ci = CultureInfo.InvariantCulture;
            double mpp = 1.0 / kk;
            int alt = (int)(290 + 120 * Math.Log(Math.Max(0.2, 3.6 / kk), 2));
            string where = c.Name.ToUpperInvariant();
            string res = mpp >= 1000 ? (mpp / 1000.0).ToString("0.0", ci) + " KM/PX" : mpp.ToString("0.00", ci) + " M/PX";
            string[] rd = {
                "ORBITAL IMAGING  //  SAT 14  //  PASS 24106",
                where + "   " + Math.Abs(lat).ToString("00.0000", ci) + (lat < 0 ? " S  " : " N  ") + Math.Abs(lon).ToString("000.0000", ci) + (lon < 0 ? " W" : " E"),
                "ALT " + alt + " KM   RESOLUTION " + res + "   " + DateTime.UtcNow.ToString("HH:mm:ss", ci) + " UTC"
            };
            float rw = 0f;
            foreach (string r in rd) rw = Math.Max(rw, g.MeasureString(r, look.Tiny).Width);
            float rx = W / 2f - rw / 2f - 120f, ry = 34f;
            using (SolidBrush strip = new SolidBrush(Color.FromArgb(180, 0, 0, 0))) g.FillRectangle(strip, rx - 12f, ry - 6f, rw + 24f, rd.Length * 17f + 10f);
            using (Pen edge = new Pen(Color.FromArgb(150, Pal.Pale), 1f)) g.DrawRectangle(edge, rx - 12f, ry - 6f, rw + 24f, rd.Length * 17f + 10f);
            using (SolidBrush tb = new SolidBrush(Pal.Pale))
                for (int i = 0; i < rd.Length; i++) g.DrawString(rd[i], look.Tiny, tb, rx, ry + i * 17f);
        }

        // the ones classified so far, newest first
        void DrawQueue(Graphics g)
        {
            TargetBoard bd = gl.Board;
            int n = Math.Min(bd.Log.Count, 6);
            if (n == 0) return;
            float x = W - 470f, y = 122f, bw = 434f, bh = 40f + n * 19f + 24f;
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(195, 0, 0, 0))) g.FillRectangle(bg, x, y, bw, bh);
            using (Pen edge = new Pen(Color.FromArgb(190, Pal.Green), 1.2f)) g.DrawRectangle(edge, x, y, bw, bh);
            using (SolidBrush hb = new SolidBrush(Pal.Green)) g.DrawString("CLASSIFIED  //  " + bd.Total + " THIS SHIFT", look.Tiny, hb, x + 12f, y + 8f);
            g.SetClip(new RectangleF(x, y, bw, bh));
            for (int i = 0; i < n; i++)
                using (SolidBrush b = new SolidBrush(TargetBoard.ClassColors[bd.LogCls[i]])) g.DrawString(bd.Log[i], look.Tiny, b, x + 12f, y + 32f + i * 19f);
            g.ResetClip();
            int tot = Math.Max(1, bd.Total);
            float bx = x + 12f, by = y + bh - 16f, full = bw - 24f;
            for (int i = 0; i < 5; i++)
            {
                float wdt = full * bd.Counts[i] / tot;
                using (SolidBrush b = new SolidBrush(TargetBoard.ClassColors[i])) g.FillRectangle(b, bx, by, wdt, 5f);
                bx += wdt;
            }
        }

        // how far apart things are
        void DrawScale(Graphics g, float kk)
        {
            float[] nice = { 20f, 50f, 100f, 200f, 500f, 1000f, 2000f, 5000f, 10000f, 20000f, 50000f, 100000f, 200000f, 500000f, 1000000f, 2000000f, 5000000f };
            float m = nice[nice.Length - 1];
            foreach (float n in nice) if (n * kk >= 90f) { m = n; break; }
            float px = m * kk;
            float x = W - 470f, y = H - 36f - 160f;
            string txt = m >= 1000f ? (m / 1000f) + " KM" : m + " M";
            using (Pen p = new Pen(Color.FromArgb(220, 240, 240, 240), 1.5f))
            {
                g.DrawLine(p, x, y, x + px, y);
                g.DrawLine(p, x, y - 4f, x, y + 4f);
                g.DrawLine(p, x + px, y - 4f, x + px, y + 4f);
            }
            using (SolidBrush sh = new SolidBrush(Color.FromArgb(180, 0, 0, 0))) g.DrawString(txt, look.Tiny, sh, x + 1f, y - 17f);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(235, 240, 240, 240))) g.DrawString(txt, look.Tiny, b, x, y - 18f);
        }
    }
}
