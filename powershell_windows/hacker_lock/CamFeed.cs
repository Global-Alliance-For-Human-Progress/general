// A live camera. A street or a square seen from above the crowd, with a lot of people walking through it, the
// way the Machine sees them: a box on every face, a number for each, white for the irrelevant, yellow for
// the relevant, red for the threat, and one person picked out and followed.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace HackerLock
{
    class Person
    {
        public float X, D, Speed, Phase, Height, Bob;   // x across (0 to 1), depth (0 far, 1 near)
        public int Dir, Kind;                           // Kind 0 irrelevant, 1 relevant, 2 the one being followed
        public Color Shirt, Pants, Skin;
        public string Number;
        public bool Bag, Hat;
        public float Reveal;                            // the face box appears as the Machine gets to the face
    }

    class CamView
    {
        public readonly int Id, W, H;
        public readonly List<Person> People = new List<Person>();
        public Person Subject;
        public readonly List<PointF> Trail = new List<PointF>();
        public string Place = "";
        readonly Random rnd;
        readonly float horizon;
        readonly Bitmap bg;
        readonly int style;
        float scan;
        double trailT;

        public CamView(int w, int h, int id, string place, int crowd, bool subject, int seed, Look look)
        {
            W = w; H = h; Id = id; Place = place;
            rnd = new Random(seed);
            style = rnd.Next(3);
            horizon = h * (style == 1 ? 0.34f : 0.42f);
            bg = BuildBackground();
            for (int i = 0; i < crowd; i++) People.Add(NewPerson(false));
            if (subject)
            {
                Subject = NewPerson(true);
                Subject.Kind = 2; Subject.D = 0.55f + (float)rnd.NextDouble() * 0.25f; Subject.X = 0.15f + (float)rnd.NextDouble() * 0.7f;
                People.Add(Subject);
            }
            int relevant = Math.Max(1, crowd / 18);
            for (int i = 0; i < relevant; i++) People[rnd.Next(crowd)].Kind = 1;
            People.Sort(delegate (Person a, Person b) { return a.D.CompareTo(b.D); });
        }

        static readonly Color[] Shirts = {
            Color.FromArgb(90, 40, 40), Color.FromArgb(40, 60, 95), Color.FromArgb(60, 80, 60), Color.FromArgb(110, 100, 80), Color.FromArgb(70, 70, 75),
            Color.FromArgb(120, 70, 50), Color.FromArgb(50, 50, 90), Color.FromArgb(140, 140, 145), Color.FromArgb(40, 40, 42), Color.FromArgb(150, 110, 60)
        };
        static readonly Color[] Skins = { Color.FromArgb(215, 175, 145), Color.FromArgb(180, 135, 105), Color.FromArgb(125, 90, 70), Color.FromArgb(235, 200, 170), Color.FromArgb(90, 65, 50) };

        Person NewPerson(bool subject)
        {
            Person p = new Person();
            p.D = (float)Math.Pow(rnd.NextDouble(), 0.8) * 0.92f + 0.06f;
            p.X = (float)rnd.NextDouble();
            p.Dir = rnd.Next(2) == 0 ? 1 : -1;
            p.Speed = 0.008f + (float)rnd.NextDouble() * 0.012f;
            p.Phase = (float)rnd.NextDouble() * 6.28f;
            p.Height = 0.8f + (float)rnd.NextDouble() * 0.3f;
            p.Shirt = Shirts[rnd.Next(Shirts.Length)]; p.Pants = Shirts[rnd.Next(Shirts.Length)]; p.Skin = Skins[rnd.Next(Skins.Length)];
            p.Number = rnd.Next(100, 999) + "-" + rnd.Next(10, 99) + "-" + rnd.Next(1000, 9999);
            p.Bag = rnd.Next(4) == 0; p.Hat = rnd.Next(7) == 0;
            p.Reveal = subject ? 1f : (float)rnd.NextDouble() * 1.4f - 0.4f;
            return p;
        }

        // ------------------------------------------------------------------ the place

        Bitmap BuildBackground()
        {
            Bitmap b = new Bitmap(W, H, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(b))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (LinearGradientBrush sky = new LinearGradientBrush(new RectangleF(0, 0, W, horizon + 1), Color.FromArgb(34, 42, 52), Color.FromArgb(70, 80, 88), LinearGradientMode.Vertical)) g.FillRectangle(sky, 0, 0, W, horizon + 1);
                using (LinearGradientBrush ground = new LinearGradientBrush(new RectangleF(0, horizon, W, H - horizon + 1), Color.FromArgb(78, 84, 86), Color.FromArgb(44, 48, 50), LinearGradientMode.Vertical)) g.FillRectangle(ground, 0, horizon, W, H - horizon + 1);
                float vx = W * (0.35f + (float)rnd.NextDouble() * 0.3f);
                // buildings along the far edge and (in a street) down both sides
                float x = -20;
                while (x < W)
                {
                    float bw = W * (0.04f + (float)rnd.NextDouble() * 0.09f), bh = horizon * (0.25f + (float)rnd.NextDouble() * (style == 1 ? 0.5f : 0.9f));
                    int shade = 40 + rnd.Next(40);
                    using (SolidBrush fill = new SolidBrush(Color.FromArgb(shade, shade + 4, shade + 10))) g.FillRectangle(fill, x, horizon - bh, bw, bh);
                    using (SolidBrush win = new SolidBrush(Color.FromArgb(60, 190, 190, 140)))
                        for (float wy = horizon - bh + 6; wy < horizon - 8; wy += 12)
                            for (float wx = x + 5; wx < x + bw - 6; wx += 11) if (rnd.Next(3) != 0) g.FillRectangle(win, wx, wy, 5, 6);
                    x += bw + 2;
                }
                if (style != 1)
                {
                    // the street: walls leaning in on either side
                    PointF[] left = { new PointF(0, horizon - horizon * 0.9f), new PointF(vx - W * 0.18f, horizon - horizon * 0.25f), new PointF(vx - W * 0.18f, horizon), new PointF(0, H) };
                    PointF[] right = { new PointF(W, horizon - horizon * 0.9f), new PointF(vx + W * 0.18f, horizon - horizon * 0.25f), new PointF(vx + W * 0.18f, horizon), new PointF(W, H) };
                    using (SolidBrush wall = new SolidBrush(Color.FromArgb(70, 38, 42, 48))) { g.FillPolygon(wall, left); g.FillPolygon(wall, right); }
                }
                // paving and lines running to the vanishing point
                using (Pen lines = new Pen(Color.FromArgb(40, 200, 210, 215), 1f))
                {
                    for (int i = -8; i <= 8; i++) g.DrawLine(lines, vx + i * 14f, horizon, vx + i * W * 0.16f, H);
                    for (int i = 1; i < 9; i++) { float y = horizon + (H - horizon) * (float)Math.Pow(i / 9.0, 1.8); g.DrawLine(lines, 0, y, W, y); }
                }
                // lamp posts
                using (Pen post = new Pen(Color.FromArgb(150, 20, 22, 24), 3f))
                    for (int i = 0; i < 5; i++)
                    {
                        float d = (float)Math.Pow((i + 1) / 5.0, 1.5), px = vx + (i % 2 == 0 ? -1 : 1) * W * (0.08f + 0.36f * d), py = horizon + (H - horizon) * d;
                        g.DrawLine(post, px, py, px, py - (H - horizon) * 0.4f * (0.3f + d * 0.7f));
                    }
            }
            return b;
        }

        // ------------------------------------------------------------------ people

        public void Step(float dt, double now)
        {
            scan += dt * 0.35f; if (scan > 1.3f) scan = -0.1f;
            foreach (Person p in People)
            {
                p.X += p.Dir * p.Speed * dt * (0.5f + p.D);
                p.Phase += dt * (5f + p.D * 3f);
                p.Reveal += dt * 0.35f;
                if (p.X > 1.06f) { p.X = -0.06f; p.Reveal = 0f; }
                if (p.X < -0.06f) { p.X = 1.06f; p.Reveal = 0f; }
            }
            if (Subject != null)
            {
                if (Subject.X > 0.92f) Subject.Dir = -1; if (Subject.X < 0.08f) Subject.Dir = 1;
                trailT += dt;
                if (trailT > 0.25)
                {
                    trailT = 0;
                    Trail.Add(new PointF(Subject.X, Subject.D));
                    if (Trail.Count > 40) Trail.RemoveAt(0);
                }
            }
        }

        public void Draw(Graphics g, Rectangle r, bool detailed, Color subjectColor, string subjectLabel, Look look, double nowS)
        {
            GraphicsState st = g.Save();
            g.SetClip(r);
            g.TranslateTransform(r.X, r.Y);
            g.CompositingMode = CompositingMode.SourceCopy;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.DrawImage(bg, new Rectangle(0, 0, r.Width, r.Height), 0, 0, W, H, GraphicsUnit.Pixel);
            g.CompositingMode = CompositingMode.SourceOver;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float sx = r.Width / (float)W, sy = r.Height / (float)H;

            // people, far ones first
            foreach (Person p in People)
            {
                float h = (H * 0.085f + H * 0.42f * p.D) * p.Height * sy;
                float x = p.X * r.Width, y = (horizon + (H - horizon) * p.D) * sy;
                DrawPerson(g, p, x, y, h);
            }
            // a cool tint, like a security camera
            using (SolidBrush tint = new SolidBrush(Color.FromArgb(34, 60, 120, 150))) g.FillRectangle(tint, 0, 0, r.Width, r.Height);

            // the Machine's boxes
            foreach (Person p in People)
            {
                float h = (H * 0.085f + H * 0.42f * p.D) * p.Height * sy;
                if (h < 22f || p.Reveal < 0f) continue;
                float x = p.X * r.Width, y = (horizon + (H - horizon) * p.D) * sy;
                float head = h * 0.17f, hy = y - h * 0.9f, bs = head * 1.9f;
                RectangleF box = new RectangleF(x - bs / 2f, hy - bs / 2f, bs, bs);
                Color c = p.Kind == 2 ? subjectColor : p.Kind == 1 ? Color.FromArgb(255, 210, 60) : Color.FromArgb(185, 235, 240, 245);
                float appear = Math.Min(1f, p.Reveal * 3f);
                float grow = 1f + (1f - appear) * 0.8f;
                RectangleF b2 = new RectangleF(x - bs * grow / 2f, hy - bs * grow / 2f, bs * grow, bs * grow);
                using (Pen pen = new Pen(Color.FromArgb((int)(c.A * appear), c.R, c.G, c.B), p.Kind == 2 ? 2.4f : 1.1f)) g.DrawRectangle(pen, b2.X, b2.Y, b2.Width, b2.Height);
                if (detailed && p.Reveal > 0.4f && (p.Kind > 0 || h > 150f))
                {
                    string lab = p.Kind == 2 ? subjectLabel : p.Kind == 1 ? "RELEVANT" : "IRRELEVANT";
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(220, c.R, c.G, c.B))) g.DrawString(lab, look.Tiny, b, b2.X, b2.Y - 15f);
                    if (p.Kind != 0) using (SolidBrush b = new SolidBrush(Color.FromArgb(200, c.R, c.G, c.B))) g.DrawString(p.Number, look.Tiny, b, b2.X, b2.Bottom + 2f);
                }
            }
            // the trail of the one being followed
            if (Subject != null && Trail.Count > 1)
            {
                PointF[] pts = new PointF[Trail.Count];
                for (int i = 0; i < pts.Length; i++) pts[i] = new PointF(Trail[i].X * r.Width, (horizon + (H - horizon) * Trail[i].Y) * sy - (H * 0.085f + H * 0.42f * Trail[i].Y) * 0.05f * sy);
                using (Pen tp = new Pen(Color.FromArgb(170, subjectColor), 2f)) g.DrawLines(tp, pts);
            }
            // a scan band and grain
            float by = scan * r.Height;
            using (LinearGradientBrush band = new LinearGradientBrush(new RectangleF(0, by - 60, r.Width, 61), Color.FromArgb(0, 150, 220, 255), Color.FromArgb(40, 150, 220, 255), LinearGradientMode.Vertical)) g.FillRectangle(band, 0, by - 60, r.Width, 60);
            g.SmoothingMode = SmoothingMode.None;
            Random n = new Random((int)(nowS * 30));
            using (SolidBrush grain = new SolidBrush(Color.FromArgb(60, 255, 255, 255)))
                for (int i = 0; i < (detailed ? 90 : 25); i++) g.FillRectangle(grain, n.Next(r.Width), n.Next(r.Height), 2, 1);
            if (n.Next(40) == 0) using (SolidBrush glitch = new SolidBrush(Color.FromArgb(50, 255, 255, 255))) g.FillRectangle(glitch, 0, n.Next(r.Height), r.Width, 2 + n.Next(4));
            g.Restore(st);
        }

        static void DrawPerson(Graphics g, Person p, float x, float y, float h)
        {
            if (h < 5f) return;
            float swing = (float)Math.Sin(p.Phase) * h * 0.13f;
            float bob = (float)Math.Abs(Math.Sin(p.Phase)) * h * 0.015f;
            y -= bob;
            using (SolidBrush sh = new SolidBrush(Color.FromArgb(70, 0, 0, 0))) g.FillEllipse(sh, x - h * 0.22f, y - h * 0.03f, h * 0.44f, h * 0.07f);
            float hipY = y - h * 0.48f, shY = y - h * 0.82f;
            using (Pen leg = new Pen(p.Pants, Math.Max(1.5f, h * 0.075f)))
            {
                leg.StartCap = LineCap.Round; leg.EndCap = LineCap.Round;
                g.DrawLine(leg, x - h * 0.04f, hipY, x - h * 0.04f + swing, y);
                g.DrawLine(leg, x + h * 0.04f, hipY, x + h * 0.04f - swing, y);
            }
            using (Pen arm = new Pen(Color.FromArgb(Math.Max(0, p.Shirt.R - 15), Math.Max(0, p.Shirt.G - 15), Math.Max(0, p.Shirt.B - 15)), Math.Max(1.5f, h * 0.06f)))
            {
                arm.StartCap = LineCap.Round; arm.EndCap = LineCap.Round;
                g.DrawLine(arm, x - h * 0.12f, shY + h * 0.03f, x - h * 0.12f - swing * 0.6f, hipY + h * 0.02f);
                g.DrawLine(arm, x + h * 0.12f, shY + h * 0.03f, x + h * 0.12f + swing * 0.6f, hipY + h * 0.02f);
            }
            using (SolidBrush torso = new SolidBrush(p.Shirt)) g.FillRectangle(torso, x - h * 0.125f, shY, h * 0.25f, hipY - shY + h * 0.03f);
            if (p.Bag) using (SolidBrush bag = new SolidBrush(Color.FromArgb(30, 30, 30))) g.FillRectangle(bag, x + h * 0.1f, hipY - h * 0.1f, h * 0.1f, h * 0.14f);
            float hd = h * 0.16f;
            using (SolidBrush head = new SolidBrush(p.Skin)) g.FillEllipse(head, x - hd / 2f, shY - hd * 1.05f, hd, hd * 1.1f);
            if (p.Hat) using (SolidBrush hat = new SolidBrush(Color.FromArgb(35, 35, 40))) g.FillRectangle(hat, x - hd * 0.55f, shY - hd * 1.05f, hd * 1.1f, hd * 0.35f);
            else using (SolidBrush hair = new SolidBrush(Color.FromArgb(40, 30, 25))) g.FillEllipse(hair, x - hd / 2f, shY - hd * 1.05f, hd, hd * 0.55f);
        }

        public Rectangle FaceRect(Rectangle r)
        {
            return r;
        }
    }
}
