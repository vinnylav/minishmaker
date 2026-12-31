using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using MinishMaker.Core;
using PlacedRoom = MinishMaker.Core.WorldLayout.PlacedRoom;

namespace MinishMaker.UI
{
    /// <summary>
    /// The rooms that touch the open one on the World board, drawn around the drawing map to line up the edges. They are only to look at.
    /// The map sits further into its panel to make room for them, and they are painted on the panel itself.
    /// </summary>
    public partial class MainWindow
    {
        /// <summary>How many tiles of a neighbor show.</summary>
        const int Rim = 10;

        class Neighbor
        {
            public PlacedRoom Room;
            public Rectangle Part;  // what shows of it, in tiles of the board
            public Bitmap[] Layers; // of that part
        }

        ToolStripMenuItem neighborsItem;
        readonly List<Neighbor> neighbors = new List<Neighbor>();
        Point neighborsFrom; // where the open room is on the board
        string neighborsState = "";
        int rimLeft, rimTop, rimRight, rimBottom; // the space around the map, in tiles

        void SetUpNeighbors()
        {
            neighborsItem = new ToolStripMenuItem("Neighboring rooms") { CheckOnClick = true, Checked = Theme.Setting("neighbors") != "0", ToolTipText = "Shows the edges of the rooms that touch this one on the World board, to line them up.\nDouble-click one to draw in it." };
            neighborsItem.CheckedChanged += (s, e) =>
            {
                Theme.Keep("neighbors", neighborsItem.Checked ? "1" : "0");
                FindNeighbors(false);
                if (neighborsItem.Checked && currentRoom != null && neighbors.Count == 0) statusText.Text = "No room touches this one on the World board.";
            };
            typeof(Panel).GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(mapPanel, true, null);
            mapPanel.Paint += (s, e) =>
            {
                try { DrawNeighbors(e.Graphics); }
                catch (Exception ex) { CrashReport.Write(ex); }
            };
            mapPanel.Scroll += (s, e) => { if (neighbors.Count > 0) mapPanel.Invalidate(); };
            mapGridBox.SizeChanged += (s, e) => PlaceMap();
            mapPanel.MouseMove += (s, e) =>
            {
                var n = NeighborAt(e.Location);
                if (n != null && !RoughOn) statusText.Text = NameOf(n.Room) + ". Double-click to draw in it.";
            };
            mapPanel.MouseDoubleClick += (s, e) =>
            {
                var n = NeighborAt(e.Location);
                if (n != null && e.Button == MouseButtons.Left && !RoughOn) TryPlace(() => GoToNeighbor(n, e.Location));
            };
        }

        static string NameOf(PlacedRoom r)
        {
            string name;
            return Project.Instance.roomNames.TryGetValue(Tuple.Create(r.Area, r.Room), out name) && name.Trim(' ', '-') != "" ? name : r.Id;
        }

        /// <summary>Looks up which rooms touch the open one. Their pictures are only made again if something changed, or if they are `old`.</summary>
        void FindNeighbors(bool old)
        {
            var next = new List<Neighbor>();
            var from = Point.Empty;
            if (neighborsItem != null && neighborsItem.Checked && currentRoom != null)
            {
                WorldLayout world; Bitmap sketch;
                FindSketch(out world, out sketch);
                var here = SketchRoom(world);
                if (here != null)
                {
                    from = here.Bounds.Location;
                    var own = new Rectangle(from, new Size(currentRoom.roomSize.X, currentRoom.roomSize.Y));
                    Rectangle near = Rectangle.Inflate(own, 1, 1), rim = Rectangle.Inflate(own, Rim, Rim);
                    foreach (var r in world.Rooms.Where(r => r != here && r.Bounds.IntersectsWith(near)))
                        next.Add(new Neighbor { Room = r, Part = Rectangle.Intersect(rim, r.Bounds) });
                }
            }
            string state = OriginalOn + "|" + from + "|" + (currentRoom == null ? "" : currentArea + "-" + currentRoom.Index + currentRoom.roomSize) + string.Concat(next.Select(n => "|" + n.Room.Id + n.Room.Bounds));
            if (!old && state == neighborsState) return;
            neighborsState = state;
            foreach (var b in neighbors.Where(n => n.Layers != null).SelectMany(n => n.Layers)) b.Dispose();
            neighbors.Clear();
            neighbors.AddRange(next);
            neighborsFrom = from;
            rimLeft = rimTop = rimRight = rimBottom = 0;
            if (next.Count > 0)
            {
                rimLeft = Math.Max(0, from.X - next.Min(n => n.Part.Left));
                rimTop = Math.Max(0, from.Y - next.Min(n => n.Part.Top));
                rimRight = Math.Max(0, next.Max(n => n.Part.Right) - from.X - currentRoom.roomSize.X);
                rimBottom = Math.Max(0, next.Max(n => n.Part.Bottom) - from.Y - currentRoom.roomSize.Y);
            }
            PlaceMap();
        }

