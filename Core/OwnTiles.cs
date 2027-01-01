using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MinishMaker.Core.ChangeTypes;
using MinishMaker.Utilities;

namespace MinishMaker.Core
{
    /// <summary>
    /// Tiles that were made or changed in an area. Each layer's whole list of tiles and types is saved as before (bg1MetaTileSet and so on), and only
    /// what differs from the ROM goes into the game. The small pictures of 8 by 8 pixels that were drawn for them are in a file of their own.
    /// An area with mixed tiles keeps all of that in its mix instead. tools/hack/own.py in the game's source reads the same files, so change both.
    /// </summary>
    public static class OwnTiles
    {
        public const int Tiles = MixedTiles.Tiles, NoType = 0xFFFF;
        const int Version = 1;
        const int Tables = 0x10309C;
        static readonly uint[] LooksAt = { 0x02012654, 0x0202CEB4 }, TypesAt = { 0x02010654, 0x0202AEB4 }; // the top layer first

        /// <summary>A tile as the game gets it. Layer 1 is the top one, 2 the bottom one.</summary>
        public class Row { public int Layer, Tile, Type; public ushort[] Parts; }

        // ---- the small pictures, by their place among the 1536

        static string PiecesIn(string project, int area) { return Path.Combine(project, "Areas", "Area " + StringUtil.AsStringHex2(area), DataType.ownPieces + "Dat.bin"); }

        public static SortedDictionary<int, byte[]> LoadPieces(string project, int area)
        {
            var found = new SortedDictionary<int, byte[]>();
            var path = PiecesIn(project, area);
            if (!File.Exists(path)) return found;
            var raw = File.ReadAllBytes(path);
            if (raw.Length < 8 || BitConverter.ToUInt32(raw, 0) != 0x504E574F || BitConverter.ToUInt16(raw, 4) != Version) return found;
            int count = BitConverter.ToUInt16(raw, 6);
            for (int i = 0; i < count && 8 + i * 34 + 34 <= raw.Length; i++)
            {
                int place = BitConverter.ToUInt16(raw, 8 + i * 34);
                if (place > 0 && place < MixedTiles.Pictures) found[place] = raw.Skip(10 + i * 34).Take(32).ToArray();
            }
            return found;
        }

        internal static byte[] PiecesFile(SortedDictionary<int, byte[]> pieces)
        {
            var s = new MemoryStream();
            using (var w = new BinaryWriter(s))
            {
                w.Write(0x504E574F); // "OWNP"
                w.Write((ushort)Version);
                w.Write((ushort)pieces.Count);
                foreach (var p in pieces) { w.Write((ushort)p.Key); w.Write(p.Value); }
            }
            return s.ToArray();
        }

        // ---- what differs from the ROM

        static byte[] Saved(string project, int area, DataType type)
        {
            var path = Path.Combine(project, "Areas", "Area " + StringUtil.AsStringHex2(area), type + "Dat.bin");
            return File.Exists(path) ? WorldBuild.Unpack(File.ReadAllBytes(path), 0) : null;
        }

        static byte[] InRom(byte[] rom, int area, uint where)
        {
            uint list = WorldBuild.U32(rom, Tables + area * 4);
            if (list != 0)
                foreach (var e in WorldBuild.Entries(rom, (int)(list - 0x8000000)))
                    if (e[1] == where) return WorldBuild.Data(rom, e);
            return new byte[0];
        }

        static ushort At(byte[] raw, int i, int missing) { return (ushort)(i * 2 + 2 <= raw.Length ? raw[i * 2] | raw[i * 2 + 1] << 8 : missing); }

