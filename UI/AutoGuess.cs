using System;
using System.Collections.Generic;
using System.Linq;
using MinishMaker.Core;

namespace MinishMaker.UI
{
    /// <summary>
    /// The best guess of the Auto brush, for a tile that nothing else knows: a hedge, a garden wall, a flower bed.
    /// Nothing about the art is known beforehand. The rooms of the game are read on both layers, and the picked tile says which thing is meant:
    /// the tiles that the game nearly always lays on it or right beside it are the same thing. Where that thing lies in the rooms is its shape,
    /// and the rooms show which tiles stand at each kind of place of such a shape: on a rim, at a corner, in a face, in the middle.
    /// A stroke is a shape too, and gets the tiles of the places most like its own, picked so that neighbours go together as they do in the game.
    /// Nothing extra is saved: the shape is read back from the tiles of the room.
    /// </summary>
    public class AutoGuess
    {
        const int Count = AutoTiles.Count;
        const int Open = 0, Solid = 1, Other = 2, Nothing = 3; // what a tile is to Link
        const double Share = .8;   // how much of a tile must lie on or beside a thing to be a part of it
        const int Wide = Count + 1, Keep = Count; // a pair of tiles is top * Wide + bottom. Keep stands for the open ground that a thing hangs over, whatever it is
        const int Most = 150;      // a thing of more kinds of tiles than this is many things that happen to touch
        const int Least = 3;       // a tile that the game lays less often is a piece of one picture, and no thing to draw shapes with
        // What a place depends on: x, y and how much it matters.
        static readonly int[][] View = { new[] { 0, -1, 4 }, new[] { 0, 1, 4 }, new[] { -1, 0, 4 }, new[] { 1, 0, 4 }, new[] { -1, -1, 2 }, new[] { 1, -1, 2 }, new[] { -1, 1, 2 }, new[] { 1, 1, 2 },
            new[] { 0, -2, 1 }, new[] { 0, 2, 1 }, new[] { -2, 0, 1 }, new[] { 2, 0, 1 } };

        /// <summary>One thing that can be drawn: a hedge with its top, sides and face, a wall, a bed of flowers.</summary>
        public class Thing
        {
            public string Name;
            /// <summary>A tile that shows it: layer 1 is the top one.</summary>
            public int Layer, Tile;
            /// <summary>True if Link cannot walk through it.</summary>
            public bool Stands;
            /// <summary>In how many places of the game's rooms it lies.</summary>
            public int Uses;
            /// <summary>Of the tiles that touch when it draws a few plain shapes, the share that touch in the game too.</summary>
            public double Fit;
            /// <summary>How much of the game's own places shows a tile that the game often uses at such a place.</summary>
            public double Score;
            /// <summary>True if it uses the top layer.</summary>
            public bool Tall;
            internal bool[][] Member = { new bool[Count], new bool[Count] }; // top, bottom
            internal readonly Dictionary<int, Dictionary<int, int>> Seen = new Dictionary<int, Dictionary<int, int>>(); // kind of place, then pair of tiles
            internal readonly Dictionary<long, int> Right = new Dictionary<long, int>(), Down = new Dictionary<long, int>(); // pairs side by side
            internal readonly Dictionary<int, int> Often = new Dictionary<int, int>(); // how often each pair lies in it
            internal readonly Dictionary<int, Choice> Choices = new Dictionary<int, Choice>();
            internal int[] Color;
            internal readonly Dictionary<int, int[]> Looks = new Dictionary<int, int[]>();
            internal readonly Dictionary<long, bool> Meet = new Dictionary<long, bool>();
            internal double[] Smooth;
            /// <summary>The thinnest that the game shows it, across and down: a hedge is never one tile tall.</summary>
            public int LeastW = 1, LeastH = 1;
        }

        internal class Choice { public int[] Pairs; public double[] Cost; }

        class Sample { public int W, H, Start; public int[] Top, Bottom; }

        static readonly Dictionary<long, AutoGuess> areas = new Dictionary<long, AutoGuess>();
        static ROM of;

        public static AutoGuess For(int area, Room room)
        {
            if (of != ROM.Instance) { areas.Clear(); of = ROM.Instance; }
            AutoGuess guess;
            long key = AutoTiles.Key(area, room);
            if (!areas.TryGetValue(key, out guess)) areas[key] = guess = new AutoGuess(area, room);
            return guess;
        }

        public static void Forget() { areas.Clear(); }

        readonly List<Sample> samples = new List<Sample>();
        readonly int[][] sorts = { new int[Count], new int[Count] };
        readonly int[][] uses = { new int[Count], new int[Count] };
        readonly List<int>[][] at = { new List<int>[Count], new List<int>[Count] }; // where each tile lies, in all rooms counted through
        readonly int[][][] looks = new int[2][][];
        readonly int[][][] colors = { new int[Count][], new int[Count][] };
        readonly bool[][] pink = new bool[2][];
        readonly Dictionary<int, Thing>[] things = { new Dictionary<int, Thing>(), new Dictionary<int, Thing>() }; // by tile; null where a tile is part of none
        readonly List<Thing> made = new List<Thing>();
        readonly bool hasTop;
        readonly int plain;
        readonly AutoTiles auto;
        int[] cellTop, cellBottom, cellSample;
        int cells;

        /// <summary>True if this room has a top layer of tiles, so that tall things can be drawn.</summary>
        public bool HasTop { get { return hasTop; } }

