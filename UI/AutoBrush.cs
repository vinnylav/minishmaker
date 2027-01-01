using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using MinishMaker.Core;

namespace MinishMaker.UI
{
    /// <summary>"Auto edges" on the drawing map: draw with a path, water or cliff tile, and the edges and corners follow.</summary>
    public partial class MainWindow
    {
        ToolStripButton autoButton;
        AutoTiles autoTiles; // set while a stroke with automatic edges is drawn
        AutoTiles.Family autoFamily; // null for plain ground, which clears paths and water away
        readonly HashSet<int> autoPlaces = new HashSet<int>();
        int[] autoFrom; // the ground when the stroke began
        AutoTrees autoTrees; // set while a stroke plants trees
        AutoThings autoThings; // set while a stroke sets down whole things, such as dead trees
        AutoThings.Thing autoThing;
        AutoPieces autoPieces; // set while a stroke draws with a big piece of a room: a pool of lava, or the floor between its walls
        AutoPieces.Piece autoPiece;
        int[] autoFromTop;   // the top layer when the stroke began
        int autoStart;
        bool autoRemove;
        bool pickedSky; // the picked tile is the open sky of an area of clouds: it takes clouds away
        bool bucketAuto; // the paint bucket has its own switch for automatic edges
        bool thin;       // draws a strip one tile wide, through the corners of the tiles, where the picked tile has a whole set
        ToolStripButton thinOption;
        readonly HashSet<int> autoCorners = new HashSet<int>(); // corners of tiles that a thin stroke went through, in a grid one wider than the room
        Point lastCorner;
        int wallHeight;  // how tall the wall under a hill is drawn, or 0 for what the area usually has

        /// <summary>True if what is drawn now gets automatic edges: with the Auto edges tool, or with the bucket if its switch is on.</summary>
        bool AutoOn { get { return autoButton != null && (bucketButton.Checked ? bucketAuto : autoButton.Checked); } }

        void SetUpAutoTiles()
        {
            autoButton = new ToolStripButton("Auto edges")
            {
                CheckOnClick = true, DisplayStyle = ToolStripItemDisplayStyle.Text,
                ToolTipText = "Pick a path, water or cliff tile and draw: the edges and corners follow by themselves.\nA cliff tile draws high ground, with a wall along the bottom. Plain ground clears paths and water away.\nHold Shift to take away what the picked tile draws. Turn it off to change single tiles."
            };
            autoButton.CheckedChanged += (s, e) =>
            {
                if (autoButton.Checked) placeButton.Checked = selectButton.Checked = climbButton.Checked = bucketButton.Checked = false;
                TellAuto();
                mapGridBox.Invalidate();
            };
            foreach (var other in new[] { placeButton, selectButton, climbButton })
            {
                var button = other;
                button.CheckedChanged += (s, e) => { if (button.Checked) autoButton.Checked = false; };
            }
            // The bucket is a tool of its own. Coming from Auto edges, it keeps the edges on.
            bucketButton.CheckedChanged += (s, e) =>
            {
                if (bucketButton.Checked && autoButton.Checked) { bucketAuto = true; autoButton.Checked = false; }
                if (bucketButton.Checked) TellAuto();
            };
            foreach (var box in new[] { topTileGridBox, bottomTileGridBox, mapGridBox })
                box.MouseUp += (s, e) => { if (AutoOn && (s != mapGridBox || e.Button == MouseButtons.Right)) TellAuto(); };
            toolStrip.Items.Insert(toolStrip.Items.IndexOf(bucketButton), autoButton);
        }

