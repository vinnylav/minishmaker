using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using MinishMaker.Utilities;

namespace MinishMaker.Core
{
    /// <summary>
    /// The tiles of two areas together, for the rooms of one of them. It is kept as one file in that area's folder and then stands in
    /// for what the ROM has: pictures, colors, tiles and what they do. The editor, World builds and Play all read that same file.
    /// tools/hack/mixed.py in the game's source reads it too, so change the format in both.
    ///
    /// The game shows the bottom layer from the first 1024 small pictures of 8 by 8 pixels and the top layer from the last 1024 of 1536, so
    /// 512 are shared, and there are 13 rows of 15 colors. What the area already has keeps its number and its look. The other area's tiles
    /// get numbers that were empty.
    /// </summary>
    public class MixedTiles
    {
        public const string FileName = "mixedTilesDat.bin"; // "Dat.bin" is what packing a world looks for
        public const int Tiles = 0x800, Pictures = 1536, Half = 512;
        /// <summary>In Origin: a new tile from "Make a tile".</summary>
        public const int MadeHere = 0x4000;
        const int Version = 1, OneRoom = 2, UnusedType = 0x3B4;
        const int LavaRow = 11; // the game's own lava animation changes this row of colors

        public int Area, From;
        /// <summary>The only room of the area that has these tiles, or -1 for all of its rooms. Rooms of one area can have different colors.</summary>
        public int Room = -1;
        /// <summary>The parts of the game's own list of moving pictures that still fit.</summary>
        public ushort[] Moving = new ushort[0];
        public ushort[] Colors = new ushort[256];
        public byte[] Picture = new byte[Pictures * 32];
        // By layer: 0 is the top one, 1 the bottom one.
        public ushort[][] Parts = { new ushort[Tiles * 4], new ushort[Tiles * 4] }, Types = { new ushort[Tiles], new ushort[Tiles] };
        /// <summary>For a tile from the other area its number there + 1, and 0x1000 more if it was on the top layer there. Else 0.</summary>
        public ushort[][] Origin = { new ushort[Tiles], new ushort[Tiles] };
        /// <summary>For an added top tile that blocks or hurts: the bottom tile that does the same, to be put under it.</summary>
        public ushort[] Under = new ushort[Tiles];
        /// <summary>
        /// In the Gleerok room the top layer is a whole floor that Link walks on. For an added bottom tile: the top tile that shows nothing
        /// and does the same, to be put over it, so that the tile can be seen and Link still walks up there. Else 0.
        /// </summary>
        public ushort[] Over = new ushort[Tiles];

        /// <summary>What did not fit, in words. Only known right after it was made.</summary>
        public List<string> Report = new List<string>();

        // ---- the file

        public static string PathIn(string project, int area) { return Path.Combine(project, "Areas", "Area " + StringUtil.AsStringHex2(area), FileName); }

        /// <summary>The mix of an area, or null. An unreadable file counts as none, so that the room still opens.</summary>
        public static MixedTiles Load(string project, int area)
        {
            var path = PathIn(project, area);
            if (!File.Exists(path)) return null;
            try { return Read(File.ReadAllBytes(path)); }
            catch (InvalidDataException) { return null; }
            catch (IOException) { return null; }
        }

        public static MixedTiles Read(byte[] file)
        {
            var m = new MixedTiles();
            try
            {
                using (var r = new BinaryReader(new MemoryStream(file)))
                {
                    bool ours = r.ReadUInt32() == 0x5458494D;
                    int version = r.ReadUInt16(); // a file for one room has its number as well
                    if (!ours || version != Version && version != OneRoom) throw new InvalidDataException("These tiles are from another version.");
                    m.Area = r.ReadByte();
                    m.From = r.ReadByte();
                    if (version == OneRoom) m.Room = r.ReadUInt16();
                    var moving = Enumerable.Range(0, 12).Select(i => r.ReadUInt16()).ToArray();
                    m.Moving = moving.TakeWhile(n => n != 0xFFFF).ToArray();
                    m.Colors = Shorts(r, 256);
                    m.Picture = r.ReadBytes(Pictures * 32);
                    foreach (int layer in new[] { 1, 0 }) { m.Parts[layer] = Shorts(r, Tiles * 4); m.Types[layer] = Shorts(r, Tiles); m.Origin[layer] = Shorts(r, Tiles); }
                    m.Under = Shorts(r, Tiles);
                    m.Over = Shorts(r, Tiles);
                }
            }
            catch (EndOfStreamException) { throw new InvalidDataException("The file with the mixed tiles is cut short."); }
            if (m.Picture.Length != Pictures * 32) throw new InvalidDataException("The file with the mixed tiles is cut short.");
            return m;
        }

        public byte[] ToFile()
        {
            var s = new MemoryStream();
            using (var w = new BinaryWriter(s))
            {
                w.Write(0x5458494D); // "MIXT"
                w.Write((ushort)(Room < 0 ? Version : OneRoom));
                w.Write((byte)Area);
                w.Write((byte)From);
                if (Room >= 0) w.Write((ushort)Room);
                for (int i = 0; i < 12; i++) w.Write(i < Moving.Length && i < 11 ? Moving[i] : (ushort)0xFFFF);
                foreach (var c in Colors) w.Write(c);
                w.Write(Picture);
                foreach (int layer in new[] { 1, 0 })
                    foreach (var list in new[] { Parts[layer], Types[layer], Origin[layer] })
                        foreach (var v in list) w.Write(v);
                foreach (var v in Under) w.Write(v);
                foreach (var v in Over) w.Write(v);
            }
            return s.ToArray();
        }

