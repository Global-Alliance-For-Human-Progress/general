// The terminal wall: a tmux style set of panes, each one running a session the way it looks on a real machine (typed
// commands, the real output format of the tools, live screens that redraw in place). What each pane runs is in Scripts.cs.
// Colours are written into the text: a backtick and a letter sets the text colour, \u0001 and a letter the background
// (k r g y b m c w are the 8 colours, capitals are the bright ones, 0 is the default).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.Text;

namespace HackerLock
{
    static class Ansi
    {
        // the Windows Terminal "Campbell" colours
        public static readonly Color[] C = {
            Color.FromArgb(12, 12, 12), Color.FromArgb(197, 15, 31), Color.FromArgb(19, 161, 14), Color.FromArgb(193, 156, 0),
            Color.FromArgb(0, 55, 218), Color.FromArgb(136, 23, 152), Color.FromArgb(58, 150, 221), Color.FromArgb(204, 204, 204),
            Color.FromArgb(118, 118, 118), Color.FromArgb(231, 72, 86), Color.FromArgb(22, 198, 12), Color.FromArgb(249, 241, 165),
            Color.FromArgb(59, 120, 255), Color.FromArgb(180, 0, 158), Color.FromArgb(97, 214, 214), Color.FromArgb(242, 242, 242) };
        public const string Order = "krgybmcwKRGYBMCW";
        public static readonly Color Back = Color.FromArgb(12, 12, 12);
        public static int Index(char c) { return Order.IndexOf(c); }
    }

    enum K { Line, Type, Pause, Footer, FooterOff, Loop, Clear, Prompt, Idle }

    // one step of a session
    class Act
    {
        public K Kind;
        public string S;
        public double D, D2;
        public string[] Lines;
        public Func<double, string[]> F;
    }

    class Pane
    {
        public int X, Y, W, H, Cols, Rows;
        public string Name = "zsh";
        public Bitmap Img;
        public bool Active;
        public int CurCol = -1, CurRow = -1;
        public string Prompt = "";
        public bool Finished;
        public IPainter Painter;            // a pane that draws itself instead of running a session
        readonly List<string> rows = new List<string>();
        readonly Queue<Act> acts = new Queue<Act>();
        string cur;                         // the line being typed (prompt and text), null while a command runs
        Act typing; double[] typeAt; double typeT; int typedN;
        Act loop; double loopT, loopNext;
        int liveCount;                      // rows at the bottom that are redrawn in place
        double wait, idleT;
        bool dirty = true;
        DateTime lastRender = DateTime.MinValue;
        readonly Random rnd = new Random(Guid.NewGuid().GetHashCode());
        readonly TermScene scene;

        public Pane(TermScene scene) { this.scene = scene; }

        public void Resize(int x, int y, int w, int h, int cols, int rowsN)
        {
            X = x; Y = y; W = w; H = h; Cols = Math.Max(20, cols); Rows = Math.Max(4, rowsN);
            if (Img != null) Img.Dispose();
            Img = new Bitmap(W, H, PixelFormat.Format32bppPArgb);
            dirty = true;
        }

        public void Load(List<Act> list, string name)
        {
            acts.Clear(); foreach (Act a in list) acts.Enqueue(a);
            Name = name; Finished = false; wait = 0; idleT = 0; typing = null; loop = null; liveCount = 0; cur = null;
        }

        static string Fmt(string s)
        {
            if (s.IndexOf('{') < 0) return s;
            DateTime n = DateTime.Now;
            CultureInfo ci = CultureInfo.InvariantCulture;
            return s.Replace("{T}", n.ToString("HH:mm:ss.ffffff", ci)).Replace("{t}", n.ToString("HH:mm:ss", ci)).Replace("{m}", n.ToString("HH:mm", ci))
                .Replace("{S}", n.ToString("MMM", ci) + " " + n.Day.ToString(ci).PadLeft(2) + " " + n.ToString("HH:mm:ss", ci)).Replace("{Y}", n.ToString("yyyy-MM-dd", ci)).Replace("{L}", n.ToString("ddd MMM d HH:mm:ss yyyy", ci));
        }

