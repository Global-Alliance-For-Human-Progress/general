// What is happening, called out on the map: a fault, a queue forming, load management holding a station back, a station
// at its peak, a station with every connector in use. Each one rings the station, points a line at it and says what and
// where for a few seconds, so the map is never just dots. On the overview the three busiest stations carry a rank.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;

namespace ChargeLock
{
    class Alert
    {
        public int Site;
        public double T0;
        public string Title, Text;
        public Color Col;
        public float OffX, OffY, W, H;     // where its box sits, relative to the station
        public bool Placed;
    }

    partial class MapScene
    {
        readonly List<Alert> alerts = new List<Alert>();
        readonly Dictionary<int, double> alertCool = new Dictionary<int, double>();
        double nextAlertScan, lastAlertAt, lastFaultT = -1.0;
        const double AlertLife = 9.0;
        int[] top3 = new int[3] { -1, -1, -1 };
        double nextTop;

        void StepAlerts()
        {
            double now = Secs();
            alerts.RemoveAll(delegate (Alert a) { return now - a.T0 > AlertLife; });
            if (now >= nextTop)
            {
                nextTop = now + 1.0;
                for (int k = 0; k < 3; k++) top3[k] = -1;
                double[] bs = { -1, -1, -1 };
                for (int i = 0; i < s.Sites.Length; i++)
                {
                    Site st = s.Sites[i];
                    if (st.X < vx0 || st.X > vx1 || st.Y < vy0 || st.Y > vy1) continue;
                    double sc = st.LoadKw + st.QN * 30.0;
                    for (int k = 0; k < 3; k++)
                        if (sc > bs[k]) { for (int j = 2; j > k; j--) { bs[j] = bs[j - 1]; top3[j] = top3[j - 1]; } bs[k] = sc; top3[k] = i; break; }
                }
            }
            return;      // what is happening is now reported as incidents with a response (MapOps.cs)
            if (now < nextAlertScan) return;
            nextAlertScan = now + 0.5;
            if (alerts.Count >= 6 || now - lastAlertAt < 1.3) return;

            Alert best = null; int bestPrio = 0;
            // a connector that has just failed
            foreach (FaultRec fr in s.Faults)
            {
                if (fr.T <= lastFaultT) continue;
                lastFaultT = Math.Max(lastFaultT, fr.T);
                Site st = s.Sites[fr.Site];
                if (st.X < vx0 || st.X > vx1 || st.Y < vy0 || st.Y > vy1 || OnCool(fr.Site, now)) continue;
                int fp = 30 + rnd.Next(12); if (fp > bestPrio) { bestPrio = fp; best = Make(fr.Site, "FAULT  //  CONNECTOR " + (fr.Conn + 1), fr.Kind, Pal.Fault, now); }
            }
            // stations that matter at this moment
            int seen = 0;
            for (int i = 0; i < s.Sites.Length; i++)
            {
                int si = (i + (int)(now * 97.0)) % s.Sites.Length;
                Site st = s.Sites[si];
                if (st.X < vx0 || st.X > vx1 || st.Y < vy0 || st.Y > vy1) continue;
                if (++seen > 900) break;
                if (OnCool(si, now)) continue;
                int prio = 0; string title = "", text = ""; Color col = Pal.Pale;
                if (st.QN >= 3) { prio = 4; title = "QUEUE FORMING"; text = st.QN + " DRIVERS WAITING FOR A CONNECTOR"; col = Pal.Queued; }
                else if (st.Throttling && st.Fac < 0.88f && st.LoadKw > 60) { prio = 3; title = "LOAD MANAGEMENT"; text = "HOLDING BACK TO " + (int)(st.Fac * 100f) + "% OF WHAT THE CARS WANT"; col = Pal.Violet; }
                else if (st.Cn.Length >= 8 && st.Busy >= st.Cn.Length - st.Faults) { prio = 2; title = "FULL"; text = "ALL " + (st.Cn.Length - st.Faults) + " WORKING CONNECTORS IN USE"; col = Pal.Plugging; }
                else if (st.LoadKw > 150 && st.LoadKw > st.LimitKw * 0.7) { prio = 2; title = "PEAK LOAD"; text = (int)st.LoadKw + " KW OF " + (int)st.LimitKw + " KW AVAILABLE"; col = Pal.Dc; }
                prio = prio * 10 + rnd.Next(12);
                if (prio > 11 && prio > bestPrio) { bestPrio = prio; best = Make(si, title, text, col, now); }
            }
            if (best != null) { alerts.Add(best); alertCool[best.Site] = now + 70.0; lastAlertAt = now; }
        }

        bool OnCool(int site, double now) { double t; return alertCool.TryGetValue(site, out t) && now < t; }

        Alert Make(int site, string title, string text, Color col, double now)
        {
            Alert a = new Alert();
            Site st = s.Sites[site];
            a.Site = site; a.T0 = now; a.Title = title; a.Col = col;
            a.Text = Clip(st.Title, 26) + "  //  " + text;
            return a;
        }

