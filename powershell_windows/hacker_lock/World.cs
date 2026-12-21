// The world: the cities the Machine watches (each a real map from OpenStreetMap in the city folder) and the coastlines
// of the continents (Natural Earth, public domain, in the world folder) for the view from far out.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;

namespace HackerLock
{
    class CityInfo
    {
        public string Name, Pack, Code;
        public double Lat, Lon;
        public CityInfo(string name, string pack, string code, double lat, double lon) { Name = name; Pack = pack; Code = code; Lat = lat; Lon = lon; }
    }

    static class Cities
    {
        public static readonly List<CityInfo> All = new List<CityInfo>();

        static Cities()
        {
            CityInfo[] all = {
                new CityInfo("NEW YORK", "newyork", "NYC", 40.7549, -73.9840), new CityInfo("LONDON", "london", "LDN", 51.5074, -0.1278),
                new CityInfo("PARIS", "paris", "PAR", 48.8566, 2.3522), new CityInfo("TOKYO", "tokyo", "TYO", 35.6762, 139.7200),
                new CityInfo("BERLIN", "berlin", "BER", 52.5200, 13.4050), new CityInfo("DUBAI", "dubai", "DXB", 25.2048, 55.2708),
                new CityInfo("SAO PAULO", "saopaulo", "SAO", -23.5505, -46.6333), new CityInfo("SINGAPORE", "singapore", "SIN", 1.2800, 103.8510),
                new CityInfo("SYDNEY", "sydney", "SYD", -33.8688, 151.2093), new CityInfo("HONG KONG", "hongkong", "HKG", 22.2830, 114.1580) };
            foreach (CityInfo c in all) if (RealCity.Exists(c.Pack)) All.Add(c);
            string only = Environment.GetEnvironmentVariable("HL_ONLY");     // test only: a single city
            if (only != null) All.RemoveAll(delegate (CityInfo c) { return c.Pack != only; });
            if (All.Count == 0) All.Add(all[0]);
        }
    }

    static class WorldMap
    {
        static readonly List<PointF[]> land = new List<PointF[]>();       // lon, lat
        static readonly List<RectangleF> bounds = new List<RectangleF>();
        static bool loaded;

        static void Load()
        {
            loaded = true;
            string[] tries = { Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "world"), Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Path.Combine("..", "world")) };
            foreach (string t in tries)
            {
                string f = Path.Combine(t, "land.txt");
                if (!File.Exists(f)) continue;
                foreach (string line in File.ReadAllLines(f))
                {
                    string[] pts = line.Split(' ');
                    List<PointF> ring = new List<PointF>();
                    foreach (string p in pts)
                    {
                        int c = p.IndexOf(',');
                        if (c < 0) continue;
                        ring.Add(new PointF(float.Parse(p.Substring(0, c), CultureInfo.InvariantCulture), float.Parse(p.Substring(c + 1), CultureInfo.InvariantCulture)));
                    }
                    if (ring.Count < 3) continue;
                    PointF[] a = ring.ToArray();
                    float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
                    foreach (PointF q in a) { x0 = Math.Min(x0, q.X); x1 = Math.Max(x1, q.X); y0 = Math.Min(y0, q.Y); y1 = Math.Max(y1, q.Y); }
                    land.Add(a); bounds.Add(new RectangleF(x0, y0, x1 - x0, y1 - y0));
                }
                break;
            }
        }

        // the camera over the world: the longitude and latitude in the middle and how many pixels a degree is
        public static PointF ToScreen(double lon, double lat, double clon, double clat, float ppd, float w, float h)
        {
            return new PointF((float)(w / 2.0 + (lon - clon) * ppd), (float)(h / 2.0 - (lat - clat) * ppd));
        }

        public static void Draw(Graphics g, float w, float h, double clon, double clat, float ppd, bool grid) { Draw(g, w, h, clon, clat, ppd, grid, true); }

        public static void Draw(Graphics g, float w, float h, double clon, double clat, float ppd, bool grid, bool clear)
        {
            if (!loaded) Load();
            if (clear) g.Clear(Color.FromArgb(3, 6, 10));
            g.SmoothingMode = SmoothingMode.AntiAlias;
            // the graticule, a line every so many degrees
            if (grid)
            {
                double step = ppd > 3000 ? 0.05 : ppd > 300 ? 1 : ppd > 60 ? 5 : ppd > 20 ? 10 : 15;
                using (Pen gp = new Pen(Color.FromArgb(22, 120, 180, 220), 1f))
                {
                    for (double lon = Math.Floor((clon - w / 2.0 / ppd) / step) * step; lon <= clon + w / 2.0 / ppd + step; lon += step)
                    {
                        float x = (float)(w / 2.0 + (lon - clon) * ppd);
                        g.DrawLine(gp, x, 0, x, h);
                    }
                    for (double lat = Math.Floor((clat - h / 2.0 / ppd) / step) * step; lat <= clat + h / 2.0 / ppd + step; lat += step)
                    {
                        if (lat < -90 || lat > 90) continue;
                        float y = (float)(h / 2.0 - (lat - clat) * ppd);
                        g.DrawLine(gp, 0, y, w, y);
                    }
                }
            }
            if (ppd > 3000f) return;             // so close that only the city picture over it matters
            float lx0 = (float)(clon - w / 2.0 / ppd), lx1 = (float)(clon + w / 2.0 / ppd), ly0 = (float)(clat - h / 2.0 / ppd), ly1 = (float)(clat + h / 2.0 / ppd);
            using (SolidBrush fill = new SolidBrush(Color.FromArgb(18, 30, 42)))
            using (Pen edge = new Pen(Color.FromArgb(70, 110, 150), 1.2f))
                for (int i = 0; i < land.Count; i++)
                {
                    RectangleF b = bounds[i];
                    if (b.Right < lx0 || b.X > lx1 || b.Bottom < ly0 || b.Y > ly1) continue;
                    PointF[] ring = land[i], s = new PointF[ring.Length];
                    for (int k = 0; k < ring.Length; k++) s[k] = ToScreen(ring[k].X, ring[k].Y, clon, clat, ppd, w, h);
                    g.FillPolygon(fill, s);
                    g.DrawPolygon(edge, s);
                }
        }
    }
}
