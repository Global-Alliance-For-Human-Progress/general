// Paints one picture of the map at one scale: the terrain from TerrainRaster, then the lines of latitude and
// longitude, the highways, every city's built up area, and where the zoom is close enough the streets and buildings
// of the cities in view (made by CityGen). It is the only map painter: the globe's texture, the flat world map and the
// street all come from it, so they are always the same map and only the amount of detail changes with the zoom.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;

namespace HackerLock
{
    class MapPainter
    {
        readonly WorldData world;
        readonly Func<WCity, City> cityOf;
        readonly Font small, tiny;
        readonly int W, H;
        readonly double mx0, my0, cosL0;       // the origin of the local metres the camera works in
        readonly float dotScale;               // how many screen pixels a pixel of the globe's texture is, where the globe hands over to the flat map

        public MapPainter(WorldData w, Func<WCity, City> cityOf, double lat0, double lon0, int width, int height, Font small, Font tiny, float dotScale)
        {
            world = w; this.cityOf = cityOf; this.small = small; this.tiny = tiny; W = width; H = height; this.dotScale = dotScale;
            mx0 = Merc.XD(lon0); my0 = Merc.YD(lat0); cosL0 = Math.Cos(lat0 * Math.PI / 180.0);
        }

        static float Smooth(float a, float b, float x) { float t = Math.Max(0f, Math.Min(1f, (x - a) / (b - a))); return t * t * (3f - 2f * t); }
        static int A(float v) { return Math.Max(0, Math.Min(255, (int)v)); }

        // ------------------------------------------------------------------ the shared look of a city seen from far away

        // the small towns are dimmer so the big cities stand out
        public static float DotAlpha(WCity c) { return c.Pop > 4000000 ? 1f : c.Pop > 1500000 ? 0.8f : 0.55f; }

        public static float DotRadius(WCity c) { return (float)Math.Max(3.0, Math.Min(11.0, Math.Log10(Math.Max(1000, c.Pop)) * 1.7 - 5.5)); }

        // the glow and the bright dot of a city (r in pixels)
        public static void DrawDot(Graphics g, float x, float y, float r, bool home, float alpha)
        {
            if (alpha <= 0.01f) return;
            using (SolidBrush glow = new SolidBrush(Color.FromArgb(A((home ? 80 : 34) * alpha), 90, 230, 205))) g.FillEllipse(glow, x - r * 2.2f, y - r * 2.2f, r * 4.4f, r * 4.4f);
            using (SolidBrush dot = new SolidBrush(Color.FromArgb(A(235 * alpha), 130, 245, 220))) g.FillEllipse(dot, x - r * 0.55f, y - r * 0.55f, r * 1.1f, r * 1.1f);
        }

        // ------------------------------------------------------------------ one picture

