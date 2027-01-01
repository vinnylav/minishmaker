using System;
using System.Collections.Generic;
using System.Linq;
using MinishMaker.Core;

namespace MinishMaker.UI
{
    /// <summary>
    /// The land brush of "Auto edges": what is drawn is the lay of the land, floor here and wall there, and the tiles follow.
    /// Nothing about the art is known beforehand. The rooms of the game are read as maps of kinds of land (walls, each floor, lava),
    /// and a place gets the tiles of a place of the game that has the same land around it. Places that lie together in the game
    /// are kept together where they fit, so that a boulder of nine tiles stays one boulder.
    /// Nothing extra is saved: the kinds are read back from the tiles of the room.
    /// </summary>
    public class AutoLand
    {
        public const int Floor = 0, Wall = 1, Liquid = 2;
        const int Count = 2048, Reach = 3, Side = 2 * Reach + 1, Cells = Side * Side, RayCap = 8, Keep = 24;
        const int None = -1, FloorsApart = 30, LastOpenArea = 0x0B;
        const int Open = 0, Solid = 1, Wet = 2, Special = 3, Nothing = 4; // what a tile is to Link, as far as the land goes

        public class Kind
        {
            public int Id, Class;
            public string Name;
            /// <summary>A tile that shows it: layer 1 is the top one.</summary>
            public int Layer, Tile;
            /// <summary>True if it comes from the tiles of another area that this room also has.</summary>
            public bool Added;
            internal int Act, Count;
            internal int[] Color;
            /// <summary>How often its tiles repeat, sideways and downwards: 6 for boulders that are 6 tiles wide. 1 if they don't.</summary>
            internal int StepX = 1, StepY = 1;
            internal bool OneLayer; // the repeat shows on the kind's own layer only
            internal int[][] Fill; // places of the game deep inside it, as a patch that can be laid side by side and row under row
            internal int Plain = -1; // a place of the game deep inside it that shows its plain tile
            internal readonly Dictionary<int, int> PhaseOf = new Dictionary<int, int>(); // where in the repeat each of its tiles lies
        }

        static readonly Dictionary<long, AutoLand> areas = new Dictionary<long, AutoLand>();
        static ROM of;

        public static AutoLand For(int area, Room room)
        {
            if (of != ROM.Instance) { areas.Clear(); of = ROM.Instance; }
            AutoLand land;
            long key = AutoTiles.Key(area, room);
            if (!areas.TryGetValue(key, out land)) areas[key] = land = new AutoLand(area, room);
            return land;
        }

        public static void Forget() { areas.Clear(); }

        readonly List<Kind> kinds = new List<Kind>();
        public IList<Kind> Kinds { get { return kinds; } }
        /// <summary>True if the rooms of the game show at least a wall and a floor to shape land with.</summary>
        public bool Works { get { return !Outdoors && kinds.Any(k => k.Class == Wall) && kinds.Any(k => k.Class == Floor); } }
        /// <summary>
        /// True for an area out of doors: the first areas of the game, from Minish Woods to Lake Hylia, and any other with trees or with
        /// clouds to walk on. What stops Link there is of many sorts, and no land
        /// to shape. High ground is drawn there with a cliff tile, and forests with a tree.
        /// </summary>
        public bool Outdoors { get; private set; }

        // Every place of the rooms of the game, in one list.
        int n;
        int[] sKind, sTop, sBottom, sRoom, sX, sY, sPhase;
        bool[] sUse, sOdd;
        byte[][] sWin;
        float[][] sRay;
        byte[][] sEnd;
        int[,] touch;
        // How thick the game's walls are between two kinds of land, downwards and sideways: what lies before, the wall, what lies after, and each thickness with how often it is seen. 0 is the room's edge.
        readonly Dictionary<int, Dictionary<int, int>>[] bands = { new Dictionary<int, Dictionary<int, int>>(), new Dictionary<int, Dictionary<int, int>>() };
        int[] sNear;
        readonly List<int> roomStart = new List<int>(), roomW = new List<int>(), roomH = new List<int>();
        readonly Dictionary<long, List<int>> exact = new Dictionary<long, List<int>>(), loose = new Dictionary<long, List<int>>();
        List<int>[] byKind;
        readonly int[][] kindOfTile = { new int[Count], new int[Count] };
        readonly HashSet<int>[] seenRight = { new HashSet<int>(), new HashSet<int>() }, seenDown = { new HashSet<int>(), new HashSet<int>() };
        readonly int[][][] looks = new int[2][][];
        readonly Dictionary<long, List<int>>[] nextTo = { new Dictionary<long, List<int>>(), new Dictionary<long, List<int>>(), new Dictionary<long, List<int>>(), new Dictionary<long, List<int>>() };
        readonly Dictionary<long, float> seams = new Dictionary<long, float>();
        readonly Dictionary<string, KeyValuePair<int[], float[]>> best = new Dictionary<string, KeyValuePair<int[], float[]>>();
        readonly MixedTiles mix;
        readonly bool hasTop;
        int plainBottom;
        float[,] unlike;
        static readonly float[] Weight = Enumerable.Range(0, Cells).Select(k =>
        {
            int dx = k % Side - Reach, dy = k / Side - Reach;
            return dx == 0 && dy == 0 ? 0f : 1f / (dx * dx + dy * dy);
        }).ToArray();

        // ---- reading the rooms of the game

        class Read
        {
            public int W, H;
            public int[] Top, Bottom;   // as they are numbered in the room that is drawn in, or -1 where the room has no such tile
            public int[] Class, Act;
            public int[][] Color;
            public bool Added;
            public int[] Kind;
            public bool[] TopTells, BottomTells; // whether the tile of that layer is what makes the place a wall, a floor or a liquid
        }

        static int ClassOf(Room room, int layer, int tile, out int act)
        {
            act = 0;
            byte[] type = null;
            if (tile < 0 || tile >= Count || layer == 1 && tile == 0) return Nothing;
            if (room.GetMetaTileData(ref type, tile, layer) == null || type == null || type.Length < 2) return Nothing;
            int block;
            Collision.Raw(type[0] | type[1] << 8, out block, out act);
            if (act >= 42 && act <= 45 || act >= 64 && act <= 79) return Solid; // cliffs and the rims of clouds
            if (act == 16 || act == 13 || act == 90) return Wet;
            if (act == 38 || act == 52 || act == 63 || act >= 80 && act <= 83 || act == 40 || act == 41) return Special;
            return block == 0 ? Open : Solid;
        }

        static int[] MeanColor(int[] top, int[] bottom)
        {
            long r = 0, g = 0, b = 0;
            int count = 0;
            for (int i = 0; i < 256; i++)
            {
                int c = top != null && (top[i] >> 24 & 255) != 0 ? top[i] : bottom != null ? bottom[i] : 0;
                if ((c >> 24 & 255) == 0) continue;
                r += c >> 16 & 255; g += c >> 8 & 255; b += c & 255;
                count++;
            }
            return count == 0 ? new[] { 0, 0, 0 } : new[] { (int)(r / count), (int)(g / count), (int)(b / count) };
        }

        static int Apart(int[] a, int[] b) { return Math.Abs(a[0] - b[0]) + Math.Abs(a[1] - b[1]) + Math.Abs(a[2] - b[2]); }

        AutoLand(int area, Room first)
        {
            mix = first.Mix;
            hasTop = first.Bg1Exists && !first.TopIsPicture;
            for (int l = 0; l < 2; l++) for (int t = 0; t < Count; t++) kindOfTile[l][t] = None;
            var reads = new List<Read>();
            try
            {
                if (!first.Bg2Exists || first.GroundIsPicture) return;
                Outdoors = area <= LastOpenArea || AutoTrees.All(area, first).Any(t => t.Any) || AutoTiles.For(area, first).Floats;
                if (Outdoors) return;
                looks[0] = hasTop ? AutoTiles.Looks(first, area, 1) : null;
                looks[1] = AutoTiles.Looks(first, area, 2);
                long mine = AutoTiles.Key(area, first);
                foreach (var room in MapManager.Instance.MapAreas.Where(a => a.Index == area).SelectMany(a => a.Rooms))
                {
                    try
                    {
                        if (!room.Loaded) room.LoadRoom(area);
                        if (!room.Bg2Exists || room.GroundIsPicture || AutoTiles.Key(area, room) != mine) continue;
                        int w, w2 = 0;
                        var down = room.OriginalGround(area, out w);
                        if (down == null || w <= 0 || down.Any(t => t >= Count)) continue;
                        var up = hasTop && room.Bg1Exists && !room.TopIsPicture ? room.OriginalTop(area, out w2) : null;
                        if (up != null && (w2 != w || up.Length != down.Length || up.Any(t => t >= Count))) up = null;
                        reads.Add(ReadRoom(first, looks, up, down, w, false, null));
                    }
                    catch (Exception) { }
                }
                int partner = mix == null ? -1 : MixedTiles.PartnerOf(area);
                if (partner >= 0)
                {
                    // Where the tiles of the other area went: by its layer and number there.
                    var to = new Dictionary<int, int>();
                    for (int l = 0; l < 2; l++)
                        for (int t = 1; t < Count; t++)
                        {
                            int o = mix.Origin[l][t];
                            if (o != 0 && o < 0x2000) to[o] = l << 12 | t;
                        }
                    Room plain = null;
                    int[][][] theirLooks = null;
                    foreach (var room in MapManager.Instance.MapAreas.Where(a => a.Index == partner).SelectMany(a => a.Rooms))
                    {
                        try
                        {
                            if (!room.Loaded) room.LoadRoom(partner);
                            if (!room.Bg2Exists || room.GroundIsPicture) continue;
                            if (plain == null)
                            {
                                plain = Room.Unmixed(partner, room.Index);
                                bool top = plain.Bg1Exists && !plain.TopIsPicture;
                                theirLooks = new[] { top ? AutoTiles.Looks(plain, partner, 1) : null, AutoTiles.Looks(plain, partner, 2) };
                            }
                            int w, w2 = 0;
                            var down = room.OriginalGround(partner, out w);
                            if (down == null || w <= 0 || down.Any(t => t >= Count)) continue;
                            var up = theirLooks[0] != null && room.Bg1Exists && !room.TopIsPicture ? room.OriginalTop(partner, out w2) : null;
                            if (up != null && (w2 != w || up.Length != down.Length || up.Any(t => t >= Count))) up = null;
                            reads.Add(ReadRoom(plain, theirLooks, up, down, w, true, to));
                        }
                        catch (Exception) { }
                    }
                }
                FindKinds(reads, area, partner);
                Gather(reads);
            }
            catch (Exception) { kinds.Clear(); n = 0; }
        }

