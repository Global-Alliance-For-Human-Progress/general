// The map as a reporting dashboard: the whole country stays in view, and issues pop up on it (a connector fails, a queue
// forms, a station runs into its limit). Each one goes through the same steps: detected, diagnosed, then the control code fixes
// it by itself (a reset, a rollback, drivers sent to the next station, the limit raised). What the code cannot fix is handed to a
// technician, who is sent from the nearest depot and fixes it on site. A fixed connector really comes back in the simulation.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;

namespace ChargeLock
{
    class Issue
    {
        public int Id, Site, Conn, Type;      // type 0 connector fault, 1 queue, 2 load limit
        public string Kind, Step = "", Fix = "";
        public int State;                     // 0 detected, 1 diagnosing, 2 fixing by itself, 3 technician on the way, 4 technician on site, 5 solved
        public double T0, StateT0, Dur, Born;
        public bool ByCode = true;
        public int Depot = -1;
        public int Alt = -1;                  // the station the drivers are sent to
        public bool Applied;
        public PointF[] Route; public float[] Cum;   // the technician's way over the real roads (metres east/north) and the distance at each point
        public float RouteLen;
        public float OffX, OffY, W, H;
        public bool Placed;
    }

    partial class MapScene
    {
        readonly List<Issue> issues = new List<Issue>();
        readonly List<double> fixTimes = new List<double>();
        int issueNo = 1000, solvedByCode, solvedByTech, opened;
        double nextIssue, lastIssueT = -1.0, nextOpsScan;
        int[] depots;
        static readonly string[] StateText = { "DETECTED", "DIAGNOSING", "FIXING BY ITSELF", "TECHNICIAN ON THE WAY", "TECHNICIAN ON SITE", "SOLVED" };
        static readonly string[] FaultFixes = { "OCPP RESET SENT", "CONNECTOR UNLOCK SENT", "FIRMWARE ROLLBACK TO 2.6.4", "METER RESTARTED", "CHARGE POINT RE-AUTHORISED", "CONTACTOR CYCLED" };

        void PickDepots()
        {
            // the depots are among the biggest stations, a good way apart
            List<int> big = new List<int>();
            for (int i = 0; i < s.Sites.Length; i++) big.Add(i);
            big.Sort(delegate (int a, int b) { return s.Sites[b].Cn.Length.CompareTo(s.Sites[a].Cn.Length); });
            if (big.Count > 150) big.RemoveRange(150, big.Count - 150);
            List<int> pick = new List<int>();
            if (big.Count > 0) pick.Add(big[0]);
            while (pick.Count < 6 && pick.Count < big.Count)
            {
                int bestI = -1; float bestD = -1f;
                foreach (int c in big)
                {
                    float md = float.MaxValue;
                    foreach (int p in pick) { float dx = s.Sites[c].X - s.Sites[p].X, dy = s.Sites[c].Y - s.Sites[p].Y; md = Math.Min(md, dx * dx + dy * dy); }
                    if (md > bestD) { bestD = md; bestI = c; }
                }
                pick.Add(bestI);
            }
            depots = pick.ToArray();
        }

        int NearestDepot(int site)
        {
            int best = 0; float bd = float.MaxValue;
            for (int i = 0; i < depots.Length; i++) { float dx = s.Sites[depots[i]].X - s.Sites[site].X, dy = s.Sites[depots[i]].Y - s.Sites[site].Y, d = dx * dx + dy * dy; if (d < bd) { bd = d; best = i; } }
            return best;
        }

        const float TechSpeed = 22f;   // metres a second on the road (80 km/h on average, motorways and villages)

        // the way a technician takes from the depot to the station: over the real roads, at the speed of a van. Returns the
        // seconds it takes (at the speed of the day: real time unless it is made faster for a test).
        double PlanTechnician(Issue i)
        {
            Site d = s.Sites[depots[i.Depot]], st = s.Sites[i.Site];
            List<PointF> pts = new List<PointF>();
            pts.Add(new PointF(d.X, d.Y));
            int a = s.G.Nearest(d.X, d.Y, 1, true), b = s.G.Nearest(st.X, st.Y, 1, true);
            List<int> path = a >= 0 && b >= 0 ? s.G.Path(a, b, 1) : null;
            if (path != null) foreach (int n in path) pts.Add(new PointF(s.G.NX[n], s.G.NY[n]));
            pts.Add(new PointF(st.X, st.Y));
            i.Route = pts.ToArray();
            i.Cum = new float[i.Route.Length];
            for (int k = 1; k < i.Route.Length; k++) { float dx = i.Route[k].X - i.Route[k - 1].X, dy = i.Route[k].Y - i.Route[k - 1].Y; i.Cum[k] = i.Cum[k - 1] + (float)Math.Sqrt(dx * dx + dy * dy); }
            i.RouteLen = i.Cum[i.Cum.Length - 1];
            if (path == null) i.RouteLen *= 1.4f;   // no road found: a detour as long as a road usually makes
            return Math.Max(20.0, Math.Min(2700.0, i.RouteLen / TechSpeed / s.Speed + 10.0));
        }

