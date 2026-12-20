// The window: one per display. Each draws its own scene into an off-screen picture in the screen's own
// pixel format and puts that on the screen. Display 1 is the energy map; the others are dashboards full of
// live charts (the power grid, the charging network), so the map is never shown twice.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;

namespace ChargeLock
{
    // Colours, and the helpers that keep every colour channel and alpha inside 0..255. A single colour made
    // with a value outside that range throws, and an exception in a paint handler would end the saver, so
    // every colour in the program is made through these.
    static class Pal
    {
        public static readonly Color Pale = Color.FromArgb(222, 228, 234);
        public static readonly Color Green = Color.FromArgb(70, 255, 120);
        public static readonly Color Yellow = Color.FromArgb(255, 206, 40);
        public static readonly Color Red = Color.FromArgb(235, 58, 58);
        public static readonly Color Blue = Color.FromArgb(84, 163, 255);
        public static readonly Color Amber = Color.FromArgb(255, 200, 70);
        public static readonly Color Muted = Color.FromArgb(150, 172, 192);
        public static readonly Color Cyan = Color.FromArgb(90, 205, 255);
        public static readonly Color EvGreen = Color.FromArgb(80, 255, 150);
        public static readonly Color Orange = Color.FromArgb(255, 150, 60);
        public static readonly Color Violet = Color.FromArgb(190, 140, 255);
        public static readonly Color Black = Color.FromArgb(0, 0, 0);
        public static readonly Color White = Color.FromArgb(255, 255, 255);

        // generation sources, the same colour everywhere: nuclear, hydro, solar, wind, waste and biomass, gas, import
        public static readonly Color[] Src = {
            Color.FromArgb(255, 226, 96), Color.FromArgb(70, 170, 255), Color.FromArgb(255, 160, 40), Color.FromArgb(120, 235, 210),
            Color.FromArgb(150, 205, 90), Color.FromArgb(240, 100, 90), Color.FromArgb(190, 150, 255)
        };
        public static readonly string[] SrcName = { "NUCLEAR", "HYDRO", "SOLAR", "WIND", "WASTE+BIO", "GAS", "IMPORT" };

        public static int Ch(double v)
        {
            if (double.IsNaN(v)) return 0;
            return v < 0 ? 0 : v > 255 ? 255 : (int)v;
        }
        public static Color A(int a, Color c) { return Color.FromArgb(Ch(a), c.R, c.G, c.B); }
        // alpha as a fraction, 0 to 1
        public static Color Af(double f, Color c) { return Color.FromArgb(Ch(f * 255.0), c.R, c.G, c.B); }
        public static float Clamp(float v, float lo, float hi) { if (float.IsNaN(v)) return lo; return v < lo ? lo : v > hi ? hi : v; }
        public static double Clamp(double v, double lo, double hi) { if (double.IsNaN(v)) return lo; return v < lo ? lo : v > hi ? hi : v; }
        public static float Smooth(float x) { x = Clamp(x, 0f, 1f); return x * x * (3f - 2f * x); }
        public static Color Lerp(Color a, Color b, double t)
        {
            t = Clamp(t, 0.0, 1.0);
            return Color.FromArgb(Ch(a.A + (b.A - a.A) * t), Ch(a.R + (b.R - a.R) * t), Ch(a.G + (b.G - a.G) * t), Ch(a.B + (b.B - a.B) * t));
        }
        // load colour: green, yellow, amber, red as a substation or line fills up (fraction of its rating)
        public static Color Load(double frac)
        {
            if (frac < 0.5) return Lerp(Color.FromArgb(60, 235, 150), Color.FromArgb(150, 240, 80), frac / 0.5);
            if (frac < 0.75) return Lerp(Color.FromArgb(150, 240, 80), Color.FromArgb(255, 215, 50), (frac - 0.5) / 0.25);
            if (frac < 0.92) return Lerp(Color.FromArgb(255, 215, 50), Color.FromArgb(255, 140, 40), (frac - 0.75) / 0.17);
            return Lerp(Color.FromArgb(255, 140, 40), Color.FromArgb(240, 50, 50), (frac - 0.92) / 0.1);
        }

