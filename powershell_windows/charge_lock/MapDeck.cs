// The control room parts of display 1: a header with the state of the system and the numbers of the day, the card with
// the network, the incident table (MapOps.cs), the operators by power, the operations log with a severity for every line, and the
// box with the day. They sit at the edges, in places that are laid out once, so nothing is drawn over anything else and the
// labels on the map keep out of them.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;

namespace ChargeLock
{
    partial class MapScene
    {
        RectangleF rLock, rStrip, rHud, rNet, rInc, rOpr, rBox, rTick;
        bool showStrip, showOpr;

        void Layout()
        {
            float cx = W - 466f, cw = 430f;
            rLock = new RectangleF(30f, 30f, 680f, 200f);
            showStrip = W >= 1600;
            rStrip = new RectangleF(726f, 28f, Math.Max(300f, W - 520f - 726f), 68f);
            rHud = new RectangleF(W - 500f, 24f, 470f, 76f);
            rNet = new RectangleF(cx, 108f, cw, 214f);
            rInc = new RectangleF(cx, rNet.Bottom + 10f, cw, 262f);
            rBox = new RectangleF(cx, H - 36f - 206f, cw, 206f);
            rOpr = new RectangleF(cx, rInc.Bottom + 10f, cw, 158f);
            showOpr = rOpr.Bottom < rBox.Y - 8f;
            float th = 36f + 9 * 20f + 12f;
            rTick = new RectangleF(36f, H - 36f - th, 790f, th);
        }

        // the places on the screen that the map's labels and callouts must stay out of
        void ReservePanels()
        {
            taken.Add(rLock);
            if (showStrip) taken.Add(rStrip);
            taken.Add(rHud); taken.Add(rNet); taken.Add(rInc); taken.Add(rBox);
            if (showOpr) taken.Add(rOpr);
            taken.Add(new RectangleF(rTick.X - 4f, rTick.Y - 34f, rTick.Width + 8f, rTick.Height + 38f));
            ReserveCallouts();
        }

        // ------------------------------------------------------------------ the header

        // the state of the whole system in one line, and the numbers of the day
        void DrawStrip(Graphics g)
        {
            if (!showStrip) return;
            RectangleF r = rStrip;
            int sev; string status = s.Status(out sev);
            Color sc = Sev.Col(sev);
            Hud.Panel(g, r, sc, 1.0, 12f);
            float pulse = (float)(0.55 + 0.45 * Math.Sin(Secs() * (sev == Sev.Crit ? 5.0 : 2.0)));
            g.FillEllipse(Ink.B(Pal.Af(0.25 * pulse, sc)), r.X + 14f, r.Y + 8f, 16f, 16f);
            g.FillEllipse(Ink.B(sc), r.X + 18f, r.Y + 12f, 8f, 8f);
            Ink.T(g, status, look.Small, sc, r.X + 40f, r.Y + 9f);
            Ink.R(g, "NETWORK OPERATIONS", look.Lab, Pal.Muted, r.Right - 16f, r.Y + 11f);
            string[] lab = { "AVAILABILITY", "UTILISATION", "ENERGY TODAY, MWH", "REVENUE TODAY, CHF", "CO2 AVOIDED, T" };
            string[] val = { Ui.Pct(Anim.Roll("m.av", s.Availability)), Ui.Pct(Anim.Roll("m.ut", s.Utilisation)), Ui.F1(Anim.Roll("m.kwh", s.TodayKwh / 1000.0)), Ui.N0(Anim.Roll("m.rev", s.TodayRev)), Ui.F1(Anim.Roll("m.co2", s.TodayCo2T)) };
            Color[] col = { s.Availability >= 99.0 ? Pal.Free : s.Availability >= 97.0 ? Pal.Amber : Pal.Fault, Pal.Charging, Pal.Plugging, Pal.Pale, Pal.EvGreen };
            float cw = (r.Width - 32f) / 5f;
            for (int k = 0; k < 5; k++)
            {
                float x = r.X + 16f + k * cw;
                if (k > 0) g.DrawLine(Ink.P(Pal.Af(0.25, Pal.Muted), 1f), x - 6f, r.Y + 32f, x - 6f, r.Bottom - 8f);
                Ink.T(g, lab[k], look.Lab, Pal.Muted, x, r.Y + 31f);
                Ink.T(g, val[k], look.Mid, col[k], x, r.Y + 42f - 2f);
            }
        }

        // ------------------------------------------------------------------ the card with the network