        AutoGuess(int area, Room first)
        {
            auto = AutoTiles.For(area, first);
            plain = auto.Plain;
            hasTop = first.Bg1Exists && !first.TopIsPicture;
            for (int l = 0; l < 2; l++) for (int t = 0; t < Count; t++) sorts[l][t] = Nothing;
            if (!first.Bg2Exists || first.GroundIsPicture) return;
            try
            {
                looks[0] = hasTop ? AutoTiles.Looks(first, area, 1) : null;
                looks[1] = AutoTiles.Looks(first, area, 2);
                pink[0] = hasTop ? PinkTiles.For(area, first, 1) : new bool[Count];
                pink[1] = PinkTiles.For(area, first, 2);
                for (int l = hasTop ? 0 : 1; l < 2; l++)
                    for (int t = l == 0 ? 1 : 0; t < Count; t++)
                    {
                        byte[] type = null;
                        int block, act;
                        if (first.GetMetaTileData(ref type, t, l + 1) == null || type == null || type.Length < 2) continue;
                        Collision.Raw(type[0] | type[1] << 8, out block, out act);
                        // Cliffs, water, holes, stairs and doors have tools of their own, or are no thing to draw shapes with.
                        bool special = act >= 42 && act <= 45 || act >= 64 && act <= 79 || act == 16 || act == 13 || act == 90 || act == 38 || act == 52 || act == 63 || act >= 80 && act <= 83 || act == 40 || act == 41;
                        sorts[l][t] = special ? Other : block == 0 ? Open : Solid;
                    }
                long mine = AutoTiles.Key(area, first);
                string[][] shapes = null;
                var sames = new Dictionary<long, bool[][]>();
                foreach (int other in AutoTiles.AlikeOf(area))
                    foreach (var room in MapManager.Instance.MapAreas.Where(a => a.Index == other).SelectMany(a => a.Rooms))
                    {
                        try
                        {
                            if (!room.Loaded) room.LoadRoom(other);
                            if (!room.Bg2Exists || room.GroundIsPicture) continue;
                            int w, w2 = 0;
                            var down = room.OriginalGround(other, out w);
                            if (down == null || w <= 0 || down.Any(t => t >= Count)) continue;
                            var up = hasTop && room.Bg1Exists && !room.TopIsPicture ? room.OriginalTop(other, out w2) : null;
                            if (up != null && (w2 != w || up.Length != down.Length || up.Any(t => t >= Count))) up = null;
                            long theirs = AutoTiles.Key(other, room);
                            if (theirs != mine)
                            {
                                // The same number can show something else in another area, and in a room that loads other pictures.
                                bool[][] same;
                                if (!sames.TryGetValue(theirs, out same))
                                {
                                    if (shapes == null) shapes = new[] { hasTop ? looks[0].Select(AutoTiles.Shape).ToArray() : null, looks[1].Select(AutoTiles.Shape).ToArray() };
                                    bool top = hasTop && room.Bg1Exists && !room.TopIsPicture;
                                    var their = new[] { top ? AutoTiles.Looks(room, other, 1) : null, AutoTiles.Looks(room, other, 2) };
                                    sames[theirs] = same = new[] { top ? Enumerable.Range(0, Count).Select(t => AutoTiles.Shape(their[0][t]) == shapes[0][t]).ToArray() : new bool[Count],
                                        Enumerable.Range(0, Count).Select(t => AutoTiles.Shape(their[1][t]) == shapes[1][t]).ToArray() };
                                }
                                if (down.Count(t => same[1][t]) < down.Length * .6) continue;
                                down = down.Select(t => same[1][t] ? t : -1).ToArray();
                                if (up != null) up = up.Select(t => t == 0 || same[0][t] ? t : -1).ToArray();
                            }
                            down = down.Select(t => t >= 0 && pink[1][t] ? -1 : t).ToArray();
                            up = up == null ? new int[down.Length] : up.Select(t => t > 0 && pink[0][t] ? -1 : t).ToArray();
                            samples.Add(new Sample { W = w, H = down.Length / w, Top = up, Bottom = down, Start = cells });
                            cells += down.Length;
                        }
                        catch (Exception) { } // some rooms of the original game are empty
                    }
            }
            catch (Exception) { samples.Clear(); cells = 0; }
            cellTop = new int[cells];
            cellBottom = new int[cells];
            cellSample = new int[cells];
            for (int k = 0; k < samples.Count; k++)
            {
                var s = samples[k];
                for (int i = 0; i < s.Bottom.Length; i++)
                {
                    int g = s.Start + i;
                    cellTop[g] = s.Top[i];
                    cellBottom[g] = s.Bottom[i];
                    cellSample[g] = k;
                    Note(0, s.Top[i], g);
                    Note(1, s.Bottom[i], g);
                }
            }
        }

        void Note(int layer, int tile, int cell)
        {
            if (tile < 0 || layer == 0 && tile == 0) return;
            uses[layer][tile]++;
            (at[layer][tile] ?? (at[layer][tile] = new List<int>())).Add(cell);
        }

        int[] ColorOf(int layer, int tile)
        {
            if (colors[layer][tile] != null) return colors[layer][tile];
            long r = 0, g = 0, b = 0;
            int count = 0;
            foreach (int c in looks[layer][tile])
            {
                if ((c >> 24 & 255) == 0 || AutoTiles.IsFiller(c)) continue;
                r += c >> 16 & 255; g += c >> 8 & 255; b += c & 255;
                count++;
            }
            return colors[layer][tile] = count == 0 ? new[] { 0, 0, 0 } : new[] { (int)(r / count), (int)(g / count), (int)(b / count) };
        }

        static int Apart(int[] a, int[] b) { return Math.Abs(a[0] - b[0]) + Math.Abs(a[1] - b[1]) + Math.Abs(a[2] - b[2]); }

