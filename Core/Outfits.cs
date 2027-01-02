using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;

namespace MinishMaker.Core
{
    /// <summary>One of Link's outfits: his clothes, his hat and the parachute that it becomes. It has colors, drawings, or both.</summary>
    public class Outfit
    {
        public int Number;       // 1 to 255. The save remembers it, so it never changes
        public string Name = "";
        public int[] Colors;     // 16 as the game keeps them, or null for those of his own outfit. Outfits.Own in place of one is Link's
        public bool Bare;        // without a hat. It still comes out when he glides
        /// <summary>What is drawn anew, by tile: 64 digits each. From Outfits.Hat on they are those of the parachute.</summary>
        public SortedDictionary<int, string> Tiles = new SortedDictionary<int, string>();
    }

    /// <summary>
    /// Link's outfits. A cutscene, the start and the hat put them on. Lines of World.txt: outfit|NUMBER|NAME|colors=64 digits, and
    /// perhaps |hat=no, and wear|NUMBER|FIRST|PIXELS, like the lines tiles|link|... (see Figures.cs). tools/hack/outfits.py in the game's source reads them for a normal build and
    /// src/hackOutfits.c there shows them, so change all three.
    /// </summary>
    public static class Outfits
    {
        public const int Hat = 0x8000, Keep = 0xFFFF, Own = 0x8000, FirstReady = 201;
        const string HatKey = "hat-glider-", ChuteKey = "chute-";

        /// <summary>The outfits that every world has. A line of World.txt with the same number takes the place of one. They must be the same as READY in
        /// tools/hack/outfits.py: number, name, whether he has a hat, and colors by place: 1 and 2 the boots, 3 to 5 the cloth from dark to light, 7 the sleeves.</summary>
        public static List<Outfit> Ready()
        {
            return new List<Outfit>
            {
                Made(201, "Blue", true, 3, 0x3921, 4, 0x5642, 5, 0x6F04, 7, 0x7FD6),
                Made(202, "Pink", true, 3, 0x2C92, 4, 0x4919, 5, 0x66DF, 7, 0x777F),
                Made(203, "Black", true, 3, 0x1062, 4, 0x1CC5, 5, 0x316A, 7, 0x5AD5),
                Made(204, "White", true, 3, 0x5E31, 4, 0x6F39, 5, 0x7FDE, 7, 0x7F9B),
                Made(205, "Green, no hat", false),
                Made(206, "Plain clothes", false, 1, 0x196F, 2, 0x0CA8, 3, 0x10CB, 4, 0x1932, 5, 0x2A18, 7, 0x5F9E),
            };
        }

        static Outfit Made(int number, string name, bool hat, params int[] colors)
        {
            var o = new Outfit { Number = number, Name = name, Bare = !hat };
            if (colors.Length > 0) o.Colors = Enumerable.Repeat(Own, 16).ToArray();
            for (int i = 0; i < colors.Length; i += 2) o.Colors[colors[i]] = colors[i + 1];
            return o;
        }

        static Outfit AsItCame(int number) { return Ready().FirstOrDefault(o => o.Number == number); }

        public static bool IsReady(Outfit o) { return AsItCame(o.Number) != null; }

        static bool Same(Outfit a, Outfit b)
        {
            return b != null && a.Name == b.Name && a.Bare == b.Bare && (a.Colors == null ? b.Colors == null : b.Colors != null && a.Colors.SequenceEqual(b.Colors)) && a.Tiles.SequenceEqual(b.Tiles);
        }

        /// <summary>Whether a ready outfit was changed.</summary>
        public static bool IsChanged(Outfit o) { return !Same(o, AsItCame(o.Number)); }

        static void Put(WorldLayout world, Outfit o)
        {
            world.Outfits.RemoveAll(w => w.Number == o.Number);
            int at = world.Outfits.FindIndex(w => w.Number > o.Number);
            world.Outfits.Insert(at < 0 ? world.Outfits.Count : at, o);
        }

        /// <summary>The number of the outfit that the Sprites tab shows and draws on, or 0 for his own.</summary>
        public static int Shown;

        internal static Outfit On(WorldLayout world) { return Shown == 0 || world == null ? null : Find(world, Shown); }
        public static Outfit Find(WorldLayout world, int number) { return world.Outfits.FirstOrDefault(o => o.Number == number); }

        /// <summary>The number that a setting names, or 0 for his own outfit.</summary>
        public static int Number(WorldLayout world, string setting)
        {
            int n;
            return int.TryParse(setting, NumberStyles.None, CultureInfo.InvariantCulture, out n) && Find(world, n) != null ? n : 0;
        }

        public static Outfit Add(WorldLayout world, string name, Outfit like)
        {
            int n = world.Outfits.Where(o => o.Number < FirstReady).Select(o => o.Number).DefaultIfEmpty(0).Max() + 1;
            if (n >= FirstReady) n = Enumerable.Range(1, 255).First(i => Find(world, i) == null);
            var made = new Outfit { Number = n, Name = name };
            if (like != null)
            {
                made.Bare = like.Bare;
                made.Colors = like.Colors == null ? null : (int[])like.Colors.Clone();
                foreach (var t in like.Tiles) made.Tiles[t.Key] = t.Value;
            }
            Put(world, made);
            return made;
        }