        // fx, fy: the map point (local metres east and north of the origin) at the screen point ax, ay; ppm: pixels a metre.
        public Bitmap Paint(float fx, float fy, float ppm, float ax, float ay, float padFrac)
        {
            int padX = (int)(W * padFrac), padY = (int)(H * padFrac);
            int TW = W + 2 * padX, TH = H + 2 * padY;

            // the land, sea, rivers and borders
            double[] lon = new double[TW + 1], lat = new double[TH + 1], mpp = new double[TH];
            for (int c = 0; c <= TW; c++) lon[c] = Merc.LonD(mx0 + (fx + (c - padX - ax) / ppm) / cosL0) * Math.PI / 180.0;
            for (int r = 0; r <= TH; r++) lat[r] = Merc.LatD(my0 + (fy - (r - padY - ay) / ppm) / cosL0) * Math.PI / 180.0;
            for (int r = 0; r < TH; r++) mpp[r] = (1.0 / ppm) * Math.Cos(0.5 * (lat[r] + lat[r + 1])) / cosL0;
            int[] px = TerrainRaster.Render(TW, TH, lon, lat, mpp, mpp);
            Bitmap bmp = new Bitmap(TW, TH, PixelFormat.Format32bppPArgb);
            BitmapData bd = bmp.LockBits(new Rectangle(0, 0, TW, TH), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            Marshal.Copy(px, 0, bd.Scan0, px.Length);
            bmp.UnlockBits(bd);

            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                g.TranslateTransform(padX, padY);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                View v = new View();
                v.Fx = fx; v.Fy = fy; v.Ppm = ppm; v.Ax = ax; v.Ay = ay; v.PadX = padX; v.PadY = padY;
                v.Kk = ppm * (float)cosL0;                                          // pixels a Mercator metre
                v.Mxc = mx0 + fx / cosL0; v.Myc = my0 + fy / cosL0;
                v.DotK = (float)Math.Sqrt(Math.Max(0.2, Math.Cos(Merc.LatD(v.Myc) * Math.PI / 180.0)));
                v.X0 = -padX - 60f; v.Y0 = -padY - 60f; v.X1 = W + padX + 60f; v.Y1 = H + padY + 60f;
                v.Bx0 = v.Mxc + (v.X0 - ax) / v.Kk; v.Bx1 = v.Mxc + (v.X1 - ax) / v.Kk;
                v.By1 = v.Myc + (ay - v.Y0) / v.Kk; v.By0 = v.Myc - (v.Y1 - ay) / v.Kk;
                Graticule(g, v);
                Highways(g, v);
                Cities(g, v);
                Labels(g, v);
            }
            return bmp;
        }

        class View
        {
            public float Fx, Fy, Ppm, Ax, Ay, Kk, X0, Y0, X1, Y1;
            public int PadX, PadY;
            public double Mxc, Myc, Bx0, Bx1, By0, By1;     // the view in Mercator metres
            public float DotK;                               // the dots are drawn on the globe's texture, where they are squeezed sideways by the latitude
        }

        PointF Scr(View v, double mx, double my) { return new PointF((float)(v.Ax + v.Kk * (mx - v.Mxc)), (float)(v.Ay - v.Kk * (my - v.Myc))); }

        // ------------------------------------------------------------------ lines of latitude and longitude

        void Graticule(Graphics g, View v)
        {
            double[] steps = { 30, 15, 5, 2, 1, 0.5, 0.2, 0.1, 0.05, 0.02, 0.01, 0.005, 0.002, 0.001 };
            double gs = 30;
            foreach (double s in steps) if (s * 111320.0 * cosL0 * v.Ppm >= 150.0) gs = s;
            string fmt = gs >= 1 ? "0" : gs >= 0.1 ? "0.0" : gs >= 0.01 ? "0.00" : "0.000";
            using (Pen grid = new Pen(Color.FromArgb(40, 110, 160, 210), 1f))
            using (SolidBrush lab = new SolidBrush(Color.FromArgb(120, 150, 190, 230)))
            {
                double lonA = Merc.LonD(v.Bx0), lonB = Merc.LonD(v.Bx1), latA = Merc.LatD(v.By0), latB = Merc.LatD(v.By1);
                for (double lo = Math.Ceiling(lonA / gs) * gs; lo < lonB; lo += gs)
                {
                    float sx = (float)(v.Ax + v.Kk * (Merc.XD(lo) - v.Mxc));
                    g.DrawLine(grid, sx, v.Y0, sx, v.Y1);
                    g.DrawString(Math.Abs(lo).ToString(fmt, CultureInfo.InvariantCulture) + (lo < 0 ? " W" : " E"), tiny, lab, sx + 3f, 6f);
                }
                for (double la = Math.Ceiling(latA / gs) * gs; la < latB; la += gs)
                {
                    float sy = (float)(v.Ay - v.Kk * (Merc.YD(la) - v.Myc));
                    g.DrawLine(grid, v.X0, sy, v.X1, sy);
                    g.DrawString(Math.Abs(la).ToString(fmt, CultureInfo.InvariantCulture) + (la < 0 ? " S" : " N"), tiny, lab, 6f, sy - 14f);
                }
            }
        }

