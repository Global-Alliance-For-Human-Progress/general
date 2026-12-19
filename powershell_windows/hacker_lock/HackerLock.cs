// Hacker Lock: a live surveillance-screen screensaver for Windows in the style of Person of
// Interest (tracked people with colour-coded brackets, a feed of fake analysis, "you are being
// watched") that covers every display. Installed as the system screensaver with "On resume, display logon
// screen" switched on, so waking it asks for your Windows sign-in. Run it with "/lock" (what the
// Ctrl+Alt+H shortcut does) to start it immediately instead of waiting for the idle timeout.
//
// Modes (the standard screensaver command line):
//   /s     run the saver          /c   settings (none)      /p   preview (ignored)
//   /t     test run: exits by itself after 8 seconds, never locks
//   (a real /s run locks Windows, like Win+L, as soon as it is woken)
//   /t <file.png>  same, and also saves a picture of its own window to that file (for testing)
//   /lock  ask Windows to start the configured screensaver right now
//
// Built with the C# 5 compiler that ships with Windows, so no SDK is needed.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace HackerLock
{
    static class Program
    {
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] static extern IntPtr GetDesktopWindow();
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] static extern bool LockWorkStation();

        // True for a real run: waking the saver then locks Windows (same as Win+L), so the sign-in
        // is always asked for. Windows' own "lock on wake" skips it when you wake within a few
        // seconds of the start, which is why this does not rely on it.
        public static bool LockOnExit;

        public static void LockNow() { LockWorkStation(); }

        const int WM_SYSCOMMAND = 0x0112;
        static readonly IntPtr SC_SCREENSAVE = new IntPtr(0xF140);

        [STAThread]
        static int Main(string[] args)
        {
            string mode = args.Length > 0 ? args[0].Trim().ToLowerInvariant() : "/c";

            if (mode.StartsWith("/c") || mode.StartsWith("-c"))
            {
                MessageBox.Show("Hacker Lock has no settings.\n\nPress Ctrl+Alt+H to start it now.\nIt also starts by itself after the idle time set in Screen Saver Settings, and asks for your Windows sign-in when you wake it.",
                    "Hacker Lock", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return 0;
            }
            if (mode.StartsWith("/p") || mode.StartsWith("-p")) return 0;

            if (mode == "/lock")
            {
                // Same message Windows sends when the idle timer runs out, so the screensaver
                // starts exactly as if you had been idle, including the sign-in on resume.
                SendMessage(GetDesktopWindow(), WM_SYSCOMMAND, SC_SCREENSAVE, IntPtr.Zero);
                return 0;
            }

            bool test = mode == "/t";
            if (!(test || mode.StartsWith("/s") || mode.StartsWith("-s"))) return 0;

            LockOnExit = !test;
            SetProcessDPIAware(); // real pixels on scaled displays, so the rain is sharp
            bool created;
            using (Mutex single = new Mutex(true, "HackerLockSaverInstance", out created))
            {
                if (!created) return 0;
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                string shot = (test && args.Length > 1) ? args[1] : null;
                foreach (Screen screen in Screen.AllScreens) new SaverForm(screen.Bounds, test, shot).Show();
                Application.Run();
            }
            return 0;
        }
    }

    class Subject
    {
        public float X, Y, VX, VY, Scale;
        public int Id, Cat, Flash, Timer, Hr;
        public double Conf;
        public List<PointF> Trail = new List<PointF>();
    }

    class SaverForm : Form
    {
        // 0 irrelevant (white), 1 relevant (yellow), 2 threat (red), 3 asset (blue)
        static readonly string[] CatNames = { "IRRELEVANT", "RELEVANT", "THREAT", "ASSET" };
        static readonly Color[] CatColors = {
            Color.FromArgb(225, 230, 235), Color.FromArgb(255, 206, 40), Color.FromArgb(235, 58, 58), Color.FromArgb(84, 163, 255)
        };
        static readonly string[] Sources = {
            "DMV RECORDS", "PHONE RECORDS", "TRANSIT CARDS", "CCTV ARCHIVE", "FINANCIAL RECORDS",
            "SATELLITE IMAGERY", "EMAIL METADATA", "PARKING CAMERAS", "HOSPITAL ADMISSIONS", "AIRLINE MANIFESTS"
        };
        static readonly Color Pale = Color.FromArgb(222, 228, 234);

        readonly bool test;
        readonly string shotPath;
        bool shotDone;
        readonly Random rnd = new Random(Guid.NewGuid().GetHashCode());
        readonly List<Subject> subjects = new List<Subject>();
        readonly List<string> lines = new List<string>();
        readonly DateTime started = DateTime.UtcNow;
        Bitmap back, overlay;
        Font tiny, small, term, mid, big;
        SolidBrush panel, textBrush;
        Pen border, linePen;
        DateTime nextLine = DateTime.UtcNow;
        Point? startMouse;
        System.Windows.Forms.Timer timer;
        int frames;

        public SaverForm(Rectangle bounds, bool test, string shotPath)
        {
            this.test = test;
            this.shotPath = shotPath;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Bounds = bounds;
            TopMost = true;
            ShowInTaskbar = false;
            BackColor = Color.FromArgb(6, 8, 10);
            DoubleBuffered = true;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            tiny = new Font("Consolas", 12f, FontStyle.Bold, GraphicsUnit.Pixel);
            small = new Font("Consolas", 13f, FontStyle.Regular, GraphicsUnit.Pixel);
            term = new Font("Consolas", 15f, FontStyle.Regular, GraphicsUnit.Pixel);
            mid = new Font("Consolas", 19f, FontStyle.Regular, GraphicsUnit.Pixel);
            big = new Font("Consolas", 46f, FontStyle.Bold, GraphicsUnit.Pixel);
            panel = new SolidBrush(Color.FromArgb(190, 4, 6, 8));
            textBrush = new SolidBrush(Pale);
            border = new Pen(Color.FromArgb(120, Pale), 1f);
            linePen = new Pen(Pale, 1f);
            BuildBackdrop();

            int count = Math.Max(5, Math.Min(14, Width * Height / 260000));
            for (int i = 0; i < count; i++) subjects.Add(NewSubject());
            for (int i = 0; i < 9; i++) lines.Add(NewLine());

            timer = new System.Windows.Forms.Timer();
            timer.Interval = 40;
            timer.Tick += delegate { Advance(); Invalidate(); };
            timer.Start();
            Activate();
            Cursor.Hide();
        }

        // Static layers, drawn once: the grid, and a scanline + vignette overlay for the CRT look.
        void BuildBackdrop()
        {
            back = new Bitmap(Math.Max(1, Width), Math.Max(1, Height));
            using (Graphics g = Graphics.FromImage(back))
            {
                g.Clear(Color.FromArgb(6, 8, 10));
                using (Pen fine = new Pen(Color.FromArgb(14, 255, 255, 255), 1f))
                using (Pen coarse = new Pen(Color.FromArgb(26, 255, 255, 255), 1f))
                {
                    for (int x = 0; x < Width; x += 64) g.DrawLine((x % 256 == 0) ? coarse : fine, x, 0, x, Height);
                    for (int yy = 0; yy < Height; yy += 64) g.DrawLine((yy % 256 == 0) ? coarse : fine, 0, yy, Width, yy);
                }
            }
            overlay = new Bitmap(Math.Max(1, Width), Math.Max(1, Height));
            using (Graphics g = Graphics.FromImage(overlay))
            {
                using (Pen scan = new Pen(Color.FromArgb(34, 0, 0, 0), 1f))
                    for (int yy = 0; yy < Height; yy += 3) g.DrawLine(scan, 0, yy, Width, yy);
                using (GraphicsPath path = new GraphicsPath())
                {
                    path.AddEllipse(-Width * 0.25f, -Height * 0.25f, Width * 1.5f, Height * 1.5f);
                    using (PathGradientBrush v = new PathGradientBrush(path))
                    {
                        v.CenterColor = Color.FromArgb(0, 0, 0, 0);
                        v.SurroundColors = new Color[] { Color.FromArgb(150, 0, 0, 0) };
                        v.FocusScales = new PointF(0.6f, 0.6f);
                        g.FillRectangle(v, 0, 0, Width, Height);
                    }
                }
            }
        }

        Subject NewSubject()
        {
            Subject s = new Subject();
            s.Scale = 0.8f + (float)rnd.NextDouble() * 0.9f;
            s.X = 80 + (float)rnd.NextDouble() * (Width - 160);
            s.Y = 120 + (float)rnd.NextDouble() * (Height - 240);
            s.VX = ((float)rnd.NextDouble() - 0.5f) * 3f;
            s.VY = ((float)rnd.NextDouble() - 0.5f) * 2f;
            s.Id = rnd.Next(1000, 9999);
            s.Cat = PickCategory();
            s.Timer = rnd.Next(120, 520);
            s.Conf = 88 + rnd.NextDouble() * 11;
            s.Hr = rnd.Next(58, 118);
            return s;
        }

        int PickCategory()
        {
            int r = rnd.Next(100);
            return r < 58 ? 0 : r < 76 ? 1 : r < 88 ? 2 : 3;
        }

        void Advance()
        {
            frames++;
            foreach (Subject s in subjects)
            {
                s.VX += ((float)rnd.NextDouble() - 0.5f) * 0.12f;
                s.VY += ((float)rnd.NextDouble() - 0.5f) * 0.08f;
                s.VX = Math.Max(-1.7f, Math.Min(1.7f, s.VX));
                s.VY = Math.Max(-1.0f, Math.Min(1.0f, s.VY));
                s.X += s.VX; s.Y += s.VY;
                float mx = 60 * s.Scale, my = 70 * s.Scale;
                if (s.X < mx) { s.X = mx; s.VX = Math.Abs(s.VX); }
                if (s.X > Width - mx) { s.X = Width - mx; s.VX = -Math.Abs(s.VX); }
                if (s.Y < my + 40) { s.Y = my + 40; s.VY = Math.Abs(s.VY); }
                if (s.Y > Height - my - 40) { s.Y = Height - my - 40; s.VY = -Math.Abs(s.VY); }
                if (frames % 2 == 0)
                {
                    s.Trail.Add(new PointF(s.X, s.Y));
                    if (s.Trail.Count > 48) s.Trail.RemoveAt(0);
                }
                if (frames % 9 == 0) s.Conf = Math.Max(80, Math.Min(99.9, s.Conf + (rnd.NextDouble() - 0.5) * 1.4));
                if (frames % 25 == 0) s.Hr = Math.Max(52, Math.Min(150, s.Hr + rnd.Next(-3, 4) + (s.Cat == 2 ? 1 : 0)));
                if (s.Flash > 0) s.Flash--;
                if (--s.Timer <= 0)
                {
                    int old = s.Cat;
                    s.Cat = PickCategory();
                    s.Timer = rnd.Next(150, 600);
                    if (s.Cat != old)
                    {
                        s.Flash = 22;
                        lines.Add(ClassificationLine(s));
                    }
                }
            }
            if (DateTime.UtcNow >= nextLine)
            {
                lines.Add(NewLine());
                nextLine = DateTime.UtcNow.AddMilliseconds(rnd.Next(250, 900));
            }
            if (shotPath != null && !shotDone && (DateTime.UtcNow - started).TotalSeconds > 3)
            {
                shotDone = true;
                using (Bitmap pic = new Bitmap(Width, Height))
                {
                    DrawToBitmap(pic, new Rectangle(0, 0, Width, Height)); // this window only, never the rest of the desktop
                    pic.Save(shotPath, System.Drawing.Imaging.ImageFormat.Png);
                }
            }
            if (test && (DateTime.UtcNow - started).TotalSeconds > 8) Quit();
        }

        string ClassificationLine(Subject s)
        {
            string id = s.Id.ToString();
            switch (s.Cat)
            {
                case 1: return "[REL] SUBJECT " + id + " FLAGGED RELEVANT";
                case 2: return "[THR] SUBJECT " + id + " ASSESSED THREAT. PRIORITY HIGH";
                case 3: return "[AST] SUBJECT " + id + " CLASSIFIED ASSET";
                default: return "[SYS] SUBJECT " + id + " DOWNGRADED. IRRELEVANT";
            }
        }

        string NewLine()
        {
            Subject s = subjects[rnd.Next(subjects.Count)];
            switch (rnd.Next(8))
            {
                case 0: return "[SYS] SURVEILLANCE NODES ONLINE: " + rnd.Next(41000, 49999);
                case 1: return "[CAM " + rnd.Next(1, 99).ToString("00") + "] SUBJECT " + s.Id + " ACQUIRED";
                case 2: return "[ID ] FACIAL MATCH " + s.Conf.ToString("0.0") + "%  RECORD LINKED";
                case 3: return "[NET] CROSS-REFERENCING " + Sources[rnd.Next(Sources.Length)];
                case 4: return "[SYS] ANALYZING " + subjects.Count + " SUBJECTS IN VIEW";
                case 5: return "[NET] " + Sources[rnd.Next(Sources.Length)] + ": " + rnd.Next(2, 90) + " MATCHES";
                case 6: return ClassificationLine(s);
                default: return "[SYS] NUMBER RECEIVED " + rnd.Next(100, 999) + "-" + rnd.Next(10, 99) + "-" + rnd.Next(1000, 9999);
            }
        }

        static Color TagColor(string line)
        {
            if (line.StartsWith("[THR]")) return CatColors[2];
            if (line.StartsWith("[REL]")) return CatColors[1];
            if (line.StartsWith("[AST]")) return CatColors[3];
            return Pale;
        }

        void Corner(Graphics g, Pen p, float x, float y, float dx, float dy, float len)
        {
            g.DrawLine(p, x, y, x + dx * len, y);
            g.DrawLine(p, x, y, x, y + dy * len);
        }

        void DrawSubject(Graphics g, Subject s)
        {
            Color c = CatColors[s.Cat];
            float w = 44f * s.Scale, h = w * 2.3f;
            float x = s.X - w / 2f, y = s.Y - h / 2f;

            for (int i = 1; i < s.Trail.Count; i++)
            {
                linePen.Color = Color.FromArgb(6 + (int)(80.0 * i / s.Trail.Count), c);
                g.DrawLine(linePen, s.Trail[i - 1], s.Trail[i]);
            }

            // A faint figure inside the box: head and shoulders.
            float hr = w * 0.2f;
            using (SolidBrush fill = new SolidBrush(Color.FromArgb(34, c)))
                g.FillEllipse(fill, s.X - hr, y + h * 0.12f, hr * 2f, hr * 2.3f);
            linePen.Color = Color.FromArgb(95, c);
            g.DrawEllipse(linePen, s.X - hr, y + h * 0.12f, hr * 2f, hr * 2.3f);
            g.DrawArc(linePen, s.X - w * 0.4f, y + h * 0.4f, w * 0.8f, h * 0.55f, 180f, 180f);

            int alpha = s.Cat == 2 ? 150 + (int)(105 * (0.5 + 0.5 * Math.Sin(frames * 0.35))) : 235;
            float thick = s.Flash > 0 ? 3f : 2f;
            using (Pen p = new Pen(Color.FromArgb(alpha, s.Flash > 0 ? Color.White : c), thick))
            {
                float len = w * 0.28f;
                Corner(g, p, x, y, 1, 1, len);
                Corner(g, p, x + w, y, -1, 1, len);
                Corner(g, p, x, y + h, 1, -1, len);
                Corner(g, p, x + w, y + h, -1, -1, len);
            }
            if (s.Flash > 0)
            {
                float grow = s.Flash * 1.6f;
                using (Pen ring = new Pen(Color.FromArgb(s.Flash * 9, c), 1f))
                    g.DrawRectangle(ring, x - grow, y - grow, w + grow * 2f, h + grow * 2f);
            }

            using (SolidBrush b = new SolidBrush(Color.FromArgb(alpha, c)))
            {
                g.DrawString(CatNames[s.Cat], tiny, b, x, y - 16f);
                g.DrawString("ID " + s.Id.ToString("0000") + "-" + (char)('A' + s.Id % 7), small, b, x, y + h + 3f);
                g.DrawString("CONF " + s.Conf.ToString("0.0") + "%", small, b, x, y + h + 17f);
                if (s.Cat == 2) g.DrawString("HR " + s.Hr + " BPM", small, b, x, y + h + 31f);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.DrawImageUnscaled(back, 0, 0);
            foreach (Subject s in subjects) DrawSubject(g, s);
            DrawLog(g);
            DrawHud(g);
            DrawCentre(g);
            g.DrawImageUnscaled(overlay, 0, 0);
        }

        void DrawLog(Graphics g)
        {
            int lineH = 19, pad = 14;
            int maxLines = Math.Max(4, Math.Min(24, (int)(Height * 0.34) / lineH));
            while (lines.Count > maxLines) lines.RemoveAt(0);
            Rectangle box = new Rectangle(36, 36, Math.Min(640, (int)(Width * 0.5)), lines.Count * lineH + pad * 2 + 22);
            g.FillRectangle(panel, box);
            g.DrawRectangle(border, box);
            g.DrawString("SURVEILLANCE FEED", tiny, textBrush, box.X + pad, box.Y + 8);
            for (int i = 0; i < lines.Count; i++)
            {
                using (SolidBrush b = new SolidBrush(TagColor(lines[i])))
                    g.DrawString(lines[i], term, b, box.X + pad, box.Y + 24 + pad + i * lineH);
            }
        }

        void DrawHud(Graphics g)
        {
            string a = "CAM " + (1 + (Environment.TickCount / 6000) % 24).ToString("00");
            string b = DateTime.Now.ToString("yyyy-MM-dd  HH:mm:ss");
            string c = "SUBJECTS TRACKED " + subjects.Count;
            SizeF sb = g.MeasureString(b, mid), sc = g.MeasureString(c, small), sa = g.MeasureString(a, mid);
            float right = Width - 40f;
            g.DrawString(b, mid, textBrush, right - sb.Width, 36f);
            g.DrawString(c, small, textBrush, right - sc.Width, 36f + sb.Height);
            g.DrawString(a, mid, textBrush, right - sb.Width - sa.Width - 100f, 36f);
            if ((Environment.TickCount / 600) % 2 == 0)
                using (SolidBrush red = new SolidBrush(CatColors[2]))
                    g.FillEllipse(red, right - sb.Width - 66f, 42f, 12f, 12f);
            g.DrawString("REC", small, textBrush, right - sb.Width - 50f, 40f);
        }

        void DrawCentre(Graphics g)
        {
            bool cursorOn = (Environment.TickCount / 500) % 2 == 0;
            string title = "YOU ARE BEING WATCHED" + (cursorOn ? "_" : " ");
            string sub = "SESSION LOCKED. IDENTIFY YOURSELF.";
            string hint = "move the mouse or press any key";
            SizeF ts = g.MeasureString(title, big), ss = g.MeasureString(sub, mid), hs = g.MeasureString(hint, small);
            float w = Math.Max(ts.Width, ss.Width) + 90f;
            float h = ts.Height + ss.Height + hs.Height + 70f;
            RectangleF cb = new RectangleF((Width - w) / 2f, Height * 0.5f - h / 2f, w, h);
            g.FillRectangle(panel, cb);
            using (Pen p = new Pen(Pale, 2f))
            {
                float len = 26f;
                Corner(g, p, cb.X, cb.Y, 1, 1, len);
                Corner(g, p, cb.Right, cb.Y, -1, 1, len);
                Corner(g, p, cb.X, cb.Bottom, 1, -1, len);
                Corner(g, p, cb.Right, cb.Bottom, -1, -1, len);
            }
            using (SolidBrush yellow = new SolidBrush(CatColors[1]))
            using (SolidBrush dim = new SolidBrush(Color.FromArgb(150, Pale)))
            {
                g.DrawString(title, big, textBrush, (Width - ts.Width) / 2f, cb.Y + 22f);
                g.DrawString(sub, mid, yellow, (Width - ss.Width) / 2f, cb.Y + 30f + ts.Height);
                g.DrawString(hint, small, dim, (Width - hs.Width) / 2f, cb.Y + 44f + ts.Height + ss.Height);
            }
        }

        bool Armed() { return (DateTime.UtcNow - started).TotalMilliseconds > 700; }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (startMouse == null) { startMouse = e.Location; return; }
            if (!Armed()) return;
            int dx = e.X - startMouse.Value.X, dy = e.Y - startMouse.Value.Y;
            if (dx * dx + dy * dy > 144) Quit();
        }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (Armed()) Quit(); }
        protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (Armed()) Quit(); }

        static void Quit()
        {
            // Lock first, then close: Windows switches to the sign-in screen, so the desktop
            // underneath is never shown.
            if (Program.LockOnExit) Program.LockNow();
            Cursor.Show();
            Application.Exit();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (timer != null) timer.Dispose();
                if (back != null) back.Dispose();
                if (overlay != null) overlay.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
