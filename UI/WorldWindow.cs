using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Windows.Forms;
using MinishMaker.Core;
using PlacedRoom = MinishMaker.Core.WorldLayout.PlacedRoom;
using Joint = MinishMaker.Core.WorldLayout.Joint;
using Door = MinishMaker.Core.WorldLayout.Door;

namespace MinishMaker.UI
{
    /// <summary>A board for arranging the rooms of a project into one world.</summary>
    public partial class WorldWindow : Form
    {
        class Board : Panel
        {
            public Board()
            {
                DoubleBuffered = true;
                ResizeRedraw = true;
                SetStyle(ControlStyles.Selectable, true);
                TabStop = true;
            }
        }

        enum Drag { None, View, Room, Sketch, Door, Box, Lasso, Rough }

        const string Help = "Drag a room to move it. Click the line where two rooms touch to close or open it. "
            + "Drag empty space to move the view, and use the wheel to zoom. Shift + drag selects many rooms. Double-click a room to draw in it. "
            + "Right-click a spot to add a cave entrance or teleport.";

        static readonly Color[] RegionColors =
        {
            Color.FromArgb(96, 168, 88), Color.FromArgb(72, 136, 200), Color.FromArgb(208, 160, 72), Color.FromArgb(184, 96, 80),
            Color.FromArgb(144, 112, 192), Color.FromArgb(72, 168, 168), Color.FromArgb(200, 112, 160), Color.FromArgb(136, 144, 152)
        };

        readonly MainWindow main;
        readonly string folder;
        WorldLayout world;
        readonly Dictionary<string, Bitmap> pictures = new Dictionary<string, Bitmap>();
        readonly Stack<string> undo = new Stack<string>(), redo = new Stack<string>();

