// One pane that is not a terminal: a machine watching a street, picking people out one by one, putting a number on each, and
// sorting them (irrelevant, relevant, threat), like the Machine in Person of Interest. All the people, names and numbers are made up.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;

namespace HackerLock
{
    interface IPainter
    {
        void Size(int w, int h);
        void Step(double dt);
        void Draw(Graphics g, int w, int h);
    }

    class Analysis : IPainter
    {
        class Person
        {
            public float X, Y, Dx, Dy, Sp;
            public bool Car;
            public int Cls = -1;                 // -1 not looked at yet, 0 irrelevant, 1 relevant, 2 threat
            public string Id, Name, Flag;
            public int Age;
            public float[] Score = new float[5];
            public int Grid;
            public double ClsT;
        }

        static readonly string[] First = { "MARCUS", "ELENA", "DOMINIC", "SOFIA", "KENJI", "AMARA", "LUCAS", "NADIA", "VIKTOR", "IRENE", "TOMAS", "LEILA", "RAFAEL", "MEI", "JONAS", "AIDA", "PETER", "YUKI", "OMAR", "HANNA", "CARLOS", "PRIYA", "DANIEL", "ANNA", "KOFI", "SARAH", "LUKAS", "ZOE", "HASSAN", "INGRID", "ARJUN", "CLAIRE", "MATEO", "FATIMA", "NOAH", "ELISE" };
        static readonly string[] Last = { "VARGA", "OKAFOR", "MORENO", "HALLORAN", "TANAKA", "BRANDT", "SOUZA", "KOVAC", "ADEYEMI", "LINDQVIST", "REYES", "ARDEN", "FISCHER", "NOVAK", "CHEN", "ROSSI", "DUBOIS", "KHAN", "MULLER", "PATEL", "GARCIA", "SMITH", "NASSER", "ANDERSSON", "KIM", "WEBER", "COSTA", "MEYER", "BIANCHI", "OTIENO", "SHARMA", "LOPEZ" };
        static readonly string[] Flags = { "LINKED TO 2 OPEN CASES", "ON A WATCH LIST", "TRAVEL PATTERN CHANGED", "MEETING A KNOWN THREAT", "CARRYING A WEAPON", "OUTSTANDING WARRANT", "BURNER PHONE SEEN" };
        static readonly string[] ClsName = { "IRRELEVANT", "RELEVANT", "THREAT" };
        static readonly string[] Rows = { "FACE MATCH", "GAIT", "DEVICE", "SOCIAL GRAPH", "HISTORY" };

        readonly Random rnd = new Random(Guid.NewGuid().GetHashCode());
        readonly List<Person> people = new List<Person>();
        readonly List<string> log = new List<string>();
        readonly List<int> logCls = new List<int>();
        Bitmap map; int mapW, mapH;
        float sp;                                  // street spacing
        double t, nextScan = 1.0, nextAuto = 0.5, scanT0 = -100;
        Person sel; int selCls; double scanDur = 3.2, holdDur = 2.4;
        long classified = 18442113L;
        int relevant = 1203, threats = 41;
        Font small, mid, big;
        int fh = -1;

        public Analysis() { }

        public void Size(int w, int h)
        {
            Fonts(h);
            Build((int)(w * 0.62f), h - (small.Height + 10));
        }

        string NewId() { return rnd.Next(1000, 9999) + " " + rnd.Next(1000, 9999) + " " + rnd.Next(1000, 9999); }

        void Fonts(int h)
        {
            if (fh == h) return;
            fh = h;
            int s = Math.Max(12, h / 46);
            small = new Font("Consolas", s, FontStyle.Regular, GraphicsUnit.Pixel);
            mid = new Font("Consolas", s * 3 / 2, FontStyle.Regular, GraphicsUnit.Pixel);
            big = new Font("Consolas", s * 5 / 2, FontStyle.Bold, GraphicsUnit.Pixel);
        }

