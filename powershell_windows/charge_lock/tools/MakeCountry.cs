// Builds the map of the whole of Switzerland for Charge Lock.
//
// MakeCountry <datasrc> <outdir>
//   datasrc  the folder with the detailed packs of the big cities (made by make-city.ps1), each in its own folder; the
//            nation wide layers are downloaded into datasrc\national (and kept there, so a run that stopped half way
//            carries on where it was)
//   outdir   where the merged map is written (city\switzerland)
//   download  only download the nation wide layers; merge  only merge what is downloaded
//
// Nation wide: the main roads (motorways down to tertiary roads), lakes and rivers, cities, towns and villages, and every
// electric car charging station in OpenStreetMap, all inside the border. In the big cities the detailed pack replaces the
// national roads: every street, building, car park, bay, tree and crossing. Everything is written as metres east and
// north of the middle of Switzerland, in the same format as a single city.
//
// Data: (c) OpenStreetMap contributors, ODbL. This (and make-city.ps1) is the only thing that ever uses the network.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;

static class MakeCountry
{
    static readonly CultureInfo Ci = CultureInfo.InvariantCulture;
    static readonly string[] Endpoints = { "https://maps.mail.ru/osm/tools/overpass/api/interpreter", "https://overpass-api.de/api/interpreter" };
    // the middle of Switzerland, and the size of the view that holds all of it
    const double Lat0 = 46.80, Lon0 = 8.23, HalfW = 177000, HalfH = 111000;
    static readonly double CosLat = Math.Cos(Lat0 * Math.PI / 180.0);

    static double Mx(double lon) { return (lon - Lon0) * CosLat * 111320.0; }
    static double My(double lat) { return (lat - Lat0) * 110574.0; }

    // ------------------------------------------------------------------ Overpass

    static IEnumerable Query(string ql)
    {
        ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;
        Exception last = null;
        for (int attempt = 0; attempt < 14; attempt++)
        {
            string url = Endpoints[attempt % Endpoints.Length];
            try
            {
                HttpWebRequest rq = (HttpWebRequest)WebRequest.Create(url);
                rq.Method = "POST";
                rq.UserAgent = "city-screensaver-data/1.0";
                rq.ContentType = "application/x-www-form-urlencoded";
                rq.Timeout = 420000;
                rq.ReadWriteTimeout = 420000;
                byte[] body = Encoding.UTF8.GetBytes("data=" + Uri.EscapeDataString("[out:json][timeout:300];" + ql));
                rq.ContentLength = body.Length;
                using (Stream s = rq.GetRequestStream()) s.Write(body, 0, body.Length);
                using (WebResponse rs = rq.GetResponse())
                using (StreamReader r = new StreamReader(rs.GetResponseStream(), Encoding.UTF8))
                {
                    JavaScriptSerializer js = new JavaScriptSerializer();
                    js.MaxJsonLength = int.MaxValue;
                    js.RecursionLimit = 200;
                    Dictionary<string, object> root = (Dictionary<string, object>)js.DeserializeObject(r.ReadToEnd());
                    return (IEnumerable)root["elements"];
                }
            }
            catch (Exception ex)
            {
                last = ex;
                Console.WriteLine("  retry (" + ex.Message + ")");
                System.Threading.Thread.Sleep(Math.Min(120000, 6000 + attempt * 9000));
            }
        }
        throw new Exception("Overpass failed: " + (last == null ? "" : last.Message));
    }

    static Dictionary<string, object> D(object o) { return (Dictionary<string, object>)o; }
    static string Tag(Dictionary<string, object> e, string k)
    {
        if (!e.ContainsKey("tags")) return null;
        Dictionary<string, object> t = D(e["tags"]);
        return t.ContainsKey(k) ? Convert.ToString(t[k], Ci) : null;
    }
    static double Num(object o) { return Convert.ToDouble(o, Ci); }

    static List<double[]> Geom(object g)
    {
        List<double[]> pts = new List<double[]>();
        if (g == null) return pts;
        foreach (object p in (IEnumerable)g)
        {
            Dictionary<string, object> d = D(p);
            if (d == null || !d.ContainsKey("lat")) continue;
            pts.Add(new double[] { Mx(Num(d["lon"])), My(Num(d["lat"])) });
        }
        return pts;
    }