        public bool IsFor(int room) { return Room < 0 || Room == room; }

        static ushort[] Shorts(BinaryReader r, int count) { return Enumerable.Range(0, count).Select(i => r.ReadUInt16()).ToArray(); }

        public static byte[] Bytes(ushort[] of) { var b = new byte[of.Length * 2]; Buffer.BlockCopy(of, 0, b, 0, b.Length); return b; }

        public Color[] Palette(Color[] first)
        {
            var all = (Color[])first.Clone();
            for (int i = 32; i < 240; i++) all[i] = Color.FromArgb((Colors[i] & 31) << 3, (Colors[i] >> 5 & 31) << 3, (Colors[i] >> 10 & 31) << 3);
            return all;
        }

        // ---- making it

        /// <summary>A block of tiles in a list of 16 to a row.</summary>
        class Block
        {
            public int Layer, First, Wide, High;
            public Block(int layer, int first, int wide, int high) { Layer = layer; First = first; Wide = wide; High = high; }
        }

        class Part
        {
            public string Name;
            public int To; // the layer to put it on
            public Block[] Blocks;
            public Part(string name, int to, params Block[] blocks) { Name = name; To = to; Blocks = blocks; }
        }

        class Pair
        {
            public int Area, From, Room = -1;
            public int[] Moving;
            public bool Lava, Lid;
            /// <summary>Small leftovers of a block may go anywhere, and doors stay open: under a top tile goes what the other area has under it.</summary>
            public bool Loose;
            /// <summary>Colors of the other area that change, from and to, as red, green, blue.</summary>
            public int[][] Recolor = new int[0][];
            public string Never;
            public Part[] Parts;
        }

        const int Top = 0, Bottom = 1;
        static Block B(int first, int wide, int high) { return new Block(Bottom, first, wide, high); }
        static Block T(int first, int wide, int high) { return new Block(Top, first, wide, high); }

        // The most useful parts come first, because the room for pictures runs out. Link's head reaches over the tile above him, and the top
        // layer would hide it, so what he walks along goes on the bottom layer, and what lies further out goes on the top one.
        // "Own" stands for the area's own tiles that its original room never uses.
        const string Own = "own";
        static readonly Pair[] Pairs =
        {
            new Pair
            {
                Area = 0x10, From = 0x51, Moving = new int[0], Lava = true, Never = "stairs, blocks, pots and the brown pit", Parts = new[]
                {
                    new Part("cave floor", Bottom, B(0x00E, 2, 1), B(0x04E, 2, 1)),
                    new Part("cave walls", Bottom, B(0x110, 12, 2), B(0x138, 4, 2), B(0x158, 6, 4), B(0x1A4, 12, 2)),
                    new Part("lava", Bottom, B(0x5B0, 12, 2), B(0x5F0, 3, 4)),
                    new Part(Own, Bottom),
                    new Part("cracks in the floor", Bottom, B(0x4B0, 3, 4)),
                    new Part("edges of the lava", Top, T(0x3E0, 8, 8)),
                    new Part("more cave walls", Top, T(0x1C4, 8, 2), T(0x202, 4, 4), T(0x20A, 4, 4)),
                    new Part("high cave walls", Top, T(0x240, 8, 18)),
                }
            },
            new Pair
            {
                Area = 0x51, From = 0x10, Moving = new[] { 20, 24, 25, 27, 0 }, Lava = true, Lid = true, Parts = new[]
                {
                    new Part(Own, Bottom),
                    new Part(Own, Top),
                    new Part("ground", Bottom, B(0x00B, 5, 1), B(0x490, 8, 7), B(0x4B8, 8, 3)),
                    new Part("ledges and stairs", Bottom, B(0x020, 16, 7), B(0x300, 13, 2), B(0x320, 6, 4)),
                    new Part("rock walls", Bottom, B(0x243, 13, 4), B(0x280, 16, 7)),
                    new Part("dark walls", Bottom, B(0x3A4, 3, 4), B(0x3E0, 7, 2), B(0x400, 3, 7)),
                    new Part("door arches", Top, T(0x010, 16, 4)),
                    new Part("big boulders", Top, B(0x0E0, 6, 20), B(0x0E6, 10, 12), B(0x1A6, 1, 2), B(0x1EE, 2, 2), B(0x208, 5, 2), B(0x20E, 2, 2), B(0x22E, 2, 1)),
                    new Part("rubble", Bottom, B(0x38C, 4, 3), B(0x3A2, 2, 2), B(0x3DE, 2, 5)),
                    new Part("carts", Bottom, B(0x348, 7, 3), B(0x445, 5, 3)),
                    new Part("workbench", Bottom, B(0x3A7, 5, 4)),
                    new Part("furnace and doors", Bottom, B(0x3E8, 6, 8)),
                }
            },
            // The Mt. Crenel fairy's fountain. The raised grass of Deepwood goes on the bottom layer too, so that Link just walks up there.
            new Pair
            {
                Area = 0x29, Room = 2, From = 0x48, Moving = new[] { 21, 22, 23 }, Loose = true, Never = "the big pit",
                Recolor = new[] { new[] { 16, 18, 13, 13, 14, 9 } }, // the floor gets the color of the fountain's floor
                Parts = new[]
                {
                    new Part(Own, Bottom),
                    new Part(Own, Top),
                    new Part("floor", Bottom, B(0x00E, 2, 1), B(0x4B0, 16, 15)),
                    new Part("sand", Bottom, B(0x020, 8, 1)),
                    new Part("bridge", Bottom, B(0x02D, 3, 1)),
                    new Part("pots, blocks, switches and statues", Bottom, B(0x010, 16, 2), B(0x030, 8, 1), B(0x038, 2, 2), B(0x03A, 2, 2), B(0x03C, 2, 2), B(0x05C, 2, 2), B(0x068, 2, 3)),
                    new Part("walls and stairs", Bottom, B(0x110, 16, 20)),
                    new Part("more walls", Bottom, B(0x5BB, 5, 4), B(0x5F0, 16, 11)),
                    new Part("water", Bottom, B(0x330, 16, 12)),
                    new Part("doorways", Bottom, B(0x0C0, 16, 4), B(0x260, 16, 12)),
                    new Part("door arches", Top, T(0x2A0, 16, 8)),
                    new Part("shores between deep and shallow water", Bottom, B(0x6C0, 16, 11)),
                    new Part("posts and low walls", Bottom, B(0x400, 16, 9)),
                    new Part("holes and steps in the floor", Bottom, B(0x050, 4, 4), B(0x090, 14, 3)),
                    new Part("raised grass", Bottom, T(0x400, 16, 9)),
                    new Part("big leaves", Top, T(0x5B0, 16, 15)),
                }
            },
        };

