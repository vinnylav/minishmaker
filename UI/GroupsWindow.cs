using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using MinishMaker.Core;
using MinishMaker.Utilities;
using PlacedRoom = MinishMaker.Core.WorldLayout.PlacedRoom;

namespace MinishMaker.UI
{
    /// <summary>Chest groups on the World board: counting, colors, notes, and moving rooms. What a group is, see Core/ChestGroups.cs.</summary>
    public partial class WorldWindow
    {
        readonly CheckBox showGroups = new CheckBox { Text = "Color rooms by chest group", Dock = DockStyle.Top, Height = 23 };
        static readonly Color[] GroupColors = new[] { 0x4E9F3D, 0xE0A030, 0x3D7EDB, 0x9A5BD0, 0xD0505A, 0x2AA6A0, 0xC76A1E, 0xC050A0, 0x8A8F2A, 0x5F6FD8, 0x38B070, 0xE07080 }
            .Select(c => Color.FromArgb(255, Color.FromArgb(c))).ToArray();
        GroupsWindow groupsWindow;
        ChestGroups groups; // as they were counted last
        int groupSignals;
        string groupsOn, groupsFailed; // the board as it was then, and why it could not be counted

        internal GroupsWindow OpenGroupsWindow { get { return groupsWindow; } }
        internal ChestGroups Counted { get { return groups; } }
        internal string CountFailed { get { return groupsFailed; } }
        internal int SignalsUsed { get { return groupSignals; } }

        void SetUpGroups()
        {
            groupsSoon.Tick += CountAfterChange;
            FormClosed += (s, e) => { groupsSoon.Dispose(); if (groupsWindow != null) groupsWindow.Close(); };
            showGroups.CheckedChanged += (s, e) => { if (showGroups.Checked) CountGroups(); board.Invalidate(); };
        }

        internal void OpenGroups()
        {
            if (groupsWindow == null)
            {
                groupsWindow = new GroupsWindow(this);
                groupsWindow.FormClosed += (s, e) => groupsWindow = null;
                WindowPlaces.Remember(groupsWindow, "chestgroups");
                groupsWindow.Show(Docked ? (IWin32Window)main : this);
            }
            groupsWindow.Count();
            groupsWindow.Activate();
        }

        /// <summary>Whether something was drawn or placed in a room's own lists and not saved, which the count can't see.</summary>
        internal bool UnsavedRooms { get { return Project.Instance.HasUnsaved; } }
        internal void SaveRooms() { main.SaveQuietly(); }

        /// <summary>Counts what is in each group, the way that Play does.</summary>
        internal void CountGroups()
        {
            groupsOn = world.ToString();
            groupsFailed = null;
            try
            {
                var plain = File.ReadAllBytes(Path.Combine(folder, "baserom.gba"));
                var known = (byte[])plain.Clone();
                NewRooms.AddTo(known, plain, folder);
                var built = new WorldBuild(folder, WorldLayout.Parse(groupsOn), known, NameOfKey, counting: true);
                groups = built.Groups;
                groupSignals = built.Story.SignalCount;
            }
            catch (Exception e) when (e is InvalidOperationException || e is IOException || e is InvalidDataException || e is FormatException)
            {
                groups = null;
                groupsFailed = e.Message;
            }
        }

        static string NameOfKey(int key)
        {
            string name;
            return Project.Instance.roomNames.TryGetValue(Tuple.Create(key >> 8, key & 0xFF), out name) && name.Trim(' ', '-') != "" ? name : "Room " + WorldBuild.IdOf(key);
        }
        internal string RoomName(int key) { return NameOfKey(key); }

        readonly Timer groupsSoon = new Timer { Interval = 600 };
        string groupNotes = ""; // as they are in the list of checks now

        /// <summary>After every change of the board. Several changes in a row are counted once.</summary>
        void GroupsChanged()
        {
            if (groupsOn == world.ToString()) return;
            groupsSoon.Stop();
            groupsSoon.Start();
        }

        void CountAfterChange(object sender, EventArgs e)
        {
            groupsSoon.Stop();
            if (IsDisposed || drag != Drag.None) { if (!IsDisposed) groupsSoon.Start(); return; }
            CountGroups();
            if (groupsWindow != null) groupsWindow.Counted();
            if (showGroups.Checked) board.Invalidate();
            if (groupNotes != string.Join("\n", GroupNotes().Select(n => n.Text))) CheckAgain();
        }

