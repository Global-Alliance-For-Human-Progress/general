// Charge Lock's theme: Ampeco, Chargebee and Odoo plus Person of Interest plus hacking.
using System;
using System.Collections.Generic;
using System.Drawing;

namespace Lock
{
    partial class Theme
    {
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

        // ------------------------------------------------------------------ Ampeco, Chargebee, Odoo + Person of Interest + hacking

        static readonly string[] EvConnectors = { "CCS", "CHADEMO", "TYPE 2" };
        static readonly string[] EvFaults = { "GroundFailure", "OverCurrentFailure", "ConnectorLockFailure", "EVCommunicationError", "PowerMeterFailure", "HighTemperature" };
        static readonly string[] EvPartners = { "HUB-NORD", "HUB-ALPEN", "HUB-EUROPA", "HUB-LEMAN", "GIREVE (FR)", "HUBJECT (DE)", "E-CLEARING (AT)", "PLUGSURFING (DE)" };
        static readonly string[] EvCities = Swiss.SwissNames;
        static readonly string[] EvPlates = { "ZH", "BE", "GE", "VD", "BS", "LU", "SG", "TI", "GR", "VS", "AG", "FR" };
        static readonly string[] EvCrossings = { "BASEL-ST. LOUIS", "GENEVA-ANNEMASSE", "CHIASSO-COMO", "KREUZLINGEN-KONSTANZ", "ST. MARGRETHEN-BREGENZ", "BASEL-WEIL AM RHEIN", "MARTIGNY-CHAMONIX" };

        // A charge point id starts with the code of the location it stands at, like the ones on the map.
        static string Cp(Random rnd) { return Pick(rnd, Swiss.Codes) + "-" + rnd.Next(1000, 9999); }
        static string Kwh(Random rnd) { return (rnd.Next(30, 780) / 10.0).ToString("0.0"); }
        static string Chf(Random rnd) { return (rnd.Next(300, 9000) / 100.0).ToString("0.00"); }
        static string Inv(Random rnd) { return "INV/2026/" + rnd.Next(1000, 9999); }

        static string EvLine(Random rnd)
        {
            string cp = Cp(rnd);
            switch (rnd.Next(36))
            {
                case 34: return "[OCPI] ROAMING SESSION " + rnd.Next(100000, 999999) + " DRIVER " + Pick(rnd, new[] { "DE", "FR", "IT", "AT" }) + " AT " + cp;
                case 35: return "[MACHINE] VEHICLE " + Pick(rnd, EvPlates) + " " + rnd.Next(100000, 999999) + " CROSSED " + Pick(rnd, EvCrossings) + ", ROAMING TOKEN VERIFIED";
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
            t.CatThresholds = new[] { 62, 70, 71 };   // about 62% free, 8% reserved, 1% faulted, 29% charging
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
        public static Theme Create() { return MakeEv(); }
    }
}