        /// <summary>The area whose tiles can be added to this one, or -1. With a room: to that room.</summary>
        public static int PartnerOf(int area, int room = -1)
        {
            var p = Pairs.FirstOrDefault(q => q.Area == area && (room < 0 || q.Room < 0 || q.Room == room));
            return p == null ? -1 : p.From;
        }

        /// <summary>The only room of this area that can have mixed tiles, or -1 when all of them can.</summary>
        public static int OnlyRoomOf(int area)
        {
            var p = Pairs.FirstOrDefault(q => q.Area == area);
            return p == null ? -1 : p.Room;
        }

        /// <summary>What one area loads, with all its parts as plain numbers.</summary>
        class Source
        {
            public ushort[][] Parts = new ushort[2][], Types = new ushort[2][];
            public byte[] Picture = new byte[Pictures * 32];
            public ushort[] Colors = new ushort[256];

            public Source(Room room)
            {
                for (int k = 0; k < 3; k++) Buffer.BlockCopy(room.tileSet.GetTileSetData((TileSet.TileSetDataType)k), 0, Picture, k * 0x4000, 0x4000);
                for (int i = 0; i < 256; i++) { var c = room.palettes[i]; Colors[i] = (ushort)(c.R >> 3 | c.G >> 3 << 5 | c.B >> 3 << 10); }
                for (int layer = 0; layer < 2; layer++)
                {
                    Parts[layer] = new ushort[Tiles * 4];
                    Types[layer] = Enumerable.Repeat((ushort)0xFFFF, Tiles).ToArray();
                    for (int t = 0; t < Tiles; t++)
                    {
                        byte[] type = null, look = room.GetMetaTileData(ref type, t, layer + 1);
                        if (look == null || type == null) continue;
                        Buffer.BlockCopy(look, 0, Parts[layer], t * 8, 8);
                        Types[layer][t] = (ushort)(type[0] | type[1] << 8);
                    }
                }
            }

            public int Pic(int layer, int part) { return (part & 0x3FF) + (layer == Top ? Half : 0); }
            public byte[] Pixels(int pic)
            {
                var p = new byte[64];
                for (int i = 0; i < 64; i++) p[i] = (byte)(Picture[pic * 32 + i / 2] >> i % 2 * 4 & 15);
                return p;
            }

            /// <summary>Tiles that show nothing or only what the ROM fills its empty places with.</summary>
            public bool Empty(int layer, int tile)
            {
                if (Types[layer][tile] == 0xFFFF) return true;
                for (int q = 0; q < 4; q++)
                {
                    int part = Parts[layer][tile * 4 + q], row = part >> 12;
                    if (row < 2 || row == 15) continue;
                    var p = Pixels(Pic(layer, part));
                    if (p.All(c => c == 0) || p.All(c => c == 0 || Pink(Colors[row * 16 + c]))) continue;
                    // The rows of stripes that fill the empty places are two pixels of one color over and over.
                    if (Types[layer][tile] == UnusedType && Parts[layer][tile * 4] == Parts[layer][tile * 4 + 1] && Parts[layer][tile * 4] == Parts[layer][tile * 4 + 2]
                        && Parts[layer][tile * 4] == Parts[layer][tile * 4 + 3] && p.Distinct().Count() <= 2 && p.Contains((byte)0)) continue;
                    return false;
                }
                return true;
            }

            /// <summary>Tiles that show only the game's notes to itself, in the colors of the text boxes.</summary>
            public bool OnlyText(int layer, int tile)
            {
                return Enumerable.Range(0, 4).Select(q => (int)Parts[layer][tile * 4 + q]).All(p => p >> 12 < 2 || p >> 12 == 15 || Pixels(Pic(layer, p)).All(c => c == 0));
            }

            static bool Pink(ushort c) { return c == 0x7C1F; }
        }

        /// <summary>A picture that is the same however it is flipped, and how this one was.</summary>
        static string Same(byte[] p, out int flip)
        {
            string best = null;
            flip = 0;
            for (int f = 0; f < 4; f++)
            {
                var c = new char[64];
                for (int i = 0; i < 64; i++) c[i] = (char)p[((f & 2) != 0 ? 7 - i / 8 : i / 8) * 8 + ((f & 1) != 0 ? 7 - i % 8 : i % 8)];
                var s = new string(c);
                if (best == null || string.CompareOrdinal(s, best) < 0) { best = s; flip = f; }
            }
            return best;
        }

