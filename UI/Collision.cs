using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using MinishMaker.Core;
using PlacedRoom = MinishMaker.Core.WorldLayout.PlacedRoom;

namespace MinishMaker.UI
{
    /// <summary>What stops Link on each tile of a room, read from the ROM's own tables.</summary>
    public partial class Collision
    {
        [Flags]
        public enum Show { None = 0, Blocked = 1, Water = 2, OneWay = 4, Floor = 8 }

        enum Kind { Open, Solid, Corners, Partly, Water, Shallow, Hole, Climb, Doorway, Ledge, Push }

        struct Tile
        {
            public Kind Kind;
            public int Corners; // 8 top left, 4 top right, 2 bottom left, 1 bottom right
            public int X, Y;    // the way that Link goes over a ledge
            public int Type;
        }

        const int BlockTable = 0xB3E80, ActTable = 0xB37A0, Types = 1396;
        static byte[] blocks, acts;
        static ROM of;

        readonly Tile[,] tiles;
        readonly int w, h;

        static Tile Read(int type)
        {
            var tile = ReadKind(type);
            tile.Type = type;
            return tile;
        }

        /// <summary>The game's own two numbers for a type: what stops Link there, and what the tile does.</summary>
        public static void Raw(int type, out int block, out int act)
        {
            Read(type);
            bool known = type >= 0 && type < Types;
            block = known ? blocks[type] : 255;
            act = known ? acts[type] : 0;
        }

        /// <summary>What a type does, in words. Empty for open ground.</summary>
        public static string TypeWords(int type)
        {
            var one = new Collision();
            one.tiles[0, 0] = Read(type);
            return one.Words(Point.Empty);
        }

        Collision() { w = h = 1; tiles = new Tile[1, 1]; }

        static Tile ReadKind(int type)
        {
            if (of != ROM.Instance)
            {
                blocks = ROM.Instance.reader.ReadBytes(Types, BlockTable);
                acts = ROM.Instance.reader.ReadBytes(Types, ActTable);
                of = ROM.Instance;
            }
            if (type < 0 || type >= Types) return new Tile { Kind = Kind.Solid };
            int block = blocks[type], act = acts[type];
            int x = 0, y = 0;
            switch (act)
            {
                case 42: case 64: y = 1; break;
                case 43: case 65: y = -1; break;
                case 44: case 66: x = 1; break;
                case 45: case 67: x = -1; break;
                case 76: x = 1; y = -1; break;
                case 77: x = 1; y = 1; break;
                case 78: x = -1; y = -1; break;
                case 79: x = -1; y = 1; break;
            }
            if (x != 0 || y != 0) return new Tile { Kind = block == 0 ? Kind.Push : Kind.Ledge, X = x, Y = y };
            if (act == 16) return new Tile { Kind = Kind.Water };
            if (act == 13) return new Tile { Kind = Kind.Hole };
            if (act == 80 || act == 81 || act == 83 || act == 63) return new Tile { Kind = Kind.Climb };
            if ((act == 40 || act == 41) && block != 15 && block != 255) return new Tile { Kind = Kind.Doorway };
            if (act == 15 && (block == 0 || block > 15)) return new Tile { Kind = Kind.Shallow };
            if (block == 0) return new Tile { Kind = Kind.Open };
            if (block == 15 || block == 255) return new Tile { Kind = Kind.Solid };
            return block < 15 ? new Tile { Kind = Kind.Corners, Corners = block } : new Tile { Kind = Kind.Partly };
        }

        public enum Surface { Open, Path, Solid, Water, Shallow, Other }

        /// <summary>The same for two types that the game treats alike when Link walks on them or uses an item. Kinds 0 to 7 are all plain ground.</summary>
        public static string Behaviour(int type)
        {
            Read(type);
            return type < 0 || type >= Types ? "?" + type : blocks[type] + "," + (acts[type] < 8 ? 0 : acts[type]) + "," + ClearedBy(type);
        }