        /// <summary>What the picked tile draws. False if it has no edges of its own.</summary>
        bool PickedFamily(out AutoTiles auto, out AutoTiles.Family family)
        {
            auto = null;
            family = null;
            pickedSky = false;
            AutoPieces pieces;
            AutoPieces.Piece piece;
            bool away;
            AutoLand l;
            AutoLand.Kind landIs;
            if (PickedLand(out l, out landIs) || PickedPiece(out pieces, out piece, out away)) return false;
            if (!AutoOn || currentRoom == null || selectedLayer != 2 || selectedTileData < 0 || !HasLayer(2)) return false;
            var was = Cursor;
            Cursor = Cursors.WaitCursor; // the first time in an area, it reads all of its rooms
            try
            {
                auto = AutoTiles.For(currentArea, currentRoom);
                family = auto.Of(selectedTileData);
                auto.Pick(family, selectedTileData);
                // In the sky, drawing with the sky itself cuts the clouds away.
                pickedSky = family == null && !bucketButton.Checked && auto.IsSky(selectedTileData) && auto.High() != null;
                if (pickedSky) family = auto.High();
                if (family != null && family.Raised) family.Tall = wallHeight > 0 ? wallHeight : family.UsualTall;
            }
            finally { Cursor = was; }
            return family != null || selectedTileData == auto.Plain;
        }

        /// <summary>
        /// True if the picked tile belongs to a big piece that its room uses once, such as a pool of lava or the walls around a boss.
        /// Such a piece is stretched to what is drawn, on both layers. A wall of the room takes floor away.
        /// </summary>
        bool PickedPiece(out AutoPieces pieces, out AutoPieces.Piece piece, out bool takesAway)
        {
            pieces = null;
            piece = null;
            takesAway = false;
            AutoLand l;
            AutoLand.Kind landIs;
            if (PickedLand(out l, out landIs)) return false;
            if (!AutoOn || currentRoom == null || selectedTileData < 0 || selectedLayer != 1 && selectedLayer != 2 || !HasLayer(2) || currentRoom.GroundIsPicture) return false;
            pieces = AutoPieces.For(currentArea, currentRoom);
            piece = pieces.Of(selectedLayer, selectedTileData, out takesAway);
            return piece != null;
        }

        /// <summary>True if the picked tile is part of a tree, so that drawing with it plants trees.</summary>
        bool PickedTrees(out AutoTrees trees)
        {
            trees = null;
            AutoLand l;
            AutoLand.Kind landIs;
            if (PickedLand(out l, out landIs)) return false;
            if (!AutoOn || currentRoom == null || selectedTileData <= 0 || selectedLayer != 1 && selectedLayer != 2 || !HasLayer(1) || !HasLayer(2) || currentRoom.TopIsPicture) return false;
            var was = Cursor;
            Cursor = Cursors.WaitCursor; // the first time in an area, it reads the trees of its rooms
            try { trees = AutoTrees.Picked(currentArea, currentRoom, selectedLayer, selectedTileData); }
            finally { Cursor = was; }
            return trees != null;
        }

        /// <summary>True if the picked tile is part of a whole thing that the game sets down again and again, such as a dead tree.</summary>
        bool PickedThing(out AutoThings things, out AutoThings.Thing thing)
        {
            things = null;
            thing = null;
            AutoLand l;
            AutoLand.Kind landIs;
            AutoTrees trees;
            if (PickedLand(out l, out landIs) || PickedTrees(out trees)) return false;
            if (!AutoOn || currentRoom == null || selectedTileData <= 0 || selectedLayer != 1 && selectedLayer != 2 || !HasLayer(1) || !HasLayer(2) || currentRoom.TopIsPicture || currentRoom.GroundIsPicture) return false;
            var was = Cursor;
            Cursor = Cursors.WaitCursor; // the first time in an area, it reads its rooms
            try { things = AutoThings.For(currentArea, currentRoom); }
            finally { Cursor = was; }
            thing = things.Of(selectedLayer, selectedTileData);
            return thing != null;
        }

        /// <summary>High ground needs room for its rim and its wall.</summary>
        int SmallestAutoBrush
        {
            get
            {
                if (autoButton == null || !autoButton.Checked) return 1;
                AutoTiles auto;
                AutoTiles.Family family;
                if (!PickedFamily(out auto, out family) || family == null) return 1;
                // With its edge under the brush, a stroke needs room for the edge on both sides.
                if (!family.Raised && !AutoTiles.IsMass(family)) return edgeAround == 0 && !pickedSky && !(thin && AutoTiles.ByCorners(family)) ? (AutoTiles.ByCorners(family) ? 2 : 3) : 1;
                return BrushSizes.First(n => n >= Math.Min(family.Tall + 2, BrushSizes.Last()));
            }
        }

