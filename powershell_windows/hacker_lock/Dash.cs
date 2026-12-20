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
        protected readonly Watch w;
        protected readonly Globe gl;
        protected readonly Look look;
        protected readonly int W, H;
        static Bitmap grid;

        protected DashScene(SaverForm form) { f = form; w = form.Watch; gl = form.Globe; look = form.Look; W = form.W; H = form.H; }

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

        // a scope: a sweep goes round and the numbers that matter light up as it passes them
        void Radar(Graphics g, RectangleF a, DateTime utc)
        {
            float rad = Math.Min(a.Width, a.Height) / 2f - 4f, cx = a.X + a.Width / 2f, cy = a.Y + a.Height / 2f;
            double t = (utc - Globe.T0).TotalSeconds;
            float sweep = (float)(t * 1.1 % (2 * Math.PI));
            using (Pen rp = new Pen(Color.FromArgb(70, 120, 255, 190), 1f))
            {
                for (int i = 1; i <= 4; i++) g.DrawEllipse(rp, cx - rad * i / 4f, cy - rad * i / 4f, rad * i / 2f, rad * i / 2f);
                g.DrawLine(rp, cx - rad, cy, cx + rad, cy); g.DrawLine(rp, cx, cy - rad, cx, cy + rad);
            }
            for (int k = 0; k < 30; k++)
            {
                float ang = sweep - k * 0.03f;
                using (Pen sp = new Pen(Color.FromArgb(Math.Max(0, 120 - k * 4), 120, 255, 190), 2f)) g.DrawLine(sp, cx, cy, cx + (float)Math.Cos(ang) * rad, cy + (float)Math.Sin(ang) * rad);
            }
            foreach (WMark m in gl.Marks)
            {
                float ang = Hash(m.Id, 1, 7) * 6.2832f, d = 0.2f + 0.78f * Hash(m.Id, 2, 7);
                if (m.Moving) { ang += (float)(t * 0.05); }
                float since = (sweep - ang + 6.2832f * 2f) % 6.2832f;
                int al = (int)(255 * Math.Max(0.15f, 1f - since / 5f));
                Color c = m.Cat == 2 ? Pal.Red : utc < m.TrackUntil ? Color.White : Pal.Yellow;
                using (SolidBrush b = new SolidBrush(Color.FromArgb(al, c))) g.FillEllipse(b, cx + (float)Math.Cos(ang) * rad * d - 3f, cy + (float)Math.Sin(ang) * rad * d - 3f, 6f, 6f);
            }
            foreach (Unit u in gl.Units)
            {
                float ang = Hash(u.Id, 3, 9) * 6.2832f, d = 0.15f + 0.8f * Hash(u.Id, 4, 9);
                float since = (sweep - ang + 6.2832f * 2f) % 6.2832f;
                int al = (int)(255 * Math.Max(0.15f, 1f - since / 5f));
                using (SolidBrush b = new SolidBrush(Color.FromArgb(al, Pal.Blue))) g.FillRectangle(b, cx + (float)Math.Cos(ang) * rad * d - 2.5f, cy + (float)Math.Sin(ang) * rad * d - 2.5f, 5f, 5f);
            }
        }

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
            Panel(g, a, "DEVICES TRACKED");
            using (SolidBrush b = new SolidBrush(Pal.Pale)) g.DrawString(gl.Devices.ToString("N0", ci), look.Big, b, a.X + 24f, a.Y + 36f);
            using (SolidBrush b = new SolidBrush(Pal.Green)) g.DrawString("EVERY PHONE, CAR, LAPTOP AND HOUSE ON EARTH", look.Tiny, b, a.X + 28f, a.Y + 118f);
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

            int relevant = 0, threat = 0, tracked = 0;
            foreach (WMark m in gl.Marks) { if (m.Cat == 2) threat++; else relevant++; if (utc < m.TrackUntil) tracked++; }
            RectangleF r = new RectangleF(40f, 460f, 620f, 250f);
            Panel(g, r, "WHO MATTERS");
            string[] nm = { "RELEVANT", "TRACKING NOW", "THREAT", "ASSET" };
            int[] vals = { relevant, tracked, threat, gl.Units.Count };
            Color[] cc = { Pal.Yellow, Color.White, Pal.Red, Pal.Blue };
            for (int i = 0; i < 4; i++)
            {
                float y = r.Y + 44f + i * 46f;
                using (SolidBrush b = new SolidBrush(cc[i]))
                {
                    g.DrawString(nm[i], look.Small, b, r.X + 20f, y);
                    g.FillRectangle(b, r.X + 170f, y + 4f, Math.Max(2f, Math.Min(110f, vals[i] * 7f)), 12f);
                    g.DrawString(vals[i].ToString("N0", ci), look.Small, b, r.X + 300f, y);
                }
            }
            Radar(g, new RectangleF(r.X + 350f, r.Y + 34f, 250f, 205f), utc);

            RectangleF p = new RectangleF(40f, 730f, 620f, 320f);
            float sum = 0f;
            foreach (float v in gl.RiskVal) sum += v;
            Panel(g, p, "PREDICTED VIOLENT EVENTS, NEXT HOUR, WORLDWIDE:  " + ((int)(sum * 2.2f)));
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
                    g.DrawString(((int)risk) + "%", look.Small, b, p.X + 530f, y);
                }
            }

            RectangleF rel = new RectangleF(700f, 100f, W - 740f, 372f);
            Panel(g, rel, "RELEVANT NUMBERS NOW  //  " + gl.Marks.Count);
            using (SolidBrush hd = new SolidBrush(Pal.Muted))
            {
                g.DrawString("SUBJECT", look.Tiny, hd, rel.X + 14f, rel.Y + 34f);
                g.DrawString("NUMBER", look.Tiny, hd, rel.X + 150f, rel.Y + 34f);
                g.DrawString("ROLE", look.Tiny, hd, rel.X + 290f, rel.Y + 34f);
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
                    g.DrawString(mk.Role, look.Small, b, rel.X + 290f, y);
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
            Panel(g, s, "LIVE DEVICE STREAM");
            int srows = (int)((s.Height - 50f) / 20f);
            int n = Math.Min(srows, gl.Stream.Count);
            g.SetClip(s);
            for (int i = 0; i < n; i++)
            {
                string line = gl.Stream[gl.Stream.Count - n + i];
                Color col = line.StartsWith("[PHONE") ? Color.FromArgb(110, 255, 195) : line.StartsWith("[VEHICLE") ? Color.FromArgb(255, 240, 170) : line.StartsWith("[LAPTOP") ? Color.FromArgb(150, 200, 255) : Color.FromArgb(230, 170, 255);
                using (SolidBrush b = new SolidBrush(col)) g.DrawString(line, look.Term, b, s.X + 14f, s.Y + 34f + i * 20f);
            }
            g.ResetClip();
            float cx0 = 700f + 656f, cw = W - 40f - cx0, chh = (s.Height - 16f) / 3f;
            Chart(g, new RectangleF(cx0, s.Y, cw, chh), Globe.SerNames[2], gl.Ser[2], Pal.Yellow, "");
            Chart(g, new RectangleF(cx0, s.Y + chh + 8f, cw, chh), Globe.SerNames[3], gl.Ser[3], Pal.Amber, "%");
            Chart(g, new RectangleF(cx0, s.Y + 2f * (chh + 8f), cw, chh), Globe.SerNames[4], gl.Ser[4], Pal.Red, "");
            f.DrawHud(g);
            f.DrawBanner(g);
        }
    }

    // The current threat and the ones dealt with.
    class CaseScene : DashScene
    {
        public CaseScene(SaverForm form) : base(form) { }

        public override void Draw(Graphics g)
        {
            if (gl.LocalActive) DrawLocal(g); else DrawWorld(g);
        }

        // a threat anywhere in the world
        void DrawWorld(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Backdrop(g);
            Title(g, "THE MACHINE  //  CASE FILE  //  WORLDWIDE");
            CultureInfo ci = CultureInfo.InvariantCulture;
            WIncident inc = gl.Cur;
            RectangleF a = new RectangleF(40f, 100f, 900f, 520f);
            Panel(g, a, inc == null ? "NO ACTIVE THREAT" : "ACTIVE THREAT");
            if (inc == null)
            {
                using (SolidBrush b = new SolidBrush(Pal.Green)) g.DrawString("MONITORING " + gl.Devices.ToString("N0", ci) + " DEVICES", look.Mid, b, a.X + 30f, a.Y + 60f);
                using (SolidBrush b = new SolidBrush(Pal.Pale)) g.DrawString("NO THREAT. THE MACHINE IS WATCHING THE WORLD.", look.Small, b, a.X + 30f, a.Y + 100f);
            }
            else
            {
                Color sc = inc.Stage == 0 ? Pal.Red : inc.Stage == 1 ? Pal.Amber : inc.Stage < 4 ? Pal.Blue : Pal.Green;
                using (SolidBrush red = new SolidBrush(Pal.Red)) g.DrawString("THREAT " + inc.Label, look.Big, red, a.X + 30f, a.Y + 40f);
                using (SolidBrush b = new SolidBrush(Pal.Pale))
                {
                    g.DrawString(inc.Kind, look.Mid, b, a.X + 34f, a.Y + 120f);
                    g.DrawString(inc.Place, look.Mid, b, a.X + 34f, a.Y + 152f);
                    g.DrawString("CONFIDENCE " + inc.Conf.ToString("0.0", ci) + "%   PRIORITY HIGH", look.Mid, b, a.X + 34f, a.Y + 184f);
                }
                string status = inc.Stage == 2 ? "ASSETS EN ROUTE   FIRST ON SCENE IN " + gl.FirstEta() : Globe.StageText[inc.Stage] + (inc.Stage == 3 ? " " + (int)(inc.Pct * 100) + "%" : "") + (inc.Stage == 4 && inc.Remote ? " REMOTELY" : "");
                using (SolidBrush b = new SolidBrush(sc)) g.DrawString(status, look.Mid, b, a.X + 34f, a.Y + 232f);
                float frac = inc.Stage == 3 ? inc.Pct : inc.Stage == 4 ? 1f : (float)inc.Stage / 4f * 0.8f;
                using (SolidBrush b = new SolidBrush(sc)) g.FillRectangle(b, a.X + 34f, a.Y + 268f, (a.Width - 68f) * Math.Max(0.02f, frac), 12f);
                using (Pen p = new Pen(Color.FromArgb(120, sc), 1f)) g.DrawRectangle(p, a.X + 34f, a.Y + 268f, a.Width - 68f, 12f);
                g.DrawString("ASSETS", look.Tiny, Brushes.LightGray, a.X + 34f, a.Y + 308f);
                int row = 0;
                foreach (Unit u in inc.Agents)
                {
                    string line = "ASSET " + u.Id + "   " + (u.Arrived ? "ON SITE" : u.Flying ? "ON SCENE IN " + gl.EtaOf(u) + "   FROM " + gl.Name(u.From) : "STANDING BY");
                    using (SolidBrush b = new SolidBrush(Pal.Blue)) g.DrawString(line.Length > 62 ? line.Substring(0, 62) : line, look.Mid, b, a.X + 34f, a.Y + 334f + row * 30f);
                    row++;
                }
                g.DrawString("TRIED WHILE THE ASSETS ARE ON THEIR WAY", look.Tiny, Brushes.LightGray, a.X + 34f, a.Y + 430f);
                int ar = 0;
                for (int i = Math.Max(0, inc.AttemptNo - 3); i < inc.Attempts.Count && ar < 5; i++)
                {
                    Attempt at = inc.Attempts[i];
                    if (at.State == 0) continue;
                    string res = at.State == 1 ? ((int)Math.Min(99.0, (DateTime.UtcNow - at.Start).TotalSeconds / at.Secs * 100.0)) + "%" : at.State == 3 ? "WORKED" : "NO EFFECT";
                    Color col = at.State == 3 ? Pal.Green : at.State == 1 ? Pal.Amber : Pal.Muted;
                    using (SolidBrush b = new SolidBrush(col)) g.DrawString((at.Text.Length > 52 ? at.Text.Substring(0, 51) + "." : at.Text) + "   " + res, look.Small, b, a.X + 34f, a.Y + 452f + ar * 24f);
                    ar++;
                }
            }
            RectangleF h = new RectangleF(980f, 100f, W - 1020f, 250f);
            Panel(g, h, "RESOLVED  //  " + gl.Resolved + " THIS SHIFT");
            for (int i = 0; i < gl.History.Count && i < 7; i++)
            {
                string line = gl.History[i];
                using (SolidBrush b = new SolidBrush(line.EndsWith("RECRUITED") ? Pal.Blue : Pal.Green)) g.DrawString(line.Length > 92 ? line.Substring(0, 92) : line, look.Small, b, h.X + 14f, h.Y + 36f + i * 26f);
            }
            RectangleF sg = new RectangleF(980f, 370f, W - 1020f, 250f);
            Panel(g, sg, "CAMERA SIGHTINGS");
            for (int i = 0; i < gl.Sightings.Count && i < 8; i++)
            {
                Sighting s0 = gl.Sightings[i];
                string line = s0.At.ToString("HH:mm:ss") + "  CAM " + s0.CamId + "  " + s0.Subject + "  " + s0.Match.ToString("0.0", ci) + "%  " + s0.Where;
                using (SolidBrush b = new SolidBrush(Pal.Yellow)) g.DrawString(line.Length > 96 ? line.Substring(0, 96) : line, look.Small, b, sg.X + 14f, sg.Y + 36f + i * 26f);
            }
            f.DrawFeed(g, gl.Feed, "THE MACHINE  //  SURVEILLANCE FEED", 40, 660, W - 80, 16);
            f.DrawHud(g);
            f.DrawBanner(g);
        }

        // a threat in the home town, played out at street level
        void DrawLocal(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Backdrop(g);
            Title(g, "THE MACHINE  //  CASE FILE  //  " + w.City.Name.ToUpperInvariant());
            CultureInfo ci = CultureInfo.InvariantCulture;
            Incident inc = w.Cur;

            RectangleF a = new RectangleF(40f, 100f, 900f, 520f);
            Panel(g, a, inc == null ? "NO ACTIVE THREAT" : "ACTIVE THREAT");
            if (inc == null)
            {
                using (SolidBrush b = new SolidBrush(Pal.Green)) g.DrawString("MONITORING " + w.DevicesTracked.ToString("N0", ci) + " DEVICES", look.Mid, b, a.X + 30f, a.Y + 60f);
                using (SolidBrush b = new SolidBrush(Pal.Pale)) g.DrawString("NO THREAT. THE MACHINE IS WATCHING.", look.Small, b, a.X + 30f, a.Y + 100f);
            }
            else
            {
                Color sc = inc.Stage == 0 ? Pal.Red : inc.Stage == 1 ? Pal.Amber : inc.Stage < 4 ? Pal.Blue : Pal.Green;
                using (SolidBrush red = new SolidBrush(Pal.Red)) g.DrawString("THREAT " + inc.Label, look.Big, red, a.X + 30f, a.Y + 40f);
                using (SolidBrush b = new SolidBrush(Pal.Pale))
                {
                    g.DrawString(inc.Kind, look.Mid, b, a.X + 34f, a.Y + 120f);
                    g.DrawString(inc.Place, look.Mid, b, a.X + 34f, a.Y + 152f);
                    g.DrawString("CONFIDENCE " + inc.Conf.ToString("0.0", ci) + "%   PRIORITY HIGH", look.Mid, b, a.X + 34f, a.Y + 184f);
                }
                string status = Watch.StageText[inc.Stage] + (inc.Stage == 3 ? " " + (int)(inc.Pct * 100) + "%" : "");
                using (SolidBrush b = new SolidBrush(sc)) g.DrawString(status, look.Mid, b, a.X + 34f, a.Y + 232f);
                float frac = inc.Stage == 3 ? inc.Pct : inc.Stage == 4 ? 1f : (float)inc.Stage / 4f * 0.8f;
                using (SolidBrush b = new SolidBrush(sc)) g.FillRectangle(b, a.X + 34f, a.Y + 268f, (a.Width - 68f) * Math.Max(0.02f, frac), 12f);
                using (Pen p = new Pen(Color.FromArgb(120, sc), 1f)) g.DrawRectangle(p, a.X + 34f, a.Y + 268f, a.Width - 68f, 12f);
                g.DrawString("ASSETS", look.Tiny, Brushes.LightGray, a.X + 34f, a.Y + 308f);
                int row = 0;
                foreach (Mover m in inc.Agents)
                {
                    string line = "ASSET " + m.Id + "   " + (m.Arrived ? "ON SITE" : inc.Stage >= 2 ? "ON SCENE IN " + w.Eta(m) : "STANDING BY");
                    using (SolidBrush b = new SolidBrush(Pal.Blue)) g.DrawString(line, look.Mid, b, a.X + 34f, a.Y + 334f + row * 30f);
                    row++;
                }
                // what is tried while they are on their way
                g.DrawString("TRIED WHILE THE ASSETS ARE ON THEIR WAY", look.Tiny, Brushes.LightGray, a.X + 34f, a.Y + 430f);
                int ar = 0;
                for (int i = Math.Max(0, inc.AttemptNo - 3); i < inc.Attempts.Count && ar < 5; i++)
                {
                    Attempt at = inc.Attempts[i];
                    if (at.State == 0) continue;
                    string res = at.State == 1 ? ((int)Math.Min(99.0, (DateTime.UtcNow - at.Start).TotalSeconds / at.Secs * 100.0)) + "%" : at.State == 3 ? "WORKED" : "NO EFFECT";
                    Color col = at.State == 3 ? Pal.Green : at.State == 1 ? Pal.Amber : Pal.Muted;
                    using (SolidBrush b = new SolidBrush(col)) g.DrawString((at.Text.Length > 52 ? at.Text.Substring(0, 51) + "." : at.Text) + "   " + res, look.Small, b, a.X + 34f, a.Y + 452f + ar * 24f);
                    ar++;
                }
            }

            RectangleF h = new RectangleF(980f, 100f, W - 1020f, 250f);
            Panel(g, h, "RESOLVED  //  " + w.Resolved + " THIS SHIFT");
            for (int i = 0; i < w.History.Count && i < 7; i++)
            {
                string line = w.History[i];
                using (SolidBrush b = new SolidBrush(line.EndsWith("RECRUITED") ? Pal.Blue : Pal.Green)) g.DrawString(line, look.Small, b, h.X + 14f, h.Y + 36f + i * 26f);
            }

            RectangleF sg = new RectangleF(980f, 370f, W - 1020f, 250f);
            Panel(g, sg, "CAMERA SIGHTINGS  //  " + w.Cams.Count + " CAMERAS ONLINE");
            for (int i = 0; i < w.Sightings.Count && i < 8; i++)
            {
                Sighting s0 = w.Sightings[i];
                string line = s0.At.ToString("HH:mm:ss") + "  CAM " + s0.CamId.ToString("00") + "  " + s0.Subject + "  " + s0.Match.ToString("0.0", ci) + "%  " + s0.Where;
                using (SolidBrush b = new SolidBrush(Pal.Yellow)) g.DrawString(line.Length > 96 ? line.Substring(0, 96) : line, look.Small, b, sg.X + 14f, sg.Y + 36f + i * 26f);
            }
            f.DrawFeed(g, w.Feed, "THE MACHINE  //  SURVEILLANCE FEED", 40, 660, W - 80, 16);
            f.DrawHud(g);
            f.DrawBanner(g);
        }
    }
}