        /// <summary>What a tile does, in the few sorts that rough strokes need.</summary>
        public static Surface SurfaceOf(Room room, int number, int layer = 2)
        {
            byte[] type = null;
            if (number < 0 || number >= 0x800 || room.GetMetaTileData(ref type, number, layer) == null || type == null) return Surface.Other;
            int value = type[0] | type[1] << 8;
            switch (Read(value).Kind)
            {
                case Kind.Open: return acts[value] == 10 ? Surface.Path : acts[value] == 0 || acts[value] == 9 ? Surface.Open : Surface.Other; // 9 is grass and soil, 10 is paving
                case Kind.Solid: return Surface.Solid;
                case Kind.Water: return Surface.Water;
                case Kind.Shallow: return Surface.Shallow;
                default: return Surface.Other;
            }
        }

        /// <summary>Shows walls that were marked with the Climbable brush as climbable.</summary>
        public Collision Mark(IEnumerable<Point> climb)
        {
            foreach (var t in climb)
                if (t.X >= 0 && t.Y >= 0 && t.X < w && t.Y < h) tiles[t.X, t.Y] = new Tile { Kind = Kind.Climb };
            return this;
        }

        public Collision(Room room)
        {
            w = room.roomSize.X;
            h = room.roomSize.Y;
            tiles = new Tile[w, h];
            // Many dungeon rooms have an empty bottom layer and their walls on the top one. Our build uses the same rule.
            if (!room.Bg2Exists || !Fill(room, 2))
                if (room.Bg1Exists && !Fill(room, 1) && room.Bg2Exists) Fill(room, 2);
        }

        /// <summary>A list of tiles of a layer, in rows, as in the tile panel. -1 is a gap.</summary>
        public Collision(Room room, int layer, int columns, int[] list)
        {
            w = columns;
            h = list.Length / columns;
            tiles = new Tile[w, h];
            for (int i = 0; i < w * h; i++)
            {
                byte[] type = null, look = list[i] < 0 ? null : room.GetMetaTileData(ref type, list[i], layer);
                tiles[i % w, i / w] = type == null || type.Length < 2 || look == null || look.All(b => b == 0) ? new Tile { Type = -1 } : Read(type[0] | type[1] << 8);
            }
        }

        public static readonly string[] Sorts = { "Open ground", "Blocked", "Swimming", "Shallow water", "Holes", "Hurts Link", "Slows or slides", "Dirt to dig", "Can be cleared", "One way", "Climbing", "Doorways", "Switches and panels" };

        bool Is(Tile t, string sort)
        {
            if (t.Type < 0) return false; // an empty place in the list
            var floor = FloorOf(t.Type);
            string letter = floor == null ? "" : floor.Letter;
            switch (sort)
            {
                case "Open ground": return t.Kind == Kind.Open && letter == "";
                case "Blocked": return t.Kind == Kind.Solid || t.Kind == Kind.Corners || t.Kind == Kind.Partly;
                case "Swimming": return t.Kind == Kind.Water || letter == "W";
                case "Shallow water": return t.Kind == Kind.Shallow;
                case "Holes": return t.Kind == Kind.Hole || letter == "H" || letter == "F";
                case "Hurts Link": return letter == "S" || letter == "L" || letter == "M";
                case "Slows or slides": return letter == "D" || letter == "I" || letter == "M";
                case "Dirt to dig": return letter == "G";
                case "Can be cleared": return floor != null && (letter == "X" || floor.Words.Contains("Cleared by"));
                case "One way": return t.Kind == Kind.Ledge || t.Kind == Kind.Push;
                case "Climbing": return t.Kind == Kind.Climb;
                case "Doorways": return t.Kind == Kind.Doorway;
                case "Switches and panels": return letter == "B" || letter == "C";
                default: return true;
            }
        }

        /// <summary>How many places of a list hold a tile.</summary>
        public int Tiles { get { return tiles.Cast<Tile>().Count(t => t.Type >= 0); } }

        public List<Point> Find(string sort)
        {
            var found = new List<Point>();
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    if (Is(tiles[x, y], sort)) found.Add(new Point(x, y));
            return found;
        }

        /// <summary>Darkens the tiles that are not of a sort.</summary>
        public void Dim(Graphics g, string sort, int size, Rectangle part)
        {
            using (var dark = new SolidBrush(Color.FromArgb(205, 24, 24, 30)))
                for (int y = Math.Max(0, part.Top); y < Math.Min(h, part.Bottom); y++)
                    for (int x = Math.Max(0, part.Left); x < Math.Min(w, part.Right); x++)
                        if (!Is(tiles[x, y], sort)) g.FillRectangle(dark, x * size, y * size, size, size);
        }