        public static Color OfLine(string line)
        {
            if (line.StartsWith("[FAULT]")) return Red;
            if (line.StartsWith("[WARN]")) return Amber;
            if (line.StartsWith("[GRID]")) return Cyan;
            if (line.StartsWith("[SMART]")) return Violet;
            if (line.StartsWith("[RAIL]")) return Orange;
            if (line.StartsWith("[OK")) return EvGreen;
            return Green;
        }
    }

    // Brushes, pens and text drawing that are made once and reused (a frame draws hundreds of them).
    // Cached ones must not be changed after they are made.
    static class Ink
    {
        static readonly Dictionary<int, SolidBrush> brushes = new Dictionary<int, SolidBrush>();
        static readonly Dictionary<long, Pen> pens = new Dictionary<long, Pen>();
        public static readonly StringFormat Near = Make(StringAlignment.Near), Far = Make(StringAlignment.Far), Mid = Make(StringAlignment.Center);

        static StringFormat Make(StringAlignment a)
        {
            StringFormat f = new StringFormat(StringFormat.GenericTypographic);
            f.Alignment = a; f.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.NoClip; f.Trimming = StringTrimming.None;
            return f;
        }

        // Making a brush or a pen is slow (it is a Windows object), so the same ones are used again. Colours are rounded
        // to steps of 8 and widths to half a pixel, which nobody can see, so that a colour that slides smoothly still
        // finds an old brush most of the time.
        static int Round8(Color c) { return c.ToArgb() & unchecked((int)0xF8F8F8F8); }

        public static SolidBrush B(Color c)
        {
            int k = Round8(c);
            SolidBrush b;
            if (brushes.TryGetValue(k, out b)) return b;
            if (brushes.Count > 3000) { foreach (SolidBrush o in brushes.Values) o.Dispose(); brushes.Clear(); }
            b = new SolidBrush(Color.FromArgb(k)); brushes[k] = b;
            return b;
        }

        public static Pen P(Color c, float w)
        {
            float wq = (float)Math.Round(Math.Max(0.5f, Math.Min(60f, w)) * 2f) / 2f;
            long k = ((long)Round8(c) << 16) ^ (long)(wq * 10f);
            Pen p;
            if (pens.TryGetValue(k, out p)) return p;
            if (pens.Count > 3000) { foreach (Pen o in pens.Values) o.Dispose(); pens.Clear(); }
            p = new Pen(Color.FromArgb(Round8(c)), wq);
            p.LineJoin = LineJoin.Round; p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
            pens[k] = p;
            return p;
        }

        static readonly Dictionary<long, Pen> dashPens = new Dictionary<long, Pen>();

        // a pen that draws round dots with a gap (in widths) between them; the caller sets DashOffset to slide them
        public static Pen Dots(Color c, float w, float gap)
        {
            float wq = (float)Math.Round(Math.Max(1f, Math.Min(20f, w)) * 2f) / 2f, gq = (float)Math.Round(Math.Min(400f, gap) * 4f) / 4f;
            long k = (((long)Round8(c) << 24) ^ ((long)(wq * 10f) << 12)) ^ (long)(gq * 4f);
            Pen p;
            if (dashPens.TryGetValue(k, out p)) return p;
            if (dashPens.Count > 1500) { foreach (Pen o in dashPens.Values) o.Dispose(); dashPens.Clear(); }
            p = new Pen(Color.FromArgb(Round8(c)), wq);
            p.DashCap = DashCap.Round; p.DashPattern = new float[] { 0.05f, gq };
            p.LineJoin = LineJoin.Round;
            dashPens[k] = p;
            return p;
        }

        // text with its top left corner at x, y
        public static void T(Graphics g, string s, Font f, Color c, float x, float y)
        {
            if (string.IsNullOrEmpty(s) || !(x > -5000f && x < 20000f && y > -5000f && y < 20000f)) return;
            g.DrawString(s, f, B(c), x, y, Near);
        }
        // text ending at x
        public static void R(Graphics g, string s, Font f, Color c, float x, float y)
        {
            if (string.IsNullOrEmpty(s) || !(x > -5000f && x < 20000f && y > -5000f && y < 20000f)) return;
            g.DrawString(s, f, B(c), new RectangleF(x - 600f, y, 600f, 60f), Far);
        }
        // text centred on x
        public static void C(Graphics g, string s, Font f, Color c, float x, float y)
        {
            if (string.IsNullOrEmpty(s) || !(x > -5000f && x < 20000f && y > -5000f && y < 20000f)) return;
            g.DrawString(s, f, B(c), new RectangleF(x - 400f, y, 800f, 60f), Mid);
        }
    }

