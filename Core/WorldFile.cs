using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

namespace MinishMaker.Core
{
    /// <summary>
    /// Makes a game from the world without a compiler. A ready-made game, kept here as a patch against the player's own ROM, reads the whole
    /// world from one block of data, and this writes that block. The format is in include/hackWorldFile.h in the game's source, and
    /// tools/hack/play_base.py there makes the ready-made game.
    /// </summary>
    static class WorldFile
    {
        public const int MaxThings = 2048;
        const int Place = 0xE80000, Version = 15, MostRom = 0x2000000;
        const uint Rom = 0x8000000;

        [Flags]
        public enum Way { File = 0, HasCap = 1, HasSword = 2, HasPool = 4, Now = 8, WithCap = 16, WithEverything = 32 }

        public class Made { public byte[] Game; public string Start; public List<string> Notes; }

        static byte[] ready; // the ready-made game, once it was made
        static uint readyFrom;

        /// <summary>Makes the game. Play is a room to go straight to (see WorldBuild.KeyOf), or -1 for the whole game with its title and files.
        /// Phase is the one of that room to start in.</summary>
        public static Made Make(string folder, WorldLayout layout, byte[] rom, Func<int, string> name, int play = -1, Point? spot = null, bool everything = false, int phase = 1)
        {
            var game = Ready(rom);
            var known = (byte[])rom.Clone();
            NewRooms.AddTo(known, rom, folder);
            var world = new WorldBuild(folder, layout, known, name, play, spot, phase);
            var way = Way.File;
            if (world.Cap != null) way |= Way.HasCap;
            if (world.Pool >= 0) way |= Way.HasPool;
            if (GamePack.SwordFromSomeone(layout)) way |= Way.HasSword;
            if (play >= 0)
            {
                way |= Way.Now;
                // The hat stays off in the room where it lies, so that finding it can be tried.
                if (everything) way |= Way.WithEverything;
                else if (world.Cap != null && (world.Cap[0] << 8 | world.Cap[1]) != play) way |= Way.WithCap;
            }
            var block = Block(world, WorldPicture.Draw(world, known), way, game, play < 0 ? 0 : world.StartRoom.Views.Where(v => v.Phase == phase).Select(v => v.When).FirstOrDefault());
            // After the world come the longer lists of rooms for areas with new ones.
            var tables = Enumerable.Range(0, 4).Select(i => (int)(WorldBuild.U32(game, Place + 24 + i * 4) - Rom)).ToArray();
            var patches = new List<KeyValuePair<int, uint>>();
            block = block.Concat(new byte[-block.Length & 15]).ToArray();
            block = block.Concat(NewRooms.ForGame(game, new NewRooms.Tables { Headers = tables[0], Maps = tables[1], Contents = tables[2], Exits = tables[3] }, rom, folder, Place + block.Length, patches)).ToArray();
            if (Place + block.Length > MostRom) throw new InvalidOperationException("The world is too large for one game: it needs " + ((Place + block.Length >> 20) + 1) + " MB of the " + (MostRom >> 20) + " MB there are.");
            int size = game.Length;
            while (size < Place + block.Length) size *= 2;
            var made = new byte[size];
            Buffer.BlockCopy(game, 0, made, 0, Place);
            for (int i = Place + block.Length; i < size; i++) made[i] = 0xFF;
            Buffer.BlockCopy(block, 0, made, Place, block.Length);
            Sprites.PutAll(layout, made, world.Notes);
            Figures.PutAll(layout, made, world.Notes);
            foreach (var p in patches) Buffer.BlockCopy(BitConverter.GetBytes(p.Value), 0, made, p.Key, 4);
            return new Made { Game = made, Notes = world.Notes, Start = world.At(world.StartRoom.Key, world.Start.X, world.Start.Y) };
        }

        /// <summary>The ready-made game, to read from.</summary>
        internal static byte[] Ready(byte[] rom)
        {
            uint from = Bps.Crc(rom, rom.Length);
            if (ready != null && readyFrom == from) return ready;
            var made = Bps.Apply(rom, GamePack.Patch(), "Play needs the original US version of the game, unchanged, as baserom.gba in your project folder.");
            if (Encoding.ASCII.GetString(made, Place, 4) != "RWPB" || WorldBuild.U32(made, Place + 4) != Version) throw new InvalidDataException("The game next to MinishMaker.exe (" + GamePack.PatchName + ") belongs to another version of MinishMaker. Put the one for this version there.");
            ready = made;
            readyFrom = from;
            return ready;
        }