        /// <summary>The tiles of an area that are saved with another look or type than in the ROM.</summary>
        public static List<Row> Changed(string project, int area, byte[] rom)
        {
            var rows = new List<Row>();
            for (int l = 0; l < 2; l++)
            {
                byte[] looks = Saved(project, area, l == 0 ? DataType.bg1MetaTileSet : DataType.bg2MetaTileSet), types = Saved(project, area, l == 0 ? DataType.bg1MetaTileType : DataType.bg2MetaTileType);
                if (looks == null && types == null) continue;
                byte[] oldLooks = InRom(rom, area, LooksAt[l]), oldTypes = InRom(rom, area, TypesAt[l]);
                looks = looks ?? oldLooks;
                types = types ?? oldTypes;
                for (int t = 1; t < Tiles; t++)
                {
                    var parts = Enumerable.Range(t * 4, 4).Select(i => At(looks, i, 0)).ToArray();
                    int type = At(types, t, NoType);
                    if (type == At(oldTypes, t, NoType) && parts.SequenceEqual(Enumerable.Range(t * 4, 4).Select(i => At(oldLooks, i, 0)))) continue;
                    rows.Add(new Row { Layer = l + 1, Tile = t, Type = type, Parts = parts });
                }
            }
            return rows;
        }

        // ---- changing them in the editor

        static IEnumerable<Room> RoomsOf(int area) { return MapManager.Instance.MapAreas.Where(a => a.Index == area).SelectMany(a => a.Rooms); }

        /// <summary>The rooms of an area that show these tiles: all with the same mix, or all without one. They are loaded now, because a room that
        /// loads later reads only what is saved.</summary>
        public static List<Room> Sharing(int area, MixedTiles mix)
        {
            var found = new List<Room>();
            foreach (var room in RoomsOf(area))
            {
                try { if (!room.Loaded) room.LoadRoom(area); }
                catch (Exception) { continue; } // some rooms of the original can't be read
                if (room.Mix == mix && !room.GroundIsPicture) found.Add(room);
            }
            return found;
        }

        /// <summary>A room whose list for this layer is the area's own, to save it from.</summary>
        public static Room Holder(int area, int layer)
        {
            return Sharing(area, null).FirstOrDefault(r => r.HasTiles(layer)) ?? RoomsOf(area).First();
        }

        /// <summary>Changes a tile in every room that has the same tiles as this one.</summary>
        public static void Set(int area, Room room, int layer, int tile, byte[] look, byte[] type)
        {
            byte[] oldType = null, oldLook = room.GetMetaTileData(ref oldType, tile, layer);
            bool newLook = oldLook == null || !oldLook.SequenceEqual(look), newType = oldType == null || !oldType.SequenceEqual(type);
            if (!newLook && !newType) return;
            foreach (var r in Sharing(area, room.Mix)) r.SetMetaTileData((byte[])look.Clone(), (byte[])type.Clone(), tile, layer);
            if (room.Mix != null) { Project.Instance.AddPendingChange(new MixedTilesChange(area)); return; }
            if (newLook) Project.Instance.AddPendingChange(layer == 1 ? (Change)new Bg1MetaTileSetChange(area) : new Bg2MetaTileSetChange(area));
            if (newType) Project.Instance.AddPendingChange(layer == 1 ? (Change)new Bg1MetaTileTypeChange(area) : new Bg2MetaTileTypeChange(area));
        }

        /// <summary>Puts small pictures into the area, or with null the ROM's own back in their place.</summary>
        public static void SetPieces(int area, Room room, IDictionary<int, byte[]> pieces)
        {
            if (pieces.Count == 0) return;
            if (room.Mix != null)
            {
                foreach (var p in pieces) Buffer.BlockCopy(p.Value ?? new byte[32], 0, room.Mix.Picture, p.Key * 32, 32);
                Project.Instance.AddPendingChange(new MixedTilesChange(area));
            }
            else
            {
                var all = MapManager.Instance.PiecesOf(area);
                foreach (var p in pieces) if (p.Value == null) all.Remove(p.Key); else all[p.Key] = (byte[])p.Value.Clone();
                Project.Instance.AddPendingChange(new OwnPiecesChange(area));
            }
            foreach (var r in Sharing(area, room.Mix)) r.LoadPieces();
        }

