using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Drawing;

namespace MinishMaker.Core
{
    /// <summary>A room as it goes into the game. The ground layer is Bg2.</summary>
    class BuiltRoom
    {
        public int Area, Room, W, H;
        public int[] Bg1, Bg2;
        public byte[] Picture; // for the tiny Minish houses, which are not made of tiles: what blocks Link
        public bool OwnChests;
        public bool Keep;   // its original characters, enemies and events are there
        public bool Whole;  // a room of an original dungeon that is as it was, with its own exits, see WorldDungeons
        public Point Place; // where the original lies among the others of its area, in pixels
        public List<int[]> Chests = new List<int[]>(); // kind, flag, item, amount, place, more
        public List<int[]> Exits = new List<int[]>();  // the rows of the game's Transition
        public List<int[]> Walls = new List<int[]>();  // x, y, layer, flag, the way to the front (dx, dy), whether the front is open
        public List<int[]> Climb = new List<int[]>();  // layer, x, y, height, whether there is ground at the top
        public List<KeyValuePair<WorldLayout.PlacedThing, int>> Things = new List<KeyValuePair<WorldLayout.PlacedThing, int>>(); // and their flags
        public int Key { get { return Area << 8 | Room; } }
        /// <summary>The other drawings that a signal turns on. They only have tiles and walls of their own.</summary>
        public List<BuiltRoom> Phases = new List<BuiltRoom>();
        public int Phase = 1;
        public string Signal = "";
        public int When; // the number of the signal
        public bool Live;  // it changes while Link is there, and not only once he comes back
        /// <summary>All drawings, its own first.</summary>
        public IEnumerable<BuiltRoom> Views { get { return new[] { this }.Concat(Phases); } }
        public BuiltRoom View(int i) { return i == 0 ? this : Phases[i - 1]; }
        /// <summary>This drawing as the game's lists say it: a bit for each phase, and 0 for all of them.</summary>
        public int Bit { get { return 1 << Phase - 1; } }
    }

    /// <summary>
    /// Turns the saved rooms of a project and its World board into what the game needs: which edges can be crossed, where entrances come out,
    /// which flags chests and walls get. It does the same as tools/hack/minishmaker.py and world.py in the game's source, so change both.
    /// </summary>
    class WorldBuild
    {
        const int None = int.MinValue; // a place on the board can be below 0
        const int EntityTable = 0xD50FC, ExitLists = 0x13A7F0, TileCollision = 0xB3E80, TileActs = 0xB37A0;
        internal const int RoomHeaders = 0x11E214, RoomMaps = 0x107988, MapData = 0x324AE4, AreaTiles = 0x10309C;
        const int Water = 0x30, MostEnemies = 12, MostObjects = 30, Roam = 5;

        // The middle tile of a wall that a bomb opens, and the way to its front. The game knows them by their tile type.
        static readonly Dictionary<int, Point> BombWalls = new Dictionary<int, Point>
        {
            { 175, new Point(0, 1) }, { 255, new Point(0, 1) }, { 191, new Point(0, 1) }, { 261, new Point(0, 1) }, { 236, new Point(-1, 0) },
            { 277, new Point(-1, 0) }, { 204, new Point(0, -1) }, { 264, new Point(0, -1) }, { 223, new Point(1, 0) }, { 272, new Point(1, 0) },
        };

        public readonly WorldLayout Layout;
        public readonly List<string> Notes = new List<string>();
        /// <summary>By area and room (see KeyOf), in the order in which they were found.</summary>
        public readonly Dictionary<int, BuiltRoom> Rooms = new Dictionary<int, BuiltRoom>();
        public readonly List<int> Order = new List<int>();
        public readonly List<int[]> Joins = new List<int[]>(), Doors = new List<int[]>(), Rings = new List<int[]>();
        public int[] Cap; // area, room, x, y in pixels
        public WorldStory Story;
        public ChestGroups Groups; // what the game remembers about chests, walls and things that were taken
        /// <summary>Only to see how full the groups are: it needs no start, and goes on when one is full.</summary>
        readonly bool counting;
        public BuiltRoom StartRoom;
        public Point Start; // the tile
        public int StartOutfit; // its number, or 0 for his own
        public int StartFace; // 1 up, 2 right, 3 down, 4 left, or 0 to leave it to the game
        public int Pool = -1; // the room whose deep water a new game starts in

        readonly byte[] rom;
        readonly Func<int, string> name;
        readonly Dictionary<int, int[]> types = new Dictionary<int, int[]>();
        readonly Dictionary<int, MixedTiles> mixes = new Dictionary<int, MixedTiles>();
        readonly string folder;

        static readonly string[] Drawing = { "bg1Data", "bg2Data", "roomMetaData" }; // a room with one of these was drawn

        public static int KeyOf(string id)
        {
            var p = id.Split('-');
            return Convert.ToInt32(p[0], 16) << 8 | Convert.ToInt32(p[1], 16);
        }

        public static string IdOf(int key) { return (key >> 8).ToString("X2") + "-" + (key & 0xFF).ToString("X2"); }

