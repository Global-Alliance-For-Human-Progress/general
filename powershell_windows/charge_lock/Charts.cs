// The parts the dashboards are made of: panels, plots with axes, line and stacked area charts that scroll
// every second, tiles and bars. The still parts of a screen (panel frames,
// titles, fixed axes) are painted once into a picture and copied; only the live parts are drawn per frame.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;

namespace ChargeLock
{
    // Drawing that can not throw by itself: an arc with no sweep makes GDI+ throw (and a throw in a paint handler
    // would end the saver), and a part of a frame that trips over something rare is skipped and logged.
    static class Gfx
    {
        static int logged;

        public static void Arc(Graphics g, Pen p, float x, float y, float w, float h, float start, float sweep)
        {
            if (!(w > 1f && h > 1f) || float.IsNaN(sweep) || float.IsNaN(start) || Math.Abs(sweep) < 0.5f) return;
            if (sweep > 359.9f) sweep = 359.9f; else if (sweep < -359.9f) sweep = -359.9f;
            g.DrawArc(p, x, y, w, h, start, sweep);
        }

        public static void Pie(Graphics g, Brush b, float x, float y, float w, float h, float start, float sweep)
        {
            if (!(w > 1f && h > 1f) || float.IsNaN(sweep) || float.IsNaN(start) || Math.Abs(sweep) < 0.5f) return;
            if (sweep > 359.9f) sweep = 359.9f; else if (sweep < -359.9f) sweep = -359.9f;
            g.FillPie(b, x, y, w, h, start, sweep);
        }

        // runs one part of a frame; if it throws, that part is skipped for this frame and the drawing state is put back
        public static void Part(Graphics g, Action draw)
        {
            GraphicsState st = g.Save();
            try { draw(); }
            catch (Exception ex) { if (logged++ < 20) Program.Log(ex); }
            finally { try { g.Restore(st); } catch (Exception) { } }
        }
    }
    // The drawing area of a chart and how values map onto it. Time runs to the right; the newest sample is at the
    // right edge, and the picture slides left as the seconds go by.
    class Plot
    {
        public RectangleF R;
        public double Lo, Hi;
        public int N;                     // samples across the width

        public Plot(RectangleF r, double lo, double hi, int n) { R = r; Lo = lo; Hi = hi; N = Math.Max(2, n); }

        public float Y(double v)
        {
            double span = Hi - Lo; if (span < 1e-9) span = 1e-9;
            double t = (v - Lo) / span;
            if (double.IsNaN(t)) t = 0;
            t = Math.Max(-0.08, Math.Min(1.08, t));
            return R.Bottom - (float)t * R.Height;
        }
        // x of the sample taken `back` samples ago (0 is the newest); frac is how far into the current second we are
        public float X(int back, double frac) { return R.Right - (float)((back + frac) * R.Width / (N - 1)); }
        public float XOfT(double t01) { return R.Left + (float)Math.Max(0.0, Math.Min(1.0, t01)) * R.Width; }
    }

    abstract class DashScene : Scene
    {
        protected readonly SaverForm f;
        protected readonly Sim s;
        protected readonly Look look;
        protected readonly int W, H;
        Bitmap chrome;
        DateTime lastDraw = DateTime.MinValue;
        protected double frac;            // how far into the current second (for smooth scrolling)
        protected static readonly CultureInfo Ci = CultureInfo.InvariantCulture;
        protected const float Gap = 12f;
        protected float Left, Right, Top, Bottom;
        protected static readonly Color Bg = Color.FromArgb(3, 6, 10);

        protected DashScene(SaverForm form)
        {
            f = form; s = form.Sim; look = form.Look; W = form.W; H = form.H;
            Left = 28f; Right = W - 28f; Top = 84f; Bottom = H - 50f;
        }

        public override void Step() { }

        protected abstract void PaintChrome(Graphics g);
        protected abstract void PaintLive(Graphics g);
        protected abstract string TitleText();

