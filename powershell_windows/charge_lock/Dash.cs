// The other displays: the charging stations and the drivers as walls of live graphs and tables. Every chart is
// made from the same simulation as the map, so what the map shows (a station filling up, drivers queueing, a
// connector going down) shows up here a moment later, with units on every axis.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;

namespace ChargeLock
{
    // ====================================================================== the stations
    class StationsScene : DashScene
    {
        RectangleF[] kpi = new RectangleF[6];
        RectangleF rPow, rBy, rDonut, rMap, rFeed, rFlog, rOcpp;
        Plot pTop, pFreeP, pFaultP;
        readonly int[] topSites = new int[6];
        static readonly Color[] TopCols = { Color.FromArgb(255, 200, 70), Color.FromArgb(90, 230, 255), Color.FromArgb(120, 255, 150), Color.FromArgb(190, 140, 255), Color.FromArgb(255, 120, 200), Color.FromArgb(240, 240, 240) };
        readonly TrafficMap traffic = new TrafficMap();
        Plot pPow, pMsg;
        int[] kwOrder;
        DateTime nextSort = DateTime.MinValue;

        public StationsScene(SaverForm form) : base(form)
        {
            float kh = 76f, bodyTop = Top + kh + Gap, bodyH = Bottom - bodyTop;
            float hA = bodyH * 0.35f, hB = bodyH * 0.33f, hC = bodyH - hA - hB - 2f * Gap;
            for (int i = 0; i < 6; i++) kpi[i] = Cols(i * 2, i * 2 + 2, Top, kh);
            float yA = bodyTop, yB = yA + hA + Gap, yC = yB + hB + Gap;
            rPow = Cols(0, 6, yA, hA); rBy = Cols(6, 9, yA, hA); rDonut = Cols(9, 12, yA, hA);
            rMap = Cols(0, 5, yB, hB + Gap + hC);
            rFlog = Cols(5, 8, yB, hB); rOcpp = Cols(8, 12, yB, hB);
            rFeed = Cols(5, 12, yC, hC);
            pPow = new Plot(Inner(rPow, 58f, 34f, 14f, 26f), 0, 6, 240);
            pTop = new Plot(Inner(rFlog, 52f, 84f, 14f, 26f), 0, 400, 120);
            pFreeP = new Plot(new RectangleF(rFeed.X + 52f, rFeed.Y + 44f, rFeed.Width / 2f - 70f, rFeed.Height - 86f), 0, 100, 240);
            pFaultP = new Plot(new RectangleF(rFeed.X + rFeed.Width / 2f + 40f, rFeed.Y + 44f, rFeed.Width / 2f - 70f, rFeed.Height - 86f), 0, 400, 240);
            for (int i = 0; i < topSites.Length; i++) topSites[i] = -1;
            pMsg = new Plot(new RectangleF(rOcpp.X + 52f, rOcpp.Bottom - 74f, rOcpp.Width - 66f, 48f), 0, 100, 240);
            kwOrder = new int[Math.Max(4, Math.Min(Math.Min(12, s.Sites.Length), (int)((rBy.Height - 50f) / 17f)))];
            for (int i = 0; i < kwOrder.Length; i++) kwOrder[i] = -1;
        }

        protected override string TitleText() { return "CHARGING STATIONS  //  LIVE NETWORK  //  " + s.City.Name.ToUpperInvariant(); }

        static double NiceCeil(double v)
        {
            if (v <= 0) return 1;
            double step = NiceStep(v, 4);
            return Math.Ceiling(v / step) * step;
        }

        // ------------------------------------------------------------------ the still parts

        protected override void PaintChrome(Graphics g)
        {
            Panel(g, rPow, "CHARGING POWER BY KIND, MW  (DASHED: WHAT THE CARS WANT)");
            Panel(g, rBy, "POWER BY STATION NOW, KW");
            Panel(g, rDonut, "CONNECTOR STATUS");
            Panel(g, rMap, "EVERY DRIVER, LIVE  (BLUE: ON THE ROAD, CYAN: ON THE WAY TO A STATION, ORANGE: WAITING, GREEN: CHARGING)");
            Panel(g, rFeed, "FREE CHARGE POINTS (LEFT)   OUT OF SERVICE, CHARGE POINTS (RIGHT)");
            Panel(g, rFlog, "THE SIX BUSIEST STATIONS, KW NOW");
            Panel(g, rOcpp, "OCPP STREAM, MESSAGES PER SECOND");
        }

        // ------------------------------------------------------------------ the live parts