        // seconds as 45 S or 12:30
        static string Span(double sec)
        {
            int n = (int)sec;
            return n < 100 ? n + " S" : (n / 60) + ":" + (n % 60).ToString("00");
        }

        // where the technician is, as a share (0 to 1) of the way
        static PointF RoutePoint(Issue i, float u)
        {
            float want = Math.Max(0f, Math.Min(1f, u)) * i.Cum[i.Cum.Length - 1];
            for (int k = 1; k < i.Route.Length; k++)
                if (i.Cum[k] >= want || k == i.Route.Length - 1)
                {
                    float seg = Math.Max(0.001f, i.Cum[k] - i.Cum[k - 1]), t = Math.Max(0f, Math.Min(1f, (want - i.Cum[k - 1]) / seg));
                    return new PointF(i.Route[k - 1].X + (i.Route[k].X - i.Route[k - 1].X) * t, i.Route[k - 1].Y + (i.Route[k].Y - i.Route[k - 1].Y) * t);
                }
            return i.Route[i.Route.Length - 1];
        }

        // another station with room, near the one with the queue
        int NearbyFree(int site)
        {
            Site a = s.Sites[site]; int best = -1; float bd = float.MaxValue;
            for (int i = 0; i < s.Sites.Length; i += 1)
            {
                if (i == site) continue;
                Site b = s.Sites[i];
                if (b.QN > 0 || b.Cn.Length < 2 || b.Busy + b.Faults >= b.Cn.Length) continue;
                float dx = b.X - a.X, dy = b.Y - a.Y, d = dx * dx + dy * dy;
                if (d < bd && d > 800f * 800f) { bd = d; best = i; }
            }
            return best;
        }

        bool IssueNear(int site)
        {
            Site a = s.Sites[site];
            foreach (Issue i in issues) { Site b = s.Sites[i.Site]; float dx = b.X - a.X, dy = b.Y - a.Y; if (i.Site == site || dx * dx + dy * dy < 9000f * 9000f) return true; }
            return false;
        }

        void NewIssue(int site, int conn, int type, string kind)
        {
            Issue i = new Issue(); double now = Secs();
            i.Id = ++issueNo; i.Site = site; i.Conn = conn; i.Type = type; i.Kind = kind; i.T0 = now; i.Born = now; i.StateT0 = now; i.State = 0; i.Dur = 1.4 + rnd.NextDouble() * 1.2;
            i.Step = "SIGNAL RECEIVED";
            // what the code can fix: faults mostly (and not always), queues and limits nearly always
            i.ByCode = type == 0 ? rnd.NextDouble() < 0.7 : rnd.NextDouble() < 0.93;
            // a technician needs real time to get there, so only a few can be on the road at once; the rest the code has to manage
            int techs = 0; foreach (Issue o in issues) if (!o.ByCode && o.State < 5) techs++;
            if (techs >= 3) i.ByCode = true;
            issues.Add(i); opened++;
        }

        void SetState(Issue i, int state, double dur, string step)
        {
            i.State = state; i.StateT0 = Secs(); i.Dur = dur; i.Step = step;
        }

        // the simulation really gets the connector back
        void Repair(Issue i)
        {
            if (i.Applied || i.Type != 0) { i.Applied = true; return; }
            i.Applied = true;
            Site st = s.Sites[i.Site];
            if (i.Conn >= 0 && i.Conn < st.Cn.Length && st.Cn[i.Conn].State == 2) st.Cn[i.Conn].FaultUntil = s.SimSec;
        }

