// Charge Lock only: the graph laid out on a map of Switzerland and its neighbours (real charging
// locations, motorways, charge points circling each location, cars driving between them). It plugs
// into the shared SaverForm through partial methods.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;

namespace Lock
{
    // A car on its way along a motorway link from one location to the next.
    class Car
    {
        public int From, To;
        public float T, V;   // progress along the link (0..1) and speed in pixels per frame
    }

    partial class SaverForm
    {
        // ---- Charge Lock: the graph laid out on a map of Switzerland and its neighbours ----
        static readonly Color Muted = Color.FromArgb(150, 172, 192);
        readonly List<int[]> roads = new List<int[]>();
        readonly Dictionary<int, List<int>> roadAdj = new Dictionary<int, List<int>>();
        readonly List<Car> cars = new List<Car>();
        float mapK, mapX0, mapY0, mapTop, mapBottom;
        double vLon0, vLat1;
        PointF[] mapOutline;
        readonly List<PointF[]> mapLakes = new List<PointF[]>();
        readonly List<PointF[]> mapLands = new List<PointF[]>();
        int leafTotal, lineThin;
        readonly int[] liveByCountry = new int[6];
        double liveMw;

        PointF Proj(double lon, double lat)
        {
            return new PointF(mapX0 + (float)((lon - vLon0) * 0.684) * mapK, mapY0 + (float)(vLat1 - lat) * mapK);
        }

        partial void NewOrbit(Subject s)
        {
            Site st = null;
            if (s.Kind == 0 && s.Site >= 3 && s.Site < subjects.Count && subjects[s.Site].Kind == 1)
            {
                st = Swiss.Sites[subjects[s.Site].Id];
                s.Name = st.Code + "-" + s.Id;
                s.Country = st.Country;
            }
            float big = st != null && st.Count >= 6 ? 1.5f : 1f;
            s.Ra = mapK * (0.022f + (float)rnd.NextDouble() * 0.034f) * big;
            s.Rb = s.Ra * (0.6f + (float)rnd.NextDouble() * 0.4f);
            s.Sp = (0.004f + (float)rnd.NextDouble() * 0.012f) * (rnd.Next(2) == 0 ? 1 : -1);
            s.Ph = (float)(rnd.NextDouble() * 6.28);
        }

