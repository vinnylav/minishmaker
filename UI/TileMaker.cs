using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using MinishMaker.Core;

namespace MinishMaker.UI
{
    /// <summary>
    /// "Make a tile": draw a tile of 16 by 16 pixels, say in plain words what it does, and save it as a new tile of the area.
    /// The numbers behind it are in TileDraft and OwnTiles. The Metatile Editor does the same by hand.
    /// </summary>
    class TileMaker : Form
    {
        enum Tool { Pencil, Fill, Erase, Pick, Piece }

        class Sort
        {
            public string Name;
            public int Type;
            public override string ToString() { return Name; }
        }

        static readonly Sort[] Sorts =
        {
            new Sort { Name = "Plain ground", Type = 0 }, new Sort { Name = "Grass or soil (can be dug)", Type = 755 }, new Sort { Name = "Wall", Type = 116 },
            new Sort { Name = "Wall, top half only", Type = 968 }, new Sort { Name = "Wall, bottom half only", Type = 969 },
            new Sort { Name = "Wall, left half only", Type = 976 }, new Sort { Name = "Wall, right half only", Type = 977 },
            new Sort { Name = "Wall, top left corner only", Type = 973 }, new Sort { Name = "Wall, top right corner only", Type = 972 },
            new Sort { Name = "Wall, bottom left corner only", Type = 965 }, new Sort { Name = "Wall, bottom right corner only", Type = 929 },
            new Sort { Name = "Deep water (swimming)", Type = 57 }, new Sort { Name = "Shallow water", Type = 56 }, new Sort { Name = "Rushing water", Type = 60 },
            new Sort { Name = "Hole", Type = 803 }, new Sort { Name = "Small hole", Type = 113 },
            new Sort { Name = "Ledge, Link jumps down", Type = 916 }, new Sort { Name = "Ledge, Link jumps up", Type = 949 },
            new Sort { Name = "Ledge, Link jumps left", Type = 956 }, new Sort { Name = "Ledge, Link jumps right", Type = 953 },
            new Sort { Name = "Spikes", Type = 788 }, new Sort { Name = "Lava", Type = 793 }, new Sort { Name = "Ice", Type = 61 }, new Sort { Name = "Swamp", Type = 62 },
            new Sort { Name = "Cracked floor (breaks)", Type = 8 }, new Sort { Name = "Clone panel", Type = 789 },
        };

        const int Dot = 20;
        readonly MainWindow main;
        readonly Dictionary<Tool, ToolStripButton> tools = new Dictionary<Tool, ToolStripButton>();
        readonly Stack<TileDraft> undo = new Stack<TileDraft>(), redo = new Stack<TileDraft>();
        readonly Screen canvas = new Screen(), preview = new Screen(), colors = new Screen(), pieces = new Screen();
        readonly ToolStripButton undoButton, redoButton, bottomButton, topButton;
        readonly Button newButton = new Button(), changeButton = new Button(), backButton = new Button(), startButton = new Button(), emptyButton = new Button();
        readonly CheckBox mirrorBox = new CheckBox(), downBox = new CheckBox();
        readonly ComboBox sorts = new ComboBox();
        readonly NumericUpDown typeBox = new NumericUpDown();
        readonly Label from = new Label(), sortNote = new Label(), colorNote = new Label(), pieceNote = new Label(), says = new Label();
        readonly FlatTabs tabs = new FlatTabs();

        Room room;
        int area = -1;
        MixedTiles mix;
        Color[] palette;
        TileDraft draft = new TileDraft(), saved = new TileDraft(), stroke;
        int tile = -1;       // the tile that it started from, or -1
        Tool tool = Tool.Pencil;
        int row = 2, color = 1, piece = -1;
        Point hover = new Point(-1, -1), last;
        bool filling;        // the fields are being set by the program
        List<int> rows = new List<int>(), places = new List<int>();
        Bitmap sheet;

        /// <summary>A panel that is drawn by hand without flicker.</summary>
        class Screen : Panel
        {
            public Screen() { DoubleBuffered = true; ResizeRedraw = true; }
        }

