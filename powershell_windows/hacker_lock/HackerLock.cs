// Hacker Lock: a live "hacking" screensaver for Windows (Matrix rain plus a fake terminal) that
// covers every display. Installed as the system screensaver with "On resume, display logon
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

    class SaverForm : Form
    {
        const int CellW = 14;
        const int CellH = 18;
        const string Katakana = "ｱｲｳｴｵｶｷｸｹｺｻｼｽｾｿﾀﾁﾂﾃﾄﾅﾆﾇﾈﾉﾊﾋﾌﾍﾎﾏﾐﾑﾒﾓﾔﾕﾖﾗﾘﾙﾚﾛﾜﾝ0123456789:.=*+-<>";

        static readonly string[] Commands = {
            "nmap -sS -p- 10.0.0.0/24", "hydra -l admin -P rockyou.txt ssh://target", "sqlmap -u site/login --dbs",
            "msfconsole -q -x 'use exploit/multi/handler'", "john --wordlist=dict.txt hashes.txt", "tcpdump -i eth0 -w cap.pcap",
            "aircrack-ng -w list.txt capture.cap", "gobuster dir -u https://target -w common.txt", "cat /etc/shadow | head",
            "ssh -D 9050 relay-03", "openssl enc -d -aes-256-cbc -in vault.bin", "traceroute -T 203.0.113.9"
        };
        static readonly string[] Oks = {
            "firewall rule injected", "tunnel established via relay", "certificate pinned", "kernel module loaded",
            "session token captured", "payload staged", "packet filter bypassed", "proxy chain ready (5 hops)",
            "checksum verified", "privilege escalation complete", "backdoor listener active", "logs wiped"
        };
        static readonly string[] Warns = {
            "IDS signature match, rerouting", "latency spike on hop 3", "honeypot suspected at 10.0.4.9",
            "rate limit hit, rotating address", "entropy low, reseeding", "certificate mismatch ignored"
        };

        readonly bool test;
        readonly Random rnd = new Random(Guid.NewGuid().GetHashCode());
        readonly List<string> lines = new List<string>();
        readonly DateTime started = DateTime.UtcNow;
        Bitmap buf;
        Graphics bg;
        Font rainFont, termFont, bigFont, midFont;
        SolidBrush fade, trail, head, panel;
        Pen border;
        int cols;
        int[] y, speed, tick;
        char[] last;
        DateTime nextLine = DateTime.UtcNow;
        Point? startMouse;
        System.Windows.Forms.Timer timer;
        int frames;

        readonly string shotPath;
        bool shotDone;

        public SaverForm(Rectangle bounds, bool test, string shotPath)
        {
            this.test = test;
            this.shotPath = shotPath;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Bounds = bounds;
            TopMost = true;
            ShowInTaskbar = false;
            BackColor = Color.Black;
            DoubleBuffered = true;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            buf = new Bitmap(Math.Max(1, Width), Math.Max(1, Height));
            bg = Graphics.FromImage(buf);
            bg.Clear(Color.Black);
            bg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            rainFont = new Font("MS Gothic", 16f, FontStyle.Bold, GraphicsUnit.Pixel);
            termFont = new Font("Consolas", 15f, FontStyle.Regular, GraphicsUnit.Pixel);
            midFont = new Font("Consolas", 20f, FontStyle.Regular, GraphicsUnit.Pixel);
            bigFont = new Font("Consolas", 54f, FontStyle.Bold, GraphicsUnit.Pixel);
            fade = new SolidBrush(Color.FromArgb(30, 0, 0, 0));
            trail = new SolidBrush(Color.FromArgb(0, 175, 65));
            head = new SolidBrush(Color.FromArgb(210, 255, 220));
            panel = new SolidBrush(Color.FromArgb(185, 0, 10, 0));
            border = new Pen(Color.FromArgb(0, 200, 70), 1f);

            cols = Width / CellW + 1;
            y = new int[cols]; speed = new int[cols]; tick = new int[cols]; last = new char[cols];
            for (int i = 0; i < cols; i++)
            {
                y[i] = -CellH * rnd.Next(1, 60);
                speed[i] = rnd.Next(1, 4);
                last[i] = ' ';
            }
            for (int i = 0; i < 8; i++) lines.Add(NewLine());

            timer = new System.Windows.Forms.Timer();
            timer.Interval = 40;
            timer.Tick += delegate { Advance(); Invalidate(); };
            timer.Start();
            Activate();
            Cursor.Hide();
        }

        void Advance()
        {
            frames++;
            bg.FillRectangle(fade, 0, 0, buf.Width, buf.Height);
            for (int i = 0; i < cols; i++)
            {
                if (++tick[i] < speed[i]) continue;
                tick[i] = 0;
                int x = i * CellW;
                if (y[i] >= 0 && y[i] < Height) bg.DrawString(last[i].ToString(), rainFont, trail, x, y[i]);
                y[i] += CellH;
                if (y[i] > Height + CellH * 4)
                {
                    y[i] = -CellH * rnd.Next(1, 30);
                    speed[i] = rnd.Next(1, 4);
                }
                if (y[i] >= 0)
                {
                    last[i] = Katakana[rnd.Next(Katakana.Length)];
                    bg.DrawString(last[i].ToString(), rainFont, head, x, y[i]);
                }
            }
            if (DateTime.UtcNow >= nextLine)
            {
                lines.Add(NewLine());
                nextLine = DateTime.UtcNow.AddMilliseconds(rnd.Next(120, 650));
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

        string Ip() { return rnd.Next(1, 223) + "." + rnd.Next(0, 255) + "." + rnd.Next(0, 255) + "." + rnd.Next(1, 255); }
        string Hex(int n) { string s = ""; for (int i = 0; i < n; i++) s += rnd.Next(16).ToString("x"); return s; }

        string NewLine()
        {
            switch (rnd.Next(10))
            {
                case 0: case 1: return "root@node-" + rnd.Next(1, 99).ToString("00") + ":~# " + Commands[rnd.Next(Commands.Length)];
                case 2: case 3: return "[ OK ] " + Oks[rnd.Next(Oks.Length)];
                case 4: return "[ .. ] scanning " + Ip() + ":" + new[] { 22, 80, 443, 3389, 8080, 5432 }[rnd.Next(6)];
                case 5: return "0x" + Hex(8) + "  " + Hex(2) + " " + Hex(2) + " " + Hex(2) + " " + Hex(2) + " " + Hex(2) + " " + Hex(2) + " " + Hex(2) + " " + Hex(2);
                case 6: return "[WARN] " + Warns[rnd.Next(Warns.Length)];
                case 7:
                    int pct = rnd.Next(5, 100), filled = pct / 5;
                    return "decrypting handshake [" + new string('#', filled) + new string('-', 20 - filled) + "] " + pct + "%";
                case 8: return "[ OK ] key accepted: user@" + Ip();
                default: return "downloading " + Hex(6) + ".bin  " + rnd.Next(1, 999) + " KB/s";
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.DrawImageUnscaled(buf, 0, 0);
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

            // Terminal log, top left.
            int lineH = 19, pad = 14;
            int maxLines = Math.Max(4, Math.Min(26, (int)(Height * 0.42) / lineH));
            while (lines.Count > maxLines) lines.RemoveAt(0);
            int pw = Math.Min(760, (int)(Width * 0.55));
            Rectangle box = new Rectangle(36, 36, pw, lines.Count * lineH + pad * 2);
            g.FillRectangle(panel, box);
            g.DrawRectangle(border, box);
            for (int i = 0; i < lines.Count; i++)
            {
                string s = lines[i];
                Color c = s.StartsWith("[WARN]") ? Color.FromArgb(255, 200, 70)
                        : s.StartsWith("root@") ? Color.FromArgb(210, 255, 220)
                        : Color.FromArgb(70, 255, 120);
                using (SolidBrush b = new SolidBrush(c)) g.DrawString(s, termFont, b, box.X + pad, box.Y + pad + i * lineH);
            }

            // Centre: status text.
            bool cursorOn = (Environment.TickCount / 500) % 2 == 0;
            string title = "SESSION LOCKED" + (cursorOn ? "_" : " ");
            string sub = "move the mouse or press any key to sign in";
            string clock = DateTime.Now.ToString("HH:mm:ss");
            SizeF ts = g.MeasureString(title, bigFont);
            SizeF ss = g.MeasureString(sub, midFont);
            SizeF cs = g.MeasureString(clock, midFont);
            float w = Math.Max(ts.Width, ss.Width) + 80f;
            float h = ts.Height + ss.Height + cs.Height + 60f;
            RectangleF cb = new RectangleF((Width - w) / 2f, (Height - h) / 2f, w, h);
            g.FillRectangle(panel, cb);
            g.DrawRectangle(border, cb.X, cb.Y, cb.Width, cb.Height);
            using (SolidBrush hi = new SolidBrush(Color.FromArgb(120, 255, 160)))
            using (SolidBrush lo = new SolidBrush(Color.FromArgb(60, 220, 110)))
            {
                g.DrawString(title, bigFont, hi, (Width - ts.Width) / 2f, cb.Y + 20f);
                g.DrawString(sub, midFont, lo, (Width - ss.Width) / 2f, cb.Y + 30f + ts.Height);
                g.DrawString(clock, midFont, lo, (Width - cs.Width) / 2f, cb.Y + 40f + ts.Height + ss.Height);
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
                if (bg != null) bg.Dispose();
                if (buf != null) buf.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
