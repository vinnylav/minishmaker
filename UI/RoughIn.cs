using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using MinishMaker.Core;
using MinishMaker.Core.ChangeTypes;
using PlacedRoom = MinishMaker.Core.WorldLayout.PlacedRoom;

namespace MinishMaker.UI
{
    /// <summary>Which tile an area uses for each kind of rough stroke, worked out from the rooms that it has.</summary>
    static partial class RoughTiles
    {
        public const string Kinds = "RWCGT";
        public static readonly string[] Names = { "Road", "Water", "Cliff", "Ground", "Forest" };
        public static readonly Color[] Colors = { Color.FromArgb(252, 236, 196), Color.FromArgb(56, 120, 232), Color.FromArgb(120, 84, 64), Color.FromArgb(104, 184, 88), Color.FromArgb(24, 112, 56) };

        public class Choice { public int Tile, Uses; public Color Look; public bool Plain, Path; }

        static readonly Dictionary<string, List<Choice>> found = new Dictionary<string, List<Choice>>();
        static readonly Dictionary<int, int> clear = new Dictionary<int, int>();
        static ROM of;

        static void Fresh()
        {
            if (of == ROM.Instance) return;
            found.Clear();
            clear.Clear();
            of = ROM.Instance;
        }

        static List<Room> RoomsOf(int area)
        {
            var rooms = new List<Room>();
            foreach (var room in MapManager.Instance.MapAreas.Where(a => a.Index == area).SelectMany(a => a.Rooms))
            {
                try { if (!room.Loaded) room.LoadRoom(area); rooms.Add(room); }
                catch (Exception) { } // some rooms of the original game are empty
            }
            return rooms;
        }

        static Dictionary<int, int> Count(IEnumerable<Room> rooms, int layer)
        {
            var uses = new Dictionary<int, int>();
            foreach (var room in rooms)
                for (int i = 0; i < room.roomSize.X * room.roomSize.Y; i++)
                {
                    int tile = room.GetTileData(layer, i * 2), n;
                    uses.TryGetValue(tile, out n);
                    uses[tile] = n + 1;
                }
            return uses;
        }

        /// <summary>The average colour of a tile, whether it is one even surface, and whether it covers its whole square.</summary>
        static Color Look(Bitmap b, out bool plain, out bool covers, out bool empty)
        {
            double r = 0, g = 0, l = 0, all = 0, squares = 0;
            int seen = 0, pink = 0;
            for (int y = 0; y < 16; y++)
                for (int x = 0; x < 16; x++)
                {
                    var c = b.GetPixel(x, y);
                    if (c.R > 230 && c.B > 230 && c.G < 30) pink++; // filler that never shows in the game
                    if (c.A < 128) continue;
                    double light = c.R * .3 + c.G * .59 + c.B * .11;
                    seen++; r += c.R; g += c.G; l += c.B; all += light; squares += light * light;
                }
            empty = seen == 0;
            covers = seen == 256 && pink == 0;
            plain = covers && squares / 256 - all / 256 * (all / 256) < 160;
            return empty ? Color.Black : Color.FromArgb((int)(r / seen), (int)(g / seen), (int)(l / seen));
        }

        static double Apart(Color a, Color b)
        {
            return Math.Sqrt((a.R - b.R) * (a.R - b.R) + (a.G - b.G) * (a.G - b.G) + (a.B - b.B) * (a.B - b.B));
        }

        /// <summary>The red squares that the game's makers used as walls out of sight, and white roofs: neither looks like a cliff.</summary>
        static bool IsMark(Bitmap b, Color look)
        {
            var colors = new HashSet<int>();
            int red = 0;
            for (int y = 0; y < 16; y++)
                for (int x = 0; x < 16; x++)
                {
                    var c = b.GetPixel(x, y);
                    colors.Add(c.ToArgb());
                    if (c.R > 80 && c.R < 160 && c.G < 40 && c.B < 40) red++;
                }
            return look.GetBrightness() > .75f || red >= 50 || (colors.Count <= 4 && look.R > look.G * 1.4);
        }

