using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using MinishMaker.Core;

namespace MinishMaker.UI
{
    /// <summary>
    /// Trees for "Auto edges". A tree is four by four tiles on the top layer, with its trunk on the three lower rows of the bottom layer.
    /// Trees share a row or a column where they touch, and the game has tiles for each way that two or more of them lie over one place.
    /// Which tile that is, is learned from the original rooms: for every place under a tree, which parts of which trees cover it.
    /// There are two kinds, the pine and the round leafy tree, and each is learned by itself.
    /// In thick forest the game swaps crown tiles for ones with vines and glints of light. Those are learned as small patterns and strewn in the same way.
    /// Nothing extra is saved. Trees are found again by the middle of their crown.
    /// </summary>
    public class AutoTrees
    {
        public const int Size = 4, Step = 3;
        static readonly int[] Bases = { 0x80, 0x8C };             // where the crown of each kind begins in the list of top tiles
        static readonly string[][] TreeLooks = { new[] { "8770E4F3", "356CDC9F" }, new[] { "D54A0349" } }; // what the crown looks like, per kind
        static readonly int[] Reference = { 0, 3, 0xB };          // areas with many trees, for the ways of touching that an area never shows
        const int Trunk = 0xFFF0;                                  // the parts that stand on the bottom layer
        static readonly Dictionary<long, AutoTrees[]> areas = new Dictionary<long, AutoTrees[]>(); // by area and by the pictures that the room loads
        static ROM of;

        internal class Map { public int[] Up, Down; public int W; }
        /// <summary>A pattern of vines or light in the crowns: its tiles, what each stands in for, and how often the game shows it where it fits.</summary>
        internal class Decor { public Point[] At; public int[] Tiles; public HashSet<int>[] Over; public int Seen, Fits; }

        readonly int kind, at;
        readonly int[] core;                                       // the middle of the crown, which no other tree ever covers
        Dictionary<int, int> alias = new Dictionary<int, int>();   // tiles that stand in for a part of the middle
        readonly Dictionary<int, Dictionary<int, int>> top = new Dictionary<int, Dictionary<int, int>>(), bottom = new Dictionary<int, Dictionary<int, int>>(); // parts over a place, then tile
        readonly Dictionary<int, int> bestTop = new Dictionary<int, int>(), bestBottom = new Dictionary<int, int>();
        readonly bool[] topTile = new bool[AutoTiles.Count], bottomTile = new bool[AutoTiles.Count], extra = new bool[AutoTiles.Count], decorTile = new bool[AutoTiles.Count];
        internal readonly List<Decor> Decors = new List<Decor>();
        readonly AutoTiles ground;

        /// <summary>How many trees of the original rooms it learned from. 0 if this area has no such trees.</summary>
        public int Known { get; private set; }
        public bool Any { get { return Known > 0; } }
        /// <summary>What the tiles of a tree look like here, without their colors.</summary>
        public string Look { get; private set; }
        /// <summary>A tile to pick for drawing trees: the middle of a crown.</summary>
        public int Tile { get { return core[0]; } }
        /// <summary>True where the game mostly sets a row of trees one tile to the side of the row behind it, as in thick forest.</summary>
        public bool Staggered { get; private set; }
        /// <summary>0 for the pine, 1 for the round leafy tree.</summary>
        public int Kind { get { return kind; } }

        /// <summary>Every kind of tree, whether this area has it or not.</summary>
        public static AutoTrees[] All(int area, Room room)
        {
            if (of != ROM.Instance) { areas.Clear(); of = ROM.Instance; }
            AutoTrees[] trees;
            long key = AutoTiles.Key(area, room);
            if (!areas.TryGetValue(key, out trees)) areas[key] = trees = Enumerable.Range(0, Bases.Length).Select(k => new AutoTrees(area, room, k)).ToArray();
            return trees;
        }

        /// <summary>The main kind of tree of an area: the first that it has.</summary>
        public static AutoTrees For(int area, Room room) { var all = All(area, room); return all.FirstOrDefault(t => t.Any) ?? all[0]; }

        /// <summary>The kind of tree that a tile is a part of, or null.</summary>
        public static AutoTrees Picked(int area, Room room, int layer, int tile) { return All(area, room).FirstOrDefault(t => t.IsTree(layer, tile)); }

        public static void Forget() { areas.Clear(); }

