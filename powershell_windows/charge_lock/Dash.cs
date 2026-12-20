// The other displays: the power grid and the charging network as walls of live graphs. Every chart is made
// from the same simulation as the map, so what the map shows (a substation filling up, cars queueing at a
// hub, a plant tripping) shows up in the graphs a moment later, with units on every axis.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;

namespace ChargeLock
{
    // ====================================================================== the power grid
    class GridScene : DashScene
    {
        RectangleF[] kpi = new RectangleF[6];
        RectangleF rMix, rFreq, rGauge, rLoad, rPrice, rCross, rSubs, rFlex, rGens, rAlarm, rDiag;
        Plot pMix, pFreq, pLoad, pPrice, pFlex1, pFlex2, pCo2;
        float subsX0, subsX1, subsY0, subsRowH;
        int[] subOrder, genOrder;
        DateTime nextSort = DateTime.MinValue;

        public GridScene(SaverForm form) : base(form)
        {
            float kh = 76f, bodyTop = Top + kh + Gap, bodyH = Bottom - bodyTop;
            float hA = bodyH * 0.37f, hB = bodyH * 0.30f, hC = bodyH - hA - hB - 2f * Gap;
            for (int i = 0; i < 6; i++) kpi[i] = Cols(i * 2, i * 2 + 2, Top, kh);
            float yA = bodyTop, yB = yA + hA + Gap, yC = yB + hB + Gap;
            rMix = Cols(0, 6, yA, hA); rFreq = Cols(6, 9, yA, hA); rGauge = Cols(9, 12, yA, hA);
            rLoad = Cols(0, 3, yB, hB); rPrice = Cols(3, 6, yB, hB); rCross = Cols(6, 8, yB, hB); rSubs = Cols(8, 12, yB, hB);
            rFlex = Cols(0, 3, yC, hC); rGens = Cols(3, 6, yC, hC); rAlarm = Cols(6, 9, yC, hC); rDiag = Cols(9, 12, yC, hC);
            pMix = new Plot(Inner(rMix, 58f, 34f, rMix.Width * 0.30f, 26f), 0, 8000, 240);
            pFreq = new Plot(Inner(rFreq, 58f, 64f, 14f, 26f), 49.7, 50.2, 240);
            pLoad = new Plot(Inner(rLoad, 58f, 34f, 14f, 26f), 3000, 7000, 240);
            pPrice = new Plot(Inner(rPrice, 52f, 40f, 14f, 24f), 0, 220, 96);
            pFlex1 = new Plot(Inner(rFlex, 52f, 32f, 14f, (rFlex.Height - 32f) / 2f + 16f), -100, 100, 240);
            pFlex2 = new Plot(new RectangleF(rFlex.X + 52f, rFlex.Y + 32f + (rFlex.Height - 32f) / 2f + 18f, rFlex.Width - 66f, (rFlex.Height - 32f) / 2f - 44f), 0, 4, 240);
            pCo2 = new Plot(new RectangleF(rGauge.X + 16f, rGauge.Bottom - 74f, rGauge.Width - 32f, 48f), 0, 400, 96);
            // as many rows as fit
            subOrder = new int[Math.Max(4, Math.Min(14, (int)((rSubs.Height - 54f) / 17f)))];
            genOrder = new int[Math.Max(3, Math.Min(9, (int)((rGens.Height - 44f) / 17f)))];
            for (int i = 0; i < subOrder.Length; i++) subOrder[i] = i;
            for (int i = 0; i < genOrder.Length; i++) genOrder[i] = i;
        }

        protected override string TitleText() { return "THE GRID  //  POWER SYSTEM  //  " + s.City.Name.ToUpperInvariant() + " AND REGION"; }

        // ------------------------------------------------------------------ the still parts

        protected override void PaintChrome(Graphics g)
        {
            Panel(g, rMix, "GENERATION MIX BY SOURCE, MW  (LAST " + (int)(240 * s.Speed / 3600.0 * 10.0) / 10.0 + " H OF GRID TIME)");
            AxisY(g, pMix, 4, delegate (double v) { return N0(v); });
            Panel(g, rFreq, "GRID FREQUENCY, HZ");
            // the band the grid is meant to stay in
            g.FillRectangle(Ink.B(Pal.A(26, Pal.Green)), pFreq.R.X, pFreq.Y(50.05), pFreq.R.Width, pFreq.Y(49.95) - pFreq.Y(50.05));
            AxisY(g, pFreq, 5, delegate (double v) { return v.ToString("0.00", Ci); });
            Pen amber = new Pen(Pal.A(130, Pal.Amber), 1f); amber.DashPattern = new float[] { 5f, 4f };
            g.DrawLine(amber, pFreq.R.Left, pFreq.Y(49.9), pFreq.R.Right, pFreq.Y(49.9)); g.DrawLine(amber, pFreq.R.Left, pFreq.Y(50.1), pFreq.R.Right, pFreq.Y(50.1));
            amber.Dispose();
            Ink.T(g, "TOLERANCE +-0.05", look.Lab, Pal.Green, pFreq.R.Left + 4f, pFreq.Y(50.05) + 2f);
            Panel(g, rGauge, "CARBON INTENSITY OF THE MIX");
            Panel(g, rLoad, "SYSTEM LOAD AND FORECAST, MW");
            AxisY(g, pLoad, 4, delegate (double v) { return N0(v); });
            Panel(g, rPrice, "SPOT PRICE TODAY, EUR/MWH");
            AxisY(g, pPrice, 4, delegate (double v) { return N0(v); });
            for (int h = 0; h <= 24; h += 6) Ink.C(g, h.ToString("00"), look.Lab, Pal.Muted, pPrice.XOfT(h / 24.0), pPrice.R.Bottom + 4f);
            Panel(g, rCross, "CROSS-BORDER, MW");
            Panel(g, rSubs, "SUBSTATION LOAD, % OF RATING");
            subsX0 = rSubs.X + 150f; subsX1 = rSubs.Right - 84f; subsY0 = rSubs.Y + 44f; subsRowH = (rSubs.Height - 54f) / subOrder.Length;
            foreach (double th in new double[] { 0.7, 0.9, 1.0 })
            {
                float x = subsX0 + (subsX1 - subsX0) * (float)(th / 1.2);
                Pen pn = new Pen(th >= 0.9 ? Pal.A(150, Pal.Red) : Pal.A(130, Pal.Amber), 1f); pn.DashPattern = new float[] { 3f, 3f };
                g.DrawLine(pn, x, subsY0 - 4f, x, rSubs.Bottom - 8f); pn.Dispose();
                Ink.C(g, ((int)(th * 100)) + "%", look.Lab, Pal.Muted, x, rSubs.Y + 26f);
            }
            Panel(g, rFlex, "FLEXIBILITY: BATTERIES AND SMART CHARGING");
            AxisY(g, pFlex1, 2, delegate (double v) { return N0(v); });
            Ink.T(g, "BATTERY OUTPUT, MW", look.Lab, Pal.Cyan, pFlex1.R.Left + 6f, pFlex1.R.Top + 1f);
            AxisY(g, pFlex2, 2, delegate (double v) { return F1(v); });
            Ink.T(g, "EV CHARGING HELD BACK, MW", look.Lab, Pal.Violet, pFlex2.R.Left + 6f, pFlex2.R.Top + 1f);
            Panel(g, rGens, "LARGEST GENERATORS, MW  (OUTPUT OF CAPACITY)");
            Panel(g, rAlarm, "ALARMS, LAST 24 HOURS OF GRID TIME");
            Ink.T(g, "-24 H", look.Lab, Pal.Muted, rAlarm.X + 14f, rAlarm.Y + 62f);
            Ink.R(g, "NOW", look.Lab, Pal.Muted, rAlarm.Right - 14f, rAlarm.Y + 62f);
            Panel(g, rDiag, "SYSTEM SCHEMATIC");
        }

