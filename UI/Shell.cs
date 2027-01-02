using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using MinishMaker.Core;

namespace MinishMaker.UI
{
    /// <summary>
    /// Where everything sits in the main window. The other files make their own buttons, and this one, which runs last, puts them in place:
    /// tools in the strip beside the map, the options of the picked tool above it, and everything that can be shown or hidden in the Show panel.
    /// A new tool belongs in Tools(), its options in SetUpOptions() and ShowOptions(), its words in ShowHint() (ToolHints.cs), a new overlay in SetUpShow(), and a new thing to place in ThingList.cs.
    /// </summary>
    public partial class MainWindow
    {
        ToolStrip rail, optionBar;
        ToolStripButton drawTool, worldTab, roomTab, showButton, packButton;
        ToolStripLabel toolName, pickedLook, sizeLabel, fillLabel, wallLabel, stepsLabel;
        readonly ToolStripButton[] stepButtons = new ToolStripButton[3];
        int hillSteps = 1; // how many levels a stroke with a cliff tile draws
        ToolStripButton bucketEdges;
        ToolStripLabel layerLabel;
        ToolStripDropDownButton sizeList, layerList; // in place of the buttons, where the window is too narrow for those
        bool trailFits;
        readonly ToolStripButton[] wallButtons = new ToolStripButton[4];
        readonly List<ToolStripButton> sizeButtons = new List<ToolStripButton>();
        readonly List<ToolStripItem> selectOptions = new List<ToolStripItem>(), autoOptions = new List<ToolStripItem>(), stampOptions = new List<ToolStripItem>();
        readonly ToolStripButton[] fillWays = new ToolStripButton[2], layerButtons = new ToolStripButton[3];
        readonly List<ToolStrip> sideTabs = new List<ToolStrip>();
        ShowPanel showPanel;
        Panel worldHost;
        TextBox roomFind;
        ToolStripMenuItem darkItem, lightItem, ownWorldItem, gridItem, ownThingsItem;
        bool worldOn;       // the World tab is in front
        bool fillEverywhere;

        /// <summary>What a click of the bucket covers. Shift does the other of the two.</summary>
        bool FillsEverywhere { get { return fillEverywhere != ((ModifierKeys & Keys.Shift) != 0); } }

        /// <summary>The tools of the drawing map, in the order of the strip. Only one is on at a time, and with none of them on, the brush draws.</summary>
        IEnumerable<ToolStripButton> Tools() { return new[] { autoButton, bucketButton, selectButton, stampButton, climbButton, roughMapButton, placeButton }; }

