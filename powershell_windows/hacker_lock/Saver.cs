// The screensaver window: one per display. Each runs its own scene director, drawing every frame
// into an off-screen picture so glitches can tear it on the way to the screen.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace Lock
{
    class Subject
    {
        public float X, Y, VX, VY;
        public int Id, Cat, Flash, Timer, Kind, Site; // Kind: 0 leaf (number / charge point), 1 site, 2 system
        public string Name;
        public Color Brand;
        public float BX, BY, Ra, Rb, Sp, Ph; // map position and orbit (Charge Lock)
        public List<int> Links = new List<int>();
    }

    class Node
    {
        public float X, Y, VX, VY;
        public int Hot;
        public string Name;
    }

    class Trace
    {
        public List<int> Path;
        public float T, Speed;
        public Color C;
    }

    class SaverForm : Form
    {
        public const int MAIN = 0, GRAPH = 1, BACKEND = 2, CARD = 3, RADAR = 4, SCOPE = 5, HEX = 6, TERM = 7, SceneCount = 8;
        // Each display always shows the same kind of scene: screen 1 is the main scene, screen 2 the graph,
        // screen 3 the radar, and so on. What happens inside a scene is random; which scene it is is not.
        static int FixedScene(int display)
        {
            int[] order = { MAIN, GRAPH, RADAR, BACKEND, SCOPE, HEX, TERM, CARD };
            return order[display % order.Length];
        }

        const int CellW = 14;
        const int CellH = 18;
        const string Katakana = "ｱｲｳｴｵｶｷｸｹｺｻｼｽｾｿﾀﾁﾂﾃﾄﾅﾆﾇﾈﾉﾊﾋﾌﾍﾎﾏﾐﾑﾒﾓﾔﾕﾖﾗﾘﾙﾚﾛﾜﾝ0123456789:.=*+-<>";
        static readonly string[] PoiBars = { "DMV RECORDS", "PHONE RECORDS", "TRANSIT CARDS", "CCTV ARCHIVE", "FINANCIAL RECORDS", "SATELLITE IMAGERY" };
        static readonly string[] EvBars = { "BATTERY (SOC)", "POWER (KW)", "AMPECO SESSION SYNC", "CHARGEBEE USAGE RATING", "ODOO INVOICE POSTED", "OCPI ROAMING CDR" };
        static readonly string[] Connectors = { "CCS", "CHADEMO", "TYPE 2" };

        readonly Theme theme;
        readonly bool test;
        readonly string shotPath;
        readonly int index, forced;
        readonly Random rnd = new Random(Guid.NewGuid().GetHashCode());
        readonly DateTime started = DateTime.UtcNow;
        bool shotDone;

        Bitmap frame, buf, gridT, gridO, overlay;
        Graphics gf, bg;
        Look look;
        Font rainFont;
        readonly Glitch glitch = new Glitch();
        readonly AlertFx alert = new AlertFx();
        SolidBrush fade, trailB, headB, textBrush;
        Pen linePen;
        int cols;
        int[] ry;
        float[] rspeed, rtick;
        char[] rlast;
        bool rainRed;

        int scene, cam, frames;
        DateTime fadeStart, nextAlert, nextLine = DateTime.UtcNow;
        Point? startMouse;
        System.Windows.Forms.Timer timer;
        readonly List<string> lines = new List<string>();

        // graph scenes
        readonly List<Subject> subjects = new List<Subject>();
        readonly List<int[]> edges = new List<int[]>();
        readonly List<Trace> traces = new List<Trace>();
        DateTime nextTrace, nextMutate;
        float gx0, gx1;
        bool panelRight;
        int logCorner, maxTraces;
        double ph1, ph2, ph3;

        // backend scene
        readonly List<Node> nodes = new List<Node>();
        float nx0, nx1;

        // card scene
        string numberText = "", sCp = "", sType = "", sInv = "", sDriver = "";
        int numberUntil, numberCat, sKw, sConn, sId, sHold, sClass;
        double energy, soc, power, cost;
        bool sDone;
        readonly double[] prog = new double[6];
        readonly string[] results = new string[6];

        RadarScene radar;
        ScopeScene scope;
        HexWall hex;
        TypeTerm term;
        JobBoard jobs;

        public SaverForm(Rectangle bounds, bool test, string shotPath, int index, int forcedScene, Theme theme)
        {
            this.theme = theme;
            this.index = index;
            this.forced = forcedScene;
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
            Init(true);
        }

        // Everything the saver needs before its first frame. Headless (live = false) builds the same
        // state without a window, timer or cursor change, for drawing test pictures.
        void Init(bool live)
        {
            Stage = "init";
            int w = Math.Max(1, Width), h = Math.Max(1, Height);
            frame = new Bitmap(w, h);
            gf = Graphics.FromImage(frame);
            buf = new Bitmap(w, h);
            bg = Graphics.FromImage(buf);
            bg.Clear(Color.Black);
            bg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            look = new Look();
            rainFont = new Font("MS Gothic", 16f, FontStyle.Bold, GraphicsUnit.Pixel);
            fade = new SolidBrush(Color.FromArgb(30, 0, 0, 0));
            trailB = new SolidBrush(Color.FromArgb(0, 175, 65));
            headB = new SolidBrush(Color.FromArgb(210, 255, 220));
            textBrush = new SolidBrush(Theme.Pale);
            linePen = new Pen(Theme.Pale, 1f);
            BuildBackdrops();

            cols = w / CellW + 1;
            ry = new int[cols]; rspeed = new float[cols]; rtick = new float[cols]; rlast = new char[cols];
            for (int i = 0; i < cols; i++) { ry[i] = -CellH * rnd.Next(1, 60); rspeed[i] = rnd.Next(1, 4); rlast[i] = ' '; }
            for (int i = 0; i < 9; i++) lines.Add(theme.Line(rnd));

            Stage = "enter scene";
            jobs = new JobBoard(theme, rnd);
            EnterScene(forced >= 0 ? forced : FixedScene(index), true);
            nextAlert = DateTime.UtcNow.AddSeconds(rnd.Next(120, 240)); // the first one is a couple of minutes in

            if (!live) return;
            timer = new System.Windows.Forms.Timer();
            timer.Interval = 40;
            timer.Tick += delegate
            {
                try { Advance(); Invalidate(); }
                catch (Exception ex) { Program.Fail(ex); }
            };
            timer.Start();
            Activate();
            Cursor.Hide();
        }

        // Test picture with no window: run the scene for a few seconds of simulated frames, then save one
        // frame to a file. Nothing is ever shown on screen, so it cannot interrupt anyone.
        public static volatile string Stage = "start";

        public void RenderPicture(string path, int seconds)
        {
            // Safety net for testing: if anything spins, say where and quit instead of hanging.
            System.Threading.Thread dog = new System.Threading.Thread(delegate ()
            {
                System.Threading.Thread.Sleep((seconds + 8) * 1000);
                System.IO.File.WriteAllText(path + ".stuck.txt", Stage);
                Environment.Exit(3);
            });
            dog.IsBackground = true;
            dog.Start();
            Init(false);
            DateTime end = DateTime.UtcNow.AddSeconds(seconds);
            while (DateTime.UtcNow < end) { Advance(); System.Threading.Thread.Sleep(20); }
            Stage = "draw";
            DrawScene(gf);
            alert.Draw(gf, Width, Height, look);
            Stage = "save";
            frame.Save(path, System.Drawing.Imaging.ImageFormat.Png);
        }

        // Static layers: a grid (clear and dark versions) and scanlines plus a vignette.
        void BuildBackdrops()
        {
            int w = Math.Max(1, Width), h = Math.Max(1, Height);
            gridT = new Bitmap(w, h);
            gridO = new Bitmap(w, h);
            foreach (Bitmap b in new[] { gridT, gridO })
                using (Graphics g = Graphics.FromImage(b))
                {
                    g.Clear(b == gridT ? Color.Transparent : Color.FromArgb(5, 8, 7));
                    using (Pen fine = new Pen(Color.FromArgb(16, 120, 255, 170), 1f))
                    using (Pen coarse = new Pen(Color.FromArgb(30, 120, 255, 170), 1f))
                    {
                        for (int x = 0; x < w; x += 64) g.DrawLine((x % 256 == 0) ? coarse : fine, x, 0, x, h);
                        for (int yy = 0; yy < h; yy += 64) g.DrawLine((yy % 256 == 0) ? coarse : fine, 0, yy, w, yy);
                    }
                }
            overlay = new Bitmap(w, h);
            using (Graphics g = Graphics.FromImage(overlay))
            {
                using (Pen scan = new Pen(Color.FromArgb(34, 0, 0, 0), 1f))
                    for (int yy = 0; yy < h; yy += 3) g.DrawLine(scan, 0, yy, w, yy);
                using (GraphicsPath path = new GraphicsPath())
                {
                    path.AddEllipse(-w * 0.25f, -h * 0.25f, w * 1.5f, h * 1.5f);
                    using (PathGradientBrush v = new PathGradientBrush(path))
                    {
                        v.CenterColor = Color.FromArgb(0, 0, 0, 0);
                        v.SurroundColors = new Color[] { Color.FromArgb(150, 0, 0, 0) };
                        v.FocusScales = new PointF(0.6f, 0.6f);
                        g.FillRectangle(v, 0, 0, w, h);
                    }
                }
            }
        }

        // ------------------------------------------------------------------ the scene director

        void EnterScene(int s, bool first)
        {
            scene = s;
            DateTime now = DateTime.UtcNow;
            cam = index + 1; // each display keeps its own camera number
            panelRight = rnd.Next(2) == 0;
            logCorner = rnd.Next(3);
            if (s == RADAR) logCorner = 1;
            ph1 = rnd.NextDouble() * 6.28; ph2 = rnd.NextDouble() * 6.28; ph3 = rnd.NextDouble() * 6.28;
            int w = Width, h = Height;
            traces.Clear();
            nextTrace = now.AddSeconds(1);
            nextMutate = now.AddSeconds(rnd.Next(2, 5));
            switch (s)
            {
                case MAIN: gx0 = 70; gx1 = w - 70; maxTraces = rnd.Next(1, 3); BuildGraph(true); break;
                case GRAPH:
                    if (panelRight) { gx0 = 70; gx1 = w - 500; } else { gx0 = 500; gx1 = w - 70; }
                    maxTraces = rnd.Next(2, 4); BuildGraph(false); break;
                case BACKEND: BuildNodes(); break;
                case CARD: NewCard(); break;
                case RADAR: radar = new RadarScene(theme, rnd, w, h); break;
                case SCOPE: scope = new ScopeScene(theme, rnd, w, h); break;
                case HEX: hex = new HexWall(theme, rnd, w, h); break;
                default: term = new TypeTerm(theme, rnd, w, h); break;
            }
            if (!first) glitch.Burst(450);
            fadeStart = now;
        }

        void Advance()
        {
            frames++;
            Stage = "advance";
            DateTime now = DateTime.UtcNow;
            double t = (now - started).TotalSeconds;

            Stage = "rain";
            if (scene == MAIN || scene == GRAPH || scene == CARD || scene == RADAR) StepRain(t);
            Stage = "scene step";
            switch (scene)
            {
                case MAIN: case GRAPH: StepNetwork(); break;
                case BACKEND: StepNodes(); break;
                case CARD: StepCard(); break;
                case RADAR: radar.Step(); if (radar.Message != null) { lines.Add(radar.Message); radar.Message = null; } break;
                case SCOPE: scope.Step(); break;
                case HEX: hex.Step(); break;
                default: term.Step(); break;
            }
            if (scene == MAIN || scene == BACKEND || scene == RADAR) jobs.Step(lines);
            if ((scene == MAIN || scene == BACKEND || scene == RADAR) && now >= nextLine)
            {
                lines.Add(theme.Line(rnd));
                nextLine = now.AddMilliseconds(scene == BACKEND ? rnd.Next(60, 260) : rnd.Next(150, 700));
            }
            Stage = "glitch";
            glitch.Update(Height);

            if (forced < 0 && now >= nextAlert && !alert.Active)
            {
                string text = theme.AlertText(rnd);
                alert.Start(text, rnd.Next(8000, 13000)); // long enough to read and watch it play out
                glitch.Burst(650);
                lines.Add(theme.Ev ? "[FAULT] " + text : "[THR] " + text);
                nextAlert = now.AddSeconds(rnd.Next(180, 480)); // then one every 3 to 8 minutes
            }
            bool wantRed = alert.Active;
            if (wantRed != rainRed)
            {
                rainRed = wantRed;
                trailB.Color = wantRed ? Color.FromArgb(190, 35, 35) : Color.FromArgb(0, 175, 65);
                headB.Color = wantRed ? Color.FromArgb(255, 200, 200) : Color.FromArgb(210, 255, 220);
            }

            if (shotPath != null && !shotDone && t > 6)
            {
                shotDone = true;
                using (Bitmap pic = new Bitmap(Width, Height))
                {
                    DrawToBitmap(pic, new Rectangle(0, 0, Width, Height)); // this window only, never the rest of the desktop
                    pic.Save(shotPath, System.Drawing.Imaging.ImageFormat.Png);
                }
            }
            if (test && t > 9) Quit();
        }

        // ------------------------------------------------------------------ rain

        void StepRain(double t)
        {
            // the whole shower speeds up and slows down, and now and then surges
            float rate = 1f + 0.7f * (float)Math.Sin(t * 0.45 + ph1) + (((int)(t / 17)) % 3 == 0 && (t % 17) < 2.5 ? 1.6f : 0f);
            bg.FillRectangle(fade, 0, 0, buf.Width, buf.Height);
            for (int i = 0; i < cols; i++)
            {
                rtick[i] += Math.Max(0.25f, rate);
                if (rtick[i] < rspeed[i]) continue;
                rtick[i] = 0;
                int x = i * CellW;
                if (ry[i] >= 0 && ry[i] < Height) bg.DrawString(rlast[i].ToString(), rainFont, trailB, x, ry[i]);
                ry[i] += CellH;
                if (ry[i] > Height + CellH * 4) { ry[i] = -CellH * rnd.Next(1, 30); rspeed[i] = rnd.Next(1, 4); }
                if (ry[i] >= 0)
                {
                    rlast[i] = Katakana[rnd.Next(Katakana.Length)];
                    bg.DrawString(rlast[i].ToString(), rainFont, headB, x, ry[i]);
                }
            }
        }

        // ------------------------------------------------------------------ the graph (relationship graph / charging network)

        void AddEdge(int a, int b)
        {
            if (a == b) return;
            foreach (int[] e in edges) if ((e[0] == a && e[1] == b) || (e[0] == b && e[1] == a)) return;
            edges.Add(new int[] { a, b });
            subjects[a].Links.Add(b);
            subjects[b].Links.Add(a);
        }

        bool IdTaken(int id) { foreach (Subject o in subjects) if (o.Kind == 0 && o.Id == id) return true; return false; }

        Subject NewLeaf(float x, float y)
        {
            Subject s = new Subject();
            do s.Id = rnd.Next(1000, 9999); while (IdTaken(s.Id));
            s.Kind = 0;
            s.Name = theme.Ev ? "CP-" + s.Id : s.Id.ToString();
            s.Cat = theme.PickClass(rnd);
            s.Timer = rnd.Next(200, 700);
            s.X = x; s.Y = y;
            return s;
        }

        Subject NewHub(int kind, string name, Color brand, float x, float y)
        {
            Subject s = new Subject();
            s.Kind = kind; s.Name = name; s.Brand = brand; s.X = x; s.Y = y; s.Timer = int.MaxValue;
            return s;
        }

        void BuildGraph(bool main)
        {
            subjects.Clear(); edges.Clear();
            float cx = (gx0 + gx1) / 2f, cy = Height / 2f;
            float rx = gx1 - gx0, ry2 = Height - 220;
            if (!theme.Ev)
            {
                int n = main ? rnd.Next(12, 22) : rnd.Next(26, 48);
                for (int i = 0; i < n; i++) subjects.Add(NewLeaf(gx0 + (float)rnd.NextDouble() * rx, 100 + (float)rnd.NextDouble() * ry2));
                // each person tied to the nearest earlier one (a connected web), plus a few long links
                for (int i = 1; i < n; i++)
                {
                    int best = 0; float bd = float.MaxValue;
                    for (int j = 0; j < i; j++)
                    {
                        float dx = subjects[i].X - subjects[j].X, dy = subjects[i].Y - subjects[j].Y, d = dx * dx + dy * dy;
                        if (d < bd) { bd = d; best = j; }
                    }
                    AddEdge(i, best);
                }
                for (int k = 0; k < n / 2; k++) AddEdge(rnd.Next(n), rnd.Next(n));
                return;
            }
            BuildEvMap(main);
        }

        // ---- Charge Lock: the graph laid out on a map of Switzerland ----
        readonly List<int[]> roads = new List<int[]>();
        float mapK, mapX0, mapY0;
        PointF[] mapOutline;
        readonly List<PointF[]> mapLakes = new List<PointF[]>();

        PointF Proj(double lon, double lat)
        {
            return new PointF(mapX0 + (float)((lon - Swiss.MinLon) * 0.684) * mapK, mapY0 + (float)(Swiss.MaxLat - lat) * mapK);
        }

        void NewOrbit(Subject s)
        {
            s.Ra = mapK * (0.035f + (float)rnd.NextDouble() * 0.055f);
            s.Rb = s.Ra * (0.55f + (float)rnd.NextDouble() * 0.4f);
            s.Sp = (0.004f + (float)rnd.NextDouble() * 0.012f) * (rnd.Next(2) == 0 ? 1 : -1);
            s.Ph = (float)(rnd.NextDouble() * 6.28);
        }

        void BuildEvMap(bool main)
        {
            float regionW = gx1 - gx0, regionH = Height - 215;
            double unitsW = (Swiss.MaxLon - Swiss.MinLon) * 0.684, unitsH = Swiss.MaxLat - Swiss.MinLat;
            mapK = (float)Math.Min(regionW / unitsW, regionH / unitsH) * 0.97f;
            mapX0 = gx0 + (regionW - (float)unitsW * mapK) / 2f;
            mapY0 = 108 + (regionH - (float)unitsH * mapK) / 2f;

            mapOutline = new PointF[Swiss.Outline.Length];
            for (int i = 0; i < mapOutline.Length; i++) mapOutline[i] = Proj(Swiss.Outline[i][0], Swiss.Outline[i][1]);
            mapLakes.Clear();
            foreach (double[][] lake in Swiss.Lakes)
            {
                PointF[] pts = new PointF[lake.Length];
                for (int i = 0; i < pts.Length; i++) pts[i] = Proj(lake[i][0], lake[i][1]);
                mapLakes.Add(pts);
            }

            // The three systems sit together off the map, in the empty corner over France: they live in the cloud, not in a city.
            float cx0 = gx0 + regionW * 0.08f, cy0 = 108 + regionH * 0.05f;
            subjects.Add(NewHub(2, "AMPECO CPMS", Theme.Ampeco, cx0 + 40, cy0 + 40));
            subjects.Add(NewHub(2, "CHARGEBEE BILLING", Theme.Chargebee, cx0 + 230, cy0 + 10));
            subjects.Add(NewHub(2, "ODOO ERP", Theme.Odoo, cx0 + 170, cy0 + 130));
            AddEdge(0, 1); AddEdge(0, 2); AddEdge(1, 2);
            foreach (Subject h in subjects) { h.BX = h.X; h.BY = h.Y; h.Ph = (float)(rnd.NextDouble() * 6.28); }

            int sites = main ? 8 : 16;
            for (int i = 0; i < sites; i++)
            {
                object[] c = Swiss.Cities[i];
                PointF pt = Proj((double)c[1], (double)c[2]);
                Subject site = NewHub(1, (string)c[0], Theme.Pale, pt.X, pt.Y);
                site.BX = pt.X; site.BY = pt.Y; site.Ph = (float)(rnd.NextDouble() * 6.28);
                subjects.Add(site);
                AddEdge(subjects.Count - 1, 0);
            }
            roads.Clear();
            foreach (string[] road in Swiss.Roads)
            {
                int a = -1, b = -1;
                for (int i = 3; i < subjects.Count; i++) { if (subjects[i].Name == road[0]) a = i; if (subjects[i].Name == road[1]) b = i; }
                if (a >= 0 && b >= 0) roads.Add(new int[] { a, b });
            }
            for (int i = 0; i < sites; i++)
            {
                int count = (int)Swiss.Cities[i][3];
                if (main) count = (count + 1) / 2;
                for (int k = 0; k < count; k++)
                {
                    Subject cp = NewLeaf(0, 0);
                    cp.Site = 3 + i;
                    NewOrbit(cp);
                    cp.X = subjects[cp.Site].BX + (float)Math.Cos(cp.Ph) * cp.Ra;
                    cp.Y = subjects[cp.Site].BY + (float)Math.Sin(cp.Ph) * cp.Rb;
                    subjects.Add(cp);
                    AddEdge(subjects.Count - 1, cp.Site);
                }
            }
        }

        // On the map nothing is pulled around: cities stay where they are and charge points circle their city.
        void StepMap()
        {
            double t = (DateTime.UtcNow - started).TotalSeconds;
            foreach (Subject s in subjects)
            {
                if (s.Kind == 0)
                {
                    Subject site = subjects[s.Site];
                    s.Ph += s.Sp;
                    s.X = site.BX + (float)Math.Cos(s.Ph) * s.Ra;
                    s.Y = site.BY + (float)Math.Sin(s.Ph) * s.Rb;
                }
                else
                {
                    s.X = s.BX + (float)Math.Sin(t * 0.4 + s.Ph) * 3f;
                    s.Y = s.BY + (float)Math.Cos(t * 0.35 + s.Ph) * 3f;
                }
                if (s.Flash > 0) s.Flash--;
                if (s.Kind == 0 && --s.Timer <= 0)
                {
                    int old = s.Cat;
                    s.Cat = theme.PickClass(rnd);
                    s.Timer = rnd.Next(300, 900);
                    if (s.Cat != old) { s.Flash = 26; lines.AddRange(theme.EventLines(rnd, s.Cat, s.Name)); }
                }
            }
            DateTime now = DateTime.UtcNow;
            if (now >= nextMutate) { Mutate(); nextMutate = now.AddMilliseconds(rnd.Next(1800, 5500)); }
            StepTraces(now);
        }

        void DrawMap(Graphics g, float dim)
        {
            using (SolidBrush land = new SolidBrush(Color.FromArgb((int)(34 * dim + 12), 20, 60, 70)))
                g.FillPolygon(land, mapOutline);
            using (SolidBrush water = new SolidBrush(Color.FromArgb(70, 4, 10, 20)))
            using (Pen shore = new Pen(Color.FromArgb(90, theme.Accent), 1f))
                foreach (PointF[] lake in mapLakes) { g.FillPolygon(water, lake); g.DrawPolygon(shore, lake); }
            using (Pen border = new Pen(Color.FromArgb((int)(150 * dim + 40), theme.Accent), 2f))
                g.DrawPolygon(border, mapOutline);
            using (Pen road = new Pen(Color.FromArgb((int)(70 * dim + 20), Theme.Pale), 1.5f))
                foreach (int[] r in roads) g.DrawLine(road, subjects[r[0]].X, subjects[r[0]].Y, subjects[r[1]].X, subjects[r[1]].Y);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(110, theme.Accent)))
                g.DrawString("SWITZERLAND", look.Tiny, b, mapX0 + 4, mapY0 + (float)(Swiss.MaxLat - Swiss.MinLat) * mapK - 18);
        }

        void StepNetwork()
        {
            int n = subjects.Count;
            if (n == 0) return;
            if (theme.Ev) { StepMap(); return; }
            float area = Math.Max(1f, (gx1 - gx0) * (Height - 190));
            float L = 0.42f * (float)Math.Sqrt(area / Math.Max(1, n)) * 1.25f;
            float cx = (gx0 + gx1) / 2f, cy = Height / 2f;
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
                float rest = (theme.Ev && (a.Kind == 0 || b.Kind == 0)) ? L * 0.6f : L * (theme.Ev ? 1.5f : 1f);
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
                s.VX = Math.Max(-2.4f, Math.Min(2.4f, (s.VX + fx[i] * 0.02f) * 0.9f));
                s.VY = Math.Max(-2.4f, Math.Min(2.4f, (s.VY + fy[i] * 0.02f) * 0.9f));
                s.X = Math.Max(gx0, Math.Min(gx1, s.X + s.VX));
                s.Y = Math.Max(90f, Math.Min(Height - 100f, s.Y + s.VY));
                if (s.Flash > 0) s.Flash--;
                if (s.Kind == 0 && --s.Timer <= 0)
                {
                    int old = s.Cat;
                    s.Cat = theme.PickClass(rnd);
                    s.Timer = rnd.Next(300, 900);
                    if (s.Cat != old) { s.Flash = 26; lines.AddRange(theme.EventLines(rnd, s.Cat, s.Name)); }
                }
            }
            DateTime now = DateTime.UtcNow;
            Stage = "mutate";
            if (now >= nextMutate) { Mutate(); nextMutate = now.AddMilliseconds(rnd.Next(1800, 5500)); }
            Stage = "traces";
            StepTraces(now);
        }

        // A leaf either disappears and a new one arrives, or moves to a different parent: the graph never stays the same.
        void Mutate()
        {
            List<int> leaves = new List<int>();
            for (int i = 0; i < subjects.Count; i++) if (subjects[i].Kind == 0 && subjects[i].Links.Count == 1) leaves.Add(i);
            if (leaves.Count == 0) return;
            int li = leaves[rnd.Next(leaves.Count)];
            Subject s = subjects[li];
            int parent = s.Links[0];
            if (rnd.Next(2) == 0)
            {
                int old = s.Id;
                s.Id = -1; // so the check below does not count this node against itself
                int cand;
                do cand = rnd.Next(1000, 9999); while (IdTaken(cand));
                s.Id = cand;
                s.Name = theme.Ev ? "CP-" + s.Id : s.Id.ToString();
                s.Cat = theme.PickClass(rnd);
                s.Timer = rnd.Next(300, 900);
                s.X = subjects[parent].X + ((float)rnd.NextDouble() - 0.5f) * 160f;
                s.Y = subjects[parent].Y + ((float)rnd.NextDouble() - 0.5f) * 160f;
                s.Flash = 30;
                if (theme.Ev) NewOrbit(s);
                lines.Add(theme.Ev ? "[OCPP] <- BootNotification " + s.Name : "[SYS] NUMBER RECEIVED " + s.Id + "  (REPLACES " + old + ")");
            }
            else
            {
                List<int> cands = new List<int>();
                for (int i = 0; i < subjects.Count; i++)
                    if (i != li && i != parent && (theme.Ev ? subjects[i].Kind == 1 : true)) cands.Add(i);
                if (cands.Count == 0) return;
                int np = cands[rnd.Next(cands.Count)];
                foreach (int[] e in edges)
                    if ((e[0] == li && e[1] == parent) || (e[1] == li && e[0] == parent)) { e[0] = li; e[1] = np; break; }
                subjects[parent].Links.Remove(li);
                s.Links[0] = np;
                subjects[np].Links.Add(li);
                s.Site = np;
                s.Flash = 20;
                lines.Add(theme.Ev ? "[AMPECO] " + s.Name + " MOVED TO SITE " + subjects[np].Name : "[NET] LINK " + s.Name + " TO " + subjects[np].Name + " ESTABLISHED");
            }
        }

        Color TraceColor()
        {
            int r = rnd.Next(4);
            return r == 0 ? theme.Accent : r == 1 ? theme.Accent2 : Color.White;
        }

        void StepTraces(DateTime now)
        {
            if (traces.Count < maxTraces && now >= nextTrace)
            {
                Trace t = theme.Ev ? StartTraceEv() : StartTracePoi();
                if (t != null) traces.Add(t);
                nextTrace = now.AddMilliseconds(rnd.Next(1200, 5000));
            }
            for (int i = traces.Count - 1; i >= 0; i--)
            {
                Trace t = traces[i];
                t.T += t.Speed;
                if (t.T >= t.Path.Count - 1) { FinishTrace(t); traces.RemoveAt(i); }
            }
        }

        Trace StartTracePoi()
        {
            int start = rnd.Next(subjects.Count);
            int[] prev = new int[subjects.Count], dist = new int[subjects.Count];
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
            if (far.Count == 0) return null;
            int target = far[rnd.Next(far.Count)];
            List<int> path = new List<int>();
            for (int v = target; v != -1; v = prev[v]) path.Add(v);
            path.Reverse();
            lines.Add("[NET] TRACING SUBJECT " + subjects[start].Name + " TO " + subjects[target].Name + " (" + (path.Count - 1) + " HOPS)");
            Trace t = new Trace(); t.Path = path; t.Speed = 0.03f + (float)rnd.NextDouble() * 0.05f; t.C = TraceColor();
            return t;
        }

        Trace StartTraceEv()
        {
            List<int> pool = new List<int>();
            for (int i = 0; i < subjects.Count; i++)
            {
                if (subjects[i].Kind != 0 || subjects[i].Cat == 2) continue;
                bool busy = false;
                foreach (Trace tr in traces) if (tr.Path[0] == i) busy = true;
                if (!busy && subjects[i].Cat == 3) pool.Add(i);
            }
            if (pool.Count == 0)
                for (int i = 0; i < subjects.Count; i++) if (subjects[i].Kind == 0 && subjects[i].Cat != 2) pool.Add(i);
            if (pool.Count == 0) return null;
            int start = pool[rnd.Next(pool.Count)];
            List<int> path = new List<int>();
            path.Add(start);
            int cur = start;
            while (cur != 0 && path.Count < 6)
            {
                int next = subjects[cur].Links.Contains(0) ? 0 : -1;
                if (next < 0) foreach (int v in subjects[cur].Links) if (subjects[v].Kind == 1) { next = v; break; }
                if (next < 0) break;
                path.Add(next); cur = next;
            }
            if (cur != 0) return null;
            path.Add(1); path.Add(2);
            subjects[start].Cat = 3;
            lines.Add("[AMPECO] SESSION " + rnd.Next(100000, 999999) + " STARTED " + subjects[start].Name + " CONNECTOR " + rnd.Next(1, 3) + " " + Connectors[rnd.Next(Connectors.Length)]);
            Trace t = new Trace(); t.Path = path; t.Speed = 0.035f + (float)rnd.NextDouble() * 0.04f; t.C = TraceColor();
            return t;
        }

        void FinishTrace(Trace t)
        {
            if (!theme.Ev)
            {
                Subject target = subjects[t.Path[t.Path.Count - 1]];
                int old = target.Cat;
                target.Cat = old == 0 ? 1 + rnd.Next(3) : theme.PickClass(rnd);
                target.Flash = 30; target.Timer = rnd.Next(400, 900);
                lines.AddRange(theme.EventLines(rnd, target.Cat, target.Name));
                return;
            }
            Subject cp = subjects[t.Path[0]];
            double kwh = rnd.Next(80, 650) / 10.0;
            lines.Add("[AMPECO] SESSION STOPPED " + cp.Name + " " + kwh.ToString("0.0") + " KWH DELIVERED");
            lines.Add("[CHARGEBEE] USAGE " + kwh.ToString("0.0") + " KWH RATED CHF " + (kwh * 0.43).ToString("0.00"));
            lines.Add("[ODOO] account.move INV/2026/" + rnd.Next(1000, 9999) + " POSTED");
            lines.Add("[MACHINE] " + cp.Name + " SESSION FILED. IRRELEVANT");
            cp.Cat = 0; cp.Flash = 30; cp.Timer = rnd.Next(400, 900);
            subjects[1].Flash = 30; subjects[2].Flash = 30;
        }

        void DrawNetwork(Graphics g, float dim)
        {
            if (subjects.Count == 0) return;
            double t = (DateTime.UtcNow - started).TotalSeconds;
            // the camera drifts slowly: a gentle zoom and pan
            float cx = (gx0 + gx1) / 2f, cy = Height / 2f;
            float zoom = 1f + 0.04f * (float)Math.Sin(t * 0.21 + ph1);
            GraphicsState state = g.Save();
            g.TranslateTransform(cx + (float)Math.Sin(t * 0.13 + ph2) * Width * 0.02f, cy + (float)Math.Cos(t * 0.11 + ph3) * Height * 0.018f);
            g.ScaleTransform(zoom, zoom);
            g.TranslateTransform(-cx, -cy);
            if (theme.Ev) DrawMap(g, dim);

            foreach (int[] e in edges)
            {
                Subject a = subjects[e[0]], b = subjects[e[1]];
                Color c; int alpha;
                if (a.Kind == 2 && b.Kind == 2) { c = Theme.Pale; alpha = 150; }
                else if (theme.Ev && (a.Kind == 2 || b.Kind == 2)) { c = theme.Accent; alpha = 55; }
                else
                {
                    int top = Math.Max(a.Kind == 0 ? a.Cat : 0, b.Kind == 0 ? b.Cat : 0);
                    c = top == 0 ? Theme.Pale : theme.ClassColors[top];
                    alpha = top == 0 ? 55 : 115;
                }
                linePen.Color = Color.FromArgb((int)(alpha * dim), c);
                g.DrawLine(linePen, a.X, a.Y, b.X, b.Y);
            }
            foreach (Trace tr in traces)
            {
                using (Pen p = new Pen(Color.FromArgb(235, tr.C), 3f))
                {
                    int full = (int)tr.T;
                    for (int i = 0; i < full && i + 1 < tr.Path.Count; i++)
                        g.DrawLine(p, subjects[tr.Path[i]].X, subjects[tr.Path[i]].Y, subjects[tr.Path[i + 1]].X, subjects[tr.Path[i + 1]].Y);
                    if (full + 1 < tr.Path.Count)
                    {
                        Subject a = subjects[tr.Path[full]], b = subjects[tr.Path[full + 1]];
                        float f = tr.T - full;
                        float px = a.X + (b.X - a.X) * f, py = a.Y + (b.Y - a.Y) * f;
                        g.DrawLine(p, a.X, a.Y, px, py);
                        using (SolidBrush glow = new SolidBrush(Color.FromArgb(90, tr.C))) g.FillEllipse(glow, px - 9f, py - 9f, 18f, 18f);
                        using (SolidBrush dot = new SolidBrush(Color.White)) g.FillEllipse(dot, px - 4f, py - 4f, 8f, 8f);
                    }
                }
            }
            foreach (Subject s in subjects)
            {
                bool hub = s.Kind != 0;
                Color c = s.Kind == 0 ? theme.ClassColors[s.Cat] : s.Brand;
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
                    if (hub) label = s.Name;
                    else if (theme.Ev ? (s.Cat == 2 || (scene == GRAPH && s.Cat == 1)) : (scene == GRAPH || s.Cat == 2 || s.Cat == 3)) label = s.Name + (s.Cat > 0 ? "  " + theme.StateNames[s.Cat] : "");
                    if (label != null)
                    {
                        SizeF ls = g.MeasureString(label, look.Tiny);
                        using (SolidBrush strip = new SolidBrush(Color.FromArgb(150, 0, 0, 0)))
                            g.FillRectangle(strip, s.X + r + 3f, s.Y - 8f, ls.Width - 2f, 15f);
                        g.DrawString(label, look.Tiny, b, s.X + r + 4f, s.Y - 8f);
                    }
                }
            }
            g.Restore(state);
        }

        // ------------------------------------------------------------------ backend scene: a feed beside drifting nodes

        void BuildNodes()
        {
            nodes.Clear();
            if (panelRight) { nx0 = 40; nx1 = Width * 0.52f; } else { nx0 = Width * 0.5f; nx1 = Width - 30; }
            int n = rnd.Next(24, 46);
            for (int i = 0; i < n; i++)
            {
                Node nd = new Node();
                nd.X = nx0 + (float)rnd.NextDouble() * (nx1 - nx0);
                nd.Y = 130 + (float)rnd.NextDouble() * (Height - 260);
                nd.VX = ((float)rnd.NextDouble() - 0.5f) * 1.2f;
                nd.VY = ((float)rnd.NextDouble() - 0.5f) * 1.2f;
                nd.Name = theme.NodeName(rnd);
                nodes.Add(nd);
            }
        }

        void StepNodes()
        {
            foreach (Node n in nodes)
            {
                n.X += n.VX; n.Y += n.VY;
                if (rnd.Next(60) == 0) { n.VX += ((float)rnd.NextDouble() - 0.5f) * 0.6f; n.VY += ((float)rnd.NextDouble() - 0.5f) * 0.6f; }
                n.VX = Math.Max(-1.4f, Math.Min(1.4f, n.VX)); n.VY = Math.Max(-1.4f, Math.Min(1.4f, n.VY));
                if (n.X < nx0) { n.X = nx0; n.VX = Math.Abs(n.VX); }
                if (n.X > nx1) { n.X = nx1; n.VX = -Math.Abs(n.VX); }
                if (n.Y < 130) { n.Y = 130; n.VY = Math.Abs(n.VY); }
                if (n.Y > Height - 90) { n.Y = Height - 90; n.VY = -Math.Abs(n.VY); }
                if (n.Hot > 0) n.Hot--;
            }
            if (frames % rnd.Next(25, 60) == 0) nodes[rnd.Next(nodes.Count)].Hot = 70;
        }

        void DrawNodes(Graphics g)
        {
            int hot = nodes.FindAll(delegate (Node n) { return n.Hot > 0; }).Count;
            using (SolidBrush hb = new SolidBrush(theme.Accent))
                g.DrawString(theme.BackendTitle + "  //  " + nodes.Count + " NODES  //  " + hot + (theme.Ev ? " FAULTED" : " COMPROMISED"), look.Tiny, hb, nx0, 100f);
            for (int i = 0; i < nodes.Count; i++)
                for (int j = i + 1; j < nodes.Count; j++)
                {
                    float dx = nodes[i].X - nodes[j].X, dy = nodes[i].Y - nodes[j].Y;
                    float d = (float)Math.Sqrt(dx * dx + dy * dy);
                    if (d > 190f) continue;
                    bool isHot = nodes[i].Hot > 0 || nodes[j].Hot > 0;
                    linePen.Color = isHot ? Color.FromArgb((int)(150 * (1 - d / 190f)) + 40, Theme.Red) : Color.FromArgb((int)(130 * (1 - d / 190f)), theme.Accent);
                    g.DrawLine(linePen, nodes[i].X, nodes[i].Y, nodes[j].X, nodes[j].Y);
                }
            foreach (Node n in nodes)
            {
                Color c = n.Hot > 0 ? Theme.Red : Theme.Green;
                using (SolidBrush b = new SolidBrush(c)) g.FillEllipse(b, n.X - 4f, n.Y - 4f, 8f, 8f);
                if (n.Hot > 0)
                {
                    float r = 6f + (70 - n.Hot) * 0.45f;
                    using (Pen ring = new Pen(Color.FromArgb(Math.Max(0, n.Hot * 3), c), 1.5f)) g.DrawEllipse(ring, n.X - r, n.Y - r, r * 2f, r * 2f);
                    using (SolidBrush b = new SolidBrush(c)) g.DrawString(n.Name + (theme.Ev ? " FAULT" : " BREACH"), look.Tiny, b, n.X + 8f, n.Y - 18f);
                }
            }
        }

        // ------------------------------------------------------------------ card scene: a charging session or a number received

        void NewCard()
        {
            for (int i = 0; i < prog.Length; i++) prog[i] = 0;
            sDone = false; sHold = 0; numberUntil = 0;
            if (!theme.Ev)
            {
                numberText = rnd.Next(100, 999) + "-" + rnd.Next(10, 99) + "-" + rnd.Next(1000, 9999);
                numberCat = 1 + rnd.Next(3);
                for (int i = 0; i < results.Length; i++) results[i] = "";
                return;
            }
            int[] kws = { 22, 50, 150, 350 };
            sCp = "CP-" + rnd.Next(1000, 9999);
            sKw = kws[rnd.Next(kws.Length)];
            sConn = rnd.Next(1, 3);
            sType = sKw >= 50 ? (rnd.Next(4) == 0 ? "CHADEMO" : "CCS") : "TYPE 2";
            sId = rnd.Next(100000, 999999);
            sDriver = rnd.Next(100, 999) + "-" + rnd.Next(10, 99) + "-" + rnd.Next(1000, 9999);
            sClass = theme.PickClass(rnd);
            energy = 0; soc = 8 + rnd.NextDouble() * 30;
        }

        void StepCard()
        {
            if (!theme.Ev)
            {
                // each source is searched in turn, finishes with a result, then the verdict and the next number
                for (int i = 0; i < prog.Length; i++)
                {
                    if (prog[i] >= 100) continue;
                    prog[i] = Math.Min(100, prog[i] + 1.2 + rnd.NextDouble() * 2.4);
                    if (prog[i] >= 100) results[i] = rnd.Next(100) < 25 ? "NO MATCH" : rnd.Next(1, 90) + " RECORDS";
                    break;
                }
                if (prog[prog.Length - 1] >= 100)
                {
                    if (numberUntil == 0) numberUntil = Environment.TickCount + 4000;
                    else if (Environment.TickCount > numberUntil) NewCard();
                }
                return;
            }
            // The session runs sped up: charge to 80%, then Ampeco syncs it, Chargebee rates it,
            // Odoo posts the invoice and the roaming record goes out.
            if (!sDone)
            {
                power = sKw * Math.Max(0.12, 1.0 - soc / 115.0);
                double delta = power * 0.04 / 3600.0 * (13500.0 / sKw);
                energy += delta;
                soc += delta / 70.0 * 100.0;
                prog[0] = soc; prog[1] = 100.0 * power / sKw;
                if (soc >= 80) { sDone = true; cost = energy * 0.43; sInv = "INV/2026/" + rnd.Next(1000, 9999); power = 0; prog[1] = 0; }
            }
            else
            {
                for (int i = 2; i < 6; i++) if (i == 2 || prog[i - 1] >= 100) prog[i] = Math.Min(100, prog[i] + 3.0);
                if (prog[5] >= 100)
                {
                    if (sHold == 0) sHold = Environment.TickCount + 3500;
                    else if (Environment.TickCount > sHold) NewCard();
                }
            }
        }

        void DrawCard(Graphics g)
        {
            bool ev = theme.Ev;
            string big = ev ? energy.ToString("0.00") + " kWh" : numberText;
            SizeF ns = g.MeasureString(big, look.Huge);
            float w = Math.Max(ns.Width, 700f) + 90f;
            float h = ns.Height + (ev ? 154f : 130f) + prog.Length * 24f + 20f;
            RectangleF cb = new RectangleF((Width - w) / 2f, (Height - h) / 2f, w, h);
            g.FillRectangle(look.Panel, cb);
            g.DrawRectangle(look.Border, cb.X, cb.Y, cb.Width, cb.Height);
            Color[] colors = ev
                ? new[] { Theme.Blue, Theme.Green, Theme.Ampeco, Theme.Chargebee, Theme.Odoo, Theme.Green }
                : new[] { Theme.Green, Theme.Green, Theme.Green, Theme.Green, Theme.Green, Theme.Green };
            string[] names = ev ? EvBars : PoiBars;
            using (SolidBrush lo = new SolidBrush(Theme.Green))
            using (SolidBrush pale = new SolidBrush(Theme.Pale))
            {
                string head = ev ? "CHARGING SESSION " + sId + "  " + sCp + "  CONNECTOR " + sConn + "  " + sType + "  " + sKw + " KW" : "NUMBER RECEIVED";
                g.DrawString(head, look.Mid, lo, cb.X + 40f, cb.Y + 22f);
                g.DrawString(big, look.Huge, pale, cb.X + 40f, cb.Y + 52f);
                float y0 = cb.Y + 106f + ns.Height;
                if (ev)
                {
                    using (SolidBrush st = new SolidBrush(sDone ? Theme.Green : Theme.Blue))
                        g.DrawString(sDone ? "STATUS  SESSION COMPLETE  CHF " + cost.ToString("0.00") : "STATUS  CHARGING  " + ((int)power) + " KW  SOC " + ((int)soc) + "%", look.Mid, st, cb.X + 40f, cb.Y + 60f + ns.Height);
                    using (SolidBrush verdict = new SolidBrush(sDone ? theme.ClassColors[sClass] : Theme.Pale))
                        g.DrawString("THE MACHINE  DRIVER " + sDriver + "  " + (sDone ? "CLASSIFIED " + theme.VerdictNames[sClass] : "ANALYZING"), look.Small, verdict, cb.X + 40f, cb.Y + 92f + ns.Height);
                    y0 = cb.Y + 130f + ns.Height;
                }
                else
                {
                    bool finished = prog[prog.Length - 1] >= 100;
                    using (SolidBrush st = new SolidBrush(finished ? theme.ClassColors[numberCat] : Theme.Red))
                        g.DrawString("STATUS  " + (finished ? theme.StateNames[numberCat] : "ANALYZING"), look.Mid, st, cb.X + 40f, cb.Y + 60f + ns.Height);
                }
                for (int i = 0; i < prog.Length; i++)
                {
                    float yy = y0 + i * 24f;
                    using (SolidBrush name = new SolidBrush(colors[i]))
                    {
                        g.DrawString(names[i], look.Small, name, cb.X + 40f, yy);
                        RectangleF bar = new RectangleF(cb.X + 290f, yy + 3f, cb.Width - 290f - 160f, 10f);
                        g.DrawRectangle(look.Border, bar.X, bar.Y, bar.Width, bar.Height);
                        g.FillRectangle(name, bar.X + 1f, bar.Y + 1f, (float)(bar.Width - 2f) * (float)(Math.Min(100, prog[i]) / 100.0), bar.Height - 1f);
                        string right;
                        if (ev && i == 0) right = ((int)soc) + "%";
                        else if (ev && i == 1) right = ((int)power) + " KW";
                        else if (prog[i] >= 100) right = ev ? (i == 4 ? sInv : "DONE") : results[i];
                        else right = ev ? (sDone ? ((int)prog[i]) + "%" : "WAITING") : (prog[i] > 0 ? ((int)prog[i]) + "%" : "QUEUED");
                        g.DrawString(right, look.Small, pale, bar.Right + 12f, yy);
                    }
                }
            }
        }

        // ------------------------------------------------------------------ panels

        void DrawLog(Graphics g, bool tall, int maxOverride = 0)
        {
            int lineH = 19, pad = 14;
            int maxLines = tall ? Math.Max(8, (Height - 190) / lineH) : Math.Max(4, Math.Min(26, (int)(Height * 0.4) / lineH));
            if (maxOverride > 0) maxLines = maxOverride;
            int jobRows = jobs.Active.Count;
            while (lines.Count > Math.Max(3, maxLines - jobRows)) lines.RemoveAt(0);
            int bw = tall ? (int)(Width * 0.44) : Math.Min(760, (int)(Width * 0.5));
            int bh = (lines.Count + jobRows) * lineH + pad * 2 + 22;
            int bx, by;
            if (tall) { bx = panelRight ? Width - 36 - bw : 36; by = panelRight ? 100 : 36; }
            else if (logCorner == 0) { bx = 36; by = 36; }
            else if (logCorner == 1) { bx = 36; by = Height - bh - 36; }
            else { bx = Width - bw - 36; by = Height - bh - 36; }
            Rectangle box = new Rectangle(bx, by, bw, bh);
            g.FillRectangle(look.Panel, box);
            g.DrawRectangle(look.Border, box);
            using (SolidBrush hb = new SolidBrush(Theme.Green)) g.DrawString(theme.FeedTitle, look.Tiny, hb, box.X + pad, box.Y + 8);
            for (int i = 0; i < lines.Count; i++)
                using (SolidBrush b = new SolidBrush(theme.LineColor(lines[i])))
                    g.DrawString(lines[i], look.Term, b, box.X + pad, box.Y + 22 + pad + i * lineH);
            // running jobs: each bar climbs to 100% and then becomes a result line above
            for (int j = 0; j < jobRows; j++)
            {
                Job jb = jobs.Active[j];
                using (SolidBrush b = new SolidBrush(jb.Stall > 0 ? Theme.Amber : Theme.Green))
                    g.DrawString(jb.Run + " " + JobBoard.Bar(jb.P), look.Term, b, box.X + pad, box.Y + 22 + pad + (lines.Count + j) * lineH);
            }
        }

        void DrawList(Graphics g)
        {
            int rowH = 22, pad = 14;
            List<Subject> ordered = subjects.FindAll(delegate (Subject s) { return s.Kind == 0; });
            ordered.Sort(delegate (Subject a, Subject b)
            {
                int ra = a.Cat == 2 ? 0 : a.Cat == 3 ? 1 : a.Cat == 1 ? 2 : 3, rb = b.Cat == 2 ? 0 : b.Cat == 3 ? 1 : b.Cat == 1 ? 2 : 3;
                return ra != rb ? ra.CompareTo(rb) : a.Id.CompareTo(b.Id);
            });
            int rows = Math.Min(ordered.Count, Math.Max(3, (Height - 230) / rowH));
            Rectangle box = new Rectangle(panelRight ? Width - 36 - 420 : 36, panelRight ? 100 : 36, 420, rows * rowH + pad * 2 + 24);
            g.FillRectangle(look.Panel, box);
            g.DrawRectangle(look.Border, box);
            using (SolidBrush hb = new SolidBrush(Theme.Green))
                g.DrawString(theme.GraphTitle + "  //  " + ordered.Count + (theme.Ev ? " CPS" : " SUBJECTS"), look.Tiny, hb, box.X + pad, box.Y + 8);
            for (int i = 0; i < rows; i++)
            {
                Subject s = ordered[i];
                float yy = box.Y + 26 + pad + i * rowH;
                using (SolidBrush b = new SolidBrush(theme.ClassColors[s.Cat]))
                {
                    g.FillRectangle(b, box.X + pad, yy + 4f, 8f, 8f);
                    g.DrawString(s.Name, look.Term, b, box.X + pad + 18f, yy);
                    g.DrawString(theme.StateNames[s.Cat], look.Term, b, box.X + pad + 120f, yy);
                    g.DrawString(theme.Ev ? theme.VerdictNames[s.Cat] : "LINKS " + s.Links.Count, look.Term, b, box.X + pad + 245f, yy);
                }
            }
        }

        void DrawBanner(Graphics g)
        {
            string text = "DISPLAY " + (index + 1) + "   SESSION LOCKED   move the mouse or press any key to sign in   " + theme.Quotes[(Environment.TickCount / 5000) % theme.Quotes.Length];
            SizeF ts = g.MeasureString(text, look.Small);
            using (SolidBrush strip = new SolidBrush(Color.FromArgb(185, 0, 10, 0)))
            using (SolidBrush accent = new SolidBrush(theme.Accent))
            {
                g.FillRectangle(strip, 0, Height - 38f, Width, 38f);
                g.DrawString(text, look.Small, accent, (Width - ts.Width) / 2f, Height - 28f);
            }
        }

        void DrawHud(Graphics g)
        {
            string a = "CAM " + cam.ToString("00");
            string b = DateTime.Now.ToString("yyyy-MM-dd  HH:mm:ss");
            int online = (scene == MAIN || scene == GRAPH) && subjects.Count > 0 ? subjects.FindAll(delegate (Subject s) { return s.Kind == 0 && s.Cat != 2; }).Count : 1200 + (Environment.TickCount / 3000) % 300;
            string c = theme.StatLabel + " " + online;
            SizeF sb = g.MeasureString(b, look.Mid), sc = g.MeasureString(c, look.Small), sa = g.MeasureString(a, look.Mid);
            float right = Width - 40f;
            using (SolidBrush strip = new SolidBrush(Color.FromArgb(150, 0, 0, 0)))
                g.FillRectangle(strip, right - sb.Width - sa.Width - 110f, 30f, sb.Width + sa.Width + 120f, sb.Height + sc.Height + 12f);
            g.DrawString(b, look.Mid, textBrush, right - sb.Width, 36f);
            g.DrawString(c, look.Small, textBrush, right - sc.Width, 36f + sb.Height);
            g.DrawString(a, look.Mid, textBrush, right - sb.Width - sa.Width - 100f, 36f);
            if ((Environment.TickCount / 600) % 2 == 0)
                using (SolidBrush red = new SolidBrush(Theme.Red)) g.FillEllipse(red, right - sb.Width - 66f, 42f, 12f, 12f);
            g.DrawString("REC", look.Small, textBrush, right - sb.Width - 50f, 40f);
        }

        // The lock message wanders across the screen instead of sitting in the middle.
        void DrawCentre(Graphics g)
        {
            double t = (DateTime.UtcNow - started).TotalSeconds;
            bool cursorOn = (Environment.TickCount / 500) % 2 == 0;
            string title = "SESSION LOCKED" + (cursorOn ? "_" : " ");
            string sub = "move the mouse or press any key to sign in";
            string clock = DateTime.Now.ToString("HH:mm:ss");
            string quote = theme.Quotes[(Environment.TickCount / 5000) % theme.Quotes.Length];
            SizeF ts = g.MeasureString(title, look.Big), ss = g.MeasureString(sub, look.Mid), cs = g.MeasureString(clock, look.Mid), qs = g.MeasureString(quote, look.Small);
            float w = Math.Max(Math.Max(ts.Width, ss.Width), qs.Width) + 80f;
            float h = ts.Height + ss.Height + cs.Height + qs.Height + 76f;
            // keep clear of the log panel: it sits on the left for two corners, the right for the third
            float baseX = logCorner == 2 ? Width * 0.36f : Width * 0.64f;
            float x = baseX + (float)Math.Sin(t * 0.17 + ph1) * Width * 0.09f - w / 2f;
            float y = Height / 2f + (float)Math.Cos(t * 0.11 + ph2) * Height * 0.14f - h / 2f;
            x = Math.Max(20f, Math.Min(Width - w - 20f, x));
            y = Math.Max(110f, Math.Min(Height - h - 60f, y));
            RectangleF cb = new RectangleF(x, y, w, h);
            g.FillRectangle(look.Panel, cb);
            g.DrawRectangle(look.Border, cb.X, cb.Y, cb.Width, cb.Height);
            float mx = cb.X + cb.Width / 2f;
            using (SolidBrush hi = new SolidBrush(Color.FromArgb(120, 255, 160)))
            using (SolidBrush lo = new SolidBrush(Color.FromArgb(60, 220, 110)))
            using (SolidBrush accent = new SolidBrush(theme.Accent))
            {
                g.DrawString(title, look.Big, hi, mx - ts.Width / 2f, cb.Y + 20f);
                g.DrawString(sub, look.Mid, lo, mx - ss.Width / 2f, cb.Y + 30f + ts.Height);
                g.DrawString(clock, look.Mid, lo, mx - cs.Width / 2f, cb.Y + 40f + ts.Height + ss.Height);
                g.DrawString(quote, look.Small, accent, mx - qs.Width / 2f, cb.Y + 52f + ts.Height + ss.Height + cs.Height);
            }
        }

        // ------------------------------------------------------------------ painting

        void DrawScene(Graphics g)
        {
            bool overlayScene = true;
            switch (scene)
            {
                case MAIN:
                    g.DrawImageUnscaled(buf, 0, 0);
                    g.SmoothingMode = SmoothingMode.AntiAlias; DrawNetwork(g, 0.6f); g.SmoothingMode = SmoothingMode.Default;
                    DrawLog(g, false); DrawCentre(g);
                    overlayScene = false; break;
                case GRAPH:
                    g.DrawImageUnscaled(buf, 0, 0);
                    using (SolidBrush shade = new SolidBrush(Color.FromArgb(120, 0, 0, 0))) g.FillRectangle(shade, 0, 0, Width, Height);
                    g.DrawImageUnscaled(gridT, 0, 0);
                    g.SmoothingMode = SmoothingMode.AntiAlias; DrawNetwork(g, 1f); g.SmoothingMode = SmoothingMode.Default;
                    DrawList(g); break;
                case BACKEND:
                    g.DrawImageUnscaled(gridO, 0, 0);
                    g.SmoothingMode = SmoothingMode.AntiAlias; DrawNodes(g); g.SmoothingMode = SmoothingMode.Default;
                    DrawLog(g, true); break;
                case CARD:
                    g.DrawImageUnscaled(buf, 0, 0); DrawCard(g); overlayScene = false; break;
                case RADAR:
                    g.DrawImageUnscaled(buf, 0, 0);
                    using (SolidBrush shade = new SolidBrush(Color.FromArgb(150, 0, 0, 0))) g.FillRectangle(shade, 0, 0, Width, Height);
                    g.DrawImageUnscaled(gridT, 0, 0);
                    g.SmoothingMode = SmoothingMode.AntiAlias; radar.Draw(g, look); g.SmoothingMode = SmoothingMode.Default;
                    DrawLog(g, false, 9); break;
                case SCOPE:
                    g.DrawImageUnscaled(gridO, 0, 0);
                    g.SmoothingMode = SmoothingMode.AntiAlias; scope.Draw(g, look); g.SmoothingMode = SmoothingMode.Default; break;
                case HEX:
                    g.Clear(Color.Black); hex.Draw(g, look); break;
                default:
                    g.Clear(Color.Black); term.Draw(g, look); break;
            }
            DrawHud(g);
            if (scene != MAIN) DrawBanner(g);
            if (overlayScene) g.DrawImageUnscaled(overlay, 0, 0);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (frame == null) return;
            Graphics g = gf;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            DrawScene(g);
            alert.Draw(g, Width, Height, look);
            double since = (DateTime.UtcNow - fadeStart).TotalMilliseconds;
            if (since < 500)
                using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(255 * (1 - since / 500)), 0, 0, 0))) g.FillRectangle(b, 0, 0, Width, Height);
            glitch.Apply(e.Graphics, frame, Width, Height);
        }

        // ------------------------------------------------------------------ waking up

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
                if (gf != null) gf.Dispose();
                foreach (Bitmap b in new[] { buf, frame, gridT, gridO, overlay }) if (b != null) b.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
