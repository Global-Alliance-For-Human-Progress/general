// Hacker Lock only: the graph as the Machine's brain. Numbers are neurons inside a brain, fed by data
// hubs (cameras, cell towers, transit and so on) around a core. The Machine picks out a threat, traces
// it back to the core, works out a response and sends assets along the network to neutralise it.
// It plugs into the shared SaverForm through partial methods.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;

namespace Lock
{
    // A pulse of activity travelling along one link, and on along the next ones (a neuron firing).
    class Spark
    {
        public int A, B, Hops;
        public float T, Len;
        public float V;   // pixels per frame
    }

    // An asset on its way through the network to a threat, or back home.
    class Agent
    {
        public string Label;
        public int Home;
        public List<int> Path = new List<int>();
        public float T, V;   // position along the path (in links) and speed in links per frame
        public bool Returning, Arrived, Gone;
    }

    // One threat from the moment the Machine flags it until it is dealt with.
    class Incident
    {
        public int Subject, Stage;   // 0 tracing, 1 calculating response, 2 assets en route, 3 neutralising, 4 neutralised
        public DateTime StageStart;
        public string Kind, Sector;
        public double Conf;
        public bool Recruit;
        public float Pct;            // how far the neutralising has got, 0..1
        public List<int> Trace;      // the way from the threat back to the core
        public List<Agent> Agents = new List<Agent>();
    }

    partial class SaverForm
    {
        static readonly string[] ThreatKinds = {
            "VIOLENT CRIME IN PROGRESS", "ARMED ROBBERY PLANNED", "CONTRACT KILLING PLOT", "TERRORIST CELL ACTIVE", "HOSTAGE SITUATION",
            "BOMB THREAT", "KIDNAPPING IN PROGRESS", "ASSASSINATION ATTEMPT", "ARMS DEAL", "CYBER INTRUSION"
        };
        static readonly string[] StageText = { "TRACING SOURCE", "CALCULATING RESPONSE", "ASSETS EN ROUTE", "NEUTRALIZING", "NEUTRALIZED" };
        // the shape of a brain from the side, as fractions of its width and height (clockwise from the front)
        static readonly float[][] BrainShape = {
            new[] {0.02f, 0.52f}, new[] {0.04f, 0.40f}, new[] {0.09f, 0.28f}, new[] {0.17f, 0.17f}, new[] {0.28f, 0.09f}, new[] {0.40f, 0.05f},
            new[] {0.52f, 0.04f}, new[] {0.64f, 0.07f}, new[] {0.76f, 0.13f}, new[] {0.86f, 0.23f}, new[] {0.93f, 0.34f}, new[] {0.97f, 0.46f},
            new[] {0.95f, 0.56f}, new[] {0.90f, 0.62f}, new[] {0.93f, 0.70f}, new[] {0.88f, 0.78f}, new[] {0.78f, 0.82f}, new[] {0.70f, 0.78f},
            new[] {0.66f, 0.72f}, new[] {0.60f, 0.79f}, new[] {0.595f, 0.90f}, new[] {0.57f, 0.945f}, new[] {0.545f, 0.89f}, new[] {0.53f, 0.75f},
            new[] {0.44f, 0.70f}, new[] {0.34f, 0.74f}, new[] {0.24f, 0.70f}, new[] {0.14f, 0.66f}, new[] {0.07f, 0.60f}
        };
        // where the data hubs sit in the brain
        static readonly float[][] HubSpots = {
            new[] {0.17f, 0.45f}, new[] {0.30f, 0.22f}, new[] {0.52f, 0.16f}, new[] {0.74f, 0.22f},
            new[] {0.87f, 0.44f}, new[] {0.80f, 0.66f}, new[] {0.28f, 0.62f}, new[] {0.40f, 0.40f}
        };

        GraphicsPath brainPath;
        RectangleF brainBox;
        readonly List<PointF[]> brainFolds = new List<PointF[]>();
        readonly List<Spark> sparks = new List<Spark>();
        readonly List<Incident> incidents = new List<Incident>();
        readonly List<Agent> agents = new List<Agent>();
        readonly List<int> busyAssets = new List<int>();
        DateTime nextIncident, nextNumber;
        int maxIncidents, sparkTarget, resolved, numbersToday;
        long analyzed;

        // ------------------------------------------------------------------ building the brain

        PointF BrainPoint(float fx, float fy)
        {
            return new PointF(brainBox.X + fx * brainBox.Width, brainBox.Y + fy * brainBox.Height);
        }

        PointF RandomInBrain()
        {
            PointF p = BrainPoint(0.5f, 0.5f);
            for (int i = 0; i < 300; i++)
            {
                p = new PointF(brainBox.X + (float)rnd.NextDouble() * brainBox.Width, brainBox.Y + (float)rnd.NextDouble() * brainBox.Height);
                if (brainPath.IsVisible(p)) break;
            }
            return p;
        }

        // inside the brain with a little room to spare from the outline
        bool WellInside(PointF p, float margin)
        {
            return brainPath.IsVisible(p) && brainPath.IsVisible(p.X + margin, p.Y) && brainPath.IsVisible(p.X - margin, p.Y)
                && brainPath.IsVisible(p.X, p.Y + margin) && brainPath.IsVisible(p.X, p.Y - margin);
        }

