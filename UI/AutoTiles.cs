using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using MinishMaker.Core;

namespace MinishMaker.UI
{
    /// <summary>
    /// Picks edges and corners for paths, water, cliffs and so on. It learns from the original rooms of an area which tiles stand
    /// on the edge of such ground and which tiles stand side by side, and then finds the tiles that fit a shape best.
    /// </summary>
    public partial class AutoTiles
    {
        internal const int Count = 0x800;
        const int Ground = 0, Wet = 1, Cliff = 3, Solid = 4, Other = 9; // sorts of tiles

        /// <summary>One sort of ground that can be drawn, such as the path or the water of an area.</summary>
        public class Family
        {
            public string Name;
            public int Fill;            // the plain tile for the middle
            public bool Raised;         // high ground: cliffs all round, with a wall two tiles tall at the bottom
            internal bool[] Member;     // tiles that are the ground itself. For high ground, tiles of its edge
            internal bool[] Ring;       // tiles that are its edge, outside of it
            internal bool Soft;         // open ground on open ground: a path
            internal bool Bare;         // water that the game only lays straight against walls, with no bank of its own
            internal Learned Learned;
            internal int[] Details = new int[0];     // what lies in the middle of a patch that was learned, each as often as it does there
            internal List<AutoLesson> Lessons;
            internal Corners Corners;   // set if its tiles are read from the tile pictures, corner by corner
            internal Mass Mass;         // set for a solid mass with a face: a bank of cloud, the rock of a cave
            /// <summary>For high ground: how many rows its wall has, and how many it usually has in this area.</summary>
            public int Tall = 2, UsualTall = 2;
        }

        // ---- what an area has

        struct Sample { public int[] Tiles; public int W, H; }

        static readonly int[][] Alike = { new[] { 0, 0xC }, new[] { 3, 0x13 }, new[] { 4, 5, 0x17, 0x18 }, new[] { 6, 0xA, 0x14, 0x16, 0x1A }, new[] { 0xB, 0x19 }, new[] { 2, 0xF, 0x15 } }; // areas that share their lists of tiles
        static readonly Dictionary<long, AutoTiles> areas = new Dictionary<long, AutoTiles>(); // by area and by the pictures that the room loads
        static ROM of;

        readonly List<Sample> samples = new List<Sample>();
        readonly int[] sorts = new int[Count], acts = new int[Count];
        readonly int[][] looks;
        readonly bool[] pink; // tiles whose colors this room does not load
        readonly string[] signs = new string[Count];
        readonly int area;
        readonly int plain; // the commonest open ground
        readonly List<AutoLesson> lessons;
        readonly Dictionary<int, Family> families = new Dictionary<int, Family>(); // by tile; null where a tile has none
        readonly List<Family> made = new List<Family>();

        /// <summary>The commonest open ground of the area.</summary>
        public int Plain { get { return plain; } }

        // Mount Crenel has black behind its cliffs, so its rooms never show the back of one. Its rows of rocks do that job.
        static readonly int[] CrenelRocks = { 0x80, 0x81, 0x82, 0x83 };
        bool crenel;

        public static AutoTiles For(int area, Room room)
        {
            if (of != ROM.Instance) { areas.Clear(); of = ROM.Instance; }
            AutoTiles auto;
            long key = Key(area, room);
            if (!areas.TryGetValue(key, out auto)) areas[key] = auto = new AutoTiles(area, room);
            return auto;
        }

        /// <summary>Rooms of one area can load different pictures for the same tiles, so each kind of room is learned for by itself.</summary>
        internal static long Key(int area, Room room) { return (long)area << 52 | room.TileKey & 0xFFFFFFFFFFFFF; }

        /// <summary>True for a tile whose colors this room does not load. Auto edges never draws one.</summary>
        public bool IsPink(int tile) { return tile >= 0 && tile < Count && pink[tile]; }

        string SignOf(int tile) { return signs[tile] ?? (signs[tile] = Sign(looks[tile])); }

        /// <summary>True if a tile of a lesson can be drawn here: it shows, and it looks like what the lesson was about.</summary>
        bool Usable(AutoLesson l, int tile)
        {
            string sign;
            return tile >= 0 && tile < Count && !pink[tile] && (!l.Looks.TryGetValue(tile, out sign) || SignOf(tile) == sign);
        }

        /// <summary>Reads the tiles again after a change in the Metatile Editor.</summary>
        public static void Forget() { areas.Clear(); AutoGuess.Forget(); AutoTrees.Forget(); AutoThings.Forget(); AutoPieces.Forget(); AutoLand.Forget(); PinkTiles.Forget(); }

        AutoTiles(int area, Room first)
        {
            this.area = area;
            for (int t = 0; t < Count; t++)
            {
                byte[] type = null;
                int block, act;
                if (first.GetMetaTileData(ref type, t, 2) == null || type == null || type.Length < 2) { sorts[t] = Other; continue; }
                Collision.Raw(type[0] | type[1] << 8, out block, out act);
                // The rims of clouds that Link jumps off are cliffs by other numbers: 64 to 67 for down, up, right and left, and 68 to 75 for their corners.
                if (act >= 64 && act <= 67) act -= 22;
                else if (act >= 68 && act <= 75) { act = 0; block = 15; }
                acts[t] = act;
                blocks[t] = block;
                sorts[t] = act == 16 ? Wet : act >= 42 && act <= 45 || act >= 76 && act <= 79 ? Cliff
                    : act == 0 && block >= 15 ? Solid : block == 0 && (act == 0 || act == 9 || act == 10 || act == 12) ? Ground : Other;
            }
            looks = Looks(first, area);
            pink = PinkTiles.Of(first, 2, Count, (t, i) => looks[t][i]);
            string[] shapes = null;
            long mine = Key(area, first);
            var sames = new Dictionary<long, bool[]>();
            sames[mine] = Enumerable.Repeat(true, Count).ToArray();
            var group = Alike.FirstOrDefault(g => g.Contains(area)) ?? new[] { area };
            crenel = group.Contains(6);
            foreach (int other in group.OrderBy(a => a == area ? 0 : 1))
            {
                foreach (var room in MapManager.Instance.MapAreas.Where(a => a.Index == other).SelectMany(a => a.Rooms))
                {
                    int w;
                    int[] tiles;
                    bool[] same;
                    long theirs;
                    try
                    {
                        if (!room.Loaded) room.LoadRoom(other);
                        tiles = room.Bg2Exists && !room.GroundIsPicture ? room.OriginalGround(other, out w) : null;
                        if (tiles == null || tiles.Any(t => t >= Count)) continue;
                        room.OriginalGround(other, out w);
                        theirs = Key(other, room);
                        if (!sames.TryGetValue(theirs, out same))
                        {
                            // The same number can show something else in another area, and in a room of this area that loads other pictures.
                            // A tile that shows pink here is never learned.
                            if (shapes == null) shapes = looks.Select(Shape).ToArray();
                            var their = Looks(room, other);
                            sames[theirs] = same = Enumerable.Range(0, Count).Select(t => Shape(their[t]) == shapes[t]).ToArray();
                        }
                    }
                    catch (Exception) { continue; } // some rooms of the original game are empty
                    if (theirs != mine && tiles.Count(t => same[t]) < tiles.Length * .6) continue;
                    tiles = tiles.Select(t => same[t] && !pink[t] ? t : -1).ToArray();
                    samples.Add(new Sample { Tiles = tiles, W = w, H = tiles.Length / w });
                }
            }
            var uses = Uses(t => sorts[t] == Ground && acts[t] == 9);
            if (uses.Count == 0) uses = Uses(t => sorts[t] == Ground && acts[t] != 12);
            plain = uses.Count == 0 ? 0 : uses.OrderByDescending(u => u.Value).First().Key;
            lessons = AutoLesson.All().Where(Suits).ToList();
        }

