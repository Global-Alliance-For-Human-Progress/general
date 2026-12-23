// The station wall (display 2): a honeycomb with one hex for each of a sample of the stations of the network, lit by what is going on at
// that station right now: how many of its connectors are in use (the fill), a queue (orange), a fault (red), load management holding
// the cars back (violet dot), and a ring that spreads from the hex whenever a session starts or ends there. A soft sweep crosses
// the wall all the time so it is never still. Everything is read from the same simulation as the map.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace ChargeLock
{
    class StationWall
    {
        int[] sites = new int[0];                 // the station of each hex
        PointF[] at = new PointF[0];              // where each hex is
        Dictionary<int, int> hexOf = new Dictionary<int, int>();
        float hr;                                 // hex radius
        RectangleF rect;
        int builtFor = -1;

        void Build(RectangleF r, Sim s)
        {
            rect = r; builtFor = s.Sites.Length;
            // about 420 hexes
            float area = r.Width * r.Height;
            hr = Math.Max(7f, (float)Math.Sqrt(area / (420f * 2.598f)) * 0.97f);
            float dx = hr * 1.5f, dy = hr * 1.7320508f;
            int cols = (int)((r.Width - hr * 2f) / dx) + 1, rows = (int)((r.Height - dy * 0.5f) / dy);
            float gw = (cols - 1) * dx + hr * 2f, gh = rows * dy + dy * 0.5f;
            float x0 = r.X + (r.Width - gw) / 2f + hr, y0 = r.Y + (r.Height - gh) / 2f + dy * 0.5f;
            List<PointF> pos = new List<PointF>();
            for (int c = 0; c < cols; c++)
                for (int k = 0; k < rows; k++)
                    pos.Add(new PointF(x0 + c * dx, y0 + k * dy + (c % 2 == 1 ? dy * 0.5f : 0f)));
            // a sample of the stations, the same ones every run of the wall (so it shows free, busy and faulty ones side by side)
            List<int> idx = new List<int>();
            for (int i = 0; i < s.Sites.Length; i++) idx.Add(i);
            Random sh = new Random(20261223);
            for (int i = idx.Count - 1; i > 0; i--) { int j = sh.Next(i + 1); int tmp = idx[i]; idx[i] = idx[j]; idx[j] = tmp; }
            int n = Math.Min(pos.Count, idx.Count);
            sites = new int[n]; at = new PointF[n]; hexOf.Clear();
            for (int i = 0; i < n; i++) { sites[i] = idx[i]; at[i] = pos[i]; hexOf[idx[i]] = i; }
        }

        static PointF[] Hex(float cx, float cy, float r)
        {
            PointF[] p = new PointF[6];
            for (int i = 0; i < 6; i++) p[i] = new PointF(cx + r * (float)Math.Cos(i * Math.PI / 3.0), cy + r * (float)Math.Sin(i * Math.PI / 3.0));
            return p;
        }

        public void Draw(Graphics g, RectangleF r, Sim s, Look look)
        {
            if (s.Sites == null || s.Sites.Length == 0 || r.Width < 80f || r.Height < 100f) return;
            RectangleF head = new RectangleF(r.X, r.Y, r.Width, 22f);
            r = new RectangleF(r.X, r.Y + 24f, r.Width, r.Height - 24f);
            if (builtFor != s.Sites.Length || rect.Width != r.Width || rect.Height != r.Height || rect.X != r.X || rect.Y != r.Y) Build(r, s);
            GraphicsState st = g.Save();
            g.SetClip(r);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            double t = Environment.TickCount / 1000.0;
            // the sweep: a diagonal band of light that crosses the wall every 14 seconds
            float span = r.Width + r.Height;
            float sweep = (float)((t % 14.0) / 14.0) * (span + 160f) - 80f;
            Color dark = Color.FromArgb(7, 22, 36);
            int inUse = 0, queue = 0, fault = 0, held = 0;
            for (int i = 0; i < sites.Length; i++)
            {
                Site site = s.Sites[sites[i]];
                float x = at[i].X, y = at[i].Y;
                float frac = site.Cap > 0 ? Math.Min(1f, (site.Charging + site.Plugging) / (float)site.Cap) : 0f;
                bool q = site.QN > 0, f = site.Faults > 0, th = site.Throttling;
                if (site.Charging + site.Plugging > 0) inUse++;
                if (q) queue++; if (f) fault++; if (th) held++;
                float band = Math.Max(0f, 1f - Math.Abs((x - r.X) + (y - r.Y) - sweep) / 70f);
                Color fill = Pal.Lerp(dark, site.DcCount > site.Cap / 2 ? Color.FromArgb(130, 110, 255) : Pal.Charging, 0.12 + 0.88 * frac);
                if (q) fill = Pal.Lerp(fill, Pal.Queued, 0.55);
                fill = Pal.Lerp(fill, Color.FromArgb(150, 235, 255), 0.22 * band);
                PointF[] p = Hex(x, y, hr - 1.2f);
                g.FillPolygon(Ink.B(fill), p);
                Color edge = f ? Pal.Fault : q ? Pal.Queued : Pal.Lerp(Color.FromArgb(40, 80, 110), Pal.Cyan, Math.Max(frac, 0.6f * band));
                g.DrawPolygon(Ink.P(Pal.Af(f ? 0.95 : 0.7, edge), f ? 1.6f : 1f), p);
                if (f) g.FillEllipse(Ink.B(Pal.Fault), x - hr * 0.22f, y - hr * 0.22f, hr * 0.44f, hr * 0.44f);
                else if (th) g.FillEllipse(Ink.B(Color.FromArgb(190, 140, 255)), x - hr * 0.2f, y - hr * 0.2f, hr * 0.4f, hr * 0.4f);
            }
            // a ring spreads from the hex where a session started (green) or ended (amber)
            DateTime now = DateTime.UtcNow;
            for (int i = 0; i < s.Pulses.Count; i++)
            {
                Pulse pu; try { pu = s.Pulses[i]; } catch (ArgumentOutOfRangeException) { break; }
                int h; if (pu == null || !hexOf.TryGetValue(pu.Site, out h)) continue;
                double age = (now - pu.T0).TotalSeconds;
                if (age < 0 || age > 2.4) continue;
                float rr = hr * (0.9f + (float)age * 1.6f);
                Color c = pu.Kind == 0 ? Pal.Free : Pal.Amber;
                g.DrawPolygon(Ink.P(Pal.Af(0.9 * (1.0 - age / 2.4), c), 1.6f), Hex(at[h].X, at[h].Y, rr));
            }
            g.Restore(st);
            // what the wall says
            Ink.T(g, "ONE HEX PER STATION, A SAMPLE OF " + sites.Length + " OF " + s.Sites.Length.ToString("N0"), look.Lab, Pal.Muted, head.X + 4f, head.Y + 2f);
            string[] nm = { "IN USE " + inUse, "QUEUE " + queue, "FAULT " + fault, "HELD BACK " + held };
            Color[] kc = { Pal.Charging, Pal.Queued, Pal.Fault, Color.FromArgb(190, 140, 255) };
            float kx = head.Right - 4f;
            for (int i = 3; i >= 0; i--)
            {
                float w = nm[i].Length * 6.6f + 16f; kx -= w;
                g.FillRectangle(Ink.B(kc[i]), kx, head.Y + 6f, 8f, 8f); Ink.T(g, nm[i], look.Lab, Pal.Muted, kx + 12f, head.Y + 2f);
            }
        }
    }
}