        void StepOps()
        {
            double now = Secs();
            if (depots == null && s.Sites.Length > 0) PickDepots();
            // the ones in progress
            for (int n = 0; n < issues.Count; n++)
            {
                Issue i = issues[n]; double t = now - i.StateT0;
                switch (i.State)
                {
                    case 0: if (t >= i.Dur) SetState(i, 1, 2.0 + rnd.NextDouble() * 1.6, i.Type == 0 ? "READING STATUS AND LOGS" : i.Type == 1 ? "LOOKING FOR ROOM NEARBY" : "READING THE LOAD"); break;
                    case 1:
                        if (t >= i.Dur)
                        {
                            if (i.Type == 0) i.Fix = FaultFixes[rnd.Next(FaultFixes.Length)];
                            else if (i.Type == 1) { i.Alt = NearbyFree(i.Site); i.Fix = i.Alt >= 0 ? "SENDING DRIVERS TO " + Clip(s.Sites[i.Alt].Title, 22) : "RAISING THE POWER PER CAR"; }
                            else i.Fix = "RAISING THE LIMIT, REBALANCING";
                            SetState(i, 2, 2.6 + rnd.NextDouble() * 2.0, i.Fix);
                        }
                        break;
                    case 2:
                        if (t >= i.Dur)
                        {
                            if (i.ByCode) { Repair(i); solvedByCode++; fixTimes.Add(now - i.Born); SetState(i, 5, 4.5, "SOLVED BY THE CONTROL CODE: " + i.Fix); }
                            else { i.Depot = NearestDepot(i.Site); double travel = PlanTechnician(i); SetState(i, 3, travel, "AUTO FIX FAILED, TECHNICIAN SENT"); }
                        }
                        break;
                    case 3: if (t >= i.Dur) SetState(i, 4, 3.0 + rnd.NextDouble() * 2.0, "REPAIRING ON SITE"); break;
                    case 4: if (t >= i.Dur) { Repair(i); solvedByTech++; fixTimes.Add(now - i.Born); SetState(i, 5, 4.5, "SOLVED BY A TECHNICIAN"); } break;
                    case 5: if (t >= i.Dur) { issues.RemoveAt(n); n--; } break;
                }
            }
            // new ones: a connector that has just failed, a queue, a station that has hit its limit
            if (now < nextOpsScan) return;
            nextOpsScan = now + 0.4;
            if (issues.Count >= 7 || now < nextIssue) return;
            foreach (FaultRec fr in s.Faults)
            {
                if (fr.T <= lastIssueT) continue;
                lastIssueT = Math.Max(lastIssueT, fr.T);
            }
            for (int tries = 0; tries < 40; tries++)
            {
                double r = rnd.NextDouble();
                if (r < 0.62 && s.Faults.Count > 0)
                {
                    FaultRec fr = s.Faults[s.Faults.Count - 1 - rnd.Next(Math.Min(20, s.Faults.Count))];
                    Site st = s.Sites[fr.Site];
                    if (fr.Conn >= st.Cn.Length || st.Cn[fr.Conn].State != 2 || IssueNear(fr.Site)) continue;
                    NewIssue(fr.Site, fr.Conn, 0, st.Id + "*" + (fr.Conn + 1) + "  " + Clip(fr.Kind, 22)); nextIssue = now + 1.4 + rnd.NextDouble() * 2.2; return;
                }
                int si = rnd.Next(s.Sites.Length); Site q = s.Sites[si];
                if (IssueNear(si)) continue;
                if (r < 0.82 && q.QN >= 2) { NewIssue(si, -1, 1, q.Id + "  QUEUE OF " + q.QN); nextIssue = now + 1.4 + rnd.NextDouble() * 2.2; return; }
                if (r >= 0.82 && q.Throttling && q.LoadKw > 60) { NewIssue(si, -1, 2, q.Id + "  AT ITS LIMIT, " + (int)q.LoadKw + " KW"); nextIssue = now + 1.4 + rnd.NextDouble() * 2.2; return; }
            }
            nextIssue = now + 1.0;
        }

        static Color StateColor(int st) { return st == 0 ? Pal.Fault : st == 1 ? Pal.Amber : st == 2 ? Pal.Cyan : st == 3 || st == 4 ? Pal.Violet : Pal.Free; }

