// A real city: the streets, buildings, parks and water of New York (Midtown Manhattan) from OpenStreetMap, read from the
// pack in city\newyork (made by charge_lock\make-city.ps1). From it: the big picture the camera looks at, and the network
// of real streets the people and cars move along, with the traffic lights at the junctions.
// Map data (c) OpenStreetMap contributors, ODbL.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace HackerLock
{
    class Poly
    {
        public float[] X, Y;
        public int Kind;          // buildings: 0 home 1 business 2 industrial 3 outbuilding; roads: 0 motorway .. 6 footpath; water: 0 lake 1 river
        public float MinX = 1e9f, MinY = 1e9f, MaxX = -1e9f, MaxY = -1e9f;

        public void Finish()
        {
            for (int i = 0; i < X.Length; i++)
            {
                if (X[i] < MinX) MinX = X[i]; if (X[i] > MaxX) MaxX = X[i];
                if (Y[i] < MinY) MinY = Y[i]; if (Y[i] > MaxY) MaxY = Y[i];
            }
        }
    }

    class RealCity
    {
        public string Name = "";
        public float HalfW = 4200f, HalfH = 2625f;     // metres either side of the middle
        public bool Generated;                         // made up for a field site, not from a map
        public float CarShare = 0.3f;                 // how many of the people are in cars (more out in the country)
        public readonly List<Poly> Buildings = new List<Poly>(), Roads = new List<Poly>(), Water = new List<Poly>(), Green = new List<Poly>();
        public readonly List<float[]> Crossings = new List<float[]>();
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

        static void ReadPolys(string dir, string file, List<Poly> into)
        {
            foreach (string line in Lines(dir, file))
            {
                int a = line.IndexOf('|'), b = line.IndexOf('|', a + 1);
                int count = 1;
                for (int i = b + 1; i < line.Length; i++) if (line[i] == ',') count++;
                int n = count / 2;
                if (n < 2) continue;
                Poly p = new Poly();
                p.X = new float[n]; p.Y = new float[n];
                int pos = b + 1, x = 0, y = 0;
                for (int i = 0; i < n; i++) { x += ReadInt(line, ref pos); y += ReadInt(line, ref pos); p.X[i] = x / 10f; p.Y[i] = y / 10f; }
                p.Kind = int.Parse(line.Substring(0, a), Ci);
                p.Finish();
                into.Add(p);
            }
        }

        public static bool Exists(string pack)
        {
            foreach (string t in new string[] { Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "city"), Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Path.Combine("..", "city")) })
                if (File.Exists(Path.Combine(t, Path.Combine(pack, "meta.txt")))) return true;
            return false;
        }

        public static RealCity Load(string pack)
        {
            string[] tries = { Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "city"), Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Path.Combine("..", "city")) };
            string root = null;
            foreach (string t in tries) if (Directory.Exists(t)) { root = t; break; }
            if (root == null) throw new InvalidOperationException("No city map found next to the program (the city folder).");
            string dir = Path.Combine(root, pack);
            RealCity c = new RealCity();
            string meta = Path.Combine(dir, "meta.txt");
            if (File.Exists(meta))
                foreach (string l in File.ReadAllLines(meta))
                {
                    int i = l.IndexOf('=');
                    if (i < 0) continue;
                    string k = l.Substring(0, i), v = l.Substring(i + 1);
                    if (k == "name") c.Name = v; else if (k == "halfw") c.HalfW = float.Parse(v, Ci); else if (k == "halfh") c.HalfH = float.Parse(v, Ci);
                }
            System.Threading.Tasks.Parallel.Invoke(
                delegate () { ReadPolys(dir, "buildings.txt", c.Buildings); },
                delegate () { ReadPolys(dir, "roads.txt", c.Roads); },
                delegate () { ReadPolys(dir, "water.txt", c.Water); ReadPolys(dir, "green.txt", c.Green); },
                delegate ()
                {
                    foreach (string line in Lines(dir, "crossings.txt")) { string[] xy = line.Split(','); c.Crossings.Add(new float[] { int.Parse(xy[0], Ci) / 10f, int.Parse(xy[1], Ci) / 10f }); }
                });
            return c;
        }
    }

    // ---------------------------------------------------------------------------------------------- the street network

    class NetEdge
    {
        public int A, B;                 // the two ends (nodes)
        public float Len, Dx, Dy;        // length in metres and the unit vector from A to B
        public byte Cls;                 // 0 motorway .. 6 footpath
        public bool CarOk;               // cars can use it (a street, in the biggest connected part)
        public byte GroupA, GroupB;      // which of the two phases of the lights at each end it belongs to
        public float Width { get { return Cls <= 6 ? NetWidth[Cls] : 3f; } }
        public static readonly float[] NetWidth = { 14f, 10f, 8f, 7f, 5.5f, 3.5f, 1.6f };
    }

    class RoadNet
    {
        public float[] NX, NY;
        public NetEdge[] E;
        public int[][] At;               // the streets at each node
        public bool[] Signal;            // the node has traffic lights
        public int[] Phase;              // how far its round is out of step with the others (seconds)
        public readonly List<int> SignalNodes = new List<int>();
        readonly Dictionary<long, List<int>> grid = new Dictionary<long, List<int>>();
        const float Cell = 60f;
        readonly float hw, hh;
        public RoadNet(RealCity c)
        {
            hw = c.HalfW; hh = c.HalfH;
            Dictionary<long, int> index = new Dictionary<long, int>();
            List<float> nx = new List<float>(), ny = new List<float>();
            List<NetEdge> edges = new List<NetEdge>();
            Func<float, float, int> node = delegate (float x, float y)
            {
                long key = ((long)Math.Round(x * 2f) << 32) ^ (uint)(int)Math.Round(y * 2f);
                int id;
                if (index.TryGetValue(key, out id)) return id;
                id = nx.Count; nx.Add(x); ny.Add(y); index[key] = id; return id;
            };
            foreach (Poly p in c.Roads)
            {
                if (p.Kind > 6) continue;
                int prev = node(p.X[0], p.Y[0]);
                for (int i = 1; i < p.X.Length; i++)
                {
                    int cur = node(p.X[i], p.Y[i]);
                    if (cur != prev)
                    {
                        float dx = nx[cur] - nx[prev], dy = ny[cur] - ny[prev], len = (float)Math.Sqrt(dx * dx + dy * dy);
                        if (len > 0.3f)
                        {
                            NetEdge e = new NetEdge(); e.A = prev; e.B = cur; e.Len = len; e.Dx = dx / len; e.Dy = dy / len; e.Cls = (byte)p.Kind;
                            edges.Add(e);
                        }
                    }
                    prev = cur;
                }
            }
            NX = nx.ToArray(); NY = ny.ToArray(); E = edges.ToArray();
            int n = NX.Length;
            List<int>[] at = new List<int>[n];
            for (int i = 0; i < E.Length; i++)
            {
                if (at[E[i].A] == null) at[E[i].A] = new List<int>(); at[E[i].A].Add(i);
                if (at[E[i].B] == null) at[E[i].B] = new List<int>(); at[E[i].B].Add(i);
            }
            At = new int[n][];
            for (int i = 0; i < n; i++) At[i] = at[i] == null ? new int[0] : at[i].ToArray();
            // the biggest connected part of the streets cars can use
            int[] comp = new int[n]; for (int i = 0; i < n; i++) comp[i] = -1;
            int best = -1, bestSize = 0, id2 = 0;
            Stack<int> st = new Stack<int>();
            for (int s = 0; s < n; s++)
            {
                if (comp[s] >= 0) continue;
                bool any = false; foreach (int ei in At[s]) if (E[ei].Cls <= 5) any = true;
                if (!any) continue;
                int size = 0; comp[s] = id2; st.Push(s);
                while (st.Count > 0)
                {
                    int u = st.Pop(); size++;
                    foreach (int ei in At[u]) { if (E[ei].Cls > 5) continue; int v = E[ei].A == u ? E[ei].B : E[ei].A; if (comp[v] < 0) { comp[v] = id2; st.Push(v); } }
                }
                if (size > bestSize) { bestSize = size; best = id2; }
                id2++;
            }
            foreach (NetEdge e in E) e.CarOk = e.Cls <= 5 && comp[e.A] == best && comp[e.B] == best;
            // the lights: where at least three streets for cars meet and one of them is a real street (a tertiary or bigger)
            Signal = new bool[n]; Phase = new int[n];
            for (int i = 0; i < n; i++)
            {
                int cars = 0, major = 9; float ax = 0f, ay = 0f; bool first = true;
                foreach (int ei in At[i]) if (E[ei].CarOk) { cars++; major = Math.Min(major, E[ei].Cls); }
                if (cars < 3 || major > 3) continue;
                Signal[i] = true; Phase[i] = (i * 37) % 30; SignalNodes.Add(i);
                foreach (int ei in At[i])
                {
                    NetEdge e = E[ei]; if (!e.CarOk) continue;
                    float dx = e.A == i ? e.Dx : -e.Dx, dy = e.A == i ? e.Dy : -e.Dy;
                    if (first) { ax = dx; ay = dy; first = false; }
                    byte g = (byte)(Math.Abs(dx * ax + dy * ay) > 0.7f ? 0 : 1);
                    if (e.A == i) e.GroupA = g; else e.GroupB = g;
                }
            }
            // a picture of where the streets are, to find the nearest one
            for (int i = 0; i < E.Length; i++)
            {
                NetEdge e = E[i];
                int steps = Math.Max(1, (int)(e.Len / (Cell * 0.5f)));
                long last = long.MinValue;
                for (int k = 0; k <= steps; k++)
                {
                    float x = NX[e.A] + e.Dx * e.Len * k / steps, y = NY[e.A] + e.Dy * e.Len * k / steps;
                    long key = GKey((int)Math.Floor(x / Cell), (int)Math.Floor(y / Cell));
                    if (key == last) continue; last = key;
                    List<int> l; if (!grid.TryGetValue(key, out l)) { l = new List<int>(); grid[key] = l; }
                    if (l.Count == 0 || l[l.Count - 1] != i) l.Add(i);
                }
            }
        }

        static long GKey(int x, int y) { return ((long)x << 32) ^ (uint)y; }

        // the shortest way between two nodes over the streets cars can use, as the streets to take and which way along each (Dijkstra)
        public List<int[]> Path(int from, int to)
        {
            if (from == to) return new List<int[]>();
            int n = NX.Length;
            float[] dist = new float[n]; int[] prevE = new int[n]; bool[] done = new bool[n];
            for (int i = 0; i < n; i++) { dist[i] = float.MaxValue; prevE[i] = -1; }
            dist[from] = 0f;
            // a binary heap of (distance, node)
            List<float> hk = new List<float>(); List<int> hv = new List<int>();
            Action<float, int> push = delegate (float k, int v)
            {
                hk.Add(k); hv.Add(v); int c = hk.Count - 1;
                while (c > 0) { int p = (c - 1) / 2; if (hk[p] <= hk[c]) break; float tk = hk[p]; hk[p] = hk[c]; hk[c] = tk; int tv = hv[p]; hv[p] = hv[c]; hv[c] = tv; c = p; }
            };
            push(0f, from);
            int reached = 0;
            while (hk.Count > 0)
            {
                int u = hv[0]; float du = hk[0];
                int last = hk.Count - 1; hk[0] = hk[last]; hv[0] = hv[last]; hk.RemoveAt(last); hv.RemoveAt(last);
                int c0 = 0;
                while (true) { int l = 2 * c0 + 1, r = l + 1, m = c0; if (l < hk.Count && hk[l] < hk[m]) m = l; if (r < hk.Count && hk[r] < hk[m]) m = r; if (m == c0) break; float tk = hk[m]; hk[m] = hk[c0]; hk[c0] = tk; int tv = hv[m]; hv[m] = hv[c0]; hv[c0] = tv; c0 = m; }
                if (done[u]) continue;
                done[u] = true; reached++;
                if (u == to) break;
                foreach (int ei in At[u])
                {
                    NetEdge e = E[ei];
                    if (!e.CarOk) continue;
                    int v = e.A == u ? e.B : e.A;
                    float nd = du + e.Len;
                    if (nd < dist[v]) { dist[v] = nd; prevE[v] = ei; push(nd, v); }
                }
            }
            if (prevE[to] < 0) return null;
            List<int[]> path = new List<int[]>();
            for (int v = to; v != from;)
            {
                int ei = prevE[v]; NetEdge e = E[ei];
                bool fwd = e.B == v;                  // going from A to B ends at v
                path.Add(new int[] { ei, fwd ? 1 : 0 });
                v = fwd ? e.A : e.B;
            }
            path.Reverse();
            return path;
        }

        // 0 green, 1 amber, 2 red, for one of the two phases of the lights at a node
        public int Light(int node, int group, double age)
        {
            double t = (age + Phase[node]) % 30.0;
            return group == 0 ? (t < 13.0 ? 0 : t < 15.0 ? 1 : 2) : (t < 15.0 ? 2 : t < 28.0 ? 0 : 1);
        }

        // the nearest street to a place (metres), the distance along it and how far off it is; carOnly leaves out the footpaths
        public int Nearest(float x, float y, bool carOnly, out float along, out float dist)
        {
            along = 0f; dist = float.MaxValue;
            int cx = (int)Math.Floor(x / Cell), cy = (int)Math.Floor(y / Cell), best = -1;
            for (int gx = cx - 1; gx <= cx + 1; gx++)
                for (int gy = cy - 1; gy <= cy + 1; gy++)
                {
                    List<int> l;
                    if (!grid.TryGetValue(GKey(gx, gy), out l)) continue;
                    foreach (int ei in l)
                    {
                        NetEdge e = E[ei];
                        if (carOnly && !e.CarOk) continue;
                        float t = (x - NX[e.A]) * e.Dx + (y - NY[e.A]) * e.Dy;
                        t = Math.Max(0f, Math.Min(e.Len, t));
                        float qx = NX[e.A] + e.Dx * t, qy = NY[e.A] + e.Dy * t, d = (qx - x) * (qx - x) + (qy - y) * (qy - y);
                        if (d < dist) { dist = d; best = ei; along = t; }
                    }
                }
            dist = best < 0 ? float.MaxValue : (float)Math.Sqrt(dist);
            return best;
        }
    }

    // ---------------------------------------------------------------------------------------------- the picture

    class CityMap
    {
        public const int MW = 5120, MH = 3200;
        public volatile Bitmap Img;
        public volatile RealCity City;
        public volatile RoadNet Net;
        public float S;                                  // map pixels a metre

        public float Px(float x) { return (x + City.HalfW) * S; }
        public float Py(float y) { return (City.HalfH - y) * S; }

        public void Dispose() { Bitmap b = Img; Img = null; Net = null; if (b != null) try { b.Dispose(); } catch (Exception) { } }

        public string Pack = "";
        public volatile bool Failed;

        public int Gen;                                  // for a field site: which place the slot had when this was made

        public void BuildAsync(string pack) { BuildAsync(pack, null); }

        public void BuildAsync(string pack, CityInfo site)
        {
            System.Threading.Thread th = new System.Threading.Thread(delegate ()
            {
                try
                {
                    Pack = pack;
                    RealCity c = site != null ? SiteGen.Make(site.Seed, site.Kind) : RealCity.Load(pack);
                    S = MW / (2f * c.HalfW);
                    City = c;
                    RoadNet net = new RoadNet(c);
                    Net = net;
                    Img = Paint(c, net);
                    string dump = Environment.GetEnvironmentVariable("HL_MAPDUMP");   // test only: the whole city as one picture
                    if (dump != null)
                        using (Bitmap small = new Bitmap(2560, 1600))
                        using (Graphics sg = Graphics.FromImage(small))
                        {
                            sg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            sg.DrawImage(Img, new Rectangle(0, 0, 2560, 1600), 0, 0, MW, MH, GraphicsUnit.Pixel);
                            small.Save(dump, ImageFormat.Png);
                        }
                }
                catch (Exception ex) { Failed = true; Program.Log(ex); }
            });
            th.IsBackground = true;
            th.Priority = System.Threading.ThreadPriority.BelowNormal;
            th.Start();
        }

        PointF[] Pts(Poly p)
        {
            PointF[] r = new PointF[p.X.Length];
            for (int i = 0; i < r.Length; i++) r[i] = new PointF(Px(p.X[i]), Py(p.Y[i]));
            return r;
        }

        Bitmap Paint(RealCity c, RoadNet net)
        {
            Bitmap bmp = new Bitmap(MW, MH, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.FromArgb(14, 17, 23));
                using (SolidBrush park = new SolidBrush(Color.FromArgb(17, 33, 25)), wood = new SolidBrush(Color.FromArgb(14, 28, 21)), field = new SolidBrush(Color.FromArgb(21, 32, 24)))
                    foreach (Poly p in c.Green) if (p.X.Length >= 3) g.FillPolygon(p.Kind == 1 ? wood : p.Kind == 2 ? field : park, Pts(p));
                using (SolidBrush water = new SolidBrush(Color.FromArgb(9, 22, 40)))
                using (Pen river = new Pen(Color.FromArgb(9, 22, 40), 4f))
                    foreach (Poly p in c.Water)
                    {
                        if (p.Kind == 1) { if (p.X.Length >= 2) g.DrawLines(river, Pts(p)); }
                        else if (p.X.Length >= 3) g.FillPolygon(water, Pts(p));
                    }
                // the buildings, each a little different
                Pen edge = new Pen(Color.FromArgb(52, 58, 70), 1f);
                foreach (Poly p in c.Buildings)
                {
                    if (p.X.Length < 3 || (p.MaxX - p.MinX) * S < 1.2f && (p.MaxY - p.MinY) * S < 1.2f) continue;
                    int h = (int)(((int)(p.X[0] * 7f) * 73856093) ^ ((int)(p.Y[0] * 7f) * 19349663)) & 15;
                    int basec = p.Kind == 1 ? 40 : p.Kind == 2 ? 36 : p.Kind == 3 ? 28 : 32;
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(basec + h, basec + 5 + h, basec + 14 + h)))
                    {
                        PointF[] q = Pts(p);
                        g.FillPolygon(b, q);
                        g.DrawPolygon(edge, q);
                    }
                }
                edge.Dispose();
                // the streets: a dark edge, then the surface, the small ones first
                float[] width = NetEdge.NetWidth;
                Color[] fill = { Color.FromArgb(78, 86, 100), Color.FromArgb(70, 78, 92), Color.FromArgb(62, 70, 84), Color.FromArgb(56, 63, 77), Color.FromArgb(48, 55, 68), Color.FromArgb(40, 46, 58), Color.FromArgb(46, 54, 52) };
                for (int pass = 0; pass < 2; pass++)
                    for (int cls = 6; cls >= 0; cls--)
                    {
                        float w = Math.Max(cls == 6 ? 0.8f : 1.4f, width[cls] * S);
                        using (Pen pen = new Pen(pass == 0 ? Color.FromArgb(20, 24, 31) : fill[cls], pass == 0 ? w + 2.2f : w))
                        {
                            pen.StartCap = pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
                            foreach (Poly p in c.Roads) if (p.Kind == cls && p.X.Length >= 2) g.DrawLines(pen, Pts(p));
                        }
                    }
                // the zebra crossings where the map has them
                using (SolidBrush z = new SolidBrush(Color.FromArgb(150, 214, 218, 222)))
                    foreach (float[] cr in c.Crossings)
                    {
                        float along, dist;
                        int ei = net.Nearest(cr[0], cr[1], false, out along, out dist);
                        if (ei < 0 || dist > 8f) continue;
                        NetEdge e = net.E[ei];
                        if (e.Cls > 4) continue;
                        float half = e.Width / 2f;
                        for (float o = -half + 0.4f; o < half - 0.3f; o += 0.9f)
                        {
                            float cx = cr[0] - e.Dy * o, cy = cr[1] + e.Dx * o;
                            PointF a = new PointF(Px(cx - e.Dx * 1.5f), Py(cy - e.Dy * 1.5f)), b2 = new PointF(Px(cx + e.Dx * 1.5f), Py(cy + e.Dy * 1.5f));
                            using (Pen zp = new Pen(Color.FromArgb(150, 214, 218, 222), Math.Max(1f, 0.5f * S))) g.DrawLine(zp, a, b2);
                        }
                    }
            }
            return bmp;
        }
    }
}
