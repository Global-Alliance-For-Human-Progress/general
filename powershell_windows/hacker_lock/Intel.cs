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
        // names and the national ID format of the place: a number in Kenya does not look like one in the USA
        static readonly string[][] FirstBy = {
            new string[] { "JAMES", "MICHAEL", "ROBERT", "SARAH", "JENNIFER", "DAVID", "EMILY", "DANIEL", "ASHLEY", "BRIAN", "RACHEL", "KEVIN", "LAURA", "TYLER", "MEGAN" },
            new string[] { "CARLOS", "LUCIA", "DIEGO", "VALENTINA", "MATEO", "CAMILA", "JUAN", "SOFIA", "RAFAEL", "ISABELLA", "ANDRES", "MARIANA", "PEDRO", "ELENA", "TOMAS" },
            new string[] { "LUKAS", "ANNA", "MARCO", "SOPHIE", "JONAS", "LAURA", "THOMAS", "ELENA", "STEFAN", "MARIE", "PIERRE", "GIULIA", "MARKUS", "HANNA", "NICOLAS" },
            new string[] { "OMAR", "FATIMA", "YOUSSEF", "LEILA", "KARIM", "NADIA", "HASSAN", "AMIRA", "IBRAHIM", "SALMA", "TAREK", "MARIAM", "KHALED", "ZEINAB", "SAMIR" },
            new string[] { "KOFI", "AMARA", "TUNDE", "NIA", "JOSEPH", "GRACE", "DANIEL", "AISHA", "PETER", "FATOU", "MOSES", "ZAINAB", "SAMUEL", "AMINA", "BRIAN" },
            new string[] { "ARJUN", "PRIYA", "RAHUL", "ANANYA", "VIKRAM", "MEERA", "AMIT", "NEHA", "SANJAY", "ANJALI", "IMRAN", "AYESHA", "ROHAN", "SUNITA", "FARHAN" },
            new string[] { "WEI", "MEI", "KENJI", "YUKI", "MINJUN", "SEOYEON", "HIRO", "LING", "TAKESHI", "JIAN", "HANA", "ANH", "LIN", "DAISUKE", "MINH" },
            new string[] { "OLIVER", "CHLOE", "NOAH", "MIA", "LIAM", "GRACE", "JACK", "SIENNA", "ETHAN", "ZOE", "AROHA", "SIONE", "NGAIRE", "HUGO", "RUBY" } };
        static readonly string[][] LastBy = {
            new string[] { "SMITH", "JOHNSON", "WILLIAMS", "BROWN", "MILLER", "DAVIS", "WILSON", "ANDERSON", "TAYLOR", "THOMAS", "MOORE", "CLARK", "WALKER", "HALL" },
            new string[] { "GARCIA", "RODRIGUEZ", "MARTINEZ", "LOPEZ", "HERNANDEZ", "GONZALEZ", "PEREZ", "SANCHEZ", "RAMIREZ", "TORRES", "FLORES", "SOUZA", "SILVA", "COSTA" },
            new string[] { "MULLER", "SCHMID", "WEBER", "FISCHER", "ROSSI", "BIANCHI", "DUBOIS", "MARTIN", "MEYER", "KOWALSKI", "NOVAK", "JANSEN", "ANDERSSON", "BERNARD" },
            new string[] { "HASSAN", "IBRAHIM", "KHALIL", "NASSER", "MANSOUR", "HADDAD", "SAID", "FARAH", "RAHMAN", "AZIZ", "YOUSEF", "ABDI", "BENALI", "SALEH" },
            new string[] { "OKAFOR", "ADEYEMI", "MENSAH", "KAMAU", "ODHIAMBO", "NKOSI", "DLAMINI", "TRAORE", "DIALLO", "OKONKWO", "MWANGI", "OTIENO", "BANDA", "TEMBO" },
            new string[] { "SHARMA", "PATEL", "SINGH", "KUMAR", "GUPTA", "KHAN", "REDDY", "NAIR", "IYER", "MEHTA", "JOSHI", "AHMED", "VERMA", "RAO" },
            new string[] { "WANG", "LI", "ZHANG", "CHEN", "TANAKA", "SATO", "KIM", "PARK", "NGUYEN", "SUZUKI", "LIU", "TRAN", "YAMADA", "LEE" },
            new string[] { "SMITH", "JONES", "WILLIAMS", "TAYLOR", "BROWN", "WILSON", "KING", "WHITE", "TAMA", "NGATA", "KAUFANA", "CAMPBELL", "MORGAN", "SCOTT" } };

        // 0 North America, 1 Latin America, 2 Europe, 3 Middle East and North Africa, 4 Africa, 5 South Asia, 6 East Asia, 7 Oceania
        public static int RegionOf(double lon, double lat)
        {
            if (lat < -10 && lon > 110) return 7;
            if (lon > 110 && lat < 0) return 7;
            if (lon < -30) { if (lat > 32 || (lat > 24 && lon > -100)) return 0; return 1; }
            if (lat > 50 && lon > 45 && lon <= 95) return 2;
            if (lon >= -30 && lon <= 45 && lat >= 35) return 2;
            if (lon >= -20 && lon <= 62 && lat >= 12 && lat < 35) return 3;
            if (lon >= -20 && lon <= 55 && lat < 12) return 4;
            if (lon > 45 && lon <= 62 && lat < 12) return 4;
            if (lon > 45 && lon <= 62) return 3;
            if (lon > 62 && lon <= 95) return 5;
            if (lon > 95 && lat > 0) return 6;
            if (lon > 95) return 7;
            return 2;
        }

        public class Row { public string Time, Number, Name, Where; public int Cls; }

        public static readonly List<Row> Rows = new List<Row>();          // newest last
        public static long Classified = 4128740316L, Relevant = 61830214L, Threats = 2374115L;
        public static int PeopleInView, CarsInView;
        public static readonly int[] PerSecond = new int[120];             // classified in each of the last 120 seconds, newest last
        static int thisSecond;
        static DateTime nextSecond = DateTime.UtcNow.AddSeconds(1), lastReport = DateTime.UtcNow;
        static readonly Random rnd = new Random(Guid.NewGuid().GetHashCode());

        // the subject
        public static string SubWhere = "";
        public static float SubSpeed;
        public static string Phase = "";
        public static volatile CityMap Map;                      // the city display 1 is over (null while it is in the air)
        public static readonly float[] DotX = new float[4000], DotY = new float[4000];
        public static readonly byte[] DotK = new byte[4000];      // 0 to 2 a person of that class, 4 to 6 a car
        public static int DotN;
        public static float CamX, CamY, CamW, CamH, SubX = -1f, SubY = -1f;

        static string Digits(int n) { string t = ""; for (int i = 0; i < n; i++) t += rnd.Next(10); return t; }
        public static string NewNumber() { return NewNumber(rnd.Next(8)); }
        public static string NewNumber(int region)
        {
            CultureInfo ci = CultureInfo.InvariantCulture;
            switch (region)
            {
                case 0: return rnd.Next(100, 900).ToString(ci) + "-" + rnd.Next(10, 99).ToString(ci) + "-" + rnd.Next(1000, 9999).ToString(ci);         // social security number
                case 1: return Digits(3) + "." + Digits(3) + "." + Digits(3) + "-" + Digits(2);                                                           // taxpayer number
                case 2: return "756." + Digits(4) + "." + Digits(4) + "." + Digits(2);                                                                    // national insurance number
                case 3: return "1" + Digits(3) + " " + Digits(4) + " " + Digits(4) + " " + Digits(2);                                                    // national ID number
                case 4: return Digits(4) + " " + Digits(4) + " " + Digits(3);                                                                             // national ID number
                case 5: return Digits(4) + " " + Digits(4) + " " + Digits(4);                                                                             // 12 digit ID
                case 6: return Digits(4) + " " + Digits(4) + " " + Digits(4);                                                                             // 12 digit ID
                default: return Digits(3) + " " + Digits(3) + " " + Digits(3);                                                                            // tax file number
            }
        }
        public static string NewName() { return NewName(rnd.Next(8)); }
        public static string NewName(int region) { string[] f = FirstBy[region], l = LastBy[region]; return f[rnd.Next(f.Length)] + " " + l[rnd.Next(l.Length)]; }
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


    // display 2 and up: what the Machine knows and is doing everywhere, live
    class DataScene : Scene
    {
        readonly SaverForm f;
        readonly Look look;
        Bitmap thumb;
        CityMap thumbOf;
        readonly float[] chPeople = new float[120], chCar = new float[120];
        double nextChart;

        public DataScene(SaverForm form) { f = form; look = form.Look; }

        static void Push(float[] a, float v) { for (int i = 0; i + 1 < a.Length; i++) a[i] = a[i + 1]; a[a.Length - 1] = v; }

        void Panel(Graphics g, RectangleF r, string title, Color col)
        {
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(150, 0, 14, 20))) g.FillRectangle(bg, r);
            using (Pen e = new Pen(Color.FromArgb(120, col), 1f)) g.DrawRectangle(e, r.X, r.Y, r.Width, r.Height);
            using (SolidBrush b = new SolidBrush(Pal.Green)) g.DrawString(title, look.Tiny, b, r.X + 12f, r.Y + 8f);
        }

        void Chart(Graphics g, RectangleF r, float[] v, string title, Color col, float floor)
        {
            Panel(g, r, title, col);
            float max = floor; foreach (float x in v) max = Math.Max(max, x);
            PointF[] line = new PointF[v.Length];
            for (int i = 0; i < v.Length; i++) line[i] = new PointF(r.X + 8f + (r.Width - 16f) * i / (v.Length - 1), r.Bottom - 8f - (r.Height - 34f) * Math.Max(0f, v[i]) / max);
            PointF[] poly = new PointF[v.Length + 2]; Array.Copy(line, poly, v.Length);
            poly[v.Length] = new PointF(r.Right - 8f, r.Bottom - 8f); poly[v.Length + 1] = new PointF(r.X + 8f, r.Bottom - 8f);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(55, col))) g.FillPolygon(b, poly);
            using (Pen p = new Pen(col, 1.8f)) g.DrawLines(p, line);
            using (SolidBrush b = new SolidBrush(col)) g.DrawString(((int)v[v.Length - 1]).ToString("N0", CultureInfo.InvariantCulture), look.Mid, b, r.Right - 90f, r.Y + 4f);
        }

        public override void Step()
        {
            Intel.Tick();
            double t = Now();
            if (t >= nextChart)
            {
                nextChart = t + 0.5;
                Push(chPeople, Ops.OpenCount); Push(chCar, Ops.Deployed);
            }
        }

        static Color SevColor(int sev) { return sev >= 4 ? Pal.Red : sev == 3 ? Color.FromArgb(255, 120, 50) : sev == 2 ? Pal.Yellow : Pal.Blue; }

        // the world: every city, and where something is going on
        void DrawWorldMap(Graphics g, RectangleF r)
        {
            Panel(g, r, "THE WORLD, LIVE", Color.FromArgb(90, 230, 255));
            RectangleF m = new RectangleF(r.X + 4f, r.Y + 26f, r.Width - 8f, r.Height - 30f);
            float ppd = m.Width / 340f;
            double clon = 10.0, clat = 12.0;
            GraphicsState st = g.Save();
            g.SetClip(m);
            g.TranslateTransform(m.X, m.Y);
            WorldMap.Draw(g, m.Width, m.Height, clon, clat, ppd, false, false);
            Incident focus = Ops.Focus;
            for (int c = 0; c < Cities.All.Count; c++)
            {
                if (!Cities.Visible(c)) continue;
                CityInfo ci = Cities.All[c];
                PointF p = WorldMap.ToScreen(ci.Lon, ci.Lat, clon, clat, ppd, m.Width, m.Height);
                int open = 0, top = 0;
                foreach (Incident i in Ops.Active) if (i.City == c && i.State < 5) { open++; top = Math.Max(top, i.Sev); }
                Color col = open == 0 ? Color.FromArgb(120, Pal.Blue) : SevColor(top);
                if (open > 0)
                {
                    float rr = 4f + 10f * (float)((Now() * 0.8 + c * 0.37) % 1.0);
                    using (Pen e = new Pen(Color.FromArgb((int)(200 * (1.0 - (rr - 4f) / 10f)), col), 1.4f)) g.DrawEllipse(e, p.X - rr, p.Y - rr, rr * 2f, rr * 2f);
                }
                using (SolidBrush b = new SolidBrush(col)) g.FillEllipse(b, p.X - 3f, p.Y - 3f, 6f, 6f);
                if (focus != null && focus.City == c) using (Pen e = new Pen(Pal.Pale, 1.6f)) g.DrawRectangle(e, p.X - 9f, p.Y - 9f, 18f, 18f);
                using (SolidBrush b = new SolidBrush(open > 0 ? col : Pal.Muted)) g.DrawString(ci.Code + (open > 0 ? " " + open : ""), look.Tiny, b, p.X + 6f, p.Y - 7f);
            }
            g.Restore(st);
        }

        // the city display 1 is over: everybody as a moving dot, and where the camera is
        void DrawLiveMap(Graphics g, RectangleF r)
        {
            CityMap map = Intel.Map;
            Panel(g, r, map != null && Ops.Focus != null ? "THE CITY, LIVE  //  " + Cities.All[Ops.Focus.City].Name : "THE CITY, LIVE", Color.FromArgb(90, 230, 255));
            Bitmap src = map == null ? null : map.Img;
            if (src == null) { using (SolidBrush b = new SolidBrush(Pal.Muted)) g.DrawString("DISPLAY 1 IS OVER THE WORLD", look.Term, b, r.X + 12f, r.Y + 40f); return; }
            RectangleF m = new RectangleF(r.X + 8f, r.Y + 28f, r.Width - 16f, r.Height - 36f);
            float k = Math.Min(m.Width / CityMap.MW, m.Height / CityMap.MH);
            float mw = CityMap.MW * k, mh = CityMap.MH * k, mx = m.X + (m.Width - mw) / 2f, my = m.Y + (m.Height - mh) / 2f;
            if (thumb == null || thumb.Width != (int)mw || thumbOf != map)
            {
                if (thumb != null) thumb.Dispose();
                thumb = new Bitmap((int)mw, (int)mh);
                using (Graphics tg = Graphics.FromImage(thumb)) { tg.InterpolationMode = InterpolationMode.HighQualityBicubic; tg.DrawImage(src, new Rectangle(0, 0, thumb.Width, thumb.Height), 0, 0, CityMap.MW, CityMap.MH, GraphicsUnit.Pixel); }
                thumbOf = map;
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
            // the incidents and the assets sent to them
            foreach (Incident inc in Ops.Active)
            {
                if (!inc.Live || inc.Subj == null || Ops.Focus == null || inc.City != Ops.Focus.City) continue;
                float sx = mx + inc.Subj.X * k, sy = my + inc.Subj.Y * k, rr = 5f + 2f * (float)Math.Sin(Now() * 5.0);
                using (Pen p = new Pen(SevColor(inc.Sev), 1.6f)) g.DrawEllipse(p, sx - rr, sy - rr, rr * 2f, rr * 2f);
                foreach (FieldAsset a in inc.Team)
                {
                    if (!a.Placed) continue;
                    float ax = mx + a.W.X * k, ay = my + a.W.Y * k;
                    using (SolidBrush b = new SolidBrush(Pal.Blue)) g.FillRectangle(b, ax - 2.5f, ay - 2.5f, 5f, 5f);
                    using (Pen p = new Pen(Color.FromArgb(120, Pal.Blue), 1f)) g.DrawLine(p, ax, ay, sx, sy);
                }
            }
            using (Pen p = new Pen(Color.FromArgb(220, 90, 230, 255), 1.4f)) g.DrawRectangle(p, mx + Intel.CamX * k, my + Intel.CamY * k, Intel.CamW * k, Intel.CamH * k);
        }

        public override void Draw(Graphics g)
        {
            g.Clear(Color.FromArgb(3, 6, 10));
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int W = f.W, H = f.H;
            CultureInfo ci = CultureInfo.InvariantCulture;
            using (Pen grid = new Pen(Color.FromArgb(14, 120, 170, 210), 1f))
            {
                for (int x = 0; x < W; x += 60) g.DrawLine(grid, x, 0, x, H);
                for (int y = 0; y < H; y += 60) g.DrawLine(grid, 0, y, W, y);
            }
            using (SolidBrush b = new SolidBrush(Pal.Pale)) g.DrawString("OPERATIONS CENTRE  //  LIVE", look.Mid, b, 640f, 40f);
            using (SolidBrush b = new SolidBrush(Pal.Green)) g.DrawString("INCIDENTS, UNITS AND SIGNALS  //  ALL SITES", look.Tiny, b, 640f, 70f);

            // the counters, left
            float cx = 36f, cy = 240f;
            int fin = Ops.Neutralised + Ops.Detained;
            string[] names = { "RECORDS PROCESSED", "INCIDENTS OPEN", "UNITS DEPLOYED", "CLOSED  /  DISMISSED  /  LOST" };
            string[] vals = { Intel.Classified.ToString("N0", ci), Ops.OpenCount.ToString(ci), Ops.Deployed + " OF " + (Ops.Pool == null ? 0 : Ops.AssetTotal), fin + " / " + Ops.Dismissed + " / " + Ops.Lost };
            Color[] cols = { Pal.Pale, Pal.Red, Pal.Blue, Pal.Green };
            for (int i = 0; i < names.Length; i++)
            {
                float y = cy + i * 62f;
                using (SolidBrush bg = new SolidBrush(Color.FromArgb(150, 0, 14, 20))) g.FillRectangle(bg, cx, y, 560f, 56f);
                using (Pen e = new Pen(Color.FromArgb(120, cols[i]), 1f)) g.DrawRectangle(e, cx, y, 560f, 56f);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(190, cols[i]))) g.DrawString(names[i], look.Tiny, b, cx + 14f, y + 6f);
                using (SolidBrush b = new SolidBrush(cols[i])) g.DrawString(vals[i], look.Mid, b, cx + 14f, y + 24f);
            }
            float wy = cy + 4 * 62f + 6f, wh = Math.Min(270f, (H - wy - 60f) * 0.48f);
            DrawWorldMap(g, new RectangleF(36f, wy, 560f, wh));
            DrawLiveMap(g, new RectangleF(36f, wy + wh + 8f, 560f, H - (wy + wh + 8f) - 50f));

            // the incidents, as a board
            float tx = 640f, tw = W - tx - 480f, ty = 110f;
            List<Incident> rows = new List<Incident>(Ops.Active);
            rows.Sort(delegate (Incident a, Incident b) { int c = a.State == 5 ? 1 : 0; int d = b.State == 5 ? 1 : 0; if (c != d) return c.CompareTo(d); int e = b.Sev.CompareTo(a.Sev); return e != 0 ? e : a.Id.CompareTo(b.Id); });
            float rowH = 26f;
            int maxRows = Math.Max(4, Math.Min(10, (int)((H - 640f) / rowH)));
            float th = 56f + maxRows * rowH;
            Panel(g, new RectangleF(tx, ty, tw, th), "INCIDENTS  //  ALL SITES", Pal.Red);
            using (SolidBrush b = new SolidBrush(Pal.Muted)) g.DrawString("ID         SITE  P  TYPE                    STATE        UNITS    NOW", look.Tiny, b, tx + 14f, ty + 28f);
            for (int i = 0; i < maxRows && i < rows.Count; i++)
            {
                Incident inc = rows[i];
                Color c = inc.State == 5 ? Pal.Muted : SevColor(inc.Sev);
                float y = ty + 50f + i * rowH;
                if (inc == Ops.Focus) using (SolidBrush hi = new SolidBrush(Color.FromArgb(45, c))) g.FillRectangle(hi, tx + 3f, y - 2f, tw - 6f, rowH);
                string what = inc.Kind.Length > 21 ? inc.Kind.Substring(0, 21) : inc.Kind;
                string now = inc.State == 5 ? inc.Result : inc.Line;
                int nowMax = Math.Max(10, (int)((tw - 28f) / 8.3f) - 72);
                if (now.Length > nowMax) now = now.Substring(0, nowMax);
                string line = inc.Tag.PadRight(11) + Ops.CityOf(inc) + "   " + inc.Sev + "  " + what.PadRight(24) + Ops.StateName[inc.State].PadRight(13) + (inc.Team.Count + "/" + inc.Needed + (inc.Air.Count > 0 && inc.State < 5 ? "+" + inc.Air.Count + "A" : "")).PadRight(9) + (inc.Heat > 0 && inc.State < 5 ? "LVL" + inc.Heat + " " : "") + now;
                using (SolidBrush b = new SolidBrush(c)) g.DrawString(line, look.Term, b, tx + 14f, y);
            }
            // what has happened, as it happens
            float ly = ty + th + 8f, lh = H - 440f - ly - 8f;
            if (lh > 60f)
            {
                Panel(g, new RectangleF(tx, ly, tw, lh), "DISPATCH LOG", Pal.Green);
                int lr = (int)((lh - 34f) / 19f);
                for (int i = 0; i < lr && i < Ops.Log.Count; i++)
                {
                    string l = Ops.Log[Ops.Log.Count - 1 - i];
                    Color c = l.Contains("DOWN") || l.Contains("ESCAPED") || l.Contains("LOST") ? Pal.Red : l.Contains("ARRESTED") || l.Contains("SURRENDERED") || l.Contains("HOSPITAL") ? Pal.Green : l.Contains("TAKEN FROM") || l.Contains("BACKUP") || l.Contains("PURSUIT LEVEL") ? Pal.Yellow : Pal.Pale;
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(i == 0 ? 255 : 220 - Math.Min(110, i * 8), c))) g.DrawString(l.Length > 92 ? l.Substring(0, 92) : l, look.Small, b, tx + 14f, ly + 30f + i * 19f);
                }
            }
            Chart(g, new RectangleF(tx, H - 300f - 138f, tw / 2f - 6f, 130f), chPeople, "INCIDENTS OPEN", Pal.Red, 6f);
            Chart(g, new RectangleF(tx + tw / 2f + 6f, H - 300f - 138f, tw / 2f - 6f, 130f), chCar, "UNITS DEPLOYED", Pal.Blue, 12f);

            // how many are classified every second
            float gx = tx, gy = H - 300f, gw = tw, gh = 250f;
            Panel(g, new RectangleF(gx, gy, gw, gh), "RECORDS PROCESSED PER SECOND  //  LAST 2 MINUTES", Pal.Blue);
            int max = 1; foreach (int v in Intel.PerSecond) max = Math.Max(max, v);
            float bw = (gw - 28f) / Intel.PerSecond.Length;
            using (SolidBrush b = new SolidBrush(Color.FromArgb(200, Pal.Blue)))
                for (int i = 0; i < Intel.PerSecond.Length; i++)
                {
                    float h = (gh - 50f) * Intel.PerSecond[i] / max;
                    g.FillRectangle(b, gx + 14f + i * bw, gy + gh - 12f - h, Math.Max(1f, bw - 1f), h);
                }
            using (SolidBrush b = new SolidBrush(Pal.Muted)) g.DrawString("MAX " + max, look.Tiny, b, gx + gw - 70f, gy + 8f);

            // the one display 1 is looking at, right
            float sx = W - 460f, sy = 110f, sw = 424f;
            Incident fo = Ops.Focus;
            Color fc = fo != null ? SevColor(fo.Sev) : Pal.Muted;
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(150, 0, 14, 20))) g.FillRectangle(bg, sx, sy, sw, H - sy - 50f);
            using (Pen e = new Pen(Color.FromArgb(fo != null ? 200 : 100, fc), 1f)) g.DrawRectangle(e, sx, sy, sw, H - sy - 50f);
            using (SolidBrush b = new SolidBrush(Pal.Green)) g.DrawString("DISPLAY 1 IS ON", look.Tiny, b, sx + 14f, sy + 10f);
            if (fo == null)
                using (SolidBrush b = new SolidBrush(Pal.Muted)) g.DrawString("SURVEYING THE WORLD", look.Term, b, sx + 14f, sy + 40f);
            else
            {
                using (SolidBrush b = new SolidBrush(fc)) g.DrawString(fo.Tag, look.Big, b, sx + 12f, sy + 30f);
                double since = Math.Max(0.0, Ops.Now - fo.Born);
                string[] lines = {
                    "TYPE      " + fo.Kind, "WHERE     " + Cities.All[fo.City].Full, "SUBJECT   " + fo.Name, "ID        " + fo.Num,
                    "PRIORITY  " + fo.Sev + "   STATE  " + Ops.StateName[fo.State], "OPEN FOR  " + ((int)since / 60).ToString("00", ci) + ":" + ((int)since % 60).ToString("00", ci) };
                for (int i = 0; i < lines.Length; i++) using (SolidBrush b = new SolidBrush(Pal.Pale)) g.DrawString(lines[i], look.Term, b, sx + 14f, sy + 100f + i * 22f);
                using (SolidBrush b = new SolidBrush(Pal.Yellow)) g.DrawString(fo.State == 5 ? fo.Result : fo.Line, look.Small, b, sx + 14f, sy + 236f);
            }
            // the assets in every city
            float ay = sy + 270f;
            using (SolidBrush b = new SolidBrush(Pal.Green)) g.DrawString("UNITS BY SITE  //  BUSY OF " + Ops.AssetsPerCity, look.Tiny, b, sx + 14f, ay);
            int row = 0;
            for (int c = 0; c < Cities.All.Count && Ops.Pool != null; c++)
            {
                if (!Cities.Visible(c)) continue;
                int busy = 0, down = 0;
                foreach (FieldAsset a in Ops.Pool[c]) { if (a.Inc != null) busy++; else if (Ops.Now < a.DownUntil) down++; }
                float y = ay + 20f + row++ * 20f;
                using (SolidBrush b = new SolidBrush(busy > 0 ? Pal.Pale : Pal.Muted)) g.DrawString(Cities.All[c].Code + "  " + Cities.All[c].Name.PadRight(11), look.Small, b, sx + 14f, y);
                for (int k = 0; k < Ops.AssetsPerCity; k++)
                {
                    Color sc = k < busy ? Pal.Red : k < busy + down ? Color.FromArgb(120, 120, 120) : Color.FromArgb(70, 140, 220);
                    using (SolidBrush b = new SolidBrush(sc)) g.FillRectangle(b, sx + 190f + k * 22f, y + 1f, 16f, 12f);
                }
                if (down > 0) using (SolidBrush b = new SolidBrush(Pal.Red)) g.DrawString(down + " DOWN", look.Tiny, b, sx + 330f, y + 1f);
            }
            // the team of the one on display 1
            float ty2 = ay + 20f + row * 20f + 14f;
            if (fo != null && ty2 < H - 120f)
            {
                using (SolidBrush b = new SolidBrush(Pal.Green)) g.DrawString("ITS UNITS", look.Tiny, b, sx + 14f, ty2);
                int shown = 0;
                foreach (FieldAsset a in fo.Team)
                {
                    if (ty2 + 20f + shown * 18f > H - 70f) break;
                    using (SolidBrush b = new SolidBrush(Pal.Blue)) g.DrawString(a.Id + "  " + a.Status, look.Small, b, sx + 14f, ty2 + 20f + shown * 18f);
                    shown++;
                }
                if (fo.Team.Count == 0) using (SolidBrush b = new SolidBrush(Pal.Muted)) g.DrawString(fo.State <= 2 ? "NONE DISPATCHED YET" : "NONE FREE", look.Small, b, sx + 14f, ty2 + 20f);
            }
        }

        static readonly DateTime Started = DateTime.UtcNow;
        public static double Now() { return (DateTime.UtcNow - Started).TotalSeconds; }
    }
}
