using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using MinishMaker.Core;

namespace MinishMaker.UI
{
    /// <summary>
    /// Edit > "Clean Up Pink Tiles In This Room": every tile that shows pink in the room is replaced by what lies around it.
    /// Pink in water becomes water again, with its banks, and pink on a path becomes path.
    /// </summary>
    public partial class MainWindow
    {
        void CleanPink()
        {
            if (currentRoom == null) return;
            var was = Cursor;
            Cursor = Cursors.WaitCursor; // the first time in an area, it reads all of its rooms
            int count;
            try
            {
                EndStroke();
                BeginStroke();
                count = Change(PinkCleaned());
                EndStroke();
            }
            finally { Cursor = was; }
            statusText.Text = count == 0 ? "No tile in this room shows pink." : "Replaced " + count + (count == 1 ? " pink tile." : " pink tiles.") + " Ctrl + Z takes it back.";
        }

        /// <summary>What to put in the place of each pink tile of the room.</summary>
        List<Stroke.Cell> PinkCleaned()
        {
            var cells = new List<Stroke.Cell>();
            int w = currentRoom.roomSize.X, h = currentRoom.roomSize.Y;
            if (HasLayer(1) && !currentRoom.TopIsPicture)
            {
                var pink = PinkTiles.For(currentArea, currentRoom, 1);
                for (int i = 0; i < w * h; i++)
                {
                    int t = currentRoom.GetTileData(1, i * 2);
                    if (t > 0 && t < pink.Length && pink[t]) cells.Add(new Stroke.Cell { Layer = 1, At = i, New = 0 });
                }
            }
            if (!HasLayer(2)) return cells;
            var auto = AutoTiles.For(currentArea, currentRoom);
            var tiles = Enumerable.Range(0, w * h).Select(i => currentRoom.GetTileData(2, i * 2)).ToArray();
            var now = PinkCleaned(auto, tiles, w);
            for (int i = 0; i < now.Length; i++) if (now[i] != tiles[i]) cells.Add(new Stroke.Cell { Layer = 2, At = i, New = now[i] });
            return cells;
        }

        /// <summary>
        /// The ground without its pink tiles. Each patch of them becomes what most of the tiles around it are:
        /// water or a path, drawn with its edges, or else the tile that most of them are, or plain ground.
        /// </summary>
        internal static int[] PinkCleaned(AutoTiles auto, int[] tiles, int w)
        {
            int h = tiles.Length / w;
            var now = (int[])tiles.Clone();
            var done = new bool[tiles.Length];
            for (int first = 0; first < tiles.Length; first++)
            {
                if (done[first] || !auto.IsPink(tiles[first])) continue;
                var patch = new List<int> { first };
                done[first] = true;
                for (int k = 0; k < patch.Count; k++)
                {
                    int i = patch[k];
                    foreach (int o in new[] { i % w > 0 ? i - 1 : -1, i % w < w - 1 ? i + 1 : -1, i - w, i + w })
                        if (o >= 0 && o < tiles.Length && !done[o] && auto.IsPink(tiles[o])) { done[o] = true; patch.Add(o); }
                }
                var beside = new Dictionary<int, int>();
                foreach (int i in patch)
                    for (int y = Math.Max(0, i / w - 1); y <= Math.Min(h - 1, i / w + 1); y++)
                        for (int x = Math.Max(0, i % w - 1); x <= Math.Min(w - 1, i % w + 1); x++)
                        {
                            int t = now[y * w + x];
                            if (t >= 0 && t < AutoTiles.Count && !auto.IsPink(t)) AutoTiles.Add(beside, t, 1);
                        }
                // Water and paths count together, whichever of their tiles lie there.
                var kinds = beside.Where(b => auto.Of(b.Key) != null && !auto.Of(b.Key).Raised).GroupBy(b => auto.Of(b.Key)).Select(g => new { Family = g.Key, Count = g.Sum(b => b.Value) })
                    .OrderByDescending(g => g.Count).ToList();
                int all = beside.Values.Sum();
                if (kinds.Count > 0 && kinds[0].Count * 3 >= all)
                {
                    foreach (int i in patch) now[i] = kinds[0].Family.Fill;
                    now = auto.Draw(kinds[0].Family, now, w, patch, false);
                    foreach (int i in patch) if (auto.IsPink(now[i])) now[i] = kinds[0].Family.Fill;
                    continue;
                }
                int plain = auto.Plain, plains;
                beside.TryGetValue(plain, out plains);
                var most = beside.OrderByDescending(b => b.Value).ThenBy(b => b.Key).FirstOrDefault();
                int tile = most.Value >= 3 && most.Value > plains * 2 ? most.Key : plain; // a lone odd tile beside it says nothing
                foreach (int i in patch) now[i] = tile;
            }
            return now;
        }
    }
}
