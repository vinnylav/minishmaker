using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace MinishMaker.Core
{
    /// <summary>Shops, trades and quests, for src/hackTrade.c in the game's source. It does the same as tools/hack/trade.py there, so change both.</summary>
    partial class WorldStory
    {
        const int BagCode = 0x80, Page = 30, Title = 24, MaxQuests = 200;

        public readonly List<int[]> Trades = new List<int[]>(), Quests = new List<int[]>();

        static int Number(WorldLayout.Settings o, string key, int least, int most, int normal) { return Clamp(Number(Or(o[key], normal.ToString()), normal), least, most); }

        static string Called(string name, int n = 1)
        {
            string[] names;
            if (!WorldTables.Names.TryGetValue(name, out names)) names = new[] { name, name };
            return n > 1 && names[1] != "" ? n + " " + names[1] : names[0];
        }

        static string Cost(int price, string want, int count)
        {
            var parts = new List<string>();
            if (price != 0) parts.Add(price + (price != 1 ? " Rupees" : " Rupee"));
            if (want != "") parts.Add(count > 1 ? Called(want, count) : "1 " + Called(want));
            return parts.Count == 0 ? "nothing" : string.Join(" and ", parts);
        }

        static string FillIn(string text, string item, int amount, int price, string want, int count)
        {
            return Regex.Replace(text, @"\{(item|price)\}", m => m.Value.ToLowerInvariant() == "{item}" ? item == "" ? "" : Called(item, amount) : Cost(price, want, count), RegexOptions.IgnoreCase);
        }

        /// <summary>The thing of the Bag that Link hands over: its number and how many.</summary>
        int[] Wanted(string where, WorldLayout.Settings o, out string name)
        {
            int n;
            name = o["wants"];
            if (name == "") return new[] { 0, 0 };
            if (WorldTables.Bag.TryGetValue(name, out n)) return new[] { BagCode + n, name == "stick" ? 1 : Number(o, "count", 1, 99, 1) };
            Note(where, "Link can't hand over " + name);
            name = "";
            return new[] { 0, 0 };
        }

        /// <summary>An item of the game, and what goes with it, such as which kinstone piece it is.</summary>
        int[] GameItem(string where, string name)
        {
            int item = Item(where, name);
            return new[] { item, item != 0 ? Amount(name) : 0 };
        }

        /// <summary>What Link gets, as a number of the game or of the Bag, and how many.</summary>
        int[] BagOrItem(string where, string name, int amount = 1)
        {
            int n;
            return WorldTables.Bag.TryGetValue(name, out n) ? new[] { BagCode + n, name == "stick" ? 1 : amount } : GameItem(where, name);
        }

        /// <summary>Adds the trade of a thing. Returns its row plus 1, and what it sells.</summary>
        int[] Trade(string where, string name, WorldLayout.Settings o)
        {
            bool shop = name == "for-sale";
            if (!shop && !(name == "person" && WorldLayout.Trades(o))) return new[] { 0, 0 };
            var item = BagOrItem(where, o["sells"], Number(o, "amount", 1, 99, 1));
            if (shop && item[0] == 0)
            {
                Note(where, "nothing is picked to sell, so it is left out");
                return new[] { 0, 0 };
            }
            string sells = item[0] != 0 ? o["sells"] : "", wants;
            int many = item[0] >= BagCode ? item[1] : 1;
            var want = Wanted(where, o, out wants);
            int price = Number(o, "price", 0, 999, 0);
            var ask = Or(o["ask"], price == 0 && want[0] == 0 ? "{item}. Take it?" : shop ? "{item}: {price}. Buy it?" : item[0] != 0 ? "{item} for {price}. Deal?" : "That will be {price}. Pay?");
            Func<string, string> fill = t => FillIn(t, sells, many, price, wants, want[1]);
            int asks = Text(fill(ask), true), poor = Text(fill(Or(o["poor"], "You don't have {price}."))), thanks = Text(fill(o["thanks"]));
            Trades.Add(new[] { asks, poor, thanks, Signal(o["sold"]), price, want[0], want[1], item[0], item[1] });
            return new[] { Trades.Count, item[0] };
        }

        /// <summary>Words for the Quests page: only {Link} works there.</summary>
        int PageText(string text, int width = Page)
        {
            text = Regex.Replace(text, @"\{(?!link\})\w+\}", "", RegexOptions.IgnoreCase);
            return NumberOf(Encode(text == "" ? " " : text, false, width, true));
        }

        /// <summary>The row of a person, from "ROOM NAME".</summary>
        int Someone(string where, string who)
        {
            if (who == "") return 0;
            var p = who.Split(new[] { ' ' }, 2);
            int n = 0;
            if (p.Length < 2 || !Regex.IsMatch(p[0], "^[0-9A-Fa-f]+-[0-9A-Fa-f]+$") || !people.TryGetValue(WorldBuild.KeyOf(p[0]) + " " + p[1].ToLowerInvariant(), out n))
                Note(where, "nobody in " + p[0] + " is called " + (p.Length > 1 ? p[1] : ""));
            return n;
        }

        void CompileQuests()
        {
            var seen = new HashSet<string>();
            foreach (var quest in world.Layout.Quests)
            {
                string name = quest.Name, where = "Quest " + name;
                var o = quest.Set;
                if (!seen.Add(name.ToLowerInvariant())) { Note(where, "left out, because another quest has the same name"); continue; }
                if (Quests.Count >= MaxQuests) throw new InvalidOperationException("There are more than " + MaxQuests + " quests.");
                int giver = Someone(where, o["giver"]);
                int ender = o["ender"] == "self" ? 0 : o["ender"] != "" ? Someone(where, o["ender"]) : giver;
                string wants;
                var want = Wanted(where, o, out wants);
                int price = Number(o, "price", 0, 999, 0);
                var to = ender == 0 ? "" : Or(o["ender"], o["giver"]);
                var back = to.Substring(Math.Min(to.Length, to.IndexOf(' ') + 1));
                var pay = price != 0 || want[0] != 0 ? Cost(price, wants, want[1]) : "";
                var goal = Or(o["goal"], pay != "" && back != "" ? "Bring " + pay + " to " + back + "." : pay != "" ? "Collect " + pay + "." : back != "" ? "Help " + back + "." : name + ".");
                var ready = Or(o["ready"], back != "" ? "Go and talk to " + back + "." : goal);
                var over = Or(o["over"], back != "" ? "You helped " + back + "." : "All done.");
                var reward = BagOrItem(where, o["item"], Number(o, "amount", 1, 99, 1));
                var start = BagOrItem(where, o["start"], Number(o, "startcount", 1, 99, 1));
                bool ask = o["ask"] == "1";
                var offer = Or(o["offer"], ask ? "Will you help me?" : "I need your help.");
                Quests.Add(new[]
                {
                    giver, ender, Signal(WorldLayout.Accepted(name)), Signal(WorldLayout.Done(name)), Signal(o["when"]), Signal(o["unless"]),
                    Signal(o["need"]), Signal(o["need2"]), Signal(o["need3"]), PageText(name.Substring(0, Math.Min(name.Length, Title)), 99), PageText(goal), PageText(ready), PageText(over),
                    Text(offer, ask), Text(o["yes"]), Text(o["no"]), Text(Or(o["waiting"], goal)), Text(Or(o["thanks"], "Thank you!")),
                    Number(o, "rupees", 0, 999, 0), price, ask ? 1 : 0, want[0], want[1], start[0], start[1], reward[0], reward[1], 0
                });
            }
        }
    }
}
