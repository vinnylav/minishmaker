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
    /// "Land" in Auto edges: what is drawn is a kind of land, a floor or the walls, and the tiles follow (see AutoLand).
    /// Around the brush lies a ring: tiles in it may change to meet what was drawn, and nothing further out does.
    /// </summary>
    public partial class MainWindow
    {
        static readonly int[] LandRings = { 0, 1, 2, 3, 4, 6 };
        bool land;               // the Land switch
        int landAround = 3;      // how many tiles around the brush may change
        int edgeAround = 1;      // the same for a path, water or other ground with edges: 1 puts its edge around the brush, 0 keeps it under the brush
        readonly HashSet<int> insideCells = new HashSet<int>(); // what a stroke went over, while its edge is kept under the brush
        ToolStripButton landOption;
        ToolStripDropDownButton landKinds;
        ToolStripLabel landRingLabel;
        readonly List<ToolStripButton> landRings = new List<ToolStripButton>();
        AutoLand autoLand;       // set while a stroke shapes land
        AutoLand.Kind landKind;

        /// <summary>True if strokes shape land now: the switch is on, with the Auto edges tool or a bucket that fills with edges.</summary>
        bool LandOn { get { return land && AutoOn; } }

        void SetUpLandOptions(Func<string, string, Action, ToolStripButton> option)
        {
            land = Theme.Setting("land") == "1";
            int ring;
            if (int.TryParse(Theme.Setting("landring"), out ring) && LandRings.Contains(ring)) landAround = ring;
            if (Theme.Setting("edgering") == "0") edgeAround = 0;
            landOption = option("Land", "On: you draw the lay of the land, a floor or the walls, and the tiles follow: edges, corners and what lies behind them.\nPick a floor or wall tile, or choose one under \"Draw\". Off: the picked tile draws its own edges, as before.\nOut of doors the land is ground, paths, water, high ground and trees: \"Draw\" lists all that the area has, and each draws with its own edges.", null);
            landOption.Click += (s, e) => { land = !land; Theme.Keep("land", land ? "1" : "0"); TellAuto(); };
            landKinds = new ToolStripDropDownButton("Draw") { DisplayStyle = ToolStripItemDisplayStyle.Text, ToolTipText = "What Auto edges can draw here, each with a picture: the paths, water, high ground and trees of this area, or in a cave or room with Land on its floors and walls.\nPicking one picks a tile of it." };
            landKinds.DropDownOpening += (s, e) => ListLandKinds();
            optionBar.Items.Add(landKinds);
            optionBar.Items.Add(landRingLabel = new ToolStripLabel("Change around:") { Margin = new Padding(10, 1, 0, 2), ToolTipText = "How many tiles around the brush may change to meet what you draw. Nothing further out changes." });
            foreach (int n in LandRings)
            {
                int tiles = n;
                var b = option(n.ToString(), n == 0 ? "Only the tiles under the brush change: the edge of what you draw lies under the brush.\nWhat a stroke cuts through, such as water under a path, still gets its own edge where it was cut."
                    : "Tiles up to " + n + " away from the brush may change to meet what you draw. The outer box shows how far that is.", null);
                b.Click += (s, e) =>
                {
                    if (LandShapes) { landAround = tiles; Theme.Keep("landring", tiles.ToString()); }
                    else { edgeAround = tiles; Theme.Keep("edgering", tiles.ToString()); }
                    TellAuto();
                };
                landRings.Add(b);
            }
        }

        void ShowLandOptions(ToolStripButton tool)
        {
            bool can = tool == autoButton || tool == bucketButton && bucketAuto;
            landOption.Visible = can;
            landOption.Checked = land;
            AutoLand l = null;
            AutoLand.Kind kind = null;
            bool shapes = can && PickedLand(out l, out kind);
            bool edges = !shapes && tool == autoButton && EdgeRingFits;
            landKinds.Visible = tool == autoButton || shapes;
            landKinds.Text = shapes ? "Draw: " + kind.Name : can && LandOutdoors && PickedName() != null ? "Draw: " + PickedName() : "Draw";
            landRingLabel.Visible = shapes || edges;
            // A path or water has an edge one tile wide, so its ring is 0 or 1. Land can change further out.
            foreach (var b in landRings)
            {
                int n = LandRings[landRings.IndexOf(b)];
                b.Visible = shapes || edges && n <= 1;
                b.Checked = n == (shapes ? landAround : edgeAround);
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

        /// <summary>True if Land is on here but can do nothing with the picked tile. Then the words say so, and the tile draws as it would with Land off.</summary>
        bool LandIdle(out string why)
        {
            why = null;
            AutoLand l;
            AutoLand.Kind kind;
            if (!LandOn || currentRoom == null || PickedLand(out l, out kind)) return false;
            if (l != null && l.Outdoors)
            {
                // Out of doors the land is what the other tools of Auto edges draw, so a tile of those is land.
                if (PickedAnything()) return false;
                why = "Land: this tile is no ground, path, water, high ground or tree, so it is drawn as it is. Choose what to draw under \"Draw\" above.";
                return true;
            }
            why = l == null || !l.Works ? "Land: the rooms of the game show no walls and floors to learn from here, so this tile draws as it does with Land off."
                : "Land: this tile is not a floor or a wall. Pick one, or choose under \"Draw\" above.";
            return true;
        }

        /// <summary>True with Land on in an area out of doors, where the land is ground, paths, water, high ground and trees.</summary>
        bool LandOutdoors
        {
            get
            {
                if (!LandOn || currentRoom == null || !HasLayer(2)) return false;
                var l = AutoLand.For(currentArea, currentRoom);
                return l.Outdoors;
            }
        }

        /// <summary>What the picked tile draws out of doors, by name. Null if it draws nothing of its own.</summary>
        string PickedName()
        {
            AutoTiles auto;
            AutoTiles.Family family;
            AutoTrees trees;
            if (PickedTrees(out trees)) return "Trees";
            if (!PickedFamily(out auto, out family)) return null;
            return family == null ? (pickedSky ? "Open sky" : "Plain ground") : NameOf(auto, family);
        }

        static string NameOf(AutoTiles auto, AutoTiles.Family f) { return f.Raised ? (auto.Floats ? "Clouds" : "High ground") : AutoTiles.IsMass(f) ? "Wall" : f.Name; }

        void ListLandKinds()
        {
            foreach (ToolStripItem old in landKinds.DropDownItems.Cast<ToolStripItem>().ToList()) { if (old.Image != null) old.Image.Dispose(); old.Dispose(); }
            landKinds.DropDownItems.Clear();
            if (currentRoom == null || !HasLayer(2)) return;
            var pictures = currentRoom.DrawTilesetImages(16, currentArea);
            Func<int, int, Bitmap> look = (layer, tile) =>
            {
                var image = new Bitmap(32, 32);
                using (var g = Graphics.FromImage(image))
                {
                    g.InterpolationMode = InterpolationMode.NearestNeighbor;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    g.DrawImage(pictures[layer == 1 ? 0 : 1], new Rectangle(0, 0, 32, 32), new Rectangle(tile % 16 * 16, tile / 16 * 16, 16, 16), GraphicsUnit.Pixel);
                }
                return image;
            };
            var l = LandOn ? AutoLand.For(currentArea, currentRoom) : null;
            if (l == null || !l.Works)
            {
                // What the tiles of this room draw by themselves: each path, water and high ground once, under its commonest tile here.
                if (l != null && !l.Outdoors) landKinds.DropDownItems.Add(new ToolStripMenuItem("No walls and floors to learn from here. The tiles of this room draw:") { Enabled = false });
                var was = Cursor;
                Cursor = Cursors.WaitCursor;
                try
                {
                    var auto = AutoTiles.For(currentArea, currentRoom);
                    int count = currentRoom.roomSize.X * currentRoom.roomSize.Y;
                    var used = Enumerable.Range(0, count).Select(i => currentRoom.GetTileData(2, i * 2)).GroupBy(t => t).OrderByDescending(g => g.Count()).Select(g => g.Key).ToList();
                    var shown = new HashSet<AutoTiles.Family>();
                    Action<string, int> add = (name, tile) =>
                        landKinds.DropDownItems.Add(new ToolStripMenuItem(name, look(2, tile), (s, e) => PickGround(tile)) { ImageScaling = ToolStripItemImageScaling.None });
                    if (auto.Of(auto.Plain) == null) add("Plain ground", auto.Plain);
                    // First what this room uses, then all else that the area has, so that an empty room can be begun from the list:
                    // high ground and water before the paths, and of those the ones that the game's rooms use most.
                    var pink = PinkTiles.For(currentArea, currentRoom, 2);
                    var often = UsedInGame();
                    var found = new List<KeyValuePair<AutoTiles.Family, int>>();
                    foreach (int t in used.Concat(Enumerable.Range(0, AutoTiles.Count)))
                    {
                        if (t < 0 || t >= AutoTiles.Count || pink != null && pink[t]) continue;
                        var f = auto.Of(t);
                        if (f == null || !shown.Add(f)) continue;
                        int show = f.Raised || AutoTiles.IsMass(f) ? t : f.Fill;
                        if (show < 0 || show >= AutoTiles.Count || pink != null && pink[show]) continue;
                        found.Add(new KeyValuePair<AutoTiles.Family, int>(f, show));
                    }
                    var here = new HashSet<int>(used);
                    Func<KeyValuePair<AutoTiles.Family, int>, bool> special = v => v.Key.Raised || AutoTiles.IsMass(v.Key) || v.Key.Name != "Path" && v.Key.Name != "Floor";
                    int paths = 0;
                    foreach (var v in found.OrderBy(v => here.Contains(v.Value) ? 0 : special(v) ? 1 : 2).ThenByDescending(v => often[v.Value]))
                    {
                        if (!here.Contains(v.Value) && !special(v) && (often[v.Value] < 8 || ++paths > 8)) continue; // a path that the game hardly lays is a find of no use
                        add(NameOf(auto, v.Key), v.Value);
                    }
                    if (HasLayer(1) && !currentRoom.TopIsPicture)
                    {
                        var kinds = AutoTrees.All(currentArea, currentRoom).Where(t => t.Any).ToList();
                        foreach (var trees in kinds)
                        {
                            int tile = trees.Tile;
                            string name = kinds.Count == 1 ? "Trees" : trees.Kind == 0 ? "Trees: pines" : "Trees: round leafy";
                            landKinds.DropDownItems.Add(new ToolStripMenuItem(name, look(1, tile), (s, e) => PickTop(tile)) { ImageScaling = ToolStripItemImageScaling.None });
                        }
                    }
                }
                finally { Cursor = was; }
                foreach (var p in pictures) p.Dispose();
                return;
            }
            foreach (var k in l.Kinds)
            {
                var kind = k;
                landKinds.DropDownItems.Add(new ToolStripMenuItem(kind.Name, look(kind.Layer, kind.Tile), (s, e) => PickLand(kind)) { ImageScaling = ToolStripItemImageScaling.None });
            }
            foreach (var p in pictures) p.Dispose();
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
