using System;
using System.Collections.Generic;
using System.Linq;

namespace MinishMaker.UI
{
    /// <summary>
    /// How "Auto edges" reads cliffs. A room is a map of levels: a cliff tile tells which of its sides is lower, and ground that lies
    /// together is one level. Under a level, the rows of wall down to the lower ground are its wall, however tall that is.
    /// A cliff tile is then picked by what is lower, level or higher around its place, and by its row in the wall.
    /// </summary>
    public partial class AutoTiles
    {
        /// <summary>Levels and walls, of a room of the game or of a shape that is being drawn.</summary>
        internal class Terrain
        {
            public int W, H;
            public int[] Level;
            public int[] FromBottom;    // the row in a wall, counted from its foot, or -1
            public int[] Tall;          // how many rows that wall has
            public sbyte[] Out;         // for a wall that faces the edge of the room: the way it faces, or -1
            public bool[] Open;         // in a room of the game: open ground. Two places of open ground side by side are one level, whatever was worked out.
            public sbyte[] Low;         // in a room of the game: the side on which a place has lower ground, though rock of its own level stands there. Or null
            public bool[] Wet;          // water, or null. A cliff that stands in water has other tiles at its foot
            public bool Fringe;         // the high ground of this area has a row of rocks inside its rim, so a place also sees a rim that is one place away
        }

        const int Far = int.MinValue; // a level that is not known: open ground away from any cliff

        static readonly int[] WayX = { 0, 0, -1, 1 }, WayY = { -1, 1, 0, 0 }; // up, down, left, right, as in FlatView

        /// <summary>Where the low side of a cliff tile is, as an index of WayX, or -1.</summary>
        int Facing(int t)
        {
            if (t < 0 || t >= Count || sorts[t] != Cliff) return -1;
            switch (acts[t]) { case 42: return 1; case 43: return 0; case 44: return 3; case 45: return 2; }
            return -1;
        }

        static readonly HashSet<int> StairActs = new HashSet<int> { 38, 52, 63, 80, 81, 82, 83 };

