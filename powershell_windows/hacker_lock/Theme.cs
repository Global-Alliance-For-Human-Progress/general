// What each screensaver says and how it is coloured. Everything else (scenes, graph, glitches,
// the lock) is shared. Hacker Lock is Person of Interest plus hacking; Charge Lock is Ampeco,
// Chargebee and Odoo plus Person of Interest plus hacking.
using System;
using System.Collections.Generic;
using System.Drawing;

namespace Lock
{
    class Theme
    {
        public bool Ev;
        public string Name;
        public Color Accent, Accent2, Accent3;
        public Color[] ClassColors = new Color[4];   // white/yellow/red/blue, or green/yellow/red/blue
        public int[] CatThresholds;                  // cumulative chance (of 100) for classes 0..3
        public string[] StateNames, VerdictNames, Quotes, Channels, Cities;
        public string FeedTitle, GraphTitle, BackendTitle, StatLabel;
        public Func<Random, string> Line, Command, BlipLabel, AlertText, NodeName;
        public Func<string, Color> LineColor;
        public Func<Random, int, string, string[]> EventLines; // (rnd, new class, node name)
        public Func<Random, string[]> Job;                     // {running text, done text, failed text}

        public static readonly Color Pale = Color.FromArgb(222, 228, 234);
        public static readonly Color Green = Color.FromArgb(70, 255, 120);
        public static readonly Color Yellow = Color.FromArgb(255, 206, 40);
        public static readonly Color Red = Color.FromArgb(235, 58, 58);
        public static readonly Color Blue = Color.FromArgb(84, 163, 255);
        public static readonly Color Amber = Color.FromArgb(255, 200, 70);
        public static readonly Color Ampeco = Color.FromArgb(90, 205, 255);
        public static readonly Color Chargebee = Color.FromArgb(255, 150, 60);
        public static readonly Color Odoo = Color.FromArgb(196, 140, 255);

        public int PickClass(Random rnd)
        {
            int r = rnd.Next(100);
            return r < CatThresholds[0] ? 0 : r < CatThresholds[1] ? 1 : r < CatThresholds[2] ? 2 : 3;
        }

        static string Hex(Random rnd, int n) { string s = ""; for (int i = 0; i < n; i++) s += rnd.Next(16).ToString("x"); return s; }
        static string Ip(Random rnd) { return rnd.Next(1, 223) + "." + rnd.Next(0, 255) + "." + rnd.Next(0, 255) + "." + rnd.Next(1, 255); }
        static string Pick(Random rnd, string[] a) { return a[rnd.Next(a.Length)]; }
        static string Ssn(Random rnd) { return rnd.Next(100, 999) + "-" + rnd.Next(10, 99) + "-" + rnd.Next(1000, 9999); }
        static string HexLine(Random rnd) { return "0x" + Hex(rnd, 8) + "  " + Hex(rnd, 2) + " " + Hex(rnd, 2) + " " + Hex(rnd, 2) + " " + Hex(rnd, 2) + " " + Hex(rnd, 2) + " " + Hex(rnd, 2) + " " + Hex(rnd, 2) + " " + Hex(rnd, 2); }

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

        static string[] EvJob(Random rnd)
        {
            switch (rnd.Next(7))
            {
                case 0: { int n = rnd.Next(80, 400); return new[] { "firmware push fleet ac-22kw", "firmware installed on " + n + " charge points", rnd.Next(5, 40) + " charge points failed, retry queued" }; }
                case 1: return new[] { "syncing sessions Ampeco to Chargebee", rnd.Next(100, 900) + " sessions synced to Chargebee", "sync stopped: Chargebee rate limit" };
                case 2: return new[] { "posting invoices to Odoo", rnd.Next(20, 300) + " invoices posted to Odoo", "posting stopped: Odoo timeout" };
                case 3: { string hub = Pick(rnd, EvPartners); return new[] { "importing OCPI CDRs from " + hub, rnd.Next(50, 600) + " CDRs imported from " + hub, "CDR import from " + hub + " failed: bad signature" }; }
                case 4: { string city = Pick(rnd, EvCities); return new[] { "load balancing site " + city, "site " + city + " limit set to " + rnd.Next(2, 9) * 100 + "A", "load balancing for " + city + " rejected: meter offline" }; }
                case 5: return new[] { "rating usage in Chargebee", rnd.Next(100, 900) + " usage records rated", "rating failed: tariff peak-2026 missing" };
                default: return new[] { "reconciling payments in Odoo", rnd.Next(20, 250) + " payments reconciled", "reconcile blocked: duplicate payment reference" };
            }
        }

