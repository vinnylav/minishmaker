using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using MinishMaker.Core;
using PlacedRoom = MinishMaker.Core.WorldLayout.PlacedRoom;

namespace MinishMaker.UI
{
    /// <summary>
    /// "Original map" (F6): shows the open room, and every room on the World board, the way the ROM has them.
    /// Nothing can be changed there, but it can be selected, copied and picked from. Your own room stays loaded behind it.
    /// </summary>
    public partial class MainWindow
    {
        ToolStripButton originalButton, cutOption, deleteOption, putOption;
        Label originalNote;
        Room originalRoom, originalOf; // the open room as the ROM has it, and the room of yours that it belongs to
        Bitmap[] originalLayers;

        /// <summary>True while the original game shows instead of your own map.</summary>
        internal bool OriginalOn { get { return originalButton != null && originalButton.Checked; } }

        /// <summary>True while the drawing map shows the original room.</summary>
        bool ShowsOriginal { get { return OriginalOn && currentRoom != null && originalOf == currentRoom; } }

        /// <summary>The room that the drawing map shows: yours, or the original one. Only the first may be changed.</summary>
        Room SeenRoom { get { return ShowsOriginal ? originalRoom : currentRoom; } }

        Bitmap[] SeenLayers { get { return ShowsOriginal ? originalLayers : mapLayers; } }

        void SetUpOriginalMap()
        {
            originalButton = Icons.On(new ToolStripButton("Original map") { CheckOnClick = true, ToolTipText = "Shows the map as the original game has it, and back (F6).\nYou can select, copy, save stamps and pick tiles there. Your own map stays as it is." }, "original");
            originalButton.CheckedChanged += (s, e) => SwitchOriginal();
            originalNote = new Label { Dock = DockStyle.Bottom, Height = 28, Visible = false, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(8, 0, 8, 0), Font = Theme.Bold, BackColor = Color.FromArgb(232, 176, 64), ForeColor = Color.FromArgb(28, 24, 16) };
            Controls.Add(originalNote);
            mapGridBox.Paint += (s, e) =>
            {
                if (!ShowsOriginal) return;
                using (var pen = new Pen(originalNote.BackColor, 4)) e.Graphics.DrawRectangle(pen, 1, 1, originalRoom.roomSize.X * 16 - 3, originalRoom.roomSize.Y * 16 - 3);
            };
        }

        internal void FlipOriginal() { if (originalButton.Enabled) originalButton.Checked = !originalButton.Checked; }

        /// <summary>Goes back to your own map, before anything changes it.</summary>
        void ShowOwn() { if (OriginalOn) originalButton.Checked = false; }

        void SwitchOriginal()
        {
            EndStroke();
            selecting = false;
            if (grab != null) LetGo();
            if (pasting && OriginalOn) StopPasting();
            bool selected = currentRoom != null && (selectionRoom == currentRoom || selectionRoom == originalRoom) && selection.Width > 0;
            LoadOriginal();
            if (selected && new Rectangle(0, 0, SeenRoom.roomSize.X, SeenRoom.roomSize.Y).Contains(selection)) selectionRoom = SeenRoom; // the same place in the other one
            else selection = Rectangle.Empty;
            if (currentRoom != null) mapGridBox.SelectedIndex = -1;
            UpdateViewLayer(viewLayer);
            FindNeighbors(false);
            SyncTools();
            if (worldWindow != null) worldWindow.OriginalSwitched();
            mapGridBox.Invalidate();
            if (currentRoom == null) return;
            statusText.Text = ShowsOriginal ? "This is the original room. F6 goes back to yours." : "This is your own room again.";
        }