        /// <summary>Tiles of an area that suit a kind, the best one first.</summary>
        public static List<Choice> For(int area, char kind)
        {
            Fresh();
            List<Choice> list;
            string key = area + "|" + kind;
            if (found.TryGetValue(key, out list)) return list;
            var rooms = RoomsOf(area).Where(r => r.Bg2Exists).ToList();
            var sorts = Kinds.ToDictionary(k => k, k => new List<Choice>());
            foreach (var use in Count(rooms, 2).OrderByDescending(u => u.Value))
            {
                var surface = Collision.SurfaceOf(rooms[0], use.Key);
                if (surface == Collision.Surface.Other) continue;
                var into = surface == Collision.Surface.Open || surface == Collision.Surface.Path ? 'G' : surface == Collision.Surface.Solid ? 'C' : 'W';
                if (sorts[into].Count >= 90) continue;
                bool plain, covers, empty;
                Color look;
                using (var b = rooms[0].TilePicture(2, use.Key))
                {
                    if (b == null) continue;
                    look = Look(b, out plain, out covers, out empty);
                    if (into == 'C' && IsMark(b, look)) continue;
                }
                if (!covers || look.GetBrightness() < .06f) continue; // black tiles are the outside of a room
                sorts[into].Add(new Choice { Tile = use.Key, Uses = use.Value * (surface == Collision.Surface.Shallow ? 1 : 1000), Look = look, Plain = plain, Path = surface == Collision.Surface.Path });
            }
            var ground = sorts['G'].OrderByDescending(c => c.Uses * (c.Plain ? 4L : 1) * (c.Path ? 1 : 3)).ToList();
            found[area + "|G"] = ground;
            found[area + "|W"] = sorts['W'].OrderByDescending(c => c.Uses * (c.Plain ? 20L : 1)).ToList();
            found[area + "|C"] = sorts['C'];
            found[area + "|T"] = new List<Choice>(); // trees are no single tile: Auto edges plants them
            // A road is paving, or else open ground that does not look like the usual ground.
            found[area + "|R"] = ground.Skip(1).OrderByDescending(c => (long)c.Uses * (c.Plain ? 4 : 1) * (c.Path ? 6 : 1) * (Apart(c.Look, ground[0].Look) >= 24 ? 20 : 1)).ToList();
            return found[key];
        }

        /// <summary>A top tile that shows nothing, so that old treetops don't stay above a stroke. -1 if the area has none.</summary>
        public static int ClearTop(int area)
        {
            Fresh();
            int tile;
            if (clear.TryGetValue(area, out tile)) return tile;
            tile = -1;
            foreach (var group in RoomsOf(area).Where(r => r.Bg1Exists && !r.TopIsPicture).Take(8))
                foreach (var use in Count(new[] { group }, 1).OrderByDescending(u => u.Value).Take(6))
                {
                    bool plain, covers, empty = false;
                    using (var b = group.TilePicture(1, use.Key)) if (b != null) Look(b, out plain, out covers, out empty);
                    if (empty && tile < 0 && Collision.SurfaceOf(group, use.Key, 1) == Collision.Surface.Open) tile = use.Key;
                }
            return clear[area] = tile;
        }
    }

    /// <summary>Painting roads, water, cliffs and ground across the whole board, and turning the strokes into tiles.</summary>
    public partial class WorldWindow
    {
        class Filled { public int Area, Room, W, Layer, At, Old, New; }

        const string RoughHelp = "Drag to paint, over rooms or empty space. Shift + drag draws a straight line. The middle button moves the view. Press Fill rooms when it looks right.";
        const int WholeRoom = 0;
        static readonly int[] RoughSizes = { 1, 2, 3, 5, 8, 12, 20, 40, WholeRoom };

