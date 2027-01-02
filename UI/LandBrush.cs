using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using MinishMaker.Core;

namespace MinishMaker.UI
{
    /// <summary>
    /// "Floors and walls" of the Auto brush (the code calls it land): what is drawn is a kind of land, a floor or the walls, and the tiles follow (see AutoLand).
    /// Around the brush lies a ring: tiles in it may change to meet what was drawn, and nothing further out does.
    /// </summary>
    public partial class MainWindow
    {
        const int SampleSize = 32; // the pictures in the list of what to draw
        static readonly int[] LandRings = { 0, 1, 2, 3, 4, 6 };
        bool land;               // "Floors and walls" is picked, not "Paths and water"
        int landAround = 3;      // how many tiles around the brush may change
        int edgeAround = 1;      // the same for a path, water or other ground with edges: 1 puts its edge around the brush, 0 keeps it under the brush
        readonly HashSet<int> insideCells = new HashSet<int>(); // what a stroke went over, while its edge is kept under the brush
        ToolStripButton landOption, edgesOption;
        ToolStripDropDownButton landKinds;
        ToolStripLabel landRingLabel, landLabel;
        readonly List<ToolStripButton> landRings = new List<ToolStripButton>();
        AutoLand autoLand;       // set while a stroke shapes land
        AutoLand.Kind landKind;

        /// <summary>True if strokes shape land now: the switch is on, with the Auto edges tool or a bucket that fills with edges.</summary>
        bool LandOn { get { return land && AutoOn; } }

        /// <summary>The list of what the Auto brush can draw in this room, which is the first thing to pick.</summary>
        void SetUpDrawList()
        {
            landKinds = new ToolStripDropDownButton("Draw") { DisplayStyle = ToolStripItemDisplayStyle.ImageAndText, ImageScaling = ToolStripItemImageScaling.None, ToolTipText = "Everything that the Auto brush can draw in this room, each with a picture.\nClicking a tile in the list on the right, or right-clicking one on the map, picks it too." };
            landKinds.DropDownOpening += (s, e) => ListLandKinds();
            optionBar.Items.Add(landKinds);
        }

        void SetUpLandOptions(Func<string, string, Action, ToolStripButton> option, Func<string, string, ToolStripLabel> name)
        {
            land = Theme.Setting("land") == "1";
            int ring;
            if (int.TryParse(Theme.Setting("landring"), out ring) && LandRings.Contains(ring)) landAround = ring;
            if (Theme.Setting("edgering") == "0") edgeAround = 0;
            landLabel = name("Shape:", "What a stroke shapes in this cave or room");
            landOption = option("Floors and walls", "You carve the room itself: draw where the floor goes or where solid wall goes, and all the wall tiles around it follow.", null);
            landOption.Click += (s, e) => { SetLand(true); TellAuto(); };
            edgesOption = option("Paths and water", "You draw something on the floor, such as a path or a pool. It gets its own edges, and the room around it stays.", null);
            edgesOption.Click += (s, e) => { SetLand(false); TellAuto(); };
            landRingLabel = name("Edges:", "");
            foreach (int n in LandRings)
            {
                int tiles = n;
                var b = option(n.ToString(), "", null);
                b.Click += (s, e) =>
                {
                    if (LandShapes) { landAround = tiles; Theme.Keep("landring", tiles.ToString()); }
                    else { edgeAround = tiles; Theme.Keep("edgering", tiles.ToString()); }
                    TellAuto();
                };
                landRings.Add(b);
            }
        }

        void SetLand(bool on)
        {
            land = on;
            Theme.Keep("land", on ? "1" : "0");
        }

        /// <summary>True if the open room has floors and walls that the Auto brush can shape. Out of doors, and where the game shows too little, it has none.</summary>
        bool LandFits
        {
            get
            {
                if (currentRoom == null || !HasLayer(2)) return false;
                var was = Cursor;
                Cursor = Cursors.WaitCursor; // the first time in an area, it reads all of its rooms
                try { return AutoLand.For(currentArea, currentRoom).Works; }
                finally { Cursor = was; }
            }
        }