        public TileMaker(MainWindow main)
        {
            this.main = main;
            Text = "Make a tile";
            ClientSize = new Size(780, 590);
            MinimumSize = new Size(700, 600);
            StartPosition = FormStartPosition.CenterParent;
            KeyPreview = true;
            Font = Theme.Plain;

            var bar = new ToolStrip { Dock = DockStyle.Top, GripStyle = ToolStripGripStyle.Hidden, Padding = new Padding(6, 3, 6, 4) };
            AddTool(bar, Tool.Pencil, "Pencil", "Draws with the picked color. Right-click picks a color up.");
            AddTool(bar, Tool.Fill, "Fill", "Colors all touching pixels of the same color");
            AddTool(bar, Tool.Erase, "Eraser", "Makes pixels see-through");
            AddTool(bar, Tool.Pick, "Pick color", "Takes the color that you click (right-click does it with any tool)");
            bar.Items.Add(new ToolStripSeparator());
            Button(bar, "Mirror", "Turns the tile around, left to right", () => Change(() => draft.Mirror(false)));
            Button(bar, "Upside down", "Turns the tile over, top to bottom", () => Change(() => draft.Mirror(true)));
            bar.Items.Add(new ToolStripSeparator());
            undoButton = Button(bar, "Undo", "Ctrl + Z", () => Step(undo, redo));
            redoButton = Button(bar, "Redo", "Ctrl + Y", () => Step(redo, undo));
            var classic = Button(bar, "Metatile Editor", "The original editor, with the numbers of every quarter, and import and export of the picture sheets", main.ShowMetatileEditor);
            classic.Alignment = ToolStripItemAlignment.Right;

            var left = new Panel { Dock = DockStyle.Left, Width = 16 * Dot + 24 };
            from.SetBounds(12, 8, 16 * Dot, 20);
            canvas.SetBounds(12, 32, 16 * Dot + 1, 16 * Dot + 1);
            startButton.Text = "Start from the picked tile";
            startButton.SetBounds(12, 362, 170, 28);
            emptyButton.Text = "Start empty";
            emptyButton.SetBounds(190, 362, 100, 28);
            var near = new Label { Text = "How it looks side by side:", Bounds = new Rectangle(12, 400, 200, 18) };
            preview.SetBounds(12, 420, 96, 96);
            left.Controls.AddRange(new Control[] { from, canvas, startButton, emptyButton, near, preview });

            var right = new Panel { Dock = DockStyle.Fill, Padding = new Padding(4, 4, 10, 4) };
            var bottom = new Panel { Dock = DockStyle.Bottom, Height = 236 };
            var layers = new ToolStrip { Dock = DockStyle.Top, GripStyle = ToolStripGripStyle.Hidden, Padding = new Padding(4, 3, 4, 4) };
            layers.Items.Add(new ToolStripLabel("For the:"));
            bottomButton = Button(layers, "Bottom layer", "The ground that Link walks on. What a tile does counts here.", () => PickLayer(2));
            topButton = Button(layers, "Top layer", "What Link walks under, such as treetops and roofs. See-through pixels show the ground.", () => PickLayer(1));
            var what = new Label { Text = "What it does:", Bounds = new Rectangle(8, 42, 90, 20) };
            sorts.DropDownStyle = ComboBoxStyle.DropDownList;
            sorts.SetBounds(100, 39, 210, 24);
            sorts.MaxDropDownItems = 16;
            var number = new Label { Text = "Type", Bounds = new Rectangle(318, 42, 34, 20) };
            typeBox.SetBounds(354, 39, 62, 24);
            typeBox.Maximum = 1395;
            sortNote.SetBounds(8, 68, 410, 36);
            newButton.Text = "Save as a new tile";
            newButton.SetBounds(8, 108, 150, 32);
            changeButton.Text = "Change this tile everywhere";
            changeButton.SetBounds(166, 108, 190, 32);
            backButton.Text = "Put the original back";
            backButton.SetBounds(8, 146, 150, 28);
            says.SetBounds(8, 180, 410, 52);
            foreach (var l in new[] { sortNote, says }) l.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
            bottom.Controls.AddRange(new Control[] { what, sorts, number, typeBox, sortNote, newButton, changeButton, backButton, says, layers });

            tabs.Dock = DockStyle.Fill;
            var colorPage = new TabPage("Colors");
            colors.Dock = DockStyle.Fill;
            colors.AutoScroll = true;
            colorNote.Dock = DockStyle.Bottom;
            colorNote.Height = 36;
            colorPage.Controls.Add(colors);
            colorPage.Controls.Add(colorNote);
            var piecePage = new TabPage("Pieces");
            pieces.Dock = DockStyle.Fill;
            pieces.AutoScroll = true;
            pieceNote.Dock = DockStyle.Bottom;
            pieceNote.Height = 36;
            var turns = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 28 };
            mirrorBox.Text = "Mirrored";
            downBox.Text = "Upside down";
            mirrorBox.AutoSize = downBox.AutoSize = true;
            turns.Controls.AddRange(new Control[] { mirrorBox, downBox });
            piecePage.Controls.Add(pieces);
            piecePage.Controls.Add(pieceNote);
            piecePage.Controls.Add(turns);
            tabs.TabPages.Add(colorPage);
            tabs.TabPages.Add(piecePage);
            right.Controls.Add(tabs);
            right.Controls.Add(bottom);
            Controls.Add(right);
            Controls.Add(left);
            Controls.Add(bar);

