using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Windows.Forms;
using MinishMaker.Core;

namespace MinishMaker.UI
{
    /// <summary>Selecting a part of the drawing map, and copy, cut, paste and delete.</summary>
    public partial class MainWindow
    {
        /// <summary>A copied piece of a room. A layer that was hidden or missing is null, and pasting leaves it alone.</summary>
        class Piece
        {
            public int W, H, Area;
            public int[][] Tiles = new int[2][];
        }

        ToolStripButton selectButton;
        Rectangle selection; // in tiles; empty when nothing is selected
        Room selectionRoom;
        Point selectFrom;
        bool selecting;
        Piece copied;
        bool pasting;
        Bitmap pastePicture;
        Room pastePictureRoom;

        bool HasSelection { get { return currentRoom != null && selectionRoom == currentRoom && selection.Width > 0; } }

        void SetUpCopyPaste()
        {
            selectButton = new ToolStripButton("Select")
            {
                CheckOnClick = true, DisplayStyle = ToolStripItemDisplayStyle.Text,
                ToolTipText = "Drag a box on the map. Then copy (Ctrl + C), cut (Ctrl + X), or delete (Del).\nCtrl + A selects the whole room, and Esc clears the selection."
            };
            selectButton.CheckedChanged += (s, e) =>
            {
                if (selectButton.Checked)
                {
                    placeButton.Checked = bucketButton.Checked = false;
                    StopPasting();
                    statusText.Text = "Drag a box on the map to select tiles.";
                }
                else
                {
                    selecting = false;
                    selection = Rectangle.Empty;
                    statusText.Text = "Drawing is on.";
                }
                mapGridBox.Invalidate();
            };
            placeButton.CheckedChanged += (s, e) => { if (placeButton.Checked) { selectButton.Checked = false; StopPasting(); } };
            bucketButton.CheckedChanged += (s, e) => { if (bucketButton.Checked) { selectButton.Checked = false; StopPasting(); } };
            toolStrip.Items.Insert(toolStrip.Items.IndexOf(undoButton), selectButton);

            Action<string, string, Action> item = (text, keys, act) =>
                editToolStripMenuItem.DropDownItems.Add(new ToolStripMenuItem(text, null, (s, e) => act()) { ShortcutKeyDisplayString = keys });
            editToolStripMenuItem.DropDownItems.Add(new ToolStripSeparator());
            item("Undo drawing", "Ctrl+Z", () => StepDrawing(false));
            item("Redo drawing", "Ctrl+Y", () => StepDrawing(true));
            item("Cut", "Ctrl+X", CutSelection);
            item("Copy", "Ctrl+C", () => CopySelection());
            item("Paste", "Ctrl+V", StartPasting);
            item("Delete selection", "Del", DeleteSelection);
            item("Select whole room", "Ctrl+A", SelectAll);

            mapGridBox.MouseUp += (s, e) => { if (selecting) { selecting = false; TellSelection(); } };
            mapGridBox.Paint += (s, e) => DrawSelection(e.Graphics);
        }

        bool CopyPasteKey(Keys keys)
        {
            switch (keys)
            {
                case Keys.Control | Keys.C: CopySelection(); return true;
                case Keys.Control | Keys.X: CutSelection(); return true;
                case Keys.Control | Keys.V: StartPasting(); return true;
                case Keys.Control | Keys.A: SelectAll(); return true;
                case Keys.Delete:
                    if (!HasSelection) return false;
                    DeleteSelection();
                    return true;
                case Keys.Escape:
                    if (Linking) return false;
                    if (pasting) { StopPasting(); statusText.Text = "Stopped pasting."; return true; }
                    if (!HasSelection) return false;
                    selection = Rectangle.Empty;
                    statusText.Text = "Nothing is selected.";
                    mapGridBox.Invalidate();
                    return true;
            }
            return false;
        }

        void TellSelection()
        {
            if (HasSelection) statusText.Text = "Selected " + selection.Width + " by " + selection.Height + " tiles. Ctrl + C copies, Ctrl + X cuts, Del deletes.";
        }