        void ShowLandOptions(ToolStripButton tool)
        {
            bool can = tool == autoButton || tool == bucketButton && bucketAuto, fits = can && LandFits;
            landLabel.Visible = landOption.Visible = edgesOption.Visible = fits;
            landOption.Checked = land;
            edgesOption.Checked = !land;
            bool shapes = fits && LandShapes, edges = !shapes && tool == autoButton && EdgeRingFits && !ThinPicked;
            landKinds.Visible = can;
            landKinds.Text = "Draw: " + (can && selectedTileData >= 0 ? PickedName() ?? "this tile only" : "choose...");
            landRingLabel.Visible = shapes || edges;
            landRingLabel.Text = shapes ? "Blend:" : "Edges:";
            landRingLabel.ToolTipText = shapes ? "How many tiles around the brush may change, so that what you draw joins what is there. Nothing further out changes." : "Where the edge of what you draw goes";
            // A path or water has an edge one tile wide, which lies around the brush or under it. Land can change further out.
            for (int i = 0; i < landRings.Count; i++)
            {
                int n = LandRings[i];
                var b = landRings[i];
                b.Visible = shapes || edges && n <= 1;
                b.Checked = n == (shapes ? landAround : edgeAround);
                b.Text = shapes || n > 1 ? n.ToString() : n == 0 ? "Inside brush" : "Around brush";
                b.ToolTipText = !shapes ? (n == 0 ? "What you draw, with its edge, is exactly as wide as the brush.\nWhat a stroke cuts through, such as water under a path, still gets its own edge where it was cut."
                        : "The brush is filled whole, and the edge goes one tile around it. The dashed box shows how far that is.")
                    : n == 0 ? "Only the tiles under the brush change." : "Tiles up to " + n + " away from the brush may change, so that what you draw joins what is there. The dashed box shows how far that is.";
            }
        }

        /// <summary>True if the picked tile shapes land now.</summary>
        bool LandShapes { get { AutoLand l; AutoLand.Kind kind; return PickedLand(out l, out kind); } }

        /// <summary>True if the picked tile draws ground with an edge one tile wide, which can lie around the brush or under it: a path, water, dirt.</summary>
        bool EdgeRingFits
        {
            get
            {
                AutoTiles auto;
                AutoTiles.Family family;
                return autoButton != null && autoButton.Checked && PickedFamily(out auto, out family) && family != null && !family.Raised && !AutoTiles.IsMass(family) && !pickedSky;
            }
        }

        /// <summary>True while strokes keep their edge under the brush.</summary>
        bool EdgeInside { get { return edgeAround == 0 && EdgeRingFits; } }

        /// <summary>The corners of tiles that lie inside what a stroke went over: every tile around such a corner was gone over.</summary>
        IEnumerable<int> CornersInside(HashSet<int> cells)
        {
            int w = currentRoom.roomSize.X, h = currentRoom.roomSize.Y, vw = w + 1;
            foreach (int i in cells)
            {
                int x = i % w, y = i / w; // the corner at the bottom right of this tile
                if (x + 1 < w && y + 1 < h && cells.Contains(i + 1) && cells.Contains(i + w) && cells.Contains(i + w + 1)) yield return (y + 1) * vw + x + 1;
            }
        }

        /// <summary>The tiles that a stroke went over, without its outermost ones.</summary>
        IEnumerable<int> CellsInside(HashSet<int> cells)
        {
            int w = currentRoom.roomSize.X, h = currentRoom.roomSize.Y;
            foreach (int i in cells)
            {
                bool all = true;
                for (int dy = -1; dy <= 1 && all; dy++)
                    for (int dx = -1; dx <= 1 && all; dx++)
                    {
                        int x = i % w + dx, y = i / w + dy;
                        if (x >= 0 && y >= 0 && x < w && y < h && !cells.Contains(y * w + x)) all = false;
                    }
                if (all) yield return i;
            }
        }

        /// <summary>The kind of land that the picked tile shows. False if Land is off, the room has no land to learn from, or the tile is no land.</summary>
        bool PickedLand(out AutoLand l, out AutoLand.Kind kind)
        {
            l = null;
            kind = null;
            if (!LandOn || currentRoom == null || selectedTileData < 0 || selectedLayer != 1 && selectedLayer != 2 || !HasLayer(2)) return false;
            var was = Cursor;
            Cursor = Cursors.WaitCursor; // the first time in an area, it reads all of its rooms
            try { l = AutoLand.For(currentArea, currentRoom); }
            finally { Cursor = was; }
            if (!l.Works) return false;
            kind = l.KindOf(selectedLayer, selectedTileData);
            return kind != null;
        }