        /// <summary>Reads the project from its folder. Layout is changed on the way, so pass one that nothing else uses.
        /// Play is the room to start in, or -1 for the start on the World board. Spot is where in it, or null to pick a place, and Phase which phase of it.</summary>
        public WorldBuild(string folder, WorldLayout layout, byte[] rom, Func<int, string> name, int play = -1, Point? spot = null, int phase = 1, bool counting = false)
        {
            Layout = layout;
            this.rom = rom;
            this.name = name;
            this.folder = folder;
            this.counting = counting;
            var areas = Path.Combine(folder, "Areas");
            layout.IsDrawn = id => Drawing.Any(n => File.Exists(Path.Combine(areas, "Area " + id.Substring(0, 2), "Room " + id.Substring(3), n + "Dat.bin")));
            if (Directory.Exists(areas))
                foreach (var a in Directory.GetDirectories(areas, "Area *").OrderBy(p => p, StringComparer.Ordinal))
                    foreach (var r in Directory.GetDirectories(a, "Room *").OrderBy(p => p, StringComparer.Ordinal))
                    {
                        int key;
                        try { key = KeyOf(a.Substring(a.Length - 2) + "-" + r.Substring(r.Length - 2)); }
                        catch (FormatException) { continue; }
                        if (Drawing.Any(n => File.Exists(Path.Combine(r, n + "Dat.bin")))) Add(key, r);
                    }
            foreach (var r in layout.Rooms)
            {
                int key = KeyOf(r.Id);
                if (!Rooms.ContainsKey(key)) Add(key, null);
            }
            if (play >= 0 && !Rooms.ContainsKey(play)) Add(play, null);
            if (!counting) PickStart(play, spot, phase);
            foreach (var m in Rooms.Values) m.Exits.RemoveAll(t => !Rooms.ContainsKey(t[6] << 8 | t[7]));

            Story = new WorldStory(this);
            Groups = new ChestGroups(layout, Rooms.Keys, rom, (key, text) => Notes.Add(name(key) + ": " + text));
            FindWalls();
            Story.FinishChests();
            PlaceThings();
            Story.FinishTaken(Opened());
            Story.FinishTags();
            Groups.Finish(Story.Rooms);
            if (counting) return;
            ClimbWalls();
            Link();
            Story.PlaceCrests(Nearest);
        }

        public string NameOf(int key) { return name(key); }

        /// <summary>The region that a room is painted with on the World board, or nothing.</summary>
        public string RegionOf(int key)
        {
            var r = Layout.Rooms.FirstOrDefault(q => KeyOf(q.Id) == key);
            return r == null || r.Region == null || r.Region == "x" ? "" : r.Region;
        }
        public string At(int key, int x, int y) { return name(key) + ", column " + (x + 1) + ", row " + (y + 1); }

        // ---- reading the ROM

        internal static uint U32(byte[] d, int at) { return BitConverter.ToUInt32(d, at); }
        internal static int U16(byte[] d, int at) { return BitConverter.ToUInt16(d, at); }
        int Address(int at) { return (int)(U32(rom, at) - 0x8000000); }

        internal static byte[] Unpack(byte[] d, int at)
        {
            if (at < 0 || at + 4 > d.Length || d[at] != 0x10) throw new InvalidDataException("Some map data is damaged.");
            var o = new byte[d[at + 1] | d[at + 2] << 8 | d[at + 3] << 16];
            int n = 0;
            for (at += 4; n < o.Length;)
            {
                int flags = d[at++];
                for (int bit = 7; bit >= 0 && n < o.Length; bit--)
                {
                    if ((flags >> bit & 1) == 0) { o[n++] = d[at++]; continue; }
                    int a = d[at], back = ((a & 15) << 8 | d[at + 1]) + 1;
                    at += 2;
                    for (int i = (a >> 4) + 3; i > 0 && n < o.Length; i--, n++) o[n] = o[n - back];
                }
            }
            return o;
        }

        /// <summary>Goes through a list of the game's map data: source, destination and size.</summary>
        internal static IEnumerable<uint[]> Entries(byte[] rom, int at)
        {
            while (true)
            {
                uint src = U32(rom, at);
                yield return new[] { src & 0x7FFFFFFF, U32(rom, at + 4), U32(rom, at + 8) };
                if (src >> 31 == 0) yield break;
                at += 12;
            }
        }

        internal static byte[] Data(byte[] rom, uint[] entry)
        {
            int at = MapData + (int)entry[0];
            if (entry[2] >> 31 == 1) return Unpack(rom, at);
            var o = new byte[entry[2]];
            Buffer.BlockCopy(rom, at, o, 0, o.Length);
            return o;
        }

        Size SizeInRom(int key)
        {
            int at = Address(RoomHeaders + (key >> 8) * 4) + (key & 0xFF) * 10 + 4;
            return new Size(U16(rom, at), U16(rom, at + 2));
        }

        /// <summary>The ground, the top layer and what blocks, where the original room has them.</summary>
        byte[][] Original(int key)
        {
            var found = new byte[3][];
            foreach (var e in Entries(rom, Address(Address(RoomMaps + (key >> 8) * 4) + (key & 0xFF) * 4)))
            {
                int which = e[1] == 0x02025EB4 ? 0 : e[1] == 0x0200B654 ? 1 : e[1] == 0x02027EB4 ? 2 : -1;
                if (which >= 0) found[which] = Data(rom, e);
            }
            return found;
        }

        /// <summary>The tiles of two areas together, for an area that has them, or null.</summary>
        public MixedTiles MixOf(int area)
        {
            MixedTiles mix;
            if (!mixes.TryGetValue(area, out mix)) mixes[area] = mix = MixedTiles.Load(folder, area);
            return mix;
        }

        /// <summary>The mixed tiles that this room shows, or null.</summary>
        public MixedTiles MixOf(int area, int room)
        {
            var mix = MixOf(area);
            return mix != null && mix.IsFor(room) ? mix : null;
        }

        readonly Dictionary<int, List<OwnTiles.Row>> owns = new Dictionary<int, List<OwnTiles.Row>>();

        /// <summary>The tiles that were made or changed in an area. They don't count in a room with mixed tiles.</summary>
        public List<OwnTiles.Row> OwnOf(int area)
        {
            List<OwnTiles.Row> own;
            if (owns.TryGetValue(area, out own)) return own;
            try { own = OwnTiles.Changed(folder, area, rom); }
            catch (Exception e) when (e is InvalidDataException || e is IndexOutOfRangeException)
            {
                Notes.Add("Area " + area.ToString("X2") + ": the tiles that you made or changed there are left out, because their file is damaged.");
                own = new List<OwnTiles.Row>();
            }
            return owns[area] = own;
        }

