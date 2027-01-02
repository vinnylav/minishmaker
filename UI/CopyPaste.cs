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
            /// <summary>A ground tile that is left out, so that the ground of the room stays, or -1.</summary>
            public int Ground = -1;

            public bool Skips(int layer, int i)
            {
                if (Tiles[layer - 1][i] == Stamp.Nothing) return true;
                if (Ground < 0 || Tiles[1] == null || Tiles[1][i] != Ground) return false;
                return layer == 2 || Tiles[0][i] == 0;
            }
        }

        ToolStripButton selectButton;
        Rectangle selection; // in tiles; empty when nothing is selected
        Room selectionRoom;
        Point selectFrom;
        bool selecting;
        Piece copied, held; // held is what a click pastes: the copied piece or a stamp
        bool pasting;
        Bitmap pastePicture;
        Room pastePictureRoom;

        bool HasSelection { get { return currentRoom != null && selectionRoom == SeenRoom && selection.Width > 0; } }

        void SetUpCopyPaste()
        {
            selectButton = new ToolStripButton("Select")
            {
                CheckOnClick = true, DisplayStyle = ToolStripItemDisplayStyle.Text,
                ToolTipText = "Picks out a piece of the map, to copy, move, delete or save as a stamp"
            };
            selectButton.CheckedChanged += (s, e) =>
            {
                if (selectButton.Checked)
                {
                    placeButton.Checked = bucketButton.Checked = false;
                    StopPasting();
                    statusText.Text = "";
                }
                else
                {
                    selecting = false;
                    selection = Rectangle.Empty;
                    statusText.Text = "";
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
            if (HasSelection) statusText.Text = "Selected " + selection.Width + " by " + selection.Height + (ShowsOriginal ? " tiles of the original. Ctrl + C copies them, \"Put in my map\" puts them on the same place in yours." : " tiles. Ctrl + C copies, Ctrl + X cuts, Del deletes.") + " \"Save as stamp\" keeps it for later.";
        }

        /// <summary>True if this press of the mouse selects or pastes, so that it must not draw or pick a tile.</summary>
        bool SelectClick(MouseButtons button)
        {
            int at = mapGridBox.HoverIndex;
            if (at < 0) return false;
            var tile = new Point(at % SeenRoom.roomSize.X, at / SeenRoom.roomSize.X);
            if (pasting)
            {
                if (button == MouseButtons.Left) PasteAt(PasteCorner(tile));
                else { StopPasting(); statusText.Text = "Stopped pasting."; }
                return true;
            }
            if (stampButton.Checked)
            {
                statusText.Text = "Pick a stamp in the list first. To draw, press Brush.";
                return true;
            }
            if (!selectButton.Checked || button != MouseButtons.Left) return false;
            selecting = true;
            selectionRoom = SeenRoom;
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
            return selecting || pasting || selectButton.Checked || stampButton.Checked;
        }

        void SelectAll()
        {
            if (currentRoom == null) return;
            selectButton.Checked = true;
            selectionRoom = SeenRoom;
            selection = new Rectangle(0, 0, SeenRoom.roomSize.X, SeenRoom.roomSize.Y);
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

        /// <summary>The tiles of a box, from the layers that show.</summary>
        Piece PieceOf(Rectangle box)
        {
            var piece = new Piece { W = box.Width, H = box.Height, Area = currentArea };
            foreach (int layer in ShownLayers())
                piece.Tiles[layer - 1] = PointsOf(box).Select(p => SeenRoom.GetTileData(layer, (p.Y * SeenRoom.roomSize.X + p.X) * 2)).ToArray();
            return piece;
        }

        bool CopySelection()
        {
            if (!NeedSelection()) return false;
            var piece = copied = PieceOf(selection);
            statusText.Text = "Copied " + piece.W + " by " + piece.H + (ShowsOriginal ? " tiles of the original. Ctrl + V goes back to your map and pastes them there." : " tiles. Ctrl + V pastes them.");
            return true;
        }

        void CutSelection()
        {
            if (!CopySelection() || ShowsOriginal) return; // from the original it is a copy
            DeleteSelection();
            statusText.Text = "Cut " + copied.W + " by " + copied.H + " tiles. Ctrl + V pastes them.";
        }

        /// <summary>Empties the top layer, and covers the ground with the commonest ground tile around the box.</summary>
        void DeleteSelection()
        {
            if (ShowsOriginal) { statusText.Text = "This is the original map, so nothing changes here. F6 goes back to yours."; return; }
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
            ShowOwn();
            placeButton.Checked = bucketButton.Checked = selectButton.Checked = stampButton.Checked = false;
            held = copied;
            pastePicture = null;
            pasting = true;
            statusText.Text = copied.Area == currentArea
                ? "Click to paste, as often as you like. Right-click or Esc stops."
                : "This was copied in another area, so its tiles can look different here. Click to paste. Right-click or Esc stops.";
            mapGridBox.Invalidate();
        }

        void StopPasting()
        {
            pasting = false;
            if (stampList != null) stampList.ClearSelected();
            mapGridBox.Invalidate();
        }

        /// <summary>The top left tile of a piece that is held by its middle.</summary>
        Point PasteCorner(Point tile) { return new Point(tile.X - (held.W - 1) / 2, tile.Y - (held.H - 1) / 2); }

        void PasteAt(Point corner)
        {
            currentRoom.LoadPart(currentArea, corner.X + held.W / 2, corner.Y + held.H / 2);
            int w = currentRoom.roomSize.X, h = currentRoom.roomSize.Y;
            var cells = new List<Stroke.Cell>();
            for (int layer = 1; layer <= 2; layer++)
            {
                var tiles = held.Tiles[layer - 1];
                if (tiles == null || !HasLayer(layer)) continue;
                for (int i = 0; i < tiles.Length; i++)
                {
                    if (held.Skips(layer, i)) continue;
                    int x = corner.X + i % held.W, y = corner.Y + i / held.W;
                    if (x >= 0 && y >= 0 && x < w && y < h) cells.Add(new Stroke.Cell { Layer = layer, At = y * w + x, New = tiles[i] });
                }
            }
            var magnet = stampButton.Checked && PickedStamp != null && cells.Count > 0 ? PickedStamp.Magnet : "";
            var box = new Rectangle(corner.X, corner.Y, held.W, held.H);
            string leaves = magnet == "" ? "" : GroundUnder(box);
            ChangeOnce(cells);
            if (magnet != "") { PlacedMagnet(box, magnet, leaves); return; }
            statusText.Text = cells.Count == 0 ? "Nothing was placed: this room has none of the layers of this piece here."
                : (stampButton.Checked ? "Placed." : "Pasted.") + " Click again for another, or right-click to stop. Ctrl + Z takes it back.";
        }

        /// <summary>The piece as it will look in this room.</summary>
        Bitmap PastePicture(Point corner)
        {
            bool other = currentRoom.LoadPart(currentArea, corner.X + held.W / 2, corner.Y + held.H / 2);
            if (pastePicture != null && pastePictureRoom == currentRoom && !other) return pastePicture;
            if (pastePicture != null) pastePicture.Dispose();
            pastePictureRoom = currentRoom;
            return pastePicture = PictureOf(held);
        }

        Bitmap PictureOf(Piece piece)
        {
            var picture = new Bitmap(piece.W * 16, piece.H * 16, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(picture))
                foreach (int layer in new[] { 2, 1 })
                {
                    var tiles = piece.Tiles[layer - 1];
                    if (tiles == null || !HasLayer(layer)) continue;
                    var looks = new Dictionary<int, Bitmap>();
                    for (int i = 0; i < tiles.Length; i++)
                        if (!piece.Skips(layer, i)) g.DrawImage(Look(looks, layer, tiles[i]), new Rectangle(i % piece.W * 16, i / piece.W * 16, 16, 16));
                    foreach (var b in looks.Values) b.Dispose();
                }
            return picture;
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
                var box = new Rectangle(corner.X * 16, corner.Y * 16, held.W * 16, held.H * 16);
                try { g.DrawImage(PastePicture(corner), box); }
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
