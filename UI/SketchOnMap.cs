using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using MinishMaker.Core;
using MinishMaker.Utilities;
using PlacedRoom = MinishMaker.Core.WorldLayout.PlacedRoom;

namespace MinishMaker.UI
{
    /// <summary>Shows the part of the World window's sketch that lies over the open room, on the drawing map.</summary>
    public partial class MainWindow
    {
        ToolStripButton sketchButton;
        ToolStripMenuItem sketchItem;
        ToolStrip sketchBar;
        TrackBar sketchSlider;
        ToolStripLabel sketchPercent;
        ToolStripButton moveSketchButton;
        readonly ToolStripButton[] sketchPlaces = new ToolStripButton[3];
        Point sketchAt;
        string sketchBefore; // the board before the drag that is going on
        string boardState;

        // The saved board, for while the World window is closed.
        string savedFrom;
        WorldLayout savedWorld;
        Bitmap savedSketch;

        void SetUpSketch()
        {
            sketchButton = new ToolStripButton("Show sketch")
            {
                CheckOnClick = true, DisplayStyle = ToolStripItemDisplayStyle.Text,
                ToolTipText = "Shows your sketch from the World window over this room, and the rough-in strokes that are not filled yet.\nYou can draw under it. Its settings show above the map while it is on."
            };
            sketchItem = new ToolStripMenuItem("Show sketch", null, (s, e) => sketchButton.Checked = !sketchButton.Checked);
            sketchButton.CheckedChanged += (s, e) =>
            {
                sketchItem.Checked = sketchButton.Checked;
                if (sketchButton.Checked) { ForgetSavedSketch(); statusText.Text = SketchWords(); }
                mapGridBox.Invalidate();
            };
            toolStrip.Items.Add(sketchButton);
            viewToolStripMenuItem.DropDownItems.Add(new ToolStripSeparator());
            viewToolStripMenuItem.DropDownItems.Add(sketchItem);
            SetUpSketchBar();
        }

        void SetUpSketchBar()
        {
            sketchBar = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, Visible = false };
            Func<string, string, Action, ToolStripButton> button = (text, tip, act) =>
            {
                var b = new ToolStripButton(text) { DisplayStyle = ToolStripItemDisplayStyle.Text, ToolTipText = tip };
                if (act != null) b.Click += (s, e) => TryPlace(act);
                sketchBar.Items.Add(b);
                return b;
            };
            sketchBar.Items.Add(new ToolStripLabel("Sketch strength:"));
            sketchSlider = new TrackBar { Minimum = 0, Maximum = 100, TickStyle = TickStyle.None, AutoSize = false, Size = new Size(140, 24) };
            sketchSlider.Scroll += (s, e) => TryPlace(() => { Board().SetMapSketch(sketchSlider.Value, null); ShowSketchSettings(); });
            sketchBar.Items.Add(new ToolStripControlHost(sketchSlider));
            sketchPercent = new ToolStripLabel("40%") { AutoSize = false, Width = 40 };
            sketchBar.Items.Add(sketchPercent);
            sketchBar.Items.Add(new ToolStripSeparator());
            for (int i = 0; i < 3; i++)
            {
                int place = i;
                sketchPlaces[i] = button(new[] { "In front", "Behind the top layer", "Behind all tiles" }[i],
                    new[] { "Over all the tiles", "Over the ground, but under what is drawn on the top layer", "Under all the tiles, so it shows only where the room is empty" }[i],
                    () => { Board().SetMapSketch(null, place); ShowSketchSettings(); });
            }
            sketchBar.Items.Add(new ToolStripSeparator());
            moveSketchButton = button("Move and scale", "Drag on the map to move the sketch, and use the mouse wheel to scale it. Drawing is off meanwhile.\nIt moves on the World board too.", null);
            moveSketchButton.CheckOnClick = true;
            moveSketchButton.CheckedChanged += (s, e) =>
            {
                if (moveSketchButton.Checked) TryPlace(() => Board());
                statusText.Text = moveSketchButton.Checked ? "Drag to move the sketch, and use the wheel to scale it. Drawing is off." : "Drawing is on.";
            };
            button("Load sketch", "Picks a picture of your own", () => { Board().LoadSketch(this); statusText.Text = SketchWords(); });
            button("Remove sketch", "Takes the picture away, here and on the World board", () => Board().RemoveSketch());
            Controls.Add(sketchBar);
            Controls.SetChildIndex(sketchBar, Controls.GetChildIndex(toolStrip)); // right below it
            sketchButton.CheckedChanged += (s, e) =>
            {
                sketchBar.Visible = sketchButton.Checked;
                if (!sketchButton.Checked) moveSketchButton.Checked = false;
                else ShowSketchSettings();
            };
            mapGridBox.MouseUp += (s, e) => { if (e.Button == MouseButtons.Left) DropSketch(); };
        }

        void ShowSketchSettings()
        {
            if (Project.Instance == null || !Project.Instance.Loaded) return;
            WorldLayout world; Bitmap picture;
            FindSketch(out world, out picture);
            sketchSlider.Value = Math.Max(0, Math.Min(100, world.MapSketchOpacity));
            sketchPercent.Text = sketchSlider.Value + "%";
            for (int i = 0; i < 3; i++) sketchPlaces[i].Checked = i == world.MapSketchPlace;
        }

