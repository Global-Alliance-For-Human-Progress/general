// Hacker Lock's theme: Person of Interest plus hacking.
using System;
using System.Collections.Generic;
using System.Drawing;

namespace Lock
{
    partial class Theme
    {
        static string[] PoiJob(Random rnd)
        {
            switch (rnd.Next(7))
            {
                case 0: { string net = "10." + rnd.Next(0, 255) + "." + rnd.Next(0, 255) + ".0/24"; return new[] { "scanning " + net, "scan of " + net + " complete: " + rnd.Next(3, 60) + " hosts, " + rnd.Next(1, 30) + " open ports", "scan of " + net + " aborted: host unreachable" }; }
                case 1: return new[] { "decrypting handshake", "handshake decrypted, key recovered (" + Hex(rnd, 8) + ")", "handshake decryption failed: capture corrupt" };
                case 2: { string src = Pick(rnd, PoiSources); return new[] { "cross-referencing " + src, src + ": " + rnd.Next(2, 90) + " matches linked", src + ": source timed out" }; }
                case 3: return new[] { "downloading vault.bin", "vault.bin saved (" + (rnd.Next(10, 90) / 10.0).ToString("0.0") + " MB)", "vault.bin transfer failed: connection reset" };
                case 4: { string ip = Ip(rnd); return new[] { "triangulating " + ip, "position of " + ip + " fixed to " + rnd.Next(2, 40) + " m", "signal from " + ip + " lost" }; }
                case 5: return new[] { "running facial match batch", rnd.Next(5, 400) + " faces matched, " + rnd.Next(0, 6) + " flagged", "facial match batch aborted: feed offline" };
                default: return new[] { "building behaviour model", "behaviour model updated, " + rnd.Next(2, 400) + " new patterns", "behaviour model build failed: not enough data" };
            }
        }

        // ------------------------------------------------------------------ Person of Interest + hacking

        static readonly string[] PoiSources = {
            "DMV RECORDS", "PHONE RECORDS", "TRANSIT CARDS", "CCTV ARCHIVE", "FINANCIAL RECORDS",
            "SATELLITE IMAGERY", "EMAIL METADATA", "PARKING CAMERAS", "HOSPITAL ADMISSIONS", "AIRLINE MANIFESTS"
        };
        static readonly string[] PoiCommands = {
            "nmap -sS -p- 10.0.0.0/24", "hydra -l admin -P rockyou.txt ssh://target", "sqlmap -u site/login --dbs",
            "msfconsole -q -x 'use exploit/multi/handler'", "john --wordlist=dict.txt hashes.txt", "tcpdump -i eth0 -w cap.pcap",
            "aircrack-ng -w list.txt capture.cap", "gobuster dir -u https://target -w common.txt", "cat /etc/shadow | head",
            "ssh -D 9050 relay-03", "openssl enc -d -aes-256-cbc -in vault.bin", "traceroute -T 203.0.113.9"
        };
        static readonly string[] PoiOks = {
            "firewall rule injected", "tunnel established via relay", "certificate pinned", "kernel module loaded",
            "session token captured", "payload staged", "packet filter bypassed", "proxy chain ready (5 hops)",
            "checksum verified", "privilege escalation complete", "backdoor listener active", "logs wiped"
        };
        static readonly string[] PoiWarns = {
            "IDS signature match, rerouting", "latency spike on hop 3", "honeypot suspected at 10.0.4.9",
            "rate limit hit, rotating address", "entropy low, reseeding", "certificate mismatch ignored"
        };

