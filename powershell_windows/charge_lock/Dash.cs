// The other displays: the charging stations and the drivers as walls of live graphs and tables, laid out like the wall of a
// control room: the numbers of the day on top, then the operators, the cantons, the alarms, the OCPP traffic, the grid and the
// remote commands. Every chart is made from the same simulation as the map, so what the map shows (a station filling up,
// drivers queueing, a connector going down) shows up here a moment later, with units on every axis.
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
        RectangleF[] kpi = new RectangleF[8];
        RectangleF rPow, rOps, rCan, rDonut, rMap, rAlarm, rOcpp, rFlog, rGrid, rCmd;
        Plot pTop, pPow, pLat, pCmd, pThr;
        readonly int[] topSites = new int[6];
        static readonly Color[] TopCols = { Color.FromArgb(255, 200, 70), Color.FromArgb(90, 230, 255), Color.FromArgb(120, 255, 150), Color.FromArgb(190, 140, 255), Color.FromArgb(255, 120, 200), Color.FromArgb(240, 240, 240) };
        readonly TrafficMap traffic = new TrafficMap();
        int[] kwOrder, opOrder = new int[0], cnOrder = new int[0];
        DateTime nextSort = DateTime.MinValue;

        public StationsScene(SaverForm form) : base(form)
        {
            float kh = 76f, bodyTop = Top + kh + Gap, bodyH = Bottom - bodyTop;
            float hA = bodyH * 0.335f, hB = bodyH * 0.33f, hC = bodyH - hA - hB - 2f * Gap;
            float tw = (Right - Left - 7f * Gap) / 8f;
            for (int i = 0; i < 8; i++) kpi[i] = new RectangleF(Left + i * (tw + Gap), Top, tw, kh);
            float yA = bodyTop, yB = yA + hA + Gap, yC = yB + hB + Gap;
            rPow = Cols(0, 5, yA, hA); rOps = Cols(5, 8, yA, hA); rCan = Cols(8, 10, yA, hA); rDonut = Cols(10, 12, yA, hA);
            rMap = Cols(0, 4, yB, hB + Gap + hC);
            rAlarm = Cols(4, 8, yB, hB); rOcpp = Cols(8, 12, yB, hB);
            rFlog = Cols(4, 7, yC, hC); rGrid = Cols(7, 9, yC, hC); rCmd = Cols(9, 12, yC, hC);
            pPow = new Plot(Inner(rPow, 58f, 34f, 14f, 26f), 0, 6, 240);
            pTop = new Plot(Inner(rFlog, 52f, 84f, 14f, 26f), 0, 400, 120);
            pLat = new Plot(new RectangleF(rOcpp.X + 372f, rOcpp.Y + 64f, rOcpp.Width - 372f - 14f, 84f), 0, 200, 240);
            pThr = new Plot(new RectangleF(rGrid.X + 52f, rGrid.Y + rGrid.Height - 52f, rGrid.Width - 66f, 32f), 0, 100, 240);
            pCmd = new Plot(new RectangleF(rCmd.X + 52f, rCmd.Y + rCmd.Height - 32f, rCmd.Width - 66f, 20f), 0, 10, 240);
            for (int i = 0; i < topSites.Length; i++) topSites[i] = -1;
            kwOrder = new int[Math.Max(4, Math.Min(Math.Min(12, s.Sites.Length), 12))];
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
            Panel(g, rOps, "CHARGE POINT OPERATORS");
            Ink.T(g, "OPERATOR", look.Lab, Pal.Muted, rOps.X + 14f, rOps.Y + 30f);
            Ink.T(g, "POWER NOW", look.Lab, Pal.Muted, rOps.X + 140f, rOps.Y + 30f);
            Ink.R(g, "MW", look.Lab, Pal.Muted, rOps.Right - 70f, rOps.Y + 30f);
            Ink.R(g, "AVAIL.", look.Lab, Pal.Muted, rOps.Right - 14f, rOps.Y + 30f);
            Panel(g, rCan, "CANTONS, POWER NOW");
            Ink.T(g, "CANTON", look.Lab, Pal.Muted, rCan.X + 14f, rCan.Y + 30f);
            Ink.R(g, "MW", look.Lab, Pal.Muted, rCan.Right - 14f, rCan.Y + 30f);
            Panel(g, rDonut, "CONNECTOR STATUS AND POWER CLASS");
            Panel(g, rMap, "EVERY DRIVER, LIVE");
            Panel(g, rAlarm, "ALARMS AND EVENTS");
            Ink.T(g, "TIME", look.Lab, Pal.Muted, rAlarm.X + 14f, rAlarm.Y + 30f); Ink.T(g, "SEV.", look.Lab, Pal.Muted, rAlarm.X + 80f, rAlarm.Y + 30f);
            Ink.T(g, "SOURCE", look.Lab, Pal.Muted, rAlarm.X + 128f, rAlarm.Y + 30f); Ink.T(g, "MESSAGE", look.Lab, Pal.Muted, rAlarm.X + 204f, rAlarm.Y + 30f);
            Panel(g, rOcpp, "OCPP: MESSAGE MIX, LATENCY AND STREAM");
            Ink.T(g, "MESSAGES PER SECOND BY TYPE", look.Lab, Pal.Muted, rOcpp.X + 14f, rOcpp.Y + 30f);
            Ink.T(g, "ROUND TRIP, MS", look.Lab, Pal.Muted, rOcpp.X + 330f, rOcpp.Y + 30f);
            Panel(g, rFlog, "THE SIX BUSIEST STATIONS, KW NOW");
            Panel(g, rGrid, "GRID LOAD AND SITE LIMITS");
            Panel(g, rCmd, "REMOTE COMMANDS AND FIRMWARE");
            Ink.T(g, "COMMAND", look.Lab, Pal.Muted, rCmd.X + 14f, rCmd.Y + 30f); Ink.R(g, "SENT TODAY", look.Lab, Pal.Muted, rCmd.Right - 70f, rCmd.Y + 30f); Ink.R(g, "OK", look.Lab, Pal.Muted, rCmd.Right - 14f, rCmd.Y + 30f);
        }

        // ------------------------------------------------------------------ the live parts

        protected override void PaintLive(Graphics g)
        {
            DateTime now = DateTime.UtcNow;
            if (now >= nextSort) { nextSort = now.AddSeconds(2); SortAll(); }
            int inUse = s.ChargingNow + s.PluggingNow;
            KpiRoll(g, kpi[0], "STATIONS ONLINE", "s.on", s.StationsOnline, N0, "OF " + N0(s.Sites.Length), Pal.Pale, null, 0);
            KpiRoll(g, kpi[1], "AVAILABILITY", "s.av", s.Availability, F1, "%", s.Availability >= 99.0 ? Pal.Free : s.Availability >= 97.0 ? Pal.Amber : Pal.Fault, s.sAvail, 90);
            KpiRoll(g, kpi[2], "UTILISATION", "s.ut", s.Utilisation, F1, "%", Pal.Charging, s.sUtil, 90);
            KpiRoll(g, kpi[3], "POWER DELIVERED", "s.kw", s.ChargeKw / 1000.0, F2, "MW", Pal.Plugging, s.sKw, 90);
            KpiRoll(g, kpi[4], "ENERGY TODAY", "s.kwh", s.TodayKwh / 1000.0, Ui.F1, "MWH", Pal.Cyan, null, 0);
            KpiRoll(g, kpi[5], "REVENUE TODAY", "s.rev", s.TodayRev, N0, "CHF", Pal.Pale, null, 0);
            KpiRoll(g, kpi[6], "CO2 AVOIDED TODAY", "s.co2", s.TodayCo2T, Ui.F1, "T", Pal.EvGreen, null, 0);
            KpiRoll(g, kpi[7], "MEAN TIME TO REPAIR", "s.mt", s.MttrMin, N0, "MIN", Pal.Amber, null, 0);
            Gfx.Part(g, delegate { DrawPower(g); });
            Gfx.Part(g, delegate { DrawOperators(g); });
            Gfx.Part(g, delegate { DrawCantons(g); });
            Gfx.Part(g, delegate { DrawDonut(g); });
            Gfx.Part(g, delegate { RectangleF mi = Inset(rMap); float mh = Math.Min(mi.Height - 150f, mi.Width * (s.City.HalfH / s.City.HalfW) + 10f); traffic.Draw(g, new RectangleF(mi.X, mi.Y, mi.Width, mh), s, look, 0); DrawEnergyHours(g, new RectangleF(mi.X + 12f, mi.Y + mh + 8f, mi.Width - 24f, mi.Bottom - (mi.Y + mh + 8f) - 28f)); });
            Gfx.Part(g, delegate { EventTable(g, rAlarm, 48f, (int)((rAlarm.Height - 60f) / 19f), 19f); DrawAlarmCounts(g); });
            Gfx.Part(g, delegate { DrawOcpp(g); });
            Gfx.Part(g, delegate { DrawTop(g); });
            Gfx.Part(g, delegate { DrawGrid(g); });
            Gfx.Part(g, delegate { DrawCommands(g); });
        }

        // the energy delivered in each of the last 24 hours (the hour that is going on in amber)
        void DrawEnergyHours(Graphics g, RectangleF r)
        {
            if (r.Height < 60f) return;
            float ky = r.Y, kx = r.X;
            string[] kn = { "ON THE ROAD", "ON THE WAY", "WAITING", "CHARGING" };
            Color[] kc = { Color.FromArgb(140, 175, 220), Pal.Cyan, Pal.Queued, Pal.Charging };
            for (int i = 0; i < 4; i++) { g.FillRectangle(Ink.B(kc[i]), kx, ky + 3f, 8f, 8f); Ink.T(g, kn[i], look.Lab, Pal.Muted, kx + 12f, ky); kx += 12f + kn[i].Length * 6.6f + 18f; }
            // the hours that have been recorded (the first hours of a run are empty)
            int first = 0; while (first < 23 && s.HrKwh[s.SlotBack(23 - first)] <= 0f) first++;
            int n = 24 - first;
            Ink.T(g, "ENERGY DELIVERED PER HOUR, MWH, LAST " + n + " H", look.Lab, Pal.Muted, r.X, r.Y + 30f);
            Ink.R(g, "TODAY " + Ui.F1(Anim.Roll("d.today", s.TodayKwh / 1000.0)) + " MWH", look.Tiny, Pal.Cyan, r.Right, r.Y + 28f);
            RectangleF b = new RectangleF(r.X, r.Y + 66f, r.Width, r.Height - 66f - 16f);
            float mx = 1f; for (int i = first; i < 24; i++) mx = Math.Max(mx, s.HrKwh[s.SlotBack(23 - i)]);
            float bw = b.Width / n;
            for (int i = first; i < 24; i++)
            {
                float v = s.HrKwh[s.SlotBack(23 - i)];
                float h = b.Height * v / mx;
                bool nowH = i == 23;
                float bx = b.X + (i - first) * bw;
                g.FillRectangle(Ink.B(Pal.A(nowH ? 255 : 200, nowH ? Pal.Amber : Pal.Cyan)), bx + 2f, b.Bottom - h, bw - 4f, Math.Max(1f, h));
                if (n <= 12 || (i - first) % 3 == 0 || nowH) Ink.C(g, s.HourOfDayBack(23 - i).ToString("00"), look.Lab, Pal.Muted, bx + bw / 2f, b.Bottom + 3f);
                if (v > 0f && (i == 23 || (i - first) % 4 == 0)) Ink.C(g, N0(v / 1000.0), look.Lab, Pal.Pale, bx + bw / 2f, b.Bottom - h - 14f);
            }
            g.DrawLine(Ink.P(Pal.Af(0.3, Pal.Muted), 1f), b.X, b.Bottom, b.Right, b.Bottom);
        }

        void SortAll()
        {
            Fill(kwOrder, delegate (Site a, Site b) { return (b.LoadKw + b.Queue.Count * 0.01).CompareTo(a.LoadKw + a.Queue.Count * 0.01); });
            if (s.OpKw != null)
            {
                List<int> o = new List<int>(); for (int i = 0; i < Sim.OpNames.Length; i++) o.Add(i);
                o.Sort(delegate (int a, int b) { return s.OpKw[b].CompareTo(s.OpKw[a]); });
                opOrder = o.ToArray();
                List<int> c = new List<int>(); for (int i = 0; i < Sim.CantonCodes.Length; i++) c.Add(i);
                c.Sort(delegate (int a, int b) { return s.CnKw[b].CompareTo(s.CnKw[a]); });
                cnOrder = c.ToArray();
            }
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

        // the operators, the biggest first: how much power each delivers now and how many of its charge points work
        void DrawOperators(Graphics g)
        {
            if (s.OpKw == null || opOrder.Length == 0) return;
            int rows = Math.Min(opOrder.Length, (int)((rOps.Height - 56f) / 22f));
            double mx = 1.0; foreach (double v in s.OpKw) mx = Math.Max(mx, v);
            float y0 = rOps.Y + 48f, rh = (rOps.Height - 56f) / rows, bx = rOps.X + 140f, bw = rOps.Width - 140f - 124f;
            for (int k = 0; k < rows; k++)
            {
                int o = opOrder[k]; float y = y0 + k * rh;
                double kw = Anim.Roll("d.op" + o, s.OpKw[o], 3.0);
                bool other = o == Sim.OpNames.Length - 1;
                Ink.T(g, Sim.OpNames[o], look.Lab, other ? Pal.Muted : Pal.Pale, rOps.X + 14f, y + 3f);
                Ui.Bar(g, bx, y + 4f, bw, rh - 9f, kw / mx, other ? Pal.Muted : Pal.Charging);
                Ink.R(g, F2(kw / 1000.0), look.Lab, Pal.Pale, rOps.Right - 64f, y + 3f);
                double av = s.OpConn[o] > 0 ? 100.0 * (s.OpConn[o] - s.OpFault[o]) / s.OpConn[o] : 100.0;
                Ink.R(g, F1(av) + "%", look.Lab, av >= 99.0 ? Pal.Free : av >= 97.5 ? Pal.Amber : Pal.Fault, rOps.Right - 14f, y + 3f);
            }
        }

        void DrawCantons(Graphics g)
        {
            if (s.CnKw == null || cnOrder.Length == 0) return;
            int rows = Math.Min(cnOrder.Length, (int)((rCan.Height - 56f) / 20f));
            double mx = 1.0; foreach (double v in s.CnKw) mx = Math.Max(mx, v);
            float y0 = rCan.Y + 48f, rh = (rCan.Height - 56f) / rows, bx = rCan.X + 50f, bw = rCan.Width - 50f - 70f;
            for (int k = 0; k < rows; k++)
            {
                int c = cnOrder[k]; float y = y0 + k * rh;
                double kw = Anim.Roll("d.cn" + c, s.CnKw[c], 3.0);
                Ink.T(g, Sim.CantonCodes[c], look.Lab, Pal.Pale, rCan.X + 14f, y + 2f);
                Ui.Bar(g, bx, y + 3f, bw, rh - 8f, kw / mx, s.CnFault[c] > s.CnConn[c] * 0.015 ? Pal.Amber : Pal.Ac);
                Ink.R(g, F2(kw / 1000.0), look.Lab, Pal.Pale, rCan.Right - 14f, y + 2f);
            }
        }

        void DrawDonut(Graphics g)
        {
            int total = s.ConnTotal;
            float cx = rDonut.X + 70f, cy = rDonut.Y + 88f, r = 44f;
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
            Hud.Ticks(g, cx, cy, r + w * 0.5f + 8f, 54, 5f, Pal.Cyan, 0.8, 0.0);
            Ink.C(g, N0(Anim.Roll("d.use", s.Utilisation)) + "%", look.Mid, Pal.Pale, cx, cy - 16f);
            Ink.C(g, "IN USE", look.Lab, Pal.Muted, cx, cy + 6f);
            float lx = rDonut.X + 142f, ly = rDonut.Y + 46f;
            for (int i = 0; i < 4; i++)
            {
                g.FillRectangle(Ink.B(c[i]), lx, ly + i * 21f + 3f, 9f, 9f);
                Ink.T(g, nm[i], look.Lab, Pal.Pale, lx + 14f, ly + i * 21f + 1f);
                Ink.R(g, N0(v[i]), look.Lab, c[i], rDonut.Right - 14f, ly + i * 21f + 1f);
            }
            // the three classes of charge point: how many there are and how many are in use
            float by = rDonut.Y + 150f, crh = Math.Min(34f, (rDonut.Height - 150f - 26f) / 3f);
            Ink.T(g, "POWER CLASS", look.Lab, Pal.Muted, rDonut.X + 14f, by); Ink.R(g, "IN USE / ALL", look.Lab, Pal.Muted, rDonut.Right - 14f, by);
            Color[] cc = { Pal.Ac, Pal.Dc, Pal.Dc };
            for (int i = 0; i < 3; i++)
            {
                float y = by + 20f + i * crh;
                Ink.T(g, Sim.ClsNames[i], look.Lab, cc[i], rDonut.X + 14f, y);
                Ink.R(g, N0(s.ClsUse[i]) + " / " + N0(s.ClsConn[i]), look.Lab, Pal.Pale, rDonut.Right - 14f, y);
                Ui.Bar(g, rDonut.X + 14f, y + 16f, rDonut.Width - 28f, 7f, Anim.Roll("d.cls" + i, s.ClsConn[i] > 0 ? (double)s.ClsUse[i] / s.ClsConn[i] : 0.0), cc[i]);
            }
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
                Ink.T(g, Clip(s.Sites[si].Title, 18) + "  " + N0(s.Sites[si].LoadKw), look.Lab, Pal.Pale, lx + 12f, ly);
            }
        }

        // the counts of the alarms of the day, on the right of the title of the alarm panel
        void DrawAlarmCounts(Graphics g)
        {
            float x = rAlarm.Right - 14f;
            string[] t = { "WARN " + N0(s.Alarms24(Sev.Warn)), "CRIT " + N0(s.Alarms24(Sev.Crit)) };
            int[] sv = { Sev.Warn, Sev.Crit };
            for (int i = 0; i < 2; i++)
            {
                float w = 12f + t[i].Length * 6.6f;
                Ui.Tag(g, look.Lab, t[i], Sev.Col(sv[i]), x - w, rAlarm.Y + 7f, w, 1.0);
                x -= w + 6f;
            }
            Ink.R(g, "ALARMS, LAST 24 H", look.Lab, Pal.Muted, x, rAlarm.Y + 8f);
        }

        // the OCPP traffic: which messages there are, how long they take, and a few of them as they go by
        void DrawOcpp(Graphics g)
        {
            double mx = 1.0; foreach (double v in s.MsgMix) mx = Math.Max(mx, v);
            Color[] mc = { Pal.Charging, Pal.Muted, Pal.Amber, Pal.Free, Pal.Free, Pal.Cyan, Pal.Violet, Pal.Plugging };
            for (int i = 0; i < 8; i++)
            {
                float y = rOcpp.Y + 48f + i * 15f;
                double v = Anim.Roll("d.msg" + i, s.MsgMix[i], 3.0);
                Ink.T(g, Sim.MsgNames[i], look.Lab, Pal.Pale, rOcpp.X + 14f, y);
                Ui.Bar(g, rOcpp.X + 144f, y + 3f, 100f, 8f, v / mx, mc[i]);
                Ink.R(g, F1(v), look.Lab, Pal.Muted, rOcpp.X + 306f, y);
            }
            float lo, hi; s.sLat95.Range(240, out lo, out hi);
            pLat.Hi = NiceCeil(Math.Max(100.0, hi * 1.15));
            AxisY(g, pLat, 2, delegate (double v) { return N0(v); });
            AxisTime(g, pLat, 3);
            Line(g, pLat, s.sLat95, Pal.Amber, 1.6f, false, false);
            Line(g, pLat, s.sLat50, Pal.Green, 1.8f, true, false);
            Ink.T(g, "P50 " + N0(s.Lat50), look.Tiny, Pal.Green, rOcpp.X + 330f, rOcpp.Y + 46f);
            Ink.T(g, "P95 " + N0(s.Lat95), look.Tiny, Pal.Amber, rOcpp.X + 330f, rOcpp.Y + 62f);
            Ink.R(g, N0(Anim.Roll("d.mps", s.MsgRate)) + " MSG/S", look.Tiny, Pal.Green, rOcpp.Right - 14f, rOcpp.Y + 9f);
            // a few of the messages
            float top = rOcpp.Y + 186f;
            int rows = (int)((rOcpp.Bottom - top - 12f) / 16f);
            int n = Math.Min(rows, s.Stream.Count);
            for (int i = 0; i < n; i++)
            {
                string line = s.Stream[s.Stream.Count - n + i];
                Ink.T(g, Clip(line, (int)((rOcpp.Width - 28f) / 7.4f)), look.Small, Pal.OfLine(line), rOcpp.X + 14f, top + i * 16f);
            }
        }

        // how close the stations are to the limit of their supply connection
        void DrawGrid(Graphics g)
        {
            double load = Anim.Roll("d.gl", s.ChargeKw / 1000.0), lim = Anim.Roll("d.gm", s.LimitBusyKw / 1000.0);
            float x = rGrid.X + 14f, w = rGrid.Width - 28f;
            Ink.T(g, F1(load) + " MW", look.Mid, Pal.Plugging, x, rGrid.Y + 28f);
            Ink.R(g, "OF " + F1(lim) + " MW LIMITS", look.Lab, Pal.Muted, rGrid.Right - 14f, rGrid.Y + 34f);
            Ui.Bar(g, x, rGrid.Y + 56f, w, 9f, lim > 0 ? load / lim : 0.0, load > lim * 0.9 ? Pal.Violet : Pal.Plugging);
            Ink.T(g, "STATIONS BY SHARE OF THEIR LIMIT IN USE", look.Lab, Pal.Muted, x, rGrid.Y + 74f);
            string[] bn = { "<20", "20-40", "40-60", "60-80", "80-99", "LIMIT" };
            int mx = 1; for (int i = 0; i < 6; i++) mx = Math.Max(mx, s.LoadBins[i]);
            float bw = w / 6f, bTop = rGrid.Y + 110f, bH = Math.Max(30f, rGrid.Height - 198f);
            for (int i = 0; i < 6; i++)
            {
                double v = Anim.Roll("d.lb" + i, s.LoadBins[i]);
                float h = bH * (float)Math.Min(1.0, v / mx);
                Color c = i == 5 ? Pal.Violet : i == 4 ? Pal.Amber : Pal.Charging;
                g.FillRectangle(Ink.B(Pal.A(225, c)), x + i * bw + 3f, bTop + bH - h, bw - 6f, Math.Max(1f, h));
                Ink.C(g, N0(v), look.Lab, Pal.Pale, x + (i + 0.5f) * bw, bTop + bH - h - 14f);
                Ink.C(g, bn[i], look.Lab, Pal.Muted, x + (i + 0.5f) * bw, bTop + bH + 3f);
            }
            g.DrawLine(Ink.P(Pal.Af(0.3, Pal.Muted), 1f), x, bTop + bH, x + w, bTop + bH);
            Ink.T(g, "HELD BACK BY LOAD MANAGEMENT", look.Lab, Pal.Muted, x, pThr.R.Top - 16f);
            Ink.R(g, N0(s.ThrottledNow) + " STATIONS", look.Lab, Pal.Violet, rGrid.Right - 14f, pThr.R.Top - 16f);
            float tlo, thi; s.sThrottle.Range(240, out tlo, out thi);
            pThr.Hi = NiceCeil(Math.Max(10.0, thi * 1.2)); pThr.Lo = 0;
            AxisY(g, pThr, 1, delegate (double v) { return N0(v); });
            Line(g, pThr, s.sThrottle, Pal.Violet, 1.8f, true, false);
        }

        // the remote commands of the day, and the rollout of the firmware
        void DrawCommands(Graphics g)
        {
            int mx = 1; for (int i = 0; i < 7; i++) mx = Math.Max(mx, s.CmdSent[i]);
            for (int i = 0; i < 7; i++)
            {
                float y = rCmd.Y + 46f + i * 16f;
                double v = Anim.Roll("d.cmd" + i, s.CmdSent[i]);
                Ink.T(g, Sim.CmdNames[i], look.Lab, Pal.Pale, rCmd.X + 14f, y);
                Ui.Bar(g, rCmd.X + 156f, y + 3f, rCmd.Width - 156f - 150f, 8f, v / mx, i == 6 ? Pal.Violet : Pal.Cyan);
                Ink.R(g, N0(v), look.Lab, Pal.Pale, rCmd.Right - 70f, y);
                double okp = s.CmdSent[i] > 0 ? 100.0 * s.CmdOk[i] / s.CmdSent[i] : 100.0;
                Ink.R(g, F1(okp) + "%", look.Lab, okp >= 97.0 ? Pal.Free : okp >= 92.0 ? Pal.Amber : Pal.Fault, rCmd.Right - 14f, y);
            }
            // the rollout
            float fy = rCmd.Y + 162f, fx = rCmd.X + 14f, fw = rCmd.Width - 28f;
            int done = s.FwDone + s.FwFail;
            Ink.T(g, "FIRMWARE " + s.FwVersion + " ROLLOUT", look.Tiny, Pal.Violet, fx, fy);
            Ink.R(g, N0(Anim.Roll("d.fw", 100.0 * done / Math.Max(1, s.FwTotal))) + "%", look.Tiny, Pal.Pale, rCmd.Right - 14f, fy);
            Ui.Bar(g, fx, fy + 18f, fw, 10f, (double)done / Math.Max(1, s.FwTotal), Pal.Violet);
            Ink.T(g, N0(done) + " OF " + N0(s.FwTotal) + " STATIONS   " + N0(s.FwFail) + " ROLLED BACK   " + s.FwActive + " UPDATING NOW", look.Lab, Pal.Muted, fx, fy + 33f);
            Ink.T(g, "COMMANDS PER SECOND", look.Lab, Pal.Muted, fx, pCmd.R.Top - 16f);
            float clo, chi; s.sCmd.Range(240, out clo, out chi);
            pCmd.Hi = NiceCeil(Math.Max(4.0, chi * 1.2)); pCmd.Lo = 0;
            AxisY(g, pCmd, 1, delegate (double v) { return N0(v); });
            Line(g, pCmd, s.sCmd, Pal.Cyan, 1.6f, true, false);
        }
    }

    // ====================================================================== the drivers
    class DriversScene : DashScene
    {
        RectangleF[] kpi = new RectangleF[6];
        RectangleF rSess, rQueue, rTable, rMap, rCurve, rWay, rDur, rMix;
        readonly TrafficMap traffic = new TrafficMap();
        Plot pAct, pPer, pQ, pW, pCurve;
        DateTime nextSort = DateTime.MinValue;
        List<Car> charging = new List<Car>(), onWay = new List<Car>();
        // what the drivers charging now look like, and how long the last sessions took
        readonly int[] socBins = new int[5], modelCount = new int[4], durAc = new int[8], durDc = new int[8];
        readonly List<KeyValuePair<string, int>> cantonRank = new List<KeyValuePair<string, int>>();
        double durMedian, durP90, durKwh; int durN;
        static readonly string[] Models = { "CITY CAR 38 KWH", "HATCHBACK 60 KWH", "SUV 82 KWH", "LONG RANGE 100 KWH" };
        static readonly float[] DurEdge = { 15f, 30f, 45f, 60f, 120f, 240f, 480f };
        static string DurText(double min) { return min < 90.0 ? N0(min) + " MIN" : F1(min / 60.0) + " H"; }

        public DriversScene(SaverForm form) : base(form)
        {
            float kh = 76f, bodyTop = Top + kh + Gap, bodyH = Bottom - bodyTop;
            float hA = bodyH * 0.35f, hB = bodyH * 0.31f, hC = bodyH - hA - hB - 2f * Gap;
            for (int i = 0; i < 6; i++) kpi[i] = Cols(i * 2, i * 2 + 2, Top, kh);
            float yA = bodyTop, yB = yA + hA + Gap, yC = yB + hB + Gap;
            rSess = Cols(0, 4, yA, hA); rQueue = Cols(4, 7, yA, hA); rTable = Cols(7, 12, yA, hA);
            rMap = Cols(0, 6, yB, hB + Gap + hC);
            rCurve = Cols(6, 9, yB, hB); rDur = Cols(9, 12, yB, hB);
            rWay = Cols(6, 9, yC, hC); rMix = Cols(9, 12, yC, hC);
            float hs = (rSess.Height - 34f - 52f) / 2f;
            pAct = new Plot(new RectangleF(rSess.X + 52f, rSess.Y + 34f, rSess.Width - 66f, hs), 0, Math.Max(10, s.ConnTotal), 240);
            pPer = new Plot(new RectangleF(rSess.X + 52f, rSess.Y + 34f + hs + 30f, rSess.Width - 66f, hs - 6f), 0, 4, 240);
            pQ = new Plot(new RectangleF(rQueue.X + 52f, rQueue.Y + 34f, rQueue.Width - 66f, hs), 0, 10, 240);
            pW = new Plot(new RectangleF(rQueue.X + 52f, rQueue.Y + 34f + hs + 30f, rQueue.Width - 66f, hs - 6f), 0, 10, 240);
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
            Panel(g, rCurve, "CHARGE CURVE, FOLLOWED DRIVER");
            Panel(g, rWay, "DRIVERS ON THE WAY, NEAR TO FAR");
            Panel(g, rDur, "SESSION DURATION");
            Panel(g, rMix, "WHO IS CHARGING NOW");
            Ink.T(g, "HOME CANTON (PLATE)", look.Lab, Pal.Muted, rMix.X + 14f, rMix.Y + 30f);
            Ink.T(g, "BATTERY LEVEL", look.Lab, Pal.Muted, rMix.X + 236f, rMix.Y + 30f);
            Ink.T(g, "CAR", look.Lab, Pal.Muted, rMix.X + 236f, rMix.Y + 140f);
            // the key of the map
            float ky = rMap.Bottom - 24f, kx = rMap.X + 16f;
            string[] kn = { "ON THE ROAD", "ON THE WAY", "WAITING", "CHARGING" };
            Color[] kc = { Color.FromArgb(140, 175, 220), Pal.Cyan, Pal.Queued, Pal.Charging };
            for (int i = 0; i < 4; i++) { g.FillRectangle(Ink.B(kc[i]), kx, ky + 3f, 8f, 8f); Ink.T(g, kn[i], look.Lab, Pal.Muted, kx + 12f, ky); kx += 12f + kn[i].Length * 6.6f + 18f; }
        }

        protected override void PaintLive(Graphics g)
        {
            DateTime now = DateTime.UtcNow;
            if (now >= nextSort) { nextSort = now.AddSeconds(1); SortAll(); }
            double avgKwh = 0; int dn = Math.Min(60, s.DoneList.Count);
            for (int i = s.DoneList.Count - dn; i < s.DoneList.Count; i++) avgKwh += s.DoneList[i].Kwh;
            avgKwh = dn > 0 ? avgKwh / dn : 0;
            KpiRoll(g, kpi[0], "DRIVERS CHARGING", "r.ch", s.ChargingNow, N0, "OF " + N0(Sim.FleetDrivers), Pal.Charging, s.sActive, 90);
            KpiRoll(g, kpi[1], "ON THE WAY", "r.ow", s.Enroute, N0, "DRIVERS", Pal.Cyan, s.sOnWay, 90);
            KpiRoll(g, kpi[2], "WAITING IN A LINE", "r.wt", s.QueuedNow, N0, "DRIVERS", s.QueuedNow > 5 ? Pal.Queued : Pal.Pale, s.sQueue, 90);
            KpiRoll(g, kpi[3], "AVERAGE WAIT", "r.aw", s.AvgWaitMin, F1, "MIN", s.AvgWaitMin > 5 ? Pal.Queued : Pal.Free, s.sWait, 90);
            KpiRoll(g, kpi[4], "SESSIONS PER MINUTE", "r.pm", s.PerMin, F2, "", Pal.Free, s.sPerMin, 90);
            KpiRoll(g, kpi[5], "AVERAGE SESSION", "r.as", avgKwh, F1, "KWH", Pal.Plugging, null, 0);
            Gfx.Part(g, delegate { DrawSessions(g); });
            Gfx.Part(g, delegate { DrawQueue(g); });
            Gfx.Part(g, delegate { DrawTable(g); });
            Gfx.Part(g, delegate { traffic.Draw(g, Inset(rMap), s, look, 1); });
            Gfx.Part(g, delegate { DrawCurve(g); });
            Gfx.Part(g, delegate { DrawWay(g); });
            Gfx.Part(g, delegate { DrawDuration(g); });
            Gfx.Part(g, delegate { DrawMix(g); });
        }

        void SortAll()
        {
            charging.Clear(); onWay.Clear();
            foreach (Car m in s.CarsCharging) charging.Add(m);
            foreach (Car m in s.Cars) { if (m.State == 1 && m.Path != null) onWay.Add(m); }
            charging.Sort(delegate (Car a, Car b) { return b.Kw.CompareTo(a.Kw); });
            onWay.Sort(delegate (Car a, Car b) { return s.RemainingM(a).CompareTo(s.RemainingM(b)); });
            // who is charging: home canton of the plate, battery level, kind of car
            Array.Clear(socBins, 0, 5); Array.Clear(modelCount, 0, 4);
            Dictionary<string, int> cant = new Dictionary<string, int>();
            foreach (Car m in s.CarsCharging)
            {
                socBins[Math.Min(4, (int)(m.Soc * 5f))]++;
                for (int k = 0; k < Models.Length; k++) if (m.Model == Models[k]) { modelCount[k]++; break; }
                string pc = m.Plate.Length >= 2 ? m.Plate.Substring(0, 2) : "--";
                int n; cant.TryGetValue(pc, out n); cant[pc] = n + 1;
            }
            cantonRank.Clear();
            foreach (KeyValuePair<string, int> kv in cant) cantonRank.Add(kv);
            cantonRank.Sort(delegate (KeyValuePair<string, int> a, KeyValuePair<string, int> b) { return b.Value.CompareTo(a.Value); });
            // how long the last sessions took
            Array.Clear(durAc, 0, 8); Array.Clear(durDc, 0, 8);
            List<float> mins = new List<float>(); double kwh = 0;
            foreach (Done d in s.DoneList)
            {
                int b = 0; while (b < DurEdge.Length && d.Minutes >= DurEdge[b]) b++;
                if (d.Dc) durDc[b]++; else durAc[b]++;
                mins.Add(d.Minutes); kwh += d.Kwh;
            }
            durN = mins.Count; durKwh = durN > 0 ? kwh / durN : 0.0;
            mins.Sort();
            durMedian = durN > 0 ? mins[durN / 2] : 0.0; durP90 = durN > 0 ? mins[Math.Min(durN - 1, (int)(durN * 0.9))] : 0.0;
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
            Ink.R(g, N0(Anim.Roll("r.tb", s.ChargingNow)) + " CHARGING", look.Tiny, Pal.Charging, rTable.Right - 14f, rTable.Y + 9f);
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
            float cPlate = x, cSite = x + 90f, etaR = rWay.X + 288f, distR = rWay.X + 354f, cSoc = rWay.X + 368f;
            Ink.T(g, "PLATE", look.Lab, Pal.Muted, cPlate, y0); Ink.T(g, "HEADING FOR", look.Lab, Pal.Muted, cSite, y0);
            Ink.R(g, "ETA MIN", look.Lab, Pal.Muted, etaR, y0); Ink.R(g, "METRES", look.Lab, Pal.Muted, distR, y0); Ink.T(g, "BATTERY", look.Lab, Pal.Muted, cSoc, y0);
            Ink.R(g, N0(s.Enroute), look.Tiny, Pal.Cyan, rWay.Right - 14f, rWay.Y + 9f);
            int rows = (int)((rWay.Height - 58f) / rowH);
            double step = Math.Max(1.0, (double)onWay.Count / Math.Max(1, rows));
            for (int r = 0; r < rows && (int)(r * step) < onWay.Count; r++)
            {
                Car m = onWay[(int)(r * step)];
                if (m.Site < 0 || m.Path == null) continue;
                float y = y0 + 20f + r * rowH;
                Ink.T(g, m.Plate, look.Lab, Pal.Pale, cPlate, y);
                Ink.T(g, Clip(s.Sites[m.Site].Title, 21), look.Lab, Pal.Pale, cSite, y);
                Ink.R(g, N0(Math.Ceiling(s.EtaMin(m))), look.Lab, Pal.Cyan, etaR, y);
                Ink.R(g, N0(s.RemainingM(m)), look.Lab, Pal.Muted, distR, y);
                float bw = 30f;
                g.FillRectangle(Ink.B(Pal.A(36, Pal.Muted)), cSoc, y + 2f, bw, 10f);
                g.FillRectangle(Ink.B(Pal.A(230, Pal.Lerp(Pal.Fault, Pal.Free, m.Soc * 1.5))), cSoc, y + 2f, Math.Max(1f, bw * m.Soc), 10f);
                Ink.T(g, N0(m.Soc * 100.0) + "%", look.Lab, Pal.Pale, cSoc + bw + 4f, y);
            }
        }

        // how long the last sessions took, AC and DC, with the median and the slowest tenth
        void DrawDuration(Graphics g)
        {
            string[] bn = { "<15", "15-30", "30-45", "45-60", "1-2 H", "2-4 H", "4-8 H", ">8 H" };
            float x = rDur.X + 14f, w = rDur.Width - 28f, top = rDur.Y + 62f, bh = rDur.Height - 62f - 50f, bw = w / 8f;
            int mx = 1; for (int i = 0; i < 8; i++) mx = Math.Max(mx, durAc[i] + durDc[i]);
            Ink.T(g, "MEDIAN " + DurText(durMedian) + "   90% WITHIN " + DurText(durP90) + "   AVERAGE " + F1(durKwh) + " KWH", look.Lab, Pal.Muted, x, rDur.Y + 30f);
            g.FillRectangle(Ink.B(Pal.Ac), x, rDur.Y + 47f, 8f, 8f); Ink.T(g, "AC", look.Lab, Pal.Pale, x + 12f, rDur.Y + 44f);
            g.FillRectangle(Ink.B(Pal.Dc), x + 44f, rDur.Y + 47f, 8f, 8f); Ink.T(g, "DC", look.Lab, Pal.Pale, x + 56f, rDur.Y + 44f);
            for (int i = 0; i < 8; i++)
            {
                double a = Anim.Roll("r.da" + i, durAc[i]), d = Anim.Roll("r.dd" + i, durDc[i]);
                float ha = bh * (float)(a / mx), hd = bh * (float)(d / mx);
                g.FillRectangle(Ink.B(Pal.A(225, Pal.Ac)), x + i * bw + 4f, top + bh - ha, bw - 8f, Math.Max(0f, ha));
                g.FillRectangle(Ink.B(Pal.A(225, Pal.Dc)), x + i * bw + 4f, top + bh - ha - hd, bw - 8f, Math.Max(0f, hd));
                Ink.C(g, N0(a + d), look.Lab, Pal.Pale, x + (i + 0.5f) * bw, top + bh - ha - hd - 14f);
                Ink.C(g, bn[i], look.Lab, Pal.Muted, x + (i + 0.5f) * bw, top + bh + 3f);
            }
            g.DrawLine(Ink.P(Pal.Af(0.3, Pal.Muted), 1f), x, top + bh, x + w, top + bh);
            Ink.C(g, "TIME PLUGGED IN, LAST " + N0(durN) + " SESSIONS", look.Lab, Pal.Muted, x + w / 2f, top + bh + 20f);
            
        }

        // who is charging now: the home canton of the plates, the battery level and the kind of car
        void DrawMix(Graphics g)
        {
            int total = Math.Max(1, s.CarsCharging.Count);
            int rows = Math.Min(Math.Min(10, cantonRank.Count), (int)((rMix.Height - 58f) / 21f));
            int mx = rows > 0 ? cantonRank[0].Value : 1;
            float y0 = rMix.Y + 50f, rh = 21f;
            for (int i = 0; i < rows; i++)
            {
                float y = y0 + i * rh;
                double v = Anim.Roll("r.cn" + cantonRank[i].Key, cantonRank[i].Value, 3.0);
                Ink.T(g, cantonRank[i].Key, look.Lab, Pal.Pale, rMix.X + 14f, y + 2f);
                Ui.Bar(g, rMix.X + 44f, y + 4f, 100f, 8f, v / mx, Pal.Ac);
                Ink.R(g, N0(v), look.Lab, Pal.Muted, rMix.X + 214f, y + 2f);
            }
            string[] sb = { "0-20%", "20-40%", "40-60%", "60-80%", "80-100%" };
            int smx = 1; for (int i = 0; i < 5; i++) smx = Math.Max(smx, socBins[i]);
            for (int i = 0; i < 5; i++)
            {
                float y = rMix.Y + 50f + i * 17f;
                double v = Anim.Roll("r.sb" + i, socBins[i]);
                Ink.T(g, sb[i], look.Lab, Pal.Pale, rMix.X + 236f, y);
                Ui.Bar(g, rMix.X + 296f, y + 3f, rMix.Width - 296f - 60f, 8f, v / smx, Pal.Lerp(Pal.Fault, Pal.Free, (i + 0.5) / 5.0));
                Ink.R(g, N0(100.0 * v / total) + "%", look.Lab, Pal.Muted, rMix.Right - 14f, y);
            }
            string[] mn = { "CITY CAR", "HATCHBACK", "SUV", "LONG RANGE" };
            int mmx = 1; for (int i = 0; i < 4; i++) mmx = Math.Max(mmx, modelCount[i]);
            for (int i = 0; i < 4; i++)
            {
                float y = rMix.Y + 160f + i * 17f;
                double v = Anim.Roll("r.md" + i, modelCount[i]);
                Ink.T(g, mn[i], look.Lab, Pal.Pale, rMix.X + 236f, y);
                Ui.Bar(g, rMix.X + 316f, y + 3f, rMix.Width - 316f - 60f, 8f, v / mmx, Pal.Cyan);
                Ink.R(g, N0(100.0 * v / total) + "%", look.Lab, Pal.Muted, rMix.Right - 14f, y);
            }
        }
    }
}
