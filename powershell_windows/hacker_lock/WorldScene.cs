// Display 1: God's Eye. A globe turns slowly, lit by the people on it (8.2 billion). Then the search for one person
// follows their data trail from place to place (a phone, a card, a border, a boarding pass, a hotel), each record tied
// to the one before by a route that could really be travelled, until it is found. The globe turns to them and zooms in until
// it is almost flat, then the flat map takes over in a short cross fade and the camera keeps zooming down
// through the world map, the region and the city to the street (SatScene). It follows them for a while
// while their phone is broken into, then goes back up the same way and the globe turns on.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;

namespace HackerLock
{
    class WorldScene : Scene
    {
        readonly SaverForm f;
        readonly Globe g;
        Watch w { get { return g.Local; } }
        readonly WorldData W;
        readonly Look look;
        SatScene sat;
        readonly int Wd, Ht;
        readonly GlobeRender gr;
        readonly float cx, cy, R;
        const float ZMax = 3.0f;           // how far the globe is zoomed when the flat map takes over

        double spin;
        float gz = 1f, gzWant = 1f;
        double focLat, focLon;
        bool focusOn;
        int mode;                           // 0 the globe, 1 the flat map fades in, 2 the flat map, 3 it fades out
        int phase;                          // on the globe: 0 turning, 1 choosing, 2 zooming in, 3 coming back out
        DateTime phaseStart = DateTime.UtcNow, modeStart = DateTime.UtcNow, last = DateTime.UtcNow;
        PointF pivot;
        readonly Random rnd = new Random(Guid.NewGuid().GetHashCode());

        // the choosing
        readonly List<double[]> candPos = new List<double[]>();     // lat, lon
        readonly List<string> candName = new List<string>();
        readonly List<float> candZoom = new List<float>();
        readonly List<string> candLink = new List<string>();       // how the target got from the previous place to this one
        readonly List<string> evWhen = new List<string>(), evWhat = new List<string>(), evWhere = new List<string>();   // the records of the trail
        TargetPanel panel;
        readonly List<int> deck = new List<int>();                  // the cities not visited yet in this round
        double TurnSecs = 7.0, PerCity = 4.5;
        int subjKind, nextCity = -1;
        string subjName = "";

        Bitmap fb;                           // the flat map drawn on its own, to fade it over the globe
        Graphics fg;

        public WorldScene(SaverForm form)
        {
            f = form; g = form.Globe; W = g.W; look = form.Look; Wd = form.W; Ht = form.H;
            R = Math.Min(Ht * 0.40f, Wd * 0.25f);
            cx = Wd / 2f; cy = Ht / 2f + 10f;
            gr = new GlobeRender(W, (int)R, 24f);
            spin = 0.4;
            pivot = new PointF(cx, cy);
            phaseStart = DateTime.UtcNow.AddSeconds(-3);   // the first one is picked after a few seconds
        }

        // ------------------------------------------------------------------ what happens when

        static double Wrap(double a) { while (a > Math.PI) a -= 2 * Math.PI; while (a < -Math.PI) a += 2 * Math.PI; return a; }

        float Ppm0 { get { return ZMax * R / (float)Merc.R; } }   // pixels a metre at the middle of the globe when it is zoomed all the way

