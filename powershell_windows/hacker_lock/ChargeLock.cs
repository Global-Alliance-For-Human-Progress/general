// Charge Lock: a live "hacking" screensaver for Windows (Matrix rain plus an operations terminal)
// themed on electric car charging, with Person of Interest touches. A live network of Ampeco
// (charge point management), Chargebee (billing) and Odoo (ERP) with sites and charge points,
// every charge point classified the way the Machine classifies people (irrelevant, relevant,
// threat, asset), sessions traced from the plug to the invoice, and an OCPP / OCPI / Machine
// event feed. It covers every display. Waking it locks Windows (the same lock as Win+L).
//
// Modes (the standard screensaver command line):
//   /s     run the saver          /c   settings (none)      /p   preview (ignored)
//   /t     test run: exits by itself after 9 seconds, never locks
//   (a real /s run locks Windows, like Win+L, as soon as it is woken)
//
// Each display shows something different, as one wide extended screen rather than copies:
//   primary  the main scene: Matrix rain, operations terminal, charging network, SESSION LOCKED
//   next     CHARGING NETWORK: a large live graph over dimmed rain, with a live charge point list
//   next     OCPP BACKEND: a full-height event feed beside a drifting node graph
//   next     LIVE SESSION: rain with a charging session card, from plug to invoice
// (a fifth display starts the cycle again from CHARGING NETWORK)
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