        AutoTrees(int area, Room first, int kind)
        {
            this.kind = kind;
            at = Bases[kind];
            core = new[] { at + 0x11, at + 0x12, at + 0x21, at + 0x22 };
            ground = AutoTiles.For(area, first);
            if (!first.Bg1Exists) return;
            var looks = AutoTiles.Looks(first, area, 1);
            Look = LookOf(looks, at);
            var pinkTop = PinkTiles.Of(first, 1, AutoTiles.Count, (t, i) => looks[t][i]);
            if (!TreeLooks[kind].Contains(Look) && Environment.GetEnvironmentVariable("MM_ANY_TREES") == null) return; // these numbers show something else here
            // The area's own rooms first, with those of the areas that share its tiles.
            var own = AutoTiles.AlikeOf(area).SelectMany(Maps).ToList();
            alias = Aliases(own);
            Known += Learn(own, alias, top, bottom);
            // Areas with many trees show more ways of touching. They count where they agree with what this area shows.
            foreach (int other in Reference.Where(a => !AutoTiles.AlikeOf(area).Contains(a)))
            {
                var room = MapManager.Instance.MapAreas.Where(a => a.Index == other).SelectMany(a => a.Rooms).FirstOrDefault();
                try { if (room == null || !room.Loaded) room.LoadRoom(other); } catch (Exception) { continue; }
                if (!room.Bg1Exists || !TreeLooks[kind].Contains(LookOf(AutoTiles.Looks(room, other, 1), at))) continue;
                var theirTop = new Dictionary<int, Dictionary<int, int>>();
                var theirBottom = new Dictionary<int, Dictionary<int, int>>();
                var maps = Maps(other);
                int theirs = Learn(maps, Aliases(maps), theirTop, theirBottom);
                if (theirs == 0) continue;
                int both = 0, agree = 0;
                foreach (var t in top)
                {
                    if (!theirTop.ContainsKey(t.Key)) continue;
                    both++;
                    if (Best(theirTop[t.Key]) == Best(t.Value)) agree++;
                }
                if (both >= 3 && agree * 10 < both * 8) continue;
                Known += theirs;
                foreach (var t in theirTop) if (!top.ContainsKey(t.Key)) top[t.Key] = t.Value;
                foreach (var t in theirBottom) if (!bottom.ContainsKey(t.Key)) bottom[t.Key] = t.Value;
            }
            // Tiles that lie beside a stand-in are the vines and the light. They come later, as patterns.
            Grow(own);
            int straight = 0, aside = 0;
            foreach (var m in own)
            {
                var trees = new HashSet<Point>(Find(m.Up, m.W, alias));
                foreach (var t in trees)
                {
                    if (trees.Contains(new Point(t.X, t.Y + Step))) straight++;
                    if (trees.Contains(new Point(t.X + 1, t.Y + Step)) || trees.Contains(new Point(t.X - 1, t.Y + Step))) aside++;
                }
            }
            Staggered = aside > straight * 2;
            // Only tiles that show a piece of a crown here: other areas keep other things under the same numbers.
            var crown = new HashSet<int>(Enumerable.Range(0, Size * Size).SelectMany(p => looks[at + p / Size * 16 + p % Size]).Where(c => (c >> 24 & 255) != 0));
            Func<int, bool> shows = t => t == 0 || t > 0 && t < AutoTiles.Count && !pinkTop[t] && !looks[t].Any(StandIn)
                && looks[t].Count(c => (c >> 24 & 255) != 0 && !crown.Contains(c)) * 10 <= looks[t].Count(c => (c >> 24 & 255) != 0) && looks[t].Any(c => (c >> 24 & 255) != 0);
            foreach (var t in top)
            {
                var fit = t.Value.Where(n => shows(n.Key) && !IsExtra(n.Key)).ToList();
                if (fit.Count == 0) fit = t.Value.Where(n => shows(n.Key) && !alias.ContainsKey(n.Key)).ToList(); // a way of touching that is only seen overgrown
                if (fit.Count > 0) bestTop[t.Key] = fit.OrderByDescending(n => n.Value).ThenBy(n => n.Key).First().Key;
            }
            // Of trunks that the game uses about as often, the one that stands on this area's own ground.
            var under = AutoTiles.Looks(first, area, 2);
            var soil = new HashSet<int>(under[ground.Plain]);
            foreach (var t in bottom)
            {
                var fit = t.Value.Where(n => n.Key >= 0 && n.Key < AutoTiles.Count && !ground.IsPink(n.Key) && !under[n.Key].Any(StandIn)).ToList();
                if (fit.Count == 0) continue;
                int most = fit.Max(n => n.Value);
                bestBottom[t.Key] = fit.Where(n => n.Value * 2 >= most).OrderByDescending(n => under[n.Key].Count(soil.Contains)).ThenByDescending(n => n.Value).ThenBy(n => n.Key).First().Key;
            }
            // A tree alone, two side by side and two in a row behind each other are the least it has to know.
            var needed = Enumerable.Range(0, Size * Size).Select(p => 1 << p).Concat(new[] { 1 << 4 | 1 << 7, 1 << 8 | 1 << 11, 1 << 1 | 1 << 13, 1 << 2 | 1 << 14 });
            if (needed.Any(m => !bestTop.ContainsKey(m)) || Enumerable.Range(Size, Size * Size - Size).Any(p => !bestBottom.ContainsKey(1 << p))) { Known = 0; return; }
            LearnDecor(own, t => t > 0 && t < AutoTiles.Count && !pinkTop[t] && !looks[t].Any(StandIn) && looks[t].Any(c => (c >> 24 & 255) != 0));
            foreach (var t in bestTop.Values) if (t > 0) topTile[t] = true;
            foreach (var d in Decors) foreach (int t in d.Tiles) topTile[t] = true;
            foreach (var t in bestBottom.Values) if (!ground.IsOpen(t)) bottomTile[t] = true;
        }

