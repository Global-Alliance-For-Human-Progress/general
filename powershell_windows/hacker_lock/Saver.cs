// The window: one per display. Each draws its own scene into an off-screen picture in the screen's own
// pixel format and puts that on the screen. Display 1 is the map, the others the registry and the case
// file, so the map is never shown twice.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;

namespace HackerLock
{
    static class Pal
    {
        public static readonly Color Pale = Color.FromArgb(222, 228, 234);
        public static readonly Color Green = Color.FromArgb(70, 255, 120);
        public static readonly Color Yellow = Color.FromArgb(255, 206, 40);
        public static readonly Color Red = Color.FromArgb(235, 58, 58);
        public static readonly Color Blue = Color.FromArgb(84, 163, 255);
        public static readonly Color Amber = Color.FromArgb(255, 200, 70);
        public static readonly Color Muted = Color.FromArgb(150, 172, 192);
        public static readonly Color[] Class = { Pale, Yellow, Red, Blue };
        public static readonly string[] ClassNames = { "IRRELEVANT", "RELEVANT", "THREAT", "ASSET" };

        public static Color OfLine(string line)
        {
            if (line.StartsWith("[THR]")) return Red;
            if (line.StartsWith("[REL]")) return Yellow;
            if (line.StartsWith("[AST]")) return Blue;
            if (line.StartsWith("[WARN]")) return Amber;
            if (line.StartsWith("root@")) return Color.FromArgb(210, 255, 220);
            if (line.StartsWith("[-]")) return Color.FromArgb(255, 190, 80);
            if (line.StartsWith("[+]")) return Color.FromArgb(120, 255, 150);
            if (line.StartsWith("[*]") || line.StartsWith("0x")) return Color.FromArgb(120, 170, 150);
            if (line.StartsWith("$ ")) return Color.White;
            if (line.StartsWith("uid=")) return Color.FromArgb(210, 255, 220);
            if (line.StartsWith("[SYS]") || line.StartsWith("[CAM") || line.StartsWith("[ID") || line.StartsWith("[NET]")) return Pale;
            return Green;
        }
    }

    class Look
    {
        public Font Tiny, Small, Term, Mid, Big, Huge;
        public SolidBrush Panel;
        public Pen Border;

        public Look()
        {
            Tiny = new Font("Consolas", 12f, FontStyle.Bold, GraphicsUnit.Pixel);
            Small = new Font("Consolas", 13f, FontStyle.Regular, GraphicsUnit.Pixel);
            Term = new Font("Consolas", 15f, FontStyle.Regular, GraphicsUnit.Pixel);
            Mid = new Font("Consolas", 20f, FontStyle.Regular, GraphicsUnit.Pixel);
            Big = new Font("Consolas", 54f, FontStyle.Bold, GraphicsUnit.Pixel);
            Huge = new Font("Consolas", 92f, FontStyle.Bold, GraphicsUnit.Pixel);
            Panel = new SolidBrush(Color.FromArgb(185, 0, 10, 0));
            Border = new Pen(Color.FromArgb(0, 200, 70), 1f);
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
        public Watch Watch { get { return Globe.Local; } }   // the city being watched now
        public readonly Globe Globe;
        public Bitmap Frame;
        public int W, H;
        public DateTime Started = DateTime.UtcNow;
        readonly bool test;
        readonly string shotPath;
        readonly int forced;
        bool shotDone;
        Graphics gf;
        Scene scene;
        int sceneNo;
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
            Globe = Program.GetGlobe();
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
            scene = sceneNo == 0 ? (Scene)new WorldScene(this) : sceneNo == 1 ? (Scene)new RegistryScene(this) : sceneNo == 2 ? (Scene)new CaseScene(this) : new MapScene(this, Watch);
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
            Watch.Tick();
            Globe.Tick();
            scene.Step();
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
            scene.Draw(gf);
        }