namespace ChargeLock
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
                MessageBox.Show("Charge Lock has no settings.\n\nPress Ctrl+Alt+E to start it now.\nIt also starts by itself after the idle time set in Screen Saver Settings, and asks for your Windows sign-in when you wake it.",
                    "Charge Lock", MessageBoxButtons.OK, MessageBoxIcon.Information);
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
            using (Mutex single = new Mutex(true, "ChargeLockSaverInstance", out created))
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
        public int Id, Cat, Flash, Timer, Kind, Site; // Kind: 0 charge point, 1 site, 2 system
        public string Name;
        public Color Brand;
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

        // Charge point status (OCPP): 0 available, 1 reserved, 2 faulted, 3 charging
        static readonly string[] CatNames = { "AVAILABLE", "RESERVED", "FAULTED", "CHARGING" };
        // The Machine's verdict on the same four states: white, yellow, red and blue, as on the show.
        static readonly string[] ClassNames = { "IRRELEVANT", "RELEVANT", "THREAT", "ASSET" };
        static readonly Color[] CatColors = {
            Color.FromArgb(70, 255, 120), Color.FromArgb(255, 206, 40), Color.FromArgb(235, 58, 58), Color.FromArgb(84, 163, 255)
        };
        // The three systems, each in its own colour everywhere it appears.
        static readonly Color AmpecoColor = Color.FromArgb(90, 205, 255);
        static readonly Color ChargebeeColor = Color.FromArgb(255, 150, 60);
        static readonly Color OdooColor = Color.FromArgb(196, 140, 255);
        static readonly string[] Cities = { "ZURICH", "BERN", "BASEL", "LAUSANNE", "LUZERN", "WINTERTHUR", "ST. GALLEN", "LUGANO" };
        static readonly string[] Connectors = { "CCS", "CHADEMO", "TYPE 2" };
        static readonly string[] Faults = { "GroundFailure", "OverCurrentFailure", "ConnectorLockFailure", "EVCommunicationError", "PowerMeterFailure", "HighTemperature" };
        static readonly string[] Partners = { "HUB-NORD", "HUB-ALPEN", "HUB-EUROPA", "HUB-LEMAN" };
        static readonly string[] PipelineNames = {
            "BATTERY (SOC)", "POWER (KW)", "AMPECO SESSION SYNC", "CHARGEBEE USAGE RATING", "ODOO INVOICE POSTED", "OCPI ROAMING CDR"
        };
        static readonly Color[] PipelineColors = {
            Color.FromArgb(84, 163, 255), Color.FromArgb(70, 255, 120), AmpecoColor, ChargebeeColor, OdooColor, Color.FromArgb(70, 255, 120)
        };
        static readonly string[] Quotes = {
            "You are being watched.",
            "Every kWh accounted for.",
            "A machine that watches every charge point, every hour of every day.",
            "Managed by Ampeco. Billed by Chargebee. Booked in Odoo.",
            "OCPP 1.6J and 2.0.1 connected.",
            "The Machine never sleeps."
        };
        static readonly Color Pale = Color.FromArgb(222, 228, 234);
        static readonly Color Green = Color.FromArgb(70, 255, 120);

        readonly bool test;
        readonly string shotPath;
        bool shotDone;
        readonly Random rnd = new Random(Guid.NewGuid().GetHashCode());
        readonly List<Subject> subjects = new List<Subject>();
        readonly List<int[]> edges = new List<int[]>();
        readonly List<string> lines = new List<string>();
        readonly DateTime started = DateTime.UtcNow;
        readonly int index;
        readonly int role; // 0 main, 1 charging network, 2 OCPP backend, 3 live session
        readonly List<Node> nodes = new List<Node>();
        Bitmap buf, back, overlay;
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
        List<int> trace;
        float traceT;
        DateTime nextTrace = DateTime.UtcNow.AddSeconds(2);
        // live session display
        string sCp, sType, sInv, sDriver;
        int sKw, sConn, sId, sHold, sClass;
        double energy, soc, power, cost;
        bool sDone;
        readonly double[] prog = new double[6];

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

            if (role == 0 || role == 1) BuildGraph();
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
                    n.Name = "CP-" + rnd.Next(1000, 9999);
                    nodes.Add(n);
                }
            }
            for (int i = 0; i < (role == 2 ? 30 : 9); i++) lines.Add(NewLine());

            timer = new System.Windows.Forms.Timer();
            timer.Interval = 40;
            timer.Tick += delegate { Advance(); Invalidate(); };
            timer.Start();
            Activate();
            Cursor.Hide();
        }

        // Static layers for the graph and backend displays: a grid, and scanlines plus a vignette.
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

        // ---------------------------------------------------------------- the charging network

        int PickCategory()
        {
            int r = rnd.Next(100);
            return r < 40 ? 0 : r < 52 ? 1 : r < 60 ? 2 : 3;
        }

        // A charge point with a random number and status.
        Subject NewCp()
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
            s.Kind = 0;
            s.Name = "CP-" + s.Id;
            s.Cat = PickCategory();
            s.Timer = rnd.Next(200, 700);
            return s;
        }

        void AddEdge(int a, int b)
        {
            if (a == b) return;
            foreach (int[] e in edges) if ((e[0] == a && e[1] == b) || (e[0] == b && e[1] == a)) return;
            edges.Add(new int[] { a, b });
            subjects[a].Links.Add(b);
            subjects[b].Links.Add(a);
        }

        Subject NewHub(int kind, string name, Color brand, float x, float y)
        {
            Subject s = new Subject();
            s.Kind = kind; s.Name = name; s.Brand = brand; s.X = x; s.Y = y; s.Id = 0; s.Cat = 0; s.Timer = int.MaxValue;
            return s;
        }

        // Ampeco, Chargebee and Odoo are tied together in the middle; each site hangs off Ampeco
        // and its charge points hang off their site.
        void BuildGraph()
        {
            float minX = role == 1 ? 520f : 80f;
            float cx = (minX + Width) / 2f, cy = Height / 2f;
            subjects.Add(NewHub(2, "AMPECO CPMS", AmpecoColor, cx - 60, cy));
            subjects.Add(NewHub(2, "CHARGEBEE BILLING", ChargebeeColor, cx + 80, cy - 70));
            subjects.Add(NewHub(2, "ODOO ERP", OdooColor, cx + 80, cy + 70));
            AddEdge(0, 1); AddEdge(0, 2); AddEdge(1, 2);

            int sites = role == 1 ? 6 : 4;
            int cps = role == 1 ? 32 : 14;
            for (int i = 0; i < sites; i++)
            {
                double ang = i * Math.PI * 2 / sites;
                float sx = cx + (float)Math.Cos(ang) * Width * 0.22f, sy = cy + (float)Math.Sin(ang) * Height * 0.3f;
                Subject site = NewHub(1, Cities[i % Cities.Length], Pale, sx, sy);
                subjects.Add(site);
                AddEdge(subjects.Count - 1, 0);
            }
            for (int i = 0; i < cps; i++)
            {
                Subject cp = NewCp();
                int siteIdx = 3 + rnd.Next(sites);
                cp.Site = siteIdx;
                cp.X = subjects[siteIdx].X + ((float)rnd.NextDouble() - 0.5f) * 220f;
                cp.Y = subjects[siteIdx].Y + ((float)rnd.NextDouble() - 0.5f) * 220f;
                subjects.Add(cp);
                AddEdge(subjects.Count - 1, siteIdx);
            }
        }

        string RandCp()
        {
            List<Subject> cps = subjects.FindAll(delegate (Subject s) { return s.Kind == 0; });
            return cps.Count > 0 ? cps[rnd.Next(cps.Count)].Name : "CP-" + rnd.Next(1000, 9999);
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
            if (role == 3) StepSession();
            if (role == 0 || role == 1) StepNetwork();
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

        // ---------------------------------------------------------------- the event feed

        string Hex(int n) { string s = ""; for (int i = 0; i < n; i++) s += rnd.Next(16).ToString("x"); return s; }
        string Kwh() { return (rnd.Next(30, 780) / 10.0).ToString("0.0"); }
        string Chf(double amount) { return amount.ToString("0.00"); }
        string InvoiceNo() { return "INV/2026/" + rnd.Next(1000, 9999); }

        string StatusLine(Subject s)
        {
            switch (s.Cat)
            {
                case 1: return "[AMPECO] " + s.Name + " RESERVED idTag RFID-" + Hex(6).ToUpper();
                case 2: return "[FAULT] " + s.Name + " FAULTED " + Faults[rnd.Next(Faults.Length)];
                case 3: return "[AMPECO] SESSION " + rnd.Next(100000, 999999) + " STARTED " + s.Name + " CONNECTOR " + rnd.Next(1, 3) + " " + Connectors[rnd.Next(Connectors.Length)];
                default: return "[OCPP] <- StatusNotification " + s.Name + " Available";
            }
        }

        // What the Machine says about a charge point that just changed state.
        string MachineLine(Subject s)
        {
            switch (s.Cat)
            {
                case 1: return "[MACHINE] " + s.Name + " FLAGGED RELEVANT. " + new[] { "RESERVATION PATTERN UNUSUAL", "PREDICTED FAULT WITHIN 48H", "UNUSUAL CONSUMPTION" }[rnd.Next(3)];
                case 2: return "[MACHINE] " + s.Name + " ASSESSED THREAT. " + new[] { "SUSPECTED TOKEN CLONING", "TAMPER SWITCH TRIGGERED", "FRAUDULENT SESSION PATTERN" }[rnd.Next(3)];
                case 3: return "[MACHINE] " + s.Name + " CLASSIFIED ASSET. SESSION IN PROGRESS";
                default: return "[MACHINE] " + s.Name + " DOWNGRADED. IRRELEVANT";
            }
        }

        string NewLine()
        {
            string cp = RandCp();
            switch (rnd.Next(32))
            {
                case 26: return "[MACHINE] ANALYZING " + (subjects.Count > 0 ? subjects.FindAll(delegate (Subject s) { return s.Kind == 0; }).Count : rnd.Next(1200, 1500)) + " CHARGE POINTS IN VIEW";
                case 27: return "[MACHINE] NUMBER RECEIVED " + rnd.Next(100, 999) + "-" + rnd.Next(10, 99) + "-" + rnd.Next(1000, 9999);
                case 28: return "[MACHINE] CROSS-REFERENCING " + new[] { "RFID TOKENS", "DRIVER ACCOUNTS", "PAYMENT RECORDS", "ROAMING PARTNERS", "VEHICLE TELEMETRY", "SESSION HISTORY" }[rnd.Next(6)];
                case 29: return "[MACHINE] DRIVER " + Hex(4).ToUpper() + " CLASSIFIED " + ClassNames[PickCategory()];
                case 30: return "[MACHINE] SURVEILLANCE NODES ONLINE: " + rnd.Next(41000, 49999);
                case 31: return "[MACHINE] " + cp + " PATTERN MATCH " + rnd.Next(88, 99) + "." + rnd.Next(0, 9) + "%";
                case 0: return "root@csms-" + rnd.Next(1, 9).ToString("00") + ":~# ocpp-cli reset --cp " + cp + " --type soft";
                case 1: return "root@csms-" + rnd.Next(1, 9).ToString("00") + ":~# csms-ctl firmware push --fleet ac-22kw";
                case 2: return "root@gw-" + rnd.Next(1, 40).ToString("00") + ":~# tail -f /var/log/ocpp.log";
                case 3: return "root@csms-01:~# csms-ctl loadbalance --site " + Cities[rnd.Next(Cities.Length)] + " --limit " + rnd.Next(2, 9) * 100 + "A";
                case 4: return "root@erp-01:~# odoo-bin shell -d prod --no-http";
                case 5: return "root@bill-01:~# cb subscriptions list --status active";
                case 6: return "[OCPP] <- BootNotification " + cp;
                case 7: return "[OCPP] <- Heartbeat " + cp;
                case 8: return "[OCPP] -> StartTransaction accepted idTag RFID-" + Hex(6).ToUpper();
                case 9: return "[OCPP] <- MeterValues " + cp + " " + rnd.Next(7, 350) + " kW";
                case 10: return "[OCPP] <- StopTransaction " + cp + " " + Kwh() + " kWh";
                case 11: return "[AMPECO] SESSION " + rnd.Next(100000, 999999) + " STOPPED " + Kwh() + " KWH DELIVERED";
                case 12: return "[AMPECO] FIRMWARE 2." + rnd.Next(1, 9) + "." + rnd.Next(0, 9) + " INSTALLED ON " + cp;
                case 13: return "[AMPECO] LOAD BALANCING: SITE " + Cities[rnd.Next(Cities.Length)] + " LIMITED TO " + rnd.Next(2, 9) * 100 + "A";
                case 14: return "[CHARGEBEE] USAGE " + Kwh() + " KWH POSTED TO sub_" + Hex(8);
                case 15: return "[CHARGEBEE] INVOICE " + InvoiceNo() + " GENERATED CHF " + Chf(rnd.Next(300, 9000) / 100.0);
                case 16: return "[CHARGEBEE] PAYMENT COLLECTED CHF " + Chf(rnd.Next(300, 9000) / 100.0);
                case 17: return "[CHARGEBEE] WEBHOOK subscription_renewed 200 OK";
                case 18: return "[ODOO] account.move " + InvoiceNo() + " POSTED";
                case 19: return "[ODOO] PARTNER SYNCED FROM cus_" + Hex(8);
                case 20: return "[ODOO] PAYMENT RECONCILED " + InvoiceNo();
                case 21: return "[OCPI] CDR FROM " + Partners[rnd.Next(Partners.Length)] + " " + Kwh() + " KWH";
                case 22: return "[WARN] " + cp + " CONNECTOR 2 " + Faults[rnd.Next(Faults.Length)] + ", RETRYING";
                case 23: return "[WARN] " + cp + " OFFLINE, LAST HEARTBEAT " + rnd.Next(2, 9) + " MIN AGO";
                case 24: return "0x" + Hex(8) + "  " + Hex(2) + " " + Hex(2) + " " + Hex(2) + " " + Hex(2) + " " + Hex(2) + " " + Hex(2) + " " + Hex(2) + " " + Hex(2);
                default: return "[ OK ] " + new[] { "TLS HANDSHAKE", "WEBSOCKET OPEN", "TARIFF peak-2026 APPLIED", "ROAMING TOKEN VERIFIED", "CERTIFICATE PINNED" }[rnd.Next(5)] + " " + cp;
            }
        }

        static Color LineColor(string line)
        {
            if (line.StartsWith("[AMPECO]")) return AmpecoColor;
            if (line.StartsWith("[CHARGEBEE]")) return ChargebeeColor;
            if (line.StartsWith("[ODOO]")) return OdooColor;
            if (line.StartsWith("[FAULT]")) return CatColors[2];
            if (line.StartsWith("[WARN]")) return Color.FromArgb(255, 200, 70);
            if (line.StartsWith("[OCPP]") || line.StartsWith("[OCPI]") || line.StartsWith("[MACHINE]")) return Pale;
            if (line.StartsWith("root@")) return Color.FromArgb(210, 255, 220);
            return Green;
        }

        void Corner(Graphics g, Pen p, float x, float y, float dx, float dy, float len)
        {
            g.DrawLine(p, x, y, x + dx * len, y);
            g.DrawLine(p, x, y, x, y + dy * len);
        }

        // ---------------------------------------------------------------- charging network graph

        void StepNetwork()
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
                float rest = (a.Kind == 0 || b.Kind == 0) ? L * 0.6f : L * 1.5f; // plugs sit close to their site
                float dx = b.X - a.X, dy = b.Y - a.Y;
                float d = (float)Math.Sqrt(dx * dx + dy * dy) + 0.5f;
                float f = (d - rest) * 0.5f;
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
                if (s.Flash > 0) s.Flash--;
                if (s.Kind == 0 && --s.Timer <= 0)
                {
                    int old = s.Cat;
                    s.Cat = PickCategory();
                    s.Timer = rnd.Next(300, 900);
                    if (s.Cat != old) { s.Flash = 26; lines.Add(StatusLine(s)); lines.Add(MachineLine(s)); }
                }
            }
            StepTrace();
        }

        // Every few seconds a charging session is followed from the plug, through the site and
        // Ampeco, to Chargebee for rating and into Odoo as an invoice.
        void StepTrace()
        {
            if (trace == null)
            {
                if (DateTime.UtcNow < nextTrace) return;
                List<int> pool = new List<int>();
                for (int i = 0; i < subjects.Count; i++) if (subjects[i].Kind == 0 && subjects[i].Cat == 3) pool.Add(i);
                if (pool.Count == 0) for (int i = 0; i < subjects.Count; i++) if (subjects[i].Kind == 0 && subjects[i].Cat != 2) pool.Add(i);
                if (pool.Count == 0) { nextTrace = DateTime.UtcNow.AddSeconds(2); return; }
                int start = pool[rnd.Next(pool.Count)];
                List<int> path = new List<int>();
                path.Add(start);
                int cur = start;
                while (cur != 0 && path.Count < 6)
                {
                    int next = -1;
                    foreach (int v in subjects[cur].Links) if (subjects[v].Kind == 1 || v == 0) { next = v; break; }
                    if (next < 0) break;
                    path.Add(next); cur = next;
                }
                if (cur != 0) { nextTrace = DateTime.UtcNow.AddSeconds(2); return; }
                path.Add(1); path.Add(2);
                trace = path;
                traceT = 0f;
                subjects[start].Cat = 3;
                lines.Add("[AMPECO] SESSION " + rnd.Next(100000, 999999) + " STARTED " + subjects[start].Name + " CONNECTOR " + rnd.Next(1, 3) + " " + Connectors[rnd.Next(Connectors.Length)]);
                return;
            }
            traceT += 0.05f;
            if (traceT >= trace.Count - 1)
            {
                Subject cp = subjects[trace[0]];
                double kwh = rnd.Next(80, 650) / 10.0;
                lines.Add("[AMPECO] SESSION STOPPED " + cp.Name + " " + kwh.ToString("0.0") + " KWH DELIVERED");
                lines.Add("[CHARGEBEE] USAGE " + kwh.ToString("0.0") + " KWH RATED CHF " + Chf(kwh * 0.43));
                lines.Add("[ODOO] account.move " + InvoiceNo() + " POSTED");
                lines.Add("[MACHINE] " + cp.Name + " SESSION FILED. IRRELEVANT");
                cp.Cat = 0; cp.Flash = 30; cp.Timer = rnd.Next(400, 900);
                subjects[1].Flash = 30; subjects[2].Flash = 30;
                trace = null;
                nextTrace = DateTime.UtcNow.AddMilliseconds(rnd.Next(3500, 7000));
            }
        }

        void DrawNetwork(Graphics g)
        {
            float dim = role == 0 ? 0.6f : 1f; // behind the centre message on the main display
            foreach (int[] e in edges)
            {
                Subject a = subjects[e[0]], b = subjects[e[1]];
                Color c; int alpha;
                if (a.Kind == 2 && b.Kind == 2) { c = Pale; alpha = 150; }
                else if (a.Kind == 2 || b.Kind == 2) { c = AmpecoColor; alpha = 110; }
                else
                {
                    Subject cp = a.Kind == 0 ? a : b;
                    c = cp.Cat == 0 ? Pale : CatColors[cp.Cat];
                    alpha = cp.Cat == 0 ? 50 : 120;
                }
                linePen.Color = Color.FromArgb((int)(alpha * dim), c);
                g.DrawLine(linePen, a.X, a.Y, b.X, b.Y);
            }
            if (trace != null)
            {
                using (Pen p = new Pen(Color.FromArgb(235, 255, 255, 255), 3f))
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
                bool hub = s.Kind != 0;
                Color c = s.Kind == 0 ? CatColors[s.Cat] : s.Brand;
                float r = s.Kind == 2 ? 12f : s.Kind == 1 ? 7f : 4.5f;
                if (s.Kind == 2 || (s.Kind == 0 && s.Cat > 0))
                {
                    double pulse = 0.5 + 0.5 * Math.Sin(frames * (s.Cat == 2 ? 0.30 : 0.12) + s.Id);
                    float hr = r + 5f + (float)pulse * 5f;
                    using (Pen ring = new Pen(Color.FromArgb((int)((60 + 100 * pulse) * dim), c), 1.5f))
                        g.DrawEllipse(ring, s.X - hr, s.Y - hr, hr * 2f, hr * 2f);
                }
                if (s.Flash > 0)
                {
                    float fr = 10f + (30 - Math.Min(30, s.Flash)) * 1.8f;
                    using (Pen ring = new Pen(Color.FromArgb(Math.Min(255, s.Flash * 9), Color.White), 2f))
                        g.DrawEllipse(ring, s.X - fr, s.Y - fr, fr * 2f, fr * 2f);
                }
                using (SolidBrush b = new SolidBrush(Color.FromArgb(hub || s.Cat > 0 ? 245 : (int)(240 * dim), c)))
                {
                    if (s.Kind == 1) g.FillRectangle(b, s.X - r, s.Y - r, r * 2f, r * 2f);
                    else g.FillEllipse(b, s.X - r, s.Y - r, r * 2f, r * 2f);
                    string label = null;
                    if (s.Kind != 0) label = s.Name;
                    else if (role == 1 || s.Cat == 2 || s.Cat == 3) label = s.Name + (s.Cat > 0 ? "  " + CatNames[s.Cat] : "");
                    if (label != null)
                    {
                        SizeF ls = g.MeasureString(label, tiny);
                        using (SolidBrush strip = new SolidBrush(Color.FromArgb(150, 0, 0, 0)))
                            g.FillRectangle(strip, s.X + r + 3f, s.Y - 8f, ls.Width - 2f, 15f);
                        g.DrawString(label, tiny, b, s.X + r + 4f, s.Y - 8f);
                    }
                }
            }
        }

        // ---------------------------------------------------------------- OCPP backend display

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
            int faulted = nodes.FindAll(delegate (Node n) { return n.Hot > 0; }).Count;
            using (SolidBrush hb = new SolidBrush(AmpecoColor))
                g.DrawString("OCPP BACKEND  //  " + nodes.Count + " CHARGE POINTS CONNECTED  //  " + faulted + " FAULTED", tiny, hb, Width * 0.5f, 100f);
            for (int i = 0; i < nodes.Count; i++)
                for (int j = i + 1; j < nodes.Count; j++)
                {
                    float dx = nodes[i].X - nodes[j].X, dy = nodes[i].Y - nodes[j].Y;
                    float d = (float)Math.Sqrt(dx * dx + dy * dy);
                    if (d > 190f) continue;
                    bool hot = nodes[i].Hot > 0 || nodes[j].Hot > 0;
                    linePen.Color = hot ? Color.FromArgb((int)(150 * (1 - d / 190f)) + 40, CatColors[2]) : Color.FromArgb((int)(130 * (1 - d / 190f)), AmpecoColor);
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
                    using (SolidBrush b = new SolidBrush(c)) g.DrawString(n.Name + " FAULT", tiny, b, n.X + 8f, n.Y - 18f);
                }
            }
        }

        // ---------------------------------------------------------------- charge point list

        void DrawCpList(Graphics g)
        {
            int rowH = 22, pad = 14;
            List<Subject> ordered = subjects.FindAll(delegate (Subject s) { return s.Kind == 0; });
            ordered.Sort(delegate (Subject a, Subject b)
            {
                int ra = a.Cat == 2 ? 0 : a.Cat == 3 ? 1 : a.Cat == 1 ? 2 : 3, rb = b.Cat == 2 ? 0 : b.Cat == 3 ? 1 : b.Cat == 1 ? 2 : 3;
                return ra != rb ? ra.CompareTo(rb) : a.Id.CompareTo(b.Id);
            });
            int rows = Math.Min(ordered.Count, Math.Max(3, (Height - 200) / rowH));
            Rectangle box = new Rectangle(36, 36, 420, rows * rowH + pad * 2 + 24);
            g.FillRectangle(panel, box);
            g.DrawRectangle(border, box);
            using (SolidBrush hb = new SolidBrush(Green))
                g.DrawString("THE MACHINE  //  CHARGING NETWORK  //  " + ordered.Count + " CHARGE POINTS  //  " + (subjects.Count - ordered.Count - 3) + " SITES", tiny, hb, box.X + pad, box.Y + 8);
            for (int i = 0; i < rows; i++)
            {
                Subject s = ordered[i];
                Color c = CatColors[s.Cat];
                float yy = box.Y + 26 + pad + i * rowH;
                using (SolidBrush b = new SolidBrush(c))
                {
                    g.FillRectangle(b, box.X + pad, yy + 4f, 8f, 8f);
                    g.DrawString(s.Name, term, b, box.X + pad + 18f, yy);
                    g.DrawString(CatNames[s.Cat], term, b, box.X + pad + 120f, yy);
                    g.DrawString(ClassNames[s.Cat], term, b, box.X + pad + 235f, yy);
                }
            }
        }

        // ---------------------------------------------------------------- live session display

        void NewSession()
        {
            int[] kws = { 22, 50, 150, 350 };
            sCp = "CP-" + rnd.Next(1000, 9999);
            sKw = kws[rnd.Next(kws.Length)];
            sConn = rnd.Next(1, 3);
            sType = sKw >= 50 ? (rnd.Next(4) == 0 ? "CHADEMO" : "CCS") : "TYPE 2";
            sId = rnd.Next(100000, 999999);
            sDriver = rnd.Next(100, 999) + "-" + rnd.Next(10, 99) + "-" + rnd.Next(1000, 9999);
            sClass = PickCategory();
            energy = 0; soc = 8 + rnd.NextDouble() * 30; sDone = false; sHold = 0;
            for (int i = 0; i < prog.Length; i++) prog[i] = 0;
        }

        // The session runs sped up: charge to 80%, then Ampeco syncs it, Chargebee rates it,
        // Odoo posts the invoice and the roaming record goes out.
        void StepSession()
        {
            if (sCp == null) NewSession();
            if (!sDone)
            {
                power = sKw * Math.Max(0.12, 1.0 - soc / 115.0);
                double delta = power * 0.04 / 3600.0 * (13500.0 / sKw);
                energy += delta;
                soc += delta / 70.0 * 100.0;
                prog[0] = soc;
                prog[1] = 100.0 * power / sKw;
                if (soc >= 80)
                {
                    sDone = true;
                    cost = energy * 0.43;
                    sInv = InvoiceNo();
                    power = 0;
                    prog[1] = 0;
                }
            }
            else
            {
                for (int i = 2; i < 6; i++) if (i == 2 || prog[i - 1] >= 100) prog[i] = Math.Min(100, prog[i] + 3.0);
                if (prog[5] >= 100)
                {
                    if (sHold == 0) sHold = Environment.TickCount + 3500;
                    else if (Environment.TickCount > sHold) NewSession();
                }
            }
        }

        void DrawSession(Graphics g)
        {
            if (sCp == null) return;
            using (Font huge = new Font("Consolas", 92f, FontStyle.Bold, GraphicsUnit.Pixel))
            {
                string energyText = energy.ToString("0.00") + " kWh";
                SizeF ns = g.MeasureString(energyText, huge);
                float w = Math.Max(ns.Width, 700f) + 90f;
                float h = ns.Height + 154f + prog.Length * 24f + 20f;
                RectangleF cb = new RectangleF((Width - w) / 2f, (Height - h) / 2f, w, h);
                g.FillRectangle(panel, cb);
                g.DrawRectangle(border, cb.X, cb.Y, cb.Width, cb.Height);
                using (SolidBrush lo = new SolidBrush(Green))
                using (SolidBrush pale = new SolidBrush(Pale))
                using (SolidBrush status = new SolidBrush(sDone ? Green : CatColors[3]))
                {
                    g.DrawString("CHARGING SESSION " + sId + "  " + sCp + "  CONNECTOR " + sConn + "  " + sType + "  " + sKw + " KW", mid, lo, cb.X + 40f, cb.Y + 22f);
                    g.DrawString(energyText, huge, pale, cb.X + 40f, cb.Y + 52f);
                    string st = sDone ? "STATUS  SESSION COMPLETE  CHF " + Chf(cost) : "STATUS  CHARGING  " + ((int)power) + " KW  SOC " + ((int)soc) + "%";
                    g.DrawString(st, mid, status, cb.X + 40f, cb.Y + 60f + ns.Height);
                    using (SolidBrush verdict = new SolidBrush(sDone ? CatColors[sClass] : Pale))
                        g.DrawString("THE MACHINE  DRIVER " + sDriver + "  " + (sDone ? "CLASSIFIED " + ClassNames[sClass] : "ANALYZING"), small, verdict, cb.X + 40f, cb.Y + 92f + ns.Height);
                    for (int i = 0; i < prog.Length; i++)
                    {
                        float yy = cb.Y + 130f + ns.Height + i * 24f;
                        Color pc = PipelineColors[i];
                        using (SolidBrush name = new SolidBrush(pc))
                        {
                            g.DrawString(PipelineNames[i], small, name, cb.X + 40f, yy);
                            RectangleF bar = new RectangleF(cb.X + 290f, yy + 3f, cb.Width - 290f - 160f, 10f);
                            g.DrawRectangle(border, bar.X, bar.Y, bar.Width, bar.Height);
                            g.FillRectangle(name, bar.X + 1f, bar.Y + 1f, (float)(bar.Width - 2f) * (float)(Math.Min(100, prog[i]) / 100.0), bar.Height - 1f);
                            string right;
                            if (i == 0) right = ((int)soc) + "%";
                            else if (i == 1) right = ((int)power) + " KW";
                            else if (prog[i] >= 100) right = i == 4 ? sInv : "DONE";
                            else right = sDone ? ((int)prog[i]) + "%" : "WAITING";
                            g.DrawString(right, small, pale, bar.Right + 12f, yy);
                        }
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
            if (role == 0 || role == 1) DrawNetwork(g);
            if (role == 2) DrawNodes(g);
            g.SmoothingMode = SmoothingMode.Default;
            if (role == 0) { DrawLog(g, false); DrawCentre(g); }
            else if (role == 1) DrawCpList(g);
            else if (role == 2) DrawLog(g, true);
            else DrawSession(g);
            DrawHud(g);
            if (role != 0) DrawBanner(g);
            if (role == 1 || role == 2) g.DrawImageUnscaled(overlay, 0, 0);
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
                g.DrawString("THE MACHINE  //  CPMS LIVE OPERATIONS FEED", tiny, hb, box.X + pad, box.Y + 8);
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
            int online = subjects.Count > 0 ? subjects.FindAll(delegate (Subject s) { return s.Kind == 0 && s.Cat != 2; }).Count : 1200 + (Environment.TickCount / 3000) % 300;
            string c = "CHARGE POINTS ONLINE " + online;
            SizeF sb = g.MeasureString(b, mid), sc = g.MeasureString(c, small), sa = g.MeasureString(a, mid);
            float right = Width - 40f;
            using (SolidBrush strip = new SolidBrush(Color.FromArgb(150, 0, 0, 0)))
                g.FillRectangle(strip, right - sb.Width - sa.Width - 110f, 30f, sb.Width + sa.Width + 120f, sb.Height + sc.Height + 12f);
            g.DrawString(b, mid, textBrush, right - sb.Width, 36f);
            g.DrawString(c, small, textBrush, right - sc.Width, 36f + sb.Height);
            g.DrawString(a, mid, textBrush, right - sb.Width - sa.Width - 100f, 36f);
            if ((Environment.TickCount / 600) % 2 == 0)
                using (SolidBrush dot = new SolidBrush(CatColors[2]))
                    g.FillEllipse(dot, right - sb.Width - 66f, 42f, 12f, 12f);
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
            using (SolidBrush accent = new SolidBrush(AmpecoColor))
            {
                g.DrawString(title, big, hi, (Width - ts.Width) / 2f, cb.Y + 20f);
                g.DrawString(sub, mid, lo, (Width - ss.Width) / 2f, cb.Y + 30f + ts.Height);
                g.DrawString(clock, mid, lo, (Width - cs.Width) / 2f, cb.Y + 40f + ts.Height + ss.Height);
                g.DrawString(quote, small, accent, (Width - qs.Width) / 2f, cb.Y + 52f + ts.Height + ss.Height + cs.Height);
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