        partial void BuildEvMap(bool main)
        {
            float regionW = gx1 - gx0, regionH = Height - 215;
            // The view always spans the same latitudes; how much of east and west it shows follows the shape of the screen.
            const double latSpan = 3.7, latMin = 44.95;
            double lonSpan = Math.Max(5.6, Math.Min(10.6, latSpan * (regionW / regionH) / 0.684));
            mapK = (float)Math.Min(regionW / (lonSpan * 0.684), regionH / latSpan) * 0.97f;
            mapX0 = gx0 + (regionW - (float)(lonSpan * 0.684) * mapK) / 2f;
            mapY0 = 108 + (regionH - (float)latSpan * mapK) / 2f;
            vLon0 = Math.Max(2.6, Math.Min(13.4 - lonSpan, 8.2 - lonSpan / 2));
            vLat1 = latMin + latSpan;
            mapTop = 118; mapBottom = 108 + regionH - 6;

            mapOutline = new PointF[Swiss.Outline.Length];
            for (int i = 0; i < mapOutline.Length; i++) mapOutline[i] = Proj(Swiss.Outline[i][0], Swiss.Outline[i][1]);
            mapLakes.Clear();
            foreach (double[][] lake in Swiss.Lakes)
            {
                PointF[] pts = new PointF[lake.Length];
                for (int i = 0; i < pts.Length; i++) pts[i] = Proj(lake[i][0], lake[i][1]);
                mapLakes.Add(pts);
            }
            mapLands.Clear();
            foreach (Land land in Swiss.Neighbours())
            {
                PointF[] pts = new PointF[land.Pts.Length];
                for (int i = 0; i < pts.Length; i++) pts[i] = Proj(land.Pts[i][0], land.Pts[i][1]);
                mapLands.Add(pts);
            }

            // The three systems sit together off in a corner: they live in the cloud, not in a city.
            float cx0 = gx0 + regionW * 0.04f, cy0 = 108 + regionH * 0.04f;
            subjects.Add(NewHub(2, "AMPECO CPMS", Theme.Ampeco, cx0 + 40, cy0 + 40));
            subjects.Add(NewHub(2, "CHARGEBEE BILLING", Theme.Chargebee, cx0 + 230, cy0 + 10));
            subjects.Add(NewHub(2, "ODOO ERP", Theme.Odoo, cx0 + 170, cy0 + 130));
            AddEdge(0, 1); AddEdge(0, 2); AddEdge(1, 2);
            foreach (Subject h in subjects) { h.BX = h.X; h.BY = h.Y; h.Ph = (float)(rnd.NextDouble() * 6.28); }

            // Every location that is on the screen, most important first, up to what the display can hold.
            int cap = main ? 64 : 150;
            Dictionary<string, int> byName = new Dictionary<string, int>();
            List<int> placed = new List<int>();
            for (int d = 0; d < Swiss.Sites.Length && placed.Count < cap; d++)
            {
                Site st = Swiss.Sites[d];
                PointF pt = Proj(st.Lon, st.Lat);
                if (pt.X < gx0 + 14 || pt.X > gx1 - 14 || pt.Y < mapTop || pt.Y > mapBottom) continue;
                Subject site = NewHub(1, st.Name, st.Country == 0 ? Theme.Pale : Muted, pt.X, pt.Y);
                site.Id = d; site.Country = st.Country; site.Minor = !st.Label;
                site.BX = pt.X; site.BY = pt.Y; site.Ph = (float)(rnd.NextDouble() * 6.28);
                subjects.Add(site);
                AddEdge(subjects.Count - 1, 0);
                byName[st.Name] = subjects.Count - 1;
                placed.Add(subjects.Count - 1);
            }

            roads.Clear(); roadAdj.Clear();
            foreach (string[] road in Swiss.Roads)
            {
                int a, b;
                if (!byName.TryGetValue(road[0], out a) || !byName.TryGetValue(road[1], out b)) continue;
                roads.Add(new int[] { a, b });
                if (!roadAdj.ContainsKey(a)) roadAdj[a] = new List<int>();
                if (!roadAdj.ContainsKey(b)) roadAdj[b] = new List<int>();
                roadAdj[a].Add(b); roadAdj[b].Add(a);
            }

            foreach (int si in placed)
            {
                int count = Swiss.Sites[subjects[si].Id].Count;
                if (main) count = (count + 1) / 2;
                for (int k = 0; k < count; k++)
                {
                    Subject cp = NewLeaf(0, 0);
                    cp.Site = si;
                    NewOrbit(cp);
                    cp.X = subjects[si].BX + (float)Math.Cos(cp.Ph) * cp.Ra;
                    cp.Y = subjects[si].BY + (float)Math.Sin(cp.Ph) * cp.Rb;
                    subjects.Add(cp);
                    AddEdge(subjects.Count - 1, si);
                }
            }
            leafTotal = 0;
            foreach (Subject s in subjects) if (s.Kind == 0) leafTotal++;
            lineThin = Math.Max(1, leafTotal / 45);

            // Cars on the motorways: they are the drivers who start the sessions.
            cars.Clear();
            if (roads.Count > 0)
            {
                int n = main ? 26 : 46;
                for (int i = 0; i < n; i++)
                {
                    int[] r = roads[rnd.Next(roads.Count)];
                    Car c = new Car();
                    bool flip = rnd.Next(2) == 0;
                    c.From = flip ? r[1] : r[0]; c.To = flip ? r[0] : r[1];
                    c.T = (float)rnd.NextDouble();
                    c.V = 0.9f + (float)rnd.NextDouble() * 1.6f;
                    cars.Add(c);
                }
            }
            maxTraces = main ? rnd.Next(2, 4) : rnd.Next(3, 6);
        }

        // A car arrives at a location and plugs in: one of the charge points there starts a session.
        void StartSession(int site)
        {
            List<Subject> free = new List<Subject>();
            foreach (Subject s in subjects) if (s.Kind == 0 && s.Site == site && s.Cat < 2) free.Add(s);
            if (free.Count == 0) return;
            Subject cp = free[rnd.Next(free.Count)];
            cp.Cat = 3; cp.Flash = 26; cp.Timer = rnd.Next(300, 900);
            lines.AddRange(theme.EventLines(rnd, 3, cp.Name));
        }