        /// <summary>Reads one layer. False if nothing on it is in Link's way.</summary>
        bool Fill(Room room, int layer)
        {
            var known = new Dictionary<int, Tile>();
            bool any = false;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int number = room.GetTileData(layer, (y * w + x) * 2);
                    Tile tile;
                    if (!known.TryGetValue(number, out tile))
                    {
                        byte[] type = null;
                        if (number >= 0) room.GetMetaTileData(ref type, number, layer);
                        known[number] = tile = type == null ? new Tile() : Read(type[0] | type[1] << 8);
                    }
                    tiles[x, y] = tile;
                    any |= tile.Kind != Kind.Open;
                }
            return any;
        }

        static Show Group(Kind kind)
        {
            switch (kind)
            {
                case Kind.Solid: case Kind.Corners: case Kind.Partly: return Show.Blocked;
                case Kind.Water: case Kind.Shallow: case Kind.Hole: return Show.Water;
                case Kind.Ledge: case Kind.Push: case Kind.Climb: case Kind.Doorway: return Show.OneWay;
                default: return Show.None;
            }
        }

        /// <summary>A floor that does something to Link, or that he can clear away.</summary>
        class Floor
        {
            public string Letter, Words;
            public Color Color;
        }

        static readonly Dictionary<int, Floor> floors = new Dictionary<int, Floor>();
        static ROM floorsOf;

        static Floor FloorOf(int type)
        {
            if (floorsOf != ROM.Instance) { floors.Clear(); floorsOf = ROM.Instance; }
            Floor floor;
            if (!floors.TryGetValue(type, out floor)) floors[type] = floor = ReadFloor(type);
            return floor;
        }

        static Floor ReadFloor(int type)
        {
            if (type < 0 || type >= Types) return null;
            string letter = "", words = "", clear = ClearedBy(type);
            var color = Color.White;
            switch (acts[type])
            {
                case 8: letter = "F"; color = Color.Orange; words = "Cracked floor: it breaks if Link stands still on it. Tiny Link is light enough to stay."; break;
                case 17: letter = "W"; color = Color.DeepSkyBlue; words = "Rushing water: it sweeps Link down the screen."; break;
                case 18: letter = "I"; color = Color.PaleTurquoise; words = "Ice: Link slides on it."; break;
                case 19: letter = "M"; color = Color.YellowGreen; words = "Swamp: it slows Link, and he sinks and gets hurt if he stays too long."; break;
                case 22: case 23: letter = "D"; color = Color.Khaki; words = "Dust: it slows Link down."; break;
                case 24: letter = "S"; color = Color.OrangeRed; words = "Spikes: they hurt Link and push him back."; break;
                case 25: letter = "H"; color = Color.Violet; words = "A small hole: Link drops in and jumps out again, and the Cane of Pacci makes it launch him. Tiny Link falls down it."; break;
                case 27: case 29: letter = "B"; color = Color.Gold; words = "A floor switch."; break;
                case 86: letter = "G"; color = Color.SandyBrown; words = "Dirt: Link can dig through it with the Mole Mitts."; break;
                case 87: letter = "C"; color = Color.Aquamarine; words = "Clone panel: a charged sword makes copies of Link here."; break;
                case 90: letter = "L"; color = Color.OrangeRed; words = "Lava: it hurts Link."; break;
                case 98: letter = "S"; color = Color.OrangeRed; words = "This hurts Link and pushes him back."; break;
                case 101: case 102: case 103: case 104: case 105: case 106: case 107: case 108: case 109: case 110: case 111:
                    letter = "T"; color = Color.Silver; words = "Minecart track."; break;
                default:
                    if (clear == "") return null;
                    if (clear == Dig) return new Floor { Letter = "", Words = clear }; // nearly all soil, so it gets no mark
                    letter = "X"; color = Color.LightGreen; break;
            }
            return new Floor { Letter = letter, Color = color, Words = (words + " " + clear).Trim() };
        }

        /// <summary>What Link can use to clear a tile away, from the game's own list. Empty if nothing does.</summary>
        const string Dig = "The Mole Mitts can dig here.";