        protected override void PaintLive(Graphics g)
        {
            DateTime now = DateTime.UtcNow;
            if (now >= nextSort) { nextSort = now.AddSeconds(2); SortAll(); }
            int inUse = s.ChargingNow + s.PluggingNow;
            KpiTile(g, kpi[0], "STATIONS ONLINE", N0(s.StationsOnline), "OF " + N0(s.Sites.Length), Pal.Pale, null, 0);
            KpiTile(g, kpi[1], "CHARGE POINTS IN USE", N0(inUse), "OF " + N0(s.ConnTotal), Pal.Charging, s.sActive, 90);
            KpiTile(g, kpi[2], "POWER DELIVERED", F2(s.ChargeKw / 1000.0), "MW", Pal.Plugging, s.sKw, 90);
            KpiTile(g, kpi[3], "DELIVERED, LAST 24 H", F1(s.Kwh24 / 1000.0), "MWH", Pal.Cyan, null, 0);
            KpiTile(g, kpi[4], "CHARGE POINTS FREE", N0(s.ConnTotal > 0 ? s.FreeNow * 100.0 / s.ConnTotal : 0), "%", s.FreeNow * 5 < s.ConnTotal ? Pal.Queued : Pal.Free, s.sFree, 90);
            KpiTile(g, kpi[5], "OUT OF SERVICE", N0(s.FaultsNow), "CHARGE POINTS", s.FaultsNow > 0 ? Pal.Fault : Pal.Free, s.sFault, 90);
            Gfx.Part(g, delegate { DrawPower(g); });
            Gfx.Part(g, delegate { DrawBySite(g); });
            Gfx.Part(g, delegate { DrawDonut(g); });
            Gfx.Part(g, delegate { traffic.Draw(g, Inset(rMap), s, look, 0); });
            Gfx.Part(g, delegate { DrawFreeFault(g); });
            Gfx.Part(g, delegate { DrawTop(g); });
            Gfx.Part(g, delegate { DrawOcpp(g); });
        }

        void SortAll()
        {
            Fill(kwOrder, delegate (Site a, Site b) { return (b.LoadKw + b.Queue.Count * 0.01).CompareTo(a.LoadKw + a.Queue.Count * 0.01); });
        }

        void Fill(int[] into, Comparison<Site> cmp)
        {
            List<int> idx = new List<int>();
            for (int i = 0; i < s.Sites.Length; i++) idx.Add(i);
            idx.Sort(delegate (int a, int b) { return cmp(s.Sites[a], s.Sites[b]); });
            for (int i = 0; i < into.Length; i++) into[i] = i < idx.Count ? idx[i] : -1;
        }

        void DrawPower(Graphics g)
        {
            float lo, hi;
            s.sDemand.Range(240, out lo, out hi);
            float h2, h3; s.sAc.Range(240, out lo, out h2); s.sDc.Range(240, out lo, out h3);
            double top = NiceCeil(Math.Max(0.5, Math.Max(hi, h2 + h3) * 1.2));
            pPow.Hi = top;
            AxisY(g, pPow, 4, delegate (double v) { return F1(v); });
            AxisTime(g, pPow, 5);
            Stack(g, pPow, new Series[] { s.sAc, s.sDc }, new Color[] { Pal.Ac, Pal.Dc });
            Line(g, pPow, s.sDemand, Pal.Amber, 1.6f, false, true);
            float lx = pPow.R.Left + 8f, ly = pPow.R.Top + 2f;
            g.FillRectangle(Ink.B(Pal.Ac), lx, ly + 3f, 10f, 10f); Ink.T(g, "AC  " + F2(s.AcKw / 1000.0) + " MW", look.Lab, Pal.Pale, lx + 14f, ly + 1f);
            g.FillRectangle(Ink.B(Pal.Dc), lx + 120f, ly + 3f, 10f, 10f); Ink.T(g, "DC FAST  " + F2(s.DcKw / 1000.0) + " MW", look.Lab, Pal.Pale, lx + 134f, ly + 1f);
            g.FillRectangle(Ink.B(Pal.Amber), lx + 280f, ly + 3f, 10f, 10f); Ink.T(g, "WANTED  " + F2(s.DemandKw / 1000.0) + " MW", look.Lab, Pal.Pale, lx + 294f, ly + 1f);
            double held = (s.DemandKw - s.ChargeKw) / 1000.0;
            Ink.R(g, held > 0.02 ? "STATION LIMITS HOLD BACK " + F2(held) + " MW" : "NO STATION AT ITS LIMIT", look.Tiny, held > 0.02 ? Pal.Violet : Pal.Muted, rPow.Right - 14f, rPow.Y + 9f);
        }

