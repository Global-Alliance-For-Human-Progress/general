// Turns Natural Earth (public domain, naturalearthdata.com) into the compact map files Hacker Lock reads.
// Run through ..\make-world.ps1. Usage: MakeWorld <inputDir> <outDir>   (inputDir holds the .geojson files)
//
// countries.txt.gz, lakes.txt.gz : "C|ISO2|NAME|minLon,minLat,maxLon,maxLat" (the box is the biggest piece, so a
//                                  country with far islands still gets its mainland box) followed by one
//                                  "P|x,y dx,dy dx,dy ..." line for each piece (outer ring only).
// roads, rail, rivers, urban, admin1 (.txt.gz) : one line per line or area, "kind|minX,minY,maxX,maxY|x,y dx,dy ...".
//                                  The box (in the same whole steps) lets a reader skip what is far away without decoding it.
// points.txt                     : "kind|code|name|lat|lon|size" for airports (A) and ports (P).
// places.txt                     : "name|ISO2|lat|lon|population|capital" for every place, biggest first.
// Coordinates are whole steps of 0.004 degrees; the first pair of a line is absolute, the rest are changes.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Web.Script.Serialization;

static class MakeWorld
{
    const double Step = 0.004;
    static readonly CultureInfo Ci = CultureInfo.InvariantCulture;

    // the features of a GeoJSON file one at a time (the files are one long line, so walk the braces)
    static IEnumerable<Dictionary<string, object>> Features(string path)
    {
        string text = File.ReadAllText(path, Encoding.UTF8);
        JavaScriptSerializer js = new JavaScriptSerializer();
        js.MaxJsonLength = int.MaxValue;
        js.RecursionLimit = 200;
        int i = text.IndexOf("\"features\"", StringComparison.Ordinal);
        if (i < 0) yield break;
        i = text.IndexOf('[', i) + 1;
        while (true)
        {
            int s = text.IndexOf('{', i);
            if (s < 0) yield break;
            int e = MatchEnd(text, s);
            if (e < 0) yield break;
            yield return (Dictionary<string, object>)js.DeserializeObject(text.Substring(s, e - s + 1));
            i = e + 1;
            while (i < text.Length && (text[i] == ',' || char.IsWhiteSpace(text[i]))) i++;
            if (i >= text.Length || text[i] == ']') yield break;
        }
    }

    static int MatchEnd(string t, int start)
    {
        int depth = 0;
        bool inStr = false;
        for (int i = start; i < t.Length; i++)
        {
            char c = t[i];
            if (inStr) { if (c == '\\') i++; else if (c == '"') inStr = false; continue; }
            if (c == '"') inStr = true;
            else if (c == '{') depth++;
            else if (c == '}') { depth--; if (depth == 0) return i; }
        }
        return -1;
    }

    static double D(object o) { return Convert.ToDouble(o, Ci); }

    static string Str(Dictionary<string, object> props, string key)
    {
        object v;
        return props.TryGetValue(key, out v) && v != null ? Convert.ToString(v, Ci) : "";
    }

    static double[][] Path(object[] r)
    {
        double[][] pts = new double[r.Length][];
        for (int i = 0; i < pts.Length; i++) { object[] p = (object[])r[i]; pts[i] = new[] { D(p[0]), D(p[1]) }; }
        return pts;
    }

    // outer rings of a Polygon / MultiPolygon, or the parts of a LineString / MultiLineString
    static List<double[][]> Parts(Dictionary<string, object> geom, bool areas)
    {
        List<double[][]> parts = new List<double[][]>();
        if (geom == null) return parts;
        string type = (string)geom["type"];
        object[] coords = (object[])geom["coordinates"];
        if (type == "Polygon") { if (areas) parts.Add(Path((object[])coords[0])); }
        else if (type == "MultiPolygon") { if (areas) foreach (object[] poly in coords) parts.Add(Path((object[])poly[0])); }
        else if (type == "LineString") { if (!areas) parts.Add(Path(coords)); }
        else if (type == "MultiLineString") { if (!areas) foreach (object[] line in coords) parts.Add(Path(line)); }
        return parts;
    }

    static string Encode(double[][] ring)
    {
        StringBuilder sb = new StringBuilder();
        int px = 0, py = 0;
        bool first = true;
        foreach (double[] p in ring)
        {
            int x = (int)Math.Round(p[0] / Step), y = (int)Math.Round(p[1] / Step);
            if (!first && x == px && y == py) continue;   // a step too small to matter
            if (!first) sb.Append(' ');
            sb.Append(first ? x : x - px).Append(',').Append(first ? y : y - py);
            px = x; py = y; first = false;
        }
        return sb.ToString();
    }

