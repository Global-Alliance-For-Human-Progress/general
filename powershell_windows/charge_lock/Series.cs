// A sliding window of samples, one every second, that the live graphs draw from.
using System;
using System.Collections.Generic;

namespace ChargeLock
{
    class Series
    {
        public readonly List<float> V = new List<float>();
        public readonly int Max;

        public Series(int max) { Max = max; }

        public int Count { get { return V.Count; } }
        public float Last { get { return V.Count == 0 ? 0f : V[V.Count - 1]; } }

        public void Push(double v)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) v = 0.0;
            V.Add((float)v);
            if (V.Count > Max) V.RemoveAt(0);
        }

        // the sample "back" steps before the newest (0 is the newest); the oldest one if there are not that many
        public float Back(int back)
        {
            if (V.Count == 0) return 0f;
            int i = V.Count - 1 - back;
            return V[i < 0 ? 0 : i];
        }

        // smallest and largest of the newest n samples
        public void Range(int n, out float lo, out float hi)
        {
            lo = float.MaxValue; hi = float.MinValue;
            for (int i = Math.Max(0, V.Count - n); i < V.Count; i++) { if (V[i] < lo) lo = V[i]; if (V[i] > hi) hi = V[i]; }
            if (lo > hi) { lo = 0f; hi = 1f; }
        }

        // the newest n samples averaged
        public float Avg(int n)
        {
            if (V.Count == 0) return 0f;
            int from = Math.Max(0, V.Count - n); float s = 0f;
            for (int i = from; i < V.Count; i++) s += V[i];
            return s / (V.Count - from);
        }
    }
}