        // ------------------------------------------------------------------ the highways between cities

        // a line cut to the rectangle (Liang and Barsky); false if none of it is inside
        static bool Clip(ref float x0, ref float y0, ref float x1, ref float y1, float xmin, float ymin, float xmax, float ymax)
        {
            float t0 = 0f, t1 = 1f, dx = x1 - x0, dy = y1 - y0;
            float[] p = { -dx, dx, -dy, dy }, q = { x0 - xmin, xmax - x0, y0 - ymin, ymax - y0 };
            for (int i = 0; i < 4; i++)
            {
                if (Math.Abs(p[i]) < 1e-9f) { if (q[i] < 0) return false; continue; }
                float r = q[i] / p[i];
                if (p[i] < 0) { if (r > t1) return false; if (r > t0) t0 = r; }
                else { if (r < t0) return false; if (r < t1) t1 = r; }
            }
            float nx0 = x0 + t0 * dx, ny0 = y0 + t0 * dy, nx1 = x0 + t1 * dx, ny1 = y0 + t1 * dy;
            x0 = nx0; y0 = ny0; x1 = nx1; y1 = ny1;
            return true;
        }

        void Highways(Graphics g, View v)
        {
            float vis = Smooth(3e-4f, 9e-4f, v.Ppm);
            if (vis <= 0.01f) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            for (int cls = 1; cls >= 0; cls--)
            {
                float widthM = cls == 0 ? 14f : 9f;
                using (Pen pen = new Pen(Color.FromArgb(A((cls == 0 ? 120 : 84) * vis), 156, 180, 206), Math.Max(cls == 0 ? 1.3f : 1.0f, widthM * v.Ppm)))
                {
                    pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                    foreach (WRoad r in world.Roads)
                    {
                        if (r.Cls != cls) continue;
                        PointF prev = PointF.Empty; bool have = false;
                        for (int i = 0; i < r.X.Length; i++)
                        {
                            PointF p = Scr(v, r.X[i], r.Y[i]);
                            if (have)
                            {
                                float a0 = prev.X, b0 = prev.Y, a1 = p.X, b1 = p.Y;
                                if (!((a0 < v.X0 && a1 < v.X0) || (a0 > v.X1 && a1 > v.X1) || (b0 < v.Y0 && b1 < v.Y0) || (b0 > v.Y1 && b1 > v.Y1)) && Clip(ref a0, ref b0, ref a1, ref b1, v.X0, v.Y0, v.X1, v.Y1))
                                    g.DrawLine(pen, a0, b0, a1, b1);
                            }
                            prev = p; have = true;
                        }
                    }
                }
            }
        }

        // ------------------------------------------------------------------ cities

        // a point of the screen to the city's own local metres: sx = bx + m x, sy = by - m y
        class Frame { public float Bx, By, M; public float K2; }

        Frame FrameOf(View v, City c)
        {
            Frame f = new Frame();
            double ox = (c.Mx0 - mx0) * cosL0, oy = (c.My0 - my0) * cosL0;
            f.K2 = (float)(cosL0 / c.CosL0);
            f.M = v.Ppm * f.K2;
            f.Bx = (float)(v.Ax + v.Ppm * (ox - v.Fx));
            f.By = (float)(v.Ay - v.Ppm * (oy - v.Fy));
            return f;
        }