        // ------------------------------------------------------------------ the live parts

        protected override void PaintLive(Graphics g)
        {
            DateTime now = DateTime.UtcNow;
            if (now >= nextSort)
            {
                nextSort = now.AddSeconds(2);
                SortSubs(); SortGens();
            }
            Color fc = Math.Abs(s.Frequency - 50.0) < 0.05 ? Pal.EvGreen : Math.Abs(s.Frequency - 50.0) < 0.15 ? Pal.Amber : Pal.Red;
            KpiTile(g, kpi[0], "GENERATION", N0(s.GenMw), "MW", Pal.Cyan, s.sGen, 90);
            KpiTile(g, kpi[1], "SYSTEM LOAD", N0(s.LoadMw), "MW", Pal.Yellow, s.sLoad, 90);
            KpiTile(g, kpi[2], "FREQUENCY", s.Frequency.ToString("0.000", Ci), "HZ", fc, s.sFreq, 90);
            KpiTile(g, kpi[3], "SPOT PRICE", N0(s.Price), "EUR/MWH", Pal.Amber, s.sPrice, 90);
            KpiTile(g, kpi[4], "CO2 OF THE MIX", N0(s.Co2), "G/KWH", s.Co2 < 80 ? Pal.EvGreen : s.Co2 < 200 ? Pal.Amber : Pal.Red, s.sCo2, 90);
            KpiTile(g, kpi[5], "LOW CARBON SHARE", N0(s.sRenew.Last), "%", Pal.EvGreen, s.sRenew, 90);
            DrawMix(g);
            DrawFreq(g, fc);
            DrawGauge(g);
            DrawLoad(g);
            DrawPrice(g);
            DrawCross(g);
            DrawSubs(g);
            DrawFlex(g);
            DrawGens(g);
            DrawAlarms(g);
            DrawDiagram(g);
        }

        void SortSubs()
        {
            List<int> idx = new List<int>();
            for (int i = 0; i < s.Subs.Length; i++) idx.Add(i);
            idx.Sort(delegate (int a, int b) { return s.Subs[b].Pct.CompareTo(s.Subs[a].Pct); });
            for (int i = 0; i < subOrder.Length; i++) subOrder[i] = i < idx.Count ? idx[i] : -1;
        }

        void SortGens()
        {
            List<int> idx = new List<int>();
            for (int i = 0; i < s.PlantOut.Length; i++) if (s.PlantCat[i] >= 0) idx.Add(i);
            idx.Sort(delegate (int a, int b) { return s.PlantOut[b].CompareTo(s.PlantOut[a]); });
            for (int i = 0; i < genOrder.Length; i++) genOrder[i] = i < idx.Count ? idx[i] : -1;
        }

        void DrawMix(Graphics g)
        {
            AxisTime(g, pMix, 5);
            Stack(g, pMix, s.sMix, Pal.Src);
            Line(g, pMix, s.sLoad, Pal.White, 2f, false, false);
            Ink.T(g, "LOAD", look.Lab, Pal.White, pMix.R.Left + 6f, pMix.Y(s.LoadMw) - 16f);
            // the legend: what each source gives now
            float lx = pMix.R.Right + 18f, ly = rMix.Y + 30f, rowH = (rMix.Height - 64f) / 8f;
            Ink.T(g, "TOTAL", look.Tiny, Pal.Muted, lx, ly - 2f);
            Ink.R(g, N0(s.GenMw) + " MW", look.Tiny, Pal.Pale, rMix.Right - 14f, ly - 2f);
            for (int i = 6; i >= 0; i--)
            {
                float y = ly + 18f + (6 - i) * rowH;
                g.FillRectangle(Ink.B(Pal.Src[i]), lx, y + 3f, 10f, 10f);
                Ink.T(g, Pal.SrcName[i], look.Small, Pal.Pale, lx + 16f, y);
                Ink.R(g, N0(s.Mix[i]), look.Small, Pal.Src[i], rMix.Right - 50f, y);
                Ink.R(g, (s.GenMw > 1 ? Math.Round(s.Mix[i] / s.GenMw * 100.0) : 0).ToString("0", Ci) + "%", look.Lab, Pal.Muted, rMix.Right - 14f, y + 2f);
            }
            float y2 = ly + 18f + 7 * rowH;
            Ink.T(g, s.Pump > 1 ? "EXPORT + PUMPING" : "EXPORT", look.Lab, Pal.Muted, lx, y2 + 2f);
            Ink.R(g, N0(s.Export + s.Pump) + " MW", look.Small, Pal.Muted, rMix.Right - 14f, y2);
        }

        void DrawFreq(Graphics g, Color fc)
        {
            AxisTime(g, pFreq, 4);
            Line(g, pFreq, s.sFreq, fc, 2.2f, false, false);
            Ink.T(g, s.Frequency.ToString("0.000", Ci), look.Kpi, fc, rFreq.X + 16f, rFreq.Y + 26f);
            Ink.T(g, "HZ", look.Small, Pal.Muted, rFreq.X + 130f, rFreq.Y + 44f);
            if (s.Ev != null && s.Ev.Kind == 1)
                Ink.R(g, "PLANT TRIP -" + (int)s.Ev.Mw + " MW", look.Tiny, Pal.Red, rFreq.Right - 14f, rFreq.Y + 28f);
            else Ink.R(g, "RESERVE " + (Math.Abs(s.Frequency - 50.0) < 0.05 ? "STANDBY" : "ACTIVE"), look.Tiny, Pal.Muted, rFreq.Right - 14f, rFreq.Y + 28f);
        }

        void DrawGauge(Graphics g)
        {
            float cx = rGauge.X + rGauge.Width / 2f, cy = rGauge.Y + rGauge.Height * 0.52f - 18f, r = Math.Min(rGauge.Width * 0.38f, rGauge.Height * 0.40f);
            Gauge(g, cx, cy, r, s.Co2, 400.0, new double[] { 80, 200, 400 }, new Color[] { Pal.Green, Pal.Amber, Pal.Red }, N0(s.Co2), "G CO2 PER KWH");
            Ink.T(g, "0", look.Lab, Pal.Muted, cx - r - 4f, cy + 6f); Ink.R(g, "400", look.Lab, Pal.Muted, cx + r + 8f, cy + 6f);
            // today's carbon curve underneath: forecast dashed, what has happened solid
            DayLines(g, pCo2, s.Co2Now, null, Pal.EvGreen);
            Ink.T(g, "TODAY, 00 TO 24 H", look.Lab, Pal.Muted, pCo2.R.Left, pCo2.R.Bottom + 2f);
        }