        /// <summary>One room of the game: what each place is to Link, its color, and its tiles as this room numbers them.</summary>
        Read ReadRoom(Room types, int[][][] pictures, int[] up, int[] down, int w, bool added, Dictionary<int, int> to)
        {
            int count = down.Length, h = count / w;
            var r = new Read { W = w, H = h, Top = new int[count], Bottom = new int[count], Class = new int[count], Act = new int[count], Color = new int[count][], Added = added, TopTells = new bool[count], BottomTells = new bool[count] };
            var known = new Dictionary<int, int>();
            var acts = new Dictionary<int, int>();
            Func<int, int, int> classOf = (layer, tile) =>
            {
                int c, act;
                if (!known.TryGetValue(layer << 12 | tile, out c)) { known[layer << 12 | tile] = c = ClassOf(types, layer, tile, out act); acts[layer << 12 | tile] = act; }
                return c;
            };
            for (int i = 0; i < count; i++)
            {
                int t = up == null ? 0 : up[i], b = down[i];
                int ct = up == null ? Nothing : classOf(1, t), cb = classOf(2, b);
                int c = ct == Special || cb == Special ? Special : ct == Solid || cb == Solid ? Solid : ct == Wet || cb == Wet ? Wet : ct == Nothing && cb == Nothing ? Special : Open;
                r.Class[i] = c;
                bool topTells = ct == c, bottomTells = cb == c;
                r.Act[i] = c != Wet ? 0 : ct == Wet ? acts[1 << 12 | t] : acts[2 << 12 | b];
                r.Color[i] = MeanColor(up == null || t == 0 || pictures[0] == null ? null : pictures[0][t], pictures[1][b]);
                if (!added) { r.Top[i] = hasTop ? t : None; r.Bottom[i] = b; r.TopTells[i] = topTells; r.BottomTells[i] = bottomTells; continue; }
                // A tile of the other area is here under another number, or it is not here at all.
                r.Top[i] = r.Bottom[i] = None;
                foreach (int there in new[] { t == 0 || up == null ? 0 : t + 1 | 0x1000, b + 1 })
                {
                    int here;
                    if (there == 0 || !to.TryGetValue(there, out here)) continue;
                    bool tells = (there & 0x1000) != 0 ? topTells : bottomTells;
                    if (here >> 12 == 0) { if (hasTop && r.Top[i] == None) { r.Top[i] = here & 0xFFF; r.TopTells[i] = tells; } }
                    else if (r.Bottom[i] == None) { r.Bottom[i] = here & 0xFFF; r.BottomTells[i] = tells; }
                }
                if (r.Top[i] == None && r.Bottom[i] == None) r.Class[i] = Special;
            }
            return r;
        }

        static IEnumerable<int> Beside(int i, int w, int h)
        {
            if (i % w > 0) yield return i - 1;
            if (i % w < w - 1) yield return i + 1;
            if (i >= w) yield return i - w;
            if (i < w * h - w) yield return i + w;
        }

        /// <summary>Walls are the big solid masses. Each floor is told apart by its color, and each liquid by what it does.</summary>
        void FindKinds(List<Read> reads, int area, int partner)
        {
            var floors = new List<KeyValuePair<Read, List<int>>>();
            var walls = new List<KeyValuePair<Read, List<int>>>();
            var things = new List<KeyValuePair<Read, int>>();
            var colors = new List<int[]>();
            foreach (var r in reads)
            {
                int count = r.W * r.H;
                r.Kind = Enumerable.Repeat(None, count).ToArray();
                var seen = new bool[count];
                for (int start = 0; start < count; start++)
                {
                    if (seen[start] || r.Class[start] == Special) continue;
                    int c = r.Class[start], act = r.Act[start];
                    var part = new List<int> { start };
                    seen[start] = true;
                    bool border = false;
                    for (int k = 0; k < part.Count; k++)
                    {
                        int i = part[k];
                        border |= i % r.W == 0 || i % r.W == r.W - 1 || i < r.W || i >= count - r.W;
                        foreach (int o in Beside(i, r.W, r.H))
                            if (!seen[o] && r.Class[o] == c && r.Act[o] == act) { seen[o] = true; part.Add(o); }
                    }
                    if (c == Solid)
                    {
                        // A cart, a pot, a rock: a thing on the floor, and no land. Blocks in a long row are things too, and such a tile
                        // stays a thing where it leans on a wall.
                        bool one = !border && part.All(i => r.Bottom[i] == r.Bottom[part[0]] && (r.Top == null || r.Top[i] == r.Top[part[0]]));
                        if (one || !border && part.Count <= 2) foreach (int i in part) things.Add(new KeyValuePair<Read, int>(r, i));
                        if (one || !border && part.Count < 32) continue;
                        walls.Add(new KeyValuePair<Read, List<int>>(r, part));
                    }
                    else if (c == Wet)
                    {
                        var kind = KindFor(Liquid, r.Added, act, null);
                        foreach (int i in part) r.Kind[i] = kind.Id;
                        kind.Count += part.Count;
                    }
                    else
                    {
                        floors.Add(new KeyValuePair<Read, List<int>>(r, part));
                        var median = new int[3];
                        for (int ch = 0; ch < 3; ch++) { var sorted = part.Select(i => r.Color[i][ch]).OrderBy(v => v).ToList(); median[ch] = sorted[sorted.Count / 2]; }
                        colors.Add(median);
                    }
                }
            }
            // An area can hold caves of several makes, each with walls of its own, and copying a place of one into another shows.
            // Walls are of one make if their tiles lie side by side somewhere in the game, directly or by way of others.
            Func<Read, int, int> tells = (r, i) => r.TopTells[i] && r.Top[i] > 0 ? (r.Added ? 0x2000 : 0) | 0x1000 | r.Top[i] : r.BottomTells[i] && r.Bottom[i] != None ? (r.Added ? 0x2000 : 0) | r.Bottom[i] : None;
            var thing = new HashSet<int>(things.Select(v => tells(v.Key, v.Value)));
            // A block or a pot that leans on a wall: mostly floor around it, or mostly its own kind beside it and floor before it.
            var around = new Dictionary<int, int[]>(); // times seen, open sides, solid sides, sides with the same tile, times beside floor
            foreach (var wall in walls)
            {
                var r = wall.Key;
                foreach (int i in wall.Value)
                {
                    int t = tells(r, i);
                    if (t == None) continue;
                    int[] a;
                    if (!around.TryGetValue(t, out a)) around[t] = a = new int[5];
                    a[0]++;
                    bool floor = false;
                    foreach (int o in Beside(i, r.W, r.H))
                        if (r.Class[o] == Open) { a[1]++; floor = true; }
                        else if (r.Class[o] == Solid) { a[2]++; if (tells(r, o) == t) a[3]++; }
                    if (floor) a[4]++;
                }
            }
            foreach (var v in around)
                if (v.Value[1] * 2 > v.Value[0] * 5 || v.Value[3] * 2 > v.Value[2] && v.Value[4] * 10 >= v.Value[0] * 3) thing.Add(v.Key);
            thing.Remove(None);
            foreach (var wall in walls) wall.Value.RemoveAll(i => thing.Contains(tells(wall.Key, i)));
            var make = new Dictionary<int, int>();
            Func<int, int> root = null;
            root = t => { int up = make[t]; if (up == t) return t; return make[t] = root(up); };
            // Blocks and pots that lean on a wall lie beside its tiles only here and there, so a pair must show a few times.
            var pairs = new Dictionary<long, int>();
            foreach (var wall in walls)
            {
                var r = wall.Key;
                var inside = new HashSet<int>(wall.Value);
                foreach (int i in wall.Value)
                    foreach (int o in new[] { i % r.W < r.W - 1 ? i + 1 : -1, i + r.W })
                    {
                        if (o < 0 || !inside.Contains(o)) continue;
                        int t = tells(r, i), u = tells(r, o), was;
                        if (t == None || u == None || t == u) continue;
                        long pair = (long)Math.Min(t, u) << 20 | (long)Math.Max(t, u);
                        pairs.TryGetValue(pair, out was); pairs[pair] = was + 1;
                    }
            }
            foreach (var wall in walls)
            {
                var r = wall.Key;
                var inside = new HashSet<int>(wall.Value);
                foreach (int i in wall.Value)
                {
                    int t = tells(r, i);
                    if (t == None) continue;
                    if (!make.ContainsKey(t)) make[t] = t;
                    foreach (int o in new[] { i % r.W < r.W - 1 ? i + 1 : -1, i + r.W })
                    {
                        if (o < 0 || !inside.Contains(o)) continue;
                        int u = tells(r, o);
                        if (u == None) continue;
                        if (!make.ContainsKey(u)) make[u] = u;
                        int often;
                        if (t != u && (!pairs.TryGetValue((long)Math.Min(t, u) << 20 | (long)Math.Max(t, u), out often) || often < (reads.Count(v => !v.Added) >= 4 ? Often : 1))) continue; // a single room is one-off art
                        make[root(t)] = root(u);
                    }
                }
            }
            var size = new Dictionary<int, int>();
            foreach (var wall in walls)
                foreach (int i in wall.Value) { int t = tells(wall.Key, i), was; if (t == None) continue; size.TryGetValue(root(t), out was); size[root(t)] = was + 1; }
            var sorts = make.Keys.ToList().GroupBy(t => root(t)).ToDictionary(g => g.Key, g => g.Count());
            var makes = size.Where(v => v.Value >= 32 && sorts[v.Key] >= 4).OrderByDescending(v => v.Value).Take(12).Select(v => v.Key).ToList();
            foreach (var wall in walls)
                foreach (int i in wall.Value)
                {
                    int t = tells(wall.Key, i), m = t == None ? -1 : makes.IndexOf(root(t));
                    if (m < 0) continue; // a make of a few tiles is a thing
                    var kind = KindFor(Wall, wall.Key.Added, m, null);
                    wall.Key.Kind[i] = kind.Id;
                    kind.Count++;
                }
            // Floors of one color are one floor, wherever they lie.
            foreach (int f in Enumerable.Range(0, floors.Count).OrderByDescending(k => floors[k].Value.Count))
            {
                var kind = KindFor(Floor, floors[f].Key.Added, 0, colors[f]);
                foreach (int i in floors[f].Value) floors[f].Key.Kind[i] = kind.Id;
                kind.Count += floors[f].Value.Count;
            }
            // A floor of a few tiles is a detail of something else.
            var small = new HashSet<int>(kinds.Where(k => k.Class == Floor && k.Count < 12).Select(k => k.Id));
            if (small.Count > 0)
            {
                foreach (var r in reads) for (int i = 0; i < r.Kind.Length; i++) if (small.Contains(r.Kind[i])) r.Kind[i] = None;
                var kept = kinds.Where(k => !small.Contains(k.Id)).ToList();
                var renumber = new Dictionary<int, int>();
                for (int k = 0; k < kept.Count; k++) { renumber[kept[k].Id] = k; kept[k].Id = k; }
                foreach (var r in reads) for (int i = 0; i < r.Kind.Length; i++) if (r.Kind[i] != None) r.Kind[i] = renumber[r.Kind[i]];
                kinds.Clear();
                kinds.AddRange(kept);
            }
            string own = partner < 0 ? "" : AreaName(area) + " ", other = partner < 0 ? "" : AreaName(partner) + " ";
            foreach (var group in kinds.GroupBy(k => (k.Added ? 8 : 0) + k.Class))
            {
                int number = 0;
                foreach (var k in group.OrderByDescending(k => k.Count))
                {
                    string name = k.Class == Wall ? "walls" : k.Class == Floor ? "floor" : k.Act == 90 ? "lava" : k.Act == 16 ? "deep water" : "pit";
                    if (k.Class != Liquid && ++number > 1) name += " " + number;
                    name = (k.Added ? other : own) + name;
                    k.Name = char.ToUpper(name[0]) + name.Substring(1);
                }
            }
        }