        /// <summary>Keeps count of which pictures each layer needs, and whether they still fit.</summary>
        class Space
        {
            public readonly HashSet<string>[] Needs = { new HashSet<string>(), new HashSet<string>() };
            public readonly int[] Free = { Half, Half, Half };
            int both;

            public bool Add(int layer, IEnumerable<string> pictures)
            {
                var added = pictures.Distinct().Where(p => !Needs[layer].Contains(p)).ToList();
                int nowBoth = both + added.Count(Needs[1 - layer].Contains);
                int top = Needs[Top].Count + (layer == Top ? added.Count : 0), bottom = Needs[Bottom].Count + (layer == Bottom ? added.Count : 0);
                if (!Fits(bottom - nowBoth, top - nowBoth, nowBoth)) return false;
                Needs[layer].UnionWith(added);
                both = nowBoth;
                return true;
            }

            // A picture for both layers goes to the shared part, or twice into the others while they have room.
            bool Fits(int bottom, int top, int shared)
            {
                int twice = Math.Max(0, Math.Min(shared, Math.Min(Free[0] - bottom, Free[2] - top)));
                return Math.Max(0, bottom + twice - Free[0]) + Math.Max(0, top + twice - Free[2]) + shared - twice <= Free[1];
            }

            /// <summary>Gives every picture its place: by layer, the number that a tile's part has.</summary>
            public Dictionary<string, int>[] Place(byte[] picture, HashSet<int> taken)
            {
                var free = Enumerable.Range(0, 3).Select(k => new Queue<int>(Enumerable.Range(k * Half, Half).Where(n => !taken.Contains(n)))).ToArray();
                var at = new[] { new Dictionary<string, int>(), new Dictionary<string, int>() };
                Action<string, int, int[]> put = (p, block, layers) =>
                {
                    int n = free[block].Dequeue();
                    for (int i = 0; i < 64; i++) picture[n * 32 + i / 2] |= (byte)(p[i] << i % 2 * 4);
                    foreach (int layer in layers) at[layer][p] = layer == Top ? n - Half : n;
                };
                var shared = Needs[Top].Where(Needs[Bottom].Contains).OrderBy(p => p, StringComparer.Ordinal).ToList();
                var bottom = Needs[Bottom].Where(p => !Needs[Top].Contains(p)).OrderBy(p => p, StringComparer.Ordinal).ToList();
                var top = Needs[Top].Where(p => !Needs[Bottom].Contains(p)).OrderBy(p => p, StringComparer.Ordinal).ToList();
                int twice = Math.Max(0, Math.Min(shared.Count, Math.Min(free[0].Count - bottom.Count, free[2].Count - top.Count)));
                foreach (var p in shared.Take(twice)) { put(p, 0, new[] { Bottom }); put(p, 2, new[] { Top }); }
                foreach (var p in shared.Skip(twice)) put(p, 1, new[] { Top, Bottom });
                foreach (var p in bottom) put(p, free[0].Count > 0 ? 0 : 1, new[] { Bottom });
                foreach (var p in top) put(p, free[2].Count > 0 ? 2 : 1, new[] { Top });
                return at;
            }
        }

        /// <summary>The colors: which places are in use, and where a color of the other area went.</summary>
        class Rows
        {
            public readonly ushort[] Colors = new ushort[256];
            public readonly bool[] Used = new bool[256];
            public int Closed = -1; // the lava's row, which the game overwrites

            int[] Fit(Dictionary<int, ushort> colors, int row, bool same)
            {
                var to = new int[16];
                var now = Enumerable.Range(0, 16).Select(i => Used[row * 16 + i]).ToArray();
                now[0] = true;
                foreach (var c in colors)
                {
                    int found = Enumerable.Range(1, 15).Where(i => Used[row * 16 + i] && Colors[row * 16 + i] == c.Value).DefaultIfEmpty(0).First();
                    if (found == 0) found = !now[c.Key] ? c.Key : same ? 0 : Array.IndexOf(now, false);
                    if (found <= 0) return null;
                    now[found] = true;
                    to[c.Key] = found;
                }
                return to;
            }

            /// <summary>Finds a row for these colors (by their old place). Returns the row and the new place of each, or null.</summary>
            public Tuple<int, int[]> Put(Dictionary<int, ushort> colors, bool emptyRow, int wanted = -1)
            {
                Tuple<int, int[]> best = null;
                int least = int.MaxValue;
                foreach (int row in wanted >= 0 ? new[] { wanted } : Enumerable.Range(2, 13).ToArray())
                {
                    int used = Enumerable.Range(1, 15).Count(i => Used[row * 16 + i]);
                    if (emptyRow && used > 0 || row == Closed && wanted < 0) continue;
                    var to = Fit(colors, row, false);
                    if (to == null) continue;
                    int cost = colors.Count(c => !Used[row * 16 + to[c.Key]]) * 32 + 15 - used; // the fullest row that needs the fewest new colors
                    if (cost >= least) continue;
                    least = cost;
                    best = Tuple.Create(row, to);
                }
                if (best == null) return null;
                foreach (var c in colors) { Colors[best.Item1 * 16 + best.Item2[c.Key]] = c.Value; Used[best.Item1 * 16 + best.Item2[c.Key]] = true; }
                return best;
            }
        }

