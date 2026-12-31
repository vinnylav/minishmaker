using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using MinishMaker.Core;
using PlacedRoom = MinishMaker.Core.WorldLayout.PlacedRoom;

namespace MinishMaker.UI
{
    /// <summary>
    /// Rough in on the drawing map: the strokes of the World board, painted over the open room and across its edges into the neighbors.
    /// They stay a plan until "Fill strokes", which turns the ones that show here into tiles, on both sides of an edge at once.
    /// </summary>
    public partial class MainWindow
    {
        ToolStripButton roughMapButton;
        readonly Dictionary<char, ToolStripButton> roughKinds = new Dictionary<char, ToolStripButton>();
        readonly List<ToolStripItem> roughOptions = new List<ToolStripItem>();
        char roughMapKind = 'R';
        int roughWide = 3;
        Control roughOver;    // where the mouse was pressed, while a stroke is painted
        Point? roughMouse;    // the tile of the board under the mouse
        Point roughAnchor;
        string roughWas;      // the board before the stroke
        Dictionary<Point, char> roughLine; // the strokes when a straight line began

        bool RoughOn { get { return roughMapButton != null && roughMapButton.Checked; } }

        void SetUpRoughOnMap()
        {
            roughMapButton = new ToolStripButton("Rough in")
            {
                CheckOnClick = true, DisplayStyle = ToolStripItemDisplayStyle.ImageAndText,
                ToolTipText = "Paints roads, water, cliffs, ground and forest as a plan, over this room and across its edges into the rooms next to it.\n\"Fill strokes\" then turns the plan into tiles on both sides."
            };
            var others = Tools().Where(t => t != roughMapButton).ToArray();
            roughMapButton.CheckedChanged += (s, e) =>
            {
                if (RoughOn)
                {
                    foreach (var other in others) other.Checked = false;
                    StopPasting();
                    ShowOwn();
                    TryPlace(() => { if (currentRoom != null) Board(); });
                }
                else DropRough(true);
                roughMouse = null;
                statusText.Text = RoughOn ? RoughWords() : "Drawing is on.";
                RedrawRough();
            };
            foreach (var other in others) { var b = other; b.CheckedChanged += (s, e) => { if (b.Checked) roughMapButton.Checked = false; }; }

            mapPanel.MouseDown += (s, e) => { if (RoughOn) TryPlace(() => PressRough(mapPanel, e)); };
            foreach (var place in new Control[] { mapPanel, mapGridBox })
            {
                var c = place;
                c.MouseMove += (s, e) => { if (RoughOn) MoveRough(c, e); };
                c.MouseUp += (s, e) => { if (roughOver == c) TryPlace(() => DropRough(true)); };
                c.MouseLeave += (s, e) => { if (RoughOn && roughOver == null) { roughMouse = null; RedrawRough(); } };
            }
            mapGridBox.Paint += (s, e) =>
            {
                var home = RoughOn && currentRoom != null ? RoughHome : null;
                if (home != null) DrawRoughOutline(e.Graphics, new PointF(-home.X * 16f, -home.Y * 16f), 16);
            };
            KeyDown += (s, e) =>
            {
                if (e.KeyCode != Keys.Escape || !RoughOn || WorldShowing) return;
                if (roughOver != null) DropRough(false); else roughMapButton.Checked = false;
            };
        }

        /// <summary>The kinds of strokes, and what is done with them, for the bar above the map.</summary>
        void SetUpRoughOptions()
        {
            foreach (char k in RoughTiles.Kinds + "E")
            {
                char kind = k;
                int at = RoughTiles.Kinds.IndexOf(k);
                var b = new ToolStripButton(at < 0 ? "Erase" : RoughTiles.Names[at])
                {
                    Padding = new Padding(3, 1, 3, 1), DisplayStyle = ToolStripItemDisplayStyle.Text,
                    ToolTipText = at < 0 ? "Rubs out strokes. It never changes a room. Dragging with the right button does the same."
                        : k == 'C' ? "Walls: the strokes become high ground with cliffs around it" : k == 'T' ? "Trees, planted where the ground is free" : k == 'G' ? "The plain ground of the room's area" : "Gets its edges and corners when you fill it"
                };
                if (at >= 0) { b.Image = WorldWindow.Swatch(RoughTiles.Colors[at]); b.DisplayStyle = ToolStripItemDisplayStyle.ImageAndText; }
                b.Click += (s, e) => { roughMapKind = kind; SyncTools(); };
                roughKinds[k] = b;
                roughOptions.Add(b);
            }
            Action<string, string, Action> button = (text, tip, act) =>
            {
                var b = new ToolStripButton(text) { DisplayStyle = ToolStripItemDisplayStyle.Text, ToolTipText = tip, Padding = new Padding(3, 1, 3, 1) };
                b.Click += (s, e) => { if (currentRoom != null) TryPlace(act); };
                roughOptions.Add(b);
            };
            roughOptions.Add(new ToolStripSeparator());
            button("Fill strokes", "Turns the strokes that show here into tiles, in this room and in the ones next to it.\nCtrl + Z takes all of it back.", FillRoughHere);
            button("Clear strokes", "Removes the strokes that show here", ClearRoughHere);
            foreach (var item in roughOptions) optionBar.Items.Add(item);
        }