        public override void Step()
        {
            DateTime now = DateTime.UtcNow;
            float dt = (float)Math.Min(0.1, (now - last).TotalSeconds);
            last = now;

            if (sat != null) sat.Step();

            if (mode == 1)
            {
                // the flat map fades in over the globe, both at the same scale and standing still
                if ((now - modeStart).TotalSeconds >= 1.0) { mode = 2; sat.StartDescent(); }
                return;
            }
            if (mode == 2)
            {
                if (sat.Done)
                {
                    // back at the globe's scale: the flat map fades out
                    mode = 3; modeStart = now;
                    focLat = sat.CurLat; focLon = sat.CurLon;
                    spin = focLon * Math.PI / 180.0;
                }
                return;
            }
            if (mode == 3)
            {
                if ((now - modeStart).TotalSeconds >= 1.0)
                {
                    sat.Dispose(); sat = null;
                    mode = 0; phase = 3; phaseStart = now; gz = ZMax; gzWant = 1f;
                    g.Board.Clear();
                }
                return;
            }

            double el = (now - phaseStart).TotalSeconds;
            if (phase == 0)
            {
                focusOn = false; gzWant = 1f;
                if (el > TurnSecs) StartChoosing(now);
            }
            else if (phase == 1)
            {
                // the Machine looks at places one after another, some close and some from afar, and settles on one
                int k = Math.Min(candPos.Count - 1, (int)(el / PerCity));
                focLat = candPos[k][0]; focLon = candPos[k][1]; focusOn = true; gzWant = candZoom[k];
                if (el > candPos.Count * PerCity) { phase = 2; phaseStart = now; gzWant = ZMax; }
            }
            else if (phase == 2)
            {
                focLat = candPos[candPos.Count - 1][0]; focLon = candPos[candPos.Count - 1][1]; focusOn = true; gzWant = ZMax;
                // the map pictures for the whole zoom are painted while the globe zooms in
                if (sat == null)
                {
                    if (g.LoadDone || !g.Loading)
                    {
                        if (g.Loading && !g.Commit()) { phase = 0; phaseStart = now; }
                        else MakeSat(now);
                    }
                }
                if (sat != null && sat.Phase >= 1 && gz > ZMax * 0.97f)
                {
                    mode = 1; modeStart = now; gz = ZMax;
                }
            }
            else
            {
                // coming back out after the flat map has gone
                gzWant = 1f;
                if (gz < 1.12f) { phase = 0; phaseStart = now; TurnSecs = 3.0 + rnd.NextDouble() * 9.0; focusOn = false; }
            }

            // the globe turns slowly by itself, or turns to face the place; the zoom eases in and out
            if (focusOn)
            {
                double diff = Wrap(focLon * Math.PI / 180.0 - spin);
                spin += diff * Math.Min(1.0, dt * (phase == 1 ? 1.1 : 1.5));
            }
            else spin += dt * 0.04;
            gz = (float)Math.Exp(Math.Log(gz) + (Math.Log(gzWant) - Math.Log(gz)) * Math.Min(1.0, dt * (phase == 1 ? 0.9 : phase == 2 ? 1.1 : 1.2)));
        }

        void MakeSat(DateTime now)
        {
            sat = new SatScene(f, g, w, subjKind, Ppm0);
            // the globe turns to exactly where the camera will come down
            candPos[candPos.Count - 1][0] = sat.SubjectLat; candPos[candPos.Count - 1][1] = sat.SubjectLon;
        }

        // the next city: the big cities are visited once each in a shuffled order before any comes round again, and never the same one twice in a row
        int NextCity()
        {
            if (deck.Count == 0)
            {
                for (int i = 0; i < Math.Min(500, W.Cities.Count); i++) if (i != g.CurrentCity) deck.Add(i);
                for (int i = deck.Count - 1; i > 0; i--) { int j = rnd.Next(i + 1); int t = deck[i]; deck[i] = deck[j]; deck[j] = t; }
            }
            int c = deck[deck.Count - 1];
            deck.RemoveAt(deck.Count - 1);
            return c;
        }

        // a place the Machine could have got to from this one: mostly a near neighbour or another big city in the
        // same country, sometimes a far hub (a flight, a wire, a server)
        int LinkedCity(int from, List<int> used)
        {
            WCity a = W.Cities[from];
            int best = -1; double bestW = -1;
            int pool = Math.Min(W.Cities.Count, 600);
            for (int tries = 0; tries < 40; tries++)
            {
                int c = rnd.Next(pool);
                if (used.Contains(c)) continue;
                WCity b = W.Cities[c];
                double km = Globe.Km(a, b);
                if (km < 60) continue;
                double wgt = 1.0 / (1.0 + km / 900.0);                      // near is likelier
                if (b.Country == a.Country) wgt *= 2.5;
                if (b.Capital) wgt *= 1.6;
                wgt *= 0.4 + rnd.NextDouble();
                if (wgt > bestW) { bestW = wgt; best = c; }
            }
            if (best < 0) best = (from + 1 + rnd.Next(pool - 1)) % pool;
            return best;
        }

