using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using MinishMaker.Core;

namespace MinishMaker.UI
{
    /// <summary>What the tiles in the two tile lists do: words for the tile under the mouse, tints and letters, and a way to find one sort.</summary>
    public partial class MainWindow
    {
        const int TilesPerRow = 16;
        ToolStrip pickerBar;
        ToolStripButton pickerButton;
        ToolStripDropDownButton pickerViews;
        ToolStripComboBox pickerFind;

        void SetUpPicker()
        {
            pickerBar = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, Dock = DockStyle.Top, LayoutStyle = ToolStripLayoutStyle.Flow }; // wraps when the panel is narrow
            pickerButton = new ToolStripButton("Show what tiles do")
            {
                CheckOnClick = true, DisplayStyle = ToolStripItemDisplayStyle.Text,
                ToolTipText = "Tints the tiles and marks the special ones, with the same colors and letters as Show collision on the map.\nPoint at any tile to read what it does, at the bottom of the main window."
            };
            pickerButton.CheckedChanged += (s, e) => DrawLists();
            pickerViews = new ToolStripDropDownButton("Views") { DisplayStyle = ToolStripItemDisplayStyle.Text };
            foreach (var label in Collision.Labels)
            {
                var item = new ToolStripMenuItem(label) { CheckOnClick = true, Checked = true };
                item.CheckedChanged += (s, e) => DrawLists();
                item.Click += (s, e) => { if (((ToolStripMenuItem)s).Checked) pickerButton.Checked = true; };
                pickerViews.DropDownItems.Add(item);
            }
            pickerFind = new ToolStripComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AutoSize = false, Width = 130, ToolTipText = "Darkens every tile that is not of this sort" };
            pickerFind.Items.Add("All tiles");
            pickerFind.Items.AddRange(Collision.Sorts);
            pickerFind.Items.Add(MadeTiles);
            pickerFind.Items.Add(AddedTiles);
            pickerFind.SelectedIndex = 0;
            pickerFind.SelectedIndexChanged += (s, e) => { if (OnlyAdded != listsAdded || OnlyMade || listsMade) LayOutTiles(); if (pickerFind.SelectedIndex <= 0 || !OnlyAdded && !OnlyMade) FindTiles(); };
            pickerBar.Items.AddRange(new ToolStripItem[] { pickerButton, pickerViews, new ToolStripLabel("Find:"), pickerFind });
            SetUpTileLayout();
            tilePanel.Controls.Add(pickerBar);
            tilePanel.Controls.SetChildIndex(pickerBar, 1); // between the tabs and the handle
            SetUpAddedNote();

            foreach (var box in new[] { topTileGridBox, bottomTileGridBox })
            {
                var list = box;
                int layer = box == topTileGridBox ? 1 : 2;
                list.Paint += (s, e) =>
                {
                    try { DrawPicker(e.Graphics, layer); }
                    catch (Exception ex) { CrashReport.Write(ex); }
                };
                list.MouseMove += (s, e) => tileText.Text = PickerWords(layer, list.HoverIndex);
                list.MouseLeave += (s, e) => tileText.Text = "";
            }
            tileTabControl.SelectedIndexChanged += (s, e) => { if (pickerFind.SelectedIndex > 0) FindTiles(); };
        }

        void DrawLists()
        {
            topTileGridBox.Invalidate();
            bottomTileGridBox.Invalidate();
        }

        /// <summary>The whole list of a layer. It is read again each time, so it follows changes in the Metatile Editor.</summary>
        Collision TileList(int layer)
        {
            var box = layer == 1 ? topTileGridBox : bottomTileGridBox;
            return currentRoom == null || box.Tiles == null ? null : new Collision(currentRoom, layer, shownColumns[layer - 1], box.Tiles);
        }

        string PickerWords(int layer, int tile)
        {
            if (tile < 0 || currentRoom == null) return "";
            string words = new Collision(currentRoom, layer, 1, new[] { tile }).Words(Point.Empty);
            if (words == "") words = "Open ground.";
            bool blank = tile < ListTiles && clearTiles[layer - 1] != null && clearTiles[layer - 1][tile];
            return "Tile " + tile.ToString("X3") + (blank ? " (blank): " : ": ") + words + (layer == 1 && words != "Open ground." ? " On the top layer this only counts where Link walks up there." : "");
        }

        void DrawPicker(Graphics g, int layer)
        {
            DrawBlanks(g, layer);
            string sort = pickerFind.SelectedIndex > 0 ? (string)pickerFind.SelectedItem : null;
            if (!pickerButton.Checked && sort == null) return;
            var list = TileList(layer);
            if (list == null) return;
            var c = g.VisibleClipBounds;
            var part = Rectangle.FromLTRB((int)Math.Floor(c.Left / 16), (int)Math.Floor(c.Top / 16), (int)Math.Ceiling(c.Right / 16), (int)Math.Ceiling(c.Bottom / 16));
            if (pickerButton.Checked)
            {
                var show = Collision.Show.None;
                for (int i = 0; i < pickerViews.DropDownItems.Count; i++)
                    if (((ToolStripMenuItem)pickerViews.DropDownItems[i]).Checked) show |= (Collision.Show)(1 << i);
                list.Draw(g, show, 16, part);
            }
            if (sort != null && sort != AddedTiles && sort != MadeTiles) list.Dim(g, sort, 16, part);
        }

        /// <summary>Darkens the other tiles, says how many there are, and goes to the first one.</summary>
        void FindTiles()
        {
            DrawLists();
            ShowAddedNote();
            if (pickerFind.SelectedIndex <= 0) { statusText.Text = ""; return; }
            int layer = tileTabControl.SelectedTab == topTileTab ? 1 : 2;
            var list = TileList(layer);
            if (list == null) return;
            var sort = (string)pickerFind.SelectedItem;
            if (sort == AddedTiles) { statusText.Text = addedText.Text; return; }
            string where = layer == 1 ? "top" : "bottom";
            if (sort == MadeTiles)
            {
                int made = list.Tiles;
                statusText.Text = made == 0 ? "You haven't made or changed a " + where + " tile in this area yet. \"Make a tile\" does that." : made + " " + where + (made == 1 ? " tile of this area is" : " tiles of this area are") + " made or changed by you.";
                return;
            }
            var found = list.Find(sort);
            statusText.Text = found.Count == 0 ? "No " + where + " tile of this area is of the sort \"" + sort + "\"."
                : found.Count + " " + where + (found.Count == 1 ? " tile of this area is" : " tiles of this area are") + " of the sort \"" + sort + "\".";
            if (found.Count == 0) return;
            var box = layer == 1 ? topTileGridBox : bottomTileGridBox;
            var panel = box.Parent as ScrollableControl;
            if (panel != null) panel.AutoScrollPosition = new Point(0, Math.Max(0, (int)(found[0].Y * 16 * box.Zoom) - 32));
        }
    }
}
