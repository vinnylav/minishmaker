using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using MinishMaker.Core;

namespace MinishMaker.UI
{
    /// <summary>
    /// Whole things for "Auto edges": a dead tree, a town tree, an arch. The game sets the same few top tiles down again and again,
    /// with the same trunk under them, and such a thing is learned from the original rooms: top tiles that touch only each other,
    /// the same way in at least three places, and what always stands under them. Picking any tile of one and clicking places all of it.
    /// Nothing extra is saved. Things are found again by their tiles.
    /// </summary>
    public class AutoThings
    {
        const int Least = 3, Widest = 5, Most = 20;
        // Where what it learns was looked at and is whole: the dead trees of Mt. Crenel, Hyrule Field and Royal Valley.
        // Elsewhere the same rules pick up halves of houses and market stalls, so there a tile is drawn as it is.
        static readonly int[] Checked = { 6, 3, 9 };
        static readonly Dictionary<long, AutoThings> areas = new Dictionary<long, AutoThings>();
        static ROM of;

        public class Thing
        {
            public int W, H, Seen, Alone;
            public int[] Up, Down; // per place: the top tile or 0 for none, the bottom tile or -1 for the ground as it is
            internal string Sign;
            internal List<int[]> Under = new List<int[]>(); // the bottom tiles of each place the game has it, with one tile around
            internal HashSet<int> Stands = new HashSet<int>(); // ground that the game sets it on
        }

        public readonly List<Thing> Things = new List<Thing>();
        readonly Dictionary<int, Thing> byTop = new Dictionary<int, Thing>(), byBottom = new Dictionary<int, Thing>();
        readonly AutoTiles ground;

        public static AutoThings For(int area, Room room)
        {
            if (of != ROM.Instance) { areas.Clear(); of = ROM.Instance; }
            AutoThings things;
            long key = AutoTiles.Key(area, room);
            if (!areas.TryGetValue(key, out things)) areas[key] = things = new AutoThings(area, room);
            return things;
        }

        public static void Forget() { areas.Clear(); }

        AutoThings(int area, Room first)
        {
            ground = AutoTiles.For(area, first);
            if (!first.Bg2Exists || first.GroundIsPicture || !Checked.Contains(area) && Environment.GetEnvironmentVariable("MM_ANY_THINGS") == null) return;
            bool top = first.Bg1Exists && !first.TopIsPicture;
            var trees = top ? AutoTrees.All(area, first) : new AutoTrees[0];
            int[][] looksUp = top ? AutoTiles.Looks(first, area, 1) : null, looksDown = AutoTiles.Looks(first, area, 2);
            var pinkUp = top ? PinkTiles.Of(first, 1, AutoTiles.Count, (t, i) => looksUp[t][i]) : null;
            var maps = new List<int[][]>(); // top, bottom and the width
            foreach (int other in AutoTiles.AlikeOf(area))
                foreach (var room in MapManager.Instance.MapAreas.Where(a => a.Index == other).SelectMany(a => a.Rooms))
                {
                    try
                    {
                        if (!room.Loaded) room.LoadRoom(other);
                        if (!top || !room.Bg2Exists || !room.Bg1Exists || room.GroundIsPicture || room.TopIsPicture || room.TileKey != first.TileKey) continue; // other pictures, other things
                        int w, w2;
                        var down = room.OriginalGround(other, out w);
                        var up = room.OriginalTop(other, out w2);
                        if (down == null || up == null || up.Length != down.Length || w != w2) continue;
                        maps.Add(new[] { up, down, new[] { w } });
                    }
                    catch (Exception) { continue; } // some rooms of the original game are empty
                }
            var found = Learn(maps);
            foreach (var t in found.Where(t => t.Seen >= Least).OrderByDescending(t => t.Seen).ThenByDescending(t => t.W * t.H).ThenBy(t => t.Sign, StringComparer.Ordinal))
            {
                // Not what other tools draw: trees that join, paths, water and cliffs. And nothing that this room shows in pink.
                if (t.Up.Any(u => u > 0 && (u >= AutoTiles.Count || pinkUp[u] || trees.Any(k => k.IsTree(1, u))))) continue;
                var whole = WithTrunk(t);
                // A thing stands on the ground with a trunk or a foot, and reaches out over ground that stays free.
                // A roof lies on its house all over, and an overhang or a shadow stands on nothing.
                if (t.Up.Count(u => u != 0) < 4 || whole.Down.Count(d => d >= 0 && ground.IsBlocked(d)) < 2) continue;
                if (!Enumerable.Range(0, t.Up.Length).Any(p => t.Up[p] != 0 && whole.Down[p] < 0)) continue;
                if (whole.Down.Any(d => d >= 0 && looksDown[d].Any(AutoTrees.StandIn))) continue;
                if (whole.Down.Any(d => d >= 0 && (d >= AutoTiles.Count || ground.IsPink(d) || ground.Of(d) != null || ground.IsCliff(d) || trees.Any(k => k.IsTree(2, d))))) continue;
                Things.Add(whole);
                foreach (int u in whole.Up) if (u > 0 && !byTop.ContainsKey(u)) byTop[u] = whole;
                foreach (int d in whole.Down) if (d >= 0 && !byBottom.ContainsKey(d)) byBottom[d] = whole;
            }
        }

