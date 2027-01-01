using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace MinishMaker.Core
{
    /// <summary>
    /// Items of our own and recipes for the cooking pot, for src/hackItems.c and src/hackCook.c in the game's source.
    /// It does the same as tools/hack/items.py there, which also explains the settings, so change both.
    /// </summary>
    partial class WorldStory
    {
        public class ItemRow
        {
            public int[] Row = new int[14]; // see WorldItem in include/hackItems.h
            public uint[] Picture = new uint[32];
        }

        public static readonly Dictionary<string, int> Effects = new Dictionary<string, int> { { "strong", 1 }, { "tough", 2 }, { "brave", 3 }, { "tireless", 4 }, { "warm", 5 }, { "cool", 6 } };
        static readonly Dictionary<string, string> EffectWords = new Dictionary<string, string> { { "strong", "stronger" }, { "tough", "tougher" }, { "brave", "strong and tough" }, { "tireless", "tireless" }, { "warm", "warm in the cold" }, { "cool", "cool in the heat" } };
        static readonly Dictionary<string, string> Wears = new Dictionary<string, string> { { "warm", "keeps the cold away" }, { "cool", "keeps the heat away" }, { "both", "keeps cold and heat away" } };
        /// <summary>The sets of colors of the game that the picture of an item can have.</summary>
        public static readonly int[] ItemColorSets = { 0, 2, 4 };
        const int AnyFood = 0xFD, AnyMaterial = 0xFE;
        public const int ItemNameLength = 16, MaxRecipes = 200, BagLine = Line + 2;

        public readonly List<ItemRow> Items = new List<ItemRow>();
        public readonly List<int[]> Recipes = new List<int[]>();
        /// <summary>The number of each thing on the Items page in this world.</summary>
        public readonly Dictionary<string, int> Bag = new Dictionary<string, int>(GamePack.Bag);
        readonly Dictionary<string, string[]> own = new Dictionary<string, string[]>(); // what one is called, and several

        static string Cut(string s, int length) { return s.Length > length ? s.Substring(0, length) : s; }
        static string PlainName(string s) { return Regex.Replace(s, @"[{}|\n]", ""); }

        /// <summary>What an item is called in the game.</summary>
        public static string ItemName(string key, WorldLayout.Settings o)
        {
            string[] ready;
            var usual = GamePack.Ready.TryGetValue(key, out ready) ? ready[0] : "Item " + WorldLayout.ItemNumber(key);
            return Or(Cut(PlainName(Or(o["name"], usual)).Trim(), ItemNameLength).Trim(), "Item " + WorldLayout.ItemNumber(key));
        }

        static int ReadyNumber(string key, int which) { string[] ready; return GamePack.Ready.TryGetValue(key, out ready) ? int.Parse(ready[which]) : 0; }
        public static int ItemHearts(string key, WorldLayout.Settings o) { return Number(o, "hearts", 0, 80, ReadyNumber(key, 1)); }
        public static int ItemStamina(string key, WorldLayout.Settings o) { return Number(o, "stamina", 0, 8, ReadyNumber(key, 2)); }
        static string ItemEffect(WorldLayout.Settings o) { return Effects.ContainsKey(o["effect"]) ? o["effect"] : ""; }
        /// <summary>What an item keeps away only because Link has it: 16 is the cold, 32 the heat.</summary>
        public static int ItemWears(WorldLayout.Settings o) { return o["wear"] == "warm" ? 16 : o["wear"] == "cool" ? 32 : o["wear"] == "both" ? 48 : 0; }
        public static bool IsFood(string key, WorldLayout.Settings o) { return ItemHearts(key, o) != 0 || ItemStamina(key, o) != 0 || ItemEffect(o) != ""; }

        static string Hearts(int quarters)
        {
            // The game's font has no proper stroke for fractions.
            if (quarters < 4) return new[] { "a quarter heart", "half a heart", "0.75 heart" }[quarters - 1];
            return quarters / 4 + new[] { "", ".25", ".5", ".75" }[quarters % 4] + (quarters > 4 ? " hearts" : " heart");
        }

        /// <summary>The line on the Items page: the player's own, or what the item does.</summary>
        public static string ItemLine(string key, WorldLayout.Settings o)
        {
            if (o["text"] != "") return Cut(o["text"], BagLine);
            string name = ItemName(key, o), effect = ItemEffect(o);
            int quarters = ItemHearts(key, o), seeds = ItemStamina(key, o);
            string[] ready;
            if (GamePack.Ready.TryGetValue(key, out ready) && name == ready[0] && quarters == int.Parse(ready[1]) && seeds == int.Parse(ready[2]) && effect == "" && ItemWears(o) == 0) return ready[3];
            var parts = new List<string>();
            if (quarters != 0) parts.Add(Hearts(quarters));
            if (seeds != 0) parts.Add(seeds == 8 ? "full stamina" : "some stamina");
            if (effect != "") parts.Add(EffectWords[effect]);
            if (ItemWears(o) != 0) parts.Add(Wears[o["wear"]]);
            var text = name;
            for (int i = 0; i < parts.Count; i++)
                if (text.Length + 2 + parts[i].Length + 1 <= Line) text += (i == 0 ? ": " : ", ") + parts[i];
            if (parts.Count == 0) text += o["words"] != "" ? ": have a look at it" : ": a material";
            return text + ".";
        }

        /// <summary>The picture as the game's four tiles, or null.</summary>
        static uint[] Tiles(string pixels)
        {
            if (!WorldLayout.IsPicture(pixels)) return null;
            var tiles = new uint[32];
            for (int i = 0; i < 256; i++)
            {
                int x = i % 16, y = i / 16;
                tiles[(y / 8 * 2 + x / 8) * 8 + y % 8] |= Convert.ToUInt32(pixels.Substring(i, 1), 16) << 4 * (x % 8);
            }
            return tiles;
        }

        /// <summary>First of all, because everything else may use them.</summary>
        void CompileItems()
        {
            var rows = new Dictionary<int, ItemRow>();
            foreach (var item in world.Layout.Items)
            {
                var o = item.Set;
                int n = WorldLayout.ItemNumber(item.Key);
                if (n == 0) { Note("Item " + item.Key, "this build doesn't know it, so it is left out"); continue; }
                string name = ItemName(item.Key, o), where = "Item " + name;
                string[] ready;
                bool same = GamePack.Ready.TryGetValue(item.Key, out ready) && name == ready[0];
                var many = Cut(PlainName(Or(o["many"], same ? WorldTables.Names[item.Key][1] : name.EndsWith("s") ? name : name + "s")), ItemNameLength + 4);
                var line = ItemLine(item.Key, o);
                var effect = ItemEffect(o);
                int flags = (o["keep"] == "1" ? 1 : 0) | ItemWears(o), enemy = 0, form = 0, chance = 0;
                if (o["from"] != "")
                {
                    int[] who;
                    if (o["from"] == "any") flags |= 4 | 8;
                    else if (WorldTables.Enemies.TryGetValue(o["from"], out who))
                    {
                        flags |= 4;
                        enemy = who[0];
                        form = who[1];
                    }
                    else Note(where, "this build doesn't know the enemy " + o["from"] + ", so none leaves it behind");
                    if ((flags & 4) != 0) chance = Number(o, "chance", 1, 100, 25);
                }
                var tiles = Tiles(o["pixels"]);
                if (tiles != null) flags |= 2;
                int colors = Number(o, "colors", 0, 4, 4);
                rows[n] = new ItemRow
                {
                    Row = new[]
                    {
                        PageText(name, 99), PageText(line, 99), Text(Or(o["found"], "You got {red}" + name + "{white}!\n" + line)), o["words"] != "" ? Text(Cut(o["words"], BagLine)) : 0, Signal(o["sets"]),
                        effect != "" ? Number(o, "seconds", 5, 600, 60) : 0, ItemHearts(item.Key, o) * 2, ItemStamina(item.Key, o), effect != "" ? Effects[effect] : 0,
                        ItemColorSets.Contains(colors) ? colors : 4, flags, enemy, form, chance
                    },
                    Picture = tiles ?? new uint[32]
                };
                Bag[item.Key] = n;
                own[item.Key] = new[] { name, many };
            }
            for (int n = 0; n <= rows.Keys.DefaultIfEmpty(0).Max(); n++) Items.Add(rows.ContainsKey(n) ? rows[n] : new ItemRow());
        }

        void CompileRecipes()
        {
            var found = new List<int[]>();
            foreach (var o in world.Layout.Recipes)
            {
                string made = o["makes"], where = "Recipe for " + (made != "" ? Called(made) : "nothing");
                int makes;
                if (!Bag.TryGetValue(made, out makes) || makes == 0) { Note(where, "left out, because it makes nothing that Link can carry"); continue; }
                var parts = new List<int>();
                string wrong = null;
                foreach (var part in WorldLayout.RecipeParts.Select(k => o[k]).Where(p => p != ""))
                {
                    int n;
                    if (part == "food") n = AnyFood;
                    else if (part == "material") n = AnyMaterial;
                    else if (!Bag.TryGetValue(part, out n) || n == 0) { wrong = part; break; }
                    parts.Add(n);
                }
                if (wrong != null) { Note(where, "left out, because " + wrong + " can't go in a pot"); continue; }
                if (parts.Count == 0) { Note(where, "left out, because nothing goes in"); continue; }
                if (found.Count == MaxRecipes) { Note(where, "left out, because there are more than " + MaxRecipes + " recipes"); continue; }
                parts.Sort();
                while (parts.Count < 4) parts.Add(0);
                found.Add(parts.Concat(new[] { makes, Number(o, "amount", 1, 9, 1), Signal(o["when"]), Signal(o["sets"]), 0 }).ToArray());
            }
            // The ones that say exactly what goes in come first.
            Recipes.AddRange(found.OrderBy(r => r.Take(4).Count(p => p >= AnyFood)));
        }
    }
}
