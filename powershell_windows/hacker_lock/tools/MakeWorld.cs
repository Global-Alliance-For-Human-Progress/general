// Turns Natural Earth (public domain, naturalearthdata.com) into the compact map files Hacker Lock reads.
// Run through ..\make-world.ps1. Usage: MakeWorld <countries.geojson> <lakes.geojson> <places.geojson> <outDir>
//
// countries.txt / lakes.txt : "C|ISO2|NAME|minLon,minLat,maxLon,maxLat" (the box is the biggest piece, so a
//                             country with far islands still gets its mainland box) followed by one
//                             "P|x,y dx,dy dx,dy ..." line for each piece (outer ring only). Coordinates are
//                             whole steps of 0.004 degrees; the first pair is absolute, the rest are changes.
// places.txt                : "name|ISO2|lat|lon|population|capital" for every place, biggest first.
using System;

using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

static class MakeWorld
{
    const double Step = 0.004;
    static readonly CultureInfo Ci = CultureInfo.InvariantCulture;

    static object[] Features(string path)
    {
        JavaScriptSerializer js = new JavaScriptSerializer();
        js.MaxJsonLength = int.MaxValue;
        js.RecursionLimit = 200;
        Dictionary<string, object> root = (Dictionary<string, object>)js.DeserializeObject(File.ReadAllText(path, Encoding.UTF8));
        return (object[])root["features"];
    }

    static double D(object o) { return Convert.ToDouble(o, Ci); }

    // the outer rings of a Polygon or MultiPolygon, each as a list of (lon, lat)
    static List<double[][]> Rings(Dictionary<string, object> geom)
    {
        List<double[][]> rings = new List<double[][]>();
        string type = (string)geom["type"];
        object[] coords = (object[])geom["coordinates"];
        if (type == "Polygon") rings.Add(Ring((object[])coords[0]));
        else if (type == "MultiPolygon") foreach (object[] poly in coords) rings.Add(Ring((object[])poly[0]));
        return rings;
    }

    static double[][] Ring(object[] r)
    {
        double[][] pts = new double[r.Length][];
        for (int i = 0; i < pts.Length; i++) { object[] p = (object[])r[i]; pts[i] = new[] { D(p[0]), D(p[1]) }; }
        return pts;
    }

    static string Encode(double[][] ring)
    {
        StringBuilder sb = new StringBuilder("P|");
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

    static void Shapes(string input, string output, string isoKey, string nameKey, bool keepSmall)
    {
        StringBuilder sb = new StringBuilder();
        int vertices = 0, rings = 0;
        foreach (Dictionary<string, object> f in Features(input))
        {
            Dictionary<string, object> props = (Dictionary<string, object>)f["properties"];
            Dictionary<string, object> geom = f["geometry"] as Dictionary<string, object>;
            if (geom == null) continue;
            List<double[][]> list = Rings(geom);
            if (list.Count == 0) continue;
            double[][] biggest = list[0];
            foreach (double[][] r in list) if (r.Length > biggest.Length) biggest = r;
            string iso = isoKey != null && props.ContainsKey(isoKey) && props[isoKey] != null ? Convert.ToString(props[isoKey], Ci) : "";
            string name = props.ContainsKey(nameKey) && props[nameKey] != null ? Convert.ToString(props[nameKey], Ci) : "";
            sb.Append("C|").Append(iso).Append('|').Append(name.Replace('|', ' ')).Append('|').Append(Box(biggest)).Append('\n');
            foreach (double[][] r in list)
            {
                if (!keepSmall && r.Length < 4) continue;
                sb.Append(Encode(r)).Append('\n');
                vertices += r.Length; rings++;
            }
        }
        File.WriteAllText(output, sb.ToString(), new UTF8Encoding(false));
        Console.WriteLine(Path.GetFileName(output) + ": " + rings + " pieces, " + vertices + " points, " + sb.Length / 1024 + " KB");
    }

    static void Places(string input, string output)
    {
        List<string[]> rows = new List<string[]>();
        foreach (Dictionary<string, object> f in Features(input))
        {
            Dictionary<string, object> p = (Dictionary<string, object>)f["properties"];
            string name = Convert.ToString(p["nameascii"] ?? p["name"], Ci).Replace('|', ' ');
            string iso = Convert.ToString(p["iso_a2"], Ci);
            double pop = D(p["pop_max"]);
            rows.Add(new[] { name, iso, D(p["latitude"]).ToString("0.###", Ci), D(p["longitude"]).ToString("0.###", Ci), ((long)pop).ToString(Ci), Convert.ToString(p["adm0cap"], Ci) == "1" ? "1" : "0" });
        }
        rows.Sort(delegate (string[] a, string[] b) { return long.Parse(b[4], Ci).CompareTo(long.Parse(a[4], Ci)); });
        StringBuilder sb = new StringBuilder();
        foreach (string[] r in rows) sb.Append(string.Join("|", r)).Append('\n');
        File.WriteAllText(output, sb.ToString(), new UTF8Encoding(false));
        Console.WriteLine(Path.GetFileName(output) + ": " + rows.Count + " places, " + sb.Length / 1024 + " KB");
    }

    static void Main(string[] args)
    {
        if (args.Length < 4) { Console.WriteLine("Usage: MakeWorld <countries.geojson> <lakes.geojson> <places.geojson> <outDir>"); return; }
        Directory.CreateDirectory(args[3]);
        Shapes(args[0], Path.Combine(args[3], "countries.txt"), "ISO_A2_EH", "ADMIN", true);
        Shapes(args[1], Path.Combine(args[3], "lakes.txt"), null, "name", false);
        Places(args[2], Path.Combine(args[3], "places.txt"));
    }
}
