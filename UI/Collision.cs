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
    public class Collision
    {
        [Flags]
        public enum Show { None = 0, Blocked = 1, Water = 2, OneWay = 4 }

        enum Kind { Open, Solid, Corners, Partly, Water, Shallow, Hole, Climb, Doorway, Ledge, Push }

        struct Tile
        {
            public Kind Kind;
            public int Corners; // 8 top left, 4 top right, 2 bottom left, 1 bottom right
            public int X, Y;    // the way that Link goes over a ledge
        }

        const int BlockTable = 0xB3E80, ActTable = 0xB37A0, Types = 1396;
        static byte[] blocks, acts;
        static ROM of;

        readonly Tile[,] tiles;
        readonly int w, h;

        static Tile Read(int type)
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
            if (act == 13 || act == 25) return new Tile { Kind = Kind.Hole };
            if (act == 80 || act == 81 || act == 83 || act == 63) return new Tile { Kind = Kind.Climb };
            if ((act == 40 || act == 41) && block != 15 && block != 255) return new Tile { Kind = Kind.Doorway };
            if (act == 15 && (block == 0 || block > 15)) return new Tile { Kind = Kind.Shallow };
            if (block == 0) return new Tile { Kind = Kind.Open };
            if (block == 15 || block == 255) return new Tile { Kind = Kind.Solid };
            return block < 15 ? new Tile { Kind = Kind.Corners, Corners = block } : new Tile { Kind = Kind.Partly };
        }

        public enum Surface { Open, Path, Solid, Water, Shallow, Other }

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

        /// <summary>Tints the tiles. A tile is `size` pixels wide.</summary>
        public void Draw(Graphics g, Show show, int size, Rectangle part)
        {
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
            var t = tiles[p.X, p.Y];
            string way = (t.Y < 0 ? "up" : t.Y > 0 ? "down" : "") + (t.X != 0 && t.Y != 0 ? " and " : "") + (t.X < 0 ? "left" : t.X > 0 ? "right" : "");
            switch (t.Kind)
            {
                case Kind.Solid: return "Blocked: Link can't walk here.";
                case Kind.Corners: return "Partly blocked: only the red part stops Link.";
                case Kind.Partly: return "Partly blocked: a slanted, thin or special edge.";
                case Kind.Water: return "Deep water: Link needs to be able to swim.";
                case Kind.Shallow: return "Shallow water: Link can walk here.";
                case Kind.Hole: return "A hole: Link falls in.";
                case Kind.Climb: return "Link can climb here, both ways.";
                case Kind.Doorway: return "A doorway.";
                case Kind.Ledge: return "One way: Link can hop " + way + " here, but not come back.";
                case Kind.Push: return "This tile pushes Link " + way + ".";
                default: return "";
            }
        }

        public static readonly string[] Labels = { "Show blocked tiles (red)", "Show water and holes (blue)", "Show one-way, climbing, doors (yellow)" };
    }

    public partial class MainWindow
    {
        readonly ToolStripMenuItem[] collisionItems = new ToolStripMenuItem[3];
        ToolStripButton collisionButton;

        Collision.Show ShownCollision()
        {
            var show = Collision.Show.None;
            if (collisionButton.Checked)
                for (int i = 0; i < 3; i++) if (collisionItems[i].Checked) show |= (Collision.Show)(1 << i);
            return show;
        }

        void SetUpCollision()
        {
            collisionButton = new ToolStripButton("Show collision")
            {
                CheckOnClick = true, DisplayStyle = ToolStripItemDisplayStyle.Text,
                ToolTipText = "Red: blocked. Blue: deep water. Dark: a hole. Yellow arrow: one way.\nGreen: Link can climb. Violet: a doorway. No tint: open ground. The View menu picks which ones show."
            };
            collisionButton.CheckedChanged += (s, e) => mapGridBox.Invalidate();
            toolStrip.Items.Add(collisionButton);
            viewToolStripMenuItem.DropDownItems.Add(new ToolStripSeparator());
            for (int i = 0; i < 3; i++)
            {
                collisionItems[i] = new ToolStripMenuItem(Collision.Labels[i]) { CheckOnClick = true, Checked = true };
                collisionItems[i].CheckedChanged += (s, e) => mapGridBox.Invalidate();
                collisionItems[i].Click += (s, e) => { if (((ToolStripMenuItem)s).Checked) collisionButton.Checked = true; };
                viewToolStripMenuItem.DropDownItems.Add(collisionItems[i]);
            }
            string last = null;
            mapGridBox.MouseMove += (s, e) =>
            {
                int at = mapGridBox.HoverIndex;
                if (Linking || e.Button != MouseButtons.None || currentRoom == null || at < 0) return;
                string words = ShownCollision() == Collision.Show.None ? ""
                    : new Collision(currentRoom).Mark(ClimbHere()).Words(new Point(at % currentRoom.roomSize.X, at / currentRoom.roomSize.X));
                if (words != "" && !statusText.Text.StartsWith("In the original game: ")) statusText.Text = last = words;
                else if (words == "" && last != null && statusText.Text == last) statusText.Text = "";
            };
        }

        void DrawCollision(Graphics g)
        {
            var show = ShownCollision();
            if (show == Collision.Show.None) return;
            var c = g.VisibleClipBounds;
            var part = Rectangle.FromLTRB((int)Math.Floor(c.Left / 16), (int)Math.Floor(c.Top / 16), (int)Math.Ceiling(c.Right / 16), (int)Math.Ceiling(c.Bottom / 16));
            new Collision(currentRoom).Mark(ClimbHere()).Draw(g, show, 16, part); // read again each time, so it follows what you draw
        }
    }

    public partial class WorldWindow
    {
        readonly CheckBox[] showCollision = Collision.Labels.Select(t => new CheckBox { Text = t, Dock = DockStyle.Top, Height = 26 }).ToArray();
        readonly Dictionary<string, Bitmap> tints = new Dictionary<string, Bitmap>();

        void SetUpCollision(Control side)
        {
            foreach (var box in showCollision.Reverse())
            {
                box.CheckedChanged += (s, e) => { ForgetTints(); board.Invalidate(); };
                side.Controls.Add(box);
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
            for (int i = 0; i < 3; i++) if (showCollision[i].Checked) show |= (Collision.Show)(1 << i);
            if (show == Collision.Show.None) return null;
            Bitmap tint;
            if (tints.TryGetValue(r.Id, out tint)) return tint;
            tint = new Bitmap(r.W * 8, r.H * 8);
            var room = Loaded(r.Area, r.Room);
            if (room != null)
                using (var g = Graphics.FromImage(tint))
                    new Collision(room).Mark(ClimbIn(r.Area, r.Room)).Draw(g, show, 8, new Rectangle(0, 0, r.W, r.H));
            return tints[r.Id] = tint;
        }
    }
}