        void Cities(Graphics g, View v)
        {
            foreach (WCity wc in world.Cities)
            {
                // is the city in view at all
                double kmx = wc.Ru / Math.Cos(wc.Lat * Math.PI / 180.0) * 1.5;   // its size in Mercator metres
                if (wc.X + kmx < v.Bx0 || wc.X - kmx > v.Bx1 || wc.Y + kmx < v.By0 || wc.Y - kmx > v.By1) continue;
                PointF c0 = Scr(v, wc.X, wc.Y);
                float k2 = (float)(cosL0 / Math.Cos(wc.Lat * Math.PI / 180.0));
                float rpx = wc.Ru * k2 * v.Ppm;                         // the built up area's radius on the screen
                float dr = DotRadius(wc) * dotScale * v.DotK;
                // from far away: a glowing dot
                float dotA = 1f - Smooth(0.7f * dr, 1.5f * dr, rpx);
                DrawDot(g, c0.X, c0.Y, dr, wc.Home, dotA * DotAlpha(wc));
                // closer: the built up area itself
                float fillA = Smooth(2.5f, 14f, rpx);
                if (fillA > 0.01f)
                {
                    PointF[] pts = new PointF[64];
                    for (int i = 0; i < 64; i++) { double th = i * 2 * Math.PI / 64; double e = wc.Edge(th) * k2 * v.Ppm; pts[i] = new PointF((float)(c0.X + e * Math.Cos(th)), (float)(c0.Y - e * Math.Sin(th))); }
                    PointF[] clipped = ClipPoly(pts, v.X0, v.Y0, v.X1, v.Y1);
                    if (clipped != null)
                    {
                        float hi = 1f - 0.75f * Smooth(0.03f, 0.2f, v.Ppm);
                        using (SolidBrush b1 = new SolidBrush(Color.FromArgb(A(46 * fillA * hi), 22, 78, 94))) g.FillPolygon(b1, clipped);
                        PointF[] inner = new PointF[64];
                        for (int i = 0; i < 64; i++) inner[i] = new PointF(c0.X + (pts[i].X - c0.X) * 0.86f, c0.Y + (pts[i].Y - c0.Y) * 0.86f);
                        PointF[] ci = ClipPoly(inner, v.X0, v.Y0, v.X1, v.Y1);
                        if (ci != null) using (SolidBrush b2 = new SolidBrush(Color.FromArgb(A(40 * fillA * hi), 22, 78, 94))) g.FillPolygon(b2, ci);
                    }
                }
                // closer still: the streets and buildings
                if (v.Ppm * k2 >= 0.006f && rpx > 20f)
                {
                    City c = cityOf(wc);
                    if (c != null) DrawCity(g, v, c);
                }
            }
        }

        static PointF[] ClipPoly(PointF[] pts, float x0, float y0, float x1, float y1)
        {
            List<PointF> cur = new List<PointF>(pts);
            for (int edge = 0; edge < 4 && cur.Count > 0; edge++)
            {
                List<PointF> next = new List<PointF>(cur.Count + 4);
                PointF prev = cur[cur.Count - 1];
                bool prevIn = In(prev, edge, x0, y0, x1, y1);
                foreach (PointF pt in cur)
                {
                    bool ptIn = In(pt, edge, x0, y0, x1, y1);
                    if (ptIn != prevIn) next.Add(Cross(prev, pt, edge, x0, y0, x1, y1));
                    if (ptIn) next.Add(pt);
                    prev = pt; prevIn = ptIn;
                }
                cur = next;
            }
            return cur.Count >= 3 ? cur.ToArray() : null;
        }

        static bool In(PointF p, int edge, float x0, float y0, float x1, float y1) { return edge == 0 ? p.X >= x0 : edge == 1 ? p.X <= x1 : edge == 2 ? p.Y >= y0 : p.Y <= y1; }

        static PointF Cross(PointF a, PointF b, int edge, float x0, float y0, float x1, float y1)
        {
            float dx = b.X - a.X, dy = b.Y - a.Y;
            if (edge < 2) { float x = edge == 0 ? x0 : x1; float t = Math.Abs(dx) < 1e-9f ? 0f : (x - a.X) / dx; return new PointF(x, a.Y + dy * t); }
            else { float y = edge == 2 ? y0 : y1; float t = Math.Abs(dy) < 1e-9f ? 0f : (y - a.Y) / dy; return new PointF(a.X + dx * t, y); }
        }

        static bool Hit(Poly p, float x0, float y0, float x1, float y1) { return p.MaxX >= x0 && p.MinX <= x1 && p.MaxY >= y0 && p.MinY <= y1; }

