// The map's close-ups and cards: the charging hub seen from above (bays, cars queueing, plugging in, cable
// beams, battery rings that fill along the charging curve, the transformer and the smart charging that holds
// the power back when it nears its limit), the markings for a peak or a trip, and the cards at the side that say
// what the view is about.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;

namespace ChargeLock
{
    partial class MapScene
    {
        // the car shown on the hub card, and how it has charged so far
        Car feat;
        readonly List<PointF> featTrace = new List<PointF>();
        DateTime nextTrace = DateTime.MinValue;
        float cardA;
        static readonly Color[] Paints = {
            Color.FromArgb(120, 150, 190), Color.FromArgb(200, 205, 215), Color.FromArgb(90, 100, 120),
            Color.FromArgb(170, 70, 70), Color.FromArgb(70, 130, 120), Color.FromArgb(190, 160, 90)
        };

        // the car the hub card follows: the one drawing the most power at the site on screen
        void StepHubTrace(DateTime now)
        {
            cardA += (((phase == 1) ? 0f : 1f) - cardA) * 0.12f;
            if (cur == null || cur.Kind != VHub || cur.Site < 0) { feat = null; return; }
            Site st = s.Sites[cur.Site];
            bool ok = feat != null && feat.State == 4 && feat.Site == cur.Site && feat.Soc < feat.Target - 0.01f;
            if (!ok)
            {
                Car best = null; float bs = -1f;
                foreach (Conn cn in st.Cn)
                {
                    Car m = cn.Car;
                    if (m == null || m.State != 4) continue;
                    float sc = cn.Kw + (1f - m.Soc) * 40f;
                    if (m.Soc < m.Target - 0.1f && sc > bs) { bs = sc; best = m; }
                }
                feat = best; featTrace.Clear();
            }
            if (feat != null && now >= nextTrace)
            {
                nextTrace = now.AddMilliseconds(250);
                featTrace.Add(new PointF(feat.Soc, feat.Kw));
                if (featTrace.Count > 400) featTrace.RemoveAt(0);
            }
        }

        // ------------------------------------------------------------------ the hub from above

