using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using MinishMaker.Core;
using MinishMaker.Utilities;

namespace MinishMaker.UI
{
    /// <summary>
    /// "New room": rooms that the original game doesn't have (see NewRooms). They are made from the Edit menu, the room list and the World board.
    /// </summary>
    public partial class MainWindow
    {
        const int NarrowestRoom = 15, LowestRoom = 10, LargestRoom = 63;
        ToolStripMenuItem removeRoomItem;
        Button newRoomButton;

        void SetUpNewRooms()
        {
            const string tip = "Makes a room that the original game doesn't have. An area can have up to 64 rooms.";
            var make = new ToolStripMenuItem("New Room...", null, (s, e) => TryPlace(() => AskNewRoom(currentArea, currentRoom == null ? -1 : currentRoom.Index, null))) { ToolTipText = tip };
            editToolStripMenuItem.DropDownItems.Insert(0, make);
            editToolStripMenuItem.DropDownOpening += (s, e) => make.Enabled = HasProject;

            newRoomButton = new Button { Text = "New room...", Dock = DockStyle.Bottom, Height = 28, Font = Theme.Plain, Enabled = false };
            new ToolTip().SetToolTip(newRoomButton, tip);
            newRoomButton.Click += (s, e) => TryPlace(() => AskNewRoom(currentArea, currentRoom == null ? -1 : currentRoom.Index, null));
            roomPanel.Controls.Add(newRoomButton);

            nodeContextMenu.Items.Add("New room here...", null, (s, e) => TryPlace(() => { int area, room; Picked(out area, out room); AskNewRoom(area, room, null); }));
            removeRoomItem = new ToolStripMenuItem("Remove this new room...", null, (s, e) => TryPlace(() => { int area, room; Picked(out area, out room); AskRemoveRoom(area, room); }));
            nodeContextMenu.Items.Add(removeRoomItem);
            nodeContextMenu.Opening += (s, e) =>
            {
                int area, room;
                Picked(out area, out room);
                removeRoomItem.Visible = HasProject && room >= 0 && ROM.Instance.IsNew(area, room);
            };
        }

        static bool HasProject { get { return Project.Instance != null && Project.Instance.Loaded && MapManager.Instance != null; } }

        /// <summary>The area and room that are picked in the list. Room is -1 for an area.</summary>
        void Picked(out int area, out int room)
        {
            var node = roomTreeView.SelectedNode;
            area = room = -1;
            if (node == null) return;
            area = Convert.ToInt32((node.Parent ?? node).Name, 16);
            if (node.Parent != null) room = Convert.ToInt32(node.Name, 16);
        }

        static string AreaTitle(int area)
        {
            string name;
            return Project.Instance.roomNames.TryGetValue(Tuple.Create(area, -1), out name) && name.Trim(' ', '-') != "" ? name : "Area " + area.ToString("X2");
        }

        class Entry { public int Number; public string Text; public override string ToString() { return Text; } }

        /// <summary>The rooms of an area whose tiles a new room can have.</summary>
        static List<Room> Lenders(int area)
        {
            return MapManager.Instance.MapAreas.Where(a => a.Index == area).SelectMany(a => a.Rooms).Where(r => NewRooms.CanLend(ROM.Instance.romData, area, r.Index)).ToList();
        }