        // wraps a line of marked up text at the width of the pane, carrying the colours over
        public static void Wrap(string s, int cols, List<string> into)
        {
            StringBuilder sb = new StringBuilder(); int vis = 0; string fg = "", bg = "";
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '`' && i + 1 < s.Length) { fg = "`" + s[i + 1]; sb.Append(fg); i++; continue; }
                if (c == '\u0001' && i + 1 < s.Length) { bg = "\u0001" + s[i + 1]; sb.Append(bg); i++; continue; }
                int n = 1;
                if (c == '\t') { n = 8 - vis % 8; c = ' '; }
                for (int k = 0; k < n; k++)
                {
                    if (vis >= cols) { into.Add(sb.ToString()); sb.Length = 0; sb.Append(bg).Append(fg); vis = 0; }
                    sb.Append(c); vis++;
                }
            }
            into.Add(sb.ToString());
        }

        void AddLine(string s)
        {
            List<string> w = new List<string>(); Wrap(Fmt(s), Cols, w);
            int at = rows.Count - liveCount;
            rows.InsertRange(at, w);
            if (rows.Count > 500) rows.RemoveRange(0, rows.Count - 500);
            dirty = true;
        }

        void SetFooter(string[] lines)
        {
            if (liveCount > 0) rows.RemoveRange(rows.Count - liveCount, liveCount);
            List<string> w = new List<string>();
            foreach (string l in lines) Wrap(Fmt(l), Cols, w);
            rows.AddRange(w); liveCount = w.Count; dirty = true;
        }

        void CommitCur()
        {
            if (cur == null) return;
            string line = Prompt + typing.S.Substring(0, Math.Min(typing.S.Length, typedN));
            List<string> w = new List<string>(); Wrap(line, Cols, w);
            rows.AddRange(w); cur = null; dirty = true;
        }

        // Output is slowed down so logs do not scroll at a speed that looks fake: everything but the typing runs at this
        // share of real time, and no line comes faster than MinLine seconds (before the slowing down) after the one before.
        const double Slow = 0.5, MinLine = 0.07;

        public void Step(double realDt)
        {
            if (Painter != null) { Painter.Step(realDt); return; }
            double dt = realDt * Slow;
            if (loop != null)
            {
                loopT += dt;
                if (loopT >= loop.D) { SetFooter(loop.F(loop.D)); liveCount = 0; loop = null; }
                else if (loopT >= loopNext) { loopNext += loop.D2; SetFooter(loop.F(loopT)); }
                return;
            }
            if (typing != null)
            {
                typeT += realDt;
                int n = 0; while (n < typeAt.Length && typeAt[n] <= typeT) n++;
                if (n != typedN) { typedN = n; dirty = true; }
                if (n >= typing.S.Length) { CommitCur(); typing = null; wait = 0.25 + rnd.NextDouble() * 0.5; }
                return;
            }
            wait -= dt;
            int guard = 0;
            while (wait <= 0 && acts.Count > 0 && guard++ < 6)
            {
                Act a = acts.Dequeue();
                switch (a.Kind)
                {
                    case K.Line: AddLine(a.S); wait += Math.Max(a.D, MinLine); break;
                    case K.Pause: wait += a.D; break;
                    case K.Clear: rows.Clear(); liveCount = 0; dirty = true; break;
                    case K.Prompt: Prompt = a.S; cur = ""; dirty = true; wait += a.D; break;
                    case K.Footer: SetFooter(a.Lines); break;
                    case K.FooterOff: liveCount = 0; break;
                    case K.Type:
                        if (cur == null) cur = Prompt;
                        typing = a; typeT = 0; typedN = 0; dirty = true;
                        typeAt = new double[a.S.Length]; double t = 0.0;
                        for (int i = 0; i < a.S.Length; i++)
                        {
                            t += 1.0 / a.D * (0.55 + rnd.NextDouble() * 0.9);
                            if (rnd.NextDouble() < 0.05) t += 0.15 + rnd.NextDouble() * 0.35;
                            typeAt[i] = t;
                        }
                        goto typed;
                    case K.Loop: loop = a; loopT = 0; loopNext = 0; goto typed;
                }
                continue;
            typed: break;
            }
            if (acts.Count == 0 && wait <= 0)
            {
                idleT += dt;
                if (idleT > 0.5) Finished = true;
            }
        }

        // draws the pane into its own picture, only when something has changed
        public void Render(Look look, float cw, int rh, Font font)
        {
            if (Painter != null)
            {
                if ((DateTime.UtcNow - lastRender).TotalMilliseconds < 40) return;
                lastRender = DateTime.UtcNow; CurRow = -1;
                using (Graphics pg = Graphics.FromImage(Img)) { pg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit; Painter.Draw(pg, W, H); }
                return;
            }
            if (!dirty && Img != null) return;
            if ((DateTime.UtcNow - lastRender).TotalMilliseconds < 45) return;
            lastRender = DateTime.UtcNow; dirty = false;
            List<string> all = new List<string>(Math.Min(rows.Count, Rows + 2) + 4);
            int from = Math.Max(0, rows.Count - Rows - 2);
            for (int i = from; i < rows.Count; i++) all.Add(rows[i]);
            CurCol = -1; CurRow = -1;
            if (cur != null)
            {
                List<string> w = new List<string>(); Wrap(Prompt + (typing != null && typing.S.Length > 0 ? typing.S.Substring(0, Math.Min(typing.S.Length, typedN)) : ""), Cols, w);
                all.AddRange(w);
            }
            int skip = Math.Max(0, all.Count - Rows);
            using (Graphics g = Graphics.FromImage(Img))
            {
                g.Clear(Ansi.Back);
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                StringFormat sf = StringFormat.GenericTypographic;
                for (int r = skip; r < all.Count; r++)
                {
                    float y = 2 + (r - skip) * rh;
                    DrawRow(g, all[r], y, cw, rh, font, sf);
                    if (cur != null && r == all.Count - 1)
                    {
                        CurRow = r - skip;
                        CurCol = VisLen(all[r]);
                    }
                }
            }
        }

        static int VisLen(string s)
        {
            int n = 0;
            for (int i = 0; i < s.Length; i++)
            {
                if ((s[i] == '`' || s[i] == '\u0001') && i + 1 < s.Length) { i++; continue; }
                n++;
            }
            return n;
        }

        static readonly Dictionary<int, SolidBrush> brushes = new Dictionary<int, SolidBrush>();
        static SolidBrush Brush(Color c)
        {
            int k = c.ToArgb(); SolidBrush b;
            if (!brushes.TryGetValue(k, out b)) { b = new SolidBrush(c); brushes[k] = b; }
            return b;
        }

        static void DrawRow(Graphics g, string s, float y, float cw, int rh, Font font, StringFormat sf)
        {
            int fg = 7, bg = -1, col = 0;
            StringBuilder run = new StringBuilder(); int runStart = 0, runFg = 7, runBg = -1;
            for (int i = 0; i <= s.Length; i++)
            {
                bool end = i == s.Length;
                char c = end ? ' ' : s[i];
                bool code = !end && (c == '`' || c == '\u0001') && i + 1 < s.Length;
                if (end || code)
                {
                    if (run.Length > 0)
                    {
                        float x = 3 + runStart * cw;
                        if (runBg >= 0) g.FillRectangle(Brush(Ansi.C[runBg]), x, y, run.Length * cw + 0.5f, rh);
                        string t = run.ToString();
                        if (t.Trim().Length > 0) g.DrawString(t, font, Brush(Ansi.C[runFg]), x, y, sf);
                        run.Length = 0;
                    }
                    if (end) break;
                    char k = s[i + 1]; i++;
                    if (c == '`') fg = k == '0' ? 7 : Math.Max(0, Ansi.Index(k));
                    else bg = k == '0' ? -1 : Ansi.Index(k);
                    continue;
                }
                if (run.Length == 0) { runStart = col; runFg = fg; runBg = bg; }
                run.Append(c); col++;
            }
        }
    }

    class TermScene : Scene
    {
        readonly SaverForm f;
        readonly List<Pane> panes = new List<Pane>();
        readonly Font font;
        readonly float cw;
        readonly int rh;
        readonly int statusH;
        DateTime last = DateTime.UtcNow;
        double age, nextActive;
        int active;
        readonly Random rnd = new Random(Guid.NewGuid().GetHashCode());

        static readonly float[][] Layouts = {
            new float[] { 0, 0, 0.58f, 1, 0.58f, 0, 0.42f, 0.55f, 0.58f, 0.55f, 0.42f, 0.45f },
            new float[] { 0, 0, 0.5f, 0.5f, 0.5f, 0, 0.5f, 0.5f, 0, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f },
            new float[] { 0, 0, 0.5f, 0.6f, 0.5f, 0, 0.5f, 0.6f, 0, 0.6f, 0.34f, 0.4f, 0.34f, 0.6f, 0.33f, 0.4f, 0.67f, 0.6f, 0.33f, 0.4f },
            new float[] { 0, 0, 0.34f, 1, 0.34f, 0, 0.33f, 1, 0.67f, 0, 0.33f, 1 },
            new float[] { 0, 0, 0.4f, 0.5f, 0, 0.5f, 0.4f, 0.5f, 0.4f, 0, 0.6f, 1 } };
        static readonly int[] LayoutFor = { 0, 2, 1, 3, 4 };

        public TermScene(SaverForm form, int index)
        {
            f = form;
            int px = Math.Max(15, f.H / 75);
            font = new Font("Consolas", px, FontStyle.Regular, GraphicsUnit.Pixel);
            using (Graphics g = Graphics.FromImage(f.Frame))
            {
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                cw = g.MeasureString(new string('M', 60), font, 10000, StringFormat.GenericTypographic).Width / 60f;
            }
            rh = (int)Math.Round(px * 1.16);
            statusH = rh + 6;
            Net.Init();
            float[] lay = Layouts[LayoutFor[Math.Abs(index) % LayoutFor.Length]];
            int areaH = f.H - statusH;
            for (int i = 0; i + 3 < lay.Length; i += 4)
            {
                Pane p = new Pane(this);
                int x = (int)Math.Round(lay[i] * f.W), y = (int)Math.Round(lay[i + 1] * areaH);
                int x2 = (int)Math.Round((lay[i] + lay[i + 2]) * f.W), y2 = (int)Math.Round((lay[i + 1] + lay[i + 3]) * areaH);
                int w = x2 - x - 1, h = y2 - y - 1;
                p.Resize(x, y, w, h, (int)((w - 6) / cw), (h - 4) / rh);
                panes.Add(p);
            }
            // display 1 has the machine that looks at people, in its biggest pane that is not under the lock box
            Pane ana = null;
            if (index == 0) foreach (Pane p in panes) if (p.X > 0 && (ana == null || p.W * p.H > ana.W * ana.H)) ana = p;
            if (ana != null) { ana.Painter = new Analysis(); ana.Painter.Size(ana.W, ana.H); ana.Name = "machine"; }
            foreach (Pane p in panes) if (p != ana) { Scripts.Start(p, false); FastForward(p, 4 + rnd.NextDouble() * 40); }
            if (ana != null) for (double q = 0; q < 25; q += 0.05) ana.Step(0.05);
            active = 0; nextActive = 6 + rnd.NextDouble() * 10;
        }

        void FastForward(Pane p, double secs) { for (double t = 0; t < secs; t += 0.05) p.Step(0.05); }

        public override void Step()
        {
            DateTime now = DateTime.UtcNow;
            double dt = Math.Min(0.1, (now - last).TotalSeconds);
            last = now; age += dt;
            foreach (Pane p in panes)
            {
                p.Step(dt);
                if (p.Finished && p.Painter == null) Scripts.Start(p, true);
            }
            if (age >= nextActive) { active = (active + 1 + rnd.Next(Math.Max(1, panes.Count - 1))) % panes.Count; nextActive = age + 7 + rnd.NextDouble() * 16; }
        }

        public override void Draw(Graphics g)
        {
            g.Clear(Color.FromArgb(8, 8, 8));
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            bool blink = (Environment.TickCount / 530) % 2 == 0;
            for (int i = 0; i < panes.Count; i++)
            {
                Pane p = panes[i];
                p.Active = i == active;
                p.Render(f.Look, cw, rh, font);
                g.DrawImageUnscaled(p.Img, p.X, p.Y);
                using (Pen e = new Pen(p.Active ? Color.FromArgb(22, 198, 12) : Color.FromArgb(70, 70, 70), 1f)) g.DrawRectangle(e, p.X - 0.5f, p.Y - 0.5f, p.W + 1, p.H + 1);
                if (p.CurRow >= 0)
                {
                    float cx = p.X + 3 + p.CurCol * cw, cy = p.Y + 2 + p.CurRow * rh;
                    if (p.Active) { if (blink) g.FillRectangle(Brush(Color.FromArgb(204, 204, 204)), cx, cy, cw, rh); }
                    else using (Pen e = new Pen(Color.FromArgb(150, 204, 204, 204), 1f)) g.DrawRectangle(e, cx, cy, cw - 1, rh - 1);
                }
            }
            DrawStatus(g);
        }

        static SolidBrush Brush(Color c) { return new SolidBrush(c); }

        // the tmux status bar: the windows (one per pane) and the host and time
        void DrawStatus(Graphics g)
        {
            int y = f.H - statusH;
            Color green = Color.FromArgb(19, 161, 14);
            using (SolidBrush bg = new SolidBrush(green)) g.FillRectangle(bg, 0, y, f.W, statusH);
            using (SolidBrush ink = new SolidBrush(Color.FromArgb(12, 12, 12)))
            {
                StringBuilder sb = new StringBuilder("[ops] ");
                for (int i = 0; i < panes.Count; i++) sb.Append(i + ":" + panes[i].Name + (i == active ? "* " : i == (active + panes.Count - 1) % panes.Count ? "- " : " "));
                g.DrawString(sb.ToString(), font, ink, 4, y + 3, StringFormat.GenericTypographic);
                string right = "\"hackbox\" " + DateTime.Now.ToString("HH:mm dd-MMM-yy", CultureInfo.InvariantCulture);
                SizeF sz = g.MeasureString(right, font, 10000, StringFormat.GenericTypographic);
                g.DrawString(right, font, ink, f.W - sz.Width - 8, y + 3, StringFormat.GenericTypographic);
            }
        }
    }
}