        /// <summary>A note for each group that is full, or nearly.</summary>
        List<Note> GroupNotes()
        {
            var notes = new List<Note>();
            if (groups == null) return notes;
            foreach (var g in groups.All.Where(g => g.Uses.Count > 0))
            {
                int over = g.Uses.Count(u => !u.Fits), left = groups.Left(g);
                var first = g.Uses.FirstOrDefault(u => !u.Fits);
                if (over > 0) notes.Add(new Note { Text = "The chest group \"" + g.Name + "\" is full, and " + over + (over == 1 ? " thing doesn't" : " things don't") + " fit. Move rooms to another group.",
                    Room = world.Find(WorldBuild.IdOf(first.Key)), Spot = new Point(first.X, first.Y) });
                else if (left <= 15) notes.Add(new Note { Text = "The chest group \"" + g.Name + "\" has space for only " + left + " more." });
            }
            return notes;
        }

        void AddGroupNotes(List<object> notes)
        {
            var found = GroupNotes();
            groupNotes = string.Join("\n", found.Select(n => n.Text));
            notes.InsertRange(0, found);
        }

        internal Color ColorOf(ChestGroups.Group g) { return GroupColors[(g.Own ? 10 + groups.All.Where(o => o.Own).ToList().IndexOf(g) : g.Number + 10) % GroupColors.Length]; }

        internal bool OnBoard(int key) { return world.Find(WorldBuild.IdOf(key)) != null; }
        internal IEnumerable<int> RoomsOnBoard { get { return world.Rooms.Select(r => r.Area << 8 | r.Room); } }
        internal bool MustStay(int key) { return ChestGroups.Stays(world, WorldBuild.IdOf(key)); }

        internal void GoToRoom(int key)
        {
            var r = world.Find(WorldBuild.IdOf(key));
            if (r == null) return;
            if (!Visible(r)) showCaves.Checked = true;
            Select(r);
            CenterOn(r);
        }

        /// <summary>Puts rooms in a group that was made, or with an empty name back in the game's own. Says how many could not move.</summary>
        internal int MoveToGroup(IEnumerable<int> rooms, string name)
        {
            var all = rooms.ToList();
            var go = all.Where(k => name == "" || !MustStay(k)).ToList();
            if (go.Count > 0)
            {
                Remember();
                if (name != "" && !world.ChestGroups.Contains(name)) world.ChestGroups.Add(name);
                foreach (int k in go) world.SetupOf(WorldBuild.IdOf(k))[ChestGroups.Setting] = name;
                CountGroups();
                Changed();
            }
            hint.Text = Moved(go.Count, all.Count - go.Count, name);
            return all.Count - go.Count;
        }

        internal static string Moved(int moved, int stayed, string name)
        {
            return (moved == 0 ? "" : moved + (moved == 1 ? " room is now in " : " rooms are now in ") + (name == "" ? "the game's own group. " : "\"" + name + "\". "))
                + (stayed == 0 ? "" : (stayed == 1 ? "One room stays where it is" : stayed + " rooms stay where they are") + ", because original events or things of the game are kept there.");
        }

        /// <summary>Asks for a name that no group has yet. Null if there is none.</summary>
        internal string AskGroupName(string title, string text, IWin32Window owner)
        {
            var name = Ask(title, "A name, such as a region or a dungeon:", text, owner);
            if (name == null || name == text) return null;
            if (world.ChestGroups.Contains(name)) throw new InvalidOperationException("There is a group called \"" + name + "\" already.");
            return name;
        }

        internal void AddGroup(string name) { Remember(); world.ChestGroups.Add(name); CountGroups(); Changed(); }

        internal void RenameGroup(string from, string to)
        {
            Remember();
            int at = world.ChestGroups.IndexOf(from);
            if (at < 0) world.ChestGroups.Add(to); else world.ChestGroups[at] = to;
            foreach (var s in world.Setups.Values.Where(s => s[ChestGroups.Setting].Trim() == from)) s[ChestGroups.Setting] = to;
            CountGroups();
            Changed();
        }

        /// <summary>Its rooms go back to the game's own groups.</summary>
        internal void RemoveGroup(string name)
        {
            Remember();
            world.ChestGroups.Remove(name);
            foreach (var s in world.Setups.Values.Where(s => s[ChestGroups.Setting].Trim() == name)) s[ChestGroups.Setting] = "";
            CountGroups();
            Changed();
        }