    class Look
    {
        public Font Lab, Tiny, Small, Term, Mid, Kpi, Big;
        public SolidBrush Panel;
        public Pen Border;

        public Look()
        {
            Lab = new Font("Consolas", 11f, FontStyle.Regular, GraphicsUnit.Pixel);
            Tiny = new Font("Consolas", 12f, FontStyle.Bold, GraphicsUnit.Pixel);
            Small = new Font("Consolas", 13f, FontStyle.Regular, GraphicsUnit.Pixel);
            Term = new Font("Consolas", 15f, FontStyle.Regular, GraphicsUnit.Pixel);
            Mid = new Font("Consolas", 20f, FontStyle.Regular, GraphicsUnit.Pixel);
            Kpi = new Font("Consolas", 30f, FontStyle.Bold, GraphicsUnit.Pixel);
            Big = new Font("Consolas", 54f, FontStyle.Bold, GraphicsUnit.Pixel);
            Panel = new SolidBrush(Color.FromArgb(185, 0, 8, 12));
            Border = new Pen(Color.FromArgb(40, 160, 210), 1f);
        }
    }

    abstract class Scene
    {
        public abstract void Step();
        public abstract void Draw(Graphics g);
    }

    class SaverForm : Form
    {
        public readonly Look Look = new Look();
        public readonly int Index;
        public readonly Sim Sim;
        public Bitmap Frame;
        public int W, H;
        public DateTime Started = DateTime.UtcNow;
        readonly bool test;
        readonly string shotPath;
        readonly int forced;
        bool shotDone;
        Graphics gf;
        Scene scene;
        int sceneNo, drawErrors, stepErrors;
        System.Windows.Forms.Timer timer;
        Point? startMouse;

        public SaverForm(Rectangle bounds, bool test, string shotPath, int index, int forcedScene)
        {
            this.test = test; this.shotPath = shotPath; Index = index; forced = forcedScene;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Bounds = bounds;
            TopMost = true;
            ShowInTaskbar = false;
            BackColor = Color.Black;
            DoubleBuffered = true;
            Sim = Program.GetSim();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Init(true);
        }

        void Init(bool live)
        {
            W = Math.Max(1, Width); H = Math.Max(1, Height);
            Frame = new Bitmap(W, H, PixelFormat.Format32bppPArgb);
            gf = Graphics.FromImage(Frame);
            gf.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            sceneNo = forced >= 0 ? forced : (Index == 0 ? 0 : 1 + (Index - 1) % 2);
            scene = sceneNo == 0 ? (Scene)new MapScene(this) : sceneNo == 1 ? (Scene)new GridScene(this) : new ChargingScene(this);
            if (!live) return;
            timer = new System.Windows.Forms.Timer();
            timer.Interval = 33;
            timer.Tick += delegate
            {
                try { Advance(); Invalidate(); }
                catch (Exception ex) { Program.Fail(ex); }
            };
            timer.Start();
            Activate();
            Cursor.Hide();
        }

        void Advance()
        {
            Sim.Tick();
            // a scene that trips over something rare skips that frame and is logged; only a steady stream of
            // them ends the saver
            try { scene.Step(); }
            catch (Exception ex) { Program.Log(ex); if (++stepErrors > 40) Program.Fail(ex); }
            double t = (DateTime.UtcNow - Started).TotalSeconds;
            if (shotPath != null && !shotDone && t > 7)
            {
                shotDone = true;
                DrawFrame();
                Frame.Save(shotPath, ImageFormat.Png);
            }
            if (test && t > 9) Quit();
        }

        void DrawFrame()
        {
            try { scene.Draw(gf); }
            catch (Exception ex) { Program.Log(ex); if (++drawErrors > 40) Program.Fail(ex); }
        }

