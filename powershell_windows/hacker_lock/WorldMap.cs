// Hacker Lock only: the world map data (countries, lakes, cities from Natural Earth, see world\) and the
// place the screensaver is showing. The place is, in order: one you set with set-place.ps1 (place.txt),
// the one Windows' own location service last reported (place.auto.txt), the country of your Windows
// region, and finally Switzerland. Nothing leaves the computer.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;

namespace Lock
{
    // One piece of land or water as longitude / latitude points, with its box.
    class Piece
    {
        public double[] Lon, Lat;
        public double MinLon = 999, MinLat = 999, MaxLon = -999, MaxLat = -999;
    }

    class Country
    {
        public string Iso, Name;
        public double MinLon, MinLat, MaxLon, MaxLat;   // box of the biggest piece
        public List<Piece> Pieces = new List<Piece>();
    }

    class City
    {
        public string Name, Iso;
        public double Lat, Lon;
        public long Pop;
        public bool Capital;
    }

    // Where the map is centred and how much of it to show.
    class Where
    {
        public double Lat, Lon;
        public string Label = "SWITZERLAND", Iso = "CH";
        public Country Home;
        public bool FitCountry;    // the country is small enough to fill the screen
    }

    static class World
    {
        public static readonly List<Country> Countries = new List<Country>();
        public static readonly List<Country> Lakes = new List<Country>();
        public static readonly List<City> Cities = new List<City>();
        static bool loaded;
        static readonly CultureInfo Ci = CultureInfo.InvariantCulture;

        public static string SharedDir
        {
            get { return Path.Combine(Environment.GetEnvironmentVariable("LOCALAPPDATA") ?? ".", "LockSavers"); }
        }

