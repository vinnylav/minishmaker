using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using MinishMaker.Core;
using MinishMaker.Core.ChangeTypes;

namespace MinishMaker.UI
{
    /// <summary>Brush sizes, the paint bucket, and undo for the drawing map.</summary>
    public partial class MainWindow
    {
        static readonly int[] BrushSizes = { 1, 2, 3, 4, 5, 7, 10 };

        /// <summary>One change to a room, from pressing the mouse to letting go. Undo takes back a whole stroke.</summary>
        class Stroke
        {
            public class Cell { public int Layer, At, Old, New; }
            public readonly List<Cell> Cells = new List<Cell>();
        }

        class History
        {
            public readonly Stack<Stroke> Undo = new Stack<Stroke>(), Redo = new Stack<Stroke>();
        }

        readonly Dictionary<string, History> histories = new Dictionary<string, History>();
        ToolStripDropDownButton brushButton;
        ToolStripButton bucketButton, undoButton, redoButton;
        int brush = 1;
        int[][] before; // both layers as they were when the stroke began
        Room strokeRoom;
        Point lastPaint;

        void SetUpPaint()
        {
            brushButton = new ToolStripDropDownButton("Brush: 1") { DisplayStyle = ToolStripItemDisplayStyle.Text, ToolTipText = "How many tiles wide the brush is. The [ and ] keys change it too." };
            foreach (int size in BrushSizes)
            {
                int n = size;
                brushButton.DropDownItems.Add(n + " by " + n, null, (s, e) => SetBrush(n));
            }
            bucketButton = new ToolStripButton("Paint bucket")
            {
                CheckOnClick = true, DisplayStyle = ToolStripItemDisplayStyle.Text,
                ToolTipText = "Click to fill all touching tiles that look the same.\nHold Shift to replace that tile in the whole room."
            };
            bucketButton.CheckedChanged += (s, e) =>
            {
                if (bucketButton.Checked) placeButton.Checked = false;
                statusText.Text = bucketButton.Checked ? "Click to fill touching tiles that match. Shift + click replaces that tile in the whole room." : "Drawing is on.";
                mapGridBox.Invalidate();
            };
            placeButton.CheckedChanged += (s, e) => { if (placeButton.Checked) bucketButton.Checked = false; };
            undoButton = new ToolStripButton("Undo") { DisplayStyle = ToolStripItemDisplayStyle.Text, ToolTipText = "Takes back the last drawing in this room (Ctrl + Z)" };
            redoButton = new ToolStripButton("Redo") { DisplayStyle = ToolStripItemDisplayStyle.Text, ToolTipText = "Ctrl + Y" };
            undoButton.Click += (s, e) => StepDrawing(false);
            redoButton.Click += (s, e) => StepDrawing(true);
            toolStrip.Items.AddRange(new ToolStripItem[] { new ToolStripSeparator(), brushButton, bucketButton, undoButton, redoButton });
            mapGridBox.MouseUp += (s, e) => EndStroke();
            mapGridBox.Paint += (s, e) => { DrawBrush(e.Graphics); DrawLandRing(e.Graphics); };
            SetUpCopyPaste();
            SetUpClimb();
            SetUpAutoTiles();
            SetUpStamps();
            SetUpRoughOnMap();
        }

        void SetBrush(int size)
        {
            if (RoughOn) { SetRoughWide(size); return; }
            brush = size;
            brushButton.Text = "Brush: " + size;
            bucketButton.Checked = selectButton.Checked = placeButton.Checked = stampButton.Checked = false;
            StopPasting();
            SyncTools();
        }

        void StepBrush(int way)
        {
            int at = Array.IndexOf(BrushSizes, RoughOn ? roughWide : brush) + way;
            if (at >= 0 && at < BrushSizes.Length) SetBrush(BrushSizes[at]);
        }