        static string AreaName(int area) { return area == 0x10 ? "Mine" : area == 0x51 ? "Gleerok" : "Area " + area.ToString("X2"); }

        Kind KindFor(int cls, bool added, int act, int[] color)
        {
            var kind = kinds.FirstOrDefault(k => k.Class == cls && k.Added == added && k.Act == act && (color == null || Apart(k.Color, color) < FloorsApart));
            if (kind != null) return kind;
            kind = new Kind { Id = kinds.Count, Class = cls, Added = added, Act = act, Color = color };
            kinds.Add(kind);
            return kind;
        }

        /// <summary>Puts all rooms in one list, and notes for each place what lies around it.</summary>
        void Gather(List<Read> reads)
        {
            n = reads.Sum(r => r.W * r.H);
            sKind = new int[n]; sTop = new int[n]; sBottom = new int[n]; sRoom = new int[n]; sX = new int[n]; sY = new int[n];
            sUse = new bool[n]; sOdd = new bool[n]; sWin = new byte[n][]; sRay = new float[n][]; sEnd = new byte[n][]; sPhase = new int[n]; sNear = new int[n];
            byKind = kinds.Select(k => new List<int>()).ToArray();
            // The commonest floor tile of the room's own: it goes under a tile that has nothing under it.
            var grounds = new Dictionary<int, int>();
            foreach (var r in reads.Where(r => !r.Added))
                for (int i = 0; i < r.Kind.Length; i++)
                    if (r.Kind[i] != None && kinds[r.Kind[i]].Class == Floor) { int was; grounds.TryGetValue(r.Bottom[i], out was); grounds[r.Bottom[i]] = was + 1; }
            plainBottom = grounds.Count == 0 ? 0 : grounds.OrderByDescending(g => g.Value).First().Key;
            unlike = new float[kinds.Count + 1, kinds.Count + 1];
            for (int a = 0; a < kinds.Count; a++)
                for (int b = 0; b < kinds.Count; b++)
                    unlike[a + 1, b + 1] = a == b ? 0 : kinds[a].Class == kinds[b].Class ? .35f : 1;
            touch = new int[kinds.Count, kinds.Count];
            foreach (var r in reads) Lie(r);
            var votes = new[] { new Dictionary<long, int>(), new Dictionary<long, int>() };
            int at = 0;
            for (int ri = 0; ri < reads.Count; ri++)
            {
                var r = reads[ri];
                int count = r.W * r.H;
                roomStart.Add(at); roomW.Add(r.W); roomH.Add(r.H);
                var shown = Seen(r.Kind, r.W, r.H);
                for (int i = 0; i < count; i++)
                {
                    int s = at + i;
                    sKind[s] = r.Kind[i]; sRoom[s] = ri; sX[s] = i % r.W; sY[s] = i / r.W;
                    Whole(r.Top[i], r.Bottom[i], out sTop[s], out sBottom[s]);
                    sUse[s] = r.Kind[i] != None;
                    if (r.Class[i] == Special && r.Top[i] == None && r.Bottom[i] == None) { sTop[s] = sBottom[s] = None; continue; }
                    if (!sUse[s]) continue;
                    sWin[s] = Window(shown, r.W, r.H, i);
                    for (int dy = -1; dy <= 1; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int a = i % r.W + dx, b = i / r.W + dy;
                            if (a >= 0 && b >= 0 && a < r.W && b < r.H && r.Kind[b * r.W + a] == None) sOdd[s] = true;
                        }
                    sRay[s] = Rays(shown, r.W, r.H, i, out sEnd[s]);
                    sNear[s] = Nearest(shown, r.W, r.H, i);
                    byKind[sKind[s]].Add(s);
                    Put(exact, Ring(sWin[s], false), s);
                    Put(loose, Ring(sWin[s], true), s);
                    if (hasTop && r.Top[i] > 0 && r.TopTells[i]) Vote(votes[0], r.Top[i], sKind[s]);
                    if (r.Bottom[i] != None && r.BottomTells[i]) Vote(votes[1], r.Bottom[i], sKind[s]);
                }
                // Which tiles the game puts side by side.
                for (int i = 0; i < count; i++)
                {
                    int s = at + i;
                    if (sBottom[s] == None) continue;
                    if (sUse[s])
                        for (int d = 0; d < 4; d++)
                        {
                            int a = i % r.W + StepX[d], b = i / r.W + StepY[d], o = at + b * r.W + a;
                            if (a < 0 || b < 0 || a >= r.W || b >= r.H || sBottom[o] == None) continue;
                            List<int> list;
                            long key = (long)sTop[o] << 16 | (uint)sBottom[o];
                            if (!nextTo[d].TryGetValue(key, out list)) nextTo[d][key] = list = new List<int>();
                            if (list.Count < 12 && !list.Any(q => sTop[q] == sTop[s] && sBottom[q] == sBottom[s] && sKind[q] == sKind[s])) list.Add(s);
                        }
                    if (i % r.W < r.W - 1 && sBottom[s + 1] != None) { seenRight[1].Add(sBottom[s] << 12 | sBottom[s + 1]); if (hasTop) seenRight[0].Add(sTop[s] << 12 | sTop[s + 1]); }
                    if (i + r.W < count && sBottom[s + r.W] != None) { seenDown[1].Add(sBottom[s] << 12 | sBottom[s + r.W]); if (hasTop) seenDown[0].Add(sTop[s] << 12 | sTop[s + r.W]); }
                }
                at += count;
            }
            for (int l = 0; l < 2; l++)
                foreach (var group in votes[l].GroupBy(v => (int)(v.Key >> 16)))
                    kindOfTile[l][group.Key] = (int)(group.OrderByDescending(v => v.Value).First().Key & 0xFFFF);
            // Each kind is shown by its commonest tile that lies deep inside it.
            foreach (var kind in kinds)
            {
                var deep = byKind[kind.Id].Where(s => sWin[s].All(b => b == kind.Id + 1)).ToList();
                if (deep.Count == 0) deep = byKind[kind.Id];
                bool top = hasTop && deep.Count(s => sTop[s] > 0 && !Unseen(0, sTop[s]) && kindOfTile[0][sTop[s]] == kind.Id) * 2 > deep.Count;
                kind.Layer = top ? 1 : 2;
                var shown = top ? deep.Where(s => sTop[s] > 0 && !Unseen(0, sTop[s])).ToList() : deep;
                kind.Tile = shown.GroupBy(s => top ? sTop[s] : sBottom[s]).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).First().Key;
                kind.Plain = shown.First(s => (top ? sTop[s] : sBottom[s]) == kind.Tile);
            }
            FindRepeats();
            FindFills();
        }

