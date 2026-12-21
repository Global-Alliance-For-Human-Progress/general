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
            if ((now - lastReport).TotalSeconds > 1.2) Report(NewNumber(), NewName(), "DISTRICT " + rnd.Next(1, 19).ToString("00", CultureInfo.InvariantCulture), NewClass());
        }
    }

    // display 2 and up: the registry, live
    class DataScene : Scene
    {
        readonly SaverForm f;
        readonly Look look;

        public DataScene(SaverForm form) { f = form; look = form.Look; }

        public override void Step() { Intel.Tick(); }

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

            // the list of what has just been classified
            float tx = 640f, ty = 110f, th = H - ty - 330f;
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
                    "SPEED     " + (Intel.SubSpeed * 1.3f).ToString("0.0", ci) + " M/S", "FOLLOWED  " + ((int)since / 60).ToString("00", ci) + ":" + ((int)since % 60).ToString("00", ci) };
                for (int i = 0; i < lines.Length; i++) using (SolidBrush b = new SolidBrush(Pal.Pale)) g.DrawString(lines[i], look.Term, b, sx + 14f, sy + 120f + i * 24f);
            }
            // what the Machine is doing now, and the break-in as it goes
            using (SolidBrush b = new SolidBrush(Pal.Green)) g.DrawString("NOW", look.Tiny, b, sx + 14f, sy + 270f);
            using (SolidBrush b = new SolidBrush(Pal.Pale)) g.DrawString(Intel.Phase, look.Mid, b, sx + 14f, sy + 288f);
            if (Intel.HackLines.Count > 0)
            {
                using (SolidBrush b = new SolidBrush(Pal.Green)) g.DrawString("PHONE  //  BREACH " + (int)(Intel.HackProgress * 100f) + "%", look.Tiny, b, sx + 14f, sy + 330f);
                for (int i = 0; i < Intel.HackLines.Count; i++)
                {
                    string line = Intel.HackLines[i];
                    Color col = line.StartsWith("[+]") ? Color.FromArgb(120, 255, 150) : line.StartsWith("[-]") ? Color.FromArgb(255, 190, 80) : Color.FromArgb(150, 200, 180);
                    using (SolidBrush b = new SolidBrush(col)) g.DrawString(line.Length > 48 ? line.Substring(0, 48) : line, look.Small, b, sx + 14f, sy + 352f + i * 19f);
                }
                using (SolidBrush b = new SolidBrush(Color.FromArgb(70, 255, 255, 255))) g.FillRectangle(b, sx + 14f, sy + 352f + 14 * 19f + 6f, sw - 28f, 6f);
                using (SolidBrush b = new SolidBrush(Intel.HackProgress >= 0.99f ? Pal.Green : Pal.Red)) g.FillRectangle(b, sx + 14f, sy + 352f + 14 * 19f + 6f, (sw - 28f) * Math.Min(1f, Intel.HackProgress), 6f);
            }
        }

        static readonly DateTime Started = DateTime.UtcNow;
        public static double Now() { return (DateTime.UtcNow - Started).TotalSeconds; }
    }
}