        static string ClearedBy(int type)
        {
            int uses = UsesOn(type);
            if (uses < 0) return "";
            Func<int, bool> can = use => (uses >> use & 1) != 0;
            var by = new List<string>();
            if (can(0)) by.Add("the sword"); else if (can(1)) by.Add("the sword with the Rock Breaker skill");
            if (can(2)) by.Add("the boomerang");
            if (can(3)) by.Add("bombs");
            if (can(4)) by.Add("arrows");
            if (can(5) || can(14)) by.Add("the Gust Jar");
            if (can(13) && by.Count > 0) by.Add("the Mole Mitts");
            string words = by.Count == 0 ? "" : "Cleared by " + (by.Count == 1 ? by[0] : string.Join(", ", by.Take(by.Count - 1)) + " or " + by.Last()) + ".";
            if (can(6)) words = (words + " Link can lift it.").Trim();
            if (words == "" && can(13)) words = Dig;
            return words;
        }

        /// <summary>One bit for each way to clear a tile, or -1 if it isn't in the game's list.</summary>
        static int UsesOn(int type)
        {
            const int Keys = 0x46A4, Entries = 0x47F6;
            var reader = ROM.Instance.reader;
            for (int at = Keys; at < Entries; at += 4)
            {
                var pair = reader.ReadBytes(4, at);
                int key = pair[0] | pair[1] << 8;
                if (key == 0) break;
                if (key != type) continue;
                var entry = reader.ReadBytes(2, Entries + (pair[2] | pair[3] << 8) * 8);
                return entry[0] | entry[1] << 8;
            }
            return -1;
        }

