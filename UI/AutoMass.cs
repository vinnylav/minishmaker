using System;
using System.Collections.Generic;
using System.Linq;

namespace MinishMaker.UI
{
    /// <summary>
    /// Solid masses with a face: a bank of cloud, the rock of a cave. Their tiles carry no mark that says which side is up,
    /// they are only solid. So the shape itself is read: where the mass is, how many rows from its foot a place lies, and what is around it.
    /// The rooms of the game show which tile stands at each such place.
    /// </summary>
    public partial class AutoTiles
    {
        internal class Mass
        {
            public int Tall;       // the rows of its face, at the foot
            public double Score;   // how much of the game's own masses is drawn again as it was, or with a tile that the game uses there too
            public int Uses;
            public double Fit;     // of the tiles that touch when it draws a few plain shapes, the share that touch in the game too
            public double Even;    // how much of its inside is one and the same tile
            public readonly Dictionary<long, Dictionary<int, int>> Seen = new Dictionary<long, Dictionary<int, int>>(); // place, then tile
            public readonly Dictionary<int, int> Right = new Dictionary<int, int>(), Down = new Dictionary<int, int>(); // pairs of tiles side by side
        }

        readonly Dictionary<int, Family> masses = new Dictionary<int, Family>(); // by tile; null where a tile is part of none
        Dictionary<int, Dictionary<int, int>> solidBeside; // solid tile, then the solid tiles that stand next to it in the rooms, and how often

        bool[] standIns;

        /// <summary>
        /// True for a tile that only stands in for something: the marks under a house or a tree, whose picture is on the top layer.
        /// Many numbers show the very same picture there, which no real piece of a wall does.
        /// </summary>
        bool Stands(int tile)
        {
            if (standIns == null)
            {
                standIns = new bool[Count];
                foreach (var same in Enumerable.Range(0, Count).GroupBy(t => { uint n = 2166136261; foreach (int c in looks[t]) n = unchecked((n ^ (uint)c) * 16777619); return n; }))
                    if (same.Count() >= 7) foreach (int t in same) standIns[t] = true;
            }
            return standIns[tile];
        }

        /// <summary>True if this draws a solid mass with its faces, for the size of the brush and for what stays when something else is drawn.</summary>
        public static bool IsMass(Family f) { return f != null && f.Mass != null; }

        /// <summary>The mass that a solid tile is a part of, or null. Tiles are one mass if the rooms of the game put them side by side.</summary>
        Family MassFamily(int tile)
        {
            Family f;
            if (masses.TryGetValue(tile, out f)) return f;
            masses[tile] = null;
            if (tile < 0 || tile >= Count || sorts[tile] != Solid || pink[tile] || Stands(tile)) return null;
            var high = High();
            if (solidBeside == null)
            {
                solidBeside = new Dictionary<int, Dictionary<int, int>>();
                Action<int, int> pair = (a, b) =>
                {
                    if (a < 0 || b < 0 || a == b || sorts[a] != Solid || sorts[b] != Solid) return;
                    Dictionary<int, int> to;
                    if (!solidBeside.TryGetValue(a, out to)) solidBeside[a] = to = new Dictionary<int, int>();
                    Add(to, b, 1);
                    if (!solidBeside.TryGetValue(b, out to)) solidBeside[b] = to = new Dictionary<int, int>();
                    Add(to, a, 1);
                };
                foreach (var s in samples)
                    for (int i = 0; i < s.Tiles.Length; i++)
                    {
                        if (i % s.W + 1 < s.W) pair(s.Tiles[i], s.Tiles[i + 1]);
                        if (i + s.W < s.Tiles.Length) pair(s.Tiles[i], s.Tiles[i + s.W]);
                    }
            }
            var member = new bool[Count];
            var next = new Queue<int>();
            var all = new List<int>();
            member[tile] = true;
            next.Enqueue(tile);
            while (next.Count > 0)
            {
                int t = next.Dequeue();
                all.Add(t);
                Dictionary<int, int> to;
                if (!solidBeside.TryGetValue(t, out to)) continue;
                foreach (var o in to)
                {
                    // The marks that stand under a house or a tree are solid too, but they are no picture of anything.
                    if (o.Value < 2 || member[o.Key] || pink[o.Key] || high != null && high.Member[o.Key] || Stands(o.Key)) continue;
                    member[o.Key] = true;
                    next.Enqueue(o.Key);
                }
            }
            foreach (int t in all) masses[t] = null;
            if (all.Count < 8) return null;
            Mass best = null;
            for (int tall = 1; tall <= 3; tall++)
            {
                var m = LearnMass(member, tall);
                if (best == null || m.Score > best.Score + .02) best = m;
            }
            // A house or a statue is solid too, but each of its tiles has one place of its own: nothing to draw other shapes with.
            if (best.Uses < 150 || best.Score < .7) return null;
            f = new Family { Name = "Wall", Member = member, Ring = new bool[Count], Lessons = new List<AutoLesson>(), Mass = best, Tall = best.Tall, UsualTall = best.Tall };
            best.Fit = MassFits(f);
            if (best.Fit < .85) return null;
            // Its middle is what stands where the mass is all around.
            var inside = best.Seen.Where(s => !HighEdge((int)(s.Key & 0xFFFFFFFF))).SelectMany(s => s.Value).GroupBy(s => s.Key).Select(g => new { Tile = g.Key, Count = g.Sum(s => s.Value) })
                .OrderByDescending(s => s.Count).ThenBy(s => s.Tile).FirstOrDefault();
            f.Fill = inside != null ? inside.Tile : tile;
            foreach (int t in all) masses[t] = f;
            made.Add(f);
            return f;
        }

