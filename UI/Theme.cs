using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MinishMaker.UI
{
    /// <summary>
    /// The dark and the light look. Windows are written with the usual system colors; Apply swaps those for the look's own,
    /// also in controls that are added later. Colors that mean something, such as those of the marks, stay as they are.
    /// </summary>
    static class Theme
    {
        class Palette { public Color Panel, Field, Line, Ink, Dim, Hover, On, OnInk; }

        static readonly Palette DarkLook = new Palette
        {
            Panel = Color.FromArgb(37, 39, 44), Field = Color.FromArgb(27, 28, 32), Line = Color.FromArgb(66, 70, 80), Ink = Color.FromArgb(236, 238, 242),
            Dim = Color.FromArgb(169, 174, 186), Hover = Color.FromArgb(54, 57, 66), On = Color.FromArgb(165, 220, 124), OnInk = Color.FromArgb(22, 33, 13)
        };
        static readonly Palette LightLook = new Palette
        {
            Panel = Color.FromArgb(247, 248, 249), Field = Color.FromArgb(254, 254, 254), Line = Color.FromArgb(200, 205, 212), Ink = Color.FromArgb(29, 32, 38),
            Dim = Color.FromArgb(86, 92, 104), Hover = Color.FromArgb(230, 233, 237), On = Color.FromArgb(47, 107, 31), OnInk = Color.FromArgb(255, 255, 254)
        };
        static Palette now = DarkLook;

        public static bool Dark { get { return now == DarkLook; } }
        public static Color Panel { get { return now.Panel; } }
        public static Color Field { get { return now.Field; } }
        public static Color Line { get { return now.Line; } }
        public static Color Ink { get { return now.Ink; } }
        public static Color Dim { get { return now.Dim; } }
        public static Color Hover { get { return now.Hover; } }
        public static Color On { get { return now.On; } }
        public static Color OnInk { get { return now.OnInk; } }

        static readonly bool Windows = Environment.OSVersion.Platform == PlatformID.Win32NT;
        public static readonly Font Plain = MakeFont(9, FontStyle.Regular), Bold = MakeFont(9, FontStyle.Bold), Title = MakeFont(12, FontStyle.Bold);

        static Font MakeFont(float size, FontStyle style)
        {
            return new Font(Windows ? "Segoe UI" : FontFamily.GenericSansSerif.Name, Windows ? size : size - 1, style);
        }

        // ---- settings

        static string FilePath { get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "look.txt"); } }
        static readonly Dictionary<string, string> settings = new Dictionary<string, string>();

        public static string Setting(string key)
        {
            string value;
            return settings.TryGetValue(key, out value) ? value : "";
        }

        public static void Keep(string key, string value)
        {
            settings[key] = value;
            try { File.WriteAllLines(FilePath, settings.Select(s => s.Key + "=" + s.Value)); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        /// <summary>Reads the look that was picked last time. Call it once, before the first window.</summary>
        public static void Start()
        {
            try
            {
                if (File.Exists(FilePath))
                    foreach (var line in File.ReadAllLines(FilePath).Where(l => l.Contains("="))) settings[line.Split('=')[0]] = line.Substring(line.IndexOf('=') + 1);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            now = Setting("look") == "light" ? LightLook : DarkLook;
            ToolStripManager.Renderer = new Strips();
            // Small windows, such as questions, get the look when they appear.
            Application.Idle += (s, e) => { foreach (Form f in Application.OpenForms) Apply(f); };
        }

        public static void Pick(bool dark)
        {
            if (dark == Dark) return;
            now = dark ? DarkLook : LightLook;
            Keep("look", dark ? "dark" : "light");
            foreach (var f in Application.OpenForms.Cast<Form>().ToList())
            {
                Paint(f);
                f.Invalidate(true);
            }
        }

        // ---- controls

        static readonly ConditionalWeakTable<Control, object> seen = new ConditionalWeakTable<Control, object>();

        /// <summary>Gives a control and everything in it the look. Doing it twice does no harm.</summary>
        public static void Apply(Control c)
        {
            object done;
            if (seen.TryGetValue(c, out done)) return;
            Paint(c);
        }

        static void Paint(Control c)
        {
            object done;
            if (!seen.TryGetValue(c, out done))
            {
                seen.Add(c, "");
                c.ControlAdded += (s, e) => Apply(e.Control);
                if (Windows) c.HandleCreated += (s, e) => Native((Control)s);
            }
            if (!(c is PictureBox)) One(c);
            if (Windows && c.IsHandleCreated) Native(c);
            foreach (Control k in c.Controls) Paint(k);
            if (c.ContextMenuStrip != null) { c.ContextMenuStrip.ForeColor = Ink; Menus.KeepInside(c.ContextMenuStrip); }
        }

        static void One(Control c)
        {
            var strip = c as ToolStrip;
            if (strip != null)
            {
                strip.RenderMode = ToolStripRenderMode.ManagerRenderMode;
                Menus.KeepInside(strip);
                strip.BackColor = Panel;
                strip.ForeColor = Ink;
                if (!strip.Font.Equals(Plain)) strip.Font = Plain;
                foreach (var host in strip.Items.OfType<ToolStripControlHost>()) { host.BackColor = Field; host.ForeColor = Ink; }
                return;
            }
            Color back = Swap(c.BackColor), ink = Swap(c.ForeColor);
            if (back != c.BackColor || c is Form) c.BackColor = back;
            if (ink != c.ForeColor || c is Form) c.ForeColor = ink;
            var button = c as Button;
            if (button != null)
            {
                button.UseVisualStyleBackColor = false;
                button.FlatStyle = FlatStyle.Flat;
                button.BackColor = Panel;
                button.FlatAppearance.BorderColor = Line;
                button.FlatAppearance.MouseOverBackColor = button.FlatAppearance.MouseDownBackColor = Hover;
            }
            else if (c is CheckBox || c is RadioButton) ((ButtonBase)c).UseVisualStyleBackColor = false;
            else if (c is TabPage) ((TabPage)c).UseVisualStyleBackColor = false;
            else if (c is TextBox) { if (((TextBox)c).BorderStyle == BorderStyle.Fixed3D) ((TextBox)c).BorderStyle = BorderStyle.FixedSingle; }
            else if (c is UpDownBase) { if (((UpDownBase)c).BorderStyle == BorderStyle.Fixed3D) ((UpDownBase)c).BorderStyle = BorderStyle.FixedSingle; }
            else if (c is ComboBox) ((ComboBox)c).FlatStyle = FlatStyle.Flat;
            else if (c is ListBox) { if (((ListBox)c).BorderStyle == BorderStyle.Fixed3D) ((ListBox)c).BorderStyle = BorderStyle.FixedSingle; } // setting it again resets its height on mono
            else if (c is TreeView)
            {
                ((TreeView)c).BorderStyle = BorderStyle.None;
                ((TreeView)c).LineColor = Dim;
            }
        }

        /// <summary>The look's color for a system color, or for the same color of the other look.</summary>
        static Color Swap(Color c)
        {
            if (c.IsSystemColor)
            {
                switch (c.ToKnownColor())
                {
                    case KnownColor.Window: return Field;
                    case KnownColor.ControlDark: case KnownColor.ControlLight: case KnownColor.ActiveBorder: return Hover;
                    case KnownColor.ControlText: case KnownColor.WindowText: case KnownColor.MenuText: return Ink;
                    case KnownColor.GrayText: return Dim;
                    case KnownColor.Control: case KnownColor.Menu: case KnownColor.MenuBar: return Panel;
                }
                return c;
            }
            foreach (var p in new[] { DarkLook, LightLook })
            {
                if (c.ToArgb() == p.Panel.ToArgb()) return Panel;
                if (c.ToArgb() == p.Field.ToArgb()) return Field;
                if (c.ToArgb() == p.Hover.ToArgb()) return Hover;
                if (c.ToArgb() == p.Ink.ToArgb()) return Ink;
                if (c.ToArgb() == p.Dim.ToArgb()) return Dim;
            }
            return c;
        }

        // ---- the parts that Windows draws: title bars, scroll bars and arrows of lists

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr window, string name, string ids);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window, int what, ref int value, int size);

        static void Native(Control c)
        {
            try
            {
                var form = c as Form;
                if (form != null && form.TopLevel)
                {
                    int dark = Dark ? 1 : 0;
                    if (DwmSetWindowAttribute(c.Handle, 20, ref dark, 4) != 0) DwmSetWindowAttribute(c.Handle, 19, ref dark, 4); // 19 on older Windows 10
                }
                else if (c is ComboBox) SetWindowTheme(c.Handle, Dark ? "DarkMode_CFD" : "Explorer", null);
                else if (c is TreeView || c is ListBox || c is TextBox || c is ScrollableControl || c is ScrollBar)
                    SetWindowTheme(c.Handle, Dark ? "DarkMode_Explorer" : "Explorer", null);
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
        }

        // ---- menus and toolbars

        public static GraphicsPath Round(RectangleF r, float radius)
        {
            float d = radius * 2;
            var p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        class Strips : ToolStripRenderer
        {
            static bool IsOn(ToolStripItem i) { var b = i as ToolStripButton; return b != null && b.Checked; }

            static void Fill(Graphics g, ToolStripItem i, Color c, int inset = 1)
            {
                var was = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var path = Round(new RectangleF(inset, inset, i.Width - inset * 2 - 1, i.Height - inset * 2 - 1), 4))
                using (var brush = new SolidBrush(c)) g.FillPath(brush, path);
                g.SmoothingMode = was;
            }

            protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
            {
                using (var b = new SolidBrush(Panel)) e.Graphics.FillRectangle(b, e.AffectedBounds);
            }

            protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
            {
                var s = e.ToolStrip;
                using (var pen = new Pen(Line))
                {
                    if (s is ToolStripDropDown) e.Graphics.DrawRectangle(pen, 0, 0, s.Width - 1, s.Height - 1);
                    else if (s is MenuStrip) return;
                    else if (s is StatusStrip) e.Graphics.DrawLine(pen, 0, 0, s.Width, 0);
                    else if (s.Dock == DockStyle.Left) e.Graphics.DrawLine(pen, s.Width - 1, 0, s.Width - 1, s.Height);
                    else e.Graphics.DrawLine(pen, 0, s.Height - 1, s.Width, s.Height - 1);
                }
            }

            protected override void OnRenderImageMargin(ToolStripRenderEventArgs e) { }

            void Button(ToolStripItemRenderEventArgs e)
            {
                bool open = e.Item is ToolStripDropDownItem && e.Item.Pressed;
                if (IsOn(e.Item)) Fill(e.Graphics, e.Item, e.Item.Enabled ? On : Hover);
                else if (e.Item.Enabled && (e.Item.Selected || e.Item.Pressed || open)) Fill(e.Graphics, e.Item, Hover);
            }

            protected override void OnRenderButtonBackground(ToolStripItemRenderEventArgs e) { Button(e); }
            protected override void OnRenderSplitButtonBackground(ToolStripItemRenderEventArgs e)
            {
                Button(e);
                var b = (ToolStripSplitButton)e.Item;
                DrawArrow(new ToolStripArrowRenderEventArgs(e.Graphics, b, b.DropDownButtonBounds, Ink, ArrowDirection.Down));
            }
            protected override void OnRenderDropDownButtonBackground(ToolStripItemRenderEventArgs e) { Button(e); }
            protected override void OnRenderOverflowButtonBackground(ToolStripItemRenderEventArgs e)
            {
                Button(e);
                using (var b = new SolidBrush(Ink))
                {
                    int x = e.Item.Width / 2, y = e.Item.Height - 9;
                    e.Graphics.FillPolygon(b, new[] { new Point(x - 4, y), new Point(x + 4, y), new Point(x, y + 4) });
                }
            }

            protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
            {
                if (e.Item.Enabled && (e.Item.Selected || e.Item.Pressed)) Fill(e.Graphics, e.Item, Hover);
            }

            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            {
                e.TextColor = !e.Item.Enabled ? Color.FromArgb((Dim.R + Panel.R) / 2, (Dim.G + Panel.G) / 2, (Dim.B + Panel.B) / 2) : IsOn(e.Item) ? OnInk : Ink;
                var flags = e.TextFormat;
                if (e.Item.Enabled) { base.OnRenderItemText(e); return; }
                // The usual way to draw a disabled text has a white shadow, which is hard to read on a dark ground.
                TextRenderer.DrawText(e.Graphics, e.Text, e.TextFont, e.TextRectangle, e.TextColor, flags);
            }

            protected override void OnRenderItemImage(ToolStripItemImageRenderEventArgs e)
            {
                var icon = e.Item.Tag as string;
                if (icon == null || !Icons.Has(icon)) { base.OnRenderItemImage(e); return; }
                Icons.Draw(e.Graphics, icon, e.ImageRectangle, !e.Item.Enabled ? Dim : IsOn(e.Item) ? OnInk : Ink);
            }

            protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
            {
                e.ArrowColor = e.Item != null && !e.Item.Enabled ? Dim : Ink;
                base.OnRenderArrow(e);
            }

            protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
            {
                var r = e.ImageRectangle;
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (var pen = new Pen(On, 2))
                    e.Graphics.DrawLines(pen, new[] { new PointF(r.X + r.Width * .2f, r.Y + r.Height * .55f), new PointF(r.X + r.Width * .42f, r.Y + r.Height * .76f), new PointF(r.X + r.Width * .82f, r.Y + r.Height * .26f) });
                e.Graphics.SmoothingMode = SmoothingMode.Default;
            }

            protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
            {
                using (var pen = new Pen(Line))
                    if (e.Vertical) e.Graphics.DrawLine(pen, e.Item.Width / 2, 5, e.Item.Width / 2, e.Item.Height - 6);
                    else e.Graphics.DrawLine(pen, 6, e.Item.Height / 2, e.Item.Width - 6, e.Item.Height / 2);
            }

            protected override void OnRenderStatusStripSizingGrip(ToolStripRenderEventArgs e) { }
        }
    }

    /// <summary>Line icons, drawn on a field of 20 by 20 in whatever color the button's text has.</summary>
    static class Icons
    {
        // Points with spaces between lines, "o" for a circle: x,y,radius.
        static readonly Dictionary<string, string> All = new Dictionary<string, string>
        {
            { "brush", "12,3 17,8 9,16 4,16 4,11 12,3|10,5 15,10|3,18 17,18" },
            { "auto", "3,3 9,3 9,9 3,9 3,3|11,11 17,11 17,17 11,17 11,11|12,6 14,6 14,8|6,12 6,14 8,14" },
            { "bucket", "8,3 16,11 10,17 2,9 8,3|3,10 15,10|o17,16,1.5" },
            { "select", "3,6 3,3 6,3|9,3 11,3|14,3 17,3 17,6|17,9 17,11|17,14 17,17 14,17|11,17 9,17|6,17 3,17 3,14|3,11 3,9" },
            { "eraser", "7,16 3,12 11,4 17,10 11,16 7,16|7,8 13,14|3,18 17,18" },
            { "stamp", "8.5,8.5 8.5,12 4,12 4,15 16,15 16,12 11.5,12 11.5,8.5|o10,5.5,3|4,18 16,18" },
            { "climb", "6,2 6,18|14,2 14,18|6,5 14,5|6,10 14,10|6,15 14,15" },
            { "place", "10,18 5,11 4,8 5,4.5 8,2.3 12,2.3 15,4.5 16,8 15,11 10,18|10,5.5 10,10.5|7.5,8 12.5,8" },
            { "move", "10,2 10,18|2,10 18,10|8,4 10,2 12,4|8,16 10,18 12,16|4,8 2,10 4,12|16,8 18,10 16,12" },
            { "lasso", "6,12 3.5,10.5 2.5,8 3.5,5 7,3.3 11,3 15,4 17.5,7 16.5,10 13,12.3 9,12.8 6,12 5,15 6.5,18" },
            { "rough", "2,14 5,8 8,9 10,12 13,10 17,4|3,18 17,18" },
            { "undo", "7,4 3,8 7,12|3,8 12,8 15.5,9.5 17,13 15.5,16 12,17 8,17" },
            { "redo", "13,4 17,8 13,12|17,8 8,8 4.5,9.5 3,13 4.5,16 8,17 12,17" },
            { "show", "1.5,10 5,6 10,4.5 15,6 18.5,10 15,14 10,15.5 5,14 1.5,10|o10,10,2.6" },
            { "original", "10,6 10,10.5 13,12.5|3,3 3,7 7,7|3.5,7 5.5,4.5 8.5,3.2 12,3.2 15,5 17,8 17,12 15,15 12,17 8.5,17 5.5,15.5 3.5,13" },
            { "play", "5,3 16,10 5,17 5,3" },
            { "pack", "3,6 10,2.5 17,6 17,14 10,17.5 3,14 3,6 10,9.5 17,6|10,9.5 10,17.5" },
        };

        public static bool Has(string name) { return All.ContainsKey(name); }

        public static void Draw(Graphics g, string name, Rectangle r, Color color)
        {
            var was = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float k = r.Width / 20f;
            Func<string, float> n = t => float.Parse(t, System.Globalization.CultureInfo.InvariantCulture) * k;
            using (var pen = new Pen(color, 1.6f * k) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
                foreach (var part in All[name].Split('|'))
                    if (part[0] == 'o')
                    {
                        var o = part.Substring(1).Split(',').Select(n).ToArray();
                        g.DrawEllipse(pen, r.X + o[0] - o[2], r.Y + o[1] - o[2], o[2] * 2, o[2] * 2);
                    }
                    else g.DrawLines(pen, part.Split(' ').Select(p => p.Split(',').Select(n).ToArray()).Select(p => new PointF(r.X + p[0], r.Y + p[1])).ToArray());
            g.SmoothingMode = was;
        }

        static readonly Bitmap space = new Bitmap(20, 20);

        /// <summary>Puts an icon on a button of a toolbar.</summary>
        public static T On<T>(T item, string name) where T : ToolStripItem
        {
            item.Tag = name;
            item.Image = space; // only holds the place, see Theme
            item.ImageScaling = ToolStripItemImageScaling.None;
            item.DisplayStyle = ToolStripItemDisplayStyle.ImageAndText;
            return item;
        }
    }

    /// <summary>Tabs in the look's colors. With HideTabs only the open page shows, and something else switches between them.</summary>
    class FlatTabs : TabControl
    {
        const int Header = 30;
        public bool HideTabs;

        public FlatTabs()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            ItemSize = new Size(92, Header - 4);
            SizeMode = TabSizeMode.Fixed;
        }

        public override Rectangle DisplayRectangle
        {
            get { int top = HideTabs ? 0 : Header; return new Rectangle(0, top, Width, Math.Max(0, Height - top)); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Theme.Panel);
            if (HideTabs) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            for (int i = 0; i < TabCount; i++)
            {
                var r = GetTabRect(i);
                bool on = i == SelectedIndex;
                if (on)
                    using (var path = Theme.Round(new RectangleF(r.X + 1, r.Y + 1, r.Width - 3, r.Height - 3), 4))
                    using (var b = new SolidBrush(Theme.On)) e.Graphics.FillPath(b, path);
                TextRenderer.DrawText(e.Graphics, TabPages[i].Text, Theme.Plain, r, on ? Theme.OnInk : Theme.Ink, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
        }
    }
}