        readonly Dictionary<char, ToolStripButton> roughTools = new Dictionary<char, ToolStripButton>();
        readonly Dictionary<int, List<Filled>> fills = new Dictionary<int, List<Filled>>(); // what each fill changed, for undo
        ToolStripDropDownButton roughBrush, roughTileMenu;
        ToolStripButton roughEdges;
        List<KeyValuePair<char, Rectangle>> roughRuns; // rows of equal strokes, worked out again after a change
        Dictionary<Point, char> roughBefore; // the strokes when a straight line began
        int roughSize = 3;
        char roughKind; // R, W, C, G, E to erase, or 0 when off
        Point roughFrom;

        ToolStrip RoughBar()
        {
            var bar = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden };
            bar.Items.Add(new ToolStripLabel("Rough in:"));
            foreach (char k in RoughTiles.Kinds + "E")
            {
                char kind = k;
                int at = RoughTiles.Kinds.IndexOf(k);
                var b = new ToolStripButton(at < 0 ? "Erase" : RoughTiles.Names[at]) { CheckOnClick = true, ToolTipText = at < 0 ? "Rubs out strokes. It never changes a room." : k == 'T' ? "Paints forest across the whole board. Fill rooms plants trees there, where the ground is free.\nPress it again to stop." : "Paints this across the whole board. Press it again to stop." };
                if (at >= 0) { b.Image = Swatch(RoughTiles.Colors[at]); b.DisplayStyle = ToolStripItemDisplayStyle.ImageAndText; }
                b.CheckedChanged += (s, e) => PickRough(b.Checked ? kind : roughKind == kind ? '\0' : roughKind);
                roughTools[k] = b;
                bar.Items.Add(b);
            }
            bar.Items.Add(new ToolStripSeparator());
            roughBrush = new ToolStripDropDownButton("Width: 3") { DisplayStyle = ToolStripItemDisplayStyle.Text, ToolTipText = "How many tiles wide a stroke is. The [ and ] keys change it too." };
            foreach (int n in RoughSizes)
            {
                int size = n;
                roughBrush.DropDownItems.Add(n == WholeRoom ? "Whole room" : n + (n == 1 ? " tile" : " tiles"), null, (s, e) => SetRoughSize(size));
            }
            bar.Items.Add(roughBrush);
            roughTileMenu = new ToolStripDropDownButton("Tiles") { DisplayStyle = ToolStripItemDisplayStyle.Text, ToolTipText = "Which tiles the selected room's area uses for each stroke" };
            roughTileMenu.DropDownItems.Add("Click a room first");
            roughTileMenu.DropDownOpening += (s, e) => Try(ListRoughTiles);
            bar.Items.Add(roughTileMenu);
            roughEdges = new ToolStripButton("Auto edges")
            {
                CheckOnClick = true, Checked = true, DisplayStyle = ToolStripItemDisplayStyle.Text,
                ToolTipText = "Fill rooms gives roads and water their edges and corners, and turns cliff strokes into high ground with walls.\nTurn it off to fill with one plain tile for each stroke."
            };
            bar.Items.Add(roughEdges);
            bar.Items.Add(new ToolStripSeparator());
            Action<string, string, Action> button = (text, tip, act) =>
            {
                var b = new ToolStripButton(text) { ToolTipText = tip, DisplayStyle = ToolStripItemDisplayStyle.Text };
                b.Click += (s, e) => Try(act);
                bar.Items.Add(b);
            };
            button("Fill rooms", "Turns the strokes that lie on rooms into real tiles. Undo takes it back.", () => hint.Text = FillRooms());
            button("Clear strokes", "Removes every stroke that is not in a room yet", ClearRough);
            foreach (var tool in new[] { boxTool, lassoTool }) { var t = tool; t.CheckedChanged += (s, e) => { if (t.Checked) PickRough('\0'); }; }
            moveSketch.CheckedChanged += (s, e) => { if (moveSketch.Checked) PickRough('\0'); };
            return bar;
        }

