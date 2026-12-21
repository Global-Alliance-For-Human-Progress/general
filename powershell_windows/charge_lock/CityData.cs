// The city map data: buildings, streets, water, green areas, places and the charging stations, as
// metres east (x) and north (y) of the middle of the view. Made by make-city.ps1 from OpenStreetMap.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace ChargeLock
{
    // One building, street, lake or green area.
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

    class City
    {
        public string Name = "", Source = "";
        public double Lat0, Lon0;
        public float HalfW = 7000f, HalfH = 4375f;
        public readonly List<Poly> Buildings = new List<Poly>(), Roads = new List<Poly>(), Water = new List<Poly>(), Green = new List<Poly>();
        public readonly List<Place> Places = new List<Place>();
        public readonly List<Charger> Chargers = new List<Charger>();
        public readonly List<Poly> Lots = new List<Poly>(), Spaces = new List<Poly>();   // car parks (Kind 0 surface, 1 street side; Name holds the capacity) and the single parking bays that are mapped
        public readonly List<float[]> Trees = new List<float[]>(), Crossings = new List<float[]>();
        public readonly List<float[]> Boxes = new List<float[]>();   // the parts of a country that have every street and building: x0, y0, x1, y1 in metres
        static readonly CultureInfo Ci = CultureInfo.InvariantCulture;

        public double Lat(float y) { return Lat0 + y / 110574.0; }
        public double Lon(float x) { return Lon0 + x / (Math.Cos(Lat0 * Math.PI / 180.0) * 111320.0); }

        // The city to show: the one named in city.txt next to the settings, else zurich, else the first one found.
        public static City LoadChosen(string settingsDir)
        {
            string root = FindRoot();
            if (root == null) return null;
            string want = "switzerland";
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
            // the numbers are read straight off the line, without making a string for each
            int count = 1;
            for (int i = b + 1; i < line.Length; i++) if (line[i] == ',') count++;
            int n = count / 2;
            Poly p = new Poly();
            p.Name = line.Substring(a + 1, b - a - 1);
            p.X = new float[n]; p.Y = new float[n];
            int pos = b + 1, x = 0, y = 0;
            for (int i = 0; i < n; i++)
            {
                x += ReadInt(line, ref pos); y += ReadInt(line, ref pos);
                p.X[i] = x / 10f; p.Y[i] = y / 10f;
            }
            p.Kind = int.Parse(kindText, Ci);
            p.Finish();
            return p;
        }

        // the next whole number of the line (may be negative), and the place after the comma that ends it
        static int ReadInt(string s, ref int pos)
        {
            bool neg = false;
            if (pos < s.Length && s[pos] == '-') { neg = true; pos++; }
            int v = 0;
            while (pos < s.Length && s[pos] != ',') { v = v * 10 + (s[pos] - '0'); pos++; }
            pos++;
            return neg ? -v : v;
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
            // the layers are read side by side
            List<float[]> trees = c.Trees, crossings = c.Crossings;
            System.Threading.Tasks.Parallel.Invoke(
                delegate () { ReadPolys(dir, "buildings.txt", c.Buildings); },
                delegate () { ReadPolys(dir, "roads.txt", c.Roads); },
                delegate () { ReadPolys(dir, "water.txt", c.Water); ReadPolys(dir, "green.txt", c.Green); },
                delegate () { ReadPolys(dir, "parking.txt", c.Lots); ReadPolys(dir, "spaces.txt", c.Spaces); },
                delegate ()
                {
                    foreach (string line in Lines(dir, "trees.txt")) { string[] xy = line.Split(','); trees.Add(new float[] { int.Parse(xy[0], Ci) / 10f, int.Parse(xy[1], Ci) / 10f }); }
                    foreach (string line in Lines(dir, "crossings.txt")) { string[] xy = line.Split(','); crossings.Add(new float[] { int.Parse(xy[0], Ci) / 10f, int.Parse(xy[1], Ci) / 10f }); }
                });
            string bx = Path.Combine(dir, "boxes.txt");
            if (File.Exists(bx))
                foreach (string l in File.ReadAllLines(bx))
                {
                    string[] q = l.Split('|')[0].Split(',');
                    if (q.Length == 4) c.Boxes.Add(new float[] { float.Parse(q[0], Ci), float.Parse(q[1], Ci), float.Parse(q[2], Ci), float.Parse(q[3], Ci) });
                }
            foreach (string line in Lines(dir, "places.txt"))
            {
                string[] f = line.Split('|');
                string[] xy = f[2].Split(',');
                Place p = new Place();
                p.Kind = int.Parse(f[0], Ci); p.Name = f[1];
                p.X = int.Parse(xy[0], Ci) / 10f; p.Y = int.Parse(xy[1], Ci) / 10f;
                c.Places.Add(p);
            }
            foreach (string line in Lines(dir, "chargers.txt"))
            {
                string[] f = line.Split('|');
                string[] xy = f[2].Split(',');
                Charger ch = new Charger();
                ch.Cap = int.Parse(f[0], Ci); ch.Name = f[1];
                ch.X = int.Parse(xy[0], Ci) / 10f; ch.Y = int.Parse(xy[1], Ci) / 10f;
                c.Chargers.Add(ch);
            }
            return c;
        }

        // is a place where the map has every street and building (always true for a single city)
        public bool InDetail(float x, float y)
        {
            if (Boxes.Count == 0) return true;
            foreach (float[] b in Boxes) if (x >= b[0] && x <= b[2] && y >= b[1] && y <= b[3]) return true;
            return false;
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