        public SortedDictionary<int, byte[]> PiecesOf(int area) { return OwnTiles.LoadPieces(folder, area); }

        /// <summary>The type of each tile of a room, or null. Layer 2 is the ground, 1 the top.</summary>
        int[] Types(int area, int room, int layer)
        {
            int[] found;
            var mix = MixOf(area, room);
            int key = area << 2 | layer | (mix != null ? 1 << 16 : 0);
            if (types.TryGetValue(key, out found)) return found;
            if (mix != null) return types[key] = mix.Types[layer == 2 ? 1 : 0].Select(t => (int)t).ToArray();
            foreach (var e in Entries(rom, Address(AreaTiles + area * 4)))
                if (e[1] == (layer == 2 ? 0x0202AEB4 : 0x02010654))
                {
                    var raw = Data(rom, e);
                    found = Enumerable.Range(0, raw.Length / 2).Select(i => U16(raw, i * 2)).ToArray();
                    break;
                }
            var own = OwnOf(area).Where(t => t.Layer == layer).ToList();
            if (own.Count > 0)
            {
                int had = found == null ? 0 : found.Length;
                Array.Resize(ref found, Math.Max(had, own.Max(t => t.Tile) + 1));
                for (int i = had; i < found.Length; i++) found[i] = OwnTiles.NoType;
                foreach (var t in own) found[t.Tile] = t.Type;
            }
            return types[key] = found;
        }

        /// <summary>0 is open ground, 15 is solid, and most others block a part of the tile.</summary>
        int Blocks(int type) { return type < 0x800 ? rom[TileCollision + type] : 15; }

        /// <summary>What a tile does to someone who walks there. A tile that the area doesn't have is solid.</summary>
        int BlocksTile(int area, int room, int layer, int tile) { var t = Types(area, room, layer); return t != null && tile < t.Length ? Blocks(t[tile]) : 15; }

        internal byte[] OriginalEntity(int key, int list, int number)
        {
            int at = Address(Address(Address(EntityTable + (key >> 8) * 4) + (key & 0xFF) * 4) + list * 4) + number * 16;
            return rom.Skip(at).Take(16).ToArray();
        }

        // ---- the rooms

        void Add(int key, string folder)
        {
            BuiltRoom m = null;
            if (!NewRooms.Has(rom, key >> 8, key & 0xFF)) { Notes.Add(name(key) + ": left out, because there is no such room."); return; }
            try { m = ReadRoom(key, folder); }
            catch (Exception e) when (e is InvalidDataException || e is IndexOutOfRangeException || e is ArgumentException) { Notes.Add(name(key) + ": left out, because its map can't be read."); }
            if (m == null) return;
            Rooms[key] = m;
            Order.Add(key);
        }

        static int[] Grid(byte[] raw, int w, int h)
        {
            if (raw == null || raw.Length < w * h * 2) return null;
            var g = new int[w * h];
            for (int i = 0; i < g.Length; i++) if ((g[i] = U16(raw, i * 2)) >= 0x800) return null; // not made of tiles
            return g;
        }

        static int[] Exit(byte[] d, int at)
        {
            return new[] { U16(d, at), U16(d, at + 2), U16(d, at + 4), U16(d, at + 6), U16(d, at + 8), d[at + 10], d[at + 11], d[at + 12], d[at + 13], d[at + 14], d[at + 15], U16(d, at + 16), d[at + 18], d[at + 19] };
        }

        /// <summary>The exits of the original room.</summary>
        List<int[]> ExitsInRom(int key)
        {
            var found = new List<int[]>();
            uint list = U32(rom, Address(ExitLists + (key >> 8) * 4) + (key & 0xFF) * 4);
            if (list == 0) return found;
            for (int at = (int)(list - 0x8000000); U16(rom, at) != 0xFFFF; at += 20)
                if (U16(rom, at) < 4) found.Add(Exit(rom, at));
            return found;
        }

