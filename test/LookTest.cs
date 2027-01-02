// Opens every window without a ROM, takes pictures of them, and moves the World board between its tab and a window of its own.
// Run from the folder of the build:  LookTest.exe <folder for the pictures>. Works on Windows and mono.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Windows.Forms;
using MinishMaker.Core;
using MinishMaker.UI;

static class LookTest
{
    const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static;
    static bool ok = true;
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool TerminateProcess(IntPtr process, uint code);
    static string shots;
    static MainWindow main;

    static void Say(string what, bool good) { ok &= good; Console.WriteLine((good ? "ok   " : "FAIL ") + what); }
    static object Get(object o, string name) { return o.GetType().GetField(name, Any).GetValue(o); }
    static object Call(object o, string name, params object[] a) { return o.GetType().GetMethods(Any).First(m => m.Name == name && m.GetParameters().Length == a.Length).Invoke(o, a); }
    static void Pump() { for (int i = 0; i < 12; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(15); } }

    static IEnumerable<Control> All(Control c) { return new[] { c }.Concat(c.Controls.Cast<Control>().Where(k => k.Visible).SelectMany(All)); }

    /// <summary>Aseprite from Steam, on another drive. The settings of Windows are only changed on GitHub.</summary>
    static void FindsAseprite()
    {
        var aseprite = typeof(MainWindow).Assembly.GetType("MinishMaker.UI.Aseprite");
        Func<string> find = () => (string)aseprite.GetMethod("Find", Any).Invoke(null, null);
        Console.WriteLine("  Aseprite here: " + (find() ?? "none"));
        var folder = Path.Combine(Path.GetTempPath(), "steam-" + Guid.NewGuid().ToString("N"));
        var games = Path.Combine(folder, "other drive");
        var exe = Path.Combine(games, "steamapps", "common", "Aseprite", "Aseprite.exe");
        Directory.CreateDirectory(Path.Combine(folder, "steamapps"));
        Directory.CreateDirectory(Path.GetDirectoryName(exe));
        File.WriteAllText(exe, "");
        File.WriteAllText(Path.Combine(folder, "steamapps", "libraryfolders.vdf"), "\"libraryfolders\"\n{\n\t\"1\"\n\t{\n\t\t\"path\"\t\t\"" + games.Replace(@"\", @"\\") + "\"\n\t\t\"label\"\t\t\"\"\n\t}\n}\n");
        Say("Aseprite is found in another of Steam's folders", ((IEnumerable<string>)aseprite.GetMethod("InSteam", Any).Invoke(null, new object[] { folder })).Any(f => File.Exists(f)));
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true")
        {
            Microsoft.Win32.Registry.SetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", folder.Replace('\\', '/'));
            Say("and through the settings of Windows: " + find(), find() != null);
        }
        Directory.Delete(folder, true);
    }

    /// <summary>An Aseprite file, written and read again.</summary>
    static void KeepsLayers()
    {
        using (var b = new Bitmap(24, 16))
        {
            b.SetPixel(3, 2, Color.FromArgb(200, 40, 8));
            b.SetPixel(23, 15, Color.White);
            var file = MinishMaker.Core.AseFile.Write(b, new[] { Color.Red, Color.White }, "Test");
            var back = MinishMaker.Core.AseFile.Read(file);
            bool same = back.Layers == 1 && !back.Special && back.Picture.Size == b.Size;
            for (int y = 0; same && y < 16; y++) for (int x = 0; x < 24; x++) same &= back.Picture.GetPixel(x, y).ToArgb() == b.GetPixel(x, y).ToArgb();
            Say("an Aseprite file is read as it was written", same);
        }
    }

    /// <summary>Everything that shows has room for its words.</summary>
    static void Fits(string name)
    {
        var cut = new List<string>();
        foreach (var form in Application.OpenForms.Cast<Form>().Where(f => f.Visible && f.TopLevel).ToList())
            foreach (var c in All(form))
            {
                var strip = c as ToolStrip;
                if (strip != null)
                    foreach (var i in strip.Items.Cast<ToolStripItem>().Where(i => i.Available && i.Text != "" && i.DisplayStyle != ToolStripItemDisplayStyle.Image)) // the original icons have no words
                    {
                        if (i.IsOnOverflow) cut.Add(i.Text + " does not fit on its bar");
                        else if (TextRenderer.MeasureText(i.Text, i.Font).Width - 6 > i.Width) cut.Add(i.Text + " is wider than its button");
                        else if (i.Placement == ToolStripItemPlacement.None) cut.Add(i.Text + " is left out");
                    }
                else if ((c is CheckBox || c is Button) && c.PreferredSize.Width - 8 > c.Width) cut.Add(c.Text + " is cut off");
            }
        Say(name + ": everything fits" + (cut.Count == 0 ? "" : ", except " + string.Join("; ", cut)), cut.Count == 0);
    }

    /// <summary>The stamp editor, as far as it goes without a ROM: its window and all of its tools.</summary>
    static void StampEditor(MainWindow main)
    {
        var type = typeof(MainWindow).GetNestedType("StampWindow", BindingFlags.NonPublic);
        using (var editor = (Form)Activator.CreateInstance(type, main))
        {
            editor.StartPosition = FormStartPosition.Manual;
            editor.Location = new Point(150, 100);
            editor.Show(main);
            editor.Size = editor.MinimumSize; // the tightest that it gets
            foreach (var tool in Enum.GetValues(type.GetNestedType("Tool", BindingFlags.NonPublic)))
            {
                type.GetMethod("PickTool", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(editor, new[] { tool });
                Shot("7b-stamp-editor-" + tool.ToString().ToLower());
            }
            editor.Close();
        }
    }

    static void Shot(string name)
    {
        Pump();
        Fits(name);
        try
        {
            var all = Screen.PrimaryScreen.Bounds;
            using (var b = new Bitmap(all.Width, all.Height))
            {
                using (var g = Graphics.FromImage(b)) g.CopyFromScreen(all.Location, Point.Empty, all.Size);
                b.Save(Path.Combine(shots, name + ".png"));
            }
        }
        catch (Exception e) { Console.WriteLine("no picture of " + name + ": " + e.Message); }
    }

    [STAThread]
    static int Main(string[] args)
    {
        AppDomain.CurrentDomain.UnhandledException += (s, e) => { Console.WriteLine("while closing: " + e.ExceptionObject); Console.Out.Flush(); };
        try { Run(args); }
        catch (Exception e) { Say(e.ToString(), false); }
        // Closing is checked like the rest: a window that throws when it goes shows here, with its words.
        try
        {
            if (File.Exists("VERSION")) Say("the title has the release number: " + main.Text, main.Text.EndsWith(" " + File.ReadAllText("VERSION").Trim()));
            foreach (var f in Application.OpenForms.Cast<Form>().ToList()) f.Dispose();
            Pump();
            Say("every window closes", true);
        }
        catch (Exception e) { Say("closing the windows: " + e, false); }
        Console.WriteLine(ok ? "All good." : "Something failed.");
        Console.Out.Flush();
        // The checks decide how this ends. On GitHub the run sometimes ended with code 1 right after "All good.",
        // while the program was taken down, so on Windows it ends itself with the code that the checks gave.
        if (Environment.OSVersion.Platform == PlatformID.Win32NT) TerminateProcess(System.Diagnostics.Process.GetCurrentProcess().Handle, ok ? 0u : 1u);
        Environment.Exit(ok ? 0 : 1);
        return 0;
    }

    /// <summary>What the Play button does around the game itself, which needs the ROM: it finds a program, writes the file, opens it and closes it again.</summary>
    static void Play()
    {
        var found = typeof(MainWindow).GetMethod("Emulator", Any).Invoke(null, null);
        Console.WriteLine("emulator here: " + (found ?? "none"));
        var asm = typeof(MainWindow).Assembly;
        Say("no game is in the program", !asm.GetManifestResourceNames().Any(n => n.EndsWith(".bps")) && !File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "play-base.bps")));
        try { asm.GetType("MinishMaker.Core.GamePack").GetMethod("Patch").Invoke(null, null); Say("Play says what is missing", false); }
        catch (TargetInvocationException e) { Say("Play says what is missing: " + e.InnerException.Message, e.InnerException is FileNotFoundException); }
        var made = Activator.CreateInstance(asm.GetType("MinishMaker.Core.WorldFile").GetNestedType("Made"));
        made.GetType().GetField("Game").SetValue(made, new byte[] { 1, 2, 3 });
        var path = (string)Call(main, "WriteGame", made, false);
        Say("one room has its own file: " + path, File.ReadAllBytes(path).Length == 3 && Path.GetFileName(path) == "Room.gba");
        Say("the whole game has another", Path.GetFileName((string)Call(main, "WriteGame", made, true)) == "Whole game.gba");
        var god = (ToolStripMenuItem)Get(main, "playGod");
        var button = (ToolStripItem)Get(main, "playButton");
        god.Checked = true;
        Say("the button says who plays: " + button.Text, button.Text == "Play as God");
        god.Checked = false;
        Say("and only while God is ticked", button.Text == "Play");
        bool windows = Environment.OSVersion.Platform == PlatformID.Win32NT;
        if (windows)
            using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                Say("a file that is still open is left alone", Path.GetFileName((string)Call(main, "WriteGame", made, false)) == "Room 2.gba");
        var program = windows ? Path.Combine(Environment.SystemDirectory, "notepad.exe") : "/usr/bin/tail";
        Call(main, "Open", program, path);
        var opened = (System.Diagnostics.Process)Get(main, "playing");
        int id = opened.Id;
        Call(main, "CloseLastGame");
        bool gone;
        try { gone = System.Diagnostics.Process.GetProcessById(id).HasExited; } catch (ArgumentException) { gone = true; }
        Say("the program from the last Play is closed", gone && Get(main, "playing") == null);
    }

