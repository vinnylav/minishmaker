using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using MinishMaker.Core;

namespace MinishMaker.UI
{
    /// <summary>What can be filled in for an item and for a recipe. The keys match tools/hack/items.py in the game's source.</summary>
    static class ItemFields
    {
        const string AboutSignals = "A signal is a name you make up. A gate or a character can wait for it.";

        static KeyValuePair<string, string> Pair(string key, string text) { return new KeyValuePair<string, string>(key, text); }

        static KeyValuePair<string, string>[] With(IEnumerable<KeyValuePair<string, string>> choices, string now, Func<string, string> name)
        {
            // One that isn't on the list, such as from World.txt, stays as it is.
            var all = choices.ToList();
            if (now != "" && !all.Any(c => c.Key == now)) all.Insert(0, Pair(now, name(now)));
            return all.ToArray();
        }

        static string Hearts(int quarters)
        {
            if (quarters == 0) return "None";
            string part = new[] { "", "\u00BC", "\u00BD", "\u00BE" }[quarters % 4], whole = quarters < 4 ? "" : (quarters / 4).ToString();
            return whole + part + (quarters > 4 ? " hearts" : " heart") + (quarters == 80 ? " (all there are)" : "");
        }

        static readonly int[] HeartSteps = { 0, 1, 2, 3, 4, 6, 8, 10, 12, 16, 20, 24, 32, 40, 60, 80 };

        public static IEnumerable<Field> Item(WorldLayout.Item item, IEnumerable<KeyValuePair<string, WorldLayout.Item>> pictures, Action<string, int> draw)
        {
            var o = item.Set;
            var plain = new WorldLayout.Settings();
            yield return new Field { Kind = Field.As.Name, Key = "name", Label = "Name", Length = WorldStory.ItemNameLength, Help = WorldStory.ItemNameLength + " letters fit. Everything that uses the item follows its name." };
            yield return new Field { Kind = Field.As.Own, Key = "picture", Make = wide => { int colors; var pixels = ItemPicture.PixelsOf(item.Key, o, out colors); return new ItemPicture(pixels, colors, wide, pictures) { Change = draw }; } };
            yield return new Field { Kind = Field.As.Name, Key = "text", Label = "Line on the Items page", Length = WorldStory.BagLine, Help = "Empty: the line that the list above shows, which says what the item does." };

            yield return Field.Note("When Link uses it: he takes it in his hand on the Items page, and presses that button. An item that does nothing here is a material.");
            yield return Field.Pick("hearts", "Gives back hearts", With(HeartSteps.Select(q => Pair(q.ToString(), Hearts(q))), o["hearts"], v => v + " quarters of a heart"), WorldStory.ItemHearts(item.Key, plain).ToString());
            yield return Field.Pick("stamina", "Gives back stamina", With(Field.Pairs("0", "None", "2", "A quarter", "4", "Half", "6", "Three quarters", "8", "All of it"), o["stamina"], v => v + " eighths"), WorldStory.ItemStamina(item.Key, plain).ToString());
            yield return Field.Pick("effect", "And for a while", Field.Pairs("", "Nothing more", "strong", "Link hits harder", "tough", "Link gets hurt less", "brave", "Both of these", "tireless", "Nothing costs stamina"));
            yield return Field.Pick("seconds", "How long that lasts", With(Field.Pairs("15", "15 seconds", "30", "30 seconds", "60", "1 minute", "120", "2 minutes", "180", "3 minutes", "300", "5 minutes", "600", "10 minutes"), o["seconds"], v => v + " seconds"), "60");
            yield return new Field { Kind = Field.As.Name, Key = "words", Label = "Shows these words", Length = WorldStory.BagLine, Help = "One line in a message, such as for a letter or a map." };
            yield return Field.Signal("sets", "Using it turns on this signal", AboutSignals);
            yield return Field.Tick("keep", "Link keeps it when he uses it");

            yield return Field.Note("How Link gets it. You can also put it on the map, in a big chest, in a shop, or let someone give it.");
            yield return Field.Pick("from", "Enemies leave it behind", Field.Pairs("", "No enemy", "any", "Any enemy").Concat(Thing.All.Where(t => t.Enemy && !t.Lasting).Select(t => Pair(t.Id, t.Name))).ToArray());
            yield return Field.Number("chance", "In how many of 100 fights", 1, 100, "25");
            yield return Field.Text("found", "Says when Link finds it", "Empty: \"You got ...!\" and the line of the Items page.");
            yield return new Field { Kind = Field.As.Name, Key = "many", Label = "What several are called", Length = WorldStory.ItemNameLength + 4, Help = "Empty: the name with an s." };
        }