        BuiltRoom ReadRoom(int key, string folder)
        {
            Func<string, byte[]> saved = n =>
            {
                var path = folder == null ? null : Path.Combine(folder, n + "Dat.bin");
                return path != null && File.Exists(path) ? File.ReadAllBytes(path) : null;
            };
            var meta = saved("roomMetaData");
            var original = Original(key);
            var inRom = SizeInRom(key);
            var size = meta != null && meta.Length >= 10 ? new Size(U16(meta, 4), U16(meta, 6)) : inRom;
            var m = new BuiltRoom { Area = key >> 8, Room = key & 0xFF, W = size.Width / 16, H = size.Height / 16 };
            byte[] ground = saved("bg2Data"), top = saved("bg1Data");
            if (original[2] != null) // the house of a Minish is one picture, so only things can be put in it
            {
                if (ground != null || top != null || size != inRom)
                {
                    Notes.Add(name(key) + ": this room is one big picture, so what was drawn in it is left out.");
                    m.W = inRom.Width / 16;
                    m.H = inRom.Height / 16;
                }
                m.Picture = original[2].Take(m.W * m.H).ToArray();
                m.Bg1 = new int[m.W * m.H];
                m.Bg2 = new int[m.W * m.H];
            }
            else
            {
                m.Bg2 = Grid(ground != null ? Unpack(ground, 0) : original[0], m.W, m.H);
                m.Bg1 = Grid(top != null ? Unpack(top, 0) : original[1], m.W, m.H);
                if (m.Bg2 == null)
                {
                    Notes.Add(name(key) + (folder == null ? ": left out, because the game builds this room in a special way."
                        : ": left out, because the ground does not match the room's size. Open it, draw a tile and try again."));
                    return null;
                }
                if (m.Bg1 == null) m.Bg1 = new int[m.W * m.H];
            }
            if (m.W < 1 || m.H < 1 || m.W > 64 || m.H > 64)
            {
                Notes.Add(name(key) + ": left out, because a room can be at most 64 by 64 tiles.");
                return null;
            }
            var chests = saved("chestData") ?? new byte[0];
            m.OwnChests = chests.Length > 0;
            for (int i = 0; i + 8 <= chests.Length && chests[i] != 0; i += 8)
                if (chests[i] == 2 || chests[i] == 3)
                    m.Chests.Add(new[] { chests[i], chests[i + 1], chests[i + 2], chests[i + 3], U16(chests, i + 4), U16(chests, i + 6) });
            var warps = saved("warpData") ?? new byte[0];
            for (int i = 0; i + 20 <= warps.Length && U16(warps, i) != 0xFFFF; i += 20)
                m.Exits.Add(Exit(warps, i));
            m.Keep = WorldDungeons.Keeps(Layout, IdOf(key));
            if (m.Keep && WorldDungeons.ByItself(Layout, IdOf(key)))
            {
                m.Whole = true;
                int header = Address(RoomHeaders + (key >> 8) * 4) + (key & 0xFF) * 10;
                m.Place = new Point(U16(rom, header), U16(rom, header + 2));
                m.Exits = ExitsInRom(key);
            }
            SortedDictionary<int, WorldLayout.Settings> phases;
            if (Layout.Phases.TryGetValue(IdOf(key), out phases))
                foreach (var o in phases)
                {
                    var phase = name(key) + ": phase " + o.Key + " is left out, because ";
                    if (o.Key < 2 || o.Key > WorldLayout.MostPhases || o.Value["when"].Trim() == "") { Notes.Add(phase + "no signal turns it on."); continue; }
                    if (m.Picture != null) { Notes.Add(phase + "this room is one big picture."); continue; }
                    var v = new BuiltRoom { Area = m.Area, Room = m.Room, W = m.W, H = m.H, Phase = o.Key, Signal = o.Value["when"], Live = o.Value["wait"] != "1" };
                    byte[] under = saved("phase" + o.Key + "bg2Data"), over = saved("phase" + o.Key + "bg1Data");
                    v.Bg2 = under == null ? m.Bg2 : Grid(Unpack(under, 0), m.W, m.H);
                    v.Bg1 = over == null ? m.Bg1 : Grid(Unpack(over, 0), m.W, m.H);
                    if (v.Bg1 == null || v.Bg2 == null) Notes.Add(phase + "its drawing does not match the room's size.");
                    else m.Phases.Add(v);
                }
            return m;
        }

        /// <summary>The layer that Link walks on. Many dungeon rooms have an empty ground layer and walls on the top one.</summary>
        int Floor(BuiltRoom m)
        {
            var under = Types(m.Area, m.Room, 2);
            if (under == null || m.Bg2.Any(t => BlocksTile(m.Area, m.Room, 2, t) != 0)) return 2;
            return Types(m.Area, m.Room, 1) != null && m.Bg1.Any(t => BlocksTile(m.Area, m.Room, 1, t) != 0) ? 1 : 2;
        }

        readonly Dictionary<int, int> floors = new Dictionary<int, int>();

        /// <summary>Whether this is open ground in one of the room's drawings, by its place in Views.</summary>
        bool Open(int key, int x, int y, int view = 0)
        {
            BuiltRoom m;
            if (!Rooms.TryGetValue(key, out m) || x < 0 || y < 0 || x >= m.W || y >= m.H) return false;
            if (m.Picture != null) return m.Picture[y * m.W + x] == 0;
            m = m.View(view);
            int floor, which = key << 4 | view;
            if (!floors.TryGetValue(which, out floor)) floors[which] = floor = Floor(m);
            return Types(m.Area, m.Room, floor) == null || BlocksTile(m.Area, m.Room, floor, (floor == 2 ? m.Bg2 : m.Bg1)[y * m.W + x]) == 0;
        }

        void PickStart(int play, Point? spot, int phase)
        {
            int board = Layout.StartRoom != null ? KeyOf(Layout.StartId) : -1;
            int key = play >= 0 ? play : board;
            if (key < 0) throw new InvalidOperationException("There is no start yet. Right-click a room on the World board and choose \"Start the game here\".");
            if (!Rooms.TryGetValue(key, out StartRoom)) throw new InvalidOperationException(Notes.LastOrDefault(n => n.StartsWith(name(key))) ?? name(key) + " can't be built.");
            var m = StartRoom;
            int view = play < 0 ? 0 : Math.Max(0, m.Views.ToList().FindIndex(v => v.Phase == phase));
            bool own = key == board && spot == null;
            if (own) StartOutfit = Outfits.Number(Layout, Layout.StartOutfit);
            if (own) StartFace = 1 + Array.IndexOf(new[] { "up", "right", "down", "left" }, Layout.StartFace);
            var s = spot ?? (own ? new Point(Layout.StartX, Layout.StartY) : new Point(m.W / 2, m.H / 2));
            if (own && m.Picture == null && s.X > 0 && s.Y > 0 && s.X < m.W - 1 && s.Y < m.H - 1)
            {
                var drawn = m.View(view);
                int floor = Floor(drawn), tile = (floor == 2 ? drawn.Bg2 : drawn.Bg1)[s.Y * m.W + s.X];
                if (BlocksTile(m.Area, m.Room, floor, tile) == Water) { Pool = key; Start = s; return; } // Link swims there, and hops out over the edge
            }
            var near = new List<int[]>();
            for (int y = 1; y < m.H - 1; y++)
                for (int x = 1; x < m.W - 1; x++)
                    if (Open(key, x, y, view)) near.Add(new[] { Math.Abs(x - s.X) + Math.Abs(y - s.Y), x, y });
            var best = Least(near);
            if (best == null) Notes.Add(name(key) + ": there is no open ground, so Link may be stuck.");
            else
            {
                if (best[0] > 0 && (own || spot != null)) Notes.Add("The start is on a blocked tile, so Link starts " + best[0] + (best[0] == 1 ? " tile" : " tiles") + " away.");
                s = new Point(best[1], best[2]);
            }
            Start = s;
        }

