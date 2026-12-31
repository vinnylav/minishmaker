using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace MinishMaker.Core
{
    /// <summary>Remembers where each window was, how big, and if it was maximized, in window-places.txt next to MinishMaker.exe.</summary>
    public static class WindowPlaces
    {
        struct Place
        {
            public Rectangle Bounds;
            public bool Maximized;
        }

        static string FilePath { get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "window-places.txt"); } }
        static readonly Dictionary<Form, string> open = new Dictionary<Form, string>();
        static Dictionary<string, Place> places;

        /// <summary>Puts a window where it was last time, and keeps track of it from now on. Call it before the window is shown.</summary>
        public static void Remember(Form window, string name)
        {
            UI.Theme.Apply(window);
            if (places == null) places = Read();
            Place p;
            if (places.TryGetValue(name, out p))
            {
                bool sizable = window.FormBorderStyle == FormBorderStyle.Sizable || window.FormBorderStyle == FormBorderStyle.SizableToolWindow;
                window.StartPosition = FormStartPosition.Manual;
                window.Bounds = OnScreen(new Rectangle(p.Bounds.Location, sizable ? p.Bounds.Size : window.Size));
                if (p.Maximized && sizable && window.MaximizeBox) window.WindowState = FormWindowState.Maximized;
            }
            open[window] = name;
            window.FormClosed += (s, e) => { Save(); open.Remove(window); };
        }

        /// <summary>Stops keeping track of a window, which has become a part of another one.</summary>
        public static void Forget(Form window)
        {
            if (!open.ContainsKey(window)) return;
            Save();
            open.Remove(window);
        }

        /// <summary>Writes down every open window. The main window calls it on closing, because the others then just disappear.</summary>
        public static void Save()
        {
            foreach (var w in open.Where(o => !o.Key.IsDisposed && o.Key.IsHandleCreated))
                places[w.Value] = new Place
                {
                    Bounds = w.Key.WindowState == FormWindowState.Normal ? w.Key.Bounds : w.Key.RestoreBounds,
                    Maximized = w.Key.WindowState == FormWindowState.Maximized
                };
            try
            {
                File.WriteAllLines(FilePath, places.Select(p => string.Join("|", p.Key, p.Value.Bounds.X, p.Value.Bounds.Y,
                    p.Value.Bounds.Width, p.Value.Bounds.Height, p.Value.Maximized ? 1 : 0)));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        static Dictionary<string, Place> Read()
        {
            var found = new Dictionary<string, Place>();
            try
            {
                if (!File.Exists(FilePath)) return found;
                foreach (var line in File.ReadAllLines(FilePath))
                {
                    var v = line.Split('|');
                    var n = new int[5];
                    if (v.Length != 6 || !Enumerable.Range(0, 5).All(i => int.TryParse(v[i + 1], out n[i])) || n[2] < 50 || n[3] < 30) continue;
                    found[v[0]] = new Place { Bounds = new Rectangle(n[0], n[1], n[2], n[3]), Maximized = n[4] == 1 };
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return found;
        }

        /// <summary>Brings a window back into view, for example after a second screen was unplugged.</summary>
        public static Rectangle OnScreen(Rectangle r)
        {
            if (Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(new Rectangle(r.X + 20, r.Y, Math.Max(1, r.Width - 40), 24)))) return r;
            var area = Screen.PrimaryScreen.WorkingArea;
            return new Rectangle(area.X + 60, area.Y + 60, Math.Min(r.Width, area.Width - 80), Math.Min(r.Height, area.Height - 80));
        }
    }
}
