// The other displays: the power grid (generation, load, frequency, the plants) and the charging network
// (charge points, live sessions, the faults dealt with). They draw from the same grid as the map, so what they
// say is what is happening on the map, and the map is never repeated.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;

namespace ChargeLock
{
    abstract class DashScene : Scene
    {
        protected readonly SaverForm f;
        protected readonly Grid w;
        protected readonly Look look;
        protected readonly int W, H;
        static Bitmap grid;

        protected DashScene(SaverForm form) { f = form; w = form.Grid; look = form.Look; W = form.W; H = form.H; }

        public override void Step() { }

        protected void Backdrop(Graphics g)
        {
            g.Clear(Color.FromArgb(3, 6, 10));
            if (grid == null || grid.Width != W || grid.Height != H)
            {
                grid = new Bitmap(W, H, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                using (Graphics gg = Graphics.FromImage(grid))
                using (Pen fine = new Pen(Color.FromArgb(16, 120, 200, 255), 1f))
                using (Pen coarse = new Pen(Color.FromArgb(30, 120, 200, 255), 1f))
                {
                    for (int x = 0; x < W; x += 64) gg.DrawLine((x % 256 == 0) ? coarse : fine, x, 0, x, H);
                    for (int y = 0; y < H; y += 64) gg.DrawLine((y % 256 == 0) ? coarse : fine, 0, y, W, y);
                }
            }
            g.DrawImageUnscaled(grid, 0, 0);
        }

        protected void Panel(Graphics g, RectangleF r, string title)
        {
            g.FillRectangle(look.Panel, r);
            g.DrawRectangle(look.Border, r.X, r.Y, r.Width, r.Height);
            using (SolidBrush hb = new SolidBrush(Pal.Cyan)) g.DrawString(title, look.Tiny, hb, r.X + 14f, r.Y + 9f);
        }

        protected void Title(Graphics g, string text)
        {
            using (SolidBrush b = new SolidBrush(Pal.Pale)) g.DrawString(text, look.Mid, b, 40f, 36f);
        }

        // a line chart of one or two series in a panel
        protected void Chart(Graphics g, RectangleF p, List<float> a, Color ca, List<float> b, Color cb, float lo, float hi)
        {
            if (a.Count < 2) return;
            Action<List<float>, Color, bool> line = delegate (List<float> v, Color col, bool fill)
            {
                PointF[] pts = new PointF[v.Count];
                for (int i = 0; i < pts.Length; i++)
                    pts[i] = new PointF(p.X + 20f + (p.Width - 40f) * i / (v.Count - 1), p.Bottom - 24f - (p.Height - 70f) * Math.Max(0f, Math.Min(1f, (v[i] - lo) / (hi - lo))));
                if (fill)
                {
                    List<PointF> poly = new List<PointF>(pts);
                    poly.Add(new PointF(pts[pts.Length - 1].X, p.Bottom - 24f)); poly.Add(new PointF(pts[0].X, p.Bottom - 24f));
                    using (SolidBrush br = new SolidBrush(Color.FromArgb(36, col))) g.FillPolygon(br, poly.ToArray());
                }
                using (Pen pen = new Pen(col, 2f)) g.DrawLines(pen, pts);
            };
            line(a, ca, true);
            if (b != null) line(b, cb, false);
        }
    }

    // The power system: generation by source, load, frequency and the plants.
    class GridScene : DashScene
    {
        public GridScene(SaverForm form) : base(form) { }