        void DrawHubDetail(Graphics g, float kk0)
        {
            if (cur == null || cur.Kind != VHub || cur.Site < 0 || camZ < 5f) return;
            float h = Pal.Smooth((camZ - 5f) / 9f);
            if (h < 0.02f) return;
            float kk = camZ * k0;
            Site st = s.Sites[cur.Site];
            double t = Secs();
            const float off = 5.85f;   // from the middle of a bay to the middle of its lane
            // the car park
            PointF a = S(st.X - st.Hw, st.Y + st.Hh);
            float sw = st.Hw * 2f * kk, sh = st.Hh * 2f * kk;
            g.FillRectangle(Ink.B(Pal.Af(0.74 * h, Color.FromArgb(14, 20, 28))), a.X, a.Y, sw, sh);
            g.DrawRectangle(Ink.P(Pal.Af(0.55 * h, Pal.Cyan), 1.4f), a.X, a.Y, sw, sh);
            // the lanes carry the power bus
            List<float> lanes = new List<float>();
            foreach (Conn cn in st.Cn) { float ly = cn.By + cn.Face * off; bool have = false; foreach (float q in lanes) if (Math.Abs(q - ly) < 0.5f) have = true; if (!have) lanes.Add(ly); }
            float busX0 = st.X - st.Hw + 1f, trunkX = st.X + st.Hw + 3.5f;
            float minL = float.MaxValue, maxL = float.MinValue;
            double kw = st.LoadKw;
            foreach (float ly in lanes)
            {
                PointF p0 = S(busX0, ly), p1 = S(trunkX, ly);
                g.DrawLine(Ink.P(Pal.Af(0.9 * h, Color.FromArgb(40, 60, 76)), Math.Max(3f, 1.2f * kk)), p0, p1);
                g.DrawLine(Ink.P(Pal.Af(0.7 * h, Pal.Cyan), 1.6f), p0, p1);
                // power running toward the bays
                int dots = Math.Max(2, (int)((trunkX - busX0) * kk / 22f));
                for (int d = 0; d < dots; d++)
                {
                    double u = ((t * (0.3 + Math.Min(1.0, kw / 900.0) * 0.8)) + d / (double)dots) % 1.0;
                    float x = p1.X + (p0.X - p1.X) * (float)u;
                    if (kw > 5.0) g.FillRectangle(Ink.B(Pal.Af(0.9 * h, Pal.White)), x - 1.5f, p0.Y - 1.5f, 3f, 3f);
                }
                minL = Math.Min(minL, ly); maxL = Math.Max(maxL, ly);
            }
            PointF t0 = S(trunkX, minL), t1 = S(trunkX, maxL);
            g.DrawLine(Ink.P(Pal.Af(0.7 * h, Pal.Cyan), 1.8f), t0, t1);
            // the transformer, with its loading
            PointF tc = S(trunkX + 3.2f, st.Y);
            float tw = Math.Max(14f, 4f * kk), th = Math.Max(16f, 5f * kk);
            double tl = st.TrafoKva > 0 ? st.LoadKw / st.TrafoKva : 0.0;
            Color tcol = Pal.Load(Math.Min(1.0, tl / 0.75 * 0.75));
            g.DrawLine(Ink.P(Pal.Af(0.7 * h, Pal.Cyan), 1.8f), S(trunkX, st.Y), new PointF(tc.X - tw / 2f, tc.Y));
            g.FillRectangle(Ink.B(Pal.Af(0.85 * h, Color.FromArgb(20, 30, 40))), tc.X - tw / 2f, tc.Y - th / 2f, tw, th);
            g.DrawRectangle(Ink.P(Pal.Af(h, tcol), 2f), tc.X - tw / 2f, tc.Y - th / 2f, tw, th);
            g.DrawArc(Ink.P(Pal.Af(h, tcol), 3f), tc.X - tw * 0.9f, tc.Y - tw * 0.9f, tw * 1.8f, tw * 1.8f, -90f, (float)(360.0 * Math.Min(1.0, tl)));
            string tt = "TRANSFORMER " + (int)st.TrafoKva + " KVA  " + (int)(tl * 100.0) + "%";
            TextBox(g, tt, look.Tiny, tcol, tc.X + tw, tc.Y - th - 4f, h);
            TextBox(g, st.Throttling ? "SMART CHARGING: " + (int)(st.Fac * 100f) + "% OF WHAT THE CARS WANT" : "FULL POWER, " + (int)st.LoadKw + " KW OF " + (int)st.LimitKw + " KW LIMIT", look.Tiny, st.Throttling ? Pal.Violet : Pal.EvGreen, tc.X + tw, tc.Y + th / 2f + 6f, h);

            // the bays
            float pitchPx = 3.2f * kk;
            for (int j = 0; j < st.Cn.Length; j++)
            {
                Conn cn = st.Cn[j];
                PointF bp = S(cn.Bx, cn.By);
                float bw = 3.0f * kk, bh = 5.0f * kk;
                Color bc = cn.State == 2 ? Pal.Red : cn.Car != null ? (cn.Dc ? Pal.EvGreen : Pal.Cyan) : Pal.Muted;
                g.FillRectangle(Ink.B(Pal.Af((cn.Car != null ? 0.18 : 0.08) * h, bc)), bp.X - bw / 2f, bp.Y - bh / 2f, bw, bh);
                g.DrawRectangle(Ink.P(Pal.Af((cn.Car != null ? 0.8 : 0.35) * h, bc), 1.2f), bp.X - bw / 2f, bp.Y - bh / 2f, bw, bh);
                // the charger post at the lane end of the bay, and the tap from the bus
                PointF pp = S(cn.Bx, cn.By + cn.Face * 2.9f);
                PointF lp = S(cn.Bx, cn.By + cn.Face * off);
                g.DrawLine(Ink.P(Pal.Af(0.55 * h, Pal.Cyan), 1.2f), lp, pp);
                float ps = Math.Max(5f, 0.7f * kk);
                g.FillRectangle(Ink.B(Pal.Af(h, cn.State == 2 ? Pal.Red : cn.Dc ? Pal.EvGreen : Pal.Cyan)), pp.X - ps / 2f, pp.Y - ps / 2f, ps, ps);
                if (cn.State == 2)
                {
                    Pen x = Ink.P(Pal.Af(0.9 * h, Pal.Red), 2f);
                    g.DrawLine(x, bp.X - bw * 0.3f, bp.Y - bw * 0.3f, bp.X + bw * 0.3f, bp.Y + bw * 0.3f);
                    g.DrawLine(x, bp.X - bw * 0.3f, bp.Y + bw * 0.3f, bp.X + bw * 0.3f, bp.Y - bw * 0.3f);
                }
            }

            // the cars: in the bays, in the line, pulling in and out
            foreach (Car m in s.Cars)
            {
                if (m.Site != cur.Site || m.State < 2) continue;
                DrawHubCar(g, m, st, kk, h, t);
            }
            // the line of waiting cars
            if (st.Queue.Count > 0)
            {
                float qx, qy; s.QueuePos(st, 0, out qx, out qy);
                PointF qp = S(qx, qy);
                TextBox(g, "QUEUE: " + st.Queue.Count + (st.Queue.Count == 1 ? " CAR" : " CARS") + " WAITING", look.Tiny, Pal.Yellow, qp.X - 70f, qp.Y - 8f - Math.Max(14f, 1.9f * kk), h);
            }
            // the hub's name
            TextBox(g, st.Id + "  " + st.Name.ToUpperInvariant() + "   " + st.Cn.Length + " CONNECTORS", look.Tiny, Pal.Pale, a.X, a.Y - 20f, h);
            // a line from the followed car to the card
            if (feat != null && cardA > 0.5f)
            {
                PointF fp = S(feat.X, feat.Y);
                float cx = W - 36f - 430f;
                Pen dash = new Pen(Pal.Af(0.6 * h, Pal.EvGreen), 1.2f); dash.DashPattern = new float[] { 3f, 4f };
                g.DrawLine(dash, fp.X, fp.Y, cx, 108f + 120f); dash.Dispose();
                Brackets(g, Pal.EvGreen, fp.X, fp.Y, Math.Max(16f, 2.6f * kk) + (float)(2.0 * Math.Sin(t * 6.0)));
            }
        }