        /// <summary>What the picked tile draws, by name. Null if it draws nothing but itself.</summary>
        string PickedName()
        {
            AutoLand l;
            AutoLand.Kind kind;
            AutoPieces pieces;
            AutoPieces.Piece piece;
            bool away;
            AutoTrees trees;
            AutoThings things;
            AutoThings.Thing thing;
            AutoTiles auto;
            AutoTiles.Family family;
            // Picked from the list, it keeps the name that the list gave it.
            if (listedName != null && listedLayer == selectedLayer && listedTile == selectedTileData && listedRoom == AutoTiles.Key(currentArea, currentRoom) && !LandShapes) return listedName;
            if (PickedLand(out l, out kind)) return kind.Name;
            if (PickedPiece(out pieces, out piece, out away)) return piece.Frame ? (away ? "Walls" : "Floor") : piece.Name;
            if (PickedTrees(out trees)) return NameOf(trees);
            if (!bucketButton.Checked && PickedThing(out things, out thing)) return "Whole thing";
            AutoGuess guess;
            AutoGuess.Thing guessed;
            if (PickedGuess(out guess, out guessed)) return guessed.Name;
            if (!PickedFamily(out auto, out family)) return null;
            return family == null || pickedSky ? (pickedSky ? "Open sky" : "Plain ground") : NameOf(auto, family);
        }

        /// <summary>A small patch of what a tile draws, with its edges, on plain ground.</summary>
        Bitmap Sample(AutoTiles auto, AutoTiles.Family family, Bitmap tiles)
        {
            int inside = family.Raised || AutoTiles.IsMass(family) ? 5 : 2, w = inside + 4, show = inside + 2;
            var ground = Enumerable.Repeat(auto.Plain, w * w).ToArray();
            var places = new HashSet<int>(Enumerable.Range(0, w * w).Where(i => i % w >= 2 && i % w < 2 + inside && i / w >= 2 && i / w < 2 + inside));
            auto.Pick(family, family.Fill);
            if (family.Raised) family.Tall = family.UsualTall;
            var drawn = auto.Draw(family, ground, w, places, false, 2 * w + 2, new HashSet<int>());
            var image = new Bitmap(SampleSize, SampleSize);
            using (var patch = new Bitmap(show * 16, show * 16))
            {
                using (var g = Graphics.FromImage(patch))
                    for (int y = 0; y < show; y++)
                        for (int x = 0; x < show; x++)
                        {
                            int t = drawn[(y + 1) * w + x + 1];
                            if (t >= 0) g.DrawImage(tiles, new Rectangle(x * 16, y * 16, 16, 16), new Rectangle(t % 16 * 16, t / 16 * 16, 16, 16), GraphicsUnit.Pixel);
                        }
                using (var g = Graphics.FromImage(image))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    g.DrawImage(patch, new Rectangle(0, 0, SampleSize, SampleSize), new Rectangle(0, 0, patch.Width, patch.Height), GraphicsUnit.Pixel);
                }
            }
            return image;
        }

        /// <summary>True if two samples can hardly be told apart.</summary>
        static bool Alike(Bitmap a, Bitmap b)
        {
            int apart = 0, count = 0;
            for (int y = 0; y < a.Height; y += 2)
                for (int x = 0; x < a.Width; x += 2, count++)
                {
                    Color p = a.GetPixel(x, y), q = b.GetPixel(x, y);
                    if (Math.Abs(p.R - q.R) + Math.Abs(p.G - q.G) + Math.Abs(p.B - q.B) > 60) apart++;
                }
            return apart * 12 < count;
        }

        string NameOf(AutoTrees trees) { return AutoTrees.All(currentArea, currentRoom).Count(t => t.Any) < 2 ? "Trees" : trees.Kind == 0 ? "Trees: pines" : "Trees: round leafy"; }

        static string NameOf(AutoTiles auto, AutoTiles.Family f) { return f.Raised ? (auto.Floats ? "Clouds" : "High ground") : AutoTiles.IsMass(f) ? "Wall" : f.Name; }

