using System;
using System.Collections.Generic;
using System.Linq;
using MinishMaker.Core;

namespace MinishMaker.UI
{
    /// <summary>
    /// "Reanalyze": a whole room looked at again. What lies in the room is read as a rough drawing: where the water is, where the paths run,
    /// where the ground is high. Then every place on an edge is checked against what Auto edges would put there today.
    /// A tile that Auto edges could have put there stays. A tile that does not belong there is picked again, with the places beside it.
    /// The shapes stay as they are, and so does everything that Auto edges does not draw: bridges, houses, fences, signs.
    /// </summary>
    public partial class AutoTiles
    {
        /// <summary>
        /// The number of the way in which Auto edges picks its tiles. Raise it by one with every change that makes Auto edges, Land or the trees
        /// pick other tiles than before. A room remembers the number that it was last reanalyzed with, so that it can say when there is a newer one.
        /// </summary>
        public const int Generation = 3;

        /// <summary>What happened to one kind of ground in a room that was looked at again.</summary>
        public class Redone
        {
            public string Name;
            public int Changed;
            public string Kept; // why it was left as it is, or null
        }

        /// <summary>How unlikely a tile may be at its place and still stay: it is there at least about a twentieth as often as the likeliest one.</summary>
        internal static double RedoLimit = 3;

        bool redoAll; // "Redo it all": every place that Auto edges may draw is picked again, whether or not its tile fits

        /// <summary>
        /// A whole room looked at again, on both layers: the land of a cave, then the edges of the ground, then the trees.
        /// top is null for a room with no top layer to draw on. told gets a line for each kind of thing that the room has.
        /// </summary>
        public static int[] RedoRoom(int area, Room room, int[] top, int[] bottom, int w, List<Redone> told, out int[] newTop, bool all = false)
        {
            newTop = top == null ? null : (int[])top.Clone();
            var now = (int[])bottom.Clone();
            // The floors and walls of a cave, where the game's own rooms of the kind pass this check untouched.
            var land = AutoLand.For(area, room);
            if (land.Works)
            {
                var one = new Redone { Name = "Floors and walls" };
                try
                {
                    if (!land.ReadsBack) one.Kept = "the game's own rooms of this kind do not read back the same";
                    else
                    {
                        int[] up, down;
                        land.Redo(newTop, now, w, out up, out down, all);
                        one.Changed = Differ(now, down) + (up == null ? 0 : Differ(newTop, up));
                        now = down;
                        newTop = up;
                    }
                }
                catch (Exception) { one.Kept = "it could not be read"; }
                told.Add(one);
            }
            now = For(area, room).Redo(now, w, told, all);
            if (newTop != null)
            {
                bool[] taken = null;
                var trees = new Redone { Name = "Trees" };
                bool any = false;
                foreach (var kind in AutoTrees.All(area, room))
                {
                    if (!kind.Any) continue;
                    try
                    {
                        int[] up, down;
                        var covered = kind.Redo(newTop, now, w, taken, out up, out down, all);
                        if (!covered.Any(c => c)) continue;
                        any = true;
                        trees.Changed += Differ(now, down) + Differ(newTop, up);
                        now = down;
                        newTop = up;
                        taken = taken == null ? covered : taken.Select((t, i) => t || covered[i]).ToArray();
                    }
                    catch (Exception) { trees.Kept = "they could not be read"; }
                }
                if (any || trees.Kept != null) told.Add(trees);
            }
            return now;
        }