        int Shown(Kind kind, int s) { return kind.Layer == 1 ? sTop[s] : sBottom[s]; }

        /// <summary>What tells a place's spot in the repeat of its kind: both of its tiles as one number, or the tile of the kind's own layer.</summary>
        static int Told(Kind kind, int top, int bottom) { return kind.OneLayer ? (kind.Layer == 1 ? top : bottom) : Math.Max(0, top) << 12 | Math.Max(0, bottom); }
        int Told(Kind kind, int s) { return Told(kind, sTop[s], sBottom[s]); }

        /// <summary>
        /// Boulders and carvings repeat every few tiles, and their edges repeat with them. A kind's step is the smallest shift that shows
        /// the same tiles again. Each place then has a phase, its spot within the repeat, and drawing keeps to it, so that rows line up.
        /// </summary>
        void FindRepeats()
        {
            foreach (var kind in kinds)
            {
                // Read from both layers together, and if that shows no repeat, from the kind's own layer: a wall borrowed from another
                // area lies partly on each layer, and a room's own wall can have things of another rhythm over it.
                for (kind.OneLayer = false; ; kind.OneLayer = true)
                {
                for (int axis = 0; axis < 2; axis++)
                {
                    int step = 1;
                    for (int d = 1; d <= 12; d++)
                    {
                        int pairs = 0, same = 0;
                        foreach (int s in byKind[kind.Id])
                        {
                            int r = sRoom[s], x = sX[s] + (axis == 0 ? d : 0), y = sY[s] + (axis == 1 ? d : 0);
                            if (x >= roomW[r] || y >= roomH[r]) continue;
                            int o = roomStart[r] + y * roomW[r] + x;
                            if (sKind[o] != kind.Id) continue;
                            pairs++;
                            if (Told(kind, o) == Told(kind, s)) same++;
                        }
                        if (pairs >= 24 && same * 2 >= pairs) { step = d; break; }
                    }
                    if (axis == 0) kind.StepX = step; else kind.StepY = step;
                }
                if (kind.OneLayer || kind.StepX > 1 || kind.StepY > 1) break;
                }
                if (kind.StepX == 1 && kind.StepY == 1) continue;
                // Rooms need not begin at the same spot of the repeat: each is shifted to where its tiles lie in the rooms before it.
                for (int r = 0; r < roomStart.Count; r++)
                {
                    var cells = Enumerable.Range(roomStart[r], roomW[r] * roomH[r]).Where(s => sUse[s] && sKind[s] == kind.Id).ToList();
                    int shift = Shift(kind, cells.Select(s => new KeyValuePair<int, int>(Told(kind, s), sY[s] * 64 + sX[s])));
                    foreach (int s in cells)
                    {
                        sPhase[s] = (sY[s] + shift / 64) % kind.StepY * 64 + (sX[s] + shift % 64) % kind.StepX;
                        if (!kind.PhaseOf.ContainsKey(Told(kind, s))) kind.PhaseOf[Told(kind, s)] = sPhase[s];
                    }
                }
            }
        }

        /// <summary>
        /// Rock that is thicker than any in the game has nothing to copy deep inside. So each wall gets a patch from deep inside the
        /// game's thickest: as wide as its repeat, and as many rows as the game shows of it.
        /// </summary>
        void FindFills()
        {
            foreach (var kind in kinds.Where(k => k.Class == Wall))
            {
                int wide = kind.StepX, bestRoom = -1, bestX = 0, bestY = 0, bestH = 0;
                bool repeats = false;
                for (int r = 0; r < roomStart.Count; r++)
                {
                    int w = roomW[r], h = roomH[r], at = roomStart[r];
                    var deep = new bool[w * h];
                    for (int i = 0; i < w * h; i++)
                    {
                        deep[i] = sKind[at + i] == kind.Id && sBottom[at + i] != None;
                        for (int dy = -1; dy <= 1 && deep[i]; dy++)
                            for (int dx = -1; dx <= 1 && deep[i]; dx++)
                            {
                                int a = i % w + dx, b = i / w + dy;
                                if (a >= 0 && b >= 0 && a < w && b < h && sKind[at + b * w + a] != kind.Id) deep[i] = false;
                            }
                    }
                    // Best is a stretch that the game itself lays side by side: the same tiles again, so many tiles further on.
                    for (int step = 1; step <= 12; step++)
                        for (int x = 0; x + 2 * step <= w; x++)
                            for (int y = 0, run = 0; y < h; y++)
                            {
                                bool row = true;
                                for (int k = 0; k < step && row; k++)
                                {
                                    int a = y * w + x + k, b = a + step;
                                    row = deep[a] && deep[b] && sBottom[at + a] == sBottom[at + b] && sTop[at + a] == sTop[at + b];
                                }
                                run = row ? run + 1 : 0;
                                if (run >= 2 && run <= 12 && (!repeats || run > bestH)) { repeats = true; wide = step; bestH = run; bestRoom = r; bestX = x; bestY = y - run + 1; }
                            }
                    if (repeats) continue;
                    for (int x = 0; x + wide <= w; x++)
                        for (int y = 0, run = 0; y < h; y++)
                        {
                            bool row = true;
                            for (int k = 0; k < wide && row; k++) row = deep[y * w + x + k];
                            run = row ? run + 1 : 0;
                            if (run > bestH && run <= 12) { bestH = run; bestRoom = r; bestX = x; bestY = y - run + 1; }
                        }
                }
                if (bestRoom < 0) continue;
                Func<int, int, int> place = (x, y) => roomStart[bestRoom] + (bestY + y) * roomW[bestRoom] + bestX + x;
                int from = 0, rows = bestH;
                // Which of its rows go on best from the last to the first again: at least three of them, so that a boulder stays whole.
                float least = float.MaxValue;
                for (int high = bestH; high >= Math.Min(3, bestH); high--)
                    for (int o = 0; o + high <= bestH; o++)
                    {
                        float seam = 0;
                        for (int x = 0; x < wide; x++)
                        {
                            int a = place(x, o + high - 1), b = place(x, o);
                            seam += Seam(1, sBottom[a], sBottom[b], false) + (hasTop ? Seam(0, sTop[a], sTop[b], false) : 0);
                        }
                        if (seam < least - .01f) { least = seam; from = o; rows = high; }
                    }
                kind.Fill = Enumerable.Range(0, rows).Select(y => Enumerable.Range(0, wide).Select(x => place(x, from + y)).ToArray()).ToArray();
            }
        }

        /// <summary>The shift that puts these tiles, each with its place, where the kind's tiles are known to lie in the repeat.</summary>
        static int Shift(Kind kind, IEnumerable<KeyValuePair<int, int>> tilesAt)
        {
            var votes = new Dictionary<int, int>();
            foreach (var t in tilesAt)
            {
                int phase;
                if (!kind.PhaseOf.TryGetValue(t.Key, out phase)) continue;
                int dx = ((phase % 64 - t.Value % 64) % kind.StepX + kind.StepX) % kind.StepX, dy = ((phase / 64 - t.Value / 64) % kind.StepY + kind.StepY) % kind.StepY;
                int was;
                votes.TryGetValue(dy * 64 + dx, out was);
                votes[dy * 64 + dx] = was + 1;
            }
            return votes.Count == 0 ? 0 : votes.OrderByDescending(v => v.Value).ThenBy(v => v.Key).First().Key;
        }