        /// <summary>Both layers of every original room of an area that has them.</summary>
        static List<Map> Maps(int area)
        {
            var maps = new List<Map>();
            foreach (var room in MapManager.Instance.MapAreas.Where(a => a.Index == area).SelectMany(a => a.Rooms))
            {
                try
                {
                    if (!room.Loaded) room.LoadRoom(area);
                    if (!room.Bg1Exists || !room.Bg2Exists || room.GroundIsPicture) continue;
                    int w, w2;
                    var up = room.OriginalTop(area, out w);
                    var down = room.OriginalGround(area, out w2);
                    if (up == null || down == null || w != w2 || up.Length != down.Length) continue;
                    maps.Add(new Map { Up = up, Down = down, W = w });
                }
                catch (Exception) { continue; } // some rooms of the original game are empty
            }
            return maps;
        }

        /// <summary>
        /// The tiles that the game puts in the middle of a crown in place of the usual four, such as ones with a vine across them.
        /// Where two of the four are the usual ones, the other two can only be such stand-ins.
        /// </summary>
        Dictionary<int, int> Aliases(List<Map> maps)
        {
            var found = new Dictionary<int, int>();
            for (int round = 0; round < 4; round++)
            {
                var votes = new Dictionary<int, int>();
                foreach (var m in maps)
                {
                    int h = m.Up.Length / m.W;
                    for (int y = 0; y < h - 1; y++)
                        for (int x = 0; x < m.W - 1; x++)
                        {
                            var c = new[] { m.Up[y * m.W + x], m.Up[y * m.W + x + 1], m.Up[(y + 1) * m.W + x], m.Up[(y + 1) * m.W + x + 1] };
                            int match = Enumerable.Range(0, 4).Count(p => Is(found, c[p], p));
                            if (match < 2 || match == 4) continue;
                            if (Enumerable.Range(0, 4).Any(p => !Is(found, c[p], p) && (c[p] <= 0 || core.Contains(c[p]) || found.ContainsKey(c[p])))) continue;
                            for (int p = 0; p < 4; p++) if (!Is(found, c[p], p)) AutoTiles.Add(votes, c[p] * 4 + p, 1);
                        }
                }
                bool more = false;
                foreach (var v in votes.Where(v => v.Value >= 2).OrderByDescending(v => v.Value).ThenBy(v => v.Key))
                    if (!found.ContainsKey(v.Key / 4)) { found[v.Key / 4] = v.Key % 4; more = true; }
                if (!more) break;
            }
            return found;
        }

