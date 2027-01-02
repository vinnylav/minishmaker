using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using MinishMaker.Core;

namespace MinishMaker.UI
{
    /// <summary>The stamp editor: a small drawing map for one stamp, in a window of its own. Rooms that already have the stamp stay as they are.</summary>
    public partial class MainWindow
    {
        StampWindow stampWindow;

        void EditStamp()
        {
            var stamp = PickedStamp;
            if (stamp == null) { statusText.Text = "Pick a stamp in the list first."; return; }
            OpenStampEditor(Stamp.Parse(stamp.ToString()), stamp.Kind != null);
        }

        void AskBlankStamp()
        {
            if (currentRoom == null) { statusText.Text = "Open a room first. A blank stamp uses the tiles of the open room."; return; }
            Size size;
            if (StampWindow.AskSize(this, "Blank stamp", new Size(8, 6), out size)) OpenStampEditor(BlankStamp(size), true);
        }

        Stamp BlankStamp(Size size) { return new Stamp { Name = "Stamp " + (Stamp.Load().Count + 1), Area = currentArea, RoomIndex = currentRoom.Index, W = size.Width, H = size.Height }; }

        void OpenStampEditor(Stamp stamp, bool asNew)
        {
            if (stampWindow != null && !stampWindow.MayLeave()) return;
            StopPasting(); // the main window goes back to choosing
            var middle = currentRoom == null ? Point.Empty : new Point((int)((Middle(mapPanel).X - mapGridBox.Left) / mapGridBox.Zoom / 16), (int)((Middle(mapPanel).Y - mapGridBox.Top) / mapGridBox.Zoom / 16));
            var room = StampWindow.RoomFor(stamp, middle);
            if (room == null) { statusText.Text = "The room that this stamp's tiles come from can't be read, so it can't be edited."; return; }
            if (stampWindow == null)
            {
                stampWindow = new StampWindow(this);
                stampWindow.FormClosed += (s, e) => stampWindow = null;
                WindowPlaces.Remember(stampWindow, "stampeditor");
                stampWindow.Show(this);
            }
            stampWindow.Edit(stamp, room, asNew);
            stampWindow.Activate();
            statusText.Text = "The stamp is open in the stamp editor.";
        }

        /// <summary>A stamp was saved in the editor, so the list shows it.</summary>
        void StampSaved(string name)
        {
            if (gameStamps) { StopPasting(); ListStamps(false); }
            if (!stampButton.Checked) return;
            var holding = pasting && PickedStamp != null ? PickedStamp.Name : null;
            StopPasting();
            FillStamps(holding);
            int at = stampList.Items.Cast<Stamp>().ToList().FindIndex(s => s.Name == name);
            if (at >= 0) stampList.TopIndex = at;
        }

        class StampWindow : Form, IMessageFilter
        {
            const int Nothing = Stamp.Nothing, Most = 63;
            enum Tool { Brush, Eraser, Bucket, Select }

            /// <summary>What undo goes back to: the whole stamp.</summary>
            class State { public int W, H; public int[][] Tiles; }

            readonly MainWindow main;
            readonly GridBoxComponent map = new GridBoxComponent(), list = new GridBoxComponent();
            readonly Panel mapPanel = new Panel { Dock = DockStyle.Fill, AutoScroll = true }, listPanel = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
            readonly ToolStripStatusLabel words = new ToolStripStatusLabel { Spring = true, TextAlign = ContentAlignment.MiddleLeft }, about = new ToolStripStatusLabel();
            readonly Dictionary<Tool, ToolStripButton> tools = new Dictionary<Tool, ToolStripButton>();
            readonly List<ToolStripButton> sizes = new List<ToolStripButton>(), selectOnly = new List<ToolStripButton>();
            readonly ToolStripButton[] layerButtons = new ToolStripButton[2];
            readonly Stack<State> undo = new Stack<State>(), redo = new Stack<State>();
            readonly Dictionary<int, Bitmap> looks = new Dictionary<int, Bitmap>();
            readonly int[][] shown = new int[2][];
            readonly Bitmap[] lists = new Bitmap[2];
            readonly int[] picked = { -1, -1 };
            ToolStripButton undoButton, redoButton, onlyButton, saveButton, saveNewButton;
            ToolStripDropDownButton sizeMenu;
            readonly Control rest = new Control { TabIndex = 0, Size = Size.Empty }; // has the keyboard while nobody types a name
            readonly TextBox nameBox = new TextBox { MaxLength = 60, Bounds = new Rectangle(58, 6, 190, 24) };
            ToolStripLabel sizeLabel;

            Room room;
            int area, w, h;
            int[][] tiles = { new int[0], new int[0] };
            string savedName; // in Stamps.txt, or null for a new one
            string folder;    // of the project that it belongs to
            string magnet = ""; // see Stamp.Magnet
            bool dirty, pasting, selecting, stroke;
            Tool tool = Tool.Brush;
            int layer = 2, brush = 1;
            Rectangle selection;
            Point from, last;
            State before;