        void ListLandKinds()
        {
            foreach (ToolStripItem old in landKinds.DropDownItems.Cast<ToolStripItem>().ToList()) { if (old.Image != null) old.Image.Dispose(); old.Dispose(); }
            landKinds.DropDownItems.Clear();
            if (currentRoom == null || !HasLayer(2)) return;
            var pictures = currentRoom.DrawTilesetImages(16, currentArea);
            Func<int, int, Bitmap> look = (layer, tile) =>
            {
                var image = new Bitmap(SampleSize, SampleSize);
                using (var g = Graphics.FromImage(image))
                {
                    g.InterpolationMode = InterpolationMode.NearestNeighbor;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    g.DrawImage(pictures[layer == 1 ? 0 : 1], new Rectangle(0, 0, SampleSize, SampleSize), new Rectangle(tile % 16 * 16, tile / 16 * 16, 16, 16), GraphicsUnit.Pixel);
                }
                return image;
            };
            // In a cave, its floors and walls come first, and then what can be drawn on them. Picking one also picks the shape that goes with it.
            bool shapes = LandFits;
            Action<string> heading = text => landKinds.DropDownItems.Add(new ToolStripLabel(text) { Font = Theme.Bold, Margin = new Padding(2, 6, 2, 2) });
            if (shapes)
            {
                heading("Floors and walls: shape the room");
                foreach (var k in AutoLand.For(currentArea, currentRoom).Kinds)
                {
                    var kind = k;
                    landKinds.DropDownItems.Add(new ToolStripMenuItem(kind.Name, look(kind.Layer, kind.Tile), (s, e) => { SetLand(true); PickLand(kind); }) { ImageScaling = ToolStripItemImageScaling.None });
                }
                heading("Paths and water: drawn on the floor");
            }
            int first = landKinds.DropDownItems.Count;
            {
                // What the tiles of this room draw by themselves: each path, water and high ground once, under its commonest tile here.
                var was = Cursor;
                Cursor = Cursors.WaitCursor;
                try
                {
                    var auto = AutoTiles.For(currentArea, currentRoom);
                    int count = currentRoom.roomSize.X * currentRoom.roomSize.Y;
                    var used = Enumerable.Range(0, count).Select(i => currentRoom.GetTileData(2, i * 2)).GroupBy(t => t).OrderByDescending(g => g.Count()).Select(g => g.Key).ToList();
                    var shown = new HashSet<AutoTiles.Family>();
                    Action<string, int> add = (name, tile) =>
                        landKinds.DropDownItems.Add(new ToolStripMenuItem(name, look(2, tile), (s, e) => { if (shapes) SetLand(false); PickGround(tile); }) { ImageScaling = ToolStripItemImageScaling.None });
                    if (auto.Of(auto.Plain) == null) add("Plain ground", auto.Plain);
                    // First what this room uses, then all else that the area has, so that an empty room can be begun from the list:
                    // high ground and water before the paths, and of those the ones that the game's rooms use most.
                    var pink = PinkTiles.For(currentArea, currentRoom, 2);
                    var often = UsedInGame();
                    var found = new List<KeyValuePair<AutoTiles.Family, int>>();
                    var known = Enumerable.Range(0, AutoTiles.Count);
                    if (often.Any(n => n > 0)) known = known.Where(t => often[t] > 0); // finding out what a tile draws takes time, and the others are of no use here
                    foreach (int t in used.Concat(known))
                    {
                        if (t < 0 || t >= AutoTiles.Count || pink != null && pink[t]) continue;
                        var f = auto.Of(t);
                        if (f == null || f.Raised && HasLayer(1) && !currentRoom.TopIsPicture && AutoTrees.Picked(currentArea, currentRoom, 2, t) != null || !shown.Add(f)) continue; // a trunk on a cliff would draw trees
                        int show = f.Raised || AutoTiles.IsMass(f) ? t : f.Fill;
                        if (show < 0 || show >= AutoTiles.Count || pink != null && pink[show]) continue;
                        found.Add(new KeyValuePair<AutoTiles.Family, int>(f, show));
                    }
                    var here = new HashSet<int>(used);
                    Func<KeyValuePair<AutoTiles.Family, int>, bool> special = v => v.Key.Raised || AutoTiles.IsMass(v.Key) || v.Key.Name != "Path" && v.Key.Name != "Floor";
                    int paths = 0;
                    var looks = new List<KeyValuePair<string, Bitmap>>();
                    var listed = new HashSet<int>();
                    foreach (var v in found.OrderBy(v => here.Contains(v.Value) ? 0 : special(v) ? 1 : 2).ThenByDescending(v => often[v.Value]))
                    {
                        if (!here.Contains(v.Value) && !special(v) && (often[v.Value] < 8 || ++paths > 8)) continue; // a path that the game hardly lays is a find of no use
                        // Many tiles draw the same, or so nearly that no one could tell them apart in a list, and one of those is enough to pick from.
                        if (!listed.Add(v.Value)) continue;
                        string name = NameOf(auto, v.Key);
                        // One area can have many paths. Their colors tell them apart in words, as the pictures do.
                        if (name == "Path" || name == "Floor") name += ", " + AutoGuess.For(currentArea, currentRoom).ColorName(v.Value).ToLower();
                        var sample = Sample(auto, auto.Of(v.Value) ?? v.Key, pictures[1]);
                        if (looks.Any(o => o.Key == name && Alike(o.Value, sample))) { sample.Dispose(); continue; }
                        looks.Add(new KeyValuePair<string, Bitmap>(name, sample));
                        int tile = v.Value;
                        string entry = Numbered(name);
                        landKinds.DropDownItems.Add(new ToolStripMenuItem(entry, sample, (s, e) => { if (shapes) SetLand(false); Listed(entry, 2, tile); PickGround(tile); }) { ImageScaling = ToolStripItemImageScaling.None });
                    }
                    if (HasLayer(1) && !currentRoom.TopIsPicture)
                    {
                        var kinds = AutoTrees.All(currentArea, currentRoom).Where(t => t.Any).ToList();
                        foreach (var trees in kinds)
                        {
                            int tile = trees.Tile;
                            string name = NameOf(trees);
                            landKinds.DropDownItems.Add(new ToolStripMenuItem(name, look(1, tile), (s, e) => { if (shapes) SetLand(false); PickTop(tile); }) { ImageScaling = ToolStripItemImageScaling.None });
                        }
                    }
                    ListGuesses(heading, pictures, here, shapes);
                }
                finally { Cursor = was; }
            }
            if (shapes && landKinds.DropDownItems.Count == first) landKinds.DropDownItems.RemoveAt(first - 1); // nothing under the second heading
            foreach (var p in pictures) p.Dispose();
        }

