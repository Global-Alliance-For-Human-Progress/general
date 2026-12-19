// Hacker Lock only: the world map data (countries, lakes, cities, roads, railways, rivers, built-up areas,
// state borders, airports and ports from Natural Earth, see world\) and the place the screensaver is
// showing. The place is, in order: one you set with set-place.ps1 (place.txt), the one Windows' own
// location service last reported (place.auto.txt, refreshed at each start unless you set a place), the country of your Windows region, and finally
// Switzerland. Nothing leaves the computer.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;

namespace Lock
{
    // One piece of land, water, road or rail as longitude / latitude points, with its box.
    class Piece
    {
        public double[] Lon, Lat;
        public int Kind;   // roads: 0 motorway, 1 secondary highway, 2 other road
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

    // An airport or a port.
    class Poi
    {
        public bool Airport;
        public string Code, Name;
        public double Lat, Lon;
        public int Size;   // airports: 0 small, 1 medium, 2 major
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
        const double Step = 0.004;
        public static readonly List<Country> Countries = new List<Country>();
        public static readonly List<Country> Lakes = new List<Country>();
        public static readonly List<City> Cities = new List<City>();
        public static readonly List<Poi> Points = new List<Poi>();
        // the detail layers are only read for the part of the world on the screen
        public static readonly List<Piece> Roads = new List<Piece>(), Rail = new List<Piece>(), Rivers = new List<Piece>(),
                                           Urban = new List<Piece>(), Admin1 = new List<Piece>();
        static double dMinLon, dMinLat, dMaxLon, dMaxLat;
        static bool detailLoaded;
        static bool loaded;
        static string dataDir;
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
            foreach (string t in tries) if (File.Exists(Path.Combine(t, "countries.txt.gz"))) return t;
            return null;
        }

        // a text file that may be gzipped, one line at a time
        static IEnumerable<string> Lines(string name)
        {
            string path = Path.Combine(dataDir, name);
            Stream raw = null;
            if (File.Exists(path + ".gz")) raw = new GZipStream(File.OpenRead(path + ".gz"), CompressionMode.Decompress);
            else if (File.Exists(path)) raw = File.OpenRead(path);
            if (raw == null) yield break;
            using (StreamReader r = new StreamReader(raw, Encoding.UTF8))
            {
                string line;
                while ((line = r.ReadLine()) != null) yield return line;
            }
        }

        public static void Load()
        {
            if (loaded) return;
            loaded = true;
            dataDir = DataDir();
            if (dataDir == null) return;
            try
            {
                ReadShapes("countries.txt", Countries);
                ReadShapes("lakes.txt", Lakes);
                foreach (string line in Lines("places.txt"))
                {
                    string[] f = line.Split('|');
                    if (f.Length < 6) continue;
                    City c = new City();
                    c.Name = f[0]; c.Iso = f[1];
                    c.Lat = double.Parse(f[2], Ci); c.Lon = double.Parse(f[3], Ci);
                    c.Pop = long.Parse(f[4], Ci); c.Capital = f[5] == "1";
                    Cities.Add(c);
                }
                foreach (string line in Lines("points.txt"))
                {
                    string[] f = line.Split('|');
                    if (f.Length < 6) continue;
                    Poi p = new Poi();
                    p.Airport = f[0] == "A"; p.Code = f[1]; p.Name = f[2];
                    p.Lat = double.Parse(f[3], Ci); p.Lon = double.Parse(f[4], Ci); p.Size = int.Parse(f[5], Ci);
                    Points.Add(p);
                }
            }
            catch (Exception)
            {
                // a damaged data file must never stop the screensaver: it just shows less
            }
        }

        static Piece Decode(string pts)
        {
            string[] tokens = pts.Split(' ');
            Piece p = new Piece();
            p.Lon = new double[tokens.Length]; p.Lat = new double[tokens.Length];
            int x = 0, y = 0;
            for (int i = 0; i < tokens.Length; i++)
            {
                int comma = tokens[i].IndexOf(',');
                int dx = int.Parse(tokens[i].Substring(0, comma), Ci), dy = int.Parse(tokens[i].Substring(comma + 1), Ci);
                if (i == 0) { x = dx; y = dy; } else { x += dx; y += dy; }
                double lon = x * Step, lat = y * Step;
                p.Lon[i] = lon; p.Lat[i] = lat;
                if (lon < p.MinLon) p.MinLon = lon; if (lon > p.MaxLon) p.MaxLon = lon;
                if (lat < p.MinLat) p.MinLat = lat; if (lat > p.MaxLat) p.MaxLat = lat;
            }
            return p;
        }

        static void ReadShapes(string name, List<Country> into)
        {
            Country cur = null;
            foreach (string line in Lines(name))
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
                else if (line.StartsWith("P|") && cur != null) cur.Pieces.Add(Decode(line.Substring(2)));
            }
        }

