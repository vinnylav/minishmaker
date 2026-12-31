using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using MinishMaker.Core;

namespace MinishMaker.UI
{
    /// <summary>
    /// Some rooms are built from big pieces that the game uses only once: a pool of lava with its rim, the walls around a boss.
    /// There is nothing to learn from how rooms place such tiles, so a piece is read as it lies in its room, on both layers, and stretched:
    /// its ends stay, and the rows and columns between them repeat in the order that shows the fewest seams.
    /// Nothing extra is saved. Shapes are read back from the tiles of the room.
    /// </summary>
    public class AutoPieces
    {
        const int Count = 2048;
        const int Top = 0, Bottom = 1; // the layers, as they are counted here

        public class Piece
        {
            public string Name;
            /// <summary>The walls around a room. What is drawn is the floor inside them, and the walls follow.</summary>
            public bool Frame;
            public int W, H;
            public readonly int[][] Tiles = new int[2][];                 // top and bottom layer, W * H tiles each, or null
            public int Left, Right, Above, Below;                         // how thick the ends are: the rim of a pool, or the walls of a frame
            public readonly int[] Floor = { -1, -1 }, Outside = { -1, -1 };
            internal readonly bool[][] Member = { new bool[Count], new bool[Count] };
            internal double[,] ColCost, RowCost;
            internal readonly Dictionary<int, int[]> Cols = new Dictionary<int, int[]>(), Rows = new Dictionary<int, int[]>();
            internal int Main { get { return Tiles[Bottom] != null ? Bottom : Top; } }
        }

        static readonly Dictionary<long, AutoPieces> areas = new Dictionary<long, AutoPieces>();
        static ROM of;

        readonly List<Piece> pieces = new List<Piece>();
        readonly int[][][] looks = new int[2][][];
        readonly int[][] acts = { new int[Count], new int[Count] };

        public static AutoPieces For(int area, Room room)
        {
            if (of != ROM.Instance) { areas.Clear(); of = ROM.Instance; }
            AutoPieces stamps;
            long key = AutoTiles.Key(area, room);
            if (!areas.TryGetValue(key, out stamps)) areas[key] = stamps = new AutoPieces(area, room);
            return stamps;
        }

        public static void Forget() { areas.Clear(); }

        public IEnumerable<Piece> Pieces { get { return pieces; } }

        /// <summary>The piece that this tile draws, or null. A wall of a frame, or what lies outside it, fills the room in: that takes floor away.</summary>
        public Piece Of(int layer, int tile, out bool takesAway)
        {
            takesAway = false;
            int l = layer == 1 ? Top : Bottom;
            if (tile < 0 || tile >= Count) return null;
            var p = pieces.FirstOrDefault(q => !q.Frame && q.Tiles[l] != null && q.Member[l][tile]);
            if (p != null) return p;
            p = pieces.FirstOrDefault(q => q.Frame && q.Tiles[l] != null && (q.Member[l][tile] || tile == q.Outside[l] || tile == q.Floor[l]));
            if (p != null) takesAway = tile != p.Floor[l];
            return p;
        }

        AutoPieces(int area, Room first)
        {
            try
            {
                bool top = first.Bg1Exists && !first.TopIsPicture;
                looks[Top] = top ? AutoTiles.Looks(first, area, 1) : null;
                looks[Bottom] = AutoTiles.Looks(first, area, 2);
                for (int l = 0; l < 2; l++)
                    for (int t = 0; t < Count; t++)
                    {
                        byte[] type = null;
                        int block, act;
                        if (l == Top && !top || first.GetMetaTileData(ref type, t, l == Top ? 1 : 2) == null || type == null || type.Length < 2) { acts[l][t] = -1; continue; }
                        Collision.Raw(type[0] | type[1] << 8, out block, out act);
                        acts[l][t] = act;
                    }
                long mine = AutoTiles.Key(area, first);
                var rooms = new List<int[][]>();
                var widths = new List<int>();
                foreach (var room in MapManager.Instance.MapAreas.Where(a => a.Index == area).SelectMany(a => a.Rooms))
                {
                    try
                    {
                        if (!room.Loaded) room.LoadRoom(area);
                        if (!room.Bg2Exists || room.GroundIsPicture || AutoTiles.Key(area, room) != mine) continue;
                        int w, w2 = 0;
                        var down = room.OriginalGround(area, out w);
                        if (down == null || w <= 0 || down.Any(t => t >= Count)) continue;
                        var up = top && room.Bg1Exists && !room.TopIsPicture ? room.OriginalTop(area, out w2) : null;
                        if (up != null && (w2 != w || up.Length != down.Length || up.Any(t => t >= Count))) up = null;
                        rooms.Add(new[] { up, down });
                        widths.Add(w);
                    }
                    catch (Exception) { }
                }
                for (int i = 0; i < rooms.Count; i++) FindPools(rooms[i], widths[i]);
                // Where an area has many rooms, their walls are learned from how the rooms use them, bends and all. A frame is for the room that stands alone.
                if (rooms.Count == 1) FindFrame(rooms[0], widths[0]);
            }
            catch (Exception) { pieces.Clear(); }
        }