        // a day curve: a value every quarter of an hour, solid up to now
        void DayLines(Graphics g, Plot p, double[] real, double[] forecast, Color c)
        {
            GraphicsState st = g.Save();
            g.SetClip(Rectangle.Round(new RectangleF(p.R.X - 1f, p.R.Y - 3f, p.R.Width + 2f, p.R.Height + 6f)));
            if (forecast != null)
            {
                List<PointF> fp = new List<PointF>();
                for (int q = 0; q < 96; q++) fp.Add(new PointF(p.XOfT((q + 0.5) / 96.0), p.Y(forecast[q])));
                Pen d = new Pen(Pal.A(130, Pal.Muted), 1.4f); d.DashPattern = new float[] { 4f, 3f };
                if (fp.Count > 1) g.DrawLines(d, fp.ToArray());
                d.Dispose();
            }
            List<PointF> pts = new List<PointF>();
            for (int q = 0; q < 96; q++)
            {
                if (double.IsNaN(real[q])) continue;
                pts.Add(new PointF(p.XOfT((q + 0.5) / 96.0), p.Y(real[q])));
            }
            if (pts.Count > 1)
            {
                List<PointF> poly = new List<PointF>(pts);
                poly.Add(new PointF(pts[pts.Count - 1].X, p.R.Bottom)); poly.Add(new PointF(pts[0].X, p.R.Bottom));
                g.FillPolygon(Ink.B(Pal.A(40, c)), poly.ToArray());
                g.DrawLines(Ink.P(c, 2f), pts.ToArray());
            }
            float nx = p.XOfT(s.Hour / 24.0);
            g.DrawLine(Ink.P(Pal.A(160, Pal.White), 1f), nx, p.R.Top, nx, p.R.Bottom);
            g.Restore(st);
        }

        void DrawLoad(Graphics g)
        {
            AxisTime(g, pLoad, 4);
            Line(g, pLoad, s.sFore, Pal.Amber, 1.6f, false, true);
            Line(g, pLoad, s.sLoad, Pal.Cyan, 2.2f, true, false);
            double dev = s.LoadMw - s.ForecastMw;
            if (rLoad.Width > 440f) Ink.R(g, (dev >= 0 ? "+" : "") + N0(dev) + " MW VS FORECAST", look.Tiny, Math.Abs(dev) > 150 ? Pal.Amber : Pal.Muted, rLoad.Right - 14f, rLoad.Y + 8f);
            Ink.T(g, "LOAD", look.Lab, Pal.Cyan, pLoad.R.Left + 6f, pLoad.R.Bottom - 16f);
            Ink.T(g, "FORECAST", look.Lab, Pal.Amber, pLoad.R.Left + 50f, pLoad.R.Bottom - 16f);
        }

        void DrawPrice(Graphics g)
        {
            DayLines(g, pPrice, s.PriceNow, s.PriceFc, Pal.Amber);
            Ink.R(g, N0(s.Price) + " EUR/MWH", look.Tiny, Pal.Amber, rPrice.Right - 14f, rPrice.Y + 8f);
            Ink.T(g, "DASHED: DAY-AHEAD", look.Lab, Pal.Muted, pPrice.R.Left + 6f, pPrice.R.Top + 2f);
        }

        void DrawCross(Graphics g)
        {
            float x0 = rCross.X + 36f, x1 = rCross.Right - 18f, mid = (x0 + x1) / 2f, rowH = (rCross.Height - 70f) / 4f;
            g.DrawLine(Ink.P(Pal.A(120, Pal.Muted), 1f), mid, rCross.Y + 36f, mid, rCross.Bottom - 30f);
            for (int i = 0; i < 4; i++)
            {
                float y = rCross.Y + 40f + i * rowH;
                double v = s.CrossBorder[i];
                float len = (float)Math.Min(1.0, Math.Abs(v) / 300.0) * (x1 - x0) / 2f;
                Color c = v >= 0 ? Pal.Violet : Pal.Green;
                Ink.T(g, Sim.CrossName[i], look.Small, Pal.Pale, rCross.X + 10f, y + 1f);
                g.FillRectangle(Ink.B(Pal.A(220, c)), v >= 0 ? mid : mid - len, y + 2f, Math.Max(1f, len), rowH * 0.5f);
                Ink.C(g, N0(Math.Abs(v)), look.Lab, Pal.White, mid + (v >= 0 ? 1 : -1) * (len + 18f), y + 3f);
            }
            Ink.T(g, "EXPORT", look.Lab, Pal.Green, x0, rCross.Bottom - 20f); Ink.R(g, "IMPORT", look.Lab, Pal.Violet, x1, rCross.Bottom - 20f);
        }

        void DrawSubs(Graphics g)
        {
            for (int r = 0; r < subOrder.Length; r++)
            {
                if (subOrder[r] < 0) continue;
                Sub b = s.Subs[subOrder[r]];
                float y = subsY0 + r * subsRowH;
                Ink.T(g, Clip(b.Name.Length > 0 ? b.Name : b.Id, 20), look.Lab, Pal.Pale, rSubs.X + 10f, y + 1f);
                double fr = Math.Max(0.0, Math.Min(1.2, Math.Abs(b.Pct)));
                float bw = (subsX1 - subsX0) * (float)(fr / 1.2);
                g.FillRectangle(Ink.B(Pal.A(40, Pal.Muted)), subsX0, y + 2f, subsX1 - subsX0, subsRowH - 5f);
                g.FillRectangle(Ink.B(Pal.A(235, Pal.Load(b.Pct))), subsX0, y + 2f, Math.Max(1f, bw), subsRowH - 5f);
                Ink.R(g, b.Load < 0 ? "EXPORT " + F1(-b.Load) + " MW" : N0(b.Pct * 100.0) + "%  " + F1(b.Load) + " MW", look.Lab, b.Load < 0 ? Pal.Cyan : Pal.Load(b.Pct), rSubs.Right - 8f, y + 1f);
            }
        }

        void DrawFlex(Graphics g)
        {
            AxisTime(g, pFlex2, 3);
            Line(g, pFlex1, s.sBess, Pal.Cyan, 2f, true, false);
            Line(g, pFlex2, s.sCurtail, Pal.Violet, 2f, true, false);
            Ink.R(g, N0(s.Bess) + " MW", look.Tiny, Pal.Cyan, rFlex.Right - 14f, pFlex1.R.Top + 1f);
            Ink.R(g, F2(s.CurtailKw / 1000.0) + " MW", look.Tiny, Pal.Violet, rFlex.Right - 14f, pFlex2.R.Top + 1f);
        }