            canvas.Paint += Safe(DrawCanvas);
            preview.Paint += Safe(DrawPreview);
            colors.Paint += Safe(DrawColors);
            pieces.Paint += Safe(DrawPieces);
            canvas.MouseDown += (s, e) => Press(DotAt(e.Location), e.Button);
            canvas.MouseMove += (s, e) => Move(DotAt(e.Location), e.Button);
            canvas.MouseUp += (s, e) => Release();
            canvas.MouseLeave += (s, e) => { hover = new Point(-1, -1); canvas.Invalidate(); };
            colors.MouseDown += (s, e) => PickColor(e.Location);
            pieces.MouseDown += (s, e) => PickPiece(e.Location);
            pieces.Resize += (s, e) => FitPieces();
            mirrorBox.CheckedChanged += (s, e) => pieces.Invalidate();
            downBox.CheckedChanged += (s, e) => pieces.Invalidate();
            tabs.SelectedIndexChanged += (s, e) => { if (tabs.SelectedIndex == 1) { if (sheet == null) DrawSheet(); } else if (tool == Tool.Piece) PickTool(Tool.Pencil); };
            sorts.Items.AddRange(Sorts);
            sorts.SelectedIndexChanged += (s, e) => { var sort = sorts.SelectedItem as Sort; if (!filling && sort != null) Change(() => draft.Type = sort.Type); };
            typeBox.ValueChanged += (s, e) => { if (!filling) Change(() => draft.Type = (int)typeBox.Value); };
            startButton.Click += (s, e) => StartFromPicked();
            emptyButton.Click += (s, e) => { if (GoOn()) Start(new TileDraft { Layer = draft.Layer }, -1); };
            newButton.Click += (s, e) => Try(SaveNew);
            changeButton.Click += (s, e) => Try(SaveOver);
            backButton.Click += (s, e) => Try(PutBack);
            FormClosing += (s, e) => { if (e.CloseReason == CloseReason.UserClosing && !GoOn()) e.Cancel = true; };
            PickTool(Tool.Pencil);
        }

        // ---- small helpers

        void AddTool(ToolStrip bar, Tool t, string text, string tip) { tools[t] = Button(bar, text, tip, () => PickTool(t)); }

        static ToolStripButton Button(ToolStrip bar, string text, string tip, Action act)
        {
            var b = new ToolStripButton(text) { ToolTipText = tip, DisplayStyle = ToolStripItemDisplayStyle.Text };
            b.Click += (s, e) => act();
            bar.Items.Add(b);
            return b;
        }

        PaintEventHandler Safe(Action<Graphics> draw)
        {
            return (s, e) =>
            {
                if (palette == null) return;
                try { draw(e.Graphics); }
                catch (Exception ex) { CrashReport.Write(ex); }
            };
        }