    static string Box(double[][] ring)
    {
        double a = 999, b = 999, c = -999, d = -999;
        foreach (double[] p in ring) { a = Math.Min(a, p[0]); b = Math.Min(b, p[1]); c = Math.Max(c, p[0]); d = Math.Max(d, p[1]); }
        return a.ToString("0.###", Ci) + "," + b.ToString("0.###", Ci) + "," + c.ToString("0.###", Ci) + "," + d.ToString("0.###", Ci);
    }

    static string StepBox(double[][] ring)
    {
        double a = 999, b = 999, c = -999, d = -999;
        foreach (double[] p in ring) { a = Math.Min(a, p[0]); b = Math.Min(b, p[1]); c = Math.Max(c, p[0]); d = Math.Max(d, p[1]); }
        return (int)Math.Floor(a / Step) + "," + (int)Math.Floor(b / Step) + "," + (int)Math.Ceiling(c / Step) + "," + (int)Math.Ceiling(d / Step);
    }

    static string FileName(string p) { return System.IO.Path.GetFileName(p); }

    static void WriteGz(string path, string text)
    {
        using (FileStream fs = File.Create(path))
        using (GZipStream gz = new GZipStream(fs, CompressionMode.Compress))
        {
            byte[] bytes = new UTF8Encoding(false).GetBytes(text);
            gz.Write(bytes, 0, bytes.Length);
        }
        Console.WriteLine("  " + FileName(path) + " " + new FileInfo(path).Length / 1024 + " KB");
    }

    // countries and lakes: pieces with a box of the biggest one
    static void Shapes(string input, string output, string isoKey, string nameKey)
    {
        StringBuilder sb = new StringBuilder();
        int vertices = 0, rings = 0;
        foreach (Dictionary<string, object> f in Features(input))
        {
            Dictionary<string, object> props = (Dictionary<string, object>)f["properties"];
            List<double[][]> list = Parts(f["geometry"] as Dictionary<string, object>, true);
            if (list.Count == 0) continue;
            double[][] biggest = list[0];
            foreach (double[][] r in list) if (r.Length > biggest.Length) biggest = r;
            string iso = isoKey != null ? Str(props, isoKey) : "";
            string name = Str(props, nameKey).Replace('|', ' ');
            sb.Append("C|").Append(iso).Append('|').Append(name).Append('|').Append(Box(biggest)).Append('\n');
            foreach (double[][] r in list)
            {
                if (r.Length < 4) continue;
                sb.Append("P|").Append(Encode(r)).Append('\n');
                vertices += r.Length; rings++;
            }
        }
        Console.WriteLine(FileName(output) + ": " + rings + " pieces, " + vertices + " points");
        WriteGz(output, sb.ToString());
    }

    // a layer of lines or areas, each with a kind digit and a box
    static void Layer(string input, string output, bool areas, Func<Dictionary<string, object>, int> kind, double minExtent)
    {
        StringBuilder sb = new StringBuilder();
        int n = 0, vertices = 0;
        foreach (Dictionary<string, object> f in Features(input))
        {
            Dictionary<string, object> props = (Dictionary<string, object>)f["properties"];
            int k = kind(props);
            if (k < 0) continue;
            foreach (double[][] part in Parts(f["geometry"] as Dictionary<string, object>, areas))
            {
                if (part.Length < 2) continue;
                if (minExtent > 0)
                {
                    double a = 999, b = 999, c = -999, d = -999;
                    foreach (double[] p in part) { a = Math.Min(a, p[0]); b = Math.Min(b, p[1]); c = Math.Max(c, p[0]); d = Math.Max(d, p[1]); }
                    if (c - a < minExtent && d - b < minExtent) continue;
                }
                sb.Append(k).Append('|').Append(StepBox(part)).Append('|').Append(Encode(part)).Append('\n');
                n++; vertices += part.Length;
            }
        }
        Console.WriteLine(FileName(output) + ": " + n + " lines or areas, " + vertices + " points");
        WriteGz(output, sb.ToString());
    }

