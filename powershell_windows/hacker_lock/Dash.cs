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
            double[] baseV = { 3114872, 1908331, 412907, 902114, 88231, 5120344 };
            double[] rate = { 41, 23, 5, 11, 1.2, 64 };
            double t0 = (utc - Globe.T0).TotalSeconds;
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
            Panel(g, s, "ASSETS BY REGION");
            Color[] rc = { Color.FromArgb(255, 210, 90), Color.FromArgb(110, 230, 255), Color.FromArgb(120, 255, 190), Color.FromArgb(255, 140, 90), Color.FromArgb(230, 140, 255), Color.FromArgb(150, 180, 255) };
            int totalActive = 0, totalEngaged = 0;
            for (int i = 0; i < 6; i++)
            {
                int active, engaged;
                gl.RegionCounts(i, out active, out engaged);
                totalActive += active; totalEngaged += engaged;
                float y = s.Y + 36f + i * 34f;
                using (SolidBrush b = new SolidBrush(rc[i]))
                {
                    g.DrawString(Globe.RegionNames[i], look.Small, b, s.X + 16f, y);
                    for (int k = 0; k < 4; k++)
                    {
                        // one block per asset: dark standing by, coloured on the move, red engaged
                        int idx = 0, found = -1;
                        foreach (Unit u in gl.Units) if (u.Region == i) { if (idx == k) { found = u.Status; break; } idx++; }
                        Color c = found == 2 ? Pal.Red : found == 1 ? rc[i] : Color.FromArgb(70, rc[i]);
                        using (SolidBrush ub = new SolidBrush(c)) g.FillRectangle(ub, s.X + 200f + k * 46f, y + 3f, 40f, 14f);
                    }
                    g.DrawString("ACTIVE " + active + "   ENGAGED " + engaged, look.Small, b, s.X + 400f, y);
                }
            }
            using (SolidBrush b = new SolidBrush(Pal.Pale)) g.DrawString("ALL REGIONS  //  " + totalActive + " ACTIVE, " + totalEngaged + " ENGAGED, " + (gl.Units.Count - totalActive) + " STANDING BY", look.Tiny, b, s.X + 16f, s.Bottom - 26f);
            float cx0 = 700f + 656f, cw = W - 40f - cx0, chh = (s.Height - 16f) / 3f;
            Chart(g, new RectangleF(cx0, s.Y, cw, chh), Globe.SerNames[2], gl.Ser[2], Pal.Yellow, "");
            Chart(g, new RectangleF(cx0, s.Y + chh + 8f, cw, chh), Globe.SerNames[3], gl.Ser[3], Pal.Amber, "%");
            Chart(g, new RectangleF(cx0, s.Y + 2f * (chh + 8f), cw, chh), Globe.SerNames[4], gl.Ser[4], Pal.Red, "");
            f.DrawHud(g);
            f.DrawBanner(g);
        }
    }

    // The person being followed now, and the ones before.
    class CaseScene : DashScene
    {
        static readonly string[] StageNames = { "HOME", "WALK", "CAR", "DRIVE", "PARK", "WALK", "INSIDE" };
        readonly List<float> speed = new List<float>();
        DateTime nextSample = DateTime.MinValue;
        int lastId = -1;

        public CaseScene(SaverForm form) : base(form) { }

        public override void Draw(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Backdrop(g);
            Title(g, "THE MACHINE  //  SUBJECT FILE  //  " + w.City.Name.ToUpperInvariant());
            CultureInfo ci = CultureInfo.InvariantCulture;
            DateTime now = DateTime.UtcNow;
            Follow s = w.Sub;
            if (s != null && s.Id != lastId) { speed.Clear(); lastId = s.Id; }
            if (now >= nextSample)
            {
                nextSample = now.AddSeconds(1);
                if (s != null) { speed.Add(s.Speed * 3.6f); while (speed.Count > 120) speed.RemoveAt(0); }
            }

            RectangleF a = new RectangleF(40f, 100f, 900f, 520f);
            Panel(g, a, s == null ? "NO SUBJECT SELECTED" : "SUBJECT UNDER SURVEILLANCE");
            if (s == null)
            {
                using (SolidBrush b = new SolidBrush(Pal.Green)) g.DrawString("CHOOSING THE NEXT SUBJECT", look.Mid, b, a.X + 30f, a.Y + 60f);
                using (SolidBrush b = new SolidBrush(Pal.Pale)) g.DrawString("THE MACHINE IS GOING THROUGH " + gl.Devices.ToString("N0", ci) + " PEOPLE.", look.Small, b, a.X + 30f, a.Y + 100f);
            }
            else
            {
                using (SolidBrush y = new SolidBrush(Pal.Yellow)) g.DrawString(s.Label, look.Big, y, a.X + 30f, a.Y + 36f);
                using (SolidBrush b = new SolidBrush(Pal.Pale))
                {
                    g.DrawString("ID " + s.Number + "      AGE " + s.Age + "      " + s.Job, look.Mid, b, a.X + 34f, a.Y + 112f);
                    g.DrawString("HOME  " + (s.HomeStreet.Length > 0 ? s.HomeStreet + ", " : "") + w.City.Name.ToUpperInvariant(), look.Small, b, a.X + 34f, a.Y + 150f);
                    g.DrawString("VEHICLE  " + s.Plate + "      DESTINATION  " + s.DestName, look.Small, b, a.X + 34f, a.Y + 176f);
                }
                Color sc = s.Stage == 3 ? Pal.Amber : Pal.Green;
                using (SolidBrush b = new SolidBrush(sc)) g.DrawString(s.Status, look.Mid, b, a.X + 34f, a.Y + 212f);
                // where in the day they are
                float sx = a.X + 34f, sw = (a.Width - 68f) / StageNames.Length;
                for (int i = 0; i < StageNames.Length; i++)
                {
                    Color col = i < s.Stage ? Pal.Muted : i == s.Stage ? Pal.Yellow : Color.FromArgb(70, 120, 120, 120);
                    using (SolidBrush b = new SolidBrush(col))
                    {
                        g.FillRectangle(b, sx + i * sw, a.Y + 258f, sw - 6f, 8f);
                        g.DrawString(StageNames[i], look.Tiny, b, sx + i * sw, a.Y + 272f);
                    }
                }
                using (SolidBrush b = new SolidBrush(Pal.Pale))
                    g.DrawString("CAMERAS " + s.Seen + "      FOLLOWED FOR " + (int)(now - s.Started).TotalSeconds + " S", look.Small, b, a.X + 34f, a.Y + 308f);
                using (SolidBrush mb = new SolidBrush(Pal.Muted)) g.DrawString("ACTIVITY", look.Tiny, mb, a.X + 34f, a.Y + 346f);
                int rows = Math.Min(s.Log.Count, 8);
                for (int i = 0; i < rows; i++)
                {
                    string line = s.Log[s.Log.Count - rows + i];
                    using (SolidBrush lb = new SolidBrush(i == rows - 1 ? Pal.Yellow : Pal.Pale)) g.DrawString(line.Length > 84 ? line.Substring(0, 84) : line, look.Small, lb, a.X + 34f, a.Y + 368f + i * 18f);
                }
            }

            float[] sp = new float[Globe.SerLen];
            for (int i = 0; i < sp.Length; i++) { int k = speed.Count - sp.Length + i; sp[i] = k >= 0 ? speed[k] : 0f; }
            Chart(g, new RectangleF(40f, 640f, 900f, 130f), "SPEED KM/H", sp, Pal.Amber, "");

            RectangleF h = new RectangleF(980f, 100f, W - 1020f, 250f);
            Panel(g, h, "SYSTEMS UNDER MY CONTROL" + (s == null ? "" : "  //  " + s.Label));
            if (s != null)
            {
                int n = Math.Min(s.Hacks.Count, 7);
                for (int i = 0; i < n; i++)
                {
                    Hack hk = s.Hacks[s.Hacks.Count - n + i];
                    float ry = h.Y + 36f + i * 29f;
                    bool owned = hk.State == 2;
                    using (SolidBrush b = new SolidBrush(owned ? Pal.Green : Pal.Amber))
                    {
                        g.DrawString(hk.Name, look.Small, b, h.X + 14f, ry);
                        g.DrawString(owned ? "OWNED  " + hk.Detail : now < hk.RetryUntil ? "DENIED, RETRYING" : "BREAKING IN " + (int)(hk.Pct(now) * 100f) + "%", look.Small, b, h.X + 240f, ry);
                    }
                }
            }
            RectangleF sg = new RectangleF(980f, 370f, W - 1020f, 250f);
            Panel(g, sg, "CAMERAS HIJACKED  //  " + w.Cams.Count + " CAMERAS ONLINE");
            for (int i = 0; i < w.Sightings.Count && i < 8; i++)
            {
                Sighting s0 = w.Sightings[i];
                string line = s0.At.ToString("HH:mm:ss") + "  CAM " + s0.CamId.ToString("00") + "  " + s0.Subject + "  " + s0.Match.ToString("0.0", ci) + "%  " + s0.Where;
                using (SolidBrush b = new SolidBrush(Pal.Yellow)) g.DrawString(line.Length > 96 ? line.Substring(0, 96) : line, look.Small, b, sg.X + 14f, sg.Y + 36f + i * 26f);
            }
            RectangleF hist = new RectangleF(980f, 640f, W - 1020f, 130f);
            Panel(g, hist, "FOLLOWED TODAY  //  " + w.Followed);
            for (int i = 0; i < w.SubHistory.Count && i < 3; i++)
            {
                string line = w.SubHistory[i];
                using (SolidBrush b = new SolidBrush(Pal.Green)) g.DrawString(line.Length > 92 ? line.Substring(0, 92) : line, look.Small, b, hist.X + 14f, hist.Y + 36f + i * 26f);
            }
            f.DrawFeed(g, w.Feed, "THE MACHINE  //  SURVEILLANCE FEED", 40, 790, W - 80, 11);
            f.DrawHud(g);
            f.DrawBanner(g);
        }
    }
}