        void Build(int mw, int mh)
        {
            mapW = mw; mapH = mh;
            sp = Math.Max(70f, mh / 7f);
            if (map != null) map.Dispose();
            map = new Bitmap(mw, mh);
            using (Graphics g = Graphics.FromImage(map))
            {
                g.Clear(Color.FromArgb(7, 11, 15));
                Random r = new Random(7);
                float road = sp * 0.22f;
                for (float x = 0; x < mw; x += sp)
                    for (float y = 0; y < mh; y += sp)
                    {
                        RectangleF b = new RectangleF(x + road / 2f, y + road / 2f, sp - road, sp - road);
                        using (SolidBrush br = new SolidBrush(Color.FromArgb(20, 28, 36))) g.FillRectangle(br, b);
                        for (int k = 0; k < 4; k++)
                        {
                            float bw = b.Width * (0.25f + (float)r.NextDouble() * 0.3f), bh = b.Height * (0.25f + (float)r.NextDouble() * 0.3f);
                            float bx = b.X + 3 + (float)r.NextDouble() * (b.Width - bw - 6), by = b.Y + 3 + (float)r.NextDouble() * (b.Height - bh - 6);
                            int c = 30 + r.Next(18);
                            using (SolidBrush br = new SolidBrush(Color.FromArgb(c, c + 7, c + 14))) g.FillRectangle(br, bx, by, bw, bh);
                        }
                    }
                using (Pen p = new Pen(Color.FromArgb(40, 70, 90, 110), 1f))
                {
                    p.DashStyle = DashStyle.Dash;
                    for (float x = 0; x < mw; x += sp) g.DrawLine(p, x, 0, x, mh);
                    for (float y = 0; y < mh; y += sp) g.DrawLine(p, 0, y, mw, y);
                }
            }
            people.Clear();
            for (int i = 0; i < 34; i++) people.Add(NewPerson(false));
            for (int i = 0; i < 8; i++) people.Add(NewPerson(true));
        }

        Person NewPerson(bool car)
        {
            Person p = new Person();
            p.Car = car; p.Sp = car ? 70f + (float)rnd.NextDouble() * 50f : 12f + (float)rnd.NextDouble() * 9f;
            bool vert = rnd.Next(2) == 0; float sgn = rnd.Next(2) == 0 ? 1f : -1f;
            int lines = vert ? Math.Max(1, (int)(mapW / sp)) : Math.Max(1, (int)(mapH / sp));
            float lane = rnd.Next(lines) * sp + (car ? (sgn > 0 ? 3f : -3f) : (rnd.Next(2) == 0 ? 7f : -7f));
            if (vert) { p.X = lane; p.Y = (float)rnd.NextDouble() * mapH; p.Dy = sgn; }
            else { p.Y = lane; p.X = (float)rnd.NextDouble() * mapW; p.Dx = sgn; }
            p.Id = NewId(); p.Name = First[rnd.Next(First.Length)] + " " + Last[rnd.Next(Last.Length)]; p.Age = rnd.Next(18, 83);
            p.Grid = rnd.Next(1, 9);
            return p;
        }