            public StampWindow(MainWindow main)
            {
                this.main = main;
                Text = "Stamp editor";
                Font = Theme.Plain;
                ClientSize = new Size(940, 620);
                MinimumSize = new Size(640, 400);
                StartPosition = FormStartPosition.CenterParent;
                ShowInTaskbar = false;
                MinimizeBox = false;

                map.Zoom = 2;
                list.Zoom = 1;
                map.canSelect = false; // no box around the last place that was clicked
                mapPanel.Controls.Add(map);
                listPanel.Controls.Add(list);
                var side = new Panel { Dock = DockStyle.Right, Width = 296 };
                side.Controls.Add(listPanel);
                side.Controls.Add(LayerBar());
                Controls.Add(rest);
                Controls.Add(mapPanel);
                Controls.Add(new Splitter { Dock = DockStyle.Right, Width = 6, MinSize = 150, MinExtra = 200 });
                Controls.Add(side);
                Controls.Add(Rail());
                Controls.Add(OptionBar());
                Controls.Add(NameBar());
                var status = new StatusStrip();
                status.Items.AddRange(new ToolStripItem[] { words, about });
                Controls.Add(status);

                map.MouseDown += (s, e) => Guard(() => { ActiveControl = rest; Press(e.Button, Place(e)); });
                map.MouseMove += (s, e) => Guard(() => Drag(e.Button, Place(e)));
                map.MouseUp += (s, e) => Guard(Release);
                map.MouseLeave += (s, e) => about.Text = "";
                map.Paint += (s, e) => DrawOver(e.Graphics);
                list.MouseDown += (s, e) => { ActiveControl = rest; if (e.Button == MouseButtons.Left && list.HoverIndex >= 0) PickTile(layer, list.HoverIndex); };
                list.MouseMove += (s, e) => about.Text = WordsFor(layer, list.HoverIndex);
                list.MouseLeave += (s, e) => about.Text = "";
                FormClosing += (s, e) => { if (!MayLeave()) e.Cancel = true; };
                FormClosed += (s, e) => { Application.RemoveMessageFilter(this); Forget(); };
                Application.AddMessageFilter(this);
                PickTool(Tool.Brush);
            }

            /// <summary>An error in here must not lose what was drawn.</summary>
            void Guard(Action act)
            {
                try { act(); }
                catch (Exception e) { CrashReport.Write(e); words.Text = "That didn't work: " + e.Message; }
            }

            // ---- the bars

            static ToolStripButton Button(ToolStrip bar, string text, string tip, Action act)
            {
                var b = new ToolStripButton(text) { DisplayStyle = ToolStripItemDisplayStyle.Text, ToolTipText = tip, Padding = new Padding(3, 1, 3, 1) };
                b.Click += (s, e) => act();
                bar.Items.Add(b);
                return b;
            }

            Control NameBar()
            {
                var bar = new ToolStrip { Dock = DockStyle.Fill, GripStyle = ToolStripGripStyle.Hidden, Padding = new Padding(6, 3, 6, 4) };
                var names = new Panel { Dock = DockStyle.Left, Width = 254 };
                names.Controls.Add(new Label { Text = "Name:", Bounds = new Rectangle(8, 9, 50, 20) });
                names.Controls.Add(nameBox);
                nameBox.TextChanged += (s, e) => { if (room != null) { dirty = true; Tell(); } };
                saveButton = Button(bar, "Save", "Saves this stamp (Ctrl + S). What you already placed with it stays as it is.", () => SaveStamp(false));
                saveNewButton = Button(bar, "Save as new stamp", "Keeps the old stamp too, and saves this as another one", () => SaveStamp(true));
                redoButton = Icons.On(Button(bar, "Redo", "Ctrl + Y", () => Step(true)), "redo");
                undoButton = Icons.On(Button(bar, "Undo", "Ctrl + Z", () => Step(false)), "undo");
                redoButton.Alignment = undoButton.Alignment = ToolStripItemAlignment.Right;
                var top = new Panel { Dock = DockStyle.Top, Height = 36 };
                top.Controls.Add(bar);
                top.Controls.Add(names);
                return top;
            }