        static readonly string[][] Records = {
            new string[] { "PHONE REGISTERED ON CELL TOWER", "MOBILE NETWORK" }, new string[] { "CARD PAYMENT", "BANK" },
            new string[] { "PASSPORT CONTROL", "BORDER AUTHORITY" }, new string[] { "BOARDING PASS SCANNED", "AIRLINE" },
            new string[] { "HOTEL CHECK-IN", "BOOKING SYSTEM" }, new string[] { "CASH WITHDRAWAL", "BANK" },
            new string[] { "TICKET GATE", "RAIL OPERATOR" }, new string[] { "WIFI LOGIN", "NETWORK" },
            new string[] { "RIDE BOOKED", "APP" }, new string[] { "SIM CARD ACTIVATED", "MOBILE NETWORK" }
        };

        // how the target could have got from one record to the next: a distance and a way that fits the time between them
        static string Mode(double km) { return km < 120 ? "BY CAR" : km < 900 ? "BY TRAIN" : "BY FLIGHT"; }
        static double Hours(double km) { return km < 120 ? km / 70.0 + 0.2 : km < 900 ? km / 130.0 + 0.5 : km / 760.0 + 2.5; }

        string LinkText(int from, int to)
        {
            double km = Globe.Km(W.Cities[from], W.Cities[to]), h = Hours(km);
            return ((long)km).ToString("N0", CultureInfo.InvariantCulture) + " KM  " + Mode(km) + "  " + (int)h + " H " + ((int)((h - (int)h) * 60.0)).ToString("00", CultureInfo.InvariantCulture) + " MIN  //  ROUTE POSSIBLE";
        }