        PointF[] Pts(Poly p, Frame f)
        {
            PointF[] r = new PointF[p.X.Length];
            for (int i = 0; i < r.Length; i++) r[i] = new PointF(f.Bx + f.M * p.X[i], f.By - f.M * p.Y[i]);
            return r;
        }

        static readonly float[] WidthM = { 14f, 10f, 8f, 7f, 5.5f, 3.5f, 1.6f };
        static readonly float[] MinPx = { 1.9f, 1.6f, 1.4f, 1.2f, 1.0f, 0.8f, 0.6f };
        static readonly float[] ShowAt = { 0.004f, 0.007f, 0.012f, 0.022f, 0.045f, 0.09f, 0.22f };   // the scale from which each class of street is drawn
        static readonly Color[] RoadCol = { Color.FromArgb(240, 246, 252), Color.FromArgb(214, 226, 238), Color.FromArgb(184, 200, 216), Color.FromArgb(156, 174, 194), Color.FromArgb(126, 146, 168), Color.FromArgb(92, 112, 132), Color.FromArgb(70, 90, 108) };

        // the streets, parks and buildings of one city
        void DrawCity(Graphics g, View v, City c)
        {
            Frame f = FrameOf(v, c);
            float kk = f.M;
            float x0 = (v.X0 - f.Bx) / kk, x1 = (v.X1 - f.Bx) / kk, y0 = (f.By - v.Y1) / kk, y1 = (f.By - v.Y0) / kk;

            // parks
            if (kk >= 0.006f)
            {
                g.SmoothingMode = kk > 0.7f ? SmoothingMode.AntiAlias : SmoothingMode.HighSpeed;
                Color[] greens = { Color.FromArgb(10, 38, 32), Color.FromArgb(8, 31, 26), Color.FromArgb(9, 27, 24) };
                float ga = Smooth(0.006f, 0.02f, kk);
                foreach (Poly p in c.Green)
                {
                    if (!Hit(p, x0, y0, x1, y1) || p.X.Length < 3) continue;
                    Color gc = greens[Math.Min(2, p.Kind)];
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(A(255 * ga), gc))) g.FillPolygon(b, Pts(p, f));
                }
            }

            // buildings, each one carrying a device
            if (kk >= 0.06f)
            {
                float ba = Smooth(0.06f, 0.16f, kk);
                Color[] fills = { Color.FromArgb(34, 54, 76), Color.FromArgb(66, 60, 40), Color.FromArgb(60, 44, 72), Color.FromArgb(26, 38, 52) };
                Color[] dots = { Color.FromArgb(70, 215, 185), Color.FromArgb(235, 195, 85), Color.FromArgb(195, 120, 235) };
                SolidBrush[] bf = new SolidBrush[4];
                for (int i = 0; i < 4; i++) bf[i] = new SolidBrush(Color.FromArgb(A(255 * ba), fills[i]));
                bool outline = kk > 0.3f;
                g.SmoothingMode = kk > 0.5f ? SmoothingMode.AntiAlias : SmoothingMode.None;
                using (Pen edge = new Pen(Color.FromArgb(A(255 * ba), 110, 140, 180), 1f))
                    foreach (Poly p in c.Buildings)
                    {
                        if (!Hit(p, x0, y0, x1, y1) || p.X.Length < 3) continue;
                        PointF[] pts = Pts(p, f);
                        g.FillPolygon(bf[p.Kind], pts);
                        if (outline) g.DrawPolygon(edge, pts);
                    }
                foreach (SolidBrush b in bf) b.Dispose();
                if (kk > 0.22f)
                {
                    float ds = Math.Max(1.6f, Math.Min(5f, kk * 5f));
                    SolidBrush[] db = new SolidBrush[3];
                    for (int i = 0; i < 3; i++) db[i] = new SolidBrush(dots[i]);
                    foreach (Poly p in c.Buildings)
                    {
                        if (p.Kind > 2 || p.Cx < x0 || p.Cx > x1 || p.Cy < y0 || p.Cy > y1) continue;
                        g.FillRectangle(db[p.Kind], f.Bx + kk * p.Cx - ds / 2f, f.By - kk * p.Cy - ds / 2f, ds, ds);
                    }
                    foreach (SolidBrush b in db) b.Dispose();
                }
            }

