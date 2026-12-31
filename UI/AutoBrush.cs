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
        int autoStart;
        bool autoRemove;

        void SetUpAutoTiles()
        {
            autoButton = new ToolStripButton("Auto edges")
            {
                CheckOnClick = true, DisplayStyle = ToolStripItemDisplayStyle.Text,
                ToolTipText = "Pick a path, water or cliff tile and draw: the edges and corners follow by themselves.\nA cliff tile draws high ground, with a wall along the bottom. Plain ground clears paths and water away.\nHold Shift to take away what the picked tile draws. Turn it off to change single tiles."
            };
            autoButton.CheckedChanged += (s, e) =>
            {
                if (autoButton.Checked) placeButton.Checked = selectButton.Checked = climbButton.Checked = false;
                TellAuto();
                mapGridBox.Invalidate();
            };
            foreach (var other in new[] { placeButton, selectButton, climbButton })
            {
                var button = other;
                button.CheckedChanged += (s, e) => { if (button.Checked) autoButton.Checked = false; };
            }
            foreach (var box in new[] { topTileGridBox, bottomTileGridBox, mapGridBox })
                box.MouseUp += (s, e) => { if (autoButton.Checked && (s != mapGridBox || e.Button == MouseButtons.Right)) TellAuto(); };
            toolStrip.Items.Insert(toolStrip.Items.IndexOf(bucketButton), autoButton);
        }

        /// <summary>What the picked tile draws. False if it has no edges of its own.</summary>
        bool PickedFamily(out AutoTiles auto, out AutoTiles.Family family)
        {
            auto = null;
            family = null;
            if (!autoButton.Checked || currentRoom == null || selectedLayer != 2 || selectedTileData < 0 || !HasLayer(2)) return false;
            var was = Cursor;
            Cursor = Cursors.WaitCursor; // the first time in an area, it reads all of its rooms
            try
            {
                auto = AutoTiles.For(currentArea, currentRoom);
                family = auto.Of(selectedTileData);
            }
            finally { Cursor = was; }
            return family != null || selectedTileData == auto.Plain;
        }

        /// <summary>High ground needs room for its rim and a wall two tiles tall.</summary>
        int SmallestAutoBrush
        {
            get
            {
                if (autoButton == null || !autoButton.Checked || bucketButton.Checked) return 1;
                AutoTiles auto;
                AutoTiles.Family family;
                return PickedFamily(out auto, out family) && family != null && family.Raised ? 4 : 1;
            }
        }

        void TellAuto()
        {
            SyncTools(); // the smallest brush depends on the tile
            if (!autoButton.Checked) { statusText.Text = "Drawing is on."; return; }
            AutoTiles auto;
            AutoTiles.Family family;
            if (currentRoom == null || selectedTileData < 0) statusText.Text = "Pick a path, water or cliff tile, then draw. Its edges follow.";
            else if (PickedFamily(out auto, out family)) statusText.Text = family == null ? "Plain ground: it clears paths and water away, and their edges follow." : family.Name + ": draw, and the edges follow. Shift takes it away." + (family.Raised ? " A hill is at least 4 by 4 tiles." : "");
            else statusText.Text = selectedLayer == 1 ? "Top tiles have no automatic edges, so this draws the tile as it is." : "No edges are known for this tile, so it is drawn as it is.";
            mapGridBox.Invalidate();
        }

        /// <summary>Starts a stroke with automatic edges. False if this tile is drawn as it is.</summary>
        bool StartAuto(Point tile)
        {
            autoTiles = null;
            AutoTiles auto;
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