        /// <summary>
        /// Makes the mix for a room's area. own and from are rooms without any mix. drawn says which tiles are in use in the project now, by layer:
        /// those keep their number and look whatever happens.
        /// </summary>
        public static MixedTiles Make(int area, Room own, Room from, HashSet<int>[] drawn)
        {
            var pair = Pairs.First(p => p.Area == area);
            var mine = new Source(own);
            var theirs = new Source(from);
            foreach (var c in pair.Recolor)
                for (int i = 32; i < 240; i++) if (theirs.Colors[i] == (c[0] | c[1] << 5 | c[2] << 10)) theirs.Colors[i] = (ushort)(c[3] | c[4] << 5 | c[5] << 10);
            var m = new MixedTiles { Area = area, From = pair.From, Room = pair.Room };
            var space = new Space();
            var rows = new Rows { Closed = pair.Lava ? LavaRow : -1 };
            var taken = new HashSet<int> { 0, Half }; // these stay empty, for places without a tile

            // The game copies the third row for its objects, and puts grass colors at the start of the second one.
            for (int i = 0; i < 16; i++) { rows.Colors[48 + i] = mine.Colors[48 + i]; rows.Used[48 + i] = true; }
            for (int i = 0; i < 5; i++) { rows.Colors[32 + i] = mine.Colors[32 + i]; rows.Used[32 + i] = true; }

            // Pictures that the game moves stay where they are.
            var moving = new[] { new Dictionary<int, int>(), new Dictionary<int, int>() }; // by whose they are: picture to its part of the list
            var places = new Dictionary<int, int[]>
            {
                { 20, new[] { 0x5400, 4 } }, { 24, new[] { 0x5600, 16 } }, { 25, new[] { 0x5800, 12 } }, { 27, new[] { 0x5A00, 16 } }, { 0, new[] { 0x2C00, 5 } },
                { 21, new[] { 0x5400, 4, 0x5B40, 6, 0x5720, 7 } }, { 22, new[] { 0x54C0, 19, 0x5800, 12 } }, { 23, new[] { 0x5980, 14 } }, // Deepwood's water
            };
            var keep = new[] { new HashSet<int>(), new HashSet<int>() };
            for (int layer = 0; layer < 2; layer++)
            {
                var first = new HashSet<int>();
                for (int t = 0; t < Tiles; t++)
                {
                    int type = mine.Types[layer][t];
                    bool looked = type < Tiles && first.Add(type) && type != UnusedType; // the game puts down the first tile of a type when it changes the ground
                    if (t == 0 || drawn[layer].Contains(t) || looked && !mine.Empty(layer, t)) keep[layer].Add(t);
                }
            }
            foreach (int n in pair.Moving)
            {
                int who = pair.Loose ? 1 : 0;
                var of = who == 0 ? mine : theirs;
                var pics = Enumerable.Range(0, places[n].Length / 2).SelectMany(k => Enumerable.Range(places[n][k * 2] / 32, places[n][k * 2 + 1])).ToList();
                if (!Enumerable.Range(0, 2).Any(layer => Enumerable.Range(1, Tiles - 1).Any(t => !of.Empty(layer, t) && Enumerable.Range(0, 4).Any(q => pics.Contains(of.Pic(layer, of.Parts[layer][t * 4 + q])))))) continue;
                m.Moving = m.Moving.Concat(new[] { (ushort)n }).ToArray();
                foreach (int i in pics) { moving[who][i] = n; taken.Add(i); Buffer.BlockCopy(of.Picture, i * 32, m.Picture, i * 32, 32); }
            }
            foreach (int t in taken) space.Free[t / Half]--;

            // Where the colors go. A row that many tiles share goes over as a whole, so that pictures used in several colors stay one picture.
            var homes = new[] { new Dictionary<int, Tuple<int, int[]>>(), new Dictionary<int, Tuple<int, int[]>>() };
            Func<Source, int, IEnumerable<int>, Dictionary<int, Dictionary<int, ushort>>> colorsOf = (s, layer, tiles) =>
            {
                var found = new Dictionary<int, Dictionary<int, ushort>>();
                foreach (int t in tiles)
                    for (int q = 0; q < 4; q++)
                    {
                        int part = s.Parts[layer][t * 4 + q], row = part >> 12;
                        if (row < 2 || row == 15) continue;
                        if (!found.ContainsKey(row)) found[row] = new Dictionary<int, ushort>();
                        foreach (byte c in s.Pixels(s.Pic(layer, part))) if (c > 0) found[row][c] = s.Colors[row * 16 + c];
                    }
                return found;
            };
            var ownTiles = Enumerable.Range(0, 2).Select(layer => Enumerable.Range(0, Tiles).Where(t => keep[layer].Contains(t) || !mine.Empty(layer, t)).ToList()).ToArray();
            var ownRows = Join(colorsOf(mine, Top, ownTiles[Top]), colorsOf(mine, Bottom, ownTiles[Bottom]));
            var theirTiles = new[] { new List<int>(), new List<int>() };
            foreach (var b in pair.Parts.SelectMany(p => p.Blocks)) theirTiles[b.Layer].AddRange(In(b).Where(t => !theirs.Empty(b.Layer, t)));
            var theirRows = Join(colorsOf(theirs, Top, theirTiles[Top]), colorsOf(theirs, Bottom, theirTiles[Bottom]));
            bool lavaFromThem = pair.Lava && pair.From == 0x51;
            // Pictures that move keep the places of their colors, and may use others of the row later on.
            foreach (int row in Enumerable.Range(0, 2).SelectMany(layer => theirTiles[layer].SelectMany(t => Enumerable.Range(0, 4).Select(q => (int)theirs.Parts[layer][t * 4 + q]).Where(p => moving[1].ContainsKey(theirs.Pic(layer, p))))).Select(p => p >> 12).Where(r => r >= 2 && r < 15).Distinct().ToList())
            {
                theirRows[row] = Enumerable.Range(1, 15).ToDictionary(c => c, c => theirs.Colors[row * 16 + c]);
                homes[1][row] = rows.Put(theirRows[row], true);
            }
            if (lavaFromThem) homes[1][LavaRow] = rows.Put(theirRows[LavaRow], true, LavaRow);
            foreach (var r in ownRows.OrderByDescending(r => r.Value.Count))
            {
                if (r.Value.Count == 0) { homes[0][r.Key] = Tuple.Create(r.Key, new int[16]); continue; }
                bool few = r.Value.Count <= 4;
                homes[0][r.Key] = (few ? rows.Put(r.Value, false) : pair.Loose ? rows.Put(r.Value, false, 2) : null) ?? // the first row has ten free places
                    (r.Key == LavaRow && lavaFromThem ? null : rows.Put(r.Value, false, r.Key)) ?? rows.Put(r.Value, true) ?? rows.Put(r.Value, false);
                if (homes[0][r.Key] == null) throw new InvalidOperationException("There are not enough colors for this area's own tiles.");
            }
            var weight = new Dictionary<int, int>();
            for (int layer = 0; layer < 2; layer++)
                foreach (int t in theirTiles[layer]) for (int q = 0; q < 4; q++) { int row = theirs.Parts[layer][t * 4 + q] >> 12; int n; weight.TryGetValue(row, out n); weight[row] = n + 1; }
            foreach (var r in theirRows.Where(r => r.Value.Count > 0 && !homes[1].ContainsKey(r.Key)).OrderByDescending(r => weight[r.Key]))
                homes[1][r.Key] = r.Value.Count > 4 ? rows.Put(r.Value, true) ?? rows.Put(r.Value, false) : rows.Put(r.Value, false);

            // One quarter of a tile: its picture with the new colors, its row and how it is flipped.
            Func<int, int, int, Tuple<string, int>> quarter = (who, layer, part) =>
            {
                var s = who == 0 ? mine : theirs;
                int pic = s.Pic(layer, part), row = part >> 12, turn = part >> 10 & 3;
                var p = s.Pixels(pic);
                if (moving[who].ContainsKey(pic) && p.Any(c => c > 0) && (who == 0 || homes[1].ContainsKey(row) && homes[1][row] != null))
                    return Tuple.Create("=" + pic, homes[who].ContainsKey(row) ? homes[who][row].Item1 << 12 | turn << 10 : part & 0xFC00);
                if (p.All(c => c == 0)) return Tuple.Create("", 0);
                int newRow = row;
                if (row >= 2 && row < 15)
                {
                    var home = homes[who][row];
                    if (home == null)
                    {
                        var needed = p.Where(c => c > 0).Distinct().ToDictionary(c => (int)c, c => s.Colors[row * 16 + c]);
                        home = rows.Put(needed, false);
                        if (home == null) return null;
                    }
                    newRow = home.Item1;
                    p = p.Select(c => (byte)home.Item2[c]).ToArray();
                }
                else if (who == 1) return pair.Loose ? Tuple.Create("", 0) : null; // the colors of the text boxes
                int flip;
                var same = Same(p, out flip);
                return Tuple.Create(same, newRow << 12 | (turn ^ flip) << 10);
            };
            var looks = new[] { new Dictionary<int, Tuple<string, int>[]>(), new Dictionary<int, Tuple<string, int>[]>() };
            Func<int, int, int, int, int, bool> add = (who, layer, tile, to, number) =>
            {
                var s = who == 0 ? mine : theirs;
                var q = Enumerable.Range(0, 4).Select(i => quarter(who, layer, s.Parts[layer][tile * 4 + i])).ToArray();
                if (who == 1 && pair.Loose && q.All(x => x != null && x.Item1 == "")) return false;
                if (q.Any(x => x == null) || !space.Add(to, q.Select(x => x.Item1).Where(x => x != "" && x[0] != '='))) return false;
                looks[to][number] = q;
                m.Types[to][number] = who == 1 && to == Bottom && PutsUp(s.Types[layer][tile]) ? LowFloor : s.Types[layer][tile];
                if (who == 1) m.Origin[to][number] = (ushort)(tile + 1 | (layer == Top ? 0x1000 : 0));
                return true;
            };

            for (int layer = 0; layer < 2; layer++)
                for (int t = 0; t < Tiles; t++) m.Types[layer][t] = UnusedType;
            for (int layer = 0; layer < 2; layer++)
                foreach (int t in keep[layer].OrderBy(t => t))
                    if (!add(0, layer, t, layer, t)) throw new InvalidOperationException("There is no room for this area's own tiles.");

            // The number where the game first finds each type must stay the first one.
            var firsts = Enumerable.Range(0, 2).Select(layer =>
            {
                var f = new Dictionary<int, int>();
                for (int t = 0; t < Tiles; t++) if (mine.Types[layer][t] < Tiles && !f.ContainsKey(mine.Types[layer][t])) f[mine.Types[layer][t]] = t;
                return f;
            }).ToArray();
            var open = Enumerable.Range(0, 2).Select(layer => Enumerable.Range(0, Tiles).Select(t => t > 0 && !keep[layer].Contains(t) && mine.Empty(layer, t) && !(firsts[layer].ContainsValue(t) && mine.Types[layer][t] != UnusedType)).ToArray()).ToArray();
            var end = Enumerable.Range(0, 2).Select(layer => (Enumerable.Range(0, Tiles).Last(t => mine.Types[layer][t] != 0xFFFF) + 16) / 16).ToArray();
            Dictionary<int, Dictionary<int, int>> below = null;
            var inUse = pair.Loose ? InUse(pair.From, out below) : null;
            var spare = new List<int[]>(); // what the other area has but never uses gets what is left
            foreach (var part in pair.Parts)
            {
                int all = 0, done = 0;
                if (part.Name == Own)
                {
                    foreach (int t in ownTiles[part.To].Where(t => !keep[part.To].Contains(t))) { all++; if (add(0, part.To, t, part.To, t)) done++; }
                    if (done < all) m.Report.Add((all - done) + " of this room's own " + (part.To == Top ? "top" : "bottom") + " tiles that the original room never uses and you have not drawn");
                    continue;
                }
                var line = new Queue<Tuple<Block, bool>>(part.Blocks.SelectMany(Pieces).Select(b => Tuple.Create(b, true)));
                    while (line.Count > 0)
                    {
                        var b = line.Peek().Item1;
                        bool whole = line.Dequeue().Item2;
                        var tiles = In(b).Select(t => theirs.Empty(b.Layer, t) || pair.Loose && (theirs.OnlyText(b.Layer, t) || !inUse[b.Layer].Contains(t)) ? -1 : t).ToArray();
                        int count = tiles.Count(t => t >= 0);
                        if (count == 0) continue;
                        if (whole) all += count;
                        Func<int, int, bool> fits = (at, i) =>
                        {
                            int t = tiles[i], n = at + i / b.Wide * 16 + i % b.Wide, first;
                            if (t < 0) return true;
                            return n < Tiles && open[part.To][n] && !(firsts[part.To].TryGetValue(theirs.Types[b.Layer][t], out first) && first > n);
                        };
                        int spot = -1;
                        foreach (int row in Enumerable.Range(end[part.To], Math.Max(0, 128 - end[part.To])).Concat(Enumerable.Range(0, end[part.To])))
                        {
                            for (int x = 0; x + b.Wide <= 16 && spot < 0; x++) if (Enumerable.Range(0, tiles.Length).All(i => fits(row * 16 + x, i))) spot = row * 16 + x;
                            if (spot >= 0) break;
                        }
                        if (spot < 0 && pair.Loose && b.Wide * b.High > 1) foreach (var half in Halves(b)) line.Enqueue(Tuple.Create(half, false));
                        if (spot < 0) continue;
                        for (int i = 0; i < tiles.Length; i++)
                        {
                            int n = spot + i / b.Wide * 16 + i % b.Wide;
                            if (tiles[i] < 0)
                            {
                                int t = b.First + i / b.Wide * 16 + i % b.Wide;
                                if (pair.Loose && !theirs.Empty(b.Layer, t) && !theirs.OnlyText(b.Layer, t) && !inUse[b.Layer].Contains(t)) spare.Add(new[] { part.To, n, b.Layer, t });
                                continue;
                            }
                            if (!add(1, b.Layer, tiles[i], part.To, n)) continue;
                            open[part.To][n] = false;
                            done++;
                        }
                    }
                if (done < all) m.Report.Add(part.Name + (done == 0 ? "" : " (" + (all - done) + " of " + all + " tiles)"));
            }

            foreach (var s in spare)
            {
                int first;
                if (!open[s[0]][s[1]] || firsts[s[0]].TryGetValue(theirs.Types[s[2]][s[3]], out first) && first > s[1] || !add(1, s[2], s[3], s[0], s[1])) continue;
                open[s[0]][s[1]] = false;
            }
            if (pair.Loose) PutUnder(m, below);
            // Something solid or hot on the top layer needs the same on the bottom one, because that is where Link walks.
            if (!pair.Lid) foreach (var group in Enumerable.Range(1, Tiles - 1).Where(t => m.Origin[Top][t] != 0 && m.Under[t] == 0 && NeedsUnder(m.Types[Top][t])).GroupBy(t => m.Types[Top][t]).ToList())
            {
                int first;
                firsts[Bottom].TryGetValue(group.Key, out first);
                int n = Enumerable.Range(1, Tiles - 1).Reverse().Where(t => open[Bottom][t] && t > first).DefaultIfEmpty(0).First();
                if (n == 0) continue;
                open[Bottom][n] = false;
                looks[Bottom][n] = Enumerable.Repeat(Tuple.Create("", 0), 4).ToArray();
                m.Types[Bottom][n] = group.Key;
                m.Origin[Bottom][n] = 0x2000; // nothing to see
                foreach (int t in group) m.Under[t] = (ushort)n;
            }

            // A top floor needs tiles that show nothing over the added ground.
            if (pair.Lid)
                foreach (var group in Enumerable.Range(1, Tiles - 1).Where(t => m.Origin[Bottom][t] != 0 && m.Origin[Bottom][t] < 0x2000).GroupBy(t => PutsDown(m.Types[Bottom][t]) ? HighFloor : m.Types[Bottom][t]).ToList())
                {
                    int first;
                    firsts[Top].TryGetValue(group.Key, out first);
                    int n = Enumerable.Range(1, Tiles - 1).Reverse().Where(t => open[Top][t] && t > first).DefaultIfEmpty(0).First();
                    if (n == 0) continue;
                    open[Top][n] = false;
                    looks[Top][n] = Enumerable.Repeat(Tuple.Create("", 0), 4).ToArray();
                    m.Types[Top][n] = group.Key;
                    m.Origin[Top][n] = 0x2000;
                    foreach (int t in group) m.Over[t] = (ushort)n;
                }
            if (pair.Never != null) m.Report.Add(pair.Never);

            var at2 = space.Place(m.Picture, taken);
            for (int layer = 0; layer < 2; layer++)
                foreach (var look in looks[layer])
                    for (int q = 0; q < 4; q++)
                    {
                        string p = look.Value[q].Item1;
                        int number = p == "" ? 0 : p[0] == '=' ? int.Parse(p.Substring(1)) - (layer == Top ? Half : 0) : at2[layer][p];
                        m.Parts[layer][look.Key * 4 + q] = (ushort)(number | look.Value[q].Item2);
                    }
            for (int i = 0; i < 256; i++) m.Colors[i] = rows.Used[i] ? rows.Colors[i] : i % 16 == 0 ? mine.Colors[i] : (ushort)0;
            if (pair.Lava) m.Moving = m.Moving.Concat(new ushort[] { LavaOnly }).ToArray();
            return m;
        }