    /// <summary>The menus at the right edge of the window open into it, and their submenus too.</summary>
    static void Menus()
    {
        var keep = typeof(MainWindow).Assembly.GetType("MinishMaker.UI.Menus");
        Func<Rectangle, int, bool, object> way = (button, width, onBar) => keep.GetMethod("Way", Any).Invoke(null, new object[] { button, width, new Rectangle(0, 0, 1000, 700), onBar });
        Say("a menu at the right edge opens to the left", way(new Rectangle(930, 40, 60, 24), 180, true).Equals(ToolStripDropDownDirection.BelowLeft));
        Say("a menu with room opens to the right", way(new Rectangle(300, 40, 60, 24), 180, true).Equals(ToolStripDropDownDirection.BelowRight));
        Say("a submenu at the right edge opens to the left", way(new Rectangle(810, 70, 180, 22), 150, false).Equals(ToolStripDropDownDirection.Left));
        Say("a submenu with room opens to the right", way(new Rectangle(300, 70, 180, 22), 150, false).Equals(ToolStripDropDownDirection.Right));
        Say("a menu with no room on the left stays as it is", way(new Rectangle(10, 40, 60, 24), 2000, true).Equals(ToolStripDropDownDirection.BelowRight));
        Func<Rectangle, Rectangle, bool, object> left = (menu, button, onBar) => keep.GetMethod("Left", Any).Invoke(null, new object[] { menu, button, new Rectangle(0, 0, 1000, 700), onBar });
        Say("an open menu past the edge is moved in", left(new Rectangle(930, 64, 180, 120), new Rectangle(930, 40, 60, 24), true).Equals(810) && left(new Rectangle(990, 70, 150, 90), new Rectangle(810, 70, 180, 22), false).Equals(660));
        Say("an open menu inside the window is left alone", left(new Rectangle(300, 64, 180, 120), new Rectangle(300, 40, 60, 24), true).Equals(300));

        var bar = (ToolStrip)Get(main, "pickerBar");
        var options = bar.Items.OfType<ToolStripDropDownButton>().FirstOrDefault(i => i.Text == "Options");
        if (options == null || !bar.Visible) { Say("the Options menu of the tiles is there", false); return; }
        var window = main.RectangleToScreen(main.ClientRectangle);
        options.ShowDropDown();
        Pump();
        var open = options.DropDown.Bounds;
        Say("Options is at the right edge of the window: " + bar.RectangleToScreen(options.Bounds) + " in " + window, bar.RectangleToScreen(options.Bounds).Left + open.Width > window.Right);
        Say("the Options menu stays in the window: " + open, options.DropDown.Visible && open.Left >= window.Left && open.Right <= window.Right);
        var views = options.DropDownItems.OfType<ToolStripMenuItem>().First(i => i.Text == "Views");
        views.ShowDropDown();
        Pump();
        var sub = views.DropDown.Bounds;
        Say("so does its Views menu: " + sub, views.DropDown.Visible && sub.Left >= window.Left && sub.Right <= window.Right);
        Shot("7d-options");
        views.HideDropDown();
        options.HideDropDown();
        Pump();
    }

