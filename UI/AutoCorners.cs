using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace MinishMaker.UI
{
    /// <summary>
    /// Sets of tiles that are read from the tile pictures themselves. In such a set each corner of a tile is either the ground or what lies on it,
    /// dirt or shallow water for example, and the edge runs through the tile. With a tile for each way the four corners can be,
    /// any shape can be drawn: a spot, a narrow strip, a crossing, a patch with an island. The rooms of the game need not show a piece for it to be known.
    /// </summary>
    public partial class AutoTiles
    {
        /// <summary>The tiles of one thing on one ground, by which of their corners show the thing: 1 top left, 2 top right, 4 bottom left, 8 bottom right.</summary>
        internal class CornerSet
        {
            public int Fill, Ground;
            public readonly List<int>[] Tiles = Enumerable.Range(0, 16).Select(i => new List<int>()).ToArray();
            public readonly Dictionary<int, int> Code = new Dictionary<int, int>();
            public readonly Dictionary<int, byte[]> Sides = new Dictionary<int, byte[]>(); // tile, then what each pixel on its rim shows: top, bottom, left, right
            public double[] MeanFill, MeanGround;
            public double Apart;
            public bool FromRooms; // read from how the rooms lay it, not from the pictures
            public double Misfit; // how badly its pieces meet each other at best, in pixels of a rim, on average
            /// <summary>How many of the fourteen mixed pieces there are.</summary>
            public int Pieces { get { return Enumerable.Range(1, 14).Count(c => Tiles[c].Count > 0); } }
            public bool Has(int code) { return Tiles[code].Count > 0; }
            /// <summary>The edges and the outer corners, without which nothing can be drawn.</summary>
            public bool Basic { get { return new[] { 1, 2, 4, 8, 3, 12, 5, 10 }.All(Has); } }
        }

        internal class Corners
        {
            public readonly List<CornerSet> Sets = new List<CornerSet>(); // the first one is on the plain ground
        }

        const int IsGround = 0, IsFill = 1, Between = 2, Foreign = 3;
        readonly int[] blocks = new int[Count];
        readonly sbyte[] even = new sbyte[Count]; // 1 for a tile that is one even surface, -1 for one that is not, 0 while nobody asked
        readonly Dictionary<int, Family> cornerFamilies = new Dictionary<int, Family>(); // by fill; null where a tile has no set

        static double[] MeanOf(int[] look)
        {
            double r = 0, g = 0, b = 0;
            foreach (int c in look) { r += c >> 16 & 255; g += c >> 8 & 255; b += c & 255; }
            return new[] { r / look.Length, g / look.Length, b / look.Length };
        }

        static double Apart2(int c, double[] m)
        {
            double r = (c >> 16 & 255) - m[0], g = (c >> 8 & 255) - m[1], b = (c & 255) - m[2];
            return Math.Sqrt(r * r + g * g + b * b);
        }

        /// <summary>What a pixel shows: the ground, the fill, something between them such as a fringe, or something else altogether.</summary>
        static int Shows(int color, CornerSet s)
        {
            if ((color >> 24 & 255) == 0) return Foreign;
            double f = Apart2(color, s.MeanFill), g = Apart2(color, s.MeanGround);
            if (f < g * .6) return IsFill;
            if (g < f * .6) return IsGround;
            return Math.Min(f, g) > Math.Max(s.Apart * .9, 70) ? Foreign : Between;
        }

        /// <summary>True for a tile that is one even surface, so that it can be the middle of a set.</summary>
        bool Even(int tile)
        {
            if (even[tile] != 0) return even[tile] > 0;
            var look = looks[tile];
            bool yes = !look.Any(c => (c >> 24 & 255) == 0);
            if (yes) { var mean = MeanOf(look); yes = look.Count(c => Apart2(c, mean) > 60) <= 16; }
            even[tile] = (sbyte)(yes ? 1 : -1);
            return yes;
        }

        /// <summary>Reads the set of a fill on a ground from the pictures, or returns null if the tiles don't make one.</summary>
        CornerSet FindCorners(int fill, int ground)
        {
            var s = new CornerSet { Fill = fill, Ground = ground, MeanFill = MeanOf(looks[fill]), MeanGround = MeanOf(looks[ground]) };
            s.Apart = Apart2((int)s.MeanFill[0] << 16 | (int)s.MeanFill[1] << 8 | (int)s.MeanFill[2], s.MeanGround);
            if (s.Apart < 30) return null; // too much alike to tell apart
            var shows = new byte[256];
            // The three by three pixels in each corner of a tile say what that corner is.
            var corner = new int[4][];
            for (int k = 0; k < 4; k++) corner[k] = Enumerable.Range(0, 9).Select(i => ((k / 2 == 0 ? 0 : 13) + i / 3) * 16 + (k % 2 == 0 ? 0 : 13) + i % 3).ToArray();
            for (int t = 0; t < Count; t++)
            {
                if (pink[t] || sorts[t] == Other && acts[t] == 0 && blocks[t] == 0 && t != fill && t != ground) continue;
                bool likeFill = acts[t] == acts[fill] && blocks[t] == blocks[fill], likeGround = acts[t] == acts[ground] && blocks[t] == blocks[ground];
                if (!likeFill && !likeGround) continue;
                var look = looks[t];
                int code = 0, fills = 0, grounds = 0, foreign = 0;
                bool clear = true;
                for (int k = 0; k < 4 && clear; k++)
                {
                    int f = 0, g = 0;
                    foreach (int i in corner[k]) { int what = Shows(look[i], s); if (what == IsFill) f++; else if (what == IsGround) g++; }
                    if (f >= 3 && f > g) code |= 1 << k;
                    else if (!(g >= 3 && g > f)) clear = false;
                }
                if (!clear) continue;
                for (int i = 0; i < 256; i++)
                {
                    shows[i] = (byte)Shows(look[i], s);
                    if (shows[i] == IsFill) fills++; else if (shows[i] == IsGround) grounds++; else if (shows[i] == Foreign) foreign++;
                }
                if (foreign > 96) continue; // a stump, a sign, a rock. The dark line along an edge is not one of them
                if (code == 15 ? grounds > 8 || !likeFill : code == 0 ? fills > 8 || !likeGround : fills < 3 || grounds < 3) continue;
                // A side between two corners that are alike shows the same as they do: sand or a bank there belongs to another set.
                bool whole = true;
                for (int side = 0; side < 4 && whole; side++)
                {
                    int a = side == 0 ? 0 : side == 1 ? 2 : side == 2 ? 0 : 1, b = side == 0 ? 1 : side == 1 ? 3 : side == 2 ? 2 : 3;
                    if ((code >> a & 1) != (code >> b & 1)) continue;
                    int want = (code >> a & 1) != 0 ? IsFill : IsGround, same = 0, other = 0;
                    for (int i = 0; i < 16; i++)
                    {
                        int what = shows[side == 0 ? i : side == 1 ? 240 + i : side == 2 ? i * 16 : i * 16 + 15];
                        if (what == want) same++; else if (what <= IsFill) other++;
                    }
                    if (same < 8 || other > 4) whole = false;
                }
                if (!whole) continue;
                s.Tiles[code].Add(t);
                s.Code[t] = code;
                var sides = new byte[64];
                for (int i = 0; i < 16; i++) { sides[i] = shows[i]; sides[16 + i] = shows[240 + i]; sides[32 + i] = shows[i * 16]; sides[48 + i] = shows[i * 16 + 15]; }
                s.Sides[t] = sides;
            }
            if (!s.Code.ContainsKey(fill)) return null;
            var drop = new List<int>();
            // A set lies together in the list of tiles. Pieces far from the rest are look-alikes from elsewhere: a stump on dirt, a beach.
            var mixed = s.Code.Where(c => c.Value != 0 && c.Value != 15 && !drop.Contains(c.Key)).Select(c => c.Key).OrderBy(t => t).ToList();
            var groups = new List<List<int>>();
            foreach (int t in mixed)
            {
                if (groups.Count == 0 || t - groups[groups.Count - 1].Last() > 0x40) groups.Add(new List<int>());
                groups[groups.Count - 1].Add(t);
            }
            if (groups.Count > 0)
            {
                var main = groups.OrderByDescending(g => g.Select(t => s.Code[t]).Distinct().Count()).ThenByDescending(g => g.Count).First();
                drop.AddRange(mixed.Where(t => !main.Contains(t)));
                drop.AddRange(s.Tiles[15].Where(t => t != fill && (t < Math.Min(main[0], fill) - 0x40 || t > Math.Max(main.Last(), fill) + 0x40)));
            }
            foreach (int t in drop)
            {
                s.Tiles[s.Code[t]].Remove(t);
                s.Code.Remove(t);
                s.Sides.Remove(t);
            }
            return s;
        }

        /// <summary>
        /// Reads a set with each of its middles in turn and puts the readings together. The middles differ a little, pebbles in one and none in the other,
        /// and a piece that one reading is not sure of is clear in the next.
        /// </summary>
        CornerSet ReadCorners(int fill, int ground)
        {
            var s = FindCorners(fill, ground);
            if (s == null) return null;
            foreach (int other in s.Tiles[15].Where(t => t != fill).Take(6).ToList())
            {
                var more = FindCorners(other, ground);
                if (more == null) continue;
                // What another middle reads as an edge is no middle: an inner corner that is nearly all path, for one.
                int mine;
                if (more.Code.TryGetValue(fill, out mine) && mine != 15) return null;
                foreach (var c in more.Code)
                {
                    if (s.Code.ContainsKey(c.Key)) continue;
                    s.Code[c.Key] = c.Value;
                    s.Tiles[c.Value].Add(c.Key);
                    s.Sides[c.Key] = more.Sides[c.Key];
                }
            }
            // Pieces of one set meet without a seam. How far this one is from that says whether it is a set at all.
            double sum = 0;
            int pairs = 0;
            for (int a = 0; a < 16; a++)
                for (int b = 0; b < 16; b++)
                {
                    if (!s.Has(a) || !s.Has(b) || (a == 0 || a == 15) && (b == 0 || b == 15)) continue;
                    for (int way = 0; way < 2; way++)
                    {
                        // way 0: a is left of b. way 1: a is above b.
                        bool meet = way == 0 ? (a >> 1 & 1) == (b & 1) && (a >> 3 & 1) == (b >> 2 & 1) : (a >> 2 & 1) == (b & 1) && (a >> 3 & 1) == (b >> 1 & 1);
                        if (!meet) continue;
                        double least = double.MaxValue;
                        foreach (int x in s.Tiles[a].Take(8))
                            foreach (int y in s.Tiles[b].Take(8))
                                least = Math.Min(least, way == 0 ? Clash(s.Sides[x], 3, s.Sides[y], 2) : Clash(s.Sides[x], 1, s.Sides[y], 0));
                        sum += least;
                        pairs++;
                    }
                }
            s.Misfit = pairs == 0 ? 99 : sum / pairs;
            return s;
        }

        /// <summary>
        /// Reads a set from how the rooms of the game lay it, for sets whose pictures don't say it clearly: the town's paths have bricks strewn over
        /// every edge. Where four tiles meet, they show the same thing. So the plain ground and the middles say what the corners of their neighbours
        /// are, those say it of theirs, and a tile that the rooms always lay the same way is a piece of the set.
        /// </summary>
        CornerSet RoomCorners(int fill, int ground)
        {
            var s = FindCorners(fill, ground);
            if (s == null) return null;
            var code = new Dictionary<int, int>();
            foreach (int t in s.Tiles[0]) code[t] = 0;
            foreach (int t in s.Tiles[15]) code[t] = 15;
            var may = new bool[Count];
            for (int t = 0; t < Count; t++)
                may[t] = !pink[t] && !code.ContainsKey(t) && Math.Abs(t - fill) <= 0x60 && sorts[t] != Cliff && sorts[t] != Solid
                    && (acts[t] == acts[fill] && blocks[t] == blocks[fill] || acts[t] == acts[ground] && blocks[t] == blocks[ground]);
            // The tiles around a point, and which of their corners lies on it.
            int[] dx = { -1, 0, -1, 0 }, dy = { -1, -1, 0, 0 }, bit = { 8, 4, 2, 1 };
            Func<Sample, int, int, int, int> at = (m, x, y, k) =>
            {
                int tx = x + dx[k], ty = y + dy[k];
                return tx < 0 || ty < 0 || tx >= m.W || ty >= m.H ? -1 : m.Tiles[ty * m.W + tx];
            };
            for (int round = 0; round < 6; round++)
            {
                var votes = new Dictionary<int, int[]>();
                foreach (var m in samples)
                    for (int y = 0; y <= m.H; y++)
                        for (int x = 0; x <= m.W; x++)
                        {
                            int yes = 0, no = 0, open = 0;
                            for (int k = 0; k < 4; k++)
                            {
                                int t = at(m, x, y, k), c;
                                if (t < 0) continue;
                                if (code.TryGetValue(t, out c)) { if ((c & bit[k]) != 0) yes++; else no++; }
                                else if (may[t]) open++;
                            }
                            if (open == 0 || yes + no == 0 || yes > 0 && no > 0) continue;
                            for (int k = 0; k < 4; k++)
                            {
                                int t = at(m, x, y, k);
                                if (t < 0 || !may[t] || code.ContainsKey(t)) continue;
                                int[] v;
                                if (!votes.TryGetValue(t, out v)) votes[t] = v = new int[8];
                                v[k * 2 + (yes > 0 ? 1 : 0)]++;
                            }
                        }
                bool any = false;
                foreach (var v in votes)
                {
                    int c = 0;
                    bool sure = true;
                    for (int k = 0; k < 4 && sure; k++)
                    {
                        int n = v.Value[k * 2], y = v.Value[k * 2 + 1];
                        if (n + y < 2 || Math.Max(n, y) < (n + y) * .85) sure = false;
                        else if (y > n) c |= bit[k];
                    }
                    if (!sure) continue;
                    code[v.Key] = c;
                    any = true;
                }
                if (!any) break;
            }
            // How well the rooms agree with that, over all the points where a piece of the set lies.
            int good = 0, bad = 0;
            foreach (var m in samples)
                for (int y = 0; y <= m.H; y++)
                    for (int x = 0; x <= m.W; x++)
                    {
                        int yes = 0, no = 0;
                        bool piece = false;
                        for (int k = 0; k < 4; k++)
                        {
                            int t = at(m, x, y, k), c;
                            if (t < 0 || !code.TryGetValue(t, out c)) continue;
                            if ((c & bit[k]) != 0) yes++; else no++;
                            if (c != 0 && c != 15) piece = true;
                        }
                        if (!piece || yes + no < 2) continue;
                        if (yes > 0 && no > 0) bad++; else good++;
                    }
            if (good < 40 || bad > good * .08) return null;
            // The mixed pieces are what the rooms say, not what the pictures seemed to show.
            foreach (int t in s.Code.Where(c => c.Value != 0 && c.Value != 15).Select(c => c.Key).ToList())
            {
                s.Tiles[s.Code[t]].Remove(t);
                s.Code.Remove(t);
                s.Sides.Remove(t);
            }
            var shows = new byte[256];
            foreach (var c in code)
            {
                if (c.Value == 0 || c.Value == 15 || !may[c.Key]) continue;
                var look = looks[c.Key];
                int foreign = 0;
                for (int i = 0; i < 256; i++) { shows[i] = (byte)Shows(look[i], s); if (shows[i] == Foreign) foreign++; }
                if (foreign > 96) continue;
                s.Tiles[c.Value].Add(c.Key);
                s.Code[c.Key] = c.Value;
                var sides = new byte[64];
                for (int i = 0; i < 16; i++) { sides[i] = shows[i]; sides[16 + i] = shows[240 + i]; sides[32 + i] = shows[i * 16]; sides[48 + i] = shows[i * 16 + 15]; }
                s.Sides[c.Key] = sides;
            }
            s.Misfit = 0;
            s.FromRooms = true;
            return s;
        }

        /// <summary>The family of a tile that belongs to a set of corners, or null. Any piece of the set finds it, also an edge.</summary>
        Family CornerFamily(int tile)
        {
            foreach (var known in cornerFamilies.Values)
                if (known != null && (known.Member[tile] || known.Ring[tile])) return known;
            // Deep water keeps the banks that the rooms taught.
            if (tile == plain || sorts[tile] == Cliff || sorts[tile] == Solid || sorts[tile] == Wet && acts[tile] == 16) return null;
            if (Even(tile)) { var f = CornerFamilyOf(tile); if (f != null) return f; }
            // An edge was picked: the middle of its set is an even tile nearby in the list.
            foreach (int fill in Enumerable.Range(0, Count).Where(t => Math.Abs(t - tile) <= 0x90 && t != tile).OrderBy(t => Math.Abs(t - tile)))
            {
                if (pink[fill] || fill == plain || sorts[fill] == Cliff || sorts[fill] == Solid || sorts[fill] == Other && acts[fill] == 0 || !Even(fill)) continue;
                var f = CornerFamilyOf(fill);
                if (f != null && (f.Member[tile] || f.Ring[tile])) return f;
            }
            return null;
        }

        Family CornerFamilyOf(int fill)
        {
            Family f;
            if (cornerFamilies.TryGetValue(fill, out f)) return f;
            cornerFamilies[fill] = null;
            var first = ReadCorners(fill, plain);
            if (first == null || !first.Basic || first.Pieces < 10 || first.Misfit > .7)
            {
                // Pieces that don't meet are no set by their pictures. A path or shallow water that the rooms lay as one still is.
                first = sorts[fill] == Ground || acts[fill] == 15 ? RoomCorners(fill, plain) : null;
                if (first == null || !first.Basic || first.Pieces < 10) return null; // the old way draws those
            }
            // A set whose middle is one of another set's middles is the same thing.
            foreach (var known in cornerFamilies.Values)
                if (known != null && known.Member[fill]) return cornerFamilies[fill] = known;
            string name;
            f = new Family { Fill = fill, Soft = true, Member = new bool[Count], Ring = new bool[Count], Lessons = new List<AutoLesson>(), Corners = new Corners() };
            f.Name = Marked.TryGetValue(acts[fill], out name) ? name : sorts[fill] == Ground ? "Path" : "Floor";
            f.Corners.Sets.Add(first);
            // The same thing can lie on other grounds too, such as shallow water in deep water.
            foreach (int ground in OtherGrounds(fill))
            {
                var more = ReadCorners(fill, ground);
                if (more != null && more.Basic && more.Misfit <= .7 && more.Tiles[15].Count <= first.Tiles[15].Count * 2 + 4) f.Corners.Sets.Add(more);
            }
            foreach (var s in f.Corners.Sets)
            {
                foreach (int t in s.Tiles[15]) f.Member[t] = true;
                for (int c = 1; c < 15; c++) foreach (int t in s.Tiles[c]) if (!f.Member[t]) f.Ring[t] = true;
            }
            // To begin with, the middle is the one that the rooms of the game use most.
            var most = Uses(t => f.Member[t]).OrderByDescending(u => u.Value).ThenBy(u => u.Key).FirstOrDefault();
            if (most.Value > 0 && first.Tiles[15].Contains(most.Key)) f.Fill = most.Key;
            made.Add(f);
            foreach (int t in first.Tiles[15]) if (!cornerFamilies.ContainsKey(t) || cornerFamilies[t] == null) cornerFamilies[t] = f;
            return cornerFamilies[fill] = f;
        }

        /// <summary>Grounds other than the plain one that a set may lie on: the commonest deep water, for one.</summary>
        IEnumerable<int> OtherGrounds(int fill)
        {
            var wet = Uses(t => sorts[t] == Wet && acts[t] == 16 && t != fill && Even(t));
            if (wet.Count > 0 && acts[fill] != 16) yield return wet.OrderByDescending(u => u.Value).ThenBy(u => u.Key).First().Key;
            // And deep water lies in shallow water, with its own pieces for that.
            if (acts[fill] != 16) yield break;
            var shallow = Uses(t => acts[t] == 15 && sorts[t] != Cliff && sorts[t] != Solid);
            if (shallow.Count > 0) yield return shallow.OrderByDescending(u => u.Value).ThenBy(u => u.Key).First().Key;
        }

        /// <summary>Which set a tile of the room belongs to and which of its corners are filled there. -1 for a tile that is no part of this.</summary>
        static int CornerCode(Family f, int tile, out CornerSet set)
        {
            set = null;
            foreach (var s in f.Corners.Sets)
            {
                int code;
                if (s.Code.TryGetValue(tile, out code)) { set = s; return code; }
            }
            return -1;
        }

        /// <summary>The middle of such a set is drawn with the tile that was picked, if that is one of its middles: water with or without pebbles, for one.</summary>
        public void Pick(Family f, int tile)
        {
            if (f != null && f.Corners != null && tile >= 0 && tile < Count && f.Member[tile]) f.Fill = tile;
        }

        /// <summary>True for a tile that this may lie on as it is: the ground of one of its sets, or the bank of such a ground. Deep water under shallow water, for one.</summary>
        public bool LiesOn(Family f, int tile)
        {
            if (f == null || tile < 0 || tile >= Count) return false;
            // Or the other way round: what is there has pieces for lying on this, so this is drawn by taking that away.
            var there = f.Member[tile] ? null : Of(tile);
            if (there != null && there != f && there.Corners != null && there.Member[tile] && there.Corners.Sets.Any(s => f.Member[s.Ground])) return true;
            if (f.Corners == null) return false;
            CornerSet set;
            if (CornerCode(f, tile, out set) >= 0) return true;
            var under = Of(tile);
            return under != null && under != f && f.Corners.Sets.Any(s => under.Member[s.Ground]);
        }

        /// <summary>True if drawing with this goes by the corners of the tiles, so that a single corner can be drawn.</summary>
        public static bool ByCorners(Family f) { return f != null && f.Corners != null; }

        /// <summary>
        /// Draws with a set of corners. A place that is drawn on is filled whole, and the edge goes into the tiles around it.
        /// corners are single corners to fill, counted in a grid that is one wider and one taller than the room: a row of them makes a narrow strip.
        /// </summary>
        int[] DrawCorners(Family f, int[] tiles, int w, ICollection<int> places, bool remove, ICollection<int> corners, bool everywhere = false, CornerSet onto = null, bool again = false)
        {
            int h = tiles.Length / w, vw = w + 1;
            var result = (int[])tiles.Clone();
            var sets = new CornerSet[tiles.Length];
            var codes = new int[tiles.Length];
            for (int i = 0; i < tiles.Length; i++) codes[i] = tiles[i] >= 0 && tiles[i] < Count ? CornerCode(f, tiles[i], out sets[i]) : -1;
            // The corners of the tiles, as the tiles that are there show them.
            var votes = new int[vw * (h + 1)];
            for (int i = 0; i < tiles.Length; i++)
            {
                if (codes[i] < 0) continue;
                int x = i % w, y = i / w;
                for (int k = 0; k < 4; k++) votes[(y + k / 2) * vw + x + k % 2] += (codes[i] >> k & 1) != 0 ? 1 : -1;
            }
            var filled = votes.Select(v => v > 0).ToArray();
            // Ties count as filled where a filled tile says so.
            for (int i = 0; i < tiles.Length; i++)
                if (codes[i] == 15) for (int k = 0; k < 4; k++) { int v = (i / w + k / 2) * vw + i % w + k % 2; if (votes[v] == 0) filled[v] = true; }
            var touched = places as HashSet<int> ?? new HashSet<int>(places);
            foreach (int i in touched)
                for (int k = 0; k < 4; k++) filled[(i / w + k / 2) * vw + i % w + k % 2] = !remove;
            var near = new HashSet<int>();
            foreach (int i in touched)
                for (int y = Math.Max(0, i / w - 2); y <= Math.Min(h - 1, i / w + 2); y++)
                    for (int x = Math.Max(0, i % w - 2); x <= Math.Min(w - 1, i % w + 2); x++) near.Add(y * w + x);
            // Reanalyze looks at the whole room: a piece that does not show what the corners around it say is put right.
            if (everywhere) for (int i = 0; i < tiles.Length; i++) near.Add(i);
            if (corners != null)
                foreach (int v in corners)
                {
                    if (v < 0 || v >= filled.Length) continue;
                    filled[v] = !remove;
                    for (int y = Math.Max(0, v / vw - 3); y <= Math.Min(h - 1, v / vw + 2); y++)
                        for (int x = Math.Max(0, v % vw - 3); x <= Math.Min(w - 1, v % vw + 2); x++) near.Add(y * w + x);
                }
            Func<int, int> codeAt = i => (filled[i / w * vw + i % w] ? 1 : 0) | (filled[i / w * vw + i % w + 1] ? 2 : 0) | (filled[(i / w + 1) * vw + i % w] ? 4 : 0) | (filled[(i / w + 1) * vw + i % w + 1] ? 8 : 0);
            // The ground that a place lies on: its own, or that of the tiles around it.
            Func<int, CornerSet> groundAt = i =>
            {
                if (onto != null) return onto; // what is taken away leaves this ground, whatever lies around
                if (sets[i] != null && codes[i] != 15) return sets[i];
                var found = new Dictionary<CornerSet, int>();
                for (int y = Math.Max(0, i / w - 2); y <= Math.Min(h - 1, i / w + 2); y++)
                    for (int x = Math.Max(0, i % w - 2); x <= Math.Min(w - 1, i % w + 2); x++)
                    {
                        int o = y * w + x;
                        if (sets[o] != null && codes[o] != 15) Add(found, sets[o], Math.Abs(x - i % w) + Math.Abs(y - i / w) <= 1 ? 3 : 1);
                    }
                return found.Count == 0 ? f.Corners.Sets[0] : found.OrderByDescending(n => n.Value).First().Key;
            };
            // A piece that the set does not have, two corners across from each other for one, is filled in or taken away.
            for (int round = 0; round < 4; round++)
            {
                bool changed = false;
                foreach (int i in near)
                {
                    int c = codeAt(i);
                    if (c == 0 || c == 15 || codes[i] < 0 && !touched.Contains(i)) continue;
                    if (groundAt(i).Has(c)) continue;
                    for (int k = 0; k < 4; k++) filled[(i / w + k / 2) * vw + i % w + k % 2] = !remove;
                    changed = true;
                }
                if (!changed) break;
            }
            var open = new Dictionary<int, List<int>>();
            var which = new Dictionary<int, CornerSet>();
            foreach (int i in near)
            {
                bool mine = touched.Contains(i);
                if (codes[i] < 0 && !mine) continue; // trees, houses, cliffs and other grounds stay
                int c = codeAt(i);
                if (c == codes[i] && !(mine && codes[i] < 0) && !(again && c > 0 && c < 15)) continue; // "Redo it all" picks every piece of an edge again
                if (everywhere && c == 0) continue; // a lone tuft beside a path is an ornament, and stays
                var s = groundAt(i);
                if (c == 15) { result[i] = MiddleTile(f, i); continue; }
                if (c == 0) { result[i] = s == f.Corners.Sets[0] ? Around(f, tiles, w, h, i) : s.Ground; continue; }
                if (!s.Has(c)) continue;
                open[i] = s.Tiles[c];
                which[i] = s;
                result[i] = s.Tiles[c][0];
            }
            Settle(f, result, w, h, open, which);
            for (int i = 0; i < result.Length; i++) if (result[i] != tiles[i] && IsPink(result[i])) result[i] = tiles[i];
            return result;
        }

        /// <summary>How badly two tiles meet: the pixels on their shared rim where one shows the ground and the other the fill.</summary>
        static double Clash(byte[] a, int sideA, byte[] b, int sideB)
        {
            if (a == null || b == null) return 0;
            double clash = 0;
            for (int i = 0; i < 16; i++)
            {
                int x = a[sideA * 16 + i], y = b[sideB * 16 + i];
                if (x == IsFill && y == IsGround || x == IsGround && y == IsFill) clash += 1;
                else if (x != y && x <= IsFill && y == Between || y <= IsFill && x == Between) clash += .25;
            }
            return clash;
        }

        /// <summary>The rim of any tile, as a set sees it. A tile of no set is read by its colors.</summary>
        byte[] SidesOf(CornerSet s, int tile)
        {
            byte[] sides;
            if (tile < 0 || tile >= Count) return null;
            if (s.Sides.TryGetValue(tile, out sides)) return sides;
            var look = looks[tile];
            sides = new byte[64];
            for (int i = 0; i < 16; i++)
            {
                sides[i] = (byte)Shows(look[i], s); sides[16 + i] = (byte)Shows(look[240 + i], s);
                sides[32 + i] = (byte)Shows(look[i * 16], s); sides[48 + i] = (byte)Shows(look[i * 16 + 15], s);
            }
            return s.Sides[tile] = sides;
        }

        /// <summary>
        /// A piece can have several looks, a round corner of a patch or the end of a narrow strip for example.
        /// Each place takes the look that meets its neighbours best, a few times over, until nothing changes.
        /// </summary>
        void Settle(Family f, int[] tiles, int w, int h, Dictionary<int, List<int>> open, Dictionary<int, CornerSet> which)
        {
            var uses = new Dictionary<int, int>();
            foreach (var sample in samples) foreach (int t in sample.Tiles) if (t >= 0 && f.Ring[t]) Add(uses, t, 1);
            var order = open.Keys.OrderBy(i => i).ToList();
            // To begin with, each place has the look that the game's rooms use most.
            foreach (int i in order)
            {
                int most = -1, best = open[i][0];
                foreach (int t in open[i]) { int n; uses.TryGetValue(t, out n); if (n > most) { most = n; best = t; } }
                tiles[i] = best;
            }
            for (int round = 0; round < 6; round++)
            {
                bool changed = false;
                foreach (int i in order)
                {
                    if (open[i].Count < 2) continue;
                    var s = which[i];
                    int x = i % w, y = i / w, best = tiles[i];
                    double least = double.MaxValue;
                    foreach (int t in open[i])
                    {
                        var mine = SidesOf(s, t);
                        int n;
                        uses.TryGetValue(t, out n);
                        double cost = (t == tiles[i] ? 0 : .1) + 1.0 / (2 + n);
                        if (y > 0) cost += Clash(mine, 0, SidesOf(s, tiles[i - w]), 1);
                        if (y < h - 1) cost += Clash(mine, 1, SidesOf(s, tiles[i + w]), 0);
                        if (x > 0) cost += Clash(mine, 2, SidesOf(s, tiles[i - 1]), 3);
                        if (x < w - 1) cost += Clash(mine, 3, SidesOf(s, tiles[i + 1]), 2);
                        if (cost < least) { least = cost; best = t; }
                    }
                    if (best != tiles[i]) { tiles[i] = best; changed = true; }
                }
                if (!changed) break;
            }
        }

        /// <summary>Every whole set that the tile pictures of this kind of room hold, for a look at what an area has.</summary>
        public List<Family> AllCorners()
        {
            for (int t = 0; t < Count; t++)
                if (!pink[t] && t != plain && sorts[t] != Cliff && sorts[t] != Solid && !(sorts[t] == Wet && acts[t] == 16) && !(sorts[t] == Other && acts[t] == 0) && Even(t)) CornerFamilyOf(t);
            return cornerFamilies.Values.Where(f => f != null).Distinct().ToList();
        }

        /// <summary>For a look at one reading, whether or not it makes a family.</summary>
        public string DescribeSet(int fill, int ground)
        {
            var s = FindCorners(fill, ground);
            if (s == null) return fill.ToString("X3") + " on " + ground.ToString("X3") + ": nothing (even " + Even(fill) + ", sort " + sorts[fill] + " act " + acts[fill] + " block " + blocks[fill] + "; ground sort " + sorts[ground] + " act " + acts[ground] + " block " + blocks[ground] + ")";
            return fill.ToString("X3") + " on " + ground.ToString("X3") + ": " + s.Pieces + " pieces, basic " + s.Basic + ", " + string.Join(" ", Enumerable.Range(0, 16).Select(c => Convert.ToString(c, 2).PadLeft(4, '0') + "=" + string.Join(",", s.Tiles[c].Take(12).Select(t => t.ToString("X3")))));
        }

        /// <summary>For a look at what was found: each set with its pieces.</summary>
        public string DescribeCorners(int tile)
        {
            var f = Of(tile);
            if (f == null || f.Corners == null) return "no set of corners for " + tile.ToString("X3") + (f == null ? "" : ", it is drawn as " + f.Name + " in the way of the rooms");
            return f.Name + ", middle " + f.Fill.ToString("X3") + ": " + string.Join(" | ", f.Corners.Sets.Select(s => "on " + s.Ground.ToString("X3") + " " + s.Pieces + " pieces, misfit " + s.Misfit.ToString("0.00") + ", "
                + string.Join(" ", Enumerable.Range(1, 14).Select(c => Convert.ToString(c, 2).PadLeft(4, '0') + "=" + string.Join(",", s.Tiles[c].Select(t => t.ToString("X3"))))) + " middles " + string.Join(",", s.Tiles[15].Select(t => t.ToString("X3")))));
        }
    }
}