            ToolStrip OptionBar()
            {
                var bar = new ToolStrip { Dock = DockStyle.Top, GripStyle = ToolStripGripStyle.Hidden, Padding = new Padding(6, 3, 6, 4) };
                bar.Items.Add(sizeLabel = new ToolStripLabel("Brush:"));
                foreach (int n in new[] { 1, 2, 3, 5 })
                {
                    int size = n;
                    sizes.Add(Button(bar, n.ToString(), n + " by " + n + " tiles. The [ and ] keys change it too.", () => { brush = size; Sync(); }));
                }
                selectOnly.Add(Button(bar, "Cut", "Ctrl + X", () => { if (Copy()) EraseSelection(); }));
                selectOnly.Add(Button(bar, "Copy", "Ctrl + C", () => Copy()));
                selectOnly.Add(Button(bar, "Paste", "Ctrl + V. It also pastes what you copied on the drawing map.", Paste));
                selectOnly.Add(Button(bar, "Delete", "Del", EraseSelection));
                selectOnly.Add(Button(bar, "All", "Ctrl + A", SelectAll));

                var zoomIn = Button(bar, "Zoom in", "Ctrl + plus, or Ctrl + mouse wheel", () => Zoom(map, 1));
                var zoomOut = Button(bar, "Zoom out", "Ctrl + minus, or Ctrl + mouse wheel", () => Zoom(map, -1));
                sizeMenu = new ToolStripDropDownButton("Size") { DisplayStyle = ToolStripItemDisplayStyle.Text, ToolTipText = "Makes the stamp larger or smaller" };
                Action<string, int, int, int, int> item = (text, left, top, right, bottom) => sizeMenu.DropDownItems.Add(text, null, (s, e) => Resize(left, top, w + left + right, h + top + bottom));
                item("Add a column on the left", 1, 0, 0, 0);
                item("Add a column on the right", 0, 0, 1, 0);
                item("Add a row at the top", 0, 1, 0, 0);
                item("Add a row at the bottom", 0, 0, 0, 1);
                sizeMenu.DropDownItems.Add(new ToolStripSeparator());
                item("Take away the left column", -1, 0, 0, 0);
                item("Take away the right column", 0, 0, -1, 0);
                item("Take away the top row", 0, -1, 0, 0);
                item("Take away the bottom row", 0, 0, 0, -1);
                sizeMenu.DropDownItems.Add(new ToolStripSeparator());
                sizeMenu.DropDownItems.Add("Cut off the empty rim", null, (s, e) => Trim());
                sizeMenu.DropDownItems.Add("Set the size...", null, (s, e) => { Size size; if (AskSize(this, "Size of the stamp", new Size(w, h), out size)) Resize(0, 0, size.Width, size.Height); });
                sizeMenu.DropDown.Closing += (s, e) => { if (e.CloseReason == ToolStripDropDownCloseReason.ItemClicked && !(sizeMenu.DropDownItems[sizeMenu.DropDownItems.Count - 1].Selected)) e.Cancel = true; }; // several in a row
                bar.Items.Add(sizeMenu);
                foreach (var b in new ToolStripItem[] { zoomIn, zoomOut, sizeMenu }) b.Alignment = ToolStripItemAlignment.Right;
                return bar;
            }

            ToolStrip LayerBar()
            {
                var bar = new ToolStrip { Dock = DockStyle.Top, GripStyle = ToolStripGripStyle.Hidden, Padding = new Padding(4, 3, 4, 4) };
                layerButtons[1] = Button(bar, "Bottom layer", "Draw on the ground, with the tiles of the bottom layer", () => PickLayer(2));
                layerButtons[0] = Button(bar, "Top layer", "Draw what Link walks under, such as treetops and roofs", () => PickLayer(1));
                onlyButton = Button(bar, "Only this", "Hides the other layer. Copying then takes only this one.", () => { onlyButton.Checked = !onlyButton.Checked; DrawAll(); });
                return bar;
            }

            ToolStrip Rail()
            {
                var rail = MainWindow.Rail();
                Action<Tool, string, string, string> add = (t, text, icon, tip) =>
                {
                    var b = new ToolStripButton(text) { ToolTipText = tip };
                    b.Click += (s, e) => PickTool(t);
                    tools[t] = b;
                    AddTool(rail, b, icon);
                };
                add(Tool.Brush, "Brush", "brush", "Draws with the picked tile. Right-click the stamp to pick a tile up.");
                add(Tool.Eraser, "Eraser", "eraser", "Makes places empty on this layer. Where a stamp is empty, the room stays as it is.");
                add(Tool.Bucket, "Bucket", "bucket", "Fills all touching places that have the same tile, or that are empty");
                add(Tool.Select, "Select", "select", "Drag a box, then copy, cut or delete it");
                return rail;
            }

            void PickTool(Tool t)
            {
                tool = t;
                pasting = selecting = false;
                if (t != Tool.Select) selection = Rectangle.Empty;
                words.Text = t == Tool.Brush ? "Pick a tile on the right and draw. Right-click the stamp to pick a tile up." : t == Tool.Eraser ? "Draw over tiles to make them empty. The room stays as it is there."
                    : t == Tool.Bucket ? "Click to fill all touching places that are the same." : "Drag a box to select tiles.";
                Sync();
                map.Invalidate();
            }

            void PickLayer(int l)
            {
                if (tiles[l - 1] == null) { words.Text = "The room that these tiles come from has no such layer."; return; }
                layer = l;
                ShowList();
                if (onlyButton.Checked) DrawAll();
                Sync();
            }

            void Sync()
            {
                foreach (var t in tools) t.Value.Checked = t.Key == tool;
                bool wide = tool == Tool.Brush || tool == Tool.Eraser;
                sizeLabel.Visible = wide;
                foreach (var b in sizes) { b.Visible = wide; b.Checked = b.Text == brush.ToString(); }
                foreach (var b in selectOnly) b.Visible = tool == Tool.Select;
                for (int l = 0; l < 2; l++) layerButtons[l].Checked = layer == l + 1;
                Tell();
            }