        /// <summary>True if this press of the mouse selects or pastes, so that it must not draw or pick a tile.</summary>
        bool SelectClick(MouseButtons button)
        {
            int at = mapGridBox.HoverIndex;
            if (at < 0) return false;
            var tile = new Point(at % currentRoom.roomSize.X, at / currentRoom.roomSize.X);
            if (pasting)
            {
                if (button == MouseButtons.Left) PasteAt(PasteCorner(tile));
                else { StopPasting(); statusText.Text = "Stopped pasting."; }
                return true;
            }
            if (!selectButton.Checked || button != MouseButtons.Left) return false;
            selecting = true;
            selectionRoom = currentRoom;
            selectFrom = tile;
            selection = new Rectangle(tile, new Size(1, 1));
            mapGridBox.SelectedIndex = -1;
            return true;
        }

        /// <summary>True while the mouse draws a selection box or holds a piece to paste.</summary>
        bool SelectDrag(Point tile)
        {
            if (selecting)
            {
                selection = Rectangle.FromLTRB(Math.Min(tile.X, selectFrom.X), Math.Min(tile.Y, selectFrom.Y), Math.Max(tile.X, selectFrom.X) + 1, Math.Max(tile.Y, selectFrom.Y) + 1);
                mapGridBox.Invalidate();
            }
            return selecting || pasting || selectButton.Checked;
        }

        void SelectAll()
        {
            if (currentRoom == null) return;
            selectButton.Checked = true;
            selectionRoom = currentRoom;
            selection = new Rectangle(0, 0, currentRoom.roomSize.X, currentRoom.roomSize.Y);
            mapGridBox.Invalidate();
            TellSelection();
        }

        /// <summary>The layers that show on the map and exist in this room.</summary>
        IEnumerable<int> ShownLayers()
        {
            return new[] { 1, 2 }.Where(l => HasLayer(l) && (viewLayer == ViewLayer.Both || viewLayer == (l == 1 ? ViewLayer.Top : ViewLayer.Bottom)));
        }

        static IEnumerable<Point> PointsOf(Rectangle r)
        {
            for (int y = r.Top; y < r.Bottom; y++)
                for (int x = r.Left; x < r.Right; x++) yield return new Point(x, y);
        }

        bool NeedSelection()
        {
            if (HasSelection) return true;
            statusText.Text = "Select something first: turn on Select and drag a box on the map.";
            return false;
        }

        bool CopySelection()
        {
            if (!NeedSelection()) return false;
            var piece = new Piece { W = selection.Width, H = selection.Height, Area = currentArea };
            foreach (int layer in ShownLayers())
                piece.Tiles[layer - 1] = PointsOf(selection).Select(p => currentRoom.GetTileData(layer, (p.Y * currentRoom.roomSize.X + p.X) * 2)).ToArray();
            copied = piece;
            pastePicture = null;
            statusText.Text = "Copied " + piece.W + " by " + piece.H + " tiles. Ctrl + V pastes them.";
            return true;
        }

        void CutSelection()
        {
            if (!CopySelection()) return;
            DeleteSelection();
            statusText.Text = "Cut " + copied.W + " by " + copied.H + " tiles. Ctrl + V pastes them.";
        }

        /// <summary>Empties the top layer, and covers the ground with the commonest ground tile around the box.</summary>
        void DeleteSelection()
        {
            if (!NeedSelection()) return;
            int w = currentRoom.roomSize.X;
            var cells = new List<Stroke.Cell>();
            foreach (int layer in ShownLayers())
            {
                int fill = 0;
                if (layer == 2)
                {
                    var ring = Rectangle.Inflate(selection, 1, 1);
                    ring.Intersect(new Rectangle(0, 0, w, currentRoom.roomSize.Y));
                    var around = PointsOf(ring).Where(p => !selection.Contains(p)).ToList();
                    if (around.Count == 0) around = PointsOf(selection).ToList(); // the whole room
                    fill = around.GroupBy(p => currentRoom.GetTileData(2, (p.Y * w + p.X) * 2)).OrderByDescending(g => g.Count()).First().Key;
                }
                cells.AddRange(PointsOf(selection).Select(p => new Stroke.Cell { Layer = layer, At = p.Y * w + p.X, New = fill }));
            }
            ChangeOnce(cells);
            statusText.Text = "Deleted. The hole has the ground that was around it. Ctrl + Z takes it back.";
        }