        /// <summary>True if a lesson is about tiles that this area has too.</summary>
        bool Suits(AutoLesson l)
        {
            if (l.Fill < 0 || l.Fill >= Count || pink[l.Fill]) return false;
            string fill;
            if (l.Area == area) return !l.Looks.TryGetValue(l.Fill, out fill) || SignOf(l.Fill) == fill; // rooms of the area that load other pictures may not have it
            var differ = l.Looks.Where(k => k.Key == l.Fill || looks[k.Key].Distinct().Count() > 1).ToList();
            return differ.Count >= 4 && differ.Count(k => Sign(looks[k.Key]) == k.Value) >= differ.Count * .9 && Sign(looks[l.Fill]) == (l.Looks.ContainsKey(l.Fill) ? l.Looks[l.Fill] : "");
        }

        /// <summary>True for ground that Link walks on freely: grass, sand, a path.</summary>
        public bool IsOpen(int tile) { return tile >= 0 && tile < Count && sorts[tile] == Ground; }

        /// <summary>The areas that share their list of tiles with this one, itself first.</summary>
        internal static int[] AlikeOf(int area) { return (Alike.FirstOrDefault(g => g.Contains(area)) ?? new[] { area }).OrderBy(a => a == area ? 0 : 1).ToArray(); }

        /// <summary>True for a tile that Link cannot walk through, or only partly.</summary>
        public bool IsBlocked(int tile) { return tile >= 0 && tile < Count && blocks[tile] != 0; }

        public bool IsCliff(int tile) { return tile >= 0 && tile < Count && sorts[tile] == Cliff; }

        /// <summary>Notes what the tiles of a lesson look like.</summary>
        public void Describe(AutoLesson l)
        {
            int[] shape = l.IsHill ? HighPatterns(l.Tiles, l.W) : null;
            l.Looks = Enumerable.Range(0, l.Tiles.Length).Where(i => l.IsHill ? shape[i] != 0 && sorts[l.Tiles[i]] != Ground || l.Tiles[i] == l.Fill : l.Kinds[i] == AutoLesson.Middle || l.Kinds[i] == AutoLesson.Edge)
                .Select(i => l.Tiles[i]).Distinct().ToDictionary(t => t, t => Sign(looks[t]));
        }

        /// <summary>A short name for what a tile looks like, whatever its colors are.</summary>
        internal static string Sign(int[] look)
        {
            uint n = 2166136261;
            foreach (char c in Shape(look)) n = unchecked((n ^ c) * 16777619);
            return n.ToString("X8");
        }

        Dictionary<int, int> Uses(Func<int, bool> which)
        {
            var uses = new Dictionary<int, int>();
            foreach (var s in samples)
                foreach (int t in s.Tiles)
                    if (t >= 0 && which(t)) Add(uses, t, 1);
            return uses;
        }

        internal static void Add<T>(Dictionary<T, int> to, T key, int n)
        {
            int was;
            to.TryGetValue(key, out was);
            to[key] = was + n;
        }

        /// <summary>The pixels of every bottom tile.</summary>
        static int[][] Looks(Room room, int area) { return Looks(room, area, 2); }