        static float Gap(float ax, float ay, float bx, float by)
        {
            float dx = ax - bx, dy = ay - by;
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        partial void BuildBrain(bool main)
        {
            sparks.Clear(); incidents.Clear(); agents.Clear(); busyAssets.Clear();
            DateTime now = DateTime.UtcNow;
            nextIncident = now.AddSeconds(2.5);
            nextNumber = now.AddSeconds(rnd.Next(3, 7));
            maxIncidents = main ? 1 : 2;
            sparkTarget = main ? 16 : 34;
            resolved = rnd.Next(30, 90); numbersToday = rnd.Next(8, 40);
            analyzed = 4800000 + rnd.Next(0, 90000);

            float regionW = gx1 - gx0, regionH = Height - 215 - 104;
            float bw = Math.Min(regionW, regionH * 1.55f) * 0.97f, bh = bw / 1.55f;
            brainBox = new RectangleF(gx0 + (regionW - bw) / 2f, 104 + (regionH - bh) / 2f, bw, bh);
            PointF[] outline = new PointF[BrainShape.Length];
            for (int i = 0; i < outline.Length; i++) outline[i] = BrainPoint(BrainShape[i][0], BrainShape[i][1]);
            if (brainPath != null) brainPath.Dispose();
            brainPath = new GraphicsPath();
            brainPath.AddClosedCurve(outline, 0.45f);

            // the folds of the brain
            brainFolds.Clear();
            for (int f = 0; f < 28; f++)
            {
                PointF p = RandomInBrain();
                double ang = rnd.NextDouble() * 6.28;
                List<PointF> l = new List<PointF>();
                l.Add(p);
                for (int k = 0; k < 8; k++)
                {
                    ang += (rnd.NextDouble() - 0.5) * 1.5;
                    p = new PointF(p.X + (float)Math.Cos(ang) * bw * 0.035f, p.Y + (float)Math.Sin(ang) * bw * 0.035f);
                    if (!brainPath.IsVisible(p)) break;
                    l.Add(p);
                }
                if (l.Count >= 3) brainFolds.Add(l.ToArray());
            }

            // the core, and the hubs that feed it
            PointF cp = BrainPoint(0.56f, 0.50f);
            Subject core = NewHub(2, "THE MACHINE", Theme.Pale, cp.X, cp.Y);
            core.BX = cp.X; core.BY = cp.Y;
            subjects.Add(core);
            List<int> placed = new List<int>();
            placed.Add(0);
            for (int i = 0; i < HubSpots.Length; i++)
            {
                PointF hp = BrainPoint(HubSpots[i][0], HubSpots[i][1]);
                for (int k = 0; k < 12 && !WellInside(hp, 10f); k++) hp = new PointF(hp.X + (cp.X - hp.X) * 0.1f, hp.Y + (cp.Y - hp.Y) * 0.1f);
                string name = i < theme.Channels.Length ? theme.Channels[i] : "SOURCE " + (i + 1);
                Subject hub = NewHub(1, name, Color.FromArgb(190, 210, 230), hp.X, hp.Y);
                hub.BX = hp.X; hub.BY = hp.Y; hub.Ph = (float)(rnd.NextDouble() * 6.28);
                subjects.Add(hub);
                int hi = subjects.Count - 1;
                AddEdge(hi, 0);
                // each hub also reaches its nearest earlier hub, so the hubs form a web round the core
                int near = -1; float nd = float.MaxValue;
                foreach (int q in placed)
                {
                    if (q == 0) continue;
                    float d = Gap(hp.X, hp.Y, subjects[q].BX, subjects[q].BY);
                    if (d < nd) { nd = d; near = q; }
                }
                if (near >= 0) AddEdge(hi, near);
                placed.Add(hi);
            }
            int hubEnd = subjects.Count;

            // the numbers, spread through the brain
            int target = main ? 48 : 96;
            float spacing = (float)Math.Sqrt(bw * bh * 0.6f / target) * 0.95f;
            List<PointF> pts = new List<PointF>();
            for (int tries = 0; pts.Count < target && tries < 9000; tries++)
            {
                if (tries > 0 && tries % 900 == 0) spacing *= 0.92f;
                PointF p = RandomInBrain();
                if (!WellInside(p, 9f)) continue;
                bool ok = true;
                for (int i = 0; i < hubEnd && ok; i++) if (Gap(p.X, p.Y, subjects[i].BX, subjects[i].BY) < spacing * 1.1f) ok = false;
                foreach (PointF q in pts) if (ok && Gap(p.X, p.Y, q.X, q.Y) < spacing) { ok = false; break; }
                if (ok) pts.Add(p);
            }
            // closest to a hub first, so the web grows out from the hubs
            pts.Sort(delegate (PointF a, PointF b) { return NearestHubGap(a).CompareTo(NearestHubGap(b)); });
            foreach (PointF p in pts)
            {
                Subject s = NewLeaf(p.X, p.Y);
                s.BX = p.X; s.BY = p.Y; s.Ph = (float)(rnd.NextDouble() * 6.28);
                int roll = rnd.Next(100);
                s.Cat = roll < 78 ? 0 : roll < 90 ? 1 : 3;
                s.Timer = rnd.Next(200, 900);
                subjects.Add(s);
                int si = subjects.Count - 1;
                int best = 0, second = -1; float bd = float.MaxValue, sd = float.MaxValue;
                foreach (int q in placed)
                {
                    float d = Gap(p.X, p.Y, subjects[q].BX, subjects[q].BY);
                    if (d < bd) { sd = bd; second = best; bd = d; best = q; }
                    else if (d < sd) { sd = d; second = q; }
                }
                AddEdge(si, best);
                if (second >= 0 && sd < bd * 1.6f && rnd.Next(100) < 70) AddEdge(si, second);
                placed.Add(si);
            }
            // enough assets to send out
            int assetsWanted = main ? 4 : 8, have = 0;
            foreach (Subject s in subjects) if (s.Kind == 0 && s.Cat == 3) have++;
            for (int i = hubEnd; i < subjects.Count && have < assetsWanted; i++)
                if (subjects[i].Cat == 0 && rnd.Next(5) == 0) { subjects[i].Cat = 3; have++; }
        }

        float NearestHubGap(PointF p)
        {
            float best = float.MaxValue;
            for (int i = 0; i < 9 && i < subjects.Count; i++) best = Math.Min(best, Gap(p.X, p.Y, subjects[i].BX, subjects[i].BY));
            return best;
        }

        // ------------------------------------------------------------------ finding a way through the network

        List<int> NetPath(int from, int to)
        {
            int n = subjects.Count;
            int[] prev = new int[n];
            for (int i = 0; i < n; i++) prev[i] = -2;
            Queue<int> q = new Queue<int>();
            prev[from] = -1; q.Enqueue(from);
            while (q.Count > 0)
            {
                int u = q.Dequeue();
                if (u == to) break;
                foreach (int v in subjects[u].Links) if (prev[v] == -2) { prev[v] = u; q.Enqueue(v); }
            }
            if (prev[to] == -2) return null;
            List<int> path = new List<int>();
            for (int v = to; v != -1; v = prev[v]) path.Add(v);
            path.Reverse();
            return path;
        }

        PointF OnPath(List<int> path, float t)
        {
            int i = (int)Math.Floor(t);
            if (i >= path.Count - 1) return new PointF(subjects[path[path.Count - 1]].X, subjects[path[path.Count - 1]].Y);
            if (i < 0) i = 0;
            float f = t - i;
            Subject a = subjects[path[i]], b = subjects[path[i + 1]];
            return new PointF(a.X + (b.X - a.X) * f, a.Y + (b.Y - a.Y) * f);
        }

        bool InIncident(int idx)
        {
            foreach (Incident inc in incidents) if (inc.Subject == idx) return true;
            return false;
        }

        // ------------------------------------------------------------------ one step of the brain

        partial void StepBrain()
        {
            DateTime now = DateTime.UtcNow;
            double t = (now - started).TotalSeconds;
            analyzed += rnd.Next(300, 1800);
            for (int i = 0; i < subjects.Count; i++)
            {
                Subject s = subjects[i];
                if (s.Kind != 2)
                {
                    s.X = s.BX + (float)Math.Sin(t * 0.35 + s.Ph * 1.3) * 2f;
                    s.Y = s.BY + (float)Math.Cos(t * 0.3 + s.Ph) * 2f;
                }
                if (s.Flash > 0) s.Flash--;
                // numbers drift between irrelevant and relevant; threats and assets only change through what the Machine does
                if (s.Kind == 0 && s.Cat < 2 && --s.Timer <= 0)
                {
                    s.Timer = rnd.Next(300, 900);
                    int old = s.Cat;
                    s.Cat = s.Cat == 0 ? (rnd.Next(100) < 10 ? 1 : 0) : (rnd.Next(100) < 70 ? 0 : 1);
                    if (s.Cat != old) { s.Flash = 22; if (rnd.Next(3) == 0) lines.AddRange(theme.EventLines(rnd, s.Cat, s.Name)); }
                }
            }
            StepSparks();
            if (now >= nextNumber) { NumberReceived(); nextNumber = now.AddSeconds(rnd.Next(4, 11)); }
            if (incidents.Count < maxIncidents && now >= nextIncident)
                nextIncident = NewIncident(now) ? now.AddSeconds(rnd.Next(4, 10)) : now.AddSeconds(2);
            StepIncidents(now);
            StepAgents();
        }

        void StepSparks()
        {
            List<int[]> es = edges;
            while (sparks.Count < sparkTarget && es.Count > 0)
            {
                int[] e = es[rnd.Next(es.Count)];
                bool flip = rnd.Next(2) == 0;
                Spark sp = new Spark();
                sp.A = flip ? e[1] : e[0]; sp.B = flip ? e[0] : e[1];
                sp.Hops = rnd.Next(2, 6);
                sp.V = 1.5f + (float)rnd.NextDouble() * 2.5f;
                sp.Len = Gap(subjects[sp.A].X, subjects[sp.A].Y, subjects[sp.B].X, subjects[sp.B].Y) + 1f;
                sparks.Add(sp);
            }
            for (int i = sparks.Count - 1; i >= 0; i--)
            {
                Spark sp = sparks[i];
                sp.T += sp.V / sp.Len;
                if (sp.T < 1f) continue;
                Subject b = subjects[sp.B];
                sp.Hops--;
                if (sp.Hops <= 0 || b.Links.Count < 2) { sparks.RemoveAt(i); continue; }
                int next = b.Links[rnd.Next(b.Links.Count)];
                if (next == sp.A) next = b.Links[rnd.Next(b.Links.Count)];
                sp.A = sp.B; sp.B = next; sp.T = 0f;
                sp.Len = Gap(subjects[sp.A].X, subjects[sp.A].Y, subjects[sp.B].X, subjects[sp.B].Y) + 1f;
            }
        }

        // A new number arrives: an irrelevant one is replaced.
        void NumberReceived()
        {
            List<int> pool = new List<int>();
            for (int i = 0; i < subjects.Count; i++) if (subjects[i].Kind == 0 && subjects[i].Cat == 0 && !InIncident(i)) pool.Add(i);
            if (pool.Count == 0) return;
            Subject s = subjects[pool[rnd.Next(pool.Count)]];
            int cand;
            s.Id = -1;
            do cand = rnd.Next(1000, 9999); while (IdTaken(cand));
            s.Id = cand; s.Name = cand.ToString();
            s.Flash = 30;
            numbersToday++;
            lines.Add("[SYS] NUMBER RECEIVED " + rnd.Next(100, 999) + "-" + rnd.Next(10, 99) + "-" + rnd.Next(1000, 9999));
        }

        // ------------------------------------------------------------------ threats and the response

        bool NewIncident(DateTime now)
        {
            List<int> pool = new List<int>();
            for (int i = 0; i < subjects.Count; i++)
            {
                Subject s = subjects[i];
                if (s.Kind != 0 || s.Cat > 1 || InIncident(i)) continue;
                pool.Add(i);
                if (s.Cat == 1) { pool.Add(i); pool.Add(i); }   // relevant numbers are the likelier threats
            }
            if (pool.Count == 0) return false;
            int idx = pool[rnd.Next(pool.Count)];
            List<int> trace = NetPath(idx, 0);
            if (trace == null) return false;
            Subject sub = subjects[idx];
            sub.Cat = 2; sub.Flash = 40; sub.Timer = int.MaxValue / 2;
            Incident inc = new Incident();
            inc.Subject = idx; inc.Stage = 0; inc.StageStart = now;
            inc.Kind = ThreatKinds[rnd.Next(ThreatKinds.Length)];
            inc.Sector = "SECTOR " + rnd.Next(1, 40).ToString("00");
            inc.Conf = 91 + rnd.NextDouble() * 8.9;
            inc.Recruit = rnd.Next(100) < 25;
            inc.Trace = trace;
            incidents.Add(inc);
            lines.Add("[THR] SUBJECT " + sub.Name + " ASSESSED THREAT. PRIORITY HIGH");
            lines.Add("[THR] " + inc.Kind + ". CONFIDENCE " + inc.Conf.ToString("0.0", CultureInfo.InvariantCulture) + "%");
            return true;
        }

        static readonly double[] StageSecs = { 3.2, 2.6, 0, 7.0, 4.5 };

        void StepIncidents(DateTime now)
        {
            for (int i = incidents.Count - 1; i >= 0; i--)
            {
                Incident inc = incidents[i];
                Subject sub = subjects[inc.Subject];
                double el = (now - inc.StageStart).TotalSeconds;
                if (inc.Stage == 0 && el >= StageSecs[0])
                {
                    inc.Stage = 1; inc.StageStart = now;
                    lines.Add("[SYS] SOURCE OF " + sub.Name + " TRACED. CALCULATING RESPONSE");
                }
                else if (inc.Stage == 1 && el >= StageSecs[1])
                {
                    Dispatch(inc);
                    inc.Stage = 2; inc.StageStart = now;
                }
                else if (inc.Stage == 2)
                {
                    bool all = true;
                    foreach (Agent a in inc.Agents) if (!a.Arrived) all = false;
                    if (all)
                    {
                        inc.Stage = 3; inc.StageStart = now;
                        foreach (Agent a in inc.Agents) lines.Add("[AST] " + a.Label + " ON SITE. NEUTRALIZING " + sub.Name);
                    }
                }
                else if (inc.Stage == 3)
                {
                    inc.Pct = (float)Math.Min(1.0, el / StageSecs[3]);
                    if (el >= StageSecs[3])
                    {
                        inc.Stage = 4; inc.StageStart = now; inc.Pct = 1f;
                        sub.Flash = 40;
                        if (inc.Recruit)
                        {
                            sub.Cat = 3;
                            lines.Add("[AST] THREAT " + sub.Name + " NEUTRALIZED. SUBJECT RECRUITED AS ASSET");
                        }
                        else
                        {
                            sub.Cat = 0;
                            lines.Add("[AST] THREAT " + sub.Name + " NEUTRALIZED. ASSETS WITHDRAWING");
                            lines.Add("[SYS] SUBJECT " + sub.Name + " DOWNGRADED. IRRELEVANT");
                        }
                        sub.Timer = rnd.Next(400, 900);
                        foreach (Agent a in inc.Agents) a.Returning = true;
                        resolved++;
                    }
                }
                else if (inc.Stage == 4 && el >= StageSecs[4])
                {
                    incidents.RemoveAt(i);
                }
            }
        }

        // The Machine picks the nearest free assets and sends them along the network to the threat.
        void Dispatch(Incident inc)
        {
            Subject sub = subjects[inc.Subject];
            List<int> free = new List<int>();
            for (int i = 0; i < subjects.Count; i++) if (subjects[i].Kind == 0 && subjects[i].Cat == 3 && !busyAssets.Contains(i)) free.Add(i);
            free.Sort(delegate (int a, int b)
            {
                return Gap(subjects[a].X, subjects[a].Y, sub.X, sub.Y).CompareTo(Gap(subjects[b].X, subjects[b].Y, sub.X, sub.Y));
            });
            int want = 1 + (rnd.Next(100) < 55 ? 1 : 0) + (rnd.Next(100) < 20 ? 1 : 0);
            for (int k = 0; k < want; k++)
            {
                int home = k < free.Count ? free[k] : 0;
                List<int> path = NetPath(home, inc.Subject);
                if (path == null || path.Count < 2) continue;
                Agent a = new Agent();
                a.Home = home; a.Path = path;
                a.Label = "ASSET " + (home == 0 ? rnd.Next(1000, 9999).ToString() : subjects[home].Name);
                double secs = 9 + rnd.NextDouble() * 6;
                a.V = (float)((path.Count - 1) / (secs * 25.0));
                if (home != 0) busyAssets.Add(home);
                agents.Add(a); inc.Agents.Add(a);
                lines.Add("[AST] " + a.Label + " DISPATCHED TO " + sub.Name + ". ETA " + EtaText(a));
            }
            if (inc.Agents.Count == 0) lines.Add("[AST] NO ASSET IN RANGE. THREAT " + sub.Name + " ESCALATED");
        }

        // The show runs in minutes, the screensaver in seconds, so the time left is stretched.
        string EtaText(Agent a)
        {
            double secs = a.V <= 0 ? 0 : (a.Path.Count - 1 - a.T) / (a.V * 25.0) * 18.0;
            int s = (int)Math.Max(0, secs);
            return (s / 60).ToString("00") + ":" + (s % 60).ToString("00");
        }

        void StepAgents()
        {
            for (int i = agents.Count - 1; i >= 0; i--)
            {
                Agent a = agents[i];
                if (!a.Returning)
                {
                    a.T += a.V;
                    if (a.T >= a.Path.Count - 1) { a.T = a.Path.Count - 1; a.Arrived = true; }
                }
                else
                {
                    a.T -= a.V * 1.4f;
                    if (a.T <= 0f) { a.T = 0f; a.Gone = true; }
                }
                if (a.Gone) { busyAssets.Remove(a.Home); agents.RemoveAt(i); }
            }
        }

        partial void BrainStatus(Subject s, ref string text)
        {
            int idx = subjects.IndexOf(s);
            foreach (Incident inc in incidents)
            {
                if (inc.Subject != idx) continue;
                if (inc.Stage == 0) text = "TRACING";
                else if (inc.Stage == 1) text = "RESPONSE CALC";
                else if (inc.Stage == 2)
                {
                    string eta = "--:--";
                    foreach (Agent a in inc.Agents) if (!a.Arrived) { eta = EtaText(a); break; }
                    text = "AGENTS ETA " + eta;
                }
                else if (inc.Stage == 3) text = "NEUTRALIZING " + (int)(inc.Pct * 100) + "%";
                else text = "NEUTRALIZED";
                return;
            }
            if (s.Cat == 3 && busyAssets.Contains(idx)) text = "DEPLOYED";
        }

        // ------------------------------------------------------------------ drawing

        static Color StageColor(int stage)
        {
            return stage == 0 ? Theme.Red : stage == 1 ? Theme.Amber : stage < 4 ? Theme.Blue : Theme.Green;
        }

        partial void DrawBrain(Graphics g, float dim)
        {
            double t = (DateTime.UtcNow - started).TotalSeconds;
            Color pale = Theme.Pale;

            // the brain itself: body, folds, outline
            using (SolidBrush body = new SolidBrush(Color.FromArgb((int)(20 * dim + 8), 70, 100, 130)))
                g.FillPath(body, brainPath);
            using (Pen fold = new Pen(Color.FromArgb((int)(46 * dim + 12), 130, 170, 210), 1f))
            {
                g.SetClip(brainPath);
                foreach (PointF[] f in brainFolds) g.DrawCurve(fold, f, 0.5f);
                g.ResetClip();
            }
            using (Pen glow = new Pen(Color.FromArgb((int)(26 * dim + 6), pale), 7f))
                g.DrawPath(glow, brainPath);
            using (Pen outline = new Pen(Color.FromArgb((int)(120 * dim + 50), 150, 190, 230), 1.6f))
                g.DrawPath(outline, brainPath);

            // the synapses
            using (Pen link = new Pen(Color.FromArgb(60, pale), 1f))
                foreach (int[] e in edges)
                {
                    Subject a = subjects[e[0]], b = subjects[e[1]];
                    int top = Math.Max(a.Kind == 0 ? a.Cat : 0, b.Kind == 0 ? b.Cat : 0);
                    bool trunk = a.Kind != 0 && b.Kind != 0;
                    Color c = top == 2 ? Theme.Red : top == 1 ? Theme.Yellow : top == 3 ? Theme.Blue : pale;
                    int alpha = top == 2 ? 150 : top == 0 ? (trunk ? 70 : 34) : 70;
                    link.Color = Color.FromArgb((int)(alpha * dim + 8), c);
                    g.DrawLine(link, a.X, a.Y, b.X, b.Y);
                }

            // threats announce themselves: shock waves, and a red trace back to the core
            foreach (Incident inc in incidents) DrawIncidentUnder(g, inc, t);

            // activity firing through the network
            using (SolidBrush dot = new SolidBrush(Color.FromArgb(235, Color.White)))
            using (SolidBrush halo = new SolidBrush(Color.FromArgb(55, 190, 220, 255)))
            using (Pen tail = new Pen(Color.FromArgb(120, 200, 225, 255), 1.5f))
                foreach (Spark sp in sparks)
                {
                    Subject a = subjects[sp.A], b = subjects[sp.B];
                    float x = a.X + (b.X - a.X) * sp.T, y = a.Y + (b.Y - a.Y) * sp.T;
                    float dx = (b.X - a.X) / sp.Len, dy = (b.Y - a.Y) / sp.Len;
                    g.DrawLine(tail, x, y, x - dx * 12f, y - dy * 12f);
                    g.FillEllipse(halo, x - 4f, y - 4f, 8f, 8f);
                    g.FillEllipse(dot, x - 1.5f, y - 1.5f, 3f, 3f);
                }

            // the data hubs and the core
            for (int i = 0; i < subjects.Count; i++)
            {
                Subject s = subjects[i];
                if (s.Kind == 1)
                {
                    double pulse = 0.5 + 0.5 * Math.Sin(t * 1.6 + s.Ph);
                    using (Pen ring = new Pen(Color.FromArgb((int)((90 + 100 * pulse) * dim + 20), s.Brand), 1.5f))
                        g.DrawEllipse(ring, s.X - 8f, s.Y - 8f, 16f, 16f);
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(230, s.Brand)))
                    {
                        g.FillEllipse(b, s.X - 3.5f, s.Y - 3.5f, 7f, 7f);
                        g.DrawString(s.Name, look.Tiny, b, s.X + 11f, s.Y - 7f);
                    }
                }
            }
            DrawCore(g, dim, t);