        /// <summary>The row that comes first, comparing number by number.</summary>
        static int[] Least(IEnumerable<int[]> rows)
        {
            int[] best = null;
            foreach (var r in rows)
            {
                int i = 0;
                if (best != null) while (i < r.Length && r[i] == best[i]) i++;
                if (best == null || i < r.Length && r[i] < best[i]) best = r;
            }
            return best;
        }

        // ---- chests, walls and things that the game remembers

        /// <summary>The flags of the original room's own chests and bombable walls: kind, flag and place.</summary>
        IEnumerable<int[]> OriginalChests(int key)
        {
            uint list = U32(rom, Address(Address(EntityTable + (key >> 8) * 4) + (key & 0xFF) * 4) + 12);
            if (list == 0) yield break;
            for (int at = (int)(list - 0x8000000); rom[at] != 0; at += 8)
                if (rom[at] >= 2 && rom[at] <= 4) yield return new int[] { rom[at], rom[at + 1], U16(rom, at + 4) };
        }

        void FindWalls()
        {
            var sorted = Rooms.Values.OrderBy(m => m.Key).ToList();
            foreach (var m in sorted)
            {
                if (Groups.Of(m.Key).Own) foreach (var c in m.Chests) c[1] = 0;
                else if (!m.OwnChests && m.Keep) // those of the original room are still there
                    foreach (var c in OriginalChests(m.Key)) Groups.Take(m.Key, c[1], c[2] & 63, c[2] >> 6, ChestGroups.Original);
            }
            // A number of its own stays, if no chest before it has the same. Number 0 means "pick one".
            var seen = new HashSet<Tuple<ChestGroups.Group, int>>();
            var fresh = new List<int[]>();
            foreach (var m in sorted)
                foreach (var c in m.Chests)
                    if (c[1] == 0 || !seen.Add(Tuple.Create(Groups.Of(m.Key), c[1]))) fresh.Add(c);
                    else Groups.Take(m.Key, c[1], c[4] & 63, c[4] >> 6, ChestGroups.Chest);
            foreach (var m in sorted)
                foreach (var c in m.Chests.Where(fresh.Contains))
                {
                    c[1] = Groups.Free(m.Key, c[4] & 63, c[4] >> 6, ChestGroups.Chest);
                    if (c[1] < 0 && !counting) throw new InvalidOperationException(name(m.Key) + ": its chest group, \"" + Groups.Of(m.Key).Name + "\", is full. Press \"Chest groups\" on the World board to move rooms to another one.");
                }
            var known = new Dictionary<string, int>(); // the same wall in another phase stays open there too
            foreach (var m in sorted.SelectMany(r => r.Views))
                for (int number = 1; number <= 2; number++)
                {
                    int layer = number == 1 ? 2 : 1;
                    var kinds = Types(m.Area, m.Room, layer) ?? new int[0];
                    var g = layer == 2 ? m.Bg2 : m.Bg1;
                    for (int y = 1; y < m.H - 1; y++)
                        for (int x = 1; x < m.W - 1; x++)
                        {
                            Point d;
                            int t = g[y * m.W + x];
                            if (t >= kinds.Length || !BombWalls.TryGetValue(kinds[t], out d)) continue;
                            var same = m.Key + " " + x + " " + y + " " + number + " " + kinds[t];
                            int flag;
                            if (m.Walls.Count >= 12) flag = -1;
                            else if (!known.TryGetValue(same, out flag)) flag = Groups.Free(m.Key, x, y, ChestGroups.Wall);
                            if (flag < 0) { Notes.Add(At(m.Key, x, y) + ": this wall can't be bombed, because there are too many."); continue; }
                            known[same] = flag;
                            int front = BlocksTile(m.Area, m.Room, layer, g[(y + d.Y) * m.W + x + d.X]);
                            m.Walls.Add(new[] { x, y, number, flag, d.X, d.Y, front != 15 && front != 255 ? 1 : 0 });
                        }
                }
        }

        /// <summary>What turns on a signal once it is open or taken, now that all have their flags: room, x, y, flag and signal.
        /// The order is that of tools/hack/minishmaker.py: chests and walls, things of the original rooms, and things that were placed.</summary>
        IEnumerable<Tuple<int, Point, int, string>> Opened()
        {
            foreach (var o in Layout.Opened.Select(o => new { At = o.Key.Split('|'), Signal = o.Value["sets"] }).Where(o => o.Signal.Trim() != "")
                .Select(o => new { Key = KeyOf(o.At[0]), X = int.Parse(o.At[1]), Y = int.Parse(o.At[2]), o.Signal }).OrderBy(o => o.Key).ThenBy(o => o.X).ThenBy(o => o.Y))
            {
                BuiltRoom m;
                if (!Rooms.TryGetValue(o.Key, out m)) continue;
                int place = o.X | o.Y << 6;
                var chests = m.Chests.Where(c => c[4] == place).Select(c => c[1]);
                if (!m.OwnChests && m.Keep)
                    chests = chests.Concat(OriginalChests(o.Key).Where(c => c[0] != 4 && c[2] == place).Select(c => c[1]));
                var flags = chests.Take(1).ToList();
                if (flags.Count == 0) flags = m.Views.SelectMany(v => v.Walls).Where(w => w[0] == o.X && w[1] == o.Y).Select(w => w[3]).Distinct().ToList();
                if (flags.Count == 0) Notes.Add(At(o.Key, o.X, o.Y) + ": nothing turns on \"" + o.Signal.Trim() + "\" here, because no chest or bombable wall is there.");
                foreach (int flag in flags) yield return Tuple.Create(o.Key, new Point(o.X, o.Y), flag, o.Signal);
            }
            foreach (var t in Story.TakenOriginals()) yield return t;
            foreach (var t in Layout.Things.Where(t => !WorldStory.Kinds.ContainsKey(t.Name) && t.Set["sets"] != ""))
            {
                BuiltRoom m;
                if (!Rooms.TryGetValue(KeyOf(t.Room), out m)) continue;
                foreach (var put in m.Things.Where(q => q.Key == t && q.Value > 0)) yield return Tuple.Create(m.Key, new Point(t.X, t.Y), put.Value, t.Set["sets"]);
            }
        }

