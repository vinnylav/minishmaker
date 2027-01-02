using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace MinishMaker.Core
{
    /// <summary>What Link can do once he has the things he found.</summary>
    [Flags]
    public enum Can
    {
        None = 0, Climb = 1, Sword = 2, Stick = 4, Bombs = 8, Bow = 16, Boomerang = 32, GustJar = 64, Glider = 128, Lantern = 256, Cane = 512,
        MoleMitts = 1024, Boots = 2048, Flippers = 4096, Bracelets = 8192, RockBreaker = 16384, Shield = 32768, Copies = 65536, Ocarina = 131072, HushBell = 262144, RimeLily = 524288, Lodestone = 1048576, Mirror = 2097152, All = 4194303
    }

    /// <summary>The ground of one room, as far as walking goes.</summary>
    public class PlayGround
    {
        public enum Does { Nothing, Water, Shallow, Hole, Climb, Ledge }
        public enum Cliff { None, Low, Face } // what our build lets a glider pass

        public struct Tile
        {
            public ushort[] Solid; // 16 rows of 16 pixels, the left one in the highest bit. Null if nothing is in the way
            public ushort[] Tight; // the same for tiny Link, who fits through cracks
            public bool Free;      // he can clear it with his bare hands
            public bool Open;      // the game's number for open ground, which entrances and room edges need
            public Does Does;
            public int X, Y;       // the way over a ledge
            public Can ClearedBy;  // with any of these the tile is out of the way
            public Cliff Cliff;
            public int Down;       // the ways that a wall goes down there, as a bit for up, right, down and left
            public bool Blank;     // nothing is drawn there
        }

        public static readonly ushort[] Wall = Enumerable.Repeat((ushort)0xFFFF, 16).ToArray();

        public readonly int W, H;
        public readonly Tile[] Tiles;
        /// <summary>A place under the open sky. Link doesn't land on blank ground elsewhere, and doesn't jump over walls there.</summary>
        public bool Outdoors;
        /// <summary>The middle tile of each wall that a bomb opens, and the way to its front.</summary>
        public readonly List<KeyValuePair<Point, Point>> Walls = new List<KeyValuePair<Point, Point>>();

        public PlayGround(int w, int h) { W = w; H = h; Tiles = new Tile[w * h]; }
        public bool Has(int x, int y) { return x >= 0 && y >= 0 && x < W && y < H; }
        public bool IsOpen(int x, int y) { return Has(x, y) && Tiles[y * W + x].Open; }

        // Where Link can jump off an edge, or up onto one with the glider. The same rules as FindEdge in src/hackEdge.c of our build.
        public enum Jump { None, Off, Up }
        enum Seen { Open, Down, Up, Rim, Solid, Hole, Water }

        static readonly int[] DX = { 0, 1, 0, -1 }, DY = { -1, 0, 1, 0 };
        const int MostTiles = 24, WingJumpTiles = 2, Unknown = 255;

        bool Inside(int x, int y, int rim) { return x >= rim && y >= rim && x < W - rim && y < H - rim; }

        Seen SeenAt(int x, int y, int d)
        {
            var t = Tiles[y * W + x];
            if (t.Down != 0 && (!t.Open || t.Does == Does.Climb)) return (t.Down >> d & 1) != 0 ? Seen.Down : (t.Down >> (d + 2) % 4 & 1) != 0 ? Seen.Up : Seen.Solid;
            if (t.Does == Does.Water) return Seen.Water;
            if (t.Does == Does.Hole) return Seen.Hole;
            return t.Open ? Seen.Open : t.Solid != null && t.Solid.All(r => r == 0xFFFF) ? Seen.Solid : Seen.Rim;
        }

        /// <summary>A wall that Link climbs, going up that way.</summary>
        public bool ClimbsUp(int x, int y, int d) { return Has(x, y) && Tiles[y * W + x].Does == Does.Climb && SeenAt(x, y, d) == Seen.Up; }

        /// <summary>How high the ground is: the rows of the wall that faces the screen, further down.</summary>
        int HeightAt(int x, int y)
        {
            int between = 0;
            while (Inside(x, y, 0))
            {
                var kind = SeenAt(x, y, 2);
                if (kind == Seen.Up) // the back of higher ground that stands in between
                {
                    while (Inside(x, y, 0) && SeenAt(x, y, 2) == Seen.Up) y++;
                    between++;
                }
                else if (kind == Seen.Down)
                {
                    int rows = 0;
                    while (Inside(x, y, 0) && (kind = SeenAt(x, y, 2)) != Seen.Open && kind != Seen.Hole && kind != Seen.Water) { if (kind == Seen.Down) rows++; y++; }
                    if (between == 0) return rows;
                    between--;
                }
                else y++;
            }
            return Unknown;
        }

        /// <summary>What begins next to a tile, going one way: where Link lands, and how high the edge is in tiles.</summary>
        public Jump EdgeAt(int x, int y, int d, out Point land, out int height)
        {
            int fromX = x, fromY = y, down = 0, up = 0, before = 0, after = 0, tiles;
            bool solid = false;
            var kind = Seen.Open;
            land = new Point(x, y);
            height = 0;
            for (tiles = 1; tiles <= MostTiles; tiles++)
            {
                x += DX[d];
                y += DY[d];
                if (!Inside(x, y, 1)) return Jump.None;
                kind = SeenAt(x, y, d);
                if (kind == Seen.Open || kind == Seen.Hole || kind == Seen.Water) break;
                if (kind == Seen.Down || kind == Seen.Up)
                {
                    if (kind == Seen.Down) down++; else up++;
                    after = 0;
                    continue;
                }
                if (down + up == 0) before++;
                after++;
                solid |= kind == Seen.Solid;
            }
            if (tiles > MostTiles || (!Outdoors && Tiles[y * W + x].Blank)) return Jump.None;
            if (tiles == 1 && (kind == Seen.Open || SeenAt(fromX, fromY, d) != Seen.Rim)) return Jump.None;
            land = new Point(x, y);
            if (down != 0 && up == 0)
            {
                if (before > 1 || (before == 1 && (after > 3 || (solid && !Outdoors)))) return Jump.None;
                height = d == 2 ? down : HeightAt(fromX, fromY);
                if (height == Unknown) height = 0;
                return Jump.Off;
            }
            if (down + up == 0) return solid || tiles > 3 || kind == Seen.Open ? Jump.None : Jump.Off;
            if (down != 0 || before != 0 || after > 1 || (solid && !Outdoors) || kind != Seen.Open) return Jump.None;
            height = d == 0 ? up : HeightAt(x, y);
            return height <= WingJumpTiles ? Jump.Up : Jump.None;
        }

        /// <summary>The tile itself, or open ground up to three tiles away. Our build puts entrances and the hat there too, see nearest() in world.py.</summary>
        public Point? Nearest(int x, int y)
        {
            Point? best = null;
            var least = new[] { 99, 0, 0, 0, 0 };
            for (int i = -3; i <= 3; i++)
                for (int j = -3; j <= 3; j++)
                {
                    var key = new[] { Math.Abs(i) + Math.Abs(j), j < 0 ? 1 : 0, Math.Abs(i), x + i, y + j };
                    if (key[0] > 3 || !IsOpen(x + i, y + j)) continue;
                    int differs = Enumerable.Range(0, 5).FirstOrDefault(n => key[n] != least[n]);
                    if (key[differs] >= least[differs]) continue;
                    least = key;
                    best = new Point(x + i, y + j);
                }
            return best;
        }
    }

    /// <summary>
    /// Walks through a world from its start, the way Link could: it collects what he can reach, tries again with that, and goes on until
    /// nothing new turns up. Then it works out what is missing for the rest, and where Link can get stuck.
    /// It knows nothing of the ROM or the windows, so that it can be tested alone. UI/PlayCheck.cs fills it in.
    /// </summary>
    public class Playthrough
    {
        /// <summary>Something that the room itself holds, such as a chest.</summary>
        public class Item
        {
            public int X, Y;
            public string Id, Name, Sets; // Sets: the signal it turns on
            public bool Chest;       // it is solid, and opens from below
            public Can Needs;
        }

        public class Way { public int X, Y, ToX, ToY, Side = -1, Half; public string To; } // Side: 0 up, 1 right, 2 down, 3 left, or -1 for a spot. Half: which half of that side

        public class RoomFacts
        {
            public PlayGround Ground;
            public List<Item> Items = new List<Item>();
            public List<Way> Ways = new List<Way>(); // exits that belong to the room, not to the board
            public List<Point> Stumps = new List<Point>();
            public bool Enemies, Drawn;
            public int KeyRing = -1; // rooms with the same number share their keys
        }

        public class Note
        {
            public string Text, Room;
            public int X, Y;
            public bool Problem;
        }

        class Target
        {
            public string Room, Name, Gives, Sets, When, Scene, Who;
            public int R, X, Y, W = 1, H = 1, Near = 1;
            public bool Below, Report = true, Held, Enter, Beaten;
            public Can NeedsOne; // any of these will do
            public WorldLayout.Settings Cook; // a recipe
            public string Fuse;      // the kinstone piece that this character wants
            public int Found;        // or how many kinstones Link must have found
            public bool Kinstone;    // it is one of those
            public Point? Crest;     // where Link lands once he has woken this wind crest
            public Can NeedsToo;  // and this
            public Can FromAfar;  // with these he also gets it from as far as the Magnet reaches
            public bool ByChance; // only once he has it: that is no reason to tell him to get the Magnet
            public string[] Needs = new string[0]; // more signals
            public string Want = "", Once;         // what he hands over from the Bag, and a signal of our own that shuts the shop
            public int Price;
            public bool Quest;
            public Target Host;                    // the character who has it to offer
        }

        class Block
        {
            public int R, X, Y, W = 1, H = 1;
            public string Opens, Who; // a signal, or a person who can walk away
            public bool Key, Gate, Boss; // Boss: it takes the big key
            public Can Moves, With, Or; // he can get it out of the way with these, and one of those. Or with this alone
        }

        struct Trip { public int R, X, Y; public bool House; } // House: it is the inside of a tiny Minish house

        /// <summary>A minecart takes Link from one place to another. A platform makes the tiles along its path good to stand on.</summary>
        class Ride { public Rectangle From; public Point To; public string When; public bool Bridge; }

        class RoomPlan
        {
            public string Id;
            public PlayGround G;
            public RoomFacts Facts;
            public bool House;
            public List<Ride> Rides = new List<Ride>();
            public int[] BlockAt; // number of the block + 1, or null
            public Trip?[][] Edge = new Trip?[4][];
            public Dictionary<Point, List<Trip>> Doors = new Dictionary<Point, List<Trip>>(), OneWay = new Dictionary<Point, List<Trip>>(), Rings = new Dictionary<Point, List<Trip>>();
            public Dictionary<Point, int> Stumps = new Dictionary<Point, int>(); // and how near he has to be, in steps
            public int Wide { get { return G.W * 2; } }
        }

        // Link is followed in steps of half a tile, and his stamina is full again on the ground. It lasts for 45 tiles of swimming,
        // 90 with the flippers, and 30 of climbing, as in the game (240 points there; swimming goes 3 pixels a point). Each Breath Seed adds
        // a quarter of that, up to four. Start and SeedAdds are STAMINA_START and STAMINA_SECTION of include/hack_config.h, in the same measure.
        const int Start = 180, SeedAdds = 45, MostSeeds = 4, SwimStep = 2, FlippersStep = 1, ClimbStep = 3, GlideSteps = 24, HopTiles = 10, Pull = 10, DeadlyFall = 9, Body = 5, TinyBody = 3;
        const int Big = 0, Tiny = 1, Air = 2;

        readonly WorldLayout world;
        readonly Func<WorldLayout.PlacedRoom, string> nameOf;
        readonly List<RoomPlan> rooms = new List<RoomPlan>();
        readonly Dictionary<string, int> number = new Dictionary<string, int>();
        readonly List<Target> targets = new List<Target>();
        readonly List<Block> blocks = new List<Block>();
        int startRoom = -1;
        Point start;
        bool startInWater;

        public readonly List<Note> Notes = new List<Note>();
        public bool CanFinish { get { return !Notes.Any(n => n.Problem); } }
        State end;

        // ---- setting it up

        public Playthrough(WorldLayout world, Func<WorldLayout.PlacedRoom, RoomFacts> facts, Func<WorldLayout.PlacedRoom, string> nameOf, Func<string, string> thingName)
        {
            this.world = world;
            this.nameOf = nameOf;
            foreach (var r in world.Rooms)
            {
                var f = facts(r);
                if (f == null || f.Ground == null || number.ContainsKey(r.Id)) continue;
                number[r.Id] = rooms.Count;
                rooms.Add(new RoomPlan { Id = r.Id, G = f.Ground, Facts = f, House = r.Area == 0x20 || r.Area == 0x2D });
            }
            if (world.StartRoom == null || !number.ContainsKey(world.StartId))
            {
                Notes.Add(new Note { Problem = true, Text = "There is no start yet. Right-click a room and choose \"Start the game here\"." });
                return;
            }
            FindStart();
            foreach (var j in world.Joints().Where(j => !j.Closed && number.ContainsKey(j.A.Id) && number.ContainsKey(j.B.Id))) Join(j);
            foreach (var d in world.Doors) Link(d);
            foreach (var r in rooms) RoomWays(r);
            Place(thingName);
            Walk();
        }

        static readonly int[] DX = { 0, 1, 0, -1 }, DY = { -1, 0, 1, 0 };

        void FindStart()
        {
            startRoom = number[world.StartId];
            var g = rooms[startRoom].G;
            start = new Point(world.StartX, world.StartY);
            startInWater = g.Has(start.X, start.Y) && g.Tiles[start.Y * g.W + start.X].Does == PlayGround.Does.Water;
            if (startInWater || g.IsOpen(start.X, start.Y)) return;
            int least = int.MaxValue;
            for (int x = 1; x < g.W - 1; x++)
                for (int y = 1; y < g.H - 1; y++)
                {
                    int far = Math.Abs(x - world.StartX) + Math.Abs(y - world.StartY);
                    if (far < least && g.IsOpen(x, y)) { least = far; start = new Point(x, y); }
                }
        }

        void Join(WorldLayout.Joint j)
        {
            int a = number[j.A.Id], b = number[j.B.Id];
            PlayGround ga = rooms[a].G, gb = rooms[b].G;
            bool east = j.Side == 'E';
            for (int i = j.From; i < j.To; i++)
            {
                int ia = i - (east ? j.A.Y : j.A.X), ib = i - (east ? j.B.Y : j.B.X);
                Point pa = east ? new Point(ga.W - 1, ia) : new Point(ia, ga.H - 1), pb = east ? new Point(0, ib) : new Point(ib, 0);
                if (!ga.IsOpen(pa.X, pa.Y) || !gb.IsOpen(pb.X, pb.Y)) continue;
                EdgeOf(rooms[a], east ? 1 : 2)[ia] = new Trip { R = b, X = pb.X, Y = pb.Y };
                EdgeOf(rooms[b], east ? 3 : 0)[ib] = new Trip { R = a, X = pa.X, Y = pa.Y };
            }
        }

        static Trip?[] EdgeOf(RoomPlan r, int side) { return r.Edge[side] ?? (r.Edge[side] = new Trip?[64]); }

        static void Add(Dictionary<Point, List<Trip>> to, Point at, Trip trip)
        {
            List<Trip> list;
            if (!to.TryGetValue(at, out list)) to[at] = list = new List<Trip>();
            list.Add(trip);
        }

        void Link(WorldLayout.Door d)
        {
            int a, b;
            if (!number.TryGetValue(d.From, out a) || !number.TryGetValue(d.To, out b)) return;
            Point at, from, to, front;
            if (!EndOf(rooms[a], d.FromX, d.FromY, d.Ring, out from, out at) || !EndOf(rooms[b], d.ToX, d.ToY, d.Ring, out to, out front)) return;
            var there = new Trip { R = b, X = front.X, Y = front.Y };
            if (d.TwoWay)
            {
                Add(d.Ring ? rooms[a].Rings : rooms[a].Doors, from, there);
                Add(d.Ring ? rooms[b].Rings : rooms[b].Doors, to, new Trip { R = a, X = at.X, Y = at.Y });
            }
            else Add(rooms[a].OneWay, from, there);
        }

        /// <summary>Where the build puts the end of an entrance, and where Link comes out there: in front of a wall that he bombs.</summary>
        static bool EndOf(RoomPlan r, int x, int y, bool ring, out Point spot, out Point front)
        {
            spot = front = new Point(x, y);
            if (!ring && !r.G.IsOpen(x, y))
                foreach (var w in r.G.Walls.Where(w => Math.Abs(w.Key.X - x) <= 1 && Math.Abs(w.Key.Y - y) <= 1).OrderBy(w => Math.Abs(w.Key.X - x) + Math.Abs(w.Key.Y - y)).Take(1))
                {
                    var clear = r.G.Nearest(w.Key.X + w.Value.X, w.Key.Y + w.Value.Y);
                    if (clear == null) continue;
                    spot = w.Key;
                    front = clear.Value;
                    return true;
                }
            var near = r.G.Nearest(x, y);
            if (near == null) return false;
            spot = front = near.Value;
            return true;
        }

        void RoomWays(RoomPlan r)
        {
            foreach (var p in r.Facts.Stumps) r.Stumps[p] = 5; // those are large, and he hops onto them
            foreach (var w in r.Facts.Ways)
            {
                int to;
                if (!number.TryGetValue(w.To, out to)) continue;
                var g = rooms[to].G;
                var land = g.Nearest(Math.Max(0, Math.Min(g.W - 1, w.ToX)), Math.Max(0, Math.Min(g.H - 1, w.ToY)));
                if (land == null) continue;
                var trip = new Trip { R = to, X = land.Value.X, Y = land.Value.Y };
                if (w.Side < 0) { var at = r.G.Nearest(w.X, w.Y); if (at != null) Add(r.OneWay, at.Value, trip); }
                else for (int i = 0, length = w.Side % 2 == 1 ? r.G.H : r.G.W; i < length; i++) if (i * 2 / length == w.Half && EdgeOf(r, w.Side)[i] == null) r.Edge[w.Side][i] = trip;
            }
        }

        /// <summary>Whether something is there from the start and at any time of day. Link can wait for the right time.</summary>
        bool Always(WorldLayout.Settings s) { return s["when"] == "" && (s["there"] == "" || !world.HasTime); }

        static bool Yes(string v) { return v == "1"; }
        static int Size(string v) { int n; return int.TryParse(v, out n) ? Math.Max(1, Math.Min(63, n)) : 1; }
        static string Key(string signal) { return WorldLayout.Same(signal); }

        void Put(Block b)
        {
            blocks.Add(b);
            var r = rooms[b.R];
            if (r.BlockAt == null) r.BlockAt = new int[r.G.W * r.G.H];
            for (int y = b.Y; y < b.Y + b.H; y++)
                for (int x = b.X; x < b.X + b.W; x++)
                    if (r.G.Has(x, y)) r.BlockAt[y * r.G.W + x] = blocks.Count;
        }

        void Place(Func<string, string> thingName)
        {
            const Can hits = Can.Sword | Can.Stick | Can.Boomerang | Can.Bow;
            if (world.CapRoom != null && number.ContainsKey(world.CapId))
            {
                int r = number[world.CapId];
                var at = rooms[r].G.Nearest(world.CapX, world.CapY);
                if (at != null) targets.Add(new Target { R = r, X = at.Value.X, Y = at.Value.Y, Name = "the hat", Gives = "hat" });
            }
            for (int r = 0; r < rooms.Count; r++)
                foreach (var i in rooms[r].Facts.Items)
                {
                    targets.Add(new Target { R = r, X = i.X, Y = i.Y, Name = i.Name, Gives = i.Id, Sets = i.Sets, Below = i.Chest, NeedsOne = i.Needs });
                    if (i.Chest) Put(new Block { R = r, X = i.X, Y = i.Y });
                }
            for (int r = 0; r < rooms.Count; r++)
                foreach (var w in rooms[r].G.Walls.Where(w => world.OpenedAt(rooms[r].Id, w.Key.X, w.Key.Y) != ""))
                {
                    var front = rooms[r].G.Nearest(w.Key.X + w.Value.X, w.Key.Y + w.Value.Y) ?? new Point(w.Key.X + w.Value.X, w.Key.Y + w.Value.Y);
                    targets.Add(new Target { R = r, X = front.X, Y = front.Y, Name = "the bombable wall", Sets = world.OpenedAt(rooms[r].Id, w.Key.X, w.Key.Y), NeedsOne = Can.Bombs });
                }
            // What a button can be held down with, so that Link can walk on.
            var weights = new HashSet<string>(world.Things.Where(t => t.Name == "block" || t.Name == "statue" || t.Name == "pot").Select(t => t.Room));
            var stones = new HashSet<string>(world.Things.Where(t => t.Name == "drift-stone").Select(t => t.Room));
            var metal = new HashSet<string>(world.Things.Where(t => (t.Name == "metal" || t.Name == Magnet.Tiles) && IsHeavy(t) || Holds(t)).Select(t => t.Room));
            foreach (var t in world.Things)
            {
                int r;
                if (!number.TryGetValue(t.Room, out r) || !rooms[r].G.Has(t.X, t.Y)) continue;
                var s = t.Set;
                var pulls = Magnet.Moves(t.Name, s) ? Can.Lodestone : 0;
                var q = new Target { R = r, X = t.X, Y = t.Y, Name = s["id"] != "" ? s["id"] : Lower(thingName(t.Name)), Sets = s["sets"], When = s["when"], Scene = s["scene"], Gives = s["item"] };
                switch (t.Name)
                {
                    case "person":
                        q.Near = 2;
                        q.Who = s["id"];
                        int found;
                        if (int.TryParse(s["need"], out found)) q.Found = found;
                        if (s["fuse"] != "") targets.Add(new Target { R = r, X = t.X, Y = t.Y, Near = 2, Name = "a fusion with " + q.Name, Who = q.Who, When = q.When, Sets = s["fused"], Fuse = s["fuse"] });
                        if (Always(s)) Put(new Block { R = r, X = t.X, Y = t.Y, Opens = s["unless"], Who = s["id"] });
                        break;
                    case "teacher":
                        q.Near = 2;
                        q.Gives = s["skill"] == "" ? "spin-attack" : s["skill"];
                        q.NeedsOne = Can.Sword;
                        string[] usual;
                        var need = s["need"] == "" && WorldTables.Skills.TryGetValue(q.Gives, out usual) ? usual[0] : s["need"];
                        Abilities.TryGetValue(need, out q.NeedsToo);
                        goto case "person";
                    case "game":
                        // Winning is up to Link, but he can't without something to hit with.
                        q.Price = s["price"] == "" ? 10 : Rupees(s["price"]);
                        if (world.Things.Any(p => p.Room == t.Room && p.Name == "game-piece" && p.Set["piece"] != "flag" && p.Set["piece"] != "puffling")) q.NeedsOne = hits;
                        goto case "person";
                    case "figurine": q.Gives = null; break;
                    case "gallery":
                    case "figurine-machine":
                        Put(new Block { R = r, X = t.X, Y = t.Y });
                        continue;
                    case "game-piece": continue;
                    case "for-sale":
                        if (s["sells"] == "") continue; // the build leaves it out
                        q.Near = 2;
                        Offer(q, s);
                        q.Name = s["id"] != "" ? s["id"] : Called(q.Gives) + " for sale";
                        if (Always(s)) Put(new Block { R = r, X = t.X, Y = t.Y, Opens = q.Once ?? s["unless"] });
                        break;
                    case "sign":
                        q.Near = 2;
                        if (!Yes(s["hidden"])) Put(new Block { R = r, X = t.X, Y = t.Y, Moves = pulls, With = pulls });
                        break;
                    case "switch": q.Near = 2; q.NeedsOne = hits; break;
                    case "button":
                        q.Held = Yes(s["hold"]) && !weights.Contains(t.Room);
                        if (weights.Contains(t.Room) || (!Yes(s["heavy"]) && !q.Held)) break;
                        if (metal.Contains(t.Room))
                        {
                            // So does a metal block or chest that Link puts down on it.
                            targets.Add(new Target { R = r, X = t.X, Y = t.Y, Near = Pull, Name = q.Name, Sets = q.Sets, When = q.When, Scene = q.Scene, NeedsToo = Can.Lodestone, Report = Yes(s["heavy"]) && !stones.Contains(t.Room) });
                            if (Yes(s["heavy"]) && !stones.Contains(t.Room)) continue;
                        }
                        if (stones.Contains(t.Room))
                        {
                            // A drift stone that flies onto it stays there. Copies of Link do too, but one way is enough to know.
                            targets.Add(new Target { R = r, X = t.X, Y = t.Y, Near = 2, Name = q.Name, Sets = q.Sets, When = q.When, Scene = q.Scene, NeedsToo = Can.HushBell, NeedsOne = hits, Report = Yes(s["heavy"]) && !metal.Contains(t.Room) });
                            if (Yes(s["heavy"])) continue;
                        }
                        else if (Yes(s["heavy"])) q.NeedsOne = Can.Copies | Can.Mirror;
                        break;
                    case "lever":
                        q.Near = 2;
                        q.NeedsOne = hits;
                        Put(new Block { R = r, X = t.X, Y = t.Y, Moves = pulls, With = pulls });
                        break;
                    case "drift-stone":
                        Put(new Block { R = r, X = t.X, Y = t.Y, Moves = Can.HushBell, With = hits, Or = pulls });
                        continue;
                    case "metal":
                        int wide = Math.Min(4, Size(s["w"])), high = Math.Min(4, Size(s["h"]));
                        if (!IsHeavy(t)) { Slab(rooms[r], t, q, wide, high); continue; }
                        bool dry = rooms[r].G.Tiles[t.Y * rooms[r].G.W + t.X].Does == PlayGround.Does.Nothing, holds = s["shape"] == "chest";
                        if (holds) wide = high = 1;
                        if (dry) Put(new Block { R = r, X = t.X, Y = t.Y, W = wide, H = high, Moves = Can.Lodestone, With = Can.Lodestone });
                        if (!holds) continue;
                        if (q.Gives == "") q.Gives = "rupee-20";
                        q.Below = true;
                        q.FromAfar = Can.Lodestone;
                        if (!dry) q.NeedsToo = Can.Lodestone; // he has to drag it out first
                        break;
                    case Magnet.Tiles:
                        int across = Math.Min(Magnet.MostSide, Size(s["w"])), down = Math.Min(Magnet.MostSide, Size(s["h"]));
                        if (!IsHeavy(t)) { Slab(rooms[r], t, q, across, down); continue; }
                        // Its walls are drawn, so they are open ground with something in the way.
                        for (int i = 0; i < across * down; i++)
                            if (rooms[r].G.Has(t.X + i % across, t.Y + i / across)) rooms[r].G.Tiles[(t.Y + i / across) * rooms[r].G.W + t.X + i % across] = new PlayGround.Tile { Open = true };
                        Put(new Block { R = r, X = t.X, Y = t.Y, W = across, H = down, Moves = Can.Lodestone, With = Can.Lodestone });
                        continue;
                    case "pull-lever": q.Near = 3; break;
                    case "torch":
                        q.Near = 2;
                        if (Yes(s["lit"])) q.Enter = true;
                        else q.NeedsOne = Can.Lantern;
                        q.Report = q.Sets != "";
                        Put(new Block { R = r, X = t.X, Y = t.Y, Moves = pulls, With = pulls });
                        break;
                    case "eye": q.Near = 14; q.NeedsOne = Can.Bow; break; // he shoots it from afar
                    case "block":
                        if (q.Sets == "") continue;
                        q.W = Math.Min(4, Size(s["w"]));
                        q.H = Math.Min(4, Size(s["h"]));
                        q.Near = 2;
                        if (Size(s["links"]) > 1) q.NeedsOne = Size(s["links"]) == 2 ? Can.Copies | Can.Mirror : Can.Copies;
                        break;
                    case "minecart": Rails(rooms[r], t); continue;
                    case "platform": Bridge(rooms[r], t); continue;
                    case "rule":
                        var inputs = Enumerable.Range(1, 5).Select(n => s["in" + n]).Where(n => n != "").ToArray();
                        if (inputs.Length == 0 || q.Sets == "") continue;
                        q.Enter = true;
                        q.Report = false;
                        if (s["rule"] == "any")
                            foreach (var one in inputs.Skip(1)) targets.Add(new Target { R = r, X = t.X, Y = t.Y, Name = q.Name, Sets = q.Sets, When = one, Enter = true, Report = false });
                        if (s["rule"] != "not") q.When = inputs[0];
                        if (s["rule"] != "not" && s["rule"] != "any") q.Needs = inputs;
                        break;
                    case "spot": q.W = Size(s["w"]); q.H = Size(s["h"]); q.Near = 0; break;
                    case "big-chest":
                        q.Below = true;
                        if (q.Gives == "") q.Gives = "rupee-20";
                        if (s["when"] == "") Put(new Block { R = r, X = t.X, Y = t.Y });
                        break;
                    case "great-fairy": q.X--; q.Y += 3; q.W = 3; q.H = 2; q.Near = 0; break;
                    case "door":
                        Put(new Block { R = r, X = t.X, Y = t.Y, W = Math.Min(8, Size(s["w"])), H = Math.Min(8, Size(s["h"])), Opens = s["when"] == "" ? "\n" : s["when"], Gate = true });
                        continue;
                    case "key-door":
                        Put(new Block { R = r, X = t.X, Y = t.Y, W = Math.Min(8, Size(s["w"])), H = Math.Min(8, Size(s["h"])), Key = true, Gate = true });
                        continue;
                    case "boss-door":
                        Put(new Block { R = r, X = t.X, Y = t.Y, W = Math.Min(8, Size(s["w"])), H = Math.Min(8, Size(s["h"])), Boss = true, Gate = true });
                        continue;
                    case "boss":
                        q.Near = 12; // it comes to him
                        q.NeedsOne = Can.Sword | Can.Stick | Can.Bombs | Can.Bow;
                        if (s["calm"] != "") targets.Add(new Target { R = r, X = t.X, Y = t.Y, Name = q.Name, Sets = s["calm"], Enter = true, Report = false }); // it is on until the fight
                        break;
                    case "shrink": rooms[r].Stumps[new Point(t.X, t.Y)] = 2; q.Near = 2; break;
                    case "kinstone":
                        q.Kinstone = true;
                        q.Gives = "kinstone-" + (s["piece"] != "" ? s["piece"] : "green-1");
                        q.Name = "a kinstone";
                        var on = rooms[r].G.Tiles[t.Y * rooms[r].G.W + t.X];
                        if (s["hide"] == "cover" && !on.Free && on.ClearedBy == 0)
                            Tell(rooms[r].Id, t.X, t.Y, "The kinstone at column " + (t.X + 1) + ", row " + (t.Y + 1) + " in " + Name(r) + " is under a tile that Link can't cut, lift or dig up, so he never finds it.");
                        break;
                    case "crest":
                        q.Near = 2;
                        q.Crest = rooms[r].G.Nearest(t.X, t.Y + 2) ?? rooms[r].G.Nearest(t.X, t.Y) ?? new Point(t.X, t.Y);
                        Put(new Block { R = r, X = t.X, Y = t.Y });
                        break;
                    default:
                        if (GamePack.GivesSword(t.Name)) { q.Gives = "sword"; q.Near = 2; break; }
                        if (!Abilities.ContainsKey(t.Name) && !Pickups.Contains(t.Name) && WorldLayout.ItemNumber(t.Name) == 0) continue; // enemies, pots and the like
                        q.Gives = t.Name;
                        q.FromAfar = pulls;
                        q.ByChance = s[Magnet.Moved] == "";
                        if (IsGear(t.Name)) q.Name = GearName(t.Name);
                        break;
                }
                targets.Add(q);
                if (t.Name != "person" || !WorldLayout.Trades(s)) continue;
                var trade = new Target { R = r, X = t.X, Y = t.Y, Near = 2, Who = s["id"], When = s["when"], Host = q };
                Offer(trade, s);
                trade.Name = trade.Gives == "" ? "what " + q.Name + " asks for" : Called(trade.Gives) + " from " + q.Name;
                targets.Add(trade);
            }
            foreach (var q in world.Quests) Place(q);
            foreach (var s in world.Scenes.Where(s => (s.Set["start"] == "enter" || s.Set["start"] == "game" && s.Room == world.StartId) && number.ContainsKey(s.Room)))
                targets.Add(new Target { R = number[s.Room], Name = "the cutscene " + s.Name, Scene = s.Name, When = s.Set["when"], Enter = true, Report = false });
            foreach (var s in world.Setups.Where(s => s.Value["beaten"] != "" && number.ContainsKey(s.Key)))
                targets.Add(new Target { R = number[s.Key], Name = "beating the enemies", Sets = s.Value["beaten"], Enter = true, Beaten = true, Report = false, NeedsOne = Can.Sword | Can.Stick | Can.Bombs | Can.Bow });
            PlaceItems();
            foreach (var t in targets) t.Room = rooms[t.R].Id;
        }

        /// <summary>What cooking makes, what enemies leave behind, and the signals of things that Link uses.</summary>
        void PlaceItems()
        {
            const Can weapons = Can.Sword | Can.Stick | Can.Bombs | Can.Bow;
            foreach (var t in world.Things.Where(t => t.Name == "cook-pot" && number.ContainsKey(t.Room)))
                foreach (var c in world.Recipes.Where(c => c["makes"] != "" && WorldLayout.RecipeParts.Any(k => c[k] != "")))
                    targets.Add(new Target { R = number[t.Room], X = t.X, Y = t.Y, Near = 2, Name = Called(c["makes"]) + " from the cooking pot", Gives = c["makes"], Sets = c["sets"], Cook = c, When = t.Set["when"], Needs = new[] { c["when"] }, Report = false });
            foreach (var i in world.Items)
            {
                if (i.Set["sets"] != "") targets.Add(new Target { R = startRoom, X = start.X, Y = start.Y, Name = "using " + i.Name, Enter = true, Want = i.Key, Sets = i.Set["sets"], Report = false });
                if (i.Set["from"] == "") continue;
                var from = i.Set["from"];
                foreach (int r in Enumerable.Range(0, rooms.Count).Where(r => rooms[r].Facts.Enemies && (from == "any" || world.Things.Any(t => t.Room == rooms[r].Id && t.Name == from))))
                    targets.Add(new Target { R = r, Name = i.Name + " from an enemy", Gives = i.Key, Enter = true, Beaten = true, Report = false, NeedsOne = weapons });
            }
        }

        /// <summary>Whether he has found what goes into the pot.</summary>
        bool HasParts(State s, WorldLayout.Settings recipe)
        {
            return WorldLayout.RecipeParts.Select(k => recipe[k]).Where(p => p != "").All(p => p == "food" || p == "material"
                ? s.Got.Any(g => g != "stick" && WorldLayout.ItemNumber(g) != 0 && world.IsFood(g) == (p == "food")) : s.Got.Contains(p));
        }

        /// <summary>The cart waits at one end, and Link hops off past the other one. He can always ride back.</summary>
        static void Rails(RoomPlan r, WorldLayout.PlacedThing t)
        {
            var path = new List<Point> { new Point(t.X, t.Y) };
            foreach (var p in WorldLayout.PathOf(t.Set["path"]))
            {
                var last = path[path.Count - 1];
                if (p.X != last.X && p.Y != last.Y) path.Add(new Point(p.X, last.Y));
                if (p != path[path.Count - 1]) path.Add(p);
            }
            if (path.Count < 2) return;
            Func<Point, Point, Point> past = (end, before) => new Point(end.X + Math.Sign(end.X - before.X), end.Y + Math.Sign(end.Y - before.Y));
            var first = path[0];
            var stop = path[path.Count - 1];
            Point there = past(stop, path[path.Count - 2]), back = past(first, path[1]);
            if (r.G.Has(there.X, there.Y)) r.Rides.Add(new Ride { From = new Rectangle(first.X - 1, first.Y - 1, 3, 3), To = there });
            if (r.G.Has(back.X, back.Y)) r.Rides.Add(new Ride { From = new Rectangle(stop.X - 1, stop.Y - 1, 3, 3), To = back });
        }

        /// <summary>Something else that holds a floor button down once the Magnet has put it there.</summary>
        static bool Holds(WorldLayout.PlacedThing t) { return Magnet.IsSolid(t.Name) && Magnet.Moves(t.Name, t.Set); }

        static bool IsHeavy(WorldLayout.PlacedThing t) { return t.Set["shape"] == "block" || t.Set["shape"] == "chest"; }

        static int MostOf(WorldLayout.PlacedThing t) { return t.Name == Magnet.Tiles ? Magnet.MostSide : 4; }

        /// <summary>Metal slabs and flat pieces of the drawing bridge the gaps of their room that they are long enough for together, once Link has had one in reach.</summary>
        void Slab(RoomPlan r, WorldLayout.PlacedThing t, Target lifted, int w, int h)
        {
            string signal = "\nslab " + r.Id;
            lifted.W = w;
            lifted.H = h;
            lifted.Near = Pull;
            lifted.NeedsToo = Can.Lodestone;
            lifted.Gives = null;
            lifted.Sets = signal;
            lifted.Report = false;
            targets.Add(lifted);
            r.Rides.Add(new Ride { Bridge = true, From = new Rectangle(t.X, t.Y, w, h) }); // where it lies now
            var slabs = world.Things.Where(q => q.Room == r.Id && (q.Name == "metal" || q.Name == Magnet.Tiles) && !IsHeavy(q)).ToList();
            if (slabs[0] != t) return;
            int across = slabs.Sum(q => Math.Min(MostOf(q), Size(q.Set["w"]))), down = slabs.Sum(q => Math.Min(MostOf(q), Size(q.Set["h"])));
            Func<int, int, bool> gap = (x, y) => { var does = r.G.Tiles[y * r.G.W + x].Does; return does == PlayGround.Does.Water || does == PlayGround.Does.Hole; };
            Func<int, int, bool> bank = (x, y) => r.G.Has(x, y) && !gap(x, y) && r.G.Tiles[y * r.G.W + x].Solid == null;
            for (int y = 0; y < r.G.H; y++)
                for (int x = 0, from = 0; x < r.G.W; x++)
                    if (!gap(x, y)) from = x + 1;
                    else if (bank(x + 1, y) && bank(from - 1, y) && x + 1 - from <= across) r.Rides.Add(new Ride { Bridge = true, From = new Rectangle(from, y, x + 1 - from, 1), When = signal });
            for (int x = 0; x < r.G.W; x++)
                for (int y = 0, from = 0; y < r.G.H; y++)
                    if (!gap(x, y)) from = y + 1;
                    else if (bank(x, y + 1) && bank(x, from - 1) && y + 1 - from <= down) r.Rides.Add(new Ride { Bridge = true, From = new Rectangle(x, from, 1, y + 1 - from), When = signal });
        }

        static void Bridge(RoomPlan r, WorldLayout.PlacedThing t)
        {
            int n, w = int.TryParse(t.Set["w"], out n) ? Math.Max(1, Math.Min(6, n)) : 2, h = int.TryParse(t.Set["h"], out n) ? Math.Max(1, Math.Min(6, n)) : 2;
            var at = new Point(t.X, t.Y);
            r.Rides.Add(new Ride { Bridge = true, From = new Rectangle(at.X, at.Y, w, h) });
            foreach (var p in WorldLayout.PathOf(t.Set["path"]))
            {
                // It moves slantwise first when it goes both ways, the same distance each.
                while (at != p)
                {
                    at = new Point(at.X + Math.Sign(p.X - at.X), at.Y + Math.Sign(p.Y - at.Y));
                    r.Rides.Add(new Ride { Bridge = true, From = new Rectangle(at.X, at.Y, w, h), When = t.Set["when"] });
                }
            }
        }

        /// <summary>What a shop or a trade asks and gives.</summary>
        static void Offer(Target q, WorldLayout.Settings s)
        {
            q.Gives = s["sells"];
            q.Sets = s["sold"];
            q.Want = s["wants"];
            q.Price = Rupees(s["price"]);
            if (s["stock"] == "once") q.Once = "\tsold " + q.R + ":" + q.X + "," + q.Y;
        }

        static int Rupees(string v) { int n; return int.TryParse(v, out n) ? Math.Max(0, Math.Min(999, n)) : 0; }

        string Called(string item)
        {
            string[] names;
            return world.ItemCalled(item) ?? (WorldTables.Names.TryGetValue(item, out names) ? names[0] : item);
        }

        /// <summary>A quest: where Link hears of it, and where it ends.</summary>
        void Place(WorldLayout.Quest quest)
        {
            var s = quest.Set;
            string accepted = WorldLayout.Accepted(quest.Name), done = WorldLayout.Done(quest.Name);
            var from = Host(s["giver"]);
            if (from != null)
                targets.Add(new Target { R = from.R, X = from.X, Y = from.Y, Near = 2, Who = from.Who, When = from.When, Host = from, Quest = true, Report = false,
                    Name = "the quest \"" + quest.Name + "\"", Needs = new[] { s["when"] }, Gives = s["start"], Sets = accepted });
            var to = s["ender"] == "" ? from : Host(s["ender"]);
            var end = new Target { R = startRoom, Name = "the quest \"" + quest.Name + "\"", Quest = true, Needs = new[] { accepted, s["need"], s["need2"], s["need3"] }, Want = s["wants"], Price = Rupees(s["price"]),
                Gives = s["item"], Sets = done };
            if (to != null) { end.R = to.R; end.X = to.X; end.Y = to.Y; end.Near = 2; end.Who = to.Who; end.When = to.When; end.Host = to; }
            else if (s["ender"] == "self" || s["ender"] == "" && s["giver"] == "") { end.Enter = true; end.X = start.X; end.Y = start.Y; }
            else return; // the one who ends it isn't in the world, and the checks say so
            targets.Add(end);
        }

        Target Host(string who)
        {
            var p = who == "" ? null : world.Person(who);
            return p == null || !number.ContainsKey(p.Room) ? null : targets.FirstOrDefault(t => t.Host == null && t.Who == p.Set["id"] && t.R == number[p.Room] && t.X == p.X && t.Y == p.Y);
        }

        /// <summary>Whether a thing by this name opens the way to others.</summary>
        public static bool IsGear(string id) { return id != null && (id == "small-key" || id == "big-key" || Abilities.ContainsKey(id)); }

        public static string GearName(string id) { return id == "small-key" ? "a small key" : id == "big-key" ? "the big key" : Words(Abilities[id]); }

        static string Lower(string name) { return name.Length > 1 && char.IsLower(name[1]) ? "the " + char.ToLowerInvariant(name[0]) + name.Substring(1) : name; }

        static readonly Dictionary<string, Can> Abilities = new Dictionary<string, Can>
        {
            { "hat", Can.Climb }, { "sword", Can.Sword }, { "white-sword-1", Can.Sword | Can.Copies }, { "white-sword-2", Can.Sword | Can.Copies }, { "four-sword", Can.Sword | Can.Copies }, { "stick", Can.Stick }, { "bombs", Can.Bombs }, { "bow", Can.Bow }, { "boomerang", Can.Boomerang }, { "gust-jar", Can.GustJar },
            { "glider", Can.Glider }, { "lantern", Can.Lantern }, { "cane", Can.Cane }, { "mole-mitts", Can.MoleMitts }, { "boots", Can.Boots }, { "flippers", Can.Flippers },
            { "bracelets", Can.Bracelets }, { "rock-breaker", Can.RockBreaker }, { "shield", Can.Shield }, { "ocarina", Can.Ocarina }, { "hush-bell", Can.HushBell }, { "rime-lily", Can.RimeLily }, { "lodestone", Can.Lodestone }, { "mirror", Can.Mirror }
        };

        static readonly Can[] Single = Enumerable.Range(0, 22).Select(n => (Can)(1 << n)).ToArray();

        static readonly HashSet<string> Pickups = new HashSet<string> { "rupee-1", "rupee-5", "rupee-20", "rupee-50", "rupee-100", "rupee-200", "heart-piece", "heart-container", "breath-seed", "small-key", "big-key", "dungeon-map", "compass",
            "bottle", "bomb-bag", "quiver", "wallet", "fairy", "fairy-fountain" };

        static string Words(Can c)
        {
            switch (c)
            {
                case Can.Climb: return "the hat";
                case Can.Copies:
                case Can.Sword | Can.Copies: return "a White Sword";
                case Can.Stick: return "a stick";
                case Can.Bombs: return "bombs";
                case Can.GustJar: return "the gust jar";
                case Can.MoleMitts: return "the mole mitts";
                case Can.RockBreaker: return "the Rock Breaker skill";
                case Can.Cane: return "the Wand";
                case Can.HushBell: return "Stop";
                case Can.RimeLily: return "Chill";
                case Can.Lodestone: return "the Magnet";
                case Can.Mirror: return "the Mirror";
                case Can.Glider: return "the Windcap";
                case Can.Boots: return "the Pegasus boots";
                case Can.Bracelets: return "the power bracelets";
                default: return "the " + c.ToString().ToLowerInvariant();
            }
        }

        // ---- walking

        class State
        {
            public Can Can;
            public HashSet<string> On = new HashSet<string>();      // signals, for good
            public HashSet<string> Held = new HashSet<string>();    // signals that are only on while Link stands on a button
            public HashSet<string> Away = new HashSet<string>();    // characters that a cutscene moves away or shows, with their room
            public HashSet<string> Scenes = new HashSet<string>();  // started, with their room
            public HashSet<WorldLayout.Step> Steps = new HashSet<WorldLayout.Step>();
            public bool[] Done, Open;                               // targets, and blocks
            public Dictionary<int, int> Keys = new Dictionary<int, int>();
            public Dictionary<string, int> Pieces = new Dictionary<string, int>(); // kinstones he has
            public ushort[][] Best;                                 // stamina left at each step, by room * 3 + who. 0 is not reached
            public bool[] Been;
            public List<int> Edge = new List<int>();                // steps from which something was in the way
            public Stack<int> Next = new Stack<int>();
            public HashSet<string> Got = new HashSet<string>();     // things of the Bag. They come back, so one is as good as many
            public int Wallets, Seeds;
            public int Full { get { return Start + Seeds * SeedAdds; } } // all his stamina
            public bool AllSignals, AllKeys, AllBig, Tireless, Rich, Guess; // Guess: he has been given something that he never finds
            public List<KeyValuePair<int, int>> Drops = new List<KeyValuePair<int, int>>(); // one-way

            public State Copy()
            {
                var s = (State)MemberwiseClone();
                s.On = new HashSet<string>(On);
                s.Held = new HashSet<string>(Held);
                s.Away = new HashSet<string>(Away);
                s.Got = new HashSet<string>(Got);
                s.Scenes = new HashSet<string>(Scenes);
                s.Steps = new HashSet<WorldLayout.Step>(Steps);
                s.Done = (bool[])Done.Clone();
                s.Open = (bool[])Open.Clone();
                s.Been = (bool[])Been.Clone();
                s.Keys = new Dictionary<int, int>(Keys);
                s.Pieces = new Dictionary<string, int>(Pieces);
                s.Best = Best.Select(b => b == null ? null : (ushort[])b.Clone()).ToArray();
                s.Edge = new List<int>(Edge);
                s.Next = new Stack<int>(Next.Reverse());
                s.Drops = new List<KeyValuePair<int, int>>(Drops);
                return s;
            }

            /// <summary>The same Link and world, but he hasn't walked anywhere yet.</summary>
            public State Elsewhere()
            {
                var s = Copy();
                s.Best = new ushort[Best.Length][];
                s.Been = new bool[Been.Length];
                s.Edge.Clear();
                s.Next.Clear();
                s.Drops.Clear();
                return s;
            }

            public void Retry()
            {
                foreach (var n in Edge) Next.Push(n);
                Edge.Clear();
            }
        }

        static int Pack(int room, int who, int i, int j) { return room << 18 | who << 16 | i << 8 | j; }

        void Reach(State s, int room, int who, int i, int j, int left)
        {
            var best = s.Best[room * 3 + who];
            if (best == null) best = s.Best[room * 3 + who] = new ushort[rooms[room].Wide * rooms[room].G.H * 2];
            int at = j * rooms[room].Wide + i;
            if (best[at] >= left) return;
            best[at] = (ushort)left;
            s.Been[room] = true;
            s.Next.Push(Pack(room, who, i, j));
        }

        void Arrive(State s, Trip t, int who) { Reach(s, t.R, who, t.X * 2 + 1, t.Y * 2 + 1, s.Full); }

        bool Blocked(State s, int number)
        {
            if (s.Open[number]) return false;
            var b = blocks[number];
            if (b.Key) return true; // opened one at a time, see UseKeys
            if (b.Moves != 0) return !(s.Open[number] = (b.Moves & ~s.Can) == 0 && (b.With & s.Can) != 0 || (b.Or & s.Can) != 0);
            if (b.Boss) return !(s.Open[number] = s.AllBig || s.On.Contains(BigKey(b.R)));
            bool open = b.Opens != null && b.Opens != "" && (s.On.Contains(Key(b.Opens)) || world.IsTime(b.Opens) || (s.AllSignals && b.Opens != "\n"));
            // A gate stays open for Link while he is right in front of it, so a button there will do.
            if (!open && b.Gate && s.Held.Contains(Key(b.Opens)))
                open = targets.Any(t => t.Held && t.R == b.R && Key(t.Sets) == Key(b.Opens) && t.X >= b.X - 1 && t.Y >= b.Y - 1 && t.X <= b.X + b.W && t.Y <= b.Y + b.H);
            if (!open && !string.IsNullOrEmpty(b.Who)) open = s.Away.Contains(rooms[b.R].Id + Key(b.Who));
            return !(s.Open[number] = open);
        }

        bool Solid(State s, RoomPlan r, int px, int py, bool tiny = false)
        {
            int x = px >> 4, y = py >> 4;
            if (px < 0 || py < 0 || x >= r.G.W || y >= r.G.H) return true;
            int at = y * r.G.W + x;
            if (r.BlockAt != null && r.BlockAt[at] > 0 && Blocked(s, r.BlockAt[at] - 1)) return true;
            var rows = tiny ? r.G.Tiles[at].Tight : r.G.Tiles[at].Solid;
            if (tiny) return rows != null && (rows[py & 15] >> 15 - (px & 15) & 1) != 0; // he can't use his things then
            return rows != null && (rows[py & 15] >> 15 - (px & 15) & 1) != 0 && !r.G.Tiles[at].Free && (r.G.Tiles[at].ClearedBy & s.Can) == 0;
        }

        /// <summary>The game looks at four spots around Link.</summary>
        bool Fits(State s, RoomPlan r, int i, int j, bool tiny)
        {
            int x = i * 8, y = j * 8, b = tiny ? TinyBody : Body;
            return !Solid(s, r, x - b, y, tiny) && !Solid(s, r, x + b - 1, y, tiny) && !Solid(s, r, x, y - b, tiny) && !Solid(s, r, x, y + b - 1, tiny);
        }

        /// <summary>Link can always swim, and the flippers halve what it costs. See HackUpdateStamina in src/hackStamina.c.</summary>
        static int Swim(State s) { return (s.Can & Can.Flippers) != 0 ? FlippersStep : SwimStep; }

        /// <summary>What it takes to stand, swim or climb there: 0 on the ground, or -1 if it can't be done.</summary>
        int Cost(State s, int room, int who, int i, int j)
        {
            var r = rooms[room];
            if (!Fits(s, r, i, j, who == Tiny)) return -1;
            var t = r.G.Tiles[(j >> 1) * r.G.W + (i >> 1)];
            if ((t.Does == PlayGround.Does.Water || t.Does == PlayGround.Does.Hole) && who != Air && r.Rides.Any(q => q.Bridge && q.From.Contains(i >> 1, j >> 1) && SignalOn(s, q.When))) return 0;
            switch (t.Does)
            {
                case PlayGround.Does.Water:
                    if (startInWater && room == startRoom) return 0;
                    if (who == Big && (s.Can & Can.RimeLily) != 0) return 0; // he freezes it ahead of him, and rests on the ice. See src/hackIce.c
                    return Swim(s);
                case PlayGround.Does.Shallow: return who == Tiny ? Swim(s) : 0;
                case PlayGround.Does.Hole: return -1;
                case PlayGround.Does.Climb: return who == Big && (s.Can & Can.Climb) != 0 ? ClimbStep : -1;
                case PlayGround.Does.Ledge: return -1;
                default: return 0;
            }
        }

        void Flood(State s)
        {
            while (s.Next.Count > 0)
            {
                int n = s.Next.Pop(), room = n >> 18, who = n >> 16 & 3, i = n >> 8 & 255, j = n & 255;
                var r = rooms[room];
                int left = s.Best[room * 3 + who][j * r.Wide + i];
                bool stopped = who == Air ? Glide(s, n, room, i, j, left) : Step(s, n, room, who, i, j, left);
                if (stopped) s.Edge.Add(n);
            }
        }

        bool Step(State s, int n, int room, int who, int i, int j, int left)
        {
            var r = rooms[room];
            bool stopped = false;
            for (int d = 0; d < 4; d++)
            {
                int ni = i + DX[d], nj = j + DY[d];
                if (ni < 1 || nj < 1 || ni >= r.Wide || nj >= r.G.H * 2)
                {
                    var over = r.Edge[d] == null ? null : r.Edge[d][(d % 2 == 1 ? j : i) >> 1];
                    if (over != null) Arrive(s, over.Value, who);
                    continue;
                }
                int ax = ni * 8 + DX[d] * 6 >> 4, ay = nj * 8 + DY[d] * 6 >> 4;
                if (r.G.Has(ax, ay) && r.G.Tiles[ay * r.G.W + ax].Does == PlayGround.Does.Ledge)
                {
                    if (!Hop(s, n, room, who, ax, ay, d)) stopped = true;
                    continue;
                }
                int cost = Cost(s, room, who, ni, nj);
                if (cost == 0) Reach(s, room, who, ni, nj, s.Full);
                else if (cost > 0 && (left > cost || s.Tireless)) Reach(s, room, who, ni, nj, s.Tireless ? s.Full : left - cost);
                else
                {
                    stopped = true;
                    if (cost < 0 && who == Big && left == s.Full && (s.Can & Can.Glider) != 0 && AirFits(s, r, i, j, ni, nj)) Reach(s, room, Air, ni, nj, GlideSteps * s.Full / Start);
                }
            }
            if ((i & j & 1) != 0)
            {
                var at = new Point(i >> 1, j >> 1);
                List<Trip> trips;
                if (startInWater && room == startRoom && who == Big && r.G.Tiles[at.Y * r.G.W + at.X].Does == PlayGround.Does.Water) LeavePool(s, n, r, at.X, at.Y);
                if (r.Doors.TryGetValue(at, out trips)) foreach (var t in trips) Enter(s, n, r, t, who, false);
                if (r.OneWay.TryGetValue(at, out trips)) foreach (var t in trips) Enter(s, n, r, t, who, true);
                if (r.Rings.TryGetValue(at, out trips)) foreach (var t in trips) Arrive(s, t, Big);
                if (who == Big && left == s.Full && !r.House && !JumpEdges(s, n, room, at)) stopped = true;
            }
            if (who == Big)
                foreach (var q in r.Rides.Where(q => !q.Bridge && q.From.Contains(i >> 1, j >> 1))) Reach(s, room, who, q.To.X * 2 + 1, q.To.Y * 2 + 1, s.Full);
            foreach (var p in r.Stumps)
                if (Math.Abs(p.Key.X * 2 + 1 - i) <= p.Value && Math.Abs(p.Key.Y * 2 + 1 - j) <= p.Value) Reach(s, room, 1 - who, i, j, s.Full);
            return stopped;
        }

        /// <summary>When Link starts in water, our build lets him hop out over its rim, and never back in. See LeaveStartPool in src/hackGlider.c.</summary>
        void LeavePool(State s, int n, RoomPlan r, int x, int y)
        {
            for (int d = 0; d < 4; d++)
                for (int k = 1; k <= 3; k++)
                {
                    int tx = x + DX[d] * k, ty = y + DY[d] * k;
                    if (tx < 1 || ty < 1 || tx >= r.G.W - 1 || ty >= r.G.H - 1 || (k == 1 && (r.G.IsOpen(tx, ty) || r.G.Tiles[ty * r.G.W + tx].Does == PlayGround.Does.Water))) break;
                    if (!r.G.IsOpen(tx, ty)) continue;
                    Reach(s, startRoom, Big, tx * 2 + 1, ty * 2 + 1, s.Full);
                    s.Drops.Add(new KeyValuePair<int, int>(n, Pack(startRoom, Big, tx * 2 + 1, ty * 2 + 1)));
                    break;
                }
        }

        void Enter(State s, int n, RoomPlan from, Trip t, int who, bool oneWay)
        {
            bool house = rooms[t.R].House;
            if (house && !from.House && who != Tiny) return; // too small for him
            // Inside a tiny house he looks as large as ever, and he is tiny again outside.
            int then = house ? Big : from.House ? Tiny : who;
            Arrive(s, t, then);
            if (oneWay) s.Drops.Add(new KeyValuePair<int, int>(n, Pack(t.R, then, t.X * 2 + 1, t.Y * 2 + 1)));
        }

        /// <summary>
        /// Off every edge next to Link, and with the glider up onto low ground. Not out of water, but ice will do. A fall that kills Link with
        /// his first three hearts is no way down, unless he can open the glider. False if he needs more for one of them. See src/hackEdge.c.
        /// </summary>
        bool JumpEdges(State s, int n, int room, Point at)
        {
            var g = rooms[room].G;
            bool all = true, glider = (s.Can & Can.Glider) != 0;
            if (g.Tiles[at.Y * g.W + at.X].Does == PlayGround.Does.Water && (s.Can & Can.RimeLily) == 0) return false;
            for (int d = 0; d < 4; d++)
            {
                Point to;
                int height;
                var jump = g.EdgeAt(at.X, at.Y, d, out to, out height);
                if (jump == PlayGround.Jump.None) continue;
                if (!glider && (jump == PlayGround.Jump.Up || height >= DeadlyFall)) { all = false; continue; }
                int cost = Cost(s, room, Big, to.X * 2 + 1, to.Y * 2 + 1);
                if (cost < 0) { all = false; continue; }
                Reach(s, room, Big, to.X * 2 + 1, to.Y * 2 + 1, s.Full - cost);
                s.Drops.Add(new KeyValuePair<int, int>(n, Pack(room, Big, to.X * 2 + 1, to.Y * 2 + 1)));
            }
            return all;
        }

        /// <summary>Over a ledge, and down to the first place where Link can stand. False if he can't go that way.</summary>
        bool Hop(State s, int n, int room, int who, int x, int y, int d)
        {
            var r = rooms[room];
            var t = r.G.Tiles[y * r.G.W + x];
            bool same = (t.X != 0 && t.X == DX[d]) || (t.Y != 0 && t.Y == DY[d]), against = (t.X != 0 && t.X == -DX[d]) || (t.Y != 0 && t.Y == -DY[d]);
            if (t.Solid != null ? !same : against) return false;
            for (int k = 0; k < HopTiles; k++)
            {
                int tx = x + t.X * k, ty = y + t.Y * k;
                if (!r.G.Has(tx, ty)) return false;
                var on = r.G.Tiles[ty * r.G.W + tx];
                if (on.Does == PlayGround.Does.Ledge || on.Free || on.ClearedBy != 0) continue; // he doesn't land on a rock or a bush
                int cost = Cost(s, room, who, tx * 2 + 1, ty * 2 + 1);
                if (cost < 0 && (on.Does == PlayGround.Does.Water || on.Does == PlayGround.Does.Hole) && on.Solid == null) return false;
                if (cost < 0) continue;
                Reach(s, room, who, tx * 2 + 1, ty * 2 + 1, cost == 0 ? s.Full : s.Full - cost);
                s.Drops.Add(new KeyValuePair<int, int>(n, Pack(room, who, tx * 2 + 1, ty * 2 + 1)));
                return true;
            }
            return false;
        }

        static PlayGround.Cliff CliffAt(RoomPlan r, int i, int j) { return r.G.Tiles[(j >> 1) * r.G.W + (i >> 1)].Cliff; }

        bool AirFits(State s, RoomPlan r, int i, int j, int ni, int nj)
        {
            if (CliffAt(r, i, j) == PlayGround.Cliff.Face && nj <= j) return false; // past the edge there is only one way: down
            int x = ni * 8, y = nj * 8;
            var spots = new[] { x - Body, y, x + Body - 1, y, x, y - Body, x, y + Body - 1 };
            for (int k = 0; k < 8; k += 2)
            {
                if (!Solid(s, r, spots[k], spots[k + 1])) continue;
                if (spots[k] < 0 || spots[k + 1] < 0 || !r.G.Has(spots[k] >> 4, spots[k + 1] >> 4)) return false;
                int at = (spots[k + 1] >> 4) * r.G.W + (spots[k] >> 4);
                var c = r.G.Tiles[at].Cliff;
                if (c == PlayGround.Cliff.None || (c == PlayGround.Cliff.Face && nj <= j) || (r.BlockAt != null && r.BlockAt[at] > 0)) return false;
            }
            return true;
        }

        bool Glide(State s, int n, int room, int i, int j, int left)
        {
            var r = rooms[room];
            int cost = Cost(s, room, Big, i, j), rest = s.Tireless ? s.Full : s.Full * left / (GlideSteps * s.Full / Start); // gliding has used up some
            if (cost == 0) Reach(s, room, Big, i, j, s.Full);
            else if (cost > 0 && rest > cost) Reach(s, room, Big, i, j, rest - cost);
            bool stopped = false;
            for (int d = 0; d < 4; d++)
            {
                int ni = i + DX[d], nj = j + DY[d];
                if (ni < 1 || nj < 1 || ni >= r.Wide || nj >= r.G.H * 2) continue;
                if (!AirFits(s, r, i, j, ni, nj)) { stopped = true; continue; }
                if (r.G.ClimbsUp(ni >> 1, nj >> 1, d) && !r.G.ClimbsUp(i >> 1, j >> 1, d))
                {
                    // He glides against a wall, gets hold of it, and climbs on. See HackGlideOntoWall in src/hackEdge.c.
                    cost = Cost(s, room, Big, ni, nj);
                    if (cost > 0 && rest > cost) Reach(s, room, Big, ni, nj, rest - cost); else stopped = true;
                    continue;
                }
                bool falls = CliffAt(r, ni, nj) == PlayGround.Cliff.Face;
                if (left > 1 || falls || s.Tireless) Reach(s, room, Air, ni, nj, falls || s.Tireless ? left : left - 1);
                if (falls || CliffAt(r, i, j) == PlayGround.Cliff.Face) s.Drops.Add(new KeyValuePair<int, int>(n, Pack(room, Air, ni, nj)));
            }
            return stopped;
        }

        // ---- collecting

        bool SignalOn(State s, string signal) { return string.IsNullOrEmpty(signal) || s.AllSignals || world.IsTime(signal) || s.On.Contains(Key(signal)) || s.Held.Contains(Key(signal)); }

        bool IsNear(State s, int room, int x, int y, int w, int h, int near)
        {
            var r = rooms[room];
            for (int who = Big; who <= Tiny; who++)
            {
                var best = s.Best[room * 3 + who];
                if (best == null) continue;
                for (int j = Math.Max(1, y * 2 + 1 - near); j <= Math.Min(r.G.H * 2 - 1, (y + h) * 2 - 1 + near); j++)
                    for (int i = Math.Max(1, x * 2 + 1 - near); i <= Math.Min(r.Wide - 1, (x + w) * 2 - 1 + near); i++)
                        if (best[j * r.Wide + i] > 0) return true;
            }
            return false;
        }

        static readonly int[] Purse = { 100, 300, 500, 999 }; // what each wallet holds

        bool CanPay(State s, Target t) { return s.Rich || (t.Price <= Purse[Math.Min(s.Wallets, 3)] && (t.Want == "" || s.Got.Contains(t.Want))); }

        bool CanDo(State s, Target t)
        {
            if (!s.Been[t.R] || (t.NeedsOne != 0 && (t.NeedsOne & s.Can) == 0) || (t.NeedsToo & ~s.Can) != 0) return false;
            if (t.Cook != null && !s.Rich && !HasParts(s, t.Cook)) return false;
            if (!CanPay(s, t) || !t.Needs.All(n => SignalOn(s, n))) return false;
            if (!SignalOn(s, t.When) && !(t.Who != null && s.Away.Contains(t.Room + Key(t.Who)))) return false;
            if (!HasKinstones(s, t)) return false;
            if (t.Beaten) return rooms[t.R].Facts.Enemies;
            if (t.Enter) return true;
            if (t.FromAfar != 0 && !(t.ByChance && s.Guess) && (t.FromAfar & ~s.Can) == 0 && IsNear(s, t.R, t.X, t.Y, t.W, t.H, Pull)) return true;
            if (t.Below) return IsNear(s, t.R, t.X, t.Y + 1, 1, 1, 1);
            return IsNear(s, t.R, t.X, t.Y, t.W, t.H, t.Near);
        }

        /// <summary>Whether he has the piece that a character wants, and has found enough of them.</summary>
        bool HasKinstones(State s, Target t)
        {
            if (s.AllSignals) return true;
            if (t.Found > 0 && Kinstones(s) < t.Found) return false;
            if (t.Fuse == null) return true;
            int have;
            // The game drops all but the gold ones now and then, once he has his first piece.
            return t.Fuse.StartsWith("gold") ? s.Pieces.TryGetValue(t.Fuse, out have) && have > 0 : s.Pieces.Count > 0;
        }

        int Kinstones(State s) { return Enumerable.Range(0, targets.Count).Count(i => targets[i].Kinstone && s.Done[i]); }

        /// <summary>With the Ocarina he can fly to any wind crest that he has woken. That is a way out of places he can't walk out of.</summary>
        void Fly(State s)
        {
            if ((s.Can & Can.Ocarina) == 0 || Enumerable.Range(0, rooms.Count).All(r => s.Best[r * 3 + Big] == null)) return;
            for (int i = 0; i < targets.Count; i++)
                if (targets[i].Crest != null && s.Done[i]) Arrive(s, new Trip { R = targets[i].R, X = targets[i].Crest.Value.X, Y = targets[i].Crest.Value.Y }, Big);
        }

        void Give(State s, string item, int room)
        {
            Can can;
            if (item == null) return;
            if (item.StartsWith("kinstone-"))
            {
                int had;
                s.Pieces.TryGetValue(item.Substring(9), out had);
                s.Pieces[item.Substring(9)] = had + 1;
            }
            if (Abilities.TryGetValue(item, out can)) s.Can |= can;
            if (item == "wallet") s.Wallets++;
            if (item == "breath-seed" && s.Seeds < MostSeeds) Grow(s);
            s.Got.Add(item);
            if (item == "hat" && !GamePack.SwordFromSomeone(world)) s.Can |= Can.Sword; // the build hands it over with the hat then
            if (item == "big-key") s.On.Add(BigKey(room));
            if (item != "small-key") return;
            int ring = rooms[room].Facts.KeyRing, have;
            s.Keys.TryGetValue(ring, out have);
            s.Keys[ring] = have + 1;
        }

        /// <summary>Link gets more stamina. Wherever he was rested he now has all of it, and he sets out from there again.</summary>
        void Grow(State s)
        {
            int before = s.Full;
            s.Seeds++;
            for (int b = 0; b < s.Best.Length; b++)
            {
                if (s.Best[b] == null || b % 3 == Air) continue;
                int wide = rooms[b / 3].Wide;
                for (int at = 0; at < s.Best[b].Length; at++)
                    if (s.Best[b][at] == before) Reach(s, b / 3, b % 3, at % wide, at / wide, s.Full);
            }
        }

        /// <summary>A signal of our own: Link has the big key of this room's dungeon.</summary>
        string BigKey(int room) { return "\nbig key " + rooms[room].Facts.KeyRing; }

        void Do(State s, Target t)
        {
            Give(s, t.Gives, t.R);
            if (t.Fuse != null && s.Pieces.ContainsKey(t.Fuse) && s.Pieces[t.Fuse] > 0) s.Pieces[t.Fuse]--; // it is used up
            if (!string.IsNullOrEmpty(t.Sets)) (t.Held ? s.Held : s.On).Add(Key(t.Sets));
            if (t.Once != null) s.On.Add(Key(t.Once));
            if (!string.IsNullOrEmpty(t.Scene)) s.Scenes.Add(t.Room + Key(t.Scene));
        }

        bool Play(State s)
        {
            bool any = false;
            if (s.Scenes.Count == 0) return false;
            foreach (var c in world.Scenes)
            {
                if (!s.Scenes.Contains(c.Room + Key(c.Name)) || !SignalOn(s, c.Set["when"])) continue;
                int room = number[c.Room], to;
                foreach (var q in c.Steps)
                {
                    if (s.Steps.Contains(q) || !SignalOn(s, q.Set["when"])) continue;
                    s.Steps.Add(q);
                    any = true;
                    bool link = q.Set["who"] == "" || Key(q.Set["who"]) == "link";
                    int x, y;
                    bool place = int.TryParse(q.Set["x"], out x) & int.TryParse(q.Set["y"], out y);
                    if (q.What == "item") Give(s, q.Set["item"], room);
                    else if ((q.What == "signal" && q.Set["off"] != "1") || q.What == "ask") { if (q.Set["signal"] != "") s.On.Add(Key(q.Set["signal"])); }
                    else if (!link && (q.What == "walk" || q.What == "put" || q.What == "hide" || q.What == "show")) s.Away.Add(c.Room + Key(q.Set["who"]));
                    else if (!place) { }
                    else if (link && (q.What == "walk" || q.What == "put") && rooms[room].G.Has(x, y)) Reach(s, room, Big, x * 2 + 1, y * 2 + 1, s.Full); // nothing stops him then
                    else if (q.What == "warp" && number.TryGetValue(q.Set["room"], out to) && rooms[to].G.Has(x, y))
                    {
                        Reach(s, to, Big, x * 2 + 1, y * 2 + 1, s.Full);
                        int at = s.Best[room * 3 + Big] == null ? -1 : Array.FindIndex(s.Best[room * 3 + Big], b => b > 0);
                        if (at >= 0) s.Drops.Add(new KeyValuePair<int, int>(Pack(room, Big, at % rooms[room].Wide, at / rooms[room].Wide), Pack(to, Big, x * 2 + 1, y * 2 + 1)));
                    }
                }
            }
            return any;
        }

        /// <summary>Goes as far as Link gets. Each round, before he takes what he found, is shown to `round`.</summary>
        void Run(State s, Action<State> round = null, Action<Target> found = null, int choices = 2)
        {
            while (true)
            {
                Fly(s);
                Flood(s);
                if (round != null) round(s);
                bool any = false;
                for (int i = 0; i < targets.Count; i++)
                    if (!s.Done[i] && CanDo(s, targets[i]))
                    {
                        s.Done[i] = any = true;
                        Do(s, targets[i]);
                        if (found != null) found(targets[i]);
                    }
                any |= Play(s);
                if (!any && !UseKeys(s, round != null, choices)) return;
                s.Retry();
            }
        }

        readonly HashSet<int> wrongGates = new HashSet<int>();

        /// <summary>Opens a gate with a small key. With fewer keys than gates it looks ahead, and notes the gates that waste one.</summary>
        bool UseKeys(State s, bool tell, int choices)
        {
            foreach (var ring in blocks.Select((b, i) => i).Where(i => blocks[i].Key && !s.Open[i] && IsNear(s, blocks[i].R, blocks[i].X, blocks[i].Y, blocks[i].W, blocks[i].H, 2)).GroupBy(i => rooms[blocks[i].R].Facts.KeyRing))
            {
                int have, pick = ring.First();
                s.Keys.TryGetValue(ring.Key, out have);
                if (have == 0 && !s.AllKeys) continue;
                if (!s.AllKeys && have < ring.Count() && choices > 0)
                {
                    int most = -1;
                    var got = new Dictionary<int, int>();
                    foreach (var i in ring.Take(6))
                    {
                        var t = s.Copy();
                        t.Open[i] = true;
                        t.Keys[ring.Key]--;
                        t.Retry();
                        Run(t, null, null, choices - 1);
                        got[i] = t.Done.Count(d => d) * 1000 + t.Been.Count(b => b);
                        if (got[i] > most) { most = got[i]; pick = i; }
                    }
                    if (tell) foreach (var i in got.Where(g => g.Value < most)) wrongGates.Add(i.Key);
                }
                s.Open[pick] = true;
                if (!s.AllKeys) s.Keys[ring.Key] = have - 1;
                return true;
            }
            return false;
        }

        // ---- what it found

        void Walk()
        {
            var s = new State { Done = new bool[targets.Count], Open = new bool[blocks.Count], Been = new bool[rooms.Count], Best = new ushort[rooms.Count * 3][] };
            if (world.CapRoom == null || !number.ContainsKey(world.CapId)) Give(s, "hat", startRoom); // he starts with it on
            Reach(s, startRoom, Big, start.X * 2 + 1, start.Y * 2 + 1, s.Full);
            var rounds = new List<State>();
            var trail = new List<Target>();
            Run(s, r => { if (r.Drops.Count > 0) rounds.Add(r.Copy()); }, trail.Add);
            end = s;
            Missing(s);
            Stuck(rounds);
            foreach (var i in wrongGates)
                Tell(rooms[blocks[i].R].Id, blocks[i].X, blocks[i].Y, "Link can use up a small key on this gate in " + Name(blocks[i].R) + " and then lack it for another one. Add a key, or make this gate come later.");
            var gear = trail.Where(t => t.Gives != null && (Abilities.ContainsKey(t.Gives) || t.Gives == "small-key" || t.Gives == "big-key")).ToList();
            int n = 0;
            int all = targets.Count(t => t.Kinstone);
            if (all > 0) Notes.Add(new Note { Room = world.StartId, X = start.X, Y = start.Y, Text = "Link can find " + Kinstones(s) + " of the " + all + (all == 1 ? " kinstone." : " kinstones.") });
            var crest = targets.FirstOrDefault(t => t.Crest != null);
            if (crest != null && (s.Can & Can.Ocarina) == 0) Tell(crest.Room, crest.X, crest.Y, "There is a wind crest in " + Name(crest.R) + ", but Link never gets the ocarina to fly with.");
            var stone = world.Things.FirstOrDefault(t => t.Name == "drift-stone" && number.ContainsKey(t.Room));
            if (stone != null && (s.Can & Can.HushBell) == 0) Tell(stone.Room, stone.X, stone.Y, "There is a drift stone in " + Name(number[stone.Room]) + ", but Link never gets Stop to move it with.");
            var iron = world.Things.FirstOrDefault(t => (Magnet.IsMade(t.Name) || Holds(t)) && number.ContainsKey(t.Room));
            if (iron != null && (s.Can & Can.Lodestone) == 0) Tell(iron.Room, iron.X, iron.Y, "There is something " + (iron.Name == "metal" ? "metal" : "for the Magnet") + " in " + Name(number[iron.Room]) + ", but Link never gets the Magnet to lift it with.");
            foreach (var t in gear) Notes.Add(new Note { Room = t.Room, X = t.X, Y = t.Y, Text = "Found " + (++n) + ": " + What(t) + ", in " + Name(t.R) });
        }

        string Name(int r) { return nameOf(world.Find(rooms[r].Id)); }

        void Tell(string room, int x, int y, string text) { Notes.Add(new Note { Room = room, X = x, Y = y, Text = text, Problem = true }); }

        static string What(Target t)
        {
            string gift = IsGear(t.Gives) ? GearName(t.Gives) : t.Name;
            return gift == t.Name ? gift : t.Name == "a chest" ? gift + " (in a chest)" : gift + " from " + t.Name;
        }

        class Reason { public Can Needs; public bool Either, Signals, Keys, Big, Far, Pay; } // Either: one of them is enough

        /// <summary>Tells what Link never gets to, and what he would need for it.</summary>
        void Missing(State s)
        {
            var left = Enumerable.Range(0, targets.Count).Where(i => !s.Done[i] && targets[i].Report)
                .Where(i => targets[i].Host == null || IsGear(targets[i].Gives) || s.Done[targets.IndexOf(targets[i].Host)]).ToList(); // someone out of reach is one note
            var never = Enumerable.Range(0, rooms.Count).Where(r => !s.Been[r]).ToList();
            if (left.Count == 0 && never.Count == 0) return;
            var why = new Dictionary<int, Reason>(); // targets, and rooms after them
            Func<IEnumerable<int>> open = () => left.Concat(never.Select(r => targets.Count + r)).Where(k => !why.ContainsKey(k));
            Func<State, int, bool> has = (t, k) => k < targets.Count ? t.Done[k] : t.Been[k - targets.Count];
            bool rich = false, big = false;
            Func<Can, bool, bool, State> with = (can, signals, keys) =>
            {
                var t = s.Copy();
                t.Guess = (s.Can & Can.Lodestone) == 0;
                t.Can |= can;
                t.AllSignals = signals;
                t.AllKeys = keys;
                t.Rich = rich;
                t.AllBig = big;
                t.Retry();
                Run(t, null, null, 0);
                return t;
            };
            var lacks = Single.Where(c => (s.Can & c) == 0).ToList();
            var all = open().ToList();
            foreach (var c in lacks)
            {
                var t = with(c, false, false);
                foreach (var k in all.Where(k => has(t, k)))
                    if (why.ContainsKey(k)) { why[k].Needs |= c; why[k].Either = true; }
                    else why[k] = new Reason { Needs = c };
            }
            if (open().Any())
            {
                var t = with(0, false, true);
                foreach (var k in open().Where(k => has(t, k)).ToList()) why[k] = new Reason { Keys = true };
                big = true;
                t = with(0, false, false);
                foreach (var k in open().Where(k => has(t, k)).ToList()) why[k] = new Reason { Big = true };
                big = false;
                t = s.Copy();
                t.Rich = true;
                t.Retry();
                Run(t, null, null, 0);
                foreach (var k in open().Where(k => has(t, k)).ToList()) why[k] = new Reason { Pay = true };
                t = with(0, true, false);
                foreach (var k in open().Where(k => has(t, k)).ToList()) why[k] = new Reason { Signals = true };
                t = s.Copy();
                t.Tireless = true;
                t.Retry();
                Run(t, null, null, 0);
                foreach (var k in open().Where(k => has(t, k)).ToList()) why[k] = new Reason { Far = true };
            }
            if (open().Any())
            {
                rich = big = true;
                var t = with(Can.All, true, true);
                // Several things at once: leave out one after another, and keep what makes a difference.
                while (open().Any(k => has(t, k)))
                {
                    int k = open().First(q => has(t, q));
                    var need = new Reason { Needs = Can.All & ~s.Can, Signals = true, Keys = true };
                    rich = false;
                    rich = need.Pay = !has(with(need.Needs, true, true), k);
                    big = false;
                    big = need.Big = !has(with(need.Needs, true, true), k);
                    if (has(with(need.Needs, false, true), k)) need.Signals = false;
                    if (has(with(need.Needs, need.Signals, false), k)) need.Keys = false;
                    foreach (var c in lacks) if (has(with(need.Needs & ~c, need.Signals, need.Keys), k)) need.Needs &= ~c;
                    var enough = with(need.Needs, need.Signals, need.Keys);
                    foreach (var q in open().Where(q => has(enough, q)).ToList()) why[q] = need;
                    if (!why.ContainsKey(k)) why[k] = need;
                    rich = big = true;
                }
            }
            Func<int, string> because = k =>
            {
                Reason y;
                if (k < targets.Count && s.Been[targets[k].R] && !HasKinstones(s, targets[k]) && IsNear(s, targets[k].R, targets[k].X, targets[k].Y, 1, 1, 2))
                    return targets[k].Fuse != null ? "he never has the kinstone \"" + targets[k].Fuse.Replace('-', ' ') + "\"."
                        : "that takes " + targets[k].Found + " kinstones, and he finds " + (Kinstones(s) == 0 ? "none" : "only " + Kinstones(s)) + ".";
                return why.TryGetValue(k, out y) ? Because(s, y, k < targets.Count ? targets[k] : null) : "nothing leads there.";
            };
            foreach (var i in left.Where(i => s.Been[targets[i].R]).OrderBy(i => targets[i].Gives != null && Abilities.ContainsKey(targets[i].Gives) ? 0 : 1))
                Tell(targets[i].Room, targets[i].X, targets[i].Y, (targets[i].Quest ? "Link can't finish " : "Link can't get to ") + What(targets[i]) + " in " + Name(targets[i].R) + ": " + because(i));
            // A room that he never gets into is one note, with what waits inside.
            var busy = never.Where(r => rooms[r].Facts.Drawn || left.Any(i => targets[i].R == r)).ToList();
            foreach (var r in busy)
            {
                var inside = left.Where(i => targets[i].R == r).Select(i => What(targets[i])).ToList();
                var middle = rooms[r].G;
                Tell(rooms[r].Id, middle.W / 2, middle.H / 2, "Link can't get into " + Name(r) + ": " + because(targets.Count + r)
                    + (inside.Count == 0 ? "" : " Inside: " + string.Join(", ", inside.Take(4)) + (inside.Count > 4 ? " and " + (inside.Count - 4) + " more." : ".")));
            }
            foreach (var g in never.Except(busy).GroupBy(r => because(targets.Count + r)))
            {
                var first = rooms[g.First()];
                Notes.Add(new Note { Room = first.Id, X = first.G.W / 2, Y = first.G.H / 2, Text = g.Count() == 1
                    ? "Link can't get into " + Name(g.First()) + ", a room you haven't changed: " + g.Key
                    : "Link can't get into " + g.Count() + " rooms you haven't changed, such as " + Name(g.First()) + ": " + g.Key });
            }
        }

        static string List(List<string> parts, string last) { return parts.Count < 2 ? string.Concat(parts) : string.Join(", ", parts.Take(parts.Count - 1)) + " " + last + " " + parts.Last(); }

        /// <summary>Whether a big key fits a boss door that is still shut.</summary>
        bool FitsDoor(Target key, State s) { return blocks.Where((b, i) => b.Boss && !s.Open[i]).Any(b => rooms[b.R].Facts.KeyRing == rooms[key.R].Facts.KeyRing); }

        string Because(State s, Reason y, Target what)
        {
            if (y.Far) return "it is too far for his stamina.";
            if (y.Pay && y.Needs == 0 && !y.Signals && !y.Keys && !y.Big)
            {
                // Himself, or something else that is in the way of it.
                bool own = what != null && !CanPay(s, what);
                var t = own ? what : targets.Where((q, i) => !s.Done[i] && !CanPay(s, q)).FirstOrDefault();
                if (t == null) return "he can't pay for it.";
                string pay = t.Price > Purse[Math.Min(s.Wallets, 3)] ? "it costs " + t.Price + " rupees, and his wallet holds " + Purse[Math.Min(s.Wallets, 3)] : "it takes " + Called(t.Want) + ", and he can't get any";
                return own ? pay + "." : "it waits for " + t.Name + ", and there " + pay + ".";
            }
            var parts = Single.Where(c => (y.Needs & c) != 0).Select(Words).ToList();
            if (y.Keys) parts.Add("a small key");
            if (y.Big) parts.Add("the big key");
            if (y.Pay) parts.Add("something to pay with");
            string text = parts.Count == 0 ? "" : "he needs " + List(parts, y.Either ? "or" : "and");
            if (y.Signals) text = (text == "" ? "it waits" : text + ", and it waits") + " for a signal that he can't turn on";
            if (!y.Signals && (y.Either || parts.Count == 1))
            {
                var where = Enumerable.Range(0, targets.Count).Where(i => !s.Done[i] && targets[i].Gives != null).Select(i => targets[i])
                    .FirstOrDefault(t => y.Keys ? t.Gives == "small-key" : y.Big ? t.Gives == "big-key" && FitsDoor(t, s) : Abilities.ContainsKey(t.Gives) && (Abilities[t.Gives] & y.Needs) != 0);
                text += where != null ? (y.Either ? ", and " + Words(Abilities[where.Gives]) + (Words(Abilities[where.Gives]) == "bombs" ? " are" : " is") : ", and that is") + " out of reach too, in " + Name(where.R)
                    : y.Keys ? ", and there is none left for it" : y.Big ? ", and that isn't anywhere in this dungeon" : y.Either ? ", and your world has none of them" : ", and that isn't anywhere in your world";
            }
            return text + ".";
        }

        const int MostTries = 24;

        /// <summary>Looks for places that Link can drop into, but not leave with what he has by then.</summary>
        void Stuck(List<State> rounds)
        {
            var told = new List<State>();
            int tries = 0;
            foreach (var s in rounds)
            {
                foreach (var pit in DeadEnds(s))
                {
                    int room = pit >> 18, who = pit >> 16 & 3, i = pit >> 8 & 255, j = pit & 255;
                    if (told.Any(o => o.Best[room * 3 + who] != null && o.Best[room * 3 + who][j * rooms[room].Wide + i] > 0) || ++tries > MostTries) continue; // the same pit
                    var t = s.Elsewhere();
                    foreach (var c in world.Scenes.Where(c => c.Set["again"] == "1")) // these play each time, so they can take him along again
                    {
                        t.Scenes.Remove(c.Room + Key(c.Name));
                        t.Steps.ExceptWith(c.Steps);
                        for (int k = 0; k < targets.Count; k++) if (targets[k].Room == c.Room && !string.IsNullOrEmpty(targets[k].Scene) && Key(targets[k].Scene) == Key(c.Name)) t.Done[k] = false;
                    }
                    Reach(t, room, who, i, j, t.Full);
                    Run(t, null, null, 0);
                    if (Enumerable.Range(0, t.Best.Length).All(b => b % 3 == Air || t.Best[b] == null)) continue; // he never lands
                    if (OnlySwims(t)) continue; // once he is tired, the game puts him back on the shore that he left
                    var lost = Enumerable.Range(0, targets.Count).Where(k => end.Done[k] && !s.Done[k] && !t.Done[k] && targets[k].Report).ToList();
                    int been = t.Been.Count(b => b), all = end.Been.Count(b => b);
                    if (lost.Count == 0 && (been > 1 || all == 1) && been * 2 >= all && Steps(t) * 4 >= Steps(end)) continue;
                    told.Add(t);
                    Tell(rooms[room].Id, i >> 1, j >> 1, (who == Tiny ? "Tiny Link" : "Link") + " can get stuck in " + Name(room) + ", at column " + ((i >> 1) + 1) + ", row " + ((j >> 1) + 1) + ": he can get in there, but not out again" + (who == Tiny ? " or back to his own size" : "")
                        + (lost.Count == 0 ? "." : ", and then he never gets " + What(targets[lost[0]]) + (lost.Count == 1 ? "." : lost.Count == 2 ? " and 1 more thing." : " and " + (lost.Count - 1) + " more things.")));
                }
            }
        }

        bool OnlySwims(State t)
        {
            for (int b = 0; b < t.Best.Length; b++)
            {
                if (t.Best[b] == null || b % 3 == Air) continue;
                var g = rooms[b / 3].G;
                for (int at = 0; at < t.Best[b].Length; at++)
                    if (t.Best[b][at] > 0 && g.Tiles[(at / (g.W * 2) >> 1) * g.W + (at % (g.W * 2) >> 1)].Does != PlayGround.Does.Water) return false;
            }
            return true;
        }

        static long Steps(State s) { return s.Best.Where(b => b != null).Sum(b => (long)b.Count(v => v > 0)); }

        /// <summary>A place in each part of the world that has a way in and no way out.</summary>
        List<int> DeadEnds(State s)
        {
            // First the parts where Link can go back the way he came.
            var part = new int[s.Best.Length][];
            var stack = new Stack<int>();
            int count = 0;
            for (int b = 0; b < s.Best.Length; b++)
            {
                if (s.Best[b] == null) continue;
                for (int at = 0; at < s.Best[b].Length; at++)
                {
                    if (s.Best[b][at] == 0 || (part[b] != null && part[b][at] != 0)) continue;
                    count++;
                    int wide = rooms[b / 3].Wide;
                    Mark(s, part, stack, Pack(b / 3, b % 3, at % wide, at / wide), count);
                    while (stack.Count > 0) Spread(s, part, stack, stack.Pop(), count);
                }
            }
            // Then the drops between the parts.
            Func<int, int> partOf = n => { var p = part[(n >> 18) * 3 + (n >> 16 & 3)]; return p == null ? 0 : p[(n & 255) * rooms[n >> 18].Wide + (n >> 8 & 255)]; };
            var outs = new Dictionary<int, HashSet<int>>();
            var into = new Dictionary<int, int>();
            foreach (var d in s.Drops)
            {
                int a = partOf(d.Key), b = partOf(d.Value);
                if (a == b || a == 0 || b == 0) continue;
                HashSet<int> set;
                if (!outs.TryGetValue(a, out set)) outs[a] = set = new HashSet<int>();
                set.Add(b);
                if (!into.ContainsKey(b)) into[b] = d.Value;
            }
            if (into.Count == 0) return new List<int>();
            // A part is a dead end if everything that it leads to leads back to it.
            Func<int, HashSet<int>> leads = from =>
            {
                var seen = new HashSet<int> { from };
                var todo = new Stack<int>(seen);
                while (todo.Count > 0) { HashSet<int> set; if (outs.TryGetValue(todo.Pop(), out set)) foreach (var o in set) if (seen.Add(o)) todo.Push(o); }
                return seen;
            };
            var ends = new List<int>();
            var known = new HashSet<int>();
            var parts = new HashSet<int>(into.Keys.Concat(outs.Keys));
            var reach = parts.ToDictionary(p => p, p => leads(p));
            foreach (var p in parts.OrderBy(p => p))
            {
                if (known.Contains(p) || !reach[p].All(o => reach[o].Contains(p))) continue;
                known.UnionWith(reach[p]);
                foreach (var o in reach[p]) if (into.ContainsKey(o)) { ends.Add(into[o]); break; }
            }
            return ends;
        }

        void Mark(State s, int[][] part, Stack<int> stack, int n, int count)
        {
            int b = (n >> 18) * 3 + (n >> 16 & 3), at = (n & 255) * rooms[n >> 18].Wide + (n >> 8 & 255);
            if (s.Best[b] == null || s.Best[b][at] == 0) return;
            if (part[b] == null) part[b] = new int[s.Best[b].Length];
            if (part[b][at] != 0) return;
            part[b][at] = count;
            stack.Push(n);
        }

        void Spread(State s, int[][] part, Stack<int> stack, int n, int count)
        {
            int room = n >> 18, who = n >> 16 & 3, i = n >> 8 & 255, j = n & 255;
            var r = rooms[room];
            bool face = CliffAt(r, i, j) == PlayGround.Cliff.Face;
            for (int d = 0; d < 4; d++)
            {
                int ni = i + DX[d], nj = j + DY[d];
                if (ni >= 1 && nj >= 1 && ni < r.Wide && nj < r.G.H * 2)
                {
                    if (who != Air || (!face && CliffAt(r, ni, nj) != PlayGround.Cliff.Face)) Mark(s, part, stack, Pack(room, who, ni, nj), count);
                    continue;
                }
                var over = who == Air || r.Edge[d] == null ? null : r.Edge[d][(d % 2 == 1 ? j : i) >> 1];
                if (over != null) Mark(s, part, stack, Pack(over.Value.R, who, over.Value.X * 2 + 1, over.Value.Y * 2 + 1), count);
            }
            if (who == Air) { if (!face) Mark(s, part, stack, Pack(room, Big, i, j), count); return; }
            if (who == Big && !face) Mark(s, part, stack, Pack(room, Air, i, j), count);
            foreach (var p in r.Stumps)
                if (Math.Abs(p.Key.X * 2 + 1 - i) <= p.Value && Math.Abs(p.Key.Y * 2 + 1 - j) <= p.Value) Mark(s, part, stack, Pack(room, 1 - who, i, j), count);
            if ((i & j & 1) == 0) return;
            List<Trip> trips;
            if (r.Doors.TryGetValue(new Point(i >> 1, j >> 1), out trips))
                foreach (var t in trips)
                    if (r.House || !rooms[t.R].House || who == Tiny) Mark(s, part, stack, Pack(t.R, rooms[t.R].House ? Big : r.House ? Tiny : who, t.X * 2 + 1, t.Y * 2 + 1), count);
            if (r.Rings.TryGetValue(new Point(i >> 1, j >> 1), out trips))
                foreach (var t in trips) Mark(s, part, stack, Pack(t.R, Big, t.X * 2 + 1, t.Y * 2 + 1), count);
        }

        /// <summary>The open tiles of a room that Link never gets to. Null if the room was not looked at.</summary>
        public List<Point> OutOfReach(string id)
        {
            int r;
            if (end == null || !number.TryGetValue(id, out r)) return null;
            var g = rooms[r].G;
            var found = new List<Point>();
            for (int y = 0; y < g.H; y++)
                for (int x = 0; x < g.W; x++)
                    if (g.IsOpen(x, y) && !IsNear(end, r, x, y, 1, 1, 0)) found.Add(new Point(x, y));
            return found;
        }

        public int RoomsReached { get { return end == null ? 0 : end.Been.Count(b => b); } }
        public int RoomCount { get { return rooms.Count; } }
        public List<string> Reached { get { return end == null ? new List<string>() : rooms.Where((r, i) => end.Been[i]).Select(r => r.Id).ToList(); } }
    }
}