        /// <summary>Marks the special floors with a letter.</summary>
        void DrawFloors(Graphics g, int size, Rectangle part)
        {
            using (var font = new Font(FontFamily.GenericSansSerif, size * .62f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var middle = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                for (int y = Math.Max(0, part.Top); y < Math.Min(h, part.Bottom); y++)
                    for (int x = Math.Max(0, part.Left); x < Math.Min(w, part.Right); x++)
                    {
                        var floor = tiles[x, y].Kind == Kind.Climb ? null : FloorOf(tiles[x, y].Type);
                        if (floor == null || floor.Letter == "") continue;
                        var box = new Rectangle(x * size, y * size, size, size);
                        using (var tint = new SolidBrush(Color.FromArgb(110, floor.Color))) g.FillRectangle(tint, box);
                        float d = size * .14f;
                        using (var dark = new SolidBrush(Color.FromArgb(190, 20, 20, 30))) g.FillEllipse(dark, box.X + d, box.Y + d, size - 2 * d, size - 2 * d);
                        using (var ink = new SolidBrush(floor.Color)) g.DrawString(floor.Letter, font, ink, new RectangleF(box.X - 2, box.Y, size + 4, size), middle);
                    }
        }

        /// <summary>Tints the tiles. A tile is `size` pixels wide.</summary>
        public void Draw(Graphics g, Show show, int size, Rectangle part)
        {
            if ((show & Show.Floor) != 0) DrawFloors(g, size, part);
            using (var red = new SolidBrush(Color.FromArgb(120, 230, 30, 30)))
            using (var hatch = new HatchBrush(HatchStyle.WideUpwardDiagonal, Color.FromArgb(150, 230, 30, 30), Color.Transparent))
            using (var blue = new SolidBrush(Color.FromArgb(130, 20, 70, 255)))
            using (var pale = new SolidBrush(Color.FromArgb(90, 90, 210, 255)))
            using (var dark = new SolidBrush(Color.FromArgb(170, 20, 0, 40)))
            using (var green = new SolidBrush(Color.FromArgb(120, 40, 220, 70)))
            using (var violet = new SolidBrush(Color.FromArgb(110, 190, 90, 255)))
            using (var yellow = new SolidBrush(Color.FromArgb(150, 255, 200, 0)))
                for (int y = Math.Max(0, part.Top); y < Math.Min(h, part.Bottom); y++)
                    for (int x = Math.Max(0, part.Left); x < Math.Min(w, part.Right); x++)
                    {
                        var t = tiles[x, y];
                        var on = Group(t.Kind);
                        if (t.Kind == Kind.Ledge && (show & Show.OneWay) == 0) on = Show.Blocked; // it is still a wall from the other side
                        if ((show & on) == 0) continue;
                        var box = new Rectangle(x * size, y * size, size, size);
                        int half = size / 2;
                        switch (t.Kind)
                        {
                            case Kind.Solid: g.FillRectangle(red, box); break;
                            case Kind.Partly: g.FillRectangle(hatch, box); break;
                            case Kind.Water: g.FillRectangle(blue, box); break;
                            case Kind.Shallow: g.FillRectangle(pale, box); break;
                            case Kind.Hole: g.FillRectangle(dark, box); break;
                            case Kind.Climb: g.FillRectangle(green, box); break;
                            case Kind.Doorway: g.FillRectangle(violet, box); break;
                            case Kind.Corners:
                                for (int i = 0; i < 4; i++)
                                    if ((t.Corners & 8 >> i) != 0) g.FillRectangle(red, box.X + i % 2 * half, box.Y + i / 2 * half, half, half);
                                break;
                            default:
                                if (on == Show.Blocked) { g.FillRectangle(red, box); break; }
                                g.FillRectangle(yellow, box);
                                Arrow(g, box, t.X, t.Y);
                                break;
                        }
                    }
        }

        static void Arrow(Graphics g, Rectangle box, int dx, int dy)
        {
            float r = box.Width * .38f, k = dx != 0 && dy != 0 ? .7071f : 1, x = dx * k, y = dy * k;
            float cx = box.X + box.Width / 2f, cy = box.Y + box.Height / 2f;
            g.FillPolygon(Brushes.Black, new[] {
                new PointF(cx + x * r, cy + y * r),
                new PointF(cx - x * r * .6f - y * r * .9f, cy - y * r * .6f + x * r * .9f),
                new PointF(cx - x * r * .6f + y * r * .9f, cy - y * r * .6f - x * r * .9f) });
        }

        /// <summary>One sentence about a tile, or nothing for open ground.</summary>
        public string Words(Point p)
        {
            if (p.X < 0 || p.Y < 0 || p.X >= w || p.Y >= h) return "";
            var floor = tiles[p.X, p.Y].Kind == Kind.Climb ? null : FloorOf(tiles[p.X, p.Y].Type);
            string words = KindWords(p);
            if (floor != null && floor.Letter == "") return (words == "" ? "Open ground." : words) + " " + floor.Words;
            // A bush or a rock is blocked until it is cleared, so both are worth saying.
            return floor == null ? words : floor.Letter == "X" && words != "" ? "In the way until it is cleared. " + floor.Words : floor.Words;
        }

        string KindWords(Point p)
        {
            var t = tiles[p.X, p.Y];
            string way = (t.Y < 0 ? "up" : t.Y > 0 ? "down" : "") + (t.X != 0 && t.Y != 0 ? " and " : "") + (t.X < 0 ? "left" : t.X > 0 ? "right" : "");
            switch (t.Kind)
            {
                case Kind.Solid: return "Blocked: Link can't walk here.";
                case Kind.Corners: return "Partly blocked: only the red part stops Link.";
                case Kind.Partly: return "Partly blocked: a slanted, thin or special edge.";
                case Kind.Water: return "Deep water: Link swims here until his stamina runs out.";
                case Kind.Shallow: return "Shallow water: Link can walk here, but tiny Link has to swim.";
                case Kind.Hole: return "A hole: Link falls in.";
                case Kind.Climb: return "Link can climb here, both ways.";
                case Kind.Doorway: return "A doorway.";
                case Kind.Ledge: return "One way: Link can hop " + way + " here, but not come back.";
                case Kind.Push: return "This tile pushes Link " + way + ".";
                default: return "";
            }
        }

        public static readonly string[] Labels = { "Show blocked tiles (red)", "Show water and holes (blue)", "Show one-way, climbing, doors (yellow)", "Show special floors (letters)" };
    }

    public partial class MainWindow
    {
        readonly ToolStripMenuItem[] collisionItems = new ToolStripMenuItem[Collision.Labels.Length];
        ToolStripButton collisionButton;
        ToolStripStatusLabel tileText; // what the tile under the mouse does

        Collision.Show ShownCollision()
        {
            var show = Collision.Show.None;
            if (collisionButton.Checked)
                for (int i = 0; i < Collision.Labels.Length; i++) if (collisionItems[i].Checked) show |= (Collision.Show)(1 << i);
            return show;
        }

        void SetUpCollision()
        {
            collisionButton = new ToolStripButton("Show collision")
            {
                CheckOnClick = true, DisplayStyle = ToolStripItemDisplayStyle.Text,
                ToolTipText = "Red: blocked. Blue: deep water. Dark: a hole. Yellow arrow: one way.\nGreen: Link can climb. Violet: a doorway. No tint: open ground.\nLetters: D dust, S spikes, H small hole, F cracked floor, I ice, M swamp, W rushing water, L lava, B switch, C clone panel, T track, G dirt to dig, X can be cleared.\nPoint at a tile to read what it does, at the bottom of the window. The View menu picks which ones show."
            };
            collisionButton.CheckedChanged += (s, e) => mapGridBox.Invalidate();
            toolStrip.Items.Add(collisionButton);
            viewToolStripMenuItem.DropDownItems.Add(new ToolStripSeparator());
            for (int i = 0; i < Collision.Labels.Length; i++)
            {
                collisionItems[i] = new ToolStripMenuItem(Collision.Labels[i]) { CheckOnClick = true, Checked = true };
                collisionItems[i].CheckedChanged += (s, e) => mapGridBox.Invalidate();
                collisionItems[i].Click += (s, e) => { if (((ToolStripMenuItem)s).Checked) collisionButton.Checked = true; };
                viewToolStripMenuItem.DropDownItems.Add(collisionItems[i]);
            }
            tileText = new ToolStripStatusLabel { Spring = true, TextAlign = ContentAlignment.MiddleRight };
            bottomStatusStrip.Items.Add(tileText);
            mapGridBox.MouseMove += (s, e) =>
            {
                var t = HoverTile();
                string words = t == null ? "" : SeenCollision().Words(t.Value);
                tileText.Text = words == "" && t != null ? "Open ground." : words;
            };
            mapGridBox.MouseLeave += (s, e) => tileText.Text = "";
        }

        Collision SeenCollision() { return ShowsOriginal ? new Collision(originalRoom) : new Collision(currentRoom).Mark(ClimbHere()); }

        void DrawCollision(Graphics g)
        {
            var show = ShownCollision();
            if (show == Collision.Show.None) return;
            var c = g.VisibleClipBounds;
            var part = Rectangle.FromLTRB((int)Math.Floor(c.Left / 16), (int)Math.Floor(c.Top / 16), (int)Math.Ceiling(c.Right / 16), (int)Math.Ceiling(c.Bottom / 16));
            SeenCollision().Draw(g, show, 16, part); // read again each time, so it follows what you draw
        }
    }

    public partial class WorldWindow
    {
        readonly CheckBox[] showCollision = Collision.Labels.Select(t => new CheckBox { Text = t, Dock = DockStyle.Top, Height = 23 }).ToArray();
        readonly Dictionary<string, Bitmap> tints = new Dictionary<string, Bitmap>();

        void SetUpCollision(ShowPanel side)
        {
            foreach (var box in showCollision)
            {
                box.CheckedChanged += (s, e) => { ForgetTints(); board.Invalidate(); };
                side.Add(box);
            }
        }

        void ForgetTints()
        {
            foreach (var b in tints.Values) b.Dispose();
            tints.Clear();
        }

        /// <summary>The tint of a room, or null while there is none to show.</summary>
        Bitmap Tint(PlacedRoom r)
        {
            var show = Collision.Show.None;
            for (int i = 0; i < Collision.Labels.Length; i++) if (showCollision[i].Checked) show |= (Collision.Show)(1 << i);
            if (show == Collision.Show.None) return null;
            Bitmap tint;
            if (tints.TryGetValue(r.Id, out tint)) return tint;
            tint = new Bitmap(r.W * 8, r.H * 8);
            Room room = null;
            try { room = main.OriginalOn ? Room.Original(r.Area, r.Room) : Loaded(r.Area, r.Room); }
            catch (Exception) { } // a room that can't be read has no tint
            if (room != null)
                using (room.InPhase(1)) using (var g = Graphics.FromImage(tint))
                    new Collision(room).Mark(main.OriginalOn ? new Point[0] : ClimbIn(r.Area, r.Room)).Draw(g, show, 8, new Rectangle(0, 0, r.W, r.H));
            return tints[r.Id] = tint;
        }
    }
}
