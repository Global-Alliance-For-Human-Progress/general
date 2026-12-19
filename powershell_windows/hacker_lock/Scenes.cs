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

    // Radar: a sweep, rings, and contacts that light up and fade. Position, size, speed and direction change each time.
    class RadarScene
    {
        class Blip { public double A, D; public DateTime Born; public string Label; public Color C; }

        readonly Random rnd; readonly Theme theme; readonly int w, h;
        readonly float cx, cy, r; readonly double speed; readonly int rings;
        double ang;
        readonly List<Blip> blips = new List<Blip>();
        DateTime nextBlip = DateTime.UtcNow;
        string r1 = "", r2 = "", r3 = "", r4 = ""; DateTime nextRead = DateTime.UtcNow;

        public RadarScene(Theme theme, Random rnd, int w, int h)
        {
            this.theme = theme; this.rnd = rnd; this.w = w; this.h = h;
            r = Math.Min(w, h) * (0.30f + (float)rnd.NextDouble() * 0.12f);
            cx = w * (0.38f + (float)rnd.NextDouble() * 0.3f);
            cy = h * (0.47f + (float)rnd.NextDouble() * 0.08f);
            speed = (0.03 + rnd.NextDouble() * 0.05) * (rnd.Next(2) == 0 ? 1 : -1);
            rings = rnd.Next(3, 6);
            ang = rnd.NextDouble() * 6.28;
        }

        public void Step()
        {
            ang += speed;
            DateTime now = DateTime.UtcNow;
            if (now >= nextBlip)
            {
                Blip b = new Blip();
                b.A = rnd.NextDouble() * Math.PI * 2; b.D = 0.12 + rnd.NextDouble() * 0.85;
                b.Born = now; b.Label = theme.BlipLabel(rnd); b.C = theme.ClassColors[theme.PickClass(rnd)];
                blips.Add(b);
                nextBlip = now.AddMilliseconds(rnd.Next(250, 1300));
            }
            blips.RemoveAll(delegate (Blip b) { return (now - b.Born).TotalSeconds > 7; });
            if (now >= nextRead)
            {
                r1 = "BEARING  " + rnd.Next(0, 360).ToString("000");
                r2 = "RANGE    " + rnd.Next(10, 999) + " KM";
                r3 = "CONTACTS " + blips.Count;
                r4 = "SWEEP    " + (Math.Abs(speed) * 25 * 60 / 6.28).ToString("0.0") + " RPM";
                nextRead = now.AddMilliseconds(350);
            }
        }

        public void Draw(Graphics g, Look look)
        {
            Color ac = theme.Accent;
            using (Pen p = new Pen(Color.FromArgb(70, ac), 1f))
            {
                for (int i = 1; i <= rings; i++) { float rr = r * i / rings; g.DrawEllipse(p, cx - rr, cy - rr, rr * 2, rr * 2); }
                g.DrawLine(p, cx - r, cy, cx + r, cy); g.DrawLine(p, cx, cy - r, cx, cy + r);
            }
            float deg = (float)(ang * 180 / Math.PI);
            float dir = speed > 0 ? -1f : 1f;
            for (int i = 0; i < 26; i++)
                using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(95 * (1 - i / 26.0)), ac)))
                    g.FillPie(b, cx - r, cy - r, r * 2, r * 2, deg + dir * (i + 1) * 2.4f - (dir < 0 ? 0 : 2.4f), 2.4f);
            using (Pen sw = new Pen(Color.FromArgb(230, ac), 2f))
                g.DrawLine(sw, cx, cy, cx + (float)Math.Cos(ang) * r, cy + (float)Math.Sin(ang) * r);
            DateTime now = DateTime.UtcNow;
            foreach (Blip b in blips)
            {
                double age = (now - b.Born).TotalSeconds;
                int a = (int)Math.Max(0, 255 * (1 - age / 7));
                float x = cx + (float)(Math.Cos(b.A) * b.D * r), y = cy + (float)(Math.Sin(b.A) * b.D * r);
                float ring = 5 + (float)Math.Min(age, 2) * 8;
                using (Pen rp = new Pen(Color.FromArgb(a / 2, b.C), 1.5f)) g.DrawEllipse(rp, x - ring, y - ring, ring * 2, ring * 2);
                using (SolidBrush fb = new SolidBrush(Color.FromArgb(a, b.C))) g.FillEllipse(fb, x - 4, y - 4, 8, 8);
                if (age < 5) using (SolidBrush fb = new SolidBrush(Color.FromArgb(a, b.C))) g.DrawString(b.Label, look.Tiny, fb, x + 9, y - 8);
            }
            Rectangle box = new Rectangle(36, 36, 250, 112);
            g.FillRectangle(look.Panel, box); g.DrawRectangle(look.Border, box);
            using (SolidBrush b = new SolidBrush(Theme.Green))
            {
                g.DrawString("RADAR  //  LONG RANGE", look.Tiny, b, 50, 44);
                g.DrawString(r1, look.Term, b, 50, 64); g.DrawString(r2, look.Term, b, 50, 83);
                g.DrawString(r3, look.Term, b, 50, 102); g.DrawString(r4, look.Term, b, 50, 121);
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
        Rectangle scan; DateTime nextScan = DateTime.UtcNow; string scanText = "";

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
            if (DateTime.UtcNow >= nextScan)
            {
                scan = new Rectangle(rnd.Next(20, Math.Max(21, w - 460)), rnd.Next(90, Math.Max(91, h - 200)), rnd.Next(240, 440), rnd.Next(60, 170));
                scanText = "SCANNING 0x" + rnd.Next(0, 0xFFFFFF).ToString("X6") + "  MATCH " + rnd.Next(60, 100) + "%";
                nextScan = DateTime.UtcNow.AddMilliseconds(rnd.Next(900, 2400));
            }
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
            using (Pen p = new Pen(theme.Accent, 2f)) g.DrawRectangle(p, scan);
            using (SolidBrush strip = new SolidBrush(Color.FromArgb(200, 0, 0, 0)))
            using (SolidBrush b = new SolidBrush(theme.Accent))
            {
                SizeF ts = g.MeasureString(scanText, look.Tiny);
                g.FillRectangle(strip, scan.X, scan.Y - 16, ts.Width, 15);
                g.DrawString(scanText, look.Tiny, b, scan.X, scan.Y - 16);
            }
        }
    }

    // Typing terminal: commands typed a character at a time, then bursts of output, then a pause.
    class TypeTerm
    {
        readonly Random rnd; readonly Theme theme; readonly int w, h;
        readonly List<string> lines = new List<string>();
        string target = "", typing = "", prompt = "";
        int phase, burst;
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
                    lines.Add(prompt + target); phase = 1; burst = rnd.Next(4, 18); next = now.AddMilliseconds(rnd.Next(150, 600));
                }
            }
            else if (phase == 1)
            {
                int k = rnd.Next(1, 4);
                for (int i = 0; i < k && burst > 0; i++, burst--) lines.Add(theme.Line(rnd));
                next = now.AddMilliseconds(rnd.Next(20, 70));
                if (burst <= 0) { phase = 2; next = now.AddMilliseconds(rnd.Next(500, 1800)); }
            }
            else NewCommand();
            while (lines.Count > 200) lines.RemoveAt(0);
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
                g.DrawString(prompt + typing + (cur ? "█" : " "), look.TermBig, b, 40, 100 + Math.Min(rows, lines.Count - start) * lineH);
        }
    }
}