        // Reads the roads, railways and so on that lie in a box (longitude, latitude). Layers are kept between
        // calls: asking again for a box that is already covered costs nothing.
        public static void LoadDetail(double minLon, double minLat, double maxLon, double maxLat)
        {
            if (dataDir == null) return;
            if (detailLoaded && minLon >= dMinLon && minLat >= dMinLat && maxLon <= dMaxLon && maxLat <= dMaxLat) return;
            if (detailLoaded)
            {
                minLon = Math.Min(minLon, dMinLon); minLat = Math.Min(minLat, dMinLat);
                maxLon = Math.Max(maxLon, dMaxLon); maxLat = Math.Max(maxLat, dMaxLat);
            }
            dMinLon = minLon; dMinLat = minLat; dMaxLon = maxLon; dMaxLat = maxLat;
            detailLoaded = true;
            try
            {
                ReadLayer("roads.txt", Roads); ReadLayer("rail.txt", Rail); ReadLayer("rivers.txt", Rivers);
                ReadLayer("urban.txt", Urban); ReadLayer("admin1.txt", Admin1);
            }
            catch (Exception)
            {
                // the detail is a nicety: without it the map is just plainer
            }
        }

        static void ReadLayer(string name, List<Piece> into)
        {
            into.Clear();
            int x0 = (int)Math.Floor(dMinLon / Step), y0 = (int)Math.Floor(dMinLat / Step), x1 = (int)Math.Ceiling(dMaxLon / Step), y1 = (int)Math.Ceiling(dMaxLat / Step);
            foreach (string line in Lines(name))
            {
                int a = line.IndexOf('|'), b = line.IndexOf('|', a + 1);
                if (a < 0 || b < 0) continue;
                string[] box = line.Substring(a + 1, b - a - 1).Split(',');
                if (int.Parse(box[2], Ci) < x0 || int.Parse(box[0], Ci) > x1 || int.Parse(box[3], Ci) < y0 || int.Parse(box[1], Ci) > y1) continue;
                Piece p = Decode(line.Substring(b + 1));
                p.Kind = int.Parse(line.Substring(0, a), Ci);
                into.Add(p);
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
            try
            {
                if (!File.Exists(file)) return null;
                string[] all = File.ReadAllLines(file);
                return all.Length > 0 ? all[0] : null;
            }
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
            // a place you set yourself wins; "region" in place.txt means: do not use the location, use the Windows region
            string manual = ReadFirstLine(Path.Combine(SharedDir, "place.txt"));
            bool regionOnly = string.Equals((manual ?? "").Trim(), "region", StringComparison.OrdinalIgnoreCase);
            if (!found && !regionOnly && ParsePlace(manual, out lat, out lon, out label)) found = true;
            if (!found && !regionOnly && ParsePlace(ReadFirstLine(Path.Combine(SharedDir, "place.auto.txt")), out lat, out lon, out label)) found = true;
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
        public static volatile int LocationVersion;   // goes up when Windows gives a new place

        public static void RefreshFromWindows()
        {
            if (askedWindows) return;
            askedWindows = true;
            // a place you set yourself (or "region") means the location is not asked for at all
            if (File.Exists(Path.Combine(SharedDir, "place.txt"))) return;
            bool known = File.Exists(Path.Combine(SharedDir, "place.auto.txt"));
            Thread t = new Thread(delegate ()
            {
                try
                {
                    using (System.Device.Location.GeoCoordinateWatcher w = new System.Device.Location.GeoCoordinateWatcher(System.Device.Location.GeoPositionAccuracy.Default))
                    {
                        if (!w.TryStart(false, TimeSpan.FromSeconds(10))) return;
                        // Windows can take a while to produce its first fix, so keep asking for up to half a minute
                        for (int i = 0; i < 60 && w.Position.Location.IsUnknown; i++) Thread.Sleep(500);
                        System.Device.Location.GeoCoordinate loc = w.Position.Location;
                        if (loc.IsUnknown || double.IsNaN(loc.Latitude) || double.IsNaN(loc.Longitude)) return;
                        string answer = loc.Latitude.ToString("0.0000", Ci) + "," + loc.Longitude.ToString("0.0000", Ci);
                        string file = Path.Combine(SharedDir, "place.auto.txt");
                        bool changed = ReadFirstLine(file) != answer;
                        Directory.CreateDirectory(SharedDir);
                        File.WriteAllText(file, answer);
                        // a place that differs from the one in use: the screens rebuild their map around it
                        if (changed) LocationVersion++;
                    }
                }
                catch (Exception)
                {
                }
            });
            t.IsBackground = true;
            t.Start();
            // the very first time there is no answer to use yet, so wait a few seconds for one; after that the last answer is used at once
            if (!known) t.Join(6000);
        }
    }
}