        /// <summary>True for a tile that shows nothing and is only there for what it does: the one under a wall of the top layer, or over a floor of the bottom one.</summary>
        bool Unseen(int layer, int tile) { return mix != null && tile > 0 && tile < Count && mix.Origin[layer][tile] == 0x2000; }

        static void Put(Dictionary<long, List<int>> to, long key, int s)
        {
            List<int> list;
            if (!to.TryGetValue(key, out list)) to[key] = list = new List<int>();
            list.Add(s);
        }

        static void Vote(Dictionary<long, int> votes, int tile, int kind)
        {
            long key = (long)tile << 16 | (uint)kind;
            int was;
            votes.TryGetValue(key, out was);
            votes[key] = was + 1;
        }

        /// <summary>Both layers of a place, where only one tile is given: what the room needs under or over that tile.</summary>
        void Whole(int top, int bottom, out int wholeTop, out int wholeBottom)
        {
            wholeTop = top; wholeBottom = bottom;
            if (top == None && bottom == None) return;
            if (bottom == None) wholeBottom = mix != null && top > 0 && mix.Under[top] != 0 ? mix.Under[top] : plainBottom;
            if (top == None) wholeTop = hasTop && mix != null && bottom > 0 && mix.Over[bottom] != 0 ? mix.Over[bottom] : 0;
        }

        // ---- what may lie beside what

        /// <summary>Notes which kinds the game lays side by side, and how thick its walls are between two kinds of land.</summary>
        void Lie(Read r)
        {
            int count = r.W * r.H;
            for (int i = 0; i < count; i++)
                foreach (int o in Beside(i, r.W, r.H))
                    if (r.Kind[i] != None && r.Kind[o] != None && r.Kind[i] != r.Kind[o]) touch[r.Kind[i], r.Kind[o]]++;
            for (int axis = 0; axis < 2; axis++)
            {
                int lines = axis == 0 ? r.W : r.H, length = axis == 0 ? r.H : r.W;
                for (int line = 0; line < lines; line++)
                {
                    Func<int, int> at = k => r.Kind[axis == 0 ? k * r.W + line : line * r.W + k];
                    for (int k = 0; k < length;)
                    {
                        int kind = at(k), end = k;
                        while (end + 1 < length && at(end + 1) == kind) end++;
                        if (kind != None && kinds[kind].Class == Wall)
                        {
                            int a = k == 0 ? 0 : at(k - 1) + 1, b = end == length - 1 ? 0 : at(end + 1) + 1;
                            // A stair or a thing at its end says nothing, and neither does rock that fills the room from edge to edge.
                            if ((k == 0 || a != 0) && (end == length - 1 || b != 0) && (a != 0 || b != 0))
                            {
                                Dictionary<int, int> seen;
                                int key = a << 16 | kind << 8 | b, times;
                                if (!bands[axis].TryGetValue(key, out seen)) bands[axis][key] = seen = new Dictionary<int, int>();
                                seen.TryGetValue(end - k + 1, out times);
                                seen[end - k + 1] = times + 1;
                            }
                        }
                        k = end + 1;
                    }
                }
            }
        }

        /// <summary>How thick the game's thinnest wall of this kind is between these two: 0 if it shows none. A thickness seen once may be a one-off.</summary>
        int Thinnest(int axis, int a, int wall, int b)
        {
            // Counted over all walls between two of the same sort, a floor above and a floor below: which floors they are says little.
            Func<int, int> sort = k => k == 0 ? -1 : kinds[k - 1].Class;
            var seen = new Dictionary<int, int>();
            foreach (var v in bands[axis].Where(v => (v.Key >> 8 & 255) == wall && sort(v.Key >> 16) == sort(a) && sort(v.Key & 255) == sort(b)))
                foreach (var q in v.Value) { int was; seen.TryGetValue(q.Key, out was); seen[q.Key] = was + q.Value; }
            if (seen.Count == 0) return 0;
            return seen.Any(v => v.Value > 1) ? seen.Where(v => v.Value > 1).Min(v => v.Key) : seen.Keys.Min();
        }

        /// <summary>The wall that the game puts between two kinds that it never lays side by side, or -1.</summary>
        int Between(int axis, int a, int b)
        {
            int wall = None, most = 0;
            foreach (var v in bands[axis])
                if (v.Key >> 16 == a + 1 && (v.Key & 255) == b + 1 && v.Value.Values.Sum() > most) { most = v.Value.Values.Sum(); wall = v.Key >> 8 & 255; }
            if (wall != None) return wall;
            foreach (var v in bands[0].Concat(bands[1]))
                if ((v.Key >> 16 == a + 1 && (v.Key & 255) == b + 1 || v.Key >> 16 == b + 1 && (v.Key & 255) == a + 1) && v.Value.Values.Sum() > most) { most = v.Value.Values.Sum(); wall = v.Key >> 8 & 255; }
            return wall;
        }

        /// <summary>
        /// Makes the land that was drawn into land that the game can show. Two floors that the game always parts with a wall get that
        /// wall between them, and a wall that is thinner than any of the game's grows to that thickness. It grows away from the
        /// stroke as far as places may change, and into the stroke after that.
        /// </summary>
        void Mend(int[] land, ICollection<int> places, int[] near, int around, int w, int h)
        {
            for (int round = 0; round < 4; round++)
            {
                bool changed = false;
                for (int axis = 0; axis < 2; axis++)
                {
                    int lines = axis == 0 ? w : h, length = axis == 0 ? h : w;
                    for (int line = 0; line < lines; line++)
                    {
                        Func<int, int> cell = k => axis == 0 ? k * w + line : line * w + k;
                        for (int k = 0; k < length;)
                        {
                            int kind = land[cell(k)], end = k;
                            while (end + 1 < length && land[cell(end + 1)] == kind) end++;
                            int next = end + 1;
                            int first = k, last = end, wall = None, need = 0;
                            if (kind != None && kinds[kind].Class == Wall)
                            {
                                int a = k == 0 ? 0 : land[cell(k - 1)] + 1, b = end == length - 1 ? 0 : land[cell(end + 1)] + 1;
                                if ((k == 0 || a != 0) && (end == length - 1 || b != 0) && (a != 0 || b != 0)) { wall = kind; need = Thinnest(axis, a, kind, b) - (end - k + 1); }
                            }
                            else if (kind != None && end + 1 < length)
                            {
                                int b = land[cell(end + 1)];
                                if (b != None && kinds[b].Class != Wall && touch[kind, b] == 0 && (wall = Between(axis, kind, b)) != None)
                                {
                                    need = Thinnest(axis, kind + 1, wall, b + 1);
                                    if (need == 0) need = Thinnest(axis, b + 1, wall, kind + 1);
                                    first = end + 1; last = end; // no wall yet: it begins between the two
                                }
                            }
                            // Only what the stroke made: a wall that it drew or cut into, or two floors that it brought together.
                            bool mine = false;
                            for (int q = Math.Max(0, first - 1); q <= Math.Min(length - 1, last + 1) && !mine; q++) mine = places.Contains(cell(q));
                            if (need > 0 && mine)
                            {
                                for (int pass = 0; pass < 2 && need > 0; pass++) // first away from the stroke, then into it
                                    for (bool grew = true; grew && need > 0;)
                                    {
                                        grew = false;
                                        foreach (int side in new[] { 1, -1 })
                                        {
                                            int q = side > 0 ? last + 1 : first - 1;
                                            if (need == 0 || q < 0 || q >= length) continue;
                                            int c = cell(q);
                                            if (land[c] == None || near[c] > around || pass == 0 && places.Contains(c) || kinds[land[c]].Class == Wall) continue;
                                            land[c] = wall;
                                            if (side > 0) last++; else first--;
                                            need--;
                                            grew = changed = true;
                                        }
                                    }
                                next = Math.Max(next, last + 1);
                            }
                            k = next;
                        }
                    }
                }
                if (!changed) break;
            }
        }

        /// <summary>What was learned, for a look at it.</summary>
        internal string Learned()
        {
            var lines = new List<string>();
            for (int a = 0; a < kinds.Count; a++) for (int b = a + 1; b < kinds.Count; b++) lines.Add(kinds[a].Name + " | " + kinds[b].Name + ": " + touch[a, b]);
            for (int axis = 0; axis < 2; axis++)
                foreach (var v in bands[axis].OrderBy(v => v.Key))
                    lines.Add((axis == 0 ? "down " : "right ") + (v.Key >> 16 == 0 ? "edge" : kinds[(v.Key >> 16) - 1].Name) + " / " + kinds[v.Key >> 8 & 255].Name + " / " + ((v.Key & 255) == 0 ? "edge" : kinds[(v.Key & 255) - 1].Name) + ": " + string.Join(" ", v.Value.OrderBy(q => q.Key).Select(q => q.Key + "x" + q.Value)));
            return string.Join("\n", lines);
        }

        // ---- what lies around a place