        internal static Bitmap Swatch(Color c)
        {
            var b = new Bitmap(16, 16);
            using (var g = Graphics.FromImage(b))
            {
                g.Clear(c);
                g.DrawRectangle(Pens.Black, 0, 0, 15, 15);
            }
            return b;
        }

        void PickRough(char kind)
        {
            if (roughKind == kind) return;
            roughKind = kind;
            foreach (var t in roughTools) if (t.Value.Checked != (t.Key == kind)) t.Value.Checked = t.Key == kind;
            if (kind != 0)
            {
                boxTool.Checked = lassoTool.Checked = moveSketch.Checked = false;
                if (pending != null) CancelDoor();
            }
            SyncTools();
            hint.Text = kind == 0 ? Help : kind == 'E' ? "Drag to rub out strokes. Rooms keep their tiles." : RoughHelp;
            board.Cursor = kind == 0 ? Cursors.Default : Cursors.Cross;
            board.Invalidate();
        }

        void SetRoughSize(int size)
        {
            roughSize = size;
            roughBrush.Text = "Width: " + (size == WholeRoom ? "whole room" : size.ToString());
            board.Invalidate();
        }

        bool RoughKey(KeyEventArgs e)
        {
            if (roughKind == 0) return false;
            int way = e.KeyCode == Keys.OemOpenBrackets ? -1 : e.KeyCode == Keys.OemCloseBrackets ? 1 : 0;
            if (e.KeyCode == Keys.Escape)
            {
                if (drag != Drag.Rough) { PickRough('\0'); return true; }
                drag = Drag.None;
                world = WorldLayout.Parse(beforeDrag);
                roughRuns = null;
                Changed();
                return true;
            }
            if (way == 0) return false;
            SetRoughSize(RoughSizes[Math.Max(0, Math.Min(RoughSizes.Length - 1, Array.IndexOf(RoughSizes, roughSize) + way))]);
            return true;
        }

        // ---- painting

        void BeginRough(Point mouse)
        {
            drag = Drag.Rough;
            roughFrom = TileAt(mouse);
            roughBefore = (ModifierKeys & Keys.Shift) != 0 && roughSize != WholeRoom ? new Dictionary<Point, char>(world.Rough) : null;
            RoughLine(roughFrom, roughFrom);
        }

        void DragRough(Point mouse)
        {
            var to = TileAt(mouse);
            if (roughBefore != null) world.Rough = new Dictionary<Point, char>(roughBefore);
            RoughLine(roughFrom, to);
            if (roughBefore == null) roughFrom = to;
        }

        void RoughLine(Point from, Point to) { RoughLine(from, to, roughKind, roughSize, t => true); }

        internal void RoughLine(Point from, Point to, char kind, int size, Func<Point, bool> where)
        {
            int steps = Math.Max(1, Math.Max(Math.Abs(to.X - from.X), Math.Abs(to.Y - from.Y)));
            for (int i = 0; i <= steps; i++)
                foreach (var t in RoughAt(new Point(from.X + (int)Math.Round((to.X - from.X) * i / (double)steps), from.Y + (int)Math.Round((to.Y - from.Y) * i / (double)steps)), size).Where(where))
                    if (kind == 'E') world.Rough.Remove(t); else world.Rough[t] = kind;
            ForgetRoughRuns();
        }

        /// <summary>The tiles under the brush: round when it is wide, or the room under the mouse.</summary>
        IEnumerable<Point> RoughAt(Point c, int roughSize)
        {
            if (roughSize == WholeRoom)
            {
                var r = world.Rooms.LastOrDefault(q => Visible(q) && q.Bounds.Contains(c));
                if (r == null) yield break;
                for (int y = r.Y; y < r.Y + r.H; y++)
                    for (int x = r.X; x < r.X + r.W; x++) yield return new Point(x, y);
                yield break;
            }
            double middle = (roughSize - 1) / 2.0, reach = roughSize < 4 ? 99 : roughSize * roughSize / 4.0;
            for (int y = 0; y < roughSize; y++)
                for (int x = 0; x < roughSize; x++)
                    if ((x - middle) * (x - middle) + (y - middle) * (y - middle) <= reach)
                        yield return new Point(c.X + x - (roughSize - 1) / 2, c.Y + y - (roughSize - 1) / 2);
        }

