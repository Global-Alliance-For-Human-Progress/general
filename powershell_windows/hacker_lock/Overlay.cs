// What is moving over the world: satellites on their orbits, civil aircraft on their routes, military aircraft and
// ships, bases with their radars, and the Machine's data tunnels between cities. All of it is drawn on the globe and
// on the flat map, in the same places, from the same positions (latitude and longitude). Everything is made up
// except the places the bases are at.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;

namespace HackerLock
{
    // turns a place (latitude, longitude) into a point on the screen; false if it is not visible (round the back of the globe)
    delegate bool Projector(double lat, double lon, out PointF p);

    class Flier
    {
        public double Lat, Lon, Brg, DestLat, DestLon;     // degrees
        public double Speed;                               // metres a second
        public string Code = "";
        public bool Mil;
        public readonly List<double[]> Trail = new List<double[]>();
        public DateTime NextTrail;
    }

    class OrbitSat
    {
        public double Incl, Raan, Phase, Rate;             // radians; Rate is radians a second
        public string Name = "";
        public bool Imaging;
        public readonly List<double[]> Track = new List<double[]>();
        public DateTime NextTrack;
    }

    class MilBase { public string Name; public double Lat, Lon; public int Kind; }   // 0 air base, 1 naval base, 2 radar or listening post

    class Ship { public double Lat, Lon, Brg; public string Name = ""; }

    class Tunnel { public double Lat1, Lon1, Lat2, Lon2, T, Speed; public int Tone; }

    class WorldOverlay
    {
        readonly WorldData world;
        readonly Random rnd = new Random(Guid.NewGuid().GetHashCode());
        public readonly List<Flier> Fliers = new List<Flier>();
        public readonly List<OrbitSat> Sats = new List<OrbitSat>();
        public readonly List<MilBase> Bases = new List<MilBase>();
        public readonly List<Ship> Ships = new List<Ship>();
        public readonly List<Tunnel> Tunnels = new List<Tunnel>();
        public float Ppm = 2e-4f;                           // pixels a metre where the camera is (sets how fast things are shown moving)
        DateTime last = DateTime.UtcNow;

        static readonly string[] Airlines = { "LH", "BA", "AF", "KL", "EK", "QR", "SQ", "CX", "JL", "AA", "UA", "DL", "AC", "QF", "TK", "ET", "LA", "AI", "SU", "MS" };
        static readonly string[] MilCodes = { "REACH", "RCH", "FORTE", "JAKE", "NATO", "HAWK", "VIPER", "DOOM", "COBRA", "IRON" };
        static readonly string[] ShipNames = { "CSG 5", "CSG 8", "DDG 62", "SSN 774", "CVN 78", "TG 70", "FFG 12", "LHD 7" };

        public WorldOverlay(WorldData w)
        {
            world = w;
            // places where there are bases, radars and listening posts: air bases by cities, naval bases on the coast, radars out in the wilds
            for (int i = 0; i < 9; i++)
            {
                WCity c = world.Cities[8 + rnd.Next(Math.Min(200, world.Cities.Count - 8))];
                double[] p = LandNear(c.Lat, c.Lon, 20 + rnd.NextDouble() * 60, false);
                if (p != null) AddBase(NameGen.Word(rnd, 2).ToUpperInvariant() + " AB", p[0], p[1], 0);
            }
            for (int i = 0; i < 8; i++)
            {
                WCity c = world.Cities[rnd.Next(Math.Min(300, world.Cities.Count))];
                double[] p = LandNear(c.Lat, c.Lon, 40 + rnd.NextDouble() * 120, true);
                if (p != null) AddBase(NameGen.Word(rnd, 2).ToUpperInvariant() + " NAVAL", p[0], p[1], 1);
            }
            for (int i = 0; i < 7; i++)
            {
                for (int tries = 0; tries < 200; tries++)
                {
                    double lat = (rnd.NextDouble() - 0.5) * 140, lon = (rnd.NextDouble() - 0.5) * 360;
                    if (!WorldData.IsLand(lat, lon)) continue;
                    AddBase(NameGen.Word(rnd, 2).ToUpperInvariant() + (rnd.Next(2) == 0 ? " RADAR" : " STATION"), lat, lon, 2);
                    break;
                }
            }

            for (int i = 0; i < 34; i++) AddSat(i);
            for (int i = 0; i < 8 && Bases.Count > 0; i++)
            {
                MilBase b = Bases[rnd.Next(Bases.Count)];
                Ship s = new Ship();
                s.Lat = b.Lat; s.Lon = b.Lon;
                for (int tries = 0; tries < 60; tries++)
                {
                    double la = b.Lat + (rnd.NextDouble() - 0.5) * 8, lo = b.Lon + (rnd.NextDouble() - 0.5) * 10;
                    if (Math.Abs(la) < 80 && !WorldData.IsLand(la, lo)) { s.Lat = la; s.Lon = lo; break; }
                }
                s.Brg = rnd.NextDouble() * 360; s.Name = ShipNames[i % ShipNames.Length];
                Ships.Add(s);
            }
            for (int i = 0; i < 9; i++) AddTunnel();
        }

