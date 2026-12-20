// What a screensaver says and how it is coloured. This file is the shared part: the fields every
// theme fills in and a few helpers. Each screensaver supplies its own Theme.Create() in its own
// folder (hacker_lock/ThemePoi.cs, charge_lock/ThemeEv.cs).
using System;
using System.Collections.Generic;
using System.Drawing;

namespace Lock
{
    partial class Theme
    {
        public bool Ev;
        public bool Calm;   // a quiet, focused screen: no rain behind the map, a fixed lock message, no random glitches or alerts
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
        public static readonly Color EvCyan = Color.FromArgb(90, 205, 255);
        public static readonly Color EvOrange = Color.FromArgb(255, 150, 60);
        public static readonly Color EvPurple = Color.FromArgb(196, 140, 255);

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

    }
}
