using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using MinishMaker.Core;

namespace MinishMaker.UI
{
    /// <summary>
    /// A piece of a room that is kept under a name, to put into other rooms. All of them are in Stamps.txt in the project folder, one line each.
    /// </summary>
    class Stamp
    {
        public const string FileName = "Stamps.txt";
        /// <summary>In place of a tile: the room keeps what it has there.</summary>
        public const int Nothing = 0xFFFF;

        public string Name;
        public int Area, W, H;
        /// <summary>The room it comes from, or -1 in stamps from before this was kept.</summary>
        public int RoomIndex = -1;
        /// <summary>What sort of thing it is, for the ones from the original game. Null for your own.</summary>
        public string Kind;
        /// <summary>The top and the bottom layer, or null for one that isn't in it.</summary>
        public int[][] Tiles = new int[2][];
        /// <summary>What each tile of a layer looks like, to tell which rooms have the same ones.</summary>
        public Dictionary<int, string>[] Looks = { new Dictionary<int, string>(), new Dictionary<int, string>() };
        public byte[] Png; // a small picture for the list
        /// <summary>Whether the Magnet can lift off what it places, and the shape of that: "flat", "block" or nothing.</summary>
        public string Magnet = "";

        public override string ToString()
        {
            Func<int, string> tiles = l => Tiles[l] == null ? "" : string.Join(",", Tiles[l].Select(t => t.ToString("X")));
            Func<int, string> looks = l => string.Join(",", Looks[l].OrderBy(k => k.Key).Select(k => k.Key.ToString("X") + ":" + k.Value));
            return string.Join("|", "stamp", Uri.EscapeDataString(Name), Area.ToString("X2"), W, H, tiles(0), tiles(1), looks(0), looks(1), Convert.ToBase64String(Png), RoomIndex < 0 ? "" : RoomIndex.ToString("X2")) + (Magnet == "" ? "" : "|" + Magnet);
        }

        /// <summary>Null if the line is something else, or damaged.</summary>
        public static Stamp Parse(string line)
        {
            var p = line.Trim().Split('|');
            if (p.Length < 10 || p[0] != "stamp") return null;
            try
            {
                Func<string, int> hex = s => int.Parse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                var stamp = new Stamp { Name = Uri.UnescapeDataString(p[1]), Area = hex(p[2]), W = int.Parse(p[3], CultureInfo.InvariantCulture), H = int.Parse(p[4], CultureInfo.InvariantCulture), Png = Convert.FromBase64String(p[9]) };
                if (p.Length > 10 && p[10] != "") stamp.RoomIndex = hex(p[10]);
                if (p.Length > 11 && StoryFields.PieceShapes.Any(s => s.Key == p[11])) stamp.Magnet = p[11];
                for (int l = 0; l < 2; l++)
                {
                    if (p[5 + l] != "") stamp.Tiles[l] = p[5 + l].Split(',').Select(hex).ToArray();
                    if (stamp.Tiles[l] != null && (stamp.Tiles[l].Length != stamp.W * stamp.H || stamp.Tiles[l].Any(t => t < 0 || t > 0xFFFF))) return null;
                    if (p[7 + l] != "") foreach (var look in p[7 + l].Split(',')) stamp.Looks[l][hex(look.Split(':')[0])] = look.Split(':')[1];
                }
                return stamp.W > 0 && stamp.H > 0 && stamp.Tiles.Any(t => t != null) ? stamp : null;
            }
            catch (Exception) { return null; }
        }

        // ---- making one

        /// <summary>Cuts a piece out of a room, from these layers (1 is the top one, 2 the bottom one). Null if the room has none of them.</summary>
        public static Stamp Cut(Room room, int area, Rectangle box, IEnumerable<int> layers)
        {
            box.Intersect(new Rectangle(0, 0, room.roomSize.X, room.roomSize.Y));
            var stamp = new Stamp { Area = area, RoomIndex = room.Index, W = box.Width, H = box.Height };
            foreach (int l in layers.Where(l => l == 1 ? room.Bg1Exists && !room.TopIsPicture : room.Bg2Exists && !room.GroundIsPicture))
                stamp.Tiles[l - 1] = Enumerable.Range(0, box.Width * box.Height).Select(i => room.GetTileData(l, ((box.Y + i / box.Width) * room.roomSize.X + box.X + i % box.Width) * 2)).ToArray();
            if (box.Width <= 0 || box.Height <= 0 || stamp.Tiles.All(t => t == null)) return null;
            room.LoadPart(area, box.X + box.Width / 2, box.Y + box.Height / 2);
            stamp.Describe(room);
            return stamp;
        }