        void PlaceThings()
        {
            Story.FlagItems();
            var count = new Dictionary<string, int>();
            foreach (var t in Layout.Things.Where(t => !WorldStory.Kinds.ContainsKey(t.Name)))
            {
                int key = KeyOf(t.Room);
                BuiltRoom m;
                if (!Rooms.TryGetValue(key, out m) || t.X < 0 || t.Y < 0 || t.X >= m.W || t.Y >= m.H) { Notes.Add(At(key, t.X, t.Y) + ": " + t.Name + " is left out, because it is outside the rooms."); continue; }
                bool enemy = WorldTables.Enemies.ContainsKey(t.Name), item = WorldTables.Items.ContainsKey(t.Name);
                if (!enemy && !item && !WorldTables.Objects.ContainsKey(t.Name) && !Story.Bag.ContainsKey(t.Name)) { Notes.Add(At(key, t.X, t.Y) + ": " + t.Name + " is left out, because the game doesn't know it."); continue; }
                int n;
                count.TryGetValue(key + (enemy ? "E" : "O"), out n);
                count[key + (enemy ? "E" : "O")] = ++n;
                if (n > (enemy ? MostEnemies : MostObjects)) { Notes.Add(At(key, t.X, t.Y) + ": " + t.Name + " is left out, because the room is full."); continue; }
                int flag = item ? Groups.Free(key, t.X, t.Y, ChestGroups.Item) : 0;
                if (flag < 0) { Notes.Add(At(key, t.X, t.Y) + ": " + t.Name + " is left out, because its chest group is full."); continue; }
                m.Things.Add(new KeyValuePair<WorldLayout.PlacedThing, int>(t, flag));
            }
        }

        /// <summary>The 16 bytes of an enemy or object, as the game keeps them. Time is 1 if it is only there by day, and 2 only by night.</summary>
        public static byte[] Entity(BuiltRoom m, WorldLayout.PlacedThing t, int flag, int time, out bool enemy)
        {
            int kind = 0, form = 0;
            long b = 0, c = 0;
            int[] row;
            enemy = WorldTables.Enemies.TryGetValue(t.Name, out row);
            if (enemy)
            {
                kind = row[0];
                form = row[1];
                if (row[2] == 1)
                {
                    int left = Math.Max(t.X - Roam, 1), top = Math.Max(t.Y - Roam, 1);
                    int wide = Math.Min(t.X + Roam, m.W - 2) - left + 1, high = Math.Min(t.Y + Roam, m.H - 2) - top + 1;
                    b = (long)high * 2 << 24 | (long)wide * 2 << 16;
                    c = (long)top * 16 << 16 | (long)left * 16;
                }
            }
            else if (WorldTables.Objects.TryGetValue(t.Name, out row)) { kind = row[0]; form = row[1]; }
            else if (GamePack.Bag.ContainsKey(t.Name) || WorldLayout.ItemNumber(t.Name) != 0) { kind = 6; form = 4; b = WorldLayout.ItemNumber(t.Name); }
            else { form = WorldTables.Items[t.Name]; b = 0x400 | WorldStory.Amount(t.Name); c = (long)flag << 16; }
            var o = new Bytes();
            o.U8((enemy ? 3 : 6) | time << 6, 0xF, kind, form);
            o.U32((uint)b);
            o.U16(t.X * 16 + 8, t.Y * 16 + 8);
            o.U32((uint)c);
            return o.ToArray();
        }

        /// <summary>What the tiles of walls do that rise down the screen, or to the left or right. Link gets off those at another side.</summary>
        static readonly int[] RisesElsewhere = { 43, 44, 45, 65, 66, 67 };

        void ClimbWalls()
        {
            foreach (var climb in Layout.Climb)
            {
                BuiltRoom own;
                int key = KeyOf(climb.Key);
                if (!Rooms.TryGetValue(key, out own)) continue;
                foreach (var m in own.Views)
                {
                    int floor = Floor(m), stuck = 0;
                    Func<Point, bool> open = t => BlocksTile(m.Area, m.Room, floor, (floor == 2 ? m.Bg2 : m.Bg1)[t.Y * m.W + t.X]) == 0;
                    var marked = new HashSet<Point>(climb.Value.Where(t => t.X >= 0 && t.Y >= 0 && t.X < m.W && t.Y < m.H));
                    if (own.Phases.Count > 0) marked.RemoveWhere(t => open(t)); // only where this drawing has a wall
                    foreach (var t in marked.Where(t => !marked.Contains(new Point(t.X, t.Y - 1))).OrderBy(t => t.X).ThenBy(t => t.Y))
                    {
                        int n = 1;
                        while (marked.Contains(new Point(t.X, t.Y + n))) n++;
                        bool top = t.Y > 0 && open(new Point(t.X, t.Y - 1));
                        int tile = (floor == 2 ? m.Bg2 : m.Bg1)[t.Y * m.W + t.X];
                        var types = Types(m.Area, m.Room, floor);
                        int act = types != null && tile < types.Length && types[tile] < 1396 ? rom[TileActs + types[tile]] : 0;
                        if (!top && Array.IndexOf(RisesElsewhere, act) < 0) stuck++;
                        own.Climb.Add(new[] { floor == 2 ? 1 : 2, t.X, t.Y, n, top ? 1 : 0, own.Phases.Count > 0 ? m.Bit : 0 });
                    }
                    if (stuck > 0 && m == own) Notes.Add(name(key) + ": " + stuck + " climbable columns have no open ground at the top, so Link can only climb back down.");
                }
            }
        }

