using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;

namespace MinishMaker.Core
{
    /// <summary>A picture of the game that can be drawn over: its place on a sheet, and where its pixels are in the ready-made game.</summary>
    public class Sprite
    {
        public SpriteSheet Sheet;
        public string Key, Name, Kind;
        public int W, H, X, Y;
        public int Colors;      // where its 16 colors are, or 0 for the greys of the lights
        public int[][] Pieces;  // the last number of each is where it is for tiles, else the first
        public string Item;     // the item of the Items tab that has this picture, or ""
        public Figure Figure;   // for a frame of Link, an enemy or a character: see Figures.cs
        public int Frame;
        public Sprite On(SpriteSheet sheet) { var s = (Sprite)MemberwiseClone(); s.Sheet = sheet; return s; }
        public Rectangle Place { get { return new Rectangle(X, Y, W, H); } }
    }

    public class SpriteSheet
    {
        public string Key, Name, Note;
        public int W, H;
        public Figure Figure;
        public List<Sprite> Sprites = new List<Sprite>();
    }

    /// <summary>
    /// The pictures of the game that the Sprites tab can change. play-base.txt lists them, and tools/hack/sprites.py in the game's source makes that list
    /// and explains the kinds. It also puts changed ones into a normal build, so change both. A changed one is a line in World.txt:
    /// sprite|KEY|PIXELS, a digit for each pixel, row by row.
    /// </summary>
    public static class Sprites
    {
        public static readonly List<SpriteSheet> Sheets = new List<SpriteSheet>();
        static readonly Dictionary<string, Sprite> byKey = new Dictionary<string, Sprite>();
        const int Rom = 0x8000000, Side = 6; // Side is GAUGE_SIDE
        static readonly int[][] Ramps = { new[] { 0, 6, 7, 8, 9 }, new[] { 0, 10, 11, 12, 14 }, new[] { 0, 1, 2, 3, 5 } };
        static readonly Color[] Greys = new[] { 0, 64, 128, 191, 255 }.Select(v => Color.FromArgb(v, v, v)).ToArray();

        static int Hex(string s) { return int.Parse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture) - Rom; }

        /// <summary>A line of play-base.txt that begins with "sheet" or "sprite".</summary>
        internal static void Read(string[] p)
        {
            if (p[0] == "sheet")
            {
                Sheets.Add(new SpriteSheet { Key = p[1], Name = p[2], Note = p[3], W = int.Parse(p[4]), H = int.Parse(p[5]) });
                return;
            }
            if (p[0] == "original") { first[p[1]] = p[2]; return; }
            if (p[0] == "added") { added.Add(p[1]); return; }
            bool tiles = p[8] == "tiles";
            var s = new Sprite
            {
                Sheet = Sheets[Sheets.Count - 1], Key = p[1], Name = p[2], W = int.Parse(p[3]), H = int.Parse(p[4]), X = int.Parse(p[5]), Y = int.Parse(p[6]),
                Colors = p[7] == "0" ? 0 : Hex(p[7]), Kind = p[8], Item = p[10],
                Pieces = p[9].Split(';').Select(q => q.Split(',')).Select(q => q.Select((v, i) => i == (tiles ? q.Length - 1 : 0) ? Hex(v) : int.Parse(v)).ToArray()).ToArray()
            };
            s.Sheet.Sprites.Add(s);
            byKey[s.Key] = s;
        }

        static readonly Dictionary<string, string> first = new Dictionary<string, string>(); // how the original game has it, where the ready-made game differs
        static readonly HashSet<string> added = new HashSet<string>();

        /// <summary>A picture that the original game doesn't have.</summary>
        public static bool IsAdded(Sprite s) { return s.Figure == null && added.Contains(s.Key); }

        /// <summary>The pixels that a picture has in the original game, or null if it came like that. Link, enemies and characters are in Figures.cs.</summary>
        static string First(Sprite s)
        {
            string px;
            if (!first.TryGetValue(s.Key, out px)) return null;
            if (WholePictures.Is(s)) px = WholePictures.Unpack(px);
            return Fits(s, px) ? px : null;
        }