        void Row(Graphics g, float x, float y, float w, string label, string value, Color vc, string detail)
        {
            Ink.T(g, label, look.Lab, Pal.Muted, x, y + 2f);
            float right = x + w;
            if (detail.Length > 0) { Ink.R(g, detail, look.Lab, Pal.Muted, right, y + 2f); right -= g.MeasureString(detail, look.Lab).Width + 10f; }
            Ink.R(g, value, look.Small, vc, right, y);
        }

        void DrawNetworkCard(Graphics g)
        {
            RectangleF r = rNet;
            Hud.Panel(g, r, Pal.Cyan, 1.0, 12f);
            Hud.Title(g, look.Tiny, "NETWORK  //  ALL STATIONS", Pal.Cyan, r.X + 14f, r.Y + 9f, r.Width, 1.0);
            float x = r.X + 16f, w = r.Width - 32f, y = r.Y + 32f, rh = 19f;
            int inUse = s.ChargingNow + s.PluggingNow;
            Row(g, x, y, w, "STATIONS ONLINE", Ui.N0(s.StationsOnline), Pal.Pale, "OF " + Ui.N0(s.Sites.Length) + "  " + Ui.Pct(100.0 * s.StationsOnline / Math.Max(1, s.Sites.Length)));
            Row(g, x, y + rh, w, "CHARGE POINTS IN USE", Ui.N0(inUse), Pal.Charging, "OF " + Ui.N0(s.ConnTotal) + "  " + Ui.Pct(s.Utilisation));
            Row(g, x, y + 2 * rh, w, "POWER", Ui.F2(s.ChargeKw / 1000.0) + " MW", Pal.Plugging, "AC " + Ui.F1(s.AcKw / 1000.0) + "  DC " + Ui.F1(s.DcKw / 1000.0));
            Row(g, x, y + 3 * rh, w, "DRIVERS ON THE WAY", Ui.N0(s.Enroute), Pal.Cyan, Ui.N0(s.DrivingNow) + " ON THE ROAD");
            Row(g, x, y + 4 * rh, w, "WAITING FOR A CONNECTOR", Ui.N0(s.QueuedNow), s.QueuedNow > 3 ? Pal.Queued : Pal.Pale, "AVG WAIT " + Ui.F1(s.AvgWaitMin) + " MIN");
            Row(g, x, y + 5 * rh, w, "OUT OF SERVICE", Ui.N0(s.FaultsNow), s.FaultsNow > ConnTotalPct(0.02) ? Pal.Fault : Pal.Amber, Ui.Pct(100.0 - s.Availability) + " OF CHARGE POINTS");
            // power of the last four minutes
            RectangleF c = new RectangleF(x, y + 6 * rh + 8f, w, r.Bottom - (y + 6 * rh + 8f) - 12f);
            Series sr = s.sKw;
            if (sr.Count > 3 && c.Height > 12f)
            {
                g.DrawRectangle(Ink.P(Pal.Af(0.3, Pal.Muted), 1f), c.X, c.Y, c.Width, c.Height);
                int n = Math.Min(sr.Count, 120);
                float mn, mx; sr.Range(n, out mn, out mx);
                mn -= (mx - mn) * 0.1f + 0.001f; mx += (mx - mn) * 0.1f + 0.001f;
                PointF[] pts = new PointF[n];
                for (int i = 0; i < n; i++) pts[i] = new PointF(c.X + c.Width * i / (n - 1), c.Bottom - c.Height * Math.Max(0f, Math.Min(1f, (sr.Back(n - 1 - i) - mn) / (mx - mn))));
                PointF[] poly = new PointF[n + 2];
                Array.Copy(pts, poly, n);
                poly[n] = new PointF(c.Right, c.Bottom); poly[n + 1] = new PointF(c.X, c.Bottom);
                g.FillPolygon(Ink.B(Pal.Af(0.16, Pal.Charging)), poly);
                g.DrawLines(Ink.P(Pal.Charging, 1.6f), pts);
                Ink.T(g, "POWER, MW, LAST 2 MIN", look.Lab, Pal.Muted, c.X + 4f, c.Y + 2f);
                Ink.R(g, mx.ToString("0.0", CultureInfo.InvariantCulture), look.Lab, Pal.Muted, c.Right - 4f, c.Y + 2f);
                Ink.R(g, mn.ToString("0.0", CultureInfo.InvariantCulture), look.Lab, Pal.Muted, c.Right - 4f, c.Bottom - 14f);
            }
        }

        double ConnTotalPct(double f) { return s.ConnTotal * f; }