            // the numbers
            for (int i = 0; i < subjects.Count; i++)
            {
                Subject s = subjects[i];
                if (s.Kind != 0) continue;
                Color c = theme.ClassColors[s.Cat];
                float r = s.Cat == 2 ? 4.8f : s.Cat == 0 ? 2.6f : 3.6f;
                using (SolidBrush b = new SolidBrush(Color.FromArgb(s.Cat == 0 ? (int)(230 * dim) : 255, c)))
                {
                    g.FillEllipse(b, s.X - r, s.Y - r, r * 2f, r * 2f);
                    if (s.Cat > 0)
                    {
                        float h = s.Cat == 2 ? 13f + (float)(2.0 * Math.Sin(t * 6 + s.Ph)) : 8.5f;
                        DrawBrackets(g, c, s.X, s.Y, h);
                        if (s.Cat != 3 || busyAssets.Contains(i) || s.Flash > 0)
                            g.DrawString(s.Name, look.Tiny, b, s.X + h + 3f, s.Y - 7f);
                    }
                    else if (s.Flash > 0) g.DrawString(s.Name, look.Tiny, b, s.X + 6f, s.Y - 7f);
                }
                if (s.Flash > 0)
                {
                    float fr = 7f + (40 - Math.Min(40, s.Flash)) * 0.9f;
                    using (Pen ring = new Pen(Color.FromArgb(Math.Min(255, s.Flash * 8), Color.White), 1.5f))
                        g.DrawEllipse(ring, s.X - fr, s.Y - fr, fr * 2f, fr * 2f);
                }
            }

