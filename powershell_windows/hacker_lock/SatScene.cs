// The map under the globe. One person (on foot or in a car) or one aircraft is picked, and the camera comes down
// to them from the globe in one continuous zoom: flat map of the world, then the region, then the city as a
// satellite picture, then the street. The camera stays on them while the Machine tracks them and breaks into
// their phone (or the aircraft's systems), then goes back up the same way. The pictures for the whole zoom are
// painted ahead of time in a background thread. The people and streets are made up on real maps.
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
        public int Kind;                  // 0 the world (countries, coasts, towns), 1 the city as a satellite picture
        public float Fx, Fy, Z, Ax, Ay;   // the map point it is centred on (metres east and north of the origin), its scale in pixels a metre, and where on the screen that point sits
        public int PadX, PadY;            // the margin round the screen
    }

    class SatScene : Scene
    {
        const float CityPpm = 0.45f;      // from this scale the city picture takes over from the world map

        readonly SaverForm f;
        readonly Watch w;
        readonly Globe gl;
        readonly WorldData world;
        readonly City c;
        readonly Look look;
        readonly int W, H;
        readonly Random rnd = new Random(Guid.NewGuid().GetHashCode());

        // what is being followed
        public readonly int Kind;         // 0 on foot, 1 in a car, 2 in an aircraft
        readonly bool cityMode;
        readonly double lat0, lon0, cosL0;
        readonly float mx0, my0;          // the origin in Mercator metres
        readonly Mover subM;
        Target subT;
        public double SubjectLat, SubjectLon;
        // the aircraft
        string flightCode = "", fromName = "", toName = "";
        int flightLevel;
        float planeSpeed = 245f;

        // the camera: metres east and north of the origin, and pixels a metre (it zooms by easing the logarithm)
        float camLogP, camFx, camFy, camVx, camVy, camP;
        readonly float ppm0, ppmTrack, lp0, lpTrack;
        DateTime camLast;
        bool camReady;
        readonly List<Level> tiles = new List<Level>();
        readonly List<float[]> bakeQueue = new List<float[]>();   // pictures to paint: scale, centre x, centre y, padding, kind
        readonly Font bakeSmall, bakeTiny;      // the painting thread has its own fonts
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

        static readonly Color[] CarColors = {
            Color.FromArgb(232, 232, 236), Color.FromArgb(30, 30, 34), Color.FromArgb(140, 144, 150), Color.FromArgb(188, 192, 198),
            Color.FromArgb(150, 36, 36), Color.FromArgb(36, 60, 130), Color.FromArgb(70, 80, 74), Color.FromArgb(210, 190, 120) };
        static readonly Color[] PedColors = {
            Color.FromArgb(40, 40, 50), Color.FromArgb(150, 40, 40), Color.FromArgb(50, 70, 140), Color.FromArgb(210, 210, 210),
            Color.FromArgb(70, 110, 70), Color.FromArgb(200, 150, 60), Color.FromArgb(120, 70, 120) };
        readonly SolidBrush[] carBrush, pedBrush;
        readonly SolidBrush shadowBrush;

        // kind 0 or 1: follow someone in the city of this watch. Kind 2: follow an aircraft that is at lat, lon flying on a bearing.
        public SatScene(SaverForm form, Globe globe, Watch watch, int kind, float startPpm, double planeLat, double planeLon, double bearingDeg, string from, string to)
        {
            f = form; gl = globe; w = watch; world = globe.W; c = w.City; look = form.Look; W = form.W; H = form.H;
            Kind = kind; cityMode = kind != 2;
            carBrush = new SolidBrush[CarColors.Length];
            for (int i = 0; i < carBrush.Length; i++) carBrush[i] = new SolidBrush(CarColors[i]);
            pedBrush = new SolidBrush[PedColors.Length];
            for (int i = 0; i < pedBrush.Length; i++) pedBrush[i] = new SolidBrush(PedColors[i]);
            shadowBrush = new SolidBrush(Color.FromArgb(110, 0, 0, 0));
            bakeSmall = new Font(look.Small.FontFamily, look.Small.Size, look.Small.Style);
            bakeTiny = new Font(look.Tiny.FontFamily, look.Tiny.Size, look.Tiny.Style);

            ppm0 = startPpm;
            if (cityMode)
            {
                lat0 = c.Lat0; lon0 = c.Lon0;
                subM = ChooseMover();
                ppmTrack = kind == 1 ? 2.0f : 3.0f;
                SubjectLat = c.Lat(subM.Y); SubjectLon = c.Lon(subM.X);
            }
            else
            {
                lat0 = planeLat; lon0 = planeLon;
                subM = new Mover();
                subM.Kind = 3; subM.Id = rnd.Next(1000, 9999);
                double b = bearingDeg * Math.PI / 180.0;
                subM.Dx = (float)Math.Sin(b); subM.Dy = (float)Math.Cos(b);
                planeSpeed = 235f + (float)rnd.NextDouble() * 20f; subM.Cur = planeSpeed;
                flightCode = "" + (char)('A' + rnd.Next(26)) + (char)('A' + rnd.Next(26)) + " " + rnd.Next(100, 9999);
                fromName = from; toName = to; flightLevel = 330 + 10 * rnd.Next(7);
                ppmTrack = 0.012f;
                SubjectLat = lat0; SubjectLon = lon0;
            }
            cosL0 = Math.Cos(lat0 * Math.PI / 180.0);
            mx0 = Merc.X(lon0); my0 = Merc.Y(lat0);
            lp0 = (float)Math.Log(ppm0); lpTrack = (float)Math.Log(ppmTrack);
            camLogP = lp0; camP = ppm0;
            camFx = subM.X; camFy = subM.Y;
            descendSecs = Math.Max(5.5, (lpTrack - lp0) / 1.0);
            ascendSecs = Math.Max(4.5, (lpTrack - lp0) / 1.2);
            Prefetch();
        }

        // let go of the pictures when the scene is left
        public void Dispose()
        {
            disposed = true;
            foreach (Level l in tiles) l.Bmp.Dispose();
            tiles.Clear(); bakeQueue.Clear(); curCity = null; curWorld = null;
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
            float last = cityMode ? CityPpm : ppmTrack;
            int n = Math.Max(2, (int)Math.Ceiling(Math.Log(last / ppm0) / Math.Log(2.2)));
            float r = (float)Math.Pow(last / ppm0, 1.0 / n);
            for (int k = 0; k <= n; k++)
            {
                float ppm = k == n ? last : ppm0 * (float)Math.Pow(r, k);
                bakeQueue.Add(new float[] { ppm, fx, fy, k == n && !cityMode ? 0.3f : 0.1f, 0f });
            }
            if (cityMode)
            {
                bakeQueue.Add(new float[] { CityPpm, fx, fy, 0.3f, 1f });
                bakeQueue.Add(new float[] { (float)Math.Sqrt(CityPpm * ppmTrack), fx, fy, 0.3f, 1f });
                bakeQueue.Add(new float[] { ppmTrack, fx, fy, 0.3f, 1f });
            }
            prefetchTotal = bakeQueue.Count;
        }

        // all the pictures for the zoom are painted
        public bool Ready { get { return baked >= prefetchTotal && !bakeBusy; } }

        public void StartDescent() { if (Phase <= 1) { Phase = 2; phaseStart = DateTime.UtcNow; } }
        public bool Done { get { return Phase >= 5; } }
        // where the subject is now
        public double CurLat { get { return cityMode ? c.Lat(subM.Y) : lat0 + subM.Y / 110574.0; } }
        public double CurLon { get { return cityMode ? c.Lon(subM.X) : lon0 + subM.X / (cosL0 * 111320.0); } }
        public bool AtGlobe { get { return Phase == 1 || Phase >= 5; } }

        PointF Anchor() { return new PointF(W * 0.5f, H * 0.5f); }

        // ------------------------------------------------------------------ painting the world and the city into pictures

        Level Bake(int kind, float fx, float fy, float ppm, float ax, float ay, float padFrac)
        {
            int padX = (int)(W * padFrac), padY = (int)(H * padFrac);
            Bitmap bmp = new Bitmap(W + 2 * padX, H + 2 * padY, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                if (kind == 0)
                {
                    g.Clear(Color.FromArgb(10, 26, 46));
                    g.TranslateTransform(padX, padY);
                    PaintWorld(g, padX, padY, fx, fy, ax, ay, ppm);
                }
                else
                {
                    float x0 = fx + (-padX - ax) / ppm, x1 = fx + (W + padX - ax) / ppm;
                    float y1 = fy + (ay + padY) / ppm, y0 = fy - (H + padY - ay) / ppm;
                    g.Clear(Color.FromArgb(80, 78, 66));
                    g.TranslateTransform(padX, padY);
                    // the ground: the patch copied over the whole picture, anchored to the ground so neighbouring pictures match
                    g.CompositingMode = CompositingMode.SourceCopy; g.InterpolationMode = InterpolationMode.NearestNeighbor;
                    g.PixelOffsetMode = PixelOffsetMode.HighSpeed; g.CompositingQuality = CompositingQuality.HighSpeed;
                    Bitmap gt = Ground();
                    float ox = (ax - ppm * fx) % 512f, oy = (ay + ppm * fy) % 512f;
                    if (ox > 0) ox -= 512f;
                    if (oy > 0) oy -= 512f;
                    for (float ty = oy - 512f * (float)Math.Ceiling(padY / 512.0); ty < H + padY; ty += 512f)
                        for (float tx = ox - 512f * (float)Math.Ceiling(padX / 512.0); tx < W + padX; tx += 512f)
                            g.DrawImageUnscaled(gt, (int)tx, (int)ty);
                    g.CompositingMode = CompositingMode.SourceOver;
                    Paint(g, fx, fy, ax, ay, ppm, x0, y0, x1, y1);
                }
            }
            Level l = new Level();
            l.Bmp = bmp; l.Kind = kind; l.Fx = fx; l.Fy = fy; l.Z = ppm; l.Ax = ax; l.Ay = ay; l.PadX = padX; l.PadY = padY;
            return l;
        }

        // the world: oceans, land, lakes, rivers, state and country borders, built up areas and towns, as a flat map
        void PaintWorld(Graphics g, int padX, int padY, float fx, float fy, float ax, float ay, float ppm)
        {
            float kk = ppm * (float)cosL0;                       // pixels a Mercator metre
            float mxc = mx0 + fx / (float)cosL0, myc = my0 + fy / (float)cosL0;
            float bx0 = mxc + (-padX - ax) / kk, bx1 = mxc + (W + padX - ax) / kk;
            float by1 = myc + (ay + padY) / kk, by0 = myc - (H + padY - ay) / kk;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float cx0 = -padX - 40f, cy0 = -padY - 40f, cx1 = W + padX + 40f, cy1 = H + padY + 40f;

            // the land: the ground patch copied into the shape of the countries, then their borders
            List<PointF[]> shapes = new List<PointF[]>();
            using (GraphicsPath landPath = new GraphicsPath(FillMode.Winding))
            {
                foreach (WCountry co in world.Countries)
                    foreach (WPiece p in co.Pieces)
                    {
                        if (p.MaxX < bx0 || p.MinX > bx1 || p.MaxY < by0 || p.MinY > by1) continue;
                        PointF[] pts = ClipPoly(Dec(p, mxc, myc, ax, ay, kk), cx0, cy0, cx1, cy1);
                        if (pts == null) continue;
                        shapes.Add(pts);
                        landPath.StartFigure(); landPath.AddPolygon(pts); landPath.CloseFigure();
                    }
                GraphicsState gs0 = g.Save();
                g.SetClip(landPath, CombineMode.Replace);
                g.CompositingMode = CompositingMode.SourceCopy; g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.HighSpeed; g.CompositingQuality = CompositingQuality.HighSpeed;
                Bitmap gt = Ground();
                float ox = (ax - kk * (mxc - mx0)) % 512f, oy = (ay + kk * (myc - my0)) % 512f;
                if (ox > 0) ox -= 512f;
                if (oy > 0) oy -= 512f;
                for (float ty = oy - 512f * (float)Math.Ceiling(padY / 512.0); ty < H + padY; ty += 512f)
                    for (float tx = ox - 512f * (float)Math.Ceiling(padX / 512.0); tx < W + padX; tx += 512f)
                        g.DrawImageUnscaled(gt, (int)tx, (int)ty);
                g.Restore(gs0);
            }
            g.CompositingMode = CompositingMode.SourceOver;
            using (Pen border = new Pen(Color.FromArgb(150, 128, 140, 120), 1.4f))
                foreach (PointF[] pts in shapes) g.DrawPolygon(border, pts);
            using (SolidBrush water = new SolidBrush(Color.FromArgb(10, 26, 46)))
                foreach (WPiece p in world.Lakes)
                {
                    if (p.MaxX < bx0 || p.MinX > bx1 || p.MaxY < by0 || p.MinY > by1) continue;
                    PointF[] pts = ClipPoly(Dec(p, mxc, myc, ax, ay, kk), cx0, cy0, cx1, cy1);
                    if (pts != null) g.FillPolygon(water, pts);
                }
            if (ppm > 6e-4f)
                using (Pen admin = new Pen(Color.FromArgb(70, 120, 132, 112), 1f))
                    foreach (WPiece p in world.Admin1)
                    {
                        if (p.MaxX < bx0 || p.MinX > bx1 || p.MaxY < by0 || p.MinY > by1) continue;
                        PointF[] pts = Dec(p, mxc, myc, ax, ay, kk);
                        if (pts != null) DrawRuns(g, admin, pts, cx0, cy0, cx1, cy1);
                    }
            using (Pen river = new Pen(Color.FromArgb(120, 40, 78, 112), Math.Max(1f, Math.Min(2.5f, ppm * 600f))))
                foreach (WPiece p in world.Rivers)
                {
                    if (p.MaxX < bx0 || p.MinX > bx1 || p.MaxY < by0 || p.MinY > by1) continue;
                    PointF[] pts = Dec(p, mxc, myc, ax, ay, kk);
                    if (pts != null) DrawRuns(g, river, pts, cx0, cy0, cx1, cy1);
                }
            // built up areas
            using (SolidBrush urban = new SolidBrush(Color.FromArgb(150, 118, 110, 98)))
                foreach (WPiece p in world.Urban)
                {
                    if (p.MaxX < bx0 || p.MinX > bx1 || p.MaxY < by0 || p.MinY > by1) continue;
                    PointF[] pts = ClipPoly(Dec(p, mxc, myc, ax, ay, kk), cx0, cy0, cx1, cy1);
                    if (pts != null) g.FillPolygon(urban, pts);
                }

            // lines of latitude and longitude
            double[] steps = { 30, 10, 5, 2, 1, 0.5, 0.2, 0.1, 0.05, 0.02, 0.01 };
            double gs = 30;
            foreach (double s in steps) if (s * 111320.0 * cosL0 * ppm >= 150.0) gs = s;
            using (Pen grid = new Pen(Color.FromArgb(34, 150, 190, 230), 1f))
            using (SolidBrush lab = new SolidBrush(Color.FromArgb(120, 170, 200, 230)))
            {
                double lonA = Merc.Lon(bx0), lonB = Merc.Lon(bx1), latA = Merc.Lat(by0), latB = Merc.Lat(by1);
                for (double lo = Math.Ceiling(lonA / gs) * gs; lo < lonB; lo += gs)
                {
                    float sx = ax + kk * (Merc.X(lo) - mxc);
                    g.DrawLine(grid, sx, -padY, sx, H + padY);
                    g.DrawString(Math.Abs(lo).ToString(gs < 1 ? "0.00" : "0", CultureInfo.InvariantCulture) + (lo < 0 ? " W" : " E"), bakeTiny, lab, sx + 3f, 6f);
                }
                for (double la = Math.Ceiling(latA / gs) * gs; la < latB; la += gs)
                {
                    float sy = ay - kk * (Merc.Y(la) - myc);
                    g.DrawLine(grid, -padX, sy, W + padX, sy);
                    g.DrawString(Math.Abs(la).ToString(gs < 1 ? "0.00" : "0", CultureInfo.InvariantCulture) + (la < 0 ? " S" : " N"), bakeTiny, lab, 6f, sy - 14f);
                }
            }

            // towns: the bigger ones when far away, all of them when close
            long minPop = ppm < 5e-4f ? 3000000L : ppm < 2e-3f ? 800000L : ppm < 1e-2f ? 150000L : ppm < 5e-2f ? 20000L : 0L;
            foreach (WCity ct in world.Cities)
            {
                if (ct.Pop < minPop && !ct.Home) continue;
                if (ct.X < bx0 || ct.X > bx1 || ct.Y < by0 || ct.Y > by1) continue;
                float sx = ax + kk * (ct.X - mxc), sy = ay - kk * (ct.Y - myc);
                float r = (float)Math.Max(2.5, Math.Min(7.0, Math.Log10(Math.Max(1000, ct.Pop)) * 1.2 - 3.2));
                using (SolidBrush dot = new SolidBrush(Color.FromArgb(235, 236, 230, 200))) g.FillEllipse(dot, sx - r, sy - r, r * 2f, r * 2f);
                string name = ct.Name.ToUpperInvariant();
                using (SolidBrush sh = new SolidBrush(Color.FromArgb(170, 0, 0, 0))) g.DrawString(name, bakeSmall, sh, sx + r + 4f, sy - 8f);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(235, 236, 240, 244))) g.DrawString(name, bakeSmall, b, sx + r + 3f, sy - 9f);
            }
        }

        // a line drawn only where it is inside the rectangle
        static void DrawRuns(Graphics g, Pen pen, PointF[] pts, float x0, float y0, float x1, float y1)
        {
            List<PointF> run = new List<PointF>();
            for (int i = 0; i < pts.Length; i++)
            {
                bool near = pts[i].X > x0 - 200f && pts[i].X < x1 + 200f && pts[i].Y > y0 - 200f && pts[i].Y < y1 + 200f;
                if (near) run.Add(pts[i]);
                else { if (run.Count > 1) g.DrawLines(pen, run.ToArray()); run.Clear(); }
            }
            if (run.Count > 1) g.DrawLines(pen, run.ToArray());
        }

        // a shape cut to a rectangle (huge shapes far outside the picture are very slow to draw)
        static PointF[] ClipPoly(PointF[] pts, float x0, float y0, float x1, float y1)
        {
            if (pts == null) return null;
            List<PointF> cur = new List<PointF>(pts);
            for (int edge = 0; edge < 4 && cur.Count > 0; edge++)
            {
                List<PointF> next = new List<PointF>(cur.Count + 4);
                PointF prev = cur[cur.Count - 1];
                bool prevIn = Inside(prev, edge, x0, y0, x1, y1);
                foreach (PointF pt in cur)
                {
                    bool ptIn = Inside(pt, edge, x0, y0, x1, y1);
                    if (ptIn != prevIn) next.Add(Cross(prev, pt, edge, x0, y0, x1, y1));
                    if (ptIn) next.Add(pt);
                    prev = pt; prevIn = ptIn;
                }
                cur = next;
            }
            return cur.Count >= 3 ? cur.ToArray() : null;
        }

        static bool Inside(PointF p, int edge, float x0, float y0, float x1, float y1)
        {
            return edge == 0 ? p.X >= x0 : edge == 1 ? p.X <= x1 : edge == 2 ? p.Y >= y0 : p.Y <= y1;
        }

        static PointF Cross(PointF a, PointF b, int edge, float x0, float y0, float x1, float y1)
        {
            float dx = b.X - a.X, dy = b.Y - a.Y;
            if (edge < 2) { float x = edge == 0 ? x0 : x1; float t = Math.Abs(dx) < 1e-9f ? 0f : (x - a.X) / dx; return new PointF(x, a.Y + dy * t); }
            else { float y = edge == 2 ? y0 : y1; float t = Math.Abs(dy) < 1e-9f ? 0f : (y - a.Y) / dy; return new PointF(a.X + dx * t, y); }
        }

        // the corners of a shape on the screen, leaving out the ones that are less than a pixel apart (null if nothing is left)
        static PointF[] Dec(WPiece p, float mxc, float myc, float ax, float ay, float kk)
        {
            if ((p.MaxX - p.MinX) * kk < 1.2f && (p.MaxY - p.MinY) * kk < 1.2f) return null;
            PointF[] tmp = new PointF[p.X.Length];
            int n = 0; float lx = -1e9f, ly = -1e9f;
            for (int i = 0; i < p.X.Length; i++)
            {
                float sx = ax + kk * (p.X[i] - mxc), sy = ay - kk * (p.Y[i] - myc);
                if (n > 0 && Math.Abs(sx - lx) + Math.Abs(sy - ly) < 1.2f && i < p.X.Length - 1) continue;
                tmp[n++] = new PointF(sx, sy); lx = sx; ly = sy;
            }
            if (n < 3) return null;
            PointF[] r = new PointF[n];
            Array.Copy(tmp, r, n);
            return r;
        }

        // a patch of ground to tile: dry earth and grass in soft blotches with a fine grain, like the ground in a satellite picture
        static Bitmap groundTex;
        static Bitmap Ground()
        {
            if (groundTex != null) return groundTex;
            const int N = 512, G = 14;
            Random r = new Random(7);
            float[,] grid = new float[G, G];
            for (int i = 0; i < G; i++) for (int j = 0; j < G; j++) grid[i, j] = (float)r.NextDouble();
            Bitmap bmp = new Bitmap(N, N, PixelFormat.Format32bppPArgb);
            BitmapData bd = bmp.LockBits(new Rectangle(0, 0, N, N), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            int[] px = new int[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float gx = (float)x / N * G, gy = (float)y / N * G;
                    int x0 = (int)gx % G, y0 = (int)gy % G, x1 = (x0 + 1) % G, y1 = (y0 + 1) % G;
                    float fx = gx - (int)gx, fy = gy - (int)gy;
                    fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
                    float v = grid[x0, y0] * (1 - fx) * (1 - fy) + grid[x1, y0] * fx * (1 - fy) + grid[x0, y1] * (1 - fx) * fy + grid[x1, y1] * fx * fy;
                    int grain = r.Next(-7, 8);
                    int rr = (int)(100 - 26 * v) + grain, gg = (int)(92 - 2 * v + 0) + grain, bb = (int)(78 - 20 * v) + grain;
                    gg += (int)(14 * v);
                    px[y * N + x] = (255 << 24) | (Math.Max(0, Math.Min(255, rr)) << 16) | (Math.Max(0, Math.Min(255, gg)) << 8) | Math.Max(0, Math.Min(255, bb));
                }
            System.Runtime.InteropServices.Marshal.Copy(px, 0, bd.Scan0, px.Length);
            bmp.UnlockBits(bd);
            groundTex = bmp;
            return groundTex;
        }

        static bool Hit(Poly p, float x0, float y0, float x1, float y1) { return p.MaxX >= x0 && p.MinX <= x1 && p.MaxY >= y0 && p.MinY <= y1; }

        static PointF[] Pts(Poly p, float fx, float fy, float ax, float ay, float kk, float ox, float oy)
        {
            PointF[] r = new PointF[p.X.Length];
            for (int i = 0; i < r.Length; i++) r[i] = new PointF(ax + kk * (p.X[i] - fx) + ox, ay - kk * (p.Y[i] - fy) + oy);
            return r;
        }

        static float H01(int a, int b) { unchecked { int h = a * 73856093 ^ b * 19349663; h ^= h >> 13; h *= 1274126177; h ^= h >> 16; return (h & 0xffff) / 65535f; } }

        static bool Inside(Poly p, float x, float y)
        {
            bool inside = false;
            for (int i = 0, j = p.X.Length - 1; i < p.X.Length; j = i++)
                if (((p.Y[i] > y) != (p.Y[j] > y)) && (x < (p.X[j] - p.X[i]) * (y - p.Y[i]) / (p.Y[j] - p.Y[i]) + p.X[i])) inside = !inside;
            return inside;
        }

        // the city as a satellite picture
        void Paint(Graphics g, float fx, float fy, float ax, float ay, float kk, float x0, float y0, float x1, float y1)
        {
            g.SmoothingMode = kk > 0.7f ? SmoothingMode.AntiAlias : SmoothingMode.HighSpeed;

            // green areas: grass, woods and fields, with trees when close
            Color[] greens = { Color.FromArgb(70, 88, 52), Color.FromArgb(44, 62, 40), Color.FromArgb(104, 104, 66) };
            int trees = 0;
            foreach (Poly p in c.Green)
            {
                if (!Hit(p, x0, y0, x1, y1) || p.X.Length < 3) continue;
                using (SolidBrush b = new SolidBrush(greens[Math.Min(2, p.Kind)])) g.FillPolygon(b, Pts(p, fx, fy, ax, ay, kk, 0f, 0f));
                if (kk < 0.9f || p.Kind == 2) continue;
                float area = (p.MaxX - p.MinX) * (p.MaxY - p.MinY) * 0.55f;
                int n = (int)Math.Min(900f, area / (p.Kind == 1 ? 40f : 220f));
                Random tr = new Random((int)(p.Cx * 31f + p.Cy * 17f));
                for (int k = 0; k < n && trees < 9000; k++)
                {
                    float tx = p.MinX + (float)tr.NextDouble() * (p.MaxX - p.MinX), ty = p.MinY + (float)tr.NextDouble() * (p.MaxY - p.MinY);
                    if (tx < x0 || tx > x1 || ty < y0 || ty > y1 || !Inside(p, tx, ty)) continue;
                    trees++;
                    float r = (2.2f + (float)tr.NextDouble() * 2.4f) * kk;
                    float sx = ax + kk * (tx - fx), sy = ay - kk * (ty - fy);
                    int shade = 38 + tr.Next(30);
                    using (SolidBrush sb = new SolidBrush(Color.FromArgb(90, 0, 0, 0))) g.FillEllipse(sb, sx - r + r * 0.5f, sy - r + r * 0.4f, r * 2f, r * 2f);
                    using (SolidBrush tb = new SolidBrush(Color.FromArgb(235, shade, shade + 34 + tr.Next(20), shade - 6))) g.FillEllipse(tb, sx - r, sy - r, r * 2f, r * 2f);
                }
            }

            // water
            using (SolidBrush water = new SolidBrush(Color.FromArgb(26, 50, 74)))
            using (Pen river = new Pen(Color.FromArgb(30, 58, 84), Math.Max(1.4f, 6f * kk)))
            {
                river.StartCap = LineCap.Round; river.EndCap = LineCap.Round; river.LineJoin = LineJoin.Round;
                foreach (Poly p in c.Water)
                {
                    if (!Hit(p, x0, y0, x1, y1)) continue;
                    if (p.Kind == 1) { if (p.X.Length >= 2) g.DrawLines(river, Pts(p, fx, fy, ax, ay, kk, 0f, 0f)); }
                    else if (p.X.Length >= 3) g.FillPolygon(water, Pts(p, fx, fy, ax, ay, kk, 0f, 0f));
                }
            }

            // railways
            using (Pen bed = new Pen(Color.FromArgb(98, 94, 88), Math.Max(1.3f, 3.6f * kk)))
            using (Pen rail = new Pen(Color.FromArgb(150, 150, 150), Math.Max(0.8f, 1.2f * kk)))
            {
                foreach (Poly p in c.Rails) if (Hit(p, x0, y0, x1, y1) && p.X.Length >= 2) { PointF[] pts = Pts(p, fx, fy, ax, ay, kk, 0f, 0f); g.DrawLines(bed, pts); if (kk > 1.2f) g.DrawLines(rail, pts); }
            }

            // streets: kerbs first (a lighter edge), then the asphalt, the small ones first so the big ones lie on top
            float[] widthM = { 16f, 12f, 10f, 8.5f, 6.5f, 4.5f, 2.4f };
            float[] minPx = { 2.2f, 1.9f, 1.6f, 1.4f, 1.2f, 1.0f, 0.8f };
            Color[] asphalt = { Color.FromArgb(58, 58, 62), Color.FromArgb(60, 60, 64), Color.FromArgb(64, 64, 68), Color.FromArgb(68, 68, 72), Color.FromArgb(72, 72, 76), Color.FromArgb(78, 78, 80), Color.FromArgb(112, 108, 98) };
            if (kk > 0.9f)
            {
                g.SmoothingMode = SmoothingMode.HighSpeed;
                for (int cls = 5; cls >= 0; cls--)
                    using (Pen kerb = new Pen(Color.FromArgb(128, 124, 114), Math.Max(minPx[cls] + 1.5f, (widthM[cls] + 2.2f) * kk)))
                    {
                        kerb.StartCap = LineCap.Round; kerb.EndCap = LineCap.Round; kerb.LineJoin = LineJoin.Round;
                        foreach (Poly p in c.Roads) if (p.Kind == cls && Hit(p, x0, y0, x1, y1) && p.X.Length >= 2) g.DrawLines(kerb, Pts(p, fx, fy, ax, ay, kk, 0f, 0f));
                    }
                g.SmoothingMode = kk > 0.7f ? SmoothingMode.AntiAlias : SmoothingMode.HighSpeed;
            }
            for (int cls = 6; cls >= 0; cls--)
                using (Pen pen = new Pen(asphalt[cls], Math.Max(minPx[cls], widthM[cls] * kk)))
                {
                    pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
                    foreach (Poly p in c.Roads) if (p.Kind == cls && Hit(p, x0, y0, x1, y1) && p.X.Length >= 2) g.DrawLines(pen, Pts(p, fx, fy, ax, ay, kk, 0f, 0f));
                }
            if (kk > 1.8f)
                using (Pen mark = new Pen(Color.FromArgb(150, 214, 200, 130), 1f))
                {
                    mark.DashPattern = new float[] { 6f, 9f };
                    foreach (Poly p in c.Roads) if (p.Kind <= 3 && Hit(p, x0, y0, x1, y1) && p.X.Length >= 2) g.DrawLines(mark, Pts(p, fx, fy, ax, ay, kk, 0f, 0f));
                }

            // buildings: shadows first (the sun is in the north west), then the roofs
            Color[] roofs = {
                Color.FromArgb(120, 114, 106), Color.FromArgb(138, 134, 128), Color.FromArgb(106, 98, 92), Color.FromArgb(152, 120, 100),
                Color.FromArgb(94, 100, 108), Color.FromArgb(162, 158, 150), Color.FromArgb(128, 94, 80), Color.FromArgb(86, 88, 90) };
            SolidBrush[] roofB = new SolidBrush[roofs.Length];
            for (int i = 0; i < roofs.Length; i++) roofB[i] = new SolidBrush(roofs[i]);
            using (SolidBrush shadow = new SolidBrush(Color.FromArgb(120, 6, 6, 10)))
            using (SolidBrush ind = new SolidBrush(Color.FromArgb(150, 152, 156)))
            using (SolidBrush biz = new SolidBrush(Color.FromArgb(168, 164, 158)))
            using (Pen edge = new Pen(Color.FromArgb(150, 40, 38, 36), 1f))
            using (Pen hi = new Pen(Color.FromArgb(120, 232, 228, 220), 1f))
            {
                foreach (Poly p in c.Buildings)
                {
                    if (!Hit(p, x0 - 40f, y0 - 40f, x1 + 40f, y1 + 40f) || p.X.Length < 3) continue;
                    float area = (p.MaxX - p.MinX) * (p.MaxY - p.MinY);
                    float h = (area < 150f ? 5.5f : area < 700f ? 9f : 15f) * (0.75f + 0.5f * H01((int)(p.Cx * 7.3f), (int)(p.Cy * 13.1f)));
                    float sl = h * 0.55f * kk;
                    if (kk > 0.45f) g.FillPolygon(shadow, Pts(p, fx, fy, ax, ay, kk, sl * 0.8f, sl * 0.6f));
                }
                foreach (Poly p in c.Buildings)
                {
                    if (!Hit(p, x0, y0, x1, y1) || p.X.Length < 3) continue;
                    PointF[] pts = Pts(p, fx, fy, ax, ay, kk, 0f, 0f);
                    SolidBrush b = p.Kind == 2 ? ind : p.Kind == 1 ? biz : roofB[(int)(H01((int)(p.Cx * 5.1f), (int)(p.Cy * 9.7f)) * roofB.Length) % roofB.Length];
                    g.FillPolygon(b, pts);
                    if (kk > 0.8f) g.DrawPolygon(edge, pts);
                    if (kk > 2.0f && pts.Length >= 4) g.DrawLine(hi, pts[0], pts[1]);
                }
            }
            foreach (SolidBrush b in roofB) b.Dispose();

            // trees in the gardens
            if (kk >= 1.6f)
            {
                int yard = 0;
                foreach (Poly p in c.Buildings)
                {
                    if (p.Kind != 0 || p.Cx < x0 || p.Cx > x1 || p.Cy < y0 || p.Cy > y1 || yard > 5000) continue;
                    float hv = H01((int)(p.Cx * 3.7f), (int)(p.Cy * 11.3f));
                    if (hv > 0.45f) continue;
                    yard++;
                    float ang = hv * 60f, d = 7f + hv * 12f;
                    float tx = p.Cx + (float)Math.Cos(ang) * d, ty = p.Cy + (float)Math.Sin(ang) * d;
                    float r = (2.0f + hv * 4f) * kk;
                    float sx = ax + kk * (tx - fx), sy = ay - kk * (ty - fy);
                    int shade = 40 + (int)(hv * 60f);
                    using (SolidBrush sb = new SolidBrush(Color.FromArgb(90, 0, 0, 0))) g.FillEllipse(sb, sx - r + r * 0.5f, sy - r + r * 0.4f, r * 2f, r * 2f);
                    using (SolidBrush tb = new SolidBrush(Color.FromArgb(235, shade, shade + 38, shade - 4))) g.FillEllipse(tb, sx - r, sy - r, r * 2f, r * 2f);
                }
            }

            // names of the places, like on a satellite map
            foreach (Place pl in c.Places)
            {
                if (pl.X < x0 || pl.X > x1 || pl.Y < y0 || pl.Y > y1) continue;
                if (pl.Kind == 3 && kk < 1.0f) continue;
                string name = pl.Name.ToUpperInvariant();
                Font font = pl.Kind <= 1 ? bakeSmall : bakeTiny;
                SizeF sz = g.MeasureString(name, font);
                float sx = ax + kk * (pl.X - fx), sy = ay - kk * (pl.Y - fy);
                using (SolidBrush sh = new SolidBrush(Color.FromArgb(160, 0, 0, 0))) g.DrawString(name, font, sh, sx - sz.Width / 2f + 1f, sy - 6f);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(pl.Kind <= 1 ? 230 : 190, 236, 240, 244))) g.DrawString(name, font, b, sx - sz.Width / 2f, sy - 7f);
            }
        }

        // ------------------------------------------------------------------ the pictures

        static float Smooth(float x) { x = Math.Max(0f, Math.Min(1f, x)); return x * x * (3f - 2f * x); }

        PointF S(float x, float y) { PointF a = Anchor(); return new PointF(a.X + camP * (x - camFx), a.Y - camP * (y - camFy)); }

        bool HasTile(int kind, float ppm, float fx, float fy, float margin)
        {
            PointF a = Anchor();
            foreach (Level l in tiles)
            {
                if (l.Kind != kind || Math.Abs(l.Z - ppm) > 0.005f * ppm) continue;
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
                    while (tiles.Count > 22)
                    {
                        int victim = (tiles[0] == curCity || tiles[0] == curWorld) ? 1 : 0;
                        tiles[victim].Bmp.Dispose(); tiles.RemoveAt(victim);
                    }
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
                    bakeDone = Bake((int)q[4], q[1], q[2], q[0], a.X, a.Y, q[3]);
                    if (Environment.GetEnvironmentVariable("HL_BAKELOG") != null) System.IO.File.AppendAllText(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "bake.log"), (int)q[4] + " ppm " + q[0].ToString("0.0000") + " " + sw.ElapsedMilliseconds + " ms\r\n");   // test only
                }
                catch (Exception) { bakeBusy = false; baked++; }
            });
            th.IsBackground = true;
            th.Start();
        }

        // the sharpest picture of the right kind that covers the whole screen
        Level PickLevel(int want)
        {
            PointF a = Anchor();
            Level best = null; float bs = float.MaxValue, bestSlack = float.MinValue; Level safest = null;
            foreach (Level l in tiles)
            {
                float slack = SlackAt(l, camFx, camFy, camP, a.X, a.Y);
                if (l.Kind == want && slack > bestSlack) { bestSlack = slack; safest = l; }
                if (l.Kind != want || slack < (l == (want == 1 ? curCity : curWorld) ? 0f : 8f)) continue;
                float lk = (float)Math.Log(camP / l.Z);
                float score = lk >= 0f ? lk * 1.6f : -lk;   // looking too big (soft) is worse than too small
                if (l == (want == 1 ? curCity : curWorld)) score -= 0.12f;
                if (score < bs) { bs = score; best = l; }
            }
            if (best == null && safest == null)
                foreach (Level l in tiles)
                {
                    float slack = SlackAt(l, camFx, camFy, camP, a.X, a.Y);
                    if (slack > bestSlack) { bestSlack = slack; safest = l; }
                }
            Level pick = best != null ? best : safest;
            if (want == 1) curCity = pick; else curWorld = pick;
            return pick;
        }

        Level curCity, curWorld;

        // copy one picture to the screen (opaque, or faded over what is there)
        void DrawLevel(Graphics g, Level l, float alpha)
        {
            PointF a = Anchor();
            float k = camP / l.Z;
            GraphicsState st = g.Save();
            g.SmoothingMode = SmoothingMode.None; g.CompositingQuality = CompositingQuality.HighSpeed;
            g.PixelOffsetMode = PixelOffsetMode.HighSpeed;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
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
            // from the world to the city: the city picture fades in over the world map while the zoom passes the scale where it starts
            float fade = !cityMode ? 0f : Smooth((camP / CityPpm - 0.8f) / 0.5f);
            Level world0 = fade < 0.999f ? PickLevel(0) : null;
            Level city0 = fade > 0.001f ? PickLevel(1) : null;
            g.CompositingMode = CompositingMode.SourceCopy;
            g.Clear(Color.FromArgb(10, 26, 46));
            if (world0 != null) DrawLevel(g, world0, 1f);
            if (city0 != null) DrawLevel(g, city0, world0 == null ? 1f : fade);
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
            StepSubject(dt);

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
            int kind = cityMode ? 1 : 0;
            if (!HasTile(kind, ppmTrack, lx, ly, 120f)) bakeQueue.Add(new float[] { ppmTrack, lx, ly, 0.3f, kind });
        }

        // the aircraft flies on; people and cars are moved by the city
        void StepSubject(float dt)
        {
            if (cityMode) return;
            subM.X += subM.Dx * planeSpeed * dt; subM.Y += subM.Dy * planeSpeed * dt;
            subM.Cur = planeSpeed;
        }

        void PickSubject()
        {
            string name, job; int age;
            int key = subM.Id * 7 + 3;
            if (Kind == 2) { name = flightCode; job = fromName + " TO " + toName; age = 0; }
            else { name = Names.Of(key); job = Names.JobOf(key); age = Names.AgeOf(key); }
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
            Guard(delegate () { if (cityMode && kk >= 1.4f) DrawSignals(g, kk); });
            Guard(delegate () { if (cityMode && kk >= 0.5f) DrawMovers(g, kk); });
            Guard(delegate () { if (Kind == 2) DrawPlane(g, now, kk); });
            Guard(delegate () { DrawTargets(g, now, kk); });
            Guard(delegate () { DrawGlass(g); });
            Guard(delegate () { f.DrawLockBox(g); });
            Guard(delegate () { f.DrawFeed(g, w.Feed, "THE MACHINE  //  SURVEILLANCE FEED", 36, H - 36 - (10 * 19 + 50), 760, 10); });
            Guard(delegate () { DrawReadout(g, kk); });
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

        // the cars and people as seen from above: a roof and a shadow
        void DrawMovers(Graphics g, float kk)
        {
            g.SmoothingMode = kk > 1.4f ? SmoothingMode.AntiAlias : SmoothingMode.None;
            float sh = Math.Max(1f, 0.9f * kk);
            foreach (Mover m in w.Cars)
            {
                PointF q = S(m.X + m.Dy * 1.8f, m.Y - m.Dx * 1.8f);
                if (q.X < -20 || q.X > W + 20 || q.Y < -20 || q.Y > H + 20) continue;
                SolidBrush body = carBrush[m.Id % carBrush.Length];
                if (kk >= 1.1f)
                {
                    float fx = m.Dx, fy = -m.Dy;               // forward, on the screen
                    float L = Math.Max(6f, 4.4f * kk) / 2f, Wd = Math.Max(3.2f, 1.9f * kk) / 2f;
                    float rx = -fy, ry = fx;
                    PointF[] car = {
                        new PointF(q.X + fx * L + rx * Wd, q.Y + fy * L + ry * Wd), new PointF(q.X + fx * L - rx * Wd, q.Y + fy * L - ry * Wd),
                        new PointF(q.X - fx * L - rx * Wd, q.Y - fy * L - ry * Wd), new PointF(q.X - fx * L + rx * Wd, q.Y - fy * L + ry * Wd) };
                    PointF[] shad = new PointF[4];
                    for (int i = 0; i < 4; i++) shad[i] = new PointF(car[i].X + sh, car[i].Y + sh * 0.8f);
                    g.FillPolygon(shadowBrush, shad);
                    g.FillPolygon(body, car);
                    if (kk > 2.2f)
                    {
                        float wl = L * 0.45f;
                        PointF[] gl2 = {
                            new PointF(q.X + fx * wl + rx * Wd * 0.8f, q.Y + fy * wl + ry * Wd * 0.8f), new PointF(q.X + fx * wl - rx * Wd * 0.8f, q.Y + fy * wl - ry * Wd * 0.8f),
                            new PointF(q.X + fx * wl * 0.3f - rx * Wd * 0.8f, q.Y + fy * wl * 0.3f - ry * Wd * 0.8f), new PointF(q.X + fx * wl * 0.3f + rx * Wd * 0.8f, q.Y + fy * wl * 0.3f + ry * Wd * 0.8f) };
                        using (SolidBrush gb = new SolidBrush(Color.FromArgb(150, 20, 28, 36))) g.FillPolygon(gb, gl2);
                    }
                }
                else g.FillRectangle(body, q.X - 1.2f, q.Y - 1.2f, 2.4f, 2.4f);
            }
            float ps = Math.Max(2.2f, 0.8f * kk);
            foreach (Mover m in w.Peds)
            {
                PointF q = S(m.X, m.Y);
                if (q.X < -10 || q.X > W + 10 || q.Y < -10 || q.Y > H + 10) continue;
                if (kk >= 1.4f) g.FillEllipse(shadowBrush, q.X - ps / 2f + sh * 0.6f, q.Y - ps / 2f + sh * 0.5f, ps, ps);
                g.FillEllipse(pedBrush[m.Id % pedBrush.Length], q.X - ps / 2f, q.Y - ps / 2f, ps, ps);
            }
        }

        // the aircraft seen from above, with its shadow, its trail and the way it is going
        void DrawPlane(Graphics g, DateTime now, float kk)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            PointF q = S(subM.X, subM.Y);
            float fx = subM.Dx, fy = -subM.Dy, rx = -fy, ry = fx;
            using (Pen route = new Pen(Color.FromArgb(140, 120, 230, 255), 1.5f))
            {
                route.DashStyle = DashStyle.Dash;
                g.DrawLine(route, q.X, q.Y, q.X + fx * 3000f, q.Y + fy * 3000f);
            }
            if (subT != null && subT.Trail.Count > 1)
            {
                PointF[] pts = new PointF[subT.Trail.Count + 1];
                for (int i = 0; i < subT.Trail.Count; i++) pts[i] = S(subT.Trail[i][0], subT.Trail[i][1]);
                pts[pts.Length - 1] = q;
                using (Pen tp = new Pen(Color.FromArgb(170, 255, 255, 255), 2f)) g.DrawLines(tp, pts);
            }
            float s = Math.Max(9f, Math.Min(46f, kk * 3600f));
            PointF[] unit = { new PointF(1.0f, 0f), new PointF(0.25f, 0.09f), new PointF(0.1f, 1.0f), new PointF(-0.05f, 1.0f), new PointF(-0.12f, 0.12f), new PointF(-0.8f, 0.45f), new PointF(-0.9f, 0.4f), new PointF(-0.8f, 0f), new PointF(-0.9f, -0.4f), new PointF(-0.8f, -0.45f), new PointF(-0.12f, -0.12f), new PointF(-0.05f, -1.0f), new PointF(0.1f, -1.0f), new PointF(0.25f, -0.09f) };
            PointF[] body = new PointF[unit.Length], shad = new PointF[unit.Length];
            for (int i = 0; i < unit.Length; i++)
            {
                body[i] = new PointF(q.X + fx * unit[i].X * s + rx * unit[i].Y * s, q.Y + fy * unit[i].X * s + ry * unit[i].Y * s);
                shad[i] = new PointF(body[i].X + s * 0.18f, body[i].Y + s * 0.25f);
            }
            g.FillPolygon(shadowBrush, shad);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(240, 238, 240, 244))) g.FillPolygon(b, body);
            using (Pen e = new Pen(Color.FromArgb(160, 60, 70, 90), 1f)) g.DrawPolygon(e, body);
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
                float h = (t.State == 0 ? 30f : 24f) + (t.Kind == 2 ? 14f : 0f);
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
                    g.DrawString((t.Kind == 2 ? "FLIGHT " : "") + t.Name + "   #" + t.Id, look.Tiny, wb, r0.X + 10f, r0.Y + 5f);
                    g.DrawString(t.Kind == 2 ? t.Job + "   FL" + flightLevel + "  " + (int)(planeSpeed * 3.6f) + " KM/H" : t.KindText + "   AGE " + t.Age + "   " + t.Job, look.Tiny, mb, r0.X + 10f, r0.Y + 21f);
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
            double lat = lat0 + camFy / 110574.0, lon = lon0 + camFx / (cosL0 * 111320.0);
            CultureInfo ci = CultureInfo.InvariantCulture;
            double mpp = 1.0 / kk;
            int alt = (int)(290 + 120 * Math.Log(Math.Max(0.2, 3.6 / kk), 2));
            string where = cityMode ? c.Name.ToUpperInvariant() : "OPEN AIRSPACE";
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