        /// <summary>
        /// Draws a block, a bend and a ring with this mass on open ground, and says how many of the tiles that touch there touch in the game's rooms too.
        /// Tree roots, rocks and houses are solid as well, but what they draw is a jumble of pieces that never meet.
        /// </summary>
        double MassFits(Family f)
        {
            const int w = 26, h = 18;
            var t = Enumerable.Repeat(plain, w * h).ToArray();
            Func<int, int, int, int, HashSet<int>> box = (x0, y0, x1, y1) => { var l = new HashSet<int>(); for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++) l.Add(y * w + x); return l; };
            try
            {
                t = DrawMass(f, t, w, box(2, 2, 9, 9), false);
                t = DrawMass(f, t, w, box(4, 4, 6, 6), true);
                t = DrawMass(f, t, w, box(13, 2, 18, 7), false);
                t = DrawMass(f, t, w, box(16, 8, 23, 14), false);
            }
            catch (Exception) { return 0; }
            int met = 0, all = 0;
            for (int i = 0; i < t.Length; i++)
            {
                if (!f.Member[t[i]]) continue;
                if (i % w + 1 < w && f.Member[t[i + 1]]) { all++; if (f.Mass.Right.ContainsKey(t[i] * Count + t[i + 1])) met++; }
                if (i + w < t.Length && f.Member[t[i + w]]) { all++; if (f.Mass.Down.ContainsKey(t[i] * Count + t[i + w])) met++; }
            }
            // A flat field of one tile fits itself, and is no wall: a wall shows a top, sides and a face.
            if (t.Where(o => f.Member[o]).Distinct().Count() < 12) return 0;
            return all < 100 ? 0 : met / (double)all;
        }

        const long OverDrop = 1L << 32;

        /// <summary>What a place of a mass looks like to the tile that stands there. Beside the shape, it counts whether a drop lies around it or ground.</summary>
        long MassKey(Terrain terrain, int[] tiles, bool[] mask, int x, int y)
        {
            long key = (uint)HighPattern(terrain, x, y);
            if (!HighEdge((int)key)) return key;
            int drops = 0, others = 0;
            for (int b = Math.Max(0, y - 2); b <= Math.Min(terrain.H - 1, y + 3); b++)
                for (int a = Math.Max(0, x - 2); a <= Math.Min(terrain.W - 1, x + 2); a++)
                {
                    int o = b * terrain.W + a, t = tiles[o];
                    if (mask[o] || t < 0 || t >= Count) continue;
                    if (sorts[t] != Cliff && acts[t] == 13) drops++; else others++;
                }
            return drops > others ? key | OverDrop : key;
        }