        /// <summary>
        /// Puts pictures back to how the original game has them, or to how they came with MinishMaker. The original has none of those that were added, so they
        /// go back to how they came. On an outfit, what was drawn for it goes away, and it looks like Link's own.
        /// </summary>
        public static void Restore(IEnumerable<Sprite> pictures, bool original, WorldLayout world, byte[] game)
        {
            foreach (var s in pictures)
                if (s.Figure != null) Figures.Restore(s, original, world, game);
                else Set(s, world, original && !(Outfits.IsHat(s) && Outfits.On(world) != null) ? First(s) : null, game);
        }

        public static Sprite Find(string key) { Sprite s; return byKey.TryGetValue(key, out s) ? s : null; }

        /// <summary>The character of a pixel. Only pictures with many colors (WholePictures.cs) go beyond 15, with characters that no text has.</summary>
        public static char Digit(int n) { return n < 16 ? "0123456789ABCDEF"[n] : (char)(Many + n); }
        public static int Value(char c) { return c >= Many ? c - Many : c <= '9' ? c - '0' : (c | 32) - 'a' + 10; }
        const int Many = 0xE000;

        /// <summary>Whether these are digits for every pixel of the picture.</summary>
        public static bool Fits(Sprite s, string pixels)
        {
            if (WholePictures.Is(s)) return WholePictures.Fits(s, pixels);
            return pixels != null && pixels.Length == s.W * s.H && pixels.All(c => c >= '0' && c <= '9' || c >= 'a' && c <= 'f' || c >= 'A' && c <= 'F');
        }

        // ---- the ready-made game

        /// <summary>The picture as the game has it from the start.</summary>
        public static string Original(Sprite s, byte[] game)
        {
            if (WholePictures.Is(s)) return WholePictures.Original(s, game);
            var px = new int[s.W * s.H];
            if (s.Kind == "bytes")
                for (int i = 0; i < px.Length; i++) px[i] = game[s.Pieces[0][0] + i / s.W * s.Pieces[0][1] + i % s.W];
            else if (s.Kind == "tiles")
                foreach (var p in s.Pieces) Tiles(p[4], p[2], p[3], (x, y, at, high) => px[(p[1] * 8 + y) * s.W + p[0] * 8 + x] = Nibble(game, at, high));
            else if (s.Kind == "light")
                Tiles(s.Pieces[0][0], s.W / 8, s.H / 8, (x, y, at, high) => px[y * s.W + x] = Math.Max(0, Array.IndexOf(Ramps[0], Nibble(game, at, high))));
            else // the gauge: what the mark covers in the first picture is free in the last, and the other way around
                foreach (bool first in new[] { false, true })
                    Tiles(s.Pieces[0][0] + (first ? 0 : 2 * Side * s.W * s.H / 2), s.W / 8, s.H / 8, (x, y, at, high) => { if (x > 4 + Side == first) px[y * s.W + x] = Nibble(game, at, high); });
            return new string(px.Select(Digit).ToArray());
        }

        static int Nibble(byte[] game, int at, bool high) { return high ? game[at] >> 4 : game[at] & 15; }

        /// <summary>Goes over the pixels of tiles: x, y, the byte, and whether it is the upper half of it.</summary>
        static void Tiles(int at, int wide, int high, Action<int, int, int, bool> act)
        {
            for (int i = 0; i < wide * high * 64; i++)
                act(i / 64 % wide * 8 + i % 8, i / 64 / wide * 8 + i % 64 / 8, at + i / 2, i % 2 == 1);
        }

        static void Write(byte[] game, int at, int wide, int high, Func<int, int, int> color)
        {
            Tiles(at, wide, high, (x, y, b, upper) => game[b] = (byte)(upper ? game[b] & 15 | color(x, y) << 4 : game[b] & 0xF0 | color(x, y)));
        }