        const int MostGuesses = 14;
        string listedName; // the name under which the picked tile stands in the Draw list, if it was picked there
        int listedLayer, listedTile;
        long listedRoom;

        void Listed(string name, int layer, int tile)
        {
            listedName = name;
            listedLayer = layer;
            listedTile = tile;
            listedRoom = AutoTiles.Key(currentArea, currentRoom);
        }

        /// <summary>A name for the Draw list that no other entry has: the second "Path, tan" is "Path, tan 2".</summary>
        string Numbered(string name)
        {
            int n = 1;
            string free = name;
            while (landKinds.DropDownItems.Cast<ToolStripItem>().Any(i => i.Text == free)) free = name + " " + ++n;
            return free;
        }

        /// <summary>
        /// The rest of what the Auto brush can draw here: every other thing that the rooms of the game show often enough to draw shapes of it,
        /// by best guess. What this room uses comes first.
        /// </summary>
        void ListGuesses(Action<string> heading, Bitmap[] pictures, HashSet<int> here, bool shapes)
        {
            var guess = AutoGuess.For(currentArea, currentRoom);
            var auto = AutoTiles.For(currentArea, currentRoom);
            bool top = HasLayer(1) && !currentRoom.TopIsPicture;
            var above = new HashSet<int>();
            if (top) for (int i = 0; i < currentRoom.roomSize.X * currentRoom.roomSize.Y; i++) above.Add(currentRoom.GetTileData(1, i * 2));
            var things = top ? AutoThings.For(currentArea, currentRoom) : null;
            var pieces = currentRoom.GroundIsPicture ? null : AutoPieces.For(currentArea, currentRoom);
            int count = 0;
            foreach (var t in guess.All().OrderBy(t => (t.Layer == 1 ? above : here).Contains(t.Tile) ? 0 : 1).ThenByDescending(t => t.Uses))
            {
                // A tile that another way of drawing takes first would not draw this.
                bool away;
                if (t.Layer == 1 && !top || t.Layer == 2 && (t.Tile == auto.Plain || auto.Of(t.Tile) != null)) continue;
                if (top && AutoTrees.Picked(currentArea, currentRoom, t.Layer, t.Tile) != null || things != null && things.Of(t.Layer, t.Tile) != null || pieces != null && pieces.Of(t.Layer, t.Tile, out away) != null) continue;
                if (count++ == 0) heading("Best guess: more of what the game's rooms show");
                if (count > MostGuesses) break;
                var thing = t;
                string listed = Numbered(thing.Name);
                landKinds.DropDownItems.Add(new ToolStripMenuItem(listed, Sample(guess, thing, pictures), (s, e) =>
                {
                    if (shapes) SetLand(false);
                    Listed(listed, thing.Layer, thing.Tile);
                    if (thing.Layer == 1) PickTop(thing.Tile); else PickGround(thing.Tile);
                }) { ImageScaling = ToolStripItemImageScaling.None });
            }
        }

