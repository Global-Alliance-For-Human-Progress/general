// Small pictures seen from above: a car (body, windscreen, roof, wheels, lights, shadow), a tree, and the grain that
// makes grass, asphalt and paving look like surfaces instead of flat colour.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace ChargeLock
{
    static class Art
    {
        static Bitmap grain;

        public static Color Lerp(Color a, Color b, float t)
        {
            t = Math.Max(0f, Math.Min(1f, t));
            return Color.FromArgb((int)(a.A + (b.A - a.A) * t), (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }

        public static Color Shade(Color c, float k) { return Color.FromArgb(c.A, Clamp(c.R * k), Clamp(c.G * k), Clamp(c.B * k)); }
        static int Clamp(float v) { return v < 0f ? 0 : v > 255f ? 255 : (int)v; }

        // a tile of fine speckle and soft blotches, light and dark, mostly transparent: laid over a flat colour it gives it a grain
        static Bitmap Grain()
        {
            if (grain != null) return grain;
            const int N = 128;
            Bitmap b = new Bitmap(N, N, PixelFormat.Format32bppArgb);
            Random r = new Random(5);
            using (Graphics g = Graphics.FromImage(b))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                for (int i = 0; i < 46; i++)
                {
                    float x = (float)r.NextDouble() * N, y = (float)r.NextDouble() * N, w = 12f + (float)r.NextDouble() * 34f, h = 12f + (float)r.NextDouble() * 34f;
                    Color c = r.Next(2) == 0 ? Color.FromArgb(13, 255, 255, 255) : Color.FromArgb(17, 0, 0, 0);
                    using (SolidBrush sb = new SolidBrush(c))
                        for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++) g.FillEllipse(sb, x + dx * N - w / 2f, y + dy * N - h / 2f, w, h);
                }
            }
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    int k = r.Next(100);
                    if (k < 30) { Color o = b.GetPixel(x, y); int a = Math.Min(255, o.A + 8 + r.Next(26)); b.SetPixel(x, y, Color.FromArgb(a, 255, 255, 255)); }
                    else if (k < 62) { Color o = b.GetPixel(x, y); int a = Math.Min(255, o.A + 10 + r.Next(34)); b.SetPixel(x, y, Color.FromArgb(a, 0, 0, 0)); }
                }
            grain = b;
            return grain;
        }

        // the grain at this strength (0 to 1) as a brush; the caller disposes it
        public static TextureBrush GrainBrush(float strength)
        {
            Bitmap b = Grain();
            ColorMatrix cm = new ColorMatrix();
            cm.Matrix33 = Math.Max(0f, Math.Min(1f, strength));
            using (ImageAttributes ia = new ImageAttributes())
            {
                ia.SetColorMatrix(cm, ColorMatrixFlag.Default, ColorAdjustType.Bitmap);
                TextureBrush tb = new TextureBrush(b, new Rectangle(0, 0, b.Width, b.Height), ia);
                tb.WrapMode = WrapMode.Tile;
                return tb;
            }
        }

        static GraphicsPath Rounded(float x, float y, float w, float h, float r)
        {
            GraphicsPath p = new GraphicsPath();
            r = Math.Min(r, Math.Min(w, h) / 2f);
            float d = r * 2f;
            p.AddArc(x, y, d, d, 180, 90); p.AddArc(x + w - d, y, d, d, 270, 90); p.AddArc(x + w - d, y + h - d, d, d, 0, 90); p.AddArc(x, y + h - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static readonly Color[] CarColours = {
            Color.FromArgb(188, 192, 198), Color.FromArgb(226, 228, 230), Color.FromArgb(34, 36, 40), Color.FromArgb(60, 82, 120), Color.FromArgb(150, 52, 50),
            Color.FromArgb(104, 108, 114), Color.FromArgb(52, 82, 66), Color.FromArgb(172, 156, 124), Color.FromArgb(214, 216, 220), Color.FromArgb(78, 96, 138)
        };

        // a car from above: the nose points along angDeg (screen degrees, clockwise), L long, W wide
        public static void Car(Graphics g, float cx, float cy, float angDeg, float L, float W, Color paint, float alpha)
        {
            if (alpha <= 0.02f) return;
            if (L < 12f)
            {
                GraphicsState s0 = g.Save();
                g.TranslateTransform(cx, cy); g.RotateTransform(angDeg);
                using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(255 * alpha), paint))) g.FillRectangle(b, -L / 2f, -W / 2f, L, W);
                g.Restore(s0);
                return;
            }
            int a = (int)(255 * Math.Min(1f, alpha));
            SmoothingMode sm = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            GraphicsState st = g.Save();
            // the shadow, on the ground to the lower right of the car
            g.TranslateTransform(cx + L * 0.07f, cy + L * 0.09f); g.RotateTransform(angDeg);
            using (GraphicsPath sp = Rounded(-L / 2f, -W / 2f, L, W, W * 0.35f))
            using (SolidBrush sb = new SolidBrush(Color.FromArgb((int)(85 * alpha), 0, 0, 0))) g.FillPath(sb, sp);
            g.Restore(st);
            st = g.Save();
            g.TranslateTransform(cx, cy); g.RotateTransform(angDeg);
            // wheels, a little proud of the body
            if (L > 24f)
                using (SolidBrush wb = new SolidBrush(Color.FromArgb(a, 14, 14, 16)))
                    foreach (float wx in new float[] { -0.31f, 0.31f }) foreach (float sy in new float[] { -1f, 1f })
                        g.FillRectangle(wb, wx * L - L * 0.085f, sy > 0 ? W / 2f - W * 0.07f : -W / 2f - W * 0.045f, L * 0.17f, W * 0.115f);
            // the body, lit from the middle
            using (GraphicsPath bp = Rounded(-L / 2f, -W / 2f, L, W, W * 0.34f))
            using (LinearGradientBrush lg = new LinearGradientBrush(new RectangleF(-L / 2f, -W / 2f, L, W), Color.Black, Color.Black, 90f))
            {
                ColorBlend cb = new ColorBlend(3);
                cb.Colors = new Color[] { Color.FromArgb(a, Shade(paint, 0.72f)), Color.FromArgb(a, Shade(paint, 1.12f)), Color.FromArgb(a, Shade(paint, 0.70f)) };
                cb.Positions = new float[] { 0f, 0.5f, 1f };
                lg.InterpolationColors = cb;
                g.FillPath(lg, bp);
            }
            // glass: windscreen at the front, rear window at the back, the roof between
            Color glass = Color.FromArgb(a, 22, 30, 38);
            using (SolidBrush gb = new SolidBrush(glass))
            {
                g.FillPolygon(gb, new PointF[] { new PointF(L * 0.12f, -W * 0.40f), new PointF(L * 0.29f, -W * 0.34f), new PointF(L * 0.29f, W * 0.34f), new PointF(L * 0.12f, W * 0.40f) });
                g.FillPolygon(gb, new PointF[] { new PointF(-L * 0.31f, -W * 0.33f), new PointF(-L * 0.19f, -W * 0.38f), new PointF(-L * 0.19f, W * 0.38f), new PointF(-L * 0.31f, W * 0.33f) });
            }
            using (SolidBrush rb = new SolidBrush(Color.FromArgb(a, Shade(paint, 1.06f))))
                g.FillRectangle(rb, -L * 0.19f, -W * 0.39f, L * 0.31f, W * 0.78f);
            if (L > 30f)
            {
                using (SolidBrush mb = new SolidBrush(Color.FromArgb(a, Shade(paint, 0.7f)))) { g.FillRectangle(mb, L * 0.15f, -W / 2f - W * 0.05f, L * 0.06f, W * 0.07f); g.FillRectangle(mb, L * 0.15f, W / 2f - W * 0.02f, L * 0.06f, W * 0.07f); }
                using (SolidBrush hb = new SolidBrush(Color.FromArgb(a, 244, 240, 214))) { g.FillRectangle(hb, L / 2f - L * 0.045f, -W * 0.40f, L * 0.04f, W * 0.2f); g.FillRectangle(hb, L / 2f - L * 0.045f, W * 0.2f, L * 0.04f, W * 0.2f); }
                using (SolidBrush tb = new SolidBrush(Color.FromArgb(a, 190, 30, 30))) { g.FillRectangle(tb, -L / 2f + 0.005f * L, -W * 0.42f, L * 0.035f, W * 0.2f); g.FillRectangle(tb, -L / 2f + 0.005f * L, W * 0.22f, L * 0.035f, W * 0.2f); }
            }
            using (Pen ep = new Pen(Color.FromArgb((int)(120 * alpha), 0, 0, 0), 1f))
            using (GraphicsPath bp2 = Rounded(-L / 2f, -W / 2f, L, W, W * 0.34f)) g.DrawPath(ep, bp2);
            g.Restore(st);
            g.SmoothingMode = sm;
        }

        // a tree from above: a shadow, a dark rim of leaves, lighter clumps
        public static void Tree(Graphics g, float cx, float cy, float r, uint seed, float alpha)
        {
            if (r < 2f) return;
            int a = (int)(255 * alpha);
            float jr = 0.85f + 0.3f * ((seed & 255) / 255f);
            float rr = r * jr;
            int baseG = 78 + (int)((seed >> 8) & 31), baseR = 40 + (int)((seed >> 13) & 15), baseB = 40 + (int)((seed >> 17) & 11);
            using (SolidBrush sb = new SolidBrush(Color.FromArgb((int)(70 * alpha), 0, 0, 0))) g.FillEllipse(sb, cx + rr * 0.35f - rr * 0.95f, cy + rr * 0.45f - rr * 0.85f, rr * 1.9f, rr * 1.7f);
            using (SolidBrush b0 = new SolidBrush(Color.FromArgb(a, (int)(baseR * 0.62f), (int)(baseG * 0.62f), (int)(baseB * 0.62f)))) g.FillEllipse(b0, cx - rr, cy - rr, rr * 2f, rr * 2f);
            using (SolidBrush b1 = new SolidBrush(Color.FromArgb(a, baseR, baseG, baseB))) g.FillEllipse(b1, cx - rr * 0.84f, cy - rr * 0.88f, rr * 1.65f, rr * 1.65f);
            if (rr > 6f)
                using (SolidBrush b2 = new SolidBrush(Color.FromArgb((int)(a * 0.8f), (int)(baseR * 1.25f), (int)(baseG * 1.22f), (int)(baseB * 1.15f))))
                {
                    g.FillEllipse(b2, cx - rr * 0.55f, cy - rr * 0.62f, rr * 0.8f, rr * 0.7f);
                    g.FillEllipse(b2, cx + rr * 0.05f, cy - rr * 0.1f, rr * 0.62f, rr * 0.55f);
                    g.FillEllipse(b2, cx - rr * 0.4f, cy + rr * 0.1f, rr * 0.5f, rr * 0.5f);
                }
        }
    }
}