        static byte[] Block(WorldBuild world, List<WorldPicture> pictures, Way way, byte[] game, int startSignal)
        {
            // What the ready-made game says about itself, see play_base.py.
            uint mapData = WorldBuild.U32(game, Place + 8), nothing = WorldBuild.U32(game, Place + 12), start = WorldBuild.U32(game, Place + 16), change = WorldBuild.U32(game, Place + 20);
            const int header = 176;
            const uint here = Rom + Place;
            var o = new Bytes();
            o.Raw(new byte[header]);
            Func<uint> at = () => { o.Align(); return here + (uint)o.Length; };
            // Rows of numbers: how each is kept is one letter, b for a byte, h for two bytes, and . to skip one. An empty row ends the list.
            Func<IEnumerable<int[]>, string, uint> table = (rows, kinds) =>
            {
                uint from = at();
                foreach (var row in rows.Concat(new int[][] { null }))
                {
                    int n = 0;
                    foreach (char k in kinds)
                        if (k == '.') o.U8(0);
                        else if (k == 'b') o.U8(row == null ? 0 : row[n++]);
                        else o.U16(row == null ? 0 : row[n++]);
                }
                return from;
            };

            var story = world.Story;
            uint rooms = Rooms(world, o, at, table, mapData, nothing, start, change);
            uint climb = table(world.Rooms.Values.SelectMany(m => m.Climb.Select(c => new[] { m.Area, m.Room }.Concat(c).ToArray())), "bbbbbbbb");
            uint joins = table(world.Joins, "bbbbb.hhhhbb");
            uint doors = table(world.Doors, "bbbbhhhhbbb.");
            uint rings = table(world.Rings, "bbhhbbhhbb..");
            uint things = table(story.Things, "bbbbhhhhhhhhhbbbbbbhh");
            uint scenes = table(story.Scenes, "bbbbhhhh");
            uint steps = table(story.Steps, "bbhhhhhh..");
            uint setups = table(story.Rooms.Concat(new[] { new[] { 0, 0, 0xFF, 0, 0xFFFF, 0, 0, 0, 0xFF, 0, 0, 0, 0 } }), "bbbbhhbbbbbbh"); // the last one is for every other room
            uint originals = table(story.Originals, "bbbbbbhh..");

            uint trades = table(story.Trades, "hhhhhbbbb..");
            uint quests = table(story.Quests, "hhhhhhhhhhhhhhhhhhhhbbbbbbbb");

            uint recipes = table(story.Recipes, "bbbbbbhhh");
            uint items = at();
            foreach (var item in story.Items)
            {
                o.U16(item.Row.Take(6).ToArray());
                o.U8(item.Row.Skip(6).ToArray());
                o.U32(item.Picture);
            }

            var texts = story.Texts.Count > 0 ? story.Texts : new List<byte[]> { new byte[] { 46, 0 } };
            var lines = texts.Select(t => { uint a = here + (uint)o.Length; o.Raw(t); return a; }).ToArray();
            uint textList = at();
            o.U32(lines);

            // The areas with tiles of two areas together, or just one room of them (its number + 1 is the second byte). A row without a picture ends the list.
            var mixes = world.Rooms.Values.Select(m => m.Area).Distinct().OrderBy(a => a).Select(a => world.MixOf(a)).Where(m => m != null && world.Rooms.Values.Any(r => r.Area == m.Area && m.IsFor(r.Room))).Select(m =>
            {
                Func<byte[], uint> put = b => { uint a = at(); o.Raw(b); return a; };
                return new[] { (uint)(m.Area | m.Room + 1 << 8), put(m.Picture), put(MixedTiles.Bytes(m.Colors).Skip(64).Take(13 * 32).ToArray()), put(MixedTiles.Bytes(m.Parts[1])), put(MixedTiles.Bytes(m.Parts[0])),
                    put(MixedTiles.Bytes(m.Types[1])), put(MixedTiles.Bytes(m.Types[0])), put(MixedTiles.Bytes(m.Moving.Concat(new ushort[] { 0xFFFF }).ToArray())) };
            }).ToList();
            uint mixList = at();
            foreach (var m in mixes) o.U32(m);
            o.U32(new uint[8]);

            // Tiles that were made or changed, and the small pictures that were drawn for them. An area where every room has mixed tiles needs none.
            var plain = world.Rooms.Values.Where(m => m.Picture == null && world.MixOf(m.Area, m.Room) == null).Select(m => m.Area).Distinct().OrderBy(a => a).ToList();
            uint ownTiles = at();
            foreach (int area in plain)
                foreach (var t in world.OwnOf(area))
                {
                    o.U8(area, t.Layer);
                    o.U16(t.Tile, t.Parts[0], t.Parts[1], t.Parts[2], t.Parts[3], t.Type, 0);
                }
            o.Raw(new byte[16]);
            uint ownPieces = at();
            foreach (int area in plain)
                foreach (var p in world.PiecesOf(area))
                {
                    o.U16(area, p.Key);
                    o.Raw(p.Value);
                }
            o.Raw(new byte[36]);

            uint pictureList = at();
            foreach (var p in pictures)
            {
                o.U16(p.Palette.Select(c => (int)c).ToArray());
                o.U32(p.Tiles);
            }
            var mapRooms = pictures.SelectMany(p => p.Rooms).ToList();
            var names = mapRooms.Select(r =>
            {
                uint a = here + (uint)o.Length;
                o.Raw(Encoding.ASCII.GetBytes(new string(r.Name.Where(c => c >= ' ' && c <= '~' && c != '\\' && c != '"').Take(24).ToArray()) + "\0"));
                return a;
            }).ToArray();
            uint mapList = at();
            for (int i = 0; i < mapRooms.Count; i++)
            {
                var r = mapRooms[i];
                o.U8(r.Picture, r.Key >> 8, r.Key & 0xFF, r.Left, r.Top, r.Right, r.Bottom, 0);
                o.U16(r.Seen, 0);
                o.U32(names[i]);
            }
            o.Align();
            uint outfits = Outfits.Write(world.Layout, o, at);

            var h = new Bytes();
            var cap = world.Cap ?? new int[4];
            h.Raw(Encoding.ASCII.GetBytes("RWLD"));
            h.U32(Version, (uint)way | (uint)world.StartFace << 8);
            h.U8(world.StartRoom.Area, world.StartRoom.Room, cap[0], cap[1]);
            h.U16(world.Start.X * 16 + 8, world.Start.Y * 16 + 8, cap[2], cap[3]);
            h.U8(Math.Max(0, world.Pool) >> 8, Math.Max(0, world.Pool) & 0xFF);
            h.U16(world.Rings.Count, story.Things.Count, story.Scenes.Count, story.Rooms.Count, story.Originals.Count, texts.Count, pictures.Count, mapRooms.Count, world.Layout.DayMinutes);
            h.Align();
            h.U32(rooms, climb, joins, doors, rings, things, scenes, steps, setups, originals, textList, pictureList, mapList, trades, quests, mixList);
            h.U16(story.Quests.Count, world.Layout.DayStart);
            h.U32(items, recipes);
            h.U16(story.Items.Count, story.Recipes.Count, startSignal, world.StartOutfit);
            h.U32(ownTiles, ownPieces, outfits);
            h.U16(world.Layout.Outfits.Count(f => f.Number > 0 && f.Number < 256), world.Layout.CapOutfit == "keep" ? Outfits.Keep : Outfits.Number(world.Layout, world.Layout.CapOutfit));
            var block = o.ToArray();
            var head = h.ToArray();
            if (head.Length > header) throw new InvalidOperationException("The head of the world is too long.");
            Buffer.BlockCopy(head, 0, block, 0, head.Length);
            return block;
        }