        // Test picture with no window: run the scene for a few seconds, then save a frame to a file.
        public void RenderPicture(string path, int seconds, string folder)
        {
            System.Threading.Thread dog = new System.Threading.Thread(delegate ()
            {
                System.Threading.Thread.Sleep((seconds + 25) * 1000);
                System.IO.File.WriteAllText(path + ".stuck.txt", "stuck");
                Environment.Exit(3);
            });
            dog.IsBackground = true;
            dog.Start();
            Init(false);
            DateTime end = DateTime.UtcNow.AddSeconds(seconds);
            double lastShot = 0; int n = 0;
            bool timing = folder == "time";
            if (timing) folder = null;
            System.Diagnostics.Stopwatch sw = new System.Diagnostics.Stopwatch();
            double sumAdv = 0, sumDraw = 0, maxFrame = 0; int frames = 0;
            System.Text.StringBuilder slow = new System.Text.StringBuilder();
            while (DateTime.UtcNow < end)
            {
                sw.Restart();
                Advance();
                double adv = sw.Elapsed.TotalMilliseconds;
                if (timing)
                {
                    sw.Restart(); DrawFrame(); double dr = sw.Elapsed.TotalMilliseconds;
                    sumAdv += adv; sumDraw += dr; frames++; maxFrame = Math.Max(maxFrame, adv + dr);
                    if (adv + dr > 60) slow.AppendLine(((DateTime.UtcNow - Started).TotalSeconds).ToString("0.0") + "s: " + (adv + dr).ToString("0") + " ms (step " + adv.ToString("0") + ", draw " + dr.ToString("0") + ")");
                }
                double t = (DateTime.UtcNow - Started).TotalSeconds;
                if (folder != null && t - lastShot >= 0.5)
                {
                    lastShot = t;
                    DrawFrame();
                    Frame.Save(System.IO.Path.Combine(folder, "s" + (n++).ToString("000") + ".png"), ImageFormat.Png);
                }
                System.Threading.Thread.Sleep(5);
            }
            DrawFrame();
            Frame.Save(path, ImageFormat.Png);
            if (timing) System.IO.File.WriteAllText(path + ".timing.txt", "frames " + frames + "  step " + (sumAdv / Math.Max(1, frames)).ToString("0.0") + " ms  draw " + (sumDraw / Math.Max(1, frames)).ToString("0.0") + " ms  worst " + maxFrame.ToString("0") + " ms\r\n" + slow);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Frame == null) return;
            DrawFrame();
            double since = (DateTime.UtcNow - Started).TotalMilliseconds;
            if (since < 500)
                gf.FillRectangle(Ink.B(Color.FromArgb(Pal.Ch(255 * (1 - since / 500)), 0, 0, 0)), 0, 0, W, H);
            e.Graphics.CompositingMode = CompositingMode.SourceCopy;
            e.Graphics.DrawImageUnscaled(Frame, 0, 0);
        }

        // ------------------------------------------------------------------ parts every scene shares

        // the camera, the time and the state of the system, top right
        public void DrawHud(Graphics g)
        {
            string a = "CAM " + (Index + 1).ToString("00");
            string b = DateTime.Now.ToString("yyyy-MM-dd  HH:mm:ss");
            Sim s = Sim;
            string c = "GRID TIME " + s.Clock() + "   LOAD " + (s.LoadMw / 1000.0).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " GW   CHARGING " + s.ChargingNow;
            SizeF sb = g.MeasureString(b, Look.Mid), sc = g.MeasureString(c, Look.Small), sa = g.MeasureString(a, Look.Mid);
            float right = W - 40f;
            g.FillRectangle(Ink.B(Color.FromArgb(150, 0, 0, 0)), Math.Min(right - sb.Width - sa.Width - 110f, right - sc.Width - 10f), 30f, Math.Max(sb.Width + sa.Width + 120f, sc.Width + 20f), sb.Height + sc.Height + 12f);
            Ink.T(g, b, Look.Mid, Pal.Pale, right - sb.Width, 36f);
            Ink.T(g, c, Look.Small, Pal.Pale, right - sc.Width, 36f + sb.Height);
            Ink.T(g, a, Look.Mid, Pal.Pale, right - sb.Width - sa.Width - 100f, 36f);
            Ink.T(g, "REC", Look.Small, Pal.Pale, right - sb.Width - 50f, 40f);
            if ((Environment.TickCount / 600) % 2 == 0) g.FillEllipse(Ink.B(Pal.Red), right - sb.Width - 66f, 42f, 12f, 12f);
        }