        public override void Draw(Graphics g)
        {
            // the charts only change once a second, scrolling in between (a couple of pixels a second); ten pictures a second is plenty
            DateTime now = DateTime.UtcNow;
            if (chrome != null && (now - lastDraw).TotalMilliseconds < 100) return;
            lastDraw = now;
            frac = s.SecFrac();
            g.ResetTransform(); g.ResetClip();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.CompositingMode = CompositingMode.SourceOver;
            if (chrome == null)
            {
                chrome = new Bitmap(W, H, PixelFormat.Format32bppPArgb);
                using (Graphics cg = Graphics.FromImage(chrome))
                {
                    cg.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                    cg.SmoothingMode = SmoothingMode.AntiAlias;
                    cg.Clear(Bg);
                    PaintBackdrop(cg);
                    Ink.T(cg, TitleText(), look.Mid, Pal.Pale, 100f, 34f);
                    PaintChrome(cg);
                }
            }
            g.CompositingMode = CompositingMode.SourceCopy;
            g.DrawImageUnscaled(chrome, 0, 0);
            g.CompositingMode = CompositingMode.SourceOver;
            PaintLive(g);
            Hud.Reactor(g, 56f, 50f, 24f, (now - f.Started).TotalSeconds, Pal.Cyan, 1.0);
            f.DrawHud(g);
            f.DrawBanner(g);
        }

        void PaintBackdrop(Graphics g)
        {
            Hud.HexGrid(g, W, H, 34f, Color.FromArgb(120, 210, 255), 15, 44);
            // a glow in the middle and darker edges, like a projection that fades out
            using (GraphicsPath gp = new GraphicsPath())
            {
                gp.AddEllipse(-W * 0.2f, -H * 0.3f, W * 1.4f, H * 1.6f);
                using (PathGradientBrush pg = new PathGradientBrush(gp))
                {
                    pg.CenterColor = Color.FromArgb(0, 0, 0, 0); pg.SurroundColors = new Color[] { Color.FromArgb(150, 0, 0, 0) };
                    pg.FocusScales = new PointF(0.55f, 0.55f);
                    g.FillRectangle(pg, 0, 0, W, H);
                }
            }
        }

        // the part of a panel under its title
        protected static RectangleF Inset(RectangleF r) { return new RectangleF(r.X + 4f, r.Y + 28f, r.Width - 8f, r.Height - 32f); }

        // the newest lines of the live event feed, as they come
        protected void DrawFeedPanel(Graphics g, RectangleF r, float top)
        {
            int rows = (int)((r.Height - top - 12f) / 19f);
            int n = Math.Min(rows, s.Feed.Count);
            for (int i = 0; i < n; i++)
            {
                string line = s.Feed[s.Feed.Count - n + i];
                Ink.T(g, Clip(line, (int)((r.Width - 28f) / 8.1f)), look.Term, Pal.OfLine(line), r.X + 14f, r.Y + top + i * 19f);
            }
        }

        // ------------------------------------------------------------------ layout

        // columns 0..12 of the width
        protected RectangleF Cols(int c0, int c1, float y, float h)
        {
            float cw = (Right - Left - 11f * Gap) / 12f;
            float x0 = Left + c0 * (cw + Gap), x1 = Left + c1 * (cw + Gap) - Gap;
            return new RectangleF(x0, y, x1 - x0, h);
        }

        // the area inside a panel for a plot: room on the left for the numbers on the axis, below for the time
        protected static RectangleF Inner(RectangleF r, float left, float top, float right, float bottom)
        {
            return new RectangleF(r.X + left, r.Y + top, Math.Max(10f, r.Width - left - right), Math.Max(10f, r.Height - top - bottom));
        }

        protected void Panel(Graphics g, RectangleF r, string title)
        {
            Hud.Panel(g, r, Pal.Cyan, 1.0);
            Hud.Title(g, look.Tiny, title, Pal.Cyan, r.X + 12f, r.Y + 8f, r.Width, 1.0);
        }

        // ------------------------------------------------------------------ text

