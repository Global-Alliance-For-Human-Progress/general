// The street network as a graph: the electric cars drive on it and find their way to a charger over it.
using System;
using System.Collections.Generic;

namespace ChargeLock
{
    class Edge
    {
        public int To;
        public float Len;
        public byte Cls;    // 0 motorway .. 6 footpath
        public byte Mode;   // 1 a car can use it
        public int Road;    // index into City.Roads (for its name)
    }

    class RoadGraph
    {
        public readonly List<float> NX = new List<float>(), NY = new List<float>();
        public readonly List<List<Edge>> Adj = new List<List<Edge>>();
        public readonly List<byte> NodeModes = new List<byte>();
        readonly Dictionary<long, int> index = new Dictionary<long, int>();
        readonly Dictionary<long, List<int>> grid = new Dictionary<long, List<int>>();
        public List<int> CarNodes = new List<int>();
        public bool[] InBig;            // the nodes of the biggest connected part of the streets
        public int Count { get { return NX.Count; } }
        const float Cell = 100f;
        readonly List<Poly> ways;
        public List<int> AllNodes = new List<int>();

        // the streets: cars use the ones up to class 5 (mode 1)
        public RoadGraph(List<Poly> ways)
        {
            this.ways = ways;
            for (int r = 0; r < ways.Count; r++)
            {
                Poly p = ways[r];
                byte mode = 0;
                if (p.Kind <= 5) mode |= 1;
                int prev = Node(p.X[0], p.Y[0]);
                for (int i = 1; i < p.X.Length; i++)
                {
                    int cur = Node(p.X[i], p.Y[i]);
                    if (cur != prev)
                    {
                        float dx = NX[cur] - NX[prev], dy = NY[cur] - NY[prev];
                        float len = (float)Math.Sqrt(dx * dx + dy * dy);
                        Link(prev, cur, len, (byte)p.Kind, mode, r);
                    }
                    prev = cur;
                }
            }
            BigComponent(1, CarNodes);
            for (int i = 0; i < NX.Count; i++) AllNodes.Add(i);
            for (int i = 0; i < NX.Count; i++)
            {
                long key = CellKey(NX[i], NY[i]);
                List<int> l;
                if (!grid.TryGetValue(key, out l)) { l = new List<int>(); grid[key] = l; }
                l.Add(i);
            }
        }

        int Node(float x, float y)
        {
            long key = ((long)Math.Round(x * 2f) << 32) ^ (uint)(int)Math.Round(y * 2f);
            int id;
            if (index.TryGetValue(key, out id)) return id;
            id = NX.Count;
            NX.Add(x); NY.Add(y); Adj.Add(new List<Edge>()); NodeModes.Add(0);
            index[key] = id;
            return id;
        }

        void Link(int a, int b, float len, byte cls, byte mode, int road)
        {
            Edge e1 = new Edge(); e1.To = b; e1.Len = len; e1.Cls = cls; e1.Mode = mode; e1.Road = road;
            Edge e2 = new Edge(); e2.To = a; e2.Len = len; e2.Cls = cls; e2.Mode = mode; e2.Road = road;
            Adj[a].Add(e1); Adj[b].Add(e2);
            NodeModes[a] |= mode; NodeModes[b] |= mode;
        }

        static long CellKey(float x, float y) { return ((long)Math.Floor(x / Cell) << 32) ^ (uint)(int)Math.Floor(y / Cell); }

        // the nearest stretch of street a car can use (in the biggest connected part): its two ends, the nearest point on it
        // and how far away that is
        public bool NearestEdge(float x, float y, float maxD, out int ea, out int eb, out float fx, out float fy, out float dist)
        {
            ea = -1; eb = -1; fx = x; fy = y; dist = float.MaxValue;
            int cx = (int)Math.Floor(x / Cell), cy = (int)Math.Floor(y / Cell);
            int R = (int)Math.Ceiling((maxD + 160f) / Cell);
            for (int gx = cx - R; gx <= cx + R; gx++)
                for (int gy = cy - R; gy <= cy + R; gy++)
                {
                    List<int> l;
                    if (!grid.TryGetValue(((long)gx << 32) ^ (uint)gy, out l)) continue;
                    foreach (int a in l)
                    {
                        if ((NodeModes[a] & 1) == 0 || (InBig != null && a < InBig.Length && !InBig[a])) continue;
                        foreach (Edge e in Adj[a])
                        {
                            if ((e.Mode & 1) == 0 || e.To < a) continue;      // each street once
                            int b = e.To;
                            float ax = NX[a], ay = NY[a], sx = NX[b] - ax, sy = NY[b] - ay, L2 = sx * sx + sy * sy;
                            if (L2 < 0.01f) continue;
                            float t = Math.Max(0f, Math.Min(1f, ((x - ax) * sx + (y - ay) * sy) / L2));
                            float qx = ax + sx * t, qy = ay + sy * t;
                            float d = (float)Math.Sqrt((qx - x) * (qx - x) + (qy - y) * (qy - y));
                            if (d < dist) { dist = d; ea = a; eb = b; fx = qx; fy = qy; }
                        }
                    }
                }
            return ea >= 0 && dist <= maxD;
        }

