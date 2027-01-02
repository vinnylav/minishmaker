using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace MinishMaker.Core
{
    /// <summary>
    /// The game that Play starts from, with the things that only that game has. It isn't part of MinishMaker: it is two files next to the program.
    /// play-base.bps turns the original game into it, and play-base.txt lists what it adds. Without them everything else works, and Play says what is missing.
    /// </summary>
    public static class GamePack
    {
        public const string PatchName = "play-base.bps", ListName = "play-base.txt";
        const string Missing = "Play needs a game to put your world in: the file " + PatchName + ", next to MinishMaker.exe. It isn't part of MinishMaker, because it is a game of its own.";

        /// <summary>Things on the Items page that the game has from the start, by key: their numbers.</summary>
        public static readonly Dictionary<string, int> Bag = new Dictionary<string, int>();
        /// <summary>The name, how many quarters of a heart and seeds of stamina, and the line on the Items page.</summary>
        public static readonly Dictionary<string, string[]> Ready = new Dictionary<string, string[]>();
        /// <summary>Their pictures, 16 digits for each row, and which set of colors each has.</summary>
        public static readonly Dictionary<string, string> Pictures = new Dictionary<string, string>();
        public static readonly Dictionary<string, int> Colors = new Dictionary<string, int>();
        /// <summary>Objects of the game itself to place, by key: what the list of things calls them.</summary>
        public static readonly Dictionary<string, string> Objects = new Dictionary<string, string>();
        /// <summary>The ones that hand Link the sword.</summary>
        static readonly HashSet<string> swords = new HashSet<string>();
        /// <summary>Items with a recipe to start from: name, hearts, stamina, effect, colors, what goes in, picture.</summary>
        public static readonly List<string[]> Dishes = new List<string[]>();

        static string folder = AppDomain.CurrentDomain.BaseDirectory;

        static GamePack()
        {
            var path = Path.Combine(folder, ListName);
            if (!File.Exists(path)) return;
            foreach (var p in File.ReadAllLines(path).Select(l => l.Split('|')))
                switch (p[0])
                {
                    case "item": // key, number, name, several, hearts, stamina, line, colors, picture
                        Bag[p[1]] = int.Parse(p[2]);
                        WorldTables.Names[p[1]] = new[] { p[3], p[4] };
                        Ready[p[1]] = new[] { p[3], p[5], p[6], p[7] };
                        Colors[p[1]] = int.Parse(p[8]);
                        Pictures[p[1]] = p[9];
                        break;
                    case "object": // key, number, form, name, and "sword" if it hands Link the sword
                        WorldTables.Objects[p[1]] = new[] { int.Parse(p[2]), int.Parse(p[3]) };
                        Objects[p[1]] = p[4];
                        if (p[5] == "sword") swords.Add(p[1]);
                        break;
                    case "sheet":
                    case "sprite":
                    case "original":
                    case "added":
                        Sprites.Read(p);
                        break;
                    case "block":
                    case "lists":
                    case "figure":
                    case "move":
                    case "originaltiles":
                        Figures.Read(p);
                        break;
                    case "dish":
                        Dishes.Add(p.Skip(1).ToArray());
                        break;
                }
        }

        /// <summary>Reads the list, if that hasn't happened yet.</summary>
        public static void Load() { }

        public static bool GivesSword(string thing) { return swords.Contains(thing); }

        /// <summary>Whether someone hands Link the sword. Otherwise he gets it with the hat.</summary>
        public static bool SwordFromSomeone(WorldLayout world)
        {
            return world.Things.Any(t => GivesSword(t.Name)) || world.Quests.Any(q => q.Set["start"] == "sword");
        }

        public static byte[] Patch()
        {
            var path = Path.Combine(folder, PatchName);
            if (!File.Exists(path)) throw new FileNotFoundException(Missing);
            return File.ReadAllBytes(path);
        }
    }
}