        // ---- reading the pieces

        static int Apart(int a, int b)
        {
            return Math.Abs((a >> 16 & 255) - (b >> 16 & 255)) + Math.Abs((a >> 8 & 255) - (b >> 8 & 255)) + Math.Abs((a & 255) - (b & 255));
        }

        /// <summary>How badly the second tile goes on from the first: to its right, or below it.</summary>
        double Seam(int layer, int a, int b, bool right)
        {
            if (a < 0 || b < 0 || a >= Count || b >= Count || looks[layer] == null) return 0;
            int[] p = looks[layer][a], q = looks[layer][b];
            int sum = 0;
            for (int k = 0; k < 16; k++) sum += right ? Apart(p[k * 16 + 15], q[k * 16]) : Apart(p[240 + k], q[k]);
            return sum / 16.0;
        }

        /// <summary>What it costs to put column b after column a, counted over some rows: nothing where it follows by itself.</summary>
        void Costs(Piece p, IEnumerable<int> rowsCounted, IEnumerable<int> colsCounted)
        {
            const double jump = 6;
            var rows = rowsCounted.ToList();
            var cols = colsCounted.ToList();
            p.ColCost = new double[p.W, p.W];
            p.RowCost = new double[p.H, p.H];
            for (int a = 0; a < p.W; a++)
                for (int b = 0; b < p.W; b++)
                {
                    if (b == a + 1) continue;
                    double sum = 0;
                    int n = 0;
                    for (int l = 0; l < 2; l++) if (p.Tiles[l] != null) foreach (int r in rows) { sum += Seam(l, p.Tiles[l][r * p.W + a], p.Tiles[l][r * p.W + b], true); n++; }
                    p.ColCost[a, b] = jump + (n == 0 ? 0 : sum / n);
                }
            for (int a = 0; a < p.H; a++)
                for (int b = 0; b < p.H; b++)
                {
                    if (b == a + 1) continue;
                    double sum = 0;
                    int n = 0;
                    for (int l = 0; l < 2; l++) if (p.Tiles[l] != null) foreach (int c in cols) { sum += Seam(l, p.Tiles[l][a * p.W + c], p.Tiles[l][b * p.W + c], false); n++; }
                    p.RowCost[a, b] = jump + (n == 0 ? 0 : sum / n);
                }
        }

