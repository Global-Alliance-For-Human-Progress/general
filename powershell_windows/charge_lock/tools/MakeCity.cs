// Downloads one city from OpenStreetMap (through the public Overpass API) and packs it into small files
// that Charge Lock reads: buildings, streets, railways, rivers and lakes, green areas, place names, electric
// car charging stations, power plants (also the big ones outside the view), substations, power lines and
// rooftop solar, as metres east and north of the middle of the view.
//
// MakeCity <outdir> <name> <lat> <lon> [halfKm]
//   halfKm 0 (default): the view is chosen automatically. A big city gets a city-sized view; a small town
//   is zoomed out until a couple of towns are in it.
//
// Data: (c) OpenStreetMap contributors, ODbL. This is the only thing that ever uses the network, and only
// when you run make-city.ps1. The saver itself never connects to anything.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;

static class MakeCity
{
    static readonly CultureInfo Ci = CultureInfo.InvariantCulture;
    static readonly string[] Endpoints = { "https://overpass-api.de/api/interpreter", "https://overpass.kumi.systems/api/interpreter" };
    static double lat0, lon0, cosLat;

    static double Mx(double lon) { return (lon - lon0) * cosLat * 111320.0; }
    static double My(double lat) { return (lat - lat0) * 110574.0; }

    // a layer already downloaded (an earlier run that stopped half way) is not fetched again
    static bool Todo(string dir, string file) { return !File.Exists(Path.Combine(dir, file + ".gz")); }