        /// <summary>The kinds as the places around see them: a thing on the floor, or a stair, counts as the land nearest to it.</summary>
        static int[] Seen(int[] kind, int w, int h)
        {
            var seen = (int[])kind.Clone();
            var queue = new Queue<int>();
            for (int i = 0; i < seen.Length; i++) if (seen[i] != None) queue.Enqueue(i);
            while (queue.Count > 0)
            {
                int i = queue.Dequeue();
                foreach (int o in Beside(i, w, h)) if (seen[o] == None) { seen[o] = seen[i]; queue.Enqueue(o); }
            }
            return seen;
        }

        static byte[] Window(int[] seen, int w, int h, int i)
        {
            var win = new byte[Cells];
            int x = i % w, y = i / w;
            for (int dy = -Reach; dy <= Reach; dy++)
                for (int dx = -Reach; dx <= Reach; dx++)
                {
                    int a = Math.Min(w - 1, Math.Max(0, x + dx)), b = Math.Min(h - 1, Math.Max(0, y + dy));
                    win[(dy + Reach) * Side + dx + Reach] = (byte)(seen[b * w + a] + 1);
                }
            return win;
        }

        static readonly int[] RayX = { 0, 0, -1, 1 }, RayY = { -1, 1, 0, 0 };
        static readonly int[] StepX = { -1, 1, 0, 0 }, StepY = { 0, 0, -1, 1 }; // left, right, up, down

        /// <summary>How near the land changes, straight up, down, left and right: 1 right beside the place, less further away, 0 for far.</summary>
        static float[] Rays(int[] seen, int w, int h, int i, out byte[] ends)
        {
            var rays = new float[4];
            ends = new byte[4];
            int x = i % w, y = i / w;
            for (int d = 0; d < 4; d++)
                for (int k = 1; k <= RayCap; k++)
                {
                    int a = x + RayX[d] * k, b = y + RayY[d] * k;
                    if (a < 0 || b < 0 || a >= w || b >= h) { if (k <= 2) ends[d] = AtEdge; break; } // right at the room's edge the tiles are made for it
                    if (seen[b * w + a] != seen[i]) { rays[d] = 1f / k; ends[d] = (byte)(seen[b * w + a] + 1); break; }
                }
            return rays;
        }

        const int NearCap = 6;

        /// <summary>The nearest place of another kind: how far it is sideways and downwards, and its kind. 0 if none is near.</summary>
        static int Nearest(int[] seen, int w, int h, int i)
        {
            int x = i % w, y = i / w, least = int.MaxValue, found = 0;
            for (int dy = -NearCap; dy <= NearCap; dy++)
                for (int dx = -NearCap; dx <= NearCap; dx++)
                {
                    int a = x + dx, b = y + dy, far = dx * dx + dy * dy;
                    if (a < 0 || b < 0 || a >= w || b >= h || far >= least || seen[b * w + a] == seen[i]) continue;
                    least = far;
                    found = (seen[b * w + a] + 1) << 8 | (dy + 8) << 4 | (dx + 8);
                }
            return found;
        }

        /// <summary>How unlike two such nearest places are: a near one counts for much, a far one for little.</summary>
        float NearApart(int a, int b)
        {
            if (a == b) return 0;
            if (a == 0 || b == 0) { int o = a | b, ox = (o & 15) - 8, oy = (o >> 4 & 15) - 8; return 3f / (float)Math.Sqrt(ox * ox + oy * oy); }
            float ax = (a & 15) - 8, ay = (a >> 4 & 15) - 8, bx = (b & 15) - 8, by = (b >> 4 & 15) - 8;
            float al = ax * ax + ay * ay, bl = bx * bx + by * by;
            return 3 * (Math.Abs(ax / al - bx / bl) + Math.Abs(ay / al - by / bl)) + unlike[a >> 8, b >> 8];
        }

