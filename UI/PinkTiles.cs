using System;
using System.Collections.Generic;
using System.Linq;
using MinishMaker.Core;

namespace MinishMaker.UI
{
    /// <summary>
    /// Which tiles show pink in a room. The ROM fills the colors that a set of tiles does not use with full pink and darker shades of it,
    /// so a tile with those colors is one that the room's pictures were not made for. The game would show it in pink too.
    /// Rooms of one area can load different pictures and colors, so this is asked per room.
    /// </summary>
    static class PinkTiles
    {
        const int Full = 0xF800F8, Enough = 8; // pixels
        static readonly Dictionary<long, bool[]> known = new Dictionary<long, bool[]>();
        static ROM of;

        /// <summary>The same for a room, kept for the next time. Rooms that load the same pictures share the answer.</summary>
        public static bool[] For(int area, Room room, int layer)
        {
            if (of != ROM.Instance) { known.Clear(); of = ROM.Instance; }
            long key = AutoTiles.Key(area, room) * 2 + (layer == 1 ? 1 : 0);
            bool[] pink;
            if (known.TryGetValue(key, out pink)) return pink;
            var looks = AutoTiles.Looks(room, area, layer);
            return known[key] = Of(room, layer, AutoTiles.Count, (t, i) => looks[t][i]);
        }

        /// <summary>Looks again after the tiles were changed.</summary>
        public static void Forget() { known.Clear(); }

        /// <summary>
        /// For each tile of a layer (1 is the top one, 2 the bottom one), true if it shows pink. pixel gives a color of a tile's picture, row by row.
        /// The shades only count in a row of colors that has the full pink or many shades of it, and the very dark ones never do.
        /// </summary>
        public static bool[] Of(Room room, int layer, int count, Func<int, int, int> pixel)
        {
            var result = new bool[count];
            var colors = room.palettes;
            var marks = new HashSet<int>[16];
            for (int row = 0; row < 16; row++)
            {
                var all = colors.Skip(row * 16 + 1).Take(15).Select(c => c.ToArgb() & 0xFFFFFF).ToList();
                var shades = all.Where(c => (c & 0xFF00) == 0 && c >> 16 == (c & 0xFF) && c >> 16 >= 0x58).ToList();
                marks[row] = new HashSet<int>(all.Contains(Full) || shades.Count >= 5 ? shades : new List<int>());
            }
            for (int t = 0; t < count; t++)
            {
                byte[] type = null, look = room.GetMetaTileData(ref type, t, layer);
                if (look == null || look.Length < 8) continue;
                int found = 0;
                for (int i = 0; i < 256 && found < Enough; i++)
                {
                    int x = i % 16, y = i / 16, part = y / 8 * 2 + x / 8;
                    int c = pixel(t, i);
                    if ((c >> 24 & 255) != 0 && marks[look[part * 2 + 1] >> 4].Contains(c & 0xFFFFFF)) found++;
                }
                result[t] = found >= Enough;
            }
            return result;
        }
    }
}
