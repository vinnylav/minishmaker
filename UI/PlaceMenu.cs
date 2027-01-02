using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using MinishMaker.Core;
using MinishMaker.Core.ChangeTypes;

namespace MinishMaker.UI
{
    /// <summary>Placing things straight on the drawing map: Ctrl + right-click a tile, or switch on "Place things".</summary>
    public partial class MainWindow
    {
        ToolStripButton placeButton;
        bool placeClick; // the button that opened the menu is still down, so don't draw with it

        const int MaxChests = 8; // the game keeps track of eight in a room

        static readonly KeyValuePair<string, ItemType[]>[] ChestItems =
        {
            Group("Rupees", ItemType.Rupee1, ItemType.Rupee5, ItemType.Rupee20, ItemType.Rupee50, ItemType.Rupee100, ItemType.Rupee200),
            Group("Hearts", ItemType.PieceOfHeart, ItemType.HeartContainer),
            Group("Supplies", ItemType.Bombs10, ItemType.Bombs30, ItemType.Arrows10, ItemType.Arrows30, ItemType.Shells30),
            Group("Upgrades", ItemType.Wallet, ItemType.BombBag, ItemType.LargeQuiver, ItemType.OrbRed),
            Group("Gear", ItemType.Bow, ItemType.Boomerang, ItemType.GustJar, ItemType.PacciCane, ItemType.FireRod, ItemType.RimeLily, ItemType.OrbBlue, ItemType.MoleMitts, ItemType.RocsCape,
                ItemType.PegasusBoots, ItemType.GripRing, ItemType.PowerBracelets, ItemType.Flippers, ItemType.SmithSword, ItemType.RedSword, ItemType.BlueSword, ItemType.FourSword, ItemType.Shield,
                ItemType.RemoteBombs, ItemType.LanternOff, ItemType.Ocarina, ItemType.BottleEmpty),
            Group("Keys, maps and compasses", ItemType.SmallKey, ItemType.BigKey, ItemType.DungeonMap, ItemType.Compass),
            Group("Sword skills", ItemType.SpinAttack, ItemType.RollAttack, ItemType.DashAttack, ItemType.RockBreaker, ItemType.SwordBeam, ItemType.PerilBeam, ItemType.GreatSpin,
                ItemType.DownThrust, ItemType.FastSpin, ItemType.FastSplit, ItemType.LongSpin),
        };

        static KeyValuePair<string, ItemType[]> Group(string name, params ItemType[] items) { return new KeyValuePair<string, ItemType[]>(name, items); }

        /// <summary>"PieceOfHeart" becomes "Piece of heart".</summary>
        internal static string Words(ItemType item)
        {
            if (item == ItemType.FireRod) return "Stop"; // what our game makes of it
            if (item == ItemType.RimeLily) return "Chill"; // and of this
            if (item == ItemType.OrbBlue) return "Magnet";
            if (item == ItemType.RocsCape) return "Windcap";
            if (item == ItemType.PacciCane) return "Wand";
            if (item == ItemType.WindElement) return "Ice element";
            if (item == ItemType.EarthElement) return "Dark element";
            if (item == ItemType.WaterElement) return "Light element";
            if (item == ItemType.OrbRed) return "Breath Seed (stamina)";
            string name = item.ToString(), text = "";
            for (int i = 0; i < name.Length; i++)
            {
                bool split = i > 0 && (char.IsUpper(name[i]) || (char.IsDigit(name[i]) && !char.IsDigit(name[i - 1])));
                text += (split ? " " : "") + (i == 0 ? name[i] : char.ToLower(name[i]));
            }
            return text;
        }

