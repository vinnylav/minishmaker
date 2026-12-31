using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using MinishMaker.Core;

namespace MinishMaker.UI
{
    /// <summary>What can be filled in for a quest and for a trade. The keys match tools/hack/trade.py in the game's source.</summary>
    static class QuestFields
    {
        /// <summary>What Link can carry on his Items page in this world, under the names it has here.</summary>
        public static KeyValuePair<string, string>[] Carried
        {
            get
            {
                var w = Thing.World();
                return GamePack.Bag.Keys.Where(k => k != "stick").Concat(w == null ? new string[0] : w.Items.Where(i => i.Own && WorldLayout.ItemNumber(i.Key) != 0).Select(i => i.Key))
                    .Select(k => new KeyValuePair<string, string>(k, Thing.NameOf(k))).ToArray();
            }
        }

        static KeyValuePair<string, string>[] BagThings { get { return GamePack.Bag.ContainsKey("stick") ? Field.Pairs("stick", "Stick").Concat(Carried).ToArray() : Carried; } }

        /// <summary>What a new shop or trader has until something else is picked.</summary>
        public static string First { get { return GamePack.Bag.ContainsKey("apple") ? "apple" : "heart"; } }

        /// <summary>Everything that Link can be given: the game's items, supplies, food and materials.</summary>
        public static KeyValuePair<string, string>[] Goods { get { return Supplies.Concat(BagThings).ToArray(); } }

        static readonly KeyValuePair<string, string>[] Supplies = StoryFields.Items
            .Concat(Field.Pairs("heart", "Heart", "arrows-10", "10 arrows", "arrows-30", "30 arrows", "red-potion", "Red potion (in a bottle he has)", "blue-potion", "Blue potion (in a bottle he has)",
                "milk", "Milk (in a bottle he has)", "bottled-fairy", "Fairy (in a bottle he has)")).ToArray();

        static KeyValuePair<string, string>[] Wants { get { return Field.Pairs("", "Nothing").Concat(BagThings).ToArray(); } }
        static readonly KeyValuePair<string, string>[] Stock = Field.Pairs("", "As many as he likes", "once", "Only once");
        const string AboutAmount = "Only for food and materials. Other things come one at a time.", AboutFill = "{item} and {price} are filled in for you. Empty: the usual question.";

        static Field Amount(string key, string label) { var f = Field.Number(key, label, 1, 99); f.Help = AboutAmount; return f; }
        static Field Rupees(string key, string label) { var f = Field.Number(key, label, 0, 999); f.Help = "Link's first wallet holds 100 rupees. Bigger wallets hold 300, 500 and 999."; return f; }

        /// <summary>The fields of something for sale, or of a character who sells or trades.</summary>
        public static IEnumerable<Field> Trade(bool shop)
        {
            if (shop) yield return Field.Note("Link walks up to it and presses A. It asks him first, and Link pays if he says yes.");
            else yield return Field.Note("Selling and trading. First comes what they say, then this question.");
            yield return Field.Pick("sells", shop ? "For sale" : "Gives Link", shop ? Goods.Skip(1).ToArray() : Goods, "", shop ? "" : "With \"Nothing\", Link only pays, such as at a toll gate.");
            yield return Amount("amount", "How many (food, materials and sticks)");
            yield return Rupees("price", "Price in rupees");
            yield return Field.Pick("wants", "And Link hands over", Wants);
            yield return Field.Number("count", "How many of those", 1, 99);
            yield return Field.Pick("stock", "Link can do this", Stock);
            yield return Field.Text("ask", "Asks", AboutFill);
            yield return Field.Text("poor", "Says when Link can't pay");
            yield return Field.Text("thanks", "Says afterward");
            yield return Field.Signal("sold", "This turns on the signal", "A signal is a name you make up. A gate or another character can wait for it.");
        }

        public static readonly string[] TradeKeys = { "sells", "amount", "price", "wants", "count", "stock", "ask", "poor", "thanks", "sold" };