            void Tell()
            {
                sizeMenu.Text = "Size: " + w + " by " + h;
                undoButton.Enabled = undo.Count > 0;
                redoButton.Enabled = redo.Count > 0;
                saveNewButton.Visible = savedName != null;
                Text = "Stamp editor: " + nameBox.Text + (dirty ? " (not saved)" : "");
            }

            // ---- opening

            /// <summary>A room to take the pictures from: of all kinds of rooms in the stamp's area, the one where its tiles look the way they were saved.</summary>
            internal static Room RoomFor(Stamp stamp, Point middle)
            {
                Room best = null;
                int least = int.MaxValue;
                Point spot = middle;
                var seen = new HashSet<long>();
                var rooms = MapManager.Instance.MapAreas.Where(a => a.Index == stamp.Area).SelectMany(a => a.Rooms).Select(r => r.Index).OrderBy(i => i == stamp.RoomIndex ? 0 : 1).ToList();
                foreach (int index in rooms)
                {
                    try
                    {
                        var r = new Room(index);
                        r.LoadRoom(stamp.Area);
                        if (r.GroundIsPicture || !seen.Add(r.TileKey * 4 + (r.Bg1Exists && !r.TopIsPicture ? 1 : 0) + (r.Bg2Exists ? 2 : 0))) continue;
                        var places = new List<Point> { middle };
                        if (Room.SwapsTiles(stamp.Area, index) && stamp.Looks.Any(l => l.Count > 0))
                            for (int y = 4; y < r.roomSize.Y; y += 8) for (int x = 4; x < r.roomSize.X; x += 8) places.Add(new Point(x, y));
                        bool first = true;
                        foreach (var p in places)
                        {
                            if (!r.LoadPart(stamp.Area, p.X, p.Y) && !first) continue;
                            first = false;
                            int strange = Enumerable.Range(0, 2).Sum(l => stamp.Looks[l].Count(k => (l == 0 ? !r.Bg1Exists || r.TopIsPicture : !r.Bg2Exists) || Stamp.SignIn(r, l + 1, k.Key) != k.Value));
                            if (strange >= least) continue;
                            least = strange;
                            best = r;
                            spot = p;
                        }
                    }
                    catch (Exception) { continue; } // some rooms of the original game are empty
                    if (least == 0) break;
                }
                if (best != null) best.LoadPart(stamp.Area, spot.X, spot.Y);
                return best;
            }

            public void Edit(Stamp stamp, Room from, bool asNew)
            {
                room = null; // while the fields are filled in
                Forget();
                area = stamp.Area;
                magnet = stamp.Magnet;
                w = stamp.W;
                h = stamp.H;
                var has = new[] { from.Bg1Exists && !from.TopIsPicture, from.Bg2Exists };
                for (int l = 0; l < 2; l++)
                    tiles[l] = !has[l] ? null : stamp.Tiles[l] != null ? (int[])stamp.Tiles[l].Clone() : Enumerable.Repeat(Nothing, w * h).ToArray();
                savedName = asNew ? null : stamp.Name;
                folder = Project.Instance.projectPath;
                nameBox.Text = asNew ? FreeName(stamp.Name, null) : stamp.Name;
                undo.Clear();
                redo.Clear();
                stroke = pasting = selecting = false;
                selection = Rectangle.Empty;
                picked[0] = picked[1] = -1;
                room = from;
                var pictures = room.DrawTilesetImages(TilesPerRow, area);
                for (int l = 0; l < 2; l++)
                {
                    bool[] clear, pink;
                    if (tiles[l] == null) { pictures[l].Dispose(); shown[l] = null; continue; }
                    var stand = StandIns(room, l + 1, pictures[l], out clear, out pink);
                    var cells = new List<int>();
                    for (int row = 0; row < stand.Length; row += TilesPerRow)
                    {
                        var line = Enumerable.Range(row, TilesPerRow).Select(t => stand[t] == t && !pink[t] ? t : -1).ToArray();
                        if (line.Any(t => t >= 0)) cells.AddRange(line);
                    }
                    shown[l] = cells.ToArray();
                    lists[l] = Picture(pictures[l], shown[l], TilesPerRow);
                    pictures[l].Dispose();
                }
                layer = tiles[1] != null ? 2 : 1;
                dirty = false;
                float zoom = 1;
                foreach (float z in new[] { 1.5f, 2, 3, 4 }) if (w * 16 * z < mapPanel.ClientSize.Width - 30 && h * 16 * z < mapPanel.ClientSize.Height - 30) zoom = z;
                ShowList();
                DrawAll();
                map.Zoom = zoom;
                ActiveControl = rest;
                PickTool(Tool.Brush);
            }