        void ShowRoughOptions(bool on)
        {
            foreach (var item in roughOptions) item.Visible = on;
            foreach (var k in roughKinds) k.Value.Checked = k.Key == roughMapKind;
        }

        void SetRoughWide(int size)
        {
            roughWide = size;
            SyncTools();
            RedrawRough();
        }

        void RedrawRough()
        {
            mapGridBox.Invalidate();
            if (neighbors.Count > 0) mapPanel.Invalidate();
        }

        /// <summary>The open room on the board, or nothing if it isn't there.</summary>
        PlacedRoom RoughHome { get { return worldWindow == null ? null : SketchRoom(worldWindow.Layout_); } }

        /// <summary>The parts of the board that show here. Nothing outside of them is changed.</summary>
        List<Rectangle> RoughPlaces()
        {
            var home = RoughHome;
            var places = new List<Rectangle>();
            if (home == null) return places;
            places.Add(home.Bounds);
            places.AddRange(neighbors.Select(n => n.Part));
            return places;
        }

        string RoughWords()
        {
            if (currentRoom == null) return "Open a room first.";
            if (RoughHome == null) return "This room is not on the World board yet. Put it there first, so that strokes can run on into other rooms.";
            return "Drag to paint" + (neighbors.Count > 0 ? ", also over the edge into the rooms around this one" : "") + ". Shift draws a straight line. Then press Fill strokes.";
        }

        Point RoughTileAt(Control over, Point mouse)
        {
            if (over == mapGridBox) mouse.Offset(mapGridBox.Location);
            var home = RoughHome.Bounds;
            return new Point(home.X + (int)Math.Floor((mouse.X - mapGridBox.Left) / NeighborTile), home.Y + (int)Math.Floor((mouse.Y - mapGridBox.Top) / NeighborTile));
        }

        void PressRough(Control over, MouseEventArgs e)
        {
            if (currentRoom == null || e.Button != MouseButtons.Left && e.Button != MouseButtons.Right) return;
            ShowOwn();
            DropRough(true); // in case the mouse was let go outside the window
            Board();
            if (RoughHome == null) { statusText.Text = RoughWords(); return; }
            FindNeighbors(false);
            roughOver = over;
            roughWas = worldWindow.Layout_.ToString();
            roughAnchor = RoughTileAt(over, e.Location);
            roughLine = (ModifierKeys & Keys.Shift) != 0 ? new Dictionary<Point, char>(worldWindow.Layout_.Rough) : null;
            PaintRough(roughAnchor, e.Button);
        }

        void PaintRough(Point to, MouseButtons button)
        {
            var places = RoughPlaces();
            if (roughLine != null) worldWindow.Layout_.Rough = new Dictionary<Point, char>(roughLine);
            worldWindow.RoughLine(roughAnchor, to, button == MouseButtons.Right ? 'E' : roughMapKind, roughWide, t => places.Any(p => p.Contains(t)));
            if (roughLine == null) roughAnchor = to;
            RedrawRough();
        }

        void MoveRough(Control over, MouseEventArgs e)
        {
            if (currentRoom == null || RoughHome == null) return;
            var tile = RoughTileAt(over, e.Location);
            if (roughMouse == tile) return;
            roughMouse = tile;
            if (roughOver == over && e.Button != MouseButtons.None) PaintRough(tile, e.Button);
            else RedrawRough();
        }

        /// <summary>Ends a stroke, and says what a fill would change now. Without `keep` the stroke goes away again.</summary>
        void DropRough(bool keep)
        {
            if (roughOver == null) return;
            var was = roughWas;
            roughOver = null;
            roughWas = null;
            roughLine = null;
            if (worldWindow == null) return;
            if (!keep) worldWindow.RoughBack(was);
            else if (worldWindow.SketchMoved(was)) marksLast = true;
            statusText.Text = keep ? RoughPlan() : "That stroke is gone.";
            RedrawRough();
        }