        public static IEnumerable<Field> Quest(KeyValuePair<string, string>[] people)
        {
            const string signals = "A signal is a name you make up. Switches, spots, characters, beaten enemies and cutscenes can turn one on.";
            yield return Field.Pick("giver", "Who gives it", Field.Pairs("", "Nobody (a signal starts it)").Concat(people).ToArray());
            yield return Field.Text("offer", "Says to offer it");
            yield return Field.Tick("ask", "Asks yes or no, so Link can say no");
            yield return Field.Text("yes", "Says when Link accepts");
            yield return Field.Text("no", "Says when Link says no");
            yield return Field.Pick("start", "Gives Link right away", Goods);
            yield return Amount("startcount", "How many (food, materials and sticks)");

            yield return Field.Note("What Link has to do. Pick one or more:");
            yield return Field.Signal("need", "This signal has to be on", signals);
            yield return Field.Signal("need2", "And this one", signals);
            yield return Field.Signal("need3", "And this one", signals);
            yield return Field.Pick("wants", "Bring", Wants);
            yield return Field.Number("count", "How many of those", 1, 99);
            yield return Rupees("price", "Pay, in rupees");
            yield return Field.Text("waiting", "Says while it isn't done");

            yield return Field.Note("How it ends");
            yield return Field.Pick("ender", "Who Link goes back to", Field.Pairs("", "The one who gave it", "self", "Nobody: it ends by itself").Concat(people).ToArray());
            yield return Field.Text("thanks", "Says at the end");
            yield return Field.Pick("item", "Reward", Goods);
            yield return Amount("amount", "How many (food, materials and sticks)");
            yield return Rupees("rupees", "Rupees as well");

            yield return Field.Note("On the Quests page of the menu. Leave these empty for the usual words.");
            yield return Field.Text("goal", "What to do");
            yield return Field.Text("ready", "Once all is done", "Such as where to go for the reward");
            yield return Field.Text("over", "After the end");

            yield return Field.Signal("when", "Only offered once this signal is on", signals + " To offer it after another quest, pick that quest's \"(done)\".");
            yield return Field.Signal("unless", "Not offered once this signal is on", signals);
        }
    }

    /// <summary>The Quests tab beside the drawing map. Quests belong to the whole world, not to a room.</summary>
    public partial class MainWindow
    {
        const int QuestPage = 3;

        FieldPanel questFields;
        ComboBox questBox;
        ToolStripItem[] needQuest;
        string questName;

        WorldLayout.Quest DetailQuest { get { return World == null ? null : World.Quests.FirstOrDefault(q => q.Name == questName) ?? World.Quests.FirstOrDefault(); } }

        TabPage SetUpQuests()
        {
            var page = new TabPage("Quests") { UseVisualStyleBackColor = true };
            questFields = NewFields(ChangeQuest);
            var bar = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, Dock = DockStyle.Top };
            Func<string, string, Action, ToolStripItem> button = (text, tip, act) =>
            {
                var b = new ToolStripButton(text) { DisplayStyle = ToolStripItemDisplayStyle.Text, ToolTipText = tip };
                b.Click += (s, e) => TryPlace(act);
                bar.Items.Add(b);
                return b;
            };
            button("New", "Makes a quest", () => NewQuest(null));
            needQuest = new[]
            {
                button("Rename", "", RenameQuest), button("Remove", "", RemoveQuest),
                button("Up", "Higher on the Quests page of the menu", () => MoveQuest(-1)), button("Down", "Lower on the Quests page of the menu", () => MoveQuest(1))
            };
            questBox = new ComboBox { Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList };
            questBox.SelectedIndexChanged += (s, e) =>
            {
                if (fillingDetails || questBox.SelectedIndex < 0) return;
                questName = questBox.Text;
                ShowDetails();
            };
            page.Controls.Add(questFields);
            page.Controls.Add(questBox);
            page.Controls.Add(bar);
            return page;
        }

        /// <summary>Every character of the world that has a name, the ones in the open room first.</summary>
        KeyValuePair<string, string>[] Everyone()
        {
            return World.Things.Where(t => t.Name == "person" && t.Set["id"] != "").OrderBy(t => t.Room == detailRoom ? 0 : 1).ThenBy(t => t.Room, StringComparer.Ordinal)
                .Select(t => new KeyValuePair<string, string>(WorldLayout.WhoIs(t), t.Set["id"] + " (" + (t.Room == detailRoom ? "this room" : worldWindow.RoomName(t.Room)) + ")")).ToArray();
        }

        void ShowQuest()
        {
            var quest = DetailQuest;
            questName = quest == null ? null : quest.Name;
            questBox.Items.Clear();
            questBox.Items.AddRange(World.Quests.Select(q => (object)q.Name).ToArray());
            questBox.SelectedIndex = quest == null ? -1 : World.Quests.IndexOf(quest);
            questBox.Enabled = quest != null;
            foreach (var b in needQuest) b.Enabled = quest != null;
            if (quest == null)
            {
                questFields.Fill(new[] { Field.Note("Quests show on the Quests page of the game's menu. A character gives one, Link does what they ask, and goes back for the reward. Place a character first, then press \"New\".") }, new WorldLayout.Settings());
                return;
            }
            var fields = QuestFields.Quest(Everyone()).ToList();
            var giver = World.Person(quest.Set["giver"]);
            if (giver != null) fields.Insert(1, Field.Button("Show " + giver.Set["id"] + " on the map", () => TryPlace(() => ShowPerson(giver))));
            fields.Add(Field.Note("Other things can wait for this quest: use the signals \"" + WorldLayout.Accepted(quest.Name) + "\" and \"" + WorldLayout.Done(quest.Name) + "\" anywhere."));
            fields.AddRange(SpotFields(quest.Set));
            questFields.Fill(fields, quest.Set);
        }