        /// <summary>
        /// A pool: a block of tiles that lies in the room as it lies in the list of tiles, with one kind of ground all around it,
        /// and an inside that is alike enough to go on in any order. A house is such a block too, but its inside is a picture.
        /// </summary>
        void FindPools(int[][] room, int w)
        {
            var found = new List<int[]>(); // layer, x, y, wide, high, ground
            for (int l = 0; l < 2; l++)
            {
                var g = room[l];
                if (g == null || looks[l] == null) continue;
                int h = g.Length / w;
                var used = new bool[g.Length];
                for (int y = 1; y < h - 1; y++)
                    for (int x = 1; x < w - 1; x++)
                    {
                        if (used[y * w + x] || g[y * w + x] <= 0) continue;
                        int x1 = x, y1 = y;
                        while (x1 + 1 < w - 1 && g[y * w + x1 + 1] == g[y * w + x1] + 1 && g[y * w + x1] % 16 != 15) x1++;
                        while (y1 + 1 < h - 1 && Enumerable.Range(x, x1 - x + 1).All(a => g[(y1 + 1) * w + a] == g[y1 * w + a] + 16)) y1++;
                        int wide = x1 - x + 1, high = y1 - y + 1;
                        if (wide < 4 || high < 4) continue;
                        for (int b = y; b <= y1; b++) for (int a = x; a <= x1; a++) used[b * w + a] = true;
                        var ring = new List<int>();
                        for (int b = y - 1; b <= y1 + 1; b++) for (int a = x - 1; a <= x1 + 1; a++) if (b < y || b > y1 || a < x || a > x1) ring.Add(g[b * w + a]);
                        var ground = ring.GroupBy(t => t).OrderByDescending(t => t.Count()).First();
                        if (ground.Count() < ring.Count * .9 || ground.Key < 0) continue;
                        if (!GoesOn(l, g, w, x, y, wide, high)) continue;
                        found.Add(new[] { l, x, y, wide, high, ground.Key });
                    }
            }
            foreach (var f in found.Where(q => q[0] == Bottom || !found.Any(o => o[0] == Bottom && o.Skip(1).Take(4).SequenceEqual(q.Skip(1).Take(4)))))
            {
                var p = new Piece { W = f[3], H = f[4], Left = 1, Right = 1, Above = 1, Below = 1 };
                foreach (var part in found.Where(o => o.Skip(1).Take(4).SequenceEqual(f.Skip(1).Take(4))))
                {
                    int l = part[0];
                    p.Tiles[l] = new int[p.W * p.H];
                    for (int i = 0; i < p.Tiles[l].Length; i++) { int t = room[l][(f[2] + i / p.W) * w + f[1] + i % p.W]; p.Tiles[l][i] = t; p.Member[l][t] = true; }
                    p.Floor[l] = part[5];
                }
                if (pieces.Any(o => !o.Frame && Enumerable.Range(0, 2).Any(l => o.Tiles[l] != null && p.Tiles[l] != null && o.Member[l][p.Tiles[l][0]]))) continue;
                bool lava = Enumerable.Range(0, 2).Any(l => p.Tiles[l] != null && p.Tiles[l].Count(t => acts[l][t] == 90) * 2 > p.Tiles[l].Length);
                bool water = Enumerable.Range(0, 2).Any(l => p.Tiles[l] != null && p.Tiles[l].Count(t => acts[l][t] == 15 || acts[l][t] == 16) * 2 > p.Tiles[l].Length);
                p.Name = lava ? "Lava" : water ? "Water" : "Patch";
                Costs(p, Enumerable.Range(0, p.H), Enumerable.Range(0, p.W));
                pieces.Add(p);
            }
        }

        /// <summary>True if the inside of a block is one kind of ground: its tiles are of one color, and going back a column or a row shows no more of a seam than going on.</summary>
        bool GoesOn(int l, int[] g, int w, int x, int y, int wide, int high)
        {
            Func<int, int, int> at = (c, r) => g[(y + r) * w + x + c];
            var means = new List<double[]>();
            for (int r = 1; r < high - 1; r++)
                for (int c = 1; c < wide - 1; c++)
                {
                    var look = looks[l][at(c, r)];
                    means.Add(new[] { look.Average(p => p >> 16 & 255), look.Average(p => p >> 8 & 255), look.Average(p => p & 255) });
                }
            var mean = new[] { means.Average(m => m[0]), means.Average(m => m[1]), means.Average(m => m[2]) };
            if (means.Max(m => Math.Abs(m[0] - mean[0]) + Math.Abs(m[1] - mean[1]) + Math.Abs(m[2] - mean[2])) > 120) return false;
            Func<int, int, double> col = (a, b) => Enumerable.Range(1, high - 2).Average(r => Seam(l, at(a, r), at(b, r), true));
            Func<int, int, double> row = (a, b) => Enumerable.Range(1, wide - 2).Average(c => Seam(l, at(c, a), at(c, b), false));
            double onCol = wide > 3 ? Enumerable.Range(1, wide - 3).Average(c => col(c, c + 1)) : 0, onRow = high > 3 ? Enumerable.Range(1, high - 3).Average(r => row(r, r + 1)) : 0;
            double backCol = double.MaxValue, backRow = double.MaxValue;
            for (int a = 1; a < wide - 1; a++) for (int b = 1; b <= a; b++) backCol = Math.Min(backCol, col(a, b));
            for (int a = 1; a < high - 1; a++) for (int b = 1; b <= a; b++) backRow = Math.Min(backRow, row(a, b));
            return onCol > 1 && onRow > 1 && backCol <= 1.25 * onCol + 2 && backRow <= 1.25 * onRow + 2;
        }