        /// <summary>A tile of the map panel, in pixels.</summary>
        float NeighborTile { get { return 16 * mapGridBox.Zoom; } }

        /// <summary>Where the map begins in its panel when that isn't scrolled.</summary>
        Point MapCorner { get { return new Point((int)(rimLeft * NeighborTile), (int)(rimTop * NeighborTile)); } }

        void PlaceMap()
        {
            var corner = MapCorner;
            var need = Size.Empty;
            if (neighbors.Count > 0)
            {
                // The original room can have another size, and the neighbors stay where they are.
                need = new Size(corner.X + Math.Max(mapGridBox.Width, (int)((currentRoom.roomSize.X + rimRight) * NeighborTile)),
                    corner.Y + Math.Max(mapGridBox.Height, (int)((currentRoom.roomSize.Y + rimBottom) * NeighborTile)));
            }
            mapPanel.AutoScrollMinSize = need;
            var at = mapPanel.AutoScrollPosition;
            var place = new Point(corner.X + at.X, corner.Y + at.Y);
            if (mapGridBox.Location != place) mapGridBox.Location = place;
            mapPanel.Invalidate();
        }

        static Bitmap[] PartOf(Room room, int area, Rectangle part)
        {
            Bitmap[] whole;
            using (room.InPhase(1)) whole = room.DrawRoom(area, true, true);
            var cut = new Bitmap[2];
            for (int l = 0; l < 2; l++)
            {
                cut[l] = new Bitmap(part.Width * 16, part.Height * 16);
                using (var g = Graphics.FromImage(cut[l]))
                    g.DrawImage(whole[l], new Rectangle(Point.Empty, cut[l].Size), new Rectangle(part.X * 16, part.Y * 16, part.Width * 16, part.Height * 16), GraphicsUnit.Pixel);
                whole[l].Dispose();
            }
            return cut;
        }

        Bitmap[] LayersOf(Neighbor n)
        {
            if (n.Layers != null) return n.Layers;
            var part = new Rectangle(n.Part.X - n.Room.X, n.Part.Y - n.Room.Y, n.Part.Width, n.Part.Height);
            try
            {
                Room room;
                if (OriginalOn) room = Room.Original(n.Room.Area, n.Room.Room);
                else
                {
                    room = MapManager.Instance.FindRoom(n.Room.Area, n.Room.Room);
                    if (!room.Loaded) room.LoadRoom(n.Room.Area);
                }
                return n.Layers = PartOf(room, n.Room.Area, part);
            }
            catch (Exception) { return n.Layers = new Bitmap[0]; } // it can't be read, and stays dark
        }

        RectangleF PlaceOf(Neighbor n)
        {
            float t = NeighborTile;
            return new RectangleF(mapGridBox.Left + (n.Part.X - neighborsFrom.X) * t, mapGridBox.Top + (n.Part.Y - neighborsFrom.Y) * t, n.Part.Width * t, n.Part.Height * t);
        }

        void DrawNeighbors(Graphics g)
        {
            if (neighbors.Count == 0 || currentRoom == null) return;
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
            foreach (var n in neighbors)
            {
                var place = PlaceOf(n);
                if (!g.VisibleClipBounds.IntersectsWith(place)) continue;
                g.FillRectangle(Brushes.Black, place);
                var layers = LayersOf(n);
                if (layers.Length == 2)
                {
                    if (viewLayer != ViewLayer.Top) g.DrawImage(layers[1], place);
                    if (viewLayer != ViewLayer.Bottom) g.DrawImage(layers[0], place);
                }
            }
            // A little darker, so that it is clear where your room ends.
            using (var dim = new SolidBrush(Color.FromArgb(70, 0, 0, 0)))
                foreach (var n in neighbors) g.FillRectangle(dim, PlaceOf(n));
            DrawRoughOnNeighbors(g);
        }

        Neighbor NeighborAt(Point p) { return neighbors.LastOrDefault(n => PlaceOf(n).Contains(p)); }

        /// <summary>Opens a neighbor, and keeps the spot under the mouse where it is.</summary>
        void GoToNeighbor(Neighbor n, Point mouse)
        {
            float x = neighborsFrom.X + (mouse.X - mapGridBox.Left) / NeighborTile, y = neighborsFrom.Y + (mouse.Y - mapGridBox.Top) / NeighborTile;
            int left = n.Room.X, top = n.Room.Y;
            ChangeRoom(n.Room.Area, n.Room.Room);
            var corner = MapCorner;
            mapPanel.AutoScrollPosition = new Point(Math.Max(0, (int)(corner.X + (x - left) * NeighborTile) - mouse.X), Math.Max(0, (int)(corner.Y + (y - top) * NeighborTile) - mouse.Y));
            statusText.Text = "You are drawing in " + NameOf(n.Room) + " now.";
        }
    }
}