        void DrawAlerts(Graphics g)
        {
            double now = Secs();
            float ms = Ms();
            // the busiest three, on the overview
            if (cur != null && cur.Kind == VAll && zn < 3f)
                for (int k = 0; k < 3; k++)
                {
                    if (top3[k] < 0) continue;
                    Site st = s.Sites[top3[k]];
                    PointF p = S(st.X, st.Y);
                    if (!On(p, 40f)) continue;
                    float pulse = (float)(0.5 + 0.5 * Math.Sin(now * 3.0 + k));
                    float r = (14f + 2.2f * (float)Math.Sqrt(st.Cn.Length)) * ms + 4f * pulse;
                    g.DrawEllipse(Ink.P(Pal.Af(0.9, Pal.Plugging), 2f), p.X - r, p.Y - r, r * 2f, r * 2f);
                    g.DrawEllipse(Ink.P(Pal.Af(0.35 * pulse, Pal.Plugging), 1.2f), p.X - r - 7f, p.Y - r - 7f, (r + 7f) * 2f, (r + 7f) * 2f);
                    string tag = "#" + (k + 1);
                    SizeF ts = g.MeasureString(tag, look.Mid);
                    g.FillRectangle(Ink.B(Pal.Af(0.8, Pal.Black)), p.X - ts.Width / 2f - 3f, p.Y - r - ts.Height - 2f, ts.Width + 6f, ts.Height);
                    Ink.T(g, tag, look.Mid, Pal.Plugging, p.X - ts.Width / 2f, p.Y - r - ts.Height - 2f);
                }
            // what is happening now
            foreach (Alert a in alerts)
            {
                Site st = s.Sites[a.Site];
                PointF p = S(st.X, st.Y);
                if (!On(p, 30f)) continue;
                double age = now - a.T0;
                float al = (float)(Pal.Smooth((float)(age / 0.5)) * (1.0 - Pal.Smooth((float)((age - (AlertLife - 1.2)) / 1.2))));
                if (al < 0.03f) continue;
                // a ring that spreads from the station
                float rr = 12f + (float)((age * 14.0) % 34.0);
                g.DrawEllipse(Ink.P(Pal.Af(0.8 * al * (1.0 - (rr - 12f) / 34f), a.Col), 2f), p.X - rr, p.Y - rr, rr * 2f, rr * 2f);
                g.DrawEllipse(Ink.P(Pal.Af(al, a.Col), 2f), p.X - 13f * ms, p.Y - 13f * ms, 26f * ms, 26f * ms);
                SizeF s1 = g.MeasureString(a.Title, look.Small), s2 = g.MeasureString(a.Text, look.Tiny);
                float bw = Math.Max(s1.Width, s2.Width) + 26f, bh = s1.Height + s2.Height + 8f;
                if (!a.Placed)
                {
                    float[][] offs = { new float[] { 46f, -80f }, new float[] { 46f, 34f }, new float[] { -46f - bw, -80f }, new float[] { -46f - bw, 34f }, new float[] { 70f, -150f }, new float[] { -70f - bw, 90f }, new float[] { 20f, 110f } };
                    foreach (float[] o in offs)
                    {
                        RectangleF r = new RectangleF(p.X + o[0], p.Y + o[1], bw, bh);
                        if (r.Left < 8f || r.Right > W - 8f || r.Top < 8f || r.Bottom > H - 8f) continue;
                        bool free = true;
                        foreach (RectangleF t in taken) if (t.IntersectsWith(r)) { free = false; break; }
                        if (free) { a.OffX = o[0]; a.OffY = o[1]; a.W = bw; a.H = bh; a.Placed = true; break; }
                    }
                    if (!a.Placed) { a.T0 -= 99.0; continue; }
                }
                // the box stays where it was first put, relative to the station
                RectangleF b = new RectangleF(p.X + a.OffX, p.Y + a.OffY, a.W, a.H);
                float ex = a.OffX > 0f ? b.X : b.Right, ey = b.Y + b.Height / 2f;
                g.DrawLine(Ink.P(Pal.Af(0.8 * al, a.Col), 1.4f), p.X, p.Y, ex, ey);
                g.FillRectangle(Ink.B(Pal.Af(0.78 * al, Pal.Black)), b);
                g.DrawRectangle(Ink.P(Pal.Af(al, a.Col), 1.4f), b.X, b.Y, b.Width, b.Height);
                g.FillRectangle(Ink.B(Pal.Af(al, a.Col)), b.X, b.Y, 5f, b.Height);
                Ink.T(g, a.Title, look.Small, Pal.Af(al, a.Col), b.X + 14f, b.Y + 3f);
                Ink.T(g, a.Text, look.Tiny, Pal.Af(al, Pal.Pale), b.X + 14f, b.Y + 4f + s1.Height);
                taken.Add(b);
            }
        }
    }
}
