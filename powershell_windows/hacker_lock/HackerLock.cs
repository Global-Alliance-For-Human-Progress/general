// Hacker Lock: a live "hacking" screensaver for Windows (Matrix rain plus a fake terminal) with
// Person of Interest touches layered on top (a live relationship graph of numbers coloured by
// category, traced from person to person; the Machine's analysis feed; the show's opening
// lines) that covers every display. Installed as the system screensaver with "On resume, display logon
// screen" switched on, so waking it asks for your Windows sign-in. Run it with "/lock" (what the
// Ctrl+Alt+H shortcut does) to start it immediately instead of waiting for the idle timeout.
//
// Modes (the standard screensaver command line):
//   /s     run the saver          /c   settings (none)      /p   preview (ignored)
//   /t     test run: exits by itself after 9 seconds, never locks
//   (a real /s run locks Windows, like Win+L, as soon as it is woken)
//
// Each display shows something different, as one wide extended screen rather than copies:
//   primary  the main scene: Matrix rain, hacking terminal, relationship graph, SESSION LOCKED
//   next     RELATIONSHIP GRAPH: a large live graph of subjects over dimmed rain, with a live subject list
//   next     NETWORK: a full-height terminal beside a drifting node graph
//   next     NUMBERS: rain with a "number received" card and analysis bars
// (a fifth display starts the cycle again from RELATIONSHIP GRAPH)
//   /t <file.png> [role]  same, and also saves a picture of its own window to that file; the
//          optional role (0 to 3) forces that display layout (for testing on a single display)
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
                int forced = -1;
                if (test && args.Length > 2) int.TryParse(args[2], out forced);
                List<Screen> screens = new List<Screen>(Screen.AllScreens);
                // Primary first, the rest left to right, so the roles follow how the desk is laid out.
                screens.Sort(delegate (Screen a, Screen b)
                {
                    if (a.Primary != b.Primary) return a.Primary ? -1 : 1;
                    return a.Bounds.X.CompareTo(b.Bounds.X);
                });
                for (int i = 0; i < screens.Count; i++) new SaverForm(screens[i].Bounds, test, shot, i, forced).Show();
                Application.Run();
            }
            return 0;
        }
    }

    class Subject
    {
        public float X, Y, VX, VY;
        public int Id, Cat, Flash, Timer, Hr;
        public double Conf;
        public List<int> Links = new List<int>();
    }

    class Node
    {
        public float X, Y, VX, VY;
        public int Hot;
        public string Name;
    }

    class SaverForm : Form
    {
        const int CellW = 14;
        const int CellH = 18;
        const string Katakana = "ｱｲｳｴｵｶｷｸｹｺｻｼｽｾｿﾀﾁﾂﾃﾄﾅﾆﾇﾈﾉﾊﾋﾌﾍﾎﾏﾐﾑﾒﾓﾔﾕﾖﾗﾘﾙﾚﾛﾜﾝ0123456789:.=*+-<>";

        // Person of Interest: 0 irrelevant (white), 1 relevant (yellow), 2 threat (red), 3 asset (blue)
        static readonly string[] CatNames = { "IRRELEVANT", "RELEVANT", "THREAT", "ASSET" };
        static readonly Color[] CatColors = {
            Color.FromArgb(225, 230, 235), Color.FromArgb(255, 206, 40), Color.FromArgb(235, 58, 58), Color.FromArgb(84, 163, 255)
        };
        static readonly string[] Sources = {
            "DMV RECORDS", "PHONE RECORDS", "TRANSIT CARDS", "CCTV ARCHIVE", "FINANCIAL RECORDS",
            "SATELLITE IMAGERY", "EMAIL METADATA", "PARKING CAMERAS", "HOSPITAL ADMISSIONS", "AIRLINE MANIFESTS"
        };
        // From the show's opening narration, cycled under the lock message.
        static readonly string[] Quotes = {
            "You are being watched.",
            "The government has a secret system.",
            "A machine that spies on you every hour of every day.",
            "I know because I built it.",
            "We are not alone. We are watching.",
            "The Machine never sleeps."
        };
        static readonly Color Pale = Color.FromArgb(222, 228, 234);
        static readonly Color Green = Color.FromArgb(70, 255, 120);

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
        readonly string shotPath;
        bool shotDone;
        readonly Random rnd = new Random(Guid.NewGuid().GetHashCode());
        readonly List<Subject> subjects = new List<Subject>();
        readonly List<string> lines = new List<string>();
        readonly DateTime started = DateTime.UtcNow;
        Bitmap buf;
        Graphics bg;
        Font rainFont, tiny, small, term, mid, big;
        SolidBrush fade, trail, head, panel, textBrush;
        Pen border, linePen;
        int cols;
        int[] y, speed, tick;
        char[] last;
        DateTime nextLine = DateTime.UtcNow;
        Point? startMouse;
        System.Windows.Forms.Timer timer;
        int frames;

        readonly int index;
        readonly int role; // 0 main, 1 tracking, 2 network, 3 numbers
        Bitmap back, overlay;
        readonly List<Node> nodes = new List<Node>();
        readonly double[] prog = new double[6];
        string numberText = "000-00-0000";
        int numberUntil;
        int numberCat;

        public SaverForm(Rectangle bounds, bool test, string shotPath, int index, int forcedRole)
        {
            this.index = forcedRole >= 0 ? forcedRole : index;
            this.role = forcedRole >= 0 ? forcedRole : (index == 0 ? 0 : 1 + ((index - 1) % 3));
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
            tiny = new Font("Consolas", 12f, FontStyle.Bold, GraphicsUnit.Pixel);
            small = new Font("Consolas", 13f, FontStyle.Regular, GraphicsUnit.Pixel);
            term = new Font("Consolas", 15f, FontStyle.Regular, GraphicsUnit.Pixel);
            mid = new Font("Consolas", 20f, FontStyle.Regular, GraphicsUnit.Pixel);
            big = new Font("Consolas", 54f, FontStyle.Bold, GraphicsUnit.Pixel);
            fade = new SolidBrush(Color.FromArgb(30, 0, 0, 0));
            trail = new SolidBrush(Color.FromArgb(0, 175, 65));
            head = new SolidBrush(Color.FromArgb(210, 255, 220));
            panel = new SolidBrush(Color.FromArgb(185, 0, 10, 0));
            textBrush = new SolidBrush(Pale);
            border = new Pen(Color.FromArgb(0, 200, 70), 1f);
            linePen = new Pen(Pale, 1f);

            cols = Width / CellW + 1;
            y = new int[cols]; speed = new int[cols]; tick = new int[cols]; last = new char[cols];
            for (int i = 0; i < cols; i++)
            {
                y[i] = -CellH * rnd.Next(1, 60);
                speed[i] = rnd.Next(1, 4);
                last[i] = ' ';
            }

            int count = role == 0 ? Math.Max(14, Math.Min(24, Width * Height / 170000))
                      : role == 1 ? Math.Max(28, Math.Min(46, Width * Height / 80000)) : 0;
            for (int i = 0; i < count; i++) subjects.Add(NewSubject());
            BuildLinks();
            if (role == 1 || role == 2) BuildBackdrop();
            if (role == 2)
            {
                for (int i = 0; i < 34; i++)
                {
                    Node n = new Node();
                    n.X = Width * 0.5f + (float)rnd.NextDouble() * (Width * 0.45f);
                    n.Y = 130 + (float)rnd.NextDouble() * (Height - 260);
                    n.VX = ((float)rnd.NextDouble() - 0.5f) * 0.9f;
                    n.VY = ((float)rnd.NextDouble() - 0.5f) * 0.9f;
                    n.Name = rnd.Next(10, 250) + "." + rnd.Next(0, 255);
                    nodes.Add(n);
                }
            }
            for (int i = 0; i < prog.Length; i++) prog[i] = rnd.NextDouble() * 100;
            for (int i = 0; i < (role == 2 ? 30 : 9); i++) lines.Add(NewLine());

            timer = new System.Windows.Forms.Timer();
            timer.Interval = 40;
            timer.Tick += delegate { Advance(); Invalidate(); };
            timer.Start();
            Activate();
            Cursor.Hide();
        }

        // Static layers for the tracking and network displays: a grid, and scanlines plus a vignette.
        void BuildBackdrop()
        {
            back = new Bitmap(Math.Max(1, Width), Math.Max(1, Height));
            using (Graphics g = Graphics.FromImage(back))
            {
                g.Clear(role == 1 ? Color.Transparent : Color.FromArgb(5, 8, 7)); // the graph display lets the rain show through
                using (Pen fine = new Pen(Color.FromArgb(16, 120, 255, 170), 1f))
                using (Pen coarse = new Pen(Color.FromArgb(30, 120, 255, 170), 1f))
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
            s.X = (role == 1 ? 520 : 80) + (float)rnd.NextDouble() * Math.Max(1, Width - (role == 1 ? 600 : 160));
            s.Y = 100 + (float)rnd.NextDouble() * Math.Max(1, Height - 220);
            bool taken;
            do
            {
                s.Id = rnd.Next(1000, 9999);
                taken = false;
                foreach (Subject other in subjects) if (other.Id == s.Id) taken = true;
            } while (taken);
            s.Cat = PickCategory();
            s.Timer = rnd.Next(200, 700);
            s.Conf = 88 + rnd.NextDouble() * 11;
            s.Hr = rnd.Next(58, 118);
            return s;
        }

        // Each person is tied to their one or two nearest neighbours, plus a few long links, so the
        // graph is a connected web rather than a pile of pairs.
        readonly List<int[]> edges = new List<int[]>();
        List<int> trace;
        float traceT;
        DateTime nextTrace = DateTime.UtcNow.AddSeconds(2);

        void AddEdge(int a, int b)
        {
            if (a == b) return;
            foreach (int[] e in edges) if ((e[0] == a && e[1] == b) || (e[0] == b && e[1] == a)) return;
            edges.Add(new int[] { a, b });
            subjects[a].Links.Add(b);
            subjects[b].Links.Add(a);
        }

        void BuildLinks()
        {
            int n = subjects.Count;
            for (int i = 1; i < n; i++)
            {
                // tie each new person to the nearest earlier one, which keeps the whole graph connected
                int best = 0; float bd = float.MaxValue;
                for (int j = 0; j < i; j++)
                {
                    float dx = subjects[i].X - subjects[j].X, dy = subjects[i].Y - subjects[j].Y;
                    float d = dx * dx + dy * dy;
                    if (d < bd) { bd = d; best = j; }
                }
                AddEdge(i, best);
            }
            for (int k = 0; k < n / 2; k++) AddEdge(rnd.Next(n), rnd.Next(n));
        }

        int PickCategory()
        {
            int r = rnd.Next(100);
            return r < 58 ? 0 : r < 76 ? 1 : r < 88 ? 2 : 3;
        }

        void StepRain()
        {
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
        }

        void Advance()
        {
            frames++;
            if (role == 0 || role == 1 || role == 3) StepRain();
            if (role == 2) StepNodes();
            if (role == 3) StepNumbers();
            if (role == 0 || role == 1) StepPeople();
            if (DateTime.UtcNow >= nextLine)
            {
                lines.Add(NewLine());
                nextLine = DateTime.UtcNow.AddMilliseconds(role == 2 ? rnd.Next(60, 260) : rnd.Next(150, 700));
            }
            if (shotPath != null && !shotDone && (DateTime.UtcNow - started).TotalSeconds > 6)
            {
                shotDone = true;
                using (Bitmap pic = new Bitmap(Width, Height))
                {
                    DrawToBitmap(pic, new Rectangle(0, 0, Width, Height)); // this window only, never the rest of the desktop
                    pic.Save(shotPath, System.Drawing.Imaging.ImageFormat.Png);
                }
            }
            if (test && (DateTime.UtcNow - started).TotalSeconds > 9) Quit();
        }

        string Ip() { return rnd.Next(1, 223) + "." + rnd.Next(0, 255) + "." + rnd.Next(0, 255) + "." + rnd.Next(1, 255); }
        string Hex(int n) { string s = ""; for (int i = 0; i < n; i++) s += rnd.Next(16).ToString("x"); return s; }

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

        // Half hacking terminal, half the Machine's analysis feed.
        string NewLine()
        {
            Subject s = subjects.Count > 0 ? subjects[rnd.Next(subjects.Count)] : NewSubject();
            switch (rnd.Next(14))
            {
                case 0: case 1: return "root@node-" + rnd.Next(1, 99).ToString("00") + ":~# " + Commands[rnd.Next(Commands.Length)];
                case 2: return "[ OK ] " + Oks[rnd.Next(Oks.Length)];
                case 3: return "[ .. ] scanning " + Ip() + ":" + new[] { 22, 80, 443, 3389, 8080, 5432 }[rnd.Next(6)];
                case 4: return "0x" + Hex(8) + "  " + Hex(2) + " " + Hex(2) + " " + Hex(2) + " " + Hex(2) + " " + Hex(2) + " " + Hex(2) + " " + Hex(2) + " " + Hex(2);
                case 5: return "[WARN] " + Warns[rnd.Next(Warns.Length)];
                case 6:
                    int pct = rnd.Next(5, 100), filled = pct / 5;
                    return "decrypting handshake [" + new string('#', filled) + new string('-', 20 - filled) + "] " + pct + "%";
                case 7: return "[SYS] SURVEILLANCE NODES ONLINE: " + rnd.Next(41000, 49999);
                case 8: return "[CAM " + rnd.Next(1, 99).ToString("00") + "] SUBJECT " + s.Id + " ACQUIRED";
                case 9: return "[ID ] FACIAL MATCH " + s.Conf.ToString("0.0") + "%  RECORD LINKED";
                case 10: return "[NET] CROSS-REFERENCING " + Sources[rnd.Next(Sources.Length)];
                case 11: return "[SYS] ANALYZING " + (subjects.Count > 0 ? subjects.Count : rnd.Next(120, 900)) + " SUBJECTS IN VIEW";
                case 12: return ClassificationLine(s);
                default: return "[SYS] NUMBER RECEIVED " + rnd.Next(100, 999) + "-" + rnd.Next(10, 99) + "-" + rnd.Next(1000, 9999);
            }
        }

        static Color LineColor(string line)
        {
            if (line.StartsWith("[THR]")) return CatColors[2];
            if (line.StartsWith("[REL]")) return CatColors[1];
            if (line.StartsWith("[AST]")) return CatColors[3];
            if (line.StartsWith("[WARN]")) return Color.FromArgb(255, 200, 70);
            if (line.StartsWith("root@")) return Color.FromArgb(210, 255, 220);
            if (line.StartsWith("[SYS]") || line.StartsWith("[CAM") || line.StartsWith("[ID") || line.StartsWith("[NET]")) return Pale;
            return Green;
        }

        void Corner(Graphics g, Pen p, float x, float y, float dx, float dy, float len)
        {
            g.DrawLine(p, x, y, x + dx * len, y);
            g.DrawLine(p, x, y, x, y + dy * len);
        }

        // ---- relationship graph: numbers as nodes, coloured by category, tied by their links ----
        void StepPeople()
        {
            int n = subjects.Count;
            float area = (float)Width * Height;
            float L = 0.42f * (float)Math.Sqrt(area / Math.Max(1, n));
            // On the graph display the list panel owns the left edge, so the graph lives to its right.
            float minX = role == 1 ? 500f : 70f;
            float cx = (minX + Width - 70f) / 2f, cy = Height / 2f;
            float[] fx = new float[n], fy = new float[n];
            for (int i = 0; i < n; i++)
                for (int j = i + 1; j < n; j++)
                {
                    float dx = subjects[i].X - subjects[j].X, dy = subjects[i].Y - subjects[j].Y;
                    float d = (float)Math.Sqrt(dx * dx + dy * dy) + 0.5f;
                    float f = (L * L * 0.22f) / d;
                    fx[i] += dx / d * f; fy[i] += dy / d * f;
                    fx[j] -= dx / d * f; fy[j] -= dy / d * f;
                }
            foreach (int[] e in edges)
            {
                Subject a = subjects[e[0]], b = subjects[e[1]];
                float dx = b.X - a.X, dy = b.Y - a.Y;
                float d = (float)Math.Sqrt(dx * dx + dy * dy) + 0.5f;
                float f = (d - L) * 0.5f;
                fx[e[0]] += dx / d * f; fy[e[0]] += dy / d * f;
                fx[e[1]] -= dx / d * f; fy[e[1]] -= dy / d * f;
            }
            for (int i = 0; i < n; i++)
            {
                Subject s = subjects[i];
                fx[i] += (cx - s.X) * 0.012f + ((float)rnd.NextDouble() - 0.5f) * 1.6f;
                fy[i] += (cy - s.Y) * 0.012f + ((float)rnd.NextDouble() - 0.5f) * 1.6f;
                s.VX = (s.VX + fx[i] * 0.02f) * 0.9f;
                s.VY = (s.VY + fy[i] * 0.02f) * 0.9f;
                s.VX = Math.Max(-2.4f, Math.Min(2.4f, s.VX));
                s.VY = Math.Max(-2.4f, Math.Min(2.4f, s.VY));
                s.X = Math.Max(minX, Math.Min(Width - 70f, s.X + s.VX));
                s.Y = Math.Max(90f, Math.Min(Height - 100f, s.Y + s.VY));
                if (frames % 9 == 0) s.Conf = Math.Max(80, Math.Min(99.9, s.Conf + (rnd.NextDouble() - 0.5) * 1.4));
                if (frames % 25 == 0) s.Hr = Math.Max(52, Math.Min(150, s.Hr + rnd.Next(-3, 4) + (s.Cat == 2 ? 1 : 0)));
                if (s.Flash > 0) s.Flash--;
                if (--s.Timer <= 0)
                {
                    int old = s.Cat;
                    s.Cat = PickCategory();
                    s.Timer = rnd.Next(300, 900);
                    if (s.Cat != old) { s.Flash = 26; lines.Add(ClassificationLine(s)); }
                }
            }
            StepTrace();
        }

        // Every few seconds: follow the links from one person to another, then classify who it lands on.
        void StepTrace()
        {
            if (trace == null)
            {
                if (DateTime.UtcNow < nextTrace) return;
                int start = rnd.Next(subjects.Count);
                int[] prev = new int[subjects.Count];
                int[] dist = new int[subjects.Count];
                for (int i = 0; i < prev.Length; i++) { prev[i] = -1; dist[i] = -1; }
                Queue<int> q = new Queue<int>();
                q.Enqueue(start); dist[start] = 0;
                while (q.Count > 0)
                {
                    int u = q.Dequeue();
                    foreach (int v in subjects[u].Links) if (dist[v] < 0) { dist[v] = dist[u] + 1; prev[v] = u; q.Enqueue(v); }
                }
                List<int> far = new List<int>();
                for (int i = 0; i < dist.Length; i++) if (dist[i] >= 2) far.Add(i);
                if (far.Count == 0) { nextTrace = DateTime.UtcNow.AddSeconds(2); return; }
                int target = far[rnd.Next(far.Count)];
                List<int> path = new List<int>();
                for (int v = target; v != -1; v = prev[v]) path.Add(v);
                path.Reverse();
                trace = path;
                traceT = 0f;
                lines.Add("[NET] TRACING SUBJECT " + subjects[start].Id + " TO " + subjects[target].Id + " (" + (path.Count - 1) + " HOPS)");
                return;
            }
            traceT += 0.07f;
            if (traceT >= trace.Count - 1)
            {
                Subject t = subjects[trace[trace.Count - 1]];
                int old = t.Cat;
                t.Cat = old == 0 ? (rnd.Next(100) < 60 ? 1 : (rnd.Next(100) < 55 ? 2 : 3)) : PickCategory();
                t.Flash = 30;
                t.Timer = rnd.Next(400, 900);
                lines.Add(ClassificationLine(t));
                trace = null;
                nextTrace = DateTime.UtcNow.AddMilliseconds(rnd.Next(4000, 8000));
            }
        }

        void DrawPeople(Graphics g)
        {
            float dim = role == 0 ? 0.6f : 1f; // behind the centre message on the main display
            foreach (int[] e in edges)
            {
                Subject a = subjects[e[0]], b = subjects[e[1]];
                int top = Math.Max(a.Cat, b.Cat);
                Color c = top == 0 ? Pale : CatColors[top];
                linePen.Color = Color.FromArgb((int)((top == 0 ? 60 : 110) * dim), c);
                g.DrawLine(linePen, a.X, a.Y, b.X, b.Y);
            }
            if (trace != null)
            {
                Color tc = Color.FromArgb(235, 255, 255, 255);
                using (Pen p = new Pen(tc, 3f))
                {
                    int full = (int)traceT;
                    for (int i = 0; i < full && i + 1 < trace.Count; i++)
                        g.DrawLine(p, subjects[trace[i]].X, subjects[trace[i]].Y, subjects[trace[i + 1]].X, subjects[trace[i + 1]].Y);
                    if (full + 1 < trace.Count)
                    {
                        Subject a = subjects[trace[full]], b = subjects[trace[full + 1]];
                        float f = traceT - full;
                        float px = a.X + (b.X - a.X) * f, py = a.Y + (b.Y - a.Y) * f;
                        g.DrawLine(p, a.X, a.Y, px, py);
                        using (SolidBrush glow = new SolidBrush(Color.FromArgb(90, 255, 255, 255))) g.FillEllipse(glow, px - 9f, py - 9f, 18f, 18f);
                        g.FillEllipse(Brushes.White, px - 4f, py - 4f, 8f, 8f);
                    }
                }
            }
            foreach (Subject s in subjects)
            {
                Color c = CatColors[s.Cat];
                float r = s.Cat == 0 ? 4.5f : 7f;
                if (s.Cat > 0)
                {
                    double pulse = 0.5 + 0.5 * Math.Sin(frames * (s.Cat == 2 ? 0.30 : 0.12) + s.Id);
                    float hr = r + 5f + (float)pulse * 5f;
                    using (Pen ring = new Pen(Color.FromArgb((int)((60 + 100 * pulse) * dim), c), 1.5f))
                        g.DrawEllipse(ring, s.X - hr, s.Y - hr, hr * 2f, hr * 2f);
                }
                if (s.Flash > 0)
                {
                    float fr = 10f + (26 - Math.Min(26, s.Flash)) * 1.8f;
                    using (Pen ring = new Pen(Color.FromArgb(Math.Min(255, s.Flash * 9), Color.White), 2f))
                        g.DrawEllipse(ring, s.X - fr, s.Y - fr, fr * 2f, fr * 2f);
                }
                using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(240 * (s.Cat == 0 ? dim : 1f)), c)))
                {
                    g.FillEllipse(b, s.X - r, s.Y - r, r * 2f, r * 2f);
                    if (role == 1 || s.Cat > 0)
                    {
                        string label = s.Id.ToString() + (s.Cat > 0 ? "  " + CatNames[s.Cat] : "");
                        SizeF ls = g.MeasureString(label, tiny);
                        using (SolidBrush strip = new SolidBrush(Color.FromArgb(150, 0, 0, 0)))
                            g.FillRectangle(strip, s.X + r + 3f, s.Y - 8f, ls.Width - 2f, 15f);
                        g.DrawString(label, tiny, b, s.X + r + 4f, s.Y - 8f);
                    }
                }
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            if (role == 2) g.DrawImageUnscaled(back, 0, 0);
            else
            {
                g.DrawImageUnscaled(buf, 0, 0);
                if (role == 1)
                {
                    // Rain behind the graph, dimmed so the labels stay readable, with the grid over it.
                    using (SolidBrush shade = new SolidBrush(Color.FromArgb(120, 0, 0, 0))) g.FillRectangle(shade, 0, 0, Width, Height);
                    g.DrawImageUnscaled(back, 0, 0);
                }
            }
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (role == 0 || role == 1) DrawPeople(g);
            if (role == 2) DrawNodes(g);
            g.SmoothingMode = SmoothingMode.Default;
            if (role == 0) { DrawLog(g, false); DrawCentre(g); }
            else if (role == 1) DrawSubjectList(g);
            else if (role == 2) { DrawLog(g, true); }
            else DrawNumbers(g);
            DrawHud(g);
            if (role != 0) DrawBanner(g);
            if (role == 1 || role == 2) g.DrawImageUnscaled(overlay, 0, 0);
        }

        // ---- network display: nodes drifting, linked when close, some flaring red ----
        void StepNodes()
        {
            float left = Width * 0.5f, right = Width - 30f;
            foreach (Node n in nodes)
            {
                n.X += n.VX; n.Y += n.VY;
                if (n.X < left) { n.X = left; n.VX = Math.Abs(n.VX); }
                if (n.X > right) { n.X = right; n.VX = -Math.Abs(n.VX); }
                if (n.Y < 130) { n.Y = 130; n.VY = Math.Abs(n.VY); }
                if (n.Y > Height - 90) { n.Y = Height - 90; n.VY = -Math.Abs(n.VY); }
                if (n.Hot > 0) n.Hot--;
            }
            if (frames % 45 == 0) nodes[rnd.Next(nodes.Count)].Hot = 70;
        }

        void DrawNodes(Graphics g)
        {
            using (SolidBrush hb = new SolidBrush(Green))
                g.DrawString("NETWORK TRACE  //  " + nodes.Count + " NODES  //  " + (nodes.FindAll(delegate (Node n) { return n.Hot > 0; }).Count) + " COMPROMISED", tiny, hb, Width * 0.5f, 100f);
            for (int i = 0; i < nodes.Count; i++)
                for (int j = i + 1; j < nodes.Count; j++)
                {
                    float dx = nodes[i].X - nodes[j].X, dy = nodes[i].Y - nodes[j].Y;
                    float d = (float)Math.Sqrt(dx * dx + dy * dy);
                    if (d > 190f) continue;
                    bool hot = nodes[i].Hot > 0 || nodes[j].Hot > 0;
                    linePen.Color = hot ? Color.FromArgb((int)(150 * (1 - d / 190f)) + 40, CatColors[2]) : Color.FromArgb((int)(130 * (1 - d / 190f)), Green);
                    g.DrawLine(linePen, nodes[i].X, nodes[i].Y, nodes[j].X, nodes[j].Y);
                }
            foreach (Node n in nodes)
            {
                Color c = n.Hot > 0 ? CatColors[2] : Green;
                using (SolidBrush b = new SolidBrush(c)) g.FillEllipse(b, n.X - 4f, n.Y - 4f, 8f, 8f);
                if (n.Hot > 0)
                {
                    float r = 6f + (70 - n.Hot) * 0.45f;
                    using (Pen ring = new Pen(Color.FromArgb(Math.Max(0, n.Hot * 3), c), 1.5f)) g.DrawEllipse(ring, n.X - r, n.Y - r, r * 2f, r * 2f);
                    using (SolidBrush b = new SolidBrush(c)) g.DrawString(n.Name, tiny, b, n.X + 8f, n.Y - 18f);
                }
            }
        }

        // ---- tracking display: live list of everyone in view ----
        void DrawSubjectList(Graphics g)
        {
            int rowH = 22, pad = 14;
            int rows = Math.Min(subjects.Count, Math.Max(3, (Height - 200) / rowH));
            List<Subject> ordered = new List<Subject>(subjects);
            ordered.Sort(delegate (Subject a, Subject b)
            {
                int ra = a.Cat == 2 ? 0 : a.Cat == 1 ? 1 : a.Cat == 3 ? 2 : 3, rb = b.Cat == 2 ? 0 : b.Cat == 1 ? 1 : b.Cat == 3 ? 2 : 3;
                return ra != rb ? ra.CompareTo(rb) : a.Id.CompareTo(b.Id);
            });
            Rectangle box = new Rectangle(36, 36, 420, rows * rowH + pad * 2 + 24);
            g.FillRectangle(panel, box);
            g.DrawRectangle(border, box);
            using (SolidBrush hb = new SolidBrush(Green))
                g.DrawString("RELATIONSHIP GRAPH  //  " + subjects.Count + " SUBJECTS  //  " + edges.Count + " LINKS", tiny, hb, box.X + pad, box.Y + 8);
            for (int i = 0; i < rows; i++)
            {
                Subject s = ordered[i];
                Color c = CatColors[s.Cat];
                float yy = box.Y + 26 + pad + i * rowH;
                using (SolidBrush b = new SolidBrush(c))
                {
                    g.FillRectangle(b, box.X + pad, yy + 4f, 8f, 8f);
                    g.DrawString("ID " + s.Id.ToString("0000"), term, b, box.X + pad + 18f, yy);
                    g.DrawString(CatNames[s.Cat], term, b, box.X + pad + 150f, yy);
                    g.DrawString(s.Conf.ToString("0.0") + "%", term, b, box.X + pad + 320f, yy);
                }
            }
        }

        // ---- numbers display: the number received, and the sources being searched ----
        void StepNumbers()
        {
            if (Environment.TickCount > numberUntil)
            {
                numberText = rnd.Next(100, 999) + "-" + rnd.Next(10, 99) + "-" + rnd.Next(1000, 9999);
                numberCat = rnd.Next(100) < 55 ? 1 : (rnd.Next(100) < 55 ? 2 : 3);
                numberUntil = Environment.TickCount + rnd.Next(5000, 9000);
                for (int i = 0; i < prog.Length; i++) prog[i] = 0;
            }
            for (int i = 0; i < prog.Length; i++) if (prog[i] < 100) prog[i] = Math.Min(100, prog[i] + rnd.NextDouble() * (0.4 + i * 0.12));
        }

        void DrawNumbers(Graphics g)
        {
            using (Font huge = new Font("Consolas", 92f, FontStyle.Bold, GraphicsUnit.Pixel))
            {
                string label = "NUMBER RECEIVED";
                SizeF ns = g.MeasureString(numberText, huge);
                float w = Math.Max(ns.Width, 640f) + 90f;
                float h = ns.Height + 130f + prog.Length * 24f + 20f;
                RectangleF cb = new RectangleF((Width - w) / 2f, (Height - h) / 2f, w, h);
                g.FillRectangle(panel, cb);
                g.DrawRectangle(border, cb.X, cb.Y, cb.Width, cb.Height);
                Color c = CatColors[numberCat];
                using (SolidBrush lo = new SolidBrush(Green))
                using (SolidBrush cc = new SolidBrush(c))
                using (SolidBrush pale = new SolidBrush(Pale))
                {
                    g.DrawString(label, mid, lo, cb.X + 40f, cb.Y + 22f);
                    g.DrawString(numberText, huge, pale, cb.X + 40f, cb.Y + 52f);
                    string status = prog[prog.Length - 1] >= 100 ? CatNames[numberCat] : "ANALYZING";
                    g.DrawString("STATUS  " + status, mid, cc, cb.X + 40f, cb.Y + 60f + ns.Height);
                    for (int i = 0; i < prog.Length; i++)
                    {
                        float yy = cb.Y + 106f + ns.Height + i * 24f;
                        g.DrawString(Sources[i], small, lo, cb.X + 40f, yy);
                        RectangleF bar = new RectangleF(cb.X + 270f, yy + 3f, cb.Width - 270f - 130f, 10f);
                        g.DrawRectangle(border, bar.X, bar.Y, bar.Width, bar.Height);
                        g.FillRectangle(prog[i] >= 100 ? cc : lo, bar.X + 1f, bar.Y + 1f, (float)(bar.Width - 2f) * (float)(prog[i] / 100.0), bar.Height - 1f);
                        g.DrawString(prog[i] >= 100 ? "MATCH" : ((int)prog[i]).ToString() + "%", small, pale, bar.Right + 12f, yy);
                    }
                }
            }
        }

        // Extra displays carry a slim reminder at the bottom, so every screen reads as locked.
        void DrawBanner(Graphics g)
        {
            string text = "DISPLAY " + (index + 1) + "   SESSION LOCKED   move the mouse or press any key to sign in   " + Quotes[(Environment.TickCount / 5000) % Quotes.Length];
            SizeF ts = g.MeasureString(text, small);
            using (SolidBrush strip = new SolidBrush(Color.FromArgb(185, 0, 10, 0)))
            using (SolidBrush yellow = new SolidBrush(CatColors[1]))
            {
                g.FillRectangle(strip, 0, Height - 38f, Width, 38f);
                g.DrawString(text, small, yellow, (Width - ts.Width) / 2f, Height - 28f);
            }
        }

        void DrawLog(Graphics g, bool tall)
        {
            int lineH = 19, pad = 14;
            int maxLines = tall ? Math.Max(8, (Height - 170) / lineH) : Math.Max(4, Math.Min(26, (int)(Height * 0.4) / lineH));
            while (lines.Count > maxLines) lines.RemoveAt(0);
            Rectangle box = tall ? new Rectangle(36, 36, (int)(Width * 0.44), lines.Count * lineH + pad * 2 + 20)
                                 : new Rectangle(36, 36, Math.Min(760, (int)(Width * 0.55)), lines.Count * lineH + pad * 2 + 20);
            g.FillRectangle(panel, box);
            g.DrawRectangle(border, box);
            using (SolidBrush hb = new SolidBrush(Green))
                g.DrawString("THE MACHINE  //  SURVEILLANCE FEED", tiny, hb, box.X + pad, box.Y + 8);
            for (int i = 0; i < lines.Count; i++)
            {
                using (SolidBrush b = new SolidBrush(LineColor(lines[i])))
                    g.DrawString(lines[i], term, b, box.X + pad, box.Y + 22 + pad + i * lineH);
            }
        }

        void DrawHud(Graphics g)
        {
            string a = "CAM " + (index == 0 ? 1 + (Environment.TickCount / 6000) % 24 : index + 1).ToString("00");
            string b = DateTime.Now.ToString("yyyy-MM-dd  HH:mm:ss");
            string c = "SUBJECTS TRACKED " + (subjects.Count > 0 ? subjects.Count : 1000 + (Environment.TickCount / 3000) % 900);
            SizeF sb = g.MeasureString(b, mid), sc = g.MeasureString(c, small), sa = g.MeasureString(a, mid);
            float right = Width - 40f;
            using (SolidBrush strip = new SolidBrush(Color.FromArgb(150, 0, 0, 0)))
                g.FillRectangle(strip, right - sb.Width - sa.Width - 110f, 30f, sb.Width + sa.Width + 120f, sb.Height + sc.Height + 12f);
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
            string title = "SESSION LOCKED" + (cursorOn ? "_" : " ");
            string sub = "move the mouse or press any key to sign in";
            string clock = DateTime.Now.ToString("HH:mm:ss");
            string quote = Quotes[(Environment.TickCount / 5000) % Quotes.Length];
            SizeF ts = g.MeasureString(title, big), ss = g.MeasureString(sub, mid), cs = g.MeasureString(clock, mid), qs = g.MeasureString(quote, small);
            float w = Math.Max(Math.Max(ts.Width, ss.Width), qs.Width) + 80f;
            float h = ts.Height + ss.Height + cs.Height + qs.Height + 76f;
            RectangleF cb = new RectangleF((Width - w) / 2f, (Height - h) / 2f, w, h);
            g.FillRectangle(panel, cb);
            g.DrawRectangle(border, cb.X, cb.Y, cb.Width, cb.Height);
            using (SolidBrush hi = new SolidBrush(Color.FromArgb(120, 255, 160)))
            using (SolidBrush lo = new SolidBrush(Color.FromArgb(60, 220, 110)))
            using (SolidBrush yellow = new SolidBrush(CatColors[1]))
            {
                g.DrawString(title, big, hi, (Width - ts.Width) / 2f, cb.Y + 20f);
                g.DrawString(sub, mid, lo, (Width - ss.Width) / 2f, cb.Y + 30f + ts.Height);
                g.DrawString(clock, mid, lo, (Width - cs.Width) / 2f, cb.Y + 40f + ts.Height + ss.Height);
                g.DrawString(quote, small, yellow, (Width - qs.Width) / 2f, cb.Y + 52f + ts.Height + ss.Height + cs.Height);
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
                if (back != null) back.Dispose();
                if (overlay != null) overlay.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
