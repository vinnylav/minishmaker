using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace MinishMaker.Core
{
    /// <summary>
    /// Brand new rooms, that the original game doesn't have. The game finds a room in four tables of its area: size, map, contents and exits. An area
    /// with new rooms gets longer copies of them in an empty part of the ROM. The ROM in memory has them too, so that everything here finds a new room
    /// like any other. baserom.gba itself never changes. A new room takes its tiles from another room of its area, and has nothing in it.
    /// In the project it is a folder with newRoomDat.bin: 4 bytes, a 1, the room that it takes the tiles from, and two zeros.
    /// tools/hack/new_rooms.py in the game's source does the same.
    /// </summary>
    public static class NewRooms
    {
        public const string FileName = "newRoomDat.bin";
        /// <summary>The game keeps the size and place of this many rooms in its memory.</summary>
        public const int MostInArea = 64;
        /// <summary>Where the tables go in the original ROM.</summary>
        const int Place = 0xF70000, MostSpace = 0x90000, Areas = 0x90;
        const uint Rom = 0x8000000;
        const uint Ground = 0x02025EB4, Top = 0x0200B654, Video = 0x06000000;
        // Places on the area's own map, far enough apart that the game never walks from one to the next. The World board has nothing to do with them.
        const int Slot = 1056, Slots = 30;

        public struct NewRoom { public int Area, Room, Like; }

        /// <summary>Where a game has its four lists of areas.</summary>
        public class Tables { public int Headers, Maps, Contents, Exits; }

        /// <summary>Where the original ROM has them. They are not in the same place in every region.</summary>
        static Tables In(byte[] rom)
        {
            var region = rom[0xAF] == 'J' ? RegionVersion.JP : rom[0xAF] == 'P' ? RegionVersion.EU : RegionVersion.US;
            var h = new Header().GetHeaderAddresses(region);
            return new Tables { Headers = h.MapHeaderBase, Maps = h.globalTileDataTableLoc, Contents = h.AreaMetadataBase, Exits = h.warpInformationTableLoc };
        }

        static string FolderOf(string project, int area, int room) { return Path.Combine(project, "Areas", "Area " + area.ToString("X2"), "Room " + room.ToString("X2")); }

        public static bool IsNew(string project, int area, int room) { return File.Exists(Path.Combine(FolderOf(project, area, room), FileName)); }

        /// <summary>The new rooms of a project, in order.</summary>
        public static List<NewRoom> Of(string project)
        {
            var found = new List<NewRoom>();
            var areas = Path.Combine(project, "Areas");
            if (!Directory.Exists(areas)) return found;
            foreach (var a in Directory.GetDirectories(areas, "Area *"))
                foreach (var r in Directory.GetDirectories(a, "Room *"))
                {
                    var file = Path.Combine(r, FileName);
                    int area, room;
                    if (!File.Exists(file) || !Number(a, out area) || !Number(r, out room)) continue;
                    var data = File.ReadAllBytes(file);
                    if (data.Length >= 4 && data[0] == 1) found.Add(new NewRoom { Area = area, Room = room, Like = data[1] });
                }
            return found.OrderBy(r => r.Area).ThenBy(r => r.Room).ToList();
        }

        static bool Number(string folder, out int n) { return int.TryParse(folder.Substring(folder.Length - 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out n); }

        static int U16(byte[] d, int at) { return BitConverter.ToUInt16(d, at); }
        static uint U32(byte[] d, int at) { return BitConverter.ToUInt32(d, at); }
        static int Address(byte[] d, int at) { return (int)(U32(d, at) - Rom); }

        /// <summary>How long the area's list of rooms is, or 0 for an area that the game doesn't have.</summary>
        public static int Count(byte[] rom, int area)
        {
            int n = 0, list = In(rom).Headers + area * 4;
            if (area < 0 || area >= Areas || U32(rom, list) == 0) return 0;
            for (int at = Address(rom, list); n < MostInArea && U16(rom, at + n * 10) != 0xFFFF; n++) { }
            return n;
        }

        /// <summary>Whether there is such a room in this ROM, which can have new rooms.</summary>
        public static bool Has(byte[] rom, int area, int room) { return room < Count(rom, area) && U32(rom, Address(rom, In(rom).Maps + area * 4) + room * 4) != 0; }

        /// <summary>Where the original ROM has a row of an area's list of sizes (10 bytes each) or exits (4 bytes each).</summary>
        public static int OriginalRow(byte[] plain, int area, int room, bool exits)
        {
            var t = In(plain);
            return Address(plain, (exits ? t.Exits : t.Headers) + area * 4) + room * (exits ? 4 : 10);
        }

        /// <summary>Whether another room can use this one's tiles: not if it is one big picture, or has a layer that isn't made of tiles.
        /// Hyrule Town loads other tiles in each of its parts, and only in the original rooms.</summary>
        public static bool CanLend(byte[] rom, int area, int room)
        {
            var tables = In(rom);
            if (room >= Count(rom, area) || MinishMaker.Core.Room.SwapsTiles(area, room) || U16(rom, Address(rom, tables.Headers + area * 4) + room * 10 + 8) == 0xFFFF) return false;
            int contents = Address(rom, tables.Contents + area * 4);
            if (contents <= 0 || U32(rom, contents + room * 4) == 0) return false;
            int map = Address(rom, Address(rom, tables.Maps + area * 4) + room * 4);
            if (map <= 0 || map >= rom.Length) return false;
            var places = Entries(rom, map).Select(e => e[1]).ToList();
            return places.Contains(Ground) && places.All(p => p == Ground || p == Top || p == 0 || p >> 24 == Video >> 24); // 0 is for colors
        }

        /// <summary>A map's layers: source, destination and size.</summary>
        static IEnumerable<uint[]> Entries(byte[] rom, int at)
        {
            while (true)
            {
                uint src = U32(rom, at);
                yield return new[] { src & 0x7FFFFFFF, U32(rom, at + 4), U32(rom, at + 8) };
                if (src >> 31 == 0) yield break;
                at += 12;
            }
        }

        /// <summary>Those new rooms that can be there. The ROM is the original one.</summary>
        static List<NewRoom> Good(byte[] rom, List<NewRoom> rooms)
        {
            return rooms.Where(r => r.Area < Areas && r.Room < MostInArea && r.Room >= Count(rom, r.Area) && CanLend(rom, r.Area, r.Like)).ToList();
        }

        /// <summary>The longer tables for this place in a game, and what to write where so that the game uses them. Lengths is the original ROM.</summary>
        static byte[] Block(byte[] game, Tables tables, byte[] lengths, List<NewRoom> rooms, int place, List<KeyValuePair<int, uint>> patches)
        {
            var o = new List<byte>();
            Func<IEnumerable<byte>, uint> put = data =>
            {
                while (o.Count % 4 != 0) o.Add(0);
                uint at = Rom + (uint)(place + o.Count);
                o.AddRange(data);
                return at;
            };
            Func<int[], IEnumerable<byte>> shorts = v => v.SelectMany(n => BitConverter.GetBytes((ushort)n));
            Func<uint[], IEnumerable<byte>> words = v => v.SelectMany(BitConverter.GetBytes);
            uint nothing = put(new byte[] { 0xFF }.Concat(new byte[15])), noExits = put(new byte[] { 0xFF, 0xFF }.Concat(new byte[18])), noChests = put(new byte[8]);
            var near = Enumerable.Range(0, Slots * Slots).Select(i => new { R = i / Slots, C = i % Slots }).OrderBy(p => Math.Max(p.R, p.C)).ThenBy(p => p.R).ThenBy(p => p.C).ToList();
            foreach (var area in rooms.GroupBy(r => r.Area).OrderBy(g => g.Key))
            {
                int first = Count(lengths, area.Key), length = area.Max(r => r.Room) + 1;
                int headers = Address(game, tables.Headers + area.Key * 4);
                var from = new[] { tables.Maps, tables.Contents, tables.Exits }.Select(t => Address(game, t + area.Key * 4)).ToArray();
                var sizes = game.Skip(headers).Take(first * 10).ToList();
                var rows = from.Select(t => game.Skip(t).Take(first * 4).ToList()).ToArray(); // map, contents, exits
                var free = near.Where(p => !Enumerable.Range(0, first).Any(i =>
                {
                    int x = U16(game, headers + i * 10), y = U16(game, headers + i * 10 + 2), w = U16(game, headers + i * 10 + 4), h = U16(game, headers + i * 10 + 6);
                    return p.C * Slot < x + w + 32 && x < p.C * Slot + Slot && p.R * Slot < y + h + 32 && y < p.R * Slot + Slot;
                })).ToList();
                for (int i = first; i < length; i++)
                {
                    if (area.All(r => r.Room != i))
                    {
                        sizes.AddRange(shorts(new[] { 0, 0, 0, 0, 0xFFFF })); // the game skips it
                        foreach (var r in rows) r.AddRange(new byte[4]);
                        continue;
                    }
                    int like = area.First(r => r.Room == i).Like, was = headers + like * 10;
                    sizes.AddRange(shorts(new[] { free[i - first].C * Slot, free[i - first].R * Slot, U16(game, was + 4), U16(game, was + 6), U16(game, was + 8) }));
                    var layers = Entries(game, Address(game, from[0] + like * 4)).ToList(); // a few rooms load pictures and colors here too
                    foreach (var e in layers.Take(layers.Count - 1)) e[0] |= 0x80000000; // more follow
                    rows[0].AddRange(BitConverter.GetBytes(put(layers.SelectMany(words))));
                    rows[1].AddRange(BitConverter.GetBytes(put(words(new[] { nothing, nothing, nothing, noChests }.Concat(new uint[12]).ToArray()))));
                    rows[2].AddRange(BitConverter.GetBytes(noExits));
                }
                sizes.AddRange(new byte[] { 0xFF, 0xFF });
                patches.Add(new KeyValuePair<int, uint>(tables.Headers + area.Key * 4, put(sizes)));
                patches.Add(new KeyValuePair<int, uint>(tables.Maps + area.Key * 4, put(rows[0])));
                patches.Add(new KeyValuePair<int, uint>(tables.Contents + area.Key * 4, put(rows[1])));
                patches.Add(new KeyValuePair<int, uint>(tables.Exits + area.Key * 4, put(rows[2])));
            }
            return o.ToArray();
        }

        /// <summary>The tables for a ready-made game, to put at this place. Rom is the original one, without new rooms.</summary>
        public static byte[] ForGame(byte[] game, Tables tables, byte[] rom, string project, int place, List<KeyValuePair<int, uint>> patches)
        {
            var rooms = Good(rom, Of(project));
            return rooms.Count == 0 ? new byte[0] : Block(game, tables, rom, rooms, place, patches);
        }

        /// <summary>Puts the project's new rooms into a ROM, and takes out those that it had. Plain is the original one.</summary>
        public static void AddTo(byte[] rom, byte[] plain, string project)
        {
            var tables = In(plain);
            foreach (int t in new[] { tables.Headers, tables.Maps, tables.Contents, tables.Exits }) Buffer.BlockCopy(plain, t, rom, t, Areas * 4);
            Buffer.BlockCopy(plain, Place, rom, Place, MostSpace);
            var rooms = Good(plain, Of(project));
            if (rooms.Count == 0) return;
            var patches = new List<KeyValuePair<int, uint>>();
            var block = Block(plain, tables, plain, rooms, Place, patches);
            for (int i = 0; i < block.Length; i++) if (plain[Place + i] != 0xFF) throw new InvalidDataException("The new rooms don't fit into this baserom.gba, because something else is in the empty part at its end.");
            Buffer.BlockCopy(block, 0, rom, Place, block.Length);
            foreach (var p in patches) Buffer.BlockCopy(BitConverter.GetBytes(p.Value), 0, rom, p.Key, 4);
        }

        /// <summary>
        /// For File > Build, where saved changes are written over a ROM with new rooms: what was written to the area's own lists goes to the longer ones too.
        /// Before is the ROM without new rooms.
        /// </summary>
        public static void CarryOver(byte[] built, byte[] before)
        {
            var tables = In(before);
            foreach (int table in new[] { tables.Headers, tables.Exits })
                for (int area = 0; area < Areas; area++)
                {
                    int old = Address(before, table + area * 4), now = Address(built, table + area * 4);
                    if (now != old) Buffer.BlockCopy(built, old, built, now, Count(before, area) * (table == tables.Headers ? 10 : 4));
                }
        }

        /// <summary>The lowest free number for a new room in this area, or -1 if it is full.</summary>
        public static int Free(byte[] rom, string project, int area)
        {
            int first = Count(rom, area);
            if (first == 0) return -1;
            for (int i = first; i < MostInArea; i++) if (!IsNew(project, area, i)) return i;
            return -1;
        }

        /// <summary>How many more rooms this area can have.</summary>
        public static int Left(byte[] rom, string project, int area)
        {
            int first = Count(rom, area);
            return first == 0 ? 0 : Enumerable.Range(first, Math.Max(0, MostInArea - first)).Count(i => !IsNew(project, area, i));
        }

        public static void Write(string project, NewRoom room)
        {
            var folder = FolderOf(project, room.Area, room.Room);
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder, FileName), new byte[] { 1, (byte)room.Like, 0, 0 });
        }
    }
}