        static readonly string[] Quotes = {
            "Every electron accounted for.", "The grid never sleeps.", "Power to move a city.",
            "Charge. Move. Repeat.", "Supply meets demand, second by second.", "Electrons in motion."
        };

        // "session locked", always in the same corner (top left)
        public void DrawLockBox(Graphics g)
        {
            bool cursorOn = (Environment.TickCount / 500) % 2 == 0;
            string title = "SESSION LOCKED" + (cursorOn ? "_" : " ");
            string sub = "move the mouse or press any key to sign in";
            string clock = DateTime.Now.ToString("HH:mm:ss");
            string quote = Quotes[(Environment.TickCount / 5000) % Quotes.Length];
            SizeF ts = g.MeasureString(title, Look.Big), ss = g.MeasureString(sub, Look.Mid), cs = g.MeasureString(clock, Look.Mid), qs = g.MeasureString(quote, Look.Small);
            float w = Math.Max(Math.Max(ts.Width, ss.Width), qs.Width) + 80f;
            float h = ts.Height + ss.Height + cs.Height + qs.Height + 76f;
            RectangleF cb = new RectangleF(36f, 36f, w, h);
            g.FillRectangle(Look.Panel, cb);
            g.DrawRectangle(Look.Border, cb.X, cb.Y, cb.Width, cb.Height);
            float mx = cb.X + cb.Width / 2f;
            Ink.T(g, title, Look.Big, Color.FromArgb(120, 235, 255), mx - ts.Width / 2f, cb.Y + 20f);
            Ink.T(g, sub, Look.Mid, Color.FromArgb(60, 190, 230), mx - ss.Width / 2f, cb.Y + 30f + ts.Height);
            Ink.T(g, clock, Look.Mid, Color.FromArgb(60, 190, 230), mx - cs.Width / 2f, cb.Y + 40f + ts.Height + ss.Height);
            Ink.T(g, quote, Look.Small, Pal.Cyan, mx - qs.Width / 2f, cb.Y + 52f + ts.Height + ss.Height + cs.Height);
        }

        // the sign-in hint along the bottom of the displays that have no lock box
        public void DrawBanner(Graphics g)
        {
            string text = "DISPLAY " + (Index + 1) + "   SESSION LOCKED   move the mouse or press any key to sign in   " + Quotes[(Environment.TickCount / 5000) % Quotes.Length];
            SizeF ts = g.MeasureString(text, Look.Small);
            g.FillRectangle(Ink.B(Color.FromArgb(185, 0, 10, 0)), 0, H - 38f, W, 38f);
            Ink.T(g, text, Look.Small, Pal.Cyan, (W - ts.Width) / 2f, H - 28f);
        }

        // a panel of feed lines
        public void DrawFeed(Graphics g, List<string> lines, string title, int x, int y, int w, int count)
        {
            int lineH = 19, pad = 14;
            int n = Math.Min(count, lines.Count);
            int bh = n * lineH + pad * 2 + 22;
            Rectangle box = new Rectangle(x, y, w, bh);
            g.FillRectangle(Look.Panel, box);
            g.DrawRectangle(Look.Border, box);
            Ink.T(g, title, Look.Tiny, Pal.Cyan, box.X + pad, box.Y + 8);
            for (int i = 0; i < n; i++)
            {
                string line = lines[lines.Count - n + i];
                Ink.T(g, line, Look.Term, Pal.OfLine(line), box.X + pad, box.Y + 22 + pad + i * lineH);
            }
        }

        // ------------------------------------------------------------------ waking up

        bool Armed() { return (DateTime.UtcNow - Started).TotalMilliseconds > 700; }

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
                if (gf != null) gf.Dispose();
                if (Frame != null) Frame.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
