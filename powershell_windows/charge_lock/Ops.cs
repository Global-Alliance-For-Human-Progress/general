// What a charge point operator's control room would watch, made from the same simulation as everything else: the
// operators and cantons the stations belong to, availability and utilisation, the energy and the money of the day,
// the alarms with a severity, the OCPP message mix and its latency, the remote commands and the firmware rollout, and
// how close the stations are to the limit of their supply connection. The numbers the simulation does not know
// (prices, latency, the remote commands and the rollout) are made up here, but they follow the load of the network.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;

namespace ChargeLock
{
    // one line of the operations log
    class OpEvent { public DateTime T; public int Sev; public string Src, Text; }

    // how serious something is
    static class Sev
    {
        public const int Info = 0, Ok = 1, Warn = 2, Crit = 3;
        public static Color Col(int s) { return s >= Crit ? Pal.Fault : s == Warn ? Pal.Amber : s == Ok ? Pal.Free : Pal.Cyan; }
        public static string Tag(int s) { return s >= Crit ? "CRIT" : s == Warn ? "WARN" : s == Ok ? "OK" : "INFO"; }
    }

    // numbers that ease toward where they should be, so a counter rolls and a bar slides instead of jumping
    static class Anim
    {
        static readonly Dictionary<string, double> val = new Dictionary<string, double>(), last = new Dictionary<string, double>();
        static readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();

        public static double Roll(string key, double target, double rate)
        {
            if (double.IsNaN(target) || double.IsInfinity(target)) target = 0.0;
            double now = clock.Elapsed.TotalSeconds, v, l;
            if (!val.TryGetValue(key, out v) || !last.TryGetValue(key, out l)) { val[key] = target; last[key] = now; return target; }
            double dt = Math.Max(0.0, Math.Min(0.3, now - l));
            last[key] = now;
            v += (target - v) * (1.0 - Math.Exp(-rate * dt));
            val[key] = v;
            return v;
        }
        public static double Roll(string key, double target) { return Roll(key, target, 4.0); }
    }

    // small drawing parts every display shares
    static class Ui
    {
        public static void Tag(Graphics g, Font f, string text, Color c, float x, float y, float w, double al)
        {
            g.FillRectangle(Ink.B(Pal.Af(0.20 * al, c)), x, y, w, 14f);
            g.DrawRectangle(Ink.P(Pal.Af(0.75 * al, c), 1f), x, y, w, 14f);
            Ink.C(g, text, f, Pal.Af(al, c), x + w / 2f, y + 1f);
        }
        public static void SevTag(Graphics g, Look look, int sev, float x, float y, double al) { Tag(g, look.Lab, Sev.Tag(sev), Sev.Col(sev), x, y, 36f, al); }

        public static void Bar(Graphics g, float x, float y, float w, float h, double frac, Color c)
        {
            g.FillRectangle(Ink.B(Pal.A(34, Pal.Muted)), x, y, w, h);
            float fw = (float)Math.Max(0.0, Math.Min(1.0, frac)) * w;
            if (fw >= 1f) g.FillRectangle(Ink.B(Pal.A(225, c)), x, y, fw, h);
        }

        // 1 at the moment something is new, fading to 0 after a second or so
        public static double Flash(double ageSec) { return Math.Max(0.0, 1.0 - ageSec / 1.4); }

        public static string N0(double v) { return double.IsNaN(v) || double.IsInfinity(v) ? "0" : Math.Round(v).ToString("N0", CultureInfo.InvariantCulture); }
        public static string F1(double v) { return double.IsNaN(v) || double.IsInfinity(v) ? "0.0" : v.ToString("N1", CultureInfo.InvariantCulture); }
        public static string F2(double v) { return double.IsNaN(v) || double.IsInfinity(v) ? "0.00" : v.ToString("N2", CultureInfo.InvariantCulture); }
        public static string Pct(double v) { return double.IsNaN(v) || double.IsInfinity(v) ? "0.0%" : v.ToString("0.0", CultureInfo.InvariantCulture) + "%"; }
        // a power in kW as kW or MW, whichever reads better
        public static string Kw(double kw) { return kw >= 10000.0 ? F2(kw / 1000.0) + " MW" : kw >= 1000.0 ? F1(kw / 1000.0) + " MW" : N0(kw) + " KW"; }
        public static string Clip(string t, int n) { return t.Length <= n ? t : t.Substring(0, Math.Max(1, n - 1)) + "."; }
    }

