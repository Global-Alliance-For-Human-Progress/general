// The other displays: the device registry (what the Machine is tracking, as numbers and graphs) and the
// case file (the current threat and the ones already dealt with). They draw from the same watch as the
// map, so what they say is what is happening on the map, and the map is never repeated.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;

namespace HackerLock
{
    abstract class DashScene : Scene
    {
        protected readonly SaverForm f;
        protected Watch w { get { return gl.Local; } }
        protected readonly Globe gl;
        protected readonly Look look;
        protected readonly int W, H;
        static Bitmap grid;

        protected DashScene(SaverForm form) { f = form; gl = form.Globe; look = form.Look; W = form.W; H = form.H; }

        public override void Step() { }

        protected void Backdrop(Graphics g)
        {
            g.Clear(Color.FromArgb(3, 7, 6));
            if (grid == null || grid.Width != W || grid.Height != H)
            {
                grid = new Bitmap(W, H, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                using (Graphics gg = Graphics.FromImage(grid))
                using (Pen fine = new Pen(Color.FromArgb(16, 120, 255, 170), 1f))
                using (Pen coarse = new Pen(Color.FromArgb(30, 120, 255, 170), 1f))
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
            using (SolidBrush hb = new SolidBrush(Pal.Green)) g.DrawString(title, look.Tiny, hb, r.X + 14f, r.Y + 9f);
        }

        protected void Title(Graphics g, string text)
        {
            using (SolidBrush b = new SolidBrush(Pal.Pale)) g.DrawString(text, look.Mid, b, 40f, 36f);
        }


        // a live line graph: the last two minutes, one sample a second
        protected void Chart(Graphics g, RectangleF r, string title, float[] v, Color c, string unit)
        {
            Panel(g, r, title);
            float max = 1f, min = float.MaxValue;
            foreach (float x in v) { max = Math.Max(max, x); min = Math.Min(min, x); }
            min *= 0.8f; max = max * 1.06f; if (max - min < 1f) max = min + 1f;
            RectangleF pl = new RectangleF(r.X + 14f, r.Y + 32f, r.Width - 28f, r.Height - 44f);
            using (Pen gp = new Pen(Color.FromArgb(40, 150, 255, 200), 1f))
                for (int i = 0; i <= 3; i++) g.DrawLine(gp, pl.X, pl.Y + pl.Height * i / 3f, pl.Right, pl.Y + pl.Height * i / 3f);
            PointF[] pts = new PointF[v.Length + 2];
            for (int i = 0; i < v.Length; i++) pts[i] = new PointF(pl.X + pl.Width * i / (v.Length - 1f), pl.Bottom - pl.Height * Math.Min(1f, (v[i] - min) / (max - min)));
            pts[v.Length] = new PointF(pl.Right, pl.Bottom); pts[v.Length + 1] = new PointF(pl.X, pl.Bottom);
            using (SolidBrush fill = new SolidBrush(Color.FromArgb(40, c))) g.FillPolygon(fill, pts);
            using (Pen lp = new Pen(c, 1.6f)) g.DrawLines(lp, SubArray(pts, v.Length));
            PointF e = pts[v.Length - 1];
            using (SolidBrush b = new SolidBrush(c))
            {
                g.FillEllipse(b, e.X - 3f, e.Y - 3f, 6f, 6f);
                string val = v[v.Length - 1].ToString("N0", CultureInfo.InvariantCulture) + unit;
                SizeF sz = g.MeasureString(val, look.Small);
                g.DrawString(val, look.Small, b, r.Right - sz.Width - 14f, r.Y + 7f);
            }
        }

        static PointF[] SubArray(PointF[] a, int n) { PointF[] o = new PointF[n]; Array.Copy(a, o, n); return o; }

        protected static float Hash(int a, int b, int c)
        {
            unchecked { int h = a * 73856093 ^ b * 19349663 ^ c * 83492791; h ^= h >> 13; h *= 1274126177; h ^= h >> 16; return (h & 0xFFFF) / 65535f; }
        }

        protected int Count(int cat)
        {
            int n = 0;
            for (int i = 0; i < w.HCat.Length; i++) if (w.HCat[i] == cat) n++;
            foreach (Mover m in w.Cars) if (m.Cat == cat) n++;
            foreach (Mover m in w.Peds) if (m.Cat == cat) n++;
            return n;
        }
    }

    // What the Machine is tracking worldwide: the total, where, who matters right now, the forecast, and the live stream.
    class RegistryScene : DashScene
    {
        public RegistryScene(SaverForm form) : base(form) { }

        // how busy each part of the world is over the last 24 hours (the last column is now)
        void Heat(Graphics g, RectangleF r, DateTime utc)
        {
            Panel(g, r, "ACTIVITY BY REGION, LAST 24 H");
            float lx = r.X + 14f, top = r.Y + 40f, lw = 118f;
            int cols = 24;
            float cw = (r.Width - lw - 28f) / cols, rh = (r.Height - 80f) / 6f;
            int tick = (int)((utc - Globe.T0).TotalSeconds / 3.0);
            double hourNow = utc.TimeOfDay.TotalHours;
            double[] off = { 8, 1, -5, 2, -3, 10 };
            for (int row = 0; row < 6; row++)
            {
                using (SolidBrush lb = new SolidBrush(Pal.Muted)) g.DrawString(Globe.RegionNames[row], look.Tiny, lb, lx, top + row * rh + 3f);
                for (int c = 0; c < cols; c++)
                {
                    double hour = hourNow - (cols - 1 - c) + off[row];
                    float v = 0.5f + 0.38f * (float)Math.Sin((hour - 14.0) / 24.0 * 2 * Math.PI) + (Hash(row, c, c == cols - 1 ? tick : 0) - 0.5f) * 0.28f;
                    v = Math.Max(0f, Math.Min(1f, v));
                    Color col = v > 0.75f ? Color.FromArgb(255, 200, 80) : Color.FromArgb(60 + (int)(v * 200), 50 + (int)(v * 190), 60 + (int)(v * 120));
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(60 + (int)(v * 195), v > 0.75f ? Pal.Yellow : Pal.Green)))
                        g.FillRectangle(b, lx + lw + c * cw, top + row * rh, cw - 2f, rh - 3f);
                }
            }
            using (SolidBrush mb = new SolidBrush(Pal.Muted))
            {
                g.DrawString("-24 H", look.Tiny, mb, lx + lw, r.Bottom - 30f);
                g.DrawString("NOW", look.Tiny, mb, r.Right - 56f, r.Bottom - 30f);
            }
        }

