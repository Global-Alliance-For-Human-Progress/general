// The loading screen: while the map is read, the road network built, the charge points placed and the day before the
// start run, every display shows the country coming together: the main roads and lakes as soon as they are read, a dot for
// every charge point as it is placed, a sweep, the numbers counting up and how far it has got.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ChargeLock
{
    class LoadingForm : Form
    {
        readonly int index;
        readonly DateTime started = DateTime.UtcNow;
        readonly Font title = new Font("Consolas", 54f, FontStyle.Bold, GraphicsUnit.Pixel);
        readonly Font mid = new Font("Consolas", 20f, FontStyle.Regular, GraphicsUnit.Pixel);
        readonly Font small = new Font("Consolas", 13f, FontStyle.Regular, GraphicsUnit.Pixel);
        readonly Font big = new Font("Consolas", 30f, FontStyle.Bold, GraphicsUnit.Pixel);
        Bitmap backdrop; City backdropOf; float k, ox, oy;
        float shown;                       // the bar, easing up to where the work has got
        Point? startMouse;
        public static readonly List<PointF> Dots = new List<PointF>();      // the charge points as they are placed (metres)

        public LoadingForm(Rectangle bounds, int index)
        {
            this.index = index;
            FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual; Bounds = bounds;
            TopMost = true; ShowInTaskbar = false; BackColor = Color.Black; DoubleBuffered = true;
            Cursor.Hide();
        }

        // waking the screen while it is still loading locks Windows and goes
        void Wake()
        {
            if (DateTime.UtcNow.Subtract(started).TotalMilliseconds < 700) return;
            if (Program.LockOnExit) Program.LockNow();
            Environment.Exit(0);
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (startMouse == null) { startMouse = e.Location; return; }
            int dx = e.X - startMouse.Value.X, dy = e.Y - startMouse.Value.Y;
            if (dx * dx + dy * dy > 144) Wake();
        }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); Wake(); }
        protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); Wake(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            g.Clear(Color.FromArgb(3, 6, 10));
            int W = Width, H = Height;
            double t = (DateTime.UtcNow - started).TotalSeconds;
            float pct = Loading.Pct;
            shown += (pct - shown) * 0.08f;

            using (Pen grid = new Pen(Color.FromArgb(18, 120, 200, 255), 1f))
            {
                for (int x = 0; x < W; x += 64) g.DrawLine(grid, x, 0, x, H);
                for (int y = 0; y < H; y += 64) g.DrawLine(grid, 0, y, W, y);
            }

            // the country, as soon as the map is read
            City c = Loading.Map;
            RectangleF area = new RectangleF(W * 0.08f, H * 0.2f, W * 0.84f, H * 0.58f);
            if (c != null)
            {
                if (backdrop == null || backdropOf != c) { if (backdrop != null) backdrop.Dispose(); backdrop = new TrafficMap().Backdrop((int)area.Width, (int)area.Height, c, out k, out ox, out oy); backdropOf = c; }
                float fade = (float)Math.Min(1.0, (t - 0.2) / 0.8);
                g.DrawImageUnscaled(backdrop, (int)area.X, (int)area.Y);
                // a dot for every charge point placed so far
                PointF[] dots;
                lock (Dots) dots = Dots.ToArray();
                List<RectangleF> rs = new List<RectangleF>(dots.Length);
                foreach (PointF d in dots) rs.Add(new RectangleF(area.X + ox + k * d.X - 1f, area.Y + oy - k * d.Y - 1f, 2.4f, 2.4f));
                g.SmoothingMode = SmoothingMode.HighSpeed;
                if (rs.Count > 0) using (SolidBrush b = new SolidBrush(Color.FromArgb(230, 90, 230, 255))) g.FillRectangles(b, rs.ToArray());
                g.SmoothingMode = SmoothingMode.AntiAlias;
                // the sweep
                float ang = (float)(t * 1.4);
                PointF mid = new PointF(area.X + area.Width / 2f, area.Y + area.Height / 2f);
                float rad = Math.Max(area.Width, area.Height) / 2f;
                for (int i = 0; i < 24; i++)
                    using (Pen p = new Pen(Color.FromArgb(Math.Max(0, 90 - i * 4), 90, 230, 255), 2f))
                    {
                        float a = ang - i * 0.03f;
                        g.DrawLine(p, mid.X, mid.Y, mid.X + (float)Math.Cos(a) * rad, mid.Y + (float)Math.Sin(a) * rad);
                    }
            }
            else
            {
                // before the map is there: rings spreading from the middle
                PointF mid = new PointF(W / 2f, H / 2f);
                for (int i = 0; i < 4; i++)
                {
                    float r = (float)((t * 90.0 + i * 60.0) % 240.0);
                    using (Pen p = new Pen(Color.FromArgb((int)(150 * (1.0 - r / 240.0)), 90, 230, 255), 2f)) g.DrawEllipse(p, mid.X - r, mid.Y - r, r * 2f, r * 2f);
                }
            }

            // the title and how far it has got
            using (SolidBrush b = new SolidBrush(Color.FromArgb(222, 228, 234))) g.DrawString("CHARGE LOCK", title, b, W / 2f - 190f, H * 0.045f);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(70, 255, 120))) g.DrawString("SWITZERLAND  //  EVERY CHARGE POINT  //  EVERY DRIVER  //  LIVE", mid, b, W / 2f - 330f, H * 0.045f + 66f);
            float bw = W * 0.5f, bx = W / 2f - bw / 2f, by = H * 0.84f;
            using (SolidBrush b = new SolidBrush(Color.FromArgb(50, 255, 255, 255))) g.FillRectangle(b, bx, by, bw, 8f);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(90, 230, 255))) g.FillRectangle(b, bx, by, bw * Math.Max(0.01f, Math.Min(1f, shown)), 8f);
            float tip = bx + bw * Math.Max(0.01f, Math.Min(1f, shown));
            using (SolidBrush b = new SolidBrush(Color.FromArgb(200, 255, 255, 255))) g.FillRectangle(b, tip - 3f, by - 3f, 6f, 14f);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(120, 230, 255))) g.DrawString(Loading.Stage + new string('.', (int)(t * 3) % 4), mid, b, bx, by + 20f);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(222, 228, 234))) g.DrawString(((int)(shown * 100f)) + "%", big, b, bx + bw - 70f, by + 14f);
            int placed = Loading.Placed;
            if (placed > 0)
                using (SolidBrush b = new SolidBrush(Color.FromArgb(90, 230, 255))) g.DrawString("CHARGE POINTS PLACED  " + placed.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + " OF " + Sim.ChargePoints.ToString("N0", System.Globalization.CultureInfo.InvariantCulture), small, b, bx, by + 54f);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(150, 172, 192))) g.DrawString("SESSION LOCKED   move the mouse or press any key to sign in", small, b, 36f, H - 40f);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && backdrop != null) { backdrop.Dispose(); backdrop = null; }
            base.Dispose(disposing);
        }
    }
}
