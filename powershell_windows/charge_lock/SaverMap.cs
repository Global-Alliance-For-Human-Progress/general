// Charge Lock only: the graph laid out on a map of Switzerland (real cities, motorways, charge
// points circling each city). It plugs into the shared SaverForm through partial methods.
using System;
using System.Collections.Generic;
using System.Drawing;

namespace Lock
{
    partial class SaverForm
    {
        // ---- Charge Lock: the graph laid out on a map of Switzerland ----
        readonly List<int[]> roads = new List<int[]>();
        float mapK, mapX0, mapY0;
        PointF[] mapOutline;
        readonly List<PointF[]> mapLakes = new List<PointF[]>();

        PointF Proj(double lon, double lat)
        {
            return new PointF(mapX0 + (float)((lon - Swiss.MinLon) * 0.684) * mapK, mapY0 + (float)(Swiss.MaxLat - lat) * mapK);
        }

        partial void NewOrbit(Subject s)
        {
            s.Ra = mapK * (0.035f + (float)rnd.NextDouble() * 0.055f);
            s.Rb = s.Ra * (0.55f + (float)rnd.NextDouble() * 0.4f);
            s.Sp = (0.004f + (float)rnd.NextDouble() * 0.012f) * (rnd.Next(2) == 0 ? 1 : -1);
            s.Ph = (float)(rnd.NextDouble() * 6.28);
        }

        partial void BuildEvMap(bool main)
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
        partial void StepMap()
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

        partial void DrawMap(Graphics g, float dim)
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
    }
}