        // the issues on the map: a marker on the station, a label, and the way a technician comes
        void DrawIssues(Graphics g)
        {
            double now = Secs();
            float ms = Ms();
            // the lines first
            foreach (Issue i in issues)
            {
                Site st = s.Sites[i.Site]; PointF p = S(st.X, st.Y);
                if (i.State == 2 && i.Alt >= 0)
                {
                    PointF q = S(s.Sites[i.Alt].X, s.Sites[i.Alt].Y);
                    using (Pen lp = new Pen(Pal.Af(0.8, Pal.Cyan), 1.6f)) { lp.DashStyle = DashStyle.Dash; lp.DashOffset = (float)(-now * 8.0); g.DrawLine(lp, p, q); }
                    g.FillEllipse(Ink.B(Pal.Cyan), q.X - 4f, q.Y - 4f, 8f, 8f);
                    float u = (float)((now * 0.8) % 1.0);
                    g.FillEllipse(Ink.B(Pal.White), p.X + (q.X - p.X) * u - 2.5f, p.Y + (q.Y - p.Y) * u - 2.5f, 5f, 5f);
                }
                if ((i.State == 3 || i.State == 4) && i.Depot >= 0)
                {
                    Site d = s.Sites[depots[i.Depot]]; PointF dp = S(d.X, d.Y);
                    float u = i.State == 4 ? 1f : (float)Math.Min(1.0, (now - i.StateT0) / i.Dur);
                    PointF tw = RoutePoint(i, u), tp = S(tw.X, tw.Y);
                    // the road it takes, the part still to go dashed and the part behind it solid
                    PointF[] way = new PointF[i.Route.Length];
                    for (int k = 0; k < way.Length; k++) way[k] = S(i.Route[k].X, i.Route[k].Y);
                    using (Pen lp = new Pen(Pal.Af(0.55, Pal.Violet), 1.6f)) { lp.DashStyle = DashStyle.Dash; g.DrawLines(lp, way); }
                    List<PointF> done = new List<PointF>(); done.Add(way[0]);
                    float want = u * i.Cum[i.Cum.Length - 1];
                    for (int k = 1; k < way.Length && i.Cum[k] < want; k++) done.Add(way[k]);
                    done.Add(tp);
                    if (done.Count > 1) g.DrawLines(Ink.P(Pal.Af(0.95, Pal.Violet), 2.4f), done.ToArray());
                    PointF[] tri = { new PointF(dp.X, dp.Y - 7f), new PointF(dp.X + 6f, dp.Y + 5f), new PointF(dp.X - 6f, dp.Y + 5f) };
                    g.FillPolygon(Ink.B(Pal.Af(0.9, Pal.Muted)), tri);
                    if (On(dp, 100f)) Ink.T(g, "DEPOT  " + Clip(d.Title, 14), look.Tiny, Pal.Af(0.8, Pal.Muted), dp.X + 9f, dp.Y - 7f);
                    g.FillRectangle(Ink.B(Pal.Violet), tp.X - 4.5f, tp.Y - 4.5f, 9f, 9f);
                    g.DrawRectangle(Ink.P(Pal.White, 1.2f), tp.X - 4.5f, tp.Y - 4.5f, 9f, 9f);
                    if (i.State == 3) Ink.T(g, "ETA " + Span(Math.Max(1.0, i.Dur - (now - i.StateT0))), look.Tiny, Pal.Violet, tp.X + 8f, tp.Y - 6f);
                }
            }
            foreach (Issue i in issues)
            {
                Site st = s.Sites[i.Site]; PointF p = S(st.X, st.Y);
                if (!On(p, 40f)) continue;
                Color c = StateColor(i.State);
                double age = now - i.StateT0;
                float pulse = (float)(0.5 + 0.5 * Math.Sin(now * 5.0 + i.Id));
                float r = (12f + (i.State == 5 ? (float)Math.Min(1.0, age / 0.7) * 16f : 3f * pulse)) * ms;
                float al = i.State == 5 ? (float)(1.0 - Pal.Smooth((float)((age - 2.8) / 1.7))) : 1f;
                if (al < 0.03f) continue;
                g.FillEllipse(Ink.B(Pal.Af(0.16 * al, c)), p.X - r, p.Y - r, r * 2f, r * 2f);
                g.DrawEllipse(Ink.P(Pal.Af(al, c), 2.2f), p.X - r, p.Y - r, r * 2f, r * 2f);
                if (i.State == 5) { g.DrawLine(Ink.P(Pal.Af(al, Pal.Free), 3f), p.X - 5f, p.Y, p.X - 1f, p.Y + 4f); g.DrawLine(Ink.P(Pal.Af(al, Pal.Free), 3f), p.X - 1f, p.Y + 4f, p.X + 6f, p.Y - 5f); }
                // the label, where there is room
                string l1 = "#" + i.Id + "  " + i.Kind, l2 = StateText[i.State] + "  //  " + i.Step;
                SizeF s1 = g.MeasureString(l1, look.Small), s2 = g.MeasureString(l2, look.Tiny);
                float bw = Math.Max(s1.Width, s2.Width) + 22f, bh = s1.Height + s2.Height + 6f;
                if (!i.Placed)
                {
                    float[][] offs = { new float[] { 24f, -40f }, new float[] { 24f, 22f }, new float[] { -24f - bw, -40f }, new float[] { -24f - bw, 22f }, new float[] { 40f, -90f }, new float[] { -40f - bw, 70f }, new float[] { 30f, 80f }, new float[] { -30f - bw, -90f } };
                    foreach (float[] o in offs)
                    {
                        RectangleF rc = new RectangleF(p.X + o[0], p.Y + o[1], bw, bh);
                        if (rc.Left < 8f || rc.Right > W - 8f || rc.Top < 8f || rc.Bottom > H - 8f) continue;
                        bool free = true;
                        foreach (RectangleF t in taken) if (t.IntersectsWith(rc)) { free = false; break; }
                        if (free) { i.OffX = o[0]; i.OffY = o[1]; i.W = bw; i.H = bh; i.Placed = true; taken.Add(rc); break; }
                    }
                    if (!i.Placed) { Ink.T(g, "#" + i.Id, look.Tiny, Pal.Af(al, c), p.X + 8f, p.Y - r - 14f); continue; }
                }
                RectangleF b = new RectangleF(p.X + i.OffX, p.Y + i.OffY, Math.Max(bw, i.W), i.H);
                float ex = i.OffX > 0f ? b.X : b.Right, ey = b.Y + b.Height / 2f;
                g.DrawLine(Ink.P(Pal.Af(0.7 * al, c), 1.2f), p.X, p.Y, ex, ey);
                Hud.Panel(g, b, c, al, 8f);
                Ink.T(g, l1, look.Small, Pal.Af(al, Pal.Pale), b.X + 12f, b.Y + 2f);
                Ink.T(g, l2, look.Tiny, Pal.Af(al, c), b.X + 12f, b.Y + 4f + s1.Height);
            }
        }