        /// <summary>A small patch of what a best guess draws, on plain ground.</summary>
        Bitmap Sample(AutoGuess guess, AutoGuess.Thing thing, Bitmap[] pictures)
        {
            int inside = Math.Max(4, Math.Max(thing.LeastW, thing.LeastH)), w = inside + 2;
            int[] up = new int[w * w], down = Enumerable.Repeat(AutoTiles.For(currentArea, currentRoom).Plain, w * w).ToArray();
            var places = new HashSet<int>(Enumerable.Range(0, w * w).Where(i => i % w >= 1 && i % w <= inside && i / w >= 1 && i / w <= inside));
            guess.Draw(thing, up, down, w, places, false, out up, out down);
            var image = new Bitmap(SampleSize, SampleSize);
            using (var patch = new Bitmap(w * 16, w * 16))
            {
                using (var g = Graphics.FromImage(patch))
                    for (int i = 0; i < w * w; i++)
                    {
                        var at = new Rectangle(i % w * 16, i / w * 16, 16, 16);
                        if (down[i] >= 0) g.DrawImage(pictures[1], at, new Rectangle(down[i] % 16 * 16, down[i] / 16 * 16, 16, 16), GraphicsUnit.Pixel);
                        if (up[i] > 0) g.DrawImage(pictures[0], at, new Rectangle(up[i] % 16 * 16, up[i] / 16 * 16, 16, 16), GraphicsUnit.Pixel);
                    }
                using (var g = Graphics.FromImage(image))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    g.DrawImage(patch, new Rectangle(0, 0, SampleSize, SampleSize), new Rectangle(0, 0, patch.Width, patch.Height), GraphicsUnit.Pixel);
                }
            }
            return image;
        }

        /// <summary>Picks the tile that shows a kind of land, as a click in the tile list would.</summary>
        internal void PickLand(AutoLand.Kind kind)
        {
            if (!HasLayer(kind.Layer)) return;
            tileTabControl.SelectedIndex = kind.Layer == 1 ? 0 : 1;
            selectedLayer = kind.Layer;
            selectedTileData = kind.Tile;
            (kind.Layer == 1 ? topTileGridBox : bottomTileGridBox).SelectedIndex = kind.Tile;
            TellAuto();
        }

        static readonly Dictionary<long, int[]> usedInGame = new Dictionary<long, int[]>();

        /// <summary>How often the game's own rooms of this area lay each bottom tile.</summary>
        int[] UsedInGame()
        {
            long key = AutoTiles.Key(currentArea, currentRoom);
            int[] counts;
            if (usedInGame.TryGetValue(key, out counts)) return counts;
            counts = new int[AutoTiles.Count];
            foreach (var room in MapManager.Instance.MapAreas.Where(a => a.Index == currentArea).SelectMany(a => a.Rooms))
            {
                try
                {
                    if (!room.Loaded) room.LoadRoom(currentArea);
                    if (!room.Bg2Exists || room.GroundIsPicture || AutoTiles.Key(currentArea, room) != key) continue;
                    int w;
                    var down = room.OriginalGround(currentArea, out w);
                    if (down != null) foreach (int t in down) if (t >= 0 && t < counts.Length) counts[t]++;
                }
                catch (Exception) { }
            }
            return usedInGame[key] = counts;
        }

        /// <summary>Picks a top tile, as a click in the tile list would.</summary>
        internal void PickTop(int tile)
        {
            tileTabControl.SelectedIndex = 0;
            selectedLayer = 1;
            selectedTileData = tile;
            topTileGridBox.SelectedIndex = tile;
            TellAuto();
        }

        /// <summary>Picks a bottom tile, as a click in the tile list would.</summary>
        internal void PickGround(int tile)
        {
            tileTabControl.SelectedIndex = 1;
            selectedLayer = 2;
            selectedTileData = tile;
            bottomTileGridBox.SelectedIndex = tile;
            TellAuto();
        }

        /// <summary>Starts a stroke that shapes land. False if the picked tile is no land.</summary>
        bool StartLand(Point tile)
        {
            AutoLand l;
            if (!PickedLand(out l, out landKind)) return false;
            autoLand = l;
            autoTiles = AutoTiles.For(currentArea, currentRoom);
            autoRemove = false;
            autoFromTop = before[0];
            autoFrom = before[1];
            autoStart = tile.Y * currentRoom.roomSize.X + tile.X;
            autoPlaces.Clear();
            if (!bucketButton.Checked) { AutoLine(tile, tile); return true; }
            // The bucket fills the land under the click: all of that kind that touches, or all of it in the room.
            int w = currentRoom.roomSize.X, h = currentRoom.roomSize.Y;
            var labels = l.Labels(HasLayer(1) && !currentRoom.TopIsPicture ? autoFromTop : null, autoFrom);
            var found = new List<Point>();
            if (FillsEverywhere) found.AddRange(Enumerable.Range(0, w * h).Where(i => labels[i] == labels[autoStart]).Select(i => new Point(i % w, i / w)));
            else
            {
                var seen = new HashSet<int> { autoStart };
                var next = new Queue<int>();
                next.Enqueue(autoStart);
                while (next.Count > 0)
                {
                    int i = next.Dequeue();
                    found.Add(new Point(i % w, i / w));
                    foreach (int o in new[] { i % w > 0 ? i - 1 : -1, i % w < w - 1 ? i + 1 : -1, i - w, i + w })
                        if (o >= 0 && o < w * h && labels[o] == labels[autoStart] && seen.Add(o)) next.Enqueue(o);
                }
            }
            int filled = AutoDraw(found);
            EndStroke();
            statusText.Text = filled == 0 ? "That is " + landKind.Name.ToLower() + " already." : landKind.Name + ": filled. " + filled + (filled == 1 ? " tile" : " tiles") + " changed. Ctrl + Z takes it back.";
            return true;
        }

        /// <summary>The whole stroke again from the room as it was when it began.</summary>
        int DrawLand()
        {
            int[] up, down;
            bool top = HasLayer(1) && !currentRoom.TopIsPicture;
            autoLand.Draw(landKind, top ? autoFromTop : null, autoFrom, currentRoom.roomSize.X, autoPlaces, bucketButton.Checked ? Math.Max(landAround, 3) : landAround, out up, out down);
            var cells = new List<Stroke.Cell>();
            for (int i = 0; i < down.Length; i++)
            {
                if (up != null && up[i] != currentRoom.GetTileData(1, i * 2)) cells.Add(new Stroke.Cell { Layer = 1, At = i, New = up[i] });
                if (down[i] != currentRoom.GetTileData(2, i * 2)) cells.Add(new Stroke.Cell { Layer = 2, At = i, New = down[i] });
            }
            return Change(cells);
        }

        /// <summary>The ring around the brush: as far as tiles may change.</summary>
        void DrawLandRing(Graphics g)
        {
            int at = mapGridBox.HoverIndex;
            if (currentRoom == null || ShowsOriginal || at < 0 || autoButton == null || !autoButton.Checked || pasting || Linking) return;
            int around = LandShapes ? landAround : EdgeRingFits && !ThinPicked ? edgeAround : 0;
            if (around == 0) return;
            var b = BrushAt(new Point(at % currentRoom.roomSize.X, at / currentRoom.roomSize.X));
            b.Inflate(around, around);
            using (var dark = new Pen(Color.Black) { DashStyle = DashStyle.Dash })
            using (var light = new Pen(Color.White) { DashStyle = DashStyle.Dash, DashOffset = 3 })
            {
                g.DrawRectangle(dark, b.X * 16, b.Y * 16, b.Width * 16 - 1, b.Height * 16 - 1);
                g.DrawRectangle(light, b.X * 16, b.Y * 16, b.Width * 16 - 1, b.Height * 16 - 1);
            }
        }
    }
}
