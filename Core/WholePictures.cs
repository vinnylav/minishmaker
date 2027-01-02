using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace MinishMaker.Core
{
    /// <summary>
    /// Large pictures that bring their own colors, for the title screen. Such a sprite is of the kind "whole", with one piece: where its tiles are, bits for a
    /// pixel, the number before that of its first color, how many colors it can have, and how many sets of colors take turns.
    /// In the world it is one text: four hexadecimal digits for each color as the game keeps it, a colon, and a character for each pixel (see Sprites.Digit).
    /// World.txt has it smaller: title|KEY|DATA, base64 of the deflated number of colors, colors (2 bytes each) and pixels. tools/hack/title.py in the game's
    /// source does the same as Put and Unpack, so change both.
    /// </summary>
    public static class WholePictures
    {
        const int Between = 224; // tiles of the light rays that fit between the maps, as in hackTitle.c

        public static bool Is(Sprite s) { return s.Kind == "whole"; }
        public static bool IsValue(string v) { return v.IndexOf(':') >= 0; }
        public static int Most(Sprite s) { return s.Pieces[0][3]; }

        static string Value(IEnumerable<int> colors, string pixels) { return string.Concat(colors.Select(c => c.ToString("X4"))) + ":" + pixels; }

        static List<int> ColorNumbers(string value)
        {
            int end = value.IndexOf(':');
            return Enumerable.Range(0, Math.Max(0, end) / 4).Select(i => int.Parse(value.Substring(i * 4, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture)).ToList();
        }

        public static string PixelsOf(string value) { return value.Substring(value.IndexOf(':') + 1); }

        /// <summary>The colors, with the see-through one first.</summary>
        public static Color[] ColorsOf(string value)
        {
            return new[] { Color.FromArgb(0, 0, 0) }.Concat(ColorNumbers(value).Select(c => Color.FromArgb(Full(c), Full(c >> 5), Full(c >> 10)))).ToArray();
        }

        static int Full(int c) { return (c & 31) << 3 | (c & 31) >> 2; }
        static int Number(Color c) { return Five(c.R) | Five(c.G) << 5 | Five(c.B) << 10; }
        static int Five(int c) { return (c * 31 + 127) / 255; }
        static int Light(int c) { return (c & 31) * 299 + (c >> 5 & 31) * 587 + (c >> 10 & 31) * 114; }

        public static bool Fits(Sprite s, string value)
        {
            int end = value == null ? -1 : value.IndexOf(':');
            if (end < 4 || end % 4 != 0 || end / 4 > Most(s) || value.Length - end - 1 != s.W * s.H) return false;
            for (int i = 0; i < end; i++) if (!Uri.IsHexDigit(value[i])) return false;
            for (int i = end + 1; i < value.Length; i++) { int n = Sprites.Value(value[i]); if (n < 0 || n > end / 4) return false; }
            return true;
        }

        public static string WithPixels(string value, string pixels) { return Value(ColorNumbers(value), pixels); }

        public static string WithColor(string value, int n, Color color)
        {
            var colors = ColorNumbers(value);
            colors[n - 1] = Number(color);
            return Value(colors, PixelsOf(value));
        }

        // ---- World.txt

        public static string Pack(string value)
        {
            var colors = ColorNumbers(value);
            var bytes = new List<byte> { (byte)colors.Count };
            foreach (int c in colors) { bytes.Add((byte)c); bytes.Add((byte)(c >> 8)); }
            bytes.AddRange(PixelsOf(value).Select(c => (byte)Sprites.Value(c)));
            using (var to = new MemoryStream())
            {
                using (var d = new DeflateStream(to, CompressionMode.Compress, true)) d.Write(bytes.ToArray(), 0, bytes.Count);
                return Convert.ToBase64String(to.ToArray());
            }
        }

        /// <summary>Null if this is not such a picture.</summary>
        public static string Unpack(string data)
        {
            try
            {
                using (var to = new MemoryStream())
                {
                    using (var d = new DeflateStream(new MemoryStream(Convert.FromBase64String(data.Trim())), CompressionMode.Decompress)) d.CopyTo(to);
                    var b = to.ToArray();
                    var pixels = new StringBuilder(b.Length);
                    for (int i = 1 + b[0] * 2; i < b.Length; i++) pixels.Append(Sprites.Digit(b[i]));
                    return Value(Enumerable.Range(0, b[0]).Select(i => b[1 + i * 2] | b[2 + i * 2] << 8), pixels.ToString());
                }
            }
            catch (Exception e)
            {
                if (e is FormatException || e is InvalidDataException || e is IndexOutOfRangeException || e is IOException) return null;
                throw;
            }
        }

        // ---- the ready-made game

        static int PixelAt(Sprite s, int i) { int wide = s.W / 8, t = i / 64; return (t / wide * 8 + i % 64 / 8) * s.W + t % wide * 8 + i % 8; }

        public static string Original(Sprite s, byte[] game)
        {
            var p = s.Pieces[0];
            var px = new char[s.W * s.H];
            for (int i = 0; i < px.Length; i++)
            {
                int n = p[1] == 8 ? game[p[0] + i] : game[p[0] + i / 2] >> i % 2 * 4 & 15;
                px[PixelAt(s, i)] = Sprites.Digit(n == 0 ? 0 : n - p[2]);
            }
            var colors = Enumerable.Range(1, p[3]).Select(n => game[s.Colors + n * 2] | game[s.Colors + n * 2 + 1] << 8).ToList();
            while (colors.Count > 1 && colors[colors.Count - 1] == 0) colors.RemoveAt(colors.Count - 1);
            return Value(colors, new string(px));
        }

        public static void Put(Sprite s, string value, byte[] game)
        {
            if (value == Original(s, game)) return; // the rays have sets of their own there
            var p = s.Pieces[0];
            var px = PixelsOf(value);
            var colors = ColorNumbers(value);
            for (int i = 0; i < px.Length; i++)
            {
                int n = Sprites.Value(px[PixelAt(s, i)]);
                if (n > 0) n += p[2];
                if (p[1] == 8) game[p[0] + i] = (byte)n;
                else game[p[0] + i / 2] = (byte)(i % 2 == 0 ? n : game[p[0] + i / 2] | n << 4);
            }
            for (int step = 0; step < p[4]; step++)
                for (int i = 0; i < p[3]; i++)
                {
                    // In each group of four, every color goes one place on, so neighboring shades shimmer.
                    int first = i / 4 * 4, c = i < colors.Count ? colors[first + (i - first + step) % Math.Min(4, colors.Count - first)] : 0;
                    game[s.Colors + step * 32 + i * 2 + 2] = (byte)c;
                    game[s.Colors + step * 32 + i * 2 + 3] = (byte)(c >> 8);
                }
        }

        static int Filled(Sprite s, string value)
        {
            var px = PixelsOf(value);
            return Enumerable.Range(0, px.Length / 64).Count(t => Enumerable.Range(t * 64, 64).Any(i => px[PixelAt(s, i)] != '0'));
        }

        /// <summary>What the game leaves out, because it has only so many tiles for the sword and the light rays, or "".</summary>
        public static string Crowded(WorldLayout world, byte[] game)
        {
            Sprite sword = Sprites.Find("title-sword"), rays = Sprites.Find("title-rays");
            if (sword == null || rays == null || !Sprites.Changed(sword, world) && !Sprites.Changed(rays, world)) return "";
            int a = Filled(sword, Sprites.Full(sword, world, game)), b = Filled(rays, Sprites.Full(rays, world, game)), room = Between + 2 * (255 - Math.Min(a, 255));
            return (a > 255 ? "The sword of the title screen fills " + a + " squares of 8 x 8, and the game shows only 255 of them. " : "")
                + (b > room ? "The light rays of the title screen fill " + b + " squares of 8 x 8, and the game shows only " + room + " of them. " : "");
        }

        // ---- picture files

        /// <summary>The picture with the colors that it has in the file. If they are more than the game has room for, near ones are joined.</summary>
        public static string FromDots(Sprite s, Func<int, int, Color> dot, out int joined)
        {
            var px = new int[s.W * s.H]; // -1 is see-through
            for (int i = 0; i < px.Length; i++) { var c = dot(i % s.W, i / s.W); px[i] = c.A < 128 ? -1 : Number(c); }
            var counts = px.Where(c => c >= 0).GroupBy(c => c).ToDictionary(g => g.Key, g => g.Count());
            joined = counts.Count > Most(s) ? counts.Count : 0;
            var becomes = joined > 0 ? Join(counts, Most(s)) : counts.Keys.ToDictionary(c => c, c => c);
            var colors = becomes.Values.Distinct().OrderBy(Light).ThenBy(c => c).ToList();
            if (colors.Count == 0) colors.Add(0);
            var number = colors.Select((c, i) => new { c, i }).ToDictionary(q => q.c, q => q.i + 1);
            return Value(colors, new string(px.Select(c => Sprites.Digit(c < 0 ? 0 : number[becomes[c]])).ToArray()));
        }

        /// <summary>Median cut: splits the widest group of colors until there are enough groups, and each becomes its average.</summary>
        static Dictionary<int, int> Join(Dictionary<int, int> counts, int most)
        {
            Func<int, int, int> part = (c, k) => c >> 5 * k & 31;
            Func<List<int>, int, int> width = (box, k) => box.Max(c => part(c, k)) - box.Min(c => part(c, k));
            var boxes = new List<List<int>> { counts.Keys.ToList() };
            while (boxes.Count < most)
            {
                var box = boxes.Where(b => b.Count > 1).OrderByDescending(b => Enumerable.Range(0, 3).Max(k => width(b, k)) * Math.Sqrt(b.Sum(c => counts[c]))).First();
                int by = Enumerable.Range(0, 3).OrderByDescending(k => width(box, k)).First(), half = box.Sum(c => counts[c]) / 2, sum = 0, cut = 0;
                box = box.OrderBy(c => part(c, by)).ToList();
                boxes.RemoveAll(b => b.Count == box.Count && b.Contains(box[0]));
                while (cut < box.Count - 1 && (cut == 0 || sum < half)) sum += counts[box[cut++]];
                boxes.Add(box.Take(cut).ToList());
                boxes.Add(box.Skip(cut).ToList());
            }
            var to = new Dictionary<int, int>();
            foreach (var box in boxes)
            {
                double all = box.Sum(c => counts[c]);
                int mean = Enumerable.Range(0, 3).Sum(k => (int)Math.Round(box.Sum(c => (double)part(c, k) * counts[c]) / all) << 5 * k);
                foreach (int c in box) to[c] = mean;
            }
            return to;
        }
    }
}