        /// <summary>The tile as the ROM has it, or null where the ROM has none.</summary>
        public static Row Original(int area, int layer, int tile)
        {
            var rom = ROM.Instance.romData;
            byte[] looks = InRom(rom, area, LooksAt[layer - 1]), types = InRom(rom, area, TypesAt[layer - 1]);
            return new Row { Layer = layer, Tile = tile, Type = At(types, tile, NoType), Parts = Enumerable.Range(tile * 4, 4).Select(i => At(looks, i, 0)).ToArray() };
        }

        /// <summary>Which tiles of a room's layer differ from the ROM. In mixed tiles, the ones that were made there.</summary>
        public static HashSet<int> Made(int area, Room room, int layer)
        {
            var found = new HashSet<int>();
            if (!room.HasTiles(layer)) return found;
            if (room.Mix != null) { found.UnionWith(Enumerable.Range(1, Tiles - 1).Where(t => room.Mix.Origin[layer - 1][t] == MixedTiles.MadeHere)); return found; }
            var rom = ROM.Instance.romData;
            byte[] looks = InRom(rom, area, LooksAt[layer - 1]), types = InRom(rom, area, TypesAt[layer - 1]);
            for (int t = 1; t < Tiles; t++)
            {
                byte[] type = null, look = room.GetMetaTileData(ref type, t, layer);
                if (look == null || type == null) break;
                if ((type[0] | type[1] << 8) != At(types, t, NoType) || Enumerable.Range(0, 4).Any(i => (look[i * 2] | look[i * 2 + 1] << 8) != At(looks, t * 4 + i, 0))) found.Add(t);
            }
            return found;
        }

        // ---- where a new small picture can go

        /// <summary>The places of small pictures that the game moves or loads anew as Link walks, and that light and clouds are made of.</summary>
        static HashSet<int> Unsteady(int area, Room room, List<Room> rooms)
        {
            const int Animations = 0xB755C, Moving = 0xB7278, MovingCount = 98;
            var taken = new HashSet<int>(Enumerable.Range(0xA800 / 32, 0x800 / 32)); // rays of light
            var rom = ROM.Instance.romData;
            Func<uint, int> at = pointer => (int)(pointer - 0x8000000);
            var lists = new List<int>();
            uint own = WorldBuild.U32(rom, Animations + area * 4);
            if (room.Mix != null) lists.AddRange(room.Mix.Moving.Select(n => (int)n));
            else if (own != 0) for (int p = at(own); WorldBuild.U16(rom, p) != 0xFFFF; p += 2) lists.Add(WorldBuild.U16(rom, p));
            foreach (int n in lists.Where(n => n < MovingCount))
                for (int frame = at(WorldBuild.U32(rom, Moving + n * 4)); WorldBuild.U32(rom, frame) != 0; frame += 8)
                    for (int g = at(WorldBuild.U32(rom, frame)); ; g += 8)
                    {
                        if ((rom[g + 3] & 16) == 0) taken.UnionWith(Enumerable.Range(WorldBuild.U16(rom, g) / 32, rom[g + 2]));
                        if ((rom[g + 3] & 128) == 0) break;
                    }
            foreach (var r in rooms) taken.UnionWith(r.PlacesElsewhere(area));
            return taken;
        }

        /// <summary>The places of small pictures that the tiles of these rooms show.</summary>
        static HashSet<int> Shown(List<Room> rooms)
        {
            var found = new HashSet<int>();
            for (int layer = 1; layer <= 2; layer++)
            {
                var r = rooms.FirstOrDefault(q => q.HasTiles(layer));
                if (r == null) continue;
                for (int t = 0; t < Tiles; t++)
                {
                    byte[] type = null, look = r.GetMetaTileData(ref type, t, layer);
                    if (look == null) break;
                    for (int i = 0; i < 4; i++) found.Add(Place(layer, look[i * 2] | look[i * 2 + 1] << 8));
                }
            }
            return found;
        }

