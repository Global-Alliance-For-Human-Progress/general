// A live map of the whole network on the other displays: every driver on the road as a moving dot (the main roads
// and lakes are the still backdrop), the ones on their way to a station lit up, the ones in a line or charging at the
// stations. Only things that move.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace ChargeLock
{
    class TrafficMap : IDisposable
    {
        Bitmap bg;
        float k, ox, oy;
        RectangleF rect;
        readonly List<RectangleF>[] dots = { new List<RectangleF>(), new List<RectangleF>(), new List<RectangleF>(), new List<RectangleF>(), new List<RectangleF>() };

        public void Dispose() { if (bg != null) { bg.Dispose(); bg = null; } }

        // the same picture for the loading screen: the main roads and lakes of a country fitted to a size, and where they are
        public Bitmap Backdrop(int w, int h, City c, out float scale, out float offX, out float offY)
        {
            Build(new RectangleF(0, 0, w, h), c);
            scale = k; offX = ox; offY = oy;
            Bitmap b = bg; bg = null;
            return b;
        }

        // the roads, as a still picture that fits the panel
        void Build(RectangleF r, City c)
        {
            rect = r;
            bg = new Bitmap((int)r.Width, (int)r.Height, PixelFormat.Format32bppPArgb);
            k = Math.Min(r.Width / (2f * c.HalfW), r.Height / (2f * c.HalfH)) * 0.96f;
            ox = r.Width / 2f; oy = r.Height / 2f;
            using (Graphics g = Graphics.FromImage(bg))
            {
                g.SmoothingMode = SmoothingMode.HighSpeed;
                g.Clear(Color.FromArgb(4, 8, 13));
                using (SolidBrush water = new SolidBrush(Color.FromArgb(8, 22, 40)))
                    foreach (Poly p in c.Water)
                    {
                        if (p.Kind == 1 || p.X.Length < 3 || (p.MaxX - p.MinX) * k < 3f) continue;
                        PointF[] pts = new PointF[p.X.Length];
                        for (int i = 0; i < pts.Length; i++) pts[i] = new PointF(ox + k * p.X[i], oy - k * p.Y[i]);
                        g.FillPolygon(water, pts);
                    }
                Color[] col = { Color.FromArgb(70, 84, 100), Color.FromArgb(52, 64, 78), Color.FromArgb(34, 44, 56), Color.FromArgb(24, 32, 42) };
                float maxCls = k < 0.01f ? 3f : 4f;
                for (int cls = 3; cls >= 0; cls--)
                {
                    if (cls > maxCls) continue;
                    using (Pen pen = new Pen(col[cls], cls == 0 ? 1.4f : 1f))
                        foreach (Poly p in c.Roads)
                            if (p.Kind == cls && p.X.Length >= 2 && ((p.MaxX - p.MinX) + (p.MaxY - p.MinY)) * k > 2f)
                            {
                                PointF[] pts = new PointF[p.X.Length];
                                for (int i = 0; i < pts.Length; i++) pts[i] = new PointF(ox + k * p.X[i], oy - k * p.Y[i]);
                                g.DrawLines(pen, pts);
                            }
                }
            }
        }

        // mode 0: every driver; mode 1: only the ones on their way to a station and the ones at a station
        public void Draw(Graphics g, RectangleF r, Sim s, Look look, int mode)
        {
            if (bg == null || rect.Width != r.Width || rect.Height != r.Height) { Dispose(); Build(r, s.City); }
            GraphicsState st = g.Save();
            g.SetClip(r);
            g.SmoothingMode = SmoothingMode.HighSpeed;
            g.DrawImageUnscaled(bg, (int)r.X, (int)r.Y);
            foreach (List<RectangleF> l in dots) l.Clear();
            foreach (Car m in s.Cars)
            {
                int kind = m.State == 0 ? 0 : m.State == 1 ? 1 : m.State == 4 ? 4 : m.State == 5 ? 3 : 2;   // driving, on the way, waiting or plugging in, leaving, charging
                if (mode == 1 && kind == 0) continue;
                float sx = r.X + ox + k * m.X, sy = r.Y + oy - k * m.Y;
                float d = kind == 0 ? 2.2f : kind == 1 ? 3.4f : 3.8f;
                dots[kind].Add(new RectangleF(sx - d / 2f, sy - d / 2f, d, d));
            }
            Color[] c = { Color.FromArgb(150, 130, 175, 230), Pal.Cyan, Pal.Queued, Pal.Free, Pal.Charging };
            for (int i = 0; i < dots.Length; i++) if (dots[i].Count > 0) g.FillRectangles(Ink.B(c[i]), dots[i].ToArray());
            // the busiest stations, as rings that grow with the power
            List<Site> busy = new List<Site>();
            foreach (Site site in s.Sites) if (site.LoadKw > 120.0) busy.Add(site);
            busy.Sort(delegate (Site a, Site b) { return b.LoadKw.CompareTo(a.LoadKw); });
            g.SmoothingMode = SmoothingMode.AntiAlias;
            double t = Environment.TickCount / 1000.0;
            for (int i = 0; i < busy.Count && i < 60; i++)
            {
                Site site = busy[i];
                float sx = r.X + ox + k * site.X, sy = r.Y + oy - k * site.Y;
                float rr = 4f + (float)Math.Sqrt(site.LoadKw) * 0.35f + 1.5f * (float)Math.Sin(t * 2.0 + i);
                g.DrawEllipse(Ink.P(Pal.Af(0.8, Pal.Plugging), 1.4f), sx - rr, sy - rr, rr * 2f, rr * 2f);
            }
            g.Restore(st);
        }
    }
}