        void ClearRough()
        {
            if (world.Rough.Count == 0) { hint.Text = "There are no strokes to clear."; return; }
            Remember();
            world.Rough.Clear();
            roughRuns = null;
            Changed();
            hint.Text = "The strokes are gone. Undo brings them back.";
        }

        void DrawRough(Graphics g, Func<double, double, PointF> at, double z, bool live)
        {
            if (roughRuns == null) roughRuns = WorldLayout.Runs(world.Rough);
            for (int i = 0; i < RoughTiles.Kinds.Length; i++)
                using (var fill = new SolidBrush(Color.FromArgb(225, RoughTiles.Colors[i])))
                {
                    var boxes = roughRuns.Where(r => r.Key == RoughTiles.Kinds[i])
                        .Select(r => new RectangleF(at(r.Value.X, r.Value.Y), new SizeF((float)(r.Value.Width * z), (float)z))).ToArray();
                    if (boxes.Length > 0) g.FillRectangles(fill, boxes);
                }
            if (!live || roughKind == 0) return;
            var t = TileAt(mouse);
            if (roughSize == WholeRoom)
            {
                var r = RoomAt(mouse);
                if (r != null) using (var pen = new Pen(Color.White, 3)) g.DrawRectangle(pen, at(r.X, r.Y).X, at(r.X, r.Y).Y, (float)(r.W * z), (float)(r.H * z));
                return;
            }
            var p = at(t.X - (roughSize - 1) / 2, t.Y - (roughSize - 1) / 2);
            float size = Math.Max(3, (float)(roughSize * z));
            using (var dark = new Pen(Color.Black, 3)) using (var light = new Pen(Color.White, 1))
                foreach (var pen in new[] { dark, light })
                    if (roughSize < 4) g.DrawRectangle(pen, p.X, p.Y, size, size); else g.DrawEllipse(pen, p.X, p.Y, size, size);
        }

        // ---- turning strokes into tiles

        /// <summary>The tile for a stroke in an area: the one that was picked, or else the best guess. -1 if the area has none.</summary>
        int RoughTile(int area, char kind)
        {
            int tile;
            string key = area.ToString("X2") + kind;
            if (world.RoughTiles.TryGetValue(key, out tile)) return tile;
            var best = RoughTiles.For(area, kind).FirstOrDefault();
            if (best == null) return -1;
            return world.RoughTiles[key] = best.Tile; // kept, so that later fills match this one
        }

        /// <summary>Fills the rooms under the strokes, and says what happened.</summary>
        public string FillRooms() { return FillRooms(Enumerable.Reverse(world.Rooms).Where(Visible), null); } // the room on top wins where two overlap