        /// <summary>The lava colors by themselves, added to the end of the game's list of moving pictures.</summary>
        const ushort LavaOnly = 98;

        // Open floor tells the game which layer Link walks on: some moves him down to the bottom one, some up to the top one.
        const ushort LowFloor = 11, HighFloor = 19;
        static bool PutsUp(int type) { int block, act; Behaviour(type, out block, out act); return act == 11 || act == 12; }
        static bool PutsDown(int type) { int block, act; Behaviour(type, out block, out act); return act == 9 || act == 10; }

        static bool NeedsUnder(int type)
        {
            int block, act;
            Behaviour(type, out block, out act);
            return block != 0 || act == 90;
        }

        /// <summary>What a type of tile does: how it blocks (0 is open) and what it does to Link.</summary>
        static void Behaviour(int type, out int block, out int act)
        {
            const int Collision = 0xB3E80, Acts = 0xB37A0;
            block = type < Tiles ? ROM.Instance.romData[Collision + type] : 15;
            act = type < 1396 ? ROM.Instance.romData[Acts + type] : 0;
        }

        static IEnumerable<int> In(Block b) { return Enumerable.Range(0, b.Wide * b.High).Select(i => b.First + i / b.Wide * 16 + i % b.Wide); }

        static IEnumerable<Block> Halves(Block b)
        {
            int high = b.High / 2, wide = b.Wide / 2;
            if (b.High > 1) return new[] { new Block(b.Layer, b.First, b.Wide, high), new Block(b.Layer, b.First + high * 16, b.Wide, b.High - high) };
            return new[] { new Block(b.Layer, b.First, wide, 1), new Block(b.Layer, b.First + wide, b.Wide - wide, 1) };
        }

