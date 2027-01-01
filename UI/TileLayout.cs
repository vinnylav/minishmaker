using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using MinishMaker.Core;

namespace MinishMaker.UI
{
    /// <summary>How the two tile lists are laid out: with or without the repeated blanks, in the original rows or wrapped to the panel's width.</summary>
    public partial class MainWindow
    {
        const int ListTiles = 0x800;
        ToolStripButton blanksButton, pinkButton, wrapButton;
        readonly int[][] standIns = new int[2][]; // for each tile, the tile that is shown for it, or -1 where the list has no tile
        readonly bool[][] clearTiles = new bool[2][]; // the tiles with no picture
        readonly bool[][] pinkTiles = new bool[2][]; // the tiles that show the ROM's pink stand-in for a color
        int[] shownColumns = new int[2];

        void SetUpTileLayout()
        {
            blanksButton = new ToolStripButton("Hide blanks")
            {
                CheckOnClick = true, Checked = true, DisplayStyle = ToolStripItemDisplayStyle.Text,
                ToolTipText = "Leaves out the empty tiles, and keeps one of each that behaves differently, such as an invisible wall."
            };
            pinkButton = new ToolStripButton("Hide pink")
            {
                CheckOnClick = true, Checked = true, DisplayStyle = ToolStripItemDisplayStyle.Text,
                ToolTipText = "Leaves out the tiles whose colors this area does not load. The game would show them in pink too."
            };
            wrapButton = new ToolStripButton("Fit to width")
            {
                CheckOnClick = true, DisplayStyle = ToolStripItemDisplayStyle.Text,
                ToolTipText = "On: the tiles fill the panel, however wide it is.\nOff: the original rows of 16, so pictures made of several tiles stay whole."
            };
            blanksButton.CheckedChanged += (s, e) => LayOutTiles();
            pinkButton.CheckedChanged += (s, e) => LayOutTiles();
            wrapButton.CheckedChanged += (s, e) => LayOutTiles();
            pickerBar.Items.Add(blanksButton);
            pickerBar.Items.Add(pinkButton);
            pickerBar.Items.Add(wrapButton);
            tileTabControl.SizeChanged += (s, e) => { if (wrapButton.Checked) LayOutTiles(true); };
        }

        /// <summary>Takes the lists of a newly opened room.</summary>
        void NewTileLists()
        {
            for (int i = 0; i < 2; i++) standIns[i] = StandIns(currentRoom, i + 1, tileMaps[i], out clearTiles[i], out pinkTiles[i]);
            LayOutTiles();
        }

        bool listsMade; // the lists show only the tiles that were made or changed now

        bool OnlyMade { get { return pickerFind != null && (string)pickerFind.SelectedItem == MadeTiles && currentRoom != null; } }

        int ColumnsFor(GridBoxComponent box)
        {
            if (!wrapButton.Checked) return TilesPerRow;
            // The scroll bar's place is always kept free, or the width would change back and forth as it comes and goes.
            int width = tileTabControl.DisplayRectangle.Width - SystemInformation.VerticalScrollBarWidth - 2 * Math.Max(0, box.Margin.Left) - 4;
            return Math.Max(1, (int)(width / (16 * box.Zoom)));
        }

        /// <summary>Lays both lists out again. With `ifNeeded`, only where the number of columns has changed.</summary>
        void LayOutTiles(bool ifNeeded = false)
        {
            if (tileMaps == null || currentRoom == null || standIns[0] == null) return;
            bool any = false;
            listsAdded = OnlyAdded;
            listsMade = OnlyMade;
            for (int i = 0; i < 2; i++)
            {
                var box = i == 0 ? topTileGridBox : bottomTileGridBox;
                int columns = ColumnsFor(box);
                if (ifNeeded && shownColumns[i] == columns) continue;
                any = true;
                shownColumns[i] = columns;
                var cells = Cells(standIns[i], pinkTiles[i], columns, OnlyAdded ? currentRoom.Mix : null, i + 1);
                int picked = box.SelectedIndex;
                var old = box.Image;
                box.ShowTiles(Picture(tileMaps[i], cells, columns), cells, standIns[i], picked);
                if (old != null && old != tileMaps[0] && old != tileMaps[1]) old.Dispose();
            }
            if (any && pickerFind.SelectedIndex > 0) FindTiles();
        }

        /// <summary>The tile in each place of the list, or -1 for a gap.</summary>
        int[] Cells(int[] stand, bool[] pink, int columns, MixedTiles added, int layer)
        {
            bool hide = blanksButton.Checked, noPink = pinkButton.Checked;
            Func<int, bool> shown = t => stand[t] >= 0 && (!hide || stand[t] == t) && !(noPink && pink[t]);
            if (OnlyMade) { var made = OwnTiles.Made(currentArea, currentRoom, layer); shown = t => made.Contains(t); hide = true; }
            if (added != null) { shown = t => stand[t] >= 0 && IsAdded(added, layer, t); hide = true; }
            if (wrapButton.Checked)
            {
                var all = Enumerable.Range(0, stand.Length).Where(shown).ToList();
                while (all.Count == 0 || all.Count % columns != 0) all.Add(-1);
                return all.ToArray();
            }
            var cells = new List<int>();
            for (int row = 0; row < stand.Length; row += TilesPerRow)
            {
                var line = Enumerable.Range(row, TilesPerRow).Select(t => shown(t) ? t : -1).ToArray();
                if (!(hide || noPink) || line.Any(t => t >= 0)) cells.AddRange(line);
            }
            if (cells.Count == 0) cells.AddRange(Enumerable.Repeat(-1, TilesPerRow));
            return cells.ToArray();
        }

