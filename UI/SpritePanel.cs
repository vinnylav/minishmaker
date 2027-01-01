using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using MinishMaker.Core;

namespace MinishMaker.UI
{
    /// <summary>
    /// The sprite editor: pick a sheet, click a picture on it and draw on it with the colors it has in the game. It is the Sprites tab, and again in the
    /// larger window. What is drawn goes straight into the world, so undo, saving, backups and Play take it along. See Core/Sprites.cs.
    /// </summary>
    class SpritePanel : Panel
    {
        enum Tool { Draw, Fill, Erase }

        /// <summary>A panel that is drawn by hand without flicker.</summary>
        class Screen : Panel
        {
            public Screen() { DoubleBuffered = true; ResizeRedraw = true; }
        }

        const int Edge = 6;
        readonly MainWindow main;
        readonly bool large;
        readonly Dictionary<Tool, ToolStripButton> tools = new Dictionary<Tool, ToolStripButton>();
        readonly ComboBox sheetBox = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top, MaxDropDownItems = 20 };
        readonly Screen sheetView = new Screen { AutoScroll = true }, canvas = new Screen { AutoScroll = true, Dock = DockStyle.Fill, Cursor = Cursors.Cross }, swatches = new Screen { Dock = DockStyle.Bottom };
        readonly Label title = new Label { Dock = DockStyle.Top, Height = 20, AutoEllipsis = true }, note = new Label { Dock = DockStyle.Bottom, Height = 34 };
        readonly ToolStripButton back;
        readonly ToolStripMenuItem savePicked;
        readonly ToolTip tips = new ToolTip();

        byte[] game;
        string problem = "";     // why there is nothing to draw on
        SpriteSheet sheet;
        Sprite sprite;
        Bitmap sheetPicture;
        Color[] colors = new Color[0];
        char[] dots = new char[0];
        Tool tool = Tool.Draw;
        int color = 1, zoom;     // zoom 0 fits the picture into the panel
        bool stroke, changed, filling;
        Point last;

        public SpritePanel(MainWindow main, bool large)
        {
            this.main = main;
            this.large = large;
            var top = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, Dock = DockStyle.Top };
            var file = new ToolStripDropDownButton("PNG") { DisplayStyle = ToolStripItemDisplayStyle.Text, ToolTipText = "For drawing in another program, such as Aseprite" };
            Action<string, string, Action> add = (text, tip, act) => file.DropDownItems.Add(new ToolStripMenuItem(text, null, (s, e) => Try(act)) { ToolTipText = tip });
            add("Save this sheet...", "All pictures of the sheet in one PNG, at their real size", () => SaveFile(false));
            add("Save the picked picture...", "Only the one that you are drawing on", () => SaveFile(true));
            savePicked = (ToolStripMenuItem)file.DropDownItems[1];
            file.DropDownItems.Add(new ToolStripSeparator());
            add("Open a PNG...", "A whole sheet, laid out as it is here, or one picture. Each pixel takes the nearest color that the game has for it.", OpenFile);
            top.Items.Add(file);
            if (!large) Button(top, "Larger", "Opens this in a window of its own, with more room to draw", main.OpenSpriteWindow).Alignment = ToolStripItemAlignment.Right;