        /// <summary>The tiles that an area's original rooms use, by layer, and how often each bottom tile lies under each top one.</summary>
        static HashSet<int>[] InUse(int from, out Dictionary<int, Dictionary<int, int>> below)
        {
            var used = new[] { new HashSet<int>(), new HashSet<int>() };
            below = new Dictionary<int, Dictionary<int, int>>();
            foreach (var r in MapManager.Instance.MapAreas.Where(a => a.Index == from).SelectMany(a => a.Rooms).Where(r => !ROM.Instance.IsNew(from, r.Index)))
            {
                MinishMaker.Core.Room room;
                try { room = MinishMaker.Core.Room.Original(from, r.Index); }
                catch (Exception) { continue; } // some rooms in the list can't be read
                if (room.GroundIsPicture) continue;
                for (int i = 0; i < room.roomSize.X * room.roomSize.Y; i++)
                {
                    int top = room.Bg1Exists ? room.GetTileData(1, i * 2) : 0, bottom = room.Bg2Exists ? room.GetTileData(2, i * 2) : 0, n;
                    used[Top].Add(top);
                    used[Bottom].Add(bottom);
                    if (top <= 0 || top >= Tiles || bottom <= 0 || bottom >= Tiles) continue;
                    if (!below.ContainsKey(top)) below[top] = new Dictionary<int, int>();
                    below[top].TryGetValue(bottom, out n);
                    below[top][bottom] = n + 1;
                }
            }
            return used;
        }