        public override void Draw(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Backdrop(g);
            Title(g, "THE GRID  //  POWER SYSTEM  //  " + w.City.Name.ToUpperInvariant());
            CultureInfo ci = CultureInfo.InvariantCulture;

            RectangleF a = new RectangleF(40f, 100f, 620f, 340f);
            Panel(g, a, "GENERATION");
            using (SolidBrush b = new SolidBrush(Pal.Pale)) g.DrawString(((int)w.GenMw).ToString("N0", ci) + " MW", look.Huge, b, a.X + 24f, a.Y + 30f);
            double net = w.GenMw - w.LoadMw;
            using (SolidBrush b = new SolidBrush(Pal.Cyan)) g.DrawString("LOAD " + ((int)w.LoadMw).ToString("N0", ci) + " MW   " + (net >= 0 ? "EXPORT " : "IMPORT ") + ((int)Math.Abs(net)).ToString("N0", ci) + " MW", look.Tiny, b, a.X + 28f, a.Y + 142f);
            Color[] cols = { Pal.Cyan, Color.FromArgb(255, 240, 110), Color.FromArgb(255, 215, 60), Color.FromArgb(170, 255, 225), Pal.Orange, Color.FromArgb(255, 120, 100) };
            double max = 1;
            foreach (double v in w.Mix) max = Math.Max(max, v);
            for (int i = 0; i < 6; i++)
            {
                float y = a.Y + 172f + i * 26f;
                using (SolidBrush b = new SolidBrush(cols[i]))
                {
                    g.DrawString(Grid.MixNames[i], look.Small, b, a.X + 24f, y);
                    g.FillRectangle(b, a.X + 170f, y + 3f, Math.Max(2f, (a.Width - 330f) * (float)(w.Mix[i] / max)), 11f);
                    g.DrawString(((int)w.Mix[i]).ToString("N0", ci) + " MW", look.Small, b, a.X + a.Width - 130f, y);
                }
            }

            RectangleF fr = new RectangleF(40f, 460f, 620f, 250f);
            Panel(g, fr, "GRID FREQUENCY");
            Color fc = Math.Abs(w.Frequency - 50.0) < 0.05 ? Pal.EvGreen : Pal.Amber;
            using (SolidBrush b = new SolidBrush(fc)) g.DrawString(w.Frequency.ToString("0.000", ci) + " HZ", look.Big, b, fr.X + 24f, fr.Y + 28f);
            RectangleF fch = new RectangleF(fr.X, fr.Y + 110f, fr.Width, 140f);
            Chart(g, fch, w.FreqHist, fc, null, fc, 49.9f, 50.1f);

            RectangleF ch = new RectangleF(40f, 730f, 620f, 320f);
            Panel(g, ch, "GENERATION AND LOAD, LAST 2 MINUTES");
            float lo = float.MaxValue, hi = float.MinValue;
            foreach (float v in w.GenHist) { lo = Math.Min(lo, v); hi = Math.Max(hi, v); }
            foreach (float v in w.LoadHist) { lo = Math.Min(lo, v); hi = Math.Max(hi, v); }
            Chart(g, ch, w.GenHist, Pal.Cyan, w.LoadHist, Pal.Yellow, lo - 20f, hi + 20f);
            using (SolidBrush b = new SolidBrush(Pal.Cyan)) g.DrawString("GENERATION", look.Tiny, b, ch.X + 24f, ch.Bottom - 20f);
            using (SolidBrush b = new SolidBrush(Pal.Yellow)) g.DrawString("LOAD", look.Tiny, b, ch.X + 140f, ch.Bottom - 20f);

            RectangleF pl = new RectangleF(700f, 100f, W - 740f, H - 220f);
            Panel(g, pl, "POWER PLANTS");
            List<int> order = new List<int>();
            for (int i = 0; i < w.City.Plants.Count; i++) order.Add(i);
            order.Sort(delegate (int x, int y) { return w.PlantOut[y].CompareTo(w.PlantOut[x]); });
            using (SolidBrush h = new SolidBrush(Pal.Muted))
            {
                g.DrawString("PLANT", look.Tiny, h, pl.X + 14f, pl.Y + 34f);
                g.DrawString("SOURCE", look.Tiny, h, pl.X + 520f, pl.Y + 34f);
                g.DrawString("OUTPUT", look.Tiny, h, pl.X + 700f, pl.Y + 34f);
                g.DrawString("DISTANCE", look.Tiny, h, pl.Right - 130f, pl.Y + 34f);
            }
            int rows = Math.Min(order.Count, (int)((pl.Height - 70f) / 26f));
            for (int r = 0; r < rows; r++)
            {
                Plant p = w.City.Plants[order[r]];
                float y = pl.Y + 58f + r * 26f;
                Color col = p.Source == "hydro" ? Pal.Cyan : p.Source == "nuclear" ? Color.FromArgb(255, 240, 110) : p.Source == "solar" ? Color.FromArgb(255, 215, 60) : p.Source == "wind" ? Color.FromArgb(170, 255, 225) : p.Source == "waste" || p.Source == "biomass" ? Pal.Orange : Color.FromArgb(255, 120, 100);
                double namePlate = p.Mw > 0 ? p.Mw : 5;
                using (SolidBrush b = new SolidBrush(col))
                {
                    string name = p.Name.Length > 0 ? p.Name.ToUpperInvariant() : p.Source.ToUpperInvariant() + " PLANT";
                    g.DrawString(name.Length > 40 ? name.Substring(0, 40) : name, look.Small, b, pl.X + 14f, y);
                    g.DrawString(p.Source.ToUpperInvariant(), look.Small, b, pl.X + 520f, y);
                    g.DrawString(((int)w.PlantOut[order[r]]) + " MW", look.Small, b, pl.X + 700f, y);
                    float frac = (float)Math.Min(1.0, w.PlantOut[order[r]] / Math.Max(1.0, namePlate));
                    g.FillRectangle(b, pl.X + 790f, y + 3f, Math.Max(2f, 120f * frac), 11f);
                    g.DrawString(p.Outside || p.Dist > w.City.HalfW ? ((int)(p.Dist / 1000f)) + " KM" : "IN VIEW", look.Small, b, pl.Right - 130f, y);
                }
            }
            f.DrawHud(g);
            f.DrawBanner(g);
        }
    }