        Mass LearnMass(bool[] member, int tall)
        {
            var m = new Mass { Tall = tall };
            var places = new List<KeyValuePair<long, int>>();
            foreach (var s in samples)
            {
                var mask = s.Tiles.Select(t => t >= 0 && member[t]).ToArray();
                if (!mask.Any(b => b)) continue;
                var terrain = MaskTerrain(mask, s.W, s.H, tall);
                for (int i = 0; i < mask.Length; i++)
                {
                    if (!mask[i]) continue;
                    int t = s.Tiles[i];
                    if (i % s.W + 1 < s.W && mask[i + 1]) Add(m.Right, t * Count + s.Tiles[i + 1], 1);
                    if (i + s.W < mask.Length && mask[i + s.W]) Add(m.Down, t * Count + s.Tiles[i + s.W], 1);
                    // A place at the edge of a room is cut off, and says little.
                    int x = i % s.W, y = i / s.W;
                    if (x == 0 || y == 0 || x == s.W - 1 || y == s.H - 1) continue;
                    long key = MassKey(terrain, s.Tiles, mask, x, y);
                    Dictionary<int, int> seen;
                    if (!m.Seen.TryGetValue(key, out seen)) m.Seen[key] = seen = new Dictionary<int, int>();
                    Add(seen, t, 1);
                    places.Add(new KeyValuePair<long, int>(key, t));
                }
            }
            m.Uses = places.Count;
            var inside = places.Where(p => !HighEdge((int)(p.Key & 0xFFFFFFFF))).GroupBy(p => p.Value).Select(g => g.Count()).ToList();
            m.Even = inside.Count == 0 ? 0 : inside.Max() / (double)inside.Sum();
            // A place counts as known if its tile is one of the four that the game uses most at such a place: faces come in a few looks that take turns.
            var known = m.Seen.ToDictionary(s => s.Key, s => new HashSet<int>(s.Value.OrderByDescending(t => t.Value).Take(4).Select(t => t.Key)));
            m.Score = places.Count == 0 ? 0 : places.Count(p => known[p.Key].Contains(p.Value)) / (double)places.Count;
            return m;
        }

        /// <summary>The tiles that the game uses at such a place, or at the place most like it.</summary>
        Dictionary<int, int> MassChoice(Mass m, long key)
        {
            Dictionary<int, int> seen;
            if (m.Seen.TryGetValue(key, out seen) || m.Seen.TryGetValue(key ^ OverDrop, out seen)) return seen;
            double least = double.MaxValue;
            foreach (var s in m.Seen)
            {
                double apart = HighApart((int)(s.Key & 0xFFFFFFFF), (int)(key & 0xFFFFFFFF)) + ((s.Key & OverDrop) != (key & OverDrop) ? 1 : 0) - Math.Min(.9, s.Value.Values.Sum() / 1000.0);
                if (apart < least) { least = apart; seen = s.Value; }
            }
            return seen;
        }