        protected static string N0(double v) { return double.IsNaN(v) || double.IsInfinity(v) ? "0" : Math.Round(v).ToString("N0", Ci); }
        protected static string F1(double v) { return double.IsNaN(v) || double.IsInfinity(v) ? "0.0" : v.ToString("0.0", Ci); }
        protected static string F2(double v) { return double.IsNaN(v) || double.IsInfinity(v) ? "0.00" : v.ToString("0.00", Ci); }
        protected static string Clip(string t, int n) { return t.Length <= n ? t : t.Substring(0, Math.Max(1, n - 1)) + "."; }

        // a step for the lines on an axis: 1, 2 or 5 times a power of ten
        protected static double NiceStep(double range, int lines)
        {
            if (range <= 0 || double.IsNaN(range)) return 1.0;
            double raw = range / Math.Max(1, lines), mag = Math.Pow(10.0, Math.Floor(Math.Log10(raw)));
            double n = raw / mag;
            return (n < 1.5 ? 1.0 : n < 3.5 ? 2.0 : n < 7.5 ? 5.0 : 10.0) * mag;
        }

        // ------------------------------------------------------------------ axes

        // horizontal lines with the values at the left; fmt turns a value into text
        protected void AxisY(Graphics g, Plot p, int lines, Func<double, string> fmt)
        {
            double step = NiceStep(p.Hi - p.Lo, lines);
            Pen grid = Ink.P(Color.FromArgb(34, 140, 190, 230), 1f);
            for (double v = Math.Ceiling(p.Lo / step) * step; v <= p.Hi + step * 1e-6; v += step)
            {
                float y = p.Y(v);
                if (y < p.R.Top - 1f || y > p.R.Bottom + 1f) continue;
                g.DrawLine(grid, p.R.Left, y, p.R.Right, y);
                Ink.R(g, fmt(v), look.Lab, Pal.Muted, p.R.Left - 5f, y - 7f);
            }
        }

        // the clock time under a scrolling chart: the time that many samples ago
        protected void AxisTime(Graphics g, Plot p, int labels)
        {
            Pen tick = Ink.P(Color.FromArgb(60, 140, 190, 230), 1f);
            for (int i = 0; i < labels; i++)
            {
                float t = labels == 1 ? 0f : (float)i / (labels - 1);
                int back = (int)Math.Round((1f - t) * (p.N - 1));
                float x = p.X(back, frac);
                if (x < p.R.Left - 1f || x > p.R.Right + 1f) continue;
                g.DrawLine(tick, x, p.R.Top, x, p.R.Bottom);
                double hour = s.Hour - (back + frac) * s.Speed / 3600.0;
                Ink.C(g, Sim.ClockOf(hour), look.Lab, Pal.Muted, Math.Max(p.R.Left + 14f, Math.Min(p.R.Right - 14f, x)), p.R.Bottom + 4f);
            }
        }

        // ------------------------------------------------------------------ lines and areas

        PointF[] Points(Plot p, Series v, bool extend)
        {
            int n = Math.Min(v.Count, p.N + 1);
            if (n < 2) return null;
            PointF[] pts = new PointF[n + (extend ? 1 : 0)];
            for (int i = 0; i < n; i++)
            {
                int back = n - 1 - i;
                pts[i] = new PointF(p.X(back, frac), p.Y(v.Back(back)));
            }
            if (extend) pts[n] = new PointF(p.R.Right, pts[n - 1].Y);
            return pts;
        }

