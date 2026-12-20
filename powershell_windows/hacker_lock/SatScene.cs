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

        readonly SolidBrush shadowBrush;

        // kind 0 or 1: follow someone in the city of this watch. Kind 2: follow an aircraft that is at lat, lon flying on a bearing.
        public SatScene(SaverForm form, Globe globe, Watch watch, int kind, float startPpm, double planeLat, double planeLon, double bearingDeg, string from, string to)
        {
            f = form; gl = globe; w = watch; world = globe.W; c = w.City; look = form.Look; W = form.W; H = form.H;
            Kind = kind; cityMode = kind != 2;
            shadowBrush = new SolidBrush(Color.FromArgb(110, 0, 0, 0));
            bakeSmall = new Font(look.Small.FontFamily, look.Small.Size, look.Small.Style);
            bakeTiny = new Font(look.Tiny.FontFamily, look.Tiny.Size, look.Tiny.Style);

            ppm0 = startPpm;
            if (cityMode)
            {
                lat0 = c.Lat0; lon0 = c.Lon0;
                subM = ChooseMover();
                ppmTrack = kind == 1 ? 4.5f : 6.0f;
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
                float rc = (float)Math.Pow(ppmTrack / CityPpm, 1.0 / 3.0);
                bakeQueue.Add(new float[] { CityPpm, fx, fy, 0.3f, 1f });
                bakeQueue.Add(new float[] { CityPpm * rc, fx, fy, 0.3f, 1f });
                bakeQueue.Add(new float[] { CityPpm * rc * rc, fx, fy, 0.3f, 1f });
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
                    g.Clear(Color.FromArgb(4, 14, 30));
                    g.TranslateTransform(padX, padY);
                    PaintWorld(g, padX, padY, fx, fy, ax, ay, ppm);
                }
                else
                {
                    float x0 = fx + (-padX - ax) / ppm, x1 = fx + (W + padX - ax) / ppm;
                    float y1 = fy + (ay + padY) / ppm, y0 = fy - (H + padY - ay) / ppm;
                    g.Clear(Color.FromArgb(3, 8, 13));
                    g.TranslateTransform(padX, padY);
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

            // the land and the borders, in the same colours as the globe
            Color[] land = { Color.FromArgb(24, 40, 56), Color.FromArgb(27, 44, 60), Color.FromArgb(22, 37, 53), Color.FromArgb(28, 42, 57), Color.FromArgb(23, 41, 58) };
            SolidBrush[] landB = new SolidBrush[land.Length];
            for (int i = 0; i < land.Length; i++) landB[i] = new SolidBrush(land[i]);
            List<PointF[]> shapes = new List<PointF[]>();
            foreach (WCountry co in world.Countries)
                foreach (WPiece p in co.Pieces)
                {
                    if (p.MaxX < bx0 || p.MinX > bx1 || p.MaxY < by0 || p.MinY > by1) continue;
                    PointF[] pts = ClipPoly(Dec(p, mxc, myc, ax, ay, kk), cx0, cy0, cx1, cy1);
                    if (pts == null) continue;
                    shapes.Add(pts);
                    g.FillPolygon(landB[co.Shade % landB.Length], pts);
                }
            foreach (SolidBrush b0 in landB) b0.Dispose();
            using (Pen border = new Pen(Color.FromArgb(150, 110, 150, 190), 1.4f))
                foreach (PointF[] pts in shapes) g.DrawPolygon(border, pts);
            using (SolidBrush water = new SolidBrush(Color.FromArgb(5, 14, 28)))
                foreach (WPiece p in world.Lakes)
                {
                    if (p.MaxX < bx0 || p.MinX > bx1 || p.MaxY < by0 || p.MinY > by1) continue;
                    PointF[] pts = ClipPoly(Dec(p, mxc, myc, ax, ay, kk), cx0, cy0, cx1, cy1);
                    if (pts != null) g.FillPolygon(water, pts);
                }
            if (ppm > 6e-4f)
                using (Pen admin = new Pen(Color.FromArgb(70, 110, 150, 190), 1f))
                    foreach (WPiece p in world.Admin1)
                    {
                        if (p.MaxX < bx0 || p.MinX > bx1 || p.MaxY < by0 || p.MinY > by1) continue;
                        PointF[] pts = Dec(p, mxc, myc, ax, ay, kk);
                        if (pts != null) DrawRuns(g, admin, pts, cx0, cy0, cx1, cy1);
                    }
            using (Pen river = new Pen(Color.FromArgb(120, 40, 100, 190), Math.Max(1f, Math.Min(2.5f, ppm * 600f))))
                foreach (WPiece p in world.Rivers)
                {
                    if (p.MaxX < bx0 || p.MinX > bx1 || p.MaxY < by0 || p.MinY > by1) continue;
                    PointF[] pts = Dec(p, mxc, myc, ax, ay, kk);
                    if (pts != null) DrawRuns(g, river, pts, cx0, cy0, cx1, cy1);
                }
            // built up areas
            using (SolidBrush urban = new SolidBrush(Color.FromArgb(120, 24, 80, 96)))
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
            using (Pen grid = new Pen(Color.FromArgb(40, 110, 160, 210), 1f))
            using (SolidBrush lab = new SolidBrush(Color.FromArgb(120, 150, 190, 230)))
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
                using (SolidBrush glow = new SolidBrush(Color.FromArgb(ct.Home ? 80 : 40, 90, 230, 205))) g.FillEllipse(glow, sx - r * 2.2f, sy - r * 2.2f, r * 4.4f, r * 4.4f);
                using (SolidBrush dot = new SolidBrush(Color.FromArgb(235, 130, 245, 220))) g.FillEllipse(dot, sx - r * 0.7f, sy - r * 0.7f, r * 1.4f, r * 1.4f);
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

        static bool Hit(Poly p, float x0, float y0, float x1, float y1) { return p.MaxX >= x0 && p.MinX <= x1 && p.MaxY >= y0 && p.MinY <= y1; }

        static PointF[] Pts(Poly p, float fx, float fy, float ax, float ay, float kk, float ox, float oy)
        {
            PointF[] r = new PointF[p.X.Length];
            for (int i = 0; i < r.Length; i++) r[i] = new PointF(ax + kk * (p.X[i] - fx) + ox, ay - kk * (p.Y[i] - fy) + oy);
            return r;
        }

        // the city, as a map in the same colours as the globe and the world map: every house a device
        void Paint(Graphics g, float fx, float fy, float ax, float ay, float kk, float x0, float y0, float x1, float y1)
        {
            g.SmoothingMode = SmoothingMode.HighSpeed;
            // a grid, every so many metres
            float[] steps = { 100f, 250f, 500f, 1000f, 2000f, 5000f };
            float gs = steps[steps.Length - 1];
            foreach (float st in steps) if (st * kk >= 130f) { gs = st; break; }
            using (Pen grid = new Pen(Color.FromArgb(22, 110, 160, 210), 1f))
                {
                    for (float gx = (float)Math.Ceiling(x0 / gs) * gs; gx < x1; gx += gs) { float sx = ax + kk * (gx - fx); g.DrawLine(grid, sx, ay - kk * (y1 - fy), sx, ay - kk * (y0 - fy)); }
                    for (float gy = (float)Math.Ceiling(y0 / gs) * gs; gy < y1; gy += gs) { float sy = ay - kk * (gy - fy); g.DrawLine(grid, ax + kk * (x0 - fx), sy, ax + kk * (x1 - fx), sy); }
                }

            // green areas and water
            Color[] greens = { Color.FromArgb(10, 34, 30), Color.FromArgb(8, 28, 24), Color.FromArgb(9, 24, 22) };
            foreach (Poly p in c.Green)
            {
                if (!Hit(p, x0, y0, x1, y1) || p.X.Length < 3) continue;
                using (SolidBrush b = new SolidBrush(greens[Math.Min(2, p.Kind)])) g.FillPolygon(b, Pts(p, fx, fy, ax, ay, kk, 0f, 0f));
            }
            g.SmoothingMode = kk > 0.7f ? SmoothingMode.AntiAlias : SmoothingMode.HighSpeed;
            using (SolidBrush water = new SolidBrush(Color.FromArgb(5, 18, 42)))
            using (Pen river = new Pen(Color.FromArgb(40, 100, 190), Math.Max(1.2f, 3f * kk)))
                foreach (Poly p in c.Water)
                {
                    if (!Hit(p, x0, y0, x1, y1)) continue;
                    if (p.Kind == 1) { if (p.X.Length >= 2) g.DrawLines(river, Pts(p, fx, fy, ax, ay, kk, 0f, 0f)); }
                    else if (p.X.Length >= 3) g.FillPolygon(water, Pts(p, fx, fy, ax, ay, kk, 0f, 0f));
                }

            // buildings, each one carrying a device
            Color[] fills = { Color.FromArgb(34, 54, 76), Color.FromArgb(66, 60, 40), Color.FromArgb(60, 44, 72), Color.FromArgb(26, 38, 52) };
            Color[] dots = { Color.FromArgb(70, 215, 185), Color.FromArgb(235, 195, 85), Color.FromArgb(195, 120, 235), Color.FromArgb(0, 0, 0, 0) };
            bool outline = kk > 0.3f;
            SolidBrush[] bf = new SolidBrush[4];
            for (int i = 0; i < 4; i++) bf[i] = new SolidBrush(fills[i]);
            using (Pen edge = new Pen(Color.FromArgb(110, 140, 180), 1f))
                foreach (Poly p in c.Buildings)
                {
                    if (!Hit(p, x0, y0, x1, y1) || p.X.Length < 3) continue;
                    PointF[] pts = Pts(p, fx, fy, ax, ay, kk, 0f, 0f);
                    g.FillPolygon(bf[p.Kind], pts);
                    if (outline) g.DrawPolygon(edge, pts);
                }
            foreach (SolidBrush b in bf) b.Dispose();
            float ds = Math.Max(1.6f, Math.Min(5f, kk * 5f));
            SolidBrush[] db = new SolidBrush[3];
            for (int i = 0; i < 3; i++) db[i] = new SolidBrush(dots[i]);
            foreach (Poly p in c.Buildings)
            {
                if (p.Kind > 2 || p.Cx < x0 || p.Cx > x1 || p.Cy < y0 || p.Cy > y1) continue;
                g.FillRectangle(db[p.Kind], ax + kk * (p.Cx - fx) - ds / 2f, ay - kk * (p.Cy - fy) - ds / 2f, ds, ds);
            }
            foreach (SolidBrush b in db) b.Dispose();

            // railways
            using (Pen rail = new Pen(Color.FromArgb(150, 160, 176), Math.Max(1.3f, 3f * kk)))
            {
                rail.DashPattern = new float[] { 4f, 2f };
                foreach (Poly p in c.Rails) if (Hit(p, x0, y0, x1, y1) && p.X.Length >= 2) g.DrawLines(rail, Pts(p, fx, fy, ax, ay, kk, 0f, 0f));
            }

            // streets: the small ones first so the big ones lie on top
            float[] widthM = { 14f, 10f, 8f, 7f, 5.5f, 3.5f, 1.6f };
            float[] minPx = { 1.9f, 1.6f, 1.4f, 1.2f, 1.0f, 0.8f, 0.6f };
            Color[] roadCol = { Color.FromArgb(240, 246, 252), Color.FromArgb(214, 226, 238), Color.FromArgb(184, 200, 216), Color.FromArgb(156, 174, 194), Color.FromArgb(126, 146, 168), Color.FromArgb(92, 112, 132), Color.FromArgb(70, 90, 108) };
            for (int cls = 6; cls >= 0; cls--)
                using (Pen pen = new Pen(roadCol[cls], Math.Max(minPx[cls], widthM[cls] * kk)))
                {
                    pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
                    foreach (Poly p in c.Roads) if (p.Kind == cls && Hit(p, x0, y0, x1, y1) && p.X.Length >= 2) g.DrawLines(pen, Pts(p, fx, fy, ax, ay, kk, 0f, 0f));
                }

            // CCTV cameras
            using (Pen cam = new Pen(Color.FromArgb(230, 150, 60), 1.5f))
                foreach (float[] cm in c.Cams)
                {
                    if (cm[0] < x0 || cm[0] > x1 || cm[1] < y0 || cm[1] > y1) continue;
                    float sx = ax + kk * (cm[0] - fx), sy = ay - kk * (cm[1] - fy);
                    g.DrawPolygon(cam, new[] { new PointF(sx, sy - 4f), new PointF(sx + 4f, sy), new PointF(sx, sy + 4f), new PointF(sx - 4f, sy) });
                }

            // names of the places
            foreach (Place pl in c.Places)
            {
                if (pl.X < x0 || pl.X > x1 || pl.Y < y0 || pl.Y > y1) continue;
                if (pl.Kind == 3 && kk < 0.3f) continue;
                string name = pl.Name.ToUpperInvariant();
                Font font = pl.Kind <= 1 ? bakeSmall : bakeTiny;
                SizeF sz = g.MeasureString(name, font);
                float sx = ax + kk * (pl.X - fx), sy = ay - kk * (pl.Y - fy);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(pl.Kind <= 1 ? 200 : 150, 190, 208, 228))) g.DrawString(name, font, b, sx - sz.Width / 2f, sy - 7f);
            }
        }

        // ------------------------------------------------------------------ the pictures

        static float Smooth(float x) { x = Math.Max(0f, Math.Min(1f, x)); return x * x * (3f - 2f * x); }

        // a place on the earth (latitude, longitude) as a point on the flat map
        bool FlatPt(double lat, double lon, out PointF p)
        {
            PointF a = Anchor();
            float kk = camP * (float)cosL0;
            float mxc = mx0 + camFx / (float)cosL0, myc = my0 + camFy / (float)cosL0;
            p = new PointF(a.X + kk * (Merc.X(lon) - mxc), a.Y - kk * (Merc.Y(lat) - myc));
            return p.X > -200 && p.X < W + 200 && p.Y > -200 && p.Y < H + 200;
        }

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
            g.Clear(Color.FromArgb(4, 14, 30));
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
                string who = Kind == 2 ? flightCode : subT.Name;
                if (subT.State == 0) T("$ ./locate --target \"" + who + "\" --sat 14");
                else if (subT.State == 1) T("$ ./track --id " + subT.Id + " --feed " + (Kind == 2 ? "adsb,acars" : "cell,gps"));
                else if (subT.State == 2) T(Kind == 2 ? "$ ./breach --transponder " + subT.Id + " --vector acars" : "$ ./breach --imei " + rnd.Next(10, 99) + "-" + rnd.Next(100000, 999999) + " --vector baseband-lte");
                else { T("[+] " + (Kind == 2 ? "FLIGHT SYSTEMS" : "HANDSET") + ": ACCESS GRANTED"); T("root@target:~# id"); T("uid=0(root) gid=0(root) groups=0(root)"); }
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
            gl.Overlay.Ppm = camP;
            Guard(delegate () { if (camP < 0.05f) gl.Overlay.Draw(g, FlatPt, camP, look, false); });
            Guard(delegate () { if (cityMode && kk >= 1.4f) DrawSignals(g, kk); });
            Guard(delegate () { if (cityMode && kk >= 0.5f) DrawMovers(g, kk); });
            Guard(delegate () { if (Kind == 2) DrawPlane(g, now, kk); });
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
            // an airliner from above: tapered fuselage, swept wings with engines, tail plane and fin, a soft shadow, lights
            float s = Math.Max(11f, Math.Min(54f, kk * 3600f));
            double secs = (now - DateTime.UtcNow.Date).TotalSeconds;
            Func<PointF[], float, float, PointF[]> xf = delegate (PointF[] u, float ox, float oy)
            {
                PointF[] r = new PointF[u.Length];
                for (int i = 0; i < u.Length; i++)
                    r[i] = new PointF(q.X + ox + fx * u[i].X * s + rx * u[i].Y * s, q.Y + oy + fy * u[i].X * s + ry * u[i].Y * s);
                return r;
            };
            PointF[] fus = Mirror(new[] { new PointF(1.0f, 0f), new PointF(0.96f, 0.03f), new PointF(0.88f, 0.055f), new PointF(0.7f, 0.07f), new PointF(-0.55f, 0.07f), new PointF(-0.8f, 0.05f), new PointF(-0.95f, 0.028f), new PointF(-1.0f, 0.012f) });
            PointF[] wing = { new PointF(0.16f, 0.06f), new PointF(-0.34f, 0.84f), new PointF(-0.46f, 0.84f), new PointF(-0.46f, 0.74f), new PointF(-0.30f, 0.06f), new PointF(-0.30f, -0.06f), new PointF(-0.46f, -0.74f), new PointF(-0.46f, -0.84f), new PointF(-0.34f, -0.84f), new PointF(0.16f, -0.06f) };
            PointF[] tail = { new PointF(-0.80f, 0.04f), new PointF(-0.99f, 0.34f), new PointF(-1.06f, 0.34f), new PointF(-1.06f, 0.30f), new PointF(-0.97f, 0.04f), new PointF(-0.97f, -0.04f), new PointF(-1.06f, -0.30f), new PointF(-1.06f, -0.34f), new PointF(-0.99f, -0.34f), new PointF(-0.80f, -0.04f) };
            float sdx = s * 0.12f, sdy = s * 0.17f;
            using (SolidBrush sh = new SolidBrush(Color.FromArgb(44, 0, 0, 0)))
            {
                g.FillPolygon(sh, xf(wing, sdx, sdy)); g.FillPolygon(sh, xf(tail, sdx, sdy)); g.FillPolygon(sh, xf(fus, sdx, sdy));
            }
            using (SolidBrush wb = new SolidBrush(Color.FromArgb(244, 196, 205, 218)))
            using (SolidBrush fb2 = new SolidBrush(Color.FromArgb(250, 238, 242, 248)))
            using (SolidBrush eb = new SolidBrush(Color.FromArgb(245, 120, 132, 150)))
            using (Pen edge = new Pen(Color.FromArgb(140, 50, 62, 82), 1f))
            {
                PointF[] w = xf(wing, 0f, 0f), t2 = xf(tail, 0f, 0f), f2 = xf(fus, 0f, 0f);
                g.FillPolygon(wb, w); g.DrawPolygon(edge, w);
                g.FillPolygon(wb, t2); g.DrawPolygon(edge, t2);
                // engines under the wings
                foreach (float side in new float[] { -1f, 1f })
                {
                    PointF[] en = xf(new[] { new PointF(0.12f, side * 0.30f - 0.035f), new PointF(0.12f, side * 0.30f + 0.035f), new PointF(-0.10f, side * 0.30f + 0.035f), new PointF(-0.10f, side * 0.30f - 0.035f) }, 0f, 0f);
                    g.FillPolygon(eb, en);
                }
                g.FillPolygon(fb2, f2); g.DrawPolygon(edge, f2);
                // the cockpit windows and the line of cabin windows
                using (SolidBrush ck = new SolidBrush(Color.FromArgb(200, 40, 52, 70)))
                    g.FillPolygon(ck, xf(new[] { new PointF(0.88f, 0.0f), new PointF(0.82f, 0.034f), new PointF(0.78f, 0.0f), new PointF(0.82f, -0.034f) }, 0f, 0f));
                using (Pen win = new Pen(Color.FromArgb(110, 70, 85, 110), Math.Max(1f, s * 0.018f)))
                {
                    PointF[] a1 = xf(new[] { new PointF(0.70f, 0.045f), new PointF(-0.55f, 0.045f) }, 0f, 0f), a2 = xf(new[] { new PointF(0.70f, -0.045f), new PointF(-0.55f, -0.045f) }, 0f, 0f);
                    g.DrawLine(win, a1[0], a1[1]); g.DrawLine(win, a2[0], a2[1]);
                }
                // a stripe down the middle of the fuselage in the colour of the saver
                using (Pen st = new Pen(Color.FromArgb(150, 90, 200, 225), Math.Max(1f, s * 0.03f)))
                {
                    PointF[] sp = xf(new[] { new PointF(0.62f, 0f), new PointF(-0.70f, 0f) }, 0f, 0f);
                    g.DrawLine(st, sp[0], sp[1]);
                }
            }
            // navigation lights: red left, green right, a white strobe on the tail
            float lr = Math.Max(1.6f, s * 0.045f);
            PointF[] lp = xf(new[] { new PointF(-0.40f, -0.84f), new PointF(-0.40f, 0.84f), new PointF(-1.04f, 0f) }, 0f, 0f);
            using (SolidBrush rb = new SolidBrush(Color.FromArgb(240, 255, 60, 50))) g.FillEllipse(rb, lp[0].X - lr, lp[0].Y - lr, lr * 2f, lr * 2f);
            using (SolidBrush gb = new SolidBrush(Color.FromArgb(240, 70, 255, 110))) g.FillEllipse(gb, lp[1].X - lr, lp[1].Y - lr, lr * 2f, lr * 2f);
            if (secs % 1.3 < 0.12) using (SolidBrush wbr = new SolidBrush(Color.FromArgb(255, 255, 255, 255))) g.FillEllipse(wbr, lp[2].X - lr * 1.4f, lp[2].Y - lr * 1.4f, lr * 2.8f, lr * 2.8f);
        }

        // a half outline (one side, nose to tail) as a whole outline
        static PointF[] Mirror(PointF[] half)
        {
            PointF[] r = new PointF[half.Length * 2];
            for (int i = 0; i < half.Length; i++) { r[i] = half[i]; r[r.Length - 1 - i] = new PointF(half[i].X, -half[i].Y); }
            return r;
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
