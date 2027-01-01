using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using MinishMaker.Core;

namespace MinishMaker.UI
{
    /// <summary>The numbers of item spots, and the "Never shuffle" tick, for the later Randomize mode. See Core/ItemSpots.cs.</summary>
    public partial class MainWindow
    {
        const string AboutNever = "For the later Randomize mode: Link always gets this here. Use it for story moments.";

        /// <summary>The tick, and the number once there is one.</summary>
        static IEnumerable<Field> SpotFields(params int[] numbers)
        {
            yield return Field.Tick(ItemSpots.Never, "Never shuffle", AboutNever);
            var known = numbers.Where(n => n != 0 && n < ItemSpots.Originals).Select(n => n < ItemSpots.Chests ? "Item spot " + n : "Chest spot " + (n - ItemSpots.Chests)).ToArray();
            if (known.Length > 0) yield return Field.Note(string.Join(" and ", known.Select((k, i) => i == 0 ? k : k.ToLowerInvariant())) + (known.Length > 1 ? ". They keep these numbers" : ". It keeps this number") + " wherever you move it.");
        }

        static IEnumerable<Field> SpotFields(WorldLayout.Settings s) { return SpotFields(SpotNumber(s, ItemSpots.Number), SpotNumber(s, ItemSpots.Second)); }

        static int SpotNumber(WorldLayout.Settings s, string key) { int n; return int.TryParse(s[key], out n) ? n : 0; }

        // ---- chests

        static ChestSpots ChestNumbers { get { return Project.Instance.ChestSpots; } }

        /// <summary>The numbers that the original room's chests have in its list. A chest of ours has 0 there, because it only gets one when the game is built.</summary>
        static List<byte> OriginalChests(int area, int room)
        {
            var rom = ROM.Instance;
            var found = new List<byte>();
            int at = rom.reader.ReadAddr(rom.headers.AreaMetadataBase + (area << 2));
            if (at != 0) at = rom.reader.ReadAddr(at + (room << 2));
            if (at != 0) at = rom.reader.ReadAddr(at + ItemSpots.ChestList * 4);
            if (at == 0) return found;
            for (; rom.romData[at] != 0; at += 8) found.Add(rom.romData[at] == 2 || rom.romData[at] == 3 ? rom.romData[at + 1] : (byte)0);
            return found;
        }

        void MatchChests() { ChestNumbers.Match(currentArea, currentRoom.Index, currentRoom.GetChestData(), OriginalChests(currentArea, currentRoom.Index)); }

        /// <summary>Whether the chests of the open room are in the player's game, and not only in the original one.</summary>
        bool ChestsInGame { get { return Project.Instance.IsChanged(currentArea, currentRoom.Index, DataType.chestData) || World != null && World.Setups.ContainsKey(HereId) && World.Setups[HereId]["keep"] == "1"; } }

        /// <summary>For the chest editor, where a place is typed.</summary>
        internal void ChestMoved(int from, int to)
        {
            ChestNumbers.Move(HereId, from, to);
            MoveSignal(new Point(from & 63, from >> 6 & 63), new Point(to & 63, to >> 6 & 63));
        }
        internal void ChestGone(int from) { MoveSignal(new Point(from & 63, from >> 6 & 63), null); }
        internal void ChestsEdited() { MatchChests(); }

        /// <summary>Before saving: every chest in the project has a number, also in worlds from before there were any.</summary>
        static void NumberChests()
        {
            var p = Project.Instance;
            var rooms = new HashSet<KeyValuePair<int, int>>(p.PendingRooms(DataType.chestData));
            foreach (var r in rooms)
                p.ChestSpots.Match(r.Key, r.Value, MapManager.Instance.FindRoom(r.Key, r.Value).GetChestData(), OriginalChests(r.Key, r.Value));
            foreach (var r in p.SavedRooms(DataType.chestData).Where(r => !rooms.Contains(r)))
            {
                var d = File.ReadAllBytes(p.FileOf(r.Key, r.Value, DataType.chestData));
                var chests = Enumerable.Range(0, d.Length / 8).Select(i => new ChestData(d[i * 8], d[i * 8 + 1], d[i * 8 + 2], d[i * 8 + 3], (ushort)(d[i * 8 + 4] | d[i * 8 + 5] << 8), (ushort)(d[i * 8 + 6] | d[i * 8 + 7] << 8)));
                p.ChestSpots.Match(r.Key, r.Value, chests, OriginalChests(r.Key, r.Value));
            }
        }
    }
}
