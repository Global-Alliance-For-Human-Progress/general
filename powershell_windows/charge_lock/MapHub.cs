// The map's close-ups and cards: a charging station seen from above (bays, drivers queueing, plugging in, cable
// beams, battery rings that fill along the charging curve, the load management that holds the power back when
// the station's supply connection is the limit), the card at the side that says what the view is about, the card
// of the driver that is followed, and the network box with the day's arrivals.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;

namespace ChargeLock
{
    partial class MapScene
    {
        // the car shown on the station card, and how it has charged so far
        Car feat;
        readonly List<PointF> featTrace = new List<PointF>();
        DateTime nextTrace = DateTime.MinValue;
        float cardA;
        static readonly Color[] Paints = {
            Color.FromArgb(120, 150, 190), Color.FromArgb(200, 205, 215), Color.FromArgb(90, 100, 120),
            Color.FromArgb(170, 70, 70), Color.FromArgb(70, 130, 120), Color.FromArgb(190, 160, 90)
        };

        // the car the station card follows: the followed driver if he is at this station, else the one drawing the most power
        void StepHubTrace(DateTime now)
        {
            cardA += (((phase == 1) ? 0f : 1f) - cardA) * 0.12f;
            if (cur == null || cur.Site < 0 || (cur.Kind != VHub && cur.Kind != VFollow)) { feat = null; return; }
            Site st = s.Sites[cur.Site];
            Car fl = s.Followed;
            if (fl != null && fl.State == 4 && fl.Site == cur.Site) { if (feat != fl) { feat = fl; featTrace.Clear(); } return; }
            bool ok = feat != null && feat.State == 4 && feat.Site == cur.Site && feat.Soc < feat.Target - 0.01f && feat != fl;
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

        // ------------------------------------------------------------------ the station from above

        // how much of the close-up to show: none while the station is small on the screen
        float HubDetailAmount(Site st, float kk)
        {
            if (camZ < 4f) return 0f;
            float px = 2f * Math.Max(st.Hw, st.Hh) * kk;
            return Pal.Smooth((px - 70f) / 70f);
        }

        void DrawHubDetail(Graphics g, float kk)
        {
            if (camZ < 4f) return;
            for (int i = 0; i < s.Sites.Length; i++)
            {
                Site st = s.Sites[i];
                if (st.X < vx0 || st.X > vx1 || st.Y < vy0 || st.Y > vy1) continue;
                float h = HubDetailAmount(st, kk);
                if (h < 0.02f) continue;
                DrawHub(g, st, i, h, kk);
            }
        }

        void DrawHub(Graphics g, Site st, int si, float h, float kk)
        {
            double t = Secs();
            const float off = 5.85f;   // from the middle of a bay to the middle of its lane
            // the car park
            PointF a = S(st.X - st.Hw, st.Y + st.Hh);
            float sw = st.Hw * 2f * kk, sh = st.Hh * 2f * kk;
            g.FillRectangle(Ink.B(Pal.Af(0.74 * h, Color.FromArgb(14, 20, 28))), a.X, a.Y, sw, sh);
            g.DrawRectangle(Ink.P(Pal.Af(0.55 * h, Pal.Cyan), 1.4f), a.X, a.Y, sw, sh);
            // the lanes the cars drive in
            List<float> lanes = new List<float>();
            foreach (Conn cn in st.Cn) { float ly = cn.By + cn.Face * off; bool have = false; foreach (float q in lanes) if (Math.Abs(q - ly) < 0.5f) have = true; if (!have) lanes.Add(ly); }
            foreach (float ly in lanes)
            {
                PointF p0 = S(st.X - st.Hw + 1f, ly), p1 = S(st.X + st.Hw - 1f, ly);
                Pen dash = new Pen(Pal.Af(0.30 * h, Pal.Muted), 1.2f); dash.DashPattern = new float[] { 6f, 6f };
                g.DrawLine(dash, p0, p1); dash.Dispose();
            }
            // the bays
            for (int j = 0; j < st.Cn.Length; j++)
            {
                Conn cn = st.Cn[j];
                PointF bp = S(cn.Bx, cn.By);
                float bw = 3.0f * kk, bh = 5.0f * kk;
                Color bc = ConnColor(cn);
                g.FillRectangle(Ink.B(Pal.Af((cn.Car != null ? 0.18 : 0.10) * h, bc)), bp.X - bw / 2f, bp.Y - bh / 2f, bw, bh);
                g.DrawRectangle(Ink.P(Pal.Af((cn.Car != null ? 0.85 : 0.5) * h, bc), 1.2f), bp.X - bw / 2f, bp.Y - bh / 2f, bw, bh);
                // the charger post at the lane end of the bay: purple for fast (DC), light blue for slow (AC)
                PointF pp = S(cn.Bx, cn.By + cn.Face * 2.9f);
                float ps = Math.Max(5f, 0.7f * kk);
                g.FillRectangle(Ink.B(Pal.Af(h, cn.Dc ? Pal.Dc : Pal.Ac)), pp.X - ps / 2f, pp.Y - ps / 2f, ps, ps);
                if (kk * 3.2f > 34f && cn.Car == null)
                    Ink.C(g, cn.State == 2 ? "FAULT" : (int)cn.MaxKw + " KW", look.Lab, Pal.Af(h, bc), bp.X, bp.Y - 6f);
                if (cn.State == 2)
                {
                    Pen x = Ink.P(Pal.Af(0.9 * h, Pal.Fault), 2f);
                    g.DrawLine(x, bp.X - bw * 0.3f, bp.Y - bw * 0.3f, bp.X + bw * 0.3f, bp.Y + bw * 0.3f);
                    g.DrawLine(x, bp.X - bw * 0.3f, bp.Y + bw * 0.3f, bp.X + bw * 0.3f, bp.Y - bw * 0.3f);
                }
            }
            // the cars: in the bays, in the line, pulling in and out
            foreach (Car m in s.Cars)
            {
                if (m.Site != si || m.State < 2) continue;
                DrawHubCar(g, m, st, kk, h, t);
            }
            // the drivers of the rest of the network: in the bays and driving out
            foreach (Conn cn in st.Cn) if (cn.Car != null && cn.Car.Net) DrawHubCar(g, cn.Car, st, kk, h, t);
            for (int li = 0; li < s.leaving.Count; li++) { Car m = s.leaving[li]; if (m.Net && m.Site == si) DrawHubCar(g, m, st, kk, h, t); }
            // the line of waiting cars
            if (st.Queue.Count > 0)
            {
                float qx, qy; s.QueuePos(st, 0, out qx, out qy);
                PointF qp = S(qx, qy);
                TextBox(g, "QUEUE: " + st.Queue.Count + (st.Queue.Count == 1 ? " DRIVER" : " DRIVERS") + " WAITING", look.Tiny, Pal.Queued, qp.X - 70f, qp.Y - 8f - Math.Max(14f, 1.9f * kk), h);
            }
            // the station's name and what it is doing
            TextBox(g, st.Id + "  " + st.Title + "   " + st.Cn.Length + " CONNECTORS", look.Tiny, Pal.Pale, a.X, a.Y - 20f, h);
            TextBox(g, (int)st.LoadKw + " KW OF " + (int)st.LimitKw + " KW" + (st.Throttling ? "   LOAD MANAGEMENT: " + (int)(st.Fac * 100f) + "% OF WHAT THE CARS WANT" : ""), look.Tiny, st.Throttling ? Pal.Violet : Pal.Free, a.X, a.Y + sh + 4f, h);
            // a line from the followed car to the card
            if (feat != null && cardA > 0.5f && cur != null && cur.Site == si)
            {
                PointF fp = S(feat.X, feat.Y);
                float cx = W - 36f - 430f;
                Pen dash = new Pen(Pal.Af(0.6 * h, Pal.Cyan), 1.2f); dash.DashPattern = new float[] { 3f, 4f };
                g.DrawLine(dash, fp.X, fp.Y, cx, 108f + 120f); dash.Dispose();
                Brackets(g, Pal.Cyan, fp.X, fp.Y, Math.Max(16f, 2.6f * kk) + (float)(2.0 * Math.Sin(t * 6.0)));
            }
        }

        // one car at the station: the body, and for a car that is charging the beam, the battery ring and the power bar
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
            g.DrawRectangle(Ink.P(Pal.Af(0.8 * h, m.State == 2 ? Pal.Queued : Pal.Pale), 1f), -L / 2f, -Wd / 2f, L, Wd);
            g.Restore(gs);
            if (m.State == 2) { Ink.T(g, (int)Math.Round(m.Soc * 100f) + "%", look.Lab, Pal.Af(h, Pal.Queued), p.X - 10f, p.Y - Wd / 2f - 14f); }
            if (m.State != 4) return;
            Conn cn = st.Cn[m.Conn];
            // the beam from the charger post into the car: thicker and brighter for more power; violet when held back
            PointF pp = S(cn.Bx, cn.By + cn.Face * 2.9f);
            bool held = st.Fac < 0.9f;
            Color bcol = held ? Pal.Violet : cn.Dc ? Pal.Dc : Pal.Charging;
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
            Color rc = m.Soc >= m.Target - 0.01f ? Pal.Free : m.Soc >= m.Taper && cn.Dc ? Pal.Amber : Pal.Cyan;
            g.DrawEllipse(Ink.P(Pal.Af(0.30 * h, Pal.White), 3f), p.X - rr, p.Y - rr, rr * 2f, rr * 2f);
            Gfx.Arc(g, Ink.P(Pal.Af(0.95 * h, rc), 3.6f), p.X - rr, p.Y - rr, rr * 2f, rr * 2f, -90f, Math.Max(1f, 360f * m.Soc));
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

        // what a driver is doing right now, in words
        string DriverStatus(Car m, out Color col)
        {
            switch (m.State)
            {
                case 0: col = Pal.Muted; return "DRIVING";
                case 1: col = Pal.Cyan; return "DRIVING TO " + (m.Site >= 0 ? Clip(s.Sites[m.Site].Title, 24) : "A STATION") + ", ETA " + (int)Math.Ceiling(s.EtaMin(m)) + " MIN";
                case 2: col = Pal.Queued; return "WAITING IN THE LINE, PLACE " + (m.Site >= 0 ? s.Sites[m.Site].Queue.IndexOf(m) + 1 : 0);
                case 3: col = Pal.Plugging; return "PLUGGING IN";
                case 4: col = Pal.Charging; return "CHARGING AT " + (int)m.Kw + " KW";
                default: col = Pal.Free; return "UNPLUGGED, DRIVING OFF";
            }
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
            Series chart = null; Color chartCol = Pal.Charging; string chartLabel = ""; string cfmt = "0";
            double lo = double.NaN, hi = double.NaN;
            bool curveCard = false;
            switch (cur.Kind)
            {
                case VAll:
                    ln.Add("STATIONS ONLINE   " + N0(s.StationsOnline) + " OF " + N0(s.Sites.Length)); cl.Add(Pal.Pale);
                    ln.Add("CHARGING NOW      " + N0(s.ChargingNow) + " OF " + N0(s.ConnTotal) + " CHARGE POINTS"); cl.Add(Pal.Charging);
                    ln.Add("POWER             " + (s.ChargeKw / 1000.0).ToString("0.00", ci) + " MW  (AC " + (s.AcKw / 1000.0).ToString("0.00", ci) + ", DC " + (s.DcKw / 1000.0).ToString("0.00", ci) + ")"); cl.Add(Pal.Plugging);
                    ln.Add("DRIVERS           " + N0(Sim.FleetDrivers) + "  (" + N0(s.DrivingNow) + " ON THE ROAD)"); cl.Add(Pal.Pale);
                    ln.Add("ON THE WAY        " + N0(s.Enroute) + " DRIVERS TO A STATION"); cl.Add(Pal.Cyan);
                    ln.Add("WAITING / FAULTS  " + N0(s.QueuedNow) + " / " + N0(s.FaultsNow)); cl.Add(s.QueuedNow > 3 ? Pal.Queued : Pal.Pale);
                    chart = s.sKw; chartCol = Pal.Charging; chartLabel = "CHARGING POWER, MW"; cfmt = "0.00";
                    break;
                case VDistrict:
                    {
                        title = "DISTRICT  //  " + (cur.Site >= 0 ? Clip(s.Sites[cur.Site].Title, 26) : "");
                        List<Site> near = new List<Site>();
                        foreach (Site st in s.Sites) if (st.X > vx0 && st.X < vx1 && st.Y > vy0 && st.Y < vy1) near.Add(st);
                        near.Sort(delegate (Site p, Site q) { return (q.LoadKw + q.Queue.Count * 30.0).CompareTo(p.LoadKw + p.Queue.Count * 30.0); });
                        ln.Add(near.Count + " STATIONS ON THE SCREEN"); cl.Add(Pal.Pale);
                        for (int i = 0; i < near.Count && i < 5; i++)
                        {
                            Site st = near[i];
                            ln.Add(Clip(st.Title, 18).PadRight(18) + " " + (st.Busy + "/" + st.Cn.Length).PadLeft(5) + " " + N0(st.LoadKw).PadLeft(4) + " KW"); cl.Add(Pal.Busy(st.Cn.Length > 0 ? (double)st.Busy / st.Cn.Length : 0));
                        }
                        if (cur.Site >= 0) { chart = s.Sites[cur.Site].Hist; chartCol = Pal.Charging; chartLabel = Clip(s.Sites[cur.Site].Title, 18) + ", KW"; }
                    }
                    break;
                case VHub:
                    if (cur.Site >= 0)
                    {
                        Site st = s.Sites[cur.Site];
                        title = "STATION  //  " + Clip(st.Title, 30);
                        ln.Add("CONNECTORS        " + st.Busy + " / " + st.Cn.Length + " IN USE (" + st.Faults + " FAULT)"); cl.Add(Pal.Charging);
                        ln.Add("POWER             " + N0(st.LoadKw) + " KW  (LIMIT " + N0(st.LimitKw) + ")"); cl.Add(Pal.Plugging);
                        ln.Add("LOAD MANAGEMENT   " + (st.Throttling ? "HOLDING BACK TO " + (int)(st.Fac * 100f) + "%" : "FULL POWER")); cl.Add(st.Throttling ? Pal.Violet : Pal.Free);
                        ln.Add("WAITING           " + st.QN + " DRIVERS"); cl.Add(st.QN > 0 ? Pal.Queued : Pal.Muted);
                        ln.Add("DELIVERED 24 H    " + N0(st.Kwh24) + " KWH, " + st.Sessions24 + " SESSIONS"); cl.Add(Pal.Pale);
                        chart = st.Hist; chartCol = Pal.Charging; chartLabel = "STATION POWER, KW";
                        curveCard = true;
                    }
                    break;
                case VFollow:
                    if (cur.F != null)
                    {
                        Car m = cur.F; Color sc;
                        title = "DRIVER  //  " + m.Plate;
                        ln.Add(m.Model); cl.Add(Pal.Pale);
                        ln.Add("BATTERY           " + (int)Math.Round(m.Soc * 100f) + "%" + (m.State >= 3 ? "  TARGET " + (int)Math.Round(m.Target * 100f) + "%" : "  (LOOKS FOR A CHARGER AT " + (int)Math.Round(m.Low * 100f) + "%)")); cl.Add(m.Soc < 0.25f ? Pal.Queued : Pal.Pale);
                        string stt = DriverStatus(m, out sc); ln.Add(Clip(stt, 44)); cl.Add(sc);
                        if (m.Site >= 0) { ln.Add("STATION           " + Clip(s.Sites[m.Site].Title, 24)); cl.Add(Pal.Pale); }
                        if (m.State >= 3 && m.State <= 5) { ln.Add("THIS SESSION      " + m.SessKwh.ToString("0.0", ci) + " KWH"); cl.Add(Pal.Plugging); }
                        curveCard = true;
                    }
                    break;
                case VSweep:
                    if (cur.Site >= 0)
                    {
                        Site st = s.Sites[cur.Site];
                        title = "TRAFFIC  //  " + Clip(st.Title, 26);
                        int heading = 0; double minEta = 1e9, soc = 0;
                        foreach (Car m in s.Cars) if (m.State == 1 && m.Site == cur.Site) { heading++; minEta = Math.Min(minEta, s.EtaMin(m)); soc += m.Soc; }
                        ln.Add("DRIVERS HEADING HERE " + heading); cl.Add(Pal.Cyan);
                        ln.Add("NEXT ONE ARRIVES IN   " + (heading > 0 ? (int)Math.Ceiling(minEta) + " MIN" : "-")); cl.Add(Pal.Pale);
                        ln.Add("THEIR BATTERY (AVG)   " + (heading > 0 ? (int)Math.Round(soc / heading * 100.0) + "%" : "-")); cl.Add(Pal.Pale);
                        ln.Add("CONNECTORS FREE       " + (st.Cn.Length - st.Busy - st.Faults) + " OF " + st.Cn.Length); cl.Add(Pal.Free);
                        ln.Add("WAITING IN THE LINE   " + st.QN); cl.Add(st.QN > 0 ? Pal.Queued : Pal.Muted);
                        chart = s.sOnWay; chartCol = Pal.Cyan; chartLabel = "DRIVERS ON THE WAY, ALL STATIONS";
                    }
                    break;
            }
            float h = Card(g, x, y, w, title, acc, ln.ToArray(), cl.ToArray(), chart, chartCol, chartLabel, lo, hi, a, cfmt);
            if (curveCard) DrawCurveCard(g, x, y + h + 10f, w, a);
        }

        // the charge curve of the followed car: what it would take (dashed) and what it gets, on a card of its own
        void DrawCurveCard(Graphics g, float x, float y, float w, float a)
        {
            Car fc = (cur != null && cur.Kind == VFollow && cur.F != null) ? cur.F : feat;
            bool shown = fc != null && fc.Site >= 0 && fc.Conn >= 0 && fc.State >= 3 && fc.State <= 5;
            float h = shown ? 190f : 36f;
            g.FillRectangle(Ink.B(Pal.Af(0.74 * a, Pal.Black)), x, y, w, h);
            g.DrawRectangle(Ink.P(Pal.Af(0.8 * a, Pal.Charging), 1.4f), x, y, w, h);
            g.FillRectangle(Ink.B(Pal.Af(a, Pal.Charging)), x, y, 4f, h);
            if (fc == null || fc.Site < 0 || fc.Conn < 0 || fc.State < 3 || fc.State > 5)
            {
                Ink.T(g, fc != null && fc.State < 3 ? "CHARGE CURVE: THE DRIVER IS NOT CHARGING YET" : "FOLLOWED CAR: NONE CHARGING", look.Tiny, Pal.Af(a, Pal.Muted), x + 16f, y + 10f);
                return;
            }
            List<PointF> trace = fc == s.Followed ? s.Trace : featTrace;
            Site st = s.Sites[fc.Site]; Conn cn = st.Cn[fc.Conn];
            Ink.T(g, "CHARGE CURVE  //  " + st.Id + "*" + (fc.Conn + 1) + "  " + (cn.Dc ? "DC " : "AC ") + (int)cn.MaxKw + " KW", look.Tiny, Pal.Af(a, Pal.Charging), x + 16f, y + 10f);
            Ink.T(g, (int)fc.Kw + " KW   BATTERY " + (int)Math.Round(fc.Soc * 100f) + "% OF " + (int)fc.CapKwh + " KWH   TARGET " + (int)Math.Round(fc.Target * 100f) + "%", look.Small, Pal.Af(a, Pal.Pale), x + 16f, y + 30f);
            RectangleF r = new RectangleF(x + 44f, y + 58f, w - 62f, h - 92f);
            g.DrawRectangle(Ink.P(Pal.Af(0.3 * a, Pal.Muted), 1f), r.X, r.Y, r.Width, r.Height);
            double cap = Math.Min(cn.MaxKw, cn.Dc ? fc.VMax : fc.AcMax);
            double top = Math.Max(10.0, Math.Ceiling(cap * 1.15 / 10.0) * 10.0);
            Ink.R(g, ((int)top) + "", look.Lab, Pal.Af(a, Pal.Muted), r.X - 4f, r.Y);
            Ink.R(g, "0", look.Lab, Pal.Af(a, Pal.Muted), r.X - 4f, r.Bottom - 12f);
            Ink.T(g, "KW", look.Lab, Pal.Af(a, Pal.Muted), r.X - 36f, r.Y + r.Height / 2f - 6f);
            for (int i = 0; i <= 10; i += 2) Ink.C(g, (i * 10) + "%", look.Lab, Pal.Af(a, Pal.Muted), r.X + r.Width * i / 10f, r.Bottom + 3f);
            Car tmp = new Car(); tmp.VMax = fc.VMax; tmp.AcMax = fc.AcMax; tmp.Taper = fc.Taper;
            PointF[] exp = new PointF[61];
            for (int i = 0; i <= 60; i++)
            {
                tmp.Soc = i / 60f * fc.Target;
                exp[i] = new PointF(r.X + r.Width * tmp.Soc, r.Bottom - r.Height * (float)Math.Min(1.0, Sim.CarDemand(tmp, cn) / top));
            }
            Pen d = new Pen(Pal.Af(0.7 * a, Pal.Amber), 1.4f); d.DashPattern = new float[] { 4f, 3f };
            g.DrawLines(d, exp); d.Dispose();
            if (trace.Count > 1)
            {
                PointF[] pts = new PointF[trace.Count];
                for (int i = 0; i < pts.Length; i++) pts[i] = new PointF(r.X + r.Width * trace[i].X, r.Bottom - r.Height * (float)Math.Min(1.0, trace[i].Y / top));
                g.DrawLines(Ink.P(Pal.Af(a, Pal.Charging), 2.4f), pts);
            }
            float px = r.X + r.Width * fc.Soc, py = r.Bottom - r.Height * (float)Math.Min(1.0, fc.Kw / top);
            g.FillEllipse(Ink.B(Pal.Af(a, Pal.White)), px - 4f, py - 4f, 8f, 8f);
            Ink.T(g, "CONSTANT POWER, THEN TAPER", look.Lab, Pal.Af(a, Pal.Amber), r.X + 6f, r.Y + 3f);
        }

        // ------------------------------------------------------------------ the network box, bottom right

        void DrawNetwork(Graphics g)
        {
            CultureInfo ci = CultureInfo.InvariantCulture;
            float w = 430f, h = 206f, x = W - 36f - w, y = H - 36f - h;
            g.FillRectangle(Ink.B(Pal.Af(0.74, Pal.Black)), x, y, w, h);
            g.DrawRectangle(Ink.P(Pal.Af(0.6, Pal.Pale), 1f), x, y, w, h);
            double hour = s.Hour;
            Ink.T(g, "DAY " + s.Clock(), look.Mid, Pal.Pale, x + 14f, y + 8f);
            Ink.R(g, Sim.PhaseName(hour), look.Tiny, Pal.Cyan, x + w - 14f, y + 14f);
            // drivers arriving at the stations, hour by hour over the last 24 hours
            RectangleF r = new RectangleF(x + 14f, y + 42f, w - 28f, 40f);
            int mx = 4;
            for (int i = 0; i < 24; i++) mx = Math.Max(mx, s.HrArr[s.SlotBack(23 - i)]);
            float bw = r.Width / 24f;
            for (int i = 0; i < 24; i++)
            {
                int v = s.HrArr[s.SlotBack(23 - i)];
                float bh = r.Height * v / mx;
                g.FillRectangle(Ink.B(Pal.Af(i == 23 ? 1.0 : 0.75, i == 23 ? Pal.Amber : Pal.Cyan)), r.X + i * bw + 1f, r.Bottom - bh, bw - 2f, Math.Max(1f, bh));
            }
            for (int i = 0; i < 24; i += 6) Ink.C(g, s.HourOfDayBack(23 - i).ToString("00"), look.Lab, Pal.Muted, r.X + (i + 0.5f) * bw, r.Bottom + 3f);
            Ink.T(g, "DRIVERS ARRIVING PER HOUR, LAST 24 H", look.Lab, Pal.Muted, r.X, y + 30f);
            // the states of the connectors
            string[] nm = { "FREE", "CHARGING", "PLUGGING", "FAULT" };
            int[] v2 = { s.FreeNow, s.ChargingNow, s.PluggingNow, s.FaultsNow };
            Color[] cc = { Pal.Free, Pal.Charging, Pal.Plugging, Pal.Fault };
            float lx = r.X, ly = y + 108f;
            for (int i = 0; i < 4; i++)
            {
                float cx = lx + i * (r.Width / 4f);
                g.FillRectangle(Ink.B(cc[i]), cx, ly + 3f, 9f, 9f);
                Ink.T(g, nm[i] + " " + v2[i], look.Lab, Pal.Pale, cx + 13f, ly);
            }
            g.FillRectangle(Ink.B(Pal.Queued), lx, ly + 23f, 9f, 9f);
            Ink.T(g, "WAITING " + s.QueuedNow, look.Lab, Pal.Pale, lx + 13f, ly + 20f);
            g.FillRectangle(Ink.B(Pal.Cyan), lx + r.Width / 4f, ly + 23f, 9f, 9f);
            Ink.T(g, "ON THE WAY " + N0(s.Enroute), look.Lab, Pal.Pale, lx + r.Width / 4f + 13f, ly + 20f);
            Ink.T(g, "DC " + s.DcCharging + "  AC " + s.AcCharging, look.Lab, Pal.Muted, lx + r.Width / 2f + 13f, ly + 20f);
            Ink.T(g, (s.ChargeKw / 1000.0).ToString("0.00", ci) + " MW", look.Tiny, Pal.Plugging, r.X, y + 152f);
            Ink.T(g, s.PerMin.ToString("0.0", ci) + " SESSIONS/MIN", look.Tiny, Pal.Pale, r.X + 100f, y + 152f);
            Ink.R(g, N0(s.Kwh24) + " KWH 24 H", look.Tiny, Pal.Cyan, x + w - 14f, y + 152f);
            Ink.T(g, "AVG WAIT " + s.AvgWaitMin.ToString("0.0", ci) + " MIN   GAVE UP " + s.GaveUp24, look.Tiny, s.AvgWaitMin > 5 ? Pal.Queued : Pal.Muted, r.X, y + 176f);
        }
    }
}