        // ---- finding out what a tile belongs to

        /// <summary>The thing that this tile is a part of, or null if the rooms of the game show too little of it to draw shapes with.</summary>
        public Thing Of(int layer, int tile)
        {
            int l = layer == 1 ? 0 : 1;
            if (tile < 0 || tile >= Count || l == 0 && (tile == 0 || !hasTop) || cells == 0 || pink[l][tile]) return null;
            Build();
            Thing thing;
            return things[l].TryGetValue(tile, out thing) && Works(thing) ? thing : null;
        }

        /// <summary>Every thing that the tiles of this area can draw, the commonest first. It takes a while the first time.</summary>
        public IList<Thing> All() { Build(); return made.Where(Works).ToList(); }

        /// <summary>
        /// True if the thing draws shapes that hold together. A house is a thing too, but each of its tiles has one place of its own,
        /// and what it draws is a jumble of pieces that never meet. And one tile alone is drawn as it is anyway.
        /// </summary>
        bool Works(Thing thing)
        {
            if (thing.Fit < 0)
            {
                int tiles = thing.Member[0].Count(m => m) + thing.Member[1].Count(m => m);
                thing.Fit = tiles > Most || tiles < 2 || thing.Often.Count < 2 ? 0 : Fits(thing);
            }
            return thing.Fit >= .4;
        }

        bool built;
        HashSet<int>[] beside; // for each tile of each layer, the tiles that the rooms show on it or right next to it

        bool Can(int l, int t)
        {
            int s = sorts[l][t];
            return !pink[l][t] && s != Other && s != Nothing && !(l == 1 && (t == plain || auto.IsCliff(t)));
        }

        /// <summary>
        /// Reads every thing of the area at once, because a thing is found from many sides: a hedge that runs across and one that runs down
        /// share only their corners, and are still one hedge.
        /// </summary>
        void Build()
        {
            if (built) return;
            built = true;
            if (cells == 0) return;
            beside = new HashSet<int>[2 * Count];
            Action<int, int> pair = (a, b) =>
            {
                if (a == b) return;
                (beside[a] ?? (beside[a] = new HashSet<int>())).Add(b);
                (beside[b] ?? (beside[b] = new HashSet<int>())).Add(a);
            };
            foreach (var s in samples)
                for (int i = 0; i < s.Bottom.Length; i++)
                {
                    int t = s.Top[i] > 0 ? s.Top[i] : -1, b = s.Bottom[i] >= 0 ? Count + s.Bottom[i] : -1;
                    if (t >= 0 && b >= 0) pair(t, b);
                    foreach (int o in new[] { i % s.W + 1 < s.W ? i + 1 : -1, i + s.W < s.Bottom.Length ? i + s.W : -1 })
                    {
                        if (o < 0) continue;
                        int t2 = s.Top[o] > 0 ? s.Top[o] : -1, b2 = s.Bottom[o] >= 0 ? Count + s.Bottom[o] : -1;
                        if (t >= 0 && t2 >= 0) pair(t, t2);
                        if (t >= 0 && b2 >= 0) pair(t, b2);
                        if (b >= 0 && t2 >= 0) pair(b, t2);
                        if (b >= 0 && b2 >= 0) pair(b, b2);
                    }
                }
            var seeds = new List<KeyValuePair<int, int>>();
            for (int l = hasTop ? 0 : 1; l < 2; l++)
                for (int t = l == 0 ? 1 : 0; t < Count; t++)
                    if (uses[l][t] >= Least && Can(l, t)) seeds.Add(new KeyValuePair<int, int>(l * Count + t, uses[l][t]));
            var found = new List<bool[][]>();
            var stand = new List<bool>();
            var where = new List<List<int>>();
            var covered = new bool[2 * Count];
            var cell = new bool[cells];
            foreach (var seed in seeds.OrderByDescending(o => o.Value).ThenBy(o => o.Key))
            {
                int l = seed.Key / Count, t = seed.Key % Count;
                if (covered[seed.Key]) continue;
                // What a path or water tile draws is known already.
                if (l == 1 && sorts[1][t] == Open && auto.Of(t) != null) continue;
                bool stands = l == 0 || sorts[l][t] == Solid;
                var member = new[] { new bool[Count], new bool[Count] };
                member[l][t] = true;
                var set = Grow(member, stands, ColorOf(l, t), cell, false);
                foreach (int g in set) cell[g] = false;
                if (set.Count * 2 > cells) continue; // what spreads over half of everything is no thing: the ground itself, or a room that is one big picture
                for (int m = 0; m < 2; m++) for (int o = 0; o < Count; o++) if (member[m][o]) covered[m * Count + o] = true;
                found.Add(member);
                stand.Add(stands);
                where.Add(set);
            }
            // Two of them that lie on the same places for a good part are one thing.
            var owner = new List<int>[cells];
            var shared = new Dictionary<long, int>();
            for (int k = 0; k < found.Count; k++)
                foreach (int g in where[k])
                {
                    if (owner[g] == null) owner[g] = new List<int>();
                    foreach (int o in owner[g]) AutoTiles.Add(shared, (long)o << 32 | (uint)k, 1);
                    owner[g].Add(k);
                }
            var group = Enumerable.Range(0, found.Count).ToArray();
            Func<int, int> top = null;
            top = k => group[k] == k ? k : group[k] = top(group[k]);
            foreach (var s in shared)
            {
                int a = (int)(s.Key >> 32), b = (int)(s.Key & 0xFFFFFFFF);
                if (stand[a] != stand[b] || s.Value < .3 * Math.Min(where[a].Count, where[b].Count)) continue;
                group[top(a)] = top(b);
            }
            foreach (var g in Enumerable.Range(0, found.Count).GroupBy(k => top(k)))
            {
                var member = new[] { new bool[Count], new bool[Count] };
                foreach (int k in g) for (int m = 0; m < 2; m++) for (int o = 0; o < Count; o++) if (found[k][m][o]) member[m][o] = true;
                int first = g.Min(), seedAt = -1, most = -1;
                for (int m = 0; m < 2; m++) for (int o = 0; o < Count; o++) if (found[first][m][o] && uses[m][o] > most) { most = uses[m][o]; seedAt = m * Count + o; }
                bool stands = stand[first];
                var set = Grow(member, stands, ColorOf(seedAt / Count, seedAt % Count), cell, true);
                foreach (int c in set) cell[c] = false;
                if (set.Count < 12 || set.Count * 2 > cells) continue;
                var thing = new Thing { Layer = seedAt / Count == 0 ? 1 : 2, Tile = seedAt % Count, Stands = stands, Member = member, Uses = set.Count };
                thing.Tall = Enumerable.Range(1, Count - 1).Any(o => member[0][o]);
                var mask = new bool[cells];
                foreach (int c in set) mask[c] = true;
                Learn(thing, mask);
                thing.Fit = -1; // found out when it is asked for
                thing.Name = NameOf(thing);
                made.Add(thing);
            }
            made.Sort((a, b) => b.Uses.CompareTo(a.Uses));
            // A tile that two things took belongs to the one that has more of it.
            foreach (var thing in made)
                for (int m = 0; m < 2; m++)
                    for (int o = 0; o < Count; o++)
                        if (thing.Member[m][o] && !things[m].ContainsKey(o)) things[m][o] = thing;
        }

