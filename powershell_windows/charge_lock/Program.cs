// Charge Lock: a live operations room for electric mobility in a real city (Zurich by default). Every
// electric car on the road, every train and tram, every charge point, substation and power plant is on
// the map; when something fails the camera zooms in on it like a satellite and a crew is dispatched.
// Waking any display locks Windows with the same call Win+L uses (unless the lock is switched off with
// set-lock.ps1, for testing).
//
// Display 1 shows the map; the other displays show the power grid and the charging network, so the map
// is never repeated.
//
// Modes (the standard screensaver command line):
//   /s     run the saver          /c   settings (none)      /p   preview (ignored)
//   /t     test run: exits by itself after 9 seconds, never locks
//   /t <file.png> [scene]  same, and saves a picture of its own window (scene 0 map, 1 power grid, 2 charging network)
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

namespace ChargeLock
{
    static class Program
    {
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] static extern IntPtr GetDesktopWindow();
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] static extern bool LockWorkStation();

        // True for a real run: waking the saver then locks Windows (same as Win+L).
        public static bool LockOnExit;
        public static Grid Shared;

        public static string SettingsDir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ChargeLock"); }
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

        // the one grid every display looks at
        public static Grid GetGrid()
        {
            if (Shared == null)
            {
                City c = City.LoadChosen(SettingsDir);
                if (c == null) throw new InvalidOperationException("No city map found: run make-city.ps1, then install.ps1 again.");
                Shared = new Grid(c);
            }
            return Shared;
        }

        const int WM_SYSCOMMAND = 0x0112;
        static readonly IntPtr SC_SCREENSAVE = new IntPtr(0xF140);

        [STAThread]
        static int Main(string[] args)
        {
            string mode = args.Length > 0 ? args[0].Trim().ToLowerInvariant() : "/c";

            if (mode.StartsWith("/c") || mode.StartsWith("-c"))
            {
                MessageBox.Show("Charge Lock has no settings.\n\nPress Ctrl+Alt+E to start it now.\nIt also starts after the idle time set in Screen Saver Settings, and locks Windows when you wake it.\n\nTo show another city, run make-city.ps1.",
                    "Charge Lock", MessageBoxButtons.OK, MessageBoxIcon.Information);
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
            using (Mutex single = new Mutex(true, "ChargeLockSaverInstance", out created))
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