        void DrawGens(Graphics g)
        {
            float rowH = (rGens.Height - 44f) / genOrder.Length, x0 = rGens.X + 200f, x1 = rGens.Right - 80f;
            for (int r = 0; r < genOrder.Length; r++)
            {
                if (genOrder[r] < 0) continue;
                int i = genOrder[r];
                Plant p = s.City.Plants[i];
                float y = rGens.Y + 34f + r * rowH;
                Color c = Pal.Src[Math.Max(0, Math.Min(6, s.PlantCat[i]))];
                string nm = p.Name.Length > 0 ? p.Name.ToUpperInvariant() : p.Source.ToUpperInvariant() + " PLANT";
                Ink.T(g, Clip(nm, 25), look.Lab, c, rGens.X + 10f, y + 1f);
                float cw = x1 - x0, fl = cw * (float)Math.Min(1.0, s.PlantOut[i] / Math.Max(1.0, s.PlantCap[i]));
                g.FillRectangle(Ink.B(Pal.A(40, c)), x0, y + 3f, cw, rowH - 8f);
                g.FillRectangle(Ink.B(Pal.A(230, c)), x0, y + 3f, Math.Max(1f, fl), rowH - 8f);
                Ink.R(g, N0(s.PlantOut[i]), look.Lab, Pal.Pale, rGens.Right - 10f, y + 1f);
            }
        }

        void DrawAlarms(Graphics g)
        {
            // the strip: one tick per alarm, taller for the worse ones
            RectangleF strip = new RectangleF(rAlarm.X + 14f, rAlarm.Y + 30f, rAlarm.Width - 28f, 28f);
            g.FillRectangle(Ink.B(Pal.A(40, Pal.Muted)), strip);
            for (int i = 0; i < s.Alarms.Count; i++)
            {
                Alarm a = s.Alarms[i];
                double ago = (s.SimSec - a.SimSec) / 86400.0;
                if (ago < 0 || ago > 1) continue;
                float x = strip.Right - (float)ago * strip.Width;
                Color c = a.Sev == 2 ? Pal.Red : a.Sev == 1 ? Pal.Amber : Pal.EvGreen;
                float h = a.Sev == 2 ? strip.Height : a.Sev == 1 ? strip.Height * 0.7f : strip.Height * 0.4f;
                g.FillRectangle(Ink.B(c), x - 1.5f, strip.Bottom - h, 3f, h);
            }
            int rows = (int)((rAlarm.Height - 90f) / 19f);
            int shown = 0;
            for (int i = s.Alarms.Count - 1; i >= 0 && shown < rows; i--, shown++)
            {
                Alarm a = s.Alarms[i];
                Color c = a.Sev == 2 ? Pal.Red : a.Sev == 1 ? Pal.Amber : Pal.EvGreen;
                float y = rAlarm.Y + 82f + shown * 19f;
                Ink.T(g, Sim.ClockOf(a.SimSec / 3600.0), look.Small, Pal.Muted, rAlarm.X + 14f, y);
                Ink.T(g, a.Sev == 2 ? "ALARM" : a.Sev == 1 ? "WARN" : "INFO", look.Small, c, rAlarm.X + 70f, y);
                Ink.T(g, Clip(a.Text, (int)((rAlarm.Width - 160f) / 7.4f)), look.Small, Pal.Pale, rAlarm.X + 128f, y);
            }
        }

        // the system as a block diagram: sources, the transmission grid, and what takes the power
        void DrawDiagram(Graphics g)
        {
            RectangleF r = rDiag;
            float bw = (r.Width - 40f) * 0.30f, mw = (r.Width - 40f) * 0.30f, top = r.Y + 36f, hh = r.Height - 50f;
            float x0 = r.X + 14f, xm = x0 + bw + (r.Width - 28f - bw - mw - bw) / 2f, x2 = r.Right - 14f - bw;
            string[] names = { "NUCLEAR", "HYDRO", "SOLAR+WIND", "GAS+WASTE", "IMPORT" };
            double[] vals = { s.Mix[0], s.Mix[1], s.Mix[2] + s.Mix[3], s.Mix[4] + s.Mix[5], s.Mix[6] };
            Color[] cols = { Pal.Src[0], Pal.Src[1], Pal.Src[2], Pal.Src[5], Pal.Src[6] };
            float rowH = hh / 5f;
            bool one = rowH < 36f;        // small screen: a name and a number on one line
            double t = Environment.TickCount / 1000.0;
            for (int i = 0; i < 5; i++)
            {
                RectangleF b = new RectangleF(x0, top + i * rowH + 2f, bw, rowH - 6f);
                g.FillRectangle(Ink.B(Pal.A(50, cols[i])), b);
                g.DrawRectangle(Ink.P(Pal.A(200, cols[i]), 1f), b.X, b.Y, b.Width, b.Height);
                if (one) Ink.T(g, Clip(names[i], 7) + " " + N0(vals[i]), look.Lab, cols[i], b.X + 4f, b.Y + (b.Height - 12f) / 2f);
                else
                {
                    Ink.T(g, names[i], look.Lab, cols[i], b.X + 6f, b.Y + 3f);
                    Ink.T(g, N0(vals[i]), look.Tiny, Pal.Pale, b.X + 6f, b.Y + 17f);
                }
                Arrow(g, b.Right, b.Y + b.Height / 2f, xm, top + hh / 2f, cols[i], t, Math.Max(0.1, Math.Min(1.0, vals[i] / 3000.0)));
            }
            RectangleF m = new RectangleF(xm, top + hh * 0.2f, mw, hh * 0.6f);
            g.FillRectangle(Ink.B(Pal.A(60, Pal.Cyan)), m); g.DrawRectangle(Ink.P(Pal.Cyan, 1.4f), m.X, m.Y, m.Width, m.Height);
            Ink.C(g, "380 / 220 KV", look.Lab, Pal.Cyan, m.X + m.Width / 2f, m.Y + 6f);
            Ink.C(g, N0(s.GenMw) + " MW", look.Tiny, Pal.Pale, m.X + m.Width / 2f, m.Y + 24f);
            Ink.C(g, s.Frequency.ToString("0.00", Ci) + " HZ", look.Lab, Pal.EvGreen, m.X + m.Width / 2f, m.Y + 44f);
            string[] tn = { "CITY LOAD", "EV CHARGING", "RAIL TRACTION", "EXPORT+PUMP" };
            double[] tv = { s.CityMw * (s.LoadMw / Math.Max(1.0, s.CityMw)) - s.ChargeKw / 1000.0 - 0.0, s.ChargeKw / 1000.0, s.RailMw, s.Export + s.Pump };
            tv[0] = s.LoadMw;
            Color[] tc = { Pal.Yellow, Pal.EvGreen, Pal.Orange, Pal.Green };
            float rh2 = hh / 4f;
            for (int i = 0; i < 4; i++)
            {
                RectangleF b = new RectangleF(x2, top + i * rh2 + 2f, bw, rh2 - 6f);
                g.FillRectangle(Ink.B(Pal.A(50, tc[i])), b);
                g.DrawRectangle(Ink.P(Pal.A(200, tc[i]), 1f), b.X, b.Y, b.Width, b.Height);
                if (rh2 < 36f) Ink.T(g, Clip(tn[i], 6) + " " + N0(tv[i]), look.Lab, tc[i], b.X + 4f, b.Y + (b.Height - 12f) / 2f);
                else
                {
                    Ink.T(g, tn[i], look.Lab, tc[i], b.X + 6f, b.Y + 3f);
                    Ink.T(g, N0(tv[i]) + " MW", look.Tiny, Pal.Pale, b.X + 6f, b.Y + 17f);
                }
                Arrow(g, m.Right, top + hh / 2f + (i - 1.5f) * rh2 * 0.3f, b.X, b.Y + b.Height / 2f, tc[i], t, Math.Max(0.1, Math.Min(1.0, tv[i] / 3000.0)));
            }
        }