        // a node on the street at a place (the nearest point of the street ea-eb): the street is cut in two there, so that
        // cars drive along the real street to exactly that spot. Near an end of the street the end itself is used.
        public int SplitAt(int ea, int eb, float fx, float fy)
        {
            float da = (float)Math.Sqrt((NX[ea] - fx) * (NX[ea] - fx) + (NY[ea] - fy) * (NY[ea] - fy));
            float db = (float)Math.Sqrt((NX[eb] - fx) * (NX[eb] - fx) + (NY[eb] - fy) * (NY[eb] - fy));
            if (da < 1.5f) return ea;
            if (db < 1.5f) return eb;
            Edge fwd = null;
            foreach (Edge e in Adj[ea]) if (e.To == eb && (e.Mode & 1) != 0) { fwd = e; break; }
            if (fwd == null) return da < db ? ea : eb;
            Edge back = null;
            foreach (Edge e in Adj[eb]) if (e.To == ea && e.Road == fwd.Road && (e.Mode & 1) != 0) { back = e; break; }
            int n = NX.Count;
            NX.Add(fx); NY.Add(fy); Adj.Add(new List<Edge>()); NodeModes.Add(0);
            Adj[ea].Remove(fwd);
            if (back != null) Adj[eb].Remove(back);
            Link(ea, n, da, fwd.Cls, fwd.Mode, fwd.Road);
            Link(n, eb, db, fwd.Cls, fwd.Mode, fwd.Road);
            if (InBig != null) { Array.Resize(ref InBig, n + 1); InBig[n] = true; }
            CarNodes.Add(n); AllNodes.Add(n);
            long key = CellKey(fx, fy);
            List<int> cell;
            if (!grid.TryGetValue(key, out cell)) { cell = new List<int>(); grid[key] = cell; }
            cell.Add(n);
            return n;
        }

        // which way the street runs at a node (a unit vector along the first street that leaves it)
        public void Tangent(int node, out float tx, out float ty)
        {
            tx = 1f; ty = 0f;
            foreach (Edge e in Adj[node])
            {
                if ((e.Mode & 1) == 0) continue;
                float dx = NX[e.To] - NX[node], dy = NY[e.To] - NY[node], l = (float)Math.Sqrt(dx * dx + dy * dy);
                if (l > 0.01f) { tx = dx / l; ty = dy / l; return; }
            }
        }

        // the nodes of the biggest connected part for one mode (so nobody is placed on an island)
        void BigComponent(byte mode, List<int> into)
        {
            int n = NX.Count;
            int[] comp = new int[n];
            for (int i = 0; i < n; i++) comp[i] = -1;
            int best = -1, bestSize = 0, id = 0;
            Stack<int> st = new Stack<int>();
            for (int s = 0; s < n; s++)
            {
                if (comp[s] >= 0 || (NodeModes[s] & mode) == 0) continue;
                int size = 0;
                comp[s] = id; st.Push(s);
                while (st.Count > 0)
                {
                    int u = st.Pop(); size++;
                    foreach (Edge e in Adj[u]) if ((e.Mode & mode) != 0 && comp[e.To] < 0) { comp[e.To] = id; st.Push(e.To); }
                }
                if (size > bestSize) { bestSize = size; best = id; }
                id++;
            }
            if (mode == 1) InBig = new bool[n];
            for (int i = 0; i < n; i++) if (comp[i] == best) { into.Add(i); if (mode == 1) InBig[i] = true; }
        }

        // the nearest node that suits the mode (1 car, 2 foot)
        public int Nearest(float x, float y, byte mode) { return Nearest(x, y, mode, false); }