        // the panel on the right: what is open, how it is going, how it is being fixed
        void DrawOpsPanel(Graphics g)
        {
            float w = 430f, x = W - 36f - w, y = 376f, rh = 25f;
            int rows = 8;
            float h = 92f + rows * rh;
            Hud.Panel(g, x, y, w, h, Pal.Cyan, 1.0, 14f);
            Hud.Title(g, look.Tiny, "INCIDENT RESPONSE", Pal.Cyan, x + 12f, y + 8f, w, 1.0);
            int open = 0; foreach (Issue i in issues) if (i.State < 5) open++;
            double med = 0.0;
            if (fixTimes.Count > 0) { List<double> c = new List<double>(fixTimes); c.Sort(); med = c[c.Count / 2]; }
            int solved = solvedByCode + solvedByTech;
            Ink.T(g, "OPEN " + open + "   SOLVED " + solved + "   BY THE CODE " + (solved > 0 ? (int)(100.0 * solvedByCode / solved) : 100) + "%   MEDIAN FIX " + Span(med), look.Tiny, Pal.Pale, x + 12f, y + 28f);
            float bw = w - 24f; float codeW = solved > 0 ? bw * solvedByCode / solved : bw;
            g.FillRectangle(Ink.B(Pal.Af(0.9, Pal.Cyan)), x + 12f, y + 48f, codeW, 5f);
            g.FillRectangle(Ink.B(Pal.Af(0.9, Pal.Violet)), x + 12f + codeW, y + 48f, bw - codeW, 5f);
            Ink.T(g, "CODE", look.Tiny, Pal.Cyan, x + 12f, y + 56f); Ink.R(g, "TECHNICIANS", look.Tiny, Pal.Violet, x + w - 12f, y + 56f);
            List<Issue> list = new List<Issue>(issues);
            list.Sort(delegate (Issue a, Issue b2) { int c1 = a.State == 5 ? 1 : 0, c2 = b2.State == 5 ? 1 : 0; return c1 != c2 ? c1.CompareTo(c2) : a.Born.CompareTo(b2.Born); });
            double now = Secs();
            for (int k = 0; k < rows && k < list.Count; k++)
            {
                Issue i = list[k]; float ry = y + 76f + k * rh; Color c = StateColor(i.State);
                g.FillRectangle(Ink.B(c), x + 12f, ry + 2f, 4f, rh - 8f);
                Ink.T(g, "#" + i.Id + "  " + Clip(s.Sites[i.Site].Id, 10) + "  " + Clip(i.Type == 0 ? "FAULT" : i.Type == 1 ? "QUEUE" : "LIMIT", 6), look.Small, Pal.Pale, x + 24f, ry);
                Ink.R(g, StateText[i.State] + "  " + Span(now - i.Born), look.Tiny, c, x + w - 12f, ry + 2f);
            }
            if (list.Count == 0) Ink.T(g, "NOTHING OPEN", look.Small, Pal.Muted, x + 24f, y + 76f);
        }
    }
}
