// Display 1: the whole world on a slowly spinning globe. The Machine picks out numbers and follows them from
// city to city. When it finds one, or a threat comes up anywhere, the globe turns to that city and the view
// dives in and cuts to the live cameras there: crowds of people, a box on every face, one person followed.
// Assets are flown in from wherever they are stationed (the globe again, with their routes), and a threat
// in the home town goes down to street level (MapScene).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;

namespace HackerLock
{
    class WorldScene : Scene
    {
        readonly SaverForm f;
        readonly Globe g;
        readonly WorldData W;
        readonly Look look;
        readonly MapScene home;
        readonly int Wd, Ht;
        readonly GlobeRender gr;
        readonly float cx, cy, R;
        const float ZMax = 7f;

        double spin;
        float gz = 1f, gzWant = 1f;
        int focusCity = -1;
        int mode;                           // 0 the globe, 1 the cameras, 2 the home town at street level
        DateTime modeStart = DateTime.UtcNow, flashStart = DateTime.MinValue, last = DateTime.UtcNow, handledFound = DateTime.MinValue;
        bool foundSeq;
        int foundCity;
        WMark foundMark;
        readonly List<CamView> feeds = new List<CamView>();
        DateTime nextCycle;
        readonly string[] places = { "CENTRAL STATION", "MAIN SQUARE", "MARKET STREET", "BUS TERMINAL", "SHOPPING AVENUE", "METRO ENTRANCE", "HARBOUR WALK", "UNIVERSITY GATE", "TOWN HALL STEPS", "AIRPORT ARRIVALS" };
        readonly Random rnd = new Random(Guid.NewGuid().GetHashCode());
        PointF pivot;

        public WorldScene(SaverForm form)
        {
            f = form; g = form.Globe; W = g.W; look = form.Look; Wd = form.W; Ht = form.H;
            home = new MapScene(form);
            R = Math.Min(Ht * 0.40f, Wd * 0.25f);
            cx = Wd / 2f; cy = Ht / 2f + 10f;
            gr = new GlobeRender(W, (int)R, 24f);
            spin = 0.4;
            pivot = new PointF(cx, cy);
        }

        // ------------------------------------------------------------------ what happens when

        static double Wrap(double a) { while (a > Math.PI) a -= 2 * Math.PI; while (a < -Math.PI) a += 2 * Math.PI; return a; }

        public override void Step()
        {
            DateTime now = DateTime.UtcNow;
            float dt = (float)Math.Min(0.1, (now - last).TotalSeconds);
            last = now;
            if (g.LocalActive)
            {
                if (mode != 2) { mode = 2; flashStart = now; }
                home.Step();
                return;
            }
            if (mode == 2) { mode = 0; modeStart = now; flashStart = now; gz = ZMax; gzWant = 1f; focusCity = -1; }

            Direct(now);

            // the globe turns slowly by itself, or turns to face a city; the zoom eases in and out
            if (focusCity >= 0)
            {
                double diff = Wrap(W.Cities[focusCity].Lon * Math.PI / 180.0 - spin);
                spin += diff * Math.Min(1.0, dt * 1.5);
            }
            else spin += dt * 0.04;
            gz = (float)Math.Exp(Math.Log(gz) + (Math.Log(gzWant) - Math.Log(gz)) * Math.Min(1.0, dt * 1.3));
            if (mode == 1) StepFeeds(dt, now);
        }

        void Direct(DateTime now)
        {
            WIncident inc = g.Cur;
            double inMode = (now - modeStart).TotalSeconds;

            if (inc == null)
            {
                if (mode == 1 && !foundSeq) ToGlobe(now);
                if (mode == 0 && !foundSeq && g.FoundMark != null && g.FoundAt > handledFound && g.Search == null)
                {
                    handledFound = g.FoundAt;
                    foundSeq = true; foundMark = g.FoundMark; foundCity = foundMark.City;
                }
                if (foundSeq)
                {
                    if (mode == 0)
                    {
                        focusCity = foundCity; gzWant = ZMax;
                        if (gz > ZMax * 0.93f) ToCams(now);
                    }
                    else if (mode == 1 && inMode > 17) { foundSeq = false; ToGlobe(now); }
                }
                else if (mode == 0) { focusCity = -1; gzWant = 1f; }
                return;
            }
            foundSeq = false;
            double el = (now - inc.StageStart).TotalSeconds;
            if (mode == 0)
            {
                focusCity = inc.City;
                // while the assets come in, the globe shows their routes
                if (inc.Stage == 2 && !inc.Home && inMode < 12) { gzWant = 1f; return; }
                gzWant = ZMax;
                if (gz > ZMax * 0.93f || inc.Stage >= 1) ToCams(now);
            }
            else if (mode == 1)
            {
                if (inc.Home && inc.Stage == 0 && inMode > 9) { g.StartLocal(); return; }
                if (!inc.Home && inc.Stage == 2 && inMode > 20) { mode = 0; modeStart = now; flashStart = now; gz = 1.4f; gzWant = 1f; return; }
                if (inc.Stage == 4 && el > 3.5) ToGlobe(now);
            }
        }