        // a line with dots running along it; busier flows are denser
        void Arrow(Graphics g, float x1, float y1, float x2, float y2, Color c, double t, double strength)
        {
            g.DrawLine(Ink.P(Pal.A(70, c), 1.5f), x1, y1, x2, y2);
            float len = (float)Math.Sqrt((x2 - x1) * (x2 - x1) + (y2 - y1) * (y2 - y1));
            if (len < 4f) return;
            int n = Math.Max(1, (int)(len / (46f - 30f * (float)strength)));
            for (int i = 0; i < n; i++)
            {
                double u = ((t * 0.6 * (0.5 + strength) + i / (double)n) % 1.0);
                g.FillEllipse(Ink.B(Pal.A(230, c)), x1 + (x2 - x1) * (float)u - 2f, y1 + (y2 - y1) * (float)u - 2f, 4f, 4f);
            }
        }
    }

    // ====================================================================== the charging network
    class ChargingScene : DashScene
    {
        RectangleF[] kpi = new RectangleF[6];
        RectangleF rPow, rSess, rDonut, rHour, rSoc, rHeat, rCount, rCurve, rOcpp, rHub;
        Plot pPow, pSess1, pSess2, pHour, pSoc, pCurve, pMsg;
        float heatX0, heatY0, heatCw, heatRh;

        // the session shown on the charge curve
        Car feat; Site featSite; Conn featConn;
        readonly List<PointF> trace = new List<PointF>();
        DateTime nextTrace = DateTime.MinValue, nextPick = DateTime.MinValue;

        public ChargingScene(SaverForm form) : base(form)
        {
            float kh = 76f, bodyTop = Top + kh + Gap, bodyH = Bottom - bodyTop;
            float hA = bodyH * 0.35f, hB = bodyH * 0.32f, hC = bodyH - hA - hB - 2f * Gap;
            for (int i = 0; i < 6; i++) kpi[i] = Cols(i * 2, i * 2 + 2, Top, kh);
            float yA = bodyTop, yB = yA + hA + Gap, yC = yB + hB + Gap;
            rPow = Cols(0, 6, yA, hA); rSess = Cols(6, 9, yA, hA); rDonut = Cols(9, 12, yA, hA);
            rHour = Cols(0, 4, yB, hB); rSoc = Cols(4, 7, yB, hB); rHeat = Cols(7, 12, yB, hB);
            rCount = Cols(0, 2, yC, hC); rCurve = Cols(2, 5, yC, hC); rOcpp = Cols(5, 9, yC, hC); rHub = Cols(9, 12, yC, hC);
            pPow = new Plot(Inner(rPow, 58f, 34f, 14f, 26f), 0, 6, 240);
            float hs = (rSess.Height - 34f - 52f) / 2f;
            pSess1 = new Plot(new RectangleF(rSess.X + 52f, rSess.Y + 34f, rSess.Width - 66f, hs), 0, Math.Max(10, s.ConnTotal), 240);
            pSess2 = new Plot(new RectangleF(rSess.X + 52f, rSess.Y + 34f + hs + 30f, rSess.Width - 66f, hs - 6f), 0, 100, 240);
            pHour = new Plot(Inner(rHour, 50f, 34f, 14f, 24f), 0, 6, 24);
            pSoc = new Plot(Inner(rSoc, 44f, 40f, 14f, 30f), 0, 10, 10);
            pCurve = new Plot(Inner(rCurve, 52f, 58f, 14f, 30f), 0, 150, 100);
            pMsg = new Plot(new RectangleF(rOcpp.X + 52f, rOcpp.Bottom - 74f, rOcpp.Width - 66f, 48f), 0, 100, 240);
        }

        protected override string TitleText() { return "THE GRID  //  CHARGING NETWORK  //  " + s.City.Name.ToUpperInvariant(); }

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
            Panel(g, rSess, "SESSIONS");
            Ink.T(g, "ACTIVE SESSIONS", look.Lab, Pal.Cyan, pSess1.R.Left + 6f, pSess1.R.Top + 1f);
            Ink.T(g, "STARTED IN THE LAST 15 MIN OF GRID TIME", look.Lab, Pal.EvGreen, pSess2.R.Left + 6f, pSess2.R.Top + 1f);
            AxisY(g, pSess1, 3, delegate (double v) { return N0(v); });
            Panel(g, rDonut, "CONNECTORS");
            Panel(g, rHour, "CHARGING POWER BY HOUR OF THE DAY, MW");
            for (int h = 0; h < 24; h += 3) Ink.C(g, h.ToString("00"), look.Lab, Pal.Muted, pHour.R.Left + (h + 0.5f) * pHour.R.Width / 24f, pHour.R.Bottom + 4f);
            Panel(g, rSoc, "BATTERY CHARGE OF THE CARS CHARGING NOW");
            for (int b = 0; b < 10; b += 2) Ink.C(g, (b * 10) + "%", look.Lab, Pal.Muted, pSoc.R.Left + (b + 0.5f) * pSoc.R.Width / 10f, pSoc.R.Bottom + 4f);
            Panel(g, rHeat, "HOW BUSY THE BIGGEST SITES ARE, BY HOUR OF THE DAY");
            heatX0 = rHeat.X + 190f; heatY0 = rHeat.Y + 50f;
            int rows = s.UtilSites.Length;
            heatCw = (rHeat.Right - 20f - heatX0) / 24f; heatRh = (rHeat.Height - 74f) / Math.Max(1, rows);
            for (int h = 0; h < 24; h += 3) Ink.C(g, h.ToString("00"), look.Lab, Pal.Muted, heatX0 + (h + 0.5f) * heatCw, rHeat.Y + 32f);
            for (int i = 0; i < rows; i++)
            {
                Site st = s.Sites[s.UtilSites[i]];
                Ink.T(g, Clip(st.Name.Length > 0 ? st.Name : st.Id, 22) + " " + st.Cap, look.Lab, Pal.Pale, rHeat.X + 10f, heatY0 + i * heatRh + (heatRh - 12f) / 2f);
            }
            Panel(g, rCount, "DELIVERED TODAY");
            Panel(g, rCurve, "CHARGE CURVE OF A LIVE SESSION");
            Panel(g, rOcpp, "OCPP STREAM, MESSAGES PER SECOND");
            Panel(g, rHub, "SITE SCHEMATIC");
        }

        // ------------------------------------------------------------------ the live parts