        void DrawBySite(Graphics g)
        {
            float rowH = (rBy.Height - 50f) / kwOrder.Length, x0 = rBy.X + 168f, x1 = rBy.Right - 56f;
            double mx = 50.0;
            foreach (int i in kwOrder) if (i >= 0) mx = Math.Max(mx, s.Sites[i].LoadKw);
            mx = NiceCeil(mx * 1.05);
            for (int r = 0; r < kwOrder.Length; r++)
            {
                if (kwOrder[r] < 0) continue;
                Site st = s.Sites[kwOrder[r]];
                float y = rBy.Y + 38f + r * rowH;
                double ac = 0, dc = 0;
                foreach (Conn c in st.Cn) if (c.Car != null && c.Car.State == 4) { if (c.Dc) dc += c.Kw; else ac += c.Kw; }
                Ink.T(g, Clip(st.Title, 22), look.Lab, Pal.Pale, rBy.X + 10f, y + 1f);
                float cw = x1 - x0;
                g.FillRectangle(Ink.B(Pal.A(36, Pal.Muted)), x0, y + 2f, cw, rowH - 6f);
                float wa = cw * (float)Math.Min(1.0, ac / mx), wd = cw * (float)Math.Min(1.0 - ac / mx, dc / mx);
                if (wa > 0.5f) g.FillRectangle(Ink.B(Pal.A(235, Pal.Ac)), x0, y + 2f, wa, rowH - 6f);
                if (wd > 0.5f) g.FillRectangle(Ink.B(Pal.A(235, Pal.Dc)), x0 + wa, y + 2f, wd, rowH - 6f);
                Ink.R(g, N0(st.LoadKw), look.Lab, Pal.Pale, rBy.Right - 10f, y + 1f);
            }
            Ink.R(g, "AXIS 0 TO " + N0(mx) + " KW", look.Lab, Pal.Muted, rBy.Right - 12f, rBy.Y + 10f);
        }

        void DrawDonut(Graphics g)
        {
            int total = s.ConnTotal;
            float cx = rDonut.X + rDonut.Width * 0.30f, cy = rDonut.Y + rDonut.Height * 0.50f + 6f, r = Math.Min(rDonut.Width * 0.24f, rDonut.Height * 0.36f);
            int ch = s.ChargingNow, fl = s.FaultsNow, pl = s.PluggingNow, fr = Math.Max(0, total - ch - fl - pl);
            int[] v = { ch, pl, fr, fl };
            Color[] c = { Pal.Charging, Pal.Plugging, Pal.Free, Pal.Fault };
            string[] nm = { "CHARGING", "PLUGGING IN", "FREE", "FAULT" };
            float a = -90f, w = r * 0.32f;
            for (int i = 0; i < 4; i++)
            {
                float sweep = total > 0 ? 360f * v[i] / total : 0f;
                if (sweep > 0.3f) Gfx.Arc(g, Ink.P(Pal.A(225, c[i]), w), cx - r, cy - r, r * 2f, r * 2f, a, Math.Max(0.6f, sweep - 1.2f));
                a += sweep;
            }
            Hud.Ticks(g, cx, cy, r + w * 0.5f + 12f, 72, 7f, Pal.Cyan, 0.8, 0.0);
            Gfx.Arc(g, Ink.P(Pal.A(200, Hud.Gold), 2f), cx - (r + w * 0.5f + 20f), cy - (r + w * 0.5f + 20f), (r + w * 0.5f + 20f) * 2f, (r + w * 0.5f + 20f) * 2f, (float)(Environment.TickCount / 40 % 360), 70f);
            Ink.C(g, N0(total > 0 ? (ch + pl) * 100.0 / total : 0) + "%", look.Kpi, Pal.Pale, cx, cy - 20f);
            Ink.C(g, "IN USE", look.Small, Pal.Muted, cx, cy + 12f);
            float lx = rDonut.X + rDonut.Width * 0.58f, ly = rDonut.Y + 34f;
            for (int i = 0; i < 4; i++)
            {
                g.FillRectangle(Ink.B(c[i]), lx, ly + i * 22f + 3f, 10f, 10f);
                Ink.T(g, nm[i], look.Small, Pal.Pale, lx + 16f, ly + i * 22f);
                Ink.R(g, N0(v[i]), look.Small, c[i], rDonut.Right - 14f, ly + i * 22f);
            }
            int dcAll = 0, dcUse = 0, acAll = 0, acUse = 0;
            foreach (Site st in s.Sites) foreach (Conn cn in st.Cn) { if (cn.Dc) { dcAll++; if (cn.Car != null) dcUse++; } else { acAll++; if (cn.Car != null) acUse++; } }
            float by = ly + 4 * 22f + 8f, bw = rDonut.Right - 14f - lx;
            Ink.T(g, "DC FAST", look.Lab, Pal.Dc, lx, by); Ink.R(g, dcUse + " / " + dcAll, look.Lab, Pal.Pale, rDonut.Right - 14f, by);
            g.FillRectangle(Ink.B(Pal.A(40, Pal.Muted)), lx, by + 16f, bw, 7f);
            g.FillRectangle(Ink.B(Pal.Dc), lx, by + 16f, Math.Max(1f, bw * dcUse / Math.Max(1, dcAll)), 7f);
            Ink.T(g, "AC", look.Lab, Pal.Ac, lx, by + 28f); Ink.R(g, acUse + " / " + acAll, look.Lab, Pal.Pale, rDonut.Right - 14f, by + 28f);
            g.FillRectangle(Ink.B(Pal.A(40, Pal.Muted)), lx, by + 44f, bw, 7f);
            g.FillRectangle(Ink.B(Pal.Ac), lx, by + 44f, Math.Max(1f, bw * acUse / Math.Max(1, acAll)), 7f);
        }