        static Bitmap Picture(Bitmap from, int[] cells, int columns)
        {
            var picture = new Bitmap(columns * 16, cells.Length / columns * 16, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(picture))
            {
                g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                for (int i = 0; i < cells.Length; i++)
                    if (cells[i] >= 0)
                        g.DrawImage(from, new Rectangle(i % columns * 16, i / columns * 16, 16, 16),
                            new Rectangle(cells[i] % TilesPerRow * 16, cells[i] / TilesPerRow * 16, 16, 16), GraphicsUnit.Pixel);
            }
            return picture;
        }

        /// <summary>
        /// Finds the blanks. A tile is only left out if another one that is shown behaves the same:
        /// a tile with no picture, the filler that the game has in its unused places, and plain fillers that repeat many times.
        /// </summary>
        static int[] StandIns(Room room, int layer, Bitmap picture, out bool[] clearOnes, out bool[] pinkOnes)
        {
            var stand = new int[ListTiles];
            var looks = new byte[ListTiles][];
            var types = new int[ListTiles];
            var repeats = new Dictionary<string, int>();
            var fillers = new Dictionary<int, int>();
            var clear = clearOnes = Clear(picture);
            var pink = pinkOnes = Pink(room, picture, layer);
            Func<int, bool> plain = t => Enumerable.Range(2, 6).All(b => looks[t][b] == looks[t][b % 2]);
            Func<int, string> same = t => types[t] + ":" + BitConverter.ToString(looks[t]);
            for (int t = 0; t < ListTiles; t++)
            {
                byte[] type = null, look = room.GetMetaTileData(ref type, t, layer);
                stand[t] = -1;
                if (look == null || look.Length < 8 || type == null || type.Length < 2) continue;
                stand[t] = t;
                looks[t] = look;
                types[t] = type[0] | type[1] << 8;
                if (clear[t] || !plain(t)) continue;
                int count;
                repeats.TryGetValue(same(t), out count);
                repeats[same(t)] = count + 1;
                if (types[t] != UnusedType) continue;
                int part = look[0] | (look[1] & 3) << 8;
                fillers.TryGetValue(part, out count);
                fillers[part] = count + 1;
            }
            int filler = fillers.Where(f => f.Value >= 20).OrderByDescending(f => f.Value).Select(f => f.Key).DefaultIfEmpty(-1).First();
            var first = new Dictionary<string, int>();
            for (int pass = 0; pass < 3; pass++) // the ones with no picture come first and the pink ones last, so that a tile that shows is the one that stays
                for (int t = 0; t < ListTiles; t++)
                {
                    if (stand[t] < 0 || pass != (clear[t] ? 0 : pink[t] ? 2 : 1)) continue;
                    string key;
                    if (clear[t]) key = "blank" + Collision.Behaviour(types[t]);
                    else if (!plain(t)) continue;
                    else if ((looks[t][0] | (looks[t][1] & 3) << 8) == filler) key = "blank" + Collision.Behaviour(types[t]);
                    else if (repeats[same(t)] >= 6) key = same(t);
                    else continue;
                    int kept;
                    if (first.TryGetValue(key, out kept)) stand[t] = kept;
                    else first[key] = t;
                }
            return stand;
        }

        /// <summary>Outlines the tiles with no picture, which would look like gaps otherwise.</summary>
        void DrawBlanks(Graphics g, int layer)
        {
            var cells = (layer == 1 ? topTileGridBox : bottomTileGridBox).Tiles;
            if (cells == null || !blanksButton.Checked || clearTiles[layer - 1] == null) return;
            int columns = shownColumns[layer - 1];
            using (var pen = new Pen(Color.Gray) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dot })
                for (int i = 0; i < cells.Length; i++)
                    if (cells[i] >= 0 && clearTiles[layer - 1][cells[i]]) g.DrawRectangle(pen, i % columns * 16 + 1, i / columns * 16 + 1, 13, 13);
        }

        /// <summary>Which tiles show pink here: the ones whose colors this room does not load.</summary>
        static bool[] Pink(Room room, Bitmap picture, int layer)
        {
            var data = picture.LockBits(new Rectangle(Point.Empty, picture.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                int wide = picture.Width;
                var pixels = new int[wide * picture.Height];
                for (int y = 0; y < picture.Height; y++) Marshal.Copy(new IntPtr(data.Scan0.ToInt64() + (long)y * data.Stride), pixels, y * wide, wide);
                return PinkTiles.Of(room, layer, ListTiles, (t, i) => pixels[(t / TilesPerRow * 16 + i / 16) * wide + t % TilesPerRow * 16 + i % 16]);
            }
            finally { picture.UnlockBits(data); }
        }

        const int UnusedType = 0x3B4;

        /// <summary>Which tiles have no picture at all.</summary>
        static bool[] Clear(Bitmap picture)
        {
            var clear = Enumerable.Repeat(true, ListTiles).ToArray();
            var data = picture.LockBits(new Rectangle(Point.Empty, picture.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                var line = new int[picture.Width];
                for (int y = 0; y < picture.Height; y++)
                {
                    Marshal.Copy(new IntPtr(data.Scan0.ToInt64() + (long)y * data.Stride), line, 0, line.Length);
                    for (int x = 0; x < line.Length; x++)
                    {
                        int t = y / 16 * TilesPerRow + x / 16;
                        if (t < ListTiles && (line[x] >> 24 & 255) != 0) clear[t] = false;
                    }
                }
            }
            finally { picture.UnlockBits(data); }
            return clear;
        }
    }
}