        /// <summary>
        /// A frame: a room that is a floor with a wall on each side, each wall some tiles thick and marked as a cliff that faces the floor.
        /// </summary>
        void FindFrame(int[][] room, int w)
        {
            var g = room[Bottom];
            int h = g.Length / w;
            if (w < 8 || h < 8) return;
            Func<int, int, int> act = (x, y) => acts[Bottom][g[y * w + x]];
            int ym = h / 2, x0 = 0, x1 = w - 1;
            while (x0 < 3 && act(x0, ym) != 44) x0++;
            int left = 0;
            while (x0 < w && act(x0, ym) == 44) { x0++; left++; }
            while (x1 > w - 4 && act(x1, ym) != 45) x1--;
            int right = 0;
            while (x1 >= 0 && act(x1, ym) == 45) { x1--; right++; }
            if (left == 0 || right == 0 || x1 - x0 < 3) return;
            int xm = (x0 + x1) / 2, y0 = 0, y1 = h - 1;
            while (y0 < 3 && act(xm, y0) != 42) y0++;
            int above = 0;
            while (y0 < h && act(xm, y0) == 42) { y0++; above++; }
            while (y1 > h - 4 && act(xm, y1) != 43) y1--;
            int below = 0;
            while (y1 >= 0 && act(xm, y1) == 43) { y1--; below++; }
            if (above == 0 || below == 0 || y1 - y0 < 3 || x0 - left < 0 || x1 + right >= w || y0 - above < 0 || y1 + below >= h) return;
            for (int y = y0; y <= y1; y++)
            {
                for (int k = 1; k <= left; k++) if (act(x0 - k, y) != 44) return;
                for (int k = 1; k <= right; k++) if (act(x1 + k, y) != 45) return;
            }
            for (int x = x0; x <= x1; x++)
            {
                for (int k = 1; k <= above; k++) if (act(x, y0 - k) != 42) return;
                for (int k = 1; k <= below; k++) if (act(x, y1 + k) != 43) return;
            }
            var p = new Piece { Name = "Walls", Frame = true, Left = left, Right = right, Above = above, Below = below, W = left + x1 - x0 + 1 + right, H = above + y1 - y0 + 1 + below };
            int fx = x0 - left, fy = y0 - above;
            for (int l = 0; l < 2; l++)
            {
                if (room[l] == null) continue;
                p.Tiles[l] = new int[p.W * p.H];
                var inside = new List<int>();
                var outside = new List<int>();
                for (int i = 0; i < room[l].Length; i++)
                {
                    int x = i % w - fx, y = i / w - fy, t = room[l][i];
                    if (x < 0 || y < 0 || x >= p.W || y >= p.H) { outside.Add(t); continue; }
                    p.Tiles[l][y * p.W + x] = t;
                    if (x >= left && x < p.W - right && y >= above && y < p.H - below) inside.Add(t); else p.Member[l][t] = true;
                }
                p.Floor[l] = inside.GroupBy(t => t).OrderByDescending(t => t.Count()).First().Key;
                p.Outside[l] = outside.Count == 0 ? -1 : outside.GroupBy(t => t).OrderByDescending(t => t.Count()).First().Key;
                // What lies on the floor is no part of the walls, even where a wall shows the same tile.
                foreach (int t in inside) p.Member[l][t] = false;
                if (p.Outside[l] >= 0) p.Member[l][p.Outside[l]] = false;
            }
            if (p.Member[Bottom][p.Floor[Bottom]] || p.Floor[Bottom] == p.Outside[Bottom]) return;
            // The top layer only goes along where it shows walls too.
            if (p.Tiles[Top] != null && !Enumerable.Range(0, p.W * p.H).Any(i => p.Member[Top][p.Tiles[Top][i]] && p.Tiles[Top][i] != 0)) p.Tiles[Top] = null;
            Costs(p, Enumerable.Range(0, above).Concat(Enumerable.Range(p.H - below, below)), Enumerable.Range(0, left).Concat(Enumerable.Range(p.W - right, right)));
            pieces.Add(p);
        }