            void Forget()
            {
                foreach (var b in looks.Values) if (b != null) b.Dispose();
                looks.Clear();
                list.Image = null;
                for (int l = 0; l < 2; l++) { if (lists[l] != null) lists[l].Dispose(); lists[l] = null; }
                var old = map.Image;
                map.Image = null;
                if (old != null) old.Dispose();
            }

            // ---- pictures

            void ShowList()
            {
                var stand = Enumerable.Range(0, ListTiles).Select(t => shown[layer - 1].Contains(t) ? t : -1).ToArray();
                list.ShowTiles(lists[layer - 1], shown[layer - 1], stand, picked[layer - 1]);
            }

            Bitmap Look(int l, int tile)
            {
                Bitmap b;
                int key = l << 16 | tile;
                if (!looks.TryGetValue(key, out b)) looks[key] = b = room.TilePicture(l, tile);
                return b;
            }

            /// <summary>One place: a check pattern where it is empty, the ground, and the top layer.</summary>
            void DrawCell(Graphics g, int i)
            {
                int x = i % w * 16, y = i / w * 16;
                for (int q = 0; q < 4; q++)
                    using (var b = new SolidBrush((q == 0 || q == 3) ? Theme.Hover : Theme.Field)) g.FillRectangle(b, x + q % 2 * 8, y + q / 2 * 8, 8, 8);
                foreach (int l in new[] { 2, 1 })
                {
                    if (tiles[l - 1] == null || tiles[l - 1][i] == Nothing || onlyButton.Checked && l != layer) continue;
                    var look = Look(l, tiles[l - 1][i]);
                    if (look != null) g.DrawImage(look, new Rectangle(x, y, 16, 16));
                }
            }

            void DrawAll()
            {
                var old = map.Image;
                var picture = old != null && old.Width == w * 16 && old.Height == h * 16 ? old : new Bitmap(w * 16, h * 16, PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(picture)) for (int i = 0; i < w * h; i++) DrawCell(g, i);
                if (picture != old)
                {
                    map.Image = picture;
                    if (old != null) old.Dispose();
                }
                map.Invalidate();
                Tell();
            }

            void DrawOver(Graphics g)
            {
                if (room == null) return;
                g.DrawRectangle(Pens.Gray, 0, 0, w * 16 - 1, h * 16 - 1);
                int at = map.HoverIndex;
                var tile = at < 0 ? Point.Empty : new Point(at % w, at / w);
                var held = main.copied;
                if (pasting && held != null && at >= 0)
                {
                    var corner = Corner(tile);
                    for (int l = 2; l >= 1; l--)
                    {
                        if (held.Tiles[l - 1] == null || tiles[l - 1] == null) continue;
                        for (int i = 0; i < held.W * held.H; i++)
                        {
                            var look = held.Skips(l, i) ? null : Look(l, held.Tiles[l - 1][i]);
                            if (look != null) g.DrawImage(look, new Rectangle((corner.X + i % held.W) * 16, (corner.Y + i / held.W) * 16, 16, 16));
                        }
                    }
                    Outline(g, new Rectangle(corner.X * 16, corner.Y * 16, held.W * 16, held.H * 16));
                }
                else if (at >= 0 && brush > 1 && (tool == Tool.Brush || tool == Tool.Eraser))
                {
                    var b = BrushAt(tile);
                    Outline(g, new Rectangle(b.X * 16, b.Y * 16, b.Width * 16, b.Height * 16));
                }
                if (selection.Width > 0) Outline(g, new Rectangle(selection.X * 16, selection.Y * 16, selection.Width * 16, selection.Height * 16));
            }

            string WordsFor(int l, int tile)
            {
                if (room == null || tile < 0) return "";
                if (tile == Nothing) return "Empty: the room stays as it is.";
                var said = new Collision(room, l, 1, new[] { tile }).Words(Point.Empty);
                return "Tile " + tile.ToString("X3") + ": " + (said == "" ? "Open ground." : said);
            }

            // ---- drawing

            Rectangle BrushAt(Point tile)
            {
                var box = new Rectangle(tile.X - (brush - 1) / 2, tile.Y - (brush - 1) / 2, brush, brush);
                box.Intersect(new Rectangle(0, 0, w, h));
                return box;
            }

            Point Corner(Point tile) { return new Point(tile.X - (main.copied.W - 1) / 2, tile.Y - (main.copied.H - 1) / 2); }

            Point? Place(MouseEventArgs e)
            {
                var p = new Point((int)Math.Floor(e.X / map.Zoom / 16), (int)Math.Floor(e.Y / map.Zoom / 16));
                return room != null && new Rectangle(0, 0, w, h).Contains(p) ? p : (Point?)null;
            }

            void PickTile(int l, int tile)
            {
                picked[l - 1] = tile;
                if (l != layer) PickLayer(l); else ShowList();
                if (tool != Tool.Brush && tool != Tool.Bucket) PickTool(Tool.Brush);
            }