        internal Terrain ReadTerrain(int[] tiles, int w, int h)
        {
            int n = w * h;
            var facing = new int[n];
            var wall = new bool[n];
            var stair = new bool[n];
            var solid = new bool[n];
            var ground = new bool[n];
            for (int i = 0; i < n; i++)
            {
                int t = tiles[i];
                facing[i] = Facing(t);
                wall[i] = facing[i] >= 0;
                stair[i] = t >= 0 && t < Count && StairActs.Contains(acts[t]);
                solid[i] = !wall[i] && !stair[i] && (t < 0 || t >= Count || sorts[t] == Cliff || sorts[t] == Solid);
                ground[i] = !wall[i] && !stair[i] && !solid[i];
            }
            var parent = Enumerable.Range(0, n).ToArray();
            Func<int, int> find = null;
            find = i => { while (parent[i] != i) { parent[i] = parent[parent[i]]; i = parent[i]; } return i; };
            Action<int, int> join = (a, b) => { a = find(a); b = find(b); if (a != b) parent[a] = b; };
            // Walls that stand together are one piece, with the solid tiles right beside them, such as their corners.
            var joined = new byte[n]; // 1 beside a wall, 2 one further
            for (int i = 0; i < n; i++)
            {
                if (!wall[i]) continue;
                int x = i % w, y = i / w;
                for (int d = 0; d < 4; d++)
                {
                    if (d == facing[i]) continue;
                    int a = x + WayX[d], b = y + WayY[d], o = b * w + a;
                    if (a < 0 || b < 0 || a >= w || b >= h || !(wall[o] || solid[o])) continue;
                    bool behind = d == (facing[i] ^ 1);
                    if (wall[o] && facing[o] == (d ^ 1) && !behind) continue; // it faces this way, so one of the two is lower
                    join(i, o);
                    if (solid[o]) joined[o] = 1;
                }
            }
            for (int i = 0; i < n; i++)
                if (joined[i] == 1)
                    foreach (int o in Next(i, w, h))
                        if (solid[o] && joined[o] == 0) { joined[o] = 2; join(i, o); }

            // What one piece is to another: the level of the second is the level of the first plus a number.
            var links = new Dictionary<int, List<KeyValuePair<int, int>>>();
            Action<int, int, int> link = (a, b, d) =>
            {
                if (a == b) return;
                List<KeyValuePair<int, int>> list;
                if (!links.TryGetValue(a, out list)) links[a] = list = new List<KeyValuePair<int, int>>();
                list.Add(new KeyValuePair<int, int>(b, d));
                if (!links.TryGetValue(b, out list)) links[b] = list = new List<KeyValuePair<int, int>>();
                list.Add(new KeyValuePair<int, int>(a, -d));
            };
            // Open ground belongs to the nearest wall: level with it behind the wall, and one lower in front of it.
            // Only close to a wall, because the ground of this game often runs around the end of a cliff.
            const int reach = 3;
            var owner = new int[n];
            var off = new int[n];
            var depth = new int[n];
            var queue = new Queue<int>();
            var faces = new sbyte[n];
            for (int i = 0; i < n; i++) owner[i] = -1;
            Action<int, int, int> seed = (o, piece, lower) =>
            {
                if (owner[o] < 0) { owner[o] = piece; off[o] = lower; depth[o] = 1; queue.Enqueue(o); }
                else link(owner[o], piece, off[o] - lower);
            };
            for (int i = 0; i < n; i++)
            {
                faces[i] = -1;
                if (!wall[i]) continue;
                int f = facing[i], x = i % w - WayX[f], y = i / w - WayY[f];
                if (x >= 0 && y >= 0 && x < w && y < h && ground[y * w + x]) seed(y * w + x, find(i), 0);
                x = i % w + WayX[f]; y = i / w + WayY[f];
                int steps = 0;
                while (x >= 0 && y >= 0 && x < w && y < h && solid[y * w + x] && joined[y * w + x] == 0 && steps < 3) { x += WayX[f]; y += WayY[f]; steps++; }
                if (x < 0 || y < 0 || x >= w || y >= h) { if (steps == 0) faces[i] = (sbyte)f; continue; }
                int o = y * w + x;
                if (ground[o]) seed(o, find(i), -1);
                else if ((wall[o] || joined[o] > 0) && !(steps == 0 && wall[o] && facing[o] == f)) link(find(i), find(o), -1);
            }
            while (queue.Count > 0)
            {
                int i = queue.Dequeue();
                foreach (int o in Next(i, w, h))
                {
                    if (!ground[o]) continue;
                    if (owner[o] < 0) { if (depth[i] < reach) { owner[o] = owner[i]; off[o] = off[i]; depth[o] = depth[i] + 1; queue.Enqueue(o); } }
                    else if (owner[o] != owner[i]) link(owner[i], owner[o], off[i] - off[o]);
                }
            }
            var levels = new Dictionary<int, int>();
            var pieces = new Dictionary<int, int>();
            for (int i = 0; i < n; i++) if (wall[i] || joined[i] > 0) Add(pieces, find(i), 1);
            foreach (var root in pieces.OrderByDescending(s => s.Value).ThenBy(s => s.Key).Select(s => s.Key))
            {
                if (levels.ContainsKey(root)) continue;
                levels[root] = 0;
                var next = new Queue<int>();
                next.Enqueue(root);
                while (next.Count > 0)
                {
                    int p = next.Dequeue();
                    List<KeyValuePair<int, int>> list;
                    if (!links.TryGetValue(p, out list)) continue;
                    foreach (var l in list)
                        if (!levels.ContainsKey(l.Key)) { levels[l.Key] = levels[p] + l.Value; next.Enqueue(l.Key); }
                }
            }
            var t2 = new Terrain { W = w, H = h, Level = new int[n], FromBottom = new int[n], Tall = new int[n], Out = faces, Open = ground, Fringe = crenel };
            t2.Wet = WetOf(tiles);
            const int far = int.MaxValue / 2;
            var dist = new int[n];
            var known = new bool[n];
            for (int i = 0; i < n; i++)
            {
                t2.FromBottom[i] = -1;
                t2.Level[i] = Far;
                if (wall[i] || joined[i] > 0) t2.Level[i] = levels[find(i)];
                else if (owner[i] >= 0) t2.Level[i] = levels[owner[i]] + off[i];
                known[i] = t2.Level[i] != Far;
                if (known[i]) queue.Enqueue(i); else dist[i] = far;
            }
            // Other solid tiles close by take the nearest level, and the lower one of two. What a wall faces is lower than the wall.
            while (queue.Count > 0)
            {
                int i = queue.Dequeue(), x = i % w, y = i / w;
                if (dist[i] >= 2) continue;
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int a = x + dx, b = y + dy, o = b * w + a;
                        if (a < 0 || b < 0 || a >= w || b >= h || known[o] || !solid[o]) continue;
                        int level = t2.Level[i] - (wall[i] && WayX[facing[i]] == dx && WayY[facing[i]] == dy ? 1 : 0);
                        if (dist[o] > dist[i] + 1) { dist[o] = dist[i] + 1; t2.Level[o] = level; queue.Enqueue(o); }
                        else if (dist[o] == dist[i] + 1 && level < t2.Level[o]) t2.Level[o] = level;
                    }
            }
            // A wall that faces sideways has lower ground on that side, also where rock of its own level goes on there: the face of
            // the cliff shows beside the high ground, as on Mount Crenel.
            if (crenel)
            {
                t2.Low = new sbyte[n];
                for (int i = 0; i < n; i++)
                {
                    t2.Low[i] = -1;
                    if (!wall[i] || facing[i] < 2 || t2.Level[i] == Far) continue;
                    int x = i % w + WayX[facing[i]], o = i + WayX[facing[i]];
                    if (x >= 0 && x < w && (wall[o] && facing[o] == 1 || solid[o]) && t2.Level[o] == t2.Level[i]) t2.Low[i] = (sbyte)facing[i];
                }
            }
            // On Mount Crenel every row of a rock face is marked as a cliff, so a wall is simply a run of them, whatever stands at its foot.
            for (int x = 0; crenel && x < w; x++)
                for (int y = h - 1; y >= 0; y--)
                {
                    int i = y * w + x;
                    if (!(wall[i] && facing[i] == 1)) continue;
                    int rows = 1;
                    while (y - rows >= 0 && wall[i - rows * w] && facing[i - rows * w] == 1) rows++;
                    // A face that the edge of the room cuts off shows neither its foot nor its top there.
                    int under = y == h - 1 ? 3 : 0, over = y - rows < 0 ? 3 : 0;
                    for (int k = 0; k < rows; k++) { t2.FromBottom[i - k * w] = k + under; t2.Tall[i - k * w] = rows + under + over; }
                    y -= rows - 1;
                }
            // Walls: from the foot of a level up to its topmost tile that faces down.
            for (int x = 0; !crenel && x < w; x++)
                for (int y = h - 1; y >= 0; y--)
                {
                    int i = y * w + x;
                    bool down = wall[i] && facing[i] == 1;
                    if (!(down || solid[i]) || t2.Level[i] == Far || !(y + 1 < h ? t2.Level[i + w] != Far && t2.Level[i] > t2.Level[i + w] : down)) continue;
                    int rows = 0, last = 0;
                    while (y - rows >= 0)
                    {
                        int o = i - rows * w;
                        if (t2.Level[o] != t2.Level[i] || !(wall[o] && facing[o] == 1 || solid[o]) || crenel && Array.IndexOf(CrenelRocks, tiles[o]) >= 0) break;
                        rows++;
                        if (wall[o]) last = rows;
                    }
                    if (last == 0)
                    {
                        // A column of solid tiles only: a corner piece, if a wall stands right beside it.
                        bool beside = false;
                        for (int k = 0; k < Math.Min(rows, 4); k++)
                            foreach (int o in new[] { i - k * w - 1, i - k * w + 1 })
                                if (o >= 0 && o < n && o / w == y - k && wall[o] && facing[o] == 1) beside = true;
                        last = beside ? Math.Min(rows, 4) : 0;
                    }
                    for (int k = 0; k < last; k++) { t2.FromBottom[i - k * w] = k; t2.Tall[i - k * w] = last; }
                }
            return t2;
        }