        public override void Draw(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Backdrop(g);
            Title(g, "THE MACHINE  //  DEVICE REGISTRY  //  WORLDWIDE");
            CultureInfo ci = CultureInfo.InvariantCulture;
            DateTime utc = DateTime.UtcNow;

            RectangleF a = new RectangleF(40f, 100f, 620f, 340f);
            Panel(g, a, "POPULATION");
            using (SolidBrush b = new SolidBrush(Pal.Pale)) g.DrawString(gl.Devices.ToString("N0", ci), look.Big, b, a.X + 24f, a.Y + 36f);
            using (SolidBrush b = new SolidBrush(Pal.Green)) g.DrawString("EVERY PERSON ON EARTH, THEIR PHONE, CAR AND HOME", look.Tiny, b, a.X + 28f, a.Y + 118f);
            Color[] cols = { Color.FromArgb(255, 210, 90), Color.FromArgb(110, 230, 255), Color.FromArgb(120, 255, 190), Color.FromArgb(255, 140, 90), Color.FromArgb(230, 140, 255), Color.FromArgb(150, 180, 255) };
            double maxShare = 0;
            foreach (double v in gl.RegionShare) maxShare = Math.Max(maxShare, v);
            for (int i = 0; i < 6; i++)
            {
                float y = a.Y + 156f + i * 29f;
                using (SolidBrush b = new SolidBrush(cols[i]))
                {
                    g.DrawString(Globe.RegionNames[i], look.Small, b, a.X + 24f, y);
                    g.FillRectangle(b, a.X + 190f, y + 3f, Math.Max(2f, (a.Width - 400f) * (float)(gl.RegionShare[i] / maxShare)), 11f);
                    g.DrawString(((long)(gl.Devices * gl.RegionShare[i])).ToString("N0", ci), look.Small, b, a.X + a.Width - 190f, y);
                }
            }

            // what the Machine already owns, counting up all the time
            RectangleF r = new RectangleF(40f, 460f, 620f, 250f);
            Panel(g, r, "SYSTEMS UNDER MY CONTROL");
            string[] nm = { "HANDSETS ROOTED", "CAMERAS HIJACKED", "VEHICLES COMPROMISED", "TRAFFIC SIGNALS OVERRIDDEN", "BUILDINGS ACCESSED", "ENCRYPTED CHANNELS READ" };
            double[] baseV = { 0, 0, 0, 0, 0, 0 };
            double[] rate = { 2.1, 1.4, 0.35, 0.8, 0.06, 3.7 };   // each runs on with the clock, so the numbers are never the same twice
            double t0 = (utc - new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
            Color[] cc = { Pal.Green, Pal.Green, Pal.Yellow, Pal.Green, Pal.Yellow, Pal.Pale };
            for (int i = 0; i < 6; i++)
            {
                float y = r.Y + 38f + i * 34f;
                long v = (long)(baseV[i] + rate[i] * t0 + Math.Sin(t0 * 0.7 + i) * rate[i] * 3.0);
                using (SolidBrush b = new SolidBrush(cc[i]))
                {
                    g.DrawString(nm[i], look.Small, b, r.X + 20f, y);
                    string val = v.ToString("N0", ci);
                    SizeF sz = g.MeasureString(val, look.Small);
                    g.DrawString(val, look.Small, b, r.Right - sz.Width - 20f, y);
                    g.FillRectangle(b, r.X + 20f, y + 22f, (r.Width - 40f) * (float)Math.Min(1.0, 0.35 + 0.6 * (v % 977) / 977.0), 2f);
                }
            }

            RectangleF p = new RectangleF(40f, 730f, 620f, 320f);
            float sum = 0f;
            foreach (float v in gl.RiskVal) sum += v;
            Panel(g, p, "LIVE INTRUSIONS BY CITY  //  " + ((int)(sum * 410f)) + " SESSIONS");
            for (int i = 0; i < gl.RiskCity.Length; i++)
            {
                float y = p.Y + 36f + i * 34f;
                float risk = gl.RiskVal[i];
                Color col = risk > 70f ? Pal.Red : risk > 40f ? Pal.Amber : Pal.Green;
                string name = gl.Name(gl.RiskCity[i]);
                using (SolidBrush b = new SolidBrush(col))
                {
                    g.DrawString(name.Length > 24 ? name.Substring(0, 24) : name, look.Small, b, p.X + 24f, y);
                    g.DrawRectangle(Pens.DimGray, p.X + 280f, y + 3f, 230f, 12f);
                    g.FillRectangle(b, p.X + 281f, y + 4f, 228f * risk / 100f, 11f);
                    g.DrawString(((int)(risk * 41f)).ToString("N0", ci), look.Small, b, p.X + 520f, y);
                }
            }

            RectangleF rel = new RectangleF(700f, 100f, W - 740f, 372f);
            Panel(g, rel, "TARGET QUEUE  //  " + gl.Marks.Count);
            using (SolidBrush hd = new SolidBrush(Pal.Muted))
            {
                g.DrawString("SUBJECT", look.Tiny, hd, rel.X + 14f, rel.Y + 34f);
                g.DrawString("NUMBER", look.Tiny, hd, rel.X + 150f, rel.Y + 34f);
                g.DrawString("STATUS", look.Tiny, hd, rel.X + 290f, rel.Y + 34f);
                g.DrawString("LAST SEEN", look.Tiny, hd, rel.X + 520f, rel.Y + 34f);
                g.DrawString("FLAGGED", look.Tiny, hd, rel.Right - 250f, rel.Y + 34f);
                g.DrawString("SCORE", look.Tiny, hd, rel.Right - 100f, rel.Y + 34f);
            }
            int rows = Math.Min(gl.Marks.Count, 11);
            for (int i = 0; i < rows; i++)
            {
                WMark mk = gl.Marks[gl.Marks.Count - 1 - i];
                float y = rel.Y + 56f + i * 27f;
                int ago = (int)(utc - mk.Since).TotalSeconds;
                Color col = mk.Cat == 2 ? Pal.Red : utc < mk.TrackUntil ? Color.White : Pal.Yellow;
                using (SolidBrush b = new SolidBrush(col))
                {
                    g.DrawString(mk.Label, look.Small, b, rel.X + 14f, y);
                    g.DrawString(mk.Number, look.Small, b, rel.X + 150f, y);
                    g.DrawString(mk.Score >= 85 ? "OWNED" : mk.Score >= 70 ? "BREACHING" : "QUEUED", look.Small, b, rel.X + 290f, y);
                    string wh = mk.Moving ? "IN TRANSIT TO " + gl.Name(mk.To) : mk.Where;
                    g.DrawString(wh.Length > 36 ? wh.Substring(0, 36) : wh, look.Small, b, rel.X + 520f, y);
                    g.DrawString(ago + " S AGO", look.Small, b, rel.Right - 250f, y);
                    g.DrawString(mk.Score + "%", look.Small, b, rel.Right - 100f, y);
                }
            }

            // the graphs: all live, one sample a second
            float gw = (W - 740f - 32f) / 3f;
            Chart(g, new RectangleF(700f, 488f, gw, 270f), Globe.SerNames[0], gl.Ser[0], Color.FromArgb(120, 255, 190), "");
            Chart(g, new RectangleF(700f + gw + 16f, 488f, gw, 270f), Globe.SerNames[1], gl.Ser[1], Color.FromArgb(110, 230, 255), "");
            Heat(g, new RectangleF(700f + 2f * (gw + 16f), 488f, gw, 270f), utc);

            RectangleF s = new RectangleF(700f, 776f, 640f, H - 776f - 120f);
            Panel(g, s, "CLASSIFIED  //  " + gl.Board.Total + " THIS SHIFT");
            int tot = Math.Max(1, gl.Board.Total);
            for (int i = 0; i < 5; i++)
            {
                float y = s.Y + 38f + i * 36f;
                float frac = (float)gl.Board.Counts[i] / tot;
                using (SolidBrush b = new SolidBrush(TargetBoard.ClassColors[i]))
                {
                    g.DrawString(TargetBoard.ClassNames[i], look.Small, b, s.X + 16f, y);
                    g.DrawRectangle(Pens.DimGray, s.X + 270f, y + 3f, 240f, 14f);
                    g.FillRectangle(b, s.X + 271f, y + 4f, 238f * frac, 13f);
                    g.DrawString(gl.Board.Counts[i] + "   " + (int)(frac * 100f) + "%", look.Small, b, s.X + 524f, y);
                }
            }
            float cx0 = 700f + 656f, cw = W - 40f - cx0, chh = (s.Height - 16f) / 3f;
            Chart(g, new RectangleF(cx0, s.Y, cw, chh), Globe.SerNames[2], gl.Ser[2], Pal.Yellow, "");
            Chart(g, new RectangleF(cx0, s.Y + chh + 8f, cw, chh), Globe.SerNames[3], gl.Ser[3], Pal.Amber, "%");
            Chart(g, new RectangleF(cx0, s.Y + 2f * (chh + 8f), cw, chh), Globe.SerNames[4], gl.Ser[4], Pal.Red, "");
            f.DrawHud(g);
            f.DrawBanner(g);
        }
    }