        /// <summary>The pixels of every tile of a layer: 1 is the top layer, 2 the bottom one.</summary>
        internal static int[][] Looks(Room room, int area, int layer)
        {
            var pictures = room.DrawTilesetImages(16, area);
            var all = new int[Count][];
            var picture = pictures[layer == 1 ? 0 : 1];
            var data = picture.LockBits(new Rectangle(Point.Empty, picture.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            for (int t = 0; t < Count; t++)
            {
                all[t] = new int[256];
                for (int y = 0; y < 16; y++) Marshal.Copy(IntPtr.Add(data.Scan0, (t / 16 * 16 + y) * data.Stride + t % 16 * 64), all[t], y * 16, 16);
            }
            picture.UnlockBits(data);
            foreach (var p in pictures) p.Dispose();
            return all;
        }

        /// <summary>A picture without its colors, because each area has its own.</summary>
        internal static string Shape(int[] look)
        {
            var seen = new Dictionary<int, char>();
            var shape = new char[256];
            for (int i = 0; i < 256; i++)
            {
                char c;
                if (!seen.TryGetValue(look[i], out c)) seen[look[i]] = c = (char)('A' + seen.Count);
                shape[i] = c;
            }
            return new string(shape);
        }

        static readonly int Black = Color.Black.ToArgb();

        internal static bool IsFiller(int color) { var c = Color.FromArgb(color); return c.R > 240 && c.B > 240 && c.G < 20; }

        // ---- finding out what a tile belongs to

        /// <summary>What drawing with this tile makes, or null if the tile has no edges of its own.</summary>
        public Family Of(int tile)
        {
            if (tile < 0 || tile >= Count || pink[tile]) return null;
            Family f;
            if (families.TryGetValue(tile, out f)) return f;
            // In the sky the floor itself is what is drawn, with its rim: there is nothing under it to clear.
            if (tile == plain && Floats && High() != null) return families[tile] = High();
            // And the open sky is no pit with a rim of its own: its rim is the rim of the clouds.
            if (IsSky(tile) && High() != null) return families[tile] = null;
            f = lessons.Any(l => !l.IsHill && l.Fill == tile) ? Make(tile) : null;
            if (f != null) return families[tile] = f;
            // A whole set in the tile pictures comes before what the rooms happen to show.
            f = CornerFamily(tile);
            if (f != null) return families[tile] = f;
            f = made.FirstOrDefault(m => m.Member[tile]) ?? (sorts[tile] == Ground ? made.FirstOrDefault(m => m.Soft && m.Ring[tile]) : null);
            if (f == null) f = Make(tile);
            return families[tile] = f;
        }

        /// <summary>The high ground of this area, or null if it has no cliffs.</summary>
        public Family High()
        {
            var uses = Uses(t => sorts[t] == Cliff && acts[t] == 42);
            return uses.Count == 0 ? null : Of(uses.OrderByDescending(u => u.Value).First().Key);
        }

        Family Make(int tile)
        {
            var f = new Family { Ring = new bool[Count], Lessons = lessons.Where(l => !l.IsHill && l.Fill == tile).ToList() };
            bool taught = f.Lessons.Count > 0;
            int act = acts[tile];
            string marked;
            if (taught && (sorts[tile] == Cliff || sorts[tile] == Solid || sorts[tile] != Ground && !Marked.TryGetValue(act, out marked)))
            {
                f.Soft = true;
                f.Name = "Your pattern";
                f.Member = new bool[Count];
            }
            else if (sorts[tile] == Cliff || sorts[tile] == Solid)
            {
                if (sorts[tile] == Solid)
                {
                    // Corners of cliffs are not marked as cliffs. They only count if the original rooms use them as such.
                    var high = High();
                    return high != null && high.Member[tile] ? high : MassFamily(tile);
                }
                f.Name = "High ground";
                f.Raised = true;
                f.Lessons = lessons.Where(l => l.IsHill).ToList();
                taught = false;
                f.Fill = plain;
                f.Member = sorts.Select(s => s == Cliff).ToArray();
            }
            else if (sorts[tile] == Ground)
            {
                if (tile == plain) return null;
                f.Soft = true;
                f.Name = "Path";
                f.Member = PathLike(tile);
                if (f.Member == null && !taught) return null;
                if (f.Member == null) f.Member = new bool[Count];
            }
            else
            {
                string name;
                if (!Marked.TryGetValue(act, out name)) return null;
                f.Name = name;
                f.Member = Enumerable.Range(0, Count).Select(t => sorts[t] != Other || act != 16 ? acts[t] == act && sorts[t] != Solid && sorts[t] != Cliff && (sorts[t] == Wet) == (act == 16) : false).ToArray();
            }
            if (taught)
            {
                f.Fill = tile;
                foreach (var l in f.Lessons)
                    for (int i = 0; i < l.Tiles.Length; i++) if (l.Kinds[i] == AutoLesson.Middle && Usable(l, l.Tiles[i])) f.Member[l.Tiles[i]] = true;
                // Pieces of its edge can be nearly all path, such as the ones where it turns inwards, and so can others that look just like them.
                var edges = new HashSet<string>(f.Lessons.SelectMany(l => l.Tiles.Where((t, i) => l.Kinds[i] == AutoLesson.Edge)).Where(t => t != tile).Select(t => Sign(looks[t])));
                var middle = new HashSet<int>(f.Lessons.SelectMany(l => l.Tiles.Where((t, i) => l.Kinds[i] == AutoLesson.Middle)));
                for (int t = 0; t < Count; t++) if (f.Member[t] && !middle.Contains(t) && edges.Contains(Sign(looks[t]))) f.Member[t] = false;
                var first = f.Lessons[0];
                f.Details = first.Tiles.Where((t, i) => first.Kinds[i] == AutoLesson.Middle && Usable(first, t)).GroupBy(t => t).Where(g => g.Count() > 1 || g.Key == tile).SelectMany(g => g).ToArray();
            }
            if (!f.Raised && !taught)
            {
                var uses = Uses(t => f.Member[t]);
                if (uses.Values.Sum() < 12) return null; // too few to learn from
                // The plainest of the common ones, so that waves and stones are left to be drawn by hand.
                int most = uses.Values.Max();
                f.Fill = uses.Where(u => u.Value * 5 >= most).OrderBy(u => looks[u.Key].Distinct().Count()).ThenByDescending(u => u.Value).First().Key;
                if (f.Member[tile] && f.Soft) f.Fill = tile;
            }
            f.Learned = new Learned(this, f);
            if (!f.Learned.Any) return null;
            if (!f.Raised && !taught && !f.Soft && acts[f.Fill] == 15) Bare(f); // deep water has banks everywhere
            made.Add(f);
            return f;
        }

        /// <summary>
        /// Minish Woods' shallow water fills the low ground between ledges and has no bank: what lies beside it in the game is nearly always a wall.
        /// Edges learned from that are pieces of those walls, and look broken around a pond on open ground. Such water is drawn as it is.
        /// </summary>
        void Bare(Family f)
        {
            int walls = 0, open = 0;
            var uses = new Dictionary<int, int>();
            foreach (var m in samples)
                for (int i = 0; i < m.Tiles.Length; i++)
                {
                    int t = m.Tiles[i];
                    if (t < 0 || !f.Member[t]) continue;
                    Add(uses, t, 1);
                    for (int d = 0; d < 4; d++)
                    {
                        int x = i % m.W + (d == 0 ? -1 : d == 1 ? 1 : 0), y = i / m.W + (d == 2 ? -1 : d == 3 ? 1 : 0);
                        int n = x < 0 || y < 0 || x >= m.W || y >= m.H ? -1 : m.Tiles[y * m.W + x];
                        if (n < 0 || f.Member[n]) continue;
                        if (sorts[n] == Solid || sorts[n] == Cliff || sorts[n] == Wet) walls++; else open++;
                    }
                }
            if (walls < 12 || open * 3 > walls) return;
            f.Bare = true;
            int most = uses.Where(u => blocks[u.Key] == blocks[f.Fill]).Max(u => u.Value);
            f.Details = uses.Where(u => u.Value * 4 >= most && blocks[u.Key] == blocks[f.Fill]).OrderBy(u => u.Key).Select(u => u.Key).ToArray();
        }

        static readonly Dictionary<int, string> Marked = new Dictionary<int, string>
            { { 13, "Hole" }, { 15, "Shallow water" }, { 16, "Water" }, { 17, "Rushing water" }, { 18, "Ice" }, { 19, "Swamp" }, { 22, "Dust" }, { 23, "Dust" }, { 47, "Tall grass" }, { 90, "Lava" } };

        /// <summary>The tiles that are all path, for the path that this tile is a part of. Null if it is only ground.</summary>
        bool[] PathLike(int tile)
        {
            var ground = looks[plain].GroupBy(c => c).ToDictionary(g => g.Key, g => g.Count());
            int grass = ground.OrderByDescending(g => g.Value).First().Key;
            var path = new HashSet<int>(looks[tile].Where(c => !(ground.ContainsKey(c) && ground[c] >= 8)).GroupBy(c => c).Where(g => g.Count() >= 12).OrderByDescending(g => g.Count()).Take(4).Select(g => g.Key));
            if (path.Count == 0 || path.Any(IsFiller)) return null;
            var full = new bool[Count];
            var used = Uses(t => sorts[t] == Ground);
            for (int t = 0; t < Count; t++)
            {
                if (sorts[t] != Ground || !used.ContainsKey(t)) continue;
                full[t] = true;
                for (int q = 0; q < 4 && full[t]; q++)
                {
                    int on = 0, off = 0;
                    for (int i = 0; i < 64; i++)
                    {
                        int c = looks[t][(q / 2 * 8 + i / 8) * 16 + q % 2 * 8 + i % 8];
                        if (path.Contains(c)) on++; else if (c == grass) off++;
                    }
                    full[t] = on >= 29 && off <= 6;
                }
            }
            return full;
        }

        // ---- learning

        static int LessonPattern(AutoLesson l, int i)
        {
            return Pattern(l.Kinds.Select(k => k == AutoLesson.Middle).ToArray(), l.W, l.Tiles.Length / l.W, i % l.W, i / l.W, FlatView);
        }

        /// <summary>The middle of flat ground: the picked tile, with the tufts and stones of a lesson strewn in. A place always gets the same one.</summary>
        static int MiddleTile(Family f, int i)
        {
            if (f.Details.Length == 0) return f.Fill;
            uint n = unchecked((uint)i * 2654435761 + 12345);
            n = unchecked((n ^ n >> 15) * 2246822519);
            return f.Details[(n ^ n >> 13) % (uint)f.Details.Length];
        }

        static readonly int[][] FlatView = { new[] { 0, -1, 4 }, new[] { 0, 1, 4 }, new[] { -1, 0, 4 }, new[] { 1, 0, 4 }, new[] { -1, -1, 2 }, new[] { 1, -1, 2 }, new[] { -1, 1, 2 }, new[] { 1, 1, 2 } };
        // What a cliff tile depends on: x, y and how much it matters, in quarters for the far ones.
        static readonly int[][] HighView = { new[] { 0, -1, 16 }, new[] { 0, 1, 16 }, new[] { 0, 2, 16 }, new[] { -1, 0, 16 }, new[] { 1, 0, 16 }, new[] { -1, -1, 8 }, new[] { 1, -1, 8 }, new[] { -1, 1, 8 }, new[] { 1, 1, 8 },
            new[] { -1, 2, 8 }, new[] { 1, 2, 8 }, new[] { 0, -2, 2 }, new[] { 0, 3, 4 }, new[] { -2, 0, 2 }, new[] { 2, 0, 2 } };

        static int[][] View(Family f) { return f.Raised ? HighView : FlatView; }

        /// <summary>Bit 0 is the place itself, and the other bits are what it can see. Past the edge of a room, everything goes on as it was.</summary>
        static int Pattern(bool[] mask, int w, int h, int x, int y, int[][] view)
        {
            int p = mask[y * w + x] ? 1 : 0;
            for (int i = 0; i < view.Length; i++)
            {
                int a = Math.Max(0, Math.Min(w - 1, x + view[i][0])), b = Math.Max(0, Math.Min(h - 1, y + view[i][1]));
                if (mask[b * w + a]) p |= 2 << i;
            }
            return p;
        }

        /// <summary>True for places that need an edge tile: just outside of flat ground, or on the rim and walls of high ground.</summary>
        static bool OnEdge(int p, bool raised)
        {
            if (!raised) return (p & 1) == 0 && p != 0;
            const int near = 2 | 4 | 8 | 16 | 32 | 64 | 128 | 256 | 512 | 1024 | 2048;
            return (p & 1) != 0 && (p & near) != near;
        }

        static bool Middle(int p, bool raised) { return raised ? (p & 1) != 0 && !OnEdge(p, true) : p == 511; }

        /// <summary>
        /// The banks of water and holes are cliffs too, but the ground above them is not high for that. In the sky, the drop is the low ground.
        /// Land that such banks close in on every side is an island, though, and that is high ground: a hill that was drawn into a lake.
        /// </summary>
        int[] WithoutBanks(int[] tiles, int w, int h)
        {
            int n = tiles.Length;
            Func<int, int, bool> low = (x, y) => x >= 0 && y >= 0 && x < w && y < h && tiles[y * w + x] >= 0 && tiles[y * w + x] < Count && sorts[tiles[y * w + x]] != Cliff && Marked.ContainsKey(acts[tiles[y * w + x]]);
            // Pieces of land: everything but cliffs, water and holes.
            var land = new int[n];
            var open = new List<bool>();
            for (int i = 0; i < n; i++) land[i] = tiles[i] >= 0 && tiles[i] < Count && sorts[tiles[i]] == Cliff || low(i % w, i / w) ? -2 : -1;
            for (int start = 0; start < n; start++)
            {
                if (land[start] != -1) continue;
                var list = new List<int> { start };
                land[start] = open.Count;
                bool edge = false;
                for (int k = 0; k < list.Count; k++)
                {
                    int i = list[k], x = i % w, y = i / w;
                    if (x == 0 || y == 0 || x == w - 1 || y == h - 1) edge = true;
                    foreach (int o in Next(i, w, h)) if (land[o] == -1) { land[o] = open.Count; list.Add(o); }
                }
                open.Add(edge || list.Count * 2 > n);
            }
            Func<int, int, bool> island = (x, y) => x >= 0 && y >= 0 && x < w && y < h && (land[y * w + x] == -2 ? !low(x, y) : !open[land[y * w + x]]);
            return tiles.Select((t, i) =>
            {
                if (t < 0 || t >= Count || sorts[t] != Cliff) return t;
                int x = i % w, y = i / w, way = acts[t];
                return way == 43 && low(x, y - 1) && !island(x, y + 1) || way == 44 && low(x + 1, y) && !island(x - 1, y) || way == 45 && low(x - 1, y) && !island(x + 1, y) ? -1 : t;
            }).ToArray();
        }

        /// <summary>Where high ground is: cliffs tell which of their sides is up, and the ground between them follows the nearest one.</summary>
        bool[] HighMask(int[] tiles, int w, int h, bool[] known)
        {
            if (known != null && !Floats) tiles = WithoutBanks(tiles, w, h);
            var mask = new sbyte[tiles.Length];
            var wall = new bool[tiles.Length];
            Func<int, int, int> act = (x, y) => x < 0 || y < 0 || x >= w || y >= h || tiles[y * w + x] < 0 || tiles[y * w + x] >= Count ? 0 : acts[tiles[y * w + x]];
            for (int i = 0; i < tiles.Length; i++) { mask[i] = -1; wall[i] = tiles[i] >= 0 && tiles[i] < Count && (sorts[tiles[i]] == Cliff || known != null && known[tiles[i]]); }
            Action<int, int, sbyte> seed = (x, y, v) => { if (x >= 0 && y >= 0 && x < w && y < h && !wall[y * w + x] && mask[y * w + x] < 0) mask[y * w + x] = v; };
            // On Mount Crenel a row of rocks stands inside the rim, so the high ground starts one place further in.
            Func<int, int, bool> rock = (x, y) => crenel && x >= 0 && y >= 0 && x < w && y < h && Array.IndexOf(CrenelRocks, tiles[y * w + x]) >= 0;
            Action<int, int, int, int> up = (x, y, dx, dy) => { if (rock(x + dx, y + dy)) seed(x + 2 * dx, y + 2 * dy, 1); else seed(x + dx, y + dy, 1); };
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    switch (act(x, y))
                    {
                        case 42: seed(x, y + 1, 0); up(x, y, 0, -1); break;
                        case 43: seed(x, y - 1, 0); up(x, y, 0, 1); break;
                        case 44: seed(x + 1, y, 0); up(x, y, -1, 0); break;
                        case 45: seed(x - 1, y, 0); up(x, y, 1, 0); break;
                    }
            bool any = false;
            var next = new Queue<int>();
            for (int i = 0; i < tiles.Length; i++)
            {
                if (wall[i]) { mask[i] = 1; any = true; continue; }
                if (tiles[i] >= 0 && tiles[i] < Count && sorts[tiles[i]] == Solid)
                {
                    // A corner: solid, with a wall beside it and another one above or below it.
                    int x = i % w, y = i / w;
                    int l = act(x - 1, y), r = act(x + 1, y), u = act(x, y - 1), d = act(x, y + 1);
                    if ((l == 42 || l == 43 || r == 42 || r == 43) && (u == 44 || u == 45 || d == 44 || d == 45)) mask[i] = 1;
                }
                if (mask[i] >= 0) next.Enqueue(i);
            }
            if (!any) return new bool[tiles.Length];
            if (known != null) return Enclosed(mask, wall, tiles, w, h);
            while (next.Count > 0)
            {
                int i = next.Dequeue(), x = i % w, y = i / w;
                for (int d = 0; d < 4; d++)
                {
                    int a = x + (d == 0 ? 1 : d == 1 ? -1 : 0), b = y + (d == 2 ? 1 : d == 3 ? -1 : 0);
                    if (a < 0 || b < 0 || a >= w || b >= h || mask[b * w + a] >= 0) continue;
                    mask[b * w + a] = mask[i];
                    next.Enqueue(b * w + a);
                }
            }
            return mask.Select(m => m == 1).ToArray();
        }

        /// <summary>
        /// The same for a room that is being drawn, where walls may stand open or alone: ground that is bounded by walls is one piece.
        /// Where a piece is high by one wall and low by another, only the ground close to the wall follows it.
        /// </summary>
        bool[] Enclosed(sbyte[] mask, bool[] wall, int[] tiles, int w, int h)
        {
            var high = mask.Select(m => m == 1).ToArray();
            var stairs = tiles.Select(t => t >= 0 && t < Count && (acts[t] == 38 || acts[t] == 63 || acts[t] == 80 || acts[t] == 81 || acts[t] == 83)).ToArray();
            var seen = new bool[tiles.Length];
            for (int start = 0; start < tiles.Length; start++)
            {
                if (seen[start] || wall[start]) continue;
                var piece = new List<int> { start };
                seen[start] = true;
                int up = 0, down = 0;
                for (int k = 0; k < piece.Count; k++)
                {
                    int i = piece[k];
                    if (mask[i] == 1) up++; else if (mask[i] == 0) down++;
                    foreach (int o in Next(i, w, h))
                        if (!seen[o] && !wall[o] && stairs[o] == stairs[i]) { seen[o] = true; piece.Add(o); }
                }
                if (up > down * 2) { foreach (int i in piece) high[i] = true; continue; }
                if (up == 0) continue;
                var near = piece.Where(i => mask[i] >= 0).ToDictionary(i => i, i => mask[i]);
                var edge = near.Keys.ToList();
                for (int step = 0; step < 3; step++)
                {
                    var more = new List<int>();
                    foreach (int i in edge)
                        foreach (int o in Next(i, w, h))
                            if (!wall[o] && stairs[o] == stairs[i] && !near.ContainsKey(o)) { near[o] = near[i]; more.Add(o); }
                    edge = more;
                }
                foreach (var n in near) high[n.Key] = n.Value == 1;
            }
            return high;
        }

        static IEnumerable<int> Next(int i, int w, int h)
        {
            if (i % w > 0) yield return i - 1;
            if (i % w < w - 1) yield return i + 1;
            if (i >= w) yield return i - w;
            if (i + w < w * h) yield return i + w;
        }

        /// <summary>Where a room has this sort of ground now.</summary>
        public bool[] MaskOf(Family f, int[] tiles, int w)
        {
            if (f.Raised) return HighMask(tiles, w, tiles.Length / w, f.Member);
            return tiles.Select(t => t >= 0 && t < Count && f.Member[t]).ToArray();
        }

        internal class Choice { public int[] Tiles; public double[] Cost; public int Id; }

        internal class Learned
        {
            readonly AutoTiles area;
            readonly Family family;
            readonly bool[] good = new bool[Count];
            readonly Dictionary<int, Dictionary<int, int>> seen = new Dictionary<int, Dictionary<int, int>>(); // pattern, then tile
            readonly Dictionary<int, int> right = new Dictionary<int, int>(), down = new Dictionary<int, int>(); // pairs of tiles
            readonly int[][] beside = { new int[Count * 10], new int[Count * 10], new int[Count * 10], new int[Count * 10] }; // tile, and the sort of tile to its right, left, below and above
            readonly int[] uses = new int[Count];
            readonly Dictionary<int, Choice> choices = new Dictionary<int, Choice>();
            readonly Dictionary<long, double[,]> fits = new Dictionary<long, double[,]>();
            public readonly bool Any;
            readonly HashSet<int> taught = new HashSet<int>(); // patterns that a lesson shows
            const int Weight = 200; // how much more one place of a lesson counts than one of an original room

            public Learned(AutoTiles area, Family f)
            {
                this.area = area;
                family = f;
                var view = View(f);
                var masks = area.samples.Select(s => f.Raised ? null : area.MaskOf(f, s.Tiles, s.W)).ToList();
                var talls = new Dictionary<int, int>();
                var near = new int[Count];
                var patterns = new List<int[]>();
                for (int k = 0; k < masks.Count; k++)
                {
                    var s = area.samples[k];
                    var ps = f.Raised ? area.HighPatterns(s.Tiles, s.W, talls) : new int[s.Tiles.Length];
                    for (int i = 0; i < ps.Length; i++)
                    {
                        if (!f.Raised) ps[i] = Pattern(masks[k], s.W, s.H, i % s.W, i / s.W, view);
                        int t = s.Tiles[i];
                        if (t < 0) continue;
                        uses[t]++;
                        if (f.Raised ? ps[i] != 0 : OnEdge(ps[i], false)) near[t]++;
                    }
                    patterns.Add(ps);
                }
                var wet = new int[Count];
                foreach (var s in area.samples)
                    for (int i = 0; i < s.Tiles.Length; i++)
                    {
                        int x = i % s.W;
                        if (s.Tiles[i] >= 0 && new[] { x > 0 ? i - 1 : -1, x < s.W - 1 ? i + 1 : -1, i - s.W, i + s.W }.Any(o => o >= 0 && o < s.Tiles.Length && s.Tiles[o] >= 0 && area.sorts[s.Tiles[o]] == Wet)) wet[s.Tiles[i]]++;
                    }
                bool dark = area.looks[area.plain].Contains(Black);
                var colors = Colors(f);
                for (int t = 0; t < Count; t++)
                {
                    if (uses[t] == 0) continue;
                    int sort = area.sorts[t];
                    double share = near[t] / (double)uses[t];
                    if (t == area.plain) good[t] = true;
                    else if (area.looks[t].Any(IsFiller)) good[t] = false;
                    else if (!dark && !f.Member[t] | f.Raised && area.looks[t].Count(c => c == Black) >= 64) good[t] = false; // the edge of the map
                    else if (f.Soft) good[t] = sort == Ground && (f.Member[t] || share >= .4);
                    else
                        good[t] = (f.Member[t] && !f.Raised || uses[t] >= 2) && (f.Member[t] && !f.Raised || area.looks[t].Distinct().Count() > 1)
                            && area.looks[t].Count(colors.Contains) >= 231
                            && (f.Raised ? share >= .5 : sort == Solid ? share >= .5 : sort != Ground || f.Member[t] || share >= .4);
                    if (good[t] && t != area.plain && !f.Member[t] && share >= .4) f.Ring[t] = true;
                }
                if (f.Raised && area.crenel) foreach (int t in CrenelRocks) if (uses[t] > 0 && !area.pink[t]) good[t] = true; // the rocks inside its rims
                if (f.Raised)
                {
                    // From now on the solid corners count as cliffs too.
                    for (int t = 0; t < Count; t++) if (f.Ring[t] && area.sorts[t] == Solid) f.Member[t] = true;
                    f.Ring = new bool[Count];
                    // Open ground of any look counts as plain ground, which stands for "no cliff tile here".
                    for (int t = 0; t < Count; t++) if (t != area.plain && area.sorts[t] == Ground) { uses[area.plain] += uses[t]; uses[t] = 0; }
                    int most = talls.Count == 0 ? 0 : talls.Values.Max();
                    f.Tall = f.UsualTall = talls.Count == 0 ? 2 : talls.Where(n => n.Value == most).Min(n => n.Key);
                }
                for (int k = 0; k < masks.Count; k++)
                {
                    var s = area.samples[k];
                    for (int i = 0; i < s.Tiles.Length; i++)
                    {
                        int t = s.Tiles[i];
                        if (t < 0) continue;
                        if (i % s.W + 1 < s.W) Pair(Same(t), Same(s.Tiles[i + 1]), right, 0);
                        if (i + s.W < s.Tiles.Length) Pair(Same(t), Same(s.Tiles[i + s.W]), down, 2);
                        t = Same(t);
                        if (!good[t] || !Allowed(patterns[k][i], t)) continue;
                        Dictionary<int, int> tiles;
                        if (!seen.TryGetValue(patterns[k][i], out tiles)) seen[patterns[k][i]] = tiles = new Dictionary<int, int>();
                        Add(tiles, t, 1);
                    }
                }
                if (f.Raised && area.crenel)
                {
                    int back = HighKey(0, new[] { 0, 1, 1, 1, 0, 0, 1, 1 }); // high ground everywhere but behind it
                    var rocks = CrenelRocks.Where(t => !area.pink[t]).ToList();
                    if (rocks.Count > 0) seen[back] = rocks.ToDictionary(t => t, t => 1000);
                    foreach (int t in rocks) f.Member[t] = true;
                }
                foreach (var l in f.Lessons) if (l.IsHill) TakeHill(l); else Take(l);
                int middles = !f.Raised && !f.Soft && seen.ContainsKey(511) ? seen[511].Values.Sum() : 0;
                if (f.Lessons.Count > 0) { Any = true; return; }
                if (!f.Raised && !f.Soft && middles < 8) return; // too little of it to learn from
                Any = seen.Any(p => (f.Raised ? HighEdge(p.Key) : OnEdge(p.Key, false)) && p.Value.Keys.Any(t => t != area.plain)) || !f.Raised && !f.Soft;
            }

            /// <summary>Learns from a patch. What a newer lesson showed is not changed by an older one.</summary>
            void Take(AutoLesson l)
            {
                Func<int, int> at = i => l.Kinds[i] == AutoLesson.Unknown ? -1 : l.Kinds[i] == AutoLesson.Outside ? area.plain : area.Usable(l, l.Tiles[i]) ? l.Tiles[i] : -1;
                var mine = new HashSet<int>();
                for (int i = 0; i < l.Tiles.Length; i++)
                {
                    int t = at(i);
                    if (t < 0) continue;
                    if (i % l.W + 1 < l.W) for (int n = 0; n < Weight; n++) Pair(t, at(i + 1), right, 0);
                    if (i + l.W < l.Tiles.Length) for (int n = 0; n < Weight; n++) Pair(t, at(i + l.W), down, 2);
                    int p = LessonPattern(l, i);
                    uses[t] += Weight;
                    if (l.Kinds[i] == AutoLesson.Edge) { if (!family.Member[t]) family.Ring[t] = true; }
                    else if (l.Kinds[i] == AutoLesson.Middle) family.Ring[t] = false;
                    good[t] = true;
                    if (l.Kinds[i] == AutoLesson.Outside || p == 0 || taught.Contains(p) && !mine.Contains(p)) continue;
                    if (mine.Add(p)) { taught.Add(p); }
                    Dictionary<int, int> tiles;
                    if (!seen.TryGetValue(p, out tiles)) seen[p] = tiles = new Dictionary<int, int>();
                    Add(tiles, t, Weight);
                }
            }

            bool tallTaught;

            /// <summary>
            /// Learns from a hill that was finished by hand: its cliffs are read as levels, like a room of the game.
            /// A shape that the hill shows is from then on drawn as the hill has it, and so is the height of its wall.
            /// </summary>
            void TakeHill(AutoLesson l)
            {
                var talls = new Dictionary<int, int>();
                var ps = area.HighPatterns(l.Tiles, l.W, talls);
                int h = l.Tiles.Length / l.W;
                var mine = new HashSet<int>();
                for (int i = 0; i < ps.Length; i++)
                {
                    if (!area.Usable(l, l.Tiles[i])) continue; // it shows something else in this room
                    int t = Same(l.Tiles[i]), x = i % l.W, y = i / l.W;
                    if (x + 1 < l.W && area.Usable(l, l.Tiles[i + 1])) for (int n = 0; n < Weight; n++) Pair(t, Same(l.Tiles[i + 1]), right, 0);
                    if (y + 1 < h && area.Usable(l, l.Tiles[i + l.W])) for (int n = 0; n < Weight; n++) Pair(t, Same(l.Tiles[i + l.W]), down, 2);
                    uses[t] += Weight;
                    int p = ps[i];
                    if (p == 0 || x == 0 || y == 0 || x == l.W - 1 || y == h - 1) continue; // the rim of the box does not show what is around it
                    if (taught.Contains(p) && !mine.Contains(p)) continue;
                    if (mine.Add(p)) { taught.Add(p); seen.Remove(p); }
                    if (t != area.plain) { good[t] = true; family.Member[t] = true; }
                    Dictionary<int, int> tiles;
                    if (!seen.TryGetValue(p, out tiles)) seen[p] = tiles = new Dictionary<int, int>();
                    Add(tiles, t, Weight);
                }
                if (!tallTaught && talls.Count > 0)
                {
                    int most = talls.Values.Max();
                    family.Tall = family.UsualTall = talls.Where(n => n.Value == most).Min(n => n.Key);
                    tallTaught = true;
                }
            }

            Dictionary<int, int> most;

            /// <summary>
            /// True if the rooms of the game, or a lesson, show this tile at just such a place, and not as a rare exception among the places where the tile lies.
            /// The rail of a bridge is at home where it meets the water. Plain water is not at home on a bank, although a few places of the game show it there.
            /// </summary>
            public bool AtHome(int p, int t)
            {
                Dictionary<int, int> here;
                int count, top;
                return Draws(t) && seen.TryGetValue(p, out here) && here.TryGetValue(Same(t), out count) && most.TryGetValue(Same(t), out top) && count * 10 >= top;
            }

            /// <summary>True for a tile that Auto edges can draw as a part of this ground or of its edge.</summary>
            public bool Draws(int t)
            {
                if (most == null)
                {
                    most = new Dictionary<int, int>();
                    foreach (var tiles in seen.Values)
                        foreach (var n in tiles) { int had; most.TryGetValue(n.Key, out had); if (n.Value > had) most[n.Key] = n.Value; }
                }
                return most.ContainsKey(Same(t));
            }

            /// <summary>True for a tile that can stand on the bank of this water, and not only there.</summary>
            public bool Good(int t) { return good[t]; }

            /// <summary>For high ground, every open ground is the same.</summary>
            int Same(int t) { return family.Raised && t >= 0 && area.sorts[t] == Ground ? area.plain : t; }

            void Pair(int a, int b, Dictionary<int, int> into, int way)
            {
                if (b < 0) return;
                Add(into, a * Count + b, 1);
                beside[way][a * 10 + area.sorts[b]]++;
                beside[way + 1][b * 10 + area.sorts[a]]++;
            }

            bool Allowed(int p, int t)
            {
                int sort = area.sorts[t];
                if (family.Raised) return (p & 1) != 0 && (sort == Cliff || sort == Solid || t == area.plain);
                if ((p & 1) != 0) return family.Member[t];
                return sort == Ground || !family.Soft && (sort == Cliff || sort == Solid);
            }

            /// <summary>The colors of the usual tiles, so that a stump or a fence that happens to stand on an edge is left out.</summary>
            HashSet<int> Colors(Family f)
            {
                var colors = new HashSet<int>(area.looks[area.plain]);
                foreach (var which in new Func<int, bool>[] { t => area.sorts[t] == Cliff, t => !f.Raised && f.Member[t] })
                {
                    var found = area.Uses(which).OrderByDescending(u => u.Value).ToList();
                    int all = found.Sum(u => u.Value), sum = 0;
                    foreach (var u in found)
                    {
                        if (sum >= all * .9) break;
                        colors.UnionWith(area.looks[u.Key]);
                        sum += u.Value;
                    }
                }
                colors.RemoveWhere(IsFiller);
                return colors;
            }

            /// <summary>The tiles that suit a pattern, with a cost for each. Patterns that were never seen borrow from the most alike ones.</summary>
            public Choice For(int p)
            {
                Choice c;
                if (choices.TryGetValue(p, out c)) return c;
                var view = View(family);
                var score = new Dictionary<int, double>();
                foreach (var other in seen)
                {
                    if (((other.Key ^ p) & 1) != 0) continue;
                    double apart = family.Raised ? HighApart(other.Key, p) : 0;
                    if (!family.Raised) for (int i = 0; i < view.Length; i++) if (((other.Key ^ p) >> i + 1 & 1) != 0) apart += view[i][2];
                    double weight = Math.Exp(-1.2 * apart);
                    foreach (var t in other.Value)
                    {
                        double was;
                        score.TryGetValue(t.Key, out was);
                        score[t.Key] = was + t.Value * weight;
                    }
                }
                var best = score.OrderByDescending(s => s.Value).ThenBy(s => s.Key).Take(14).ToList();
                var tiles = best.Select(b => b.Key).ToList();
                var cost = best.Select(b => -Math.Log(b.Value / best[0].Value)).ToList();
                if ((p & 1) == 0)
                {
                    double leave = (p & (2 | 4 | 8 | 16)) != 0 || taught.Contains(p) ? 8 : family.Lessons.Count > 0 ? 4 : 1; // leaving the ground plain is fine at a corner, but not along a side
                    int at = tiles.IndexOf(area.plain);
                    if (at >= 0) cost[at] = Math.Min(cost[at], leave); else { tiles.Add(area.plain); cost.Add(leave); }
                }
                return choices[p] = c = new Choice { Tiles = tiles.ToArray(), Cost = cost.ToArray(), Id = choices.Count + 1 };
            }

            /// <summary>How badly each two tiles of two places go together. Way 0 is to the right, 2 is below.</summary>
            public double[,] Fit(Choice a, Choice b, int way)
            {
                long key = ((long)a.Id << 32 | (uint)b.Id) * 2 + (way == 0 ? 0 : 1);
                double[,] fit;
                if (fits.TryGetValue(key, out fit)) return fit;
                fit = new double[a.Tiles.Length, b.Tiles.Length];
                for (int i = 0; i < a.Tiles.Length; i++)
                    for (int j = 0; j < b.Tiles.Length; j++)
                    {
                        int n, s = a.Tiles[i], t = b.Tiles[j];
                        (way == 0 ? right : down).TryGetValue(s * Count + t, out n);
                        // For high ground, plain ground means "no cliff tile here": it only asks that a wall does not stop for nothing.
                        if (family.Raised && (s == area.plain || t == area.plain)) fit[i, j] = s == t ? 0 : 2.5;
                        else fit[i, j] = Math.Min(6, -Math.Log((n + .01) / (Math.Min(uses[s], uses[t]) + 1)));
                    }
                return fits[key] = fit;
            }

            /// <summary>How badly a tile goes with one that stays as it is.</summary>
            public double Beside(int tile, int other, int way)
            {
                if (other < 0 || other >= Count) return 0;
                if (family.Ring[other] || family.Member[other])
                {
                    int n;
                    (way < 2 ? right : down).TryGetValue(way % 2 == 0 ? tile * Count + other : other * Count + tile, out n);
                    return Math.Min(6, -Math.Log((n + .01) / (Math.Min(uses[tile], uses[other]) + 1)));
                }
                if (family.Raised) return 0; // what stands around a hill says little about its cliffs
                return 1.5 * Math.Min(4, -Math.Log((beside[way][tile * 10 + area.sorts[other]] + .05) / (uses[tile] + 1)));
            }
        }

        // ---- drawing

        /// <summary>The tiles of a layer after ground was added at some places, or taken away. Only places whose surroundings changed get new tiles.</summary>
        public int[] Draw(Family f, int[] tiles, int w, ICollection<int> places, bool remove, int start = -1, ICollection<int> corners = null)
        {
            if (!remove && !f.Raised && f.Mass == null)
            {
                // Drawn into something that has pieces for lying on this, it is that thing which makes the edge:
                // shallow water in deep water, or deep water in shallow water, is the other water taken away.
                var into = new Dictionary<Family, List<int>>();
                foreach (int i in places)
                {
                    int t = tiles[i];
                    if (t < 0 || t >= Count || f.Member[t]) continue;
                    var g = Of(t);
                    if (g == null || g == f || g.Corners == null || !g.Member[t] || !g.Corners.Sets.Any(s => f.Member[s.Ground])) continue;
                    if (!into.ContainsKey(g)) into[g] = new List<int>();
                    into[g].Add(i);
                }
                if (into.Count > 0)
                {
                    var rest = new HashSet<int>(places);
                    foreach (var g in into)
                    {
                        var set = g.Key.Corners.Sets.First(s => f.Member[s.Ground]);
                        tiles = DrawCorners(g.Key, tiles, w, g.Value, true, null, false, set);
                        foreach (int i in g.Value) { rest.Remove(i); if (tiles[i] == set.Ground) tiles[i] = f.Corners != null || f.Soft ? MiddleTile(f, i) : f.Fill; }
                    }
                    if (rest.Count == 0) return tiles;
                    places = rest;
                }
            }
            if (f.Corners != null) return DrawCorners(f, tiles, w, places, remove, corners);
            if (f.Mass != null) return DrawMass(f, tiles, w, places, remove);
            int h = tiles.Length / w;
            var view = View(f);
            if (f.Raised && places.Count == 0) return (int[])tiles.Clone();
            var old = f.Raised ? null : MaskOf(f, tiles, w);
            var mask = f.Raised ? null : (bool[])old.Clone();
            if (!f.Raised) foreach (int i in places) mask[i] = !remove;
            // High ground is drawn by levels, so that a hill can stand on a hill.
            bool[] walls = null;
            int[] was = f.Raised ? HighLevels(tiles, w, h, f.Member, out walls) : null, now = f.Raised ? Raise(f, walls, was, w, h, places, remove, start) : null;
            if (f.Raised && now.SequenceEqual(was)) return (int[])tiles.Clone(); // nothing to raise or lower
            int steps = f.Raised ? Math.Max(1, Enumerable.Range(0, now.Length).Max(i => now[i] - was[i])) : 1;
            var result = (int[])tiles.Clone();
            var near = new HashSet<int>();
            Terrain before = f.Raised ? LevelTerrain(was, w, h, f.Tall) : null, after = f.Raised ? LevelTerrain(now, w, h, f.Tall) : null;
            if (f.Raised)
            {
                before.Fringe = after.Fringe = crenel;
                before.Wet = WetOf(tiles);
                after.Wet = (bool[])before.Wet.Clone();
                if (!remove) foreach (int i in places) after.Wet[i] = false; // the water under a new hill is gone
            }
            foreach (int i in places)
                for (int y = Math.Max(0, i / w - (f.Raised ? f.Tall * steps + 2 : 3)); y <= Math.Min(h - 1, i / w + 2); y++)
                    for (int x = Math.Max(0, i % w - 2); x <= Math.Min(w - 1, i % w + 2); x++) near.Add(y * w + x);
            var touched = places as HashSet<int> ?? new HashSet<int>(places);
            var open = new Dictionary<int, Choice>();
            foreach (int i in near)
            {
                int p = f.Raised ? PlaceOf(after, i % w, i / w) : Pattern(mask, w, h, i % w, i / w, view), t = tiles[i];
                bool mine = touched.Contains(i);
                if (!mine && p == (f.Raised ? PlaceOf(before, i % w, i / w) : Pattern(old, w, h, i % w, i / w, view))) continue;
                bool known = t >= 0 && t < Count;
                if (f.Raised)
                {
                    // A drop or water that comes to lie under high ground is ground from then on: a hill drawn into a lake is an island.
                    // Water that was on high ground before the stroke is a pond up there, and stays.
                    bool hole = known && sorts[t] != Cliff && sorts[t] != Solid && (acts[t] == 13 || mine && (sorts[t] == Wet || acts[t] == 15 || acts[t] == 17));
                    if (HighPlace(p)) { open[i] = f.Learned.For(p); if (known && f.Member[t] || hole) result[i] = plain; }
                    else if (known && f.Member[t]) result[i] = plain; // an edge once, and open ground now
                    // High ground over a drop has a floor: a cloud drawn in the sky can be walked on.
                    else if ((now[i] > was[i] || mine && !remove) && hole) result[i] = plain;
                    // And where it is taken away again, the drop is back.
                    if (now[i] < was[i] && mine) { int drop = DropBeside(tiles, was.Select(l => l > now[i]).ToArray(), w, h, i); if (drop >= 0) result[i] = drop; }
                    continue;
                }
                if ((p & 1) != 0 && f.Soft) { if (!(known && f.Member[t])) result[i] = MiddleTile(f, i); continue; }
                if (Middle(p, false)) { if (!(known && f.Member[t] && IsMiddle(f, t))) result[i] = MiddleTile(f, i); continue; }
                if ((p & 1) != 0 && f.Bare) { if (!(known && f.Member[t])) result[i] = MiddleTile(f, i); continue; }
                if ((p & 1) != 0) { open[i] = f.Learned.For(p); result[i] = f.Fill; continue; }
                bool ring = known && (f.Ring[t] || IsBank(f, tiles, old, w, h, i));
                if (mine || ring || known && f.Member[t]) result[i] = Around(f, tiles, w, h, i);
                if (p == 0 || f.Bare) continue;
                // Trees, houses, cliffs and so on stay.
                if (mine || ring || known && sorts[t] == Ground && !IsOtherPath(f, t)) open[i] = f.Learned.For(p);
            }
            if (open.Count > 0) Solve(f, result, w, h, open);
            if (!f.Raised) Rewet(tiles, result, w, h, near);
            // Whatever was learned and however: a tile that shows pink in this room is never put down.
            for (int i = 0; i < result.Length; i++) if (result[i] != tiles[i] && IsPink(result[i])) result[i] = tiles[i];
            return result;
        }

        /// <summary>
        /// A cliff that comes to stand in water gets the foot that the game gives it there, and its dry foot again when the water goes.
        /// Only the cliffs around the places that changed are looked at, and only those that the stroke left as they were.
        /// </summary>
        void Rewet(int[] tiles, int[] result, int w, int h, HashSet<int> near)
        {
            bool[] was = WetOf(tiles), now = WetOf(result);
            var changed = near.Where(i => was[i] != now[i]).ToList();
            if (changed.Count == 0) return;
            var high = High();
            if (high == null) return;
            var places = new HashSet<int>();
            foreach (int i in changed)
                foreach (int o in Next(i, w, h))
                    if (result[o] == tiles[o] && result[o] >= 0 && result[o] < Count && (sorts[result[o]] == Cliff || high.Member[result[o]])) places.Add(o);
            if (places.Count == 0) return;
            Terrain before = ReadTerrain(tiles, w, h), after = ReadTerrain(result, w, h);
            var open = new Dictionary<int, Choice>();
            foreach (int i in places)
            {
                int p = HighPattern(after, i % w, i / w);
                if (((p ^ HighPattern(before, i % w, i / w)) >> WetAt & 1) != 0 && HighPlace(p)) open[i] = high.Learned.For(p);
            }
            if (open.Count > 0) Solve(high, result, w, h, open);
        }

        /// <summary>The tile of the drop that the nearest low ground is, or -1 if that is ground to walk on.</summary>
        int DropBeside(int[] tiles, bool[] high, int w, int h, int i)
        {
            int x = i % w, y = i / w, best = -1, least = int.MaxValue;
            for (int o = 0; o < tiles.Length; o++)
            {
                int t = tiles[o];
                if (high[o] || t < 0 || t >= Count || sorts[t] == Cliff || sorts[t] == Solid) continue;
                int far = Math.Max(Math.Abs(o % w - x), Math.Abs(o / w - y));
                if (far < least) { least = far; best = t; }
            }
            return best >= 0 && acts[best] == 13 ? best : -1;
        }

        /// <summary>True for the open sky under an area of clouds: the drop that Link falls into.</summary>
        public bool IsSky(int tile) { return tile >= 0 && tile < Count && Floats && sorts[tile] != Cliff && acts[tile] == 13; }

        /// <summary>True for an area in the sky: most of its rooms is a drop, and the ground is what floats in it.</summary>
        public bool Floats
        {
            get
            {
                if (floats == 0) floats = Uses(t => sorts[t] != Cliff && acts[t] == 13).Values.Sum() > Uses(t => sorts[t] == Ground).Values.Sum() ? 1 : -1;
                return floats > 0;
            }
        }
        int floats;

        /// <summary>The open ground that lies around a place, such as dirt, for where an edge goes away.</summary>
        int Around(Family f, int[] tiles, int w, int h, int i)
        {
            var found = new Dictionary<int, int>();
            for (int y = Math.Max(0, i / w - 2); y <= Math.Min(h - 1, i / w + 2); y++)
                for (int x = Math.Max(0, i % w - 2); x <= Math.Min(w - 1, i % w + 2); x++)
                {
                    int t = tiles[y * w + x];
                    if (t >= 0 && t < Count && sorts[t] == Ground && !f.Member[t] && !f.Ring[t] && !made.Any(m => !m.Raised && (m.Member[t] || m.Ring[t]))) Add(found, t, 1);
                }
            int plains;
            found.TryGetValue(plain, out plains);
            var most = found.OrderByDescending(n => n.Value).ThenBy(n => n.Key).FirstOrDefault();
            return most.Value >= 3 && most.Value > plains ? most.Key : plain;
        }

        /// <summary>Edges are drawn inside of the water, so a rim tile must go once it is in the middle.</summary>
        bool IsMiddle(Family f, int t)
        {
            if (f.Soft) return true;
            var middle = f.Learned.For(511);
            int at = Array.IndexOf(middle.Tiles, t);
            return at >= 0 && middle.Cost[at] < 4;
        }

        /// <summary>Takes away paths, water and so on, for drawing plain ground.</summary>
        public int[] Clear(int[] tiles, int w, ICollection<int> places)
        {
            var near = new HashSet<int>();
            foreach (int i in places) for (int y = -1; y <= 1; y++) for (int x = -1; x <= 1; x++) if (i % w + x >= 0 && i % w + x < w && i / w + y >= 0 && (i / w + y) * w < tiles.Length) near.Add(i + y * w + x);
            foreach (var f in near.Select(i => tiles[i]).Distinct().ToList().Select(Of).Where(f => f != null && !f.Raised && f.Mass == null).Distinct().ToList())
                if (places.Any(i => tiles[i] >= 0 && tiles[i] < Count && (f.Member[tiles[i]] || f.Ring[tiles[i]]))) tiles = Draw(f, tiles, w, places, true);
            return tiles;
        }

        /// <summary>A cliff tile that stands right at the water and is not a part of a taller wall.</summary>
        bool IsBank(Family f, int[] tiles, bool[] mask, int w, int h, int i)
        {
            int t = tiles[i], x = i % w, y = i / w;
            if (f.Soft || sorts[t] != Cliff || !f.Learned.Good(t) || (Pattern(mask, w, h, x, y, FlatView) & ~1) == 0) return false;
            return acts[t] != 42 || y == 0 || tiles[i - w] < 0 || tiles[i - w] >= Count || acts[tiles[i - w]] != 42 || sorts[tiles[i - w]] != Cliff;
        }

        bool IsOtherPath(Family f, int t) { return made.Any(m => m != f && !m.Raised && m.Member[t]); }

        /// <summary>Finds the tiles that fit their places and each other best, by letting neighbours tell each other what they would like until they agree.</summary>
        void Solve(Family f, int[] tiles, int w, int h, Dictionary<int, Choice> open)
        {
            var at = open.Keys.OrderBy(i => i).ToArray();
            var index = new Dictionary<int, int>();
            for (int k = 0; k < at.Length; k++) index[at[k]] = k;
            var pick = at.Select(i => open[i]).ToArray();
            var own = pick.Select(c => (double[])c.Cost.Clone()).ToArray();
            var beside = new int[at.Length][]; // right, left, below, above
            var said = new double[at.Length][][];
            for (int k = 0; k < at.Length; k++)
            {
                beside[k] = new[] { -1, -1, -1, -1 };
                said[k] = new double[4][];
                int x = at[k] % w, y = at[k] / w;
                for (int d = 0; d < 4; d++)
                {
                    said[k][d] = new double[pick[k].Tiles.Length];
                    int a = x + (d == 0 ? 1 : d == 1 ? -1 : 0), b = y + (d == 2 ? 1 : d == 3 ? -1 : 0), other;
                    if (a < 0 || b < 0 || a >= w || b >= h) continue;
                    if (index.TryGetValue(b * w + a, out other)) { beside[k][d] = other; continue; }
                    for (int i = 0; i < own[k].Length; i++) own[k][i] += f.Learned.Beside(pick[k].Tiles[i], tiles[b * w + a], d);
                }
            }
            for (int round = 0; round < 24; round++)
            {
                var next = new double[at.Length][][];
                for (int k = 0; k < at.Length; k++) next[k] = new double[4][];
                double moved = 0;
                for (int k = 0; k < at.Length; k++)
                    for (int d = 0; d < 4; d++)
                    {
                        int o = beside[k][d];
                        if (o < 0) { next[k][d] = said[k][d]; continue; }
                        int back = d ^ 1, n = pick[k].Tiles.Length, m = pick[o].Tiles.Length;
                        // d is where the neighbour is, so the pair is this tile and then that one, or the other way round.
                        bool first = d == 0 || d == 2;
                        var fit = first ? f.Learned.Fit(pick[k], pick[o], d) : f.Learned.Fit(pick[o], pick[k], d - 1);
                        var likes = new double[m];
                        for (int j = 0; j < m; j++)
                            likes[j] = own[o][j] + said[o][0][j] + said[o][1][j] + said[o][2][j] + said[o][3][j] - said[o][back][j];
                        var tell = new double[n];
                        double low = double.MaxValue;
                        for (int i = 0; i < n; i++)
                        {
                            double best = double.MaxValue;
                            for (int j = 0; j < m; j++) best = Math.Min(best, likes[j] + (first ? fit[i, j] : fit[j, i]));
                            tell[i] = best;
                            low = Math.Min(low, best);
                        }
                        for (int i = 0; i < n; i++)
                        {
                            tell[i] = .5 * (tell[i] - low) + .5 * said[k][d][i];
                            moved = Math.Max(moved, Math.Abs(tell[i] - said[k][d][i]));
                        }
                        next[k][d] = tell;
                    }
                said = next;
                if (moved < .01) break;
            }
            for (int k = 0; k < at.Length; k++)
            {
                int best = 0;
                double low = double.MaxValue;
                for (int i = 0; i < pick[k].Tiles.Length; i++)
                {
                    double cost = own[k][i] + said[k].Sum(s => s[i]);
                    if (cost < low) { low = cost; best = i; }
                }
                if (pick[k].Tiles.Length == 0) continue;
                // Plain ground stays the ground that it was.
                if (pick[k].Tiles[best] != plain || tiles[at[k]] < 0 || tiles[at[k]] >= Count || sorts[tiles[at[k]]] != Ground && !f.Raised) tiles[at[k]] = pick[k].Tiles[best];
            }
        }
    }
}