        /// <summary>Where a room has water that a cliff can stand in.</summary>
        internal bool[] WetOf(int[] tiles)
        {
            return tiles.Select(t => t >= 0 && t < Count && sorts[t] != Cliff && sorts[t] != Solid && (sorts[t] == Wet || acts[t] == 15 || acts[t] == 17)).ToArray();
        }

        /// <summary>A shape that is being drawn: high inside, and its lowest rows are the wall.</summary>
        internal static Terrain MaskTerrain(bool[] mask, int w, int h, int tall)
        {
            int n = w * h;
            var t = new Terrain { W = w, H = h, Level = new int[n], FromBottom = new int[n], Tall = new int[n], Out = new sbyte[n] };
            for (int i = 0; i < n; i++) { t.Level[i] = mask[i] ? 1 : 0; t.FromBottom[i] = -1; t.Out[i] = -1; }
            for (int x = 0; x < w; x++)
                for (int y = h - 2; y >= 0; y--)
                {
                    int i = y * w + x;
                    if (!mask[i] || mask[i + w]) continue;
                    int rows = 0;
                    while (y - rows >= 0 && mask[i - rows * w]) rows++;
                    // A column that is shorter than the wall keeps a row for the rim, if it can.
                    int wallRows = Math.Min(tall, rows > 1 && rows <= tall && y - rows >= 0 ? rows - 1 : rows);
                    for (int k = 0; k < wallRows; k++) { t.FromBottom[i - k * w] = k; t.Tall[i - k * w] = wallRows; }
                }
            return t;
        }

