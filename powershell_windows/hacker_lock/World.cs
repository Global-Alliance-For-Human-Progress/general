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
        // a field site: a place anywhere on land, with a street map made up for it (see SiteGen.cs); the slot is used again for a new place when its incidents are over
        public bool Site, Used;
        public int Seed, Kind, Gen;
        public double LastUsed;
        public string Coord = "";
        public string Full { get { return Site && Coord.Length > 0 ? Name + "  " + Coord : Name; } }
        public CityInfo(string name, string pack, string code, double lat, double lon) { Name = name; Pack = pack; Code = code; Lat = lat; Lon = lon; }
    }

    static class Cities
    {
        public static readonly List<CityInfo> All = new List<CityInfo>();
        public static int RealCount;                  // the first this many are real cities, the rest are field site slots
        public const int SiteSlots = 8;
        public static bool UseSites { get { string e = Environment.GetEnvironmentVariable("HL_SITES"); return e != "0"; } }
        public static bool OnlySites { get { return Environment.GetEnvironmentVariable("HL_SITES") == "only"; } }
        // a city is shown (pins, lists) when it is real, or a site that has been given a place
        public static bool Visible(int c) { return !All[c].Site || All[c].Used; }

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
            RealCount = All.Count;
            for (int i = 0; i < SiteSlots; i++) { CityInfo c = new CityInfo("SITE", "", "S" + (i + 1), 0, 0); c.Site = true; All.Add(c); }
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

        // is this place on land (the coastlines are plain polygons)
        public static bool IsLand(double lon, double lat)
        {
            if (!loaded) Load();
            for (int i = 0; i < land.Count; i++)
            {
                RectangleF b = bounds[i];
                if (lon < b.X || lon > b.Right || lat < b.Y || lat > b.Bottom) continue;
                PointF[] r = land[i]; bool inside = false;
                for (int a = 0, c = r.Length - 1; a < r.Length; c = a++)
                    if ((r[a].Y > lat) != (r[c].Y > lat) && lon < (r[c].X - r[a].X) * (lat - r[a].Y) / (r[c].Y - r[a].Y) + r[a].X) inside = !inside;
                if (inside) return true;
            }
            return false;
        }

        // some places to name a spot by (a name, latitude, longitude); only a label, the streets there are made up
        static readonly object[][] Towns = {
            new object[] { "LAGOS", 6.5, 3.4 }, new object[] { "CAIRO", 30.0, 31.2 }, new object[] { "NAIROBI", -1.3, 36.8 }, new object[] { "JOBURG", -26.2, 28.0 },
            new object[] { "KINSHASA", -4.3, 15.3 }, new object[] { "DAKAR", 14.7, -17.5 }, new object[] { "ADDIS", 9.0, 38.7 }, new object[] { "ALGIERS", 36.8, 3.1 },
            new object[] { "KHARTOUM", 15.6, 32.5 }, new object[] { "LUANDA", -8.8, 13.2 }, new object[] { "MAPUTO", -25.97, 32.6 }, new object[] { "RABAT", 34.0, -6.8 },
            new object[] { "TUNIS", 36.8, 10.2 }, new object[] { "ACCRA", 5.6, -0.2 }, new object[] { "TRIPOLI", 32.9, 13.2 }, new object[] { "KANO", 12.0, 8.5 },
            new object[] { "NIAMEY", 13.5, 2.1 }, new object[] { "BAMAKO", 12.6, -8.0 }, new object[] { "DODOMA", -6.2, 35.7 }, new object[] { "MOGADISH", 2.0, 45.3 },
            new object[] { "LUSAKA", -15.4, 28.3 }, new object[] { "HARARE", -17.8, 31.0 }, new object[] { "WINDHOEK", -22.6, 17.1 }, new object[] { "ANTANANA", -18.9, 47.5 },
            new object[] { "MOSCOW", 55.75, 37.6 }, new object[] { "ISTANBUL", 41.0, 29.0 }, new object[] { "KYIV", 50.45, 30.5 }, new object[] { "MADRID", 40.4, -3.7 },
            new object[] { "ROME", 41.9, 12.5 }, new object[] { "WARSAW", 52.2, 21.0 }, new object[] { "STOCKHLM", 59.3, 18.1 }, new object[] { "ATHENS", 38.0, 23.7 },
            new object[] { "LISBON", 38.7, -9.1 }, new object[] { "OSLO", 59.9, 10.75 }, new object[] { "HELSINKI", 60.2, 24.9 }, new object[] { "DUBLIN", 53.35, -6.3 },
            new object[] { "VIENNA", 48.2, 16.4 }, new object[] { "BUCHARST", 44.4, 26.1 }, new object[] { "BELGRADE", 44.8, 20.5 }, new object[] { "REYKJAVK", 64.1, -21.9 },
            new object[] { "TBILISI", 41.7, 44.8 }, new object[] { "BAKU", 40.4, 49.9 }, new object[] { "TEHRAN", 35.7, 51.4 }, new object[] { "BAGHDAD", 33.3, 44.4 },
            new object[] { "RIYADH", 24.7, 46.7 }, new object[] { "AMMAN", 31.95, 35.9 }, new object[] { "MUSCAT", 23.6, 58.4 }, new object[] { "KARACHI", 24.9, 67.0 },
            new object[] { "DELHI", 28.6, 77.2 }, new object[] { "MUMBAI", 19.1, 72.9 }, new object[] { "KOLKATA", 22.6, 88.4 }, new object[] { "DHAKA", 23.8, 90.4 },
            new object[] { "KATHMAND", 27.7, 85.3 }, new object[] { "COLOMBO", 6.9, 79.9 }, new object[] { "KABUL", 34.5, 69.2 }, new object[] { "TASHKENT", 41.3, 69.3 },
            new object[] { "ALMATY", 43.25, 76.9 }, new object[] { "ULAANBTR", 47.9, 106.9 }, new object[] { "NOVOSIB", 55.0, 82.9 }, new object[] { "YAKUTSK", 62.0, 129.7 },
            new object[] { "VLADIVOS", 43.1, 131.9 }, new object[] { "BEIJING", 39.9, 116.4 }, new object[] { "SHANGHAI", 31.2, 121.5 }, new object[] { "CHENGDU", 30.6, 104.1 },
            new object[] { "SEOUL", 37.6, 127.0 }, new object[] { "OSAKA", 34.7, 135.5 }, new object[] { "BANGKOK", 13.75, 100.5 }, new object[] { "HANOI", 21.0, 105.8 },
            new object[] { "YANGON", 16.8, 96.2 }, new object[] { "PHNOMPEN", 11.55, 104.9 }, new object[] { "JAKARTA", -6.2, 106.8 }, new object[] { "MANILA", 14.6, 121.0 },
            new object[] { "PORT MOR", -9.4, 147.2 }, new object[] { "PERTH", -31.95, 115.9 }, new object[] { "MELBOURN", -37.8, 145.0 }, new object[] { "BRISBANE", -27.5, 153.0 },
            new object[] { "DARWIN", -12.5, 130.8 }, new object[] { "AUCKLAND", -36.85, 174.8 }, new object[] { "CHRISTCH", -43.5, 172.6 }, new object[] { "HONOLULU", 21.3, -157.9 },
            new object[] { "MEXICO", 19.4, -99.1 }, new object[] { "LOS ANGL", 34.05, -118.2 }, new object[] { "CHICAGO", 41.9, -87.6 }, new object[] { "MIAMI", 25.8, -80.2 },
            new object[] { "TORONTO", 43.7, -79.4 }, new object[] { "VANCOUVR", 49.3, -123.1 }, new object[] { "ANCHORGE", 61.2, -149.9 }, new object[] { "DENVER", 39.7, -105.0 },
            new object[] { "HOUSTON", 29.8, -95.4 }, new object[] { "SEATTLE", 47.6, -122.3 }, new object[] { "HAVANA", 23.1, -82.4 }, new object[] { "BOGOTA", 4.7, -74.1 },
            new object[] { "LIMA", -12.0, -77.0 }, new object[] { "SANTIAGO", -33.4, -70.6 }, new object[] { "BUENOS A", -34.6, -58.4 }, new object[] { "MANAUS", -3.1, -60.0 },
            new object[] { "RECIFE", -8.05, -34.9 }, new object[] { "QUITO", -0.2, -78.5 }, new object[] { "LA PAZ", -16.5, -68.1 } };

        // a spot anywhere on land: half of them out in the country around one of the towns, half anywhere at all
        public static void RandomPlace(Random rnd, out double lon, out double lat, out string name)
        {
            lon = 0; lat = 0;
            for (int t = 0; t < 60; t++)
            {
                if (rnd.NextDouble() < 0.5)
                {
                    object[] tw = Towns[rnd.Next(Towns.Length)];
                    lat = (double)tw[1] + (rnd.NextDouble() * 2.0 - 1.0) * 5.0;
                    lon = (double)tw[2] + (rnd.NextDouble() * 2.0 - 1.0) * 6.0;
                }
                else
                {
                    lon = rnd.NextDouble() * 360.0 - 180.0;
                    lat = Math.Asin(rnd.NextDouble() * 2.0 - 1.0) * 180.0 / Math.PI;
                }
                if (lat < -56.0 || lat > 72.0 || lon < -179.0 || lon > 179.0) continue;
                if (IsLand(lon, lat)) break;
                if (t == 59) { lon = 8.5; lat = 12.0; }
            }
            double bd = double.MaxValue; string bn = "";
            foreach (object[] tw in Towns)
            {
                double dy = ((double)tw[1] - lat) * 111.0, dx = ((double)tw[2] - lon) * 111.0 * Math.Cos(lat * Math.PI / 180.0), d = Math.Sqrt(dx * dx + dy * dy);
                if (d < bd) { bd = d; bn = (string)tw[0]; }
            }
            name = bd < 500.0 ? "NR " + bn : "REMOTE";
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