        /// <summary>The names of the groups that were made.</summary>
        internal List<string> OwnGroups { get { return world.ChestGroups.ToList(); } }

        /// <summary>For the menu of a room: the group of all selected rooms.</summary>
        ToolStripMenuItem GroupMenu()
        {
            var menu = new ToolStripMenuItem("Chest group");
            var keys = Group().Select(r => r.Area << 8 | r.Room).ToList();
            var now = keys.Select(k => { WorldLayout.Settings s; return world.Setups.TryGetValue(WorldBuild.IdOf(k), out s) ? s[ChestGroups.Setting].Trim() : ""; }).Distinct().ToList();
            Action<string, string> to = (text, name) => menu.DropDownItems.Add(new ToolStripMenuItem(text, null, (s, e) => Try(() => MoveToGroup(keys, name))) { Checked = now.Count == 1 && now[0] == name });
            to("The game's own", "");
            foreach (var name in OwnGroups) to(name.Replace("&", "&&"), name);
            menu.DropDownItems.Add(new ToolStripSeparator());
            menu.DropDownItems.Add("New group...", null, (s, e) => Try(() => { var name = AskGroupName("New chest group", "", this); if (name != null) MoveToGroup(keys, name); }));
            menu.DropDownItems.Add("Show all groups", null, (s, e) => Try(OpenGroups));
            return menu;
        }

        void DrawGroup(Graphics g, PlacedRoom r, RectangleF rect)
        {
            if (!showGroups.Checked || groups == null) return;
            using (var tint = new SolidBrush(Color.FromArgb(150, ColorOf(groups.Of(r.Area << 8 | r.Room))))) g.FillRectangle(tint, rect);
        }
    }

    /// <summary>Shows how full each chest group is and what is in it, and moves rooms between them.</summary>
    class GroupsWindow : Form
    {
        readonly WorldWindow board;
        readonly ListBox groupList = new ListBox { Dock = DockStyle.Fill, DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 50, IntegralHeight = false, AllowDrop = true };
        readonly ListBox roomList = new ListBox { Dock = DockStyle.Fill, DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 24, IntegralHeight = false, SelectionMode = SelectionMode.MultiExtended };
        readonly Label title = new Label { Dock = DockStyle.Top, Height = 30, Font = Theme.Title, TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false };
        readonly Label about = new Label { Dock = DockStyle.Top, Height = 44, UseMnemonic = false };
        readonly Label totals = new Label { Dock = DockStyle.Bottom, Height = 62, Padding = new Padding(0, 8, 0, 0) };
        readonly Label say = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false };
        readonly Button rename = new Button { Text = "Rename", Width = 84, Height = 28 }, remove = new Button { Text = "Delete", Width = 84, Height = 28 };
        readonly Button move = new Button { Text = "Move to...", Width = 100, Height = 28 }, find = new Button { Text = "Show on the board", Width = 140, Height = 28 };
        readonly Button save = new Button { Text = "Save and count", Width = 130, Dock = DockStyle.Right };
        Point pressed;
        int pressedOn = -1, over = -1;

        class RoomRow { public int Key; public string Text, Has; public bool Stays, Full; public override string ToString() { return Text; } }

