using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using MinishMaker.Core;
using MinishMaker.Utilities;

namespace MinishMaker.UI
{
    /// <summary>
    /// Puts the picture of an enemy, object or person together from the user's own ROM, as the game does:
    /// its entry in the list of its kind says which sprite, tiles and colors it has, and the sprite says how the tiles lie.
    /// </summary>
    public static class OriginalPicture
    {
        // The US version, which is the only one that the rest of our additions know.
        const int ObjectList = 0x126798, PersonList = 0x114AE4, EnemyList = 0x0D2C58, Sprites = 0x0029B4, Layouts = 0x2F3D74,
            Tiles = 0x132B30, Colors = 0x133368, Graphics = 0x5A2E80;
        const int Most = 0x150; // sprites

        /// <summary>Those that the game puts together in another way: heads that come from elsewhere, and pieces of the room. Half a picture would only confuse.</summary>
        static readonly HashSet<int> Not = new HashSet<int>(new[] { 0x01, 0x05, 0x10, 0x20, 0x25, 0x2B, 0x2C, 0x2D, 0x30, 0x43, 0x45, 0x70, 0xA9, 0xC0 }.Select(i => 0x600 | i)
            .Concat(new[] { 0x03, 0x06, 0x07, 0x08, 0x0B, 0x15, 0x16, 0x1D, 0x23, 0x29, 0x2D, 0x34, 0x35, 0x36, 0x38, 0x3A, 0x3E, 0x46, 0x49, 0x52 }.Select(i => 0x700 | i))
            .Concat(new[] { 0x01, 0x02, 0x17, 0x35, 0x3A }.Select(i => 0x300 | i)));

        static byte[] Rom { get { return ROM.Instance.romData; } }
        static int U16(int at) { return BitConverter.ToUInt16(Rom, at); }
        static int I32(int at) { return BitConverter.ToInt32(Rom, at); }
        static bool Points(int p) { return p >= 0x08000100 && p < 0x08000000 + Rom.Length - 16; }
        static int To(int p) { if (!Points(p)) throw new InvalidDataException(); return p - 0x08000000; }

        static readonly Dictionary<string, Bitmap> known = new Dictionary<string, Bitmap>();
        static string rom; // whose pictures these are

        /// <summary>The picture, or null if it has none, such as something that only works in the background.</summary>
        public static Bitmap Of(ObjectData o, Color[] room)
        {
            if (rom != ROM.Instance.path) { known.Clear(); rom = ROM.Instance.path; }
            var key = (o.objectType & 15) + ":" + o.objectId + ":" + o.d1item + ":" + room[6 * 16 + 5].ToArgb();
            Bitmap found;
            if (known.TryGetValue(key, out found)) return found;
            try { found = Make(o.objectType & 15, o.objectId, o.d1item, room); }
            catch (Exception e) { if (!(e is InvalidDataException || e is ArgumentException || e is IndexOutOfRangeException || e is IOException)) throw; }
            return known[key] = found;
        }

        static Bitmap Make(int type, int id, int kind, Color[] room)
        {
            if (Not.Contains(type << 8 | id)) return null;
            int at, gfx, how, colors, sprite; // how: 0 tiles of its own, 1 tiles that change with each picture, 2 tiles that are always loaded
            if (type == 3)
            {
                at = EnemyList + id * 16;
                if (U16(at) == 0xFFFF) at = To(I32(at + 4)) + kind * 16;
                gfx = U16(at); how = (gfx & 0x8000) != 0 ? 2 : (gfx & 0x4000) != 0 ? 1 : 0; gfx &= 0x3FF;
                colors = U16(at + 2); sprite = U16(at + 8) & 0x3FF;
            }
            else
            {
                at = (type == 6 ? ObjectList : PersonList) + id * 8;
                int form = Rom[at] & 3;
                if (form == 0) return null;
                if (form > 1) at = To(I32(at + 4)) + kind * 8;
                gfx = U16(at + 2) & 0x3FF; how = U16(at + 2) >> 10 & 3;
                colors = U16(at + 4) & 0x3FF; sprite = U16(at + 6) & 0x3FF;
            }
            if (sprite == 0 || sprite >= Most) return null;
            at = Sprites + sprite * 16;
            int moves = I32(at), frames = I32(at + 4), pictures = I32(at + 8);
            // Most objects have a picture for each kind of them. People look down in their third one.
            int layout = -1;
            foreach (var move in type == 7 ? new[] { 2, 0 } : type == 6 ? new[] { kind, 0 } : new[] { 0 })
            {
                if (!Points(moves) || !Points(I32(To(moves) + move * 4))) continue;
                int f = Rom[To(I32(To(moves) + move * 4))];
                if (Objects(sprite, f) == 0) continue;
                layout = f;
                break;
            }
            if (layout < 0) return null;

            byte[] tiles;
            if (how == 2) tiles = Always();
            else if (how == 1 || Points(frames) && Points(pictures) && gfx == 0)
            {
                int f = To(frames) + layout * 4;
                tiles = Cut(To(pictures) + U16(f + 2) * 32, Rom[f] * 32);
                gfx = 0;
            }
            else if (gfx == 0) return null; // it takes them from somewhere else
            else
            {
                int data = I32(Tiles + gfx * 4), from = Graphics + (data & 0xFFFFFC);
                tiles = (data & 1) != 0 ? Unpacked(from) : Cut(from, Math.Max(1, data >> 24 & 0x7F) * 0x200);
                gfx = 0;
            }
            return Draw(sprite, layout, tiles, gfx, Palette(colors, room));
        }