        /// <summary>Takes an outfit away. Whoever put it on gives Link his own instead. One that every world has is as it came again.</summary>
        public static void Remove(WorldLayout world, int number)
        {
            if (AsItCame(number) != null) { Put(world, AsItCame(number)); return; }
            var n = number.ToString(CultureInfo.InvariantCulture);
            world.Outfits.RemoveAll(o => o.Number == number);
            foreach (var s in world.Scenes.SelectMany(s => s.Steps).Where(s => s.What == "clothes" && s.Set["outfit"] == n)) s.Set["outfit"] = "";
            if (world.StartOutfit == n) world.StartOutfit = "";
            if (world.CapOutfit == n) world.CapOutfit = "";
        }

        // ---- colors

        /// <summary>The darkest green of the parachute isn't one of Link's colors, so it comes from the darkest of the clothes. As in hackOutfits.c.</summary>
        static int[] HatColors(Outfit o, int[] hat, byte[] game)
        {
            var c = Full(o, game);
            int dark = c[3];
            c[2] = dark == hat[3] ? hat[2] : (dark & 31) * 5 >> 3 | ((dark >> 5 & 31) * 5 >> 3) << 5 | ((dark >> 10 & 31) * 5 >> 3) << 10;
            return c;
        }

        static int[] Read(int at, byte[] game) { return Enumerable.Range(0, 16).Select(i => game[at + i * 2] | game[at + i * 2 + 1] << 8).ToArray(); }

        static int Place { get { return Figures.All.First(f => f.Group == "Link").Sets[0].At; } }

        /// <summary>The colors of an outfit that has some, with Link's own where it has none.</summary>
        static int[] Full(Outfit o, byte[] game) { var own = Read(Place, game); return o.Colors.Select((c, i) => (c & Own) != 0 ? own[i] : c).ToArray(); }

        internal static Color[] ColorsOf(Outfit o, byte[] game) { return Shades(Full(o, game)); }

        static Color[] Shades(int[] colors) { return colors.Select(c => Color.FromArgb(Eight(c), Eight(c >> 5), Eight(c >> 10))).ToArray(); }
        static int Eight(int c) { return (c & 31) << 3 | (c & 31) >> 2; }
        static int Fifteen(Color c) { return c.R >> 3 | c.G >> 3 << 5 | c.B >> 3 << 10; }

        internal static Color[] HatColors(Sprite s, WorldLayout world, byte[] game)
        {
            var o = On(world);
            return o == null || o.Colors == null ? null : Shades(s.Key.StartsWith(ChuteKey, StringComparison.Ordinal) ? Full(o, game) : HatColors(o, Read(s.Colors, game), game));
        }

        /// <summary>Gives one color of an outfit, or several. Link's own are where the game keeps them.</summary>
        public static void Dye(Outfit o, int own, byte[] game, params KeyValuePair<int, Color>[] colors)
        {
            if (o.Colors == null) o.Colors = Read(own, game);
            foreach (var c in colors) o.Colors[c.Key] = Fifteen(c.Value);
            if (Full(o, game).SequenceEqual(Read(own, game))) o.Colors = null;
        }

        /// <summary>The four greens of Link's clothes and hat in another color: dark, middle, the color itself, and pale.</summary>
        public static KeyValuePair<int, Color>[] Cloth(Color c)
        {
            Func<double, Color> dark = f => Color.FromArgb((int)(c.R * f), (int)(c.G * f), (int)(c.B * f));
            Func<int, int> pale = v => v + (255 - v) * 6 / 10;
            return new[] { new KeyValuePair<int, Color>(3, dark(.48)), new KeyValuePair<int, Color>(4, dark(.72)), new KeyValuePair<int, Color>(5, c), new KeyValuePair<int, Color>(7, Color.FromArgb(pale(c.R), pale(c.G), pale(c.B))) };
        }

        // ---- the parachute, a sheet of its own

        /// <summary>The parachute: pictures of the original chute, which are among Link's own, or the drawn hat, which is apart.</summary>
        public static bool IsHat(Sprite s) { return s.Figure == null && (s.Key.StartsWith(ChuteKey, StringComparison.Ordinal) || s.Key.StartsWith(HatKey, StringComparison.Ordinal) && s.W == 64 && s.H == 32); }

        /// <summary>The 8x8 tiles of such a picture: the number that an outfit has them under, and where they are in the picture, in tiles.</summary>
        static IEnumerable<int[]> Parts(Sprite s)
        {
            if (s.Key.StartsWith(ChuteKey, StringComparison.Ordinal))
                return s.Pieces.SelectMany(p => Enumerable.Range(0, p[2] * p[3]).Select(t => new[] { (p[4] - Figures.Start("link")) / 32 + t, p[0] + t % p[2], p[1] + t / p[2] }));
            int first = Hat + int.Parse(s.Key.Substring(HatKey.Length), CultureInfo.InvariantCulture) * 32;
            return Enumerable.Range(0, 32).Select(t => new[] { first + t, t % 8, t / 8 });
        }