        protected override void PaintLive(Graphics g)
        {
            int free = 0, total = 0, reserved = 0;
            foreach (Site st in s.Sites) foreach (Conn c in st.Cn) { total++; if (c.State == 0 && c.Car == null) free++; else if (c.Car != null && c.Car.State != 4) reserved++; }
            KpiTile(g, kpi[0], "ACTIVE SESSIONS", N0(s.ChargingNow), "OF " + total, Pal.Cyan, s.sActive, 90);
            KpiTile(g, kpi[1], "CHARGING POWER", F2(s.ChargeKw / 1000.0), "MW", Pal.EvGreen, s.sTot, 90);
            KpiTile(g, kpi[2], "DELIVERED TODAY", F1(s.EnergyToday / 1000.0), "MWH", Pal.Yellow, null, 0);
            KpiTile(g, kpi[3], "SESSIONS TODAY", N0(s.SessionsToday), "", Pal.Pale, s.sPer15, 90);
            KpiTile(g, kpi[4], "CONNECTORS FREE", N0(total > 0 ? free * 100.0 / total : 0), "%", free * 5 < total ? Pal.Amber : Pal.EvGreen, null, 0);
            KpiTile(g, kpi[5], "CARS WAITING", N0(s.QueuedNow), s.FaultsNow + " FAULTS", s.QueuedNow > 5 ? Pal.Amber : Pal.Cyan, s.sQueue, 90);
            DrawPower(g);
            DrawSessions(g);
            DrawDonut(g, free, reserved, total);
            DrawHours(g);
            DrawSoc(g);
            DrawHeat(g);
            DrawCounters(g);
            DrawCurve(g);
            DrawOcpp(g);
            DrawHub(g);
        }

        void DrawPower(Graphics g)
        {
            float lo, hi;
            s.sDemand.Range(240, out lo, out hi);
            float h2, h3; s.sAc.Range(240, out lo, out h2); s.sDc.Range(240, out lo, out h3);
            double top = NiceCeil(Math.Max(1.0, Math.Max(hi, h2 + h3) * 1.2));
            pPow.Hi = top;
            AxisY(g, pPow, 4, delegate (double v) { return F1(v); });
            AxisTime(g, pPow, 5);
            Stack(g, pPow, new Series[] { s.sAc, s.sDc }, new Color[] { Pal.Cyan, Pal.EvGreen });
            Line(g, pPow, s.sDemand, Pal.Amber, 1.6f, false, true);
            float lx = pPow.R.Left + 8f, ly = pPow.R.Top + 2f;
            g.FillRectangle(Ink.B(Pal.Cyan), lx, ly + 3f, 10f, 10f); Ink.T(g, "AC  " + F2(s.AcKw / 1000.0) + " MW", look.Lab, Pal.Pale, lx + 14f, ly + 1f);
            g.FillRectangle(Ink.B(Pal.EvGreen), lx + 120f, ly + 3f, 10f, 10f); Ink.T(g, "DC FAST  " + F2(s.DcKw / 1000.0) + " MW", look.Lab, Pal.Pale, lx + 134f, ly + 1f);
            g.FillRectangle(Ink.B(Pal.Amber), lx + 280f, ly + 3f, 10f, 10f); Ink.T(g, "WANTED  " + F2(s.DemandKw / 1000.0) + " MW", look.Lab, Pal.Pale, lx + 294f, ly + 1f);
            double held = (s.DemandKw - s.ChargeKw) / 1000.0;
            Ink.R(g, held > 0.02 ? "SMART CHARGING HOLDS BACK " + F2(held) + " MW" : "NO LIMITS ACTIVE", look.Tiny, held > 0.02 ? Pal.Violet : Pal.Muted, rPow.Right - 14f, rPow.Y + 9f);
        }

        void DrawSessions(Graphics g)
        {
            AxisTime(g, pSess2, 3);
            Line(g, pSess1, s.sActive, Pal.Cyan, 2f, true, false);
            float lo, hi; s.sPer15.Range(240, out lo, out hi);
            pSess2.Hi = NiceCeil(Math.Max(5.0, hi * 1.2));
            AxisY(g, pSess2, 2, delegate (double v) { return N0(v); });
            Line(g, pSess2, s.sPer15, Pal.EvGreen, 2f, true, false);
            Ink.R(g, N0(s.ChargingNow), look.Tiny, Pal.Cyan, rSess.Right - 14f, pSess1.R.Top + 1f);
            Ink.R(g, N0(s.SessionsPer15), look.Tiny, Pal.EvGreen, rSess.Right - 14f, pSess2.R.Top + 1f);
        }

        void DrawDonut(Graphics g, int free, int reserved, int total)
        {
            float cx = rDonut.X + rDonut.Width * 0.30f, cy = rDonut.Y + rDonut.Height * 0.50f + 6f, r = Math.Min(rDonut.Width * 0.24f, rDonut.Height * 0.36f);
            RectangleF box = new RectangleF(cx - r, cy - r, r * 2f, r * 2f);
            int ch = s.ChargingNow, fl = s.FaultsNow, fr = Math.Max(0, total - ch - fl - reserved);
            int[] v = { ch, reserved, fr, fl };
            Color[] c = { Pal.Cyan, Pal.Yellow, Pal.EvGreen, Pal.Red };
            string[] nm = { "CHARGING", "PLUGGING IN", "FREE", "FAULT" };
            float a = -90f;
            float w = r * 0.32f;
            for (int i = 0; i < 4; i++)
            {
                float sweep = total > 0 ? 360f * v[i] / total : 0f;
                if (sweep > 0.3f) g.DrawArc(Ink.P(Pal.A(225, c[i]), w), box, a, Math.Max(0.5f, sweep - 1.2f));
                a += sweep;
            }
            Ink.C(g, N0(total > 0 ? ch * 100.0 / total : 0) + "%", look.Kpi, Pal.Pale, cx, cy - 20f);
            Ink.C(g, "IN USE", look.Small, Pal.Muted, cx, cy + 12f);
            float lx = rDonut.X + rDonut.Width * 0.58f, ly = rDonut.Y + 34f;
            for (int i = 0; i < 4; i++)
            {
                g.FillRectangle(Ink.B(c[i]), lx, ly + i * 24f + 3f, 10f, 10f);
                Ink.T(g, nm[i], look.Small, Pal.Pale, lx + 16f, ly + i * 24f);
                Ink.R(g, N0(v[i]), look.Small, c[i], rDonut.Right - 14f, ly + i * 24f);
            }
            int dcAll = 0, dcUse = 0, acAll = 0, acUse = 0;
            foreach (Site st in s.Sites) foreach (Conn cn in st.Cn) { if (cn.Dc) { dcAll++; if (cn.Car != null) dcUse++; } else { acAll++; if (cn.Car != null) acUse++; } }
            float by = ly + 4 * 24f + 12f;
            Ink.T(g, "DC FAST", look.Lab, Pal.EvGreen, lx, by); Ink.R(g, dcUse + " / " + dcAll, look.Lab, Pal.Pale, rDonut.Right - 14f, by);
            g.FillRectangle(Ink.B(Pal.A(40, Pal.Muted)), lx, by + 16f, rDonut.Right - 14f - lx, 7f);
            g.FillRectangle(Ink.B(Pal.EvGreen), lx, by + 16f, Math.Max(1f, (rDonut.Right - 14f - lx) * dcUse / Math.Max(1, dcAll)), 7f);
            Ink.T(g, "AC", look.Lab, Pal.Cyan, lx, by + 30f); Ink.R(g, acUse + " / " + acAll, look.Lab, Pal.Pale, rDonut.Right - 14f, by + 30f);
            g.FillRectangle(Ink.B(Pal.A(40, Pal.Muted)), lx, by + 46f, rDonut.Right - 14f - lx, 7f);
            g.FillRectangle(Ink.B(Pal.Cyan), lx, by + 46f, Math.Max(1f, (rDonut.Right - 14f - lx) * acUse / Math.Max(1, acAll)), 7f);
        }