        // ---- crossing between rooms

        void Link()
        {
            foreach (var r in Layout.Rooms)
            {
                BuiltRoom m;
                if (!Rooms.TryGetValue(KeyOf(r.Id), out m)) continue;
                r.W = m.W;
                r.H = m.H;
            }
            WorldDungeons.FinishExits(this, (k, x, y) => Open(k, x, y));
            FindJoins();
            FindDoors();
            if (Layout.CapRoom == null) return;
            int key = KeyOf(Layout.CapId);
            var spot = Nearest(key, Layout.CapX, Layout.CapY);
            if (spot == null) { Notes.Add("The hat is left out, because there is no open ground there. Link starts with it."); return; }
            Cap = new[] { key >> 8, key & 0xFF, spot.Value.X * 16 + 8, spot.Value.Y * 16 + 8 };
        }

        /// <summary>The tile itself, or open ground up to three tiles away: the game's own doors are solid tiles.</summary>
        Point? Nearest(int key, int x, int y) { return Nearest(key, x, y, 0); }

        Point? Nearest(int key, int x, int y, params int[] views)
        {
            var near = new List<int[]>();
            for (int i = -3; i <= 3; i++)
                for (int j = -3; j <= 3; j++)
                    if (Math.Abs(i) + Math.Abs(j) <= 3 && views.All(v => Open(key, x + i, y + j, v))) near.Add(new[] { Math.Abs(i) + Math.Abs(j), j < 0 ? 1 : 0, Math.Abs(i), x + i, y + j });
            var best = Least(near);
            return best == null ? (Point?)null : new Point(best[3], best[4]);
        }

        /// <summary>One end of an entrance: its tile, and where Link comes out if that is not the tile itself. Bits are the phases that it is in, or 0 for all.</summary>
        class End { public Point At; public Point? Front; public int Face, View, Bits; }

        /// <summary>The drawings that have this end of an entrance. Without a phase of its own, an end on a tile that only some drawings have as open
        /// ground is only there in those.</summary>
        int[] InPhases(int key, int x, int y, int phase)
        {
            var all = Rooms[key].Views.ToList();
            var chosen = all.Count > 1 ? Enumerable.Range(0, all.Count).Where(i => all[i].Phase == phase).ToArray() : new int[0];
            if (chosen.Length == 0) chosen = Enumerable.Range(0, all.Count).Where(i => Open(key, x, y, i)).ToArray();
            return chosen.Length == 0 ? Enumerable.Range(0, all.Count).ToArray() : chosen;
        }

        /// <summary>Open ground in all of these drawings, or at least in the first of them.</summary>
        Point? NearIn(int key, int x, int y, int[] views) { return Nearest(key, x, y, views) ?? Nearest(key, x, y, views[0]); }

        End EndOf(int number, int key, int x, int y, bool ring, int phase)
        {
            var views = InPhases(key, x, y, phase);
            var room = Rooms[key];
            int bits = views.Length == room.Phases.Count + 1 ? 0 : views.Sum(i => room.View(i).Bit);
            var wall = ring || Open(key, x, y, views[0]) ? null : Least(room.View(views[0]).Walls.Where(q => Math.Abs(q[0] - x) <= 1 && Math.Abs(q[1] - y) <= 1)
                .Select(q => new[] { Math.Abs(q[0] - x) + Math.Abs(q[1] - y) }.Concat(q).ToArray()));
            if (wall != null) // the way in stays on the wall, and Link comes out in front of it
            {
                int wx = wall[1], wy = wall[2], dx = wall[5], dy = wall[6];
                var front = wall[7] == 1 ? new Point(wx + dx, wy + dy) : NearIn(key, wx + dx, wy + dy, views);
                if (front != null) return new End { At = new Point(wx, wy), Front = front, Face = dy == 1 ? 4 : dy == -1 ? 0 : dx == -1 ? 6 : 2, View = views[0], Bits = bits };
            }
            var spot = NearIn(key, x, y, views);
            if (spot == null) { Notes.Add("Entrance " + number + " is left out, because there is no open ground near its end in " + name(key) + "."); return null; }
            return new End { At = spot.Value, View = views[0], Bits = bits };
        }

        void FindDoors()
        {
            var taken = new Dictionary<string, List<int>>(); // the phases of what is on a tile already
            for (int i = 0; i < Layout.Doors.Count; i++)
            {
                var d = Layout.Doors[i];
                int a = KeyOf(d.From), b = KeyOf(d.To);
                if (!Rooms.ContainsKey(a) || !Rooms.ContainsKey(b)) { Notes.Add("Entrance " + (i + 1) + " is left out, because one of its rooms is not in the game."); continue; }
                End from = EndOf(i + 1, a, d.FromX, d.FromY, d.Ring, d.Phase), to = EndOf(i + 1, b, d.ToX, d.ToY, d.Ring, d.ToPhase);
                if (from == null || to == null) continue;
                // Between two rooms that stayed as they were, the original exit does it.
                if (d.Ring || !WorldDungeons.Covers(Rooms, a, d.FromX, d.FromY, b)) Way(taken, d, i + 1, a, from, b, to);
                if (d.TwoWay && (d.Ring || !WorldDungeons.Covers(Rooms, b, d.ToX, d.ToY, a))) Way(taken, d, i + 1, b, to, a, from);
            }
        }