        bool DrawingKey(Keys keys)
        {
            if (ActiveControl is TextBoxBase || ActiveControl is UpDownBase) return false;
            var list = ActiveControl as ComboBox;
            if (list != null && list.DropDownStyle == ComboBoxStyle.DropDown) return false;
            if (CopyPasteKey(keys)) return true;
            switch (keys)
            {
                case Keys.Control | Keys.Z: StepDrawing(false); return true;
                case Keys.Control | Keys.Y:
                case Keys.Control | Keys.Shift | Keys.Z: StepDrawing(true); return true;
                case Keys.OemOpenBrackets: StepBrush(-1); return true;
                case Keys.OemCloseBrackets: StepBrush(1); return true;
            }
            return false;
        }

        /// <summary>The tiles under the brush, with the mouse in the middle.</summary>
        Rectangle BrushAt(Point tile)
        {
            int size = Math.Max(brush, SmallestAutoBrush);
            var box = new Rectangle(tile.X - (size - 1) / 2, tile.Y - (size - 1) / 2, size, size);
            box.Intersect(new Rectangle(Point.Empty, new Size(currentRoom.roomSize.X, currentRoom.roomSize.Y)));
            return box;
        }

        void DrawBrush(Graphics g)
        {
            int at = mapGridBox.HoverIndex;
            if (currentRoom == null || ShowsOriginal || at < 0 || Math.Max(brush, SmallestAutoBrush) == 1 || bucketButton.Checked || placeButton.Checked || selectButton.Checked || stampButton.Checked || RoughOn || pasting || Linking) return;
            var b = BrushAt(new Point(at % currentRoom.roomSize.X, at / currentRoom.roomSize.X));
            g.DrawRectangle(Pens.Black, b.X * 16, b.Y * 16, b.Width * 16 - 1, b.Height * 16 - 1);
            g.DrawRectangle(Pens.White, b.X * 16 + 1, b.Y * 16 + 1, b.Width * 16 - 3, b.Height * 16 - 3);
        }

        // ---- painting

        void StartPaint(Point tile)
        {
            EndStroke(); // in case the mouse was let go outside the window
            BeginStroke();
            lastPaint = tile;
            StartClimbing(tile);
            if (StartAuto(tile)) return;
            if (!bucketButton.Checked) { PaintLine(tile, tile); return; }
            int count = Paint(Matching(tile, FillsEverywhere), selectedTileData, selectedLayer);
            EndStroke();
            statusText.Text = count == 0 ? "That is already this tile." : "Filled " + count + (count == 1 ? " tile." : " tiles.") + " Ctrl + Z takes it back.";
        }

        void DragPaint(Point tile)
        {
            if (before == null || bucketButton.Checked) return;
            if (autoTiles != null) AutoLine(lastPaint, tile); else PaintLine(lastPaint, tile);
            lastPaint = tile;
        }

        /// <summary>Paints every step between two tiles, so that a fast mouse leaves no gaps.</summary>
        void PaintLine(Point from, Point to)
        {
            var tiles = LineOf(from, to);
            if (climbButton.Checked) Paint(tiles, unmark ? 0 : 1, ClimbLayer);
            else Paint(tiles, selectedTileData, selectedLayer);
        }

        HashSet<Point> LineOf(Point from, Point to)
        {
            int steps = Math.Max(1, Math.Max(Math.Abs(to.X - from.X), Math.Abs(to.Y - from.Y)));
            var tiles = new HashSet<Point>();
            for (int i = 0; i <= steps; i++)
            {
                var b = BrushAt(new Point(from.X + (int)Math.Round((to.X - from.X) * i / (double)steps), from.Y + (int)Math.Round((to.Y - from.Y) * i / (double)steps)));
                for (int y = b.Top; y < b.Bottom; y++)
                    for (int x = b.Left; x < b.Right; x++) tiles.Add(new Point(x, y));
            }
            return tiles;
        }

