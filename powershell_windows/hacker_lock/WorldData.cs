// The world: country borders, lakes, state borders, rivers, built-up areas and the cities (Natural Earth, public
// domain, in world\). Everything is turned into Mercator metres once, when it is loaded.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace HackerLock
{
    static class Merc
    {
        public const double R = 6378137.0;
        public static float X(double lon) { return (float)(R * lon * Math.PI / 180.0); }
        public static float Y(double lat)
        {
            lat = Math.Max(-84.0, Math.Min(84.0, lat));
            return (float)(R * Math.Log(Math.Tan(Math.PI / 4.0 + lat * Math.PI / 360.0)));
        }
        public static double Lon(float x) { return x / R * 180.0 / Math.PI; }
        public static double Lat(float y) { return (2.0 * Math.Atan(Math.Exp(y / R)) - Math.PI / 2.0) * 180.0 / Math.PI; }
    }

    class WPiece
    {
        public float[] X, Y;
        public float MinX = 1e12f, MinY = 1e12f, MaxX = -1e12f, MaxY = -1e12f;
        public int Kind;
    }

    class WCountry
    {
        public string Iso, Name;
        public readonly List<WPiece> Pieces = new List<WPiece>();
        public int Shade;
    }

    class WCity
    {
        public string Name, Iso;
        public double Lat, Lon;
        public float X, Y;
        public long Pop;
        public bool Capital, Home;
    }

    class WorldData
    {
        const double Step = 0.004;
        static readonly CultureInfo Ci = CultureInfo.InvariantCulture;
        public readonly List<WCountry> Countries = new List<WCountry>();
        public readonly List<WPiece> Lakes = new List<WPiece>(), Admin1 = new List<WPiece>(), Rivers = new List<WPiece>(), Urban = new List<WPiece>();
        public readonly List<WCity> Cities = new List<WCity>();
        string dir;

        public static WorldData Load()
        {
            WorldData w = new WorldData();
            string[] tries = { Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "world"), Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Path.Combine("..", "world")) };
            foreach (string t in tries) if (File.Exists(Path.Combine(t, "countries.txt.gz"))) { w.dir = t; break; }
            if (w.dir == null) throw new InvalidOperationException("No world map found (the world folder is missing).");
            w.ReadShapes("countries.txt", w.Countries, null);
            List<WCountry> lakes = new List<WCountry>();
            w.ReadShapes("lakes.txt", lakes, w.Lakes);
            w.ReadLayer("admin1.txt", w.Admin1);
            w.ReadLayer("rivers.txt", w.Rivers);
            w.ReadLayer("urban.txt", w.Urban);
            foreach (string line in w.Lines("places.txt"))
            {
                string[] f = line.Split('|');
                if (f.Length < 6) continue;
                WCity c = new WCity();
                c.Name = f[0]; c.Iso = f[1];
                c.Lat = double.Parse(f[2], Ci); c.Lon = double.Parse(f[3], Ci);
                c.Pop = long.Parse(f[4], Ci); c.Capital = f[5] == "1";
                c.X = Merc.X(c.Lon); c.Y = Merc.Y(c.Lat);
                w.Cities.Add(c);
            }
            w.Cities.Sort(delegate (WCity a, WCity b) { return b.Pop.CompareTo(a.Pop); });
            int shade = 0;
            foreach (WCountry c in w.Countries) c.Shade = (shade++ * 7) % 5;
            return w;
        }

        IEnumerable<string> Lines(string name)
        {
            string path = Path.Combine(dir, name);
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

        static WPiece Decode(string pts)
        {
            string[] tokens = pts.Split(' ');
            WPiece p = new WPiece();
            p.X = new float[tokens.Length]; p.Y = new float[tokens.Length];
            int x = 0, y = 0;
            for (int i = 0; i < tokens.Length; i++)
            {
                int comma = tokens[i].IndexOf(',');
                int dx = int.Parse(tokens[i].Substring(0, comma), Ci), dy = int.Parse(tokens[i].Substring(comma + 1), Ci);
                if (i == 0) { x = dx; y = dy; } else { x += dx; y += dy; }
                float mx = Merc.X(x * Step), my = Merc.Y(y * Step);
                p.X[i] = mx; p.Y[i] = my;
                if (mx < p.MinX) p.MinX = mx; if (mx > p.MaxX) p.MaxX = mx;
                if (my < p.MinY) p.MinY = my; if (my > p.MaxY) p.MaxY = my;
            }
            return p;
        }

        // C|iso|name|box then P|points for each piece
        void ReadShapes(string name, List<WCountry> countries, List<WPiece> flat)
        {
            WCountry cur = null;
            foreach (string line in Lines(name))
            {
                if (line.StartsWith("C|"))
                {
                    string[] f = line.Split('|');
                    cur = new WCountry();
                    cur.Iso = f[1]; cur.Name = f[2];
                    countries.Add(cur);
                }
                else if (line.StartsWith("P|") && cur != null)
                {
                    WPiece p = Decode(line.Substring(2));
                    cur.Pieces.Add(p);
                    if (flat != null) flat.Add(p);
                }
            }
        }

        // kind|box|points
        void ReadLayer(string name, List<WPiece> into)
        {
            foreach (string line in Lines(name))
            {
                int a = line.IndexOf('|'), b = line.IndexOf('|', a + 1);
                if (a < 0 || b < 0) continue;
                WPiece p = Decode(line.Substring(b + 1));
                p.Kind = int.Parse(line.Substring(0, a), Ci);
                into.Add(p);
            }
        }

        public string CountryName(string iso)
        {
            foreach (WCountry c in Countries) if (c.Iso == iso) return c.Name.ToUpperInvariant();
            return iso;
        }
    }
}
