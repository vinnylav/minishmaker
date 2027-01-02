using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using MinishMaker.Core;

namespace MinishMaker.UI
{
    /// <summary>
    /// The panel beside the drawing map while "Place things" is on. It takes the place of the tiles, and sets up the thing
    /// that was clicked, the room, and the room's cutscenes.
    /// </summary>
    public partial class MainWindow
    {
        Panel detailPanel;
        Splitter detailSplitter;
        TabControl detailTabs;
        Label detailTitle;
        FieldPanel thingFields, roomFields, stepFields;
        ListBox stepList;
        ComboBox sceneBox;
        ToolStrip sceneBar, stepBar;
        ToolStripItem[] needScene, needStep;

        Point? detailTile;                 // the mark that is shown
        string detailKey = "thing";        // and which one of that tile, see MapMark.Key
        string sceneName;                  // the cutscene that is shown
        int stepAt;                        // 0 is how it starts, then the steps
        string detailRoom;                 // the room that the panel is about
        Action<int, int, Point> placePick; // waits for a click on the map
        bool fillingDetails;

        void SetUpDetails()
        {
            detailPanel = new Panel { Dock = DockStyle.Right, Width = 330, Visible = false, BackColor = SystemColors.Control };
            detailSplitter = new Splitter { Dock = DockStyle.Right, Width = 6, MinSize = 240, MinExtra = 150, Visible = false };
            detailTabs = new FlatTabs { Dock = DockStyle.Fill, HideTabs = true };
            detailPanel.Controls.Add(detailTabs);

            var one = new TabPage("This thing") { UseVisualStyleBackColor = true };
            detailTitle = new Label { Dock = DockStyle.Top, Height = 26, TextAlign = ContentAlignment.MiddleLeft, Font = Theme.Bold, Padding = new Padding(5, 0, 0, 0) };
            thingFields = NewFields(ChangeThing);
            one.Controls.Add(thingFields);
            one.Controls.Add(detailTitle);
            SetUpThingList(one);
            var back = new Button { Text = "Back to drawing", Dock = DockStyle.Bottom, Height = 28 };
            back.Click += (s, e) => placeButton.Checked = false;
            detailPanel.Controls.Add(back);

            var room = new TabPage("This room") { UseVisualStyleBackColor = true };
            roomFields = NewFields((key, value) => { if (key == "keep") value = WorldDungeons.Setting(World, detailRoom, value == "1"); if (!ChangePhase(key, value) && !ChangeEvent(key, value)) EditDetails("room " + detailRoom + key, w => w.SetupOf(detailRoom)[key] = value); });
            room.Controls.Add(roomFields);

            var scenes = new TabPage("Cutscenes") { UseVisualStyleBackColor = true };
            stepFields = NewFields(ChangeStep);
            stepFields.Dock = DockStyle.Bottom;
            stepFields.Height = 290;
            stepList = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false, HorizontalScrollbar = true };
            stepList.SelectedIndexChanged += (s, e) =>
            {
                if (fillingDetails || stepList.SelectedIndex < 0 || stepList.SelectedIndex == stepAt) return;
                stepFields.Finish();
                stepAt = stepList.SelectedIndex;
                ShowStep();
            };
            stepList.KeyDown += (s, e) => { if (e.KeyCode == Keys.Delete) { TryPlace(RemoveStep); e.Handled = true; } };
            sceneBar = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, Dock = DockStyle.Top };
            stepBar = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, Dock = DockStyle.Top };
            Func<ToolStrip, string, string, Action, ToolStripItem> button = (bar, text, tip, act) =>
            {
                var b = new ToolStripButton(text) { DisplayStyle = ToolStripItemDisplayStyle.Text, ToolTipText = tip };
                b.Click += (s, e) => TryPlace(act);
                bar.Items.Add(b);
                return b;
            };
            button(sceneBar, "New", "Makes a cutscene in this room", () => NewScene(null));
            needScene = new[] { button(sceneBar, "Rename", "", RenameScene), button(sceneBar, "Remove", "", RemoveScene) };
            sceneBox = new ComboBox { Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList };
            sceneBox.SelectedIndexChanged += (s, e) =>
            {
                if (fillingDetails || sceneBox.SelectedIndex < 0) return;
                stepFields.Finish();
                sceneName = sceneBox.Text;
                stepAt = 0;
                ShowDetails();
            };
            var add = new ToolStripDropDownButton("Add step") { DisplayStyle = ToolStripItemDisplayStyle.Text, ToolTipText = "Goes after the step that is picked" };
            foreach (var q in StoryFields.Steps) { var what = q.Key; add.DropDownItems.Add(q.Value, null, (s, e) => TryPlace(() => AddStep(what))); }
            stepBar.Items.Add(add);
            needStep = new[]
            {
                button(stepBar, "Up", "Plays it earlier", () => MoveStep(-1)), button(stepBar, "Down", "Plays it later", () => MoveStep(1)),
                button(stepBar, "Copy", "Puts a second one after it", CopyStep), button(stepBar, "Remove", "", RemoveStep)
            };
            needScene = needScene.Concat(new ToolStripItem[] { add }).ToArray();
            var clothes = new ToolStripDropDownButton("Link's clothes") { DisplayStyle = ToolStripItemDisplayStyle.Text, ToolTipText = "What Link wears in a cutscene, at the start and once he finds his hat" };
            clothes.DropDownItems.Add("-"); // or it would not open the first time
            clothes.DropDownOpening += (s, e) => FillClothes(clothes.DropDownItems);
            sceneBar.Items.Add(clothes);
            scenes.Controls.Add(stepList);
            scenes.Controls.Add(new Splitter { Dock = DockStyle.Bottom, Height = 5, MinSize = 80, MinExtra = 60 });
            scenes.Controls.Add(stepFields);
            scenes.Controls.Add(stepBar);
            scenes.Controls.Add(sceneBox);
            scenes.Controls.Add(sceneBar);

            detailTabs.TabPages.AddRange(new[] { one, room, scenes, SetUpQuests(), SetUpItems(), SetUpSprites() });
            detailTabs.SelectedIndexChanged += (s, e) => { FinishDetails(); ShowDetails(); };
            Controls.Add(detailSplitter);
            Controls.Add(detailPanel);
            placeButton.CheckedChanged += (s, e) =>
            {
                FinishDetails();
                CancelPick();
                if (!placeButton.Checked) detailTile = null;
                ShowDetailPanel();
            };
        }

        FieldPanel NewFields(Action<string, string> change)
        {
            var p = new FieldPanel { Dock = DockStyle.Fill, PickPlace = f => PickPlace(), PickPath = PickPath, PlaceText = StoryFields.PlaceText };
            p.Change = (key, value) => TryPlace(() => change(key, value));
            p.Signals = () => worldWindow == null ? new string[0] : worldWindow.SignalNames();
            return p;
        }

        /// <summary>The panels from the middle of the window outward.</summary>
        Control[] DockOrder() { return new Control[] { mapPanel, originalNote, detailSplitter, detailPanel, tileSplitter, tilePanel, rail, hintBar, optionBar, roomSplitter, roomPanel }; }

        void ShowDetailPanel()
        {
            bool on = placeButton.Checked && currentRoom != null, docked = tilePanel.Parent == this;
            if (detailPanel.Visible == on && (!docked || tilePanel.Visible == !on)) { if (on) ShowDetails(); return; }
            SuspendLayout();
            if (docked)
            {
                tilePanel.Visible = tileSplitter.Visible = !on; // nothing is drawn while things are placed
                detailPanel.Dock = detailSplitter.Dock = tilePanel.Dock;
            }
            detailPanel.Visible = detailSplitter.Visible = on;
            ResumeLayout(true);
            if (on) ShowDetails();
        }

        // ---- what is shown

        WorldLayout World { get { return worldWindow == null ? null : worldWindow.Layout_; } }

        WorldLayout.PlacedThing DetailThing
        {
            get { return worldWindow == null || detailTile == null || detailKey != "thing" || currentRoom == null ? null : worldWindow.ThingAt(currentArea, currentRoom.Index, detailTile.Value); }
        }

        WorldLayout.Scene DetailScene
        {
            get { return World == null || sceneName == null ? null : World.Scenes.FirstOrDefault(s => s.Room == detailRoom && s.Name == sceneName); }
        }

        WorldLayout.Step DetailStep { get { var s = DetailScene; return s == null || stepAt < 1 || stepAt > s.Steps.Count ? null : s.Steps[stepAt - 1]; } }

        KeyValuePair<string, string>[] ScenesHere() { return World.Scenes.Where(s => s.Room == detailRoom).Select(s => new KeyValuePair<string, string>(s.Name, s.Name)).ToArray(); }

        KeyValuePair<string, string>[] WhoIsHere()
        {
            return new[] { "Link" }.Concat(World.Things.Where(t => t.Room == detailRoom && WorldStory.People.Contains(t.Name) && t.Set["id"] != "").Select(t => t.Set["id"]))
                .Select(n => new KeyValuePair<string, string>(n, n)).ToArray();
        }

        /// <summary>Shows the settings of the thing on this tile.</summary>
        public void ShowThing(Point t)
        {
            ShowMark("thing", t);
        }

        /// <summary>Fills the panel from the World board. Nothing may be typed in it at that time, see FinishDetails.</summary>
        public void ShowDetails()
        {
            if (detailPanel == null || !placeButton.Checked || currentRoom == null || worldWindow == null || fillingDetails) return;
            if (placePick != null) return; // another room is open only to pick a place in it
            fillingDetails = true;
            var id = WorldWindow.IdOf(currentArea, currentRoom.Index);
            if (detailRoom != id) { detailRoom = id; detailTile = null; sceneName = null; stepAt = 0; }
            if (detailTabs.SelectedIndex == 0)
            {
                RefreshOffers();
                var thing = DetailThing;
                var mark = DetailMark;
                var fields = thing == null ? null : StoryFields.Of(thing.Name, ScenesHere(), thing.Set);
                detailTitle.Text = mark == null ? "Nothing picked" : fields != null ? Thing.NameOf(thing) : mark.Name;
                ShowThingList(mark == null);
                if (mark == null) thingFields.Fill(new[] { Field.Note("Click a tile to put something there. Click anything that is marked on the map to see and change its properties here.") }, new WorldLayout.Settings());
                else thingFields.Fill((fields ?? mark.Fields).Concat(thing != null && thing.Name == "person" ? PersonExtras(thing) : new Field[0]).Concat(fields != null && ItemSpots.CanBe(thing.Name) && (thing.Name != "metal" || thing.Set["shape"] == "chest") ? SpotFields(thing.Set) : new Field[0]).Concat(fields != null ? MagnetFields(thing.Name) : new Field[0]).Concat(ButtonsOf(mark, detailTile.Value)), fields != null ? thing.Set : mark.Values);
            }
            else if (detailTabs.SelectedIndex == 1) roomFields.Fill(StoryFields.RoomOf(World.Dungeons()).Concat(new[] { Field.Button("Day and night in the whole world...", () => { worldWindow.AskTime(this); ShowDetails(); }) }).Concat(EventFields()).Concat(PhaseFields()), RoomValues());
            else if (detailTabs.SelectedIndex == QuestPage) ShowQuest();
            else if (detailTabs.SelectedIndex == ItemPage) ShowItems();
            else if (detailTabs.SelectedIndex == SpritePage) spritePanel.ShowNow();
            else ShowScene();
            fillingDetails = false;
            mapGridBox.Invalidate();
        }

        void ShowScene()
        {
            var names = ScenesHere().Select(s => s.Key).ToArray();
            if (!names.Contains(sceneName)) { sceneName = names.FirstOrDefault(); stepAt = 0; }
            sceneBox.Items.Clear();
            sceneBox.Items.AddRange(names);
            sceneBox.SelectedIndex = Array.IndexOf(names, sceneName);
            sceneBox.Enabled = names.Length > 0;
            foreach (var b in needScene) b.Enabled = names.Length > 0;
            var scene = DetailScene;
            stepAt = scene == null ? 0 : Math.Min(stepAt, scene.Steps.Count);
            FillSteps();
            ShowStep();
        }

        void FillSteps()
        {
            var scene = DetailScene;
            bool was = fillingDetails;
            fillingDetails = true;
            stepList.BeginUpdate();
            stepList.Items.Clear();
            if (scene != null)
            {
                stepList.Items.Add(HowItStarts(scene));
                for (int i = 0; i < scene.Steps.Count; i++) stepList.Items.Add((i + 1) + ". " + StoryFields.Describe(scene.Steps[i]));
                stepList.SelectedIndex = stepAt;
            }
            stepList.EndUpdate();
            fillingDetails = was;
        }

        string HowItStarts(WorldLayout.Scene scene)
        {
            if (scene.Set["start"] == "game") return "Starts a new game: the very first thing" + (scene.Room == World.StartId ? "" : " (but the game starts in another room)");
            if (scene.Set["start"] == "enter") return "Starts when Link comes in";
            var by = World.Things.FirstOrDefault(t => t.Room == scene.Room && WorldLayout.Same(t.Set["scene"]) == WorldLayout.Same(scene.Name));
            switch (by == null ? "" : by.Name)
            {
                case "person": return "Starts after Link talks to " + by.Set["id"];
                case "teacher": return "Starts once Link has learned the skill from " + by.Set["id"];
                case "game": return "Starts when Link wins the game of " + by.Set["id"];
                case "sign": return "Starts after Link reads the sign";
                case "button": return "Starts when Link steps on the button";
                case "spot": return "Starts when Link walks over the marked spot";
                default: return "Nothing starts it yet (click here)";
            }
        }

        void ShowStep()
        {
            var scene = DetailScene;
            var step = DetailStep;
            foreach (var b in needStep) b.Enabled = step != null;
            if (scene == null) stepFields.Fill(new[] { Field.Note("A cutscene is a list of steps that play one after the other. Press \"New\" to make one in this room.") }, new WorldLayout.Settings());
            else if (step == null) stepFields.Fill(scene.Set["start"] == "game" ? StoryFields.Opening().Concat(StartHere()) : StoryFields.Start, scene.Set);
            else stepFields.Fill(StoryFields.OfStep(step.What, WhoIsHere(), ScenesHere()).Concat(step.What == "item" ? SpotFields(step.Set) : step.What == "clothes" ? new[] { OutfitButton() } : new Field[0]), step.Set);
            mapGridBox.Invalidate();
        }

        /// <summary>All that puts an outfit on Link, in one menu.</summary>
        void FillClothes(ToolStripItemCollection items)
        {
            items.Clear();
            Action<string, string, bool, Action> add = (text, tip, on, act) => items.Add(new ToolStripMenuItem(text, null, (s, e) => TryPlace(act)) { ToolTipText = tip, Enabled = on });
            Action<string, string, string, bool, Action<WorldLayout, string>> pick = (text, name, now, hat, set) =>
            {
                var menu = new ToolStripMenuItem(text);
                foreach (var o in StoryFields.OutfitNames(hat))
                {
                    var key = o.Key;
                    menu.DropDownItems.Add(new ToolStripMenuItem(o.Value, null, (s, e) => TryPlace(() => EditDetails(name, w => set(w, key)))) { Checked = key == now });
                }
                items.Add(menu);
            };
            add("Change them in this cutscene", "Adds the step \"Change Link's outfit\" after the one that is picked", DetailScene != null, () => AddStep("clothes"));
            pick("At the start of the game", "start outfit", World.StartOutfit, false, (w, key) => w.StartOutfit = key);
            pick("Once he finds his hat", "outfit with the hat", World.CapOutfit, true, (w, key) => w.CapOutfit = key);
            items.Add(new ToolStripSeparator());
            add("Make or draw outfits...", "", true, () => { PickSide(SpritePage); spritePanel.ShowOutfits(); });
            items.Add(new ToolStripMenuItem("Link has no hat until he finds it on the map. That needs no outfit.") { Enabled = false });
        }

        Field OutfitButton() { return Field.Button("Make or draw outfits...", () => { PickSide(SpritePage); spritePanel.ShowOutfits(); }); }

        // ---- changes

        /// <summary>One change to the World board. Changes with the same name in a row are undone together, such as the letters of a sentence.</summary>
        void EditDetails(string name, Action<WorldLayout> act)
        {
            Board().Edit(name, currentArea, currentRoom.Index, act);
            mapGridBox.Invalidate();
        }

        void ChangeThing(string key, string value)
        {
            var thing = DetailThing;
            if (thing == null || !Thing.IsStory(thing.Name))
            {
                var mark = DetailMark;
                // Later, because the panel shows something else then.
                if (mark != null) BeginInvoke((Action)(() => TryPlace(() => { try { mark.Change(key, value); } finally { if (key != "sets") ShowDetails(); } })));
                return;
            }
            if (key == "id")
            {
                var old = thing.Set["id"];
                if (value == "" || WorldLayout.Same(value) == "link" || WorldLayout.Same(value) == WorldStory.Narrator || World.Things.Any(t => t != thing && t.Room == thing.Room && WorldLayout.Same(t.Set["id"]) == WorldLayout.Same(value)))
                    statusText.Text = value == "" ? "Every character needs a name, so that cutscenes can call them." : WorldLayout.Same(value) == WorldStory.Narrator ? "Cutscenes already have a narrator. Pick another name." : "Someone in this room is already called " + value + ".";
                else EditDetails("id", w =>
                {
                    var was = WorldLayout.WhoIs(thing);
                    thing.Set["id"] = value;
                    foreach (var q in w.Quests)
                        foreach (var part in new[] { "giver", "ender" }.Where(k => q.Set[k] == was)) q.Set[part] = WorldLayout.WhoIs(thing);
                    foreach (var q in w.Scenes.Where(s => s.Room == thing.Room).SelectMany(s => s.Steps).Where(q => old != "" && WorldLayout.Same(q.Set["who"]) == WorldLayout.Same(old))) q.Set["who"] = value;
                });
                return;
            }
            bool more = StoryFields.ShowsMore(key, thing.Set[key], value);
            EditDetails("thing " + detailTile + key, w =>
            {
                thing.Set[key] = value;
                // A fusion without a signal does nothing, so it gets one that gates and chests can pick.
                if (more && key == "fuse" && value != "" && thing.Set["fused"] == "" && thing.Set["id"] != "") thing.Set["fused"] = "fused with " + thing.Set["id"];
            });
            if (more) BeginInvoke((Action)ShowDetails); // later, because this fills the panel anew
            if (thing.Name == "boss" && key == "look") BeginInvoke((Action)ShowDetails); // some have no size or health to pick
        }

        void ChangeStep(string key, string value)
        {
            var scene = DetailScene;
            var step = DetailStep;
            if (scene == null) return;
            var set = step == null ? scene.Set : step.Set;
            EditDetails("step " + sceneName + stepAt + key, w =>
            {
                set[key] = value;
                if (key == "who" && step != null && step.What == "camera") set["x"] = set["y"] = "";
            });
            FillSteps();
            if (key == "start" && step == null || key == "who" && step != null && step.What == "camera") BeginInvoke((Action)ShowDetails);
        }

        /// <summary>Finishes what is still being typed.</summary>
        public void FinishDetails()
        {
            if (detailPanel == null || worldWindow == null || currentRoom == null || fillingDetails || placePick != null) return;
            if (DetailThing != null) thingFields.Finish();
            FinishItem();
        }

        // ---- cutscenes

        string NewSceneName()
        {
            for (int n = 1; ; n++)
                if (!World.Scenes.Any(s => s.Room == detailRoom && WorldLayout.Same(s.Name) == "scene " + n)) return "Scene " + n;
        }

        /// <summary>Makes a cutscene. With a tile, it starts when Link walks over that tile.</summary>
        public void NewScene(Point? spot)
        {
            Board();
            if (!placeButton.Checked) placeButton.Checked = true;
            ShowDetails();
            var name = NewSceneName();
            var room = detailRoom;
            if (spot != null) worldWindow.PutStory(currentArea, currentRoom.Index, spot.Value, "spot", s => { s["scene"] = name; s["w"] = s["h"] = "2"; });
            EditDetails("new scene " + name, w =>
            {
                var scene = new WorldLayout.Scene { Name = name, Room = room };
                if (spot == null) scene.Set["start"] = "enter";
                w.Scenes.Add(scene);
            });
            sceneName = name;
            stepAt = 0;
            detailTabs.SelectedIndex = 2;
            ShowDetails();
            statusText.Text = "Use \"Add step\" to say what happens.";
        }

        /// <summary>For a cutscene that opens a new game: where Link stands then.</summary>
        IEnumerable<Field> StartHere()
        {
            bool here = World.StartId == detailRoom;
            yield return Field.Note(here ? "The game starts in this room, at column " + (World.StartX + 1) + ", row " + (World.StartY + 1) + "." : World.StartRoom == null ? "The game has no start yet, so this can't play." : "Now the game starts in " + World.StartId + ", so this doesn't play. Put the start in this room.");
            yield return Field.Button(here ? "Move the start..." : "Start the game in this room...", () => PickTile("Click where Link starts the game. Esc cancels.", false, (area, room, to) =>
            {
                OnMarks(() => worldWindow.StartAt(area, room, to));
                ShowDetails();
                statusText.Text = "A new game starts at column " + (to.X + 1) + ", row " + (to.Y + 1) + ".";
            }));
        }

        /// <summary>Shows the cutscene that opens a new game, and makes it first if there is none.</summary>
        void OpeningScene()
        {
            var has = World.Scenes.FirstOrDefault(s => s.Room == HereId && s.Set["start"] == "game");
            if (has == null)
            {
                NewScene(null);
                var made = World.Scenes.First(s => s.Room == detailRoom && s.Name == sceneName);
                EditDetails("opening", w => { var s = w.Scenes.First(q => q.Room == made.Room && q.Name == made.Name); s.Set["start"] = "game"; });
            }
            else { Board(); detailRoom = HereId; sceneName = has.Name; stepAt = 0; if (!placeButton.Checked) placeButton.Checked = true; detailTabs.SelectedIndex = 2; }
            ShowDetails();
        }

        void RenameScene()
        {
            var name = worldWindow.Ask("Rename the cutscene", "What is it called?", sceneName, this);
            if (name == null || name == sceneName) return;
            if (World.Scenes.Any(s => s.Room == detailRoom && s != DetailScene && WorldLayout.Same(s.Name) == WorldLayout.Same(name))) throw new InvalidOperationException("This room already has a cutscene called " + name + ".");
            var scene = DetailScene;
            EditDetails("rename", w =>
            {
                foreach (var t in w.Things.Where(t => t.Room == scene.Room && WorldLayout.Same(t.Set["scene"]) == WorldLayout.Same(scene.Name))) t.Set["scene"] = name;
                scene.Name = name;
            });
            sceneName = name;
            ShowDetails();
        }

        void RemoveScene()
        {
            var scene = DetailScene;
            EditDetails("remove scene", w =>
            {
                w.Scenes.Remove(scene);
                foreach (var t in w.Things.Where(t => t.Room == scene.Room && WorldLayout.Same(t.Set["scene"]) == WorldLayout.Same(scene.Name))) t.Set["scene"] = "";
            });
            ShowDetails();
            statusText.Text = scene.Name + " removed. Undo brings it back.";
        }

        public void AddStep(string what)
        {
            var scene = DetailScene;
            var step = new WorldLayout.Step { What = what };
            var before = DetailStep;
            // The same person usually goes on.
            if (before != null && before.Set["who"] != "" && new[] { "say", "ask", "walk", "face", "emote", "jump", "show", "hide", "put" }.Contains(what) && (before.Set["who"] != WorldStory.Narrator || WorldStory.CanNarrate(what))) step.Set["who"] = before.Set["who"];
            else if (WorldStory.CanNarrate(what) && (before == null || !WorldStory.CanNarrate(before.What))) { var who = WhoIsHere(); step.Set["who"] = who.Length > 1 ? who[1].Key : WorldStory.Narrator; }
            if (what == "item") step.Set["item"] = "rupee-20";
            EditDetails("add step", w => scene.Steps.Insert(stepAt, step));
            stepAt++;
            ShowDetails();
            if (what == "walk" || what == "put" || what == "warp") PickPlace();
            else { var box = stepFields.Controls.OfType<TextBox>().FirstOrDefault(); if (box != null) box.Focus(); }
        }

        void MoveStep(int way)
        {
            var scene = DetailScene;
            int from = stepAt - 1, to = from + way;
            if (to < 0 || to >= scene.Steps.Count) return;
            EditDetails("move step", w => { var s = scene.Steps[from]; scene.Steps.RemoveAt(from); scene.Steps.Insert(to, s); });
            stepAt += way;
            ShowDetails();
        }

        void CopyStep()
        {
            var scene = DetailScene;
            var step = DetailStep;
            EditDetails("copy step", w => scene.Steps.Insert(stepAt, new WorldLayout.Step { What = step.What, Set = step.Set.Copy() }));
            stepAt++;
            ShowDetails();
        }

        void RemoveStep()
        {
            var scene = DetailScene;
            var step = DetailStep;
            if (step == null) return;
            EditDetails("remove step", w => scene.Steps.Remove(step));
            if (stepAt > scene.Steps.Count) stepAt--;
            ShowDetails();
        }

        // ---- picking a place

        void PickPlace()
        {
            var step = DetailStep;
            if (step == null) return;
            var home = pickHome = detailRoom;
            bool away = step.What == "warp";
            statusText.Text = away ? "Open the room that Link goes to, and click the tile he arrives on. Esc cancels." : "Now click the tile on the map. Esc cancels.";
            placePick = (area, room, t) =>
            {
                var id = WorldWindow.IdOf(area, room);
                if (!away && id != home) { statusText.Text = "That is another room. Click a tile in " + home + ", or press Esc."; return; }
                if (away) worldWindow.PlaceRoom(area, room); // so that it is part of the game
                GoHome(home); // first, while the panel still waits, so that it keeps its step
                placePick = null;
                step = StepAgain(home, step);
                if (step != null) worldWindow.Edit("place", currentArea, currentRoom.Index, w =>
                {
                    step.Set["x"] = t.X.ToString();
                    step.Set["y"] = t.Y.ToString();
                    if (away) step.Set["room"] = id;
                    if (step.What == "camera") step.Set["who"] = "";
                });
                statusText.Text = "Column " + (t.X + 1) + ", row " + (t.Y + 1) + (away ? " in " + id : "") + " picked.";
                ShowDetails();
            };
            mapGridBox.Invalidate();
        }

        /// <summary>The path of a minecart or platform: a click for each stop, until the last one is clicked again.</summary>
        void PickPath()
        {
            var thing = DetailThing;
            if (thing == null) return;
            var home = pickHome = detailRoom;
            var at = detailTile.Value;
            var path = new List<Point>();
            bool rails = thing.Name == "minecart";
            pathPick = new KeyValuePair<Point, List<Point>>(new Point(thing.X, thing.Y), path);
            statusText.Text = (rails ? "Click where the rails turn, then where they end." : "Click each place that it goes to.") + " Click the last one again when you are done. Esc cancels.";
            placePick = (area, room, t) =>
            {
                if (WorldWindow.IdOf(area, room) != home) { statusText.Text = "That is another room. Click a tile in " + home + ", or press Esc."; return; }
                var last = path.Count > 0 ? path[path.Count - 1] : new Point(thing.X, thing.Y);
                if (t != last)
                {
                    // Rails only turn at right angles: the corner comes by itself.
                    if (rails && t.X != last.X && t.Y != last.Y) path.Add(new Point(t.X, last.Y));
                    path.Add(t);
                    statusText.Text = path.Count + (path.Count == 1 ? " stop. " : " stops. ") + "Click the next one, or this one again when you are done. Esc cancels.";
                    return;
                }
                placePick = null;
                pathPick = null;
                detailTile = at;
                thing = DetailThing; // an undo may have read the board anew since
                if (thing != null && path.Count > 0) EditDetails("path", w => thing.Set["path"] = WorldLayout.PathText(path));
                statusText.Text = path.Count == 0 ? "The path is as it was." : "The path has " + path.Count + (path.Count == 1 ? " stop." : " stops.");
                ShowDetails();
            };
            mapGridBox.Invalidate();
        }

        KeyValuePair<Point, List<Point>>? pathPick; // the path that is being clicked

        void DrawPath(Graphics g, Point from, List<Point> path, Color color, int width, int height)
        {
            if (path.Count == 0) return;
            Func<Point, Point> middle = p => new Point(p.X * 16 + width * 8, p.Y * 16 + height * 8);
            using (var pen = new Pen(color, 3) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dot }) g.DrawLines(pen, new[] { from }.Concat(path).Select(middle).ToArray());
            using (var fill = new SolidBrush(color))
                foreach (var p in path.Select(middle)) { g.FillEllipse(fill, p.X - 4, p.Y - 4, 8, 8); g.DrawEllipse(Pens.Black, p.X - 4, p.Y - 4, 8, 8); }
        }

        /// <summary>The same step, also when an undo has read the board anew since.</summary>
        WorldLayout.Step StepAgain(string home, WorldLayout.Step step)
        {
            if (World.Scenes.Any(s => s.Steps.Contains(step))) return step;
            var scene = World.Scenes.FirstOrDefault(s => s.Room == home && s.Name == sceneName);
            return scene == null || stepAt < 1 || stepAt > scene.Steps.Count || scene.Steps[stepAt - 1].What != step.What ? null : scene.Steps[stepAt - 1];
        }

        void GoHome(string home)
        {
            var id = home.Split('-').Select(n => Convert.ToInt32(n, 16)).ToArray();
            if (currentArea != id[0] || currentRoom.Index != id[1]) ChangeRoom(id[0], id[1]);
        }

        bool CancelPick()
        {
            if (placePick == null) return false;
            placePick = null;
            pathPick = null;
            if (pickHome != null) GoHome(pickHome);
            statusText.Text = "No place picked.";
            ShowDetails();
            mapGridBox.Invalidate();
            return true;
        }

        // ---- on the map

        /// <summary>Areas of gates and spots, the picked thing, and the ways that people walk in the shown cutscene.</summary>
        void DrawDetails(Graphics g)
        {
            var id = WorldWindow.IdOf(currentArea, currentRoom.Index);
            foreach (var t in World.Things.Where(t => t.Room == id))
            {
                var r = WorldWindow.AreaOf(t);
                if (r.IsEmpty) continue;
                using (var pen = new Pen(Thing.ColorOf(t.Name), 2) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash }) g.DrawRectangle(pen, r.X * 16 + 1, r.Y * 16 + 1, r.Width * 16 - 2, r.Height * 16 - 2);
            }
            foreach (var t in World.Things.Where(t => t.Room == id && t.Set["path"] != "" && (pathPick == null || pathPick.Value.Key != new Point(t.X, t.Y))))
            {
                var r = WorldWindow.AreaOf(t);
                DrawPath(g, new Point(t.X, t.Y), WorldLayout.PathOf(t.Set["path"]), Color.FromArgb(200, Thing.ColorOf(t.Name)), Math.Max(1, r.Width), Math.Max(1, r.Height));
            }
            if (pathPick != null && pickHome == id) DrawPath(g, pathPick.Value.Key, pathPick.Value.Value, Color.White, 1, 1);
            if (!placeButton.Checked) return;
            var thing = DetailThing;
            if (detailTabs.SelectedIndex == 0 && DetailMark != null)
            {
                var spot = thing == null ? detailTile.Value : new Point(thing.X, thing.Y);
                using (var pen = new Pen(Color.White, 2)) g.DrawRectangle(pen, spot.X * 16 - 1, spot.Y * 16 - 1, 18, 18);
            }
            var scene = DetailScene;
            if (detailTabs.SelectedIndex != 2 || scene == null || scene.Room != id) return;
            var at = World.Things.Where(t => t.Room == id && WorldStory.People.Contains(t.Name) && t.Set["id"] != "").GroupBy(t => WorldLayout.Same(t.Set["id"])).ToDictionary(t => t.Key, t => new Point(t.First().X, t.First().Y));
            for (int i = 0; i < scene.Steps.Count; i++)
            {
                var q = scene.Steps[i];
                if (q.What == "warp" || q.Set["x"] == "") continue;
                var to = new Point(int.Parse(q.Set["x"]), int.Parse(q.Set["y"]));
                var who = q.What == "camera" ? "camera" : q.Set["who"] == "" ? "link" : WorldLayout.Same(q.Set["who"]);
                var color = i + 1 == stepAt ? Color.White : who == "camera" ? Color.SkyBlue : who == "link" ? Color.PaleGreen : Color.Gold;
                Point from;
                if (q.What == "walk" && at.TryGetValue(who, out from))
                    using (var pen = new Pen(color, 2) { EndCap = System.Drawing.Drawing2D.LineCap.ArrowAnchor }) g.DrawLine(pen, from.X * 16 + 8, from.Y * 16 + 8, to.X * 16 + 8, to.Y * 16 + 8);
                at[who] = to;
                using (var fill = new SolidBrush(color)) g.FillEllipse(fill, to.X * 16 + 1, to.Y * 16 + 1, 14, 14);
                g.DrawEllipse(Pens.Black, to.X * 16 + 1, to.Y * 16 + 1, 14, 14);
                using (var font = new Font(FontFamily.GenericSansSerif, 8, FontStyle.Bold, GraphicsUnit.Pixel))
                using (var middle = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip })
                    g.DrawString((i + 1).ToString(), font, Brushes.Black, new RectangleF(to.X * 16 - 4, to.Y * 16, 24, 17), middle);
            }
        }
    }

    public partial class WorldWindow
    {
        string lastEdit; // what the newest undo step is about, so that typing makes one step
        Timer checkSoon;

        public Core.WorldLayout Layout_ { get { return world; } }

        /// <summary>A change to what was filled in. The room joins the board if it isn't on it.</summary>
        public void Edit(string name, int area, int room, Action<Core.WorldLayout> act)
        {
            if (world.Find(IdOf(area, room)) == null) PlaceRoom(area, room);
            Edit(name, act);
        }

        /// <summary>A change to the whole world.</summary>
        void Edit(string name, Action<Core.WorldLayout> act)
        {
            if (name != lastEdit) Remember();
            lastEdit = name;
            act(world);
            ItemSpots.GiveNumbers(world);
            dirty = true;
            Text = "World (not saved)";
            // Looking for mistakes takes a moment in a large world, so it waits until the typing stops.
            if (checkSoon == null)
            {
                checkSoon = new Timer { Interval = 500 };
                checkSoon.Tick += (s, e) => { checkSoon.Stop(); if (!IsDisposed) CheckAgain(); };
            }
            checkSoon.Stop();
            checkSoon.Start();
        }

        /// <summary>How day and night go in this world.</summary>
        internal void AskTime(IWin32Window owner = null)
        {
            using (var f = new Form { Text = "Day and night", ClientSize = new Size(400, 380), FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false, Font = Theme.Plain })
            {
                var fields = new FieldPanel { Dock = DockStyle.Fill };
                fields.Change = (key, value) => Edit("time " + key, w => w.Time[key] = value);
                var close = new Button { Text = "Close", Dock = DockStyle.Bottom, Height = 30, DialogResult = DialogResult.OK };
                f.Controls.Add(fields);
                f.Controls.Add(close);
                f.AcceptButton = f.CancelButton = close;
                f.Shown += (s, e) => { fields.Fill(StoryFields.Time, world.Time); Theme.Apply(f); };
                f.ShowDialog(owner ?? this);
            }
        }

        /// <summary>Undo and redo for the drawing map's own buttons.</summary>
        public bool StepBack(bool again)
        {
            var from = again ? redo : undo;
            if (from.Count == 0) return false;
            Step(from, again ? undo : redo);
            return true;
        }

        public string[] SignalNames()
        {
            var found = new SortedDictionary<string, string>(StringComparer.Ordinal);
            Action<string, Core.WorldLayout.PlacedRoom> add = (s, r) => found[Core.WorldLayout.Same(s)] = s;
            world.Signals(add, add);
            return found.Values.ToArray();
        }

        static readonly string[] Sized = { "door", "key-door", "boss-door", "spot", "warmth", "block", "platform", "metal", Core.Magnet.Tiles };

        /// <summary>The tiles that a gate or a spot covers, or an empty box.</summary>
        public static Rectangle AreaOf(Core.WorldLayout.PlacedThing t)
        {
            if (t.Name == "great-fairy") return new Rectangle(t.X - 1, t.Y + 3, 3, 2);
            if (t.Name == "light") { var size = WorldStory.LightSize(t.Set); return size[0] * size[1] == 1 ? Rectangle.Empty : new Rectangle(t.X, t.Y, size[0], size[1]); }
            if (!Sized.Contains(t.Name) || (t.Name == "metal" && t.Set["shape"] == "chest")) return Rectangle.Empty;
            int w, h;
            if (!int.TryParse(t.Set["w"], out w) && t.Name == "platform") w = 2;
            if (!int.TryParse(t.Set["h"], out h) && t.Name == "platform") h = 2;
            return new Rectangle(t.X, t.Y, Math.Max(1, w), Math.Max(1, h));
        }

        static readonly string[] Switches = { "switch", "button", "lever", "pull-lever", "torch", "eye" };

        /// <summary>Puts down a character, sign, switch and so on, with settings to start from.</summary>
        public Core.WorldLayout.PlacedThing PutStory(int area, int room, Point t, string name, Action<Core.WorldLayout.Settings> fill = null)
        {
            var r = PlaceRoom(area, room);
            if (name == "great-fairy" && (t.Y + 4 >= r.H || t.X < 1 || t.X + 1 >= r.W)) throw new InvalidOperationException("The Great Fairy needs four rows of tiles below her for Link to stand on. Put her higher up.");
            var old = world.Things.LastOrDefault(q => q.Room == r.Id && q.X == t.X && q.Y == t.Y);
            if (world.Things.Count(q => q.Room == r.Id && q != old && Thing.IsStory(q.Name)) >= Thing.MaxStory)
                throw new InvalidOperationException("A room can have " + Thing.MaxStory + " characters, signs, switches and gates at most.");
            var thing = new Core.WorldLayout.PlacedThing { Room = r.Id, Name = name, X = t.X, Y = t.Y };
            if (old != null && old.Name == name) thing.Set = old.Set.Copy(); // only its look changes
            if (Switches.Contains(name) || name == "rule")
            {
                var taken = SignalNames().Select(Core.WorldLayout.Same).ToList();
                if (thing.Set["sets"] == "") thing.Set["sets"] = Enumerable.Range(1, 999).Select(n => name.Replace("pull-", "") + " " + n).First(n => !taken.Contains(n));
            }
            else if (name == "boss" && thing.Set["sets"] == "")
            {
                var taken = SignalNames().Select(Core.WorldLayout.Same).ToList();
                int n = Enumerable.Range(1, 999).First(i => !taken.Contains("boss " + i + " beaten") && !taken.Contains("boss " + i + " calm"));
                thing.Set["sets"] = "boss " + n + " beaten";
                thing.Set["calm"] = "boss " + n + " calm";
            }
            else if (name == "door" && thing.Set["when"] == "")
            {
                // Most likely it belongs to the switch that was placed just before.
                var by = world.Things.LastOrDefault(q => q.Room == r.Id && (Switches.Contains(q.Name) || q.Name == "rule" || q.Name == "boss") && q.Set["sets"] != "");
                thing.Set["when"] = by != null && by.Set["calm"] != "" ? by.Set["calm"] : by != null ? by.Set["sets"] : world.SetupOf(r.Id)["beaten"];
            }
            if (name == "rule" && thing.Set["in1"] == "")
            {
                // It starts with the switches of the room that nothing waits for yet.
                var used = new HashSet<string>();
                world.Signals((s, q) => { }, (s, q) => used.Add(Core.WorldLayout.Same(s)));
                var free = world.Things.Where(q => q.Room == r.Id && Switches.Contains(q.Name) && q.Set["sets"] != "" && !used.Contains(Core.WorldLayout.Same(q.Set["sets"]))).Select(q => q.Set["sets"]).Distinct().Take(5).ToList();
                for (int i = 0; i < free.Count; i++) thing.Set["in" + (i + 1)] = free[i];
            }
            if (name == "for-sale" && thing.Set["sells"] == "") { thing.Set["sells"] = QuestFields.First; thing.Set["price"] = "10"; }
            if (fill != null) fill(thing.Set);
            if (WorldStory.People.Contains(name) && thing.Set["look"] == "") thing.Set["look"] = name == "teacher" ? "swordsman" : name == "game" ? "tingle" : "";
            if (WorldStory.People.Contains(name) && thing.Set["id"] == "")
            {
                var plain = People.Find(thing.Set["look"]).Name.Split(',')[0];
                var names = world.Things.Where(q => q.Room == r.Id && q != old).Select(q => Core.WorldLayout.Same(q.Set["id"])).ToList();
                thing.Set["id"] = Enumerable.Range(1, 99).Select(n => n == 1 ? plain : plain + " " + n).First(n => !names.Contains(Core.WorldLayout.Same(n)));
            }
            Remember();
            world.Things.Remove(old);
            world.Things.Add(thing);
            Changed();
            return thing;
        }
    }
}