        /// <summary>Keeps the place of something that is not there in a phase, so that the enemies of a room keep their numbers. See hackPhase.h.</summary>
        static readonly byte[] NotInPhase = { 0x0F, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 };

        static uint Rooms(WorldBuild world, Bytes o, Func<uint> at, Func<IEnumerable<int[]>, string, uint> table, uint mapData, uint nothing, uint start, uint change)
        {
            var rows = new List<uint[]>();
            // The game takes the first row of a room whose signal is on, so the last phase comes first and the room's own drawing last.
            foreach (var row in world.Order.SelectMany(k => world.Rooms[k].Views.Reverse().Select(v => new { Room = world.Rooms[k], View = v })))
            {
                BuiltRoom m = row.Room, view = row.View;
                uint map = 0;
                if (m.Picture == null)
                {
                    uint size = (uint)(m.W * m.H * 2), ground = at();
                    o.U16(view.Bg2);
                    uint top = at();
                    o.U16(view.Bg1);
                    map = at();
                    o.U32(ground - mapData | 0x80000000, 0x02025EB4, size, top - mapData, 0x0200B654, size);
                }
                var lists = new[] { new List<byte[]>(), new List<byte[]>() };
                foreach (var t in m.Things)
                {
                    bool enemy;
                    var e = WorldBuild.Entity(m, t.Key, t.Value, !world.Layout.HasTime ? 0 : t.Key.Set["there"] == "day" ? 1 : t.Key.Set["there"] == "night" ? 2 : 0, out enemy);
                    int only;
                    if (int.TryParse(t.Key.Set["phase"], out only) && only != view.Phase && m.Views.Any(v => v.Phase == only)) e = NotInPhase;
                    lists[enemy ? 1 : 0].Add(e);
                }
                var ends = new uint[2];
                for (int i = 0; i < 2; i++)
                {
                    ends[i] = at();
                    foreach (var e in lists[i]) o.Raw(e);
                    o.U8(0xFF);
                    o.Raw(new byte[15]);
                }
                uint chests = table(m.Chests.Select(c => new[] { c[0], c[1], c[2] | c[3] << 8, c[4], 0 })
                    .Concat(view.Walls.Select(w => new[] { 4, w[3], w[2], w[0] * 16 + 8, w[1] * 16 + 8 })), "bbhhh");
                uint lists4 = at();
                o.U32(ends[0], nothing, ends[1], chests, 0, 0, start, change);
                uint exits = at();
                foreach (var e in m.Exits.Concat(new[] { new[] { 0xFFFF }.Concat(new int[13]).ToArray() }))
                {
                    o.U16(e.Take(5).ToArray());
                    o.U8(e.Skip(5).Take(6).ToArray());
                    o.U16(e[11]);
                    o.U8(e[12], e[13]);
                }
                rows.Add(new[] { (uint)(m.Area | m.Room << 8 | view.When << 16), map, (uint)(m.W * 16 | m.H * 16 << 16), lists4, exits, (uint)(view.Phase | (view == m || view.Live ? 1 << 8 : 0)) });
            }
            uint list = at();
            foreach (var r in rows) o.U32(r);
            o.U32(new uint[6]);
            return list;
        }
    }