        /// <summary>The same for some of the rooms, the first one first, and only for the strokes that `where` lets through.</summary>
        internal string FillRooms(IEnumerable<PlacedRoom> into, Func<Point, bool> where)
        {
            if (!world.Rough.Keys.Any(where ?? (t => true))) return "Paint some strokes first: pick Road, Water, Cliff, Ground or Forest, and drag on the " + (where == null ? "board." : "map.");
            main.FirstPhase();
            var state = world.ToString();
            var cells = new List<Filled>();
            var done = new List<Point>();
            var rooms = new HashSet<string>();
            var missing = new SortedSet<string>();
            var covered = new HashSet<Point>();
            foreach (var r in into)
            {
                var under = new List<KeyValuePair<Point, char>>();
                for (int y = r.Y; y < r.Y + r.H; y++)
                    for (int x = r.X; x < r.X + r.W; x++)
                    {
                        var p = new Point(x, y);
                        char kind;
                        if (world.Rough.TryGetValue(p, out kind) && (where == null || where(p)) && covered.Add(p)) under.Add(new KeyValuePair<Point, char>(p, kind));
                    }
                if (under.Count == 0) continue;
                var room = Loaded(r.Area, r.Room);
                if (room == null || !room.Bg2Exists) { missing.Add(NameOf(r) + " has no ground layer to paint on"); continue; }
                int top = room.Bg1Exists && !room.TopIsPicture ? RoughTiles.ClearTop(r.Area) : -1;
                if (roughEdges.Checked)
                {
                    var had = under.Count;
                    under = FillWithEdges(r, room, under, top, cells, done);
                    if (under.Count < had) rooms.Add(r.Id);
                }
                foreach (var u in under)
                {
                    if (u.Value == 'T') { missing.Add(roughEdges.Checked ? AreaName(r.Area) + " has no trees that Auto edges knows" : "forest strokes need Auto edges on"); continue; }
                    int tile = RoughTile(r.Area, u.Value);
                    if (tile < 0) { missing.Add(AreaName(r.Area) + " has no " + RoughTiles.Names[RoughTiles.Kinds.IndexOf(u.Value)].ToLower() + " tile"); continue; }
                    if (PinkTiles.For(r.Area, room, 2)[tile]) { missing.Add(NameOf(r) + " would show the " + RoughTiles.Names[RoughTiles.Kinds.IndexOf(u.Value)].ToLower() + " tile in pink"); continue; }
                    int at = (u.Key.Y - r.Y) * r.W + u.Key.X - r.X;
                    cells.Add(new Filled { Area = r.Area, Room = r.Room, W = r.W, Layer = 2, At = at, Old = room.GetTileData(2, at * 2), New = tile });
                    if (top >= 0) cells.Add(new Filled { Area = r.Area, Room = r.Room, W = r.W, Layer = 1, At = at, Old = room.GetTileData(1, at * 2), New = top });
                    done.Add(u.Key);
                    rooms.Add(r.Id);
                }
            }
            string left = missing.Count == 0 ? "" : " Not filled: " + string.Join("; ", missing.Take(4)) + (missing.Count > 4 ? "; and " + (missing.Count - 4) + " more" : "") + ".";
            if (done.Count == 0) return "No stroke could be turned into tiles." + (left == "" ? " None of them lies on a room yet." : left);
            Remember(state);
            world.Fills = Math.Max(world.Fills, fills.Count == 0 ? 0 : fills.Keys.Where(k => k <= world.Fills).DefaultIfEmpty(0).Max()) + 1;
            foreach (int k in fills.Keys.Where(k => k >= world.Fills).ToList()) fills.Remove(k);
            fills[world.Fills] = cells;
            foreach (var p in done) world.Rough.Remove(p);
            PutFilled(cells, false);
            roughRuns = null;
            Changed();
            int waiting = world.Rough.Count;
            return "Filled " + done.Count + " tiles in " + rooms.Count + (rooms.Count == 1 ? " room." : " rooms.") + left
                + (waiting > 0 && missing.Count == 0 && where == null ? " The other strokes wait until a room lies under them." : "") + " Undo takes it back.";
        }