        // the busiest stations, each a line that scrolls: how much it is delivering
        void DrawTop(Graphics g)
        {
            for (int i = 0; i < topSites.Length; i++) topSites[i] = i < kwOrder.Length ? kwOrder[i] : -1;
            float hi = 100f;
            foreach (int si in topSites) if (si >= 0) { float lo, h; s.Sites[si].Hist.Range(120, out lo, out h); hi = Math.Max(hi, h); }
            pTop.Hi = NiceCeil(hi * 1.15);
            AxisY(g, pTop, 3, delegate (double v) { return N0(v); });
            for (int i = 0; i < topSites.Length; i++)
            {
                int si = topSites[i]; if (si < 0) continue;
                Line(g, pTop, s.Sites[si].Hist, TopCols[i], 1.8f, false, false);
                float lx = rFlog.X + 14f + (i % 2) * (rFlog.Width / 2f - 6f), ly = rFlog.Y + 32f + (i / 2) * 15f;
                g.FillRectangle(Ink.B(TopCols[i]), lx, ly + 3f, 8f, 8f);
                Ink.T(g, Clip(s.Sites[si].Title, 15) + "  " + N0(s.Sites[si].LoadKw), look.Lab, Pal.Pale, lx + 12f, ly);
            }
        }

        void DrawFreeFault(Graphics g)
        {
            AxisTime(g, pFreeP, 4); AxisTime(g, pFaultP, 4);
            float flo, fhi; s.sFree.Range(240, out flo, out fhi);
            double fpad = Math.Max(50.0, (fhi - flo) * 0.15);
            pFreeP.Lo = Math.Max(0.0, Math.Floor((flo - fpad) / 100.0) * 100.0); pFreeP.Hi = Math.Ceiling((fhi + fpad) / 100.0) * 100.0;
            AxisY(g, pFreeP, 3, delegate (double v) { return N0(v); });
            Line(g, pFreeP, s.sFree, Pal.Free, 2f, true, false);
            float lo, hi; s.sFault.Range(240, out lo, out hi);
            pFaultP.Hi = NiceCeil(Math.Max(10.0, hi * 1.3)); pFaultP.Lo = Math.Max(0.0, Math.Floor(lo * 0.8));
            AxisY(g, pFaultP, 3, delegate (double v) { return N0(v); });
            Line(g, pFaultP, s.sFault, Pal.Fault, 2f, true, false);
            Ink.R(g, N0(s.FreeNow), look.Tiny, Pal.Free, rFeed.X + rFeed.Width / 2f - 20f, rFeed.Y + 9f);
            Ink.R(g, N0(s.FaultsNow), look.Tiny, Pal.Fault, rFeed.Right - 14f, rFeed.Y + 9f);
        }

        void DrawOcpp(Graphics g)
        {
            int rows = (int)((rOcpp.Height - 120f) / 17f);
            int n = Math.Min(rows, s.Stream.Count);
            for (int i = 0; i < n; i++)
            {
                string line = s.Stream[s.Stream.Count - n + i];
                Ink.T(g, Clip(line, (int)((rOcpp.Width - 28f) / 8.1f)), look.Term, Pal.OfLine(line), rOcpp.X + 14f, rOcpp.Y + 30f + i * 17f);
            }
            float lo, hi; s.sMsgs.Range(240, out lo, out hi);
            pMsg.Hi = NiceCeil(Math.Max(10.0, hi * 1.2));
            AxisY(g, pMsg, 1, delegate (double v) { return N0(v); });
            AxisTime(g, pMsg, 3);
            Line(g, pMsg, s.sMsgs, Pal.Green, 1.8f, true, false);
            Ink.R(g, N0(s.MsgRate) + " MSG/S", look.Tiny, Pal.Green, rOcpp.Right - 14f, rOcpp.Y + 9f);
        }
    }