    partial class Sim
    {
        // prices and the carbon saved: a made-up but plausible tariff, and what a petrol car would have burnt for the same distance
        public const double PriceAc = 0.42, PriceDc = 0.61, Co2KgPerKwh = 0.55;

        // ------------------------------------------------------------------ operators and cantons

        public static readonly string[] OpNames = { "TESLA", "MIGROS", "ENERGIE360", "EWZ", "ELECTRA", "SWISSCHARGE", "GREEN MOTION", "PLUG'N ROLL", "IONITY", "GOFAST", "AVIA VOLT", "ECOTAP", "EVPASS", "BKW", "GROUPE E", "ROMANDE ENERGIE", "CKW", "AXPO", "REPOWER", "OTHER" };
        static readonly string[][] OpKeys = {
            new string[] { "TESLA" }, new string[] { "MIGROS", "MIGROL" }, new string[] { "ENERGIE360", "ENERGIE 360" }, new string[] { "EWZ" }, new string[] { "ELECTRA" },
            new string[] { "SWISSCHARGE" }, new string[] { "GREEN MOTION" }, new string[] { "PLUG'N", "PLUG N" }, new string[] { "IONITY" }, new string[] { "GOFAST" },
            new string[] { "AVIA" }, new string[] { "ECOTAP" }, new string[] { "EVPASS" }, new string[] { "BKW" }, new string[] { "GROUPE E" }, new string[] { "ROMANDE" }, new string[] { "CKW" },
            new string[] { "AXPO" }, new string[] { "REPOWER" } };
        // the utility of each canton (the order of CantonCodes), for the stations that carry no brand
        static readonly int[] RegionalOp = { 3, 13, 16, 16, 16, 16, 16, 19, 16, 14, 13, 17, 17, 17, 12, 12, 12, 18, 17, 17, 12, 15, 12, 14, 15, 13 };

        // the operator of a station: the brand in its name, else (made up) a mix of the national roaming network, the utility of its canton and the small ones
        static int OpOf(Site s, int canton)
        {
            string t = (s.Title ?? "").ToUpperInvariant();
            for (int i = 0; i < OpKeys.Length; i++) foreach (string k in OpKeys[i]) if (t.StartsWith(k)) return i;
            int h = 0; foreach (char ch in s.Id) h = h * 31 + ch;
            h = ((h % 100) + 100) % 100;
            if (h < 32) return 12;
            if (h < 46) return OpNames.Length - 1;
            return RegionalOp[Math.Max(0, Math.Min(RegionalOp.Length - 1, canton))];
        }

        // a canton is the one whose centre is nearest (good enough for a breakdown, not a border)
        public static readonly string[] CantonCodes = { "ZH", "BE", "LU", "UR", "SZ", "OW", "NW", "GL", "ZG", "FR", "SO", "BS", "BL", "SH", "AR", "AI", "SG", "GR", "AG", "TG", "TI", "VD", "VS", "NE", "GE", "JU" };
        static readonly double[] CantonLat = { 47.41, 46.82, 47.08, 46.77, 47.06, 46.87, 46.93, 46.99, 47.15, 46.72, 47.30, 47.56, 47.45, 47.70, 47.37, 47.32, 47.20, 46.70, 47.40, 47.58, 46.30, 46.60, 46.20, 46.99, 46.22, 47.35 };
        static readonly double[] CantonLon = { 8.65, 7.63, 8.10, 8.63, 8.75, 8.25, 8.40, 9.07, 8.52, 7.10, 7.64, 7.59, 7.75, 8.60, 9.28, 9.41, 9.20, 9.60, 8.08, 9.05, 8.90, 6.50, 7.60, 6.78, 6.12, 7.15 };

        int CantonOf(float x, float y)
        {
            if (City.Name != "Switzerland") return 0;
            double la = City.Lat(y), lo = City.Lon(x), bd = double.MaxValue; int best = 0;
            for (int i = 0; i < CantonCodes.Length; i++)
            {
                double dy = (la - CantonLat[i]) * 111.0, dx = (lo - CantonLon[i]) * 76.0, d = dx * dx + dy * dy;
                if (d < bd) { bd = d; best = i; }
            }
            return best;
        }