    // The charging network: charge points, live sessions and the faults dealt with.
    class ChargingScene : DashScene
    {
        public ChargingScene(SaverForm form) : base(form) { }

        public override void Draw(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Backdrop(g);
            Title(g, "THE GRID  //  CHARGING NETWORK  //  " + w.City.Name.ToUpperInvariant());
            CultureInfo ci = CultureInfo.InvariantCulture;
            int total = w.Stations.Length, taken = 0, faulty = 0, free = 0;
            foreach (Station s in w.Stations) { if (s.Fault) faulty++; else if (s.Active.Count > 0) taken++; else free++; }

            RectangleF a = new RectangleF(40f, 100f, 620f, 340f);
            Panel(g, a, "CHARGE POINTS");
            using (SolidBrush b = new SolidBrush(Pal.Pale)) g.DrawString(total.ToString("N0", ci), look.Huge, b, a.X + 24f, a.Y + 30f);
            string[] names = { "AVAILABLE", "CHARGING", "FAULT" };
            int[] vals = { free, taken, faulty };
            Color[] cols = { Pal.EvGreen, Pal.Cyan, Pal.Red };
            for (int i = 0; i < 3; i++)
            {
                float y = a.Y + 160f + i * 44f;
                using (SolidBrush b = new SolidBrush(cols[i]))
                {
                    g.DrawString(names[i], look.Mid, b, a.X + 24f, y);
                    g.FillRectangle(b, a.X + 200f, y + 6f, Math.Max(2f, (a.Width - 340f) * (float)vals[i] / Math.Max(1, total)), 14f);
                    g.DrawString(vals[i].ToString("N0", ci), look.Mid, b, a.X + a.Width - 120f, y);
                }
            }

            RectangleF e = new RectangleF(40f, 460f, 620f, 250f);
            Panel(g, e, "ENERGY");
            string[] k = { "DELIVERED TODAY", "CHARGING POWER NOW", "SESSIONS TODAY", "ELECTRIC CARS ON THE ROAD", "TRAINS AND TRAMS RUNNING" };
            string[] v = { ((int)w.EnergyToday).ToString("N0", ci) + " KWH", ((int)w.ChargeKw).ToString("N0", ci) + " KW", w.SessionsToday.ToString("N0", ci), w.EvsOnRoad.ToString("N0", ci) + " OF " + w.Cars.Length.ToString("N0", ci), w.TrainsRunning + " OF " + w.Trains.Length };
            for (int i = 0; i < 5; i++)
            {
                float y = e.Y + 34f + i * 40f;
                using (SolidBrush b = new SolidBrush(Pal.Muted)) g.DrawString(k[i], look.Small, b, e.X + 24f, y + 4f);
                using (SolidBrush b = new SolidBrush(Pal.Pale)) g.DrawString(v[i], look.Mid, b, e.X + 330f, y);
            }

            RectangleF h = new RectangleF(40f, 730f, 620f, 320f);
            Panel(g, h, "FAULTS DEALT WITH  //  " + w.Resolved + " THIS SHIFT");
            float hy = h.Y + 36f;
            Incident inc = w.Cur;
            if (inc != null)
            {
                using (SolidBrush b = new SolidBrush(Pal.Red)) g.DrawString(inc.Label + ": " + inc.Kind, look.Small, b, h.X + 14f, hy);
                string stText = inc.Stage == 2 ? "CREW EN ROUTE, FIRST ON SCENE IN " + w.FirstEta(inc) : Grid.StageText[inc.Stage] + (inc.Stage == 4 && inc.Remote ? " REMOTELY" : "");
                using (SolidBrush b = new SolidBrush(Pal.Blue)) g.DrawString(stText, look.Small, b, h.X + 14f, hy + 24f);
                hy += 52f;
                for (int i = Math.Max(0, inc.AttemptNo - 2); i < inc.Attempts.Count && i < inc.AttemptNo + 1; i++)
                {
                    Attempt at = inc.Attempts[i];
                    if (at.State == 0) continue;
                    string res = at.State == 1 ? ((int)Math.Min(99.0, (DateTime.UtcNow - at.Start).TotalSeconds / at.Secs * 100.0)) + "%" : at.State == 3 ? "WORKED" : "NO EFFECT";
                    using (SolidBrush b = new SolidBrush(at.State == 3 ? Pal.Green : at.State == 1 ? Pal.Amber : Pal.Muted)) g.DrawString((at.Text.Length > 50 ? at.Text.Substring(0, 49) + "." : at.Text) + " " + res, look.Tiny, b, h.X + 14f, hy);
                    hy += 18f;
                }
                hy += 10f;
            }
            for (int i = 0; i < w.History.Count && i < 8; i++)
            {
                if (hy > h.Bottom - 24f) break;
                using (SolidBrush b = new SolidBrush(Pal.EvGreen)) g.DrawString(w.History[i].Length > 70 ? w.History[i].Substring(0, 70) : w.History[i], look.Small, b, h.X + 14f, hy);
                hy += 24f;
            }

            RectangleF ls = new RectangleF(700f, 100f, W - 740f, 520f);
            Panel(g, ls, "LIVE SESSIONS");
            using (SolidBrush hd = new SolidBrush(Pal.Muted))
            {
                g.DrawString("CHARGE POINT", look.Tiny, hd, ls.X + 14f, ls.Y + 34f);
                g.DrawString("POWER", look.Tiny, hd, ls.X + 220f, ls.Y + 34f);
                g.DrawString("BATTERY", look.Tiny, hd, ls.X + 340f, ls.Y + 34f);
                g.DrawString("ENERGY", look.Tiny, hd, ls.Right - 150f, ls.Y + 34f);
            }
            int row = 0;
            foreach (Car m in w.Cars)
            {
                if (m.State != 2 || row >= 16) continue;
                float y = ls.Y + 58f + row * 28f;
                Station s = w.Stations[m.Station];
                using (SolidBrush b = new SolidBrush(Pal.Cyan))
                {
                    g.DrawString(s.Id, look.Small, b, ls.X + 14f, y);
                    g.DrawString((int)m.Kw + " KW", look.Small, b, ls.X + 220f, y);
                    g.DrawRectangle(Pens.SteelBlue, ls.X + 340f, y + 3f, 400f, 12f);
                    g.FillRectangle(b, ls.X + 341f, y + 4f, 398f * m.Soc / 100f, 11f);
                    g.DrawString(((int)m.Soc) + "%", look.Small, b, ls.X + 750f, y);
                    g.DrawString(m.Kwh.ToString("0.0", ci) + " KWH", look.Small, b, ls.Right - 150f, y);
                }
                row++;
            }
            if (row == 0) using (SolidBrush b = new SolidBrush(Pal.Muted)) g.DrawString("NO SESSIONS RUNNING", look.Small, b, ls.X + 14f, ls.Y + 58f);

            RectangleF st = new RectangleF(700f, 640f, W - 740f, 410f);
            Panel(g, st, "OCPP STREAM  AND  FINISHED SESSIONS");
            int n = Math.Min(10, w.Stream.Count);
            for (int i = 0; i < n; i++)
            {
                string line = w.Stream[w.Stream.Count - n + i];
                using (SolidBrush b = new SolidBrush(Pal.OfLine(line))) g.DrawString(line, look.Term, b, st.X + 14f, st.Y + 34f + i * 20f);
            }
            for (int i = 0; i < w.Sessions.Count && i < 6; i++)
                using (SolidBrush b = new SolidBrush(Pal.EvGreen)) g.DrawString(w.Sessions[i], look.Term, b, st.X + 14f, st.Y + 250f + i * 22f);
            f.DrawHud(g);
            f.DrawBanner(g);
        }
    }
}
