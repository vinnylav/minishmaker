using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using MinishMaker.Core;

namespace MinishMaker.UI
{
    /// <summary>While "Place things" is on, anything that was placed can be dragged to another tile.</summary>
    public partial class MainWindow
    {
        class Grab
        {
            public string Name, Text;
            public Color Color;
            public Action<Point> Move;
        }

        Grab grab;
        Point grabFrom;
        Room grabRoom;
        bool grabMoved;

        void SetUpMoving()
        {
            mapGridBox.MouseMove += (s, e) => DragThing(HoverTile());
            mapGridBox.MouseUp += (s, e) => { if (e.Button == MouseButtons.Left) DropThing(HoverTile(), e.Location); };
            mapGridBox.MouseCaptureChanged += (s, e) => { if (grab != null && !mapGridBox.Capture && MouseButtons == MouseButtons.None) BeginInvoke((Action)LetGo); };
        }

        /// <summary>The tile under the mouse, or null outside the room.</summary>
        Point? HoverTile()
        {
            int at = mapGridBox.HoverIndex;
            if (currentRoom == null || at < 0 || at >= currentRoom.roomSize.X * currentRoom.roomSize.Y) return null;
            return new Point(at % currentRoom.roomSize.X, at / currentRoom.roomSize.X);
        }

        /// <summary>What a drag from this tile takes along: the mark that is drawn on top.</summary>
        Grab GrabAt(Point t)
        {
            int area = currentArea, room = currentRoom.Index;
            var board = Board();
            if (board.HasCap(area, room, t))
                return new Grab { Name = "The hat", Text = "H", Color = Color.LimeGreen, Move = to => board.CapAt(area, room, to) };
            if (board.HasStart(area, room, t))
                return new Grab { Name = "The start", Text = "S", Color = Color.DeepSkyBlue, Move = to => board.StartAt(area, room, to) };
            var link = board.LinksAt(area, room, t).LastOrDefault();
            if (link != null)
                return new Grab
                {
                    Name = char.ToUpper(link.Name[0]) + link.Name.Substring(1), Text = link.Name.Split(' ').Last(),
                    Color = link.Door.Ring ? Color.Gold : Color.White, Move = to => board.MoveLink(link, to)
                };
            var thing = board.ThingAt(area, room, t);
            if (thing != null)
                return new Grab
                {
                    Name = thing.Set["id"] != "" ? thing.Set["id"] : Thing.NameOf(thing.Name), Text = Thing.Short(thing), Color = Thing.ColorOf(thing.Name),
                    Move = to =>
                    {
                        // A gate or a spot can be held by any of its tiles.
                        to = new Point(Math.Max(0, to.X + thing.X - t.X), Math.Max(0, to.Y + thing.Y - t.Y));
                        var there = board.ThingAt(area, room, to);
                        if (there != null && there != thing) throw new InvalidOperationException("Something else is already on that tile.");
                        board.MoveThing(thing, to);
                        if (Thing.IsStory(thing.Name)) ShowThing(to);
                    }
                };
            if (ChestAt(t) >= 0) return new Grab { Name = "The chest", Text = "C", Color = Color.SaddleBrown, Move = to => MoveChest(t, to) };
            return null;
        }

        void MoveChest(Point from, Point to)
        {
            if (ChestAt(to) >= 0) throw new InvalidOperationException("There is already a chest on that tile.");
            var list = currentRoom.GetChestData();
            int at = ChestAt(from);
            var c = list[at];
            list[at] = new ChestData(c.type, c.chestId, c.itemId, c.itemSubNumber, (ushort)(to.Y << 6 | to.X), c.unknown);
            ChestsChanged();
        }

        /// <summary>True if the button went down on something that can be dragged. Its menu then waits until the button comes up.</summary>
        bool StartGrab(Point t)
        {
            LetGo();
            grab = GrabAt(t);
            grabFrom = t;
            grabRoom = currentRoom;
            return grab != null;
        }

        void DragThing(Point? tile)
        {
            if (grab == null || tile == null || (!grabMoved && tile == grabFrom)) return;
            grabMoved = true;
            statusText.Text = grab.Name + ": let go to put it at column " + (tile.Value.X + 1) + ", row " + (tile.Value.Y + 1) + ". Esc cancels.";
            mapGridBox.Invalidate();
        }

        void DropThing(Point? tile, Point mouse)
        {
            if (grab == null) return;
            var held = grab;
            var from = grabFrom;
            bool moved = grabMoved, same = currentRoom == grabRoom;
            LetGo();
            if (!same) return;
            var clicked = moved ? null : Board().ThingAt(currentArea, currentRoom.Index, from);
            if (clicked != null && Thing.IsStory(clicked.Name)) { ShowThing(from); return; } // its settings; a right-click opens the menu
            if (!moved) { TryPlace(() => PlaceMenu(from).Show(mapGridBox, mouse)); return; }
            if (tile == null || tile == from) { statusText.Text = held.Name + " stays where it was."; return; }
            TryPlace(() =>
            {
                held.Move(tile.Value);
                mapGridBox.SelectedIndex = tile.Value.Y * currentRoom.roomSize.X + tile.Value.X;
                statusText.Text = held.Name + " moved to column " + (tile.Value.X + 1) + ", row " + (tile.Value.Y + 1) + ".";
            });
        }

        void LetGo()
        {
            grab = null;
            grabMoved = false;
            mapGridBox.Invalidate();
        }

        void DrawGrab(Graphics g)
        {
            var t = HoverTile();
            if (grab == null || !grabMoved || t == null) return;
            using (var dim = new SolidBrush(Color.FromArgb(150, 0, 0, 0))) g.FillRectangle(dim, grabFrom.X * 16, grabFrom.Y * 16, 16, 16);
            Mark(g, t.Value.X * 16, t.Value.Y * 16, grab.Color, grab.Text);
            using (var pen = new Pen(Color.White, 2)) g.DrawRectangle(pen, t.Value.X * 16 - 1, t.Value.Y * 16 - 1, 18, 18);
        }
    }

    public partial class WorldWindow
    {
        public bool HasStart(int area, int room, Point t) { return world.StartId == IdOf(area, room) && world.StartX == t.X && world.StartY == t.Y; }

        public void MoveThing(WorldLayout.PlacedThing thing, Point to) { Remember(); thing.X = to.X; thing.Y = to.Y; Changed(); }

        public void MoveLink(LinkEnd l, Point to)
        {
            Remember();
            if (l.Far) { l.Door.ToX = to.X; l.Door.ToY = to.Y; }
            else { l.Door.FromX = to.X; l.Door.FromY = to.Y; }
            Changed();
        }
    }
}