        /// <summary>Under each added top tile goes what the other area mostly has under it, so that Link can walk through a door but not through its frame.</summary>
        static void PutUnder(MixedTiles m, Dictionary<int, Dictionary<int, int>> below)
        {
            var now = new Dictionary<int, int>();
            for (int t = 1; t < Tiles; t++) if (m.Origin[Bottom][t] > 0 && m.Origin[Bottom][t] < 0x1000) now[m.Origin[Bottom][t] - 1] = t;
            for (int t = 1; t < Tiles; t++)
            {
                int o = m.Origin[Top][t], n;
                if (o < 0x1000 || o >= 0x2000 || !NeedsUnder(m.Types[Top][t]) || !below.ContainsKey((o & 0xFFF) - 1)) continue;
                if (now.TryGetValue(below[(o & 0xFFF) - 1].OrderByDescending(k => k.Value).First().Key, out n)) m.Under[t] = (ushort)n;
            }
        }

        /// <summary>High blocks are cut, so that they find a place.</summary>
        static IEnumerable<Block> Pieces(Block b)
        {
            for (int y = 0; y < b.High; y += 6) yield return new Block(b.Layer, b.First + y * 16, b.Wide, Math.Min(6, b.High - y));
        }

        static Dictionary<int, Dictionary<int, ushort>> Join(Dictionary<int, Dictionary<int, ushort>> a, Dictionary<int, Dictionary<int, ushort>> b)
        {
            foreach (var r in b)
            {
                if (!a.ContainsKey(r.Key)) a[r.Key] = new Dictionary<int, ushort>();
                foreach (var c in r.Value) a[r.Key][c.Key] = c.Value;
            }
            return a;
        }
    }
}
