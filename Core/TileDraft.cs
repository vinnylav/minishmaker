using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace MinishMaker.Core
{
    /// <summary>
    /// A tile of 16 by 16 pixels while it is being made. Each quarter has one of the room's 16 rows of colors. A quarter that wasn't drawn on keeps the
    /// small picture that it came from, so that water goes on moving.
    /// </summary>
    public class TileDraft
    {
        public class Quarter
        {
            public byte[] Colors = new byte[64]; // 0 is see-through
            public int Row = 2, Part = -1;       // Part: the picture's number and turning bits, or -1 when it was drawn
        }

        public readonly Quarter[] Quarters = Enumerable.Range(0, 4).Select(i => new Quarter()).ToArray();
        public int Layer = 2, Type;

        public TileDraft Copy()
        {
            var copy = new TileDraft { Layer = Layer, Type = Type };
            for (int i = 0; i < 4; i++)
            {
                copy.Quarters[i].Colors = (byte[])Quarters[i].Colors.Clone();
                copy.Quarters[i].Row = Quarters[i].Row;
                copy.Quarters[i].Part = Quarters[i].Part;
            }
            return copy;
        }

        public bool Same(TileDraft other)
        {
            return Layer == other.Layer && Type == other.Type && Enumerable.Range(0, 4).All(i => Quarters[i].Row == other.Quarters[i].Row && Quarters[i].Colors.SequenceEqual(other.Quarters[i].Colors));
        }

        /// <summary>A tile of the room, or null if it has none with this number.</summary>
        public static TileDraft Of(Room room, int layer, int tile)
        {
            byte[] type = null, look = tile < 0 ? null : room.GetMetaTileData(ref type, tile, layer);
            if (look == null || look.Length < 8) return null;
            var draft = new TileDraft { Layer = layer, Type = type == null || type[0] == 255 && type[1] == 255 ? 0 : type[0] | type[1] << 8 };
            for (int i = 0; i < 4; i++) draft.Put(room, i, look[i * 2] | look[i * 2 + 1] << 8);
            return draft;
        }

        /// <summary>Puts one of the small pictures that are there already into a quarter.</summary>
        public void Put(Room room, int quarter, int part)
        {
            var q = Quarters[quarter];
            q.Row = part >> 12;
            q.Part = part & 0xFFF;
            q.Colors = Pixels(OwnTiles.Turned(Picture(room, OwnTiles.Place(Layer, part)), (part & 0x400) != 0, (part & 0x800) != 0));
        }

        public static byte[] Picture(Room room, int place)
        {
            var sheet = room.tileSet.GetTileSetData((TileSet.TileSetDataType)(place / 512));
            return sheet.Skip(place % 512 * 32).Take(32).ToArray();
        }

        static byte[] Pixels(byte[] picture) { return Enumerable.Range(0, 64).Select(i => (byte)(picture[i / 2] >> i % 2 * 4 & 15)).ToArray(); }

        static byte[] Packed(byte[] colors) { return Enumerable.Range(0, 32).Select(i => (byte)(colors[i * 2] | colors[i * 2 + 1] << 4)).ToArray(); }

        public static int QuarterAt(int x, int y) { return y / 8 * 2 + x / 8; }

        public Color At(Color[] palette, int x, int y)
        {
            var q = Quarters[QuarterAt(x, y)];
            int c = q.Colors[y % 8 * 8 + x % 8];
            return c == 0 ? Color.Transparent : palette[q.Row * 16 + c];
        }

        public Bitmap Draw(Color[] palette)
        {
            var b = new Bitmap(16, 16);
            for (int y = 0; y < 16; y++) for (int x = 0; x < 16; x++) b.SetPixel(x, y, At(palette, x, y));
            return b;
        }

        /// <summary>Colors a pixel. The quarter takes over the color's row, and its other pixels get the nearest colors of that row.</summary>
        public void Set(Color[] palette, int x, int y, int row, int color)
        {
            var q = Quarters[QuarterAt(x, y)];
            int at = y % 8 * 8 + x % 8;
            if (q.Colors[at] == color && (color == 0 || q.Row == row)) return;
            if (color != 0 && q.Row != row) Recolor(q, palette, palette, row);
            q.Colors[at] = (byte)color;
            q.Part = -1;
        }

        /// <summary>Whether coloring here would change the other colors of the quarter.</summary>
        public bool Recolors(int x, int y, int row)
        {
            var q = Quarters[QuarterAt(x, y)];
            return q.Row != row && q.Colors.Any(c => c != 0);
        }

        static void Recolor(Quarter q, Color[] from, Color[] to, int row)
        {
            var now = Enumerable.Range(0, 16).Select(c => c == 0 ? 0 : Nearest(from[q.Row * 16 + c], to, row)).ToArray();
            q.Colors = q.Colors.Select(c => (byte)now[c]).ToArray();
            q.Row = row;
            q.Part = -1;
        }

        static int Apart(Color a, Color b) { int r = a.R - b.R, g = a.G - b.G, l = a.B - b.B; return r * r * 3 + g * g * 4 + l * l * 2; }

        static int Nearest(Color color, Color[] palette, int row) { return Enumerable.Range(1, 15).OrderBy(c => Apart(color, palette[row * 16 + c])).First(); }

        /// <summary>Takes the tile along to a room with other colors or pictures: each quarter gets the row that comes closest.</summary>
        public void Bring(Color[] from, Color[] to, IEnumerable<int> rows)
        {
            foreach (var q in Quarters)
            {
                q.Part = -1;
                if (q.Colors.All(c => c == 0) || Enumerable.Range(1, 15).All(c => from[q.Row * 16 + c].ToArgb() == to[q.Row * 16 + c].ToArgb())) continue;
                var used = q.Colors.Where(c => c != 0).Select(c => from[q.Row * 16 + c]).ToList();
                Recolor(q, from, to, rows.OrderBy(r => used.Sum(c => (long)Apart(c, to[r * 16 + Nearest(c, to, r)]))).ThenBy(r => r).First());
            }
        }

        public void Mirror(bool upsideDown)
        {
            var old = Copy();
            for (int i = 0; i < 4; i++)
            {
                var from = old.Quarters[i ^ (upsideDown ? 2 : 1)];
                var q = Quarters[i];
                q.Row = from.Row;
                q.Part = from.Part < 0 ? -1 : from.Part ^ (upsideDown ? 0x800 : 0x400);
                q.Colors = Pixels(OwnTiles.Turned(Packed(from.Colors), !upsideDown, upsideDown));
            }
        }

        /// <summary>Saves the tile under a number. Pictures that the room has already are used again. False if there is no place left for the others.</summary>
        public bool Save(int area, Room room, int tile)
        {
            var parts = new int[4];
            var fresh = new Dictionary<int, byte[]>();
            OwnTiles.Finder finder = null;
            List<int> free = null;
            for (int i = 0; i < 4; i++)
            {
                var q = Quarters[i];
                int part = q.Part;
                if (part < 0)
                {
                    finder = finder ?? new OwnTiles.Finder(area, room, Layer);
                    var picture = Packed(q.Colors);
                    part = finder.Part(picture);
                    if (part < 0)
                    {
                        free = free ?? OwnTiles.FreePlaces(area, room, Layer);
                        if (free.Count == 0) return false;
                        fresh[free[0]] = picture;
                        finder.Add(free[0], picture);
                        free.RemoveAt(0);
                        part = finder.Part(picture);
                    }
                }
                parts[i] = part | q.Row << 12;
            }
            byte[] type = null, old = room.GetMetaTileData(ref type, tile, Layer);
            OwnTiles.SetPieces(area, room, fresh);
            OwnTiles.Set(area, room, Layer, tile, parts.SelectMany(p => new[] { (byte)p, (byte)(p >> 8) }).ToArray(), new[] { (byte)Type, (byte)(Type >> 8) });
            if (old != null) OwnTiles.DropPieces(area, room, Enumerable.Range(0, 4).Select(i => OwnTiles.Place(Layer, old[i * 2] | old[i * 2 + 1] << 8)));
            for (int i = 0; i < 4; i++) Quarters[i].Part = parts[i] & 0xFFF;
            return true;
        }
    }
}