        /// <summary>A tile that nearly always lies beside a stand-in is part of the same vine or light, and so on outward.</summary>
        void Grow(List<Map> maps)
        {
            var grown = new HashSet<int>(alias.Keys);
            var covers = maps.Select(m => Cover(Find(m.Up, m.W, alias), m.W, m.Up.Length / m.W)).ToList();
            for (int round = 0; round < 6 && grown.Count > 0; round++)
            {
                var seen = new Dictionary<int, int>();
                var beside = new Dictionary<int, int>();
                for (int k = 0; k < maps.Count; k++)
                {
                    int w = maps[k].W, h = covers[k].Length / w;
                    var up = maps[k].Up;
                    for (int i = 0; i < up.Length; i++)
                    {
                        if (covers[k][i] == 0 || AtRim(i, w, h) || up[i] <= 0 || grown.Contains(up[i]) || core.Contains(up[i])) continue;
                        AutoTiles.Add(seen, up[i], 1);
                        bool touches = false;
                        for (int d = 0; d < 9 && !touches; d++)
                        {
                            int x = i % w + d % 3 - 1, y = i / w + d / 3 - 1;
                            touches = x >= 0 && y >= 0 && x < w && y < h && covers[k][y * w + x] != 0 && grown.Contains(up[y * w + x]);
                        }
                        if (touches) AutoTiles.Add(beside, up[i], 1);
                    }
                }
                var more = seen.Where(n => n.Value >= 3 && beside.ContainsKey(n.Key) && beside[n.Key] * 10 >= n.Value * 9).Select(n => n.Key).ToList();
                if (more.Count == 0) break;
                foreach (int t in more) grown.Add(t);
            }
            foreach (int t in grown) if (t < AutoTiles.Count) extra[t] = true;
        }

        bool Is(Dictionary<int, int> alias, int tile, int part) { int p; return tile == core[part] || alias.TryGetValue(tile, out p) && p == part; }

        internal static string LookOf(int[][] looks, int at)
        {
            uint n = 2166136261;
            for (int p = 0; p < Size * Size; p++)
                foreach (char c in AutoTiles.Shape(looks[at + p / Size * 16 + p % Size])) n = unchecked((n ^ c) * 16777619);
            return n.ToString("X8");
        }

        /// <summary>The pink that the ROM shows where an area has no tile. Some areas have it darker than others.</summary>
        internal static bool StandIn(int color) { var c = Color.FromArgb(color); return c.A != 0 && c.R > 190 && c.B > 190 && c.G < 40; }

        static int Best(Dictionary<int, int> counts) { return counts.OrderByDescending(c => c.Value).ThenBy(c => c.Key).First().Key; }

        int Learn(List<Map> maps, Dictionary<int, int> alias, Dictionary<int, Dictionary<int, int>> top, Dictionary<int, Dictionary<int, int>> bottom)
        {
            int found = 0;
            foreach (var m in maps)
            {
                int w = m.W, h = m.Up.Length / w;
                var trees = Find(m.Up, w, alias);
                var cover = Cover(trees, w, h);
                for (int i = 0; i < cover.Length; i++)
                {
                    if (cover[i] == 0 || AtRim(i, w, h)) continue;
                    Count(top, cover[i], m.Up[i], 1);
                    if ((cover[i] & Trunk) != 0) Count(bottom, cover[i], m.Down[i], 1);
                }
                found += trees.Count;
            }
            return found;
        }

        /// <summary>Near the rim, a tree that stands half outside can lie over the place unseen.</summary>
        static bool AtRim(int i, int w, int h) { int x = i % w, y = i / w; return x < Size - 1 || y < Size - 1 || x > w - Size || y > h - Size; }

