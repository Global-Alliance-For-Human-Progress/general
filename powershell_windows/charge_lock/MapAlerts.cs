// What is happening, called out on the map: a fault, a queue forming, load management holding a station back, a station
// at its peak, a station with every connector in use. Each one rings the station, points a line at it and says what and
// where for a few seconds, so the map is never just dots. On the overview the three busiest stations carry a rank.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;

namespace ChargeLock
{
    class Alert
    {
        public int Site;
        public double T0;
        public string Title, Text;
        public Color Col;
        public float OffX, OffY, W, H;     // where its box sits, relative to the station
        public bool Placed;
    }

    partial class MapScene
    {
        readonly List<Alert> alerts = new List<Alert>();
        readonly Dictionary<int, double> alertCool = new Dictionary<int, double>();
        const double AlertLife = 9.0;
        readonly List<int> labelSites = new List<int>();     // the busiest stations, the ones that get a label (kept steady for a while, so labels do not jump)
        readonly Dictionary<int, int> labelSide = new Dictionary<int, int>();
        double nextTop;

        void StepAlerts()
        {
            double now = Secs();
            alerts.RemoveAll(delegate (Alert a) { return now - a.T0 > AlertLife; });
            if (now < nextTop) return;
            nextTop = now + 2.0;
            const int N = 8;
            int[] best = new int[N]; double[] bs = new double[N];
            for (int k = 0; k < N; k++) { best[k] = -1; bs[k] = -1.0; }
            for (int i = 0; i < s.Sites.Length; i++)
            {
                Site st = s.Sites[i];
                if (st.X < vx0 || st.X > vx1 || st.Y < vy0 || st.Y > vy1) continue;
                double sc = st.LoadKw + st.QN * 30.0;
                for (int k = 0; k < N; k++)
                    if (sc > bs[k]) { for (int j = N - 1; j > k; j--) { bs[j] = bs[j - 1]; best[j] = best[j - 1]; } bs[k] = sc; best[k] = i; break; }
            }
            // a station keeps its label while it stays among the best eight; the rest of the five come from the top
            List<int> keep = new List<int>();
            foreach (int i in labelSites) if (Array.IndexOf(best, i) >= 0) keep.Add(i);
            for (int k = 0; k < N && keep.Count < 5; k++) if (best[k] >= 0 && !keep.Contains(best[k])) keep.Add(best[k]);
            keep.Sort(delegate (int a, int b) { return (s.Sites[b].LoadKw + s.Sites[b].QN * 30.0).CompareTo(s.Sites[a].LoadKw + s.Sites[a].QN * 30.0); });
            labelSites.Clear(); labelSites.AddRange(keep);
        }

        // a label that finds room: to the right of a station, else the left, else above or below; nothing if there is none
        bool Label(Graphics g, string text, Font font, Color col, PointF p, float r, string chip, int key)
        {
            float cw = chip.Length > 0 ? 18f : 0f;
            SizeF sz = g.MeasureString(text, font);
            float w = sz.Width + cw + 6f, h = 16f;
            float[][] cand = {
                new float[] { r + 6f, -h / 2f }, new float[] { -r - 6f - w, -h / 2f }, new float[] { -w / 2f, -r - h - 4f }, new float[] { -w / 2f, r + 4f },
                new float[] { r + 6f, -h - 8f }, new float[] { r + 6f, 8f }, new float[] { -r - 6f - w, -h - 8f }, new float[] { -r - 6f - w, 8f } };
            int first; labelSide.TryGetValue(key, out first);
            for (int n = 0; n < cand.Length; n++)
            {
                float[] o = cand[(first + n) % cand.Length];
                RectangleF rc = new RectangleF(p.X + o[0], p.Y + o[1], w, h);
                if (rc.Left < 6f || rc.Right > W - 6f || rc.Top < 6f || rc.Bottom > H - 6f) continue;
                bool free = true;
                foreach (RectangleF t in taken) if (t.IntersectsWith(rc)) { free = false; break; }
                if (!free) continue;
                labelSide[key] = (first + n) % cand.Length;
                taken.Add(new RectangleF(rc.X - 3f, rc.Y - 3f, rc.Width + 6f, rc.Height + 6f));
                g.FillRectangle(Ink.B(Pal.Af(0.70, Pal.Black)), rc);
                if (chip.Length > 0)
                {
                    g.FillRectangle(Ink.B(Hud.Gold), rc.X, rc.Y, 14f, h);
                    Ink.C(g, chip, look.Tiny, Pal.Black, rc.X + 7f, rc.Y + 1f);
                }
                Ink.T(g, text, font, col, rc.X + cw, rc.Y + 1f);
                return true;
            }
            return false;
        }

        // the busiest stations of the country: a calm ring and a numbered label, as many as there is room for
        void DrawAlerts(Graphics g)
        {
            double now = Secs();
            float ms = Ms();
            if (cur != null && cur.Kind == VAll && zn < 3f)
                for (int k = 0; k < labelSites.Count; k++)
                {
                    Site st = s.Sites[labelSites[k]];
                    PointF p = S(st.X, st.Y);
                    if (!On(p, 40f)) continue;
                    float pulse = (float)(0.5 + 0.5 * Math.Sin(now * 2.4 + k));
                    float r = (12f + 1.8f * (float)Math.Sqrt(st.Cn.Length)) * ms + 2f * pulse;
                    g.DrawEllipse(Ink.P(Pal.Af(0.85, Hud.Gold), 1.6f), p.X - r, p.Y - r, r * 2f, r * 2f);
                    Label(g, Clip(st.Title, 22) + "  " + Ui.Kw(st.LoadKw), look.Tiny, Pal.Pale, p, r, (k + 1).ToString(), st.Cn.Length * 1000 + labelSites[k]);
                }
            // what is happening now
            foreach (Alert a in alerts)
            {
                Site st = s.Sites[a.Site];
                PointF p = S(st.X, st.Y);
                if (!On(p, 30f)) continue;
                double age = now - a.T0;
                float al = (float)(Pal.Smooth((float)(age / 0.5)) * (1.0 - Pal.Smooth((float)((age - (AlertLife - 1.2)) / 1.2))));
                if (al < 0.03f) continue;
                g.DrawEllipse(Ink.P(Pal.Af(al, a.Col), 2f), p.X - 13f * ms, p.Y - 13f * ms, 26f * ms, 26f * ms);
            }
        }
    }
}