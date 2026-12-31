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
    /// Nothing extra is saved. Trees are found again by the middle of their crown.
    /// </summary>
    public class AutoTrees
    {
        public const int Size = 4, Step = 3;
        static readonly int[] Core = { 0x91, 0x92, 0xA1, 0xA2 }; // the middle of the crown, which nothing ever covers
        static readonly int[] Reference = { 0, 3, 0xB };          // areas with many trees, for the ways of touching that an area never shows
        const int Trunk = 0xFFF0;                                  // the parts that stand on the bottom layer
        static readonly Dictionary<long, AutoTrees> areas = new Dictionary<long, AutoTrees>(); // by area and by the pictures that the room loads
        static ROM of;

        readonly Dictionary<int, Dictionary<int, int>> top = new Dictionary<int, Dictionary<int, int>>(), bottom = new Dictionary<int, Dictionary<int, int>>(); // parts over a place, then tile
        readonly Dictionary<int, int> bestTop = new Dictionary<int, int>(), bestBottom = new Dictionary<int, int>();
        readonly bool[] topTile = new bool[AutoTiles.Count], bottomTile = new bool[AutoTiles.Count];
        readonly AutoTiles ground;

        /// <summary>How many trees of the original rooms it learned from. 0 if this area has no such trees.</summary>
        public int Known { get; private set; }
        public bool Any { get { return Known > 0; } }
        /// <summary>What the tiles of a tree look like here, without their colors.</summary>
        public string Look { get; private set; }
        static readonly string[] TreeLooks = { "8770E4F3", "356CDC9F" }; // the round tree of Hyrule Field, and that of Minish Woods
        /// <summary>A tile to pick for drawing trees: the middle of a crown.</summary>
        public int Tile { get { return Core[0]; } }

        public static AutoTrees For(int area, Room room)
        {
            if (of != ROM.Instance) { areas.Clear(); of = ROM.Instance; }
            AutoTrees trees;
            long key = AutoTiles.Key(area, room);
            if (!areas.TryGetValue(key, out trees)) areas[key] = trees = new AutoTrees(area, room);
            return trees;
        }

        public static void Forget() { areas.Clear(); }

        AutoTrees(int area, Room first)
        {
            ground = AutoTiles.For(area, first);
            if (!first.Bg1Exists) return;
            var looks = AutoTiles.Looks(first, area, 1);
            Look = LookOf(looks);
            var pinkTop = PinkTiles.Of(first, 1, AutoTiles.Count, (t, i) => looks[t][i]);
            if (!TreeLooks.Contains(Look)) return; // these numbers show something else here
            // The area's own rooms first, with those of the areas that share its tiles.
            foreach (int other in AutoTiles.AlikeOf(area)) Known += LearnArea(other, top, bottom);
            // Areas with many trees show more ways of touching. They count where they agree with what this area shows.
            foreach (int other in Reference.Where(a => !AutoTiles.AlikeOf(area).Contains(a)))
            {
                var room = MapManager.Instance.MapAreas.Where(a => a.Index == other).SelectMany(a => a.Rooms).FirstOrDefault();
                try { if (room == null || !room.Loaded) room.LoadRoom(other); } catch (Exception) { continue; }
                if (!room.Bg1Exists || !TreeLooks.Contains(LookOf(AutoTiles.Looks(room, other, 1)))) continue;
                var theirTop = new Dictionary<int, Dictionary<int, int>>();
                var theirBottom = new Dictionary<int, Dictionary<int, int>>();
                int theirs = LearnArea(other, theirTop, theirBottom);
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
            // Only tiles that show a piece of a crown here: other areas keep other things under the same numbers.
            var crown = new HashSet<int>(Enumerable.Range(0, Size * Size).SelectMany(p => looks[0x80 + p / Size * 16 + p % Size]).Where(c => (c >> 24 & 255) != 0));
            Func<int, bool> shows = t => t == 0 || t > 0 && t < AutoTiles.Count && !pinkTop[t] && !looks[t].Any(StandIn)
                && looks[t].Count(c => (c >> 24 & 255) != 0 && !crown.Contains(c)) * 10 <= looks[t].Count(c => (c >> 24 & 255) != 0) && looks[t].Any(c => (c >> 24 & 255) != 0);
            foreach (var t in top)
            {
                var fit = t.Value.Where(n => shows(n.Key)).ToList();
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
            foreach (var t in bestTop.Values) if (t > 0) topTile[t] = true;
            foreach (var t in bestBottom.Values) if (!ground.IsOpen(t)) bottomTile[t] = true;
        }

        int LearnArea(int area, Dictionary<int, Dictionary<int, int>> intoTop, Dictionary<int, Dictionary<int, int>> intoBottom)
        {
            int found = 0;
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
                    found += Learn(up, down, w, intoTop, intoBottom);
                }
                catch (Exception) { continue; } // some rooms of the original game are empty
            }
            return found;
        }

        static string LookOf(int[][] looks)
        {
            uint n = 2166136261;
            for (int p = 0; p < Size * Size; p++)
                foreach (char c in AutoTiles.Shape(looks[0x80 + p / Size * 16 + p % Size])) n = unchecked((n ^ c) * 16777619);
            return n.ToString("X8");
        }

        /// <summary>The pink that the ROM shows where an area has no tile. Some areas have it darker than others.</summary>
        static bool StandIn(int color) { var c = Color.FromArgb(color); return c.A != 0 && c.R > 190 && c.B > 190 && c.G < 40; }

        static int Best(Dictionary<int, int> counts) { return counts.OrderByDescending(c => c.Value).ThenBy(c => c.Key).First().Key; }

        static int Learn(int[] up, int[] down, int w, Dictionary<int, Dictionary<int, int>> top, Dictionary<int, Dictionary<int, int>> bottom)
        {
            int h = up.Length / w;
            var trees = Find(up, w);
            var cover = Cover(trees, w, h);
            for (int i = 0; i < cover.Length; i++)
            {
                int x = i % w, y = i / w;
                // Near the rim, a tree that stands half outside can lie over the place unseen.
                if (cover[i] == 0 || x < Size - 1 || y < Size - 1 || x > w - Size || y > h - Size) continue;
                Count(top, cover[i], up[i], 1);
                if ((cover[i] & Trunk) != 0) Count(bottom, cover[i], down[i], 1);
            }
            return trees.Count;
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
        public static List<Point> Find(int[] up, int w)
        {
            int h = up.Length / w;
            var found = new List<Point>();
            for (int y = 0; y < h - 1; y++)
                for (int x = 0; x < w - 1; x++)
                    if (up[y * w + x] == Core[0] && up[y * w + x + 1] == Core[1] && up[(y + 1) * w + x] == Core[2] && up[(y + 1) * w + x + 1] == Core[3]) found.Add(new Point(x - 1, y - 1));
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
                if (near.Count > 0) { ox = near[0].X; oy = near[0].Y; }
                var taken = new HashSet<Point>(old);
                var wanted = new Dictionary<Point, int>();
                foreach (int i in places)
                {
                    // Every place belongs to the tree whose trunk it would be under.
                    int x = i % w, y = i / w - 1;
                    AutoTiles.Add(wanted, new Point(x - Mod(x - ox, Step), y - Mod(y - oy, Step)), 1);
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
        }

        static int Mod(int a, int n) { return (a % n + n) % n; }
    }
}
