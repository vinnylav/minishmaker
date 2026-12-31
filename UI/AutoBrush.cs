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
        int[] autoFromTop;   // the top layer when the stroke began
        int autoStart;
        bool autoRemove;
        bool bucketAuto; // the paint bucket has its own switch for automatic edges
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
            if (!AutoOn || currentRoom == null || selectedLayer != 2 || selectedTileData < 0 || !HasLayer(2)) return false;
            var was = Cursor;
            Cursor = Cursors.WaitCursor; // the first time in an area, it reads all of its rooms
            try
            {
                auto = AutoTiles.For(currentArea, currentRoom);
                family = auto.Of(selectedTileData);
                if (family != null && family.Raised) family.Tall = wallHeight > 0 ? wallHeight : family.UsualTall;
            }
            finally { Cursor = was; }
            return family != null || selectedTileData == auto.Plain;
        }

        /// <summary>True if the picked tile is part of a tree, so that drawing with it plants trees.</summary>
        bool PickedTrees(out AutoTrees trees)
        {
            trees = null;
            if (!AutoOn || currentRoom == null || selectedTileData <= 0 || selectedLayer != 1 && selectedLayer != 2 || !HasLayer(1) || !HasLayer(2) || currentRoom.TopIsPicture) return false;
            var was = Cursor;
            Cursor = Cursors.WaitCursor; // the first time in an area, it reads the trees of its rooms
            try { trees = AutoTrees.For(currentArea, currentRoom); }
            finally { Cursor = was; }
            return trees.IsTree(selectedLayer, selectedTileData);
        }

        /// <summary>High ground needs room for its rim and its wall.</summary>
        int SmallestAutoBrush
        {
            get
            {
                if (autoButton == null || !autoButton.Checked) return 1;
                AutoTiles auto;
                AutoTiles.Family family;
                if (!PickedFamily(out auto, out family) || family == null || !family.Raised) return 1;
                return BrushSizes.First(n => n >= Math.Min(family.Tall + 2, BrushSizes.Last()));
            }
        }

        void TellAuto()
        {
            SyncTools(); // the smallest brush depends on the tile
            bool bucket = bucketButton.Checked;
            if (!AutoOn) { statusText.Text = bucket ? "Click to fill touching tiles that match. Shift + click replaces that tile in the whole room." : "Drawing is on."; return; }
            AutoTiles auto;
            AutoTiles.Family family;
            AutoTrees trees;
            if (PickedTrees(out trees)) statusText.Text = bucket ? "Trees: click to plant them on all touching ground of that kind. Turn \"Auto edges\" off above to fill with the tile as it is."
                : "Trees: a click plants one, and drawing grows a forest in rows. They only go where the ground is free. Shift takes trees away.";
            else if (currentRoom == null || selectedTileData < 0) statusText.Text = "Pick a path, water or cliff tile, then draw. Its edges follow.";
            else if (PickedFamily(out auto, out family)) statusText.Text = family == null ? "Plain ground: it clears paths and water away, and their edges follow."
                : bucket ? family.Name + ": click to fill, and the edges follow. Turn \"Auto edges\" off above to fill with the tile as it is."
                : family.Name + ": draw, and the edges follow. Shift takes it away." + (family.Raised ? " A hill is at least " + SmallestAutoBrush + " by " + SmallestAutoBrush + " tiles." : "");
            else statusText.Text = selectedLayer == 1 ? "Top tiles have no automatic edges, so this draws the tile as it is." : "No edges are known for this tile, so it is drawn as it is.";
            mapGridBox.Invalidate();
        }

        /// <summary>Starts a stroke with automatic edges. False if this tile is drawn as it is.</summary>
        bool StartAuto(Point tile)
        {
            autoTiles = null;
            autoTrees = null;
            AutoTiles auto;
            AutoTrees trees;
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
            if (climbButton.Checked || !PickedFamily(out auto, out autoFamily)) return false;
            autoTiles = auto;
            autoRemove = (ModifierKeys & Keys.Shift) != 0 && !bucketButton.Checked;
            autoFrom = before[1];
            autoStart = tile.Y * currentRoom.roomSize.X + tile.X;
            autoPlaces.Clear();
            if (!bucketButton.Checked) { AutoLine(tile, tile); return true; }
            int count = AutoDraw(Matching(tile, FillsEverywhere));
            EndStroke();
            statusText.Text = count == 0 ? "That is already filled." : "Filled, with edges. " + count + (count == 1 ? " tile" : " tiles") + " changed. Ctrl + Z takes it back.";
            return true;
        }

        void AutoLine(Point from, Point to) { AutoDraw(LineOf(from, to)); }

        /// <summary>Works out the whole stroke again from the ground that it began on, so that the order of drawing does not matter.</summary>
        int AutoDraw(IEnumerable<Point> tiles)
        {
            int w = currentRoom.roomSize.X, had = autoPlaces.Count;
            foreach (var t in tiles) autoPlaces.Add(t.Y * w + t.X);
            if (autoPlaces.Count == had) return 0;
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
            int[] now;
            if (autoFamily == null)
            {
                now = (int[])autoTiles.Clear(autoFrom, w, autoPlaces).Clone();
                foreach (int i in autoPlaces) now[i] = selectedTileData;
            }
            else
            {
                now = autoFrom;
                if (!autoFamily.Raised && !autoRemove) now = autoTiles.Clear(now, w, autoPlaces.Where(i => autoTiles.Of(now[i]) != autoFamily).ToList());
                now = autoTiles.Draw(autoFamily, now, w, autoPlaces, autoRemove, autoStart);
            }
            return Change(Enumerable.Range(0, now.Length).Where(i => now[i] != currentRoom.GetTileData(2, i * 2)).Select(i => new Stroke.Cell { Layer = 2, At = i, New = now[i] }).ToList());
        }
    }
}
