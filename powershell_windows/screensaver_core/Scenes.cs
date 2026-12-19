// Shared building blocks for the screensavers: fonts, screen glitches, the alert overlay, and the
// extra scenes (radar, oscilloscope, hex wall, typing terminal). Each scene gets everything it says
// from the Theme, so the same code serves both Hacker Lock and Charge Lock.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace Lock
{
    class Look
    {
        public Font Tiny, Small, Term, Mid, Big, Huge, TermBig;
        public SolidBrush Panel;
        public Pen Border;

        public Look()
        {
            Tiny = new Font("Consolas", 12f, FontStyle.Bold, GraphicsUnit.Pixel);
            Small = new Font("Consolas", 13f, FontStyle.Regular, GraphicsUnit.Pixel);
            Term = new Font("Consolas", 15f, FontStyle.Regular, GraphicsUnit.Pixel);
            TermBig = new Font("Consolas", 18f, FontStyle.Regular, GraphicsUnit.Pixel);
            Mid = new Font("Consolas", 20f, FontStyle.Regular, GraphicsUnit.Pixel);
            Big = new Font("Consolas", 54f, FontStyle.Bold, GraphicsUnit.Pixel);
            Huge = new Font("Consolas", 92f, FontStyle.Bold, GraphicsUnit.Pixel);
            Panel = new SolidBrush(Color.FromArgb(185, 0, 10, 0));
            Border = new Pen(Color.FromArgb(0, 200, 70), 1f);
        }
    }

    // Random screen glitches: torn strips, flicker and a bright band rolling down.
    class Glitch
    {
        readonly Random rnd = new Random(Guid.NewGuid().GetHashCode());
        DateTime until = DateTime.MinValue;
        DateTime nextAuto = DateTime.UtcNow.AddSeconds(5);
        int[] sy = new int[6], sh = new int[6], sx = new int[6];
        int n;
        float band = -1;
        bool flick;

        public void Burst(int ms)
        {
            until = DateTime.UtcNow.AddMilliseconds(ms);
            nextAuto = DateTime.UtcNow.AddSeconds(rnd.Next(7, 20));
        }

        public void Update(int h)
        {
            DateTime now = DateTime.UtcNow;
            if (now >= nextAuto) Burst(rnd.Next(120, 420));
            if (now < until)
            {
                n = rnd.Next(1, 5);
                for (int i = 0; i < n; i++)
                {
                    sh[i] = rnd.Next(8, Math.Max(10, h / 14));
                    sy[i] = rnd.Next(0, Math.Max(1, h - sh[i]));
                    sx[i] = rnd.Next(-70, 70);
                }
                flick = rnd.Next(3) == 0;
                if (band < 0 && rnd.Next(4) == 0) band = 0;
            }
            else { n = 0; flick = false; }
            if (band >= 0) { band += 16; if (band > h) band = -1; }
        }

        public void Apply(Graphics g, Bitmap src, int w, int h)
        {
            g.DrawImageUnscaled(src, 0, 0);
            for (int i = 0; i < n; i++)
                g.DrawImage(src, new Rectangle(sx[i], sy[i], w, sh[i]), 0, sy[i], w, sh[i], GraphicsUnit.Pixel);
            if (flick) using (SolidBrush b = new SolidBrush(Color.FromArgb(70, 0, 0, 0))) g.FillRectangle(b, 0, 0, w, h);
            if (band >= 0) using (SolidBrush b = new SolidBrush(Color.FromArgb(22, 255, 255, 255))) g.FillRectangle(b, 0, band, w, 46);
        }
    }

    // A red incident that interrupts whatever is on screen for a few seconds.
    class AlertFx
    {
        readonly Random rnd = new Random(Guid.NewGuid().GetHashCode());
        DateTime start, until = DateTime.MinValue;
        string text = "";

        public bool Active { get { return DateTime.UtcNow < until; } }

        public void Start(string headline, int ms)
        {
            text = headline;
            start = DateTime.UtcNow;
            until = start.AddMilliseconds(ms);
        }

        public void Draw(Graphics g, int w, int h, Look look)
        {
            if (!Active) return;
            double t = (DateTime.UtcNow - start).TotalSeconds;
            double left = (until - DateTime.UtcNow).TotalSeconds;
            int pulse = (int)(34 + 30 * Math.Sin(t * 16));
            using (SolidBrush b = new SolidBrush(Color.FromArgb(Math.Max(0, pulse), 235, 40, 40))) g.FillRectangle(b, 0, 0, w, h);
            using (Pen edge = new Pen(Color.FromArgb(Math.Max(0, 120 + pulse), 235, 58, 58), 10f)) g.DrawRectangle(edge, 5, 5, w - 10, h - 10);
            float bh = 150f, by = h / 2f - bh / 2f + (float)Math.Sin(t * 3) * 30f;
            using (SolidBrush strip = new SolidBrush(Color.FromArgb(215, 12, 0, 0))) g.FillRectangle(strip, 0, by, w, bh);
            using (Pen line = new Pen(Theme.Red, 3f)) { g.DrawLine(line, 0, by, w, by); g.DrawLine(line, 0, by + bh, w, by + bh); }
            SizeF ts = g.MeasureString(text, look.Big);
            float jx = rnd.Next(-5, 6), jy = rnd.Next(-3, 4);
            using (SolidBrush red = new SolidBrush(Theme.Red)) g.DrawString(text, look.Big, red, (w - ts.Width) / 2f + jx, by + 28f + jy);
            string sub = "AUTOMATED RESPONSE ENGAGED   T-" + Math.Max(0, left).ToString("0.0") + "s";
            SizeF ss = g.MeasureString(sub, look.Mid);
            using (SolidBrush pale = new SolidBrush(Theme.Pale)) g.DrawString(sub, look.Mid, pale, (w - ss.Width) / 2f, by + 100f);
        }
    }

    // A background task shown as a progress bar that runs from start to finish: it speeds up, stalls
    // now and then, and ends with a result line (or, rarely, a failure). Used by the feed panels.
    class Job
    {
        public string Run, Done, Fail;
        public double P, Speed, FailAt;
        public bool Fails;
        public int Stall;
    }

    class JobBoard
    {
        readonly Theme theme; readonly Random rnd;
        public readonly List<Job> Active = new List<Job>();
        DateTime next = DateTime.UtcNow.AddSeconds(1);

        public JobBoard(Theme theme, Random rnd) { this.theme = theme; this.rnd = rnd; }

        public static string Bar(double p)
        {
            int n = (int)Math.Max(0, Math.Min(20, p / 5));
            return "[" + new string('#', n) + new string('-', 20 - n) + "] " + ((int)Math.Min(100, p)) + "%";
        }

        public void Step(List<string> sink)
        {
            DateTime now = DateTime.UtcNow;
            if (Active.Count < 2 && now >= next)
            {
                string[] t = theme.Job(rnd);
                Job j = new Job();
                j.Run = t[0]; j.Done = t[1]; j.Fail = t[2];
                j.Speed = 100.0 / (rnd.Next(3, 14) * 25.0);   // finishes in 3 to 14 seconds
                j.Fails = rnd.Next(100) < 12;
                j.FailAt = 25 + rnd.NextDouble() * 60;
                Active.Add(j);
                next = now.AddMilliseconds(rnd.Next(1500, 5000));
            }
            for (int i = Active.Count - 1; i >= 0; i--)
            {
                Job j = Active[i];
                if (j.Stall > 0) { j.Stall--; continue; }
                if (rnd.Next(70) == 0) j.Stall = rnd.Next(6, 30);
                j.P += j.Speed * (0.4 + rnd.NextDouble() * 1.3);
                if (j.Fails && j.P >= j.FailAt) { sink.Add("[WARN] " + j.Fail); Active.RemoveAt(i); }
                else if (j.P >= 100) { sink.Add("[ OK ] " + j.Done); Active.RemoveAt(i); }
            }
        }
    }

    // Radar: a sweep over rings with compass marks, contacts that drift, leave trails and light up as the
    // sweep passes, lock-ons, a contact table, and a sector scan that runs to completion and starts again.
    class RadarScene
    {
        class Blip
        {
            public double A, D, VA, VD;
            public DateTime Born, Lit = DateTime.MinValue, LockStart;
            public string Label; public int Cat; public bool Locked;
            public List<PointF> Trail = new List<PointF>();
        }

        readonly Random rnd; readonly Theme theme; readonly int w, h;
        readonly float cx, cy, r; readonly double speed; readonly int rings, rangeMax;
        double ang, swept, wanted;
        bool done;
        DateTime holdUntil, nextBlip = DateTime.UtcNow, nextLock = DateTime.UtcNow.AddSeconds(4), nextRead = DateTime.UtcNow;
        readonly List<Blip> blips = new List<Blip>();
        readonly List<float[]> specks = new List<float[]>(); // x, y, frames left
        string r1 = "", r2 = "", r3 = "", r4 = "";
        int frame;
        public string Message;

        public RadarScene(Theme theme, Random rnd, int w, int h)
        {
            this.theme = theme; this.rnd = rnd; this.w = w; this.h = h;
            r = Math.Min(w, h) * (0.27f + (float)rnd.NextDouble() * 0.04f);
            cx = w * 0.47f; cy = h * 0.45f;
            speed = (0.035 + rnd.NextDouble() * 0.04) * (rnd.Next(2) == 0 ? 1 : -1);
            rings = rnd.Next(3, 6);
            rangeMax = new[] { 120, 250, 400, 800 }[rnd.Next(4)];
            ang = rnd.NextDouble() * 6.28;
            wanted = rnd.Next(3, 6);
            for (int i = 0; i < 8; i++) Spawn();
        }

        void Spawn()
        {
            Blip b = new Blip();
            b.A = rnd.NextDouble() * Math.PI * 2; b.D = 0.1 + rnd.NextDouble() * 0.85;
            b.VA = (rnd.NextDouble() - 0.5) * 0.0016; b.VD = (rnd.NextDouble() - 0.5) * 0.0010;
            b.Born = DateTime.UtcNow; b.Label = theme.BlipLabel(rnd); b.Cat = theme.PickClass(rnd);
            blips.Add(b);
        }

        static double Wrap(double d)
        {
            d = d % (Math.PI * 2);
            if (d > Math.PI) d -= Math.PI * 2;
            if (d < -Math.PI) d += Math.PI * 2;
            return d;
        }

        float BX(Blip b) { return cx + (float)(Math.Cos(b.A) * b.D * r); }
        float BY(Blip b) { return cy + (float)(Math.Sin(b.A) * b.D * r); }
        int Bearing(Blip b) { return (int)(((b.A * 180 / Math.PI) + 90 + 360) % 360); }
        int Range(Blip b) { return (int)(b.D * rangeMax); }

        public void Step()
        {
            frame++;
            ang += speed; swept += Math.Abs(speed);
            DateTime now = DateTime.UtcNow;

            // the sector scan: a set number of full sweeps, then a result, then the next scan
            if (!done && swept >= Math.PI * 2 * wanted)
            {
                done = true; holdUntil = now.AddSeconds(3.5);
                int classified = blips.FindAll(delegate (Blip b) { return b.Cat > 0; }).Count;
                Message = "[ OK ] SECTOR SCAN COMPLETE: " + blips.Count + " CONTACTS, " + classified + " FLAGGED";
            }
            else if (done && now >= holdUntil)
            {
                done = false; swept = 0; wanted = rnd.Next(3, 6);
                Message = "[ .. ] SECTOR SCAN STARTED: " + (int)wanted + " SWEEPS, RANGE " + rangeMax + " KM";
            }

            if (blips.Count < 22 && now >= nextBlip) { Spawn(); nextBlip = now.AddMilliseconds(rnd.Next(180, 800)); }
            foreach (Blip b in blips)
            {
                b.A += b.VA; b.D += b.VD;
                if (b.D < 0.08) { b.D = 0.08; b.VD = Math.Abs(b.VD); }
                if (b.D > 0.98) { b.D = 0.98; b.VD = -Math.Abs(b.VD); }
                if (frame % 4 == 0) { b.Trail.Add(new PointF(BX(b), BY(b))); if (b.Trail.Count > 14) b.Trail.RemoveAt(0); }
                if (Math.Abs(Wrap(b.A - ang)) < Math.Abs(speed) * 1.6) b.Lit = now;
            }
            blips.RemoveAll(delegate (Blip b) { return (now - b.Born).TotalSeconds > 45; });

            // lock-ons: bracket a contact, track it for a few seconds, then classify it
            foreach (Blip b in blips)
                if (b.Locked && (now - b.LockStart).TotalSeconds > 4.5)
                {
                    b.Locked = false;
                    Message = "[ OK ] " + b.Label + " TRACK CLASSIFIED " + theme.VerdictNames[b.Cat];
                }
            if (now >= nextLock)
            {
                List<Blip> pool = blips.FindAll(delegate (Blip b) { return !b.Locked && (now - b.Lit).TotalSeconds < 5; });
                if (pool.Count > 0)
                {
                    Blip b = pool[rnd.Next(pool.Count)];
                    b.Locked = true; b.LockStart = now;
                    Message = "[ .. ] LOCK ON " + b.Label + " BRG " + Bearing(b).ToString("000") + " RNG " + Range(b) + " KM";
                }
                nextLock = now.AddMilliseconds(rnd.Next(4500, 9000));
            }

            // clutter: faint specks that appear and vanish
            if (rnd.Next(3) == 0) specks.Add(new float[] { cx + (float)(rnd.NextDouble() * 2 - 1) * r, cy + (float)(rnd.NextDouble() * 2 - 1) * r, rnd.Next(8, 40) });
            for (int i = specks.Count - 1; i >= 0; i--) { specks[i][2]--; if (specks[i][2] <= 0) specks.RemoveAt(i); }

            if (now >= nextRead)
            {
                r1 = "SWEEP    " + ((int)(((ang * 180 / Math.PI) + 90 + 360) % 360)).ToString("000") + " DEG";
                r2 = "RANGE    " + rangeMax + " KM";
                r3 = "CONTACTS " + blips.Count;
                r4 = "LOCKS    " + blips.FindAll(delegate (Blip b) { return b.Locked; }).Count;
                nextRead = now.AddMilliseconds(250);
            }
        }

        public void Draw(Graphics g, Look look)
        {
            Color ac = theme.Accent;
            DateTime now = DateTime.UtcNow;
            using (Pen p = new Pen(Color.FromArgb(70, ac), 1f))
            {
                for (int i = 1; i <= rings; i++)
                {
                    float rr = r * i / rings;
                    g.DrawEllipse(p, cx - rr, cy - rr, rr * 2, rr * 2);
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(130, ac))) g.DrawString((rangeMax * i / rings) + " KM", look.Tiny, b, cx + 4, cy - rr + 2);
                }
                g.DrawLine(p, cx - r, cy, cx + r, cy); g.DrawLine(p, cx, cy - r, cx, cy + r);
                for (int deg = 0; deg < 360; deg += 10)
                {
                    double a = (deg - 90) * Math.PI / 180;
                    float len = deg % 30 == 0 ? 14 : 7;
                    g.DrawLine(p, cx + (float)Math.Cos(a) * r, cy + (float)Math.Sin(a) * r, cx + (float)Math.Cos(a) * (r + len), cy + (float)Math.Sin(a) * (r + len));
                    if (deg % 30 == 0)
                        using (SolidBrush b = new SolidBrush(Color.FromArgb(150, ac)))
                            g.DrawString(deg.ToString("000"), look.Tiny, b, cx + (float)Math.Cos(a) * (r + 32) - 10, cy + (float)Math.Sin(a) * (r + 32) - 7);
                }
            }
            foreach (float[] sp in specks)
                using (SolidBrush b = new SolidBrush(Color.FromArgb((int)Math.Min(160, sp[2] * 6), ac))) g.FillRectangle(b, sp[0], sp[1], 2, 2);

            float deg2 = (float)(ang * 180 / Math.PI);
            float dir = speed > 0 ? -1f : 1f;
            for (int i = 0; i < 26; i++)
                using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(95 * (1 - i / 26.0)), ac)))
                    g.FillPie(b, cx - r, cy - r, r * 2, r * 2, deg2 + dir * (i + 1) * 2.4f - (dir < 0 ? 0 : 2.4f), 2.4f);
            using (Pen sw = new Pen(Color.FromArgb(230, ac), 2f))
                g.DrawLine(sw, cx, cy, cx + (float)Math.Cos(ang) * r, cy + (float)Math.Sin(ang) * r);

            foreach (Blip b in blips)
            {
                Color c = theme.ClassColors[b.Cat];
                double since = b.Lit == DateTime.MinValue ? 99 : (now - b.Lit).TotalSeconds;
                double bright = Math.Max(0.14, 1 - since / 3.5);
                float x = BX(b), y = BY(b);
                if (b.Trail.Count > 1)
                    using (Pen tp = new Pen(Color.FromArgb((int)(120 * bright), c), 1f)) g.DrawLines(tp, b.Trail.ToArray());
                using (SolidBrush fb = new SolidBrush(Color.FromArgb((int)(255 * bright), c))) g.FillEllipse(fb, x - 4, y - 4, 8, 8);
                if (since < 1.0) using (Pen rp = new Pen(Color.FromArgb((int)(180 * (1 - since)), c), 1.5f)) g.DrawEllipse(rp, x - 4 - (float)since * 14, y - 4 - (float)since * 14, 8 + (float)since * 28, 8 + (float)since * 28);
                if (bright > 0.4 || b.Locked)
                    using (SolidBrush fb = new SolidBrush(Color.FromArgb((int)(255 * Math.Max(bright, 0.5)), c))) g.DrawString(b.Label, look.Tiny, fb, x + 9, y - 8);
                if (b.Locked)
                {
                    double t = (now - b.LockStart).TotalSeconds;
                    float s = 22 + (float)Math.Max(0, 1 - t * 3) * 26;
                    using (Pen lp = new Pen(Theme.Red, 2f))
                    {
                        float l = 8;
                        g.DrawLine(lp, x - s, y - s, x - s + l, y - s); g.DrawLine(lp, x - s, y - s, x - s, y - s + l);
                        g.DrawLine(lp, x + s, y - s, x + s - l, y - s); g.DrawLine(lp, x + s, y - s, x + s, y - s + l);
                        g.DrawLine(lp, x - s, y + s, x - s + l, y + s); g.DrawLine(lp, x - s, y + s, x - s, y + s - l);
                        g.DrawLine(lp, x + s, y + s, x + s - l, y + s); g.DrawLine(lp, x + s, y + s, x + s, y + s - l);
                    }
                    using (Pen dp = new Pen(Color.FromArgb(120, Theme.Red), 1f)) { dp.DashStyle = DashStyle.Dash; g.DrawLine(dp, cx, cy, x, y); }
                    string info = "LOCK  " + b.Label + "  BRG " + Bearing(b).ToString("000") + "  RNG " + Range(b);
                    SizeF ls = g.MeasureString(info, look.Tiny);
                    using (SolidBrush strip = new SolidBrush(Color.FromArgb(190, 0, 0, 0))) g.FillRectangle(strip, x + s + 4, y - s, ls.Width, 15);
                    using (SolidBrush rb = new SolidBrush(Theme.Red)) g.DrawString(info, look.Tiny, rb, x + s + 4, y - s);
                }
            }

            // top-left panel: readouts and the sector scan progress
            Rectangle box = new Rectangle(36, 36, 290, 168);
            g.FillRectangle(look.Panel, box); g.DrawRectangle(look.Border, box);
            using (SolidBrush b = new SolidBrush(Theme.Green))
            {
                g.DrawString("RADAR  //  LONG RANGE", look.Tiny, b, 50, 44);
                g.DrawString(r1, look.Term, b, 50, 64); g.DrawString(r2, look.Term, b, 50, 83);
                g.DrawString(r3, look.Term, b, 50, 102); g.DrawString(r4, look.Term, b, 50, 121);
                double pct = Math.Min(100, swept / (Math.PI * 2 * wanted) * 100);
                if (done && (Environment.TickCount / 400) % 2 == 0) { }
                else g.DrawString(done ? "SECTOR SCAN COMPLETE" : "SECTOR SCAN  " + (int)Math.Min(wanted, swept / (Math.PI * 2) + 1) + "/" + (int)wanted, look.Small, b, 50, 146);
                g.DrawString(JobBoard.Bar(pct), look.Small, b, 50, 166);
            }

            // right: contact table, brightest first
            List<Blip> sorted = new List<Blip>(blips);
            sorted.Sort(delegate (Blip a, Blip b2) { return (b2.Locked ? 1 : 0) != (a.Locked ? 1 : 0) ? (b2.Locked ? 1 : 0).CompareTo(a.Locked ? 1 : 0) : b2.Lit.CompareTo(a.Lit); });
            int rows = Math.Min(sorted.Count, 14);
            Rectangle tb = new Rectangle(w - 36 - 400, 110, 400, rows * 22 + 44);
            g.FillRectangle(look.Panel, tb); g.DrawRectangle(look.Border, tb);
            using (SolidBrush b = new SolidBrush(Theme.Green)) g.DrawString("CONTACTS  //  " + blips.Count + "   LABEL        BRG   RNG   CLASS", look.Tiny, b, tb.X + 12, tb.Y + 8);
            for (int i = 0; i < rows; i++)
            {
                Blip b = sorted[i];
                using (SolidBrush fb = new SolidBrush(theme.ClassColors[b.Cat]))
                {
                    float yy = tb.Y + 28 + i * 22;
                    g.FillRectangle(fb, tb.X + 12, yy + 4, 8, 8);
                    g.DrawString(b.Label, look.Term, fb, tb.X + 26, yy);
                    g.DrawString(Bearing(b).ToString("000"), look.Term, fb, tb.X + 176, yy);
                    g.DrawString(Range(b).ToString(), look.Term, fb, tb.X + 226, yy);
                    g.DrawString(b.Locked ? "LOCKED" : theme.VerdictNames[b.Cat], look.Small, fb, tb.X + 284, yy + 1);
                }
            }
        }
    }

    // Oscilloscope: several channels scrolling by, each a different kind of signal, with the odd spike.
    class ScopeScene
    {
        class Chan { public float[] S; public int Type, Pos; public Color C; public string Name; public double Phase, Freq, Amp, Last, Spike; }

        readonly Random rnd; readonly int w, h;
        readonly List<Chan> chans = new List<Chan>();
        double t;

        public ScopeScene(Theme theme, Random rnd, int w, int h)
        {
            this.rnd = rnd; this.w = w; this.h = h;
            int n = rnd.Next(5, 9);
            List<string> names = new List<string>(theme.Channels);
            Color[] cols = { theme.Accent, theme.Accent2, theme.Accent3, Theme.Green, Theme.Yellow };
            for (int i = 0; i < n; i++)
            {
                Chan c = new Chan();
                c.S = new float[Math.Max(100, w - 360)];
                c.Type = rnd.Next(5);
                c.Phase = rnd.NextDouble() * 6; c.Freq = 0.02 + rnd.NextDouble() * 0.12; c.Amp = 0.4 + rnd.NextDouble() * 0.5;
                c.C = cols[rnd.Next(cols.Length)];
                int k = rnd.Next(names.Count); c.Name = names[k]; names.RemoveAt(k); if (names.Count == 0) names.AddRange(theme.Channels);
                chans.Add(c);
            }
            // start with a full screen of signal, not flat lines that fill in over time
            for (int i = 0; i < chans[0].S.Length / 3 + 1; i++) Step();
        }

        public void Step()
        {
            t += 1;
            foreach (Chan c in chans)
            {
                for (int k = 0; k < 3; k++)
                {
                    c.Phase += c.Freq;
                    double v;
                    switch (c.Type)
                    {
                        case 0: v = Math.Sin(c.Phase) * 0.7 + (rnd.NextDouble() - 0.5) * 0.2; break;
                        case 1: v = Math.Sin(c.Phase) > 0 ? 0.6 : -0.6; v += (rnd.NextDouble() - 0.5) * 0.08; break;
                        case 2: c.Last += (rnd.NextDouble() - 0.5) * 0.25; c.Last = Math.Max(-0.9, Math.Min(0.9, c.Last)); v = c.Last; break;
                        case 3: { double m = (c.Phase % 6.28) / 6.28; v = m < 0.08 ? m * 12 : m < 0.14 ? 0.9 - (m - 0.08) * 20 : (rnd.NextDouble() - 0.5) * 0.05; break; }
                        default: v = ((c.Phase % 6.28) / 6.28 - 0.5) * 1.4 + (rnd.NextDouble() - 0.5) * 0.06; break;
                    }
                    if (c.Spike > 0) { v += (rnd.NextDouble() - 0.3) * 1.3; c.Spike--; }
                    else if (rnd.Next(1500) == 0) c.Spike = rnd.Next(10, 40);
                    c.S[c.Pos] = (float)(v * c.Amp);
                    c.Pos = (c.Pos + 1) % c.S.Length;
                }
            }
        }

        public void Draw(Graphics g, Look look)
        {
            float top = 110, bottom = h - 70, rowH = (bottom - top) / chans.Count;
            for (int i = 0; i < chans.Count; i++)
            {
                Chan c = chans[i];
                float mid = top + rowH * (i + 0.5f), amp = rowH * 0.42f;
                using (Pen grid = new Pen(Color.FromArgb(34, c.C), 1f)) g.DrawLine(grid, 300, mid, w - 40, mid);
                PointF[] pts = new PointF[c.S.Length / 2];
                for (int x = 0; x < pts.Length; x++) pts[x] = new PointF(310 + x * 2, mid - c.S[(c.Pos + x * 2) % c.S.Length] * amp * 2f);
                using (Pen p = new Pen(c.C, 1.6f)) g.DrawLines(p, pts);
                float latest = c.S[(c.Pos + c.S.Length - 1) % c.S.Length];
                using (SolidBrush b = new SolidBrush(c.C))
                {
                    g.DrawString(c.Name, look.Term, b, 40, mid - 18);
                    g.DrawString((latest * 100).ToString("+0.0;-0.0"), look.Small, b, 40, mid + 2);
                }
            }
        }
    }

    // Hex wall: columns of memory dump scrolling at different speeds, with hot rows and a roaming scan box.
    class HexWall
    {
        class Col { public List<string> Rows = new List<string>(); public float Off, Speed; public int Alpha; }

        readonly Random rnd; readonly Theme theme; readonly int w, h;
        readonly List<Col> cols = new List<Col>();
        readonly int lineH = 18, colW = 440, rowsNeeded;
        Rectangle scan; double scanP; DateTime foundUntil = DateTime.MinValue; string scanAddr = "", scanText = "";

        public HexWall(Theme theme, Random rnd, int w, int h)
        {
            this.theme = theme; this.rnd = rnd; this.w = w; this.h = h;
            int n = Math.Max(2, w / colW);
            rowsNeeded = h / lineH + 3;
            for (int i = 0; i < n; i++)
            {
                Col c = new Col();
                c.Speed = 0.4f + (float)rnd.NextDouble() * 3.2f; c.Alpha = rnd.Next(110, 235);
                for (int k = 0; k < rowsNeeded; k++) c.Rows.Add(NewRow());
                cols.Add(c);
            }
        }

        string NewRow()
        {
            string s = rnd.Next(14) == 0 ? ">" : " ";
            s += "0x" + rnd.Next(0, 0xFFFFFF).ToString("X6") + "  ";
            for (int i = 0; i < 8; i++) s += rnd.Next(256).ToString("X2") + " ";
            s += " ";
            for (int i = 0; i < 8; i++) s += (char)rnd.Next(33, 126);
            return s;
        }

        public void Step()
        {
            foreach (Col c in cols)
            {
                c.Off += c.Speed;
                while (c.Off >= lineH) { c.Off -= lineH; c.Rows.RemoveAt(c.Rows.Count - 1); c.Rows.Insert(0, NewRow()); }
            }
            DateTime now = DateTime.UtcNow;
            if (now < foundUntil) return; // holding on the match for a moment
            if (scanP <= 0 || scanP >= 100)
            {
                scan = new Rectangle(rnd.Next(20, Math.Max(21, w - 460)), rnd.Next(90, Math.Max(91, h - 200)), rnd.Next(240, 440), rnd.Next(60, 170));
                scanAddr = "0x" + rnd.Next(0, 0xFFFFFF).ToString("X6");
                scanP = 0.1;
            }
            scanP += 0.8 + rnd.NextDouble() * 2.2;
            if (scanP >= 100)
            {
                scanP = 100;
                scanText = "MATCH FOUND " + scanAddr + "  " + rnd.Next(4, 4096) + " BYTES";
                foundUntil = now.AddMilliseconds(1400);
            }
            else scanText = "SCANNING " + scanAddr + "  " + (int)scanP + "%";
        }

        public void Draw(Graphics g, Look look)
        {
            for (int ci = 0; ci < cols.Count; ci++)
            {
                Col c = cols[ci];
                float x = 24 + ci * colW;
                for (int i = 0; i < c.Rows.Count; i++)
                {
                    string row = c.Rows[i];
                    bool hot = row[0] == '>';
                    Color col = hot ? theme.Accent : Color.FromArgb(c.Alpha, Theme.Green);
                    using (SolidBrush b = new SolidBrush(hot ? col : Color.FromArgb(Math.Max(40, c.Alpha - i / 2), Theme.Green)))
                        g.DrawString(row, look.Small, b, x, i * lineH - lineH + c.Off);
                }
            }
            bool found = DateTime.UtcNow < foundUntil;
            using (Pen p = new Pen(found ? Color.White : theme.Accent, found ? 4f : 2f)) g.DrawRectangle(p, scan);
            using (SolidBrush strip = new SolidBrush(Color.FromArgb(200, 0, 0, 0)))
            using (SolidBrush b = new SolidBrush(theme.Accent))
            {
                SizeF ts = g.MeasureString(scanText, look.Tiny);
                g.FillRectangle(strip, scan.X, scan.Y - 16, ts.Width, 15);
                g.DrawString(scanText, look.Tiny, b, scan.X, scan.Y - 16);
            }
        }
    }

    // Typing terminal: commands typed a character at a time, then bursts of output, sometimes a job whose
    // progress bar runs to completion in place (or fails), then a pause.
    class TypeTerm
    {
        readonly Random rnd; readonly Theme theme; readonly int w, h;
        readonly List<string> lines = new List<string>();
        string target = "", typing = "", prompt = "";
        int phase, burst, jobIdx = -1;
        string[] jobT = new string[3];
        double jobP, jobSpeed, jobFailAt;
        bool jobFails;
        DateTime next = DateTime.UtcNow;

        public TypeTerm(Theme theme, Random rnd, int w, int h)
        {
            this.theme = theme; this.rnd = rnd; this.w = w; this.h = h;
            for (int i = 0; i < 12; i++) lines.Add(theme.Line(rnd));
            NewCommand();
        }

        void NewCommand()
        {
            prompt = "root@node-" + rnd.Next(1, 99).ToString("00") + ":~# ";
            target = theme.Command(rnd); typing = ""; phase = 0;
        }

        void StartJob(DateTime now)
        {
            jobT = theme.Job(rnd);
            jobP = 0; jobSpeed = 0.5 + rnd.NextDouble() * 1.6;
            jobFails = rnd.Next(100) < 12; jobFailAt = 25 + rnd.NextDouble() * 60;
            lines.Add(jobT[0] + " " + JobBoard.Bar(0));
            jobIdx = lines.Count - 1;
            phase = 3; next = now.AddMilliseconds(40);
        }

        void AdvanceJob(DateTime now)
        {
            jobP += jobSpeed * (0.3 + rnd.NextDouble() * 1.4);
            next = now.AddMilliseconds(rnd.Next(25) == 0 ? rnd.Next(200, 700) : 40); // the odd stall
            if (jobIdx < 0 || jobIdx >= lines.Count) { phase = 2; next = now.AddMilliseconds(600); return; }
            if (jobFails && jobP >= jobFailAt) { lines[jobIdx] = "[WARN] " + jobT[2]; jobIdx = -1; phase = 2; next = now.AddMilliseconds(rnd.Next(700, 1800)); }
            else if (jobP >= 100) { lines[jobIdx] = "[ OK ] " + jobT[1]; jobIdx = -1; phase = 2; next = now.AddMilliseconds(rnd.Next(600, 1600)); }
            else lines[jobIdx] = jobT[0] + " " + JobBoard.Bar(jobP);
        }

        public void Step()
        {
            DateTime now = DateTime.UtcNow;
            if (now < next) return;
            if (phase == 0)
            {
                if (typing.Length < target.Length)
                {
                    typing += target[typing.Length];
                    next = now.AddMilliseconds(rnd.Next(12) == 0 ? rnd.Next(150, 450) : rnd.Next(25, 95));
                }
                else
                {
                    lines.Add(prompt + target); phase = 1; burst = rnd.Next(3, 12); next = now.AddMilliseconds(rnd.Next(150, 600));
                }
            }
            else if (phase == 1)
            {
                int k = rnd.Next(1, 4);
                for (int i = 0; i < k && burst > 0; i++, burst--) lines.Add(theme.Line(rnd));
                next = now.AddMilliseconds(rnd.Next(20, 70));
                if (burst <= 0)
                {
                    if (rnd.Next(100) < 55) StartJob(now);
                    else { phase = 2; next = now.AddMilliseconds(rnd.Next(500, 1800)); }
                }
            }
            else if (phase == 3) AdvanceJob(now);
            else NewCommand();
            while (lines.Count > 200) { lines.RemoveAt(0); if (jobIdx >= 0) jobIdx--; }
        }

        public void Draw(Graphics g, Look look)
        {
            int lineH = 22, rows = Math.Max(5, (h - 150) / lineH);
            int start = Math.Max(0, lines.Count - rows);
            for (int i = start; i < lines.Count; i++)
                using (SolidBrush b = new SolidBrush(theme.LineColor(lines[i])))
                    g.DrawString(lines[i], look.TermBig, b, 40, 100 + (i - start) * lineH);
            bool cur = (Environment.TickCount / 450) % 2 == 0;
            using (SolidBrush b = new SolidBrush(Color.FromArgb(210, 255, 220)))
                g.DrawString(prompt + typing + (cur ? "\u2588" : " "), look.TermBig, b, 40, 100 + Math.Min(rows, lines.Count - start) * lineH);
        }
    }
}
