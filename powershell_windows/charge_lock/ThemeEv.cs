// Charge Lock's theme: a live operations dashboard for electric car charging and the power grid in
// Switzerland. All of it is made up, but it reads like the real thing.
using System;
using System.Collections.Generic;
using System.Drawing;

namespace Lock
{
    partial class Theme
    {
        static readonly string[] EvConnectors = { "CCS", "CHADEMO", "TYPE 2" };
        static readonly string[] EvFaults = { "GroundFailure", "OverCurrentFailure", "ConnectorLockFailure", "EVCommunicationError", "PowerMeterFailure", "HighTemperature" };
        static readonly string[] EvPartners = { "HUB-NORD", "HUB-ALPEN", "HUB-EUROPA", "HUB-LEMAN", "GIREVE (FR)", "HUBJECT (DE)", "E-CLEARING (AT)", "PLUGSURFING (DE)" };
        static readonly string[] EvCities = Swiss.SwissNames;
        static readonly string[] EvPlates = { "ZH", "BE", "GE", "VD", "BS", "LU", "SG", "TI", "GR", "VS", "AG", "FR" };
        static readonly string[] EvCrossings = { "BASEL-ST. LOUIS", "GENEVA-ANNEMASSE", "CHIASSO-COMO", "KREUZLINGEN-KONSTANZ", "ST. MARGRETHEN-BREGENZ", "BASEL-WEIL AM RHEIN", "MARTIGNY-CHAMONIX" };
        static readonly string[] EvLinks = { "LAUFENBURG-BEZNAU", "BEZNAU-GOESGEN", "GOESGEN-BASSECOURT", "GRIMSEL-GRANDE DIXENCE", "LINTH-LIMMERN-SILS", "CAMPOCOLOGNO-SILS", "NANT DE DRANCE-GRANDE DIXENCE" };
        static readonly string[] EvBorders = { "FR", "DE", "IT", "AT" };

        // A charge point id starts with the code of the location it stands at, like the ones on the map.
        static string Cp(Random rnd) { return Pick(rnd, Swiss.Codes) + "-" + rnd.Next(1000, 9999); }
        static string Kwh(Random rnd) { return (rnd.Next(30, 780) / 10.0).ToString("0.0"); }
        static string PlantName(Random rnd) { return Swiss.Plants[rnd.Next(Swiss.Plants.Length)].Name; }
        static string Hz(Random rnd) { return (49.96 + rnd.Next(0, 80) / 1000.0).ToString("0.000"); }
        static string Gw(Random rnd, int lo, int hi) { return (rnd.Next(lo, hi) / 100.0).ToString("0.00"); }

        static string[] EvJob(Random rnd)
        {
            switch (rnd.Next(7))
            {
                case 0: { int n = rnd.Next(80, 400); return new[] { "firmware push fleet ac-22kw", "firmware installed on " + n + " charge points", rnd.Next(5, 40) + " charge points failed, retry queued" }; }
                case 1: return new[] { "collecting meter data from smart meters", rnd.Next(1000, 9000) + " meter readings collected", "collection stopped: gateway timeout" };
                case 2: return new[] { "uploading balancing forecast to grid operator", "forecast accepted for " + rnd.Next(24, 96) + " quarter hours", "forecast rejected: schedule out of range" };
                case 3: { string hub = Pick(rnd, EvPartners); return new[] { "importing OCPI CDRs from " + hub, rnd.Next(50, 600) + " CDRs imported from " + hub, "CDR import from " + hub + " failed: bad signature" }; }
                case 4: { string city = Pick(rnd, EvCities); return new[] { "load balancing site " + city, "site " + city + " limit set to " + rnd.Next(2, 9) * 100 + "A", "load balancing for " + city + " rejected: meter offline" }; }
                case 5: return new[] { "recalculating smart charging schedules", rnd.Next(100, 900) + " schedules updated", "recalculation stopped: grid limit data missing" };
                default: return new[] { "settling roaming sessions", rnd.Next(20, 250) + " sessions settled", "settlement blocked: duplicate session reference" };
            }
        }