        void Try(Action act)
        {
            if (room == null) return;
            var was = Cursor;
            Cursor = Cursors.WaitCursor;
            try { act(); }
            catch (Exception ex)
            {
                CrashReport.Write(ex);
                MessageBox.Show(this, "That didn't work.\n\n" + ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally { Cursor = was; }
        }

        bool Dirty { get { return !draft.Same(saved); } }

        bool GoOn()
        {
            return !Dirty || MessageBox.Show(this, "You haven't saved the tile that you are drawing. Throw it away?", Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK;
        }

        static string Number(int t) { return t.ToString("X3"); }

        static string Places(int n) { return n == 1 ? "1 place" : n + " places"; }

        // ---- the room

        /// <summary>Follows the drawing map. A tile that isn't saved yet comes along to another area, in the colors that are closest there.</summary>
        public void ShowRoom(int newArea, Room newRoom)
        {
            bool other = room == null || newArea != area || newRoom.Mix != mix, colorsChanged = palette != null && !palette.SequenceEqual(newRoom.palettes);
            var before = palette;
            room = newRoom;
            area = newArea;
            mix = newRoom.Mix;
            palette = (Color[])newRoom.palettes.Clone();
            FindRows();
            sheet = null;
            piece = -1;
            if (!room.HasTiles(draft.Layer) && room.HasTiles(3 - draft.Layer)) draft.Layer = saved.Layer = 3 - draft.Layer;
            if (before == null) Start(new TileDraft { Layer = draft.Layer }, -1);
            else if (other)
            {
                undo.Clear();
                redo.Clear();
                tile = -1;
                bool keep = draft.Quarters.Any(q => q.Colors.Any(c => c != 0));
                if (keep)
                {
                    draft.Bring(before, palette, rows);
                    saved = new TileDraft { Layer = draft.Layer };
                    Say("You are in another area now. The tile came along, in the closest colors that this area has.");
                }
                else Start(new TileDraft { Layer = draft.Layer }, -1);
            }
            else if (!Dirty && tile >= 0) Start(TileDraft.Of(room, draft.Layer, tile) ?? draft, tile);
            if (colorsChanged && !rows.Contains(row)) row = rows[0];
            if (tabs.SelectedIndex == 1) DrawSheet();
            Sync();
        }

        /// <summary>The rows of colors that this room loads. Left out are the first two, which belong to Link and the hearts, and pink ones.</summary>
        void FindRows()
        {
            rows = Enumerable.Range(2, 14).Where(r =>
            {
                var all = Enumerable.Range(1, 15).Select(c => palette[r * 16 + c]).ToList();
                if (all.All(c => c.A == 0)) return false;
                return all.Count(c => c.G == 0 && c.R == c.B && c.R >= 0x58) < 5 && all.Distinct().Count() > 1;
            }).ToList();
            if (rows.Count == 0) rows.Add(2);
        }

        void StartFromPicked()
        {
            if (room == null) return;
            int layer, picked = main.PickedTile(out layer);
            var now = picked < 0 || !room.HasTiles(layer) ? null : TileDraft.Of(room, layer, picked);
            if (now == null) { Say("Pick a tile in the tile list first, or right-click one on the map."); return; }
            if (GoOn()) Start(now, picked);
        }

        /// <summary>Opens a tile of the room. With -1 the draft is a new one.</summary>
        public void Start(TileDraft now, int number)
        {
            draft = now;
            saved = now.Copy();
            tile = number;
            undo.Clear();
            redo.Clear();
            if (number >= 0)
            {
                var most = draft.Quarters.GroupBy(q => q.Row).OrderByDescending(g => g.Count()).First().Key;
                if (rows.Contains(most)) row = most;
            }
            if (!rows.Contains(row)) row = rows.Count > 0 ? rows[0] : 2;
            sheet = null;
            if (tabs.SelectedIndex == 1) DrawSheet();
            Say("");
            Sync();
        }

        void Say(string words) { says.Text = words; }

        void Sync()
        {
            filling = true;
            foreach (var t in tools) t.Value.Checked = t.Key == tool;
            undoButton.Enabled = undo.Count > 0;
            redoButton.Enabled = redo.Count > 0;
            bottomButton.Checked = draft.Layer == 2;
            topButton.Checked = draft.Layer == 1;
            bottomButton.Enabled = room != null && room.HasTiles(2);
            topButton.Enabled = room != null && room.HasTiles(1);
            sorts.SelectedItem = Sorts.FirstOrDefault(s => s.Type == draft.Type); // none for the many others, which the number says
            typeBox.Value = Math.Min(typeBox.Maximum, draft.Type);
            filling = false;
            from.Text = tile < 0 ? "A new tile" : "Tile " + Number(tile) + (Dirty ? ", changed" : "");
            if (ROM.Instance != null) sortNote.Text = TypeWords();
            colorNote.Text = "Each quarter of a tile can use one of these rows. With a color from another row, the rest of that quarter gets the closest colors of it.";
            pieceNote.Text = piece < 0 ? "Small pictures that the area has already. Pick one, then click a quarter of the tile." : "Click a quarter of the tile to put it there.";
            bool usable = room != null && room.HasTiles(draft.Layer);
            newButton.Enabled = usable;
            changeButton.Enabled = usable && tile >= 0 && Dirty;
            backButton.Enabled = usable && tile >= 0 && OwnTiles.Made(area, room, draft.Layer).Contains(tile);
            Redraw();
        }

        string TypeWords()
        {
            string words = Collision.TypeWords(draft.Type);
            if (words == "") words = "Open ground.";
            return draft.Layer == 1 && words != "Open ground." ? words + " On the top layer this only counts where Link walks up there, so put a tile that does it on the bottom layer too." : words;
        }

        void Redraw() { foreach (var s in new[] { canvas, preview, colors, pieces }) s.Invalidate(); }

        void PickLayer(int layer)
        {
            if (layer == draft.Layer || room == null) return;
            if (tile >= 0) { tile = -1; Say("It is a new tile now, for the " + (layer == 1 ? "top" : "bottom") + " layer."); }
            Change(() => { draft.Layer = layer; foreach (var q in draft.Quarters) q.Part = -1; }); // the layers don't share their picture numbers
            piece = -1;
            sheet = null;
            if (tabs.SelectedIndex == 1) DrawSheet();
            Sync();
        }

        void PickTool(Tool t)
        {
            tool = t;
            if (t != Tool.Piece) piece = -1;
            Sync();
        }

        // ---- drawing

        void Change(Action act)
        {
            var before = draft.Copy();
            act();
            Done(before);
        }

        void Done(TileDraft before)
        {
            if (!draft.Same(before)) { undo.Push(before); redo.Clear(); }
            Sync();
        }

        void Step(Stack<TileDraft> back, Stack<TileDraft> forth)
        {
            if (back.Count == 0 || stroke != null) return;
            int layer = draft.Layer;
            forth.Push(draft);
            draft = back.Pop();
            if (draft.Layer != layer) { tile = -1; sheet = null; if (tabs.SelectedIndex == 1) DrawSheet(); }
            Sync();
        }

        static Point DotAt(Point p) { return new Point(p.X < 0 ? -1 : p.X / Dot, p.Y < 0 ? -1 : p.Y / Dot); }

        static bool Inside(Point p) { return p.X >= 0 && p.Y >= 0 && p.X < 16 && p.Y < 16; }

        void Press(Point at, MouseButtons button)
        {
            if (!Inside(at) || palette == null || stroke != null) return;
            if (button == MouseButtons.Right || button == MouseButtons.Left && tool == Tool.Pick) { TakeColor(at); return; }
            if (button != MouseButtons.Left) return;
            if (tool == Tool.Piece)
            {
                if (piece < 0) return;
                int part = piece - (draft.Layer == 1 ? MixedTiles.Half : 0) | (mirrorBox.Checked ? 0x400 : 0) | (downBox.Checked ? 0x800 : 0) | row << 12;
                Change(() => draft.Put(room, TileDraft.QuarterAt(at.X, at.Y), part));
                return;
            }
            if (tool == Tool.Fill) { Change(() => Fill(at)); return; }
            stroke = draft.Copy();
            last = at;
            Draw(at);
        }

        void Move(Point at, MouseButtons button)
        {
            if (at != hover) { hover = at; canvas.Invalidate(); }
            if (stroke == null) return;
            if (button != MouseButtons.Left) { Release(); return; }
            Draw(at);
        }

        void Release()
        {
            if (stroke == null) return;
            var before = stroke;
            stroke = null;
            Done(before);
        }

        /// <summary>A line from the last pixel to this one, as the mouse can jump.</summary>
        void Draw(Point to)
        {
            int steps = Math.Max(1, Math.Max(Math.Abs(to.X - last.X), Math.Abs(to.Y - last.Y)));
            for (int i = 0; i <= steps; i++)
            {
                var p = new Point(last.X + (int)Math.Round((to.X - last.X) * (double)i / steps), last.Y + (int)Math.Round((to.Y - last.Y) * (double)i / steps));
                if (Inside(p)) draft.Set(palette, p.X, p.Y, row, tool == Tool.Erase ? 0 : color);
            }
            last = to;
            canvas.Invalidate();
            preview.Invalidate();
        }

        void Fill(Point at)
        {
            var was = draft.At(palette, at.X, at.Y).ToArgb();
            var seen = new HashSet<Point> { at };
            var todo = new Queue<Point>(seen);
            while (todo.Count > 0)
            {
                var p = todo.Dequeue();
                foreach (var n in new[] { new Point(p.X - 1, p.Y), new Point(p.X + 1, p.Y), new Point(p.X, p.Y - 1), new Point(p.X, p.Y + 1) })
                    if (Inside(n) && draft.At(palette, n.X, n.Y).ToArgb() == was && seen.Add(n)) todo.Enqueue(n);
            }
            foreach (var p in seen) draft.Set(palette, p.X, p.Y, row, color);
        }

        void TakeColor(Point at)
        {
            var q = draft.Quarters[TileDraft.QuarterAt(at.X, at.Y)];
            int c = q.Colors[at.Y % 8 * 8 + at.X % 8];
            if (c == 0) { PickTool(Tool.Erase); return; }
            row = q.Row;
            color = c;
            sheet = null;
            PickTool(Tool.Pencil);
            if (tabs.SelectedIndex == 1) tabs.SelectedIndex = 0;
        }

        static void Checks(Graphics g, Rectangle r, int size)
        {
            g.FillRectangle(Brushes.Gray, r);
            for (int y = 0; y * size < r.Height; y++)
                for (int x = y % 2; x * size < r.Width; x += 2)
                    g.FillRectangle(Brushes.DarkGray, Rectangle.Intersect(r, new Rectangle(r.X + x * size, r.Y + y * size, size, size)));
        }

        void DrawCanvas(Graphics g)
        {
            Checks(g, new Rectangle(0, 0, 16 * Dot, 16 * Dot), Dot / 2);
            for (int y = 0; y < 16; y++)
                for (int x = 0; x < 16; x++)
                {
                    var c = draft.At(palette, x, y);
                    if (c.A != 0) using (var b = new SolidBrush(c)) g.FillRectangle(b, x * Dot, y * Dot, Dot, Dot);
                }
            using (var thin = new Pen(Color.FromArgb(50, 0, 0, 0)))
            using (var half = new Pen(Color.FromArgb(150, 255, 255, 255)))
                for (int i = 0; i <= 16; i++)
                {
                    g.DrawLine(i == 8 ? half : thin, i * Dot, 0, i * Dot, 16 * Dot);
                    g.DrawLine(i == 8 ? half : thin, 0, i * Dot, 16 * Dot, i * Dot);
                }
            if (!Inside(hover)) return;
            bool quarter = tool == Tool.Piece || (tool == Tool.Pencil || tool == Tool.Fill) && draft.Recolors(hover.X, hover.Y, row);
            if (quarter) using (var pen = new Pen(Color.Orange, 2)) g.DrawRectangle(pen, hover.X / 8 * 8 * Dot + 1, hover.Y / 8 * 8 * Dot + 1, 8 * Dot - 2, 8 * Dot - 2);
            if (tool != Tool.Piece) { g.DrawRectangle(Pens.Black, hover.X * Dot, hover.Y * Dot, Dot, Dot); g.DrawRectangle(Pens.White, hover.X * Dot + 1, hover.Y * Dot + 1, Dot - 2, Dot - 2); }
        }

        void DrawPreview(Graphics g)
        {
            Checks(g, preview.ClientRectangle, 8);
            Sharp(g);
            using (var b = draft.Draw(palette))
                for (int i = 0; i < 9; i++) g.DrawImage(b, new Rectangle(i % 3 * 32, i / 3 * 32, 32, 32), new Rectangle(0, 0, 16, 16), GraphicsUnit.Pixel);
        }

        static void Sharp(Graphics g)
        {
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
        }

        // ---- colors

        const int Swatch = 23;

        void DrawColors(Graphics g)
        {
            colors.AutoScrollMinSize = new Size(15 * Swatch + 24, rows.Count * (Swatch + 3) + 8);
            g.TranslateTransform(colors.AutoScrollPosition.X, colors.AutoScrollPosition.Y);
            var used = new HashSet<int>(draft.Quarters.Where(q => q.Colors.Any(c => c != 0)).Select(q => q.Row));
            for (int r = 0; r < rows.Count; r++)
            {
                int y = 4 + r * (Swatch + 3);
                if (used.Contains(rows[r])) using (var mark = new SolidBrush(Theme.On)) g.FillRectangle(mark, 4, y + 2, 4, Swatch - 5);
                for (int c = 1; c < 16; c++)
                {
                    var box = new Rectangle(14 + (c - 1) * Swatch, y, Swatch - 2, Swatch - 2);
                    using (var b = new SolidBrush(palette[rows[r] * 16 + c])) g.FillRectangle(b, box);
                    if (rows[r] != row || c != color || tool == Tool.Erase) continue;
                    using (var pen = new Pen(Theme.Ink, 2)) g.DrawRectangle(pen, box.X - 1, box.Y - 1, box.Width + 2, box.Height + 2);
                }
            }
        }

        void PickColor(Point at)
        {
            int r = (at.Y - colors.AutoScrollPosition.Y - 4) / (Swatch + 3), x = at.X - colors.AutoScrollPosition.X - 14;
            if (palette == null || x < 0 || x >= 15 * Swatch || r < 0 || r >= rows.Count) return;
            if (row != rows[r]) sheet = null;
            row = rows[r];
            color = x / Swatch + 1;
            if (tool == Tool.Erase || tool == Tool.Pick || tool == Tool.Piece) PickTool(Tool.Pencil); else Sync();
        }

        // ---- pieces

        const int Big = 18;
        int across = 16;

        /// <summary>The small pictures of the area in the picked row of colors, each one once.</summary>
        void DrawSheet()
        {
            if (room == null) return;
            var seen = new HashSet<string>();
            places = Enumerable.Range(0, MixedTiles.Pictures).Where(p => OwnTiles.Reaches(draft.Layer, p) && seen.Add(Convert.ToBase64String(TileDraft.Picture(room, p)))).ToList();
            sheet = new Bitmap(8 * 32, (places.Count + 31) / 32 * 8);
            for (int i = 0; i < places.Count; i++)
                room.tileSet.DrawQuarterTile(ref sheet, new Point(i % 32 * 8, i / 32 * 8), places[i], palette, row, false, false, true);
            FitPieces();
        }

        void FitPieces()
        {
            across = Math.Max(4, (pieces.Width - SystemInformation.VerticalScrollBarWidth - 4) / Big);
            pieces.AutoScrollMinSize = new Size(0, (places.Count + across - 1) / across * Big);
            pieces.Invalidate();
        }

        void DrawPieces(Graphics g)
        {
            if (sheet == null) return;
            g.TranslateTransform(pieces.AutoScrollPosition.X, pieces.AutoScrollPosition.Y);
            Sharp(g);
            for (int i = 0; i < places.Count; i++)
            {
                var box = new Rectangle(i % across * Big, i / across * Big, Big - 2, Big - 2);
                if (!g.IsVisible(box)) continue;
                Checks(g, box, 4);
                // Turned pictures are drawn from their far edge back.
                var to = new Rectangle(mirrorBox.Checked ? box.Right : box.X, downBox.Checked ? box.Bottom : box.Y, mirrorBox.Checked ? -box.Width : box.Width, downBox.Checked ? -box.Height : box.Height);
                g.DrawImage(sheet, to, new Rectangle(i % 32 * 8, i / 32 * 8, 8, 8), GraphicsUnit.Pixel);
                if (places[i] == piece) using (var pen = new Pen(Color.Orange, 2)) g.DrawRectangle(pen, box);
            }
        }

        void PickPiece(Point at)
        {
            int x = at.X / Big, i = (at.Y - pieces.AutoScrollPosition.Y) / Big * across + x;
            if (sheet == null || x >= across || i < 0 || i >= places.Count) return;
            tool = Tool.Piece;
            piece = places[i];
            Sync();
        }

        // ---- saving

        void SaveNew()
        {
            var hidden = main.HiddenTiles(draft.Layer);
            var free = OwnTiles.FreeTiles(area, room, draft.Layer, draft.Type, hidden);
            if (free.Count == 0) { Say("This area has no unused tile left for the " + (draft.Layer == 1 ? "top" : "bottom") + " layer. Pick a tile that you don't need, and use \"Change this tile everywhere\"."); return; }
            int number = free[0];
            if (!draft.Save(area, room, number)) { NoRoom(); return; }
            if (room.Mix != null) room.Mix.Origin[draft.Layer - 1][number] = MixedTiles.MadeHere;
            Finish(number, "Saved as tile " + Number(number) + " and picked, so you can draw with it on the map. This area has room for " + (free.Count - 1) + " more.");
        }

        void SaveOver()
        {
            if (tile < 0) return;
            int count;
            OwnTiles.Drawn(area, room, draft.Layer).TryGetValue(tile, out count);
            if (!draft.Save(area, room, tile)) { NoRoom(); return; }
            Finish(tile, "Tile " + Number(tile) + " is changed in every room of this area. It is drawn in " + Places(count) + ".");
        }

        void NoRoom()
        {
            string where = draft.Layer == 1 ? "top" : "bottom";
            Say((room.Mix != null ? "The combined tiles fill all the room that there is here for small pictures of the " + where + " layer." : "This area has no room left for new small pictures of the " + where + " layer.")
                + " Build the tile from the pictures under \"Pieces\", or put the original back for a tile that you don't need.");
        }

        void PutBack()
        {
            if (tile < 0) return;
            int count;
            OwnTiles.Drawn(area, room, draft.Layer).TryGetValue(tile, out count);
            var old = room.Mix != null ? new OwnTiles.Row { Type = OwnTiles.Unused, Parts = new ushort[4] } : OwnTiles.Original(area, draft.Layer, tile);
            if (count > 0 && MessageBox.Show(this, "Tile " + Number(tile) + " is drawn in " + Places(count) + ". They will all look and work like the original tile again. Go on?", Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            byte[] type = null, look = room.GetMetaTileData(ref type, tile, draft.Layer);
            OwnTiles.Set(area, room, draft.Layer, tile, old.Parts.SelectMany(p => new[] { (byte)p, (byte)(p >> 8) }).ToArray(), new[] { (byte)old.Type, (byte)(old.Type >> 8) });
            if (look != null) OwnTiles.DropPieces(area, room, Enumerable.Range(0, 4).Select(i => OwnTiles.Place(draft.Layer, look[i * 2] | look[i * 2 + 1] << 8)));
            if (room.Mix != null) room.Mix.Origin[draft.Layer - 1][tile] = 0;
            Finish(tile, "Tile " + Number(tile) + " is as in the original game again.");
        }

        void Finish(int number, string words)
        {
            int layer = draft.Layer;
            Start(TileDraft.Of(room, layer, number) ?? new TileDraft { Layer = layer }, number);
            main.TilesEdited(area, layer, number);
            Say(words);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keys)
        {
            switch (keys)
            {
                case Keys.Control | Keys.Z: Step(undo, redo); return true;
                case Keys.Control | Keys.Y: case Keys.Control | Keys.Shift | Keys.Z: Step(redo, undo); return true;
            }
            return base.ProcessCmdKey(ref msg, keys);
        }
    }

    public partial class MainWindow
    {
        const string MadeTiles = "Tiles you made";
        TileMaker tileMaker;
        ToolStripMenuItem makeTileItem;
        ToolStripButton makeTileButton;

        void SetUpTileMaker()
        {
            makeTileItem = new ToolStripMenuItem("Make A Tile...", null, (s, e) => OpenTileMaker()) { ToolTipText = "Draw a tile of your own, or change one, and use it in every room of the area" };
            editToolStripMenuItem.DropDownItems.Insert(0, makeTileItem);
            editToolStripMenuItem.DropDownOpening += (s, e) => makeTileItem.Enabled = currentRoom != null;
            makeTileButton = new ToolStripButton("Make a tile") { DisplayStyle = ToolStripItemDisplayStyle.Text, Alignment = ToolStripItemAlignment.Right, ToolTipText = "Draw a tile of your own, or change the picked one" };
            makeTileButton.Click += (s, e) => OpenTileMaker();
            pickerBar.Items.Add(makeTileButton);
        }

        void OpenTileMaker()
        {
            if (currentRoom == null) { statusText.Text = "Open a room first. A tile belongs to the area of a room."; return; }
            if (tileMaker != null) { tileMaker.Activate(); return; }
            if (currentRoom.GroundIsPicture) { statusText.Text = "This room is one picture, without tiles."; return; }
            tileMaker = new TileMaker(this);
            tileMaker.FormClosed += (s, e) => tileMaker = null;
            tileMaker.ShowRoom(currentArea, currentRoom);
            int layer, picked = PickedTile(out layer);
            var draft = picked < 0 || !currentRoom.HasTiles(layer) ? null : TileDraft.Of(currentRoom, layer, picked);
            if (draft != null) tileMaker.Start(draft, picked);
            WindowPlaces.Remember(tileMaker, "tilemaker");
            tileMaker.Show(this);
        }

        /// <summary>The tile to draw with, and its layer. -1 if none is picked.</summary>
        internal int PickedTile(out int layer)
        {
            layer = selectedLayer == 1 ? 1 : 2;
            return selectedTileData >= 0 && selectedTileData < ListTiles ? selectedTileData : -1;
        }

        /// <summary>Which tiles of a layer have no picture here, or show pink.</summary>
        internal Func<int, bool> HiddenTiles(int layer)
        {
            bool[] clear = clearTiles[layer - 1], pink = pinkTiles[layer - 1];
            return t => clear != null && clear[t] || pink != null && pink[t];
        }

        internal void ShowMetatileEditor() { OpenMetatileEditor(); }

        /// <summary>Shows changed tiles everywhere, and picks one to draw with if it is given.</summary>
        internal void TilesEdited(int area, int layer = 0, int tile = -1)
        {
            AutoTiles.Forget();
            PinkTiles.Forget();
            if (worldWindow != null) worldWindow.TilesChanged(new[] { area });
            if (currentRoom == null || currentArea != area) { if (currentRoom != null) FindNeighbors(true); return; }
            bool world = WorldShowing;
            int phase = currentRoom.Phase;
            ChangeRoom(currentArea, currentRoom.Index);
            if (phase != currentRoom.Phase) currentRoom.ShowPhase(phase);
            if (world) ShowWorld(true);
            if (tile < 0) return;
            tileTabControl.SelectedIndex = layer - 1;
            selectedLayer = layer;
            selectedTileData = tile;
            var box = layer == 1 ? topTileGridBox : bottomTileGridBox;
            box.SelectedIndex = tile;
            int at = Array.IndexOf(box.Tiles, tile);
            var panel = box.Parent as ScrollableControl;
            if (at >= 0 && panel != null) panel.AutoScrollPosition = new Point(0, Math.Max(0, (int)(at / shownColumns[layer - 1] * 16 * box.Zoom) - 48));
        }
    }
}