        static void Put(Sprite s, string pixels, byte[] game)
        {
            if (WholePictures.Is(s)) { WholePictures.Put(s, pixels, game); return; }
            var px = pixels.Select(Value).ToArray();
            if (s.Kind == "bytes")
                for (int i = 0; i < px.Length; i++) game[s.Pieces[0][0] + i / s.W * s.Pieces[0][1] + i % s.W] = (byte)px[i];
            else if (s.Kind == "tiles")
                foreach (var p in s.Pieces) Write(game, p[4], p[2], p[3], (x, y) => px[(p[1] * 8 + y) * s.W + p[0] * 8 + x]);
            else if (s.Kind == "light")
                for (int i = 0; i < Ramps.Length; i++) { var ramp = Ramps[i]; Write(game, s.Pieces[i][0], s.W / 8, s.H / 8, (x, y) => ramp[Math.Min(4, px[y * s.W + x])]); }
            else
                for (int n = 0; n <= 2 * Side; n++)
                {
                    int mark = 5 + n;
                    Write(game, s.Pieces[0][0] + n * s.W * s.H / 2, s.W / 8, s.H / 8, (x, y) =>
                    {
                        int c = px[y * s.W + x];
                        if (y < 1 || y > 6 || Math.Abs(x - mark) > 1) return c;
                        return x == mark && y > 1 && y < 6 ? 14 : c != 0 || x == mark ? 15 : 0;
                    });
                }
        }

        /// <summary>Puts the changed pictures of a world into a game made from the ready-made one.</summary>
        internal static void PutAll(WorldLayout world, byte[] game, List<string> notes)
        {
            var crowded = WholePictures.Crowded(world, game);
            if (crowded != "") notes.Add(crowded.Trim());
            foreach (var p in world.Sprites)
            {
                var s = Find(p.Key);
                if (s == null || !Fits(s, p.Value)) notes.Add("The changed picture \"" + p.Key + "\" doesn't fit this game, so it was left out.");
                else Put(s, p.Value, game);
            }
        }

        // ---- the world

        /// <summary>The picture in this world, changed or not.</summary>
        public static string Pixels(Sprite s, WorldLayout world, byte[] game)
        {
            byte[] rows;
            return Pixels(s, world, game, out rows);
        }

        /// <summary>Also gives the row of colors of each pixel, or null if the picture has only one.</summary>
        public static string Pixels(Sprite s, WorldLayout world, byte[] game, out byte[] rows)
        {
            if (s.Figure != null) return Figures.Pixels(s, world, game, out rows);
            rows = null;
            string p;
            if (WholePictures.Is(s)) return WholePictures.PixelsOf(Plain(s, world, game));
            if (Outfits.IsHat(s) && Outfits.On(world) != null) return Outfits.HatPixels(s, Outfits.On(world), Plain(s, world, game));
            var item = s.Item == "" ? null : world.ItemOf(s.Item);
            if (item != null && WorldLayout.IsPicture(item.Set["pixels"])) return item.Set["pixels"].ToUpperInvariant();
            return world.Sprites.TryGetValue(s.Key, out p) && Fits(s, p) ? p : Original(s, game);
        }

        /// <summary>The picture without an outfit.</summary>
        static string Plain(Sprite s, WorldLayout world, byte[] game)
        {
            string p;
            return world.Sprites.TryGetValue(s.Key, out p) && Fits(s, p) ? p : Original(s, game);
        }

        /// <summary>A picture that brings its own colors, with them.</summary>
        internal static string Full(Sprite s, WorldLayout world, byte[] game) { return Plain(s, world, game); }

        /// <summary>Whether the colors of this picture can be changed by themselves.</summary>
        public static bool HasOwnColors(Sprite s) { return WholePictures.Is(s); }