        public static IEnumerable<Field> Recipe()
        {
            yield return Field.Note("What goes in the pot, in any order. Up to four things, and the same one can go in more than once.");
            var parts = Field.Pairs("", "Nothing", "food", "Any food", "material", "Any material").Concat(QuestFields.Carried).ToArray();
            for (int i = 0; i < 4; i++) yield return Field.Pick(WorldLayout.RecipeParts[i], new[] { "First", "Second", "Third", "Fourth" }[i], parts);
            yield return Field.Pick("makes", "Makes", QuestFields.Carried);
            yield return Field.Number("amount", "How many of it", 1, 9);
            yield return Field.Signal("when", "Only works once this signal is on", AboutSignals + " This way Link can learn a recipe from someone, or from a letter.");
            yield return Field.Signal("sets", "Cooking it turns on this signal", AboutSignals);
        }

        /// <summary>A few dishes to start from.</summary>
        public static readonly string[][] Dishes =
        {
            // name, hearts, stamina, effect, colors, what goes in, picture
            new[] { "Baked Apple", "6", "", "", "0", "apple", "................|................|.......55.......|......575.......|...111151111....|..11444644411...|.1144466644441..|.1444677644441..|.1446777664431..|.1446676644431..|.1444666444331..|.1344444443321..|..13344433321...|...112222211....|.....11111......|................" },
            new[] { "Mushroom Skewer", "4", "", "", "4", "mushroom wood", "................|............66..|...........688..|..........688...|.......FFF88....|......F999F.....|.....F99C99F....|.....F9999CF....|...FFFF99FF.....|..F999FFF.......|.F99C99F........|.F9999CF........|..FF99F.........|.688FF..........|.88.............|................" },
            new[] { "Forest Stew", "12", "", "", "4", "mushroom herb food", "................|......D.....D...|.....D.....D....|......D.....D...|................|...FFFFFFFFFF...|..F9988899889F..|.F988CC8898889F.|.F899889CC8988F.|.6FFFFFFFFFFFF6.|.67777777777776.|..677777777776..|..667777777766..|...6667777666...|.....666666.....|................" },
            new[] { "Herb Tea", "", "8", "", "2", "herb", "................|......E...E.....|.....E...E......|......E...E.....|................|...FFFFFFFFF....|..F444555444F...|..FF4444444FFFF.|..FEFFFFFFFEF.F.|..FEEEEEEEEDF.F.|..FEEEEEEEDDFFF.|..FEEEEEEEDDF...|...FEEEEEDDF....|....FFFFFFF.....|................|................" },
            new[] { "Hunter's Roast", "10", "", "strong", "4", "meat herb", "................|................|...........FFF..|..........FDDDF.|......FFFFFDDDF.|....FF99977FFF..|...F9988777F....|..F998877777F...|..F988777776F...|..F987777766F...|..F877777666F...|...F7777666F....|....FF666FF.....|.FFFFFFFFFFFFFF.|..FDDDDDDDDDDF..|...FFFFFFFFFF..." },
        };
    }

    /// <summary>The Items tab beside the drawing map: what Link can carry on his Items page, and what the cooking pot makes. They belong to the whole world.</summary>
    public partial class MainWindow
    {
        const int ItemPage = 4;

        FieldPanel itemFields;
        ListBox itemList;
        ToolStripButton itemsButton, recipesButton, copyItem, removeItem, recipeUp, recipeDown;
        WorldLayout.Settings itemShown;
        string itemKey = "";     // the item that is shown
        int recipeAt;            // and the recipe
        int strokes;             // each stroke in the picture is undone by itself
        readonly Dictionary<string, Bitmap> itemIcons = new Dictionary<string, Bitmap>();