        // Test picture with no window: run the scene for a few seconds, then save a frame to a file.
        public void RenderPicture(string path, int seconds, string folder)
        {
            System.Threading.Thread dog = new System.Threading.Thread(delegate ()
            {
                System.Threading.Thread.Sleep((seconds + 20) * 1000);
                System.IO.File.WriteAllText(path + ".stuck.txt", "stuck");
                Environment.Exit(3);
            });
            dog.IsBackground = true;
            dog.Start();
            Init(false);
            if (Environment.GetEnvironmentVariable("HL_FOLLOW") != null) System.IO.File.WriteAllText(path + ".follow.txt", Watch.StartFollow() ? "ok" : "failed");   // test only: start with someone followed
            DateTime end = DateTime.UtcNow.AddSeconds(seconds);
            double lastShot = 0; int n = 0; long ovN = 0, ovSum = 0; int ovMax = 0; string ovSeries = "";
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
                if (Environment.GetEnvironmentVariable("HL_OVERLAP") != null) { ovN++; int o = Watch.Overlaps(); ovSum += o; ovMax = Math.Max(ovMax, o); if (ovN % 400 == 0) ovSeries += o + " "; if (ovN == 3000) System.IO.File.WriteAllText(path + ".overlapinfo.txt", Watch.OverlapInfo); }
                double t = (DateTime.UtcNow - Started).TotalSeconds;
                if (folder != null && t - lastShot >= 0.5)
                {
                    lastShot = t;
                    DrawFrame();
                    Frame.Save(System.IO.Path.Combine(folder, "s" + (n++).ToString("000") + ".png"), ImageFormat.Png);
                }
                System.Threading.Thread.Sleep(5);
            }
            if (ovN > 0) System.IO.File.WriteAllText(path + ".overlap.txt", "samples " + ovN + "  mean overlapping pairs " + ((double)ovSum / ovN).ToString("0.00") + "  max " + ovMax + "  series " + ovSeries);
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
                using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(255 * (1 - since / 500)), 0, 0, 0))) gf.FillRectangle(b, 0, 0, W, H);
            e.Graphics.CompositingMode = CompositingMode.SourceCopy;
            e.Graphics.DrawImageUnscaled(Frame, 0, 0);
        }

        // ------------------------------------------------------------------ parts every scene shares

        // the camera, the time and how many devices are tracked, top right
        public void DrawHud(Graphics g)
        {
            string a = "CAM " + (Index + 1).ToString("00");
            string b = DateTime.Now.ToString("yyyy-MM-dd  HH:mm:ss");
            string c = "POPULATION " + Globe.Devices.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);
            SizeF sb = g.MeasureString(b, Look.Mid), sc = g.MeasureString(c, Look.Small), sa = g.MeasureString(a, Look.Mid);
            float right = W - 40f;
            using (SolidBrush strip = new SolidBrush(Color.FromArgb(150, 0, 0, 0)))
                g.FillRectangle(strip, right - sb.Width - sa.Width - 110f, 30f, sb.Width + sa.Width + 120f, sb.Height + sc.Height + 12f);
            using (SolidBrush pale = new SolidBrush(Pal.Pale))
            {
                g.DrawString(b, Look.Mid, pale, right - sb.Width, 36f);
                g.DrawString(c, Look.Small, pale, right - sc.Width, 36f + sb.Height);
                g.DrawString(a, Look.Mid, pale, right - sb.Width - sa.Width - 100f, 36f);
                g.DrawString("REC", Look.Small, pale, right - sb.Width - 50f, 40f);
            }
            if ((Environment.TickCount / 600) % 2 == 0)
                using (SolidBrush red = new SolidBrush(Pal.Red)) g.FillEllipse(red, right - sb.Width - 66f, 42f, 12f, 12f);
        }

        static readonly string[] Quotes = {
            "You are being watched.", "The government has a secret system.", "A machine that spies on you every hour of every day.",
            "I know because I built it.", "We are not alone. We are watching.", "The Machine never sleeps."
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
            using (SolidBrush hi = new SolidBrush(Color.FromArgb(120, 255, 160)))
            using (SolidBrush lo = new SolidBrush(Color.FromArgb(60, 220, 110)))
            using (SolidBrush accent = new SolidBrush(Pal.Yellow))
            {
                g.DrawString(title, Look.Big, hi, mx - ts.Width / 2f, cb.Y + 20f);
                g.DrawString(sub, Look.Mid, lo, mx - ss.Width / 2f, cb.Y + 30f + ts.Height);
                g.DrawString(clock, Look.Mid, lo, mx - cs.Width / 2f, cb.Y + 40f + ts.Height + ss.Height);
                g.DrawString(quote, Look.Small, accent, mx - qs.Width / 2f, cb.Y + 52f + ts.Height + ss.Height + cs.Height);
            }
        }

        // the sign-in hint along the bottom of the displays that have no lock box
        public void DrawBanner(Graphics g)
        {
            string text = "DISPLAY " + (Index + 1) + "   SESSION LOCKED   move the mouse or press any key to sign in   " + Quotes[(Environment.TickCount / 5000) % Quotes.Length];
            SizeF ts = g.MeasureString(text, Look.Small);
            using (SolidBrush strip = new SolidBrush(Color.FromArgb(185, 0, 10, 0)))
            using (SolidBrush accent = new SolidBrush(Pal.Yellow))
            {
                g.FillRectangle(strip, 0, H - 38f, W, 38f);
                g.DrawString(text, Look.Small, accent, (W - ts.Width) / 2f, H - 28f);
            }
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
            using (SolidBrush hb = new SolidBrush(Pal.Green)) g.DrawString(title, Look.Tiny, hb, box.X + pad, box.Y + 8);
            g.SetClip(box);
            for (int i = 0; i < n; i++)
            {
                string line = lines[lines.Count - n + i];
                using (SolidBrush b = new SolidBrush(Pal.OfLine(line)))
                    g.DrawString(line, Look.Term, b, box.X + pad, box.Y + 22 + pad + i * lineH);
            }
            g.ResetClip();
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