        /// <summary>Notes what its tiles look like in a room, and draws its small picture.</summary>
        public void Describe(Room room)
        {
            for (int l = 0; l < 2; l++)
                Looks[l] = Tiles[l] == null ? new Dictionary<int, string>() : Tiles[l].Distinct().Where(t => t != Nothing).ToDictionary(t => t, t => SignIn(room, l + 1, t));
            using (var full = Draw(room))
            {
                float k = Math.Min(1, Picture / (float)Math.Max(full.Width, full.Height));
                using (var small = new Bitmap(Math.Max(1, (int)(full.Width * k)), Math.Max(1, (int)(full.Height * k)), PixelFormat.Format32bppArgb))
                using (var data = new MemoryStream())
                {
                    using (var g = Graphics.FromImage(small))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.DrawImage(full, new Rectangle(Point.Empty, small.Size));
                    }
                    small.Save(data, ImageFormat.Png);
                    Png = data.ToArray();
                }
            }
        }

        const int Picture = 128; // pixels, the longer side

        Bitmap Draw(Room room)
        {
            var picture = new Bitmap(W * 16, H * 16, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(picture))
                foreach (int l in new[] { 1, 0 })
                {
                    if (Tiles[l] == null) continue;
                    foreach (var same in Enumerable.Range(0, W * H).Where(i => Tiles[l][i] != Nothing).GroupBy(i => Tiles[l][i]))
                        using (var b = room.TilePicture(l + 1, same.Key))
                            if (b != null) foreach (int i in same) g.DrawImage(b, new Rectangle(i % W * 16, i / W * 16, 16, 16));
                }
            return picture;
        }

