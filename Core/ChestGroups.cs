using System;
using System.Collections.Generic;
using System.Linq;

namespace MinishMaker.Core
{
    /// <summary>
    /// The save remembers opened chests, bombed walls and taken things in lists, and each room belongs to one of them: its chest group.
    /// The original game has a list for each bank of areas. On the World board, rooms can be put in groups of their own instead: their
    /// setting "chestgroup" is its name. Those lists lie one after another in a part of the save that the game never used, each as long as it needs to be.
    /// tools/hack/groups.py in the game's source does the same. Change both together.
    /// </summary>
    class ChestGroups
    {
        public const string Setting = "chestgroup";
        /// <summary>How many things fit in one group of our own, and in all of them together.</summary>
        public const int Most = 240, Space = 444;

        // Local flags that are on from the start of a game, or that our other rooms use.
        static readonly int[] UsedFlags = { 0x3B, 0x3E, 0x6D, 0x80, 0x81, 0x82, 0x83, 0x84, 0x8B, 0x8D, 0x9F };
        const int First = 0x10, End = 0xC0; // the flags of a bank that are given out
        const int AreaInfo = 0x127D30;

        static readonly Dictionary<int, string> GameNames = new Dictionary<int, string>
        {
            { 2, "Overworld" }, { 3, "Houses" }, { 4, "Caves and underground 1" }, { 5, "Caves and underground 2" }, { 6, "Deepwood Shrine" }, { 7, "Cave of Flames" },
            { 8, "Fortress of Winds" }, { 9, "Temple of Droplets" }, { 10, "Palace of Winds" }, { 11, "Dark Hyrule Castle" },
        };

        /// <summary>One group. Number is that of the game's own, or -1 for one that was made.</summary>
        public class Group
        {
            public string Name;
            public int Number;
            public readonly HashSet<int> Flags = new HashSet<int>();
            public readonly List<Use> Uses = new List<Use>();
            public bool Own { get { return Number < 0; } }
            /// <summary>How many more things the game's own group can take.</summary>
            internal int Left { get { return Enumerable.Range(First, End - First).Count(f => !Flags.Contains(f)); } }
        }

        /// <summary>Something that takes a place in a group.</summary>
        public class Use { public int Key, X, Y; public string What; public bool Fits; }

        public const string Chest = "chest", Wall = "bombable wall", Item = "item on the ground", Original = "chest or wall of the original room";

        readonly byte[] rom;
        readonly Dictionary<int, Group> game = new Dictionary<int, Group>();
        readonly List<Group> own = new List<Group>();
        readonly Dictionary<int, Group> moved = new Dictionary<int, Group>();

        public ChestGroups(WorldLayout layout, IEnumerable<int> rooms, byte[] rom, Action<int, string> note)
        {
            this.rom = rom;
            foreach (var name in layout.ChestGroups) Make(name);
            foreach (int key in rooms.OrderBy(k => k))
            {
                var name = NameIn(layout, WorldBuild.IdOf(key));
                if (name == "") continue;
                if (Stays(layout, WorldBuild.IdOf(key))) note(key, "stays in the game's own chest group, because it keeps things of the original game.");
                else moved[key] = Make(name);
            }
        }

        Group Make(string name)
        {
            var found = own.FirstOrDefault(g => g.Name == name);
            if (found == null) own.Add(found = new Group { Name = name, Number = -1 });
            return found;
        }

        static string NameIn(WorldLayout layout, string room)
        {
            WorldLayout.Settings s;
            return layout.Setups.TryGetValue(room, out s) ? s[Setting].Trim() : "";
        }

        /// <summary>Whether a room can't leave the game's own group: what it keeps of the original game looks for its flags there.</summary>
        public static bool Stays(WorldLayout layout, string room)
        {
            WorldLayout.Settings s;
            return layout.Setups.TryGetValue(room, out s) && s["keep"] == "1" || layout.Own.Any(o => o.Key.StartsWith(room + "|") && o.Value["in"] == "1");
        }

        public static int NumberOf(byte[] rom, int area) { return rom[AreaInfo + area * 4 + 2]; }
        public static string NameOf(int number) { string name; return GameNames.TryGetValue(number, out name) ? name : "Other"; }

        /// <summary>The groups: those of the game that can have rooms, and then those that were made.</summary>
        public IEnumerable<Group> All { get { return GameNames.Keys.Concat(game.Keys).Distinct().OrderBy(n => n).Select(Game).Concat(own); } }

        Group Game(int number)
        {
            Group g;
            if (!game.TryGetValue(number, out g))
            {
                game[number] = g = new Group { Name = NameOf(number), Number = number };
                g.Flags.UnionWith(UsedFlags);
            }
            return g;
        }

        public Group Of(int key) { Group g; return moved.TryGetValue(key, out g) ? g : Game(NumberOf(rom, key >> 8)); }

        static int Size(int n) { return n + 3 & ~3; }
        public int SpaceUsed { get { return own.Sum(g => Size(g.Flags.Count)); } }

        /// <summary>How many more things fit in a group.</summary>
        public int Left(Group g) { return g.Own ? Math.Max(0, Math.Min(Most - g.Flags.Count, Space - SpaceUsed + Size(g.Flags.Count) - g.Flags.Count)) : g.Left; }

        /// <summary>Something that has its number already. A group of our own gives every thing a new one.</summary>
        public void Take(int key, int flag, int x, int y, string what)
        {
            var g = Of(key);
            g.Flags.Add(flag);
            g.Uses.Add(new Use { Key = key, X = x, Y = y, What = what, Fits = true });
        }

        /// <summary>A number for something in this room, or -1 if its group is full.</summary>
        public int Free(int key, int x, int y, string what)
        {
            var g = Of(key);
            int flag = Left(g) == 0 ? -1 : g.Own ? g.Flags.Count + 1 : Enumerable.Range(First, End - First).First(f => !g.Flags.Contains(f));
            if (flag > 0) g.Flags.Add(flag);
            g.Uses.Add(new Use { Key = key, X = x, Y = y, What = what, Fits = flag > 0 });
            return flag;
        }

        /// <summary>Tells the rooms of our own groups where their list is, in the row that each has.</summary>
        public void Finish(List<int[]> rows)
        {
            int at = 0;
            var start = new Dictionary<Group, int>();
            foreach (var g in own)
            {
                start[g] = at / 4 + 1;
                at += Size(g.Flags.Count);
            }
            foreach (var row in rows)
            {
                Group g;
                if (moved.TryGetValue(row[0] << 8 | row[1], out g) && g.Flags.Count > 0) row[11] = start[g];
            }
        }
    }
}