        // ------------------------------------------------------------------ what is kept

        public readonly float[] HrRev = new float[24];                     // the money of each hour (CHF), a ring like HrKwh
        public readonly int[][] HrAlarm = { new int[24], new int[24], new int[24], new int[24] };   // alarms of each hour by severity
        public readonly List<OpEvent> Events = new List<OpEvent>();

        public double[] OpKw, OpKwh24; public int[] OpConn, OpChg, OpFault, OpSites;
        public double[] CnKw, CnKwh24; public int[] CnConn, CnChg, CnFault, CnSites;
        public readonly int[] ClsConn = new int[3], ClsUse = new int[3];     // AC 22, DC 50, DC 150
        public readonly double[] ClsKw = new double[3];
        public static readonly string[] ClsNames = { "AC 22 KW", "DC 50 KW", "DC 150 KW" };
        public readonly int[] LoadBins = new int[6];                         // stations by how much of their supply limit they use
        public int ThrottledNow;
        public double LimitAllKw, LimitBusyKw;
        public double TodayKwh, TodayRev, TodayCo2T, Availability, Utilisation, MttrMin, Lat50, Lat95;
        public int Repairs;
        readonly List<double> repairMin = new List<double>();
        public readonly Series sAvail = new Series(SMax), sUtil = new Series(SMax), sThrottle = new Series(SMax), sLat50 = new Series(SMax), sLat95 = new Series(SMax),
            sCmd = new Series(SMax), sRev = new Series(SMax), sKwhToday = new Series(SMax);

        // remote commands and the firmware rollout (made up, but the faults of the map send resets and unlocks too)
        public static readonly string[] CmdNames = { "RESET", "UNLOCK CONNECTOR", "CHANGE AVAILABILITY", "TRIGGER MESSAGE", "SET CHARGING PROFILE", "GET DIAGNOSTICS", "UPDATE FIRMWARE" };
        public readonly int[] CmdSent = new int[7], CmdOk = new int[7];
        static readonly double[] CmdRate = { 0.07, 0.03, 0.05, 0.40, 0.12, 0.03 };
        static readonly double[] CmdOkP = { 0.94, 0.88, 0.99, 0.985, 0.995, 0.97, 0.96 };
        readonly double[] cmdAcc = new double[7];
        double fwAcc; int cmdWinN;
        public int FwMajor = 2, FwMinor = 7, FwPatch = 1, FwTotal, FwDone, FwFail, FwActive;
        public string FwVersion { get { return FwMajor + "." + FwMinor + "." + FwPatch; } }
        DateTime nextCmdEv;

        // OCPP message types and how many of each go through (a rate a second, smoothed)
        public static readonly string[] MsgNames = { "MeterValues", "Heartbeat", "StatusNotification", "StartTransaction", "StopTransaction", "Authorize", "BootNotification", "Remote commands" };
        public readonly double[] MsgMix = new double[8];
        readonly double[] msgTypeAcc = new double[8];

        void CountMsg(int type, double n) { msgTypeAcc[Math.Max(0, Math.Min(7, type))] += n; }

        int MsgTypeOf(string line)
        {
            if (line.Contains("MeterValues")) return 0;
            if (line.Contains("Heartbeat")) return 1;
            if (line.Contains("StatusNotification")) return 2;
            if (line.Contains("StartTransaction")) return 3;
            if (line.Contains("StopTransaction")) return 4;
            if (line.Contains("Authorize")) return 5;
            if (line.Contains("BootNotification")) return 6;
            return 7;
        }

        // ------------------------------------------------------------------ set up

        void InitOps()
        {
            int no = OpNames.Length, nc = CantonCodes.Length;
            OpKw = new double[no]; OpKwh24 = new double[no]; OpConn = new int[no]; OpChg = new int[no]; OpFault = new int[no]; OpSites = new int[no];
            CnKw = new double[nc]; CnKwh24 = new double[nc]; CnConn = new int[nc]; CnChg = new int[nc]; CnFault = new int[nc]; CnSites = new int[nc];
            LimitAllKw = 0.0;
            foreach (Site s in Sites)
            {
                s.Canton = CantonOf(s.X, s.Y); s.Op = OpOf(s, s.Canton);
                OpConn[s.Op] += s.Cn.Length; OpSites[s.Op]++; CnConn[s.Canton] += s.Cn.Length; CnSites[s.Canton]++;
                LimitAllKw += s.LimitKw;
                foreach (Conn c in s.Cn) ClsConn[ClassOf(c)]++;
            }
        }

