// Display 1: the world and everyone on it. A globe turns slowly, lit by the people on it (8.2 billion). The
// Machine picks one person, the globe turns to their town and the view dives in to the real map, where you
// follow them: out of their house, to their car, across town, and into a building. Then the view pulls back
// out to the globe and it picks someone else. (A street map exists for the home town only.)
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
        Watch w { get { return g.Local; } }
        readonly WorldData W;
        readonly Look look;
        MapScene home;
        int targetIdx = -1, nextCat = -1;          // the place on the globe that has been picked, and its entry in the list of cities
        readonly int Wd, Ht;
        readonly GlobeRender gr;
        readonly float cx, cy, R;
        const float ZMax = 7f;

        double spin;
        float gz = 1f, gzWant = 1f;
        int focusCity = -1;
        int mode;                           // 0 the globe, 2 the map, following someone
        int phase;                          // on the globe: 0 turning, 1 choosing, 2 diving in
        DateTime phaseStart = DateTime.UtcNow, flashStart = DateTime.MinValue, last = DateTime.UtcNow, endedAt = DateTime.MinValue;
        readonly List<int> cand = new List<int>();
        PointF pivot;
        DateTime nextEngage = DateTime.MinValue;
        readonly Random rnd = new Random(Guid.NewGuid().GetHashCode());

        public WorldScene(SaverForm form)
        {
            f = form; g = form.Globe; W = g.W; look = form.Look; Wd = form.W; Ht = form.H;
            home = new MapScene(form, g.Local);
            targetIdx = g.HomeIdx;
            R = Math.Min(Ht * 0.40f, Wd * 0.25f);
            cx = Wd / 2f; cy = Ht / 2f + 10f;
            gr = new GlobeRender(W, (int)R, 24f);
            spin = 0.4;
            pivot = new PointF(cx, cy);
            phaseStart = DateTime.UtcNow.AddSeconds(-3);   // the first person is picked after a few seconds
        }

        // ------------------------------------------------------------------ what happens when

        static double Wrap(double a) { while (a > Math.PI) a -= 2 * Math.PI; while (a < -Math.PI) a += 2 * Math.PI; return a; }

        double TurnSecs = 7.0, PerCity = 0.95;   // how long the globe turns before choosing, and how long each town is looked at (different every time)
        readonly List<int> deck = new List<int>();   // the cities not visited yet in this round
        readonly List<float> candZoom = new List<float>();

        public override void Step()
        {
            DateTime now = DateTime.UtcNow;
            float dt = (float)Math.Min(0.1, (now - last).TotalSeconds);
            last = now;

            if (mode == 2)
            {
                home.Step();
                // the follow is over: stay while the map pulls back out, then back to the globe
                if (w.Sub == null)
                {
                    if (endedAt == DateTime.MinValue) endedAt = now;
                    if (home.IsWide || (now - endedAt).TotalSeconds > 4.0)
                    {
                        mode = 0; phase = 0; phaseStart = now; flashStart = now; gz = 2.5f; gzWant = 1f; focusCity = -1; endedAt = DateTime.MinValue; TurnSecs = 3.0 + rnd.NextDouble() * 9.0;
                    }
                }
                return;
            }

            if (w.Sub != null && w.Sub.Dispatched && now >= nextEngage) { nextEngage = now.AddSeconds(20); g.Engage(g.HomeIdx, 3, 40); }
            double el = (now - phaseStart).TotalSeconds;
            if (phase == 0)
            {
                focusCity = -1; gzWant = 1f;
                if (el > TurnSecs) StartChoosing(now);
            }
            else if (phase == 1)
            {
                // the Machine runs through the faces of people in one town after another, and settles on one
                int k = Math.Min(cand.Count - 1, (int)(el / PerCity));
                focusCity = cand[k]; gzWant = candZoom[k];
                if (el > cand.Count * PerCity) { phase = 2; phaseStart = now; focusCity = targetIdx; }
            }
            else
            {
                focusCity = targetIdx; gzWant = ZMax;
                if (gz > ZMax * 0.93f && (g.LoadDone || !g.Loading))
                {
                    // the streets of the town are ready: swap to them and start following someone
                    if (g.Loading)
                    {
                        if (g.Commit()) { if (home != null) home.Dispose(); home = new MapScene(f, g.Local); }
                    }
                    if (w.StartFollow()) { mode = 2; flashStart = now; endedAt = DateTime.MinValue; }
                    else { phase = 0; phaseStart = now; }
                }
            }

            // the globe turns slowly by itself, or turns to face a town; the zoom eases in and out
            if (focusCity >= 0)
            {
                double diff = Wrap(W.Cities[focusCity].Lon * Math.PI / 180.0 - spin);
                spin += diff * Math.Min(1.0, dt * (phase == 1 ? 3.5 : 1.5));
            }
            else spin += dt * 0.04;
            gz = (float)Math.Exp(Math.Log(gz) + (Math.Log(gzWant) - Math.Log(gz)) * Math.Min(1.0, dt * (phase == 1 ? 2.8 : 1.3)));
        }

        // the next city: every city is visited once before any comes round again, and never the same one twice in a row
        int NextCity()
        {
            if (deck.Count == 0)
            {
                for (int i = 0; i < g.Catalog.Count; i++) if (i != g.CurrentCat) deck.Add(i);
                for (int i = deck.Count - 1; i > 0; i--) { int j = rnd.Next(i + 1); int t = deck[i]; deck[i] = deck[j]; deck[j] = t; }
            }
            int c = deck[deck.Count - 1];
            deck.RemoveAt(deck.Count - 1);
            return c;
        }

        void StartChoosing(DateTime now)
        {
            phase = 1; phaseStart = now;
            cand.Clear(); candZoom.Clear();
            int looks = 3 + rnd.Next(6);
            PerCity = 0.7 + rnd.NextDouble() * 1.1;
            for (int i = 0; i < looks; i++)
            {
                cand.Add(g.PickCity());
                // some towns are looked at close up, some from afar
                candZoom.Add(rnd.Next(100) < 55 ? 1.8f + (float)rnd.NextDouble() * 2.2f : 1f);
            }
            // the town to follow someone in
            if (g.Catalog.Count > 1)
            {
                nextCat = NextCity();
                string forced = Environment.GetEnvironmentVariable("HL_CITY");   // test only
                if (forced != null) for (int i = 0; i < g.Catalog.Count; i++) if (g.Catalog[i].Slug == forced) nextCat = i;
                g.BeginLoad(nextCat);
                targetIdx = g.CatalogIdx[nextCat];
            }
            else targetIdx = g.HomeIdx;
            cand.Add(targetIdx); candZoom.Add(1f);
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
            if (mode == 2) { home.Draw(gx); DrawFlash(gx); return; }
            gx.CompositingMode = CompositingMode.SourceOver;
            DrawGlobe(gx);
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
            // the globe zooms about the town it is facing
            if (focusCity >= 0 && (phase == 2 || (phase == 1 && gz > 1.02f)))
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

            DrawUnits(gx, ms);
            if (phase == 1) DrawChoosing(gx, ms);
            else if (phase == 2) DrawLock(gx, ms);

            f.DrawLockBox(gx);
            f.DrawFeed(gx, g.Feed, "THE MACHINE  //  SURVEILLANCE FEED", 36, Ht - 36 - (10 * 19 + 50), 760, 10);
            DrawPopulation(gx);
            DrawStatus(gx);
            f.DrawHud(gx);
            if (gz > 2f) DrawViewfinder(gx);
        }

        // the assets, in every region of the world
        void DrawUnits(Graphics gx, float ms)
        {
            double t = (DateTime.UtcNow - Globe.T0).TotalSeconds;
            foreach (Unit u in g.Units)
            {
                PointF p;
                if (!Pt(Merc.Lat(u.Y), Merc.Lon(u.X), out p)) continue;
                float d = (u.Status == 2 ? 5.2f : 3.8f) * ms;
                PointF[] dia = { new PointF(p.X, p.Y - d), new PointF(p.X + d, p.Y), new PointF(p.X, p.Y + d), new PointF(p.X - d, p.Y) };
                Color col = u.Status == 2 ? Pal.Red : Pal.Blue;
                using (SolidBrush b = new SolidBrush(col)) gx.FillPolygon(b, dia);
                using (Pen e = new Pen(Color.FromArgb(220, 255, 255, 255), 1f)) gx.DrawPolygon(e, dia);
                if (u.Status == 2)
                {
                    float r = d + 4f + (float)((t * 12.0 + u.Id) % 14.0);
                    using (Pen rp = new Pen(Color.FromArgb(Math.Max(0, 200 - (int)(r * 9f)), Pal.Red), 1.4f)) gx.DrawEllipse(rp, p.X - r, p.Y - r, r * 2f, r * 2f);
                }
                if (gz > 2.2f) using (SolidBrush lb = new SolidBrush(Color.FromArgb(230, 170, 210, 255))) gx.DrawString("ASSET " + u.Id + (u.Status == 2 ? " ENGAGED" : u.Status == 1 ? " ON THE MOVE" : " STANDING BY"), look.Tiny, lb, p.X + d + 3f, p.Y - 7f);
            }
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

        // the Machine going through the faces in one town after another
        void DrawChoosing(Graphics gx, float ms)
        {
            double el = (DateTime.UtcNow - phaseStart).TotalSeconds;
            int k = Math.Min(cand.Count - 1, (int)(el / PerCity));
            WCity c = W.Cities[cand[k]];
            PointF p;
            bool vis = Pt(c.Lat, c.Lon, out p);
            bool lastOne = k == cand.Count - 1;
            float t = (float)((el / PerCity) - k);
            if (vis)
            {
                float h = (30f - 18f * Smooth(t * 2f)) * ms;
                Color col = lastOne ? Pal.Red : Pal.Yellow;
                Brackets(gx, col, p.X, p.Y, h);
                using (SolidBrush b = new SolidBrush(col))
                {
                    long faces = (long)(c.Pop * 1000.0 * (0.8 + rnd.NextDouble() * 0.4));
                    gx.DrawString((lastOne ? "SUBJECT LOCATED  " : "SCANNING FACES  ") + g.Name(cand[k]) + (lastOne ? "" : "  " + faces.ToString("N0", CultureInfo.InvariantCulture)), look.Tiny, b, p.X + h + 6f, p.Y - 7f);
                }
            }
            float bw = 520f, bx = Wd / 2f - bw / 2f, by = 160f;
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(190, 0, 0, 0))) gx.FillRectangle(bg, bx, by, bw, 62f);
            using (Pen edge = new Pen(Color.FromArgb(170, 120, 230, 255), 1f)) gx.DrawRectangle(edge, bx, by, bw, 62f);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(150, 235, 255)))
            {
                gx.DrawString(lastOne ? "SUBJECT SELECTED" : "SELECTING A SUBJECT FROM 8.2 BILLION", look.Tiny, b, bx + 14f, by + 8f);
                gx.DrawString("RELEVANCE SCORES CALCULATED  " + ((long)(el * 41000000)).ToString("N0", CultureInfo.InvariantCulture), look.Tiny, b, bx + 14f, by + 28f);
                gx.FillRectangle(b, bx + 14f, by + 48f, (bw - 28f) * (float)Math.Min(1.0, el / (cand.Count * PerCity)), 5f);
            }
        }

        // the town the subject is in, as the view dives
        void DrawLock(Graphics gx, float ms)
        {
            WCity c = W.Cities[targetIdx];
            PointF p;
            if (!Pt(c.Lat, c.Lon, out p)) return;
            float h = (14f + 16f * (float)Math.Abs(Math.Sin(DateTime.UtcNow.Ticks * 4e-8))) * ms;
            Brackets(gx, Pal.Red, p.X, p.Y, h);
            using (SolidBrush b = new SolidBrush(Pal.Red)) gx.DrawString("SUBJECT  " + g.Name(targetIdx), look.Tiny, b, p.X + h + 6f, p.Y - 7f);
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
                    gx.DrawString("SATELLITE VIEW OVER " + g.Name(focusCity), look.Mid, b, cx - 190f, Ht - 110f);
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

        int ActiveAssets()
        {
            int n = 0;
            foreach (Unit u in g.Units) if (u.Status > 0) n++;
            return n;
        }

        void DrawStatus(Graphics gx)
        {
            CultureInfo ci = CultureInfo.InvariantCulture;
            string[] l = {
                "THE MACHINE  //  ACTIVE  //  WORLDWIDE",
                "PEOPLE ANALYZED " + g.Analyzed.ToString("N0", ci),
                "FOLLOWING " + (w.Sub != null ? w.Sub.Label : "NO ONE YET"),
                "PEOPLE FOLLOWED TODAY " + w.Followed,
                "ASSETS ACTIVE " + ActiveAssets() + " OF " + g.Units.Count + "  IN 6 REGIONS"
            };
            float bw = 0f;
            foreach (string s in l) bw = Math.Max(bw, gx.MeasureString(s, look.Tiny).Width);
            bw += 24f;
            float bh = 20f + l.Length * 17f;
            float x = Wd - bw - 36f, y = Ht - bh - 36f;
            using (SolidBrush strip = new SolidBrush(Color.FromArgb(190, 0, 0, 0))) gx.FillRectangle(strip, x, y, bw, bh);
            using (Pen edge = new Pen(Color.FromArgb(150, Pal.Pale), 1f)) gx.DrawRectangle(edge, x, y, bw, bh);
            Color[] cols = { Pal.Pale, Pal.Pale, Pal.Yellow, Pal.Green, Pal.Blue };
            for (int i = 0; i < l.Length; i++)
                using (SolidBrush b = new SolidBrush(cols[i])) gx.DrawString(l[i], look.Tiny, b, x + 12f, y + 8f + i * 17f);
        }
    }
}
