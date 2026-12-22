// Hacker Lock: a Person of Interest style screensaver, built up one step at a time.
// Waking any display locks Windows with the same call Win+L uses (unless the lock is switched off with
// set-lock.ps1, for testing).
//
// Modes (the standard screensaver command line):
//   /s     run the saver          /c   settings (none)      /p   preview (ignored)
//   /t     test run: exits by itself after 9 seconds, never locks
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

        public static void Log(Exception ex)
        {
            try
            {
                Directory.CreateDirectory(SettingsDir);
                File.AppendAllText(Path.Combine(SettingsDir, "error.log"), DateTime.Now.ToString("s") + "  " + (ex == null ? "unknown error" : ex.ToString()) + "\r\n\r\n");
            }
            catch { /* nothing more to do */ }
        }

        public static void Fail(Exception ex)
        {
            Log(ex);
            if (LockOnExit) LockNow();
            Environment.Exit(1);
        }

        const int WM_SYSCOMMAND = 0x0112;
        static readonly IntPtr SC_SCREENSAVE = new IntPtr(0xF140);

        [STAThread]
        static int Main(string[] args)
        {
            string mode = args.Length > 0 ? args[0].Trim().ToLowerInvariant() : "/c";

            if (mode.StartsWith("/c") || mode.StartsWith("-c"))
            {
                MessageBox.Show("Hacker Lock has no settings.\n\nPress Ctrl+Alt+H to start it now.\nIt also starts after the idle time set in Screen Saver Settings, and locks Windows when you wake it.",
                    "Hacker Lock", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return 0;
            }
            if (mode.StartsWith("/p") || mode.StartsWith("-p")) return 0;

            if (mode == "/lock")
            {
                SendMessage(GetDesktopWindow(), WM_SYSCOMMAND, SC_SCREENSAVE, IntPtr.Zero);
                return 0;
            }

            if (mode == "/sitemap")          // test only: the made-up places as pictures, /sitemap folder [seeds]
            {
                if (args.Length < 2) return 1;
                int seeds = args.Length > 2 ? int.Parse(args[2]) : 2;
                System.IO.Directory.CreateDirectory(args[1]);
                for (int kind = 0; kind < 3; kind++)
                    for (int sd = 1; sd <= seeds; sd++)
                    {
                        CityInfo ci = new CityInfo("T", "", "T", 0, 0); ci.Site = true; ci.Seed = sd * 7919 + kind; ci.Kind = kind;
                        CityMap m = new CityMap(); m.BuildAsync("", ci);
                        while (m.Img == null && !m.Failed) System.Threading.Thread.Sleep(50);
                        if (m.Failed) { Console.WriteLine("failed " + kind + " " + sd); continue; }
                        System.Threading.Thread.Sleep(100);
                        using (System.Drawing.Bitmap small = new System.Drawing.Bitmap(1600, 1000))
                        using (System.Drawing.Graphics sg = System.Drawing.Graphics.FromImage(small))
                        {
                            sg.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                            sg.DrawImage(m.Img, new System.Drawing.Rectangle(0, 0, 1600, 1000), 0, 0, CityMap.MW, CityMap.MH, System.Drawing.GraphicsUnit.Pixel);
                            small.Save(System.IO.Path.Combine(args[1], "site" + kind + "_" + sd + ".png"), System.Drawing.Imaging.ImageFormat.Png);
                        }
                        Console.WriteLine("ok " + kind + " " + sd + " edges " + m.Net.E.Length + " signals " + m.Net.SignalNodes.Count);
                    }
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
