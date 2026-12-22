// The numbers that go into the graphs and the cards: counters summed up once a second, the last 24 hours hour
// by hour (a ring), the sessions that have finished, the waiting times, the faults, and the driver the map and
// the charge curve follow. All of it is made by the same cars and stations that are drawn on the map.
using System;
using System.Collections.Generic;
using System.Drawing;

namespace ChargeLock
{
    partial class Sim
    {
        public const int SMax = 240;

        // what is going on right now, summed up each second
        public int ChargingNow, PluggingNow, QueuedNow, FaultsNow, Enroute, ConnTotal, DcCharging, AcCharging, StationsBusy, FreeNow, DrivingNow, StationsOnline;
        public double ChargeKw, AcKw, DcKw, DemandKw, MsgRate, AvgWaitMin, PerMin;
        public List<Car> CarsCharging = new List<Car>();   // every driver that is charging now, on the map's streets or elsewhere in the network
        double msgAcc;

        // the last 24 hours: slot = absolute hour mod 24; the newest hour is the one that is going on now
        long hourAbs;
        public readonly float[] HrKwh = new float[24];
        public readonly int[] HrSess = new int[24], HrArr = new int[24], HrGaveUp = new int[24];
        public double Kwh24;
        public int Sess24, Arr24, GaveUp24;
        readonly List<double> startTimes = new List<double>();   // when sessions started (sim seconds), for sessions per minute

        public readonly List<Done> DoneList = new List<Done>();            // the sessions that have finished, newest last
        public readonly List<float> WaitList = new List<float>();          // how long drivers waited for a connector, in minutes
        public readonly List<FaultRec> Faults = new List<FaultRec>();

        // the graphs read these, one sample a second
        public readonly Series sActive = new Series(SMax), sKw = new Series(SMax), sAc = new Series(SMax), sDc = new Series(SMax),
            sDemand = new Series(SMax), sQueue = new Series(SMax), sWait = new Series(SMax), sPerMin = new Series(SMax),
            sOnWay = new Series(SMax), sFree = new Series(SMax), sMsgs = new Series(SMax), sFault = new Series(SMax), sPlugging = new Series(SMax);

        // the driver the map follows and the charge curve is drawn for
        public Car Followed;
        public bool FollowLock;
        public readonly List<PointF> Trace = new List<PointF>();           // battery (0..1) and power (kW) so far
        DateTime nextTrace, nextPick;

        public void Follow(Car c) { Followed = c; FollowLock = true; Trace.Clear(); }
        public void Unfollow() { FollowLock = false; }

        // the slot of the hour `back` hours ago (0 is the hour that is going on)
        public int SlotBack(int back) { return (int)((((hourAbs - back) % 24) + 24) % 24); }
        // the hour of the day of that hour
        public int HourOfDayBack(int back) { return SlotBack(back); }

        // how far a driver on his way to a station still has to drive, in metres
        public float RemainingM(Car m)
        {
            if (m.Path == null || m.Path.Count == 0) return 0f;
            float d = Math.Max(0f, m.Len - m.T);
            for (int i = m.PathI; i + 1 < m.Path.Count; i++)
            {
                float dx = G.NX[m.Path[i + 1]] - G.NX[m.Path[i]], dy = G.NY[m.Path[i + 1]] - G.NY[m.Path[i]];
                d += (float)Math.Sqrt(dx * dx + dy * dy);
            }
            return d;
        }

        // when he gets there, in minutes of the simulated day
        public double EtaMin(Car m)
        {
            double sec = RemainingM(m) / (Math.Max(8f, m.Spd) * TS);
            return sec * Speed / 60.0;
        }

        static readonly double[] DriveKeys = { 0.012, 0.008, 0.006, 0.006, 0.010, 0.024, 0.058, 0.098, 0.082, 0.056, 0.050, 0.054, 0.062, 0.058, 0.056, 0.064, 0.085, 0.104, 0.088, 0.062, 0.044, 0.032, 0.022, 0.016 };

