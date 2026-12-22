// The loading screen: while the map is read, the road network built, the charge points placed and the day before the
// start run, every display shows the country coming together: the main roads and lakes as soon as they are read, a dot for
// every charge point as it is placed, the numbers counting up and how far it has got.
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
        Bitmap backdrop, hex; City backdropOf; float k, ox, oy;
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

            if (hex == null || hex.Width != W || hex.Height != H)
            {
                if (hex != null) hex.Dispose();
                hex = new Bitmap(W, H, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                using (Graphics hg = Graphics.FromImage(hex)) { hg.SmoothingMode = SmoothingMode.AntiAlias; Hud.HexGrid(hg, W, H, 34f, Color.FromArgb(120, 210, 255), 15, 44); }
            }
            g.DrawImageUnscaled(hex, 0, 0);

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
            }
            else
            {
                // before the map is there: a few dots coming on, nothing that sweeps
                int n = (int)(t * 40.0) % 120;
                Random r0 = new Random(7);
                for (int i = 0; i < n; i++)
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(140, 90, 230, 255))) g.FillRectangle(b, W * (0.3f + 0.4f * (float)r0.NextDouble()), H * (0.3f + 0.4f * (float)r0.NextDouble()), 2.4f, 2.4f);
            }

            // the title: a glass panel with the arc reactor turning beside it
            float tw = Math.Min(W * 0.62f, 940f), th = 128f, tx = W / 2f - tw / 2f, ty = H * 0.03f;
            Hud.Panel(g, tx, ty, tw, th, Pal.Cyan, 1.0, 20f);
            Hud.Reactor(g, tx + 80f, ty + th / 2f, 40f, t, Pal.Cyan, 1.0);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(222, 228, 234))) g.DrawString("CHARGE LOCK", title, b, tx + 150f, ty + 14f);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(70, 255, 120))) g.DrawString("SWITZERLAND  //  EVERY CHARGE POINT  //  EVERY DRIVER  //  LIVE", small, b, tx + 152f, ty + 84f);
            Hud.Title(g, small, "SYSTEM BOOT", Pal.Cyan, tx + tw - 190f, ty + 14f, 170f, 1.0);

            // how far it has got: a ring, a bar of cells that light up one by one, and the parts that come online
            float pw = Math.Min(W * 0.66f, 1180f), ph = Math.Max(136f, H * 0.13f), px = W / 2f - pw / 2f, py = Math.Min(H - ph - 60f, H * 0.80f);
            Hud.Panel(g, px, py, pw, ph, Pal.Cyan, 1.0, 18f);
            float sh = Math.Max(0.01f, Math.Min(1f, shown));
            float rcx = px + 86f, rcy = py + ph / 2f, rr = Math.Min(48f, ph / 2f - 22f);
            Hud.Ticks(g, rcx, rcy, rr + 16f, 72, 7f, Pal.Cyan, 0.9, t * 0.15);
            Gfx.Arc(g, Ink.P(Pal.Af(0.18, Pal.Cyan), 9f), rcx - rr, rcy - rr, rr * 2f, rr * 2f, 0f, 359f);
            Gfx.Arc(g, Ink.P(Pal.Af(1.0, Pal.Cyan), 9f), rcx - rr, rcy - rr, rr * 2f, rr * 2f, -90f, Math.Max(1f, 360f * sh - 0.5f));
            float ha = (-90f + 360f * sh) * (float)Math.PI / 180f;
            g.FillEllipse(Ink.B(Hud.Gold), rcx + (float)Math.Cos(ha) * rr - 5f, rcy + (float)Math.Sin(ha) * rr - 5f, 10f, 10f);
            Gfx.Arc(g, Ink.P(Pal.Af(0.9, Hud.Gold), 2f), rcx - rr + 11f, rcy - rr + 11f, (rr - 11f) * 2f, (rr - 11f) * 2f, (float)(t * 120.0), 80f);
            Ink.C(g, ((int)(sh * 100f)) + "%", mid, Color.FromArgb(222, 240, 255), rcx, rcy - 11f);

            float cx0 = px + 176f, cw = pw - 176f - 34f;
            using (SolidBrush b = new SolidBrush(Color.FromArgb(150, 235, 255))) g.DrawString(Loading.Stage.ToUpperInvariant() + new string('.', (int)(t * 3) % 4), mid, b, cx0, py + 16f);
            int cells = 60; float cellW = cw / cells, barY = py + 52f, barH = 20f;
            int lit = (int)Math.Floor(sh * cells);
            for (int i = 0; i < cells; i++)
            {
                float x0 = cx0 + i * cellW;
                PointF[] q = { new PointF(x0 + 4f, barY), new PointF(x0 + cellW - 1f, barY), new PointF(x0 + cellW - 5f, barY + barH), new PointF(x0 - 0f, barY + barH) };
                if (i < lit)
                {
                    float u = i / (float)cells;
                    g.FillPolygon(Ink.B(Pal.Lerp(Color.FromArgb(40, 150, 220), Color.FromArgb(170, 245, 255), u)), q);
                }
                else if (i == lit)
                {
                    float fl = (float)(0.55 + 0.45 * Math.Sin(t * 9.0));
                    g.FillPolygon(Ink.B(Pal.Af(fl, Hud.Gold)), q);
                }
                else g.DrawPolygon(Ink.P(Pal.Af(0.28, Pal.Cyan), 1f), q);
            }
            // a bright streak running along the lit part
            float sx = cx0 + (float)((t * 0.55) % 1.0) * cellW * Math.Max(1, lit);
            if (lit > 0) g.FillRectangle(Ink.B(Pal.Af(0.55, Color.White)), sx, barY, 3f, barH);
            // the parts that come online, one after the other
            string[] parts = { "MAP", "ROADS", "STATIONS", "DRIVERS", "HISTORY" };
            float cellX = cx0, rowY = py + 86f, colW = cw / parts.Length;
            for (int i = 0; i < parts.Length; i++)
            {
                bool done = sh >= (i + 1) / (float)parts.Length - 0.001f, now = !done && sh >= i / (float)parts.Length;
                Color pc = done ? Pal.Free : now ? Hud.Gold : Pal.Muted;
                g.FillRectangle(Ink.B(Pal.Af(done || now ? 1.0 : 0.4, pc)), cellX + i * colW, rowY + 3f, 8f, 8f);
                using (SolidBrush b = new SolidBrush(pc)) g.DrawString(parts[i] + (done ? "  OK" : now ? "  ..." : ""), small, b, cellX + i * colW + 14f, rowY);
            }
            int placed = Loading.Placed;
            if (placed > 0)
                using (SolidBrush b = new SolidBrush(Color.FromArgb(90, 230, 255))) g.DrawString("CHARGE POINTS PLACED  " + placed.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + " OF " + Sim.ChargePoints.ToString("N0", System.Globalization.CultureInfo.InvariantCulture), small, b, cx0, py + 108f);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(150, 172, 192))) g.DrawString("SESSION LOCKED   move the mouse or press any key to sign in", small, b, 36f, H - 40f);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && backdrop != null) { backdrop.Dispose(); backdrop = null; }
            if (disposing && hex != null) { hex.Dispose(); hex = null; }
            base.Dispose(disposing);
        }
    }
}