        static int ClassOf(Conn c) { return c.MaxKw >= 100f ? 2 : c.Dc ? 1 : 0; }

        // the day before has run: the rollout is part way through, the log starts with what the system said last
        void ResetOpsAfterWarm()
        {
            FwTotal = Math.Max(10, (int)(Sites.Length * 0.55));
            FwDone = (int)(FwTotal * (0.25 + 0.4 * rnd.NextDouble())); FwFail = FwDone / 40; FwPatch = 1 + rnd.Next(3);
            Events.Clear();
            nextCmdEv = DateTime.UtcNow.AddSeconds(2);
        }

        // ------------------------------------------------------------------ the log

        // The log is for a person to read, so it does not run faster than a line every second or two: a line that comes too soon after
        // the last one is dropped (the quiet ones, info and ok, need a longer gap than a warning or a critical alarm).
        DateTime evNextAny = DateTime.MinValue, evNextLow = DateTime.MinValue;

        public void Ev(int sev, string src, string text)
        {
            if (warming) return;
            DateTime nw = DateTime.Now;
            if (nw < evNextAny || (sev < Sev.Warn && nw < evNextLow)) return;
            evNextAny = nw.AddSeconds(1.5 + rnd.NextDouble() * 1.0);
            if (sev < Sev.Warn) evNextLow = nw.AddSeconds(3.2 + rnd.NextDouble() * 2.0);
            OpEvent e = new OpEvent(); e.T = nw; e.Sev = sev; e.Src = src; e.Text = text;
            Events.Add(e);
            while (Events.Count > 150) Events.RemoveAt(0);
        }

        // a line of the event feed is also a line of the log
        void EvFromFeed(string line)
        {
            if (warming || line.Length < 4) return;
            if ((line.Contains("PLUGGED IN") || line.Contains(" DONE AT ")) && rnd.Next(3) != 0) return;
            int sev = Sev.Info; string src = "SYSTEM", text = line;
            int close = line.IndexOf(']');
            if (line.StartsWith("[") && close > 0 && close < 10) { text = line.Substring(close + 1).Trim(); string tag = line.Substring(1, close - 1); if (tag == "FAULT") { sev = text.Contains("GROUND") || text.Contains("OVERCURRENT") || text.Contains("TEMPERATURE") ? Sev.Crit : Sev.Warn; src = "CHARGER"; } else if (tag == "WARN") { sev = Sev.Warn; src = "SESSION"; } else if (tag == "OCPP") src = "OCPP"; else if (tag == "CPMS") src = "CPMS"; }
            if (text.Contains("BACK IN SERVICE")) { sev = Sev.Ok; src = "CHARGER"; }
            else if (text.Contains("PLUGGED IN") || text.Contains(" DONE AT ")) src = "SESSION";
            else if (text.Contains("GAVE UP")) src = "SESSION";
            // the log reads: what happened (the charger or the driver first)
            Ev(sev, src, text);
        }

        // a station-wide alarm that goes into the counts of the hour
        void Alarm(int sev) { HrAlarm[Math.Max(0, Math.Min(3, sev))][(int)(((hourAbs % 24) + 24) % 24)]++; }

        void RecordRepair(double minutes)
        {
            repairMin.Add(minutes); while (repairMin.Count > 80) repairMin.RemoveAt(0);
            Repairs++;
        }

        // the map's control code or a technician sent a command to a charge point
        public void CountCmd(int kind, bool ok)
        {
            kind = Math.Max(0, Math.Min(6, kind));
            CmdSent[kind]++; if (ok) CmdOk[kind]++;
            CountMsg(7, 1.0);
        }

        // ------------------------------------------------------------------ once a step: commands and the rollout