        void SetUpShell()
        {
            SuspendLayout();
            Font = Theme.Plain;
            menuStrip.Padding = new Padding(4, 3, 0, 1);
            SetUpOriginalMap();
            SetUpNeighbors();
            SetUpTopBar();
            SetUpRail();
            SetUpOptions();
            SetUpSide();
            SetUpRoomList();
            SetUpShow();
            SetUpViewMenu();
            foreach (var item in new ToolStripItem[] { zoomOutButton, zoomLabel, zoomInButton }) bottomStatusStrip.Items.Add(item);
            bottomStatusStrip.ShowItemToolTips = true;

            worldHost = new Panel { Visible = false };
            Controls.Add(worldHost);
            PutInOrder();
            Layout += (s, e) => PlaceOverlays();
            KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape && armed != null) Arm(null); };
            SyncTools();
            SyncLayers();
            ShowWorld(false);
            Theme.Apply(this);
            ResumeLayout(true);
        }

        /// <summary>The first control is laid out last and takes the space that is left. The overlays come before it, on top of everything.</summary>
        void PutInOrder()
        {
            var order = DockOrder();
            for (int i = 0; i < order.Length; i++) if (order[i] != null) Controls.SetChildIndex(order[i], i);
            if (worldHost != null && worldHost.Visible) worldHost.BringToFront();
            else if (showPanel != null) showPanel.BringToFront();
        }

        void PlaceOverlays()
        {
            if (worldHost == null) return;
            int left = roomPanel.Right + roomSplitter.Width, top = toolStrip.Bottom;
            worldHost.Bounds = new Rectangle(left, top, Math.Max(0, ClientSize.Width - left), Math.Max(0, bottomStatusStrip.Top - top));
            showPanel.Fit(mapPanel.Bounds);
        }

        // ---- the bar at the top: the original buttons, the two tabs, and what works everywhere

        void SetUpTopBar()
        {
            // Whatever our tools added after the original buttons goes elsewhere.
            while (toolStrip.Items.Count > toolStrip.Items.IndexOf(warpToolStripButton) + 1) toolStrip.Items.RemoveAt(toolStrip.Items.Count - 1);
            toolStrip.Padding = new Padding(6, 3, 6, 4);
            worldTab = new ToolStripButton("World") { DisplayStyle = ToolStripItemDisplayStyle.Text, Font = Theme.Bold, Padding = new Padding(8, 2, 8, 2), ToolTipText = "The board where your rooms make one world (Ctrl + W)" };
            roomTab = new ToolStripButton("Room") { DisplayStyle = ToolStripItemDisplayStyle.Text, Font = Theme.Bold, Padding = new Padding(8, 2, 8, 2), ToolTipText = "Draw in the open room, and place things in it" };
            worldTab.Click += (s, e) => TryPlace(() => OpenWorld());
            roomTab.Click += (s, e) => ShowWorld(false);
            toolStrip.Items.AddRange(new ToolStripItem[] { new ToolStripSeparator(), worldTab, roomTab });

            packButton = Icons.On(new ToolStripButton("Pack to send") { ToolTipText = "Makes a zip with your rooms and the World board, without the ROM" }, "pack");
            packButton.Click += (s, e) => TryPlace(() => Board().Pack());
            showButton = Icons.On(new ToolStripButton("Show") { ToolTipText = "Picks what shows on the map: collision, marks, the grid and your sketch" }, "show");
            showButton.Click += (s, e) => ToggleShow();
            Icons.On(undoButton, "undo");
            Icons.On(redoButton, "redo");
            SetUpPlay();
            foreach (var b in new ToolStripItem[] { playButton, packButton, showButton, redoButton, undoButton, originalButton }) // from the right edge inward
            {
                b.Alignment = ToolStripItemAlignment.Right;
                toolStrip.Items.Add(b);
            }
        }

        // ---- the tools

        void SetUpRail()
        {
            rail = Rail();
            drawTool = new ToolStripButton("Brush") { ToolTipText = "Draws the picked tile as it is" };
            drawTool.Click += (s, e) => { foreach (var t in Tools()) t.Checked = false; SyncTools(); };
            AddTool(rail, drawTool, "brush");
            AddTool(rail, autoButton, "auto");
            AddTool(rail, bucketButton, "bucket");
            rail.Items.Add(new ToolStripSeparator());
            AddTool(rail, selectButton, "select");
            AddTool(rail, stampButton, "stamp");
            rail.Items.Add(new ToolStripSeparator());
            AddTool(rail, climbButton, "climb");
            AddTool(rail, roughMapButton, "rough");
            rail.Items.Add(new ToolStripSeparator());
            AddTool(rail, placeButton, "place");
            foreach (var t in Tools()) t.CheckedChanged += (s, e) => SyncTools();
            Controls.Add(rail);
        }

        /// <summary>The strip for tools beside a map or a board.</summary>
        internal static ToolStrip Rail()
        {
            return new ToolStrip { Dock = DockStyle.Left, GripStyle = ToolStripGripStyle.Hidden, LayoutStyle = ToolStripLayoutStyle.VerticalStackWithOverflow, AutoSize = false, Width = 94, Padding = new Padding(4, 6, 4, 4) };
        }

        internal static void AddTool(ToolStrip rail, ToolStripButton b, string icon)
        {
            Icons.On(b, icon);
            b.TextImageRelation = TextImageRelation.ImageAboveText;
            b.AutoSize = false;
            b.Size = new Size(84, 52);
            b.Margin = new Padding(0, 0, 0, 4);
            if (b.Owner != null) b.Owner.Items.Remove(b);
            rail.Items.Add(b);
        }

        void SetUpOptions()
        {
            optionBar = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, Dock = DockStyle.Top, Padding = new Padding(6, 3, 6, 4) };
            Func<string, string, Action, ToolStripButton> option = (text, tip, act) =>
            {
                var b = new ToolStripButton(text) { DisplayStyle = ToolStripItemDisplayStyle.Text, ToolTipText = tip, Padding = new Padding(3, 1, 3, 1) };
                b.Click += (s, e) => { if (currentRoom != null && act != null) act(); SyncTools(); };
                optionBar.Items.Add(b);
                return b;
            };
            toolName = new ToolStripLabel("Brush") { Font = Theme.Bold, Margin = new Padding(2, 1, 10, 2) };
            optionBar.Items.Add(toolName);
            Func<List<ToolStripItem>, ToolStripItem> rule = list => { var line = new ToolStripSeparator(); optionBar.Items.Add(line); list.Add(line); return line; };
            Func<string, string, ToolStripLabel> name = (text, tip) => { var l = new ToolStripLabel(text) { Margin = new Padding(10, 1, 0, 2), ToolTipText = tip }; optionBar.Items.Add(l); return l; };
            SetUpDrawList();
            optionBar.Items.Add(pickedLook = new ToolStripLabel("Tile:") { TextImageRelation = TextImageRelation.TextBeforeImage, ImageScaling = ToolStripItemImageScaling.None, Margin = new Padding(0, 1, 4, 2), ToolTipText = "The picked tile. Pick another one in the list on the right, or right-click one on the map." });
            sizeList = new ToolStripDropDownButton("Size") { DisplayStyle = ToolStripItemDisplayStyle.Text, Visible = false, ToolTipText = "How many tiles wide the brush is. The [ and ] keys change it too." };
            sizeList.DropDownItems.Add(""); // or it would not open
            sizeList.DropDownOpening += (s, e) =>
            {
                sizeList.DropDownItems.Clear();
                if (trailFits) sizeList.DropDownItems.Add(Same(thinOption, () => { thin = true; TellAuto(); }));
                for (int i = 0; i < BrushSizes.Length; i++) { int n = BrushSizes[i]; sizeList.DropDownItems.Add(Same(sizeButtons[i], () => PickSize(n))); }
            };
            optionBar.Items.Add(sizeList);
            sizeLabel = name("Size:", "How many tiles wide the brush is. The [ and ] keys change it too.");
            thinOption = option("Trail", "The thinnest path or brook, one tile wide with both of its edges. It runs along the lines between the tiles.\nA number goes back to a square brush.", null);
            thinOption.Click += (s, e) => { thin = !thin; TellAuto(); };
            foreach (int size in BrushSizes)
            {
                int n = size;
                sizeButtons.Add(option(n.ToString(), n + " by " + n + " tiles. The [ and ] keys change it too.", null));
                sizeButtons.Last().Click += (s, e) => PickSize(n);
            }
            fillLabel = name("Fill:", "What a click changes");
            for (int i = 0; i < 2; i++)
            {
                bool all = i == 1;
                fillWays[i] = option(all ? "Whole room" : "Touching tiles", all ? "A click replaces that tile everywhere in the room. Hold Shift for the other way." : "A click fills all touching tiles that look the same. Hold Shift for the other way.", null);
                fillWays[i].Click += (s, e) => { fillEverywhere = all; SyncTools(); };
            }
            bucketEdges = option("Auto edges", "On: the fill gets edges and corners by itself, like the Auto brush.\nOff: it fills with the picked tile as it is.", null);
            bucketEdges.Margin = new Padding(12, 1, 0, 2);
            bucketEdges.Click += (s, e) => { bucketAuto = !bucketAuto; TellAuto(); };
            wallLabel = name("Cliff height:", "How many tiles tall the cliff along the bottom of a hill is");
            for (int i = 0; i < wallButtons.Length; i++)
            {
                int tall = i + 1;
                wallButtons[i] = option(tall.ToString(), "The cliff under the hill is " + tall + (tall == 1 ? " tile" : " tiles") + " tall. Taller cliffs need a bigger brush.", null);
                wallButtons[i].Click += (s, e) => { wallHeight = tall; TellAuto(); };
            }
            stepsLabel = name("Levels:", "How many hills one stroke stacks on each other, like big steps");
            for (int i = 0; i < stepButtons.Length; i++)
            {
                int steps = i + 1;
                stepButtons[i] = option(steps.ToString(), steps == 1 ? "A stroke draws one hill." : "A stroke draws " + steps + " hills on top of each other, like big steps. Each one is smaller than the one below, so draw a large area.", null);
                stepButtons[i].Click += (s, e) => { hillSteps = steps; TellAuto(); };
            }
            SetUpLandOptions(option, name);
            selectOptions.Add(cutOption = option("Cut", "Ctrl + X", CutSelection));
            selectOptions.Add(option("Copy", "Ctrl + C", () => CopySelection()));
            selectOptions.Add(option("Paste", "Ctrl + V", StartPasting));
            selectOptions.Add(deleteOption = option("Delete", "Del", DeleteSelection));
            selectOptions.Add(putOption = option("Put in my map", "Puts the selected piece of the original into your own room, on the same place", PutOriginal));
            rule(selectOptions);
            selectOptions.Add(option("Select whole room", "Ctrl + A", SelectAll));
            rule(selectOptions);
            selectOptions.Add(saveStampButton = option("Save as stamp", "Keeps the selected piece under a name, to put into any room that has the same tiles.\nIt saves the layers that show.", AskSaveStamp));
            selectOptions.Add(option("Magnetable...", "Lets Link move what is selected with the Magnet: the things in it, or the drawn tiles as one piece", AskMagnet));
            selectOptions.Add(option("Teach Auto brush", "Shows the Auto brush a patch that you finished by hand. From then on it draws that kind of ground with your edges, corners and middle.\nPut the box around the patch, with some ground around it.", LearnFromSelection));
            stampOptions.Add(groundButton = option("Keep the room's ground", "On: only the thing itself is placed, such as the house without the grass around it.\nOff: the whole box is placed, with the ground that it was saved with.", null));
            groundButton.Checked = Theme.Setting("stampground") == "1";
            groundButton.Click += (s, e) =>
            {
                groundButton.Checked = !groundButton.Checked;
                Theme.Keep("stampground", groundButton.Checked ? "1" : "0");
                if (pasting && PickedStamp != null) HoldStamp(PickedStamp);
            };
            rule(stampOptions);
            stampOptions.Add(option("New from the map", "Turns on Select: drag a box around something, then press \"Save as stamp\"", () => { selectButton.Checked = true; statusText.Text = "Drag a box around something, then press \"Save as stamp\"."; }));
            stampOptions.Add(option("New, empty", "Opens the stamp editor with an empty stamp, for the tiles of the open room", () => TryPlace(AskBlankStamp)));
            rule(stampOptions);
            stampOptions.Add(option("Edit stamp", "Opens the picked stamp in the stamp editor. One from the game opens as a copy.", () => TryPlace(EditStamp)));
            stampOptions.Add(option("Magnetable...", "Makes the picked stamp a piece that Link can lift off the map with the Magnet, everywhere you place it from now on", AskStampMagnet));
            stampOptions.Add(option("Rename", "Gives the picked stamp another name", AskRenameStamp));
            stampOptions.Add(option("Delete", "Deletes the picked stamp from the list", AskDeleteStamp));
            rule(autoOptions);
            SetUpReanalyze();
            var teach = new ToolStripDropDownButton("Teach") { DisplayStyle = ToolStripItemDisplayStyle.Text, ToolTipText = "Teaches the Auto brush to draw edges your way" };
            teach.DropDownItems.Add(new ToolStripMenuItem("Learn from a patch I finished...", null, (s, e) => { if (currentRoom != null) StartTeaching(); }) { ToolTipText = "Turns on Select. Drag a box around a patch that you finished by hand, then press \"Teach Auto brush\"." });
            teach.DropDownItems.Add(new ToolStripMenuItem("Forget the last lesson", null, (s, e) => { if (currentRoom != null) ForgetLastLesson(); }) { ToolTipText = "Takes back the last patch that it learned. What is drawn stays." });
            optionBar.Items.Add(teach);
            autoOptions.Add(teach);

            SetUpRoughOptions();

            string[] names = { "Top", "Bottom", "Both" };
            var views = new[] { ViewLayer.Top, ViewLayer.Bottom, ViewLayer.Both };
            SetUpPhases();
            for (int i = 2; i >= 0; i--) // from the right edge inward
            {
                var view = views[i];
                layerButtons[i] = option(names[i], (i == 2 ? "Shows both layers" : "Shows only the " + names[i].ToLower() + " layer") + " of the room. Copying and stamps take what shows. (Ctrl + " + (i + 1) + ")", () => UpdateViewLayer(view));
                layerButtons[i].Alignment = ToolStripItemAlignment.Right;
            }
            optionBar.Items.Add(layerLabel = new ToolStripLabel("Layers:") { Alignment = ToolStripItemAlignment.Right });
            layerList = new ToolStripDropDownButton("Layers") { DisplayStyle = ToolStripItemDisplayStyle.Text, Alignment = ToolStripItemAlignment.Right, Visible = false, ToolTipText = "Which layers of the room show. Copying and stamps take what shows." };
            for (int i = 0; i < 3; i++) { var view = views[i]; layerList.DropDownItems.Add(Same(layerButtons[i], () => { if (currentRoom != null) UpdateViewLayer(view); })); }
            optionBar.Items.Add(layerList);
            int wide = 0;
            optionBar.SizeChanged += (s, e) => { if (optionBar.Width != wide) { wide = optionBar.Width; SyncTools(); } };
            Controls.Add(hintBar = new HintBar());
            Controls.Add(optionBar);
        }

        void SyncTools()
        {
            if (optionBar == null) return;
            var on = Tools().LastOrDefault(t => t.Checked);
            drawTool.Checked = on == null;
            ShowOptions(on ?? drawTool);
            SyncSide();
        }

        /// <summary>Shows only what belongs to the picked tool.</summary>
        void ShowOptions(ToolStripButton tool)
        {
            optionBar.SuspendLayout();
            toolName.Text = tool.Text;
            AutoTiles auto = null;
            AutoTiles.Family family = null;
            bool picked = tool == autoButton && PickedFamily(out auto, out family), hill = picked && family != null && family.Raised;
            bool trail = picked && AutoTiles.ByCorners(family);
            thinOption.Visible = trail;
            thinOption.Checked = thin;
            int smallest = SmallestAutoBrush; // high ground needs some room
            for (int i = 0; i < sizeButtons.Count; i++)
            {
                sizeButtons[i].Visible = tool == drawTool || tool == climbButton || tool == autoButton || tool == roughMapButton;
                sizeButtons[i].Checked = !(trail && thin) && BrushSizes[i] == (tool == roughMapButton ? roughWide : Math.Max(brush, smallest));
                sizeButtons[i].Enabled = BrushSizes[i] >= smallest;
            }
            sizeLabel.Visible = sizeButtons[0].Visible;
            for (int i = 0; i < 2; i++)
            {
                fillWays[i].Visible = tool == bucketButton;
                fillWays[i].Checked = fillEverywhere == (i == 1);
            }
            fillLabel.Visible = tool == bucketButton;
            bucketEdges.Visible = tool == bucketButton;
            bucketEdges.Checked = bucketAuto;
            wallLabel.Visible = hill;
            stepsLabel.Visible = hill && !auto.Floats;
            for (int i = 0; i < stepButtons.Length; i++)
            {
                stepButtons[i].Visible = hill && !auto.Floats;
                stepButtons[i].Checked = hillSteps == i + 1;
            }
            ShowPicked(tool);
            ShowLandOptions(tool);
            for (int i = 0; i < wallButtons.Length; i++)
            {
                wallButtons[i].Visible = hill;
                wallButtons[i].Checked = hill && family.Tall == i + 1;
            }
            foreach (var b in selectOptions) b.Visible = tool == selectButton;
            putOption.Visible = tool == selectButton && ShowsOriginal;
            cutOption.Enabled = deleteOption.Enabled = !ShowsOriginal;
            foreach (var b in autoOptions) b.Visible = tool == autoButton;
            ShowReanalyzed(tool);
            foreach (var b in stampOptions) b.Visible = tool == stampButton;
            ShowRoughOptions(tool == roughMapButton);
            trailFits = trail;
            FitOptions();
            optionBar.ResumeLayout(true);
            ShowHint(tool);
        }

        void PickSize(int size)
        {
            if (ThinPicked) thin = false;
            SetBrush(size);
            TellPicked();
        }

        /// <summary>A menu item for a button that is hidden. It can't press the button, because hidden ones can't be pressed.</summary>
        static ToolStripMenuItem Same(ToolStripButton b, Action act)
        {
            return new ToolStripMenuItem(b.Text, null, (s, e) => act()) { Checked = b.Checked, Enabled = b.Enabled, ToolTipText = b.ToolTipText };
        }

        /// <summary>In a narrow window, the layers and then the sizes become lists, and the name of the tool goes, which the strip on the left shows too.</summary>
        void FitOptions()
        {
            toolName.Visible = layerLabel.Visible = true;
            foreach (var b in layerButtons) b.Visible = true;
            layerList.Visible = sizeList.Visible = false;
            Func<bool> fits = () => optionBar.Items.Cast<ToolStripItem>().Where(i => i.Available).Sum(i => i.GetPreferredSize(Size.Empty).Width + i.Margin.Horizontal) + optionBar.Padding.Horizontal + 8 <= optionBar.Width;
            if (fits()) return;
            layerLabel.Visible = false;
            foreach (var b in layerButtons) b.Visible = false;
            layerList.Visible = true;
            layerList.Text = "Layers: " + layerButtons[viewLayer == ViewLayer.Top ? 0 : viewLayer == ViewLayer.Bottom ? 1 : 2].Text;
            if (fits()) return;
            toolName.Visible = false;
            if (fits() || !sizeLabel.Available) return;
            var on = trailFits && thin ? thinOption : sizeButtons.FirstOrDefault(b => b.Checked);
            sizeLabel.Visible = thinOption.Visible = false;
            foreach (var b in sizeButtons) b.Visible = false;
            sizeList.Visible = true;
            sizeList.Text = "Size: " + (on == null ? "" : on.Text);
        }

        /// <summary>The picked tile changed, or something that decides what it draws.</summary>
        void TellPicked() { if (AutoOn) TellAuto(); else SyncTools(); }

        /// <summary>Shows a picture of the tile that the brush or the bucket lays down, or that the Auto brush goes by.</summary>
        void ShowPicked(ToolStripButton tool)
        {
            bool auto = tool == autoButton || tool == bucketButton && bucketAuto;
            pickedLook.Visible = tool == drawTool || tool == bucketButton && !auto;
            var old = pickedLook.Image;
            Bitmap now = null;
            if (currentRoom != null && selectedTileData >= 0 && (selectedLayer == 1 || selectedLayer == 2) && HasLayer(selectedLayer) && (auto || pickedLook.Visible))
            {
                now = new Bitmap(16, 16, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                try { currentRoom.DrawTile(ref now, Point.Empty, currentArea, selectedLayer, selectedTileData); }
                catch (ArgumentException) { } // past the last tile that this room has
            }
            pickedLook.Text = now == null ? "Tile: none picked" : "Tile:";
            pickedLook.Image = landKinds.Image = now;
            if (old != null) old.Dispose();
        }

        void SyncLayers()
        {
            if (layerButtons[0] == null) return;
            layerButtons[0].Checked = viewLayer == ViewLayer.Top;
            layerButtons[1].Checked = viewLayer == ViewLayer.Bottom;
            layerButtons[2].Checked = viewLayer == ViewLayer.Both;
            for (int i = 0; i < 3; i++) ((ToolStripMenuItem)layerList.DropDownItems[i]).Checked = layerButtons[i].Checked;
            layerList.Text = "Layers: " + layerButtons.First(b => b.Checked).Text;
        }

        // ---- the panel on the right: tiles, things, the room and its cutscenes

        void SetUpSide()
        {
            foreach (var panel in new Control[] { tilePanel, detailPanel })
            {
                var strip = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, Dock = DockStyle.Top, Padding = new Padding(2, 3, 2, 4), LayoutStyle = ToolStripLayoutStyle.Flow }; // Flow: a narrow panel gets a second row, and no tab hides
                foreach (var name in new[] { "Tiles", "Things", "Room", "Cutscenes", "Quests", "Items", "Sprites" })
                {
                    int page = strip.Items.Count - 1;
                    var b = new ToolStripButton(name) { DisplayStyle = ToolStripItemDisplayStyle.Text, Padding = new Padding(0, 1, 0, 1), Margin = new Padding(0, 1, 0, 2) };
                    b.Click += (s, e) => PickSide(page);
                    strip.Items.Add(b);
                }
                sideTabs.Add(strip);
                panel.Controls.Add(strip);
                panel.Controls.SetChildIndex(strip, panel.Controls.Count - 1); // the outermost, so at the very top
            }
            tilePanel.Controls.Add(stampPanel);
            stampPanel.BringToFront(); // laid out last, so it takes the place of the tile lists
            detailTabs.SelectedIndexChanged += (s, e) => SyncSide();
            SetUpTileOptions();
        }

        void PickSide(int page)
        {
            if (page < 0) { placeButton.Checked = stampButton.Checked = false; return; }
            if (currentRoom == null) { statusText.Text = "Open a room first: double-click one in the list."; return; }
            placeButton.Checked = true;
            detailTabs.SelectedIndex = page;
            SyncSide();
        }

        void SyncSide()
        {
            foreach (var strip in sideTabs)
                for (int i = 0; i < strip.Items.Count; i++)
                    ((ToolStripButton)strip.Items[i]).Checked = i == (placeButton.Checked ? detailTabs.SelectedIndex + 1 : 0);
        }

        /// <summary>Puts the switches of the tile lists in one menu, so that finding a tile has the room.</summary>
        void SetUpTileOptions()
        {
            var menu = new ToolStripDropDownButton("Options") { DisplayStyle = ToolStripItemDisplayStyle.Text, Alignment = ToolStripItemAlignment.Right };
            foreach (var b in new[] { pickerButton, blanksButton, pinkButton, wrapButton })
            {
                pickerBar.Items.Remove(b);
                menu.DropDownItems.Add(Twin(b));
            }
            pickerBar.Items.Remove(pickerViews);
            var views = new ToolStripMenuItem("Views") { DropDown = pickerViews.DropDown };
            menu.DropDownItems.Insert(1, views);
            pickerBar.LayoutStyle = ToolStripLayoutStyle.HorizontalStackWithOverflow;
            pickerBar.Padding = new Padding(4, 2, 4, 3);
            pickerBar.Items.Add(menu);
        }

        /// <summary>A menu item that switches a button on and off, wherever that is.</summary>
        static ToolStripMenuItem Twin(ToolStripButton b)
        {
            var item = new ToolStripMenuItem(b.Text) { ToolTipText = b.ToolTipText, Checked = b.Checked };
            item.Click += (s, e) => b.Checked = !b.Checked;
            b.CheckedChanged += (s, e) => item.Checked = b.Checked;
            return item;
        }

        // ---- the room list

        void SetUpRoomList()
        {
            roomPanel.Width = 190;
            roomPanel.Padding = new Padding(6, 6, 0, 0);
            roomTreeView.Font = Theme.Plain;
            roomTreeView.ItemHeight = 22;
            roomTreeView.HideSelection = false;
            roomFind = new TextBox { Dock = DockStyle.Top, Font = Theme.Plain };
            var gap = new Panel { Dock = DockStyle.Top, Height = 6 };
            var title = new Label { Text = "Rooms (type to find one)", Dock = DockStyle.Top, Height = 22, TextAlign = ContentAlignment.MiddleLeft };
            roomFind.TextChanged += (s, e) => FindRoomNamed(false);
            roomFind.KeyDown += (s, e) =>
            {
                if (e.KeyCode != Keys.Enter && e.KeyCode != Keys.Down) return;
                var node = roomTreeView.SelectedNode;
                if (e.KeyCode == Keys.Down) FindRoomNamed(true);
                else if (node != null && node.Parent == null) node.Expand();
                else if (node != null) TryPlace(() => ChangeRoom(Convert.ToInt32(node.Parent.Name, 16), Convert.ToInt32(node.Name, 16)));
                e.SuppressKeyPress = e.Handled = true;
            };
            roomPanel.Controls.Add(gap);
            roomPanel.Controls.Add(roomFind);
            roomPanel.Controls.Add(title);
        }

        /// <summary>Goes to the first room or area whose name has these letters, or to the next one.</summary>
        void FindRoomNamed(bool next)
        {
            var words = roomFind.Text.Trim();
            if (words == "") return;
            var all = roomTreeView.Nodes.Cast<TreeNode>().SelectMany(a => new[] { a }.Concat(a.Nodes.Cast<TreeNode>())).ToList();
            var found = all.Where(n => n.Text.IndexOf(words, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            if (found.Count == 0) { statusText.Text = "No room or area is called that."; return; }
            var node = next ? found[(found.IndexOf(roomTreeView.SelectedNode) + 1) % found.Count] : found[0];
            roomTreeView.SelectedNode = node;
            node.EnsureVisible();
            statusText.Text = found.Count == 1 ? "Enter opens it." : found.Count + " have that in their name. The down arrow goes to the next one, and Enter opens it.";
        }

        // ---- what shows on the map

        void SetUpShow()
        {
            gridItem = new ToolStripMenuItem("Grid") { CheckOnClick = true, Checked = Theme.Setting("grid") == "1" };
            gridItem.CheckedChanged += (s, e) => { Theme.Keep("grid", gridItem.Checked ? "1" : "0"); mapGridBox.Invalidate(); };
            ownThingsItem = new ToolStripMenuItem("Things in your game") { CheckOnClick = true, Checked = true };
            ownThingsItem.CheckedChanged += (s, e) => mapGridBox.Invalidate();

            showPanel = new ShowPanel("Show on the map", "show") { Visible = false };
            showPanel.Tick(collisionButton.Text, collisionButton.ToolTipText, () => collisionButton.Checked, on => collisionButton.Checked = on, h => collisionButton.CheckedChanged += h);
            foreach (var item in collisionItems) Tick(item, 16);
            Tick(ownThingsItem);
            Tick(originalsItem);
            Tick(gridItem);
            Tick(neighborsItem);
            showPanel.Tick(sketchButton.Text, sketchButton.ToolTipText, () => sketchButton.Checked, on => sketchButton.Checked = on, h => sketchButton.CheckedChanged += h);
            Controls.Remove(sketchBar);
            foreach (var line in sketchBar.Items.OfType<ToolStripSeparator>().ToList()) sketchBar.Items.Remove(line);
            // Three rows: the strength, the places, and what is done with the picture.
            var rest = sketchBar.Items.Cast<ToolStripItem>().Skip(3).ToList();
            var bars = new[] { sketchBar, new ToolStrip(), new ToolStrip() };
            for (int i = 0; i < rest.Count; i++)
            {
                sketchBar.Items.Remove(rest[i]);
                bars[i < 3 ? 1 : 2].Items.Add(rest[i]);
            }
            foreach (var bar in bars) { bar.GripStyle = ToolStripGripStyle.Hidden; bar.CanOverflow = false; showPanel.Add(bar); }
            foreach (var bar in bars) showPanel.Need(bar, false);
            SetUpTimePreview();
            sketchButton.CheckedChanged += (s, e) => { foreach (var bar in bars) showPanel.Need(bar, sketchButton.Checked); if (sketchButton.Checked) OpenShow(true); };
            Controls.Add(showPanel);
            mapGridBox.Paint += (s, e) => DrawGrid(e.Graphics);
        }

        void Tick(ToolStripMenuItem item, int indent = 0)
        {
            showPanel.Tick(item.Text, item.ToolTipText, () => item.Checked, on =>
            {
                item.Checked = on;
                if (on && collisionItems.Contains(item)) collisionButton.Checked = true;
            }, h => item.CheckedChanged += h, indent);
        }

        void OpenShow(bool open)
        {
            showPanel.Open(open, WorldShowing);
            if (showPanel.Visible) PlaceOverlays();
            SyncShow();
        }

        void ToggleShow()
        {
            if (WorldShowing) worldWindow.ToggleShow(); else OpenShow(!showPanel.Visible);
            SyncShow();
        }

        internal void SyncShow() { showButton.Checked = WorldShowing ? worldWindow.ShowOpen : showPanel.Visible; }

        void DrawGrid(Graphics g)
        {
            if (gridItem == null || !gridItem.Checked || currentRoom == null) return;
            var c = g.VisibleClipBounds;
            int w = SeenRoom.roomSize.X * 16, h = SeenRoom.roomSize.Y * 16;
            using (var pen = new Pen(Color.FromArgb(70, 0, 0, 0)))
            {
                for (int x = Math.Max(16, (int)c.Left / 16 * 16); x < Math.Min(w, c.Right); x += 16) g.DrawLine(pen, x, Math.Max(0, c.Top), x, Math.Min(h, c.Bottom));
                for (int y = Math.Max(16, (int)c.Top / 16 * 16); y < Math.Min(h, c.Bottom); y += 16) g.DrawLine(pen, Math.Max(0, c.Left), y, Math.Min(w, c.Right), y);
            }
        }

        void SetUpViewMenu()
        {
            var to = viewToolStripMenuItem.DropDownItems;
            to.Insert(to.IndexOf(collisionItems[0]), Twin(collisionButton));
            to.Insert(to.IndexOf(originalsItem), ownThingsItem);
            var original = Twin(originalButton);
            original.ShortcutKeyDisplayString = "F6";
            to.Insert(to.IndexOf(originalsItem), original);
            to.Insert(to.IndexOf(originalsItem) + 1, gridItem);
            to.Insert(to.IndexOf(originalsItem) + 2, neighborsItem);
            to.Add(new ToolStripSeparator());
            darkItem = new ToolStripMenuItem("Dark", null, (s, e) => PickLook(true));
            lightItem = new ToolStripMenuItem("Light", null, (s, e) => PickLook(false));
            to.Add(new ToolStripMenuItem("Look", null, darkItem, lightItem));
            ownWorldItem = new ToolStripMenuItem("World board in its own window") { Checked = Theme.Setting("world") == "window" };
            ownWorldItem.Click += (s, e) => PutWorld(!ownWorldItem.Checked);
            to.Add(ownWorldItem);
            darkItem.Checked = Theme.Dark;
            lightItem.Checked = !Theme.Dark;
        }

        void PickLook(bool dark)
        {
            Theme.Pick(dark);
            darkItem.Checked = dark;
            lightItem.Checked = !dark;
        }

        // ---- the World board, as a tab of this window or in a window of its own

        /// <summary>True while the board covers the drawing map.</summary>
        internal bool WorldShowing { get { return worldOn && worldWindow != null; } }

        /// <summary>Makes the board. As a tab it stays behind the drawing map until OpenWorld.</summary>
        void MakeWorld()
        {
            worldWindow = new WorldWindow(this, Project.Instance.projectPath);
            worldWindow.FormClosed += (s, e) =>
            {
                worldWindow = null;
                worldTab.Text = "World";
                ShowWorld(false);
                placeButton.Checked = false;
                ForgetSavedSketch();
                FindNeighbors(true);
                mapGridBox.Invalidate();
            };
            worldWindow.TextChanged += (s, e) => { if (worldWindow != null) worldTab.Text = worldWindow.Text; };
            Theme.Apply(worldWindow);
            HostWorld();
        }

        void HostWorld()
        {
            bool own = ownWorldItem.Checked;
            worldWindow.SetDocked(!own);
            if (own)
            {
                WindowPlaces.Remember(worldWindow, "world");
                worldWindow.Show(); // not owned by this window, so that either can be in front
                return;
            }
            WindowPlaces.Forget(worldWindow);
            var host = worldHost.Handle; // first, or the board has no place to be in while the tab is hidden
            worldWindow.Parent = worldHost;
            worldWindow.Dock = DockStyle.Fill;
            worldWindow.Show();
            // Closing a window that was never made skips the question about saving.
            var made = worldWindow.Handle;
        }

        void PutWorld(bool own)
        {
            ownWorldItem.Checked = own;
            Theme.Keep("world", own ? "window" : "tab");
            if (worldWindow == null) return;
            ShowWorld(false);
            HostWorld();
            OpenWorld();
        }

        /// <summary>Brings the World tab or the Room tab to the front.</summary>
        void ShowWorld(bool on)
        {
            worldOn = on && worldWindow != null && !ownWorldItem.Checked;
            if (worldHost.Visible != worldOn)
            {
                worldHost.Visible = worldOn;
                if (worldOn)
                {
                    PlaceOverlays();
                    worldHost.BringToFront();
                    worldWindow.CameToFront();
                }
                else { mapGridBox.Invalidate(); FindNeighbors(true); }
            }
            worldTab.Checked = worldOn;
            roomTab.Checked = !worldOn;
            OpenShow(showPanel.Wanted); // it comes back when the board is left
        }

        void ShellEnabled(bool enabled)
        {
            if (worldTab == null) return;
            foreach (var b in new ToolStripItem[] { worldTab, playButton, packButton, undoButton, redoButton, showButton, originalButton }) b.Enabled = enabled;
            if (enabled) OpenShow(showPanel.Wanted);
        }

        void NameRoomTab()
        {
            string name;
            if (!Project.Instance.roomNames.TryGetValue(Tuple.Create(currentArea, currentRoom.Index), out name) || name.Trim(' ', '-') == "") name = WorldWindow.IdOf(currentArea, currentRoom.Index);
            roomTab.Text = "Room: " + (name.Length > 28 ? name.Substring(0, 27) + "..." : name);
        }
    }
}