        // bigOnly: only nodes of the biggest connected part (so a car can really drive there)
        public int Nearest(float x, float y, byte mode, bool bigOnly)
        {
            int cx = (int)Math.Floor(x / Cell), cy = (int)Math.Floor(y / Cell);
            int best = -1; float bd = float.MaxValue;
            for (int r = 0; r < 40; r++)
            {
                for (int gx = cx - r; gx <= cx + r; gx++)
                    for (int gy = cy - r; gy <= cy + r; gy++)
                    {
                        if (Math.Max(Math.Abs(gx - cx), Math.Abs(gy - cy)) != r) continue;
                        List<int> l;
                        if (!grid.TryGetValue(((long)gx << 32) ^ (uint)gy, out l)) continue;
                        foreach (int i in l)
                        {
                            if ((NodeModes[i] & mode) == 0 || (bigOnly && InBig != null && !InBig[i])) continue;
                            float d = (NX[i] - x) * (NX[i] - x) + (NY[i] - y) * (NY[i] - y);
                            if (d < bd) { bd = d; best = i; }
                        }
                    }
                if (best >= 0 && Math.Sqrt(bd) <= r * Cell) break;
            }
            return best;
        }

        // the street a node is on
        public string StreetAt(int node)
        {
            foreach (Edge e in Adj[node])
            {
                string n = ways[e.Road].Name;
                if (n.Length > 0) return n.ToUpperInvariant();
            }
            return "";
        }

        // shortest way between two nodes (A*), as a list of nodes including both
        public List<int> Path(int from, int to, byte mode)
        {
            if (from < 0 || to < 0) return null;
            if (from == to) { List<int> one = new List<int>(); one.Add(from); return one; }
            int n = NX.Count;
            // the work arrays are kept between searches (allocating big arrays every time makes the garbage collector
            // stall); a stamp says which entries belong to this search
            if (pg == null || pg.Length != n) { pg = new float[n]; pprev = new int[n]; pstamp = new int[n]; pcur = 0; }
            pcur++;
            float[] g = pg; int[] prev = pprev; int[] st = pstamp; int cur = pcur;
            Heap open = new Heap();
            g[from] = 0f; prev[from] = -1; st[from] = cur;
            open.Push(0f, from);
            float tx = NX[to], ty = NY[to];
            while (open.Count > 0)
            {
                int u = open.Pop();
                if (u == to) break;
                foreach (Edge e in Adj[u])
                {
                    if ((e.Mode & mode) == 0) continue;
                    float ng = g[u] + e.Len;
                    if (st[e.To] == cur && ng >= g[e.To]) continue;
                    g[e.To] = ng; prev[e.To] = u; st[e.To] = cur;
                    float hx = NX[e.To] - tx, hy = NY[e.To] - ty;
                    open.Push(ng + (float)Math.Sqrt(hx * hx + hy * hy), e.To);
                }
            }
            if (st[to] != cur) return null;
            List<int> path = new List<int>();
            for (int v = to; v >= 0; v = prev[v]) path.Add(v);
            path.Reverse();
            return path;
        }

        float[] pg; int[] pprev, pstamp; int pcur;

        public float PathLength(List<int> path)
        {
            float len = 0f;
            for (int i = 0; i + 1 < path.Count; i++)
            {
                float dx = NX[path[i + 1]] - NX[path[i]], dy = NY[path[i + 1]] - NY[path[i]];
                len += (float)Math.Sqrt(dx * dx + dy * dy);
            }
            return len;
        }

        // a minimal binary min-heap of (priority, node)
        class Heap
        {
            float[] pri = new float[256];
            int[] val = new int[256];
            public int Count;

            public void Push(float p, int v)
            {
                if (Count == pri.Length) { Array.Resize(ref pri, Count * 2); Array.Resize(ref val, Count * 2); }
                int i = Count++;
                while (i > 0)
                {
                    int par = (i - 1) / 2;
                    if (pri[par] <= p) break;
                    pri[i] = pri[par]; val[i] = val[par]; i = par;
                }
                pri[i] = p; val[i] = v;
            }

            public int Pop()
            {
                int top = val[0];
                Count--;
                if (Count > 0)
                {
                    float p = pri[Count]; int v = val[Count];
                    int i = 0;
                    while (true)
                    {
                        int c = 2 * i + 1;
                        if (c >= Count) break;
                        if (c + 1 < Count && pri[c + 1] < pri[c]) c++;
                        if (pri[c] >= p) break;
                        pri[i] = pri[c]; val[i] = val[c]; i = c;
                    }
                    pri[i] = p; val[i] = v;
                }
                return top;
            }
        }
    }
}