        // a new hour has begun: its slot starts again at zero
        void RollHour()
        {
            long h = (long)Math.Floor(SimSec / 3600.0);
            while (hourAbs < h)
            {
                hourAbs++;
                int slot = (int)(((hourAbs % 24) + 24) % 24);
                HrKwh[slot] = 0f; HrSess[slot] = 0; HrArr[slot] = 0; HrGaveUp[slot] = 0; HrRev[slot] = 0f;
                for (int sv = 0; sv < 4; sv++) HrAlarm[sv][slot] = 0;
                foreach (Site s in Sites) { s.HrKwh[slot] = 0f; s.HrSess[slot] = 0; s.HrUtil[slot] = 0f; s.HrUtilN[slot] = 0; }
            }
        }

        void RecordStart(Site s, Car m, int slot)
        {
            startTimes.Add(SimSec);
            HrSess[slot]++; s.HrSess[slot]++;
            msgAcc += 2; CountMsg(3, 1.0); CountMsg(5, 1.0);
            WaitList.Add(m.WaitedMin); while (WaitList.Count > 300) WaitList.RemoveAt(0);
        }

        void RecordDone(Site s, Car m, Conn c)
        {
            Done d = new Done();
            d.Plate = m.Plate; d.Site = s.Title; d.Kwh = m.SessKwh; d.Minutes = (float)((SimSec - m.SessStart) / 60.0); d.Dc = c.Dc; d.T = SimSec;
            DoneList.Add(d);
            while (DoneList.Count > 400) DoneList.RemoveAt(0);
        }

        void GaveUp24Add(int slot) { HrGaveUp[slot]++; }

        // ------------------------------------------------------------------ the followed driver

        void StepFollowed(DateTime now)
        {
            if (warming) return;
            bool ok = Followed != null && (FollowLock || (Followed.State == 4 && Followed.Soc < Followed.Target - 0.005f));
            if (!ok && !FollowLock && now >= nextPick)
            {
                nextPick = now.AddSeconds(1);
                Car best = null; float bs = -1f;
                foreach (Car m in CarsCharging)
                {
                    if (m.State != 4 || m.Site < 0 || m.Conn < 0 || m.Soc >= m.Target - 0.1f) continue;
                    Conn c = Sites[m.Site].Cn[m.Conn];
                    // a fast charge from a low battery makes the longest, most telling curve
                    float score = (c.Dc ? 1f : 0f) + (1f - m.Soc) * 2f + c.MaxKw / 300f + Sites[m.Site].Cn.Length / 25f;
                    if (score > bs) { bs = score; best = m; }
                }
                if (best != null) { Followed = best; Trace.Clear(); }
            }
            if (Followed != null && Followed.State == 4 && now >= nextTrace)
            {
                nextTrace = now.AddMilliseconds(250);
                Trace.Add(new PointF(Followed.Soc, Followed.Kw));
                if (Trace.Count > 500) Trace.RemoveAt(0);
            }
        }

        // ------------------------------------------------------------------ once a second