        /// <summary>True if the picked tile draws something by itself with Land off: a piece, trees, or a tile with edges.</summary>
        bool PickedAnything()
        {
            AutoTiles auto;
            AutoTiles.Family family;
            AutoTrees trees;
            AutoPieces pieces;
            AutoPieces.Piece piece;
            bool away;
            AutoThings things;
            AutoThings.Thing thing;
            return PickedPiece(out pieces, out piece, out away) || PickedTrees(out trees) || PickedThing(out things, out thing) || PickedFamily(out auto, out family);
        }

        void TellAuto()
        {
            SyncTools(); // the smallest brush depends on the tile
            bool bucket = bucketButton.Checked;
            if (!AutoOn) { statusText.Text = bucket ? "Click to fill touching tiles that match. Shift + click replaces that tile in the whole room." : "Drawing is on."; return; }
            AutoTiles auto;
            AutoTiles.Family family;
            AutoTrees trees;
            AutoPieces pieces;
            AutoPieces.Piece piece;
            bool away;
            AutoLand l;
            AutoLand.Kind landIs;
            AutoThings things;
            AutoThings.Thing thing;
            string idle;
            if (PickedLand(out l, out landIs)) statusText.Text = bucket ? landIs.Name + ": click to make the land under the click " + landIs.Name.ToLower() + ", and the tiles around it follow."
                : landIs.Name + ": draw, and the tiles follow" + (landAround == 0 ? ", only under the brush." : ", also up to " + landAround + (landAround == 1 ? " tile" : " tiles") + " around the brush, inside the outer box.") + " Right-click the map to pick another kind.";
            else if (LandIdle(out idle) && !PickedAnything()) statusText.Text = idle;
            else if (PickedPiece(out pieces, out piece, out away)) statusText.Text = !piece.Frame
                    ? piece.Name + ": draw, and it gets its rim at any size" + (piece.Tiles[0] != null && piece.Tiles[1] != null ? ", on both layers" : "") + ". Shift takes it away."
                : away ? "Walls: draw to fill the room in. The walls move with the floor, on both layers. Shift cuts floor out instead."
                : "Floor: draw, and the walls of the room follow around it, on both layers. Shift, or drawing with a wall tile picked, fills the room in again.";
            else if (PickedTrees(out trees)) statusText.Text = bucket ? "Trees: click to plant them on all touching ground of that kind. Turn \"Auto edges\" off above to fill with the tile as it is."
                : trees.Staggered ? "Trees: a click plants one, and drawing grows thick forest, with vines and light strewn in. They only go where the ground is free. Shift takes trees away."
                : "Trees: a click plants one, and drawing grows a forest in rows. They only go where the ground is free. Shift takes trees away.";
            else if (PickedThing(out things, out thing)) statusText.Text = "A whole thing, " + thing.W + " by " + thing.H + " tiles: a click sets it down, and drawing sets more of them side by side. It only goes where the ground is free. Shift takes it away.";
            else if (currentRoom == null || selectedTileData < 0) statusText.Text = "Pick a path, water or cliff tile, then draw. Its edges follow.";
            else if (PickedFamily(out auto, out family)) statusText.Text = family == null ? "Plain ground: it clears paths and water away, and their edges follow."
                : pickedSky ? "Open sky: draw to cut the clouds away, and their rims follow."
                : AutoTiles.IsMass(family) ? (bucket ? "Wall: click to fill, and its top, sides and face follow. Turn \"Auto edges\" off above to fill with the tile as it is."
                    : "Wall: draw, and its top, sides and face follow. Shift takes it away. A wall is at least " + SmallestAutoBrush + " by " + SmallestAutoBrush + " tiles.")
                : family.Raised && auto.Floats ? (bucket ? "Clouds: click to fill, and their rims follow. Turn \"Auto edges\" off above to fill with the tile as it is."
                    : "Clouds: draw, and their rims follow. Shift, or drawing with the open sky, cuts them away. A cloud is at least " + SmallestAutoBrush + " by " + SmallestAutoBrush + " tiles.")
                : bucket ? family.Name + ": click to fill, and the edges follow. Turn \"Auto edges\" off above to fill with the tile as it is."
                : family.Name + ": draw, and the edges follow. Shift takes it away." + (family.Raised ? " A hill is at least " + SmallestAutoBrush + " by " + SmallestAutoBrush + " tiles. A stroke that stays on the flat top of a hill draws a hill on it." : "")
                    + (!bucket && !family.Raised && edgeAround == 0 && !(thin && AutoTiles.ByCorners(family)) ? " Its edge stays under the brush." : "")
                    + (AutoTiles.ByCorners(family) ? (thin ? " Thin is on: the strip is one tile wide and runs between the tiles." : " \"Thin\" above draws a strip one tile wide.") : "");
            else statusText.Text = selectedLayer == 1 ? "Top tiles have no automatic edges, so this draws the tile as it is." : "No edges are known for this tile, so it is drawn as it is.";
            mapGridBox.Invalidate();
        }