    // ====================================================================== the drivers
    class DriversScene : DashScene
    {
        RectangleF[] kpi = new RectangleF[6];
        RectangleF rSess, rQueue, rTable, rMap, rCurve, rWay, rDone;
        Plot pRoad;
        readonly TrafficMap traffic = new TrafficMap();
        Plot pAct, pPer, pQ, pW, pCurve;
        DateTime nextSort = DateTime.MinValue;
        List<Car> charging = new List<Car>(), onWay = new List<Car>();
        List<Site> queues = new List<Site>();

        public DriversScene(SaverForm form) : base(form)
        {
            float kh = 76f, bodyTop = Top + kh + Gap, bodyH = Bottom - bodyTop;
            float hA = bodyH * 0.35f, hB = bodyH * 0.31f, hC = bodyH - hA - hB - 2f * Gap;
            for (int i = 0; i < 6; i++) kpi[i] = Cols(i * 2, i * 2 + 2, Top, kh);
            float yA = bodyTop, yB = yA + hA + Gap, yC = yB + hB + Gap;
            rSess = Cols(0, 4, yA, hA); rQueue = Cols(4, 7, yA, hA); rTable = Cols(7, 12, yA, hA);
            rMap = Cols(0, 6, yB, hB + Gap + hC);
            rCurve = Cols(6, 9, yB, hB); rDone = Cols(9, 12, yB, hB);
            rWay = Cols(6, 12, yC, hC);
            float hs = (rSess.Height - 34f - 52f) / 2f;
            pAct = new Plot(new RectangleF(rSess.X + 52f, rSess.Y + 34f, rSess.Width - 66f, hs), 0, Math.Max(10, s.ConnTotal), 240);
            pPer = new Plot(new RectangleF(rSess.X + 52f, rSess.Y + 34f + hs + 30f, rSess.Width - 66f, hs - 6f), 0, 4, 240);
            pQ = new Plot(new RectangleF(rQueue.X + 52f, rQueue.Y + 34f, rQueue.Width - 66f, hs), 0, 10, 240);
            pW = new Plot(new RectangleF(rQueue.X + 52f, rQueue.Y + 34f + hs + 30f, rQueue.Width - 66f, hs - 6f), 0, 10, 240);
            pRoad = new Plot(Inner(rDone, 52f, 34f, 14f, 26f), 0, 100, 240);
            pCurve = new Plot(Inner(rCurve, 52f, 58f, 14f, 30f), 0, 150, 100);
        }

        protected override string TitleText() { return "ELECTRIC DRIVERS  //  LIVE  //  " + s.City.Name.ToUpperInvariant(); }

        static double NiceCeil(double v)
        {
            if (v <= 0) return 1;
            double step = NiceStep(v, 4);
            return Math.Ceiling(v / step) * step;
        }

        protected override void PaintChrome(Graphics g)
        {
            Panel(g, rSess, "DRIVERS CHARGING, AND SESSIONS STARTED PER MINUTE");
            Ink.T(g, "DRIVERS CHARGING NOW", look.Lab, Pal.Charging, pAct.R.Left + 6f, pAct.R.Top + 1f);
            Ink.T(g, "SESSIONS STARTED PER MINUTE (LAST 30 MIN)", look.Lab, Pal.Free, pPer.R.Left + 6f, pPer.R.Top + 1f);
            Panel(g, rQueue, "QUEUE AND WAITING TIME");
            Ink.T(g, "DRIVERS WAITING FOR A CONNECTOR", look.Lab, Pal.Queued, pQ.R.Left + 6f, pQ.R.Top + 1f);
            Ink.T(g, "AVERAGE WAIT, MINUTES", look.Lab, Pal.Plugging, pW.R.Left + 6f, pW.R.Top + 1f);
            Panel(g, rTable, "DRIVERS CHARGING NOW");
            Panel(g, rMap, "THE DRIVERS ON THEIR WAY TO A STATION AND AT THE STATIONS, LIVE");
            Panel(g, rCurve, "CHARGE CURVE OF THE FOLLOWED DRIVER");
            Panel(g, rWay, "DRIVERS ON THE WAY TO A STATION");
            Panel(g, rDone, "DRIVERS ON THE WAY TO A STATION, LIVE");
        }