        /// <summary>How many of the four places beside one are set.</summary>
        int Beside(bool[] cell, int g)
        {
            var s = samples[cellSample[g]];
            int i = g - s.Start, x = i % s.W, y = i / s.W, n = 0;
            if (x > 0 && cell[g - 1]) n++;
            if (x < s.W - 1 && cell[g + 1]) n++;
            if (y > 0 && cell[g - s.W]) n++;
            if (y < s.H - 1 && cell[g + s.W]) n++;
            return n;
        }

        /// <summary>
        /// Lets a thing grow from its first tiles: a tile that nearly always lies on it or right beside it is a part of it too.
        /// Returns the places of the rooms where it lies, which are also set in cell.
        /// </summary>
        List<int> Grow(bool[][] member, bool stands, int[] seedColor, bool[] cell, bool rare)
        {
            var set = new List<int>();
            var plainColor = ColorOf(1, plain);
            var edge = new HashSet<int>();
            Action<int> take = id =>
            {
                member[id / Count][id % Count] = true;
                foreach (int g in at[id / Count][id % Count]) if (!cell[g]) { cell[g] = true; set.Add(g); }
                if (beside[id] != null) edge.UnionWith(beside[id]);
            };
            for (int m = 0; m < 2; m++) for (int o = 0; o < Count; o++) if (member[m][o] && at[m][o] != null) take(m * Count + o);
            Func<int, bool> fits = id =>
            {
                int l = id / Count, t = id % Count, s = sorts[l][t];
                if (!Can(l, t)) return false;
                if (!stands && (l == 0 || s != Open)) return false; // ground is of the bottom layer, and open
                // The open ground that a hedge hangs over is not the hedge: it stays whatever it is.
                if (stands && l == 1 && s == Open) return false;
                return stands || Apart(ColorOf(l, t), seedColor) < Apart(ColorOf(l, t), plainColor); // and it looks more like this ground than like the plain one
            };
            for (int round = 0; round < 24; round++)
            {
                var join = new List<int>();
                foreach (int id in edge)
                {
                    int l = id / Count, t = id % Count;
                    if (member[l][t] || uses[l][t] < Least || !fits(id)) continue;
                    int near = 0;
                    foreach (int g in at[l][t])
                    {
                        if (cell[g]) near++;
                        else if (Beside(cell, g) > 0) near++;
                    }
                    if (near >= uses[l][t] * Share) join.Add(id);
                }
                if (join.Count == 0) break;
                foreach (int id in join) take(id);
            }
            if (!rare) return set;
            // Its rare pieces, such as a corner that the game needs twice: tiles that lie right in it wherever they are.
            var more = new List<int>();
            foreach (int id in edge)
            {
                int l = id / Count, t = id % Count;
                if (member[l][t] || uses[l][t] >= Least || !fits(id)) continue;
                if (at[l][t].All(g => cell[g] || Beside(cell, g) >= 2)) more.Add(id);
            }
            foreach (int id in more) take(id);
            return set;
        }

        static readonly KeyValuePair<string, int[]>[] Names =
        {
            new KeyValuePair<string, int[]>("Green", new[] { 80, 190, 70 }), new KeyValuePair<string, int[]>("Dark green", new[] { 30, 100, 40 }),
            new KeyValuePair<string, int[]>("Grey", new[] { 140, 140, 150 }), new KeyValuePair<string, int[]>("White", new[] { 235, 235, 225 }),
            new KeyValuePair<string, int[]>("Dark", new[] { 45, 45, 50 }), new KeyValuePair<string, int[]>("Brown", new[] { 130, 85, 45 }),
            new KeyValuePair<string, int[]>("Tan", new[] { 205, 185, 140 }), new KeyValuePair<string, int[]>("Red", new[] { 200, 60, 50 }),
            new KeyValuePair<string, int[]>("Blue", new[] { 60, 100, 210 }), new KeyValuePair<string, int[]>("Light blue", new[] { 130, 220, 230 }),
            new KeyValuePair<string, int[]>("Yellow", new[] { 230, 210, 80 }), new KeyValuePair<string, int[]>("Purple", new[] { 140, 80, 170 }),
            new KeyValuePair<string, int[]>("Pink", new[] { 235, 150, 190 }), new KeyValuePair<string, int[]>("Orange", new[] { 230, 140, 50 })
        };

