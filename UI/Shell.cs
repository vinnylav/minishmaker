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
    /// A new tool belongs in Tools(), its options in ShowOptions(), a new overlay in SetUpShow(), and a new thing to place in ThingList.cs.
    /// </summary>
    public partial class MainWindow
    {
        ToolStrip rail, optionBar;
        ToolStripButton drawTool, worldTab, roomTab, showButton, packButton;
        ToolStripLabel toolName, sizeLabel, placeHint, wallLabel;
        ToolStripButton bucketEdges;
        readonly ToolStripButton[] wallButtons = new ToolStripButton[4];
        readonly List<ToolStripButton> sizeButtons = new List<ToolStripButton>(), selectOptions = new List<ToolStripButton>(), autoOptions = new List<ToolStripButton>();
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
        IEnumerable<ToolStripButton> Tools() { return new[] { autoButton, bucketButton, selectButton, climbButton, placeButton }; }

        void SetUpShell()
        {
            SuspendLayout();
            Font = Theme.Plain;
            menuStrip.Padding = new Padding(4, 3, 0, 1);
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
            foreach (var b in new[] { packButton, showButton, redoButton, undoButton }) // from the right edge inward
            {
                b.Alignment = ToolStripItemAlignment.Right;
                toolStrip.Items.Add(b);
            }
        }

        // ---- the tools

        void SetUpRail()
        {
            rail = Rail();
            drawTool = new ToolStripButton("Brush") { ToolTipText = "Draws with the picked tile. Right-click the map to pick a tile up. [ and ] change the size." };
            drawTool.Click += (s, e) => { foreach (var t in Tools()) t.Checked = false; SyncTools(); };
            AddTool(rail, drawTool, "brush");
            AddTool(rail, autoButton, "auto");
            AddTool(rail, bucketButton, "bucket");
            AddTool(rail, selectButton, "select");
            AddTool(rail, climbButton, "climb");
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
            optionBar.Items.Add(sizeLabel = new ToolStripLabel("Size:"));
            foreach (int size in BrushSizes)
            {
                int n = size;
                sizeButtons.Add(option(n.ToString(), n + " by " + n + " tiles. The [ and ] keys change it too.", null));
                sizeButtons.Last().Click += (s, e) => { SetBrush(n); SyncTools(); };
            }
            for (int i = 0; i < 2; i++)
            {
                bool all = i == 1;
                fillWays[i] = option(all ? "Replace everywhere" : "Fill touching", all ? "A click replaces that tile in the whole room. Hold Shift for the other way." : "A click fills all touching tiles that look the same. Hold Shift for the other way.", null);
                fillWays[i].Click += (s, e) => { fillEverywhere = all; SyncTools(); };
            }
            bucketEdges = option("Auto edges", "On: the fill gets the edges and corners of the picked tile, as with the Auto edges tool.\nOff: it fills with the picked tile as it is.", null);
            bucketEdges.Click += (s, e) => { bucketAuto = !bucketAuto; TellAuto(); };
            optionBar.Items.Add(wallLabel = new ToolStripLabel("Wall:") { Margin = new Padding(10, 1, 0, 2) });
            for (int i = 0; i < wallButtons.Length; i++)
            {
                int tall = i + 1;
                wallButtons[i] = option(tall.ToString(), "The wall under a hill is drawn " + tall + (tall == 1 ? " tile" : " tiles") + " tall.", null);
                wallButtons[i].Click += (s, e) => { wallHeight = tall; TellAuto(); };
            }
            selectOptions.Add(option("Cut", "Ctrl + X", CutSelection));
            selectOptions.Add(option("Copy", "Ctrl + C", () => CopySelection()));
            selectOptions.Add(option("Paste", "Ctrl + V", StartPasting));
            selectOptions.Add(option("Delete", "Del", DeleteSelection));
            selectOptions.Add(option("Whole room", "Ctrl + A", SelectAll));
            selectOptions.Add(option("Learn from this", "Auto edges learns the edges, corners and middle of the selected patch.\nPut the box around a finished patch, with some ground around it.", LearnFromSelection));
            autoOptions.Add(option("Teach it", "Shows Auto edges how you want it: select a patch that you finished by hand", StartTeaching));
            autoOptions.Add(option("Forget the last lesson", "Takes back the last \"Learn from this\". What is drawn stays.", ForgetLastLesson));
            placeHint = new ToolStripLabel("Pick a thing on the right, then click the map. With nothing picked, a click opens the menu.");
            optionBar.Items.Add(placeHint);

            string[] names = { "Top Layer", "Bottom Layer", "Both Layers" };
            var views = new[] { ViewLayer.Top, ViewLayer.Bottom, ViewLayer.Both };
            for (int i = 2; i >= 0; i--) // from the right edge inward
            {
                var view = views[i];
                layerButtons[i] = option(names[i], "Shows " + names[i].ToLower() + " of the room (Ctrl + " + (i + 1) + ")", () => UpdateViewLayer(view));
                layerButtons[i].Alignment = ToolStripItemAlignment.Right;
            }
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
            int smallest = SmallestAutoBrush; // high ground needs some room
            for (int i = 0; i < sizeButtons.Count; i++)
            {
                sizeButtons[i].Visible = tool == drawTool || tool == climbButton || tool == autoButton;
                sizeButtons[i].Checked = BrushSizes[i] == Math.Max(brush, smallest);
                sizeButtons[i].Enabled = BrushSizes[i] >= smallest;
            }
            sizeLabel.Visible = sizeButtons[0].Visible;
            for (int i = 0; i < 2; i++)
            {
                fillWays[i].Visible = tool == bucketButton;
                fillWays[i].Checked = fillEverywhere == (i == 1);
            }
            bucketEdges.Visible = tool == bucketButton;
            bucketEdges.Checked = bucketAuto;
            AutoTiles auto = null;
            AutoTiles.Family family = null;
            bool hill = tool == autoButton && PickedFamily(out auto, out family) && family != null && family.Raised;
            wallLabel.Visible = hill;
            for (int i = 0; i < wallButtons.Length; i++)
            {
                wallButtons[i].Visible = hill;
                wallButtons[i].Checked = hill && family.Tall == i + 1;
            }
            foreach (var b in selectOptions) b.Visible = tool == selectButton;
            foreach (var b in autoOptions) b.Visible = tool == autoButton;
            placeHint.Visible = tool == placeButton;
            optionBar.ResumeLayout(true);
        }

        void SyncLayers()
        {
            if (layerButtons[0] == null) return;
            layerButtons[0].Checked = viewLayer == ViewLayer.Top;
            layerButtons[1].Checked = viewLayer == ViewLayer.Bottom;
            layerButtons[2].Checked = viewLayer == ViewLayer.Both;
        }

        // ---- the panel on the right: tiles, things, the room and its cutscenes

        void SetUpSide()
        {
            foreach (var panel in new Control[] { tilePanel, detailPanel })
            {
                var strip = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, Dock = DockStyle.Top, Padding = new Padding(4, 3, 4, 4) };
                foreach (var name in new[] { "Tiles", "Things", "Room", "Cutscenes" })
                {
                    int page = strip.Items.Count - 1;
                    var b = new ToolStripButton(name) { DisplayStyle = ToolStripItemDisplayStyle.Text, Padding = new Padding(5, 1, 5, 1) };
                    b.Click += (s, e) => PickSide(page);
                    strip.Items.Add(b);
                }
                sideTabs.Add(strip);
                panel.Controls.Add(strip);
                panel.Controls.SetChildIndex(strip, panel.Controls.Count - 1); // the outermost, so at the very top
            }
            detailTabs.SelectedIndexChanged += (s, e) => SyncSide();
            SetUpTileOptions();
        }

        void PickSide(int page)
        {
            if (page < 0) { placeButton.Checked = false; return; }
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
            foreach (var b in new[] { pickerButton, blanksButton, wrapButton })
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

            showPanel = new ShowPanel("Show on the map") { Visible = false };
            showPanel.Tick(collisionButton.Text, collisionButton.ToolTipText, () => collisionButton.Checked, on => collisionButton.Checked = on, h => collisionButton.CheckedChanged += h);
            foreach (var item in collisionItems) Tick(item, 16);
            Tick(ownThingsItem);
            Tick(originalsItem);
            Tick(gridItem);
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
            showPanel.Visible = open && !WorldShowing;
            if (showPanel.Visible) { showPanel.Stack(); PlaceOverlays(); showPanel.BringToFront(); }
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
            int w = currentRoom.roomSize.X * 16, h = currentRoom.roomSize.Y * 16;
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
            to.Insert(to.IndexOf(originalsItem) + 1, gridItem);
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
            if (worldOn) OpenShow(false);
            if (worldHost.Visible != worldOn)
            {
                worldHost.Visible = worldOn;
                if (worldOn)
                {
                    PlaceOverlays();
                    worldHost.BringToFront();
                    worldWindow.CameToFront();
                }
                else mapGridBox.Invalidate();
            }
            worldTab.Checked = worldOn;
            roomTab.Checked = !worldOn;
            SyncShow();
        }

        void ShellEnabled(bool enabled)
        {
            if (worldTab == null) return;
            foreach (var b in new ToolStripItem[] { worldTab, packButton, undoButton, redoButton, showButton }) b.Enabled = enabled;
        }

        void NameRoomTab()
        {
            string name;
            if (!Project.Instance.roomNames.TryGetValue(Tuple.Create(currentArea, currentRoom.Index), out name) || name.Trim(' ', '-') == "") name = WorldWindow.IdOf(currentArea, currentRoom.Index);
            roomTab.Text = "Room: " + (name.Length > 28 ? name.Substring(0, 27) + "..." : name);
        }
    }

    /// <summary>A small panel over a map or board, with a tick for everything that can be shown.</summary>
    class ShowPanel : Panel
    {
        const int Inside = 324;
        readonly ToolTip tips = new ToolTip();

        int wanted, most = int.MaxValue;

        /// <summary>Sits in the top right corner of a part of the window, and scrolls if that is too low.</summary>
        public void Fit(Rectangle place)
        {
            Location = new Point(Math.Max(place.Left, place.Right - Width - SystemInformation.VerticalScrollBarWidth - 8), place.Top + 8);
            most = Math.Max(60, place.Height - 16);
            Fit();
        }

        void Fit() { if (Height != Math.Min(wanted, most)) Height = Math.Min(wanted, most); }

        public ShowPanel(string title)
        {
            BorderStyle = BorderStyle.FixedSingle;
            AutoScroll = true;
            Width = Inside + 24;
            Add(new Label { Text = title, Font = Theme.Bold, Height = 26, TextAlign = ContentAlignment.MiddleLeft });
        }

        public CheckBox Tick(string text, string tip, Func<bool> get, Action<bool> set, Action<EventHandler> changed, int indent = 0)
        {
            var box = new CheckBox { Text = text, Checked = get(), Height = 24, Margin = new Padding(indent, 0, 0, 0) };
            if (!string.IsNullOrEmpty(tip)) tips.SetToolTip(box, tip);
            box.CheckedChanged += (s, e) => { if (get() != box.Checked) set(box.Checked); };
            changed((s, e) => box.Checked = get());
            Add(box);
            return box;
        }

        public void Add(Control c)
        {
            c.Dock = DockStyle.None;
            c.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            c.Font = c.Font.Bold ? Theme.Bold : Theme.Plain;
            hidden.Remove(c);
            Controls.Add(c);
            Stack();
        }

        readonly HashSet<Control> hidden = new HashSet<Control>();

        /// <summary>Leaves a control out until it is needed.</summary>
        public void Need(Control c, bool needed)
        {
            if (needed) hidden.Remove(c); else hidden.Add(c);
            c.Visible = needed;
            Stack();
        }

        /// <summary>Puts the controls under each other.</summary>
        public void Stack()
        {
            SuspendLayout();
            AutoScrollPosition = Point.Empty;
            int y = 6;
            foreach (Control c in Controls)
            {
                var strip = c as ToolStrip;
                if (hidden.Contains(c)) continue;
                int left = 10 + c.Margin.Left * (c is CheckBox ? 1 : 0);
                if (strip != null) { strip.AutoSize = false; strip.Size = new Size(Inside, strip.GetPreferredSize(new Size(Inside, 0)).Height); }
                else c.Width = Inside - (left - 10);
                c.Location = new Point(left, y);
                y += c.Height + 1;
            }
            wanted = y + 10;
            ResumeLayout(true);
            Fit();
        }
    }
}