        void ToCams(DateTime now)
        {
            mode = 1; modeStart = now; flashStart = now;
            feeds.Clear();
            Rectangle main = MainRect();
            feeds.Add(new CamView(main.Width, main.Height, rnd.Next(100, 9999), places[rnd.Next(places.Length)], 62, true, rnd.Next(), look));
            for (int i = 0; i < 3; i++) feeds.Add(new CamView(SmallRect(i).Width, SmallRect(i).Height, rnd.Next(100, 9999), places[rnd.Next(places.Length)], 30, false, rnd.Next(), look));
            nextCycle = now.AddSeconds(14 + rnd.Next(6));
        }

        void ToGlobe(DateTime now)
        {
            mode = 0; modeStart = now; flashStart = now;
            gz = ZMax; gzWant = 1f;
        }

        Rectangle MainRect() { return new Rectangle((int)(Wd * 0.335f), 100, (int)(Wd * 0.645f), (int)(Ht * 0.585f)); }

        Rectangle SmallRect(int i)
        {
            Rectangle m = MainRect();
            int gap = 14, w = (m.Width - 2 * gap) / 3, y = m.Bottom + 16;
            return new Rectangle(m.X + i * (w + gap), y, w, Ht - 36 - y);
        }

        void StepFeeds(float dt, DateTime now)
        {
            foreach (CamView v in feeds) v.Step(dt, (now - Globe.T0).TotalSeconds);
            if (now >= nextCycle)
            {
                // another camera takes over as the main picture; the old one drops to a small picture and keeps following
                nextCycle = now.AddSeconds(15 + rnd.Next(8));
                Rectangle main = MainRect();
                feeds[0] = new CamView(main.Width, main.Height, rnd.Next(100, 9999), places[rnd.Next(places.Length)], 62, true, rnd.Next(), look);
                flashStart = now.AddSeconds(-0.45);
                int k = rnd.Next(1, 4);
                feeds[k] = new CamView(SmallRect(k - 1).Width, SmallRect(k - 1).Height, rnd.Next(100, 9999), places[rnd.Next(places.Length)], 30, false, rnd.Next(), look);
            }
        }

        // ------------------------------------------------------------------ drawing

        static float Smooth(float x) { x = Math.Max(0f, Math.Min(1f, x)); return x * x * (3f - 2f * x); }

        // a place on the globe as a point on the screen (false when it is round the back)
        bool Pt(double lat, double lon, out PointF p)
        {
            float vx, vy, vz;
            gr.Project(lat, lon, spin, out vx, out vy, out vz);
            p = Zoom(new PointF(cx + vx * R, cy - vy * R));
            return vz > 0.03f;
        }

        PointF Zoom(PointF p)
        {
            if (gz <= 1.001f) return p;
            float t = Smooth((gz - 1f) / (ZMax - 1f));
            PointF c = new PointF(pivot.X + (cx - pivot.X) * t, pivot.Y + (cy - pivot.Y) * t);
            return new PointF(c.X + gz * (p.X - pivot.X), c.Y + gz * (p.Y - pivot.Y));
        }

        // a point on the line between two places, lifted off the ground the further along it is (t 0 to 1)
        bool Arc(double lat1, double lon1, double lat2, double lon2, float t, float lift, out PointF p)
        {
            double a1 = lat1 * Math.PI / 180, o1 = lon1 * Math.PI / 180, a2 = lat2 * Math.PI / 180, o2 = lon2 * Math.PI / 180;
            double x1 = Math.Cos(a1) * Math.Sin(o1), y1 = Math.Sin(a1), z1 = Math.Cos(a1) * Math.Cos(o1);
            double x2 = Math.Cos(a2) * Math.Sin(o2), y2 = Math.Sin(a2), z2 = Math.Cos(a2) * Math.Cos(o2);
            double dot = Math.Max(-1, Math.Min(1, x1 * x2 + y1 * y2 + z1 * z2));
            double om = Math.Acos(dot), so = Math.Sin(om);
            double k1 = so < 1e-6 ? 1 - t : Math.Sin((1 - t) * om) / so, k2 = so < 1e-6 ? t : Math.Sin(t * om) / so;
            double h = 1.0 + lift * Math.Sin(Math.PI * t);
            double ox = (k1 * x1 + k2 * x2) * h, oy = (k1 * y1 + k2 * y2) * h, oz = (k1 * z1 + k2 * z2) * h;
            double bx = ox * Math.Cos(spin) - oz * Math.Sin(spin), bz = oz * Math.Cos(spin) + ox * Math.Sin(spin), by = oy;
            double ct = Math.Cos(gr.Tilt), st = Math.Sin(gr.Tilt);
            float vx = (float)bx, vy = (float)(by * ct - bz * st), vz = (float)(by * st + bz * ct);
            p = Zoom(new PointF(cx + vx * R, cy - vy * R));
            return vz > 0.0f || vx * vx + vy * vy > 1.02f;
        }