    /// <summary>Reads patches in the BPS format.</summary>
    static class Bps
    {
        static uint[] crcs;

        public static uint Crc(byte[] d, int length)
        {
            if (crcs == null)
            {
                var t = new uint[256];
                for (uint i = 0; i < 256; i++)
                {
                    uint c = i;
                    for (int k = 0; k < 8; k++) c = (c & 1) == 1 ? c >> 1 ^ 0xEDB88320 : c >> 1;
                    t[i] = c;
                }
                crcs = t;
            }
            uint crc = 0xFFFFFFFF;
            for (int i = 0; i < length; i++) crc = crcs[(crc ^ d[i]) & 255] ^ crc >> 8;
            return ~crc;
        }

        public static byte[] Apply(byte[] source, byte[] patch, string wrongSource)
        {
            int p = 4, n = 0, from = 0, back = 0;
            Func<long> number = () =>
            {
                long d = 0, s = 1;
                while (true)
                {
                    int x = patch[p++];
                    d += (x & 127) * s;
                    if ((x & 128) != 0) return d;
                    s <<= 7;
                    d += s;
                }
            };
            if (Crc(patch, patch.Length - 4) != WorldBuild.U32(patch, patch.Length - 4)) throw new InvalidDataException("The ready-made game in this MinishMaker is damaged.");
            if (source.Length != number() || Crc(source, source.Length) != WorldBuild.U32(patch, patch.Length - 12)) throw new InvalidOperationException(wrongSource);
            var o = new byte[number()];
            int skip = (int)number(); // it moves p itself
            p += skip;
            while (p < patch.Length - 12)
            {
                long v = number();
                int length = (int)(v >> 2) + 1;
                if ((v & 3) == 0) Buffer.BlockCopy(source, n, o, n, length);
                else if ((v & 3) == 1) { Buffer.BlockCopy(patch, p, o, n, length); p += length; }
                else
                {
                    long d = number();
                    int move = (int)((d & 1) == 1 ? -(d >> 1) : d >> 1);
                    if ((v & 3) == 2) { from += move; Buffer.BlockCopy(source, from, o, n, length); from += length; }
                    else { back += move; for (int i = 0; i < length; i++) o[n + i] = o[back++]; }
                }
                n += length;
            }
            if (n != o.Length || Crc(o, o.Length) != WorldBuild.U32(patch, patch.Length - 8)) throw new InvalidDataException("The ready-made game could not be made.");
            return o;
        }
    }
}