    static string Enc(List<double[]> pts)
    {
        StringBuilder sb = new StringBuilder();
        int px = 0, py = 0;
        for (int i = 0; i < pts.Count; i++)
        {
            int x = (int)Math.Round(pts[i][0] * 10.0), y = (int)Math.Round(pts[i][1] * 10.0);
            if (i > 0) sb.Append(',');
            sb.Append(x - px).Append(',').Append(y - py);
            px = x; py = y;
        }
        return sb.ToString();
    }

    static string EncInts(List<int[]> pts)
    {
        StringBuilder sb = new StringBuilder();
        int px = 0, py = 0;
        for (int i = 0; i < pts.Count; i++)
        {
            if (i > 0) sb.Append(',');
            sb.Append(pts[i][0] - px).Append(',').Append(pts[i][1] - py);
            px = pts[i][0]; py = pts[i][1];
        }
        return sb.ToString();
    }

    static List<int[]> DecInts(string nums)
    {
        string[] f = nums.Split(',');
        List<int[]> r = new List<int[]>(f.Length / 2);
        int x = 0, y = 0;
        for (int i = 0; i + 1 < f.Length; i += 2) { x += int.Parse(f[i], Ci); y += int.Parse(f[i + 1], Ci); r.Add(new int[] { x, y }); }
        return r;
    }

    // Douglas-Peucker: fewer points, the same line to within eps decimetres
    static List<int[]> Simplify(List<int[]> p, double eps)
    {
        if (p.Count < 3) return p;
        bool[] keep = new bool[p.Count];
        keep[0] = keep[p.Count - 1] = true;
        Stack<int[]> st = new Stack<int[]>();
        st.Push(new int[] { 0, p.Count - 1 });
        while (st.Count > 0)
        {
            int[] r = st.Pop();
            int a = r[0], b = r[1];
            double ax = p[a][0], ay = p[a][1], dx = p[b][0] - ax, dy = p[b][1] - ay, L2 = dx * dx + dy * dy, best = -1; int bi = -1;
            for (int i = a + 1; i < b; i++)
            {
                double d;
                if (L2 < 1e-9) d = Math.Sqrt((p[i][0] - ax) * (p[i][0] - ax) + (p[i][1] - ay) * (p[i][1] - ay));
                else
                {
                    double t = Math.Max(0, Math.Min(1, ((p[i][0] - ax) * dx + (p[i][1] - ay) * dy) / L2));
                    double qx = ax + dx * t, qy = ay + dy * t;
                    d = Math.Sqrt((p[i][0] - qx) * (p[i][0] - qx) + (p[i][1] - qy) * (p[i][1] - qy));
                }
                if (d > best) { best = d; bi = i; }
            }
            if (best > eps && bi > 0) { keep[bi] = true; st.Push(new int[] { a, bi }); st.Push(new int[] { bi, b }); }
        }
        List<int[]> o = new List<int[]>();
        for (int i = 0; i < p.Count; i++) if (keep[i]) o.Add(p[i]);
        return o;
    }

    static void Save(string dir, string file, List<string> lines)
    {
        using (FileStream fs = File.Create(Path.Combine(dir, file + ".gz")))
        using (GZipStream gz = new GZipStream(fs, CompressionMode.Compress))
        using (StreamWriter w = new StreamWriter(gz, new UTF8Encoding(false)))
            foreach (string l in lines) w.Write(l + "\n");
        Console.WriteLine("  " + file + ": " + lines.Count);
    }

    static List<string> ReadLines(string path)
    {
        List<string> r = new List<string>();
        if (!File.Exists(path)) return r;
        using (StreamReader sr = new StreamReader(new GZipStream(File.OpenRead(path), CompressionMode.Decompress), Encoding.UTF8))
        {
            string l;
            while ((l = sr.ReadLine()) != null) if (l.Length > 0) r.Add(l);
        }
        return r;
    }

    static int RoadClass(string h)
    {
        switch (h)
        {
            case "motorway": case "motorway_link": case "trunk": case "trunk_link": return 0;
            case "primary": case "primary_link": return 1;
            case "secondary": case "secondary_link": return 2;
            default: return 3;
        }
    }

    // ------------------------------------------------------------------ the nation wide layers

    const string InCh = "area[\"ISO3166-1\"=\"CH\"]->.ch;";