        TabPage SetUpItems()
        {
            var page = new TabPage("Items") { UseVisualStyleBackColor = true };
            itemFields = NewFields((key, value) => { if (recipesButton.Checked) ChangeRecipe(key, value); else ChangeItem(key, value); });
            itemList = new ListBox { Dock = DockStyle.Top, Height = 190, IntegralHeight = false, DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 36 };
            itemList.DrawItem += DrawItemRow;
            itemList.SelectedIndexChanged += (s, e) =>
            {
                if (fillingDetails || itemList.SelectedIndex < 0) return;
                int at = itemList.SelectedIndex;
                if (recipesButton.Checked ? at == recipeAt : ItemRows()[at].Key == itemKey) return;
                FinishItem();
                if (recipesButton.Checked) recipeAt = at; else itemKey = ItemRows()[at].Key;
                ShowDetails();
            };
            itemList.KeyDown += (s, e) => { if (e.KeyCode == Keys.Delete && removeItem.Enabled) { TryPlace(RemoveItem); e.Handled = true; } };
            var bar = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, Dock = DockStyle.Top };
            Func<string, string, Action, ToolStripButton> button = (text, tip, act) =>
            {
                var b = new ToolStripButton(text) { DisplayStyle = ToolStripItemDisplayStyle.Text, ToolTipText = tip };
                b.Click += (s, e) => TryPlace(act);
                bar.Items.Add(b);
                return b;
            };
            itemsButton = button("Items", "What Link can carry as items", () => ShowKind(false));
            recipesButton = button("Recipes", "What a cooking pot makes", () => ShowKind(true));
            itemsButton.Checked = true;
            bar.Items.Add(new ToolStripSeparator());
            button("New", "Makes one", () => { FinishItem(); if (recipesButton.Checked) AddRecipe(""); else AddItem(null); });
            copyItem = button("Copy", "Makes another one like this", CopyItem);
            removeItem = button("Remove", "", RemoveItem);
            recipeUp = button("Up", "Higher in this list", () => MoveRecipe(-1));
            recipeDown = button("Down", "Lower in this list", () => MoveRecipe(1));
            page.Controls.Add(itemFields);
            page.Controls.Add(new Splitter { Dock = DockStyle.Top, Height = 5, MinSize = 76, MinExtra = 120 });
            page.Controls.Add(itemList);
            page.Controls.Add(bar);
            return page;
        }

        /// <summary>The player's own items first, then the ready-made ones, changed or not.</summary>
        List<WorldLayout.Item> ItemRows()
        {
            return World.Items.Where(i => i.Own).Concat(WorldTables.Bag.Keys.Where(k => k != "stick").Select(k => World.ItemOf(k) ?? new WorldLayout.Item { Key = k })).ToList();
        }

        WorldLayout.Item DetailItem { get { return World == null ? null : ItemRows().FirstOrDefault(i => i.Key == itemKey) ?? ItemRows().First(); } }
        WorldLayout.Settings DetailRecipe { get { return World == null || recipeAt < 0 || recipeAt >= World.Recipes.Count ? null : World.Recipes[recipeAt]; } }

        void ShowKind(bool recipes)
        {
            FinishItem();
            recipesButton.Checked = recipes;
            itemsButton.Checked = !recipes;
            ShowDetails();
        }

        /// <summary>Opens the tab on an item, or on a recipe.</summary>
        public void ShowItem(string key) { itemKey = key; GoToItems(false); }
        public void ShowRecipe(int at) { recipeAt = at; GoToItems(true); }

        void GoToItems(bool recipes)
        {
            recipesButton.Checked = recipes;
            itemsButton.Checked = !recipes;
            detailTabs.SelectedIndex = ItemPage;
            ShowDetails();
        }