        void StartChoosing(DateTime now)
        {
            phase = 1; phaseStart = now;
            g.Board.Clear();
            candPos.Clear(); candName.Clear(); candZoom.Clear(); candLink.Clear(); evWhen.Clear(); evWhat.Clear(); evWhere.Clear();
            // who: someone on foot or someone in a car
            subjKind = rnd.Next(2);
            string forceKind = Environment.GetEnvironmentVariable("HL_KIND");   // test only
            if (forceKind != null) subjKind = int.Parse(forceKind, CultureInfo.InvariantCulture);
            nextCity = NextCity();
            string forced = Environment.GetEnvironmentVariable("HL_CITY");   // test only: a city's name or number
            if (forced != null)
            {
                int num;
                if (int.TryParse(forced, NumberStyles.Integer, CultureInfo.InvariantCulture, out num)) nextCity = Math.Max(0, Math.Min(W.Cities.Count - 1, num));
                else for (int i = 0; i < W.Cities.Count; i++) if (string.Equals(W.Cities[i].Name, forced, StringComparison.OrdinalIgnoreCase)) nextCity = i;
            }
            // the scans are a trail: every place is tied to the one before it (a call, a transfer, a flight, a shared
            // device) and the trail ends at the subject. It is built backwards from the subject's city.
            int looks = 4 + rnd.Next(2);
            PerCity = 6.0 + rnd.NextDouble() * 1.2;      // long enough to see the link run and read it
            List<int> chain = new List<int>();
            chain.Add(nextCity);
            for (int i = 0; i < looks; i++) chain.Insert(0, LinkedCity(chain[0], chain));
            for (int i = 0; i < chain.Count - 1; i++)
            {
                int ci = chain[i];
                candPos.Add(new double[] { W.Cities[ci].Lat, W.Cities[ci].Lon }); candName.Add(g.Name(ci));
                // some places are looked at close up, some from afar
                candZoom.Add(rnd.Next(100) < 55 ? 1.6f + (float)rnd.NextDouble() * 1.4f : 1f);
                candLink.Add(i == 0 ? "" : LinkText(chain[i - 1], ci));
            }
            candLink.Add(LinkText(chain[chain.Count - 2], nextCity));
            // the record found at each place, and when it was made: the last one is now, the others earlier by the time the way takes
            DateTime when = DateTime.Now;
            string[] ws = new string[chain.Count];
            for (int i = chain.Count - 1; i >= 0; i--)
            {
                ws[i] = i == chain.Count - 1 ? "NOW      " : when.ToString("dd MMM HH:mm", CultureInfo.InvariantCulture).ToUpperInvariant();
                if (i > 0) when = when.AddHours(-(Hours(Globe.Km(W.Cities[chain[i - 1]], W.Cities[chain[i]])) + 1.0 + rnd.NextDouble() * 12.0));
            }
            int lastKind = -1;
            for (int i = 0; i < chain.Count; i++)
            {
                int k;
                do { k = rnd.Next(Records.Length); } while (k == lastKind);
                lastKind = k;
                evWhen.Add(ws[i]); evWhat.Add(Records[k][0]); evWhere.Add(g.Name(chain[i]) + "  //  " + Records[k][1]);
            }
            if (panel == null) panel = new TargetPanel(look, Wd, Ht);
            g.BeginLoad(nextCity);
            WCity wc = W.Cities[nextCity];
            candPos.Add(new double[] { wc.Lat, wc.Lon }); candName.Add(g.Name(nextCity));
            candZoom.Add(1f);
            subjName = candName[candName.Count - 1];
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

        public override void Draw(Graphics gx)
        {
            gx.CompositingMode = CompositingMode.SourceOver;
            if (mode == 2) { sat.Draw(gx); return; }
            DrawGlobe(gx);
            if (mode == 1 || mode == 3)
            {
                // the flat map over the globe, fading in (or out)
                double a = Math.Min(1.0, (DateTime.UtcNow - modeStart).TotalSeconds / 1.0);
                float alpha = (float)Smooth((float)(mode == 1 ? a : 1.0 - a));
                if (fb == null) { fb = new Bitmap(Wd, Ht, PixelFormat.Format32bppPArgb); fg = Graphics.FromImage(fb); fg.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit; }
                sat.Draw(fg);
                ColorMatrix cm = new ColorMatrix();
                cm.Matrix33 = Math.Max(0f, Math.Min(1f, alpha));
                using (ImageAttributes ia = new ImageAttributes())
                {
                    ia.SetColorMatrix(cm, ColorMatrixFlag.Default, ColorAdjustType.Bitmap);
                    GraphicsState st = gx.Save();
                    gx.InterpolationMode = InterpolationMode.NearestNeighbor; gx.PixelOffsetMode = PixelOffsetMode.HighSpeed; gx.SmoothingMode = SmoothingMode.None;
                    gx.DrawImage(fb, new Rectangle(0, 0, Wd, Ht), 0, 0, Wd, Ht, GraphicsUnit.Pixel, ia);
                    gx.Restore(st);
                }
            }
        }

        void DrawGlobe(Graphics gx)
        {
            gx.Clear(Color.Black);
            // the globe zooms about the place it is facing
            if (focusOn && (phase >= 2 || mode != 0 || (phase == 1 && gz > 1.02f)))
            {
                float vx, vy, vz;
                gr.Project(focLat, focLon, spin, out vx, out vy, out vz);
                pivot = new PointF(cx + vx * R, cy - vy * R);
            }
            else if (!(phase == 3 && gz > 1.02f)) pivot = new PointF(cx, cy);
            gr.Render(spin);
            PointF gc = Zoom(new PointF(cx, cy));
            float gR = R * gz;
            gx.SmoothingMode = SmoothingMode.AntiAlias;
            using (Pen halo = new Pen(Color.FromArgb(60, 90, 170, 255), 6f)) gx.DrawEllipse(halo, gc.X - gR - 3f, gc.Y - gR - 3f, gR * 2f + 6f, gR * 2f + 6f);
            GraphicsState st = gx.Save();
            gx.SmoothingMode = SmoothingMode.None; gx.CompositingMode = CompositingMode.SourceCopy; gx.CompositingQuality = CompositingQuality.HighSpeed;
            gx.InterpolationMode = gz > 1.02f ? InterpolationMode.Bilinear : InterpolationMode.NearestNeighbor; gx.PixelOffsetMode = PixelOffsetMode.HighSpeed;
            gx.TranslateTransform(gc.X, gc.Y);
            gx.ScaleTransform(gz, gz);
            gx.DrawImage(gr.Image, new Rectangle(-(int)R, -(int)R, gr.D, gr.D));
            gx.Restore(st);
            gx.CompositingMode = CompositingMode.SourceOver;
            gx.SmoothingMode = SmoothingMode.AntiAlias;

            double nowS = (DateTime.UtcNow - Globe.T0).TotalSeconds;
            float ms = Math.Min(1.8f, 0.9f + 0.15f * gz);

            // devices pinging all over the world
            foreach (float[] pl in g.Pulses)
            {
                double age = nowS - pl[2], life = 2.2;
                if (age < 0 || age > life) continue;
                PointF p;
                if (!Pt(Merc.Lat(pl[1]), Merc.Lon(pl[0]), out p)) continue;
                float fade = (float)(1.0 - age / life);
                float r = (float)(3 + age * 9) * ms;
                using (Pen pen = new Pen(Color.FromArgb((int)(170 * fade), 110, 240, 215), 1.1f)) gx.DrawEllipse(pen, p.X - r, p.Y - r, r * 2f, r * 2f);
            }

            g.Overlay.Ppm = gz * R / (float)Merc.R;
            g.Overlay.Draw(gx, Pt, gz * R / (float)Merc.R, look, true);
            if (phase == 1 && mode == 0) DrawChoosing(gx, ms);
            else if (phase == 2 || mode != 0) DrawLock(gx, ms);

            g.Overlay.DrawLog(gx, Wd - 510f, 190f, 474f, look);
            f.DrawLockBox(gx);
            if (phase == 1 && mode == 0 && panel != null)
            {
                double pel = (DateTime.UtcNow - phaseStart).TotalSeconds;
                int pk = Math.Min(candPos.Count - 1, (int)(pel / PerCity));
                float part = (float)Math.Min(1.0, (pel / PerCity - pk) * 2.0);
                float conf = 0.31f + 0.684f * ((pk + part) / Math.Max(1, candPos.Count));
                bool done = pk == candPos.Count - 1 && part > 0.5f;
                if (done) conf = 0.994f;
                panel.Draw(gx, pel, pk + 1, part, evWhen.ToArray(), evWhat.ToArray(), evWhere.ToArray(), conf, done, done ? candName[pk] : "UNKNOWN");
            }
            else f.DrawFeed(gx, g.Feed, "THE MACHINE  //  SURVEILLANCE FEED", 36, Ht - 36 - (10 * 19 + 50), 760, 10);
            DrawPopulation(gx);
            DrawStatus(gx);
            f.DrawHud(gx);
            if (gz > 1.8f) DrawViewfinder(gx);
            if (phase == 0 && mode == 0)
                using (SolidBrush b = new SolidBrush(Pal.Green)) gx.DrawString("GOD'S EYE  //  ALL PHONES, ALL CARDS, ALL BORDERS, ALL SATELLITES  //  WAITING FOR A NAME", look.Tiny, b, Wd / 2f - 290f, 150f);
        }

        static void Brackets(Graphics gx, Color col, float x, float y, float h)
        {
            float k = Math.Max(3f, h * 0.45f);
            using (Pen p = new Pen(col, 1.8f))
            {
                gx.DrawLines(p, new[] { new PointF(x - h, y - h + k), new PointF(x - h, y - h), new PointF(x - h + k, y - h) });
                gx.DrawLines(p, new[] { new PointF(x + h - k, y - h), new PointF(x + h, y - h), new PointF(x + h, y - h + k) });
                gx.DrawLines(p, new[] { new PointF(x - h, y + h - k), new PointF(x - h, y + h), new PointF(x - h + k, y + h) });
                gx.DrawLines(p, new[] { new PointF(x + h - k, y + h), new PointF(x + h, y + h), new PointF(x + h, y + h - k) });
            }
        }

        // the Machine going through places one after another
        void DrawChoosing(Graphics gx, float ms)
        {
            double el = (DateTime.UtcNow - phaseStart).TotalSeconds;
            int k = Math.Min(candPos.Count - 1, (int)(el / PerCity));
            PointF p;
            bool vis = Pt(candPos[k][0], candPos[k][1], out p);
            bool lastOne = k == candPos.Count - 1;
            float t = (float)((el / PerCity) - k);
            DrawTrail(gx, k, t, ms);
            if (vis)
            {
                float h = (30f - 18f * Smooth(t * 2f)) * ms;
                Color col = lastOne ? Pal.Red : Pal.Yellow;
                Brackets(gx, col, p.X, p.Y, h);
                using (SolidBrush b = new SolidBrush(col))
                    gx.DrawString((lastOne ? "TARGET LOCATED  " : evWhat[k] + "  ") + candName[k], look.Tiny, b, p.X + h + 6f, p.Y - 7f);
            }
        }

        // the trail from place to place: each scan is tied to the one before it by a line with a packet running along it
        // and the reason for the link written on it
        void DrawTrail(Graphics gx, int k, float t, float ms)
        {
            Font small = look.Tiny;   // shared, never disposed here
            {
                for (int i = 1; i <= k; i++)
                {
                    double[] a = candPos[i - 1], b = candPos[i];
                    // the packet runs along the newest link during the first part of the scan, the older links are done
                    float run = i == k ? Smooth(Math.Min(1f, t * 2.2f)) : 1f;
                    const int N = 28;
                    PointF[] pts = new PointF[N + 1]; bool[] vis = new bool[N + 1];
                    for (int j = 0; j <= N; j++)
                    {
                        double[] q = WorldOverlay.Slerp(a[0], a[1], b[0], b[1], j / (double)N);
                        vis[j] = Pt(q[0], q[1], out pts[j]);
                        if (vis[j]) pts[j].Y -= (float)Math.Sin(Math.PI * j / N) * 20f * gz;
                    }
                    int upTo = (int)Math.Round(run * N);
                    int alpha = i == k ? 230 : 120;
                    using (Pen pen = new Pen(Color.FromArgb(alpha, Pal.Yellow), i == k ? 1.8f : 1.2f))
                        for (int j = 0; j + 1 <= upTo; j++) if (vis[j] && vis[j + 1]) gx.DrawLine(pen, pts[j], pts[j + 1]);
                    if (i == k && upTo > 0 && upTo <= N && vis[upTo])
                        using (SolidBrush hb = new SolidBrush(Color.FromArgb(255, 255, 255, 200))) gx.FillEllipse(hb, pts[upTo].X - 4f, pts[upTo].Y - 4f, 8f, 8f);
                    // what ties the two places together, at the middle of the line
                    if (i == k && run >= 0.55f && vis[N / 2])
                        using (SolidBrush lb = new SolidBrush(Color.FromArgb(235, 255, 235, 140)))
                        using (SolidBrush bg = new SolidBrush(Color.FromArgb(170, 0, 0, 0)))
                        {
                            string tx = "ROUTE  " + candLink[i];
                            SizeF sz = gx.MeasureString(tx, small);
                            gx.FillRectangle(bg, pts[N / 2].X - 4f, pts[N / 2].Y - 24f, sz.Width + 8f, sz.Height + 2f);
                            gx.DrawString(tx, small, lb, pts[N / 2].X, pts[N / 2].Y - 23f);
                        }
                }
                // the places already visited stay marked
                for (int i = 0; i < k; i++)
                {
                    PointF p;
                    if (!Pt(candPos[i][0], candPos[i][1], out p)) continue;
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(200, Pal.Yellow))) gx.FillEllipse(b, p.X - 3f, p.Y - 3f, 6f, 6f);
                }
            }
        }