        // one car at the hub: the body, and for a car that is charging the beam, the battery ring and the power bar
        void DrawHubCar(Graphics g, Car m, Site st, float kk, float h, double t)
        {
            PointF p = S(m.X, m.Y);
            if (!On(p, 60f)) return;
            // which way it points
            double dx, dy;
            if (m.State == 4 || m.State == 3) { Conn cn0 = st.Cn[Math.Max(0, Math.Min(st.Cn.Length - 1, m.Conn))]; dx = 0.0; dy = cn0.Face; if (m.State == 3) { dx = m.Tx - m.Px; dy = m.Ty - m.Py; } }
            else if (m.State == 5) { dx = m.Tx - m.Px; dy = m.Ty - m.Py; }
            else { dx = 1.0; dy = 0.0; }
            if (Math.Abs(dx) + Math.Abs(dy) < 0.01) dy = 1.0;
            float ang = (float)(Math.Atan2(-dy, dx) * 180.0 / Math.PI);
            float L = 4.4f * kk, Wd = 1.9f * kk;
            Color paint = Paints[Math.Abs(m.Paint) % Paints.Length];
            GraphicsState gs = g.Save();
            g.TranslateTransform(p.X, p.Y); g.RotateTransform(ang);
            g.FillRectangle(Ink.B(Pal.Af(0.97 * h, paint)), -L / 2f, -Wd / 2f, L, Wd);
            g.FillRectangle(Ink.B(Pal.Af(0.85 * h, Color.FromArgb(20, 26, 34))), L * 0.12f, -Wd * 0.38f, L * 0.24f, Wd * 0.76f);
            g.FillRectangle(Ink.B(Pal.Af(0.95 * h, Pal.White)), L / 2f - 2f, -Wd * 0.4f, 2f, Math.Max(2f, Wd * 0.22f));
            g.FillRectangle(Ink.B(Pal.Af(0.95 * h, Pal.White)), L / 2f - 2f, Wd * 0.18f, 2f, Math.Max(2f, Wd * 0.22f));
            g.DrawRectangle(Ink.P(Pal.Af(0.8 * h, Pal.Pale), 1f), -L / 2f, -Wd / 2f, L, Wd);
            g.Restore(gs);
            if (m.State != 4) return;
            Conn cn = st.Cn[m.Conn];
            // the beam from the charger post into the car: thicker and brighter for more power; violet when held back
            PointF pp = S(cn.Bx, cn.By + cn.Face * 2.9f);
            bool held = st.Fac < 0.9f;
            Color bcol = held ? Pal.Violet : cn.Dc ? Pal.EvGreen : Pal.Cyan;
            float bwid = 1.5f + 4.5f * Math.Min(1f, m.Kw / 150f);
            float pulse = 0.75f + 0.25f * (float)Math.Sin(t * (held ? 9.0 : 5.0));
            g.DrawLine(Ink.P(Pal.Af(0.25 * h * pulse, bcol), bwid + 5f), pp, p);
            g.DrawLine(Ink.P(Pal.Af(0.9 * h, bcol), bwid), pp, p);
            for (int d = 0; d < 3; d++)
            {
                double u = (t * 1.2 + d / 3.0) % 1.0;
                g.FillEllipse(Ink.B(Pal.Af(h, Pal.White)), pp.X + (p.X - pp.X) * (float)u - 2f, pp.Y + (p.Y - pp.Y) * (float)u - 2f, 4f, 4f);
            }
            // the battery ring: constant power until the taper, then it eases off
            float rr = Math.Max(9f, 1.45f * kk);
            Color rc = m.Soc >= m.Target - 0.01f ? Pal.Green : m.Soc >= m.Taper && cn.Dc ? Pal.Amber : Pal.Cyan;
            g.DrawEllipse(Ink.P(Pal.Af(0.30 * h, Pal.White), 3f), p.X - rr, p.Y - rr, rr * 2f, rr * 2f);
            g.DrawArc(Ink.P(Pal.Af(0.95 * h, rc), 3.6f), p.X - rr, p.Y - rr, rr * 2f, rr * 2f, -90f, Math.Max(1f, 360f * m.Soc));
            if (cn.Dc)
            {
                // where the curve starts to taper
                float ta = (float)((-90.0 + 360.0 * m.Taper) * Math.PI / 180.0);
                g.DrawLine(Ink.P(Pal.Af(0.9 * h, Pal.Amber), 2f), p.X + (rr - 4f) * (float)Math.Cos(ta), p.Y + (rr - 4f) * (float)Math.Sin(ta), p.X + (rr + 5f) * (float)Math.Cos(ta), p.Y + (rr + 5f) * (float)Math.Sin(ta));
            }
            // the power bar beside it
            float bx = p.X + rr + 5f, bh2 = rr * 2f;
            float fr = Math.Max(0.02f, Math.Min(1f, cn.Kw / Math.Max(1f, cn.MaxKw)));
            g.FillRectangle(Ink.B(Pal.Af(0.35 * h, Pal.Muted)), bx, p.Y - rr, 4f, bh2);
            g.FillRectangle(Ink.B(Pal.Af(0.95 * h, bcol)), bx, p.Y + rr - bh2 * fr, 4f, bh2 * fr);
            if (m == feat || kk * 3.2f > 40f)
                Ink.T(g, (int)m.Kw + " KW  " + (int)Math.Round(m.Soc * 100f) + "%", look.Tiny, Pal.Af(h, Pal.Pale), p.X - rr, p.Y + rr + 2f);
        }

        static void Brackets(Graphics g, Color col, float x, float y, float h)
        {
            float k = Math.Max(4f, h * 0.45f);
            Pen p = Ink.P(col, 1.8f);
            g.DrawLines(p, new[] { new PointF(x - h, y - h + k), new PointF(x - h, y - h), new PointF(x - h + k, y - h) });
            g.DrawLines(p, new[] { new PointF(x + h - k, y - h), new PointF(x + h, y - h), new PointF(x + h, y - h + k) });
            g.DrawLines(p, new[] { new PointF(x - h, y + h - k), new PointF(x - h, y + h), new PointF(x - h + k, y + h) });
            g.DrawLines(p, new[] { new PointF(x + h - k, y + h), new PointF(x + h, y + h), new PointF(x + h, y + h - k) });
        }

        // ------------------------------------------------------------------ peak and trip markings