        /// <summary>The tiles that a fill from here covers: the ones that touch, or all of them.</summary>
        List<Point> Matching(Point start, bool everywhere, int layer = 0)
        {
            int w = currentRoom.roomSize.X, h = currentRoom.roomSize.Y;
            var found = new List<Point>();
            if (layer == 0) layer = selectedLayer;
            if (!HasLayer(layer)) return found;
            Func<int, int, int> tile = (x, y) => currentRoom.GetTileData(layer, (y * w + x) * 2);
            int same = tile(start.X, start.Y);
            if (everywhere)
            {
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++) if (tile(x, y) == same) found.Add(new Point(x, y));
                return found;
            }
            var seen = new bool[w, h];
            var next = new Queue<Point>();
            next.Enqueue(start);
            seen[start.X, start.Y] = true;
            while (next.Count > 0)
            {
                var p = next.Dequeue();
                found.Add(p);
                foreach (var q in new[] { new Point(p.X + 1, p.Y), new Point(p.X - 1, p.Y), new Point(p.X, p.Y + 1), new Point(p.X, p.Y - 1) })
                {
                    if (q.X < 0 || q.Y < 0 || q.X >= w || q.Y >= h || seen[q.X, q.Y] || tile(q.X, q.Y) != same) continue;
                    seen[q.X, q.Y] = true;
                    next.Enqueue(q);
                }
            }
            return found;
        }

        bool HasLayer(int layer) { return layer == ClimbLayer || (layer == 1 ? currentRoom.Bg1Exists : layer == 2 && currentRoom.Bg2Exists && !currentRoom.GroundIsPicture); }

        /// <summary>Puts one tile on many places, and says how many changed.</summary>
        int Paint(IEnumerable<Point> tiles, int tile, int layer)
        {
            if (tile < 0 || !HasLayer(layer)) return 0;
            int w = currentRoom.roomSize.X;
            return Change(WithGround(tiles.Select(p => new Stroke.Cell { Layer = layer, At = p.Y * w + p.X, New = tile })));
        }

        int Change(IEnumerable<Stroke.Cell> cells)
        {
            int count = 0, w = currentRoom.roomSize.X;
            bool top = false, bottom = false;
            var looks = new[] { new Dictionary<int, Bitmap>(), new Dictionary<int, Bitmap>() };
            var drawn = new List<Stroke.Cell>();
            var marks = new List<Stroke.Cell>();
            foreach (var c in cells)
            {
                if (TileNow(c.Layer, c.At) == c.New) continue;
                if (c.Layer == ClimbLayer) { marks.Add(c); count++; continue; }
                currentRoom.SetTileData(c.Layer, c.At * 2, c.New);
                Look(looks[c.Layer - 1], c.Layer, c.New);
                drawn.Add(c);
                if (c.Layer == 1) top = true; else bottom = true;
                count++;
            }
            for (int layer = 1; layer <= 2; layer++)
                if (layer == 1 ? top : bottom)
                    CopyTiles(mapLayers[layer - 1], looks[layer - 1], drawn.Where(c => c.Layer == layer), w);
            foreach (var b in looks.SelectMany(l => l.Values)) b.Dispose();
            if (top) Project.Instance.AddPendingChange(currentRoom.DrawingChange(1));
            if (bottom) Project.Instance.AddPendingChange(currentRoom.DrawingChange(2));
            if (marks.Count > 0) worldWindow.MarkClimb(currentArea, currentRoom.Index, marks.Select(c => new KeyValuePair<Point, bool>(new Point(c.At % w, c.At / w), c.New == 1)));
            if (top || bottom) UpdateViewLayer(viewLayer); else mapGridBox.Invalidate();
            return count;
        }