        /// <summary>The ground of a room with its edges put right. told gets a line for each kind of ground that the room has.</summary>
        public int[] Redo(int[] tiles, int w, List<Redone> told, bool all = false)
        {
            redoAll = all;
            var now = (int[])tiles.Clone();
            if (tiles.Any(t => t < 0 || t >= Count)) return now;
            var cleaned = MainWindow.PinkCleaned(this, now, w);
            int pinks = Differ(now, cleaned);
            if (pinks > 0) told.Add(new Redone { Name = "Pink tiles", Changed = pinks });
            now = cleaned;
            // The lay of the land first, then what lies in it, then what lies on that: shallow water in deep water, a path over everything.
            var found = Kinds(now).OrderBy(f => f.Raised ? 0 : f.Mass != null ? 1 : f.Corners == null && !f.Soft ? 2 : f.Corners != null && !IsOpen(f.Fill) ? 3 : 4).ToList();
            foreach (var f in found)
            {
                var one = new Redone { Name = f.Raised ? (Floats ? "Clouds" : "High ground") : f.Mass != null ? "Walls" : f.Name };
                int[] next;
                try { next = f.Raised ? RedoHigh(f, now, w, one) : f.Mass != null ? RedoMass(f, now, w) : f.Corners != null ? RedoCorners(f, now, w, one) : RedoFlat(f, now, w, one, found); }
                catch (Exception) { next = null; one.Kept = "it could not be read"; }
                if (next != null)
                {
                    for (int i = 0; i < next.Length; i++) if (next[i] != now[i] && IsPink(next[i])) next[i] = now[i];
                    one.Changed = Differ(now, next);
                    now = next;
                }
                var same = told.FirstOrDefault(o => o.Name == one.Name && o.Kept == one.Kept);
                if (same != null) same.Changed += one.Changed; else told.Add(one);
            }
            return now;
        }

        /// <summary>The kinds of ground that a room has and that Auto edges draws: each is what picking one of its tiles would draw with.</summary>
        internal List<Family> Kinds(int[] tiles)
        {
            var found = new List<Family>();
            foreach (int t in tiles.Distinct().OrderBy(t => t))
            {
                var f = Of(t);
                if (f == null || found.Contains(f) || !f.Member[t]) continue;
                // A tile can be a part of two readings. The one that its plain middle leads to is the one that the brush draws with.
                if (f.Raised || Of(f.Fill) == f) found.Add(f);
            }
            return found;
        }

        /// <summary>
        /// For tests: a room as a rough drawing. Every edge of water, of a path and so on is taken away, so that plain water meets plain ground.
        /// Cliffs stay, because they are what says where the ground is high.
        /// </summary>
        internal int[] Roughened(int[] tiles, int w)
        {
            int h = tiles.Length / w;
            var now = (int[])tiles.Clone();
            var all = Kinds(tiles);
            foreach (var f in all)
            {
                if (f.Raised || f.Mass != null) continue;
                if (f.Corners != null)
                {
                    if (!DrawnWhole(f)) continue;
                    for (int i = 0; i < now.Length; i++)
                    {
                        CornerSet set;
                        int code = CornerCode(f, now[i], out set);
                        if (code <= 0 || code == 15) continue;
                        int filled = (code & 1) + (code >> 1 & 1) + (code >> 2 & 1) + (code >> 3 & 1);
                        now[i] = filled >= 3 ? f.Fill : set.Ground;
                    }
                    continue;
                }
                var others = all.Where(o => o != f && !o.Raised).ToList();
                var mask = MaskOf(f, now, w);
                var from = (int[])now.Clone();
                for (int i = 0; i < now.Length; i++)
                {
                    int p = Pattern(mask, w, h, i % w, i / w, FlatView), t = from[i];
                    if (others.Any(o => o.Member[t] || o.Ring[t]) || !f.Learned.Draws(t)) continue;
                    if ((p & 1) != 0) { if (!f.Soft && !Middle(p, false)) now[i] = f.Fill; }
                    else if (p != 0 && f.Ring[t] && sorts[t] == Ground) now[i] = Around(f, from, w, h, i);
                }
            }
            return now;
        }

        static int Differ(int[] a, int[] b) { int n = 0; for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) n++; return n; }

        /// <summary>True if Auto edges could have put this tile at a place that looks like this, or if the game has the tile at just such places.</summary>
        static bool Suits(Family f, int p, int tile)
        {
            if (f.Learned.AtHome(p, tile)) return true;
            var c = f.Learned.For(p);
            int at = Array.IndexOf(c.Tiles, tile);
            return at >= 0 && c.Cost[at] <= RedoLimit;
        }

        readonly Dictionary<int, bool> free = new Dictionary<int, bool>();

        /// <summary>True for open ground that is only ground: grass with or without a flower. An edge may be drawn over it, and never over a bridge or a doorstep.</summary>
        bool IsFree(int tile)
        {
            if (tile == plain) return true;
            bool yes;
            if (free.TryGetValue(tile, out yes)) return yes;
            yes = sorts[tile] == Ground && acts[tile] == acts[plain] && Even(tile) && Apart2(Whole(MeanOf(looks[tile])), MeanOf(looks[plain])) < 40;
            return free[tile] = yes;
        }