        /// <summary>Fills the strokes that this area has edges for, and returns the ones that are left.</summary>
        List<KeyValuePair<Point, char>> FillWithEdges(PlacedRoom r, Room room, List<KeyValuePair<Point, char>> under, int top, List<Filled> cells, List<Point> done)
        {
            var auto = AutoTiles.For(r.Area, room);
            int size = room.roomSize.X * room.roomSize.Y;
            if (room.roomSize.X != r.W || room.roomSize.Y != r.H || room.GroundIsPicture) return under;
            var was = Enumerable.Range(0, size).Select(i => room.GetTileData(2, i * 2)).ToArray();
            var now = was;
            var upWas = top >= 0 ? Enumerable.Range(0, size).Select(i => room.GetTileData(1, i * 2)).ToArray() : null;
            var upNow = upWas == null ? null : (int[])upWas.Clone();
            var trees = upWas == null ? null : AutoTrees.For(r.Area, room);
            var left = new List<KeyValuePair<Point, char>>();
            // Strokes cover what was there, all of them at once, so that no old wall or bank gets in the way.
            Func<char, bool> known = k => k == 'T' ? trees != null && trees.Any : k == 'C' ? auto.High() != null : RoughTile(r.Area, k) >= 0 && (k == 'G' || auto.Of(RoughTile(r.Area, k)) != null);
            var covered = new HashSet<int>(under.GroupBy(u => u.Value).Where(g => known(g.Key)).SelectMany(g => g).Select(u => (u.Key.Y - r.Y) * r.W + u.Key.X - r.X));
            if (trees != null && trees.Any && covered.Count > 0)
            {
                // A tree that a stroke touches goes as a whole, so that no half of it is left standing.
                int[] bareUp, bareDown;
                trees.Draw(upNow, now, r.W, covered, true, 0, out bareUp, out bareDown);
                upNow = bareUp;
                now = bareDown;
            }
            now = (int[])auto.Clear(now, r.W, covered).Clone();
            foreach (int i in covered) now[i] = auto.Plain;
            foreach (char kind in "GCWR") // roads last, so that they run over the rest
            {
                var part = under.Where(u => u.Value == kind).ToList();
                if (part.Count == 0) continue;
                var places = new HashSet<int>(part.Select(u => (u.Key.Y - r.Y) * r.W + u.Key.X - r.X));
                int tile = kind == 'C' ? -1 : RoughTile(r.Area, kind);
                var family = kind == 'C' ? auto.High() : kind == 'G' ? null : auto.Of(tile);
                auto.Pick(family, tile);
                if (family == null && kind != 'G' || kind != 'C' && tile < 0 || kind == 'G' && auto.IsPink(tile)) { left.AddRange(part); continue; }
                if (kind == 'C') now = auto.Draw(family, now, r.W, places, false, places.First());
                else
                {
                    now = auto.Clear(now, r.W, places);
                    if (kind != 'G') now = auto.Draw(family, now, r.W, places, false);
                    else { now = (int[])now.Clone(); foreach (int i in places) now[i] = tile; }
                }
                if (upNow != null) foreach (int i in places) upNow[i] = top;
                done.AddRange(part.Select(u => u.Key));
            }
            // Forest last: trees stand on the ground that the other strokes left, where it is free.
            var forest = under.Where(u => u.Value == 'T').ToList();
            if (forest.Count > 0 && !known('T')) left.AddRange(forest);
            else if (forest.Count > 0)
            {
                var places = new HashSet<int>(forest.Select(u => (u.Key.Y - r.Y) * r.W + u.Key.X - r.X));
                int[] newUp, newDown;
                foreach (int i in places) upNow[i] = top;
                trees.Draw(upNow, now, r.W, places, false, places.Min(), out newUp, out newDown, 5);
                upNow = newUp;
                now = newDown;
                done.AddRange(forest.Select(u => u.Key));
            }
            if (upNow != null)
                for (int i = 0; i < size; i++)
                    if (upNow[i] != upWas[i]) cells.Add(new Filled { Area = r.Area, Room = r.Room, W = r.W, Layer = 1, At = i, Old = upWas[i], New = upNow[i] });
            for (int i = 0; i < size; i++)
                if (now[i] != was[i]) cells.Add(new Filled { Area = r.Area, Room = r.Room, W = r.W, Layer = 2, At = i, Old = was[i], New = now[i] });
            return left;
        }