    static void Tiles(string natDir)
    {
        Directory.CreateDirectory(natDir);
        double[] lats = { 45.80, 46.15, 46.50, 46.85, 47.20, 47.55, 47.85 };
        double[] lons = { 5.90, 6.40, 6.90, 7.40, 7.90, 8.40, 8.90, 9.40, 9.90, 10.55 };
        // CH_ROWS=3-5 does only those rows of tiles (so a second run can work from the other end), CH_SKIPEXTRA=1 leaves out the towns and stations
        string rowsEnv = Environment.GetEnvironmentVariable("CH_ROWS");
        int rFrom = 0, rTo = lats.Length - 2;
        if (rowsEnv != null) { string[] rr = rowsEnv.Split('-'); rFrom = int.Parse(rr[0], Ci); rTo = int.Parse(rr[1], Ci); }
        for (int r = rFrom; r <= rTo && r + 1 < lats.Length; r++)
            for (int c = 0; c + 1 < lons.Length; c++)
            {
                string bbox = lats[r].ToString(Ci) + "," + lons[c].ToString(Ci) + "," + lats[r + 1].ToString(Ci) + "," + lons[c + 1].ToString(Ci);
                string tag = "r" + r + "c" + c;
                string rf = Path.Combine(natDir, "roads_" + tag + ".txt.gz");
                if (!File.Exists(rf))
                {
                    Console.WriteLine("roads " + tag);
                    List<string> lines = new List<string>();
                    foreach (object o in Query(InCh + "way(area.ch)[\"highway\"~\"^(motorway|trunk|primary|secondary|tertiary|motorway_link|trunk_link|primary_link|secondary_link|tertiary_link)$\"](" + bbox + ");out geom;"))
                    {
                        Dictionary<string, object> el = D(o);
                        List<double[]> g = Geom(el.ContainsKey("geometry") ? el["geometry"] : null);
                        if (g.Count < 2) continue;
                        List<int[]> ip = new List<int[]>();
                        foreach (double[] q in g) ip.Add(new int[] { (int)Math.Round(q[0] * 10.0), (int)Math.Round(q[1] * 10.0) });
                        ip = Simplify(ip, 25.0);                                     // 2.5 m
                        string nm = (Tag(el, "name") ?? "").Replace("|", " ").Replace("\n", " ");
                        lines.Add(Convert.ToString(el["id"], Ci) + "|" + RoadClass(Tag(el, "highway")) + "|" + nm + "|" + EncInts(ip));
                    }
                    Save(natDir, "roads_" + tag + ".txt", lines);
                }
                string wf = Path.Combine(natDir, "water_" + tag + ".txt.gz");
                if (!File.Exists(wf))
                {
                    Console.WriteLine("water " + tag);
                    List<string> lines = new List<string>();
                    foreach (object o in Query(InCh + "(way(area.ch)[\"natural\"=\"water\"][\"water\"~\"^(lake|reservoir)$\"](" + bbox + ");relation(area.ch)[\"natural\"=\"water\"][\"water\"~\"^(lake|reservoir)$\"](" + bbox + ");way(area.ch)[\"waterway\"=\"river\"](" + bbox + "););out geom;"))
                    {
                        Dictionary<string, object> el = D(o);
                        string type = Convert.ToString(el["type"], Ci), id = Convert.ToString(el["id"], Ci);
                        if (type == "way")
                        {
                            List<double[]> g = Geom(el.ContainsKey("geometry") ? el["geometry"] : null);
                            bool line = Tag(el, "waterway") != null;
                            if (g.Count < (line ? 2 : 4)) continue;
                            List<int[]> ip = new List<int[]>();
                            foreach (double[] q in g) ip.Add(new int[] { (int)Math.Round(q[0] * 10.0), (int)Math.Round(q[1] * 10.0) });
                            ip = Simplify(ip, line ? 25.0 : 15.0);
                            lines.Add("w" + id + "|" + (line ? "1" : "0") + "||" + EncInts(ip));
                        }
                        else if (el.ContainsKey("members"))
                        {
                            List<List<double[]>> pieces = new List<List<double[]>>();
                            foreach (object mo in (IEnumerable)el["members"])
                            {
                                Dictionary<string, object> mem = D(mo);
                                if (Convert.ToString(mem["role"], Ci) != "outer" || !mem.ContainsKey("geometry")) continue;
                                List<double[]> g = Geom(mem["geometry"]);
                                if (g.Count >= 2) pieces.Add(g);
                            }
                            int k = 0;
                            foreach (List<double[]> ring in Join(pieces))
                            {
                                if (ring.Count < 4) continue;
                                List<int[]> ip = new List<int[]>();
                                foreach (double[] q in ring) ip.Add(new int[] { (int)Math.Round(q[0] * 10.0), (int)Math.Round(q[1] * 10.0) });
                                ip = Simplify(ip, 15.0);
                                lines.Add("r" + id + "_" + (k++) + "|0||" + EncInts(ip));
                            }
                        }
                    }
                    Save(natDir, "water_" + tag + ".txt", lines);
                }
            }
        if (Environment.GetEnvironmentVariable("CH_SKIPEXTRA") != null) return;
        if (!File.Exists(Path.Combine(natDir, "places.txt.gz")))
        {
            Console.WriteLine("places");
            List<string> lines = new List<string>();
            foreach (object o in Query(InCh + "node(area.ch)[\"place\"~\"^(city|town|village)$\"];out;"))
            {
                Dictionary<string, object> el = D(o);
                string nm = Tag(el, "name");
                if (nm == null) continue;
                string pl = Tag(el, "place");
                int kind = pl == "city" ? 0 : pl == "town" ? 1 : 2;
                lines.Add(kind + "|" + nm.Replace("|", " ") + "|" + Math.Round(Mx(Num(el["lon"])) * 10) + "," + Math.Round(My(Num(el["lat"])) * 10));
            }
            Save(natDir, "places.txt", lines);
        }
        if (!File.Exists(Path.Combine(natDir, "chargers.txt.gz")))
        {
            Console.WriteLine("charging stations");
            List<string> lines = new List<string>();
            foreach (object o in Query(InCh + "nwr(area.ch)[\"amenity\"=\"charging_station\"];out center tags;"))
            {
                Dictionary<string, object> el = D(o);
                double lat, lon;
                if (el.ContainsKey("lat")) { lat = Num(el["lat"]); lon = Num(el["lon"]); }
                else if (el.ContainsKey("center")) { Dictionary<string, object> c = D(el["center"]); lat = Num(c["lat"]); lon = Num(c["lon"]); }
                else continue;
                string cap = Tag(el, "capacity") ?? "2";
                int capN; if (!int.TryParse(cap, out capN) || capN < 1) capN = 2;
                string nm = (Tag(el, "operator") ?? Tag(el, "name") ?? Tag(el, "brand") ?? "").Replace("|", " ");
                lines.Add(Math.Min(capN, 40) + "|" + nm + "|" + Math.Round(Mx(lon) * 10) + "," + Math.Round(My(lat) * 10));
            }
            Save(natDir, "chargers.txt", lines);
        }
    }