    static IEnumerable Query(string ql)
    {
        ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;
        Exception last = null;
        for (int attempt = 0; attempt < 10; attempt++)
        {
            string url = Endpoints[attempt % Endpoints.Length];
            try
            {
                HttpWebRequest rq = (HttpWebRequest)WebRequest.Create(url);
                rq.Method = "POST";
                rq.UserAgent = "city-screensaver-data/1.0";
                rq.ContentType = "application/x-www-form-urlencoded";
                rq.Timeout = 240000;
                rq.ReadWriteTimeout = 240000;
                byte[] body = Encoding.UTF8.GetBytes("data=" + Uri.EscapeDataString("[out:json][timeout:200];" + ql));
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
                System.Threading.Thread.Sleep(4000 + attempt * 4000);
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

    // the middle of a node, or of a way or relation as Overpass reports it
    static double[] Centre(Dictionary<string, object> e)
    {
        if (e.ContainsKey("lat") && e.ContainsKey("lon")) return new double[] { Mx(Num(e["lon"])), My(Num(e["lat"])) };
        if (e.ContainsKey("center")) { Dictionary<string, object> c = D(e["center"]); return new double[] { Mx(Num(c["lon"])), My(Num(c["lat"])) }; }
        return null;
    }

    // "1.2 GW", "365 MW", "500 kW", "30000000" (watts) as megawatts
    static double Megawatts(string s)
    {
        if (string.IsNullOrEmpty(s)) return 0;
        s = s.ToLowerInvariant().Replace(",", ".").Trim();
        double v = 0; int i = 0;
        while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '.')) i++;
        if (i == 0 || !double.TryParse(s.Substring(0, i), NumberStyles.Float, Ci, out v)) return 0;
        string unit = s.Substring(i).Trim();
        if (unit.StartsWith("gw")) return v * 1000;
        if (unit.StartsWith("mw")) return v;
        if (unit.StartsWith("kw")) return v / 1000.0;
        if (unit.StartsWith("w")) return v / 1e6;
        return v > 100000 ? v / 1e6 : v;
    }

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

    // x0,y0 then steps, all in decimetres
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

    static void Save(string dir, string file, List<string> lines)
    {
        using (FileStream fs = File.Create(Path.Combine(dir, file + ".gz")))
        using (GZipStream gz = new GZipStream(fs, CompressionMode.Compress))
        using (StreamWriter w = new StreamWriter(gz, new UTF8Encoding(false)))
            foreach (string l in lines) w.Write(l + "\n");
        Console.WriteLine("  " + file + ": " + lines.Count);
    }

    static int RoadClass(string h)
    {
        switch (h)
        {
            case "motorway": case "motorway_link": case "trunk": case "trunk_link": return 0;
            case "primary": case "primary_link": return 1;
            case "secondary": case "secondary_link": return 2;
            case "tertiary": case "tertiary_link": return 3;
            case "residential": case "unclassified": case "living_street": return 4;
            case "service": return 5;
            default: return 6;   // footway, path, pedestrian, steps, cycleway, track
        }
    }

    static int BuildingCat(string b)
    {
        switch (b)
        {
            case "garage": case "garages": case "shed": case "roof": case "carport": case "hut": case "greenhouse": case "barn": case "farm_auxiliary": case "cowshed": case "service": case "kiosk": case "container": return 3;
            case "retail": case "commercial": case "office": case "supermarket": case "hotel": case "hospital": case "school": case "university": case "civic": case "public": case "church": case "chapel": case "kindergarten": case "train_station": case "government": return 1;
            case "industrial": case "warehouse": case "factory": case "manufacture": case "storage_tank": return 2;
            default: return 0;
        }
    }

    // the view: a big city gets a city-sized view, a small town is zoomed out until a couple of towns are in it
    static void ChooseView(double lat, double lon, double halfKm, out double cLat, out double cLon, out double halfW)
    {
        cLat = lat; cLon = lon; halfW = halfKm * 1000.0;
        if (halfKm > 0) return;
        lat0 = lat; lon0 = lon; cosLat = Math.Cos(lat * Math.PI / 180.0);
        IEnumerable places = Query("node[\"place\"~\"^(city|town)$\"](around:22000," + lat.ToString(Ci) + "," + lon.ToString(Ci) + ");out;");
        List<double[]> towns = new List<double[]>();   // x, y, distance, isCity
        foreach (object o in places)
        {
            Dictionary<string, object> e = D(o);
            if (Tag(e, "name") == null) continue;
            double x = Mx(Num(e["lon"])), y = My(Num(e["lat"]));
            towns.Add(new double[] { x, y, Math.Sqrt(x * x + y * y), Tag(e, "place") == "city" ? 1 : 0 });
        }
        towns.Sort(delegate (double[] a, double[] b) { return a[2].CompareTo(b[2]); });
        bool big = false;
        foreach (double[] t in towns) if (t[3] == 1 && t[2] < 3000) big = true;
        if (big) { halfW = 4200; return; }
        List<double[]> pick = new List<double[]>();
        foreach (double[] t in towns) { if (t[2] < 1500) continue; if (pick.Count < 2) pick.Add(t); }
        double sx = 0, sy = 0;
        foreach (double[] t in pick) { sx += t[0]; sy += t[1]; }
        double cx = sx / (pick.Count + 1), cy = sy / (pick.Count + 1);
        halfW = 4500;
        foreach (double[] t in pick) halfW = Math.Max(halfW, Math.Sqrt((t[0] - cx) * (t[0] - cx) + (t[1] - cy) * (t[1] - cy)) + 2300);
        halfW = Math.Max(halfW, Math.Sqrt(cx * cx + cy * cy) + 2300);
        halfW = Math.Min(halfW, 9000);
        cLat = lat + cy / 110574.0; cLon = lon + cx / (cosLat * 111320.0);
    }

    static int Main(string[] a)
    {
        if (a.Length < 4) { Console.WriteLine("MakeCity <outdir> <name> <lat> <lon> [halfKm]"); return 1; }
        string outDir = a[0], name = a[1];
        double lat = double.Parse(a[2], Ci), lon = double.Parse(a[3], Ci);
        double halfKm = a.Length > 4 ? double.Parse(a[4], Ci) : 0;
        Directory.CreateDirectory(outDir);

        double cLat, cLon, halfW;
        ChooseView(lat, lon, halfKm, out cLat, out cLon, out halfW);
        lat0 = cLat; lon0 = cLon; cosLat = Math.Cos(lat0 * Math.PI / 180.0);
        double halfH = halfW * 0.625;
        Console.WriteLine("view: " + (halfW * 2 / 1000).ToString("0.0", Ci) + " x " + (halfH * 2 / 1000).ToString("0.0", Ci) + " km around " + cLat.ToString("0.0000", Ci) + "," + cLon.ToString("0.0000", Ci));

        double m = 1.06;   // a little more than the view, so the edges are not empty
        double s = lat0 - halfH * m / 110574.0, n = lat0 + halfH * m / 110574.0;
        double w = lon0 - halfW * m / (cosLat * 111320.0), e = lon0 + halfW * m / (cosLat * 111320.0);
        string bbox = s.ToString("0.00000", Ci) + "," + w.ToString("0.00000", Ci) + "," + n.ToString("0.00000", Ci) + "," + e.ToString("0.00000", Ci);

        List<string> lines = null;
        if (Todo(outDir, "buildings.txt"))
        {
            // buildings
            Console.WriteLine("buildings");
            lines = new List<string>();
            foreach (object o in Query("way[\"building\"](" + bbox + ");out geom;"))
            {
                Dictionary<string, object> el = D(o);
                List<double[]> p = Geom(el.ContainsKey("geometry") ? el["geometry"] : null);
                if (p.Count < 3) continue;
                lines.Add(BuildingCat(Tag(el, "building") ?? "yes") + "||" + Enc(p));
            }
            Save(outDir, "buildings.txt", lines);
        }

        if (Todo(outDir, "roads.txt"))
        {
            // streets
            Console.WriteLine("roads");
            lines = new List<string>();
            foreach (object o in Query("way[\"highway\"~\"^(motorway|trunk|primary|secondary|tertiary|unclassified|residential|living_street|service|pedestrian|footway|path|steps|cycleway|track|motorway_link|trunk_link|primary_link|secondary_link|tertiary_link)$\"](" + bbox + ");out geom;"))
            {
                Dictionary<string, object> el = D(o);
                List<double[]> p = Geom(el.ContainsKey("geometry") ? el["geometry"] : null);
                if (p.Count < 2) continue;
                string nm = (Tag(el, "name") ?? "").Replace("|", " ").Replace("\n", " ");
                lines.Add(RoadClass(Tag(el, "highway")) + "|" + nm + "|" + Enc(p));
            }
            Save(outDir, "roads.txt", lines);
        }

        if (Todo(outDir, "rail.txt"))
        {
            // railways
            Console.WriteLine("railways");
            lines = new List<string>();
            foreach (object o in Query("way[\"railway\"~\"^(rail|tram|light_rail|subway|narrow_gauge)$\"](" + bbox + ");out geom;"))
            {
                Dictionary<string, object> el = D(o);
                List<double[]> p = Geom(el.ContainsKey("geometry") ? el["geometry"] : null);
                if (p.Count < 2) continue;
                string rk = Tag(el, "railway"); lines.Add((rk == "tram" ? 1 : rk == "subway" ? 2 : rk == "light_rail" ? 3 : 0) + "||" + Enc(p));
            }
            Save(outDir, "rail.txt", lines);
        }

        if (Todo(outDir, "water.txt"))
        {
            // water: lakes (polygons, kind 0) and rivers (lines, kind 1)
            Console.WriteLine("water");
            lines = new List<string>();
            foreach (object o in Query("(way[\"natural\"=\"water\"](" + bbox + ");way[\"waterway\"~\"^(river|stream|canal)$\"](" + bbox + ");relation[\"natural\"=\"water\"](" + bbox + "););out geom;"))
            {
                Dictionary<string, object> el = D(o);
                string type = Convert.ToString(el["type"], Ci);
                if (type == "way")
                {
                    List<double[]> p = Geom(el.ContainsKey("geometry") ? el["geometry"] : null);
                    if (p.Count < 2) continue;
                    bool line = Tag(el, "waterway") != null;
                    if (!line && p.Count < 3) continue;
                    lines.Add((line ? "1" : "0") + "||" + Enc(p));
                }
                else if (el.ContainsKey("members"))
                {
                    // the outer pieces of a lake are joined end to end into one outline
                    List<List<double[]>> pieces = new List<List<double[]>>();
                    foreach (object mo in (IEnumerable)el["members"])
                    {
                        Dictionary<string, object> mem = D(mo);
                        if (Convert.ToString(mem["role"], Ci) != "outer" || !mem.ContainsKey("geometry")) continue;
                        List<double[]> g = Geom(mem["geometry"]);
                        if (g.Count >= 2) pieces.Add(g);
                    }
                    foreach (List<double[]> ring in Join(pieces)) if (ring.Count >= 4) lines.Add("0||" + Enc(ring));
                }
            }
            Save(outDir, "water.txt", lines);
        }

        if (Todo(outDir, "green.txt"))
        {
            // green areas: 0 park or grass, 1 forest, 2 fields
            Console.WriteLine("green");
            lines = new List<string>();
            foreach (object o in Query("(way[\"leisure\"~\"^(park|garden|golf_course|pitch|recreation_ground)$\"](" + bbox + ");way[\"landuse\"~\"^(forest|meadow|grass|farmland|orchard|vineyard|cemetery|recreation_ground|village_green)$\"](" + bbox + ");way[\"natural\"~\"^(wood|scrub|grassland)$\"](" + bbox + "););out geom;"))
            {
                Dictionary<string, object> el = D(o);
                List<double[]> p = Geom(el.ContainsKey("geometry") ? el["geometry"] : null);
                if (p.Count < 4) continue;
                string lu = Tag(el, "landuse"), nat = Tag(el, "natural");
                int kind = (lu == "forest" || nat == "wood") ? 1 : (lu == "farmland" || lu == "meadow" || lu == "orchard" || lu == "vineyard" || nat == "grassland") ? 2 : 0;
                lines.Add(kind + "||" + Enc(p));
            }
            Save(outDir, "green.txt", lines);
        }

        if (Todo(outDir, "places.txt"))
        {
            // places
            Console.WriteLine("places");
            lines = new List<string>();
            foreach (object o in Query("node[\"place\"~\"^(city|town|village|hamlet|suburb|neighbourhood)$\"](" + bbox + ");out;"))
            {
                Dictionary<string, object> el = D(o);
                string nm = Tag(el, "name");
                if (nm == null) continue;
                string pl = Tag(el, "place");
                int kind = pl == "city" ? 0 : pl == "town" ? 1 : pl == "village" ? 2 : 3;
                lines.Add(kind + "|" + nm.Replace("|", " ") + "|" + Math.Round(Mx(Num(el["lon"])) * 10) + "," + Math.Round(My(Num(el["lat"])) * 10));
            }
            Save(outDir, "places.txt", lines);
        }

        if (Todo(outDir, "chargers.txt"))
        {
            // electric car charging stations: capacity (connectors), name or operator, power in kW if known
            Console.WriteLine("charging stations");
            lines = new List<string>();
            foreach (object o in Query("nwr[\"amenity\"=\"charging_station\"](" + bbox + ");out center tags;"))
            {
                Dictionary<string, object> el = D(o);
                double[] pt = Centre(el);
                if (pt == null) continue;
                string cap = Tag(el, "capacity") ?? "2";
                int capN; if (!int.TryParse(cap, out capN) || capN < 1) capN = 2;
                string nm = (Tag(el, "operator") ?? Tag(el, "name") ?? Tag(el, "brand") ?? "").Replace("|", " ");
                lines.Add(Math.Min(capN, 40) + "|" + nm + "|" + Math.Round(pt[0] * 10) + "," + Math.Round(pt[1] * 10));
            }
            Save(outDir, "chargers.txt", lines);
        }

        if (Todo(outDir, "plants.txt"))
        {
            // power plants (also big ones well outside the view, which the map shows as arrows) and other generators
            Console.WriteLine("power plants");
            lines = new List<string>();
            foreach (object o in Query("(nwr[\"power\"=\"plant\"](around:45000," + lat0.ToString(Ci) + "," + lon0.ToString(Ci) + ");nwr[\"power\"=\"generator\"][\"generator:source\"~\"^(hydro|wind|biomass|gas|waste|nuclear|geothermal|biogas|oil|coal)$\"](" + bbox + "););out center tags;"))
            {
                Dictionary<string, object> el = D(o);
                double[] pt = Centre(el);
                if (pt == null) continue;
                string src = Tag(el, "plant:source") ?? Tag(el, "generator:source") ?? "other";
                string outp = Tag(el, "plant:output:electricity") ?? Tag(el, "generator:output:electricity") ?? "";
                string nm = (Tag(el, "name") ?? Tag(el, "operator") ?? "").Replace("|", " ");
                lines.Add(src.Split(';')[0] + "|" + nm + "|" + Math.Round(pt[0] * 10) + "," + Math.Round(pt[1] * 10) + "," + Math.Round(Megawatts(outp) * 10));
            }
            Save(outDir, "plants.txt", lines);
        }

        if (Todo(outDir, "solar.txt"))
        {
            // rooftop solar
            Console.WriteLine("solar");
            lines = new List<string>();
            foreach (object o in Query("nwr[\"power\"=\"generator\"][\"generator:source\"=\"solar\"](" + bbox + ");out center tags;"))
            {
                Dictionary<string, object> el = D(o);
                double[] pt = Centre(el);
                if (pt == null) continue;
                lines.Add("0||" + Math.Round(pt[0] * 10) + "," + Math.Round(pt[1] * 10) + "," + Math.Round(Megawatts(Tag(el, "generator:output:electricity") ?? "") * 1000));
            }
            // a sample is plenty
            if (lines.Count > 900) { Random r = new Random(7); while (lines.Count > 900) lines.RemoveAt(r.Next(lines.Count)); }
            Save(outDir, "solar.txt", lines);
        }

        if (Todo(outDir, "substations.txt"))
        {
            // substations
            Console.WriteLine("substations");
            lines = new List<string>();
            foreach (object o in Query("nwr[\"power\"=\"substation\"](" + bbox + ");out center tags;"))
            {
                Dictionary<string, object> el = D(o);
                double[] pt = Centre(el);
                if (pt == null) continue;
                lines.Add("0|" + (Tag(el, "name") ?? "").Replace("|", " ") + "|" + Math.Round(pt[0] * 10) + "," + Math.Round(pt[1] * 10));
            }
            Save(outDir, "substations.txt", lines);
        }

        if (Todo(outDir, "powerlines.txt"))
        {
            // power lines: 0 high voltage, 1 medium, 2 cable
            Console.WriteLine("power lines");
            lines = new List<string>();
            foreach (object o in Query("way[\"power\"~\"^(line|minor_line|cable)$\"](" + bbox + ");out geom;"))
            {
                Dictionary<string, object> el = D(o);
                List<double[]> p = Geom(el.ContainsKey("geometry") ? el["geometry"] : null);
                if (p.Count < 2) continue;
                string pw = Tag(el, "power");
                lines.Add((pw == "line" ? 0 : pw == "minor_line" ? 1 : 2) + "||" + Enc(p));
            }
            Save(outDir, "powerlines.txt", lines);
        }

        if (Todo(outDir, "stations.txt"))
        {
            // railway stations and tram stops
            Console.WriteLine("stations");
            lines = new List<string>();
            foreach (object o in Query("node[\"railway\"~\"^(station|halt|tram_stop)$\"](" + bbox + ");out;"))
            {
                Dictionary<string, object> el = D(o);
                string nm = Tag(el, "name");
                if (nm == null) continue;
                lines.Add((Tag(el, "railway") == "tram_stop" ? 1 : 0) + "|" + nm.Replace("|", " ") + "|" + Math.Round(Mx(Num(el["lon"])) * 10) + "," + Math.Round(My(Num(el["lat"])) * 10));
            }
            Save(outDir, "stations.txt", lines);
        }

        File.WriteAllText(Path.Combine(outDir, "meta.txt"),
            "name=" + name + "\nlat0=" + lat0.ToString("0.000000", Ci) + "\nlon0=" + lon0.ToString("0.000000", Ci) +
            "\nhalfw=" + halfW.ToString("0", Ci) + "\nhalfh=" + halfH.ToString("0", Ci) +
            "\nsource=OpenStreetMap contributors (ODbL)\nfetched=" + DateTime.UtcNow.ToString("yyyy-MM-dd", Ci) + "\n");
        Console.WriteLine("done");
        return 0;
    }

    // Joins open pieces that share end points into closed outlines.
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
}