        /// <summary>The place and the eight around it, as one number. Loosely: only whether each is wall, floor or liquid.</summary>
        long Ring(byte[] win, bool loosely)
        {
            long key = win[Reach * Side + Reach];
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dy == 0) continue;
                    int k = win[(Reach + dy) * Side + Reach + dx];
                    key = key << 6 | (uint)(loosely ? (k == 0 ? 0 : kinds[k - 1].Class + 1) : k);
                }
            return key;
        }

        float Apart(byte[] win, float[] rays, byte[] ends, int near, int s)
        {
            var other = sWin[s];
            float sum = 0;
            for (int k = 0; k < Cells; k++) if (win[k] != other[k]) sum += Weight[k] * unlike[win[k], other[k]];
            sum *= Wide;
            var theirs = sRay[s];
            var theirEnds = sEnd[s];
            for (int d = 0; d < 4; d++)
            {
                sum += 2 * Math.Abs(rays[d] - theirs[d]);
                // What lies there counts too: a wall's side to the pit is not its side to the corridor.
                if (ends[d] == theirEnds[d]) continue;
                if (ends[d] == AtEdge || theirEnds[d] == AtEdge) sum += 4 * Faces;
                else if (ends[d] != 0 && theirEnds[d] != 0) sum += Faces * Math.Max(rays[d], theirs[d]);
            }
            // A place beside a door, a stair or a thing is shaped for it, and looks wrong where there is none.
            return sum + NearApart(near, sNear[s]) + (sOdd[s] ? Odd : 0);
        }

        const float Faces = 1.2f, Odd = 1.5f;
        const byte AtEdge = 255;
        const int Rim = 2; // how many tiles of a wall's edge are shaped by what lies before it
        const int Often = 3; // how many times two wall tiles must lie side by side to be of one make
        const float Wide = .15f; // how much the land further away counts, next to the nearest edge

        static uint Mixed(uint a, uint b)
        {
            uint hsh = a * 0x9E3779B1u ^ b * 0x85EBCA77u;
            hsh ^= hsh >> 15; hsh *= 0x2C1B3C6Du; hsh ^= hsh >> 12;
            return hsh;
        }

        const float OffBeat = .8f;

        /// <summary>What it costs to take a place of the game that lies elsewhere in the repeat of its kind.</summary>
        float Beat(int phase, int s)
        {
            return (phase % 64 != sPhase[s] % 64 ? OffBeat : 0) + (phase / 64 != sPhase[s] / 64 ? OffBeat : 0);
        }

        /// <summary>
        /// The places of the game that are most like this one, with what each costs: how unlike the land around it is, whether it lies
        /// elsewhere in the repeat, and how rare its tiles are among the places that fit as well. A one-off, such as a door, is rare.
        /// </summary>
        KeyValuePair<int[], float[]> Best(byte[] win, float[] rays, byte[] ends, int near, int phase)
        {
            var chars = new char[Cells + 10];
            for (int k = 0; k < Cells; k++) chars[k] = (char)win[k];
            for (int d = 0; d < 4; d++) chars[Cells + d] = (char)(rays[d] == 0 ? 0 : (int)Math.Round(1 / rays[d]));
            chars[Cells + 4] = (char)phase;
            chars[Cells + 5] = (char)near;
            for (int d = 0; d < 4; d++) chars[Cells + 6 + d] = (char)ends[d];
            string key = new string(chars);
            KeyValuePair<int[], float[]> found;
            if (best.TryGetValue(key, out found)) return found;
            List<int> from;
            if (!exact.TryGetValue(Ring(win, false), out from) && !loose.TryGetValue(Ring(win, true), out from)) from = byKind[win[Reach * Side + Reach] - 1];
            int kind = win[Reach * Side + Reach] - 1;
            var list = from.Where(s => sKind[s] == kind).ToList();
            if (list.Count == 0) list = byKind[kind];
            var apart = list.Select(s => Apart(win, rays, ends, near, s) + Beat(phase, s)).ToArray();
            float least = apart.Min();
            var common = new Dictionary<long, int>();
            for (int k = 0; k < list.Count; k++)
                if (apart[k] <= least + .3f) { long t = (long)sTop[list[k]] << 16 | (uint)sBottom[list[k]]; int was; common.TryGetValue(t, out was); common[t] = was + 1; }
            float most = common.Values.Max();
            for (int k = 0; k < list.Count; k++)
            {
                int times;
                common.TryGetValue((long)sTop[list[k]] << 16 | (uint)sBottom[list[k]], out times);
                apart[k] += Rare * (1 - times / most);
            }
            var order = Enumerable.Range(0, list.Count).OrderBy(k => apart[k]).ThenBy(k => Mixed((uint)list[k], 77)).Take(Keep).ToArray();
            found = new KeyValuePair<int[], float[]>(order.Select(k => list[k]).ToArray(), order.Select(k => apart[k]).ToArray());
            best[key] = found;
            return found;
        }

        const float Rare = .4f, Stays = .6f;

        // ---- how well two tiles go side by side

        float Seam(int layer, int a, int b, bool right)
        {
            if (a < 0 || b < 0) return 0;
            if ((right ? seenRight : seenDown)[layer].Contains(a << 12 | b)) return 0;
            if (layer == 0 && (a == 0 || b == 0)) return a == b ? 0 : .5f;
            long key = (long)layer << 40 | (long)(right ? 1 : 0) << 36 | (long)a << 16 | (uint)b;
            float cost;
            if (seams.TryGetValue(key, out cost)) return cost;
            int[] p = looks[layer][a], q = looks[layer][b];
            int sum = 0;
            for (int k = 0; k < 16; k++)
            {
                int c = right ? p[k * 16 + 15] : p[240 + k], d = right ? q[k * 16] : q[k];
                sum += Math.Abs((c >> 16 & 255) - (d >> 16 & 255)) + Math.Abs((c >> 8 & 255) - (d >> 8 & 255)) + Math.Abs((c & 255) - (d & 255));
            }
            seams[key] = cost = .25f + .75f * Math.Min(1f, sum / 16f / 120f);
            return cost;
        }

        // ---- reading and drawing a room

        /// <summary>The kind of land that a tile shows, or null for a tile that is no land: a thing, a stair, or a tile the game never uses.</summary>
        public Kind KindOf(int layer, int tile)
        {
            if (tile < 0 || tile >= Count || n == 0) return null;
            int k = kindOfTile[layer == 1 ? 0 : 1][tile];
            return k == None ? null : kinds[k];
        }

        /// <summary>The kind of each place of a room as it is drawn, or -1.</summary>
        public int[] Labels(int[] top, int[] bottom)
        {
            var labels = new int[bottom.Length];
            for (int i = 0; i < labels.Length; i++)
            {
                int k = None;
                if (hasTop && top != null && top[i] > 0 && top[i] < Count) k = kindOfTile[0][top[i]];
                if (k == None && bottom[i] >= 0 && bottom[i] < Count) k = kindOfTile[1][bottom[i]];
                labels[i] = k;
            }
            return labels;
        }

        /// <summary>
        /// Makes the given places one kind of land, and gives the tiles that follow from it: in those places, and around them as far as
        /// "around" tiles reach, where the land now lies differently. The top layer is null for a room that has none to draw on.
        /// </summary>
        public void Draw(Kind kind, int[] top, int[] bottom, int w, ICollection<int> places, int around, out int[] newTop, out int[] newBottom)
        {
            newTop = top == null ? null : (int[])top.Clone();
            newBottom = (int[])bottom.Clone();
            if (n == 0 || kind == null || places.Count == 0) return;
            int count = bottom.Length, h = count / w;
            var before = Labels(top, bottom);
            var after = (int[])before.Clone();
            foreach (int i in places) after[i] = kind.Id;
            // How far each place is from the stroke, counted in tiles, also on the slant.
            var near = new int[count];
            var queue = new Queue<int>();
            for (int i = 0; i < count; i++) near[i] = int.MaxValue;
            foreach (int i in places) { near[i] = 0; queue.Enqueue(i); }
            while (queue.Count > 0)
            {
                int i = queue.Dequeue(), x = i % w, y = i / w;
                if (near[i] >= around) continue;
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int a = x + dx, b = y + dy;
                        if (a < 0 || b < 0 || a >= w || b >= h || near[b * w + a] != int.MaxValue) continue;
                        near[b * w + a] = near[i] + 1;
                        queue.Enqueue(b * w + a);
                    }
            }
            Mend(after, places, near, around, w, h);
            int[] seenBefore = Seen(before, w, h), seenAfter = Seen(after, w, h);
            var open = new List<int>();
            var ends = new Dictionary<int, byte[]>();
            var wins = new Dictionary<int, byte[]>();
            var rays = new Dictionary<int, float[]>();
            var phases = new Dictionary<int, int>();
            var nears = new Dictionary<int, int>();
            // Where the repeats of this room begin: as its tiles lie now.
            var shifts = kinds.Select(k => k.StepX == 1 && k.StepY == 1 ? 0 : Shift(k, Enumerable.Range(0, count).Where(i => before[i] == k.Id && !places.Contains(i))
                .Select(i => new KeyValuePair<int, int>(Told(k, top == null ? 0 : top[i], bottom[i]), i / w * 64 + i % w)))).ToArray();
            for (int i = 0; i < count; i++)
            {
                if (near[i] == int.MaxValue || after[i] == None) continue;
                var win = Window(seenAfter, w, h, i);
                byte[] end, endBefore;
                var ray = Rays(seenAfter, w, h, i, out end);
                if (before[i] == after[i] && Ring(Window(seenBefore, w, h, i), false) == Ring(win, false) && Rays(seenBefore, w, h, i, out endBefore).SequenceEqual(ray) && endBefore.SequenceEqual(end)
                    && Nearest(seenBefore, w, h, i) == Nearest(seenAfter, w, h, i)) continue; // the land around it lies as it did
                var k = kinds[after[i]];
                // Deep inside a floor there is only its plain tile. What lies on it is for the hand.
                if (k.Class == Floor && k.StepX == 1 && k.StepY == 1 && Ring(win, false) == Ring(Enumerable.Repeat((byte)(k.Id + 1), Cells).ToArray(), false))
                {
                    if (newTop != null) newTop[i] = sTop[k.Plain];
                    newBottom[i] = sBottom[k.Plain];
                    continue;
                }
                if (k.Fill != null && win.All(v => v == k.Id + 1) && DeepIn(seenAfter, w, h, i))
                {
                    var row = k.Fill[i / w % k.Fill.Length];
                    int s = row[i % w % row.Length];
                    if (newTop != null) newTop[i] = sTop[s];
                    newBottom[i] = sBottom[s];
                    continue;
                }
                open.Add(i);
                wins[i] = win;
                rays[i] = ray;
                ends[i] = end;
                nears[i] = Nearest(seenAfter, w, h, i);
                phases[i] = (i / w + shifts[k.Id] / 64) % k.StepY * 64 + (i % w + shifts[k.Id] % 64) % k.StepX;
            }
            if (open.Count == 0) return;
            var from = Solve(open, wins, rays, ends, nears, phases, before, newTop, newBottom, w, h);
            foreach (int i in open)
            {
                int s = from[i];
                if (newTop != null) newTop[i] = sTop[s];
                newBottom[i] = sBottom[s];
            }
        }

        Dictionary<long, List<int>> byTiles, byBottom;

        /// <summary>How much less a place may be like the game's places with its tiles than like the best place of the game, and still stay in Reanalyze.</summary>
        internal static float RedoLimit = 1f;

        bool BesideThing(int s)
        {
            int r = sRoom[s];
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int x = sX[s] + dx, y = sY[s] + dy;
                    if (x >= 0 && y >= 0 && x < roomW[r] && y < roomH[r] && sKind[roomStart[r] + y * roomW[r] + x] < 0) return true;
                }
            return false;
        }

        int readsBack;

        /// <summary>
        /// True if the game's own rooms pass the check of Reanalyze nearly untouched. Where they don't, as in the dungeons, whose tiles
        /// say too little about what is wall and what is floor, the check would spoil finished rooms, and Reanalyze leaves the land alone.
        /// </summary>
        public bool ReadsBack
        {
            get
            {
                if (readsBack != 0) return readsBack > 0;
                readsBack = 1; // so that Redo runs below
                int all = 0, changed = 0;
                for (int r = 0; r < roomStart.Count; r++)
                {
                    int count = roomW[r] * roomH[r], at = roomStart[r];
                    var bottom = Enumerable.Range(0, count).Select(i => sBottom[at + i]).ToArray();
                    var top = hasTop ? Enumerable.Range(0, count).Select(i => Math.Max(0, sTop[at + i])).ToArray() : null;
                    int[] up, down;
                    Redo(top, bottom, roomW[r], out up, out down);
                    all += count;
                    for (int i = 0; i < count; i++) if (down[i] != bottom[i] || top != null && up[i] != top[i]) changed++;
                }
                readsBack = all > 0 && changed * 100 <= all ? 1 : -1;
                return readsBack > 0;
            }
        }

        /// <summary>
        /// For Reanalyze: the land of a room stays as it lies, and each place is checked against the game. A place stays if the game has its tiles
        /// where the land around lies nearly the same way. Otherwise it is picked again, with the places right beside it, as a stroke would pick it.
        /// Deep inside a floor or a rock nothing is checked: what lies there is for the hand. With all, every place that shows tiles of the game
        /// is picked again, though one that can stay still stays. Returns how many places did not fit.
        /// </summary>
        public int Redo(int[] top, int[] bottom, int w, out int[] newTop, out int[] newBottom, bool all = false)
        {
            newTop = top == null ? null : (int[])top.Clone();
            newBottom = (int[])bottom.Clone();
            if (n == 0 || !Works || !ReadsBack) return 0;
            if (byTiles == null)
            {
                byTiles = new Dictionary<long, List<int>>();
                byBottom = new Dictionary<long, List<int>>(); // for a room with no top layer to draw on
                for (int s = 0; s < n; s++)
                {
                    if (sBottom[s] < 0 || sKind[s] < 0) continue; // also the one-off places that nothing is copied from: where the game has them, they fit
                    List<int> list;
                    long t = (long)sKind[s] << 40 | (long)(sTop[s] & 0xFFFF) << 16 | (uint)sBottom[s];
                    if (!byTiles.TryGetValue(t, out list)) byTiles[t] = list = new List<int>();
                    list.Add(s);
                    t = (long)sKind[s] << 40 | (uint)sBottom[s];
                    if (!byBottom.TryGetValue(t, out list)) byBottom[t] = list = new List<int>();
                    list.Add(s);
                }
            }
            int count = bottom.Length, h = count / w;
            var land = Labels(top, bottom);
            var seen = Seen(land, w, h);
            var wins = new Dictionary<int, byte[]>();
            var rays = new Dictionary<int, float[]>();
            var ends = new Dictionary<int, byte[]>();
            var phases = new Dictionary<int, int>();
            var nears = new Dictionary<int, int>();
            var shifts = kinds.Select(k => k.StepX == 1 && k.StepY == 1 ? 0 : Shift(k, Enumerable.Range(0, count).Where(i => land[i] == k.Id)
                .Select(i => new KeyValuePair<int, int>(Told(k, top == null ? 0 : top[i], bottom[i]), i / w * 64 + i % w)))).ToArray();
            var may = new bool[count];
            var wrong = new bool[count];
            int bad = 0;
            for (int i = 0; i < count; i++)
            {
                if (land[i] == None) continue;
                var k = kinds[land[i]];
                var win = Window(seen, w, h, i);
                if (k.Class == Floor && k.StepX == 1 && k.StepY == 1 && Ring(win, false) == Ring(Enumerable.Repeat((byte)(k.Id + 1), Cells).ToArray(), false)) continue;
                if (win.All(v => v == k.Id + 1) && DeepIn(seen, w, h, i)) continue;
                // Beside a door, a stair or a thing the land is shaped for it, and stays.
                bool beside = false;
                for (int y = Math.Max(0, i / w - 1); y <= Math.Min(h - 1, i / w + 1) && !beside; y++)
                    for (int x = Math.Max(0, i % w - 1); x <= Math.Min(w - 1, i % w + 1) && !beside; x++) beside = land[y * w + x] == None;
                if (beside) continue;
                byte[] end;
                var ray = Rays(seen, w, h, i, out end);
                wins[i] = win; rays[i] = ray; ends[i] = end;
                nears[i] = Nearest(seen, w, h, i);
                phases[i] = (i / w + shifts[k.Id] / 64) % k.StepY * 64 + (i % w + shifts[k.Id] % 64) % k.StepX;
                may[i] = true;
                float least = Best(win, ray, end, nears[i], phases[i]).Value[0], mine = float.MaxValue;
                List<int> same;
                if (top == null ? byBottom.TryGetValue((long)k.Id << 40 | (uint)bottom[i], out same) : byTiles.TryGetValue((long)k.Id << 40 | (long)(top[i] & 0xFFFF) << 16 | (uint)bottom[i], out same))
                    foreach (int s in same) mine = Math.Min(mine, Apart(win, ray, end, nears[i], s) - (sOdd[s] ? Odd : 0) + Beat(phases[i], s));
                // Tiles that the game's rooms of this kind never show are not Land's to judge: something placed by hand, or from another set of tiles.
                if (same != null && (all || mine > least + RedoLimit)) { wrong[i] = true; bad++; }
            }
            if (bad == 0) return 0;
            var open = new List<int>();
            for (int i = 0; i < count; i++)
            {
                if (!may[i]) continue;
                bool yes = wrong[i];
                for (int y = Math.Max(0, i / w - 1); y <= Math.Min(h - 1, i / w + 1) && !yes; y++)
                    for (int x = Math.Max(0, i % w - 1); x <= Math.Min(w - 1, i % w + 1) && !yes; x++) yes = wrong[y * w + x];
                if (yes) open.Add(i);
            }
            var from = Solve(open, wins, rays, ends, nears, phases, land, newTop, newBottom, w, h);
            foreach (int i in open)
            {
                int s = from[i];
                // A place that lies beside a thing in the game, a furnace or a door, is shaped for it and is not copied.
                if (s < 0 || sOdd[s] || BesideThing(s)) continue;
                if (newTop != null) newTop[i] = sTop[s];
                newBottom[i] = sBottom[s];
            }
            return bad;
        }

        /// <summary>True for a place with only its own kind around it, further than a wall's edge reaches.</summary>
        static bool DeepIn(int[] seen, int w, int h, int i)
        {
            for (int dy = -Rim; dy <= Rim; dy++)
                for (int dx = -Rim; dx <= Rim; dx++)
                {
                    int a = i % w + dx, b = i / w + dy;
                    if (a >= 0 && b >= 0 && a < w && b < h && seen[b * w + a] != seen[i]) return false;
                }
            return true;
        }

        /// <summary>
        /// Picks a place of the game for each open place: one with the same land around it, whose tiles also go with the tiles beside it.
        /// Going over the places a few times lets neighbours settle on places that lie together in the game.
        /// </summary>
        Dictionary<int, int> Solve(List<int> open, Dictionary<int, byte[]> wins, Dictionary<int, float[]> rays, Dictionary<int, byte[]> ends, Dictionary<int, int> nears, Dictionary<int, int> phases, int[] before, int[] top, int[] bottom, int w, int h)
        {
            const float joins = .5f;
            var from = new Dictionary<int, int>();
            var isOpen = new HashSet<int>(open);
            var bests = open.ToDictionary(i => i, i => Best(wins[i], rays[i], ends[i], nears[i], phases[i]));
            int[] nx = StepX, ny = StepY;
            // From the edges inwards: a place deep inside goes on from the places around it.
            Func<int, int> depth = i => { int v = nears[i]; if (v == 0) return 1000; int dx = (v & 15) - 8, dy = (v >> 4 & 15) - 8; return dx * dx + dy * dy; };
            open = open.OrderBy(depth).ThenBy(i => i).ToList();
            for (int pass = 0; pass < 8; pass++)
            {
                bool changed = false;
                foreach (int i in open)
                {
                    int x = i % w, y = i / w, kind = wins[i][Reach * Side + Reach] - 1;
                    var b = bests[i];
                    int pick = -1;
                    float least = float.MaxValue;
                    Action<int, float> weigh = (s, apart) =>
                    {
                        float cost = apart + Mixed((uint)i, (uint)s) % 1000 * .00002f;
                        // A place that can stay as it is, stays.
                        if (before[i] == kind && sBottom[s] == bottom[i] && (top == null || sTop[s] == top[i])) cost -= Stays;
                        for (int d = 0; d < 4 && cost < least; d++)
                        {
                            int a = x + nx[d], c = y + ny[d], o = c * w + a;
                            if (a < 0 || c < 0 || a >= w || c >= h) continue;
                            int ot, ob;
                            if (isOpen.Contains(o))
                            {
                                int so;
                                if (!from.TryGetValue(o, out so)) continue;
                                ot = sTop[so]; ob = sBottom[so];
                            }
                            else { ot = top == null ? None : top[o]; ob = bottom[o]; }
                            bool right = d < 2;
                            bool first = d == 1 || d == 3; // this place is the left or the upper one of the two
                            cost += joins * (first ? Seam(1, sBottom[s], ob, right) : Seam(1, ob, sBottom[s], right));
                            if (top != null) cost += joins * (first ? Seam(0, sTop[s], ot, right) : Seam(0, ot, sTop[s], right));
                        }
                        if (cost < least) { least = cost; pick = s; }
                    };
                    // Go on from a neighbour's place in the game, if the land there is the same.
                    for (int d = 0; d < 4; d++)
                    {
                        int a = x + nx[d], c = y + ny[d], so;
                        if (a < 0 || c < 0 || a >= w || c >= h || !from.TryGetValue(c * w + a, out so)) continue;
                        int r = sRoom[so], sx = sX[so] - nx[d], sy = sY[so] - ny[d];
                        if (sx < 0 || sy < 0 || sx >= roomW[r] || sy >= roomH[r]) continue;
                        int s = roomStart[r] + sy * roomW[r] + sx;
                        if (sUse[s] && sKind[s] == kind) weigh(s, Apart(wins[i], rays[i], ends[i], nears[i], s) + Beat(phases[i], s) + Rare / 2);
                    }
                    // Or from any place of the game that has the neighbour's tiles beside it.
                    for (int d = 0; d < 4; d++)
                    {
                        int a = x + nx[d], c = y + ny[d], o = c * w + a, ot, ob, so;
                        if (a < 0 || c < 0 || a >= w || c >= h) continue;
                        if (from.TryGetValue(o, out so)) { ot = sTop[so]; ob = sBottom[so]; }
                        else if (isOpen.Contains(o)) continue;
                        else { ot = top == null ? 0 : top[o]; ob = bottom[o]; }
                        List<int> list;
                        if (!nextTo[d].TryGetValue((long)ot << 16 | (uint)ob, out list)) continue;
                        foreach (int s in list) if (sKind[s] == kind) weigh(s, Apart(wins[i], rays[i], ends[i], nears[i], s) + Beat(phases[i], s) + Rare / 2);
                    }
                    for (int k = 0; k < b.Key.Length; k++) weigh(b.Key[k], b.Value[k]);
                    int had;
                    if (!from.TryGetValue(i, out had) || had != pick) { from[i] = pick; changed = true; }
                }
                if (!changed) break;
            }
            return from;
        }
    }
}