        void ShowItems()
        {
            bool recipes = recipesButton.Checked;
            foreach (var b in itemIcons.Values) b.Dispose();
            itemIcons.Clear();
            recipeAt = Math.Max(0, Math.Min(recipeAt, World.Recipes.Count - 1));
            var item = DetailItem;
            itemKey = item.Key;
            var rows = recipes ? World.Recipes.Cast<object>().ToArray() : ItemRows().Cast<object>().ToArray();
            int top = itemList.TopIndex, at = recipes ? recipeAt : ItemRows().FindIndex(i => i.Key == itemKey);
            itemList.BeginUpdate();
            itemList.Items.Clear();
            itemList.Items.AddRange(rows);
            itemList.SelectedIndex = rows.Length == 0 ? -1 : at;
            int fit = Math.Max(1, itemList.ClientSize.Height / itemList.ItemHeight);
            if (rows.Length > 0) itemList.TopIndex = Math.Max(0, Math.Max(at - fit + 1, Math.Min(at, top)));
            itemList.EndUpdate();
            copyItem.Enabled = rows.Length > 0;
            removeItem.Enabled = recipes ? rows.Length > 0 : item.Own;
            recipeUp.Visible = recipeDown.Visible = recipes;
            recipeUp.Enabled = recipeDown.Enabled = rows.Length > 1;

            var starter = Field.Button("Add five dishes to start from", () => TryPlace(AddDishes));
            bool offer = World.Recipes.Count == 0;
            if (recipes)
            {
                if (rows.Length == 0) itemFields.Fill(new[] { Field.Note("Link cooks at a cooking pot: place one from \"Cooking\" in the list of things. A recipe says what goes in and what comes out. Things that fit no recipe can't be cooked."), starter }, new WorldLayout.Settings());
                else itemFields.Fill(ItemFields.Recipe(), DetailRecipe);
                return;
            }
            var show = itemShown = item.Set.Copy();
            show["name"] = item.Name; // a new one has a name too
            var key = item.Key;
            var fields = ItemFields.Item(item, ItemRows().Where(i => i.Key != key && ItemPictureOf(i) != "").Select(i => new KeyValuePair<string, WorldLayout.Item>(i.Name, i)), (pixels, colors) => TryPlace(() => DrawnItem(pixels, colors))).ToList();
            fields.Insert(2, Field.Button("Place it on the map", () => TryPlace(() => PlaceItem(key))));
            for (int i = 0; i < World.Recipes.Count; i++)
                if (World.Recipes[i]["makes"] == key) { int n = i; fields.Add(Field.Button("Recipe: " + PartsOf(World.Recipes[i]), () => TryPlace(() => { FinishItem(); ShowRecipe(n); }))); }
            fields.Add(Field.Button("New recipe that makes it", () => TryPlace(() => { FinishItem(); AddRecipe(key); })));
            if (!item.Own) fields.Add(Field.Button("Back to how the game has it", () => TryPlace(() => { EditDetails("reset item " + key, w => w.Items.RemoveAll(i => i.Key == key)); ShowDetails(); })));
            if (offer) fields.Add(starter);
            itemFields.Fill(fields, show);
        }

        static string ItemPictureOf(WorldLayout.Item i) { int c; return ItemPicture.PixelsOf(i.Key, i.Set, out c); }

        string PartsOf(WorldLayout.Settings recipe)
        {
            var parts = WorldLayout.RecipeParts.Select(k => recipe[k]).Where(p => p != "").Select(p => p == "food" ? "any food" : p == "material" ? "any material" : World.ItemCalled(p) ?? "something removed").ToArray();
            return parts.Length == 0 ? "nothing goes in yet" : string.Join(" + ", parts);
        }