        void Way(Dictionary<string, List<int>> taken, WorldLayout.Door d, int number, int k, End from, int to, End end)
        {
            List<int> others;
            var place = k + " " + from.At.X + " " + from.At.Y;
            if (!taken.TryGetValue(place, out others)) taken[place] = others = new List<int>();
            if (others.Any(o => o == 0 || from.Bits == 0 || (o & from.Bits) != 0)) { Notes.Add("Entrance " + number + " is left out in " + name(k) + ", because another entrance is on the same tile."); return; }
            others.Add(from.Bits);
            int x = from.At.X * 16 + 8, y = from.At.Y * 16 + 8, tx = end.At.X, ty = end.At.Y;
            if (d.Ring)
            {
                Rings.Add(new[] { k >> 8, k & 0xFF, x, y, to >> 8, to & 0xFF, tx * 16 + 8, ty * 16 + 8, from.Bits, end.Bits });
                if (!d.TwoWay) Rings.Add(new[] { to >> 8, to & 0xFF, tx * 16 + 8, ty * 16 + 8, 0, 0, 0, 0, end.Bits, 0 }); // the far end only sets Link down
                return;
            }
            var m = Rooms[to];
            int face = 4;
            var edge = Least(new[] { new[] { ty, 4 }, new[] { m.H - 1 - ty, 0 }, new[] { m.W - 1 - tx, 6 }, new[] { tx, 2 } });
            if (end.Front != null) { tx = end.Front.Value.X; ty = end.Front.Value.Y; face = end.Face; }
            else if (edge[0] <= 2) face = Open(to, tx, ty, end.View) ? edge[1] : 4; // beside the edge, look into the room
            else // face the way out: down, up, left or right
                foreach (var w in new[] { new[] { 4, 0, 1 }, new[] { 0, 0, -1 }, new[] { 6, -1, 0 }, new[] { 2, 1, 0 } })
                    if (Open(to, tx + w[1], ty + w[2], end.View)) { face = w[0]; break; }
            Doors.Add(new[] { k >> 8, k & 0xFF, to >> 8, to & 0xFF, x, y, tx * 16 + 8, ty * 16 + 8, face, from.Bits, end.Bits });
        }

        /// <summary>Where it is open from and up to where, for each stretch. The end is not in it.</summary>
        static List<Point> Stretches(int lo, int hi, Func<int, bool> open)
        {
            var found = new List<Point>();
            for (int i = lo, from = None; i <= hi; i++)
            {
                bool on = i < hi && open(i);
                if (on && from == None) from = i;
                if (on || from == None) continue;
                found.Add(new Point(from, i));
                from = None;
            }
            return found;
        }

        /// <summary>The parts of each shared edge that are open ground on both sides.</summary>
        void FindJoins()
        {
            var placed = Layout.Rooms.Where(r => Rooms.ContainsKey(KeyOf(r.Id))).ToList();
            foreach (var a in placed)
                foreach (var b in placed)
                {
                    if (a == b) continue;
                    bool east = a.X + a.W == b.X, south = !east && a.Y + a.H == b.Y;
                    if (!east && !south || Layout.Closed.Contains(WorldLayout.PairKey(a, b))) continue;
                    int lo = east ? Math.Max(a.Y, b.Y) : Math.Max(a.X, b.X), hi = east ? Math.Min(a.Y + a.H, b.Y + b.H) : Math.Min(a.X + a.W, b.X + b.W);
                    int a0 = east ? a.Y : a.X, b0 = east ? b.Y : b.X, back = (east ? a.W : a.H) * 16 - 8, ka = KeyOf(a.Id), kb = KeyOf(b.Id);
                    if (hi <= lo || WorldDungeons.SideBySide(Rooms[ka], Rooms[kb], b.X - a.X, b.Y - a.Y)) continue;
                    // For each phase of the one with each of the other.
                    BuiltRoom ma = Rooms[ka], mb = Rooms[kb];
                    var pairs = (from p in Enumerable.Range(0, ma.Phases.Count + 1) from q in Enumerable.Range(0, mb.Phases.Count + 1) select new
                    {
                        A = ma.Phases.Count > 0 ? ma.View(p).Bit : 0, B = mb.Phases.Count > 0 ? mb.View(q).Bit : 0,
                        Runs = Stretches(lo, hi, i => east ? Open(ka, a.W - 1, i - a0, p) && Open(kb, 0, i - b0, q) : Open(ka, i - a0, a.H - 1, p) && Open(kb, i - b0, 0, q))
                    }).ToList();
                    if (pairs.All(p => p.Runs.SequenceEqual(pairs[0].Runs))) pairs = new[] { new { A = 0, B = 0, Runs = pairs[0].Runs } }.ToList();
                    bool any = pairs.Any(p => p.Runs.Count > 0);
                    foreach (var p in pairs)
                        foreach (var run in p.Runs)
                        {
                            Joins.Add(new[] { ka >> 8, ka & 0xFF, east ? 1 : 2, kb >> 8, kb & 0xFF, (run.X - a0) * 16, (run.Y - a0) * 16, (a0 - b0) * 16, 8, p.A, p.B });
                            Joins.Add(new[] { kb >> 8, kb & 0xFF, east ? 3 : 0, ka >> 8, ka & 0xFF, (run.X - b0) * 16, (run.Y - b0) * 16, (b0 - a0) * 16, back, p.B, p.A });
                        }
                    if (!any) Notes.Add(name(ka) + " and " + name(kb) + " touch, but no spot is open ground on both sides, so you can't cross.");
                }
        }
    }

    /// <summary>Puts numbers in a row the way the game reads them.</summary>
    class Bytes
    {
        readonly MemoryStream s = new MemoryStream();
        public int Length { get { return (int)s.Length; } }
        public void U8(params int[] v) { foreach (int n in v) s.WriteByte((byte)n); }
        public void U16(params int[] v) { foreach (int n in v) { s.WriteByte((byte)n); s.WriteByte((byte)(n >> 8)); } }
        public void U32(params uint[] v) { foreach (uint n in v) s.Write(BitConverter.GetBytes(n), 0, 4); }
        public void Raw(byte[] v) { s.Write(v, 0, v.Length); }
        public void Align(int n = 4) { while (s.Length % n != 0) s.WriteByte(0); }
        public byte[] ToArray() { return s.ToArray(); }
    }
}