        /// <summary>Asks for everything about a new room and makes it. At is its place on the World board, or null for beside the rest.</summary>
        internal void AskNewRoom(int area, int like, Point? at)
        {
            if (!HasProject) return;
            using (var f = new Form { Text = "New room", ClientSize = new Size(400, 312), FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false, Font = Theme.Plain })
            {
                const int left = 14, field = 130, wide = 256;
                Func<string, Control, int, Control> row = (text, c, y) =>
                {
                    f.Controls.Add(new Label { Text = text, Location = new Point(left, y + 3), Size = new Size(field - left - 4, 20) });
                    c.Location = new Point(field, y);
                    f.Controls.Add(c);
                    return c;
                };
                var areas = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = wide, MaxDropDownItems = 20, Name = "area" };
                var likes = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = wide, MaxDropDownItems = 20, Name = "like" };
                var name = new TextBox { Width = wide, MaxLength = 40, Name = "name" };
                var w = new NumericUpDown { Minimum = NarrowestRoom, Maximum = LargestRoom, Value = 30, Width = 60, Name = "width" };
                var h = new NumericUpDown { Minimum = LowestRoom, Maximum = LargestRoom, Value = 20, Width = 60, Name = "height" };
                row("Area", areas, 14);
                row("With the tiles of", likes, 46);
                row("Name", name, 78);
                row("Size in tiles", w, 110);
                f.Controls.Add(new Label { Text = "by", Location = new Point(field + 64, 113), Size = new Size(24, 20) });
                h.Location = new Point(field + 90, 110);
                f.Controls.Add(h);
                var empty = new RadioButton { Text = "Start with plain ground", Location = new Point(field, 142), Size = new Size(wide, 22), Checked = true, Name = "empty" };
                var copy = new RadioButton { Text = "Start as a copy of that room", Location = new Point(field, 166), Size = new Size(wide, 22), Name = "copy" };
                var board = new CheckBox { Text = "Put it on the World board", Location = new Point(field, 194), Size = new Size(wide, 22), Checked = true, Enabled = at == null, Name = "board" };
                var left2 = new Label { Location = new Point(left, 226), Size = new Size(372, 38), Name = "left" };
                var ok = new Button { Text = "Make the room", DialogResult = DialogResult.OK, Location = new Point(192, 272), Size = new Size(110, 28), Name = "ok" };
                var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Location = new Point(308, 272), Size = new Size(78, 28) };
                f.Controls.AddRange(new Control[] { empty, copy, board, left2, ok, cancel });
                f.AcceptButton = ok;
                f.CancelButton = cancel;