        /// <summary>True if this press moves the sketch, so that it must not draw.</summary>
        bool PressSketch(MouseEventArgs e)
        {
            if (!moveSketchButton.Checked) return false;
            if (e.Button != MouseButtons.Left) return true;
            WorldLayout world; Bitmap picture;
            FindSketch(out world, out picture);
            if (picture == null || SketchRoom(world) == null) { statusText.Text = SketchWords(); return true; }
            sketchAt = e.Location;
            sketchBefore = Board().Layout_.ToString();
            return true;
        }

        bool DragSketch(MouseEventArgs e)
        {
            if (sketchBefore == null || worldWindow == null) return moveSketchButton.Checked;
            double tile = 16 * mapGridBox.Zoom;
            worldWindow.ShiftSketch((e.X - sketchAt.X) / tile, (e.Y - sketchAt.Y) / tile);
            sketchAt = e.Location;
            mapGridBox.Invalidate();
            return true;
        }

        void DropSketch()
        {
            if (sketchBefore == null) return;
            var before = sketchBefore;
            sketchBefore = null;
            if (worldWindow != null && worldWindow.SketchMoved(before)) marksLast = true;
        }

        /// <summary>True if the wheel scaled the sketch around the mouse.</summary>
        bool ScaleSketch(int delta, Point spot)
        {
            if (!moveSketchButton.Checked || currentRoom == null || worldWindow == null || worldWindow.SketchPicture == null) return false;
            var room = SketchRoom(worldWindow.Layout_);
            if (room == null) return false;
            double tile = 16 * mapGridBox.Zoom;
            worldWindow.ScaleSketch(delta > 0 ? 1.05 : 1 / 1.05, room.X + (spot.X - mapGridBox.Left) / tile, room.Y + (spot.Y - mapGridBox.Top) / tile);
            marksLast = true;
            mapGridBox.Invalidate();
            return true;
        }

        /// <summary>What to tell someone who turns the sketch on: why nothing shows, or nothing.</summary>
        string SketchWords()
        {
            if (currentRoom == null) return "Open a room to see your sketch over it.";
            WorldLayout world; Bitmap picture;
            FindSketch(out world, out picture);
            var room = SketchRoom(world);
            if (room == null) return "This room is not on the World board yet, so there is no sketch over it.";
            var here = room.Bounds;
            if (world.Rough.Any(r => here.Contains(r.Key))) return "";
            if (picture == null) return world.SketchPath == "" ? "There is no sketch yet. Load sketch, under Show, picks one." : "The sketch was moved or deleted: " + world.SketchPath;
            return SketchBox(world, picture).IntersectsWith(here) ? "" : "Your sketch does not reach this room on the World board.";
        }

        static RectangleF SketchBox(WorldLayout world, Bitmap picture)
        {
            return new RectangleF((float)world.SketchX, (float)world.SketchY, (float)(picture.Width * world.SketchTilesPerPixel), (float)(picture.Height * world.SketchTilesPerPixel));
        }

        PlacedRoom SketchRoom(WorldLayout world)
        {
            return world == null || currentRoom == null ? null : world.Rooms.FirstOrDefault(r => r.Area == currentArea && r.Room == currentRoom.Index);
        }

        void FindSketch(out WorldLayout world, out Bitmap picture)
        {
            if (worldWindow != null)
            {
                world = worldWindow.Layout_;
                picture = worldWindow.SketchPicture;
                return;
            }
            var folder = Project.Instance.projectPath;
            if (savedWorld == null || savedFrom != folder)
            {
                ForgetSavedSketch();
                savedFrom = folder;
                savedWorld = WorldLayout.Load(folder);
                savedSketch = WorldWindow.ReadSketch(savedWorld.SketchPath);
            }
            world = savedWorld;
            picture = savedSketch;
        }

        void ForgetSavedSketch()
        {
            if (savedSketch != null) savedSketch.Dispose();
            savedSketch = null;
            savedWorld = null;
        }

        /// <summary>The World board was drawn: follow it if the sketch, the strokes or this room changed there.</summary>
        internal void FollowBoard(string state)
        {
            if (!WorldShowing) FindNeighbors(false); // the board can be in a window of its own
            if (!sketchButton.Checked) return;
            var room = SketchRoom(worldWindow == null ? null : worldWindow.Layout_);
            state += room == null ? "" : room.Bounds.ToString();
            if (state == boardState) return;
            boardState = state;
            ShowSketchSettings();
            mapGridBox.Invalidate();
        }

        /// <summary>The sketch covers the box under the mouse, so it is drawn again, with a dark line inside that shows on white paper too.</summary>
        void MarksOverSketch(PaintEventArgs e)
        {
            mapGridBox.DrawMarks(e);
            int at = mapGridBox.HoverIndex;
            if (currentRoom == null || at < 0) return;
            var p = mapGridBox.GetIndexPoint(at);
            e.Graphics.DrawRectangle(Pens.Black, p.X + 1, p.Y + 1, 13, 13);
        }