        /// <summary>The same for a room of several levels. Under each step the wall is as many times taller as the step is high.</summary>
        internal static Terrain LevelTerrain(int[] level, int w, int h, int tall)
        {
            int n = w * h;
            var t = new Terrain { W = w, H = h, Level = (int[])level.Clone(), FromBottom = new int[n], Tall = new int[n], Out = new sbyte[n] };
            for (int i = 0; i < n; i++) { t.FromBottom[i] = -1; t.Out[i] = -1; }
            for (int x = 0; x < w; x++)
                for (int y = h - 2; y >= 0; y--)
                {
                    int i = y * w + x, step = level[i] - level[i + w];
                    if (step <= 0) continue;
                    int rows = 0, want = Math.Min(12, tall * step);
                    while (y - rows >= 0 && level[i - rows * w] == level[i]) rows++;
                    int wallRows = Math.Min(want, rows > 1 && rows <= want && y - rows >= 0 ? rows - 1 : rows);
                    for (int k = 0; k < wallRows; k++) { t.FromBottom[i - k * w] = k; t.Tall[i - k * w] = wallRows; }
                }
            return t;
        }

        /// <summary>The pattern of a place if it needs a cliff tile, or 0.</summary>
        int PlaceOf(Terrain t, int x, int y) { int p = HighPattern(t, x, y); return HighPlace(p) ? p : 0; }

        /// <summary>How many levels a stroke makes: more than one gives a hill with steps, each as far in as its wall needs.</summary>
        public int Levels = 1;