        void Sample()
        {
            int ch = 0, dc = 0, pl = 0, q = 0, fl = 0, nconn = 0, online = 0, busySites = 0, free = 0;
            double kw = 0, akw = 0, dkw = 0, dem = 0;
            List<Car> chg2 = new List<Car>(CarsCharging.Count + 64);
            int slot = (int)(((hourAbs % 24) + 24) % 24);
            foreach (Site s in Sites)
            {
                int busy = 0, chg = 0, plg = 0, f = 0; double load = 0, demand = 0;
                foreach (Conn c in s.Cn)
                {
                    nconn++;
                    if (c.State == 2) f++;
                    else if (c.Car == null) free++;
                    if (c.Car != null) busy++;
                    if (c.Car != null && c.Car.State == 3) plg++;
                    if (c.Car != null && c.Car.State == 4) { chg++; chg2.Add(c.Car); load += c.Kw; demand += c.Demand; if (c.Dc) { dc++; dkw += c.Kw; } else akw += c.Kw; }
                }
                s.Busy = busy; s.Charging = chg; s.Plugging = plg; s.Faults = f; s.LoadKw = load; s.DemandKw = demand;
                s.Hist.Push(load);
                s.HrUtil[slot] += busy / (float)s.Cn.Length; s.HrUtilN[slot]++;
                // the last 24 hours of this station
                double kwh = 0, ut = 0; int ss = 0, un = 0;
                for (int h = 0; h < 24; h++) { kwh += s.HrKwh[h]; ss += s.HrSess[h]; if (s.HrUtilN[h] > 0) { ut += s.HrUtil[h] / s.HrUtilN[h]; un++; } }
                s.Kwh24 = kwh; s.Sessions24 = ss; s.Util24 = un > 0 ? ut / un : 0.0;
                double cutoff = SimSec - 86400.0;
                while (s.FaultTimes.Count > 0 && s.FaultTimes[0] < cutoff) s.FaultTimes.RemoveAt(0);
                s.Faults24 = s.FaultTimes.Count;
                ch += chg; pl += plg; q += s.QN; fl += f; kw += load; dem += demand;
                if (f < s.Cn.Length) online++;
                if (busy > 0) busySites++;
            }
            CarsCharging = chg2;
            // the drivers on the streets are a sample of the fleet: the ones on the way to a station are scaled up to the
            // size of the network, in the same proportion as the ones at the stations
            int en = 0, atSite = 0, haveReal = 0;
            foreach (Car m in Cars)
            {
                if (m.State == 1) en++;
                if (m.State >= 2 && m.State <= 4) atSite++;
                if (m.State >= 1 && m.State <= 4) haveReal++;
            }
            double ratio0 = Math.Min(0.5, en / (double)Math.Max(6, atSite));
            int enFleet = (int)Math.Round(ratio0 * (ch + pl + q));
            // how many of the whole fleet are driving: a share that follows the day
            double driveShare = Prof(DriveKeys, Hour) * (1.0 + 0.06 * Math.Sin(SimSec * 0.0011));
            DrivingNow = (int)Math.Round(Math.Max(0.0, FleetDrivers * driveShare - enFleet));
            ChargingNow = ch; PluggingNow = pl; DcCharging = dc; AcCharging = ch - dc; QueuedNow = q; FaultsNow = fl; Enroute = enFleet;
            ConnTotal = nconn; FreeNow = free; StationsOnline = online; StationsBusy = busySites;
            ChargeKw = kw; AcKw = akw; DcKw = dkw; DemandKw = dem;
            while (startTimes.Count > 0 && startTimes[0] < SimSec - 1800.0) startTimes.RemoveAt(0);
            PerMin = startTimes.Count / 30.0;
            double ws = 0; int wn = Math.Min(60, WaitList.Count);
            for (int i = WaitList.Count - wn; i < WaitList.Count; i++) ws += WaitList[i];
            AvgWaitMin = wn > 0 ? ws / wn : 0.0;
            // the last 24 hours, summed
            double e = 0; int sess = 0, arr = 0, gu = 0;
            for (int h = 0; h < 24; h++) { e += HrKwh[h]; sess += HrSess[h]; arr += HrArr[h]; gu += HrGaveUp[h]; }
            Kwh24 = e; Sess24 = sess; Arr24 = arr; GaveUp24 = gu;
            // batteries run down faster or slower, so that about as many drivers are at the stations as the time of day calls for
            double want = Rho(Hour) * Cars.Length * 0.30 * (0.94 + 0.12 * Math.Sin(SimSec * 0.0007));
            if (want > 1.0)
            {
                double ratio = haveReal / want;
                if (ratio < 0.92) drainScale *= 1.06; else if (ratio > 1.08) drainScale *= 0.94;
                drainScale = Math.Max(0.08, Math.Min(10.0, drainScale));
            }
            MsgRate = msgAcc; msgAcc = 0;

            SampleOps();
            sActive.Push(ch); sKw.Push(kw / 1000.0); sAc.Push(akw / 1000.0); sDc.Push(dkw / 1000.0); sDemand.Push(dem / 1000.0);
            sQueue.Push(q); sWait.Push(AvgWaitMin); sPerMin.Push(PerMin); sOnWay.Push(enFleet); sFree.Push(free); sMsgs.Push(MsgRate); sFault.Push(fl); sPlugging.Push(pl);
        }
    }
}
