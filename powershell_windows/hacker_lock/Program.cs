// Hacker Lock: a Person of Interest style screensaver. You are the analyst: the Machine tracks every
// house, car and phone in a made up but realistic world, picks out one person, follows them from orbit to the street and
// breaks into their phone. Waking any display locks Windows with the same call Win+L uses (unless the lock is switched
// off with set-lock.ps1, for testing).
//
// Display 1 shows the map; the other displays show the device registry and the case file, so the map
// is never repeated.
//
// Modes (the standard screensaver command line):
//   /s     run the saver          /c   settings (none)      /p   preview (ignored)
//   /t     test run: exits by itself after 9 seconds, never locks
//   /t <file.png> [scene]  same, and saves a picture of its own window (scene 0 world, 1 registry, 2 case file, 3 the home town's street level)
//   /render <file.png> [scene] [seconds] [folder]  draw one scene to a picture with NO window (for testing, so
//          it never takes over the screen); with a folder it also saves a picture every half second into it
//   /lock  ask Windows to start the configured screensaver right now
//
// Built with the C# 5 compiler that ships with Windows, so no SDK is needed.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace HackerLock
{
    static class Program
    {
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] static extern IntPtr GetDesktopWindow();
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] static extern bool LockWorkStation();

        // True for a real run: waking the saver then locks Windows (same as Win+L).
        public static bool LockOnExit;
        public static Watch Shared;
        public static Globe SharedGlobe;

        public static string SettingsDir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HackerLock"); }
        }

        // The lock on wake can be switched off while testing: lock.txt next to the settings holds "on" or "off".
        static bool LockEnabled()
        {
            try
            {
                string f = Path.Combine(SettingsDir, "lock.txt");
                if (File.Exists(f)) return File.ReadAllText(f).Trim().ToLowerInvariant() != "off";
            }
            catch { /* unreadable: stay secure */ }
            return true;
        }

        public static void LockNow() { LockWorkStation(); }

        public static void Fail(Exception ex)
        {
            try
            {
                Directory.CreateDirectory(SettingsDir);
                File.AppendAllText(Path.Combine(SettingsDir, "error.log"), DateTime.Now.ToString("s") + "  " + (ex == null ? "unknown error" : ex.ToString()) + "\r\n\r\n");
            }
            catch { /* nothing more to do */ }
            if (LockOnExit) LockNow();
            Environment.Exit(1);
        }

        public static WorldData SharedWorld;

        // the made up world, the same every time
        public static WorldData GetWorld()
        {
            if (SharedWorld == null) SharedWorld = WorldData.Generate();
            return SharedWorld;
        }

        // the one watch every display looks at: the city named in city.txt next to the settings, else the world's home city
        public static Watch GetWatch()
        {
            if (Shared == null)
            {
                WorldData w = GetWorld();
                WCity pick = w.HomeCity;
                try
                {
                    string f = Path.Combine(SettingsDir, "city.txt");
                    if (File.Exists(f))
                    {
                        string want = File.ReadAllText(f).Trim();
                        foreach (WCity wc in w.Cities) if (string.Equals(wc.Name, want, StringComparison.OrdinalIgnoreCase)) pick = wc;
                    }
                }
                catch (Exception) { }
                Shared = new Watch(CityGen.Generate(w, pick));
            }
            return Shared;
        }

        // the whole world, with the home town's street level watch inside it
        public static Globe GetGlobe()
        {
            if (SharedGlobe == null)
            {
                Watch local = GetWatch();
                local.Manual = true;   // the world decides when a threat comes up in the home town
                SharedGlobe = new Globe(GetWorld(), local);
            }
            return SharedGlobe;
        }

        const int WM_SYSCOMMAND = 0x0112;
        static readonly IntPtr SC_SCREENSAVE = new IntPtr(0xF140);

        [STAThread]
        static int Main(string[] args)
        {
            string mode = args.Length > 0 ? args[0].Trim().ToLowerInvariant() : "/c";
            // big map pictures are made while the screen runs: do not let the collector stop the screen for them
            try { System.Runtime.GCSettings.LatencyMode = System.Runtime.GCLatencyMode.SustainedLowLatency; } catch (Exception) { }

            if (mode.StartsWith("/c") || mode.StartsWith("-c"))
            {
                MessageBox.Show("Hacker Lock has no settings.\n\nPress Ctrl+Alt+H to start it now.\nIt also starts after the idle time set in Screen Saver Settings, and locks Windows when you wake it.\n\nThe world is made up, the same every time. To start in another city, put its name in city.txt next to the settings.",
                    "Hacker Lock", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return 0;
            }
            if (mode.StartsWith("/p") || mode.StartsWith("-p")) return 0;

            if (mode == "/lock")
            {
                SendMessage(GetDesktopWindow(), WM_SYSCOMMAND, SC_SCREENSAVE, IntPtr.Zero);
                return 0;
            }

            if (mode == "/render")
            {
                if (args.Length < 2) return 1;
                int scene = 0, secs = 6;
                if (args.Length > 2) int.TryParse(args[2], out scene);
                if (args.Length > 3) int.TryParse(args[3], out secs);
                SetProcessDPIAware();
                System.Drawing.Rectangle area = Screen.PrimaryScreen.Bounds;
                SaverForm pic = new SaverForm(area, true, null, 0, scene);
                pic.RenderPicture(args[1], Math.Max(1, secs), args.Length > 4 ? args[4] : null);
                return 0;
            }

            bool test = mode == "/t";
            if (!(test || mode.StartsWith("/s") || mode.StartsWith("-s"))) return 0;

            LockOnExit = !test && LockEnabled();
            SetProcessDPIAware();
            // A screensaver must never leave an error dialog on screen or leave the desktop open:
            // log it, lock Windows (for a real run) and quit.
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate (object s, ThreadExceptionEventArgs e) { Fail(e.Exception); };
            AppDomain.CurrentDomain.UnhandledException += delegate (object s, UnhandledExceptionEventArgs e) { Fail(e.ExceptionObject as Exception); };
            bool created;
            using (Mutex single = new Mutex(true, "HackerLockSaverInstance", out created))
            {
                if (!created) return 0;
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                string shot = (test && args.Length > 1) ? args[1] : null;
                int forced = -1;
                if (test && args.Length > 2) int.TryParse(args[2], out forced);
                List<Screen> screens = new List<Screen>(Screen.AllScreens);
                // Primary first, the rest left to right.
                screens.Sort(delegate (Screen a, Screen b)
                {
                    if (a.Primary != b.Primary) return a.Primary ? -1 : 1;
                    return a.Bounds.X.CompareTo(b.Bounds.X);
                });
                for (int i = 0; i < screens.Count; i++) new SaverForm(screens[i].Bounds, test, shot, i, forced).Show();
                Application.Run();
            }
            return 0;
        }
    }
}