        void DrawEventMarks(Graphics g, float kk)
        {
            if (cur == null) return;
            double t = Secs();
            float ms = Ms();
            if (cur.Kind == VPeak && cur.Sub >= 0)
            {
                Sub b = s.Subs[cur.Sub];
                PointF p = S(b.X, b.Y);
                Color col = Pal.Load(b.Pct);
                // a ring that fills with the load, past 100% the red
                float R = 30f * ms;
                g.DrawEllipse(Ink.P(Pal.Af(0.3, Pal.Muted), 4f), p.X - R, p.Y - R, R * 2f, R * 2f);
                g.DrawArc(Ink.P(col, 4.5f), p.X - R, p.Y - R, R * 2f, R * 2f, -90f, (float)(Math.Min(1.0, b.Pct / 1.2) * 360.0));
                Brackets(g, col, p.X, p.Y, R + 12f + (float)(2.0 * Math.Sin(t * 5.0)));
                // the charge points behind this substation, and how far smart charging holds them back
                foreach (int si in b.Sites)
                {
                    Site st = s.Sites[si];
                    PointF q = S(st.X, st.Y);
                    Color lc = st.Throttling ? Pal.Violet : Pal.EvGreen;
                    Pen dash = new Pen(Pal.Af(0.7, lc), 1.4f); dash.DashPattern = new float[] { 3f, 4f };
                    g.DrawLine(dash, p, q); dash.Dispose();
                    string tx = st.Throttling ? "HELD BACK TO " + (int)(st.Fac * 100f) + "%" : "FULL POWER";
                    TextBox(g, tx + "  " + (int)st.LoadKw + " KW", look.Tiny, lc, q.X + 12f, q.Y + 10f, 1f);
                }
                // load handed to the neighbour over a tie line
                if (b.TieTo >= 0 && b.Transfer > 0.3)
                {
                    Sub nb = s.Subs[b.TieTo];
                    PointF q = S(nb.X, nb.Y);
                    Pen sh = new Pen(Pal.Af(0.85, Pal.Violet), 3f); sh.DashPattern = new float[] { 6f, 4f };
                    g.DrawLine(sh, p, q); sh.Dispose();
                    TextBox(g, "SHIFTING " + b.Transfer.ToString("0.0", CultureInfo.InvariantCulture) + " MW TO " + (nb.Name.Length > 0 ? Clip(nb.Name.ToUpperInvariant(), 18) : nb.Id), look.Tiny, Pal.Violet, (p.X + q.X) / 2f + 6f, (p.Y + q.Y) / 2f - 8f, 1f);
                }
            }
            else if (cur.Kind == VTrip && cur.Ev != null)
            {
                Evt ev = cur.Ev;
                if (ev.Kind == 1)
                {
                    // the infeed the plant feeds is flagged
                    foreach (Infeed inf in s.Ins)
                    {
                        if (!inf.Plants.Contains(ev.Plant)) continue;
                        PointF q = S(inf.X, inf.Y);
                        float cx = Pal.Clamp(q.X, 70f, W - 70f), cy = Pal.Clamp(q.Y, 120f, H - 90f);
                        float r = 26f + (float)(6.0 * Math.Abs(Math.Sin(t * 5.0)));
                        g.DrawEllipse(Ink.P(Pal.Red, 3f), cx - r, cy - r, r * 2f, r * 2f);
                        Ink.T(g, "TRIP -" + (int)ev.Mw + " MW", look.Mid, Pal.Red, cx < W / 2f ? cx + 34f : cx - 34f - 150f, cy + 30f);
                    }
                }
                else if (ev.Kind == 2)
                {
                    Feeder fd = s.Feeders[ev.Feeder];
                    int m = fd.X.Length / 2;
                    PointF q = S(fd.X[m], fd.Y[m]);
                    float r = 14f + (float)(4.0 * Math.Abs(Math.Sin(t * 5.0)));
                    g.DrawEllipse(Ink.P(Pal.Red, 2.5f), q.X - r, q.Y - r, r * 2f, r * 2f);
                    TextBox(g, "FEEDER OUT: " + ev.Detail, look.Tiny, Pal.Red, q.X + 20f, q.Y - 8f, 1f);
                }
            }
        }

        // is there something to announce for the view on the screen
        bool BannerOn()
        {
            Evt ev = s.Ev;
            if (ev == null || cur == null || (cur.Kind != VPeak && cur.Kind != VTrip) || phase == 1) return false;
            if (cur.Kind == VPeak) return ev.Kind == 0 && ev.Sub == cur.Sub;
            return ev.Kind != 0;
        }

        // a banner at the top while something is happening
        void DrawBanner(Graphics g)
        {
            if (!BannerOn()) return;
            Evt ev = s.Ev;
            double age = ev.Age;
            Color col = ev.Kind == 0 ? Pal.Amber : Pal.Red;
            string l1 = ev.Title + "  //  " + ev.Detail;
            string l2;
            if (ev.Kind == 0) { Sub b = s.Subs[ev.Sub]; l2 = "LOAD " + (int)(b.Pct * 100.0) + "%   SHIFTED " + b.Transfer.ToString("0.0", CultureInfo.InvariantCulture) + " MW   CHARGING CAPPED AT " + (int)(b.Fac * 100f) + "%"; }
            else if (ev.Kind == 1) l2 = "-" + (int)ev.Mw + " MW   FREQUENCY " + s.Frequency.ToString("0.000", CultureInfo.InvariantCulture) + " HZ   BATTERIES " + (int)s.Bess + " MW";
            else l2 = (int)ev.Mw + " MW REROUTED OVER THE TIE LINES";
            float bw = Math.Max(g.MeasureString(l1, look.Mid).Width, g.MeasureString(l2, look.Small).Width) + 40f, bh = 72f;
            float cx = (640f + (W - 480f)) / 2f, x = cx - bw / 2f, y = 40f;
            float a = Pal.Smooth((float)(age / 0.8));
            g.FillRectangle(Ink.B(Pal.Af(0.7 * a, Pal.Black)), x, y, bw, bh);
            g.DrawRectangle(Ink.P(Pal.Af(a, col), 2f), x, y, bw, bh);
            g.FillRectangle(Ink.B(Pal.Af(a, col)), x, y, 5f, bh);
            Ink.T(g, l1, look.Mid, Pal.Af(a, col), x + 18f, y + 8f);
            Ink.T(g, l2, look.Small, Pal.Af(a, Pal.Pale), x + 18f, y + 38f);
            // a red edge round the screen that pulses while a trip is going on
            if (ev.Kind != 0 && age < ev.Dur - 6.0)
                g.DrawRectangle(Ink.P(Pal.Af(0.25 + 0.2 * Math.Sin(age * 6.0), Pal.Red), 6f), 3f, 3f, W - 6f, H - 6f);
            float prog = (float)Math.Max(0.0, Math.Min(1.0, age / ev.Dur));
            g.FillRectangle(Ink.B(Pal.Af(0.9 * a, col)), x + 18f, y + bh - 10f, (bw - 36f) * prog, 4f);
        }