            // streets: the small ones first so the big ones lie on top
            g.SmoothingMode = kk > 0.5f ? SmoothingMode.AntiAlias : SmoothingMode.HighSpeed;
            for (int cls = 6; cls >= 0; cls--)
            {
                float a = Smooth(ShowAt[cls] * 0.7f, ShowAt[cls] * 1.6f, kk) * (0.4f + 0.6f * Smooth(0.03f, 0.3f, kk));
                if (a <= 0.01f) continue;
                using (Pen pen = new Pen(Color.FromArgb(A(255 * a), RoadCol[cls]), Math.Max(MinPx[cls], WidthM[cls] * kk)))
                {
                    pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
                    foreach (Poly p in c.Roads)
                    {
                        if (p.Kind != cls || !Hit(p, x0, y0, x1, y1) || p.X.Length < 2) continue;
                        g.DrawLines(pen, Pts(p, f));
                    }
                }
            }

            // the names of the districts
            if (kk >= 0.012f)
            {
                float la = Smooth(0.012f, 0.03f, kk);
                foreach (Place pl in c.Places)
                {
                    if (pl.X < x0 || pl.X > x1 || pl.Y < y0 || pl.Y > y1) continue;
                    if (pl.Kind == 3 && kk < 0.3f) continue;
                    string name = pl.Name.ToUpperInvariant();
                    Font font = pl.Kind <= 1 ? small : tiny;
                    SizeF sz = g.MeasureString(name, font);
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(A((pl.Kind <= 1 ? 205 : 150) * la), 190, 208, 228)))
                        g.DrawString(name, font, b, f.Bx + kk * pl.X - sz.Width / 2f, f.By - kk * pl.Y - 7f);
                }
            }
        }

        // ------------------------------------------------------------------ names of the cities

        void Labels(Graphics g, View v)
        {
            if (v.Ppm < 3e-4f) return;
            long minPop = v.Ppm < 6e-4f ? 6000000L : v.Ppm < 1.4e-3f ? 2500000L : v.Ppm < 3e-3f ? 1000000L : v.Ppm < 8e-3f ? 500000L : 0L;
            float la = Smooth(3e-4f, 5.5e-4f, v.Ppm);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            List<RectangleF> placed = new List<RectangleF>();
            foreach (WCity ct in world.Cities)
            {
                if (ct.Pop < minPop && !ct.Home) continue;
                if (ct.X < v.Bx0 || ct.X > v.Bx1 || ct.Y < v.By0 || ct.Y > v.By1) continue;
                PointF p = Scr(v, ct.X, ct.Y);
                float k2 = (float)(cosL0 / Math.Cos(ct.Lat * Math.PI / 180.0));
                float rpx = ct.Ru * k2 * v.Ppm;
                // the name stays beside the dot, and moves out beside the built up area once that is bigger than the dot
                float dr = DotRadius(ct) * dotScale * v.DotK;
                float off = Math.Max(dr * 0.55f, Math.Min(rpx, dr * 3f)) + 4f;
                string name = ct.Name.ToUpperInvariant();
                SizeF sz = g.MeasureString(name, small);
                RectangleF rect = new RectangleF(p.X + off, p.Y - 9f, sz.Width, 16f);
                bool clash = false;
                foreach (RectangleF o in placed) if (o.IntersectsWith(rect)) { clash = true; break; }
                if (clash) continue;
                placed.Add(rect);
                using (SolidBrush sh = new SolidBrush(Color.FromArgb(A(170 * la), 0, 0, 0))) g.DrawString(name, small, sh, p.X + off + 1f, p.Y - 8f);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(A(235 * la), 236, 240, 244))) g.DrawString(name, small, b, p.X + off, p.Y - 9f);
            }
        }
    }
}