            var bar = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, Dock = DockStyle.Top };
            tools[Tool.Draw] = Button(bar, "Draw", "Draws with the picked color. Right-click picks up the color under the mouse.", () => Pick(Tool.Draw));
            tools[Tool.Fill] = Button(bar, "Fill", "Fills everything of one color that touches", () => Pick(Tool.Fill));
            tools[Tool.Erase] = Button(bar, "Erase", "Makes pixels see-through", () => Pick(Tool.Erase));
            Button(bar, "Mirror", "Turns the picture around, left to right", Mirror);
            bar.Items.Add(new ToolStripSeparator());
            Button(bar, "-", "Smaller", () => Zoom(-1));
            Button(bar, "+", "Larger", () => Zoom(1));
            back = Button(bar, "Original", "Puts the original picture back", () => { if (sprite != null) Store(null); });
            back.Alignment = ToolStripItemAlignment.Right;

            var draw = new Panel { Dock = DockStyle.Fill };
            draw.Controls.Add(canvas);
            draw.Controls.Add(swatches);
            draw.Controls.Add(note);
            draw.Controls.Add(bar);
            draw.Controls.Add(title);
            sheetView.Dock = large ? DockStyle.Left : DockStyle.Top;
            sheetView.Size = new Size(430, 180);
            Controls.Add(draw);
            Controls.Add(new Splitter { Dock = sheetView.Dock, Height = 5, Width = 5, MinSize = 60, MinExtra = 220 });
            Controls.Add(sheetView);
            Controls.Add(sheetBox);
            Controls.Add(top);

            sheetBox.Items.AddRange(Sprites.Sheets.Select(s => (object)s.Name).ToArray());
            sheetBox.SelectedIndexChanged += (s, e) => { if (!filling && sheetBox.SelectedIndex >= 0) ShowSheet(Sprites.Sheets[sheetBox.SelectedIndex], null); };
            sheetView.Paint += (s, e) => Safe(() => PaintSheet(e.Graphics));
            sheetView.MouseDown += (s, e) => { var at = SpriteAt(e.Location); if (at != null) ShowSheet(sheet, at); };
            sheetView.MouseMove += (s, e) => { var at = SpriteAt(e.Location); var name = at == null ? "" : at.Name; if (tips.GetToolTip(sheetView) != name) tips.SetToolTip(sheetView, name); sheetView.Cursor = at == null ? Cursors.Default : Cursors.Hand; };
            sheetView.Resize += (s, e) => FitSheet();
            canvas.Paint += (s, e) => Safe(() => PaintCanvas(e.Graphics));
            canvas.MouseDown += (s, e) => Press(e.Button, DotAt(e.Location));
            canvas.MouseMove += (s, e) => { if (stroke && (e.Button & MouseButtons.Left) != 0) Line(DotAt(e.Location)); };
            canvas.MouseUp += (s, e) => Release();
            canvas.Resize += (s, e) => FitCanvas();
            swatches.Paint += (s, e) => Safe(() => PaintSwatches(e.Graphics));
            swatches.MouseDown += (s, e) => PickColor(e.Location);
            swatches.Resize += (s, e) => FitSwatches();
            Pick(Tool.Draw);
        }

        // ---- small helpers

        static ToolStripButton Button(ToolStrip bar, string text, string tip, Action act)
        {
            var b = new ToolStripButton(text) { DisplayStyle = ToolStripItemDisplayStyle.Text, ToolTipText = tip };
            b.Click += (s, e) => act();
            bar.Items.Add(b);
            return b;
        }

        static void Safe(Action draw)
        {
            try { draw(); }
            catch (Exception e) { CrashReport.Write(e); }
        }

        void Try(Action act)
        {
            try { act(); }
            catch (Exception e)
            {
                CrashReport.Write(e);
                MessageBox.Show(FindForm(), "That didn't work.\n\n" + e.Message, "Sprites", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        static int Value(char c) { return Convert.ToInt32(c.ToString(), 16); }
        static char Digit(int n) { return "0123456789ABCDEF"[n]; }

        void Pick(Tool t)
        {
            tool = t;
            foreach (var b in tools) b.Value.Checked = b.Key == t;
            swatches.Invalidate();
        }

        // ---- what is shown

        /// <summary>Shows what the world has now. The first time it reads the game.</summary>
        public void ShowNow()
        {
            if (stroke) return;
            if (game == null)
            {
                problem = "";
                if (Sprites.Sheets.Count == 0) problem = "The sprite sheets come with the game that Play starts from. Put play-base.bps and play-base.txt next to MinishMaker.exe.";
                else
                    try { game = WorldFile.Ready(File.ReadAllBytes(Path.Combine(Project.Instance.projectPath, "baserom.gba"))); }
                    catch (Exception e) { problem = e.Message; }
            }
            if (game == null || main.SpriteWorld == null) { note.Text = problem; foreach (var c in Controls.OfType<Control>()) c.Enabled = c != sheetBox; return; }
            ShowSheet(sheet ?? Sprites.Sheets[0], sprite);
        }

        /// <summary>Another project can have another game.</summary>
        public void Forget() { game = null; stroke = false; }

        public void ShowSheet(SpriteSheet s, Sprite pick)
        {
            var world = main.SpriteWorld;
            if (game == null || world == null) return;
            if (sheet != s) { sheet = s; zoom = 0; sheetView.AutoScrollPosition = Point.Empty; }
            pick = pick ?? s.Sprites[0];
            if (sprite != pick) { sprite = pick; zoom = 0; }
            if (sheetPicture != null) sheetPicture.Dispose();
            sheetPicture = null; // FitSheet draws it
            colors = Sprites.ColorsOf(sprite, world, game);
            color = Math.Min(color, colors.Length - 1);
            dots = Sprites.Pixels(sprite, world, game).ToCharArray();
            filling = true;
            sheetBox.SelectedIndex = Sprites.Sheets.IndexOf(sheet);
            filling = false;
            bool own = Sprites.Changed(sprite, world);
            title.Text = sprite.Name + " (" + sprite.W + " x " + sprite.H + ")" + (own ? ", changed" : "");
            note.Text = sheet.Note;
            back.Enabled = own;
            savePicked.Text = "Save \"" + sprite.Name + "\"...";
            FitSheet();
            FitCanvas();
            FitSwatches();
        }

        void FitSheet()
        {
            if (sheet == null) return;
            int s = SheetZoom;
            if (main.SpriteWorld != null && game != null && (sheetPicture == null || sheetPicture.Width != sheet.W * s))
            {
                if (sheetPicture != null) sheetPicture.Dispose();
                sheetPicture = Sprites.Picture(sheet, main.SpriteWorld, game, s);
            }
            sheetView.AutoScrollMinSize = new Size(sheet.W * s + 2 * Edge, sheet.H * s + 2 * Edge);
            sheetView.Invalidate();
        }

        /// <summary>Long strips scroll, and small sheets are shown larger.</summary>
        int SheetZoom { get { return Math.Max(2, Math.Min(large ? 4 : 3, (sheetView.Width - 2 * Edge - SystemInformation.VerticalScrollBarWidth) / sheet.W)); } }

        int Dot
        {
            get
            {
                if (zoom > 0) return zoom;
                int fits = Math.Min((canvas.Width - 2 * Edge) / sprite.W, (canvas.Height - 2 * Edge) / sprite.H);
                return Math.Max(4, Math.Min(32, fits));
            }
        }

        void Zoom(int way)
        {
            if (sprite == null) return;
            zoom = Math.Max(2, Math.Min(40, Dot + way * Math.Max(1, Dot / 4)));
            FitCanvas();
        }

        void FitCanvas()
        {
            if (sprite == null) return;
            canvas.AutoScrollMinSize = new Size(sprite.W * Dot + 2 * Edge, sprite.H * Dot + 2 * Edge);
            canvas.Invalidate();
        }

        void FitSwatches()
        {
            if (sprite == null) return;
            int high = Swatch * (colors.Length > 8 ? 2 : 1) + 8;
            if (swatches.Height != high) swatches.Height = high;
            swatches.Invalidate();
        }

        int Swatch { get { return Math.Max(16, Math.Min(30, (swatches.Width - 2 * Edge) / 8)); } }

        // ---- drawing

        Sprite SpriteAt(Point p)
        {
            if (sheet == null) return null;
            int s = SheetZoom;
            p -= new Size(Edge + sheetView.AutoScrollPosition.X, Edge + sheetView.AutoScrollPosition.Y);
            if (p.X < 0 || p.Y < 0) return null;
            return sheet.Sprites.FirstOrDefault(q => q.Place.Contains(p.X / s, p.Y / s));
        }

        Point DotAt(Point p)
        {
            if (sprite == null) return new Point(-1, -1);
            p -= new Size(Edge + canvas.AutoScrollPosition.X, Edge + canvas.AutoScrollPosition.Y);
            return new Point((int)Math.Floor(p.X / (double)Dot), (int)Math.Floor(p.Y / (double)Dot));
        }

        bool Inside(Point p) { return sprite != null && p.X >= 0 && p.Y >= 0 && p.X < sprite.W && p.Y < sprite.H; }

        void Press(MouseButtons button, Point p)
        {
            if (!Inside(p) || stroke) return;
            canvas.Focus();
            if (button == MouseButtons.Right)
            {
                int n = Value(dots[p.Y * sprite.W + p.X]);
                if (n > 0) color = n;
                Pick(n == 0 ? Tool.Erase : Tool.Draw);
                return;
            }
            if (button != MouseButtons.Left) return;
            changed = false;
            if (tool == Tool.Fill) { Fill(p); if (changed) Store(new string(dots)); return; }
            stroke = true;
            last = p;
            Line(p);
        }

        void Release()
        {
            if (!stroke) return;
            stroke = false;
            if (changed) Store(new string(dots));
        }

        void Put(Point p)
        {
            char c = Digit(tool == Tool.Erase ? 0 : color);
            if (!Inside(p) || dots[p.Y * sprite.W + p.X] == c) return;
            dots[p.Y * sprite.W + p.X] = c;
            changed = true;
        }

        void Line(Point to)
        {
            int steps = Math.Max(1, Math.Max(Math.Abs(to.X - last.X), Math.Abs(to.Y - last.Y)));
            for (int i = 0; i <= steps; i++) Put(new Point(last.X + (int)Math.Round((to.X - last.X) * i / (double)steps), last.Y + (int)Math.Round((to.Y - last.Y) * i / (double)steps)));
            last = to;
            canvas.Invalidate();
        }

        void Fill(Point p)
        {
            char old = dots[p.Y * sprite.W + p.X];
            if (old == Digit(color)) return;
            var next = new Stack<Point>(new[] { p });
            while (next.Count > 0)
            {
                p = next.Pop();
                if (!Inside(p) || dots[p.Y * sprite.W + p.X] != old) continue;
                Put(p);
                foreach (var d in new[] { new Size(1, 0), new Size(-1, 0), new Size(0, 1), new Size(0, -1) }) next.Push(p + d);
            }
        }

        void Mirror()
        {
            if (sprite == null) return;
            Store(new string(Enumerable.Range(0, dots.Length).Select(i => dots[i / sprite.W * sprite.W + sprite.W - 1 - i % sprite.W]).ToArray()));
        }

        /// <summary>Puts the picture into the world, or the original with null.</summary>
        void Store(string pixels)
        {
            var s = sprite;
            Try(() => main.EditSprites("sprite " + s.Key, w => Sprites.Set(s, w, pixels, game)));
        }

        // ---- PNG files

        void SaveFile(bool one)
        {
            if (sprite == null) return;
            using (var f = new SaveFileDialog { Title = "Save as PNG", Filter = "PNG picture|*.png", FileName = (one ? sprite.Key : sheet.Key) + ".png" })
                if (f.ShowDialog(FindForm()) == DialogResult.OK) Save(f.FileName, one);
        }

        public void Save(string path, bool one)
        {
            using (var b = one ? Sprites.Picture(sprite, new string(dots), colors) : Sprites.Picture(sheet, main.SpriteWorld, game)) b.Save(path, System.Drawing.Imaging.ImageFormat.Png);
            main.Tell("Saved " + Path.GetFileName(path) + ". Keep its size when you draw on it, and open it again here.");
        }

        void OpenFile()
        {
            if (sprite == null) return;
            using (var f = new OpenFileDialog { Title = "Open a PNG", Filter = "Pictures|*.png;*.bmp;*.gif" })
                if (f.ShowDialog(FindForm()) == DialogResult.OK) Take(f.FileName);
        }

        public void Take(string path)
        {
            Dictionary<Sprite, string> found;
            using (var b = new Bitmap(path)) found = Sprites.FromFile(b, sheet, sprite, main.SpriteWorld, game);
            if (found == null)
                throw new InvalidOperationException("The size of this picture doesn't fit. The sheet \"" + sheet.Name + "\" is " + sheet.W + " x " + sheet.H + " pixels, and \"" + sprite.Name + "\" is " + sprite.W + " x " + sprite.H + ".");
            if (found.Count > 0) main.EditSprites("sprites from a file", w => { foreach (var s in found) Sprites.Set(s.Key, w, s.Value, game); });
            main.Tell(found.Count == 0 ? "Nothing looks different in this file." : (found.Count == 1 ? "\"" + found.Keys.First().Name + "\" was" : found.Count + " pictures were") + " taken from the file. Undo puts everything back.");
        }

        // ---- painting

        static void Checks(Graphics g, Rectangle r, int size)
        {
            using (var b = new SolidBrush(Theme.Field)) g.FillRectangle(b, r);
            using (var b = new SolidBrush(Theme.Hover))
                for (int y = 0; y * size < r.Height; y++)
                    for (int x = y % 2; x * size < r.Width; x += 2)
                        g.FillRectangle(b, Rectangle.Intersect(r, new Rectangle(r.X + x * size, r.Y + y * size, size, size)));
        }

        static void Frame(Graphics g, Rectangle r)
        {
            using (var p = new Pen(Color.Black, 3)) g.DrawRectangle(p, r);
            using (var p = new Pen(Color.White, 1)) g.DrawRectangle(p, r);
        }

        void PaintSheet(Graphics g)
        {
            if (sheetPicture == null) return;
            int s = SheetZoom;
            g.TranslateTransform(sheetView.AutoScrollPosition.X + Edge, sheetView.AutoScrollPosition.Y + Edge);
            Checks(g, new Rectangle(0, 0, sheet.W * s, sheet.H * s), 8 * s);
            g.DrawImageUnscaled(sheetPicture, 0, 0);
            var world = main.SpriteWorld;
            if (world != null)
                using (var b = new SolidBrush(Theme.On))
                    foreach (var q in sheet.Sprites.Where(q => Sprites.Changed(q, world))) g.FillRectangle(b, q.X * s, q.Y * s, 5, 5); // a corner says that it is changed
            Frame(g, new Rectangle(sprite.X * s, sprite.Y * s, sprite.W * s - 1, sprite.H * s - 1));
        }

        void PaintCanvas(Graphics g)
        {
            if (sprite == null) return;
            int d = Dot;
            g.TranslateTransform(canvas.AutoScrollPosition.X + Edge, canvas.AutoScrollPosition.Y + Edge);
            Checks(g, new Rectangle(0, 0, sprite.W * d, sprite.H * d), Math.Max(2, d / 2));
            using (var b = Sprites.Picture(sprite, new string(dots), colors, d)) g.DrawImageUnscaled(b, 0, 0);
            if (d < 5) return;
            using (var thin = new Pen(Color.FromArgb(60, 128, 128, 128)))
            using (var eight = new Pen(Color.FromArgb(150, 128, 128, 128)))
            {
                for (int x = 0; x <= sprite.W; x++) g.DrawLine(x % 8 == 0 ? eight : thin, x * d, 0, x * d, sprite.H * d);
                for (int y = 0; y <= sprite.H; y++) g.DrawLine(y % 8 == 0 ? eight : thin, 0, y * d, sprite.W * d, y * d);
            }
        }

        Rectangle Place(int c) { return new Rectangle(Edge + c % 8 * Swatch, 4 + c / 8 * Swatch, Swatch - 2, Swatch - 2); }

        void PaintSwatches(Graphics g)
        {
            for (int c = 0; c < colors.Length; c++)
            {
                if (c == 0) Checks(g, Place(c), Swatch / 2);
                else using (var b = new SolidBrush(colors[c])) g.FillRectangle(b, Place(c));
            }
            if (sprite == null) return;
            var at = Place(tool == Tool.Erase ? 0 : color);
            Frame(g, new Rectangle(at.X + 1, at.Y + 1, at.Width - 3, at.Height - 3));
        }

        void PickColor(Point p)
        {
            int c = Enumerable.Range(0, colors.Length).Where(i => Place(i).Contains(p)).DefaultIfEmpty(-1).First();
            if (c < 0) return;
            if (c > 0) color = c;
            Pick(c == 0 ? Tool.Erase : tool == Tool.Erase ? Tool.Draw : tool);
        }

        protected override void Dispose(bool all)
        {
            if (all && sheetPicture != null) sheetPicture.Dispose();
            base.Dispose(all);
        }
    }

    /// <summary>The sprite editor in a window of its own.</summary>
    class SpriteWindow : Form
    {
        public readonly SpritePanel Panel;
        readonly MainWindow main;

        public SpriteWindow(MainWindow main)
        {
            this.main = main;
            Text = "Sprites";
            ClientSize = new Size(1000, 620);
            MinimumSize = new Size(640, 420);
            StartPosition = FormStartPosition.CenterParent;
            Font = Theme.Plain;
            Panel = new SpritePanel(main, true) { Dock = DockStyle.Fill };
            Controls.Add(Panel);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keys)
        {
            switch (keys)
            {
                case Keys.Control | Keys.Z: main.StepSprites(false); return true;
                case Keys.Control | Keys.Y: case Keys.Control | Keys.Shift | Keys.Z: main.StepSprites(true); return true;
                case Keys.F5: main.PlayOpenRoom(); return true;
            }
            return base.ProcessCmdKey(ref msg, keys);
        }
    }

    public partial class MainWindow
    {
        const int SpritePage = 5;
        SpritePanel spritePanel;
        SpriteWindow spriteWindow;
        int spriteStrokes; // each stroke is undone by itself

        internal WorldLayout SpriteWorld { get { return World; } }
        internal void Tell(string words) { statusText.Text = words; }

        TabPage SetUpSprites()
        {
            var page = new TabPage("Sprites") { UseVisualStyleBackColor = true };
            spritePanel = new SpritePanel(this, false) { Dock = DockStyle.Fill };
            page.Controls.Add(spritePanel);
            return page;
        }

        internal void OpenSpriteWindow()
        {
            if (currentRoom == null) { statusText.Text = "Open a room first: double-click one in the list."; return; }
            if (spriteWindow != null) { spriteWindow.Activate(); return; }
            Board();
            spriteWindow = new SpriteWindow(this);
            spriteWindow.FormClosed += (s, e) => spriteWindow = null;
            WindowPlaces.Remember(spriteWindow, "sprites");
            spriteWindow.Show(this);
            spriteWindow.Panel.ShowNow();
        }

        internal void EditSprites(string name, Action<WorldLayout> act)
        {
            EditDetails(name + " " + spriteStrokes++, act);
            ShowSprites();
        }

        internal void StepSprites(bool forth) { Board().StepBack(forth); }

        /// <summary>After a change to the world, also by undo.</summary>
        internal void ShowSprites()
        {
            if (World == null || currentRoom == null) return;
            if (placeButton.Checked && detailTabs.SelectedIndex == SpritePage) spritePanel.ShowNow();
            if (spriteWindow != null) spriteWindow.Panel.ShowNow();
        }
    }
}