    // ------------------------------------------------------------------ putting it together

    class Pack
    {
        public string Dir, Name;
        public double Lat, Lon, HalfW, HalfH;
        public double K, OffX, OffY;                // the pack's frame to the country's frame: x' = x * K + OffX, y' = y + OffY (decimetres)
        public double X0, X1, Y0, Y1;               // the pack's box in the country's frame, in decimetres
    }

    static List<Pack> Packs(string src)
    {
        List<Pack> list = new List<Pack>();
        foreach (string dir in Directory.GetDirectories(src))
        {
            string meta = Path.Combine(dir, "meta.txt");
            if (!File.Exists(meta) || Path.GetFileName(dir) == "national") continue;
            Pack p = new Pack(); p.Dir = dir; p.Name = Path.GetFileName(dir);
            foreach (string l in File.ReadAllLines(meta))
            {
                int i = l.IndexOf('='); if (i < 0) continue;
                string k = l.Substring(0, i), v = l.Substring(i + 1);
                if (k == "lat0") p.Lat = double.Parse(v, Ci); else if (k == "lon0") p.Lon = double.Parse(v, Ci);
                else if (k == "halfw") p.HalfW = double.Parse(v, Ci); else if (k == "halfh") p.HalfH = double.Parse(v, Ci);
            }
            double cosC = Math.Cos(p.Lat * Math.PI / 180.0);
            p.K = CosLat / cosC;
            p.OffX = (p.Lon - Lon0) * CosLat * 111320.0 * 10.0;
            p.OffY = (p.Lat - Lat0) * 110574.0 * 10.0;
            p.X0 = p.OffX - p.HalfW * p.K * 10.0; p.X1 = p.OffX + p.HalfW * p.K * 10.0;
            p.Y0 = p.OffY - p.HalfH * 10.0; p.Y1 = p.OffY + p.HalfH * 10.0;
            list.Add(p);
            Console.WriteLine("pack " + p.Name + " around " + p.Lat.ToString("0.0000", Ci) + "," + p.Lon.ToString("0.0000", Ci));
        }
        return list;
    }

