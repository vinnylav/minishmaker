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
    /// <summary>Selecting many rooms on the World board, with a box or a lasso, and moving them together.</summary>
    public partial class WorldWindow
    {
        readonly HashSet<string> group = new HashSet<string>(); // every selected room; "selected" is the one clicked last
        readonly List<PointF> outline = new List<PointF>(); // the box or lasso being drawn, in tiles
        readonly List<WorldLayout.Marker> carried = new List<WorldLayout.Marker>(); // markers that lie in the rooms being dragged
        ToolStripButton boxTool, lassoTool;
        bool addToGroup, moved;

        void SetUpSelecting(ToolStrip bar)
        {
            Func<string, string, ToolStripButton> tool = (text, tip) =>
            {
                var b = new ToolStripButton(text) { ToolTipText = tip, CheckOnClick = true, DisplayStyle = ToolStripItemDisplayStyle.Text };
                bar.Items.Add(b);
                return b;
            };
            boxTool = tool("Box select", "Drag a box around rooms, then drag one of them to move them all. Shift + drag does this at any time.");
            lassoTool = tool("Lasso select", "Draw around rooms, then drag one of them to move them all. Alt + drag does this at any time.");
            Action<ToolStripButton, ToolStripButton> only = (on, off) => on.CheckedChanged += (s, e) =>
            {
                if (on.Checked) off.Checked = false;
                hint.Text = on.Checked ? "Draw around the middle of each room you want. Hold Shift to add to the selection, and Esc to clear it." : Help;
            };
            only(boxTool, lassoTool);
            only(lassoTool, boxTool);
        }

        List<PlacedRoom> Group() { return world.Rooms.Where(r => group.Contains(r.Id)).ToList(); }

        void SelectGroup(IEnumerable<PlacedRoom> rooms, bool add)
        {
            var ids = rooms.Select(r => r.Id).ToList();
            if (!add) group.Clear();
            group.UnionWith(ids);
            Select(Group().LastOrDefault());
            if (group.Count > 1) hint.Text = group.Count + " rooms selected. Drag one to move them all, use the arrow keys to nudge them, or press Delete to take them off the board.";
        }

        /// <summary>True if this press starts a box or lasso, or changes the selection, and nothing else should happen.</summary>
        bool BeginSelecting(MouseEventArgs e)
        {
            bool shift = (ModifierKeys & (Keys.Shift | Keys.Control)) != 0, alt = (ModifierKeys & Keys.Alt) != 0;
            bool tool = boxTool.Checked || lassoTool.Checked;
            if (!shift && !alt && !tool) return false;
            var r = RoomAt(e.Location);
            if (!shift && !alt && r != null && group.Contains(r.Id)) return false; // a selected room: move the group
            addToGroup = shift;
            drag = alt || (lassoTool.Checked && !boxTool.Checked) ? Drag.Lasso : Drag.Box;
            outline.Clear();
            outline.Add(BoardPoint(e.Location));
            return true;
        }

        PointF BoardPoint(Point p) { return new PointF((float)(viewX + p.X / zoom), (float)(viewY + p.Y / zoom)); }

        void MoveOutline(Point p)
        {
            var end = BoardPoint(p);
            if (drag == Drag.Lasso) { outline.Add(end); return; }
            var start = outline[0];
            outline.Clear();
            outline.AddRange(new[] { start, new PointF(end.X, start.Y), end, new PointF(start.X, end.Y) });
        }

        void FinishSelecting(Point p)
        {
            if (Math.Abs(p.X - downAt.X) + Math.Abs(p.Y - downAt.Y) < 4 && outline.Count < 8) // a click: one room
            {
                var r = RoomAt(p);
                outline.Clear();
                if (r != null && addToGroup && group.Contains(r.Id))
                {
                    group.Remove(r.Id);
                    Select(Group().LastOrDefault());
                }
                else if (r != null || !addToGroup) SelectGroup(r == null ? new PlacedRoom[0] : new[] { r }, addToGroup);
                return;
            }
            var shape = outline.ToList();
            outline.Clear();
            SelectGroup(world.Rooms.Where(r => Visible(r) && Inside(shape, r.X + r.W / 2f, r.Y + r.H / 2f)).ToList(), addToGroup);
            if (group.Count == 0) hint.Text = "No room has its middle inside that shape.";
        }

        static bool Inside(List<PointF> shape, float x, float y)
        {
            bool inside = false;
            for (int i = 0, j = shape.Count - 1; i < shape.Count; j = i++)
                if (shape[i].Y > y != shape[j].Y > y && x < (shape[j].X - shape[i].X) * (y - shape[i].Y) / (shape[j].Y - shape[i].Y) + shape[i].X)
                    inside = !inside;
            return inside;
        }

        /// <summary>Remembers the markers that lie in the rooms, so that they move along.</summary>
        void CarryMarkers()
        {
            var rooms = Group();
            carried.Clear();
            carried.AddRange(world.Markers.Where(m => rooms.Any(r => r.Bounds.Contains(m.X, m.Y))));
        }

        void MoveGroup(int dx, int dy)
        {
            foreach (var r in Group()) { r.X += dx; r.Y += dy; }
            foreach (var m in carried) { m.X += dx; m.Y += dy; }
            joints = null;
        }

        bool Nudge(Keys key)
        {
            if (!board.Focused || group.Count == 0) return false;
            int dx = key == Keys.Left ? -1 : key == Keys.Right ? 1 : 0, dy = key == Keys.Up ? -1 : key == Keys.Down ? 1 : 0;
            if (dx == 0 && dy == 0) return false;
            Remember();
            CarryMarkers();
            MoveGroup(dx, dy);
            Changed();
            return true;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keys)
        {
            if (keys == Keys.F5) { main.PlayOpenRoom(); return true; }
            if (keys == Keys.F6) { main.FlipOriginal(); return true; }
            return Nudge(keys) || base.ProcessCmdKey(ref msg, keys); // arrow keys never reach KeyDown
        }

        void DrawOutline(Graphics g, Func<double, double, PointF> at)
        {
            if (outline.Count < 3) return;
            var shape = outline.Select(p => at(p.X, p.Y)).ToArray();
            using (var fill = new SolidBrush(Color.FromArgb(48, 255, 255, 255))) g.FillPolygon(fill, shape);
            using (var pen = new Pen(Color.White, 1)) g.DrawPolygon(pen, shape);
        }
    }
}