            // the assets on their way
            foreach (Agent a in agents) DrawAgent(g, a, t);

            // what the Machine is doing about each threat
            List<RectangleF> placed = new List<RectangleF>();
            foreach (Incident inc in incidents) DrawIncidentCard(g, inc, placed);

            DrawMachineStatus(g);
        }

        static void DrawBrackets(Graphics g, Color c, float x, float y, float h)
        {
            float k = Math.Max(4f, h * 0.45f);
            using (Pen p = new Pen(c, 1.6f))
            {
                g.DrawLines(p, new[] { new PointF(x - h, y - h + k), new PointF(x - h, y - h), new PointF(x - h + k, y - h) });
                g.DrawLines(p, new[] { new PointF(x + h - k, y - h), new PointF(x + h, y - h), new PointF(x + h, y - h + k) });
                g.DrawLines(p, new[] { new PointF(x - h, y + h - k), new PointF(x - h, y + h), new PointF(x - h + k, y + h) });
                g.DrawLines(p, new[] { new PointF(x + h - k, y + h), new PointF(x + h, y + h), new PointF(x + h, y + h - k) });
            }
        }

        void DrawCore(Graphics g, float dim, double t)
        {
            Subject c = subjects[0];
            double pulse = 0.5 + 0.5 * Math.Sin(t * 2.2);
            float wave = (float)((t * 70.0) % (brainBox.Width * 0.55));
            using (Pen w = new Pen(Color.FromArgb((int)(60 * dim * (1.0 - wave / (brainBox.Width * 0.55))), Theme.Pale), 1.5f))
                g.DrawEllipse(w, c.X - wave, c.Y - wave, wave * 2f, wave * 2f);
            using (Pen ring = new Pen(Color.FromArgb((int)(200 * dim + 30), Theme.Pale), 2f))
            {
                g.DrawArc(ring, c.X - 22f, c.Y - 22f, 44f, 44f, (float)(t * 90 % 360), 250f);
                g.DrawArc(ring, c.X - 32f, c.Y - 32f, 64f, 64f, (float)(-t * 60 % 360), 200f);
            }
            using (Pen thin = new Pen(Color.FromArgb((int)(110 * dim + 20), Theme.Pale), 1f))
                g.DrawArc(thin, c.X - 44f, c.Y - 44f, 88f, 88f, (float)(t * 35 % 360), 300f);
            using (SolidBrush core = new SolidBrush(Color.FromArgb((int)(150 + 105 * pulse), Color.White)))
                g.FillEllipse(core, c.X - 9f, c.Y - 9f, 18f, 18f);
            SizeF sz = g.MeasureString("THE MACHINE", look.Tiny);
            using (SolidBrush b = new SolidBrush(Theme.Pale))
                g.DrawString("THE MACHINE", look.Tiny, b, c.X - sz.Width / 2f, c.Y + 50f);
        }