        // a point on land (or, for a naval base, right on the coast) within about this many kilometres of a place
        double[] LandNear(double lat, double lon, double km, bool coast)
        {
            for (int tries = 0; tries < 80; tries++)
            {
                double brg = rnd.NextDouble() * 360;
                double la = lat, lo = lon;
                Advance(ref la, ref lo, brg, km * 1000.0 * (0.4 + 0.6 * rnd.NextDouble()));
                if (!WorldData.IsLand(la, lo)) continue;
                if (!coast) return new double[] { la, lo };
                // walk on in the same direction until the sea is reached
                double l2 = la, o2 = lo;
                for (int k = 0; k < 40; k++)
                {
                    double nl = l2, no = o2;
                    Advance(ref nl, ref no, brg, 8000);
                    if (!WorldData.IsLand(nl, no)) return new double[] { l2, o2 };
                    l2 = nl; o2 = no;
                }
            }
            return null;
        }

        // aircraft round a place (the one being tracked has others about it)
        public void AddNear(double lat, double lon, int n)
        {
            for (int i = 0; i < n; i++)
            {
                Flier f = new Flier();
                f.Mil = i % 4 == 0;
                f.Lat = lat + (rnd.NextDouble() - 0.5) * 2.2; f.Lon = lon + (rnd.NextDouble() - 0.5) * 3.0;
                double brg = rnd.NextDouble() * 360;
                f.Speed = f.Mil ? 280 + rnd.NextDouble() * 120 : 225 + rnd.NextDouble() * 35;
                double[] far = { f.Lat, f.Lon }; double la = f.Lat, lo = f.Lon;
                Advance(ref la, ref lo, brg, 3000000);
                f.DestLat = la; f.DestLon = lo; f.Brg = brg;
                f.Code = f.Mil ? MilCodes[rnd.Next(MilCodes.Length)] + " " + rnd.Next(10, 99) : Airlines[rnd.Next(Airlines.Length)] + rnd.Next(100, 9999);
                Fliers.Add(f);
            }
        }

        // what the Machine has just broken into, newest last
        public readonly List<string> Log = new List<string>();
        public readonly List<int> LogTone = new List<int>();
        DateTime nextLog = DateTime.MinValue;
        static readonly string[] Targets = { "ROUTER", "AIR TRAFFIC RADAR", "SCADA GATEWAY", "CCTV HUB", "BANK GATEWAY", "SATELLITE UPLINK", "CELL TOWER", "PORT CRANE CONTROL", "AIRPORT TOWER", "POWER SUBSTATION" };

        void StepLog(DateTime now)
        {
            if (now < nextLog) return;
            nextLog = now.AddMilliseconds(rnd.NextDouble() < 0.3 ? rnd.Next(150, 500) : rnd.Next(900, 3200));
            WCity c = world.Cities[rnd.Next(150)];
            int tone = rnd.Next(10) < 5 ? 2 : rnd.Next(10) < 7 ? 1 : 0;   // 2 owned, 1 breached, 0 scanned
            Log.Add(DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture) + "  " + Targets[rnd.Next(Targets.Length)] + " " + rnd.Next(10, 250) + "." + rnd.Next(0, 255) + "." + rnd.Next(0, 255) + "." + rnd.Next(1, 254) + "  " + c.Name.ToUpperInvariant() + "  " + (tone == 2 ? "OWNED" : tone == 1 ? "BREACHED" : "SCANNED"));
            LogTone.Add(tone);
            while (Log.Count > 9) { Log.RemoveAt(0); LogTone.RemoveAt(0); }
        }