    static int[] Move(Pack p, int[] q) { return new int[] { (int)Math.Round(q[0] * p.K + p.OffX), (int)Math.Round(q[1] + p.OffY) }; }

    // one polygon or street line of a pack: "kind|name|numbers", moved to the country's frame
    static string MovePoly(Pack p, string line, double eps)
    {
        int a = line.IndexOf('|'), b = line.IndexOf('|', a + 1);
        if (a < 0 || b < 0) return null;
        List<int[]> pts = DecInts(line.Substring(b + 1));
        for (int i = 0; i < pts.Count; i++) pts[i] = Move(p, pts[i]);
        if (eps > 0) pts = Simplify(pts, eps);
        return line.Substring(0, b + 1) + EncInts(pts);
    }

    static string MovePoint(Pack p, string xy)
    {
        string[] f = xy.Split(',');
        int[] q = Move(p, new int[] { int.Parse(f[0], Ci), int.Parse(f[1], Ci) });
        return q[0] + "," + q[1];
    }

    static void Merge(string src, string outDir)
    {
        Directory.CreateDirectory(outDir);
        string nat = Path.Combine(src, "national");
        List<Pack> packs = Packs(src);

        // streets: the nation wide ones outside the packs, then every street of every pack
        List<string> roads = new List<string>();
        HashSet<string> seen = new HashSet<string>();
        int dropped = 0;
        foreach (string file in Directory.GetFiles(nat, "roads_*.txt.gz"))
            foreach (string line in ReadLines(file))
            {
                int a = line.IndexOf('|');
                string id = line.Substring(0, a);
                if (!seen.Add(id)) continue;
                string rest = line.Substring(a + 1);
                int b = rest.IndexOf('|'), c = rest.IndexOf('|', b + 1);
                List<int[]> pts = DecInts(rest.Substring(c + 1));
                double mx = pts[pts.Count / 2][0], my = pts[pts.Count / 2][1];
                bool inside = false;
                foreach (Pack p in packs) if (mx >= p.X0 && mx <= p.X1 && my >= p.Y0 && my <= p.Y1) inside = true;
                if (inside) { dropped++; continue; }
                roads.Add(rest);
            }
        Console.WriteLine("national roads kept " + roads.Count + ", replaced by detail " + dropped);
        foreach (Pack p in packs)
            foreach (string line in ReadLines(Path.Combine(p.Dir, "roads.txt.gz")))
            {
                string m = MovePoly(p, line, 5.0);        // 0.5 m
                if (m != null) roads.Add(m);
            }
        Save(outDir, "roads.txt", roads);

        // water: lakes and rivers of the nation, the water of the packs
        List<string> water = new List<string>();
        seen.Clear();
        foreach (string file in Directory.GetFiles(nat, "water_*.txt.gz"))
            foreach (string line in ReadLines(file))
            {
                int a = line.IndexOf('|');
                if (!seen.Add(line.Substring(0, a))) continue;
                water.Add(line.Substring(a + 1));
            }
        foreach (Pack p in packs)
            foreach (string line in ReadLines(Path.Combine(p.Dir, "water.txt.gz"))) { string m = MovePoly(p, line, 5.0); if (m != null) water.Add(m); }
        Save(outDir, "water.txt", water);

        foreach (string layer in new string[] { "buildings", "green", "parking", "spaces" })
        {
            List<string> lines = new List<string>();
            foreach (Pack p in packs)
                foreach (string line in ReadLines(Path.Combine(p.Dir, layer + ".txt.gz"))) { string m = MovePoly(p, line, layer == "buildings" ? 0 : 5.0); if (m != null) lines.Add(m); }
            Save(outDir, layer + ".txt", lines);
        }
        foreach (string layer in new string[] { "trees", "crossings" })
        {
            List<string> lines = new List<string>();
            foreach (Pack p in packs)
                foreach (string line in ReadLines(Path.Combine(p.Dir, layer + ".txt.gz"))) lines.Add(MovePoint(p, line));
            Save(outDir, layer + ".txt", lines);
        }

        // places: the packs' first (they have the districts), then the towns and villages of the nation that are not there yet
        List<string> places = new List<string>();
        List<double[]> have = new List<double[]>(); List<string> haveName = new List<string>();
        foreach (Pack p in packs)
            foreach (string line in ReadLines(Path.Combine(p.Dir, "places.txt.gz")))
            {
                string[] f = line.Split('|');
                string xy = MovePoint(p, f[2]); string[] q = xy.Split(',');
                places.Add(f[0] + "|" + f[1] + "|" + xy);
                have.Add(new double[] { double.Parse(q[0], Ci), double.Parse(q[1], Ci) }); haveName.Add(f[1]);
            }
        foreach (string line in ReadLines(Path.Combine(nat, "places.txt.gz")))
        {
            string[] f = line.Split('|');
            string[] q = f[2].Split(',');
            double x = double.Parse(q[0], Ci), y = double.Parse(q[1], Ci);
            bool dup = false;
            for (int i = 0; i < have.Count && !dup; i++)
                if (haveName[i] == f[1] && Math.Abs(have[i][0] - x) < 6000 && Math.Abs(have[i][1] - y) < 6000) dup = true;
            if (!dup) places.Add(line);
        }
        Save(outDir, "places.txt", places);

        // where the detailed packs are, in metres: the close views of the map keep to these
        List<string> boxes = new List<string>();
        foreach (Pack p in packs) boxes.Add(((int)(p.X0 / 10.0)) + "," + ((int)(p.Y0 / 10.0)) + "," + ((int)(p.X1 / 10.0)) + "," + ((int)(p.Y1 / 10.0)) + "|" + p.Name);
        File.WriteAllLines(Path.Combine(outDir, "boxes.txt"), boxes.ToArray());

        // charging stations: the nation's (which include those in the packs)
        Save(outDir, "chargers.txt", ReadLines(Path.Combine(nat, "chargers.txt.gz")));

        File.WriteAllText(Path.Combine(outDir, "meta.txt"),
            "name=Switzerland\nlat0=" + Lat0.ToString("0.000000", Ci) + "\nlon0=" + Lon0.ToString("0.000000", Ci) +
            "\nhalfw=" + HalfW.ToString("0", Ci) + "\nhalfh=" + HalfH.ToString("0", Ci) +
            "\nsource=OpenStreetMap contributors (ODbL)\nfetched=" + DateTime.UtcNow.ToString("yyyy-MM-dd", Ci) + "\n");
    }