        static byte[] Sheet(Room room) { return Enumerable.Range(0, 3).SelectMany(k => room.tileSet.GetTileSetData((TileSet.TileSetDataType)k)).ToArray(); }

        /// <summary>
        /// The places for small pictures that nothing in the area needs, the best ones first. Left out are those that a tile shows, and the unsteady ones.
        /// With a layer, only those that it can show, and the ones that the other layer can show too come later.
        /// </summary>
        public static List<int> FreePlaces(int area, Room room, int layer = 0)
        {
            var rooms = Sharing(area, room.Mix);
            var taken = Unsteady(area, room, rooms);
            taken.Add(0); // kept empty
            taken.Add(MixedTiles.Half);
            taken.UnionWith(Shown(rooms));
            if (room.Mix == null) taken.UnionWith(MapManager.Instance.PiecesOf(area).Keys);
            // Places that the ROM fills with the same picture over and over are surely of no use. The others may be leftovers.
            var sheets = Sheet(room);
            var looks = Enumerable.Range(0, MixedTiles.Pictures).Select(i => Convert.ToBase64String(sheets, i * 32, 32)).ToArray();
            var often = looks.GroupBy(l => l).ToDictionary(g => g.Key, g => g.Count());
            return Enumerable.Range(0, MixedTiles.Pictures).Where(i => !taken.Contains(i) && (layer == 0 || Reaches(layer, i))).OrderBy(i => often[looks[i]] >= 8 ? 0 : 1)
                .ThenBy(i => layer != 0 && Reaches(3 - layer, i) ? 1 : 0).ThenBy(i => i).ToList();
        }

        /// <summary>Finds small pictures that are there already, turned any way. Only those that stay the same in every room and all the time.</summary>
        public class Finder
        {
            readonly Dictionary<string, int> known = new Dictionary<string, int>(); // the place, and how it is turned in bits 12 and 13
            readonly int layer;

            public Finder(int area, Room room, int layer)
            {
                this.layer = layer;
                var rooms = Sharing(area, room.Mix);
                var unsteady = Unsteady(area, room, rooms);
                var used = Shown(rooms);
                used.Add(layer == 1 ? MixedTiles.Half : 0);
                var sheets = rooms.Select(Sheet).ToList();
                var first = Sheet(room);
                foreach (int p in used.Where(p => Reaches(layer, p) && !unsteady.Contains(p)).OrderBy(p => p))
                {
                    if (sheets.Any(s => Enumerable.Range(p * 32, 32).Any(i => s[i] != first[i]))) continue;
                    Add(p, first.Skip(p * 32).Take(32).ToArray());
                }
            }

            public void Add(int place, byte[] picture)
            {
                for (int turn = 0; turn < 4; turn++)
                {
                    var key = Convert.ToBase64String(Turned(picture, (turn & 1) != 0, (turn & 2) != 0));
                    if (!known.ContainsKey(key)) known[key] = place | turn << 12;
                }
            }

            /// <summary>The number and turning bits of a part that shows this picture, or -1.</summary>
            public int Part(byte[] picture)
            {
                int found;
                if (!known.TryGetValue(Convert.ToBase64String(picture), out found)) return -1;
                return (found & 0xFFF) - (layer == 1 ? MixedTiles.Half : 0) | (found >> 12) << 10;
            }
        }

        public static byte[] Turned(byte[] picture, bool across, bool down)
        {
            var turned = new byte[32];
            for (int y = 0; y < 8; y++)
                for (int x = 0; x < 4; x++)
                {
                    byte b = picture[(down ? 7 - y : y) * 4 + (across ? 3 - x : x)];
                    turned[y * 4 + x] = across ? (byte)(b >> 4 | b << 4) : b;
                }
            return turned;
        }

        /// <summary>Takes away small pictures that were drawn for a tile's old look, where no tile shows them any more.</summary>
        public static void DropPieces(int area, Room room, IEnumerable<int> places)
        {
            if (room.Mix != null) return; // there a place is free as soon as no tile shows it
            var own = MapManager.Instance.PiecesOf(area);
            var shown = Shown(Sharing(area, null));
            SetPieces(area, room, places.Where(p => own.ContainsKey(p) && !shown.Contains(p)).Distinct().ToDictionary(p => p, p => (byte[])null));
        }