        // ---- stretching

        /// <summary>Which of the rows or columns from..to stand at n places in a row, between the one before them and the one after them.</summary>
        static int[] Between(double[,] cost, int from, int to, int n)
        {
            int m = to - from + 1;
            if (n <= 0 || m <= 0) return new int[0];
            if (n == m) return Enumerable.Range(from, m).ToArray();
            var best = new double[n, m];
            var came = new int[n, m];
            for (int s = 0; s < m; s++) best[0, s] = from > 0 ? cost[from - 1, from + s] : 0;
            for (int k = 1; k < n; k++)
                for (int s = 0; s < m; s++)
                {
                    best[k, s] = double.MaxValue;
                    for (int q = 0; q < m; q++)
                    {
                        double c = best[k - 1, q] + cost[from + q, from + s];
                        if (c < best[k, s]) { best[k, s] = c; came[k, s] = q; }
                    }
                }
            int last = 0, size = cost.GetLength(0);
            double least = double.MaxValue;
            for (int s = 0; s < m; s++)
            {
                double c = best[n - 1, s] + (to + 1 < size ? cost[from + s, to + 1] : 0);
                if (c < least) { least = c; last = s; }
            }
            var seq = new int[n];
            for (int k = n - 1; k >= 0; k--) { seq[k] = from + last; last = came[k, last]; }
            return seq;
        }

        /// <summary>The columns of a pool that is n tiles wide: its rim at both ends, and its inside between.</summary>
        static int[] Whole(Piece p, bool cols, int n)
        {
            var known = cols ? p.Cols : p.Rows;
            int[] seq;
            if (known.TryGetValue(n, out seq)) return seq;
            int size = cols ? p.W : p.H, first = cols ? p.Left : p.Above, last = cols ? p.Right : p.Below;
            if (n <= first + last)
            {
                int a = (n + 1) / 2;
                seq = Enumerable.Range(0, a).Concat(Enumerable.Range(size - (n - a), n - a)).ToArray();
            }
            else seq = Enumerable.Range(0, first).Concat(Between(cols ? p.ColCost : p.RowCost, first, size - last - 1, n - first - last)).Concat(Enumerable.Range(size - last, last)).ToArray();
            return known[n] = seq;
        }

        /// <summary>The rows of a wall beside a floor that is n tiles long, without the corners.</summary>
        static int[] Middle(Piece p, bool cols, int n)
        {
            var known = cols ? p.Cols : p.Rows;
            int[] seq;
            if (known.TryGetValue(n, out seq)) return seq;
            return known[n] = cols ? Between(p.ColCost, p.Left, p.W - p.Right - 1, n) : Between(p.RowCost, p.Above, p.H - p.Below - 1, n);
        }

        // ---- drawing

        /// <summary>
        /// Draws with a piece, or takes it away, on both layers. top may be null in a room without a top layer.
        /// Only what the stroke touches is worked out again, and the runs of rim or wall that it makes longer or shorter.
        /// </summary>
        public void Draw(Piece p, int[] top, int[] bottom, int w, ICollection<int> places, bool remove, out int[] up, out int[] down)
        {
            up = top == null ? null : (int[])top.Clone();
            down = (int[])bottom.Clone();
            var now = new[] { up, down };
            if (p.Frame) DrawFrame(p, new[] { top, bottom }, now, w, places, remove);
            else DrawPool(p, new[] { top, bottom }, now, w, places, remove);
        }