        /// <summary>
        /// The patterns of vines and light: wherever the game shows such tiles in a crown, the tiles that touch are one pattern.
        /// For each it keeps what the crowns would show without it, and how often the game has it where it could be.
        /// </summary>
        void LearnDecor(List<Map> maps, Func<int, bool> real)
        {
            var byShape = new Dictionary<string, Decor>();
            var plain = new List<int[]>();
            var found = new List<KeyValuePair<int, List<int>>>(); // room, then the places of one pattern
            var odd = new Dictionary<int, int>();
            var other = new HashSet<int>();                      // tiles of things that change the trunk too, such as a door in a tree
            for (int k = 0; k < maps.Count; k++)
            {
                var m = maps[k];
                int w = m.W, h = m.Up.Length / w;
                var trees = Find(m.Up, w, alias);
                var cover = Cover(trees, w, h);
                // A pattern stays within one row of trees, the three lower rows of a crown, and between the middles of two trees side by side.
                // What runs on through the next row or past the middle is another pattern.
                var band = new int[cover.Length];
                foreach (var t in trees)
                    for (int dy = 1; dy < Size; dy++)
                        for (int dx = 0; dx < Size; dx++)
                            if (t.X + dx >= 0 && t.Y + dy >= 0 && t.X + dx < w && t.Y + dy < h) band[(t.Y + dy) * w + t.X + dx] = (t.Y + 100) * 1000 + t.X + (dx < 2 ? -1 : 2) + 100;
                var would = new int[cover.Length];
                for (int i = 0; i < cover.Length; i++) would[i] = cover[i] == 0 || AtRim(i, w, h) ? -1 : TileFor(bestTop, top, cover[i]);
                plain.Add(would);
                var done = new bool[cover.Length];
                for (int i = 0; i < cover.Length; i++)
                {
                    if (done[i] || would[i] < 0 || !IsExtra(m.Up[i])) continue;
                    var cells = new List<int> { i };
                    done[i] = true;
                    for (int n = 0; n < cells.Count; n++)
                        for (int d = 0; d < 9; d++)
                        {
                            int x = cells[n] % w + d % 3 - 1, y = cells[n] / w + d / 3 - 1;
                            if (x < 0 || y < 0 || x >= w || y >= h || done[y * w + x] || would[y * w + x] < 0 || band[y * w + x] != band[i] || !IsExtra(m.Up[y * w + x])) continue;
                            done[y * w + x] = true;
                            cells.Add(y * w + x);
                        }
                    cells.Sort();
                    // Vines and light hang between trees. What changes one tree by itself is something else, such as a door.
                    bool usual = cells.All(c => real(m.Up[c])) && cells.Any(c => Bits(cover[c]) > 1);
                    foreach (int c in cells)
                    {
                        Dictionary<int, int> trunks;
                        if ((cover[c] & Trunk) == 0 || !bottom.TryGetValue(cover[c], out trunks)) continue;
                        int n;
                        if (!trunks.TryGetValue(m.Down[c], out n) || n * 5 < trunks.Values.Max()) usual = false;
                    }
                    if (usual) found.Add(new KeyValuePair<int, List<int>>(k, cells));
                    else foreach (int c in cells) AutoTiles.Add(odd, m.Up[c], 1);
                }
            }
            // A tile that the game shows only once or twice is a thing of its own, not something to strew.
            var often = new Dictionary<int, int>();
            foreach (var f in found) foreach (int c in f.Value) AutoTiles.Add(often, maps[f.Key].Up[c], 1);
            foreach (var n in often) if (n.Value < 3) other.Add(n.Key);
            foreach (var n in odd) if (!often.ContainsKey(n.Key) || n.Value > often[n.Key]) other.Add(n.Key);
            foreach (var f in found)
            {
                var m = maps[f.Key];
                var cells = f.Value;
                int w = m.W;
                if (cells.Count > 12 || cells.Any(c => other.Contains(m.Up[c]))) continue;
                int left = cells.Min(c => c % w), up = cells.Min(c => c / w);
                string shape = string.Join(" ", cells.Select(c => (c % w - left) + "," + (c / w - up) + "," + m.Up[c]));
                Decor decor;
                if (!byShape.TryGetValue(shape, out decor))
                    byShape[shape] = decor = new Decor { At = cells.Select(c => new Point(c % w - left, c / w - up)).ToArray(), Tiles = cells.Select(c => m.Up[c]).ToArray(), Over = cells.Select(c => new HashSet<int>()).ToArray() };
                decor.Seen++;
                for (int n = 0; n < cells.Count; n++) decor.Over[n].Add(plain[f.Key][cells[n]]);
            }
            foreach (var decor in byShape.Values)
            {
                for (int k = 0; k < maps.Count; k++)
                {
                    int w = maps[k].W, h = plain[k].Length / w;
                    for (int i = 0; i < plain[k].Length; i++) if (FitsAt(decor, plain[k], plain[k], w, h, i % w, i / w)) decor.Fits++;
                }
                if (decor.Fits > 0) { Decors.Add(decor); foreach (int t in decor.Tiles) decorTile[t] = true; }
            }
            // The large ones first, so that the small ones fill what is left.
            Decors.Sort((a, b) => a.At.Length != b.At.Length ? b.At.Length.CompareTo(a.At.Length) : b.Seen != a.Seen ? b.Seen.CompareTo(a.Seen) : string.CompareOrdinal(string.Join(",", a.Tiles), string.Join(",", b.Tiles)));
        }

        bool IsDecor(int tile) { return tile > 0 && tile < AutoTiles.Count && decorTile[tile]; }
        bool IsExtra(int tile) { return tile > 0 && tile < AutoTiles.Count && extra[tile]; }

        /// <summary>True if a pattern can lie here: every place shows just what the crowns would show by themselves, and that is something the pattern goes over.</summary>
        static bool FitsAt(Decor decor, int[] now, int[] would, int w, int h, int x, int y)
        {
            for (int n = 0; n < decor.At.Length; n++)
            {
                int px = x + decor.At[n].X, py = y + decor.At[n].Y;
                if (px >= w || py >= h) return false;
                int i = py * w + px;
                if (would[i] < 0 || now[i] != would[i] || !decor.Over[n].Contains(would[i])) return false;
            }
            return true;
        }