        void DrawHours(Graphics g)
        {
            float mx = 1f;
            for (int h = 0; h < 24; h++) mx = Math.Max(mx, s.HourMw[h]);
            pHour.Hi = NiceCeil(mx * 1.15);
            AxisY(g, pHour, 3, delegate (double v) { return F1(v); });
            float bw = pHour.R.Width / 24f;
            int cur = (int)s.Hour;
            for (int h = 0; h < 24; h++)
            {
                float y = pHour.Y(s.HourMw[h]);
                bool past = h < cur && s.HourLive[h], now = h == cur;
                Color c = now ? Pal.Amber : past ? Pal.EvGreen : Pal.Muted;
                g.FillRectangle(Ink.B(Pal.A(now ? 240 : past ? 210 : 70, c)), pHour.R.Left + h * bw + 2f, y, bw - 4f, Math.Max(1f, pHour.R.Bottom - y));
            }
            Ink.R(g, "NOW " + F2(s.ChargeKw / 1000.0) + " MW", look.Tiny, Pal.Amber, rHour.Right - 14f, rHour.Y + 9f);
            Ink.T(g, "GREEN: TODAY   GREY: YESTERDAY", look.Lab, Pal.Muted, pHour.R.Left + 6f, pHour.R.Top + 1f);
        }

        void DrawSoc(Graphics g)
        {
            int[] bins = new int[10]; int n = 0; double sum = 0;
            foreach (Car m in s.Cars) if (m.State == 4) { bins[Math.Min(9, (int)(m.Soc * 10f))]++; n++; sum += m.Soc; }
            int mx = 5; foreach (int b in bins) mx = Math.Max(mx, b);
            pSoc.Hi = NiceCeil(mx * 1.15);
            AxisY(g, pSoc, 3, delegate (double v) { return N0(v); });
            float bw = pSoc.R.Width / 10f;
            for (int i = 0; i < 10; i++)
            {
                float y = pSoc.Y(bins[i]);
                Color c = Pal.Lerp(Pal.Red, Pal.EvGreen, i / 9.0);
                g.FillRectangle(Ink.B(Pal.A(225, c)), pSoc.R.Left + i * bw + 3f, y, bw - 6f, Math.Max(1f, pSoc.R.Bottom - y));
                if (bins[i] > 0) Ink.C(g, bins[i].ToString(Ci), look.Lab, Pal.Pale, pSoc.R.Left + (i + 0.5f) * bw, y - 14f);
            }
            if (rSoc.Width > 470f) Ink.R(g, n > 0 ? "AVERAGE " + N0(sum / n * 100.0) + "%   " + n + " CARS" : "NO CARS CHARGING", look.Tiny, Pal.Pale, rSoc.Right - 14f, rSoc.Y + 9f);
            else if (n > 0) Ink.R(g, N0(sum / n * 100.0) + "% AVG", look.Tiny, Pal.Pale, rSoc.Right - 14f, rSoc.Y + 9f);
        }

        void DrawHeat(Graphics g)
        {
            int cur = (int)s.Hour;
            for (int i = 0; i < s.UtilSites.Length; i++)
                for (int h = 0; h < 24; h++)
                {
                    float v = Math.Max(0f, Math.Min(1f, s.Util[i][h]));
                    Color c = v < 0.5f ? Pal.Lerp(Color.FromArgb(10, 30, 60), Pal.Cyan, v / 0.5) : Pal.Lerp(Pal.Cyan, Pal.Amber, (v - 0.5) / 0.5);
                    if (h > cur) c = Pal.A(110, c);
                    g.FillRectangle(Ink.B(c), heatX0 + h * heatCw + 1f, heatY0 + i * heatRh + 1f, heatCw - 2f, heatRh - 2f);
                }
            float x = heatX0 + (float)s.Hour * heatCw;
            g.DrawLine(Ink.P(Pal.White, 1.5f), x, heatY0 - 4f, x, heatY0 + s.UtilSites.Length * heatRh);
            Ink.R(g, "NOW " + Sim.ClockOf(s.Hour), look.Tiny, Pal.White, rHeat.Right - 14f, rHeat.Y + 9f);
            // the scale
            Ink.T(g, "BUSY", look.Lab, Pal.Muted, heatX0, rHeat.Bottom - 20f);
            for (int i = 0; i < 10; i++)
            {
                double v = i / 9.0;
                Color c = v < 0.5 ? Pal.Lerp(Color.FromArgb(10, 30, 60), Pal.Cyan, v / 0.5) : Pal.Lerp(Pal.Cyan, Pal.Amber, (v - 0.5) / 0.5);
                g.FillRectangle(Ink.B(c), heatX0 + 40f + i * 16f, rHeat.Bottom - 20f, 15f, 10f);
            }
            Ink.T(g, "0%", look.Lab, Pal.Muted, heatX0 + 40f, rHeat.Bottom - 34f); if (rHeat.Right - heatX0 > 560f) Ink.T(g, "100% OF CONNECTORS IN USE OR QUEUED", look.Lab, Pal.Muted, heatX0 + 210f, rHeat.Bottom - 20f); else Ink.T(g, "100%", look.Lab, Pal.Muted, heatX0 + 210f, rHeat.Bottom - 20f);
        }

        void DrawCounters(Graphics g)
        {
            double kwh = s.EnergyToday;
            double km = kwh / 0.18, co2 = kwh * (0.88 - s.Co2 / 1000.0);
            string[] lab = { "ENERGY, KWH", "RANGE ADDED, KM", "CO2 AVOIDED, KG", "SESSIONS" };
            string[] val = { N0(kwh), N0(km), N0(co2), N0(s.SessionsToday) };
            Color[] col = { Pal.Yellow, Pal.Cyan, Pal.EvGreen, Pal.Pale };
            float y = rCount.Y + 34f, rh = (rCount.Height - 44f) / 4f;
            for (int i = 0; i < 4; i++)
            {
                if (rh < 44f)
                {
                    // small screen: the number under the name would not fit, so they share a line
                    Ink.T(g, lab[i], look.Lab, Pal.Muted, rCount.X + 12f, y + i * rh + 2f);
                    Ink.R(g, val[i], look.Small, col[i], rCount.Right - 12f, y + i * rh);
                }
                else
                {
                    Ink.T(g, lab[i], look.Lab, Pal.Muted, rCount.X + 12f, y + i * rh);
                    Ink.T(g, val[i], look.Mid, col[i], rCount.X + 12f, y + i * rh + 14f);
                }
            }
        }

        // ------------------------------------------------------------------ the charge curve