        /// <summary>A word for a color, to tell things of one sort apart in a list.</summary>
        public static string ColorName(int[] color) { return Names.OrderBy(n => Apart(n.Value, color)).First().Key; }

        /// <summary>The same for a bottom tile.</summary>
        public string ColorName(int tile) { return tile < 0 || tile >= Count || looks[1] == null ? "" : ColorName(ColorOf(1, tile)); }

        string NameOf(Thing thing)
        {
            // The color of all of it, seen from above.
            long r = 0, g = 0, b = 0;
            int count = 0;
            foreach (var p in thing.Often)
            {
                int top = p.Key / Wide, bottom = p.Key % Wide;
                if (bottom == Keep && !(top > 0 && thing.Member[0][top])) continue;
                var c = top > 0 && thing.Member[0][top] ? ColorOf(0, top) : ColorOf(1, bottom);
                r += (long)c[0] * p.Value; g += (long)c[1] * p.Value; b += (long)c[2] * p.Value;
                count += p.Value;
            }
            if (count > 0) thing.Color = new[] { (int)(r / count), (int)(g / count), (int)(b / count) };
            string color = ColorName(count > 0 ? thing.Color : ColorOf(thing.Layer == 1 ? 0 : 1, thing.Tile));
            return color + (thing.Stands ? " thing" : " ground");
        }

        // ---- learning

        static int Pattern(bool[] mask, int w, int h, int x, int y)
        {
            int p = 0;
            for (int i = 0; i < View.Length; i++)
            {
                int a = Math.Max(0, Math.Min(w - 1, x + View[i][0])), b = Math.Max(0, Math.Min(h - 1, y + View[i][1]));
                if (mask[b * w + a]) p |= 1 << i;
            }
            return p;
        }

        /// <summary>The two tiles of a place as one number. Open ground that is no part of the thing is all the same to it.</summary>
        int PairOf(Thing thing, int top, int bottom)
        {
            if (top < 0 || top >= Count) top = 0;
            return top * Wide + (bottom < 0 || bottom >= Count || !thing.Member[1][bottom] && sorts[1][bottom] == Open ? Keep : bottom);
        }

        void Learn(Thing thing, bool[] cell)
        {
            var places = new List<KeyValuePair<int, int>>();
            foreach (var s in samples)
            {
                var mask = new bool[s.Bottom.Length];
                bool any = false;
                for (int i = 0; i < mask.Length; i++) if (mask[i] = cell[s.Start + i]) any = true;
                if (!any) continue;
                for (int i = 0; i < mask.Length; i++)
                {
                    if (!mask[i] || s.Top[i] < 0 || s.Bottom[i] < 0) continue;
                    int pair = PairOf(thing, s.Top[i], s.Bottom[i]), x = i % s.W, y = i / s.W;
                    AutoTiles.Add(thing.Often, pair, 1);
                    if (x + 1 < s.W && mask[i + 1] && s.Top[i + 1] >= 0 && s.Bottom[i + 1] >= 0) AutoTiles.Add(thing.Right, (long)pair << 32 | (uint)PairOf(thing, s.Top[i + 1], s.Bottom[i + 1]), 1);
                    if (y + 1 < s.H && mask[i + s.W] && s.Top[i + s.W] >= 0 && s.Bottom[i + s.W] >= 0) AutoTiles.Add(thing.Down, (long)pair << 32 | (uint)PairOf(thing, s.Top[i + s.W], s.Bottom[i + s.W]), 1);
                    int p = Pattern(mask, s.W, s.H, x, y);
                    Dictionary<int, int> seen;
                    if (!thing.Seen.TryGetValue(p, out seen)) thing.Seen[p] = seen = new Dictionary<int, int>();
                    AutoTiles.Add(seen, pair, 1);
                    places.Add(new KeyValuePair<int, int>(p, pair));
                }
            }
            Thin(thing, cell);
            // A place counts as known if its tiles are among the four that the game uses most at such a place.
            var known = thing.Seen.ToDictionary(s => s.Key, s => new HashSet<int>(s.Value.OrderByDescending(t => t.Value).Take(4).Select(t => t.Key)));
            thing.Score = places.Count == 0 ? 0 : places.Count(p => known[p.Key].Contains(p.Value)) / (double)places.Count;
        }

        /// <summary>How thin the game shows the thing: the shortest stretch across and down that is no rare exception, left out where a room cuts it off.</summary>
        void Thin(Thing thing, bool[] cell)
        {
            var across = new Dictionary<int, int>();
            var down = new Dictionary<int, int>();
            foreach (var s in samples)
            {
                for (int y = 0; y < s.H; y++)
                    for (int x = 0, run = 0; x <= s.W; x++)
                    {
                        if (x < s.W && cell[s.Start + y * s.W + x]) { run++; continue; }
                        if (run > 0 && x < s.W && x - run > 0) AutoTiles.Add(across, run, 1);
                        run = 0;
                    }
                for (int x = 0; x < s.W; x++)
                    for (int y = 0, run = 0; y <= s.H; y++)
                    {
                        if (y < s.H && cell[s.Start + y * s.W + x]) { run++; continue; }
                        if (run > 0 && y < s.H && y - run > 0) AutoTiles.Add(down, run, 1);
                        run = 0;
                    }
            }
            Func<Dictionary<int, int>, int> least = runs =>
            {
                int all = runs.Values.Sum(), sum = 0;
                foreach (var r in runs.OrderBy(r => r.Key))
                {
                    sum += r.Value;
                    if (sum * 10 >= all && sum >= 2) return Math.Min(r.Key, 4);
                }
                return 1;
            };
            thing.LeastW = least(across);
            thing.LeastH = least(down);
        }