        /// <summary>
        /// A thing with what stands under it: a bottom tile that blocks the way in nearly every place the game has the thing,
        /// or one other tile that is nearly always there. The rest is ground, which stays as it is.
        /// </summary>
        Thing WithTrunk(Thing t)
        {
            int h = t.H + 1;
            var down = Enumerable.Repeat(-1, t.W * h).ToArray();
            for (int p = 0; p < down.Length; p++)
            {
                var here = t.Under.Select(u => u[p]).Where(d => d >= 0).ToList();
                if (here.Count < t.Under.Count) continue; // beyond the room's rim somewhere
                var blocked = here.Where(ground.IsBlocked).ToList();
                var most = here.GroupBy(d => d).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).First();
                if (blocked.Count * 5 >= here.Count * 4) down[p] = blocked.GroupBy(d => d).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).First().Key;
                else if (most.Count() * 5 >= here.Count * 4 && !ground.IsOpen(most.Key) && p < t.Up.Length && t.Up[p] != 0) down[p] = most.Key;
            }
            // In the row below only a trunk that stands under the thing and goes on down.
            for (int x = 0; x < t.W; x++) if (down[(t.H - 1) * t.W + x] < 0) down[t.H * t.W + x] = -1;
            if (Enumerable.Range(0, t.W).All(x => down[t.H * t.W + x] < 0)) h = t.H;
            var whole = new Thing { W = t.W, H = h, Seen = t.Seen, Sign = t.Sign, Up = new int[t.W * h], Down = down.Take(t.W * h).ToArray() };
            Array.Copy(t.Up, whole.Up, t.Up.Length);
            // It can stand on whatever ground the game sets it on.
            foreach (var u in t.Under)
                for (int p = 0; p < whole.Down.Length; p++) if (u[p] >= 0 && whole.Down[p] >= 0 && u[p] != whole.Down[p] && !ground.IsBlocked(u[p])) whole.Stands.Add(u[p]);
            return whole;
        }

        /// <summary>
        /// The things of the top layer: tiles that the game nearly always sets down together, each with the same neighbor on the same side.
        /// Such tiles make one thing, whatever else stands next to it.
        /// </summary>
        List<Thing> Learn(List<int[][]> maps)
        {
            var seen = new Dictionary<int, int>();
            var beside = new Dictionary<long, int>(); // tile, side and neighbor
            int[] dx = { 1, 0, -1, 0 }, dy = { 0, 1, 0, -1 };
            foreach (var m in maps)
            {
                int w = m[2][0], h = m[0].Length / w;
                for (int i = 0; i < m[0].Length; i++)
                {
                    int t = m[0][i];
                    if (t == 0) continue;
                    AutoTiles.Add(seen, t, 1);
                    for (int d = 0; d < 4; d++)
                    {
                        int x = i % w + dx[d], y = i / w + dy[d];
                        int n = x < 0 || y < 0 || x >= w || y >= h ? 0 : m[0][y * w + x];
                        if (n != 0) AutoTiles.Add(beside, ((long)t << 2 | (long)d) << 16 | (long)n, 1);
                    }
                }
            }
            // A tile is tied to the neighbor that it has on one side nine times in ten, if that neighbor is tied to it as well.
            var tied = new Dictionary<long, int>(); // tile and side, then neighbor
            foreach (var b in beside)
            {
                int t = (int)(b.Key >> 18), n = (int)(b.Key & 0xFFFF);
                if (seen[t] >= Least && b.Value * 10 >= seen[t] * 9 && b.Value * 10 >= seen[n] * 9) tied[b.Key >> 16] = n;
            }
            var things = new List<Thing>();
            var done = new HashSet<int>();
            foreach (int first in seen.Keys.OrderBy(t => t))
            {
                if (done.Contains(first)) continue;
                var at = new Dictionary<int, Point> { { first, Point.Empty } };
                var open = new Queue<int>();
                open.Enqueue(first);
                done.Add(first);
                bool sound = true;
                while (open.Count > 0)
                {
                    int t = open.Dequeue();
                    for (int d = 0; d < 4; d++)
                    {
                        int n;
                        if (!tied.TryGetValue((long)t << 2 | (long)d, out n)) continue;
                        var p = new Point(at[t].X + dx[d], at[t].Y + dy[d]);
                        if (at.ContainsKey(n)) { if (at[n] != p) sound = false; continue; } // the same tile twice in one thing: no fixed shape
                        at[n] = p;
                        done.Add(n);
                        open.Enqueue(n);
                    }
                }
                if (!sound || at.Count < 2 || at.Count > Most || at.Values.Distinct().Count() != at.Count) continue;
                int left = at.Values.Min(p => p.X), topRow = at.Values.Min(p => p.Y), tw = at.Values.Max(p => p.X) - left + 1, th = at.Values.Max(p => p.Y) - topRow + 1;
                if (tw > Widest || th > Widest) continue;
                var thing = new Thing { W = tw, H = th, Up = new int[tw * th] };
                foreach (var p in at) thing.Up[(p.Value.Y - topRow) * tw + p.Value.X - left] = p.Key;
                thing.Sign = tw + ":" + string.Join(",", thing.Up);
                // Where the game has all of it, and what lies under it there and in the row below.
                foreach (var m in maps)
                    foreach (var place in Find(thing, m[0], null, m[2][0]))
                    {
                        int w = m[2][0], h = m[0].Length / w;
                        var under = new int[tw * (th + 1)];
                        for (int p = 0; p < under.Length; p++)
                        {
                            int x = place.X + p % tw, y = place.Y + p / tw;
                            under[p] = y >= h ? -1 : m[1][y * w + x];
                        }
                        thing.Under.Add(under);
                        thing.Seen++;
                        // Does it stand by itself here, with nothing else on the top layer touching it?
                        bool alone = true;
                        for (int p = 0; p < thing.Up.Length && alone; p++)
                        {
                            if (thing.Up[p] == 0) continue;
                            for (int d = 0; d < 4 && alone; d++)
                            {
                                int qx = p % tw + dx[d], qy = p / tw + dy[d], x = place.X + qx, y = place.Y + qy;
                                if (qx >= 0 && qy >= 0 && qx < tw && qy < th && thing.Up[qy * tw + qx] != 0) continue;
                                if (x >= 0 && y >= 0 && x < w && y < h && m[0][y * w + x] != 0) alone = false;
                            }
                        }
                        if (alone) thing.Alone++;
                    }
                things.Add(thing);
            }
            return things;
        }

        /// <summary>The thing that a tile is a part of, or null.</summary>
        public Thing Of(int layer, int tile)
        {
            Thing t;
            return tile > 0 && (layer == 1 ? byTop : byBottom).TryGetValue(tile, out t) ? t : null;
        }

        /// <summary>The top left corners of where a thing stands in a room.</summary>
        public static List<Point> Find(Thing t, int[] up, int[] down, int w)
        {
            int h = (down ?? up).Length / w;
            var found = new List<Point>();
            for (int y = 0; y <= h - t.H; y++)
                for (int x = 0; x <= w - t.W; x++)
                {
                    bool all = true;
                    for (int p = 0; p < t.Up.Length && all; p++)
                    {
                        int i = (y + p / t.W) * w + x + p % t.W;
                        all = (t.Up[p] == 0 || up != null && up[i] == t.Up[p]) && (t.Down == null || down == null || t.Down[p] < 0 || down[i] == t.Down[p]);
                    }
                    if (all) found.Add(new Point(x, y));
                }
            return found;
        }

        /// <summary>
        /// Both layers after a thing was set down on some places, or taken away there. One stands right under the first click,
        /// and drawing on sets more of them side by side. A thing only goes where the ground is open and nothing is in the way on top.
        /// </summary>
        public void Draw(Thing t, int[] up, int[] down, int w, ICollection<int> places, bool remove, int start, out int[] newUp, out int[] newDown)
        {
            int h = down.Length / w;
            newUp = up == null ? null : (int[])up.Clone();
            newDown = (int[])down.Clone();
            if (t == null || places.Count == 0 || t.Up.Any(u => u != 0) && up == null) return;
            if (remove)
            {
                foreach (var at in Find(t, up, down, w))
                {
                    if (!places.Any(i => i % w >= at.X && i % w < at.X + t.W && i / w >= at.Y && i / w < at.Y + t.H)) continue;
                    for (int p = 0; p < t.Up.Length; p++)
                    {
                        int i = (at.Y + p / t.W) * w + at.X + p % t.W;
                        if (t.Up[p] != 0) newUp[i] = 0;
                        if (t.Down[p] >= 0) newDown[i] = ground.Plain;
                    }
                }
                return;
            }
            int ox = start % w - t.W / 2, oy = start / w - t.H / 2;
            var wanted = new HashSet<Point>();
            foreach (int i in places) wanted.Add(new Point(i % w - Mod(i % w - ox, t.W), i / w - Mod(i / w - oy, t.H)));
            foreach (var at in wanted.OrderBy(p => p.Y).ThenBy(p => p.X))
            {
                if (at.X < 0 || at.Y < 0 || at.X + t.W > w || at.Y + t.H > h) continue;
                bool free = true;
                for (int p = 0; p < t.Up.Length && free; p++)
                {
                    int i = (at.Y + p / t.W) * w + at.X + p % t.W;
                    if (t.Up[p] != 0 && newUp[i] != 0) free = false;                    // a roof, a crown
                    else if (t.Down[p] >= 0 && !ground.IsOpen(newDown[i]) && !t.Stands.Contains(newDown[i])) free = false; // a cliff, water, a house, another thing
                }
                if (!free) continue;
                for (int p = 0; p < t.Up.Length; p++)
                {
                    int i = (at.Y + p / t.W) * w + at.X + p % t.W;
                    if (t.Up[p] != 0) newUp[i] = t.Up[p];
                    if (t.Down[p] >= 0) newDown[i] = t.Down[p];
                }
            }
        }

        static int Mod(int a, int n) { return (a % n + n) % n; }
    }
}