        void DrawItemRow(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= itemList.Items.Count || World == null) return;
            bool on = (e.State & DrawItemState.Selected) != 0;
            using (var b = new SolidBrush(on ? Theme.On : Theme.Field)) e.Graphics.FillRectangle(b, e.Bounds);
            var item = itemList.Items[e.Index] as WorldLayout.Item;
            var recipe = itemList.Items[e.Index] as WorldLayout.Settings;
            string title, below, key;
            if (item != null)
            {
                key = item.Key;
                title = item.Name;
                below = WorldStory.ItemLine(item.Key, item.Set);
            }
            else
            {
                key = recipe["makes"];
                title = World.ItemCalled(key) ?? "Makes nothing yet";
                int many;
                if (int.TryParse(recipe["amount"], out many) && many > 1) title = many + " " + title;
                below = PartsOf(recipe);
            }
            if (key != "" && World.ItemCalled(key) != null)
            {
                Bitmap icon;
                if (!itemIcons.TryGetValue(key, out icon)) itemIcons[key] = icon = ItemPicture.Icon(key, item != null ? item.Set : (World.ItemOf(key) ?? new WorldLayout.Item { Key = key }).Set);
                e.Graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                e.Graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
                e.Graphics.DrawImage(icon, new Rectangle(e.Bounds.X + 3, e.Bounds.Y + 2, 32, 32));
            }
            const TextFormatFlags flags = TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter;
            TextRenderer.DrawText(e.Graphics, title, Theme.Bold, new Rectangle(e.Bounds.X + 40, e.Bounds.Y + 1, e.Bounds.Width - 42, 17), on ? Theme.OnInk : Theme.Ink, flags);
            TextRenderer.DrawText(e.Graphics, below, Theme.Plain, new Rectangle(e.Bounds.X + 40, e.Bounds.Y + 18, e.Bounds.Width - 42, 17), on ? Theme.OnInk : Theme.Dim, flags);
        }

        // ---- changes

        /// <summary>Changes an item. A ready-made one gets a line of its own in the world with its first change.</summary>
        void EditItem(string name, Action<WorldLayout.Settings> act)
        {
            var key = itemKey;
            EditDetails("item " + key + name, w =>
            {
                var item = w.ItemOf(key);
                if (item == null) w.Items.Add(item = new WorldLayout.Item { Key = key });
                act(item.Set);
            });
            Bitmap old;
            if (itemIcons.TryGetValue(key, out old)) { itemIcons.Remove(key); old.Dispose(); }
            int at = ItemRows().FindIndex(i => i.Key == key);
            bool was = fillingDetails;
            fillingDetails = true;
            if (at >= 0 && at < itemList.Items.Count && !recipesButton.Checked) itemList.Items[at] = ItemRows()[at];
            fillingDetails = was;
            itemList.Invalidate();
        }

        void ChangeItem(string key, string value)
        {
            var item = DetailItem;
            if (item == null) return;
            if (key == "name" && (value == "" || value == item.Name)) return;
            if (item.Set[key] == value) return;
            itemShown[key] = value; // what the fields compare with
            EditItem(key, s => s[key] = value);
        }

        void DrawnItem(string pixels, int colors)
        {
            EditItem("picture" + strokes++, s => { s["pixels"] = pixels; s["colors"] = pixels == "" ? "" : colors.ToString(); });
        }

        void ChangeRecipe(string key, string value)
        {
            var recipe = DetailRecipe;
            if (recipe == null) return;
            EditDetails("recipe " + recipeAt + key, w => recipe[key] = value);
            itemList.Invalidate();
        }

        void FinishItem()
        {
            if (itemFields == null || recipesButton.Checked || detailTabs.SelectedIndex != ItemPage || itemFields.Controls.Count == 0) return;
            itemFields.Finish();
        }

        /// <summary>Makes a new item, like another one if there is one to copy.</summary>
        public void AddItem(WorldLayout.Item like)
        {
            Board();
            var key = World.FreeItem();
            if (key == null) throw new InvalidOperationException("There is no more room: a world can have " + (WorldLayout.LastItem - WorldLayout.FirstItem + 1) + " items of your own. Remove one first.");
            var taken = new HashSet<string>(ItemRows().Select(i => WorldLayout.Same(i.Name)));
            Func<string, string> free = name => Enumerable.Range(1, 999).Select(n => { var end = n == 1 ? "" : " " + n; return (name.Length + end.Length > WorldStory.ItemNameLength ? name.Substring(0, WorldStory.ItemNameLength - end.Length).TrimEnd() : name) + end; }).First(n => !taken.Contains(WorldLayout.Same(n)));
            EditDetails("new item " + key, w =>
            {
                var item = new WorldLayout.Item { Key = key };
                if (like != null)
                {
                    item.Set = like.Set.Copy();
                    int colors;
                    var pixels = ItemPicture.PixelsOf(like.Key, like.Set, out colors);
                    if (pixels != "") { item.Set["pixels"] = pixels; item.Set["colors"] = colors.ToString(); }
                    if (!like.Own)
                    {
                        item.Set["hearts"] = WorldStory.ItemHearts(like.Key, like.Set).ToString();
                        item.Set["stamina"] = WorldStory.ItemStamina(like.Key, like.Set).ToString();
                    }
                }
                item.Set["name"] = free(like == null ? "New item" : like.Name);
                w.Items.Add(item);
            });
            ShowItem(key);
            var name_ = itemFields.Controls.OfType<TextBox>().FirstOrDefault(b => b.Name == "name");
            if (name_ != null) { name_.Focus(); name_.SelectAll(); }
        }

        public void AddRecipe(string makes)
        {
            Board();
            if (World.Recipes.Count >= WorldStory.MaxRecipes) throw new InvalidOperationException("A world can have " + WorldStory.MaxRecipes + " recipes.");
            EditDetails("new recipe " + World.Recipes.Count, w => { var r = new WorldLayout.Settings(); r["makes"] = makes; w.Recipes.Add(r); });
            ShowRecipe(World.Recipes.Count - 1);
        }

        void CopyItem()
        {
            FinishItem();
            if (!recipesButton.Checked) { AddItem(DetailItem); return; }
            var recipe = DetailRecipe;
            EditDetails("copy recipe " + World.Recipes.Count, w => w.Recipes.Insert(recipeAt + 1, recipe.Copy()));
            ShowRecipe(recipeAt + 1);
        }

        void RemoveItem()
        {
            if (recipesButton.Checked)
            {
                var recipe = DetailRecipe;
                EditDetails("remove recipe", w => w.Recipes.Remove(recipe));
                ShowDetails();
                statusText.Text = "Recipe removed. Undo brings it back.";
                return;
            }
            var item = DetailItem;
            int things = World.Things.Count(t => t.Name == item.Key), recipes = 0, uses = 0;
            EditDetails("remove item " + item.Key, w =>
            {
                recipes = w.Recipes.RemoveAll(r => r["makes"] == item.Key || WorldLayout.RecipeParts.Any(k => r[k] == item.Key));
                w.Things.RemoveAll(t => t.Name == item.Key);
                foreach (var u in w.UsesOf(item.Key).ToList()) { u.Key[u.Value] = ""; uses++; }
                w.Items.RemoveAll(i => i.Key == item.Key);
            });
            ShowDetails();
            var also = new[] { things == 0 ? "" : things + " on the map", recipes == 0 ? "" : recipes + (recipes == 1 ? " recipe" : " recipes"), uses == 0 ? "" : uses + (uses == 1 ? " place" : " places") + " that gave or wanted it" }.Where(p => p != "").ToArray();
            statusText.Text = item.Name + " removed" + (also.Length == 0 ? "" : ", with " + string.Join(", ", also)) + ". Undo brings it back.";
        }

        void MoveRecipe(int way)
        {
            var recipe = DetailRecipe;
            int from = recipeAt, to = from + way;
            if (recipe == null || to < 0 || to >= World.Recipes.Count) return;
            EditDetails("move recipe", w => { w.Recipes.RemoveAt(from); w.Recipes.Insert(to, recipe); });
            recipeAt = to;
            ShowDetails();
        }

        void PlaceItem(string key)
        {
            FinishItem();
            detailTile = null;
            detailTabs.SelectedIndex = 0;
            ShowDetails();
            var name = Thing.NameOf(key);
            Arm(new Offer { Name = name, Put = t => { Board().PutThing(currentArea, currentRoom.Index, t, Thing.Find(key)); statusText.Text = name + " placed."; } });
        }

        /// <summary>A few dishes with their recipes, all as one step to undo.</summary>
        public void AddDishes()
        {
            FinishItem();
            if (World.Items.Count(i => i.Own) + ItemFields.Dishes.Length > WorldLayout.LastItem - WorldLayout.FirstItem + 1) throw new InvalidOperationException("There is no room for five more items.");
            string first = null;
            EditDetails("dishes " + strokes++, w =>
            {
                foreach (var d in ItemFields.Dishes)
                {
                    var item = new WorldLayout.Item { Key = w.FreeItem() };
                    item.Set["name"] = d[0];
                    item.Set["hearts"] = d[1];
                    item.Set["stamina"] = d[2];
                    item.Set["effect"] = d[3];
                    item.Set["colors"] = d[4];
                    item.Set["pixels"] = d[6].Replace("|", "").Replace('.', '0');
                    w.Items.Add(item);
                    first = first ?? item.Key;
                    var recipe = new WorldLayout.Settings();
                    var parts = d[5].Split(' ');
                    for (int i = 0; i < parts.Length; i++) recipe[WorldLayout.RecipeParts[i]] = parts[i];
                    recipe["makes"] = item.Key;
                    w.Recipes.Add(recipe);
                }
            });
            itemKey = first;
            recipeAt = 0;
            ShowDetails();
            statusText.Text = "Five dishes and their recipes added. Change them as you like. Place a cooking pot, from \"Cooking\" in the list of things.";
        }
    }
}