        /// <summary>The picture of a pair of tiles as the thing shows it: its own tiles, and nothing where the ground looks through.</summary>
        int[] LookOf(Thing thing, int pair)
        {
            int[] look;
            if (thing.Looks.TryGetValue(pair, out look)) return look;
            int top = pair / Wide, bottom = pair % Wide;
            look = new int[256];
            int[] up = top > 0 && thing.Member[0][top] ? looks[0][top] : null, down = bottom != Keep && thing.Member[1][bottom] ? looks[1][bottom] : null;
            for (int i = 0; i < 256; i++) look[i] = up != null && (up[i] >> 24 & 255) != 0 ? up[i] : down != null ? down[i] : 0;
            return thing.Looks[pair] = look;
        }

        /// <summary>How badly the pictures of two pairs meet, side by side or one under the other. Null if they hardly touch: ground looks through on either side.</summary>
        double? Seam(Thing thing, int first, int second, bool down)
        {
            int[] a = LookOf(thing, first), b = LookOf(thing, second);
            int sum = 0, count = 0;
            for (int i = 0; i < 16; i++)
            {
                int p = down ? a[15 * 16 + i] : a[i * 16 + 15], q = down ? b[i] : b[i * 16];
                if ((p >> 24 & 255) == 0 || (q >> 24 & 255) == 0) continue;
                sum += Unlike(p, q);
                count++;
            }
            return count < 10 ? (double?)null : sum / (double)count;
        }

        /// <summary>
        /// The game's hedges are a few tiles thick, so it never shows some of their tiles side by side that would go together well.
        /// Two tiles whose pictures meet as smoothly as those that the game does put together may stand together too:
        /// so a thing can be drawn thicker than the game has it.
        /// </summary>
        bool Meets(Thing thing, int first, int second, bool down)
        {
            long key = ((long)first << 32 | (uint)second) * 2 + (down ? 1 : 0);
            bool meets;
            if (thing.Meet.TryGetValue(key, out meets)) return meets;
            if (thing.Smooth == null)
            {
                thing.Smooth = new double[2];
                for (int way = 0; way < 2; way++)
                {
                    var seen = new List<KeyValuePair<double, int>>();
                    foreach (var p in way == 0 ? thing.Right : thing.Down)
                    {
                        var seam = Seam(thing, (int)(p.Key >> 32), (int)(p.Key & 0xFFFFFFFF), way == 1);
                        if (seam != null) seen.Add(new KeyValuePair<double, int>(seam.Value, p.Value));
                    }
                    int all = seen.Sum(o => o.Value), sum = 0;
                    foreach (var o in seen.OrderBy(o => o.Key))
                    {
                        sum += o.Value;
                        thing.Smooth[way] = o.Key;
                        if (sum * 4 >= all * 3) break;
                    }
                    thing.Smooth[way] = Math.Min(40, Math.Max(4, thing.Smooth[way]));
                }
            }
            int a, b;
            thing.Often.TryGetValue(first, out a);
            thing.Often.TryGetValue(second, out b);
            var mine = a >= Least && b >= Least ? Seam(thing, first, second, down) : null;
            return thing.Meet[key] = mine != null && mine.Value <= thing.Smooth[down ? 1 : 0];
        }

        static int Unlike(int a, int b)
        {
            if ((a >> 24 & 255) == 0 || (b >> 24 & 255) == 0) return (a >> 24 & 255) == (b >> 24 & 255) ? 0 : 255;
            return (Math.Abs((a >> 16 & 255) - (b >> 16 & 255)) + Math.Abs((a >> 8 & 255) - (b >> 8 & 255)) + Math.Abs((a & 255) - (b & 255))) / 3;
        }

        /// <summary>The tiles that suit a kind of place, with a cost for each. Places that were never seen borrow from the most alike ones.</summary>
        Choice For(Thing thing, int p)
        {
            Choice c;
            if (thing.Choices.TryGetValue(p, out c)) return c;
            var score = new Dictionary<int, double>();
            foreach (var other in thing.Seen)
            {
                double apart = 0;
                for (int i = 0; i < View.Length; i++) if (((other.Key ^ p) >> i & 1) != 0) apart += View[i][2];
                double weight = Math.Exp(-1.2 * apart);
                foreach (var t in other.Value)
                {
                    double was;
                    score.TryGetValue(t.Key, out was);
                    // What the game shows once or twice in all is a special case, such as a hedge that runs into a wall.
                    score[t.Key] = was + t.Value * weight * (thing.Often[t.Key] < Least ? .1 : 1);
                }
            }
            var best = score.OrderByDescending(s => s.Value).ThenBy(s => s.Key).Take(14).ToList();
            return thing.Choices[p] = new Choice { Pairs = best.Select(b => b.Key).ToArray(), Cost = best.Select(b => -Math.Log(b.Value / best[0].Value)).ToArray() };
        }