        void DrawSketch(Graphics g)
        {
            if (!sketchButton.Checked || currentRoom == null) return;
            WorldLayout world; Bitmap picture;
            FindSketch(out world, out picture);
            var room = SketchRoom(world);
            if (room == null) return;
            int strength = world.MapSketchOpacity;
            var all = RectangleF.Intersect(g.VisibleClipBounds, new RectangleF(0, 0, SeenRoom.roomSize.X * 16, SeenRoom.roomSize.Y * 16));
            if (all.Width <= 0 || all.Height <= 0) return;

            if (picture != null)
            {
                // Only the part that shows is drawn, because the whole sketch would be very large at this scale.
                double scale = world.SketchTilesPerPixel * 16, left = (world.SketchX - room.X) * 16, top = (world.SketchY - room.Y) * 16;
                var part = RectangleF.Intersect(all, new RectangleF((float)left, (float)top, (float)(picture.Width * scale), (float)(picture.Height * scale)));
                if (part.Width > 0 && part.Height > 0)
                {
                    var to = Rectangle.FromLTRB((int)Math.Floor(part.Left), (int)Math.Floor(part.Top), (int)Math.Ceiling(part.Right), (int)Math.Ceiling(part.Bottom));
                    if (world.MapSketchPlace == 2) g.FillRectangle(Brushes.Black, to); // the tiles are drawn again on top of it
                    var was = g.InterpolationMode;
                    g.InterpolationMode = InterpolationMode.Bilinear;
                    using (var look = new ImageAttributes())
                    {
                        look.SetColorMatrix(new ColorMatrix { Matrix33 = strength / 100f });
                        g.DrawImage(picture, to, (float)((to.X - left) / scale), (float)((to.Y - top) / scale), (float)(to.Width / scale), (float)(to.Height / scale), GraphicsUnit.Pixel, look);
                    }
                    g.InterpolationMode = was;
                    var over = world.MapSketchPlace == 0 || (world.MapSketchPlace == 1 && viewLayer == ViewLayer.Bottom) ? null
                        : viewLayer == ViewLayer.Top ? SeenLayers[0] : viewLayer == ViewLayer.Bottom ? SeenLayers[1] : null;
                    if (over != null) g.DrawImage(over, to, to, GraphicsUnit.Pixel);
                    else if (world.MapSketchPlace > 0 && viewLayer == ViewLayer.Both)
                    {
                        if (world.MapSketchPlace == 2) g.DrawImage(SeenLayers[1], to, to, GraphicsUnit.Pixel);
                        g.DrawImage(SeenLayers[0], to, to, GraphicsUnit.Pixel);
                    }
                }
            }

            var here = room.Bounds;
            foreach (var kind in world.Rough.Where(r => here.Contains(r.Key)).GroupBy(r => r.Value))
                using (var fill = new SolidBrush(Color.FromArgb(strength * 255 / 100, RoughTiles.Colors[RoughTiles.Kinds.IndexOf(kind.Key)])))
                    g.FillRectangles(fill, kind.Select(r => new Rectangle((r.Key.X - room.X) * 16, (r.Key.Y - room.Y) * 16, 16, 16)).ToArray());
        }
    }

    public partial class WorldWindow
    {
        internal Bitmap SketchPicture { get { return sketch; } }

        internal static Bitmap ReadSketch(string path)
        {
            if (path == "" || !File.Exists(path)) return null;
            using (var file = new MemoryStream(File.ReadAllBytes(path)))
            using (var picture = Image.FromStream(file))
                return new Bitmap(picture);
        }

        /// <summary>How the sketch looks on the drawing map, which has its own strength and place.</summary>
        public void SetMapSketch(int? strength, int? place)
        {
            world.MapSketchOpacity = strength ?? world.MapSketchOpacity;
            world.MapSketchPlace = place ?? world.MapSketchPlace;
            dirty = true;
            Text = "World (not saved)";
        }

        internal void ShiftSketch(double x, double y)
        {
            world.SketchX += x;
            world.SketchY += y;
            board.Invalidate();
        }

        internal bool SketchMoved(string before)
        {
            if (world.ToString() == before) return false;
            Remember(before);
            Changed();
            board.Invalidate();
            return true;
        }

        /// <summary>Scales the sketch around a spot of the board. Turns of the wheel in a row are undone together.</summary>
        internal void ScaleSketch(double f, double x, double y)
        {
            if (lastEdit != "scale sketch") Remember();
            world.SketchTilesPerPixel *= f;
            world.SketchX = x - (x - world.SketchX) * f;
            world.SketchY = y - (y - world.SketchY) * f;
            dirty = true;
            Text = "World (not saved)";
            lastEdit = "scale sketch";
            board.Invalidate();
        }

        string SketchState()
        {
            return string.Join("|", world.SketchPath, world.SketchX, world.SketchY, world.SketchTilesPerPixel, world.MapSketchOpacity, world.MapSketchPlace, world.Rough.Count,
                roughRuns == null ? 0 : roughRuns.GetHashCode()) + "|";
        }
    }
}