        void ShowPerson(WorldLayout.PlacedThing person)
        {
            GoHome(person.Room);
            ShowTile(person.X, person.Y);
            ShowThing(new Point(person.X, person.Y));
        }

        /// <summary>Makes a quest. With a character, they give it.</summary>
        public void NewQuest(WorldLayout.PlacedThing giver)
        {
            Board();
            if (!placeButton.Checked) placeButton.Checked = true;
            FinishDetails();
            var name = Enumerable.Range(1, 999).Select(n => "Quest " + n).First(n => World.Quests.All(q => WorldLayout.Same(q.Name) != WorldLayout.Same(n)));
            name = worldWindow.Ask("New quest", "What is it called? This is its name on the Quests page.", name, this);
            if (name == null) return;
            AddQuest(name, giver);
        }

        public void AddQuest(string name, WorldLayout.PlacedThing giver)
        {
            name = FreeQuestName(name, null);
            EditDetails("new quest " + name, w =>
            {
                var quest = new WorldLayout.Quest { Name = name };
                if (giver != null) quest.Set["giver"] = WorldLayout.WhoIs(giver);
                w.Quests.Add(quest);
            });
            ShowQuestNamed(name);
        }

        void ShowQuestNamed(string name)
        {
            questName = name;
            detailTabs.SelectedIndex = QuestPage;
            ShowDetails();
        }

        string FreeQuestName(string name, WorldLayout.Quest but)
        {
            name = name.Replace("|", "/").Trim();
            if (name == "") throw new InvalidOperationException("A quest needs a name.");
            if (name.Length > 24) throw new InvalidOperationException("\"" + name + "\" is too long for the Quests page. 24 letters fit.");
            if (World.Quests.Any(q => q != but && WorldLayout.Same(q.Name) == WorldLayout.Same(name))) throw new InvalidOperationException("There is already a quest called " + name + ".");
            return name;
        }

        void RenameQuest()
        {
            var name = worldWindow.Ask("Rename the quest", "What is it called?", questName, this);
            if (name == null || name == questName) return;
            RenameQuestTo(name);
        }

        public void RenameQuestTo(string name)
        {
            var quest = DetailQuest;
            name = FreeQuestName(name, quest);
            EditDetails("rename quest", w =>
            {
                w.RenameSignal(WorldLayout.Accepted(quest.Name), WorldLayout.Accepted(name));
                w.RenameSignal(WorldLayout.Done(quest.Name), WorldLayout.Done(name));
                quest.Name = name;
            });
            questName = name;
            ShowDetails();
        }

        void RemoveQuest()
        {
            var quest = DetailQuest;
            EditDetails("remove quest " + quest.Name, w => w.Quests.Remove(quest));
            ShowDetails();
            statusText.Text = quest.Name + " removed. Undo brings it back.";
        }

        void MoveQuest(int way)
        {
            var quest = DetailQuest;
            int from = World.Quests.IndexOf(quest), to = from + way;
            if (to < 0 || to >= World.Quests.Count) return;
            EditDetails("move quest", w => { w.Quests.RemoveAt(from); w.Quests.Insert(to, quest); });
            ShowDetails();
        }

        void ChangeQuest(string key, string value)
        {
            var quest = DetailQuest;
            if (quest == null) return;
            EditDetails("quest " + quest.Name + key, w => quest.Set[key] = value);
            if (key == "giver") BeginInvoke((Action)ShowDetails); // its button is about someone else now
        }

        /// <summary>What a character has besides their own fields: a trade, and the quests that they are part of.</summary>
        IEnumerable<Field> PersonExtras(WorldLayout.PlacedThing person)
        {
            if (WorldLayout.Trades(person.Set))
            {
                foreach (var f in QuestFields.Trade(false)) yield return f;
                yield return Field.Button("Stop selling and trading", () => TryPlace(() =>
                {
                    EditDetails("stop trading " + detailTile, w => { foreach (var k in QuestFields.TradeKeys) person.Set[k] = ""; });
                    ShowDetails();
                }));
            }
            else yield return Field.Button("Let them sell or trade something", () => TryPlace(() =>
            {
                EditDetails("trade " + detailTile, w => { person.Set["sells"] = QuestFields.First; person.Set["price"] = "10"; });
                ShowDetails();
            }));
            var who = WorldLayout.WhoIs(person);
            foreach (var quest in World.Quests.Where(q => q.Set["giver"] == who || q.Set["ender"] == who))
            {
                var name = quest.Name;
                yield return Field.Button("Quest: " + name, () => TryPlace(() => { FinishDetails(); ShowQuestNamed(name); }));
            }
            yield return Field.Button("New quest from them", () => TryPlace(() => NewQuest(person)));
        }
    }

    public partial class WorldWindow
    {
        public string RoomName(string id) { var r = world.Find(id); return r == null ? id : NameOf(r); }
    }
}