        void DrawPool(Piece p, int[][] was, int[][] now, int w, ICollection<int> places, bool remove)
        {
            int main = was[p.Main] != null ? p.Main : Bottom, n = was[Bottom].Length, h = n / w;
            if (p.Tiles[main] == null) return;
            var mask = was[main].Select(t => t >= 0 && t < Count && p.Member[main][t]).ToArray();
            var touched = new bool[n];
            foreach (int i in places)
            {
                if (i < 0 || i >= n) continue;
                if (remove && mask[i]) for (int l = 0; l < 2; l++) if (now[l] != null && p.Tiles[l] != null && p.Floor[l] >= 0) now[l][i] = p.Floor[l];
                mask[i] = !remove;
                touched[i] = true;
                if (i % w > 0) touched[i - 1] = true;
                if (i % w < w - 1) touched[i + 1] = true;
                if (i >= w) touched[i - w] = true;
                if (i + w < n) touched[i + w] = true;
            }
            // Each tile stands where its row and its column put it: both are counted along the run that it lies in.
            int[] col = new int[n], row = new int[n];
            var again = new bool[n];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    if (!mask[y * w + x] || x > 0 && mask[y * w + x - 1]) continue;
                    int x1 = x;
                    while (x1 + 1 < w && mask[y * w + x1 + 1]) x1++;
                    var seq = Whole(p, true, x1 - x + 1);
                    bool any = Enumerable.Range(x, x1 - x + 1).Any(a => touched[y * w + a]);
                    for (int a = x; a <= x1; a++) { col[y * w + a] = seq[a - x]; again[y * w + a] |= any; }
                }
            for (int x = 0; x < w; x++)
                for (int y = 0; y < h; y++)
                {
                    if (!mask[y * w + x] || y > 0 && mask[(y - 1) * w + x]) continue;
                    int y1 = y;
                    while (y1 + 1 < h && mask[(y1 + 1) * w + x]) y1++;
                    var seq = Whole(p, false, y1 - y + 1);
                    bool any = Enumerable.Range(y, y1 - y + 1).Any(b => touched[b * w + x]);
                    for (int b = y; b <= y1; b++) { row[b * w + x] = seq[b - y]; again[b * w + x] |= any; }
                }
            for (int i = 0; i < n; i++)
                if (mask[i] && again[i])
                    for (int l = 0; l < 2; l++)
                        if (now[l] != null && p.Tiles[l] != null) now[l][i] = p.Tiles[l][row[i] * p.W + col[i]];
        }

        // What a place outside the floor is to the floor: nothing, a wall on one of four sides, or one of four corners. The rest says how deep in the wall it lies.
        const int None = 0, WallLeft = 1, WallRight = 2, WallAbove = 3, WallBelow = 4, CornerAt = 5;