            void Press(MouseButtons button, Point? at)
            {
                if (at == null) return;
                var p = at.Value;
                if (button == MouseButtons.Right)
                {
                    if (pasting) { pasting = false; words.Text = "Stopped pasting."; map.Invalidate(); return; }
                    int tile = tiles[layer - 1][p.Y * w + p.X];
                    if (tile == Nothing) { words.Text = "This place is empty on this layer, so there is no tile to pick up."; return; }
                    PickTile(layer, tile);
                    words.Text = "Picked tile " + tile.ToString("X3") + ".";
                    return;
                }
                if (button != MouseButtons.Left) return;
                if (pasting) { PasteAt(Corner(p)); return; }
                if (tool == Tool.Select)
                {
                    selecting = true;
                    from = p;
                    selection = new Rectangle(p, new Size(1, 1));
                    map.Invalidate();
                    return;
                }
                if (tool != Tool.Eraser && picked[layer - 1] < 0) { words.Text = "Pick a tile first: click one in the list, or right-click one on the stamp."; return; }
                Begin();
                if (tool == Tool.Bucket) { Put(Matching(p), picked[layer - 1]); End(); return; }
                stroke = true;
                last = p;
                Line(p, p);
            }

            void Drag(MouseButtons button, Point? at)
            {
                if (at == null) { about.Text = ""; return; }
                var p = at.Value;
                about.Text = "Column " + (p.X + 1) + ", row " + (p.Y + 1) + ". " + WordsFor(layer, tiles[layer - 1][p.Y * w + p.X]);
                if (button != MouseButtons.Left) return;
                if (selecting)
                {
                    selection = Rectangle.FromLTRB(Math.Min(p.X, from.X), Math.Min(p.Y, from.Y), Math.Max(p.X, from.X) + 1, Math.Max(p.Y, from.Y) + 1);
                    map.Invalidate();
                }
                else if (stroke && p != last)
                {
                    Line(last, p);
                    last = p;
                }
            }

            void Release()
            {
                if (selecting) { selecting = false; words.Text = "Selected " + selection.Width + " by " + selection.Height + " tiles. Ctrl + C copies, Ctrl + X cuts, Del deletes."; }
                if (stroke) { stroke = false; End(); }
            }

            void Line(Point a, Point b)
            {
                int steps = Math.Max(1, Math.Max(Math.Abs(b.X - a.X), Math.Abs(b.Y - a.Y)));
                var places = new HashSet<int>();
                for (int i = 0; i <= steps; i++)
                    foreach (var p in PointsOf(BrushAt(new Point(a.X + (int)Math.Round((b.X - a.X) * i / (double)steps), a.Y + (int)Math.Round((b.Y - a.Y) * i / (double)steps))))) places.Add(p.Y * w + p.X);
                Put(places, tool == Tool.Eraser ? Nothing : picked[layer - 1]);
            }

            void Put(IEnumerable<int> places, int tile)
            {
                using (var g = Graphics.FromImage(map.Image))
                    foreach (int i in places)
                    {
                        if (tiles[layer - 1][i] == tile) continue;
                        tiles[layer - 1][i] = tile;
                        DrawCell(g, i);
                    }
                map.Invalidate();
            }

            List<int> Matching(Point start)
            {
                var on = tiles[layer - 1];
                int first = start.Y * w + start.X, same = on[first];
                var found = new List<int> { first };
                var seen = new HashSet<int>(found);
                for (int n = 0; n < found.Count; n++)
                {
                    int i = found[n];
                    foreach (int o in new[] { i % w > 0 ? i - 1 : -1, i % w < w - 1 ? i + 1 : -1, i - w, i + w < w * h ? i + w : -1 })
                        if (o >= 0 && on[o] == same && seen.Add(o)) found.Add(o);
                }
                return found;
            }

            // ---- undo

            State Now() { return new State { W = w, H = h, Tiles = tiles.Select(t => t == null ? null : (int[])t.Clone()).ToArray() }; }

            void Begin() { before = Now(); }

            void End()
            {
                if (before == null) return;
                var old = before;
                before = null;
                if (old.W == w && old.H == h && Enumerable.Range(0, 2).All(l => tiles[l] == null || tiles[l].SequenceEqual(old.Tiles[l]))) return;
                undo.Push(old);
                redo.Clear();
                dirty = true;
                Tell();
            }

            void Step(bool forward)
            {
                if (stroke) Release();
                var stack = forward ? redo : undo;
                if (stack.Count == 0) { words.Text = forward ? "Nothing to redo." : "Nothing to undo."; return; }
                (forward ? undo : redo).Push(Now());
                var to = stack.Pop();
                w = to.W;
                h = to.H;
                tiles = to.Tiles;
                selection = Rectangle.Empty;
                dirty = true;
                DrawAll();
            }

            // ---- select, copy and paste. What is copied can go to the drawing map, and the other way round.

            void SelectAll()
            {
                PickTool(Tool.Select);
                selection = new Rectangle(0, 0, w, h);
                map.Invalidate();
            }