        public static void SetColor(Sprite s, int n, Color color, WorldLayout world, byte[] game) { Set(s, world, WholePictures.WithColor(Full(s, world, game), n, color), game); }

        public static bool Changed(Sprite s, WorldLayout world)
        {
            if (s.Figure != null) return Figures.Changed(s, world);
            if (Outfits.IsHat(s) && Outfits.On(world) != null) return Outfits.HatChanged(s, Outfits.On(world));
            return s.Item == "" ? world.Sprites.ContainsKey(s.Key) : world.ItemOf(s.Item) != null && WorldLayout.IsPicture(world.ItemOf(s.Item).Set["pixels"]);
        }

        /// <summary>Changes a picture, or puts the original back if it is null or the same. The picture of an item is that of the Items tab.</summary>
        public static void Set(Sprite s, WorldLayout world, string pixels, byte[] game)
        {
            if (s.Figure != null) { Figures.Set(new[] { new KeyValuePair<Sprite, string>(s, pixels) }, world, game); return; }
            if (Outfits.IsHat(s) && Outfits.On(world) != null) { Outfits.SetHat(s, Outfits.On(world), pixels, Plain(s, world, game)); return; }
            if (WholePictures.Is(s) && pixels != null && !WholePictures.IsValue(pixels)) pixels = WholePictures.WithPixels(Full(s, world, game), pixels);
            bool back = pixels == null || pixels == Original(s, game);
            if (s.Item == "") { if (back) world.Sprites.Remove(s.Key); else world.Sprites[s.Key] = pixels; return; }
            var item = world.ItemOf(s.Item);
            if (back && pixels != null && item != null && ItemColors(s, world) != GamePack.Colors[s.Item]) back = false; // the same digits, but in other colors
            if (back)
            {
                if (item == null) return;
                item.Set["pixels"] = item.Set["colors"] = "";
                if (!item.Set.Any) world.Items.Remove(item);
                return;
            }
            int colors = ItemColors(s, world);
            if (item == null) world.Items.Add(item = new WorldLayout.Item { Key = s.Item });
            item.Set["pixels"] = pixels;
            item.Set["colors"] = colors.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>Changes several at once. Gives how many pixels two frames wanted differently in a piece that they share.</summary>
        public static int SetAll(Dictionary<Sprite, string> pictures, WorldLayout world, byte[] game)
        {
            foreach (var p in pictures.Where(p => p.Key.Figure == null)) Set(p.Key, world, p.Value, game);
            return Figures.Set(pictures.Where(p => p.Key.Figure != null).ToList(), world, game);
        }

        static int ItemColors(Sprite s, WorldLayout world)
        {
            int n;
            var item = world.ItemOf(s.Item);
            return item != null && WorldLayout.IsPicture(item.Set["pixels"]) && int.TryParse(item.Set["colors"], out n) && WorldStory.ItemColorSets.Contains(n) ? n : GamePack.Colors[s.Item];
        }

        // ---- colors and picture files

        /// <summary>The colors of a picture. The first is see-through.</summary>
        public static Color[] ColorsOf(Sprite s, WorldLayout world, byte[] game)
        {
            if (s.Figure != null) return Figures.Row(s.Figure, 0, world, game);
            if (WholePictures.Is(s)) return WholePictures.ColorsOf(Full(s, world, game));
            if (s.Colors == 0) return Greys;
            var worn = Outfits.IsHat(s) ? Outfits.HatColors(s, world, game) : null;
            if (worn != null) return worn;
            int at = s.Colors + (s.Item == "" ? 0 : (ItemColors(s, world) - GamePack.Colors[s.Item]) * 32);
            return ColorsAt(at, game);
        }

        /// <summary>The colors of one row. Only a frame has more than row 0.</summary>
        public static Color[] ColorsOf(Sprite s, int row, WorldLayout world, byte[] game) { return s.Figure != null ? Figures.Row(s.Figure, row == 255 ? 0 : row, world, game) : ColorsOf(s, world, game); }

        internal static Color[] ColorsAt(int at, byte[] game)
        {
            return Enumerable.Range(0, 16).Select(i => game[at + i * 2] | game[at + i * 2 + 1] << 8).Select(c => Color.FromArgb(Five(c), Five(c >> 5), Five(c >> 10))).ToArray();
        }

        static int Five(int c) { return (c & 31) << 3 | (c & 31) >> 2; }

        static int Nearest(Color c, Color[] colors)
        {
            if (c.A < 128) return 0;
            return Enumerable.Range(1, colors.Length - 1).OrderBy(i => { int r = c.R - colors[i].R, g = c.G - colors[i].G, b = c.B - colors[i].B; return 3 * r * r + 4 * g * g + 2 * b * b; }).First();
        }

        static readonly int[] Spread = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };

        /// <summary>One of the five steps of a light, spread over the pixels so that soft edges stay soft. Black is see-through. As in build_lights.py.</summary>
        static int Grey(Color c, int x, int y)
        {
            double v = c.A < 128 ? 0 : (c.R * 299 + c.G * 587 + c.B * 114) / 1000 / 255.0;
            return Math.Min(4, (int)(v * 4 + (Spread[y % 4 * 4 + x % 4] + .5) / 16));
        }

        /// <summary>Draws a picture into ready pixels (see Lock), with its left upper corner at x and y.</summary>
        static void Draw(int[] to, int wide, int x, int y, Sprite s, string pixels, byte[] rows, Func<int, Color[]> colorsOf)
        {
            var known = new Dictionary<int, Color[]>();
            for (int i = 0; i < pixels.Length; i++)
            {
                int n = Value(pixels[i]), row = rows == null ? 0 : rows[i];
                Color[] colors;
                if (!known.TryGetValue(row, out colors)) known[row] = colors = colorsOf(row);
                to[(y + i / s.W) * wide + x + i % s.W] = n == 0 ? 0 : colors[Math.Min(n, colors.Length - 1)].ToArgb();
            }
        }

        /// <summary>A picture from ready pixels, each of them enlarged to a square.</summary>
        internal static Bitmap Made(int[] pixels, int w, int h, int times)
        {
            if (times > 1)
            {
                var large = new int[pixels.Length * times * times];
                for (int y = 0; y < h * times; y++)
                    for (int x = 0; x < w * times; x++) large[y * w * times + x] = pixels[y / times * w + x / times];
                pixels = large;
                w *= times;
                h *= times;
            }
            var b = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            var d = b.LockBits(new Rectangle(0, 0, w, h), System.Drawing.Imaging.ImageLockMode.WriteOnly, b.PixelFormat);
            Marshal.Copy(pixels, 0, d.Scan0, pixels.Length);
            b.UnlockBits(d);
            return b;
        }

        public static Bitmap Picture(Sprite s, string pixels, WorldLayout world, byte[] game, int times = 1)
        {
            var to = new int[s.W * s.H];
            byte[] rows;
            Pixels(s, world, game, out rows);
            Draw(to, s.W, 0, 0, s, pixels, rows, row => ColorsOf(s, row, world, game));
            return Made(to, s.W, s.H, times);
        }

        public static Bitmap Picture(SpriteSheet sheet, WorldLayout world, byte[] game, int times = 1)
        {
            var to = new int[sheet.W * sheet.H];
            foreach (var s in sheet.Sprites)
            {
                byte[] rows;
                var px = Pixels(s, world, game, out rows);
                Draw(to, sheet.W, s.X, s.Y, s, px, rows, row => ColorsOf(s, row, world, game));
            }
            return Made(to, sheet.W, sheet.H, times);
        }