        static string EvLine(Random rnd)
        {
            string cp = Cp(rnd);
            switch (rnd.Next(40))
            {
                case 0: return "root@csms-" + rnd.Next(1, 9).ToString("00") + ":~# ocpp-cli reset --cp " + cp + " --type soft";
                case 1: return "root@csms-" + rnd.Next(1, 9).ToString("00") + ":~# csms-ctl firmware push --fleet ac-22kw";
                case 2: return "root@gw-" + rnd.Next(1, 40).ToString("00") + ":~# tail -f /var/log/ocpp.log";
                case 3: return "root@csms-01:~# csms-ctl loadbalance --site " + Pick(rnd, EvCities) + " --limit " + rnd.Next(2, 9) * 100 + "A";
                case 4: return "root@scada-01:~# gridctl dispatch --plant \"" + PlantName(rnd) + "\" --mw " + rnd.Next(20, 400);
                case 5: return "root@scada-02:~# gridctl freq --watch --threshold 0.05";
                case 6: return "[OCPP] <- BootNotification " + cp;
                case 7: return "[OCPP] <- Heartbeat " + cp;
                case 8: return "[OCPP] -> StartTransaction accepted idTag RFID-" + Hex(rnd, 6).ToUpper();
                case 9: return "[OCPP] <- MeterValues " + cp + " " + rnd.Next(7, 350) + " kW";
                case 10: return "[OCPP] <- StopTransaction " + cp + " " + Kwh(rnd) + " kWh";
                case 11: return "[CPMS] SESSION " + rnd.Next(100000, 999999) + " STOPPED " + Kwh(rnd) + " KWH DELIVERED";
                case 12: return "[CPMS] FIRMWARE 2." + rnd.Next(1, 9) + "." + rnd.Next(0, 9) + " INSTALLED ON " + cp;
                case 13: return "[CPMS] LOAD BALANCING: SITE " + Pick(rnd, EvCities) + " LIMITED TO " + rnd.Next(2, 9) * 100 + "A";
                case 14: return "[GRID] FREQUENCY " + Hz(rnd) + " HZ, WITHIN BAND";
                case 15: return "[GRID] NATIONAL LOAD " + Gw(rnd, 520, 910) + " GW";
                case 16: return "[GRID] EV CHARGING LOAD " + rnd.Next(120, 780) + " MW, " + rnd.Next(2, 9) + "." + rnd.Next(0, 9) + "% OF NATIONAL LOAD";
                case 17: return "[GRID] " + PlantName(rnd) + " OUTPUT " + rnd.Next(40, 1200) + " MW";
                case 18: return "[GRID] " + (rnd.Next(2) == 0 ? "EXPORT TO " : "IMPORT FROM ") + Pick(rnd, EvBorders) + " " + Gw(rnd, 20, 220) + " GW";
                case 19: return "[GRID] SUBSTATION " + Pick(rnd, new[] { "LAUFENBURG", "BASSECOURT", "CAMPOCOLOGNO" }) + " LOAD " + rnd.Next(38, 91) + "%";
                case 20: return "[GRID] 380 KV LINE " + Pick(rnd, EvLinks) + " AUTO-RECLOSE OK";
                case 21: return "[OCPI] CDR FROM " + Pick(rnd, EvPartners) + " " + Kwh(rnd) + " KWH";
                case 22: return "[WARN] " + cp + " CONNECTOR 2 " + Pick(rnd, EvFaults) + ", RETRYING";
                case 23: return "[WARN] " + cp + " OFFLINE, LAST HEARTBEAT " + rnd.Next(2, 9) + " MIN AGO";
                case 24: return HexLine(rnd);
                case 25: return "[GRID] PEAK SHAVING ACTIVE " + Pick(rnd, EvCities) + " -" + rnd.Next(8, 36) + "%";
                case 26: return "[GRID] SMART CHARGING: " + rnd.Next(12, 240) + " SESSIONS THROTTLED AT " + Pick(rnd, EvCities);
                case 27: return "[GRID] BALANCING ENERGY " + rnd.Next(20, 300) + " MW CALLED, RESPONSE " + rnd.Next(2, 9) + "." + rnd.Next(0, 9) + " S";
                case 28: return "[METER] " + Pick(rnd, EvCities) + " 15 MIN READING " + Kwh(rnd) + " KWH";
                case 29: return "[SCADA] RTU " + rnd.Next(1, 120).ToString("000") + " POLL OK " + rnd.Next(4, 60) + " MS";
                case 30: return "[SCADA] " + PlantName(rnd) + " BREAKER CLOSED, SYNCHRONISED";
                case 31: return "[OCPP] <- StatusNotification " + cp + " " + new[] { "Available", "Preparing", "Charging", "Finishing" }[rnd.Next(4)];
                case 32: return "[CPMS] SESSION " + rnd.Next(100000, 999999) + " STARTED " + cp + " CONNECTOR " + rnd.Next(1, 3) + " " + Pick(rnd, EvConnectors);
                case 33: return "[OCPI] ROAMING SESSION " + rnd.Next(100000, 999999) + " DRIVER " + Pick(rnd, EvBorders) + " AT " + cp;
                case 34: return "[ROAMING] VEHICLE " + Pick(rnd, EvPlates) + " " + rnd.Next(100000, 999999) + " CROSSED " + Pick(rnd, EvCrossings) + ", TOKEN VERIFIED";
                case 35: return "[GRID] SOLAR FEED-IN " + rnd.Next(80, 2400) + " MW";
                case 36: return "[GRID] RESERVOIR " + PlantName(rnd) + " LEVEL " + rnd.Next(48, 97) + "%";
                case 37: return "[SCADA] SETPOINT " + PlantName(rnd) + " " + rnd.Next(100, 900) + " MW ACKNOWLEDGED";
                case 38: return "[METER] " + cp + " TOTAL " + rnd.Next(1000, 90000) + " KWH, SEALED";
                default: return "[ OK ] " + new[] { "TLS HANDSHAKE", "WEBSOCKET OPEN", "TARIFF peak-2026 APPLIED", "ROAMING TOKEN VERIFIED", "CERTIFICATE PINNED" }[rnd.Next(5)] + " " + cp;
            }
        }

