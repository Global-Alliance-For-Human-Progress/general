// God's Eye, the side panel: the target's face as a measured mesh, who they are, and the trail of data (phone, card,
// border, boarding, hotel) that the search follows from place to place on the globe. No camera pictures anywhere:
// the Machine finds people through what they leave behind, and every record here is made up.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;

namespace HackerLock
{
    class TargetPanel
    {
        readonly Look look;
        readonly int Wd, Ht;
        readonly Random rnd = new Random(Guid.NewGuid().GetHashCode());
        readonly uint faceSeed;
        public readonly string TargetName, Alias;
        public readonly float SideW;

        static readonly string[] First = { "MARCUS", "ELENA", "DOMINIC", "SOFIA", "KENJI", "AMARA", "LUCAS", "NADIA", "VIKTOR", "IRENE", "TOMAS", "LEILA", "RAFAEL", "MEI" };
        static readonly string[] Last = { "VARGA", "OKAFOR", "MORENO", "HALLORAN", "TANAKA", "BRANDT", "SOUZA", "KOVAC", "ADEYEMI", "LINDQVIST", "REYES", "ARDEN" };

        public TargetPanel(Look look, int w, int h)
        {
            this.look = look; Wd = w; Ht = h;
            faceSeed = (uint)rnd.Next(1, int.MaxValue);
            TargetName = First[rnd.Next(First.Length)] + " " + Last[rnd.Next(Last.Length)];
            Alias = Last[rnd.Next(Last.Length)].Substring(0, 3) + "-" + rnd.Next(100, 999);
            SideW = Math.Min(560f, Wd * 0.30f);
        }

        static uint Mix(uint x) { x ^= x >> 16; x *= 0x7feb352dU; x ^= x >> 15; x *= 0x846ca68bU; x ^= x >> 16; return x; }
        static float Rf(uint seed, int k) { return (Mix(seed * 2654435761U + (uint)k * 0x9E3779B9U + 12345U) & 0xFFFFFF) / (float)0x1000000; }
        static Color C(int r, int g, int b) { return Color.FromArgb(r, g, b); }
        static Color C(int a, int r, int g, int b) { return Color.FromArgb(a, r, g, b); }
        static float Smooth(float x) { x = Math.Max(0f, Math.Min(1f, x)); return x * x * (3f - 2f * x); }

