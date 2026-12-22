// The look of a suit's heads-up display: glass panels with cut corners and gold brackets, an arc reactor that turns,
// target reticles, tick rings and a hexagon grid. Everything the scenes draw as a frame goes through here, so every
// display looks like it is part of the same piece of equipment.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace ChargeLock
{
    static class Hud
    {
        public static readonly Color Gold = Color.FromArgb(255, 196, 64);
        public static readonly Color Glass = Color.FromArgb(2, 14, 24);
        public static readonly Color Ice = Color.FromArgb(150, 235, 255);

        // the outline of a panel: the top left and the bottom right corner are cut
        static PointF[] Cut(float x, float y, float w, float h, float c)
        {
            c = Math.Min(c, Math.Min(w, h) / 3f);
            return new PointF[] { new PointF(x + c, y), new PointF(x + w, y), new PointF(x + w, y + h - c), new PointF(x + w - c, y + h), new PointF(x, y + h), new PointF(x, y + c) };
        }

        public static void Panel(Graphics g, RectangleF r, Color accent, double alpha) { Panel(g, r.X, r.Y, r.Width, r.Height, accent, alpha, 10f); }
        public static void Panel(Graphics g, RectangleF r, Color accent, double alpha, float cut) { Panel(g, r.X, r.Y, r.Width, r.Height, accent, alpha, cut); }

        public static void Panel(Graphics g, float x, float y, float w, float h, Color accent, double alpha, float cut)
        {
            if (alpha < 0.02 || w < 24f || h < 24f) return;
            PointF[] poly = Cut(x, y, w, h, cut);
            // the glass: dark, a little blue, with a lighter band under the title
            g.FillPolygon(Ink.B(Pal.Af(0.80 * alpha, Glass)), poly);
            g.FillRectangle(Ink.B(Pal.Af(0.10 * alpha, accent)), x + cut, y + 1f, w - cut - 1f, Math.Min(24f, h - 2f));
            g.DrawPolygon(Ink.P(Pal.Af(0.50 * alpha, accent), 1.2f), poly);
            // gold: the two corners that are not cut, the cut itself and a few ticks
            Pen gp = Ink.P(Pal.Af(alpha, Gold), 2f), ap = Ink.P(Pal.Af(alpha, accent), 2f);
            float b = Math.Min(16f, Math.Min(w, h) / 3f);
            g.DrawLines(gp, new PointF[] { new PointF(x + w - b, y), new PointF(x + w, y), new PointF(x + w, y + b) });
            g.DrawLines(gp, new PointF[] { new PointF(x, y + h - b), new PointF(x, y + h), new PointF(x + b, y + h) });
            g.DrawLine(ap, x, y + cut, x + cut, y);
            g.DrawLine(ap, x + w, y + h - cut, x + w - cut, y + h);
            // the ruler along the bottom edge
            float tx = x + cut + 10f;
            for (int i = 0; i < 9 && tx + i * 6f < x + w - cut - 10f; i++)
                g.DrawLine(Ink.P(Pal.Af((i % 4 == 0 ? 0.8 : 0.4) * alpha, accent), 1f), tx + i * 6f, y + h, tx + i * 6f, y + h - (i % 4 == 0 ? 5f : 3f));
            // three small squares, bottom right, like indicator lights
            for (int i = 0; i < 3; i++) g.FillRectangle(Ink.B(Pal.Af((i == 2 ? 0.95 : 0.35) * alpha, i == 2 ? Gold : accent)), x + w - cut - 44f + i * 9f, y + h - 8f, 5f, 5f);
        }

        // the title of a panel: a small hexagon, the text and a rule that ends in slashes
        public static void Title(Graphics g, Font font, string text, Color accent, float x, float y, float w, double alpha)
        {
            Hexagon(g, x + 4f, y + 6f, 4.5f, accent, alpha, true);
            Ink.T(g, text, font, Pal.Af(alpha, accent), x + 14f, y);
            SizeF sz = g.MeasureString(text, font);
            float x0 = x + 22f + sz.Width, x1 = Math.Min(x + w - 52f, x0 + 90f);
            if (x1 - x0 > 20f)
            {
                g.DrawLine(Ink.P(Pal.Af(0.35 * alpha, accent), 1f), x0, y + 6f, x1, y + 6f);
                for (int i = 0; i < 3; i++) g.DrawLine(Ink.P(Pal.Af(0.7 * alpha, accent), 1.2f), x1 + 4f + i * 6f, y + 11f, x1 + 10f + i * 6f, y + 1f);
            }
        }

        public static void Hexagon(Graphics g, float cx, float cy, float r, Color c, double alpha, bool fill)
        {
            PointF[] p = new PointF[6];
            for (int i = 0; i < 6; i++) p[i] = new PointF(cx + r * (float)Math.Cos(i * Math.PI / 3.0), cy + r * (float)Math.Sin(i * Math.PI / 3.0));
            if (fill) g.FillPolygon(Ink.B(Pal.Af(alpha, c)), p); else g.DrawPolygon(Ink.P(Pal.Af(alpha, c), 1.2f), p);
        }

        // a ring of tick marks, a long one every fifth
        public static void Ticks(Graphics g, float cx, float cy, float r, int n, float len, Color c, double alpha, double turn)
        {
            for (int i = 0; i < n; i++)
            {
                double a = turn + i * 2.0 * Math.PI / n;
                float l = i % 5 == 0 ? len : len * 0.55f;
                float ca = (float)Math.Cos(a), sa = (float)Math.Sin(a);
                g.DrawLine(Ink.P(Pal.Af((i % 5 == 0 ? 0.85 : 0.45) * alpha, c), 1f), cx + ca * r, cy + sa * r, cx + ca * (r - l), cy + sa * (r - l));
            }
        }

        // the arc reactor: a glowing core, the coil, rings that turn against each other and a ring of ticks
        public static void Reactor(Graphics g, float cx, float cy, float r, double t, Color accent, double alpha)
        {
            if (alpha < 0.02) return;
            float pulse = (float)(0.85 + 0.15 * Math.Sin(t * 2.6));
            // the glow
            for (int i = 4; i >= 1; i--) { float gr = r * (0.34f + 0.16f * i) * pulse; g.FillEllipse(Ink.B(Pal.Af(0.07 * alpha, accent)), cx - gr, cy - gr, gr * 2f, gr * 2f); }
            // the coil: ten blocks round the core
            for (int i = 0; i < 10; i++)
            {
                double a = i * Math.PI / 5.0 + t * 0.15, a2 = a + Math.PI / 5.0 * 0.62;
                float r0 = r * 0.40f, r1 = r * 0.64f;
                PointF[] q = { new PointF(cx + r0 * (float)Math.Cos(a), cy + r0 * (float)Math.Sin(a)), new PointF(cx + r1 * (float)Math.Cos(a), cy + r1 * (float)Math.Sin(a)), new PointF(cx + r1 * (float)Math.Cos(a2), cy + r1 * (float)Math.Sin(a2)), new PointF(cx + r0 * (float)Math.Cos(a2), cy + r0 * (float)Math.Sin(a2)) };
                g.FillPolygon(Ink.B(Pal.Af(0.55 * alpha, accent)), q);
                g.DrawPolygon(Ink.P(Pal.Af(0.9 * alpha, Ice), 1f), q);
            }
            float cr = r * 0.30f;
            g.FillEllipse(Ink.B(Pal.Af(0.95 * alpha, Color.FromArgb(220, 250, 255))), cx - cr, cy - cr, cr * 2f, cr * 2f);
            g.DrawEllipse(Ink.P(Pal.Af(alpha, accent), 2f), cx - cr, cy - cr, cr * 2f, cr * 2f);
            // the rings: three arcs one way, two the other
            float r2 = r * 0.80f, r3 = r * 0.92f;
            for (int i = 0; i < 3; i++) Gfx.Arc(g, Ink.P(Pal.Af(0.9 * alpha, accent), 2.4f), cx - r2, cy - r2, r2 * 2f, r2 * 2f, (float)(t * 40.0) + i * 120f, 84f);
            for (int i = 0; i < 2; i++) Gfx.Arc(g, Ink.P(Pal.Af(0.9 * alpha, Gold), 1.8f), cx - r3, cy - r3, r3 * 2f, r3 * 2f, -(float)(t * 28.0) + i * 180f, 52f);
            g.DrawEllipse(Ink.P(Pal.Af(0.4 * alpha, accent), 1f), cx - r, cy - r, r * 2f, r * 2f);
            Ticks(g, cx, cy, r * 1.14f, 60, 6f, accent, alpha * 0.9, -t * 0.12);
        }

        // a target: brackets that turn round a spot, and four short cross hairs
        public static void Reticle(Graphics g, float cx, float cy, float r, double t, Color c, double alpha)
        {
            if (alpha < 0.02) return;
            for (int i = 0; i < 4; i++) Gfx.Arc(g, Ink.P(Pal.Af(alpha, c), 2.2f), cx - r, cy - r, r * 2f, r * 2f, (float)(t * 90.0) + i * 90f, 46f);
            float r2 = r * 1.3f;
            for (int i = 0; i < 4; i++)
            {
                double a = i * Math.PI / 2.0;
                g.DrawLine(Ink.P(Pal.Af(0.8 * alpha, Gold), 1.4f), cx + (float)Math.Cos(a) * r * 1.05f, cy + (float)Math.Sin(a) * r * 1.05f, cx + (float)Math.Cos(a) * r2, cy + (float)Math.Sin(a) * r2);
            }
        }

        // the hexagon grid behind everything (drawn once, into a picture)
        public static void HexGrid(Graphics g, int w, int h, float r, Color c, int fine, int strong)
        {
            float dx = r * 1.5f, dy = r * (float)Math.Sqrt(3.0);
            int col = 0;
            for (float x = -r; x < w + r; x += dx, col++)
            {
                int row = 0;
                for (float y = -dy; y < h + dy; y += dy, row++)
                {
                    float cy = y + (col % 2 == 0 ? 0f : dy / 2f);
                    bool bright = (col % 6 == 0 && row % 4 == 0);
                    PointF[] p = new PointF[6];
                    for (int i = 0; i < 6; i++) p[i] = new PointF(x + r * (float)Math.Cos(i * Math.PI / 3.0), cy + r * (float)Math.Sin(i * Math.PI / 3.0));
                    g.DrawPolygon(Ink.P(Color.FromArgb(bright ? strong : fine, c.R, c.G, c.B), 1f), p);
                }
            }
        }
    }
}