        static string DataDir()
        {
            string[] tries = {
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "world"),
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Path.Combine("..", "world"))
            };
            foreach (string t in tries) if (File.Exists(Path.Combine(t, "countries.txt"))) return t;
            return null;
        }

        public static void Load()
        {
            if (loaded) return;
            loaded = true;
            string dir = DataDir();
            if (dir == null) return;
            try
            {
                ReadShapes(Path.Combine(dir, "countries.txt"), Countries);
                ReadShapes(Path.Combine(dir, "lakes.txt"), Lakes);
                foreach (string line in File.ReadAllLines(Path.Combine(dir, "places.txt")))
                {
                    string[] f = line.Split('|');
                    if (f.Length < 6) continue;
                    City c = new City();
                    c.Name = f[0]; c.Iso = f[1];
                    c.Lat = double.Parse(f[2], Ci); c.Lon = double.Parse(f[3], Ci);
                    c.Pop = long.Parse(f[4], Ci); c.Capital = f[5] == "1";
                    Cities.Add(c);
                }
            }
            catch (Exception)
            {
                // a damaged data file must never stop the screensaver: it just shows less
            }
        }

        static void ReadShapes(string path, List<Country> into)
        {
            Country cur = null;
            foreach (string line in File.ReadAllLines(path))
            {
                if (line.StartsWith("C|"))
                {
                    string[] f = line.Split('|');
                    cur = new Country();
                    cur.Iso = f[1]; cur.Name = f[2];
                    string[] b = f[3].Split(',');
                    cur.MinLon = double.Parse(b[0], Ci); cur.MinLat = double.Parse(b[1], Ci);
                    cur.MaxLon = double.Parse(b[2], Ci); cur.MaxLat = double.Parse(b[3], Ci);
                    into.Add(cur);
                }
                else if (line.StartsWith("P|") && cur != null)
                {
                    string[] pts = line.Substring(2).Split(' ');
                    Piece p = new Piece();
                    p.Lon = new double[pts.Length]; p.Lat = new double[pts.Length];
                    int x = 0, y = 0;
                    for (int i = 0; i < pts.Length; i++)
                    {
                        string[] xy = pts[i].Split(',');
                        int dx = int.Parse(xy[0], Ci), dy = int.Parse(xy[1], Ci);
                        if (i == 0) { x = dx; y = dy; } else { x += dx; y += dy; }
                        p.Lon[i] = x * 0.004; p.Lat[i] = y * 0.004;
                        p.MinLon = Math.Min(p.MinLon, p.Lon[i]); p.MaxLon = Math.Max(p.MaxLon, p.Lon[i]);
                        p.MinLat = Math.Min(p.MinLat, p.Lat[i]); p.MaxLat = Math.Max(p.MaxLat, p.Lat[i]);
                    }
                    cur.Pieces.Add(p);
                }
            }
        }

        static bool Inside(Piece p, double lon, double lat)
        {
            if (lon < p.MinLon || lon > p.MaxLon || lat < p.MinLat || lat > p.MaxLat) return false;
            bool inside = false;
            for (int i = 0, j = p.Lon.Length - 1; i < p.Lon.Length; j = i++)
                if ((p.Lat[i] > lat) != (p.Lat[j] > lat) && lon < (p.Lon[j] - p.Lon[i]) * (lat - p.Lat[i]) / (p.Lat[j] - p.Lat[i]) + p.Lon[i])
                    inside = !inside;
            return inside;
        }

        public static Country CountryAt(double lon, double lat)
        {
            foreach (Country c in Countries) foreach (Piece p in c.Pieces) if (Inside(p, lon, lat)) return c;
            return null;
        }

        public static Country CountryByIso(string iso)
        {
            foreach (Country c in Countries) if (c.Iso == iso) return c;
            return null;
        }

        static City NearestCity(double lat, double lon, double maxDeg)
        {
            City best = null; double bd = maxDeg * maxDeg;
            foreach (City c in Cities)
            {
                double dy = c.Lat - lat, dx = (c.Lon - lon) * Math.Cos(lat * Math.PI / 180.0);
                double d = dx * dx + dy * dy;
                if (d < bd) { bd = d; best = c; }
            }
            return best;
        }

        // "lat,lon" or "lat,lon,label" or a place name from the city list
        static bool ParsePlace(string text, out double lat, out double lon, out string label)
        {
            lat = 0; lon = 0; label = null;
            text = (text ?? "").Trim();
            if (text.Length == 0) return false;
            string[] f = text.Split(',');
            if (f.Length >= 2 && double.TryParse(f[0], NumberStyles.Float, Ci, out lat) && double.TryParse(f[1], NumberStyles.Float, Ci, out lon))
            {
                if (f.Length >= 3) label = f[2].Trim().ToUpperInvariant();
                return Math.Abs(lat) <= 90 && Math.Abs(lon) <= 180;
            }
            foreach (City c in Cities)
                if (string.Equals(c.Name, text, StringComparison.OrdinalIgnoreCase)) { lat = c.Lat; lon = c.Lon; label = c.Name.ToUpperInvariant(); return true; }
            foreach (City c in Cities)
                if (c.Name.StartsWith(text, StringComparison.OrdinalIgnoreCase)) { lat = c.Lat; lon = c.Lon; label = c.Name.ToUpperInvariant(); return true; }
            return false;
        }

        static string ReadFirstLine(string file)
        {
            try { return File.Exists(file) ? (File.ReadAllLines(file).Length > 0 ? File.ReadAllLines(file)[0] : null) : null; }
            catch (Exception) { return null; }
        }

        public static Where Resolve()
        {
            Load();
            Where w = new Where();
            double lat = 46.8, lon = 8.2;
            string label = null;
            bool found = false;
            string forced = Environment.GetEnvironmentVariable("HACKERLOCK_PLACE");   // for testing
            if (!string.IsNullOrEmpty(forced) && ParsePlace(forced, out lat, out lon, out label)) found = true;
            foreach (string name in new[] { "place.txt", "place.auto.txt" })
            {
                if (found) break;
                if (ParsePlace(ReadFirstLine(Path.Combine(SharedDir, name)), out lat, out lon, out label)) { found = true; break; }
            }
            Country home = null;
            if (!found)
            {
                // no place known: the country of the Windows region, and failing that Switzerland
                string iso = "CH";
                try { iso = RegionInfoIso(); } catch (Exception) { }
                home = CountryByIso(iso) ?? CountryByIso("CH");
                if (home != null)
                {
                    lat = (home.MinLat + home.MaxLat) / 2; lon = (home.MinLon + home.MaxLon) / 2;
                    label = home.Name.ToUpperInvariant();
                }
            }
            else
            {
                home = CountryAt(lon, lat);
                if (home == null) { City nc = NearestCity(lat, lon, 2.0); if (nc != null) home = CountryByIso(nc.Iso); }
                if (label == null)
                {
                    City near = NearestCity(lat, lon, 0.4);
                    label = near != null ? near.Name.ToUpperInvariant() + (home != null ? ", " + home.Name.ToUpperInvariant() : "") : (home != null ? home.Name.ToUpperInvariant() : null);
                }
            }
            w.Lat = lat; w.Lon = lon; w.Home = home;
            if (home != null) w.Iso = home.Iso;
            if (label != null) w.Label = label;
            // a country that is not huge fills the screen; for a big one the screen is centred on where you are
            if (home != null && home.MaxLat - home.MinLat <= 6.5 && home.MaxLon - home.MinLon <= 14.0)
            {
                w.FitCountry = true;
                if (!found) { w.Lat = (home.MinLat + home.MaxLat) / 2; w.Lon = (home.MinLon + home.MaxLon) / 2; }
            }
            return w;
        }

        static string RegionInfoIso()
        {
            return System.Globalization.RegionInfo.CurrentRegion.TwoLetterISORegionName.ToUpperInvariant();
        }

        // ---- asking Windows where the computer is (once per run, in the background, never fatal)

        static bool askedWindows;

        public static void RefreshFromWindows()
        {
            if (askedWindows) return;
            askedWindows = true;
            Thread t = new Thread(delegate ()
            {
                try
                {
                    using (System.Device.Location.GeoCoordinateWatcher w = new System.Device.Location.GeoCoordinateWatcher(System.Device.Location.GeoPositionAccuracy.Default))
                    {
                        if (!w.TryStart(false, TimeSpan.FromSeconds(10))) return;
                        System.Device.Location.GeoCoordinate loc = w.Position.Location;
                        if (loc.IsUnknown || double.IsNaN(loc.Latitude) || double.IsNaN(loc.Longitude)) return;
                        Directory.CreateDirectory(SharedDir);
                        File.WriteAllText(Path.Combine(SharedDir, "place.auto.txt"), loc.Latitude.ToString("0.0000", Ci) + "," + loc.Longitude.ToString("0.0000", Ci));
                    }
                }
                catch (Exception)
                {
                }
            });
            t.IsBackground = true;
            t.Start();
        }
    }
}
