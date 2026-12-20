// The city map data: buildings, streets, railways, water, green areas, places, charging stations, power plants,
// substations and power lines, as
// metres east (x) and north (y) of the middle of the view. Made by make-city.ps1 from OpenStreetMap.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace ChargeLock
{
    // One building, street, railway, lake or green area.
    class Poly
    {
        public float[] X, Y;
        public int Kind;          // buildings: 0 home 1 business 2 industrial 3 outbuilding; roads: 0 motorway .. 6 footpath
        public string Name = "";
        public float MinX = 1e9f, MinY = 1e9f, MaxX = -1e9f, MaxY = -1e9f, Cx, Cy;

        public void Finish()
        {
            float sx = 0f, sy = 0f;
            for (int i = 0; i < X.Length; i++)
            {
                if (X[i] < MinX) MinX = X[i]; if (X[i] > MaxX) MaxX = X[i];
                if (Y[i] < MinY) MinY = Y[i]; if (Y[i] > MaxY) MaxY = Y[i];
                sx += X[i]; sy += Y[i];
            }
            Cx = sx / X.Length; Cy = sy / Y.Length;
        }
    }

    class Place
    {
        public string Name;
        public int Kind;   // 0 city 1 town 2 village 3 smaller
        public float X, Y;
    }

    class Charger { public float X, Y; public int Cap; public string Name; }

    // a power plant or generator; the big ones can be well outside the view
    class Plant
    {
        public string Source, Name;
        public float X, Y, Mw;
        public bool Outside;
        public float Dist;
    }

    class Pt { public string Name = ""; public float X, Y, V; public int Kind; }

    class City
    {
        public string Name = "", Source = "";
        public double Lat0, Lon0;
        public float HalfW = 7000f, HalfH = 4375f;
        public readonly List<Poly> Buildings = new List<Poly>(), Roads = new List<Poly>(), Rails = new List<Poly>(),
                                   Water = new List<Poly>(), Green = new List<Poly>();
        public readonly List<Place> Places = new List<Place>();
        public readonly List<Charger> Chargers = new List<Charger>();
        public readonly List<Plant> Plants = new List<Plant>();
        public readonly List<Pt> Solar = new List<Pt>(), Substations = new List<Pt>(), Stations = new List<Pt>();
        public readonly List<Poly> PowerLines = new List<Poly>();
        static readonly CultureInfo Ci = CultureInfo.InvariantCulture;

        public double Lat(float y) { return Lat0 + y / 110574.0; }
        public double Lon(float x) { return Lon0 + x / (Math.Cos(Lat0 * Math.PI / 180.0) * 111320.0); }

        // The city to show: the one named in city.txt next to the settings, else cessy, else the first one found.
        public static City LoadChosen(string settingsDir)
        {
            string root = FindRoot();
            if (root == null) return null;
            string want = "zurich";
            try
            {
                string f = Path.Combine(settingsDir, "city.txt");
                if (File.Exists(f)) want = File.ReadAllText(f).Trim().ToLowerInvariant();
            }
            catch (Exception) { }
            string dir = Path.Combine(root, want);
            if (!Directory.Exists(dir))
            {
                string[] all = Directory.GetDirectories(root);
                if (all.Length == 0) return null;
                dir = all[0];
            }
            return Load(dir);
        }

        static string FindRoot()
        {
            string[] tries = { Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "city"), Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Path.Combine("..", "city")) };
            foreach (string t in tries) if (Directory.Exists(t)) return t;
            return null;
        }

        static IEnumerable<string> Lines(string dir, string name)
        {
            string path = Path.Combine(dir, name);
            Stream raw = null;
            if (File.Exists(path + ".gz") && new FileInfo(path + ".gz").Length > 20) raw = new GZipStream(File.OpenRead(path + ".gz"), CompressionMode.Decompress);
            else if (File.Exists(path)) raw = File.OpenRead(path);
            if (raw == null) yield break;
            using (StreamReader r = new StreamReader(raw, Encoding.UTF8))
            {
                string line;
                while ((line = r.ReadLine()) != null) if (line.Length > 0) yield return line;
            }
        }

        static Poly Decode(string line, out string kindText)
        {
            int a = line.IndexOf('|'), b = line.IndexOf('|', a + 1);
            kindText = line.Substring(0, a);
            string[] nums = line.Substring(b + 1).Split(',');
            int n = nums.Length / 2;
            Poly p = new Poly();
            p.Name = line.Substring(a + 1, b - a - 1);
            p.X = new float[n]; p.Y = new float[n];
            int x = 0, y = 0;
            for (int i = 0; i < n; i++)
            {
                x += int.Parse(nums[2 * i], Ci); y += int.Parse(nums[2 * i + 1], Ci);
                p.X[i] = x / 10f; p.Y[i] = y / 10f;
            }
            p.Kind = int.Parse(kindText, Ci);
            p.Finish();
            return p;
        }

        static void ReadPolys(string dir, string file, List<Poly> into)
        {
            foreach (string line in Lines(dir, file))
            {
                string k;
                Poly p = Decode(line, out k);
                if (p.X.Length >= 2) into.Add(p);
            }
        }

        static void ReadPoints(string dir, string file, List<Pt> into)
        {
            foreach (string line in Lines(dir, file))
            {
                string[] f = line.Split('|');
                string[] xy = f[2].Split(',');
                Pt p = new Pt();
                p.Kind = int.Parse(f[0], Ci); p.Name = f[1];
                p.X = int.Parse(xy[0], Ci) / 10f; p.Y = int.Parse(xy[1], Ci) / 10f;
                if (xy.Length > 2) p.V = int.Parse(xy[2], Ci) / 1000f;
                into.Add(p);
            }
        }

        public static City Load(string dir)
        {
            City c = new City();
            string meta = Path.Combine(dir, "meta.txt");
            if (File.Exists(meta))
                foreach (string l in File.ReadAllLines(meta))
                {
                    int i = l.IndexOf('=');
                    if (i < 0) continue;
                    string k = l.Substring(0, i), v = l.Substring(i + 1);
                    if (k == "name") c.Name = v;
                    else if (k == "lat0") c.Lat0 = double.Parse(v, Ci);
                    else if (k == "lon0") c.Lon0 = double.Parse(v, Ci);
                    else if (k == "halfw") c.HalfW = float.Parse(v, Ci);
                    else if (k == "halfh") c.HalfH = float.Parse(v, Ci);
                    else if (k == "source") c.Source = v;
                }
            ReadPolys(dir, "buildings.txt", c.Buildings);
            ReadPolys(dir, "roads.txt", c.Roads);
            ReadPolys(dir, "rail.txt", c.Rails);
            ReadPolys(dir, "water.txt", c.Water);
            ReadPolys(dir, "green.txt", c.Green);
            foreach (string line in Lines(dir, "places.txt"))
            {
                string[] f = line.Split('|');
                string[] xy = f[2].Split(',');
                Place p = new Place();
                p.Kind = int.Parse(f[0], Ci); p.Name = f[1];
                p.X = int.Parse(xy[0], Ci) / 10f; p.Y = int.Parse(xy[1], Ci) / 10f;
                c.Places.Add(p);
            }
            ReadPolys(dir, "powerlines.txt", c.PowerLines);
            foreach (string line in Lines(dir, "chargers.txt"))
            {
                string[] f = line.Split('|');
                string[] xy = f[2].Split(',');
                Charger ch = new Charger();
                ch.Cap = int.Parse(f[0], Ci); ch.Name = f[1];
                ch.X = int.Parse(xy[0], Ci) / 10f; ch.Y = int.Parse(xy[1], Ci) / 10f;
                c.Chargers.Add(ch);
            }
            foreach (string line in Lines(dir, "plants.txt"))
            {
                string[] f = line.Split('|');
                string[] xy = f[2].Split(',');
                Plant p = new Plant();
                p.Source = f[0]; p.Name = f[1];
                p.X = int.Parse(xy[0], Ci) / 10f; p.Y = int.Parse(xy[1], Ci) / 10f;
                p.Mw = xy.Length > 2 ? int.Parse(xy[2], Ci) / 10f : 0f;
                p.Dist = (float)Math.Sqrt(p.X * p.X + p.Y * p.Y);
                p.Outside = Math.Abs(p.X) > c.HalfW * 0.97f || Math.Abs(p.Y) > c.HalfH * 0.97f;
                c.Plants.Add(p);
            }
            ReadPoints(dir, "solar.txt", c.Solar);
            ReadPoints(dir, "substations.txt", c.Substations);
            ReadPoints(dir, "stations.txt", c.Stations);
            return c;
        }

        // the name of the nearest place, for "near Gex"
        public string NearestPlace(float x, float y)
        {
            string best = Name.ToUpperInvariant();
            float bd = float.MaxValue;
            foreach (Place p in Places)
            {
                if (p.Kind > 2) continue;
                float d = (p.X - x) * (p.X - x) + (p.Y - y) * (p.Y - y);
                if (d < bd) { bd = d; best = p.Name.ToUpperInvariant(); }
            }
            return best;
        }
    }
}