        static int Whole(double[] mean) { return 255 << 24 | (int)mean[0] << 16 | (int)mean[1] << 8 | (int)mean[2]; }

        /// <summary>The places that are picked again: the ones that are wrong, and the ones right beside them that may change, so that they can follow.</summary>
        static Dictionary<int, Choice> Opened(Family f, bool[] wrong, bool[] may, int[] patterns, int w)
        {
            int h = wrong.Length / w;
            var open = new Dictionary<int, Choice>();
            for (int i = 0; i < wrong.Length; i++)
            {
                if (!may[i]) continue;
                bool yes = wrong[i];
                for (int y = Math.Max(0, i / w - 1); y <= Math.Min(h - 1, i / w + 1) && !yes; y++)
                    for (int x = Math.Max(0, i % w - 1); x <= Math.Min(w - 1, i % w + 1) && !yes; x++) yes = wrong[y * w + x];
                if (yes) open[i] = f.Learned.For(patterns[i]);
            }
            return open;
        }

        /// <summary>Water, a path, tall grass: ground that lies flat, with an edge around it.</summary>
        int[] RedoFlat(Family f, int[] tiles, int w, Redone one, List<Family> all)
        {
            var others = all.Where(o => o != f && !o.Raised).ToList();
            int h = tiles.Length / w, n = tiles.Length;
            var mask = MaskOf(f, tiles, w);
            if (!mask.Any(m => m)) return null;
            var result = (int[])tiles.Clone();
            var ps = new int[n];
            bool[] wrong = new bool[n], may = new bool[n], ring = new bool[n];
            for (int i = 0; i < n; i++)
            {
                int p = ps[i] = Pattern(mask, w, h, i % w, i / w, FlatView), t = tiles[i];
                if ((p & 1) != 0)
                {
                    if (f.Soft) continue; // a path is its own middle everywhere
                    if (Middle(p, false)) { if (!IsMiddle(f, t)) result[i] = MiddleTile(f, i); continue; } // a piece of a bank that lies in the middle of the water
                    if (!f.Learned.Draws(t) || others.Any(o => o.Member[t] || o.Ring[t])) continue; // something that lies in it, or shallow water in deep water
                    may[i] = true;
                    wrong[i] = redoAll || !Suits(f, p, t);
                }
                else if (p != 0)
                {
                    ring[i] = f.Ring[t] && f.Learned.Draws(t) || IsBank(f, tiles, mask, w, h, i);
                    // Also in "Redo it all": the rail of a bridge is no tile that Auto edges draws, so the bridge is kept where it can be told apart.
                    if (!ring[i] && !IsFree(t) || others.Any(o => o.Member[t] || o.Ring[t])) continue; // a bridge, a tree, a house: whatever stands there stays
                    may[i] = true;
                    wrong[i] = redoAll || !Suits(f, p, ring[i] ? t : plain);
                }
                else if (f.Ring[t] && sorts[t] == Ground && OnlyEdge(f, t) && !IsOtherPath(f, t)) result[i] = Around(f, tiles, w, h, i); // a piece of an edge with nothing left to be the edge of
            }
            var open = Opened(f, wrong, may, ps, w);
            foreach (int i in open.Keys) result[i] = mask[i] ? f.Fill : ring[i] ? Around(f, tiles, w, h, i) : tiles[i];
            if (open.Count > 0) Solve(f, result, w, h, open);
            if (!MaskOf(f, result, w).SequenceEqual(mask)) { one.Kept = "its shape would have changed"; return null; }
            return result;
        }

        readonly Dictionary<Family, bool[]> onlyEdges = new Dictionary<Family, bool[]>();

        /// <summary>True for a tile that the rooms of the game show at the edge of this ground and hardly anywhere else.</summary>
        bool OnlyEdge(Family f, int tile)
        {
            bool[] only;
            if (!onlyEdges.TryGetValue(f, out only))
            {
                int[] uses = new int[Count], near = new int[Count];
                foreach (var s in samples)
                {
                    var mask = MaskOf(f, s.Tiles, s.W);
                    for (int i = 0; i < s.Tiles.Length; i++)
                    {
                        if (s.Tiles[i] < 0) continue;
                        uses[s.Tiles[i]]++;
                        if (OnEdge(Pattern(mask, s.W, s.H, i % s.W, i / s.W, FlatView), false)) near[s.Tiles[i]]++;
                    }
                }
                onlyEdges[f] = only = Enumerable.Range(0, Count).Select(t => uses[t] >= 3 && near[t] >= uses[t] * .9).ToArray();
            }
            return only[tile];
        }