    static List<List<double[]>> Join(List<List<double[]>> pieces)
    {
        List<List<double[]>> rings = new List<List<double[]>>();
        List<List<double[]>> open = new List<List<double[]>>(pieces);
        while (open.Count > 0)
        {
            List<double[]> cur = new List<double[]>(open[0]);
            open.RemoveAt(0);
            bool grew = true;
            while (grew && !Same(cur[0], cur[cur.Count - 1]))
            {
                grew = false;
                for (int i = 0; i < open.Count; i++)
                {
                    List<double[]> o = open[i];
                    double[] end = cur[cur.Count - 1];
                    if (Same(end, o[0])) { cur.AddRange(o.GetRange(1, o.Count - 1)); }
                    else if (Same(end, o[o.Count - 1])) { List<double[]> r = new List<double[]>(o); r.Reverse(); cur.AddRange(r.GetRange(1, r.Count - 1)); }
                    else continue;
                    open.RemoveAt(i); grew = true; break;
                }
            }
            rings.Add(cur);
        }
        return rings;
    }

    static bool Same(double[] p, double[] q) { return Math.Abs(p[0] - q[0]) < 0.05 && Math.Abs(p[1] - q[1]) < 0.05; }

    static int Main(string[] a)
    {
        if (a.Length < 2) { Console.WriteLine("MakeCountry <datasrc> <outdir> [download|merge]"); return 1; }
        string src = a[0], outDir = a[1];
        string what = a.Length > 2 ? a[2] : "all";
        if (what != "merge") Tiles(Path.Combine(src, "national"));
        if (what != "download") Merge(src, outDir);
        Console.WriteLine("done");
        return 0;
    }
}