        double Goes(Thing thing, Dictionary<long, int> pairs, int first, int second)
        {
            int n, a, b;
            pairs.TryGetValue((long)first << 32 | (uint)second, out n);
            thing.Often.TryGetValue(first, out a);
            thing.Often.TryGetValue(second, out b);
            if (n == 0 && Meets(thing, first, second, pairs == thing.Down)) return 3;
            return Math.Min(6, -Math.Log((n + .01) / (Math.Min(a, b) + 1)));
        }

        /// <summary>
        /// Draws a block, a bend, a bar and a ring with this thing on plain ground, and says how many of the tiles that touch there touch in the game's rooms too.
        /// A house is a thing as well, but what it draws is a jumble of pieces that never meet.
        /// </summary>
        double Fits(Thing thing)
        {
            const int w = 30, h = 20;
            int[] top = new int[w * h], bottom = Enumerable.Repeat(plain, w * h).ToArray();
            Func<int, int, int, int, HashSet<int>> box = (x0, y0, x1, y1) => { var l = new HashSet<int>(); for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++) l.Add(y * w + x); return l; };
            try
            {
                foreach (var shape in new[] { box(2, 2, 8, 8), box(12, 2, 14, 9), box(14, 7, 20, 9), box(23, 2, 27, 3), box(2, 12, 4, 17), box(8, 12, 15, 17) })
                    Draw(thing, top, bottom, w, shape, false, out top, out bottom);
                Draw(thing, top, bottom, w, box(10, 14, 13, 15), true, out top, out bottom);
            }
            catch (Exception) { return 0; }
            int met = 0, all = 0;
            Func<int, bool> mine = i => top[i] > 0 && thing.Member[0][top[i]] || thing.Member[1][bottom[i]];
            for (int i = 0; i < top.Length; i++)
            {
                if (!mine(i)) continue;
                int pair = PairOf(thing, top[i], bottom[i]);
                if (i % w + 1 < w && mine(i + 1)) { all++; if (thing.Right.ContainsKey((long)pair << 32 | (uint)PairOf(thing, top[i + 1], bottom[i + 1]))) met++; }
                if (i + w < top.Length && mine(i + w)) { all++; if (thing.Down.ContainsKey((long)pair << 32 | (uint)PairOf(thing, top[i + w], bottom[i + w]))) met++; }
            }
            return all < 40 ? 0 : met / (double)all;
        }

        // ---- drawing

        /// <summary>Where a room has this thing now.</summary>
        public bool[] MaskOf(Thing thing, int[] top, int[] bottom)
        {
            var mask = new bool[bottom.Length];
            for (int i = 0; i < mask.Length; i++)
                mask[i] = top != null && top[i] > 0 && top[i] < Count && thing.Member[0][top[i]] || bottom[i] >= 0 && bottom[i] < Count && thing.Member[1][bottom[i]];
            return mask;
        }

        /// <summary>Both layers after the thing was added at some places, or taken away. Only places whose surroundings changed get new tiles.</summary>
        public void Draw(Thing thing, int[] top, int[] bottom, int w, ICollection<int> places, bool remove, out int[] up, out int[] down)
        {
            int h = bottom.Length / w;
            down = (int[])bottom.Clone();
            up = top == null ? null : (int[])top.Clone();
            var old = MaskOf(thing, top, bottom);
            var mask = (bool[])old.Clone();
            foreach (int i in places) mask[i] = !remove;
            var touched = new HashSet<int>(places);
            // Drawn thinner than the game ever shows it, it grows to that: upwards and to the right, so that its foot stays where it was drawn.
            if (!remove && (thing.LeastW > 1 || thing.LeastH > 1))
                foreach (int i in places.ToList())
                {
                    int x = i % w, y = i / w, a = x, b = x, c = y, d = y;
                    while (a > 0 && mask[y * w + a - 1]) a--;
                    while (b < w - 1 && mask[y * w + b + 1]) b++;
                    while (b - a + 1 < thing.LeastW && (b < w - 1 || a > 0)) { int at = b < w - 1 ? ++b : --a; mask[y * w + at] = true; touched.Add(y * w + at); }
                    while (c > 0 && mask[(c - 1) * w + x]) c--;
                    while (d < h - 1 && mask[(d + 1) * w + x]) d++;
                    while (d - c + 1 < thing.LeastH && (c > 0 || d < h - 1)) { int at = c > 0 ? --c : ++d; mask[at * w + x] = true; touched.Add(at * w + x); }
                }
            var near = new HashSet<int>();
            foreach (int i in touched)
                for (int y = Math.Max(0, i / w - 2); y <= Math.Min(h - 1, i / w + 2); y++)
                    for (int x = Math.Max(0, i % w - 2); x <= Math.Min(w - 1, i % w + 2); x++) near.Add(y * w + x);
            var open = new Dictionary<int, Choice>();
            foreach (int i in near)
            {
                int x = i % w, y = i / w;
                if (!mask[i])
                {
                    if (!old[i]) continue;
                    // Where it is taken away, the ground around it comes back.
                    if (bottom[i] >= 0 && bottom[i] < Count && thing.Member[1][bottom[i]]) down[i] = Around(thing, bottom, old, w, h, i);
                    if (up != null && top[i] > 0 && top[i] < Count && thing.Member[0][top[i]]) up[i] = 0;
                    continue;
                }
                int p = Pattern(mask, w, h, x, y);
                if (!touched.Contains(i) && old[i] && p == Pattern(old, w, h, x, y)) continue;
                var choice = For(thing, p);
                if (choice.Pairs.Length > 0) open[i] = choice;
            }
            if (open.Count == 0) return;
            var pairs = new int[bottom.Length];
            for (int i = 0; i < pairs.Length; i++) pairs[i] = mask[i] && bottom[i] >= 0 ? PairOf(thing, top == null ? 0 : top[i], bottom[i]) : -1;
            Solve(thing, pairs, w, h, open);
            foreach (int i in open.Keys)
            {
                int t = pairs[i] / Wide, b = pairs[i] % Wide;
                if (b != Keep && pink[1][b] || t > 0 && (up == null || pink[0][t])) continue; // whatever was learned: a tile that shows pink here is never put down
                // Open ground under it stays, and anything else there makes way for the ground around.
                if (b != Keep) down[i] = b;
                else if (bottom[i] < 0 || bottom[i] >= Count || sorts[1][bottom[i]] != Open) down[i] = Around(thing, bottom, old, w, h, i);
                if (up != null) up[i] = t;
            }
        }