        // ------------------------------------------------------------------ the cards at the side

        // a card with a few lines and, if given, a small chart of how a number has been going
        float Card(Graphics g, float x, float y, float w, string title, Color accent, string[] lines, Color[] cols, Series chart, Color chartCol, string chartLabel, double lo, double hi, float alpha, string fmt)
        {
            float lineH = 19f, ch = chart != null ? 92f : 0f;
            float h = 40f + lines.Length * lineH + ch + 8f;
            g.FillRectangle(Ink.B(Pal.Af(0.74 * alpha, Pal.Black)), x, y, w, h);
            g.DrawRectangle(Ink.P(Pal.Af(0.8 * alpha, accent), 1.4f), x, y, w, h);
            g.FillRectangle(Ink.B(Pal.Af(alpha, accent)), x, y, 4f, h);
            Ink.T(g, title, look.Tiny, Pal.Af(alpha, accent), x + 16f, y + 10f);
            for (int i = 0; i < lines.Length; i++) Ink.T(g, lines[i], look.Small, Pal.Af(alpha, cols != null && i < cols.Length ? cols[i] : Pal.Pale), x + 16f, y + 34f + i * lineH);
            if (chart != null && chart.Count > 3)
            {
                RectangleF r = new RectangleF(x + 16f, y + 40f + lines.Length * lineH + 14f, w - 32f, ch - 22f);
                g.DrawRectangle(Ink.P(Pal.Af(0.3 * alpha, Pal.Muted), 1f), r.X, r.Y, r.Width, r.Height);
                int n = Math.Min(chart.Count, 120);
                float mn, mx; chart.Range(n, out mn, out mx);
                if (!double.IsNaN(lo)) mn = (float)lo; else mn -= (mx - mn) * 0.1f + 0.001f;
                if (!double.IsNaN(hi)) mx = (float)hi; else mx += (mx - mn) * 0.1f + 0.001f;
                if (mx - mn < 1e-6f) mx = mn + 1f;
                PointF[] pts = new PointF[n];
                for (int i = 0; i < n; i++) pts[i] = new PointF(r.X + r.Width * i / (n - 1), r.Bottom - r.Height * Math.Max(0f, Math.Min(1f, (chart.Back(n - 1 - i) - mn) / (mx - mn))));
                PointF[] poly = new PointF[n + 2];
                Array.Copy(pts, poly, n);
                poly[n] = new PointF(r.Right, r.Bottom); poly[n + 1] = new PointF(r.X, r.Bottom);
                g.FillPolygon(Ink.B(Pal.Af(0.16 * alpha, chartCol)), poly);
                g.DrawLines(Ink.P(Pal.Af(alpha, chartCol), 1.8f), pts);
                Ink.T(g, chartLabel, look.Lab, Pal.Af(alpha, Pal.Muted), r.X + 4f, r.Y + 2f);
                Ink.R(g, mx.ToString(fmt, CultureInfo.InvariantCulture), look.Lab, Pal.Af(alpha, Pal.Muted), r.Right - 4f, r.Y + 2f);
                Ink.R(g, mn.ToString(fmt, CultureInfo.InvariantCulture), look.Lab, Pal.Af(alpha, Pal.Muted), r.Right - 4f, r.Bottom - 14f);
            }
            return h;
        }