        protected override void PaintLive(Graphics g)
        {
            DateTime now = DateTime.UtcNow;
            if (now >= nextSort) { nextSort = now.AddSeconds(1); SortAll(); }
            double avgKwh = 0; int dn = Math.Min(60, s.DoneList.Count);
            for (int i = s.DoneList.Count - dn; i < s.DoneList.Count; i++) avgKwh += s.DoneList[i].Kwh;
            avgKwh = dn > 0 ? avgKwh / dn : 0;
            KpiTile(g, kpi[0], "DRIVERS CHARGING", N0(s.ChargingNow), "OF " + N0(Sim.FleetDrivers), Pal.Charging, s.sActive, 90);
            KpiTile(g, kpi[1], "ON THE WAY", N0(s.Enroute), "DRIVERS", Pal.Cyan, s.sOnWay, 90);
            KpiTile(g, kpi[2], "WAITING IN A LINE", N0(s.QueuedNow), "DRIVERS", s.QueuedNow > 5 ? Pal.Queued : Pal.Pale, s.sQueue, 90);
            KpiTile(g, kpi[3], "AVERAGE WAIT", F1(s.AvgWaitMin), "MIN", s.AvgWaitMin > 5 ? Pal.Queued : Pal.Free, s.sWait, 90);
            KpiTile(g, kpi[4], "SESSIONS PER MINUTE", F2(s.PerMin), "", Pal.Free, s.sPerMin, 90);
            KpiTile(g, kpi[5], "AVERAGE SESSION", F1(avgKwh), "KWH", Pal.Plugging, null, 0);
            Gfx.Part(g, delegate { DrawSessions(g); });
            Gfx.Part(g, delegate { DrawQueue(g); });
            Gfx.Part(g, delegate { DrawTable(g); });
            Gfx.Part(g, delegate { traffic.Draw(g, Inset(rMap), s, look, 1); });
            Gfx.Part(g, delegate { DrawCurve(g); });
            Gfx.Part(g, delegate { DrawWay(g); });
            Gfx.Part(g, delegate { DrawRoadChart(g); });
        }

        void SortAll()
        {
            charging.Clear(); onWay.Clear(); queues.Clear();
            foreach (Car m in s.CarsCharging) charging.Add(m);
            foreach (Car m in s.Cars) { if (m.State == 1 && m.Path != null) onWay.Add(m); }
            charging.Sort(delegate (Car a, Car b) { return b.Kw.CompareTo(a.Kw); });
            onWay.Sort(delegate (Car a, Car b) { return s.RemainingM(a).CompareTo(s.RemainingM(b)); });
            foreach (Site st in s.Sites) if (st.QN > 0) queues.Add(st);
            queues.Sort(delegate (Site a, Site b) { return b.QN.CompareTo(a.QN); });
        }

        void DrawSessions(Graphics g)
        {
            AxisTime(g, pPer, 3);
            AxisY(g, pAct, 3, delegate (double v) { return N0(v); });
            Line(g, pAct, s.sActive, Pal.Charging, 2f, true, false);
            float lo, hi; s.sPerMin.Range(240, out lo, out hi);
            pPer.Hi = NiceCeil(Math.Max(1.0, hi * 1.2));
            AxisY(g, pPer, 2, delegate (double v) { return F1(v); });
            Line(g, pPer, s.sPerMin, Pal.Free, 2f, true, false);
            Ink.R(g, N0(s.ChargingNow), look.Tiny, Pal.Charging, rSess.Right - 14f, pAct.R.Top + 1f);
            Ink.R(g, F2(s.PerMin), look.Tiny, Pal.Free, rSess.Right - 14f, pPer.R.Top + 1f);
        }

        void DrawRoadChart(Graphics g)
        {
            float lo, hi; s.sOnWay.Range(240, out lo, out hi);
            pRoad.Lo = Math.Max(0.0, Math.Floor(lo * 0.85)); pRoad.Hi = NiceCeil(Math.Max(10.0, hi * 1.1));
            AxisTime(g, pRoad, 4);
            AxisY(g, pRoad, 3, delegate (double v) { return N0(v); });
            Line(g, pRoad, s.sOnWay, Pal.Cyan, 2f, true, false);
            Ink.R(g, N0(s.Enroute), look.Tiny, Pal.Cyan, rDone.Right - 14f, rDone.Y + 9f);
        }

        void DrawQueue(Graphics g)
        {
            AxisTime(g, pW, 3);
            float lo, hi; s.sQueue.Range(240, out lo, out hi);
            pQ.Hi = NiceCeil(Math.Max(4.0, hi * 1.2));
            AxisY(g, pQ, 2, delegate (double v) { return N0(v); });
            Line(g, pQ, s.sQueue, Pal.Queued, 2f, true, false);
            s.sWait.Range(240, out lo, out hi);
            pW.Hi = NiceCeil(Math.Max(3.0, hi * 1.2));
            AxisY(g, pW, 2, delegate (double v) { return F1(v); });
            Line(g, pW, s.sWait, Pal.Plugging, 2f, true, false);
            Ink.R(g, N0(s.QueuedNow), look.Tiny, Pal.Queued, rQueue.Right - 14f, pQ.R.Top + 1f);
            Ink.R(g, F1(s.AvgWaitMin) + " MIN", look.Tiny, Pal.Plugging, rQueue.Right - 14f, pW.R.Top + 1f);
        }