        public void Step(double dt)
        {
            t += dt;
            if (map == null) return;
            foreach (Person p in people)
            {
                float ox = p.X, oy = p.Y;
                p.X += p.Dx * p.Sp * (float)dt; p.Y += p.Dy * p.Sp * (float)dt;
                if (p.X < -8 || p.X > mapW + 8 || p.Y < -8 || p.Y > mapH + 8) { p.Dx = -p.Dx; p.Dy = -p.Dy; p.X = Math.Max(-8, Math.Min(mapW + 8, p.X)); p.Y = Math.Max(-8, Math.Min(mapH + 8, p.Y)); }
                // at a crossing now and then turn into the other street
                if (p.Dy != 0 && (int)Math.Floor(oy / sp) != (int)Math.Floor(p.Y / sp) && rnd.NextDouble() < 0.3)
                {
                    float row = (float)Math.Round(p.Y / sp) * sp;
                    p.Y = row + (p.Car ? (p.Dx >= 0 ? 3f : -3f) : 7f); p.Dx = rnd.Next(2) == 0 ? 1f : -1f; p.Dy = 0;
                }
                else if (p.Dx != 0 && (int)Math.Floor(ox / sp) != (int)Math.Floor(p.X / sp) && rnd.NextDouble() < 0.3)
                {
                    float col = (float)Math.Round(p.X / sp) * sp;
                    p.X = col + (p.Car ? (p.Dy >= 0 ? 3f : -3f) : 7f); p.Dy = rnd.Next(2) == 0 ? 1f : -1f; p.Dx = 0;
                }
            }
            // somebody is picked out and looked at closely
            if (sel == null && t >= nextScan)
            {
                List<Person> open = new List<Person>();
                foreach (Person p in people) if (p.Cls < 0 && !p.Car) open.Add(p);
                if (open.Count > 0)
                {
                    sel = open[rnd.Next(open.Count)]; scanT0 = t;
                    double r = rnd.NextDouble(); selCls = r < 0.86 ? 0 : r < 0.96 ? 1 : 2;
                    sel.Flag = Flags[rnd.Next(Flags.Length)];
                    for (int i = 0; i < 5; i++) sel.Score[i] = selCls == 0 ? 0.35f + (float)rnd.NextDouble() * 0.6f : 0.6f + (float)rnd.NextDouble() * 0.39f;
                }
            }
            if (sel != null && t - scanT0 > scanDur + holdDur)
            {
                sel = null; nextScan = t + 0.1 + rnd.NextDouble() * 0.4;
            }
            if (sel != null && sel.Cls < 0 && t - scanT0 >= scanDur) Classify(sel, selCls);
            // everybody else is sorted in the background
            if (t >= nextAuto)
            {
                nextAuto = t + 0.35 + rnd.NextDouble() * 0.7;
                List<Person> open = new List<Person>();
                foreach (Person p in people) if (p.Cls < 0 && p != sel) open.Add(p);
                if (open.Count > 0) { double r = rnd.NextDouble(); Classify(open[rnd.Next(open.Count)], r < 0.9 ? 0 : r < 0.98 ? 1 : 2); }
            }
            classified += (long)(dt * (2200 + rnd.Next(2400)));
            // people who have been sorted are replaced after a while
            if (rnd.NextDouble() < dt * 0.6)
            {
                int i = rnd.Next(people.Count);
                if (people[i].Cls >= 0 && people[i] != sel) people[i] = NewPerson(people[i].Car);
            }
        }

        void Classify(Person p, int cls)
        {
            p.Cls = cls; p.ClsT = t;
            if (cls == 1) relevant++; else if (cls == 2) threats++;
            log.Add(DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture) + "  " + p.Id + "  " + ClsName[cls]); logCls.Add(cls);
            if (log.Count > 40) { log.RemoveAt(0); logCls.RemoveAt(0); }
            classified++;
        }

        static Color ColorOf(int c, int a)
        {
            return c == 2 ? Color.FromArgb(a, 235, 58, 58) : c == 1 ? Color.FromArgb(a, 255, 206, 40) : Color.FromArgb(a, 214, 224, 234);
        }

        static void Brackets(Graphics g, Pen p, float x, float y, float h)
        {
            float k = Math.Max(2.5f, h * 0.5f);
            g.DrawLines(p, new PointF[] { new PointF(x - h, y - h + k), new PointF(x - h, y - h), new PointF(x - h + k, y - h) });
            g.DrawLines(p, new PointF[] { new PointF(x + h - k, y - h), new PointF(x + h, y - h), new PointF(x + h, y - h + k) });
            g.DrawLines(p, new PointF[] { new PointF(x - h, y + h - k), new PointF(x - h, y + h), new PointF(x - h + k, y + h) });
            g.DrawLines(p, new PointF[] { new PointF(x + h - k, y + h), new PointF(x + h, y + h), new PointF(x + h, y + h - k) });
        }