        void PickFeatured()
        {
            DateTime now = DateTime.UtcNow;
            bool ok = feat != null && feat.State == 4 && feat.Kw > 0.5f && feat.Soc < feat.Target - 0.02f && feat.Conn >= 0;
            if (ok || now < nextPick) return;
            nextPick = now.AddSeconds(1);
            Car best = null; float bs = -1f;
            foreach (Car m in s.Cars)
            {
                if (m.State != 4 || m.Site < 0 || m.Conn < 0) continue;
                Conn c = s.Sites[m.Site].Cn[m.Conn];
                // a fast charge from a low battery makes the longest, most telling curve
                float score = (c.Dc ? 1f : 0f) + (1f - m.Soc) * 2f + c.MaxKw / 300f + s.Sites[m.Site].Cn.Length / 25f;
                if (score > bs && m.Soc < m.Target - 0.1f) { bs = score; best = m; }
            }
            feat = best;
            trace.Clear();
            if (feat != null) { featSite = s.Sites[feat.Site]; featConn = featSite.Cn[feat.Conn]; }
        }

        void DrawCurve(Graphics g)
        {
            PickFeatured();
            DateTime now = DateTime.UtcNow;
            if (feat == null) { Ink.T(g, "WAITING FOR A SESSION", look.Small, Pal.Muted, rCurve.X + 14f, rCurve.Y + 40f); return; }
            if (now >= nextTrace) { nextTrace = now.AddMilliseconds(250); trace.Add(new PointF(feat.Soc, feat.Kw)); if (trace.Count > 500) trace.RemoveAt(0); }
            double cap = Math.Min(featConn.MaxKw, featConn.Dc ? feat.VMax : feat.AcMax);
            pCurve.Hi = Math.Max(10.0, Math.Ceiling(cap * 1.15 / 10.0) * 10.0);
            pCurve.Lo = 0;
            AxisY(g, pCurve, 3, delegate (double v) { return N0(v); });
            for (int i = 0; i <= 10; i += 2) Ink.C(g, (i * 10) + "%", look.Lab, Pal.Muted, pCurve.R.Left + pCurve.R.Width * i / 10f, pCurve.R.Bottom + 4f);
            // what the car would take if nothing held it back
            Car tmp = new Car(); tmp.VMax = feat.VMax; tmp.AcMax = feat.AcMax; tmp.Taper = feat.Taper;
            List<PointF> exp = new List<PointF>();
            for (int i = 0; i <= 60; i++)
            {
                tmp.Soc = i / 60f * feat.Target;
                exp.Add(new PointF(pCurve.R.Left + pCurve.R.Width * tmp.Soc, pCurve.Y(Sim.CarDemand(tmp, featConn))));
            }
            Pen d = new Pen(Pal.A(150, Pal.Amber), 1.4f); d.DashPattern = new float[] { 4f, 3f };
            g.DrawLines(d, exp.ToArray()); d.Dispose();
            if (trace.Count > 1)
            {
                PointF[] pts = new PointF[trace.Count];
                for (int i = 0; i < pts.Length; i++) pts[i] = new PointF(pCurve.R.Left + pCurve.R.Width * trace[i].X, pCurve.Y(trace[i].Y));
                g.DrawLines(Ink.P(Pal.EvGreen, 2.4f), pts);
            }
            float px = pCurve.R.Left + pCurve.R.Width * feat.Soc, py = pCurve.Y(feat.Kw);
            g.FillEllipse(Ink.B(Pal.White), px - 4f, py - 4f, 8f, 8f);
            g.DrawEllipse(Ink.P(Pal.A(160, Pal.EvGreen), 1.5f), px - 8f, py - 8f, 16f, 16f);
            Ink.T(g, featSite.Id + "*" + (feat.Conn + 1) + "  " + (featConn.Dc ? "DC " : "AC ") + N0(featConn.MaxKw) + " KW  " + N0(feat.CapKwh) + " KWH BATTERY", look.Lab, Pal.Cyan, rCurve.X + 12f, rCurve.Y + 28f);
            Ink.T(g, N0(feat.Kw) + " KW  " + N0(feat.Soc * 100f) + "%", look.Tiny, Pal.EvGreen, pCurve.R.Left + 6f, pCurve.R.Top - 2f);
            Ink.R(g, featSite.Fac < 0.97f ? "SMART CHARGING " + N0(featSite.Fac * 100f) + "%" : "FULL POWER", look.Tiny, featSite.Fac < 0.97f ? Pal.Violet : Pal.Muted, rCurve.Right - 14f, rCurve.Y + 9f);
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

        // the site that the curve is of, as a block diagram: grid connection, transformer, controller, connectors
        void DrawHub(Graphics g)
        {
            Site st = featSite;
            if (st == null) { Ink.T(g, "NO SITE", look.Small, Pal.Muted, rHub.X + 14f, rHub.Y + 40f); return; }
            RectangleF r = rHub;
            Ink.R(g, Clip(st.Name.Length > 0 ? st.Name.ToUpperInvariant() : st.Id, 26), look.Lab, Pal.Muted, r.Right - 12f, r.Y + 10f);
            float bw = r.Width - 28f, bh = (r.Height - 52f) / 4f - 10f, x = r.X + 14f, y = r.Y + 34f;
            double t = Environment.TickCount / 1000.0;
            double load = st.LoadKw, lim = Math.Min(st.LimitKw, 1e9);
            string[] t1 = { "GRID CONNECTION 20 KV", "TRANSFORMER " + N0(st.TrafoKva) + " KVA", "SITE CONTROLLER: LIMIT " + N0(st.LimitKw * st.GridFac) + " KW", "CONNECTORS " + st.Charging + " CHARGING / " + st.Cn.Length };
            string[] t2 = { N0(load / 1000.0 * 1000.0) + " KW DRAWN", "LOAD " + N0(st.TrafoKva > 0 ? load / st.TrafoKva * 100.0 : 0) + "%", "CARS WANT " + N0(st.DemandKw) + " KW, GET " + N0(st.Fac * 100f) + "%", st.Queue.Count + " WAITING" };
            Color[] cc = { Pal.Cyan, st.TrafoKva > 0 && load / st.TrafoKva > 0.8 ? Pal.Amber : Pal.EvGreen, st.Throttling ? Pal.Violet : Pal.EvGreen, Pal.EvGreen };
            for (int i = 0; i < 4; i++)
            {
                RectangleF b = new RectangleF(x, y + i * (bh + 10f), bw, bh);
                g.FillRectangle(Ink.B(Pal.A(46, cc[i])), b);
                g.DrawRectangle(Ink.P(Pal.A(210, cc[i]), 1.3f), b.X, b.Y, b.Width, b.Height);
                if (bh < 44f) Ink.T(g, Clip(t1[i], (int)((bw - 12f) / 6.6f)), look.Lab, cc[i], b.X + 6f, b.Y + (b.Height - 12f) / 2f);
                else
                {
                    Ink.T(g, t1[i], look.Lab, cc[i], b.X + 8f, b.Y + 4f);
                    Ink.T(g, t2[i], look.Tiny, Pal.Pale, b.X + 8f, b.Y + 20f);
                }
                if (i < 3)
                {
                    float ax = b.X + bw / 2f;
                    g.DrawLine(Ink.P(Pal.A(90, cc[i]), 1.5f), ax, b.Bottom, ax, b.Bottom + 10f);
                    double u = (t * 0.8 + i * 0.3) % 1.0;
                    g.FillEllipse(Ink.B(cc[i]), ax - 2.5f, b.Bottom + (float)u * 10f - 2f, 5f, 5f);
                }
            }
        }
    }
}