        void DrawFrame(Piece p, int[][] was, int[][] now, int w, ICollection<int> places, bool remove)
        {
            int n = was[Bottom].Length, h = n / w;
            var g = was[Bottom];
            // The floor is what is neither wall nor outside, where it touches real floor: a door set into a wall is none.
            var open = g.Select(t => t >= 0 && t < Count && !p.Member[Bottom][t] && t != p.Outside[Bottom]).ToArray();
            var floor = new bool[n];
            var next = new Queue<int>();
            for (int i = 0; i < n; i++) if (open[i] && g[i] == p.Floor[Bottom]) { floor[i] = true; next.Enqueue(i); }
            while (next.Count > 0)
            {
                int i = next.Dequeue();
                foreach (int o in new[] { i % w > 0 ? i - 1 : -1, i % w < w - 1 ? i + 1 : -1, i - w, i + w })
                    if (o >= 0 && o < n && open[o] && !floor[o]) { floor[o] = true; next.Enqueue(o); }
            }
            var near = new bool[n];
            int reach = Math.Max(Math.Max(p.Left, p.Right), Math.Max(p.Above, p.Below)) + 1;
            foreach (int i in places)
            {
                if (i < 0 || i >= n) continue;
                if (!remove && !floor[i]) for (int l = 0; l < 2; l++) if (now[l] != null && p.Tiles[l] != null && p.Floor[l] >= 0) now[l][i] = p.Floor[l];
                floor[i] = !remove;
                for (int y = Math.Max(0, i / w - reach); y <= Math.Min(h - 1, i / w + reach); y++)
                    for (int x = Math.Max(0, i % w - reach); x <= Math.Min(w - 1, i % w + reach); x++) near[y * w + x] = true;
            }
            Func<int, int, bool> at = (x, y) => x >= 0 && y >= 0 && x < w && y < h && floor[y * w + x];
            var kind = new int[n];
            var deep = new int[n]; // which column of a side wall, or which row of a wall above or below; for a corner both
            for (int i = 0; i < n; i++)
            {
                if (floor[i]) continue;
                int x = i % w, y = i / w, least = int.MaxValue;
                for (int k = 1; k <= p.Left; k++) if (at(x + k, y)) { if (k < least) { least = k; kind[i] = WallLeft; deep[i] = p.Left - k; } break; }
                for (int k = 1; k <= p.Right; k++) if (at(x - k, y)) { if (k < least) { least = k; kind[i] = WallRight; deep[i] = p.W - p.Right + k - 1; } break; }
                for (int k = 1; k <= p.Above; k++) if (at(x, y + k)) { if (k < least) { least = k; kind[i] = WallAbove; deep[i] = p.Above - k; } break; }
                for (int k = 1; k <= p.Below; k++) if (at(x, y - k)) { if (k < least) { least = k; kind[i] = WallBelow; deep[i] = p.H - p.Below + k - 1; } break; }
                if (kind[i] != None) continue;
                for (int c = 0; c < 4; c++)
                {
                    int sx = c % 2 == 0 ? 1 : -1, sy = c < 2 ? 1 : -1, wide = sx > 0 ? p.Left : p.Right, high = sy > 0 ? p.Above : p.Below;
                    for (int ky = 1; ky <= high; ky++)
                        for (int kx = 1; kx <= wide; kx++)
                        {
                            if (kx + ky >= least || !at(x + sx * kx, y + sy * ky)) continue;
                            least = kx + ky;
                            kind[i] = CornerAt + c;
                            deep[i] = (sy > 0 ? p.Above - ky : p.H - p.Below + ky - 1) * p.W + (sx > 0 ? p.Left - kx : p.W - p.Right + kx - 1);
                        }
                }
            }
            // Along a wall, the tiles of a run go together: a run that the stroke reaches is laid out again as a whole.
            var cell = new int[n];
            var again = new bool[n];
            for (int i = 0; i < n; i++) cell[i] = -1;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x, k = kind[i];
                    if (k >= CornerAt) { cell[i] = deep[i]; again[i] = near[i]; continue; }
                    bool flat = k == WallAbove || k == WallBelow;
                    if (k == None || cell[i] >= 0) continue;
                    int step = flat ? 1 : w, len = 1;
                    while ((flat ? x + len < w : y + len < h) && kind[i + len * step] == k && deep[i + len * step] == deep[i]) len++;
                    var seq = Middle(p, flat, len);
                    bool any = Enumerable.Range(0, len).Any(q => near[i + q * step]);
                    for (int q = 0; q < len; q++)
                    {
                        int o = i + q * step;
                        cell[o] = flat ? deep[i] * p.W + seq[q] : seq[q] * p.W + deep[i];
                        again[o] = any;
                    }
                }
            for (int i = 0; i < n; i++)
            {
                if (floor[i]) continue;
                for (int l = 0; l < 2; l++)
                {
                    if (now[l] == null || p.Tiles[l] == null) continue;
                    if (cell[i] >= 0) { if (again[i]) now[l][i] = p.Tiles[l][cell[i]]; }
                    // Where no floor is near any more, an old wall goes back to what lies outside the room, and so does floor that was filled in.
                    else if (near[i] && p.Outside[l] >= 0 && (was[l][i] >= 0 && was[l][i] < Count && p.Member[l][was[l][i]] || places.Contains(i))) now[l][i] = p.Outside[l];
                }
            }
        }

        public string Describe(Piece p)
        {
            return p.Name + " " + p.W + "x" + p.H + (p.Frame ? ", walls " + p.Left + " left, " + p.Right + " right, " + p.Above + " above, " + p.Below + " below, floor " + p.Floor[Bottom].ToString("X3") + ", outside " + p.Outside[Bottom].ToString("X3") : "")
                + ", bottom " + (p.Tiles[Bottom] == null ? "none" : p.Tiles[Bottom][0].ToString("X3")) + ", top " + (p.Tiles[Top] == null ? "none" : p.Tiles[Top][0].ToString("X3"));
        }
    }
}
