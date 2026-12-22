// The ground the stations stand on. From far away it is the real map, dim, so the stations and the cars stand out. As the
// camera comes close it turns into what an aerial photograph of the same place shows: asphalt, kerbs and pavements,
// painted lines and zebra crossings, the real car parks with their bays and the cars parked in them, cars along the
// kerb, roofs with shadows, grass, trees and water. All of it comes from the real map (OpenStreetMap): the streets, the
// buildings, the car parks, the mapped parking bays, the trees and the crossings are where they really are.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace ChargeLock
{
    partial class MapScene
    {
        static readonly float[] WidthM = { 14f, 10f, 8f, 7f, 5.5f, 3.5f, 1.6f };
        static readonly float[] MinPx = { 1.9f, 1.6f, 1.4f, 1.2f, 1.0f, 0.8f, 0.6f };
        static readonly float[] Pavement = { 0f, 1.5f, 2.6f, 2.6f, 2.2f, 1.2f, 0f };      // the pavement on each side of a street, in metres
        static readonly Color[] RoadDim = { Color.FromArgb(104, 140, 168), Color.FromArgb(88, 124, 152), Color.FromArgb(72, 106, 134), Color.FromArgb(58, 90, 116), Color.FromArgb(46, 76, 98), Color.FromArgb(36, 62, 82), Color.FromArgb(28, 48, 64) };
        static readonly Color[] RoadReal = { Color.FromArgb(70, 72, 76), Color.FromArgb(68, 70, 74), Color.FromArgb(64, 66, 70), Color.FromArgb(62, 64, 68), Color.FromArgb(60, 62, 66), Color.FromArgb(58, 60, 64), Color.FromArgb(104, 96, 82) };

        // which streets are drawn at this scale: a whole country shows its motorways and main roads, a city every lane
        static int MaxClass(float kk) { return kk < 0.008f ? 1 : kk < 0.02f ? 2 : kk < 0.06f ? 3 : kk < 0.2f ? 4 : 6; }

        // too small to see at this scale
        static bool Tiny(Poly p, float kk) { return (p.MaxX - p.MinX) * kk < 1.5f && (p.MaxY - p.MinY) * kk < 1.5f; }

        // the real map. real: 0 is the dim map, 1 the photograph
        // The land: where the map has any streets, water, towns or stations, a faint blue tint, spread over the gaps between
        // (the Alps have hardly any mapped roads, and without it they look like a hole in the country). Made once, as a small
        // picture that is scaled up smoothly, so the edge of the land is soft.
        Bitmap landBmp;
        readonly object landLock = new object();
        const float LandCell = 4000f;

        Bitmap Land()
        {
            lock (landLock)
            {
                if (landBmp != null) return landBmp;
                int nx = (int)Math.Ceiling(2f * c.HalfW / LandCell), ny = (int)Math.Ceiling(2f * c.HalfH / LandCell);
                float[,] v = new float[nx, ny];
                Action<float, float, float> add = delegate (float x, float y, float w)
                {
                    int ix = (int)((x + c.HalfW) / LandCell), iy = (int)((c.HalfH - y) / LandCell);
                    if (ix >= 0 && iy >= 0 && ix < nx && iy < ny) v[ix, iy] += w;
                };
                foreach (Poly p in c.Roads) if (p.Kind <= 4) for (int i = 0; i < p.X.Length; i++) add(p.X[i], p.Y[i], 0.5f);
                foreach (Poly p in c.Water) add(p.Cx, p.Cy, 1f);
                foreach (Poly p in c.Green) add(p.Cx, p.Cy, 0.5f);
                foreach (Place pl in c.Places) add(pl.X, pl.Y, 2f);
                foreach (Charger ch in c.Chargers) add(ch.X, ch.Y, 1f);
                for (int ix = 0; ix < nx; ix++) for (int iy = 0; iy < ny; iy++) v[ix, iy] = Math.Min(1f, v[ix, iy] / 6f);
                // spread it over the gaps, a little weaker with every cell
                for (int pass = 0; pass < 4; pass++)
                {
                    float[,] w = (float[,])v.Clone();
                    for (int ix = 0; ix < nx; ix++)
                        for (int iy = 0; iy < ny; iy++)
                        {
                            float m = 0f;
                            for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++) { int jx = ix + dx, jy = iy + dy; if (jx >= 0 && jy >= 0 && jx < nx && jy < ny) m = Math.Max(m, v[jx, jy]); }
                            w[ix, iy] = Math.Max(v[ix, iy], m * 0.72f);
                        }
                    v = w;
                }
                Bitmap b = new Bitmap(nx, ny, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                for (int ix = 0; ix < nx; ix++)
                    for (int iy = 0; iy < ny; iy++)
                    {
                        float k = v[ix, iy];
                        b.SetPixel(ix, iy, k < 0.04f ? Color.FromArgb(0, 0, 0, 0) : Color.FromArgb((int)(22 + 78 * k), 18, 58, 88));
                    }
                landBmp = b;
                return landBmp;
            }
        }

        void DrawLand(Graphics g, float fx, float fy, float ax, float ay, float kk)
        {
            Bitmap b = Land();
            RectangleF dst = new RectangleF(ax + kk * (-c.HalfW - fx), ay - kk * (c.HalfH - fy), kk * 2f * c.HalfW, kk * 2f * c.HalfH);
            InterpolationMode im = g.InterpolationMode; PixelOffsetMode po = g.PixelOffsetMode;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.Half;
            using (System.Drawing.Imaging.ImageAttributes ia = new System.Drawing.Imaging.ImageAttributes())
            {
                ia.SetWrapMode(WrapMode.TileFlipXY);
                g.DrawImage(b, Rectangle.Round(dst), 0, 0, b.Width, b.Height, GraphicsUnit.Pixel, ia);
            }
            g.InterpolationMode = im; g.PixelOffsetMode = po;
        }

        void Paint(Graphics g, float fx, float fy, float ax, float ay, float kk, float x0, float y0, float x1, float y1)
        {
            float real = 0f;   // the dim map at every scale: no aerial picture (roofs, markings, parked cars, trees)
            RectangleF clip = g.ClipBounds;
            int maxCls = MaxClass(kk);
            g.SmoothingMode = SmoothingMode.HighSpeed;

            // the ground
            if (real > 0.01f)
            {
                using (SolidBrush gb = new SolidBrush(Art.Lerp(Bg, Color.FromArgb(70, 72, 66), real))) g.FillRectangle(gb, clip);
                using (TextureBrush tb = Art.GrainBrush(real * 0.9f)) g.FillRectangle(tb, clip);
            }
            if (kk < 0.03f) DrawLand(g, fx, fy, ax, ay, kk);
            // a faint grid, every so many metres (only on the dim map)
            if (real < 0.99f)
            {
                float[] steps = { 100f, 250f, 500f, 1000f, 2000f, 5000f, 10000f, 25000f, 50000f };
                float gs = steps[steps.Length - 1];
                foreach (float st in steps) if (st * kk >= 130f) { gs = st; break; }
                using (Pen grid = new Pen(Color.FromArgb((int)(14 * (1f - real)), 150, 190, 230), 1f))
                {
                    for (float gx = (float)Math.Ceiling(x0 / gs) * gs; gx < x1; gx += gs) { float sx = ax + kk * (gx - fx); g.DrawLine(grid, sx, ay - kk * (y1 - fy), sx, ay - kk * (y0 - fy)); }
                    for (float gy = (float)Math.Ceiling(y0 / gs) * gs; gy < y1; gy += gs) { float sy = ay - kk * (gy - fy); g.DrawLine(grid, ax + kk * (x0 - fx), sy, ax + kk * (x1 - fx), sy); }
                }
            }

            // green areas
            Color[] greenDim = { Color.FromArgb(8, 24, 20), Color.FromArgb(7, 20, 17), Color.FromArgb(8, 18, 16) };
            Color[] greenReal = { Color.FromArgb(70, 96, 54), Color.FromArgb(46, 72, 44), Color.FromArgb(104, 112, 62) };
            foreach (Poly p in c.Green)
            {
                if (!Hit(p, x0, y0, x1, y1) || p.X.Length < 3 || Tiny(p, kk)) continue;
                int k = Math.Min(2, p.Kind);
                PointF[] pts = Pts(p, fx, fy, ax, ay, kk);
                using (SolidBrush b = new SolidBrush(Art.Lerp(greenDim[k], greenReal[k], real))) g.FillPolygon(b, pts);
                if (real > 0.3f) using (TextureBrush tb = Art.GrainBrush(real * 0.8f)) g.FillPolygon(tb, pts);
            }
            // water
            Color waterDim = Color.FromArgb(7, 20, 40), waterReal = Color.FromArgb(52, 82, 100);
            using (SolidBrush water = new SolidBrush(Art.Lerp(waterDim, waterReal, real)))
            using (Pen river = new Pen(Art.Lerp(Color.FromArgb(24, 62, 120), waterReal, real), Math.Max(1.2f, (3f + 7f * real) * kk)))
            {
                foreach (Poly p in c.Water)
                {
                    if (!Hit(p, x0, y0, x1, y1) || (p.Kind != 1 && Tiny(p, kk))) continue;
                    if (p.Kind == 1) { if (p.X.Length >= 2) g.DrawLines(river, Pts(p, fx, fy, ax, ay, kk)); }
                    else if (p.X.Length >= 3) g.FillPolygon(water, Pts(p, fx, fy, ax, ay, kk));
                }
            }
            if (real > 0.3f)
                using (TextureBrush tb = Art.GrainBrush(real * 0.5f))
                    foreach (Poly p in c.Water) if (p.Kind != 1 && Hit(p, x0, y0, x1, y1) && p.X.Length >= 3) g.FillPolygon(tb, Pts(p, fx, fy, ax, ay, kk));

            // car parks: asphalt
            if (real > 0.02f)
                using (SolidBrush ab = new SolidBrush(Art.Lerp(Bg, Color.FromArgb(66, 67, 70), real)))
                using (TextureBrush tb = Art.GrainBrush(real * 0.9f))
                    foreach (Lot l in s.Geo.Lots)
                    {
                        if (!Hit(l.P, x0, y0, x1, y1)) continue;
                        PointF[] pts = Pts(l.P, fx, fy, ax, ay, kk);
                        g.FillPolygon(ab, pts); g.FillPolygon(tb, pts);
                    }

            // streets: pavements, then the asphalt (the small ones first so the big ones lie on top)
            g.SmoothingMode = real > 0.3f || kk > 0.5f ? SmoothingMode.AntiAlias : SmoothingMode.HighSpeed;
            if (real > 0.2f)
                for (int cls = 5; cls >= 1; cls--)
                {
                    float w = (WidthM[cls] + 2f * Pavement[cls]) * kk;
                    if (w < 2f || cls > maxCls) continue;
                    using (Pen pen = new Pen(Color.FromArgb((int)(255 * Pal.Smooth((real - 0.2f) / 0.5f)), 118, 117, 111), w))
                    {
                        pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
                        foreach (Poly p in c.Roads) if (p.Kind == cls && Hit(p, x0, y0, x1, y1) && p.X.Length >= 2) g.DrawLines(pen, Pts(p, fx, fy, ax, ay, kk));
                    }
                }
            for (int cls = Math.Min(6, maxCls); cls >= 0; cls--)
                using (Pen pen = new Pen(Art.Lerp(RoadDim[cls], RoadReal[cls], real), Math.Max(MinPx[cls], WidthM[cls] * kk)))
                {
                    pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
                    foreach (Poly p in c.Roads) if (p.Kind == cls && Hit(p, x0, y0, x1, y1) && p.X.Length >= 2) g.DrawLines(pen, Pts(p, fx, fy, ax, ay, kk));
                }

            // driveways: the way in from the street to a car park that does not touch it
            if (real > 0.2f)
                foreach (Site st in s.Sites)
                {
                    if (!st.OnLot || st.Gap < 1.5f || st.Node < 0) continue;
                    float dnx = s.G.NX[st.Node], dny = s.G.NY[st.Node];
                    if (Math.Max(dnx, st.Gx) < x0 - 4f || Math.Min(dnx, st.Gx) > x1 + 4f || Math.Max(dny, st.Gy) < y0 - 4f || Math.Min(dny, st.Gy) > y1 + 4f) continue;
                    PointF dpa = S2(dnx, dny, fx, fy, ax, ay, kk), dpb = S2(st.Gx, st.Gy, fx, fy, ax, ay, kk);
                    using (Pen kerbPen = new Pen(Color.FromArgb((int)(255 * Pal.Smooth((real - 0.2f) / 0.5f)), 118, 117, 111), Math.Max(2f, 5.4f * kk)))
                    using (Pen road = new Pen(Art.Lerp(Bg, Color.FromArgb(66, 67, 70), real), Math.Max(2f, 3.8f * kk)))
                    {
                        kerbPen.StartCap = LineCap.Flat; kerbPen.EndCap = LineCap.Flat;
                        road.StartCap = LineCap.Flat; road.EndCap = LineCap.Round;
                        g.DrawLine(kerbPen, dpa, dpb); g.DrawLine(road, dpa, dpb);
                    }
                }

            if (real > 0.4f && kk > 0.9f)
            {
                PaintMarkings(g, fx, fy, ax, ay, kk, x0, y0, x1, y1, real);
                PaintBays(g, fx, fy, ax, ay, kk, x0, y0, x1, y1, real);
                if (kk > 1.1f) PaintParkedCars(g, fx, fy, ax, ay, kk, x0, y0, x1, y1, real);
            }

            // buildings: the shadows they throw, then the roofs
            if (real > 0.15f && kk > 0.5f)
            {
                using (SolidBrush sh = new SolidBrush(Color.FromArgb((int)(72 * real), 0, 0, 0)))
                    foreach (Poly p in c.Buildings)
                    {
                        if (p.X.Length < 3 || p.Kind == 3 || !Hit(p, x0 - 20f, y0 - 20f, x1 + 20f, y1 + 20f)) continue;
                        float hgt = BuildingHeight(p);
                        PointF[] pts = Pts(p, fx, fy, ax, ay, kk);
                        for (int step = 1; step <= 3; step++)
                        {
                            float o = hgt * 0.55f * kk * step / 3f;
                            PointF[] q = new PointF[pts.Length];
                            for (int i = 0; i < q.Length; i++) q[i] = new PointF(pts[i].X + o, pts[i].Y + o * 0.8f);
                            g.FillPolygon(sh, q);
                        }
                    }
            }
            DrawRoofs(g, fx, fy, ax, ay, kk, x0, y0, x1, y1, real);

            // trees
            if (real > 0.35f && kk > 0.7f) PaintTrees(g, fx, fy, ax, ay, kk, x0, y0, x1, y1, real);

            // places
            float pa = 1f - 0.6f * real;
            foreach (Place pl in c.Places)
            {
                if (pl.X < x0 - 250f / kk || pl.X > x1 + 250f / kk || pl.Y < y0 || pl.Y > y1) continue;
                if (pl.Kind == 3 && kk < 0.3f) continue;
                if ((pl.Kind == 1 && kk < 0.012f) || (pl.Kind == 2 && kk < 0.05f)) continue;
                string name = pl.Kind <= 1 ? Spaced(pl.Name.ToUpperInvariant()) : pl.Name.ToUpperInvariant();
                Font font = pl.Kind <= 1 ? look.Small : look.Tiny;
                SizeF sz = g.MeasureString(name, font);
                float sx = ax + kk * (pl.X - fx), sy = ay - kk * (pl.Y - fy);
                using (SolidBrush b = new SolidBrush(Color.FromArgb((int)((pl.Kind <= 1 ? 120 : 84) * pa), 170, 200, 225)))
                    g.DrawString(name, font, b, sx - sz.Width / 2f, sy - 7f);
            }
        }

        static float BuildingHeight(Poly p)
        {
            uint h = Geo.Hash((int)(p.Cx * 4f), (int)(p.Cy * 4f), 3);
            switch (p.Kind) { case 1: return 14f + (h % 10); case 2: return 9f + (h % 4); case 3: return 3f; default: return 8f + (h % 5); }
        }

        static readonly Color[] RoofHome = { Color.FromArgb(138, 88, 72), Color.FromArgb(92, 96, 104), Color.FromArgb(116, 104, 96), Color.FromArgb(76, 78, 84), Color.FromArgb(150, 104, 80), Color.FromArgb(104, 70, 62) };
        static readonly Color[] RoofBig = { Color.FromArgb(128, 130, 132), Color.FromArgb(106, 112, 118), Color.FromArgb(142, 140, 134), Color.FromArgb(96, 102, 108) };

        void DrawRoofs(Graphics g, float fx, float fy, float ax, float ay, float kk, float x0, float y0, float x1, float y1, float real)
        {
            if (kk < 0.1f) return;
            bool outline = kk > 0.3f;
            using (SolidBrush dimB = new SolidBrush(Color.FromArgb(15, 22, 31)))
            using (Pen dimEdge = new Pen(Color.FromArgb(34, 48, 64), 1f))
            using (Pen ridge = new Pen(Color.FromArgb((int)(70 * real), 255, 255, 255), Math.Max(1f, 0.18f * kk)))
            using (Pen tile = new Pen(Color.FromArgb((int)(46 * real), 0, 0, 0), 1f))
            using (Pen edgeReal = new Pen(Color.FromArgb((int)(150 * real), 28, 28, 30), Math.Max(1f, 0.25f * kk)))
                foreach (Poly p in c.Buildings)
                {
                    if (!Hit(p, x0, y0, x1, y1) || p.X.Length < 3) continue;
                    PointF[] pts = Pts(p, fx, fy, ax, ay, kk);
                    if (real < 0.05f)
                    {
                        g.FillPolygon(dimB, pts);
                        if (outline) g.DrawPolygon(dimEdge, pts);
                        continue;
                    }
                    uint hh = Geo.Hash((int)(p.Cx * 4f), (int)(p.Cy * 4f), 5);
                    Color roof = p.Kind == 0 || p.Kind == 3 ? RoofHome[hh % RoofHome.Length] : RoofBig[hh % RoofBig.Length];
                    roof = Art.Shade(roof, 0.86f + 0.2f * (((hh >> 8) & 255) / 255f));
                    using (SolidBrush rb = new SolidBrush(Art.Lerp(Color.FromArgb(15, 22, 31), roof, real))) g.FillPolygon(rb, pts);
                    if (real < 0.5f) continue;
                    // the lie of the roof: a pitched roof has a ridge along its long side, a flat one an edge and a few units
                    float bx0 = 1e9f, bx1 = -1e9f, by0 = 1e9f, by1 = -1e9f;
                    foreach (PointF q in pts) { bx0 = Math.Min(bx0, q.X); bx1 = Math.Max(bx1, q.X); by0 = Math.Min(by0, q.Y); by1 = Math.Max(by1, q.Y); }
                    float lw = 0f, lx = 0f, ly = 0f;
                    for (int i = 0, j = pts.Length - 1; i < pts.Length; j = i++)
                    {
                        float ex = pts[i].X - pts[j].X, ey = pts[i].Y - pts[j].Y, L = (float)Math.Sqrt(ex * ex + ey * ey);
                        if (L > lw) { lw = L; lx = ex / L; ly = ey / L; }
                    }
                    float cxp = (bx0 + bx1) / 2f, cyp = (by0 + by1) / 2f;
                    bool pitched = (p.Kind == 0 || p.Kind == 3) && lw > 14f;
                    if (pitched)
                    {
                        float half = Math.Max(bx1 - bx0, by1 - by0) * 0.5f;
                        GraphicsState st = g.Save();
                        using (GraphicsPath gp = new GraphicsPath()) { gp.AddPolygon(pts); g.SetClip(gp, CombineMode.Intersect); }
                        float nx = -ly, ny = lx;
                        // the half of the roof turned away from the light is darker
                        PointF[] dark = { new PointF(cxp - lx * half * 2f, cyp - ly * half * 2f), new PointF(cxp + lx * half * 2f, cyp + ly * half * 2f), new PointF(cxp + lx * half * 2f + nx * half * 2f, cyp + ly * half * 2f + ny * half * 2f), new PointF(cxp - lx * half * 2f + nx * half * 2f, cyp - ly * half * 2f + ny * half * 2f) };
                        bool darkSide = nx + ny > 0;   // the side facing lower right is away from the sun
                        if (!darkSide) { for (int i = 0; i < 4; i++) dark[i] = new PointF(2f * cxp - dark[i].X, 2f * cyp - dark[i].Y); }
                        using (SolidBrush db = new SolidBrush(Color.FromArgb((int)(60 * real), 0, 0, 0))) g.FillPolygon(db, dark);
                        if (kk > 2f)
                        {
                            float gap = Math.Max(4f, 0.7f * kk);
                            for (float o = -half * 1.5f; o <= half * 1.5f; o += gap)
                                g.DrawLine(tile, cxp + nx * o - lx * half * 2f, cyp + ny * o - ly * half * 2f, cxp + nx * o + lx * half * 2f, cyp + ny * o + ly * half * 2f);
                        }
                        g.DrawLine(ridge, cxp - lx * half * 2f, cyp - ly * half * 2f, cxp + lx * half * 2f, cyp + ly * half * 2f);
                        g.Restore(st);
                    }
                    else if (kk > 1.2f && p.Kind != 3)
                    {
                        float ux = Math.Max(3f, 2.2f * kk);
                        using (SolidBrush ub = new SolidBrush(Color.FromArgb((int)(150 * real), Art.Shade(roof, 0.7f))))
                            for (int i = 0; i < 1 + (int)(hh % 3); i++)
                            {
                                float ox = ((((hh >> (4 * i)) & 15) / 15f) - 0.5f) * (bx1 - bx0) * 0.55f, oy = ((((hh >> (4 * i + 2)) & 15) / 15f) - 0.5f) * (by1 - by0) * 0.55f;
                                g.FillRectangle(ub, cxp + ox - ux / 2f, cyp + oy - ux / 2f, ux, ux * 0.8f);
                            }
                    }
                    g.DrawPolygon(edgeReal, pts);
                }
        }

        // painted lines on the streets: the dashed middle line, and zebra crossings where the map has them
        void PaintMarkings(Graphics g, float fx, float fy, float ax, float ay, float kk, float x0, float y0, float x1, float y1, float real)
        {
            float w = Math.Max(1f, 0.16f * kk);
            using (Pen pen = new Pen(Color.FromArgb((int)(190 * real), 226, 224, 212), w))
            {
                pen.DashPattern = new float[] { 3f * kk / w, 4.5f * kk / w };
                foreach (Poly p in c.Roads)
                    if (p.Kind >= 1 && p.Kind <= 4 && p.X.Length >= 2 && Hit(p, x0, y0, x1, y1) && p.MaxX - p.MinX + p.MaxY - p.MinY > 14f)
                        g.DrawLines(pen, Pts(p, fx, fy, ax, ay, kk));
            }
            // zebra crossings
            using (SolidBrush sb = new SolidBrush(Color.FromArgb((int)(205 * real), 232, 232, 222)))
                foreach (float[] cr in c.Crossings)
                {
                    if (cr[0] < x0 || cr[0] > x1 || cr[1] < y0 || cr[1] > y1) continue;
                    float tx, ty; int kind;
                    if (!s.Geo.RoadDirAt(cr[0], cr[1], 7f, out tx, out ty, out kind) || kind > 5 || kind == 0) continue;
                    float half = WidthM[kind] / 2f;
                    float nx = -ty, ny = tx;
                    // stripes lie along the street, side by side across it
                    for (float o = -half + 0.5f; o <= half - 0.3f; o += 1.0f)
                    {
                        PointF a0 = S2(cr[0] + nx * o - tx * 1.6f, cr[1] + ny * o - ty * 1.6f, fx, fy, ax, ay, kk), a1 = S2(cr[0] + nx * o + tx * 1.6f, cr[1] + ny * o + ty * 1.6f, fx, fy, ax, ay, kk);
                        PointF b0 = S2(cr[0] + nx * (o + 0.5f) - tx * 1.6f, cr[1] + ny * (o + 0.5f) - ty * 1.6f, fx, fy, ax, ay, kk), b1 = S2(cr[0] + nx * (o + 0.5f) + tx * 1.6f, cr[1] + ny * (o + 0.5f) + ty * 1.6f, fx, fy, ax, ay, kk);
                        g.FillPolygon(sb, new PointF[] { a0, a1, b1, b0 });
                    }
                }
        }

        static PointF S2(float x, float y, float fx, float fy, float ax, float ay, float kk) { return new PointF(ax + kk * (x - fx), ay - kk * (y - fy)); }

        PointF[] BayQuad(float bx, float by, float fxn, float fyn, float len, float wid, float fx, float fy, float ax, float ay, float kk)
        {
            float px = -fyn, py = fxn, hl = len / 2f, hw = wid / 2f;
            return new PointF[] {
                S2(bx + fxn * hl + px * hw, by + fyn * hl + py * hw, fx, fy, ax, ay, kk), S2(bx + fxn * hl - px * hw, by + fyn * hl - py * hw, fx, fy, ax, ay, kk),
                S2(bx - fxn * hl - px * hw, by - fyn * hl - py * hw, fx, fy, ax, ay, kk), S2(bx - fxn * hl + px * hw, by - fyn * hl + py * hw, fx, fy, ax, ay, kk) };
        }

        // the bays: white lines in the car parks, and the green of the charging bays of the stations
        void PaintBays(Graphics g, float fx, float fy, float ax, float ay, float kk, float x0, float y0, float x1, float y1, float real)
        {
            float lw = Math.Max(1f, 0.11f * kk);
            using (Pen line = new Pen(Color.FromArgb((int)(190 * real), 224, 224, 216), lw))
            {
                foreach (Lot l in s.Geo.Lots)
                {
                    if (!Hit(l.P, x0, y0, x1, y1)) continue;
                    foreach (LotBay b in s.Geo.BaysOfLot(l))
                    {
                        if (b.Used || b.X < x0 - 6f || b.X > x1 + 6f || b.Y < y0 - 6f || b.Y > y1 + 6f) continue;
                        PointF[] q = BayQuad(b.X, b.Y, b.Fx, b.Fy, Geo.BayL, Geo.BayW, fx, fy, ax, ay, kk);
                        g.DrawLines(line, new PointF[] { q[0], q[3], q[2], q[1], q[0] });
                    }
                }
            }
            using (Pen ev = new Pen(Color.FromArgb((int)(220 * real), 236, 240, 232), lw))
            using (SolidBrush green = new SolidBrush(Color.FromArgb((int)(150 * real), 36, 122, 78)))
                foreach (Site st in s.Sites)
                {
                    if (st.X < x0 - st.Hw - 10f || st.X > x1 + st.Hw + 10f || st.Y < y0 - st.Hh - 10f || st.Y > y1 + st.Hh + 10f) continue;
                    foreach (Conn cn in st.Cn)
                    {
                        if (cn.Bx < x0 - 6f || cn.Bx > x1 + 6f || cn.By < y0 - 6f || cn.By > y1 + 6f) continue;
                        bool kerb = !st.OnLot;
                        PointF[] q = BayQuad(cn.Bx, cn.By, cn.Fx, cn.Fy, kerb ? 5.4f : Geo.BayL, kerb ? 2.3f : Geo.BayW, fx, fy, ax, ay, kk);
                        g.FillPolygon(green, q);
                        g.DrawPolygon(ev, q);
                    }
                }
        }

        // the cars that are parked and not charging: in the free bays of the car parks and along the kerb
        void PaintParkedCars(Graphics g, float fx, float fy, float ax, float ay, float kk, float x0, float y0, float x1, float y1, float real)
        {
            float L = 4.4f * kk, Wd = 1.8f * kk;
            foreach (Lot l in s.Geo.Lots)
            {
                if (!Hit(l.P, x0, y0, x1, y1)) continue;
                foreach (LotBay b in s.Geo.BaysOfLot(l))
                {
                    if (b.Used || b.Kind != 0 || b.X < x0 - 6f || b.X > x1 + 6f || b.Y < y0 - 6f || b.Y > y1 + 6f) continue;
                    uint h = Geo.Hash((int)(b.X * 3f), (int)(b.Y * 3f), 17);
                    if ((h & 255) / 255f > l.Fill) continue;
                    PointF p = S2(b.X, b.Y, fx, fy, ax, ay, kk);
                    float jitter = (((h >> 8) & 15) / 15f - 0.5f) * 5f;
                    float ang = (float)(Math.Atan2(-b.Fy, b.Fx) * 180.0 / Math.PI) + jitter + (((h >> 12) & 1) == 0 ? 0f : 180f);
                    Art.Car(g, p.X, p.Y, ang, L, Wd, Art.CarColours[(h >> 16) % Art.CarColours.Length], real);
                }
            }
            // along the kerb of residential streets
            foreach (Poly p in c.Roads)
            {
                if (p.Kind < 3 || p.Kind > 5 || p.X.Length < 2 || !Hit(p, x0, y0, x1, y1)) continue;
                float acc = 0f;
                for (int i = 1; i < p.X.Length; i++)
                {
                    float sx = p.X[i] - p.X[i - 1], sy = p.Y[i] - p.Y[i - 1], seg = (float)Math.Sqrt(sx * sx + sy * sy);
                    if (seg < 7f) { acc += seg; continue; }
                    float tx = sx / seg, ty = sy / seg;
                    for (float d = 5.5f; d < seg - 3f; d += 5.8f)
                    {
                        float mx = p.X[i - 1] + tx * d, my = p.Y[i - 1] + ty * d;
                        if (mx < x0 || mx > x1 || my < y0 || my > y1) continue;
                        for (int side = -1; side <= 1; side += 2)
                        {
                            uint h = Geo.Hash((int)(mx * 2f), (int)(my * 2f), 23 + side);
                            if ((h & 255) / 255f > 0.42f) continue;
                            float half = Geo.HalfRoad[p.Kind] + 1.15f;
                            float cx = mx - ty * side * half, cy = my + tx * side * half;
                            if (s.Geo.ReservedNear(cx, cy)) continue;
                            PointF pp = S2(cx, cy, fx, fy, ax, ay, kk);
                            // traffic keeps right: the cars on the right of the street point the way it goes
                            float dirx = tx * -side, diry = ty * -side;
                            float ang = (float)(Math.Atan2(-diry, dirx) * 180.0 / Math.PI) + (((h >> 8) & 15) / 15f - 0.5f) * 3f;
                            Art.Car(g, pp.X, pp.Y, ang, L, Wd, Art.CarColours[(h >> 16) % Art.CarColours.Length], real);
                        }
                    }
                    acc += seg;
                }
            }
        }

        void PaintTrees(Graphics g, float fx, float fy, float ax, float ay, float kk, float x0, float y0, float x1, float y1, float real)
        {
            float a = Pal.Smooth((real - 0.35f) / 0.4f);
            foreach (float[] t in c.Trees)
            {
                if (t[0] < x0 || t[0] > x1 || t[1] < y0 || t[1] > y1) continue;
                uint h = Geo.Hash((int)(t[0] * 10f), (int)(t[1] * 10f), 41);
                PointF p = S2(t[0], t[1], fx, fy, ax, ay, kk);
                Art.Tree(g, p.X, p.Y, (2.4f + 2.2f * ((h & 255) / 255f)) * kk, h, a);
            }
            // woods and parks that have no mapped trees are planted by chance
            foreach (Poly p in c.Green)
            {
                if (p.Kind != 1 && p.Kind != 0 || p.X.Length < 4 || !Hit(p, x0, y0, x1, y1)) continue;
                float cell = p.Kind == 1 ? 7f : 14f;
                float xs = (float)Math.Floor(Math.Max(x0, p.MinX) / cell) * cell, ys = (float)Math.Floor(Math.Max(y0, p.MinY) / cell) * cell;
                for (float gx = xs; gx < Math.Min(x1, p.MaxX); gx += cell)
                    for (float gy = ys; gy < Math.Min(y1, p.MaxY); gy += cell)
                    {
                        uint h = Geo.Hash((int)(gx / cell), (int)(gy / cell), 53);
                        float tx = gx + ((h & 255) / 255f) * cell, ty = gy + (((h >> 8) & 255) / 255f) * cell;
                        if (((h >> 16) & 255) / 255f > (p.Kind == 1 ? 0.75f : 0.30f)) continue;
                        if (!Geo.Inside(p, tx, ty)) continue;
                        PointF q = S2(tx, ty, fx, fy, ax, ay, kk);
                        Art.Tree(g, q.X, q.Y, (2.6f + 2.4f * (((h >> 24) & 255) / 255f)) * kk, h, a);
                    }
            }
        }
    }
}