        // Shock waves round a new threat and the red trace running back to the core.
        void DrawIncidentUnder(Graphics g, Incident inc, double t)
        {
            Subject s = subjects[inc.Subject];
            double el = (DateTime.UtcNow - inc.StageStart).TotalSeconds;
            if (inc.Stage == 0)
            {
                for (int k = 0; k < 3; k++)
                {
                    float r = (float)((el * 80.0 + k * 45.0) % 135.0);
                    using (Pen p = new Pen(Color.FromArgb((int)(180 * (1.0 - r / 135.0)), Theme.Red), 2f))
                        g.DrawEllipse(p, s.X - r, s.Y - r, r * 2f, r * 2f);
                }
                float head = (float)(el / StageSecs[0] * (inc.Trace.Count - 1));
                DrawRoute(g, inc.Trace, head, Theme.Red, 3f);
            }
            else if (inc.Stage == 1)
            {
                using (Pen p = new Pen(Color.FromArgb(200, Theme.Amber), 2f))
                {
                    g.DrawArc(p, s.X - 24f, s.Y - 24f, 48f, 48f, (float)(t * 200 % 360), 90f);
                    g.DrawArc(p, s.X - 24f, s.Y - 24f, 48f, 48f, (float)(t * 200 % 360) + 180f, 90f);
                }
                DrawRoute(g, inc.Trace, inc.Trace.Count - 1, Color.FromArgb(120, Theme.Red), 1.5f);
            }
            else if (inc.Stage == 3)
            {
                // the net closes: rings shrink onto the threat and a reticle locks on
                float r = 52f - 44f * inc.Pct;
                using (Pen p = new Pen(Color.FromArgb(210, Theme.Blue), 2f))
                {
                    g.DrawEllipse(p, s.X - r, s.Y - r, r * 2f, r * 2f);
                    g.DrawEllipse(p, s.X - r * 0.6f, s.Y - r * 0.6f, r * 1.2f, r * 1.2f);
                }
                using (Pen cross = new Pen(Color.FromArgb(220, Color.White), 1.5f))
                {
                    float o = r + 8f;
                    g.DrawLine(cross, s.X - o, s.Y, s.X - o + 10f, s.Y); g.DrawLine(cross, s.X + o, s.Y, s.X + o - 10f, s.Y);
                    g.DrawLine(cross, s.X, s.Y - o, s.X, s.Y - o + 10f); g.DrawLine(cross, s.X, s.Y + o, s.X, s.Y + o - 10f);
                }
            }
            else if (inc.Stage == 4)
            {
                float r = (float)(el * 40.0);
                using (Pen p = new Pen(Color.FromArgb((int)Math.Max(0, 220 - el * 50), Theme.Green), 2f))
                    g.DrawEllipse(p, s.X - r, s.Y - r, r * 2f, r * 2f);
            }
        }