        /// <summary>Starts a stroke with automatic edges. False if this tile is drawn as it is.</summary>
        bool StartAuto(Point tile)
        {
            autoTiles = null;
            autoTrees = null;
            autoThings = null;
            autoPieces = null;
            autoLand = null;
            if (!climbButton.Checked && StartLand(tile)) return true;
            AutoTiles auto;
            AutoTrees trees;
            AutoPieces pieces;
            bool away;
            if (!climbButton.Checked && PickedPiece(out pieces, out autoPiece, out away))
            {
                autoPieces = pieces;
                autoTiles = AutoTiles.For(currentArea, currentRoom);
                bool shift = (ModifierKeys & Keys.Shift) != 0 && !bucketButton.Checked;
                autoRemove = autoPiece.Frame ? away != shift : shift;
                autoFromTop = before[0];
                autoFrom = before[1];
                autoStart = tile.Y * currentRoom.roomSize.X + tile.X;
                autoPlaces.Clear();
                if (!bucketButton.Checked) { AutoLine(tile, tile); return true; }
                int filled = AutoDraw(Matching(tile, FillsEverywhere, 2));
                EndStroke();
                statusText.Text = filled == 0 ? "Nothing to change there." : autoPiece.Name + ": filled. " + filled + (filled == 1 ? " tile" : " tiles") + " changed. Ctrl + Z takes it back.";
                return true;
            }
            if (!climbButton.Checked && PickedTrees(out trees))
            {
                autoTrees = trees;
                autoTiles = AutoTiles.For(currentArea, currentRoom);
                autoRemove = (ModifierKeys & Keys.Shift) != 0 && !bucketButton.Checked;
                autoFromTop = before[0];
                autoFrom = before[1];
                autoStart = tile.Y * currentRoom.roomSize.X + tile.X;
                autoPlaces.Clear();
                if (!bucketButton.Checked) { AutoLine(tile, tile); return true; }
                int planted = AutoDraw(Matching(tile, FillsEverywhere, 2)); // the ground under the click says where
                EndStroke();
                statusText.Text = planted == 0 ? "No tree fits there." : "Trees planted. " + planted + (planted == 1 ? " tile" : " tiles") + " changed. Ctrl + Z takes it back.";
                return true;
            }
            AutoThings things;
            if (!climbButton.Checked && !bucketButton.Checked && PickedThing(out things, out autoThing))
            {
                autoThings = things;
                autoTiles = AutoTiles.For(currentArea, currentRoom);
                autoRemove = (ModifierKeys & Keys.Shift) != 0;
                autoFromTop = before[0];
                autoFrom = before[1];
                autoStart = tile.Y * currentRoom.roomSize.X + tile.X;
                autoPlaces.Clear();
                AutoLine(tile, tile);
                return true;
            }
            if (climbButton.Checked || !PickedFamily(out auto, out autoFamily)) return false;
            autoTiles = auto;
            autoRemove = ((ModifierKeys & Keys.Shift) != 0 || pickedSky) && !bucketButton.Checked;
            autoFrom = before[1];
            autoStart = tile.Y * currentRoom.roomSize.X + tile.X;
            autoPlaces.Clear();
            autoCorners.Clear();
            insideCells.Clear();
            if (!bucketButton.Checked)
            {
                if (ThinNow) { lastCorner = CornerNear(tile); AutoThin(lastCorner, lastCorner); }
                else AutoLine(tile, tile);
                return true;
            }
            int count = AutoDraw(Matching(tile, FillsEverywhere));
            EndStroke();
            statusText.Text = count == 0 ? "That is already filled." : "Filled, with edges. " + count + (count == 1 ? " tile" : " tiles") + " changed. Ctrl + Z takes it back.";
            return true;
        }