        public void Draw(Graphics g, int w, int h)
        {
            Fonts(h);
            int headH = small.Height + 10;
            int mw = (int)(w * 0.62f), mh = h - headH;
            if (map == null || mapW != mw || mapH != mh) Build(mw, mh);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.FromArgb(7, 11, 15));
            StringFormat sf = StringFormat.GenericTypographic;
            // header
            using (SolidBrush b = new SolidBrush(Color.FromArgb(120, 255, 160))) g.DrawString("THE MACHINE  //  ANALYSIS", small, b, 6, 4, sf);
            string cam = "CAM 0412  " + DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
            SizeF cs = g.MeasureString(cam, small, 10000, sf);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(150, 172, 192))) g.DrawString(cam, small, b, w - cs.Width - 8, 4, sf);
            using (Pen p = new Pen(Color.FromArgb(60, 90, 120, 110), 1f)) g.DrawLine(p, 0, headH - 2, w, headH - 2);

            // the street
            GraphicsState st = g.Save();
            g.TranslateTransform(0, headH);
            g.DrawImageUnscaled(map, 0, 0);
            // a slow scan line
            float sy = (float)((t * 70.0) % (mh + 120)) - 60f;
            using (LinearGradientBrush lb = new LinearGradientBrush(new RectangleF(0, sy - 30, mw, 60), Color.FromArgb(0, 90, 255, 150), Color.FromArgb(30, 90, 255, 150), LinearGradientMode.Vertical))
            { ColorBlend cb = new ColorBlend(3); cb.Colors = new Color[] { Color.FromArgb(0, 90, 255, 150), Color.FromArgb(34, 90, 255, 150), Color.FromArgb(0, 90, 255, 150) }; cb.Positions = new float[] { 0f, 0.5f, 1f }; lb.InterpolationColors = cb; g.FillRectangle(lb, 0, sy - 30, mw, 60); }
            int inView = 0;
            using (SolidBrush person = new SolidBrush(Color.FromArgb(235, 232, 240, 255)))
            using (SolidBrush carB = new SolidBrush(Color.FromArgb(200, 190, 200, 214)))
            {
                foreach (Person p in people)
                {
                    if (p.X < 0 || p.Y < 0 || p.X > mw || p.Y > mh) continue;
                    inView++;
                    if (p.Car)
                    {
                        float lx = p.Dx != 0 ? 4.5f : 2.2f, ly = p.Dy != 0 ? 4.5f : 2.2f;
                        g.FillRectangle(carB, p.X - lx, p.Y - ly, lx * 2, ly * 2);
                    }
                    else g.FillEllipse(person, p.X - 2.2f, p.Y - 2.2f, 4.4f, 4.4f);
                    float bh = p.Car ? 8.5f : 6.5f;
                    int cls = p.Cls;
                    using (Pen pen = new Pen(cls < 0 ? Color.FromArgb(70, 200, 210, 220) : ColorOf(cls, cls == 0 ? 120 : 235), cls >= 1 ? 1.5f : 1f)) Brackets(g, pen, p.X, p.Y, bh);
                    if (cls >= 1 && p != sel && t - p.ClsT < 7.0)
                        using (SolidBrush b = new SolidBrush(ColorOf(cls, 220))) g.DrawString(p.Id + "  " + ClsName[cls], small, b, p.X + 11, p.Y - small.Height / 2f, sf);
                }
            }
            // the one being looked at
            double ph = sel != null ? t - scanT0 : 0;
            if (sel != null)
            {
                float k = (float)Math.Min(1.0, ph / 0.8);
                float hh = 70f - 58f * k * k * (3f - 2f * k) / 1f * 1f; if (hh < 12f) hh = 12f;
                Color c = sel.Cls >= 0 ? ColorOf(sel.Cls, 255) : Color.FromArgb(255, 120, 255, 170);
                using (Pen pen = new Pen(c, 1.8f))
                {
                    Brackets(g, pen, sel.X, sel.Y, hh);
                    g.DrawLine(pen, sel.X - hh - 24, sel.Y, sel.X - hh - 4, sel.Y); g.DrawLine(pen, sel.X + hh + 4, sel.Y, sel.X + hh + 24, sel.Y);
                    g.DrawLine(pen, sel.X, sel.Y - hh - 24, sel.X, sel.Y - hh - 4); g.DrawLine(pen, sel.X, sel.Y + hh + 4, sel.X, sel.Y + hh + 24);
                }
                string tag = sel.Cls >= 0 ? sel.Id + "  " + ClsName[sel.Cls] : "ANALYSING  " + (int)Math.Min(99.0, ph / scanDur * 100.0) + "%";
                SizeF ts = g.MeasureString(tag, small, 10000, sf);
                float tx = Math.Min(sel.X + hh + 8, mw - ts.Width - 4), ty = Math.Max(2f, sel.Y - hh - small.Height - 2);
                using (SolidBrush bg = new SolidBrush(Color.FromArgb(190, 0, 0, 0))) g.FillRectangle(bg, tx - 2, ty - 1, ts.Width + 4, small.Height + 2);
                using (SolidBrush b = new SolidBrush(c)) g.DrawString(tag, small, b, tx, ty, sf);
            }
            g.Restore(st);

            // the right column: the file on the one being looked at, counters, and what has been sorted
            float cx = mw + 14, cw = w - cx - 8, y = headH + 6;
            using (Pen p = new Pen(Color.FromArgb(60, 90, 120, 110), 1f)) g.DrawLine(p, mw + 4, headH, mw + 4, h);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(150, 172, 192))) g.DrawString("IN VIEW " + inView + "    CLASSIFIED " + classified.ToString("N0", CultureInfo.InvariantCulture), small, b, cx, y, sf);
            y += small.Height + 4;
            using (SolidBrush b = new SolidBrush(Color.FromArgb(255, 206, 40))) g.DrawString("RELEVANT " + relevant.ToString("N0", CultureInfo.InvariantCulture), small, b, cx, y, sf);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(235, 58, 58))) g.DrawString("THREATS " + threats, small, b, cx + cw * 0.55f, y, sf);
            y += small.Height + 10;
            if (sel != null)
            {
                Color c = sel.Cls >= 0 ? ColorOf(sel.Cls, 255) : Color.FromArgb(255, 120, 255, 170);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(255, 120, 255, 170))) g.DrawString("SUBJECT", small, b, cx, y, sf);
                y += small.Height + 2;
                using (SolidBrush b = new SolidBrush(c)) g.DrawString(sel.Id, mid, b, cx, y, sf);
                y += mid.Height + 4;
                double a = Math.Min(1.0, ph / scanDur);
                string[] kv = { "NAME      " + (a > 0.2 ? sel.Name : "........"), "AGE       " + (a > 0.3 ? sel.Age.ToString() : "..") + "     GRID  " + (a > 0.3 ? "D" + sel.Grid : "..") };
                foreach (string line in kv) { using (SolidBrush b = new SolidBrush(Color.FromArgb(222, 228, 234))) g.DrawString(line, small, b, cx, y, sf); y += small.Height + 3; }
                for (int i = 0; i < 5; i++)
                {
                    double fi = Math.Max(0.0, Math.Min(1.0, (a - 0.25 - i * 0.12) / 0.2));
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(150, 172, 192))) g.DrawString(Rows[i], small, b, cx, y, sf);
                    float bx = cx + cw * 0.46f, bw = cw * 0.38f, v = sel.Score[i] * (float)fi;
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(50, 255, 255, 255))) g.FillRectangle(b, bx, y + 2, bw, small.Height - 4);
                    using (SolidBrush b = new SolidBrush(sel.Cls >= 1 && fi >= 1 ? ColorOf(sel.Cls, 255) : Color.FromArgb(255, 120, 255, 170))) g.FillRectangle(b, bx, y + 2, bw * v, small.Height - 4);
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(222, 228, 234))) g.DrawString((v * 100f).ToString("0", CultureInfo.InvariantCulture) + "%", small, b, bx + bw + 6, y, sf);
                    y += small.Height + 3;
                }
                y += 4;
                if (sel.Cls >= 0)
                {
                    string extra = sel.Cls >= 1 ? sel.Flag : "NO RECORD";
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(222, 228, 234))) g.DrawString(extra, small, b, cx, y, sf);
                    y += small.Height + 4;
                    using (SolidBrush b = new SolidBrush(c)) g.DrawString(ClsName[sel.Cls], mid, b, cx, y, sf);
                    y += mid.Height + 4;
                }
                else
                {
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(120, 255, 170))) g.DrawString("COMPARING  " + new string('.', 1 + (int)(t * 4) % 4), small, b, cx, y, sf);
                    y += small.Height + mid.Height + 8;
                }
            }
            else
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(150, 172, 192))) g.DrawString("SCANNING THE STREET", small, b, cx, y, sf);
                y += small.Height * 6;
            }
            // what has been sorted, newest on top
            y += 6;
            using (SolidBrush b = new SolidBrush(Color.FromArgb(120, 255, 160))) g.DrawString("SORTED", small, b, cx, y, sf);
            y += small.Height + 3;
            for (int i = log.Count - 1; i >= 0 && y < h - small.Height; i--)
            {
                using (SolidBrush b = new SolidBrush(ColorOf(logCls[i], logCls[i] == 0 ? 170 : 255))) g.DrawString(log[i], small, b, cx, y, sf);
                y += small.Height + 1;
            }
        }
    }
}
