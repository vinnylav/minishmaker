using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using MinishMaker.Core;

namespace MinishMaker.UI
{
    /// <summary>The "Auto brush" on the drawing map: draw with a path, water or cliff tile, and the edges and corners follow.</summary>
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
        AutoGuess autoGuess; // set while a stroke draws the best guess for a tile that nothing else knows
        AutoGuess.Thing autoGuessThing;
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
            autoButton = new ToolStripButton("Auto brush")
            {
                CheckOnClick = true, DisplayStyle = ToolStripItemDisplayStyle.Text,
                ToolTipText = "Draws paths, water, hills, trees and cave walls, and adds the edges and corners by itself"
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
                box.MouseUp += (s, e) => { if (s != mapGridBox || e.Button == MouseButtons.Right) TellPicked(); };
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

        /// <summary>
        /// True if the picked tile is drawn by best guess: nothing else knows it, and the rooms of the game show enough of the thing
        /// that it belongs to (a hedge, a wall, a flower bed) to draw shapes of it, on both layers.
        /// </summary>
        bool PickedGuess(out AutoGuess guess, out AutoGuess.Thing thing)
        {
            guess = null;
            thing = null;
            if (!AutoOn || currentRoom == null || selectedTileData < 0 || selectedLayer != 1 && selectedLayer != 2 || !HasLayer(2)) return false;
            if (selectedLayer == 1 && (selectedTileData == 0 || !HasLayer(1) || currentRoom.TopIsPicture)) return false;
            AutoLand l;
            AutoLand.Kind landIs;
            AutoPieces pieces;
            AutoPieces.Piece piece;
            bool away;
            AutoTrees trees;
            AutoThings things;
            AutoThings.Thing whole;
            AutoTiles auto;
            AutoTiles.Family family;
            if (PickedLand(out l, out landIs) || PickedPiece(out pieces, out piece, out away) || PickedTrees(out trees) || !bucketButton.Checked && PickedThing(out things, out whole) || PickedFamily(out auto, out family)) return false;
            var was = Cursor;
            Cursor = Cursors.WaitCursor; // the first time in an area, it reads all of its rooms
            try
            {
                guess = AutoGuess.For(currentArea, currentRoom);
                thing = guess.Of(selectedLayer, selectedTileData);
            }
            finally { Cursor = was; }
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

        /// <summary>After a change to what the Auto brush or the bucket draws: the options and the line under them follow.</summary>
        void TellAuto()
        {
            SyncTools();
            statusText.Text = "";
            mapGridBox.Invalidate();
        }

        /// <summary>What a stroke, or a click of the bucket, does with the picked tile, for the line under the options.</summary>
        string AutoWords(bool bucket, Action<string, string> key)
        {
            AutoTiles auto;
            AutoTiles.Family family;
            AutoTrees trees;
            AutoPieces pieces;
            AutoPieces.Piece piece;
            bool away;
            AutoLand l;
            AutoLand.Kind kind;
            AutoThings things;
            AutoThings.Thing thing;
            Action<string, bool> keys = (shift, size) =>
            {
                if (bucket) return;
                if (shift != null) key("Shift + drag", shift);
                key("Right-click", "picks from the map");
                if (size) key("[ ]", "size");
            };
            if (selectedTileData < 0)
            {
                keys(null, true);
                return "Choose what to draw under \"Draw\" above, or click a tile on the right. Its edges and corners draw themselves.";
            }
            if (PickedLand(out l, out kind))
            {
                keys(null, true);
                return kind.Name + ": " + (bucket ? "click a floor or a wall to turn all of it into this. The tiles around it follow."
                    : "drag where it should go." + (landAround == 0 ? " Only tiles under the brush change." : " Tiles inside the dashed box may change to join it up."));
            }
            if (PickedPiece(out pieces, out piece, out away))
            {
                if (!piece.Frame)
                {
                    keys("erases", true);
                    return piece.Name + ": " + (bucket ? "click to fill" : "drag to draw a pool of any size") + ". It gets its rim by itself.";
                }
                keys(away ? "opens floor" : "fills it in", true);
                return away ? "Walls: " + (bucket ? "click" : "drag") + " to fill the room in. The walls move with the floor." : "Floor: " + (bucket ? "click" : "drag") + " to open the room up. The walls of the room move out around it.";
            }
            if (PickedTrees(out trees))
            {
                keys("takes trees away", true);
                return "Trees: " + (bucket ? "click to plant them on all touching ground of that kind." : "click for one tree, or drag for a forest. They only grow where the ground is free.");
            }
            if (!bucket && PickedThing(out things, out thing))
            {
                keys("takes it away", true);
                return "Whole thing, " + thing.W + " by " + thing.H + " tiles: click to set it down, or drag for a row of them. It only goes where the ground is free.";
            }
            AutoGuess guess;
            AutoGuess.Thing guessed;
            if (PickedGuess(out guess, out guessed))
            {
                keys("erases", true);
                return "Best guess, " + guessed.Name.ToLower() + ": " + (bucket ? "click to fill" : "drag to draw") + " more of what this tile is a part of. Its rims, corners and faces follow, as the game's rooms show them"
                    + (guessed.LeastW > 1 || guessed.LeastH > 1 ? ", and it is never thinner than " + guessed.LeastW + " by " + guessed.LeastH + "." : ".") + " For the tile alone, use the Brush.";
            }
            if (!PickedFamily(out auto, out family))
            {
                keys(null, true);
                bool floor = LandFits && !land && AutoLand.For(currentArea, currentRoom).KindOf(selectedLayer, selectedTileData) != null;
                return "The game's rooms show too little of this tile to guess what goes around it, so it is drawn as it is. " + (floor ? "To shape the cave with it, pick \"Floors and walls\" above." : "Choose something else under \"Draw\" above.");
            }
            if (family == null || pickedSky)
            {
                keys(null, true);
                return pickedSky ? "Open sky: drag to cut clouds away. Their rims follow." : "Plain ground: " + (bucket ? "click" : "drag") + " to clear paths and water away. What is left gets new edges.";
            }
            keys("erases", !ThinPicked);
            string name = NameOf(auto, family) + ": ", does = bucket ? "click to fill, and " : "drag to draw, and ", least = bucket ? "" : " The brush has to be " + SmallestAutoBrush + " or more, or there is no room for it.";
            if (AutoTiles.IsMass(family)) return name + does + "its top, sides and face draw themselves." + least;
            if (family.Raised && auto.Floats) return name + does + "their rims draw themselves." + least;
            if (family.Raised) return name + does + "the cliffs around it draw themselves. To stack a hill on a hill, start on its flat top." + (bucket ? "" : " Needs a brush of " + SmallestAutoBrush + " or more.");
            if (ThinPicked) return name + "drag to draw a trail one tile wide, with both of its edges.";
            return name + does + "the edges and corners draw themselves" + (bucket ? "." : edgeAround == 0 ? ". They stay under the brush." : ", one tile around the brush.");
        }

        /// <summary>Starts a stroke with automatic edges. False if this tile is drawn as it is.</summary>
        bool StartAuto(Point tile)
        {
            autoTiles = null;
            autoTrees = null;
            autoThings = null;
            autoPieces = null;
            autoLand = null;
            autoGuess = null;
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
            AutoGuess guess;
            if (!climbButton.Checked && PickedGuess(out guess, out autoGuessThing))
            {
                autoGuess = guess;
                autoTiles = AutoTiles.For(currentArea, currentRoom);
                autoRemove = (ModifierKeys & Keys.Shift) != 0 && !bucketButton.Checked;
                autoFromTop = HasLayer(1) && !currentRoom.TopIsPicture ? before[0] : null;
                autoFrom = before[1];
                autoStart = tile.Y * currentRoom.roomSize.X + tile.X;
                autoPlaces.Clear();
                if (!bucketButton.Checked) { AutoLine(tile, tile); return true; }
                int guessed = AutoDraw(Matching(tile, FillsEverywhere, 2)); // the ground under the click says where
                EndStroke();
                statusText.Text = guessed == 0 ? "Nothing to change there." : "Filled by best guess. " + guessed + (guessed == 1 ? " tile" : " tiles") + " changed. Ctrl + Z takes it back.";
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
            if (ThinNow && autoTrees == null && autoThings == null && autoPieces == null && autoLand == null && autoGuess == null) { var c = CornerNear(to); AutoThin(lastCorner, c); lastCorner = c; }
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

        /// <summary>True while a stroke keeps its edge under the brush: "Inside brush" is picked for a path, water or other ground with edges.</summary>
        bool InsideNow { get { return edgeAround == 0 && autoButton.Checked && !bucketButton.Checked && autoTrees == null && autoThings == null && autoPieces == null && autoLand == null && autoGuess == null && autoFamily != null && !autoFamily.Raised && !AutoTiles.IsMass(autoFamily) && !autoRemove && !ThinNow; } }

        /// <summary>True if Trail is picked for a tile that it works with.</summary>
        bool ThinPicked { get { AutoTiles auto; AutoTiles.Family family; return thin && PickedFamily(out auto, out family) && AutoTiles.ByCorners(family); } }

        /// <summary>True while a stroke is a thin strip: Trail is picked and the picked tile has a whole set to draw one with.</summary>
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
            autoGuess = null;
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
            if (autoGuess != null)
            {
                int[] up, down;
                autoGuess.Draw(autoGuessThing, autoFromTop, autoFrom, w, autoPlaces, autoRemove, out up, out down);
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