        void AutoLine(Point from, Point to)
        {
            if (ThinNow && autoTrees == null && autoThings == null && autoPieces == null && autoLand == null) { var c = CornerNear(to); AutoThin(lastCorner, c); lastCorner = c; }
            else if (InsideNow)
            {
                // The edge stays under the brush: only what lies inside the stroke is filled.
                int had = insideCells.Count, w = currentRoom.roomSize.X;
                foreach (var t in LineOf(from, to)) insideCells.Add(t.Y * w + t.X);
                if (insideCells.Count == had) return;
                if (AutoTiles.ByCorners(autoFamily)) { autoCorners.Clear(); foreach (int v in CornersInside(insideCells)) autoCorners.Add(v); }
                else { autoPlaces.Clear(); foreach (int i in CellsInside(insideCells)) autoPlaces.Add(i); }
                AutoDraw(new Point[0], true);
            }
            else AutoDraw(LineOf(from, to));
        }

        /// <summary>True while a stroke keeps its edge under the brush: "Change around" is 0 for a path, water or other ground with edges.</summary>
        bool InsideNow { get { return edgeAround == 0 && autoButton.Checked && !bucketButton.Checked && autoTrees == null && autoThings == null && autoPieces == null && autoLand == null && autoFamily != null && !autoFamily.Raised && !AutoTiles.IsMass(autoFamily) && !autoRemove && !ThinNow; } }

        /// <summary>True if the Thin switch is on for a tile that it works with.</summary>
        bool ThinPicked { get { AutoTiles auto; AutoTiles.Family family; return thin && PickedFamily(out auto, out family) && AutoTiles.ByCorners(family); } }

        /// <summary>True while a stroke is a thin strip: the Thin switch is on and the picked tile has a whole set to draw one with.</summary>
        bool ThinNow { get { return thin && autoButton.Checked && !bucketButton.Checked && AutoTiles.ByCorners(autoFamily); } }

        /// <summary>The corner of a tile that the mouse is nearest to, counted in tiles from the top left of the room.</summary>
        Point CornerNear(Point tile)
        {
            var mouse = mapGridBox.PointToClient(Cursor.Position);
            float zoom = mapGridBox.Zoom > 0 ? mapGridBox.Zoom : 1;
            double x = mouse.X / zoom / 16.0 - tile.X, y = mouse.Y / zoom / 16.0 - tile.Y;
            return new Point(tile.X + (x >= .5 ? 1 : 0), tile.Y + (y >= .5 ? 1 : 0));
        }

        /// <summary>For tests: a whole thin stroke between two corners, as the mouse would draw it.</summary>
        internal int AutoThinTest(Point from, Point to)
        {
            EndStroke();
            BeginStroke();
            AutoTiles auto;
            if (!PickedFamily(out auto, out autoFamily)) return -1;
            autoTiles = auto;
            autoTrees = null;
            autoThings = null;
            autoPieces = null;
            autoLand = null;
            autoRemove = false;
            autoFrom = before[1];
            autoPlaces.Clear();
            autoCorners.Clear();
            insideCells.Clear();
            int changed = AutoThin(from, to);
            EndStroke();
            return changed;
        }