        // ------------------------------------------------------------------ the operators

        int[] oprOrder = new int[0];
        double oprNext;

        void DrawOperators(Graphics g)
        {
            if (!showOpr || s.OpKw == null) return;
            RectangleF r = rOpr;
            double now = Secs();
            if (now >= oprNext || oprOrder.Length != Sim.OpNames.Length)
            {
                oprNext = now + 2.5;
                List<int> idx = new List<int>();
                for (int i = 0; i < Sim.OpNames.Length; i++) idx.Add(i);
                idx.Sort(delegate (int a, int b) { return s.OpKw[b].CompareTo(s.OpKw[a]); });
                oprOrder = idx.ToArray();
            }
            Hud.Panel(g, r, Pal.Cyan, 1.0, 12f);
            Hud.Title(g, look.Tiny, "OPERATORS  //  POWER NOW", Pal.Cyan, r.X + 14f, r.Y + 9f, r.Width, 1.0);
            double mx = 1.0; foreach (double v in s.OpKw) mx = Math.Max(mx, v);
            double tot = 0.0; foreach (double v in s.OpKw) tot += v;
            int rows = Math.Min(5, oprOrder.Length);
            float y0 = r.Y + 34f, rh = 22f, x0 = r.X + 16f, bx = x0 + 120f, bw = r.Width - 32f - 120f - 118f;
            for (int k = 0; k < rows; k++)
            {
                int o = oprOrder[k]; float y = y0 + k * rh;
                double kw = Anim.Roll("m.op" + o, s.OpKw[o], 3.0);
                Ink.T(g, Sim.OpNames[o], look.Lab, Pal.Pale, x0, y + 2f);
                Ui.Bar(g, bx, y + 3f, bw, 9f, kw / mx, o == Sim.OpNames.Length - 1 ? Pal.Muted : Pal.Charging);
                Ink.R(g, Ui.Kw(kw), look.Lab, Pal.Pale, r.Right - 70f, y + 2f);
                Ink.R(g, Ui.N0(100.0 * s.OpKw[o] / Math.Max(1.0, tot)) + "%", look.Lab, Pal.Muted, r.Right - 16f, y + 2f);
            }
        }

        // ------------------------------------------------------------------ the operations log

        void DrawTicker(Graphics g)
        {
            RectangleF r = rTick;
            Hud.Panel(g, r, Pal.Cyan, 1.0, 12f);
            Hud.Title(g, look.Tiny, "OPERATIONS LOG  //  LIVE", Pal.Cyan, r.X + 14f, r.Y + 9f, r.Width, 1.0);
            Ink.R(g, "LAST 24 H   CRIT " + Ui.N0(s.Alarms24(Sev.Crit)) + "   WARN " + Ui.N0(s.Alarms24(Sev.Warn)), look.Lab, Pal.Muted, r.Right - 16f, r.Y + 11f);
            List<OpEvent> ev = s.LastEvents(9);
            DateTime nowT = DateTime.Now;
            float rh = 20f, top = r.Y + 34f;
            double a0 = ev.Count > 0 ? (nowT - ev[ev.Count - 1].T).TotalSeconds : 9.0;
            float shift = (float)(1.0 - Pal.Smooth((float)(a0 / 0.35))) * rh;
            GraphicsState st = g.Save();
            g.SetClip(new RectangleF(r.X + 4f, top - 2f, r.Width - 8f, 9 * rh + 2f));
            for (int k = 0; k < ev.Count; k++)
            {
                OpEvent e = ev[ev.Count - 1 - k];          // the newest at the top
                float y = top + k * rh - shift;
                double age = (nowT - e.T).TotalSeconds;
                double al = k == 0 ? Pal.Smooth((float)(age / 0.35)) : 1.0;
                Color c = Sev.Col(e.Sev);
                double fl = Ui.Flash(age);
                if (fl > 0.01) g.FillRectangle(Ink.B(Pal.Af(0.20 * fl, c)), r.X + 10f, y - 1f, r.Width - 20f, rh - 2f);
                Ink.T(g, e.T.ToString("HH:mm:ss"), look.Lab, Pal.Af(al, Pal.Muted), r.X + 16f, y + 2f);
                Ui.SevTag(g, look, e.Sev, r.X + 86f, y, al);
                Ink.T(g, Ui.Clip(e.Src, 9), look.Lab, Pal.Af(al, c), r.X + 132f, y + 2f);
                Ink.T(g, Ui.Clip(e.Text, 76), look.Small, Pal.Af(al, e.Sev >= Sev.Warn ? Pal.Pale : Pal.Muted), r.X + 206f, y + 1f);
            }
            g.Restore(st);
        }