        void DrawViewCard(Graphics g)
        {
            if (cur == null) return;
            float a = Math.Max(0f, Math.Min(1f, cardA));
            if (a < 0.03f) return;
            float w = 430f, x = W - 36f - w, y = 108f;
            CultureInfo ci = CultureInfo.InvariantCulture;
            List<string> ln = new List<string>(); List<Color> cl = new List<Color>();
            string title = "VIEW  //  " + cur.Name; Color acc = Pal.Cyan;
            Series chart = null; Color chartCol = Pal.Cyan; string chartLabel = ""; string cfmt = "0";
            double lo = double.NaN, hi = double.NaN;
            switch (cur.Kind)
            {
                case VGrid:
                    ln.Add("CITY LOAD         " + N0(s.CityMw) + " MW"); cl.Add(Pal.Yellow);
                    ln.Add("SYSTEM LOAD       " + (s.LoadMw / 1000.0).ToString("0.00", ci) + " GW"); cl.Add(Pal.Pale);
                    ln.Add("SOLAR IN THE CITY " + N0(SumPv()) + " MW"); cl.Add(Pal.Src[2]);
                    foreach (Infeed inf in s.Ins)
                    {
                        if (ln.Count >= 7 || Math.Abs(inf.Mw) < 8.0) continue;
                        ln.Add(Clip(inf.Name, 20).PadRight(20) + " " + (inf.Mw >= 0 ? "+" : "") + N0(inf.Mw) + " MW"); cl.Add(inf.Mw >= 0 ? Pal.Cyan : Pal.Green);
                    }
                    chart = s.sCity; chartCol = Pal.Yellow; chartLabel = "CITY LOAD, MW";
                    break;
                case VNet:
                    acc = Pal.EvGreen;
                    ln.Add("CHARGING NOW      " + (s.ChargeKw / 1000.0).ToString("0.00", ci) + " MW"); cl.Add(Pal.EvGreen);
                    ln.Add("SESSIONS          " + s.ChargingNow + " OF " + s.ConnTotal + " CONNECTORS"); cl.Add(Pal.Cyan);
                    ln.Add("CARS ON THE WAY   " + s.Enroute); cl.Add(Pal.Cyan);
                    ln.Add("WAITING / FAULTS  " + s.QueuedNow + " / " + s.FaultsNow); cl.Add(s.QueuedNow > 3 ? Pal.Yellow : Pal.Pale);
                    ln.Add("HELD BACK         " + (s.CurtailKw).ToString("0") + " KW (SMART CHARGING)"); cl.Add(s.CurtailKw > 20 ? Pal.Violet : Pal.Muted);
                    chart = s.sTot; chartCol = Pal.EvGreen; chartLabel = "CHARGING POWER, MW";
                    break;
                case VHub:
                    if (cur.Site >= 0)
                    {
                        Site st = s.Sites[cur.Site];
                        acc = Pal.EvGreen;
                        title = "CHARGING HUB  //  " + Clip(st.Name.ToUpperInvariant(), 28);
                        ln.Add("CONNECTORS        " + st.Busy + " / " + st.Cn.Length + " IN USE"); cl.Add(Pal.Cyan);
                        ln.Add("SITE POWER        " + N0(st.LoadKw) + " KW  (LIMIT " + N0(st.LimitKw * st.GridFac) + ")"); cl.Add(Pal.EvGreen);
                        ln.Add("SMART CHARGING    " + (st.Throttling ? "HOLDING BACK TO " + (int)(st.Fac * 100f) + "%" : "FULL POWER")); cl.Add(st.Throttling ? Pal.Violet : Pal.EvGreen);
                        ln.Add("WAITING           " + st.Queue.Count + " CARS"); cl.Add(st.Queue.Count > 0 ? Pal.Yellow : Pal.Muted);
                        ln.Add("DELIVERED TODAY   " + N0(st.EnergyKwh) + " KWH"); cl.Add(Pal.Pale);
                        chart = st.Hist; chartCol = Pal.EvGreen; chartLabel = "SITE POWER, KW";
                    }
                    break;
                case VPeak:
                    if (cur.Sub >= 0)
                    {
                        Sub b = s.Subs[cur.Sub];
                        acc = Pal.Amber;
                        title = (s.Ev != null && s.Ev.Kind == 0 && s.Ev.Sub == cur.Sub ? s.Ev.Title : "PEAK LOAD") + "  //  " + Clip((b.Name.Length > 0 ? b.Name.ToUpperInvariant() : b.Id), 22);
                        ln.Add("LOAD              " + (int)(b.Pct * 100.0) + "%  " + b.Load.ToString("0.0", ci) + " OF " + b.Rating.ToString("0.#", ci) + " MVA"); cl.Add(Pal.Load(b.Pct));
                        ln.Add("EV CHARGING       " + (b.Ev * 1000.0).ToString("0") + " KW ON " + b.Sites.Count + " SITES"); cl.Add(Pal.EvGreen);
                        ln.Add("SHIFTED AWAY      " + b.Transfer.ToString("0.0", ci) + " MW" + (b.TieTo >= 0 ? " TO " + Clip(s.Subs[b.TieTo].Name.Length > 0 ? s.Subs[b.TieTo].Name.ToUpperInvariant() : s.Subs[b.TieTo].Id, 14) : "")); cl.Add(Pal.Violet);
                        ln.Add("CHARGING CAP      " + (int)(b.Fac * 100f) + "% OF DEMAND"); cl.Add(b.Fac < 0.97f ? Pal.Violet : Pal.Muted);
                        chart = b.Hist; chartCol = Pal.Amber; chartLabel = "LOAD, % OF RATING"; lo = 0;
                    }
                    break;
                case VTrip:
                    acc = Pal.Red;
                    if (s.Ev != null && s.Ev.Kind == 1)
                    {
                        title = "GRID DISTURBANCE  //  PLANT TRIP";
                        ln.Add(Clip(s.Ev.Detail, 34)); cl.Add(Pal.Red);
                        ln.Add("LOST              " + (int)s.Ev.Mw + " MW"); cl.Add(Pal.Red);
                        ln.Add("FREQUENCY         " + s.Frequency.ToString("0.000", ci) + " HZ"); cl.Add(Math.Abs(s.Frequency - 50.0) > 0.05 ? Pal.Amber : Pal.EvGreen);
                        ln.Add("BATTERIES         " + (s.Bess >= 0 ? "+" : "") + N0(s.Bess) + " MW"); cl.Add(Pal.Cyan);
                        ln.Add("CHARGING HELD     " + N0(s.CurtailKw) + " KW"); cl.Add(Pal.Violet);
                        chart = s.sFreq; chartCol = Pal.Red; chartLabel = "FREQUENCY, HZ"; cfmt = "0.000";
                    }
                    else
                    {
                        title = "GRID DISTURBANCE  //  FEEDER TRIP";
                        ln.Add(s.Ev != null && s.Ev.Kind == 2 ? s.Ev.Detail : "FEEDER OUT"); cl.Add(Pal.Red);
                        ln.Add("REROUTED          " + (s.Ev != null ? (int)s.Ev.Mw : 0) + " MW"); cl.Add(Pal.Violet);
                        ln.Add("BUSIEST NOW       " + (int)(s.BusiestSub().Pct * 100.0) + "%"); cl.Add(Pal.Load(s.BusiestSub().Pct));
                        ln.Add("FREQUENCY         " + s.Frequency.ToString("0.000", ci) + " HZ"); cl.Add(Pal.EvGreen);
                        chart = s.sSubMax; chartCol = Pal.Amber; chartLabel = "BUSIEST SUBSTATION, %"; lo = 0;
                    }
                    break;
                case VRail:
                    acc = Pal.Orange;
                    ln.Add("RAIL TRACTION     " + N0(s.RailMw) + " MW"); cl.Add(Pal.Orange);
                    ln.Add("TRAINS RUNNING    " + s.TrainsRunning + " OF " + s.Trains.Length); cl.Add(Pal.Pale);
                    for (int i = 0; i < topTrains.Count && i < 3; i++) { Train t = s.Trains[topTrains[i]]; ln.Add(t.Id.PadRight(10) + " " + t.Mw.ToString("0.0", ci) + " MW"); cl.Add(Pal.Pale); }
                    chart = s.sRail; chartCol = Pal.Orange; chartLabel = "TRACTION POWER, MW";
                    break;
            }
            float h = Card(g, x, y, w, title, acc, ln.ToArray(), cl.ToArray(), cur.Kind == VHub ? null : chart, chartCol, chartLabel, lo, hi, a, cfmt);
            if (cur.Kind == VHub && cur.Site >= 0) DrawHubChart(g, x, y + h + 10f, w, a);
        }