        /// <summary>Which rooms a fill would change, so that nothing happens to a neighbor by surprise.</summary>
        string RoughPlan()
        {
            var home = RoughHome;
            if (home == null) return RoughWords();
            var strokes = worldWindow.Layout_.Rough.Keys.ToList();
            int own = strokes.Count(home.Bounds.Contains);
            var parts = neighbors.Select(n => new { n.Room, Count = strokes.Count(t => n.Part.Contains(t) && !home.Bounds.Contains(t)) }).Where(n => n.Count > 0).Select(n => n.Count + " in " + NameOf(n.Room)).ToList();
            if (own > 0) parts.Insert(0, own + " in this room");
            return parts.Count == 0 ? RoughWords() : "Fill strokes will change these tiles, and the edges around them: " + string.Join(", ", parts) + ".";
        }

        void FillRoughHere()
        {
            Board();
            ShowOwn();
            EndStroke();
            var home = RoughHome;
            if (home == null) { statusText.Text = RoughWords(); return; }
            var rooms = new List<PlacedRoom> { home };
            rooms.AddRange(Enumerable.Reverse(neighbors).Select(n => n.Room)); // the one on top wins where two overlap
            var places = RoughPlaces();
            string said = null;
            OnMarks(() => said = worldWindow.FillRooms(rooms, t => places.Any(p => p.Contains(t))));
            statusText.Text = said;
            RedrawRough();
        }

        void ClearRoughHere()
        {
            Board();
            var places = RoughPlaces();
            var was = worldWindow.Layout_.ToString();
            foreach (var t in worldWindow.Layout_.Rough.Keys.Where(t => places.Any(p => p.Contains(t))).ToList()) worldWindow.Layout_.Rough.Remove(t);
            worldWindow.ForgetRoughRuns();
            bool any = worldWindow.SketchMoved(was);
            if (any) marksLast = true;
            statusText.Text = any ? "The strokes here are gone. Ctrl + Z brings them back." : "There are no strokes here.";
            RedrawRough();
        }

        // ---- painting it on the screen

        /// <summary>The strokes in a part of the board. `corner` is where the board begins, and `tile` is the size of a tile.</summary>
        static void DrawRoughIn(Graphics g, WorldLayout world, Rectangle part, PointF corner, float tile, int strength)
        {
            foreach (var kind in world.Rough.Where(r => part.Contains(r.Key)).GroupBy(r => r.Value))
                using (var fill = new SolidBrush(Color.FromArgb(strength, RoughTiles.Colors[RoughTiles.Kinds.IndexOf(kind.Key)])))
                    g.FillRectangles(fill, kind.Select(r => new RectangleF(corner.X + r.Key.X * tile, corner.Y + r.Key.Y * tile, tile, tile)).ToArray());
        }

        /// <summary>How strongly strokes show: always while painting them, and otherwise with the sketch.</summary>
        int RoughStrength(WorldLayout world) { return RoughOn ? 170 : sketchButton.Checked ? world.MapSketchOpacity * 255 / 100 : 0; }

        void DrawRoughOutline(Graphics g, PointF corner, float tile)
        {
            if (roughMouse == null || ShowsOriginal || RoughHome == null) return;
            var t = roughMouse.Value;
            var box = new RectangleF(corner.X + (t.X - (roughWide - 1) / 2) * tile, corner.Y + (t.Y - (roughWide - 1) / 2) * tile, roughWide * tile, roughWide * tile);
            using (var dark = new Pen(Color.Black, 3)) using (var light = new Pen(Color.White, 1))
                foreach (var pen in new[] { dark, light })
                    if (roughWide < 4) g.DrawRectangle(pen, box.X, box.Y, box.Width, box.Height); else g.DrawEllipse(pen, box);
        }

        void DrawRoughOnNeighbors(Graphics g)
        {
            WorldLayout world; Bitmap sketch;
            FindSketch(out world, out sketch);
            var corner = new PointF(mapGridBox.Left - neighborsFrom.X * NeighborTile, mapGridBox.Top - neighborsFrom.Y * NeighborTile);
            int strength = RoughStrength(world);
            if (strength > 0) foreach (var n in neighbors) DrawRoughIn(g, world, n.Part, corner, NeighborTile, strength);
            if (RoughOn) DrawRoughOutline(g, corner, NeighborTile);
        }
    }

    public partial class WorldWindow
    {
        internal void ForgetRoughRuns()
        {
            roughRuns = null;
            board.Invalidate();
        }

        /// <summary>Drops a stroke that was not finished.</summary>
        internal void RoughBack(string before)
        {
            world.Rough = WorldLayout.Parse(before).Rough;
            ForgetRoughRuns();
        }
    }
}