        static void Count(Dictionary<int, Dictionary<int, int>> into, int key, int tile, int n)
        {
            Dictionary<int, int> tiles;
            if (!into.TryGetValue(key, out tiles)) into[key] = tiles = new Dictionary<int, int>();
            AutoTiles.Add(tiles, tile, n);
        }

        /// <summary>True for a tile that is part of a tree, so that picking it draws trees.</summary>
        public bool IsTree(int layer, int tile) { return Any && tile > 0 && tile < AutoTiles.Count && (layer == 1 ? topTile[tile] : bottomTile[tile]); }

        /// <summary>The top left corners of the trees of a room. A tree can stand one tile outside the room.</summary>
        public List<Point> Find(int[] up, int w) { return Find(up, w, alias); }

        List<Point> Find(int[] up, int w, Dictionary<int, int> alias)
        {
            int h = up.Length / w;
            var found = new List<Point>();
            for (int y = 0; y < h - 1; y++)
                for (int x = 0; x < w - 1; x++)
                    if (Is(alias, up[y * w + x], 0) && Is(alias, up[y * w + x + 1], 1) && Is(alias, up[(y + 1) * w + x], 2) && Is(alias, up[(y + 1) * w + x + 1], 3)) found.Add(new Point(x - 1, y - 1));
            return found;
        }

        /// <summary>For every place, the parts of trees that lie over it: a bit for each of the 16 parts of a tree.</summary>
        static int[] Cover(IEnumerable<Point> trees, int w, int h)
        {
            var cover = new int[w * h];
            foreach (var t in trees)
                for (int dy = 0; dy < Size; dy++)
                    for (int dx = 0; dx < Size; dx++)
                    {
                        int x = t.X + dx, y = t.Y + dy;
                        if (x >= 0 && y >= 0 && x < w && y < h) cover[y * w + x] |= 1 << dy * Size + dx;
                    }
            return cover;
        }

        /// <summary>The tile for a place under these parts. Ways of touching that the game never shows fall back on the nearest one it does show.</summary>
        int TileFor(Dictionary<int, int> best, Dictionary<int, Dictionary<int, int>> counts, int parts)
        {
            int tile;
            if (best.TryGetValue(parts, out tile)) return tile;
            int most = -1, found = -1;
            foreach (int known in best.Keys.ToList())
            {
                if ((known & ~parts) != 0 || best[known] < 0 || !counts.ContainsKey(known)) continue; // only with parts that are really there
                int score = Bits(known) * 1000000 + Math.Min(999999, counts[known].Values.Sum());
                if (score > most) { most = score; found = known; }
            }
            return best[parts] = found < 0 ? -1 : best[found];
        }

        static int Bits(int n) { int c = 0; for (; n != 0; n &= n - 1) c++; return c; }

        /// <summary>True if two trees can stand like this: apart, or sharing one row or one column.</summary>
        static bool Fits(Point a, Point b)
        {
            int dx = Math.Abs(a.X - b.X), dy = Math.Abs(a.Y - b.Y);
            return dx >= Size || dy >= Size || dy == Step || dx == Step && dy == 0;
        }

