// Updates the real program while it runs, with a stand-in for GitHub's release pages. No ROM needed. Works on Windows and mono.
// Run from the folder of the build to update:  UpdateTest.exe <folder with latest.txt and MinishMaker-World.zip>
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using MinishMaker.Core;
using MinishMaker.UI;

static class UpdateTest
{
    const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static;
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string type, string title);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr window, uint message, IntPtr w, IntPtr l);

    [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr window);

    [STAThread]
    static int Main(string[] args)
    {
        string dist = Path.GetFullPath(args[0]), here = AppDomain.CurrentDomain.BaseDirectory;
        var newest = File.ReadAllLines(Path.Combine(dist, "MinishMaker-World", "version.txt"))[0];
        File.WriteAllText(Path.Combine(here, "version.txt"), "202001010000");
        File.WriteAllText(Path.Combine(here, "tile-panel.txt"), "0|0|328|175|0|0|0|0");

        var port = 8700 + Process.GetCurrentProcess().Id % 1000;
        var site = "http://127.0.0.1:" + port + "/";
        var server = new HttpListener();
        server.Prefixes.Add(site);
        server.Start();
        new Thread(() =>
        {
            while (true)
            {
                HttpListenerContext c;
                try { c = server.GetContext(); } catch (Exception) { return; }
                var bytes = File.ReadAllBytes(Path.Combine(dist, c.Request.Url.AbsolutePath.Split('/').Last()));
                c.Response.ContentLength64 = bytes.Length;
                c.Response.OutputStream.Write(bytes, 0, bytes.Length);
                c.Response.Close();
            }
        }) { IsBackground = true }.Start();
        typeof(Updater).GetField("site", Any).SetValue(null, site);

        // Say OK to "Update to the build of ...?"
        if (Environment.OSVersion.Platform == PlatformID.Win32NT)
            new Thread(() =>
            {
                for (int i = 0; i < 120; i++, Thread.Sleep(250))
                {
                    var box = FindWindow("#32770", "Update app");
                    if (box != IntPtr.Zero) PostMessage(box, 0x111, (IntPtr)1, IntPtr.Zero);
                }
            }) { IsBackground = true }.Start();

        // Windows refuses the program's first step if this thread already has a timer, so it is made once the program runs.
        System.Windows.Forms.Timer click = null;
        EventHandler press = (s, e) =>
        {
            click.Stop();
            var main = Application.OpenForms.Cast<Form>().First(f => f is MainWindow);
            main.Bounds = new System.Drawing.Rectangle(40, 30, 800, 520);
            main.WindowState = FormWindowState.Maximized;
            typeof(MainWindow).GetMethod("UpdateApp", Any).Invoke(main, null);
        };
        EventHandler idle = null;
        idle = (s, e) =>
        {
            Application.Idle -= idle;
            click = new System.Windows.Forms.Timer { Interval = 1500 };
            click.Tick += press;
            click.Start();
        };
        Application.Idle += idle;
        typeof(MainWindow).Assembly.GetType("MinishMaker.Program").GetMethod("Main", Any).Invoke(null, new object[] { new string[0] });

        // The new program is starting now. It must be a separate, living process, with the new files and yours in place.
        Thread.Sleep(6000);
        var ok = true;
        Action<string, bool> say = (what, good) => { ok &= good; Console.WriteLine((good ? "ok   " : "FAIL ") + what); };
        say("new build number", File.ReadAllText(Path.Combine(here, "version.txt")).Trim() == newest);
        say("your panel layout is kept", File.ReadAllText(Path.Combine(here, "tile-panel.txt")).StartsWith("0|0|328|175"));
        var places = Path.Combine(here, "window-places.txt");
        var place = File.Exists(places) ? File.ReadAllText(places).Trim() : "none";
        say("window place is written down: " + place, place == "main|40|30|800|520|1" || Environment.OSVersion.Platform != PlatformID.Win32NT);
        say("nothing half-unpacked is left", !Directory.Exists(Path.Combine(here, "update-new")));
        if (Environment.OSVersion.Platform == PlatformID.Win32NT)
        {
            var again = Process.GetProcessesByName("MinishMaker");
            say("it opened again", again.Length == 1);
            // A busy computer can take longer than the wait above to show the window.
            for (int i = 0; i < 60 && again.Any(p => { p.Refresh(); return !p.HasExited && (p.MainWindowHandle == IntPtr.Zero || !IsZoomed(p.MainWindowHandle)); }); i++) Thread.Sleep(500);
            foreach (var p in again) { say("with a window: " + p.MainWindowTitle, p.MainWindowHandle != IntPtr.Zero); say("maximized again", IsZoomed(p.MainWindowHandle)); p.Kill(); }
        }
        var crash = Path.Combine(here, "crash-report.txt");
        say("no crash report", !File.Exists(crash));
        if (File.Exists(crash)) Console.WriteLine(File.ReadAllText(crash));
        return ok ? 0 : 1;
    }
}
