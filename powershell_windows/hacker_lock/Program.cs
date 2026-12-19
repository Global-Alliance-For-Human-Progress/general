// Hacker Lock and Charge Lock: live "hacking" screensavers for Windows. They are built from the
// same sources; which one you get depends on the program's name (a name containing "Charge" is
// Charge Lock, anything else is Hacker Lock). See Theme.cs for what each says.
//
// Every display runs its own scene director: it picks a scene at random (main scene, relationship
// or charging graph, backend feed, session card, radar, oscilloscope, hex wall, typing terminal),
// holds it for a random time, then glitches into another. No two displays show the same scene at
// once, and random alerts interrupt whatever is showing. Waking any display locks Windows with the
// same call Win+L uses (unless the lock is switched off in lock.txt, for testing).
//
// Modes (the standard screensaver command line):
//   /s     run the saver          /c   settings (none)      /p   preview (ignored)
//   /t     test run: exits by itself after 9 seconds, never locks
//   /t <file.png> [scene]  same, and saves a picture of its own window to that file; the optional
//          scene number (0 to 7) pins that scene (for testing on a single display)
//   /render <file.png> [scene] [seconds]  draw one scene to a picture with NO window (for testing,
//          so it never takes over the screen); scene 0 to 7, default 6 seconds of animation
//   /lock  ask Windows to start the configured screensaver right now
//
// Built with the C# 5 compiler that ships with Windows, so no SDK is needed.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace Lock
{
    static class Program
    {
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] static extern IntPtr GetDesktopWindow();
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] static extern bool LockWorkStation();

        // True for a real run: waking the saver then locks Windows (same as Win+L), so the sign-in
        // is always asked for. Windows' own "lock on wake" skips it when you wake within a few
        // seconds of the start, which is why this does not rely on it.
        public static bool LockOnExit;

        // The lock on wake can be switched off while testing: %LOCALAPPDATA%\HackerLock\lock.txt holds
        // "on" or "off" (set it with set-lock.ps1). With no file it is on, so it is secure by default.
        static bool LockEnabled()
        {
            try
            {
                string f = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HackerLock", "lock.txt");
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
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HackerLock");
                Directory.CreateDirectory(dir);
                File.AppendAllText(Path.Combine(dir, "error.log"), DateTime.Now.ToString("s") + "  " + (ex == null ? "unknown error" : ex.ToString()) + "\r\n\r\n");
            }
            catch { /* nothing more to do */ }
            if (LockOnExit) LockNow();
            Environment.Exit(1);
        }

        const int WM_SYSCOMMAND = 0x0112;
        static readonly IntPtr SC_SCREENSAVE = new IntPtr(0xF140);

        [STAThread]
        static int Main(string[] args)
        {
            Theme theme = Theme.ForExecutable(Path.GetFileNameWithoutExtension(Application.ExecutablePath));
            string mode = args.Length > 0 ? args[0].Trim().ToLowerInvariant() : "/c";

            if (mode.StartsWith("/c") || mode.StartsWith("-c"))
            {
                MessageBox.Show(theme.Name + " has no settings.\n\nPress " + (theme.Ev ? "Ctrl+Alt+E" : "Ctrl+Alt+H") + " to start it now.\nIt also starts after the idle time set in Screen Saver Settings, and locks Windows when you wake it.",
                    theme.Name, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return 0;
            }
            if (mode.StartsWith("/p") || mode.StartsWith("-p")) return 0;

            if (mode == "/lock")
            {
                // Same message Windows sends when the idle timer runs out.
                SendMessage(GetDesktopWindow(), WM_SYSCOMMAND, SC_SCREENSAVE, IntPtr.Zero);
                return 0;
            }

            if (mode == "/render")
            {
                // Headless test picture: /render <file.png> [scene 0-7] [seconds]. No window is created.
                if (args.Length < 2) return 1;
                int scene = 0, secs = 6;
                if (args.Length > 2) int.TryParse(args[2], out scene);
                if (args.Length > 3) int.TryParse(args[3], out secs);
                SetProcessDPIAware();
                System.Drawing.Rectangle area = Screen.PrimaryScreen.Bounds;
                SaverForm pic = new SaverForm(area, true, null, 0, scene, theme);
                pic.RenderPicture(args[1], Math.Max(1, secs));
                return 0;
            }

            bool test = mode == "/t";
            if (!(test || mode.StartsWith("/s") || mode.StartsWith("-s"))) return 0;

            LockOnExit = !test && LockEnabled();
            SetProcessDPIAware(); // real pixels on scaled displays, so the rain is sharp
            // A screensaver must never leave an error dialog on screen or leave the desktop open:
            // log it, lock Windows (for a real run) and quit.
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate (object s, ThreadExceptionEventArgs e) { Fail(e.Exception); };
            AppDomain.CurrentDomain.UnhandledException += delegate (object s, UnhandledExceptionEventArgs e) { Fail(e.ExceptionObject as Exception); };
            bool created;
            using (Mutex single = new Mutex(true, "LockSaverInstance_" + theme.Name.Replace(" ", ""), out created))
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
                for (int i = 0; i < screens.Count; i++) new SaverForm(screens[i].Bounds, test, shot, i, forced, theme).Show();
                Application.Run();
            }
            return 0;
        }
    }
}