        public GroupsWindow(WorldWindow board)
        {
            this.board = board;
            Text = "Chest groups";
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(900, 620);
            MinimumSize = new Size(700, 440);
            Padding = new Padding(12);
            Font = Theme.Plain;

            var left = new Panel { Dock = DockStyle.Left, Width = 330 };
            var leftButtons = Row();
            var add = new Button { Text = "New group", Width = 100, Height = 28 };
            leftButtons.Controls.AddRange(new Control[] { add, rename, remove });
            left.Controls.Add(groupList);
            left.Controls.Add(totals);
            left.Controls.Add(leftButtons);
            var right = new Panel { Dock = DockStyle.Fill, Padding = new Padding(14, 0, 0, 0) };
            var rightButtons = Row();
            rightButtons.Controls.AddRange(new Control[] { move, find });
            right.Controls.Add(roomList);
            right.Controls.Add(about);
            right.Controls.Add(title);
            right.Controls.Add(rightButtons);
            var bottom = new Panel { Dock = DockStyle.Bottom, Height = 40, Padding = new Padding(0, 8, 0, 0) };
            bottom.Controls.Add(say);
            bottom.Controls.Add(save);
            Controls.Add(right);
            Controls.Add(left);
            Controls.Add(bottom);

            groupList.DrawItem += DrawGroup;
            groupList.SelectedIndexChanged += (s, e) => ShowGroup();
            groupList.DragEnter += (s, e) => e.Effect = e.Data.GetDataPresent(typeof(int[])) ? DragDropEffects.Move : DragDropEffects.None;
            groupList.DragOver += (s, e) =>
            {
                var g = At(e);
                e.Effect = g != null && CanTake(g) ? DragDropEffects.Move : DragDropEffects.None;
                Over(g == null ? -1 : groupList.Items.IndexOf(g));
            };
            groupList.DragLeave += (s, e) => Over(-1);
            groupList.DragDrop += (s, e) =>
            {
                var g = At(e);
                Over(-1);
                if (g != null && CanTake(g)) Try(() => MoveRooms((int[])e.Data.GetData(typeof(int[])), g.Own ? g.Name : ""));
            };
            roomList.DrawItem += DrawRoom;
            roomList.SelectedIndexChanged += (s, e) => SetButtons();
            roomList.DoubleClick += (s, e) => Find();
            roomList.MouseDown += (s, e) => { pressed = e.Location; pressedOn = e.Button == MouseButtons.Left ? roomList.IndexFromPoint(e.Location) : -1; };
            roomList.MouseUp += (s, e) => pressedOn = -1;
            roomList.MouseMove += (s, e) =>
            {
                if (e.Button != MouseButtons.Left || pressedOn < 0 || Math.Abs(e.X - pressed.X) + Math.Abs(e.Y - pressed.Y) < 8) return;
                // A list takes other rows while the mouse moves, so the row under the press counts when it is not among the picked ones.
                var keys = Picked.Any(r => roomList.Items.IndexOf(r) == pressedOn) ? Picked.Select(r => r.Key).ToArray() : new[] { ((RoomRow)roomList.Items[pressedOn]).Key };
                pressedOn = -1;
                roomList.DoDragDrop(keys, DragDropEffects.Move);
            };
            add.Click += (s, e) => Try(() => { var name = board.AskGroupName("New chest group", "", this); if (name != null) { board.AddGroup(name); Fill(name); say.Text = "Now put rooms in it: pick another group, select rooms, and drag them here."; } });
            rename.Click += (s, e) => Try(() => { var old = Current.Name; var name = board.AskGroupName("Rename the group", old, this); if (name != null) { board.RenameGroup(old, name); Fill(name); } });
            remove.Click += (s, e) => Try(() => { int rooms = roomList.Items.Count; board.RemoveGroup(Current.Name); Fill(null); say.Text = rooms == 0 ? "" : "Its rooms are back in the game's own groups. Ctrl+Z on the World board undoes that."; });
            move.Click += (s, e) => MoveMenu().Show(move, new Point(0, move.Height));
            find.Click += (s, e) => Find();
            save.Click += (s, e) => Try(() => { board.SaveRooms(); Count(); });
            Activated += (s, e) => TellUnsaved();
            Theme.Apply(this);
        }