        /// <summary>
        /// Both layers after trees were planted on some places, or taken away there. Trees stand in rows, three tiles apart, in step with the trees that are near.
        /// A tree is only planted where its trunk finds open ground and nothing else is in the way of its crown.
        /// With the brush, a tree comes wherever the stroke touches its place, and one stands right under the first click.
        /// To fill a shape instead, give how many of the nine tiles of a tree's place have to lie in it: the rows then begin at the first tile.
        /// </summary>
        public void Draw(int[] up, int[] down, int w, ICollection<int> places, bool remove, int start, out int[] newUp, out int[] newDown, int need = 1)
        {
            int h = up.Length / w;
            newUp = (int[])up.Clone();
            newDown = (int[])down.Clone();
            if (!Any || places.Count == 0) return;
            var old = Find(up, w);
            var before = Cover(old, w, h);
            var trees = new List<Point>(old);
            if (remove) trees.RemoveAll(t => places.Any(i => i % w >= t.X && i % w < t.X + Size && i / w >= t.Y && i / w < t.Y + Size));
            else
            {
                // In step with the nearest tree, or else with a tree right under the mouse.
                int sx = start % w, sy = start / w;
                int ox = need > 1 ? sx : sx - 1, oy = need > 1 ? sy - 1 : sy - 2;
                var near = old.Where(t => places.Any(i => Math.Abs(i % w - t.X - 1) <= 2 * Size && Math.Abs(i / w - t.Y - 2) <= 2 * Size))
                    .OrderBy(t => Math.Abs(t.X + 1 - sx) + Math.Abs(t.Y + 2 - sy)).ThenBy(t => t.Y).ThenBy(t => t.X).ToList();
                int aside = Staggered ? 1 : 0; // thick forest stands in a zigzag: every other row is set a tile to the side
                if (near.Count > 0)
                {
                    ox = near[0].X; oy = near[0].Y;
                    // The rows next to that tree say to which side, if there are any.
                    var next = near.Where(t => Mod(t.Y - oy, 2 * Step) == Step).ToList();
                    if (next.Count > 0) aside = Mod(next[0].X - ox, Step);
                    else if (near.Any(t => t != near[0] && Mod(t.Y - oy, 2 * Step) == 0 && Mod(t.X - ox, Step) != 0)) aside = 0; // trees that keep to no row
                }
                var taken = new HashSet<Point>(old);
                var wanted = new Dictionary<Point, int>();
                foreach (int i in places)
                {
                    // Every place belongs to the tree whose trunk it would be under.
                    int x = i % w, y = i / w - 1;
                    int row = y - Mod(y - oy, Step);
                    int shift = Mod((row - oy) / Step, 2) == 1 ? aside : 0;
                    AutoTiles.Add(wanted, new Point(x - Mod(x - ox - shift, Step), row), 1);
                }
                foreach (var t in wanted.Where(n => n.Value >= need).Select(n => n.Key).OrderBy(t => t.Y).ThenBy(t => t.X))
                {
                    if (taken.Contains(t) || t.X < -1 || t.Y < -1 || t.X > w - Size + 1 || t.Y > h - Size + 1) continue;
                    if (trees.Any(o => !Fits(o, t))) continue;
                    bool free = true;
                    for (int dy = 0; dy < Size && free; dy++)
                        for (int dx = 0; dx < Size && free; dx++)
                        {
                            int x = t.X + dx, y = t.Y + dy;
                            if (x < 0 || y < 0 || x >= w || y >= h) continue;
                            int i = y * w + x;
                            if (up[i] != 0 && before[i] == 0) free = false;                                              // a roof, a bridge, the crown of another kind of tree
                            else if (dy > 0 && (before[i] & Trunk) == 0 && !ground.IsOpen(down[i])) free = false;      // a cliff, water, a house
                        }
                    if (!free) continue;
                    trees.Add(t);
                    taken.Add(t);
                }
            }
            Put(old, trees, w, newUp, newDown);
        }

        /// <summary>
        /// For Reanalyze: every tree that still has the middle of its crown is looked at. A place under it that shows a tile
        /// which the game never has under those parts of trees gets the tile that belongs there, on both layers. Vines and light stay.
        /// With all, every such place gets the usual tile again, whether or not it fits.
        /// skip marks places that are not to be touched, such as those under a tree of another kind. Returns the places that trees of this kind cover.
        /// </summary>
        public bool[] Redo(int[] up, int[] down, int w, bool[] skip, out int[] newUp, out int[] newDown, bool all = false)
        {
            int h = up.Length / w;
            newUp = (int[])up.Clone();
            newDown = (int[])down.Clone();
            var covered = new bool[up.Length];
            if (!Any) return covered;
            var cover = Cover(Find(up, w), w, h);
            for (int i = 0; i < cover.Length; i++)
            {
                if (cover[i] == 0) continue;
                covered[i] = true;
                if (skip != null && skip[i]) continue;
                // At the rim of a room a crown is cut by trees that stand outside and can't be seen from here.
                int x = i % w, y = i / w;
                if (x < 2 || y < 2 || x >= w - 2 || y >= h - 2) continue;
                Dictionary<int, int> seen;
                bool fits = top.TryGetValue(cover[i], out seen) && seen.ContainsKey(up[i]);
                // A piece of a tree that lies there stays, fitting or not: only a hole or something that is no tree is filled. "Redo it all" picks every piece again.
                if (!fits && !IsDecor(up[i]) && !IsExtra(up[i]) && (all || up[i] == 0 || !topTile[Math.Min(up[i], AutoTiles.Count - 1)]))
                {
                    int tile = TileFor(bestTop, top, cover[i]);
                    if (tile >= 0) newUp[i] = tile;
                }
                if ((cover[i] & Trunk) == 0) continue;
                // A trunk only goes on open ground, or where a trunk is: never over a cliff or water that a crown hangs over.
                bool trunk = down[i] > 0 && down[i] < AutoTiles.Count && bottomTile[down[i]];
                if (trunk ? !all : !ground.IsOpen(down[i])) continue;
                if (bottom.TryGetValue(cover[i], out seen) && seen.ContainsKey(down[i]) || bottom.TryGetValue(cover[i] & Trunk, out seen) && seen.ContainsKey(down[i])) continue;
                int under = TileFor(bestBottom, bottom, cover[i]);
                if (under < 0) under = TileFor(bestBottom, bottom, cover[i] & Trunk);
                if (under >= 0) newDown[i] = under;
            }
            return covered;
        }