                foreach (var a in MapManager.Instance.MapAreas.Where(a => Lenders(a.Index).Count > 0)) areas.Items.Add(new Entry { Number = a.Index, Text = AreaTitle(a.Index) });
                Func<ComboBox, int> number = c => c.SelectedItem == null ? -1 : ((Entry)c.SelectedItem).Number;
                Action sized = () =>
                {
                    if (!copy.Checked || number(likes) < 0) return;
                    var size = LoadedRoom(number(areas), number(likes)).roomSize;
                    w.Value = Math.Max(w.Minimum, Math.Min(w.Maximum, size.X));
                    h.Value = Math.Max(h.Minimum, Math.Min(h.Maximum, size.Y));
                };
                string given = "";
                areas.SelectedIndexChanged += (s, e) =>
                {
                    int now = number(areas), free = NewRooms.Left(ROM.Instance.plain, Project.Instance.projectPath, now);
                    likes.Items.Clear();
                    foreach (var r in Lenders(now)) likes.Items.Add(new Entry { Number = r.Index, Text = NameOfKey(now << 8 | r.Index) });
                    likes.SelectedItem = likes.Items.Cast<Entry>().FirstOrDefault(r => now == area && r.Number == like) ?? likes.Items[0];
                    left2.Text = free == 0 ? AreaTitle(now) + " is full: an area can have 64 rooms." : AreaTitle(now) + " has space for " + free + (free == 1 ? " more room." : " more rooms.") + " They share its tiles, its music and its save space for chests.";
                    ok.Enabled = free > 0;
                    if (name.Text == given) name.Text = given = free == 0 ? "" : "New room " + NewRooms.Free(ROM.Instance.plain, Project.Instance.projectPath, now).ToString("X2");
                };
                likes.SelectedIndexChanged += (s, e) => sized();
                copy.CheckedChanged += (s, e) => sized();
                areas.SelectedItem = areas.Items.Cast<Entry>().FirstOrDefault(a => a.Number == area) ?? areas.Items.Cast<Entry>().FirstOrDefault(a => a.Number == 3) ?? areas.Items[0];
                Theme.Apply(f);
                if (f.ShowDialog(this) != DialogResult.OK) return;
                MakeRoom(number(areas), number(likes), (int)w.Value, (int)h.Value, copy.Checked, name.Text, board.Checked, at);
            }
        }

        static Room LoadedRoom(int area, int index)
        {
            var room = MapManager.Instance.FindRoom(area, index);
            if (!room.Loaded) room.LoadRoom(area);
            return room;
        }

        /// <summary>Makes a new room and opens it.</summary>
        internal Room MakeRoom(int area, int like, int w, int h, bool copy, string name, bool onBoard, Point? at)
        {
            ShowOwn();
            EndStroke();
            var from = LoadedRoom(area, like);
            Room room;
            using (from.InPhase(1)) room = Project.Instance.AddRoom(area, from, w, h, RoughTiles.StartOf(area, from), copy, CleanName(name));
            if (room == null) throw new InvalidOperationException(AreaTitle(area) + " is full: an area can have 64 rooms.");
            var nodes = roomTreeView.Nodes.Cast<TreeNode>().First(n => Convert.ToInt32(n.Name, 16) == area).Nodes;
            nodes.Insert(nodes.Cast<TreeNode>().Count(n => Convert.ToInt32(n.Name, 16) < room.Index), new TreeNode(NameOfKey(area << 8 | room.Index)) { Name = StringUtil.AsStringHex(room.Index, 1) });
            if (onBoard || at != null) Board().AddRoom(area, room.Index, at);
            ChangeRoom(area, room.Index);
            statusText.Text = "Made " + NameOfKey(area << 8 | room.Index) + ", room " + WorldWindow.IdOf(area, room.Index) + "." + (onBoard || at != null ? " It is on the World board too. Move it there to where it belongs, or add an entrance that leads to it." : " To get there in the game, put it on the World board.");
            return room;
        }

        /// <summary>The project file keeps names between commas.</summary>
        static string CleanName(string name) { return new string(name.Select(c => c == ',' || c == '=' || char.IsControl(c) ? ' ' : c).ToArray()).Trim(); }

        void AskRemoveRoom(int area, int room)
        {
            if (MessageBox.Show(this, "Remove " + NameOfKey(area << 8 | room) + " with everything drawn and placed in it? Ctrl + Z doesn't bring it back, but File > Backups can, if it is a few minutes old.",
                "Remove a room", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK) return;
            RemoveRoom(area, room);
        }

        internal void RemoveRoom(int area, int room)
        {
            ShowOwn();
            EndStroke();
            var name = NameOfKey(area << 8 | room);
            var world = Board();
            world.ForgetRoom(WorldWindow.IdOf(area, room));
            if (currentRoom != null && currentArea == area && currentRoom.Index == room) ChangeRoom(area, MapManager.Instance.MapAreas.Single(a => a.Index == area).Rooms.First(r => !ROM.Instance.IsNew(area, r.Index)).Index);
            Project.Instance.RemoveRoom(area, room);
            world.SaveWorld();
            roomTreeView.Nodes.Cast<TreeNode>().First(n => Convert.ToInt32(n.Name, 16) == area).Nodes.Cast<TreeNode>().First(n => Convert.ToInt32(n.Name, 16) == room).Remove();
            FindNeighbors(false);
            statusText.Text = "Removed " + name + ".";
        }
    }

    static partial class RoughTiles
    {
        /// <summary>The ground and the top tile that a new room starts with: the plain floor that the other room has most of.</summary>
        public static int[] StartOf(int area, Room like)
        {
            int[] most = new int[3], floor = { 0, -1, -1 };
            foreach (int layer in new[] { 2, 1 })
            {
                double best = 0;
                var uses = Count(new[] { like }, layer).OrderByDescending(u => u.Value).ToList();
                most[layer] = uses[0].Key;
                foreach (var use in uses.Take(60))
                {
                    var surface = Collision.SurfaceOf(like, use.Key, layer);
                    if (surface != Collision.Surface.Open && surface != Collision.Surface.Path) continue;
                    bool plain, covers, empty;
                    Color look;
                    using (var b = like.TilePicture(layer, use.Key)) { if (b == null) continue; look = Look(b, out plain, out covers, out empty); }
                    if (!covers || look.GetBrightness() < .06f) continue; // black tiles are the outside of a room
                    double score = use.Value * (plain ? 4.0 : 1) * (surface == Collision.Surface.Path ? 1 : 3);
                    if (score > best) { best = score; floor[layer] = use.Key; }
                }
                if (layer == 2 && floor[2] >= 0) return new[] { floor[2], Math.Max(0, ClearTop(area)) };
            }
            // In some dungeons Link walks on the top layer.
            return new[] { most[2], floor[1] >= 0 ? floor[1] : most[1] };
        }
    }
}
