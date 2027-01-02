using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace MinishMaker.Core
{
    /// <summary>
    /// How the rooms of a project fit together: where each one sits, which region it belongs to and which
    /// touching edges are closed. All positions are in tiles. Saved as World.txt in the project folder.
    /// </summary>
    public class WorldLayout
    {
        public const string FileName = "World.txt";

        public class PlacedRoom
        {
            public int Area, Room, X, Y, W, H;
            public string Region = "";
            string id;
            public string Id { get { return id ?? (id = Area.ToString("X2") + "-" + Room.ToString("X2")); } }
            public Rectangle Bounds { get { return new Rectangle(X, Y, W, H); } }
        }

        public class Region
        {
            public string Name;
            public Color Color;
        }

        public class Marker
        {
            public int X, Y;
            public string Text;
        }

        /// <summary>A spot that takes Link somewhere else, such as a cave mouth. Positions are tiles inside each room.</summary>
        public class Door
        {
            public string From, To;
            public int FromX, FromY, ToX, ToY;
            public bool TwoWay = true;
            public bool Ring; // a beam ring: Link stands still in it and a beam of light carries him over
            public int Phase, ToPhase; // the only phase of its room that each end is in, or 0 to go by the ground
        }

        /// <summary>An enemy or object in a room. The name is an id from Things.cs.</summary>
        public class PlacedThing
        {
            public string Room, Name;
            public int X, Y; // tiles inside the room
            public Settings Set = new Settings();
        }

        /// <summary>What was filled in for a thing, a room, a cutscene or a step. Something that was never filled in reads as empty.</summary>
        public class Settings
        {
            readonly SortedDictionary<string, string> values = new SortedDictionary<string, string>(StringComparer.Ordinal);

            public string this[string key]
            {
                get { string v; return values.TryGetValue(key, out v) ? v : ""; }
                set { if (string.IsNullOrEmpty(value)) values.Remove(key); else values[key] = value; }
            }

            public bool Any { get { return values.Count > 0; } }
            public List<string> Keys { get { return values.Keys.ToList(); } }
            public Settings Copy() { return Read(ToString().Split('|')); }

            /// <summary>"|key=value" for each one. In a value, \n is a new line, \p is | and \\ is \.</summary>
            public override string ToString()
            {
                return string.Concat(values.Select(v => "|" + v.Key + "=" + v.Value.Replace("\r", "").Replace("\\", "\\\\").Replace("\n", "\\n").Replace("|", "\\p")));
            }

            public static Settings Read(IEnumerable<string> parts)
            {
                var s = new Settings();
                foreach (var p in parts)
                {
                    int at = p.IndexOf('=');
                    if (at < 1) continue;
                    var text = new StringBuilder();
                    for (int i = at + 1; i < p.Length; i++)
                        if (p[i] != '\\' || i + 1 == p.Length) text.Append(p[i]);
                        else { i++; text.Append(p[i] == 'n' ? '\n' : p[i] == 'p' ? '|' : p[i]); }
                    s[p.Substring(0, at)] = text.ToString();
                }
                return s;
            }
        }

        public class Step
        {
            public string What;
            public Settings Set = new Settings();
        }

        public class Scene
        {
            public string Name, Room;
            public Settings Set = new Settings();
            public List<Step> Steps = new List<Step>();
        }

        /// <summary>A quest for the Quests page. The settings are explained in tools/hack/trade.py of the game's source.</summary>
        public class Quest
        {
            public string Name;
            public Settings Set = new Settings();
        }

        /// <summary>
        /// A food, material or other thing on the Items page. The key is bag-7 to bag-44 for one of our own, or the name of a ready-made one that was changed. Everything that uses
        /// the item names that key, so its name can change freely. The settings are explained in tools/hack/items.py of the game's source.
        /// </summary>
        public class Item
        {
            public string Key;
            public Settings Set = new Settings();
            public string Name { get { return WorldStory.ItemName(Key, Set); } }
            public bool Own { get { return Key.StartsWith("bag-"); } }
        }

        public const int FirstItem = 7, LastItem = 44;

        /// <summary>The number of a key that can have an item line, or 0. The Stick has none, because it is a weapon.</summary>
        public static int ItemNumber(string key)
        {
            int n;
            if (GamePack.Bag.TryGetValue(key, out n)) return n;
            return key.StartsWith("bag-") && int.TryParse(key.Substring(4), NumberStyles.None, CultureInfo.InvariantCulture, out n) && n >= FirstItem && n <= LastItem && key == "bag-" + n ? n : 0;
        }

        /// <summary>Whether this is a picture of 16 by 16 digits.</summary>
        public static bool IsPicture(string pixels) { return pixels.Length == 256 && pixels.All(c => c >= '0' && c <= '9' || c >= 'a' && c <= 'f' || c >= 'A' && c <= 'F'); }

        public static readonly string[] RecipeParts = { "a", "b", "c", "d" };

        /// <summary>The item with this key as it is in this world, or null when it is a ready-made one that nobody changed.</summary>
        public Item ItemOf(string key) { return Items.FirstOrDefault(i => i.Key == key); }

        /// <summary>What a thing on the Items page is called in this world, or null if there is no such thing.</summary>
        public string ItemCalled(string key)
        {
            string[] ready;
            var item = ItemOf(key);
            return item != null ? item.Name : GamePack.Ready.TryGetValue(key, out ready) ? ready[0] : null;
        }

        public bool IsFood(string key)
        {
            var item = ItemOf(key);
            return WorldStory.IsFood(key, item == null ? new Settings() : item.Set);
        }

        /// <summary>A key for a new item, or null when there is no room for more. Old numbers come back last, because saves count by them.</summary>
        public string FreeItem()
        {
            var taken = new HashSet<int>(Items.Where(i => i.Own).Select(i => ItemNumber(i.Key)));
            int next = taken.DefaultIfEmpty(FirstItem - 1).Max() + 1;
            if (next > LastItem) next = Enumerable.Range(FirstItem, LastItem - FirstItem + 1).FirstOrDefault(n => !taken.Contains(n));
            return next == 0 ? null : "bag-" + next;
        }

        /// <summary>Where a thing on the Items page is used: the settings and the key in them.</summary>
        public IEnumerable<KeyValuePair<Settings, string>> UsesOf(string key)
        {
            return Things.Select(t => t.Set).Concat(Scenes.SelectMany(s => s.Steps).Select(q => q.Set)).Concat(Quests.Select(q => q.Set)).SelectMany(s => new[] { "item", "sells", "wants", "start" }.Select(k => new KeyValuePair<Settings, string>(s, k)))
                .Concat(Recipes.SelectMany(s => RecipeParts.Concat(new[] { "makes" }).Select(k => new KeyValuePair<Settings, string>(s, k)))).Where(u => u.Key[u.Value] == key);
        }

        /// <summary>The signals that a quest turns on by itself.</summary>
        public static string Accepted(string quest) { return quest + " (accepted)"; }
        public static string Done(string quest) { return quest + " (done)"; }

        /// <summary>Whether a character sells or trades something.</summary>
        public static bool Trades(Settings s) { return s["sells"] != "" || s["price"] != "" || s["wants"] != ""; }

        /// <summary>A stretch where two rooms touch. Side is seen from A: E means B is to the right, S means B is below.</summary>
        public class Joint
        {
            public PlacedRoom A, B;
            public char Side;
            public int From, To; // along the edge, in world tiles; To is not included
            public bool Closed;
            public int Length { get { return To - From; } }
            public Point Start { get { return Side == 'E' ? new Point(B.X, From) : new Point(From, B.Y); } }
            public Point End { get { return Side == 'E' ? new Point(B.X, To) : new Point(To, B.Y); } }
        }

        public List<PlacedRoom> Rooms = new List<PlacedRoom>();
        public List<Region> Regions = new List<Region>();
        public List<Marker> Markers = new List<Marker>();
        public List<Door> Doors = new List<Door>();
        public List<PlacedThing> Things = new List<PlacedThing>();
        /// <summary>Whether someone drew in a room, by its id. It is not saved here: it looks at the project that is open, unless told otherwise.</summary>
        public Func<string, bool> IsDrawn = room => Project.Instance != null && new[] { DataType.bg1Data, DataType.bg2Data, DataType.roomMetaData }
            .Any(t => Project.Instance.IsChanged(Convert.ToInt32(room.Substring(0, 2), 16), Convert.ToInt32(room.Substring(3), 16), t));

        /// <summary>Music, light and so on, by room.</summary>
        public SortedDictionary<string, Settings> Setups = new SortedDictionary<string, Settings>(StringComparer.Ordinal);
        public List<Scene> Scenes = new List<Scene>();
        /// <summary>What the chests and bombable walls of the rooms do once they are open, by "room|x|y": sets (the signal it turns on). For a wall it is the
        /// middle tile. Things that were placed have that setting themselves.</summary>
        public SortedDictionary<string, Settings> Opened = new SortedDictionary<string, Settings>(StringComparer.Ordinal);

        static string OpenedKey(string room, int x, int y) { return string.Format(CultureInfo.InvariantCulture, "{0}|{1}|{2}", room, x, y); }

        /// <summary>The signal that the chest or bombable wall on this tile turns on, or "".</summary>
        public string OpenedAt(string room, int x, int y)
        {
            Settings s;
            return Opened.TryGetValue(OpenedKey(room, x, y), out s) ? s["sets"] : "";
        }

        public void SetOpened(string room, int x, int y, string signal)
        {
            var key = OpenedKey(room, x, y);
            if (signal == "") { Opened.Remove(key); return; }
            if (!Opened.ContainsKey(key)) Opened[key] = new Settings();
            Opened[key]["sets"] = signal;
        }

        /// <summary>The names of the chest groups that were made, see ChestGroups.cs.</summary>
        public List<string> ChestGroups = new List<string>();

        /// <summary>The other drawings of a room, by their number from 2 on: when (the signal that turns it on) and wait (1 if it only changes once
        /// Link comes back). The highest one that is on shows. The tiles are in the folder of the room, see PhaseDataChange.</summary>
        public SortedDictionary<string, SortedDictionary<int, Settings>> Phases = new SortedDictionary<string, SortedDictionary<int, Settings>>(StringComparer.Ordinal);
        public const int MostPhases = 8;

        /// <summary>The numbers of a room's phases, 1 for its own drawing included.</summary>
        public List<int> PhasesOf(string room)
        {
            SortedDictionary<int, Settings> found;
            return new[] { 1 }.Concat(Phases.TryGetValue(room, out found) ? found.Keys : Enumerable.Empty<int>()).ToList();
        }

        /// <summary>The settings of one of a room's phases, or null.</summary>
        public Settings PhaseOf(string room, int phase)
        {
            SortedDictionary<int, Settings> found;
            Settings s;
            return Phases.TryGetValue(room, out found) && found.TryGetValue(phase, out s) ? s : null;
        }

        public Settings AddPhase(string room, int phase)
        {
            SortedDictionary<int, Settings> found;
            if (!Phases.TryGetValue(room, out found)) Phases[room] = found = new SortedDictionary<int, Settings>();
            return found[phase] = new Settings();
        }

        /// <summary>Takes a phase away, and with it what was only there in that phase. How many things and ends of entrances that were.</summary>
        public int RemovePhase(string room, int phase)
        {
            SortedDictionary<int, Settings> found;
            if (!Phases.TryGetValue(room, out found) || !found.Remove(phase)) return 0;
            if (found.Count == 0) Phases.Remove(room);
            int gone = Things.RemoveAll(t => t.Room == room && t.Set["phase"] == phase.ToString(CultureInfo.InvariantCulture));
            gone += Doors.RemoveAll(d => d.From == room && d.Phase == phase || d.To == room && d.ToPhase == phase);
            if (found.Count > 0) return gone;
            foreach (var t in Things.Where(t => t.Room == room)) t.Set["phase"] = "";
            foreach (var d in Doors.Where(d => d.From == room)) d.Phase = 0;
            foreach (var d in Doors.Where(d => d.To == room)) d.ToPhase = 0;
            return gone;
        }

        /// <summary>Day and night: minutes (how long a day takes, 0 for no night) and start (when a new game starts, such as 07:00).</summary>
        public Settings Time = new Settings();
        /// <summary>Signals that are on at that time of day. The numbers match include/hackTime.h of the game's source.</summary>
        public static readonly Dictionary<string, int> Times = new Dictionary<string, int> { { "day", 1 }, { "night", 2 }, { "dusk", 3 }, { "dawn", 4 } };
        public const int UsualDay = 24, UsualStart = 7 * 60;
        public int DayMinutes { get { int n; return int.TryParse(Time["minutes"], NumberStyles.None, CultureInfo.InvariantCulture, out n) ? Math.Min(240, n) : UsualDay; } }
        public bool HasTime { get { return DayMinutes > 0; } }
        /// <summary>When a new game starts, in minutes after midnight.</summary>
        public int DayStart
        {
            get
            {
                var p = Time["start"].Split(':');
                int h, m;
                return p.Length == 2 && int.TryParse(p[0], out h) && int.TryParse(p[1], out m) && h >= 0 && h < 24 && m >= 0 && m < 60 ? h * 60 + m : UsualStart;
            }
        }
        /// <summary>Whether this signal is a time of day, which the clock turns on.</summary>
        public bool IsTime(string signal) { return HasTime && Times.ContainsKey(Same(signal)); }
        public List<Quest> Quests = new List<Quest>();
        public List<Item> Items = new List<Item>();
        public List<Settings> Recipes = new List<Settings>();
        /// <summary>The pictures of the game that were drawn over, by key: a digit for each pixel. See Sprites.cs.</summary>
        public SortedDictionary<string, string> Sprites = new SortedDictionary<string, string>(StringComparer.Ordinal);
        /// <summary>Link's outfits. See Outfits.cs.</summary>
        public List<Outfit> Outfits = Core.Outfits.Ready();
        public string StartOutfit = ""; // the number of the one that he has on in a new game, or "" for his own
        public string CapOutfit = "";   // the same once he finds his hat, or "keep" for what he has on then
        /// <summary>What was drawn on Link, enemies and characters, by block and tile. See Figures.cs.</summary>
        public SortedDictionary<string, SortedDictionary<int, string>> Tiles = new SortedDictionary<string, SortedDictionary<int, string>>(StringComparer.Ordinal);

        /// <summary>A character by "ROOM NAME", the way quests name them, or null.</summary>
        public PlacedThing Person(string who)
        {
            var p = who.Split(new[] { ' ' }, 2);
            return p.Length < 2 ? null : Things.FirstOrDefault(t => t.Name == "person" && t.Room == p[0] && Same(t.Set["id"]) == Same(p[1]));
        }

        public static string WhoIs(PlacedThing person) { return person.Room + " " + person.Set["id"]; }

        /// <summary>Gives a signal another name wherever it is used.</summary>
        public void RenameSignal(string from, string to)
        {
            Action<Settings, string[]> change = (s, keys) => { foreach (var k in keys) if (s[k] != "" && Same(s[k]) == Same(from)) s[k] = to; };
            foreach (var t in Things) change(t.Set, new[] { "sets", "when", "unless", "done", "sold", "calm" });
            foreach (var s in Opened.Values.Concat(Own.Values)) change(s, new[] { "sets" });
            foreach (var s in Setups.Values) change(s, new[] { "beaten", "weatherwhen" });
            foreach (var s in Phases.Values.SelectMany(p => p.Values)) change(s, new[] { "when" });
            foreach (var s in Scenes.Select(s => s.Set).Concat(Scenes.SelectMany(s => s.Steps).Select(q => q.Set))) change(s, new[] { "when", "unless", "signal" });
            foreach (var q in Quests) change(q.Set, new[] { "when", "unless", "need", "need2", "need3" });
            foreach (var i in Items) change(i.Set, new[] { "sets" });
            foreach (var r in Recipes) change(r, new[] { "when", "sets" });
        }

        /// <summary>What was changed about the things that the original rooms have, by "room|list|number". A copy of one has "number+1" and so on.</summary>
        public SortedDictionary<string, Settings> Own = new SortedDictionary<string, Settings>(StringComparer.Ordinal);

        public Settings OwnOf(string room, int list, string number)
        {
            Settings s;
            var key = room + "|" + list + "|" + number;
            if (!Own.TryGetValue(key, out s)) Own[key] = s = new Settings();
            return s;
        }

        /// <summary>The same for looking only: it adds nothing.</summary>
        public Settings PeekOwn(string room, int list, string number)
        {
            Settings s;
            return Own.TryGetValue(room + "|" + list + "|" + number, out s) ? s : null;
        }

        public Settings SetupOf(string room)
        {
            Settings s;
            if (!Setups.TryGetValue(room, out s)) Setups[room] = s = new Settings();
            return s;
        }

        /// <summary>The walls that Link can climb, as tiles inside each room.</summary>
        public Dictionary<string, HashSet<Point>> Climb = new Dictionary<string, HashSet<Point>>();
        /// <summary>Strokes that are not tiles yet, in world tiles: R road, W water, C cliff, G ground.</summary>
        public Dictionary<Point, char> Rough = new Dictionary<Point, char>();
        /// <summary>The tile that an area uses for a stroke. The key is the area and the stroke, such as 06R.</summary>
        public SortedDictionary<string, int> RoughTiles = new SortedDictionary<string, int>(StringComparer.Ordinal);
        public int NextSpot = 1; // the number that the next item spot gets, see ItemSpots.cs
        public bool NewSpots; // some got their number just now, and the file doesn't have it yet
        public int Fills; // how many times strokes were turned into tiles, so that undo knows when to put rooms back
        public HashSet<string> Closed = new HashSet<string>();
        public string StartId = "";
        public int StartX, StartY;
        public string StartFace = ""; // up, right, down or left, or "" to leave it to the game
        public string CapId = ""; // where the cap lies that unlocks climbing and the menu; empty if Link starts with it
        public int CapX, CapY;
        public string SketchPath = "";
        public double SketchX, SketchY, SketchTilesPerPixel = 1;
        public int SketchOpacity = 40;
        public bool SketchOnTop;
        public int MapSketchOpacity = 40; // on the drawing map
        public int MapSketchPlace; // 0 in front, 1 behind the top layer, 2 behind all tiles

        public PlacedRoom Find(string id) { return Rooms.FirstOrDefault(r => r.Id == id); }
        public PlacedRoom StartRoom { get { return Find(StartId); } }
        public PlacedRoom CapRoom { get { return Find(CapId); } }

        public static string PairKey(PlacedRoom a, PlacedRoom b)
        {
            return string.CompareOrdinal(a.Id, b.Id) < 0 ? a.Id + " " + b.Id : b.Id + " " + a.Id;
        }

        public List<Joint> Joints()
        {
            var found = new List<Joint>();
            foreach (var a in Rooms)
            {
                foreach (var b in Rooms)
                {
                    if (a == b) continue;
                    var j = new Joint { A = a, B = b };
                    if (a.X + a.W == b.X)
                    {
                        j.Side = 'E';
                        j.From = Math.Max(a.Y, b.Y);
                        j.To = Math.Min(a.Y + a.H, b.Y + b.H);
                    }
                    else if (a.Y + a.H == b.Y)
                    {
                        j.Side = 'S';
                        j.From = Math.Max(a.X, b.X);
                        j.To = Math.Min(a.X + a.W, b.X + b.W);
                    }
                    else continue;
                    if (j.To <= j.From) continue;
                    j.Closed = Closed.Contains(PairKey(a, b));
                    found.Add(j);
                }
            }
            return found;
        }

        public const string NotReached = " can't be reached from the start.";

        /// <summary>What is worth fixing, as a message and the room it is about (or null).</summary>
        public List<KeyValuePair<string, PlacedRoom>> Check(Func<PlacedRoom, string> name)
        {
            var notes = new List<KeyValuePair<string, PlacedRoom>>();
            Action<string, PlacedRoom> add = (s, r) => notes.Add(new KeyValuePair<string, PlacedRoom>(s, r));
            if (Rooms.Count == 0) return notes;
            for (int i = 0; i < Rooms.Count; i++)
            {
                for (int k = i + 1; k < Rooms.Count; k++)
                {
                    PlacedRoom a = Rooms[i], b = Rooms[k];
                    if (a.Bounds.IntersectsWith(b.Bounds))
                    {
                        add(name(a) + " and " + name(b) + " overlap.", b);
                        continue;
                    }
                    int gapX = Math.Max(a.X, b.X) - Math.Min(a.X + a.W, b.X + b.W);
                    int gapY = Math.Max(a.Y, b.Y) - Math.Min(a.Y + a.H, b.Y + b.H);
                    if ((gapX > 0 && gapX <= 3 && gapY < 0) || (gapY > 0 && gapY <= 3 && gapX < 0))
                        add("There is a small gap between " + name(a) + " and " + name(b) + ", so they do not connect.", b);
                }
            }
            var start = StartRoom;
            if (start == null)
            {
                add("No start yet. Right-click a room and choose \"Start the game here\".", null);
                return notes;
            }
            var joints = Joints().Where(j => !j.Closed).ToList();
            var seen = new HashSet<PlacedRoom> { start };
            var next = new Queue<PlacedRoom>(seen);
            while (next.Count > 0)
            {
                var r = next.Dequeue();
                foreach (var j in joints.Where(j => j.A == r || j.B == r))
                {
                    var other = j.A == r ? j.B : j.A;
                    if (seen.Add(other)) next.Enqueue(other);
                }
                foreach (var d in Doors)
                {
                    var other = d.From == r.Id ? Find(d.To) : d.TwoWay && d.To == r.Id ? Find(d.From) : null;
                    if (other != null && seen.Add(other)) next.Enqueue(other);
                }
            }
            var used = new HashSet<string>();
            for (int i = 0; i < Doors.Count; i++)
            {
                var d = Doors[i];
                PlacedRoom a = Find(d.From), b = Find(d.To);
                if (a == null || b == null) continue;
                if (d.FromX >= a.W || d.FromY >= a.H || d.ToX >= b.W || d.ToY >= b.H)
                    add("Entrance " + (i + 1) + " is outside its room. Drag it back in.", d.FromX >= a.W || d.FromY >= a.H ? a : b);
                bool twice = !used.Add(d.From + " " + d.FromX + " " + d.FromY);
                if (d.TwoWay && !used.Add(d.To + " " + d.ToX + " " + d.ToY)) twice = true;
                if (twice) add("Entrance " + (i + 1) + " shares a tile with another entrance.", a);
            }
            if (CapRoom != null && (CapX >= CapRoom.W || CapY >= CapRoom.H))
                add("The hat is outside its room. Put it somewhere else.", CapRoom);
            foreach (var r in Rooms.Where(r => !seen.Contains(r)))
                add(name(r) + NotReached, r);
            CheckStory(name, add);
            return notes;
        }

        /// <summary>The names of the dungeons, each once.</summary>
        public List<string> Dungeons()
        {
            return Setups.Values.Select(s => s["dungeon"].Trim()).Where(n => n != "").GroupBy(Same).Select(g => g.First()).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>The dungeon that a room belongs to, or "".</summary>
        public string DungeonOf(string room)
        {
            Settings s;
            return Setups.TryGetValue(room, out s) ? Same(s["dungeon"]) : "";
        }

        public static string Same(string signal) { return signal.Trim().ToLowerInvariant(); }

        static readonly string[] RuleInputs = { "in1", "in2", "in3", "in4", "in5" };

        /// <summary>Every signal, by what turns it on and by what waits for it.</summary>
        public void Signals(Action<string, PlacedRoom> on, Action<string, PlacedRoom> waits)
        {
            Action<Action<string, PlacedRoom>, string, string> tell = (to, signal, room) => { if (signal.Trim() != "") to(signal.Trim(), Find(room)); };
            foreach (var t in Things)
            {
                tell(on, t.Set["sets"], t.Room);
                if (t.Name == "boss") tell(on, t.Set["calm"], t.Room);
                if (t.Set["fuse"] != "") tell(on, t.Set["fused"], t.Room);
                if (t.Name == "for-sale" || t.Name == "person" && Trades(t.Set)) tell(on, t.Set["sold"], t.Room);
                foreach (var key in t.Name == "rule" ? RuleInputs : new[] { "when", "unless", "done" }) tell(waits, t.Set[key], t.Room);
            }
            foreach (var o in Opened) tell(on, o.Value["sets"], o.Key.Split('|')[0]);
            foreach (var o in Own.Where(o => o.Value["in"] == "1")) tell(on, o.Value["sets"], o.Key.Split('|')[0]);
            foreach (var s in Setups) tell(on, s.Value["beaten"], s.Key);
            foreach (var s in Setups.Where(s => s.Value["weather"] != "")) tell(waits, s.Value["weatherwhen"], s.Key);
            foreach (var room in Phases) foreach (var p in room.Value) tell(waits, p.Value["when"], room.Key);
            if (HasTime) foreach (var time in Times.Keys) on(time, null);
            foreach (var s in Scenes)
            {
                foreach (var set in new[] { s.Set }.Concat(s.Steps.Select(q => q.Set)))
                    foreach (var key in new[] { "when", "unless" }) tell(waits, set[key], s.Room);
                foreach (var q in s.Steps.Where(q => q.Set["off"] != "1")) tell(on, q.Set["signal"], s.Room);
            }
            foreach (var i in Items) tell(on, i.Set["sets"], "");
            foreach (var r in Recipes)
            {
                tell(on, r["sets"], "");
                tell(waits, r["when"], "");
            }
            foreach (var q in Quests)
            {
                var room = (q.Set["giver"] + " ").Split(' ')[0];
                tell(q.Set["giver"] != "" ? on : waits, Accepted(q.Name), room);
                tell(on, Done(q.Name), room);
                foreach (var key in new[] { "when", "unless", "need", "need2", "need3" }) tell(waits, q.Set[key], room);
            }
        }

        void CheckStory(Func<PlacedRoom, string> name, Action<string, PlacedRoom> add)
        {
            var on = new HashSet<string>();
            var told = new HashSet<string>();
            Signals((s, r) => on.Add(Same(s)), (s, r) => { });
            Signals((s, r) => { }, (s, r) =>
            {
                if (!on.Contains(Same(s)) && told.Add(Same(s))) add("Nothing turns on \"" + s + "\", which something waits for" + (r == null ? "." : " in " + name(r) + "."), r);
            });
            foreach (var t in Things)
            {
                var r = Find(t.Room);
                if (r == null) continue;
                if (t.Set["there"] != "" && !HasTime && told.Add("no time")) add("Something in " + name(r) + " is only there by " + t.Set["there"] + ", but this world has no day and night. Until then it is always there.", r);
                if (t.Set["sets"] != "" && IsTime(t.Set["sets"]) && told.Add("sets " + Same(t.Set["sets"]))) add("Something in " + name(r) + " turns on \"" + t.Set["sets"] + "\", so it changes the time of day.", r);
                if (t.Name == "door" && t.Set["when"] == "") add("A gate in " + name(r) + " never opens. Click it and pick what opens it.", r);
                if ((t.Name == "switch" || t.Name == "button" || t.Name == "lever" || t.Name == "pull-lever" || t.Name == "eye" || t.Name == "rule") && t.Set["sets"] == "")
                    add((t.Name == "rule" ? "A rule in " : "A switch in ") + name(r) + " does nothing. Click it and name what it turns on.", r);
                if (t.Name == "rule" && RuleInputs.All(k => t.Set[k] == "")) add("A rule in " + name(r) + " has no signals to look at.", r);
                if ((t.Name == "minecart" || t.Name == "platform") && PathOf(t.Set["path"]).Count == 0) add("A " + t.Name + " in " + name(r) + " has no path yet. Click it, then \"Click it on the map\".", r);
                if (PathOf(t.Set["path"]).Any(p => p.X >= r.W || p.Y >= r.H)) add("The path of a " + t.Name + " goes outside " + name(r) + ".", r);
                if (t.X >= r.W || t.Y >= r.H) add("Something you placed is outside " + name(r) + ".", r);
                if (t.Set["scene"] != "" && !Scenes.Any(s => s.Room == t.Room && Same(s.Name) == Same(t.Set["scene"])))
                    add("The cutscene \"" + t.Set["scene"] + "\" is not in " + name(r) + ".", r);
            }
            foreach (var room in Phases.Where(r => Find(r.Key) != null))
            {
                foreach (var p in room.Value.Where(p => p.Value["when"].Trim() == "")) add("Phase " + p.Key + " of " + name(Find(room.Key)) + " never shows. Pick the signal that turns it on, on the Room tab.", Find(room.Key));
                foreach (var g in room.Value.Where(p => p.Value["when"].Trim() != "").GroupBy(p => Same(p.Value["when"])).Where(g => g.Count() > 1))
                    add("Phases " + string.Join(" and ", g.Select(p => p.Key)) + " of " + name(Find(room.Key)) + " wait for the same signal, so only phase " + g.Max(p => p.Key) + " ever shows.", Find(room.Key));
            }
            if (Dungeons().Count > WorldStory.Dungeons) add("There are " + Dungeons().Count + " dungeons, and the game can keep the keys of " + WorldStory.Dungeons + " apart.", null);
            foreach (var room in Things.Where(t => t.Name == "boss").GroupBy(t => t.Room).Where(g => g.Count() > 1 && Find(g.Key) != null))
                if (room.GroupBy(t => Same(t.Set["when"])).Any(g => g.Count() > 1)) add(name(Find(room.Key)) + " has " + room.Count() + " bosses. Two at once can be too much for the game: let the second wait for the signal of the first.", Find(room.Key));
            int kinstones = Things.Count(t => t.Name == "kinstone" && Find(t.Room) != null);
            foreach (var t in Things.Where(t => t.Name == "person" && Find(t.Room) != null))
            {
                int need;
                var who = t.Set["id"] + " in " + name(Find(t.Room));
                if (int.TryParse(t.Set["need"], out need) && need > kinstones)
                    add(who + " waits for " + need + " kinstones, but your world has " + (kinstones == 0 ? "none" : "only " + kinstones) + ".", Find(t.Room));
                // Enemies and grass drop the others now and then, once Link has found his first one.
                if (t.Set["fuse"].StartsWith("gold") && !Things.Any(q => q.Set["piece"] == t.Set["fuse"] || q.Set["item"] == "kinstone-" + t.Set["fuse"])
                    && !Scenes.Any(s => s.Steps.Any(q => q.Set["item"] == "kinstone-" + t.Set["fuse"])))
                    add(who + " wants the kinstone \"" + t.Set["fuse"].Replace('-', ' ') + "\", and nobody has placed it. Leave this if it is in a chest.", Find(t.Room));
            }
            foreach (var room in Things.Where(t => t.Name == "light").GroupBy(t => t.Room).Where(g => g.Count() > WorldStory.MostLights && Find(g.Key) != null))
                add(name(Find(room.Key)) + " has more than " + WorldStory.MostLights + " lights, so some never shine.", Find(room.Key));
            foreach (var room in Things.Where(t => t.Name == "light").Select(t => t.Room).Distinct().Where(r => Find(r) != null && Setups.ContainsKey(r) && Setups[r]["light"] != "" && Setups[r]["light"] != "100"))
                add("Lights don't shine in " + name(Find(room)) + ", because it has a darkness of its own. Use torches there.", Find(room));
            // Hot and cold that only a meal or clothes help against.
            foreach (bool cold in new[] { true, false })
            {
                var far = Setups.Where(s => Find(s.Key) != null && new[] { "climate", "nightclimate" }.Any(k => cold ? WorldStory.Degrees(s.Value, k) <= -6 : WorldStory.Degrees(s.Value, k) >= 6)).Select(s => Find(s.Key)).FirstOrDefault();
                string does = cold ? "warm" : "cool";
                if (far != null && !Items.Any(i => i.Set["effect"] == does || i.Set["wear"] == does || i.Set["wear"] == "both"))
                    add(name(far) + " is " + (cold ? "freezing" : "scorching") + ", and no item in your world keeps the " + (cold ? "cold" : "heat") + " away. Make one under Items.", far);
            }
            foreach (var s in Setups.Where(s => Find(s.Key) != null && (s.Value["weather"] == "rain" || s.Value["weather"] == "storm") && s.Value["weathercomes"] != "1" && s.Value["weatherwhen"].Trim() == ""))
            {
                if (Things.Any(t => t.Room == s.Key && t.Name == "torch")) add("It always rains in " + name(Find(s.Key)) + ", so the torches there never burn and Link can't light them.", Find(s.Key));
                if (Things.Any(t => t.Room == s.Key && t.Name == "cook-pot")) add("It always rains in " + name(Find(s.Key)) + ", so nobody can cook there.", Find(s.Key));
            }
            foreach (var room in Things.Where(t => t.Name == "minecart").GroupBy(t => t.Room).Where(g => g.Count() > 4))
                if (Find(room.Key) != null) add(name(Find(room.Key)) + " has more than 4 minecarts, so some are left out.", Find(room.Key));
            foreach (var t in Things.Where(t => t.Name == "for-sale" && t.Set["sells"] == "" && Find(t.Room) != null))
                add("Something for sale in " + name(Find(t.Room)) + " has nothing to sell. Click it and pick what it is.", Find(t.Room));
            foreach (var q in Quests)
            {
                var at = "Quest \"" + q.Name + "\"";
                foreach (var who in new[] { q.Set["giver"], q.Set["ender"] }.Where(w => w != "" && w != "self" && Person(w) == null).Distinct())
                    add(at + " needs " + who.Substring(who.IndexOf(' ') + 1) + ", who isn't in the world.", Find(who.Split(' ')[0]));
                bool alone = q.Set["ender"] == "" || q.Set["ender"] == q.Set["giver"];
                if (new[] { "need", "need2", "need3", "wants", "price" }.All(k => q.Set[k] == "") && (alone || q.Set["ender"] == "self"))
                    add(at + " has nothing to do: pick a signal or something to bring.", Person(q.Set["giver"]) == null ? null : Find(Person(q.Set["giver"]).Room));
            }
            CheckItems(name, add);
            foreach (var room in Things.Where(t => WorldStory.People.Contains(t.Name)).GroupBy(t => t.Room))
                if (Find(room.Key) != null && room.Select(t => t.Set["look"]).Distinct().Count() > MaxLooks)
                    add(name(Find(room.Key)) + " has more than " + MaxLooks + " different characters, so some may not show.", Find(room.Key));
            foreach (var room in Things.Where(t => t.Name == "game" || t.Name == "game-piece").GroupBy(t => t.Room).Where(g => Find(g.Key) != null))
            {
                int hosts = room.Count(t => t.Name == "game");
                if (hosts == 0) add("Minigame pieces in " + name(Find(room.Key)) + " never show, because nobody there has a minigame.", Find(room.Key));
                else if (hosts == room.Count()) add("The minigame in " + name(Find(room.Key)) + " has no pieces, so Link wins at once.", Find(room.Key));
                if (hosts > 1) add(name(Find(room.Key)) + " has " + hosts + " characters with a minigame. They share all the pieces.", Find(room.Key));
            }
            foreach (var s in Scenes)
            {
                var r = Find(s.Room);
                if (r == null) continue;
                var at = "Cutscene \"" + s.Name + "\" in " + name(r);
                if (s.Steps.Count == 0) add(at + " has no steps yet.", r);
                if (s.Set["start"] == "game") { if (s.Room != StartId) add(at + " opens a new game, but the game starts in another room. Move the start there, or it never plays.", r); }
                else if (s.Set["start"] != "enter" && !Things.Any(t => t.Room == s.Room && Same(t.Set["scene"]) == Same(s.Name))) add(at + " is never started.", r);
                var people = Things.Where(t => t.Room == s.Room && WorldStory.People.Contains(t.Name)).Select(t => Same(t.Set["id"])).ToList();
                foreach (var who in s.Steps.Where(q => !WorldStory.CanNarrate(q.What) || Same(q.Set["who"]) != WorldStory.Narrator).Select(q => q.Set["who"]).Where(w => w != "" && Same(w) != "link" && !people.Contains(Same(w))).Distinct())
                    add(at + " needs " + who + ", who isn't in the room.", r);
                foreach (var q in s.Steps.Where(q => (q.What == "walk" || q.What == "put") && q.Set["x"] == "").Take(1))
                    add(at + ": pick a place on the map for step " + (s.Steps.IndexOf(q) + 1) + ".", r);
                foreach (var q in s.Steps.Where(q => q.What == "warp" && Find(q.Set["room"]) == null).Take(1))
                    add(at + ": pick where step " + (s.Steps.IndexOf(q) + 1) + " sends Link.", r);
            }
        }

        void CheckItems(Func<PlacedRoom, string> name, Action<string, PlacedRoom> add)
        {
            foreach (var t in Things.Where(t => t.Name.StartsWith("bag-") && ItemCalled(t.Name) == null && Find(t.Room) != null))
                add("An item that you removed still lies in " + name(Find(t.Room)) + ". Remove it there too.", Find(t.Room));
            foreach (var i in Items.Where(i => i.Set["from"] == "" && i.Own))
                if (!Things.Any(t => t.Name == i.Key) && !UsesOf(i.Key).Any(u => u.Value != "wants" && !RecipeParts.Contains(u.Value))) add("Link can't get the item \"" + i.Name + "\" yet. Put it on the map, or let someone give or sell it, an enemy leave it, or a recipe make it.", null);
            foreach (var g in Items.GroupBy(i => Same(i.Name)).Where(g => g.Count() > 1)) add("There are " + g.Count() + " items called \"" + g.First().Name + "\".", null);
            var pots = Things.Where(t => t.Name == "cook-pot" && Find(t.Room) != null).ToList();
            if (pots.Count > 0 && Recipes.Count == 0) add("There is a cooking pot in " + name(Find(pots[0].Room)) + ", but no recipes yet. Make some under Items, Recipes.", Find(pots[0].Room));
            if (pots.Count == 0 && Recipes.Count > 0) add("There are recipes, but no cooking pot. Place one under \"Cooking\" in the list of things.", null);
            var seen = new Dictionary<string, string>();
            foreach (var r in Recipes)
            {
                var parts = RecipeParts.Select(k => r[k]).Where(p => p != "").OrderBy(p => p, StringComparer.Ordinal).ToList();
                var made = r["makes"] == "" ? null : ItemCalled(r["makes"]);
                if (made == null || parts.Count == 0) { add("A recipe " + (made == null ? "makes nothing." : "for \"" + made + "\" has nothing to put in.") + " Finish it under Items, Recipes.", null); continue; }
                foreach (var p in parts.Where(p => p != "food" && p != "material" && ItemCalled(p) == null).Distinct()) add("The recipe for \"" + made + "\" needs an item that you removed.", null);
                var key = string.Join(" ", parts);
                string other;
                if (r["when"] == "" && seen.TryGetValue(key, out other)) add("The recipes for \"" + other + "\" and \"" + made + "\" need the same things, so the pot always makes the first.", null);
                else if (r["when"] == "") seen[key] = made;
            }
        }

        public const int MaxLooks = 6;

        public static string PathText(IEnumerable<Point> path) { return string.Join(";", path.Select(p => p.X + "," + p.Y)); }

        /// <summary>The path goes along with a thing that is moved. What would leave the map stays at its edge.</summary>
        public static void ShiftPath(Settings s, int x, int y)
        {
            if (s["path"] != "") s["path"] = PathText(PathOf(s["path"]).Select(p => new Point(Math.Max(0, Math.Min(62, p.X + x)), Math.Max(0, Math.Min(62, p.Y + y)))));
        }

        /// <summary>The path of a minecart or platform: "3,4;8,4" goes through column 3, row 4 and column 8, row 4.</summary>
        public static List<Point> PathOf(string text)
        {
            var path = new List<Point>();
            foreach (var p in text.Split(';'))
            {
                var m = System.Text.RegularExpressions.Regex.Match(p, @"^\s*(\d{1,2}),(\d{1,2})\s*$");
                if (m.Success) path.Add(new Point(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value)));
            }
            return path;
        }

        /// <summary>Strokes as rows of tiles that are the same.</summary>
        public static List<KeyValuePair<char, Rectangle>> Runs(Dictionary<Point, char> strokes)
        {
            var runs = new List<KeyValuePair<char, Rectangle>>();
            foreach (var t in strokes.OrderBy(t => t.Key.Y).ThenBy(t => t.Key.X))
            {
                if (runs.Count > 0)
                {
                    var last = runs[runs.Count - 1];
                    if (last.Key == t.Value && last.Value.Y == t.Key.Y && last.Value.Right == t.Key.X)
                    {
                        runs[runs.Count - 1] = new KeyValuePair<char, Rectangle>(last.Key, new Rectangle(last.Value.X, last.Value.Y, last.Value.Width + 1, 1));
                        continue;
                    }
                }
                runs.Add(new KeyValuePair<char, Rectangle>(t.Value, new Rectangle(t.Key, new Size(1, 1))));
            }
            return runs;
        }

        static string Clean(string s) { return (s ?? "").Replace("\r", " ").Replace("\n", " ").Replace("|", "/").Trim(); }

        public override string ToString()
        {
            var c = CultureInfo.InvariantCulture;
            var sb = new StringBuilder("romods-world|1\n");
            foreach (var r in Regions)
                sb.Append("region|" + (r.Color.ToArgb() & 0xFFFFFF).ToString("X6") + "|" + Clean(r.Name) + "\n");
            foreach (var r in Rooms)
                sb.Append(string.Format(c, "room|{0}|{1}|{2}|{3}|{4}|{5}\n", r.Id, r.X, r.Y, r.W, r.H, Clean(r.Region)));
            foreach (var k in Closed.OrderBy(k => k, StringComparer.Ordinal))
                sb.Append("closed|" + k.Replace(' ', '|') + "\n");
            foreach (var d in Doors)
                sb.Append(string.Format(c, "door|{0}|{1}|{2}|{3}|{4}|{5}|{6}{7}{8}{9}\n", d.From, d.FromX, d.FromY, d.To, d.ToX, d.ToY, d.TwoWay ? 2 : 1, d.Ring ? "|ring" : "",
                    d.Phase > 0 ? "|phase=" + d.Phase : "", d.ToPhase > 0 ? "|tophase=" + d.ToPhase : ""));
            foreach (var m in Markers)
                sb.Append(string.Format(c, "marker|{0}|{1}|{2}\n", m.X, m.Y, Clean(m.Text)));
            if (StartRoom != null)
                sb.Append(string.Format(c, "start|{0}|{1}|{2}{3}\n", StartId, StartX, StartY, (StartFace == "" ? "" : "|face=" + StartFace) + (StartOutfit == "" ? "" : "|outfit=" + StartOutfit)));
            if (CapRoom != null)
                sb.Append(string.Format(c, "cap|{0}|{1}|{2}{3}\n", CapId, CapX, CapY, CapOutfit == "" ? "" : "|outfit=" + CapOutfit));
            foreach (var t in Things)
                sb.Append(string.Format(c, "thing|{0}|{1}|{2}|{3}{4}\n", t.Room, t.Name, t.X, t.Y, t.Set));
            if (Time.Any) sb.Append("time" + Time + "\n");
            foreach (var g in ChestGroups) sb.Append("chestgroup|" + Clean(g) + "\n");
            foreach (var o in Opened.Where(o => o.Value.Any)) sb.Append("opened|" + o.Key + o.Value + "\n");
            foreach (var s in Setups.Where(s => s.Value.Any))
                sb.Append("setup|" + s.Key + s.Value + "\n");
            foreach (var r in Phases) foreach (var p in r.Value) sb.Append("phase|" + r.Key + "|" + p.Key.ToString(c) + p.Value + "\n");
            foreach (var s in Own.Where(s => s.Value.Any))
                sb.Append("own|" + s.Key + s.Value + "\n");
            foreach (var s in Scenes)
            {
                sb.Append("scene|" + Clean(s.Name) + "|" + s.Room + s.Set + "\n");
                foreach (var step in s.Steps) sb.Append("step|" + step.What + step.Set + "\n");
            }
            foreach (var q in Quests) sb.Append("quest|" + Clean(q.Name) + q.Set + "\n");
            foreach (var i in Items) sb.Append("item|" + i.Key + i.Set + "\n");
            foreach (var r in Recipes) sb.Append("recipe" + r + "\n");
            foreach (var s in Sprites) sb.Append(WholePictures.IsValue(s.Value) ? "title|" + s.Key + "|" + WholePictures.Pack(s.Value) + "\n" : "sprite|" + s.Key + "|" + s.Value + "\n");
            foreach (var line in Figures.Lines(this)) sb.Append(line + "\n");
            foreach (var line in Core.Outfits.Lines(this, Clean)) sb.Append(line + "\n");
            foreach (var room in Climb.OrderBy(r => r.Key, StringComparer.Ordinal))
                foreach (var t in room.Value.OrderBy(t => t.Y).ThenBy(t => t.X))
                {
                    if (room.Value.Contains(new Point(t.X - 1, t.Y))) continue;
                    int n = 1;
                    while (room.Value.Contains(new Point(t.X + n, t.Y))) n++;
                    sb.Append(string.Format(c, "climb|{0}|{1}|{2}|{3}\n", room.Key, t.X, t.Y, n));
                }
            foreach (var r in Runs(Rough))
                sb.Append(string.Format(c, "rough|{0}|{1}|{2}|{3}\n", r.Key, r.Value.X, r.Value.Y, r.Value.Width));
            foreach (var t in RoughTiles)
                sb.Append(string.Format(c, "roughtile|{0}|{1}\n", t.Key, t.Value));
            if (NextSpot > 1) sb.Append(string.Format(c, "spots|{0}\n", NextSpot));
            if (Fills > 0) sb.Append(string.Format(c, "fills|{0}\n", Fills));
            if (MapSketchOpacity != 40 || MapSketchPlace != 0) sb.Append(string.Format(c, "sketchmap|{0}|{1}\n", MapSketchOpacity, MapSketchPlace));
            if (SketchPath != "")
                sb.Append(string.Format(c, "sketch|{0:R}|{1:R}|{2:R}|{3}|{4}{5}\n", SketchX, SketchY, SketchTilesPerPixel, SketchOpacity, Clean(SketchPath), SketchOnTop ? "|top" : ""));
            return sb.ToString();
        }

        public static WorldLayout Parse(string text)
        {
            var c = CultureInfo.InvariantCulture;
            var w = new WorldLayout();
            var lines = text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length == 0 || lines[0] != "romods-world|1")
                throw new FormatException("This is not a world layout file.");
            foreach (var line in lines.Skip(1))
            {
                var p = line.Split('|');
                switch (p[0])
                {
                    case "region":
                        w.Regions.Add(new Region { Color = Color.FromArgb(255, Color.FromArgb(int.Parse(p[1], NumberStyles.HexNumber, c))), Name = p[2] });
                        break;
                    case "room":
                        var id = p[1].Split('-');
                        w.Rooms.Add(new PlacedRoom
                        {
                            Area = int.Parse(id[0], NumberStyles.HexNumber, c), Room = int.Parse(id[1], NumberStyles.HexNumber, c),
                            X = int.Parse(p[2], c), Y = int.Parse(p[3], c), W = int.Parse(p[4], c), H = int.Parse(p[5], c), Region = p[6]
                        });
                        break;
                    case "closed":
                        w.Closed.Add(p[1] + " " + p[2]);
                        break;
                    case "door":
                        var more = Settings.Read(p.Skip(8));
                        Func<string, int> only = k => { int n; return int.TryParse(more[k], NumberStyles.None, c, out n) ? Math.Min(99, n) : 0; };
                        w.Doors.Add(new Door
                        {
                            From = p[1], FromX = int.Parse(p[2], c), FromY = int.Parse(p[3], c),
                            To = p[4], ToX = int.Parse(p[5], c), ToY = int.Parse(p[6], c), TwoWay = p[7] == "2",
                            Ring = p.Skip(8).Contains("ring"), Phase = only("phase"), ToPhase = only("tophase")
                        });
                        break;
                    case "marker":
                        w.Markers.Add(new Marker { X = int.Parse(p[1], c), Y = int.Parse(p[2], c), Text = p[3] });
                        break;
                    case "start":
                        w.StartId = p[1]; w.StartX = int.Parse(p[2], c); w.StartY = int.Parse(p[3], c);
                        w.StartFace = Settings.Read(p.Skip(4))["face"];
                        w.StartOutfit = Settings.Read(p.Skip(4))["outfit"];
                        break;
                    case "thing":
                        w.Things.Add(new PlacedThing { Room = p[1], Name = p[2], X = int.Parse(p[3], c), Y = int.Parse(p[4], c), Set = Settings.Read(p.Skip(5)) });
                        break;
                    case "time":
                        w.Time = Settings.Read(p.Skip(1));
                        break;
                    case "chestgroup":
                        w.ChestGroups.Add(p[1]);
                        break;
                    case "opened":
                        w.Opened[OpenedKey(p[1], int.Parse(p[2], c), int.Parse(p[3], c))] = Settings.Read(p.Skip(4));
                        break;
                    case "setup":
                        w.Setups[p[1]] = Settings.Read(p.Skip(2));
                        break;
                    case "phase":
                        SortedDictionary<int, Settings> phases;
                        if (!w.Phases.TryGetValue(p[1], out phases)) w.Phases[p[1]] = phases = new SortedDictionary<int, Settings>();
                        phases[int.Parse(p[2], c)] = Settings.Read(p.Skip(3));
                        break;
                    case "own":
                        w.Own[p[1] + "|" + p[2] + "|" + p[3]] = Settings.Read(p.Skip(4));
                        break;
                    case "scene":
                        w.Scenes.Add(new Scene { Name = p[1], Room = p[2], Set = Settings.Read(p.Skip(3)) });
                        break;
                    case "step":
                        if (w.Scenes.Count > 0) w.Scenes[w.Scenes.Count - 1].Steps.Add(new Step { What = p[1], Set = Settings.Read(p.Skip(2)) });
                        break;
                    case "quest":
                        w.Quests.Add(new Quest { Name = p[1], Set = Settings.Read(p.Skip(2)) });
                        break;
                    case "item":
                        w.Items.Add(new Item { Key = p[1], Set = Settings.Read(p.Skip(2)) });
                        break;
                    case "recipe":
                        w.Recipes.Add(Settings.Read(p.Skip(1)));
                        break;
                    case "sprite":
                        w.Sprites[p[1]] = p[2].ToUpperInvariant();
                        break;
                    case "title":
                        var whole = WholePictures.Unpack(p[2]);
                        if (whole != null) w.Sprites[p[1]] = whole;
                        break;
                    case "outfit":
                    case "wear":
                        Core.Outfits.Parse(p, w);
                        break;
                    case "tiles":
                        Figures.Parse(p, w);
                        break;
                    case "climb":
                        HashSet<Point> tiles;
                        if (!w.Climb.TryGetValue(p[1], out tiles)) w.Climb[p[1]] = tiles = new HashSet<Point>();
                        for (int i = 0; i < int.Parse(p[4], c); i++) tiles.Add(new Point(int.Parse(p[2], c) + i, int.Parse(p[3], c)));
                        break;
                    case "rough":
                        for (int i = 0; i < int.Parse(p[4], c); i++) w.Rough[new Point(int.Parse(p[2], c) + i, int.Parse(p[3], c))] = p[1][0];
                        break;
                    case "roughtile":
                        w.RoughTiles[p[1]] = int.Parse(p[2], c);
                        break;
                    case "spots":
                        w.NextSpot = Math.Max(w.NextSpot, int.Parse(p[1], c));
                        break;
                    case "fills":
                        w.Fills = int.Parse(p[1], c);
                        break;
                    case "cap":
                        w.CapId = p[1]; w.CapX = int.Parse(p[2], c); w.CapY = int.Parse(p[3], c);
                        w.CapOutfit = Settings.Read(p.Skip(4))["outfit"];
                        break;
                    case "sketchmap":
                        w.MapSketchOpacity = int.Parse(p[1], c); w.MapSketchPlace = Math.Max(0, Math.Min(2, int.Parse(p[2], c)));
                        break;
                    case "sketch":
                        w.SketchX = double.Parse(p[1], c); w.SketchY = double.Parse(p[2], c);
                        w.SketchTilesPerPixel = double.Parse(p[3], c); w.SketchOpacity = int.Parse(p[4], c); w.SketchPath = p[5];
                        w.SketchOnTop = p.Length > 6 && p[6] == "top";
                        break;
                }
            }
            return w;
        }

        public static WorldLayout Load(string projectPath)
        {
            var path = Path.Combine(projectPath, FileName);
            var world = File.Exists(path) ? Parse(File.ReadAllText(path)) : new WorldLayout();
            world.NewSpots = ItemSpots.GiveNumbers(world); // worlds from before there were any get them here
            return world;
        }

        public void Save(string projectPath)
        {
            // Write beside the old file first, so that a crash can't leave half a layout.
            var path = Path.Combine(projectPath, FileName);
            File.WriteAllText(path + ".new", ToString());
            if (File.Exists(path)) File.Delete(path);
            File.Move(path + ".new", path);
            NewSpots = false;
        }
    }
}