        /// <summary>Changes the tiles of every place whose trees changed.</summary>
        internal void Put(List<Point> old, List<Point> trees, int w, int[] newUp, int[] newDown)
        {
            int h = newUp.Length / w;
            var before = Cover(old, w, h);
            var after = Cover(trees, w, h);
            for (int i = 0; i < after.Length; i++)
            {
                if (after[i] == before[i]) continue;
                int tile = after[i] == 0 ? 0 : TileFor(bestTop, top, after[i]);
                if (tile >= 0) newUp[i] = tile;
                if ((after[i] & Trunk) != 0)
                {
                    tile = TileFor(bestBottom, bottom, after[i]);
                    if (tile < 0) tile = TileFor(bestBottom, bottom, after[i] & Trunk);
                    if (tile >= 0) newDown[i] = tile;
                }
                else if ((before[i] & Trunk) != 0) newDown[i] = ground.Plain;
            }
            Decorate(before, after, w, newUp);
        }

        /// <summary>
        /// Strews vines and light over the crowns that changed, as often as the game does where the same trees touch in the same way.
        /// Which place gets one depends only on where it is, so drawing on does not shuffle what is there. Two tiles around a change are done again.
        /// </summary>
        void Decorate(int[] before, int[] after, int w, int[] newUp)
        {
            if (Decors.Count == 0) return;
            int h = after.Length / w;
            var near = new bool[after.Length];
            bool any = false;
            for (int i = 0; i < after.Length; i++)
            {
                if (after[i] == before[i]) continue;
                any = true;
                for (int y = Math.Max(0, i / w - 2); y <= Math.Min(h - 1, i / w + 2); y++)
                    for (int x = Math.Max(0, i % w - 2); x <= Math.Min(w - 1, i % w + 2); x++) near[y * w + x] = true;
            }
            if (!any) return;
            // A pattern is done again as a whole, with the patterns that touch it.
            var open = new Queue<int>(Enumerable.Range(0, after.Length).Where(i => near[i] && after[i] != 0 && IsDecor(newUp[i])));
            while (open.Count > 0)
            {
                int i = open.Dequeue();
                for (int d = 0; d < 9; d++)
                {
                    int x = i % w + d % 3 - 1, y = i / w + d / 3 - 1;
                    if (x < 0 || y < 0 || x >= w || y >= h || near[y * w + x]) continue;
                    near[y * w + x] = true;
                    if (after[y * w + x] != 0 && IsDecor(newUp[y * w + x])) open.Enqueue(y * w + x);
                }
            }
            var would = new int[after.Length];
            for (int i = 0; i < after.Length; i++)
            {
                would[i] = near[i] && after[i] != 0 ? TileFor(bestTop, top, after[i]) : -1;
                if (would[i] >= 0 && IsDecor(newUp[i])) newUp[i] = would[i];
            }
            for (int m = 0; m < Decors.Count; m++)
            {
                var decor = Decors[m];
                int odds = (int)Math.Round(65536.0 * 3 / 2 * decor.Seen / decor.Fits); // a little more, since patterns get in each other's way
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        if (!near[y * w + x] || !FitsAt(decor, newUp, would, w, h, x, y)) continue;
                        uint n = unchecked((uint)(x * 73856093 ^ y * 19349663 ^ (decor.Tiles[0] * 31 + decor.At.Length) * 83492791));
                        n ^= n >> 16; n = unchecked(n * 0x7feb352d); n ^= n >> 15; n = unchecked(n * 0x846ca68b); n ^= n >> 16;
                        if ((n >> 8 & 0xFFFF) >= odds) continue;
                        for (int k = 0; k < decor.At.Length; k++) newUp[(y + decor.At[k].Y) * w + x + decor.At[k].X] = decor.Tiles[k];
                    }
            }
        }

        static int Mod(int a, int n) { return (a % n + n) % n; }
    }
}