        void ChangeOnce(List<Stroke.Cell> cells)
        {
            EndStroke();
            BeginStroke();
            Change(cells);
            EndStroke();
        }

        void StartPasting()
        {
            if (currentRoom == null) return;
            if (copied == null) { statusText.Text = "Nothing is copied yet. Select tiles and press Ctrl + C."; return; }
            placeButton.Checked = bucketButton.Checked = selectButton.Checked = false;
            pasting = true;
            statusText.Text = copied.Area == currentArea
                ? "Click to paste, as often as you like. Right-click or Esc stops."
                : "This was copied in another area, so its tiles can look different here. Click to paste. Right-click or Esc stops.";
            mapGridBox.Invalidate();
        }

        void StopPasting()
        {
            pasting = false;
            mapGridBox.Invalidate();
        }

        /// <summary>The top left tile of a piece that is held by its middle.</summary>
        Point PasteCorner(Point tile) { return new Point(tile.X - (copied.W - 1) / 2, tile.Y - (copied.H - 1) / 2); }

        void PasteAt(Point corner)
        {
            int w = currentRoom.roomSize.X, h = currentRoom.roomSize.Y;
            var cells = new List<Stroke.Cell>();
            for (int layer = 1; layer <= 2; layer++)
            {
                var tiles = copied.Tiles[layer - 1];
                if (tiles == null || !HasLayer(layer)) continue;
                for (int i = 0; i < tiles.Length; i++)
                {
                    int x = corner.X + i % copied.W, y = corner.Y + i / copied.W;
                    if (x >= 0 && y >= 0 && x < w && y < h) cells.Add(new Stroke.Cell { Layer = layer, At = y * w + x, New = tiles[i] });
                }
            }
            ChangeOnce(cells);
            statusText.Text = "Pasted. Click again for another, or right-click to stop. Ctrl + Z takes it back.";
        }

        /// <summary>The piece as it will look in this room.</summary>
        Bitmap PastePicture()
        {
            if (pastePicture != null && pastePictureRoom == currentRoom) return pastePicture;
            var picture = new Bitmap(copied.W * 16, copied.H * 16, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(picture))
                foreach (int layer in new[] { 2, 1 })
                {
                    var tiles = copied.Tiles[layer - 1];
                    if (tiles == null || !HasLayer(layer)) continue;
                    var looks = new Dictionary<int, Bitmap>();
                    for (int i = 0; i < tiles.Length; i++)
                        g.DrawImage(Look(looks, layer, tiles[i]), new Rectangle(i % copied.W * 16, i / copied.W * 16, 16, 16));
                    foreach (var b in looks.Values) b.Dispose();
                }
            pastePictureRoom = currentRoom;
            return pastePicture = picture;
        }

        /// <summary>The picture of one tile, drawn once for each list.</summary>
        Bitmap Look(Dictionary<int, Bitmap> looks, int layer, int tile)
        {
            Bitmap b;
            if (looks.TryGetValue(tile, out b)) return b;
            b = new Bitmap(16, 16, PixelFormat.Format32bppArgb);
            currentRoom.DrawTile(ref b, Point.Empty, currentArea, layer, tile);
            return looks[tile] = b;
        }

        void DrawSelection(Graphics g)
        {
            if (currentRoom == null) return;
            int at = mapGridBox.HoverIndex;
            if (pasting && at >= 0)
            {
                var corner = PasteCorner(new Point(at % currentRoom.roomSize.X, at / currentRoom.roomSize.X));
                var box = new Rectangle(corner.X * 16, corner.Y * 16, copied.W * 16, copied.H * 16);
                try { g.DrawImage(PastePicture(), box); }
                catch (Exception ex) { CrashReport.Write(ex); }
                Outline(g, box);
            }
            if (HasSelection) Outline(g, new Rectangle(selection.X * 16, selection.Y * 16, selection.Width * 16, selection.Height * 16));
        }

        static void Outline(Graphics g, Rectangle box)
        {
            g.DrawRectangle(Pens.Black, box.X, box.Y, box.Width - 1, box.Height - 1);
            using (var dash = new Pen(Color.White) { DashStyle = DashStyle.Dash })
                g.DrawRectangle(dash, box.X, box.Y, box.Width - 1, box.Height - 1);
        }
    }
}