        static FlowLayoutPanel Row() { return new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 40, Padding = new Padding(0, 6, 0, 0), WrapContents = false }; }

        ChestGroups.Group Current { get { return groupList.SelectedItem as ChestGroups.Group; } }
        IEnumerable<RoomRow> Picked { get { return roomList.SelectedItems.Cast<RoomRow>(); } }

        void Try(Action act)
        {
            try { act(); }
            catch (InvalidOperationException e) { MessageBox.Show(this, e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Information); }
            catch (Exception e) { CrashReport.Write(e); MessageBox.Show(this, e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }

        /// <summary>The board was counted again.</summary>
        public void Counted() { Fill(Current == null ? null : Current.Name); }

        public void Count()
        {
            UseWaitCursor = true;
            try { board.CountGroups(); }
            finally { UseWaitCursor = false; }
            Counted();
        }

        /// <summary>Shows what was counted, with this group in front, or else the fullest one.</summary>
        void Fill(string pick)
        {
            var c = board.Counted;
            groupList.BeginUpdate();
            groupList.Items.Clear();
            if (c != null) groupList.Items.AddRange(c.All.OrderBy(g => g.Own ? 0 : g.Number > 0 ? 1 : 2).ToArray());
            groupList.EndUpdate();
            var all = groupList.Items.Cast<ChestGroups.Group>().ToList();
            var show = all.FirstOrDefault(g => g.Name == pick) ?? all.OrderByDescending(g => Full(g)).FirstOrDefault();
            if (show != null) groupList.SelectedItem = show;
            totals.Text = c == null ? "" : "Your own groups can hold " + Math.Max(0, ChestGroups.Space - c.SpaceUsed) + " more things in total.\nSignals, gifts and switches: " + board.SignalsUsed + " of " + WorldStory.MostSignals
                + " used. They share one list for the whole world.";
            ShowGroup();
            TellUnsaved();
        }

        void TellUnsaved()
        {
            bool unsaved = board.UnsavedRooms;
            save.Visible = unsaved;
            if (board.CountFailed != null) say.Text = "Can't count: " + board.CountFailed;
            else if (unsaved) say.Text = "What you drew or changed in rooms since the last save isn't counted yet.";
            else if (say.Text.StartsWith("What you drew")) say.Text = "";
        }

        float Full(ChestGroups.Group g) { int n = g.Uses.Count, all = Limit(g); return all == 0 ? n : (float)n / all; }
        int Limit(ChestGroups.Group g) { return g.Uses.Count(u => u.Fits) + board.Counted.Left(g); }

        void ShowGroup()
        {
            var g = Current;
            var picked = new HashSet<int>(Picked.Select(r => r.Key));
            roomList.BeginUpdate();
            roomList.Items.Clear();
            if (g != null)
            {
                var c = board.Counted;
                var uses = g.Uses.GroupBy(u => u.Key).ToDictionary(u => u.Key, u => u.ToList());
                foreach (int key in board.RoomsOnBoard.Concat(uses.Keys).Distinct().Where(k => c.Of(k) == g).OrderByDescending(k => uses.ContainsKey(k) ? uses[k].Count : 0).ThenBy(k => board.RoomName(k), StringComparer.OrdinalIgnoreCase))
                {
                    List<ChestGroups.Use> has;
                    if (!uses.TryGetValue(key, out has)) has = new List<ChestGroups.Use>();
                    roomList.Items.Add(new RoomRow { Key = key, Text = board.RoomName(key), Has = string.Join(", ", has.GroupBy(u => u.What).Select(u => Many(u.Count(), u.Key))), Stays = board.MustStay(key), Full = has.Any(u => !u.Fits) });
                }
            }
            for (int i = 0; i < roomList.Items.Count; i++) if (picked.Contains(((RoomRow)roomList.Items[i]).Key)) roomList.SetSelected(i, true);
            roomList.EndUpdate();
            title.Text = g == null ? "" : g.Name;
            int lost = g == null ? 0 : g.Uses.Count(u => !u.Fits);
            about.Text = g == null ? "" : lost > 0 ? Many(lost, "thing") + " here won't be in your game, because the group is full. Move some rooms to another group."
                : roomList.Items.Count == 0 ? (g.Own ? "No rooms yet. Pick another group, select rooms in it, and drag them onto this one." : "No rooms of your world are in this group.")
                : "Each chest, item on the ground and bombable wall takes one place.\n" + (g.Own ? "You made this group." : "One of the game's own groups. Every room starts in one, by its area.");
            SetButtons();
        }

        static string Many(int n, string what)
        {
            if (n == 1) return "1 " + what;
            return n + " " + (what == ChestGroups.Item ? "items on the ground" : what == ChestGroups.Original ? "chests or walls of the original room" : what + "s");
        }

        void SetButtons()
        {
            rename.Enabled = remove.Enabled = Current != null && Current.Own;
            move.Enabled = roomList.SelectedItems.Count > 0;
            find.Enabled = roomList.SelectedItems.Count == 1 && board.OnBoard(Picked.First().Key);
        }

        void Find() { if (find.Enabled) Try(() => board.GoToRoom(Picked.First().Key)); }

        bool CanTake(ChestGroups.Group g) { return g != Current && (g.Own || Current.Own); }

        ContextMenuStrip MoveMenu()
        {
            var menu = new ContextMenuStrip();
            var keys = Picked.Select(r => r.Key).ToArray();
            foreach (var name in board.OwnGroups.Where(n => Current == null || n != Current.Name)) { var to = name; menu.Items.Add(name.Replace("&", "&&"), null, (s, e) => Try(() => MoveRooms(keys, to))); }
            if (Current != null && Current.Own) menu.Items.Add("The game's own group", null, (s, e) => Try(() => MoveRooms(keys, "")));
            if (menu.Items.Count > 0) menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("New group...", null, (s, e) => Try(() => { var name = board.AskGroupName("New chest group", "", this); if (name != null) MoveRooms(keys, name); }));
            return menu;
        }

        internal void MoveRooms(int[] keys, string name)
        {
            var from = Current == null ? null : Current.Name;
            int stayed = board.MoveToGroup(keys, name);
            Fill(from);
            say.Text = WorldWindow.Moved(keys.Length - stayed, stayed, name);
        }

        ChestGroups.Group At(DragEventArgs e)
        {
            int i = groupList.IndexFromPoint(groupList.PointToClient(new Point(e.X, e.Y)));
            return i < 0 || i >= groupList.Items.Count ? null : (ChestGroups.Group)groupList.Items[i];
        }

        void Over(int i) { if (over != i) { over = i; groupList.Invalidate(); } }

        void DrawGroup(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || board.Counted == null) return;
            var g = (ChestGroups.Group)groupList.Items[e.Index];
            bool on = (e.State & DrawItemState.Selected) != 0 || e.Index == over;
            Color ink = on ? Theme.OnInk : Theme.Ink, dim = on ? Theme.OnInk : Theme.Dim;
            int n = g.Uses.Count, limit = Limit(g);
            using (var back = new SolidBrush(on ? Theme.On : Theme.Field)) e.Graphics.FillRectangle(back, e.Bounds);
            var r = new Rectangle(e.Bounds.X + 10, e.Bounds.Y + 7, e.Bounds.Width - 20, 18);
            using (var dot = new SolidBrush(board.ColorOf(g))) e.Graphics.FillRectangle(dot, r.X, r.Y + 3, 11, 11);
            var count = n + " of " + limit;
            int wide = TextRenderer.MeasureText(count, Theme.Plain).Width;
            TextRenderer.DrawText(e.Graphics, g.Name, g.Own ? Theme.Bold : Theme.Plain, new Rectangle(r.X + 17, r.Y, r.Width - 21 - wide, 18), ink, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(e.Graphics, count, Theme.Plain, new Rectangle(r.Right - wide, r.Y, wide, 18), n > limit ? (on ? ink : Color.FromArgb(224, 72, 64)) : dim, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
            var bar = new Rectangle(r.X, r.Bottom + 7, r.Width, 7);
            using (var back = new SolidBrush(Theme.Hover)) e.Graphics.FillRectangle(back, bar);
            float full = Math.Min(1, Full(g));
            if (n > 0)
                using (var fill = new SolidBrush(n > limit || full >= 1 ? Color.FromArgb(224, 72, 64) : full >= 0.9f ? Color.FromArgb(230, 160, 40) : Color.FromArgb(80, 170, 90)))
                    e.Graphics.FillRectangle(fill, bar.X, bar.Y, Math.Max(3, (int)(bar.Width * full)), bar.Height);
            using (var line = new Pen(Theme.Line)) e.Graphics.DrawLine(line, e.Bounds.X, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
        }

        void DrawRoom(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            var r = (RoomRow)roomList.Items[e.Index];
            bool on = (e.State & DrawItemState.Selected) != 0;
            using (var back = new SolidBrush(on ? Theme.On : Theme.Field)) e.Graphics.FillRectangle(back, e.Bounds);
            var b = new Rectangle(e.Bounds.X + 8, e.Bounds.Y, e.Bounds.Width - 16, e.Bounds.Height);
            int half = b.Width * 2 / 5;
            TextRenderer.DrawText(e.Graphics, r.Text, Theme.Plain, new Rectangle(b.X, b.Y, half - 8, b.Height), on ? Theme.OnInk : Theme.Ink, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            var has = (r.Has == "" ? "nothing yet" : r.Has) + (r.Full ? " (doesn't fit)" : "") + (r.Stays ? " (can't move: keeps original things)" : "");
            TextRenderer.DrawText(e.Graphics, has, Theme.Plain, new Rectangle(b.X + half, b.Y, b.Width - half, b.Height), on ? Theme.OnInk : r.Full ? Color.FromArgb(224, 72, 64) : Theme.Dim, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }
}
