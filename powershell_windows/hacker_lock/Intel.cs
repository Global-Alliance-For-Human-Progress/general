// What the Machine knows, shared by every display: the numbers it has classified (irrelevant, relevant, threat), the
// counters, and the subject it is following now. Display 1 reports what its camera sees; display 2 (DataScene) shows it.
// Everything is made up.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;

namespace HackerLock
{
    static class Intel
    {
        public static readonly string[] ClassName = { "IRRELEVANT", "RELEVANT", "THREAT" };
        public static readonly string[] First = { "MARCUS", "ELENA", "DOMINIC", "SOFIA", "KENJI", "AMARA", "LUCAS", "NADIA", "VIKTOR", "IRENE", "TOMAS", "LEILA", "RAFAEL", "MEI", "JONAS", "AIDA", "PETER", "YUKI", "OMAR", "HANNA" };
        public static readonly string[] Last = { "VARGA", "OKAFOR", "MORENO", "HALLORAN", "TANAKA", "BRANDT", "SOUZA", "KOVAC", "ADEYEMI", "LINDQVIST", "REYES", "ARDEN", "FISCHER", "NOVAK", "CHEN", "ROSSI", "DUBOIS", "KHAN" };

        public class Row { public string Time, Number, Name, Where; public int Cls; }

        public static readonly List<Row> Rows = new List<Row>();          // newest last
        public static long Classified = 4128740316L, Relevant = 61830214L, Threats = 2374115L;
        public static int PeopleInView, CarsInView;
        public static readonly int[] PerSecond = new int[120];             // classified in each of the last 120 seconds, newest last
        static int thisSecond;
        static DateTime nextSecond = DateTime.UtcNow.AddSeconds(1), lastReport = DateTime.UtcNow;
        static readonly Random rnd = new Random(Guid.NewGuid().GetHashCode());

        // the subject
        public static bool Tracking;
        public static string SubNumber = "", SubName = "", SubWhere = "";
        public static int SubClass;
        public static double SubSince;
        public static float SubSpeed;
        public static string Phase = "";
        public const int AssetCount = 14;
        public static readonly string[] AssetId = new string[AssetCount], AssetStatus = new string[AssetCount], AssetWhere = new string[AssetCount];
        public static readonly bool[] AssetBusy = new bool[AssetCount];
        public static string Outcome = "", OutcomeLine = "";
        public static float OutcomeP;
        public static readonly float[] DotX = new float[4000], DotY = new float[4000];
        public static readonly byte[] DotK = new byte[4000];      // 0 to 2 a person of that class, 4 to 6 a car
        public static int DotN;
        public static float CamX, CamY, CamW, CamH, SubX = -1f, SubY = -1f;
        public static readonly List<string> HackLines = new List<string>();
        public static float HackProgress;

        public static string NewNumber() { return rnd.Next(100, 900).ToString(CultureInfo.InvariantCulture) + "-" + rnd.Next(10, 99).ToString(CultureInfo.InvariantCulture) + "-" + rnd.Next(1000, 9999).ToString(CultureInfo.InvariantCulture); }
        public static string NewName() { return First[rnd.Next(First.Length)] + " " + Last[rnd.Next(Last.Length)]; }
        public static int NewClass() { int r = rnd.Next(100); return r < 90 ? 0 : r < 98 ? 1 : 2; }

        // a number has been classified
        public static void Report(string number, string name, string where, int cls)
        {
            lastReport = DateTime.UtcNow;
            Row r = new Row(); r.Time = DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture); r.Number = number; r.Name = name; r.Where = where; r.Cls = cls;
            Rows.Add(r);
            if (Rows.Count > 80) Rows.RemoveAt(0);
            Classified++; thisSecond++;
            if (cls == 1) Relevant++; else if (cls == 2) Threats++;
        }