    static void Run(string[] args)
    {
        shots = Path.GetFullPath(args[0]);
        Directory.CreateDirectory(shots);
        Application.EnableVisualStyles();
        main = new MainWindow();
        main.Show();
        main.Bounds = new Rectangle(0, 0, Math.Min(1400, Screen.PrimaryScreen.WorkingArea.Width), Math.Min(850, Screen.PrimaryScreen.WorkingArea.Height));
        Shot("1-dark");
        Call(main, "ToggleShow");
        ((ToolStripButton)Get(main, "sketchButton")).Checked = false;
        Shot("2-show");
        Call(main, "ToggleShow");

        // A stand-in for a project, just enough for an empty board.
        var project = (Project)FormatterServices.GetUninitializedObject(typeof(Project));
        foreach (var f in typeof(Project).GetFields(Any))
        {
            if (f.FieldType == typeof(string) && !f.IsLiteral && !f.IsInitOnly) f.SetValue(f.IsStatic ? null : project, shots);
            if (f.FieldType == typeof(bool) && f.Name.Contains("Loaded")) f.SetValue(project, true);
            if (f.FieldType == typeof(Project)) f.SetValue(null, project);
            if (f.Name.Contains("roomNames")) f.SetValue(project, new Dictionary<Tuple<int, int>, string>());
        }
        Call(main, "EnableEditor", true);
        Call(main, "Board");
        var world = (Form)Get(main, "worldWindow");
        var host = (Control)Get(main, "worldHost");
        Pump();
        Say("the board is made behind the drawing map", !world.TopLevel && !host.Visible && world.IsHandleCreated);
        Call(main, "OpenWorld");
        Pump();
        Say("World tab: " + world.Size + " in " + host.Size, host.Visible && world.Visible && world.Size == host.ClientSize);
        Shot("3-world");
        Call(main, "ToggleShow");
        Shot("4-world-show");
        Call(main, "ToggleShow");
        Call(world, "PickRough", 'R');
        Shot("5-rough");
        Call(world, "PickRough", '\0');
        Call(main, "PutWorld", true);
        Pump();
        Say("in a window of its own", world.TopLevel && world.Visible && !host.Visible && world.FormBorderStyle == FormBorderStyle.Sizable);
        Shot("6-own-window");
        Call(main, "PutWorld", false);
        Pump();
        Say("back as a tab", !world.TopLevel && world.Parent == host && world.Size == host.ClientSize);
        Call(main, "ShowWorld", false);
        bool asked = false;
        FormClosingEventHandler stay = (s, e) => { asked = true; e.Cancel = true; };
        world.FormClosing += stay;
        main.Close();
        Pump();
        Say("closing asks the hidden board first, and it can stop it", asked && main.Visible && Get(main, "worldWindow") == world);
        world.FormClosing -= stay;
        world.Close();
        Pump();
        Say("the board can close", Get(main, "worldWindow") == null);

        var tabs = (List<ToolStrip>)Get(main, "sideTabs");
        Say("seven tabs on the right", tabs.All(t => t.Items.Count == 7 && t.Items.Cast<ToolStripItem>().All(i => !i.IsOnOverflow)));
        Say("and none is cut off", tabs.Where(t => t.Visible).All(t => t.Items.Cast<ToolStripItem>().All(i => i.Bounds.Right <= t.Width && i.Bounds.Bottom <= t.Height)));
        FindsAseprite();
        KeepsLayers();
        ((Control)Get(main, "tilePanel")).Visible = false; // the Things tab, as when a room is open
        ((Control)Get(main, "detailPanel")).Visible = true;
        Call(main, "ShowThingList", true);
        Shot("7-things");
        ((Control)Get(main, "detailPanel")).Visible = false;
        ((Control)Get(main, "tilePanel")).Visible = true;
        ((ToolStripButton)Get(main, "stampButton")).PerformClick();
        Pump();
        Say("the stamps take the place of the tiles", ((Control)Get(main, "stampList")).Visible && !((Control)Get(main, "tileTabControl")).Visible);
        Shot("7b-stamps");
        ((ToolStripButton)Get(main, "readyStamps")).PerformClick();
        Shot("7b-stamps-game");
        StampEditor(main);
        ((ToolStripButton)Get(main, "drawTool")).PerformClick();
        ((ToolStripButton)Get(main, "selectButton")).PerformClick();
        Shot("7c-select");
        foreach (var tool in new[] { "autoButton", "bucketButton", "climbButton", "roughMapButton" })
        {
            ((ToolStripButton)Get(main, tool)).PerformClick();
            Shot("7e-" + tool);
            Say(tool + " says what it does", Get(Get(main, "hintBar"), "words").ToString() != "");
        }
        ((ToolStripButton)Get(main, "drawTool")).PerformClick();
        Menus();
        Call(main, "PickLook", false);
        Shot("8-light");
        Call(main, "PickLook", true);
        foreach (var name in new[] { "ChestEditor", "MetatileEditor", "AreaEditor", "WarpEditor", "ObjectPlacementEditor" })
        {
            try
            {
                Call(main, "Open" + name);
                var f = Application.OpenForms.Cast<Form>().Last();
                f.Location = new Point(200, 120);
                f.BringToFront();
                Shot("9-" + name);
                f.Close();
                Pump();
                Say(name + " opens", true);
            }
            catch (Exception e) { Say(name + ": " + e, false); }
        }
        Play();
        var crash = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "crash-report.txt");
        Say("no crash report", !File.Exists(crash));
        if (File.Exists(crash)) Console.WriteLine(File.ReadAllText(crash));
    }
}