            bool Copy()
            {
                if (selection.Width == 0) { words.Text = "Select something first: drag a box with Select."; return false; }
                var piece = new Piece { W = selection.Width, H = selection.Height, Area = area };
                for (int l = 0; l < 2; l++)
                    if (tiles[l] != null && !(onlyButton.Checked && l + 1 != layer)) piece.Tiles[l] = PointsOf(selection).Select(p => tiles[l][p.Y * w + p.X]).ToArray();
                main.StopPasting();
                main.copied = piece;
                words.Text = "Copied " + piece.W + " by " + piece.H + " tiles. Ctrl + V pastes them.";
                return true;
            }

            void EraseSelection()
            {
                if (selection.Width == 0) { words.Text = "Select something first: drag a box with Select."; return; }
                Begin();
                for (int l = 0; l < 2; l++)
                    if (tiles[l] != null && !(onlyButton.Checked && l + 1 != layer)) foreach (var p in PointsOf(selection)) tiles[l][p.Y * w + p.X] = Nothing;
                End();
                DrawAll();
            }

            void Paste()
            {
                if (main.copied == null) { words.Text = "Nothing is copied yet. Select tiles and press Ctrl + C."; return; }
                PickTool(Tool.Select);
                selection = Rectangle.Empty;
                pasting = true;
                words.Text = main.copied.Area == area ? "Click to paste, as often as you like. Right-click or Esc stops." : "This was copied in another area, so its tiles can look different here. Click to paste. Right-click or Esc stops.";
                map.Invalidate();
            }

            void PasteAt(Point corner)
            {
                var held = main.copied;
                Begin();
                for (int l = 0; l < 2; l++)
                    if (held.Tiles[l] != null && tiles[l] != null)
                        for (int i = 0; i < held.W * held.H; i++)
                        {
                            int x = corner.X + i % held.W, y = corner.Y + i / held.W;
                            if (x >= 0 && y >= 0 && x < w && y < h && !held.Skips(l + 1, i)) tiles[l][y * w + x] = held.Tiles[l][i];
                        }
                End();
                DrawAll();
            }

            // ---- the size

            /// <summary>The old picture moves by dx and dy tiles. New places are empty.</summary>
            void Resize(int dx, int dy, int wide, int high)
            {
                if (wide < 1 || high < 1 || wide > Most || high > Most) { words.Text = "A stamp is 1 to " + Most + " tiles wide and high."; return; }
                Begin();
                var old = before;
                w = wide;
                h = high;
                for (int l = 0; l < 2; l++)
                    if (tiles[l] != null)
                        tiles[l] = Enumerable.Range(0, w * h).Select(i =>
                        {
                            int x = i % w - dx, y = i / w - dy;
                            return x >= 0 && y >= 0 && x < old.W && y < old.H ? old.Tiles[l][y * old.W + x] : Nothing;
                        }).ToArray();
                selection = Rectangle.Empty;
                End();
                DrawAll();
            }

            bool Empty(int i) { return tiles.All(t => t == null || t[i] == Nothing); }

            void Trim()
            {
                var full = Enumerable.Range(0, w * h).Where(i => !Empty(i)).ToList();
                if (full.Count == 0) { words.Text = "The whole stamp is empty."; return; }
                int left = full.Min(i => i % w), top = full.Min(i => i / w), right = full.Max(i => i % w), bottom = full.Max(i => i / w);
                Resize(-left, -top, right - left + 1, bottom - top + 1);
            }

            internal static bool AskSize(IWin32Window owner, string title, Size now, out Size size)
            {
                using (var ask = new Form { Text = title, FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(300, 104), MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false, Font = Theme.Plain })
                {
                    var wide = new NumericUpDown { Minimum = 1, Maximum = Most, Value = now.Width, Bounds = new Rectangle(12, 32, 80, 24) };
                    var high = new NumericUpDown { Minimum = 1, Maximum = Most, Value = now.Height, Bounds = new Rectangle(112, 32, 80, 24) };
                    var ok = new System.Windows.Forms.Button { Text = "OK", DialogResult = DialogResult.OK, Bounds = new Rectangle(112, 66, 84, 28) };
                    var cancel = new System.Windows.Forms.Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Bounds = new Rectangle(204, 66, 84, 28) };
                    ask.Controls.AddRange(new Control[] { new Label { Text = "Columns:", Bounds = new Rectangle(12, 10, 90, 20) }, new Label { Text = "Rows:", Bounds = new Rectangle(112, 10, 90, 20) }, wide, high, ok, cancel });
                    ask.AcceptButton = ok;
                    ask.CancelButton = cancel;
                    bool good = ask.ShowDialog(owner) == DialogResult.OK;
                    size = new Size((int)wide.Value, (int)high.Value);
                    return good;
                }
            }

            // ---- saving

            /// <summary>The stamp that is open and saved, or null.</summary>
            public string SavedName { get { return savedName; } }