        void DrawTable(Graphics g)
        {
            float x = rTable.X + 12f, y0 = rTable.Y + 32f, rowH = 17f;
            float cPlate = x, cModel = x + 92f, cSite = x + 232f, cKw = rTable.Right - 250f, cSoc = rTable.Right - 190f, cMin = rTable.Right - 12f;
            Ink.T(g, "PLATE", look.Lab, Pal.Muted, cPlate, y0); Ink.T(g, "CAR", look.Lab, Pal.Muted, cModel, y0); Ink.T(g, "STATION", look.Lab, Pal.Muted, cSite, y0);
            Ink.R(g, "KW", look.Lab, Pal.Muted, cKw + 30f, y0); Ink.T(g, "BATTERY", look.Lab, Pal.Muted, cSoc, y0); Ink.R(g, "MIN", look.Lab, Pal.Muted, cMin, y0);
            int rows = (int)((rTable.Height - 58f) / rowH);
            Ink.R(g, charging.Count + " CHARGING", look.Tiny, Pal.Charging, rTable.Right - 14f, rTable.Y + 9f);
            for (int r = 0; r < rows && r < charging.Count; r++)
            {
                Car m = charging[r];
                if (m.State != 4 || m.Site < 0 || m.Conn < 0) continue;
                Site st = s.Sites[m.Site]; Conn cn = st.Cn[m.Conn];
                float y = y0 + 20f + r * rowH;
                Ink.T(g, m.Plate, look.Lab, Pal.Pale, cPlate, y);
                Ink.T(g, Clip(m.Model, 16), look.Lab, Pal.Muted, cModel, y);
                Ink.T(g, Clip(st.Title, (int)((cKw - cSite - 40f) / 7.2f)) + " *" + (m.Conn + 1), look.Lab, Pal.Pale, cSite, y);
                Ink.R(g, N0(m.Kw), look.Lab, cn.Dc ? Pal.Dc : Pal.Ac, cKw + 30f, y);
                float bw = 100f;
                g.FillRectangle(Ink.B(Pal.A(36, Pal.Muted)), cSoc, y + 2f, bw, 10f);
                g.FillRectangle(Ink.B(Pal.A(230, Pal.Lerp(Pal.Fault, Pal.Free, m.Soc))), cSoc, y + 2f, Math.Max(1f, bw * m.Soc), 10f);
                g.FillRectangle(Ink.B(Pal.A(220, Pal.White)), cSoc + bw * m.Target - 1f, y, 2f, 14f);
                Ink.T(g, N0(m.Soc * 100.0) + "%", look.Lab, Pal.Pale, cSoc + bw + 6f, y);
                Ink.R(g, N0((s.SimSec - m.SessStart) / 60.0), look.Lab, Pal.Muted, cMin, y);
            }
        }




