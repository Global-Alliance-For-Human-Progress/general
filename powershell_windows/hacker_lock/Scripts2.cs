// More sessions for the panes (see Scripts.cs). Made up, like the rest.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace HackerLock
{
    // a shuffled run through a list: nothing comes twice until everything has come once
    class Cycle
    {
        readonly Random r = Net.R;
        readonly int n;
        int[] o; int i, last = -1;
        public Cycle(int n) { this.n = n; Shuffle(); }
        void Shuffle() { o = new int[n]; for (int k = 0; k < n; k++) o[k] = k; for (int k = n - 1; k > 0; k--) { int j = r.Next(k + 1); int t = o[k]; o[k] = o[j]; o[j] = t; } i = 0; }
        public int Next()
        {
            if (i >= n) { Shuffle(); if (n > 1 && o[0] == last) { int t = o[0]; o[0] = o[1]; o[1] = t; } }
            last = o[i]; return o[i++];
        }
    }

    static partial class Scripts
    {
        static string F1(double v) { return v.ToString("0.0", CultureInfo.InvariantCulture); }
        static string Pc(int cols, int used) { return new string(' ', Math.Max(1, cols - used)); }

        // ---- sockets

        static Sx Connections(Pane p)
        {
            Node n = Net.Any();
            Sx s = Begin("sockets", "ss -tnp state established");
            s.L("Recv-Q Send-Q   Local Address:Port      Peer Address:Port   Process", 0.05);
            int rows = Ri(22, 40);
            string[] procs = { "sshd", "nginx", "relay", "postgres", "node", "python3", "java", "rsync" };
            for (int i = 0; i < rows; i++)
            {
                string pr = procs[R.Next(procs.Length)];
                s.L(Ri(0, 3).ToString().PadLeft(6) + " " + (Ri(0, 2) * 412).ToString().PadLeft(6) + "   " + (Net.Me + ":" + Pick("22", "443", "5432", "8080", "9000")).PadRight(24) + (Ip() + ":" + Ri(32768, 60999)).PadRight(24) + " users:((\"" + pr + "\",pid=" + Ri(300, 40000) + ",fd=" + Ri(3, 60) + "))", Rd(0.02, 0.08));
            }
            return s.Prompt(Ps, Rd(3, 6));
        }

        // ---- a live trace of the route to a node

        static Sx Mtr(Pane p)
        {
            Node n = Net.Any();
            Sx s = Begin("route", "mtr -n -w " + n.Ip);
            s.Wait(0.3).Clear();
            int hops = Ri(6, 10);
            string[] ips = new string[hops]; double[] avg = new double[hops]; double[] loss = new double[hops];
            double lat = 0.4;
            for (int i = 0; i < hops; i++) { ips[i] = i == hops - 1 ? n.Ip : (i == 0 ? "10.10.0.1" : "172." + Ri(16, 31) + "." + Ri(0, 255) + "." + Ri(1, 254)); lat += Rd(0.5, 14); avg[i] = lat; loss[i] = R.NextDouble() < 0.15 ? Rd(0.5, 6) : 0; }
            s.Loop(Rd(25, 55), 0.5, delegate (double t)
            {
                List<string> o = new List<string>();
                int snt = 1 + (int)(t * 2);
                o.Add("                  My traceroute  [v0.95]");
                o.Add("hackbox (" + Net.Me + ") -> " + n.Ip + "            " + DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ssK", CultureInfo.InvariantCulture).Replace(":00", ""));
                o.Add("Keys:  Help   Display mode   Restart statistics   Order of fields   quit");
                o.Add("                                       Packets               Pings");
                o.Add(" Host".PadRight(34) + "Loss%   Snt   Last   Avg  Best  Wrst StDev");
                for (int i = 0; i < hops; i++)
                {
                    double last = avg[i] + Rd(-0.6, 2.2);
                    string ls = (loss[i] > 0 ? F1(loss[i]) : "0.0") + "%";
                    o.Add((" " + (i + 1) + ". ").PadRight(4) + ips[i].PadRight(30) + (loss[i] > 0 ? T.Y(ls.PadLeft(6)) : ls.PadLeft(6)) + "  " + snt.ToString().PadLeft(4) + "  " + F1(last).PadLeft(5) + " " + F1(avg[i]).PadLeft(5) + " " + F1(avg[i] * 0.8).PadLeft(5) + " " + F1(avg[i] * 1.7 + 1).PadLeft(5) + " " + F1(Rd(0.1, 2.4)).PadLeft(5));
                }
                return o.ToArray();
            });
            return s.Prompt(Ps, Rd(2, 4));
        }

        // ---- gpus under load

        static Sx Gpu(Pane p)
        {
            Sx s = Begin("gpu", "watch -n1 gpustat");
            s.Wait(0.3).Clear();
            double[] temp = new double[4], util = new double[4], mem = new double[4];
            for (int i = 0; i < 4; i++) { temp[i] = Rd(58, 74); util[i] = Rd(80, 100); mem[i] = Rd(15000, 23000); }
            string[] job = { "hashd/4412", "render/9120", "index/2217", "train/7781" };
            s.Loop(Rd(30, 60), 0.8, delegate (double t)
            {
                List<string> o = new List<string>();
                o.Add("Every 1.0s: gpustat" + Pc(p.Cols, 19 + 24) + DateTime.Now.ToString("ddd MMM d HH:mm:ss yyyy", CultureInfo.InvariantCulture));
                o.Add("");
                o.Add("hackbox  " + DateTime.Now.ToString("ddd MMM d HH:mm:ss yyyy", CultureInfo.InvariantCulture) + "  535.129.03");
                for (int i = 0; i < 4; i++)
                {
                    temp[i] = Math.Max(45, Math.Min(86, temp[i] + Rd(-1.5, 1.5))); util[i] = Math.Max(20, Math.Min(100, util[i] + Rd(-9, 9))); mem[i] = Math.Max(2000, Math.Min(24500, mem[i] + Rd(-300, 300)));
                    string tc = temp[i] > 80 ? T.R(((int)temp[i]) + "'C") : temp[i] > 70 ? T.Y(((int)temp[i]) + "'C") : T.G(((int)temp[i]) + "'C");
                    o.Add(T.C("[" + i + "]") + " " + T.B("NVIDIA GeForce RTX 4090") + " | " + tc + ", " + T.G(((int)util[i]).ToString().PadLeft(3) + " %") + " | " + T.Y(((int)mem[i]).ToString().PadLeft(5)) + " / 24564 MB | " + T.K(job[i] + "(" + ((int)mem[i] - 300) + "M)"));
                }
                return o.ToArray();
            });
            return s.Prompt(Ps, Rd(2, 4));
        }

        // ---- who is using the bandwidth

        static Sx Bandwidth(Pane p)
        {
            Sx s = Begin("iftop", "sudo iftop -i eth0 -n -N");
            s.L("[sudo] password for kali: ", 0).Wait(1.2).Clear();
            int peers = 12;
            string[] ip = new string[peers]; double[] rate = new double[peers];
            for (int i = 0; i < peers; i++) { ip[i] = Ip(); rate[i] = R.NextDouble() * R.NextDouble() * 900; }
            s.Loop(Rd(30, 60), 0.9, delegate (double t)
            {
                List<string> o = new List<string>();
                o.Add(T.K("interface: eth0   IP address is: " + Net.Me));
                o.Add("");
                for (int i = 0; i < peers; i++) rate[i] = Math.Max(0.1, Math.Min(990, rate[i] + Rd(-70, 70) * (rate[i] > 200 ? 1 : 0.2)));
                List<int> order = new List<int>(); for (int i = 0; i < peers; i++) order.Add(i);
                order.Sort(delegate (int a, int b) { return rate[b].CompareTo(rate[a]); });
                int k = 0;
                foreach (int i in order)
                {
                    if (k >= p.Rows - 5) break;
                    int bar = (int)(rate[i] / 1000.0 * Math.Max(8, p.Cols - 56));
                    o.Add(Net.Me.PadRight(16) + " => " + ip[i].PadRight(16) + F1(rate[i]).PadLeft(8) + "Mb " + F1(rate[i] * 0.8).PadLeft(8) + "Mb " + T.G(new string('=', Math.Max(1, bar))));
                    o.Add("".PadRight(16) + " <= " + ip[i].PadRight(16) + F1(rate[i] * 0.2).PadLeft(8) + "Mb " + F1(rate[i] * 0.15).PadLeft(8) + "Mb " + T.C(new string('-', Math.Max(1, bar / 3))));
                    k += 2;
                }
                return o.ToArray();
            });
            return s.Prompt(Ps, Rd(2, 4));
        }

        // ---- vmstat

        static Sx Vmstat(Pane p)
        {
            Sx s = Begin("vmstat", "vmstat 1");
            s.L("procs -----------memory---------- ---swap-- -----io---- -system-- ------cpu-----", 0.02).L(" r  b   swpd   free   buff  cache   si   so    bi    bo   in   cs us sy id wa st", 0.5);
            int free = Ri(2000000, 9000000), cache = Ri(4000000, 12000000);
            int n = Ri(50, 110);
            for (int i = 0; i < n; i++)
            {
                free = Math.Max(500000, free + Ri(-90000, 90000)); cache = Math.Max(500000, cache + Ri(-60000, 60000));
                int us = Ri(2, 70), sy = Ri(1, 25), wa = Ri(0, 6), id = Math.Max(0, 100 - us - sy - wa);
                s.L(Ri(0, 9).ToString().PadLeft(2) + " " + Ri(0, 2).ToString().PadLeft(2) + " " + "0".PadLeft(6) + " " + free.ToString().PadLeft(6) + " " + Ri(90000, 99000).ToString().PadLeft(6) + " " + cache.ToString().PadLeft(6) + " " + "0".PadLeft(4) + " " + "0".PadLeft(4) + " " + Ri(0, 4000).ToString().PadLeft(5) + " " + Ri(0, 9000).ToString().PadLeft(5) + " " + Ri(800, 9000).ToString().PadLeft(4) + " " + Ri(1500, 24000).ToString().PadLeft(5) + " " + us.ToString().PadLeft(2) + " " + sy.ToString().PadLeft(2) + " " + id.ToString().PadLeft(2) + " " + wa.ToString().PadLeft(2) + "  0", 0.45);
            }
            return s.Prompt(Ps, Rd(2, 4));
        }

        // ---- the journal of a service

        static Sx Journal(Pane p)
        {
            string svc = Pick("relay", "indexer", "gateway", "vaultd", "scheduler");
            Node n = Net.Any();
            Sx s = Begin("journal", "journalctl -fu " + svc + ".service");
            s.L("-- Journal begins at " + DateTime.Now.AddDays(-9).ToString("ddd yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " CET. --", 0.4);
            string[] m = {
                "level=info msg=\"peer connected\" peer={IP}:{Q} session={H}", "level=info msg=\"peer closed\" peer={IP}:{Q} reason=eof bytes={N}", "level=debug msg=\"frame decoded\" seq={N} len={L}",
                "level=info msg=\"shard rotated\" id={Q} size=412MiB", "level=warn msg=\"slow consumer\" queue=ingest depth={L} lag=120ms", "level=info msg=\"checkpoint written\" lsn=0/{H}",
                "level=info msg=\"config reloaded\" rev={Q}", "level=warn msg=\"retrying upstream\" attempt=2 upstream={IP}:443", "level=info msg=\"cache evicted\" keys={L} ratio=0.07",
                "level=debug msg=\"heartbeat\" node=" + n.Name + " rtt=3ms", "level=info msg=\"key rotated\" kid={H}", "level=info msg=\"tls handshake complete\" peer={IP} cipher=TLS_AES_256_GCM_SHA384",
                "level=error msg=\"upstream timeout\" upstream={IP}:8080 after=5000ms", "level=info msg=\"job done\" job=compact-{Q} took=3.2s", "level=debug msg=\"gc\" freed={N}B pause=1.1ms", "level=info msg=\"listener ready\" addr=0.0.0.0:9000" };
            Cycle cy = new Cycle(m.Length);
            int count = Ri(45, 90);
            for (int i = 0; i < count; i++)
            {
                string t = m[cy.Next()].Replace("{IP}", Ip()).Replace("{Q}", Ri(1000, 60000).ToString()).Replace("{H}", Hex(12)).Replace("{N}", Ri(1000, 9999999).ToString()).Replace("{L}", Ri(8, 4096).ToString());
                string col = t.Contains("level=error") ? "R" : t.Contains("level=warn") ? "Y" : "0";
                s.L("{S} " + n.Name + " " + svc + "[" + Ri(400, 9000) + "]: " + (col == "0" ? t : "`" + col + t + "`0"), R.NextDouble() < 0.15 ? Rd(0.5, 1.4) : Rd(0.08, 0.45));
            }
            s.L("`W^C`0");
            return s.Prompt(Ps, Rd(3, 6));
        }

        // ---- kernel messages

        static Sx Dmesg(Pane p)
        {
            Sx s = Begin("dmesg", "sudo dmesg -w");
            s.L("[sudo] password for kali: ", 0).Wait(1.0);
            string[] m = {
                "usb 3-2: new high-speed USB device number {N} using xhci_hcd", "usb 3-2: New USB device found, idVendor=0781, idProduct=5581, bcdDevice= 1.00", "usb-storage 3-2:1.0: USB Mass Storage device detected",
                "sd 6:0:0:0: [sdb] 62533296 512-byte logical blocks: (32.0 GB/29.8 GiB)", "sd 6:0:0:0: [sdb] Attached SCSI removable disk", "nvme nvme0: 16/0/0 default/read/poll queues",
                "e1000e 0000:00:1f.6 eth0: NIC Link is Up 1000 Mbps Full Duplex, Flow Control: Rx/Tx", "IPv6: ADDRCONF(NETDEV_CHANGE): eth0: link becomes ready", "TCP: request_sock_TCP: Possible SYN flooding on port 443. Sending cookies.",
                "EXT4-fs (dm-1): re-mounted. Opts: errors=remount-ro. Quota mode: none.", "audit: type=1400 audit({U}:{N}): apparmor=\"STATUS\" operation=\"profile_replace\" profile=\"unconfined\"", "bridge: filtering via arp/ip/ip6tables is no longer available by default",
                "docker0: port 1(veth{H}) entered forwarding state", "thermal thermal_zone2: critical temperature reached, shutting down? no: trip point cleared", "mce: CPU{N}: Core temperature above threshold, cpu clock throttled", "mce: CPU{N}: Core temperature/speed normal",
                "perf: interrupt took too long ({L} > 2500), lowering kernel.perf_event_max_sample_rate to 79000", "wireguard: wg0: Peer {N} created", "Bluetooth: hci0: Opcode 0x0c03 failed: -110", "nf_conntrack: nf_conntrack: table full, dropping packet" };
            Cycle cy = new Cycle(m.Length);
            double up = Rd(2000, 90000);
            int count = Ri(35, 60);
            for (int i = 0; i < count; i++)
            {
                up += Rd(0.1, 40);
                string t = m[cy.Next()].Replace("{N}", Ri(2, 12).ToString()).Replace("{H}", Hex(7)).Replace("{L}", Ri(2600, 9000).ToString()).Replace("{U}", Ri(100000, 999999) + "." + Ri(100, 999));
                s.L(T.K("[" + up.ToString("0.000000", CultureInfo.InvariantCulture).PadLeft(12) + "]") + " " + t, R.NextDouble() < 0.2 ? Rd(0.6, 1.8) : Rd(0.05, 0.4));
            }
            s.L("`W^C`0");
            return s.Prompt(Ps, Rd(3, 6));
        }

        // ---- a container's log

        static Sx DockerLogs(Pane p)
        {
            string c = Pick("relay-edge-1", "indexer-3", "gateway-2", "queue-worker-5");
            Sx s = Begin("containers", "docker logs -f --tail 5 " + c);
            string[] m = { "request served", "batch committed", "cache miss", "peer joined", "lease renewed", "snapshot taken", "rate limit applied", "route updated", "token refreshed", "index merged", "worker idle", "retry scheduled" };
            Cycle cy = new Cycle(m.Length);
            int count = Ri(40, 80);
            for (int i = 0; i < count; i++)
            {
                s.L(T.K("{Y}T{t}.") + Ri(100, 999) + T.K("Z") + " " + T.G("INFO ") + " " + m[cy.Next()] + " " + T.C("id=") + Hex(8) + " " + T.C("ms=") + Ri(1, 340), Rd(0.1, 0.5));
            }
            s.L("`W^C`0");
            return s.Prompt(Ps, Rd(3, 6));
        }

        // ---- source code and what changed in it

        static string Id() { return Pick("frame", "queue", "ctx", "peer", "shard", "buf", "key", "node", "sess", "blk") + Pick("_len", "_idx", "_max", "_ptr", "_cnt", "_off", "", "_tmp"); }
        static string Fn() { return Pick("decode", "encode", "flush", "rotate", "verify", "route", "merge", "drain", "seal", "open") + "_" + Pick("frame", "queue", "shard", "peer", "block", "key"); }

        static string CodeLine()
        {
            string a = Id(), b = Id(), f = Fn();
            switch (R.Next(16))
            {
                case 0: return "    if (" + a + " < " + Ri(2, 64) + ") return -EINVAL;";
                case 1: return "    " + a + " = load32(" + b + " + " + Ri(0, 60) + ");";
                case 2: return "    for (size_t i = 0; i < " + a + "; i++) {";
                case 3: return "        buf[i] ^= key[i % 32];";
                case 4: return "    }";
                case 5: return "    memcpy(" + a + ", src, " + b + ");";
                case 6: return "    if (!ctx->" + a + ") goto out;";
                case 7: return "    ctx->" + a + " = " + b + " + " + Ri(1, 9) + ";";
                case 8: return "    ret = " + f + "(ctx, " + a + ", " + b + ");";
                case 9: return "    if (ret < 0) {";
                case 10: return "        log_warn(\"" + f + " failed: %d\", ret);";
                case 11: return "        return ret;";
                case 12: return "    while (queue_len(q) > " + Ri(8, 512) + ") drain(q);";
                case 13: return "    /* " + Pick("keep the order", "bounded by the window", "checked by the caller", "see rfc 8446", "do not reorder") + " */";
                case 14: return "    uint8_t " + a + "[" + Pick("16", "32", "64", "256") + "];";
                default: return "    ctx->seq++;";
            }
        }

        static readonly string[] Kw = { "if", "for", "while", "return", "goto", "static", "struct", "const", "int", "uint8_t", "uint32_t", "size_t", "void", "sizeof" };

        // colours a line of code: keywords, numbers, strings and comments
        static string Hl(string line)
        {
            if (line.Trim().StartsWith("/*")) return T.K(line);
            StringBuilder sb = new StringBuilder();
            int i = 0;
            while (i < line.Length)
            {
                char c = line[i];
                if (c == '"') { int j = line.IndexOf('"', i + 1); if (j < 0) j = line.Length - 1; sb.Append(T.Y(line.Substring(i, j - i + 1))); i = j + 1; continue; }
                if (char.IsDigit(c)) { int j = i; while (j < line.Length && (char.IsLetterOrDigit(line[j]))) j++; sb.Append(T.M(line.Substring(i, j - i))); i = j; continue; }
                if (char.IsLetter(c) || c == '_')
                {
                    int j = i; while (j < line.Length && (char.IsLetterOrDigit(line[j]) || line[j] == '_')) j++;
                    string w = line.Substring(i, j - i);
                    sb.Append(Array.IndexOf(Kw, w) >= 0 ? T.C(w) : (j < line.Length && line[j] == '(' ? T.G(w) : w));
                    i = j; continue;
                }
                sb.Append(c); i++;
            }
            return sb.ToString();
        }

        static Sx CodeView(Pane p)
        {
            string file = "src/" + Pick("relay", "core", "store", "net") + "/" + Pick("frame", "queue", "session", "shard", "route") + ".c";
            Sx s = Begin("source", "bat " + file);
            s.L(T.K("File: ") + file, 0.05).L(T.K(new string('-', Math.Min(p.Cols - 1, 60))), 0.05);
            int n = 1;
            s.L(T.K((n++).ToString().PadLeft(4) + " |") + " " + Hl("#include <stdint.h>"), 0.02).L(T.K((n++).ToString().PadLeft(4) + " |") + " " + Hl("#include \"" + Pick("ctx", "proto", "log") + ".h\""), 0.02).L(T.K((n++).ToString().PadLeft(4) + " |"), 0.02);
            int funcs = Ri(3, 6);
            for (int f = 0; f < funcs; f++)
            {
                s.L(T.K((n++).ToString().PadLeft(4) + " |") + " " + Hl("static int " + Fn() + "(struct ctx *ctx, const uint8_t *buf, size_t len) {"), 0.03);
                int body = Ri(6, 14);
                for (int i = 0; i < body; i++) s.L(T.K((n++).ToString().PadLeft(4) + " |") + " " + Hl(CodeLine()), Rd(0.02, 0.08));
                s.L(T.K((n++).ToString().PadLeft(4) + " |") + " " + Hl("    return 0;"), 0.02).L(T.K((n++).ToString().PadLeft(4) + " |") + " }", 0.02).L(T.K((n++).ToString().PadLeft(4) + " |"), 0.03);
                if (R.NextDouble() < 0.5) s.Wait(Rd(0.2, 0.8));
            }
            return s.Prompt(Ps, Rd(3, 6));
        }

        static Sx GitDiff(Pane p)
        {
            string file = "src/" + Pick("relay", "core", "store", "net") + "/" + Pick("frame", "queue", "session", "shard", "route") + ".c";
            Sx s = Begin("diff", "git diff HEAD~2 -- " + file);
            string h1 = Hex(7), h2 = Hex(7);
            s.L(T.W("diff --git a/" + file + " b/" + file), 0.03).L(T.W("index " + h1 + ".." + h2 + " 100644"), 0.03).L(T.W("--- a/" + file), 0.03).L(T.W("+++ b/" + file), 0.05);
            int hunks = Ri(3, 6);
            int line = Ri(20, 300);
            for (int h = 0; h < hunks; h++)
            {
                int add = Ri(1, 5), del = Ri(0, 3), ctx = Ri(3, 4);
                s.L(T.C("@@ -" + line + "," + (ctx * 2 + del) + " +" + line + "," + (ctx * 2 + add) + " @@ ") + Hl("static int " + Fn() + "(struct ctx *ctx)"), 0.05);
                for (int i = 0; i < ctx; i++) s.L(" " + Hl(CodeLine()), Rd(0.02, 0.07));
                for (int i = 0; i < del; i++) s.L(T.R("-" + CodeLine()), Rd(0.03, 0.1));
                for (int i = 0; i < add; i++) s.L(T.G("+" + CodeLine()), Rd(0.03, 0.1));
                for (int i = 0; i < ctx; i++) s.L(" " + Hl(CodeLine()), Rd(0.02, 0.07));
                line += Ri(40, 200);
                s.Wait(Rd(0.1, 0.5));
            }
            return s.Prompt(Ps, Rd(3, 6));
        }

        // ---- a query and its table

        static Sx SqlQuery(Pane p)
        {
            Node n = Net.Any();
            Sx s = Begin("psql", "psql -h " + n.Ip + " -U svc -d sessions");
            s.Wait(0.8).L("psql (14.9 (Ubuntu 14.9-0ubuntu0.22.04.1))").L("Type \"help\" for help.", 0.3).L("");
            string db = "sessions=> ";
            s.Prompt(db, 0.6).Cmd("select id, node, state, rx_bytes, updated from sessions order by updated desc limit 12;", 14);
            List<Node> ns = Net.Nodes;
            s.L("  id   |  node   | state  |  rx_bytes  |       updated       ", 0.05).L("-------+---------+--------+------------+---------------------", 0.05);
            for (int i = 0; i < 12; i++)
            {
                s.L(" " + Ri(10000, 99999) + " | " + ns[R.Next(ns.Count)].Name.PadRight(7) + " | " + Pick("open  ", "open  ", "closed", "idle  ") + " | " + Ri(1000000, 999999999).ToString().PadLeft(10) + " | " + DateTime.Now.AddSeconds(-i * Ri(2, 40)).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture), 0.05);
            }
            s.L("(12 rows)").L("", 0.3);
            s.Prompt(db, 0.9).Cmd("select node, count(*), sum(rx_bytes) from sessions group by node order by 3 desc limit 6;", 14);
            s.L("  node   | count  |     sum      ", 0.05).L("---------+--------+--------------", 0.05);
            long sum = Ri(400, 900) * 100000000L;
            for (int i = 0; i < 6; i++) { s.L(" " + ns[R.Next(ns.Count)].Name.PadRight(7) + " | " + Ri(4000, 90000).ToString().PadLeft(6) + " | " + sum.ToString().PadLeft(12), 0.05); sum -= Ri(10, 80) * 10000000L; }
            s.L("(6 rows)").L("", 0.3);
            s.Prompt(db, 1.0).Cmd("\\q");
            return s.Prompt(Ps, Rd(2, 4));
        }

        // ---- a python session

        static Sx IPython(Pane p)
        {
            Sx s = Begin("python", "ipython");
            s.Wait(0.9).L("Python 3.11.6 (main, Oct  8 2023, 05:06:43) [GCC 13.2.0]").L("Type 'copyright', 'credits' or 'license' for more information").L("IPython 8.18.1 -- An enhanced Interactive Python. Type '?' for help.", 0.3).L("");
            int n = 1;
            string[] nodes = { "edge02", "vault05", "core03", "relay01", "mirror07" };
            Action<string, string[]> step = delegate (string code, string[] outl)
            {
                s.Prompt("In [`G" + n + "`0]: ", Rd(0.5, 1.3)).Cmd(code, 15);
                if (outl != null && outl.Length > 0) { s.L("Out[`R" + n + "`0]: " + outl[0], 0.05); for (int i = 1; i < outl.Length; i++) s.L(outl[i], 0.04); }
                if (outl != null && outl.Length > 0) s.L("");
                n++;
            };
            step("import numpy as np, pandas as pd", null);
            step("df = pd.read_parquet('sessions_" + DateTime.Now.ToString("MMdd", CultureInfo.InvariantCulture) + ".parquet'); df.shape", new string[] { "(" + Ri(1000000, 9000000).ToString("N0", CultureInfo.InvariantCulture).Replace(",", "") + ", 14)" });
            if (R.Next(2) == 0) step("df.groupby('node').rx_bytes.sum().nlargest(3)", new string[] { "node", nodes[0].PadRight(8) + Ri(100, 999) + "039291872", nodes[1].PadRight(8) + Ri(100, 999) + "122001233", nodes[2].PadRight(8) + Ri(100, 999) + "998120041", "Name: rx_bytes, dtype: int64" });
            step("x = np.random.default_rng(" + Ri(1, 99) + ").normal(size=10**6); x.mean(), x.std()", new string[] { "(" + Rd(-0.002, 0.002).ToString("0.000000", CultureInfo.InvariantCulture) + ", " + Rd(0.998, 1.002).ToString("0.000000", CultureInfo.InvariantCulture) + ")" });
            step("(df.rtt_ms > 250).mean()", new string[] { Rd(0.001, 0.02).ToString("0.000000", CultureInfo.InvariantCulture) });
            if (R.Next(2) == 0) step("df.rtt_ms.quantile([.5, .9, .99])", new string[] { "0.50     " + F1(Rd(8, 30)), "0.90     " + F1(Rd(40, 90)), "0.99     " + F1(Rd(120, 400)), "Name: rtt_ms, dtype: float64" });
            s.Prompt("In [`G" + n + "`0]: ", 1.0).Cmd("exit");
            return s.Prompt(Ps, Rd(2, 4));
        }

        // ---- system calls of a process

        static Sx Strace(Pane p)
        {
            int pid = Ri(1000, 30000);
            Sx s = Begin("trace", "sudo strace -f -p " + pid + " -e trace=network,desc");
            s.L("[sudo] password for kali: ", 0).Wait(1.1);
            s.L("strace: Process " + pid + " attached with " + Ri(4, 12) + " threads", 0.3);
            string[] m = {
                "[pid {P}] epoll_wait(5, [{EPOLLIN, {u32=" + "{N}" + ", u64=" + "{N}" + "}}], 1024, -1) = 1", "[pid {P}] read({F}, \"\\27\\3\\3\\0\\32{x}\"..., 16384) = {L}", "[pid {P}] write({F}, \"\\27\\3\\3\\0\\32{x}\"..., {L}) = {L}",
                "[pid {P}] recvfrom({F}, \"GET /v1/status HTTP/1.1\\r\\nHost: \"..., 8192, 0, NULL, NULL) = {L}", "[pid {P}] sendto({F}, \"HTTP/1.1 200 OK\\r\\nContent-Length: \"..., {L}, MSG_NOSIGNAL, NULL, 0) = {L}",
                "[pid {P}] accept4(3, {sa_family=AF_INET, sin_port=htons({Q}), sin_addr=inet_addr(\"{IP}\")}, [16], SOCK_CLOEXEC) = {F}", "[pid {P}] close({F}) = 0", "[pid {P}] futex(0x7f{H}, FUTEX_WAKE_PRIVATE, 1) = 1",
                "[pid {P}] openat(AT_FDCWD, \"/srv/store/shard_{Q}.bin\", O_RDONLY|O_CLOEXEC) = {F}", "[pid {P}] fstat({F}, {st_mode=S_IFREG|0644, st_size={N}, ...}) = 0", "[pid {P}] setsockopt({F}, SOL_TCP, TCP_NODELAY, [1], 4) = 0",
                "[pid {P}] connect({F}, {sa_family=AF_INET, sin_port=htons(5432), sin_addr=inet_addr(\"{IP}\")}, 16) = -1 EINPROGRESS (Operation now in progress)" };
            Cycle cy = new Cycle(m.Length);
            int count = Ri(50, 100);
            for (int i = 0; i < count; i++)
            {
                string t = m[cy.Next()].Replace("{P}", (pid + Ri(0, 9)).ToString()).Replace("{N}", Ri(1000, 99999999).ToString()).Replace("{F}", Ri(5, 60).ToString()).Replace("{L}", Ri(12, 16384).ToString()).Replace("{Q}", Ri(1000, 60000).ToString()).Replace("{IP}", Ip()).Replace("{H}", Hex(10)).Replace("{x}", Hex(4));
                s.L(t, R.NextDouble() < 0.1 ? Rd(0.4, 1.0) : Rd(0.03, 0.2));
            }
            s.L("`W^C`0").L("strace: Process " + pid + " detached");
            return s.Prompt(Ps, Rd(3, 6));
        }
    }
}