        void SetUpPlacing()
        {
            placeButton = new ToolStripButton("Place things")
            {
                CheckOnClick = true, DisplayStyle = ToolStripItemDisplayStyle.Text,
                ToolTipText = "Puts characters, enemies, chests, doors and more on the map. Click a mark to see its properties, or drag it to move it.\nCtrl + right-click opens the same list with any tool."
            };
            placeButton.CheckedChanged += (s, e) =>
            {
                statusText.Text = "";
                if (placeButton.Checked && currentRoom != null) Board();
                mapGridBox.Invalidate();
            };
            toolStrip.Items.Add(placeButton);
            SetUpOriginals();
            SetUpCollision();
            SetUpSketch();
            SetUpMoving();
            mapGridBox.Paint += (s, e) =>
            {
                try { DrawSketch(e.Graphics); if (sketchButton.Checked) MarksOverSketch(e); DrawPlaced(e.Graphics); }
                catch (Exception ex) { CrashReport.Write(ex); }
            };
            KeyPreview = true;
            KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape && CancelPick()) return; if (e.KeyCode == Keys.Escape && grab != null) { statusText.Text = grab.Name + " stays where it was."; LetGo(); } if (e.KeyCode == Keys.Escape && Linking) { worldWindow.CancelLink(); statusText.Text = "Nothing was linked."; mapGridBox.Invalidate(); } };
            FormClosing += (s, e) =>
            {
                if (worldWindow == null) return;
                worldWindow.Close(); // it asks to save first
                if (worldWindow != null) e.Cancel = true;
            };
        }

        bool Linking { get { return worldWindow != null && worldWindow.Linking; } }

        /// <summary>The World board, without bringing it to the front.</summary>
        WorldWindow Board()
        {
            if (worldWindow == null)
            {
                MakeWorld();
                if (ownWorldItem.Checked) Activate();
            }
            return worldWindow;
        }

        void TryPlace(Action act)
        {
            try { act(); }
            catch (Exception ex) { CrashReport.Write(ex); MessageBox.Show(this, ex.Message, "Place things", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            mapGridBox.Invalidate();
        }

        /// <summary>True if this click places something, so that it must not draw or pick a tile.</summary>
        bool PlaceClick(MouseEventArgs e)
        {
            placeClick = false;
            int index = mapGridBox.HoverIndex;
            if (index < 0 || index >= currentRoom.roomSize.X * currentRoom.roomSize.Y) return false;
            var tile = new Point(index % currentRoom.roomSize.X, index / currentRoom.roomSize.X);
            if (placePick != null)
            {
                if (e.Button == MouseButtons.Left) TryPlace(() => placePick(currentArea, currentRoom.Index, tile));
                else CancelPick();
                return placeClick = true;
            }
            if (Linking)
            {
                if (e.Button == MouseButtons.Left) TryPlace(() => statusText.Text = worldWindow.FinishLink(currentArea, currentRoom.Index, tile));
                else { worldWindow.CancelLink(); statusText.Text = "Nothing was linked."; }
                mapGridBox.Invalidate();
                return placeClick = true;
            }
            bool ctrl = e.Button == MouseButtons.Right && (ModifierKeys & Keys.Control) != 0;
            if (!ctrl && !placeButton.Checked)
            {
                // A right-click on a mark is about that mark. Anywhere else it picks up the tile.
                var marks = e.Button != MouseButtons.Right || pasting ? null : MarkMenu(tile);
                if (marks == null) return false;
                mapGridBox.SelectedIndex = index;
                marks.Show(mapGridBox, e.Location);
                return placeClick = true;
            }
            placeClick = true;
            mapGridBox.SelectedIndex = index;
            if (!ctrl && e.Button == MouseButtons.Left && StartGrab(tile)) return true;
            if (!ctrl && e.Button == MouseButtons.Left && armed != null) { TryPlace(() => armed(tile)); return true; }
            TryPlace(() => PlaceMenu(tile).Show(mapGridBox, e.Location));
            return true;
        }

        public ContextMenuStrip PlaceMenu(Point t)
        {
            var menu = new ContextMenuStrip();
            int area = currentArea, room = currentRoom.Index;
            var board = Board();
            Func<ToolStripItemCollection, string, Action, ToolStripItem> add = (to, text, act) => to.Add(text, null, (s, e) => TryPlace(act));
            menu.Items.Add(new ToolStripMenuItem("Column " + (t.X + 1) + ", row " + (t.Y + 1)) { Enabled = false });
            add(menu.Items, "Play from here", () => Play(area << 8 | room, t));
            menu.Items.Add(new ToolStripSeparator());

            var marks = MarksAt(t);
            foreach (var m in marks)
            {
                var sub = new ToolStripMenuItem((m.Key.StartsWith("original") ? "Original game: " : "") + m.Name);
                AddMark(sub.DropDownItems, m, t);
                menu.Items.Add(sub);
            }
            if (marks.Count > 0) menu.Items.Add(new ToolStripSeparator());

            int chest = ChestAt(t);
            Action<string, Action<ItemType>> items = (text, pick) =>
            {
                var top = new ToolStripMenuItem(text);
                foreach (var g in ChestItems)
                {
                    var sub = new ToolStripMenuItem(g.Key);
                    foreach (var i in g.Value) { var chosen = i; add(sub.DropDownItems, Words(i), () => pick(chosen)); }
                    top.DropDownItems.Add(sub);
                }
                menu.Items.Add(top);
            };
            if (chest >= 0)
            {
                items("Change the chest (" + Words((ItemType)currentRoom.GetChestData()[chest].itemId) + ")", i => PutChest(t, i));
                add(menu.Items, "Remove the chest", () => RemoveChest(t));
            }
            else items("Put a chest here", i => PutChest(t, i));

            var thing = board.ThingAt(area, room, t);
            var people = new ToolStripMenuItem(thing != null && thing.Name == "person" ? "Change the character" : "Put a character here");
            foreach (var g in People.All.GroupBy(p => p.Group))
            {
                var sub = new ToolStripMenuItem(g.Key);
                foreach (var p in g)
                {
                    var look = p;
                    add(sub.DropDownItems, p.Name, () => PutStory(t, "person", s => s["look"] = look.Id));
                }
                people.DropDownItems.Add(sub);
            }
            menu.Items.Add(people);
            foreach (var g in Thing.Story.Where(q => q.Group != "").GroupBy(q => q.Group))
            {
                if (g.Count() == 1) // no need for a second menu
                {
                    var only = g.First().Id;
                    add(menu.Items, "Put " + g.Key + " here", () => PutStory(t, only, null));
                    continue;
                }
                var top = new ToolStripMenuItem("Put " + g.Key + " here");
                foreach (var q in g)
                    foreach (var w in Thing.Ways(q)) { var id = q.Id; var way = w; add(top.DropDownItems, way.Key, () => PutStory(t, id, way.Value)); }
                menu.Items.Add(top);
            }
            var pieces = new ToolStripMenuItem("Put a minigame piece here");
            foreach (var q in Thing.Pieces) { var piece = q; add(pieces.DropDownItems, q.Value, () => PutStory(t, "game-piece", s => s["piece"] = piece.Key)); }
            menu.Items.Add(pieces);
            add(menu.Items, "Start a cutscene here", () => NewScene(t));
            foreach (bool enemy in new[] { true, false })
            {
                bool swap = thing != null;
                var top = new ToolStripMenuItem((swap ? "Change it to " : "Put ") + (enemy ? "an enemy" : "an object") + (swap ? "" : " here"));
                foreach (var g in Thing.All.Where(q => q.Enemy == enemy).GroupBy(q => q.Group))
                {
                    var sub = new ToolStripMenuItem(g.Key);
                    foreach (var q in g)
                    {
                        var chosen = q;
                        add(sub.DropDownItems, q.Name, () => { board.PutThing(area, room, t, chosen); statusText.Text = chosen.Name + " placed."; });
                    }
                    top.DropDownItems.Add(sub);
                }
                menu.Items.Add(top);
            }
            if (thing != null) add(menu.Items, "Remove " + (thing.Set["id"] != "" ? thing.Set["id"] : "the " + Thing.NameOf(thing).ToLower()), () => board.RemoveThing(thing));

            foreach (var link in board.LinksAt(area, room, t))
            {
                var l = link;
                menu.Items.Add(new ToolStripSeparator());
                add(menu.Items, "Go to the other end of " + l.Name, () => { var end = board.OtherEnd(l); ChangeRoom(end.Area, end.Room); ShowTile(end.X, end.Y); });
                add(menu.Items, l.Door.TwoWay ? "Make it one-way" : "Make it work both ways", () => board.FlipLink(l));
                add(menu.Items, "Remove " + l.Name, () => board.RemoveLink(l));
            }
            menu.Items.Add(new ToolStripSeparator());
            add(menu.Items, "Start the game here", () => { board.StartAt(area, room, t); statusText.Text = "The game starts here now."; });
            if (board.HasCap(area, room, t)) add(menu.Items, "Take the hat away (Link starts with it)", board.TakeCap);
            else add(menu.Items, "Put the hat here", () => { board.CapAt(area, room, t); statusText.Text = "The hat is here. Link starts without it."; });
            add(menu.Items, "Add a beam ring here", () => BeginLink(t, true));
            add(menu.Items, "Add an entrance or teleport here", () => BeginLink(t, false));

            var looks = BombWalls.Looks(currentRoom);
            if (looks.Count > 0 && t.X > 0 && t.Y > 0 && t.X < currentRoom.roomSize.X - 1)
            {
                var wall = new ToolStripMenuItem("Put a bombable wall here (3 by 2 tiles)");
                foreach (var c in looks)
                {
                    int centre = c;
                    var look = add(wall.DropDownItems, "Look " + (wall.DropDownItems.Count + 1), () => PutWall(t, centre));
                    look.Image = WallPicture(centre);
                    look.ImageScaling = ToolStripItemImageScaling.None;
                }
                menu.Items.Add(wall);
            }
            return menu;
        }

        void PutStory(Point t, string name, Action<WorldLayout.Settings> fill)
        {
            if (name == "big-chest") RemoveChest(t); // there is one or the other
            Board().PutStory(currentArea, currentRoom.Index, t, name, fill);
            ShowThing(t);
            statusText.Text = Thing.NameOf(name) + " placed. Set it up in the panel beside the map.";
        }

        void BeginLink(Point t, bool ring)
        {
            worldWindow.BeginLink(currentArea, currentRoom.Index, t, ring);
            statusText.Text = "Now click where it leads: here, in another room you open from the list, or on the World board. Esc cancels.";
        }

        void ShowTile(int x, int y)
        {
            mapGridBox.SelectedIndex = y * currentRoom.roomSize.X + x;
            var panel = mapGridBox.Parent as ScrollableControl;
            float z = mapGridBox.Zoom;
            if (panel != null)
                panel.AutoScrollPosition = new Point(Math.Max(0, (int)((rimLeft + x) * 16 * z) - panel.ClientSize.Width / 2), Math.Max(0, (int)((rimTop + y) * 16 * z) - panel.ClientSize.Height / 2));
        }

        // ---- chests

        static bool IsChest(ChestData c) { return c.type == 2 || c.type == 3; }

        int ChestAt(Point t) { return currentRoom.GetChestData().FindIndex(c => IsChest(c) && c.chestLocation == (t.Y << 6 | t.X)); }

        public void PutChest(Point t, ItemType item)
        {
            var list = currentRoom.GetChestData();
            int at = ChestAt(t);
            if (at < 0 && list.Count(IsChest) >= MaxChests)
                throw new InvalidOperationException("A room can have " + MaxChests + " chests at most.");
            // Number 0 means that our build gives the chest a number of its own.
            var chest = new ChestData(2, at < 0 ? (byte)0 : list[at].chestId, (byte)item, 0, (ushort)(t.Y << 6 | t.X), at < 0 ? (ushort)0 : list[at].unknown);
            if (at < 0) currentRoom.AddChestData(chest);
            else list[at] = chest;
            var big = Board().ThingAt(currentArea, currentRoom.Index, t);
            if (big != null && big.Name == "big-chest") worldWindow.RemoveThing(big); // there is one or the other
            ChestsChanged();
            statusText.Text = "Chest with: " + Words(item);
        }

        public void RemoveChest(Point t)
        {
            int at = ChestAt(t);
            if (at < 0) return;
            currentRoom.RemoveChestData(currentRoom.GetChestData()[at]);
            MoveSignal(t, null);
            ChestsChanged();
        }

        void ChestsChanged()
        {
            MatchChests();
            Project.Instance.AddPendingChange(new ChestDataChange(currentArea, currentRoom.Index));
            if (chestEditor != null) chestEditor.SetData(currentRoom.GetChestData());
            if (worldWindow != null) worldWindow.PlaceRoom(currentArea, currentRoom.Index);
        }

        // ---- bombable walls

        static IEnumerable<Point> WallTiles() { for (int y = -1; y <= 0; y++) for (int x = -1; x <= 1; x++) yield return new Point(x, y); }

        Bitmap WallPicture(int centre)
        {
            var b = new Bitmap(48, 32);
            int columns = tileMaps[1].Width / 16;
            using (var g = Graphics.FromImage(b))
                foreach (var p in WallTiles())
                {
                    int tile = centre + p.Y * 16 + p.X;
                    g.DrawImage(tileMaps[1], new Rectangle((p.X + 1) * 16, (p.Y + 1) * 16, 16, 16),
                        new Rectangle(tile % columns * 16, tile / columns * 16, 16, 16), GraphicsUnit.Pixel);
                }
            return b;
        }

        void WallDrawn(int layer)
        {
            Project.Instance.AddPendingChange(currentRoom.DrawingChange(layer));
            mapLayers = currentRoom.DrawRoom(currentArea, true, true);
            UpdateViewLayer(viewLayer);
            EndStroke();
        }

        public void PutWall(Point t, int centre)
        {
            EndStroke();
            BeginStroke();
            foreach (var p in WallTiles())
                currentRoom.SetTileData(2, ((t.Y + p.Y) * currentRoom.roomSize.X + t.X + p.X) * 2, centre + p.Y * 16 + p.X);
            WallDrawn(2);
            statusText.Text = "Link can bomb this wall open from below. To hide a cave in it, add an entrance on this tile.";
        }

        // ---- marks on the drawing map

        void DrawPlaced(Graphics g)
        {
            if (currentRoom == null) return;
            if (ShowsOriginal) { DrawOriginalMarks(g); return; }
            DrawCollision(g);
            foreach (var o in Originals()) o.Draw(g, PlaceOf(o), 7, o.IsIn(World, HereId));
            foreach (var w in BombWalls.In(currentRoom)) BombWalls.Draw(g, new PointF(w.X * 16 + 8, w.Y * 16 - 8), 5);
            bool own = ownThingsItem.Checked || placeButton.Checked; // whoever places things has to see them
            if (own) foreach (var c in currentRoom.GetChestData().Where(IsChest))
                Mark(g, (c.chestLocation & 63) * 16, (c.chestLocation >> 6) * 16, Color.SaddleBrown, "C");
            if (worldWindow == null) return;
            int area = currentArea, room = currentRoom.Index;
            DrawDetails(g);
            DrawCameraLines(g);
            if (own) foreach (var m in worldWindow.MarksIn(area, room, currentRoom.Phase)) Mark(g, m.X * 16, m.Y * 16, m.Color, m.Text);
            DrawGrab(g);
        }

        static void Mark(Graphics g, int x, int y, Color color, string text)
        {
            using (var fill = new SolidBrush(color)) g.FillRectangle(fill, x + 1, y + 1, 14, 14);
            g.DrawRectangle(Pens.Black, x + 1, y + 1, 13, 13);
            using (var font = new Font(FontFamily.GenericSansSerif, text.Length > 1 ? 7 : 9, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var format = new StringFormat { FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip, Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString(text, font, color.GetBrightness() >= .5 ? Brushes.Black : Brushes.White, new RectangleF(x - 4, y, 24, 16), format);
        }
    }

    /// <summary>Walls that a bomb opens. The game knows them by the type of their middle tile.</summary>
    static class BombWalls
    {
        static readonly HashSet<int> Kinds = new HashSet<int> { 175, 255, 191, 261, 236, 277, 204, 264, 223, 272 };
        static readonly HashSet<int> FacingDown = new HashSet<int> { 175, 255, 191, 261 };

        static int KindOf(Room room, int layer, int tile)
        {
            byte[] type = null;
            room.GetMetaTileData(ref type, tile, layer);
            return type == null ? -1 : type[0] | type[1] << 8;
        }

        public class Wall { public int X, Y, Layer; public Point Front; }

        /// <summary>The way to the front of a wall, by the type of its middle tile.</summary>
        static Point FrontOf(int kind)
        {
            return FacingDown.Contains(kind) ? new Point(0, 1) : kind == 204 || kind == 264 ? new Point(0, -1) : new Point(kind == 223 || kind == 272 ? 1 : -1, 0);
        }

        /// <summary>The middle tile of each wall in a room.</summary>
        public static List<Point> In(Room room) { return Walls(room).Select(w => new Point(w.X, w.Y)).ToList(); }

        /// <summary>The wall whose cross is on this tile, or null. The cross covers the middle tile and the one above it.</summary>
        public static Wall At(Room room, Point t) { return Walls(room).LastOrDefault(w => w.X == t.X && (w.Y == t.Y || w.Y == t.Y + 1)); }

        public static List<Wall> Walls(Room room)
        {
            var found = new List<Wall>();
            var known = new Dictionary<int, bool>();
            int w = room.roomSize.X, h = room.roomSize.Y;
            for (int layer = 1; layer <= 2; layer++)
            {
                if (!(layer == 1 ? room.Bg1Exists : room.Bg2Exists)) continue;
                known.Clear();
                for (int y = 1; y < h - 1; y++)
                    for (int x = 1; x < w - 1; x++)
                    {
                        int tile = room.GetTileData(layer, (y * w + x) * 2);
                        bool wall;
                        if (!known.TryGetValue(tile, out wall)) known[tile] = wall = Kinds.Contains(KindOf(room, layer, tile));
                        if (wall) found.Add(new Wall { X = x, Y = y, Layer = layer, Front = FrontOf(KindOf(room, layer, tile)) });
                    }
            }
            return found;
        }

        /// <summary>The middle tiles that this area has for walls that Link bombs from below.</summary>
        public static List<int> Looks(Room room)
        {
            return !room.Bg2Exists ? new List<int>() : Enumerable.Range(17, 0x7E0).Where(t => FacingDown.Contains(KindOf(room, 2, t))).ToList();
        }

        /// <summary>A red cross with a dark rim.</summary>
        public static void Draw(Graphics g, PointF p, float d)
        {
            using (var rim = new Pen(Color.Black, 5))
            using (var red = new Pen(Color.FromArgb(255, 72, 72), 3))
                foreach (var pen in new[] { rim, red })
                {
                    g.DrawLine(pen, p.X - d, p.Y - d, p.X + d, p.Y + d);
                    g.DrawLine(pen, p.X - d, p.Y + d, p.X + d, p.Y - d);
                }
        }
    }

    /// <summary>What the drawing map needs from the World board.</summary>
    public partial class WorldWindow
    {
        public class LinkEnd { public Core.WorldLayout.Door Door; public bool Far; public string Name; }
        public struct Spot { public int Area, Room, X, Y; }
        public struct PlacedMark { public int X, Y; public Color Color; public string Text; }

        internal static string IdOf(int area, int room) { return new Core.WorldLayout.PlacedRoom { Area = area, Room = room }.Id; }

        /// <summary>The room on the board. It is added if it isn't there yet.</summary>
        public Core.WorldLayout.PlacedRoom PlaceRoom(int area, int room)
        {
            var waiting = pending;
            if (world.Find(IdOf(area, room)) == null) AddRoom(area, room);
            pending = waiting;
            return world.Find(IdOf(area, room));
        }

        static Point OnBoard(Core.WorldLayout.PlacedRoom r, Point t) { return new Point(r.X + t.X, r.Y + t.Y); }

        public bool Linking { get { return pending != null; } }
        public void CancelLink() { CancelDoor(); }
        public void BeginLink(int area, int room, Point t, bool ring) { var r = PlaceRoom(area, room); BeginDoor(r, OnBoard(r, t), ring); }
        public string FinishLink(int area, int room, Point t) { var r = PlaceRoom(area, room); FinishDoor(r, OnBoard(r, t)); return hint.Text; }

        public void StartAt(int area, int room, Point t)
        {
            var r = PlaceRoom(area, room);
            Remember();
            world.StartId = r.Id;
            world.StartX = t.X;
            world.StartY = t.Y;
            Changed();
        }

        public void CapAt(int area, int room, Point t) { var r = PlaceRoom(area, room); PutCap(r, OnBoard(r, t)); }
        public bool HasCap(int area, int room, Point t) { return world.CapId == IdOf(area, room) && world.CapX == t.X && world.CapY == t.Y; }
        public void TakeCap() { Remember(); world.CapId = ""; Changed(); }

        public List<LinkEnd> LinksAt(int area, int room, Point t)
        {
            var id = IdOf(area, room);
            var found = new List<LinkEnd>();
            foreach (var d in world.Doors)
            {
                var name = (d.Ring ? "beam ring " : "entrance ") + (world.Doors.IndexOf(d) + 1);
                if (d.From == id && d.FromX == t.X && d.FromY == t.Y) found.Add(new LinkEnd { Door = d, Name = name });
                if (d.To == id && d.ToX == t.X && d.ToY == t.Y) found.Add(new LinkEnd { Door = d, Far = true, Name = name });
            }
            return found;
        }

        public Spot OtherEnd(LinkEnd l)
        {
            var r = world.Find(l.Far ? l.Door.From : l.Door.To);
            return new Spot { Area = r.Area, Room = r.Room, X = l.Far ? l.Door.FromX : l.Door.ToX, Y = l.Far ? l.Door.FromY : l.Door.ToY };
        }

        public void FlipLink(LinkEnd l) { Remember(); l.Door.TwoWay = !l.Door.TwoWay; Changed(); }
        public void RemoveLink(LinkEnd l) { Remember(); world.Doors.Remove(l.Door); Changed(); }

        /// <summary>What is marked in a room. Anything that is not there in this phase is faint.</summary>
        public List<PlacedMark> MarksIn(int area, int room, int phase = 0)
        {
            var id = IdOf(area, room);
            var marks = new List<PlacedMark>();
            Action<int, int, Color, string> add = (x, y, color, text) => marks.Add(new PlacedMark { X = x, Y = y, Color = color, Text = text });
            Func<Color, string, Color> faint = (color, only) => phase == 0 || only == "" || only == "0" || only == phase.ToString() ? color : Color.FromArgb(70, color);
            foreach (var t in world.Things.Where(t => t.Room == id)) add(t.X, t.Y, faint(Thing.ColorOf(t.Name), t.Set["phase"]), Thing.Short(t));
            for (int i = 0; i < world.Doors.Count; i++)
            {
                var d = world.Doors[i];
                var color = d.Ring ? Color.Gold : Color.White;
                if (d.From == id) add(d.FromX, d.FromY, faint(color, d.Phase.ToString()), (i + 1).ToString());
                if (d.To == id) add(d.ToX, d.ToY, faint(color, d.ToPhase.ToString()), (i + 1).ToString());
            }
            if (pending != null && pending.From == id) add(pending.FromX, pending.FromY, Color.Gold, "?");
            if (world.StartId == id) add(world.StartX, world.StartY, Color.DeepSkyBlue, "S");
            if (world.CapId == id) add(world.CapX, world.CapY, Color.LimeGreen, "H");
            return marks;
        }
    }
}