        void StepOps(DateTime now, double dSim)
        {
            if (Sites == null || Sites.Length == 0) return;
            for (int k = 0; k < CmdRate.Length; k++)
            {
                cmdAcc[k] += CmdRate[k] * dSim;
                while (cmdAcc[k] >= 1.0) { cmdAcc[k] -= 1.0; Command(k, now); }
            }
            // the rollout of new firmware: a few stations are being updated at any time, one after the other
            if (FwTotal > 0)
            {
                fwAcc += 0.25 * dSim;
                while (fwAcc >= 1.0)
                {
                    fwAcc -= 1.0;
                    bool ok = rnd.NextDouble() < 0.97;
                    CmdSent[6]++; if (ok) { CmdOk[6]++; FwDone++; } else FwFail++;
                    CountMsg(7, 2.0);
                    int done = FwDone + FwFail;
                    if (!ok) Ev(Sev.Warn, "CPMS", "FIRMWARE " + FwVersion + " FAILED ON " + Sites[rnd.Next(Sites.Length)].Id + ", ROLLED BACK");
                    else if (done % 60 == 0) Ev(Sev.Info, "CPMS", "FIRMWARE " + FwVersion + " ROLLOUT " + Ui.N0(done) + " OF " + Ui.N0(FwTotal) + " STATIONS, " + Ui.N0(100.0 * done / FwTotal) + "%");
                    if (done >= FwTotal)
                    {
                        Ev(Sev.Ok, "CPMS", "FIRMWARE " + FwVersion + " ROLLOUT COMPLETE, " + Ui.N0(FwFail) + " ROLLED BACK");
                        FwPatch++; if (FwPatch > 9) { FwPatch = 0; FwMinor++; }
                        FwDone = 0; FwFail = 0;
                    }
                }
                FwActive = 10 + (int)(8.0 * (0.5 + 0.5 * Math.Sin(SimSec * 0.07)));
            }
        }

        void Command(int k, DateTime now)
        {
            Site s = Sites[rnd.Next(Sites.Length)];
            int j = rnd.Next(s.Cn.Length);
            bool ok = rnd.NextDouble() < CmdOkP[k];
            CmdSent[k]++; if (ok) CmdOk[k]++;
            CountMsg(7, 2.0);
            cmdWinN++;
            if (warming || now < nextCmdEv) return;
            nextCmdEv = now.AddMilliseconds(1800 + rnd.Next(3800));
            string cp = s.Id + "*" + (j + 1), text; int sev = ok ? Sev.Info : Sev.Warn;
            switch (k)
            {
                case 0: text = "REMOTE RESET (SOFT) " + cp + (ok ? " ACCEPTED" : " REJECTED, CHARGER BUSY"); AddStream("[OCPP] -> Reset " + s.Id + " Soft", false); break;
                case 1: text = "UNLOCK CONNECTOR " + cp + (ok ? " DONE" : " FAILED, RETRY QUEUED"); AddStream("[OCPP] -> UnlockConnector " + cp, false); break;
                case 2: text = "CHANGE AVAILABILITY " + cp + (rnd.Next(2) == 0 ? " TO INOPERATIVE, MAINTENANCE WINDOW" : " TO OPERATIVE"); if (!ok) text += " FAILED"; break;
                case 3: text = "TRIGGER MESSAGE STATUS " + cp + (ok ? " ANSWERED" : " NO ANSWER"); AddStream("[OCPP] -> TriggerMessage " + cp + " StatusNotification", false); break;
                case 4: text = "SET CHARGING PROFILE " + s.Id + " LIMIT " + Ui.N0(s.LimitKw) + " KW" + (ok ? "" : " NOT ACCEPTED"); break;
                default: text = "GET DIAGNOSTICS " + s.Id + (ok ? " UPLOAD COMPLETE" : " UPLOAD TIMED OUT"); break;
            }
            Ev(sev, "REMOTE", text);
        }

        // ------------------------------------------------------------------ once a second