            bool SaveStamp(bool asNew)
            {
                if (stroke) Release();
                var name = nameBox.Text.Trim();
                if (name == "") { words.Text = "Give the stamp a name first."; nameBox.Focus(); return false; }
                var stamp = new Stamp { Area = area, RoomIndex = room.Index, W = w, H = h, Magnet = Core.Magnet.TooLarge(w, h) == null ? magnet : "", Tiles = tiles.Select(t => t == null || t.All(i => i == Nothing) ? null : (int[])t.Clone()).ToArray() };
                if (stamp.Tiles.All(t => t == null)) { words.Text = "This stamp is empty, so there is nothing to save yet."; return false; }
                try
                {
                    stamp.Describe(room);
                    var all = Stamp.Load(folder);
                    var own = asNew ? null : savedName;
                    stamp.Name = FreeName(name, own, folder);
                    int at = own == null ? -1 : all.FindIndex(s => s.Name == own);
                    if (at >= 0) all[at] = stamp; else all.Add(stamp);
                    Stamp.Save(all, folder);
                }
                catch (Exception e)
                {
                    if (!(e is IOException) && !(e is UnauthorizedAccessException)) CrashReport.Write(e);
                    words.Text = "Not saved: " + e.Message;
                    return false;
                }
                savedName = stamp.Name;
                nameBox.Text = stamp.Name;
                dirty = false;
                Tell();
                words.Text = "Saved \"" + stamp.Name + "\". It is under \"My stamps\". What you already placed with it stays as it is.";
                if (Project.Instance != null && Project.Instance.projectPath == folder) main.StampSaved(stamp.Name);
                return true;
            }

            /// <summary>Asks about changes that are not saved. False if the window should stay as it is.</summary>
            public bool MayLeave()
            {
                if (stroke) Release();
                if (!dirty || room == null) return true;
                var answer = Ask("Save the changes to the stamp \"" + nameBox.Text + "\"?");
                if (answer == DialogResult.Yes) return SaveStamp(false);
                if (answer != DialogResult.No) return false;
                dirty = false;
                return true;
            }

            /// <summary>The question about saving. Tests put their own answer here.</summary>
            internal Func<string, DialogResult> Ask = text => MessageBox.Show(text, "Stamp editor", MessageBoxButtons.YesNoCancel);

            // ---- keys and the wheel

            protected override bool ProcessCmdKey(ref Message msg, Keys keys)
            {
                if (keys == (Keys.Control | Keys.S)) { SaveStamp(false); return true; }
                if (nameBox.Focused && keys == Keys.Enter) { ActiveControl = rest; return true; }
                if (nameBox.Focused) return base.ProcessCmdKey(ref msg, keys);
                switch (keys)
                {
                    case Keys.Control | Keys.Z: Step(false); return true;
                    case Keys.Control | Keys.Y:
                    case Keys.Control | Keys.Shift | Keys.Z: Step(true); return true;
                    case Keys.Control | Keys.C: Copy(); return true;
                    case Keys.Control | Keys.X: if (Copy()) EraseSelection(); return true;
                    case Keys.Control | Keys.V: Paste(); return true;
                    case Keys.Control | Keys.A: SelectAll(); return true;
                    case Keys.Delete: EraseSelection(); return true;
                    case Keys.Escape: pasting = false; selection = Rectangle.Empty; map.Invalidate(); return true;
                    case Keys.OemOpenBrackets: case Keys.OemCloseBrackets:
                        var all = sizes.Select(b => int.Parse(b.Text)).ToList();
                        brush = all[Math.Max(0, Math.Min(all.Count - 1, all.IndexOf(brush) + (keys == Keys.OemOpenBrackets ? -1 : 1)))];
                        Sync();
                        map.Invalidate();
                        return true;
                    case Keys.Control | Keys.Add: case Keys.Control | Keys.Oemplus: case Keys.Control | Keys.Shift | Keys.Oemplus: Zoom(map, 1); return true;
                    case Keys.Control | Keys.Subtract: case Keys.Control | Keys.OemMinus: Zoom(map, -1); return true;
                }
                return base.ProcessCmdKey(ref msg, keys);
            }

            static void Zoom(GridBoxComponent box, int way) { box.Zoom = NextZoom(box.Zoom, way); }

            /// <summary>Windows sends the wheel to the control with the focus, so it is caught here, as in the main window.</summary>
            public bool PreFilterMessage(ref Message m)
            {
                if (m.Msg != 0x20A || ActiveForm != this) return false;
                int turn = (short)((m.WParam.ToInt64() >> 16) & 0xFFFF);
                foreach (var panel in new[] { mapPanel, listPanel })
                {
                    if (!panel.ClientRectangle.Contains(panel.PointToClient(Cursor.Position))) continue;
                    if ((ModifierKeys & Keys.Control) != 0) Zoom(panel == mapPanel ? map : list, Math.Sign(turn));
                    else
                    {
                        bool side = (ModifierKeys & Keys.Shift) != 0;
                        panel.AutoScrollPosition = new Point(Math.Max(0, -panel.AutoScrollPosition.X - (side ? turn : 0)), Math.Max(0, -panel.AutoScrollPosition.Y - (side ? 0 : turn)));
                    }
                    return true;
                }
                return false;
            }
        }
    }
}