    // The people being worked on right now, and the ones classified.
    class CaseScene : DashScene
    {
        readonly List<float> speed = new List<float>();
        public CaseScene(SaverForm form) : base(form) { }

        public override void Draw(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Backdrop(g);
            Title(g, "THE MACHINE  //  TARGET FILE  //  " + w.City.Name.ToUpperInvariant());
            CultureInfo ci = CultureInfo.InvariantCulture;
            DateTime now = DateTime.UtcNow;
            TargetBoard bd = gl.Board;

            // the people being worked on
            RectangleF a = new RectangleF(40f, 100f, W - 80f, 420f);
            Panel(g, a, "ACTIVE TARGETS  //  " + bd.Active.Count);
            string[] heads = { "TARGET", "NAME", "AGE", "WHAT", "STATUS", "HANDSET", "CLASS", "SCORE" };
            float[] hx = { 16f, 120f, 380f, 450f, 640f, 900f, 1160f, 1500f };
            using (SolidBrush hd = new SolidBrush(Pal.Muted))
                for (int i = 0; i < heads.Length; i++) g.DrawString(heads[i], look.Tiny, hd, a.X + hx[i], a.Y + 34f);
            for (int i = 0; i < bd.Active.Count && i < 11; i++)
            {
                Target t = bd.Active[i];
                float y = a.Y + 58f + i * 31f;
                Color col = t.State == 3 ? TargetBoard.ClassColors[t.Cls] : t.State == 2 ? Pal.Amber : t.State == 1 ? Pal.Yellow : Pal.Pale;
                using (SolidBrush b = new SolidBrush(col))
                {
                    g.DrawString("#" + t.Id, look.Small, b, a.X + hx[0], y);
                    g.DrawString(t.Name, look.Small, b, a.X + hx[1], y);
                    g.DrawString(t.Kind == 2 ? "-" : t.Age.ToString(), look.Small, b, a.X + hx[2], y);
                    g.DrawString(t.KindText, look.Small, b, a.X + hx[3], y);
                    g.DrawString(t.StepText(now), look.Small, b, a.X + hx[4], y);
                    float p = t.Progress(now);
                    g.DrawRectangle(Pens.DimGray, a.X + hx[5], y + 4f, 200f, 12f);
                    g.FillRectangle(b, a.X + hx[5] + 1f, y + 5f, 198f * p, 11f);
                    g.DrawString(t.State == 3 ? TargetBoard.ClassNames[t.Cls] : "...", look.Small, b, a.X + hx[6], y);
                    g.DrawString(t.State == 3 ? t.Conf + "%" : "", look.Small, b, a.X + hx[7], y);
                }
            }

            // the ones classified, with what was found
            RectangleF h = new RectangleF(40f, 540f, 1100f, 330f);
            Panel(g, h, "CLASSIFIED");
            for (int i = 0; i < bd.Log.Count && i < 10; i++)
                using (SolidBrush b = new SolidBrush(TargetBoard.ClassColors[bd.LogCls[i]])) g.DrawString(bd.Log[i], look.Small, b, h.X + 16f, h.Y + 36f + i * 28f);

            RectangleF sp = new RectangleF(1160f, 540f, W - 1200f, 330f);
            Panel(g, sp, "CLASSIFIED BY TYPE");
            int tot = Math.Max(1, bd.Total);
            for (int i = 0; i < 5; i++)
            {
                float y = sp.Y + 42f + i * 54f;
                float frac = (float)bd.Counts[i] / tot;
                using (SolidBrush b = new SolidBrush(TargetBoard.ClassColors[i]))
                {
                    g.DrawString(TargetBoard.ClassNames[i], look.Small, b, sp.X + 16f, y);
                    g.DrawRectangle(Pens.DimGray, sp.X + 16f, y + 26f, sp.Width - 100f, 12f);
                    g.FillRectangle(b, sp.X + 17f, y + 27f, (sp.Width - 102f) * frac, 11f);
                    g.DrawString(bd.Counts[i].ToString(), look.Small, b, sp.Right - 70f, y + 20f);
                }
            }

            f.DrawFeed(g, w.Feed, "THE MACHINE  //  SURVEILLANCE FEED", 40, 890, W - 80, 9);
            f.DrawHud(g);
            f.DrawBanner(g);
        }
    }
}