        void StepCars()
        {
            foreach (Car c in cars)
            {
                Subject a = subjects[c.From], b = subjects[c.To];
                float dx = b.X - a.X, dy = b.Y - a.Y;
                c.T += c.V / ((float)Math.Sqrt(dx * dx + dy * dy) + 1f);
                if (c.T < 1f) continue;
                if (rnd.Next(5) == 0) StartSession(c.To);
                List<int> next = roadAdj[c.To];
                int to = next[rnd.Next(next.Count)];
                if (to == c.From && next.Count > 1) to = next[rnd.Next(next.Count)];
                c.From = c.To; c.To = to; c.T = 0f;
            }
        }

        // On the map nothing is pulled around: locations stay where they are and charge points circle their location.
        partial void StepMap()
        {
            double t = (DateTime.UtcNow - started).TotalSeconds;
            Array.Clear(liveByCountry, 0, liveByCountry.Length);
            liveMw = 0;
            foreach (Subject s in subjects)
            {
                if (s.Kind == 0)
                {
                    Subject site = subjects[s.Site];
                    s.Ph += s.Sp;
                    s.X = site.BX + (float)Math.Cos(s.Ph) * s.Ra;
                    s.Y = site.BY + (float)Math.Sin(s.Ph) * s.Rb;
                    if (s.Cat == 3) { liveByCountry[s.Country]++; liveMw += 11 + (s.Id * 37) % 70; }
                }
                else
                {
                    s.X = s.BX + (float)Math.Sin(t * 0.4 + s.Ph) * 2f;
                    s.Y = s.BY + (float)Math.Cos(t * 0.35 + s.Ph) * 2f;
                }
                if (s.Flash > 0) s.Flash--;
                if (s.Kind == 0 && --s.Timer <= 0)
                {
                    int old = s.Cat;
                    s.Cat = theme.PickClass(rnd);
                    s.Timer = rnd.Next(300, 900);
                    // with hundreds of charge points the feed would be a blur, so only some changes are logged
                    if (s.Cat != old) { s.Flash = 26; if (rnd.Next(lineThin) == 0) lines.AddRange(theme.EventLines(rnd, s.Cat, s.Name)); }
                }
            }
            StepCars();
            DateTime now = DateTime.UtcNow;
            if (now >= nextMutate) { Mutate(); nextMutate = now.AddMilliseconds(rnd.Next(1200, 3500)); }
            StepTraces(now);
        }

        partial void DrawMap(Graphics g, float dim)
        {
            // the neighbouring countries, a shade apart from Switzerland
            using (SolidBrush foreign = new SolidBrush(Color.FromArgb((int)(40 * dim + 22), 52, 66, 100)))
            using (Pen foreignBorder = new Pen(Color.FromArgb((int)(110 * dim + 50), Muted), 1.2f))
                foreach (PointF[] land in mapLands) { g.FillPolygon(foreign, land, FillMode.Winding); g.DrawPolygon(foreignBorder, land); }
            using (SolidBrush swiss = new SolidBrush(Color.FromArgb((int)(60 * dim + 30), 16, 92, 104)))
                g.FillPolygon(swiss, mapOutline, FillMode.Winding);
            using (SolidBrush water = new SolidBrush(Color.FromArgb(70, 4, 10, 20)))
            using (Pen shore = new Pen(Color.FromArgb(90, theme.Accent), 1f))
                foreach (PointF[] lake in mapLakes) { g.FillPolygon(water, lake); g.DrawPolygon(shore, lake); }
            using (Pen border = new Pen(Color.FromArgb((int)(150 * dim + 40), theme.Accent), 2f))
                g.DrawPolygon(border, mapOutline);

            using (Pen road = new Pen(Color.FromArgb((int)(75 * dim + 20), Theme.Pale), 1.5f))
            using (Pen abroad = new Pen(Color.FromArgb((int)(45 * dim + 15), Theme.Pale), 1.2f))
                foreach (int[] r in roads)
                {
                    Subject a = subjects[r[0]], b = subjects[r[1]];
                    g.DrawLine(a.Country == 0 && b.Country == 0 ? road : abroad, a.X, a.Y, b.X, b.Y);
                }

            // cars with a short tail
            using (Pen tail = new Pen(Color.FromArgb(120, Theme.Pale), 1.5f))
            using (SolidBrush glow = new SolidBrush(Color.FromArgb(50, theme.Accent)))
            using (SolidBrush dot = new SolidBrush(Color.FromArgb(240, Theme.Pale)))
                foreach (Car c in cars)
                {
                    Subject a = subjects[c.From], b = subjects[c.To];
                    float x = a.X + (b.X - a.X) * c.T, y = a.Y + (b.Y - a.Y) * c.T;
                    float dx = b.X - a.X, dy = b.Y - a.Y, len = (float)Math.Sqrt(dx * dx + dy * dy) + 1f;
                    g.DrawLine(tail, x, y, x - dx / len * 10f, y - dy / len * 10f);
                    g.FillEllipse(glow, x - 4f, y - 4f, 8f, 8f);
                    g.FillEllipse(dot, x - 1.8f, y - 1.8f, 3.6f, 3.6f);
                }

            // country names, spread out
            foreach (object[] lab in Swiss.CountryLabels)
            {
                PointF p = Proj((double)lab[1], (double)lab[2]);
                if (p.X < gx0 || p.X > gx1 || p.Y < mapTop || p.Y > mapBottom) continue;
                string text = Spaced((string)lab[0]);
                SizeF sz = g.MeasureString(text, look.Tiny);
                bool home = (string)lab[0] == "SWITZERLAND";
                using (SolidBrush b = new SolidBrush(Color.FromArgb(home ? 150 : 85, home ? theme.Accent : Muted)))
                    g.DrawString(text, look.Tiny, b, p.X - sz.Width / 2f, p.Y - 6f);
            }

            DrawLiveStats(g);
        }