        double SumPv() { double v = 0; foreach (Sub b in s.Subs) v += b.Pv; return v; }

        // the charge curve of the followed car: what it would take (dashed) and what it gets, on a card of its own
        void DrawHubChart(Graphics g, float x, float y, float w, float a)
        {
            float h = 190f;
            g.FillRectangle(Ink.B(Pal.Af(0.74 * a, Pal.Black)), x, y, w, h);
            g.DrawRectangle(Ink.P(Pal.Af(0.8 * a, Pal.EvGreen), 1.4f), x, y, w, h);
            g.FillRectangle(Ink.B(Pal.Af(a, Pal.EvGreen)), x, y, 4f, h);
            if (feat == null) { Ink.T(g, "FOLLOWED CAR: NONE CHARGING", look.Tiny, Pal.Af(a, Pal.Muted), x + 16f, y + 10f); return; }
            Site st = s.Sites[feat.Site]; Conn cn = st.Cn[feat.Conn];
            Ink.T(g, "FOLLOWED CAR  //  " + st.Id + "*" + (feat.Conn + 1) + "  " + (cn.Dc ? "DC " : "AC ") + (int)cn.MaxKw + " KW", look.Tiny, Pal.Af(a, Pal.EvGreen), x + 16f, y + 10f);
            Ink.T(g, (int)feat.Kw + " KW   BATTERY " + (int)Math.Round(feat.Soc * 100f) + "% OF " + (int)feat.CapKwh + " KWH   TARGET " + (int)Math.Round(feat.Target * 100f) + "%", look.Small, Pal.Af(a, Pal.Pale), x + 16f, y + 30f);
            RectangleF r = new RectangleF(x + 44f, y + 58f, w - 62f, h - 92f);
            g.DrawRectangle(Ink.P(Pal.Af(0.3 * a, Pal.Muted), 1f), r.X, r.Y, r.Width, r.Height);
            double cap = Math.Min(cn.MaxKw, cn.Dc ? feat.VMax : feat.AcMax);
            double top = Math.Max(10.0, Math.Ceiling(cap * 1.15 / 10.0) * 10.0);
            Ink.R(g, ((int)top) + "", look.Lab, Pal.Af(a, Pal.Muted), r.X - 4f, r.Y);
            Ink.R(g, "0", look.Lab, Pal.Af(a, Pal.Muted), r.X - 4f, r.Bottom - 12f);
            Ink.T(g, "KW", look.Lab, Pal.Af(a, Pal.Muted), r.X - 36f, r.Y + r.Height / 2f - 6f);
            for (int i = 0; i <= 10; i += 2) Ink.C(g, (i * 10) + "%", look.Lab, Pal.Af(a, Pal.Muted), r.X + r.Width * i / 10f, r.Bottom + 3f);
            Car tmp = new Car(); tmp.VMax = feat.VMax; tmp.AcMax = feat.AcMax; tmp.Taper = feat.Taper;
            PointF[] exp = new PointF[61];
            for (int i = 0; i <= 60; i++)
            {
                tmp.Soc = i / 60f * feat.Target;
                exp[i] = new PointF(r.X + r.Width * tmp.Soc, r.Bottom - r.Height * (float)Math.Min(1.0, Sim.CarDemand(tmp, cn) / top));
            }
            Pen d = new Pen(Pal.Af(0.7 * a, Pal.Amber), 1.4f); d.DashPattern = new float[] { 4f, 3f };
            g.DrawLines(d, exp); d.Dispose();
            if (featTrace.Count > 1)
            {
                PointF[] pts = new PointF[featTrace.Count];
                for (int i = 0; i < pts.Length; i++) pts[i] = new PointF(r.X + r.Width * featTrace[i].X, r.Bottom - r.Height * (float)Math.Min(1.0, featTrace[i].Y / top));
                g.DrawLines(Ink.P(Pal.Af(a, Pal.EvGreen), 2.4f), pts);
            }
            float px = r.X + r.Width * feat.Soc, py = r.Bottom - r.Height * (float)Math.Min(1.0, feat.Kw / top);
            g.FillEllipse(Ink.B(Pal.Af(a, Pal.White)), px - 4f, py - 4f, 8f, 8f);
            Ink.T(g, "CONSTANT POWER, THEN TAPER", look.Lab, Pal.Af(a, Pal.Amber), r.X + 6f, r.Y + 3f);
        }

