// The window: one per display. Each draws its scene into an off-screen picture in the screen's own pixel format
// and puts that on the screen. Step 1: every display is black with the "session locked" message in the top left
// corner, and waking any display locks Windows.
using System;
using System.Collections.Generic;
using System.Globalization;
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
        public static readonly Color Muted = Color.FromArgb(150, 172, 192);
    }

    class Look
    {
        public Font Tiny, Small, Term, Mid, Big;
        public SolidBrush Panel;
        public Pen Border;

        public Look()
        {
            Tiny = new Font("Consolas", 12f, FontStyle.Bold, GraphicsUnit.Pixel);
            Small = new Font("Consolas", 13f, FontStyle.Regular, GraphicsUnit.Pixel);
            Term = new Font("Consolas", 15f, FontStyle.Regular, GraphicsUnit.Pixel);
            Mid = new Font("Consolas", 20f, FontStyle.Regular, GraphicsUnit.Pixel);
            Big = new Font("Consolas", 54f, FontStyle.Bold, GraphicsUnit.Pixel);
            Panel = new SolidBrush(Color.FromArgb(185, 0, 10, 0));
            Border = new Pen(Color.FromArgb(0, 200, 70), 1f);
        }
    }

    abstract class Scene
    {
        public abstract void Step();
        public abstract void Draw(Graphics g);
    }

    // step 1: nothing but black
    class BlankScene : Scene
    {
        public override void Step() { }
        public override void Draw(Graphics g) { g.Clear(Color.Black); }
    }

    class SaverForm : Form
    {
        public readonly Look Look = new Look();
        public readonly int Index;
        public Bitmap Frame;
        public int W, H;
        public DateTime Started = DateTime.UtcNow;
        readonly bool test;
        readonly string shotPath;
        readonly int forced;
        bool shotDone;
        Graphics gf;
        Scene scene, shadow;   // shadow: only when a test forces display 2 on its own, to run what display 1 would have run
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
            scene = (forced >= 0 ? forced : Index) == 0 ? (Scene)new CityScene(this) : new DataScene(this);
            if (forced >= 1 && !live) shadow = new CityScene(this);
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
            if (shadow != null) shadow.Step();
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
            DrawLockBox(gf);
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
            DateTime end = DateTime.UtcNow.AddSeconds(seconds);
            double lastShot = 0; int n = 0;
            string shots = Environment.GetEnvironmentVariable("HL_SHOTS");     // test only: also save a picture at these seconds
            List<double> shotAt = new List<double>(); if (shots != null) foreach (string q in shots.Split(',')) shotAt.Add(double.Parse(q, CultureInfo.InvariantCulture));
            while (DateTime.UtcNow < end)
            {
                Advance();
                double t = (DateTime.UtcNow - Started).TotalSeconds;
                if (shotAt.Count > 0 && t >= shotAt[0]) { DrawFrame(); Frame.Save(path.Replace(".png", "_" + (int)shotAt[0] + ".png"), ImageFormat.Png); shotAt.RemoveAt(0); }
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

        // "session locked", always in the same corner (top left)
        public void DrawLockBox(Graphics g)
        {
            bool cursorOn = (Environment.TickCount / 500) % 2 == 0;
            string title = "SESSION LOCKED" + (cursorOn ? "_" : " ");
            string sub = "move the mouse or press any key to sign in";
            string clock = DateTime.Now.ToString("HH:mm:ss");
            SizeF ts = g.MeasureString(title, Look.Big), ss = g.MeasureString(sub, Look.Mid), cs = g.MeasureString(clock, Look.Mid);
            float w = Math.Max(ts.Width, ss.Width) + 80f;
            float h = ts.Height + ss.Height + cs.Height + 56f;
            RectangleF cb = new RectangleF(36f, 36f, w, h);
            g.FillRectangle(Look.Panel, cb);
            g.DrawRectangle(Look.Border, cb.X, cb.Y, cb.Width, cb.Height);
            float mx = cb.X + cb.Width / 2f;
            using (SolidBrush hi = new SolidBrush(Color.FromArgb(120, 255, 160)))
            using (SolidBrush lo = new SolidBrush(Color.FromArgb(60, 220, 110)))
            {
                g.DrawString(title, Look.Big, hi, mx - ts.Width / 2f, cb.Y + 20f);
                g.DrawString(sub, Look.Mid, lo, mx - ss.Width / 2f, cb.Y + 30f + ts.Height);
                g.DrawString(clock, Look.Mid, lo, mx - cs.Width / 2f, cb.Y + 40f + ts.Height + ss.Height);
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