        // keeps the counters and the graph moving, and makes up what nobody has reported lately (so a display with no map still has data)
        public static void Tick()
        {
            DateTime now = DateTime.UtcNow;
            if (now >= nextSecond)
            {
                nextSecond = now.AddSeconds(1);
                for (int i = 0; i + 1 < PerSecond.Length; i++) PerSecond[i] = PerSecond[i + 1];
                PerSecond[PerSecond.Length - 1] = thisSecond; thisSecond = 0;
                Classified += rnd.Next(2200, 4600);                       // the rest of the world, classified every second
                if (rnd.Next(10) < 6) Relevant += rnd.Next(1, 40);
                if (rnd.Next(10) < 3) Threats += rnd.Next(1, 6);
            }
            if ((now - lastReport).TotalSeconds > 1.2) Report(NewNumber(), NewName(), "SECTOR " + (char)('A' + rnd.Next(0, 8)) + rnd.Next(1, 7), NewClass());
        }
    }

    // display 2 and up: the registry, live
    class DataScene : Scene
    {
        readonly SaverForm f;
        readonly Look look;

        readonly CityMap map = CityScene.Ensure();
        Bitmap thumb;
        readonly float[] chIn = new float[120], chCar = new float[120], chRel = new float[120];
        double nextChart;

        public DataScene(SaverForm form) { f = form; look = form.Look; }

        static void Push(float[] a, float v) { for (int i = 0; i + 1 < a.Length; i++) a[i] = a[i + 1]; a[a.Length - 1] = v; }

        void Chart(Graphics g, RectangleF r, float[] v, string title, Color col, float floor)
        {
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(150, 0, 14, 20))) g.FillRectangle(bg, r);
            using (Pen e = new Pen(Color.FromArgb(120, col), 1f)) g.DrawRectangle(e, r.X, r.Y, r.Width, r.Height);
            float max = floor; foreach (float x in v) max = Math.Max(max, x);
            PointF[] line = new PointF[v.Length];
            for (int i = 0; i < v.Length; i++) line[i] = new PointF(r.X + 8f + (r.Width - 16f) * i / (v.Length - 1), r.Bottom - 8f - (r.Height - 34f) * Math.Max(0f, v[i]) / max);
            PointF[] poly = new PointF[v.Length + 2]; Array.Copy(line, poly, v.Length);
            poly[v.Length] = new PointF(r.Right - 8f, r.Bottom - 8f); poly[v.Length + 1] = new PointF(r.X + 8f, r.Bottom - 8f);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(55, col))) g.FillPolygon(b, poly);
            using (Pen p = new Pen(col, 1.8f)) g.DrawLines(p, line);
            using (SolidBrush b = new SolidBrush(Pal.Green)) g.DrawString(title, look.Tiny, b, r.X + 10f, r.Y + 6f);
            using (SolidBrush b = new SolidBrush(col)) g.DrawString(((int)v[v.Length - 1]).ToString("N0", CultureInfo.InvariantCulture), look.Mid, b, r.Right - 90f, r.Y + 4f);
        }

        public override void Step()
        {
            Intel.Tick();
            double t = Now();
            if (t >= nextChart)
            {
                nextChart = t + 0.5;
                Push(chIn, Intel.PeopleInView); Push(chCar, Intel.CarsInView);
                Push(chRel, Intel.Relevant % 1000 + (Intel.Tracking ? 200 : 0));
            }
        }

        void DrawLiveMap(Graphics g, RectangleF r)
        {
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(150, 0, 14, 20))) g.FillRectangle(bg, r);
            using (Pen e = new Pen(Color.FromArgb(120, 90, 230, 255), 1f)) g.DrawRectangle(e, r.X, r.Y, r.Width, r.Height);
            using (SolidBrush b = new SolidBrush(Pal.Green)) g.DrawString("THE CITY, LIVE", look.Tiny, b, r.X + 12f, r.Y + 8f);
            Bitmap src = map.Img;
            if (src == null) { using (SolidBrush b = new SolidBrush(Pal.Muted)) g.DrawString("READING THE CITY...", look.Term, b, r.X + 12f, r.Y + 40f); return; }
            RectangleF m = new RectangleF(r.X + 8f, r.Y + 28f, r.Width - 16f, r.Height - 36f);
            float k = Math.Min(m.Width / CityMap.MW, m.Height / CityMap.MH);
            float mw = CityMap.MW * k, mh = CityMap.MH * k, mx = m.X + (m.Width - mw) / 2f, my = m.Y + (m.Height - mh) / 2f;
            if (thumb == null || thumb.Width != (int)mw)
            {
                if (thumb != null) thumb.Dispose();
                thumb = new Bitmap((int)mw, (int)mh);
                using (Graphics tg = Graphics.FromImage(thumb)) { tg.InterpolationMode = InterpolationMode.HighQualityBicubic; tg.DrawImage(src, new Rectangle(0, 0, thumb.Width, thumb.Height), 0, 0, CityMap.MW, CityMap.MH, GraphicsUnit.Pixel); }
            }
            g.DrawImageUnscaled(thumb, (int)mx, (int)my);
            List<RectangleF>[] dots = { new List<RectangleF>(), new List<RectangleF>(), new List<RectangleF>(), new List<RectangleF>(), new List<RectangleF>(), new List<RectangleF>(), new List<RectangleF>() };
            for (int i = 0; i < Intel.DotN; i++)
            {
                int kd = Intel.DotK[i]; float sz = kd >= 4 ? 2.6f : 2f;
                dots[kd].Add(new RectangleF(mx + Intel.DotX[i] * k - sz / 2f, my + Intel.DotY[i] * k - sz / 2f, sz, sz));
            }
            Color[] col = { Color.FromArgb(200, 232, 240, 255), Pal.Yellow, Pal.Red, Color.White, Color.FromArgb(230, 255, 214, 120), Pal.Yellow, Pal.Red };
            SmoothingMode sm = g.SmoothingMode; g.SmoothingMode = SmoothingMode.HighSpeed;
            for (int i = 0; i < dots.Length; i++) if (dots[i].Count > 0) using (SolidBrush b = new SolidBrush(col[i])) g.FillRectangles(b, dots[i].ToArray());
            g.SmoothingMode = sm;
            // where display 1 is looking
            using (Pen p = new Pen(Color.FromArgb(220, 90, 230, 255), 1.4f)) g.DrawRectangle(p, mx + Intel.CamX * k, my + Intel.CamY * k, Intel.CamW * k, Intel.CamH * k);
            if (Intel.SubX >= 0f)
            {
                float sx = mx + Intel.SubX * k, sy = my + Intel.SubY * k, rr = 7f + 3f * (float)Math.Sin(Now() * 5.0);
                using (Pen p = new Pen(Pal.Red, 1.6f)) g.DrawEllipse(p, sx - rr, sy - rr, rr * 2f, rr * 2f);
            }
        }

        static Color ClassColor(int c) { return c == 2 ? Pal.Red : c == 1 ? Pal.Yellow : Pal.Pale; }

        public override void Draw(Graphics g)
        {
            g.Clear(Color.FromArgb(3, 6, 10));
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int W = f.W, H = f.H;
            CultureInfo ci = CultureInfo.InvariantCulture;
            // faint grid
            using (Pen grid = new Pen(Color.FromArgb(14, 120, 170, 210), 1f))
            {
                for (int x = 0; x < W; x += 60) g.DrawLine(grid, x, 0, x, H);
                for (int y = 0; y < H; y += 60) g.DrawLine(grid, 0, y, W, y);
            }
            // the title
            using (SolidBrush b = new SolidBrush(Pal.Pale)) g.DrawString("THE MACHINE  //  NUMBER REGISTRY", look.Mid, b, 640f, 40f);
            using (SolidBrush b = new SolidBrush(Pal.Green)) g.DrawString("EVERY PERSON IS A NUMBER  //  EVERY NUMBER IS CLASSIFIED", look.Tiny, b, 640f, 70f);

            // the counters, left
            float cx = 36f, cy = 290f;
            string[] names = { "NUMBERS CLASSIFIED", "RELEVANT", "THREATS", "PEOPLE IN VIEW", "VEHICLES IN VIEW" };
            string[] vals = { Intel.Classified.ToString("N0", ci), Intel.Relevant.ToString("N0", ci), Intel.Threats.ToString("N0", ci), Intel.PeopleInView.ToString("N0", ci), Intel.CarsInView.ToString("N0", ci) };
            Color[] cols = { Pal.Pale, Pal.Yellow, Pal.Red, Pal.Blue, Pal.Blue };
            for (int i = 0; i < names.Length; i++)
            {
                float y = cy + i * 92f;
                using (SolidBrush bg = new SolidBrush(Color.FromArgb(150, 0, 14, 20))) g.FillRectangle(bg, cx, y, 560f, 80f);
                using (Pen e = new Pen(Color.FromArgb(120, cols[i]), 1f)) g.DrawRectangle(e, cx, y, 560f, 80f);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(190, cols[i]))) g.DrawString(names[i], look.Tiny, b, cx + 14f, y + 10f);
                using (SolidBrush b = new SolidBrush(cols[i])) g.DrawString(vals[i], look.Big, b, cx + 12f, y + 22f);
            }

            // the city, live: everybody the Machine is watching as a moving dot, and where the camera is
            DrawLiveMap(g, new RectangleF(36f, 770f, 560f, H - 770f - 50f));

            // the list of what has just been classified
            float tx = 640f, ty = 110f, th = H - ty - 480f;
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(150, 0, 14, 20))) g.FillRectangle(bg, tx, ty, W - tx - 480f, th);
            using (Pen e = new Pen(Color.FromArgb(120, 90, 230, 255), 1f)) g.DrawRectangle(e, tx, ty, W - tx - 480f, th);
            using (SolidBrush b = new SolidBrush(Pal.Green)) g.DrawString("TIME          NUMBER         NAME                  WHERE         CLASS", look.Tiny, b, tx + 14f, ty + 10f);
            int rows = (int)((th - 40f) / 21f);
            for (int i = 0; i < rows && i < Intel.Rows.Count; i++)
            {
                Intel.Row r = Intel.Rows[Intel.Rows.Count - 1 - i];
                using (SolidBrush b = new SolidBrush(Color.FromArgb(i == 0 ? 255 : 215 - Math.Min(120, i * 5), ClassColor(r.Cls))))
                    g.DrawString(r.Time.PadRight(14) + r.Number.PadRight(15) + r.Name.PadRight(22) + r.Where.PadRight(14) + Intel.ClassName[r.Cls], look.Term, b, tx + 14f, ty + 34f + i * 21f);
            }

            Chart(g, new RectangleF(tx, H - 300f - 138f, (W - tx - 480f) / 2f - 6f, 130f), chIn, "PEOPLE IN VIEW", Pal.Pale, 50f);
            Chart(g, new RectangleF(tx + (W - tx - 480f) / 2f + 6f, H - 300f - 138f, (W - tx - 480f) / 2f - 6f, 130f), chCar, "VEHICLES IN VIEW", Pal.Yellow, 20f);

            // how many are classified every second
            float gx = tx, gy = H - 300f, gw = W - tx - 480f, gh = 250f;
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(150, 0, 14, 20))) g.FillRectangle(bg, gx, gy, gw, gh);
            using (Pen e = new Pen(Color.FromArgb(120, 90, 230, 255), 1f)) g.DrawRectangle(e, gx, gy, gw, gh);
            using (SolidBrush b = new SolidBrush(Pal.Green)) g.DrawString("CLASSIFIED PER SECOND  //  LAST 2 MINUTES", look.Tiny, b, gx + 14f, gy + 8f);
            int max = 1; foreach (int v in Intel.PerSecond) max = Math.Max(max, v);
            float bw = (gw - 28f) / Intel.PerSecond.Length;
            using (SolidBrush b = new SolidBrush(Color.FromArgb(200, Pal.Blue)))
                for (int i = 0; i < Intel.PerSecond.Length; i++)
                {
                    float h = (gh - 50f) * Intel.PerSecond[i] / max;
                    g.FillRectangle(b, gx + 14f + i * bw, gy + gh - 12f - h, Math.Max(1f, bw - 1f), h);
                }
            using (SolidBrush b = new SolidBrush(Pal.Muted)) g.DrawString("MAX " + max, look.Tiny, b, gx + gw - 70f, gy + 8f);

            // the subject being followed now, right
            float sx = W - 460f, sy = 110f, sw = 424f;
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(150, 0, 14, 20))) g.FillRectangle(bg, sx, sy, sw, H - sy - 50f);
            using (Pen e = new Pen(Color.FromArgb(Intel.Tracking ? 200 : 100, Intel.Tracking ? ClassColor(Intel.SubClass) : Pal.Muted), 1f)) g.DrawRectangle(e, sx, sy, sw, H - sy - 50f);
            using (SolidBrush b = new SolidBrush(Pal.Green)) g.DrawString("SUBJECT", look.Tiny, b, sx + 14f, sy + 10f);
            if (!Intel.Tracking)
            {
                using (SolidBrush b = new SolidBrush(Pal.Muted)) g.DrawString("SEARCHING FOR A NUMBER THAT MATTERS", look.Term, b, sx + 14f, sy + 40f);
            }
            else
            {
                Color c = ClassColor(Intel.SubClass);
                using (SolidBrush b = new SolidBrush(c)) g.DrawString(Intel.SubNumber, look.Big, b, sx + 12f, sy + 34f);
                double since = (DateTime.UtcNow - Started).TotalSeconds - Intel.SubSince;
                string[] lines = {
                    "NAME      " + Intel.SubName, "CLASS     " + Intel.ClassName[Intel.SubClass], "WHERE     " + Intel.SubWhere,
                    "SPEED     " + Intel.SubSpeed.ToString("0.0", ci) + " M/S", "FOLLOWED  " + ((int)since / 60).ToString("00", ci) + ":" + ((int)since % 60).ToString("00", ci) };
                for (int i = 0; i < lines.Length; i++) using (SolidBrush b = new SolidBrush(Pal.Pale)) g.DrawString(lines[i], look.Term, b, sx + 14f, sy + 120f + i * 24f);
            }
            // what the Machine is doing now
            using (SolidBrush b = new SolidBrush(Pal.Green)) g.DrawString("NOW", look.Tiny, b, sx + 14f, sy + 262f);
            using (SolidBrush b = new SolidBrush(Pal.Pale)) g.DrawString(Intel.Phase, look.Mid, b, sx + 14f, sy + 280f);
            // what is done with the subject
            if (Intel.Outcome.Length > 0)
            {
                bool kill = Intel.Outcome == "NEUTRALISE";
                using (SolidBrush b = new SolidBrush(Pal.Green)) g.DrawString("DISPOSITION", look.Tiny, b, sx + 14f, sy + 316f);
                using (SolidBrush b = new SolidBrush(kill ? Pal.Red : Pal.Blue)) g.DrawString(Intel.Outcome, look.Mid, b, sx + 14f, sy + 334f);
                using (SolidBrush b = new SolidBrush(Pal.Yellow)) g.DrawString(Intel.OutcomeLine, look.Small, b, sx + 14f, sy + 362f);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(70, 255, 255, 255))) g.FillRectangle(b, sx + 14f, sy + 386f, sw - 28f, 5f);
                using (SolidBrush b = new SolidBrush(kill ? Pal.Red : Pal.Blue)) g.FillRectangle(b, sx + 14f, sy + 386f, (sw - 28f) * Math.Max(0f, Math.Min(1f, Intel.OutcomeP)), 5f);
            }
            // the Machine's own people in the field, all of the time
            float ay = sy + 410f;
            using (SolidBrush b = new SolidBrush(Pal.Green)) g.DrawString("ASSETS IN THE FIELD", look.Tiny, b, sx + 14f, ay);
            for (int i = 0; i < Intel.AssetCount; i++)
            {
                if (Intel.AssetId[i] == null) continue;
                bool busy = Intel.AssetBusy[i];
                using (SolidBrush b = new SolidBrush(busy ? Pal.Red : Color.FromArgb(150, 190, 235)))
                    g.DrawString(Intel.AssetId[i].Substring(6) + "  " + Intel.AssetWhere[i].Substring(7) + "  " + Intel.AssetStatus[i], look.Small, b, sx + 14f, ay + 18f + i * 17f);
            }
            // the break in, as it goes
            if (Intel.HackLines.Count > 0)
            {
                float hy = ay + 18f + Intel.AssetCount * 17f + 12f;
                using (SolidBrush b = new SolidBrush(Pal.Green)) g.DrawString("PHONE  //  BREACH " + (int)(Intel.HackProgress * 100f) + "%", look.Tiny, b, sx + 14f, hy);
                int from = Math.Max(0, Intel.HackLines.Count - 5);
                for (int i = from; i < Intel.HackLines.Count; i++)
                {
                    string line = Intel.HackLines[i];
                    Color col = line.StartsWith("[+]") ? Color.FromArgb(120, 255, 150) : line.StartsWith("[-]") ? Color.FromArgb(255, 190, 80) : Color.FromArgb(150, 200, 180);
                    using (SolidBrush b = new SolidBrush(col)) g.DrawString(line.Length > 48 ? line.Substring(0, 48) : line, look.Small, b, sx + 14f, hy + 18f + (i - from) * 17f);
                }
                using (SolidBrush b = new SolidBrush(Color.FromArgb(70, 255, 255, 255))) g.FillRectangle(b, sx + 14f, hy + 18f + 5 * 17f + 4f, sw - 28f, 5f);
                using (SolidBrush b = new SolidBrush(Intel.HackProgress >= 0.99f ? Pal.Green : Pal.Red)) g.FillRectangle(b, sx + 14f, hy + 18f + 5 * 17f + 4f, (sw - 28f) * Math.Min(1f, Intel.HackProgress), 5f);
            }
        }

        static readonly DateTime Started = DateTime.UtcNow;
        public static double Now() { return (DateTime.UtcNow - Started).TotalSeconds; }
    }
}