        // shown: how many records have been found so far; part: how far into the newest one (0 to 1)
        public void Draw(Graphics g, double t, int shown, float part, string[] when, string[] what, string[] where, float conf, bool located, string lastSeen)
        {
            float x = 36f, w = SideW;
            float y = 36f + 232f;
            using (SolidBrush b = new SolidBrush(Pal.Pale)) g.DrawString("GOD'S EYE", look.Big, b, x - 2f, y);
            float y2 = y + 66f;
            using (SolidBrush b = new SolidBrush(Pal.Green)) g.DrawString("EVERY PHONE  //  EVERY CARD  //  EVERY BORDER  //  EVERY SATELLITE", look.Tiny, b, x, y2);
            float fy = y2 + 22f, fh = Math.Max(190f, Math.Min(300f, Ht - 780f));
            RectangleF fr = new RectangleF(x, fy, w, fh);
            using (SolidBrush bg = new SolidBrush(C(150, 0, 14, 20))) g.FillRectangle(bg, fr);
            using (Pen p = new Pen(C(150, 90, 230, 255), 1f)) g.DrawRectangle(p, fr.X, fr.Y, fr.Width, fr.Height);
            using (SolidBrush b = new SolidBrush(C(90, 230, 255))) g.DrawString("TARGET  //  " + (located ? "LOCATED" : "BEING TRACED"), look.Tiny, b, fr.X + 10, fr.Y + 8);
            DrawFace(g, new RectangleF(fr.X + w * 0.5f - fh * 0.27f, fr.Y + 26f, fh * 0.54f, fh - 36f), t);
            float ty = fr.Bottom + 8f;
            string[] rows = { "NAME       " + TargetName, "ALIAS      " + Alias, "LAST SEEN  " + lastSeen };
            for (int i = 0; i < rows.Length; i++)
                using (SolidBrush b = new SolidBrush(i == 2 && located ? Pal.Red : Pal.Pale)) g.DrawString(rows[i], look.Term, b, x, ty + i * 21f);
            // the trail of records, newest at the bottom
            const int Rows = 6;
            float rowH = 34f, listTop = Ht - 36f - 52f - Rows * rowH;
            using (SolidBrush b = new SolidBrush(Pal.Green)) g.DrawString("DATA TRAIL", look.Tiny, b, x, listTop - 18f);
            int first = Math.Max(0, shown - Rows);
            for (int i = first; i < shown; i++)
            {
                float ry = listTop + (i - first) * rowH;
                bool newest = i == shown - 1;
                float a = newest ? Smooth(part * 3f) : 1f;
                using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(255 * a), newest ? Pal.Yellow : Pal.Pale)))
                {
                    g.DrawString(when[i] + "  " + what[i], look.Tiny, b, x, ry);
                }
                using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(190 * a), Pal.Muted))) g.DrawString("   " + where[i], look.Tiny, b, x, ry + 15f);
            }
            // how sure the Machine is that this is the same person
            float by = Ht - 36f - 12f;
            using (SolidBrush b = new SolidBrush(Pal.Green)) g.DrawString("IDENTITY CONFIDENCE  " + (conf * 100f).ToString("0.0", CultureInfo.InvariantCulture) + "%", look.Tiny, b, x, by - 18f);
            using (SolidBrush b = new SolidBrush(C(70, 255, 255, 255))) g.FillRectangle(b, x, by, w, 5f);
            using (SolidBrush b = new SolidBrush(located ? Pal.Red : Pal.Green)) g.FillRectangle(b, x, by, w * Math.Max(0f, Math.Min(1f, conf)), 5f);
        }

        // the target's face as a measured mesh
        void DrawFace(Graphics g, RectangleF r, double t)
        {
            float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f;
            float a = r.Width * (0.40f + 0.06f * Rf(faceSeed, 1)), bb = r.Height * (0.44f + 0.03f * Rf(faceSeed, 2));
            float eyeW = a * (0.34f + 0.08f * Rf(faceSeed, 3)), eyeY = cy - bb * 0.12f, eyeX = a * (0.42f + 0.1f * Rf(faceSeed, 4));
            float noseL = bb * (0.28f + 0.1f * Rf(faceSeed, 5)), mouthY = cy + bb * (0.46f + 0.08f * Rf(faceSeed, 6)), mouthW = a * (0.46f + 0.1f * Rf(faceSeed, 7));
            Color mesh = C(150, 90, 230, 255), dot = C(255, 150, 255, 235);
            List<PointF> pts = new List<PointF>();
            // the jaw and the brow line
            for (int i = 0; i <= 16; i++)
            {
                double th = Math.PI * (i / 16.0);
                float jx = cx + (float)Math.Cos(th) * a, jy = cy + (float)Math.Sin(th) * bb * (th > 0.2 && th < 2.94 ? 1f : 0.9f) - bb * 0.02f;
                pts.Add(new PointF(jx, jy));
            }
            for (int i = 1; i < 16; i++) pts.Add(new PointF(cx + (float)Math.Cos(Math.PI + Math.PI * i / 16.0) * a * 0.96f, cy - (float)Math.Sin(Math.PI * i / 16.0) * bb * 0.98f));
            PointF le = new PointF(cx - eyeX, eyeY), re = new PointF(cx + eyeX, eyeY), nt = new PointF(cx, eyeY + noseL), ml = new PointF(cx - mouthW / 2f, mouthY), mr = new PointF(cx + mouthW / 2f, mouthY);
            PointF nl = new PointF(cx - a * 0.2f, eyeY + noseL + bb * 0.04f), nr = new PointF(cx + a * 0.2f, eyeY + noseL + bb * 0.04f), mu = new PointF(cx, mouthY - bb * 0.05f), md = new PointF(cx, mouthY + bb * 0.08f);
            PointF bl = new PointF(cx - eyeX, eyeY - bb * 0.18f), br = new PointF(cx + eyeX, eyeY - bb * 0.18f), ch = new PointF(cx, cy + bb * 0.98f), nb = new PointF(cx, eyeY);
            PointF[] key = { le, re, nt, ml, mr, nl, nr, mu, md, bl, br, ch, nb, new PointF(le.X - eyeW / 2f, le.Y), new PointF(le.X + eyeW / 2f, le.Y), new PointF(re.X - eyeW / 2f, re.Y), new PointF(re.X + eyeW / 2f, re.Y) };
            foreach (PointF k in key) pts.Add(k);
            using (Pen p = new Pen(mesh, 1f))
            {
                // the mesh: every key point to its neighbours
                for (int i = 0; i < pts.Count; i++)
                    for (int j = i + 1; j < pts.Count; j++)
                    {
                        float dx = pts[i].X - pts[j].X, dy = pts[i].Y - pts[j].Y;
                        if (dx * dx + dy * dy < a * a * 0.17f && ((i + j) % 3 != 0)) g.DrawLine(p, pts[i], pts[j]);
                    }
                g.DrawEllipse(p, cx - a, cy - bb, a * 2f, bb * 2f);
                g.DrawEllipse(p, le.X - eyeW / 2f, le.Y - eyeW * 0.2f, eyeW, eyeW * 0.4f);
                g.DrawEllipse(p, re.X - eyeW / 2f, re.Y - eyeW * 0.2f, eyeW, eyeW * 0.4f);
            }
            using (SolidBrush b = new SolidBrush(dot)) foreach (PointF k in pts) g.FillEllipse(b, k.X - 1.8f, k.Y - 1.8f, 3.6f, 3.6f);
            // the scan across the face
            float sy = r.Y + (float)((t * 0.7) % 1.0) * r.Height;
            using (Pen p = new Pen(C(200, 255, 255, 255), 1.4f)) g.DrawLine(p, r.X - 10, sy, r.Right + 10, sy);
            using (SolidBrush b = new SolidBrush(C(120, 90, 230, 255)))
            {
                g.DrawString("IPD " + (58f + 8f * Rf(faceSeed, 3)).ToString("0.0", CultureInfo.InvariantCulture) + " MM", look.Tiny, b, r.Right - 6f, eyeY - 6f);
                g.DrawString("JAW " + (0.7f + 0.2f * Rf(faceSeed, 1)).ToString("0.00", CultureInfo.InvariantCulture), look.Tiny, b, r.Right - 6f, cy + bb * 0.7f);
                g.DrawString("NOSE " + (noseL / bb).ToString("0.00", CultureInfo.InvariantCulture), look.Tiny, b, r.X - 78f, eyeY + noseL * 0.6f);
            }
        }
    }
}
