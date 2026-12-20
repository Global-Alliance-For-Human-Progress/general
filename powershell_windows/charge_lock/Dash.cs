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
        RectangleF rPow, rBy, rDonut, rHeat, rRank, rFault, rFlog, rOcpp;
        Plot pPow, pMsg;
        int[] kwOrder, kwhOrder, faultOrder;
        DateTime nextSort = DateTime.MinValue;
        float heatX0, heatY0, heatCw, heatRh;
        int heatRows;

        public StationsScene(SaverForm form) : base(form)
        {
            float kh = 76f, bodyTop = Top + kh + Gap, bodyH = Bottom - bodyTop;
            float hA = bodyH * 0.35f, hB = bodyH * 0.33f, hC = bodyH - hA - hB - 2f * Gap;
            for (int i = 0; i < 6; i++) kpi[i] = Cols(i * 2, i * 2 + 2, Top, kh);
            float yA = bodyTop, yB = yA + hA + Gap, yC = yB + hB + Gap;
            rPow = Cols(0, 6, yA, hA); rBy = Cols(6, 9, yA, hA); rDonut = Cols(9, 12, yA, hA);
            rHeat = Cols(0, 7, yB, hB); rRank = Cols(7, 12, yB, hB);
            rFault = Cols(0, 3, yC, hC); rFlog = Cols(3, 6, yC, hC); rOcpp = Cols(6, 12, yC, hC);
            pPow = new Plot(Inner(rPow, 58f, 34f, 14f, 26f), 0, 6, 240);
            pMsg = new Plot(new RectangleF(rOcpp.X + 52f, rOcpp.Bottom - 74f, rOcpp.Width - 66f, 48f), 0, 100, 240);
            heatRows = Math.Max(4, Math.Min(Math.Min(12, s.Sites.Length), (int)((rHeat.Height - 78f) / 15f)));
            kwOrder = new int[Math.Max(4, Math.Min(Math.Min(12, s.Sites.Length), (int)((rBy.Height - 50f) / 17f)))];
            kwhOrder = new int[Math.Max(4, Math.Min(Math.Min(14, s.Sites.Length), (int)((rRank.Height - 56f) / 17f)))];
            faultOrder = new int[Math.Max(3, Math.Min(Math.Min(10, s.Sites.Length), (int)((rFault.Height - 44f) / 17f)))];
            if (heatRows > kwhOrder.Length) heatRows = kwhOrder.Length;
            for (int i = 0; i < kwOrder.Length; i++) kwOrder[i] = -1;
            for (int i = 0; i < kwhOrder.Length; i++) kwhOrder[i] = -1;
            for (int i = 0; i < faultOrder.Length; i++) faultOrder[i] = -1;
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
            Panel(g, rHeat, "UTILISATION BY STATION AND HOUR, LAST 24 H  (SHARE OF CONNECTORS IN USE)");
            Panel(g, rRank, "BUSIEST STATIONS, LAST 24 H");
            Panel(g, rFault, "FAULTS PER STATION, LAST 24 H");
            Panel(g, rFlog, "FAULT LOG");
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
            Gfx.Part(g, delegate { DrawHeat(g); });
            Gfx.Part(g, delegate { DrawRank(g); });
            Gfx.Part(g, delegate { DrawFaults(g); });
            Gfx.Part(g, delegate { DrawFaultLog(g); });
            Gfx.Part(g, delegate { DrawOcpp(g); });
        }

        void SortAll()
        {
            Fill(kwOrder, delegate (Site a, Site b) { return (b.LoadKw + b.Queue.Count * 0.01).CompareTo(a.LoadKw + a.Queue.Count * 0.01); });
            Fill(kwhOrder, delegate (Site a, Site b) { return b.Kwh24.CompareTo(a.Kwh24); });
            Fill(faultOrder, delegate (Site a, Site b) { return b.Faults24.CompareTo(a.Faults24); });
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

        static Color HeatColor(double v)
        {
            v = Math.Max(0.0, Math.Min(1.0, v));
            return v < 0.5 ? Pal.Lerp(Color.FromArgb(10, 30, 60), Pal.Cyan, v / 0.5) : Pal.Lerp(Pal.Cyan, Pal.Amber, (v - 0.5) / 0.5);
        }

        void DrawHeat(Graphics g)
        {
            heatX0 = rHeat.X + 190f; heatY0 = rHeat.Y + 50f;
            heatCw = (rHeat.Right - 20f - heatX0) / 24f; heatRh = (rHeat.Height - 78f) / Math.Max(1, heatRows);
            for (int h = 0; h < 24; h += 3) Ink.C(g, s.HourOfDayBack(23 - h).ToString("00"), look.Lab, Pal.Muted, heatX0 + (h + 0.5f) * heatCw, rHeat.Y + 32f);
            for (int i = 0; i < heatRows; i++)
            {
                if (kwhOrder[i] < 0) continue;
                Site st = s.Sites[kwhOrder[i]];
                Ink.T(g, Clip(st.Title, 22) + " " + st.Cn.Length, look.Lab, Pal.Pale, rHeat.X + 10f, heatY0 + i * heatRh + (heatRh - 12f) / 2f);
                for (int h = 0; h < 24; h++)
                {
                    int slot = s.SlotBack(23 - h);
                    double v = st.HrUtilN[slot] > 0 ? st.HrUtil[slot] / st.HrUtilN[slot] : 0.0;
                    g.FillRectangle(Ink.B(HeatColor(v)), heatX0 + h * heatCw + 1f, heatY0 + i * heatRh + 1f, heatCw - 2f, heatRh - 2f);
                }
            }
            // the hour that is going on
            g.DrawRectangle(Ink.P(Pal.White, 1.4f), heatX0 + 23 * heatCw, heatY0 - 3f, heatCw, heatRows * heatRh + 3f);
            Ink.R(g, "NOW " + s.Clock(), look.Tiny, Pal.White, rHeat.Right - 14f, rHeat.Y + 9f);
            // the scale
            Ink.T(g, "BUSY", look.Lab, Pal.Muted, heatX0, rHeat.Bottom - 20f);
            for (int i = 0; i < 10; i++) g.FillRectangle(Ink.B(HeatColor(i / 9.0)), heatX0 + 40f + i * 16f, rHeat.Bottom - 20f, 15f, 10f);
            Ink.T(g, "0%", look.Lab, Pal.Muted, heatX0 + 40f, rHeat.Bottom - 34f);
            Ink.T(g, rHeat.Right - heatX0 > 560f ? "100% OF CONNECTORS IN USE" : "100%", look.Lab, Pal.Muted, heatX0 + 210f, rHeat.Bottom - 20f);
        }

        void DrawRank(Graphics g)
        {
            float x = rRank.X + 12f, y0 = rRank.Y + 32f, rowH = 17f;
            float cStation = x + 22f, cConn = rRank.Right - 360f, cKwh = rRank.Right - 300f, cSess = rRank.Right - 150f, cUtil = rRank.Right - 100f, cNow = rRank.Right - 12f;
            Ink.T(g, "#", look.Lab, Pal.Muted, x, y0); Ink.T(g, "STATION", look.Lab, Pal.Muted, cStation, y0);
            Ink.R(g, "CONN", look.Lab, Pal.Muted, cConn + 36f, y0); Ink.T(g, "KWH 24 H", look.Lab, Pal.Muted, cKwh, y0);
            Ink.R(g, "SESSIONS", look.Lab, Pal.Muted, cSess + 40f, y0); Ink.R(g, "UTIL", look.Lab, Pal.Muted, cUtil + 40f, y0); Ink.R(g, "NOW KW", look.Lab, Pal.Muted, cNow, y0);
            double mx = 1.0;
            foreach (int i in kwhOrder) if (i >= 0) mx = Math.Max(mx, s.Sites[i].Kwh24);
            for (int r = 0; r < kwhOrder.Length; r++)
            {
                if (kwhOrder[r] < 0) continue;
                Site st = s.Sites[kwhOrder[r]];
                float y = y0 + 20f + r * rowH;
                Ink.T(g, (r + 1).ToString(), look.Lab, Pal.Muted, x, y);
                Ink.T(g, Clip(st.Title, (int)((cConn - cStation) / 7.2f)), look.Lab, Pal.Pale, cStation, y);
                Ink.R(g, st.Cn.Length.ToString(), look.Lab, Pal.Pale, cConn + 36f, y);
                float bw = 96f;
                g.FillRectangle(Ink.B(Pal.A(36, Pal.Muted)), cKwh, y + 2f, bw, 10f);
                g.FillRectangle(Ink.B(Pal.A(230, st.DcCount > 0 ? Pal.Dc : Pal.Ac)), cKwh, y + 2f, Math.Max(1f, bw * (float)(st.Kwh24 / mx)), 10f);
                Ink.T(g, N0(st.Kwh24), look.Lab, Pal.Pale, cKwh + bw + 6f, y);
                Ink.R(g, st.Sessions24.ToString(), look.Lab, Pal.Pale, cSess + 40f, y);
                Ink.R(g, N0(st.Util24 * 100.0) + "%", look.Lab, HeatColor(st.Util24), cUtil + 40f, y);
                Ink.R(g, N0(st.LoadKw), look.Lab, st.LoadKw > 1 ? Pal.Charging : Pal.Muted, cNow, y);
            }
        }

        void DrawFaults(Graphics g)
        {
            int total = 0;
            foreach (Site st in s.Sites) total += st.Faults24;
            Ink.R(g, total + " IN 24 H", look.Tiny, total > 0 ? Pal.Fault : Pal.Free, rFault.Right - 14f, rFault.Y + 9f);
            float rowH = (rFault.Height - 44f) / faultOrder.Length, x0 = rFault.X + 168f, x1 = rFault.Right - 40f;
            int mx = 3;
            foreach (int i in faultOrder) if (i >= 0) mx = Math.Max(mx, s.Sites[i].Faults24);
            for (int r = 0; r < faultOrder.Length; r++)
            {
                if (faultOrder[r] < 0) continue;
                Site st = s.Sites[faultOrder[r]];
                float y = rFault.Y + 34f + r * rowH;
                Ink.T(g, Clip(st.Title, 22), look.Lab, Pal.Pale, rFault.X + 10f, y + 1f);
                g.FillRectangle(Ink.B(Pal.A(36, Pal.Muted)), x0, y + 2f, x1 - x0, rowH - 6f);
                if (st.Faults24 > 0) g.FillRectangle(Ink.B(Pal.A(230, Pal.Fault)), x0, y + 2f, Math.Max(2f, (x1 - x0) * st.Faults24 / mx), rowH - 6f);
                Ink.R(g, st.Faults24.ToString(), look.Lab, st.Faults24 > 0 ? Pal.Fault : Pal.Muted, rFault.Right - 10f, y + 1f);
            }
        }

        void DrawFaultLog(Graphics g)
        {
            Ink.R(g, s.FaultsNow + " OUT OF SERVICE NOW", look.Tiny, s.FaultsNow > 0 ? Pal.Fault : Pal.Free, rFlog.Right - 14f, rFlog.Y + 9f);
            int rows = (int)((rFlog.Height - 44f) / 19f);
            int shown = 0;
            for (int i = s.Faults.Count - 1; i >= 0 && shown < rows; i--, shown++)
            {
                FaultRec fr = s.Faults[i];
                Site st = s.Sites[fr.Site];
                bool open = fr.Conn < st.Cn.Length && st.Cn[fr.Conn].State == 2 && st.Cn[fr.Conn].FaultKind == fr.Kind;
                float y = rFlog.Y + 34f + shown * 19f;
                Ink.T(g, Sim.ClockOf(fr.T / 3600.0), look.Small, Pal.Muted, rFlog.X + 14f, y);
                Ink.T(g, st.Id + "*" + (fr.Conn + 1), look.Small, open ? Pal.Fault : Pal.Pale, rFlog.X + 70f, y);
                Ink.T(g, Clip(fr.Kind, (int)((rFlog.Width - 190f) / 7.4f)), look.Small, open ? Pal.Fault : Pal.Muted, rFlog.X + 160f, y);
            }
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
        RectangleF rSess, rQueue, rTable, rSoc, rLen, rArr, rCurve, rWay, rDone, rWait;
        Plot pAct, pPer, pQ, pW, pCurve;
        DateTime nextSort = DateTime.MinValue;
        List<Car> charging = new List<Car>(), onWay = new List<Car>();
        List<Site> queues = new List<Site>();
        static readonly string[] LenLab = { "10", "20", "30", "45", "60", "90", "2H", "3H", "4H", "5H", "6H", ">6H" };
        static readonly float[] LenTop = { 10f, 20f, 30f, 45f, 60f, 90f, 120f, 180f, 240f, 300f, 360f, 1e9f };
        static readonly string[] WaitLab = { "0", "<2", "<5", "<10", "<20", "<40", "40+" };
        static readonly float[] WaitTop = { 0.01f, 2f, 5f, 10f, 20f, 40f, 1e9f };

        public DriversScene(SaverForm form) : base(form)
        {
            float kh = 76f, bodyTop = Top + kh + Gap, bodyH = Bottom - bodyTop;
            float hA = bodyH * 0.35f, hB = bodyH * 0.31f, hC = bodyH - hA - hB - 2f * Gap;
            for (int i = 0; i < 6; i++) kpi[i] = Cols(i * 2, i * 2 + 2, Top, kh);
            float yA = bodyTop, yB = yA + hA + Gap, yC = yB + hB + Gap;
            rSess = Cols(0, 4, yA, hA); rQueue = Cols(4, 7, yA, hA); rTable = Cols(7, 12, yA, hA);
            rSoc = Cols(0, 3, yB, hB); rLen = Cols(3, 6, yB, hB); rArr = Cols(6, 9, yB, hB); rCurve = Cols(9, 12, yB, hB);
            rWay = Cols(0, 5, yC, hC); rDone = Cols(5, 9, yC, hC); rWait = Cols(9, 12, yC, hC);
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
            Panel(g, rSoc, "BATTERY OF THE DRIVERS CHARGING NOW");
            Panel(g, rLen, "SESSION LENGTH, MINUTES");
            Panel(g, rArr, "DRIVERS ARRIVING PER HOUR, LAST 24 H");
            Panel(g, rCurve, "CHARGE CURVE OF THE FOLLOWED DRIVER");
            Panel(g, rWay, "DRIVERS ON THE WAY TO A STATION");
            Panel(g, rDone, "FINISHED SESSIONS");
            Panel(g, rWait, "WAITING TIME, LAST 300 DRIVERS");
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
            Gfx.Part(g, delegate { DrawSoc(g); });
            Gfx.Part(g, delegate { DrawLen(g); });
            Gfx.Part(g, delegate { DrawArr(g); });
            Gfx.Part(g, delegate { DrawCurve(g); });
            Gfx.Part(g, delegate { DrawWay(g); });
            Gfx.Part(g, delegate { DrawDone(g); });
            Gfx.Part(g, delegate { DrawWait(g); });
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

        void DrawSoc(Graphics g)
        {
            int[] bins = new int[10]; int n = 0; double sum = 0;
            foreach (Car m in s.CarsCharging) { bins[Math.Min(9, (int)(m.Soc * 10f))]++; n++; sum += m.Soc; }
            int mx = 5; foreach (int b in bins) mx = Math.Max(mx, b);
            RectangleF r = Inner(rSoc, 44f, 40f, 14f, 30f);
            Plot p = new Plot(r, 0, NiceCeil(mx * 1.15), 10);
            AxisY(g, p, 3, delegate (double v) { return N0(v); });
            float bw = r.Width / 10f;
            for (int i = 0; i < 10; i++)
            {
                float y = p.Y(bins[i]);
                Color c = Pal.Lerp(Pal.Fault, Pal.Free, i / 9.0);
                g.FillRectangle(Ink.B(Pal.A(225, c)), r.Left + i * bw + 3f, y, bw - 6f, Math.Max(1f, r.Bottom - y));
                if (bins[i] > 0) Ink.C(g, bins[i].ToString(Ci), look.Lab, Pal.Pale, r.Left + (i + 0.5f) * bw, y - 14f);
            }
            for (int b = 0; b < 10; b += 2) Ink.C(g, (b * 10) + "%", look.Lab, Pal.Muted, r.Left + (b + 0.5f) * bw, r.Bottom + 4f);
            Ink.T(g, n > 0 ? "AVERAGE " + N0(sum / n * 100.0) + "%   " + n + " DRIVERS" : "NO ONE CHARGING", look.Lab, Pal.Pale, rSoc.X + 14f, rSoc.Y + 28f);
        }

        void DrawLen(Graphics g)
        {
            int[] ac = new int[LenTop.Length], dc = new int[LenTop.Length];
            foreach (Done d in s.DoneList)
            {
                int k = 0; while (k < LenTop.Length - 1 && d.Minutes > LenTop[k]) k++;
                if (d.Dc) dc[k]++; else ac[k]++;
            }
            int mx = 5; for (int i = 0; i < ac.Length; i++) mx = Math.Max(mx, ac[i] + dc[i]);
            RectangleF r = Inner(rLen, 44f, 40f, 14f, 30f);
            Plot p = new Plot(r, 0, NiceCeil(mx * 1.15), 10);
            AxisY(g, p, 3, delegate (double v) { return N0(v); });
            float bw = r.Width / ac.Length;
            for (int i = 0; i < ac.Length; i++)
            {
                float ya = p.Y(ac[i]), yd = p.Y(ac[i] + dc[i]);
                g.FillRectangle(Ink.B(Pal.A(225, Pal.Ac)), r.Left + i * bw + 2f, ya, bw - 4f, Math.Max(0f, r.Bottom - ya));
                g.FillRectangle(Ink.B(Pal.A(225, Pal.Dc)), r.Left + i * bw + 2f, yd, bw - 4f, Math.Max(0f, ya - yd));
                Ink.C(g, LenLab[i], look.Lab, Pal.Muted, r.Left + (i + 0.5f) * bw, r.Bottom + 4f);
            }
            g.FillRectangle(Ink.B(Pal.Dc), rLen.X + 14f, rLen.Y + 31f, 9f, 9f); Ink.T(g, "DC FAST", look.Lab, Pal.Pale, rLen.X + 28f, rLen.Y + 28f);
            g.FillRectangle(Ink.B(Pal.Ac), rLen.X + 96f, rLen.Y + 31f, 9f, 9f); Ink.T(g, "AC", look.Lab, Pal.Pale, rLen.X + 110f, rLen.Y + 28f);
            Ink.R(g, "LAST " + s.DoneList.Count + " SESSIONS", look.Lab, Pal.Pale, rLen.Right - 14f, rLen.Y + 28f);
        }

        void DrawArr(Graphics g)
        {
            int mx = 5;
            for (int i = 0; i < 24; i++) mx = Math.Max(mx, s.HrArr[s.SlotBack(23 - i)]);
            RectangleF r = Inner(rArr, 44f, 40f, 14f, 30f);
            Plot p = new Plot(r, 0, NiceCeil(mx * 1.15), 24);
            AxisY(g, p, 3, delegate (double v) { return N0(v); });
            float bw = r.Width / 24f;
            for (int i = 0; i < 24; i++)
            {
                int slot = s.SlotBack(23 - i);
                int v = s.HrArr[slot], gu = s.HrGaveUp[slot];
                float y = p.Y(v);
                g.FillRectangle(Ink.B(Pal.A(i == 23 ? 245 : 205, i == 23 ? Pal.Amber : Pal.Cyan)), r.Left + i * bw + 2f, y, bw - 4f, Math.Max(1f, r.Bottom - y));
                if (gu > 0) { float yg = p.Y(gu); g.FillRectangle(Ink.B(Pal.A(235, Pal.Fault)), r.Left + i * bw + 2f, yg, bw - 4f, Math.Max(1f, r.Bottom - yg)); }
            }
            for (int h = 0; h < 24; h += 3) Ink.C(g, s.HourOfDayBack(23 - h).ToString("00"), look.Lab, Pal.Muted, r.Left + (h + 0.5f) * bw, r.Bottom + 4f);
            Ink.R(g, s.Arr24 + " IN 24 H", look.Lab, Pal.Pale, rArr.Right - 14f, rArr.Y + 28f);
            Ink.T(g, "RED: GAVE UP WAITING (" + s.GaveUp24 + ")", look.Lab, Pal.Fault, r.Left + 6f, r.Top - 2f);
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

        void DrawDone(Graphics g)
        {
            float x = rDone.X + 12f, y0 = rDone.Y + 32f, rowH = 17f;
            float cTime = x, cPlate = x + 50f, cSite = x + 150f, cKwh = rDone.Right - 130f, cMin = rDone.Right - 12f;
            Ink.T(g, "DAY", look.Lab, Pal.Muted, cTime, y0); Ink.T(g, "PLATE", look.Lab, Pal.Muted, cPlate, y0); Ink.T(g, "STATION", look.Lab, Pal.Muted, cSite, y0);
            Ink.R(g, "KWH", look.Lab, Pal.Muted, cKwh + 40f, y0); Ink.R(g, "MIN", look.Lab, Pal.Muted, cMin, y0);
            int rows = (int)((rDone.Height - 58f) / rowH);
            for (int r = 0; r < rows && r < s.DoneList.Count; r++)
            {
                Done d = s.DoneList[s.DoneList.Count - 1 - r];
                float y = y0 + 20f + r * rowH;
                Ink.T(g, Sim.ClockOf(d.T / 3600.0), look.Lab, Pal.Muted, cTime, y);
                Ink.T(g, d.Plate, look.Lab, Pal.Pale, cPlate, y);
                Ink.T(g, Clip(d.Site, (int)((cKwh - cSite - 40f) / 7.2f)), look.Lab, d.Dc ? Pal.Dc : Pal.Ac, cSite, y);
                Ink.R(g, F1(d.Kwh), look.Lab, Pal.Plugging, cKwh + 40f, y);
                Ink.R(g, N0(d.Minutes), look.Lab, Pal.Muted, cMin, y);
            }
        }

        void DrawWait(Graphics g)
        {
            int[] bins = new int[WaitTop.Length];
            foreach (float w in s.WaitList) { int k = 0; while (k < WaitTop.Length - 1 && w > WaitTop[k]) k++; bins[k]++; }
            int mx = 5; foreach (int b in bins) mx = Math.Max(mx, b);
            float hh = (rWait.Height - 40f) * 0.50f;
            RectangleF r = new RectangleF(rWait.X + 40f, rWait.Y + 32f, rWait.Width - 54f, hh - 16f);
            Plot p = new Plot(r, 0, NiceCeil(mx * 1.15), 7);
            AxisY(g, p, 2, delegate (double v) { return N0(v); });
            float bw = r.Width / bins.Length;
            for (int i = 0; i < bins.Length; i++)
            {
                float y = p.Y(bins[i]);
                g.FillRectangle(Ink.B(Pal.A(225, Pal.Lerp(Pal.Free, Pal.Queued, i / 6.0))), r.Left + i * bw + 3f, y, bw - 6f, Math.Max(1f, r.Bottom - y));
                Ink.C(g, WaitLab[i], look.Lab, Pal.Muted, r.Left + (i + 0.5f) * bw, r.Bottom + 3f);
            }
            Ink.R(g, "MINUTES", look.Lab, Pal.Muted, rWait.Right - 14f, rWait.Y + 9f);
            // the longest lines now
            float ty = r.Bottom + 24f;
            Ink.T(g, "LONGEST LINES NOW", look.Lab, Pal.Queued, rWait.X + 14f, ty);
            if (queues.Count == 0) { Ink.T(g, "NO ONE IS WAITING", look.Lab, Pal.Muted, rWait.X + 14f, ty + 18f); return; }
            int rows = (int)((rWait.Bottom - ty - 36f) / 17f);
            for (int i = 0; i < rows && i < queues.Count; i++)
            {
                Site st = queues[i];
                double wmin = st.Queue.Count > 0 ? (s.SimSec - st.Queue[0].ArrivedAt) / 60.0 : 4.0 + st.VQ * 3.0;
                float y = ty + 18f + i * 17f;
                Ink.T(g, Clip(st.Title, (int)((rWait.Width - 150f) / 7.2f)), look.Lab, Pal.Pale, rWait.X + 14f, y);
                Ink.R(g, st.QN + " WAITING, " + N0(wmin) + " MIN", look.Lab, Pal.Queued, rWait.Right - 14f, y);
            }
        }
    }
}
