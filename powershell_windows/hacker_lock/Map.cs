// A real city for the street pane: the streets, buildings, parks and water of one of six cities (London, Paris, Berlin, Tokyo,
// Hong Kong, Sydney) from OpenStreetMap, read from the packs in the city folder next to the program. Coordinates are turned into
// world units (Scale pixels to the metre at zoom 1, x to the east, y to the south) and every layer gets a grid so that only what the
// camera sees is drawn. Map data (c) OpenStreetMap contributors, ODbL.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace HackerLock
{
    class Poly
    {
        public PointF[] P;
        public int Kind;          // buildings: 0 home 1 business 2 industrial 3 outbuilding; roads: 0 motorway .. 6 footpath; water: 0 lake 1 river
        public string Name = "";
        public float MinX = 1e9f, MinY = 1e9f, MaxX = -1e9f, MaxY = -1e9f, Len;

        public void Finish()
        {
            for (int i = 0; i < P.Length; i++)
            {
                if (P[i].X < MinX) MinX = P[i].X; if (P[i].X > MaxX) MaxX = P[i].X;
                if (P[i].Y < MinY) MinY = P[i].Y; if (P[i].Y > MaxY) MaxY = P[i].Y;
                if (i > 0) { float dx = P[i].X - P[i - 1].X, dy = P[i].Y - P[i - 1].Y; Len += (float)Math.Sqrt(dx * dx + dy * dy); }
            }
        }
    }

    // a layer cut into squares, so a query for the part the camera sees only looks at the polygons there
    class PolyGrid
    {
        public const float Cell = 240f;
        readonly List<int>[] cells; readonly int cols, rows;
        readonly int[] seen; int stamp;

        public PolyGrid(List<Poly> polys, float w, float h)
        {
            cols = (int)(w / Cell) + 1; rows = (int)(h / Cell) + 1;
            cells = new List<int>[cols * rows]; seen = new int[polys.Count];
            for (int i = 0; i < polys.Count; i++)
            {
                Poly p = polys[i];
                int x0 = Math.Max(0, (int)(p.MinX / Cell)), x1 = Math.Min(cols - 1, (int)(p.MaxX / Cell)), y0 = Math.Max(0, (int)(p.MinY / Cell)), y1 = Math.Min(rows - 1, (int)(p.MaxY / Cell));
                for (int x = x0; x <= x1; x++) for (int y = y0; y <= y1; y++) { int k = y * cols + x; if (cells[k] == null) cells[k] = new List<int>(); cells[k].Add(i); }
            }
        }

        public void Query(float x0, float y0, float x1, float y1, List<int> into)
        {
            into.Clear(); stamp++;
            int cx0 = Math.Max(0, (int)(x0 / Cell)), cx1 = Math.Min(cols - 1, (int)(x1 / Cell)), cy0 = Math.Max(0, (int)(y0 / Cell)), cy1 = Math.Min(rows - 1, (int)(y1 / Cell));
            for (int x = cx0; x <= cx1; x++)
                for (int y = cy0; y <= cy1; y++)
                {
                    List<int> l = cells[y * cols + x];
                    if (l == null) continue;
                    foreach (int i in l) if (seen[i] != stamp) { seen[i] = stamp; into.Add(i); }
                }
        }
    }

    class RealCity
    {
        public const float Scale = 1.5f;                  // pixels to the metre at zoom 1
        public string Name = "";
        public float HalfW = 4200f, HalfH = 2625f;        // metres either side of the middle
        public float W, H;                                // size in world units
        public readonly List<Poly> Buildings = new List<Poly>(), Roads = new List<Poly>(), Water = new List<Poly>(), Green = new List<Poly>();
        public PolyGrid BuildingGrid, RoadGrid, WaterGrid, GreenGrid;
        static readonly CultureInfo Ci = CultureInfo.InvariantCulture;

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

        static int ReadInt(string s, ref int pos)
        {
            bool neg = false;
            if (pos < s.Length && s[pos] == '-') { neg = true; pos++; }
            int v = 0;
            while (pos < s.Length && s[pos] != ',') { v = v * 10 + (s[pos] - '0'); pos++; }
            pos++;
            return neg ? -v : v;
        }

        // a line is  kind|name|x,y,dx,dy,...  (tenths of a metre from the middle, each point as the step from the one before)
        void ReadPolys(string dir, string file, List<Poly> into)
        {
            foreach (string line in Lines(dir, file))
            {
                int a = line.IndexOf('|'), b = a < 0 ? -1 : line.IndexOf('|', a + 1);
                if (b < 0) continue;
                int count = 1;
                for (int i = b + 1; i < line.Length; i++) if (line[i] == ',') count++;
                int n = count / 2;
                if (n < 2) continue;
                Poly p = new Poly(); p.P = new PointF[n];
                int pos = b + 1, x = 0, y = 0;
                for (int i = 0; i < n; i++)
                {
                    x += ReadInt(line, ref pos); y += ReadInt(line, ref pos);
                    p.P[i] = new PointF((x / 10f + HalfW) * Scale, (HalfH - y / 10f) * Scale);
                }
                p.Kind = int.Parse(line.Substring(0, a), Ci);
                p.Name = line.Substring(a + 1, b - a - 1);
                p.Finish();
                into.Add(p);
            }
        }

        // the packs that are there
        public static List<string> Packs()
        {
            List<string> found = new List<string>();
            foreach (string root in new string[] { Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "city"), Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Path.Combine("..", "city")) })
            {
                if (!Directory.Exists(root)) continue;
                foreach (string d in Directory.GetDirectories(root)) if (File.Exists(Path.Combine(d, "meta.txt"))) found.Add(d);
                if (found.Count > 0) break;
            }
            return found;
        }

        public static RealCity Load(string dir)
        {
            RealCity c = new RealCity();
            foreach (string l in File.ReadAllLines(Path.Combine(dir, "meta.txt")))
            {
                int i = l.IndexOf('=');
                if (i < 0) continue;
                string k = l.Substring(0, i), v = l.Substring(i + 1);
                if (k == "name") c.Name = v; else if (k == "halfw") c.HalfW = float.Parse(v, Ci); else if (k == "halfh") c.HalfH = float.Parse(v, Ci);
            }
            c.W = c.HalfW * 2f * Scale; c.H = c.HalfH * 2f * Scale;
            System.Threading.Tasks.Parallel.Invoke(
                delegate () { c.ReadPolys(dir, "buildings.txt", c.Buildings); },
                delegate () { c.ReadPolys(dir, "roads.txt", c.Roads); },
                delegate () { c.ReadPolys(dir, "water.txt", c.Water); c.ReadPolys(dir, "green.txt", c.Green); });
            System.Threading.Tasks.Parallel.Invoke(
                delegate () { c.BuildingGrid = new PolyGrid(c.Buildings, c.W, c.H); },
                delegate () { c.RoadGrid = new PolyGrid(c.Roads, c.W, c.H); },
                delegate () { c.WaterGrid = new PolyGrid(c.Water, c.W, c.H); c.GreenGrid = new PolyGrid(c.Green, c.W, c.H); });
            return c;
        }
    }
}