        int[] DrawMass(Family f, int[] tiles, int w, ICollection<int> places, bool remove)
        {
            int h = tiles.Length / w;
            var m = f.Mass;
            var old = tiles.Select(t => t >= 0 && t < Count && f.Member[t]).ToArray();
            var mask = (bool[])old.Clone();
            foreach (int i in places) mask[i] = !remove;
            var result = (int[])tiles.Clone();
            Terrain before = MaskTerrain(old, w, h, f.Tall), after = MaskTerrain(mask, w, h, f.Tall);
            var touched = places as HashSet<int> ?? new HashSet<int>(places);
            var near = new HashSet<int>();
            foreach (int i in places)
                for (int y = Math.Max(0, i / w - f.Tall - 2); y <= Math.Min(h - 1, i / w + 2); y++)
                    for (int x = Math.Max(0, i % w - 2); x <= Math.Min(w - 1, i % w + 2); x++) near.Add(y * w + x);
            // What lies around the mass, for where it is taken away: the drop, or the ground.
            Func<int, int> outside = i =>
            {
                int x = i % w, y = i / w, best = -1, least = int.MaxValue;
                for (int o = 0; o < tiles.Length; o++)
                {
                    int t = tiles[o];
                    if (old[o] || t < 0 || t >= Count || sorts[t] == Cliff || sorts[t] == Solid) continue;
                    int far = Math.Max(Math.Abs(o % w - x), Math.Abs(o / w - y));
                    if (far < least) { least = far; best = t; }
                }
                return best >= 0 && (acts[best] == 13 || sorts[best] == Ground) ? best : plain;
            };
            var open = new Dictionary<int, Dictionary<int, int>>();
            foreach (int i in near)
            {
                int x = i % w, y = i / w;
                if (!mask[i]) { if (old[i]) result[i] = outside(i); continue; }
                long key = MassKey(after, tiles, mask, x, y);
                if (!touched.Contains(i) && old[i] && key == MassKey(before, tiles, old, x, y)) continue;
                var choice = MassChoice(m, key);
                if (choice != null) open[i] = choice; else result[i] = f.Fill;
            }
            // Each place takes the tile that the game uses there most and that goes with what stands beside it. Twice, so that the places behind count too.
            var order = open.Keys.OrderBy(i => i).ToList();
            foreach (int i in order) result[i] = open[i].OrderByDescending(t => t.Value).ThenBy(t => t.Key).First().Key;
            for (int round = 0; round < 3; round++)
            {
                bool changed = false;
                foreach (int i in order)
                {
                    int x = i % w, y = i / w, best = result[i];
                    double most = double.MinValue;
                    int total = open[i].Values.Sum();
                    foreach (var t in open[i])
                    {
                        if (pink[t.Key]) continue;
                        double fit = Math.Log((t.Value + .5) / (total + 1.0)) + (t.Key == result[i] ? .05 : 0);
                        if (x > 0) fit += MassFit(f, m.Right, result[i - 1], t.Key);
                        if (x < w - 1) fit += MassFit(f, m.Right, t.Key, result[i + 1]);
                        if (y > 0) fit += MassFit(f, m.Down, result[i - w], t.Key);
                        if (y < h - 1) fit += MassFit(f, m.Down, t.Key, result[i + w]);
                        if (fit > most) { most = fit; best = t.Key; }
                    }
                    if (best != result[i]) { result[i] = best; changed = true; }
                }
                if (!changed) break;
            }
            for (int i = 0; i < result.Length; i++) if (result[i] != tiles[i] && IsPink(result[i])) result[i] = tiles[i];
            return result;
        }

        /// <summary>How well two tiles of a mass go side by side: the game shows them so, or it never does.</summary>
        static double MassFit(Family f, Dictionary<int, int> pairs, int first, int second)
        {
            if (first < 0 || second < 0 || first >= Count || second >= Count || !f.Member[first] || !f.Member[second]) return 0;
            int n;
            pairs.TryGetValue(first * Count + second, out n);
            return n == 0 ? -3 : Math.Min(1.5, Math.Log(1 + n) / 2);
        }

        /// <summary>For a look at what was learned.</summary>
        public string DescribeMass(int tile)
        {
            var f = Of(tile);
            if (f == null || f.Mass == null) return "no mass for " + tile.ToString("X3");
            return "mass of " + f.Member.Count(b => b) + " tiles, middle " + f.Fill.ToString("X3") + ", face " + f.Tall + " tall, " + f.Mass.Seen.Count + " kinds of places in " + f.Mass.Uses + " places, known again " + (f.Mass.Score * 100).ToString("0") + "%, inside alike " + (f.Mass.Even * 100).ToString("0") + "%, fits " + (f.Mass.Fit * 100).ToString("0") + "%";
        }
    }
}