        /// <summary>The open ground that lies nearest, for where the thing goes away.</summary>
        int Around(Thing thing, int[] bottom, bool[] mask, int w, int h, int i)
        {
            int x = i % w, y = i / w;
            for (int far = 1; far <= 6; far++)
            {
                var found = new Dictionary<int, int>();
                for (int b = Math.Max(0, y - far); b <= Math.Min(h - 1, y + far); b++)
                    for (int a = Math.Max(0, x - far); a <= Math.Min(w - 1, x + far); a++)
                    {
                        int o = b * w + a, t = bottom[o];
                        if (mask[o] || t < 0 || t >= Count || sorts[1][t] != Open || thing.Member[1][t]) continue;
                        AutoTiles.Add(found, t, 1);
                    }
                if (found.Count > 0) return found.ContainsKey(plain) ? plain : found.OrderByDescending(f => f.Value).ThenBy(f => f.Key).First().Key;
            }
            return plain;
        }

        /// <summary>Finds the tiles that fit their places and each other best, by letting neighbours tell each other what they would like until they agree.</summary>
        void Solve(Thing thing, int[] pairs, int w, int h, Dictionary<int, Choice> open)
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
                    said[k][d] = new double[pick[k].Pairs.Length];
                    int a = x + (d == 0 ? 1 : d == 1 ? -1 : 0), b = y + (d == 2 ? 1 : d == 3 ? -1 : 0), other;
                    if (a < 0 || b < 0 || a >= w || b >= h) continue;
                    if (index.TryGetValue(b * w + a, out other)) { beside[k][d] = other; continue; }
                    int stays = pairs[b * w + a];
                    if (stays < 0) continue; // what stands around the thing says little about it
                    for (int i = 0; i < own[k].Length; i++)
                        own[k][i] += d == 0 ? Goes(thing, thing.Right, pick[k].Pairs[i], stays) : d == 1 ? Goes(thing, thing.Right, stays, pick[k].Pairs[i])
                            : d == 2 ? Goes(thing, thing.Down, pick[k].Pairs[i], stays) : Goes(thing, thing.Down, stays, pick[k].Pairs[i]);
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
                        int back = d ^ 1, n = pick[k].Pairs.Length, m = pick[o].Pairs.Length;
                        bool first = d == 0 || d == 2; // the pair is this tile and then that one, or the other way round
                        var way = d < 2 ? thing.Right : thing.Down;
                        var likes = new double[m];
                        for (int j = 0; j < m; j++)
                            likes[j] = own[o][j] + said[o][0][j] + said[o][1][j] + said[o][2][j] + said[o][3][j] - said[o][back][j];
                        var tell = new double[n];
                        double low = double.MaxValue;
                        for (int i = 0; i < n; i++)
                        {
                            double best = double.MaxValue;
                            for (int j = 0; j < m; j++)
                                best = Math.Min(best, likes[j] + (first ? Goes(thing, way, pick[k].Pairs[i], pick[o].Pairs[j]) : Goes(thing, way, pick[o].Pairs[j], pick[k].Pairs[i])));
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
                for (int i = 0; i < pick[k].Pairs.Length; i++)
                {
                    double cost = own[k][i] + said[k].Sum(s => s[i]);
                    if (cost < low) { low = cost; best = i; }
                }
                pairs[at[k]] = pick[k].Pairs[best];
            }
        }

        /// <summary>For a look at what was learned.</summary>
        public string Describe(Thing t)
        {
            if (t == null) return "no thing";
            Works(t);
            return t.Name + " from " + (t.Layer == 1 ? "top " : "bottom ") + t.Tile.ToString("X3") + ": " + t.Member[0].Count(b => b) + " top and " + t.Member[1].Count(b => b) + " bottom tiles, "
                + t.Uses + " places, " + t.Seen.Count + " kinds of places, known again " + (t.Score * 100).ToString("0") + "%, fits " + (t.Fit * 100).ToString("0") + "%"
                + ", at least " + t.LeastW + " by " + t.LeastH + "\n      top " + string.Join(" ", Enumerable.Range(0, Count).Where(i => t.Member[0][i]).Select(i => i.ToString("X3")))
                + "\n      bottom " + string.Join(" ", Enumerable.Range(0, Count).Where(i => t.Member[1][i]).Select(i => i.ToString("X3")))
                + "\n      pairs " + string.Join(" ", t.Often.OrderByDescending(o => o.Value).Take(24).Select(o => { int r, d; long self = (long)o.Key << 32 | (uint)o.Key; t.Right.TryGetValue(self, out r); t.Down.TryGetValue(self, out d); return (o.Key / Wide).ToString("X3") + "/" + (o.Key % Wide == Keep ? "..." : (o.Key % Wide).ToString("X3")) + "x" + o.Value + "r" + r + "d" + d; }));
        }
    }
}