        // The part of a route up to a point (in links) as a bright line with a head.
        void DrawRoute(Graphics g, List<int> path, float upTo, Color c, float width)
        {
            if (path.Count < 2) return;
            using (Pen p = new Pen(c, width))
            {
                int full = (int)Math.Floor(Math.Min(upTo, path.Count - 1));
                for (int i = 0; i < full && i + 1 < path.Count; i++)
                    g.DrawLine(p, subjects[path[i]].X, subjects[path[i]].Y, subjects[path[i + 1]].X, subjects[path[i + 1]].Y);
                if (full + 1 < path.Count)
                {
                    PointF head = OnPath(path, upTo);
                    g.DrawLine(p, subjects[path[full]].X, subjects[path[full]].Y, head.X, head.Y);
                    using (SolidBrush glow = new SolidBrush(Color.FromArgb(90, c))) g.FillEllipse(glow, head.X - 8f, head.Y - 8f, 16f, 16f);
                    g.FillEllipse(Brushes.White, head.X - 3.5f, head.Y - 3.5f, 7f, 7f);
                }
            }
        }

        void DrawAgent(Graphics g, Agent a, double t)
        {
            Color c = Theme.Blue;
            // the way it has come, and the way still to go
            DrawRoute(g, a.Path, a.T, Color.FromArgb(190, c), 2.5f);
            using (Pen ahead = new Pen(Color.FromArgb(80, c), 1.2f))
            {
                ahead.DashStyle = DashStyle.Dot;
                int from = (int)Math.Ceiling(a.T);
                for (int i = Math.Max(0, from); i + 1 < a.Path.Count; i++)
                    g.DrawLine(ahead, subjects[a.Path[i]].X, subjects[a.Path[i]].Y, subjects[a.Path[i + 1]].X, subjects[a.Path[i + 1]].Y);
            }
            PointF p = OnPath(a.Path, a.T);
            using (SolidBrush glow = new SolidBrush(Color.FromArgb(60, c))) g.FillEllipse(glow, p.X - 13f, p.Y - 13f, 26f, 26f);
            PointF[] diamond = { new PointF(p.X, p.Y - 7f), new PointF(p.X + 7f, p.Y), new PointF(p.X, p.Y + 7f), new PointF(p.X - 7f, p.Y) };
            using (SolidBrush fill = new SolidBrush(c)) g.FillPolygon(fill, diamond);
            using (Pen edge = new Pen(Color.White, 1.5f)) g.DrawPolygon(edge, diamond);
            string label = a.Label + (a.Returning ? "  RETURNING" : a.Arrived ? "  ON SITE" : "  ETA " + EtaText(a));
            SizeF ls = g.MeasureString(label, look.Tiny);
            using (SolidBrush strip = new SolidBrush(Color.FromArgb(160, 0, 0, 0)))
                g.FillRectangle(strip, p.X + 11f, p.Y - 8f, ls.Width - 2f, 15f);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(240, 170, 210, 255)))
                g.DrawString(label, look.Tiny, b, p.X + 12f, p.Y - 8f);
        }

        // A card by each threat: what it is, how sure the Machine is and how the response is going.
        void DrawIncidentCard(Graphics g, Incident inc, List<RectangleF> placed)
        {
            Subject s = subjects[inc.Subject];
            Color sc = StageColor(inc.Stage);
            float w = 276f, h = 92f;
            bool leftSide = s.X > brainBox.X + brainBox.Width * 0.55f;
            float x = leftSide ? s.X - 34f - w : s.X + 34f, y = s.Y - h / 2f - 22f;
            x = Math.Max(gx0 + 4f, Math.Min(gx1 - w - 4f, x));
            y = Math.Max(108f, Math.Min(Height - 215f - h, y));
            RectangleF r = new RectangleF(x, y, w, h);
            for (int guard = 0; guard < 6; guard++)
            {
                bool hit = false;
                foreach (RectangleF o in placed) if (o.IntersectsWith(r)) { r = new RectangleF(r.X, o.Bottom + 6f, w, h); hit = true; }
                if (!hit) break;
            }
            placed.Add(r);

            string status;
            if (inc.Stage == 2)
            {
                string eta = "--:--";
                foreach (Agent a in inc.Agents) if (!a.Arrived) { eta = EtaText(a); break; }
                status = StageText[2] + "  ETA " + eta;
            }
            else if (inc.Stage == 3) status = StageText[3] + " " + (int)(inc.Pct * 100) + "%";
            else status = StageText[inc.Stage];
            double el = (DateTime.UtcNow - inc.StageStart).TotalSeconds;
            float overall;
            if (inc.Stage == 0) overall = (float)(0.15 * Math.Min(1.0, el / StageSecs[0]));
            else if (inc.Stage == 1) overall = 0.15f + (float)(0.15 * Math.Min(1.0, el / StageSecs[1]));
            else if (inc.Stage == 2)
            {
                float prog = 0f; int n = 0;
                foreach (Agent a in inc.Agents) { prog += a.T / Math.Max(1f, a.Path.Count - 1); n++; }
                overall = 0.3f + 0.3f * (n == 0 ? 0f : prog / n);
            }
            else if (inc.Stage == 3) overall = 0.6f + 0.35f * inc.Pct;
            else overall = 1f;

            using (Pen lead = new Pen(Color.FromArgb(150, sc), 1f))
                g.DrawLine(lead, s.X, s.Y, leftSide ? r.Right : r.X, r.Y + r.Height / 2f);
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(205, 0, 0, 0)))
                g.FillRectangle(bg, r);
            using (Pen edge = new Pen(Color.FromArgb(220, sc), 1.5f))
                g.DrawRectangle(edge, r.X, r.Y, r.Width, r.Height);
            using (SolidBrush head = new SolidBrush(Theme.Red))
                g.DrawString("THREAT " + s.Name, look.Tiny, head, r.X + 10f, r.Y + 7f);
            using (SolidBrush pri = new SolidBrush(Color.FromArgb(220, Theme.Red)))
            {
                SizeF ps = g.MeasureString("PRIORITY HIGH", look.Tiny);
                g.DrawString("PRIORITY HIGH", look.Tiny, pri, r.Right - ps.Width - 10f, r.Y + 7f);
            }
            using (SolidBrush b = new SolidBrush(Theme.Pale))
            {
                g.DrawString(inc.Kind, look.Tiny, b, r.X + 10f, r.Y + 25f);
                g.DrawString(inc.Sector + "   CONFIDENCE " + inc.Conf.ToString("0.0", CultureInfo.InvariantCulture) + "%", look.Tiny, b, r.X + 10f, r.Y + 41f);
            }
            using (SolidBrush st = new SolidBrush(sc))
            {
                g.DrawString(status, look.Tiny, st, r.X + 10f, r.Y + 58f);
                g.FillRectangle(st, r.X + 10f, r.Bottom - 14f, (r.Width - 20f) * Math.Max(0.02f, Math.Min(1f, overall)), 5f);
            }
            using (Pen track = new Pen(Color.FromArgb(120, sc), 1f))
                g.DrawRectangle(track, r.X + 10f, r.Bottom - 14f, r.Width - 20f, 5f);
        }

        // Status of the whole system in the corner under the brain.
        void DrawMachineStatus(Graphics g)
        {
            CultureInfo ci = CultureInfo.InvariantCulture;
            int deployed = busyAssets.Count, active = incidents.Count;
            string[] l = {
                "THE MACHINE  //  ACTIVE",
                "SUBJECTS ANALYZED " + analyzed.ToString("N0", ci),
                "THREATS ACTIVE " + active + "    ASSETS DEPLOYED " + deployed,
                "NUMBERS TODAY " + numbersToday + "    RESOLVED " + resolved,
                "NETWORK 99.98%    LATENCY " + (9 + (int)(Math.Abs(Math.Sin(analyzed * 0.00003)) * 6)) + " MS"
            };
            float w = 0f;
            foreach (string s in l) w = Math.Max(w, g.MeasureString(s, look.Tiny).Width);
            w += 24f;
            float h = 20f + l.Length * 17f;
            float x = gx1 - w - 26f, y = Height - 212f;
            using (SolidBrush strip = new SolidBrush(Color.FromArgb(185, 0, 0, 0)))
                g.FillRectangle(strip, x, y, w, h);
            using (Pen edge = new Pen(Color.FromArgb(150, Theme.Pale), 1f))
                g.DrawRectangle(edge, x, y, w, h);
            Color[] cols = { Theme.Pale, Theme.Pale, active > 0 ? Theme.Red : Theme.Pale, Theme.Yellow, Theme.Blue };
            for (int i = 0; i < l.Length; i++)
                using (SolidBrush b = new SolidBrush(cols[i]))
                    g.DrawString(l[i], look.Tiny, b, x + 12f, y + 8f + i * 17f);
        }
    }
}