        /// <summary>
        /// The levels of a room after a stroke. A stroke that begins on the lower ground under it raises that ground by a level and joins what it touches.
        /// One that begins on a hill and leaves it makes the hill larger. One that stays on the flat top of a hill, away from its rim, is a hill on that hill.
        /// Taking away lowers a hill by a level where the stroke stays on it, and cuts down to the lowest ground under the stroke where it does not.
        /// </summary>
        int[] Raise(Family f, bool[] walls, int[] was, int w, int h, ICollection<int> places, bool remove, int start)
        {
            var now = (int[])was.Clone();
            int low = places.Min(i => was[i]), from = start >= 0 && start < was.Length ? was[start] : low;
            bool level = places.All(i => was[i] == from);
            if (remove)
            {
                int to = level ? Math.Max(from - 1, was.Min()) : low;
                foreach (int i in places) if (now[i] > to) now[i] = to;
                return now;
            }
            bool rim = places.Any(i => walls[i] && was[i] == from); // it touches the rim or the wall of the very hill that it is on
            int top = from > low ? from : level && rim ? from : from + 1;
            foreach (int i in places) if (now[i] < top) now[i] = top;
            if (Levels <= 1) return now;
            // Steps: how far each place is from the edge of what was drawn.
            var deep = new int[was.Length];
            var next = new Queue<int>();
            var drawn = places as HashSet<int> ?? new HashSet<int>(places);
            foreach (int i in drawn)
            {
                int x = i % w, y = i / w;
                bool edge = false;
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                        if (x + dx < 0 || y + dy < 0 || x + dx >= w || y + dy >= h || !drawn.Contains(i + dy * w + dx)) edge = true;
                if (edge) { deep[i] = 1; next.Enqueue(i); }
            }
            while (next.Count > 0)
            {
                int i = next.Dequeue(), x = i % w, y = i / w;
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int o = i + dy * w + dx;
                        if (x + dx < 0 || y + dy < 0 || x + dx >= w || y + dy >= h || !drawn.Contains(o) || deep[o] != 0) continue;
                        deep[o] = deep[i] + 1;
                        next.Enqueue(o);
                    }
            }
            int inset = f.Tall + 2;
            foreach (int i in drawn)
            {
                int more = Math.Min(Levels - 1, (deep[i] - 1) / inset);
                if (more > 0 && now[i] < top + more) now[i] = top + more;
            }
            return now;
        }

        /// <summary>
        /// The levels of a room that is being drawn. Ground that walls close in is one piece, and a wall says which of the two pieces beside it is higher.
        /// Where a wall stands open, so that the same ground lies on both of its sides, only the ground close to it follows it.
        /// The largest piece is level 0.
        /// </summary>
        internal int[] HighLevels(int[] tiles, int w, int h, bool[] known, out bool[] walls)
        {
            int n = tiles.Length;
            if (!Floats) tiles = WithoutBanks(tiles, w, h);
            var wall = walls = new bool[n];
            var way = new sbyte[n];
            for (int i = 0; i < n; i++)
            {
                int t = tiles[i];
                bool any = t >= 0 && t < Count;
                wall[i] = any && (sorts[t] == Cliff || known[t]);
                way[i] = (sbyte)(any && sorts[t] == Cliff && acts[t] >= 42 && acts[t] <= 45 ? (acts[t] == 42 ? 1 : acts[t] == 43 ? 0 : acts[t] == 44 ? 3 : 2) : -1);
            }
            var stairs = tiles.Select(t => t >= 0 && t < Count && (acts[t] == 38 || acts[t] == 63 || acts[t] == 80 || acts[t] == 81 || acts[t] == 83)).ToArray();
            // Pieces of ground.
            var piece = new int[n];
            var sizes = new List<int>();
            for (int i = 0; i < n; i++) piece[i] = -1;
            for (int start = 0; start < n; start++)
            {
                if (wall[start] || piece[start] >= 0) continue;
                var list = new List<int> { start };
                piece[start] = sizes.Count;
                for (int k = 0; k < list.Count; k++)
                    foreach (int o in Next(list[k], w, h))
                        if (!wall[o] && piece[o] < 0 && stairs[o] == stairs[list[k]]) { piece[o] = sizes.Count; list.Add(o); }
                sizes.Add(list.Count);
            }
            // From a wall to the ground on its low side and on its high side, through the rest of the wall.
            Func<int, int, int> reach = (i, d) =>
            {
                int x = i % w, y = i / w, solids = 0;
                for (int step = 0; step < 14; step++)
                {
                    x += WayX[d]; y += WayY[d];
                    if (x < 0 || y < 0 || x >= w || y >= h) return -1;
                    int o = y * w + x;
                    if (!wall[o]) return o;
                    if (way[o] < 0) { if (++solids > 2) return -1; }
                    else if (way[o] != way[i]) return -1;
                }
                return -1;
            };
            var links = new Dictionary<int, List<KeyValuePair<int, int>>>();
            var lowAt = new int[n];
            var highAt = new int[n];
            var seeds = new Dictionary<int, int>(); // ground beside a wall that stands open: 1 on its high side, 0 on its low side
            for (int i = 0; i < n; i++)
            {
                lowAt[i] = highAt[i] = -1;
                if (way[i] < 0) continue;
                int lo = lowAt[i] = reach(i, way[i]), hi = highAt[i] = reach(i, way[i] ^ 1);
                if (lo < 0 || hi < 0) continue;
                if (piece[lo] == piece[hi]) { seeds[hi] = 1; if (!seeds.ContainsKey(lo)) seeds[lo] = 0; continue; }
                List<KeyValuePair<int, int>> list;
                if (!links.TryGetValue(piece[lo], out list)) links[piece[lo]] = list = new List<KeyValuePair<int, int>>();
                list.Add(new KeyValuePair<int, int>(piece[hi], 1));
                if (!links.TryGetValue(piece[hi], out list)) links[piece[hi]] = list = new List<KeyValuePair<int, int>>();
                list.Add(new KeyValuePair<int, int>(piece[lo], -1));
            }
            var of = new int[sizes.Count];
            var set = new bool[sizes.Count];
            foreach (int root in Enumerable.Range(0, sizes.Count).OrderByDescending(k => sizes[k]))
            {
                if (set[root]) continue;
                set[root] = true;
                var queue = new Queue<int>();
                queue.Enqueue(root);
                while (queue.Count > 0)
                {
                    int k = queue.Dequeue();
                    List<KeyValuePair<int, int>> list;
                    if (!links.TryGetValue(k, out list)) continue;
                    foreach (var l in list) if (!set[l.Key]) { set[l.Key] = true; of[l.Key] = of[k] + l.Value; queue.Enqueue(l.Key); }
                }
            }
            var levels = new int[n];
            for (int i = 0; i < n; i++) levels[i] = wall[i] ? int.MinValue : of[piece[i]];
            // Open walls: the ground within three steps of one follows the nearest of them.
            if (seeds.Count > 0)
            {
                var nearest = new Dictionary<int, int>(seeds);
                var edge = seeds.Keys.ToList();
                for (int step = 0; step < 3; step++)
                {
                    var more = new List<int>();
                    foreach (int i in edge)
                        foreach (int o in Next(i, w, h))
                            if (!wall[o] && piece[o] == piece[i] && stairs[o] == stairs[i] && !nearest.ContainsKey(o)) { nearest[o] = nearest[i]; more.Add(o); }
                    edge = more;
                }
                // A piece whose open walls nearly all have it on their high side is high as a whole.
                var ups = new int[sizes.Count];
                var downs = new int[sizes.Count];
                foreach (var s in seeds) if (s.Value == 1) ups[piece[s.Key]]++; else downs[piece[s.Key]]++;
                foreach (var s in nearest) if (s.Value == 1 && !(ups[piece[s.Key]] > downs[piece[s.Key]] * 2)) levels[s.Key]++;
                for (int i = 0; i < n; i++)
                    if (!wall[i] && ups[piece[i]] > downs[piece[i]] * 2 && links.ContainsKey(piece[i]) == false) levels[i] = of[piece[i]] + 1;
            }
            // A wall is as high as the ground on its high side.
            for (int i = 0; i < n; i++)
                if (way[i] >= 0) levels[i] = highAt[i] >= 0 ? levels[highAt[i]] : lowAt[i] >= 0 ? levels[lowAt[i]] + 1 : int.MinValue;
            for (int round = 0; round < 4; round++)
            {
                bool left = false;
                var next = (int[])levels.Clone();
                for (int i = 0; i < n; i++)
                {
                    if (levels[i] != int.MinValue) continue;
                    int best = int.MinValue, x = i % w, y = i / w;
                    // Its corners and rocks go with the walls that they stand beside, and with the ground if there is no wall.
                    for (int pass = 0; pass < 2 && best == int.MinValue; pass++)
                        for (int dy = -1; dy <= 1; dy++)
                            for (int dx = -1; dx <= 1; dx++)
                            {
                                int o = i + dy * w + dx;
                                if (x + dx < 0 || y + dy < 0 || x + dx >= w || y + dy >= h || levels[o] == int.MinValue) continue;
                                if ((pass == 0) == wall[o]) best = Math.Max(best, levels[o]);
                            }
                    if (best == int.MinValue) left = true; else next[i] = best;
                }
                levels = next;
                if (!left) break;
            }
            for (int i = 0; i < n; i++) if (levels[i] == int.MinValue) levels[i] = 0;
            return levels;
        }

        // How a place of high ground looks to the tile that stands there:
        // bit 0 is set; bits 1 to 5 are its row in a wall; then two bits for each of the eight places around it, in the order of FlatView:
        // 0 lower, 1 level, 2 higher; then one bit each for a wall to its left and to its right.
        // Where the rim has rocks inside it: one bit each for the top of the wall right below, and for lower ground two places to the left and to the right.
        // And one bit for water right beside the place.
        const int BandAt = 1, AroundAt = 6, WallBesideAt = 22, FringeAt = 24, WetAt = 27;

        static int HighPattern(Terrain t, int x, int y)
        {
            int i = y * t.W + x, p = 1;
            if (t.FromBottom[i] >= 0) p |= 1 + Math.Min(3, t.FromBottom[i]) * 4 + Math.Min(3, t.Tall[i] - 1 - t.FromBottom[i]) << BandAt;
            for (int k = 0; k < 8; k++)
            {
                int a = x + FlatView[k][0], b = y + FlatView[k][1], rel = 1;
                if (a < 0 || b < 0 || a >= t.W || b >= t.H)
                {
                    // Past the edge of a room everything goes on as it was, but a wall that faces the edge has lower ground there.
                    int f = t.Out[i];
                    if (f >= 0 && (f < 2 ? FlatView[k][1] == WayY[f] : FlatView[k][0] == WayX[f])) rel = 0;
                }
                else
                {
                    int o = b * t.W + a;
                    rel = t.Level[o] == Far || t.Level[i] == Far || t.Level[o] == t.Level[i] ? 1 : t.Level[o] < t.Level[i] ? 0 : 2;
                    // No cliff stands between two places of open ground, so a step there is only where two readings met.
                    if (rel != 1 && t.Open != null && t.Open[i] && t.Open[o] && (k < 4 || t.Open[y * t.W + a] || t.Open[b * t.W + x])) rel = 1;
                    if (rel == 1 && t.Low != null && t.Low[i] >= 0 && FlatView[k][0] == WayX[t.Low[i]] && !t.Open[o] && t.Level[o] != Far) rel = 0;
                    if ((k == 2 || k == 3) && rel == 1 && t.FromBottom[o] >= 0) p |= 1 << WallBesideAt + k - 2;
                }
                p |= rel << AroundAt + 2 * k;
            }
            if (t.Wet != null && !t.Wet[i] && (x > 0 && t.Wet[i - 1] || x + 1 < t.W && t.Wet[i + 1] || y > 0 && t.Wet[i - t.W] || y + 1 < t.H && t.Wet[i + t.W])) p |= 1 << WetAt;
            if (t.Fringe && t.FromBottom[i] < 0)
            {
                if (y + 1 < t.H && t.FromBottom[i + t.W] >= 0 && t.Level[i + t.W] == t.Level[i]) p |= 1 << FringeAt;
                for (int k = 0; k < 2; k++)
                {
                    int dx = k == 0 ? -1 : 1, a = x + dx, b = x + 2 * dx;
                    if (b < 0 || b >= t.W || t.Level[i + dx] != t.Level[i] || t.FromBottom[i + dx] >= 0) continue;
                    if (t.Level[i] != Far && t.Level[y * t.W + b] != Far && t.Level[y * t.W + b] < t.Level[i] || t.Low != null && t.Low[i + dx] >= 0 && WayX[t.Low[i + dx]] == dx) p |= 2 << FringeAt + k;
                }
            }
            return p;
        }

        static int HighKey(int band, int[] around)
        {
            int p = 1 | band << BandAt;
            for (int k = 0; k < 8; k++) p |= around[k] << AroundAt + 2 * k;
            return p;
        }

        /// <summary>True for a place that needs a cliff tile: in a wall, or with lower ground beside it.</summary>
        static bool HighEdge(int p)
        {
            if ((p & 1) == 0) return false;
            if ((p >> BandAt & 31) != 0) return true;
            for (int k = 0; k < 8; k++) if ((p >> AroundAt + 2 * k & 3) == 0) return true;
            return false;
        }

        /// <summary>How unlike two places are.</summary>
        static double HighApart(int p, int q)
        {
            double apart = 0;
            int a = p >> BandAt & 31, b = q >> BandAt & 31;
            if ((a == 0) != (b == 0)) apart += 12;
            else if (a != 0) apart += 3 * Math.Abs((a - 1) / 4 - (b - 1) / 4) + 3 * Math.Abs((a - 1) % 4 - (b - 1) % 4);
            for (int k = 0; k < 8; k++)
                if ((p >> AroundAt + 2 * k & 3) != (q >> AroundAt + 2 * k & 3)) apart += k < 4 ? 4 : 2;
            for (int k = 0; k < 2; k++)
                if ((p >> WallBesideAt + k & 1) != (q >> WallBesideAt + k & 1)) apart += 2;
            for (int k = 0; k < 3; k++)
                if ((p >> FringeAt + k & 1) != (q >> FringeAt + k & 1)) apart += 4;
            if ((p >> WetAt & 1) != (q >> WetAt & 1)) apart += 5;
            return apart;
        }

        /// <summary>
        /// True for a place of high ground that takes a tile of its own. Among clouds that is also the place beside the top of a rim:
        /// the rim goes on there with a small piece, where a hill has plain grass.
        /// </summary>
        bool HighPlace(int p) { return HighEdge(p) || (p & 1) != 0 && ((p >> WallBesideAt & 3) != 0 && Floats || (p >> FringeAt & 7) != 0); }

        /// <summary>The pattern of every place of a room of the game, or 0 where no cliff tile is needed.</summary>
        internal int[] HighPatterns(int[] tiles, int w, Dictionary<int, int> talls = null)
        {
            var t = ReadTerrain(tiles, w, tiles.Length / w);
            if (talls != null) for (int i = 0; i < tiles.Length; i++) if (t.FromBottom[i] == 0 && t.Tall[i] <= 4) Add(talls, t.Tall[i], 1);
            var ps = new int[tiles.Length];
            for (int i = 0; i < ps.Length; i++)
            {
                int p = HighPattern(t, i % w, i / w);
                if (HighPlace(p)) ps[i] = p;
            }
            return ps;
        }

        /// <summary>For tests: draws the cliffs of a room again from its levels alone.</summary>
        internal int[] Rebuild(Family f, int[] tiles, int w, int[] patterns)
        {
            var result = (int[])tiles.Clone();
            var open = new Dictionary<int, Choice>();
            for (int i = 0; i < tiles.Length; i++)
            {
                if (tiles[i] >= 0 && tiles[i] < Count && f.Member[tiles[i]]) result[i] = plain;
                if (patterns[i] != 0) open[i] = f.Learned.For(patterns[i]);
            }
            if (open.Count > 0) Solve(f, result, w, tiles.Length / w, open);
            return result;
        }
    }
}