        /// <summary>
        /// Cliffs. The levels of the room are read from its cliffs, and each place of a cliff is checked against them.
        /// If the room does not read the same afterwards, it was not understood, and its cliffs stay as they are.
        /// </summary>
        int[] RedoHigh(Family f, int[] tiles, int w, Redone one)
        {
            int h = tiles.Length / w, n = tiles.Length;
            var ps = HighPatterns(tiles, w);
            var result = (int[])tiles.Clone();
            bool[] wrong = new bool[n], may = new bool[n];
            for (int i = 0; i < n; i++)
            {
                int t = tiles[i];
                if (ps[i] == 0) continue;
                bool ground = sorts[t] == Ground;
                if (!(f.Member[t] && f.Learned.Draws(t)) && !(ground && IsFree(t))) continue; // stairs, a cave, a waterfall
                if (AtWater(tiles, w, i)) continue; // the bank of a lake belongs to the water
                may[i] = true;
                wrong[i] = redoAll || !Suits(f, ps[i], ground ? plain : t);
            }
            var open = Opened(f, wrong, may, ps, w);
            if (open.Count == 0) return result;
            foreach (int i in open.Keys) if (f.Member[tiles[i]]) result[i] = plain;
            Solve(f, result, w, h, open);
            if (!HighPatterns(result, w).SequenceEqual(ps)) { one.Kept = "the levels could not be read for certain"; return null; }
            return result;
        }

        bool AtWater(int[] tiles, int w, int i)
        {
            int h = tiles.Length / w;
            for (int y = Math.Max(0, i / w - 1); y <= Math.Min(h - 1, i / w + 1); y++)
                for (int x = Math.Max(0, i % w - 1); x <= Math.Min(w - 1, i % w + 1); x++)
                    if (sorts[tiles[y * w + x]] == Wet) return true;
            return false;
        }

        /// <summary>A solid mass with a face, such as a bank of cloud: a place that shows a tile which the game never has at such a place is picked again.</summary>
        int[] RedoMass(Family f, int[] tiles, int w)
        {
            int h = tiles.Length / w;
            var mask = tiles.Select(t => f.Member[t]).ToArray();
            var terrain = MaskTerrain(mask, w, h, f.Tall);
            var wrong = new List<int>();
            for (int i = 0; i < tiles.Length; i++)
            {
                if (!mask[i]) continue;
                var choice = MassChoice(f.Mass, MassKey(terrain, tiles, mask, i % w, i / w));
                if (choice != null && (redoAll || !choice.ContainsKey(tiles[i]))) wrong.Add(i);
            }
            return wrong.Count == 0 ? null : DrawMass(f, tiles, w, wrong, false);
        }

        /// <summary>
        /// A whole set from the tile pictures. Each corner of a tile is the ground or the fill, as most of the tiles around it say,
        /// and a tile that shows something else is put right.
        /// </summary>
        int[] RedoCorners(Family f, int[] tiles, int w, Redone one)
        {
            if (!DrawnWhole(f)) { one.Kept = "the game itself does not draw it with an edge all around"; return null; }
            return DrawCorners(f, tiles, w, new int[0], false, null, true, null, redoAll);
        }

        readonly Dictionary<Family, bool> drawnWhole = new Dictionary<Family, bool>();

        /// <summary>
        /// True if the rooms of the game show this set as it is read here: nearly all of its pieces lie where the corners around them say.
        /// The planks of a bridge are a set too, but a bridge ends without an edge, and putting one there would spoil it.
        /// </summary>
        bool DrawnWhole(Family f)
        {
            bool yes;
            if (drawnWhole.TryGetValue(f, out yes)) return yes;
            int pieces = 0, moved = 0;
            foreach (var s in samples)
            {
                var tiles = s.Tiles.Select(t => t < 0 ? 0 : t).ToArray();
                CornerSet set;
                int here = tiles.Count(t => CornerCode(f, t, out set) > 0);
                if (here == 0) continue;
                pieces += here;
                moved += Differ(tiles, DrawCorners(f, tiles, s.W, new int[0], false, null, true));
            }
            return drawnWhole[f] = pieces < 20 || moved * 10 <= pieces;
        }
    }
}