        // ------------------------------------------------------------------ the box with the day

        void DrawNetwork(Graphics g)
        {
            CultureInfo ci = CultureInfo.InvariantCulture;
            RectangleF b = rBox;
            float x = b.X, y = b.Y, w = b.Width;
            Hud.Panel(g, b, Pal.Cyan, 1.0, 14f);
            double hour = s.Hour;
            Ink.T(g, DateTime.Now.ToString("ddd dd MMM  HH:mm", ci).ToUpperInvariant(), look.Mid, Pal.Pale, x + 14f, y + 8f);
            Ink.R(g, Sim.PhaseName(hour), look.Tiny, Pal.Cyan, x + w - 14f, y + 14f);
            // drivers arriving at the stations, hour by hour over the last 24 hours
            RectangleF r = new RectangleF(x + 14f, y + 52f, w - 28f, 38f);
            Ink.T(g, "DRIVERS ARRIVING PER HOUR, LAST 24 H", look.Lab, Pal.Muted, r.X, y + 36f);
            int mx = 4;
            for (int i = 0; i < 24; i++) mx = Math.Max(mx, s.HrArr[s.SlotBack(23 - i)]);
            Ink.R(g, "MAX " + Ui.N0(mx), look.Lab, Pal.Muted, r.Right, y + 36f);
            float bw = r.Width / 24f;
            for (int i = 0; i < 24; i++)
            {
                int v = s.HrArr[s.SlotBack(23 - i)];
                float bh = r.Height * v / mx;
                g.FillRectangle(Ink.B(Pal.Af(i == 23 ? 1.0 : 0.7, i == 23 ? Pal.Amber : Pal.Cyan)), r.X + i * bw + 1f, r.Bottom - bh, bw - 2f, Math.Max(1f, bh));
            }
            g.DrawLine(Ink.P(Pal.Af(0.3, Pal.Muted), 1f), r.X, r.Bottom, r.Right, r.Bottom);
            for (int i = 0; i < 24; i += 6) Ink.C(g, s.HourOfDayBack(23 - i).ToString("00"), look.Lab, Pal.Muted, r.X + (i + 0.5f) * bw, r.Bottom + 3f);
            // the states of the connectors: three columns, the numbers lined up
            string[] nm = { "FREE", "CHARGING", "PLUGGING IN", "FAULT", "WAITING", "ON THE WAY" };
            string[] vs = { Ui.N0(s.FreeNow), Ui.N0(s.ChargingNow), Ui.N0(s.PluggingNow), Ui.N0(s.FaultsNow), Ui.N0(s.QueuedNow), Ui.N0(s.Enroute) };
            Color[] cc = { Pal.Free, Pal.Charging, Pal.Plugging, Pal.Fault, Pal.Queued, Pal.Cyan };
            float colW = r.Width / 3f, ly = y + 112f;
            for (int i = 0; i < 6; i++)
            {
                float cx = r.X + (i % 3) * colW, cy = ly + (i / 3) * 19f;
                g.FillRectangle(Ink.B(cc[i]), cx, cy + 3f, 8f, 8f);
                Ink.T(g, nm[i], look.Lab, Pal.Muted, cx + 13f, cy);
                Ink.R(g, vs[i], look.Lab, Pal.Pale, cx + colW - 12f, cy);
            }
            float ty = y + 156f;
            g.DrawLine(Ink.P(Pal.Af(0.3, Pal.Muted), 1f), r.X, ty - 4f, r.Right, ty - 4f);
            Ink.T(g, "SESSIONS/MIN " + s.PerMin.ToString("0.0", ci), look.Lab, Pal.Pale, r.X, ty);
            Ink.C(g, "DC " + Ui.N0(s.DcCharging) + "   AC " + Ui.N0(s.AcCharging), look.Lab, Pal.Muted, r.X + r.Width / 2f, ty);
            Ink.R(g, Ui.N0(s.Kwh24) + " KWH, 24 H", look.Lab, Pal.Cyan, r.Right, ty);
            Ink.T(g, "GAVE UP, 24 H " + Ui.N0(s.GaveUp24), look.Lab, Pal.Muted, r.X, ty + 18f);
            Ink.R(g, "OCPP " + Ui.N0(s.MsgRate) + " MSG/S  " + Ui.N0(s.Lat50) + " MS", look.Lab, Pal.Green, r.Right, ty + 18f);
        }
    }
}