        void PutFilled(List<Filled> cells, bool back)
        {
            foreach (var group in cells.GroupBy(c => new { c.Area, c.Room, c.W }))
            {
                var room = Loaded(group.Key.Area, group.Key.Room);
                if (room == null || room.roomSize.X != group.Key.W) continue; // resized since then
                int size = room.roomSize.X * room.roomSize.Y;
                using (room.InPhase(1)) foreach (var c in group)
                    if (c.At < size && room.GetTileData(c.Layer, c.At * 2) == (back ? c.New : c.Old)) // leave later drawing alone
                        room.SetTileData(c.Layer, c.At * 2, back ? c.Old : c.New);
                Project.Instance.AddPendingChange(new Bg2DataChange(group.Key.Area, group.Key.Room));
                if (group.Any(c => c.Layer == 1)) Project.Instance.AddPendingChange(new Bg1DataChange(group.Key.Area, group.Key.Room));
                pictures.Remove(IdOf(group.Key.Area, group.Key.Room));
                main.RoomFilled(group.Key.Area, group.Key.Room);
            }
            ForgetTints();
            walls.Clear();
        }

        /// <summary>After undo or redo: makes the rooms match the number of fills that the board has now.</summary>
        void StepFills(int was)
        {
            List<Filled> cells;
            for (; was > world.Fills; was--) if (fills.TryGetValue(was, out cells)) PutFilled(cells, true);
            for (; was < world.Fills; was++) if (fills.TryGetValue(was + 1, out cells)) PutFilled(cells, false);
            roughRuns = null;
        }

        // ---- picking tiles

        static string AreaName(int area)
        {
            string name;
            return Project.Instance.roomNames.TryGetValue(Tuple.Create(area, -1), out name) && name.Trim() != "" ? name : "Area " + area.ToString("X2");
        }

        void ListRoughTiles()
        {
            var items = roughTileMenu.DropDownItems;
            items.Clear();
            if (selected == null) { items.Add(new ToolStripMenuItem("Click a room on the board first") { Enabled = false }); return; }
            int area = selected.Area;
            var room = Loaded(area, selected.Room);
            items.Add(new ToolStripMenuItem("In " + AreaName(area) + ":") { Enabled = false });
            for (int i = 0; i < RoughTiles.Kinds.Length; i++)
            {
                char kind = RoughTiles.Kinds[i];
                if (kind == 'T') continue; // trees are planted, not filled with one tile
                string name = RoughTiles.Names[i];
                int now = RoughTile(area, kind);
                var top = new ToolStripMenuItem(name + (now < 0 ? " (none found)" : ""));
                if (now >= 0) top.Image = room.TilePicture(2, now);
                foreach (var c in RoughTiles.For(area, kind).Take(20))
                {
                    int tile = c.Tile;
                    top.DropDownItems.Add(new ToolStripMenuItem("Tile " + tile.ToString("X3"), room.TilePicture(2, tile), (s, e) => Try(() => UseRoughTile(area, kind, tile))) { Checked = tile == now });
                }
                int drawn = main.PickedTile(area);
                top.DropDownItems.Add(new ToolStripMenuItem("The tile picked on the drawing map", drawn < 0 ? null : room.TilePicture(2, drawn), (s, e) => Try(() => UseRoughTile(area, kind, drawn))) { Enabled = drawn >= 0 });
                items.Add(top);
            }
        }

        void UseRoughTile(int area, char kind, int tile)
        {
            Remember();
            world.RoughTiles[area.ToString("X2") + kind] = tile;
            Changed();
            hint.Text = RoughTiles.Names[RoughTiles.Kinds.IndexOf(kind)] + " in " + AreaName(area) + " uses tile " + tile.ToString("X3") + " from the next fill on.";
        }
    }

    public partial class MainWindow
    {
        /// <summary>The bottom tile that is picked in the tile list, if that area is open. Otherwise -1.</summary>
        public int PickedTile(int area) { return currentRoom != null && currentArea == area && selectedLayer == 2 ? selectedTileData : -1; }

        /// <summary>Shows the new tiles if this room is open.</summary>
        public void RoomFilled(int area, int room)
        {
            if (neighbors.Any(n => n.Room.Area == area && n.Room.Room == room)) FindNeighbors(true);
            if (currentRoom == null || currentArea != area || currentRoom.Index != room) return;
            mapLayers = currentRoom.DrawRoom(currentArea, true, true);
            UpdateViewLayer(viewLayer);
        }
    }
}