        // ------------------------------------------------------------------ the system box, bottom right

        void DrawSystem(Graphics g)
        {
            CultureInfo ci = CultureInfo.InvariantCulture;
            float w = 430f, h = 206f, x = W - 36f - w, y = H - 36f - h;
            g.FillRectangle(Ink.B(Pal.Af(0.74, Pal.Black)), x, y, w, h);
            g.DrawRectangle(Ink.P(Pal.Af(0.6, Pal.Pale), 1f), x, y, w, h);
            double hour = s.Hour;
            string phaseName = hour < 5.0 ? "NIGHT VALLEY" : hour < 9.0 ? "MORNING RAMP" : hour < 11.5 ? "MORNING" : hour < 15.0 ? "MIDDAY SOLAR" : hour < 16.5 ? "AFTERNOON" : hour < 21.5 ? "EVENING PEAK" : "NIGHT";
            Ink.T(g, "GRID TIME " + s.Clock(), look.Mid, Pal.Pale, x + 14f, y + 8f);
            Ink.R(g, phaseName, look.Tiny, Pal.Cyan, x + w - 14f, y + 14f);
            // the day: the forecast load over 24 hours, the sun's hours, and where we are
            RectangleF r = new RectangleF(x + 14f, y + 40f, w - 28f, 34f);
            double mn = double.MaxValue, mx = double.MinValue;
            for (int q = 0; q < 96; q++) { mn = Math.Min(mn, s.LoadFcDay[q]); mx = Math.Max(mx, s.LoadFcDay[q]); }
            if (mx - mn < 1.0) mx = mn + 1.0;
            float sx0 = r.X + r.Width * 6.5f / 24f, sx1 = r.X + r.Width * 19.5f / 24f;
            g.FillRectangle(Ink.B(Pal.Af(0.10, Pal.Src[2])), sx0, r.Y, sx1 - sx0, r.Height);
            PointF[] pts = new PointF[96];
            for (int q = 0; q < 96; q++) pts[q] = new PointF(r.X + r.Width * (q + 0.5f) / 96f, r.Bottom - r.Height * (float)((s.LoadFcDay[q] - mn) / (mx - mn)) * 0.92f);
            g.DrawLines(Ink.P(Pal.Af(0.9, Pal.Yellow), 1.6f), pts);
            float nx = r.X + r.Width * (float)(hour / 24.0);
            g.DrawLine(Ink.P(Pal.White, 1.5f), nx, r.Y - 2f, nx, r.Bottom + 2f);
            g.FillEllipse(Ink.B(Pal.White), nx - 3f, nx > 0 ? pts[Math.Max(0, Math.Min(95, (int)(hour * 4.0)))].Y - 3f : r.Y, 6f, 6f);
            for (int hh = 0; hh <= 24; hh += 6) Ink.C(g, hh.ToString("00"), look.Lab, Pal.Muted, r.X + r.Width * hh / 24f, r.Bottom + 3f);
            // the mix as one bar
            float by = y + 100f;
            float bx = r.X;
            double tot = Math.Max(1.0, s.GenMw);
            for (int i = 0; i < 7; i++)
            {
                float sw = r.Width * (float)(s.Mix[i] / tot);
                if (sw < 0.5f) continue;
                g.FillRectangle(Ink.B(Pal.Src[i]), bx, by, sw, 12f);
                bx += sw;
            }
            Ink.T(g, "MIX  " + Pal.SrcName[0] + " " + N0(s.Mix[0]) + "  " + Pal.SrcName[1] + " " + N0(s.Mix[1]) + "  " + Pal.SrcName[2] + " " + N0(s.Mix[2]), look.Lab, Pal.Muted, r.X, by + 16f);
            Ink.T(g, Pal.SrcName[5] + " " + N0(s.Mix[5]) + "  " + Pal.SrcName[6] + " " + N0(s.Mix[6]) + "  OTHER " + N0(s.Mix[3] + s.Mix[4]) + " MW", look.Lab, Pal.Muted, r.X, by + 30f);
            Color co = s.Co2 < 80 ? Pal.EvGreen : s.Co2 < 200 ? Pal.Amber : Pal.Red;
            Ink.T(g, "PRICE " + N0(s.Price) + " EUR/MWH", look.Tiny, Pal.Amber, r.X, y + 154f);
            Ink.T(g, "CO2 " + N0(s.Co2) + " G/KWH", look.Tiny, co, r.X + 170f, y + 154f);
            Ink.R(g, s.Frequency.ToString("0.000", ci) + " HZ", look.Tiny, Math.Abs(s.Frequency - 50.0) < 0.05 ? Pal.EvGreen : Pal.Amber, x + w - 14f, y + 154f);
            Ink.T(g, "EV CHARGING " + (s.ChargeKw / 1000.0).ToString("0.00", ci) + " MW   " + s.ChargingNow + " SESSIONS   " + s.QueuedNow + " WAITING", look.Tiny, Pal.EvGreen, r.X, y + 176f);
        }
    }
}