        /// <summary>What a tile looks like in a room, without its colors.</summary>
        public static string SignIn(Room room, int layer, int tile)
        {
            using (var b = room.TilePicture(layer, tile))
            {
                if (b == null) return "";
                var look = new int[256];
                var data = b.LockBits(new Rectangle(0, 0, 16, 16), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                for (int y = 0; y < 16; y++) Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), look, y * 16, 16);
                b.UnlockBits(data);
                return AutoTiles.Sign(look);
            }
        }

        // ---- the file

        /// <summary>The file in a project's folder, or without one in the open project.</summary>
        static string FilePath(string folder)
        {
            if (folder == null && Project.Instance != null) folder = Project.Instance.projectPath;
            return folder == null ? null : Path.Combine(folder, FileName);
        }

        /// <summary>The stamps of this project, oldest first.</summary>
        public static List<Stamp> Load(string folder = null) { return Lines(folder).Select(Parse).Where(s => s != null).ToList(); }

        static string[] Lines(string folder)
        {
            string file = FilePath(folder);
            return file == null || !File.Exists(file) ? new string[0] : File.ReadAllLines(file);
        }

        /// <summary>Lines that can't be read are kept as they are, and the old file stays until the new one is complete.</summary>
        public static void Save(IEnumerable<Stamp> stamps, string folder = null)
        {
            var lines = Lines(folder).Where(l => l.Trim() != "" && Parse(l) == null).Concat(stamps.Select(s => s.ToString())).ToArray();
            string file = FilePath(folder), part = file + ".new";
            File.WriteAllLines(part, lines);
            if (File.Exists(file)) File.Replace(part, file, null); else File.Move(part, file);
        }

        /// <summary>The commonest ground tile on the rim of the piece, or -1 without a bottom layer.</summary>
        public int Ground()
        {
            if (Tiles[1] == null) return -1;
            return Tiles[1].Where((t, i) => t != Nothing && (i % W == 0 || i % W == W - 1 || i < W || i >= W * (H - 1))).GroupBy(t => t).OrderByDescending(g => g.Count()).Select(g => g.Key).DefaultIfEmpty(-1).First();
        }
    }

    /// <summary>The Stamps tool: a list of saved pieces beside the map. The picked one follows the mouse, as a copied piece does.</summary>
    public partial class MainWindow
    {
        const int StampPicture = 64;
        ToolStripButton stampButton, saveStampButton, groundButton;
        Panel stampPanel;
        ListBox stampList;
        Label stampHint;
        readonly Dictionary<Stamp, Bitmap> stampPictures = new Dictionary<Stamp, Bitmap>();
        readonly Dictionary<Stamp, int> stampStrangers = new Dictionary<Stamp, int>(); // how many of its tiles this room has not got
        bool fillingStamps, gameStamps; // gameStamps: the list has the ones from the original game
        ToolStrip stampBar;
        ToolStripButton ownStamps, readyStamps;
        ToolStripComboBox stampKind;

        Stamp PickedStamp { get { return stampList.SelectedItem as Stamp; } }

        void SetUpStamps()
        {
            stampButton = new ToolStripButton("Stamps")
            {
                CheckOnClick = true, DisplayStyle = ToolStripItemDisplayStyle.Text,
                ToolTipText = "Places saved pieces, such as a house or a cave mouth, with one click"
            };
            var others = new[] { placeButton, bucketButton, selectButton, climbButton, autoButton };
            stampButton.CheckedChanged += (s, e) =>
            {
                if (stampButton.Checked) foreach (var other in others) other.Checked = false;
                StopPasting();
                ShowStamps(stampButton.Checked);
                statusText.Text = "";
                SyncTools(); // the line above the map tells how to get a first stamp
            };
            foreach (var other in others)
            {
                var button = other;
                button.CheckedChanged += (s, e) => { if (button.Checked) stampButton.Checked = false; };
            }
            toolStrip.Items.Insert(toolStrip.Items.IndexOf(selectButton) + 1, stampButton);
            editToolStripMenuItem.DropDownItems.Add(new ToolStripMenuItem("Save selection as stamp...", null, (s, e) => AskSaveStamp()));

            stampList = new ListBox { Dock = DockStyle.Fill, DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = StampPicture + 12, IntegralHeight = false };
            stampList.DrawItem += DrawStamp;
            stampList.SelectedIndexChanged += (s, e) => { if (!fillingStamps && PickedStamp != null) HoldStamp(PickedStamp); };
            stampList.Resize += (s, e) => stampList.Invalidate();
            stampList.KeyDown += (s, e) => { if (e.KeyCode == Keys.Delete) AskDeleteStamp(); };
            var menu = new ContextMenuStrip();
            menu.Items.Add("Edit...", null, (s, e) => TryPlace(EditStamp));
            var rename = menu.Items.Add("Rename...", null, (s, e) => AskRenameStamp());
            menu.Items.Add("Copy to my stamps", null, (s, e) => CopyStamp());
            var delete = menu.Items.Add("Delete...", null, (s, e) => AskDeleteStamp());
            menu.Items.Add("Magnetable...", null, (s, e) => AskStampMagnet());
            menu.Opening += (s, e) => { e.Cancel = PickedStamp == null; rename.Enabled = delete.Enabled = !gameStamps; };
            stampList.MouseDown += (s, e) =>
            {
                int at = stampList.IndexFromPoint(e.Location);
                if (e.Button == MouseButtons.Right && at >= 0 && at < stampList.Items.Count) stampList.SelectedIndex = at;
            };
            stampList.ContextMenuStrip = menu;
            stampList.DoubleClick += (s, e) => { if (PickedStamp != null) TryPlace(EditStamp); };
            stampHint = new Label { Dock = DockStyle.Top, Height = 44, Padding = new Padding(6, 4, 6, 4), TextAlign = ContentAlignment.MiddleLeft };
            stampPanel = new Panel { Dock = DockStyle.Fill, Visible = false };
            stampPanel.Controls.Add(stampList);
            stampPanel.Controls.Add(stampHint);
            stampBar = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, Dock = DockStyle.Top, Padding = new Padding(4, 3, 4, 3) };
            ownStamps = new ToolStripButton("My stamps") { DisplayStyle = ToolStripItemDisplayStyle.Text, Checked = true, ToolTipText = "The pieces that you saved" };
            readyStamps = new ToolStripButton("From the game") { DisplayStyle = ToolStripItemDisplayStyle.Text, ToolTipText = "Houses, cave mouths, bridges, trees and more, as the original game has them" };
            ownStamps.Click += (s, e) => PickStampList(false);
            readyStamps.Click += (s, e) => PickStampList(true);
            stampKind = new ToolStripComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AutoSize = false, Width = 110, Visible = false, ToolTipText = "Which ones to list" };
            stampKind.Items.Add("All");
            stampKind.Items.AddRange(ReadyStamps.Kinds);
            stampKind.SelectedIndex = 0;
            stampKind.SelectedIndexChanged += (s, e) => { StopPasting(); FillStamps(null); };
            stampBar.Items.AddRange(new ToolStripItem[] { ownStamps, readyStamps, stampKind });
            stampPanel.Controls.Add(stampBar);
        }

        /// <summary>The list of stamps takes the place of the tiles while the tool is on.</summary>
        void ShowStamps(bool on)
        {
            tilePanel.SuspendLayout();
            tileTabControl.Visible = !on;
            if (pickerBar != null) pickerBar.Visible = !on;
            ShowAddedNote();
            stampPanel.Visible = on;
            tilePanel.ResumeLayout(true);
            if (on) FillStamps(null);
        }

        // ---- the list

        /// <summary>Lists your own stamps, or the ones from the original game.</summary>
        void ListStamps(bool game)
        {
            gameStamps = game;
            ownStamps.Checked = !game;
            readyStamps.Checked = stampKind.Visible = game;
        }

        void PickStampList(bool game)
        {
            StopPasting();
            ListStamps(game);
            FillStamps(null);
            if (stampList.Items.Count > 0) stampList.TopIndex = 0;
            statusText.Text = "Pick a stamp in the list, then click the map.";
        }

        /// <summary>Reads the list again. The ones that fit this room come first.</summary>
        void FillStamps(string pick)
        {
            var all = new List<Stamp>();
            if (gameStamps && ROM.Instance != null)
            {
                var was = Cursor;
                Cursor = Cursors.WaitCursor; // the first time, it reads the rooms that they are in
                try { all = ReadyStamps.All().Where(s => stampKind.SelectedIndex <= 0 || s.Kind == (string)stampKind.SelectedItem).ToList(); }
                finally { Cursor = was; }
            }
            else if (!gameStamps) TryStamps(() => all = Stamp.Load());
            signs.Clear();
            stampStrangers.Clear();
            foreach (var s in all) stampStrangers[s] = Strangers(s);
            foreach (var b in stampPictures.Values) if (b != null) b.Dispose();
            stampPictures.Clear();
            fillingStamps = true;
            stampList.BeginUpdate();
            stampList.Items.Clear();
            foreach (var s in all.OrderBy(s => stampStrangers[s] > 0 ? 1 : 0).ThenBy(s => gameStamps ? "" : s.Name, StringComparer.CurrentCultureIgnoreCase)) stampList.Items.Add(s);
            stampList.EndUpdate();
            fillingStamps = false;
            stampHint.Text = gameStamps ? "Pick a stamp, then click the map. The ones that look right in this room come first."
                : all.Count == 0 ? "No stamps yet. Use Select, then \"Save as stamp\"." : "Pick a stamp, then click the map. Right-click one to edit, rename or delete it.";
            var again = pick == null ? null : all.FirstOrDefault(s => s.Name == pick);
            if (again != null) stampList.SelectedItem = again;
        }

        void DrawStamp(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= stampList.Items.Count) return;
            var stamp = (Stamp)stampList.Items[e.Index];
            bool on = (e.State & DrawItemState.Selected) != 0;
            int strange = stampStrangers[stamp];
            var r = e.Bounds;
            using (var b = new SolidBrush(on ? Theme.On : Theme.Field)) e.Graphics.FillRectangle(b, r);
            var box = new Rectangle(r.X + 6, r.Y + 6, StampPicture, StampPicture);
            var picture = PictureOf(stamp);
            if (picture != null)
            {
                float k = Math.Min(1, Math.Min(box.Width / (float)picture.Width, box.Height / (float)picture.Height));
                int w = Math.Max(1, (int)(picture.Width * k)), h = Math.Max(1, (int)(picture.Height * k));
                e.Graphics.DrawImage(picture, new Rectangle(box.X + (box.Width - w) / 2, box.Y + (box.Height - h) / 2, w, h));
            }
            var ink = on ? Theme.OnInk : strange > 0 ? Theme.Dim : Theme.Ink;
            int left = box.Right + 8, wide = Math.Max(0, r.Right - left - 4);
            const TextFormatFlags Line = TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
            TextRenderer.DrawText(e.Graphics, stamp.Name, Theme.Bold, new Rectangle(left, r.Y + 10, wide, 18), ink, Line);
            TextRenderer.DrawText(e.Graphics, stamp.W + " by " + stamp.H + " tiles" + (stamp.Magnet == "" ? "" : ", magnetable"), Theme.Plain, new Rectangle(left, r.Y + 29, wide, 18), ink, Line);
            if (strange > 0) TextRenderer.DrawText(e.Graphics, strange + " of " + stamp.Looks.Sum(l => l.Count) + " tiles differ here", Theme.Plain, new Rectangle(left, r.Y + 48, wide, 18), ink, Line);
        }

        Bitmap PictureOf(Stamp stamp)
        {
            Bitmap b;
            if (stampPictures.TryGetValue(stamp, out b)) return b;
            try
            {
                using (var data = new MemoryStream(stamp.Png))
                using (var read = new Bitmap(data)) b = new Bitmap(read);
            }
            catch (ArgumentException) { } // a damaged picture; the stamp itself still works
            return stampPictures[stamp] = b;
        }

        // ---- which rooms have its tiles

        readonly Dictionary<int, string> signs = new Dictionary<int, string>(); // of the open room

        /// <summary>What a tile looks like in the open room, without its colors.</summary>
        string SignOf(int layer, int tile)
        {
            string sign;
            int key = layer << 16 | tile;
            if (signs.TryGetValue(key, out sign)) return sign;
            return signs[key] = Stamp.SignIn(currentRoom, layer, tile);
        }

        /// <summary>How many of its different tiles look like something else in the open room.</summary>
        int Strangers(Stamp stamp)
        {
            if (currentRoom == null || DependsOnPlace(stamp)) return 0;
            int count = 0;
            for (int layer = 1; layer <= 2; layer++)
                if (HasLayer(layer)) count += stamp.Looks[layer - 1].Count(l => SignOf(layer, l.Key) != l.Value);
                else if (stamp.Tiles[layer - 1] != null && !(layer == 1 && stamp.Tiles[0].All(t => t == 0))) count += stamp.Looks[layer - 1].Count;
            return count;
        }

        /// <summary>In a town the game loads other pictures from one part of the map to the next, so where a stamp stands decides how it looks.</summary>
        bool DependsOnPlace(Stamp stamp)
        {
            return Room.SwapsTiles(currentArea, currentRoom.Index) && (stamp.Area == currentArea || (stamp.Area == 2 || stamp.Area == 0x15) && (currentArea == 2 || currentArea == 0x15));
        }

        // ---- placing

        void HoldStamp(Stamp stamp)
        {
            if (currentRoom == null) { statusText.Text = "Open a room first: double-click one in the list."; return; }
            ShowOwn();
            held = new Piece { W = stamp.W, H = stamp.H, Area = stamp.Area, Tiles = new[] { stamp.Tiles[0], stamp.Tiles[1] }, Ground = groundButton.Checked ? stamp.Ground() : -1 };
            pastePicture = null;
            pasting = true;
            int strange = stampStrangers[stamp], all = stamp.Looks.Sum(l => l.Count);
            statusText.Text = strange > 0 ? strange + " of the " + all + " tiles in \"" + stamp.Name + "\" look different in this room. The preview shows how it comes out."
                : DependsOnPlace(stamp) ? "This map loads other pictures in each part of it, so \"" + stamp.Name + "\" does not look right everywhere. Move it around: the preview shows how it comes out."
                : stamp.Magnet != "" ? "Click the map to place \"" + stamp.Name + "\". Each one is a piece that the Magnet lifts. Right-click or Esc puts it down."
                : "Click the map to place \"" + stamp.Name + "\", as often as you like. Right-click or Esc puts it down.";
            mapGridBox.Invalidate();
        }

        /// <summary>A new room is open, so other stamps may fit. The one in hand stays.</summary>
        void StampsForRoom()
        {
            if (!stampButton.Checked) return;
            var picked = pasting && PickedStamp != null ? PickedStamp.Name : null;
            StopPasting();
            FillStamps(picked);
        }

        // ---- saving, renaming and deleting

        void AskSaveStamp()
        {
            if (!NeedSelection()) return;
            var name = AskName("Save as stamp", FreeName("Stamp " + (Stamp.Load().Count + 1), null));
            if (name != null) SaveStamp(name);
        }

        void SaveStamp(string name)
        {
            var stamp = Stamp.Cut(SeenRoom, currentArea, selection, ShownLayers());
            if (stamp == null) { statusText.Text = "There are no tiles to save here: this room has none on the layer that shows."; return; }
            stamp.Name = FreeName(name, null);
            if (!TryStamps(() => Stamp.Save(Stamp.Load().Concat(new[] { stamp })))) return;
            bool part = new[] { 1, 2 }.Any(l => HasLayer(l) && stamp.Tiles[l - 1] == null);
            ListStamps(false);
            if (ShowsOriginal) { statusText.Text = "Saved \"" + stamp.Name + "\" from the original" + (part ? ", with only the layer that shows" : "") + ". It is in the list of the Stamps tool."; return; }
            stampButton.Checked = true;
            FillStamps(stamp.Name);
            statusText.Text = "Saved \"" + stamp.Name + "\"" + (part ? ", with only the layer that shows" : "") + ". Click the map to place it, or open another room first. Right-click or Esc puts it down.";
        }

        void AskRenameStamp()
        {
            var stamp = PickedStamp;
            if (stamp == null) { statusText.Text = "Pick a stamp in the list first."; return; }
            if (gameStamps) { statusText.Text = "This one belongs to the game's list. Right-click it and pick \"Copy to my stamps\" to have your own."; return; }
            var name = AskName("Rename stamp", stamp.Name);
            if (name != null) RenameStamp(stamp, name);
        }

        void RenameStamp(Stamp stamp, string name)
        {
            name = FreeName(name, stamp.Name);
            var all = Stamp.Load();
            foreach (var s in all.Where(s => s.Name == stamp.Name)) s.Name = name;
            if (!TryStamps(() => Stamp.Save(all))) return;
            FillStamps(name);
        }

        void CopyStamp()
        {
            var stamp = PickedStamp;
            if (stamp == null) return;
            var copy = Stamp.Parse(stamp.ToString());
            copy.Name = FreeName(stamp.Name, null);
            if (!TryStamps(() => Stamp.Save(Stamp.Load().Concat(new[] { copy })))) return;
            StopPasting();
            ListStamps(false);
            FillStamps(copy.Name);
        }

        void AskDeleteStamp()
        {
            var stamp = PickedStamp;
            if (stamp == null) { statusText.Text = "Pick a stamp in the list first."; return; }
            if (gameStamps) { statusText.Text = "The stamps from the game always stay in the list."; return; }
            if (MessageBox.Show(this, "Delete the stamp \"" + stamp.Name + "\"? This can't be undone. What you placed with it stays.", "Stamps", MessageBoxButtons.OKCancel) == DialogResult.OK) DeleteStamp(stamp);
        }

        void DeleteStamp(Stamp stamp)
        {
            if (!TryStamps(() => Stamp.Save(Stamp.Load().Where(s => s.Name != stamp.Name)))) return;
            StopPasting();
            FillStamps(null);
            statusText.Text = "Deleted \"" + stamp.Name + "\". What you placed with it stays.";
        }

        bool TryStamps(Action act)
        {
            try { act(); return true; }
            catch (IOException e) { statusText.Text = "The stamps could not be read or saved: " + e.Message; }
            catch (UnauthorizedAccessException e) { statusText.Text = "The stamps could not be read or saved: " + e.Message; }
            return false;
        }

        /// <summary>Two stamps never have the same name, so that each can be told apart.</summary>
        static string FreeName(string name, string own, string folder = null)
        {
            var taken = new HashSet<string>(Stamp.Load(folder).Select(s => s.Name).Where(n => n != own));
            string free = name;
            for (int n = 2; taken.Contains(free); n++) free = name + " " + n;
            return free;
        }

        /// <summary>Asks for a name. Null if it was cancelled.</summary>
        internal string AskName(string title, string name)
        {
            using (var ask = new Form { Text = title, FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(320, 104), MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false, Font = Theme.Plain })
            {
                var box = new TextBox { Text = name, Bounds = new Rectangle(12, 32, 296, 24), MaxLength = 60 };
                var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Bounds = new Rectangle(132, 66, 84, 28) };
                var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Bounds = new Rectangle(224, 66, 84, 28) };
                box.TextChanged += (s, e) => ok.Enabled = box.Text.Trim() != "";
                ask.Controls.AddRange(new Control[] { new Label { Text = "Name:", Bounds = new Rectangle(12, 10, 200, 20) }, box, ok, cancel });
                ask.AcceptButton = ok;
                ask.CancelButton = cancel;
                box.SelectAll();
                return ask.ShowDialog(this) == DialogResult.OK ? box.Text.Trim() : null;
            }
        }
    }
}