        // the place the subject is, as the view zooms in
        void DrawLock(Graphics gx, float ms)
        {
            PointF p;
            if (!Pt(focLat, focLon, out p)) return;
            float h = (14f + 16f * (float)Math.Abs(Math.Sin(DateTime.UtcNow.Ticks * 4e-8))) * ms;
            Brackets(gx, Pal.Red, p.X, p.Y, h);
            using (SolidBrush b = new SolidBrush(Pal.Red)) gx.DrawString("SUBJECT  " + subjName, look.Tiny, b, p.X + h + 6f, p.Y - 7f);
            if (phase == 2 && mode == 0 && (sat == null || !sat.Ready))
                using (SolidBrush b = new SolidBrush(Pal.Green)) gx.DrawString("ACQUIRING IMAGERY...", look.Tiny, b, cx - 60f, Ht - 150f);
        }

        void DrawViewfinder(Graphics gx)
        {
            float zf = Smooth((gz - 1.8f) / 1.2f);
            float inset = 26f + (1f - zf) * 60f, len = 54f;
            using (Pen vf = new Pen(Color.FromArgb((int)(200 * zf), Pal.Pale), 2f))
            {
                gx.DrawLines(vf, new[] { new PointF(inset, inset + len), new PointF(inset, inset), new PointF(inset + len, inset) });
                gx.DrawLines(vf, new[] { new PointF(Wd - inset - len, inset), new PointF(Wd - inset, inset), new PointF(Wd - inset, inset + len) });
                gx.DrawLines(vf, new[] { new PointF(inset, Ht - inset - len), new PointF(inset, Ht - inset), new PointF(inset + len, Ht - inset) });
                gx.DrawLines(vf, new[] { new PointF(Wd - inset - len, Ht - inset), new PointF(Wd - inset, Ht - inset), new PointF(Wd - inset, Ht - inset - len) });
            }
        }