        static string PoiLine(Random rnd)
        {
            switch (rnd.Next(28))
            {
                case 24: return "[AST] ASSET " + rnd.Next(1000, 9999) + " STANDING BY";
                case 25: return "[SYS] PREDICTING " + rnd.Next(2, 9) + " VIOLENT EVENTS IN THE NEXT HOUR";
                case 26: return "[SYS] CORRELATING " + rnd.Next(120, 9000) + " PATTERNS ACROSS " + rnd.Next(3, 9) + " SOURCES";
                case 27: return "[SYS] RELEVANT NUMBER " + rnd.Next(1000, 9999) + " QUEUED FOR ASSET REVIEW";
                case 0: case 1: case 2: return "root@node-" + rnd.Next(1, 99).ToString("00") + ":~# " + Pick(rnd, PoiCommands);
                case 3: case 4: return "[ OK ] " + Pick(rnd, PoiOks);
                case 5: return "[ .. ] scanning " + Ip(rnd) + ":" + new[] { 22, 80, 443, 3389, 8080, 5432 }[rnd.Next(6)];
                case 6: return HexLine(rnd);
                case 7: return "[WARN] " + Pick(rnd, PoiWarns);
                case 8: return "[ OK ] " + Pick(rnd, PoiOks);
                case 9: return "[SYS] SURVEILLANCE NODES ONLINE: " + rnd.Next(41000, 49999);
                case 10: return "[CAM " + rnd.Next(1, 99).ToString("00") + "] SUBJECT " + rnd.Next(1000, 9999) + " ACQUIRED";
                case 11: return "[ID ] FACIAL MATCH " + (88 + rnd.NextDouble() * 11).ToString("0.0") + "%  RECORD LINKED";
                case 12: case 13: return "[NET] CROSS-REFERENCING " + Pick(rnd, PoiSources);
                case 14: return "[SYS] ANALYZING " + rnd.Next(120, 900) + " SUBJECTS IN VIEW";
                case 15: return "[NET] " + Pick(rnd, PoiSources) + ": " + rnd.Next(2, 90) + " MATCHES";
                case 16: return "[SYS] NUMBER RECEIVED " + Ssn(rnd);
                case 17: return "[SYS] ANOMALY SCORE " + (rnd.Next(1, 90) / 100.0).ToString("0.00") + " ON " + Pick(rnd, PoiSources);
                case 18: return "[SYS] " + rnd.Next(2, 40) + " NUMBERS UNDER OBSERVATION IN SECTOR " + rnd.Next(1, 40).ToString("00");
                case 19: return "[SYS] NEURAL LINKS RECALCULATED, " + rnd.Next(100, 9000) + " SYNAPSES";
                case 20: return "[SYS] THREAT MODEL UPDATED, " + rnd.Next(2, 60) + " NEW INDICATORS";
                case 21: return "[NET] TRIANGULATING " + Ip(rnd);
                case 22: return "[SYS] BEHAVIOUR MODEL UPDATED, " + rnd.Next(2, 400) + " NEW PATTERNS";
                default: return "[ OK ] " + Pick(rnd, PoiOks);
            }
        }

        static string[] PoiEvent(Random rnd, int cat, string name)
        {
            switch (cat)
            {
                case 1: return new[] { "[REL] SUBJECT " + name + " FLAGGED RELEVANT" };
                case 2: return new[] { "[THR] SUBJECT " + name + " ASSESSED THREAT. PRIORITY HIGH" };
                case 3: return new[] { "[AST] SUBJECT " + name + " CLASSIFIED ASSET" };
                default: return new[] { "[SYS] SUBJECT " + name + " DOWNGRADED. IRRELEVANT" };
            }
        }

        static Color PoiColor(string line)
        {
            if (line.StartsWith("[THR]")) return Red;
            if (line.StartsWith("[REL]")) return Yellow;
            if (line.StartsWith("[AST]")) return Blue;
            if (line.StartsWith("[WARN]")) return Amber;
            if (line.StartsWith("root@")) return Color.FromArgb(210, 255, 220);
            if (line.StartsWith("[SYS]") || line.StartsWith("[CAM") || line.StartsWith("[ID") || line.StartsWith("[NET]")) return Pale;
            return Green;
        }

        static Theme MakePoi()
        {
            Theme t = new Theme();
            t.Ev = false;
            t.Calm = true;
            t.Name = "Hacker Lock";
            t.Accent = Yellow; t.Accent2 = Pale; t.Accent3 = Blue;
            t.ClassColors = new[] { Pale, Yellow, Red, Blue };
            t.CatThresholds = new[] { 62, 80, 86 };   // threats are rare: about 6%
            t.StateNames = new[] { "IRRELEVANT", "RELEVANT", "THREAT", "ASSET" };
            t.VerdictNames = t.StateNames;
            t.Quotes = new[] {
                "You are being watched.", "The government has a secret system.",
                "A machine that spies on you every hour of every day.", "I know because I built it.",
                "We are not alone. We are watching.", "The Machine never sleeps."
            };
            t.Channels = new[] { "CAM FEED", "CELL TOWERS", "TRANSIT", "FACIAL MATCH", "NETWORK", "SATELLITE", "LICENSE PLATES", "VOICE", "EMAIL", "FINANCIAL" };
            t.Cities = new string[0];
            t.FeedTitle = "THE MACHINE  //  SURVEILLANCE FEED";
            t.GraphTitle = "THE MACHINE  //  NUMBERS UNDER WATCH";
            t.BackendTitle = "NETWORK TRACE";
            t.StatLabel = "SUBJECTS TRACKED";
            t.Line = PoiLine;
            t.Command = delegate (Random r) { return Pick(r, PoiCommands); };
            t.BlipLabel = delegate (Random r) { return "SUBJECT " + r.Next(1000, 9999); };
            t.NodeName = delegate (Random r) { return r.Next(10, 250) + "." + r.Next(0, 255); };
            t.AlertText = delegate (Random r)
            {
                return new[] { "THREAT DETECTED", "UNKNOWN SUBJECT ACQUIRED", "RELEVANT NUMBER LOST", "SURVEILLANCE GAP DETECTED", "UNAUTHORIZED ADMIN ACCESS", "PERPETRATOR IDENTIFIED" }[r.Next(6)];
            };
            t.EventLines = PoiEvent;
            t.Job = PoiJob;
            t.LineColor = PoiColor;
            return t;
        }

        public static Theme Create() { return MakePoi(); }
    }
}