        /// <summary>A thin stroke from one corner to another, one step at a time and never slanted, so that it stays one strip.</summary>
        internal int AutoThin(Point from, Point to)
        {
            int vw = currentRoom.roomSize.X + 1, had = autoCorners.Count;
            var at = from;
            autoCorners.Add(at.Y * vw + at.X);
            while (at != to)
            {
                if (Math.Abs(to.X - at.X) >= Math.Abs(to.Y - at.Y)) at.X += Math.Sign(to.X - at.X); else at.Y += Math.Sign(to.Y - at.Y);
                autoCorners.Add(at.Y * vw + at.X);
            }
            return autoCorners.Count == had ? 0 : AutoDraw(new Point[0], true);
        }

        /// <summary>Works out the whole stroke again from the ground that it began on, so that the order of drawing does not matter.</summary>
        int AutoDraw(IEnumerable<Point> tiles, bool more = false)
        {
            int w = currentRoom.roomSize.X, had = autoPlaces.Count;
            foreach (var t in tiles) autoPlaces.Add(t.Y * w + t.X);
            if (autoPlaces.Count == had && !more) return 0;
            if (autoLand != null) return DrawLand();
            if (autoPieces != null)
            {
                int[] up, down;
                autoPieces.Draw(autoPiece, HasLayer(1) && !currentRoom.TopIsPicture ? autoFromTop : null, autoFrom, w, autoPlaces, autoRemove, out up, out down);
                var cells = new List<Stroke.Cell>();
                for (int i = 0; i < down.Length; i++)
                {
                    if (up != null && up[i] != currentRoom.GetTileData(1, i * 2)) cells.Add(new Stroke.Cell { Layer = 1, At = i, New = up[i] });
                    if (down[i] != currentRoom.GetTileData(2, i * 2)) cells.Add(new Stroke.Cell { Layer = 2, At = i, New = down[i] });
                }
                return Change(cells);
            }
            if (autoTrees != null)
            {
                int[] up, down;
                autoTrees.Draw(autoFromTop, autoFrom, w, autoPlaces, autoRemove, autoStart, out up, out down);
                var cells = new List<Stroke.Cell>();
                for (int i = 0; i < up.Length; i++)
                {
                    if (up[i] != currentRoom.GetTileData(1, i * 2)) cells.Add(new Stroke.Cell { Layer = 1, At = i, New = up[i] });
                    if (down[i] != currentRoom.GetTileData(2, i * 2)) cells.Add(new Stroke.Cell { Layer = 2, At = i, New = down[i] });
                }
                return Change(cells);
            }
            if (autoThings != null)
            {
                int[] up, down;
                autoThings.Draw(autoThing, autoFromTop, autoFrom, w, autoPlaces, autoRemove, autoStart, out up, out down);
                var cells = new List<Stroke.Cell>();
                for (int i = 0; i < up.Length; i++)
                {
                    if (up[i] != currentRoom.GetTileData(1, i * 2)) cells.Add(new Stroke.Cell { Layer = 1, At = i, New = up[i] });
                    if (down[i] != currentRoom.GetTileData(2, i * 2)) cells.Add(new Stroke.Cell { Layer = 2, At = i, New = down[i] });
                }
                return Change(cells);
            }
            int[] now;
            if (autoFamily == null)
            {
                now = (int[])autoTiles.Clear(autoFrom, w, autoPlaces).Clone();
                foreach (int i in autoPlaces) now[i] = selectedTileData;
            }
            else
            {
                now = autoFrom;
                var under = insideCells.Count > 0 ? (ICollection<int>)insideCells : autoPlaces;
                if (!autoFamily.Raised && !autoRemove) now = autoTiles.Clear(now, w, under.Where(i => autoTiles.Of(now[i]) != autoFamily && !autoTiles.LiesOn(autoFamily, now[i])).ToList());
                autoTiles.Levels = autoFamily.Raised && !autoTiles.Floats && !bucketButton.Checked ? hillSteps : 1;
                try { now = autoTiles.Draw(autoFamily, now, w, autoPlaces, autoRemove, autoStart, autoCorners); }
                finally { autoTiles.Levels = 1; }
            }
            return Change(Enumerable.Range(0, now.Length).Where(i => now[i] != currentRoom.GetTileData(2, i * 2)).Select(i => new Stroke.Cell { Layer = 2, At = i, New = now[i] }).ToList());
        }
    }
}