        public static Theme ForExecutable(string exeName)
        {
            return exeName.ToLowerInvariant().Contains("charge") ? MakeEv() : MakePoi();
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
            switch (rnd.Next(24))
            {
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
                case 17: return "[SYS] SUBJECT " + rnd.Next(1000, 9999) + " DOWNGRADED. IRRELEVANT";
                case 18: return "[REL] SUBJECT " + rnd.Next(1000, 9999) + " FLAGGED RELEVANT";
                case 19: return "[AST] SUBJECT " + rnd.Next(1000, 9999) + " CLASSIFIED ASSET";
                case 20: return "[THR] SUBJECT " + rnd.Next(1000, 9999) + " ASSESSED THREAT. PRIORITY HIGH";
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
            t.GraphTitle = "RELATIONSHIP GRAPH";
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

        // ------------------------------------------------------------------ Ampeco, Chargebee, Odoo + Person of Interest + hacking

        static readonly string[] EvConnectors = { "CCS", "CHADEMO", "TYPE 2" };
        static readonly string[] EvFaults = { "GroundFailure", "OverCurrentFailure", "ConnectorLockFailure", "EVCommunicationError", "PowerMeterFailure", "HighTemperature" };
        static readonly string[] EvPartners = { "HUB-NORD", "HUB-ALPEN", "HUB-EUROPA", "HUB-LEMAN" };
        static readonly string[] EvCities = { "ZURICH", "BERN", "BASEL", "LAUSANNE", "LUZERN", "WINTERTHUR", "ST. GALLEN", "LUGANO" };

        static string Cp(Random rnd) { return "CP-" + rnd.Next(1000, 9999); }
        static string Kwh(Random rnd) { return (rnd.Next(30, 780) / 10.0).ToString("0.0"); }
        static string Chf(Random rnd) { return (rnd.Next(300, 9000) / 100.0).ToString("0.00"); }
        static string Inv(Random rnd) { return "INV/2026/" + rnd.Next(1000, 9999); }

        static string EvLine(Random rnd)
        {
            string cp = Cp(rnd);
            switch (rnd.Next(34))
            {
                case 0: return "root@csms-" + rnd.Next(1, 9).ToString("00") + ":~# ocpp-cli reset --cp " + cp + " --type soft";
                case 1: return "root@csms-" + rnd.Next(1, 9).ToString("00") + ":~# csms-ctl firmware push --fleet ac-22kw";
                case 2: return "root@gw-" + rnd.Next(1, 40).ToString("00") + ":~# tail -f /var/log/ocpp.log";
                case 3: return "root@csms-01:~# csms-ctl loadbalance --site " + Pick(rnd, EvCities) + " --limit " + rnd.Next(2, 9) * 100 + "A";
                case 4: return "root@erp-01:~# odoo-bin shell -d prod --no-http";
                case 5: return "root@bill-01:~# cb subscriptions list --status active";
                case 6: return "[OCPP] <- BootNotification " + cp;
                case 7: return "[OCPP] <- Heartbeat " + cp;
                case 8: return "[OCPP] -> StartTransaction accepted idTag RFID-" + Hex(rnd, 6).ToUpper();
                case 9: return "[OCPP] <- MeterValues " + cp + " " + rnd.Next(7, 350) + " kW";
                case 10: return "[OCPP] <- StopTransaction " + cp + " " + Kwh(rnd) + " kWh";
                case 11: return "[AMPECO] SESSION " + rnd.Next(100000, 999999) + " STOPPED " + Kwh(rnd) + " KWH DELIVERED";
                case 12: return "[AMPECO] FIRMWARE 2." + rnd.Next(1, 9) + "." + rnd.Next(0, 9) + " INSTALLED ON " + cp;
                case 13: return "[AMPECO] LOAD BALANCING: SITE " + Pick(rnd, EvCities) + " LIMITED TO " + rnd.Next(2, 9) * 100 + "A";
                case 14: return "[CHARGEBEE] USAGE " + Kwh(rnd) + " KWH POSTED TO sub_" + Hex(rnd, 8);
                case 15: return "[CHARGEBEE] INVOICE " + Inv(rnd) + " GENERATED CHF " + Chf(rnd);
                case 16: return "[CHARGEBEE] PAYMENT COLLECTED CHF " + Chf(rnd);
                case 17: return "[CHARGEBEE] WEBHOOK subscription_renewed 200 OK";
                case 18: return "[ODOO] account.move " + Inv(rnd) + " POSTED";
                case 19: return "[ODOO] PARTNER SYNCED FROM cus_" + Hex(rnd, 8);
                case 20: return "[ODOO] PAYMENT RECONCILED " + Inv(rnd);
                case 21: return "[OCPI] CDR FROM " + Pick(rnd, EvPartners) + " " + Kwh(rnd) + " KWH";
                case 22: return "[WARN] " + cp + " CONNECTOR 2 " + Pick(rnd, EvFaults) + ", RETRYING";
                case 23: return "[WARN] " + cp + " OFFLINE, LAST HEARTBEAT " + rnd.Next(2, 9) + " MIN AGO";
                case 24: return HexLine(rnd);
                case 25: return "[MACHINE] ANALYZING " + rnd.Next(1200, 1500) + " CHARGE POINTS IN VIEW";
                case 26: return "[MACHINE] NUMBER RECEIVED " + Ssn(rnd);
                case 27: return "[MACHINE] CROSS-REFERENCING " + new[] { "RFID TOKENS", "DRIVER ACCOUNTS", "PAYMENT RECORDS", "ROAMING PARTNERS", "VEHICLE TELEMETRY", "SESSION HISTORY" }[rnd.Next(6)];
                case 28: return "[MACHINE] DRIVER " + Hex(rnd, 4).ToUpper() + " CLASSIFIED " + new[] { "IRRELEVANT", "RELEVANT", "THREAT", "ASSET" }[rnd.Next(4)];
                case 29: return "[MACHINE] SURVEILLANCE NODES ONLINE: " + rnd.Next(41000, 49999);
                case 30: return "[MACHINE] " + cp + " PATTERN MATCH " + rnd.Next(88, 99) + "." + rnd.Next(0, 9) + "%";
                case 31: return "[OCPP] <- StatusNotification " + cp + " " + new[] { "Available", "Preparing", "Charging", "Finishing" }[rnd.Next(4)];
                case 32: return "[AMPECO] SESSION " + rnd.Next(100000, 999999) + " STARTED " + cp + " CONNECTOR " + rnd.Next(1, 3) + " " + Pick(rnd, EvConnectors);
                default: return "[ OK ] " + new[] { "TLS HANDSHAKE", "WEBSOCKET OPEN", "TARIFF peak-2026 APPLIED", "ROAMING TOKEN VERIFIED", "CERTIFICATE PINNED" }[rnd.Next(5)] + " " + cp;
            }
        }

        static string[] EvEvent(Random rnd, int cat, string name)
        {
            switch (cat)
            {
                case 1: return new[] { "[AMPECO] " + name + " RESERVED idTag RFID-" + Hex(rnd, 6).ToUpper(),
                    "[MACHINE] " + name + " FLAGGED RELEVANT. " + new[] { "RESERVATION PATTERN UNUSUAL", "PREDICTED FAULT WITHIN 48H", "UNUSUAL CONSUMPTION" }[rnd.Next(3)] };
                case 2: return new[] { "[FAULT] " + name + " FAULTED " + Pick(rnd, EvFaults),
                    "[MACHINE] " + name + " ASSESSED THREAT. " + new[] { "SUSPECTED TOKEN CLONING", "TAMPER SWITCH TRIGGERED", "FRAUDULENT SESSION PATTERN" }[rnd.Next(3)] };
                case 3: return new[] { "[AMPECO] SESSION " + rnd.Next(100000, 999999) + " STARTED " + name + " CONNECTOR " + rnd.Next(1, 3) + " " + Pick(rnd, EvConnectors),
                    "[MACHINE] " + name + " CLASSIFIED ASSET. SESSION IN PROGRESS" };
                default: return new[] { "[OCPP] <- StatusNotification " + name + " Available",
                    "[MACHINE] " + name + " DOWNGRADED. IRRELEVANT" };
            }
        }

        static Color EvColor(string line)
        {
            if (line.StartsWith("[AMPECO]")) return Ampeco;
            if (line.StartsWith("[CHARGEBEE]")) return Chargebee;
            if (line.StartsWith("[ODOO]")) return Odoo;
            if (line.StartsWith("[FAULT]")) return Red;
            if (line.StartsWith("[WARN]")) return Amber;
            if (line.StartsWith("[OCPP]") || line.StartsWith("[OCPI]") || line.StartsWith("[MACHINE]")) return Pale;
            if (line.StartsWith("root@")) return Color.FromArgb(210, 255, 220);
            return Green;
        }

        static Theme MakeEv()
        {
            Theme t = new Theme();
            t.Ev = true;
            t.Name = "Charge Lock";
            t.Accent = Ampeco; t.Accent2 = Chargebee; t.Accent3 = Odoo;
            t.ClassColors = new[] { Green, Yellow, Red, Blue };
            t.CatThresholds = new[] { 42, 54, 58 };   // faults are rare: about 4%
            t.StateNames = new[] { "AVAILABLE", "RESERVED", "FAULTED", "CHARGING" };
            t.VerdictNames = new[] { "IRRELEVANT", "RELEVANT", "THREAT", "ASSET" };
            t.Quotes = new[] {
                "You are being watched.", "Every kWh accounted for.",
                "A machine that watches every charge point, every hour of every day.",
                "Managed by Ampeco. Billed by Chargebee. Booked in Odoo.", "OCPP 1.6J and 2.0.1 connected.",
                "The Machine never sleeps."
            };
            t.Channels = new[] { "GRID LOAD", "SITE ZURICH", "SITE BERN", "OCPP MSGS/S", "CHARGING KW", "CHARGEBEE EVENTS", "ODOO QUEUE", "CONNECTOR TEMP", "OCPI CDRS", "SESSIONS" };
            t.Cities = EvCities;
            t.FeedTitle = "THE MACHINE  //  CPMS LIVE OPERATIONS FEED";
            t.GraphTitle = "THE MACHINE  //  CHARGING NETWORK";
            t.BackendTitle = "OCPP BACKEND";
            t.StatLabel = "CHARGE POINTS ONLINE";
            t.Line = EvLine;
            t.Command = delegate (Random r)
            {
                return new[] {
                    "ocpp-cli reset --cp " + Cp(r) + " --type soft", "csms-ctl firmware push --fleet ac-22kw", "ocpp-cli trigger MeterValues --cp " + Cp(r),
                    "odoo-bin shell -d prod --no-http", "cb subscriptions list --status active", "csms-ctl loadbalance --site " + Pick(r, EvCities) + " --limit " + r.Next(2, 9) * 100 + "A",
                    "csms-ctl tariff apply --id peak-2026", "ocpp-cli remote-start --cp " + Cp(r) + " --id RFID-" + Hex(r, 6).ToUpper(), "tail -f /var/log/ocpp.log | grep Faulted"
                }[r.Next(9)];
            };
            t.BlipLabel = delegate (Random r) { return Cp(r); };
            t.NodeName = delegate (Random r) { return Cp(r); };
            t.AlertText = delegate (Random r)
            {
                return new[] { "FAULT DETECTED: " + Cp(r), "TOKEN CLONING SUSPECTED", "OVERCURRENT: SITE " + Pick(r, EvCities), "ROAMING PARTNER OFFLINE", "UNAUTHORIZED ADMIN ACCESS", "GRID LIMIT EXCEEDED" }[r.Next(6)];
            };
            t.EventLines = EvEvent;
            t.Job = EvJob;
            t.LineColor = EvColor;
            return t;
        }
    }
}