        /// <summary>Copies the tiles' pixels as they are, see-through parts included. Drawing them one by one takes seconds for a whole room.</summary>
        static void CopyTiles(Bitmap map, Dictionary<int, Bitmap> looks, IEnumerable<Stroke.Cell> cells, int w)
        {
            var pixels = new Dictionary<int, int[]>();
            foreach (var look in looks)
            {
                var from = look.Value.LockBits(new Rectangle(0, 0, 16, 16), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                var p = new int[256];
                for (int y = 0; y < 16; y++) Marshal.Copy(IntPtr.Add(from.Scan0, y * from.Stride), p, y * 16, 16);
                look.Value.UnlockBits(from);
                pixels[look.Key] = p;
            }
            var to = map.LockBits(new Rectangle(Point.Empty, map.Size), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            foreach (var c in cells)
                for (int y = 0; y < 16; y++)
                    Marshal.Copy(pixels[c.New], y * 16, IntPtr.Add(to.Scan0, (c.At / w * 16 + y) * to.Stride + c.At % w * 64), 16);
            map.UnlockBits(to);
        }

        // ---- undo

        History HistoryNow()
        {
            string key = currentArea + "-" + currentRoom.Index + "-" + currentRoom.Phase;
            History h;
            if (!histories.TryGetValue(key, out h)) histories[key] = h = new History();
            return h;
        }

        int[] LayerNow(int layer)
        {
            if (!HasLayer(layer)) return new int[0];
            return Enumerable.Range(0, currentRoom.roomSize.X * currentRoom.roomSize.Y).Select(i => TileNow(layer, i)).ToArray();
        }

        void BeginStroke()
        {
            strokeRoom = currentRoom;
            marksLast = false;
            before = new[] { LayerNow(1), LayerNow(2), LayerNow(ClimbLayer) };
        }

        void EndStroke()
        {
            if (before == null) return;
            var old = before;
            before = null;
            autoTiles = null;
            if (currentRoom != strokeRoom) return;
            var stroke = new Stroke();
            for (int layer = 1; layer <= ClimbLayer; layer++)
            {
                var now = LayerNow(layer);
                if (now.Length != old[layer - 1].Length) return;
                for (int i = 0; i < now.Length; i++)
                    if (now[i] != old[layer - 1][i]) stroke.Cells.Add(new Stroke.Cell { Layer = layer, At = i, Old = old[layer - 1][i], New = now[i] });
            }
            if (stroke.Cells.Count == 0) return;
            HistoryNow().Undo.Push(stroke);
            HistoryNow().Redo.Clear();
        }

        void StepDrawing(bool redo)
        {
            if (WorldShowing) { worldWindow.StepBack(redo); return; }
            if (currentRoom == null) return;
            if ((placeButton.Checked || RoughOn || marksLast) && worldWindow != null)
            {
                FinishDetails();
                bool done = worldWindow.StepBack(redo);
                statusText.Text = done ? (redo ? "Did the last change on the World board again." : "Took back the last change on the World board.") : (redo ? "Nothing to redo." : "Nothing to undo.");
                RedrawRough();
                if (done || placeButton.Checked) return;
                marksLast = false; // only drawings are left
            }
            ShowOwn();
            EndStroke();
            var h = HistoryNow();
            var from = redo ? h.Redo : h.Undo;
            if (from.Count == 0) { statusText.Text = redo ? "Nothing to redo in this room." : "Nothing to undo in this room."; return; }
            var stroke = from.Peek();
            int size = currentRoom.roomSize.X * currentRoom.roomSize.Y;
            // The room was resized, or its changes were discarded, so these steps no longer fit it.
            if (stroke.Cells.Any(c => !HasLayer(c.Layer) || c.At >= size || TileNow(c.Layer, c.At) != (redo ? c.Old : c.New)))
            {
                h.Undo.Clear();
                h.Redo.Clear();
                statusText.Text = "This room was changed in another way since then, so that can't be undone.";
                return;
            }
            from.Pop();
            (redo ? h.Undo : h.Redo).Push(stroke);
            int count = Change(stroke.Cells.Select(c => new Stroke.Cell { Layer = c.Layer, At = c.At, New = redo ? c.New : c.Old }).ToList());
            statusText.Text = (redo ? "Redid " : "Undid ") + count + (count == 1 ? " tile." : " tiles.");
        }
    }
}