        /// <summary>
        /// Reads a picture file: a whole sheet, or only the picked sprite. It can also be enlarged a whole number of times. Each pixel takes the nearest
        /// color that its sprite has, or brings its own color if the sprite takes them: joined says which ones had too many. Gives the sprites that look different now, with their new pixels, or null if the size doesn't fit.
        /// </summary>
        public static Dictionary<Sprite, string> FromFile(Bitmap file, SpriteSheet sheet, Sprite picked, WorldLayout world, byte[] game, out int outside, out string joined)
        {
            outside = 0;
            joined = "";
            bool all = Times(file, sheet.W, sheet.H), one = !all && picked != null && Times(file, picked.W, picked.H);
            int times = Math.Max(1, file.Width / (one ? picked.W : sheet.W));
            // A file can also stop earlier than the sheet, like the ones from before the sheet grew.
            if (!all && !one && (file.Width != sheet.W * times || file.Height > sheet.H * times || !sheet.Sprites.Any(s => (s.Y + s.H) * times <= file.Height))) return null;
            var found = new Dictionary<Sprite, string>();
            var dots = Read(file);
            int lost = 0;
            foreach (var s in one ? new List<Sprite> { picked } : sheet.Sprites.Where(s => (s.Y + s.H) * times <= file.Height))
            {
                byte[] rows;
                var nearest = new Dictionary<long, int>();
                int left = one ? 0 : s.X, top = one ? 0 : s.Y;
                if (WholePictures.Is(s))
                {
                    int many;
                    var value = WholePictures.FromDots(s, (x, y) => Color.FromArgb(dots[((top + y) * times + times / 2) * file.Width + (left + x) * times + times / 2]), out many);
                    if (SameLook(value, Full(s, world, game))) continue;
                    found[s] = value;
                    if (many > 0) joined += " \"" + s.Name + "\" had " + many + " colors and the game has room for " + WholePictures.Most(s) + ", so near ones were joined.";
                    continue;
                }
                var was = Pixels(s, world, game, out rows);
                var sets = (rows ?? new byte[1]).Distinct().ToDictionary(r => (int)r, r => ColorsOf(s, r, world, game));
                // A color that is there twice keeps the number that the pixel had.
                var now = new string(Enumerable.Range(0, s.W * s.H).Select(i =>
                {
                    var c = Color.FromArgb(dots[((top + i / s.W) * times + times / 2) * file.Width + (left + i % s.W) * times + times / 2]);
                    int old = Value(was[i]), row = rows == null ? 0 : rows[i], n;
                    var colors = sets[row];
                    if (row == 255) { if (c.A >= 128) lost++; return '0'; } // a frame has room only where its pieces are
                    if (colors == Greys) n = Grey(c, i % s.W, i / s.W);
                    else if (!nearest.TryGetValue((long)row << 32 | (uint)c.ToArgb(), out n)) nearest[(long)row << 32 | (uint)c.ToArgb()] = n = Nearest(c, colors);
                    return Digit(old > 0 && n > 0 && old < colors.Length && colors[old] == colors[n] ? old : n);
                }).ToArray());
                if (now != was) found[s] = now;
            }
            outside = lost;
            return found;
        }

        static bool SameLook(string a, string b)
        {
            Color[] x = WholePictures.ColorsOf(a), y = WholePictures.ColorsOf(b);
            string p = WholePictures.PixelsOf(a), q = WholePictures.PixelsOf(b);
            return Enumerable.Range(0, p.Length).All(i => (p[i] == '0') == (q[i] == '0') && (p[i] == '0' || x[Value(p[i])] == y[Value(q[i])]));
        }

        internal static int[] Read(Bitmap file)
        {
            var px = new int[file.Width * file.Height];
            var d = file.LockBits(new Rectangle(0, 0, file.Width, file.Height), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            for (int y = 0; y < file.Height; y++) Marshal.Copy(new IntPtr(d.Scan0.ToInt64() + (long)y * d.Stride), px, y * file.Width, file.Width);
            file.UnlockBits(d);
            return px;
        }

        static bool Times(Bitmap b, int w, int h) { return b.Width % w == 0 && b.Height % h == 0 && b.Width / w == b.Height / h; }
    }
}
