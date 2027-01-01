using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace MinishMaker.Core
{
    /// <summary>
    /// Every place where Link can get an item once, or buy one, is an item spot with a number of its own. The number stays the same when the spot is moved
    /// or holds something else, and no other spot ever gets it, so that a later Randomize mode can tell the spots apart.
    /// Things, quests and steps of cutscenes keep theirs in their settings, and chests keep theirs in ItemSpots.txt, see ChestSpots. What is still as in the original game
    /// needs none: its number comes from its place in the ROM.
    /// A room that is drawn more than once has one number for a spot in all its drawings: the same kind of thing, or a chest, on the same tile of a room is one spot.
    /// </summary>
    static class ItemSpots
    {
        /// <summary>The settings with the number of what is given, of what is sold or given at the start of a quest, and the mark that says it is never shuffled.</summary>
        public const string Number = "spot", Second = "spot2", Never = "noshuffle";
        public const int Chests = 0x20000000, Originals = 0x40000000;
        public const int ChestList = 3; // of a room's lists in the ROM

        /// <summary>The number of something that the original room has.</summary>
        public static int Original(int area, int room, int list, int number) { return Originals | area << 16 | room << 10 | list << 8 | number; }

        /// <summary>The numbers that a thing needs now. What only heals, comes back or can't be picked by the player is no item spot.</summary>
        public static IEnumerable<string> KeysOf(WorldLayout.PlacedThing t)
        {
            bool gives;
            switch (t.Name)
            {
                case "big-chest": case "teacher": case "figurine": case "kinstone": gives = true; break;
                case "person": case "sign": case "boss": case "game": gives = Filled(t.Set["item"]); break;
                case "metal": gives = t.Set["shape"] == "chest"; break;
                case "great-fairy": gives = Filled(t.Set["item"]) && t.Set["item"] != "heal"; break;
                default: gives = WorldTables.Items.ContainsKey(t.Name) || GamePack.GivesSword(t.Name); break;
            }
            if (gives) yield return Number;
            if ((t.Name == "person" || t.Name == "for-sale") && Filled(t.Set["sells"])) yield return Second;
        }

        /// <summary>Whether this kind of thing can be an item spot, also when it gives nothing yet.</summary>
        public static bool CanBe(string name)
        {
            return new[] { "big-chest", "teacher", "figurine", "kinstone", "person", "sign", "boss", "game", "great-fairy", "for-sale", "metal" }.Contains(name) || WorldTables.Items.ContainsKey(name) || GamePack.GivesSword(name);
        }

        static bool Filled(string item) { return item != "" && item != "none"; }

        /// <summary>All settings of the world that hold numbers, with the keys that need one. Also what tells one place from another, or nothing. The order matters: of two with the same number, the first one keeps it.</summary>
        static IEnumerable<Tuple<WorldLayout.Settings, string, string>> All(WorldLayout w)
        {
            Func<WorldLayout.Settings, string, Tuple<WorldLayout.Settings, string, string>> one = (s, k) => Tuple.Create(s, k, "");
            foreach (var t in w.Things) foreach (var k in KeysOf(t)) yield return Tuple.Create(t.Set, k, t.Room + " " + t.X + "," + t.Y + " " + t.Name + " " + k);
            foreach (var q in w.Quests)
            {
                if (Filled(q.Set["item"])) yield return one(q.Set, Number);
                if (Filled(q.Set["start"])) yield return one(q.Set, Second);
            }
            foreach (var s in w.Scenes.SelectMany(s => s.Steps).Where(s => s.What == "item" && Filled(s.Set["item"]))) yield return one(s.Set, Number);
            // Copies of the original game's things. Only those that are items matter, but a number too many does no harm.
            foreach (var o in w.Own.Where(o => o.Key.Contains("+") && o.Value["in"] == "1")) yield return one(o.Value, Number);
        }

        static int Read(string text) { int n; return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out n) && n > 0 && n < Chests ? n : 0; }

        /// <summary>Gives every spot that has none a number, and the copy of a spot one of its own. Says whether there was anything to do.</summary>
        public static bool GiveNumbers(WorldLayout w)
        {
            // A spot that gives nothing at the moment keeps its number too, so those count as well.
            foreach (var s in w.Things.Select(t => t.Set).Concat(w.Quests.Select(q => q.Set)).Concat(w.Scenes.SelectMany(s => s.Steps).Select(s => s.Set)).Concat(w.Own.Values))
                w.NextSpot = Math.Max(w.NextSpot, Math.Max(Read(s[Number]), Read(s[Second])) + 1);
            var seen = new HashSet<int>();
            var places = new Dictionary<string, int>();
            bool any = false;
            foreach (var s in All(w))
            {
                int n = Read(s.Item1[s.Item2]), same;
                if (s.Item3 != "" && places.TryGetValue(s.Item3, out same)) // the same spot in another drawing of the room
                {
                    if (n == same) continue;
                    n = same;
                }
                else
                {
                    bool own = n != 0 && seen.Add(n);
                    if (!own) seen.Add(n = w.NextSpot++);
                    if (s.Item3 != "") places[s.Item3] = n;
                    if (own) continue;
                }
                s.Item1[s.Item2] = n.ToString(CultureInfo.InvariantCulture);
                any = true;
            }
            return any;
        }
    }

    /// <summary>
    /// The numbers of the chests in the rooms' own chest lists. They have a file beside the rooms, because the lists have no place for them:
    /// the last two bytes of a chest mean something to the game.
    /// </summary>
    public class ChestSpots
    {
        public const string FileName = "ItemSpots.txt";
        const string Head = "romods-spots|1";

        class Entry { public string Room; public int X, Y, Number; public bool Never; }

        readonly string folder;
        List<Entry> entries = new List<Entry>();
        int next = 1;
        string saved;

        public ChestSpots(string folder)
        {
            this.folder = folder;
            var path = Path.Combine(folder, FileName);
            saved = File.Exists(path) ? File.ReadAllText(path) : "";
            var c = CultureInfo.InvariantCulture;
            foreach (var p in saved.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(l => l.Split('|')))
                if (p[0] == "next") next = Math.Max(next, int.Parse(p[1], c));
                else if (p[0] == "chest") entries.Add(new Entry { Room = p[1], X = int.Parse(p[2], c), Y = int.Parse(p[3], c), Number = int.Parse(p[4], c), Never = p.Length > 5 && p[5] == ItemSpots.Never });
            foreach (var e in entries.Where(e => e.Number < ItemSpots.Originals)) next = Math.Max(next, e.Number - ItemSpots.Chests + 1);
        }

        public override string ToString()
        {
            if (entries.Count == 0 && next == 1) return "";
            var c = CultureInfo.InvariantCulture;
            var sb = new StringBuilder(Head + "\nnext|" + next.ToString(c) + "\n");
            foreach (var e in entries.OrderBy(e => e.Room, StringComparer.Ordinal).ThenBy(e => e.Number))
                sb.Append(string.Format(c, "chest|{0}|{1}|{2}|{3}{4}\n", e.Room, e.X, e.Y, e.Number, e.Never ? "|" + ItemSpots.Never : ""));
            return sb.ToString();
        }

        public void Save()
        {
            var text = ToString();
            if (text == saved) return;
            var path = Path.Combine(folder, FileName);
            File.WriteAllText(path + ".new", text);
            if (File.Exists(path)) File.Delete(path);
            File.Move(path + ".new", path);
            saved = text;
        }

        static bool IsChest(ChestData c) { return c.type == 2 || c.type == 3; }
        static bool At(Entry e, string room, int place) { return e.Room == room && (e.Y << 6 | e.X) == place; }

        /// <summary>
        /// Matches the numbers of a room with its chests as they are now. A chest without one gets it: the one it has in the original game if it comes from there, or else a new one.
        /// The number of a chest that is gone goes with it. For a room that is drawn more than once, pass the chests of all its drawings together: those on the same tile are one spot.
        /// </summary>
        public void Match(int area, int room, IEnumerable<ChestData> chests, IList<byte> original)
        {
            var id = new WorldLayout.PlacedRoom { Area = area, Room = room }.Id;
            var had = entries.Where(e => e.Room == id).ToList();
            var now = new List<Entry>();
            var fresh = new List<ChestData>();
            foreach (var c in chests.TakeWhile(c => c.type != 0).Where(IsChest).GroupBy(c => c.chestLocation).Select(g => g.First()))
            {
                var e = had.FirstOrDefault(q => At(q, id, c.chestLocation));
                if (e == null) { fresh.Add(c); continue; }
                had.Remove(e);
                now.Add(e);
            }
            foreach (var c in fresh)
            {
                int at = c.chestId == 0 ? -1 : original.IndexOf(c.chestId), number = at < 0 ? 0 : ItemSpots.Original(area, room, ItemSpots.ChestList, at);
                if (number == 0 || now.Any(e => e.Number == number)) number = ItemSpots.Chests + next++;
                now.Add(new Entry { Room = id, X = c.chestLocation & 63, Y = c.chestLocation >> 6 & 63, Number = number });
            }
            entries = entries.Where(e => e.Room != id).Concat(now).ToList();
        }

        /// <summary>A chest that moves takes its number along.</summary>
        public void Move(string room, int from, int to)
        {
            var e = entries.FirstOrDefault(q => At(q, room, from));
            if (e == null) return;
            e.X = to & 63;
            e.Y = to >> 6 & 63;
        }

        /// <summary>The number of the chest on this tile, or 0 if it has none yet.</summary>
        public int NumberAt(string room, int place) { return entries.Where(e => At(e, room, place)).Select(e => e.Number).FirstOrDefault(); }
        public bool NeverAt(string room, int place) { return entries.Any(e => At(e, room, place) && e.Never); }
        public void SetNever(string room, int place, bool never) { foreach (var e in entries.Where(e => At(e, room, place))) e.Never = never; }
    }
}