        protected void Line(Graphics g, Plot p, Series v, Color c, float w, bool fill, bool dash)
        {
            PointF[] pts = Points(p, v, true);
            if (pts == null) return;
            GraphicsState st = g.Save();
            g.SetClip(Rectangle.Round(new RectangleF(p.R.X - 1f, p.R.Y - 3f, p.R.Width + 2f, p.R.Height + 6f)));
            if (fill)
            {
                PointF[] poly = new PointF[pts.Length + 2];
                Array.Copy(pts, poly, pts.Length);
                poly[pts.Length] = new PointF(pts[pts.Length - 1].X, p.R.Bottom);
                poly[pts.Length + 1] = new PointF(pts[0].X, p.R.Bottom);
                g.SmoothingMode = SmoothingMode.HighSpeed;
                g.FillPolygon(Ink.B(Pal.A(46, c)), poly);
                g.SmoothingMode = SmoothingMode.AntiAlias;
            }
            Pen pen = dash ? new Pen(c, w) : Ink.P(c, w);
            if (dash) pen.DashPattern = new float[] { 4f, 3f };
            g.DrawLines(pen, pts);
            if (dash) pen.Dispose();
            g.Restore(st);
        }

        // layers stacked on top of each other
        protected void Stack(Graphics g, Plot p, Series[] layers, Color[] cols)
        {
            int n = int.MaxValue;
            foreach (Series v in layers) n = Math.Min(n, Math.Min(v.Count, p.N + 1));
            if (n < 2 || n == int.MaxValue) return;
            GraphicsState st = g.Save();
            g.SetClip(Rectangle.Round(new RectangleF(p.R.X, p.R.Y - 2f, p.R.Width, p.R.Height + 4f)));
            double[] cum = new double[n];
            g.SmoothingMode = SmoothingMode.HighSpeed;      // big filled areas: anti-aliasing them costs a lot and shows nothing
            for (int li = 0; li < layers.Length; li++)
            {
                PointF[] poly = new PointF[n * 2 + 2];
                double[] lower = new double[n];
                for (int i = 0; i < n; i++)
                {
                    int back = n - 1 - i;
                    lower[i] = cum[i];
                    cum[i] += Math.Max(0f, layers[li].Back(back));
                    poly[i] = new PointF(p.X(back, frac), p.Y(cum[i]));
                }
                poly[n] = new PointF(p.R.Right, poly[n - 1].Y);
                poly[n + 1] = new PointF(p.R.Right, p.Y(lower[n - 1]));
                for (int i = n - 1; i >= 0; i--) poly[n + 2 + (n - 1 - i)] = new PointF(p.X(n - 1 - i, frac), p.Y(lower[i]));
                g.FillPolygon(Ink.B(Pal.A(215, cols[li])), poly);
            }
            g.Restore(st);
        }

        // ------------------------------------------------------------------ tiles

        // a tile with one number, what it is, and a small line of how it has been going
        protected void KpiTile(Graphics g, RectangleF r, string label, string value, string unit, Color c, Series spark, int sparkN)
        {
            Hud.Panel(g, r, c, 1.0, 12f);
            g.FillRectangle(Ink.B(Pal.Af(0.9, c)), r.X + 14f, r.Y + r.Height - 3f, 36f, 2f);
            Ink.T(g, label, look.Tiny, Pal.Muted, r.X + 14f, r.Y + 7f);
            Ink.T(g, value, look.Kpi, c, r.X + 12f, r.Y + 24f);
            SizeF vs = g.MeasureString(value, look.Kpi);
            Ink.T(g, unit, look.Small, Pal.Muted, r.X + 16f + vs.Width, r.Y + 42f);
            if (spark != null && spark.Count > 3)
            {
                float sx = r.Right - Math.Min(120f, r.Width * 0.38f) - 10f, sw = Math.Min(120f, r.Width * 0.38f), sy = r.Y + 14f, sh = r.Height - 28f;
                float lo, hi; spark.Range(sparkN, out lo, out hi);
                if (hi - lo < 1e-6f) { hi = lo + 1f; }
                int n = Math.Min(sparkN, spark.Count);
                PointF[] pts = new PointF[n];
                for (int i = 0; i < n; i++)
                    pts[i] = new PointF(sx + sw * i / (n - 1), sy + sh - sh * (spark.Back(n - 1 - i) - lo) / (hi - lo));
                g.DrawLines(Ink.P(Pal.A(200, c), 1.6f), pts);
            }
        }
    }
}