    static void Points(string airports, string ports, string output)
    {
        StringBuilder sb = new StringBuilder();
        int n = 0;
        foreach (Dictionary<string, object> f in Features(airports))
        {
            Dictionary<string, object> p = (Dictionary<string, object>)f["properties"];
            Dictionary<string, object> g = f["geometry"] as Dictionary<string, object>;
            if (g == null) continue;
            string code = Str(p, "iata_code");
            string type = Str(p, "type");
            if (code == "" || code == "0") continue;
            // military and tiny airfields are left out; the rest are big enough to be on a map
            int size = type.Contains("major") ? 2 : type.Contains("mid") ? 1 : type.Contains("small") ? 0 : -1;
            if (size < 0) continue;
            object[] xy = (object[])g["coordinates"];
            sb.Append("A|").Append(code).Append('|').Append(Str(p, "name").Replace('|', ' ')).Append('|').Append(D(xy[1]).ToString("0.####", Ci)).Append('|').Append(D(xy[0]).ToString("0.####", Ci)).Append('|').Append(size).Append('\n');
            n++;
        }
        foreach (Dictionary<string, object> f in Features(ports))
        {
            Dictionary<string, object> p = (Dictionary<string, object>)f["properties"];
            Dictionary<string, object> g = f["geometry"] as Dictionary<string, object>;
            if (g == null) continue;
            object[] xy = (object[])g["coordinates"];
            sb.Append("P||").Append(Str(p, "name").Replace('|', ' ')).Append('|').Append(D(xy[1]).ToString("0.####", Ci)).Append('|').Append(D(xy[0]).ToString("0.####", Ci)).Append("|0\n");
            n++;
        }
        File.WriteAllText(output, sb.ToString(), new UTF8Encoding(false));
        Console.WriteLine(FileName(output) + ": " + n + " airports and ports");
    }

    static void Places(string input, string output)
    {
        List<string[]> rows = new List<string[]>();
        foreach (Dictionary<string, object> f in Features(input))
        {
            Dictionary<string, object> p = (Dictionary<string, object>)f["properties"];
            string name = Str(p, "nameascii") != "" ? Str(p, "nameascii") : Str(p, "name");
            rows.Add(new[] { name.Replace('|', ' '), Str(p, "iso_a2"), D(p["latitude"]).ToString("0.###", Ci), D(p["longitude"]).ToString("0.###", Ci), ((long)D(p["pop_max"])).ToString(Ci), Str(p, "adm0cap") == "1" ? "1" : "0" });
        }
        rows.Sort(delegate (string[] a, string[] b) { return long.Parse(b[4], Ci).CompareTo(long.Parse(a[4], Ci)); });
        StringBuilder sb = new StringBuilder();
        foreach (string[] r in rows) sb.Append(string.Join("|", r)).Append('\n');
        File.WriteAllText(output, sb.ToString(), new UTF8Encoding(false));
        Console.WriteLine(FileName(output) + ": " + rows.Count + " places");
    }

    // 0 motorway or beltway, 1 secondary highway, 2 any other road; ferries are not roads
    static int RoadKind(Dictionary<string, object> p)
    {
        string t = Str(p, "type") + " " + Str(p, "featurecla");
        if (t.Contains("Ferry")) return -1;
        if (t.Contains("Major") || t.Contains("Beltway")) return 0;
        if (t.Contains("Secondary")) return 1;
        return 2;
    }

    static int Zero(Dictionary<string, object> p) { return 0; }

    static void Main(string[] args)
    {
        if (args.Length < 2) { Console.WriteLine("Usage: MakeWorld <inputDir> <outDir>"); return; }
        string inp = args[0], outp = args[1];
        Directory.CreateDirectory(outp);
        Shapes(System.IO.Path.Combine(inp, "ne_10m_admin_0_countries.geojson"), System.IO.Path.Combine(outp, "countries.txt.gz"), "ISO_A2_EH", "ADMIN");
        Shapes(System.IO.Path.Combine(inp, "ne_10m_lakes.geojson"), System.IO.Path.Combine(outp, "lakes.txt.gz"), null, "name");
        Layer(System.IO.Path.Combine(inp, "ne_10m_roads.geojson"), System.IO.Path.Combine(outp, "roads.txt.gz"), false, RoadKind, 0);
        Layer(System.IO.Path.Combine(inp, "ne_10m_railroads.geojson"), System.IO.Path.Combine(outp, "rail.txt.gz"), false, Zero, 0);
        Layer(System.IO.Path.Combine(inp, "ne_10m_rivers_lake_centerlines.geojson"), System.IO.Path.Combine(outp, "rivers.txt.gz"), false, Zero, 0);
        Layer(System.IO.Path.Combine(inp, "ne_10m_urban_areas.geojson"), System.IO.Path.Combine(outp, "urban.txt.gz"), true, Zero, 0.012);
        Layer(System.IO.Path.Combine(inp, "ne_10m_admin_1_states_provinces_lines.geojson"), System.IO.Path.Combine(outp, "admin1.txt.gz"), false, Zero, 0);
        Points(System.IO.Path.Combine(inp, "ne_10m_airports.geojson"), System.IO.Path.Combine(inp, "ne_10m_ports.geojson"), System.IO.Path.Combine(outp, "points.txt"));
        Places(System.IO.Path.Combine(inp, "ne_10m_populated_places_simple.geojson"), System.IO.Path.Combine(outp, "places.txt"));
    }
}
