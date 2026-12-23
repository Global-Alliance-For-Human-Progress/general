// What the panes run. All of it is made up to look like a busy terminal wall: nothing here is real tool output or a real
// target. Addresses are private ranges, names are invented, every session ends and another one starts in its place.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace HackerLock
{
    // colour helpers for the marked up text
    static class T
    {
        public static string Col(string c, string s) { return "`" + c + s + "`0"; }
        public static string G(string s) { return Col("G", s); }
        public static string R(string s) { return Col("R", s); }
        public static string Y(string s) { return Col("Y", s); }
        public static string B(string s) { return Col("B", s); }
        public static string C(string s) { return Col("C", s); }
        public static string K(string s) { return Col("K", s); }
        public static string M(string s) { return Col("M", s); }
        public static string W(string s) { return Col("W", s); }
        public static string Bg(char c, string s) { return "\u0001" + c + s + "\u00010"; }
    }

    // builds the list of steps of one session
    class Sx
    {
        public readonly List<Act> A = new List<Act>();
        public string Name;
        public Sx(string name) { Name = name; }
        void Add(Act a) { A.Add(a); }
        public Sx Prompt(string p, double wait) { Add(new Act { Kind = K.Prompt, S = p, D = wait }); return this; }
        public Sx Cmd(string c) { return Cmd(c, 13); }
        public Sx Cmd(string c, double cps) { Add(new Act { Kind = K.Type, S = c, D = cps }); return this; }
        public Sx L(string s) { return L(s, 0.03); }
        public Sx L(string s, double d) { Add(new Act { Kind = K.Line, S = s, D = d }); return this; }
        public Sx Wait(double s) { Add(new Act { Kind = K.Pause, D = s }); return this; }
        public Sx Foot(params string[] lines) { Add(new Act { Kind = K.Footer, Lines = lines }); return this; }
        public Sx FootOff() { Add(new Act { Kind = K.FooterOff }); return this; }
        public Sx Clear() { Add(new Act { Kind = K.Clear }); return this; }
        public Sx Loop(double dur, double iv, Func<double, string[]> f) { Add(new Act { Kind = K.Loop, D = dur, D2 = iv, F = f }); return this; }
    }

    // the made up network the sessions talk about
    class Node { public string Ip, Name; }

    static class Net
    {
        public static readonly Random R = new Random(Guid.NewGuid().GetHashCode());
        public static List<Node> Nodes;
        public static string Me, Prefix;

        public static void Init()
        {
            if (Nodes != null) return;
            Prefix = "10." + R.Next(10, 90) + "." + R.Next(1, 30) + ".";
            Me = "10.10." + R.Next(1, 30) + "." + R.Next(3, 250);
            string[] names = { "gw", "edge", "core", "vault", "mirror", "relay", "store", "queue", "proxy", "cache", "build", "index" };
            Nodes = new List<Node>();
            List<int> used = new List<int>();
            for (int i = 0; i < names.Length; i++)
            {
                int o; do { o = R.Next(2, 250); } while (used.Contains(o));
                used.Add(o);
                Nodes.Add(new Node { Ip = Prefix + o, Name = names[i] + (R.Next(1, 9)).ToString("00", CultureInfo.InvariantCulture) });
            }
        }

        public static Node Any() { return Nodes[R.Next(Nodes.Count)]; }
    }

    static partial class Scripts
    {
        static readonly Random R = Net.R;
        delegate Sx Maker(Pane p);
        class MK { public Maker M; public int Fam; public MK(Maker m, int fam) { M = m; Fam = fam; } }
        // families: 0 network, 1 raw data, 2 monitors, 3 logs, 4 code, 5 progress, 6 tables and repls, 7 traces
        static readonly MK[] Mk = {
            new MK(Packets, 0), new MK(Sweep, 0), new MK(Connections, 0), new MK(Mtr, 0),
            new MK(HexView, 1), new MK(Stream, 1),
            new MK(Monitor, 2), new MK(Uplink, 2), new MK(Gpu, 2), new MK(Bandwidth, 2), new MK(Vmstat, 2),
            new MK(SysLog, 3), new MK(Journal, 3), new MK(Dmesg, 3), new MK(DockerLogs, 3),
            new MK(Disasm, 4), new MK(CodeView, 4), new MK(GitDiff, 4),
            new MK(Decrypt, 5), new MK(Transfer, 5), new MK(Build, 5),
            new MK(SqlQuery, 6), new MK(IPython, 6), new MK(Strace, 7) };
        static readonly Dictionary<Pane, int> current = new Dictionary<Pane, int>();
        static readonly List<int> recent = new List<int>();
        const string Ps = "`Gkali@hackbox`0:`B~/ops`0$ ";

        static double Rd(double a, double b) { return a + R.NextDouble() * (b - a); }
        static int Ri(int a, int b) { return R.Next(a, b + 1); }
        static string Hex(int n) { StringBuilder sb = new StringBuilder(); for (int i = 0; i < n; i++) sb.Append("0123456789abcdef"[R.Next(16)]); return sb.ToString(); }
        static string Ip() { return Net.Prefix + Ri(2, 250); }
        static string Pick(params string[] a) { return a[R.Next(a.Length)]; }

        // the next session of a pane: not one that is running in any pane, not one of the last few, and from a family that is not
        // already on the screen if there is a choice
        public static void Start(Pane p, bool clear)
        {
            Net.Init();
            current.Remove(p);
            int idx = -1;
            for (int pass = 0; pass < 3 && idx < 0; pass++)
            {
                List<int> best = new List<int>(); int bestScore = int.MaxValue;
                for (int i = 0; i < Mk.Length; i++)
                {
                    if (current.ContainsValue(i)) continue;
                    if (pass == 0 && recent.Contains(i)) continue;
                    if (pass == 1 && recent.IndexOf(i) >= recent.Count - 3 && recent.Contains(i)) continue;
                    int score = 0; foreach (int v in current.Values) if (Mk[v].Fam == Mk[i].Fam) score++;
                    if (score < bestScore) { bestScore = score; best.Clear(); }
                    if (score == bestScore) best.Add(i);
                }
                if (best.Count > 0) idx = best[R.Next(best.Count)];
            }
            if (idx < 0) idx = R.Next(Mk.Length);
            current[p] = idx;
            recent.Add(idx); while (recent.Count > 10) recent.RemoveAt(0);
            Sx s = Mk[idx].M(p);
            List<Act> list = new List<Act>();
            if (clear)
            {
                list.Add(new Act { Kind = K.Prompt, S = Ps, D = 0.5 });
                list.Add(new Act { Kind = K.Type, S = "clear", D = 12 });
                list.Add(new Act { Kind = K.Clear });
            }
            list.AddRange(s.A);
            p.Load(list, s.Name);
        }

        static Sx Begin(string name, string cmd)
        {
            return new Sx(name).Prompt(Ps, Rd(0.5, 2.0)).Cmd(cmd);
        }

        // One tick of a progress: how far it has got, how long until the next tick, and whether it is crawling or stuck.
        class Tick { public double F, Wait; public bool Slow; }

        // A progress that behaves like a real one and never like a smooth ramp: fast for a while, then slow, now and then stuck at
        // some odd percentage for a few seconds (and then off again), bursts, a crawl near the end, and sometimes it hangs at 99%.
        static List<Tick> Pace(double tick)
        {
            List<Tick> l = new List<Tick>();
            double f = 0.0, speed = Rd(0.02, 0.08);
            List<double> stalls = new List<double>();
            for (int i = Ri(1, 3); i > 0; i--) stalls.Add(Rd(0.06, 0.93));
            if (R.NextDouble() < 0.4) stalls.Add(Rd(0.95, 0.995));
            stalls.Sort();
            int next = 0;
            while (f < 1.0 && l.Count < 400)
            {
                double r = R.NextDouble();
                if (r < 0.14) speed = Rd(0.003, 0.02);           // slow
                else if (r < 0.26) speed = Rd(0.07, 0.2);         // a burst
                else if (r < 0.5) speed = Rd(0.02, 0.07);
                f += speed * Rd(0.4, 1.6);
                if (next < stalls.Count && f >= stalls[next])
                {
                    f = stalls[next++];
                    int hang = Ri(2, 7);
                    for (int k = 0; k < hang; k++) l.Add(new Tick { F = f, Wait = Rd(0.5, 1.4), Slow = true });
                    continue;
                }
                if (f >= 0.97 && f < 1.0 && R.NextDouble() < 0.7)
                {
                    // the last few per cent take their time
                    f = Math.Min(0.999, f);
                    l.Add(new Tick { F = f, Wait = Rd(0.4, 1.6), Slow = true });
                    f += Rd(0.001, 0.008);
                    continue;
                }
                l.Add(new Tick { F = Math.Min(1.0, f), Wait = tick * Rd(0.6, 1.8), Slow = speed < 0.012 });
            }
            if (l.Count == 0 || l[l.Count - 1].F < 1.0) l.Add(new Tick { F = 1.0, Wait = tick });
            return l;
        }

        static string Bar(double frac, int w)
        {
            int n = (int)Math.Round(Math.Max(0, Math.Min(1, frac)) * w);
            return "[" + T.G(new string('#', n)) + T.K(new string('-', w - n)) + "]";
        }

        // ---- a packet capture

        static Sx Packets(Pane p)
        {
            Sx s = Begin("capture", "sudo tcpdump -i eth0 -nn -q");
            s.L("[sudo] password for kali: ", 0).Wait(1.3);
            s.L("tcpdump: verbose output suppressed, use -v[v]... for full protocol decode").L("listening on eth0, link-type EN10MB (Ethernet), snapshot length 262144 bytes", 0.6);
            int n = Ri(160, 320);
            string[] kinds = { "tcp", "tcp", "tcp", "tcp", "tcp", "dns", "arp", "icmp", "udp" };
            for (int i = 0; i < n; i++)
            {
                string a = Ip(), b = Ip(); int pa = Ri(32768, 60999);
                string k = kinds[R.Next(kinds.Length)];
                string port = Pick("443", "443", "443", "80", "22", "8080", "5432", "3306");
                string line;
                if (k == "tcp") line = "{T} IP " + a + "." + pa + " > " + b + "." + port + ": tcp " + Pick("0", "0", "52", "517", "1448", "1448", "1448", "36", "186");
                else if (k == "dns") line = "{T} IP " + a + "." + pa + " > " + Net.Prefix + "2.53: UDP, length " + Ri(30, 70);
                else if (k == "arp") line = "{T} ARP, Request who-has " + b + " tell " + a + ", length 28";
                else if (k == "icmp") line = "{T} IP " + a + " > " + b + ": ICMP echo " + Pick("request", "reply") + ", id " + Ri(1000, 9999) + ", seq " + Ri(1, 40) + ", length 64";
                else line = "{T} IP " + a + "." + pa + " > " + b + "." + Pick("123", "514", "5353") + ": UDP, length " + Ri(40, 300);
                s.L(line, R.NextDouble() < 0.12 ? Rd(0.3, 0.9) : Rd(0.015, 0.1));
            }
            s.L("`W^C`0", 0.3).L(n + " packets captured").L(n + " packets received by filter").L("0 packets dropped by kernel");
            return s.Prompt(Ps, Rd(3, 7));
        }

        // ---- a hex dump scrolling by

        static Sx HexView(Pane p)
        {
            Sx s = Begin("hexview", "xxd -c 16 sample_0412.bin");
            int off = Ri(0, 4000) * 16;
            int lines = Ri(140, 300);
            for (int i = 0; i < lines; i++)
            {
                StringBuilder h = new StringBuilder(), a = new StringBuilder();
                for (int j = 0; j < 16; j++)
                {
                    int b = R.Next(256);
                    if (R.NextDouble() < 0.18) b = 0;
                    h.Append(b.ToString("x2")); if (j % 2 == 1) h.Append(' ');
                    a.Append(b >= 32 && b < 127 ? ((char)b).ToString() : ".");
                }
                s.L(T.K(off.ToString("x8") + ":") + " " + T.C(h.ToString()) + " " + T.G(a.ToString()), Rd(0.01, 0.045));
                off += 16;
                if (R.NextDouble() < 0.02) s.Wait(Rd(0.2, 0.8));
            }
            return s.Prompt(Ps, Rd(3, 6));
        }

        // ---- opening a big archive, block by block

        static Sx Decrypt(Pane p)
        {
            string file = "data_" + Ri(100, 999) + ".vlt";
            Sx s = Begin("vault", "./vault-open --archive " + file + " --verify");
            s.L(T.B("[*]") + " loading " + file + " (" + (Ri(8, 40) / 10.0).ToString("0.0", CultureInfo.InvariantCulture) + " GiB)", 0.5);
            s.L(T.B("[*]") + " cipher aes-256-xts   kdf argon2id   blocks 4096", 0.4);
            s.L(T.B("[*]") + " key schedule " + T.G("ok") + "   header mac " + T.G("ok"), 0.6);
            int total = 4096, done = 0;
            foreach (Tick k in Pace(0.3))
            {
                int to = Math.Min(total, (int)(k.F * total));
                for (int b = done; b < to; b += Ri(3, 9))
                    s.L(T.K("block " + (b + 1).ToString("0000") + "/" + total) + "  " + Hex(8) + "..." + Hex(4) + "  " + (R.NextDouble() < 0.97 ? T.G("ok") : T.Y("retry")), 0.02);
                if (to > done) done = to;
                double f = done / (double)total;
                double rate = k.Slow ? Rd(2, 40) : Rd(280, 360);
                int eta = (int)((1 - f) * (k.Slow ? Rd(90, 240) : Rd(30, 50)));
                s.Foot("", Bar(f, 40) + " " + (f * 100).ToString("0.0", CultureInfo.InvariantCulture) + "%   " + ((int)rate) + " MB/s   eta " + (eta / 60).ToString("00") + ":" + (eta % 60).ToString("00"));
                s.Wait(k.Wait);
            }
            s.FootOff().L("").L(T.G("[+]") + " all " + total + " blocks verified").L(T.G("[+]") + " archive opened: 218 files, 1.9 GiB");
            return s.Prompt(Ps, Rd(3, 7));
        }

        // ---- a system monitor

        static Sx Monitor(Pane p)
        {
            Sx s = Begin("monitor", "htop");
            s.Wait(0.4).Clear();
            string[] cmds = { "hashd --workers 8", "python3 collector.py", "node server.js", "postgres: main", "tcpdump -i eth0", "rsync -a /srv/shards", "sshd: kali [priv]", "tmux: server", "java -jar ingest.jar", "nginx: worker", "cron", "systemd-journald", "kworker/u32:2", "ffmpeg -i feed_07.ts" };
            int[] pid = new int[cmds.Length]; double[] cpu = new double[cmds.Length];
            for (int i = 0; i < cmds.Length; i++) { pid[i] = Ri(300, 31000); cpu[i] = R.NextDouble() * R.NextDouble() * 90; }
            double[] core = new double[8]; for (int i = 0; i < 8; i++) core[i] = Rd(5, 70);
            s.Loop(Rd(35, 70), 0.9, delegate (double t)
            {
                int cols = p.Cols, rows = p.Rows;
                List<string> o = new List<string>();
                int bw = Math.Max(8, (cols - 26) / 2);
                for (int i = 0; i < 8; i += 2)
                {
                    string line = "";
                    for (int k = 0; k < 2; k++)
                    {
                        int c = i + k;
                        core[c] = Math.Max(1, Math.Min(99, core[c] + Rd(-12, 12)));
                        int n = (int)(core[c] / 100.0 * bw), kn = n / 4;
                        line += (c + 1).ToString().PadLeft(3) + T.B("[") + T.G(new string('|', n - kn)) + T.R(new string('|', kn)) + new string(' ', bw - n) + T.K(core[c].ToString("0.0", CultureInfo.InvariantCulture).PadLeft(5) + "%") + T.B("]") + " ";
                    }
                    o.Add(line);
                }
                double mem = 9.2 + Math.Sin(t * 0.3) * 0.4;
                int mn = (int)(mem / 31.2 * (cols - 24));
                o.Add("Mem" + T.B("[") + T.G(new string('|', mn)) + T.Y(new string('|', 2)) + new string(' ', Math.Max(0, cols - 6 - 11 - 2 - mn)) + T.K(mem.ToString("0.00", CultureInfo.InvariantCulture) + "G/31.2G") + T.B("]"));
                o.Add("Tasks: " + T.W("211") + ", " + T.W("1043") + " thr; " + T.G("4") + " running  Load: " + T.W("3.12 2.88 2.41") + "  Up: " + T.W("12d 03:41"));
                o.Add(T.Bg('g', "`k" + "  PID USER    PRI  VIRT   RES S  CPU% MEM%     TIME+ Command".PadRight(cols)));
                for (int i = 0; i < cmds.Length; i++) cpu[i] = Math.Max(0, Math.Min(399, cpu[i] + Rd(-8, 8)));
                List<int> order = new List<int>(); for (int i = 0; i < cmds.Length; i++) order.Add(i);
                order.Sort(delegate (int a, int b) { return cpu[b].CompareTo(cpu[a]); });
                foreach (int i in order)
                {
                    if (o.Count >= rows - 1) break;
                    o.Add(pid[i].ToString().PadLeft(5) + " " + "kali".PadRight(6) + " 20 " + (1 + i % 5).ToString("0.0").PadLeft(4) + "G " + (300 + i * 41).ToString().PadLeft(4) + "M " + (cpu[i] > 5 ? T.G("R") : "S") + " " + (cpu[i] > 5 ? T.G(cpu[i].ToString("0.0", CultureInfo.InvariantCulture).PadLeft(5)) : cpu[i].ToString("0.0", CultureInfo.InvariantCulture).PadLeft(5)) + " " + ((i * 1.7) % 9).ToString("0.0").PadLeft(4) + " " + ("1:" + (10 + i * 3).ToString("00") + "." + Ri(10, 99)).PadLeft(8) + " " + cmds[i].Substring(0, Math.Min(cmds[i].Length, Math.Max(6, cols - 52))));
                }
                while (o.Count < rows - 1) o.Add("");
                o.Add(T.W("F1") + T.Bg('c', "`kHelp  ") + T.W("F2") + T.Bg('c', "`kSetup ") + T.W("F3") + T.Bg('c', "`kSearch") + T.W("F4") + T.Bg('c', "`kFilter") + T.W("F5") + T.Bg('c', "`kTree  ") + T.W("F6") + T.Bg('c', "`kSortBy") + T.W("F9") + T.Bg('c', "`kKill  ") + T.W("F10") + T.Bg('c', "`kQuit"));
                return o.ToArray();
            });
            return s.Prompt(Ps, Rd(2, 4));
        }

        // ---- a log being followed

        static Sx SysLog(Pane p)
        {
            Node n = Net.Any();
            Sx s = Begin("log", "sudo tail -f /var/log/syslog");
            s.L("[sudo] password for kali: ", 0).Wait(1.1);
            string host = n.Name;
            string[] msgs = {
                "systemd[1]: Started Session {N} of User deploy.", "sshd[{P}]: Accepted publickey for deploy from {IP} port {Q} ssh2: ED25519 SHA256:" + "{H}",
                "sshd[{P}]: pam_unix(sshd:session): session opened for user deploy(uid=1001) by (uid=0)", "CRON[{P}]: (root) CMD (/usr/local/bin/rotate-shards.sh)",
                "kernel: [{U}] eth0: Link is Up - 10Gbps/Full - flow control rx/tx", "systemd[1]: logrotate.service: Deactivated successfully.", "dhclient[{P}]: DHCPREQUEST for {IP} on eth0 to 10.10.0.1 port 67",
                "ntpd[{P}]: adjusting local clock by -0.000412s", "postgres[{P}]: [{Q}-1] LOG:  checkpoint starting: time", "postgres[{P}]: [{Q}-2] LOG:  checkpoint complete: wrote 412 buffers (2.5%)",
                "kernel: [{U}] audit: type=1400 audit({U}:{N}): apparmor=\"ALLOWED\" operation=\"open\" profile=\"snap.core\"", "systemd[1]: Starting Daily apt download activities...", "dockerd[{P}]: time=\"{Y}\" level=info msg=\"ignoring event\" module=libcontainerd",
                "systemd[1]: Reloading.", "kernel: [{U}] TCP: out of memory -- consider tuning tcp_mem", "sudo: deploy : TTY=pts/2 ; PWD=/srv/store ; USER=root ; COMMAND=/usr/bin/systemctl restart relay", "systemd-resolved[{P}]: Using degraded feature set UDP instead of UDP+EDNS0 for DNS server 10.10.0.2.", "kernel: [{U}] nf_conntrack: expectation table full", "snapd[{P}]: storehelpers.go:769: cannot refresh: snap has no updates available", "smartd[{P}]: Device: /dev/nvme0, SMART Usage Attribute: 194 Temperature_Celsius changed from 61 to 63", "rsyslogd: [origin software=\"rsyslogd\" swVersion=\"8.2112.0\"] rsyslogd was HUPed", "chronyd[{P}]: Selected source 10.10.0.4", "kernel: [{U}] Out of memory: Killed process {P} (worker) total-vm:2412044kB" };
            int count = Ri(45, 90);
            Cycle cy = new Cycle(msgs.Length);
            for (int i = 0; i < count; i++)
            {
                string m = msgs[cy.Next()];
                m = m.Replace("{N}", Ri(1000, 99999).ToString()).Replace("{P}", Ri(500, 60000).ToString()).Replace("{IP}", Ip()).Replace("{Q}", Ri(20000, 60000).ToString()).Replace("{H}", Hex(43)).Replace("{U}", Ri(100000, 999999) + "." + Ri(100, 999));
                s.L("{S} " + host + " " + m, R.NextDouble() < 0.2 ? Rd(0.6, 1.6) : Rd(0.05, 0.4));
            }
            s.L("`W^C`0");
            return s.Prompt(Ps, Rd(3, 6));
        }

        // ---- a disassembly scrolling by

        static Sx Disasm(Pane p)
        {
            Sx s = Begin("disasm", "objdump -d --no-show-raw-insn -M intel ./relay | less");
            string[] ins = { "push   rbp", "mov    rbp,rsp", "sub    rsp,0x{X}", "mov    QWORD PTR [rbp-0x{X}],rdi", "mov    DWORD PTR [rbp-0x{X}],esi", "lea    rax,[rip+0x{XX}]        # {A}", "mov    rdi,rax", "call   {A} <memcpy@plt>", "cmp    DWORD PTR [rbp-0x{X}],0x{X}", "jle    {A}", "xor    eax,eax", "mov    eax,DWORD PTR [rbp-0x{X}]", "add    eax,0x{X}", "movzx  eax,BYTE PTR [rax]", "test   eax,eax", "je     {A}", "leave", "ret", "nop    WORD PTR cs:[rax+rax*1+0x0]", "call   {A} <relay_send>", "mov    rsi,QWORD PTR [rbp-0x{X}]", "shl    rax,0x{X}" };
            int addr = 0x401000 + Ri(0, 0x3000);
            string[] fn = { "relay_send", "relay_recv", "frame_decode", "session_open", "key_rotate", "queue_push" };
            int lines = Ri(120, 260);
            for (int i = 0; i < lines; i++)
            {
                if (i % 22 == 0)
                {
                    s.L("").L(T.Y(addr.ToString("x16")) + " <" + T.G(fn[R.Next(fn.Length)]) + ">:", 0.05);
                }
                string t = ins[R.Next(ins.Length)];
                t = t.Replace("{XX}", Ri(16, 4000).ToString("x")).Replace("{X}", Ri(8, 255).ToString("x")).Replace("{A}", (0x401000 + Ri(0, 0x4000)).ToString("x"));
                s.L("  " + T.K(addr.ToString("x") + ":") + "   " + T.C(t), Rd(0.012, 0.06));
                addr += Ri(1, 8);
            }
            return s.Prompt(Ps, Rd(3, 6));
        }

        // ---- a compile

        static Sx Build(Pane p)
        {
            Sx s = Begin("build", "make -j16");
            string[] dirs = { "core", "net", "crypto", "store", "relay", "util", "proto" };
            string[] files = { "session", "frame", "buffer", "cipher", "queue", "socket", "route", "index", "codec", "pool", "timer", "hash", "log", "config", "stream" };
            List<string> pairs = new List<string>();
            foreach (string dd in dirs) foreach (string ff in files) pairs.Add(dd + "/" + ff);
            for (int k = pairs.Count - 1; k > 0; k--) { int j = R.Next(k + 1); string tmp = pairs[k]; pairs[k] = pairs[j]; pairs[j] = tmp; }
            int total = Math.Min(pairs.Count, Ri(60, 105));
            for (int i = 1; i <= total; i++)
            {
                int pct = i * 100 / total;
                string d = pairs[i - 1].Split('/')[0], f = pairs[i - 1].Split('/')[1];
                bool cpp = R.NextDouble() < 0.5;
                double cr = R.NextDouble();      // most files are quick, some are big, now and then one takes a long time
                s.L(T.G("[" + pct.ToString().PadLeft(3) + "%]") + " Building " + (cpp ? "CXX" : "C") + " object src/" + d + "/CMakeFiles/" + d + ".dir/" + f + (cpp ? ".cpp.o" : ".c.o"), cr < 0.7 ? Rd(0.05, 0.3) : cr < 0.93 ? Rd(0.5, 1.3) : Rd(1.8, 4.5));
                if (R.NextDouble() < 0.03) s.L(T.Y("src/" + d + "/" + f + ".c:" + Ri(10, 400) + ":" + Ri(3, 40) + ": warning: unused variable 'tmp' [-Wunused-variable]"), 0.05);
            }
            s.L(T.G("[100%]") + " Linking C executable relay").L(T.G("[100%]") + " Built target relay", 0.5);
            return s.Prompt(Ps, Rd(3, 6));
        }

        // ---- a sweep of the made up network

        static Sx Sweep(Pane p)
        {
            Sx s = Begin("sweep", "./nodesweep " + Net.Prefix + "0/24 --fast");
            s.L(T.B("[*]") + " nodesweep 2.4   range " + Net.Prefix + "0/24   256 addresses", 0.6);
            int up = 0;
            int shown = 0;
            foreach (Tick k in Pace(0.25))
            {
                int end = Math.Min(255, (int)(k.F * 256));
                if (end > shown && R.NextDouble() < 0.5)
                {
                    Node nd = Net.Nodes[R.Next(Net.Nodes.Count)];
                    s.L(T.G("[+]") + " " + nd.Ip.PadRight(15) + " " + nd.Name.PadRight(10) + " up   rtt " + (R.NextDouble() * 6 + 0.3).ToString("0.0", CultureInfo.InvariantCulture) + " ms   ports " + Pick("22,443", "22,80,443", "443", "22", "80,8080", "5432"), 0.03);
                    up++;
                }
                shown = Math.Max(shown, end);
                s.Foot(Bar(k.F, 40) + " " + end + "/256   " + up + " up").Wait(k.Wait);
            }
            s.FootOff().L("").L(T.B("[*]") + " done: " + up + " hosts up of 256 in " + Rd(8, 40).ToString("0.0", CultureInfo.InvariantCulture) + " s");
            return s.Prompt(Ps, Rd(3, 7));
        }

        // ---- files going over the wire

        static Sx Transfer(Pane p)
        {
            Node n = Net.Any();
            Sx s = Begin("sync", "rsync -avz --progress ./shards/ deploy@" + n.Ip + ":/srv/store/");
            s.L("sending incremental file list", 0.6);
            int files = Ri(3, 5);
            for (int i = 0; i < files; i++)
            {
                string name = "shard_" + Ri(1000, 9999) + ".bin";
                long size = Ri(20, 900) * 1000000L;
                s.L(name, 0.1);
                foreach (Tick k in Pace(0.15))
                {
                    long sent = (long)(k.F * size);
                    double rate = k.Slow ? Rd(0.0, 4.0) : Rd(30, 90);
                    int eta = (int)((1 - k.F) * (k.Slow ? Rd(40, 200) : Rd(8, 14)));
                    s.Foot(sent.ToString("N0", CultureInfo.InvariantCulture).PadLeft(15) + " " + ((int)(k.F * 100)).ToString().PadLeft(3) + "%   " + rate.ToString("0.00", CultureInfo.InvariantCulture) + "MB/s    " + (eta / 3600) + ":" + (eta / 60 % 60).ToString("00") + ":" + (eta % 60).ToString("00")).Wait(k.Wait);
                }
                s.FootOff().L(size.ToString("N0", CultureInfo.InvariantCulture).PadLeft(15) + " 100%   " + Rd(30, 90).ToString("0.00", CultureInfo.InvariantCulture) + "MB/s    0:00:" + Ri(1, 9).ToString("00") + " (xfr#" + (i + 1) + ", to-chk=" + (files - i - 1) + "/" + files + ")", 0.05);
            }
            s.L("").L("sent 4,120,331,092 bytes  received 412 bytes  61,442,100.00 bytes/sec").L("total size is 4,119,908,311  speedup is 1.00");
            return s.Prompt(Ps, Rd(3, 7));
        }

        // ---- link status panel

        static Sx Uplink(Pane p)
        {
            Sx s = Begin("links", "watch -n1 ./linkstat");
            s.Wait(0.3).Clear();
            string[] names = { "uplink-a", "uplink-b", "mesh-01", "mesh-02", "tunnel-07", "tunnel-12", "relay-eu", "relay-us", "relay-ap" };
            double[] rx = new double[names.Length], tx = new double[names.Length];
            for (int i = 0; i < names.Length; i++) { rx[i] = Rd(50, 900); tx[i] = Rd(10, 300); }
            s.Loop(Rd(30, 60), 0.7, delegate (double t)
            {
                List<string> o = new List<string>();
                o.Add("Every 1.0s: ./linkstat" + new string(' ', Math.Max(1, p.Cols - 24 - 24)) + DateTime.Now.ToString("ddd MMM d HH:mm:ss yyyy", CultureInfo.InvariantCulture));
                o.Add("");
                o.Add(T.W("LINK".PadRight(11) + "STATE   " + "RX Mb/s".PadLeft(9) + "TX Mb/s".PadLeft(9) + "  LOAD".PadRight(8) + "RTT    LOSS"));
                for (int i = 0; i < names.Length; i++)
                {
                    rx[i] = Math.Max(5, Math.Min(990, rx[i] + Rd(-60, 60))); tx[i] = Math.Max(1, Math.Min(400, tx[i] + Rd(-25, 25)));
                    double load = rx[i] / 1000.0;
                    bool warn = load > 0.85;
                    o.Add(names[i].PadRight(11) + (warn ? T.Y("DEGR ") : T.G("UP   ")) + "  " + rx[i].ToString("0.0", CultureInfo.InvariantCulture).PadLeft(9) + tx[i].ToString("0.0", CultureInfo.InvariantCulture).PadLeft(9) + "  " + Bar(load, 10) + " " + (8 + i * 11 + Ri(0, 4)).ToString().PadLeft(3) + "ms " + (warn ? T.Y("0.4%") : "0.0%"));
                }
                o.Add("");
                o.Add("sessions " + T.W(Ri(41200, 41900).ToString("N0", CultureInfo.InvariantCulture)) + "   handshakes/s " + T.W(Ri(80, 140).ToString()) + "   dropped " + T.W(Ri(0, 9).ToString()));
                return o.ToArray();
            });
            return s.Prompt(Ps, Rd(2, 4));
        }

        // ---- a stream of data

        static Sx Stream(Pane p)
        {
            Sx s = Begin("stream", "./tap --feed " + Pick("node-" + Ri(10, 99), "relay-" + Ri(1, 9)) + " | decode --hex");
            int lines = Ri(140, 320);
            for (int i = 0; i < lines; i++)
            {
                StringBuilder sb = new StringBuilder();
                int cols = Math.Min(p.Cols - 2, 96);
                bool hot = R.NextDouble() < 0.08;
                for (int c = 0; c < cols; c += 2) sb.Append(Hex(2));
                string line = sb.ToString();
                if (hot) { int a = R.Next(Math.Max(1, line.Length - 20)); line = T.G(line.Substring(0, a)) + T.W(line.Substring(a, Math.Min(12, line.Length - a))) + T.G(line.Substring(a + Math.Min(12, line.Length - a))); }
                else line = T.G(line);
                s.L(line, Rd(0.012, 0.05));
                if (R.NextDouble() < 0.025) s.L(T.B("[*]") + " frame " + Ri(1000, 99999) + "  crc " + T.G("ok") + "  seq " + Ri(1, 9999), 0.2);
            }
            return s.Prompt(Ps, Rd(3, 6));
        }
    }
}
