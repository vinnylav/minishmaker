using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace MinishMaker.UI
{
    /// <summary>Where everything sits around the World board. It has the same places as the drawing map, see Shell.cs.</summary>
    public partial class WorldWindow
    {
        ToolStrip topBar, toolRail, roughBar;
        ToolStripButton moveTool, roughTool, showTool;
        ToolStripItem[] mainHasThem; // while this is a tab, the main window's own buttons do the same
        ShowPanel showPanel;
        Panel side;
        bool cameBefore;

        /// <summary>True while the board is a tab of the main window.</summary>
        internal bool Docked { get { return !TopLevel; } }
        internal bool ShowOpen { get { return showPanel.Visible; } }

        void SetUpLook()
        {
            Font = Theme.Plain;
            topBar = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, Padding = new Padding(6, 3, 6, 4) };
            Action<ToolStripItemCollection, string, string, Action> item = (to, text, tip, act) =>
            {
                ToolStripItem b = to == topBar.Items ? (ToolStripItem)new ToolStripButton(text) { DisplayStyle = ToolStripItemDisplayStyle.Text } : new ToolStripMenuItem(text);
                b.ToolTipText = tip;
                b.Click += (s, e) => Try(act);
                to.Add(b);
            };
            var add = new ToolStripDropDownButton("Add rooms") { DisplayStyle = ToolStripItemDisplayStyle.Text };
            topBar.Items.Add(add);
            item(add.DropDownItems, "Add open room", "Puts the room that is open in the main window on the board", AddOpenRoom);
            item(add.DropDownItems, "New room...", "Makes a room that the original game doesn't have, and puts it on the board", () => main.AskNewRoom(MainWindow.currentArea, MainWindow.currentRoom == null ? -1 : MainWindow.currentRoom.Index, null));
            item(add.DropDownItems, "Add original world", "Places the overworld of your ROM, the way the original game has it", AddOriginalWorld);
            item(add.DropDownItems, "Open everything", "Adds every cave, house and dungeon room of your ROM, with all of its warps as entrances", OpenEverything);
            item(topBar.Items, "Fit", "Shows the whole world", FitView);
            item(topBar.Items, "Day and night", "How long a day takes, and when a new game starts", () => AskTime());
            item(topBar.Items, "Chest groups", "How many more chests, items and bombable walls fit in your game, and which rooms share a group", OpenGroups);
            topBar.Items.Add(new ToolStripSeparator());
            item(topBar.Items, "Save board", "Ctrl+S", SaveWorld);
            item(topBar.Items, "Save picture", "Saves the whole board as a PNG", SavePicture);
            int from = topBar.Items.Count;
            topBar.Items.Add(new ToolStripSeparator());
            item(topBar.Items, "Undo", "Ctrl+Z", () => Step(undo, redo));
            item(topBar.Items, "Redo", "Ctrl+Y", () => Step(redo, undo));
            item(topBar.Items, "Pack to send", "Makes a zip with your rooms and this board, without the ROM", Pack);
            item(topBar.Items, "Original map", "Shows every room as the original game has it, and back (F6)", main.FlipOriginal);
            originalTool = (ToolStripButton)topBar.Items[topBar.Items.Count - 1];
            originalTool.Checked = main.OriginalOn;
            showTool = Icons.On(new ToolStripButton("Show") { Alignment = ToolStripItemAlignment.Right, ToolTipText = "Picks what shows on the board" }, "show");
            showTool.Click += (s, e) => ToggleShow();
            topBar.Items.Add(showTool);
            mainHasThem = topBar.Items.Cast<ToolStripItem>().Skip(from).ToArray();

            toolRail = MainWindow.Rail();
            moveTool = new ToolStripButton("Move") { ToolTipText = "Drag a room to move it, and empty space to move the view" };
            moveTool.Click += (s, e) => { boxTool.Checked = lassoTool.Checked = false; PickRough('\0'); SyncTools(); };
            MainWindow.AddTool(toolRail, moveTool, "move");
            SetUpSelecting(toolRail);
            MainWindow.AddTool(toolRail, boxTool, "select");
            MainWindow.AddTool(toolRail, lassoTool, "lasso");
            boxTool.CheckedChanged += (s, e) => SyncTools();
            lassoTool.CheckedChanged += (s, e) => SyncTools();
            roughTool = new ToolStripButton("Rough in") { ToolTipText = "Paints roads, water, cliffs and ground across the whole board, as a plan" };
            roughTool.Click += (s, e) => PickRough(roughKind == 0 ? 'R' : '\0');
            MainWindow.AddTool(toolRail, roughTool, "rough");

            side = new Panel { Dock = DockStyle.Right, Width = 264, Padding = new Padding(8) };
            var newRegion = new Button { Text = "New region", Dock = DockStyle.Top, Height = 30 };
            newRegion.Click += (s, e) => Try(NewRegion);
            SetUpWalk();
            SetUpGroups();
            side.Controls.Add(checks);
            side.Controls.Add(walkButton);
            side.Controls.Add(Heading("Checks"));
            side.Controls.Add(newRegion);
            side.Controls.Add(regionBox);
            side.Controls.Add(Heading("Region"));
            side.Controls.Add(roomLabel);
            side.Controls.Add(Heading("Room"));

            showPanel = new ShowPanel("Show on the board", "showboard") { Visible = false };
            foreach (var box in new[] { showPictures, showGrid, showCaves, showOriginal, showEntrances, showContents, showShrink, showWalls }) showPanel.Add(box);
            SetUpCollision(showPanel);
            main.AddTimePreview(showPanel);
            showPanel.Add(showReach);
            showPanel.Add(showGroups);
            showPanel.Add(showLines);
            showPanel.Add(Heading("Sketch strength"));
            opacity.AutoSize = false;
            opacity.Height = 30;
            showPanel.Add(opacity);
            showPanel.Add(sketchOnTop);
            showPanel.Add(moveSketch);
            Action<string, Action> button = (text, act) =>
            {
                var b = new Button { Text = text, Height = 28 };
                b.Click += (s, e) => Try(act);
                showPanel.Add(b);
            };
            button("Load sketch", LoadSketch);
            button("Remove sketch", RemoveSketch);

            Controls.Add(showPanel);
            Controls.Add(board);
            Controls.Add(side);
            Controls.Add(hint);
            Controls.Add(toolRail);
            Controls.Add(roughBar = RoughBar());
            Controls.Add(topBar);
            Layout += (s, e) => showPanel.Fit(board.Bounds);
            showPanel.Open(showPanel.Wanted);
            showTool.Checked = showPanel.Wanted;
            SyncTools();
        }

        void SyncTools()
        {
            if (roughBar == null) return;
            roughTool.Checked = roughKind != 0;
            roughBar.Visible = roughKind != 0;
            moveTool.Checked = roughKind == 0 && !boxTool.Checked && !lassoTool.Checked;
        }

        internal void ToggleShow()
        {
            showPanel.Open(!showPanel.Visible);
            showTool.Checked = showPanel.Visible;
            main.SyncShow();
        }

        /// <summary>Turns the window into a part of the main window, or back. It has to be shown again after that.</summary>
        internal void SetDocked(bool docked)
        {
            Hide();
            if (docked)
            {
                MinimumSize = Size.Empty;
                WindowState = FormWindowState.Normal;
                TopLevel = false;
                FormBorderStyle = FormBorderStyle.None;
            }
            else
            {
                Dock = DockStyle.None;
                Parent = null;
                TopLevel = true;
                FormBorderStyle = FormBorderStyle.Sizable;
                MinimumSize = new Size(640, 420);
                if (Width < 900 || Height < 500) ClientSize = new Size(1240, 720);
            }
            foreach (var i in mainHasThem) i.Visible = !docked;
        }

        /// <summary>The first time that the tab shows, its size is known at last.</summary>
        void FitOnce()
        {
            if (cameBefore) return;
            cameBefore = true;
            FitView();
        }
    }
}
