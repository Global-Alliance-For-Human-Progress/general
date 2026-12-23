// Charge Lock: a live view of electric charging in the whole of Switzerland: the charging stations and the
// drivers who use them. Display 1 is a map that glides between all the stations, a district, one busy station,
// a single driver followed from the road to the connector and away, and the road drivers take to a station;
// the other displays are walls of live graphs and tables (the stations, the drivers). A day runs in 20 minutes
// of real time and drives how many drivers need a charge (the commutes).
// Waking any display locks Windows with the same call Win+L uses (unless the lock is switched off with
// set-lock.ps1, for testing).
//
// Modes (the standard screensaver command line):
//   /s     run the saver          /c   settings (none)      /p   preview (ignored)
//   /t     test run: exits by itself after 9 seconds, never locks
//   /t <file.png> [scene]  same, and saves a picture of its own window (scene 0 map, 1 stations, 2 drivers)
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
    // how far the start has got, for the loading screen (and a log of how long each part took, with CHARGELOCK_PROF set)
    static class Loading
    {
        public static volatile string Stage = "STARTING";
        public static volatile float Pct;                 // 0 to 1
        public static volatile int Placed, Drivers;       // stations placed so far, drivers put on the road
        public static volatile City Map;                  // the map, as soon as it is read
        public static volatile bool Done;
        static readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
        static readonly System.Text.StringBuilder log = new System.Text.StringBuilder();
        public static void Set(string stage, float pct) { Stage = stage; Pct = pct; log.AppendLine(clock.Elapsed.TotalSeconds.ToString("0.0") + " s  " + stage); }
        public static void Write()
        {
            if (Environment.GetEnvironmentVariable("CHARGELOCK_PROF") != null) try { File.WriteAllText(Path.Combine(Path.GetTempPath(), "chargelock_load.txt"), log.ToString() + clock.Elapsed.TotalSeconds.ToString("0.0") + " s  done"); } catch (Exception) { }
        }
    }

    static class Program
    {
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] static extern IntPtr GetDesktopWindow();
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] static extern bool LockWorkStation();

        // True for a real run: waking the saver then locks Windows (same as Win+L).
        public static bool LockOnExit;
        public static Sim Shared;
        public static volatile Sim Standin;       // the empty network shown while the real one is built
        public static volatile bool Ready;        // the real network is built
        public static volatile Exception BootError;
        public static bool Live;                  // a real run (not a test picture): the displays start at once and fill in

        public static Sim Current() { return Shared ?? Standin; }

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

        // Writes an error to error.log. In a test render the log goes next to the program, so it is easy to find.
        public static void Log(Exception ex)
        {
            try
            {
                string dir = Render ? AppDomain.CurrentDomain.BaseDirectory : SettingsDir;
                Directory.CreateDirectory(dir);
                File.AppendAllText(Path.Combine(dir, "error.log"), DateTime.Now.ToString("s") + "  " + (ex == null ? "unknown error" : ex.ToString()) + "\r\n\r\n");
            }
            catch { /* nothing more to do */ }
        }

        public static bool Render;

        public static void Fail(Exception ex)
        {
            Log(ex);
            if (LockOnExit) LockNow();
            Environment.Exit(1);
        }

        // the one simulation every display looks at
        public static Sim GetSim()
        {
            if (Shared == null)
            {
                Loading.Set("READING THE MAP", 0.02f);
                City c = City.LoadChosen(SettingsDir);
                if (c == null) throw new InvalidOperationException("No city map found: run make-city.ps1, then install.ps1 again.");
                Loading.Map = c;
                Loading.Set("BUILDING THE ROAD NETWORK", 0.25f);
                Shared = new Sim(c);
                Loading.Done = true; Loading.Write();
            }
            return Shared;
        }

        // Reads the map and builds the road network (a second or so), then the real network in the background (the charge points, the
        // drivers, the day before: about ten seconds). As soon as the map is there the displays start with an empty network
        // (Standin) and swap to the real one when it is ready.
        public static void Boot()
        {
            try
            {
                Loading.Set("READING THE MAP", 0.02f);
                City c = City.LoadChosen(SettingsDir);
                if (c == null) throw new InvalidOperationException("No city map found: run make-city.ps1, then install.ps1 again.");
                Loading.Map = c;
                Loading.Set("BUILDING THE ROAD NETWORK", 0.25f);
                RoadGraph g = new RoadGraph(c.Roads);
                Standin = new Sim(c, g, true);
                Shared = new Sim(c, g);
                Ready = true; Loading.Done = true; Loading.Write();
            }
            catch (Exception ex) { BootError = ex; Loading.Done = true; }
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
                Render = true;
                int scene = 0, secs = 6;
                if (args.Length > 2) int.TryParse(args[2], out scene);
                if (args.Length > 3) int.TryParse(args[3], out secs);
                SetProcessDPIAware();
                System.Drawing.Rectangle area = Screen.PrimaryScreen.Bounds;
                if (Dbg.SizeW > 200 && Dbg.SizeH > 200) area = new System.Drawing.Rectangle(0, 0, Dbg.SizeW, Dbg.SizeH);
                // test only: CHARGELOCK_BOOT=1 renders the real start (the empty network first, the real one swapped in when ready)
                if (Environment.GetEnvironmentVariable("CHARGELOCK_BOOT") != null)
                {
                    Live = true;
                    System.Threading.Thread bt = new System.Threading.Thread(Boot); bt.IsBackground = true; bt.Start();
                    while (Standin == null && BootError == null) System.Threading.Thread.Sleep(20);
                    if (BootError != null) { Log(BootError); return 1; }
                }
                SaverForm pic = new SaverForm(area, true, null, 0, scene);
                pic.RenderPicture(args[1], Math.Max(1, secs), args.Length > 4 ? args[4] : null);
                return 0;
            }

            if (mode == "/loadshot")
            {
                // test only: saves the loading screen every second into a folder, with no window on the screen
                if (args.Length < 2) return 1;
                SetProcessDPIAware();
                System.Drawing.Rectangle area = Screen.PrimaryScreen.Bounds;
                LoadingForm lf = new LoadingForm(area, 0);
                IntPtr handle = lf.Handle;
                System.Threading.Thread th = new System.Threading.Thread(delegate () { try { GetSim(); } catch (Exception ex) { Log(ex); } Loading.Done = true; });
                th.IsBackground = true; th.Start();
                int n = 0; DateTime t0 = DateTime.UtcNow, next = t0;
                while (!Loading.Done || n < 2)
                {
                    lf.Invalidate();
                    if (DateTime.UtcNow >= next)
                    {
                        next = next.AddSeconds(1.5);
                        using (System.Drawing.Bitmap bm = new System.Drawing.Bitmap(area.Width, area.Height)) { lf.DrawToBitmap(bm, new System.Drawing.Rectangle(0, 0, area.Width, area.Height)); bm.Save(System.IO.Path.Combine(args[1], "l" + (n++).ToString("00") + ".png")); }
                    }
                    Application.DoEvents(); System.Threading.Thread.Sleep(30);
                }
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
                // The map is read and the day before the start run in the background while every display shows the loading
                // screen, so the desktop is never left showing and the screen is never just black.
                List<Form> covers = new List<Form>();
                for (int i = 0; i < screens.Count; i++) { LoadingForm lf = new LoadingForm(screens[i].Bounds, i); lf.Show(); covers.Add(lf); }
                Application.DoEvents();
                Live = true;
                System.Threading.Thread loader = new System.Threading.Thread(Boot);
                loader.IsBackground = true;
                loader.Start();
                // only the map and the roads are waited for (a second or so); the rest of the network fills in on the displays
                while (Standin == null && BootError == null) { foreach (Form cv in covers) cv.Invalidate(); Application.DoEvents(); System.Threading.Thread.Sleep(16); }
                if (BootError != null) Fail(BootError);
                for (int i = 0; i < screens.Count; i++) new SaverForm(screens[i].Bounds, test, shot, i, forced).Show();
                foreach (Form cv in covers) cv.Close();
                Application.Run();
            }
            return 0;
        }
    }
}