        static string[] EvEvent(Random rnd, int cat, string name)
        {
            switch (cat)
            {
                case 1: return new[] { "[CPMS] " + name + " RESERVED idTag RFID-" + Hex(rnd, 6).ToUpper(),
                    "[GRID] " + name + " CAPACITY " + rnd.Next(7, 150) + " KW HELD FOR THE RESERVATION" };
                case 2: return new[] { "[FAULT] " + name + " FAULTED " + Pick(rnd, EvFaults),
                    "[GRID] " + name + " REMOVED FROM LOAD BALANCING, SITE LIMIT RECALCULATED" };
                case 3: return new[] { "[CPMS] SESSION " + rnd.Next(100000, 999999) + " STARTED " + name + " CONNECTOR " + rnd.Next(1, 3) + " " + Pick(rnd, EvConnectors),
                    "[GRID] " + name + " DRAWING " + rnd.Next(7, 350) + " KW" };
                default: return new[] { "[OCPP] <- StatusNotification " + name + " Available",
                    "[GRID] " + name + " LOAD RELEASED" };
            }
        }

        static Color EvColor(string line)
        {
            if (line.StartsWith("[CPMS]")) return EvCyan;
            if (line.StartsWith("[GRID]")) return Amber;
            if (line.StartsWith("[METER]") || line.StartsWith("[SCADA]")) return Yellow;
            if (line.StartsWith("[ROAMING]")) return EvPurple;
            if (line.StartsWith("[FAULT]")) return Red;
            if (line.StartsWith("[WARN]")) return Amber;
            if (line.StartsWith("[OCPP]") || line.StartsWith("[OCPI]")) return Pale;
            if (line.StartsWith("root@")) return Color.FromArgb(210, 255, 220);
            return Green;
        }

        static Theme MakeEv()
        {
            Theme t = new Theme();
            t.Ev = true;
            t.Name = "Charge Lock";
            t.Accent = EvCyan; t.Accent2 = Amber; t.Accent3 = EvPurple;
            t.ClassColors = new[] { Green, Yellow, Red, Blue };
            t.CatThresholds = new[] { 62, 70, 71 };   // about 62% free, 8% reserved, 1% faulted, 29% charging
            t.StateNames = new[] { "AVAILABLE", "RESERVED", "FAULTED", "CHARGING" };
            t.VerdictNames = new[] { "NOMINAL", "DEGRADED", "CRITICAL", "LOADED" };
            t.Quotes = new[] {
                "Every charge point. Every kilowatt.", "Live from the Swiss grid.",
                "Frequency nominal. All stations synchronised.", "OCPP 1.6J and 2.0.1 connected.",
                "Charging and grid, monitored around the clock.", "Switzerland and its neighbours, live."
            };
            t.Channels = new[] { "GRID FREQ", "NATIONAL LOAD", "EV LOAD", "HYDRO OUTPUT", "OCPP MSGS/S", "CHARGING KW", "IMPORT FR", "CONNECTOR TEMP", "OCPI CDRS", "SESSIONS" };
            t.Cities = EvCities;
            t.FeedTitle = "SWISS CHARGING AND GRID  //  LIVE OPERATIONS FEED";
            t.GraphTitle = "SWISS CHARGING NETWORK";
            t.BackendTitle = "OCPP BACKEND";
            t.StatLabel = "CHARGE POINTS ONLINE";
            t.Line = EvLine;
            t.Command = delegate (Random r)
            {
                return new[] {
                    "ocpp-cli reset --cp " + Cp(r) + " --type soft", "csms-ctl firmware push --fleet ac-22kw", "ocpp-cli trigger MeterValues --cp " + Cp(r),
                    "gridctl freq --watch --threshold 0.05", "gridctl dispatch --plant \"" + PlantName(r) + "\" --mw " + r.Next(20, 400),
                    "csms-ctl loadbalance --site " + Pick(r, EvCities) + " --limit " + r.Next(2, 9) * 100 + "A",
                    "csms-ctl tariff apply --id peak-2026", "ocpp-cli remote-start --cp " + Cp(r) + " --id RFID-" + Hex(r, 6).ToUpper(), "tail -f /var/log/ocpp.log | grep Faulted"
                }[r.Next(9)];
            };
            t.BlipLabel = delegate (Random r) { return Cp(r); };
            t.NodeName = delegate (Random r) { return Cp(r); };
            t.AlertText = delegate (Random r)
            {
                return new[] { "FAULT DETECTED: " + Cp(r), "GRID FREQUENCY DEVIATION", "OVERCURRENT: SITE " + Pick(r, EvCities), "ROAMING PARTNER OFFLINE", "UNAUTHORIZED ADMIN ACCESS", "GRID LIMIT EXCEEDED", "LINE TRIP: " + Pick(r, EvLinks) }[r.Next(7)];
            };
            t.EventLines = EvEvent;
            t.Job = EvJob;
            t.LineColor = EvColor;
            return t;
        }
        public static Theme Create() { return MakeEv(); }
    }
}