        // ---- where a new tile can go

        /// <summary>How often each tile of a layer is drawn, in every room with these tiles and every phase of them.</summary>
        public static Dictionary<int, int> Drawn(int area, Room room, int layer)
        {
            var found = new Dictionary<int, int>();
            foreach (var r in Sharing(area, room.Mix).Where(r => r.HasTiles(layer)))
                for (int phase = 1; phase <= WorldLayout.MostPhases; phase++)
                {
                    if (phase != 1 && !Project.Instance.IsChanged(area, r.Index, PhaseDataChange.TypeOf(phase, layer))) continue;
                    using (r.InPhase(phase))
                        for (int i = 0; i < r.roomSize.X * r.roomSize.Y; i++)
                        {
                            int t = r.GetTileData(layer, i * 2), n;
                            found.TryGetValue(t, out n);
                            found[t] = n + 1;
                        }
                }
            return found;
        }

        /// <summary>
        /// The numbers that a new tile of this type can have, the best ones first. They belong to tiles that no room shows, now or in the original, and
        /// that are unused, or that are the same as an earlier tile. The game puts down the first tile of a type when it changes the ground, so a new
        /// one comes after that. `hidden` says which tiles have no picture or show pink here.
        /// </summary>
        public static List<int> FreeTiles(int area, Room room, int layer, int newType, Func<int, bool> hidden)
        {
            var taken = new HashSet<int>(Drawn(area, room, layer).Keys);
            foreach (var r in Sharing(area, room.Mix).Where(r => r.HasTiles(layer)))
            {
                int w;
                var old = layer == 1 ? r.OriginalTop(area, out w) : r.OriginalGround(area, out w);
                if (old != null) taken.UnionWith(old);
            }
            taken.UnionWith(Made(area, room, layer));
            if (room.Mix != null)
                for (int t = 0; t < Tiles; t++) if (room.Mix.Origin[layer - 1][t] != 0) taken.Add(t);
            var firstOf = new Dictionary<int, int>();
            var seen = new HashSet<string>();
            var groups = new[] { new List<int>(), new List<int>(), new List<int>(), new List<int>() };
            for (int t = 0; t < Tiles; t++)
            {
                byte[] kind = null, look = room.GetMetaTileData(ref kind, t, layer);
                int type = look == null || kind == null ? NoType : kind[0] | kind[1] << 8;
                bool again = look != null && !seen.Add(type + ":" + Convert.ToBase64String(look)), first = !firstOf.ContainsKey(type);
                if (first) firstOf[type] = t;
                if (t == 0 || taken.Contains(t)) continue;
                if (type == NoType) groups[1].Add(t);
                else if (type == Unused) groups[0].Add(t);
                else if (first) continue; // the game may look for it
                else if (hidden(t)) groups[2].Add(t);
                else if (again) groups[3].Add(t);
            }
            int after;
            if (!firstOf.TryGetValue(newType, out after)) after = -1;
            return groups.SelectMany(g => g).Where(t => t > after).ToList();
        }

        /// <summary>The type of the places in the ROM's lists that hold no tile.</summary>
        public const int Unused = 0x3B4;

        static bool IsPartOfMix(MixedTiles mix, int layer, int t) { return mix.Origin[layer - 1][t] != 0; }

        /// <summary>Which of the 1536 small pictures a part of a tile shows.</summary>
        public static int Place(int layer, int part) { return (part & 0x3FF) + (layer == 1 ? MixedTiles.Half : 0); }

        /// <summary>Whether a tile of this layer can show the small picture in this place.</summary>
        public static bool Reaches(int layer, int place) { return layer == 1 ? place >= MixedTiles.Half : place < 2 * MixedTiles.Half; }
    }
}
