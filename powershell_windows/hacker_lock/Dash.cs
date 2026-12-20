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
        protected readonly Look look;
        protected readonly int W, H;
        static Bitmap grid;

        protected DashScene(SaverForm form) { f = form; w = form.Watch; look = form.Look; W = form.W; H = form.H; }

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

        protected int Count(int cat)
        {
            int n = 0;
            for (int i = 0; i < w.HCat.Length; i++) if (w.HCat[i] == cat) n++;
            foreach (Mover m in w.Cars) if (m.Cat == cat) n++;
            foreach (Mover m in w.Peds) if (m.Cat == cat) n++;
            return n;
        }
    }

    // What the Machine is tracking: the total, what kind of devices, who matters right now, the forecast, and the live stream.
    class RegistryScene : DashScene
    {
        int[] counts = new int[4];
        DateTime nextCount;

        public RegistryScene(SaverForm form) : base(form) { }

        public override void Draw(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Backdrop(g);
            Title(g, "THE MACHINE  //  DEVICE REGISTRY  //  " + w.City.Name.ToUpperInvariant());
            CultureInfo ci = CultureInfo.InvariantCulture;
            if (DateTime.UtcNow >= nextCount) { for (int i = 0; i < 4; i++) counts[i] = Count(i); nextCount = DateTime.UtcNow.AddMilliseconds(400); }

            // the total: it moves as devices join and drop off
            RectangleF a = new RectangleF(40f, 100f, 620f, 340f);
            Panel(g, a, "DEVICES TRACKED");
            string total = w.DevicesTracked.ToString("N0", ci);
            using (SolidBrush b = new SolidBrush(Pal.Pale)) g.DrawString(total, look.Huge, b, a.X + 24f, a.Y + 30f);
            using (SolidBrush b = new SolidBrush(Pal.Green)) g.DrawString("EVERY HOUSE, EVERY MOVING CAR, EVERY PHONE", look.Tiny, b, a.X + 28f, a.Y + 142f);
            string[] names = { "HOMES", "VEHICLES", "PHONES", "CAMERAS", "OTHER" };
            int[] vals = { w.HouseB.Length, w.Cars.Length, w.Peds.Length, w.City.Cams.Count, w.Others };
            Color[] cols = { Color.FromArgb(70, 215, 185), Color.FromArgb(255, 240, 170), Color.FromArgb(110, 255, 195), Color.FromArgb(230, 150, 60), Pal.Muted };
            int max = Math.Max(1, vals[0]);
            for (int i = 0; i < 5; i++)
            {
                float y = a.Y + 172f + i * 30f;
                using (SolidBrush b = new SolidBrush(cols[i]))
                {
                    g.DrawString(names[i], look.Small, b, a.X + 24f, y);
                    float bw = (a.Width - 300f) * (float)Math.Min(1.0, Math.Sqrt((double)vals[i] / max));
                    g.FillRectangle(b, a.X + 150f, y + 3f, Math.Max(2f, bw), 11f);
                    g.DrawString(vals[i].ToString("N0", ci), look.Small, b, a.X + a.Width - 120f, y);
                }
            }

            // who matters
            RectangleF r = new RectangleF(40f, 460f, 620f, 250f);
            Panel(g, r, "WHO MATTERS");
            int total2 = Math.Max(1, counts[0] + counts[1] + counts[2] + counts[3]);
            for (int i = 0; i < 4; i++)
            {
                float y = r.Y + 40f + i * 44f;
                using (SolidBrush b = new SolidBrush(Pal.Class[i]))
                {
                    g.DrawString(Pal.ClassNames[i], look.Mid, b, r.X + 24f, y);
                    float frac = (float)Math.Pow((double)counts[i] / total2, 0.35);
                    g.FillRectangle(b, r.X + 210f, y + 6f, Math.Max(2f, (r.Width - 360f) * frac), 14f);
                    g.DrawString(counts[i].ToString("N0", ci), look.Mid, b, r.X + r.Width - 130f, y);
                }
            }

            // the forecast: where the Machine expects violence in the next hour
            RectangleF p = new RectangleF(40f, 730f, 620f, 320f);
            Panel(g, p, "PREDICTED VIOLENT EVENTS, NEXT HOUR:  " + w.PredictedEvents);
            for (int i = 0; i < w.AreaName.Length; i++)
            {
                float y = p.Y + 38f + i * 38f;
                float risk = w.AreaRisk[i];
                Color col = risk > 70f ? Pal.Red : risk > 40f ? Pal.Amber : Pal.Green;
                using (SolidBrush b = new SolidBrush(col))
                {
                    string nm = w.AreaName[i].Length > 18 ? w.AreaName[i].Substring(0, 18) : w.AreaName[i];
                    g.DrawString(nm, look.Small, b, p.X + 24f, y);
                    g.DrawRectangle(Pens.DimGray, p.X + 230f, y + 3f, 270f, 12f);
                    g.FillRectangle(b, p.X + 231f, y + 4f, 268f * risk / 100f, 11f);
                    g.DrawString(((int)risk) + "%", look.Small, b, p.X + 520f, y);
                }
            }

            // the numbers that matter right now
            RectangleF rel = new RectangleF(700f, 100f, W - 740f, 470f);
            Panel(g, rel, "RELEVANT NUMBERS NOW  //  " + w.Marks.Count);
            using (SolidBrush hd = new SolidBrush(Pal.Muted))
            {
                g.DrawString("NUMBER", look.Tiny, hd, rel.X + 14f, rel.Y + 34f);
                g.DrawString("LAST SEEN", look.Tiny, hd, rel.X + 220f, rel.Y + 34f);
                g.DrawString("FLAGGED", look.Tiny, hd, rel.Right - 250f, rel.Y + 34f);
                g.DrawString("SCORE", look.Tiny, hd, rel.Right - 100f, rel.Y + 34f);
            }
            DateTime utc = DateTime.UtcNow;
            int rows = Math.Min(w.Marks.Count, 15);
            for (int i = 0; i < rows; i++)
            {
                Mark mk = w.Marks[w.Marks.Count - 1 - i];
                float y = rel.Y + 56f + i * 27f;
                int ago = (int)(utc - mk.Since).TotalSeconds;
                using (SolidBrush b = new SolidBrush(Pal.Yellow))
                {
                    g.DrawString(w.LabelOf(mk.Kind, mk.Idx), look.Small, b, rel.X + 14f, y);
                    g.DrawString(mk.Where.Length > 46 ? mk.Where.Substring(0, 46) : mk.Where, look.Small, b, rel.X + 220f, y);
                    g.DrawString(ago + " S AGO", look.Small, b, rel.Right - 250f, y);
                    g.DrawString(mk.Score + "%", look.Small, b, rel.Right - 100f, y);
                }
            }

            // the live stream of what the devices are saying: it comes in bursts
            RectangleF s = new RectangleF(700f, 590f, W - 740f, H - 590f - 120f);
            Panel(g, s, "LIVE DEVICE STREAM");
            int srows = (int)((s.Height - 50f) / 20f);
            int n = Math.Min(srows, w.Stream.Count);
            for (int i = 0; i < n; i++)
            {
                string line = w.Stream[w.Stream.Count - n + i];
                Color col = line.StartsWith("[HOME") ? Color.FromArgb(70, 215, 185) : line.StartsWith("[VEHICLE") ? Color.FromArgb(255, 240, 170) : Color.FromArgb(110, 255, 195);
                using (SolidBrush b = new SolidBrush(col)) g.DrawString(line, look.Term, b, s.X + 14f, s.Y + 34f + i * 20f);
            }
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