        void SampleOps()
        {
            if (OpKw == null) return;
            Array.Clear(OpKw, 0, OpKw.Length); Array.Clear(OpKwh24, 0, OpKwh24.Length); Array.Clear(OpChg, 0, OpChg.Length); Array.Clear(OpFault, 0, OpFault.Length);
            Array.Clear(CnKw, 0, CnKw.Length); Array.Clear(CnKwh24, 0, CnKwh24.Length); Array.Clear(CnChg, 0, CnChg.Length); Array.Clear(CnFault, 0, CnFault.Length);
            Array.Clear(ClsUse, 0, 3); Array.Clear(ClsKw, 0, 3); Array.Clear(LoadBins, 0, LoadBins.Length);
            int thr = 0; double limBusy = 0.0;
            foreach (Site s in Sites)
            {
                OpKw[s.Op] += s.LoadKw; OpKwh24[s.Op] += s.Kwh24; OpChg[s.Op] += s.Charging; OpFault[s.Op] += s.Faults;
                CnKw[s.Canton] += s.LoadKw; CnKwh24[s.Canton] += s.Kwh24; CnChg[s.Canton] += s.Charging; CnFault[s.Canton] += s.Faults;
                if (s.Busy > 0)
                {
                    foreach (Conn c in s.Cn) if (c.Car != null) { int k = ClassOf(c); ClsUse[k]++; if (c.Car.State == 4) ClsKw[k] += c.Kw; }
                    if (s.Charging > 0)
                    {
                        limBusy += s.LimitKw;
                        bool th = s.Throttling;
                        if (th) thr++;
                        double r = s.LoadKw / Math.Max(1.0, s.LimitKw);
                        LoadBins[th ? 5 : Math.Min(4, (int)(r * 5.0))]++;
                    }
                }
            }
            ThrottledNow = thr; LimitBusyKw = limBusy;
            // the day so far: the hours since midnight
            int cur = (int)(((hourAbs % 24) + 24) % 24);
            double kwh = 0.0, rev = 0.0;
            for (int h = 0; h <= cur; h++) { kwh += HrKwh[h]; rev += HrRev[h]; }
            TodayKwh = kwh; TodayRev = rev; TodayCo2T = kwh * Co2KgPerKwh / 1000.0;
            Availability = ConnTotal > 0 ? 100.0 * (ConnTotal - FaultsNow) / ConnTotal : 100.0;
            Utilisation = ConnTotal > 0 ? 100.0 * (ChargingNow + PluggingNow) / ConnTotal : 0.0;
            double ms = 0.0; foreach (double v in repairMin) ms += v;
            MttrMin = repairMin.Count > 0 ? ms / repairMin.Count : 0.0;
            // the messages by type
            for (int i = 0; i < 8; i++) { MsgMix[i] = MsgMix[i] * 0.85 + msgTypeAcc[i] * 0.15; msgTypeAcc[i] = 0.0; }
            // how long a message takes there and back: a little more when there is more to carry
            double load = Math.Min(1.5, MsgRate / 180.0);
            Lat50 = 34.0 + 26.0 * load + 3.0 * Math.Sin(SimSec * 0.13) + 5.0 * Math.Sin(SimSec * 0.031) + rnd.NextDouble() * 4.0;
            Lat95 = Lat50 * (2.2 + 0.4 * load) + rnd.NextDouble() * 18.0;
            sAvail.Push(Availability); sUtil.Push(Utilisation); sThrottle.Push(thr); sLat50.Push(Lat50); sLat95.Push(Lat95);
            sCmd.Push(cmdWinN); cmdWinN = 0;
            sRev.Push(TodayRev); sKwhToday.Push(TodayKwh);
        }

        // the state of the whole system in a line, for every display: the map says how many incidents are open
        public int OpenCrit, OpenWarn;
        public string Status(out int sev)
        {
            if (Availability < 98.0 || OpenCrit >= 5) { sev = Sev.Crit; return "DEGRADED: " + (Availability < 98.0 ? "AVAILABILITY " + Ui.Pct(Availability) : OpenCrit + " CRITICAL FAULTS OPEN"); }
            if (OpenCrit > 0 || OpenWarn > 0)
            {
                sev = Sev.Warn;
                string t = "ATTENTION: ";
                if (OpenCrit > 0) t += OpenCrit + " CRITICAL";
                if (OpenWarn > 0) t += (OpenCrit > 0 ? ", " : "") + OpenWarn + " WARNING" + (OpenWarn == 1 ? "" : "S");
                return t + ", BEING HANDLED";
            }
            sev = Sev.Ok; return "ALL SYSTEMS NOMINAL";
        }

        // alarms of the last 24 hours by severity
        public int Alarms24(int sev) { int n = 0; for (int h = 0; h < 24; h++) n += HrAlarm[sev][h]; return n; }

        // the newest events, newest last
        public List<OpEvent> LastEvents(int n)
        {
            int from = Math.Max(0, Events.Count - n);
            return Events.GetRange(from, Events.Count - from);
        }
    }
}