        // how many people there are, counting up
        void DrawPopulation(Graphics gx)
        {
            string n = g.Devices.ToString("N0", CultureInfo.InvariantCulture);
            SizeF sz = gx.MeasureString(n, look.Big);
            float x = Wd / 2f - sz.Width / 2f, y = 30f;
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(150, 0, 0, 0))) gx.FillRectangle(bg, x - 24f, y - 6f, sz.Width + 48f, sz.Height + 36f);
            using (SolidBrush b = new SolidBrush(Pal.Pale)) gx.DrawString(n, look.Big, b, x, y + 14f);
            using (SolidBrush b = new SolidBrush(Pal.Green)) gx.DrawString("PEOPLE ON EARTH  //  ALL OF THEM WATCHED", look.Tiny, b, Wd / 2f - 160f, y - 2f);
        }

        void DrawStatus(Graphics gx)
        {
            CultureInfo ci = CultureInfo.InvariantCulture;
            string[] l = {
                "THE MACHINE  //  ACTIVE  //  WORLDWIDE",
                "PEOPLE ANALYZED " + g.AnalyzedNow.ToString("N0", ci),
                "SATELLITES " + g.Overlay.Sats.Count + "   BASES " + g.Overlay.Bases.Count,
                "PEOPLE CLASSIFIED " + g.Board.Total,
                "RELEVANT " + g.Board.Counts[1] + "   VICTIMS " + g.Board.Counts[2] + "   PERPETRATORS " + g.Board.Counts[3]
            };
            float bw = 0f;
            foreach (string s in l) bw = Math.Max(bw, gx.MeasureString(s, look.Tiny).Width);
            bw += 24f;
            float bh = 20f + l.Length * 17f;
            float x = Wd - bw - 36f, y = Ht - bh - 36f;
            using (SolidBrush strip = new SolidBrush(Color.FromArgb(190, 0, 0, 0))) gx.FillRectangle(strip, x, y, bw, bh);
            using (Pen edge = new Pen(Color.FromArgb(150, Pal.Pale), 1f)) gx.DrawRectangle(edge, x, y, bw, bh);
            Color[] cols = { Pal.Pale, Pal.Pale, Pal.Blue, Pal.Yellow, Pal.Red };
            for (int i = 0; i < l.Length; i++)
                using (SolidBrush b = new SolidBrush(cols[i])) gx.DrawString(l[i], look.Tiny, b, x + 12f, y + 8f + i * 17f);
        }
    }
}
