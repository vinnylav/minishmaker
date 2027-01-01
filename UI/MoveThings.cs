using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using MinishMaker.Core;

namespace MinishMaker.UI
{
    /// <summary>While "Place things" is on, every mark can be dragged to another tile.</summary>
    public partial class MainWindow
    {
        MapMark grab;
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
            if (currentRoom == null || at < 0 || at >= SeenRoom.roomSize.X * SeenRoom.roomSize.Y) return null;
            return new Point(at % SeenRoom.roomSize.X, at / SeenRoom.roomSize.X);
        }

        void MoveChest(Point from, Point to)
        {
            if (ChestAt(to) >= 0) throw new InvalidOperationException("There is already a chest on that tile.");
            var list = currentRoom.GetChestData();
            int at = ChestAt(from);
            var c = list[at];
            list[at] = new ChestData(c.type, c.chestId, c.itemId, c.itemSubNumber, (ushort)(to.Y << 6 | to.X), c.unknown);
            ChestNumbers.Move(HereId, from.Y << 6 | from.X, to.Y << 6 | to.X);
            MoveSignal(from, to);
            ChestsChanged();
        }

        /// <summary>True if the button went down on something that can be dragged. A press without a drag shows its properties.</summary>
        bool StartGrab(Point t)
        {
            LetGo();
            grab = MarksAt(t).FirstOrDefault(m => m.Move != null); // the one on top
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
            if (!moved) { TryPlace(() => ShowMark(held.Key, from)); return; } // its properties; a right-click opens the menu
            if (tile == null || tile == from) { statusText.Text = held.Name + " stays where it was."; return; }
            TryPlace(() => Moved(held, tile.Value));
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

        public void MoveThing(WorldLayout.PlacedThing thing, Point to) 
        {
            Remember();
            WorldLayout.ShiftPath(thing.Set, to.X - thing.X, to.Y - thing.Y); // it goes along
            thing.X = to.X;
            thing.Y = to.Y;
            Changed();
        }

        public void MoveLink(LinkEnd l, Point to)
        {
            Remember();
            if (l.Far) { l.Door.ToX = to.X; l.Door.ToY = to.Y; }
            else { l.Door.FromX = to.X; l.Door.FromY = to.Y; }
            Changed();
        }
    }
}