        static string Spaced(string s)
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            for (int i = 0; i < s.Length; i++) { if (i > 0) sb.Append(' '); sb.Append(s[i]); }
            return sb.ToString();
        }

        // The numbers in the corner follow the charge points on the map: more blue on the map, more sessions here.
        void DrawLiveStats(Graphics g)
        {
            double t = (DateTime.UtcNow - started).TotalSeconds;
            double fleet = 1500, scale = fleet / Math.Max(1, leafTotal);
            int total = 0;
            int[] shown = new int[6];
            for (int i = 0; i < 6; i++)
            {
                shown[i] = (int)(liveByCountry[i] * scale + Math.Sin(t * 0.9 + i * 1.7) * 2.5);
                if (shown[i] < 0) shown[i] = 0;
                total += shown[i];
            }
            CultureInfo ci = CultureInfo.InvariantCulture;
            string l1 = "LIVE CHARGING SESSIONS  " + total.ToString(ci);
            string l2 = "CH " + shown[0].ToString(ci) + "   DE " + shown[1].ToString(ci) + "   FR " + shown[2].ToString(ci) + "   IT " + shown[3].ToString(ci) + "   AT " + shown[4].ToString(ci) + "   LI " + shown[5].ToString(ci);
            string l3 = "POWER " + (liveMw * scale / 1000.0).ToString("0.0", ci) + " MW   //   " + ((int)fleet).ToString(ci) + " CHARGE POINTS";
            float w = Math.Max(g.MeasureString(l2, look.Tiny).Width, Math.Max(g.MeasureString(l1, look.Tiny).Width, g.MeasureString(l3, look.Tiny).Width)) + 20f;
            float x = gx1 - w - 4f, y = mapBottom - 62f;
            using (SolidBrush strip = new SolidBrush(Color.FromArgb(170, 0, 0, 0)))
                g.FillRectangle(strip, x, y, w, 58f);
            using (Pen edge = new Pen(Color.FromArgb(120, theme.Accent), 1f))
                g.DrawRectangle(edge, x, y, w, 58f);
            using (SolidBrush b1 = new SolidBrush(theme.Accent))
                g.DrawString(l1, look.Tiny, b1, x + 10f, y + 6f);
            using (SolidBrush b2 = new SolidBrush(Theme.Pale))
                g.DrawString(l2, look.Tiny, b2, x + 10f, y + 24f);
            using (SolidBrush b3 = new SolidBrush(Theme.Blue))
                g.DrawString(l3, look.Tiny, b3, x + 10f, y + 40f);
        }
    }
}