        public override void Draw(Graphics gx)
        {
            if (mode == 2) { home.Draw(gx); DrawFlash(gx); return; }
            gx.CompositingMode = CompositingMode.SourceOver;
            if (mode == 1) DrawCams(gx); else DrawGlobe(gx);
            DrawFlash(gx);
        }

        void DrawFlash(Graphics gx)
        {
            double age = (DateTime.UtcNow - flashStart).TotalSeconds;
            if (age < 0 || age > 0.7) return;
            using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(210 * (1.0 - age / 0.7)), 215, 235, 255))) gx.FillRectangle(b, 0, 0, Wd, Ht);
            Random n = new Random((int)(age * 1000));
            using (SolidBrush line = new SolidBrush(Color.FromArgb(120, 255, 255, 255)))
                for (int i = 0; i < 18; i++) gx.FillRectangle(line, 0, n.Next(Ht), Wd, 1 + n.Next(3));
        }

        void DrawGlobe(Graphics gx)
        {
            gx.Clear(Color.Black);
            // the globe zooms about the city it is facing
            if (focusCity >= 0)
            {
                float vx, vy, vz; WCity fc = W.Cities[focusCity];
                gr.Project(fc.Lat, fc.Lon, spin, out vx, out vy, out vz);
                pivot = new PointF(cx + vx * R, cy - vy * R);
            }
            else pivot = new PointF(cx, cy);
            gr.Render(spin);
            PointF gc = Zoom(new PointF(cx, cy));
            float gR = R * gz;
            gx.SmoothingMode = SmoothingMode.AntiAlias;
            using (Pen halo = new Pen(Color.FromArgb(60, 90, 170, 255), 6f)) gx.DrawEllipse(halo, gc.X - gR - 3f, gc.Y - gR - 3f, gR * 2f + 6f, gR * 2f + 6f);
            GraphicsState st = gx.Save();
            gx.SmoothingMode = SmoothingMode.None; gx.CompositingMode = CompositingMode.SourceCopy; gx.CompositingQuality = CompositingQuality.HighSpeed;
            gx.InterpolationMode = InterpolationMode.NearestNeighbor; gx.PixelOffsetMode = PixelOffsetMode.HighSpeed;
            gx.TranslateTransform(gc.X, gc.Y);
            gx.ScaleTransform(gz, gz);
            gx.DrawImage(gr.Image, new Rectangle(-(int)R, -(int)R, gr.D, gr.D));
            gx.Restore(st);
            gx.CompositingMode = CompositingMode.SourceOver;
            gx.SmoothingMode = SmoothingMode.AntiAlias;

            DateTime utc = DateTime.UtcNow;
            double nowS = (utc - Globe.T0).TotalSeconds;
            float ms = Math.Min(1.8f, 0.9f + 0.15f * gz);

            // the people who are connected
            foreach (WLink lk in g.Links)
            {
                double la = Merc.Lat(lk.A.Y), lo = Merc.Lon(lk.A.X), lb = Merc.Lat(lk.B.Y), lob = Merc.Lon(lk.B.X);
                PointF[] line = new PointF[16]; bool[] vis = new bool[16];
                for (int i = 0; i < 16; i++) vis[i] = Arc(la, lo, lb, lob, i / 15f, 0.05f, out line[i]);
                using (Pen pen = new Pen(Color.FromArgb(120, 230, 240, 255), 1.2f))
                {
                    pen.DashStyle = DashStyle.Dot;
                    for (int i = 0; i + 1 < 16; i++) if (vis[i] && vis[i + 1]) gx.DrawLine(pen, line[i], line[i + 1]);
                }
            }

            // devices pinging, cameras being scanned
            foreach (float[] pl in g.Pulses)
            {
                double age = nowS - pl[2], life = pl[3] >= 3 ? 1.6 : 2.2;
                if (age < 0 || age > life) continue;
                PointF p;
                if (!Pt(Merc.Lat(pl[1]), Merc.Lon(pl[0]), out p)) continue;
                float fade = (float)(1.0 - age / life);
                float r = (float)((pl[3] >= 3 ? 5 : 3) + age * (pl[3] >= 3 ? 20 : 9)) * ms;
                Color c = pl[3] == 4 ? Pal.Yellow : pl[3] == 3 ? Color.FromArgb(120, 230, 255) : Color.FromArgb(110, 240, 215);
                using (Pen pen = new Pen(Color.FromArgb((int)(190 * fade), c), pl[3] >= 3 ? 1.8f : 1.1f)) gx.DrawEllipse(pen, p.X - r, p.Y - r, r * 2f, r * 2f);
            }

            DrawMarks(gx, utc, ms);
            DrawUnits(gx, utc, ms);
            WIncident inc = g.Cur;
            if (inc != null) DrawIncident(gx, inc, nowS, ms);
            DrawSearch(gx);
            f.DrawLockBox(gx);
            f.DrawFeed(gx, g.Feed, "THE MACHINE  //  SURVEILLANCE FEED", 36, Ht - 36 - (10 * 19 + 50), 760, 10);
            DrawStatus(gx);
            f.DrawHud(gx);
            if (gz > 2f) DrawViewfinder(gx);
            if (inc != null) DrawCard(gx, inc, new RectangleF(Wd - 480f, 140f, 440f, 150f));
        }

        void DrawViewfinder(Graphics gx)
        {
            float zf = Smooth((gz - 2f) / 4f);
            float inset = 26f + (1f - zf) * 60f, len = 54f;
            using (Pen vf = new Pen(Color.FromArgb((int)(200 * zf), Pal.Pale), 2f))
            {
                gx.DrawLines(vf, new[] { new PointF(inset, inset + len), new PointF(inset, inset), new PointF(inset + len, inset) });
                gx.DrawLines(vf, new[] { new PointF(Wd - inset - len, inset), new PointF(Wd - inset, inset), new PointF(Wd - inset, inset + len) });
                gx.DrawLines(vf, new[] { new PointF(inset, Ht - inset - len), new PointF(inset, Ht - inset), new PointF(inset + len, Ht - inset) });
                gx.DrawLines(vf, new[] { new PointF(Wd - inset - len, Ht - inset), new PointF(Wd - inset, Ht - inset), new PointF(Wd - inset, Ht - inset - len) });
            }
            if (focusCity >= 0 && zf > 0.5f)
                using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(230 * zf), Pal.Pale)))
                    gx.DrawString("ACCESSING CAMERAS IN " + g.Name(focusCity), look.Mid, b, cx - 190f, Ht - 110f);
        }

        static void Brackets(Graphics gx, Color col, float x, float y, float h)
        {
            float k = Math.Max(3f, h * 0.45f);
            using (Pen p = new Pen(col, 1.5f))
            {
                gx.DrawLines(p, new[] { new PointF(x - h, y - h + k), new PointF(x - h, y - h), new PointF(x - h + k, y - h) });
                gx.DrawLines(p, new[] { new PointF(x + h - k, y - h), new PointF(x + h, y - h), new PointF(x + h, y - h + k) });
                gx.DrawLines(p, new[] { new PointF(x - h, y + h - k), new PointF(x - h, y + h), new PointF(x - h + k, y + h) });
                gx.DrawLines(p, new[] { new PointF(x + h - k, y + h), new PointF(x + h, y + h), new PointF(x + h, y + h - k) });
            }
        }

        // the numbers that matter: a bracket on the city they are in, or a line across the globe while they travel
        void DrawMarks(Graphics gx, DateTime utc, float ms)
        {
            foreach (WMark m in g.Marks)
            {
                bool tracked = utc < m.TrackUntil;
                Color col = m.Cat == 2 ? Pal.Red : tracked ? Color.White : Pal.Yellow;
                PointF p;
                bool vis;
                if (m.Moving)
                {
                    WCity a = W.Cities[m.City], b = W.Cities[m.To];
                    float t = (float)Math.Min(1.0, (utc - m.TripStart).TotalSeconds / m.TripSecs);
                    PointF[] tr = new PointF[18]; bool[] tv = new bool[18];
                    int n = Math.Max(2, (int)(t * 17) + 1);
                    for (int i = 0; i < n; i++) tv[i] = Arc(a.Lat, a.Lon, b.Lat, b.Lon, t * i / (n - 1), 0.06f, out tr[i]);
                    using (Pen pen = new Pen(Color.FromArgb(200, col), 1.8f)) for (int i = 0; i + 1 < n; i++) if (tv[i] && tv[i + 1]) gx.DrawLine(pen, tr[i], tr[i + 1]);
                    vis = Arc(a.Lat, a.Lon, b.Lat, b.Lon, t, 0.06f, out p);
                }
                else vis = Pt(W.Cities[m.City].Lat, W.Cities[m.City].Lon, out p);
                if (!vis) continue;
                float r = (m.Cat == 2 ? 3.6f : 2.6f) * ms;
                using (SolidBrush b = new SolidBrush(col)) gx.FillEllipse(b, p.X - r, p.Y - r, r * 2f, r * 2f);
                float h = (tracked || m.Cat == 2 ? 9f : 6f) * ms;
                Brackets(gx, col, p.X, p.Y, h);
                if (tracked || m.Cat == 2 || gz > 2f)
                    using (SolidBrush b = new SolidBrush(col))
                        gx.DrawString((tracked ? "TRACKING " : "") + m.Label + (tracked ? "  " + m.Role : m.Moving ? "" : "  " + W.Cities[m.City].Name.ToUpperInvariant()), look.Tiny, b, p.X + h + 3f, p.Y - 7f);
            }
        }

        // the assets: parked in cities, or flying to a threat
        void DrawUnits(Graphics gx, DateTime utc, float ms)
        {
            WIncident inc = g.Cur;
            using (SolidBrush ab = new SolidBrush(Pal.Blue))
            using (Pen ae = new Pen(Color.FromArgb(230, 255, 255, 255), 1.2f))
            using (SolidBrush at = new SolidBrush(Color.FromArgb(235, 160, 205, 255)))
                foreach (Unit u in g.Units)
                {
                    bool mine = inc != null && inc.Agents.Contains(u);
                    PointF p; bool vis;
                    if (u.Flying)
                    {
                        WCity a = W.Cities[u.From], b = W.Cities[u.To];
                        float t = (float)Math.Min(1.0, (utc - u.Start).TotalSeconds / u.Dur);
                        PointF[] line = new PointF[22]; bool[] lv = new bool[22];
                        for (int i = 0; i < 22; i++) lv[i] = Arc(a.Lat, a.Lon, b.Lat, b.Lon, i / 21f, 0.12f, out line[i]);
                        using (Pen route = new Pen(Color.FromArgb(mine ? 190 : 90, Pal.Blue), mine ? 2.2f : 1.2f))
                        {
                            route.DashStyle = DashStyle.Dot;
                            for (int i = 0; i + 1 < 22; i++) if (lv[i] && lv[i + 1]) gx.DrawLine(route, line[i], line[i + 1]);
                        }
                        vis = Arc(a.Lat, a.Lon, b.Lat, b.Lon, t, 0.12f, out p);
                    }
                    else vis = Pt(W.Cities[u.City].Lat, W.Cities[u.City].Lon, out p);
                    if (!vis) continue;
                    float d = (u.Flying || mine ? 5.5f : 3.6f) * ms;
                    PointF[] dia = { new PointF(p.X, p.Y - d), new PointF(p.X + d, p.Y), new PointF(p.X, p.Y + d), new PointF(p.X - d, p.Y) };
                    gx.FillPolygon(ab, dia); gx.DrawPolygon(ae, dia);
                    if (u.Flying || mine) gx.DrawString("ASSET " + u.Id + (u.Arrived ? "  ON SITE" : u.Flying ? "  ETA " + g.EtaOf(u) : ""), look.Tiny, at, p.X + d + 3f, p.Y - 7f);
                    else if (gz > 2f) gx.DrawString("ASSET " + u.Id, look.Tiny, at, p.X + d + 3f, p.Y - 7f);
                }
        }

        void DrawIncident(Graphics gx, WIncident inc, double t, float ms)
        {
            PointF c0;
            if (!Pt(W.Cities[inc.City].Lat, W.Cities[inc.City].Lon, out c0)) return;
            double el = (DateTime.UtcNow - inc.StageStart).TotalSeconds;
            float sc = Math.Max(1f, ms);
            if (inc.Stage == 0)
            {
                for (int k = 0; k < 3; k++)
                {
                    float fr = (float)((el * 50.0 + k * 30.0) % 90.0), r = fr * sc;
                    using (Pen p = new Pen(Color.FromArgb((int)(180 * (1.0 - fr / 90.0)), Pal.Red), 2f)) gx.DrawEllipse(p, c0.X - r, c0.Y - r, r * 2f, r * 2f);
                }
            }
            else if (inc.Stage == 1 || inc.Stage == 2)
            {
                float a = 22f * sc;
                using (Pen p = new Pen(Color.FromArgb(200, Pal.Amber), 2f))
                {
                    gx.DrawArc(p, c0.X - a, c0.Y - a, a * 2f, a * 2f, (float)(t * 120 % 360), 90f);
                    gx.DrawArc(p, c0.X - a, c0.Y - a, a * 2f, a * 2f, (float)(t * 120 % 360) + 180f, 90f);
                }
            }
            else if (inc.Stage == 3)
            {
                float r = (40f - 30f * inc.Pct) * sc;
                using (Pen p = new Pen(Color.FromArgb(210, Pal.Blue), 2f)) { gx.DrawEllipse(p, c0.X - r, c0.Y - r, r * 2f, r * 2f); gx.DrawEllipse(p, c0.X - r * 0.6f, c0.Y - r * 0.6f, r * 1.2f, r * 1.2f); }
            }
            else if (inc.Stage == 4)
            {
                float r = (float)(el * 30.0) * sc;
                using (Pen p = new Pen(Color.FromArgb((int)Math.Max(0, 220 - el * 50), Pal.Green), 2f)) gx.DrawEllipse(p, c0.X - r, c0.Y - r, r * 2f, r * 2f);
            }
            if (inc.Stage < 4) Brackets(gx, inc.Stage == 3 ? Pal.Blue : Pal.Red, c0.X, c0.Y, (10f + (float)(2.0 * Math.Sin(t * 5))) * sc);
        }

        static Color StageColor(int stage) { return stage == 0 ? Pal.Red : stage == 1 ? Pal.Amber : stage < 4 ? Pal.Blue : Pal.Green; }
        static string Clip(string s, int n) { return s.Length <= n ? s : s.Substring(0, n - 1) + "."; }

        void DrawCard(Graphics gx, WIncident inc, RectangleF r)
        {
            Color sc = StageColor(inc.Stage);
            string status = inc.Stage == 2 ? "ASSETS EN ROUTE   FIRST ON SCENE IN " + g.FirstEta()
                          : inc.Stage == 3 ? Globe.StageText[3] + " " + (int)(inc.Pct * 100) + "%"
                          : Globe.StageText[inc.Stage] + (inc.Stage == 4 && inc.Remote ? " REMOTELY" : "");
            double el = (DateTime.UtcNow - inc.StageStart).TotalSeconds;
            float overall;
            if (inc.Stage == 0) overall = (float)(0.15 * Math.Min(1.0, el / Globe.StageSecs[0]));
            else if (inc.Stage == 1) overall = 0.15f + (float)(0.15 * Math.Min(1.0, el / Globe.StageSecs[1]));
            else if (inc.Stage == 2) { double s = g.FirstEtaSecs(); overall = 0.3f + 0.3f * (s == double.MaxValue ? 0f : (float)Math.Max(0.0, 1.0 - s / 200.0)); }
            else if (inc.Stage == 3) overall = 0.6f + 0.35f * inc.Pct;
            else overall = 1f;
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(205, 0, 0, 0))) gx.FillRectangle(bg, r);
            using (Pen edge = new Pen(Color.FromArgb(220, sc), 1.5f)) gx.DrawRectangle(edge, r.X, r.Y, r.Width, r.Height);
            using (SolidBrush head = new SolidBrush(Pal.Red)) gx.DrawString("THREAT " + inc.Label, look.Tiny, head, r.X + 10f, r.Y + 7f);
            using (SolidBrush pri = new SolidBrush(Color.FromArgb(220, Pal.Red)))
            {
                SizeF ps = gx.MeasureString("PRIORITY HIGH", look.Tiny);
                gx.DrawString("PRIORITY HIGH", look.Tiny, pri, r.Right - ps.Width - 10f, r.Y + 7f);
            }
            using (SolidBrush b = new SolidBrush(Pal.Pale))
            {
                gx.DrawString(Clip(inc.Kind, 58), look.Tiny, b, r.X + 10f, r.Y + 25f);
                gx.DrawString(inc.Place, look.Tiny, b, r.X + 10f, r.Y + 41f);
                gx.DrawString("CONFIDENCE " + inc.Conf.ToString("0.0", CultureInfo.InvariantCulture) + "%", look.Tiny, b, r.X + 10f, r.Y + 57f);
            }
            using (SolidBrush st = new SolidBrush(sc))
            {
                gx.DrawString(status, look.Tiny, st, r.X + 10f, r.Y + 74f);
                if (inc.Stage == 2 && inc.AttemptNo < inc.Attempts.Count && inc.Attempts[inc.AttemptNo].State == 1)
                {
                    Attempt at = inc.Attempts[inc.AttemptNo];
                    int pct = (int)Math.Min(99.0, (DateTime.UtcNow - at.Start).TotalSeconds / at.Secs * 100.0);
                    using (SolidBrush ab = new SolidBrush(Pal.Amber)) gx.DrawString(Clip("TRYING: " + at.Text, 52) + "  " + pct + "%", look.Tiny, ab, r.X + 10f, r.Y + 92f);
                }
                if (inc.AttemptNo > 0)
                {
                    Attempt lp = inc.Attempts[inc.AttemptNo - 1];
                    using (SolidBrush mb = new SolidBrush(lp.State == 3 ? Pal.Green : Pal.Muted)) gx.DrawString(Clip((lp.State == 3 ? "WORKED: " : "NO EFFECT: ") + lp.Text, 58), look.Tiny, mb, r.X + 10f, r.Y + 108f);
                }
                gx.FillRectangle(st, r.X + 10f, r.Bottom - 14f, (r.Width - 20f) * Math.Max(0.02f, Math.Min(1f, overall)), 5f);
            }
            using (Pen track = new Pen(Color.FromArgb(120, sc), 1f)) gx.DrawRectangle(track, r.X + 10f, r.Bottom - 14f, r.Width - 20f, 5f);
        }

        void DrawSearch(Graphics gx)
        {
            WSearch op = g.Search;
            if (op == null || g.Cur != null) return;
            float bw = 520f, bx = 660f, by = 36f;
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(190, 0, 0, 0))) gx.FillRectangle(bg, bx, by, bw, 74f);
            using (Pen edge = new Pen(Color.FromArgb(170, 120, 230, 255), 1f)) gx.DrawRectangle(edge, bx, by, bw, 74f);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(150, 235, 255)))
            {
                gx.DrawString("LOCATING  " + op.Mark.Label, look.Mid, b, bx + 14f, by + 8f);
                gx.DrawString("SCANNING CAMERAS WORLDWIDE  " + Math.Min(op.Step, op.Order.Count) + " / " + op.Order.Count, look.Tiny, b, bx + 14f, by + 38f);
                gx.FillRectangle(b, bx + 14f, by + 58f, (bw - 28f) * Math.Min(1f, (float)op.Step / Math.Max(1, op.Order.Count)), 5f);
            }
        }

        void DrawStatus(Graphics gx)
        {
            CultureInfo ci = CultureInfo.InvariantCulture;
            int active = g.Cur != null ? 1 : 0, deployed = g.Cur != null ? g.Cur.Agents.Count : 0;
            string[] l = {
                "THE MACHINE  //  ACTIVE  //  WORLDWIDE",
                "SUBJECTS ANALYZED " + g.Analyzed.ToString("N0", ci),
                "DEVICES " + g.Devices.ToString("N0", ci),
                "THREATS ACTIVE " + active + "    ASSETS DEPLOYED " + deployed + " OF " + g.Units.Count,
                "NUMBERS TODAY " + g.NumbersToday.ToString("N0", ci) + "    RESOLVED " + g.Resolved
            };
            float bw = 0f;
            foreach (string s in l) bw = Math.Max(bw, gx.MeasureString(s, look.Tiny).Width);
            bw += 24f;
            float bh = 20f + l.Length * 17f;
            float x = Wd - bw - 36f, y = Ht - bh - 36f;
            using (SolidBrush strip = new SolidBrush(Color.FromArgb(190, 0, 0, 0))) gx.FillRectangle(strip, x, y, bw, bh);
            using (Pen edge = new Pen(Color.FromArgb(150, Pal.Pale), 1f)) gx.DrawRectangle(edge, x, y, bw, bh);
            Color[] cols = { Pal.Pale, Pal.Pale, Pal.Green, active > 0 ? Pal.Red : Pal.Blue, Pal.Yellow };
            for (int i = 0; i < l.Length; i++)
                using (SolidBrush b = new SolidBrush(cols[i])) gx.DrawString(l[i], look.Tiny, b, x + 12f, y + 8f + i * 17f);
        }

        // ------------------------------------------------------------------ the live cameras

        void DrawCams(Graphics gx)
        {
            gx.Clear(Color.FromArgb(5, 8, 11));
            DateTime utc = DateTime.UtcNow;
            double nowS = (utc - Globe.T0).TotalSeconds;
            WIncident inc = g.Cur;
            int city = inc != null ? inc.City : foundCity;
            string cn = g.Name(city);
            Color subjectColor = inc != null ? Pal.Red : Pal.Yellow;
            string subjectLabel = inc != null ? "THREAT  " + inc.Label : (foundMark != null ? foundMark.Label : "SUBJECT");

            for (int i = 0; i < feeds.Count; i++)
            {
                Rectangle r = i == 0 ? MainRect() : SmallRect(i - 1);
                CamView v = feeds[i];
                v.Draw(gx, r, i == 0, subjectColor, i == 0 ? subjectLabel : "SUBJECT", look, nowS);
                gx.SmoothingMode = SmoothingMode.AntiAlias;
                using (Pen frame = new Pen(Color.FromArgb(i == 0 ? 160 : 90, 120, 200, 230), 1.5f)) gx.DrawRectangle(frame, r.X, r.Y, r.Width, r.Height);
                using (SolidBrush strip = new SolidBrush(Color.FromArgb(170, 0, 0, 0))) gx.FillRectangle(strip, r.X, r.Y, r.Width, i == 0 ? 26 : 22);
                using (SolidBrush t = new SolidBrush(Pal.Pale))
                {
                    gx.DrawString("CAM " + v.Id.ToString("0000") + "  //  " + v.Place + "  //  " + cn, look.Tiny, t, r.X + 8f, r.Y + (i == 0 ? 6f : 4f));
                    if (i == 0 || (utc.Ticks / 6000000) % 2 == 0) using (SolidBrush red = new SolidBrush(Pal.Red)) gx.FillEllipse(red, r.Right - 26f, r.Y + (i == 0 ? 7f : 5f), 10f, 10f);
                    if (i == 0) gx.DrawString(DateTime.Now.ToString("HH:mm:ss"), look.Tiny, t, r.Right - 110f, r.Y + 6f);
                }
                int faces = 0, rel = 0;
                foreach (Person p in v.People) if (p.X > 0 && p.X < 1 && p.Reveal > 0) { faces++; if (p.Kind > 0) rel++; }
                using (SolidBrush strip = new SolidBrush(Color.FromArgb(150, 0, 0, 0))) gx.FillRectangle(strip, r.X, r.Bottom - 22, r.Width, 22);
                using (SolidBrush t = new SolidBrush(Pal.Green))
                    gx.DrawString("FACES " + faces + "   RELEVANT " + rel + "   IRRELEVANT " + (faces - rel) + (v.Subject != null ? "   FOLLOWING 1" : ""), look.Tiny, t, r.X + 8f, r.Bottom - 18f);
            }

            Rectangle m = MainRect();
            string banner = inc != null
                ? (inc.Stage <= 1 ? "THREAT LOCATED IN " + cn + ". FOLLOWING " + inc.Label : inc.Stage == 2 ? "ASSETS EN ROUTE. FIRST ON SCENE IN " + g.FirstEta() : inc.Stage == 3 ? "ASSETS ON SITE. NEUTRALIZING " + inc.Label : Globe.StageText[inc.Stage] + " " + inc.Label)
                : "SUBJECT " + (foundMark != null ? foundMark.Id.ToString() : "") + " LOCATED IN " + cn + ". FOLLOWING";
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(185, 0, 0, 0))) gx.FillRectangle(bg, m.X + 12, m.Y + 34, m.Width - 24, 30);
            using (SolidBrush b = new SolidBrush(subjectColor)) gx.DrawString(banner, look.Mid, b, m.X + 22, m.Y + 37);

            f.DrawLockBox(gx);
            if (inc != null) DrawCard(gx, inc, new RectangleF(36f, 270f, 580f, 150f));
            else if (foundMark != null)
            {
                RectangleF r = new RectangleF(36f, 270f, 580f, 110f);
                using (SolidBrush bg = new SolidBrush(Color.FromArgb(205, 0, 0, 0))) gx.FillRectangle(bg, r);
                using (Pen edge = new Pen(Color.FromArgb(200, Pal.Yellow), 1.5f)) gx.DrawRectangle(edge, r.X, r.Y, r.Width, r.Height);
                using (SolidBrush b = new SolidBrush(Pal.Yellow))
                {
                    gx.DrawString("RELEVANT  " + foundMark.Label, look.Tiny, b, r.X + 10f, r.Y + 8f);
                    gx.DrawString(foundMark.Number + "   " + foundMark.Role, look.Tiny, b, r.X + 10f, r.Y + 28f);
                    gx.DrawString("LAST SEEN  " + Clip(foundMark.Where, 52), look.Tiny, b, r.X + 10f, r.Y + 48f);
                    gx.DrawString("SCORE " + foundMark.Score + "%   FOLLOWING ON CAMERA", look.Tiny, b, r.X + 10f, r.Y + 68f);
                }
            }
            f.DrawFeed(gx, g.Feed, "THE MACHINE  //  SURVEILLANCE FEED", 36, Ht - 36 - (10 * 19 + 50), 580, 10);
            f.DrawHud(gx);
        }
    }
}