        static string Tile(Sprite s, string pixels, int[] part) { return string.Concat(Enumerable.Range(0, 8).Select(y => pixels.Substring((part[2] * 8 + y) * s.W + part[1] * 8, 8))); }

        internal static bool HatChanged(Sprite s, Outfit o) { return Parts(s).Any(p => o.Tiles.ContainsKey(p[0])); }

        /// <summary>The picture in an outfit, over what it is without one.</summary>
        internal static string HatPixels(Sprite s, Outfit o, string plain)
        {
            var px = plain.ToCharArray();
            foreach (var p in Parts(s))
            {
                string own;
                if (o.Tiles.TryGetValue(p[0], out own))
                    for (int i = 0; i < 64; i++) px[(p[2] * 8 + i / 8) * s.W + p[1] * 8 + i % 8] = own[i];
            }
            return new string(px);
        }

        internal static void SetHat(Sprite s, Outfit o, string pixels, string plain)
        {
            foreach (var p in Parts(s))
                if (pixels == null || Tile(s, pixels, p) == Tile(s, plain, p)) o.Tiles.Remove(p[0]);
                else o.Tiles[p[0]] = Tile(s, pixels, p).ToUpperInvariant();
        }

        // ---- the world and the game

        /// <summary>Tiles that follow each other: the first one, and their pixels.</summary>
        static IEnumerable<KeyValuePair<int, List<string>>> Runs(Outfit o)
        {
            var run = new KeyValuePair<int, List<string>>(-1, null);
            foreach (var t in o.Tiles)
            {
                if (run.Value != null && t.Key != run.Key + run.Value.Count) { yield return run; run = new KeyValuePair<int, List<string>>(-1, null); }
                if (run.Value == null) run = new KeyValuePair<int, List<string>>(t.Key, new List<string>());
                run.Value.Add(t.Value);
            }
            if (run.Value != null) yield return run;
        }

        internal static IEnumerable<string> Lines(WorldLayout world, Func<string, string> clean)
        {
            foreach (var o in world.Outfits.Where(IsChanged))
            {
                yield return "outfit|" + o.Number + "|" + clean(o.Name) + (o.Colors == null ? "" : "|colors=" + string.Concat(o.Colors.Select(c => c.ToString("X4")))) + (o.Bare ? "|hat=no" : "");
                foreach (var r in Runs(o)) yield return "wear|" + o.Number + "|" + r.Key + "|" + string.Concat(r.Value);
            }
        }

        internal static void Parse(string[] p, WorldLayout world)
        {
            int n = int.Parse(p[1], CultureInfo.InvariantCulture);
            if (p[0] == "outfit")
            {
                var set = WorldLayout.Settings.Read(p.Skip(3));
                var colors = set["colors"];
                Put(world, new Outfit { Number = n, Name = p[2], Bare = set["hat"] == "no", Colors = colors.Length == 64 && colors.All(Uri.IsHexDigit) ? Enumerable.Range(0, 16).Select(i => Convert.ToInt32(colors.Substring(i * 4, 4), 16)).ToArray() : null });
                return;
            }
            var o = Find(world, n);
            if (o == null || !p[3].All(Uri.IsHexDigit)) return;
            int first = int.Parse(p[2], CultureInfo.InvariantCulture);
            for (int i = 0; i + 64 <= p[3].Length; i += 64) o.Tiles[first + i / 64] = p[3].Substring(i, 64).ToUpperInvariant();
        }

        /// <summary>The outfits for the game, see hackOutfits.h. Gives where their list is.</summary>
        internal static uint Write(WorldLayout world, Bytes o, Func<uint> at)
        {
            var rows = new List<uint[]>();
            foreach (var fit in world.Outfits.Where(f => f.Number > 0 && f.Number < 256).OrderBy(f => f.Number))
            {
                uint colors = 0, tiles = 0;
                if (fit.Colors != null) { colors = at(); o.U16(fit.Colors); }
                var runs = Runs(fit).Select(r =>
                {
                    uint from = at();
                    o.Raw(r.Value.SelectMany(t => Enumerable.Range(0, 32).Select(i => Convert.ToByte(t.Substring(i * 2 + 1, 1) + t.Substring(i * 2, 1), 16))).ToArray());
                    return new[] { (uint)(r.Key | r.Value.Count << 16), from };
                }).ToList();
                if (runs.Count > 0) { tiles = at(); foreach (var r in runs) o.U32(r); }
                var name = new string(fit.Name.Where(c => c >= ' ' && c <= '~').Take(24).ToArray()); // as in outfits.py
                uint called = at();
                o.Raw(System.Text.Encoding.ASCII.GetBytes((name == "" ? "Outfit " + fit.Number : name) + "\0"));
                rows.Add(new[] { (uint)(fit.Number | (fit.Bare ? 0x100 : 0) | runs.Count << 16), colors, tiles, called });
            }
            uint list = at();
            foreach (var r in rows) o.U32(r);
            o.U32(0, 0, 0, 0);
            return list;
        }
    }
}