        readonly Board board = new Board { Dock = DockStyle.Fill, BackColor = Color.FromArgb(32, 40, 48) };
        readonly ComboBox regionBox = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top };
        readonly ListBox checks = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false, HorizontalScrollbar = true };
        readonly Label roomLabel = new Label { Dock = DockStyle.Top, Height = 48, Text = "No room selected" };
        readonly Label hint = new Label { Dock = DockStyle.Bottom, Height = 54, Padding = new Padding(6, 4, 6, 4), Text = Help };
        readonly TrackBar opacity = new TrackBar { Minimum = 0, Maximum = 100, TickFrequency = 25, Dock = DockStyle.Top };
        readonly CheckBox sketchOnTop = new CheckBox { Text = "Sketch on top of the rooms", Dock = DockStyle.Top, Height = 23 };
        readonly CheckBox moveSketch = new CheckBox { Text = "Move and scale the sketch", Dock = DockStyle.Top, Height = 23 };
        readonly CheckBox showPictures = new CheckBox { Text = "Show room pictures", Checked = true, Dock = DockStyle.Top, Height = 23 };
        readonly CheckBox showGrid = new CheckBox { Text = "Show the grid", Checked = true, Dock = DockStyle.Top, Height = 23 };
        readonly CheckBox showCaves = new CheckBox { Text = "Show caves and houses", Checked = true, Dock = DockStyle.Top, Height = 23 };
        readonly CheckBox showContents = new CheckBox { Text = "Show what original rooms have", Checked = true, Dock = DockStyle.Top, Height = 23 };
        readonly CheckBox showShrink = new CheckBox { Text = "Show shrink spots (orange diamonds)", Checked = true, Dock = DockStyle.Top, Height = 23 };
        readonly CheckBox showWalls = new CheckBox { Text = "Show bombable walls (red crosses)", Checked = true, Dock = DockStyle.Top, Height = 23 };
        readonly CheckBox showLines = new CheckBox { Text = "Keep every line showing", Checked = false, Dock = DockStyle.Top, Height = 23 };
        readonly Timer drawMore = new Timer { Interval = 15 };
        readonly Dictionary<string, WarpData[]> warps = new Dictionary<string, WarpData[]>();
        List<Joint> joints; // worked out again after a change
        readonly CheckBox showEntrances = new CheckBox { Text = "Show entrances (purple)", Checked = true, Dock = DockStyle.Top, Height = 23 };
        readonly CheckBox showOriginal = new CheckBox { Text = "Show the original game's warps", Checked = true, Dock = DockStyle.Top, Height = 23 };

        double zoom = 4, viewX, viewY; // screen pixels per tile, and the tile at the top left
        PlacedRoom selected;
        Bitmap sketch;
        Drag drag;
        Point downAt, lastAt;
        int grabX, grabY;
        string beforeDrag;
        bool filling, dirty, fitted;
        Door pending; // an entrance that still needs its other end
        Door dragDoor;
        PointF? shown; // the spot that "Show the other end" went to, circled until the next click
        bool dragFar;
        Point mouse;

        public WorldWindow(MainWindow main, string projectFolder)
        {
            this.main = main;
            folder = projectFolder;
            world = WorldLayout.Load(folder);
            Thing.World = () => world;
            Text = "World";
            ClientSize = new Size(1240, 720);
            MinimumSize = new Size(640, 420);
            StartPosition = FormStartPosition.CenterParent;
            KeyPreview = true;

            SetUpLook();

            board.Paint += (s, e) =>
            {
                try { Draw(e.Graphics, viewX, viewY, zoom, board.ClientSize, true); main.FollowBoard(SketchState()); }
                catch (Exception ex)
                {
                    // A drawing problem must never take the program down, or your work with it.
                    CrashReport.Write(ex);
                    hint.Text = "Part of the board could not be drawn: " + ex.Message + " The details are in " + CrashReport.FileName + ".";
                }
            };
            board.MouseDown += BoardDown;
            board.MouseMove += BoardMove;
            board.MouseUp += BoardUp;
            board.MouseWheel += BoardWheel;
            board.MouseDoubleClick += BoardDoubleClick;
            showPictures.CheckedChanged += (s, e) => board.Invalidate();
            showEntrances.CheckedChanged += (s, e) => board.Invalidate();
            showOriginal.CheckedChanged += (s, e) => board.Invalidate();
            showWalls.CheckedChanged += (s, e) => board.Invalidate();
            showShrink.CheckedChanged += (s, e) => board.Invalidate();
            showGrid.CheckedChanged += (s, e) => board.Invalidate();
            showContents.CheckedChanged += (s, e) => board.Invalidate();
            showLines.CheckedChanged += (s, e) => board.Invalidate();
            showCaves.CheckedChanged += (s, e) =>
            {
                group.RemoveWhere(id => { var q = world.Find(id); return q == null || !Visible(q); });
                if (selected != null && !Visible(selected)) Select(Group().LastOrDefault());
                FitView();
            };
            drawMore.Tick += (s, e) => { drawMore.Stop(); board.Invalidate(); };
            sketchOnTop.CheckedChanged += (s, e) =>
            {
                if (world.SketchOnTop == sketchOnTop.Checked) return;
                world.SketchOnTop = sketchOnTop.Checked;
                dirty = true;
                if (sketch == null) hint.Text = "Press Load sketch to pick a picture first.";
                board.Invalidate();
            };
            opacity.Scroll += (s, e) => { world.SketchOpacity = opacity.Value; dirty = true; board.Invalidate(); };
            regionBox.SelectedIndexChanged += (s, e) => Try(PickRegion);
            checks.SelectedIndexChanged += (s, e) =>
            {
                var note = checks.SelectedItem as Note;
                if (note == null || note.Room == null) return;
                if (note.Spot != null) ShowSpot(note.Room, note.Spot.Value.X, note.Spot.Value.Y, note.Text);
                else { Select(note.Room); CenterOn(note.Room); }
            };
            KeyDown += (s, e) => { if (!Docked) Keys_(s, e); };
            Shown += (s, e) => { if (!fitted) FitView(); };
            FormClosing += (s, e) =>
            {
                if (!dirty) return;
                var answer = MessageBox.Show(this, "Save the changes to your world?", "World", MessageBoxButtons.YesNoCancel);
                if (answer == DialogResult.Cancel) e.Cancel = true;
                else if (answer == DialogResult.Yes) Try(SaveWorld);
            };
            LoadSketchPicture();
            RefreshRooms();
        }

        class Note
        {
            public string Text;
            public PlacedRoom Room;
            public Point? Spot; // the tile in the room
            public override string ToString() { return Text; }
        }

        static Label Heading(string text)
        {
            return new Label { Text = text, Dock = DockStyle.Top, Height = 26, TextAlign = ContentAlignment.BottomLeft, Font = Theme.Bold };
        }

        void Try(Action act)
        {
            try { act(); }
            catch (Exception ex) { CrashReport.Write(ex); MessageBox.Show(this, ex.Message, "World", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }

        // ---- the rooms

        string NameOf(PlacedRoom r)
        {
            string name;
            return Project.Instance.roomNames.TryGetValue(Tuple.Create(r.Area, r.Room), out name) && name.Trim(' ', '-') != "" ? name : "Room " + r.Id;
        }

        /// <summary>Reads the sizes again, since rooms can be resized in the main window.</summary>
        void RefreshRooms()
        {
            foreach (var r in world.Rooms)
            {
                var room = Loaded(r.Area, r.Room);
                if (room == null || (room.roomSize.X == r.W && room.roomSize.Y == r.H)) continue;
                r.W = room.roomSize.X;
                r.H = room.roomSize.Y;
                dirty = true;
            }
            Changed();
        }

        static Room Loaded(int area, int index)
        {
            try
            {
                var room = MapManager.Instance.FindRoom(area, index);
                if (!room.Loaded) room.LoadRoom(area);
                return room;
            }
            catch (Exception) { return null; }
        }

        bool Visible(PlacedRoom r) { return showCaves.Checked || Overworld.Contains(r.Area); }

        bool Visible(Door d)
        {
            if (!d.Ring && !showEntrances.Checked) return false;
            if (showCaves.Checked) return true;
            PlacedRoom a = world.Find(d.From), b = world.Find(d.To);
            return a != null && b != null && Visible(a) && Visible(b);
        }

        List<Joint> Joints() { return joints ?? (joints = world.Joints()); }

        Bitmap Picture(PlacedRoom r)
        {
            Bitmap small;
            if (Seen.TryGetValue(r.Id, out small)) return small;
            if (main.OriginalOn)
            {
                try { small = ROM.Instance.IsNew(r.Area, r.Room) ? null : OriginalPicture(r); }
                catch (Exception) { small = null; }
                return originalPictures[r.Id] = small;
            }
            try
            {
                Bitmap[] layers;
                var room = Loaded(r.Area, r.Room);
                using (room.InPhase(1)) layers = room.DrawRoom(r.Area, true, true);
                small = new Bitmap(r.W * 8, r.H * 8);
                using (var g = Graphics.FromImage(small))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    g.DrawImage(layers[1], new Rectangle(Point.Empty, small.Size));
                    g.DrawImage(layers[0], new Rectangle(Point.Empty, small.Size));
                }
                layers[0].Dispose();
                layers[1].Dispose();
            }
            catch (Exception) { small = null; }
            pictures[r.Id] = small;
            return small;
        }

        /// <summary>The room that was just edited in the main window gets a new picture and size.</summary>
        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            CameToFront();
        }

        /// <summary>The same for the tab in the main window.</summary>
        internal void CameToFront()
        {
            if (MainWindow.currentRoom != null)
                ForgetTints();
            if (MainWindow.currentRoom != null)
                pictures.Remove(MainWindow.currentArea.ToString("X2") + "-" + MainWindow.currentRoom.Index.ToString("X2"));
            warps.Clear();
            ForgetOriginals(); // a room may have another size now
            WalkIsOld();
            shrinks.Clear();
            walls.Clear();
            RefreshRooms();
            if (Docked) FitOnce();
        }

        public void AddOpenRoom()
        {
            if (MainWindow.currentRoom == null)
                throw new InvalidOperationException("Open a room in the main window first, then add it here.");
            AddRoom(MainWindow.currentArea, MainWindow.currentRoom.Index);
        }

        /// <summary>Puts a room on the board, with its middle at this tile or else beside the rest.</summary>
        public void AddRoom(int area, int index, Point? at = null)
        {
            var size = Loaded(area, index).roomSize;
            var r = new PlacedRoom { Area = area, Room = index, W = size.X, H = size.Y };
            var old = world.Find(r.Id);
            if (old != null)
            {
                Select(old);
                CenterOn(old);
                hint.Text = NameOf(old) + " is already on the board. Each room can be used once.";
                return;
            }
            Remember();
            if (at != null) { r.X = at.Value.X - r.W / 2; r.Y = at.Value.Y - r.H / 2; }
            else if (world.Rooms.Count > 0) // beside the rest, so that nothing overlaps
            {
                r.X = world.Rooms.Max(o => o.X + o.W) + 6;
                r.Y = world.Rooms.Min(o => o.Y);
            }
            if (world.Rooms.Count == 0)
            {
                world.StartId = r.Id;
                world.StartX = r.W / 2;
                world.StartY = r.H / 2;
            }
            world.Rooms.Add(r);
            Select(r);
            Changed();
            if (at == null) FitView();
        }

        /// <summary>The overworld areas. Where each room goes, its size and its name are read from the ROM and the project.</summary>
        static readonly int[] Overworld = { 0x00, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x09, 0x0A, 0x0B, 0x1A };

        public void AddOriginalWorld()
        {
            Cursor = Cursors.WaitCursor;
            try
            {
                Remember();
                int added = PlaceOverworld();
                if (added == 0) undo.Pop();
                else
                {
                    Changed();
                    FitView();
                }
                hint.Text = added == 0 ? "The whole original world is already on the board."
                    : added + " rooms added from your ROM. Move, redraw or remove any of them. Characters, enemies and story events do not come along.";
            }
            finally { Cursor = Cursors.Default; }
        }

        int PlaceOverworld()
        {
            var found = new List<PlacedRoom>();
            foreach (var area in MapManager.Instance.MapAreas.Where(a => Overworld.Contains(a.Index)))
                foreach (var room in area.Rooms)
                {
                    if (ROM.Instance.IsNew(area.Index, room.Index) || Loaded(area.Index, room.Index) == null) continue;
                    var r = AsInGame(area.Index, room);
                    // Side rooms that are kept elsewhere on the original grid overlap the overworld.
                    if (r.W < 1 || r.H < 1 || r.Y >= 198 || found.Any(o => o.Bounds.IntersectsWith(r.Bounds))) continue;
                    found.Add(r);
                }
            var fresh = found.Where(r => world.Find(r.Id) == null).ToList();
            if (fresh.Count == 0) return 0;
            int shift = world.Rooms.Count == 0 ? 0 : world.Rooms.Max(o => o.X + o.W) + 12 - fresh.Min(r => r.X);
            foreach (var r in fresh)
            {
                string name;
                if (!Project.Instance.roomNames.TryGetValue(Tuple.Create(r.Area, -1), out name) || name == "") name = "Area " + r.Area.ToString("X2");
                if (world.Regions.All(g => g.Name != name))
                    world.Regions.Add(new WorldLayout.Region { Name = name, Color = RegionColors[world.Regions.Count % RegionColors.Length] });
                r.Region = name;
                r.X += shift;
                world.Rooms.Add(r);
            }
            var home = world.Find("03-01");
            if (world.StartRoom == null && home != null)
            {
                world.StartId = home.Id;
                world.StartX = home.W / 2;
                world.StartY = home.H / 2;
            }
            return fresh.Count;
        }

        static PlacedRoom AsInGame(int area, Room room)
        {
            var at = room.GetMapRect(area);
            return new PlacedRoom { Area = area, Room = room.Index, X = at.X, Y = at.Y, W = room.roomSize.X, H = room.roomSize.Y };
        }

        // ---- everything at once

        /// <summary>Puts every room of the ROM on the board and turns the original warps into entrances. What is there stays as it is.</summary>
        public void OpenEverything()
        {
            Cursor = Cursors.WaitCursor;
            try
            {
                Remember();
                int rooms = world.Rooms.Count, doors = world.Doors.Count;
                PlaceOverworld();
                PlaceTheRest();
                LinkOriginalWarps();
                rooms = world.Rooms.Count - rooms;
                doors = world.Doors.Count - doors;
                if (rooms + doors == 0)
                {
                    undo.Pop();
                    hint.Text = "Everything is already on the board.";
                    return;
                }
                showLines.Checked = false;
                showCaves.Checked = true;
                Changed();
                FitView();
                hint.Text = rooms + " rooms and " + doors + " entrances added. Click a room to see where its entrances lead. "
                    + "Untick \"Show caves and houses\" to work on the overworld alone. Undo takes it all off again.";
            }
            finally { Cursor = Cursors.Default; }
        }

        void PlaceTheRest()
        {
            var groups = new List<List<PlacedRoom>>();
            foreach (var area in MapManager.Instance.MapAreas)
            {
                var left = new List<PlacedRoom>();
                foreach (var room in area.Rooms)
                {
                    if (world.Find(area.Index.ToString("X2") + "-" + room.Index.ToString("X2")) != null || Loaded(area.Index, room.Index) == null) continue;
                    var r = AsInGame(area.Index, room);
                    var name = NameOf(r);
                    if (r.W < 1 || r.H < 1 || name.StartsWith("UNUSED") || name.Contains("BROKEN")) continue;
                    left.Add(r);
                }
                // Rooms that touch in the game, such as the rooms of a dungeon floor, stay together.
                while (left.Count > 0)
                {
                    var group = new List<PlacedRoom> { left[0] };
                    left.RemoveAt(0);
                    for (int i = 0; i < group.Count; i++)
                        foreach (var o in left.Where(o => Touch(group[i], o)).ToList())
                            if (!group.Any(q => q.Bounds.IntersectsWith(o.Bounds))) { group.Add(o); left.Remove(o); }
                    groups.Add(group);
                }
            }
            // Outward from the rooms on the board, so that each group lands near the entrance that leads to it.
            var next = new Queue<PlacedRoom>(world.Rooms);
            var taken = world.Rooms.Select(r => r.Bounds).ToList();
            var center = taken.Aggregate(Rectangle.Union);
            var middle = new Point(center.X + center.Width / 2, center.Y + center.Height / 2);
            while (groups.Count > 0)
            {
                if (next.Count == 0) // only reached by the story, or not at all
                {
                    var g = groups[0];
                    var kin = world.Rooms.LastOrDefault(r => r.Area == g[0].Area);
                    PlaceGroup(g, kin != null ? new Point(kin.X, kin.Y) : middle, kin == null ? "" : kin.Region, taken);
                    groups.Remove(g);
                    foreach (var r in g) next.Enqueue(r);
                    continue;
                }
                var from = next.Dequeue();
                foreach (var w in Warps(from))
                {
                    var g = groups.FirstOrDefault(q => q.Any(r => r.Area == w.destArea && r.Room == w.destRoom));
                    if (g == null) continue;
                    var at = w.warpType == 1 ? new Point(w.warpXPixel / 16, w.warpYPixel / 16) : BorderSpot(from, w.warpVar);
                    PlaceGroup(g, new Point(from.X + at.X, from.Y + at.Y), from.Region, taken);
                    groups.Remove(g);
                    foreach (var r in g) next.Enqueue(r);
                }
            }
        }

        static bool Touch(PlacedRoom a, PlacedRoom b)
        {
            bool beside = (a.X + a.W == b.X || b.X + b.W == a.X) && a.Y < b.Y + b.H && b.Y < a.Y + a.H;
            bool below = (a.Y + a.H == b.Y || b.Y + b.H == a.Y) && a.X < b.X + b.W && b.X < a.X + a.W;
            return beside || below;
        }

        /// <summary>Finds the free spot closest to a point, with some room around it.</summary>
        void PlaceGroup(List<PlacedRoom> group, Point near, string region, List<Rectangle> taken)
        {
            const int Gap = 6;
            var box = group.Select(r => r.Bounds).Aggregate(Rectangle.Union);
            int cx = near.X - box.Width / 2, cy = near.Y - box.Height / 2;
            var spots = new List<Point> { new Point(cx, cy) };
            foreach (var t in taken)
            {
                int[] xs = { t.Left - box.Width - Gap, t.Right + Gap }, ys = { t.Top - box.Height - Gap, t.Bottom + Gap };
                foreach (var x in xs) foreach (var y in new[] { cy, t.Top, t.Bottom - box.Height, ys[0], ys[1] }) spots.Add(new Point(x, y));
                foreach (var y in ys) foreach (var x in new[] { cx, t.Left, t.Right - box.Width }) spots.Add(new Point(x, y));
            }
            Func<Point, long> far = p => (long)(p.X - cx) * (p.X - cx) + (long)(p.Y - cy) * (p.Y - cy) * 3; // rather wide than tall
            var best = spots.OrderBy(far).First(p =>
            {
                var room = new Rectangle(p.X - Gap + 1, p.Y - Gap + 1, box.Width + 2 * Gap - 2, box.Height + 2 * Gap - 2);
                return !taken.Any(t => t.IntersectsWith(room));
            });
            foreach (var r in group)
            {
                r.X += best.X - box.X;
                r.Y += best.Y - box.Y;
                r.Region = region;
                world.Rooms.Add(r);
            }
            taken.Add(new Rectangle(best, box.Size));
        }

        /// <summary>The middle of the part of a room's edge that a border warp covers, as a tile in the room.</summary>
        static Point BorderSpot(PlacedRoom r, int shape)
        {
            Func<int, int, int> along = (bits, size) => bits == 1 ? size / 4 : bits == 2 ? size * 3 / 4 : size / 2;
            if ((shape & 0x03) != 0) return new Point(along(shape & 3, r.W), 1);
            if ((shape & 0x0C) != 0) return new Point(r.W - 2, along(shape >> 2 & 3, r.H));
            if ((shape & 0x30) != 0) return new Point(along(shape >> 4 & 3, r.W), r.H - 2);
            return new Point(1, along(shape >> 6 & 3, r.H));
        }

        class Way
        {
            public PlacedRoom A, B;
            public WarpData W;
            public bool Used;
            public Point? Lands; // null if the game keeps Link's own column or row
            public Point Spot;
        }

        void LinkOriginalWarps()
        {
            var ways = new List<Way>();
            foreach (var r in world.Rooms)
                foreach (var w in Warps(r))
                {
                    var to = world.Find(w.destArea.ToString("X2") + "-" + w.destRoom.ToString("X2"));
                    if (to == null || (w.warpType != 1 && Touch(r, to))) continue; // rooms that touch need no entrance
                    var way = new Way { A = r, B = to, W = w };
                    var land = new Point(w.destXPixel / 16, w.destYPixel / 16);
                    if (land.X < to.W && land.Y < to.H) way.Lands = land;
                    ways.Add(way);
                }
            foreach (var w in ways) w.Spot = w.W.warpType == 1 ? new Point(w.W.warpXPixel / 16, w.W.warpYPixel / 16) : BorderSpot(w.A, w.W.warpVar);
            var used = new HashSet<string>();
            foreach (var d in world.Doors) { used.Add(Key(d.From, d.FromX, d.FromY)); used.Add(Key(d.To, d.ToX, d.ToY)); }
            var back = ways.ToLookup(w => w.A.Id + w.B.Id);
            Func<Point?, Point, int> apart = (p, q) => p == null ? 0 : Math.Abs(p.Value.X - q.X) + Math.Abs(p.Value.Y - q.Y);
            // Doors with a spot of their own first: they say best where a border leads.
            foreach (var w in ways.OrderBy(w => w.W.warpType == 1 ? 0 : 1))
            {
                if (w.Used) continue;
                w.Used = true;
                var pair = back[w.B.Id + w.A.Id].Where(v => v != w && !v.Used)
                    .Select(v => new { v, off = (v.W.warpType == 1 ? apart(w.Lands, v.Spot) : 0) + (w.W.warpType == 1 ? apart(v.Lands, w.Spot) : 0) })
                    .OrderBy(q => q.off).FirstOrDefault(q => q.off <= 12);
                Point from = w.Spot, to = w.Lands ?? new Point(Math.Min(w.Spot.X, w.B.W - 1), Math.Min(w.Spot.Y, w.B.H - 1));
                if (pair != null)
                {
                    pair.v.Used = true;
                    if (w.W.warpType != 1 && pair.v.Lands != null) from = pair.v.Lands.Value;
                    if (pair.v.W.warpType == 1) to = pair.v.Spot;
                }
                if (from.X >= w.A.W || from.Y >= w.A.H || to.X >= w.B.W || to.Y >= w.B.H || !used.Add(Key(w.A.Id, from.X, from.Y))) continue;
                world.Doors.Add(new Door
                {
                    From = w.A.Id, FromX = from.X, FromY = from.Y, To = w.B.Id, ToX = to.X, ToY = to.Y,
                    TwoWay = pair != null && used.Add(Key(w.B.Id, to.X, to.Y))
                });
            }
        }

        static string Key(string room, int x, int y) { return room + " " + x + " " + y; }

        void Select(PlacedRoom r)
        {
            selected = r;
            if (r == null || !group.Contains(r.Id)) group.Clear();
            if (r != null) group.Add(r.Id);
            group.RemoveWhere(id => world.Find(id) == null);
            roomLabel.Text = r == null ? "No room selected"
                : group.Count > 1 ? group.Count + " rooms selected\nThe region below is set for all of them"
                : NameOf(r) + "\n" + r.W + " by " + r.H + " tiles, number " + r.Id + (r.Id == world.StartId ? "\nThe game starts here" : "");
            filling = true;
            regionBox.Items.Clear();
            regionBox.Items.Add("No region");
            foreach (var g in world.Regions) regionBox.Items.Add(g.Name);
            regionBox.SelectedIndex = r == null ? 0 : Math.Max(0, regionBox.Items.IndexOf(r.Region));
            regionBox.Enabled = r != null;
            filling = false;
            board.Invalidate();
        }

        void PickRegion()
        {
            if (filling || selected == null) return;
            Remember();
            var region = regionBox.SelectedIndex <= 0 ? "" : (string)regionBox.SelectedItem;
            foreach (var r in Group()) r.Region = region;
            Changed();
        }

        void NewRegion()
        {
            var name = Ask("New region", "Name of the region:", "");
            if (name == null) return;
            if (world.Regions.Any(g => g.Name == name)) throw new InvalidOperationException("There is already a region called " + name + ".");
            Remember();
            world.Regions.Add(new WorldLayout.Region { Name = name, Color = RegionColors[world.Regions.Count % RegionColors.Length] });
            foreach (var r in Group()) r.Region = name;
            Changed();
        }

        internal string Ask(string title, string question, string text, IWin32Window owner = null)
        {
            using (var f = new Form { Text = title, ClientSize = new Size(340, 104), FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, MaximizeBox = false })
            {
                var box = new TextBox { Left = 12, Top = 34, Width = 316, Text = text, MaxLength = 40 };
                var ok = new Button { Text = "OK", Left = 172, Top = 68, DialogResult = DialogResult.OK };
                var no = new Button { Text = "Cancel", Left = 253, Top = 68, DialogResult = DialogResult.Cancel };
                f.Controls.AddRange(new Control[] { new Label { Text = question, Left = 12, Top = 12, AutoSize = true }, box, ok, no });
                f.AcceptButton = ok;
                f.CancelButton = no;
                var answer = f.ShowDialog(owner ?? this) == DialogResult.OK ? box.Text.Replace("|", "/").Trim() : "";
                return answer == "" ? null : answer;
            }
        }

        // ---- undo and saving

        void Remember(string state = null)
        {
            undo.Push(state ?? world.ToString());
            // Many redrawn sprites make a world large, so the oldest steps go before they fill the memory.
            if (undo.Count > 60 && undo.Sum(s => (long)s.Length) > 100000000)
            {
                var newest = undo.Take(undo.Count / 2).Reverse().ToList();
                undo.Clear();
                foreach (var s in newest) undo.Push(s);
            }
            redo.Clear();
            lastEdit = null;
        }

        void Step(Stack<string> from, Stack<string> to)
        {
            if (from.Count == 0) return;
            to.Push(world.ToString());
            lastEdit = null;
            var path = world.SketchPath;
            int was = world.Fills;
            int next = world.NextSpot;
            world = WorldLayout.Parse(from.Pop());
            world.NextSpot = Math.Max(next, world.NextSpot); // the number of a spot that is gone is never used again
            StepFills(was);
            pending = null;
            if (world.SketchPath != path) LoadSketchPicture();
            selected = selected == null ? null : world.Find(selected.Id);
            RefreshRooms();
        }

        void Changed()
        {
            ItemSpots.GiveNumbers(world);
            CheckAgain();
            main.ShowDetails();
            main.ShowSprites();
        }

        void CheckAgain()
        {
            joints = null;
            main.SyncPhase();
            if (undo.Count > 0 || redo.Count > 0) dirty = true;
            Text = "World" + (dirty ? " (not saved)" : "");
            var notes = world.Check(NameOf).Select(n => (object)new Note { Text = n.Key, Room = n.Value }).ToList();
            GroupsChanged();
            AddWalk(notes);
            AddGroupNotes(notes);
            if (notes.Count == 0) notes.Add(world.Rooms.Count == 0 ? "Add your first room to begin." : "Everything connects.");
            else if (notes.Count > 20) notes.Insert(0, notes.Count + " notes. Click one to go to its room.");
            checks.BeginUpdate();
            checks.Items.Clear();
            checks.Items.AddRange(notes.ToArray());
            checks.EndUpdate();
            opacity.Value = Math.Max(0, Math.Min(100, world.SketchOpacity));
            sketchOnTop.Checked = world.SketchOnTop;
            Select(selected);
        }

        public void SaveWorld()
        {
            main.FinishDetails();
            world.Save(folder);
            dirty = false;
            Text = "World";
            hint.Text = "Saved.";
        }

        /// <summary>For when the project behind it was replaced.</summary>
        public void CloseWithoutSaving() { dirty = false; Close(); }

        public void SaveIfChanged() { if (dirty || world.NewSpots) SaveWorld(); }

        public string PackTo(string path)
        {
            SaveWorld();
            main.SaveQuietly();
            var files = new List<string>();
            var areas = Path.Combine(folder, "Areas");
            if (Directory.Exists(areas)) files.AddRange(Directory.GetFiles(areas, "*Dat.bin", SearchOption.AllDirectories));
            if (File.Exists(path)) File.Delete(path);
            using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
            {
                zip.CreateEntryFromFile(Path.Combine(folder, WorldLayout.FileName), WorldLayout.FileName);
                var spots = Path.Combine(folder, ChestSpots.FileName);
                if (File.Exists(spots)) zip.CreateEntryFromFile(spots, ChestSpots.FileName);
                foreach (var f in files)
                    zip.CreateEntryFromFile(f, f.Substring(folder.Length).TrimStart('\\', '/').Replace('\\', '/'));
            }
            return files.Count + " room files packed. The ROM is not in the zip.";
        }

        internal void Pack()
        {
            var path = Path.Combine(folder, "world.zip");
            var said = PackTo(path);
            hint.Text = said + " Send this file: " + path;
            MessageBox.Show(this, said + "\n\nSend this file:\n" + path, "World");
        }

        void SavePicture()
        {
            if (world.Rooms.Count == 0 && world.Rough.Count == 0) return;
            using (var d = new SaveFileDialog { Filter = "PNG picture|*.png", FileName = "world.png" })
                if (d.ShowDialog(this) == DialogResult.OK) PictureTo(d.FileName);
        }

        public void PictureTo(string path)
        {
            var all = Extent();
            double scale = Math.Min(4, 4000.0 / Math.Max(all.Width + 4, all.Height + 4));
            using (var b = new Bitmap((int)((all.Width + 4) * scale), (int)((all.Height + 4) * scale)))
            {
                using (var g = Graphics.FromImage(b))
                {
                    g.Clear(board.BackColor);
                    Draw(g, all.X - 2, all.Y - 2, scale, b.Size, false);
                }
                b.Save(path, System.Drawing.Imaging.ImageFormat.Png);
            }
        }

        // ---- entrances and warps

        const string PickEnd = "Now click where it leads, in any room on the board. You can zoom and move the view first. Esc cancels.";

        /// <summary>Where one end of an entrance is, in world tiles, or null if its room is gone.</summary>
        PointF? EndOf(Door d, bool far)
        {
            var r = world.Find(far ? d.To : d.From);
            if (r == null) return null;
            return new PointF(r.X + (far ? d.ToX : d.FromX) + 0.5f, r.Y + (far ? d.ToY : d.FromY) + 0.5f);
        }

        bool Near(PointF? tile, Point p)
        {
            if (tile == null) return false;
            double reach = Math.Max(9, zoom / 2);
            return Math.Abs((tile.Value.X - viewX) * zoom - p.X) <= reach && Math.Abs((tile.Value.Y - viewY) * zoom - p.Y) <= reach;
        }

        Door DoorAt(Point p, out bool far)
        {
            foreach (var d in Enumerable.Reverse(world.Doors))
            {
                if (!Visible(d)) continue;
                far = Near(EndOf(d, true), p);
                if (far || Near(EndOf(d, false), p)) return d;
            }
            far = false;
            return null;
        }

        static string Kind(Door d) { return d.Ring ? "beam ring " : "entrance "; }

        void PutCap(PlacedRoom r, Point tile)
        {
            Remember();
            world.CapId = r.Id;
            world.CapX = tile.X - r.X;
            world.CapY = tile.Y - r.Y;
            hint.Text = "The hat is in " + NameOf(r) + ". Link starts without it, and finding it unlocks climbing and the menu.";
            Changed();
        }

        void BeginDoor(PlacedRoom r, Point tile, bool ring = false)
        {
            if (!ring) showEntrances.Checked = true; // so that the new one can be seen
            pending = new Door { Ring = ring, From = r.Id, FromX = tile.X - r.X, FromY = tile.Y - r.Y };
            hint.Text = PickEnd;
            board.Invalidate();
        }

        void FinishDoor(PlacedRoom r, Point tile)
        {
            if (r == null)
            {
                hint.Text = "That spot is not in a room. " + PickEnd;
                return;
            }
            var d = pending;
            d.To = r.Id;
            d.ToX = tile.X - r.X;
            d.ToY = tile.Y - r.Y;
            if (d.From == d.To && d.FromX == d.ToX && d.FromY == d.ToY)
            {
                hint.Text = "Both ends can't be on the same tile. " + PickEnd;
                return;
            }
            pending = null;
            Remember();
            world.Doors.Add(d);
            hint.Text = (d.Ring ? "Beam ring " : "Entrance ") + world.Doors.Count + " leads from " + NameOf(world.Find(d.From)) + " to " + NameOf(r)
                + " and back. Drag either end to move it, or right-click it for more.";
            Changed();
        }

        void CancelDoor()
        {
            pending = null;
            hint.Text = Help;
            board.Invalidate();
        }

        /// <summary>The warps on a spot of each room, the way they are in the Warp editor.</summary>
        IEnumerable<WarpData> OriginalWarps(PlacedRoom r)
        {
            return Warps(r).Where(w => w.warpType == 1 && w.warpXPixel / 16 < r.W && w.warpYPixel / 16 < r.H);
        }

        /// <summary>The warps of a room: kind 1 is a spot, and kind 0 is a stretch of the room's edge.</summary>
        WarpData[] Warps(PlacedRoom r)
        {
            WarpData[] found;
            if (warps.TryGetValue(r.Id, out found)) return found;
            var room = Loaded(r.Area, r.Room);
            return warps[r.Id] = room == null ? new WarpData[0] : room.GetWarpData().TakeWhile(w => w.warpType <= 1).ToArray();
        }

        public class ShrinkSpot
        {
            public int X, Y; // pixels in the room
            public string Kind;
        }

        readonly Dictionary<string, List<ShrinkSpot>> shrinks = new Dictionary<string, List<ShrinkSpot>>();

        /// <summary>The spots where Link can shrink, from the room's entity lists.</summary>
        List<ShrinkSpot> ShrinkSpots(PlacedRoom r)
        {
            List<ShrinkSpot> found;
            if (shrinks.TryGetValue(r.Id, out found)) return found;
            found = shrinks[r.Id] = new List<ShrinkSpot>();
            var room = Loaded(r.Area, r.Room);
            if (room == null) return found;
            Action<int, int, int, int, int> add = (type, id, form, x, y) =>
            {
                // Manager 3 is a portal, and object 0x38 is a pot that works as one.
                bool portal = (type & 15) == 9 && id == 3, pot = (type & 15) == 6 && id == 0x38;
                if ((!portal && !pot) || found.Any(s => s.X == x && s.Y == y)) return;
                found.Add(new ShrinkSpot { X = x, Y = y, Kind = pot ? "a pot" : form == 0 ? "a tree stump" : form == 1 ? "a rock" : form == 3 ? "a dungeon portal" : "a portal" });
            };
            foreach (var list in new[] { room.GetList1Data(), room.GetList2Data(), room.GetList3Data() })
                foreach (var o in list) add(o.objectType, o.objectId, o.d1item, o.pixelX, o.pixelY);
            if (r.Area == 6 && r.Room == 0) // the peak's list is loaded by the game's code, not by the room
            {
                var rom = ROM.Instance.reader;
                for (int at = 0xFACB8; rom.ReadByte(at) != 0xFF && at < 0xFAD38; at += 16)
                    add(rom.ReadByte(at), rom.ReadByte(at + 2), rom.ReadByte(at + 3), rom.ReadUInt16(at + 8), rom.ReadUInt16(at + 10));
            }
            return found;
        }

        IEnumerable<KeyValuePair<PointF, ShrinkSpot>> ShownShrinkSpots()
        {
            if (!showShrink.Checked) yield break;
            foreach (var r in world.Rooms.Where(Visible))
                foreach (var s in ShrinkSpots(r))
                    if (s.X < r.W * 16 && s.Y < r.H * 16)
                        yield return new KeyValuePair<PointF, ShrinkSpot>(new PointF(r.X + s.X / 16f, r.Y + s.Y / 16f), s);
        }

        readonly Dictionary<string, List<Point>> walls = new Dictionary<string, List<Point>>();

        /// <summary>The middle of each bombable wall, in tiles on the board.</summary>
        IEnumerable<PointF> ShownWalls()
        {
            if (!showWalls.Checked) yield break;
            foreach (var r in world.Rooms.Where(Visible))
            {
                List<Point> found;
                if (!walls.TryGetValue(r.Id, out found))
                {
                    var room = Loaded(r.Area, r.Room);
                    walls[r.Id] = found = room == null ? new List<Point>() : BombWalls.In(room);
                }
                foreach (var w in found) yield return new PointF(r.X + w.X + .5f, r.Y + w.Y + .5f);
            }
        }

        void DrawShrinkSpots(Graphics g, Func<double, double, PointF> at, double z)
        {
            float d = z >= 1.5 ? 8 : 5;
            using (var fill = new SolidBrush(Color.FromArgb(255, 144, 32)))
                foreach (var s in ShownShrinkSpots())
                {
                    var p = at(s.Key.X, s.Key.Y);
                    var shape = new[] { new PointF(p.X, p.Y - d), new PointF(p.X + d, p.Y), new PointF(p.X, p.Y + d), new PointF(p.X - d, p.Y) };
                    g.FillPolygon(fill, shape);
                    g.DrawPolygon(Pens.Black, shape);
                }
        }

        WarpData? OriginalAt(Point p, out PlacedRoom room)
        {
            room = null;
            if (!showOriginal.Checked) return null;
            foreach (var r in world.Rooms.Where(Visible))
                foreach (var w in OriginalWarps(r))
                    if (Near(new PointF(r.X + w.warpXPixel / 16f, r.Y + w.warpYPixel / 16f), p)) { room = r; return w; }
            return null;
        }

        string NameOf(WarpData w) { return NameOf(new PlacedRoom { Area = w.destArea, Room = w.destRoom }); }

        /// <summary>Turns a warp of the original game into an entrance here, and brings in the room it leads to.</summary>
        void UseOriginal(PlacedRoom r, WarpData w)
        {
            var to = new PlacedRoom { Area = w.destArea, Room = w.destRoom };
            if (Loaded(to.Area, to.Room) == null) throw new InvalidOperationException("The room that this leads to can't be opened.");
            if (world.Find(to.Id) == null) AddRoom(to.Area, to.Room);
            to = world.Find(to.Id);
            showEntrances.Checked = true;
            Remember();
            world.Doors.Add(new Door
            {
                From = r.Id, FromX = w.warpXPixel / 16, FromY = w.warpYPixel / 16, To = to.Id,
                ToX = Math.Min(to.W - 1, w.destXPixel / 16), ToY = Math.Min(to.H - 1, w.destYPixel / 16)
            });
            hint.Text = "Entrance " + world.Doors.Count + " now leads to " + NameOf(to) + " and back.";
            Changed();
        }

        /// <summary>
        /// A line with an arrow at its end, or at both ends. Windows can fail with "out of memory" on dashed or capped lines
        /// that are very short or reach far outside the picture, so the line is cut to the view and the arrows are plain shapes.
        /// </summary>
        static void DrawLink(Graphics g, Pen pen, PointF a, PointF b, bool both)
        {
            float dx = b.X - a.X, dy = b.Y - a.Y, length = (float)Math.Sqrt(dx * dx + dy * dy);
            if (!(length >= 2)) return;
            var view = g.VisibleClipBounds;
            view.Inflate(40, 40);
            float from = 0, to = 1;
            foreach (var edge in new[] { new PointF(-dx, a.X - view.Left), new PointF(dx, view.Right - a.X),
                new PointF(-dy, a.Y - view.Top), new PointF(dy, view.Bottom - a.Y) })
            {
                if (edge.X == 0)
                {
                    if (edge.Y < 0) return;
                }
                else if (edge.X < 0) from = Math.Max(from, edge.Y / edge.X);
                else to = Math.Min(to, edge.Y / edge.X);
            }
            if ((to - from) * length < 1) return;
            g.DrawLine(pen, a.X + dx * from, a.Y + dy * from, a.X + dx * to, a.Y + dy * to);
            float ux = dx / length, uy = dy / length, size = 4 + pen.Width * 2;
            using (var fill = new SolidBrush(pen.Color))
            {
                Action<PointF, float> head = (p, way) => g.FillPolygon(fill, new[]
                {
                    new PointF(p.X + ux * way * 2, p.Y + uy * way * 2),
                    new PointF(p.X - ux * way * size - uy * size / 2, p.Y - uy * way * size + ux * size / 2),
                    new PointF(p.X - ux * way * size + uy * size / 2, p.Y - uy * way * size - ux * size / 2)
                });
                if (to == 1) head(b, 1);
                if (both && from == 0) head(a, -1);
            }
        }

        void DrawDoors(Graphics g, Func<double, double, PointF> at, Action<string, float, float> label, bool live)
        {
            if (live && showOriginal.Checked)
            {
                using (var pen = new Pen(Color.FromArgb(96, 208, 255), 2))
                    foreach (var r in world.Rooms.Where(Visible))
                        foreach (var w in OriginalWarps(r))
                        {
                            var p = at(r.X + w.warpXPixel / 16.0, r.Y + w.warpYPixel / 16.0);
                            if (zoom >= 1.5) g.DrawRectangle(pen, p.X - 5, p.Y - 5, 10, 10);
                            else g.DrawRectangle(Pens.LightSkyBlue, p.X - 1, p.Y - 1, 2, 2);
                        }
            }
            using (var line = new Pen(Color.FromArgb(200, 224, 128, 255), 2) { DashStyle = DashStyle.Dash })
            using (var beam = new Pen(Color.FromArgb(255, 200, 48), 3))
            using (var rim = new Pen(Color.FromArgb(64, 32, 0), 6))
            using (var purple = new SolidBrush(Color.FromArgb(160, 64, 208)))
            using (var gold = new SolidBrush(Color.FromArgb(216, 128, 0)))
            using (var font = new Font("Segoe UI", 8, FontStyle.Bold))
            using (var middle = new StringFormat { FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip, Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                Action<PointF, string, bool> dot = (p, text, ring) =>
                {
                    var fill = ring ? gold : purple;
                    // A circle for short numbers, and a wider pill for 100 and up.
                    float wide = text.Length < 3 ? 18 : Math.Max(18, g.MeasureString(text, font).Width + 4);
                    var box = new RectangleF(p.X - wide / 2, p.Y - 9, wide, 18);
                    using (var shape = new GraphicsPath())
                    {
                        shape.AddArc(box.X, box.Y, 18, 18, 90, 180);
                        shape.AddArc(box.Right - 18, box.Y, 18, 18, 270, 180);
                        shape.CloseFigure();
                        g.FillPath(fill, shape);
                        g.DrawPath(Pens.White, shape);
                    }
                    g.DrawString(text, font, Brushes.White, box, middle);
                };
                for (int i = 0; i < world.Doors.Count; i++)
                {
                    var d = world.Doors[i];
                    PointF? from = EndOf(d, false), to = EndOf(d, true);
                    if (from == null || to == null || !Visible(d)) continue;
                    // With nothing selected every line shows. A selected room shows its own, and hides the rest.
                    bool mine = !live || selected != null && (d.From == selected.Id || d.To == selected.Id || group.Contains(d.From) || group.Contains(d.To));
                    bool near = mine || selected == null;
                    PointF a = at(from.Value.X, from.Value.Y), b = at(to.Value.X, to.Value.Y);
                    float dx = b.X - a.X, dy = b.Y - a.Y, far = (float)Math.Sqrt(dx * dx + dy * dy);
                    if (far > 24 && (near || d.Ring || showLines.Checked)) // stop at the rim of the dots, so that the arrow can be seen
                    {
                        var p = new PointF(a.X + dx * 10 / far, a.Y + dy * 10 / far);
                        var q = new PointF(b.X - dx * 10 / far, b.Y - dy * 10 / far);
                        if (d.Ring) DrawLink(g, rim, p, q, d.TwoWay); // a dark rim, so that the gold shows on yellow ground
                        DrawLink(g, d.Ring ? beam : line, p, q, d.TwoWay); // beam rings always show theirs
                    }
                    if (d.Ring || world.Doors.Count <= 40 || zoom >= (mine ? 1.5 : 4))
                    {
                        dot(a, (i + 1).ToString(), d.Ring);
                        dot(b, (i + 1).ToString(), d.Ring);
                    }
                    else
                    {
                        var fill = d.Ring ? gold : purple;
                        g.FillEllipse(fill, a.X - 3, a.Y - 3, 6, 6);
                        g.FillEllipse(fill, b.X - 3, b.Y - 3, 6, 6);
                    }
                }
                if (live && pending != null && EndOf(pending, false) != null)
                {
                    var from = EndOf(pending, false).Value;
                    DrawLink(g, pending.Ring ? beam : line, at(from.X, from.Y), mouse, false);
                    dot(at(from.X, from.Y), "?", pending.Ring);
                    var t = TileAt(mouse);
                    var corner = at(t.X, t.Y);
                    g.DrawRectangle(Pens.White, corner.X, corner.Y, (float)zoom, (float)zoom);
                }
            }
        }

        // ---- the sketch

        void LoadSketch() { LoadSketch(this); }

        internal void LoadSketch(IWin32Window owner)
        {
            using (var d = new OpenFileDialog { Filter = "Pictures|*.png;*.jpg;*.jpeg;*.bmp;*.gif", Title = "Your own world sketch" })
                if (d.ShowDialog(owner) == DialogResult.OK) UseSketch(d.FileName);
        }

        public void UseSketch(string path)
        {
            Remember();
            world.SketchPath = path;
            LoadSketchPicture();
            if (sketch == null) return;
            var all = Extent();
            world.SketchTilesPerPixel = Math.Max(200, Math.Max(all.Width, all.Height)) / (double)Math.Max(sketch.Width, sketch.Height);
            world.SketchX = all.X;
            world.SketchY = all.Y;
            Changed();
            FitView();
        }

        void LoadSketchPicture()
        {
            if (sketch != null) sketch.Dispose();
            sketch = null;
            if (world.SketchPath == "") return;
            if (!File.Exists(world.SketchPath))
            {
                hint.Text = "The sketch was moved or deleted: " + world.SketchPath;
                return;
            }
            sketch = ReadSketch(world.SketchPath);
        }

        internal void RemoveSketch()
        {
            if (world.SketchPath == "") return;
            Remember();
            world.SketchPath = "";
            LoadSketchPicture();
            Changed();
        }

        // ---- the view

        Rectangle Extent()
        {
            var rooms = world.Rooms.Where(Visible).ToList();
            var boxes = rooms.Select(r => r.Bounds).Concat(WorldLayout.Runs(world.Rough).Select(r => r.Value)).ToList();
            return boxes.Count == 0 ? new Rectangle(0, 0, 120, 80) : boxes.Aggregate(Rectangle.Union);
        }

        public void FitView()
        {
            RectangleF all = Extent();
            if (sketch != null)
                all = RectangleF.Union(all, new RectangleF((float)world.SketchX, (float)world.SketchY,
                    (float)(sketch.Width * world.SketchTilesPerPixel), (float)(sketch.Height * world.SketchTilesPerPixel)));
            zoom = Math.Max(0.2, Math.Min(16, Math.Min(board.Width / (all.Width + 8.0), board.Height / (all.Height + 8.0))));
            viewX = all.X + all.Width / 2 - board.Width / zoom / 2;
            viewY = all.Y + all.Height / 2 - board.Height / zoom / 2;
            fitted = IsHandleCreated;
            board.Invalidate();
        }

        void CenterOn(PlacedRoom r)
        {
            viewX = r.X + r.W / 2.0 - board.Width / zoom / 2;
            viewY = r.Y + r.H / 2.0 - board.Height / zoom / 2;
            board.Invalidate();
        }

        /// <summary>Goes to a tile inside a room, close enough to see it, and circles it.</summary>
        void ShowSpot(PlacedRoom r, int x, int y, string say = null)
        {
            if (r == null) throw new InvalidOperationException("The room at the other end is not on the board.");
            if (!Visible(r)) showCaves.Checked = true;
            Select(r);
            shown = new PointF(r.X + Math.Min(x, r.W - 1) + 0.5f, r.Y + Math.Min(y, r.H - 1) + 0.5f);
            zoom = Math.Max(zoom, 4);
            viewX = shown.Value.X - board.Width / zoom / 2;
            viewY = shown.Value.Y - board.Height / zoom / 2;
            hint.Text = say ?? "The other end is in " + NameOf(r) + ", inside the white circle. Right-click it to go back.";
            board.Invalidate();
        }

        void ShowOtherEnd(Door d, bool far)
        {
            if (far) ShowSpot(world.Find(d.From), d.FromX, d.FromY);
            else ShowSpot(world.Find(d.To), d.ToX, d.ToY);
        }

        /// <summary>Where a warp of the original game leads. Its room is put on the board first if it is not there yet.</summary>
        void ShowOriginalEnd(WarpData w)
        {
            var id = new PlacedRoom { Area = w.destArea, Room = w.destRoom }.Id;
            bool added = world.Find(id) == null;
            if (added)
            {
                if (Loaded(w.destArea, w.destRoom) == null) throw new InvalidOperationException("The room that this leads to can't be opened.");
                AddRoom(w.destArea, w.destRoom);
            }
            ShowSpot(world.Find(id), w.destXPixel / 16, w.destYPixel / 16);
            hint.Text = "The original warp comes out in " + NameOf(world.Find(id)) + ", inside the white circle."
                + (added ? " That room was not on the board, so it was added. Undo takes it off." : "");
        }

        void DrawSketch(Graphics g, Func<double, double, PointF> at, double z)
        {
            if (sketch == null) return;
            var p = at(world.SketchX, world.SketchY);
            var fade = new System.Drawing.Imaging.ColorMatrix { Matrix33 = world.SketchOpacity / 100f };
            using (var look = new System.Drawing.Imaging.ImageAttributes())
            {
                look.SetColorMatrix(fade);
                double s = world.SketchTilesPerPixel * z;
                g.DrawImage(sketch, new Rectangle((int)p.X, (int)p.Y, Math.Max(1, (int)(sketch.Width * s)), Math.Max(1, (int)(sketch.Height * s))),
                    0, 0, sketch.Width, sketch.Height, GraphicsUnit.Pixel, look);
            }
        }

        void Draw(Graphics g, double vx, double vy, double z, Size size, bool live)
        {
            Func<double, double, PointF> at = (x, y) => new PointF((float)((x - vx) * z), (float)((y - vy) * z));
            g.PixelOffsetMode = PixelOffsetMode.Half;
            if (!world.SketchOnTop) DrawSketch(g, at, z);
            if (showGrid.Checked) DrawGrid(g, vx, vy, z, size);
            bool more = false;
            var spent = System.Diagnostics.Stopwatch.StartNew();
            using (var font = new Font("Segoe UI", 9))
            using (var shade = new SolidBrush(Color.FromArgb(170, 16, 20, 24)))
            {
                Action<string, float, float> label = (text, x, y) =>
                {
                    var box = g.MeasureString(text, font);
                    g.FillRectangle(shade, x, y, box.Width, box.Height);
                    g.DrawString(text, font, Brushes.White, x, y);
                };
                foreach (var r in world.Rooms.Where(Visible))
                {
                    var p = at(r.X, r.Y);
                    var rect = new RectangleF(p.X, p.Y, (float)(r.W * z), (float)(r.H * z));
                    if (rect.Right < 0 || rect.Bottom < 0 || rect.X > size.Width || rect.Y > size.Height) continue;
                    var region = world.Regions.FirstOrDefault(q => q.Name == r.Region);
                    var color = region == null ? Color.FromArgb(112, 120, 128) : region.Color;
                    // Many new pictures take a while, so the board fills in a few at a time.
                    bool wait = live && spent.ElapsedMilliseconds > 120 && !Seen.ContainsKey(r.Id);
                    more |= wait && showPictures.Checked;
                    var picture = showPictures.Checked && !wait ? Picture(r) : null;
                    int alpha = drag == Drag.Room && group.Contains(r.Id) ? 150 : 255;
                    using (var fill = new SolidBrush(Color.FromArgb(alpha, color))) g.FillRectangle(fill, rect);
                    if (picture != null)
                    {
                        if (live && main.PreviewTime >= 0) DrawInLight(g, picture, r, rect); else g.DrawImage(picture, rect);
                        if (region != null)
                            using (var tint = new SolidBrush(Color.FromArgb(48, color))) g.FillRectangle(tint, rect);
                    }
                    DrawGroup(g, r, rect);
                    bool later = live && spent.ElapsedMilliseconds > 160 && !tints.ContainsKey(r.Id) && showCollision.Any(b => b.Checked);
                    more |= later;
                    var collision = later ? null : Tint(r);
                    if (collision != null) g.DrawImage(collision, rect);
                    var unreached = later || main.OriginalOn ? null : Shade(r);
                    if (unreached != null) g.DrawImage(unreached, rect);
                    bool bold = live && group.Contains(r.Id);
                    if (bold && group.Count > 1)
                        using (var tint = new SolidBrush(Color.FromArgb(110, 40, 120, 255))) g.FillRectangle(tint, rect);
                    using (var pen = new Pen(bold ? Color.White : color, bold ? 3 : 1.5f)) g.DrawRectangle(pen, rect.X, rect.Y, rect.Width, rect.Height);
                    if (rect.Width > 60 && rect.Height > 24)
                    {
                        var clip = g.Save();
                        g.SetClip(rect, CombineMode.Intersect);
                        label(NameOf(r), rect.X + 3, rect.Y + 3);
                        g.Restore(clip);
                    }
                }
                if (world.SketchOnTop) DrawSketch(g, at, z);
                DrawRough(g, at, z, live);
                if (more) drawMore.Start();
                foreach (var j in Joints().Where(j => Visible(j.A) && Visible(j.B)))
                {
                    using (var pen = new Pen(j.Closed ? Color.FromArgb(224, 72, 64) : Color.FromArgb(128, 240, 128), z < 1.5 ? 2 : 5))
                    {
                        if (j.Closed) pen.DashStyle = DashStyle.Dash;
                        g.DrawLine(pen, at(j.Start.X, j.Start.Y), at(j.End.X, j.End.Y));
                    }
                }
                DrawDoors(g, at, label, live);
                DrawOriginals(g, at, z, live);
                if (!main.OriginalOn) DrawThings(g, at, z);
                DrawShrinkSpots(g, at, z);
                foreach (var w in ShownWalls())
                {
                    var c = at(w.X, w.Y);
                    BombWalls.Draw(g, new PointF(c.X, c.Y - (z >= 4 ? 10 : 0)), z >= 1.5 ? 5 : 3); // above the entrance it may hide
                }
                foreach (var m in world.Markers)
                {
                    var p = at(m.X, m.Y);
                    g.FillEllipse(Brushes.Gold, p.X - 5, p.Y - 5, 10, 10);
                    g.DrawEllipse(Pens.Black, p.X - 5, p.Y - 5, 10, 10);
                    label(m.Text, p.X + 8, p.Y - 8);
                }
                if (live) DrawOutline(g, at);
                if (live && shown != null)
                {
                    var p = at(shown.Value.X, shown.Value.Y);
                    using (var dark = new Pen(Color.Black, 6)) g.DrawEllipse(dark, p.X - 18, p.Y - 18, 36, 36);
                    using (var light = new Pen(Color.White, 3)) g.DrawEllipse(light, p.X - 18, p.Y - 18, 36, 36);
                }
                if (world.CapRoom != null)
                {
                    var p = at(world.CapRoom.X + world.CapX + 0.5, world.CapRoom.Y + world.CapY + 0.5);
                    g.FillRectangle(Brushes.LimeGreen, p.X - 6, p.Y - 6, 12, 12);
                    g.DrawRectangle(Pens.Black, p.X - 6, p.Y - 6, 12, 12);
                    label("Hat", p.X + 9, p.Y - 8);
                }
                if (world.StartRoom != null)
                {
                    var p = at(world.StartRoom.X + world.StartX + 0.5, world.StartRoom.Y + world.StartY + 0.5);
                    g.FillPolygon(Brushes.White, new[] { new PointF(p.X, p.Y), new PointF(p.X - 7, p.Y - 14), new PointF(p.X + 7, p.Y - 14) });
                    label("Start", p.X + 8, p.Y - 20);
                }
            }
        }

        /// <summary>One box is one game screen, 15 by 10 tiles. Close up, single tiles show too.</summary>
        static void DrawGrid(Graphics g, double vx, double vy, double z, Size size)
        {
            int step = 1;
            while (15 * step * z < 24) step *= 2;
            Action<int, int, Color> lines = (w, h, color) =>
            {
                using (var pen = new Pen(color))
                {
                    for (double x = Math.Floor(vx / w) * w; (x - vx) * z < size.Width; x += w)
                        g.DrawLine(pen, (float)((x - vx) * z), 0, (float)((x - vx) * z), size.Height);
                    for (double y = Math.Floor(vy / h) * h; (y - vy) * z < size.Height; y += h)
                        g.DrawLine(pen, 0, (float)((y - vy) * z), size.Width, (float)((y - vy) * z));
                }
            };
            if (z >= 8) lines(1, 1, Color.FromArgb(28, 255, 255, 255));
            lines(15 * step, 10 * step, Color.FromArgb(56, 255, 255, 255));
            lines(60 * step, 40 * step, Color.FromArgb(80, 255, 255, 255));
            var text = "1 box = " + (step == 1 ? "1 game screen" : step + " by " + step + " game screens") + " (" + 15 * step + " by " + 10 * step + " tiles)";
            using (var font = new Font("Segoe UI", 9))
                g.DrawString(text, font, Brushes.Gainsboro, 6, size.Height - 22);
        }

        // ---- the mouse and keys

        Point TileAt(Point p) { return new Point((int)Math.Floor(viewX + p.X / zoom), (int)Math.Floor(viewY + p.Y / zoom)); }

        PlacedRoom RoomAt(Point p)
        {
            var t = TileAt(p);
            return world.Rooms.LastOrDefault(r => r.Bounds.Contains(t) && Visible(r));
        }

        Joint JointAt(Point p)
        {
            double x = viewX + p.X / zoom, y = viewY + p.Y / zoom, near = 6 / zoom;
            return Joints().Where(j => Visible(j.A) && Visible(j.B)).FirstOrDefault(j => j.Side == 'E'
                ? Math.Abs(x - j.B.X) <= near && y >= j.From && y < j.To
                : Math.Abs(y - j.B.Y) <= near && x >= j.From && x < j.To);
        }

        void BoardDown(object sender, MouseEventArgs e)
        {
            board.Focus();
            shown = null;
            downAt = lastAt = e.Location;
            beforeDrag = world.ToString();
            if (e.Button == MouseButtons.Right) { Try(() => ShowMenu(e.Location)); return; }
            if (e.Button == MouseButtons.Middle) { drag = Drag.View; return; }
            if (e.Button != MouseButtons.Left) return;
            if (roughKind != 0) { BeginRough(e.Location); board.Invalidate(); return; }
            if (moveSketch.Checked && sketch != null) { drag = Drag.Sketch; return; }
            if (pending != null)
            {
                FinishDoor(RoomAt(e.Location), TileAt(e.Location));
                return;
            }
            if (BeginSelecting(e)) return;
            // With a select tool on, a press on a selected room always moves the group.
            bool grab = boxTool.Checked || lassoTool.Checked;
            dragDoor = grab ? null : DoorAt(e.Location, out dragFar);
            if (dragDoor != null) { drag = Drag.Door; return; }
            // A click on a shrink spot starts a beam ring there: the line follows the mouse to the next click.
            foreach (var hit in ShownShrinkSpots().Where(q => !grab && Near(q.Key, e.Location)).Take(1).ToList())
            {
                var tile = new Point((int)Math.Floor(hit.Key.X), (int)Math.Floor(hit.Key.Y));
                var home = world.Rooms.FirstOrDefault(q => Visible(q) && q.Bounds.Contains(tile));
                if (home == null) break;
                BeginDoor(home, tile, true);
                hint.Text = "A beam ring starts at this shrink spot. " + PickEnd;
                return;
            }
            var joint = grab ? null : JointAt(e.Location);
            if (joint != null)
            {
                Remember();
                var key = WorldLayout.PairKey(joint.A, joint.B);
                if (!world.Closed.Remove(key)) world.Closed.Add(key);
                hint.Text = NameOf(joint.A) + " and " + NameOf(joint.B) + (joint.Closed ? " are connected again." : " no longer connect.");
                Changed();
                return;
            }
            var r = RoomAt(e.Location);
            Select(r);
            drag = r == null ? Drag.View : Drag.Room;
            if (r == null) return;
            var t = TileAt(e.Location);
            grabX = t.X - r.X;
            grabY = t.Y - r.Y;
            moved = false;
            CarryMarkers();
        }

        void BoardMove(object sender, MouseEventArgs e)
        {
            mouse = e.Location;
            double dx = (e.X - lastAt.X) / zoom, dy = (e.Y - lastAt.Y) / zoom;
            switch (drag)
            {
                case Drag.Rough:
                    DragRough(e.Location);
                    break;
                case Drag.None:
                    if (roughKind != 0) { board.Invalidate(); return; }
                    bool far;
                    PlacedRoom owner;
                    if (pending != null)
                    {
                        board.Cursor = Cursors.Cross;
                        board.Invalidate();
                        return;
                    }
                    var original = OriginalAt(e.Location, out owner);
                    if (original != null) hint.Text = "The original game has a warp here to " + NameOf(original.Value) + ". Right-click to use it in your world.";
                    var shrink = ShownShrinkSpots().Where(q => Near(q.Key, e.Location)).Select(q => q.Value).FirstOrDefault();
                    if (ShownWalls().Any(q => Near(q, e.Location)))
                        hint.Text = "This wall looks solid until Link bombs it." + (original == null ? "" : " " + hint.Text);
                    var has = OriginalNames(TileAt(e.Location));
                    if (has != "" && original == null) hint.Text = "In the original game: " + has + ".";
                    if (shrink != null) hint.Text = "Link can shrink here, at " + shrink.Kind + "." + (original == null ? "" : " " + hint.Text);
                    board.Cursor = original != null || DoorAt(e.Location, out far) != null || JointAt(e.Location) != null ? Cursors.Hand : Cursors.Default;
                    return;
                case Drag.Door:
                    var under = RoomAt(e.Location);
                    if (under == null) return;
                    var spot = TileAt(e.Location);
                    if (dragFar) { dragDoor.To = under.Id; dragDoor.ToX = spot.X - under.X; dragDoor.ToY = spot.Y - under.Y; }
                    else { dragDoor.From = under.Id; dragDoor.FromX = spot.X - under.X; dragDoor.FromY = spot.Y - under.Y; }
                    break;
                case Drag.View:
                    viewX -= dx;
                    viewY -= dy;
                    break;
                case Drag.Sketch:
                    world.SketchX += dx;
                    world.SketchY += dy;
                    break;
                case Drag.Box:
                case Drag.Lasso:
                    MoveOutline(e.Location);
                    break;
                case Drag.Room:
                    if (!moved && Math.Abs(e.X - downAt.X) + Math.Abs(e.Y - downAt.Y) < 4) return;
                    moved = true;
                    var t = TileAt(e.Location);
                    var to = Snap(selected, t.X - grabX, t.Y - grabY);
                    MoveGroup(to.X - selected.X, to.Y - selected.Y);
                    break;
            }
            lastAt = e.Location;
            board.Invalidate();
        }

        /// <summary>Pulls a room to the edges of the rooms near it, and lines up their corners.</summary>
        Point Snap(PlacedRoom r, int x, int y)
        {
            int reach = Math.Max(1, (int)Math.Round(10 / zoom)), bestX = reach + 1, bestY = reach + 1, sx = x, sy = y;
            foreach (var o in world.Rooms)
            {
                if (o == r || group.Contains(o.Id)) continue;
                if (y < o.Y + o.H + reach && o.Y < y + r.H + reach)
                    foreach (var c in new[] { o.X - r.W, o.X + o.W, o.X, o.X + o.W - r.W })
                        if (Math.Abs(c - x) < bestX) { bestX = Math.Abs(c - x); sx = c; }
                if (x < o.X + o.W + reach && o.X < x + r.W + reach)
                    foreach (var c in new[] { o.Y - r.H, o.Y + o.H, o.Y, o.Y + o.H - r.H })
                        if (Math.Abs(c - y) < bestY) { bestY = Math.Abs(c - y); sy = c; }
            }
            return new Point(sx, sy);
        }

        void BoardUp(object sender, MouseEventArgs e)
        {
            var was = drag;
            drag = Drag.None;
            if (was == Drag.Box || was == Drag.Lasso) { FinishSelecting(e.Location); board.Invalidate(); return; }
            if (was == Drag.Room && !moved && group.Count > 1) SelectGroup(new[] { selected }, false); // a plain click picks one room
            if ((was == Drag.Room || was == Drag.Sketch || was == Drag.Door || was == Drag.Rough) && world.ToString() != beforeDrag)
            {
                Remember(beforeDrag);
                Changed();
            }
            board.Invalidate();
        }

        void BoardWheel(object sender, MouseEventArgs e)
        {
            double f = e.Delta > 0 ? 1.2 : 1 / 1.2, x = viewX + e.X / zoom, y = viewY + e.Y / zoom;
            if (moveSketch.Checked && sketch != null)
            {
                Remember();
                f = e.Delta > 0 ? 1.05 : 1 / 1.05;
                world.SketchTilesPerPixel *= f;
                world.SketchX = x - (x - world.SketchX) * f;
                world.SketchY = y - (y - world.SketchY) * f;
                Changed();
                return;
            }
            zoom = Math.Max(0.2, Math.Min(32, zoom * f));
            viewX = x - e.X / zoom;
            viewY = y - e.Y / zoom;
            board.Invalidate();
        }

        void BoardDoubleClick(object sender, MouseEventArgs e)
        {
            var r = RoomAt(e.Location);
            bool far;
            if (r == null || e.Button != MouseButtons.Left || pending != null || DoorAt(e.Location, out far) != null) return;
            Try(() => { main.ChangeRoom(r.Area, r.Room); main.Activate(); });
        }

        void ShowMenu(Point p)
        {
            if (pending != null) { CancelDoor(); return; }
            var t = TileAt(p);
            var r = RoomAt(p);
            Select(r);
            var menu = new ContextMenuStrip();
            Action<string, Action> item = (text, act) => menu.Items.Add(text, null, (s, e) => Try(act));
            bool far;
            PlacedRoom owner;
            var door = DoorAt(p, out far);
            if (door != null)
            {
                int number = world.Doors.IndexOf(door) + 1;
                item("Show the other end of " + Kind(door) + number, () => ShowOtherEnd(door, far));
                item(door.TwoWay ? "Make " + Kind(door) + number + " one-way" : "Make " + Kind(door) + number + " work both ways",
                    () => { Remember(); door.TwoWay = !door.TwoWay; Changed(); });
                item("Remove " + Kind(door) + number, () => { Remember(); world.Doors.Remove(door); Changed(); });
                menu.Items.Add(new ToolStripSeparator());
            }
            var original = OriginalAt(p, out owner);
            if (original != null) item("Show the other end of the original warp", () => ShowOriginalEnd(original.Value));
            if (original != null && door == null) item("Use the original warp to " + NameOf(original.Value), () => UseOriginal(owner, original.Value));
            if (door == null && ShownShrinkSpots().Any(q => Near(q.Key, p)))
            {
                var spot = ShownShrinkSpots().First(q => Near(q.Key, p)).Key;
                var tile = new Point((int)Math.Floor(spot.X), (int)Math.Floor(spot.Y));
                var home = world.Rooms.FirstOrDefault(q => Visible(q) && q.Bounds.Contains(tile));
                bool nearFar = false;
                var near = home == null ? null : NearestDoor(home, spot, out nearFar);
                if (near != null)
                    item("Show the other end of the nearest entrance (" + (world.Doors.IndexOf(near) + 1) + ")", () => ShowOtherEnd(near, nearFar));
                if (home != null) item("Use this shrink spot as a beam ring", () => BeginDoor(home, tile, true));
            }
            if (r != null)
            {
                if (door == null) item("Add an entrance or teleport here", () => BeginDoor(r, t));
                if (door == null) item("Add a beam ring here", () => BeginDoor(r, t, true));
                if (world.CapRoom == r && world.CapX == t.X - r.X && world.CapY == t.Y - r.Y)
                    item("Take the hat away (Link starts with it)", () => { Remember(); world.CapId = ""; Changed(); });
                else item(world.CapRoom == null ? "Put the hat here" : "Move the hat here", () => PutCap(r, t));
                item("Play from here", () => main.Play(r.Area << 8 | r.Room, new Point(t.X - r.X, t.Y - r.Y)));
                item("Draw in this room", () => { main.ChangeRoom(r.Area, r.Room); main.Activate(); });
                item("Start the game here", () =>
                {
                    Remember();
                    world.StartId = r.Id;
                    world.StartX = t.X - r.X;
                    world.StartY = t.Y - r.Y;
                    Changed();
                });
            }
            if (r == null) item("Make a new room here...", () => main.AskNewRoom(MainWindow.currentArea, MainWindow.currentRoom == null ? -1 : MainWindow.currentRoom.Index, t));
            item("Add a marker here", () =>
            {
                var text = Ask("Marker", "What is here? For example, a dungeon or a village:", "");
                if (text == null) return;
                Remember();
                world.Markers.Add(new WorldLayout.Marker { X = t.X, Y = t.Y, Text = text });
                Changed();
            });
            var marker = world.Markers.FirstOrDefault(m => Math.Abs((m.X - viewX) * zoom - p.X) < 10 && Math.Abs((m.Y - viewY) * zoom - p.Y) < 10);
            if (marker != null) item("Remove the marker \"" + marker.Text + "\"", () => { Remember(); world.Markers.Remove(marker); Changed(); });
            if (r != null) menu.Items.Add(GroupMenu());
            if (r != null) item(group.Count > 1 ? "Take the " + group.Count + " selected rooms off the board (keeps the drawings)" : "Take off the board (keeps the drawing)", RemoveSelected);
            menu.Show(board, p);
        }

        void RemoveSelected()
        {
            if (selected == null) return;
            Remember();
            TakeOff(Group().ToList());
        }

        /// <summary>For a room that is removed from the project: undo can't bring it back to the board.</summary>
        internal void ForgetRoom(string id)
        {
            var r = world.Find(id);
            pictures.Remove(id);
            ForgetOriginals();
            if (r == null) return;
            Remember();
            TakeOff(new List<PlacedRoom> { r });
            undo.Clear();
            redo.Clear();
            dirty = true;
        }

        void TakeOff(List<PlacedRoom> rooms)
        {
            foreach (var gone in rooms)
            {
                world.Rooms.Remove(gone);
                world.Doors.RemoveAll(d => d.From == gone.Id || d.To == gone.Id);
                world.Closed.RemoveWhere(k => k.Split(' ').Contains(gone.Id));
                if (world.StartId == gone.Id) world.StartId = "";
                if (world.CapId == gone.Id) world.CapId = "";
                world.Things.RemoveAll(t => t.Room == gone.Id);
                world.Climb.Remove(gone.Id);
                world.Setups.Remove(gone.Id);
                world.Phases.Remove(gone.Id);
                foreach (var key in world.Own.Keys.Where(k => k.StartsWith(gone.Id + "|")).ToList()) world.Own.Remove(key);
                foreach (var key in world.Opened.Keys.Where(k => k.StartsWith(gone.Id + "|")).ToList()) world.Opened.Remove(key);
                world.Scenes.RemoveAll(s => s.Room == gone.Id);
            }
            selected = null;
            Changed();
        }

        /// <summary>A key that was pressed in the main window while the board covers it. True if it did something here.</summary>
        internal bool Key(Keys keys)
        {
            if (main.ActiveControl != this) // the room list or its search box
            {
                if (keys == (Keys.Control | Keys.Z) && !(main.ActiveControl is TextBoxBase)) { Try(() => Step(undo, redo)); return true; }
                if (keys == (Keys.Control | Keys.Y) && !(main.ActiveControl is TextBoxBase)) { Try(() => Step(redo, undo)); return true; }
                return false;
            }
            var e = new KeyEventArgs(keys);
            Keys_(this, e);
            return e.Handled;
        }

        /// <summary>True if the wheel turned over the board.</summary>
        internal bool Wheel(int delta)
        {
            var at = board.PointToClient(Cursor.Position);
            if (showPanel.Wheel(delta)) return true;
            if (!board.ClientRectangle.Contains(at)) return false;
            BoardWheel(board, new MouseEventArgs(MouseButtons.None, 0, at.X, at.Y, delta));
            return true;
        }

        void Keys_(object sender, KeyEventArgs e)
        {
            if (RoughKey(e)) { }
            else if (e.Control && e.KeyCode == Keys.Z) Try(() => Step(undo, redo));
            else if (e.Control && e.KeyCode == Keys.Y) Try(() => Step(redo, undo));
            else if (e.Control && e.KeyCode == Keys.S) Try(SaveWorld);
            else if (e.KeyCode == Keys.Escape && pending != null) CancelDoor();
            else if (e.KeyCode == Keys.Escape) { if (outline.Count > 0) drag = Drag.None; outline.Clear(); Select(null); }
            else if (e.Control && e.KeyCode == Keys.A && board.Focused) SelectGroup(world.Rooms.Where(Visible), false);
            else if (e.KeyCode == Keys.Delete && board.Focused) RemoveSelected();
            else return;
            e.Handled = e.SuppressKeyPress = true;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                foreach (var p in pictures.Values.Where(p => p != null)) p.Dispose();
                pictures.Clear();
                ForgetOriginals();
                ForgetTints();
                ForgetShades();
                if (sketch != null) sketch.Dispose();
                drawMore.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