        static byte[] Cut(int at, int size) { var b = new byte[size]; Array.Copy(Rom, at, b, 0, Math.Min(size, Rom.Length - at)); return b; }

        static byte[] Unpacked(int at)
        {
            if (Rom[at] != 0x10) throw new InvalidDataException();
            var b = new byte[Rom[at + 1] | Rom[at + 2] << 8 | Rom[at + 3] << 16];
            var r = ROM.Instance.reader;
            r.SetPosition(at);
            using (var to = new MemoryStream(b)) DataHelper.Lz77Decompress(r, to);
            return b;
        }

        /// <summary>The tiles that the game keeps loaded while Link walks around.</summary>
        static byte[] Always()
        {
            var b = new byte[0x4000];
            foreach (var part in new[] { new[] { 0x1D7E0, 0, 0x2000 }, new[] { 0x1EFE0, 0x1800, 0x100 }, new[] { 0x1F280, 0x1AA0, 0x80 }, new[] { 0x215E0, 0x2000, 0x1C0 } })
                Array.Copy(Rom, Graphics + part[0], b, part[1], part[2]);
            return b;
        }

        static Color[] Palette(int number, Color[] room)
        {
            var c = new Color[256];
            int at = number <= 5 ? Graphics : number >= 0x16 ? Graphics + (I32(Colors + (number - 0x16) * 4) & 0xFFFFFF) : -1;
            int first = number <= 5 ? number : 0;
            for (int i = 0; i < c.Length; i++)
            {
                if (at < 0) { c[i] = room[((number - 6) * 16 + i) % room.Length]; continue; } // the colors of the room
                int from = at + (first * 16 + i) * 2, v = U16(from);
                c[i] = Color.FromArgb((v & 31) << 3, (v >> 5 & 31) << 3, (v >> 10 & 31) << 3);
            }
            return c;
        }

        static int LayoutOf(int sprite, int number)
        {
            return Layouts + I32(Layouts + I32(Layouts + sprite * 4) + number * 4);
        }

        static int Objects(int sprite, int number)
        {
            int at = LayoutOf(sprite, number);
            return at <= Layouts || at >= Rom.Length || Rom[at] > 64 ? 0 : Rom[at];
        }

        static readonly Size[,] Sizes =
        {
            { new Size(8, 8), new Size(16, 16), new Size(32, 32), new Size(64, 64) },
            { new Size(16, 8), new Size(32, 8), new Size(32, 16), new Size(64, 32) },
            { new Size(8, 16), new Size(8, 32), new Size(16, 32), new Size(32, 64) }
        };

        static Bitmap Draw(int sprite, int layout, byte[] tiles, int first, Color[] colors)
        {
            int at = LayoutOf(sprite, layout), count = Rom[at++];
            const int side = 256;
            var common = Palette(0, colors);
            using (var all = new Bitmap(side, side))
            {
                int left = side, top = side, right = 0, bottom = 0;
                for (int n = count - 1; n >= 0; n--) // the first one lies on top
                {
                    int p = at + n * 5, look = Rom[p + 2], more = U16(p + 3), shape = look >> 6;
                    if (shape == 3) continue;
                    var size = Sizes[shape, look >> 4 & 3];
                    int x0 = (sbyte)Rom[p] + side / 2, y0 = (sbyte)Rom[p + 1] + side / 2, tile = first + (more & 0x3FF), set = more >> 12;
                    for (int y = 0; y < size.Height; y++)
                        for (int x = 0; x < size.Width; x++)
                        {
                            int sx = (look & 4) != 0 ? size.Width - 1 - x : x, sy = (look & 8) != 0 ? size.Height - 1 - y : y;
                            int from = (tile + sy / 8 * (size.Width / 8) + sx / 8) * 32 + sy % 8 * 4 + sx % 8 / 2;
                            if (from >= tiles.Length) continue;
                            int dot = tiles[from] >> (sx % 2 * 4) & 15;
                            int tx = x0 + x, ty = y0 + y;
                            if (dot == 0 || tx < 0 || ty < 0 || tx >= side || ty >= side) continue;
                            all.SetPixel(tx, ty, Color.FromArgb(255, ((look & 1) != 0 ? common : colors)[set * 16 + dot]));
                            left = Math.Min(left, tx); top = Math.Min(top, ty); right = Math.Max(right, tx + 1); bottom = Math.Max(bottom, ty + 1);
                        }
                }
                return right <= left ? null : all.Clone(new Rectangle(left, top, right - left, bottom - top), all.PixelFormat);
            }
        }
    }
}