        /// <summary>Reads the open room from the ROM, if the original map is on.</summary>
        void LoadOriginal()
        {
            if (originalLayers != null) foreach (var b in originalLayers) if (mapGridBox.Image != b) b.Dispose();
            originalRoom = originalOf = null;
            originalLayers = null;
            if (OriginalOn && currentRoom != null)
            {
                try
                {
                    var room = Room.Original(currentArea, currentRoom.Index);
                    originalLayers = room.DrawRoom(currentArea, true, true);
                    originalRoom = room;
                    originalOf = currentRoom;
                    if (ROM.Instance.IsNew(currentArea, currentRoom.Index)) originalNote.Text = "This room is new. Here is the original room that it has its tiles from. Select, copy or right-click a tile. F6 goes back to yours.";
                    else {
                    Point a = room.roomSize, b = currentRoom.roomSize;
                    originalNote.Text = "Original map. Select, copy or right-click a tile. F6 goes back to yours." + (a == b ? "" : " This room was " + a.X + " by " + a.Y + ", and yours is " + b.X + " by " + b.Y + ".");
                    }
                }
                catch (Exception ex)
                {
                    CrashReport.Write(ex);
                    originalNote.Text = "The original of this room can't be shown, so this is your own.";
                }
            }
            originalNote.Visible = OriginalOn && currentRoom != null;
        }

        /// <summary>A press of the mouse on the original room, which can only be looked at and copied from.</summary>
        void PressOriginal(MouseButtons button)
        {
            if (HoverTile() == null) return;
            lastTilePos = mapGridBox.GetIndexPoint(mapGridBox.HoverIndex);
            if (button == MouseButtons.Right)
            {
                if (!HasLayer(selectedLayer) || selectedLayer == 1 && originalRoom.TopIsPicture) return;
                TakeTile(mapGridBox.HoverIndex);
                statusText.Text = "Picked this tile. Press F6 and draw with it in your own room.";
            }
            else if (button == MouseButtons.Left && !(selectButton.Checked && SelectClick(button)))
                statusText.Text = "This is the original map, so nothing changes here. F6 goes back to yours. To copy from it, use Select.";
        }

        /// <summary>Puts the selected piece of the original into your own room, on the same place.</summary>
        void PutOriginal()
        {
            if (!ShowsOriginal || !NeedSelection()) return;
            var box = selection;
            var piece = PieceOf(box);
            ShowOwn();
            if (!box.IntersectsWith(new Rectangle(0, 0, currentRoom.roomSize.X, currentRoom.roomSize.Y))) { statusText.Text = "Your room is smaller, so that place is outside it. Use Copy and Paste for this."; return; }
            held = piece;
            PasteAt(box.Location);
            statusText.Text = "Your room has the original piece there now. Ctrl + Z takes it back.";
        }

        /// <summary>What the original game keeps in this room, where it has it.</summary>
        void DrawOriginalMarks(Graphics g)
        {
            DrawCollision(g);
            if (originalsItem.Checked) foreach (var o in Original.In(originalRoom)) o.Draw(g, new PointF(o.X, o.Y), 7, true);
        }
    }

    public partial class WorldWindow
    {
        readonly Dictionary<string, Bitmap> originalPictures = new Dictionary<string, Bitmap>();
        ToolStripButton originalTool;

        /// <summary>The pictures of the rooms that show now.</summary>
        Dictionary<string, Bitmap> Seen { get { return main.OriginalOn ? originalPictures : pictures; } }

        internal void OriginalSwitched()
        {
            originalTool.Checked = main.OriginalOn;
            ForgetTints();
            hint.Text = main.OriginalOn ? "Original map: every room shows how the original game has it, on its place on your board. F6 goes back to your rooms." : Help;
            board.Invalidate();
        }

        /// <summary>The original room at the scale of the board. What doesn't fit into your room is cut off.</summary>
        static Bitmap OriginalPicture(PlacedRoom r)
        {
            var layers = Room.Original(r.Area, r.Room).DrawRoom(r.Area, true, true);
            var small = new Bitmap(r.W * 8, r.H * 8);
            using (var g = Graphics.FromImage(small))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                foreach (int l in new[] { 1, 0 }) g.DrawImage(layers[l], new Rectangle(0, 0, layers[l].Width / 2, layers[l].Height / 2));
            }
            foreach (var b in layers) b.Dispose();
            return small;
        }

        void ForgetOriginals()
        {
            foreach (var b in originalPictures.Values) if (b != null) b.Dispose();
            originalPictures.Clear();
        }
    }
}