        void DrawCurve(Graphics g)
        {
            Car fc = s.Followed;
            if (fc == null || fc.Site < 0 || fc.Conn < 0 || fc.State < 3 || fc.State > 5)
            {
                Ink.T(g, fc == null ? "WAITING FOR A SESSION" : fc.Plate + " IS ON THE WAY", look.Small, Pal.Muted, rCurve.X + 14f, rCurve.Y + 40f);
                if (fc != null) Ink.T(g, "BATTERY " + N0(fc.Soc * 100.0) + "%", look.Small, Pal.Pale, rCurve.X + 14f, rCurve.Y + 62f);
                return;
            }
            Site st = s.Sites[fc.Site]; Conn cn = st.Cn[fc.Conn];
            double cap = Math.Min(cn.MaxKw, cn.Dc ? fc.VMax : fc.AcMax);
            pCurve.Hi = Math.Max(10.0, Math.Ceiling(cap * 1.15 / 10.0) * 10.0);
            pCurve.Lo = 0;
            AxisY(g, pCurve, 3, delegate (double v) { return N0(v); });
            for (int i = 0; i <= 10; i += 2) Ink.C(g, (i * 10) + "%", look.Lab, Pal.Muted, pCurve.R.Left + pCurve.R.Width * i / 10f, pCurve.R.Bottom + 4f);
            Car tmp = new Car(); tmp.VMax = fc.VMax; tmp.AcMax = fc.AcMax; tmp.Taper = fc.Taper;
            List<PointF> exp = new List<PointF>();
            for (int i = 0; i <= 60; i++)
            {
                tmp.Soc = i / 60f * fc.Target;
                exp.Add(new PointF(pCurve.R.Left + pCurve.R.Width * tmp.Soc, pCurve.Y(Sim.CarDemand(tmp, cn))));
            }
            Pen d = new Pen(Pal.A(150, Pal.Amber), 1.4f); d.DashPattern = new float[] { 4f, 3f };
            g.DrawLines(d, exp.ToArray()); d.Dispose();
            List<PointF> trace = s.Trace;
            if (trace.Count > 1)
            {
                PointF[] pts = new PointF[trace.Count];
                for (int i = 0; i < pts.Length; i++) pts[i] = new PointF(pCurve.R.Left + pCurve.R.Width * trace[i].X, pCurve.Y(trace[i].Y));
                g.DrawLines(Ink.P(Pal.Charging, 2.4f), pts);
            }
            float px = pCurve.R.Left + pCurve.R.Width * fc.Soc, py = pCurve.Y(fc.Kw);
            g.FillEllipse(Ink.B(Pal.White), px - 4f, py - 4f, 8f, 8f);
            g.DrawEllipse(Ink.P(Pal.A(160, Pal.Charging), 1.5f), px - 8f, py - 8f, 16f, 16f);
            Ink.T(g, fc.Plate + "  " + st.Id + "*" + (fc.Conn + 1) + "  " + (cn.Dc ? "DC " : "AC ") + N0(cn.MaxKw) + " KW  " + N0(fc.CapKwh) + " KWH", look.Lab, Pal.Cyan, rCurve.X + 12f, rCurve.Y + 28f);
            Ink.T(g, N0(fc.Kw) + " KW  " + N0(fc.Soc * 100f) + "%", look.Tiny, Pal.Charging, pCurve.R.Left + 6f, pCurve.R.Top - 2f);
            Ink.R(g, st.Throttling ? "LOAD MANAGEMENT " + N0(st.Fac * 100f) + "%" : "FULL POWER", look.Tiny, st.Throttling ? Pal.Violet : Pal.Muted, rCurve.Right - 14f, rCurve.Y + 9f);
        }

        void DrawWay(Graphics g)
        {
            float x = rWay.X + 12f, y0 = rWay.Y + 32f, rowH = 17f;
            float cPlate = x, cSite = x + 96f, cEta = rWay.Right - 230f, cDist = rWay.Right - 160f, cSoc = rWay.Right - 100f;
            Ink.T(g, "PLATE", look.Lab, Pal.Muted, cPlate, y0); Ink.T(g, "HEADING FOR", look.Lab, Pal.Muted, cSite, y0);
            Ink.R(g, "ETA MIN", look.Lab, Pal.Muted, cEta + 60f, y0); Ink.R(g, "METRES", look.Lab, Pal.Muted, cDist + 50f, y0); Ink.T(g, "BATTERY", look.Lab, Pal.Muted, cSoc, y0);
            Ink.R(g, "CLOSEST " + onWay.Count + " OF " + N0(s.Enroute), look.Tiny, Pal.Cyan, rWay.Right - 14f, rWay.Y + 9f);
            int rows = (int)((rWay.Height - 58f) / rowH);
            for (int r = 0; r < rows && r < onWay.Count; r++)
            {
                Car m = onWay[r];
                if (m.Site < 0 || m.Path == null) continue;
                float y = y0 + 20f + r * rowH;
                Ink.T(g, m.Plate, look.Lab, Pal.Pale, cPlate, y);
                Ink.T(g, Clip(s.Sites[m.Site].Title, (int)((cEta - cSite - 30f) / 7.2f)), look.Lab, Pal.Pale, cSite, y);
                Ink.R(g, N0(Math.Ceiling(s.EtaMin(m))), look.Lab, Pal.Cyan, cEta + 60f, y);
                Ink.R(g, N0(s.RemainingM(m)), look.Lab, Pal.Muted, cDist + 50f, y);
                float bw = 60f;
                g.FillRectangle(Ink.B(Pal.A(36, Pal.Muted)), cSoc, y + 2f, bw, 10f);
                g.FillRectangle(Ink.B(Pal.A(230, Pal.Lerp(Pal.Fault, Pal.Free, m.Soc * 1.5))), cSoc, y + 2f, Math.Max(1f, bw * m.Soc), 10f);
                Ink.T(g, N0(m.Soc * 100.0) + "%", look.Lab, Pal.Pale, cSoc + bw + 6f, y);
            }
        }


    }
}
