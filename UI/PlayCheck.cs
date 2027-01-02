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
    /// <summary>
    /// "Walk through the world": reads what Core/Playthrough.cs has to know about each room, and shows what it finds in the list of checks.
    /// Only what our build puts in the game counts, see tools/hack/minishmaker.py and world.py there.
    /// </summary>
    public partial class WorldWindow
    {
        const string WalkText = "Walk through the world", WalkAgain = "Walk again (the world changed)";
        readonly Button walkButton = new Button { Text = WalkText, Dock = DockStyle.Top, Height = 30 };
        readonly CheckBox showReach = new CheckBox { Text = "Darken where Link can't get", Dock = DockStyle.Top, Height = 23 };
        readonly Dictionary<string, Bitmap> shades = new Dictionary<string, Bitmap>();
        Playthrough walk;
        string walkedOn; // the board as it was then
        int walkedEdits; // and the rooms

        internal Playthrough Walked { get { return walk; } }

        void SetUpWalk()
        {
            walkButton.Click += (s, e) => Try(WalkThrough);
            showReach.CheckedChanged += (s, e) =>
            {
                if (showReach.Checked && walk == null) Try(WalkThrough);
                board.Invalidate();
            };
        }

        internal void WalkThrough()
        {
            main.FinishDetails();
            UseWaitCursor = true;
            Cursor.Current = Cursors.WaitCursor;
            hint.Text = "Walking through your world...";
            hint.Update();
            try
            {
                walk = new Playthrough(world, FactsOf, NameOf, Thing.NameOf);
                walkedOn = world.ToString();
                walkedEdits = Project.Instance.Edits;
            }
            finally { UseWaitCursor = false; }
            ForgetShades();
            walkButton.Text = WalkText;
            CheckAgain();
            int problems = walk.Notes.Count(n => n.Problem);
            hint.Text = walk.RoomsReached == 0 ? walk.Notes[0].Text
                : "Link gets into " + walk.RoomsReached + " of " + walk.RoomCount + " rooms" + (walk.RoomsReached > 3 ? "" : ": " + string.Join(", ", walk.Reached.Select(id => NameOf(world.Find(id))))) + ". " + (problems == 0 ? "Nothing is out of his reach."
                : problems + (problems == 1 ? " thing" : " things") + " to look at, first in the list of checks. Click one to go there.");
            board.Invalidate();
        }

        /// <summary>The findings stay in the list after a change, so that they can be fixed one after another. The button tells that they are old.</summary>
        void WalkIsOld()
        {
            if (walk != null && (walkedEdits != Project.Instance.Edits || walkedOn != world.ToString())) walkButton.Text = WalkAgain;
        }

        void ForgetShades()
        {
            foreach (var b in shades.Values) b.Dispose();
            shades.Clear();
        }

        /// <summary>Puts what the walk found in front of the other notes, and what Link picked up on the way after them.</summary>
        void AddWalk(List<object> notes)
        {
            if (walk == null) return;
            WalkIsOld();
            Func<Playthrough.Note, object> show = n => new Note { Text = n.Text, Room = n.Room == null ? null : world.Find(n.Room), Spot = n.Room == null ? (Point?)null : new Point(n.X, n.Y) };
            // The walk knows better which rooms Link can get into than the plain check does.
            if (walkButton.Text == WalkText) notes.RemoveAll(n => n is Note && ((Note)n).Text.EndsWith(WorldLayout.NotReached));
            var problems = walk.Notes.Where(n => n.Problem).ToList();
            notes.InsertRange(0, problems.Select(show));
            if (problems.Count == 0) notes.Insert(0, "Link can get to everything you placed.");
            notes.AddRange(walk.Notes.Where(n => !n.Problem).Select(show));
        }

        /// <summary>A dark layer over the open ground that Link never gets to, or null if there is none.</summary>
        Bitmap Shade(PlacedRoom r)
        {
            if (!showReach.Checked || walk == null) return null;
            Bitmap shade;
            if (shades.TryGetValue(r.Id, out shade)) return shade;
            var tiles = walk.OutOfReach(r.Id);
            if (tiles == null || tiles.Count == 0) return null;
            shade = new Bitmap(r.W * 4, r.H * 4);
            using (var g = Graphics.FromImage(shade))
            using (var dark = new SolidBrush(Color.FromArgb(150, 40, 0, 60)))
                foreach (var t in tiles) g.FillRectangle(dark, t.X * 4, t.Y * 4, 4, 4);
            return shades[r.Id] = shade;
        }

        // ---- what a room is like

        /// <summary>What a room is like to walk in. What is open in any of its phases counts as open, because Link can come back once it changed.</summary>
        PlayGround GroundOf(Room room, PlacedRoom r)
        {
            PlayGround all = null;
            foreach (int phase in world.PhasesOf(r.Id))
                using (room.InPhase(phase))
                {
                    var g = Collision.GroundOf(room, r.Area, ClimbIn(r.Area, r.Room));
                    if (all == null) { all = g; continue; }
                    for (int i = 0; i < g.Tiles.Length; i++)
                        if (g.Tiles[i].Open && g.Tiles[i].Does == PlayGround.Does.Nothing && !(all.Tiles[i].Open && all.Tiles[i].Does == PlayGround.Does.Nothing)) all.Tiles[i] = g.Tiles[i];
                    all.Walls.AddRange(g.Walls.Where(w => !all.Walls.Contains(w)));
                }
            return all;
        }

        Playthrough.RoomFacts FactsOf(PlacedRoom r)
        {
            var room = Loaded(r.Area, r.Room);
            if (room == null) return null;
            bool keep = WorldDungeons.Keeps(world, r.Id);
            Func<DataType, bool> changed = t => Project.Instance.IsChanged(r.Area, r.Room, t);
            var facts = new Playthrough.RoomFacts
            {
                Ground = GroundOf(room, r),
                Drawn = world.Phases.ContainsKey(r.Id) || changed(DataType.bg1Data) || changed(DataType.bg2Data),
                Enemies = world.Things.Any(t => t.Room == r.Id && Thing.Find(t.Name) != null && Thing.Find(t.Name).Enemy && !Thing.Find(t.Name).Lasting),
                KeyRing = world.DungeonOf(r.Id) == "" ? KeyRingOf(r.Area) : 1000 + world.Dungeons().Select(WorldLayout.Same).ToList().IndexOf(world.DungeonOf(r.Id))
            };
            if (keep || changed(DataType.chestData))
                foreach (var c in room.GetChestData().TakeWhile(c => c.type != 0).Where(c => c.type == 2 || c.type == 3))
                {
                    var id = IdOfItem((ItemType)c.itemId, c.itemSubNumber);
                    facts.Items.Add(new Playthrough.Item
                    {
                        X = c.chestLocation & 63, Y = c.chestLocation >> 6 & 63, Chest = true, Id = id, Sets = world.OpenedAt(r.Id, c.chestLocation & 63, c.chestLocation >> 6 & 63),
                        Name = Playthrough.IsGear(id) ? "a chest" : "a chest with " + Small(id != null && !id.StartsWith("kinstone") ? Thing.NameOf(id) : MainWindow.Words((ItemType)c.itemId))
                    });
                }
            foreach (var o in Original.Shown(Original.In(room), world, r.Id).Where(o => o.IsIn(world, r.Id)))
            {
                if (o.Kind == 'E') facts.Enemies = true;
                if (o.Kind != 'O' || o.Data.objectId != 0) continue;
                var id = IdOfItem((ItemType)o.Data.d1item);
                var at = o.PlaceIn(world, r.Id);
                var own = world.PeekOwn(r.Id, o.List, o.Slot);
                facts.Items.Add(new Playthrough.Item
                {
                    X = at.X >> 4, Y = at.Y >> 4, Id = id, Name = Playthrough.IsGear(id) ? Playthrough.GearName(id) : "the " + Small(o.Name),
                    Sets = own == null ? "" : own["sets"], Needs = o.Data.d3 == 7 ? Can.MoleMitts : 0 // what lies under water only takes a dive, which Link can always do
                });
            }
            if (changed(DataType.warpData) || keep && WorldDungeons.ByItself(world, r.Id)) foreach (var w in room.GetWarpData().TakeWhile(w => w.warpType != 0xFFFF)) AddWays(facts.Ways, w);
            if (keep) facts.Stumps.AddRange(ShrinkSpots(r).Select(s => new Point(s.X >> 4, s.Y >> 4)));
            return facts;
        }

        static string Small(string name) { return name.Length > 1 && char.IsLower(name[1]) ? char.ToLowerInvariant(name[0]) + name.Substring(1) : name; }

        static void AddWays(List<Playthrough.Way> ways, WarpData w)
        {
            var way = new Playthrough.Way { X = w.warpXPixel >> 4, Y = w.warpYPixel >> 4, ToX = w.destXPixel >> 4, ToY = w.destYPixel >> 4, To = IdOf(w.destArea, w.destRoom) };
            if (w.warpType == 1) ways.Add(way);
            if (w.warpType != 0) return;
            for (int side = 0; side < 4; side++) // two bits for each side: its first half and its second half
                for (int half = 0; half < 2; half++)
                    if ((w.warpVar >> side * 2 + half & 1) != 0)
                        ways.Add(new Playthrough.Way { X = way.X, Y = way.Y, ToX = way.ToX, ToY = way.ToY, To = way.To, Side = side, Half = half });
        }

        /// <summary>Areas with keys of their own have a number for them. All the others share theirs.</summary>
        static int KeyRingOf(int area)
        {
            var info = ROM.Instance.reader.ReadBytes(2, ROM.Instance.headers.areaInformationTableLoc + area * 4);
            return (info[0] & 4) != 0 ? info[1] : -1;
        }

        static string IdOfItem(ItemType item, int more = 0)
        {
            switch (item)
            {
                case ItemType.SmithSword: case ItemType.GreenSword: case ItemType.RedSword: case ItemType.BlueSword: case ItemType.FourSword: return "sword";
                case ItemType.Bombs: case ItemType.RemoteBombs: return "bombs";
                case ItemType.Bow: case ItemType.LightArrow: return "bow";
                case ItemType.Boomerang: case ItemType.MagicBoomerang: return "boomerang";
                case ItemType.Shield: case ItemType.MirrorShield: return "shield";
                case ItemType.LanternOff: return "lantern";
                case ItemType.GustJar: return "gust-jar";
                case ItemType.PacciCane: return "cane";
                case ItemType.FireRod: return "hush-bell"; // our game gives this number to the bell
                case ItemType.RimeLily: return "rime-lily"; // and this one to the lily
                case ItemType.OrbBlue: return "lodestone";
                case ItemType.Mirror: return "mirror";
                case ItemType.OrbRed: return "breath-seed";
                case ItemType.MoleMitts: return "mole-mitts";
                case ItemType.PegasusBoots: return "boots";
                case ItemType.Flippers: return "flippers";
                case ItemType.PowerBracelets: return "bracelets";
                case ItemType.RockBreaker: return "rock-breaker";
                case ItemType.SmallKey: return "small-key";
                case ItemType.BigKey: return "big-key";
                case ItemType.DungeonMap: return "dungeon-map";
                case ItemType.Compass: return "compass";
                case ItemType.Ocarina: return "ocarina";
                case ItemType.KinstoneX: return WorldTables.Pieces.Where(p => p.Value == more).Select(p => "kinstone-" + p.Key).FirstOrDefault();
                default: return null;
            }
        }
    }

    public partial class Collision
    {
        static ushort[][] shapes; // which pixels are in Link's way, by the game's number for a tile. From 256 on it is for tiny Link
        static ROM shapesOf;

        /// <summary>The shape that the game gives a tile's number when Link walks into it.</summary>
        static ushort[] ShapeOf(int block, bool tiny)
        {
            const int Kinds = 0x82DC, TinyKinds = 0x833C, Rows = 0x823C;
            if (shapesOf != ROM.Instance) { shapes = new ushort[512][]; shapesOf = ROM.Instance; }
            if (block == 0) return null;
            int at = tiny ? block + 256 : block;
            if (shapes[at] != null) return shapes[at].Any(r => r != 0) ? shapes[at] : null;
            var rom = ROM.Instance.reader;
            int kind = block < 16 ? block : block - 16 < 0x60 ? rom.ReadByte((tiny ? TinyKinds : Kinds) + block - 16) : 15;
            var rows = PlayGround.Wall;
            if (kind != 15 && kind < 40)
            {
                var p = rom.ReadBytes(4, Rows + kind * 4);
                var data = rom.ReadBytes(32, p[0] | p[1] << 8 | p[2] << 16);
                rows = Enumerable.Range(0, 16).Select(y => (ushort)(data[y * 2] | data[y * 2 + 1] << 8)).ToArray();
            }
            shapes[at] = rows;
            return rows.Any(r => r != 0) ? rows : null;
        }

        static Can Clears(int type)
        {
            int uses = UsesOn(type);
            if (uses < 0) return 0;
            Func<int, bool> can = use => (uses >> use & 1) != 0;
            var by = (Can)0;
            if (can(6)) by |= Can.All; // he lifts it with his bare hands
            if (can(0)) by |= Can.Sword;
            if (can(1)) by |= Can.RockBreaker;
            if (can(2)) by |= Can.Boomerang;
            if (can(3)) by |= Can.Bombs;
            if (can(4)) by |= Can.Bow;
            if (can(5) || can(14)) by |= Can.GustJar;
            if (can(13)) by |= Can.MoleMitts;
            return by;
        }

        static PlayGround.Tile GroundTile(int type)
        {
            var kind = ReadKind(type);
            int block, act;
            Raw(type, out block, out act);
            var t = new PlayGround.Tile { Open = block == 0, Solid = ShapeOf(block, false), Tight = ShapeOf(block, true), X = kind.X, Y = kind.Y };
            switch (kind.Kind)
            {
                case Kind.Ledge: case Kind.Push: t.Does = PlayGround.Does.Ledge; break;
                case Kind.Water: t.Does = PlayGround.Does.Water; break;
                case Kind.Shallow: t.Does = PlayGround.Does.Shallow; break;
                case Kind.Hole: t.Does = PlayGround.Does.Hole; break;
                case Kind.Climb: if (act != 63) t.Does = PlayGround.Does.Climb; break; // 63 is a ladder, which anyone can climb
            }
            if (act == 17) t.Does = PlayGround.Does.Water;
            if (act == 90) t.Does = PlayGround.Does.Hole;
            t.Down = DownOf(act);
            if (t.Solid == null) return t;
            t.ClearedBy = act == 86 ? Can.MoleMitts : Clears(type);
            t.Free = t.ClearedBy == Can.All;
            return t;
        }

        /// <summary>What a room is like to walk in.</summary>
        internal static PlayGround GroundOf(Room room, int area, IEnumerable<Point> climb)
        {
            int w = room.roomSize.X, h = room.roomSize.Y;
            var g = new PlayGround(w, h);
            int[] low = TypesOf(room, 2), top = TypesOf(room, 1);
            if (room.GroundIsPicture) { for (int i = 0; i < g.Tiles.Length; i++) g.Tiles[i].Open = true; return g; }
            // The same choice of layer as in the constructor above, and in our build.
            bool upper = top != null && (low == null || low.All(t => IsOpen(t))) && (low == null || top.Any(t => !IsOpen(t)));
            var types = upper ? top : low;
            if (types == null) { for (int i = 0; i < g.Tiles.Length; i++) g.Tiles[i].Open = true; return g; }
            var known = new Dictionary<int, PlayGround.Tile>();
            g.Outdoors = Overworld.Contains(area);
            for (int i = 0; i < types.Length; i++)
            {
                PlayGround.Tile t;
                if (!known.TryGetValue(types[i], out t)) known[types[i]] = t = types[i] < 0 ? new PlayGround.Tile { Open = true } : GroundTile(types[i]);
                if (area == 6 && !upper && i / w > 0 && i / w < h - 2 && i % w > 0 && i % w < w - 1) t.Cliff = CliffOf(room.GetTileData(2, i * 2));
                // A bridge is on the top layer, over the water or the hole.
                if (!upper && top != null && top[i] > 0 && (t.Does == PlayGround.Does.Water || t.Does == PlayGround.Does.Hole) && IsBridge(top[i])) t = new PlayGround.Tile { Open = t.Open };
                if (!g.Outdoors) t.Blank = IsBlank(room, 2, i) && IsBlank(room, 1, i);
                g.Tiles[i] = t;
            }
            var sides = new Dictionary<Point, int>();
            foreach (var p in climb.Where(p => g.Has(p.X, p.Y)))
                sides[p] = WallDown(g, p.X, p.Y);
            foreach (var side in sides)
            {
                int i = side.Key.Y * w + side.Key.X;
                g.Tiles[i] = new PlayGround.Tile { Does = PlayGround.Does.Climb, Open = g.Tiles[i].Open, Cliff = g.Tiles[i].Cliff, Down = side.Value };
            }
            foreach (var b in BombWalls.Walls(room))
            {
                g.Walls.Add(new KeyValuePair<Point, Point>(new Point(b.X, b.Y), b.Front));
                foreach (var p in new[] { new Point(b.X, b.Y), new Point(b.X - b.Front.X, b.Y - b.Front.Y) }.Where(p => g.Has(p.X, p.Y))) g.Tiles[p.Y * w + p.X].ClearedBy |= Can.Bombs;
            }
            return g;
        }

        // The areas that the game itself counts as its outside world.
        static readonly HashSet<int> Overworld = new HashSet<int> { 0, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 21, 26 };

        /// <summary>The ways that a wall goes down, as a bit for up, right, down and left: its arrows, or the front of a wall that Link climbs.</summary>
        static int DownOf(int act)
        {
            switch (act)
            {
                case 42: case 64: case 80: case 81: return 4;
                case 43: case 65: return 1;
                case 44: case 66: return 2;
                case 45: case 67: return 8;
                case 76: return 1 | 2;
                case 77: return 4 | 2;
                case 78: return 1 | 8;
                case 79: return 4 | 8;
                default: return 0;
            }
        }

        /// <summary>A marked wall without arrows goes down the same way as the wall around it. See HackWallSide in src/hackClimb.c.</summary>
        static int WallDown(PlayGround g, int x, int y)
        {
            Func<int, int, int> at = (i, j) => { int down = g.Has(i, j) ? g.Tiles[j * g.W + i].Down : 0; return (down & down - 1) == 0 ? down : 0; };
            int found = at(x, y);
            for (int far = 1; far <= 4 && found == 0; far++)
                foreach (var p in new[] { new Point(x - far, y), new Point(x + far, y), new Point(x, y - far), new Point(x, y + far) })
                    if (found == 0) found = at(p.X, p.Y);
            return found == 0 ? 4 : found;
        }

        /// <summary>Whether a tile shows nothing: the filler around the original game's indoor rooms is open ground.</summary>
        static bool IsBlank(Room room, int layer, int i)
        {
            if (!(layer == 1 ? room.Bg1Exists && !room.TopIsPicture : room.Bg2Exists)) return true;
            byte[] type = null;
            int number = room.GetTileData(layer, i * 2);
            var look = number < 0 ? null : room.GetMetaTileData(ref type, number, layer);
            if (look == null || look.Length < 8) return true;
            int part = look[0] | look[1] << 8;
            for (int k = 2; k < 8; k += 2) if ((look[k] | look[k + 1] << 8) != part) return false;
            return (part & 0x3FF) == 0x21F || (part & 0x3FF) == 0x200;
        }

        static bool IsOpen(int type) { return type < 0 || (type < Types && blocks[type] == 0); }

        /// <summary>Tiles that carry Link: the game marks them as something to walk on, not only as a picture.</summary>
        static bool IsBridge(int type) { return IsOpen(type) && acts[type] != 16 && acts[type] != 13; }

        /// <summary>The type of each tile on a layer, or -1 where there is none. Null if the room doesn't have the layer.</summary>
        static int[] TypesOf(Room room, int layer)
        {
            if (!(layer == 1 ? room.Bg1Exists && !room.TopIsPicture : room.Bg2Exists)) return null;
            Read(0); // loads the tables
            var found = new int[room.roomSize.X * room.roomSize.Y];
            var known = new Dictionary<int, int>();
            for (int i = 0; i < found.Length; i++)
            {
                int number = room.GetTileData(layer, i * 2), type;
                if (!known.TryGetValue(number, out type))
                {
                    byte[] bytes = null, look = number < 0 ? null : room.GetMetaTileData(ref bytes, number, layer);
                    known[number] = type = bytes == null || bytes.Length < 2 || (layer == 1 && (look == null || look.All(b => b == 0))) ? -1 : bytes[0] | bytes[1] << 8;
                }
                found[i] = type;
            }
            return found;
        }

        /// <summary>The parts of a cliff that a glider passes in our build, see src/hackGlider.c there. They are tiles of the peak.</summary>
        static PlayGround.Cliff CliffOf(int tile)
        {
            if (tile == 0x84 || tile == 0x85 || tile == 0x94 || tile == 0x95 || tile >= 0x4000) return PlayGround.Cliff.Low;
            if ((tile >= 0x80 && tile <= 0x83) || tile == 0x90 || tile == 0x91) return PlayGround.Cliff.Face;
            if ((tile >= 0x780 && tile <= 0x79F) || (tile >= 0x7F0 && tile <= 0x7F5) || (tile >= 0x1CD && tile <= 0x1CF) || (tile >= 0x1DD && tile <= 0x1DF) || (tile >= 0x1ED && tile <= 0x1EF)) return PlayGround.Cliff.Face;
            return PlayGround.Cliff.None;
        }
    }
}
