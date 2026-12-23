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
        static readonly int[] FixCmd = { 0, 1, 6, 0, 3, 0 };   // the kind of remote command each fix is (Ops.cs: reset, unlock, firmware, trigger)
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
            Site es = s.Sites[site];
            s.Ev(SevOf(i), "ALARM", "#" + i.Id + "  " + (type == 0 ? es.Id + "*" + (conn + 1) : es.Id) + "  " + kind.Substring(kind.IndexOf("  ") + 2).Trim() + " RAISED");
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
            if (s.Sites.Length == 0) return;      // the empty network at the start: nothing can go wrong yet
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
                            s.Ev(Sev.Info, "CONTROL", "#" + i.Id + "  " + i.Fix);
                            s.CountCmd(i.Type == 0 ? FixCmd[Math.Max(0, Array.IndexOf(FaultFixes, i.Fix))] : 4, true);
                        }
                        break;
                    case 2:
                        if (t >= i.Dur)
                        {
                            if (i.ByCode) { Repair(i); solvedByCode++; fixTimes.Add(now - i.Born); SetState(i, 5, 4.5, "SOLVED BY THE CONTROL CODE: " + i.Fix); s.Ev(Sev.Ok, "CONTROL", "#" + i.Id + "  SOLVED BY THE CONTROL CODE IN " + Span(now - i.Born)); }
                            else { i.Depot = NearestDepot(i.Site); double travel = PlanTechnician(i); SetState(i, 3, travel, "AUTO FIX FAILED, TECHNICIAN SENT"); s.CountCmd(0, false); s.Ev(Sev.Crit, "DISPATCH", "#" + i.Id + "  AUTO FIX FAILED, TECHNICIAN SENT FROM " + Clip(s.Sites[depots[i.Depot]].Title, 18) + ", ETA " + Span(travel)); }
                        }
                        break;
                    case 3: if (t >= i.Dur) { SetState(i, 4, 3.0 + rnd.NextDouble() * 2.0, "REPAIRING ON SITE"); s.Ev(Sev.Info, "DISPATCH", "#" + i.Id + "  TECHNICIAN ON SITE AT " + s.Sites[i.Site].Id); } break;
                    case 4: if (t >= i.Dur) { Repair(i); solvedByTech++; fixTimes.Add(now - i.Born); SetState(i, 5, 4.5, "SOLVED BY A TECHNICIAN"); s.Ev(Sev.Ok, "DISPATCH", "#" + i.Id + "  SOLVED BY A TECHNICIAN IN " + Span(now - i.Born)); } break;
                    case 5: if (t >= i.Dur) { issues.RemoveAt(n); n--; } break;
                }
            }
            { int c0, w0, i0; OpenCounts(out c0, out w0, out i0); s.OpenCrit = c0; s.OpenWarn = w0; }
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

        // how serious an incident is: a connector that is out of service with a safety fault, or that needs a technician, is critical
        static int SevOf(Issue i)
        {
            if (i.State == 5) return Sev.Ok;
            if (i.Type == 2) return Sev.Info;
            if (i.Type == 1) return Sev.Warn;
            if (i.State >= 3 || i.Kind.Contains("GROUND") || i.Kind.Contains("OVERCURRENT") || i.Kind.Contains("TEMPERATURE")) return Sev.Crit;
            return Sev.Warn;
        }

        static Color StateColor(int st) { return st == 0 ? Pal.Fault : st == 1 ? Pal.Amber : st == 2 ? Pal.Cyan : st == 3 || st == 4 ? Pal.Violet : Pal.Free; }

        // how many are open, by severity
        void OpenCounts(out int crit, out int warn, out int info)
        {
            crit = 0; warn = 0; info = 0;
            foreach (Issue i in issues)
            {
                if (i.State >= 5) continue;
                int sv = SevOf(i);
                if (sv >= Sev.Crit) crit++; else if (sv == Sev.Warn) warn++; else info++;
            }
        }

        // short names for the table
        static string TypeName(Issue i) { return i.Type == 0 ? "FAULT" : i.Type == 1 ? "QUEUE" : "LIMIT"; }

        // where the callout of an incident goes: near the station, in the first place that is free
        bool PlaceCallout(Issue i, PointF p, float bw, float bh)
        {
            float[] dist = { 30f, 70f, 120f };
            double[] ang = { -0.6, 0.6, Math.PI + 0.6, Math.PI - 0.6, -1.4, 1.4, Math.PI + 1.4, Math.PI - 1.4, 0.0, Math.PI };
            foreach (float d in dist)
                foreach (double a in ang)
                {
                    float cx = p.X + d * (float)Math.Cos(a), cy = p.Y + d * (float)Math.Sin(a);
                    float ox = Math.Cos(a) >= 0 ? cx : cx - bw, oy = cy - bh / 2f;
                    RectangleF rc = new RectangleF(ox, oy, bw, bh);
                    if (rc.Left < 8f || rc.Right > W - 8f || rc.Top < 8f || rc.Bottom > H - 8f) continue;
                    RectangleF pad = new RectangleF(rc.X - 4f, rc.Y - 4f, rc.Width + 8f, rc.Height + 8f);
                    bool free = true;
                    foreach (RectangleF t in taken) if (t.IntersectsWith(pad)) { free = false; break; }
                    if (!free) continue;
                    i.OffX = rc.X - p.X; i.OffY = rc.Y - p.Y; i.W = bw; i.H = bh; i.Placed = true;
                    taken.Add(pad);
                    return true;
                }
            return false;
        }

        // the callouts that are placed keep their room, so that nothing else is drawn on them
        void ReserveCallouts()
        {
            foreach (Issue i in issues)
            {
                if (!i.Placed) continue;
                Site st = s.Sites[i.Site]; PointF p = S(st.X, st.Y);
                taken.Add(new RectangleF(p.X + i.OffX - 4f, p.Y + i.OffY - 4f, i.W + 8f, i.H + 8f));
            }
        }

        // the issues on the map: a marker on the station (a ring that stays until it is fixed), a callout for the few that matter most, and the way a technician comes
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
                    if (On(dp, 100f)) TextBox(g, "DEPOT " + Clip(d.Title, 14), look.Lab, Pal.Af(0.9, Pal.Muted), dp.X + 9f, dp.Y - 7f, 1f);
                    g.FillRectangle(Ink.B(Pal.Violet), tp.X - 4.5f, tp.Y - 4.5f, 9f, 9f);
                    g.DrawRectangle(Ink.P(Pal.White, 1.2f), tp.X - 4.5f, tp.Y - 4.5f, 9f, 9f);
                    if (i.State == 3) TextBox(g, "ETA " + Span(Math.Max(1.0, i.Dur - (now - i.StateT0))), look.Tiny, Pal.Violet, tp.X + 8f, tp.Y - 6f, 1f);
                }
            }
            // the callouts go to the newest that are still open, at most four at a time
            List<Issue> byNew = new List<Issue>(issues);
            byNew.Sort(delegate (Issue a, Issue b2) { int c1 = a.State == 5 ? 1 : 0, c2 = b2.State == 5 ? 1 : 0; if (c1 != c2) return c1.CompareTo(c2); int s1 = SevOf(a), s2 = SevOf(b2); return s1 != s2 ? s2.CompareTo(s1) : b2.Born.CompareTo(a.Born); });
            int callouts = 0;
            foreach (Issue i in byNew)
            {
                Site st = s.Sites[i.Site]; PointF p = S(st.X, st.Y);
                if (!On(p, 40f)) continue;
                int sv = SevOf(i); Color c = Sev.Col(sv);
                double age = now - i.StateT0, since = now - i.Born;
                float pulse = (float)(0.5 + 0.5 * Math.Sin(now * 4.0 + i.Id));
                float r = (11f + (i.State == 5 ? (float)Math.Min(1.0, age / 0.7) * 14f : 2.5f * pulse)) * ms;
                float al = i.State == 5 ? (float)(1.0 - Pal.Smooth((float)((age - 2.8) / 1.7))) : 1f;
                if (al < 0.03f) continue;
                g.FillEllipse(Ink.B(Pal.Af(0.14 * al, c)), p.X - r, p.Y - r, r * 2f, r * 2f);
                g.DrawEllipse(Ink.P(Pal.Af(al, c), 2f), p.X - r, p.Y - r, r * 2f, r * 2f);
                // a critical one sends out a ping now and then, until it is fixed
                if (sv >= Sev.Crit)
                {
                    float ph = (float)((now * 0.45 + i.Id * 0.37) % 1.0);
                    float rp = r + ph * 30f * ms;
                    g.DrawEllipse(Ink.P(Pal.Af(0.7 * (1f - ph), c), 1.4f), p.X - rp, p.Y - rp, rp * 2f, rp * 2f);
                }
                if (i.State == 5) { g.DrawLine(Ink.P(Pal.Af(al, Pal.Free), 3f), p.X - 5f, p.Y, p.X - 1f, p.Y + 4f); g.DrawLine(Ink.P(Pal.Af(al, Pal.Free), 3f), p.X - 1f, p.Y + 4f, p.X + 6f, p.Y - 5f); }
                // the callout, if there is still a place for it
                bool show = (i.State < 5 || age < 3.5) && callouts < 4;
                if (!show) i.Placed = false;              // only four callouts at a time; the others give back their room
                if (show && !i.Placed)
                {
                    float bw = Math.Max(250f, g.MeasureString("#" + i.Id + "  " + Clip(i.Kind, 38), look.Tiny).Width + 72f), bh = 42f;
                    if (!PlaceCallout(i, p, bw, bh)) show = false;
                }
                if (show) callouts++;
                if (!show)
                {
                    if (i.State < 5) TextBox(g, "#" + i.Id, look.Lab, Pal.Af(al, c), p.X + r + 3f, p.Y - 7f, 1f);
                    continue;
                }
                RectangleF b = new RectangleF(p.X + i.OffX, p.Y + i.OffY, i.W, i.H);
                float ex = i.OffX > 0f ? b.X : b.Right, ey = b.Y + b.Height / 2f;
                float fade = (float)Pal.Smooth((float)(since / 0.4)) * al;
                g.DrawLine(Ink.P(Pal.Af(0.7 * fade, c), 1.2f), p.X, p.Y, ex, ey);
                Hud.Panel(g, b, c, fade, 8f);
                Ui.SevTag(g, look, sv, b.X + 12f, b.Y + 5f, fade);
                Ink.T(g, "#" + i.Id + "  " + Clip(i.Kind, 38), look.Tiny, Pal.Af(fade, Pal.Pale), b.X + 54f, b.Y + 5f);
                string l2 = StateText[i.State] + (i.State == 3 ? "  ETA " + Span(Math.Max(1.0, i.Dur - age)) : i.State == 5 ? "" : "  " + Clip(i.Step, 24));
                Ink.T(g, Clip(l2, 46), look.Lab, Pal.Af(fade, c), b.X + 54f, b.Y + 23f);
            }
        }

        // the panel on the right: what is open and how serious it is, how it is being fixed, and what has just been solved
        void DrawOpsPanel(Graphics g)
        {
            RectangleF pr = rInc;
            float x = pr.X, y = pr.Y, w = pr.Width, rh = 22f;
            int rows = (int)((pr.Height - 104f) / rh);
            Hud.Panel(g, x, y, w, pr.Height, Pal.Cyan, 1.0, 14f);
            Hud.Title(g, look.Tiny, "INCIDENT RESPONSE", Pal.Cyan, x + 12f, y + 8f, w, 1.0);
            int crit, warn, info; OpenCounts(out crit, out warn, out info);
            Ui.Tag(g, look.Lab, "CRIT " + crit, Sev.Col(Sev.Crit), x + w - 14f - 3f * 46f, y + 8f, 44f, crit > 0 ? 1.0 : 0.45);
            Ui.Tag(g, look.Lab, "WARN " + warn, Sev.Col(Sev.Warn), x + w - 14f - 2f * 46f, y + 8f, 44f, warn > 0 ? 1.0 : 0.45);
            Ui.Tag(g, look.Lab, "INFO " + info, Sev.Col(Sev.Info), x + w - 14f - 46f, y + 8f, 44f, info > 0 ? 1.0 : 0.45);
            double med = 0.0;
            if (fixTimes.Count > 0) { List<double> c0 = new List<double>(fixTimes); c0.Sort(); med = c0[c0.Count / 2]; }
            int solved = solvedByCode + solvedByTech;
            int techs = 0; foreach (Issue i in issues) if ((i.State == 3 || i.State == 4)) techs++;
            Ink.T(g, "SOLVED " + solved + "   MEDIAN FIX " + Span(med) + "   MTTR " + (s.MttrMin > 0 ? Ui.N0(s.MttrMin) + " MIN" : "-") + "   TECHNICIANS " + techs + "/3", look.Lab, Pal.Muted, x + 14f, y + 32f);
            float bw = w - 28f; float codeW = solved > 0 ? bw * solvedByCode / solved : bw;
            g.FillRectangle(Ink.B(Pal.Af(0.9, Pal.Cyan)), x + 14f, y + 50f, codeW, 4f);
            g.FillRectangle(Ink.B(Pal.Af(0.9, Pal.Violet)), x + 14f + codeW, y + 50f, bw - codeW, 4f);
            Ink.T(g, "BY THE CODE " + (solved > 0 ? (int)(100.0 * solvedByCode / solved) : 100) + "%", look.Lab, Pal.Cyan, x + 14f, y + 57f);
            Ink.R(g, "BY TECHNICIANS " + (solved > 0 ? 100 - (int)(100.0 * solvedByCode / solved) : 0) + "%", look.Lab, Pal.Violet, x + w - 14f, y + 57f);
            float hy = y + 78f;
            float cSev = x + 24f, cId = x + 60f, cSite = x + 102f, cType = x + 184f, cState = x + w - 54f;
            Ink.T(g, "SEV", look.Lab, Pal.Muted, cSev, hy); Ink.T(g, "ID", look.Lab, Pal.Muted, cId, hy); Ink.T(g, "CHARGE POINT", look.Lab, Pal.Muted, cSite, hy); Ink.T(g, "TYPE", look.Lab, Pal.Muted, cType, hy);
            Ink.R(g, "STATE", look.Lab, Pal.Muted, cState, hy); Ink.R(g, "AGE", look.Lab, Pal.Muted, x + w - 14f, hy);
            g.DrawLine(Ink.P(Pal.Af(0.3, Pal.Muted), 1f), x + 12f, hy + 15f, x + w - 12f, hy + 15f);
            List<Issue> list = new List<Issue>(issues);
            list.Sort(delegate (Issue a, Issue b2) { int c1 = a.State == 5 ? 1 : 0, c2 = b2.State == 5 ? 1 : 0; if (c1 != c2) return c1.CompareTo(c2); int s1 = SevOf(a), s2 = SevOf(b2); return s1 != s2 ? s2.CompareTo(s1) : a.Born.CompareTo(b2.Born); });
            double now = Secs();
            for (int k = 0; k < rows && k < list.Count; k++)
            {
                Issue i = list[k]; float ry = hy + 20f + k * rh; int sv = SevOf(i); Color c = Sev.Col(sv);
                double born = now - i.Born;
                float slide = (float)(1.0 - Pal.Smooth((float)(born / 0.45))) * 60f;
                double al = Pal.Smooth((float)(born / 0.3));
                double fl = Ui.Flash(born);
                if (fl > 0.01) g.FillRectangle(Ink.B(Pal.Af(0.22 * fl, c)), x + 12f, ry - 2f, w - 24f, rh - 2f);
                g.FillRectangle(Ink.B(Pal.Af(al, c)), x + 14f + slide, ry, 4f, rh - 6f);
                Ink.T(g, Sev.Tag(sv), look.Lab, Pal.Af(al, c), cSev + slide, ry + 1f);
                Ink.T(g, "#" + i.Id, look.Small, Pal.Af(al, Pal.Pale), cId + slide, ry);
                Ink.T(g, Clip(s.Sites[i.Site].Id, 8) + (i.Conn >= 0 ? "*" + (i.Conn + 1) : ""), look.Small, Pal.Af(al, Pal.Pale), cSite + slide, ry);
                Ink.T(g, TypeName(i), look.Lab, Pal.Af(al, Pal.Muted), cType + slide, ry + 1f);
                Ink.R(g, StateText[i.State].Replace("TECHNICIAN ", "TECH. "), look.Lab, Pal.Af(al, c), cState + slide, ry + 1f);
                Ink.R(g, Span(now - i.Born), look.Lab, Pal.Af(al, Pal.Muted), x + w - 14f, ry + 1f);
            }
            if (list.Count == 0) Ink.T(g, "NOTHING OPEN", look.Small, Pal.Muted, x + 24f, hy + 22f);
        }
    }
}