        public void DrawLog(Graphics g, float x, float y, float w, Look look)
        {
            int n = Log.Count;
            if (n == 0) return;
            float h = 36f + n * 19f;
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(190, 0, 0, 0))) g.FillRectangle(bg, x, y, w, h);
            using (Pen edge = new Pen(Color.FromArgb(180, 255, 80, 70), 1.2f)) g.DrawRectangle(edge, x, y, w, h);
            using (SolidBrush hb = new SolidBrush(Color.FromArgb(255, 100, 90))) g.DrawString("INTRUSIONS  //  LIVE", look.Tiny, hb, x + 12f, y + 8f);
            g.SetClip(new RectangleF(x, y, w, h));
            for (int i = 0; i < n; i++)
            {
                Color col = LogTone[i] == 2 ? Color.FromArgb(110, 255, 150) : LogTone[i] == 1 ? Color.FromArgb(255, 190, 80) : Color.FromArgb(150, 170, 190);
                using (SolidBrush b = new SolidBrush(col)) g.DrawString(Log[i], look.Tiny, b, x + 12f, y + 30f + i * 19f);
            }
            g.ResetClip();
        }

        void AddBase(string name, double lat, double lon, int kind) { MilBase b = new MilBase(); b.Name = name; b.Lat = lat; b.Lon = lon; b.Kind = kind; Bases.Add(b); }

        void AddSat(int i)
        {
            OrbitSat s = new OrbitSat();
            s.Incl = (rnd.Next(100) < 60 ? 98.0 : 20.0 + rnd.NextDouble() * 60.0) * Math.PI / 180.0;
            s.Raan = rnd.NextDouble() * Math.PI * 2; s.Phase = rnd.NextDouble() * Math.PI * 2;
            s.Rate = (Math.PI * 2) / (200.0 + rnd.NextDouble() * 160.0);   // a lap in a few minutes, so it can be seen moving
            s.Name = (i % 5 == 0 ? "KH-" : i % 5 == 1 ? "NROL-" : i % 5 == 2 ? "USA " : i % 5 == 3 ? "COSMOS " : "SAT ") + rnd.Next(10, 399);
            s.Imaging = i < 4;
            Sats.Add(s);
        }

        // an aircraft on a long flight between two big cities
        void AddFlier(bool mil)
        {
            Flier f = new Flier();
            for (int tries = 0; tries < 100; tries++)
            {
                WCity a = world.Cities[rnd.Next(70)], b = world.Cities[rnd.Next(70)];
                if (a == b || a.Home || b.Home) continue;
                double km = Globe.Km(a, b);
                if (km < 900 || km > 9000) continue;
                double t = rnd.NextDouble();
                double[] p = Slerp(a.Lat, a.Lon, b.Lat, b.Lon, t);
                f.Lat = p[0]; f.Lon = p[1]; f.DestLat = b.Lat; f.DestLon = b.Lon;
                break;
            }
            f.Mil = mil;
            f.Speed = mil ? 260 + rnd.NextDouble() * 120 : 225 + rnd.NextDouble() * 35;
            f.Code = mil ? MilCodes[rnd.Next(MilCodes.Length)] + " " + rnd.Next(10, 99) : Airlines[rnd.Next(Airlines.Length)] + rnd.Next(100, 9999);
            f.Brg = Bearing(f.Lat, f.Lon, f.DestLat, f.DestLon);
            Fliers.Add(f);
        }

        void AddTunnel()
        {
            Tunnel t = new Tunnel();
            WCity a = world.Cities[rnd.Next(120)], b = world.Cities[rnd.Next(120)];
            t.Lat1 = a.Lat; t.Lon1 = a.Lon; t.Lat2 = b.Lat; t.Lon2 = b.Lon; t.Speed = 0.06 + rnd.NextDouble() * 0.1; t.T = rnd.NextDouble(); t.Tone = rnd.Next(3);
            Tunnels.Add(t);
        }

        // ------------------------------------------------------------------ geometry

        public static double[] Slerp(double lat1, double lon1, double lat2, double lon2, double t)
        {
            double la1 = lat1 * Math.PI / 180, lo1 = lon1 * Math.PI / 180, la2 = lat2 * Math.PI / 180, lo2 = lon2 * Math.PI / 180;
            double x1 = Math.Cos(la1) * Math.Cos(lo1), y1 = Math.Cos(la1) * Math.Sin(lo1), z1 = Math.Sin(la1);
            double x2 = Math.Cos(la2) * Math.Cos(lo2), y2 = Math.Cos(la2) * Math.Sin(lo2), z2 = Math.Sin(la2);
            double om = Math.Acos(Math.Max(-1, Math.Min(1, x1 * x2 + y1 * y2 + z1 * z2)));
            if (om < 1e-6) return new double[] { lat1, lon1 };
            double k1 = Math.Sin((1 - t) * om) / Math.Sin(om), k2 = Math.Sin(t * om) / Math.Sin(om);
            double px = k1 * x1 + k2 * x2, py = k1 * y1 + k2 * y2, pz = k1 * z1 + k2 * z2;
            return new double[] { Math.Atan2(pz, Math.Sqrt(px * px + py * py)) * 180 / Math.PI, Math.Atan2(py, px) * 180 / Math.PI };
        }

        public static double Bearing(double lat1, double lon1, double lat2, double lon2)
        {
            double la1 = lat1 * Math.PI / 180, la2 = lat2 * Math.PI / 180, dl = (lon2 - lon1) * Math.PI / 180;
            double b = Math.Atan2(Math.Sin(dl) * Math.Cos(la2), Math.Cos(la1) * Math.Sin(la2) - Math.Sin(la1) * Math.Cos(la2) * Math.Cos(dl));
            return (b * 180 / Math.PI + 360) % 360;
        }

        // move a place on along a bearing by this many metres
        static void Advance(ref double lat, ref double lon, double brg, double metres)
        {
            double d = metres / 6371000.0, b = brg * Math.PI / 180, la = lat * Math.PI / 180, lo = lon * Math.PI / 180;
            double la2 = Math.Asin(Math.Sin(la) * Math.Cos(d) + Math.Cos(la) * Math.Sin(d) * Math.Cos(b));
            double lo2 = lo + Math.Atan2(Math.Sin(b) * Math.Sin(d) * Math.Cos(la), Math.Cos(d) - Math.Sin(la) * Math.Sin(la2));
            lat = la2 * 180 / Math.PI; lon = ((lo2 * 180 / Math.PI + 540) % 360) - 180;
        }

        static double[] SatPos(OrbitSat s)
        {
            // a circular orbit: its place in the orbit, tilted and turned, and the Earth turning underneath
            double u = s.Phase;
            double x = Math.Cos(u), y = Math.Sin(u);
            double xi = x, yi = y * Math.Cos(s.Incl), zi = y * Math.Sin(s.Incl);
            double xr = xi * Math.Cos(s.Raan) - yi * Math.Sin(s.Raan), yr = xi * Math.Sin(s.Raan) + yi * Math.Cos(s.Raan);
            double lat = Math.Asin(Math.Max(-1, Math.Min(1, zi))) * 180 / Math.PI, lon = Math.Atan2(yr, xr) * 180 / Math.PI;
            return new double[] { lat, lon };
        }

        // ------------------------------------------------------------------ one step

        public void Step()
        {
            DateTime now = DateTime.UtcNow;
            float dt = (float)Math.Min(0.2, (now - last).TotalSeconds);
            last = now;
            StepLog(now);
            // aircraft are shown moving faster the further out the camera is, so they can be seen moving
            double accel = Math.Max(1.0, Math.Min(120.0, 0.02 / Math.Max(1e-6, Ppm)));
            foreach (Flier f in Fliers)
            {
                f.Brg = Bearing(f.Lat, f.Lon, f.DestLat, f.DestLon);
                Advance(ref f.Lat, ref f.Lon, f.Brg, f.Speed * dt * accel);
                if (now >= f.NextTrail) { f.NextTrail = now.AddMilliseconds(600); f.Trail.Add(new double[] { f.Lat, f.Lon }); if (f.Trail.Count > 14) f.Trail.RemoveAt(0); }
                double dl = (f.DestLat - f.Lat) * 111.0, dn = (f.DestLon - f.Lon) * 111.0 * Math.Cos(f.Lat * Math.PI / 180);
                if (dl * dl + dn * dn < 60.0 * 60.0)
                {
                    // landed: a new flight from there
                    WCity a = null;
                    for (int tries = 0; tries < 50; tries++) { WCity c = world.Cities[rnd.Next(70)]; if (!c.Home && Globe.Km(c, new WCity { Lat = f.Lat, Lon = f.Lon }) > 900) { a = c; break; } }
                    if (a != null) { f.DestLat = a.Lat; f.DestLon = a.Lon; }
                    f.Trail.Clear();
                }
            }
            foreach (OrbitSat s in Sats)
            {
                s.Phase += s.Rate * dt; s.Raan += 0.00005 * dt;
                if (now >= s.NextTrack) { s.NextTrack = now.AddMilliseconds(900); double[] p = SatPos(s); s.Track.Add(p); if (s.Track.Count > 40) s.Track.RemoveAt(0); }
            }
            foreach (Ship sh in Ships)
            {
                double nl = sh.Lat, no = sh.Lon;
                Advance(ref nl, ref no, sh.Brg, 9.0 * dt * accel);
                if (WorldData.IsLand(nl, no)) sh.Brg = (sh.Brg + 120 + rnd.Next(120)) % 360;   // turns away from the shore
                else { sh.Lat = nl; sh.Lon = no; }
                if (rnd.Next(2000) == 0) sh.Brg = (sh.Brg + rnd.Next(-60, 60) + 360) % 360;
            }
            foreach (Tunnel t in Tunnels)
            {
                t.T += t.Speed * dt;
                if (t.T > 1.4) { Tunnels.Remove(t); AddTunnel(); break; }
            }
        }

        // ------------------------------------------------------------------ drawing

        static int A(double v) { return Math.Max(0, Math.Min(255, (int)v)); }

        // everything that is moving over the world. scale: pixels a metre where the camera is
        public void Draw(Graphics g, Projector proj, float scale, Look look, bool onGlobe)
        {
            DateTime now = DateTime.UtcNow;
            double sec = (now - Globe.T0).TotalSeconds;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float detail = Math.Max(0f, Math.Min(1f, (scale - 1.5e-4f) / 8e-4f));   // how much is shown: more as it gets closer

            // the Machine's data tunnels between cities, with packets running along them
            foreach (Tunnel t in Tunnels)
            {
                Color col = t.Tone == 0 ? Color.FromArgb(110, 240, 215) : t.Tone == 1 ? Color.FromArgb(120, 190, 255) : Color.FromArgb(255, 120, 200);
                PointF[] pts = new PointF[22]; bool[] vis = new bool[22];
                for (int i = 0; i < 22; i++)
                {
                    double[] p = Slerp(t.Lat1, t.Lon1, t.Lat2, t.Lon2, i / 21.0);
                    vis[i] = proj(p[0], p[1], out pts[i]);
                    if (onGlobe && vis[i]) { float lift = (float)Math.Sin(Math.PI * i / 21.0) * 26f * Math.Max(1f, scale / 2e-4f); pts[i].Y -= lift; }
                }
                using (Pen pen = new Pen(Color.FromArgb(90, col), 1.2f))
                    for (int i = 0; i + 1 < 22; i++) if (vis[i] && vis[i + 1]) g.DrawLine(pen, pts[i], pts[i + 1]);
                double tt = Math.Max(0, Math.Min(1, t.T));
                int k = (int)(tt * 21);
                if (k < 21 && vis[k]) using (SolidBrush b = new SolidBrush(Color.FromArgb(235, col))) g.FillEllipse(b, pts[k].X - 3f, pts[k].Y - 3f, 6f, 6f);
            }

            // bases with their radars
            foreach (MilBase mb in Bases)
            {
                PointF p;
                if (!proj(mb.Lat, mb.Lon, out p)) continue;
                Color col = mb.Kind == 2 ? Color.FromArgb(255, 200, 70) : Color.FromArgb(255, 80, 70);
                float s = 4.6f;
                PointF[] dia = { new PointF(p.X, p.Y - s), new PointF(p.X + s, p.Y), new PointF(p.X, p.Y + s), new PointF(p.X - s, p.Y) };
                using (SolidBrush b = new SolidBrush(Color.FromArgb(235, col))) g.FillPolygon(b, dia);
                double ph = (sec * 0.5 + mb.Lat * 0.1) % 1.0;
                float rr = 6f + (float)ph * 38f;
                using (Pen pen = new Pen(Color.FromArgb(A(170 * (1 - ph)), col), 1.2f)) g.DrawEllipse(pen, p.X - rr, p.Y - rr, rr * 2f, rr * 2f);
                if (scale > 3e-4f)
                {
                    float wr = Math.Max(12f, Math.Min(520f, 150000f * scale));
                    using (Pen pen = new Pen(Color.FromArgb(90, col), 1.2f)) { pen.DashStyle = DashStyle.Dash; g.DrawEllipse(pen, p.X - wr, p.Y - wr, wr * 2f, wr * 2f); }
                }
                if (scale > 1.8e-4f)
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(A(120 + 130 * detail), col))) g.DrawString(mb.Name + (scale > 6e-4f ? (mb.Kind == 2 ? "  SIGINT" : mb.Kind == 1 ? "  NAVAL" : "  AIR") : ""), look.Tiny, b, p.X + 8f, p.Y - 7f);
            }

            // ships
            foreach (Ship sh in Ships)
            {
                PointF p;
                if (!proj(sh.Lat, sh.Lon, out p)) continue;
                using (SolidBrush b = new SolidBrush(Color.FromArgb(230, 255, 130, 90))) g.FillRectangle(b, p.X - 2.5f, p.Y - 2.5f, 5f, 5f);
                if (scale > 2.5e-4f) using (SolidBrush b = new SolidBrush(Color.FromArgb(190, 255, 150, 110))) g.DrawString(sh.Name, look.Tiny, b, p.X + 6f, p.Y - 6f);
            }

            // satellites with their ground tracks
            foreach (OrbitSat s in Sats)
            {
                double[] sp = SatPos(s);
                PointF p;
                if (!proj(sp[0], sp[1], out p)) continue;
                if (s.Track.Count > 1)
                {
                    PointF[] tp = new PointF[s.Track.Count + 1]; bool ok = true;
                    for (int i = 0; i < s.Track.Count; i++) { PointF q; if (!proj(s.Track[i][0], s.Track[i][1], out q)) ok = false; tp[i] = q; }
                    tp[tp.Length - 1] = p;
                    if (ok) using (Pen pen = new Pen(Color.FromArgb(s.Imaging ? 120 : 55, 150, 200, 255), 1f)) g.DrawLines(pen, tp);
                }
                using (SolidBrush b = new SolidBrush(Color.FromArgb(70, 160, 210, 255))) g.FillEllipse(b, p.X - 5f, p.Y - 5f, 10f, 10f);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(245, 240, 248, 255))) g.FillRectangle(b, p.X - 1.8f, p.Y - 1.8f, 3.6f, 3.6f);
                if (s.Imaging)
                {
                    float fr = Math.Max(14f, Math.Min(420f, 380000f * scale));
                    using (Pen pen = new Pen(Color.FromArgb(110, 120, 230, 255), 1.2f)) { pen.DashStyle = DashStyle.Dash; g.DrawEllipse(pen, p.X - fr, p.Y - fr, fr * 2f, fr * 2f); }
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(220, 150, 230, 255))) g.DrawString(s.Name, look.Tiny, b, p.X + 8f, p.Y - 7f);
                }
                else if (detail > 0.2f) using (SolidBrush b = new SolidBrush(Color.FromArgb(A(160 * detail), 170, 200, 240))) g.DrawString(s.Name, look.Tiny, b, p.X + 6f, p.Y - 6f);
            }
        }

        // counts for the status boxes: they run on with the clock, so they are never the same twice
        public static long AircraftTracked { get { return 11800 + (long)((DateTime.UtcNow - new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds * 0.37) % 4200 + (DateTime.UtcNow.Second * 7); } }
    }
}
